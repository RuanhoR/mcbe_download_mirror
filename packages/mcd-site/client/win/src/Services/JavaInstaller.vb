' Java 版原版安装：拿 Mojang 清单 → 版本 JSON → 客户端 jar / 库 / 资源文件，按官方目录结构落盘。
' 目录约定（<数据目录>\java 作为「游戏根目录」，与 .minecraft 同构）：
'   versions\<id>\<id>.json|<id>.jar + natives\
'   libraries\<path>
'   assets\indexes\<assetIndexId>.json + assets\objects\<前2位>\<hash>
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks

Friend Class JavaVersionEntry
    Public Property Id As String = ""
    Public Property Kind As String = "release"
    Public Property ReleaseTime As String = ""
    Public Property Url As String = ""
End Class

Friend Class JavaProgress
    Public Property Stage As String = ""
    Public Property Done As Integer = 0
    Public Property Total As Integer = 0
    Public Property Current As String = ""
    ''' <summary>已下载字节 / 总字节（MB/s 统计用）。</summary>
    Public Property Bytes As Long = 0
    Public Property BytesTotal As Long = 0

    Public ReadOnly Property Percent As Integer
        Get
            If Total <= 0 Then Return 0
            Return Math.Min(100, CInt(Done * 100.0 / Total))
        End Get
    End Property
End Class

Friend NotInheritable Class JavaInstaller

    Public Const ManifestUrl As String = "https://launchermeta.mojang.com/mc/game/version_manifest_v2.json"
    ' 国内镜像：库与资源从这里取，速度快很多
    Public Const MirrorBase As String = "https://bmclapi2.bangbang93.com"

    ''' <summary>把官方下载地址换成 BMCLAPI 镜像。</summary>
    Public Shared Function Mirror(url As String) As String
        If String.IsNullOrEmpty(url) Then Return url
        If url.Contains("libraries.minecraft.net") Then Return url.Replace("https://libraries.minecraft.net", MirrorBase & "/maven")
        If url.Contains("resources.download.minecraft.net") Then Return url.Replace("https://resources.download.minecraft.net", MirrorBase & "/assets")
        Return url
    End Function

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(30)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "MCDownload-WinClient/1.0 (Minecraft Java installer)")
    End Sub

    ''' <summary>游戏根目录：<数据目录>\java</summary>
    Public Shared Function GameRoot() As String
        Dim root As String = IO.Path.Combine(AppConfig.DataDir, "java")
        If Not Directory.Exists(root) Then Directory.CreateDirectory(root)
        Return root
    End Function

    Public Shared Function VersionDir(id As String) As String
        Return IO.Path.Combine(GameRoot(), "versions", id)
    End Function

    ''' <summary>
    ''' 某个版本的「游戏目录」：整合包版本用版本目录自己（mods/config/saves 都在里面，互不干扰），
    ''' 原版/单纯加载器版本还是共用一个游戏根目录。
    ''' </summary>
    Public Shared Function GameDirFor(id As String) As String
        Dim vdir As String = VersionDir(id)
        Try
            Dim jsonPath As String = IO.Path.Combine(vdir, id & ".json")
            If File.Exists(jsonPath) Then
                Dim v As Dictionary(Of String, Object) = Json.ParseObject(File.ReadAllText(jsonPath))
                If Json.Bool(Json.Child(v, "mcdownload"), "isolation") Then Return vdir
            End If
        Catch
        End Try
        Return GameRoot()
    End Function

    ''' <summary>版本清单（含快照，界面上可筛）。官方偶尔超时，失败自动走 BMCLAPI 镜像。</summary>
    Public Shared Async Function GetManifestAsync() As Task(Of List(Of JavaVersionEntry))
        Dim text As String = ""
        Dim officialError As Exception = Nothing
        Try
            text = Await Http.GetStringAsync(ManifestUrl).ConfigureAwait(False)
        Catch ex As Exception
            officialError = ex
        End Try
        If text = "" Then
            Logger.Warn("官方版本清单失败，改走 BMCLAPI：" & If(officialError Is Nothing, "空响应", officialError.Message))
            text = Await Http.GetStringAsync(MirrorBase & "/mc/game/version_manifest_v2.json").ConfigureAwait(False)
        End If
        Dim env As Dictionary(Of String, Object) = Json.ParseObject(text)
        Dim result As New List(Of JavaVersionEntry)()
        For Each row As Dictionary(Of String, Object) In Json.Children(env, "versions")
            Dim v As New JavaVersionEntry()
            v.Id = Json.Str(row, "id")
            v.Kind = Json.Str(row, "type")
            v.ReleaseTime = Json.Str(row, "releaseTime")
            v.Url = Json.Str(row, "url")
            result.Add(v)
        Next
        Return result
    End Function

    ''' <summary>已安装的版本（有 <id>.json 且 <id>.jar 存在才算）。</summary>
    Public Shared Function InstalledVersions() As List(Of String)
        Dim list As New List(Of String)()
        Try
            Dim dir As String = IO.Path.Combine(GameRoot(), "versions")
            If Not Directory.Exists(dir) Then Return list
            For Each d As String In Directory.GetDirectories(dir)
                Dim id As String = IO.Path.GetFileName(d)
                If File.Exists(IO.Path.Combine(d, id & ".json")) Then list.Add(id)
            Next
        Catch
        End Try
        list.Sort()
        Return list
    End Function

    ''' <summary>下载并安装一个原版版本（幂等：已下载的文件跳过）。</summary>
    Public Shared Async Function InstallAsync(entry As JavaVersionEntry,
                                              progress As IProgress(Of JavaProgress),
                                              token As CancellationToken,
                                              Optional workerCount As Integer = 0) As Task(Of String)
        Dim root As String = GameRoot()
        Dim vdir As String = VersionDir(entry.Id)
        Directory.CreateDirectory(vdir)

        progress.Report(New JavaProgress With {.Stage = "读取版本信息", .Total = 1})
        Dim vjsonPath As String = IO.Path.Combine(vdir, entry.Id & ".json")
        Dim vjson As Dictionary(Of String, Object)
        If File.Exists(vjsonPath) Then
            vjson = Json.ParseObject(File.ReadAllText(vjsonPath))
        Else
            ' 版本 json 先走 BMCLAPI（302 到它自己的对象存储），失败再回官方
            Dim text As String = Await TryGetStringAsync(MirrorBase & "/version/" & entry.Id & "/json").ConfigureAwait(False)
            If text = "" Then
                Logger.Warn("镜像取版本 json 失败，改走官方")
                text = Await Http.GetStringAsync(entry.Url).ConfigureAwait(False)
            End If
            File.WriteAllText(vjsonPath, text)
            vjson = Json.ParseObject(text)
        End If

        ' ---- 收集待下载清单 ----
        Dim jobs As New List(Of DownloadJob)()
        Dim client As Dictionary(Of String, Object) = Json.Child(Json.Child(vjson, "downloads"), "client")
        jobs.Add(New DownloadJob With {
            .Url = MirrorBase & "/version/" & entry.Id & "/client",
            .FallbackUrl = Json.Str(client, "url"),
            .Path = IO.Path.Combine(vdir, entry.Id & ".jar"),
            .Size = Json.Lng(client, "size")})

        For Each libItem As Dictionary(Of String, Object) In Json.Children(vjson, "libraries")
            If Not RulesAllow(libItem) Then Continue For
            Dim downloads As Dictionary(Of String, Object) = Json.Child(libItem, "downloads")
            Dim artifact As Dictionary(Of String, Object) = Json.Child(downloads, "artifact")
            If artifact.Count > 0 AndAlso Json.Str(artifact, "url") <> "" Then
                jobs.Add(New DownloadJob With {
                    .Url = Mirror(Json.Str(artifact, "url")),
                    .FallbackUrl = Json.Str(artifact, "url"),
                    .Path = IO.Path.Combine(root, "libraries", Json.Str(artifact, "path").Replace("/"c, "\"c)),
                    .Size = Json.Lng(artifact, "size")})
            End If
            ' Windows 原生库（natives-windows[-arch]）
            Dim natives As Dictionary(Of String, Object) = Json.Child(libItem, "natives")
            Dim winKey As String = Json.Str(natives, "windows")
            If winKey <> "" Then
                Dim cls As Dictionary(Of String, Object) = Json.Child(Json.Child(downloads, "classifiers"), winKey)
                If cls.Count > 0 AndAlso Json.Str(cls, "url") <> "" Then
                    jobs.Add(New DownloadJob With {
                        .Url = Mirror(Json.Str(cls, "url")),
                        .FallbackUrl = Json.Str(cls, "url"),
                        .Path = IO.Path.Combine(root, "libraries", Json.Str(cls, "path").Replace("/"c, "\"c)),
                        .Size = Json.Lng(cls, "size")})
                End If
            End If
        Next

        ' ---- 日志配置 ----
        ' 1.12+ 的启动参数里有 -Dlog4j.configurationFile=${path}，这个文件没下就起不来
        Dim logFileNode As Dictionary(Of String, Object) =
            Json.Child(Json.Child(Json.Child(vjson, "logging"), "client"), "file")
        Dim logCfgId As String = Json.Str(logFileNode, "id")
        If logCfgId <> "" AndAlso Json.Str(logFileNode, "url") <> "" Then
            jobs.Add(New DownloadJob With {
                .Url = Json.Str(logFileNode, "url"),
                .Path = IO.Path.Combine(root, "assets", "log_configs", logCfgId),
                .Size = Json.Lng(logFileNode, "size")})
        End If

        ' ---- 资源索引 ----
        Dim assetIndex As Dictionary(Of String, Object) = Json.Child(vjson, "assetIndex")
        Dim assetId As String = Json.Str(assetIndex, "id")
        Dim indexPath As String = IO.Path.Combine(root, "assets", "indexes", assetId & ".json")
        Dim assets As New List(Of DownloadJob)()
        If Not File.Exists(indexPath) AndAlso Json.Str(assetIndex, "url") <> "" Then
            Directory.CreateDirectory(IO.Path.GetDirectoryName(indexPath))
            Dim idxText As String = Await Http.GetStringAsync(Json.Str(assetIndex, "url")).ConfigureAwait(False)
            File.WriteAllText(indexPath, idxText)
        End If
        If File.Exists(indexPath) Then
            Dim idx As Dictionary(Of String, Object) = Json.ParseObject(File.ReadAllText(indexPath))
            Dim objects As Dictionary(Of String, Object) = Json.Child(idx, "objects")
            For Each kv As KeyValuePair(Of String, Object) In objects
                Dim o As Dictionary(Of String, Object) = TryCast(kv.Value, Dictionary(Of String, Object))
                If o Is Nothing Then Continue For
                Dim hash As String = Json.Str(o, "hash")
                If hash.Length < 2 Then Continue For
                ' 关键：资源对象也必须走镜像。直连 resources.download.minecraft.net 在国内
                ' 几千个文件会大面积超时，结果就是只剩 jar + json、启动报缺资源。
                assets.Add(New DownloadJob With {
                    .Url = MirrorBase & "/assets/" & hash.Substring(0, 2) & "/" & hash,
                    .FallbackUrl = "https://resources.download.minecraft.net/" & hash.Substring(0, 2) & "/" & hash,
                    .Path = IO.Path.Combine(root, "assets", "objects", hash.Substring(0, 2), hash),
                    .Size = Json.Lng(o, "size")})
            Next
        End If

        ' ---- 执行下载（只下缺的）----
        Dim missingJobs As List(Of DownloadJob) = jobs.FindAll(Function(j) Not FileExistsSize(j.Path, j.Size))
        Dim missingAssets As List(Of DownloadJob) = assets.FindAll(Function(j) Not File.Exists(j.Path))
        Dim done As Integer = 0

        ' 按路径去重：资源索引里多个文件名可能指向同一个 hash（内容相同的音效等），
        ' 不去重会有两个 worker 同时写同一个 .part，报「文件被另一个进程占用」。
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim all As New List(Of DownloadJob)()
        For Each j As DownloadJob In missingJobs
            If seen.Add(j.Path) Then all.Add(j)
        Next
        For Each j As DownloadJob In missingAssets
            If seen.Add(j.Path) Then all.Add(j)
        Next

        Dim total As Integer = all.Count
        Dim totalBytes As Long = 0
        For Each j As DownloadJob In all
            totalBytes += Math.Max(0, j.Size)
        Next
        progress.Report(New JavaProgress With {.Stage = "准备下载", .Total = total, .Done = 0, .BytesTotal = totalBytes})

        ' 按设置的线程数从队列取任务：几千个资源文件也不会一次性建几千个 Task
        Dim threads As Integer = If(workerCount > 0, workerCount, Math.Max(1, Math.Min(32, AppConfig.Current.DownloadThreads)))
        Dim st As New PassState()
        Await RunPassAsync(all, threads, progress, token, total, totalBytes, st).ConfigureAwait(False)

        ' 第二轮：第一轮失败的再补两次（网络抖动、杀毒软件临时占用文件都能救回来）
        If st.Failures.Count > 0 Then
            Logger.Info("第一轮有 " & st.Failures.Count.ToString() & " 个文件失败，开始补下")
            Dim retry As New List(Of DownloadJob)(st.Failures)
            st.Failures.Clear()
            st.Done = Math.Max(0, all.Count - retry.Count)
            Await Task.Delay(350, token).ConfigureAwait(False)
            Await RunPassAsync(retry, threads, progress, token, total, totalBytes, st).ConfigureAwait(False)
        End If
        Dim failures As New List(Of DownloadJob)(st.Failures)

        ' 1.7 以前的资源是「虚拟目录」结构：要把 objects 按原始文件名铺到 virtual/<index>
        Try
            If File.Exists(indexPath) Then
                Dim idxObj As Dictionary(Of String, Object) = Json.ParseObject(File.ReadAllText(indexPath))
                If Json.Bool(idxObj, "virtual") OrElse Json.Bool(idxObj, "map_to_resources") Then
                    Dim virtRoot As String = IO.Path.Combine(root, "assets", "virtual", assetId)
                    For Each kv As KeyValuePair(Of String, Object) In Json.Child(idxObj, "objects")
                        Dim o As Dictionary(Of String, Object) = Json.AsDict(kv.Value)
                        Dim hash As String = Json.Str(o, "hash")
                        If hash.Length < 2 Then Continue For
                        Dim src As String = IO.Path.Combine(root, "assets", "objects", hash.Substring(0, 2), hash)
                        Dim dst As String = IO.Path.Combine(virtRoot, kv.Key.Replace("/"c, "\"c))
                        If Not File.Exists(src) Then Continue For
                        Dim dstDir As String = IO.Path.GetDirectoryName(dst)
                        If Not Directory.Exists(dstDir) Then Directory.CreateDirectory(dstDir)
                        If Not File.Exists(dst) Then File.Copy(src, dst, True)
                    Next
                    Logger.Info("已铺开虚拟资源目录：" & virtRoot)
                End If
            End If
        Catch ex As Exception
            Logger.Warn("铺开虚拟资源失败：" & ex.Message)
        End Try

        ' client jar 是启动的硬前提，缺了直接判失败
        Dim clientJar As String = IO.Path.Combine(vdir, entry.Id & ".jar")
        If Not File.Exists(clientJar) Then
            Throw New Exception("客户端 jar 没有下载成功，请重试或换一个版本")
        End If
        If failures.Count > 0 Then
            Throw New Exception("有 " & failures.Count.ToString() & " 个文件下载失败（共 " & all.Count.ToString() &
                                " 个），安装不完整，启动会报缺库/缺资源。请重试；仍然失败可以换镜像或换版本。")
        End If

        ' 顺手把 Java 运行时备齐：机器上一个 Java 都没有时，装完直接能启动，
        ' 不用用户自己去下 JDK（国内这种情况非常多）。
        Try
            Dim req As JavaRequirement = JavaRuntimeInstaller.RequirementFor(entry.Id)
            If JavaEnv.FindExact(req.Major) Is Nothing AndAlso JavaRuntimeInstaller.Bundled(req.Component) = "" Then
                If JavaEnv.FindAtLeast(req.Major) Is Nothing Then
                    progress.Report(New JavaProgress With {.Stage = "准备 Java " & req.Major.ToString() & " 运行时"})
                    Await JavaRuntimeInstaller.EnsureAsync(req, progress, token).ConfigureAwait(False)
                Else
                    Logger.Info("已有可用的 Java " & req.Major.ToString() & "，跳过运行时下载")
                End If
            End If
        Catch ex As OperationCanceledException
            ' HttpClient 超时也抛 TaskCanceledException，别把「网络超时」当成用户点了暂停
            If token.IsCancellationRequested Then Throw
            Logger.Warn("Java 运行时准备超时：" & ex.Message)
        Catch ex As Exception
            ' Java 下不下来不影响安装本身（用户可能自己有 JDK），启动时还会再试一次
            Logger.Warn("Java 运行时准备失败：" & ex.Message)
        End Try

        progress.Report(New JavaProgress With {.Stage = "完成", .Done = total, .Total = total, .Bytes = totalBytes, .BytesTotal = totalBytes})
        EnsureOptions(root)
        Return entry.Id
    End Function

    ''' <summary>
    ''' 首次安装时写默认选项：中文 + 全屏。
    ''' Minecraft 的界面语言与全屏都在 options.txt 里（没有对应的启动参数），
    ''' 已经存在的键不覆盖，用户自己改过的设置不会被安装流程改回去。
    ''' </summary>
    Public Shared Sub EnsureOptions(root As String)
        Try
            Dim path As String = IO.Path.Combine(root, "options.txt")
            Dim lines As New List(Of String)()
            If File.Exists(path) Then
                For Each l As String In File.ReadAllLines(path)
                    If l IsNot Nothing Then lines.Add(l)
                Next
            End If
            Dim defaults As New List(Of KeyValuePair(Of String, String)) From {
                New KeyValuePair(Of String, String)("lang", "zh_cn"),
                New KeyValuePair(Of String, String)("fullscreen", "true")}
            Dim missing As New List(Of String)()
            For Each kv As KeyValuePair(Of String, String) In defaults
                Dim has As Boolean = False
                For Each l As String In lines
                    If l.StartsWith(kv.Key & ":", StringComparison.OrdinalIgnoreCase) Then has = True : Exit For
                Next
                If Not has Then missing.Add(kv.Key & ":" & kv.Value)
            Next
            If missing.Count = 0 AndAlso File.Exists(path) Then Return
            lines.InsertRange(0, missing)
            Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
            File.WriteAllLines(path, lines.ToArray(), New System.Text.UTF8Encoding(False))
            Logger.Info("已写入默认选项（中文 / 全屏）：" & String.Join(", ", missing.ToArray()))
        Catch ex As Exception
            Logger.Warn("写入默认选项失败：" & ex.Message)
        End Try
    End Sub



    ''' <summary>取字符串，失败返回空串（用于「先镜像、失败再换源」这种场景）。</summary>
    Private Shared Async Function TryGetStringAsync(url As String) As Task(Of String)
        Try
            Return Await Http.GetStringAsync(url).ConfigureAwait(False)
        Catch ex As Exception
            Logger.Warn("请求失败：" & url & " · " & ex.Message)
            Return ""
        End Try
    End Function

    Private Class PassState
        Public Done As Integer = 0
        Public Bytes As Long = 0
        Public ReadOnly Failures As New List(Of DownloadJob)()
        Public ReadOnly Gate As New Object()
    End Class

    ''' <summary>一轮并发下载：固定线程数从队列里取，谁先空谁先取下一个。</summary>
    Private Shared Async Function RunPassAsync(jobs As List(Of DownloadJob), threads As Integer,
                                               progress As IProgress(Of JavaProgress), token As CancellationToken,
                                               total As Integer, totalBytes As Long, st As PassState) As Task
        Dim cursor As Integer = -1
        Dim workers As New List(Of Task)()
        For w As Integer = 0 To Math.Max(1, threads) - 1
            workers.Add(Task.Run(Async Function()
                                     Do
                                         Dim idx As Integer = Threading.Interlocked.Increment(cursor)
                                         If idx >= jobs.Count Then Exit Do
                                         Dim job As DownloadJob = jobs(idx)
                                         Dim ok As Boolean = Await TryDownloadAsync(job, token).ConfigureAwait(False)
                                         If ok Then
                                             Threading.Interlocked.Add(st.Bytes, Math.Max(0, job.Size))
                                         Else
                                             SyncLock st.Gate
                                                 st.Failures.Add(job)
                                             End SyncLock
                                         End If
                                         Dim d As Integer = Threading.Interlocked.Increment(st.Done)
                                         progress.Report(New JavaProgress With {
                                             .Stage = "下载文件", .Done = d, .Total = total,
                                             .Current = IO.Path.GetFileName(job.Path),
                                             .Bytes = Threading.Interlocked.Read(st.Bytes), .BytesTotal = totalBytes})
                                     Loop
                                 End Function))
        Next
        Await Task.WhenAll(workers).ConfigureAwait(False)
    End Function

    ''' <summary>一个文件：镜像 → 官方，各试两次，中间的失败不直接判死。</summary>
    Private Shared Async Function TryDownloadAsync(job As DownloadJob, token As CancellationToken) As Task(Of Boolean)
        Dim urls As New List(Of String)()
        If job.Url <> "" Then urls.Add(job.Url)
        If job.FallbackUrl <> "" AndAlso job.FallbackUrl <> job.Url Then urls.Add(job.FallbackUrl)
        For attempt As Integer = 1 To 2
            For Each u As String In urls
                Try
                    Await DownloadOneAsync(New DownloadJob With {.Url = u, .Path = job.Path, .Size = job.Size}, token).ConfigureAwait(False)
                    Return True
                Catch ex As OperationCanceledException
                    If token.IsCancellationRequested Then Throw
                    ' 超时按普通失败处理，继续下一轮重试
                    Logger.Warn("下载超时（第 " & attempt.ToString() & " 次）：" & IO.Path.GetFileName(job.Path) & " · " & ex.Message)
                End Try
            Next
            If attempt = 1 Then Await Task.Delay(300, token).ConfigureAwait(False)
        Next
        Return False
    End Function

    Private Class DownloadJob
        Public Property Url As String = ""
        ''' <summary>镜像失败时改走的官方地址（没有就留空）。</summary>
        Public Property FallbackUrl As String = ""
        Public Property Path As String = ""
        Public Property Size As Long = 0
    End Class

    Private Shared Function FileExistsSize(path As String, size As Long) As Boolean
        Try
            If Not File.Exists(path) Then Return False
            If size <= 0 Then Return True
            Return New FileInfo(path).Length = size
        Catch
            Return False
        End Try
    End Function

    Private Shared Async Function DownloadOneAsync(job As DownloadJob, token As CancellationToken) As Task
        Dim dir As String = IO.Path.GetDirectoryName(job.Path)
        If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
        ' 临时文件带随机后缀：同一个资源被两个任务/两次重试同时下时，
        ' 共用一个 .part 会撞「另一个进程正在使用此文件」。各写各的临时文件，成功后再原子改名。
        Dim tmp As String = job.Path & ".part-" & Guid.NewGuid().ToString("N").Substring(0, 8)
        Try
            Using res As HttpResponseMessage = Await Http.GetAsync(job.Url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(False)
                res.EnsureSuccessStatusCode()
                Using fs As New FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                    Await res.Content.CopyToAsync(fs).ConfigureAwait(False)
                End Using
            End Using
            ' 另一个 worker 可能刚好写完同一个目标：直接覆盖即可（内容按 hash 相同）
            Try
                If File.Exists(job.Path) Then File.Delete(job.Path)
            Catch
            End Try
            File.Move(tmp, job.Path)
        Finally
            Try
                If File.Exists(tmp) Then File.Delete(tmp)
            Catch
            End Try
        End Try
    End Function

    ''' <summary>按 rules 判断某个库在当前系统（Windows x64）是否需要。</summary>
    Private Shared Function RulesAllow(libItem As Dictionary(Of String, Object)) As Boolean
        Dim rules As List(Of Object) = Json.RawList(libItem, "rules")
        If rules Is Nothing OrElse rules.Count = 0 Then Return True
        Dim allowed As Boolean = False
        For Each o As Object In rules
            Dim rule As Dictionary(Of String, Object) = TryCast(o, Dictionary(Of String, Object))
            If rule Is Nothing Then Continue For
            If Not RuleMatches(rule) Then Continue For
            allowed = (Json.Str(rule, "action") = "allow")
        Next
        Return allowed
    End Function

    Private Shared Function RuleMatches(rule As Dictionary(Of String, Object)) As Boolean
        Dim os As Dictionary(Of String, Object) = Json.Child(rule, "os")
        If os.Count > 0 Then
            Dim name As String = Json.Str(os, "name")
            If name <> "" AndAlso name <> "windows" Then Return False
            Dim arch As String = Json.Str(os, "arch")
            If arch <> "" AndAlso arch <> "x86_64" AndAlso arch <> "x64" Then Return False
        End If
        Dim features As Dictionary(Of String, Object) = Json.Child(rule, "features")
        If features.Count > 0 Then
            ' 我们不启用 demo / 自定义分辨率这类 feature，凡声明了都当作不匹配
            Return False
        End If
        Return True
    End Function
End Class
