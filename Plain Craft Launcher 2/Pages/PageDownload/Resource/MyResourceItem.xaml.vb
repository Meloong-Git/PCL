Public Class MyResourceItem

#Region "基础属性"
    Public Uuid As Integer = GetUuid()
    Friend Request As ResourceSearcher.SearchRequest

    Private Sub MyResourceItem_Loaded() Handles Me.Loaded
        LogoOutline.BorderThickness = New Thickness(1 / VisualTreeHelper.GetDpi(Me).DpiScaleX)
    End Sub
    Protected Overrides Sub OnDpiChanged(oldDpi As DpiScale, newDpi As DpiScale)
        MyBase.OnDpiChanged(oldDpi, newDpi)
        LogoOutline.BorderThickness = New Thickness(1 / newDpi.DpiScaleX)
    End Sub

    Public Sub Setup(Page As PageResource)
        For Each Label In {LabVersion, LabDownload, LabTime}
            If Label.Text.StartsWithF("1") Then Label.RenderTransform = New TranslateTransform(-1, 0)
        Next
        If LabTags.Text = "" Then PathTags.Visibility = Visibility.Collapsed
        For Each Label In {LabVersion, LabTags, LabTitle}
            AddHandler Label.MouseEnter, Sub() Label.ToolTip = If(IsTextTrimmed(Label), If(Label Is LabTitle, Title, Label.Text), Nothing)
        Next
        If Page Is Nothing Then Return
        PanAction.Visibility = Visibility.Visible
        AddHandler BtnAction.Click, Sub() Page.InstallResource(Me)
        Page.RefreshAction(Me)
    End Sub

    '标题
    Public Property Title As String
        Get
            Return New TextRange(LabTitle.ContentStart, LabTitle.ContentEnd).Text '包含通过 Inlines 添加的副标题
        End Get
        Set(value As String)
            If LabTitle.Text = value Then Return
            LabTitle.Text = value
        End Set
    End Property

    '描述
    Public Property Description As String
        Get
            Return LabInfo.Text
        End Get
        Set(value As String)
            If LabInfo.Text = value Then Return
            LabInfo.Text = value
            If LabInfo.IsMouseOver Then RefreshDescriptionToolTip()
        End Set
    End Property
    ''' <summary>
    ''' 资源信息更新后触发。
    ''' </summary>
    Public Sub UpdateInfo(sender As Object, e As EventArgs)
        Dim Project = DirectCast(sender, ResourceProject)
        Description = If(Project.ChineseDescription, Project.Description)?.ReplaceLineEndings("")
    End Sub
    '指向时扩展描述
    Private Sub RefreshDescriptionToolTip() Handles LabInfo.MouseEnter
        Dim Project = DirectCast(Tag, ResourceProject)
        If Project.ChineseDescription IsNot Nothing AndAlso Project.ChineseDescription <> Project.Description Then
            LabTranslation.Text = Project.ChineseDescription
            LabOriginal.Text = Project.Description
            ToolTipService.SetInitialShowDelay(LabInfo, 300)
            LabInfo.ToolTip = ToolTipInfo
        Else
            LabInfo.ToolTip = If(IsTextTrimmed(LabInfo), LabInfo.Text, Nothing)
        End If
    End Sub

#End Region

#Region "点击"

    '触发点击事件
    Public Event Click(sender As Object, e As MouseButtonEventArgs)
    Private Sub Button_MouseUp(sender As Object, e As MouseButtonEventArgs) Handles Me.PreviewMouseLeftButtonUp
        If IsMouseDown AndAlso Not PanAction.IsMouseOver Then
            RaiseEvent Click(sender, e)
            If e.Handled Then Return
            Logger.Info($"按下资源工程列表项：{LabTitle.Text}")
        End If
    End Sub
    Public Sub OpenDetail() Handles Me.Click
        '记录当前展开的卡片标题（#2712）
        Dim Titles As New List(Of String)
        If FrmMain.PageCurrent.Page = FormMain.PageType.ResourceDetail Then
            For Each Card As MyCard In FrmDownloadResourceDetail.PanResults.Children
                If Card.Title <> "" AndAlso Not Card.IsSwapped Then Titles.Add(Card.Title)
            Next
            Logger.Info($"记录当前已展开的卡片：{String.Join("、", Titles)}")
        End If
        '打开详情页
        Dim TargetType As ResourceTypes
        Dim TargetInstance As String = Nothing
        Dim TargetLoader As ModLoaders = ModLoaders.None
        If Request IsNot Nothing Then
            '详情页只能定位到单个版本和加载器
            TargetType = Request.Type
            TargetInstance = Request.GameVersion
            If Request.ModLoaders.Flags.IsSingle Then TargetLoader = Request.ModLoaders
        Else
            '从详情页进入（查看前置）
            TargetType = ResourceTypes.Any '允许任意类别
            TargetInstance = FrmMain.PageCurrent.Additional(2)
            TargetLoader = FrmMain.PageCurrent.Additional(3)
        End If
        FrmMain.PageChange(New FormMain.PageStackData With {.Page = FormMain.PageType.ResourceDetail,
                           .Additional = {Tag, Titles, TargetInstance, TargetLoader, TargetType}})
    End Sub

    '鼠标点击判定
    Private IsMouseDown As Boolean = False
    Private Sub Button_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles Me.PreviewMouseLeftButtonDown
        If IsMouseOver AndAlso CanInteraction AndAlso Not PanAction.IsMouseOver Then IsMouseDown = True
    End Sub
    Private Sub Button_MouseLeave(sender As Object, e As Object) Handles Me.MouseLeave, Me.PreviewMouseLeftButtonUp
        IsMouseDown = False
    End Sub

#End Region

#Region "后加载指向背景"

    Private _RectBack As Border = Nothing
    Public ReadOnly Property RectBack As Border
        Get
            If _RectBack Is Nothing Then
                Dim Rect As New Border With {
                    .Name = "RectBack",
                    .CornerRadius = New CornerRadius(6),
                    .RenderTransform = New ScaleTransform(0.8, 0.8),
                    .RenderTransformOrigin = New Point(0.5, 0.5),
                    .BorderThickness = New Thickness(GetWPFSize(1)),
                    .SnapsToDevicePixels = True,
                    .IsHitTestVisible = False,
                    .Opacity = 0
                }
                Rect.SetResourceReference(Border.BackgroundProperty, "ColorBrush7")
                Rect.SetResourceReference(Border.BorderBrushProperty, "ColorBrush6")
                SetColumnSpan(Rect, 999)
                SetRowSpan(Rect, 999)
                Children.Insert(0, Rect)
                _RectBack = Rect
                '<!--<Border x:Name = "RectBack" CornerRadius="6" RenderTransformOrigin="0.5,0.5" SnapsToDevicePixels="True"
                'IsHitTestVisible = "False" Opacity="0" BorderThickness="1" 
                'Grid.ColumnSpan = "4" Background="{DynamicResource ColorBrush7}" BorderBrush="{DynamicResource ColorBrush6}"/>-->
            End If
            Return _RectBack
        End Get
    End Property

#End Region

    Private StateLast As String
    ''' <summary>
    ''' 是否允许交互。目前仅用于 PageDownloadResourceDetail 的顶部栏展示：若关闭碰撞检测，则无法展开 Tooltip。
    ''' </summary>
    Public Property CanInteraction As Boolean = True
    Public Sub RefreshColor(sender As Object, e As EventArgs) Handles Me.MouseEnter, Me.MouseLeave, Me.MouseLeftButtonDown, Me.MouseLeftButtonUp
        If Not CanInteraction Then Return
        '判断当前颜色
        Dim StateNew As String, Time As Integer
        If IsMouseOver Then
            If IsMouseDown Then
                StateNew = "MouseDown"
                Time = 120
            Else
                StateNew = "MouseOver"
                Time = 120
            End If
        Else
            StateNew = "Idle"
            Time = 180
        End If
        If StateLast = StateNew Then Return
        StateLast = StateNew
        '触发颜色动画
        If IsLoaded AndAlso AniControlEnabled = 0 Then '防止默认属性变更触发动画
            '有动画
            Dim Ani As New List(Of AniData)
            If IsMouseOver Then
                Ani.AddRange({
                    AaColor(RectBack, Border.BackgroundProperty, If(IsMouseDown, "ColorBrush6", "ColorBrushBg1"), Time),
                    AaOpacity(RectBack, 1 - RectBack.Opacity, Time,, New AniEaseOutFluent)
                })
                If IsMouseDown Then
                    Ani.Add(AaScaleTransform(RectBack, 0.996 - CType(RectBack.RenderTransform, ScaleTransform).ScaleX, Time * 1.2,, New AniEaseOutFluent))
                Else
                    Ani.Add(AaScaleTransform(RectBack, 1 - CType(RectBack.RenderTransform, ScaleTransform).ScaleX, Time * 1.2,, New AniEaseOutFluent))
                End If
            Else
                Ani.AddRange({
                    AaOpacity(RectBack, -RectBack.Opacity, Time),
                    AaColor(RectBack, Border.BackgroundProperty, If(IsMouseDown, "ColorBrush6", "ColorBrush7"), Time),
                    AaScaleTransform(RectBack, 0.996 - CType(RectBack.RenderTransform, ScaleTransform).ScaleX, Time,, New AniEaseOutFluent),
                    AaScaleTransform(RectBack, -0.196, 1,,, True)
                })
            End If
            AniStart(Ani, "MyResourceItem Color " & Uuid)
        Else
            '无动画
            AniStop("MyResourceItem Color " & Uuid)
            If _RectBack IsNot Nothing Then RectBack.Opacity = 0
        End If
    End Sub

End Class
