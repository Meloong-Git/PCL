Public Class ResourceSearcher
    Public Const RESULT_PAGE_SIZE = 40
    Private Shared ReadOnly CurseForgeClassIds As New Dictionary(Of ResourceTypes, Integer) From {
        {ResourceTypes.Mod, 6}, {ResourceTypes.ModPack, 4471}, {ResourceTypes.DataPack, 6945},
        {ResourceTypes.Shader, 6552}, {ResourceTypes.ResourcePack, 12}, {ResourceTypes.Map, 17}}

    '输入
    Public Class SearchRequest

        '结果要求
        ''' <summary>
        ''' 结果存储器，会从中获取需加载的页面等。
        ''' 加载后也应输出到此处。
        ''' </summary>
        Public Storage As SearchResult
        ''' <summary>
        ''' 应当尽量达成的结果数量。
        ''' </summary>
        Public TargetResultCount As Integer
        ''' <summary>
        ''' 根据加载位置记录，是否还可以继续获取内容。
        ''' </summary>
        Public ReadOnly Property CanContinue As Boolean
            Get
                Return Storage.CurseForgeTotal = -1 OrElse Storage.ModrinthTotal = -1 OrElse
                    Storage.CurseForgeOffset < Storage.CurseForgeTotal OrElse Storage.ModrinthOffset < Storage.ModrinthTotal
            End Get
        End Property

        '输入内容

        ''' <summary>
        ''' 筛选资源种类。
        ''' </summary>
        Public Type As ResourceTypes
        ''' <summary>
        ''' 筛选资源标签。格式例如 "406/worldgen"，分别是 CurseForge 和 Modrinth 的 ID。
        ''' </summary>
        Public Tags As String() = {}
        Public ReadOnly Property CurseForgeTags As IEnumerable(Of String)
            Get
                Return Tags.Select(Function(t) t.BeforeFirst("/")).Where(Function(t) t <> "")
            End Get
        End Property
        Public ReadOnly Property ModrinthTags As IEnumerable(Of String)
            Get
                Return Tags.Select(Function(t) t.AfterLast("/")).Where(Function(t) t <> "")
            End Get
        End Property
        ''' <summary>
        ''' 筛选 Mod 加载器类别。
        ''' <see cref="ModLoaders.None"/> 代表不筛选。
        ''' </summary>
        Public ModLoaders As ModLoaders = ModLoaders.None
        ''' <summary>
        ''' 筛选 MC 版本。
        ''' </summary>
        Public GameVersions As String() = {}
        Public ReadOnly Property GameVersion As String
            Get
                Return If(GameVersions.Length = 1, GameVersions(0), Nothing)
            End Get
        End Property
        ''' <summary>
        ''' 搜索的初始内容。
        ''' </summary>
        Public SearchText As String = Nothing
        ''' <summary>
        ''' 允许的来源。
        ''' </summary>
        Public Sources As ResourcePlatforms = ResourcePlatforms.Any
        Public Sub New(Type As ResourceTypes, Storage As SearchResult, TargetResultCount As Integer)
            Me.Type = Type
            Me.Storage = Storage
            Me.TargetResultCount = TargetResultCount
        End Sub

        '构造请求

        Friend Function WithoutLoaderFilter() As SearchRequest
            Dim Copy = DirectCast(MemberwiseClone(), SearchRequest)
            Copy.ModLoaders = ModLoaders.None
            Return Copy
        End Function

        ''' <summary>
        ''' 获取对应的 CurseForge API 请求链接。
        ''' </summary>
        Public Iterator Function GetCurseForgeAddresses(SearchText As String) As IEnumerable(Of String)
            '应用筛选参数
            Dim Address As String = $"https://api.curseforge.com/v1/mods/search?gameId=432&sortField=2&sortOrder=desc&pageSize={RESULT_PAGE_SIZE}"
            Dim ClassId As Integer
            If CurseForgeClassIds.TryGetValue(Type, ClassId) Then Address += "&classId=" & ClassId
            If ModLoaders <> ModLoaders.None Then
                Address += "&modLoaderTypes=[" & ModLoaders.Flags.Select(Function(l) Resource.ToCurseForgeModLoaderType(l).ToString).Join(",") & "]"
            End If
            If Not String.IsNullOrEmpty(SearchText) Then Address += "&searchFilter=" & StringUtils.UrlEscape(SearchText)
            'CurseForge 的 categoryIds 取交集，逐个标签请求后合并；每次最多四个游戏版本
            For Each Category In CurseForgeTags.DefaultIfEmpty()
                For i = 0 To Math.Max(0, GameVersions.Length - 1) Step 4
                    Dim Url = Address
                    If Category IsNot Nothing Then Url += "&categoryId=" & Category
                    If GameVersions.Any Then Url += "&gameVersions=" & StringUtils.UrlEscape(New JArray(GameVersions.Skip(i).Take(4)).ToString(Formatting.None))
                    Yield Url
                Next
            Next
        End Function
        ''' <summary>
        ''' 获取对应的 Modrinth API 请求链接。
        ''' </summary>
        Public Function GetModrinthAddress(SearchText As String) As String
            '应用筛选参数
            Dim Address As String = $"https://api.modrinth.com/v2/search?limit={RESULT_PAGE_SIZE}&index=relevance"
            If Not String.IsNullOrEmpty(SearchText) Then Address += "&query=" & StringUtils.UrlEscape(SearchText)
            If Storage.ModrinthOffset > 0 Then Address += "&offset=" & Storage.ModrinthOffset
            'facets=[["categories:'game-mechanics'"],["categories:forge","categories:fabric"],["versions:1.19.3"],["project_type:mod"]]
            Dim Facets As New JArray From {New JArray($"project_type:{Type.ToString.Lower}")}
            If Tags.Any Then Facets.Add(New JArray(ModrinthTags.Select(Function(t) $"categories:{t}")))
            If ModLoaders <> ModLoaders.None Then
                Facets.Add(New JArray(ModLoaders.Flags.Select(Function(f) $"categories:{f.ToString.Lower}")))
            End If
            If GameVersions.Any Then Facets.Add(New JArray(GameVersions.Select(Function(v) $"versions:{v}")))
            Address += "&facets=" & StringUtils.UrlEscape(Facets.ToString(Formatting.None))
            Return Address
        End Function

        '相同判断
        Public Overrides Function Equals(obj As Object) As Boolean
            Dim request = TryCast(obj, SearchRequest)
            Return request IsNot Nothing AndAlso
                Type = request.Type AndAlso TargetResultCount = request.TargetResultCount AndAlso
                Tags.SequenceEqual(request.Tags) AndAlso ModLoaders = request.ModLoaders AndAlso Sources = request.Sources AndAlso
                GameVersions.SequenceEqual(request.GameVersions) AndAlso SearchText = request.SearchText
        End Function
        Public Shared Operator =(left As SearchRequest, right As SearchRequest) As Boolean
            Return EqualityComparer(Of SearchRequest).Default.Equals(left, right)
        End Operator
        Public Shared Operator <>(left As SearchRequest, right As SearchRequest) As Boolean
            Return Not left = right
        End Operator
        Public Overrides Function GetHashCode() As Integer
            Return (Type, Tags.Join(","), ModLoaders, GameVersions.Join(","), SearchText, Sources, TargetResultCount).GetHashCode()
        End Function

    End Class

    '输出
    Public Class SearchResult

        '加载位置记录

        Public CurseForgeOffset As Integer = 0
        Public CurseForgeTotal As Integer = -1
        Public CurseForgePages As New Dictionary(Of String, (Offset As Integer, Total As Integer))

        Public ModrinthOffset As Integer = 0
        Public ModrinthTotal As Integer = -1

        '结果列表

        ''' <summary>
        ''' 可供展示的所有工程的列表。
        ''' </summary>
        Public Results As New List(Of ResourceProject)
        ''' <summary>
        ''' 在本次搜索筛选后，各个 Project 实际支持的加载器。
        ''' <para/>键为 <see cref="ResourceProject.Id"/>。
        ''' </summary>
        Public ProjectModLoaders As New Dictionary(Of String, ModLoaders)
        ''' <summary>
        ''' 当前的错误信息。如果没有则为 Nothing。
        ''' </summary>
        Public ErrorMessage As String = Nothing

    End Class

    ''' <summary>
    ''' 根据搜索请求获取一系列的工程列表。
    ''' </summary>
    Public Shared Function GetLoader(InputDelegate As Func(Of SearchRequest)) As LoaderTask(Of SearchRequest, Integer)
        Return New LoaderTask(Of SearchRequest, Integer)("社区资源获取", AddressOf Run, InputDelegate) With {.ReloadTimeout = 60 * 1000}
    End Function
    Private Shared Sub Run(Task As LoaderTask(Of SearchRequest, Integer))
        Dim Request As SearchRequest = Task.Input
        If Task.IsCanceled Then Throw New OperationCanceledException '快速切换条件时，旧线程可能刚启动就读到了新请求
        Dim IsLegacyForge = Request.ModLoaders = ModLoaders.Forge AndAlso Request.GameVersion IsNot Nothing AndAlso
            McVersion.VersionToDrop(Request.GameVersion) < 140 '1.14 之前的 Forge 文件可能没有标注加载器，只放宽搜索条件，保留安装时所需的原始选择
        If IsLegacyForge Then Request = Request.WithoutLoaderFilter()
        Dim SearchThread = Thread.CurrentThread
        Dim Storage = Request.Storage '避免其他线程对 Request.Storage 重新进行了赋值

