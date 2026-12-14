' 诊断修复页：错误码/症状检索 help.json 里的方案，附本站移动云盘镜像的附件按钮与一键自检。
' 安装失败、启动失败都会由 MainForm.ShowDiagnostics 直接跳到这里。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

Friend Class DiagnosticsPage
    Inherits UserControl

    Private ReadOnly _query As OreTextField = Ui.Field("输入错误码（如 0x80073CF3）或症状（如 打开没反应 / 额度）", "")
    Private ReadOnly _results As New FlowLayoutPanel()
    Private ReadOnly _checks As TextBox = Ui.LogBox(120)
    Private ReadOnly _context As Label = Ui.Label("", Theme.SmallFont, Theme.InfoBlueLight)

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        BuildUi()
        ShowSolutions(HelpKnowledge.Solutions.ConvertAll(Function(s) s.Id).GetRange(0, Math.Min(3, HelpKnowledge.Solutions.Count)), "")
    End Sub

    Private Sub BuildUi()
        Dim header As Panel = Ui.Header("诊断与修复建议", "依据 mcappx.com/help/ · 安装指引 · 开发者文档（由 sync-help.mjs 抓取）")

        Dim top As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(18, 6, 18, 4)}
        _query.Width = 600
        _query.Location = New Point(18, 4)
        Dim find As OreButton = Ui.Button("查找方案", OreButtonVariant.Primary, 120)
        find.Location = New Point(630, 14)
        AddHandler find.Click, Sub() ShowSolutions(HelpKnowledge.Find(_query.TextValue).ConvertAll(Function(s) s.Id), "")
        _context.Location = New Point(18, 68)
        _context.Width = 900
        _context.Height = 28
        top.Controls.AddRange(New Control() {_query, find, _context})

        Dim codes As String() = {"0x80073CF3", "0x80073CFB", "0x803F8001", "0x80073D0A", "GDK 打开没反应", "额度", "多版本共存"}
        Dim x As Integer = 18
        For Each c As String In codes
            Dim t As OreButton = Ui.Button(c, OreButtonVariant.Ghost, If(c.Length > 8, 130, 118), 28)
            t.Location = New Point(x, 104)
            Dim code As String = c
            AddHandler t.Click, Sub()
                                    _query.TextValue = code
                                    ShowSolutions(HelpKnowledge.Find(code).ConvertAll(Function(s) s.Id), "")
                                End Sub
            top.Controls.Add(t)
            x += t.Width + 6
        Next
        _results.Dock = DockStyle.Fill
        _results.FlowDirection = FlowDirection.TopDown
        _results.WrapContents = False
        _results.AutoScroll = True
        _results.BackColor = Theme.Deep
        _results.Padding = New Padding(14, 8, 14, 8)
        AddHandler _results.Resize, Sub() ResizeCards()

        Dim bottom As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(14, 4, 14, 8)}
        Dim row As FlowLayoutPanel = Ui.ButtonRow(
            Ui.Button("一键自检", OreButtonVariant.Primary, 120),
            Ui.Button("GDK 安装教程", OreButtonVariant.Ghost, 140),
            Ui.Button("UWP 安装教程", OreButtonVariant.Ghost, 140),
            Ui.Button("GDK 安装程序文档", OreButtonVariant.Ghost, 165),
            Ui.Button("帮助中心全文", OreButtonVariant.Ghost, 130),
            Ui.Button("打开日志目录", OreButtonVariant.Ghost, 130))
        row.Dock = DockStyle.Fill
        AddHandler row.Controls(0).Click, Sub() RunChecksAsync()
        AddHandler row.Controls(1).Click, Sub() ShellRunner.Open(AppConfig.GdkInstallUrl)
        AddHandler row.Controls(2).Click, Sub() ShellRunner.Open(AppConfig.UwpInstallUrl)
        AddHandler row.Controls(3).Click, Sub() ShellRunner.Open(AppConfig.GdkInstallerDocsUrl)
        AddHandler row.Controls(4).Click, Sub() ShellRunner.Open(AppConfig.HelpHomeUrl)
        AddHandler row.Controls(5).Click, Sub() ShellRunner.Open(AppConfig.LogsDir)
        _checks.Dock = DockStyle.Fill
        Dim bottomTable As TableLayoutPanel = Ui.PageTable(
            New List(Of Control)(New Control() {row, _checks}),
            New List(Of Integer)(New Integer() {52, 0}))
        bottom.Controls.Add(bottomTable)

        Me.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {header, top, _results, bottom}),
            New List(Of Integer)(New Integer() {78, 150, 0, 200})))
    End Sub

    ''' <summary>展示指定方案；安装/启动失败时会带上下文文本进来。</summary>
    Public Sub ShowSolutions(ids As List(Of String), context As String)
        _results.Controls.Clear()
        If Not String.IsNullOrWhiteSpace(context) Then
            _context.Text = "失败上下文：" & If(context.Length > 220, context.Substring(0, 220) & "…", context)
        Else
            _context.Text = ""
        End If
        Dim list As List(Of SolutionItem) = HelpKnowledge.GetSolutions(ids)
        If list.Count = 0 Then
            Dim none As OreCard = Ui.Card()
            none.Width = 860
            none.Height = 70
            Dim l As Label = Ui.Label("没有匹配的方案。可以换一个错误码，或点上方按钮打开帮助中心全文（客户端也存了一份离线快照）。",
                                      Theme.BodyFont, Theme.TextDim)
            l.Location = New Point(10, 10)
            l.Width = 840
            l.Height = 46
            none.Controls.Add(l)
            _results.Controls.Add(none)
            ResizeCards()
            Return
        End If
        For Each s As SolutionItem In list
            _results.Controls.Add(SolutionCard(s))
        Next
        ResizeCards()
    End Sub

    ''' <summary>
    ''' 方案卡内部用绝对定位而不是 Dock：Dock 的 z-order 会把标题/标签/步骤顺序倒过来。
    ''' 从上到下依次是 标题 → 严重度标签 → 摘要 → 编号步骤 → 附件按钮。
    ''' </summary>
    Private Function SolutionCard(s As SolutionItem) As Control
        Dim card As OreCard = Ui.Card()
        card.Width = 880
        card.Margin = New Padding(0, 0, 0, 10)
        Dim w As Integer = card.Width - 24
        Dim y As Integer = 10

        Dim title As Label = Ui.Label(s.Title, Theme.H2Font, Theme.Text)
        title.Location = New Point(10, y) : title.Width = w : title.Height = 30
        card.Controls.Add(title) : y += 32

        Dim kind As OreTag.TagVariant = OreTag.TagVariant.Info
        If s.Severity = "error" Then kind = OreTag.TagVariant.Danger
        If s.Severity = "warn" Then kind = OreTag.TagVariant.Warning
        Dim tag As OreTag = Ui.Tag(s.Build.ToUpperInvariant() & " · " & s.Severity, kind)
        tag.Location = New Point(10, y) : tag.Width = 160 : tag.Height = 20
        card.Controls.Add(tag) : y += 26

        Dim summary As Label = Ui.Label(s.Summary, Theme.SmallFont, Theme.TextDim)
        summary.Location = New Point(10, y) : summary.Width = w : summary.Height = 38
        card.Controls.Add(summary) : y += 40

        For i As Integer = 0 To s.Steps.Count - 1
            Dim l As Label = Ui.Label((i + 1).ToString() & ". " & s.Steps(i), Theme.BodyFont, Theme.TextDim)
            l.Location = New Point(10, y) : l.Width = w : l.Height = 22
            card.Controls.Add(l) : y += 22
        Next
        If s.Attachments.Count > 0 Then
            y += 6
            Dim row As New FlowLayoutPanel() With {
                .Location = New Point(10, y), .Width = w, .Height = 40,
                .FlowDirection = FlowDirection.LeftToRight, .WrapContents = True, .BackColor = Theme.Raised}
            For Each key As String In s.Attachments
                Dim it As AttachmentItem = AttachmentCatalog.Resolve(key)
                If it Is Nothing Then Continue For
                Dim b As OreButton = Ui.Button("下载附件 · " & it.Title & " (" & it.Label & ")", OreButtonVariant.Secondary, 250, 32)
                Dim url As String = it.Url
                Dim label As String = it.Title
                AddHandler b.Click, Sub()
                                        ShellRunner.Open(url)
                                        MainForm.Current.SetStatus("已打开镜像附件：" & label)
                                    End Sub
                b.Margin = New Padding(0, 2, 8, 2)
                row.Controls.Add(b)
            Next
            card.Controls.Add(row)
            y += 42
        End If
        card.Height = y + 10
        Return card
    End Function

    ''' <summary>随窗口宽度调整卡片与内部文字宽度，避免文字被右侧截断。</summary>
    Private Sub ResizeCards()
        If _results.ClientSize.Width < 200 Then Return
        Dim w As Integer = _results.ClientSize.Width - 36
        For Each c As Control In _results.Controls
            c.Width = w
            For Each child As Control In c.Controls
                If TypeOf child Is OreTag Then
                    child.Width = 160
                ElseIf TypeOf child Is Label OrElse TypeOf child Is FlowLayoutPanel Then
                    child.Width = c.Width - 24
                End If
            Next
        Next
    End Sub

    Private Async Function RunChecksAsync() As Threading.Tasks.Task
        _checks.Text = "正在自检（系统版本 / Gaming Services / GameInput / Store / 应用安装程序 / 防火墙 / Windows Update）…"
        MainForm.Current.SetStatus("一键自检中…")
        Dim items As List(Of CheckItem) = Await Diagnostics.RunChecksAsync()
        Dim sb As New System.Text.StringBuilder()
        Dim failed As New List(Of String)()
        For Each c As CheckItem In items
            sb.AppendLine(If(c.Ok, "[ OK ]  ", "[修复]  ") & c.Title & " — " & c.Detail)
            If Not c.Ok AndAlso c.Fix <> "" Then failed.Add(c.Fix)
        Next
        _checks.Text = sb.ToString()
        MainForm.Current.SetStatus("自检完成：" & items.Count.ToString() & " 项，" & failed.Count.ToString() & " 项需要关注")
        If failed.Count > 0 Then
            ShowSolutions(failed, "自检发现 " & failed.Count.ToString() & " 项异常")
        End If
    End Function

End Class
