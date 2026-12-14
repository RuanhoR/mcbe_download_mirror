' 皮肤头像：优先用 mc-heads 按名字/UUID 取真实皮肤头，取不到就本地画一个默认皮肤头。
'
' 离线名（比如 Player1234）在 mc-heads 上没有皮肤时会返回 Steve 头像；
' 网络不通时本地按名字哈希画 Steve / Alex 两种像素头，同名永远同一张，看着就像「算出来的」。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Threading.Tasks

Friend NotInheritable Class SkinService

    Private Sub New()
    End Sub

    ''' <summary>当前账号用于查皮肤的名字或 UUID（微软账号用 UUID 才准）。</summary>
    Public Shared Function CurrentKey() As String
        Dim a As JavaAccount = MinecraftAuth.Current
        If a.IsMicrosoft AndAlso a.Uuid <> "" Then Return a.Uuid
        Return If(String.IsNullOrWhiteSpace(a.Name), "Steve", a.Name)
    End Function

    ''' <summary>minotar 稳定、支持离线名（返回默认皮肤），优先用它。</summary>
    Public Shared Function HeadUrl(key As String) As String
        If String.IsNullOrWhiteSpace(key) Then Return ""
        Return "https://minotar.net/helm/" & Uri.EscapeDataString(key.Trim()) & "/64.png"
    End Function

    ''' <summary>备用源：mc-heads（部分昵称会 403）。</summary>
    Public Shared Function AltHeadUrl(key As String) As String
        If String.IsNullOrWhiteSpace(key) Then Return ""
        Return "https://mc-heads.net/avatar/" & Uri.EscapeDataString(key.Trim()) & "/64"
    End Function

    Public Shared Function BodyUrl(key As String) As String
        If String.IsNullOrWhiteSpace(key) Then Return ""
        Return "https://minotar.net/armor/body/" & Uri.EscapeDataString(key.Trim()) & "/180.png"
    End Function

    ''' <summary>整张皮肤（64×64 / 64×32）：minotar 支持离线名，返回默认皮肤。</summary>
    Public Shared Async Function LoadRemoteSkinAsync(key As String) As Task(Of Byte())
        If String.IsNullOrWhiteSpace(key) Then Return Nothing
        Try
            Using http As New Net.Http.HttpClient()
                http.Timeout = TimeSpan.FromSeconds(20)
                http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0")
                Return Await http.GetByteArrayAsync("https://minotar.net/skin/" & Uri.EscapeDataString(key.Trim())).ConfigureAwait(False)
            End Using
        Catch ex As Exception
            Logger.Warn("下载皮肤失败：" & key & " · " & ex.Message)
            Return Nothing
        End Try
    End Function

    ''' <summary>取头像（64×64）。网络失败用本地默认皮肤头。</summary>
    Public Shared Async Function LoadHeadAsync(key As String) As Task(Of Image)
        Dim img As Image = Nothing
        Try
            If key <> "" Then img = Await IconCache.Get(HeadUrl(key)).ConfigureAwait(False)
            If img Is Nothing AndAlso key <> "" Then img = Await IconCache.Get(AltHeadUrl(key)).ConfigureAwait(False)
        Catch
        End Try
        If img Is Nothing Then img = DrawDefaultHead(key, 64)
        Return img
    End Function

    ''' <summary>
    ''' 本地默认皮肤头：按名字哈希在 Steve / Alex 两套配色里挑一套，8×8 像素放大。
    ''' 这样离线名也有稳定头像，不会全是同一个灰块。
    ''' </summary>
    Public Shared Function DrawDefaultHead(key As String, size As Integer) As Image
        Dim bmp As New Bitmap(size, size)
        Dim hash As Integer = 0
        For Each ch As Char In If(key, "")
            ' 用 Long 中间量再截断：Integer 直接乘会溢出（VB 的算术是带检查的）
            hash = CInt((CLng(hash) * 31L + AscW(ch)) And &H7FFFFFFFL)
        Next
        Dim alex As Boolean = (hash Mod 2) = 1

        Dim hair As Color = If(alex, Color.FromArgb(&HC4, &H6B, &H2C), Color.FromArgb(&H38, &H28, &H18))
        Dim skin As Color = If(alex, Color.FromArgb(&HF6, &HC6, &H9C), Color.FromArgb(&HC6, &H97, &H70))
        Dim skinDark As Color = If(alex, Color.FromArgb(&HE0, &HAE, &H84), Color.FromArgb(&HAF, &H83, &H5E))
        Dim eye As Color = If(alex, Color.FromArgb(&H57, &H8B, &H3A), Color.FromArgb(&H3F, &H5A, &H9A))
        Dim white As Color = Color.FromArgb(&HF2, &HF2, &HF2)
        Dim mouth As Color = Color.FromArgb(&H8A, &H4A, &H3C)
        Dim shirt As Color = If(alex, Color.FromArgb(&H5E, &HC1, &H5B), Color.FromArgb(&H00, &HA8, &HA8))

        ' 8×8 的颜色表：H=头发 S=皮肤 D=暗肤色 E=眼白 P=瞳孔 M=嘴 C=衣服
        Dim rows As String() = {
            "HHHHHHHH",
            "HHHHHHHH",
            "HSSSSSSH",
            "SSSSSSSS",
            "SEPSSPES",
            "SSSSSSSS",
            "SSDMMDSS",
            "CCSSSSCC"}

        Using g As Graphics = Graphics.FromImage(bmp)
            g.InterpolationMode = InterpolationMode.NearestNeighbor
            g.PixelOffsetMode = PixelOffsetMode.Half
            Dim cell As Double = size / 8.0
            For y As Integer = 0 To 7
                For x As Integer = 0 To 7
                    Dim ch As Char = rows(y)(x)
                    Dim c As Color = skin
                    Select Case ch
                        Case "H"c : c = hair
                        Case "S"c : c = skin
                        Case "D"c : c = skinDark
                        Case "E"c : c = white
                        Case "P"c : c = eye
                        Case "M"c : c = mouth
                        Case "C"c : c = shirt
                    End Select
                    Using br As New SolidBrush(c)
                        g.FillRectangle(br, CInt(x * cell), CInt(y * cell), CInt(Math.Ceiling(cell)), CInt(Math.Ceiling(cell)))
                    End Using
                Next
            Next
        End Using
        Return bmp
    End Function

    ''' <summary>圆形裁剪：头像控件用圆角矩形更好看。</summary>
    Public Shared Function RoundImage(src As Image, size As Integer, radius As Integer) As Image
        If src Is Nothing Then Return Nothing
        Dim bmp As New Bitmap(size, size)
        Using g As Graphics = Graphics.FromImage(bmp)
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.InterpolationMode = InterpolationMode.HighQualityBicubic
            Using path As GraphicsPath = Theme.RoundRect(New Rectangle(0, 0, size - 1, size - 1), radius)
                g.SetClip(path)
                g.DrawImage(src, New Rectangle(0, 0, size, size))
            End Using
            Using pen As New Pen(Theme.Border, 2)
                Using path2 As GraphicsPath = Theme.RoundRect(New Rectangle(1, 1, size - 3, size - 3), radius)
                    g.DrawPath(pen, path2)
                End Using
            End Using
        End Using
        Return bmp
    End Function

End Class
