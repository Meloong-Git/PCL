Imports System.Windows.Markup

<ContentProperty("SearchTags")>
Public Class PageResource

#Region "属性"

    ''' <summary>
    ''' 各分类在 XAML 中定义标签和双平台 ID。
    ''' </summary>
    Public ReadOnly Property SearchTags As Collections.ObjectModel.ObservableCollection(Of MyMenuItem)
        Get
            Return FilterTag.Options
        End Get
    End Property

    ''' <summary>
    ''' 英文前后含一个空格的可读资源类型名，例如 " Mod "、"整合包"。
    ''' </summary>
    Public Property TypeNameSpaced As String
        Get
            Return _TypeNameSpaced
        End Get
        Set(Value As String)
            If _TypeNameSpaced = Value Then Return
            _TypeNameSpaced = Value
            Loader.Name = $"社区资源获取：{Value.Trim}"
            TextSearchName.HintText = $"搜索{Value.TrimEnd} …"
            Load.Text = $"正在加载"
        End Set
    End Property
    Private _TypeNameSpaced As String = ""

    ''' <summary>
    ''' 该页面对应的资源类型。
    ''' </summary>
    Public Property PageType As ResourceTypes
        Get
            Return _Type
        End Get
        Set(Value As ResourceTypes)
            If _Type = Value Then Return
            _Type = Value
            PanPack.Visibility = (Value = ResourceTypes.ModPack).ToVisibility
            FilterTarget.Visibility = (Value <> ResourceTypes.ModPack).ToVisibility
            FilterLoader.Visibility = (Value = ResourceTypes.Mod).ToVisibility
            FilterSource.Visibility = (Value <> ResourceTypes.Map).ToVisibility
        End Set
    End Property
    Private _Type As ResourceTypes = -1

#End Region

#Region "加载"

    ''' <summary>
    ''' 在切换到页面时，应自动将筛选项设置为与该目标 MC 版本和加载器相同。
    ''' </summary>
    Public Shared TargetInstance As McInstance = Nothing
    ''' <summary>
    ''' 在切换到该页面时自动设置的搜索框内的内容。
    ''' </summary>
    Public Shared TargetName As String = Nothing

    Public ReadOnly Loader As LoaderTask(Of ResourceSearcher.SearchRequest, Integer) = ResourceSearcher.GetLoader(AddressOf LoaderInput)

    Private Target As McInstance
    Private DefaultVersions As MyMenuItem()
    Private PinnedVersionCount As Integer
    Private WithEvents SearchTimer As New Threading.DispatcherTimer
    Private Composing As Boolean

    Private Sub PageResource_Loaded() Handles Me.Loaded
        Static Initialized As Boolean
        Static LastSelected As McInstance
        If Not Initialized Then
            If AllDrops IsNot Nothing AndAlso AllDrops.First > McVersion.VersionToDrop(CStr(FilterVersion.Options.First.Header)) Then
                FilterVersion.Options.Insert(0, New MyMenuItem With {.Header = McVersion.DropToVersion(AllDrops.First)})
            End If
            DefaultVersions = FilterVersion.Options.ToArray()
            For Each Item In DefaultVersions
                Item.Padding = New Thickness(15, 0, 11, 0)
            Next
        End If
        Dim Selected = McInstanceSelected
        If PageType = ResourceTypes.Mod AndAlso TargetInstance IsNot Nothing Then
            FilterTag.ClearSelection()
            FilterSource.ClearSelection()
            TextSearchName.Text = If(TargetName, "")
            SearchTimer.Stop()
            ApplyTarget(TargetInstance)
            TargetInstance = Nothing
            TargetName = Nothing
            If Initialized Then StartNewSearch()
        ElseIf PageType <> ResourceTypes.ModPack AndAlso PageType <> ResourceTypes.Map AndAlso Selected <> LastSelected Then
            '启动页选择未变时，保留本页手动调整的目标和筛选
            ApplyTarget(Selected)
            If Initialized Then StartNewSearch()
        ElseIf PageType = ResourceTypes.Mod AndAlso Target IsNot Nothing Then
            RefreshMods()
        End If
        LastSelected = Selected
        If Initialized Then Return
        Initialized = True
        TextCompositionManager.AddPreviewTextInputStartHandler(TextSearchName, Sub() Composing = True)
        TextCompositionManager.AddPreviewTextInputHandler(TextSearchName, Sub() Composing = False)
        RefreshFilters()
        Dim ParentPage = DirectCast(Parent, MyPageRight)
        ParentPage.PageAnimGroups.Add(PanFilters)
        If PageType = ResourceTypes.Mod Then AddHandler Loader.PreviewFinish, AddressOf WaitForMods
        ParentPage.PageLoaderInit(Load, PanLoad, PanContent, PanAlways, Loader, AddressOf Load_OnFinish, AddressOf LoaderInput)
    End Sub

    Private Function LoaderInput() As ResourceSearcher.SearchRequest
        If Target IsNot Nothing AndAlso Mods Is Nothing AndAlso Scan?.State >= LoadState.Failed Then RefreshMods()
        Dim Sources = FilterSource.Selected.Join(",")
        Return New ResourceSearcher.SearchRequest(PageType, Storage, (Page + 1) * PAGE_SIZE) With {
            .SearchText = TextSearchName.Text,
            .GameVersions = FilterVersion.Selected.Ordered.ToArray,
            .Tags = SearchTags.Where(Function(t) t.IsChecked).Select(Function(t) CStr(t.Tag)).ToArray,
            .ModLoaders = EnumUtils.FromString(Of ModLoaders)(FilterLoader.Selected.Join(",")),
            .Sources = If(Sources = "", ResourcePlatforms.Any, EnumUtils.FromString(Of ResourcePlatforms)(Sources))}
    End Function

    Private Sub ApplyTarget(Instance As McInstance)
        Dim TargetChanged = Target IsNot Instance
        Target = Instance
        FilterVersion.Options.Clear()
        PinnedVersionCount = 0
        For Each Item In DefaultVersions
            Item.IsChecked = False
            FilterVersion.Options.Add(Item)
        Next
        FilterTarget.Text = Instance?.Name
        FilterTarget.Icon = Nothing
        FilterLoader.ClearSelection()
        If Instance IsNot Nothing Then
            Try
                FilterTarget.Icon = New MyBitmap(Instance.LogoPath)
            Catch ex As Exception
                Logger.Warn(ex, "加载版本图标失败")
                FilterTarget.Icon = New MyBitmap(PathImage & "Blocks/RedstoneBlock.png")
            End Try
            PinVersion(Instance.Version.VanillaName)
            If PageType = ResourceTypes.Mod Then
                Dim Loaders = Instance.Version.ModLoaders.Flags.Select(Function(l) l.ToString)
                For Each Item In FilterLoader.Options
                    Item.IsChecked = Loaders.Contains(CStr(Item.Header))
                Next
            End If
        End If
        If TargetChanged Then
            Mods = Nothing
            If Target Is Nothing Then ModsReady?.TrySetResult(True)
            Refreshing.Clear()
            RefreshActions()
        End If
        If PageType = ResourceTypes.Mod Then RefreshMods()
    End Sub

    Private Sub ClearTarget() Handles FilterTarget.ClearRequested
        ApplyTarget(Nothing)
        StartNewSearch()
    End Sub

    Private Async Sub ChooseTarget() Handles FilterTarget.Click
        FilterTarget.IsEnabled = False
        Try
            Dim Items = Await Task.Run(
            Function()
                LoaderFolderRun(McInstanceListLoader, McFolderSelected, LoaderFolderRunType.RunOnUpdated, MaxDepth:=1, ExtraPath:="versions\", WaitForExit:=True)
                Return McInstanceList.Values.SelectMany(Function(l) l).Where(Function(i) i.State <> McInstance.McInstanceState.Error).DistinctBy(Function(i) i.PathVersion).ToList
            End Function)
            If Not IsLoaded Then Return
            If Not Items.Any Then
                Hint("游戏文件夹里没有任何游戏，先下载一个吧！", HintType.Red)
                Return
            End If
            Dim Choice = MyMsgBoxSelect(Nothing, "选择安装目标", "", "取消", Configure:=
            Sub(Box)
                Box.Width = 460
                Box.Btn1.Visibility = Visibility.Collapsed
                For Each Instance In Items
                    Dim Row As MyListItem = MyVirtualizingElement.TryInit(Instance.ToListItem())
                    If TypeOf Row.PathLogo Is Canvas Then DirectCast(DirectCast(Row.PathLogo, Canvas).Background, ImageBrush).Stretch = Stretch.Uniform
                    Row.Title = Instance.Name
                    Row.Info = Instance.Version.VanillaName & If(Instance.Version.ModLoaders = ModLoaders.None, "", " · " & Instance.Version.ModLoaders.Flags.Join(" / "))
                    Row.Height = 48
                    Row.Type = MyListItem.CheckType.RadioBox
                    Box.PanSelection.Children.Add(Row)
                    If Instance = Target Then Row.Checked = True
                    AddHandler Row.Click, Sub() Box.Finish(Items.IndexOf(Instance))
                Next
            End Sub)
            If Not Choice.HasValue Then Return
            ApplyTarget(Items(Choice.Value))
            StartNewSearch()
        Catch ex As Exception
            Logger.Error(ex, "选择 MC 版本失败", LogBehavior.Toast)
        Finally
            FilterTarget.IsEnabled = True
        End Try
    End Sub

#End Region

    Private Storage As New ResourceSearcher.SearchResult
    Private Page As Integer = 0
    ''' <summary>
    ''' 每页展示的结果数量。
    ''' </summary>
    Private Const PAGE_SIZE = ResourceSearcher.RESULT_PAGE_SIZE

    Public Sub RefreshResults()
        Storage = New ResourceSearcher.SearchResult
        Page = 0
        CType(Parent, MyPageRight).PageLoaderRestart()
    End Sub

    '结果 UI 化
    Private Sub Load_OnFinish()
        Try
            Logger.Info($"开始可视化{TypeNameSpaced}列表，已储藏 {Storage.Results.Count} 个结果，当前在第 {Page + 1} 页")
            '列表项
            PanProjects.Children.Clear()
            Dim HasResults = Storage.Results.Any
            PanResults.Visibility = HasResults.ToVisibility
            CardEmpty.Visibility = (Not HasResults).ToVisibility
            If Not HasResults Then
                LoadEmpty.TextError = If(Storage.ErrorMessage, "没有搜索结果")
                LoadEmpty.State.LoadingState = MyLoading.MyLoadingState.Error
                ScrollToTop()
                Return
            End If
            '下一批结果可能在筛选和去重后全部被排除，留在最后一个有内容的页面
            Page = Math.Min(Page, Math.Max(0, Storage.Results.Count - 1) \ PAGE_SIZE)
            Dim Rows = Storage.Results.Select(Function(p) (Project:=p, Titles:=p.GetControlTitle(True))).ToList
            Dim Sources = Rows.ToLookup(Function(r) r.Titles.Title.Trim, Function(r) r.Project.Platform, StringComparer.OrdinalIgnoreCase)
            For Each Row In Rows.Skip(Page * PAGE_SIZE).Take(PAGE_SIZE)
                Dim Result = Row.Project
                Dim DisplayTags = If(Sources(Row.Titles.Title.Trim).Any(Function(s) s <> Result.Platform),
                                     Result.Tags.Append(Result.Platform.ToString), Result.Tags)
                PanProjects.Children.Add(Result.ToResourceItem(
                    ShowMcVersionDesc:=Loader.Input.GameVersion Is Nothing,
                    ShowLoaderDesc:=Not Loader.Input.ModLoaders.Flags.IsSingle AndAlso (PageType = ResourceTypes.Mod OrElse PageType = ResourceTypes.ModPack),
                    ProjectModLoaders:=Storage.ProjectModLoaders.GetOrDefault(Result.Id, Result.ModLoaders), Page:=Me,
                    Titles:=Row.Titles, DisplayTags:=DisplayTags))
            Next
            '页码
            Dim HasMore = Storage.CurseForgeOffset < Storage.CurseForgeTotal OrElse Storage.ModrinthOffset < Storage.ModrinthTotal
            CardPages.Visibility = (Storage.Results.Count > PAGE_SIZE OrElse HasMore).ToVisibility
            LabPage.Text = Page + 1
            BtnPageFirst.IsEnabled = Page > 1
            BtnPageFirst.Opacity = If(Page > 1, 1, 0.2)
            BtnPageLeft.IsEnabled = Page > 0
            BtnPageLeft.Opacity = If(Page > 0, 1, 0.2)
            Dim IsRightEnabled = Storage.Results.Count > PAGE_SIZE * (Page + 1) OrElse HasMore '直接读取 IsEnabled 可能不准确（#3319）
            BtnPageRight.IsEnabled = IsRightEnabled
            BtnPageRight.Opacity = If(IsRightEnabled, 1, 0.2)
            '错误信息
            HintError.Visibility = (Storage.ErrorMessage IsNot Nothing).ToVisibility
            If Storage.ErrorMessage IsNot Nothing Then HintError.Text = Storage.ErrorMessage
            '强制返回顶部
            ScrollToTop()
        Catch ex As Exception
            Logger.Error(ex, $"可视化{TypeNameSpaced}列表出错")
        End Try
    End Sub

    '自动重试
    Private Sub Load_State(sender As Object, state As MyLoading.MyLoadingState, oldState As MyLoading.MyLoadingState) Handles Load.StateChanged
        If Loader.State = LoadState.Failed AndAlso Loader.Error?.Message.Contains("不是有效的 json 文件") Then
            Logger.Warn($"下载的{TypeNameSpaced}列表 json 文件损坏，已自动重试")
            CType(Parent, MyPageRight).PageLoaderRestart()
        End If
    End Sub

    '切换页码
    Private Async Sub ChangePage(sender As Object, e As RoutedEventArgs) Handles BtnPageFirst.Click, BtnPageLeft.Click, BtnPageRight.Click
        Dim NewPage As Integer = 0
        If sender Is BtnPageLeft Then NewPage = Page - 1
        If sender Is BtnPageRight Then NewPage = Page + 1
        CardPages.IsEnabled = False
        Page = NewPage
        FrmMain.BackToTop()
        Logger.Info($"{TypeNameSpaced.Trim}：切换到第 {Page + 1} 页")
        Await Task.Delay(100) '等待向上滚的动画结束
        CardPages.IsEnabled = True
        '输入框或筛选已改变时，等新搜索从首页开始，不能沿用旧结果的分页位置
        If Page = NewPage AndAlso Not SearchTimer.IsEnabled Then Loader.Start()
    End Sub

