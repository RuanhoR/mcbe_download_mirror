' 实例页：多实例管理、批量启动、UWP 存档快照、数据目录迁移。
Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

Friend Class InstancesPage
    Inherits UserControl

    Private ReadOnly _cards As New FlowLayoutPanel()
    Private ReadOnly _barOf As New Dictionary(Of String, Panel)()
    ' 实时状态：卡片上的状态标签 / 时间标签按进程真实状态刷新（不重建卡片，避免闪烁）
    Private ReadOnly _stateTagOf As New Dictionary(Of String, OreTag)()
    Private ReadOnly _timeOf As New Dictionary(Of String, Label)()
    Private ReadOnly _cardsOf As New Dictionary(Of String, OreCard)()
    Private ReadOnly _all As New List(Of GameInstance)()
    Private _primaryBtn As OreButton = Nothing
    Private ReadOnly _stateTimer As New Timer()
    Private _selected As GameInstance = Nothing
    Private ReadOnly _detail As TextBox = Ui.LogBox(110)
    Private ReadOnly _migrateSource As OreTextField = Ui.Field("迁移源目录（留空用所选实例的数据/安装目录）", "")
    Private ReadOnly _migrateTarget As OreTextField = Ui.Field("迁移目标目录", "")
    Private ReadOnly _optWorlds As OreCheckBox = Ui.Check("worlds 存档", True)
    Private ReadOnly _optConfigs As OreCheckBox = Ui.Check("server.properties / 权限 / 白名单", True)
    Private ReadOnly _optPacks As OreCheckBox = Ui.Check("行为包 / 资源包", True)
    Private ReadOnly _optMove As OreCheckBox = Ui.Check("移动（删除源，默认复制）")
    Private ReadOnly _optBackup As OreCheckBox = Ui.Check("执行前备份目标目录", True)
    Private ReadOnly _log As TextBox = Ui.LogBox(96)

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        BuildUi()
        RefreshList()
        ' 每秒对一次进程状态：进程自己退了，卡片上的「运行中」也要跟着变回「已停止」
        AddHandler _stateTimer.Tick, Sub() RefreshRuntimeState()
        _stateTimer.Interval = 1000
        _stateTimer.Start()
    End Sub

    Private Sub BuildUi()
        Dim header As Panel = Ui.Header("实例", "已经装好的版本都在这里；可以改名字、启动、备份存档")

        ' 第一个按钮跟着选中实例的状态变：没运行=启动，运行中=停止
        _primaryBtn = Ui.Button("启动", OreButtonVariant.Primary, 100)
        Dim bar As FlowLayoutPanel = Ui.ButtonRow(
            _primaryBtn,
            Ui.Button("批量启动", OreButtonVariant.Secondary, 110),
            Ui.Button("扫描已安装", OreButtonVariant.Ghost, 120),
            Ui.Button("备份存档", OreButtonVariant.Ghost, 105),
            Ui.Button("恢复存档", OreButtonVariant.Ghost, 105),
            Ui.Button("打开目录", OreButtonVariant.Ghost, 105),
            Ui.Button("编辑", OreButtonVariant.Ghost, 80),
            Ui.Button("删除", OreButtonVariant.Destructive, 80),
            Ui.Button("刷新", OreButtonVariant.Ghost, 80))
        bar.Dock = DockStyle.Fill
        bar.Height = 64
        AddHandler _primaryBtn.Click, Sub() ToggleSelected()
        AddHandler bar.Controls(1).Click, Sub() LaunchSelected(True)
        AddHandler bar.Controls(2).Click, Sub() Scan()
        AddHandler bar.Controls(3).Click, Sub() Backup()
        AddHandler bar.Controls(4).Click, Sub() Restore()
        AddHandler bar.Controls(5).Click, Sub() OpenFolder()
        AddHandler bar.Controls(6).Click, Sub() EditSelected()
        AddHandler bar.Controls(7).Click, Sub() DeleteSelected()
        AddHandler bar.Controls(8).Click, Sub() RefreshList()

        Dim left As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(14, 4, 8, 8)}
        _cards.Dock = DockStyle.Fill
        _cards.AutoScroll = True
        _cards.FlowDirection = FlowDirection.TopDown
        _cards.WrapContents = False
        _cards.BackColor = Theme.Deep
        _cards.Padding = New Padding(4, 4, 4, 4)
        AddHandler _cards.ClientSizeChanged, Sub() ResizeInstanceCards()
        _detail.Height = 132
        left.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {_cards, _detail}),
            New List(Of Integer)(New Integer() {0, 140})))

        Dim right As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(8, 4, 14, 8)}
        Dim card As OreCard = Ui.Card()
        card.Dock = DockStyle.Top
        Dim t As Label = Ui.Label("数据目录迁移", Theme.H2Font, Theme.Text)
        Dim note As Label = Ui.Label("BDS：只搬存档/配置/包，不搬 exe；整目录换位置请用下方「整目录搬迁」。" & vbCrLf &
                                    "GDK：整包复制到新目录并更新实例指向，快捷方式需重建。", Theme.SmallFont, Theme.TextDimmer)
        note.AutoSize = False
        note.TextAlign = ContentAlignment.MiddleLeft

        Dim pickSrc As OreButton = Ui.Button("选择源目录", OreButtonVariant.Ghost, 130, 34)
        Dim pickDst As OreButton = Ui.Button("选择目标目录", OreButtonVariant.Ghost, 140, 34)
        AddHandler pickSrc.Click, Sub() _migrateSource.TextValue = Ui.PickFolder(_migrateSource.TextValue)
        AddHandler pickDst.Click, Sub() _migrateTarget.TextValue = Ui.PickFolder(_migrateTarget.TextValue)
        Dim pickRow As FlowLayoutPanel = Ui.ButtonRow(pickSrc, pickDst)
        pickRow.AutoSize = False
        pickRow.Height = 46

        ' 两行两列：窄卡里四个按钮一行放不下，会互相压住
        Dim row1 As TableLayoutPanel = TwoButtons(
            Ui.Button("预览迁移", OreButtonVariant.Secondary, 110, 34),
            Ui.Button("执行 BDS 数据迁移", OreButtonVariant.Primary, 170, 34))
        Dim row2 As TableLayoutPanel = TwoButtons(
            Ui.Button("整目录搬迁（BDS）", OreButtonVariant.Ghost, 165, 34),
            Ui.Button("安装目录换盘（GDK）", OreButtonVariant.Ghost, 180, 34))
        row1.AutoSize = False : row1.Height = 46
        row2.AutoSize = False : row2.Height = 46
        AddHandler row1.Controls(0).Click, Sub() Preview()
        AddHandler row1.Controls(1).Click, Sub() MigrateData()
        AddHandler row2.Controls(0).Click, Sub() RelocateBds()
        AddHandler row2.Controls(1).Click, Sub() RelocateGdk()

        _migrateTarget.Height = 68
        _migrateSource.Height = 68
        _optWorlds.Height = 32
        _optConfigs.Height = 32
        _optPacks.Height = 32
        _optMove.Height = 32
        _optBackup.Height = 32

        ' 竖向堆叠 + 行间留白：Dock.Top 叠在一起会一点缝隙都没有
        Dim stack As New TableLayoutPanel() With {.Dock = DockStyle.Top, .ColumnCount = 1, .BackColor = Theme.Raised}
        stack.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim plan As New List(Of KeyValuePair(Of Control, Integer)) From {
            New KeyValuePair(Of Control, Integer)(t, 34),
            New KeyValuePair(Of Control, Integer)(note, 52),
            New KeyValuePair(Of Control, Integer)(row1, 46),
            New KeyValuePair(Of Control, Integer)(row2, 46),
            New KeyValuePair(Of Control, Integer)(_optWorlds, 32),
            New KeyValuePair(Of Control, Integer)(_optConfigs, 32),
            New KeyValuePair(Of Control, Integer)(_optPacks, 32),
            New KeyValuePair(Of Control, Integer)(_optMove, 32),
            New KeyValuePair(Of Control, Integer)(_optBackup, 32),
            New KeyValuePair(Of Control, Integer)(pickRow, 46),
            New KeyValuePair(Of Control, Integer)(_migrateTarget, 68),
            New KeyValuePair(Of Control, Integer)(_migrateSource, 68)}
        Dim total As Integer = 0
        For i As Integer = 0 To plan.Count - 1
            stack.RowStyles.Add(New RowStyle(SizeType.Absolute, plan(i).Value))
            plan(i).Key.Dock = DockStyle.Fill
            stack.Controls.Add(plan(i).Key, 0, stack.RowStyles.Count - 1)
            total += plan(i).Value
            If i < plan.Count - 1 Then
                Dim gapH As Integer = If(TypeOf plan(i).Key Is OreCheckBox AndAlso TypeOf plan(i + 1).Key Is OreCheckBox, 8, 14)
                stack.RowStyles.Add(New RowStyle(SizeType.Absolute, gapH))
                stack.Controls.Add(New Panel() With {.BackColor = Theme.Raised}, 0, stack.RowStyles.Count - 1)
                total += gapH
            End If
        Next
        stack.Height = total
        card.Controls.Add(stack)
        card.Height = total + card.Padding.Vertical

        Dim rightScroll As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep}
        rightScroll.Controls.Add(card)
        right.Controls.Add(rightScroll)

        Dim body As TableLayoutPanel = Ui.SplitTable(left, right, 640)
        Me.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {header, bar, body}),
            New List(Of Integer)(New Integer() {98, 72, 0})))
    End Sub

    ''' <summary>两个按钮各占一半宽度：FlowLayoutPanel 定宽在窄卡里会互相压住。</summary>
    Private Shared Function TwoButtons(a As Control, b As Control) As TableLayoutPanel
        Dim t As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Theme.Raised}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        a.Dock = DockStyle.Fill
        b.Dock = DockStyle.Fill
        a.Margin = New Padding(0, 0, 6, 0)
        b.Margin = New Padding(6, 0, 0, 0)
        t.Controls.Add(a, 0, 0)
        t.Controls.Add(b, 1, 0)
        Return t
    End Function

    ''' <summary>实例列表：基岩版（UWP / GDK / BDS）+ Java 版，统一卡片式。</summary>
    Private Sub RefreshList()
        _cards.SuspendLayout()
        For Each c As Control In _cards.Controls
            c.Dispose()
        Next
        _cards.Controls.Clear()
        _barOf.Clear()
        _stateTagOf.Clear()
        _timeOf.Clear()
        _cardsOf.Clear()
        _all.Clear()

        For Each i As GameInstance In InstanceStore.Items
            _all.Add(i)
        Next
        For Each ver As String In JavaInstaller.InstalledVersions()
            _all.Add(JavaInstance(ver))
        Next
        For Each i As GameInstance In _all
            _cards.Controls.Add(MakeCard(i))
        Next
        _cards.ResumeLayout()
        ResizeInstanceCards()

        If _all.Count = 0 Then Say("还没有实例：去「版本库」下个基岩版，或「Java 版」装一个")
        ' 选中项如果还在就保持高亮
        Dim keep As GameInstance = Nothing
        If _selected IsNot Nothing Then
            For Each i As GameInstance In _all
                If i.Id = _selected.Id Then
                    _selected = i
                    keep = i
                End If
            Next
        End If
        If keep IsNot Nothing Then SelectCard(keep) Else _selected = Nothing
        RefreshRuntimeState()
    End Sub

    ''' <summary>把已安装的 Java 版本包装成实例（共用 InstanceStore 里的实现）。</summary>
    Private Function JavaInstance(ver As String) As GameInstance
        Return InstanceStore.JavaInstance(ver)
    End Function

    Private Function MakeCard(i As GameInstance) As OreCard
        Dim card As OreCard = Ui.Card()
        card.Height = 94
        card.Width = Math.Max(520, _cards.ClientSize.Width - 30)
        card.Margin = New Padding(0, 0, 0, 10)
        card.Cursor = Cursors.Hand

        ' 左侧竖条表示选中，比整卡换色更克制
        Dim bar As New Panel() With {.Width = 4, .Dock = DockStyle.Left, .BackColor = Theme.Raised}
        card.Controls.Add(bar)
        _barOf(i.Id) = bar

        Dim nameL As Label = Ui.Label(i.Name, Theme.TitleFont, Theme.Text)
        nameL.SetBounds(22, 8, card.Width - 260, 32)
        Dim subL As Label = Ui.Label(i.BuildText & " · 版本 " & i.Version, Theme.SmallFont, Theme.TextDim)
        subL.SetBounds(22, 46, card.Width - 260, 24)
        Dim tag As New OreTag()
        tag.Kind = OreTag.TagVariant.Info
        tag.Text = "…"
        tag.SetBounds(card.Width - 128, 12, 104, 24)
        Dim lastL As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)
        lastL.SetBounds(card.Width - 238, 46, 214, 24)
        lastL.TextAlign = ContentAlignment.MiddleRight

        Dim target As GameInstance = i
        AddHandler card.Click, Sub() SelectCard(target)
        AddHandler nameL.Click, Sub() SelectCard(target)
        AddHandler subL.Click, Sub() SelectCard(target)
        AddHandler tag.Click, Sub() SelectCard(target)
        AddHandler lastL.Click, Sub() SelectCard(target)
        AddHandler card.Resize, Sub()
                                    nameL.Width = Math.Max(160, card.Width - 260)
                                    subL.Width = Math.Max(160, card.Width - 260)
                                    tag.Left = card.Width - 128
                                    lastL.Left = card.Width - 238
                                End Sub

        card.Controls.Add(nameL)
        card.Controls.Add(subL)
        card.Controls.Add(tag)
        card.Controls.Add(lastL)
        _stateTagOf(i.Id) = tag
        _timeOf(i.Id) = lastL
        _cardsOf(i.Id) = card
        Return card
    End Function

    Private _selectedRunning As Boolean = False

    Private Sub ResizeInstanceCards()
        Dim w As Integer = Math.Max(420, _cards.ClientSize.Width - 26)
        For Each c As Control In _cards.Controls
            If c.Width <> w Then c.Width = w
        Next
        If _cards.HorizontalScroll.Visible Then
            w -= 20
            For Each c As Control In _cards.Controls
                c.Width = w
            Next
        End If
    End Sub

    ''' <summary>每秒刷新一次卡片上的运行状态与顶部主按钮文案。</summary>
    Private Sub RefreshRuntimeState()
        For Each i As GameInstance In _all
            Dim tag As OreTag = Nothing
            If Not _stateTagOf.TryGetValue(i.Id, tag) Then Continue For
            Dim running As Boolean = RuntimeTracker.IsRunning(i.Id, i.ExecutablePath, i.Build)
            Dim timeL As Label = _timeOf(i.Id)
            If running Then
                tag.Text = "运行中"
                tag.Kind = OreTag.TagVariant.Primary
                Dim pid As Integer = RuntimeTracker.RunningPid(i.Id, i.ExecutablePath, i.Build)
                Dim up As TimeSpan = RuntimeTracker.Uptime(i.Id)
                Dim upText As String = If(up.TotalSeconds >= 1, FormatUptime(up), "")
                timeL.Text = (If(pid > 0, "PID " & pid.ToString(), "") &
                              If(upText <> "", " · 已运行 " & upText, "")).TrimStart(" "c, "·"c, " "c)
                If timeL.Text = "" Then timeL.Text = "运行中"
            Else
                ' Java 版本来就没有「停止」概念，没跑就还是已安装
                tag.Text = If(i.Build = "java", "已安装", "已停止")
                tag.Kind = OreTag.TagVariant.Info
                timeL.Text = If(String.IsNullOrEmpty(i.LastLaunch), "还没启动过", i.LastLaunch)
            End If
        Next
        UpdatePrimaryButton()
        ' 选中项的实时状态变了才重写详情，避免每秒刷新把文本框滚动条弹回顶部
        Dim selRunning As Boolean = _selected IsNot Nothing AndAlso
            RuntimeTracker.IsRunning(_selected.Id, _selected.ExecutablePath, _selected.Build)
        If selRunning <> _selectedRunning Then
            _selectedRunning = selRunning
            If _selected IsNot Nothing Then ShowDetail()
        End If
    End Sub

    Private Shared Function FormatUptime(up As TimeSpan) As String
        If up.TotalMinutes < 1 Then Return CInt(up.TotalSeconds) & " 秒"
        If up.TotalHours < 1 Then Return CInt(up.TotalMinutes) & " 分钟"
        Return CInt(up.TotalHours) & " 小时 " & up.Minutes & " 分"
    End Function

    ''' <summary>顶部第一个按钮跟着选中实例走：没运行显示「启动」，运行中显示「停止」。</summary>
    Private Sub UpdatePrimaryButton()
        If _primaryBtn Is Nothing Then Return
        If _selected Is Nothing Then
            _primaryBtn.Text = "启动"
            _primaryBtn.Kind = OreButtonVariant.Primary
            Return
        End If
        Dim running As Boolean = RuntimeTracker.IsRunning(_selected.Id, _selected.ExecutablePath, _selected.Build)
        _primaryBtn.Text = If(running, "停止", "启动")
        _primaryBtn.Kind = If(running, OreButtonVariant.Destructive, OreButtonVariant.Primary)
    End Sub

    Private Sub ToggleSelected()
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then
            Say("请先选择一个实例")
            Return
        End If
        If RuntimeTracker.IsRunning(i.Id, i.ExecutablePath, i.Build) Then
            StopInstance(i)
        Else
            LaunchSelected(False)
        End If
    End Sub

    ''' <summary>停止选中实例：BDS 走服务端停止逻辑，其它直接结束进程。</summary>
    Private Function StopInstance(i As GameInstance) As String
        Dim text As String
        If i.Build = "bds" Then
            text = BdsManager.Stop(i)
        Else
            text = RuntimeTracker.Kill(i.Id, i.ExecutablePath, i.Build, i.Name)
            If i.Build <> "java" AndAlso text.StartsWith("已停止") Then
                i.Status = "已停止"
                InstanceStore.AddOrUpdate(i)
            End If
        End If
        Say(text)
        RefreshRuntimeState()
        Return text
    End Function

    Private Sub SelectCard(i As GameInstance)
        If i Is Nothing Then Return
        _selected = i
        _selectedRunning = RuntimeTracker.IsRunning(i.Id, i.ExecutablePath, i.Build)
        For Each kv As KeyValuePair(Of String, Panel) In _barOf
            kv.Value.BackColor = If(kv.Key = i.Id, Theme.Primary, Theme.Raised)
        Next
        ShowDetail()
        UpdatePrimaryButton()
    End Sub

    Private Function SelectedInstance() As GameInstance
        Return _selected
    End Function

    Private Sub ShowDetail()
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return
        _detail.Text =
            "名称：" & i.Name & Environment.NewLine &
            "构建：" & i.BuildText & "   版本：" & i.Version & "   架构：" & i.Arch & Environment.NewLine &
            "实时状态：" & RuntimeTracker.StatusText(i.Id, i.ExecutablePath, i.Build) &
            "（PID " & RuntimeTracker.RunningPid(i.Id, i.ExecutablePath, i.Build).ToString() & "）" & Environment.NewLine &
            "状态：" & i.Status & "   包状态：" & i.PackageStatus & Environment.NewLine &
            "安装目录：" & i.InstallPath & Environment.NewLine &
            "可执行文件：" & i.ExecutablePath & Environment.NewLine &
            "数据目录：" & i.DataDir & Environment.NewLine &
            "启动参数：" & i.LaunchArgs & Environment.NewLine &
            "日志：" & i.InstallLog & Environment.NewLine &
            "备注：" & i.Notes
        If String.IsNullOrEmpty(_migrateSource.TextValue) Then
            _migrateSource.TextValue = If(i.DataDir <> "", i.DataDir, i.InstallPath)
        End If
        If String.IsNullOrEmpty(_migrateTarget.TextValue) Then
            _migrateTarget.TextValue = Path.Combine(AppConfig.BdsDir, i.Name & "-migrated")
        End If
    End Sub

    Private Async Sub LaunchSelected(all As Boolean)
        If all Then
            Dim many As New List(Of GameInstance)()
            For Each it As GameInstance In InstanceStore.Items
                If it.Build <> "java" AndAlso it.Build <> "bds" Then many.Add(it)
            Next
            If many.Count = 0 Then
                Say("没有可批量启动的基岩版实例（Java 版请单独启动）")
                Return
            End If
            Say(InstanceLauncher.LaunchMany(many))
            RefreshList()
            Return
        End If

        Dim g As GameInstance = SelectedInstance()
        If g Is Nothing Then
            Say("请先选择一个实例")
            Return
        End If

        ' Java 版走自己的启动器：拼 classpath、natives、离线 UUID 都在 JavaLauncher 里
        If g.Build = "java" Then
            Say("正在检查 Java 运行时 …")
            Dim jr As JavaLaunchResult = Await JavaLauncher.LaunchAsync(g.Version, AppConfig.Current.JavaPlayerName)
            Say(jr.Message)
            If Not jr.Success Then MainForm.Current.ShowDiagnostics(New List(Of String)(), jr.Message)
            RefreshRuntimeState()
            Return
        End If

        Dim r As LaunchResult = If(g.Build = "bds", BdsManager.Launch(g), InstanceLauncher.Launch(g))
        Say(r.Message)
        If Not r.Success Then
            If r.DiagnosisIds.Count = 0 Then r.DiagnosisIds = Diagnostics.DiagnoseLaunch(g, r.Message)
            MainForm.Current.ShowDiagnostics(r.DiagnosisIds, r.Message)
        End If
        RefreshList()
    End Sub

    Private Async Function Scan() As Threading.Tasks.Task
        Say("正在扫描系统已部署的 UWP 包…")
        Dim n As Integer = Await Threading.Tasks.Task.Run(Function() InstanceStore.ScanInstalled()).ConfigureAwait(True)
        Say("扫描完成，新登记 " & n.ToString() & " 个系统已部署的 UWP 包")
        RefreshList()
    End Function

    Private Sub Backup()
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return
        Say(InstanceStore.BackupSaves(i))
        RefreshList()
    End Sub

    Private Sub Restore()
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return
        Say(InstanceStore.RestoreSaves(i))
    End Sub

    Private Sub OpenFolder()
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return
        Dim dir As String = If(i.DataDir <> "", i.DataDir, i.InstallPath)
        If dir <> "" AndAlso Directory.Exists(dir) Then Process.Start("explorer.exe", dir)
    End Sub

    Private Sub EditSelected()
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return
        Dim f As New EditInstanceForm(i)
        If f.ShowDialog() = DialogResult.OK Then
            InstanceStore.AddOrUpdate(i)
            RefreshList()
            Say("已保存 " & i.Name)
        End If
    End Sub

    ''' <summary>删除实例：可选「连文件一起删」或「只删记录」。</summary>
    Private Sub DeleteSelected()
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return

        If i.Build = "java" Then
            If MessageBox.Show("删除 Java 版 " & i.Version & "？" & Environment.NewLine &
                               "会删掉版本目录：" & i.InstallPath,
                               "删除实例", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) <> DialogResult.Yes Then Return
            Try
                If Directory.Exists(i.InstallPath) Then Say(InstallerCleanup.UninstallThenDelete(i.InstallPath))
                Say("已删除 Java 版 " & i.Version)
            Catch ex As Exception
                Say("删除失败（可能正在运行）：" & ex.Message)
            End Try
            _selected = Nothing
            RefreshList()
            Return
        End If

        Dim msg As String = "删除「" & i.Name & "」？" & Environment.NewLine & Environment.NewLine &
                            "是：连安装文件一起删除（不可恢复）" & Environment.NewLine &
                            "否：只从列表里移除，文件保留" & Environment.NewLine &
                            "取消：什么都不做"
        Dim r As DialogResult = MessageBox.Show(msg, "删除实例", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning)
        If r = DialogResult.Cancel Then Return
        If r = DialogResult.Yes Then
            Dim target As String = If(String.IsNullOrEmpty(i.InstallPath), i.DataDir, i.InstallPath)
            If MessageBox.Show("确认把磁盘上的安装目录也删掉？" & Environment.NewLine & target,
                               "彻底删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) <> DialogResult.Yes Then Return
            Dim detail As String = InstanceStore.RemoveWithFiles(i.Id)
            RefreshList()
            Say("已删除实例及文件：" & i.Name & Environment.NewLine & detail)
        Else
            InstanceStore.Remove(i.Id)
            RefreshList()
            Say("已移除记录（文件保留）")
        End If
    End Sub

    Private Function Options() As MigrationOptions
        Return New MigrationOptions() With {
            .IncludeWorlds = _optWorlds.Checked,
            .IncludeConfigs = _optConfigs.Checked,
            .IncludePacks = _optPacks.Checked,
            .MoveInsteadOfCopy = _optMove.Checked,
            .BackupTarget = _optBackup.Checked}
    End Function

    Private Sub Preview()
        MainForm.Current.SetStatus(DataMigration.Preview(_migrateSource.TextValue, _migrateTarget.TextValue, Options()))
    End Sub

    ' 迁移/搬迁涉及上万个文件的复制，必须丢到线程池，否则 UI 线程一卡 Windows 就判「未响应」
    Private Async Function MigrateData() As Threading.Tasks.Task
        Dim src As String = _migrateSource.TextValue
        Dim dst As String = _migrateTarget.TextValue
        Dim opt As MigrationOptions = Options()
        _log.Text = "正在迁移，请稍候…"
        Dim text As String = Await Threading.Tasks.Task.Run(Function() DataMigration.MigrateBdsData(src, dst, opt)).ConfigureAwait(True)
        _log.Text = text
        RefreshList()
    End Function

    Private Async Function RelocateBds() As Threading.Tasks.Task
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return
        Dim target As String = _migrateTarget.TextValue
        Dim move As Boolean = _optMove.Checked
        _log.Text = "正在搬迁，请稍候…"
        Dim text As String = Await Threading.Tasks.Task.Run(Function() DataMigration.RelocateBdsInstance(i, target, move)).ConfigureAwait(True)
        _log.Text = text
        RefreshList()
    End Function

    Private Async Function RelocateGdk() As Threading.Tasks.Task
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return
        Dim target As String = _migrateTarget.TextValue
        _log.Text = "正在搬迁，请稍候…"
        Dim text As String = Await Threading.Tasks.Task.Run(Function() DataMigration.RelocateGameInstance(i, target)).ConfigureAwait(True)
        _log.Text = text
        RefreshList()
    End Function

    Private Sub Say(text As String)
        _log.Text = text & Environment.NewLine & _log.Text
        MainForm.Current.SetStatus(text)
    End Sub

    ' ---------------- 调试端口用 ----------------

    Friend Function DebugItems() As List(Of GameInstance)
        Return New List(Of GameInstance)(_all)
    End Function

    Friend ReadOnly Property DebugSelectedId As String
        Get
            Return If(_selected Is Nothing, "", _selected.Id)
        End Get
    End Property

    Friend ReadOnly Property DebugPrimaryText As String
        Get
            Return If(_primaryBtn Is Nothing, "", _primaryBtn.Text)
        End Get
    End Property

    Friend Function DebugSelect(id As String) As Boolean
        For Each i As GameInstance In _all
            If String.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase) Then
                SelectCard(i)
                Return True
            End If
        Next
        Return False
    End Function

    Friend Sub DebugToggle()
        ToggleSelected()
    End Sub

    Friend Sub DebugRefresh()
        RefreshList()
    End Sub

End Class


''' <summary>实例编辑：改名称、启动参数、exe 路径、BDS 端口与人数。</summary>
Friend Class EditInstanceForm
    Inherits Form

    Private ReadOnly _i As GameInstance
    Private ReadOnly _name As OreTextField
    Private ReadOnly _exe As OreTextField
    Private ReadOnly _args As OreTextField
    Private ReadOnly _port As OreTextField
    Private ReadOnly _max As OreTextField

    Public Sub New(i As GameInstance)
        _i = i
        Me.Text = "编辑实例"
        Me.Size = New Size(520, 360)
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.StartPosition = FormStartPosition.CenterParent
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.Text
        Me.Font = Theme.BodyFont
        _name = Ui.Field("名称", i.Name)
        _exe = Ui.Field("可执行文件路径", i.ExecutablePath)
        _args = Ui.Field("启动参数", i.LaunchArgs)
        _port = Ui.Field("BDS 端口", i.Port.ToString())
        _max = Ui.Field("BDS 最大玩家数", i.MaxPlayers.ToString())
        Dim controls As Control() = New Control() {_max, _port, _args, _exe, _name}
        For Each c As Control In controls
            c.Dock = DockStyle.Top
            c.Height = 58
            Me.Controls.Add(c)
        Next
        Dim save As OreButton = Ui.Button("保存", OreButtonVariant.Primary, 120)
        save.Dock = DockStyle.Bottom
        AddHandler save.Click, Sub()
                                   _i.Name = _name.TextValue
                                   _i.ExecutablePath = _exe.TextValue
                                   _i.LaunchArgs = _args.TextValue
                                   Dim p As Integer = 0
                                   If Integer.TryParse(_port.TextValue, p) Then _i.Port = p
                                   Dim m As Integer = 0
                                   If Integer.TryParse(_max.TextValue, m) Then _i.MaxPlayers = m
                                   If _i.Build = "bds" Then BdsManager.WriteProperties(_i)
                                   Me.DialogResult = DialogResult.OK
                                   Me.Close()
                               End Sub
        Me.Controls.Add(save)
    End Sub
End Class
