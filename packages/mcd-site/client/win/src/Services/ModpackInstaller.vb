' 整合包 / 模组安装。
'
' 整合包按 Modrinth 官方 .mrpack 规范（和 PCL 的 InstallPackModrinth 同一套流程）：
'   1. 下载 .mrpack（本质是 zip）
'   2. 读 modrinth.index.json：dependencies 给出 MC 版本 + 加载器版本
'   3. 先装原版，再装加载器（Fabric / Forge / NeoForge）
'   4. 解压 overrides/ 与 client-overrides/ 到版本目录
'   5. 按 files[] 下每个文件（跳过 env.client = unsupported，路径必须落在版本目录内）
'   6. 写一个只含 inheritsFrom 的版本 json，启动时合并父版本参数
' 版本目录同时作为「游戏目录」（mods/config/saves 都在这），所以整合包之间互不干扰。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Friend NotInheritable Class ModpackInstaller

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(180)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0 (https://mcd.wei.qzz.io)")
    End Sub

    ''' <summary>
    ''' 大文件多连接下载：cdn.modrinth.com 在国内单连接常常只有十几 KB/s，
    ''' 按 4MB 一段用 6 条连接并行拉，速度能翻几倍；服务器不支持 Range 时自动退回单连接。
    ''' </summary>
    Public Shared Async Function DownloadFastAsync(url As String, dest As String, sizeHint As Long,
                                                   token As CancellationToken,
                                                   Optional onBytes As Action(Of Long) = Nothing) As Task
        Dim dir As String = IO.Path.GetDirectoryName(dest)
        If Not String.IsNullOrEmpty(dir) AndAlso Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
        If File.Exists(dest) AndAlso New FileInfo(dest).Length > 0 Then Return
        If sizeHint < 4L * 1024L * 1024L Then
            Await DownloadFileAsync(url, dest, token, onBytes).ConfigureAwait(False)
            Return
        End If
        Dim failed As Exception = Nothing
        Try
            Await DownloadParallelAsync(url, dest, sizeHint, token, onBytes).ConfigureAwait(False)
        Catch ex As OperationCanceledException
            If token.IsCancellationRequested Then Throw
            failed = ex
        Catch ex As Exception
            failed = ex
        End Try
        If failed IsNot Nothing Then
            Logger.Warn("分段下载失败，改单连接：" & failed.Message)
            Await DownloadFileAsync(url, dest, token, onBytes).ConfigureAwait(False)
        End If
    End Function

    Private Shared Async Function DownloadParallelAsync(url As String, dest As String, size As Long,
                                                        token As CancellationToken,
                                                        onBytes As Action(Of Long)) As Task
        Const parts As Integer = 6
        Dim chunk As Long = (size + parts - 1) \ parts
        Dim received(parts - 1) As Long
        Dim total As Long = 0
        Dim gate As New Object()
        Dim tasks As New List(Of Task)()
        For i As Integer = 0 To parts - 1
            Dim start As Long = CLng(i) * chunk
            If start >= size Then Continue For
            Dim finish As Long = Math.Min(size - 1, start + chunk - 1)
            Dim partPath As String = dest & ".p" & i.ToString()
            Dim idx As Integer = i
            tasks.Add(Task.Run(Async Function()
                                   Await DownloadRangeAsync(url, partPath, start, finish, token,
                                       Sub(n)
                                           SyncLock gate
                                               total = total - received(idx) + n
                                               received(idx) = n
                                           End SyncLock
                                           If onBytes IsNot Nothing Then onBytes(total)
                                       End Sub).ConfigureAwait(False)
                               End Function))
        Next
        Await Task.WhenAll(tasks).ConfigureAwait(False)
        ' 合并分片（临时名带随机后缀，避免两路并发写同一个 .part）
        Dim tmp As String = dest & ".part-" & Guid.NewGuid().ToString("N").Substring(0, 8)
        Using out As New FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
            For i As Integer = 0 To parts - 1
                Dim partPath As String = dest & ".p" & i.ToString()
                If Not File.Exists(partPath) Then Continue For
                Using input As New FileStream(partPath, FileMode.Open, FileAccess.Read)
                    Await input.CopyToAsync(out).ConfigureAwait(False)
                End Using
                Try
                    File.Delete(partPath)
                Catch
                End Try
            Next
        End Using
        If File.Exists(dest) Then File.Delete(dest)
        File.Move(tmp, dest)
    End Function

    Private Shared Async Function DownloadRangeAsync(url As String, dest As String, start As Long, finish As Long,
                                                     token As CancellationToken,
                                                     onBytes As Action(Of Long)) As Task
        Using req As New HttpRequestMessage(HttpMethod.Get, url)
            req.Headers.Range = New Net.Http.Headers.RangeHeaderValue(start, finish)
            Using res As HttpResponseMessage = Await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(False)
                If res.StatusCode <> Net.HttpStatusCode.PartialContent Then
                    Throw New Exception("服务器不支持分段下载（HTTP " & CInt(res.StatusCode).ToString() & "）")
                End If
                Using input As IO.Stream = Await res.Content.ReadAsStreamAsync().ConfigureAwait(False)
                    Using fs As New FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                        Dim buffer(65535) As Byte
                        Dim got As Long = 0
                        Dim last As Long = 0
                        Dim sw As New System.Diagnostics.Stopwatch()
                        Do
                            Dim n As Integer = Await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(False)
                            If n <= 0 Then Exit Do
                            Await fs.WriteAsync(buffer, 0, n, token).ConfigureAwait(False)
                            got += n
                            If onBytes IsNot Nothing AndAlso sw.ElapsedMilliseconds - last >= 400 Then
                                last = sw.ElapsedMilliseconds
                                onBytes(got)
                            End If
                        Loop
                        If onBytes IsNot Nothing Then onBytes(got)
                    End Using
                End Using
            End Using
        End Using
    End Function

    ''' <summary>安装一个 Modrinth 整合包，返回新的版本 id（可直接启动）。</summary>
    Public Shared Async Function InstallAsync(project As ModrinthProject, version As ModrinthVersion,
                                              progress As IProgress(Of JavaProgress),
                                              token As CancellationToken) As Task(Of String)
        If version Is Nothing OrElse version.FileUrl = "" Then Throw New Exception("这个整合包没有可下载的文件")
        Dim root As String = JavaInstaller.GameRoot()
        Dim tempDir As String = IO.Path.Combine(root, "installers")
        Directory.CreateDirectory(tempDir)
        Dim mrpack As String = IO.Path.Combine(tempDir, SafeName(version.FileName, project.Slug & ".mrpack"))

        ' ---- 1. 下载 .mrpack ----
        progress.Report(New JavaProgress With {.Stage = "下载整合包", .Total = 1})
        Await DownloadFastAsync(version.FileUrl, mrpack, version.FileSize, token).ConfigureAwait(False)

        ' ---- 2. 读 index ----
        progress.Report(New JavaProgress With {.Stage = "读取整合包信息", .Total = 1})
        Dim indexJson As String = ""
        Using zip As ZipArchive = ZipFile.OpenRead(mrpack)
            Dim entry As ZipArchiveEntry = zip.GetEntry("modrinth.index.json")
            If entry Is Nothing Then
                For Each e As ZipArchiveEntry In zip.Entries
                    If e.FullName.EndsWith("modrinth.index.json", StringComparison.OrdinalIgnoreCase) Then
                        entry = e : Exit For
                    End If
                Next
            End If
            If entry Is Nothing Then Throw New Exception("这不是 Modrinth 整合包（缺少 modrinth.index.json）")
            Using sr As New StreamReader(entry.Open(), Encoding.UTF8)
                indexJson = sr.ReadToEnd()
            End Using
        End Using
        Dim index As Dictionary(Of String, Object) = Json.ParseObject(indexJson)
        Dim deps As Dictionary(Of String, Object) = Json.Child(index, "dependencies")
        Dim mc As String = Json.Str(deps, "minecraft")
        If mc = "" Then Throw New Exception("整合包没有写 Minecraft 版本，无法安装")

        Dim loaderKind As String = ""
        Dim loaderVer As String = ""
        Dim fabricVer As String = Json.Str(deps, "fabric-loader")
        If fabricVer <> "" Then loaderKind = "fabric" : loaderVer = fabricVer
        Dim forgeVer As String = Json.Str(deps, "forge")
        If forgeVer <> "" Then loaderKind = "forge" : loaderVer = StripMcPrefix(forgeVer, mc)
        Dim neoVer As String = Json.Str(deps, "neoforge")
        If neoVer = "" Then neoVer = Json.Str(deps, "neo-forge")
        If neoVer <> "" Then loaderKind = "neoforge" : loaderVer = neoVer
        If Json.Str(deps, "quilt-loader") <> "" Then
            Throw New Exception("这个整合包需要 Quilt 加载器，暂不支持（可以选 Fabric 版本的整合包）")
        End If

        ' ---- 3. 装原版 ----
        Dim manifest As List(Of JavaVersionEntry) = Await JavaInstaller.GetManifestAsync().ConfigureAwait(False)
        Dim vanilla As JavaVersionEntry = Nothing
        For Each e As JavaVersionEntry In manifest
            If e.Id = mc Then vanilla = e : Exit For
        Next
        If vanilla Is Nothing Then Throw New Exception("Mojang 清单里找不到 " & mc)
        Await JavaInstaller.InstallAsync(vanilla, WrapStage(progress, "安装原版 " & mc, 0), token).ConfigureAwait(False)

        ' ---- 4. 装加载器 ----
        Dim loaderId As String = mc
        If loaderKind <> "" Then
            progress.Report(New JavaProgress With {.Stage = "安装加载器 " & loaderKind & " " & loaderVer, .Total = 1})
            Select Case loaderKind
                Case "fabric"
                    loaderId = Await JavaLoaderInstaller.InstallFabricAsync(mc, loaderVer, progress, token).ConfigureAwait(False)
                Case "forge"
                    loaderId = Await JavaLoaderInstaller.InstallForgeAsync("forge", mc, loaderVer, progress, token).ConfigureAwait(False)
                Case "neoforge"
                    loaderId = Await JavaLoaderInstaller.InstallForgeAsync("neoforge", mc, loaderVer, progress, token).ConfigureAwait(False)
            End Select
        End If

        ' ---- 5. 版本目录 ----
        Dim packId As String = SafeName(project.Slug & "-" & version.VersionNumber, project.Slug & "-" & mc)
        Dim vdir As String = JavaInstaller.VersionDir(packId)
        Directory.CreateDirectory(vdir)

        progress.Report(New JavaProgress With {.Stage = "解压整合包文件", .Total = 1})
        Using zip As ZipArchive = ZipFile.OpenRead(mrpack)
            ExtractFolder(zip, "overrides/", vdir)
            ExtractFolder(zip, "client-overrides/", vdir)
        End Using

        ' ---- 6. 下载 files[] ----
        Dim jobs As New List(Of PackFile)()
        For Each f As Dictionary(Of String, Object) In Json.Children(index, "files")
            Dim rel As String = Json.Str(f, "path").Replace("/"c, "\"c).TrimStart("\"c)
            If rel = "" Then Continue For
            Dim env As Dictionary(Of String, Object) = Json.Child(f, "env")
            Dim client As String = Json.Str(env, "client")
            If client = "unsupported" Then Continue For
            Dim urls As New List(Of String)()
            For Each o As Object In Json.RawList(f, "downloads")
                Dim u As String = TryCast(o, String)
                If Not String.IsNullOrEmpty(u) Then urls.Add(u)
            Next
            If urls.Count = 0 Then Continue For
            Dim target As String = IO.Path.GetFullPath(IO.Path.Combine(vdir, rel))
            ' 路径穿越保护：整合包里的路径必须落在版本目录内
            If Not target.StartsWith(IO.Path.GetFullPath(vdir) & IO.Path.DirectorySeparatorChar,
                                    StringComparison.OrdinalIgnoreCase) Then
                Logger.Warn("整合包文件路径越界，已跳过：" & rel)
                Continue For
            End If
            jobs.Add(New PackFile With {
                .Url = urls(0),
                .FallbackUrl = If(urls.Count > 1, urls(1), ""),
                .Path = target,
                .Size = Math.Max(Json.Lng(f, "fileSize"), Json.Lng(f, "size")),
                .Sha1 = Json.Str(Json.Child(f, "hashes"), "sha1"),
                .IsOptional = (client = "optional")})
        Next

        Dim todo As New List(Of PackFile)()
        For Each j As PackFile In jobs
            If Not File.Exists(j.Path) Then todo.Add(j)
        Next
        Dim totalBytes As Long = 0
        For Each j As PackFile In todo
            totalBytes += Math.Max(0, j.Size)
        Next
        Dim done As Integer = 0
        Dim bytes As Long = 0
        ' 正在下载的每个文件的实时字节，用来让 MB/s 和进度在大文件上也动起来
        Dim live As New System.Collections.Concurrent.ConcurrentDictionary(Of Integer, Long)()
        Dim threads As Integer = Math.Max(1, Math.Min(32, AppConfig.Current.DownloadThreads))
        Dim cursor As Integer = -1
        Dim workers As New List(Of Task)()
        For w As Integer = 0 To threads - 1
            workers.Add(Task.Run(Async Function()
                                     Do
                                         Dim i As Integer = Threading.Interlocked.Increment(cursor)
                                         If i >= todo.Count Then Exit Do
                                         Dim job As PackFile = todo(i)
                                         Dim idx As Integer = i
                                         Try
                                             Await DownloadOneAsync(job, token, idx, live).ConfigureAwait(False)
                                         Catch ex As Exception
                                             If job.IsOptional Then
                                                 Logger.Warn("可选文件下载失败，已跳过：" & IO.Path.GetFileName(job.Path) & " · " & ex.Message)
                                             Else
                                                 Throw
                                             End If
                                         End Try
                                         Dim removed As Long = 0
                                         live.TryRemove(idx, removed)
                                         Dim d As Integer = Threading.Interlocked.Increment(done)
                                         Dim b As Long = Threading.Interlocked.Add(bytes, Math.Max(0, job.Size))
                                         progress.Report(New JavaProgress With {
                                             .Stage = "下载整合包文件", .Done = d, .Total = todo.Count,
                                             .Current = IO.Path.GetFileName(job.Path),
                                             .Bytes = b + LiveSum(live), .BytesTotal = totalBytes})
                                     Loop
                                 End Function))
        Next
        Await Task.WhenAll(workers).ConfigureAwait(False)

        ' ---- 7. 版本 json：只写 inheritsFrom，其余参数启动时从父版本合并 ----
        Dim vjson As New Dictionary(Of String, Object)()
        vjson("id") = packId
        vjson("inheritsFrom") = loaderId
        vjson("type") = "release"
        vjson("time") = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
        Dim marker As New Dictionary(Of String, Object)()
        marker("isolation") = True
        marker("pack") = True
        marker("packName") = project.Title
        marker("packVersion") = version.VersionNumber
        vjson("mcdownload") = marker
        File.WriteAllText(IO.Path.Combine(vdir, packId & ".json"), Json.Serialize(vjson), New UTF8Encoding(False))
        JavaInstaller.EnsureOptions(vdir)

        ' 装完删安装包，别占几百兆
        Try
            If File.Exists(mrpack) Then File.Delete(mrpack)
        Catch
        End Try
        Logger.Info("整合包安装完成：" & project.Title & " → " & packId)
        progress.Report(New JavaProgress With {.Stage = "完成", .Done = 1, .Total = 1})
        Return packId
    End Function

    ''' <summary>下载单个模组到目标版本的游戏目录 mods\。</summary>
    Public Shared Async Function InstallModAsync(version As ModrinthVersion, targetVersionId As String,
                                                 progress As IProgress(Of JavaProgress),
                                                 token As CancellationToken) As Task(Of String)
        If version Is Nothing OrElse version.FileUrl = "" Then Throw New Exception("这个模组没有可下载的文件")
        Dim gameDir As String = JavaInstaller.GameDirFor(targetVersionId)
        If Not Directory.Exists(gameDir) Then Directory.CreateDirectory(gameDir)
        Dim modDir As String = IO.Path.Combine(gameDir, "mods")
        Directory.CreateDirectory(modDir)
        Dim target As String = IO.Path.Combine(modDir, SafeName(version.FileName, "mod.jar"))
        progress.Report(New JavaProgress With {.Stage = "下载模组", .Total = 1, .BytesTotal = version.FileSize})
        Await DownloadFastAsync(version.FileUrl, target, version.FileSize, token,
                                Sub(n) progress.Report(New JavaProgress With {
                                                          .Stage = "下载模组", .Bytes = n, .BytesTotal = version.FileSize})).ConfigureAwait(False)
        progress.Report(New JavaProgress With {.Stage = "完成", .Done = 1, .Total = 1, .Bytes = version.FileSize, .BytesTotal = version.FileSize})
        Return target
    End Function

    ' ---------------- 内部 ----------------

    Private Class PackFile
        Public Property Url As String = ""
        Public Property FallbackUrl As String = ""
        Public Property Path As String = ""
        Public Property Size As Long = 0
        Public Property Sha1 As String = ""
        ''' <summary>env.client = optional：下载失败不算安装失败。</summary>
        Public Property IsOptional As Boolean = False
    End Class

    Private Shared Function LiveSum(live As System.Collections.Concurrent.ConcurrentDictionary(Of Integer, Long)) As Long
        Dim total As Long = 0
        For Each kv As KeyValuePair(Of Integer, Long) In live
            total += kv.Value
        Next
        Return total
    End Function

    ''' <summary>把 JavaProgress 包一层，只改阶段名（字节/文件数照旧往上抛）。</summary>
    Private Shared Function WrapStage(inner As IProgress(Of JavaProgress), stage As String, done As Integer) As IProgress(Of JavaProgress)
        Return New Progress(Of JavaProgress)(Sub(p)
                                                 inner.Report(New JavaProgress With {
                                                     .Stage = stage, .Done = p.Done, .Total = p.Total,
                                                     .Current = p.Current, .Bytes = p.Bytes, .BytesTotal = p.BytesTotal})
                                             End Sub)
    End Function

    Private Shared Function StripMcPrefix(value As String, mc As String) As String
        If value.StartsWith(mc & "-", StringComparison.OrdinalIgnoreCase) Then Return value.Substring(mc.Length + 1)
        Return value
    End Function

    Private Shared Function SafeName(name As String, fallback As String) As String
        Dim text As String = If(name, "").Trim()
        For Each c As Char In IO.Path.GetInvalidFileNameChars()
            text = text.Replace(c, "-"c)
        Next
        text = text.Replace(" "c, "-"c).Trim("-"c)
        If text = "" Then text = fallback
        If text.Length > 64 Then text = text.Substring(0, 64)
        Return text
    End Function

    Private Shared Sub ExtractFolder(zip As ZipArchive, prefix As String, dest As String)
        For Each entry As ZipArchiveEntry In zip.Entries
            If Not entry.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim rel As String = entry.FullName.Substring(prefix.Length).Replace("/"c, "\"c)
            If rel = "" OrElse entry.FullName.EndsWith("/") Then Continue For
            Dim target As String = IO.Path.GetFullPath(IO.Path.Combine(dest, rel))
            If Not target.StartsWith(IO.Path.GetFullPath(dest) & IO.Path.DirectorySeparatorChar,
                                     StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim dir As String = IO.Path.GetDirectoryName(target)
            If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
            entry.ExtractToFile(target, True)
        Next
    End Sub

    Private Shared Async Function DownloadFileAsync(url As String, dest As String, token As CancellationToken,
                                                   Optional onBytes As Action(Of Long) = Nothing) As Task
        Dim dir As String = IO.Path.GetDirectoryName(dest)
        If Not String.IsNullOrEmpty(dir) AndAlso Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
        If File.Exists(dest) AndAlso New FileInfo(dest).Length > 0 Then Return
        ' 随机后缀：并发/重试同时写同一个目标时不再抢同一个 .part
        Dim tmp As String = dest & ".part-" & Guid.NewGuid().ToString("N").Substring(0, 8)
        Using res As HttpResponseMessage = Await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(False)
            res.EnsureSuccessStatusCode()
            Using input As IO.Stream = Await res.Content.ReadAsStreamAsync().ConfigureAwait(False)
                Using fs As New FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                    Dim buffer(65535) As Byte
                    Dim received As Long = 0
                    Dim lastReport As Long = 0
                    Dim sw As New System.Diagnostics.Stopwatch()
                    Do
                        Dim n As Integer = Await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(False)
                        If n <= 0 Then Exit Do
                        Await fs.WriteAsync(buffer, 0, n, token).ConfigureAwait(False)
                        received += n
                        If onBytes IsNot Nothing AndAlso sw.ElapsedMilliseconds - lastReport >= 300 Then
                            lastReport = sw.ElapsedMilliseconds
                            onBytes(received)
                        End If
                    Loop
                    If onBytes IsNot Nothing Then onBytes(received)
                End Using
            End Using
        End Using
        Try
            If File.Exists(dest) Then File.Delete(dest)
        Catch
        End Try
        File.Move(tmp, dest)
    End Function

    Private Shared Async Function DownloadOneAsync(job As PackFile, token As CancellationToken,
                                                   idx As Integer,
                                                   live As System.Collections.Concurrent.ConcurrentDictionary(Of Integer, Long)) As Task
        Dim attempt As Integer = 0
        Dim urls As New List(Of String)()
        If job.Url <> "" Then urls.Add(job.Url)
        If job.FallbackUrl <> "" AndAlso job.FallbackUrl <> job.Url Then urls.Add(job.FallbackUrl)
        For Each u As String In urls
            Try
                Dim key As Integer = idx
                Await DownloadFastAsync(u, job.Path, job.Size, token,
                                        Sub(n) live(key) = n).ConfigureAwait(False)
                Return
            Catch ex As OperationCanceledException
                If token.IsCancellationRequested Then Throw
                attempt += 1
                Logger.Warn("整合包文件下载超时（" & attempt.ToString() & "）：" & IO.Path.GetFileName(job.Path) & " · " & ex.Message)
                Continue For
            Catch ex As Exception
                attempt += 1
                Logger.Warn("整合包文件下载失败（" & attempt.ToString() & "）：" & IO.Path.GetFileName(job.Path) & " · " & ex.Message)
            End Try
        Next
        Throw New Exception("下载失败：" & IO.Path.GetFileName(job.Path))
    End Function

End Class
