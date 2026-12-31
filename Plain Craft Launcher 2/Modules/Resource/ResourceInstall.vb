Public Class ResourceChoice
    Public ReadOnly Project As ResourceProject
    Public ReadOnly Files As List(Of ResourceVersion)
    Public ReadOnly Games As String()
    Public ReadOnly Loaders As ModLoaders
    Public ReadOnly Local As LocalResourceFile
    Public ReadOnly Pinned As String
    Public Selected As ResourceVersion
    Public Game As String
    Public Loader As ModLoaders
    Public Skip As Boolean
    Public Class GameFilter
        Public Game As String
        Public Files As List(Of ResourceVersion)
        Public Loaders As ModLoaders
    End Class
    Public ReadOnly GameFilters As New List(Of GameFilter)

    Public Sub New(Project As ResourceProject, Type As ResourceTypes, Games As String(), Loaders As ModLoaders, Local As LocalResourceFile, Optional Pinned As String = Nothing)
        Me.Project = Project
        Me.Local = Local
        Me.Pinned = Pinned
        Me.Loaders = Loaders
        Dim Versions = ResourceVersion.FromProjectId(Project.Id, Project.Platform, LoadDependencies:=False)
        Files = Versions.Where(Function(f) f.MatchesType(Type) AndAlso f.Matches(Games, Loaders)).OrderByDescending(Function(f) f.ReleaseDate).ToList
        '旧版 Forge 没有明确匹配时，只让玩家手选对应旧版本的缺标文件
        If Not Files.Any AndAlso Type = ResourceTypes.Mod AndAlso Loaders.HasFlagF(ModLoaders.Forge) Then
            Games = Games.Where(Function(v) McVersion.VersionToDrop(v) < 140).ToArray
            If Games.Any Then
                Me.Loaders = ModLoaders.Forge
                Files = Versions.Where(Function(f) f.LoaderUnmarked AndAlso f.Matches(Games, ModLoaders.None)).OrderByDescending(Function(f) f.ReleaseDate).ToList
            End If
        End If
        Me.Games = Files.SelectMany(Function(f) f.FileGameVersions).Distinct.
            Where(Function(v) Not Games.Any OrElse Games.Contains(v, StringComparer.OrdinalIgnoreCase)).
            OrderByDescending(Function(v) v, Comparer(Of String).Create(AddressOf McUtils.CompareVersion)).ToArray
        Selected = Files.FirstOrDefault()
    End Sub

    Public Function IsCurrent(File As ResourceVersion) As Boolean
        Return Local IsNot Nothing AndAlso (Local.ProjectVersion?.Id = File.Id OrElse (File.Hash <> "" AndAlso File.Hash = Local.ModrinthHash))
    End Function

    Friend Sub SelectDependency(Previous As ResourceChoice)
        '跳过其他前置后，本地版本可能重新满足所有要求
        Dim Installed = Files.FirstOrDefault(Function(f) (Pinned = "" OrElse f.Id = Pinned) AndAlso IsCurrent(f))
        If Installed IsNot Nothing Then
            Selected = Installed
            If Local.IsEnabled Then Return
        Else
            Selected = If(Files.FirstOrDefault(Function(f) f.Id = Pinned, Function(f) f.ReleaseType = ResourceVersion.ReleaseTypes.Release), Selected)
        End If
        If Previous Is Nothing Then Return
        Skip = Previous.Skip
        Dim Old = Files.FirstOrDefault(Function(f) f.Id = Previous.Selected.Id)
        If Old Is Nothing Then Return
        Selected = Old
        If Games.Contains(Previous.Game) Then Game = Previous.Game
        Loader = Previous.Loader And FileLoaders(Selected)
    End Sub

    Public ReadOnly Property OnlyCurrent As Boolean
        Get
            Return Files.Count = 1 AndAlso IsCurrent(Files(0))
        End Get
    End Property

    Public ReadOnly Property NeedsDownload As Boolean
        Get
            Return Not Skip AndAlso Not IsCurrent(Selected)
        End Get
    End Property

    Public ReadOnly Property WillEnable As Boolean
        Get
            Return Not Skip AndAlso Local IsNot Nothing AndAlso Not Local.IsEnabled
        End Get
    End Property

    Public ReadOnly Property Changed As Boolean
        Get
            Return WillEnable OrElse NeedsDownload
        End Get
    End Property

    '候选列表共用，单独复制用户选择，返回时可直接放弃本次改选
    Public Function Edit() As ResourceChoice
        Return MemberwiseClone()
    End Function

    Public Function FileLoaders(File As ResourceVersion) As ModLoaders
        If File.LoaderUnmarked Then Return Loaders '手选缺标文件后，前置仍须符合原筛选
        Return If(Loaders = ModLoaders.None, ModLoaders.All, Loaders) And File.ModLoaders
    End Function

    Friend Function SelectedGames() As String()
        Return If(Game Is Nothing, Selected.FileGameVersions.Intersect(Games).ToArray, {Game})
    End Function

    Public Sub PrepareFilters(IncludeDependencies As Boolean)
        '只有切换版本会改变文件或前置时才显示左栏
        If Files.Any(Function(f) Games.Except(f.FileGameVersions).Any) OrElse
            (Games.Length > 1 AndAlso IncludeDependencies AndAlso DependenciesVary(Files, Games, True, New HashSet(Of String))) Then
            For Each Version In Games
                GameFilters.Add(New GameFilter With {.Game = Version, .Files = Files.Where(Function(f) f.FileGameVersions.Contains(Version)).ToList})
            Next
            Dim Other = Files.Where(Function(f) Not f.FileGameVersions.Any).ToList
            If Other.Any Then GameFilters.Add(New GameFilter With {.Files = Other})
        Else
            GameFilters.Add(New GameFilter With {.Files = Files})
        End If
        For Each Filter As GameFilter In GameFilters
            Dim Available = Filter.Files.Aggregate(ModLoaders.None, Function(l, f) l Or FileLoaders(f))
            If Available.Flags.Count <= 1 Then Continue For
            Dim Versions = If(Filter.Game Is Nothing, Games, {Filter.Game})
            If Filter.Files.Any(Function(f) FileLoaders(f) <> Available) OrElse
                (IncludeDependencies AndAlso DependenciesVary(Filter.Files, Versions, False, New HashSet(Of String))) Then
                Filter.Loaders = Available
            End If
        Next
    End Sub

    '同一个文件能用于所有选项时，检查切换是否仍会改变下级文件列表
    Private Function DependenciesVary(Options As List(Of ResourceVersion), Versions As String(), ByGame As Boolean, Checked As HashSet(Of String)) As Boolean
        For Each File In Options
            If Not File.Required.Any Then Continue For
            Dim Scope = File.FileGameVersions.Intersect(Versions).ToArray
            Dim Kinds = FileLoaders(File)
            '共用和循环前置只查一次，但同一项目在不同版本或加载器下的候选可能不同
            Dim Ids = File.Required.Keys.Where(Function(id) Checked.Add($"{id}:{Scope.Join(",")}:{Kinds}"))
            For Each Dependency In ResourceProject.FromProjectIds(Ids, Project.Platform)
                Dim Choice As New ResourceChoice(Dependency, ResourceTypes.Mod, Scope, Kinds, Nothing)
                If ByGame Then
                    If Choice.Files.Any(Function(f) Scope.Except(f.FileGameVersions).Any) Then Return True
                ElseIf Choice.Files.Any(Function(f) (f.ModLoaders And Kinds) <> Kinds) Then
                    Return True
                End If
                If Choice.DependenciesVary(Choice.Files, Scope, ByGame, Checked) Then Return True
            Next
        Next
        Return False
    End Function