#Region "搜索"

    Private Sub KeywordChanged() Handles TextSearchName.TextChanged
        QueueSearch(800)
    End Sub
    Private Sub QueueSearch(Delay As Integer)
        SearchTimer.Stop()
        SearchTimer.Interval = TimeSpan.FromMilliseconds(Delay)
        If Not Composing Then SearchTimer.Start()
    End Sub
    Private Sub KeywordKeyDown(sender As Object, e As KeyEventArgs) Handles TextSearchName.PreviewKeyDown
        If e.Key <> Key.Enter OrElse Composing Then Return
        e.Handled = True
        Search()
    End Sub
    Private Sub ClearFilter(Group As ResourceFilter) Handles FilterVersion.ClearRequested, FilterLoader.ClearRequested, FilterTag.ClearRequested, FilterSource.ClearRequested
        Group.ClearSelection()
        StartNewSearch(Group)
    End Sub
    Private Sub StartNewSearch(Optional ChangedFilter As ResourceFilter = Nothing)
        If ChangedFilter Is Nothing Then
            RefreshFilters()
            Search()
        Else
            ChangedFilter.Refresh()
            QueueSearch(300)
        End If
    End Sub
    Private Sub Search() Handles SearchTimer.Tick
        SearchTimer.Stop()
        Page = 0
        Dim Request = LoaderInput()
        If Loader.ShouldStart(Request) Then
            Storage = New ResourceSearcher.SearchResult
            Request.Storage = Storage
            Loader.Start(Request)
        ElseIf PageType = ResourceTypes.Mod AndAlso Target IsNot Nothing AndAlso Mods Is Nothing AndAlso Loader.State = LoadState.Finished Then
            '切换到筛选条件相同的目标时，复用搜索结果，等待新目标的本地 Mod
            Loader.Start(Request, IsForceRestart:=True)
        End If
        ScrollToTop()
    End Sub

    Private Sub RefreshFilters()
        FilterTarget.Refresh()
        FilterVersion.Refresh()
        FilterLoader.Refresh()
        FilterTag.Refresh()
        FilterSource.Refresh()
    End Sub

    Private Sub OpenFilter(Group As ResourceFilter) Handles FilterVersion.Click, FilterLoader.Click, FilterTag.Click, FilterSource.Click
        PanVersionInput.Visibility = (Group Is FilterVersion).ToVisibility
        PanFilterMenu.Width = If(Group Is FilterVersion, 187, If(Group Is FilterTag, 166, 142))
        TextVersion.Text = ""
        PanOptions.DataContext = Group
        ScrollFilter.ScrollToTop()
        '扣除阴影留白，使菜单左边缘与按钮对齐，顶部距按钮底部 5
        Dim Shadow = PanFilterMenu.Margin
        Dim Pos = Group.TranslatePoint(New Point(-Shadow.Left, Group.ActualHeight + 5 - Shadow.Top), PanAlways)
        PopupFilter.PlacementRectangle = New Rect(Pos.X, Pos.Y, PanFilterMenu.Width + Shadow.Left + Shadow.Right, 0)
        PopupFilter.Open(Group.PanBack)
        Group.SetMenuOpen(True)
    End Sub
    Private Sub OptionClick(sender As Object, e As RoutedEventArgs)
        Dim Group = DirectCast(PanOptions.DataContext, ResourceFilter)
        If Group Is FilterSource Then
            Dim SelectedOption = TryCast(e.OriginalSource, MyMenuItem)
            If SelectedOption IsNot Nothing AndAlso SelectedOption.IsChecked Then
                For Each Other In Group.Options
                    If Other IsNot SelectedOption Then Other.IsChecked = False
                Next
            End If
        End If
        StartNewSearch(Group)
    End Sub
    Private Sub FilterClosing() Handles PanFilterMenu.Closing
        Dim Group = DirectCast(PanOptions.DataContext, ResourceFilter)
        Group.SetMenuOpen(False)
        '来源全选时不限来源，关闭菜单前保留勾选，方便继续调整
        If Group Is FilterSource AndAlso FilterSource.Options.All(Function(o) o.IsChecked) Then FilterSource.ClearSelection()
    End Sub
    Private Function PinVersion(Value As String) As MyMenuItem
        Dim Options = FilterVersion.Options
        Dim Item = If(Options.FirstOrDefault(Function(o) CStr(o.Header) = Value),
                      New MyMenuItem With {.Header = Value, .Padding = New Thickness(15, 0, 11, 0)})
        Item.IsChecked = True
        If Options.Take(PinnedVersionCount).Contains(Item) Then Return Item
        Options.Remove(Item)
        Options.Insert(PinnedVersionCount, Item)
        PinnedVersionCount += 1
        Return Item
    End Function
    Private Sub FilterOpened() Handles PopupFilter.Opened
        If PanVersionInput.IsVisible Then
            TextVersion.Focus()
        Else
            PanFilterMenu.Focus()
        End If
    End Sub
    Private Sub AddVersion()
        Dim Value = TextVersion.Text.Trim
        If Value <> "" AndAlso Not FilterVersion.Selected.Contains(Value) Then
            Dim Item = PinVersion(Value)
            Dispatcher.InvokeAsync(AddressOf Item.BringIntoView, System.Windows.Threading.DispatcherPriority.Loaded)
            StartNewSearch(FilterVersion)
        End If
        TextVersion.Text = ""
        TextVersion.Focus()
    End Sub
    Private Sub FilterKeyDown(sender As Object, e As KeyEventArgs) Handles PanFilterMenu.PreviewKeyDown
        Select Case e.Key
            Case Key.Escape
                PopupFilter.IsOpen = False
            Case Key.Enter
                If Not TextVersion.IsKeyboardFocusWithin Then Return
                AddVersion()
            Case Else
                Return
        End Select
        e.Handled = True
    End Sub

