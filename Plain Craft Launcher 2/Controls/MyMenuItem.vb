Imports System.Windows.Controls.Primitives

Public Class MyMenuItem
    Inherits MenuItem

    Public Sub New()
        BorderThickness = New Thickness(1 / VisualTreeHelper.GetDpi(Me).DpiScaleX)
    End Sub
    Protected Overrides Sub OnDpiChanged(oldDpi As DpiScale, newDpi As DpiScale)
        MyBase.OnDpiChanged(oldDpi, newDpi)
        BorderThickness = New Thickness(1 / newDpi.DpiScaleX)
    End Sub

    Private Sub MyMenuItem_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        If Icon IsNot Nothing Then
            Dim IconControl As Shapes.Path = GetTemplateChild("Icon")
            If IconControl IsNot Nothing Then IconControl.Data = (New GeometryConverter).ConvertFromString(Icon)
        End If
    End Sub

    '基础

    Public Uuid As Integer = GetUuid()

    Public Shared ReadOnly IsMultiSelectProperty As DependencyProperty = DependencyProperty.Register(NameOf(IsMultiSelect), GetType(Boolean), GetType(MyMenuItem))
    Public Property IsMultiSelect As Boolean
        Get
            Return GetValue(IsMultiSelectProperty)
        End Get
        Set(value As Boolean)
            SetValue(IsMultiSelectProperty, value)
        End Set
    End Property

    '鼠标移出后取消本次点击，拖回原项也不恢复
    Private IsMouseDown As Boolean
    Private Sub MenuItem_MouseDown() Handles Me.PreviewMouseLeftButtonDown
        IsMouseDown = True
        RefreshColor()
    End Sub
    Private Sub MenuItem_MouseUp(sender As Object, e As MouseButtonEventArgs) Handles Me.PreviewMouseLeftButtonUp
        If Not IsMouseDown Then e.Handled = True
        IsMouseDown = False
        RefreshColor()
    End Sub
    Private Sub MenuItem_CancelPress() Handles Me.MouseLeave, Me.IsEnabledChanged, Me.Unloaded
        IsMouseDown = False
        RefreshColor()
    End Sub

    '指向动画

    Protected Overrides Sub OnMouseEnter(e As MouseEventArgs)
        '跳过 WPF 默认行为（它会在鼠标移入时抢走焦点，神经病）
    End Sub

    Private ColorName As String
    Private Sub RefreshColor() Handles Me.MouseEnter, Me.Checked, Me.Unchecked
        '判断当前颜色
        Dim BackName As String, ForeName As String
        Dim AnimationTime As Integer = 100
        If Not IsEnabled Then
            BackName = "ColorBrushWhite"
            ForeName = "ColorBrushGray1"
        ElseIf IsMouseDown Then
            AnimationTime = 60
            BackName = "ColorBrush6"
            ForeName = "ColorBrush3"
        ElseIf IsMouseOver OrElse IsChecked Then
            BackName = "ColorBrush8"
            ForeName = "ColorBrush3"
        Else
            BackName = "ColorBrushWhite"
            ForeName = Nothing
        End If
        '重复性验证
        If ColorName = ForeName & BackName Then Return
        ColorName = ForeName & BackName
        '触发颜色动画
        If IsLoaded AndAlso AniControlEnabled = 0 Then '防止默认属性变更触发动画
            AniStart({
                AaColor(Me, BackgroundProperty, BackName, AnimationTime, Ease:=New AniEaseOutFluent()),
                If(ForeName Is Nothing,
                   AaColor(Me, ForegroundProperty, New MyColor("#595959") - New MyColor(Foreground), AnimationTime, Ease:=New AniEaseOutFluent()),
                   AaColor(Me, ForegroundProperty, ForeName, AnimationTime, Ease:=New AniEaseOutFluent()))
            }, "MyMenuItem Color " & Uuid)
        Else
            '无动画
            AniStop("MyMenuItem Color " & Uuid)
            SetResourceReference(BackgroundProperty, BackName)
            If ForeName Is Nothing Then
                ClearValue(ForegroundProperty)
            Else
                SetResourceReference(ForegroundProperty, ForeName)
            End If
        End If
    End Sub

    Private Sub MyMenuItem_Click(sender As Object, e As RoutedEventArgs) Handles Me.Click
        RaiseCustomEvent()
    End Sub
