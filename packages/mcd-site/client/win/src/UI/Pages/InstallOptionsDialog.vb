' 「下载并安装」时弹出的安装参数窗：GDK 静默参数 / UWP 部署参数 / 通用登记，
' 底部实时显示将要执行的完整命令行。点「开始安装」才真正下载 + 安装。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

Friend Class InstallOptionsDialog
    Inherits Form

    Public ReadOnly Result As New InstallOptions()

    Private ReadOnly _silent As New OreSelect()
    Private ReadOnly _dir As OreTextField = Ui.Field("/DIR= 安装目录（绝对路径，留空用默认）", "")
    Private ReadOnly _logPath As OreTextField = Ui.Field("/LOG= 日志路径（留空自动）", "")
    Private ReadOnly _enableLog As OreCheckBox = Ui.Check("/LOG 写安装日志", True)
    Private ReadOnly _desktop As OreCheckBox = Ui.Check("/MERGETASKS=desktopicon 桌面快捷方式")
    Private ReadOnly _editorDesktop As OreCheckBox = Ui.Check("/MERGETASKS=editordesktopicon 编辑器桌面快捷方式")
    Private ReadOnly _editorStart As OreCheckBox = Ui.Check("/MERGETASKS=editorstartmenuicon 编辑器开始菜单")
    Private ReadOnly _noRestart As OreCheckBox = Ui.Check("/NORESTART 禁止安装后重启", True)
    Private ReadOnly _elevate As OreCheckBox = Ui.Check("以管理员身份运行", True)
    Private ReadOnly _skipPreflight As OreCheckBox = Ui.Check("跳过 GamingServices 前置检查（高级）")
    Private ReadOnly _extra As OreTextField = Ui.Field("额外参数", "")
    Private ReadOnly _frameworkFirst As OreCheckBox = Ui.Check("先安装 Minecraft 框架包")
    Private ReadOnly _frameworkPath As OreTextField = Ui.Field("框架包路径（可选，也是 -DependencyPath）", "")
    Private ReadOnly _forceReinstall As OreCheckBox = Ui.Check("先卸载同族包再安装（0x80073CFB/CF3，先备份存档）")
    Private ReadOnly _instanceName As OreTextField = Ui.Field("实例名称（安装后登记，便于多实例管理）", "")
    Private ReadOnly _command As Label = Ui.Label("命令行预览：—", Theme.SmallFont, Theme.TextDimmer)

    Private ReadOnly _seed As InstallOptions

    Public Sub New(seed As InstallOptions)
        _seed = seed
        Me.Text = "安装参数 · " & If(String.IsNullOrEmpty(seed.Version), "Minecraft", seed.Version)
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.StartPosition = FormStartPosition.CenterParent
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.ShowInTaskbar = False
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.Text
        Me.Font = Theme.BodyFont
        Me.AutoScaleMode = AutoScaleMode.None
        Me.ClientSize = New Size(720, 660)

        BuildUi()
        LoadSeed()
        UpdateCommand()

        Dim wa As Rectangle = Screen.FromPoint(Cursor.Position).WorkingArea
        If Me.Height > wa.Height - 40 Then Me.Height = wa.Height - 40
    End Sub

    Private Sub BuildUi()
        Dim head As New Panel() With {.Dock = DockStyle.Top, .Height = 64, .BackColor = Theme.Deep, .Padding = New Padding(18, 10, 18, 6)}
        Dim title As Label = Ui.Label("安装参数 · " & If(String.IsNullOrEmpty(_seed.Version), "", _seed.Version), Theme.H2Font, Theme.Text)
        title.Dock = DockStyle.Top : title.Height = 30
        Dim sub2 As Label = Ui.Label("GDK 会拼成 setup.exe 的静默参数；UWP 走 Add-AppxPackage。确认后开始下载并安装。",
                                     Theme.SmallFont, Theme.TextDimmer)
        sub2.Dock = DockStyle.Top : sub2.Height = 22
        head.Controls.Add(sub2)
        head.Controls.Add(title)

        Dim scroll As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Theme.Deep, .Padding = New Padding(18, 4, 12, 8)}

        Dim body As New TableLayoutPanel() With {.Dock = DockStyle.Top, .ColumnCount = 1, .AutoSize = True, .BackColor = Theme.Deep}
        body.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        Dim rows As New List(Of Control)()
        rows.Add(Section("GDK（exe）静默安装"))
        _silent.Items.AddRange(New Object() {"SILENT（显示进度）", "VERYSILENT（完全静默）", "INTERACTIVE（显示向导）"})
        _silent.SelectedIndex = 0
        _silent.Height = 30
        rows.Add(_silent)
        rows.Add(_dir)
        rows.Add(_enableLog)
        rows.Add(_logPath)
        rows.Add(_desktop)
        rows.Add(_editorDesktop)
        rows.Add(_editorStart)
        rows.Add(_noRestart)
        rows.Add(_elevate)
        rows.Add(_skipPreflight)
        rows.Add(_extra)
        rows.Add(Section("UWP（Appx）部署"))
        rows.Add(_frameworkFirst)
        rows.Add(_frameworkPath)
        rows.Add(_forceReinstall)
        rows.Add(Section("通用"))
        rows.Add(_instanceName)

        For Each c As Control In rows
            c.Dock = DockStyle.Top
            If TypeOf c Is OreTextField Then
                c.Height = 58
            ElseIf TypeOf c Is OreCheckBox Then
                c.Height = 26
            ElseIf TypeOf c Is OreSelect Then
                c.Height = 30
            End If
            body.Controls.Add(c)
        Next


        For Each c As Control In New Control() {_silent, _dir, _logPath, _extra, _frameworkPath, _instanceName}
            If TypeOf c Is OreTextField Then
                AddHandler DirectCast(c, OreTextField).TextChanged, Sub() UpdateCommand()
            End If
        Next
        AddHandler _silent.SelectedIndexChanged, Sub() UpdateCommand()
        For Each cb As OreCheckBox In New OreCheckBox() {_enableLog, _desktop, _editorDesktop, _editorStart,
                                                          _noRestart, _elevate, _skipPreflight, _frameworkFirst, _forceReinstall}
            AddHandler cb.CheckedChanged, Sub() UpdateCommand()
        Next

        scroll.Controls.Add(body)

        Dim foot As New Panel() With {.Dock = DockStyle.Bottom, .Height = 62, .BackColor = Theme.Deep, .Padding = New Padding(18, 10, 14, 10)}
        Dim ok As OreButton = Ui.Button("开始下载并安装", OreButtonVariant.Primary, 168, 38)
        ok.Dock = DockStyle.Right
        AddHandler ok.Click, AddressOf OnConfirm
        Dim cancel As OreButton = Ui.Button("取消", OreButtonVariant.Ghost, 96, 38)
        cancel.Dock = DockStyle.Right
        AddHandler cancel.Click, Sub()
                                     Me.DialogResult = DialogResult.Cancel
                                     Me.Close()
                                 End Sub
        Dim hint As Label = Ui.Label("下载源：移动云盘镜像 · 解析额度见主界面右上角", Theme.SmallFont, Theme.TextDimmer)
        hint.Dock = DockStyle.Left
        hint.Width = 380
        hint.TextAlign = ContentAlignment.MiddleLeft
        foot.Controls.Add(cancel)
        foot.Controls.Add(ok)
        foot.Controls.Add(hint)

        ' 命令行预览固定在底部：确认参数时最该看到的就是它
        Dim cmdPanel As New Panel() With {.Dock = DockStyle.Bottom, .Height = 58, .BackColor = Theme.Sunken, .Padding = New Padding(16, 8, 16, 6)}
        _command.Dock = DockStyle.Fill
        _command.Font = Theme.MonoFont
        _command.ForeColor = Theme.TextDim
        cmdPanel.Controls.Add(_command)

        Me.Controls.Add(scroll)
        Me.Controls.Add(cmdPanel)
        Me.Controls.Add(foot)
        Me.Controls.Add(head)
    End Sub

    Private Function Section(text As String) As Label
        Dim l As Label = Ui.Label(text, Theme.BoldFont, Theme.TextDim)
        l.Height = 34
        l.TextAlign = ContentAlignment.BottomLeft
        Return l
    End Function

    Private Sub LoadSeed()
        _silent.SelectedIndex = If(_seed.SilentMode = "VERYSILENT", 1, If(_seed.SilentMode = "INTERACTIVE", 2, 0))
        _dir.TextValue = _seed.InstallDir
        _logPath.TextValue = _seed.LogPath
        _enableLog.Checked = _seed.EnableLog
        _desktop.Checked = _seed.DesktopIcon
        _editorDesktop.Checked = _seed.EditorDesktopIcon
        _editorStart.Checked = _seed.EditorStartMenuIcon
        _noRestart.Checked = _seed.NoRestart
        _elevate.Checked = _seed.Elevate
        _skipPreflight.Checked = _seed.SkipPreflight
        _extra.TextValue = _seed.ExtraArgs
        _frameworkFirst.Checked = _seed.InstallFrameworkFirst
        _frameworkPath.TextValue = _seed.FrameworkPath
        _forceReinstall.Checked = _seed.ForceReinstall
        _instanceName.TextValue = _seed.InstanceName
    End Sub

    Private Function Collect() As InstallOptions
        Dim o As New InstallOptions()
        o.Version = _seed.Version
        o.Arch = _seed.Arch
        o.InstanceName = _instanceName.TextValue.Trim()
        o.SilentMode = If(_silent.SelectedIndex = 1, "VERYSILENT", If(_silent.SelectedIndex = 2, "INTERACTIVE", "SILENT"))
        o.InstallDir = _dir.TextValue.Trim()
        o.EnableLog = _enableLog.Checked
        o.LogPath = _logPath.TextValue.Trim()
        o.DesktopIcon = _desktop.Checked
        o.EditorDesktopIcon = _editorDesktop.Checked
        o.EditorStartMenuIcon = _editorStart.Checked
        o.NoRestart = _noRestart.Checked
        o.Elevate = _elevate.Checked
        o.SkipPreflight = _skipPreflight.Checked
        o.ExtraArgs = _extra.TextValue.Trim()
        o.DependencyPath = _frameworkPath.TextValue.Trim()
        o.InstallFrameworkFirst = _frameworkFirst.Checked
        o.FrameworkPath = _frameworkPath.TextValue.Trim()
        o.ForceReinstall = _forceReinstall.Checked
        Return o
    End Function

    Private Sub UpdateCommand()
        Dim o As InstallOptions = Collect()
        _command.Text = "命令行预览：setup.exe " & o.BuildArguments() & vbCrLf &
                        "校验：" & If(o.ValidateGdk() = "", "/DIR 合法", o.ValidateGdk())
    End Sub

    Private Sub OnConfirm(sender As Object, e As EventArgs)
        Dim o As InstallOptions = Collect()
        CopyTo(Result, o)
        Me.DialogResult = DialogResult.OK
        Me.Close()
    End Sub

    Private Shared Sub CopyTo(target As InstallOptions, src As InstallOptions)
        target.Version = src.Version
        target.Arch = src.Arch
        target.InstanceName = src.InstanceName
        target.SilentMode = src.SilentMode
        target.InstallDir = src.InstallDir
        target.EnableLog = src.EnableLog
        target.LogPath = src.LogPath
        target.DesktopIcon = src.DesktopIcon
        target.EditorDesktopIcon = src.EditorDesktopIcon
        target.EditorStartMenuIcon = src.EditorStartMenuIcon
        target.NoRestart = src.NoRestart
        target.Elevate = src.Elevate
        target.SkipPreflight = src.SkipPreflight
        target.ExtraArgs = src.ExtraArgs
        target.DependencyPath = src.DependencyPath
        target.InstallFrameworkFirst = src.InstallFrameworkFirst
        target.FrameworkPath = src.FrameworkPath
        target.ForceReinstall = src.ForceReinstall
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Theme.ApplyDarkChrome(Me)
    End Sub
End Class
