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
    ''' 分类颜色，空字符串表示不显示色条。
    ''' </summary>
    Public Property AccentColor As String
        Get
            Return _AccentColor
        End Get
        Set(value As String)
            _AccentColor = If(value, "")
            If String.IsNullOrEmpty(_AccentColor) Then
                AccentBar.Background = New MyColor(0, 0, 0, 0)
                Return
            End If
            Try
                AccentBar.Background = New MyColor(_AccentColor)
            Catch
                AccentBar.Background = New MyColor(0, 0, 0, 0)
            End Try
        End Set
    End Property
    Private _AccentColor As String = ""

    Public Event Toggled(sender As MyModCategoryHeader, e As EventArgs)

    Public Sub New()
        InitializeComponent()
        RefreshArrow()
    End Sub

    Private Sub PanBack_MouseEnter() Handles Me.MouseEnter
        PanBack.Opacity = 1
    End Sub

    Private Sub PanBack_MouseLeave() Handles Me.MouseLeave
        PanBack.Opacity = 0.7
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
