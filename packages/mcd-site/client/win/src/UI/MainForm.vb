' 主窗口（面向普通用户）：
'   第 0 行  标题条：MCDownload - All version download For Minecraft + 账号 + 窗口按钮
'   第 1 行  功能页签：首页 / 版本库 / 实例 / 设置
'   第 2 行  页面内容
'   第 3 行  状态条
' 全部用 TableLayoutPanel 固定行列，不做 Dock 叠放，避免侧栏压内容那类问题。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Friend Class MainForm
    Inherits Form

    ' 无边框窗口的拖动交给系统处理：比手算坐标稳，最大化时拖动还会自动还原
    Private Const WM_NCLBUTTONDOWN As Integer = &HA1
    Private Const HTCAPTION As Integer = 2
    <DllImport("user32.dll")>
    Private Shared Function ReleaseCapture() As Boolean
    End Function
    <DllImport("user32.dll", CharSet:=CharSet.Auto)>
    Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    ''' <summary>开始拖动窗口：挂在标题条上任何可点区域（含标题文字、logo）。</summary>
    Private Sub BeginDrag()
        If Me.WindowState = FormWindowState.Maximized Then
            ' 最大化时交给系统：拖一下会自动还原窗口
            ReleaseCapture()
            SendMessage(Me.Handle, WM_NCLBUTTONDOWN, CType(HTCAPTION, IntPtr), IntPtr.Zero)
            Return
        End If
        ReleaseCapture()
        SendMessage(Me.Handle, WM_NCLBUTTONDOWN, CType(HTCAPTION, IntPtr), IntPtr.Zero)
    End Sub

    Public Shared Property Current As MainForm = Nothing

    Private ReadOnly _titleBar As New Panel()
    Private ReadOnly _tabBar As New Panel()
    Private ReadOnly _content As New Panel()
    Private ReadOnly _statusBar As New Panel()
    Private ReadOnly _rootTable As New TableLayoutPanel()
    Private ReadOnly _pages As New Dictionary(Of String, Control)()
    Private ReadOnly _tabs As New List(Of OreTab)()
    Private _activeIndex As Integer = 0
    Private ReadOnly _account As New Label()
    Private ReadOnly _status As New Label()
    ' 下载条放在顶部导航栏右侧（用户要求：进度、速度、暂停/恢复都在导航栏这一栏里）
    Private ReadOnly _dlWidget As New OreDownloadBar()
    Private ReadOnly _dlTimer As New Timer()
    Private _maxBtn As OreButton = Nothing
    Private _maximized As Boolean = False
    Private _lastToggle As Integer = 0
    Private _restoreBounds As Rectangle = Rectangle.Empty
    Private _dragging As Boolean = False
    Private _dragStart As Point

    Private ReadOnly NavItems As String() = {"首页", "版本库", "实例", "BDS 服务器", "Java 版", "百宝箱", "设置"}

    Public Sub New()
        Me.Text = "MCDownload - All version download For Minecraft"
        Me.StartPosition = FormStartPosition.CenterScreen
        Dim wa As Rectangle = Screen.PrimaryScreen.WorkingArea
        Me.Size = New Size(Math.Min(1280, wa.Width - 120), Math.Min(820, wa.Height - 100))
        Me.MinimumSize = New Size(Math.Min(1080, wa.Width - 60), Math.Min(700, wa.Height - 60))
        Me.FormBorderStyle = FormBorderStyle.None
        Me.BackColor = Theme.Border
        Me.ForeColor = Theme.Text
        Me.Font = Theme.BodyFont
        Me.AutoScaleMode = AutoScaleMode.None
        Try
            Dim iconStream As Stream = Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("MCDownload.app.ico")
            If iconStream IsNot Nothing Then
                Me.Icon = New Icon(iconStream)
                iconStream.Dispose()
            End If
        Catch ex As Exception
            Logger.Warn("窗口图标载入失败：" & ex.Message)
        End Try
        Current = Me

        BuildChrome()
        BuildTabs()
        BuildDownloadWidget()
        BuildContent()
        BuildStatus()
        BuildRootLayout()

        AddHandler AppState.Auth.LoginStateChanged, AddressOf OnLoginState
        AddHandler Logger.LineWritten, AddressOf OnLogLine
        AddHandler DownloadHub.TaskCompleted, AddressOf OnDownloadCompleted
        AddHandler _dlTimer.Tick, AddressOf OnDownloadTick
        _dlTimer.Interval = 250
        _dlTimer.Start()
        RefreshAccount()
        Navigate(0)
        If Environment.GetEnvironmentVariable("MCD_UI_DUMP") = "1" Then
            Try
                UiDump.Dump(Me, Path.Combine(AppConfig.DataDir, "ui-dump.txt"))
            Catch ex As Exception
                Logger.Warn("UI dump 失败：" & ex.Message)
            End Try
        End If
    End Sub

    Private Sub BuildChrome()
        _titleBar.Dock = DockStyle.Fill
        _titleBar.BackColor = Theme.Deep
        _titleBar.Padding = New Padding(16, 0, 8, 0)
        AddHandler _titleBar.MouseDown, Sub(s As Object, e As MouseEventArgs)
                                            If e.Button = MouseButtons.Left Then BeginDrag()
                                        End Sub
        AddHandler _titleBar.Paint, Sub(s As Object, e As PaintEventArgs)
                                       Theme.Fill(e.Graphics, New Rectangle(0, _titleBar.Height - 2, _titleBar.Width, 2), Theme.Border)
                                   End Sub

        Dim logo As New Panel()
        logo.Size = New Size(24, 24)
        logo.Location = New Point(16, 11)
        logo.BackColor = Theme.Primary
        AddHandler logo.Paint, Sub(s As Object, e As PaintEventArgs)
                                   Theme.PixelBorder(e.Graphics, e.ClipRectangle, Theme.Border, 2)
                                   Theme.Fill(e.Graphics, New Rectangle(5, 5, 14, 14), Theme.PrimaryLight)
                               End Sub
        Dim title As Label = Ui.Label(Me.Text, Theme.H2Font, Theme.Text)
        title.Location = New Point(50, 6)
        title.Height = 32
        title.Width = 620
        ' 标题文字盖住了标题条中段，必须自己转发拖动，否则按在字上拖不动
        AddHandler title.MouseDown, Sub(s As Object, e As MouseEventArgs)
                                        If e.Button = MouseButtons.Left Then BeginDrag()
                                    End Sub
        AddHandler logo.MouseDown, Sub(s As Object, e As MouseEventArgs)
                                       If e.Button = MouseButtons.Left Then BeginDrag()
                                   End Sub
        AddHandler _account.MouseDown, Sub(s As Object, e As MouseEventArgs)
                                           If e.Button = MouseButtons.Left Then BeginDrag()
                                       End Sub

        _account.Location = New Point(660, 9)
        _account.Height = 26
        _account.TextAlign = ContentAlignment.MiddleRight
        _account.Font = Theme.SmallFont
        _account.ForeColor = Theme.TextDim
        _account.BackColor = Theme.Deep

        Dim min As OreButton = Ui.Button("—", OreButtonVariant.Ghost, 34, 30)
        _maxBtn = Ui.Button("□", OreButtonVariant.Ghost, 34, 30)
        Dim max As OreButton = _maxBtn
        Dim close As OreButton = Ui.Button("×", OreButtonVariant.Ghost, 34, 30)
        AddHandler min.Click, Sub() Me.WindowState = FormWindowState.Minimized
        AddHandler max.Click, Sub() ToggleMaximize()
        AddHandler close.Click, Sub() Me.Close()
        AddHandler _titleBar.DoubleClick, Sub() ToggleMaximize()
        AddHandler logo.DoubleClick, Sub() ToggleMaximize()
        AddHandler title.DoubleClick, Sub() ToggleMaximize()
        AddHandler _account.DoubleClick, Sub() ToggleMaximize()
        AddHandler _titleBar.Resize, Sub()
                                        min.Location = New Point(_titleBar.Width - 118, 8)
                                        max.Location = New Point(_titleBar.Width - 80, 8)
                                        close.Location = New Point(_titleBar.Width - 42, 8)
                                        Dim leftEdge As Integer = Math.Max(600, _titleBar.Width - 640)
                                        _account.Location = New Point(leftEdge, 9)
                                        _account.Width = Math.Max(140, _titleBar.Width - 130 - leftEdge)
                                    End Sub
        _titleBar.Controls.AddRange(New Control() {logo, title, _account, min, max, close})
        min.BringToFront()
        max.BringToFront()
        close.BringToFront()
    End Sub

    ''' <summary>顶部四栏功能页签。</summary>
    Private Sub BuildTabs()
        _tabBar.Dock = DockStyle.Fill
        _tabBar.BackColor = Theme.Deep
        _tabBar.Padding = New Padding(10, 0, 10, 0)
        Dim x As Integer = 10
        For i As Integer = 0 To NavItems.Length - 1
            Dim tab As New OreTab()
            tab.Text = NavItems(i)
            tab.Width = If(NavItems(i).Length <= 2, 96, 120)
            tab.Height = 44
            tab.Location = New Point(x, 2)
            Dim index As Integer = i
            AddHandler tab.Click, Sub() Navigate(index)
            _tabs.Add(tab)
            _tabBar.Controls.Add(tab)
            x += tab.Width + 4
        Next
        AddHandler _tabBar.Paint, Sub(s As Object, e As PaintEventArgs)
                                      Theme.Fill(e.Graphics, New Rectangle(0, _tabBar.Height - 2, _tabBar.Width, 2), Theme.Border)
                                  End Sub
    End Sub

    Private Sub BuildContent()
        _content.Dock = DockStyle.Fill
        _content.BackColor = Theme.Deep
    End Sub

    Private Sub BuildStatus()
        _statusBar.Dock = DockStyle.Fill
        _statusBar.BackColor = Theme.Sunken
        _status.Dock = DockStyle.Fill
        _status.Font = Theme.SmallFont
        _status.ForeColor = Theme.TextDimmer
        _status.TextAlign = ContentAlignment.MiddleLeft
        _status.Padding = New Padding(12, 0, 0, 0)
        _status.Text = "就绪"
        _statusBar.Controls.Add(_status)
    End Sub

    Private Sub BuildRootLayout()
        _rootTable.Dock = DockStyle.Fill
        _rootTable.BackColor = Theme.Border
        _rootTable.ColumnCount = 1
        _rootTable.RowCount = 4
        _rootTable.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _rootTable.RowStyles.Add(New RowStyle(SizeType.Absolute, 46))
        _rootTable.RowStyles.Add(New RowStyle(SizeType.Absolute, 48))
        _rootTable.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        _rootTable.RowStyles.Add(New RowStyle(SizeType.Absolute, 28))
        _rootTable.Controls.Add(_titleBar, 0, 0)
        _rootTable.Controls.Add(_tabBar, 0, 1)
        _rootTable.Controls.Add(_content, 0, 2)
        _rootTable.Controls.Add(_statusBar, 0, 3)
        Me.Controls.Add(_rootTable)
    End Sub

    ''' <summary>旧版有侧栏折叠，新版没有侧栏；保留空实现兼容历史调用点。</summary>
    Public Sub ToggleSidebar()
    End Sub

    Public Sub ToggleMaximize()
        Dim now As Integer = Environment.TickCount
        If now - _lastToggle < 150 Then Return
        _lastToggle = now

        If _maximized Then
            _maximized = False
            If _restoreBounds <> Rectangle.Empty Then
                Me.Bounds = _restoreBounds
            Else
                CenterOnScreen(New Size(1280, 820))
            End If
            _status.Text = "窗口已还原"
        Else
            _restoreBounds = Me.Bounds
            _maximized = True
            Me.Bounds = Screen.FromControl(Me).WorkingArea
            _status.Text = "窗口已最大化"
        End If
        If _maxBtn IsNot Nothing Then _maxBtn.Text = If(_maximized, "❐", "□")
        Logger.Info("窗口切换：maximized=" & _maximized.ToString() & " bounds=" & Me.Bounds.ToString())
    End Sub

    Private Sub CenterOnScreen(size As Size)
        Dim wa As Rectangle = Screen.FromControl(Me).WorkingArea
        Dim w As Integer = Math.Min(size.Width, wa.Width)
        Dim h As Integer = Math.Min(size.Height, wa.Height)
        Me.Bounds = New Rectangle(wa.Left + (wa.Width - w) \ 2, wa.Top + (wa.Height - h) \ 2, w, h)
    End Sub

    Public Sub Navigate(index As Integer)
        If index < 0 OrElse index >= NavItems.Length Then Return
        Dim previous As Integer = _activeIndex
        _activeIndex = index
        For i As Integer = 0 To _tabs.Count - 1
            _tabs(i).Active = (i = index)
        Next
        Dim key As String = NavItems(index)
        If Not _pages.ContainsKey(key) Then
            Dim page As Control = CreatePage(index)
            page.Dock = DockStyle.Fill
            _pages(key) = page
            _content.Controls.Add(page)
        End If
        For Each kv As KeyValuePair(Of String, Control) In _pages
            kv.Value.Visible = (kv.Key = key)
        Next
        _pages(key).BringToFront()
        ' 页面激活回调：加载数据、刷新列表都挂这里，别依赖 VisibleChanged
        Dim activatable As IPageActivated = TryCast(_pages(key), IPageActivated)
        If activatable IsNot Nothing Then
            Try
                activatable.OnActivated()
            Catch ex As Exception
                Logger.Warn("页面激活回调失败：" & ex.Message)
            End Try
        End If
        Me.Text = "MCDownload - All version download For Minecraft"
        If Me.IsHandleCreated Then
            Theme.ApplyDarkChrome(_pages(key))
            Dim page As Control = _pages(key)
            BeginInvoke(New Action(Sub() Theme.StyleScrollbars(page)))
        End If
    End Sub

    Public Function PageAt(index As Integer) As Control
        If index < 0 OrElse index >= NavItems.Length Then Return Nothing
        Dim key As String = NavItems(index)
        If _pages.ContainsKey(key) Then Return _pages(key)
        Return Nothing
    End Function

    ''' <summary>调试端口用的运行时快照：只读状态，不弹窗、不抢焦点。</summary>
    Friend Function DebugState() As Dictionary(Of String, Object)
        Dim d As New Dictionary(Of String, Object)()
        d("pageIndex") = _activeIndex
        d("page") = NavItems(_activeIndex)
        d("status") = If(_status.Text, "")
        d("width") = Me.Width
        d("height") = Me.Height
        d("maximized") = _maximized
        d("downloadActive") = DownloadHub.HasActive()
        d("downloadText") = DownloadHub.CurrentText()
        Dim names As New List(Of String)()
        For Each kv As KeyValuePair(Of String, Control) In _pages
            If kv.Value.Visible Then names.Add(kv.Key)
        Next
        d("loadedPages") = String.Join(",", names.ToArray())
        Return d
    End Function

    Private Function CreatePage(index As Integer) As Control
        Select Case index
            Case 0 : Return New HomePage()
            Case 1 : Return New LibraryPage()
            Case 2 : Return New InstancesPage()
            Case 3 : Return New BdsPage()
            Case 4 : Return New JavaPage()
            Case 5 : Return New TreasurePage()
            Case Else : Return New SettingsPage()
        End Select
    End Function

    ''' <summary>安装/启动失败时弹诊断窗并展示对应修复方案。</summary>
    Public Sub ShowDiagnostics(ids As List(Of String), context As String)
        Dim page As New DiagnosticsPage()
        If ids IsNot Nothing AndAlso ids.Count > 0 Then page.ShowSolutions(ids, context)
        ShowToolWindow("诊断与修复建议", page, 1020, 720)
    End Sub

    ''' <summary>把独立页（BDS / 安装指引 / 诊断）装进窗口弹出，主界面只留四栏。</summary>
    Public Sub ShowToolWindow(title As String, body As Control, width As Integer, height As Integer)
        Dim f As New Form()
        f.Text = title
        f.FormBorderStyle = FormBorderStyle.Sizable
        f.StartPosition = FormStartPosition.CenterParent
        f.BackColor = Theme.Deep
        f.ForeColor = Theme.Text
        f.Font = Theme.BodyFont
        f.AutoScaleMode = AutoScaleMode.None
        f.MinimizeBox = False
        f.ShowInTaskbar = False
        Dim wa As Rectangle = Screen.FromControl(Me).WorkingArea
        f.ClientSize = New Size(Math.Min(width, wa.Width - 80), Math.Min(height, wa.Height - 80))
        body.Dock = DockStyle.Fill
        f.Controls.Add(body)
        f.Show(Me)
        Theme.ApplyDarkChrome(f)
        BeginInvoke(New Action(Sub() Theme.StyleScrollbars(f)))
    End Sub

    ''' <summary>顶部导航栏右侧的下载条：显示进度/速度，带暂停恢复与任务列表。</summary>
    Private Sub BuildDownloadWidget()
        _dlWidget.Dock = DockStyle.Right
        _dlWidget.Width = 420
        _dlWidget.Margin = New Padding(8, 0, 0, 0)
        _dlWidget.Visible = False
        AddHandler _dlWidget.PauseClicked, Sub()
                                               ' 有在跑的就全部暂停，全暂停了就全部继续
                                               If DownloadHub.HasActive() Then
                                                   DownloadHub.PauseAll()
                                                   SetStatus("下载已暂停")
                                               Else
                                                   DownloadHub.ResumeAll()
                                                   SetStatus("下载已继续")
                                               End If
                                               UpdateDownloadWidget()
                                           End Sub
        AddHandler _dlWidget.ListClicked, Sub() ShowDownloadList()
        _tabBar.Controls.Add(_dlWidget)
    End Sub

    Private _downloadList As DownloadListForm = Nothing

    ''' <summary>调试端口用：不点鼠标也能打开/关闭下载任务窗。</summary>
    Friend Function DebugDownloadWindow(open As Boolean) As Boolean
        If open Then
            ShowDownloadList()
        ElseIf _downloadList IsNot Nothing AndAlso Not _downloadList.IsDisposed Then
            _downloadList.Close()
        End If
        Return True
    End Function

    Private Sub ShowDownloadList()
        If _downloadList IsNot Nothing AndAlso Not _downloadList.IsDisposed Then
            _downloadList.Activate()
            Return
        End If
        _downloadList = New DownloadListForm()
        Dim p As Point = _dlWidget.PointToScreen(New Point(0, _dlWidget.Height))
        Dim wa As Rectangle = Screen.FromControl(Me).WorkingArea
        Dim x As Integer = Math.Min(p.X, wa.Right - _downloadList.Width - 12)
        Dim y As Integer = Math.Min(p.Y + 4, wa.Bottom - _downloadList.Height - 12)
        _downloadList.Location = New Point(Math.Max(wa.Left + 12, x), Math.Max(wa.Top + 12, y))
        _downloadList.Show(Me)
        Theme.ApplyDarkChrome(_downloadList)
    End Sub

    ''' <summary>把下载中心的状态刷到顶部下载条上（250ms 一次）。</summary>
    Private Sub UpdateDownloadWidget()
        DownloadHub.Tick()
        Dim tasks As List(Of DownloadTask) = DownloadHub.Snapshot()
        If tasks.Count = 0 Then
            _dlWidget.Visible = False
            Return
        End If
        _dlWidget.Visible = True
        Dim running As Integer = 0
        Dim totalSpeed As Long = 0
        Dim newest As DownloadTask = tasks(tasks.Count - 1)
        For Each t As DownloadTask In tasks
            If t.State = "running" Then running += 1
            totalSpeed += t.Speed
        Next
        _dlWidget.TaskCount = tasks.Count
        If tasks.Count = 1 Then
            _dlWidget.Title = newest.Title
            _dlWidget.Detail = newest.Stage & If(newest.Total > 0,
                " " & newest.Done.ToString() & "/" & newest.Total.ToString(), "") &
                " · " & newest.Percent.ToString() & "%"
        Else
            _dlWidget.Title = tasks.Count.ToString() & " 个下载任务 · " & running.ToString() & " 个进行中"
            _dlWidget.Detail = "总进度 " & DownloadHub.Overall().ToString() & "%"
        End If
        _dlWidget.Percent = DownloadHub.Overall()
        _dlWidget.SpeedText = DownloadHub.FormatSpeed(totalSpeed)
        _dlWidget.Paused = (running = 0)
    End Sub

    Private Sub OnDownloadTick(sender As Object, e As EventArgs)
        UpdateDownloadWidget()
    End Sub

    Private Sub OnDownloadCompleted(title As String)
        If Me.IsHandleCreated Then
            BeginInvoke(New Action(Sub()
                                       SetStatus(title & " 下载完成")
                                       ' 下载完成自动跳到 Java 版的版本管理
                                       If title.StartsWith("Java 版") Then
                                           Navigate(4)
                                           Dim jp As JavaPage = TryCast(PageAt(4), JavaPage)
                                           If jp IsNot Nothing Then jp.ShowVersions()
                                       End If
                                   End Sub))
        End If
    End Sub

    Public Sub SetStatus(text As String)
        If _status.InvokeRequired Then
            _status.BeginInvoke(New Action(Of String)(AddressOf SetStatus), text)
            Return
        End If
        _status.Text = text
    End Sub

    Public Sub RefreshAccount()
        _account.Text = AppState.Auth.StatusText()
    End Sub

    Private Sub OnLoginState(text As String, ok As Boolean)
        If _account.InvokeRequired Then
            _account.BeginInvoke(New Action(Of String, Boolean)(AddressOf OnLoginState), text, ok)
            Return
        End If
        RefreshAccount()
        SetStatus(text)
    End Sub

    Private Sub OnLogLine(line As String)
        If _status.InvokeRequired Then
            _status.BeginInvoke(New Action(Of String)(AddressOf OnLogLine), line)
            Return
        End If
        If line.Length > 150 Then line = line.Substring(line.Length - 150)
        _status.Text = line
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        ' 只有带了 --debug-port / MCD_DEBUG_PORT 才开，正式用户不会有任何多余端口
        DebugBridge.TryStart(Me)
        Theme.ApplyDarkChrome(Me)
        BeginInvoke(New Action(Sub() Theme.StyleScrollbars(Me)))
        If Environment.GetEnvironmentVariable("MCD_PREVIEW_OPTIONS") = "1" Then
            BeginInvoke(New Action(Sub()
                                       Using dlg As New InstallOptionsDialog(New InstallOptions() With {.Version = "26.63", .Arch = "x64"})
                                           dlg.ShowDialog(Me)
                                       End Using
                                   End Sub))
        End If
    End Sub

    Private Sub TitleMouseDown(sender As Object, e As MouseEventArgs)
        If e.Button = MouseButtons.Left AndAlso Not _maximized Then
            _dragging = True
            _dragStart = e.Location
        End If
    End Sub

    Private Sub TitleMouseMove(sender As Object, e As MouseEventArgs)
        If _dragging Then
            Dim nx As Integer = Me.Left + e.X - _dragStart.X
            Dim ny As Integer = Me.Top + e.Y - _dragStart.Y
            Dim wa As Rectangle = Screen.FromControl(Me).WorkingArea
            nx = Math.Max(wa.Left - Me.Width + 120, Math.Min(nx, wa.Right - 120))
            ny = Math.Max(wa.Top, Math.Min(ny, wa.Bottom - 60))
            Me.Location = New Point(nx, ny)
        End If
    End Sub

    Private Sub TitleMouseUp(sender As Object, e As MouseEventArgs)
        _dragging = False
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If DownloadHub.HasAny() Then
            Dim names As New List(Of String)()
            For Each t As DownloadTask In DownloadHub.Snapshot()
                names.Add(t.Title & If(t.State = "paused", "（已暂停）", ""))
            Next
            Dim r As DialogResult = MessageBox.Show(
                "还有下载任务没完成：" & String.Join("、", names.ToArray()) & Environment.NewLine & Environment.NewLine &
                "现在关闭会丢失进度，确定关闭吗？", "下载进行中",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
            If r <> DialogResult.Yes Then
                e.Cancel = True
                Return
            End If
        End If
        MyBase.OnFormClosing(e)
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        Try
            AppState.Auth.StopServer()
        Catch
        End Try
        MyBase.OnFormClosed(e)
    End Sub

End Class
