' OreUI Button：直角、2px 黑边、顶部 2px 高光、底部 4px 阴影、按下时面下移 4px。
' 对应 :where(ore-button) / --ore-button-* 变量与 [color=secondary|destructive] 变体。
Imports System
Imports System.Drawing
Imports System.Windows.Forms

Public Enum OreButtonVariant
    Primary
    Secondary
    Destructive
    Ghost
End Enum

Friend Class OreButton
    Inherits Control

    Private _hover As Boolean = False
    Private _down As Boolean = False
    Private _variant As OreButtonVariant = OreButtonVariant.Primary

    Public Property Kind As OreButtonVariant
        Get
            Return _variant
        End Get
        Set(value As OreButtonVariant)
            _variant = value
            Invalidate()
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.Selectable Or ControlStyles.ResizeRedraw, True)
        ' 关键：基类在 StandardClick 下也会合成一次 Click，与 OnMouseUp 里的手动触发叠加后
        ' 一次点击会执行两次（最大化→立即还原、复选框连点两次等于没点）。这里只保留手动路径。
        SetStyle(ControlStyles.StandardClick Or ControlStyles.StandardDoubleClick, False)
        Me.Size = New Size(150, 44)          ' ore-button: unit*22 = 44px 高、unit*64 = 128px 最小宽
        Me.Font = Theme.BoldFont
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.Text
        Me.Cursor = Cursors.Hand
        Me.TabStop = True
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Dim r As Rectangle = Me.ClientRectangle
        Dim face As Color, fg As Color, edge As Color
        If Not Enabled Then
            ' 禁用态用「凹陷 + 灰字」，不要一大块浅灰，看着像能点
            face = Theme.Sunken : fg = Theme.DisabledText : edge = Theme.Border
        Else
            Select Case _variant
                Case OreButtonVariant.Secondary
                    fg = Theme.ContrastOn(Theme.Secondary)
                    face = If(_down, Theme.SecondaryPressed, If(_hover, Theme.SecondaryHover, Theme.Secondary))
                    edge = Theme.SecondaryShadow
                Case OreButtonVariant.Destructive
                    fg = Theme.Text
                    face = If(_down, Theme.DestructiveShadow, If(_hover, Theme.DestructiveHover, Theme.Destructive))
                    edge = Theme.DestructiveShadow
                Case OreButtonVariant.Ghost
                    fg = Theme.Text
                    face = If(_down, Theme.Sunken, If(_hover, Theme.Surface, Theme.Deep))
                    edge = Theme.Border
                Case Else
                    fg = Theme.Text
                    face = If(_down, Theme.PrimaryPressed, If(_hover, Theme.PrimaryHover, Theme.Primary))
                    edge = Theme.PrimaryShadow
            End Select
        End If

        ' 按下时整体下移 2px，做出「按下去」的手感
        Dim offset As Integer = If(_down AndAlso Enabled, 2, 0)
        Theme.Fill(g, r, Theme.Backdrop(Me))
        Dim body As New Rectangle(r.Left, r.Top + offset, r.Width, r.Height - offset)
        Theme.FillRound(g, body, face, Theme.Radius)
        Theme.RoundBorder(g, body, edge, Theme.Radius, 2)

        If Focused AndAlso Enabled Then
            Theme.RoundBorder(g, New Rectangle(body.Left + 3, body.Top + 3, body.Width - 6, body.Height - 6),
                              Color.FromArgb(120, fg), Theme.RadiusSmall, 1)
        End If

        Dim textRect As New Rectangle(body.Left + 12, body.Top + offset, body.Width - 24, body.Height - offset)
        Theme.DrawText(g, Me.Text, Me.Font, fg, textRect)
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = False : _down = False : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub
    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        If e.Button = MouseButtons.Left AndAlso Enabled Then _down = True : Me.Focus() : Invalidate()
        MyBase.OnMouseDown(e)
    End Sub
    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        If _down AndAlso Enabled Then
            _down = False : Invalidate()
            MyBase.OnClick(e)
        Else
            _down = False : Invalidate()
        End If
        MyBase.OnMouseUp(e)
    End Sub
    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        If Enabled AndAlso (e.KeyCode = Keys.Enter OrElse e.KeyCode = Keys.Space) Then
            MyBase.OnClick(e)
            e.Handled = True
        End If
        MyBase.OnKeyDown(e)
    End Sub

End Class
