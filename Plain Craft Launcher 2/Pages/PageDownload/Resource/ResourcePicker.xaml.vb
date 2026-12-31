Public Class ResourcePicker
    Private ReadOnly Box As MyMsgSelect
    Private ReadOnly MainTitle As String
    Private ReadOnly ReviewTitle As String = "下载确认"
    Private ReadOnly Mods As List(Of LocalResourceFile)
    Private ReadOnly SkipButton As New MyButton With {.Text = "不下载", .UseLayoutRounding = True, .HorizontalAlignment = HorizontalAlignment.Left, .Margin = New Thickness(7, 0, 0, 0)}
    Private Editing As ResourceChoice
    Private Returning As Boolean
    Private Revision As Integer
    Public Plan As ResourceInstall

    Public Sub New(Box As MyMsgSelect, Target As McInstance, Mods As List(Of LocalResourceFile),
                   Prepare As LoaderTask(Of Integer, (Main As ResourceChoice, Plan As ResourceInstall)),
                   Direct As Boolean, Wide As Boolean)
        InitializeComponent()
        Me.Box = Box
        Me.Mods = Mods
        MainTitle = Box.LabTitle.Text
        Box.LabTitle.Margin = New Thickness(7, -1, 7, 9)
        Box.LabTitle.TextTrimming = TextTrimming.CharacterEllipsis
        Box.PanCaption.Visibility = Visibility.Collapsed
        Box.MaxHeight = 481
        Box.PanMain.VerticalAlignment = VerticalAlignment.Stretch
        Box.PanMain.Children.Add(Me)
        SkipButton.Padding = Box.Btn2.Padding
        SkipButton.TextPadding = Box.Btn2.TextPadding
        SetRow(SkipButton, 4)
        Box.PanMain.Children.Add(SkipButton)
        AddHandler SkipButton.Click, Sub() Resolve(Skip:=True)
        If Target IsNot Nothing Then ReviewTitle = "安装确认"
        AddHandler Box.Unloaded, Sub() Revision += 1

        Box.Width = If(Wide, 686, 566)
        If Direct Then Box.LabTitle.Text = ReviewTitle
        Box.Btn1.IsEnabled = False
        SkipButton.Visibility = Visibility.Collapsed
        Dim ShowChoices As Action =
        Sub()
            Dim Main = Prepare.Output.Main
            If Prepare.State = LoadState.Canceled Then
                Box.Finish(Nothing)
            ElseIf Prepare.State <> LoadState.Finished OrElse Main Is Nothing Then
                Box.Finish(0)
            Else
                Load.Visibility = Visibility.Collapsed
                Box.Width = If(Main.GameFilters.Count > 1, 686, 566)
                Plan = Prepare.Output.Plan
                If Plan Is Nothing Then ShowPicker(Main) Else ShowReview()
            End If
        End Sub
        '缓存可能立即返回空列表，需等弹窗加载后才能正常关闭
        If Prepare.State = LoadState.Finished Then
            AddHandler Box.Loaded, Sub() ShowChoices()
        Else
            Load.State = Prepare
            AddHandler Prepare.OnStateChangedUi, Sub(l, State, OldState) If State <> LoadState.Loading Then ShowChoices()
            AddHandler Box.Loaded, Sub() Prepare.Start(1)
        End If
    End Sub

    Private Sub ShowPicker(Item As ResourceChoice)
        Returning = Plan IsNot Nothing
        Editing = Item.Edit()
        Dim Dependency = Returning AndAlso Item IsNot Plan.Items(0)
        Box.PanMain.RowDefinitions(2).Height = New GridLength(20)
        PanConfirm.Visibility = Visibility.Collapsed
        PanPicker.Visibility = Visibility.Visible
        Box.LabTitle.Text = If(Dependency, "选择版本：" & Item.Project.GetControlTitle(True).Title, MainTitle)
        SkipButton.Visibility = Dependency.ToVisibility
        Box.Btn2.Text = If(Returning, "返回", "取消")
        Box.GoBack = If(Returning, Sub() ShowReview(), Nothing)
        If Returning Then Box.Confirm = Sub() Resolve()
        Box.Btn1.IsEnabled = Returning
        PanGames.Children.Clear()
        Dim Active = Item.GameFilters.FirstOrDefault(Function(f) Item.Game IsNot Nothing AndAlso f.Game = Item.Game, Function(f) f.Files.Contains(Item.Selected))
        ScrollGames.Visibility = (Item.GameFilters.Count > 1).ToVisibility
        If Item.GameFilters.Count > 1 Then
            For Each Filter As ResourceChoice.GameFilter In Item.GameFilters
                Dim Row As New MyListItem With {.Title = If(Filter.Game, "其他"), .Height = 36, .Type = MyListItem.CheckType.RadioBox, .IsScaleAnimationEnabled = False}
                PanGames.Children.Add(Row)
                If Filter Is Active Then Row.SetChecked(True, False, False)
                AddHandler Row.Check, Sub() ShowLoaders(Filter)
            Next
            ScrollGames.ScrollToVerticalOffset(Math.Max(0, Item.GameFilters.IndexOf(Active) - 2) * 36)
        End If
        ShowLoaders(Active)
    End Sub

    Private Sub ShowLoaders(Filter As ResourceChoice.GameFilter)
        Editing.Game = Filter.Game
        If (Editing.Loader And Filter.Loaders) = 0 Then Editing.Loader = ModLoaders.None
        PanLoaders.Visibility = (Filter.Loaders <> ModLoaders.None).ToVisibility
        PanLoaders.Children.Clear()
        If Filter.Loaders <> ModLoaders.None Then
            For Each Loader In {ModLoaders.None}.Concat(Filter.Loaders.Flags)
                Dim Btn As New MyRadioButton With {.Text = If(Loader = ModLoaders.None, "全部加载器", Loader.ToString), .Height = 27, .Margin = New Thickness(4, 0, 4, 0),
                    .ColorType = MyRadioButton.ColorState.Highlight}
                Btn.ShapeLogo.Visibility = Visibility.Collapsed
                Btn.LabText.Margin = New Thickness(12, 0, 12, 0)
                PanLoaders.Children.Add(Btn)
                If Editing.Loader = Loader Then Btn.SetChecked(True, False, False)
                AddHandler Btn.Check,
                Sub()
                    Editing.Loader = Loader
                    ShowFiles(Filter)
                End Sub
            Next
        End If
        ShowFiles(Filter)
    End Sub

    Private VisibleFiles As List(Of ResourceVersion)
    Private UseFileName As Boolean
    Private Sub ShowFiles(Filter As ResourceChoice.GameFilter)
        VisibleFiles = If(Editing.Loader = ModLoaders.None, Filter.Files, Filter.Files.Where(Function(f) f.ModLoaders.HasFlagF(Editing.Loader)).ToList)
        UseFileName = VisibleFiles.DistinctBy(Function(f) f.Display).Count <> VisibleFiles.Count
        Dim SelectedIndex = Math.Max(0, VisibleFiles.IndexOf(Editing.Selected))
        Dim First = Math.Max(0, SelectedIndex - 3)
        PanFiles.Children.Clear()
        '用等高的空控件占位，避免勾选单选项时初始化同组的所有文件行
        For Each File In VisibleFiles
            PanFiles.Children.Add(New FrameworkElement With {.Height = ResourceVersion.RowHeight})
        Next
        ScrollFiles.ScrollToVerticalOffset(First * ResourceVersion.RowHeight)
        FillRows(First)
        FileRow(SelectedIndex).SetChecked(True, False, False)
    End Sub

    Private Function FileRow(Index As Integer) As MyListItem
        Dim Element As FrameworkElement = PanFiles.Children(Index)
        If TypeOf Element Is MyListItem Then Return Element
        Dim File = VisibleFiles(Index)
        Dim Row = File.CreateListItem(UseFileName, ForPicker:=True)
        Dim Badge As String = ""
        If File.Id = Editing.Pinned Then
            Badge = "指定版本"
        ElseIf Editing.IsCurrent(File) Then
            Badge = "当前版本"
        ElseIf Index = 0 Then
            Badge = "最新版"
        End If
        If Badge <> "" Then
            Dim Label As New TextBlock With {.Text = Badge, .FontSize = 12, .Opacity = 0.7, .Foreground = FindResource("ColorBrush2"),
                                            .Margin = New Thickness(10, 0, 0, 0), .RenderTransform = New TranslateTransform(0, -0.5)}
            Row.Inlines.Add(New InlineUIContainer(Label) With {.BaselineAlignment = BaselineAlignment.Center})
        End If
        AddHandler Row.Check,
        Sub()
            Editing.Selected = File
            If Not Returning AndAlso Not Editing.OnlyCurrent Then Resolve()
        End Sub
        PanFiles.Children.RemoveAt(Index)
        PanFiles.Children.Insert(Index, Row)
        Return Row
    End Function
    Private Sub FillRows(First As Integer)
        For i = Math.Max(0, First - 1) To Math.Min(PanFiles.Children.Count - 1, First + 9)
            FileRow(i)
        Next
    End Sub
    Private Sub ScrollFilesChanged() Handles ScrollFiles.ScrollChanged
        FillRows(Math.Floor(ScrollFiles.VerticalOffset / ResourceVersion.RowHeight))
    End Sub

    Private Async Sub Resolve(Optional Skip As Boolean = False)
        '快速切换文件或返回清单后，丢弃先前异步解析的结果
        Revision += 1
        Dim Current = Revision
        Dim Edited = Editing.Edit()
        Dim Main = Edited
        Dim Previous As List(Of ResourceChoice) = Nothing
        If Returning Then
            Edited.Skip = Skip
            Dim Original = Plan.Items(0)
            If Edited.Project.Id <> Original.Project.Id Then
                Main = Original
                Previous = Plan.Items.Select(Function(c) If(c.Project.Id = Edited.Project.Id, Edited, c)).ToList
            ElseIf Edited.Selected Is Original.Selected AndAlso Edited.Game = Original.Game AndAlso Edited.Loader = Original.Loader Then
                '只有文件和筛选都没变时才能沿用清单，改选 MC 版本后可能有新的指定前置可用
                ShowReview()
                Return
            End If
        End If
        Box.Btn1.IsEnabled = False
        Try
            Dim Result = If(Mods Is Nothing, New ResourceInstall(Main, Nothing), Await Task.Run(Function() New ResourceInstall(Main, Mods, Previous)))
            If Current <> Revision Then Return
            Plan = Result
            If Returning Then
                ShowReview()
            Else
                Dim NeedsReview = Plan.Items.Count > 1 OrElse Plan.Conflict IsNot Nothing
                Box.Confirm = If(NeedsReview, Sub() ShowReview(), Sub() Box.Finish(1))
                Box.Btn1.Text = If(NeedsReview, "继续", "确认")
                Box.Btn1.IsEnabled = Main.Changed OrElse NeedsReview
            End If
        Catch ex As Exception
            If Current <> Revision Then Return
            Logger.Error(ex, "获取前置版本失败", LogBehavior.Toast)
            If Returning Then ShowReview()
        End Try
    End Sub

    Private Sub ShowReview()
        Revision += 1
        Box.PanMain.RowDefinitions(2).Height = New GridLength(8)
        Box.LabTitle.Text = ReviewTitle
        Box.GoBack = Nothing
        Box.Confirm = Sub() Box.Finish(1)
        Box.Btn1.Text = "确认"
        Box.Btn1.IsEnabled = Plan.Items.Any(Function(c) c.Changed)
        Box.Btn2.Text = "取消"
        SkipButton.Visibility = Visibility.Collapsed
        PanPicker.Visibility = Visibility.Collapsed
        PanConfirm.Visibility = Visibility.Visible
        PanReview.Children.Clear()
        Dim Notes As New List(Of String)
        Dim ChangedDependencies As New List(Of String)
        Dim ToEnable As New List(Of String)
        For i = 0 To Plan.Items.Count - 1
            Dim Item = Plan.Items(i)
            Dim File = Item.Selected
            Dim Main = i = 0
            If i = 1 Then PanReview.Children.Add(New TextBlock With {.Text = "前置 Mod", .Margin = New Thickness(8, 20, 0, 5),
                .FontSize = 13, .FontWeight = FontWeights.Bold, .Foreground = FindResource("ColorBrushGray2")})
            Dim Name = Item.Project.GetControlTitle(True)
            Dim Duplicate = Item.Files.DistinctBy(Function(f) f.Display).Count <> Item.Files.Count
            Dim FileTitle = File.GetListTitle(Duplicate)
            Dim Info = FileTitle
            If File.ReleaseType <> ResourceVersion.ReleaseTypes.Release Then Info = $"{File.ReleaseType} 版，{Info}"
            If File.LoaderUnmarked Then Info = "未知加载器，" & Info
            Info = If(Item.Skip, "不下载", Info & "，更新于 " & StringUtils.FormatTimeSpan(File.ReleaseDate - Date.Now, False))
            '前置即使只有一个文件也能选择不下载
            Dim CanEdit = Not Main OrElse Item.Files.Count > 1 OrElse Item.GameFilters.Count > 1 OrElse Item.GameFilters(0).Loaders <> ModLoaders.None
            Dim Row As New MyListItem With {.Title = Name.Title & Name.SubTitle, .Info = Info,
                .Height = 48, .PaddingLeft = 3, .Logo = If(Item.Project.LogoUrl = "", PathImage & "Icons/NoIcon.png", Item.Project.LogoUrl),
                .MinPaddingRight = If(CanEdit, 26, 10), .IsMouseOverAnimationEnabled = CanEdit}
            If Item.Skip Then
                Row.LabTitle.Opacity = 0.55
                Row.PathLogo.Opacity = 0.55
            End If
            If Item.WillEnable Then ToEnable.Add(Name.Title)
            If Item.Local IsNot Nothing AndAlso Item.NeedsDownload Then
                Dim Current = If(Item.Local.ProjectVersion?.GetListTitle(Duplicate), Item.Local.EnabledName)
                Row.ToolTip = $"当前版本：{Current}{vbCrLf}将修改为：{FileTitle}"
                If Not Main Then ChangedDependencies.Add(Name.Title)
            Else
                AddHandler Row.MouseEnter, Sub() Row.ToolTip = If(IsTextTrimmed(Row.LabInfo), Row.Info, Nothing)
            End If
            If Not Item.Skip AndAlso Item.Pinned <> "" AndAlso Item.Pinned <> File.Id Then Notes.Add($"「{Name.Title}」的版本与作者指定的不同，可能导致出错。")
            PanReview.Children.Add(Row)
            If Not CanEdit Then Continue For
            Row.Type = MyListItem.CheckType.Clickable
            Dim Arrow As New Shapes.Path With {.Data = Geometry.Parse(MyCard.SwapLogoData), .Stretch = Stretch.Uniform, .Height = 6, .Width = 10,
                .RenderTransform = New RotateTransform(270), .RenderTransformOrigin = New Point(0.5, 0.5),
                .IsHitTestVisible = False}
            Arrow.SetResourceReference(Shapes.Path.FillProperty, "ColorBrush1")
            SetColumn(Arrow, 4)
            SetRowSpan(Arrow, 4)
            Row.Children.Add(Arrow)
            AddHandler Row.MouseEnter, Sub() AniStart(AaColor(Arrow, Shapes.Path.FillProperty, "ColorBrush2", 90), "Resource Arrow " & Row.Uuid)
            AddHandler Row.MouseLeave, Sub() AniStart(AaColor(Arrow, Shapes.Path.FillProperty, "ColorBrush1", 90), "Resource Arrow " & Row.Uuid)
            AddHandler Row.Click, Sub() ShowPicker(Item)
        Next
        HintEnable.Text = If(ToEnable.Any, "将启用前置：" & ToEnable.Join("、"), "")
        HintEnable.Visibility = (HintEnable.Text <> "").ToVisibility
        If ChangedDependencies.Any Then Notes.Insert(0, $"将修改 {ChangedDependencies.Join("、")} 的版本，可能影响其他依赖{If(ChangedDependencies.Count = 1, "它", "它们")}的 Mod。")
        HintWarning.Theme = If(Plan.Conflict Is Nothing, MyHint.Themes.Yellow, MyHint.Themes.Red)
        If Plan.Conflict IsNot Nothing Then Notes.Insert(0, Plan.Conflict)
        HintWarning.Text = Notes.Join(vbCrLf)
        HintWarning.Visibility = (HintWarning.Text <> "").ToVisibility
    End Sub
End Class
