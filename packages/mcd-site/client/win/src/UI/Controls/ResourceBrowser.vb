' 整合包 / 模组浏览与安装：搜索（Modrinth）→ 卡片列表 → 详情 → 走全局下载中心安装。
'
' 两个分区共用这一个控件（kind = "modpack" / "mod"）：
'   整合包：选了版本后自动装原版 + 加载器 + overrides + files，装完出现在版本管理里
'   模组：选一个目标实例，按它的 MC 版本 + 加载器过滤，下载 jar 到该实例的 mods/
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Friend Class ResourceBrowser
    Inherits UserControl

    Private ReadOnly _kind As String
    Private ReadOnly _listView As New Panel()
    Private ReadOnly _detailView As New Panel()
    Private ReadOnly _cards As New FlowLayoutPanel()
    Private ReadOnly _search As OreTextField
    Private ReadOnly _go As OreButton
    Private ReadOnly _target As New OreSelect()
    Private ReadOnly _loader As New OreSelect()
    Private ReadOnly _status As Label = Ui.Label("", Theme.SmallFont, Theme.TextDim)
    Private ReadOnly _versionSel As New OreSelect()
    Private ReadOnly _installBtn As OreButton
    Private ReadOnly _detailTitle As Label = Ui.Label("", Theme.H1Font, Theme.Text)
    Private ReadOnly _detailMeta As Label = Ui.Label("", Theme.SmallFont, Theme.TextDim)
    Private ReadOnly _detailDesc As Label = Ui.Label("", Theme.BodyFont, Theme.TextDim)
    Private ReadOnly _detailIcon As New PictureBox()

    Private _projects As New List(Of ModrinthProject)()
    Private _versions As New List(Of ModrinthVersion)()
    Private _current As ModrinthProject = Nothing
    Private _busy As Boolean = False
    Private _loadedOnce As Boolean = False

    Public Sub New(kind As String)
        _kind = kind
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        Dim isPack As Boolean = (kind = "modpack")
        _search = Ui.Field(If(isPack, "搜索整合包（留空看热门）", "搜索模组（留空看热门）"), "")
        _search.Height = 68
        _go = Ui.Button("搜索", OreButtonVariant.Primary, 96, 38)
        _installBtn = Ui.Button(If(isPack, "下载并安装", "下载到实例"), OreButtonVariant.Primary, 150, 42)
        BuildUi()
        AddHandler Me.VisibleChanged, Sub()
                                          If Me.Visible AndAlso Not _loadedOnce Then
                                              _loadedOnce = True
                                              LoadPopular()
                                          End If
                                      End Sub
    End Sub

    Private Sub BuildUi()
        Dim isPack As Boolean = (_kind = "modpack")

        ' ---- 顶部：搜索 + 过滤 ----
        Dim top As OreCard = Ui.Card()
        Dim searchRow As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 4, .RowCount = 1, .BackColor = Theme.Raised}
        searchRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        searchRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 104))
        searchRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 190))
        searchRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 150))
        _search.Dock = DockStyle.Fill
        _search.Margin = New Padding(0, 0, 10, 0)
        _go.Dock = DockStyle.Fill
        _go.Margin = New Padding(0, 6, 8, 6)
        searchRow.Controls.Add(_search, 0, 0)
        searchRow.Controls.Add(_go, 1, 0)

        If Not isPack Then
            ' 模组需要知道装到哪个实例：用它的 MC 版本 + 加载器过滤
            _target.Items.Add("安装到：未选择")
            For Each ver As String In JavaInstaller.InstalledVersions()
                _target.Items.Add(ver)
            Next
            _target.SelectedIndex = 0
            _target.Dock = DockStyle.Fill
            _target.Margin = New Padding(0, 6, 8, 6)
            _loader.Items.AddRange(New Object() {"Fabric", "Forge", "NeoForge", "Quilt"})
            _loader.SelectedIndex = 0
            _loader.Dock = DockStyle.Fill
            _loader.Margin = New Padding(0, 6, 0, 6)
            searchRow.Controls.Add(_target, 2, 0)
            searchRow.Controls.Add(_loader, 3, 0)
            AddHandler _target.SelectedIndexChanged, Sub() SyncLoaderFromTarget()
        End If

        Dim th As Integer = FillCard(top, New Integer() {66}, New Control() {searchRow})
        AddHandler _go.Click, Sub() SearchAsync()
        AddHandler _search.EnterPressed, Sub() SearchAsync()

        ' ---- 列表 ----
        _listView.Dock = DockStyle.Fill
        _cards.Dock = DockStyle.Fill
        _cards.AutoScroll = True
        _cards.FlowDirection = FlowDirection.TopDown
        _cards.WrapContents = False
        _cards.BackColor = Theme.Deep
        _cards.Padding = New Padding(4, 4, 4, 4)
        AddHandler _cards.ClientSizeChanged, Sub() ResizeCards()
        Dim listCard As OreCard = Ui.Card()
        listCard.Dock = DockStyle.Fill
        listCard.Controls.Add(_cards)

        Dim listGrid As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2,
            .BackColor = Theme.Deep, .Padding = New Padding(16, 8, 16, 12)}
        listGrid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        listGrid.RowStyles.Add(New RowStyle(SizeType.Absolute, th + 18))
        listGrid.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        top.Dock = DockStyle.Fill
        top.Margin = New Padding(0, 0, 0, 12)
        listCard.Margin = New Padding(0)
        listGrid.Controls.Add(top, 0, 0)
        listGrid.Controls.Add(listCard, 0, 1)
        _listView.Controls.Add(listGrid)

        ' ---- 详情 ----
        _detailView.Dock = DockStyle.Fill
        _detailView.Visible = False
        _detailView.BackColor = Theme.Deep
        Dim detailScroll As New Panel() With {
            .Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep,
            .Padding = New Padding(16, 8, 16, 12)}

        Dim headCard As OreCard = Ui.Card()
        Dim back As New OreBackButton()
        AddHandler back.Click, Sub() ShowList()
        _detailTitle.AutoSize = False
        _detailTitle.Dock = DockStyle.Fill
        _detailTitle.TextAlign = ContentAlignment.MiddleLeft
        ' 封面图：详情页和列表卡片用的是同一份缓存
        _detailIcon.SizeMode = PictureBoxSizeMode.Zoom
        _detailIcon.BackColor = Theme.Sunken
        _detailIcon.Dock = DockStyle.Fill
        _detailIcon.Margin = New Padding(6, 2, 10, 2)
        Dim titleHost As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 3, .RowCount = 1, .BackColor = Theme.Raised}
        titleHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 56))
        titleHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 72))
        titleHost.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        titleHost.Controls.Add(back, 0, 0)
        titleHost.Controls.Add(_detailIcon, 1, 0)
        titleHost.Controls.Add(_detailTitle, 2, 0)
        Dim hh As Integer = FillCard(headCard, New Integer() {66}, New Control() {titleHost})

        Dim bodyCard As OreCard = Ui.Card()
        _detailDesc.AutoSize = False
        _detailDesc.TextAlign = ContentAlignment.TopLeft
        Dim installRow As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Theme.Raised}
        installRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        installRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 176))
        _versionSel.Dock = DockStyle.Fill
        _versionSel.Margin = New Padding(0, 4, 10, 4)
        _installBtn.Dock = DockStyle.Fill
        _installBtn.Margin = New Padding(0, 4, 0, 4)
        installRow.Controls.Add(_versionSel, 0, 0)
        installRow.Controls.Add(_installBtn, 1, 0)
        AddHandler _installBtn.Click, Sub() DoInstall()
        Dim bh As Integer = FillCard(bodyCard, New Integer() {28, 96, 24, 56, 34},
                                     New Control() {_detailMeta, _detailDesc,
                                                    Ui.Label("选择版本", Theme.SmallFont, Theme.TextDim),
                                                    installRow, _status})

        Dim dcontent As TableLayoutPanel = Ui.PageTable(
            New List(Of Control)(New Control() {headCard, bodyCard}),
            New List(Of Integer)(New Integer() {hh, bh}))
        dcontent.Dock = DockStyle.Top
        dcontent.Height = hh + bh + 12
        detailScroll.Controls.Add(dcontent)
        _detailView.Controls.Add(detailScroll)

        Dim root As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep}
        root.Controls.Add(_detailView)
        root.Controls.Add(_listView)
        Me.Controls.Add(root)
    End Sub

    ' ---------------- 搜索 / 列表 ----------------

    Private Sub LoadPopular()
        Dim ignored As Task = SearchAsync()
    End Sub

    ''' <summary>选目标实例时自动把加载器/游戏版本带上（版本 id 形如 1.20.1-fabric-0.15.11）。</summary>
    Private Sub SyncLoaderFromTarget()
        Dim id As String = CurrentTargetId()
        If id = "" Then Return
        Dim lower As String = id.ToLowerInvariant()
        If lower.Contains("neoforge") Then
            _loader.SelectedIndex = 2
        ElseIf lower.Contains("fabric") Then
            _loader.SelectedIndex = 0
        ElseIf lower.Contains("forge") Then
            _loader.SelectedIndex = 1
        ElseIf lower.Contains("quilt") Then
            _loader.SelectedIndex = 3
        End If
    End Sub

    Private Function CurrentTargetId() As String
        If _kind = "modpack" Then Return ""
        If _target.SelectedIndex <= 0 Then Return ""
        Return Convert.ToString(_target.SelectedItem)
    End Function

    ''' <summary>从版本 id 里猜 MC 版本：去掉 -fabric-x / -forge-x / -neoforge-x 后缀。</summary>
    Private Shared Function GuessMc(versionId As String) As String
        If versionId = "" Then Return ""
        Dim lower As String = versionId.ToLowerInvariant()
        For Each token As String In New String() {"-fabric-", "-neoforge-", "-forge-", "-quilt-"}
            Dim idx As Integer = lower.IndexOf(token, StringComparison.Ordinal)
            If idx > 0 Then Return versionId.Substring(0, idx)
        Next
        Return versionId
    End Function

    Private Function SelectedLoader() As String
        Select Case _loader.SelectedIndex
            Case 0 : Return "fabric"
            Case 1 : Return "forge"
            Case 2 : Return "neoforge"
            Case 3 : Return "quilt"
        End Select
        Return "fabric"
    End Function

    Private Async Function SearchAsync() As Task
        If _busy Then Return
        _busy = True
        _go.Enabled = False
        _status.Text = "正在搜索…"
        MainForm.Current.SetStatus("正在从 Modrinth 搜索" & If(_kind = "modpack", "整合包", "模组") & "…")
        Try
            Dim mc As String = ""
            Dim loader As String = ""
            If _kind = "mod" Then
                mc = GuessMc(CurrentTargetId())
                loader = SelectedLoader()
            End If
            Dim list As List(Of ModrinthProject) = Await Modrinth.SearchAsync(_kind, _search.TextValue, mc, loader, 0, 20)
            _projects = list
            BuildCards()
            _status.Text = "找到 " & list.Count.ToString() & " 个结果" & If(mc <> "", "（" & mc & " / " & loader & "）", "")
            MainForm.Current.SetStatus(_status.Text)
        Catch ex As Exception
            Logger.Warn("Modrinth 搜索失败：" & ex.Message)
            _status.Text = "搜索失败：" & ex.Message
            MainForm.Current.SetStatus(_status.Text)
        Finally
            _busy = False
            _go.Enabled = True
        End Try
    End Function

    Private Sub BuildCards()
        _cards.SuspendLayout()
        For Each c As Control In _cards.Controls
            c.Dispose()
        Next
        _cards.Controls.Clear()
        For Each p As ModrinthProject In _projects
            _cards.Controls.Add(MakeRow(p))
        Next
        _cards.ResumeLayout()
        ResizeCards()
    End Sub

    Private Function RowWidth() As Integer
        Dim w As Integer = _cards.ClientSize.Width - 24
        If w < 420 Then w = 420
        Return w
    End Function

    Private Sub ResizeCards()
        Dim w As Integer = RowWidth()
        For Each c As Control In _cards.Controls
            c.Width = w
        Next
        If _cards.HorizontalScroll.Visible Then
            w -= 20
            For Each c As Control In _cards.Controls
                c.Width = w
            Next
        End If
    End Sub

    Private Function MakeRow(p As ModrinthProject) As OreCard
        Dim card As OreCard = Ui.Card()
        card.Height = 86
        card.Width = RowWidth()
        card.Margin = New Padding(0, 0, 0, 10)
        card.Cursor = Cursors.Hand

        Dim icon As New PictureBox()
        icon.SizeMode = PictureBoxSizeMode.Zoom
        icon.BackColor = Theme.Sunken
        icon.SetBounds(16, 16, 54, 54)
        icon.Cursor = Cursors.Hand

        Dim title As Label = Ui.Label(p.Title, Theme.H2Font, Theme.Text)
        title.AutoSize = False
        title.SetBounds(84, 8, card.Width - 330, 24)
        Dim desc As Label = Ui.Label(p.Description, Theme.SmallFont, Theme.TextDim)
        desc.AutoSize = False
        desc.SetBounds(84, 34, card.Width - 330, 20)
        Dim meta As Label = Ui.Label(p.DownloadsText & If(p.Categories <> "", " · " & p.Categories, ""),
                                     Theme.SmallFont, Theme.TextDimmer)
        meta.AutoSize = False
        meta.SetBounds(84, 56, card.Width - 330, 20)
        Dim tag As New OreTag()
        tag.Kind = OreTag.TagVariant.Info
        tag.Text = If(p.Author <> "", p.Author, "未署名")
        tag.SetBounds(card.Width - 140, 14, 118, 24)

        Dim target As ModrinthProject = p
        AddHandler card.Click, Sub() ShowDetail(target)
        AddHandler title.Click, Sub() ShowDetail(target)
        AddHandler desc.Click, Sub() ShowDetail(target)
        AddHandler meta.Click, Sub() ShowDetail(target)
        AddHandler icon.Click, Sub() ShowDetail(target)
        AddHandler card.Resize, Sub()
                                    title.Width = Math.Max(180, card.Width - 330)
                                    desc.Width = Math.Max(180, card.Width - 330)
                                    meta.Width = Math.Max(180, card.Width - 330)
                                    tag.Left = card.Width - 140
                                End Sub

        card.Controls.Add(icon)
        card.Controls.Add(title)
        card.Controls.Add(desc)
        card.Controls.Add(meta)
        card.Controls.Add(tag)
        Dim ignored As Task = LoadIconAsync(icon, p.IconUrl, p.Title)
        Return card
    End Function

    ''' <summary>异步取封面：加载完成后再塞进 PictureBox（控件已销毁就丢弃）；取不到画首字母占位。</summary>
    Private Shared Async Function LoadIconAsync(box As PictureBox, url As String, fallbackText As String) As Task
        Try
            Dim img As Image = Await IconCache.Get(url)
            If box.IsDisposed Then Return
            If img Is Nothing Then img = BuildPlaceholder(fallbackText, Math.Max(32, box.Width))
            If box.InvokeRequired Then
                box.BeginInvoke(New Action(Sub()
                                               If Not box.IsDisposed Then box.Image = img
                                           End Sub))
            Else
                box.Image = img
            End If
        Catch
        End Try
    End Function

    ''' <summary>没有封面时的小方块：深色底 + 项目首字母，比空白好看。</summary>
    Private Shared Function BuildPlaceholder(text As String, size As Integer) As Image
        Dim bmp As New Bitmap(size, size)
        Using g As Graphics = Graphics.FromImage(bmp)
            g.Clear(Theme.Surface)
            Dim ch As String = If(String.IsNullOrWhiteSpace(text), "?", text.Substring(0, 1).ToUpperInvariant())
            TextRenderer.DrawText(g, ch, Theme.TitleFont, New Rectangle(0, 0, size, size), Theme.TextDimmer,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
        End Using
        Return bmp
    End Function

    ' ---------------- 详情 ----------------

    Private Sub ShowList()
        _detailView.Visible = False
        _listView.Visible = True
        _listView.BringToFront()
    End Sub

    Private Async Sub ShowDetail(p As ModrinthProject)
        If p Is Nothing Then Return
        _current = p
        _detailTitle.Text = p.Title
        _detailMeta.Text = p.DownloadsText & If(p.Categories <> "", " · " & p.Categories, "") &
                           If(p.Author <> "", " · 作者 " & p.Author, "")
        _detailDesc.Text = p.Description
        _detailIcon.Image = Nothing
        Dim iconTask As Task = LoadIconAsync(_detailIcon, p.IconUrl, p.Title)
        _versionSel.Items.Clear()
        _versionSel.Items.Add("正在获取版本…")
        _versionSel.SelectedIndex = 0
        _versions.Clear()
        _listView.Visible = False
        _detailView.Visible = True
        _detailView.BringToFront()
        UiAnim.SlideIn(_detailView, True)

        Dim mc As String = ""
        Dim loader As String = ""
        If _kind = "mod" Then
            mc = GuessMc(CurrentTargetId())
            loader = SelectedLoader()
            If CurrentTargetId() = "" Then
                _status.Text = "先在上面选一个「安装到」的实例，再挑模组版本"
            End If
        End If
        Try
            Dim list As List(Of ModrinthVersion) = Await Modrinth.VersionsAsync(p.Id, mc, loader)
            _versions = list
            _versionSel.Items.Clear()
            If list.Count = 0 Then
                _versionSel.Items.Add("没有符合条件的版本")
                _versionSel.SelectedIndex = 0
                _installBtn.Enabled = False
                _status.Text = "这个项目没有适合当前实例的版本"
                Return
            End If
            For Each v As ModrinthVersion In list
                Dim label As String = v.VersionNumber
                If v.GameVersions <> "" Then label &= "  ·  " & v.GameVersions
                If v.Loaders <> "" Then label &= "  ·  " & v.Loaders
                _versionSel.Items.Add(label)
            Next
            _versionSel.SelectedIndex = 0
            _installBtn.Enabled = True
            _status.Text = "共 " & list.Count.ToString() & " 个版本可选"
        Catch ex As Exception
            Logger.Warn("获取版本失败：" & ex.Message)
            _versionSel.Items.Clear()
            _versionSel.Items.Add("获取失败")
            _versionSel.SelectedIndex = 0
            _status.Text = "获取版本失败：" & ex.Message
        End Try
    End Sub

    Private Function ChosenVersion() As ModrinthVersion
        Dim idx As Integer = _versionSel.SelectedIndex
        If idx < 0 OrElse idx >= _versions.Count Then Return Nothing
        Return _versions(idx)
    End Function

    ' ---------------- 安装 ----------------

    Private Async Sub DoInstall()
        If _busy OrElse _current Is Nothing Then Return
        Dim v As ModrinthVersion = ChosenVersion()
        If v Is Nothing Then
            _status.Text = "先选一个版本"
            Return
        End If
        If _kind = "mod" AndAlso CurrentTargetId() = "" Then
            _status.Text = "先选「安装到」哪个实例"
            Return
        End If

        Dim title As String = If(_kind = "modpack", "整合包 ", "模组 ") & _current.Title
        Dim task As DownloadTask = DownloadHub.Begin(title, AppConfig.Current.DownloadThreads)
        Dim targetId As String = CurrentTargetId()
        Dim project As ModrinthProject = _current
        task.ResumeAction = Function(tok) InstallCoreAsync(project, v, targetId, task, tok)

        _busy = True
        _installBtn.Enabled = False
        Try
            Await InstallCoreAsync(project, v, targetId, task, task.Cts.Token)
        Catch ex As OperationCanceledException
            DownloadHub.MarkPaused(task.Id)
            _status.Text = "已暂停，可在顶部下载条继续"
        Catch ex As Exception
            DownloadHub.Fail(task.Id, ex.Message)
            Logger.Warn("安装失败：" & ex.Message)
            _status.Text = "安装失败：" & ex.Message
        Finally
            _busy = False
            _installBtn.Enabled = True
        End Try
    End Sub

    Private Async Function InstallCoreAsync(p As ModrinthProject, v As ModrinthVersion, targetId As String,
                                            task As DownloadTask, token As CancellationToken) As Task
        Dim progress As IProgress(Of JavaProgress) = New Progress(Of JavaProgress)(
            Sub(x)
                DownloadHub.Report(task.Id, x.Stage, x.Done, x.Total)
                If x.BytesTotal > 0 OrElse x.Bytes > 0 Then DownloadHub.ReportBytes(task.Id, x.Bytes, x.BytesTotal)
            End Sub)

        If _kind = "modpack" Then
            Dim newId As String = Await ModpackInstaller.InstallAsync(p, v, progress, token)
            DownloadHub.Finish(task.Id, task.Title)
            _status.Text = "安装完成，版本：" & newId
            Dim jp As JavaPage = TryCast(MainForm.Current.PageAt(4), JavaPage)
            If jp IsNot Nothing Then jp.ShowVersions()
        Else
            Dim path As String = Await ModpackInstaller.InstallModAsync(v, targetId, progress, token)
            DownloadHub.Finish(task.Id, task.Title)
            _status.Text = "已下载到 " & path
        End If
    End Function

    ' ---------------- 小工具 ----------------

    ''' <summary>把控件按行高塞进卡片，返回整体高度（和 JavaPage.FillCard 一致）。</summary>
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
        Return total + card.Padding.Vertical
    End Function
End Class
