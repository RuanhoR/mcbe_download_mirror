' 版本卡片：版本号 + Release/Preview 标签 + 日期/体积，选中时绿色描边 + 淡底。
Imports System
Imports System.Drawing
Imports System.Windows.Forms

Friend Class OreVersionCard
    Inherits Control

    Public ReadOnly Version As String
    Public ReadOnly KindText As String
    Public ReadOnly MetaText As String

    Private _selected As Boolean = False
    Private _hover As Boolean = False

    Public Sub New(version As String, kindText As String, metaText As String)
        Me.Version = version
        Me.KindText = kindText
        Me.MetaText = metaText
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
        SetStyle(ControlStyles.StandardClick Or ControlStyles.StandardDoubleClick, False)
        Me.Size = New Size(168, 92)
        Me.Margin = New Padding(0, 0, 10, 10)
        Me.Cursor = Cursors.Hand
        Me.BackColor = Theme.Raised
    End Sub

    Public Property Selected As Boolean
        Get
            Return _selected
        End Get
        Set(value As Boolean)
            If _selected <> value Then
                _selected = value
                Invalidate()
            End If
        End Set
    End Property

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Dim r As New Rectangle(0, 0, Me.Width - 1, Me.Height - 1)
        Dim bg As Color = Theme.Raised
        If _selected Then
            bg = Theme.Mix(Theme.Raised, Theme.Primary, 0.35)
        ElseIf _hover Then
            bg = Theme.Surface
        End If
        Theme.Fill(g, Me.ClientRectangle, Theme.Backdrop(Me))
        Theme.FillRound(g, r, bg, Theme.RadiusCard)
        Theme.RoundBorder(g, r, If(_selected, Theme.PrimaryLight, Theme.Border), Theme.RadiusCard, 2)

        ' 版本号
        Theme.DrawText(g, Version, Theme.H2Font, If(_selected, Theme.Text, Theme.Text),
                       New Rectangle(12, 8, r.Width - 24, 26),
                       TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis)
        ' 类型标签
        Dim tagText As String = KindText
        Dim tagColor As Color = If(tagText = "Preview", Theme.Purple, Theme.Primary)
        ' Preview 用浅紫描边兜一下，深色底上紫块边界会更清楚
        Dim tagEdge As Color = If(tagText = "Preview", Theme.PurpleLight, tagColor)
        Dim tagWidth As Integer = TextRenderer.MeasureText(tagText, Theme.SmallFont).Width + 16
        Dim tagRect As New Rectangle(12, 38, tagWidth, 22)
        Theme.FillRound(g, tagRect, tagColor, Theme.RadiusSmall)
        Theme.RoundBorder(g, tagRect, tagEdge, Theme.RadiusSmall, 1)
        Theme.DrawText(g, tagText, Theme.SmallFont, Theme.Text, tagRect,
                       TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
        ' 日期 / 体积
        Theme.DrawText(g, MetaText, Theme.SmallFont, Theme.TextDimmer,
                       New Rectangle(12, 64, r.Width - 24, 22),
                       TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis)
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button = MouseButtons.Left Then MyBase.OnClick(e)
    End Sub
End Class
