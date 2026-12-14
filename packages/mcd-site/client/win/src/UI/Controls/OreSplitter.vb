' 可拖拽分隔条（VS Code 那种）：6px 宽的竖条，悬停变亮，按住左右拖改相邻面板宽度。
' 由宿主传入当前宽度，拖动时只报「期望宽度」，钳制范围交给宿主决定。
Imports System
Imports System.Drawing
Imports System.Windows.Forms

Friend Class OreSplitter
    Inherits Control

    Private _hover As Boolean = False
    Private _down As Boolean = False
    Private _startX As Integer = 0
    Private _startWidth As Integer = 0
    Private _minWidth As Integer = 120
    Private _maxWidth As Integer = 900

    ''' <summary>拖动过程中持续触发，参数是建议的新宽度（已按宿主给的上下限钳制）。</summary>
    Public Event Resizing(newWidth As Integer)
    ''' <summary>松手时触发一次，适合在这里持久化宽度。</summary>
    Public Event ResizeFinished(newWidth As Integer)

    Public Property TargetWidth As Integer = 300
    Public Property MinTargetWidth As Integer
        Get
            Return _minWidth
        End Get
        Set(value As Integer)
            _minWidth = value
        End Set
    End Property
    Public Property MaxTargetWidth As Integer
        Get
            Return _maxWidth
        End Get
        Set(value As Integer)
            _maxWidth = value
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
        SetStyle(ControlStyles.StandardClick Or ControlStyles.StandardDoubleClick, False)
        Me.Cursor = Cursors.VSplit
        Me.Width = 6
        Me.BackColor = Theme.Deep
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Dim r As Rectangle = Me.ClientRectangle
        Theme.Fill(g, r, If(_hover OrElse _down, Theme.Surface, Theme.Deep))
        Dim line As Color = If(_down, Theme.PrimaryLight, If(_hover, Theme.PrimaryLight, Theme.Border))
        Theme.Fill(g, New Rectangle(r.Width \ 2 - 1, 0, 2, r.Height), line)
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = False
        If Not _down Then Invalidate()
        MyBase.OnMouseLeave(e)
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        If e.Button = MouseButtons.Left Then
            _down = True
            _startX = Cursor.Position.X
            _startWidth = Me.TargetWidth
            Me.Capture = True
            Invalidate()
        End If
        MyBase.OnMouseDown(e)
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        If _down Then
            Dim want As Integer = _startWidth + (Cursor.Position.X - _startX)
            want = Math.Max(_minWidth, Math.Min(_maxWidth, want))
            RaiseEvent Resizing(want)
        End If
        MyBase.OnMouseMove(e)
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        If _down Then
            _down = False
            Me.Capture = False
            Invalidate()
            RaiseEvent ResizeFinished(Me.TargetWidth)
        End If
        MyBase.OnMouseUp(e)
    End Sub
End Class
