''' <summary>
''' 社区资源的单个可下载版本。
''' </summary>
Public Class ResourceVersion

    '基础字段

    ''' <summary>
    ''' 用于唯一性鉴别该版本的 ID。CurseForge 中为 123456 的大整数，Modrinth 中为英文乱码的 Version 字段。
    ''' </summary>
    Public Id As String
    ''' <summary>
    ''' 该版本所对应的单一资源类别。
    ''' </summary>
    Public ResourceType As ResourceTypes

    '描述性字段

    ''' <summary>
    ''' 版本描述名。
    ''' 并非文件名或版本号，是由上传者完全自定义的字段。
    ''' </summary>
    Public Display As String
    ''' <summary>
    ''' 发布时间。
    ''' </summary>
    Public ReleaseDate As Date
    ''' <summary>
    ''' 下载量计数。
    ''' 注意，仅为一个平台的计数，无法反映多平台加起来的下载量，且 CurseForge 可能错误地返回 0。
    ''' </summary>
    Public DownloadCount As Integer
    ''' <summary>
    ''' 版本号。
    ''' 不一定是标准格式。CurseForge 默认为 Nothing。
    ''' </summary>
    Public Version As String
    ''' <summary>
    ''' 所有支持的 Mod 加载器列表。可能为 <see cref="ModLoaders.None"/>。
    ''' </summary>
    Public ModLoaders As ModLoaders = ModLoaders.None
    Friend LoaderUnmarked As Boolean '平台未标注且无法从扩展名识别，供手动选择
    ''' <summary>
    ''' 支持的游戏版本列表。类型包括："26.1.5"，"26.1"，"26.1 预览版"，"1.18.5"，"1.18"，"1.18 预览版"，"21w15a"，"未知版本"。
    ''' </summary>
    Public GameVersions As List(Of String)
    ''' <summary>
    ''' 筛选文件时使用的游戏版本号列表。与 <see cref="GameVersions"/> 不同，保留各个预览版的原始版本号。
    ''' </summary>
    Public FileGameVersions As List(Of String)

    ''' <summary>
    ''' 发布状态。
    ''' </summary>
    Public ReleaseType As ReleaseTypes
    ''' <summary>
    ''' 发布状态的友好描述。
    ''' 例如："正式版"，"Beta 版"。
    ''' </summary>
    Public ReadOnly Property ReleaseTypeDisplay As String
        Get
            Select Case ReleaseType
                Case ReleaseTypes.Release
                    Return "正式版"
                Case ReleaseTypes.Beta
                    Return If(ModeDebug, "Beta 版", "测试版")
                Case Else
                    Return If(ModeDebug, "Alpha 版", "早期测试版")
            End Select
        End Get
    End Property
    Public Enum ReleaseTypes
        'https://docs.curseforge.com/rest-api/#tocS_FileReleaseType
        Release = 1
        Beta = 2
        Alpha = 3
    End Enum

    '下载信息

    ''' <summary>
    ''' 下载信息是否可用。
    ''' </summary>
    Public ReadOnly Property DownloadAvailable As Boolean
        Get
            Return FileName IsNot Nothing AndAlso DownloadUrls IsNot Nothing
        End Get
    End Property
    ''' <summary>
    ''' 文件名。
    ''' </summary>
    Public FileName As String = Nothing
    ''' <summary>
    ''' 对应文件的所有可能的下载 URL。
    ''' </summary>
    Public DownloadUrls As List(Of String)
    ''' <summary>
    ''' 对应文件的 SHA1 或 MD5。固定为小写。
    ''' </summary>
    Public Hash As String = Nothing
    ''' <summary>
    ''' 文件大小。不可用时为 -1。
    ''' </summary>
    Public Size As Integer = -1
    ''' <summary>
    ''' 已获取项目信息、可在详情页展示的前置 ID。
    ''' </summary>
    Public Dependencies As New List(Of String)
    ''' <summary>
    ''' 该版本的必需前置。键为前置项目 ID，值为作者指定的文件 ID，未指定文件时为 Nothing。
    ''' </summary>
    Public ReadOnly Required As New Dictionary(Of String, String)
    ''' <summary>
    ''' 判断文件是否符合指定的资源类型。选择全部类型时排除服务端插件，选择光影包或资源包时不限制文件类型。
    ''' </summary>
    Public Function MatchesType(Type As ResourceTypes) As Boolean
        If Type = ResourceTypes.Any Then Return ResourceType <> ResourceTypes.Plugin
        '原版光影也能以资源包格式发布（#6473）
        Return ResourceType = Type OrElse Type = ResourceTypes.Shader OrElse Type = ResourceTypes.ResourcePack
    End Function
    ''' <summary>
    ''' 判断文件是否同时满足游戏版本和加载器的筛选条件。每项条件选了多个值时，匹配其中任意一个即可。
    ''' </summary>
    ''' <param name="Games">要匹配的游戏版本号。空数组表示不限版本。</param>
    ''' <param name="Loaders">要匹配的 Mod 加载器。<see cref="ModLoaders.None"/> 表示不限加载器。</param>
    Public Function Matches(Games As String(), Loaders As ModLoaders) As Boolean
        Return (Not Games.Any OrElse FileGameVersions.Intersect(Games, StringComparer.OrdinalIgnoreCase).Any) AndAlso
            (Loaders = ModLoaders.None OrElse (ModLoaders And Loaders) <> 0)
    End Function

    '初始化

    ''' <summary>
    ''' 从平台 API 返回的 JSON 中初始化实例。若出错会抛出异常。
    ''' </summary>
    Public Shared Function FromPlatformJson(Data As JObject, ExpectedResourceType As ResourceTypes) As ResourceVersion
        Dim Result As New ResourceVersion
        With Result
            .ResourceType = ExpectedResourceType
            Dim Unmarked As Boolean
            If Data.ContainsKey("gameId") Then
