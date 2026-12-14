' JDK 安装：给需要「完整 JDK」的人用（开发、跑服务端、某些模组要 javac/jshell）。
'
' 只玩原版其实官方 JRE 就够（JavaRuntimeInstaller），这里补的是 Adoptium Temurin JDK。
' 国内直连 GitHub Releases 经常只有几十 KB/s，所以先走国内镜像，再回官方：
'   1. 清华 TUNA 的 Adoptium 镜像（实测 ~5.7 MB/s）
'   2. 华为云镜像（老版本 8 的 zip 比较全）
'   3. Adoptium API 拿 GitHub 直链
'   4. 微软 OpenJDK（aka.ms）
' 阿里云 mirrors.aliyun.com/openjdk/ 现在返回 404，已弃用。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

Friend NotInheritable Class JdkInstaller

    Private Const TunaBase As String = "https://mirrors.tuna.tsinghua.edu.cn/Adoptium"
    Private Const HuaweiBase As String = "https://repo.huaweicloud.com:8443/artifactory/java-local/jdk"
    Private Const AdoptiumApi As String = "https://api.adoptium.net/v3/assets/latest"

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromMinutes(10)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0")
    End Sub

    ''' <summary>这个主版本的 JDK 装在哪（没装返回空）。</summary>
    Public Shared Function InstalledPath(major As Integer) As String
        Return FindJavaw(DirFor(major))
    End Function

    Public Shared Function DirFor(major As Integer) As String
        Return IO.Path.Combine(JavaInstaller.GameRoot(), "runtime", "adoptium-jdk-" & major.ToString())
    End Function

    ''' <summary>下载并解压一份 JDK，返回 javaw.exe 路径。</summary>
    Public Shared Async Function EnsureAsync(major As Integer,
                                             progress As IProgress(Of JavaProgress),
                                             token As CancellationToken) As Task(Of String)
        Dim have As String = InstalledPath(major)
        If have <> "" Then Return have

        Dim dir As String = DirFor(major)
        Directory.CreateDirectory(dir)
        If progress IsNot Nothing Then progress.Report(New JavaProgress With {.Stage = "准备 JDK " & major.ToString()})

        Dim urls As List(Of String) = Await CandidateUrlsAsync(major, token).ConfigureAwait(False)
        If urls.Count = 0 Then Throw New Exception("没找到 Java " & major.ToString() & " 的 JDK 下载地址（镜像和官方都没通）")

        Dim zip As String = IO.Path.Combine(AppConfig.DownloadsDir, "jdk-" & major.ToString() & ".zip")
        Dim lastErr As Exception = Nothing
        For Each u As String In urls
            Try
                Logger.Info("下载 JDK " & major.ToString() & "：" & u)
                Await DownloadZipAsync(u, zip, progress, token).ConfigureAwait(False)
                Await Task.Run(Sub() Extract(zip, dir), token).ConfigureAwait(False)
                Dim exe As String = FindJavaw(dir)
                If exe = "" Then Throw New Exception("解压后没找到 bin\javaw.exe")
                If AppConfig.Current.AutoDeleteInstaller Then
                    Try
                        If File.Exists(zip) Then File.Delete(zip)
                    Catch
                    End Try
                End If
                Try
                    File.WriteAllText(IO.Path.Combine(dir, "mcdownload-jdk.json"),
                                      "{""major"":" & major.ToString() & ",""source"":""" & u.Replace("\", "\\") &
                                      """,""installedAt"":""" & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & """}",
                                      New Text.UTF8Encoding(False))
                Catch
                End Try
                Logger.Info("JDK " & major.ToString() & " 已装好：" & exe)
                Return exe
            Catch ex As OperationCanceledException
                If token.IsCancellationRequested Then Throw
                lastErr = ex
            Catch ex As Exception
                lastErr = ex
                Logger.Warn("JDK 下载源失败：" & u & " · " & ex.Message)
            End Try
        Next
        Throw New Exception("JDK 下载失败：" & If(lastErr Is Nothing, "无可用源", lastErr.Message))
    End Function

    ' ---------------------------------------------------------------- 找地址

    ''' <summary>按顺序收集候选下载地址（国内镜像优先）。</summary>
    Private Shared Async Function CandidateUrlsAsync(major As Integer, token As CancellationToken) As Task(Of List(Of String))
        Dim list As New List(Of String)()

        ' 1) 清华 TUNA：目录里挑版本号最大的 zip
        Try
            Dim dirUrl As String = TunaBase & "/" & major.ToString() & "/jdk/x64/windows/"
            Dim html As String = Await GetTextAsync(dirUrl, token).ConfigureAwait(False)
            Dim best As String = ""
            For Each m As Match In Regex.Matches(html, "href=""([^""]+\." & "zip)""")
                Dim f As String = m.Groups(1).Value
                If f.Contains("jdk") AndAlso f.Contains("x64") AndAlso f.Contains("windows") Then
                    If best = "" OrElse VersionScore(f) > VersionScore(best) Then best = f
                End If
            Next
            If best <> "" Then list.Add(dirUrl & Uri.EscapeDataString(best).Replace("%2F", "/"))
        Catch ex As Exception
            Logger.Info("TUNA 镜像不可用（" & major.ToString() & "）：" & ex.Message)
        End Try

        ' 2) 华为云：老版本（8）比较全，文件名里带 windows-x64
        If major <= 8 Then
            Try
                Dim html As String = Await GetTextAsync(HuaweiBase & "/", token).ConfigureAwait(False)
                Dim ver As String = ""
                For Each m As Match In Regex.Matches(html, "href=""(8u[0-9]+-b[0-9]+)/""")
                    Dim v As String = m.Groups(1).Value
                    If ver = "" OrElse VersionScore(v) > VersionScore(ver) Then ver = v
                Next
                If ver <> "" Then
                    Dim vHtml As String = Await GetTextAsync(HuaweiBase & "/" & Uri.EscapeDataString(ver) & "/", token).ConfigureAwait(False)
                    For Each m As Match In Regex.Matches(vHtml, "href=""([^""]*(jdk|openjdk)[^""]*windows-x64[^""]*\.zip)""")
                        list.Add(HuaweiBase & "/" & Uri.EscapeDataString(ver) & "/" & Uri.EscapeDataString(m.Groups(1).Value))
                    Next
                End If
            Catch ex As Exception
                Logger.Info("华为云镜像不可用：" & ex.Message)
            End Try
        End If

        ' 3) Adoptium 官方 API（拿 GitHub 直链）
        Try
            Dim api As String = AdoptiumApi & "/" & major.ToString() & "/hotspot?os=windows&architecture=x64&image_type=jdk"
            Dim text As String = Await GetTextAsync(api, token).ConfigureAwait(False)
            Dim rows As List(Of Dictionary(Of String, Object)) = Json.Children(Json.ParseObject("{" & """rows""" & ":" & text & "}"), "rows")
            If rows.Count > 0 Then
                Dim bin As Dictionary(Of String, Object) = Json.Child(rows(0), "binary")
                Dim pkg As Dictionary(Of String, Object) = Json.Child(bin, "package")
                Dim link As String = Json.Str(pkg, "link")
                If link <> "" Then list.Add(link)
            End If
        Catch ex As Exception
            Logger.Info("Adoptium API 不可用：" & ex.Message)
        End Try

        ' 4) 微软 OpenJDK（只有 17 / 21 有直接链接）
        If major = 17 OrElse major = 21 Then
            list.Add("https://aka.ms/download-jdk/microsoft-jdk-" & major.ToString() & "-windows-x64.zip")
        End If

        Return list
    End Function

    Private Shared Async Function GetTextAsync(url As String, token As CancellationToken) As Task(Of String)
        Using res As HttpResponseMessage = Await Http.GetAsync(url, token).ConfigureAwait(False)
            res.EnsureSuccessStatusCode()
            Return Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
        End Using
    End Function

    ' ---------------------------------------------------------------- 下载 / 解压

    Private Shared Async Function DownloadZipAsync(url As String, dest As String,
                                                   progress As IProgress(Of JavaProgress),
                                                   token As CancellationToken) As Task
        Dim dir As String = IO.Path.GetDirectoryName(dest)
        If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
        Dim tmp As String = dest & ".part-" & Guid.NewGuid().ToString("N").Substring(0, 8)
        Try
            Using res As HttpResponseMessage = Await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(False)
                res.EnsureSuccessStatusCode()
                Dim total As Long = If(res.Content.Headers.ContentLength.HasValue, res.Content.Headers.ContentLength.Value, 0)
                Using input As IO.Stream = Await res.Content.ReadAsStreamAsync().ConfigureAwait(False)
                    Using fs As New FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                        Dim buffer(65535) As Byte
                        Dim got As Long = 0
                        Dim last As Long = 0
                        Dim sw As System.Diagnostics.Stopwatch = System.Diagnostics.Stopwatch.StartNew()
                        Do
                            Dim n As Integer = Await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(False)
                            If n <= 0 Then Exit Do
                            Await fs.WriteAsync(buffer, 0, n, token).ConfigureAwait(False)
                            got += n
                            If progress IsNot Nothing AndAlso sw.ElapsedMilliseconds - last >= 300 Then
                                last = sw.ElapsedMilliseconds
                                progress.Report(New JavaProgress With {
                                    .Stage = "下载 JDK（" & (got \ 1048576).ToString() & "/" & (total \ 1048576).ToString() & " MB）",
                                    .Bytes = got, .BytesTotal = total})
                            End If
                        Loop
                        If progress IsNot Nothing Then
                            progress.Report(New JavaProgress With {.Stage = "下载 JDK 完成", .Bytes = got, .BytesTotal = If(total > 0, total, got)})
                        End If
                    End Using
                End Using
            End Using
            Try
                If File.Exists(dest) Then File.Delete(dest)
            Catch
            End Try
            File.Move(tmp, dest)
        Finally
            Try
                If File.Exists(tmp) Then File.Delete(tmp)
            Catch
            End Try
        End Try
    End Function

    ''' <summary>解压 JDK（zip 里通常有一层 jdk-x.y.z+w 根目录，剥掉它）。</summary>
    Private Shared Sub Extract(zipPath As String, targetDir As String)
        Using zip As ZipArchive = ZipFile.OpenRead(zipPath)
            For Each entry As ZipArchiveEntry In zip.Entries
                Dim rel As String = entry.FullName.Replace("/"c, IO.Path.DirectorySeparatorChar)
                If rel.EndsWith(IO.Path.DirectorySeparatorChar.ToString()) Then Continue For
                Dim slash As Integer = rel.IndexOf(IO.Path.DirectorySeparatorChar)
                Dim inner As String = If(slash >= 0, rel.Substring(slash + 1), rel)
                If inner = "" Then Continue For
                Dim dst As String = IO.Path.Combine(targetDir, inner)
                Dim dstDir As String = IO.Path.GetDirectoryName(dst)
                If Not Directory.Exists(dstDir) Then Directory.CreateDirectory(dstDir)
                entry.ExtractToFile(dst, True)
            Next
        End Using
    End Sub

    ''' <summary>文件名里的版本号 → 可比较的整数（越大越新）。认 hotspot_17.0.21_9 与 8u202-b08 两种写法。</summary>
    Private Shared Function VersionScore(name As String) As Long
        Try
            Dim m As Match = Regex.Match(name, "hotspot_(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:_(\d+))?")
            If m.Success Then
                Return Num(m, 1) * 1000000000L + Num(m, 2) * 1000000L + Num(m, 3) * 1000L + Num(m, 4)
            End If
            Dim m8 As Match = Regex.Match(name, "8u(\d+)-b(\d+)")
            If m8.Success Then Return 8L * 1000000000L + Num(m8, 1) * 1000L + Num(m8, 2)
        Catch
        End Try
        Return 0
    End Function

    Private Shared Function Num(m As Match, idx As Integer) As Long
        If idx >= m.Groups.Count OrElse Not m.Groups(idx).Success Then Return 0
        Dim v As Long = 0
        Long.TryParse(m.Groups(idx).Value, v)
        Return v
    End Function

    Private Shared Function FindJavaw(dir As String) As String
        If Not Directory.Exists(dir) Then Return ""
        Dim direct As String = IO.Path.Combine(dir, "bin", "javaw.exe")
        If File.Exists(direct) Then Return direct
        Try
            For Each subDir As String In Directory.GetDirectories(dir)
                Dim f As String = IO.Path.Combine(subDir, "bin", "javaw.exe")
                If File.Exists(f) Then Return f
            Next
        Catch
        End Try
        Return ""
    End Function
End Class
