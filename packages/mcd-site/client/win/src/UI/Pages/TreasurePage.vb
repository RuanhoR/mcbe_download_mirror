' 百宝箱：下载额度（积分 / 签到 / 兑换）+ 工具入口。
' 额度规则：下载每天 20 次、解析每天 4 次，兑换的加成是永久叠加。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

Friend Class TreasurePage
    Inherits UserControl
    Implements IPageActivated

    Private ReadOnly _score As Label = Ui.Label("—", Theme.TitleFont, Theme.Text)
    Private ReadOnly _dlQuota As Label = Ui.Label("—", Theme.BodyFont, Theme.Text)
    Private ReadOnly _listQuota As Label = Ui.Label("—", Theme.BodyFont, Theme.Text)
    Private ReadOnly _status As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)

    ' 指南（developers/src/zh/mcdownload/guide.md）里给的社区解锁工具，第三方产物
    Private Const McbeUnlockUrl As String = "https://pqiauziaajz.wei.qzz.io/d/MCBEUnlock++6_1_5.exe"

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        BuildUi()
    End Sub

    Private Sub BuildUi()
        Dim header As Panel = Ui.Header("百宝箱", "积分与下载额度、服务器和诊断入口")

        Dim scroll As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep, .Padding = New Padding(18, 8, 18, 12)}

        ' ---- 额度 ----
        Dim quotaCard As OreCard = Ui.Card()
        Dim signBtn As OreButton = Ui.Button("签到", OreButtonVariant.Primary, 110, 40)
        AddHandler signBtn.Click, Sub() DoSign()
        Dim buyDl As OreButton = Ui.Button("换下载额度", OreButtonVariant.Secondary, 150, 40)
        AddHandler buyDl.Click, Sub() DoBuy("download")
        Dim buyList As OreButton = Ui.Button("换解析额度", OreButtonVariant.Secondary, 150, 40)
        AddHandler buyList.Click, Sub() DoBuy("list")
        Dim refresh As OreButton = Ui.Button("刷新", OreButtonVariant.Ghost, 90, 40)
        AddHandler refresh.Click, Sub() LoadQuota()
        Dim btns As FlowLayoutPanel = Ui.ButtonRow(signBtn, buyDl, buyList, refresh)
        btns.WrapContents = False

        ' 积分：caption 一行、数值一行，各自独立控件，避免嵌套表格把字裁半
        Dim scoreCap As Label = Ui.Label("积分", Theme.SmallFont, Theme.TextDim)
        scoreCap.AutoSize = False
        scoreCap.TextAlign = ContentAlignment.MiddleLeft
        _score.AutoSize = False
        _score.TextAlign = ContentAlignment.MiddleLeft

        Dim dlRow As TableLayoutPanel = MakeQuotaRow("下载额度", _dlQuota)
        Dim listRow As TableLayoutPanel = MakeQuotaRow("解析额度", _listQuota)

        Dim h1 As Integer = FillCard(quotaCard,
            New Integer() {42, 26, 54, 34, 34, 58},
            New Control() {Ui.Label("我的额度", Theme.H2Font, Theme.Text), scoreCap, _score, dlRow, listRow, btns})

        ' ---- 工具 ----
        Dim toolCard As OreCard = Ui.Card()
        Dim bds As OreButton = Ui.Button("架设服务器", OreButtonVariant.Ghost, 130, 40)
        AddHandler bds.Click, Sub() MainForm.Current.ShowToolWindow("服务器（BDS）", New BdsPage(), 1000, 700)
        Dim diag As OreButton = Ui.Button("启动不了？点这里", OreButtonVariant.Ghost, 160, 40)
        AddHandler diag.Click, Sub() MainForm.Current.ShowDiagnostics(New List(Of String)(), "")
        Dim guide As OreButton = Ui.Button("安装说明", OreButtonVariant.Ghost, 110, 40)
        AddHandler guide.Click, Sub() MainForm.Current.ShowToolWindow("安装说明", New GuidesPage(), 900, 680)
        Dim tools As FlowLayoutPanel = Ui.ButtonRow(bds, diag, guide)
        tools.WrapContents = False
        Dim h2 As Integer = FillCard(toolCard,
            New Integer() {42, 58},
            New Control() {Ui.Label("工具", Theme.H2Font, Theme.Text), tools})

        ' ---- 基岩版工具：指南里提到的 MCBEUnlock++（第三方，打开下载页让用户自己取）----
        Dim unlockCard As OreCard = Ui.Card()
        Dim unlockTip As Label = Ui.Label(
            "Windows 基岩版装好后如果提示要购买、进不去世界，可以试这个社区解锁工具。" &
            "第三方产物，不保证一定能用；玩得开心的话请支持正版。",
            Theme.SmallFont, Theme.TextDim)
        unlockTip.AutoSize = False
        unlockTip.TextAlign = ContentAlignment.MiddleLeft
        Dim unlockBtn As OreButton = Ui.Button("打开 MCBEUnlock++ 下载页", OreButtonVariant.Secondary, 230, 40)
        AddHandler unlockBtn.Click, Sub()
                                        ShellRunner.Open(McbeUnlockUrl)
                                        Say("已用浏览器打开 MCBEUnlock++ 下载页（第三方工具，请自行判断）")
                                    End Sub
        Dim guideBtn As OreButton = Ui.Button("看安装说明", OreButtonVariant.Ghost, 120, 40)
        AddHandler guideBtn.Click, Sub() MainForm.Current.ShowToolWindow("安装说明", New GuidesPage(), 900, 680)
        Dim unlockBtns As FlowLayoutPanel = Ui.ButtonRow(unlockBtn, guideBtn)
        unlockBtns.WrapContents = False
        Dim h3 As Integer = FillCard(unlockCard,
            New Integer() {42, 64, 58},
            New Control() {Ui.Label("基岩版工具", Theme.H2Font, Theme.Text), unlockTip, unlockBtns})

        Dim content As TableLayoutPanel = Ui.PageTable(
            New List(Of Control)(New Control() {quotaCard, toolCard, unlockCard, _status}),
            New List(Of Integer)(New Integer() {h1 + 44, h2 + 44, h3 + 44, 40}))
        content.Dock = DockStyle.Top
        content.Height = h1 + h2 + h3 + 220
        scroll.Controls.Add(content)

        Me.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {header, scroll}),
            New List(Of Integer)(New Integer() {98, 0})))
    End Sub

    Private Function MakeQuotaRow(caption As String, value As Label) As TableLayoutPanel
        Dim row As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 2, .BackColor = Theme.Raised}
        row.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 90))
        row.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim cap As Label = Ui.Label(caption, Theme.SmallFont, Theme.TextDim)
        cap.TextAlign = ContentAlignment.MiddleLeft
        cap.AutoSize = False
        value.TextAlign = ContentAlignment.MiddleLeft
        value.AutoSize = False
        row.Controls.Add(cap, 0, 0)
        row.Controls.Add(value, 1, 0)
        Return row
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
        Return total
    End Function

    Private Async Sub LoadQuota()
        Try
            Logger.Info("额度：开始拉取")
            Dim q As LauncherApi.QuotaInfo = Await LauncherApi.GetQuotaAsync()
            Logger.Info("额度：积分 " & q.Score.ToString() & " 下载加成 " & q.DownloadBoost.ToString())
            _score.Text = q.Score.ToString() & " 分"
            _dlQuota.Text = q.DownloadTotal.ToString() & " 次/天" &
                            If(q.DownloadBoost > 0, "（基础 20 + 加成 " & q.DownloadBoost.ToString() & "）", "（基础 20）")
            _listQuota.Text = q.ListTotal.ToString() & " 次/天" &
                              If(q.ListBoost > 0, "（基础 4 + 加成 " & q.ListBoost.ToString() & "）", "（基础 4）")
            MainForm.Current.SetStatus("我的额度：积分 " & q.Score.ToString() & " 分 · 下载 " & q.DownloadTotal.ToString() & " 次/天")
        Catch ex As Exception
            Logger.Warn("额度拉取失败：" & ex.Message)
            _score.Text = "—"
            _dlQuota.Text = "登录后可查看"
            _listQuota.Text = "登录后可查看"
            Say(ex.Message)
        End Try
    End Sub

    Private Async Sub DoSign()
        Try
            Say(Await LauncherApi.SignInAsync())
            LoadQuota()
        Catch ex As Exception
            Say("签到失败：" & ex.Message)
        End Try
    End Sub

    Private Async Sub DoBuy(kind As String)
        Try
            Say(Await LauncherApi.BuyBoostAsync(kind, 1))
            LoadQuota()
        Catch ex As Exception
            Say("兑换失败：" & ex.Message)
        End Try
    End Sub

    Private Sub Say(text As String)
        If _status.InvokeRequired Then
            _status.BeginInvoke(New Action(Of String)(AddressOf Say), text)
            Return
        End If
        _status.Text = text
        MainForm.Current.SetStatus(text)
    End Sub

    Public Sub OnActivated() Implements IPageActivated.OnActivated
        LoadQuota()
    End Sub
End Class