End Class

Public Class ResourceInstall
    Public ReadOnly Items As New List(Of ResourceChoice)
    Public Conflict As String

    Public Shared Function FindLocal(Mods As List(Of LocalResourceFile), Project As ResourceProject) As LocalResourceFile
        If Mods Is Nothing Then Return Nothing
        Dim ById = Mods.Where(Function(m) If(Project.Platform = ResourcePlatforms.Modrinth, m.ModrinthId, m.CurseForgeId) = Project.Id OrElse m.Project = Project)
        Dim CrossPlatform = Mods.Where(Function(m) m.Project IsNot Nothing AndAlso m.Project.Platform <> Project.Platform AndAlso m.Project.InstallKey = Project.InstallKey)
        Return ById.Concat(CrossPlatform).MaxBy(Function(m) m.IsEnabled)
    End Function

    Private Class Requirement
        Public Games As String() = {}
        Public Loaders As ModLoaders
        Public ReadOnly Pins As New HashSet(Of String)
        Public Incompatible As Boolean

        Public Sub Include(Versions As String(), Kinds As ModLoaders, Pin As String)
            If Pin <> "" Then Pins.Add(Pin)
            If Incompatible Then Return
            '空筛选表示不限，两个非空筛选没有交集才是冲突
            If Versions.Any Then
                Games = If(Games.Any, Games.Intersect(Versions).ToArray, Versions)
                If Not Games.Any Then Incompatible = True
            End If
            If Kinds <> ModLoaders.None Then
                Loaders = If(Loaders = ModLoaders.None, Kinds, Loaders And Kinds)
                If Loaders = ModLoaders.None Then Incompatible = True
            End If
        End Sub
    End Class

    '每轮从主文件重新收集要求，换掉或跳过的文件不再影响下级前置
    Private Shared Function CollectRequirements(Main As ResourceChoice, Resolved As Dictionary(Of String, ResourceChoice)) As Dictionary(Of String, Requirement)
        Dim Requirements As New Dictionary(Of String, Requirement)
        Dim Pending As New Queue(Of ResourceChoice)
        Pending.Enqueue(Main)
        While Pending.Count > 0
            Dim Parent = Pending.Dequeue()
            Dim Games = Parent.SelectedGames()
            Dim Loaders = If(Parent.Loader = ModLoaders.None, Parent.FileLoaders(Parent.Selected), Parent.Loader)
            For Each Required In Parent.Selected.Required
                Dim Id = Required.Key
                If Not Requirements.ContainsKey(Id) Then
                    Requirements.Add(Id, New Requirement)
                    Dim Choice = Resolved.GetOrDefault(Id)
                    If Choice IsNot Nothing AndAlso Not Choice.Skip Then Pending.Enqueue(Choice)
                End If
                Requirements(Id).Include(Games, Loaders, Required.Value)
            Next
        End While
        Return Requirements
    End Function

    Public Sub New(Main As ResourceChoice, Mods As List(Of LocalResourceFile), Optional Previous As List(Of ResourceChoice) = Nothing)
        Items.Add(Main)
        If Mods Is Nothing Then Return
        Dim Available = Main.FileLoaders(Main.Selected)
        If Main.Loader <> ModLoaders.None OrElse Not Main.Selected.Required.Any OrElse Available.Flags.Count <= 1 Then
            Resolve(Main, Mods, Previous)
            Return
        End If
        '选择“全部加载器”时，整份清单按同一种加载器解析，不改变用户的筛选
        Dim Candidate = Main.Edit()
        Dim Preferred = Available
        If Previous?.Count > 1 Then
            '改选前置时沿用原清单的加载器，避免自动切换覆盖手选文件
            Available = Previous(1).Loaders
        Else
            '优先尝试作者指定的前置文件共同支持的加载器，没有交集时保留原顺序
            Dim Games = Main.SelectedGames()
            For Each Dependency In Main.Selected.Required
                If Dependency.Value = "" Then Continue For
                Dim Pinned = ResourceVersion.FromProjectId(Dependency.Key, Main.Project.Platform, LoadDependencies:=False).
                    FirstOrDefault(Function(f) f.Id = Dependency.Value)
                If Pinned Is Nothing OrElse Not Pinned.MatchesType(ResourceTypes.Mod) OrElse Not Pinned.Matches(Games, Available) Then Continue For
                Preferred = Preferred And Pinned.ModLoaders
            Next
        End If
        Dim Order = {ModLoaders.Fabric, ModLoaders.Forge, ModLoaders.NeoForge, ModLoaders.LiteLoader}
        For Each Loader In Order.OrderByDescending(Function(l) Preferred.HasFlagF(l))
            If Not Available.HasFlagF(Loader) Then Continue For
            Items.RemoveRange(1, Items.Count - 1)
            Candidate.Loader = Loader
            Resolve(Candidate, Mods, Previous)
            If Conflict Is Nothing Then Return
        Next
    End Sub

    Private Sub Resolve(Main As ResourceChoice, Mods As List(Of LocalResourceFile), Previous As List(Of ResourceChoice))
        Dim Resolved As New Dictionary(Of String, ResourceChoice)
        Dim Choices As New Dictionary(Of (Id As String, Games As String, Loaders As ModLoaders, Pin As String), ResourceChoice)
        Dim Seen As New HashSet(Of HashSet(Of ResourceChoice))(HashSet(Of ResourceChoice).CreateSetComparer())
        Do
            Dim Requirements = CollectRequirements(Main, Resolved)
            Conflict = Nothing
            Dim Cycle = Requirements.GetOrDefault(Main.Project.Id)
            If Cycle IsNot Nothing Then
                Requirements.Remove(Main.Project.Id)
                If Cycle.Incompatible OrElse Not Main.Selected.Matches(Cycle.Games, Cycle.Loaders) OrElse Cycle.Pins.Any(Function(p) p <> Main.Selected.Id) Then
                    Conflict = $"前置要求的 {Main.Project.TranslatedName} 版本与当前选择冲突。"
                End If
            End If
            Dim Updated As New Dictionary(Of String, ResourceChoice)
            Dim NewProjects As Dictionary(Of String, ResourceProject) = Nothing
            For Each Pair In Requirements.OrderByDescending(Function(p) Resolved.ContainsKey(p.Key))
                Dim Id = Pair.Key
                Dim Required = Pair.Value
                Dim Project = Resolved.GetOrDefault(Id)?.Project
                If Project Is Nothing AndAlso NewProjects Is Nothing Then
                    '上级文件有变动时先重新收集，避免请求已被淘汰的文件独有的前置
                    If Updated.Count <> Resolved.Count OrElse Updated.Any(Function(p) p.Value IsNot Resolved(p.Key)) Then Exit For
                    NewProjects = ResourceProject.FromProjectIds(Requirements.Keys.Except(Resolved.Keys), Main.Project.Platform).ToDictionary(Function(p) p.Id)
                End If
                '批量接口漏掉的必需前置仍要单独获取
                If Project Is Nothing Then Project = If(NewProjects.GetOrDefault(Id), ResourceProject.FromProjectId(Id, Main.Project.Platform))
                If Required.Incompatible Then
                    Conflict = $"找不到同时满足所有要求的前置 {Project.TranslatedName} 版本。"
                    Continue For
                End If
                Dim Pin = If(Required.Pins.Count = 1, Required.Pins.First(), Nothing)
                Dim Key = (Id, Required.Games.Ordered.Join(","), Required.Loaders, Pin)
                Dim Choice = Choices.GetOrDefault(Key)
                If Choice Is Nothing Then
                    Choice = New ResourceChoice(Project, ResourceTypes.Mod, Required.Games, Required.Loaders, FindLocal(Mods, Project), Pin)
                    If Choice.Files.Any Then Choice.SelectDependency(Previous?.FirstOrDefault(Function(c) c.Project.Id = Id AndAlso c.Pinned = Pin))
                    Choices.Add(Key, Choice)
                End If
                If Choice.Selected Is Nothing Then
                    '忽略仅适用于其他加载器的前置，缺少标注或仅游戏版本不符时仍提示
                    Dim Versions = ResourceVersion.FromProjectId(Id, Project.Platform, LoadDependencies:=False)
                    If Required.Loaders <> ModLoaders.None AndAlso Versions.Any AndAlso
                        Versions.All(Function(f) Not f.LoaderUnmarked AndAlso (f.ModLoaders And Required.Loaders) = 0) Then Continue For
                    Conflict = $"找不到前置资源 {Project.TranslatedName} 的对应文件。"
                    Continue For
                End If
                If Required.Pins.Count > 1 AndAlso Not Choice.Skip Then Conflict = $"多个 Mod 对 {Project.TranslatedName} 指定了不同的版本。"
                Updated.Add(Id, Choice)
            Next
            '相同要求复用同一个选择。连续两轮相同即已稳定，反复切换则是循环冲突
            Dim State As New HashSet(Of ResourceChoice)(Updated.Values)
            If State.SetEquals(Resolved.Values) Then Exit Do
            Resolved = Updated
            If Not Seen.Add(State) Then
                Conflict = "前置之间的版本要求相互冲突。"
                Exit Do
            End If
        Loop
        For Each Choice In Resolved.Values
            If Not Choice.Changed AndAlso Not Choice.Skip AndAlso (Choice.Pinned = "" OrElse Choice.Selected.Id = Choice.Pinned) Then Continue For
            Choice.PrepareFilters(IncludeDependencies:=True)
            Items.Add(Choice)
        Next
        If Conflict Is Nothing Then CheckInstalledMods(Mods)
    End Sub

    Private Sub CheckInstalledMods(Mods As List(Of LocalResourceFile))
        '被替换的 Mod 按新文件检查，其余已启用的 Mod 仍需满足原有的指定版本
        For Each Entry In Mods.Where(Function(m) m.IsEnabled AndAlso m.RequiredVersions.Any)
            If Items.Any(Function(c) c.Local Is Entry AndAlso Not c.Skip) Then Continue For
            For Each Item In Items.Where(Function(c) c.Changed)
                Dim Id = If(Item.Local?.ModrinthId, Item.Project.Id)
                Dim Pin = Entry.RequiredVersions.GetOrDefault(Id)
                If Pin = "" OrElse Pin = Item.Selected.Id Then Continue For
                If Item.Project.Platform = ResourcePlatforms.CurseForge Then
                    Dim PinnedFile = ResourceVersion.FromProjectId(Id, ResourcePlatforms.Modrinth, False).FirstOrDefault(Function(f) f.Id = Pin)
                    If PinnedFile Is Nothing OrElse PinnedFile.Hash = Item.Selected.Hash Then Continue For
                End If
                Conflict = $"{If(Entry.Project?.TranslatedName, Entry.Display)} 需要其他版本的 {Item.Project.TranslatedName}，请选择对应版本。"
                Return
            Next
        Next
    End Sub
