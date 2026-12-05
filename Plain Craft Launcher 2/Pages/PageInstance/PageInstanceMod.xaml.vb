Public Class PageInstanceMod
    Implements IRefreshable

#Region "初始化"

    Private IsLoad As Boolean = False
    Public Sub PageOther_Loaded() Handles Me.Loaded

        If FrmMain.PageLast.Page <> FormMain.PageType.ResourceDetail Then PanBack.ScrollToHome()
        AniControlEnabled += 1
        SelectedMods.Clear()
        ReloadModList()
        ChangeAllSelected(False)
        AniControlEnabled -= 1

        '非重复加载部分
        If IsLoad Then Return
        IsLoad = True

        AddHandler FrmMain.KeyDown, AddressOf FrmMain_KeyDown
        '调整按钮边距（这玩意儿没法从 XAML 改）
        For Each Btn As MyRadioButton In PanFilter.Children
            Btn.LabText.Margin = New Thickness(-2, 0, 8, 0)
        Next

    End Sub
    ''' <summary>
    ''' 刷新 Mod 列表。
    ''' </summary>
    Public Sub ReloadModList(Optional ForceReload As Boolean = False)
        If Not LoaderRun(If(ForceReload, LoaderFolderRunType.ForceRun, LoaderFolderRunType.RunOnUpdated)) Then Return
        Logger.Info("已刷新 Mod 列表")
        Filter = FilterType.All
        PanBack.ScrollToHome()
        SearchBox.Text = ""
    End Sub
    '强制刷新
    Private Sub RefreshSelf() Implements IRefreshable.Refresh
        Refresh()
    End Sub
    Public Shared Sub Refresh()
        Try
            ResourceProject.Cache.Clear()
            ResourceVersion.ProjectFilesCache.Clear()
            FileUtils.Delete(PathTemp & "Cache\LocalMod.json")
            Logger.Info("由于点击刷新按钮，清理本地 Mod 信息缓存")
        Catch ex As Exception
            Logger.Warn(ex, "强制刷新时清理本地 Mod 信息缓存失败")
        End Try
        If FrmInstanceMod IsNot Nothing Then FrmInstanceMod.ReloadModList(True) '无需 Else，还没加载刷个鬼的新
        FrmInstanceLeft.ItemMod.Checked = True
        Hint("正在刷新……", Log:=False)
    End Sub

    Private Sub LoaderInit() Handles Me.Initialized
        PageLoaderInit(Load, PanLoad, PanAllBack, Nothing, LocalResourceLoader, AddressOf LoadUIFromLoaderOutput, AutoRun:=False)
    End Sub
    Private Sub Load_Click(sender As Object, e As MouseButtonEventArgs) Handles Load.Click
        If LocalResourceLoader.State = LoadState.Failed Then LoaderRun(LoaderFolderRunType.ForceRun)
    End Sub
    Public Function LoaderRun(Type As LoaderFolderRunType) As Boolean
        Return LoaderFolderRun(LocalResourceLoader, PageInstanceLeft.Instance.PathIndie & "mods\", Type)
    End Function

#End Region

#Region "UI 化"

    ''' <summary>
    ''' 已加载的 Mod UI 缓存，不确保按显示顺序排列。Key 为 Mod 的 RawFileName。
    ''' </summary>
    Public ModItems As New ConcurrentDictionary(Of String, MyLocalModItem)
    ''' <summary>
    ''' 当前版本的 Mod 分类元数据。
    ''' </summary>
    Private ModStore As ModCategoryStore
    ''' <summary>
    ''' 已折叠的分组，刷新列表后仍然保留。
    ''' </summary>
    Private ReadOnly CollapsedGroups As New HashSet(Of String)
    ''' <summary>
    ''' 当前筛选结果中的 Mod 键，包含被折叠分组里的项。
    ''' </summary>
    Private ReadOnly VisibleModKeys As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    ''' <summary>
    ''' 获取当前版本的元数据，版本变化时重新读取。
    ''' </summary>
    Private Function EnsureModStore() As ModCategoryStore
        Dim Instance = PageInstanceLeft.Instance
        If Instance Is Nothing Then Return Nothing
        If ModStore Is Nothing OrElse ModStore.InstanceName <> Instance.Name Then
            ModStore = ModCategoryStore.Load(Instance)
            CollapsedGroups.Clear()
        End If
        Return ModStore
    End Function
    ''' <summary>
    ''' 将加载器结果的 Mod 列表加载为 UI。
    ''' </summary>
    Private Sub LoadUIFromLoaderOutput()
        Try
            Dim Store = EnsureModStore()
            If Store IsNot Nothing Then Store.Sync(LocalResourceLoader.Output)
            Dim Tombstones = If(Store?.GetTombstones(), New List(Of ModCategoryStore.ModTombstone))

            '判断应该显示哪一个页面（只剩墓碑时仍然要显示列表）
            If LocalResourceLoader.Output.Any() OrElse Tombstones.Any() Then
                PanBack.Visibility = Visibility.Visible
                PanEmpty.Visibility = Visibility.Collapsed
            Else
                PanEmpty.Visibility = Visibility.Visible
                PanBack.Visibility = Visibility.Collapsed
                Return
            End If
            '修改缓存
            ModItems.Clear()
            For Each ModEntity As LocalResourceFile In LocalResourceLoader.Output
                ModItems(ModEntity.EnabledName) = McModListItem(ModEntity)
            Next
            '显示结果
            Filter = FilterType.All
            SearchBox.Text = "" '这会触发结果刷新，所以需要在 ModItems 更新之后，详见 #3124 的视频
            RefreshUI()
        Catch ex As Exception
            Logger.Error(ex, "加载 Mod 列表 UI 失败")
        End Try
    End Sub
    Private Function McModListItem(Entry As LocalResourceFile) As MyLocalModItem
        AniControlEnabled += 1
        Dim NewItem As New MyLocalModItem With {.SnapsToDevicePixels = True, .Entry = Entry,
            .ButtonHandler = AddressOf McModContent, .Checked = SelectedMods.Contains(Entry.EnabledName)}
        AddHandler Entry.OnUpdate, Sub() RunInUi(AddressOf NewItem.Refresh)
        AniControlEnabled -= 1
        Return NewItem
    End Function
    Private Sub McModContent(sender As MyLocalModItem, e As EventArgs)
        '点击事件
        AddHandler sender.Changed, AddressOf CheckChanged
        AddHandler sender.Click, Sub(ss As MyLocalModItem, ee As EventArgs) ss.Checked = Not ss.Checked
        '图标按钮
        Dim BtnOpen As New MyIconButton With {.LogoScale = 1.05, .Logo = Logo.IconButtonOpen, .Tag = sender}
        BtnOpen.ToolTip = "打开文件位置"
        AddHandler BtnOpen.Click, AddressOf Open_Click
        Dim BtnCont As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonInfo, .Tag = sender}
        BtnCont.ToolTip = "详情"
        AddHandler BtnCont.Click, AddressOf Info_Click
        AddHandler sender.MouseRightButtonUp, AddressOf ModItem_RightClick
        Dim BtnDelete As New MyIconButton With {.LogoScale = 1, .Logo = Logo.IconButtonDelete, .Tag = sender}
        BtnDelete.ToolTip = "删除"
        AddHandler BtnDelete.Click, AddressOf Delete_Click
        Dim BtnED As New MyIconButton With {.LogoScale = 1, .Logo = If(sender.Entry.IsEnabled, Logo.IconButtonStop, Logo.IconButtonCheck), .Tag = sender}
        BtnED.ToolTip = If(sender.Entry.IsEnabled, "禁用", "启用")
        AddHandler BtnED.Click, AddressOf ED_Click
        sender.Buttons = {BtnCont, BtnOpen, BtnED, BtnDelete}
    End Sub

    ''' <summary>
    ''' 刷新整个 UI。
    ''' </summary>
    Public Sub RefreshUI()
        If PanList Is Nothing Then Return
        Dim ShowingMods = If(IsSearching, SearchResult, If(LocalResourceLoader.Output, New List(Of LocalResourceFile))).Where(Function(m) CanPassFilter(m)).ToList
        VisibleModKeys.Clear()
        For Each TargetMod As LocalResourceFile In ShowingMods
            VisibleModKeys.Add(TargetMod.EnabledName)
        Next
        Dim Store = EnsureModStore()
        Dim Tombstones = If(Store?.GetTombstones(), New List(Of ModCategoryStore.ModTombstone))
        '墓碑只在“全部”或搜索时显示；其他筛选条件只针对现存文件。
        If IsSearching Then
            Dim Query As String = SearchBox.Text.Trim()
            Tombstones = Tombstones.Where(Function(t) t.FileName.IndexOf(Query, StringComparison.OrdinalIgnoreCase) >= 0).ToList()
        ElseIf Filter <> FilterType.All Then
            Tombstones.Clear()
        End If

        '重新列出列表
        AniControlEnabled += 1
        PanList.Children.Clear()
        If Store IsNot Nothing AndAlso Store.Categories.Any() Then
            '有自定义分类时按分类分组；原版/新增降级为筛选条件。
            For Each Category As ModCategoryStore.ModCategoryInfo In Store.Categories.OrderBy(Function(c) c.Order)
                AddCategoryGroup(Category, ShowingMods.Where(Function(m) IsInCategory(Store, m, Category.Id)))
            Next
            AddCategoryGroup(Nothing, ShowingMods.Where(Function(m) IsUncategorized(Store, m)))
        Else
            '还没有自定义分类时保留原来的来源分组，避免第一次打开全挤进“未分类”。
            AddModGroup("pack", "原版", ShowingMods.Where(Function(m) IsOriginGroup(Store, m, ModCategoryStore.OriginPack)))
            AddModGroup("user", "新增", ShowingMods.Where(Function(m) IsOriginGroup(Store, m, ModCategoryStore.OriginUser)))
            AddModGroup("other", "未分类", ShowingMods.Where(Function(m) Not IsOriginGroup(Store, m, ModCategoryStore.OriginPack) AndAlso Not IsOriginGroup(Store, m, ModCategoryStore.OriginUser)))
        End If
        AddTombstoneGroup(Tombstones)
        PanList.Visibility = If(PanList.Children.Count > 0, Visibility.Visible, Visibility.Collapsed)
        AniControlEnabled -= 1
        SelectedMods = SelectedMods.Where(Function(m) ShowingMods.Any(Function(s) s.EnabledName = m)).ToList '取消选中已经不显示的 Mod
        RefreshBars()
    End Sub

    ''' <summary>
    ''' 判断 Mod 是否属于指定来源分组。没有元数据的 Mod 归入“未分类”。
    ''' </summary>
    Private Function IsOriginGroup(Store As ModCategoryStore, ModEntry As LocalResourceFile, Origin As String) As Boolean
        Return Store IsNot Nothing AndAlso Store.GetOrigin(ModEntry.EnabledName) = Origin
    End Function

    Private Function IsInCategory(Store As ModCategoryStore, ModEntry As LocalResourceFile, CategoryId As String) As Boolean
        If Store Is Nothing Then Return False
        Dim Meta = Store.GetMeta(ModEntry.EnabledName)
        Return Meta IsNot Nothing AndAlso Meta.Category = CategoryId
    End Function

    Private Function IsUncategorized(Store As ModCategoryStore, ModEntry As LocalResourceFile) As Boolean
        If Store Is Nothing Then Return True
        Dim Meta = Store.GetMeta(ModEntry.EnabledName)
        If Meta Is Nothing OrElse String.IsNullOrEmpty(Meta.Category) Then Return True
        Return Not Store.Categories.Any(Function(c) c.Id = Meta.Category)
    End Function

    ''' <summary>
    ''' 添加一个自定义分类分组。Category 为 Nothing 时表示“未分类”。
    ''' </summary>
    Private Sub AddCategoryGroup(Category As ModCategoryStore.ModCategoryInfo,
                                 GroupMods As IEnumerable(Of LocalResourceFile))
        Dim Items = GroupMods.ToList()
        Dim ShowEmpty As Boolean = Not IsSearching AndAlso Filter = FilterType.All
        If Category Is Nothing AndAlso Not Items.Any() Then Return
        If Category IsNot Nothing AndAlso Not Items.Any() AndAlso Not ShowEmpty Then Return

        Dim GroupKey As String = If(Category Is Nothing, "uncategorized", "cat:" & Category.Id)
        Dim GroupTitle As String = If(Category Is Nothing, "未分类", Category.Name)
        Dim Header As New MyModCategoryHeader With {
            .GroupKey = GroupKey,
            .Title = GroupTitle,
            .Count = Items.Count,
            .AccentColor = If(Category Is Nothing, "", Category.Color),
            .Collapsed = CollapsedGroups.Contains(GroupKey),
            .Tag = Category
        }
        AddHandler Header.Toggled, AddressOf ModCategoryHeader_Toggled
        AddHandler Header.MouseRightButtonUp, AddressOf ModGroupHeader_RightClick
        PanList.Children.Add(Header)
        If Header.Collapsed Then Return
        For Each TargetMod As LocalResourceFile In Items
            Dim Item As MyLocalModItem = Nothing
            If Not ModItems.TryGetValue(TargetMod.EnabledName, Item) Then Continue For
            Item.Checked = SelectedMods.Contains(TargetMod.EnabledName)
            Item.CategoryTint = If(Category Is Nothing, "", Category.Color)
            PanList.Children.Add(Item)
        Next
    End Sub

    ''' <summary>
    ''' 添加一个可折叠的 Mod 分组。
    ''' </summary>
    Private Sub AddModGroup(GroupKey As String, GroupTitle As String, GroupMods As IEnumerable(Of LocalResourceFile))
        Dim Items = GroupMods.ToList()
        If Not Items.Any() Then Return
        Dim Header As New MyModCategoryHeader With {
            .GroupKey = GroupKey,
            .Title = GroupTitle,
            .Count = Items.Count,
            .Collapsed = CollapsedGroups.Contains(GroupKey)
        }
        AddHandler Header.Toggled, AddressOf ModCategoryHeader_Toggled
        AddHandler Header.MouseRightButtonUp, AddressOf ModGroupHeader_RightClick
        PanList.Children.Add(Header)
        If Header.Collapsed Then Return
        For Each TargetMod As LocalResourceFile In Items
            Dim Item As MyLocalModItem = Nothing
            If Not ModItems.TryGetValue(TargetMod.EnabledName, Item) Then Continue For
            Item.Checked = SelectedMods.Contains(TargetMod.EnabledName) '更新选中状态
            Item.CategoryTint = ""
            PanList.Children.Add(Item)
        Next
    End Sub

    ''' <summary>
    ''' 添加墓碑分组。
    ''' </summary>
    Private Sub AddTombstoneGroup(Tombstones As List(Of ModCategoryStore.ModTombstone))
        If Not Tombstones.Any() Then Return
        Dim Header As New MyModCategoryHeader With {
            .GroupKey = "tombstone",
            .Title = "已删除",
            .Count = Tombstones.Count,
            .Collapsed = CollapsedGroups.Contains("tombstone")
        }
        AddHandler Header.Toggled, AddressOf ModCategoryHeader_Toggled
        AddHandler Header.MouseRightButtonUp, AddressOf ModGroupHeader_RightClick
        PanList.Children.Add(Header)
        If Header.Collapsed Then Return
        For Each Tombstone As ModCategoryStore.ModTombstone In Tombstones
            Dim Item As New MyModTombstoneItem With {.FileName = Tombstone.FileName, .DeletedAt = Tombstone.DeletedAt}
            AddHandler Item.RemoveRequested, AddressOf TombstoneRemoveRequested
            PanList.Children.Add(Item)
        Next
    End Sub

    Private Sub ModCategoryHeader_Toggled(sender As MyModCategoryHeader, e As EventArgs)
        If sender.Collapsed Then
            CollapsedGroups.Add(sender.GroupKey)
        Else
            CollapsedGroups.Remove(sender.GroupKey)
        End If
        RefreshUI()
    End Sub

    ''' <summary>
    ''' 分组头的右键菜单：分类管理、重建基线、手动删除检测开关。
    ''' </summary>
    Private Sub ModGroupHeader_RightClick(sender As Object, e As MouseButtonEventArgs)
        Dim Header = TryCast(sender, MyModCategoryHeader)
        If Header Is Nothing Then Return
        e.Handled = True
        Dim Menu As New ContextMenu With {
            .PlacementTarget = Header,
            .Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
            .MinWidth = 185
        }
        ApplyModMenuStyle(Menu)
        Dim Category = TryCast(Header.Tag, ModCategoryStore.ModCategoryInfo)
        If Category IsNot Nothing Then
            Dim BtnRename As New MyMenuItem With {.Header = "重命名...", .Icon = IconRename}
            AddHandler BtnRename.Click, Sub(s As Object, args As RoutedEventArgs) RenameCategory(Category)
            Dim BtnColor As New MyMenuItem With {.Header = "修改颜色...", .Icon = IconColor}
            AddHandler BtnColor.Click, Sub(s As Object, args As RoutedEventArgs) ChangeCategoryColor(Category)
            Dim BtnDelete As New MyMenuItem With {.Header = "删除分类...", .Icon = IconDelete}
            AddHandler BtnDelete.Click, Sub(s As Object, args As RoutedEventArgs) DeleteCategory(Category)
            Menu.Items.Add(BtnRename)
            Menu.Items.Add(BtnColor)
            Menu.Items.Add(BtnDelete)
        End If
        Dim BtnRebuild As New MyMenuItem With {
            .Header = "重建基线...",
            .Icon = IconRefresh,
            .Margin = New Thickness(0, If(Category Is Nothing, 0, 4), 0, 0)
        }
        AddHandler BtnRebuild.Click, Sub(s As Object, args As RoutedEventArgs) RebuildModBaseline()
        Dim BtnAutoTombstone As New MyMenuItem With {
            .Header = "自动记录手动删除",
            .Icon = If(AutoTombstoneEnabled, IconCheck, IconMinus),
            .IsCheckable = True,
            .IsChecked = AutoTombstoneEnabled
        }
        AddHandler BtnAutoTombstone.Click, Sub(s As Object, args As RoutedEventArgs) ToggleAutoTombstone()
        Menu.Items.Add(BtnRebuild)
        Menu.Items.Add(BtnAutoTombstone)
        Header.ContextMenu = Menu
        Menu.IsOpen = True
    End Sub

    Private Shared ReadOnly IconRename As String = "F1 M 53.2929,21.2929L 54.7071,22.7071C 56.4645,24.4645 56.4645,27.3137 54.7071,29.0711L 52.2323,31.5459L 44.4541,23.7677L 46.9289,21.2929C 48.6863,19.5355 51.5355,19.5355 53.2929,21.2929 Z M 31.7262,52.052L 23.948,44.2738L 43.0399,25.182L 50.818,32.9601L 31.7262,52.052 Z M 23.2409,47.1023L 28.8977,52.7591L 21.0463,54.9537L 23.2409,47.1023 Z"
    Private Shared ReadOnly IconDelete As String = "F1 M 26.9166,22.1667L 37.9999,33.25L 49.0832,22.1668L 53.8332,26.9168L 42.7499,38L 53.8332,49.0834L 49.0833,53.8334L 37.9999,42.75L 26.9166,53.8334L 22.1666,49.0833L 33.25,38L 22.1667,26.9167L 26.9166,22.1667 Z"
    Private Shared ReadOnly IconRefresh As String = "F1 M 38,20.5833C 42.9908,20.5833 47.4912,22.6825 50.6667,26.046L 50.6667,17.4167L 55.4166,22.1667L 55.4167,34.8333L 42.75,34.8333L 38,30.0833L 46.8512,30.0833C 44.6768,27.6539 41.517,26.125 38,26.125C 31.9785,26.125 27.0037,30.6068 26.2296,36.4167L 20.6543,36.4167C 21.4543,27.5397 28.9148,20.5833 38,20.5833 Z M 38,49.875C 44.0215,49.875 48.9963,45.3932 49.7703,39.5833L 55.3457,39.5833C 54.5457,48.4603 47.0852,55.4167 38,55.4167C 33.0092,55.4167 28.5088,53.3175 25.3333,49.954L 25.3333,58.5833L 20.5833,53.8333L 20.5833,41.1667L 33.25,41.1667L 38,45.9167L 29.1487,45.9167C 31.3231,48.3461 34.483,49.875 38,49.875 Z"
    Private Shared ReadOnly IconColor As String = "F1 M 32,3C 24,3 19,13 19,21A 13,13 0 0 0 45,21C 45,13 40,3 32,3 Z M 32,14A 6,6 0 1 1 32,26A 6,6 0 1 1 32,14 Z"
    Private Shared ReadOnly IconFolder As String = "F1 M 19,50L 28,34L 63,34L 54,50L 19,50 Z M 19,28.0001L 35,28C 36,25 37.4999,24.0001 37.4999,24.0001L 48.75,24C 49.3023,24 50,24.6977 50,25.25L 50,28L 54,28.0001L 54,32L 27,32L 19,46.4L 19,28.0001 Z"
    Private Shared ReadOnly IconInfo As String = "F1 M 30,8H 38V 16H 30 Z M 30,22H 38V 56H 30 Z"
    Private Shared ReadOnly IconCheck As String = "F1 M 8,30L 20,42L 50,10L 56,16L 20,52L 2,36 Z"
    Private Shared ReadOnly IconMinus As String = "F1 M 8,28H 56V 36H 8 Z"

    ''' <summary>
    ''' 给 Mod 页的右键菜单套一个和卡片一致的圆角、阴影模板。
    ''' </summary>
    Private Sub ApplyModMenuStyle(Menu As ContextMenu)
        Dim TemplateXml =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ContextMenu}'>" &
            "<Border Background='#FBFBFB' BorderBrush='{DynamicResource ColorBrush6}' BorderThickness='1' CornerRadius='7' Padding='4' Margin='0,0,6,6'>" &
            "<Border.Effect><DropShadowEffect Color='{DynamicResource ColorObject1}' BlurRadius='14' ShadowDepth='3' Opacity='0.35'/></Border.Effect>" &
            "<StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" &
            "</Border></ControlTemplate>"
        Menu.Template = CType(System.Windows.Markup.XamlReader.Parse(TemplateXml), ControlTemplate)
    End Sub

    ''' <summary>
    ''' 打开分类配色面板，返回选中的颜色；取消时返回 Nothing。
    ''' </summary>
    Private Function ChooseCategoryColor(Current As String) As String
        Return MyModColorPicker.Show("选择分类颜色", Current)
    End Function

    Private Sub CreateCategory()
        If ModStore Is Nothing Then Return
        Dim NewName = MyMsgBoxInput("新建分类", "给这个分类起个名字。", "", HintText:="例如：优化、实用、科技")
        If String.IsNullOrWhiteSpace(NewName) Then Return
        Dim NewColor = ChooseCategoryColor("#4C9AFF")
        If NewColor Is Nothing Then Return '取消配色就不创建分类
        If ModStore.AddCategory(NewName, NewColor) IsNot Nothing Then
            Hint($"已创建分类 {NewName.Trim()}", HintType.Green)
            RefreshUI()
        Else
            Hint("创建分类失败，请查看日志", HintType.Red)
        End If
    End Sub

    Private Sub RenameCategory(Category As ModCategoryStore.ModCategoryInfo)
        Dim NewName = MyMsgBoxInput("重命名分类", "输入新的分类名称。", Category.Name, HintText:="分类名称")
        If String.IsNullOrWhiteSpace(NewName) OrElse NewName.Trim() = Category.Name Then Return
        If ModStore.UpdateCategory(Category.Id, Name:=NewName.Trim()) Then
            Hint("已重命名分类", HintType.Green)
            RefreshUI()
        Else
            Hint("重命名分类失败，请查看日志", HintType.Red)
        End If
    End Sub

    Private Sub ChangeCategoryColor(Category As ModCategoryStore.ModCategoryInfo)
        Dim NewColor = ChooseCategoryColor(Category.Color)
        If NewColor Is Nothing Then Return
        If ModStore.UpdateCategory(Category.Id, Color:=NewColor) Then
            Hint("已修改分类颜色", HintType.Green)
            RefreshUI()
        Else
            Hint("修改分类颜色失败，请查看日志", HintType.Red)
        End If
    End Sub

    Private Sub DeleteCategory(Category As ModCategoryStore.ModCategoryInfo)
        If MyMsgBox($"删除分类「{Category.Name}」？{vbCrLf}{vbCrLf}分类里的 Mod 会回到未分类，不会删除任何文件。",
                    "删除分类", "删除", "取消", IsWarn:=True) <> 1 Then Return
        If ModStore.RemoveCategory(Category.Id) Then
            Hint("已删除分类", HintType.Green)
            RefreshUI()
        Else
            Hint("删除分类失败，请查看日志", HintType.Red)
        End If
    End Sub

    Private Sub MoveModToCategory(Item As MyLocalModItem, CategoryId As String)
        If ModStore Is Nothing OrElse Item Is Nothing Then Return
        If ModStore.SetModCategory(Item.Entry.EnabledName, CategoryId) Then
            RefreshUI()
        Else
            Hint("移动分类失败，请查看日志", HintType.Red)
        End If
    End Sub

    Private Sub ModItem_RightClick(sender As Object, e As MouseButtonEventArgs)
        Dim Item = TryCast(sender, MyLocalModItem)
        If Item Is Nothing OrElse ModStore Is Nothing Then Return
        e.Handled = True
        Dim Menu As New ContextMenu With {
            .PlacementTarget = Item,
            .Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
            .MinWidth = 185
        }
        ApplyModMenuStyle(Menu)
        Dim BtnInfo As New MyMenuItem With {.Header = "详情", .Icon = IconInfo}
        AddHandler BtnInfo.Click, Sub(s As Object, args As RoutedEventArgs) Info_Click(Item, EventArgs.Empty)
        Menu.Items.Add(BtnInfo)
        Dim Meta = ModStore.GetMeta(Item.Entry.EnabledName)
        Dim IsFirstMove As Boolean = True
        For Each Category As ModCategoryStore.ModCategoryInfo In ModStore.Categories.OrderBy(Function(c) c.Order)
            Dim TargetCategory = Category
            Dim BtnCategory As New MyMenuItem With {
                .Header = $"移到：{Category.Name}",
                .Icon = IconFolder,
                .Margin = New Thickness(0, If(IsFirstMove, 4, 0), 0, 0),
                .IsCheckable = True,
                .IsChecked = Meta IsNot Nothing AndAlso Meta.Category = Category.Id
            }
            IsFirstMove = False
            AddHandler BtnCategory.Click, Sub(s As Object, args As RoutedEventArgs) MoveModToCategory(Item, TargetCategory.Id)
            Menu.Items.Add(BtnCategory)
        Next
        Dim BtnUncategorized As New MyMenuItem With {
            .Header = "移到：未分类",
            .Icon = If(Meta Is Nothing OrElse String.IsNullOrEmpty(Meta.Category), IconCheck, IconMinus),
            .Margin = New Thickness(0, If(IsFirstMove, 4, 0), 0, 0),
            .IsCheckable = True,
            .IsChecked = Meta Is Nothing OrElse String.IsNullOrEmpty(Meta.Category)
        }
        AddHandler BtnUncategorized.Click, Sub(s As Object, args As RoutedEventArgs) MoveModToCategory(Item, "")
        Menu.Items.Add(BtnUncategorized)
        Item.ContextMenu = Menu
        Menu.IsOpen = True
    End Sub

    Private ReadOnly Property AutoTombstoneEnabled As Boolean
        Get
            Return Settings.Get(Of Boolean)("ModCategoryAutoTombstone")
        End Get
    End Property

    Private Sub ToggleAutoTombstone()
        Dim NewValue As Boolean = Not AutoTombstoneEnabled
        Settings.Set("ModCategoryAutoTombstone", NewValue)
        If NewValue AndAlso ModStore IsNot Nothing Then
            '立即按当前列表扫一遍，不必等下次重载。
            ModStore.Sync(LocalResourceLoader.Output)
        End If
        Hint(If(NewValue, "已开启：手动删除或改名的原版 Mod 会记为墓碑", "已关闭：手动删除不再新增墓碑"))
        RefreshUI()
    End Sub

    Private Sub RebuildModBaseline()
        If ModStore Is Nothing Then Return
        Dim Result = MyMsgBox($"重建基线会把当前所有 Mod 记为原版，之后新增的才记为新增。{vbCrLf}已有墓碑会保留。{vbCrLf}{vbCrLf}是否继续？",
                              "重建 Mod 基线", "重建", "取消", IsWarn:=True)
        If Result <> 1 Then Return
        If ModStore.RebuildBaseline(LocalResourceLoader.Output) Then
            Hint("已重建 Mod 基线", HintType.Green)
            RefreshUI()
        Else
            Hint("重建基线失败，请查看日志", HintType.Red)
        End If
    End Sub

    ''' <summary>
    ''' 彻底删除一条墓碑记录（需要二次确认）。
    ''' </summary>
    Private Sub TombstoneRemoveRequested(sender As MyModTombstoneItem, e As EventArgs)
        If ModStore Is Nothing Then Return
        If MyMsgBox($"确定要彻底删除 {sender.FileName} 的删除记录吗？{vbCrLf}{vbCrLf}该操作无法撤销，但不会影响 mods 文件夹中的任何文件。",
                    "彻底删除记录", "彻底删除", "取消", IsWarn:=True) <> 1 Then Return
        If ModStore.RemoveTombstone(sender.FileName) Then
            Hint($"已彻底删除 {sender.FileName} 的记录", HintType.Green)
            RefreshUI()
        Else
            Hint("删除记录失败，请查看日志", HintType.Red)
        End If
    End Sub

    ''' <summary>
    ''' 刷新顶栏和底栏显示。
    ''' </summary>
    Public Sub RefreshBars()

        '-----------------
        ' 顶部栏
        '-----------------

        '计数
        Dim AnyCount As Integer = 0
        Dim EnabledCount As Integer = 0
        Dim UpdateCount As Integer = 0
        Dim PackCount As Integer = 0
        Dim UserCount As Integer = 0
        For Each ModItem In If(IsSearching, SearchResult, If(LocalResourceLoader.Output, New List(Of LocalResourceFile)))
            AnyCount += 1
            If ModItem.HasUpdate Then UpdateCount += 1
            If ModItem.IsEnabled Then EnabledCount += 1
            Select Case If(ModStore?.GetOrigin(ModItem.EnabledName), "")
                Case ModCategoryStore.OriginPack
                    PackCount += 1
                Case ModCategoryStore.OriginUser
                    UserCount += 1
            End Select
        Next
        Dim DisabledCount As Integer = AnyCount - EnabledCount
        '显示
        BtnFilterAll.Text = If(IsSearching, "搜索结果", "全部") & $" ({AnyCount})"
        BtnFilterPack.Text = $"原版 ({PackCount})"
        BtnFilterPack.Visibility = If(Filter = FilterType.Pack OrElse PackCount > 0, Visibility.Visible, Visibility.Collapsed)
        BtnFilterUser.Text = $"新增 ({UserCount})"
        BtnFilterUser.Visibility = If(Filter = FilterType.User OrElse UserCount > 0, Visibility.Visible, Visibility.Collapsed)
        BtnFilterCanUpdate.Text = $"可更新 ({UpdateCount})"
        BtnFilterCanUpdate.Visibility = If(Filter = FilterType.CanUpdate OrElse UpdateCount > 0, Visibility.Visible, Visibility.Collapsed)
        BtnFilterEnabled.Text = $"启用 ({EnabledCount})"
        BtnFilterEnabled.Visibility = If(Filter = FilterType.Enabled OrElse (EnabledCount > 0 AndAlso EnabledCount < AnyCount), Visibility.Visible, Visibility.Collapsed)
        BtnFilterDisabled.Text = $"禁用 ({DisabledCount})"
        BtnFilterDisabled.Visibility = If(Filter = FilterType.Disabled OrElse DisabledCount > 0, Visibility.Visible, Visibility.Collapsed)

        '-----------------
        ' 底部栏
        '-----------------

        '计数
        Dim NewCount As Integer = SelectedMods.Count
        Dim Selected = NewCount > 0
        If Selected Then LabSelect.Text = $"已选择 {NewCount} 个文件" '取消所有选择时不更新数字
        '按钮可用性
        If Selected Then
            Dim HasUpdate As Boolean = False
            Dim HasEnabled As Boolean = False
            Dim HasDisabled As Boolean = False
            For Each ModEntity In LocalResourceLoader.Output
                If Not SelectedMods.Contains(ModEntity.EnabledName) Then Continue For
                If ModEntity.HasUpdate Then HasUpdate = True
                If ModEntity.IsEnabled Then HasEnabled = True
                If Not ModEntity.IsEnabled Then HasDisabled = True
            Next
            BtnSelectDisable.IsEnabled = HasEnabled
            BtnSelectEnable.IsEnabled = HasDisabled
            BtnSelectUpdate.IsEnabled = HasUpdate
        End If
        '更新显示状态
        If AniControlEnabled = 0 Then
            PanListBack.Margin = New Thickness(0, 0, 0, If(Selected, 95, 15))
            If Selected Then
                '仅在数量增加时播放出现/跳跃动画
                If BottomBarShownCount >= NewCount Then
                    BottomBarShownCount = NewCount
                    Return
                Else
                    BottomBarShownCount = NewCount
                End If
                '出现/跳跃动画
                CardSelect.Visibility = Visibility.Visible
                AniStart({
                    AaOpacity(CardSelect, 1 - CardSelect.Opacity, 60),
                    AaTranslateY(CardSelect, -27 - TransSelect.Y, 120, Ease:=New AniEaseOutFluent(AniEasePower.Weak)),
                    AaTranslateY(CardSelect, 3, 150, 120, Ease:=New AniEaseInoutFluent(AniEasePower.Weak)),
                    AaTranslateY(CardSelect, -1, 90, 270, Ease:=New AniEaseInoutFluent(AniEasePower.Weak))
                }, "Mod Sidebar")
            Else
                '不重复播放隐藏动画
                If BottomBarShownCount = 0 Then Return
                BottomBarShownCount = 0
                '隐藏动画
                AniStart({
                    AaOpacity(CardSelect, -CardSelect.Opacity, 90),
                    AaTranslateY(CardSelect, -10 - TransSelect.Y, 90, Ease:=New AniEaseInFluent(AniEasePower.Weak)),
                    AaCode(Sub() CardSelect.Visibility = Visibility.Collapsed, After:=True)
                }, "Mod Sidebar")
            End If
        Else
            AniStop("Mod Sidebar")
            BottomBarShownCount = NewCount
            If Selected Then
                CardSelect.Visibility = Visibility.Visible
                CardSelect.Opacity = 1
                TransSelect.Y = -25
            Else
                CardSelect.Visibility = Visibility.Collapsed
                CardSelect.Opacity = 0
                TransSelect.Y = -10
            End If
        End If
    End Sub
    Private BottomBarShownCount As Integer = 0

#End Region

#Region "管理"

    ''' <summary>
    ''' 打开 Mods 文件夹。
    ''' </summary>
    Private Sub BtnManageOpen_Click(sender As Object, e As EventArgs) Handles BtnManageOpen.Click, BtnHintOpen.Click
        Try
            DirectoryUtils.Create(PageInstanceLeft.Instance.PathIndie & "mods\")
            OpenExplorer(PageInstanceLeft.Instance.PathIndie & "mods\")
        Catch ex As Exception
            Logger.Error(ex, "打开 Mods 文件夹失败", LogBehavior.Alert)
        End Try
    End Sub

    ''' <summary>
    ''' 全选。
    ''' </summary>
    Private Sub BtnManageSelectAll_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnManageSelectAll.Click
        ChangeAllSelected(VisibleModKeys.Count > 0 AndAlso SelectedMods.Count < VisibleModKeys.Count)
    End Sub

    Private Sub BtnManageCategory_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnManageCategory.Click
        CreateCategory()
    End Sub

    ''' <summary>
    ''' 安装 Mod。
    ''' </summary>
    Private Sub BtnManageInstall_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnManageInstall.Click, BtnHintInstall.Click
        Dim FileList = Dialogs.SelectFile("选择要安装的 Mod", True, filter:={({"jar", "litemod", "disabled", "old"}, "Mod 文件")})
        If Not FileList.Any Then Return
        InstallMods(FileList)
    End Sub
    ''' <summary>
    ''' 尝试安装 Mod。
    ''' 返回输入的文件是否为一个 Mod 文件，仅用于判断拖拽行为。
    ''' </summary>
    Public Shared Function InstallMods(FilePathList As IEnumerable(Of String)) As Boolean
        Dim Extension As String = PathUtils.GetExtension(FilePathList.First)
        '检查文件扩展名
        If Not {"jar", "litemod", "disabled", "old"}.Any(Function(t) t = Extension) Then Return False
        Logger.Info("文件为 jar/litemod 格式，尝试作为 Mod 安装")
        '检查回收站：回收站中的文件有错误的文件名
        If FilePathList.First.Contains(":\$RECYCLE.BIN\") Then
            Hint("请先将文件从回收站还原，再尝试安装！", HintType.Red)
            Return True
        End If
        '获取并检查目标版本
        Dim Instance As McInstance = McInstanceSelected
        If FrmMain.PageCurrent = FormMain.PageType.InstanceSetup Then Instance = PageInstanceLeft.Instance
        If FrmMain.PageCurrent = FormMain.PageType.InstanceSelect OrElse Instance Is Nothing OrElse Not Instance.Modable Then
            '正在选择版本，或当前版本不能安装 Mod
            Hint("若要安装 Mod，请先选择一个可以安装 Mod 的版本！")
        ElseIf Not (FrmMain.PageCurrent = FormMain.PageType.InstanceSetup AndAlso FrmMain.PageCurrentSub = FormMain.PageSubType.InstanceMod) Then
            '未处于 Mod 管理页面
            If MyMsgBox($"是否要将这{If(FilePathList.IsSingle, "个", "些")}文件作为 Mod 安装到 {Instance.Name}？", "Mod 安装确认", "确定", "取消") = 1 Then GoTo Install
        Else
            '处于 Mod 管理页面
Install:
            Try
                For Each ModFile In FilePathList
                    Dim NewFileName = (New LocalResourceFile(ModFile)).EnabledName
                    If Not NewFileName.Contains(".") Then NewFileName += ".jar" '#4227
                    NewFileName = Instance.PathIndie & "mods\" & NewFileName
                    If PathUtils.IsSame(ModFile, NewFileName) Then Continue For '防止安装相同文件导致文件被删除
                    FileUtils.Delete(NewFileName, True)
                    FileUtils.Copy(ModFile, NewFileName)
                Next
                If FilePathList.IsSingle Then
                    Hint($"已安装 {(New LocalResourceFile(FilePathList.First)).EnabledName}！", HintType.Green)
                Else
                    Hint($"已安装 {FilePathList.Count} 个 Mod！", HintType.Green)
                End If
                '刷新列表
                If FrmMain.PageCurrent = FormMain.PageType.InstanceSetup AndAlso FrmMain.PageCurrentSub = FormMain.PageSubType.InstanceMod Then
                    LoaderFolderRun(LocalResourceLoader, Instance.PathIndie & "mods\", LoaderFolderRunType.ForceRun)
                End If
            Catch ex As Exception
                Logger.Error(ex, "复制 Mod 文件失败", LogBehavior.Alert)
            End Try
        End If
        Return True
    End Function

    ''' <summary>
    ''' 下载 Mod。
    ''' </summary>
    Private Sub BtnManageDownload_Click(sender As Object, e As MouseButtonEventArgs) Handles BtnManageDownload.Click, BtnHintDownload.Click
        '预设置当前版本和搜索框内容
        PageResource.TargetInstance = PageInstanceLeft.Instance
        PageResource.TargetName = SearchBox.Text
        FrmMain.PageChange(FormMain.PageType.Download, FormMain.PageSubType.DownloadMod)
    End Sub

#End Region

#Region "选择"

    '选择的 Mod 的路径（不含 .disabled 和 .old）
    Public SelectedMods As New List(Of String)

    '单项切换选择状态
    Public Sub CheckChanged(sender As MyLocalModItem, e As RouteEventArgs)
        If AniControlEnabled <> 0 Then Return
        '更新选择了的内容
        Dim SelectedKey As String = sender.Entry.EnabledName
        If sender.Checked Then
            If Not SelectedMods.Contains(SelectedKey) Then SelectedMods.Add(SelectedKey)
        Else
            SelectedMods.Remove(SelectedKey)
        End If
        RefreshBars()
    End Sub

    '切换所有项的选择状态
    Private Sub ChangeAllSelected(Value As Boolean)
        AniControlEnabled += 1
        SelectedMods.Clear()
        For Each Item As MyLocalModItem In ModItems.Values
            '使用当前筛选结果判断，而不是 PanList：折叠的分组不会把条目加入 PanList。
            Dim ShouldSelected As Boolean = Value AndAlso VisibleModKeys.Contains(Item.Entry.EnabledName)
            Item.Checked = ShouldSelected
            If ShouldSelected Then SelectedMods.Add(Item.Entry.EnabledName)
        Next
        AniControlEnabled -= 1
        RefreshBars()
    End Sub
    Private Sub UnselectedAllWithAnimation() Handles Load.StateChanged, Me.PageExit
        Dim CacheAniControlEnabled = AniControlEnabled
        AniControlEnabled = 0
        ChangeAllSelected(False)
        AniControlEnabled += CacheAniControlEnabled
    End Sub
    Private Sub FrmMain_KeyDown(sender As Object, e As KeyEventArgs) '监听自己的事件的话进入页面后不点击右侧控件就没办法监听到事件 (#4311)
        If FrmMain.PageRight IsNot Me Then Return
        If My.Computer.Keyboard.CtrlKeyDown AndAlso e.Key = Key.A Then ChangeAllSelected(True)
    End Sub
    Private Sub SearchBox_PreviewKeyDown(sender As Object, e As KeyEventArgs) Handles SearchBox.PreviewKeyDown
        'Ctrl + A 会被搜索框捕获，导致无法全选，所以在按下 Ctrl + A 时转移焦点以便捕获
        If SearchBox.Text.Any Then Return
        If My.Computer.Keyboard.CtrlKeyDown AndAlso e.Key = Key.A Then PanBack.Focus()
    End Sub

#End Region

#Region "筛选"

    Private _Filter As FilterType = FilterType.All
    Public Property Filter As FilterType
        Get
            Return _Filter
        End Get
        Set(value As FilterType)
            If _Filter = value Then Return
            _Filter = value
            Select Case value
                Case FilterType.All
                    BtnFilterAll.Checked = True
                Case FilterType.Enabled
                    BtnFilterEnabled.Checked = True
                Case FilterType.Disabled
                    BtnFilterDisabled.Checked = True
                Case FilterType.Pack
                    BtnFilterPack.Checked = True
                Case FilterType.User
                    BtnFilterUser.Checked = True
                Case Else
                    BtnFilterCanUpdate.Checked = True
            End Select
            RefreshUI()
        End Set
    End Property
    Public Enum FilterType As Integer
        All = 0
        Enabled = 1
        Disabled = 2
        CanUpdate = 3
        Pack = 4
        User = 5
    End Enum

    ''' <summary>
    ''' 检查该 Mod 项是否符合当前筛选的类别。
    ''' </summary>
    Private Function CanPassFilter(CheckingMod As LocalResourceFile) As Boolean
        Select Case Filter
            Case FilterType.All
                Return True
            Case FilterType.Enabled
                Return CheckingMod.IsEnabled
            Case FilterType.Disabled
                Return Not CheckingMod.IsEnabled
            Case FilterType.CanUpdate
                Return CheckingMod.HasUpdate
            Case FilterType.Pack
                Return ModStore IsNot Nothing AndAlso ModStore.GetOrigin(CheckingMod.EnabledName) = ModCategoryStore.OriginPack
            Case FilterType.User
                Return ModStore IsNot Nothing AndAlso ModStore.GetOrigin(CheckingMod.EnabledName) = ModCategoryStore.OriginUser
            Case Else
                Return False
        End Select
    End Function

    '点击筛选项触发的改变
    Private Sub ChangeFilter(sender As MyRadioButton, raiseByMouse As Boolean) Handles BtnFilterAll.Check, BtnFilterCanUpdate.Check, BtnFilterDisabled.Check, BtnFilterEnabled.Check, BtnFilterPack.Check, BtnFilterUser.Check
        Filter = sender.Tag
        RefreshUI()
    End Sub

#End Region

#Region "下边栏"

    '启用 / 禁用
    Private Sub BtnSelectED_Click(sender As MyIconTextButton, e As RouteEventArgs) Handles BtnSelectEnable.Click, BtnSelectDisable.Click
        EDMods(LocalResourceLoader.Output.Where(Function(m) SelectedMods.Contains(m.EnabledName)),
               Not sender.Equals(BtnSelectDisable))
        ChangeAllSelected(False)
    End Sub
    Private Sub EDMods(ModList As IEnumerable(Of LocalResourceFile), IsEnable As Boolean)
        Dim IsSuccessful As Boolean = True
        For Each ModE In ModList.ToList
            Dim ModEntity = ModE '仅用于去除迭代变量无法修改的限制
            Dim NewPath As String = Nothing
            If ModEntity.IsEnabled AndAlso Not IsEnable Then
                '禁用
                NewPath = PathUtils.RemoveExtendedPrefix(ModEntity.File.FullName) & If(FileUtils.Exists(ModEntity.File.FullName & ".old"), ".old", ".disabled")
            ElseIf Not ModEntity.IsEnabled AndAlso IsEnable Then
                '启用
                NewPath = ModEntity.EnabledFullName
            Else
                Continue For
            End If
            '重命名
            Try
                If FileUtils.Exists(NewPath) Then
                    If FileUtils.Exists(ModEntity.File.FullName) Then
                        '同时存在两个名称的 Mod
                        If CryptographyUtils.ComputeFileHash(ModEntity.File.FullName) <> CryptographyUtils.ComputeFileHash(NewPath) Then
                            MyMsgBox($"目前同时存在启用和禁用的两个 Mod 文件：{vbCrLf} - {PathUtils.GetLastPart(NewPath)}{vbCrLf} - {ModEntity.File.Name}{vbCrLf}{vbCrLf}注意，这两个文件的内容并不相同。{vbCrLf}在手动删除或重命名其中一个文件后，才能继续操作。", "存在文件冲突")
                            Continue For
                        End If
                    Else
                        '已经重命名过了
                        Logger.Warn("Mod 的状态已被切换")
                        Continue For
                    End If
                End If
                FileUtils.Move(ModEntity.File.FullName, NewPath)
            Catch ex As FileNotFoundException
                Logger.Error(ex, $"未找到需要重命名的 Mod（{If(ModEntity.File.FullName, "null")}）")
                ReloadModList(True)
                Return
            Catch ex As Exception
                Logger.Warn(ex, $"重命名 Mod 失败（{If(ModEntity.File.FullName, "null")}）")
                IsSuccessful = False
            End Try
            '更改 Loader 中的列表
            Dim NewModEntity As New LocalResourceFile(NewPath)
            NewModEntity.FromJson(ModEntity.ToJson)
            If LocalResourceLoader.Output.Contains(ModEntity) Then
                Dim IndexOfLoader As Integer = LocalResourceLoader.Output.IndexOf(ModEntity)
                LocalResourceLoader.Output.RemoveAt(IndexOfLoader)
                LocalResourceLoader.Output.Insert(IndexOfLoader, NewModEntity)
            End If
            If SearchResult IsNot Nothing AndAlso SearchResult.Contains(ModEntity) Then '#4862
                Dim IndexOfResult As Integer = SearchResult.IndexOf(ModEntity)
                SearchResult.Remove(ModEntity)
                SearchResult.Insert(IndexOfResult, NewModEntity)
            End If
            '更改 UI 中的列表
            Dim NewItem As MyLocalModItem = McModListItem(NewModEntity)
            ModItems(ModEntity.EnabledName) = NewItem
            Dim IndexOfUi As Integer = PanList.Children.IndexOf(PanList.Children.OfType(Of MyLocalModItem).FirstOrDefault(Function(i) i.Entry Is ModEntity))
            If IndexOfUi = -1 Then Continue For '因为未知原因 Mod 的状态已经切换完了
            PanList.Children.RemoveAt(IndexOfUi)
            PanList.Children.Insert(IndexOfUi, NewItem)
            NewItem.UpdateLayout() '#7861
        Next
        If IsSuccessful Then
            RefreshBars()
        Else
            Hint("由于文件被占用，Mod 的状态切换失败，请尝试关闭正在运行的游戏后再试！", HintType.Red)
            ReloadModList(True)
        End If
        LoaderRun(LoaderFolderRunType.UpdateOnly)
    End Sub

    '更新
    Private Sub BtnSelectUpdate_Click() Handles BtnSelectUpdate.Click
        Dim UpdateList As List(Of LocalResourceFile) = LocalResourceLoader.Output.Where(Function(m) SelectedMods.Contains(m.EnabledName) AndAlso m.HasUpdate).ToList()
        If Not UpdateList.Any() Then Return
        UpdateMods(UpdateList)
        ChangeAllSelected(False)
    End Sub
    ''' <summary>
    ''' 记录正在进行 Mod 更新的 mods 文件夹路径。
    ''' </summary>
    Public Shared UpdatingInstanceModFolders As New List(Of String)
    Public Sub UpdateMods(ModList As IEnumerable(Of LocalResourceFile))
        '更新前警告
        If Not Settings.Get(Of Boolean)("HintUpdateMod") OrElse ModList.Count >= 15 Then
            If MyMsgBox($"新版本 Mod 可能不兼容旧存档或者其他 Mod，这可能导致游戏崩溃，甚至永久损坏存档！{vbCrLf}如果你在游玩整合包，请千万不要自行更新 Mod！{vbCrLf}{vbCrLf}在更新前，请先备份存档，并检查 Mod 的更新日志。{vbCrLf}如果更新后出现问题，你也可以在回收站找回更新前的 Mod。", "Mod 更新警告", "我已了解风险，继续更新", "取消", IsWarn:=True) = 1 Then
                Settings.Set("HintUpdateMod", True)
            Else
                Return
            End If
        End If
        Try
            '构造下载信息
            ModList = ModList.ToList() '防止刷新影响迭代器
            Dim FileList As New List(Of NetFile)
            Dim FileCopyList As New Dictionary(Of String, String)
            For Each Entry As LocalResourceFile In ModList
                Dim File As ResourceVersion = Entry.UpdateFile
                If Not File.DownloadAvailable Then Continue For
                '确认更新后的文件名
                Dim CurrentReplaceName = PathUtils.GetFileNameWithoutExtension(Entry.ProjectVersion.FileName)
                Dim NewestReplaceName = PathUtils.GetFileNameWithoutExtension(Entry.UpdateFile.FileName)
                Dim CurrentSegs = CurrentReplaceName.Split("-"c).ToList()
                Dim NewestSegs = NewestReplaceName.Split("-"c).ToList()
                Dim Shortened As Boolean = False
                Do While True '移除前导相同部分（不能移除所有相同项，这会导致例如 1.2-forge-2 和 1.3-forge-3 中间的 forge 被去掉，导致尝试替换 1.2-2）
                    If Not CurrentSegs.Any() OrElse Not NewestSegs.Any() Then Exit Do
                    If CurrentSegs.First <> NewestSegs.First Then Exit Do
                    CurrentSegs.RemoveAt(0)
                    NewestSegs.RemoveAt(0)
                    Shortened = True
                Loop
                Do While True '移除后导相同部分
                    If Not CurrentSegs.Any() OrElse Not NewestSegs.Any() Then Exit Do
                    If CurrentSegs.Last <> NewestSegs.Last Then Exit Do
                    CurrentSegs.RemoveAt(CurrentSegs.Count - 1)
                    NewestSegs.RemoveAt(NewestSegs.Count - 1)
                    Shortened = True
                Loop
                If Shortened AndAlso CurrentSegs.Any() AndAlso NewestSegs.Any() Then
                    CurrentReplaceName = CurrentSegs.Join("-")
                    NewestReplaceName = NewestSegs.Join("-")
                End If
                '添加到下载列表
                Dim TempAddress As String = PathTemp & "mods\" & Entry.File.Name.Replace(CurrentReplaceName, NewestReplaceName) '需要下载到 mods 文件夹，以便重复文件检查时识别
                Dim RealAddress As String = Path.Combine(PathUtils.RemoveLastPart(Entry.File.FullName), Entry.File.Name.Replace(CurrentReplaceName, NewestReplaceName))
                FileList.Add(File.ToNetFile(TempAddress, ResourceVersion.DownloadReason.Update, PageInstanceLeft.Instance.Version.VanillaName, PageInstanceLeft.Instance.Version.ModLoaders))
                FileCopyList(TempAddress) = RealAddress
            Next
            '构造加载器
            Dim InstallLoaders As New List(Of LoaderBase)
            Dim FinishedFileNames As New List(Of String)
            InstallLoaders.Add(New LoaderDownload("下载新版 Mod 文件", FileList) With {.ProgressWeight = ModList.Count * 1.5}) '每个 Mod 需要 1.5s
            InstallLoaders.Add(New LoaderTask(Of Integer, Integer)("替换旧版 Mod 文件",
            Sub()
                Try
                    For Each Entry As LocalResourceFile In ModList
                        If FileUtils.Exists(Entry.File.FullName) Then
                            FileUtils.Delete(Entry.File.FullName, True)
                        Else
                            Logger.Warn($"未找到更新前的 Mod 文件，跳过对它的删除：{Entry.File.FullName}")
                        End If
                    Next
                    For Each Entry As KeyValuePair(Of String, String) In FileCopyList
                        If DirectoryUtils.Exists(PathUtils.RemoveLastPart(Entry.Value)) Then
                            FileUtils.Move(Entry.Key, Entry.Value)
                            FinishedFileNames.Add(PathUtils.GetLastPart(Entry.Value))
                        Else
                            Logger.Warn($"更新后的目标文件夹已被删除：{Entry.Value}")
                        End If
                    Next
                Catch ex As OperationCanceledException
                    Logger.Warn(ex, "替换旧版 Mod 文件时被主动取消")
                End Try
            End Sub))
            '结束处理
            Dim Loader As New LoaderCombo(Of IEnumerable(Of LocalResourceFile))("Mod 更新：" & PageInstanceLeft.Instance.Name, InstallLoaders)
            Dim PathMods As String = PageInstanceLeft.Instance.PathIndie & "mods\"
            Loader.OnStateChanged =
            Sub()
                '结果提示
                Select Case Loader.State
                    Case LoadState.Finished
                        Select Case FinishedFileNames.Count
                            Case 0 '一般是由于 Mod 文件被占用，然后玩家主动取消
                                Logger.Info($"没有 Mod 被成功更新")
                            Case 1
                                Hint($"已成功更新 {FinishedFileNames.Single}！", HintType.Green)
                            Case Else
                                Hint($"已成功更新 {FinishedFileNames.Count} 个 Mod！", HintType.Green)
                        End Select
                    Case LoadState.Failed
                        Hint("Mod 更新失败：" & Loader.Error.GetDisplay(False), HintType.Red)
                    Case LoadState.Canceled
                        Hint("Mod 更新已中止！", HintType.Blue)
                    Case Else
                        Return
                End Select
                Logger.Info($"已从正在进行 Mod 更新的文件夹列表移除：{PathMods}")
                UpdatingInstanceModFolders.Remove(PathMods)
                '清理缓存
                RunInNewThread(
                Sub()
                    Try
                        For Each TempFile In FileCopyList.Keys
                            FileUtils.Delete(TempFile)
                        Next
                    Catch ex As Exception
                        Logger.Warn(ex, "清理 Mod 更新缓存失败")
                    End Try
                End Sub, "Clean Mod Update Cache", ThreadPriority.BelowNormal)
            End Sub
            '启动加载器
            Logger.Info($"开始更新 {ModList.Count} 个 Mod：{ModList.Select(Function(m) m.File.Name).Join("，")}")
            UpdatingInstanceModFolders.Add(PathMods)
            Loader.Start()
            LoaderTaskbarAdd(Loader)
            FrmMain.BtnExtraDownload.ShowRefresh()
            FrmMain.BtnExtraDownload.Ribble()
            ReloadModList(True)
        Catch ex As Exception
            Logger.Warn(ex, "初始化 Mod 更新失败")
        End Try
    End Sub

    '删除
    Private Sub BtnSelectDelete_Click() Handles BtnSelectDelete.Click
        DeleteMods(LocalResourceLoader.Output.Where(Function(m) SelectedMods.Contains(m.EnabledName)))
        ChangeAllSelected(False)
    End Sub
    Private Sub DeleteMods(ModsToDelete As IEnumerable(Of LocalResourceFile))
        Try
            Dim IsSuccessful As Boolean = True
            Dim IsShiftPressed As Boolean = My.Computer.Keyboard.ShiftKeyDown
            Dim DeleteTargets = ModsToDelete.ToList()
            Dim FailedKeys As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            '确认需要删除的文件
            Dim ModList = DeleteTargets.SelectMany(
            Function(Target As LocalResourceFile)
                If Target.IsEnabled Then
                    Return {Target.File.FullName, Target.File.FullName & If(FileUtils.Exists(Target.File.FullName & ".old"), ".old", ".disabled")}
                Else
                    Return {Target.File.FullName, Target.EnabledFullName}
                End If
            End Function).Distinct.Where(Function(m) FileUtils.Exists(m)).Select(Function(m) New LocalResourceFile(m)).ToList()
            '实际删除文件
            For Each ModEntity In ModList
                '删除
                Try
                    FileUtils.Delete(ModEntity.File.FullName, Not IsShiftPressed)
                Catch ex As OperationCanceledException
                    Logger.Warn(ex, "删除 Mod 被主动取消")
                    ReloadModList(True)
                    Return
                Catch ex As Exception
                    Logger.Error(ex, $"删除 Mod 失败（{ModEntity.File.FullName}）", LogBehavior.Alert)
                    IsSuccessful = False
                    FailedKeys.Add(ModEntity.EnabledName)
                End Try
                '取消选中
                SelectedMods.Remove(ModEntity.EnabledName)
                '更改 Loader 和 UI 中的列表
                LocalResourceLoader.Output.Remove(ModEntity)
                SearchResult?.Remove(ModEntity)
                ModItems.Remove(ModEntity.EnabledName)
                Dim IndexOfUi As Integer = PanList.Children.IndexOf(PanList.Children.OfType(Of MyLocalModItem).FirstOrDefault(Function(i) i.Entry.Equals(ModEntity)))
                If IndexOfUi >= 0 Then PanList.Children.RemoveAt(IndexOfUi)
            Next
            '删除成功的整合包 Mod 保留墓碑；用户自己添加的 Mod 不产生墓碑。
            If ModStore IsNot Nothing Then
                Dim HasNewTombstone As Boolean = False
                For Each Target As LocalResourceFile In DeleteTargets
                    If Not FailedKeys.Contains(Target.EnabledName) AndAlso ModStore.MarkDeleted(Target.EnabledName, False) Then
                        HasNewTombstone = True
                    End If
                Next
                If HasNewTombstone Then ModStore.Save()
            End If
            RefreshBars()
            If Not IsSuccessful Then
                Hint("由于文件被占用，Mod 删除失败，请尝试关闭正在运行的游戏后再试！", HintType.Red)
                ReloadModList(True)
            ElseIf LocalResourceLoader.Output.Count = 0 Then
                ReloadModList(True) '删除了全部文件
            Else
                RefreshUI() '刷新分组计数，并显示刚生成的墓碑
            End If
            '显示结果提示
            If Not IsSuccessful Then Return
            If ModList.IsSingle Then
                Hint($"已删除 {ModList.Single.File.Name}！", HintType.Green)
            Else
                Hint($"已删除 {ModList.Count} 个文件！", HintType.Green)
            End If
        Catch ex As OperationCanceledException
            Logger.Warn(ex, "删除 Mod 被主动取消")
            ReloadModList(True)
        Catch ex As Exception
            Logger.Error(ex, "删除 Mod 出现未知错误")
            ReloadModList(True)
        End Try
        LoaderRun(LoaderFolderRunType.UpdateOnly)
    End Sub

    '取消选择
    Private Sub BtnSelectCancel_Click() Handles BtnSelectCancel.Click
        ChangeAllSelected(False)
    End Sub

#End Region

#Region "单个 Mod 项"

    '详情
    Public Sub Info_Click(sender As Object, e As EventArgs)
        Try

            Dim ModEntry As LocalResourceFile = CType(If(TypeOf sender Is MyIconButton, sender.Tag, sender), MyLocalModItem).Entry
            '加载失败信息
            If ModEntry.Project IsNot Nothing Then
                '跳转到 Mod 下载页面
                FrmMain.PageChange(New FormMain.PageStackData With {.Page = FormMain.PageType.ResourceDetail,
                    .Additional = {ModEntry.Project, New List(Of String), PageInstanceLeft.Instance.Version.VanillaName, PageInstanceLeft.Instance.Version.ModLoaders, ResourceTypes.Mod}})
            Else
                '获取信息
                Dim ContentLines As New List(Of String)
                If ModEntry.Description IsNot Nothing Then ContentLines.Add(ModEntry.Description & vbCrLf)
                ContentLines.Add("文件：" & ModEntry.File.Name & "（" & StringUtils.FormatByteSize(ModEntry.File.Length) & "）")
                If ModEntry.Version IsNot Nothing Then ContentLines.Add("版本：" & ModEntry.Version)
                Dim DebugInfo As New List(Of String)
                If DebugInfo.Any Then
                    ContentLines.Add("")
                    ContentLines.AddRange(DebugInfo)
                End If
                '获取用于搜索的 Mod 名称
                Dim ModOriginalName As String = ModEntry.Display.Replace(" ", "+")
                Dim ModSearchName As String = ModOriginalName.Substring(0, 1)
                For i = 1 To ModOriginalName.Count - 1
                    Dim IsLastLower As Boolean = ModOriginalName(i - 1).ToString.Lower.Equals(ModOriginalName(i - 1).ToString)
                    Dim IsCurrentLower As Boolean = ModOriginalName(i).ToString.Lower.Equals(ModOriginalName(i).ToString)
                    If IsLastLower AndAlso Not IsCurrentLower Then
                        '上一个字母为小写，这一个字母为大写
                        ModSearchName += "+"
                    End If
                    ModSearchName += ModOriginalName(i)
                Next
                ModSearchName = ModSearchName.Replace("++", "+").Replace("pti+Fine", "ptiFine")
                '百科搜索链接
                If MyMsgBox(ContentLines.Join(vbCrLf), ModEntry.Display, "百科搜索", "返回") = 1 Then
                    OpenWebsite("https://www.mcmod.cn/s?key=" & ModSearchName & "&site=all&filter=0")
                End If
            End If
        Catch ex As Exception
            Logger.Error(ex, "获取 Mod 详情失败")
        End Try
    End Sub
    '打开文件所在的位置
    Public Sub Open_Click(sender As MyIconButton, e As EventArgs)
        Try
            Dim ListItem As MyLocalModItem = sender.Tag
            OpenExplorer(ListItem.Entry.File.FullName)
        Catch ex As Exception
            Logger.Error(ex, "打开 Mod 文件位置失败")
        End Try
    End Sub
    '删除
    Public Sub Delete_Click(sender As MyIconButton, e As EventArgs)
        Dim ListItem As MyLocalModItem = sender.Tag
        DeleteMods({ListItem.Entry})
    End Sub
    '启用 / 禁用
    Public Sub ED_Click(sender As MyIconButton, e As EventArgs)
        Dim ListItem As MyLocalModItem = sender.Tag
        EDMods({ListItem.Entry}, Not ListItem.Entry.IsEnabled)
    End Sub

#End Region

#Region "搜索"

    Public ReadOnly Property IsSearching As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(SearchBox.Text)
        End Get
    End Property
    Private SearchResult As List(Of LocalResourceFile)
    Public Sub SearchRun() Handles SearchBox.TextChanged
        If IsSearching Then
            '构造请求
            Dim QueryList As New List(Of SearchEntry(Of LocalResourceFile))
            For Each Entry As LocalResourceFile In LocalResourceLoader.Output
                Dim SearchSources As New List(Of SearchSource)
                SearchSources.Add(New SearchSource(Entry.Display, 1))
                SearchSources.Add(New SearchSource(Entry.File.Name, 1))
                If Entry.Version IsNot Nothing Then
                    SearchSources.Add(New SearchSource(Entry.Version, 0.2))
                End If
                If Entry.Description IsNot Nothing AndAlso Entry.Description <> "" Then
                    SearchSources.Add(New SearchSource(Entry.Description, 0.4))
                End If
                If Entry.Project IsNot Nothing Then
                    If Entry.Project.RawName <> Entry.Display Then SearchSources.Add(New SearchSource(Entry.Project.RawName, 1))
                    If Entry.Project.TranslatedName <> Entry.Project.RawName Then SearchSources.Add(New SearchSource(Entry.Project.TranslatedName, 1))
                    If Entry.Project.Description <> Entry.Description Then SearchSources.Add(New SearchSource(Entry.Project.Description, 0.4))
                    SearchSources.Add(New SearchSource(String.Join("", Entry.Project.Tags), 0.2))
                End If
                QueryList.Add(New SearchEntry(Of LocalResourceFile) With {.Item = Entry, .SearchSource = SearchSources})
            Next
            '进行搜索
            SearchResult = Search(QueryList, SearchBox.Text, MaxBlurCount:=6, MinBlurSimilarity:=0.35).Select(Function(r) r.Item).ToList
        End If
        RefreshUI()
    End Sub

#End Region

End Class