#Region "CurseForge"
                '简单信息
                .Id = Data("id")
                .Display = Data("displayName").ToString.Replace("	", "").Trim(" ")
                .Version = Nothing
                .ReleaseDate = Data("fileDate")
                .ReleaseType = CType(Data("releaseType").ToObject(Of Integer), ReleaseTypes)
                .DownloadCount = Data("downloadCount")
                .FileName = Data("fileName")
                .Size = Data("fileLength")
                If .Size = 0 Then .Size = -1 'CurseForge 可能错误地返回 0 尺寸（#9104）
                .Hash = CType(Data("hashes"), JArray).ToList.FirstOrDefault(Function(s) s("algo").ToObject(Of Integer) = 1)?("value")?.ToString().Lower()
                If .Hash Is Nothing Then .Hash = CType(Data("hashes"), JArray).ToList.FirstOrDefault(Function(s) s("algo").ToObject(Of Integer) = 2)?("value")?.ToString().Lower()
                'DownloadAddress
                Dim Url = Data("downloadUrl").ToString
                If Url = "" Then Url = $"https://edge.forgecdn.net/files/{CInt(.Id) \ 1000}/{CInt(.Id) Mod 1000}/{ .FileName}"
                .DownloadUrls = ParseCurseForgeDownloadUrls(Url.Replace(.FileName, StringUtils.UrlEscape(.FileName))) '对脑残 CurseForge 的下载地址进行多种修正
                .DownloadUrls.Add(DlSourceModGet(Url)) '添加镜像源；注意 MCIM 源不支持 URL 编码后的文件名，必须传入 URL 编码前的文件名
                .DownloadUrls = .DownloadUrls.Distinct.ToList '最终去重
                'Dependencies
                If Data.ContainsKey("dependencies") Then
                    For Each Dependency In Data("dependencies")
                        If Dependency("relationType").ToObject(Of Integer) = 3 Then .Required(Dependency("modId").ToString) = Nothing
                    Next
                End If
                'GameVersions
                Dim RawVersions As List(Of String) = Data("gameVersions").Select(Function(t) t.ToString.Trim.Lower).ToList
                .FileGameVersions = RawVersions.Where(Function(v) McVersion.IsStandardFormat(v) OrElse v.RegexCheck("^[0-9]{2}w[0-9]{2}[a-z]$")).ToList
                .GameVersions = .FileGameVersions.Where(Function(v) v.Contains(".")).
                    Select(Function(v) v.Replace("-snapshot", " 预览版")).Distinct.ToList
                'ModLoaders
                .ModLoaders = Resource.ParseModLoaders(RawVersions)
                'CurseForge 的加载器标签（68441）也包括 PCL 不支持的 Rift 等
                Unmarked = If(Data("sortableGameVersions")?.Any(),
                    Not Data("sortableGameVersions").Any(Function(v) v.Value(Of Integer)("gameVersionTypeId") = 68441),
                    RawVersions.All(Function(v) .FileGameVersions.Contains(v) OrElse v = "client" OrElse v = "server"))
