' 返回按钮：用矢量箭头画，不再拿「←」字符凑数（字符在不同字体里粗细/位置都不一样，很难看）。
Imports System
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Friend Class OreBackButton
    Inherits OreButton

    Public Sub New()
        MyBase.New()
        Me.Kind = OreButtonVariant.Ghost
        Me.Text = ""
        Me.Size = New Size(40, 40)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)   ' 底与描边交给基类，文字是空的

        Dim g As Graphics = e.Graphics
        Dim cx As Integer = Me.ClientSize.Width \ 2
        Dim cy As Integer = Me.ClientSize.Height \ 2
        Dim arm As Integer = 5
        Dim col As Color = If(Enabled, Theme.Text, Theme.DisabledText)

        Dim old As GraphicsState = g.Save()
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using pen As New Pen(col, 2.0F)
            pen.StartCap = LineCap.Round
            pen.EndCap = LineCap.Round
            pen.LineJoin = LineJoin.Round
            ' 一个干净的左箭头：竖杆 + 两条斜边
            g.DrawLines(pen, New Point() {
                New Point(cx + arm - 1, cy - arm),
                New Point(cx - arm + 1, cy),
                New Point(cx + arm - 1, cy + arm)})
            g.DrawLine(pen, cx - arm + 1, cy, cx + arm + 2, cy)
        End Using
        g.Restore(old)
    End Sub
End Class
