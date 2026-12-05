Imports System.Windows.Interop
Imports System.Windows.Threading

''' <summary>
''' 分类颜色选择面板。点击色块直接应用，带选中描边和勾。
''' </summary>
Public Class MyModColorPicker

    Public ReadOnly Uuid As Integer = GetUuid()
    Private ReadOnly _Frame As New DispatcherFrame(True)
    Private _Closed As Boolean = False
    Public Property Result As String = Nothing

    Private Shared ReadOnly Palette As String() = {"#4C9AFF", "#3FB950", "#D29922", "#F85149", "#A371F7", "#39C5CF"}
    Private Shared ReadOnly PaletteNames As String() = {"蓝色", "绿色", "黄色", "红色", "紫色", "青色"}

    Public Sub New(Title As String, Current As String)
        InitializeComponent()
        LabTitle.Text = Title
        BuildColors(Current)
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
            Dim IsSelected As Boolean = String.Equals(ColorValue, Current, StringComparison.OrdinalIgnoreCase)
            Dim ColorObject = New MyColor(ColorValue)

            Dim Chip As New Border With {
                .Width = 112, .Height = 88, .Margin = New Thickness(4, 2, 4, 2),
                .CornerRadius = New CornerRadius(6), .Cursor = Cursors.Hand,
                .BorderThickness = New Thickness(If(IsSelected, 1.5, 0)),
                .BorderBrush = If(IsSelected, ColorObject, New MyColor(0, 0, 0, 0)),
                .Background = If(IsSelected, New MyColor(16, ColorObject), New MyColor(0, 0, 0, 0))
            }
            Dim ChipGrid As New Grid
            ChipGrid.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(46)})
            ChipGrid.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
            ChipGrid.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

            Dim Ring As New Border With {
                .Width = 42, .Height = 42, .CornerRadius = New CornerRadius(21),
                .BorderThickness = New Thickness(2),
                .BorderBrush = ColorObject, .Background = ColorObject,
                .HorizontalAlignment = HorizontalAlignment.Center, .VerticalAlignment = VerticalAlignment.Center
            }
            Dim Tick As New TextBlock With {
                .Text = "✓", .FontSize = 19, .FontWeight = FontWeights.Bold,
                .Foreground = New MyColor(255, 255, 255), .HorizontalAlignment = HorizontalAlignment.Center,
                .VerticalAlignment = VerticalAlignment.Center,
                .Visibility = If(IsSelected, Visibility.Visible, Visibility.Collapsed)
            }
            Dim TickGrid As New Grid
            TickGrid.Children.Add(Ring)
            TickGrid.Children.Add(Tick)
            Grid.SetRow(TickGrid, 0)
            ChipGrid.Children.Add(TickGrid)

            Dim LabName As New TextBlock With {
                .Text = PaletteNames(i), .FontSize = 12, .HorizontalAlignment = HorizontalAlignment.Center,
                .Foreground = New MyColor("#303030")
            }
            Grid.SetRow(LabName, 1)
            ChipGrid.Children.Add(LabName)
            Dim LabHex As New TextBlock With {
                .Text = ColorValue, .FontSize = 10, .Margin = New Thickness(0, 2, 0, 0),
                .HorizontalAlignment = HorizontalAlignment.Center, .Foreground = New MyColor("#909090")
            }
            Grid.SetRow(LabHex, 2)
            ChipGrid.Children.Add(LabHex)
            Chip.Child = ChipGrid

            AddHandler Chip.MouseLeftButtonUp, Sub(s As Object, e As MouseButtonEventArgs)
                                                   e.Handled = True
                                                   CloseWithResult(ColorValue)
                                               End Sub
            AddHandler Chip.MouseEnter, Sub()
                                            If Not IsSelected Then Chip.Background = New MyColor(10, ColorObject)
                                        End Sub
            AddHandler Chip.MouseLeave, Sub()
                                            If Not IsSelected Then Chip.Background = New MyColor(0, 0, 0, 0)
                                        End Sub
            PanColors.Children.Add(Chip)
        Next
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
