' 皮肤的 3D 预览：按 Minecraft 的玩家模型（头/身/双臂/双腿 + 披风）用 GDI+ 做软件渲染。
'
' 没有引入任何 3D 库：把每个部件当成一个长方体，算出六个面在屏幕上的四个角，
' 再用「三角形仿射贴图」把皮肤对应面画上去（GDI+ 不支持透视贴图，两个三角形足够糊弄眼睛）。
' 拖动可以旋转，松手后缓慢自转；模型比例、手臂粗细（Alex 3px / Steve 4px）、披风位置都跟游戏内一致。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Friend Class SkinModel3D
    Inherits Control

    Private _skin As SkinTexture = Nothing
    Private _cape As Bitmap = Nothing
    Private _angleY As Double = -24
    Private _angleX As Double = -8
    Private _dragging As Boolean = False
    Private _lastPoint As Point
    Private _spin As Boolean = True
    Private ReadOnly _timer As New Timer()

    Private Class FaceDraw
        Public Points As PointF()
        Public Img As Bitmap
        Public Depth As Double
        Public Shade As Integer
    End Class

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
        Me.BackColor = Theme.Deep
        AddHandler _timer.Tick, Sub()
                                    If _dragging OrElse Not _spin Then Return
                                    _angleY += 0.45
                                    If _angleY > 360 Then _angleY -= 360
                                    Invalidate()
                                End Sub
        _timer.Interval = 60
        _timer.Start()
    End Sub

    Public Property Skin As SkinTexture
        Get
            Return _skin
        End Get
        Set(value As SkinTexture)
            _skin = value
            Invalidate()
        End Set
    End Property

    Public Property CapeImage As Bitmap
        Get
            Return _cape
        End Get
        Set(value As Bitmap)
            _cape = value
            Invalidate()
        End Set
    End Property

    Public Property AutoSpin As Boolean
        Get
            Return _spin
        End Get
        Set(value As Boolean)
            _spin = value
        End Set
    End Property

    Public Sub ResetView()
        _angleY = -24
        _angleX = -8
        Invalidate()
    End Sub

    ''' <summary>设置固定角度（调试 / 截图用）。</summary>
    Public Sub SetView(angleY As Double, angleX As Double)
        _angleY = angleY
        _angleX = angleX
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.InterpolationMode = InterpolationMode.NearestNeighbor
        g.PixelOffsetMode = PixelOffsetMode.Half
        Theme.Fill(g, Me.ClientRectangle, Theme.Backdrop(Me))

        ' 底部阴影
        Dim cx As Single = Me.Width / 2.0F
        Dim groundY As Single = Me.Height * 0.9F
        Using br As New SolidBrush(Color.FromArgb(50, 0, 0, 0))
            g.FillEllipse(br, cx - Me.Width * 0.18F, groundY - 10, Me.Width * 0.36F, 20)
        End Using
        If _skin Is Nothing Then
            TextRenderer.DrawText(g, "还没有皮肤", Theme.BodyFont, Me.ClientRectangle, Theme.TextDim,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
            Return
        End If

        Dim scale As Double = Me.Height * 0.74 / 34.0
        Dim faces As New List(Of FaceDraw)()

        Dim slim As Boolean = _skin.Slim
        Dim armW As Double = If(slim, 3.0, 4.0)
        Dim armX As Double = If(slim, 5.5, 6.0)

        ' 部件：中心坐标（脚底为 y=0，身高 32 像素）
        AddBox(faces, "head", 0, 28, 0, 8, 8, 8, scale, cx, groundY)
        AddBox(faces, "body", 0, 18, 0, 8, 12, 4, scale, cx, groundY)
        AddBox(faces, "armright", -armX, 18, 0, armW, 12, armW, scale, cx, groundY)
        AddBox(faces, "armleft", armX, 18, 0, armW, 12, armW, scale, cx, groundY)
        AddBox(faces, "legright", -2, 6, 0, 4, 12, 4, scale, cx, groundY)
        AddBox(faces, "legleft", 2, 6, 0, 4, 12, 4, scale, cx, groundY)
        AddCape(faces, scale, cx, groundY)

        ' 远的先画
        faces.Sort(Function(a, b) a.Depth.CompareTo(b.Depth))
        For Each f As FaceDraw In faces
            DrawQuad(g, f)
        Next

        TextRenderer.DrawText(g, "拖动旋转", Theme.SmallFont,
                              New Rectangle(0, Me.Height - 24, Me.Width, 20), Theme.TextDimmer,
                              TextFormatFlags.HorizontalCenter)
    End Sub

    ''' <summary>把一个长方体加进待绘制列表（自动背面剔除）。</summary>
    Private Sub AddBox(list As List(Of FaceDraw), part As String, cxp As Double, cyp As Double, czp As Double,
                       sx As Double, sy As Double, sz As Double, scale As Double, cx As Single, baseY As Single)
        Dim hx As Double = sx / 2.0, hy As Double = sy / 2.0, hz As Double = sz / 2.0
        ' 六个面的四个角（逆时针，屏幕 y 向下，所以模型 +y 要取负）
        Dim defs As New List(Of Tuple(Of String, Double()()))
        defs.Add(Tuple.Create("front", New Double()() {
            New Double() {cxp - hx, cyp + hy, czp + hz}, New Double() {cxp + hx, cyp + hy, czp + hz},
            New Double() {cxp + hx, cyp - hy, czp + hz}, New Double() {cxp - hx, cyp - hy, czp + hz}}))
        defs.Add(Tuple.Create("back", New Double()() {
            New Double() {cxp + hx, cyp + hy, czp - hz}, New Double() {cxp - hx, cyp + hy, czp - hz},
            New Double() {cxp - hx, cyp - hy, czp - hz}, New Double() {cxp + hx, cyp - hy, czp - hz}}))
        defs.Add(Tuple.Create("left", New Double()() {
            New Double() {cxp - hx, cyp + hy, czp + hz}, New Double() {cxp - hx, cyp + hy, czp - hz},
            New Double() {cxp - hx, cyp - hy, czp - hz}, New Double() {cxp - hx, cyp - hy, czp + hz}}))
        defs.Add(Tuple.Create("right", New Double()() {
            New Double() {cxp + hx, cyp + hy, czp - hz}, New Double() {cxp + hx, cyp + hy, czp + hz},
            New Double() {cxp + hx, cyp - hy, czp + hz}, New Double() {cxp + hx, cyp - hy, czp - hz}}))
        defs.Add(Tuple.Create("top", New Double()() {
            New Double() {cxp - hx, cyp + hy, czp - hz}, New Double() {cxp + hx, cyp + hy, czp - hz},
            New Double() {cxp + hx, cyp + hy, czp + hz}, New Double() {cxp - hx, cyp + hy, czp + hz}}))
        defs.Add(Tuple.Create("bottom", New Double()() {
            New Double() {cxp - hx, cyp - hy, czp + hz}, New Double() {cxp + hx, cyp - hy, czp + hz},
            New Double() {cxp + hx, cyp - hy, czp - hz}, New Double() {cxp - hx, cyp - hy, czp - hz}}))

        For Each def In defs
            Dim faceName As String = def.Item1
            Dim pts As New List(Of PointF)()
            Dim depth As Double = 0
            Dim visible As Integer = 0
            For Each p As Double() In def.Item2
                Dim r As Double() = Rotate(p(0), p(1), p(2))
                pts.Add(Project(r(0), r(1), r(2), scale, cx, baseY))
                depth += r(2)
                If r(2) > 0 Then visible += 1
            Next
            ' 全部点都在背后就跳过（简单背面剔除）
            If visible = 0 Then Continue For
            Dim img As Bitmap = _skin.Face(part, faceName)
            If img Is Nothing Then Continue For
            Dim face As New FaceDraw()
            face.Points = pts.ToArray()
            face.Img = img
            face.Depth = depth / 4.0
            face.Shade = ShadeFor(faceName)
            list.Add(face)
        Next
    End Sub

    ''' <summary>披风：贴在背后的一块布（略向后倾）。</summary>
    Private Sub AddCape(list As List(Of FaceDraw), scale As Double, cx As Single, baseY As Single)
        If _cape Is Nothing Then Return
        Dim pts As New List(Of PointF)()
        Dim depth As Double = 0
        Dim corners As Double()() = {
            New Double() {-5, 24, -2.4}, New Double() {5, 24, -2.4},
            New Double() {5, 8, -3.6}, New Double() {-5, 8, -3.6}}
        For Each p As Double() In corners
            Dim r As Double() = Rotate(p(0), p(1), p(2))
            pts.Add(Project(r(0), r(1), r(2), scale, cx, baseY))
            depth += r(2)
        Next
        Dim face As New FaceDraw()
        face.Points = pts.ToArray()
        face.Img = _cape
        face.Depth = depth / 4.0 - 0.4
        face.Shade = 3
        list.Add(face)
    End Sub

    Private Function Rotate(x As Double, y As Double, z As Double) As Double()
        Dim ry As Double = _angleY * Math.PI / 180.0
        Dim rx As Double = _angleX * Math.PI / 180.0
        Dim x1 As Double = x * Math.Cos(ry) + z * Math.Sin(ry)
        Dim z1 As Double = -x * Math.Sin(ry) + z * Math.Cos(ry)
        Dim y1 As Double = y - 16
        Dim y2 As Double = y1 * Math.Cos(rx) - z1 * Math.Sin(rx)
        Dim z2 As Double = y1 * Math.Sin(rx) + z1 * Math.Cos(rx)
        Return New Double() {x1, y2, z2}
    End Function

    Private Function Project(x As Double, y As Double, z As Double, scale As Double,
                             cx As Single, baseY As Single) As PointF
        Dim d As Double = 70.0
        Dim f As Double = d / (d - z)
        Return New PointF(CSng(cx + x * scale * f), CSng(baseY - (y + 16) * scale * f))
    End Function

    Private Shared Function ShadeFor(face As String) As Integer
        Select Case face
            Case "front" : Return 0
            Case "left", "right" : Return 28
            Case "back" : Return 45
            Case "top" : Return -10
            Case Else : Return 55
        End Select
    End Function

    ''' <summary>把一张面贴到四点上：拆两个三角形，各自算仿射矩阵后裁剪绘制。</summary>
    Private Sub DrawQuad(g As Graphics, f As FaceDraw)
        Dim p As PointF() = f.Points
        Dim w As Single = f.Img.Width
        Dim h As Single = f.Img.Height
        Dim uv As PointF() = {New PointF(0, 0), New PointF(w, 0), New PointF(w, h), New PointF(0, h)}
        DrawTriangle(g, f.Img, p(0), p(1), p(2), uv(0), uv(1), uv(2))
        DrawTriangle(g, f.Img, p(0), p(2), p(3), uv(0), uv(2), uv(3))
        ' 侧面/背面压暗一点，立体感更接近游戏
        If f.Shade > 0 Then
            Using br As New SolidBrush(Color.FromArgb(f.Shade, 0, 0, 0))
                Using path As New GraphicsPath()
                    path.AddPolygon(p)
                    g.FillPath(br, path)
                End Using
            End Using
        ElseIf f.Shade < 0 Then
            Using br As New SolidBrush(Color.FromArgb(-f.Shade, 255, 255, 255))
                Using path As New GraphicsPath()
                    path.AddPolygon(p)
                    g.FillPath(br, path)
                End Using
            End Using
        End If
    End Sub

    Private Sub DrawTriangle(g As Graphics, img As Bitmap,
                             p0 As PointF, p1 As PointF, p2 As PointF,
                             t0 As PointF, t1 As PointF, t2 As PointF)
        Dim den As Single = (t1.X - t0.X) * (t2.Y - t0.Y) - (t2.X - t0.X) * (t1.Y - t0.Y)
        If Math.Abs(den) < 0.0001F Then Return
        Dim a As Single = ((p1.X - p0.X) * (t2.Y - t0.Y) - (p2.X - p0.X) * (t1.Y - t0.Y)) / den
        Dim b As Single = ((p1.Y - p0.Y) * (t2.Y - t0.Y) - (p2.Y - p0.Y) * (t1.Y - t0.Y)) / den
        Dim c As Single = ((p2.X - p0.X) * (t1.X - t0.X) - (p1.X - p0.X) * (t2.X - t0.X)) / den
        Dim d As Single = ((p2.Y - p0.Y) * (t1.X - t0.X) - (p1.Y - p0.Y) * (t2.X - t0.X)) / den
        Dim e As Single = p0.X - a * t0.X - c * t0.Y
        Dim ff As Single = p0.Y - b * t0.X - d * t0.Y

        ' GDI+ 对不可逆矩阵会直接抛「参数无效」：先自己算行列式挡掉退化三角形
        Dim det As Single = a * d - b * c
        If Single.IsNaN(det) OrElse Single.IsInfinity(det) OrElse Math.Abs(det) < 0.0008F Then Return
        If Single.IsNaN(a) OrElse Single.IsNaN(b) OrElse Single.IsNaN(c) OrElse Single.IsNaN(d) Then Return

        ' 三角形略微外扩，盖住两个三角形之间的接缝
        Dim ccx As Single = (p0.X + p1.X + p2.X) / 3.0F
        Dim ccy As Single = (p0.Y + p1.Y + p2.Y) / 3.0F
        Dim e0 As PointF = Expand(p0, ccx, ccy)
        Dim e1 As PointF = Expand(p1, ccx, ccy)
        Dim e2 As PointF = Expand(p2, ccx, ccy)

        Dim state As GraphicsState = g.Save()
        Try
            Using path As New GraphicsPath()
                path.AddPolygon(New PointF() {e0, e1, e2})
                g.SetClip(path, CombineMode.Replace)
                g.Transform = New Matrix(a, b, c, d, e, ff)
                g.DrawImage(img, 0, 0, img.Width, img.Height)
            End Using
        Catch
            ' 极端角度下三角形退化，跳过这一个面即可，别让整个控件变红叉
        Finally
            g.Restore(state)
        End Try
    End Sub

    Private Shared Function Expand(p As PointF, cx As Single, cy As Single) As PointF
        Dim dx As Single = p.X - cx
        Dim dy As Single = p.Y - cy
        Dim len As Single = CSng(Math.Sqrt(dx * dx + dy * dy))
        If len < 0.001F Then Return p
        Return New PointF(p.X + dx / len * 0.7F, p.Y + dy / len * 0.7F)
    End Function

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button <> MouseButtons.Left Then Return
        _dragging = True
        _lastPoint = e.Location
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If Not _dragging Then Return
        _angleY += (e.X - _lastPoint.X) * 0.6
        _angleX += (e.Y - _lastPoint.Y) * 0.4
        If _angleX > 40 Then _angleX = 40
        If _angleX < -40 Then _angleX = -40
        _lastPoint = e.Location
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        _dragging = False
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _dragging = False
    End Sub
End Class
