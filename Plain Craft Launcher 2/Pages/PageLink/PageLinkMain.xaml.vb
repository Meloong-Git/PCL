Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.Net.Sockets
Imports System.Text.RegularExpressions
Imports System.Security.Cryptography
Imports PCL

Public Class PageLinkMain
    Private Const NodeListUrl As String = "https://raw.githubusercontent.com/xiaobai-funnetwork/PCL2/main/link-nodes.json"
    Private Const CodeAlphabet As String = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"
    Private Const InvitePattern As String = "\AP[0-9A-F]{4}-[0-9A-HJKMNP-TV-Z]{5}-[0-9A-HJKMNP-TV-Z]{20}-03(000|FFF)\z"

    Private Sub ShowPeerNotice() Handles Me.Loaded
        LabLinkNode.Text = If(String.IsNullOrWhiteSpace(Settings.Get(Of String)("LinkCustomPeer")),
            "EasyTier 节点来自 GitHub 节点列表 · 可能中继游戏流量，可在「设置 → 联机」更换",
            "正在使用自定义 EasyTier 节点 · 请确保房主和成员使用相同节点")
    End Sub

    '===============================
    '  状态机与前端页面
    '===============================

#Region "状态管理"

    Public Enum LinkStates
        Waiting
        Loading
        Failed
        Finished
    End Enum
    Public Shared LinkState As LinkStates = LinkStates.Waiting

    ''' <summary>
    ''' 切换到指定的状态。
    ''' </summary>
    Private Sub ChangeState(NewState As LinkStates)
        If LinkState = NewState Then Return
        Dim OldState = LinkState
        LinkState = NewState
        Logger.Info($"主状态由 {OldState} 变更为 {NewState}")
        '触发状态切换
        RunInUi(
        Sub()
            Select Case NewState
                Case LinkStates.Waiting
                    SwitchToWaiting(OldState)
                Case LinkStates.Loading
                    SwitchToLoading(OldState)
                Case LinkStates.Failed
                    SwitchToFailed(OldState)
                Case LinkStates.Finished
                    SwitchToFinished(OldState)
            End Select
        End Sub)
    End Sub

    '让加载器的 成功/失败 事件触发状态切换
    Private Sub LoaderInit() Handles Me.Initialized
        PageLoaderInit(Load, PanLoad, PanContent, PanAlways, LinkLoader, AutoRun:=False)
        AddHandler LinkLoader.OnStateChangedUi,
        Sub(Loader As LoaderBase, NewState As LoadState, OldState As LoadState)
            Select Case NewState
                Case LoadState.Finished
                    ChangeState(LinkStates.Finished)
                Case LoadState.Failed
                    Telemetry("联机失败", "Exception", FilterUserName(Loader.Error.GetDisplay(True), "*"))
                    ChangeState(LinkStates.Failed)
            End Select
        End Sub
    End Sub

    '页面动画兼容
    Private Sub UpdatePanelVisibility() Handles Me.PageEnter
        FrmLinkMain.PanSelect.Visibility = If(LinkState = LinkStates.Waiting, Visibility.Visible, Visibility.Collapsed)
        FrmLinkMain.PanFinish.Visibility = If(LinkState = LinkStates.Finished, Visibility.Visible, Visibility.Collapsed)
    End Sub

#End Region

#Region "初始页面 (Waiting)"

    '由任意状态切换到 Waiting
    Private Sub SwitchToWaiting(OldState As LinkStates)
        '加载器与进程状态
        LinkLoader.Cancel()
        SyncLock LinkLoader.LockState
            LinkLoader.State = LoadState.Waiting
        End SyncLock
        ProcessStop()
        '页面切换
        If OldState <> LinkStates.Finished Then
            '从完成页面退出时，PageOnContentExit 结束会触发 PageEnter 事件，这会调用 UpdatePanelVisibility
            '如果在现在提前调用了，会丢失完成页面的退出动画
            UpdatePanelVisibility()
        End If
        PageOnContentExit()
    End Sub

    '===============================
    '  页面 UI
    '===============================

    '创建
    Private Sub Create_MouseLeftButtonUp() Handles PanSelectCreate.MouseLeftButtonUp
        '输入端口号
        Dim Port As String = MyMsgBoxInput("输入端口", $"在单人游戏的暂停菜单选择 {vbLQ}对局域网开放{vbRQ}，然后输入端口数字。{vbCrLf}请只向信任的朋友分享邀请码。",
            ValidateRules:=New Collection(Of Validate) From {New ValidateInteger(1024, 65535)},
            HintText:="端口号")
        If Port Is Nothing Then Return
        CreateRoom(Integer.Parse(Port, CultureInfo.InvariantCulture))
    End Sub

    Private Shared Function RandomCode(length As Integer) As String
        Dim bytes(length - 1) As Byte
        Using generator = RandomNumberGenerator.Create()
            generator.GetBytes(bytes)
        End Using
        Return New String(bytes.Select(Function(b) CodeAlphabet(b And 31)).ToArray())
    End Function

    Private Sub CreateRoom(port As Integer)
        If LinkState <> LinkStates.Waiting Then Return
        IsServerSide = True
        ServerPort = port
        NetworkName = $"P{port:X4}-{RandomCode(5)}"
        NetworkSecret = RandomCode(20)
        ChangeState(LinkStates.Loading)
    End Sub

    ''' <summary>读取 Fork 仓库中的共享节点。单条记录损坏时继续处理后面的记录。</summary>
    Private Function LoadCommunityPeers() As List(Of String)
        Dim result As New List(Of String)
        Try
            Dim raw = NetRequestByClientRetry(NodeListUrl, RequireJson:=True)
            Dim entries = raw.DeserializeJson(Of JArray)()
            For Each entry As JToken In entries
                Try
                    If entry.Type <> JTokenType.Object Then Continue For
                    Dim address = entry("address")?.ToString().Trim()
                    Dim name = entry("name")?.ToString().Trim()
                    Dim contributor = entry("contributor")?.ToString().Trim()
                    If String.IsNullOrWhiteSpace(address) OrElse String.IsNullOrWhiteSpace(name) OrElse String.IsNullOrWhiteSpace(contributor) Then Continue For
                    Dim endpoint As Uri = Nothing
                    If Not Uri.TryCreate(address, UriKind.Absolute, endpoint) OrElse endpoint.Port < 1 Then Continue For
                    If Not {"tcp", "udp", "quic", "ws", "wss"}.Contains(endpoint.Scheme.ToLowerInvariant()) Then Continue For
                    result.Add(address)
                Catch ex As Exception
                    Logger.Warn(ex, "跳过损坏的联机节点记录")
                End Try
            Next
        Catch ex As Exception
            Logger.Warn(ex, "读取 GitHub 联机节点列表失败")
        End Try
        Return result.Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList()
    End Function

    '加入
    Private Shared LastCode As String = Nothing
    ''' <summary>
    ''' 输入邀请码，切换到联机页并立即加入房间。
    ''' </summary>
    Public Shared Sub Join() Handles PanSelectJoin.MouseLeftButtonUp
        Dim Code As String = MyMsgBoxInput("输入邀请码", "输入房主发给你的邀请码。",
            HintText:=If(String.IsNullOrEmpty(LastCode), "", "使用上一次的邀请码"))
        If Not String.IsNullOrEmpty(LastCode) AndAlso Code IsNot Nothing AndAlso Code = "" Then Code = LastCode
        If Code Is Nothing Then Return
        Join(Code)
    End Sub
    Public Sub JoinInternal(Code As String)
        If Code Is Nothing Then Return
        '基础格式校验
        Dim ValidateResult = ValidateCodeFormat(Code)
        If ValidateResult IsNot Nothing Then
            Hint(ValidateResult, HintType.Red)
            Return
        End If
        Code = FixCodeFormat(Code)
        If LinkState <> LinkStates.Waiting Then Return
        IsServerSide = False
        ServerPort = Convert.ToInt32(Code.Substring(1, 4), 16)
        NetworkName = Code.Substring(0, 11)
        NetworkSecret = Code.Substring(12, 20)
        UsesCustomPeer = Code.EndsWith("000", StringComparison.Ordinal)
        LastCode = Code
        ChangeState(LinkStates.Loading)
    End Sub

    Public Shared Function ValidateCodeFormat(Code As String) As String
        If String.IsNullOrWhiteSpace(Code) Then Return "请输入邀请码。"
        Code = FixCodeFormat(Code)
        If Not Regex.IsMatch(Code, InvitePattern, RegexOptions.CultureInvariant) Then Return "请使用相同版本的 PCL BA 修改版，并粘贴完整邀请码。"
        If Convert.ToInt32(Code.Substring(1, 4), 16) < 1024 Then Return "邀请码中的游戏端口无效。"
        Return Nothing
    End Function

    Private Shared Function FixCodeFormat(Code As String) As String
        Dim match = Regex.Match(Code, "[【\[]([^】\]]+)[】\]]")
        Return If(match.Success, match.Groups(1).Value, Code).Trim().ToUpperInvariant().Replace("O", "0").Replace("I", "1")
    End Function

    '自动加入

    ''' <summary>
    ''' 切换到联机页并立即加入指定房间。
    ''' </summary>
    Public Shared Sub Join(Code As String)
        If LinkState <> LinkStates.Waiting Then
            Hint("你已经在联机房间中了！", HintType.Red)
        ElseIf FrmMain.PageCurrent = FormMain.PageType.Link Then
            FrmLinkMain.JoinInternal(Code)
        Else
            AutoJoinCode = Code
            FrmMain.PageChange(FormMain.PageType.Link, FormMain.PageSubType.LinkMain)
        End If
    End Sub
    '在进入页面时自动尝试加入房间
    Private Shared AutoJoinCode As String = Nothing
    Private Sub PanSelectJoin_Loaded() Handles PanSelectJoin.Loaded
        If AutoJoinCode Is Nothing Then Return
        If LinkState = LinkStates.Waiting Then JoinInternal(AutoJoinCode)
        AutoJoinCode = Nothing
    End Sub