End Class

'同一清单全部校验通过后再逐个安装，失败或取消时保留已完成的文件
Friend Class ResourceTransfer
    ''' <summary>
    ''' 清单中最终确认的文件选择，安装后用于更新本地 Mod 列表。
    ''' </summary>
    Public Choice As ResourceChoice
    Public Destination As String
    Public Original As String
    Public Download As NetFile

    Public Shared Sub Apply(Moves As List(Of ResourceTransfer), Cancel As Threading.CancellationToken)
        For Each Entry In Moves
            Cancel.ThrowIfCancellationRequested()
            Dim Destination = PathUtils.ForApi(Entry.Destination)
            Dim Source = PathUtils.ForApi(If(Entry.Download?.LocalPath, Entry.Original))
            If Entry.Original Is Nothing OrElse Entry.Download Is Nothing Then
                IO.File.Move(Source, Destination)
            ElseIf PathUtils.IsSame(Entry.Original, Entry.Destination) Then
                '替换成功后再回收旧文件，保留原文件名以便在回收站中查找
                Dim BackupFolder = Source & ".bak"
                Dim Backup = Path.Combine(BackupFolder, PathUtils.GetLastPart(Destination))
                DirectoryUtils.Create(BackupFolder)
                Try
                    IO.File.Replace(Source, Destination, Backup, True)
                    FileUtils.Delete(Backup, True)
                Finally
                    If DirectoryUtils.IsEmpty(BackupFolder) Then IO.Directory.Delete(BackupFolder)
                End Try
            Else
                IO.File.Move(Source, Destination)
                Try
                    FileUtils.Delete(Entry.Original, True)
                Catch
                    '旧版被占用时，避免同时加载两个版本的 Mod
                    If FileUtils.Exists(Entry.Original) Then IO.File.Move(Destination, Source)
                    Throw
                End Try
            End If
        Next
    End Sub

    Friend Shared Function GetInstalledMods(Moves As List(Of ResourceTransfer), VanillaVersion As String) As List(Of LocalResourceFile)
        Dim Installed As New List(Of LocalResourceFile)
        Dim Downloads As New List(Of LocalResourceFile)
        For Each Move In Moves
            Dim Item = Move.Choice
            Dim Entry As New LocalResourceFile(Move.Destination)
            Installed.Add(Entry)
            If Move.Download Is Nothing Then
                Entry.FromJson(Item.Local.ToJson()) '只启用文件，保留两站的识别结果
                Continue For
            End If
            Downloads.Add(Entry)
            Entry.Project = Item.Project
            Entry.ProjectVersion = Item.Selected
            If Item.Project.Platform = ResourcePlatforms.Modrinth Then
                Entry.ModrinthId = Item.Project.Id
                Entry.RequiredVersions = Item.Selected.Required.Where(Function(d) d.Value <> "").ToDictionary(Function(d) d.Key, Function(d) d.Value)
            Else
                Entry.CurseForgeId = Item.Project.Id
            End If
            '手选旧版后，仍可从同一加载器的文件中找到更新
            If Item.Selected.ModLoaders = ModLoaders.None Then Continue For
            Dim Latest = Item.Files.FirstOrDefault(Function(f) f.ModLoaders = Item.Selected.ModLoaders AndAlso
                f.FileGameVersions.Contains(VanillaVersion, StringComparer.OrdinalIgnoreCase))
            If Latest IsNot Nothing AndAlso Latest.ReleaseDate > Item.Selected.ReleaseDate AndAlso Latest.Hash <> Item.Selected.Hash Then Entry.UpdateFile = Latest
        Next
        LoadOtherPlatform(Downloads)
        Return Installed
    End Function

    Public Shared Sub Cleanup(Moves As List(Of ResourceTransfer))
        '组合任务先通知取消，等文件合并和当前文件替换结束后再清理、刷新列表
        SyncLock Moves
            For Each Entry In Moves
                If Entry.Download Is Nothing Then Continue For
                Try
                    SyncLock Entry.Download.LockChain
                        FileUtils.Delete(Entry.Download.LocalPath)
                    End SyncLock
                Catch ex As Exception
                    Logger.Warn(ex, $"清理下载缓存失败：{Entry.Download.LocalPath}")
                End Try
            Next
        End SyncLock
    End Sub
End Class
