' OreUI Card / Tag / Checkbox / Nav item —— 全部是直角 + 2px 令牌边框。
Imports System
Imports System.Drawing
Imports System.Windows.Forms

''' <summary>Card：深色面 + 2px 边框 + 顶部高光，子控件照常放进去。</summary>
Friend Class OreCard
    Inherits Panel

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
        Me.BackColor = Theme.Raised
        Me.Padding = New Padding(20, 18, 20, 20)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Theme.Fill(e.Graphics, Me.ClientRectangle, Theme.Backdrop(Me))
        Theme.Card(e.Graphics, Me.ClientRectangle, Theme.Raised)
    End Sub
End Class


''' <summary>Tag：18~20px 高的小方标签，颜色按语义变体。</summary>
Friend Class OreTag
    Inherits Control

    Public Enum TagVariant
        Neutral
        Primary
        Info
        Warning
        Danger
        ''' <summary>Preview / 快照：固定紫色，和正式版的绿色区分。</summary>
        Preview
    End Enum

    Private _variant As TagVariant = TagVariant.Neutral
    Public Property Kind As TagVariant
        Get
            Return _variant
        End Get
        Set(value As TagVariant)
            _variant = value : Invalidate()
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint, True)
        Me.Font = Theme.SmallFont
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.Text
        Me.Size = New Size(84, 20)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Dim r As Rectangle = Me.ClientRectangle
        Dim bg As Color = Theme.Deep, fg As Color = Theme.Text
        Select Case _variant
            Case TagVariant.Primary : bg = Theme.Primary : fg = Theme.Text
            Case TagVariant.Info : bg = Theme.InfoBlue : fg = Theme.Text
            Case TagVariant.Warning : bg = Theme.Gold : fg = Theme.Border
            Case TagVariant.Danger : bg = Theme.Destructive : fg = Theme.Text
            Case TagVariant.Preview : bg = Theme.Purple : fg = Theme.Text
            Case Else : bg = Theme.Surface : fg = Theme.Text
        End Select
        Theme.Fill(g, r, Theme.Backdrop(Me))
        Theme.FillRound(g, r, bg, Theme.RadiusSmall)
        Theme.RoundBorder(g, r, Theme.Border, Theme.RadiusSmall, 1)
        Theme.DrawText(g, Me.Text, Me.Font, fg, r)
    End Sub
End Class


''' <summary>Checkbox：16px 方块 + 2px 边框，选中时绿色底 + 白色勾。</summary>
Friend Class OreCheckBox
    Inherits Control

    Public Event CheckedChanged(sender As Object, e As EventArgs)
    Private _checked As Boolean = False

    Public Property Checked As Boolean
        Get
            Return _checked
        End Get
        Set(value As Boolean)
            If _checked <> value Then
                _checked = value
                Invalidate()
                RaiseEvent CheckedChanged(Me, EventArgs.Empty)
            End If
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.Selectable, True)
        ' 同 OreButton：关掉基类合成，避免与 OnMouseUp 的手动触发重复
        SetStyle(ControlStyles.StandardClick Or ControlStyles.StandardDoubleClick, False)
        Me.Font = Theme.BodyFont
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.TextDim
        Me.Size = New Size(240, 30)
        Me.Cursor = Cursors.Hand
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Theme.Fill(g, Me.ClientRectangle, Me.ParentBack())
        Dim box As New Rectangle(2, 4, 20, 20)
        Theme.FillRound(g, box, If(_checked, Theme.Primary, Theme.Sunken), Theme.RadiusSmall)
        Theme.RoundBorder(g, box, If(_checked, Theme.PrimaryPressed, Theme.Border), Theme.RadiusSmall, 2)
        If _checked Then
            ' 自己画对勾（用字体画 ✓ 会顶出方框）
            Dim old As Drawing2D.GraphicsState = g.Save()
            g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
            Using pen As New Pen(Theme.Text, 2.4F)
                pen.StartCap = Drawing2D.LineCap.Round
                pen.EndCap = Drawing2D.LineCap.Round
                g.DrawLines(pen, New Point() {
                    New Point(box.Left + 5, box.Top + 10),
                    New Point(box.Left + 9, box.Top + 14),
                    New Point(box.Left + 15, box.Top + 6)})
            End Using
            g.Restore(old)
        End If
        Dim tr As New Rectangle(30, 0, Me.Width - 30, Me.Height)
        Theme.DrawText(g, Me.Text, Me.Font, If(_checked, Theme.Text, Theme.TextDim), tr,
                       TextFormatFlags.Left Or TextFormatFlags.VerticalCenter)
    End Sub

    Private Function ParentBack() As Color
        If Me.Parent IsNot Nothing Then Return Me.Parent.BackColor
        Return Theme.Deep
    End Function

    Protected Overrides Sub OnClick(e As EventArgs)
        If Enabled Then Checked = Not Checked
        MyBase.OnClick(e)
    End Sub

    ''' <summary>
    ''' 纯 Control 子类默认不会合成 Click，必须自己从 MouseUp 触发；
    ''' 这里调 Me.OnClick（虚方法）而不是 MyBase.OnClick，否则会绕过下面的翻转逻辑。
    ''' </summary>
    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button = MouseButtons.Left AndAlso Enabled Then Me.OnClick(e)
    End Sub
End Class


''' <summary>侧边导航项（Tab Button 语义）：选中时左侧 4px 绿条 + 提亮底色。</summary>
Friend Class OreNavItem
    Inherits Control

    Private _active As Boolean = False
    Private _hover As Boolean = False
    Private _collapsed As Boolean = False
    Public Property Glyph As String = "▣"
    ''' <summary>侧栏收起时只画图标，不画文字。</summary>
    Public Property Collapsed As Boolean
        Get
            Return _collapsed
        End Get
        Set(value As Boolean)
            _collapsed = value : Invalidate()
        End Set
    End Property
    Public Property Active As Boolean
        Get
            Return _active
        End Get
        Set(value As Boolean)
            _active = value : Invalidate()
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.StandardClick Or ControlStyles.StandardDoubleClick, False)
        Me.Font = Theme.BoldFont
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.Text
        Me.Size = New Size(200, 44)
        Me.Cursor = Cursors.Hand
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Dim r As Rectangle = Me.ClientRectangle
        Dim bg As Color = If(_active, Theme.Surface, If(_hover, Theme.Raised, Theme.Deep))
        Theme.Fill(g, r, bg)
        If _active Then Theme.Fill(g, New Rectangle(0, 0, Theme.Unit * 2, r.Height), Theme.PrimaryLight)
        Theme.DrawText(g, Glyph, Theme.H2Font, If(_active, Theme.PrimaryLight, Theme.TextDimmer),
                       If(_collapsed, New Rectangle(0, 0, r.Width, r.Height), New Rectangle(14, 0, 30, r.Height)))
        If Not _collapsed Then
            Theme.DrawText(g, Me.Text, Me.Font, If(_active, Theme.Text, Theme.TextDim),
                           New Rectangle(48, 0, r.Width - 50, r.Height),
                           TextFormatFlags.Left Or TextFormatFlags.VerticalCenter)
        End If
        Theme.Fill(g, New Rectangle(0, r.Bottom - 1, r.Width, 1), Theme.Border)
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub

    ''' <summary>纯 Control 子类默认不会合成 Click（没有 StandardClick），自己触发。</summary>
    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button = MouseButtons.Left Then MyBase.OnClick(e)
    End Sub
End Class