#End Region

#Region "加载页面 (Loading | Failed)"

    '由 Waiting 或 Failed 状态切换到 Loading
    Private Sub SwitchToLoading(OldState As LinkStates)
        '清理变量
        Peers = Nothing
        FailCount = 0
        '加载器与进程状态
        LinkLoader.Start(IsForceRestart:=True)
        '页面切换会由 Loader 调用 MyPageRight 来触发
        'UI 更新
        UpdateProgressBar(0)
        LabLoadTitle.Text = If(IsServerSide, "创建房间中", "加入房间中")
        UpdateLoadingPage("正在初始化……", "准备初始化")
    End Sub

    '由 Loading 状态切换到 Failed
    Private Sub SwitchToFailed(OldState As LinkStates)
        '加载器与进程状态
        LinkLoader.Cancel()
        ProcessStop()
        'UI 更新
        UpdateProgressBar(1)
        '显示错误信息
        LabLoadTitle.Text = FailReason
        Dim Brief As String = LinkLoader.Error.GetDisplay(False)
        Dim InnerEx As Exception = LinkLoader.Error
        If InnerEx.Message.StartsWithF("$") Then Brief = InnerEx.Message
        Do Until InnerEx.InnerException Is Nothing
            InnerEx = InnerEx.InnerException
            If InnerEx.Message.StartsWithF("$") Then Brief = InnerEx.Message
        Loop
        LabLoadDesc.Text = If(Brief.StartsWithF("$"), Brief.TrimStart("$"), LinkLoader.Error.GetDisplay(True))
        Logger.Warn(LinkLoader.Error, LabLoadTitle.Text)
    End Sub

    '===============================
    '  页面 UI
    '===============================

    Private Sub UpdateLoadingPage(Title As String, FailBrief As String)
        If FailReason = FailBrief & "失败" Then Return
        FailReason = FailBrief & "失败"
        Logger.Info($"开始步骤：{Title}")
        RunInUiWait(
        Sub()
            If FrmLinkMain Is Nothing OrElse Not FrmLinkMain.LabLoadDesc.IsLoaded Then Return
            FrmLinkMain.LabLoadDesc.Text = Title
        End Sub)
    End Sub
    Private FailReason As String = "准备初始化"

    '取消加载
    Private Sub BtnLoadCancel_Click() Handles BtnLoadCancel.Click
        ChangeState(LinkStates.Waiting)
    End Sub

    '点击重试
    Private Sub CardLoad_MouseLeftButtonUp() Handles CardLoad.MouseLeftButtonUp
        If LinkState = LinkStates.Failed Then ChangeState(LinkStates.Loading)
    End Sub

    '进度条
    Private Sub UpdateProgressBar(Optional Value As Double = -1)
        If Value = -1 Then Value = LinkLoader.Progress
        Dim DisplayingProgress As Double = ColumnProgressA.Width.Value
        If Math.Round(Value - DisplayingProgress, 3) = 0 Then Return
        If DisplayingProgress <= Value Then
            Dim NewProgress As Double = If(Value = 1, 1, DisplayingProgress +
                (Value - DisplayingProgress) ^ 2 * 0.5)
            AniStart({
                AaGridLengthWidth(ColumnProgressA, NewProgress - ColumnProgressA.Width.Value, 200),
                AaGridLengthWidth(ColumnProgressB, (1 - NewProgress) - ColumnProgressB.Width.Value, 200)
            }, "Link Progress")
        Else
            ColumnProgressA.Width = New GridLength(Value, GridUnitType.Star)
            ColumnProgressB.Width = New GridLength(1 - Value, GridUnitType.Star)
            AniStop("Link Progress")
        End If
    End Sub
    Private Sub CardLoad_SizeChanged() Handles CardLoad.SizeChanged
        RectProgressClip.Rect = New Rect(0, 0, CardLoad.ActualWidth, 12)
    End Sub

