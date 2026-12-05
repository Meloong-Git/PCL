''' <summary>
''' 保存一个版本中所有 Mod 的分类、来源与墓碑信息。
''' 文件位于 %APPDATA%\PCL\ModCategories\&lt;版本目录名&gt;.json。
''' </summary>
Public Class ModCategoryStore

    Public Const SchemaVersion As Integer = 1
    Public Const OriginPack As String = "pack"
    Public Const OriginUser As String = "user"

    ''' <summary>
    ''' 版本目录名。
    ''' </summary>
    Public ReadOnly Property InstanceName As String
    ''' <summary>
    ''' 元数据文件路径。
    ''' </summary>
    Public ReadOnly Property FilePath As String
    ''' <summary>
    ''' 建立基线的时间，ISO 8601 文本。
    ''' </summary>
    Public Property BaselineAt As String = ""
    ''' <summary>
    ''' 虚拟分类。M1/M2 暂未提供编辑入口，但需要原样保留 M3 写入的数据。
    ''' </summary>
    Public ReadOnly Property Categories As New List(Of ModCategoryInfo)
    ''' <summary>
    ''' 以 EnabledName 为键的 Mod 元数据。
    ''' </summary>
    Public ReadOnly Property Mods As New Dictionary(Of String, ModMeta)(StringComparer.OrdinalIgnoreCase)
    ''' <summary>
    ''' 是否还没有可用基线（首次打开，或文件损坏后重建）。
    ''' </summary>
    Public Property IsNew As Boolean = False

    Private Sub New(VersionName As String)
        InstanceName = VersionName
        FilePath = Path.Combine(Paths.AppDataThenName, "ModCategories", VersionName & ".json")
    End Sub

    ''' <summary>
    ''' 读取指定版本的元数据；文件不存在或损坏时返回一个待建立基线的新存储。
    ''' </summary>
    Public Shared Function Load(Instance As McInstance) As ModCategoryStore
        Dim Store As New ModCategoryStore(Instance.Name)
        If Not FileUtils.Exists(Store.FilePath) Then
            Store.IsNew = True
            Return Store
        End If

        Try
            Dim Content As String = FileUtils.ReadAsString(Store.FilePath)
            If String.IsNullOrWhiteSpace(Content) Then Throw New FormatException("元数据文件为空")
            Dim Root As JObject = TryCast(Content.DeserializeJson(), JObject)
            If Root Is Nothing Then Throw New FormatException("元数据根节点不是 JSON 对象")

            Dim SchemaToken = Root("schema")
            If SchemaToken Is Nothing OrElse SchemaToken.Type <> JTokenType.Integer OrElse
               SchemaToken.Value(Of Integer)() <> SchemaVersion Then
                Throw New FormatException("不支持的元数据版本")
            End If

            Store.BaselineAt = ReadString(Root("baselineAt"))
            Dim CategoriesToken = Root("categories")
            If CategoriesToken IsNot Nothing AndAlso CategoriesToken.Type = JTokenType.Array Then
                For Each CategoryToken As JToken In CategoriesToken
                    If CategoryToken.Type <> JTokenType.Object Then Continue For
                    Dim CategoryJson = CType(CategoryToken, JObject)
                    Store.Categories.Add(New ModCategoryInfo With {
                        .Id = ReadString(CategoryJson("id")),
                        .Name = ReadString(CategoryJson("name")),
                        .Color = ReadString(CategoryJson("color")),
                        .Order = ReadInteger(CategoryJson("order"))
                    })
                Next
            End If

            Dim ModsToken = Root("mods")
            If ModsToken IsNot Nothing AndAlso ModsToken.Type = JTokenType.Object Then
                For Each ModProperty As JProperty In CType(ModsToken, JObject).Properties
                    If ModProperty.Value Is Nothing OrElse ModProperty.Value.Type <> JTokenType.Object Then Continue For
                    Dim ModJson = CType(ModProperty.Value, JObject)
                    Store.Mods(ModProperty.Name) = New ModMeta With {
                        .Origin = ReadString(ModJson("origin"), OriginUser),
                        .Category = ReadString(ModJson("category")),
                        .FirstSeen = ReadString(ModJson("firstSeen")),
                        .DeletedAt = ReadString(ModJson("deletedAt"))
                    }
                Next
            End If

            If String.IsNullOrEmpty(Store.BaselineAt) Then Store.IsNew = True
        Catch ex As Exception
            Logger.Warn(ex, $"读取 Mod 分类元数据失败，将备份并重建基线：{Store.FilePath}")
            Store.BackupBrokenFile()
            Store.Categories.Clear()
            Store.Mods.Clear()
            Store.BaselineAt = ""
            Store.IsNew = True
        End Try

        Return Store
    End Function

    ''' <summary>
    ''' 将当前 Mod 列表与元数据同步。
    ''' 首次同步时把所有现有 Mod 记作 pack；之后新出现的文件记作 user。
    ''' 返回本次是否建立了新基线。
    ''' </summary>
    Public Function Sync(CurrentMods As IEnumerable(Of LocalResourceFile)) As Boolean
        Dim CurrentList = CurrentMods.ToList()
        Dim NowText As String = GetNowText()

        If IsNew OrElse String.IsNullOrEmpty(BaselineAt) Then
            BaselineAt = NowText
            For Each Entry As LocalResourceFile In CurrentList
                Dim Meta As ModMeta = Nothing
                If Not Mods.TryGetValue(Entry.EnabledName, Meta) Then Meta = New ModMeta()
                Meta.Origin = OriginPack
                Meta.DeletedAt = ""
                If String.IsNullOrEmpty(Meta.FirstSeen) Then Meta.FirstSeen = NowText
                Mods(Entry.EnabledName) = Meta
            Next
            IsNew = False
            Save()
            Logger.Info($"已为版本 {InstanceName} 建立 Mod 基线，共 {CurrentList.Count} 个文件")
            Return True
        End If

        Dim Changed As Boolean = False
        For Each Entry As LocalResourceFile In CurrentList
            Dim Meta As ModMeta = Nothing
            If Not Mods.TryGetValue(Entry.EnabledName, Meta) Then
                Mods(Entry.EnabledName) = New ModMeta With {
                    .Origin = OriginUser,
                    .FirstSeen = NowText,
                    .DeletedAt = ""
                }
                Changed = True
            ElseIf Not String.IsNullOrEmpty(Meta.DeletedAt) Then
                '同名文件重新出现，撤销墓碑。
                Meta.DeletedAt = ""
                Changed = True
            End If
        Next

        '可选：把手动删除或改名的原版文件也记成墓碑。默认关闭，避免把临时不可访问的目录误判为删除。
        If Settings.Get(Of Boolean)("ModCategoryAutoTombstone") Then
            Dim CurrentKeys As New HashSet(Of String)(CurrentList.Select(Function(m) m.EnabledName), StringComparer.OrdinalIgnoreCase)
            For Each Pair As KeyValuePair(Of String, ModMeta) In Mods
                If Pair.Value.Origin <> OriginPack OrElse Not String.IsNullOrEmpty(Pair.Value.DeletedAt) Then Continue For
                If CurrentKeys.Contains(Pair.Key) Then Continue For
                Pair.Value.DeletedAt = NowText
                Changed = True
            Next
        End If

        If Changed Then Save()
        Return False
    End Function

    ''' <summary>
    ''' 把当前所有 Mod 重新定为 pack 基线。
    ''' 已有墓碑保留；当前文件如果此前是 user，会变成 pack。
    ''' </summary>
    Public Function RebuildBaseline(CurrentMods As IEnumerable(Of LocalResourceFile)) As Boolean
        Dim CurrentList = CurrentMods.ToList()
        Dim CurrentKeys As New HashSet(Of String)(CurrentList.Select(Function(m) m.EnabledName), StringComparer.OrdinalIgnoreCase)
        Dim NowText As String = GetNowText()
        Dim NewMods As New Dictionary(Of String, ModMeta)(StringComparer.OrdinalIgnoreCase)

        '保留仍然有意义的墓碑；当前已存在的同名文件不算墓碑。
        For Each Pair As KeyValuePair(Of String, ModMeta) In Mods
            If CurrentKeys.Contains(Pair.Key) OrElse String.IsNullOrEmpty(Pair.Value.DeletedAt) Then Continue For
            NewMods(Pair.Key) = Pair.Value
        Next
        For Each Entry As LocalResourceFile In CurrentList
            Dim Meta = GetMeta(Entry.EnabledName)
            If Meta Is Nothing Then Meta = New ModMeta()
            Meta.Origin = OriginPack
            Meta.DeletedAt = ""
            If String.IsNullOrEmpty(Meta.FirstSeen) Then Meta.FirstSeen = NowText
            NewMods(Entry.EnabledName) = Meta
        Next

        Mods.Clear()
        For Each Pair As KeyValuePair(Of String, ModMeta) In NewMods
            Mods(Pair.Key) = Pair.Value
        Next
        BaselineAt = NowText
        IsNew = False
        Dim Saved As Boolean = Save()
        If Saved Then Logger.Info($"已重建版本 {InstanceName} 的 Mod 基线，共 {CurrentList.Count} 个文件")
        Return Saved
    End Function

    ''' <summary>
    ''' 新建一个虚拟分类。
    ''' </summary>
    Public Function AddCategory(Name As String, Color As String) As ModCategoryInfo
        If String.IsNullOrWhiteSpace(Name) Then Return Nothing
        Dim Category As New ModCategoryInfo With {
            .Id = Guid.NewGuid().ToString("N").Substring(0, 8),
            .Name = Name.Trim(),
            .Color = If(Color, ""),
            .Order = Categories.Count
        }
        While Categories.Any(Function(c) c.Id = Category.Id)
            Category.Id = Guid.NewGuid().ToString("N").Substring(0, 8)
        End While
        Categories.Add(Category)
        Save()
        Return Category
    End Function

    ''' <summary>
    ''' 修改分类名称或颜色，传 Nothing 表示不改。
    ''' </summary>
    Public Function UpdateCategory(Id As String, Optional Name As String = Nothing, Optional Color As String = Nothing) As Boolean
        Dim Category = Categories.FirstOrDefault(Function(c) c.Id = Id)
        If Category Is Nothing Then Return False
        If Name IsNot Nothing Then Category.Name = Name.Trim()
        If Color IsNot Nothing Then Category.Color = Color
        Return Save()
    End Function

    ''' <summary>
    ''' 删除分类，分类中的 Mod 会回到未分类。
    ''' </summary>
    Public Function RemoveCategory(Id As String) As Boolean
        Dim Category = Categories.FirstOrDefault(Function(c) c.Id = Id)
        If Category Is Nothing Then Return False
        Categories.Remove(Category)
        For i = 0 To Categories.Count - 1
            Categories(i).Order = i
        Next
        For Each Meta As ModMeta In Mods.Values
            If Meta.Category = Id Then Meta.Category = ""
        Next
        Return Save()
    End Function

    ''' <summary>
    ''' 把 Mod 移到指定分类；传空字符串表示移到未分类。
    ''' </summary>
    Public Function SetModCategory(EnabledName As String, CategoryId As String) As Boolean
        If Not String.IsNullOrEmpty(CategoryId) AndAlso Not Categories.Any(Function(c) c.Id = CategoryId) Then Return False
        Dim Meta = GetMeta(EnabledName)
        If Meta Is Nothing Then
            Meta = New ModMeta With {.Origin = OriginUser, .FirstSeen = GetNowText()}
        End If
        Meta.Category = If(CategoryId, "")
        Mods(EnabledName) = Meta
        Return Save()
    End Function

    ''' <summary>
    ''' 读取指定 Mod 的元数据，不存在时返回 Nothing。
    ''' </summary>
    Public Function GetMeta(EnabledName As String) As ModMeta
        Dim Meta As ModMeta = Nothing
        If Mods.TryGetValue(EnabledName, Meta) Then Return Meta
        Return Nothing
    End Function

    ''' <summary>
    ''' 获取来源（pack / user / 空）。空表示没有元数据，界面上归入“未分类”。
    ''' </summary>
    Public Function GetOrigin(EnabledName As String) As String
        Dim Meta = GetMeta(EnabledName)
        Return If(Meta Is Nothing, "", If(Meta.Origin, ""))
    End Function

    ''' <summary>
    ''' 将 pack 来源的 Mod 标记为墓碑。user 来源不产生墓碑。
    ''' 批量删除时可将 SaveImmediately 设为 False，最后统一保存一次。
    ''' </summary>
    Public Function MarkDeleted(EnabledName As String, Optional SaveImmediately As Boolean = True) As Boolean
        Dim Meta = GetMeta(EnabledName)
        If Meta Is Nothing OrElse Meta.Origin <> OriginPack Then Return False
        If Not String.IsNullOrEmpty(Meta.DeletedAt) Then Return False
        Meta.DeletedAt = GetNowText()
        If SaveImmediately Then Return Save()
        Return True
    End Function

    ''' <summary>
    ''' 彻底删除一条墓碑记录。
    ''' </summary>
    Public Function RemoveTombstone(EnabledName As String) As Boolean
        Dim Meta = GetMeta(EnabledName)
        If Meta Is Nothing OrElse String.IsNullOrEmpty(Meta.DeletedAt) Then Return False
        Mods.Remove(EnabledName)
        Save()
        Return True
    End Function

    ''' <summary>
    ''' 获取所有墓碑，按删除时间从新到旧排列。
    ''' </summary>
    Public Function GetTombstones() As List(Of ModTombstone)
        Dim Result As New List(Of ModTombstone)
        For Each Pair As KeyValuePair(Of String, ModMeta) In Mods
            If String.IsNullOrEmpty(Pair.Value.DeletedAt) Then Continue For
            Result.Add(New ModTombstone With {
                .FileName = Pair.Key,
                .DeletedAt = Pair.Value.DeletedAt,
                .Origin = Pair.Value.Origin
            })
        Next
        Return Result.OrderByDescending(Function(t) t.DeletedAt).ToList()
    End Function

    ''' <summary>
    ''' 保存元数据。失败时只记录日志，不阻塞 Mod 页面。
    ''' </summary>
    Public Function Save() As Boolean
        Try
            Dim Root As New JObject
            Root("schema") = SchemaVersion
            Root("instance") = InstanceName
            If String.IsNullOrEmpty(BaselineAt) Then
                Root("baselineAt") = JValue.CreateNull()
            Else
                Root("baselineAt") = BaselineAt
            End If

            Dim CategoriesJson As New JArray
            For Each Category As ModCategoryInfo In Categories
                CategoriesJson.Add(New JObject From {
                    {"id", Category.Id},
                    {"name", Category.Name},
                    {"color", Category.Color},
                    {"order", Category.Order}
                })
            Next
            Root("categories") = CategoriesJson

            Dim ModsJson As New JObject
            For Each Pair As KeyValuePair(Of String, ModMeta) In Mods
                Dim MetaJson As New JObject
                MetaJson("origin") = Pair.Value.Origin
                If String.IsNullOrEmpty(Pair.Value.Category) Then
                    MetaJson("category") = JValue.CreateNull()
                Else
                    MetaJson("category") = Pair.Value.Category
                End If
                MetaJson("firstSeen") = Pair.Value.FirstSeen
                If String.IsNullOrEmpty(Pair.Value.DeletedAt) Then
                    MetaJson("deletedAt") = JValue.CreateNull()
                Else
                    MetaJson("deletedAt") = Pair.Value.DeletedAt
                End If
                ModsJson(Pair.Key) = MetaJson
            Next
            Root("mods") = ModsJson

            FileUtils.WriteAtomic(FilePath, Root.ToString(Formatting.Indented))
            Return True
        Catch ex As Exception
            Logger.Warn(ex, $"保存 Mod 分类元数据失败：{FilePath}")
            Return False
        End Try
    End Function

    ''' <summary>
    ''' 把损坏的元数据备份为 .bak，便于用户人工恢复。
    ''' </summary>
    Private Sub BackupBrokenFile()
        Try
            If Not FileUtils.Exists(FilePath) Then Return
            Dim BackupPath As String = FilePath & ".bak"
            If FileUtils.Exists(BackupPath) Then FileUtils.Delete(BackupPath)
            FileUtils.Copy(FilePath, BackupPath)
        Catch ex As Exception
            Logger.Warn(ex, $"备份损坏的 Mod 分类元数据失败：{FilePath}")
        End Try
    End Sub

    Public Shared Function GetNowText() As String
        Return DateTimeOffset.Now.ToString("o")
    End Function

    Public Shared Function FormatTime(Value As String) As String
        Dim Parsed As DateTimeOffset
        If DateTimeOffset.TryParse(Value, Parsed) Then Return Parsed.LocalDateTime.ToString("yyyy-MM-dd HH:mm")
        Return If(Value, "")
    End Function

    Private Shared Function ReadString(Token As JToken, Optional DefaultValue As String = "") As String
        If Token Is Nothing OrElse Token.Type = JTokenType.Null OrElse Token.Type = JTokenType.Undefined Then Return DefaultValue
        Return Token.ToString()
    End Function

    Private Shared Function ReadInteger(Token As JToken, Optional DefaultValue As Integer = 0) As Integer
        If Token Is Nothing OrElse Token.Type <> JTokenType.Integer Then Return DefaultValue
        Return Token.Value(Of Integer)()
    End Function

    Public Class ModMeta
        Public Property Origin As String = ModCategoryStore.OriginUser
        Public Property Category As String = ""
        Public Property FirstSeen As String = ""
        Public Property DeletedAt As String = ""
    End Class

    Public Class ModCategoryInfo
        Public Property Id As String = ""
        Public Property Name As String = ""
        Public Property Color As String = ""
        Public Property Order As Integer = 0
    End Class

    Public Class ModTombstone
        Public Property FileName As String = ""
        Public Property DeletedAt As String = ""
        Public Property Origin As String = ""
    End Class

End Class
