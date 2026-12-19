Imports System.Windows.Media.Animation

Partial Public Class FormMain
    Private ReadOnly BaRandom As New Random()

    '背景层独立于自定义壁纸。关闭动画时保留静态网格。
    Friend Sub RefreshBaMotion() Handles Me.StateChanged
        If Not IsLoaded OrElse BaScene Is Nothing Then Return
        Dim animate = BaScene.IsVisible AndAlso WindowState <> WindowState.Minimized AndAlso
                      SystemParameters.ClientAreaAnimation AndAlso AniSpeed <= 10
        For Each layer In {BaLightA, BaLightB}
            Dim opacity As DoubleAnimation = Nothing
            If animate Then
                Dim lowFirst = layer Is BaLightA
                opacity = New DoubleAnimation(If(lowFirst, 0.2, 0.5), If(lowFirst, 0.5, 0.2),
                                              TimeSpan.FromSeconds(1.25)) With {
                    .AutoReverse = True, .RepeatBehavior = RepeatBehavior.Forever}
            End If
            layer.BeginAnimation(UIElement.OpacityProperty, opacity)
        Next
    End Sub

    'WPF 原生近似：短闪光、两道独立圆弧、四个随机方向的碎片。
    Private Sub ShowBaTouch(sender As Object, e As MouseButtonEventArgs) Handles Me.PreviewMouseLeftButtonDown
        If Not IsLoaded OrElse Not SystemParameters.ClientAreaAnimation OrElse AniSpeed > 10 Then Return
        DrawBaTouch(e.GetPosition(BaTouch))
    End Sub

    Private Sub DrawBaTouch(origin As Point)
        Dim burst As New Canvas With {.IsHitTestVisible = False}
        Canvas.SetLeft(burst, origin.X)
        Canvas.SetTop(burst, origin.Y)
        BaTouch.Children.Add(burst)
        Dim flash As New Shapes.Ellipse With {.Width = 38, .Height = 38, .Fill = New SolidColorBrush(Colors.White)}
        Canvas.SetLeft(flash, -19)
        Canvas.SetTop(flash, -19)
        burst.Children.Add(flash)
        Dim pulse = TimeSpan.FromMilliseconds(200)
        flash.Fill.BeginAnimation(SolidColorBrush.ColorProperty, New ColorAnimation(Color.FromRgb(70, 206, 255), pulse))
        AnimateTouchShape(flash, pulse, 0.8, 1)
        For i = 1 To 2
            Dim radius = 20 + BaRandom.NextDouble() * 11
            Dim ring As New Shapes.Ellipse With {
                .Width = radius * 2, .Height = radius * 2, .Stroke = Color5, .StrokeThickness = 1.6,
                .StrokeDashArray = New DoubleCollection From {31, 5, 12, 4}}
            Canvas.SetLeft(ring, -radius)
            Canvas.SetTop(ring, -radius)
            burst.Children.Add(ring)
            AnimateTouchShape(ring, TimeSpan.FromMilliseconds(600), 0.9, 1, BaRandom.Next(360))
        Next
        For i = 1 To 4
            Dim theta = BaRandom.NextDouble() * Math.PI * 2
            Dim span = TimeSpan.FromMilliseconds(BaRandom.Next(600, 701))
            Dim size = BaRandom.Next(4, 10)
            Dim chip As New Shapes.Polygon With {
                .Points = New PointCollection From {New Point(0, 0), New Point(size, 0), New Point(size / 2, size)},
                .Fill = Color5}
            burst.Children.Add(chip)
            AnimateTouchShape(chip, span, 1, 0.1, BaRandom.Next(360))
            chip.BeginAnimation(Canvas.LeftProperty, New DoubleAnimation(12 * Math.Cos(theta), 44 * Math.Cos(theta), span))
            chip.BeginAnimation(Canvas.TopProperty, New DoubleAnimation(12 * Math.Sin(theta), 44 * Math.Sin(theta), span))
        Next
        Dim timer As New DoubleAnimation(1, 1, TimeSpan.FromMilliseconds(710))
        AddHandler timer.Completed, Sub() BaTouch.Children.Remove(burst)
        burst.BeginAnimation(UIElement.OpacityProperty, timer)
    End Sub

    Private Shared Sub AnimateTouchShape(item As FrameworkElement, span As TimeSpan, alpha As Double, endScale As Double, Optional angle As Double = 0)
        Dim scale As New ScaleTransform()
        Dim transform As New TransformGroup()
        transform.Children.Add(scale)
        transform.Children.Add(New RotateTransform(angle))
        item.RenderTransformOrigin = New Point(0.5, 0.5)
        item.RenderTransform = transform
        Dim expand As New DoubleAnimation(If(endScale < 1, 1.0, 0.3), endScale, span) With {
            .EasingFunction = New QuadraticEase With {.EasingMode = EasingMode.EaseOut}}
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, expand)
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, expand)
        item.BeginAnimation(UIElement.OpacityProperty, New DoubleAnimation(alpha, 0, span))
    End Sub
End Class
