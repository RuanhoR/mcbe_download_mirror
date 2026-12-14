' 顶部导航栏里的下载条：进度 + 速度 + 暂停/恢复 + 任务列表。
' 自绘而不是拼控件：高度只有 40px，用 Label 叠按钮很容易错位；这里一次画完，命中区自己算。
Imports System
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Friend Class OreDownloadBar
    Inherits Control

    Private _title As String = ""
    Private _detail As String = ""
    Private _percent As Integer = 0
    Private _speed As String = "0 B/s"
    Private _paused As Boolean = False
    Private _taskCount As Integer = 1
    Private _tooltip As ToolTip = Nothing

    Private _pauseRect As Rectangle = Rectangle.Empty
    Private _listRect As Rectangle = Rectangle.Empty
    Private _hoverPause As Boolean = False
    Private _hoverList As Boolean = False

    ''' <summary>点暂停/恢复（对所有正在跑的任务生效）。</summary>
    Public Event PauseClicked As EventHandler
    ''' <summary>点任务列表，打开每个任务单独的暂停/取消。</summary>
    Public Event ListClicked As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
        Me.Height = 40
        Me.Width = 430
        Me.BackColor = Theme.Deep
        Me.Font = Theme.SmallFont
        _tooltip = New ToolTip()
    End Sub

    Public Property Title As String
        Get
            Return _title
        End Get
        Set(value As String)
            If _title = value Then Return
            _title = value
            Invalidate()
        End Set
    End Property

    Public Property Detail As String
        Get
            Return _detail
        End Get
        Set(value As String)
            If _detail = value Then Return
            _detail = value
            Invalidate()
        End Set
    End Property

    Public Property Percent As Integer
        Get
            Return _percent
        End Get
        Set(value As Integer)
            Dim v As Integer = Math.Max(0, Math.Min(100, value))
            If _percent = v Then Return
            _percent = v
            Invalidate()
        End Set
    End Property

    Public Property SpeedText As String
        Get
            Return _speed
        End Get
        Set(value As String)
            If _speed = value Then Return
            _speed = value
            Invalidate()
        End Set
    End Property

    Public Property Paused As Boolean
        Get
            Return _paused
        End Get
        Set(value As Boolean)
            If _paused = value Then Return
            _paused = value
            _tooltip.SetToolTip(Me, If(value, "点击继续下载", "点击暂停下载"))
            Invalidate()
        End Set
    End Property

    Public Property TaskCount As Integer
        Get
            Return _taskCount
        End Get
        Set(value As Integer)
            If _taskCount = value Then Return
            _taskCount = value
            Invalidate()
        End Set
    End Property

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim r As Rectangle = New Rectangle(0, 0, Me.Width - 1, Me.Height - 1)
        Theme.Fill(g, Me.ClientRectangle, Theme.Backdrop(Me))
        Theme.FillRound(g, r, Theme.Raised, Theme.Radius)
        Theme.RoundBorder(g, r, Theme.Border, Theme.Radius, 2)

        ' 右侧两个小按钮：暂停/继续、任务列表
        _pauseRect = New Rectangle(Me.Width - 62, 7, 26, 26)
        _listRect = New Rectangle(Me.Width - 32, 7, 26, 26)
        DrawPause(g, _pauseRect)
        DrawList(g, _listRect)

        ' 进度线（底部 4px）
        Dim track As New Rectangle(6, Me.Height - 8, Me.Width - 12, 4)
        Theme.FillRound(g, track, Theme.Sunken, 2)
        If _percent > 0 Then
            Dim fillW As Integer = Math.Max(2, CInt(track.Width * (_percent / 100.0)))
            Theme.FillRound(g, New Rectangle(track.X, track.Y, fillW, track.Height),
                            If(_paused, Theme.Secondary, Theme.Primary), 2)
        End If

        ' 标题：单行，超出省略
        Dim textRight As Integer = _pauseRect.Left - 8
        Dim titleRect As New Rectangle(12, 5, Math.Max(60, textRight - 12), 18)
        TextRenderer.DrawText(g, _title, Theme.SmallFont, titleRect, Theme.Text,
                              TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or
                              TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)

        ' 第二行：阶段 / 百分比 / 速度
        Dim detail As String = _detail
        If detail = "" Then
            detail = _percent.ToString() & "%"
        End If
        detail = detail & "  ·  " & _speed
        Dim detailRect As New Rectangle(12, 20, Math.Max(60, textRight - 12), 16)
        TextRenderer.DrawText(g, detail, Theme.SmallFont, detailRect, Theme.TextDim,
                              TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or
                              TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
    End Sub

    Private Sub DrawPause(g As Graphics, box As Rectangle)
        Dim back As Color = If(_hoverPause, Theme.Surface, Theme.Raised)
        Theme.FillRound(g, box, back, 4)
        Dim c As Color = If(_paused, Theme.Primary, Theme.Text)
        Dim cx As Integer = box.X + box.Width \ 2
        Dim cy As Integer = box.Y + box.Height \ 2
        If _paused Then
            ' 播放三角
            Dim pts As Point() = {
                New Point(cx - 4, cy - 6),
                New Point(cx + 6, cy),
                New Point(cx - 4, cy + 6)}
            Using br As New SolidBrush(c)
                g.FillPolygon(br, pts)
            End Using
        Else
            ' 暂停双竖条
            Using br As New SolidBrush(c)
                g.FillRectangle(br, cx - 5, cy - 6, 4, 12)
                g.FillRectangle(br, cx + 1, cy - 6, 4, 12)
            End Using
        End If
    End Sub

    Private Sub DrawList(g As Graphics, box As Rectangle)
        Dim back As Color = If(_hoverList, Theme.Surface, Theme.Raised)
        Theme.FillRound(g, box, back, 4)
        Using pen As New Pen(Theme.TextDim, 2)
            Dim cx As Integer = box.X + box.Width \ 2
            Dim cy As Integer = box.Y + box.Height \ 2
            g.DrawLine(pen, cx - 6, cy - 5, cx + 6, cy - 5)
            g.DrawLine(pen, cx - 6, cy, cx + 6, cy)
            g.DrawLine(pen, cx - 6, cy + 5, cx + 6, cy + 5)
        End Using
        ' 任务数角标
        If _taskCount > 1 Then
            Dim badge As New Rectangle(box.Right - 12, box.Top - 2, 14, 14)
            Theme.FillRound(g, badge, Theme.Primary, 7)
            TextRenderer.DrawText(g, _taskCount.ToString(), Theme.SmallFont, badge, Theme.Text,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
        End If
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim hp As Boolean = _pauseRect.Contains(e.Location)
        Dim hl As Boolean = _listRect.Contains(e.Location)
        If hp <> _hoverPause OrElse hl <> _hoverList Then
            _hoverPause = hp
            _hoverList = hl
            Me.Cursor = If(hp OrElse hl, Cursors.Hand, Cursors.Default)
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hoverPause = False
        _hoverList = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button <> MouseButtons.Left Then Return
        If _pauseRect.Contains(e.Location) Then
            RaiseEvent PauseClicked(Me, EventArgs.Empty)
        ElseIf _listRect.Contains(e.Location) Then
            RaiseEvent ListClicked(Me, EventArgs.Empty)
        End If
    End Sub
End Class
