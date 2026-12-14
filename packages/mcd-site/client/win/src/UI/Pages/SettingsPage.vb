' 设置页（面向普通用户）：账号 / 常用选项 / 外观 / 工具。
' 每个卡片内部用固定行的 TableLayoutPanel 排，不靠 Dock 顺序，避免控件互相压。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

Friend Class SettingsPage
    Inherits UserControl

    Private ReadOnly _download As OreTextField
    Private ReadOnly _installRoot As OreTextField
    Private ReadOnly _arch As New OreSelect()
    Private ReadOnly _threads As New OreSelect()
    Private ReadOnly _autoRegister As OreCheckBox
    Private ReadOnly _autoDelete As OreCheckBox
    Private ReadOnly _cacheLabel As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)
    Private ReadOnly _theme As New OreSelect()
    Private ReadOnly _account As Label = Ui.Label("", Theme.BodyFont, Theme.Text)
    Private ReadOnly _log As TextBox = Ui.LogBox(96)

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        Dim s As AppSettings = AppConfig.Current
        _download = Ui.Field("下载文件保存位置", s.DownloadDir)
        _installRoot = Ui.Field("游戏安装位置（每个版本一个文件夹）", s.DefaultInstallRoot)
        _arch.Items.AddRange(New Object() {"64 位（推荐）", "32 位", "ARM"})
        _arch.SelectedIndex = Math.Max(0, Array.IndexOf(New String() {"x64", "x86", "arm"}, s.DefaultArch))
        ' 下载线程数：默认 8，网络好的可以拉到 16/24
        _threads.Items.AddRange(New Object() {"4 线程", "8 线程（默认）", "12 线程", "16 线程", "24 线程", "32 线程"})
        Dim threadOptions As Integer() = {4, 8, 12, 16, 24, 32}
        Dim threadIndex As Integer = Array.IndexOf(threadOptions, Math.Max(1, Math.Min(32, s.DownloadThreads)))
        _threads.SelectedIndex = If(threadIndex >= 0, threadIndex, 1)
        _autoRegister = Ui.Check("安装完成后自动加入我的版本列表", s.AutoRegisterInstance)
        _autoDelete = Ui.Check("安装成功后自动删除安装包（省磁盘；以后重装要重新下载）", s.AutoDeleteInstaller)
        BuildUi()
        RefreshAccount()
        RefreshCacheInfo()
        AddHandler AppState.Auth.LoginStateChanged, AddressOf OnLoginState
        AddHandler AppState.Auth.StatusChanged, AddressOf OnAuthStatus
    End Sub

    Private Sub OnLoginState(text As String, ok As Boolean)
        Say(text)
        RefreshAccount()
        MainForm.Current.RefreshAccount()
    End Sub

    Private Sub OnAuthStatus(text As String)
        Say(text)
    End Sub

    ''' <summary>下载目录体积统计（后台线程算，别在大目录上卡界面）。</summary>
    Private Sub RefreshCacheInfo()
        _cacheLabel.Text = "下载缓存：统计中…"
        Dim ignored As Threading.Tasks.Task = Threading.Tasks.Task.Run(
            Sub()
                Dim dir As String = AppConfig.Current.DownloadDir
                Dim bytes As Long = MirrorDownloader.FolderSize(dir)
                Dim text As String = "下载缓存：" & FormatSize(bytes) & "（" & dir & "）"
                Try
                    _cacheLabel.BeginInvoke(New Action(Sub() _cacheLabel.Text = text))
                Catch
                End Try
            End Sub)
    End Sub

    Private Shared Function FormatSize(bytes As Long) As String
        If bytes >= 1073741824L Then Return (bytes / 1073741824.0).ToString("0.0") & " GB"
        If bytes >= 1048576L Then Return (bytes / 1048576.0).ToString("0.0") & " MB"
        If bytes >= 1024L Then Return (bytes / 1024.0).ToString("0") & " KB"
        Return bytes.ToString() & " B"
    End Function

    ''' <summary>把若干控件按给定行高塞进卡片，返回整体高度。</summary>
    Private Function FillCard(card As OreCard, rows As List(Of KeyValuePair(Of Control, Integer))) As Integer
        Dim t As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .BackColor = Theme.Raised}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim total As Integer = 0
        For Each kv As KeyValuePair(Of Control, Integer) In rows
            t.RowStyles.Add(New RowStyle(SizeType.Absolute, kv.Value))
            Dim c As Control = kv.Key
            c.Dock = DockStyle.Fill
            t.Controls.Add(c, 0, t.RowStyles.Count - 1)
            total += kv.Value
        Next
        card.Controls.Add(t)
        Return total
    End Function

    Private Sub BuildUi()
        Dim header As Panel = Ui.Header("设置", "登录后下载更顺畅；其它选项保持默认就能用")

        Dim scroll As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep, .Padding = New Padding(18, 8, 18, 12)}

        ' ---- 账号 ----
        Dim accountCard As OreCard = Ui.Card()
        Dim row As FlowLayoutPanel = Ui.ButtonRow(
            Ui.Button("登录账号", OreButtonVariant.Primary, 130, 36),
            Ui.Button("退出登录", OreButtonVariant.Ghost, 110, 36),
            Ui.Button("打开我的数据文件夹", OreButtonVariant.Ghost, 170, 36))
        row.Dock = DockStyle.Fill
        row.WrapContents = False
        AddHandler row.Controls(0).Click, Sub() AppState.Auth.StartLoginAsync()
        AddHandler row.Controls(1).Click, Sub()
                                              AppState.Auth.Logout()
                                              MainForm.Current.RefreshAccount()
                                          End Sub
        AddHandler row.Controls(2).Click, Sub() ShellRunner.Open(AppConfig.DataDir)
        Dim accountTip As Label = Ui.Label("登录后下载更顺畅，也能看到自己的使用情况。没登录也能用，只是次数少一些。",
                                           Theme.SmallFont, Theme.TextDimmer)
        accountTip.TextAlign = ContentAlignment.MiddleLeft
        Dim accountH As Integer = FillCard(accountCard, New List(Of KeyValuePair(Of Control, Integer)) From {
            New KeyValuePair(Of Control, Integer)(Ui.Label("账号", Theme.H2Font, Theme.Text), 42),
            New KeyValuePair(Of Control, Integer)(_account, 32),
            New KeyValuePair(Of Control, Integer)(accountTip, 36),
            New KeyValuePair(Of Control, Integer)(row, 60)})

        ' ---- 常用选项 ----
        Dim optCard As OreCard = Ui.Card()
        Dim pickDownload As OreButton = Ui.Button("浏览…", OreButtonVariant.Ghost, 90, 32)
        AddHandler pickDownload.Click, Sub() _download.TextValue = Ui.PickFolder(_download.TextValue)
        Dim pickRoot As OreButton = Ui.Button("浏览…", OreButtonVariant.Ghost, 90, 32)
        AddHandler pickRoot.Click, Sub() _installRoot.TextValue = Ui.PickFolder(_installRoot.TextValue)
        Dim browseRow As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 3, .BackColor = Theme.Raised}
        browseRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        browseRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 96))
        browseRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        browseRow.Controls.Add(pickRoot, 1, 0)
        Dim browseRow2 As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 3, .BackColor = Theme.Raised}
        browseRow2.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        browseRow2.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 96))
        browseRow2.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        browseRow2.Controls.Add(pickDownload, 1, 0)
        Dim save As OreButton = Ui.Button("保存", OreButtonVariant.Primary, 110, 34)
        AddHandler save.Click, Sub() SaveSettings()
        Dim saveHost As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 3, .BackColor = Theme.Raised}
        saveHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 110))
        saveHost.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        saveHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 10))
        saveHost.Controls.Add(save, 0, 0)
        Dim openDl As OreButton = Ui.Button("打开下载目录", OreButtonVariant.Ghost, 150, 34)
        AddHandler openDl.Click, Sub() ShellRunner.Open(AppConfig.Current.DownloadDir)
        Dim cleanDl As OreButton = Ui.Button("清理未完成的分片", OreButtonVariant.Ghost, 170, 34)
        AddHandler cleanDl.Click, Sub()
                                       MirrorDownloader.CleanupPartFiles(AppConfig.Current.DownloadDir)
                                       Say("已清理下载目录里的 .part 分片")
                                       RefreshCacheInfo()
                                   End Sub
        Dim cacheRow As New FlowLayoutPanel() With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.LeftToRight,
                                                    .WrapContents = False, .BackColor = Theme.Raised}
        cacheRow.Controls.Add(openDl)
        cacheRow.Controls.Add(cleanDl)
        _cacheLabel.AutoSize = False
        _cacheLabel.TextAlign = ContentAlignment.MiddleLeft
        Dim optH As Integer = FillCard(optCard, New List(Of KeyValuePair(Of Control, Integer)) From {
            New KeyValuePair(Of Control, Integer)(Ui.Label("常用选项", Theme.H2Font, Theme.Text), 42),
            New KeyValuePair(Of Control, Integer)(_autoRegister, 38),
            New KeyValuePair(Of Control, Integer)(_autoDelete, 38),
            New KeyValuePair(Of Control, Integer)(_cacheLabel, 28),
            New KeyValuePair(Of Control, Integer)(cacheRow, 44),
            New KeyValuePair(Of Control, Integer)(Ui.Label("下载线程数（同时下几个文件；默认 8，网络好可以调高）", Theme.SmallFont, Theme.TextDim), 30),
            New KeyValuePair(Of Control, Integer)(_threads, 48),
            New KeyValuePair(Of Control, Integer)(Ui.Label("默认架构", Theme.SmallFont, Theme.TextDim), 30),
            New KeyValuePair(Of Control, Integer)(_arch, 48),
            New KeyValuePair(Of Control, Integer)(_installRoot, 82),
            New KeyValuePair(Of Control, Integer)(browseRow, 48),
            New KeyValuePair(Of Control, Integer)(_download, 82),
            New KeyValuePair(Of Control, Integer)(browseRow2, 48),
            New KeyValuePair(Of Control, Integer)(saveHost, 58)})

        ' ---- 外观 ----
        Dim themeCard As OreCard = Ui.Card()
        _theme.Items.AddRange(New Object() {"深色（默认）", "深蓝", "深绿", "浅色", "自定义背景图"})
        Dim themeNames As String() = {"dark", "blue", "green", "light", "custom"}
        _theme.SelectedIndex = Math.Max(0, Array.IndexOf(themeNames, AppConfig.Current.Theme))
        AddHandler _theme.SelectedIndexChanged, Sub() ApplyThemeChoice()
        Dim pickImage As OreButton = Ui.Button("选择背景图片…", OreButtonVariant.Ghost, 150, 34)
        AddHandler pickImage.Click, Sub()
                                        Dim f As String = Ui.PickFile("图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif|全部文件|*.*", "")
                                        If f = "" Then Return
                                        AppConfig.Current.ThemeImage = f
                                        AppConfig.Current.Theme = "custom"
                                        AppConfig.Current.Save()
                                        _theme.SelectedIndex = 4
                                        Theme.ApplyPreset(Theme.ThemePreset.Custom, Theme.CustomAccent, f)
                                        Dim home As HomePage = TryCast(MainForm.Current.PageAt(0), HomePage)
                                        If home IsNot Nothing Then home.RefreshStage()
                                    End Sub
        Dim imageHost As New TableLayoutPanel() With {.Dock = DockStyle.Fill, .ColumnCount = 3, .BackColor = Theme.Raised}
        imageHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 160))
        imageHost.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        imageHost.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 10))
        imageHost.Controls.Add(pickImage, 0, 0)
        Dim themeH As Integer = FillCard(themeCard, New List(Of KeyValuePair(Of Control, Integer)) From {
            New KeyValuePair(Of Control, Integer)(Ui.Label("外观", Theme.H2Font, Theme.Text), 42),
            New KeyValuePair(Of Control, Integer)(_theme, 48),
            New KeyValuePair(Of Control, Integer)(imageHost, 54)})

        ' 内容表：固定高度 -> AutoScroll 才滚得动
        Dim content As TableLayoutPanel = Ui.PageTable(
            New List(Of Control)(New Control() {accountCard, optCard, themeCard}),
            New List(Of Integer)(New Integer() {accountH + 44, optH + 44, themeH + 44}))
        content.Dock = DockStyle.Top
        content.Height = accountH + optH + themeH + 200
        content.Padding = New Padding(0, 0, 0, 12)
        scroll.Controls.Add(content)

        ' 不再占一行日志框（那是给开发者看的），整页留给设置项
        Me.Controls.Add(Ui.PageTable(
            New List(Of Control)(New Control() {header, scroll}),
            New List(Of Integer)(New Integer() {98, 0})))
    End Sub

    Private Sub ApplyThemeChoice()
        Dim presets As String() = {"dark", "blue", "green", "light", "custom"}
        Dim names As String() = {"Dark", "Blue", "Green", "Light", "Custom"}
        Dim idx As Integer = Math.Max(0, Math.Min(4, _theme.SelectedIndex))
        AppConfig.Current.Theme = presets(idx)
        AppConfig.Current.Save()
        Theme.ApplyPreset(CType([Enum].Parse(GetType(Theme.ThemePreset), names(idx)), Theme.ThemePreset),
                          Theme.CustomAccent, If(idx = 4, AppConfig.Current.ThemeImage, ""))
        Say("外观已切换为：" & Convert.ToString(_theme.SelectedItem))
    End Sub

    Private Sub SaveSettings()
        Dim s As AppSettings = AppConfig.Current
        s.DownloadDir = _download.TextValue.Trim()
        s.DefaultInstallRoot = _installRoot.TextValue.Trim()
        If _arch.SelectedIndex = 1 Then
            s.DefaultArch = "x86"
        ElseIf _arch.SelectedIndex = 2 Then
            s.DefaultArch = "arm"
        Else
            s.DefaultArch = "x64"
        End If
        s.AutoRegisterInstance = _autoRegister.Checked
        s.AutoDeleteInstaller = _autoDelete.Checked
        s.DownloadThreads = New Integer() {4, 8, 12, 16, 24, 32}(Math.Max(0, Math.Min(5, _threads.SelectedIndex)))
        s.Save()
        Say("已保存")
    End Sub

    Private Sub RefreshAccount()
        If _account.InvokeRequired Then
            _account.BeginInvoke(New Action(AddressOf RefreshAccount))
            Return
        End If
        _account.Text = AppState.Auth.StatusText()
    End Sub

    Private Sub Say(text As String)
        If _log.InvokeRequired Then
            _log.BeginInvoke(New Action(Of String)(AddressOf Say), text)
            Return
        End If
        _log.Text = text & Environment.NewLine & _log.Text
        MainForm.Current.SetStatus(text)
    End Sub

End Class