#End Region

#Region "完成页面 (Finished)"

    '由 Loading 状态切换到 Finished
    Private Sub SwitchToFinished(OldState As LinkStates)
        '由于只可能从加载器的完成事件触发，不需要管加载器
        UpdatePanelVisibility() '页面的实际切换会由 Loader 调用 MyPageRight 来触发

        'UI 更新
        If IsServerSide Then
            LabFinishTitle.Text = "已创建房间"
            LabFinishDesc.Text = $"只将邀请码发给信任的朋友。{vbCrLf}邀请码：{GetInviteCode()}"
            BtnFinishExit.Text = "关闭"
            BtnFinishPing.ToolTip = "网络延迟"
            BtnFinishCopy.Visibility = Visibility.Visible
            '下边栏
            BtnFinishPort.Visibility = Visibility.Visible
            LabFinishPort.Visibility = Visibility.Visible
            BtnFinishIp.Visibility = Visibility.Collapsed
            LabFinishIp.Visibility = Visibility.Collapsed
            LabFinishPort.Text = ServerPort
        Else
            LabFinishTitle.Text = "已加入房间"
            LabFinishDesc.Text = $"请在「多人游戏」页面选择 PCL 联机房间。{vbCrLf}注意：使用离线登录时不要手动输入 IP！"
            BtnFinishExit.Text = "离开"
            BtnFinishPing.ToolTip = "与房主的延迟"
            BtnFinishCopy.Visibility = Visibility.Collapsed
            '下边栏
            BtnFinishPort.Visibility = Visibility.Collapsed
            LabFinishPort.Visibility = Visibility.Collapsed
            LabFinishIp.Text = ClientAddress
            BtnFinishIp.Visibility = Visibility.Visible
            LabFinishIp.Visibility = Visibility.Visible
        End If
        Update() '立即刷新
    End Sub

    '===============================
    '  页面 UI
    '===============================

    '退出
    Private Sub BtnFinishExit_Click() Handles BtnFinishExit.Click
        TryExit(False, False)
    End Sub
    ''' <summary>
    ''' 退出联机。
    ''' 返回是否弹出了警告窗口并且玩家选择了取消。
    ''' </summary>
    Public Function TryExit(Silent As Boolean, Closing As Boolean) As Boolean
        If LinkState = LinkStates.Waiting OrElse LinkState = LinkStates.Failed Then Return False
        If Not Silent Then
            If IsServerSide AndAlso PeopleCount > 1 Then
                If MyMsgBox("你确定要关闭联机房间吗？" & vbCrLf & "所有玩家都需要重新输入邀请码才可加入游戏！", "退出联机", "确定", "取消", IsWarn:=True) = 2 Then Return True
            ElseIf Closing Then
                If MyMsgBox(If(IsServerSide, "你确定要关闭联机房间吗？", "你确定要离开联机房间吗？"), "退出联机", "确定", "取消") = 2 Then Return True
            End If
        End If
        ChangeState(LinkStates.Waiting)
        Return False
    End Function

    '复制邀请码
    Private Sub Copy() Handles BtnFinishCopy.Click
        Dim CodeText As String = $"在 PCL BA 修改版中输入邀请码【{GetInviteCode()}】，即可加入联机房间！"
        ClipboardSet(CodeText, False)
        Hint("已复制邀请码！", HintType.Green)
    End Sub
    Private Function GetInviteCode() As String
        Return $"{NetworkName}-{NetworkSecret}-03{If(UsesCustomPeer, "000", "FFF")}"
    End Function

    '复制 IP
    Private Sub BtnFinishIp_MouseLeftButtonUp(sender As Object, e As MouseButtonEventArgs) Handles BtnFinishIp.MouseLeftButtonUp
        ClipboardSet(ClientAddress, False)
        Hint("已复制服务器地址！", HintType.Green)
    End Sub