#End Region
            Else
#Region "Modrinth"
                '简单信息
                .Id = Data("id")
                .Display = Data("name").ToString.Replace("	", "").Trim(" ")
                .Version = Data("version_number")
                .ReleaseDate = Data("date_published")
                .ReleaseType = If(Data("version_type").ToString = "release", ReleaseTypes.Release, If(Data("version_type").ToString = "beta", ReleaseTypes.Beta, ReleaseTypes.Alpha))
                .DownloadCount = Data("downloads")
                If CType(Data("files"), JArray).Any() Then '可能为空
                    Dim File = If(Data("files").FirstOrDefault(Function(f) f.Value(Of Boolean)("primary")), Data("files")(0))
                    .FileName = File("filename")
                    .DownloadUrls = New List(Of String) From {File("url"), DlSourceModGet(File("url"))}.Distinct.ToList '同时添加了镜像源
                    .Size = File("size")
                    .Hash = File("hashes")("sha1")?.ToString.Lower()
                End If
                '类别与 Loaders
                '结果可能混杂着 Mod、数据包和服务端插件（#8377）
                Dim RawLoaders As List(Of String) = Data("loaders").Select(Function(v) v.ToString).ToList
                .ModLoaders = Resource.ParseModLoaders(RawLoaders)
                Unmarked = Not RawLoaders.Any
                If .ResourceType.HasFlagF(ResourceTypes.Mod) OrElse .ResourceType.HasFlagF(ResourceTypes.DataPack) Then
                    If RawLoaders.Intersect({"bukkit", "folia", "paper", "purpur", "spigot"}).Any() Then .ResourceType = ResourceTypes.Plugin 'Veinminer Enchantment 同时支持服务端与 Fabric
                    If RawLoaders.Contains("datapack") Then .ResourceType = ResourceTypes.DataPack
                    If .ModLoaders <> ModLoaders.None Then .ResourceType = ResourceTypes.Mod
                ElseIf .ResourceType = ResourceTypes.Shader AndAlso RawLoaders.Contains("vanilla") Then
                    .ResourceType = ResourceTypes.ResourcePack '原版光影作为资源包加载
                End If
                'Dependencies
                If Data.ContainsKey("dependencies") Then
                    For Each Dependency In Data("dependencies")
                        Dim ProjectId = CStr(Dependency("project_id"))
                        If Dependency("dependency_type") = "required" AndAlso ProjectId <> "" Then .Required(ProjectId) = CStr(Dependency("version_id"))
                    Next
                End If
                'GameVersions
                .FileGameVersions = Data("game_versions").Select(Function(t) t.ToString.Trim.Lower).ToList
                .GameVersions = .FileGameVersions.Where(Function(v) v.Contains(".")).
                    Select(Function(v) If(v.Contains("-"), v.BeforeFirst("-") & " 预览版", If(v.StartsWithF("b1."), "远古版本", v))).Distinct.ToList
