' 图标缓存：Modrinth 的 icon_url 绝大多数是 WebP，而 .NET Framework 的 GDI+ 解不了 WebP。
' 处理顺序：
'   1. 内存 / 磁盘缓存命中直接返回（磁盘统一存 PNG）
'   2. .webp 先走图片代理转 PNG（images.weserv.nl，实测可用），失败再直连
'   3. 非 webp（png/jpg）直连，GDI+ 直接解
'   4. 全失败返回 Nothing，界面自己画占位块
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading.Tasks

Friend NotInheritable Class IconCache

    Private Shared ReadOnly Http As New HttpClient()
    Private Shared ReadOnly Mem As New Dictionary(Of String, Image)(StringComparer.OrdinalIgnoreCase)
    Private Shared ReadOnly Gate As New Object()

    Private Sub New()
    End Sub

    Private Shared ReadOnly Property CacheDir As String
        Get
            Return IO.Path.Combine(AppConfig.DataDir, "cache", "icons")
        End Get
    End Property

    ''' <summary>取图片（失败返回 Nothing，调用方画占位图）。</summary>
    Public Shared Async Function [Get](url As String) As Task(Of Image)
        If String.IsNullOrWhiteSpace(url) Then Return Nothing
        SyncLock Gate
            Dim hit As Image = Nothing
            If Mem.TryGetValue(url, hit) Then Return hit
        End SyncLock

        Dim cachePath As String = IO.Path.Combine(CacheDir, Hash(url) & ".png")
        If File.Exists(cachePath) Then
            Dim cached As Image = LoadFromFile(cachePath)
            If cached IsNot Nothing Then
                SyncLock Gate
                    Mem(url) = cached
                End SyncLock
                Return cached
            End If
        End If

        Dim img As Image = Nothing
        Dim lower As String = url.ToLowerInvariant()
        If lower.EndsWith(".webp") Then img = Await FetchViaProxyAsync(url).ConfigureAwait(False)
        If img Is Nothing Then
            Dim bytes As Byte() = Await FetchBytesAsync(url).ConfigureAwait(False)
            If bytes IsNot Nothing Then img = Decode(bytes)
            If img Is Nothing AndAlso bytes IsNot Nothing AndAlso IsWebP(bytes) Then
                img = Await FetchViaProxyAsync(url).ConfigureAwait(False)
            End If
        End If
        If img Is Nothing Then Return Nothing

        SyncLock Gate
            Mem(url) = img
        End SyncLock
        SavePng(img, cachePath)
        Return img
    End Function

    ''' <summary>把 webp 交给图片代理转 PNG（只传域名+路径，省流量也避开二次编码）。</summary>
    Private Shared Async Function FetchViaProxyAsync(url As String) As Task(Of Image)
        Try
            Dim bare As String = url.Replace("https://", "").Replace("http://", "")
            Dim proxy As String = "https://images.weserv.nl/?url=" & Uri.EscapeDataString(bare) & "&output=png&w=128"
            Dim bytes As Byte() = Await FetchBytesAsync(proxy).ConfigureAwait(False)
            If bytes Is Nothing Then Return Nothing
            Return Decode(bytes)
        Catch ex As Exception
            Logger.Warn("WebP 转码失败：" & url & " · " & ex.Message)
            Return Nothing
        End Try
    End Function

    Private Shared Async Function FetchBytesAsync(url As String) As Task(Of Byte())
        Try
            Dim bytes As Byte() = Await Http.GetByteArrayAsync(url).ConfigureAwait(False)
            If bytes Is Nothing OrElse bytes.Length < 64 Then Return Nothing
            Return bytes
        Catch ex As Exception
            Logger.Warn("图标下载失败：" & url & " · " & ex.Message)
            Return Nothing
        End Try
    End Function

    Private Shared Function IsWebP(bytes As Byte()) As Boolean
        If bytes Is Nothing OrElse bytes.Length < 12 Then Return False
        Return bytes(0) = AscW("R"c) AndAlso bytes(1) = AscW("I"c) AndAlso bytes(2) = AscW("F"c) AndAlso bytes(3) = AscW("F"c) AndAlso
               bytes(8) = AscW("W"c) AndAlso bytes(9) = AscW("E"c) AndAlso bytes(10) = AscW("B"c) AndAlso bytes(11) = AscW("P"c)
    End Function

    Private Shared Sub SavePng(img As Image, cachePath As String)
        Try
            If Not Directory.Exists(CacheDir) Then Directory.CreateDirectory(CacheDir)
            Using bmp As New Bitmap(img)
                bmp.Save(cachePath, ImageFormat.Png)
            End Using
        Catch
        End Try
    End Sub

    Private Shared Function LoadFromFile(cachePath As String) As Image
        Try
            Return Decode(File.ReadAllBytes(cachePath))
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>用内存流解码，避免 Image.FromFile 把文件锁住导致缓存文件删不掉。</summary>
    Private Shared Function Decode(bytes As Byte()) As Image
        Try
            Dim ms As New MemoryStream(bytes)
            Dim img As Image = Image.FromStream(ms)
            Return img
        Catch
            Return Nothing
        End Try
    End Function

    Private Shared Function Hash(text As String) As String
        Using sha As SHA1 = SHA1.Create()
            Dim h As Byte() = sha.ComputeHash(Encoding.UTF8.GetBytes(text))
            Dim sb As New StringBuilder()
            For i As Integer = 0 To 15
                sb.Append(h(i).ToString("x2"))
            Next
            Return sb.ToString()
        End Using
    End Function

End Class