#End Region

    '===============================
    '  后端
    '===============================

    ''' <summary>
    ''' EasyTier 所在的文件夹路径，以 \ 结尾。
    ''' </summary>
    Private ReadOnly PathEasyTier As String = Paths.AppDataThenName & "EasyTier\PCL-BA-2.6.4\"
    ''' <summary>
    ''' 当前是服务端还是客户端。
    ''' </summary>
    Private IsServerSide As Boolean
    ''' <summary>
    ''' 服务端映射前的端口号。
    ''' </summary>
    Private ServerPort As Integer
    ''' <summary>
    ''' 客户端映射后的端口号。
    ''' </summary>
    Private ClientPort As Integer
    ''' <summary>
    ''' RPC 端口号。
    ''' </summary>
    Private RPCPort As Integer
    ''' <summary>
    ''' 在客户端映射后的地址。
    ''' 除非已作为客户端启动 EasyTier，否则一直为 Nothing。
    ''' </summary>
    Private ClientAddress As String = Nothing
    ''' <summary>
    ''' 双方须使用相同类型的发现节点，邀请码不携带外部地址。
    ''' </summary>
    Private UsesCustomPeer As Boolean
    Private RoomPeers As List(Of String)
    ''' <summary>
    ''' 网络信息。
    ''' </summary>
    Private NetworkName As String, NetworkSecret As String

#Region "加载"

    Private WithEvents LinkLoader As New LoaderCombo(Of Integer)("联机", {
        New LoaderTask(Of Integer, Integer)("获取配置", AddressOf InitConfig) With {.ProgressWeight = 8},
        New LoaderTask(Of Integer, List(Of NetFile))("准备下载联机模块", AddressOf InitPrepareDownload) With {.ProgressWeight = 2},
        New LoaderDownload("下载联机模块", New List(Of NetFile)) With {.ProgressWeight = 40},
        New LoaderTask(Of Integer, Integer)("启动联机模块", AddressOf InitLaunch) With {.ProgressWeight = 50}
    })

    Private Const ModuleVersion As String = "2.6.4"
    Private ArchivePath As String
    Private ArchiveHash As String
    Private Architecture As String

    Private Sub InitConfig(Task As LoaderTask(Of Integer, Integer))
        UpdateLoadingPage("正在检查联机设置……", "检查联机设置")
        If IsServerSide AndAlso Not NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(Function(ep) ep.Port = ServerPort) Then
            Throw New Exception($"$端口 {ServerPort} 没有正在监听的游戏。请先在 Minecraft 中对局域网开放，并确认端口号。")
        End If
        Dim custom = Settings.Get(Of String)("LinkCustomPeer")
        Dim configured = Not String.IsNullOrWhiteSpace(custom)
        If IsServerSide Then
            UsesCustomPeer = configured
        ElseIf configured <> UsesCustomPeer Then
            Throw New Exception("$房主与本机的节点设置不同，请在「设置 → 联机」中使用相同的节点。")
        End If
        RoomPeers = If(configured,
                       custom.Split("，,".ToCharArray()).Select(Function(p) p.Trim()).Where(Function(p) p.Length > 0).Distinct().ToList(),
                       LoadCommunityPeers())
        If RoomPeers.Count = 0 OrElse RoomPeers.Count > 12 Then Throw New Exception("$请填写 1 至 12 个有效的 EasyTier 节点。")
        For Each address In RoomPeers
            Dim endpoint As Uri = Nothing
            If Not Regex.IsMatch(address, "^(tcp|udp|ws|wss|quic)://([a-zA-Z0-9.-]+|\[[0-9a-fA-F:]+\]):[0-9]{1,5}$") OrElse
               Not Uri.TryCreate(address, UriKind.Absolute, endpoint) OrElse endpoint.Port <= 0 Then
                Throw New Exception("$联机节点格式错误，请使用 tcp://主机名:端口 这样的地址，多个节点用逗号分隔。")
            End If
        Next
    End Sub

    Private Sub InitPrepareDownload(Task As LoaderTask(Of Integer, List(Of NetFile)))
        UpdateLoadingPage("正在检查 EasyTier 模块……", "检查联机模块")
        Select Case Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")?.ToUpperInvariant()
            Case "ARM64"
                Architecture = "arm64"
                ArchiveHash = "37023f8a3451c9234b17ee2089a03dc344ce90d803b5b359cb6c46682b0549b4"
            Case "AMD64"
                Architecture = "x86_64"
                ArchiveHash = "27af91e270e554709b048bd32327fefd2dfce5062ae1e8701af7550c6f525f84"
            Case Else
                Throw New Exception("$联机模块需要 x64 或 ARM64 版 Windows。")
        End Select
        Dim package = $"easytier-windows-{Architecture}-v{ModuleVersion}.zip"
        Dim checker As New FileChecker With {.Hash = ArchiveHash}
        Dim files As New List(Of NetFile)
        Directory.CreateDirectory(PathEasyTier)
        ArchivePath = Path.Combine(Paths.Base, "EasyTier", package)
        If Not File.Exists(ArchivePath) Then
            ArchivePath = Path.Combine(PathEasyTier, package)
            If checker.Check(ArchivePath) IsNot Nothing Then
                UpdateLoadingPage("正在下载 EasyTier 联机模块……", "下载联机模块")
                files.Add(New NetFile({$"https://github.com/EasyTier/EasyTier/releases/download/v{ModuleVersion}/{package}"}, ArchivePath, checker))
            End If
        End If
        Task.Output = files
    End Sub

    '校验与解压使用同一个只读句柄。只需要核心和 CLI，不安装驱动或服务。
    Private Sub PrepareExecutables()
        Using source = File.OpenRead(ArchivePath), sha = SHA256.Create()
            Dim digest = BitConverter.ToString(sha.ComputeHash(source)).Replace("-", "")
            If Not digest.Equals(ArchiveHash, StringComparison.OrdinalIgnoreCase) Then
                Throw New Exception($"$EasyTier 下载包校验失败，请移除后重试：{ArchivePath}")
            End If
            source.Position = 0
            Using archive As New ZipArchive(source, ZipArchiveMode.Read)
                For Each name As String In {"easytier-cli.exe", "easytier-core.exe"}
                    Dim entry = archive.GetEntry($"easytier-windows-{Architecture}/{name}")
                    If entry Is Nothing Then Throw New InvalidDataException("EasyTier 下载包不完整")
                    Dim target = Path.Combine(PathEasyTier, name)
                    If File.Exists(target) Then
                        Using local = File.OpenRead(target), original = entry.Open()
                            If sha.ComputeHash(local).SequenceEqual(sha.ComputeHash(original)) Then Continue For
                        End Using
                    End If
                    entry.ExtractToFile(target, True)
                Next
            End Using
        End Using
    End Sub

    Private Sub InitLaunch(Task As LoaderTask(Of Integer, Integer))
        UpdateLoadingPage("正在校验联机模块……", "校验联机模块")
        PrepareExecutables()
        Task.Progress = 0.1
        UpdateLoadingPage("正在启动联机模块……", "启动联机模块")
        Dim freePorts = FindFreePorts(2, ServerPort)
        ClientPort = freePorts(0)
        RPCPort = freePorts(1)
        Dim arguments = $"--no-tun --no-listener --bind-device false --private-mode true --rpc-portal 127.0.0.1:{RPCPort} --udp-whitelist=0"
        arguments &= $" --network-name={NetworkName} --hostname={If(IsServerSide, "Server", "Client")}-{RandomCode(6)}"
        If IsServerSide Then
            arguments &= $" -i 10.114.114.114 --tcp-whitelist={ServerPort}"
        Else
            ClientAddress = $"127.0.0.1:{ClientPort}"
            arguments &= $" -d --tcp-whitelist=0 --port-forward tcp://{ClientAddress}/10.114.114.114:{ServerPort}"
        End If
        For Each address In RoomPeers
            arguments &= $" -p {address}"
        Next
        If Settings.Get(Of Integer)("LinkLatencyMode") = 1 Then arguments &= " --latency-first"
        ProcessStart(arguments, Task)
        Task.Progress = 0.15
        '等待连接
        Dim TimeoutCounter As Integer = 0
        Do
            Thread.Sleep(500) '为避免还没启动好先跑 CLI 了，先等半秒
            '刷新信息
            If Task.IsCanceled Then Throw New OperationCanceledException()
            CheckCrash()
            RefreshPeerLoader.WaitForExit(IsForceRestart:=True)
            '查找目标节点
            Dim Ping = GetPeerPing()
            If Ping > 0 Then
                Logger.Info($"已与目标建立连接，当前 Ping 为 {Ping:0.0}ms")
                Telemetry("联机成功", "Server", IsServerSide, "NAT", NATType)
                Exit Do '退出循环
            End If
            '更新进度
            Dim LastProgress = Task.Progress
            Dim PeerCount As Integer = If(Peers Is Nothing, -1, Peers.Where(Function(p) p.Ping > 0).Count)
            Select Case PeerCount
                Case -1 'CLI 无返回
                    Task.Progress = (Task.Progress + 0.02).Clamp(0.15, 0.25)
                Case 0 'CLI 有返回，但未连接到任何节点
                    UpdateLoadingPage("正在连接到节点……", "连接节点")
                    Task.Progress = (Task.Progress + 0.02).Clamp(If(IsServerSide, 0.5, 0.3), If(IsServerSide, 0.95, 0.5))
                Case Else '已连接到节点，但未连接到房主
                    UpdateLoadingPage("正在连接到房主……", "连接房主")
                    Task.Progress = (Task.Progress + 0.02).Clamp(Math.Min(0.45 + PeerCount * 0.05, 0.65), 0.95)
            End Select
            '超时判定
            If LastProgress <> Task.Progress Then
                TimeoutCounter = 0
            ElseIf TimeoutCounter < 30 * 2 Then
                TimeoutCounter += 1
            Else '进度停滞超过 30s
                Select Case PeerCount
                    Case -1 'CLI 无返回
                        Panic("无法启动联机模块", "无法读取 EasyTier 状态，请检查联机模块是否可用。")
                    Case 0 '没有连接到共享节点
                        Panic("无法连接到节点", "请检查网络，或在「设置 → 联机」更换共享节点。")
                    Case Else '已连接到节点，但未连接到房主
                        Panic("无法连接到房主", $"可能的原因：{vbCrLf}- 你或者房主的网络环境不佳{vbCrLf}- 房主已关闭房间{vbCrLf}- 邀请码输错了")
                End Select
                Return
            End If
        Loop Until Task.IsCanceled
        If Task.IsCanceled Then Throw New OperationCanceledException
        '等待连接稳定，最多 5s
        If IsServerSide Then Return
        UpdateLoadingPage("连接优化中……", "优化连接")
        Task.Progress = 0.999
        For i = 1 To 50
            Dim Server = GetTargetPeer()
            If Server IsNot Nothing AndAlso Not Server.Relay AndAlso Server.Ping < 100 Then Return '结束
            If Task.IsCanceled Then Throw New OperationCanceledException
            Thread.Sleep(100)
        Next
    End Sub
#End Region

#Region "进程与日志"

    ''' <summary>
    ''' EasyTier Core 进程。
    ''' </summary>
    Private ProcessCore As Process
    Private ReadOnly ProcessLock As New Object

    Private Sub ProcessStop()
        SyncLock ProcessLock
            If ProcessCore Is Nothing Then Return
            Try
                If Not ProcessCore.HasExited Then
                    ProcessCore.Kill()
                    ProcessCore.WaitForExit(2000)
                End If
            Catch ex As Exception
                Logger.Warn(ex, "停止联机模块失败")
            Finally
                ProcessCore.Dispose()
                ProcessCore = Nothing
            End Try
        End SyncLock
    End Sub
    ''' <summary>
    ''' 出现意外错误，给出错误信息并结束联机。
    ''' </summary>
    Private Sub Panic(Brief As String, Detail As String)
        '常见原因分析
        If Detail.Contains("failed to listen on ") Then
            Detail = $"监听端口失败。{vbCrLf}请点击重试，如果还是出现此错误，可以重启电脑解决。{vbCrLf}{vbCrLf}{Detail}"
        End If
        '显示信息
        If LinkState = LinkStates.Waiting OrElse LinkState = LinkStates.Failed Then Return
        If LinkState = LinkStates.Loading Then
            FailReason = Brief
            LinkLoader.Failed(New Exception(Detail))
        Else
            MyMsgBox(Detail, "联机出错：" & Brief, IsWarn:=True)
            ChangeState(LinkStates.Waiting)
            Telemetry("联机失败", "Exception", FilterUserName(Brief & "：" & Detail, "*"))
        End If
    End Sub

    ''' <summary>
    ''' 启动进程。
    ''' </summary>
    Private Sub ProcessStart(arguments As String, task As LoaderTask(Of Integer, Integer))
        Dim info As New ProcessStartInfo With {
            .FileName = Path.Combine(PathEasyTier, "easytier-core.exe"),
            .WorkingDirectory = PathEasyTier,
            .Arguments = arguments,
            .UseShellExecute = False,
            .CreateNoWindow = True
        }
        '邀请码不写进命令行或日志。
        info.EnvironmentVariables("ET_NETWORK_SECRET") = NetworkSecret
        SyncLock ProcessLock
            If task.IsCanceled OrElse LinkState <> LinkStates.Loading Then Throw New OperationCanceledException()
            ProcessCore = Process.Start(info)
        End SyncLock
    End Sub

    Private Function ReadPeerList(port As Integer) As JArray
        Dim info As New ProcessStartInfo With {
            .FileName = Path.Combine(PathEasyTier, "easytier-cli.exe"),
            .WorkingDirectory = PathEasyTier,
            .Arguments = $"-o json -p 127.0.0.1:{port} peer",
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardOutput = True,
            .StandardOutputEncoding = Encoding.UTF8
        }
        Using cli = Process.Start(info)
            Dim output = cli.StandardOutput.ReadToEndAsync()
            If Not cli.WaitForExit(3000) Then
                cli.Kill()
                Throw New TimeoutException("EasyTier CLI 响应超时")
            End If
            If cli.ExitCode <> 0 Then Throw New IOException("EasyTier CLI 未能读取房间状态")
            Return JArray.Parse(output.GetAwaiter().GetResult())
        End Using
    End Function

