''' <summary>
''' 已删除的整合包 Mod 的置灰记录，仅保留“彻底删除记录”操作。
''' </summary>
Public Class MyModTombstoneItem

    Public Property FileName As String
        Get
            Return LabTitle.Text
        End Get
        Set(value As String)
            LabTitle.Text = If(value, "")
        End Set
    End Property

    Public Property DeletedAt As String
        Get
            Return _DeletedAt
        End Get
        Set(value As String)
            _DeletedAt = If(value, "")
            LabInfo.Text = If(String.IsNullOrEmpty(_DeletedAt), "已删除", $"已删除 · {ModCategoryStore.FormatTime(_DeletedAt)}")
        End Set
    End Property
    Private _DeletedAt As String = ""

    Public Event RemoveRequested(sender As MyModTombstoneItem, e As EventArgs)

    Public Sub New()
        InitializeComponent()
        AddHandler BtnRemove.Click, AddressOf BtnRemove_Click
    End Sub

    Private Sub BtnRemove_Click(sender As Object, e As MouseButtonEventArgs)
        RaiseEvent RemoveRequested(Me, EventArgs.Empty)
    End Sub

End Class
