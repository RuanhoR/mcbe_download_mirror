' Java 版启动：拼 classpath、解压 natives、按官方参数模板拼命令行并拉起进程（离线账号）。
' 只依赖版本 JSON 里的 arguments / minecraftArguments，不额外猜参数。
Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Friend Class JavaLaunchResult
    Public Property Success As Boolean = False
    Public Property Message As String = ""
    Public Property CommandLine As String = ""
    Public Property ProcessId As Integer = 0
End Class

Friend NotInheritable Class JavaLauncher

    Public Const NoJavaMessage As String = "这台机器上没找到合适的 Java，自动下载也没成功；可以到「Java 版 · 设置」里手动指定，或装一个 Adoptium JDK 17/21"

    ''' <summary>
    ''' 启动前先把 Java 备齐：系统里有正好的就用，没有就按版本要求的组件下载一份官方 JRE。
    ''' 阻塞版（后台线程/非 UI 调用用）；界面请用 LaunchAsync。
    ''' </summary>
    Public Shared Function Launch(versionId As String, playerName As String) As JavaLaunchResult
        Return LaunchAsync(versionId, playerName, Nothing).GetAwaiter().GetResult()
    End Function

    Public Shared Async Function LaunchAsync(versionId As String, playerName As String,
                                             Optional progress As IProgress(Of JavaProgress) = Nothing) As Task(Of JavaLaunchResult)
        Dim check As New JavaLaunchResult()
        Dim acct As JavaAccount = MinecraftAuth.Current
        If acct.IsMicrosoft AndAlso acct.Expired Then
            check.Message = "微软账号登录已过期，请到「Java 版 · 设置」重新登录（或点「离线」用离线名启动）"
            Return check
        End If
        If Not File.Exists(IO.Path.Combine(JavaInstaller.VersionDir(versionId), versionId & ".json")) Then
            check.Message = "版本 " & versionId & " 还没安装"
            Return check
        End If

        Dim req As JavaRequirement = JavaRuntimeInstaller.RequirementFor(versionId)
        Dim javaPath As String = ""
        Try
            javaPath = Await JavaRuntimeInstaller.ResolveAsync(req, progress, CancellationToken.None).ConfigureAwait(False)
        Catch ex As OperationCanceledException
            check.Message = "已取消准备 Java " & req.Major.ToString()
            Return check
        Catch ex As Exception
            check.Message = "缺少 Java " & req.Major.ToString() & "，自动下载失败：" & ex.Message & "。" & NoJavaMessage
            Return check
        End Try
        Dim res As JavaLaunchResult = LaunchCore(versionId, playerName, javaPath)
        If res.Success Then res.Message = "Java " & req.Major.ToString() & " · " & res.Message
        Return res
    End Function

    ''' <summary>Java 已经备好后的真正启动（拼参数、解 natives、拉进程）。</summary>
    Private Shared Function LaunchCore(versionId As String, playerName As String, javaPath As String) As JavaLaunchResult
        Dim r As New JavaLaunchResult()
        Try
            Dim acct As JavaAccount = MinecraftAuth.Current
            Dim root As String = JavaInstaller.GameRoot()
            Dim vdir As String = JavaInstaller.VersionDir(versionId)
            Dim vjson As Dictionary(Of String, Object) = ResolveVersion(versionId)
            Dim jarId As String = RootJarId(versionId)

            ' natives 解压
            Dim nativesDir As String = IO.Path.Combine(vdir, "natives")
            Directory.CreateDirectory(nativesDir)
            Dim classpath As New List(Of String)()
            classpath.Add(IO.Path.Combine(JavaInstaller.VersionDir(jarId), jarId & ".jar"))
            For Each libItem As Dictionary(Of String, Object) In Json.Children(vjson, "libraries")
                If Not LibraryAllowed(libItem) Then Continue For
                Dim downloads As Dictionary(Of String, Object) = Json.Child(libItem, "downloads")
                Dim artifact As Dictionary(Of String, Object) = Json.Child(downloads, "artifact")
                Dim libPath As String = ""
                If artifact.Count > 0 Then
                    libPath = IO.Path.Combine(root, "libraries", Json.Str(artifact, "path").Replace("/"c, "\"c))
                Else
                    ' Fabric / Quilt 的 profile json 只给 maven 坐标（name + url），没有 downloads 段，
                    ' 必须自己按 group:artifact:version 推路径，否则 fabric-loader 进不了 classpath，
                    ' 启动就报「找不到主类 KnotClient」。
                    Dim libName As String = Json.Str(libItem, "name")
                    Dim coords As String() = libName.Split(New Char() {":"c})
                    If coords.Length >= 3 Then
                        Dim rel As String = coords(0).Replace("."c, "/"c) & "/" & coords(1) & "/" & coords(2) &
                                            "/" & coords(1) & "-" & coords(2) & ".jar"
                        libPath = IO.Path.Combine(root, "libraries", rel.Replace("/"c, "\"c))
                    End If
                End If
                If libPath <> "" AndAlso File.Exists(libPath) AndAlso Not classpath.Contains(libPath) Then
                    classpath.Add(libPath)
                End If
                Dim natives As Dictionary(Of String, Object) = Json.Child(libItem, "natives")
                Dim winKey As String = Json.Str(natives, "windows")
                If winKey <> "" Then
                    Dim cls As Dictionary(Of String, Object) = Json.Child(Json.Child(downloads, "classifiers"), winKey)
                    Dim np As String = Json.Str(cls, "path")
                    If np <> "" Then
                        Dim jar As String = IO.Path.Combine(root, "libraries", np.Replace("/"c, "\"c))
                        If File.Exists(jar) Then ExtractNatives(jar, nativesDir)
                    End If
                End If
            Next

            Dim assetIndexId As String = Json.Str(Json.Child(vjson, "assetIndex"), "id")
            Dim cp As String = String.Join(";", classpath)

            ' 1.12+ 的 -Dlog4j.configurationFile=${path} 指的就是这个文件，缺了游戏直接起不来
            Dim logCfgId As String = Json.Str(Json.Child(Json.Child(Json.Child(vjson, "logging"), "client"), "file"), "id")
            Dim logCfgPath As String = If(logCfgId = "", "", IO.Path.Combine(root, "assets", "log_configs", logCfgId))

            ' 身份：微软正版 / 外置登录 / 离线
            Dim online As Boolean = acct.IsMicrosoft OrElse acct.IsExternal
            Dim who As String = If(online, acct.Name, If(String.IsNullOrWhiteSpace(playerName), "Steve", playerName))
            Dim uuidValue As String = If(online, acct.Uuid, OfflineUuid(who))
            Dim tokenValue As String = If(online, acct.AccessToken, "0")
            Dim userType As String = If(acct.IsMicrosoft, "msa", If(acct.IsExternal, "mojang", "legacy"))

            Dim vars As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
                {"auth_player_name", who},
                {"version_name", versionId},
                {"game_directory", JavaInstaller.GameDirFor(versionId)},
                {"assets_root", IO.Path.Combine(root, "assets")},
                {"game_assets", IO.Path.Combine(root, "assets", "virtual", "legacy")},
                {"assets_index_name", assetIndexId},
                {"path", logCfgPath},
                {"auth_uuid", uuidValue},
                {"auth_access_token", tokenValue},
                {"auth_session", If(online, "token:" & tokenValue & ":" & uuidValue, "-")},
                {"user_type", userType},
                {"version_type", Json.Str(vjson, "type")},
                {"user_properties", "{}"},
                {"clientid", "mcdownload"},
                {"auth_xuid", If(acct.IsMicrosoft AndAlso acct.Xuid <> "", acct.Xuid, "0")},
                {"natives_directory", nativesDir},
                {"launcher_name", "MCDownload"},
                {"launcher_version", "1.0"},
                {"classpath", cp},
                {"classpath_separator", ";"}}

            Dim args As New List(Of String)()
            Dim mem As String = "-Xmx2G"
            If Not String.IsNullOrWhiteSpace(AppConfig.Current.JavaMaxMemory) Then mem = "-Xmx" & AppConfig.Current.JavaMaxMemory
            args.Add(mem)
            args.Add("-Dfile.encoding=UTF-8")

            Dim jvmArgs As New List(Of String)()
            Dim gameArgs As New List(Of String)()
            Dim arguments As Dictionary(Of String, Object) = Json.Child(vjson, "arguments")
            If arguments.Count > 0 Then
                jvmArgs.AddRange(FlattenArgs(Json.RawList(arguments, "jvm"), vars))
                gameArgs.AddRange(FlattenArgs(Json.RawList(arguments, "game"), vars))
            Else
                ' 旧版（1.12 及以前）：只有 minecraftArguments，jvm 参数要自己补
                jvmArgs.Add("-Djava.library.path=" & nativesDir)
                Dim legacy As String = Json.Str(vjson, "minecraftArguments")
                If legacy <> "" Then
                    For Each a As String In legacy.Split(" "c)
                        gameArgs.Add(Substitute(a, vars))
                    Next
                End If
            End If

            ' 外置登录：把 authlib-injector 挂进去，让游戏走皮肤站的验证
            If acct.IsExternal Then
                Dim agent As String = ExternalAuth.AgentPath
                If Not File.Exists(agent) Then
                    Throw New Exception("authlib-injector 还没准备好，请到「Java 版 · 设置」重新点一次外置登录")
                End If
                jvmArgs.Insert(0, "-javaagent:""" & agent & """=" & acct.Server)
                jvmArgs.Insert(1, "-Dauthlibinjector.side=client")
                Dim prefetched As String = ExternalAuth.PrefetchedBase64()
                If prefetched <> "" Then jvmArgs.Insert(2, "-Dauthlibinjector.yggdrasil.prefetched=" & prefetched)
            End If

            ' 日志配置：1.12+ 的 -Dlog4j.configurationFile 不在 arguments.jvm 里，而是单独放在
            ' logging.client.argument，必须自己补进 JVM 参数，否则游戏启动会缺日志配置直接崩。
            Dim logArg As String = Json.Str(Json.Child(Json.Child(vjson, "logging"), "client"), "argument")
            If logArg <> "" Then
                Dim rendered As String = Substitute(logArg, vars)
                If logCfgPath = "" OrElse File.Exists(logCfgPath) Then jvmArgs.Insert(0, rendered)
            End If

            args.AddRange(jvmArgs)
            ' 确保 -cp 存在（1.13+ 的 jvm 参数里已包含 ${classpath}）
            If Not args.Any(Function(a) a = "-cp" OrElse a = "-classpath") Then
                args.Add("-cp")
                args.Add(cp)
            End If
            ' 关键顺序：主类必须在游戏参数之前，否则 --username 会被 JVM 当成未知选项直接退出
            Dim mainClass As String = Json.Str(vjson, "mainClass")
            If mainClass = "" Then Throw New Exception("版本 JSON 里没有 mainClass")
            args.Add(mainClass)
            args.AddRange(gameArgs)

            Dim javaw As String = JavaEnv.ToJavaw(javaPath)
            Dim psi As New ProcessStartInfo(javaw) With {
                .UseShellExecute = False,
                .WorkingDirectory = JavaInstaller.GameDirFor(versionId),
                .RedirectStandardError = True,
                .RedirectStandardOutput = True,
                .CreateNoWindow = True}
            ' .NET Framework 的 ProcessStartInfo 没有 ArgumentList，自己按 Windows 规则转义
            psi.Arguments = String.Join(" ", args.Select(Function(a) QuoteArg(a)).ToArray())

            Dim logDir As String = IO.Path.Combine(root, "logs")
            Directory.CreateDirectory(logDir)
            Dim logFile As String = IO.Path.Combine(logDir, versionId & "-" & DateTime.Now.ToString("yyyyMMdd-HHmmss") & ".log")

            Dim p As Process = Process.Start(psi)
            RuntimeTracker.Track("java:" & versionId, p)
            r.ProcessId = p.Id
            r.Success = True
            r.CommandLine = javaw & " " & String.Join(" ", args)
            ' 输出落日志，同时只保留最后几行给界面
            Dim sb As New StringBuilder()
            AddHandler p.OutputDataReceived, Sub(s, e)
                                                 If e.Data Is Nothing Then Return
                                                 SyncLock sb
                                                     sb.AppendLine(e.Data)
                                                 End SyncLock
                                                 Try
                                                     File.AppendAllText(logFile, e.Data & Environment.NewLine)
                                                 Catch
                                                 End Try
                                             End Sub
            AddHandler p.ErrorDataReceived, Sub(s, e)
                                                If e.Data Is Nothing Then Return
                                                Try
                                                    File.AppendAllText(logFile, e.Data & Environment.NewLine)
                                                Catch
                                                End Try
                                            End Sub
            p.BeginOutputReadLine()
            p.BeginErrorReadLine()
            r.Message = "已启动（进程 " & p.Id.ToString() & "，日志：" & logFile & "）"
            Logger.Info("Java 启动：" & versionId & " · " & r.Message)
            Return r
        Catch ex As Exception
            r.Success = False
            r.Message = "启动失败：" & ex.Message
            Logger.Error("Java 启动失败：" & versionId, ex)
            Return r
        End Try
    End Function

    ''' <summary>Windows 命令行转义：含空格或引号的参数用双引号包住，反斜杠按规则翻倍。</summary>
    ''' <summary>展开 inheritsFrom：子版本只写差异，库要父子合并，主类/参数用子的。</summary>
    Private Shared Function ResolveVersion(id As String) As Dictionary(Of String, Object)
        Dim path As String = IO.Path.Combine(JavaInstaller.VersionDir(id), id & ".json")
        If Not File.Exists(path) Then Throw New Exception("缺少版本文件：" & path)
        Dim v As Dictionary(Of String, Object) = Json.ParseObject(File.ReadAllText(path))
        Dim parentId As String = Json.Str(v, "inheritsFrom")
        If parentId = "" Then Return v

        Dim parent As Dictionary(Of String, Object) = ResolveVersion(parentId)
        Dim merged As New Dictionary(Of String, Object)(parent)
        For Each key As String In New String() {"id", "mainClass", "arguments", "minecraftArguments", "type", "logging", "javaVersion"}
            If v.ContainsKey(key) Then merged(key) = v(key)
        Next
        Dim libs As New List(Of Object)()
        libs.AddRange(Json.RawList(parent, "libraries"))
        libs.AddRange(Json.RawList(v, "libraries"))
        merged("libraries") = libs
        Return merged
    End Function

    ''' <summary>找到真正放 client jar 的那一层（继承链最底层）。</summary>
    Private Shared Function RootJarId(id As String) As String
        Dim cur As String = id
        For i As Integer = 0 To 5
            Dim path As String = IO.Path.Combine(JavaInstaller.VersionDir(cur), cur & ".json")
            If Not File.Exists(path) Then Exit For
            Dim v As Dictionary(Of String, Object) = Json.ParseObject(File.ReadAllText(path))
            Dim parent As String = Json.Str(v, "inheritsFrom")
            If parent = "" Then Exit For
            cur = parent
        Next
        Return cur
    End Function

    Private Shared Function QuoteArg(arg As String) As String
        If arg Is Nothing Then Return Chr(34) & Chr(34)
        If arg.Length > 0 AndAlso arg.IndexOfAny(New Char() {" "c, ControlChars.Tab, Chr(34)}) < 0 Then Return arg
        Dim sb As New StringBuilder()
        sb.Append(Chr(34))
        Dim bs As Integer = 0
        For Each ch As Char In arg
            If ch = "\"c Then
                bs += 1
                Continue For
            End If
            If ch = Chr(34) Then
                sb.Append(New String("\"c, bs * 2 + 1))
                sb.Append(Chr(34))
                bs = 0
            Else
                If bs > 0 Then sb.Append(New String("\"c, bs))
                bs = 0
                sb.Append(ch)
            End If
        Next
        If bs > 0 Then sb.Append(New String("\"c, bs))
        sb.Append(Chr(34))
        Return sb.ToString()
    End Function

    Private Shared Sub ExtractNatives(jar As String, dest As String)
        Try
            Using zip As ZipArchive = ZipFile.OpenRead(jar)
                For Each e As ZipArchiveEntry In zip.Entries
                    If e.FullName.EndsWith("/") Then Continue For
                    If e.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) Then Continue For
                    Dim name As String = IO.Path.GetFileName(e.FullName)
                    If name = "" Then Continue For
                    Dim outPath As String = IO.Path.Combine(dest, name)
                    If Not File.Exists(outPath) Then e.ExtractToFile(outPath, True)
                Next
            End Using
        Catch ex As Exception
            Logger.Warn("解压 natives 失败：" & jar & " · " & ex.Message)
        End Try
    End Sub

    ''' <summary>arguments 是「字符串或带 rules 的对象」混排，这里展开成纯字符串。</summary>
    Private Shared Function FlattenArgs(items As List(Of Object), vars As Dictionary(Of String, String)) As List(Of String)
        Dim result As New List(Of String)()
        If items Is Nothing Then Return result
        For Each o As Object In items
            Dim s As String = TryCast(o, String)
            If s IsNot Nothing Then
                result.Add(Substitute(s, vars))
                Continue For
            End If
            Dim obj As Dictionary(Of String, Object) = TryCast(o, Dictionary(Of String, Object))
            If obj Is Nothing Then Continue For
            If Not ArgAllowed(obj) Then Continue For
            Dim val As String = Json.Str(obj, "value")
            If val <> "" Then
                result.Add(Substitute(val, vars))
                Continue For
            End If
            For Each v2 As Object In Json.RawList(obj, "value")
                Dim sv As String = TryCast(v2, String)
                If sv IsNot Nothing Then result.Add(Substitute(sv, vars))
            Next
        Next
        Return result
    End Function

    Private Shared Function ArgAllowed(obj As Dictionary(Of String, Object)) As Boolean
        Dim rules As List(Of Object) = Json.RawList(obj, "rules")
        If rules Is Nothing OrElse rules.Count = 0 Then Return True
        Dim allowed As Boolean = False
        For Each o As Object In rules
            Dim rule As Dictionary(Of String, Object) = TryCast(o, Dictionary(Of String, Object))
            If rule Is Nothing Then Continue For
            Dim os As Dictionary(Of String, Object) = Json.Child(rule, "os")
            Dim match As Boolean = True
            If os.Count > 0 Then
                Dim name As String = Json.Str(os, "name")
                If name <> "" AndAlso name <> "windows" Then match = False
            End If
            Dim feats As Dictionary(Of String, Object) = Json.Child(rule, "features")
            If feats.Count > 0 Then match = False     ' 我们不开启任何可选 feature
            If match Then allowed = (Json.Str(rule, "action") = "allow")
        Next
        Return allowed
    End Function

    Private Shared Function Substitute(text As String, vars As Dictionary(Of String, String)) As String
        Dim outText As String = text
        For Each kv As KeyValuePair(Of String, String) In vars
            outText = outText.Replace("${" & kv.Key & "}", kv.Value)
        Next
        Return outText
    End Function

    ''' <summary>离线 UUID：MD5("OfflinePlayer:名字") 并按 v3 规则改版本位。</summary>
    Public Shared Function OfflineUuid(name As String) As String
        Using md5 As MD5 = MD5.Create()
            Dim hash As Byte() = md5.ComputeHash(Encoding.UTF8.GetBytes("OfflinePlayer:" & name))
            hash(6) = CByte((hash(6) And &H0F) Or &H30)
            hash(8) = CByte((hash(8) And &H3F) Or &H80)
            Dim sb As New StringBuilder(32)
            For i As Integer = 0 To 15
                sb.Append(hash(i).ToString("x2"))
            Next
            Return sb.ToString()
        End Using
    End Function

    Private Shared Function LibraryAllowed(libItem As Dictionary(Of String, Object)) As Boolean
        Dim rules As List(Of Object) = Json.RawList(libItem, "rules")
        If rules Is Nothing OrElse rules.Count = 0 Then Return True
        Dim allowed As Boolean = False
        For Each o As Object In rules
            Dim rule As Dictionary(Of String, Object) = TryCast(o, Dictionary(Of String, Object))
            If rule Is Nothing Then Continue For
            Dim os As Dictionary(Of String, Object) = Json.Child(rule, "os")
            Dim match As Boolean = True
            If os.Count > 0 Then
                Dim n As String = Json.Str(os, "name")
                If n <> "" AndAlso n <> "windows" Then match = False
                Dim a As String = Json.Str(os, "arch")
                If a <> "" AndAlso a <> "x86_64" AndAlso a <> "x64" Then match = False
            End If
            If Json.Child(rule, "features").Count > 0 Then match = False
            If match Then allowed = (Json.Str(rule, "action") = "allow")
        Next
        Return allowed
    End Function
End Class
