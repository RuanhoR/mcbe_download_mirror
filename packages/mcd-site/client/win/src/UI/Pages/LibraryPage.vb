' 版本库页：MCPC 版本列表 → 选移动云盘镜像 → 解析直链 → 下载 → 安装（Appx 或 GDK 静默）。
' 安装参数全部由界面勾选，GDK 参数与开发者文档一一对应，执行前显示完整命令行。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

Friend Class LibraryPage
    Inherits UserControl

    Private ReadOnly _search As OreTextField = Ui.Field("搜索版本", "")
    Private ReadOnly _arch As New OreSelect()
    Private ReadOnly _sort As New OreSelect()
    Private ReadOnly _cards As New FlowLayoutPanel()
    Private ReadOnly _cardOf As New Dictionary(Of String, OreVersionCard)()
    Private _filtered As New List(Of McVersion)()
    Private _shown As Integer = 0
    Private Const PageSize As Integer = 60
    Private ReadOnly _listHint As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)
    Private ReadOnly _sourceInfo As Label = Ui.Label("下载源：移动云盘 · 本站解析直链", Theme.SmallFont, Theme.TextDimmer)
    Private ReadOnly _info As Label = Ui.Label("选择左侧版本", Theme.H2Font, Theme.Text)
    Private ReadOnly _meta As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)
    Private ReadOnly _buildTag As OreTag = Ui.Tag("待识别", OreTag.TagVariant.Neutral)
    Private ReadOnly _status As TextBox = Ui.LogBox(88)
    Private ReadOnly _progress As OreProgress = Ui.Progress()
    ' 安装参数改到「下载并安装」时弹窗（InstallOptionsDialog），这里只留一份上次用的配置
    Private _options As New InstallOptions()

    Private _versions As New List(Of McVersion)()
    Private _downloads As New List(Of DownloadItem)()
    Private _selected As McVersion = Nothing
    Private _cts As CancellationTokenSource = Nothing
    Private _busy As Boolean = False
    Private _wired As Boolean = False
    Private _dlButtons As FlowLayoutPanel = Nothing
    Private _optSummary As TextBox = Nothing
    ' 右栏两个视图：未选版本时的引导 / 选中后的详情页
    Private _listView As Panel = Nothing
    Private _detailView As Panel = Nothing
    Private ReadOnly _detailTitle As Label = Ui.Label("", Theme.TitleFont, Theme.Text)

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        BuildUi()
        WireEvents()
        Dim ignored = LoadVersionsAsync()
    End Sub

    Private Sub BuildUi()
        ' 布局用 TableLayoutPanel 固定行列，避免 WinForms Dock 的 z-order 让 Fill 面板
        ' 压住工具栏和版本表（旧版就是这么被盖住的）。
        Dim header As Panel = Ui.Header("版本库", "选一个版本下载安装；装好之后回首页点「启动！」就行")

        ' ---- 工具栏（整行，搜索框可见且可用）----
        Dim tools As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(18, 6, 18, 4)}
        _search.Width = 240 : _search.Location = New Point(18, 6)
        _arch.Items.AddRange(New Object() {"x64", "x86", "arm"})
        _arch.SelectedIndex = 0
        _arch.Width = 96 : _arch.Location = New Point(268, 16)
        _sort.Items.AddRange(New Object() {"最新优先", "测试版优先", "正式版优先"})
        _sort.SelectedIndex = 0
        _sort.Width = 130 : _sort.Location = New Point(374, 16)
        Dim refresh As OreButton = Ui.Button("刷新列表", OreButtonVariant.Secondary, 110)
        refresh.Location = New Point(514, 11)
        AddHandler refresh.Click, Sub() LoadVersionsAsync()
        Dim login As OreButton = Ui.Button("登录账号", OreButtonVariant.Ghost, 110)
        login.Location = New Point(632, 11)
        AddHandler login.Click, Sub() AppState.Auth.StartLoginAsync()
        tools.Controls.AddRange(New Control() {_search, _arch, _sort, refresh, login})

        ' ---- 列表页：工具条 + 卡片网格，占满整页 ----
        Dim left As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(14, 4, 14, 8)}
        _cards.Dock = DockStyle.Fill
        _cards.AutoScroll = True
        _cards.FlowDirection = FlowDirection.LeftToRight
        _cards.WrapContents = True
        _cards.BackColor = Theme.Deep
        _cards.Padding = New Padding(6, 6, 6, 6)
        AddHandler _cards.Scroll, AddressOf CardsScrolled
        AddHandler _cards.MouseWheel, Sub(s2 As Object, e2 As MouseEventArgs) CardsScrolled(s2, Nothing)
        _listHint.Dock = DockStyle.Bottom
        _listHint.Height = 26
        left.Controls.Add(_cards)
        left.Controls.Add(_listHint)

        _listView = New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep}
        Dim listTable As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2, .BackColor = Theme.Deep}
        listTable.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        listTable.RowStyles.Add(New RowStyle(SizeType.Absolute, 86))
        listTable.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        listTable.Controls.Add(tools, 0, 0)
        listTable.Controls.Add(left, 0, 1)
        _listView.Controls.Add(listTable)

        _detailView = New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Visible = False}

        ' 标题行：返回 + 版本号 + 安装包类型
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
        _buildTag.Dock = DockStyle.None
        _buildTag.Anchor = AnchorStyles.None
        _buildTag.Size = New Size(104, 26)
        titleRow.Controls.Add(back, 0, 0)
        titleRow.Controls.Add(_detailTitle, 1, 0)
        titleRow.Controls.Add(_buildTag, 2, 0)

        ' 副标题：发布日期与体积
        _meta.AutoSize = False
        _meta.Dock = DockStyle.Top
        _meta.Height = 26
        _meta.TextAlign = ContentAlignment.MiddleLeft

        ' ---- 下载 / 参数 / 进度：高度都由内容决定 ----
        Dim dlCard As OreCard = Ui.Card()
        dlCard.Dock = DockStyle.Fill
        _sourceInfo.Dock = DockStyle.Top : _sourceInfo.Height = 30
        _dlButtons = Ui.ButtonRow(
            Ui.Button("仅下载", OreButtonVariant.Secondary, 88, 40),
            Ui.Button("下载并安装", OreButtonVariant.Primary, 120, 40),
            Ui.Button("本地安装", OreButtonVariant.Ghost, 104, 40),
            Ui.Button("打开落地页", OreButtonVariant.Ghost, 108, 40))
        _dlButtons.Dock = DockStyle.Top
        dlCard.Controls.AddRange(New Control() {_dlButtons, _sourceInfo})

        Dim optCard As OreCard = Ui.Card()
        optCard.Dock = DockStyle.Fill
        Dim optTitle As Label = Ui.Label("安装参数", Theme.BoldFont, Theme.Text)
        optTitle.Dock = DockStyle.Top : optTitle.Height = 26
        Dim optSummary As TextBox = Ui.LogBox(96)
        optSummary.BackColor = Theme.Deep
        optSummary.Dock = DockStyle.Fill
        optSummary.Font = Theme.MonoFont
        optSummary.ForeColor = Theme.TextDim
        optSummary.ScrollBars = ScrollBars.Vertical
        Dim editOpt As OreButton = Ui.Button("编辑参数…", OreButtonVariant.Secondary, 130, 34)
        Dim editHost As New Panel() With {.Dock = DockStyle.Bottom, .Height = 44, .BackColor = Theme.Raised}
        editOpt.Location = New Point(0, 4)
        editHost.Controls.Add(editOpt)
        AddHandler editOpt.Click, Sub()
                                     Dim o As InstallOptions = ShowOptionsDialog()
                                     If o IsNot Nothing Then _options = o
                                 End Sub
        optCard.Controls.Add(optSummary)
        optCard.Controls.Add(editHost)
        optCard.Controls.Add(optTitle)
        _optSummary = optSummary

        _progress.Dock = DockStyle.Fill
        Dim cancel As OreButton = Ui.Button("取消", OreButtonVariant.Destructive, 84, 32)
        cancel.Dock = DockStyle.Right
        AddHandler cancel.Click, Sub()
                                     If _cts IsNot Nothing Then _cts.Cancel()
                                 End Sub
        Dim progRow As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep}
        progRow.Controls.Add(cancel)
        progRow.Controls.Add(_progress)

        ' 竖向堆叠：卡片高度 = 内容高度，外面套一层可滚动容器，窗口再矮也不会裁字
        Dim stack As New TableLayoutPanel() With {
            .Dock = DockStyle.Top, .ColumnCount = 1, .BackColor = Theme.Deep}
        stack.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim plan As New List(Of KeyValuePair(Of Control, Integer)) From {
            New KeyValuePair(Of Control, Integer)(dlCard, 148),
            New KeyValuePair(Of Control, Integer)(New Panel() With {.BackColor = Theme.Deep}, 10),
            New KeyValuePair(Of Control, Integer)(optCard, 214),
            New KeyValuePair(Of Control, Integer)(New Panel() With {.BackColor = Theme.Deep}, 10),
            New KeyValuePair(Of Control, Integer)(progRow, 56)}
        Dim stackHeight As Integer = 0
        For Each kv As KeyValuePair(Of Control, Integer) In plan
            stack.RowStyles.Add(New RowStyle(SizeType.Absolute, kv.Value))
            kv.Key.Dock = DockStyle.Fill
            stack.Controls.Add(kv.Key, 0, stack.RowStyles.Count - 1)
            stackHeight += kv.Value
        Next
        stack.Height = stackHeight

        Dim dscroll As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep}
        dscroll.Controls.Add(stack)

        ' 详情页：整页展示，两侧留白，内容区可滚动
        titleRow.Dock = DockStyle.Fill
        _meta.Dock = DockStyle.Fill
        Dim detailBody As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 3, .BackColor = Theme.Deep,
            .Padding = New Padding(84, 10, 84, 10)}
        detailBody.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        detailBody.RowStyles.Add(New RowStyle(SizeType.Absolute, 58))
        detailBody.RowStyles.Add(New RowStyle(SizeType.Absolute, 26))
        detailBody.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        detailBody.Controls.Add(titleRow, 0, 0)
        detailBody.Controls.Add(_meta, 0, 1)
        detailBody.Controls.Add(dscroll, 0, 2)
        _detailView.Controls.Add(detailBody)

        ' 两个整页视图叠在同一个容器里：列表 ←→ 详情
        Dim host As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep}
        host.Controls.Add(_detailView)
        host.Controls.Add(_listView)

        Me.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {header, host}),
            New List(Of Integer)(New Integer() {98, 0})))
    End Sub

    Private Sub WireEvents()
        AddHandler _search.TextChanged, Sub() ApplyFilter()
        AddHandler _arch.SelectedIndexChanged, Sub() ApplyFilter()
        AddHandler _sort.SelectedIndexChanged, Sub() ApplyFilter()
    End Sub

    Private Function Buttons() As FlowLayoutPanel
        Return _dlButtons
    End Function

    Private Async Function LoadVersionsAsync() As Threading.Tasks.Task
        If _busy Then Return
        _busy = True
        SetStatus("正在拉取 MCPC 版本列表…")
        Try
            _versions = Await ApiClient.GetVersionsAsync()
            ApplyFilter()
            SetStatus("版本列表：" & _versions.Count.ToString() & " 个版本（" & AppState.Auth.StatusText() & "）")
        Catch ex As Exception
            SetStatus("列表加载失败：" & ex.Message)
        Finally
            _busy = False
        End Try
    End Function

    ''' <summary>版本库左栏：卡片式浏览（点击选中 → 右侧详情与镜像入口随之刷新）。</summary>
    ''' <summary>版本卡片：先渲染一屏，滚到底部继续加载（不是只给前 N 个）。</summary>
    Private Sub FillCards(items As List(Of McVersion))
        _cards.SuspendLayout()
        For Each c As Control In _cards.Controls
            c.Dispose()
        Next
        _cards.Controls.Clear()
        _cardOf.Clear()
        _filtered = If(items, New List(Of McVersion)())
        _shown = 0
        If _filtered.Count = 0 Then
            _listHint.Text = "没有可显示的版本（可能还在获取，稍等一下或点「刷新列表」）"
        End If
        AppendPage()
        _cards.ResumeLayout()
    End Sub

    ''' <summary>再加载一页卡片。</summary>
    Private Sub AppendPage()
        If _filtered Is Nothing Then Return
        Dim last As Integer = Math.Min(_shown + PageSize, _filtered.Count)
        If last <= _shown Then Return
        _cards.SuspendLayout()
        For i As Integer = _shown To last - 1
            Dim v As McVersion = _filtered(i)
            Dim card As New OreVersionCard(v.Version, If(v.Beta, "Preview", "Release"), v.Date)
            card.Selected = (_selected IsNot Nothing AndAlso _selected.Version = v.Version)
            AddHandler card.Click, Sub() SelectVersion(v)
            _cards.Controls.Add(card)
            _cardOf(v.Version) = card
        Next
        _shown = last
        _cards.ResumeLayout()
        _listHint.Text = If(_shown < _filtered.Count,
                            "已显示 " & _shown.ToString() & " / " & _filtered.Count.ToString() & " 个版本，滚动继续加载",
                            "共 " & _filtered.Count.ToString() & " 个版本")
    End Sub

    ''' <summary>快滚到底时继续加载下一页。</summary>
    Private Sub CardsScrolled(sender As Object, e As ScrollEventArgs)
        If _filtered Is Nothing Then Return
        If _shown >= _filtered.Count Then Return
        Dim sv As ScrollProperties = _cards.VerticalScroll
        If sv.Value + _cards.ClientSize.Height >= sv.Maximum - 160 Then AppendPage()
    End Sub

    ''' <summary>点卡片：更新右侧详情并拉取镜像入口。</summary>
    Private Async Sub SelectVersion(v As McVersion)
        If v Is Nothing Then Return
        _selected = v
        For Each kv As KeyValuePair(Of String, OreVersionCard) In _cardOf
            kv.Value.Selected = (kv.Key = v.Version)
        Next
        ShowDetail(v)
        If String.IsNullOrWhiteSpace(_options.InstanceName) Then _options.InstanceName = "MC " & v.Version
        _downloads.Clear()
        SetStatus("获取移动云盘镜像条目…")
        Try
            _downloads = Await ApiClient.GetMirrorDownloadsAsync(v.Version,
                If(_arch.SelectedItem Is Nothing, "x64", Convert.ToString(_arch.SelectedItem)))
            If _downloads.Count > 0 Then
                _sourceInfo.Text = "下载源：移动云盘 · 本站解析直链（" & _downloads(0).Name & "）"
            Else
                _sourceInfo.Text = "下载源：暂无可用条目"
            End If
            SetStatus("找到 " & _downloads.Count.ToString() & " 条镜像入口")
        Catch ex As Exception
            SetStatus("下载项获取失败：" & ex.Message)
        End Try
        RefreshOptionsSummary()
    End Sub

    ''' <summary>切到该版本的详情页。</summary>
    Private Sub ShowDetail(v As McVersion)
        _detailTitle.Text = "Minecraft " & v.Version
        _meta.Text = v.Date & " 发布 · " & v.Size
        _buildTag.Text = If(v.ExpectedBuild = BuildKind.GdkExe, "GDK / exe", "UWP / Appx")
        _buildTag.Kind = If(v.ExpectedBuild = BuildKind.GdkExe, OreTag.TagVariant.Info, OreTag.TagVariant.Primary)
        If _listView IsNot Nothing Then _listView.Visible = False
        If _detailView IsNot Nothing Then
            _detailView.Visible = True
            _detailView.BringToFront()
            UiAnim.SlideIn(_detailView, True)
        End If
    End Sub

    ''' <summary>返回列表：右栏回到「选一个版本」的引导。</summary>
    Private Sub ShowList()
        If _detailView IsNot Nothing Then _detailView.Visible = False
        If _listView IsNot Nothing Then
            _listView.Visible = True
            _listView.BringToFront()
            UiAnim.SlideIn(_listView, False)
        End If
    End Sub

    Private Sub ApplyFilter()
        If _versions Is Nothing Then Return
        Dim q As String = _search.TextValue.Trim().ToLowerInvariant()
        Dim items As New List(Of McVersion)()
        For Each v As McVersion In _versions
            If q <> "" AndAlso Not v.Version.ToLowerInvariant().Contains(q) Then Continue For
            If _arch.SelectedItem IsNot Nothing AndAlso Not v.Archs.Contains(Convert.ToString(_arch.SelectedItem)) AndAlso v.Archs.Count > 0 Then Continue For
            items.Add(v)
        Next
        If _sort.SelectedIndex = 1 Then
            items.Sort(Function(a, b)
                           Dim n As Integer = Convert.ToInt32(b.Beta).CompareTo(Convert.ToInt32(a.Beta))
                           Return If(n <> 0, n, b.Date.CompareTo(a.Date))
                       End Function)
        ElseIf _sort.SelectedIndex = 2 Then
            items.Sort(Function(a, b)
                           Dim n As Integer = Convert.ToInt32(a.Beta).CompareTo(Convert.ToInt32(b.Beta))
                           Return If(n <> 0, n, b.Date.CompareTo(a.Date))
                       End Function)
        Else
            items.Sort(Function(a, b) b.Date.CompareTo(a.Date))
        End If
        FillCards(items)
    End Sub

    ''' <summary>首页点到未安装版本时调用：在卡片列表里选中它，触发镜像条目加载。</summary>
    Public Sub FocusVersion(version As String)
        If String.IsNullOrWhiteSpace(version) Then Return
        For Each v As McVersion In _versions
            If String.Equals(v.Version, version, StringComparison.OrdinalIgnoreCase) Then
                SelectVersion(v)
                Return
            End If
        Next
    End Sub


    ''' <summary>弹出安装参数窗；返回 Nothing 表示用户取消。</summary>
    Private Function ShowOptionsDialog() As InstallOptions
        Dim seed As InstallOptions = OptionsSnapshot()
        Using dlg As New InstallOptionsDialog(seed)
            If dlg.ShowDialog(Me.FindForm()) <> DialogResult.OK Then Return Nothing
            RefreshOptionsSummary(dlg.Result)
            Return dlg.Result
        End Using
    End Function

    ''' <summary>把界面上的版本/架构套到上次保存的参数上，作为弹窗初始值。</summary>
    Private Function OptionsSnapshot() As InstallOptions
        Dim o As InstallOptions = _options
        o.Version = If(_selected Is Nothing, "", _selected.Version)
        o.Arch = If(_arch.SelectedItem Is Nothing, "x64", Convert.ToString(_arch.SelectedItem))
        If String.IsNullOrWhiteSpace(o.InstallDir) Then
            o.InstallDir = Path.Combine(AppConfig.Current.DefaultInstallRoot, "MC " & If(o.Version = "", "latest", o.Version))
        End If
        Return o
    End Function

    Private Sub RefreshOptionsSummary(Optional o As InstallOptions = Nothing)
        If _optSummary Is Nothing Then Return
        Dim cur As InstallOptions = If(o Is Nothing, OptionsSnapshot(), o)
        Dim lines As New System.Text.StringBuilder()
        lines.AppendLine("模式：" & cur.SilentMode & If(cur.Elevate, " · 管理员", ""))
        lines.AppendLine("目录：" & If(String.IsNullOrWhiteSpace(cur.InstallDir), "(默认)", cur.InstallDir))
        Dim tasks As New List(Of String)()
        If cur.DesktopIcon Then tasks.Add("桌面快捷方式")
        If cur.EditorDesktopIcon Then tasks.Add("编辑器桌面")
        If cur.EditorStartMenuIcon Then tasks.Add("编辑器开始菜单")
        lines.AppendLine("附加任务：" & If(tasks.Count = 0, "无", String.Join("、", tasks.ToArray())))
        If cur.ForceReinstall Then lines.AppendLine("UWP：安装前卸载同族包")
        If cur.InstallFrameworkFirst Then lines.AppendLine("UWP：先装框架包")
        If Not String.IsNullOrWhiteSpace(cur.InstanceName) Then lines.AppendLine("实例名：" & cur.InstanceName)
        _optSummary.Text = lines.ToString().TrimEnd()
    End Sub



    Private Sub WireButtonHandlers()
        Dim row As FlowLayoutPanel = Buttons()
        If row Is Nothing OrElse row.Controls.Count < 4 Then Return
        AddHandler row.Controls(0).Click, Sub() RunAsync(False)
        AddHandler row.Controls(1).Click, Sub() RunAsync(True)
        AddHandler row.Controls(2).Click, Sub() InstallLocalAsync()
        AddHandler row.Controls(3).Click, Sub() OpenLanding()
    End Sub

    Private Sub OpenLanding()
        If _downloads.Count = 0 Then
            MessageBox.Show("请先选择一个版本")
            Return
        End If
        ShellRunner.Open(_downloads(0).LandingUrl)
        SetStatus("已在浏览器打开解析落地页；拿到直链后粘到「手动直链」再点下载。")
    End Sub

    Private Async Function InstallLocalAsync() As Threading.Tasks.Task
        Dim file As String = Ui.PickFile("安装包|*.appx;*.msix;*.appxbundle;*.msixbundle;*.zip;*.exe|全部文件|*.*", AppConfig.Current.DownloadDir)
        If file = "" Then Return
        Await DoInstallAsync(file)
    End Function

    Private Async Function RunAsync(install As Boolean) As Threading.Tasks.Task
        If _busy Then Return
        If _downloads.Count = 0 Then
            MessageBox.Show("请先选择一个版本，等右侧显示下载源后再试")
            Return
        End If
        ' 安装前先让用户确认参数（下载走同一份参数里的目录 / 任务设置）
        If install Then
            Dim chosen As InstallOptions = ShowOptionsDialog()
            If chosen Is Nothing Then Return
            _options = chosen
        End If
        _busy = True
        _cts = New CancellationTokenSource()
        Dim downloadProgress As IProgress(Of DownloadProgress) = New Progress(Of DownloadProgress)(Sub(p) ReportDownload(p))
        Dim installProgress As IProgress(Of String) = New Progress(Of String)(Sub(s) SetStatus(s))
        Try
            Dim item As DownloadItem = _downloads(0)
            Dim url As String = ""
            Dim name As String = item.DirectName
            If url = "" Then
                If item.IsDirect Then
                    url = item.Url
                Else
                    SetStatus("解析移动云盘直链（" & AppState.Auth.StatusText() & "）…")
                    Dim res As MirrorResolution = Await ApiClient.ResolveMirrorAsync(item)
                    If Not res.Success Then
                        SetStatus(res.Message)
                        MainForm.Current.ShowDiagnostics(New List(Of String)(New String() {"mirror-quota"}), res.Message)
                        Return
                    End If
                    url = res.DirectUrl
                    name = res.FileName
                    If res.QuotaText <> "" Then SetStatus("解析成功，额度 " & res.QuotaText)
                End If
            End If
            SetStatus("开始下载（移动云盘镜像）…")
            Dim path As String = Await MirrorDownloader.DownloadAsync(url, name, downloadProgress, _cts.Token)
            SetStatus("下载完成：" & path & " · 识别为 " & If(MirrorDownloader.DetectBuild(path) = BuildKind.GdkExe, "GDK exe", "UWP Appx"))
            If Not install Then Return
            Await DoInstallAsync(path)
        Catch ex As OperationCanceledException
            SetStatus("已取消")
        Catch ex As Exception
            SetStatus("失败：" & ex.Message)
            MainForm.Current.ShowDiagnostics(HelpKnowledge.FindByText(ex.Message), ex.Message)
        Finally
            _busy = False
            _cts = Nothing
        End Try
    End Function

    Private Async Function DoInstallAsync(packagePath As String) As Threading.Tasks.Task
        Dim o As InstallOptions = OptionsSnapshot()
        Dim installProgress As IProgress(Of String) = New Progress(Of String)(Sub(s) SetStatus(s))
        SetStatus("安装：" & Path.GetFileName(packagePath))
        Dim result As InstallResult = Await Installer.InstallAsync(packagePath, o, installProgress)
        SetStatus(result.Message)
        If result.Success Then
            ' 装好就把安装包删掉（设置里可关），别留几个 G 的 zip/appx 占地方
            If AppConfig.Current.AutoDeleteInstaller Then MirrorDownloader.CleanupPackage(packagePath)
            If AppConfig.Current.AutoRegisterInstance Then
                Dim inst As GameInstance = InstanceStore.RegisterFromInstall(result, o, o.InstanceName)
                SetStatus("安装成功，已登记实例「" & inst.Name & "」")
            End If
        Else
            SetStatus("安装失败：" & result.Message)
            MessageBox.Show("安装没成功：" & result.Message & Environment.NewLine & Environment.NewLine &
                            "点「启动不了？点这里」可以看解决办法。", "安装失败",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            MainForm.Current.ShowDiagnostics(result.DiagnosisIds, result.Message & Environment.NewLine & result.RawOutput)
        End If
    End Function

    Private Sub ReportDownload(p As DownloadProgress)
        _progress.Value = p.Percent
        _progress.Caption = p.StatusText & If(p.SpeedText = "", "", " · " & p.SpeedText)
        If p.StatusText <> "" Then SetStatus("下载 " & p.Percent.ToString() & "% " & p.StatusText & " " & p.SpeedText)
    End Sub

    Private Sub SetStatus(text As String)
        If InvokeRequired Then
            BeginInvoke(New Action(Of String)(AddressOf SetStatus), text)
            Return
        End If
        If text.Length > 500 Then text = text.Substring(0, 500)
        If Not _status.Text.Contains(text) Then _status.Text = text & Environment.NewLine & _status.Text
        MainForm.Current.SetStatus(text)
    End Sub

    Protected Overrides Sub OnCreateControl()
        MyBase.OnCreateControl()
        If _wired Then Return
        _wired = True
        WireButtonHandlers()
    End Sub

End Class
