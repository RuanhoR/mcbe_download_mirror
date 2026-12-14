' 首页：只列本地已安装的东西（MC 原版 / BDS 服务器 / 下载好的启动器），不发任何网络请求。
' 左下角：选一个 → 点「启动！」；没装东西时引导去版本库。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

Friend Class HomePage
    Inherits UserControl
    Implements IPageActivated

    Private Enum HomeKind
        Mc
        Bds
        Launcher
    End Enum

    Private Class HomeEntry
        Public Kind As HomeKind
        Public Installed As GameInstance = Nothing
        Public LauncherPath As String = ""
        Public Label As String = ""

        Public Overrides Function ToString() As String
            Return Label
        End Function
    End Class

    Private ReadOnly _combo As New OreSelect()
    Private ReadOnly _launch As OreButton = Ui.Button("启 动 !", OreButtonVariant.Primary, 260, 76)
    Private ReadOnly _settings As OreButton = Ui.Button("设置", OreButtonVariant.Ghost, 612, 42)
    Private ReadOnly _entries As New List(Of HomeEntry)()
    ' 左上角玩家卡：头像 + 昵称 + 账号类型（离线名改了就跟着换头像）
    Private ReadOnly _avatar As New PictureBox()
    Private ReadOnly _playerName As Label = Ui.Label("", Theme.H2Font, Theme.Text)
    Private ReadOnly _playerType As Label = Ui.Label("", Theme.SmallFont, Theme.TextDimmer)

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Dock = DockStyle.Fill
        BuildUi()
        AddHandler Me.VisibleChanged, Sub()
                                          If Me.Visible Then Reload()
                                      End Sub
    End Sub

    Private Sub BuildUi()
        ' 上方：留给用户自定义图片（默认留白）；下方左下角：选择 + 启动，再下面是同宽的设置
        Dim root As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2, .BackColor = Theme.Deep}
        root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        root.RowStyles.Add(New RowStyle(SizeType.Absolute, 278))

        Dim stage As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep}
        AddHandler stage.Paint, AddressOf PaintStage

        Dim bottom As New Panel() With {.Dock = DockStyle.Fill, .BackColor = Theme.Deep, .Padding = New Padding(28, 0, 28, 22)}
        Dim grid As New TableLayoutPanel() With {
            .Dock = DockStyle.Fill, .ColumnCount = 3, .RowCount = 2, .BackColor = Theme.Deep}
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 300))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 12))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        grid.RowStyles.Add(New RowStyle(SizeType.Absolute, 78))
        grid.RowStyles.Add(New RowStyle(SizeType.Absolute, 54))

        _combo.Dock = DockStyle.Fill
        _combo.Margin = New Padding(0, 14, 0, 10)
        _combo.Font = Theme.BodyFont
        _launch.Dock = DockStyle.Fill
        _launch.Margin = New Padding(0, 8, 0, 8)
        _launch.Font = Theme.H1Font
        AddHandler _launch.Click, AddressOf OnLaunch

        _settings.Dock = DockStyle.Fill
        _settings.Margin = New Padding(0, 8, 0, 0)
        AddHandler _settings.Click, Sub() MainForm.Current.Navigate(6)

        grid.Controls.Add(_combo, 0, 0)
        grid.Controls.Add(_launch, 2, 0)
        grid.Controls.Add(_settings, 0, 1)
        grid.SetColumnSpan(_settings, 3)
        Dim playerRow As New Panel() With {.Dock = DockStyle.Top, .Height = 86, .BackColor = Theme.Deep}
        _avatar.Size = New Size(64, 64)
        _avatar.SizeMode = PictureBoxSizeMode.Zoom
        _avatar.BackColor = Theme.Deep
        _avatar.Location = New Point(0, 2)
        _playerName.AutoSize = False
        _playerName.SetBounds(78, 10, 560, 30)
        _playerType.AutoSize = False
        _playerType.SetBounds(78, 40, 560, 24)
        playerRow.Controls.Add(_avatar)
        playerRow.Controls.Add(_playerName)
        playerRow.Controls.Add(_playerType)
        grid.Dock = DockStyle.Fill
        bottom.Controls.Add(grid)
        ' 注意顺序：先放 Fill 的 grid，再放 Dock=Top 的玩家卡，否则 grid 会盖住头像那一行
        bottom.Controls.Add(playerRow)

        root.Controls.Add(stage, 0, 0)
        root.Controls.Add(bottom, 0, 1)
        Me.Controls.Add(root)
    End Sub

    ''' <summary>中间大区域：有自定义图片就按比例铺满（裁切），没有就留白。</summary>
    Private Sub PaintStage(sender As Object, e As PaintEventArgs)
        Dim p As Panel = DirectCast(sender, Panel)
        Theme.Fill(e.Graphics, p.ClientRectangle, Theme.Deep)
        Dim path As String = Theme.BackgroundImagePath
        If String.IsNullOrEmpty(path) Then path = AppConfig.Current.ThemeImage
        If String.IsNullOrEmpty(path) OrElse Not IO.File.Exists(path) Then Return
        Try
            Using fs As New IO.FileStream(path, IO.FileMode.Open, IO.FileAccess.Read, IO.FileShare.Read)
                Using img As Image = Image.FromStream(fs)
                    Dim scale As Double = Math.Max(p.ClientSize.Width / img.Width, p.ClientSize.Height / img.Height)
                    Dim w As Integer = CInt(img.Width * scale)
                    Dim h As Integer = CInt(img.Height * scale)
                    Dim x As Integer = (p.ClientSize.Width - w) \ 2
                    Dim y As Integer = (p.ClientSize.Height - h) \ 2
                    e.Graphics.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                    e.Graphics.DrawImage(img, New Rectangle(x, y, w, h))
                End Using
            End Using
        Catch
        End Try
    End Sub

    ''' <summary>换图后重画中间区域。</summary>
    Public Sub RefreshStage()
        For Each c As Control In Me.Controls
            If TypeOf c Is TableLayoutPanel Then
                For Each sub2 As Control In c.Controls
                    If TypeOf sub2 Is Panel Then sub2.Invalidate()
                Next
            End If
        Next
    End Sub

    ''' <summary>首页只用本地已安装列表，不发任何网络请求（头像除外，单独异步加载且走缓存）。</summary>
    Public Sub OnActivated() Implements IPageActivated.OnActivated
        FillItems()
        RefreshPlayer()
    End Sub

    ''' <summary>刷新左下角的玩家卡：昵称、账号类型、头像。</summary>
    Friend Sub RefreshPlayer()
        Dim a As JavaAccount = MinecraftAuth.Current
        _playerName.Text = a.Name
        If a.IsMicrosoft Then
            _playerType.Text = "微软正版账号 · 使用正版皮肤"
        ElseIf a.IsExternal Then
            _playerType.Text = a.StatusText & " · 使用皮肤站皮肤"
        Else
            _playerType.Text = "离线账号 · 默认皮肤（去「Java 版 · 设置」输入名称可换头像）"
        End If
        Dim ignored As Threading.Tasks.Task = LoadAvatarAsync(SkinService.CurrentKey())
    End Sub

    Private Async Function LoadAvatarAsync(key As String) As Threading.Tasks.Task
        Try
            Dim img As Image = Await SkinService.LoadHeadAsync(key)
            If img Is Nothing OrElse Me.IsDisposed Then Return
            Dim rounded As Image = SkinService.RoundImage(img, 64, 10)
            If _avatar.InvokeRequired Then
                _avatar.BeginInvoke(New Action(Sub()
                                                   If Not _avatar.IsDisposed Then _avatar.Image = rounded
                                               End Sub))
            Else
                _avatar.Image = rounded
            End If
        Catch ex As Exception
            Logger.Warn("首页头像加载失败：" & ex.Message)
        End Try
    End Function

    Public Function Reload() As Threading.Tasks.Task
        FillItems()
        RefreshPlayer()
        Return Threading.Tasks.Task.CompletedTask
    End Function

    Private Sub FillItems()
        Dim keep As String = If(_combo.SelectedItem IsNot Nothing, _combo.SelectedItem.ToString(), "")
        _entries.Clear()
        _combo.Items.Clear()

        Dim mcs As New List(Of GameInstance)()
        Dim bdss As New List(Of GameInstance)()
        For Each i As GameInstance In InstanceStore.Items
            If i.Build = "bds" Then
                bdss.Add(i)
            Else
                mcs.Add(i)
            End If
        Next
        mcs.Sort(Function(a, b) String.CompareOrdinal(b.LastLaunch, a.LastLaunch))
        bdss.Sort(Function(a, b) String.CompareOrdinal(b.LastLaunch, a.LastLaunch))

        For Each i As GameInstance In mcs
            Dim e As New HomeEntry()
            e.Kind = HomeKind.Mc
            e.Installed = i
            e.Label = i.Name & "（" & i.Version & "）"
            _entries.Add(e)
        Next
        For Each i As GameInstance In bdss
            Dim e As New HomeEntry()
            e.Kind = HomeKind.Bds
            e.Installed = i
            e.Label = "服务器：" & i.Name & "（" & i.Version & "）"
            _entries.Add(e)
        Next
        ' Java 版（含整合包）也算「已安装」，否则首页根本选不到 Java 版，启动按钮永远是灰的
        Dim javaCount As Integer = 0
        For Each ver As String In JavaInstaller.InstalledVersions()
            Dim j As GameInstance = InstanceStore.JavaInstance(ver)
            Dim e As New HomeEntry()
            e.Kind = HomeKind.Mc
            e.Installed = j
            e.Label = If(j.Name = "Java " & ver, j.Name, j.Name & "（" & ver & "）")
            _entries.Add(e)
            javaCount += 1
        Next
        For Each e As HomeEntry In _entries
            _combo.Items.Add(e)
        Next

        If _entries.Count = 0 Then
            _combo.Items.Add("（还没有安装任何东西，先去「版本库」下载）")
            _combo.SelectedIndex = 0
            _launch.Enabled = False
            MainForm.Current.SetStatus("还没有可启动的内容，先去「版本库」下载")
            Return
        End If

        _launch.Enabled = True
        Dim idx As Integer = 0
        If keep <> "" Then
            For i As Integer = 0 To _entries.Count - 1
                If _entries(i).ToString() = keep Then idx = i : Exit For
            Next
        End If
        _combo.SelectedIndex = idx
        MainForm.Current.SetStatus("已安装：" & mcs.Count.ToString() & " 个基岩版 · " & javaCount.ToString() &
                                   " 个 Java 版 · " & bdss.Count.ToString() & " 个服务器")
    End Sub

    Private Async Sub OnLaunch()
        Dim e As HomeEntry = TryCast(_combo.SelectedItem, HomeEntry)
        If e Is Nothing Then Return


        Dim inst As GameInstance = e.Installed
        If inst Is Nothing Then Return
        MainForm.Current.SetStatus("正在启动 " & inst.Name & " …")

        ' Java 版（原版 / 加载器 / 整合包）走自己的启动器，正版/外置/离线身份都在里面处理
        If inst.Build = "java" Then
            MainForm.Current.SetStatus("正在检查 Java 运行时 …")
            Dim jr As JavaLaunchResult = Await JavaLauncher.LaunchAsync(inst.Version, AppConfig.Current.JavaPlayerName)
            MainForm.Current.SetStatus(jr.Message)
            If Not jr.Success Then
                MessageBox.Show(jr.Message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Else
                inst.LastLaunch = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            End If
            Return
        End If

        Dim r As LaunchResult = If(inst.Build = "bds", BdsManager.Launch(inst), InstanceLauncher.Launch(inst))
        MainForm.Current.SetStatus(r.Message)
        If Not r.Success Then
            Dim ids As List(Of String) = r.DiagnosisIds
            If ids.Count = 0 Then ids = Diagnostics.DiagnoseLaunch(inst, r.Message)
            MainForm.Current.ShowDiagnostics(ids, r.Message)
        Else
            inst.LastLaunch = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        End If
    End Sub
End Class
