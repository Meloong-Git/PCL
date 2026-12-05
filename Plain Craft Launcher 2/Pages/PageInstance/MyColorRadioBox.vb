Imports System.Windows.Shapes

''' <summary>
''' 带颜色圆圈的单选项，供分类颜色选择使用。
''' </summary>
Public Class MyColorRadioBox
    Inherits MyRadioBox

    Public Sub New(Color As String, Label As String)
        Me.Text = Label
        Dim ColorValue = New MyColor(Color)
        Dim Border = TryCast(FindName("ShapeBorder"), Ellipse)
        If Border IsNot Nothing Then
            Border.Stroke = ColorValue
            Border.Fill = New MyColor(28, ColorValue)
        End If
        Dim Dot = TryCast(FindName("ShapeDot"), Ellipse)
        If Dot IsNot Nothing Then Dot.Fill = ColorValue
    End Sub

End Class