#End Region

#Region "CLI 节点信息获取"

    Private Class Peer
        ''' <summary>
        ''' 该节点的类型。
        ''' </summary>
        Public ReadOnly Type As Types
        Public Enum Types
            ''' <summary>
            ''' 客户端。
            ''' </summary>
            Client
            ''' <summary>
            ''' 服务器。
            ''' </summary>
            Server
            ''' <summary>
            ''' 公共节点。
            ''' </summary>
            Misc
            ''' <summary>
            ''' 自己，或者自己的重复（它可能返回多个自己）。
            ''' </summary>
            Self
        End Enum
        ''' <summary>
        ''' 与该节点的延迟 (ms)。
        ''' 若是自己则为 0。
        ''' </summary>
        Public ReadOnly Ping As Double
        ''' <summary>
        ''' 名称。
        ''' </summary>
        Public ReadOnly Name As String
        ''' <summary>
        ''' 是否通过中继连接。
        ''' </summary>
        Public ReadOnly Relay As Boolean
        ''' <summary>
        ''' NAT 类型。
        ''' </summary>
        Public ReadOnly NATType As NATTypes

        ''' <summary>
        ''' 从 CLI 给出的信息分析对应的数据。
        ''' </summary>
        Public Sub New(Info As JObject)
            '类别
            Dim PeerName = Info("hostname").ToString
            If Info("cost").ToString = "Local" Then
                Type = Types.Self
            ElseIf PeerName.StartsWithF("Client") Then
                Type = Types.Client
            ElseIf Info("ipv4") = "10.114.114.114" Then '只允许这个 IP 作为房主，避免网络被多个房主搞炸的情况
                Type = Types.Server
            Else
                Type = Types.Misc
            End If
            '基础信息
            Double.TryParse(Info("lat_ms"), NumberStyles.Any, CultureInfo.InvariantCulture, Ping)
            Name = PeerName
            Relay = Info("cost").ToString.ContainsIgnoreCase("relay")
            [Enum].TryParse(Info.Value(Of String)("nat_type"), True, NATType)
        End Sub
        Public Overrides Function ToString() As String
            Return $"{Type} - {Name} - Ping {Ping:0.0}ms [中继? {Relay}] - NAT {NATType}"
        End Function
    End Class
    Private Enum NATTypes
        'https://github.com/EasyTier/EasyTier/blob/6bb2fd9a15ab2499bdeabdcc3a925e9bd9aebf50/easytier/src/proto/common.proto#L129
        Unknown = 0
        OpenInternet = 1
        NoPAT = 2
        FullCone = 3
        Restricted = 4
        PortRestricted = 5
        Symmetric = 6
        SymUdpFirewall = 7
        SymmetricEasyInc = 8
        SymmetricEasyDec = 9
        ''' <summary>
        ''' 尚未获取。
        ''' </summary>
        Pending = 10
    End Enum

    ''' <summary>
    ''' 当前的节点列表，使用 RefreshPeerLoader 来刷新。
    ''' 若尚未成功获取过则为 Nothing，但保证在加载完成后至少是一个列表。
    ''' </summary>
    Private Peers As List(Of Peer) = Nothing
    ''' <summary>
    ''' 自己的 NAT 类型。
    ''' </summary>
    Private NATType As NATTypes = NATTypes.Pending

    ''' <summary>
    ''' 调用 EasyTier CLI 获取已连接节点信息。
    ''' 这会过滤掉尚未完成连接的其他节点以及自己。
    ''' 若在加载完成后连续获取失败 3 次，则会强制断开连接。
    ''' </summary>
    Private RefreshPeerLoader As New LoaderTask(Of Integer, List(Of Peer))("EasyTier CLI", AddressOf RefreshPeer)
    Private Sub RefreshPeer()
        Try
            Dim port = RPCPort
            Dim NewPeers As New List(Of Peer)
            For Each Line As JObject In ReadPeerList(port)
                Try
                    Dim Peer = New Peer(Line)
                    If Peer.Type = Peer.Types.Self Then
                        NATType = Peer.NATType '记录自己的 NAT
                    Else
                        NewPeers.Add(Peer)
                    End If
                Catch exx As Exception
                    Logger.Warn(exx, $"错误的信息（{Line}）")
                End Try
            Next
            '完成
            If port <> RPCPort OrElse LinkState = LinkStates.Waiting Then Return
            Peers = NewPeers
            FailCount = 0
        Catch ex As Exception
            Logger.Warn(ex, "获取节点信息失败")
            If LinkState = LinkStates.Finished Then
                FailCount += 1
                If FailCount >= 4 Then Panic("获取节点信息失败", ex.Message)
            End If
        End Try
    End Sub
    ''' <summary>
    ''' CLI 调用连续失败的次数。
    ''' </summary>
    Private FailCount As Integer = 0

    ''' <summary>
    ''' 根据当前的节点列表获取 Ping 值。
    ''' 服务端会返回所有节点中最低的 Ping，客户端会返回服务端的 Ping。
    ''' 0 代表尚不可用。
    ''' </summary>
    Private Function GetPeerPing() As Double
        Dim Peer = GetTargetPeer()
        If Peer Is Nothing Then Return 0
        Return Peer.Ping
    End Function
    ''' <summary>
    ''' 服务端会返回所有节点中 Ping 大于 0 最低的那一个，客户端会返回服务端。
    ''' 若没有则为 Nothing。
    ''' </summary>
    Private Function GetTargetPeer() As Peer
        If Peers Is Nothing Then Return Nothing
        Dim Targets As IEnumerable(Of Peer)
        If IsServerSide Then
            Targets = Peers.Where(Function(p) p.Ping > 0)
        Else
            Targets = Peers.Where(Function(p) p.Type = Peer.Types.Server AndAlso p.Ping > 0)
        End If
        If Not Targets.Any Then Return Nothing
        '返回 Ping 且最低的那个
        Dim MinPing = Targets.Min(Function(p) p.Ping)
        Return Targets.First(Function(p) p.Ping = MinPing)
    End Function

    ''' <summary>
    ''' 获取当前房间中的人数，包括自己。
    ''' 0 代表不可用。
    ''' </summary>
    Private ReadOnly Property PeopleCount As Integer
        Get
            If Peers Is Nothing Then Return 0
            Return Peers.Where(Function(p) p.Type <> Peer.Types.Misc).Count() + 1 '加上自己
        End Get
    End Property

