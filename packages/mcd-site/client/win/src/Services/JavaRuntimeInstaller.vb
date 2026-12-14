' Java 运行时补全：先找系统里的，找不到就按版本 json 声明的组件下一份官方 JRE。
'
' 为什么必须做：客户端自带的只有一堆 jar，Java 是外部依赖。国内普通用户的机器
' 上经常一个 Java 都没有（或者只有一个老 1.8），点启动只会得到「没找到 Java 17」。
' 这里照官方启动器的做法，用 Mojang 的 java-runtime 清单按组件（jre-legacy /
' java-runtime-gamma / delta …）拉一份，装到 <数据目录>\java\runtime\<组件>\<平台>，
' 和官方的目录层级一致，游戏/日志里看到的路径也和正版启动器相同。
'
' 源：BMCLAPI 镜像优先（实测比 piston-data 快 4 倍），失败再回官方。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>某个 Minecraft 版本要求的 Java：主版本号 + 官方组件名。</summary>
Friend Class JavaRequirement
    Public Property Major As Integer = 8
    Public Property Component As String = ""
    ''' <summary>版本 json 自己声明的（True）还是按版本号猜的（False）。</summary>
    Public Property Declared As Boolean = False

    Public ReadOnly Property Text As String
        Get
            Dim name As String = Component
            If name = "" Then name = "java" & Major.ToString()
            Return "Java " & Major.ToString() & If(Component <> "", "（" & Component & "）", "")
        End Get
    End Property
End Class

Friend NotInheritable Class JavaRuntimeInstaller

    Private Const MirrorBase As String = "https://bmclapi2.bangbang93.com"
    Private Const MetaBase As String = "https://launchermeta.mojang.com"
    ''' <summary>java-runtime 清单的版本号（Mojang 换清单时改这里，和 PCL 保持一致）。</summary>
    Private Const RuntimeVersion As String = "2ec0cc96c44e5a76b9c8b7c39df7210883d12871"

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(60)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0")
    End Sub

    ' ---------------------------------------------------------------- 需求判定

    ''' <summary>从版本 json 读 javaVersion（整合包/加载器会沿 inheritsFrom 往上找）。</summary>
    Public Shared Function RequirementFor(versionId As String) As JavaRequirement
        Dim cur As String = versionId
        For hop As Integer = 0 To 3
            Dim p As String = IO.Path.Combine(JavaInstaller.VersionDir(cur), cur & ".json")
            If Not File.Exists(p) Then Exit For
            Try
                Dim o As Dictionary(Of String, Object) = Json.ParseObject(File.ReadAllText(p))
                Dim jv As Dictionary(Of String, Object) = Json.Child(o, "javaVersion")
                If jv.Count > 0 Then
                    Dim major As Integer = CInt(Json.Lng(jv, "majorVersion"))
                    If major > 0 Then
                        Dim req As New JavaRequirement()
                        req.Major = major
                        req.Component = Json.Str(jv, "component")
                        If req.Component = "" Then req.Component = ComponentForMajor(major)
                        req.Declared = True
                        Return req
                    End If
                End If
                Dim parent As String = Json.Str(o, "inheritsFrom")
                If parent = "" Then Exit For
                cur = parent
            Catch
                Exit For
            End Try
        Next
        Dim guess As New JavaRequirement()
        guess.Major = GuessMajor(versionId)
        guess.Component = ComponentForMajor(guess.Major)
        Return guess
    End Function

    ''' <summary>旧版本 json 没写 javaVersion 时按版本号猜（1.17 之前 8，1.18~1.20.4 用 17，再往后 21）。</summary>
    Public Shared Function GuessMajor(versionId As String) As Integer
        Try
            Dim parts As String() = versionId.Split("."c)
            If parts.Length >= 2 AndAlso parts(0) = "1" Then
                Dim minor As Integer = 0
                If Integer.TryParse(New String(parts(1).TakeWhile(Function(c) Char.IsDigit(c)).ToArray()), minor) Then
                    If minor >= 21 Then Return 21
                    If minor = 20 Then
                        ' 1.20.5 起要求 21
                        Dim rest As String = versionId.Substring(versionId.IndexOf("1.20", StringComparison.Ordinal) + 4)
                        Dim sub1 As Integer = 0
                        If rest.StartsWith(".") AndAlso Integer.TryParse(New String(rest.Substring(1).TakeWhile(Function(c) Char.IsDigit(c)).ToArray()), sub1) AndAlso sub1 >= 5 Then Return 21
                        Return 17
                    End If
                    If minor >= 18 Then Return 17
                    If minor = 17 Then Return 16
                    Return 8
                End If
            End If
        Catch
        End Try
        ' 26.x 这种新命名 / 快照：按 21 处理
        Return 21
    End Function

    Public Shared Function ComponentForMajor(major As Integer) As String
        If major <= 8 Then Return "jre-legacy"
        If major <= 16 Then Return "java-runtime-alpha"
        If major <= 17 Then Return "java-runtime-gamma"
        Return "java-runtime-delta"
    End Function

    ''' <summary>当前系统的平台键（官方清单用的命名）。</summary>
    Public Shared Function PlatformKey() As String
        Dim arch As String = ""
        Try
            arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")
        Catch
        End Try
        If String.Equals(arch, "ARM64", StringComparison.OrdinalIgnoreCase) Then Return "windows-arm64"
        If IntPtr.Size = 4 Then Return "windows-x86"
        Return "windows-x64"
    End Function

    ' ---------------------------------------------------------------- 已装运行时

    ''' <summary>客户端自己下过的运行时（javaw.exe 路径），没装返回空。</summary>
    Public Shared Function Bundled(component As String) As String
        If String.IsNullOrEmpty(component) Then Return ""
        Dim root As String = IO.Path.Combine(JavaInstaller.GameRoot(), "runtime", component)
        If Not Directory.Exists(root) Then Return ""
        ' 平台目录可能不止一个（换过机器/架构），优先当前平台
        Dim plat As String = PlatformKey()
        Dim candidates As New List(Of String)()
        candidates.Add(IO.Path.Combine(root, plat, "bin", "javaw.exe"))
        Try
            For Each subDir As String In Directory.GetDirectories(root)
                candidates.Add(IO.Path.Combine(subDir, "bin", "javaw.exe"))
            Next
        Catch
        End Try
        For Each f As String In candidates
            If File.Exists(f) Then Return f
        Next
        Return ""
    End Function

    ''' <summary>已经下过哪些组件（设置页展示用）。</summary>
    Public Shared Function Installed() As List(Of String)
        Dim list As New List(Of String)()
        Try
            Dim root As String = IO.Path.Combine(JavaInstaller.GameRoot(), "runtime")
            If Directory.Exists(root) Then
                For Each d As String In Directory.GetDirectories(root)
                    If Bundled(IO.Path.GetFileName(d)) <> "" Then list.Add(IO.Path.GetFileName(d))
                Next
            End If
        Catch
        End Try
        Return list
    End Function

    ' ---------------------------------------------------------------- 选 / 装

    ''' <summary>
    ''' 启动前挑一个 Java：系统里版本号正好对的 → 客户端自己下的 → 系统里更高的 → 现下。
    ''' </summary>
    Public Shared Async Function ResolveAsync(req As JavaRequirement,
                                              progress As IProgress(Of JavaProgress),
                                              token As CancellationToken) As Task(Of String)
        ' 0) 用户手动指定的优先：他既然选了，就按他的意思来（版本不够才换）
        Dim manual As JavaRuntime = JavaEnv.FromOverride()
        If manual IsNot Nothing Then
            If manual.Major >= req.Major Then Return manual.Path
            Logger.Warn("手动指定的 Java " & manual.Major.ToString() & " 低于这个版本要求的 " & req.Major.ToString() & "，改用其它 Java")
        End If

        Dim exact As JavaRuntime = JavaEnv.FindExact(req.Major)
        If exact IsNot Nothing Then Return exact.Path

        Dim bundled As String = Bundled(req.Component)
        If bundled <> "" Then Return bundled

        Dim higher As JavaRuntime = JavaEnv.FindAtLeast(req.Major)
        ' 老版本（1.16 及以前）对高版本 Java 很挑剔，1.12 用 Java 21 直接起不来；
        ' 这种情况宁可下一份对应的老运行时，也不要「凑合能用」。
        Dim tolerance As Integer = If(req.Major >= 17, 99, 1)
        If higher IsNot Nothing AndAlso (higher.Major - req.Major) <= tolerance Then
            Logger.Info("没有 Java " & req.Major.ToString() & "，先用系统里的 Java " & higher.Major.ToString())
            Return higher.Path
        End If

        Return Await EnsureAsync(req, progress, token).ConfigureAwait(False)
    End Function

    ''' <summary>下载并解出一份官方 JRE，返回 javaw.exe 路径。已存在则直接返回。</summary>
    Public Shared Async Function EnsureAsync(req As JavaRequirement,
                                             progress As IProgress(Of JavaProgress),
                                             token As CancellationToken) As Task(Of String)
        Dim have As String = Bundled(req.Component)
        If have <> "" Then Return have
        If req.Component = "" Then Throw New Exception("这个版本没声明 Java 组件，请装一个 Java " & req.Major.ToString())

        Dim platform As String = PlatformKey()
        Dim targetDir As String = IO.Path.Combine(JavaInstaller.GameRoot(), "runtime", req.Component, platform)
        Directory.CreateDirectory(targetDir)

        If progress IsNot Nothing Then
            progress.Report(New JavaProgress With {.Stage = "准备 Java " & req.Major.ToString() & " 运行时"})
        End If

        ' 1) 组件清单入口
        Dim allText As String = Await GetTextAsync(New String() {
            MirrorBase & "/v1/products/java-runtime/" & RuntimeVersion & "/all.json",
            MetaBase & "/v1/products/java-runtime/" & RuntimeVersion & "/all.json"}, token).ConfigureAwait(False)
        Dim all As Dictionary(Of String, Object) = Json.ParseObject(allText)
        Dim plat As Dictionary(Of String, Object) = Json.Child(all, platform)
        If plat.Count = 0 Then Throw New Exception("没有 " & platform & " 平台的 Java 运行时")
        Dim compEntry As Object = Nothing
        If plat.ContainsKey(req.Component) Then compEntry = plat(req.Component)
        Dim comps As List(Of Object) = Json.AsList(compEntry)
        If comps Is Nothing OrElse comps.Count = 0 Then Throw New Exception("清单里没有 " & req.Component)
        Dim entry As Dictionary(Of String, Object) = TryCast(comps(0), Dictionary(Of String, Object))
        Dim manifest As Dictionary(Of String, Object) = Json.Child(entry, "manifest")
        Dim sha As String = Json.Str(manifest, "sha1")
        Dim manifestUrl As String = Json.Str(manifest, "url")
        If manifestUrl = "" Then Throw New Exception("清单缺少 manifest 地址")

        ' 2) 组件清单（镜像按 sha1 走 /v1/packages/…）
        Dim mText As String = ""
        Try
            If sha <> "" Then
                mText = Await GetTextAsync({MirrorBase & "/v1/packages/" & sha & "/manifest.json"}, token).ConfigureAwait(False)
            End If
        Catch
        End Try
        If mText = "" Then
            mText = Await GetTextAsync({manifestUrl}, token).ConfigureAwait(False)
        End If
        Dim comp As Dictionary(Of String, Object) = Json.ParseObject(mText)
        Dim files As Dictionary(Of String, Object) = Json.Child(comp, "files")
        If files.Count = 0 Then Throw New Exception("运行时清单为空")

        ' 3) 收集要下的文件
        Dim jobs As New List(Of RuntimeFile)()
        Dim totalBytes As Long = 0
        For Each kv As KeyValuePair(Of String, Object) In files
            Dim rel As String = kv.Key.Replace("/"c, IO.Path.DirectorySeparatorChar)
            Dim fd As Dictionary(Of String, Object) = TryCast(kv.Value, Dictionary(Of String, Object))
            If fd Is Nothing Then Continue For
            If Json.Str(fd, "type") <> "file" Then Continue For
            Dim raw As Dictionary(Of String, Object) = Json.Child(Json.Child(fd, "downloads"), "raw")
            If raw.Count = 0 Then Continue For
            Dim j As New RuntimeFile()
            j.Path = IO.Path.Combine(targetDir, rel)
            j.Url = Mirror(Json.Str(raw, "url"))
            j.Sha1 = Json.Str(raw, "sha1")
            j.Size = Json.Lng(raw, "size")
            jobs.Add(j)
            totalBytes += Math.Max(0, j.Size)
        Next

        ' 4) 并发下载（跳过已下好且大小一致的）
        Dim todo As New List(Of RuntimeFile)()
        For Each j As RuntimeFile In jobs
            If Not (File.Exists(j.Path) AndAlso j.Size > 0 AndAlso New FileInfo(j.Path).Length = j.Size) Then todo.Add(j)
        Next
        Dim done As Integer = 0
        Dim bytes As Long = 0
        Dim cursor As Integer = -1
        Dim threads As Integer = Math.Max(1, Math.Min(32, AppConfig.Current.DownloadThreads))
        Dim workers As New List(Of Task)()
        For w As Integer = 0 To Math.Max(0, threads - 1)
            workers.Add(Task.Run(Async Function()
                                     Do
                                         Dim idx As Integer = Threading.Interlocked.Increment(cursor)
                                         If idx >= todo.Count Then Exit Do
                                         Dim j As RuntimeFile = todo(idx)
                                         Await DownloadOneAsync(j, token).ConfigureAwait(False)
                                         Dim d As Integer = Threading.Interlocked.Increment(done)
                                         Dim b As Long = Threading.Interlocked.Add(bytes, Math.Max(0, j.Size))
                                         If progress IsNot Nothing Then
                                             progress.Report(New JavaProgress With {
                                                 .Stage = "下载 Java " & req.Major.ToString() & " 运行时",
                                                 .Done = d, .Total = todo.Count,
                                                 .Current = IO.Path.GetFileName(j.Path),
                                                 .Bytes = b, .BytesTotal = totalBytes})
                                         End If
                                     Loop
                                 End Function))
        Next
        Await Task.WhenAll(workers).ConfigureAwait(False)
        token.ThrowIfCancellationRequested()

        Dim javaw As String = IO.Path.Combine(targetDir, "bin", "javaw.exe")
        If Not File.Exists(javaw) Then Throw New Exception("Java 运行时解压不完整（缺 bin\javaw.exe），请重试")
        Try
            File.WriteAllText(IO.Path.Combine(targetDir, "mcdownload-runtime.json"),
                              "{""component"":""" & req.Component & """,""major"":" & req.Major.ToString() &
                              ",""platform"":""" & platform & """,""installedAt"":""" &
                              DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & """}",
                              New Text.UTF8Encoding(False))
        Catch
        End Try
        Logger.Info("Java 运行时已装好：" & javaw)
        Return javaw
    End Function

    ' ---------------------------------------------------------------- 内部

    Private Class RuntimeFile
        Public Property Path As String = ""
        Public Property Url As String = ""
        Public Property Sha1 As String = ""
        Public Property Size As Long = 0
    End Class

    ''' <summary>piston-data.mojang.com 换到 BMCLAPI 镜像。</summary>
    Private Shared Function Mirror(url As String) As String
        If String.IsNullOrEmpty(url) Then Return url
        If url.StartsWith("https://piston-data.mojang.com", StringComparison.OrdinalIgnoreCase) Then
            Return MirrorBase & url.Substring("https://piston-data.mojang.com".Length)
        End If
        If url.StartsWith("https://launchermeta.mojang.com", StringComparison.OrdinalIgnoreCase) Then
            Return MirrorBase & url.Substring("https://launchermeta.mojang.com".Length)
        End If
        Return url
    End Function

    ''' <summary>按顺序试多个地址，第一个成功的返回文本。</summary>
    Private Shared Async Function GetTextAsync(urls As String(), token As CancellationToken) As Task(Of String)
        Dim last As Exception = Nothing
        For Each u As String In urls
            Try
                Using res As HttpResponseMessage = Await Http.GetAsync(u, token).ConfigureAwait(False)
                    res.EnsureSuccessStatusCode()
                    Return Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                End Using
            Catch ex As OperationCanceledException
                If token.IsCancellationRequested Then Throw
                last = ex
            Catch ex As Exception
                last = ex
            End Try
        Next
        Throw New Exception("下载 Java 运行时清单失败：" & If(last Is Nothing, "无可用地址", last.Message))
    End Function

    Private Shared Async Function DownloadOneAsync(j As RuntimeFile, token As CancellationToken) As Task
        Dim dir As String = IO.Path.GetDirectoryName(j.Path)
        If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
        Dim tmp As String = j.Path & ".part-" & Guid.NewGuid().ToString("N").Substring(0, 8)
        Try
            Dim ok As Boolean = False
            Dim lastErr As Exception = Nothing
            For attempt As Integer = 1 To 2
                Dim failed As Boolean = False
                Try
                    Using res As HttpResponseMessage = Await Http.GetAsync(j.Url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(False)
                        res.EnsureSuccessStatusCode()
                        Using fs As New FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                            Await res.Content.CopyToAsync(fs).ConfigureAwait(False)
                        End Using
                    End Using
                    ok = True
                Catch ex As OperationCanceledException
                    If token.IsCancellationRequested Then Throw
                    lastErr = ex
                    failed = True
                Catch ex As Exception
                    lastErr = ex
                    failed = True
                    ' 镜像抽风时直接回官方源再试一次
                    If attempt = 1 AndAlso j.Url.Contains("bangbang93") Then
                        j.Url = j.Url.Replace(MirrorBase, "https://piston-data.mojang.com")
                    End If
                End Try
                If ok Then Exit For
                If failed Then Await Task.Delay(350, token).ConfigureAwait(False)
            Next
            If Not ok Then Throw New Exception("下载失败：" & If(lastErr Is Nothing, "未知错误", lastErr.Message))
            Try
                If File.Exists(j.Path) Then File.Delete(j.Path)
            Catch
            End Try
            File.Move(tmp, j.Path)
        Finally
            Try
                If File.Exists(tmp) Then File.Delete(tmp)
            Catch
            End Try
        End Try
    End Function
End Class
