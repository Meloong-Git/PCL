Imports System.Windows.Interop
Imports System.Windows.Shapes
Imports System.Windows.Threading

''' <summary>
''' 分类颜色选择面板，布局沿用 PCL 设置页的多列单选项。
''' </summary>
Public Class MyModColorPicker

    Public ReadOnly Uuid As Integer = GetUuid()
    Private ReadOnly _Frame As New DispatcherFrame(True)
    Private _Closed As Boolean = False
    Public Property Result As String = Nothing
    Private Property SelectedColor As String = Nothing

    Private Shared ReadOnly Palette As String() = {"#4C9AFF", "#3FB950", "#D29922", "#F85149", "#A371F7", "#39C5CF"}
    Private Shared ReadOnly PaletteNames As String() = {"蓝色", "绿色", "黄色", "红色", "紫色", "青色"}

    Public Sub New(Title As String, Current As String)
        InitializeComponent()
        LabTitle.Text = Title
        SelectedColor = Current
        BuildColors(Current)
        RefreshPreview()
        AniStart(AaOpacity(Me, 1 - Opacity, 120, 40), "ModColorPicker " & Uuid)
    End Sub

    Public Shared Function Show(Title As String, Current As String) As String
        Dim Picker As New MyModColorPicker(Title, Current)
        FrmMain.PanMsg.Children.Add(Picker)
        FrmMain.PanMsg.Visibility = Visibility.Visible
        Try
            FrmMain.DragStop()
            ComponentDispatcher.PushModal()
            Dispatcher.PushFrame(Picker._Frame)
        Finally
            ComponentDispatcher.PopModal()
        End Try
        Return Picker.Result
    End Function

    Private Sub BuildColors(Current As String)
        For i = 0 To Palette.Length - 1
            Dim ColorValue As String = Palette(i)
            Dim Radio As New MyRadioBox With {
                .Text = PaletteNames(i),
                .MinHeight = 30,
                .Margin = New Thickness(4, 4, 4, 4),
                .Checked = String.Equals(ColorValue, Current, StringComparison.OrdinalIgnoreCase)
            }
            TintRadio(Radio, ColorValue)
            AddHandler Radio.Check, Sub(s As Object, e As RouteEventArgs)
                                        SelectedColor = ColorValue
                                        BtnConfirm.IsEnabled = True
                                        RefreshPreview()
                                    End Sub
            PanColors.Children.Add(Radio)
        Next
        BtnConfirm.IsEnabled = Not String.IsNullOrEmpty(SelectedColor)
    End Sub

    ''' <summary>
    ''' 保留 PCL 单选圆圈的结构，只把圆圈换成分类颜色。
    ''' </summary>
    Private Sub TintRadio(Radio As MyRadioBox, ColorValue As String)
        Dim ColorObject = New MyColor(ColorValue)
        Dim ShapeBorder = TryCast(Radio.FindName("ShapeBorder"), Ellipse)
        If ShapeBorder IsNot Nothing Then
            ShapeBorder.Stroke = ColorObject
            ShapeBorder.Fill = New MyColor(24, ColorObject)
        End If
        Dim ShapeDot = TryCast(Radio.FindName("ShapeDot"), Ellipse)
        If ShapeDot IsNot Nothing Then ShapeDot.Fill = ColorObject
    End Sub

    ''' <summary>
    ''' 选中颜色时，整张面板、标题线和预览条目一起变色。
    ''' </summary>
    Private Sub RefreshPreview()
        If String.IsNullOrEmpty(SelectedColor) Then Return
        Dim ColorObject = New MyColor(SelectedColor)
        PanCard.Background = MyColor.Lerp(New MyColor("#FBFBFB"), ColorObject, 0.035)
        ShapeLine.Fill = ColorObject
        PanPreview.Background = MyColor.Lerp(New MyColor("#FFFFFF"), ColorObject, 0.14)
        PreviewAccent.Background = ColorObject
        PreviewRow1.Background = MyColor.Lerp(New MyColor("#FFFFFF"), ColorObject, 0.08)
        PreviewRow2.Background = MyColor.Lerp(New MyColor("#FFFFFF"), ColorObject, 0.08)
        PreviewDot1.Background = ColorObject
        PreviewDot2.Background = ColorObject
    End Sub

    Private Sub BtnConfirm_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnConfirm.Click
        If String.IsNullOrEmpty(SelectedColor) Then Return
        CloseWithResult(SelectedColor)
    End Sub

    Private Sub BtnCancel_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnCancel.Click
        CloseWithResult(Nothing)
    End Sub

    Private Sub Me_MouseLeftButtonDown(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseLeftButtonDown
        If e.OriginalSource Is Me Then CloseWithResult(Nothing)
    End Sub

    Private Sub CloseWithResult(Value As String)
        If _Closed Then Return
        _Closed = True
        Result = Value
        AniStart({
            AaOpacity(Me, -Opacity, 100),
            AaCode(Sub()
                       FrmMain.PanMsg.Children.Remove(Me)
                       If FrmMain.PanMsg.Children.Count = 0 Then FrmMain.PanMsg.Visibility = Visibility.Collapsed
                       _Frame.Continue = False
                   End Sub, After:=True)
        }, "ModColorPicker " & Uuid)
    End Sub

End Class
