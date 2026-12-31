Imports System.Collections.ObjectModel
Imports System.Windows.Markup

<ContentProperty("Options")>
Public Class ResourceFilter
    Public ReadOnly Property Options As New ObservableCollection(Of MyMenuItem)
    Public Property Title As String
    Public Property Icon As ImageSource
    Public Property Text As String
    Public Property AllMeansAny As Boolean
    Public ReadOnly Property Selected As IEnumerable(Of String)
        Get
            If AllMeansAny AndAlso Options.All(Function(o) o.IsChecked) Then Return Enumerable.Empty(Of String)()
            Return Options.Where(Function(o) o.IsChecked).Select(Function(o) CStr(o.Header))
        End Get
    End Property

    Public Event Click(Sender As ResourceFilter)
    Public Event ClearRequested(Sender As ResourceFilter)

    Private IsPressed As Boolean
    Private Sub Edit_MouseDown(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseLeftButtonDown
        If BtnClear.IsMouseOver Then Return
        IsPressed = True
        e.Handled = True
    End Sub
    Private Sub Edit_MouseLeave() Handles Me.MouseLeave, BtnClear.MouseEnter
        IsPressed = False
    End Sub
    Private Sub Edit_MouseUp(sender As Object, e As MouseButtonEventArgs) Handles Me.MouseLeftButtonUp
        If Not IsPressed Then Return
        IsPressed = False
        e.Handled = True
        RaiseEvent Click(Me)
    End Sub
    Private Sub RequestClear() Handles BtnClear.Click
        RaiseEvent ClearRequested(Me)
    End Sub

    Private Sub ResourceFilter_Loaded() Handles Me.Loaded
        PanBack.BorderThickness = New Thickness(1 / VisualTreeHelper.GetDpi(Me).DpiScaleX)
    End Sub
    Protected Overrides Sub OnDpiChanged(oldDpi As DpiScale, newDpi As DpiScale)
        MyBase.OnDpiChanged(oldDpi, newDpi)
        PanBack.BorderThickness = New Thickness(1 / newDpi.DpiScaleX)
    End Sub

    Public Sub ClearSelection()
        For Each Item In Options
            Item.IsChecked = False
        Next
    End Sub

    Public Sub Refresh()
        Dim Caption = If(Text, Selected.Join(" / "))
        Dim Active = Caption <> ""
        Dim HasIcon = Active AndAlso Icon IsNot Nothing
        LabText.Text = If(Active, Caption, Title & " …")
        ImgIcon.Source = Icon
        ImgIcon.Visibility = HasIcon.ToVisibility
        BtnClear.Visibility = Active.ToVisibility
        LabText.Margin = New Thickness(If(HasIcon, 0, 10), 0, If(Active, 1, 10), 0)
        MaxWidth = If(Active AndAlso Not HasIcon, 199, Double.PositiveInfinity)
        RefreshColor()
    End Sub

    Private IsMenuOpen As Boolean
    Public Sub SetMenuOpen(Value As Boolean)
        IsMenuOpen = Value
        RefreshColor()
    End Sub
    Private Sub RefreshColor() Handles Me.MouseEnter, Me.MouseLeave
        Dim Active = BtnClear.Visibility = Visibility.Visible
        Dim Hover = IsMouseOver
        Dim Fore = If(Active, If(Hover, "ColorBrush3", "ColorBrush2"), "ColorBrushGray4")
        Dim Back = If(Hover OrElse IsMenuOpen, "ColorBrush8", "ColorBrushTransparent")
        Dim BorderKey = If(Active, "ColorBrush5", If(Hover, Nothing, "ColorBrushCardBorder"))
        Dim HoverBorder = If(BorderKey Is Nothing, MyColor.Lerp(ColorGray5, ColorGray6, 0.7), Nothing)
        Dim AnimationName = "Resource Filter " & BtnClear.Uuid
        If IsLoaded AndAlso AniControlEnabled = 0 Then
            Dim Duration = If(Hover, 70, 200)
            AniStart({AaColor(LabText, TextBlock.ForegroundProperty, Fore, Duration),
                      AaColor(PanHover, Border.BackgroundProperty, Back, Duration),
                      If(BorderKey Is Nothing,
                         AaColor(PanBack, Border.BorderBrushProperty, HoverBorder - PanBack.BorderBrush, Duration),
                         AaColor(PanBack, Border.BorderBrushProperty, BorderKey, Duration))}, AnimationName)
        Else
            AniStop(AnimationName)
            If BorderKey Is Nothing Then
                PanBack.BorderBrush = HoverBorder
            Else
                PanBack.SetResourceReference(Border.BorderBrushProperty, BorderKey)
            End If
            LabText.SetResourceReference(TextBlock.ForegroundProperty, Fore)
            PanHover.SetResourceReference(Border.BackgroundProperty, Back)
        End If
    End Sub
End Class
