' Java 版：左侧导航（下载 MC / 下载整合包 / 下载模组 / 设置与版本管理）。
' 下载 MC 分两层：版本卡片列表 → 点卡片进详情（选加载器 + 加载器版本）→ 开始下载。
' 下载统一走 DownloadHub（主窗底部全局进度条），页面内不显示日志框。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Friend Class JavaPage
    Inherits UserControl
    Implements IPageActivated

    Private Const SecDownload As Integer = 0
    Private Const SecPack As Integer = 1
    Private Const SecMod As Integer = 2
    Private Const SecSettings As Integer = 3
    Private Const SecSkin As Integer = 4

    Private ReadOnly _nav As New List(Of OreButton)()
    Private ReadOnly _host As New Panel()
    Private ReadOnly _sections(4) As Control

    ' 列表视图
    Private ReadOnly _listView As New Panel()
    Private ReadOnly _cards As New FlowLayoutPanel()
    Private ReadOnly _filter As New OreSelect()
    Private ReadOnly _versions As New List(Of JavaVersionEntry)()
    Private _shown As Integer = 0
    Private Const PageSize As Integer = 60

    ' 详情视图
    Private ReadOnly _detailView As New Panel()
    Private ReadOnly _detailTitle As Label = Ui.Label("", Theme.TitleFont, Theme.Text)
    Private ReadOnly _loaderVer As New OreSelect()
    Private ReadOnly _loaderHint As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)
    Private ReadOnly _goBtn As OreButton = Ui.Button("开始下载", OreButtonVariant.Primary, 170, 46)
    Private ReadOnly _rows As New Dictionary(Of String, OreCard)()
    Private ReadOnly _rowStatus As New Dictionary(Of String, Label)()
    Private _detailVersion As JavaVersionEntry = Nothing
    Private _chosenLoader As String = ""      ' "" = 原版

    ' 设置 / 版本管理
    Private ReadOnly _memory As OreTextField
    Private ReadOnly _jvmArgs As OreTextField
    Private ReadOnly _isolate As OreCheckBox
    Private ReadOnly _player As OreTextField
    Private ReadOnly _verList As New FlowLayoutPanel()

    Private _busy As Boolean = False
    Private _firstShow As Boolean = True
    Private _sectionIndex As Integer = 0
    Private ReadOnly _acctLabel As Label = Ui.Label("", Theme.BodyFont, Theme.Text)
    Private ReadOnly _acctAvatar As New PictureBox()
    ' Java 运行时卡片：显示检测到哪些 Java，并能补下一份官方 JRE
    Private ReadOnly _runtimeInfo As Label = Ui.Label("检测中…", Theme.SmallFont, Theme.TextDim)
    Private ReadOnly _runtimePick As New OreSelect()
    Private ReadOnly _javaPathLabel As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)
    ' 改离线名时防抖，避免每敲一个字都去请求头像
    Private ReadOnly _avatarTimer As New System.Windows.Forms.Timer()

    ' 皮肤 / 披风分区
    Private ReadOnly _skinModel As New SkinModel3D()
    Private ReadOnly _skinNameL As Label = Ui.Label("", Theme.H2Font, Theme.Text)
    Private ReadOnly _skinMetaL As Label = Ui.Label("", Theme.SmallFont, Theme.TextDim)
    Private ReadOnly _skinVariant As New OreSelect()
    Private ReadOnly _skinCapeSel As New OreSelect()
    Private ReadOnly _skinStatusL As Label = Ui.Label("", Theme.SmallFont, Theme.TextDim)
    Private _skinInfo As SkinProfileInfo = Nothing
    Private _skinPickedFile As String = ""
    Private _skinLoading As Boolean = False

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        _memory = Ui.Field("最大内存（如 2G / 4096M）", AppConfig.Current.JavaMaxMemory)
        _jvmArgs = Ui.Field("额外 JVM 参数（可留空）", AppConfig.Current.JavaJvmArgs)
        _player = Ui.Field("离线登录名（没登录微软 / 外置账号时使用）", AppConfig.Current.JavaPlayerName)
        _isolate = Ui.Check("开启版本隔离（每个版本独立 mods / saves / config）", AppConfig.Current.JavaIsolation)
        BuildUi()
        _avatarTimer.Interval = 400
        AddHandler _avatarTimer.Tick, Sub()
                                          _avatarTimer.Stop()
                                          RefreshAccountStatus()
                                      End Sub
        ' 改离线名时头像跟着变（和 PCL 一个手感）
        AddHandler _player.TextChanged, Sub()
                                            _avatarTimer.Stop()
                                            _avatarTimer.Start()
                                        End Sub
    End Sub

    Private Sub BuildUi()
        Dim header As Panel = Ui.Header("Java 版", "原版 / Fabric / Forge / NeoForge / OptiFine")

        Dim left As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Surface, .Padding = New Padding(8)}
        Dim names As String() = {"下载 MC", "下载整合包", "下载模组", "设置 / 版本管理", "皮肤 / 披风"}
        For i As Integer = 0 To names.Length - 1
            Dim b As OreButton = Ui.Button(names(i), OreButtonVariant.Ghost, 172, 44)
            b.SetBounds(8, 8 + i * 50, 172, 44)
            Dim idx As Integer = i
            AddHandler b.Click, Sub() ShowSection(idx)
            _nav.Add(b)
            left.Controls.Add(b)
        Next

        _host.Dock = DockStyle.Fill
        _host.BackColor = Theme.Deep
        _sections(SecDownload) = BuildDownloadSection()
        _sections(SecPack) = New ResourceBrowser("modpack")
        _sections(SecMod) = New ResourceBrowser("mod")
        _sections(SecSettings) = BuildSettingsSection()
        _sections(SecSkin) = BuildSkinSection()
        For Each c As Control In _sections
            c.Dock = DockStyle.Fill
            c.Visible = False
            _host.Controls.Add(c)
        Next
        ShowSection(SecDownload)

        Dim body As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Theme.Deep}
        body.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 190))
        body.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        body.Controls.Add(left, 0, 0)
        body.Controls.Add(_host, 1, 0)

        Me.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {header, body}),
            New List(Of Integer)(New Integer() {98, 0})))
    End Sub

    ' ---------------- 下载 MC：列表 ----------------
    Private Function BuildDownloadSection() As Control
        Dim root As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep}

        ' 列表：上面筛选卡固定高度，下面卡片列表自己滚（不做外层滚动，否则两条滚动条叠在一起很难看）
        _listView.Dock = DockStyle.Fill
        _filter.Items.AddRange(New Object() {"全部版本", "正式版", "快照 / 愚人节", "远古版本"})
        _filter.SelectedIndex = 0
        AddHandler _filter.SelectedIndexChanged, Sub() BuildVersionCards()
        Dim filterCard As OreCard = Ui.Card()
        Dim fh As Integer = FillCard(filterCard, New Integer() {40, 52},
            New Control() {Ui.Label("选择游戏版本", Theme.H2Font, Theme.Text), _filter})

        _cards.Dock = DockStyle.Fill
        _cards.AutoScroll = True
        _cards.FlowDirection = FlowDirection.TopDown
        _cards.WrapContents = False
        _cards.BackColor = Theme.Deep
        _cards.Padding = New Padding(4)
        AddHandler _cards.Scroll, AddressOf CardsScrolled
        AddHandler _cards.ClientSizeChanged, Sub() ResizeCards()
        Dim listCard As OreCard = Ui.Card()
        Dim lt As Label = Ui.Label("点一张卡片进入详情", Theme.SmallFont, Theme.TextDim)
        lt.Dock = DockStyle.Top : lt.Height = 30
        listCard.Controls.Add(_cards)
        listCard.Controls.Add(lt)

        Dim listGrid As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2,
            .BackColor = Theme.Deep, .Padding = New Padding(16, 8, 16, 12)}
        listGrid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        listGrid.RowStyles.Add(New RowStyle(SizeType.Absolute, fh + 18))
        listGrid.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        filterCard.Dock = DockStyle.Fill
        filterCard.Margin = New Padding(0, 0, 0, 12)
        listCard.Dock = DockStyle.Fill
        listCard.Margin = New Padding(0)
        listGrid.Controls.Add(filterCard, 0, 0)
        listGrid.Controls.Add(listCard, 0, 1)
        _listView.Controls.Add(listGrid)

        ' 详情
        _detailView.Dock = DockStyle.Fill
        _detailView.Visible = False
        _detailView.BackColor = Theme.Deep
        Dim dscroll As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep, .Padding = New Padding(16, 8, 16, 12)}

        Dim topCard As OreCard = Ui.Card()
        Dim back As OreBackButton = New OreBackButton()
        AddHandler back.Click, Sub() ShowList()
        _detailTitle.AutoSize = False
        _detailTitle.TextAlign = ContentAlignment.MiddleLeft
        _detailTitle.Dock = DockStyle.Fill
        Dim titleHost As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Theme.Raised}
        titleHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 56))
        titleHost.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        titleHost.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        titleHost.Controls.Add(back, 0, 0)
        titleHost.Controls.Add(_detailTitle, 1, 0)
        Dim th As Integer = FillCard(topCard, New Integer() {58}, New Control() {titleHost})

        ' 四个加载器行
        Dim rowsCard As OreCard = Ui.Card()
        Dim rowsHost As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 1, .BackColor = Theme.Raised}
        rowsHost.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim kinds As String() = {"forge", "neoforge", "fabric", "optifine"}
        Dim titles As String() = {"Forge", "NeoForge", "Fabric", "OptiFine"}
        Dim rh As Integer = 0
        For i As Integer = 0 To kinds.Length - 1
            Dim row As OreCard = MakeLoaderRow(titles(i), kinds(i))
            row.Dock = DockStyle.Fill
            row.Margin = New Padding(0, 0, 0, 8)
            rowsHost.RowStyles.Add(New RowStyle(SizeType.Absolute, 72))
            rowsHost.Controls.Add(row, 0, i)
            rh += 72
            _rows(kinds(i)) = row
        Next
        Dim rowsTotal As Integer = rh + 8
        rowsHost.Height = rowsTotal
        rowsCard.Controls.Add(rowsHost)

        ' 加载器版本 + 开始下载
        Dim goCard As OreCard = Ui.Card()
        _loaderVer.Items.Add("（不选加载器 = 原版）")
        _loaderVer.SelectedIndex = 0
        _loaderVer.Enabled = False
        _loaderVer.Dock = DockStyle.Fill
        _loaderVer.Margin = New Padding(0, 3, 10, 3)
        _goBtn.Dock = DockStyle.Fill
        _goBtn.Margin = New Padding(0, 3, 0, 3)
        _loaderHint.AutoSize = False
        _loaderHint.TextAlign = ContentAlignment.MiddleRight
        _loaderHint.Dock = DockStyle.Fill
        ' 标题行：左标签 + 右小字说明
        Dim headLabel As Label = Ui.Label("加载器版本", Theme.SmallFont, Theme.TextDim)
        headLabel.Dock = DockStyle.Fill
        Dim headHost As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Theme.Raised}
        headHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 110))
        headHost.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        headHost.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        headHost.Controls.Add(headLabel, 0, 0)
        headHost.Controls.Add(_loaderHint, 1, 0)
        ' 下拉与主按钮同一行：进来就能看到「开始下载」，不用先滚到底
        Dim goHost As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Theme.Raised}
        goHost.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        goHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 180))
        goHost.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        goHost.Controls.Add(_loaderVer, 0, 0)
        goHost.Controls.Add(_goBtn, 1, 0)
        AddHandler _goBtn.Click, AddressOf DoInstall
        Dim gh As Integer = FillCard(goCard, New Integer() {26, 46},
            New Control() {headHost, goHost})

        Dim rowsCardHeight As Integer = rowsTotal + rowsCard.Padding.Vertical
        Dim dcontent As TableLayoutPanel = Ui.PageTable(
            New List(Of Control)(New Control() {topCard, rowsCard, goCard}),
            New List(Of Integer)(New Integer() {th, rowsCardHeight, gh}))
        dcontent.Dock = DockStyle.Top
        ' 高度要精确：多出来的空白会被 TableLayoutPanel 塞给最后一张卡片，控件被撑大
        dcontent.Height = th + rowsCardHeight + gh + 12
        dscroll.Controls.Add(dcontent)
        _detailView.Controls.Add(dscroll)

        root.Controls.Add(_detailView)
        root.Controls.Add(_listView)
        Return root
    End Function

    ''' <summary>一个加载器行：名字 + 右侧状态（可以添加 / 无 / 已选）+ 箭头，点击选中。</summary>
    Private Function MakeLoaderRow(title As String, kind As String) As OreCard
        Dim card As OreCard = Ui.Card()
        card.Cursor = Cursors.Hand
        Dim nameLabel As Label = Ui.Label(title, Theme.H2Font, Theme.Text)
        nameLabel.AutoSize = False
        nameLabel.TextAlign = ContentAlignment.MiddleLeft
        nameLabel.SetBounds(18, 8, 220, 26)
        Dim status As Label = Ui.Label("检查中…", Theme.SmallFont, Theme.TextDimmer)
        status.AutoSize = False
        status.TextAlign = ContentAlignment.MiddleRight
        status.SetBounds(card.Width - 240, 8, 200, 26)
        Dim arrow As Label = Ui.Label("›", Theme.TitleFont, Theme.TextDim)
        arrow.AutoSize = False
        arrow.TextAlign = ContentAlignment.MiddleCenter
        arrow.SetBounds(card.Width - 40, 8, 24, 26)
        AddHandler card.Resize, Sub()
                                    status.Left = card.Width - 240
                                    arrow.Left = card.Width - 40
                                End Sub
        AddHandler card.Click, Sub() SelectLoader(kind)
        AddHandler nameLabel.Click, Sub() SelectLoader(kind)
        AddHandler status.Click, Sub() SelectLoader(kind)
        AddHandler arrow.Click, Sub() SelectLoader(kind)
        card.Controls.Add(nameLabel)
        card.Controls.Add(status)
        card.Controls.Add(arrow)
        _rowStatus(kind) = status
        Return card
    End Function

    Private Sub ShowDetail(v As JavaVersionEntry)
        Logger.Info("打开详情：" & v.Id)
        _detailVersion = v
        _chosenLoader = ""
        _detailTitle.Text = v.Id
        _loaderVer.Items.Clear()
        _loaderVer.Items.Add("（不选加载器 = 原版）")
        _loaderVer.SelectedIndex = 0
        _loaderVer.Enabled = False
        _loaderHint.Text = "不选加载器就是原版；选一个加载器会在原版基础上叠加"
        For Each kv As KeyValuePair(Of String, Label) In _rowStatus
            kv.Value.Text = "检查中…"
        Next
        _listView.Visible = False
        _detailView.Visible = True
        _detailView.BringToFront()
        UiAnim.SlideIn(_detailView, True)
        LoadLoaderAvailabilityAsync(v.Id)
    End Sub

    Private Sub ShowList()
        _detailView.Visible = False
        _listView.Visible = True
        _listView.BringToFront()
        UiAnim.SlideIn(_listView, False)
    End Sub

    ''' <summary>进入详情时并行探测四个加载器有哪些版本，填到行的右侧状态。</summary>
    ''' <summary>四种加载器并发探测，谁先回来谁先显示；单个卡住 18 秒就标「获取超时」。</summary>
    Private Async Sub LoadLoaderAvailabilityAsync(mc As String)
        Dim tasks As New List(Of Task)()
        tasks.Add(ProbeLoaderAsync("forge", JavaLoaderInstaller.GetForgeVersionsAsync(mc)))
        tasks.Add(ProbeLoaderAsync("neoforge", JavaLoaderInstaller.GetNeoForgeVersionsAsync(mc)))
        tasks.Add(ProbeLoaderAsync("fabric", JavaLoaderInstaller.GetFabricLoadersAsync(mc)))
        tasks.Add(ProbeLoaderAsync("optifine", JavaLoaderInstaller.GetOptiFineVersionsAsync(mc)))
        Await Task.WhenAll(tasks)
    End Sub

    Private Async Function ProbeLoaderAsync(kind As String, t As Task(Of List(Of String))) As Task
        Try
            Dim finished As Task = Await Task.WhenAny(t, Task.Delay(18000))
            If finished IsNot t Then
                SetRowStatusText(kind, "获取超时")
                ' 任务还在跑，观察掉异常，避免未处理异常冒到界面上
                t.ContinueWith(Sub(x)
                                   Dim ignored As AggregateException = x.Exception
                               End Sub)
                Return
            End If
            Dim list As List(Of String) = Await t
            _loaderCache(kind) = list
            SetRowStatus(kind, list)
        Catch ex As Exception
            Logger.Warn(kind & " 加载器版本获取失败：" & ex.Message)
            SetRowStatusText(kind, "获取失败")
        End Try
    End Function

    Private Sub SetRowStatusText(kind As String, text As String)
        Dim label As Label = Nothing
        If Not _rowStatus.TryGetValue(kind, label) Then Return
        label.Text = text
    End Sub

    Private _loaderCache As New Dictionary(Of String, List(Of String))()

    Private Sub SetRowStatus(kind As String, list As List(Of String))
        Dim label As Label = Nothing
        If Not _rowStatus.TryGetValue(kind, label) Then Return
        If kind = "optifine" Then
            label.Text = If(list.Count > 0, "可以添加（" & list.Count.ToString() & "）", "无")
        Else
            label.Text = If(list.Count > 0, "可以添加（" & list.Count.ToString() & "）", "无")
        End If
    End Sub

    Private Sub SelectLoader(kind As String)
        If _detailVersion Is Nothing Then Return
        If _chosenLoader = kind Then
            _chosenLoader = ""
            _loaderVer.Items.Clear()
            _loaderVer.Items.Add("（不选加载器 = 原版）")
            _loaderVer.SelectedIndex = 0
            _loaderVer.Enabled = False
            _loaderHint.Text = "已切回原版"
            Return
        End If
        Dim list As List(Of String) = Nothing
        If Not _loaderCache.TryGetValue(kind, Nothing) OrElse _loaderCache(kind) Is Nothing Then Return
        list = _loaderCache(kind)
        If list.Count = 0 Then
            _loaderHint.Text = kind & " 没有这个游戏版本的可用版本"
            Return
        End If
        _chosenLoader = kind
        _loaderVer.Items.Clear()
        For Each v As String In list
            _loaderVer.Items.Add(v)
        Next
        _loaderVer.SelectedIndex = 0
        _loaderVer.Enabled = True
        _loaderHint.Text = "已选 " & kind & "，" & list.Count.ToString() & " 个版本可选"
    End Sub

    ' ---------------- 版本卡片 ----------------
    Private Async Sub LoadManifestAsync()
        Try
            Dim list As List(Of JavaVersionEntry) = Await JavaInstaller.GetManifestAsync()
            _versions.Clear()
            _versions.AddRange(list)
            BuildVersionCards()
        Catch ex As Exception
            Logger.Warn("Mojang 清单获取失败：" & ex.Message)
            MainForm.Current.SetStatus("版本清单获取失败：" & ex.Message)
        End Try
    End Sub

    Private Function FilteredVersions() As List(Of JavaVersionEntry)
        Dim result As New List(Of JavaVersionEntry)()
        For Each v As JavaVersionEntry In _versions
            Select Case _filter.SelectedIndex
                Case 1
                    If v.Kind <> "release" Then Continue For
                Case 2
                    If v.Kind <> "snapshot" Then Continue For
                Case 3
                    If v.Kind <> "old_beta" AndAlso v.Kind <> "old_alpha" Then Continue For
            End Select
            result.Add(v)
        Next
        Return result
    End Function

    Private _filtered As New List(Of JavaVersionEntry)()

    Private Sub BuildVersionCards()
        _filtered = FilteredVersions()
        For Each c As Control In _cards.Controls
            c.Dispose()
        Next
        _cards.Controls.Clear()
        _shown = 0
        AppendCards()
    End Sub

    Private Sub AppendCards()
        Dim last As Integer = Math.Min(_shown + PageSize, _filtered.Count)
        If last <= _shown Then Return
        _cards.SuspendLayout()
        For i As Integer = _shown To last - 1
            _cards.Controls.Add(MakeVersionRow(_filtered(i)))
        Next
        _shown = last
        _cards.ResumeLayout()
        ResizeCards()
    End Sub

    ''' <summary>卡片宽度跟着可用宽度走（含滚动条），窗口拉宽时卡片一起变宽。</summary>
    Private Function CardWidth() As Integer
        Dim w As Integer = _cards.ClientSize.Width - 24
        If w < 360 Then w = 360
        Return w
    End Function

    Private Sub ResizeCards()
        Dim w As Integer = CardWidth()
        For Each c As Control In _cards.Controls
            If c.Width <> w Then c.Width = w
        Next
        ' 出现竖向滚动条后可用宽度会变窄，再收一次，避免底部冒出横向滚动条
        If _cards.HorizontalScroll.Visible Then
            w -= 20
            For Each c As Control In _cards.Controls
                c.Width = w
            Next
        End If
    End Sub

    ''' <summary>一个版本一行：版本号、类型徽标、发布日期，右侧箭头。</summary>
    Private Function MakeVersionRow(v As JavaVersionEntry) As OreCard
        Dim card As OreCard = Ui.Card()
        card.Height = 76
        card.Width = CardWidth()
        card.Margin = New Padding(0, 0, 0, 12)
        card.Cursor = Cursors.Hand

        Dim idLabel As Label = Ui.Label(v.Id, Theme.H2Font, Theme.Text)
        idLabel.AutoSize = False
        idLabel.TextAlign = ContentAlignment.MiddleLeft
        idLabel.SetBounds(20, 8, Math.Max(200, card.Width - 320), 30)

        Dim badge As New OreTag()
        ' 正式版=绿色；快照（预览版）=紫色；远古版本=蓝色
        Select Case v.Kind
            Case "release" : badge.Kind = OreTag.TagVariant.Primary
            Case "snapshot" : badge.Kind = OreTag.TagVariant.Preview
            Case Else : badge.Kind = OreTag.TagVariant.Info
        End Select
        badge.Text = KindBadge(v.Kind)
        badge.SetBounds(20, 42, 92, 22)

        Dim dateText As String = If(v.ReleaseTime.Length >= 10, v.ReleaseTime.Substring(0, 10), v.ReleaseTime)
        Dim dateLabel As Label = Ui.Label(dateText, Theme.SmallFont, Theme.TextDimmer)
        dateLabel.AutoSize = False
        dateLabel.TextAlign = ContentAlignment.MiddleLeft
        dateLabel.SetBounds(122, 42, 160, 22)

        Dim arrow As Label = Ui.Label("›", Theme.TitleFont, Theme.TextDim)
        arrow.AutoSize = False
        arrow.TextAlign = ContentAlignment.MiddleCenter
        arrow.SetBounds(card.Width - 44, 20, 24, 30)

        Dim target As JavaVersionEntry = v
        AddHandler card.Click, Sub() ShowDetail(target)
        AddHandler idLabel.Click, Sub() ShowDetail(target)
        AddHandler dateLabel.Click, Sub() ShowDetail(target)
        AddHandler arrow.Click, Sub() ShowDetail(target)
        AddHandler card.Resize, Sub()
                                    idLabel.Width = Math.Max(200, card.Width - 320)
                                    arrow.Left = card.Width - 44
                                End Sub
        card.Controls.Add(idLabel)
        card.Controls.Add(badge)
        card.Controls.Add(dateLabel)
        card.Controls.Add(arrow)
        Return card
    End Function

    Private Sub CardsScrolled(sender As Object, e As ScrollEventArgs)
        If _shown >= _filtered.Count Then Return
        Dim sv As ScrollProperties = _cards.VerticalScroll
        If sv.Value + _cards.ClientSize.Height >= sv.Maximum - 160 Then AppendCards()
    End Sub

    Private Shared Function KindBadge(kind As String) As String
        Select Case kind
            Case "release" : Return "Release"
            Case "snapshot" : Return "Snapshot"
            Case "old_beta" : Return "Beta"
            Case "old_alpha" : Return "Alpha"
            Case Else : Return kind
        End Select
    End Function

    ' ---------------- 下载 ----------------
    Private Async Sub DoInstall()
        If _busy OrElse _detailVersion Is Nothing Then Return
        Dim v As JavaVersionEntry = _detailVersion
        Dim loader As String = _chosenLoader
        Dim loaderVer As String = If(loader = "", "", Convert.ToString(_loaderVer.SelectedItem))
        If loader <> "" AndAlso (loaderVer = "" OrElse loaderVer.StartsWith("（")) Then
            MessageBox.Show("请选择加载器版本", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If

        _busy = True
        _goBtn.Enabled = False
        Dim title As String = v.Id & If(loader = "", "", " + " & loader)
        Dim task As DownloadTask = DownloadHub.Begin("Java 版 " & title, AppConfig.Current.DownloadThreads)
        ' 暂停后点「继续」走这里：换新 token 重跑同一套流程，已下好的文件会自动跳过 = 断点续传
        task.ResumeAction = Function(tok) InstallCoreAsync(v, loader, loaderVer, task, tok)
        Try
            Await InstallCoreAsync(v, loader, loaderVer, task, task.Cts.Token)
        Catch ex As OperationCanceledException
            DownloadHub.MarkPaused(task.Id)
            MainForm.Current.SetStatus("已暂停：" & task.Title)
        Catch ex As Exception
            DownloadHub.Fail(task.Id, ex.Message)
            Logger.Warn("Java 安装失败：" & ex.Message)
            MessageBox.Show("安装失败：" & ex.Message, "安装失败", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Finally
            _busy = False
            _goBtn.Enabled = True
        End Try
    End Sub

    ''' <summary>真正干活的流程：原版 → 叠加加载器。可被暂停/恢复重复调用。</summary>
    Private Async Function InstallCoreAsync(v As JavaVersionEntry, loader As String, loaderVer As String,
                                            task As DownloadTask, token As CancellationToken) As Task
        Dim title As String = v.Id & If(loader = "", "", " + " & loader)
        Dim progress As IProgress(Of JavaProgress) = New Progress(Of JavaProgress)(
            Sub(p)
                DownloadHub.Report(task.Id, p.Stage, p.Done, p.Total)
                If p.BytesTotal > 0 OrElse p.Bytes > 0 Then DownloadHub.ReportBytes(task.Id, p.Bytes, p.BytesTotal)
            End Sub)

        ' 不做「有 json 就跳过」的短路：上次可能只下了一半（只剩 jar+json），
        ' InstallAsync 本身是幂等的，已存在的文件会被逐个跳过，重跑就是一次完整性修复。
        Await JavaInstaller.InstallAsync(v, progress, token, task.Threads)
        Select Case loader
            Case "fabric"
                Await JavaLoaderInstaller.InstallFabricAsync(v.Id, loaderVer, progress, token)
            Case "forge"
                Await JavaLoaderInstaller.InstallForgeAsync("forge", v.Id, loaderVer, progress, token)
            Case "neoforge"
                Await JavaLoaderInstaller.InstallForgeAsync("neoforge", v.Id, loaderVer, progress, token)
            Case "optifine"
                Await JavaLoaderInstaller.InstallOptiFineAsync(v.Id, loaderVer, progress, token)
        End Select
        token.ThrowIfCancellationRequested()
        DownloadHub.Finish(task.Id, "Java 版 " & title)
        RefreshVersionList()
        ShowSection(SecSettings)
    End Function

    ' ---------------- 设置 / 版本管理 ----------------
    Private Function BuildSettingsSection() As Control
        Dim scroll As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep, .Padding = New Padding(16, 8, 16, 12)}

        ' ---- 账号 ----
        Dim acctCard As OreCard = Ui.Card()
        _acctLabel.AutoSize = False
        _acctLabel.TextAlign = ContentAlignment.MiddleLeft
        Dim msLogin As OreButton = Ui.Button("微软登录", OreButtonVariant.Primary, 120, 38)
        Dim extLogin As OreButton = Ui.Button("外置登录（皮肤站）", OreButtonVariant.Ghost, 180, 38)
        Dim logout As OreButton = Ui.Button("退出登录", OreButtonVariant.Ghost, 110, 38)
        AddHandler msLogin.Click, Sub() ShowMicrosoftLogin()
        AddHandler extLogin.Click, Sub() ShowExternalLogin()
        AddHandler logout.Click, Sub()
                                      MinecraftAuth.Logout()
                                      RefreshAccountStatus()
                                  End Sub
        Dim acctRow As FlowLayoutPanel = Ui.ButtonRow(msLogin, extLogin, logout)
        acctRow.WrapContents = False
        acctRow.AutoSize = False
        acctRow.Height = 52
        Dim acctHint As Label = Ui.Label("微软登录＝正版账号（拿皮肤、正版服）；外置登录＝LiteSkin 这类皮肤站；都不登录就用下面的离线名。",
                                         Theme.SmallFont, Theme.TextDimmer)
        acctHint.AutoSize = False
        acctHint.TextAlign = ContentAlignment.MiddleLeft
        Dim acctHost As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Theme.Raised}
        acctHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 54))
        acctHost.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _acctAvatar.Size = New Size(40, 40)
        _acctAvatar.SizeMode = PictureBoxSizeMode.Zoom
        _acctAvatar.BackColor = Theme.Raised
        _acctAvatar.Margin = New Padding(0, 0, 12, 0)
        _acctLabel.Dock = DockStyle.Fill
        acctHost.Controls.Add(_acctAvatar, 0, 0)
        acctHost.Controls.Add(_acctLabel, 1, 0)
        Dim ah As Integer = FillCard(acctCard, New Integer() {40, 52, 30, 56},
            New Control() {Ui.Label("Java 版账号", Theme.H2Font, Theme.Text), acctHost, acctHint, acctRow})

        Dim optCard As OreCard = Ui.Card()
        Dim save As OreButton = Ui.Button("保存设置", OreButtonVariant.Primary, 130, 40)
        AddHandler save.Click, AddressOf SaveSettings
        Dim saveRow As FlowLayoutPanel = Ui.ButtonRow(save)
        saveRow.WrapContents = False
        Dim h1 As Integer = FillCard(optCard, New Integer() {40, 74, 74, 74, 40, 52},
            New Control() {Ui.Label("启动设置", Theme.H2Font, Theme.Text), _memory, _jvmArgs, _player, _isolate, saveRow})

        Dim verCard As OreCard = Ui.Card()
        Dim t As Label = Ui.Label("版本管理", Theme.H2Font, Theme.Text)
        t.Dock = DockStyle.Top : t.Height = 34
        Dim refresh As OreButton = Ui.Button("刷新", OreButtonVariant.Ghost, 90, 32)
        refresh.Dock = DockStyle.Top
        AddHandler refresh.Click, Sub() RefreshVersionList()
        _verList.Dock = DockStyle.Fill
        _verList.AutoScroll = True
        _verList.FlowDirection = FlowDirection.TopDown
        _verList.WrapContents = False
        _verList.BackColor = Theme.Deep
        verCard.Controls.Add(_verList)
        verCard.Controls.Add(refresh)
        verCard.Controls.Add(t)

        Dim runCard As OreCard = BuildRuntimeCard()
        Dim rh As Integer = FillCard(runCard, New Integer() {40, 30, 28, 74, 44, 48, 26},
            New Control() {Ui.Label("Java 运行时", Theme.H2Font, Theme.Text), _runtimeInfo, _javaPathLabel,
                           _javaPathInput, _javaPathRow, _installRow,
                           Ui.Label("已经装过 Java 就选目录或粘贴路径直接复用；没有才需要下载。", Theme.SmallFont, Theme.TextDimmer)})

        Dim content As TableLayoutPanel = Ui.PageTable(
            New List(Of Control)(New Control() {acctCard, optCard, runCard, verCard}),
            New List(Of Integer)(New Integer() {ah + 44, h1 + 44, rh + 44, 420}))
        content.Dock = DockStyle.Top
        content.Height = ah + h1 + rh + 720
        scroll.Controls.Add(content)
        Return scroll
    End Function

    Private ReadOnly _runtimeRow As New FlowLayoutPanel()
    Private ReadOnly _installRow As New FlowLayoutPanel()
    Private ReadOnly _javaPathRow As New FlowLayoutPanel()
    Private ReadOnly _javaPathInput As OreTextField = Ui.Field("Java 路径（可粘贴 JDK 目录或 java.exe；留空 = 自动）", "")
    Private ReadOnly _jdkKind As New OreSelect()

    ''' <summary>
    ''' 「Java 运行时」卡片：检测结果 / 手动指定已有 JDK（选择文件、选择文件夹、直接粘贴路径）/
    ''' 安装新的 JRE（官方，够玩）或 JDK（Adoptium，开发用）。
    ''' </summary>
    Private Function BuildRuntimeCard() As OreCard
        Dim card As OreCard = Ui.Card()
        _runtimeInfo.AutoSize = False
        _runtimeInfo.TextAlign = ContentAlignment.MiddleLeft
        _javaPathLabel.AutoSize = False
        _javaPathLabel.TextAlign = ContentAlignment.MiddleLeft

        _javaPathInput.TextValue = AppConfig.Current.JavaPath
        Dim applyPath As OreButton = Ui.Button("应用路径", OreButtonVariant.Secondary, 110, 38)
        AddHandler applyPath.Click, Sub() ApplyJavaPath(_javaPathInput.TextValue)

        _runtimePick.Width = 130
        _runtimePick.Height = 40
        If _runtimePick.Items.Count = 0 Then
            _runtimePick.Items.AddRange(New Object() {"Java 8", "Java 17", "Java 21", "Java 25"})
            ' 默认挑最新的：用户主动装 JDK 时一般是想要新版本
            _runtimePick.SelectedIndex = 3
        End If
        _jdkKind.Width = 230
        _jdkKind.Height = 40
        If _jdkKind.Items.Count = 0 Then
            _jdkKind.Items.AddRange(New Object() {"JRE（官方，体积小，够玩）", "JDK（Adoptium，含开发工具）"})
            _jdkKind.SelectedIndex = 0
        End If

        ' 第二排：复用已有 Java
        Dim pickFile As OreButton = Ui.Button("选择 java.exe…", OreButtonVariant.Ghost, 150, 38)
        AddHandler pickFile.Click, Sub() PickJavaExe()
        Dim pickFolder As OreButton = Ui.Button("选择 JDK 文件夹…", OreButtonVariant.Ghost, 170, 38)
        AddHandler pickFolder.Click, Sub() PickJavaFolder()
        Dim autoBtn As OreButton = Ui.Button("改回自动", OreButtonVariant.Ghost, 110, 38)
        AddHandler autoBtn.Click, Sub()
                                      AppConfig.Current.JavaPath = ""
                                      AppConfig.Current.Save()
                                      JavaEnv.Invalidate()
                                      _javaPathInput.TextValue = ""
                                      RefreshRuntimeInfoAsync()
                                  End Sub
        BuildRow(_javaPathRow, applyPath, pickFile, pickFolder, autoBtn)

        ' 第三排：安装新的
        Dim dl As OreButton = Ui.Button("下载并安装", OreButtonVariant.Secondary, 130, 40)
        AddHandler dl.Click, Sub() DownloadRuntimeAsync()
        Dim rescan As OreButton = Ui.Button("重新检测", OreButtonVariant.Ghost, 110, 40)
        AddHandler rescan.Click, Sub() RefreshRuntimeInfoAsync()
        BuildRow(_installRow, _runtimePick, _jdkKind, dl, rescan)

        Return card
    End Function

    Private Shared Sub BuildRow(row As FlowLayoutPanel, ParamArray items As Control())
        row.Controls.Clear()
        row.FlowDirection = FlowDirection.LeftToRight
        row.WrapContents = False
        row.AutoSize = False
        row.Dock = DockStyle.Fill
        row.BackColor = Theme.Raised
        For Each c As Control In items
            row.Controls.Add(c)
        Next
    End Sub

    ''' <summary>把用户填的路径（目录或 exe）落成配置；无效就提示。</summary>
    Private Sub ApplyJavaPath(raw As String)
        Dim text As String = If(raw, "").Trim().Trim(""""c)
        If text = "" Then
            AppConfig.Current.JavaPath = ""
            AppConfig.Current.Save()
            JavaEnv.Invalidate()
            MainForm.Current.SetStatus("Java 路径已改回自动")
            RefreshRuntimeInfoAsync()
            Return
        End If
        Dim exe As String = NormalizeJavaPath(text)
        If exe = "" Then
            MessageBox.Show("这个路径下没找到 bin\java.exe 或 bin\javaw.exe，请选 JDK 的安装目录（例如 D:\JDK21）或直接选 java.exe。",
                            "Java 路径", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        Dim rt As JavaRuntime = JavaEnv.Probe(exe)
        If rt Is Nothing Then
            MessageBox.Show("这个文件跑 `-version` 读不出主版本号，可能不是 Java 可执行文件。",
                            "Java 路径", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        AppConfig.Current.JavaPath = exe
        AppConfig.Current.Save()
        JavaEnv.Invalidate()
        _javaPathInput.TextValue = exe
        MainForm.Current.SetStatus("已指定 Java " & rt.Major.ToString() & "：" & exe)
        RefreshRuntimeInfoAsync()
    End Sub

    ''' <summary>目录 → 里面的 javaw.exe；已经是 exe 就原样返回。</summary>
    Private Shared Function NormalizeJavaPath(path As String) As String
        Try
            If IO.File.Exists(path) Then Return path
            If IO.Directory.Exists(path) Then
                For Each name As String In New String() {"javaw.exe", "java.exe"}
                    Dim f As String = IO.Path.Combine(path, "bin", name)
                    If IO.File.Exists(f) Then Return f
                    Dim g As String = IO.Path.Combine(path, name)
                    If IO.File.Exists(g) Then Return g
                Next
                ' 选的是上一级（比如 D:\Java），里面可能只有一个 jdk-21 子目录
                For Each subDir As String In IO.Directory.GetDirectories(path)
                    For Each name As String In New String() {"javaw.exe", "java.exe"}
                        Dim f As String = IO.Path.Combine(subDir, "bin", name)
                        If IO.File.Exists(f) Then Return f
                    Next
                Next
            End If
        Catch
        End Try
        Return ""
    End Function

    ''' <summary>选一个现成的 java.exe / javaw.exe 并记下来。</summary>
    Private Sub PickJavaExe()
        Using dlg As New OpenFileDialog()
            dlg.Title = "选择 java.exe（javaw.exe 也可以）"
            dlg.Filter = "Java 可执行文件|java.exe;javaw.exe|所有文件|*.*"
            Dim cur As String = AppConfig.Current.JavaPath
            If cur <> "" AndAlso IO.File.Exists(cur) Then dlg.FileName = cur
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
            ApplyJavaPath(dlg.FileName)
        End Using
    End Sub

    ''' <summary>直接选 JDK 目录（比找 bin\javaw.exe 省事）。</summary>
    Private Sub PickJavaFolder()
        Using dlg As New FolderBrowserDialog()
            dlg.Description = "选择 JDK / JRE 的安装目录（含 bin 的那一层）"
            Dim cur As String = AppConfig.Current.JavaPath
            If cur <> "" AndAlso IO.File.Exists(cur) Then dlg.SelectedPath = IO.Path.GetDirectoryName(IO.Path.GetDirectoryName(cur))
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
            ApplyJavaPath(dlg.SelectedPath)
        End Using
    End Sub

    ''' <summary>检测系统 Java 与已下载运行时（跑 java -version 比较慢，放后台线程）。</summary>
    Friend Sub RefreshRuntimeInfoAsync()
        Dim ignored As Threading.Tasks.Task = Threading.Tasks.Task.Run(
            Sub()
                Dim parts As New List(Of String)()
                Dim seenMajor As New HashSet(Of Integer)()
                Try
                    Dim found As New List(Of JavaRuntime)(JavaEnv.Scan())
                    ' 新版本排前面，方便一眼看到最新的
                    found.Sort(Function(a, b) b.Major.CompareTo(a.Major))
                    For Each j As JavaRuntime In found
                        If seenMajor.Add(j.Major) Then parts.Add("系统 Java " & j.Major.ToString())
                    Next
                Catch
                End Try
                Try
                    For Each c As String In JavaRuntimeInstaller.Installed()
                        parts.Add(c.Replace("java-runtime-", "内置 ") & "（已下载）")
                    Next
                Catch
                End Try
                Try
                    For Each m As Integer In New Integer() {25, 21, 17, 8}
                        If JdkInstaller.InstalledPath(m) <> "" Then parts.Add("JDK " & m.ToString() & "（已安装）")
                    Next
                Catch
                End Try
                Dim text As String
                If parts.Count = 0 Then
                    text = "没有检测到 Java：安装或启动时会自动下载一份，也可以点右边按钮现在下"
                Else
                    text = "已就绪：" & String.Join("、", parts.ToArray())
                End If
                Dim manual As String = AppConfig.Current.JavaPath
                Dim pathText As String = If(manual = "", "Java 路径：自动（系统扫描 → 内置运行时 → 按需下载）",
                                            "Java 路径：手动指定 " & manual)
                Try
                    If Not _runtimeInfo.IsDisposed Then
                        _runtimeInfo.BeginInvoke(New Action(Sub()
                                                                _runtimeInfo.Text = text
                                                                _javaPathLabel.Text = pathText
                                                            End Sub))
                    End If
                Catch
                End Try
            End Sub)
    End Sub

    ''' <summary>按下拉里的主版本下一份官方 JRE（进度进全局下载条）。</summary>
    Private Async Sub DownloadRuntimeAsync()
        Dim major As Integer = 25
        Select Case _runtimePick.SelectedIndex
            Case 0 : major = 8
            Case 1 : major = 17
            Case 2 : major = 21
            Case Else : major = 25
        End Select
        Dim wantJdk As Boolean = (_jdkKind.SelectedIndex = 1)

        If wantJdk Then
            If JdkInstaller.InstalledPath(major) <> "" Then
                If MessageBox.Show("已经装过 JDK " & major.ToString() & " 了，要重新下载覆盖吗？",
                                   "安装 JDK", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
            End If
        Else
            Dim reqCheck As New JavaRequirement With {.Major = major, .Component = JavaRuntimeInstaller.ComponentForMajor(major)}
            If JavaRuntimeInstaller.Bundled(reqCheck.Component) <> "" Then
                If MessageBox.Show("已经有一份 Java " & major.ToString() & " 运行时了，要重新下载覆盖吗？",
                                   "Java 运行时", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
            End If
        End If

        Dim title As String = If(wantJdk, "JDK ", "Java ") & major.ToString() & If(wantJdk, "", " 运行时")
        Dim task As DownloadTask = DownloadHub.Begin(title)
        Dim taskId As String = task.Id
        Dim prog As IProgress(Of JavaProgress) = New Progress(Of JavaProgress)(
            Sub(p) DownloadHub.Report(taskId, p.Stage, p.Done, p.Total))
        Try
            Dim exePath As String
            If wantJdk Then
                exePath = Await JdkInstaller.EnsureAsync(major, prog, CancellationToken.None)
                ' 刚装好的 JDK 直接设为当前使用，省得用户再点一次
                AppConfig.Current.JavaPath = exePath
                AppConfig.Current.Save()
                JavaEnv.Invalidate()
                _javaPathInput.TextValue = exePath
            Else
                Dim req As New JavaRequirement With {.Major = major, .Component = JavaRuntimeInstaller.ComponentForMajor(major)}
                exePath = Await JavaRuntimeInstaller.EnsureAsync(req, prog, CancellationToken.None)
            End If
            DownloadHub.Finish(taskId, title)
            MainForm.Current.SetStatus(title & " 已就绪：" & exePath)
            RefreshRuntimeInfoAsync()
        Catch ex As Exception
            DownloadHub.Remove(taskId)
            MessageBox.Show("下载失败：" & ex.Message, If(wantJdk, "安装 JDK", "Java 运行时"),
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Sub

    Private Sub ShowMicrosoftLogin()
        Using f As New MicrosoftLoginForm()
            f.ShowDialog(Me)
        End Using
        RefreshAccountStatus()
    End Sub

    Private Sub ShowExternalLogin()
        Using f As New ExternalLoginForm()
            f.ShowDialog(Me)
        End Using
        RefreshAccountStatus()
    End Sub

    ''' <summary>刷新「Java 版账号」那行状态文案。</summary>
    Friend Sub RefreshAccountStatus()
        If _acctLabel Is Nothing Then Return
        If _acctLabel.InvokeRequired Then
            _acctLabel.BeginInvoke(New Action(AddressOf RefreshAccountStatus))
            Return
        End If
        _acctLabel.Text = MinecraftAuth.StatusText()
        ' 登录了就用账号的皮肤；没登录按输入框里的离线名算
        Dim key As String
        If MinecraftAuth.SignedIn Then
            key = SkinService.CurrentKey()
        Else
            key = If(String.IsNullOrWhiteSpace(_player.TextValue), MinecraftAuth.Current.Name, _player.TextValue.Trim())
        End If
        Dim ignored As Task = LoadAccountAvatarAsync(key)
    End Sub

    Private Async Function LoadAccountAvatarAsync(key As String) As Task
        Try
            Dim img As Drawing.Image = Await SkinService.LoadHeadAsync(key)
            If img Is Nothing OrElse Me.IsDisposed Then Return
            Dim rounded As Drawing.Image = SkinService.RoundImage(img, 40, 6)
            If _acctAvatar.InvokeRequired Then
                _acctAvatar.BeginInvoke(New Action(Sub()
                                                       If Not _acctAvatar.IsDisposed Then _acctAvatar.Image = rounded
                                                   End Sub))
            Else
                _acctAvatar.Image = rounded
            End If
        Catch
        End Try
    End Function

    Private Sub SaveSettings()
        AppConfig.Current.JavaMaxMemory = _memory.TextValue.Trim()
        AppConfig.Current.JavaJvmArgs = _jvmArgs.TextValue.Trim()
        AppConfig.Current.JavaPlayerName = _player.TextValue.Trim()
        AppConfig.Current.JavaIsolation = _isolate.Checked
        AppConfig.Current.Save()
        MainForm.Current.SetStatus("启动设置已保存")
    End Sub

    Private Sub RefreshVersionList()
        _verList.SuspendLayout()
        For Each c As Control In _verList.Controls
            c.Dispose()
        Next
        _verList.Controls.Clear()
        Dim list As List(Of String) = JavaInstaller.InstalledVersions()
        If list.Count = 0 Then
            Dim empty As Label = Ui.Label("还没有安装任何版本，先去「下载 MC」装一个", Theme.BodyFont, Theme.TextDim)
            empty.AutoSize = False
            empty.Height = 40
            empty.Width = 520
            _verList.Controls.Add(empty)
            _verList.ResumeLayout()
            Return
        End If
        Dim w As Integer = Math.Max(420, _verList.ClientSize.Width - 24)
        For Each id As String In list
            Dim card As OreCard = Ui.Card()
            card.Width = w
            card.Height = 96
            card.Margin = New Padding(0, 0, 0, 10)
            Dim name As Label = Ui.Label(id, Theme.TitleFont, Theme.Text)
            name.SetBounds(18, 12, w - 40, 34)
            Dim start As OreButton = Ui.Button("启动", OreButtonVariant.Primary, 92, 34)
            start.SetBounds(18, 52, 92, 34)
            Dim folder As OreButton = Ui.Button("打开目录", OreButtonVariant.Ghost, 110, 34)
            folder.SetBounds(118, 52, 110, 34)
            Dim del As OreButton = Ui.Button("删除", OreButtonVariant.Destructive, 90, 34)
            del.SetBounds(236, 52, 90, 34)
            Dim vid As String = id
            AddHandler start.Click, Sub() DoLaunchVersion(vid)
            AddHandler folder.Click, Sub() ShellRunner.Open(JavaInstaller.VersionDir(vid))
            AddHandler del.Click, Sub() DeleteVersion(vid)
            card.Controls.Add(name)
            card.Controls.Add(start)
            card.Controls.Add(folder)
            card.Controls.Add(del)
            _verList.Controls.Add(card)
        Next
        _verList.ResumeLayout()
    End Sub

    Private Async Sub DoLaunchVersion(id As String)
        Dim name As String = If(String.IsNullOrWhiteSpace(AppConfig.Current.JavaPlayerName), "Steve", AppConfig.Current.JavaPlayerName)
        MainForm.Current.SetStatus("正在检查 Java 运行时 …")
        Dim r As JavaLaunchResult = Await JavaLauncher.LaunchAsync(id, name)
        MainForm.Current.SetStatus(r.Message)
        If Not r.Success Then MessageBox.Show(r.Message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning)
    End Sub

    Private Sub DeleteVersion(id As String)
        If MessageBox.Show("删除版本 " & id & " 及其文件？", "删除版本", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) <> DialogResult.Yes Then Return
        Try
            Dim dir As String = JavaInstaller.VersionDir(id)
            If Directory.Exists(dir) Then InstallerCleanup.UninstallThenDelete(dir)
            RefreshVersionList()
            MainForm.Current.SetStatus("已删除 " & id)
        Catch ex As Exception
            MessageBox.Show("删除失败：" & ex.Message, "删除失败", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Sub

    Private Function BuildPlaceholder(title As String, desc As String) As Control
        Dim p As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(16)}
        Dim card As OreCard = Ui.Card()
        card.Dock = DockStyle.Top
        card.Height = 160
        Dim t As Label = Ui.Label(title, Theme.H2Font, Theme.Text)
        t.Dock = DockStyle.Top : t.Height = 36
        Dim d As Label = Ui.Label(desc, Theme.BodyFont, Theme.TextDim)
        d.Dock = DockStyle.Top : d.Height = 40
        card.Controls.Add(d)
        card.Controls.Add(t)
        p.Controls.Add(card)
        Return p
    End Function

    Private Function FillCard(card As OreCard, heights As Integer(), controls As Control()) As Integer
        Dim t As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 1, .BackColor = Theme.Raised}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim total As Integer = 0
        For i As Integer = 0 To controls.Length - 1
            t.RowStyles.Add(New RowStyle(SizeType.Absolute, heights(i)))
            controls(i).Dock = DockStyle.Fill
            t.Controls.Add(controls(i), 0, i)
            total += heights(i)
        Next
        card.Controls.Add(t)
        ' 卡片自身有上下内边距（20/18），只返回内容高会让调用方把卡片压矮，字被裁一半
        Return total + card.Padding.Vertical
    End Function

    ' ---------------- 皮肤 / 披风 ----------------

    Private Function BuildSkinSection() As Control
        Dim root As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(16, 8, 16, 12)}

        ' 左：3D 预览
        Dim leftCard As OreCard = Ui.Card()
        leftCard.Dock = DockStyle.Fill
        leftCard.Margin = New Padding(0, 0, 12, 0)
        _skinModel.Dock = DockStyle.Fill
        leftCard.Controls.Add(_skinModel)

        ' 右：信息 + 操作
        Dim rightCard As OreCard = Ui.Card()
        _skinNameL.AutoSize = False
        _skinMetaL.AutoSize = False
        _skinVariant.Items.AddRange(New Object() {"Classic（Steve 粗手臂）", "Slim（Alex 细手臂）"})
        _skinVariant.SelectedIndex = 0
        _skinStatusL.AutoSize = False
        _skinStatusL.TextAlign = ContentAlignment.TopLeft

        Dim pick As OreButton = Ui.Button("选择皮肤文件…", OreButtonVariant.Ghost, 150, 38)
        Dim upload As OreButton = Ui.Button("上传到正版账号", OreButtonVariant.Primary, 160, 38)
        Dim setLocal As OreButton = Ui.Button("设为本地皮肤", OreButtonVariant.Secondary, 130, 38)
        Dim resetSkin As OreButton = Ui.Button("恢复默认", OreButtonVariant.Ghost, 110, 38)
        Dim applyCape As OreButton = Ui.Button("应用披风", OreButtonVariant.Ghost, 110, 38)
        Dim resetView As OreButton = Ui.Button("重置视角", OreButtonVariant.Ghost, 100, 38)
        AddHandler pick.Click, Sub() PickSkinFile()
        AddHandler upload.Click, Sub() UploadSkinAsync()
        AddHandler setLocal.Click, Sub() UseLocalSkin()
        AddHandler resetSkin.Click, Sub() ResetSkinAsync()
        AddHandler applyCape.Click, Sub() ApplyCapeAsync()
        AddHandler resetView.Click, Sub() _skinModel.ResetView()

        Dim row1 As TableLayoutPanel = TwoButtons(pick, upload)
        Dim row2 As TableLayoutPanel = TwoButtons(setLocal, resetSkin)
        Dim row3 As TableLayoutPanel = TwoButtons(applyCape, resetView)

        Dim capeHint As Label = Ui.Label("微软账号只能切换「已拥有」的披风；换披风请去官方或皮肤站", Theme.SmallFont, Theme.TextDimmer)
        capeHint.AutoSize = False

        Dim h As Integer = FillCard(rightCard, New Integer() {40, 30, 24, 30, 48, 50, 50, 30, 48, 50, 44},
            New Control() {Ui.Label("皮肤 / 披风", Theme.H2Font, Theme.Text), _skinNameL, _skinMetaL,
                           Ui.Label("模型（上传 / 本地预览时生效）", Theme.SmallFont, Theme.TextDim), _skinVariant,
                           row1, row2, Ui.Label("披风", Theme.SmallFont, Theme.TextDim), _skinCapeSel, row3,
                           _skinStatusL})

        Dim split As TableLayoutPanel = Ui.SplitTable(leftCard, rightCard, 460)
        Dim scroll As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep}
        split.Height = Math.Max(h + 40, 520)
        scroll.Controls.Add(split)
        root.Controls.Add(scroll)
        Return root
    End Function

    Private Shared Function TwoButtons(a As Control, b As Control) As TableLayoutPanel
        Dim t As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Theme.Raised}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        a.Dock = DockStyle.Fill
        b.Dock = DockStyle.Fill
        a.Margin = New Padding(0, 2, 6, 2)
        b.Margin = New Padding(6, 2, 0, 2)
        t.Controls.Add(a, 0, 0)
        t.Controls.Add(b, 1, 0)
        Return t
    End Function

    ''' <summary>读取当前账号的皮肤：微软/外置走接口，离线走本地文件或皮肤站默认皮。</summary>
    Private Async Sub LoadSkin()
        If _skinLoading Then Return
        _skinLoading = True
        _skinStatusL.Text = "正在读取皮肤…"
        Try
            Dim acct As JavaAccount = MinecraftAuth.Current
            _skinNameL.Text = acct.Name
            _skinMetaL.Text = acct.StatusText
            _skinInfo = Nothing
            Dim tex As SkinTexture = Nothing

            If acct.IsMicrosoft OrElse acct.IsExternal Then
                _skinInfo = Await SkinApi.GetProfileAsync(Threading.CancellationToken.None)
            End If
            If _skinInfo IsNot Nothing AndAlso _skinInfo.SkinUrl <> "" Then
                Dim bytes As Byte() = Await SkinApi.DownloadImageAsync(_skinInfo.SkinUrl, Threading.CancellationToken.None)
                If bytes IsNot Nothing Then tex = SkinTexture.FromBytes(bytes)
                If tex IsNot Nothing Then tex.Slim = _skinInfo.Slim
                Dim active As SkinCape = Nothing
                For Each c As SkinCape In _skinInfo.Capes
                    If c.Active Then active = c
                Next
                If active IsNot Nothing Then
                    Dim cb As Byte() = Await SkinApi.DownloadImageAsync(active.Url, Threading.CancellationToken.None)
                    If cb IsNot Nothing Then
                        Using ms As New IO.MemoryStream(cb)
                            _skinModel.CapeImage = New Bitmap(ms)
                        End Using
                    End If
                Else
                    _skinModel.CapeImage = Nothing
                End If
            Else
                tex = SkinApi.LoadLocalSkin()
                If tex Is Nothing Then
                    Dim bytes As Byte() = Await SkinService.LoadRemoteSkinAsync(acct.Name)
                    If bytes IsNot Nothing Then tex = SkinTexture.FromBytes(bytes)
                End If
                If tex Is Nothing Then
                    Dim fallback As Byte() = Await SkinService.LoadRemoteSkinAsync("Steve")
                    If fallback IsNot Nothing Then tex = SkinTexture.FromBytes(fallback)
                End If
                _skinModel.CapeImage = Nothing
            End If

            If tex Is Nothing Then
                _skinStatusL.Text = "读不到皮肤贴图（网络或账号问题），可以点「选择皮肤文件」手动指定"
            Else
                _skinModel.Skin = tex
                _skinVariant.SelectedIndex = If(tex.Slim, 1, 0)
                _skinStatusL.Text = "皮肤已载入：" & tex.Pixels.Width & "×" & tex.Pixels.Height &
                                    If(tex.Legacy, "（旧版格式）", "") & If(tex.Slim, " · Slim", " · Classic")
            End If
            BuildCapeList()
        Catch ex As Exception
            Logger.Warn("加载皮肤失败：" & ex.Message)
            _skinStatusL.Text = "加载皮肤失败：" & ex.Message
        Finally
            _skinLoading = False
        End Try
    End Sub

    Private Sub BuildCapeList()
        _skinCapeSel.Items.Clear()
        _skinCapeSel.Items.Add("不使用披风")
        If _skinInfo IsNot Nothing Then
            For Each c As SkinCape In _skinInfo.Capes
                _skinCapeSel.Items.Add(If(c.CapeAlias <> "", c.CapeAlias, "披风 " & c.Id.Substring(0, Math.Min(6, c.Id.Length))) &
                                       If(c.Active, "（当前）", ""))
            Next
        End If
        _skinCapeSel.SelectedIndex = 0
        If _skinInfo IsNot Nothing Then
            For i As Integer = 0 To _skinInfo.Capes.Count - 1
                If _skinInfo.Capes(i).Active Then _skinCapeSel.SelectedIndex = i + 1
            Next
        End If
    End Sub

    Private Sub PickSkinFile()
        Dim path As String = Ui.PickFile("皮肤图片|*.png|全部文件|*.*", "")
        If path = "" Then Return
        Try
            Dim tex As SkinTexture = SkinTexture.FromFile(path)
            If tex Is Nothing Then Return
            _skinPickedFile = path
            tex.Slim = (_skinVariant.SelectedIndex = 1)
            _skinModel.Skin = tex
            _skinStatusL.Text = "已选择 " & IO.Path.GetFileName(path) & "，点「上传到正版账号」或「设为本地皮肤」生效"
        Catch ex As Exception
            _skinStatusL.Text = ex.Message
        End Try
    End Sub

    Private Async Sub UploadSkinAsync()
        If _skinPickedFile = "" Then
            _skinStatusL.Text = "先点「选择皮肤文件…」挑一张 64×64 或 64×32 的 PNG"
            Return
        End If
        _skinStatusL.Text = "正在上传…"
        Try
            Dim text As String = Await SkinApi.UploadSkinAsync(_skinPickedFile, _skinVariant.SelectedIndex = 1,
                                                                Threading.CancellationToken.None)
            _skinStatusL.Text = text
            LoadSkin()
        Catch ex As Exception
            _skinStatusL.Text = ex.Message
        End Try
    End Sub

    Private Sub UseLocalSkin()
        If _skinPickedFile = "" Then
            _skinStatusL.Text = "先选择一张皮肤文件"
            Return
        End If
        Try
            SkinApi.SaveLocalSkin(_skinPickedFile)
            _skinStatusL.Text = "已保存为本地皮肤（离线启动时预览用）"
            LoadSkin()
        Catch ex As Exception
            _skinStatusL.Text = ex.Message
        End Try
    End Sub

    Private Async Sub ResetSkinAsync()
        _skinStatusL.Text = "正在恢复默认皮肤…"
        Try
            If MinecraftAuth.SignedIn AndAlso MinecraftAuth.Current.IsMicrosoft Then
                _skinStatusL.Text = Await SkinApi.ResetSkinAsync(Threading.CancellationToken.None)
            Else
                Try
                    If IO.File.Exists(SkinApi.LocalSkinFile) Then IO.File.Delete(SkinApi.LocalSkinFile)
                Catch
                End Try
                _skinStatusL.Text = "已清除本地皮肤"
            End If
            LoadSkin()
        Catch ex As Exception
            _skinStatusL.Text = ex.Message
        End Try
    End Sub

    ''' <summary>调试端口用：固定 3D 预览角度，方便截图核对。</summary>
    Friend Sub DebugSetSkinView(angleY As Double, angleX As Double)
        _skinModel.AutoSpin = False
        _skinModel.SetView(angleY, angleX)
    End Sub

    Private Async Sub ApplyCapeAsync()
        If _skinInfo Is Nothing OrElse _skinInfo.Capes.Count = 0 Then
            _skinStatusL.Text = "这个账号没有可切换的披风（微软只允许切换已拥有的披风）"
            Return
        End If
        Dim idx As Integer = _skinCapeSel.SelectedIndex - 1
        If idx < 0 OrElse idx >= _skinInfo.Capes.Count Then
            _skinStatusL.Text = "选一个披风再点应用"
            Return
        End If
        Try
            _skinStatusL.Text = Await SkinApi.SetCapeAsync(_skinInfo.Capes(idx).Id, Threading.CancellationToken.None)
            LoadSkin()
        Catch ex As Exception
            _skinStatusL.Text = ex.Message
        End Try
    End Sub

    Public Sub ShowSection(index As Integer)
        Dim previous As Integer = _sectionIndex
        _sectionIndex = index
        For i As Integer = 0 To _nav.Count - 1
            _nav(i).Kind = If(i = index, OreButtonVariant.Primary, OreButtonVariant.Ghost)
        Next
        For i As Integer = 0 To _sections.Length - 1
            _sections(i).Visible = (i = index)
        Next
        _sections(index).BringToFront()
        If index = SecSettings Then
            RefreshVersionList()
            RefreshRuntimeInfoAsync()
        End If
        If index = SecDownload Then ShowList()
        If index = SecSkin Then LoadSkin()
    End Sub

    Public Sub OnActivated() Implements IPageActivated.OnActivated
        If _versions.Count = 0 Then LoadManifestAsync()
        If _firstShow Then
            _firstShow = False
            ShowSection(SecDownload)
        End If
        RefreshVersionList()
        RefreshAccountStatus()
        ' 微软令牌只剩不到 5 分钟时顺手续期，用户点启动时不用等
        Dim ignored As Task = MinecraftAuth.RefreshIfNeededAsync()
    End Sub

    ''' <summary>下载完成后由主窗调用：切到版本管理。</summary>
    Public Sub ShowVersions()
        ShowSection(SecSettings)
    End Sub

    ' ---------------- 调试端口用（脚本核对界面，不动鼠标） ----------------

    Friend Function DebugVersionIds() As List(Of String)
        Dim ids As New List(Of String)()
        For Each v As JavaVersionEntry In _versions
            ids.Add(v.Id)
        Next
        Return ids
    End Function

    Friend Function DebugState() As Dictionary(Of String, Object)
        Dim names As String() = {"下载 MC", "整合包", "模组", "设置 / 版本管理"}
        Dim d As New Dictionary(Of String, Object)()
        d("section") = _sectionIndex
        d("sectionName") = names(Math.Max(0, Math.Min(names.Length - 1, _sectionIndex)))
        d("versionsTotal") = _versions.Count
        d("versionsShown") = _shown
        d("filterIndex") = _filter.SelectedIndex
        d("listVisible") = _listView.Visible
        d("detailVisible") = _detailView.Visible
        d("detailVersion") = If(_detailVersion Is Nothing, "", _detailVersion.Id)
        d("detailTitle") = _detailTitle.Text
        d("chosenLoader") = _chosenLoader
        d("loaderOptionCount") = _loaderVer.Items.Count
        d("loaderHint") = _loaderHint.Text
        d("busy") = _busy
        Dim statuses As New List(Of String)()
        For Each kv As KeyValuePair(Of String, Label) In _rowStatus
            statuses.Add(kv.Key & "=" & kv.Value.Text)
        Next
        d("loaderStatus") = String.Join(";", statuses.ToArray())
        Return d
    End Function

    ''' <summary>直接进某个版本的详情页（等价于点这张卡片），返回是否找到。</summary>
    Friend Function DebugOpenVersion(id As String) As Boolean
        For Each v As JavaVersionEntry In _versions
            If String.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase) Then
                ShowSection(SecDownload)
                ShowDetail(v)
                Return True
            End If
        Next
        Return False
    End Function

    Friend Sub DebugShowList()
        ShowSection(SecDownload)
        ShowList()
    End Sub

    ''' <summary>调试端口用：直接启动某个已安装版本，返回结果描述。</summary>
    Friend Function DebugLaunch(id As String) As String
        Dim name As String = If(String.IsNullOrWhiteSpace(AppConfig.Current.JavaPlayerName), "Steve", AppConfig.Current.JavaPlayerName)
        Dim r As JavaLaunchResult = JavaLauncher.Launch(id, name)
        Return r.Message & If(r.CommandLine <> "", " | cmd=" & r.CommandLine, "")
    End Function

    ''' <summary>不起界面操作直接开装，加载器可留空。</summary>
    Friend Sub DebugInstall(id As String, loader As String)
        Dim target As JavaVersionEntry = Nothing
        For Each v As JavaVersionEntry In _versions
            If String.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase) Then target = v
        Next
        If target Is Nothing Then Throw New Exception("版本清单里没有 " & id)
        ShowSection(SecDownload)
        ShowDetail(target)
        If loader <> "" Then
            Dim list As List(Of String) = Nothing
            If _loaderCache.TryGetValue(loader, list) AndAlso list IsNot Nothing AndAlso list.Count > 0 Then
                _chosenLoader = loader
                _loaderVer.Items.Clear()
                For Each s As String In list
                    _loaderVer.Items.Add(s)
                Next
                _loaderVer.SelectedIndex = 0
                _loaderVer.Enabled = True
            End If
        End If
        DoInstall()
    End Sub

End Class