#End Region

    '安装已有整合包按钮
    Private Sub BtnSearchInstallModPack_Click(sender As Object, e As EventArgs) Handles BtnSearchInstallModPack.Click
        ModpackInstall()
    End Sub

#Region "资源安装"

    Private Mods As List(Of LocalResourceFile)
    Private ModsReady As TaskCompletionSource(Of Boolean)
    Private Scan As LoaderTask(Of String, List(Of LocalResourceFile))
    Private ReadOnly Choosing As New HashSet(Of (Folder As String, Project As String))
    Private ReadOnly Running As New Dictionary(Of LoaderBase, (Folder As String, Projects As String(), Moves As List(Of ResourceTransfer), Scan As LoaderBase))
    Private ReadOnly Refreshing As New HashSet(Of String)

    Private Sub WaitForMods()
        If Not Loader.Input.Storage.Results.Any Then Return
        Dim Ready = RunInUiWait(Function() If(Target IsNot Nothing AndAlso Mods Is Nothing, ModsReady.Task, Nothing))
        If Ready Is Nothing Then Return
        Loader.Progress = (1 + Loader.Progress) / 2
        If Not Ready.Result Then Throw New IOException("读取本地 Mod 失败", Scan.Error)
        If Loader.IsCanceled Then Throw New OperationCanceledException
    End Sub

    Private Sub RefreshMods()
        Dim Instance = Target
        If Instance Is Nothing Then Return
        Dim Folder = Instance.PathIndie
        '等待中的搜索只由最新一次扫描唤醒，已有清单时仍在后台刷新
        If Mods Is Nothing AndAlso (ModsReady Is Nothing OrElse ModsReady.Task.IsCompleted) Then ModsReady = New TaskCompletionSource(Of Boolean)
        Scan = New LoaderTask(Of String, List(Of LocalResourceFile))("读取本地 Mod", Sub(l) LocalResourceFileLoad(l, Instance.Version))
        AddHandler Scan.OnStateChangedUi,
        Sub(Task, State, OldState)
            If State = LoadState.Loading Then Return
            '连续安装时，等同一目录的最后一次扫描完成再解锁，避免按旧列表重复安装
            If Task IsNot Scan OrElse Target IsNot Instance Then Return
            Refreshing.Clear()
            If State = LoadState.Finished Then
                Mods = Scan.Output
            ElseIf State = LoadState.Failed AndAlso Mods IsNot Nothing Then
                Logger.Error(Task.Error, "读取本地 Mod 失败", LogBehavior.Toast)
            End If
            ModsReady.TrySetResult(Mods IsNot Nothing)
            RefreshActions()
        End Sub
        Scan.Start(Folder & "mods\")
    End Sub

    Private Sub RefreshActions()
        For Each Row In PanProjects.Children.OfType(Of MyResourceItem)
            RefreshAction(Row)
        Next
    End Sub

    Public Sub RefreshAction(Row As MyResourceItem)
        Dim CanInstall = If(PageType = ResourceTypes.ModPack, CanDownloadMc, Target IsNot Nothing AndAlso PageType <> ResourceTypes.DataPack)
        Dim ActionName = If(CanInstall, "安装", "下载")
        Dim Project = DirectCast(Row.Tag, ResourceProject)
        Dim Local = ResourceInstall.FindLocal(Mods, Project)
        Dim Folder = Target?.PathIndie
        Dim Key = Project.InstallKey
        Dim Preparing = Choosing.Contains((Folder, Key))
        Dim Busy = Preparing OrElse Running.Values.Any(Function(t) PathUtils.IsSame(t.Folder, Folder) AndAlso t.Projects.Contains(Key))
        Dim CanUpdate = Not Busy AndAlso Local IsNot Nothing AndAlso Local.IsEnabled AndAlso Local.HasUpdateFor(Target)
        Row.StateIcon.Visibility = (Not Busy).ToVisibility()
        Row.ActionIcon.Visibility = Busy.ToVisibility()
        Row.BtnAction.ColorType = If(Busy OrElse Local Is Nothing OrElse CanUpdate, MyButton.ColorState.Highlight, MyButton.ColorState.Normal)
        Row.BtnAction.IsEnabled = Not Busy AndAlso (PageType <> ResourceTypes.Mod OrElse Target Is Nothing OrElse
            (Mods IsNot Nothing AndAlso Not Refreshing.Contains(Key)))
        Row.BtnAction.ToolTip = Nothing
        Dim Rotation = DirectCast(Row.ActionIcon.RenderTransform, RotateTransform)
        Rotation.BeginAnimation(RotateTransform.AngleProperty, Nothing)
        If Busy Then
            Row.ActionText.Text = If(Preparing, "获取中", ActionName & "中")
            If AniSpeed < 200 Then Rotation.BeginAnimation(RotateTransform.AngleProperty, New Animation.DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(900)) With {.RepeatBehavior = Animation.RepeatBehavior.Forever})
        ElseIf Local Is Nothing Then
            Row.ActionText.Text = ActionName
            Row.StateIcon.Data = Geometry.Parse("M1.6,6.85 H11.4 M6.5,1.95 V11.75")
            Row.StateIcon.StrokeThickness = 1.35
        ElseIf Not Local.IsEnabled Then
            Row.BtnAction.ToolTip = "启用该 Mod"
            Row.ActionText.Text = "已禁用"
            Row.StateIcon.Data = Geometry.Parse("M1.7,6.85 H11.3")
            Row.StateIcon.StrokeThickness = 1.55
        ElseIf CanUpdate Then
            Row.ActionText.Text = "更新"
            Row.StateIcon.Data = Geometry.Parse("M6.5,12.05 V1.85 M1.9,6.45 6.5,1.85 11.1,6.45")
            Row.StateIcon.StrokeThickness = 1.3
        Else
            Row.ActionText.Text = "已安装"
            Row.StateIcon.Data = Geometry.Parse("M1.3,6.95 5,10.55 11.7,3.35")
            Row.StateIcon.StrokeThickness = 1.5
        End If
    End Sub

    Private Async Function ChooseFiles(Row As MyResourceItem, Instance As McInstance, LocalMods As List(Of LocalResourceFile), Local As LocalResourceFile) As Task(Of ResourceInstall)
        Dim Request = Row.Request
        Dim Project = DirectCast(Row.Tag, ResourceProject)
        Dim PreferCurrent = Local IsNot Nothing AndAlso Not Local.HasUpdateFor(Instance)
        Dim IsModPack = Request.Type = ResourceTypes.ModPack
        Dim Direct = IsModPack OrElse (Not PreferCurrent AndAlso Request.GameVersion IsNot Nothing AndAlso
            (Request.Type <> ResourceTypes.Mod OrElse Request.ModLoaders.Flags.IsSingle))
        Dim Prepare As New LoaderTask(Of Integer, (Main As ResourceChoice, Plan As ResourceInstall))("获取资源版本列表",
        Sub(Task)
            Dim Main As New ResourceChoice(Project, Request.Type, Request.GameVersions, Request.ModLoaders, Local)
            If Not Main.Files.Any Then Return
            Main.PrepareFilters(IncludeDependencies:=LocalMods IsNot Nothing AndAlso Not Main.OnlyCurrent)
            If IsModPack Then Main.Selected = Main.GameFilters.First.Files.First '最新 MC 版本下发布最晚的整合包
            If PreferCurrent Then Main.Selected = If(Main.Files.FirstOrDefault(AddressOf Main.IsCurrent), Main.Selected)
            Task.Output = (Main, If(Direct AndAlso Not Main.OnlyCurrent AndAlso Not Main.Selected.LoaderUnmarked, New ResourceInstall(Main, LocalMods), Nothing))
        End Sub)
        If Direct AndAlso Request.Type <> ResourceTypes.Map Then
            '先在后台获取兼容文件和前置，只有需要用户选择时才打开弹窗
            RefreshAction(Row)
            Dim Ready As New TaskCompletionSource(Of LoadState)(TaskCreationOptions.RunContinuationsAsynchronously)
            AddHandler Prepare.OnStateChangedUi, Sub(l, State, OldState) If State <> LoadState.Loading Then Ready.TrySetResult(State)
            Prepare.Start(1)
            If Await Ready.Task = LoadState.Canceled OrElse Target IsNot Instance Then Return Nothing
            If Prepare.State = LoadState.Failed Then Throw Prepare.Error
            Dim Plan = Prepare.Output.Plan
            If Plan IsNot Nothing AndAlso Plan.Conflict Is Nothing AndAlso Plan.Items.Count = 1 AndAlso Plan.Items(0).NeedsDownload Then Return Plan
        Else
            Await Task.Yield() '让按钮先处理完鼠标抬起事件，再进入模态弹窗
        End If
        Dim Picker As ResourcePicker = Nothing
        Dim Title = If(Local Is Nothing, "选择版本：", "更改版本：") & Project.GetControlTitle(True).Title
        Dim Result = MyMsgBoxSelect(Nothing, Title, "确认", "取消", Configure:=
        Sub(Box)
            Picker = New ResourcePicker(Box, If(Request.Type = ResourceTypes.DataPack, Nothing, Instance), LocalMods,
                                        Prepare, Direct, Request.GameVersion Is Nothing)
        End Sub)
        If Not Result.HasValue Then
            Prepare.Cancel()
        ElseIf Result.Value = 0 Then
            If Prepare.State = LoadState.Failed Then Throw Prepare.Error
            Hint("没有符合当前筛选条件的文件，请在详情页手动选择。")
            Row.OpenDetail()
        Else
            Return Picker.Plan
        End If
        Return Nothing
    End Function

    Private Shared Sub CheckTarget(Instance As McInstance, Folder As String)
        If Instance Is Nothing Then Return
        Try
            Instance.GetJsonPath() '找不到可用的版本 JSON 时会抛出异常
            If Instance.State <> McInstance.McInstanceState.Error AndAlso PathUtils.IsSame(Instance.PathIndie, Folder) Then Return
        Catch ex As Exception
            Logger.Warn(ex, "找不到目标版本")
        End Try
        Throw New IOException("目标版本已失效，请重新选择 MC 版本。")
    End Sub

    Public Async Sub InstallResource(Row As MyResourceItem)
        If Not Row.BtnAction.IsEnabled Then Return
        Dim Project = DirectCast(Row.Tag, ResourceProject)
        Dim Instance = Target
        Dim LocalMods = Mods
        Dim Local = ResourceInstall.FindLocal(LocalMods, Project)
        Dim Enabling = Local IsNot Nothing AndAlso Not Local.IsEnabled
        Dim Enabled As LocalResourceFile = Nothing
        Dim Folder = Instance?.PathIndie
        Dim Key = (Folder, Project.InstallKey)
        '同一目录的同一项目只允许同时选择一次
        If Not Choosing.Add(Key) Then Return
        Try
            If Enabling AndAlso MyMsgBox($"是否启用【{Project.GetControlTitle(True).Title}】Mod？", "启用确认", "启用", "取消") <> 1 Then
                Enabling = False '取消时无需重新扫描 Mod
                Return
            End If
            CheckTarget(Instance, Folder)
            If Enabling Then
                Enabled = Await Task.Run(Function() Local.SetEnabled(True))
                If Enabled Is Nothing Then Return
                LocalMods(LocalMods.IndexOf(Local)) = Enabled
                Hint($"已启用：{Project.GetControlTitle(True).Title}", HintType.Green)
                Return
            ElseIf Local IsNot Nothing AndAlso Settings.Get(Of Boolean)("VersionAdvanceDisableModUpdate", Instance:=Instance) Then
                Hint("该版本已禁止更新 Mod，可在版本设置中关闭此限制")
                Return
            End If
            Dim Plan = Await ChooseFiles(Row, Instance, LocalMods?.ToList(), Local) '后台解析前置期间，其他安装任务可能会修改列表
            If Plan Is Nothing Then Return
            CheckTarget(Instance, Folder)
            Dim Main = Plan.Items(0)
            If PageType = ResourceTypes.ModPack AndAlso CanDownloadMc Then
                PageDownloadResourceDetail.InstallPack(Project, Main.Selected, Row.PathLogo.ActualSource, Sub(l) Track(l, Folder, {Project.InstallKey}))
                Return
            End If
            Dim SavePath As String = Nothing
            If Instance Is Nothing OrElse PageType = ResourceTypes.DataPack Then
                Dim Name = Main.Selected.DownloadName(Project)
                SavePath = Dialogs.SaveFile("选择保存位置", Name, If(Folder, PageDownloadResourceDetail.CachedFolder.GetOrDefault(PageType, McFolderSelected)),
                                            {(PathUtils.GetExtension(Name), TypeNameSpaced & "文件")})
                If SavePath Is Nothing Then Return
                PageDownloadResourceDetail.CachedFolder(PageType) = PathUtils.RemoveLastPart(SavePath)
            End If
            StartDownload(Plan, Instance, Folder, SavePath)
        Catch ex As Exception
            Logger.Error(ex, If(Enabling, "启用 Mod 失败", $"安装{TypeNameSpaced}失败"), LogBehavior.Toast)
        Finally
            Choosing.Remove(Key)
            If Enabling Then RefreshInstalled(Folder, {Project.InstallKey}, Enabled Is Nothing OrElse LocalMods IsNot Mods)
            RefreshActions()
        End Try
    End Sub

    Private Sub Track(Task As LoaderBase, Folder As String, Projects As String(), Optional Moves As List(Of ResourceTransfer) = Nothing)
        Running.Add(Task, (Folder, Projects, Moves, If(Scan?.State = LoadState.Finished, Scan, Nothing)))
        AddHandler Task.OnStateChangedUi, AddressOf TaskChanged
        TaskChanged(Task, Task.State, LoadState.Waiting) '整合包的安装任务可能已经结束
    End Sub

    Private Async Sub TaskChanged(Loader As LoaderBase, State As LoadState, Previous As LoadState)
        If State >= LoadState.Finished Then
            RemoveHandler Loader.OnStateChangedUi, AddressOf TaskChanged
            Dim Info = Running(Loader)
            If State <> LoadState.Finished AndAlso Info.Moves IsNot Nothing Then Await Task.Run(Sub() ResourceTransfer.Cleanup(Info.Moves))
            If PageType = ResourceTypes.Mod AndAlso Info.Folder IsNot Nothing Then
                Dim Rescan = True
                If State = LoadState.Finished AndAlso Info.Moves IsNot Nothing AndAlso Info.Scan IsNot Nothing AndAlso
                   Info.Scan Is Scan AndAlso PathUtils.IsSame(Target?.PathIndie, Info.Folder) Then
                    Try
                        Dim Instance = Target
                        Dim Installed = Await Task.Run(Function() ResourceTransfer.GetInstalledMods(Info.Moves, Instance.Version.VanillaName))
                        '切换实例或重新扫描后，原清单里的本地记录可能已经失效
                        If Target Is Instance AndAlso Info.Scan Is Scan AndAlso Mods Is Scan.Output Then
                            For Each Move In Info.Moves
                                If Move.Choice.Local IsNot Nothing Then Mods.Remove(Move.Choice.Local)
                            Next
                            Mods.AddRange(Installed)
                            Rescan = False
                        End If
                    Catch ex As Exception
                        Logger.Warn(ex, "获取已安装的 Mod 信息失败，将重新扫描")
                    End Try
                End If
                RefreshInstalled(Info.Folder, Info.Projects, Rescan)
            End If
            Running.Remove(Loader)
        End If
        RefreshActions()
    End Sub

    Private Sub RefreshInstalled(Folder As String, Projects As String(), Rescan As Boolean)
        If PathUtils.IsSame(Target?.PathIndie, Folder) AndAlso (Rescan OrElse Scan?.Output IsNot Mods) Then
            Refreshing.UnionWith(Projects)
            RefreshMods()
        End If
        If FrmInstanceMod?.IsVisible AndAlso PathUtils.IsSame(PageInstanceLeft.Instance?.PathIndie, Folder) Then FrmInstanceMod.ReloadModList(True)
    End Sub

    Private Sub StartDownload(Plan As ResourceInstall, Instance As McInstance, Folder As String, SavePath As String)
        Dim Main = Plan.Items(0)
        Dim Changes = Plan.Items.Where(Function(c) c.Changed).ToList
        Dim Projects = Changes.Union({Main}).Select(Function(c) c.Project.InstallKey).ToArray
        If Running.Values.Any(Function(t) PathUtils.IsSame(t.Folder, Folder) AndAlso t.Projects.Intersect(Projects).Any) OrElse
           (PathUtils.IsSame(Target?.PathIndie, Folder) AndAlso Refreshing.Overlaps(Projects)) OrElse
           Projects.Any(Function(k) k <> Main.Project.InstallKey AndAlso Choosing.Contains((Folder, k))) Then
            Hint("该 Mod 或其前置正在被其他任务占用，请稍后再试", HintType.Red)
            Return
        End If
        Dim Moves As New List(Of ResourceTransfer)
        Dim Kind = If(PageType = ResourceTypes.Shader AndAlso Main.Selected.ResourceType = ResourceTypes.ResourcePack, ResourceTypes.ResourcePack, PageType)
        Dim Directory = Folder & Resource.GetSubFolder(Kind)
        For Each Item In Changes
            Dim File = Item.Selected
            Dim NeedsDownload = Item.NeedsDownload
            Dim Destination = If(NeedsDownload, SavePath, Item.Local.EnabledFullName)
            If Destination Is Nothing Then
                Dim Name = File.DownloadName(Item.Project)
                If Name = "" OrElse Name = "." OrElse Name = ".." OrElse Name.IndexOfAny({"\"c, "/"c, ":"c}) >= 0 Then Throw New IOException($"无效的文件名：{Name}")
                Destination = Directory & Name
            End If
            If DirectoryUtils.Exists(Destination) OrElse Moves.Any(Function(m) PathUtils.IsSame(m.Destination, Destination)) Then Throw New Exception($"目标位置已被占用：{Destination}")
            Dim Entry As New ResourceTransfer With {.Choice = Item, .Destination = Destination}
            If Item.Local IsNot Nothing Then Entry.Original = Item.Local.File.FullName
            If FileUtils.Exists(Destination) AndAlso Not PathUtils.IsSame(Entry.Original, Destination) Then
                If SavePath Is Nothing Then
                    Select Case PageType
                        Case ResourceTypes.ResourcePack, ResourceTypes.Shader, ResourceTypes.Map
                            If MyMsgBox($"已存在同名文件，是否覆盖？{vbCrLf}{PathUtils.GetLastPart(Destination)}", "覆盖确认", "覆盖", "取消") <> 1 Then Return
                        Case Else
                            Throw New IOException($"目标文件夹已有同名文件：{Destination}")
                    End Select
                End If
                Entry.Original = Destination
            End If
            If NeedsDownload Then
                Dim Temp = Path.Combine(PathUtils.RemoveLastPart(Destination), Guid.NewGuid().ToString("N") & ".tmp")
                Entry.Download = File.ToNetFile(Temp, If(Item Is Main, ResourceVersion.DownloadReason.Standalone, ResourceVersion.DownloadReason.Dependency))
            End If
            Moves.Add(Entry)
        Next
        Dim Files = Moves.Select(Function(m) m.Download).Where(Function(f) f IsNot Nothing).ToList
        Dim Steps As New List(Of LoaderBase)
        If Files.Any Then Steps.Add(New LoaderDownload("下载文件", Files) With {.ProgressWeight = 6})
        Steps.Add(New LoaderTask(Of Integer, Integer)("安装文件",
        Sub(l)
            CheckTarget(Instance, Folder)
            Dim Cancel = l.Parent.CreateCancellationToken()
            SyncLock Moves
                ResourceTransfer.Apply(Moves, Cancel)
            End SyncLock
        End Sub))
        Dim Download As New LoaderCombo(Of Integer)($"{TypeNameSpaced}下载：{Main.Project.TranslatedName} ", Steps)
        AddHandler Download.OnStateChangedUi,
        Sub(l, State, Previous)
            If State < LoadState.Finished Then Return
            If PageType = ResourceTypes.Map AndAlso State = LoadState.Finished Then
                Hint("地图下载完成！", HintType.Green)
            Else
                LoaderStateChangedHintOnly(l)
            End If
            If State = LoadState.Finished Then PageDownloadResourceDetail.OpenDownloadLocation(PageType, If(SavePath, Directory))
        End Sub
        Download.Start(1)
        Track(Download, Folder, Projects, Moves)
        LoaderTaskbarAdd(Download)
        FrmMain.BtnExtraDownload.ShowRefresh()
        FrmMain.BtnExtraDownload.Ribble()
    End Sub

#End Region

End Class