#End Region
            End If
            If .ResourceType = ResourceTypes.Mod AndAlso .ModLoaders = ModLoaders.None AndAlso Unmarked Then
                If .FileName?.EndsWithF(".litemod", True) Then
                    .ModLoaders = ModLoaders.LiteLoader
                Else
                    .LoaderUnmarked = True
                End If
            End If
            If .GameVersions.Count > 1 Then
                .GameVersions = .GameVersions.SortByComparison(AddressOf McUtils.CompareVersionGE).ToList
                If .ResourceType = ResourceTypes.ModPack Then .GameVersions = New List(Of String) From { .GameVersions(0)} '整合包只显示一个版本
            ElseIf Not .GameVersions.Any Then
                .GameVersions = .FileGameVersions.Where(Function(v) v.RegexCheck("[0-9]{2}w[0-9]{2}[a-z]")).ToList
                If Not .GameVersions.Any Then .GameVersions.Add("未知版本")
            End If
        End With
        Return Result
    End Function
    ''' <summary>
    ''' 从项目 ID 获取其下的全部版本列表，并获取其前置项目信息。
    ''' </summary>
    Public Shared Function FromProjectId(ProjectId As String, Platform As ResourcePlatforms, Optional LoadDependencies As Boolean = True) As List(Of ResourceVersion)
        If Not Platform.Flags.IsSingle Then Throw New ArgumentException($"必须指定单一平台，当前值为 {Platform}")
        '获取项目对象的文件列表
        Dim Result = ProjectFilesCache.GetOrDefault(ProjectId)
        If Result Is Nothing Then
            Dim TargetProject = ResourceProject.FromProjectId(ProjectId, Platform)
            Logger.Info($"开始获取项目版本列表：{ProjectId}")
            Dim ResultJsonArray As JArray = Nothing
            If Platform = ResourcePlatforms.CurseForge Then
                For RetryCount As Integer = 0 To 2
                    Dim ResultJson As JObject = DlModRequest($"https://api.curseforge.com/v1/mods/{ProjectId}/files?pageSize=" &
                    (10000 + RetryCount)) '每次重试多请求一个文件，以避免触发 CDN 缓存
                    'HMCL 一次性请求了 10000 个文件，虽然不知道会不会出问题但先这样吧……（#5522）
                    If ResultJson("pagination")("resultCount").ToObject(Of Integer) = ResultJson("pagination")("totalCount").ToObject(Of Integer) Then
                        ResultJsonArray = ResultJson("data")
                        Exit For
                    ElseIf RetryCount < 2 Then
                        Logger.Warn($"CurseForge 返回的资源版本列表存在缺失，即将进行第 {RetryCount + 1} 次重试") '#6224
                        Logger.Info($"返回的原始内容如下：{vbCrLf}{ResultJson}")
                    Else
                        Logger.Info($"CurseForge 返回的资源版本列表存在缺失，返回的原始内容如下：{vbCrLf}{ResultJson}")
                        Throw New Exception("CurseForge 返回的资源版本列表存在缺失")
                    End If
                Next
            Else 'Modrinth
                ResultJsonArray = DlModRequest($"https://api.modrinth.com/v2/project/{ProjectId}/version?include_changelog=false")
            End If
            Result = ResultJsonArray.Select(Function(a) FromPlatformJson(a, TargetProject.Types)).
                Where(Function(a) a.DownloadAvailable).
                DistinctBy(Function(a) a.Id).ToList 'CurseForge 可能会重复返回相同项（#1330）
            ProjectFilesCache(ProjectId) = Result
        End If
        If Not LoadDependencies Then Return Result
        '详情页不显示 Fabric API、Quilt API 和项目本身
        Dim Dependencies = Result.SelectMany(Function(f) f.Required.Keys).
            Except(If(Platform = ResourcePlatforms.CurseForge, {"306612", "634179", ProjectId}, {"P7dR8mSH", "qvIfYCYJ", ProjectId})).ToList
        If Dependencies.Any Then
            Logger.Info($"项目 {ProjectId} 中需要加载的前置：{Dependencies.Join("，")}")
            Dim Loaded As New HashSet(Of String)(ResourceProject.FromProjectIds(Dependencies, Platform).Select(Function(p) p.Id))
            For Each File In Result
                File.Dependencies = File.Required.Keys.Where(Function(id) Loaded.Contains(id)).ToList
            Next
        End If
        Return Result
    End Function
    ''' <summary>
    ''' 项目 ID 对应的版本信息的缓存。不会保存到文件。
    ''' </summary>
    Protected Friend Shared ProjectFilesCache As New ConcurrentDictionary(Of String, List(Of ResourceVersion))

    '序列化

    ''' <summary>
    ''' 从缓存 JSON 读取字段数据。
    ''' </summary>
    Public Shared Function FromCacheJson(Data As JObject) As ResourceVersion
        Dim Result As New ResourceVersion
        With Result
            .ResourceType = Data("ResourceType").ToObject(Of ResourceTypes)
            .Id = Data("Id").ToString
            .Display = Data("DisplayName").ToString
            If Data.ContainsKey("Version") Then .Version = Data("Version").ToString
            .ReleaseDate = Data("ReleaseDate").ToObject(Of Date)
            .DownloadCount = Data("DownloadCount").ToObject(Of Integer)
            .ReleaseType = Data("ReleaseType").ToObject(Of ReleaseTypes)
            If Data.ContainsKey("FileName") Then .FileName = Data("FileName").ToString
            If Data.ContainsKey("DownloadUrls") Then .DownloadUrls = Data("DownloadUrls").ToObject(Of List(Of String))
            If Data.ContainsKey("ModLoaders") Then .ModLoaders = Data("ModLoaders").ToObject(Of ModLoaders)
            If Data.ContainsKey("Size") Then .Size = Data("Size").ToObject(Of Integer)
            If Data.ContainsKey("Hash") Then .Hash = Data("Hash").ToString
            If Data.ContainsKey("GameVersions") Then .GameVersions = Data("GameVersions").ToObject(Of List(Of String))
        End With
        Return Result
    End Function
    ''' <summary>
    ''' 转为缓存 JSON。
    ''' </summary>
    Public Function ToCacheJson() As JObject
        Dim Result As New JObject
        With Result
            .Add("ResourceType", CInt(ResourceType))
            .Add("Id", Id)
            If Version IsNot Nothing Then .Add("Version", Version)
            .Add("DisplayName", Display)
            .Add("ReleaseDate", ReleaseDate)
            .Add("DownloadCount", DownloadCount)
            .Add("ModLoaders", CInt(ModLoaders))
            .Add("GameVersions", New JArray(GameVersions))
            .Add("ReleaseType", CInt(ReleaseType))
            If FileName IsNot Nothing Then .Add("FileName", FileName)
            If DownloadUrls IsNot Nothing Then .Add("DownloadUrls", New JArray(DownloadUrls))
            If Hash IsNot Nothing Then .Add("Hash", Hash)
            If Size >= 0 Then .Add("Size", Size)
        End With
        Return Result
    End Function

    '杂项

    ''' <summary>
    ''' 获取版本列表中的标题。指定使用文件名或版本名称为空时，使用去掉常见扩展名的文件名。
    ''' </summary>
    Public Function GetListTitle(UseFileName As Boolean) As String
        Return If(UseFileName OrElse Display = "", FileName, Display).BeforeLastOfAny({".zip", ".jar", ".mrpack", ".litemod"}, True)
    End Function
    Public Const RowHeight As Integer = 42
    ''' <summary>
    ''' 为资源详情页或文件选择窗口创建版本列表项。
    ''' </summary>
    ''' <param name="IsBadDisplay">版本名称重复等情况下，是否改用文件名作为标题。</param>
    ''' <param name="ForPicker">是否创建供用户单选的列表项。默认为详情页的可点击列表项。</param>
    Public Function CreateListItem(IsBadDisplay As Boolean, Optional ForPicker As Boolean = False) As MyListItem
        Dim Row As New MyListItem With {
            .SnapsToDevicePixels = True, .Height = RowHeight, .Tag = Me,
            .Type = If(ForPicker, MyListItem.CheckType.RadioBox, MyListItem.CheckType.Clickable),
            .Title = GetListTitle(IsBadDisplay), .Logo = $"{PathImage}ReleaseTypes/{ReleaseType}.png"}
        Dim Info As New List(Of String)
        If ModLoaders <> ModLoaders.None Then Info.Add(ModLoaders.Flags.Join("、"c))
        If ForPicker AndAlso LoaderUnmarked Then Info.Add("未知加载器")
        Dim Name = PathUtils.GetFileNameWithoutExtension(FileName)
        If Row.Title <> Name Then Info.Add(Name)
        Dim Prefix = Info.Join("，"c)
        If Not ForPicker Then
            If Dependencies.Any Then Info.Add($"{Dependencies.Count} 项前置")
            If GameVersions.All(Function(v) Not v.Contains(".") OrElse {"w", "snapshot", "rc", "pre", "experimental", "-"}.Any(Function(s) v.ContainsIgnoreCase(s))) Then Info.Add($"游戏版本 {GameVersions.Join("、"c)}")
            If DownloadCount > 0 Then Info.Add($"下载 {If(DownloadCount > 100000, Math.Round(DownloadCount / 10000) & " 万", DownloadCount.ToString() + " ")}次") 'CurseForge 的下载次数经常错误地返回 0
        End If
        Info.Add($"更新于 {StringUtils.FormatTimeSpan(ReleaseDate - Date.Now, False)}")
        If ReleaseType <> ReleaseTypes.Release Then Info.Add(If(ForPicker, ReleaseType.ToString & " 版", ReleaseTypeDisplay))
        Row.Info = Info.Join("，"c)
        If ForPicker AndAlso Prefix <> "" Then
            '长文件名或版本列表优先省略，保留更新时间和测试类型
            Dim Detail As New DockPanel With {.IsHitTestVisible = False, .HorizontalAlignment = HorizontalAlignment.Left}
            Grid.SetColumn(Detail, 3)
            Grid.SetRow(Detail, 2)
            Row.Children.Remove(Row.LabInfo)
            Row.LabInfo.Text = Prefix
            Dim Tail As New TextBlock With {.Text = Row.Info.Substring(Prefix.Length), .FontSize = 12, .Opacity = Row.LabInfo.Opacity}
            DockPanel.SetDock(Tail, Dock.Right)
            Detail.Children.Add(Tail)
            Detail.Children.Add(Row.LabInfo)
            Row.Children.Add(Detail)
        End If
        Return Row
    End Function
    ''' <summary>
    ''' 转为列表项。
    ''' </summary>
    Public Function ToListItem(ClickHandler As MyListItem.ClickEventHandler, Optional SaveAsButtonHandler As MyIconButton.ClickEventHandler = Nothing,
                               Optional IsBadDisplay As Boolean = False) As MyVirtualizingElement(Of MyListItem)
        Return New MyVirtualizingElement(Of MyListItem)(
        Function()
            Dim Result = CreateListItem(IsBadDisplay)
            AddHandler Result.Click, ClickHandler
            '另存为按钮
            If SaveAsButtonHandler IsNot Nothing Then
                Dim BtnSave As New MyIconButton With {.Logo = Logo.IconButtonSave, .ToolTip = "另存为"}
                AddHandler BtnSave.Click, SaveAsButtonHandler
                Result.Buttons = {BtnSave}
            End If
            Return Result
        End Function) With {.Height = RowHeight}
    End Function
    ''' <summary>
    ''' 获取下载信息。
    ''' </summary>
    ''' <param name="LocalFileOrFolder">目标本地文件夹，或完整的文件路径。会自动判断类型。</param>
    Public Function ToNetFile(LocalFileOrFolder As String,
            Optional TrackDownloadReason As DownloadReason? = Nothing, Optional TrackGameVersion As String = Nothing, Optional TrackLoader As ModLoaders = ModLoaders.None) As NetFile
        Return New NetFile(
            ParseModrinthTrackArguments(DownloadUrls, TrackDownloadReason, TrackGameVersion, TrackLoader),
            LocalFileOrFolder & If(LocalFileOrFolder.EndsWithF("\"), FileName, ""),
            New FileChecker With {.Hash = Hash, .ActualSize = Size},
            SimulateBrowserHeaders:=True)
    End Function
    ''' <summary>
    ''' 根据项目译名和下载命名设置生成建议文件名。Mod 文件名中的波浪号会替换为短横线，以免 Mixin 加载失败。
    ''' </summary>
    Public Function DownloadName(Project As ResourceProject) As String
        Dim Name = FileName
        If Project.TranslatedName <> Project.RawName Then
            Dim ChineseName = Project.TranslatedName.BeforeFirst(" (").BeforeFirst(" - ").
                Replace("\", "＼").Replace("/", "／").Replace("|", "｜").Replace(":", "：").Replace("<", "＜").Replace(">", "＞").Replace("*", "＊").Replace("?", "？").Replace("""", "").Replace("： ", "：")
            Select Case Settings.Get(Of Integer)("ToolDownloadTranslateV2")
                Case 0
                    Name = $"【{ChineseName}】{Name}"
                Case 1
                    Name = $"[{ChineseName}] {Name}"
                Case 2
                    Name = $"{ChineseName}-{Name}"
                Case 3
                    Name = $"{PathUtils.GetFileNameWithoutExtension(Name)}-{ChineseName}{Path.GetExtension(Name)}"
            End Select
        End If
        Return If(ResourceType = ResourceTypes.Mod, Name.Replace("~", "-"), Name) '~ 会导致 Mixin 加载失败
    End Function
    ''' <summary>
    ''' 添加 Modrinth 追踪参数。
    ''' </summary>
    Public Shared Iterator Function ParseModrinthTrackArguments(Urls As List(Of String),
            Optional TrackDownloadReason As DownloadReason? = Nothing, Optional TrackGameVersion As String = Nothing, Optional TrackLoader As ModLoaders = ModLoaders.None) As IEnumerable(Of String)
        Dim Arguments As New Dictionary(Of String, String)
        If TrackDownloadReason IsNot Nothing Then Arguments.Add("mr_download_reason", TrackDownloadReason.ToString.Lower)
        If TrackGameVersion IsNot Nothing Then Arguments.Add("mr_game_version", TrackGameVersion)
        If TrackLoader.Flags.Any Then Arguments.Add("mr_loader", TrackLoader.Flags.First.ToString.Lower)
        Dim Argument = Arguments.Select(Function(a) $"{a.Key}={a.Value}").Join("&")
        For Each Url In Urls
            Yield If(Url.ContainsIgnoreCase("cdn.modrinth.com/"),
                $"{Url}{If(Url.Contains("?"), "&", "?")}{Argument}", Url)
        Next
    End Function
    Public Enum DownloadReason
        Standalone
        Dependency
        ModPack
        Update
    End Enum
    ''' <summary>
    ''' 重新整理 CurseForge 的下载地址。
    ''' </summary>
    Public Shared Function ParseCurseForgeDownloadUrls(Url As String) As List(Of String)
        Return {
            Url.Replace("-service.overwolf.wtf", ".forgecdn.net").Replace("://edge.", "://mediafilez.").Replace("://media.", "://mediafilez."),
            Url.Replace("://edge.", "://mediafilez.").Replace("://media.", "://mediafilez."),
            Url.Replace("-service.overwolf.wtf", ".forgecdn.net"),
            Url.Replace("://media.", "://edge."),
            Url
        }.Distinct.ToList
    End Function
    Public Overrides Function ToString() As String
        Return $"{Id}: {FileName}"
    End Function

End Class
