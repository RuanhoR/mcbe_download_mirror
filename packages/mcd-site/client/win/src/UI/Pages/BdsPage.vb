' BDS 服务器页：版本列表 → 移动云盘预签名直链 → 解压成独立数据目录 → 多实例启停 / 端口。
Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

Friend Class BdsPage
    Inherits UserControl

    Private ReadOnly _search As OreTextField = Ui.Field("搜索版本", "")
    Private ReadOnly _list As New OreListView()
    Private ReadOnly _instances As New OreListView()
    Private ReadOnly _root As OreTextField
    Private ReadOnly _port As OreTextField = Ui.Field("server-port（每个实例用不同端口即可并行）", "19132")
    Private ReadOnly _max As OreTextField = Ui.Field("max-players", "10")
    Private ReadOnly _name As OreTextField = Ui.Field("实例名称", "")
    Private ReadOnly _log As TextBox = Ui.LogBox(120)
    Private ReadOnly _progress As OreProgress = Ui.Progress()
    Private _versions As New List(Of BdsVersion)()
    Private ReadOnly _filtered As New List(Of BdsVersion)()
    Private _selected As BdsVersion = Nothing
    Private _shown As Integer = 0
    Private Const PageSize As Integer = 60
    Private ReadOnly _cards As New FlowLayoutPanel()
    Private ReadOnly _listHint As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)
    Private _listView As Panel = Nothing
    Private _detailView As Panel = Nothing
    Private ReadOnly _detailTitle As Label = Ui.Label("", Theme.TitleFont, Theme.Text)
    Private ReadOnly _detailMeta As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)
    Private ReadOnly _detailTag As OreTag = Ui.Tag("Release", OreTag.TagVariant.Primary)
    Private _cts As CancellationTokenSource = Nothing
    Private _busy As Boolean = False

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        _root = Ui.Field("BDS 数据根目录", AppConfig.BdsDir)
        BuildUi()
        RefreshInstances()
        Dim ignored = LoadVersionsAsync()
    End Sub

    Private Sub BuildUi()
        Dim header As Panel = Ui.Header("BDS 服务器", "基岩版专用服务端 · Windows zip 来自移动云盘直链（预签名，无需 share-read）· 每实例独立目录")

        Dim tools As FlowLayoutPanel = Ui.ButtonRow(
            Ui.Button("刷新版本", OreButtonVariant.Secondary, 110),
            Ui.Button("本地 zip 创建", OreButtonVariant.Ghost, 140),
            Ui.Button("去实例管理", OreButtonVariant.Ghost, 120))
        tools.Dock = DockStyle.Fill
        tools.Height = 64
        AddHandler tools.Controls(0).Click, Sub() LoadVersionsAsync()
        AddHandler tools.Controls(1).Click, Sub() CreateLocal()
        AddHandler tools.Controls(2).Click, Sub() MainForm.Current.Navigate(2)

        Dim left As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(14, 0, 14, 8)}
        _search.Height = 62
        _cards.Dock = DockStyle.Fill
        _cards.AutoScroll = True
        _cards.FlowDirection = FlowDirection.LeftToRight
        _cards.WrapContents = True
        _cards.BackColor = Theme.Deep
        _cards.Padding = New Padding(6, 6, 6, 6)
        AddHandler _cards.Scroll, Sub(s2 As Object, e2 As ScrollEventArgs) CardsScrolled()
        _listHint.Dock = DockStyle.Bottom
        _listHint.Height = 26
        left.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {_search, _cards, _listHint}),
            New List(Of Integer)(New Integer() {62, 0, 28})))
        AddHandler _search.TextChanged, Sub() ApplyFilter()

        ' ---- 列表页：工具栏 + 版本卡片，占满整页（服务器实例统一在「实例」页管）----
        _listView = New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep}
        Dim listTable As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2, .BackColor = Theme.Deep}
        listTable.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        listTable.RowStyles.Add(New RowStyle(SizeType.Absolute, 72))
        listTable.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        listTable.Controls.Add(tools, 0, 0)
        listTable.Controls.Add(left, 0, 1)
        _listView.Controls.Add(listTable)

        ' 详情视图：返回 + 版本号 + 参数 + 下载并创建
        _detailView = New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Visible = False}
        Dim titleRow As New TableLayoutPanel() With {
            .Dock = DockStyle.Top, .Height = 58, .ColumnCount = 3, .RowCount = 1, .BackColor = Theme.Deep}
        titleRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 52))
        titleRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        titleRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 128))
        titleRow.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        Dim back As OreBackButton = New OreBackButton()
        back.Margin = New Padding(0, 9, 6, 9)
        AddHandler back.Click, Sub() ShowList()
        _detailTitle.AutoSize = False
        _detailTitle.Dock = DockStyle.Fill
        _detailTitle.TextAlign = ContentAlignment.MiddleLeft
        ' 固定尺寸并居中：Dock.Fill + 大 Margin 会把标签压到 20px 以下，文字被裁一半
        _detailTag.Dock = DockStyle.None
        _detailTag.Anchor = AnchorStyles.None
        _detailTag.Size = New Size(104, 26)
        titleRow.Controls.Add(back, 0, 0)
        titleRow.Controls.Add(_detailTitle, 1, 0)
        titleRow.Controls.Add(_detailTag, 2, 0)

        _detailMeta.AutoSize = False
        _detailMeta.Dock = DockStyle.Top
        _detailMeta.Height = 26
        _detailMeta.TextAlign = ContentAlignment.MiddleLeft

        Dim scroll As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep}
        Dim card As OreCard = Ui.Card()
        card.Height = 310
        Dim controls As New List(Of Control)()
        controls.AddRange(New Control() {_name, _max, _port, _root})
        For i As Integer = controls.Count - 1 To 0 Step -1
            controls(i).Dock = DockStyle.Top
            controls(i).Height = 58
            card.Controls.Add(controls(i))
        Next
        Dim title As Label = Ui.Label("新建实例参数", Theme.H2Font, Theme.Text)
        title.Dock = DockStyle.Top : title.Height = 30
        card.Controls.Add(title)

        Dim goRow As FlowLayoutPanel = Ui.ButtonRow(
            Ui.Button("下载并创建实例", OreButtonVariant.Primary, 160, 42),
            Ui.Button("本地 zip 创建", OreButtonVariant.Ghost, 140, 42))
        goRow.Height = 56
        AddHandler goRow.Controls(0).Click, Sub() DownloadAndCreateAsync()
        AddHandler goRow.Controls(1).Click, Sub() CreateLocal()

        _progress.Dock = DockStyle.Top
        _progress.Height = 40

        Dim stack As New TableLayoutPanel() With {.Dock = DockStyle.Top, .ColumnCount = 1, .BackColor = Theme.Deep}
        stack.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim plan As New List(Of KeyValuePair(Of Control, Integer)) From {
            New KeyValuePair(Of Control, Integer)(card, 320),
            New KeyValuePair(Of Control, Integer)(New Panel() With {.BackColor = Theme.Deep}, 10),
            New KeyValuePair(Of Control, Integer)(goRow, 56),
            New KeyValuePair(Of Control, Integer)(New Panel() With {.BackColor = Theme.Deep}, 6),
            New KeyValuePair(Of Control, Integer)(_progress, 40)}
        Dim stackHeight As Integer = 0
        For Each kv As KeyValuePair(Of Control, Integer) In plan
            stack.RowStyles.Add(New RowStyle(SizeType.Absolute, kv.Value))
            kv.Key.Dock = DockStyle.Fill
            stack.Controls.Add(kv.Key, 0, stack.RowStyles.Count - 1)
            stackHeight += kv.Value
        Next
        stack.Height = stackHeight
        scroll.Controls.Add(stack)

        ' 详情页：整页展示，两侧留白
        titleRow.Dock = DockStyle.Fill
        _detailMeta.Dock = DockStyle.Fill
        Dim detailBody As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 3, .BackColor = Theme.Deep,
            .Padding = New Padding(84, 10, 84, 10)}
        detailBody.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        detailBody.RowStyles.Add(New RowStyle(SizeType.Absolute, 58))
        detailBody.RowStyles.Add(New RowStyle(SizeType.Absolute, 26))
        detailBody.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        detailBody.Controls.Add(titleRow, 0, 0)
        detailBody.Controls.Add(_detailMeta, 0, 1)
        detailBody.Controls.Add(scroll, 0, 2)
        _detailView.Controls.Add(detailBody)

        ' 两个整页视图叠放，切换时滑入
        Dim host As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep}
        host.Controls.Add(_detailView)
        host.Controls.Add(_listView)

        Me.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {header, host}),
            New List(Of Integer)(New Integer() {98, 0})))
    End Sub

    Private Async Function LoadVersionsAsync() As Threading.Tasks.Task
        If _busy Then Return
        _busy = True
        Try
            _versions = Await ApiClient.GetBdsVersionsAsync()
            ApplyFilter()
            Say("BDS 版本 " & _versions.Count.ToString() & " 个")
        Catch ex As Exception
            Say("列表加载失败：" & ex.Message)
        Finally
            _busy = False
        End Try
    End Function

    Private Sub ApplyFilter()
        Dim q As String = _search.TextValue.Trim().ToLowerInvariant()
        _filtered.Clear()
        For Each v As BdsVersion In _versions
            If q <> "" AndAlso Not v.Version.ToLowerInvariant().Contains(q) Then Continue For
            _filtered.Add(v)
        Next
        _shown = 0
        _cards.SuspendLayout()
        For Each c As Control In _cards.Controls
            c.Dispose()
        Next
        _cards.Controls.Clear()
        _cards.ResumeLayout()
        AppendPage()
    End Sub

    ''' <summary>再渲染一页卡片（滚到底继续加载）。</summary>
    Private Sub AppendPage()
        Dim last As Integer = Math.Min(_shown + PageSize, _filtered.Count)
        If last <= _shown Then
            _listHint.Text = If(_filtered.Count = 0, "没有可显示的版本（点「刷新版本」再试）", "共 " & _filtered.Count.ToString() & " 个版本")
            Return
        End If
        _cards.SuspendLayout()
        For i As Integer = _shown To last - 1
            _cards.Controls.Add(MakeCard(_filtered(i)))
        Next
        _shown = last
        _cards.ResumeLayout()
        _listHint.Text = If(_shown < _filtered.Count,
                            "已显示 " & _shown.ToString() & " / " & _filtered.Count.ToString() & " 个版本，滚动继续加载",
                            "共 " & _filtered.Count.ToString() & " 个版本")
    End Sub

    Private Sub CardsScrolled()
        If _shown >= _filtered.Count Then Return
        Dim sv As ScrollProperties = _cards.VerticalScroll
        If sv.Value + _cards.ClientSize.Height >= sv.Maximum - 160 Then AppendPage()
    End Sub

    Private Function MakeCard(v As BdsVersion) As OreVersionCard
        Dim card As New OreVersionCard(v.Version, If(v.Beta, "Preview", "Release"), v.Date)
        card.Selected = (_selected IsNot Nothing AndAlso _selected.Version = v.Version)
        Dim target As BdsVersion = v
        AddHandler card.Click, Sub() SelectVersion(target)
        Return card
    End Function

    ''' <summary>点卡片：右栏从「我的服务器」切到该版本的详情页。</summary>
    Private Sub SelectVersion(v As BdsVersion)
        If v Is Nothing Then Return
        _selected = v
        _name.TextValue = "BDS " & v.Version
        _detailTitle.Text = "BDS " & v.Version
        _detailMeta.Text = v.Date & " 发布 · Windows " & v.WindowsSize & " · Linux " & v.LinuxSize
        _detailTag.Text = If(v.Beta, "Preview", "Release")
        _detailTag.Kind = If(v.Beta, OreTag.TagVariant.Preview, OreTag.TagVariant.Primary)
        If _listView IsNot Nothing Then _listView.Visible = False
        If _detailView IsNot Nothing Then
            _detailView.Visible = True
            _detailView.BringToFront()
            UiAnim.SlideIn(_detailView, True)
        End If
        Say("已选 " & v.Version & " · Windows " & v.WindowsSize & " / Linux " & v.LinuxSize)
    End Sub

    Private Sub ShowList()
        If _detailView IsNot Nothing Then _detailView.Visible = False
        If _listView IsNot Nothing Then
            _listView.Visible = True
            _listView.BringToFront()
            UiAnim.SlideIn(_listView, False)
        End If
    End Sub

    Private Async Function DownloadAndCreateAsync() As Threading.Tasks.Task
        If _busy Then Return
        If _selected Is Nothing Then
            Say("请先在左边选一个版本")
            Return
        End If
        Dim v As BdsVersion = _selected
        _busy = True
        _cts = New CancellationTokenSource()
        Dim progress As IProgress(Of DownloadProgress) = New Progress(Of DownloadProgress)(
            Sub(p)
                _progress.Value = p.Percent
                _progress.Caption = p.StatusText & If(p.SpeedText = "", "", " · " & p.SpeedText)
            End Sub)
        Try
            Dim items As List(Of DownloadItem) = Await ApiClient.GetBdsDownloadsAsync(v.Version, "win")
            If items.Count = 0 Then
                Say("该版本没有移动云盘镜像条目")
                Return
            End If
            ' 镜像优先，失败自动换官方源；两条都失败才报错
            Dim suggested As String = If(String.IsNullOrEmpty(items(0).DirectName),
                                        "bedrock-server-" & v.Version & ".zip", items(0).DirectName)
            Dim zip As String = ""
            Dim lastError As String = ""
            For Each item As DownloadItem In items
                Try
                    Say("下载 BDS " & v.Version & "（" & item.Name & "）…")
                    zip = Await MirrorDownloader.DownloadAsync(item.Url, suggested, progress, _cts.Token, False)
                    Exit For
                Catch ex As OperationCanceledException
                    Throw
                Catch ex As Exception
                    lastError = ex.Message
                    Say("这条下载源失败（" & item.Name & "）：" & ex.Message & "，换下一个源…")
                End Try
            Next
            If zip = "" Then Throw New Exception("所有下载源都失败了：" & lastError)
            Await CreateFromZipAsync(zip, v.Version)
            ' 解压完成后再删安装包（设置里可关）：BDS 的 zip 也有 80 多 MB
            If AppConfig.Current.AutoDeleteInstaller Then MirrorDownloader.CleanupPackage(zip)
        Catch ex As OperationCanceledException
            Say("已取消")
        Catch ex As Exception
            Say("失败：" & ex.Message)
        Finally
            _busy = False
            _cts = Nothing
        End Try
    End Function

    Private Async Function CreateLocal() As Threading.Tasks.Task
        Dim zip As String = Ui.PickFile("BDS zip|*.zip|全部文件|*.*", AppConfig.Current.DownloadDir)
        If zip = "" Then Return
        Dim ver As String = Path.GetFileNameWithoutExtension(zip).Replace("bedrock-server-", "")
        Await CreateFromZipAsync(zip, ver)
    End Function

    ''' <summary>
    ''' 解压 BDS（84MB、上万个文件）必须放线程池：直接在 UI 线程做，
    ''' Windows 5 秒后就给窗口挂上「未响应」。所有 UI 更新都在 Await 回到 UI 线程之后。
    ''' </summary>
    Private Async Function CreateFromZipAsync(zip As String, version As String) As Threading.Tasks.Task
        Dim port As Integer = 19132
        Integer.TryParse(_port.TextValue, port)
        Dim maxPlayers As Integer = 10
        Integer.TryParse(_max.TextValue, maxPlayers)
        Dim name As String = _name.TextValue
        Dim root As String = _root.TextValue
        Say("正在解压并创建实例：" & Path.GetFileName(zip) & " …")
        Try
            Dim inst As GameInstance = Await Threading.Tasks.Task.Run(
                Function() BdsManager.CreateInstance(zip, version, name, root, port, maxPlayers)).ConfigureAwait(True)
            MirrorDownloader.CleanupPackage(zip)
            Say("实例已创建：" & inst.DataDir & "（端口 " & port.ToString() & "）· 安装包已清理")
            RefreshInstances()
        Catch ex As Exception
            Say("创建失败：" & ex.Message)
        End Try
    End Function

    Private Sub RefreshInstances()
        _instances.BeginUpdate()
        _instances.Items.Clear()
        For Each i As GameInstance In InstanceStore.Items
            If i.Build <> "bds" Then Continue For
            Dim it As New ListViewItem(i.Name)
            it.SubItems.Add(i.Version)
            it.SubItems.Add(i.Port.ToString())
            it.SubItems.Add(If(BdsManager.IsRunning(i), "运行中", i.Status))
            it.SubItems.Add(i.DataDir)
            it.Tag = i
            _instances.Items.Add(it)
        Next
        _instances.EndUpdate()
        _instances.AutoSizeColumns()
        Theme.StyleScrollbars(_instances)
    End Sub

    Private Function SelectedInstance() As GameInstance
        If _instances.SelectedItems.Count = 0 Then Return Nothing
        Return TryCast(_instances.SelectedItems(0).Tag, GameInstance)
    End Function

    Private Sub StartSelected()
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return
        Dim r As LaunchResult = BdsManager.Launch(i)
        Say(r.Message)
        If Not r.Success Then MainForm.Current.ShowDiagnostics(r.DiagnosisIds, r.Message)
        RefreshInstances()
    End Sub

    Private Async Function StopSelected() As Threading.Tasks.Task
        Dim i As GameInstance = SelectedInstance()
        If i Is Nothing Then Return
        Dim text As String = Await Threading.Tasks.Task.Run(Function() BdsManager.Stop(i)).ConfigureAwait(True)
        Say(text)
        RefreshInstances()
    End Function

    Private Sub OpenSelected()
        Dim i As GameInstance = SelectedInstance()
        If i IsNot Nothing AndAlso Directory.Exists(i.DataDir) Then Process.Start("explorer.exe", i.DataDir)
    End Sub

    Private Sub Say(text As String)
        _log.Text = text & Environment.NewLine & _log.Text
        MainForm.Current.SetStatus(text)
    End Sub

    ''' <summary>调试端口用：直接打开某个 BDS 版本的详情。</summary>
    Friend Function DebugOpenVersion(version As String) As Boolean
        For Each v As BdsVersion In _versions
            If String.Equals(v.Version, version, StringComparison.OrdinalIgnoreCase) Then
                SelectVersion(v)
                Return True
            End If
        Next
        Return False
    End Function

    Friend Sub DebugShowList()
        ShowList()
    End Sub

End Class