End Class

Public Class MyMenuPanel
    Inherits Grid

    Private Const ClosedScale As Double = 0.97
    Private ReadOnly MenuScale As New ScaleTransform(ClosedScale, ClosedScale)
    Private Shared ReadOnly OpenDescriptor As ComponentModel.DependencyPropertyDescriptor =
        ComponentModel.DependencyPropertyDescriptor.FromProperty(Popup.IsOpenProperty, GetType(Popup))
    Private ReadOnly MenuBorder As New Border With {.Background = Brushes.White, .CornerRadius = New CornerRadius(8), .SnapsToDevicePixels = True}
    Private ReadOnly AnimationName As String = "MyMenuPanel " & GetUuid()
    Private Host As Popup

    Public Sub New()
        Margin = New Thickness(19)
        UseLayoutRounding = True
        RenderTransform = MenuScale
        MenuBorder.SetResourceReference(Border.BorderBrushProperty, "ColorBrushCardBorder")
        Dim Shadow As New Effects.DropShadowEffect With {.Opacity = 0.12, .BlurRadius = 16, .Direction = 270, .ShadowDepth = 2}
        BindingOperations.SetBinding(Shadow, Effects.DropShadowEffect.ColorProperty, New Binding("BorderBrush.Color") With {.Source = MenuBorder})
        MenuBorder.Effect = Shadow
        Children.Add(MenuBorder)
    End Sub

    Private Sub MenuLoaded() Handles Me.Loaded
        If Host IsNot Nothing Then Return
        MenuBorder.BorderThickness = New Thickness(1 / VisualTreeHelper.GetDpi(Me).DpiScaleX)
        '筛选面板的外层 Grid 放在 Popup 中，右键菜单则由 ContextMenu 创建 Popup
        Host = TryCast(If(TryCast(TemplatedParent, ContextMenu), TryCast(Parent, FrameworkElement))?.Parent, Popup)
        If Host Is Nothing Then Return
        '让 WPF 在关闭时保留弹窗，直到收起动画结束
        Host.PopupAnimation = PopupAnimation.Fade
        Opacity = 0
        MenuScale.ScaleX = ClosedScale
        MenuScale.ScaleY = ClosedScale
        OpenDescriptor.AddValueChanged(Host, AddressOf AnimateMenu)
        If Host.IsOpen Then AnimateMenu()
    End Sub

    Private Sub MenuUnloaded() Handles Me.Unloaded
        If Host Is Nothing Then Return
        AniStop(AnimationName)
        OpenDescriptor.RemoveValueChanged(Host, AddressOf AnimateMenu)
        Host.PopupAnimation = PopupAnimation.None
        Host = Nothing
    End Sub

    Public Event Closing()
    Private Sub AnimateMenu()
        If Not Host.IsOpen Then RaiseEvent Closing()
        '弹窗可能尚未连接到窗口，只在根节点可用时清除 WPF 默认的淡入淡出
        Dim Root = TryCast(PresentationSource.FromVisual(Me)?.RootVisual, UIElement)
        Root?.BeginAnimation(OpacityProperty, Nothing)
        Dim Ease As New AniEaseOutFluent(AniEasePower.Weak)
        Const Time As Integer = 70
        Dim Delta = If(Host.IsOpen, 1.0, ClosedScale) - MenuScale.ScaleY
        AniStart({
            AaOpacity(Me, If(Host.IsOpen, 1.0, 0.0) - Opacity, Time, Ease:=Ease),
            AaScaleTransform(Me, Delta, Time, Ease:=Ease)
        }, AnimationName, RefreshTime:=Host.IsOpen)
    End Sub
End Class
