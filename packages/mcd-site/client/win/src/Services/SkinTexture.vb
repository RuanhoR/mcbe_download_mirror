' 皮肤贴图：把一张 64×64（现代）或 64×32（旧版）皮肤切成各个面。
' 旧版皮肤没有左臂/左腿，按 Minecraft 客户端的老规矩用右臂/右腿镜像。
Imports System
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO

Friend NotInheritable Class SkinTexture

    Public Property Pixels As Bitmap = Nothing
    ''' <summary>Alex 的细手臂（3px）还是 Steve 的粗手臂（4px）。</summary>
    Public Property Slim As Boolean = False
    Public Property Legacy As Boolean = False

    Private Sub New()
    End Sub

    Public Shared Function FromBytes(bytes As Byte()) As SkinTexture
        Try
            Using ms As New MemoryStream(bytes)
                Using src As Image = Image.FromStream(ms)
                    Return FromImage(src)
                End Using
            End Using
        Catch ex As Exception
            Logger.Warn("皮肤解析失败：" & ex.Message)
            Return Nothing
        End Try
    End Function

    Public Shared Function FromFile(path As String) As SkinTexture
        Try
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                Using src As Image = Image.FromStream(fs)
                    Return FromImage(src)
                End Using
            End Using
        Catch ex As Exception
            Logger.Warn("皮肤文件读取失败：" & ex.Message)
            Return Nothing
        End Try
    End Function

    Public Shared Function FromImage(src As Image) As SkinTexture
        If src Is Nothing Then Return Nothing
        If src.Width <> 64 OrElse (src.Height <> 64 AndAlso src.Height <> 32) Then
            Throw New Exception("皮肤尺寸必须是 64×64 或 64×32，当前是 " & src.Width & "×" & src.Height)
        End If
        Dim t As New SkinTexture()
        t.Pixels = New Bitmap(src)
        t.Legacy = (src.Height = 32)
        Return t
    End Function

    ''' <summary>裁一个面出来；旧版皮肤的左侧部件用镜像。</summary>
    Public Function Face(part As String, faceName As String) As Bitmap
        If Pixels Is Nothing Then Return Nothing
        Dim r As Rectangle
        Dim mirror As Boolean = False
        Select Case part
            Case "head"
                Select Case faceName
                    Case "top" : r = New Rectangle(8, 0, 8, 8)
                    Case "bottom" : r = New Rectangle(16, 0, 8, 8)
                    Case "right" : r = New Rectangle(0, 8, 8, 8)
                    Case "front" : r = New Rectangle(8, 8, 8, 8)
                    Case "left" : r = New Rectangle(16, 8, 8, 8)
                    Case Else : r = New Rectangle(24, 8, 8, 8)
                End Select
            Case "body"
                Select Case faceName
                    Case "top" : r = New Rectangle(20, 16, 8, 4)
                    Case "bottom" : r = New Rectangle(28, 16, 8, 4)
                    Case "right" : r = New Rectangle(16, 20, 4, 12)
                    Case "front" : r = New Rectangle(20, 20, 8, 12)
                    Case "left" : r = New Rectangle(28, 20, 4, 12)
                    Case Else : r = New Rectangle(32, 20, 8, 12)
                End Select
            Case "armright"
                Select Case faceName
                    Case "top" : r = New Rectangle(44, 16, 4, 4)
                    Case "bottom" : r = New Rectangle(48, 16, 4, 4)
                    Case "right" : r = New Rectangle(40, 20, 4, 12)
                    Case "front" : r = New Rectangle(44, 20, 4, 12)
                    Case "left" : r = New Rectangle(48, 20, 4, 12)
                    Case Else : r = New Rectangle(52, 20, 4, 12)
                End Select
            Case "armleft"
                If Legacy Then
                    Return MirrorFace("armright", faceName)
                End If
                Select Case faceName
                    Case "top" : r = New Rectangle(36, 48, 4, 4)
                    Case "bottom" : r = New Rectangle(40, 48, 4, 4)
                    Case "right" : r = New Rectangle(32, 52, 4, 12)
                    Case "front" : r = New Rectangle(36, 52, 4, 12)
                    Case "left" : r = New Rectangle(40, 52, 4, 12)
                    Case Else : r = New Rectangle(44, 52, 4, 12)
                End Select
            Case "legright"
                Select Case faceName
                    Case "top" : r = New Rectangle(4, 16, 4, 4)
                    Case "bottom" : r = New Rectangle(8, 16, 4, 4)
                    Case "right" : r = New Rectangle(0, 20, 4, 12)
                    Case "front" : r = New Rectangle(4, 20, 4, 12)
                    Case "left" : r = New Rectangle(8, 20, 4, 12)
                    Case Else : r = New Rectangle(12, 20, 4, 12)
                End Select
            Case "legleft"
                If Legacy Then
                    Return MirrorFace("legright", faceName)
                End If
                Select Case faceName
                    Case "top" : r = New Rectangle(20, 48, 4, 4)
                    Case "bottom" : r = New Rectangle(24, 48, 4, 4)
                    Case "right" : r = New Rectangle(16, 52, 4, 12)
                    Case "front" : r = New Rectangle(20, 52, 4, 12)
                    Case "left" : r = New Rectangle(24, 52, 4, 12)
                    Case Else : r = New Rectangle(28, 52, 4, 12)
                End Select
            Case Else
                Return Nothing
        End Select

        If r.Right > Pixels.Width OrElse r.Bottom > Pixels.Height Then Return Nothing
        Dim crop As Bitmap = Pixels.Clone(r, PixelFormat.Format32bppArgb)
        If mirror Then crop.RotateFlip(RotateFlipType.RotateNoneFlipX)
        Return crop
    End Function

    Private Function MirrorFace(part As String, faceName As String) As Bitmap
        Dim src As Bitmap = Face(part, faceName)
        If src Is Nothing Then Return Nothing
        Dim copy As New Bitmap(src)
        copy.RotateFlip(RotateFlipType.RotateNoneFlipX)
        Return copy
    End Function

    ''' <summary>披风贴图（64×32 格式里在 (1,1) 10×16；64×64 在 (0,0) 10×16）。</summary>
    Public Function Cape() As Bitmap
        If Pixels Is Nothing Then Return Nothing
        Dim r As New Rectangle(1, 1, 10, 16)
        If r.Right > Pixels.Width OrElse r.Bottom > Pixels.Height Then Return Nothing
        Return Pixels.Clone(r, PixelFormat.Format32bppArgb)
    End Function

End Class
