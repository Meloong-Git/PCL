Public Module LocalResourceLoaders

    '加载 Mod 列表
    Public LocalResourceLoader As New LoaderTask(Of String, List(Of LocalResourceFile))("LocalResourceLoader", Sub(l) LocalResourceFileLoad(l, PageInstanceLeft.Instance.Version))
    Public Sub LocalResourceFileLoad(Loader As LoaderTask(Of String, List(Of LocalResourceFile)), Target As McVersion)
        Try
            If Loader Is LocalResourceLoader Then RunInUiWait(Sub() If FrmInstanceMod IsNot Nothing Then FrmInstanceMod.Load.ShowProgress = False)

            '等待 Mod 更新完成
            If PageInstanceMod.UpdatingInstanceModFolders.Contains(Loader.Input) Then
                Logger.Info($"等待 Mod 更新完成后才能继续加载 Mod 列表：{Loader.Input}")
                Try
                    If Loader Is LocalResourceLoader Then RunInUiWait(Sub() If FrmInstanceMod IsNot Nothing Then FrmInstanceMod.Load.Text = "正在更新 Mod")
                    Do Until Not PageInstanceMod.UpdatingInstanceModFolders.Contains(Loader.Input)
                        If Loader.IsCanceled Then Return
                        Thread.Sleep(100)
                    Loop
                Finally
                    If Loader Is LocalResourceLoader Then RunInUiWait(Sub() If FrmInstanceMod IsNot Nothing Then FrmInstanceMod.Load.Text = "正在加载 Mod 列表")
                End Try
                If Loader Is LocalResourceLoader Then LoaderFolderRun(Loader, Loader.Input, LoaderFolderRunType.UpdateOnly)
            End If

            '获取 Mod 文件夹下的可用文件列表
            Dim ByName As New Dictionary(Of String, LocalResourceFile)
            If DirectoryUtils.Exists(Loader.Input) Then
                For Each File In DirectoryUtils.EnumerateFiles(Loader.Input, True)
                    If Loader.IsCanceled Then Return
                    Dim Folder = PathUtils.RemoveLastPart(File)
                    If Not PathUtils.IsSame(Folder, Loader.Input) Then
                        '仅当 Forge 1.13- 且文件夹名与版本号相同时，才加载该子文件夹下的 Mod
                        If Not (Target.ModLoaders.HasFlagF(ModLoaders.Forge) AndAlso Target.Vanilla.Major < 13 AndAlso
                                PathUtils.GetLastPart(Folder) = $"1.{Target.Vanilla.Major}.{Target.Vanilla.Build}") Then
                            Continue For
                        End If
                    End If
                    Dim Entry As New LocalResourceFile(File)
                    Dim Name = Entry.EnabledName
                    If Not {"jar", "zip", "litemod"}.Contains(PathUtils.GetExtension(Name)) Then Continue For
                    '同时存在启用和禁用的同名文件时，优先保留启用的那份
                    Dim Existing = ByName.GetOrDefault(Name)
                    If Existing IsNot Nothing Then
                        Logger.Warn($"重复的 Mod 文件：{Existing.File.Name} 与 {Entry.File.Name}，已忽略 {If(Existing.IsEnabled, Entry, Existing).File.Name}")
                        If Existing.IsEnabled Then Continue For
                    End If
                    ByName(Name) = Entry
                Next
            End If

            Dim ModList = ByName.Values.OrderBy(Function(m) m.File.Name).ToList
            Logger.Info($"共发现 {ModList.Count} 个 Mod")
            If Loader.IsCanceled Then Return
            Loader.Output = ModList

            '管理页逐项更新，下载页需要等识别完成才能判断安装状态
            If Loader Is LocalResourceLoader Then
                LocalResourceOnlineLoader.Start((ModList, Target), IsForceRestart:=True)
            Else
                Dim Online As New LoaderTask(Of (ModList As List(Of LocalResourceFile), Target As McVersion), Integer)("社区资源 Mod 识别", AddressOf LocalResourceOnlineLoad)
                Online.WaitForExit((ModList, Target))
            End If

        Catch ex As Exception
            Logger.Warn(ex, "Mod 列表加载失败")
            Throw
        End Try
    End Sub

    Private ReadOnly CacheLock As New Object
    Private Function ReadModCache(Path As String) As JObject
        Try
            Dim Content = FileUtils.TryReadAsString(Path)
            If Not String.IsNullOrWhiteSpace(Content) Then
                Dim Cache As JObject = Content.DeserializeJson()
                If Cache.Value(Of Integer)("version") = Versions.LocalModCacheVersion Then Return Cache
                Logger.Warn("本地 Mod 信息缓存版本已过期，将弃用这些缓存信息")
            End If
        Catch ex As Exception
            Logger.Warn(ex, "读取本地 Mod 信息缓存失败，已重置")
        End Try
        Return New JObject From {{"version", Versions.LocalModCacheVersion}}
    End Function

    Private Function GetModrinthVersions(Mods As List(Of LocalResourceFile)) As JObject
        Dim Hashes = Mods.Select(Function(m) m.ModrinthHash)
        Return DlModRequest("https://api.modrinth.com/v2/version_files", HttpMethod.Post,
            $"{{""hashes"": [""{Hashes.Join(""",""")}""], ""algorithm"": ""sha1""}}", "application/json")
    End Function
    Private Function MatchModrinthFile(Entry As LocalResourceFile, Data As JToken) As ResourceVersion
        If Data Is Nothing Then Return Nothing
        Dim File = ResourceVersion.FromPlatformJson(Data, ResourceTypes.Mod)
        If File.Hash <> Entry.ModrinthHash Then Return Nothing
        Entry.ModrinthId = Data("project_id").ToString
        Entry.RequiredVersions = File.Required.Where(Function(d) d.Value <> "").ToDictionary(Function(d) d.Key, Function(d) d.Value)
        Return File
    End Function
    Private Function GetCurseForgeMatches(Hashes As IEnumerable(Of UInteger)) As JContainer
        Return DlModRequest("https://api.curseforge.com/v1/fingerprints/432", HttpMethod.Post,
            $"{{""fingerprints"": [{Hashes.Join(",")}]}}", "application/json")("data")("exactMatches")
    End Function

    '同一批下载来自同一平台，只需向另一站查询项目 ID 和指定的前置版本
    Friend Sub LoadOtherPlatform(Mods As List(Of LocalResourceFile))
        If Not Mods.Any Then Return
        If Mods(0).Project.Platform = ResourcePlatforms.CurseForge Then
            Dim Versions = GetModrinthVersions(Mods)
            For Each Entry In Mods
                MatchModrinthFile(Entry, Versions(Entry.ModrinthHash))
            Next
        Else
            For Each Project In GetCurseForgeMatches(Mods.Select(Function(m) m.CurseForgeHash))
                Dim Hash As UInteger = Project("file")("fileFingerprint")
                For Each Entry In Mods
                    If Entry.CurseForgeHash = Hash Then Entry.CurseForgeId = Project("id")
                Next
            Next
        End If
    End Sub

    '联网加载 Mod 详情
    Private ReadOnly LocalResourceOnlineLoader As New LoaderTask(Of (ModList As List(Of LocalResourceFile), Target As McVersion), Integer)("LocalResourceOnlineLoader", AddressOf LocalResourceOnlineLoad)
    Private Sub LocalResourceOnlineLoad(Loader As LoaderTask(Of (ModList As List(Of LocalResourceFile), Target As McVersion), Integer))
        If Not Loader.Input.ModList.Any Then Return
        Dim Mods As New List(Of LocalResourceFile)
        Dim CachePath = PathTemp & "Cache\LocalMod.json"
        Dim Cache = ReadModCache(CachePath)
        Dim ModLoaders = Loader.Input.Target.ModLoaders
        '此处不应向下扩展检查的 MC 小版本，例如 Mod 在更新 1.16.5 后，对早期的 1.16.2 版本发布了修补补丁，这会导致 PCL 将 1.16.5 版本的 Mod 降级到 1.16.2
        Dim VanillaVersion = Loader.Input.Target.VanillaName
        'WriteIni 每次都要重写整个文件，首次扫描时按平台批量保存新算出的哈希
        Dim NewHashes As New Dictionary(Of String, String)
        '读取缓存，获取需要更新的 Mod 列表
        For Each ModEntry As LocalResourceFile In Loader.Input.ModList
            If Loader.IsCanceled Then Return
            If ModEntry.File.Length > Integer.MaxValue Then '#8976
                Logger.Info($"文件过大，跳过联网获取 Mod 信息：{ModEntry.File.Name}")
                Continue For
            End If
            Dim Cached = Cache(ModEntry.GetModrinthHash(NewHashes) & VanillaVersion & ModLoaders)
            If Cached IsNot Nothing Then
                'RequiredVersions 为空字典表示未指定前置版本，缺少该字段则需联网确认
                '旧缓存没有记录各站是否有更新，重新查询时不应合并上一次的更新文件
                Dim ReuseUpdates = Cached.Value(Of Boolean)("OnlineDataLoaded") AndAlso Cached("RequiredVersions") IsNot Nothing AndAlso
                    (Cached("UpdateFile") Is Nothing OrElse Cached("UpdateSources") IsNot Nothing) AndAlso
                    Date.Now - Cached("Project")("CacheTime").ToObject(Of Date) < TimeSpan.FromHours(6)
                ModEntry.FromJson(Cached, ReuseUpdates)
                If ReuseUpdates Then Continue For
            End If
            Mods.Add(ModEntry)
        Next
        SyncLock CacheLock
            WriteIni(PathTemp & "Cache\ModHash.ini", NewHashes)
        End SyncLock
        Logger.Info($"有 {Mods.Where(Function(m) m.Project Is Nothing).Count} 个 Mod 需要联网获取信息，{Mods.Where(Function(m) m.Project IsNot Nothing).Count} 个 Mod 需要更新信息")
        If Not Mods.Any Then Return
        '开始网络获取
        Logger.Info($"正在检查 Mod 信息的版本：{VanillaVersion}，加载器 {ModLoaders}")
        Dim EndedThreadCount As Integer = 0, IsFailed As Boolean = False
        Dim CurrentTaskThread As Thread = Thread.CurrentThread
        '从 Modrinth 获取信息
        RunInNewThread(
        Sub()
            Try
                '步骤 1：获取 Hash 与对应的工程 ID
                Dim ModrinthVersion = GetModrinthVersions(Mods)
                Logger.Info($"从 Modrinth 获取到 {ModrinthVersion.Count} 个本地 Mod 的对应信息")
                '步骤 2：尝试读取工程信息缓存，构建其他 Mod 的对应关系
                If ModrinthVersion.Count = 0 Then Return
                Dim ModrinthMapping As New Dictionary(Of String, List(Of LocalResourceFile))
                Dim ModrinthLoaders As New Dictionary(Of LocalResourceFile, List(Of String))
                For Each Entry In Mods
                    Dim VersionJson = ModrinthVersion(Entry.ModrinthHash)
                    Dim File = MatchModrinthFile(Entry, VersionJson)
                    If File Is Nothing Then Continue For
                    Dim Cached As ResourceProject = Nothing
                    If Entry.Project Is Nothing AndAlso ResourceProject.Cache.TryGetValue(Entry.ModrinthId, Cached) Then Entry.Project = Cached
                    ModrinthMapping.AddIntoValueCollection(Entry.ModrinthId, Entry)
                    '记录对应的 ProjectVersion
                    ModrinthLoaders(Entry) = VersionJson("loaders").Select(Function(l) l.ToString.Lower).Distinct.Ordered.ToList
                    If Entry.ProjectVersion Is Nothing OrElse Entry.ProjectVersion.ReleaseDate < File.ReleaseDate Then
                        Entry.ProjectVersion = File
                    Else
                        Entry.ProjectVersion.Version = File.Version '使用来自 Modrinth 的版本号
                    End If
                Next
                If Loader.IsCanceledWithThread(CurrentTaskThread) Then Return
                Logger.Info($"需要从 Modrinth 获取 {ModrinthMapping.Count} 个本地 Mod 的工程信息")
                '步骤 3：获取工程信息
                If Not ModrinthMapping.Any() Then Return
                Dim ModrinthProject As JArray = DlModRequest(
                    $"https://api.modrinth.com/v2/projects?ids=[""{ModrinthMapping.Keys.Join(""",""")}""]")
                For Each ProjectJson In ModrinthProject
                    Dim Project As New ResourceProject(ProjectJson)
                    For Each Entry In ModrinthMapping(Project.Id)
                        Entry.Project = Project
                    Next
                Next
                Logger.Info($"已从 Modrinth 获取本地 Mod 信息，继续获取更新信息")
                '步骤 4：获取更新信息
                Dim UpdateData As String = ModrinthMapping.Values.SelectMany(Function(files) files).
                    Select(Function(m) $"{{""hash"": ""{m.ModrinthHash}"", ""loaders"": [""{ModrinthLoaders(m).Join(""",""")}""], ""game_versions"": [""{VanillaVersion}""]}}").
                    Join(",")
                Dim ModrinthUpdate As JObject = DlModRequest("https://api.modrinth.com/v2/version_files/update_individual", HttpMethod.Post,
                    $"{{""algorithm"": ""sha1"", ""hashes"": [{UpdateData}]}}", "application/json")
                For Each Entry In Mods
                    Dim UpdateJson = ModrinthUpdate(Entry.ModrinthHash)
                    If UpdateJson Is Nothing OrElse Entry.ProjectVersion Is Nothing Then Continue For
                    Dim UpdateFile = ResourceVersion.FromPlatformJson(UpdateJson, ResourceTypes.Mod)
                    If Not UpdateFile.DownloadAvailable Then Continue For
                    Dim UpdateLoaders = UpdateJson("loaders").Select(Function(l) l.ToString.Lower).Distinct.Ordered.ToList
                    If Not UpdateLoaders.SequenceEqual(ModrinthLoaders(Entry)) Then Continue For
                    Logger.Trace(Function() $"本地文件 {Entry.ProjectVersion.FileName} 在 Modrinth 上的最新版为 {UpdateFile.FileName}")
                    If Not Entry.TryRecordUpdate(UpdateFile, ResourcePlatforms.Modrinth) Then Continue For
                    '设置更新日志与更新文件
                    Dim Changelog = $"https://modrinth.com/mod/{UpdateJson("project_id")}/changelog?g={VanillaVersion}"
                    If Entry.UpdateFile IsNot Nothing AndAlso UpdateFile.Hash = Entry.UpdateFile.Hash Then '合并
                        Entry.ChangelogUrls.Add(Changelog)
                        UpdateFile.DownloadUrls.AddRange(Entry.UpdateFile.DownloadUrls) '合并下载源
                        Entry.UpdateFile = UpdateFile '优先使用 Modrinth 的文件
                    ElseIf Entry.UpdateFile Is Nothing OrElse UpdateFile.ReleaseDate >= Entry.UpdateFile.ReleaseDate Then '替换
                        Entry.ChangelogUrls = New List(Of String) From {Changelog}
                        Entry.UpdateFile = UpdateFile
                    End If
                Next
                Logger.Info($"从 Modrinth 获取本地 Mod 信息结束")
            Catch ex As Exception
                Logger.Warn(ex, "从 Modrinth 获取本地 Mod 信息失败")
                IsFailed = True
            Finally
                Interlocked.Increment(EndedThreadCount)
            End Try
        End Sub, "Mod List Detail Loader Modrinth")
        '从 CurseForge 获取信息
        RunInNewThread(
        Sub()
            Try
                '步骤 1：获取 Hash 与对应的工程 ID
                Dim Hashes As New List(Of UInteger)
                NewHashes.Clear()
                For Each Entry In Mods
                    Hashes.Add(Entry.GetCurseForgeHash(NewHashes))
                    If Loader.IsCanceledWithThread(CurrentTaskThread) Then Return
                Next
                SyncLock CacheLock
                    WriteIni(PathTemp & "Cache\ModHash.ini", NewHashes)
                End SyncLock
                Dim CurseForgeRaw = GetCurseForgeMatches(Hashes)
                Logger.Info($"从 CurseForge 获取到 {CurseForgeRaw.Count} 个本地 Mod 的对应信息")
                If Not CurseForgeRaw.Any() Then Return

                '步骤 2：尝试读取工程信息缓存，构建其他 Mod 的对应关系
                Dim ProjectIdToLocalFiles As New Dictionary(Of Integer, List(Of LocalResourceFile))
                Dim CurseForgeLoaders As New Dictionary(Of LocalResourceFile, ModLoaders)
                For Each Project In CurseForgeRaw
                    Dim ProjectId = Project("id").ToString
                    Dim Hash As UInteger = Project("file")("fileFingerprint")
                    For Each Entry In Mods
                        If Entry.CurseForgeHash <> Hash Then Continue For
                        Dim File = ResourceVersion.FromPlatformJson(Project("file"), ResourceTypes.Mod)
                        Entry.CurseForgeId = ProjectId
                        Dim Cached As ResourceProject = Nothing
                        If Entry.Project Is Nothing AndAlso ResourceProject.Cache.TryGetValue(ProjectId, Cached) Then Entry.Project = Cached
                        ProjectIdToLocalFiles.AddIntoValueCollection(ProjectId, Entry)
                        '记录对应的 ProjectVersion
                        CurseForgeLoaders(Entry) = File.ModLoaders
                        If Entry.ProjectVersion Is Nothing OrElse Entry.ProjectVersion.ReleaseDate < File.ReleaseDate Then Entry.ProjectVersion = File
                    Next
                Next
                If Loader.IsCanceledWithThread(CurrentTaskThread) Then Return
                Logger.Info($"需要从 CurseForge 获取 {ProjectIdToLocalFiles.Count} 个本地 Mod 的工程信息")
                If Not ProjectIdToLocalFiles.Any() Then Return

                '步骤 3：获取工程信息
                Dim CurseForgeProject = DlModRequest("https://api.curseforge.com/v1/mods", HttpMethod.Post,
                    $"{{""modIds"": [{ProjectIdToLocalFiles.Keys.Join(",")}]}}", "application/json")("data")
                Dim UpdateFileIds As New Dictionary(Of Integer, List(Of LocalResourceFile)) 'FileId -> 本地 Mod 文件列表
                Dim FileIdToProjectSlug As New Dictionary(Of Integer, String)
                For Each ProjectJson In CurseForgeProject
                    If ProjectJson("isAvailable") IsNot Nothing AndAlso Not ProjectJson("isAvailable").ToObject(Of Boolean) Then Continue For
                    '设置 Entry 中的工程信息
                    Dim Project As New ResourceProject(ProjectJson)
                    For Each LocalFile In ProjectIdToLocalFiles(Project.Id) '倒查防止 CurseForge 返回的内容有漏
                        If LocalFile.Project?.Platform = ResourcePlatforms.Modrinth Then
                            LocalFile.Project = LocalFile.Project '再次触发修改事件
                        Else
                            LocalFile.Project = Project
                        End If
                        '查找可能有版本更新的文件列表
                        Dim LatestFiles = ProjectJson("latestFilesIndexes").Where(
                        Function(Entry)
                            'Mod Loader 匹配
                            Dim EntryLoader As ModLoaders = If(Entry("modLoader") Is Nothing, ModLoaders.None,
                                Resource.FromCurseForgeModLoaderType(Entry("modLoader").ToObject(Of Integer)))
                            If CurseForgeLoaders(LocalFile) = ModLoaders.None Then
                                If EntryLoader <> ModLoaders.None Then Return False
                            ElseIf Not CurseForgeLoaders(LocalFile).HasFlagF(EntryLoader) Then
                                Return False
                            End If
                            'MC 版本匹配
                            Dim EntryVersion As String = Entry("gameVersion")
                            Return EntryVersion IsNot Nothing AndAlso EntryVersion = VanillaVersion
                        End Function)
                        For Each Entry In LatestFiles
                            Dim FileId = Entry("fileId").ToObject(Of Integer)
                            UpdateFileIds.AddIntoValueCollection(FileId, LocalFile)
                            FileIdToProjectSlug(FileId) = Project.Slug
                        Next
                    Next
                Next
                Logger.Info($"已从 CurseForge 获取本地 Mod 信息，需要获取 {UpdateFileIds.Count} 个用于检查更新的文件信息")
                If Not UpdateFileIds.Any() Then Return

                '步骤 4：获取更新文件信息
                Dim CurseForgeFiles = DlModRequest("https://api.curseforge.com/v1/mods/files", HttpMethod.Post,
                                    $"{{""fileIds"": [{UpdateFileIds.Keys.Join(",")}]}}", "application/json")("data")
                Dim UpdateFiles As New Dictionary(Of LocalResourceFile, ResourceVersion)
                For Each FileJson In CurseForgeFiles
                    Dim File = ResourceVersion.FromPlatformJson(FileJson, ResourceTypes.Mod)
                    If Not File.DownloadAvailable Then Continue For
                    For Each Entry As LocalResourceFile In UpdateFileIds(File.Id)
                        If File.ModLoaders <> CurseForgeLoaders(Entry) Then
                            Logger.Warn($"从 CurseForge 获取到的更新文件 {File.FileName} 加载器为 {File.ModLoaders}，与本地文件 {Entry.File.Name} 的加载器 {CurseForgeLoaders(Entry)} 不一致，已忽略", LogBehavior.None)
                            Continue For
                        End If
                        If UpdateFiles.ContainsKey(Entry) AndAlso UpdateFiles(Entry).ReleaseDate >= File.ReleaseDate Then Continue For
                        UpdateFiles(Entry) = File
                    Next
                Next
                For Each Pair In UpdateFiles
                    Dim Entry As LocalResourceFile = Pair.Key
                    Dim UpdateFile As ResourceVersion = Pair.Value
                    Logger.Trace(Function() $"本地文件 {Entry.ProjectVersion.FileName} 在 CurseForge 上的最新版为 {UpdateFile.FileName}")
                    If Not Entry.TryRecordUpdate(UpdateFile, ResourcePlatforms.CurseForge) Then Continue For
                    '设置更新日志与更新文件
                    If Entry.UpdateFile IsNot Nothing AndAlso UpdateFile.Hash = Entry.UpdateFile.Hash Then '合并
                        Entry.ChangelogUrls.Add($"https://www.curseforge.com/minecraft/mc-mods/{FileIdToProjectSlug(UpdateFile.Id)}/files/{UpdateFile.Id}")
                        Entry.UpdateFile.DownloadUrls.AddRange(UpdateFile.DownloadUrls) '合并下载源
                    ElseIf Entry.UpdateFile Is Nothing OrElse UpdateFile.ReleaseDate > Entry.UpdateFile.ReleaseDate Then '替换
                        Entry.ChangelogUrls = New List(Of String) From {$"https://www.curseforge.com/minecraft/mc-mods/{FileIdToProjectSlug(UpdateFile.Id)}/files/{UpdateFile.Id}"}
                        Entry.UpdateFile = UpdateFile
                    End If
                Next

                Logger.Info($"从 CurseForge 获取 Mod 更新信息结束")
            Catch ex As Exception
                Logger.Warn(ex, "从 CurseForge 获取本地 Mod 信息失败")
                IsFailed = True
            Finally
                Interlocked.Increment(EndedThreadCount)
            End Try
        End Sub, "Mod List Detail Loader CurseForge")
        '等待线程结束
        Do Until EndedThreadCount = 2
            Thread.Sleep(10)
            If Loader.IsCanceled Then Return
        Loop
        '保存缓存
        Mods = Mods.Where(Function(m) m.Project IsNot Nothing).ToList()
        Logger.Info($"联网获取本地 Mod 信息完成，为 {Mods.Count} 个 Mod 更新缓存")
        If Not Mods.Any() OrElse Loader.IsCanceled Then Return
        '联网期间其他版本可能已完成扫描，只把本次识别的条目合并到最新缓存
        SyncLock CacheLock
            Cache = ReadModCache(CachePath)
            For Each Entry In Mods
                Entry.OnlineDataLoaded = Not IsFailed
                Cache(Entry.ModrinthHash & VanillaVersion & ModLoaders) = Entry.ToJson()
            Next
            FileUtils.WriteAtomic(CachePath, Cache.ToString(If(ModeDebug, Formatting.Indented, Formatting.None)))
        End SyncLock
        '刷新边栏
        If Loader.IsCanceled OrElse Loader IsNot LocalResourceOnlineLoader Then Return
        If FrmInstanceMod?.Filter = PageInstanceMod.FilterType.CanUpdate Then
            RunInUi(Sub() FrmInstanceMod?.RefreshUI()) '同步 “可更新” 列表 (#4677)
        Else
            RunInUi(Sub() FrmInstanceMod?.RefreshBars())
        End If
    End Sub

End Module