#End Region

#Region "定时任务"

    '启动
    Private Sub StartTimerThread() Handles Me.Loaded
        Static IsTimerStarted As Boolean = False
        If IsTimerStarted Then Return
        IsTimerStarted = True
        RunInNewThread(
        Sub()
            Dim Counter As Integer = 0
            Do While True
                Try
                    Thread.Sleep(200)
                    Counter += 200
                    '每秒执行一次
                    If Counter >= 1000 Then
                        Counter = 0
                        Update()
                    End If
                    '每 200ms 更新进度条
                    If LinkState = LinkStates.Loading Then RunInUi(AddressOf UpdateProgressBar)
                Catch ex As Exception
                    Logger.Error(ex, "联机模块主时钟出错")
                    Thread.Sleep(10000)
                End Try
            Loop
        End Sub, "Link Timer")
    End Sub

    '每秒或进入页面时触发
    Private Sub Update() Handles Me.Loaded
        If LinkState <> LinkStates.Finished Then Return
        '重新获取信息
        SyncLock RefreshPeerLoader.LockState
            If RefreshPeerLoader.State <> LoadState.Loading Then RefreshPeerLoader.Start(IsForceRestart:=True)
        End SyncLock
        '更新 UI
        If FrmMain.PageCurrent = FormMain.PageType.Link Then
            RunInUi(
            Sub()
                'Logo 旋转动画
                AniStart(AaRotateTransform(ImgFinishLogo, 500, 5000), "Link Logo Rotation")
                'Ping
                Dim Ping As Double = GetPeerPing()
                Dim Connecting As Boolean = Ping Mod 500 = 0 OrElse $"{Ping:0.0}" = "1.0" OrElse FailCount > 0
                If Connecting Then
                    LabFinishPing.Text = "连接优化中"
                Else
                    LabFinishPing.Text = If(Ping >= 10, $"{Ping:0} ms", $"{Ping:0.0} ms")
                End If
                '人数显示
                LabFinishPlayer.Text = PeopleCount & "  人"
                '------------------------
                '  提示条
                '------------------------
                HintFinish.Visibility = Visibility.Collapsed
                If IsServerSide Then Return '服务端没有需要显示的提示
                If Connecting Then Return '连接稳定过程中不显示提示
                '中继提示
                Dim Server As Peer = GetTargetPeer()
                If Server Is Nothing Then Return
                If Server.Relay Then
                    If NATType >= NATTypes.Symmetric AndAlso Server.NATType >= NATTypes.Symmetric Then
                        HintFinish.Text = "你和房主的网络环境都不太好，"
                    ElseIf NATType >= NATTypes.Symmetric Then
                        HintFinish.Text = "你的网络环境不太好，"
                    ElseIf Server.NATType >= NATTypes.Symmetric Then
                        HintFinish.Text = "房主的网络环境不太好，"
                    Else
                        HintFinish.Text = "你或者房主的网络环境不太好，"
                    End If
                    If String.IsNullOrWhiteSpace(Settings.Get(Of String)("LinkCustomPeer")) Then
                        HintFinish.Text &= "正使用社区节点进行中继。"
                    Else
                        HintFinish.Text &= "正通过自定义节点进行中继。"
                    End If
                    HintFinish.Visibility = Visibility.Visible
                    HintFinish.Theme = MyHint.Themes.Yellow
                    Return
                End If
                '环境比房主更好的提示
                If NATType >= NATTypes.PortRestricted Then Return '自身的 NAT 为 2 或更好
                If Server.NATType < NATTypes.PortRestricted Then Return '房主的 NAT 为 3 或更差
                Dim OtherPlayers = Peers.Where(Function(p) p.Type = Peer.Types.Client).ToList()
                If Not OtherPlayers.Any() Then Return '房间里还有其他玩家
                If OtherPlayers.Any(Function(p) p.Relay) Then Return '自己可以与所有玩家打洞
                If OtherPlayers.All(Function(p) p.NATType < NATTypes.PortRestricted) Then Return '任意其他玩家的 NAT 为 3 或更差
                HintFinish.Visibility = Visibility.Visible
                HintFinish.Theme = MyHint.Themes.Blue
                HintFinish.Text = "你的网络环境比房主更好！如果你来当房主，其他玩家或许能更加流畅！"
            End Sub)
        End If
        '检查核心状态
        CheckCrash()
        '检查节点状态
        If Not Peers.Any Then
            Panic("网络连接已断开", "请检查你的网络环境是否正常。")
            Return
        End If
        If Not IsServerSide AndAlso Not Peers.Any(Function(p) p.Type = Peer.Types.Server) Then
            MyMsgBox("房主已离开房间！", "联机结束")
            ChangeState(LinkStates.Waiting)
            Return
        End If
        '广播联机房间端口
        If Not IsServerSide Then
            Try
                Static BroadcastSocket As New Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)
                BroadcastSocket.SendTo(
                    Encoding.UTF8.GetBytes($"[MOTD]PCL 联机房间[/MOTD][AD]{ClientPort}[/AD]"),
                    SocketFlags.None,
                    New IPEndPoint(IPAddress.Loopback, 4445))
            Catch ex As Exception
                Logger.Warn(ex, "广播联机房间端口失败")
            End Try
        End If
    End Sub
    ''' <summary>
    ''' 检查联机模块是否崩溃。
    ''' </summary>
    Private Sub CheckCrash()
        SyncLock ProcessLock
            If ProcessCore Is Nothing OrElse Not ProcessCore.HasExited Then Return
        End SyncLock
        Panic("联机模块已退出", "请检查联机节点设置，或重新创建房间。")
    End Sub

#End Region

End Class