#Region "前置检查"

        If Not Request.Sources.HasFlagF(ResourcePlatforms.CurseForge) OrElse (Request.Tags.Any AndAlso Not Request.CurseForgeTags.Any) Then Storage.CurseForgeTotal = 0
        If Request.Type = ResourceTypes.Map OrElse Not Request.Sources.HasFlagF(ResourcePlatforms.Modrinth) OrElse (Request.Tags.Any AndAlso Not Request.ModrinthTags.Any) Then Storage.ModrinthTotal = 0
        If Storage.Results.Count >= Request.TargetResultCount Then
            Logger.Info($"已有 {Storage.Results.Count} 个结果，多于所需的 {Request.TargetResultCount} 个结果，结束处理")
            Return
        ElseIf Not Request.CanContinue Then
            If Not Storage.Results.Any() AndAlso Storage.ErrorMessage Is Nothing Then Storage.ErrorMessage = "所选来源不支持这些标签"
            Return
        End If

#End Region

#Region "中文搜索"

        Dim RawSearchText As String = If(Request.SearchText, "").Trim.Lower
        Logger.Info($"工程列表搜索原始文本：{RawSearchText}")
        RawSearchText = StrConv(RawSearchText, VbStrConv.SimplifiedChinese) '繁体转简体

        Dim IsChineseSearch As Boolean =
            RawSearchText.RegexCheck("[\u4e00-\u9fbb]") AndAlso
            (Request.Type = ResourceTypes.Mod OrElse Request.Type = ResourceTypes.DataPack) '目前仅对 Mod 和数据包进行中文搜索，注意整合包的名称可能已经有中文了
        Dim CurseForgeAltSearchText As String = Nothing, ModrinthAltSearchText As String = Nothing, ModrinthSlugs As New List(Of String) '从中文转为英文的替代搜索内容
        If IsChineseSearch Then
            '帮助方法：从搜索项提取可能的英文单词
            Dim ExtractWords =
            Function(Result As SearchEntry(Of WikiEntry), Source As ResourcePlatforms) As IEnumerable(Of String)
                '从各个可能的来源提取候选
                Dim Candidates As New List(Of String)
                If Result.Item.Slugs.ContainsKey(Source) Then
                    Candidates.Add(Result.Item.Slugs(Source).
                                   Replace("-", " ").Replace("/", " "))
                End If
                If Result.Item.ChineseName IsNot Nothing Then
                    Candidates.Add(Result.Item.ChineseName.
                                   AfterLast(" (").TrimEnd(") ").BeforeFirst(" - ").Replace("-", " ").Replace("/", " ").Replace(":", " ").Replace("(", " ").Replace(")", ""))
                End If
                '分词、清洗、去重
                Candidates = Candidates.
                    SelectMany(Function(c) c.Split(" ")).
                    Select(Function(w) w.TrimStart("{[(").TrimEnd("}])").Lower).
                    Where(
                    Function(w)
                        If w.Length <= 1 Then Return False '单字或空白
                        If {"the", "of", "mod", "and", "forge", "fabric", "for", "quilt", "neoforge"}.Contains(w) Then Return False '常见词
                        If Val(w) > 0 Then Return False '数字
                        If Not w.IsAsciiOnly Then Return False '非纯英文
                        Return True
                    End Function).Distinct.ToList
                '如果一个词可以由其他词拼成，则去掉这个词（例如将 ender io enderio 的 enderio 剔除，只保留 ender io）
                Dim CanForm As Func(Of String, Boolean) = Nothing
                CanForm = Function(s) Candidates.Contains(s) OrElse Candidates.Any(Function(c) s.StartsWith(c) AndAlso CanForm(s.Substring(c.Length)))
                Candidates = Candidates.Where(Function(w) Not Candidates.Any(Function(c) c.Length < w.Length AndAlso w.StartsWith(c) AndAlso CanForm(w.Substring(c.Length)))).ToList()
                Return Candidates
            End Function
            Dim GetSearchEntries =
            Iterator Function(Source As ResourcePlatforms)
                For Each Entry In WikiEntry.All.Value
                    If Not Entry.Slugs.ContainsKey(Source) Then Continue For
                    If Entry.ChineseName IsNot Nothing Then
                        Yield New SearchEntry(Of WikiEntry) With {.Item = Entry, .SearchSource = New List(Of SearchSource) From {
                            New SearchSource(StrConv(Entry.ChineseName.BeforeFirst(" ("), VbStrConv.SimplifiedChinese).Split("/"c, True), 1), '部分 Mod 有别名
                            New SearchSource(StrConv(Entry.ChineseName.AfterFirst(" ("), VbStrConv.SimplifiedChinese) & Entry.Slugs(Source), 0.5)
                        }}
                    Else
                        Yield New SearchEntry(Of WikiEntry) With {.Item = Entry, .SearchSource = New List(Of SearchSource) From {
                            New SearchSource(Entry.Slugs(Source), 0.5)
                        }}
                    End If
                Next
            End Function
            'CurseForge
            If Storage.CurseForgeTotal <> 0 Then
                '数据库搜索
                Static CurseForgeSearchEntries As List(Of SearchEntry(Of WikiEntry)) = GetSearchEntries(ResourcePlatforms.CurseForge).ToList()
                Dim CurseForgeSearchResults = Search(CurseForgeSearchEntries, RawSearchText, 100, 0.25)
                If CurseForgeSearchResults.Any Then
                    '选取目标（CurseForge 要求每个词都必须匹配上，所以只能选择一个 Mod 进行搜索）
                    Dim CurseForgeTarget =
                        If(CurseForgeSearchResults.First.AbsoluteRight,
                            CurseForgeSearchResults.Where(Function(s) s.AbsoluteRight).ToList, '优先使用所有完全匹配的
                            CurseForgeSearchResults.MaxByAll(Function(s) s.Similarity)). '其次使用所有相似度最高的
                        MaxBy(Function(s) s.Item.Popularity) '然后从中选择最受欢迎的那一个
                    '后处理
                    CurseForgeAltSearchText = ExtractWords(CurseForgeTarget, ResourcePlatforms.CurseForge).Join(" ")
                    Logger.Info($"中文搜索关键词（CurseForge）：{CurseForgeAltSearchText}")
                End If
            End If
            'Modrinth
            If Storage.ModrinthTotal <> 0 Then
                '数据库搜索
                Static ModrinthSearchEntries As List(Of SearchEntry(Of WikiEntry)) = GetSearchEntries(ResourcePlatforms.Modrinth).ToList()
                Dim ModrinthSearchResults = Search(ModrinthSearchEntries, RawSearchText, 100, 0.25)
                If ModrinthSearchResults.Any Then
                    '分词
                    Dim WordWeights As New Dictionary(Of String, Double) '各个单词及其出现的权重
                    For Each Result In ModrinthSearchResults
                        For Each Word In ExtractWords(Result, ResourcePlatforms.Modrinth)
                            If Not WordWeights.ContainsKey(Word) Then WordWeights.Add(Word, 0)
                            Dim Similarity = If(Result.SearchSource.Any(Function(s) s.Aliases.Contains(RawSearchText)), 1000, Result.Similarity) '完全匹配为 1000
                            WordWeights(Word) += Similarity * Result.Item.Popularity '权重 += 相似度 * 受欢迎程度
                        Next
                    Next
                    If WordWeights.Any Then ModrinthAltSearchText = WordWeights.MaxBy(Function(w) w.Value).Key
                    Logger.Info($"中文搜索关键词（Modrinth）：{ModrinthAltSearchText}")
                    '直接请求工程
                    ModrinthSlugs = ModrinthSearchResults.Take(100).Select(Function(r) r.Item.Slugs(ResourcePlatforms.Modrinth)).ToList
                End If
            End If
            '结束
            If String.IsNullOrEmpty(CurseForgeAltSearchText) Then Storage.CurseForgeTotal = 0
            If String.IsNullOrEmpty(ModrinthAltSearchText) Then Storage.ModrinthTotal = 0
            If Not Request.CanContinue AndAlso Not ModrinthSlugs.Any Then
                Storage.ErrorMessage = "无搜索结果，请尝试搜索其英文名称"
                Return
            End If
        End If
        Task.Progress = 0.05

