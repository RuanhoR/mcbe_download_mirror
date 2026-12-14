' 顶部横向功能页签：OreUI Tab 语义，选中时下方 2px 绿色下划线 + 文字提亮。
Imports System
Imports System.Drawing
Imports System.Windows.Forms

Friend Class OreTab
    Inherits Control

    Private _active As Boolean = False
    Private _hover As Boolean = False

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
        SetStyle(ControlStyles.StandardClick Or ControlStyles.StandardDoubleClick, False)
        Me.Font = Theme.BodyFont
        Me.Size = New Size(110, 44)
        Me.Cursor = Cursors.Hand
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.TextDim
    End Sub

    Public Property Active As Boolean
        Get
            Return _active
        End Get
        Set(value As Boolean)
            If _active <> value Then
                _active = value
                Invalidate()
            End If
        End Set
    End Property

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Dim r As Rectangle = Me.ClientRectangle
        Theme.Fill(g, r, If(_active, Theme.Surface, If(_hover, Theme.Raised, Theme.Deep)))
        Theme.DrawText(g, Me.Text, If(_active, Theme.BoldFont, Me.Font),
                       If(_active, Theme.Text, If(_hover, Theme.Text, Theme.TextDim)), r,
                       TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
        If _active Then
            Theme.Fill(g, New Rectangle(6, r.Height - 4, r.Width - 12, 4), Theme.PrimaryLight)
        End If
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button = MouseButtons.Left AndAlso Enabled Then MyBase.OnClick(e)
    End Sub
End Class
