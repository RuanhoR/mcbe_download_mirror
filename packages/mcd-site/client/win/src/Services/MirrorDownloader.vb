' 从移动云盘镜像直链下载安装包：进度、断点续传、取消、文件头校验。
'
' 帮助中心里两个坑在这里处理掉：
'  1. 139 解析出来的文件常被叫成 .zip，其实是 Appx（ZIP 容器）——按文件头 PK 识别并改名；
'  2. 0x80070570 / 0x8007000B / 0x80073CF0 多半是下载损坏，下载完先做头 + 体积校验。
Imports System
Imports System.IO
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Threading
Imports System.Threading.Tasks

Friend Class DownloadProgress
    Public Property Percent As Integer = 0
    Public Property Received As Long = 0
    Public Property Total As Long = 0
    Public Property SpeedText As String = ""
    Public Property StatusText As String = ""
End Class

Friend NotInheritable Class MirrorDownloader

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = Timeout.InfiniteTimeSpan
        ' 移动云盘的直链对请求头比较敏感：伪装成正常浏览器（Chrome on Windows），
        ' 并补上 Accept / Accept-Language，否则容易被判定为脚本请求直接 403。
        Http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) " &
            "Chrome/126.0.0.0 Safari/537.36")
        Http.DefaultRequestHeaders.Accept.ParseAdd("*/*")
        Http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en;q=0.8")
        Http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Encoding", "gzip, deflate, br")
        Http.DefaultRequestHeaders.TryAddWithoutValidation("Sec-Fetch-Mode", "navigate")
        Http.DefaultRequestHeaders.TryAddWithoutValidation("Sec-Fetch-Dest", "document")
        Http.DefaultRequestHeaders.TryAddWithoutValidation("Sec-Fetch-Site", "same-site")
        Http.DefaultRequestHeaders.TryAddWithoutValidation("Upgrade-Insecure-Requests", "1")
    End Sub

    ''' <summary>按直链域名给一个合理的 Referer（139 云盘必须带站内来源）。</summary>
    Private Shared Function RefererFor(url As String) As String
        Try
            Dim u As New Uri(url)
            Dim host As String = u.Host.ToLowerInvariant()
            If host.Contains("139.com") OrElse host.Contains("caiyun") Then Return "https://yun.139.com/"
            If host.Contains("ruanhor") Then Return AppConfig.Current.ApiBase.TrimEnd("/"c) & "/"
            Return u.Scheme & "://" & u.Host & "/"
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>安装完成后清理安装包与 .part 残留，别把几个 G 的文件留在硬盘上。</summary>
    Public Shared Sub CleanupPackage(path As String)
        For Each p As String In New String() {path, path & ".part"}
            Try
                If Not String.IsNullOrEmpty(p) AndAlso IO.File.Exists(p) Then IO.File.Delete(p)
            Catch ex As Exception
                Logger.Warn("清理安装包失败：" & p & " · " & ex.Message)
            End Try
        Next
    End Sub

    ''' <summary>把目录里遗留的分片文件清掉（上次中断的下载）：.part 与 .part-xxxxxxxx。</summary>
    Public Shared Sub CleanupPartFiles(dir As String)
        Try
            If Not IO.Directory.Exists(dir) Then Return
            For Each pattern As String In New String() {"*.part", "*.part-*"}
                For Each f As String In IO.Directory.GetFiles(dir, pattern)
                    Try
                        IO.File.Delete(f)
                    Catch
                    End Try
                Next
            Next
        Catch
        End Try
    End Sub

    ''' <summary>
    ''' 启动时清掉「一天前的分片」：正在下载的进程用的分片不会被误删，
    ''' 崩溃/断电留下的半截文件也不会一直堆在下载目录里。
    ''' </summary>
    Public Shared Sub PurgeStaleParts(dir As String)
        Try
            If Not IO.Directory.Exists(dir) Then Return
            Dim limit As Date = Date.Now.AddHours(-24)
            Dim removed As Integer = 0
            For Each pattern As String In New String() {"*.part", "*.part-*"}
                For Each f As String In IO.Directory.GetFiles(dir, pattern)
                    Try
                        If IO.File.GetLastWriteTime(f) < limit Then
                            IO.File.Delete(f)
                            removed += 1
                        End If
                    Catch
                    End Try
                Next
            Next
            If removed > 0 Then Logger.Info("清理过期下载分片：" & removed.ToString() & " 个")
        Catch
        End Try
    End Sub

    ''' <summary>下载目录占用的字节数（设置页显示用）。</summary>
    Public Shared Function FolderSize(dir As String) As Long
        Try
            If Not IO.Directory.Exists(dir) Then Return 0
            Dim total As Long = 0
            For Each f As String In IO.Directory.GetFiles(dir, "*", IO.SearchOption.AllDirectories)
                Try
                    total += New IO.FileInfo(f).Length
                Catch
                End Try
            Next
            Return total
        Catch
            Return 0
        End Try
    End Function

    Public Shared Function SafeFileName(name As String) As String
        If String.IsNullOrWhiteSpace(name) Then Return "minecraft-package.appx"
        Dim invalid As Char() = Path.GetInvalidFileNameChars()
        For Each c As Char In invalid
            name = name.Replace(c, "_"c)
        Next
        Return name.Trim()
    End Function

    ''' <summary>
    ''' 下载到 %LOCALAPPDATA%\MCDownload\Client\downloads\&lt;name&gt;。
    ''' 返回最终文件路径（已按文件头改好扩展名）。
    ''' </summary>
    Public Shared Async Function DownloadAsync(directUrl As String, suggestedName As String,
                                              progress As IProgress(Of DownloadProgress),
                                              token As CancellationToken,
                                              Optional normalizeAsAppx As Boolean = True) As Task(Of String)
        If String.IsNullOrWhiteSpace(directUrl) Then Throw New Exception("没有可用的直链")
        Dim dir As String = AppConfig.Current.DownloadDir
        If String.IsNullOrWhiteSpace(dir) Then dir = AppConfig.DownloadsDir
        If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)

        ' 从直链 URL 里补一个合理的文件名
        Dim name As String = SafeFileName(suggestedName)
        If name = "minecraft-package.appx" OrElse Not Path.HasExtension(name) Then
            Try
                Dim u As New Uri(directUrl)
                Dim fromUrl As String = Path.GetFileName(u.AbsolutePath)
                If Not String.IsNullOrEmpty(fromUrl) Then name = SafeFileName(Uri.UnescapeDataString(fromUrl))
            Catch
            End Try
        End If
        Dim finalPath As String = Path.Combine(dir, name)
        Dim partPath As String = finalPath & ".part"

        ' 已有的完整文件直接复用（同版本重复安装不重新下 900MB）
        If File.Exists(finalPath) Then
            Dim fi As New FileInfo(finalPath)
            If fi.Length > 1024L * 1024L Then
                Report(progress, 100, fi.Length, fi.Length, "已存在，跳过下载", "")
                Return If(normalizeAsAppx, NormalizeBySignature(finalPath), finalPath)
            End If
        End If

        Dim existing As Long = 0
        If File.Exists(partPath) Then existing = New FileInfo(partPath).Length

        Using req As New HttpRequestMessage(HttpMethod.Get, directUrl)
            Dim referer As String = RefererFor(directUrl)
            If referer <> "" Then req.Headers.Referrer = New Uri(referer)
            If existing > 0 Then req.Headers.Range = New RangeHeaderValue(existing, Nothing)
            Using res As HttpResponseMessage = Await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(False)
                If Not res.IsSuccessStatusCode AndAlso res.StatusCode <> Net.HttpStatusCode.PartialContent Then
                    Throw New Exception("直链返回 HTTP " & CInt(res.StatusCode).ToString())
                End If
                Dim append As Boolean = (res.StatusCode = Net.HttpStatusCode.PartialContent)
                Dim total As Long = If(res.Content.Headers.ContentLength.HasValue, res.Content.Headers.ContentLength.Value, 0)
                If append Then total += existing Else existing = 0
                If res.Content.Headers.ContentDisposition IsNot Nothing AndAlso
                   Not String.IsNullOrWhiteSpace(res.Content.Headers.ContentDisposition.FileName) Then
                    Dim cd As String = res.Content.Headers.ContentDisposition.FileName.Trim(""""c)
                    If Not String.IsNullOrEmpty(cd) Then
                        Dim newFinal As String = Path.Combine(dir, SafeFileName(cd))
                        If Not String.Equals(newFinal, finalPath, StringComparison.OrdinalIgnoreCase) Then
                            finalPath = newFinal
                            partPath = finalPath & ".part"
                            existing = 0
                            append = False
                        End If
                    End If
                End If

                Dim mode As FileMode = If(append, FileMode.Append, FileMode.Create)
                Using input As Stream = Await res.Content.ReadAsStreamAsync().ConfigureAwait(False)
                    Using output As New FileStream(partPath, mode, FileAccess.Write, FileShare.Read, 65536, True)
                        Dim buffer(65535) As Byte
                        Dim received As Long = existing
                        Dim sw As New System.Diagnostics.Stopwatch()
                        sw.Start()
                        Dim lastBytes As Long = received
                        Dim lastTicks As Long = sw.ElapsedMilliseconds
                        Do
                            Dim n As Integer = Await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(False)
                            If n <= 0 Then Exit Do
                            Await output.WriteAsync(buffer, 0, n, token).ConfigureAwait(False)
                            received += n
                            Dim elapsed As Long = sw.ElapsedMilliseconds - lastTicks
                            If elapsed >= 400 OrElse (total > 0 AndAlso received >= total) Then
                                Dim speed As Double = If(elapsed > 0, (received - lastBytes) * 1000.0 / elapsed / 1048576.0, 0)
                                Dim pct As Integer = If(total > 0, CInt(Math.Min(100, received * 100 \ total)), 0)
                                Report(progress, pct, received, total,
                                       speed.ToString("0.0") & " MB/s",
                                       FormatBytes(received) & If(total > 0, " / " & FormatBytes(total), ""))
                                lastBytes = received
                                lastTicks = sw.ElapsedMilliseconds
                            End If
                        Loop
                    End Using
                End Using
            End Using
        End Using

        token.ThrowIfCancellationRequested()
        If File.Exists(finalPath) Then File.Delete(finalPath)
        File.Move(partPath, finalPath)
        Dim fi2 As New FileInfo(finalPath)
        If fi2.Length < 1024L * 1024L Then
            Throw New Exception("下载文件异常小（" & FormatBytes(fi2.Length) & "），可能是额度页/错误页，请重新解析直链")
        End If
        CleanupPartFiles(dir)
        Report(progress, 100, fi2.Length, fi2.Length, "完成", If(normalizeAsAppx, "校验文件头…", "完成"))
        Return If(normalizeAsAppx, NormalizeBySignature(finalPath), finalPath)
    End Function

    ''' <summary>PK 开头 = ZIP 容器 = Appx（可能被命名成 .zip）；MZ 开头 = PE = GDK exe。</summary>
    Public Shared Function NormalizeBySignature(filePath As String) As String
        Dim ext As String = Path.GetExtension(filePath).ToLowerInvariant()
        Dim head(1) As Byte
        Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
            If fs.Length >= 2 Then fs.Read(head, 0, 2)
        End Using
        If head(0) = &H50 AndAlso head(1) = &H4B Then
            If ext <> ".appx" AndAlso ext <> ".msix" AndAlso ext <> ".appxbundle" AndAlso ext <> ".msixbundle" Then
                Dim target As String = Path.ChangeExtension(filePath, ".appx")
                If File.Exists(target) Then File.Delete(target)
                File.Move(filePath, target)
                Logger.Info("下载文件是 ZIP 容器，按 Appx 处理并改名：" & Path.GetFileName(target))
                Return target
            End If
        ElseIf head(0) = &H4D AndAlso head(1) = &H5A Then
            If ext <> ".exe" Then
                Dim target As String = Path.ChangeExtension(filePath, ".exe")
                If File.Exists(target) Then File.Delete(target)
                File.Move(filePath, target)
                Return target
            End If
        End If
        Return filePath
    End Function

    Public Shared Function DetectBuild(filePath As String) As BuildKind
        Dim ext As String = Path.GetExtension(filePath).ToLowerInvariant()
        Dim head(1) As Byte
        Try
            Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                If fs.Length >= 2 Then fs.Read(head, 0, 2)
            End Using
        Catch
            Return BuildKind.Unknown
        End Try
        If head(0) = &H4D AndAlso head(1) = &H5A Then Return BuildKind.GdkExe
        If head(0) = &H50 AndAlso head(1) = &H4B Then Return BuildKind.UwpAppx
        If ext = ".exe" Then Return BuildKind.GdkExe
        If ext = ".appx" OrElse ext = ".msix" OrElse ext = ".appxbundle" OrElse ext = ".msixbundle" Then Return BuildKind.UwpAppx
        Return BuildKind.Unknown
    End Function

    Private Shared Sub Report(progress As IProgress(Of DownloadProgress), pct As Integer,
                              received As Long, total As Long, speed As String, status As String)
        If progress Is Nothing Then Return
        progress.Report(New DownloadProgress() With {
            .Percent = pct, .Received = received, .Total = total,
            .SpeedText = speed, .StatusText = status})
    End Sub

    Public Shared Function FormatBytes(bytes As Long) As String
        If bytes <= 0 Then Return "0 B"
        If bytes >= 1073741824L Then Return (bytes / 1073741824.0).ToString("0.00") & " GB"
        If bytes >= 1048576L Then Return (bytes / 1048576.0).ToString("0.0") & " MB"
        If bytes >= 1024L Then Return (bytes / 1024.0).ToString("0.0") & " KB"
        Return bytes.ToString() & " B"
    End Function

End Class