#End Region

        Dim RealResults As New List(Of ResourceProject)
NextPage:
        Dim RawResults As List(Of ResourceProject)

#Region "从 CurseForge 和 Modrinth 获取结果列表，存储于 RawResults"

        Dim WorkThreads As New List(Of Thread)
        Dim Errors As New ConcurrentBag(Of (Ex As Exception, Source As ResourcePlatforms))
        Dim ModrinthOffset = Storage.ModrinthOffset

        Dim SearchResults As New ConcurrentBag(Of ResourceProject)
        Try

            'CurseForge 搜索
            If Storage.CurseForgeTotal = -1 OrElse Storage.CurseForgeOffset < Storage.CurseForgeTotal Then
                WorkThreads.Add(RunInNewThread(
                Sub()
                    Try
                        '获取工程列表
                        Dim ProjectList As New List(Of ResourceProject)
                        Dim Pages = New Dictionary(Of String, (Offset As Integer, Total As Integer))(Storage.CurseForgePages)
                        For Each Url In Request.GetCurseForgeAddresses(If(CurseForgeAltSearchText, RawSearchText))
                            If Task.IsCanceledWithThread(SearchThread) Then Return
                            Dim Page As (Offset As Integer, Total As Integer) = Pages.GetOrDefault(Url, (0, -1))
                            If Page.Total >= 0 AndAlso Page.Offset >= Page.Total Then Continue For
                            Dim CurseForgeUrl = Url & If(Page.Offset > 0, "&index=" & Page.Offset, "")
                            Logger.Info($"开始 CurseForge 搜索：{CurseForgeUrl}")
                            Dim RequestResult As JObject = DlModRequest(CurseForgeUrl)
                            For Each JsonEntry As JObject In RequestResult("data")
                                Dim Project As New ResourceProject(JsonEntry)
                                If Request.Type = ResourceTypes.ResourcePack AndAlso Project.Tags.Contains("数据包") Then Continue For 'CurseForge 将一些数据包分类成了资源包
                                If Request.Type <> ResourceTypes.Any AndAlso Not Project.Types.HasFlagF(Request.Type) Then Continue For '过滤分区不匹配的搜索结果（#8265）
                                ProjectList.Add(Project)
                            Next
                            Dim Count = RequestResult("data").Count()
                            Pages(Url) = (Page.Offset + Count, If(Count = 0, Page.Offset, RequestResult("pagination")("totalCount").ToObject(Of Integer)))
                        Next
                        '更新结果
                        ProjectList.ForEach(Sub(p) SearchResults.Add(p))
                        Storage.CurseForgePages = Pages
                        Storage.CurseForgeOffset = Pages.Values.Sum(Function(p) p.Offset)
                        Storage.CurseForgeTotal = Pages.Values.Sum(Function(p) p.Total)
                        Logger.Info($"从 CurseForge 搜索到了 {ProjectList.Count} 个工程（总计已获取 {Storage.CurseForgeOffset} 个，共 {Storage.CurseForgeTotal} 个）")
                    Catch ex As Exception
                        If ex.IsCanceled Then Return
                        Logger.Warn(ex, "CurseForge 搜索失败")
                        Storage.CurseForgeTotal = -1
                        Errors.Add((ex, ResourcePlatforms.CurseForge))
                    End Try
                    If Task.Progress < 0.65 Then Task.Progress = Math.Min(0.65, Task.Progress + 0.15) '可能重复加载多页，所以不能直接给够
                End Sub, "CurseForge Search"))
            End If

            'Modrinth 搜索
            If Storage.ModrinthTotal = -1 OrElse ModrinthOffset < Storage.ModrinthTotal Then
                WorkThreads.Add(RunInNewThread(
                Sub()
                    Try
                        Dim ModrinthUrl As String = Request.GetModrinthAddress(If(ModrinthAltSearchText, RawSearchText))
                        Logger.Info($"开始 Modrinth 搜索：{ModrinthUrl}")
                        Dim RequestResult As JObject = DlModRequest(ModrinthUrl)
                        Dim ProjectList = RequestResult("hits").Select(Function(p) New ResourceProject(CType(p, JObject))).ToList
                        '更新结果
                        ProjectList.ForEach(Sub(p) SearchResults.Add(p))
                        Storage.ModrinthOffset += ProjectList.Count
                        Storage.ModrinthTotal = If(ProjectList.Any, RequestResult("total_hits").ToObject(Of Integer), ModrinthOffset)
                        Logger.Info($"从 Modrinth 搜索到了 {ProjectList.Count} 个工程（总计已获取 {Storage.ModrinthOffset} 个，共 {Storage.ModrinthTotal} 个）")
                    Catch ex As Exception
                        If ex.IsCanceled Then Return
                        Logger.Warn(ex, "Modrinth 搜索失败")
                        Storage.ModrinthTotal = -1
                        Errors.Add((ex, ResourcePlatforms.Modrinth))
                    End Try
                    If Task.Progress < 0.65 Then Task.Progress = Math.Min(0.65, Task.Progress + 0.15) '可能重复加载多页，所以不能直接给够
                End Sub, "Modrinth Search"))
            End If

            'Modrinth 直接获取工程
            If ModrinthSlugs.Any Then
                WorkThreads.Add(RunInNewThread(
                Sub()
                    Try
                        Dim ModrinthUrl As String = $"https://api.modrinth.com/v2/projects?ids=[""{ModrinthSlugs.Join(""",""")}""]"
                        Logger.Info($"开始 Modrinth 直接获取：{ModrinthUrl}")
                        Dim ProjectList As New List(Of ResourceProject)
                        Dim Tags = Request.ModrinthTags.ToList
                        For Each JsonEntry As JObject In DlModRequest(ModrinthUrl)
                            Dim Project As New ResourceProject(JsonEntry)
                            '应用筛选
                            If Request.Type <> ResourceTypes.Any AndAlso Not Project.Types.HasFlagF(Request.Type) Then Continue For
                            If Request.Tags.Any AndAlso Not JsonEntry("categories").Any(Function(c) Tags.Contains(c.ToString)) Then Continue For
                            If Request.ModLoaders <> ModLoaders.None AndAlso (Project.ModLoaders And Request.ModLoaders) = 0 Then Continue For
                            If Request.GameVersions.Any AndAlso Not Project.UnsafeGameVersions.Intersect(Request.GameVersions).Any Then Continue For
                            ProjectList.Add(Project)
                        Next
                        '更新结果
                        ProjectList.ForEach(Sub(p) SearchResults.Add(p))
                        Logger.Info($"从 Modrinth 直接获取到了 {ProjectList.Count} 个工程")
                    Catch ex As Exception
                        If ex.IsCanceled Then Return
                        Logger.Warn(ex, "Modrinth 直接获取失败")
                        Errors.Add((ex, ResourcePlatforms.Modrinth))
                    End Try
                    If Task.Progress < 0.65 Then Task.Progress = Math.Min(0.65, Task.Progress + 0.15) '可能重复加载多页，所以不能直接给够
                End Sub, "Modrinth Get"))
            End If

            '等待线程结束
            For Each Thread In WorkThreads
                Thread.Join()
                If Task.IsCanceled Then Throw New OperationCanceledException
            Next
            '多标签、分批版本和中文直查可能命中同一项目，先按 ID 合并，再做跨平台匹配
            RawResults = SearchResults.DistinctBy(Function(p) p.Id).ToList

            '汇总 Modrinth 项目，筛选指定 MC 版本下实际支持的加载器（#9426）
            Try
                If Request.GameVersions.Any AndAlso (Request.Type = ResourceTypes.Mod OrElse Request.Type = ResourceTypes.ModPack) Then
                    Dim ProjectIds = RawResults.Where(Function(p) p.Platform = ResourcePlatforms.Modrinth).Select(Function(p) p.Id).ToList
                    Dim Versions As New List(Of JToken)
                    For i = 0 To ProjectIds.Count - 1 Step 100 '每次最多获取 100 个工程
                        Dim Url = "https://api.modrinth.com/v2/versions?include_changelog=false&project_ids=" &
                            StringUtils.UrlEscape(New JArray(ProjectIds.Skip(i).Take(100)).ToString(Newtonsoft.Json.Formatting.None)) &
                            "&game_versions=" & StringUtils.UrlEscape(New JArray(Request.GameVersions).ToString(Newtonsoft.Json.Formatting.None))
                        Versions.AddRange(CType(DlModRequest(Url), JArray))
                        Task.Progress = Math.Min(0.95, Task.Progress + 0.1)
                    Next
                    Dim VersionsByProject = Versions.ToLookup(Function(v) v("project_id").ToString)
                    RawResults.KeepIf(
                    Function(p)
                        If p.Platform <> ResourcePlatforms.Modrinth Then Return True
                        If Not VersionsByProject.Contains(p.Id) Then Return False
                        Dim Loaders = VersionsByProject(p.Id).SelectMany(Function(v) v("loaders")).Select(Function(l) l.ToString).ToList
                        Dim FilteredLoaders = Resource.ParseModLoaders(Loaders)
                        Storage.ProjectModLoaders(p.Id) = FilteredLoaders
                        Return Request.ModLoaders = ModLoaders.None OrElse (FilteredLoaders And Request.ModLoaders) <> ModLoaders.None
                    End Function)
                End If
            Catch ex As Exception When Not ex.IsCanceled
                Logger.Warn(ex, "Modrinth 版本筛选失败")
                Storage.ModrinthOffset = ModrinthOffset
                Storage.ModrinthTotal = -1
                RawResults.KeepIf(Function(p) p.Platform <> ResourcePlatforms.Modrinth)
                Errors.Add((ex, ResourcePlatforms.Modrinth))
            End Try
            If IsLegacyForge Then
                RawResults.KeepIf(
                Function(p)
                    Dim Loaders = Storage.ProjectModLoaders.GetOrDefault(p.Id, p.ModLoaders)
                    Return Loaders = ModLoaders.None OrElse Loaders.HasFlagF(ModLoaders.Forge)
                End Function)
            End If
            ModrinthSlugs.Clear()
            If Task.IsCanceled Then Throw New OperationCanceledException

            '确保存在结果
            Storage.ErrorMessage = Nothing
            If Not RawResults.Any() Then
                If Errors.Any() Then
                    Throw Errors.First.Ex
                ElseIf Request.CanContinue Then
                    GoTo NextPage '当前批次可能被版本筛选全部排除
                ElseIf Not RealResults.Any() AndAlso Not Storage.Results.Any() Then
                    Storage.ErrorMessage = "没有搜索结果"
                    Return
                End If
            ElseIf Errors.Any() Then
                '有结果但是有错误
                If Errors.Any(Function(e) e.Source = ResourcePlatforms.CurseForge) Then
                    Storage.ErrorMessage =
                        $"无法连接到 CurseForge，所以目前仅显示了来自 Modrinth 的内容，搜索结果可能不全。{vbCrLf}" &
                        If(Environment.OSVersion.Version.Major < 10, "CurseForge 官方已终止对老版本 Windows 的支持，需要升级 Windows 才能恢复。", "请稍后再试，或使用 VPN 改善网络环境。")
                Else
                    Storage.ErrorMessage =
                        $"无法连接到 Modrinth，所以目前仅显示了来自 CurseForge 的内容，搜索结果可能不全。{vbCrLf}" &
                        "请稍后再试，或使用 VPN 改善网络环境。"
                End If
            End If

        Finally
            For Each Thread In WorkThreads
                If Thread.IsAlive Then Thread.Interrupt()
            Next
        End Try

#End Region

#Region "提取非重复项，存储于 RealResults"

        '将 CurseForge 排在 Modrinth 的前面，避免加载结束顺序不同导致排名不同
        RawResults = RawResults.OrderByDescending(Function(p) p.Platform = ResourcePlatforms.CurseForge).ToList.
            Distinct(Function(a, b) a.IsLike(b)).ToList
        '已有内容去重
        RawResults = RawResults.Where(Function(r) Not RealResults.Any(Function(b) r.IsLike(b)) AndAlso
                                                  Not Storage.Results.Any(Function(b) r.IsLike(b))).ToList
        '加入列表
        RealResults.AddRange(RawResults)
        Logger.Info($"去重、筛选后累计新增结果 {RealResults.Count} 个（目前已有结果 {Storage.Results.Count} 个）")

#End Region

#Region "检查结果数量，如果不足且可继续，会继续加载下一页"

        If RealResults.Count + Storage.Results.Count < Request.TargetResultCount Then
            Logger.Info($"总结果数需求最少 {Request.TargetResultCount} 个，仅获得了 {RealResults.Count + Storage.Results.Count} 个")
            If Request.CanContinue AndAlso Not Errors.Any Then '如果有某个源失败则不再重试，这时候重试可能导致无限循环
                Logger.Info("将继续尝试加载下一页")
                GoTo NextPage
            Else
                Logger.Info("无法继续加载，将强制结束")
            End If
        End If

#End Region

#Region "将结果排序并添加"

        Dim Scores As New Dictionary(Of ResourceProject, Double) '排序分
        Dim GetDownloadCountMult =
        Function(Project As ResourceProject) As Double
            Select Case Request.Type
                Case ResourceTypes.ModPack
                    Return If(Project.Platform = ResourcePlatforms.CurseForge, 1, 4)
                Case ResourceTypes.DataPack
                    Return If(Project.Platform = ResourcePlatforms.CurseForge, 7, 1)
                Case ResourceTypes.Mod, ResourceTypes.ResourcePack, ResourceTypes.Shader
                    Return If(Project.Platform = ResourcePlatforms.CurseForge, 1, 2)
                Case Else
                    Return 1
            End Select
        End Function
        If String.IsNullOrEmpty(RawSearchText) Then
            '如果没有搜索文本，按下载量将结果排序
            For Each Result As ResourceProject In RealResults
                Scores(Result) = Result.DownloadCount * GetDownloadCountMult(Result)
            Next
        Else
            '如果有搜索文本，按关联度将结果排序
            '排序分 = 搜索相对相似度 (1) + 下载量权重 (对数，10 亿时为 1) + 有中文名 (0.2)
            Dim SearchEntries As New List(Of SearchEntry(Of ResourceProject))
            For Each Result As ResourceProject In RealResults
                Scores(Result) = If(Result.WikiId > 0, 0.2, 0) +
                           Math.Log10(Math.Max(Result.DownloadCount, 1) * GetDownloadCountMult(Result)) / 9
                SearchEntries.Add(New SearchEntry(Of ResourceProject) With {.Item = Result, .SearchSource = New List(Of SearchSource) From {
                    New SearchSource(If(IsChineseSearch, Result.TranslatedName, Result.RawName).Split("/"c, True), 1),
                    New SearchSource(Result.Description, 0.05)}})
            Next
            Dim SearchResult = Search(SearchEntries, RawSearchText, 10000, -1)
            For Each OneResult In SearchResult
                Scores(OneResult.Item) +=
                    If(OneResult.AbsoluteRight, 10, OneResult.Similarity) /
                    If(SearchResult.First.AbsoluteRight, 10, SearchResult.First.Similarity) '最高 1 分的相似度分
            Next
        End If
        '根据排序分得出结果并添加
        If Task.IsCanceled Then Throw New OperationCanceledException '#8246
        Storage.Results.AddRange(
            Scores.OrderByDescending(Function(s) s.Value).Select(Function(r) r.Key))

#End Region

#Region "翻译新增的搜索结果"

        TranslateProjects(RealResults)

#End Region

    End Sub

    Public Shared Sub TranslateProjects(Projects As IEnumerable(Of ResourceProject))
        If Not Settings.Get(Of Boolean)("ToolDownloadTranslateDescription") Then Return
        Static CacheProject As New JsonConfigProvider(PathTemp & "Cache\ResourceTranslation.json")
        Static AttemptedProject As New ConcurrentDictionary(Of (Key As String, Original As String), Boolean)
        Dim PendingProject As New List(Of (Project As ResourceProject, Key As String))
        '获取需要翻译的项目
        For Each Project In Projects
            If String.IsNullOrWhiteSpace(Project.Description) Then Continue For
            Dim Key = $"{Project.Platform}:{Project.Id}"
            Dim Entry = TryCast(CacheProject.Read(Of JToken)(Key, Nothing, False), JObject)
            If Entry?("Original")?.ToString() = Project.Description AndAlso Not String.IsNullOrWhiteSpace(Entry("Text")?.ToString()) Then
                Project.SetTranslation(Entry("Text").ToString())
            ElseIf AttemptedProject.TryAdd((Key, Project.Description), True) Then
                PendingProject.Add((Project, Key))
            End If
        Next
        For Each Batch In PendingProject.GroupBy(Function(p) p.Project.Platform)
            RunInNewThread(
            Sub()
                Try
                    '拼接请求
                    Dim ProjectMap = Batch.ToDictionary(Function(p) p.Project.Id)
                    Dim IsCF = Batch.Key = ResourcePlatforms.CurseForge
                    Dim Url = "https://mod.mcimirror.top/translate/" & If(IsCF, "curseforge", "modrinth")
                    Dim Body As New JObject
                    If IsCF Then
                        Body("modids") = JArray.FromObject(ProjectMap.Keys.Select(Function(Id) CInt(Id)))
                    Else
                        Body("project_ids") = JArray.FromObject(ProjectMap.Keys)
                    End If
                    Dim Results = JArray.Parse(NetRequestByClientRetry(Url, HttpMethod.Post, Content:=Body.ToString(), ContentType:="application/json", RequireJson:=True, Encoding:=Encoding.UTF8))
                    Dim IdField = If(IsCF, "modid", "project_id")
                    '处理结果
                    For Each Result As JObject In Results
                        Dim Target = ProjectMap.GetOrDefault(If(Result(IdField)?.ToString(), ""))
                        If Target.Project Is Nothing Then Continue For
                        Dim Translation As String = Result("translated")
                        If String.IsNullOrWhiteSpace(Translation) OrElse Target.Project.Description <> CStr(Result("original")) Then Continue For
                        Target.Project.SetTranslation(Translation)
                        CacheProject.Set(Of JToken)(Target.Key, New JObject From {{"Original", Target.Project.Description}, {"Text", Translation}}, False)
                    Next
                Catch ex As Exception
                    Logger.Warn(ex, $"获取 {Batch.Key} 资源中文简介失败")
                End Try
            End Sub, $"{Batch.Key} Translation")
        Next
    End Sub

End Class
