''' <summary>
''' Mod 列表的可折叠分组头。
''' </summary>
Public Class MyModCategoryHeader

    ''' <summary>
    ''' 分组标识，用于在页面刷新后保留折叠状态。
    ''' </summary>
    Public Property GroupKey As String = ""
    ''' <summary>
    ''' 用于在重建列表时恢复折叠状态，不会触发 Toggled。
    ''' </summary>
    Public Property Collapsed As Boolean
        Get
            Return _Collapsed
        End Get
        Set(value As Boolean)
            _Collapsed = value
            If LabArrow IsNot Nothing Then RefreshArrow()
        End Set
    End Property
    Private _Collapsed As Boolean = False
    Public Property Title As String
        Get
            Return LabTitle.Text
        End Get
        Set(value As String)
            LabTitle.Text = If(value, "")
        End Set
    End Property
    Public Property Count As Integer
        Get
            Return _Count
        End Get
        Set(value As Integer)
            _Count = value
            LabCount.Text = $"({value})"
        End Set
    End Property
    Private _Count As Integer = 0
    ''' <summary>
    ''' 分类颜色，空字符串表示不显示颜色。整块分组头使用淡色底，左侧保留深色条。
    ''' </summary>
    Public Property AccentColor As String
        Get
            Return _AccentColor
        End Get
        Set(value As String)
            _AccentColor = If(value, "")
            If String.IsNullOrEmpty(_AccentColor) Then
                AccentBar.Background = New MyColor(0, 0, 0, 0)
                PanBack.SetResourceReference(Border.BackgroundProperty, "ColorBrush7")
                _BaseOpacity = 0.7
                PanBack.Opacity = _BaseOpacity
                Return
            End If
            Try
                Dim ColorValue = New MyColor(_AccentColor)
                AccentBar.Background = ColorValue
                PanBack.Background = New MyColor(70, ColorValue)
                _BaseOpacity = 0.95
                PanBack.Opacity = _BaseOpacity
            Catch
                AccentBar.Background = New MyColor(0, 0, 0, 0)
                PanBack.SetResourceReference(Border.BackgroundProperty, "ColorBrush7")
                _BaseOpacity = 0.7
                PanBack.Opacity = _BaseOpacity
            End Try
        End Set
    End Property
    Private _AccentColor As String = ""
    Private _BaseOpacity As Double = 0.7

    Public Event Toggled(sender As MyModCategoryHeader, e As EventArgs)

    Public Sub New()
        InitializeComponent()
        RefreshArrow()
    End Sub

    Private Sub PanBack_MouseEnter() Handles Me.MouseEnter
        PanBack.Opacity = 1
    End Sub

    Private Sub PanBack_MouseLeave() Handles Me.MouseLeave
        PanBack.Opacity = _BaseOpacity
    End Sub

    Private Sub PanBack_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseLeftButtonUp
        Collapsed = Not Collapsed
        RefreshArrow()
        RaiseEvent Toggled(Me, EventArgs.Empty)
        e.Handled = True
    End Sub

    Private Sub RefreshArrow()
        LabArrow.Text = If(Collapsed, "▶", "▼")
    End Sub

End Class
