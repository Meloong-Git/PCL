Imports System.Windows.Markup

<ContentProperty("Inlines")>
Public Class MyButton

    '声明
    Public Event Click(sender As Object, e As MouseButtonEventArgs) '自定义事件

    '自定义属性
    Public Uuid As Integer = GetUuid()
    Public ReadOnly Property Inlines As InlineCollection
        Get
            Return LabText.Inlines
        End Get
    End Property
    Public Property Text As String
        Get
            Return GetValue(TextProperty)
        End Get
        Set(value As String)
            SetValue(TextProperty, value)
        End Set
    End Property '显示文本
    Public Shared ReadOnly TextProperty As DependencyProperty = DependencyProperty.Register("Text", GetType(String), GetType(MyButton), New PropertyMetadata(New PropertyChangedCallback(
    Sub(sender As DependencyObject, e As DependencyPropertyChangedEventArgs)
        If sender IsNot Nothing Then CType(sender, MyButton).LabText.Text = e.NewValue
    End Sub)))
    Public Property TextPadding As Thickness
        Get
            Return LabText.Padding
        End Get
        Set(value As Thickness)
            LabText.Padding = value
        End Set
    End Property
    Private _ColorType As ColorState = ColorState.Normal  '配色方案
    Public Property ColorType As ColorState
        Get
            Return _ColorType
        End Get
        Set(value As ColorState)
            _ColorType = value
            RefreshColor()
        End Set
    End Property
    Public Enum ColorState
        Normal = 0
        Highlight = 1
        Red = 2
    End Enum
    '属性穿透
    Public Shared Shadows ReadOnly PaddingProperty As DependencyProperty = DependencyProperty.Register("Padding", GetType(Thickness), GetType(MyButton), New PropertyMetadata(New PropertyChangedCallback(
        Sub(sender As MyButton, e As DependencyPropertyChangedEventArgs) If sender IsNot Nothing Then sender.TextHost.Padding = e.NewValue)))
    Public Overloads Property Padding As Thickness
        Get
            Return TextHost.Padding
        End Get
        Set(value As Thickness)
            TextHost.Padding = value
        End Set
    End Property
    Public Property RealRenderTransform As Transform
        Get
            Return PanScale.RenderTransform
        End Get
        Set(value As Transform)
            PanScale.RenderTransform = value
        End Set
    End Property

    '启动页的主要操作
    Private _accent As Boolean
    Public Property Accent As Boolean
        Get
            Return _accent
        End Get
        Set(value As Boolean)
            _accent = value
            Facet.Visibility = If(value, Visibility.Visible, Visibility.Collapsed)
            LabText.FontSize = If(value, 17, 13)
            PanFore.Margin = New Thickness(If(value, 6, 2), 0, If(value, 6, 2), 0)
            RefreshColor()
        End Set
    End Property

    Private Sub RefreshColor(Optional obj = Nothing, Optional e = Nothing) Handles Me.MouseEnter, Me.MouseLeave, Me.Loaded, Me.IsEnabledChanged, Me.IsKeyboardFocusedChanged
        Dim face = "BaPaper"
        Dim edge = "BaBorder"
        Dim ink = "ColorBrush1"
        If Not IsEnabled Then
            face = "BaDisabled"
            ink = "ColorBrushGray2"
        Else
            If Accent Then
                face = "BaYellow"
                edge = "BaYellow"
            ElseIf ColorType = ColorState.Highlight Then
                face = "ColorBrush5"
                edge = "ColorBrush5"
            ElseIf IsMouseOver Then
                face = "ColorBrush7"
            End If
            If ColorType = ColorState.Red Then
                ink = "ColorBrushRedDark"
                edge = If(IsMouseOver, "ColorBrushRedLight", ink)
            ElseIf IsMouseOver Then
                edge = "ColorBrush3"
            End If
            If IsKeyboardFocused Then edge = "ColorBrush2"
        End If
        PanFore.SetResourceReference(Border.BackgroundProperty, face)
        PanFore.SetResourceReference(Border.BorderBrushProperty, edge)
        PanFore.BorderThickness = New Thickness(If(IsKeyboardFocused, 2, 1))
        LabText.SetResourceReference(TextBlock.ForegroundProperty, ink)
    End Sub

    '鼠标点击判定（务必放在点击事件之后，以使得 Button_MouseUp 先于 Button_MouseLeave 执行）
    Private IsMouseDown As Boolean = False
    Private Sub Button_MouseUp(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseLeftButtonUp
        If Not IsMouseDown Then Return
        Logger.Info($"按下按钮：{Text}")
        RaiseEvent Click(sender, e)
        RaiseCustomEvent() '自定义事件
    End Sub
    Private Sub Button_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseLeftButtonDown
        IsMouseDown = True
        Focus()
        If SystemParameters.ClientAreaAnimation AndAlso AniSpeed <= 10 Then
            AniStart(AaScaleTransform(PanScale, 0.95 - CType(PanScale.RenderTransform, ScaleTransform).ScaleX, 167,, New AniEaseOutFluent(AniEasePower.Strong)), "MyButton Scale " & Uuid)
        End If
    End Sub
    Private Sub Button_MouseUp() Handles Me.MouseLeftButtonUp
        If Not IsMouseDown Then Return
        IsMouseDown = False
        AniStart({
               AaScaleTransform(PanScale, 1 - CType(PanScale.RenderTransform, ScaleTransform).ScaleX, 300, 10, New AniEaseOutFluent(AniEasePower.Middle))
           }, "MyButton Scale " & Uuid)
    End Sub
    Private Sub Button_MouseLeave() Handles Me.MouseLeave
        If Not IsMouseDown Then Return
        IsMouseDown = False
        AniStart(AaScaleTransform(PanScale, 1 - CType(PanScale.RenderTransform, ScaleTransform).ScaleX, 220,, New AniEaseOutFluent(AniEasePower.Strong)), "MyButton Scale " & Uuid)
    End Sub

End Class
