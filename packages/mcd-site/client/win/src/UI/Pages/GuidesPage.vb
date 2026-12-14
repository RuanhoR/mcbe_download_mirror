' 安装指引页：把 help.json 的 installGuides 渲染成纯文本，并保留一份可检索的帮助中心离线快照。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

Friend Class GuidesPage
    Inherits UserControl

    Private ReadOnly _combo As New OreSelect()
    Private ReadOnly _text As TextBox = Ui.LogBox(200)
    Private ReadOnly _search As OreTextField = Ui.Field("在帮助中心全文里搜索（离线快照）", "")

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        BuildUi()
        _combo.SelectedIndex = 0
    End Sub

    Private Sub BuildUi()
        Dim header As Panel = Ui.Header("安装指引", "GDK 静默参数与 UWP 部署步骤，来自 MCAPPX 帮助中心 / 开发者文档")

        Dim top As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(18, 6, 18, 4)}
        _combo.Items.AddRange(New Object() {"GDK（exe）静默安装", "UWP（Appx）安装与取状态", "帮助中心全文快照"})
        _combo.Width = 300
        _combo.Location = New Point(18, 12)
        AddHandler _combo.SelectedIndexChanged, Sub() Render()
        _search.Width = 420
        _search.Location = New Point(340, 4)
        Dim find As OreButton = Ui.Button("全文搜索", OreButtonVariant.Secondary, 120)
        find.Location = New Point(770, 14)
        AddHandler find.Click, Sub() SearchRaw()
        Dim open As OreButton = Ui.Button("打开开发者文档", OreButtonVariant.Ghost, 160)
        open.Location = New Point(18, 52)
        AddHandler open.Click, Sub() ShellRunner.Open(AppConfig.GdkInstallerDocsUrl)
        Dim note As Label = Ui.Label("知识库抓取时间：" & HelpKnowledge.ScrapedAt & " · 共 " & HelpKnowledge.Sections.Count.ToString() & " 段原文",
                                     Theme.SmallFont, Theme.TextDimmer)
        note.Location = New Point(190, 56)
        note.Width = 700
        top.Controls.AddRange(New Control() {_combo, _search, find, open, note})

        _text.Font = Theme.BodyFont
        _text.WordWrap = True
        Me.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {header, top, _text}),
            New List(Of Integer)(New Integer() {78, 118, 0})))
    End Sub

    Private Sub Render()
        If _combo.SelectedIndex = 0 Then
            _text.Text = Ui.WrapText(HelpKnowledge.RenderGuide("gdk"))
        ElseIf _combo.SelectedIndex = 1 Then
            _text.Text = Ui.WrapText(HelpKnowledge.RenderGuide("uwp"))
        Else
            _text.Text = Ui.WrapText(HelpKnowledge.RawText)
        End If
        _text.SelectionStart = 0
        _text.SelectionLength = 0
    End Sub

    Private Sub SearchRaw()
        Dim q As String = _search.TextValue.Trim()
        If q = "" Then Return
        Dim lines As String() = HelpKnowledge.RawText.Split(Chr(10))
        Dim sb As New System.Text.StringBuilder()
        Dim hits As Integer = 0
        For Each line As String In lines
            If line.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 Then
                sb.AppendLine(line.Trim())
                hits += 1
                If hits > 200 Then Exit For
            End If
        Next
        _text.Text = If(hits = 0, "离线快照里没有找到「" & q & "」",
                        Ui.WrapText("命中 " & hits.ToString() & " 行：" & Environment.NewLine & sb.ToString()))
    End Sub

End Class
