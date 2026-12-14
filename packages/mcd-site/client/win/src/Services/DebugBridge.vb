' 调试端口：给开发脚本一个「不碰鼠标、不抢焦点」的控制/观测通道。
'
' 为什么要有这东西：截图核对界面时用鼠标模拟点击，会抢用户鼠标、窗口还可能被别的窗口盖住，
' 命中的控件根本不对。改成程序自己开一个本地 TCP 端口（默认只监听 127.0.0.1），
' 脚本发一行命令、程序回一行 JSON，导航/进详情/截图/读日志都在进程内完成，跟用户抢鼠标没关系。
'
' 开启方式（二选一）：
'   MCDownload.Client.exe --debug-port=17900
'   set MCD_DEBUG_PORT=17900 && MCDownload.Client.exe
' 端口实际值（--debug-port 不带数字时自动分配）写到 <数据目录>\debug-port.txt，脚本读它。
'
' 命令（一行一条，回复一行 JSON）：
'   ping                          存活探测
'   state                         窗口/页面/Java 版/下载任务快照
'   nav <序号|页签名>              切换顶部页签
'   java.section <0-3>            Java 版左侧导航：0 下载 MC / 1 整合包 / 2 模组 / 3 设置
'   java.versions                 已拉到的版本清单（前 200 个）
'   java.open <版本号>             直接进版本详情（等价点卡片）
'   java.back                     回到版本列表
'   java.install <版本号> [加载器] [加载器版本]
'   java.launch <版本号>           直接启动已安装版本
'   instances.list                实例列表 + 实时运行状态（running/pid）
'   instances.select <实例 Id>     选中实例卡片
'   instances.toggle              对选中实例执行启动/停止（等价顶部那个动态按钮）
'   shot [文件路径]                截整个窗口为 PNG，返回路径
'   dump [文件路径]                导出控件树文本，返回路径
'   find <文字>                    按文字找控件，返回类型/Bounds/可见性（核对布局用）
'   log [行数]                     读日志尾部
'   kill                          立即退出进程（不等关闭确认）
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Net
Imports System.Net.Sockets
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Friend NotInheritable Class DebugBridge

    <DllImport("user32.dll")>
    Private Shared Function PrintWindow(hwnd As IntPtr, hdc As IntPtr, flags As UInteger) As Boolean
    End Function

    Private Shared _listener As TcpListener = Nothing
    Private Shared _form As MainForm = Nothing
    Private Shared _port As Integer = 0

    Public Shared ReadOnly Property Port As Integer
        Get
            Return _port
        End Get
    End Property

    ''' <summary>按启动参数/环境变量决定是否开端口；没配置就什么都不做（正式用户看不到）。</summary>
    Public Shared Sub TryStart(f As MainForm)
        Dim asked As Integer = ParsePortArg()
        If asked < 0 Then Return
        _form = f
        Try
            _listener = New TcpListener(IPAddress.Loopback, asked)
            _listener.Start()
            _port = CType(_listener.LocalEndpoint, IPEndPoint).Port
        Catch ex As Exception
            Logger.Warn("调试端口开启失败：" & ex.Message)
            Return
        End Try
        Try
            File.WriteAllText(Path.Combine(AppConfig.DataDir, "debug-port.txt"), _port.ToString(), New UTF8Encoding(False))
        Catch
        End Try
        Dim th As New Thread(AddressOf AcceptLoop) With {.IsBackground = True, .Name = "debug-bridge"}
        th.Start()
        Logger.Info("调试端口已开启 127.0.0.1:" & _port.ToString())
    End Sub

    ''' <summary>返回 -1 表示不开启；0 表示开在随机端口。</summary>
    Private Shared Function ParsePortArg() As Integer
        Dim envValue As String = Environment.GetEnvironmentVariable("MCD_DEBUG_PORT")
        If Not String.IsNullOrEmpty(envValue) Then
            Dim n As Integer
            If envValue.Trim() = "1" Then Return 0
            If Integer.TryParse(envValue.Trim(), n) AndAlso n > 0 AndAlso n < 65536 Then Return n
        End If
        Dim args As String() = Environment.GetCommandLineArgs()
        For i As Integer = 0 To args.Length - 1
            Dim a As String = args(i)
            If a = "--debug-port" Then
                ' 也支持 --debug-port 17900 这种写法
                If i + 1 < args.Length Then
                    Dim n2 As Integer
                    If Integer.TryParse(args(i + 1), n2) AndAlso n2 > 0 Then Return n2
                End If
                Return 0
            End If
            If a.StartsWith("--debug-port=", StringComparison.OrdinalIgnoreCase) Then
                Dim rest As String = a.Substring("--debug-port=".Length).Trim()
                If rest = "" Then Return 0
                Dim n3 As Integer
                If Integer.TryParse(rest, n3) AndAlso n3 > 0 AndAlso n3 < 65536 Then Return n3
                Return 0
            End If
        Next
        Return -1
    End Function

    Private Shared Sub AcceptLoop()
        Do
            Dim client As TcpClient = Nothing
            Try
                client = _listener.AcceptTcpClient()
            Catch
                Exit Do
            End Try
            Dim th As New Thread(AddressOf HandleClient) With {.IsBackground = True}
            Try
                th.Start(client)
            Catch
            End Try
        Loop
    End Sub

    Private Shared Sub HandleClient(state As Object)
        Dim client As TcpClient = TryCast(state, TcpClient)
        If client Is Nothing Then Return
        Try
            client.NoDelay = True
            Using stream As Net.Sockets.NetworkStream = client.GetStream()
                Using reader As New StreamReader(stream, Encoding.UTF8)
                    Using writer As New StreamWriter(stream, New UTF8Encoding(False)) With {.AutoFlush = True, .NewLine = vbLf}
                        Do
                            Dim line As String = reader.ReadLine()
                            If line Is Nothing Then Exit Do
                            line = line.Trim()
                            If line.Length = 0 Then Continue Do
                            Dim response As String
                            Try
                                response = Execute(line)
                            Catch ex As Exception
                                Logger.Warn("调试命令失败：" & line & " · " & ex.ToString())
                                response = "{" & Q("ok") & ":false," & Q("error") & ":" & Q(ex.Message) & "}"
                            End Try
                            writer.WriteLine(response)
                            If line = "kill" Then Exit Do
                        Loop
                    End Using
                End Using
            End Using
        Catch
        Finally
            Try
                client.Close()
            Catch
            End Try
        End Try
    End Sub

    ' ---------------- 命令 ----------------

    Private Shared Function Execute(line As String) As String
        Dim parts As String() = line.Split(New Char() {" "c}, 3, StringSplitOptions.RemoveEmptyEntries)
        Dim cmd As String = parts(0).ToLowerInvariant()
        Dim arg1 As String = If(parts.Length > 1, parts(1), "")
        Dim arg2 As String = If(parts.Length > 2, parts(2), "")

        Select Case cmd
            Case "ping"
                Return "{" & Q("ok") & ":true," & Q("app") & ":" & Q("MCDownload.Client") &
                       "," & Q("pid") & ":" & System.Diagnostics.Process.GetCurrentProcess().Id.ToString() &
                       "," & Q("port") & ":" & _port.ToString() & "}"

            Case "state"
                Return Ui(Function() StateJson())

            Case "nav"
                ' 页签名可能带空格（BDS 服务器 / Java 版），按整行剩余部分取
                Return Ui(Function() NavJson(line.Substring(3).Trim()))

            Case "java.section"
                Dim idx As Integer
                If Not Integer.TryParse(arg1, idx) Then Throw New Exception("用法：java.section 0|1|2|3")
                Return Ui(Function() JavaSectionJson(idx))

            Case "java.versions"
                Return Ui(Function() JavaVersionsJson())

            Case "java.open"
                Return Ui(Function() JavaOpenJson(arg1))

            Case "java.back"
                Return Ui(Function() JavaBackJson())

            Case "java.install"
                Return Ui(Function() JavaInstallJson(arg1, arg2))

            Case "java.launch"
                Return Ui(Function() JavaLaunchJson(arg1))

            Case "shot"
                Dim target As String = arg1
                Return Ui(Function() ShotJson(target))

            Case "shot.top"
                Dim targetTop As String = arg1
                Return Ui(Function() ShotTopJson(targetTop))

            Case "dump"
                Dim target2 As String = arg1
                Return Ui(Function() DumpJson(target2))

            Case "find"
                Return Ui(Function() FindJson(line.Substring(4).Trim()))

            Case "scroll"
                ' 取整行剩余部分：文字里有空格（「Java 运行时」）时不能被按空格切碎
                Return Ui(Function() ScrollToJson(line.Substring(6).Trim()))

            Case "log"
                Dim n As Integer = 60
                Integer.TryParse(arg1, n)
                Return LogJson(If(n <= 0, 60, Math.Min(n, 2000)))

            Case "bds.open"
                Return Ui(Function() BdsOpenJson(arg1))

            Case "bds.back"
                Return Ui(Function() BdsBackJson())

            Case "pack.install"
                Return PackInstallJson(arg1, arg2)

            Case "mod.install"
                Return ModInstallJson(arg1, arg2)

            Case "auth.state"
                Return Ui(Function() AuthStateJson())

            Case "auth.logout"
                MinecraftAuth.Logout()
                Return Ui(Function() AuthStateJson())

            Case "auth.devicecode"
                Return Ui(Function() AuthDeviceCodeJson())

            Case "auth.setname"
                Return Ui(Function() AuthSetNameJson(arg1))

            Case "auth.dialog"
                Return AuthDialogJson(arg1)

            Case "skin.head"
                Return Ui(Function() SkinHeadJson(arg1))

            Case "skin.view"
                Return Ui(Function() SkinViewJson(arg1, arg2))

            Case "java.setpath"
                Dim rest As String = If(line.Length > 12, line.Substring(12), "")
                Return Ui(Function() JavaSetPathJson(rest.Trim()))

            Case "java.resolve"
                Return JavaResolveJson(arg1)

            Case "java.installjdk"
                Return JdkInstallJson(arg1)

            Case "java.runtime"
                Return JavaRuntimeJson(arg1)

            Case "lib.resolve"
                Return LibResolveJson(arg1, arg2)

            Case "instances.list"
                Return Ui(Function() InstancesJson())

            Case "instances.select"
                Return Ui(Function() InstancesSelectJson(arg1))

            Case "instances.toggle"
                Return Ui(Function() InstancesToggleJson())

            Case "dl.window"
                Dim open As Boolean = (arg1 <> "close")
                _form.DebugDownloadWindow(open)
                Return "{" & Q("ok") & ":true," & Q("open") & ":" & If(open, "true", "false") & "}"

            Case "dl.state"
                Return DownloadStateJson()

            Case "dl.pause"
                DownloadHub.PauseAll()
                Return DownloadStateJson()

            Case "dl.resume"
                DownloadHub.ResumeAll()
                Return DownloadStateJson()

            Case "dl.clear"
                For Each t In DownloadHub.Snapshot()
                    DownloadHub.Remove(t.Id)
                Next
                Return OkJson("cleared", "1")

            Case "ui.reset"                ' 关闭弹窗类干扰（MessageBox 在别的线程上，这里只关普通 Form）
                Return Ui(Function() CloseToolWindowsJson())

            Case "kill"
                Return Ui(Function() KillJson())

            Case Else
                Return "{" & Q("ok") & ":false," & Q("error") & ":" & Q("未知命令：" & cmd) & "}"
        End Select
    End Function

    ''' <summary>所有涉及界面的命令都切回 UI 线程执行，避免跨线程访问控件。</summary>
    Private Shared Function Ui(Of T)(f As Func(Of T)) As T
        If _form Is Nothing Then Return Nothing
        If _form.IsHandleCreated AndAlso _form.InvokeRequired Then
            Return CType(_form.Invoke(f), T)
        End If
        Return f()
    End Function

    Private Shared Function StateJson() As String
        Dim sb As New StringBuilder()
        sb.Append("{")
        Dim state As Dictionary(Of String, Object) = _form.DebugState()
        sb.Append(Q("ok")).Append(":true")
        For Each kv As KeyValuePair(Of String, Object) In state
            sb.Append(",").Append(Q(kv.Key)).Append(":").Append(Raw(kv.Value))
        Next

        Dim jp As JavaPage = TryCast(_form.PageAt(4), JavaPage)
        If jp IsNot Nothing Then
            sb.Append(",").Append(Q("java")).Append(":")
            sb.Append("{")
            Dim js As Dictionary(Of String, Object) = jp.DebugState()
            Dim first As Boolean = True
            For Each kv As KeyValuePair(Of String, Object) In js
                If Not first Then sb.Append(",")
                first = False
                sb.Append(Q(kv.Key)).Append(":").Append(Raw(kv.Value))
            Next
            sb.Append("}")
        End If
        sb.Append("}")
        Return sb.ToString()
    End Function

    Private Shared Function NavJson(arg As String) As String
        If arg = "" Then Throw New Exception("用法：nav 首页|版本库|实例|BDS 服务器|Java 版|百宝箱|设置 或 0-6")
        Dim index As Integer
        If Integer.TryParse(arg, index) Then
            _form.Navigate(index)
        Else
            Select Case arg
                Case "首页" : _form.Navigate(0)
                Case "版本库" : _form.Navigate(1)
                Case "实例" : _form.Navigate(2)
                Case "BDS", "BDS服务器", "BDS 服务器" : _form.Navigate(3)
                Case "Java", "Java版", "Java 版" : _form.Navigate(4)
                Case "百宝箱" : _form.Navigate(5)
                Case "设置" : _form.Navigate(6)
                Case Else : Throw New Exception("未知页签：" & arg)
            End Select
        End If
        Return OkJson("page", _form.DebugState()("page").ToString())
    End Function

    Private Shared Function RequireJava() As JavaPage
        _form.Navigate(4)
        Dim jp As JavaPage = TryCast(_form.PageAt(4), JavaPage)
        If jp Is Nothing Then Throw New Exception("Java 版页面还没创建")
        Return jp
    End Function

    Private Shared Function JavaSectionJson(index As Integer) As String
        Dim jp As JavaPage = RequireJava()
        jp.ShowSection(index)
        Return OkJson("section", index.ToString())
    End Function

    Private Shared Function JavaVersionsJson() As String
        Dim jp As JavaPage = RequireJava()
        Dim ids As List(Of String) = jp.DebugVersionIds()
        Dim sb As New StringBuilder()
        sb.Append("{").Append(Q("ok")).Append(":true,").Append(Q("count")).Append(":").Append(ids.Count.ToString())
        sb.Append(",").Append(Q("ids")).Append(":[")
        Dim max As Integer = Math.Min(ids.Count, 200)
        For i As Integer = 0 To max - 1
            If i > 0 Then sb.Append(",")
            sb.Append(Q(ids(i)))
        Next
        sb.Append("]}")
        Return sb.ToString()
    End Function

    Private Shared Function JavaOpenJson(id As String) As String
        If id = "" Then Throw New Exception("用法：java.open <版本号>")
        Dim jp As JavaPage = RequireJava()
        Dim found As Boolean = jp.DebugOpenVersion(id)
        Return "{" & Q("ok") & ":" & If(found, "true", "false") & "," & Q("opened") & ":" & Q(id) &
               If(found, "", "," & Q("error") & ":" & Q("版本清单里没有 " & id & "（可能还没加载完）")) & "}"
    End Function

    Private Shared Function JavaBackJson() As String
        Dim jp As JavaPage = RequireJava()
        jp.DebugShowList()
        Return OkJson("view", "list")
    End Function

    Private Shared Function JavaInstallJson(id As String, arg2 As String) As String
        If id = "" Then Throw New Exception("用法：java.install <版本号> [forge|neoforge|fabric|optifine] [加载器版本]")
        Dim jp As JavaPage = RequireJava()
        jp.DebugInstall(id, arg2)
        Return "{" & Q("ok") & ":true," & Q("started") & ":" & Q(id) & "}"
    End Function

    Private Shared Function JavaLaunchJson(id As String) As String
        If id = "" Then Throw New Exception("用法：java.launch <版本号>")
        Dim jp As JavaPage = RequireJava()
        Dim msg As String = jp.DebugLaunch(id)
        Return OkJson("result", msg)
    End Function

    ''' <summary>java.runtime <主版本号>：下载/校验官方 JRE，返回 javaw 路径（阻塞，方便脚本验证）。</summary>
    ''' <summary>java.resolve 命令：只看这个版本会挑哪个 Java（不启动、不下载）。</summary>
    ''' <summary>java.setpath 命令：等价于设置页里粘贴路径 + 点应用。</summary>
    Private Shared Function JavaSetPathJson(raw As String) As String
        Dim text As String = If(raw, "").Trim().Trim(""""c)
        If text = "" Then
            AppConfig.Current.JavaPath = ""
            AppConfig.Current.Save()
            JavaEnv.Invalidate()
            Return "{" & Q("ok") & ":true," & Q("cleared") & ":true}"
        End If
        Dim exe As String = text
        If IO.Directory.Exists(text) Then
            For Each name As String In New String() {"javaw.exe", "java.exe"}
                Dim f As String = IO.Path.Combine(text, "bin", name)
                If IO.File.Exists(f) Then
                    exe = f
                    Exit For
                End If
            Next
        End If
        If Not IO.File.Exists(exe) Then
            Return "{" & Q("ok") & ":false," & Q("error") & ":" & Q("路径里没有 java.exe/javaw.exe") & "}"
        End If
        Dim rt As JavaRuntime = JavaEnv.Probe(exe)
        If rt Is Nothing Then
            Return "{" & Q("ok") & ":false," & Q("error") & ":" & Q("读不出 Java 版本") & "}"
        End If
        AppConfig.Current.JavaPath = exe
        AppConfig.Current.Save()
        JavaEnv.Invalidate()
        Return "{" & Q("ok") & ":true," & Q("major") & ":" & rt.Major.ToString() & "," & Q("path") & ":" & Q(exe) & "}"
    End Function

    Private Shared Function JavaResolveJson(versionId As String) As String
        If versionId = "" Then Throw New Exception("用法：java.resolve <版本号>")
        Dim req As JavaRequirement = JavaRuntimeInstaller.RequirementFor(versionId)
        Dim exact As JavaRuntime = JavaEnv.FindExact(req.Major)
        Dim bundled As String = JavaRuntimeInstaller.Bundled(req.Component)
        Dim higher As JavaRuntime = JavaEnv.FindAtLeast(req.Major)
        Dim chosen As String = ""
        Dim source As String = ""
        If JavaEnv.FromOverride() IsNot Nothing AndAlso JavaEnv.FromOverride().Major >= req.Major Then
            chosen = JavaEnv.FromOverride().Path : source = "手动指定"
        ElseIf exact IsNot Nothing Then
            chosen = exact.Path : source = "系统（版本正好）"
        ElseIf bundled <> "" Then
            chosen = bundled : source = "内置运行时（已下载）"
        ElseIf higher IsNot Nothing AndAlso (higher.Major - req.Major) <= If(req.Major >= 17, 99, 1) Then
            chosen = higher.Path : source = "系统（更高版本）"
        Else
            source = "需要下载"
        End If
        Return "{" & Q("ok") & ":true," & Q("version") & ":" & Q(versionId) &
               "," & Q("need") & ":" & req.Major.ToString() &
               "," & Q("component") & ":" & Q(req.Component) &
               "," & Q("source") & ":" & Q(source) &
               "," & Q("path") & ":" & Q(chosen) & "}"
    End Function

    ''' <summary>java.installjdk 命令：下载并解压一份 Adoptium JDK，返回 javaw 路径（阻塞）。</summary>
    Private Shared Function JdkInstallJson(majorText As String) As String
        Dim major As Integer = 0
        If Not Integer.TryParse(majorText, major) OrElse major <= 0 Then major = 21
        Dim started As Date = Date.Now
        Try
            Dim exePath As String = Task.Run(Function()
                                                 Return JdkInstaller.EnsureAsync(major, Nothing, CancellationToken.None)
                                             End Function).GetAwaiter().GetResult()
            Return "{" & Q("ok") & ":true," & Q("major") & ":" & major.ToString() &
                   "," & Q("path") & ":" & Q(exePath) &
                   "," & Q("seconds") & ":" & CInt((Date.Now - started).TotalSeconds).ToString() & "}"
        Catch ex As Exception
            Return "{" & Q("ok") & ":false," & Q("major") & ":" & major.ToString() & "," & Q("error") & ":" & Q(ex.Message) & "}"
        End Try
    End Function

    Private Shared Function JavaRuntimeJson(majorText As String) As String
        Dim major As Integer = 0
        If Not Integer.TryParse(majorText, major) OrElse major <= 0 Then major = 21
        Dim req As New JavaRequirement With {.Major = major, .Component = JavaRuntimeInstaller.ComponentForMajor(major)}
        Dim started As Date = Date.Now
        Try
            Dim exePath As String = Task.Run(Function()
                                                 Return JavaRuntimeInstaller.EnsureAsync(req, Nothing, CancellationToken.None)
                                             End Function).GetAwaiter().GetResult()
            Return "{" & Q("ok") & ":true," & Q("major") & ":" & major.ToString() &
                   "," & Q("component") & ":" & Q(req.Component) &
                   "," & Q("path") & ":" & Q(exePath) &
                   "," & Q("seconds") & ":" & CInt((Date.Now - started).TotalSeconds).ToString() & "}"
        Catch ex As Exception
            Return "{" & Q("ok") & ":false," & Q("major") & ":" & major.ToString() & "," & Q("error") & ":" & Q(ex.Message) & "}"
        End Try
    End Function

    ''' <summary>
    ''' 走客户端自己的解析链路（ApiClient + 登录令牌），返回额度与直链片段。
    ''' 用来核对「登录到底有没有作用到额度」——服务端按 uid 分桶，游客是 4 次/天。
    ''' </summary>
    Private Shared Function LibResolveJson(version As String, arch As String) As String
        If version = "" Then Throw New Exception("用法：lib.resolve <版本号> [架构，默认 x64]")
        Dim useArch As String = If(arch = "", "x64", arch)
        Return Task.Run(Function()
                            Dim items As List(Of DownloadItem) = ApiClient.GetMirrorDownloadsAsync(version, useArch).GetAwaiter().GetResult()
                            Dim mirror As DownloadItem = Nothing
                            For Each it As DownloadItem In items
                                If it.IsMirror Then
                                    mirror = it
                                    Exit For
                                End If
                            Next
                            If mirror Is Nothing Then
                                Return "{" & Q("ok") & ":false," & Q("message") & ":" & Q("这个版本没有可解析的镜像下载项") & "}"
                            End If
                            Dim r As MirrorResolution = ApiClient.ResolveMirrorAsync(mirror).GetAwaiter().GetResult()
                            Return "{" & Q("ok") & ":" & If(r.Success, "true", "false") &
                                   "," & Q("quota") & ":" & Q(r.QuotaText) &
                                   "," & Q("file") & ":" & Q(r.FileName) &
                                   "," & Q("size") & ":" & r.Size.ToString() &
                                   "," & Q("message") & ":" & Q(r.Message) &
                                   "," & Q("url") & ":" & Q(Left(r.DirectUrl, 96)) & "}"
                        End Function).GetAwaiter().GetResult()
    End Function

    Private Shared Function ShotJson(target As String) As String
        Return ShotFormJson(target, _form)
    End Function

    ''' <summary>截最上面那个非主窗（登录窗、下载列表这类独立窗体），方便核对弹窗布局。</summary>
    Private Shared Function ShotTopJson(target As String) As String
        Dim top As Form = Nothing
        For Each f As Form In Application.OpenForms
            If f IsNot Nothing AndAlso f IsNot _form AndAlso f.Visible Then top = f
        Next
        If top Is Nothing Then Throw New Exception("当前没有其它打开的窗口")
        Return ShotFormJson(target, top)
    End Function

    Private Shared Function ShotFormJson(target As String, f As Form) As String
        Dim file As String = target
        If file = "" Then
            file = IO.Path.Combine(AppConfig.DataDir, "shot-" & DateTime.Now.ToString("HHmmss") & ".png")
        ElseIf Not IO.Path.IsPathRooted(file) Then
            file = IO.Path.Combine(AppConfig.DataDir, file)
        End If
        Dim dir As String = IO.Path.GetDirectoryName(file)
        If Not String.IsNullOrEmpty(dir) AndAlso Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
        Capture(f, file)
        Return OkJson("path", file)
    End Function

    ''' <summary>截窗口：先试 PrintWindow（窗口被别的窗口盖住也能截），拿不到内容再退回 DrawToBitmap。</summary>
    Private Shared Sub Capture(f As Form, file As String)
        Dim w As Integer = Math.Max(1, f.Width)
        Dim h As Integer = Math.Max(1, f.Height)
        Dim bmp As New Bitmap(w, h, PixelFormat.Format32bppArgb)
        Dim ok As Boolean = False
        Try
            Using g As Graphics = Graphics.FromImage(bmp)
                Dim hdc As IntPtr = g.GetHdc()
                Try
                    ok = PrintWindow(f.Handle, hdc, 2UI)
                Finally
                    g.ReleaseHdc(hdc)
                End Try
            End Using
        Catch
            ok = False
        End Try
        If Not ok OrElse IsBlank(bmp) Then
            bmp.Dispose()
            bmp = New Bitmap(w, h)
            Try
                f.DrawToBitmap(bmp, New Rectangle(0, 0, w, h))
            Catch ex As Exception
                Logger.Warn("截图失败：" & ex.Message)
            End Try
        End If
        bmp.Save(file, ImageFormat.Png)
        bmp.Dispose()
    End Sub

    ''' <summary>抽样判断是不是全黑（PrintWindow 有时返回 true 但内容是黑的）。</summary>
    Private Shared Function IsBlank(bmp As Bitmap) As Boolean
        Dim seen As New HashSet(Of Integer)()
        For y As Integer = 0 To bmp.Height - 1 Step 41
            For x As Integer = 0 To bmp.Width - 1 Step 41
                seen.Add(bmp.GetPixel(x, y).ToArgb())
                If seen.Count > 4 Then Return False
            Next
        Next
        Return True
    End Function

    Private Shared Function DumpJson(target As String) As String
        Dim file As String = target
        If file = "" Then file = IO.Path.Combine(AppConfig.DataDir, "ui-dump.txt")
        If Not IO.Path.IsPathRooted(file) Then file = IO.Path.Combine(AppConfig.DataDir, file)
        UiDump.Dump(_form, file)
        Return OkJson("path", file)
    End Function

    ''' <summary>scroll 命令：把匹配到的控件滚进可视区（长页面截图核对用）。</summary>
    Private Shared Function ScrollToJson(query As String) As String
        If query = "" Then Throw New Exception("用法：scroll <文字>")
        Dim target As Control = Nothing
        Dim scroller As ScrollableControl = FindScrollable(_form, query.ToLowerInvariant(), 0, target)
        If scroller Is Nothing Then
            Return "{" & Q("ok") & ":false," & Q("error") & ":" & Q("没找到可滚动的匹配控件") & "}"
        End If
        Dim y As Integer = target.Top
        Dim p As Control = target.Parent
        Do While p IsNot Nothing AndAlso p IsNot scroller
            y += p.Top
            p = p.Parent
        Loop
        scroller.AutoScrollPosition = New Point(0, Math.Max(0, y - 24))
        Return "{" & Q("ok") & ":true," & Q("scrolled") & ":" & Q(query) & "," & Q("y") & ":" & y.ToString() & "}"
    End Function

    ''' <summary>找一个文字匹配、且祖先里有 AutoScroll 容器的控件，返回那个容器。</summary>
    Private Shared Function FindScrollable(c As Control, query As String, depth As Integer,
                                           ByRef found As Control) As ScrollableControl
        If depth > 24 Then Return Nothing
        Dim t As String = If(c.Text, "")
        If t.Length > 0 AndAlso t.ToLowerInvariant().Contains(query) Then
            Dim walk As Control = c
            For i As Integer = 0 To 12
                If walk Is Nothing Then Exit For
                Dim sc As ScrollableControl = TryCast(walk, ScrollableControl)
                If sc IsNot Nothing AndAlso sc.AutoScroll Then
                    found = c
                    Return sc
                End If
                walk = walk.Parent
            Next
        End If
        For Each child As Control In c.Controls
            Dim hit As ScrollableControl = FindScrollable(child, query, depth + 1, found)
            If hit IsNot Nothing Then Return hit
        Next
        Return Nothing
    End Function

    Private Shared Function FirstWithText(c As Control, query As String, depth As Integer) As Control
        If depth > 24 Then Return Nothing
        Dim t As String = If(c.Text, "")
        If t.Length > 0 AndAlso t.ToLowerInvariant().Contains(query) AndAlso EffectivelyVisible(c) Then Return c
        For Each child As Control In c.Controls
            Dim hit As Control = FirstWithText(child, query, depth + 1)
            If hit IsNot Nothing Then Return hit
        Next
        Return Nothing
    End Function

    ''' <summary>自己可见且所有祖先都可见（被切走的页面/旧控件不算）。</summary>
    Private Shared Function EffectivelyVisible(c As Control) As Boolean
        Dim cur As Control = c
        For i As Integer = 0 To 24
            If cur Is Nothing Then Return True
            If Not cur.Visible Then Return False
            cur = cur.Parent
        Next
        Return True
    End Function

    Private Shared Function FindJson(query As String) As String
        If query = "" Then Throw New Exception("用法：find <文字>")
        Dim hits As New List(Of String)()
        Collect(_form, query.ToLowerInvariant(), hits, 0)
        Dim sb As New StringBuilder()
        sb.Append("{").Append(Q("ok")).Append(":true,").Append(Q("hits")).Append(":[")
        For i As Integer = 0 To hits.Count - 1
            If i > 0 Then sb.Append(",")
            sb.Append(hits(i))
        Next
        sb.Append("]}")
        Return sb.ToString()
    End Function

    Private Shared Sub Collect(c As Control, query As String, hits As List(Of String), depth As Integer)
        If hits.Count >= 60 OrElse depth > 24 Then Return
        Dim text As String = If(c.Text, "")
        If text.Length > 0 AndAlso text.ToLowerInvariant().Contains(query) Then
            Dim screen As Point = Point.Empty
            Try
                screen = c.PointToScreen(New Point(0, 0))
            Catch
            End Try
            Dim sb As New StringBuilder()
            sb.Append("{")
            sb.Append(Q("type")).Append(":").Append(Q(c.GetType().Name)).Append(",")
            sb.Append(Q("text")).Append(":").Append(Q(If(text.Length > 80, text.Substring(0, 80), text))).Append(",")
            sb.Append(Q("bounds")).Append(":").Append(Q(c.Bounds.ToString())).Append(",")
            sb.Append(Q("screen")).Append(":").Append(Q(screen.ToString())).Append(",")
            sb.Append(Q("visible")).Append(":").Append(If(c.Visible, "true", "false")).Append(",")
            sb.Append(Q("enabled")).Append(":").Append(If(c.Enabled, "true", "false"))
            sb.Append("}")
            hits.Add(sb.ToString())
        End If
        For Each child As Control In c.Controls
            Collect(child, query, hits, depth + 1)
        Next
    End Sub

    ''' <summary>调试用：按 slug 安装整合包（不经过界面点击），进度照样报到全局下载中心。</summary>
    Private Shared Function PackInstallJson(slug As String, mc As String) As String
        If slug = "" Then Throw New Exception("用法：pack.install <slug> [MC 版本]")
        Dim ignored As Task = RunPackInstallAsync(slug, mc)
        Return OkJson("started", slug)
    End Function

    Private Shared Async Function RunPackInstallAsync(slug As String, mc As String) As Task
        Dim task As DownloadTask = Nothing
        Try
            Dim hits As List(Of ModrinthProject) = Await Modrinth.SearchAsync("modpack", slug, "", "", 0, 5)
            If hits.Count = 0 Then Throw New Exception("搜不到整合包：" & slug)
            Dim p As ModrinthProject = hits(0)
            Dim vers As List(Of ModrinthVersion) = Await Modrinth.VersionsAsync(p.Id, mc, "")
            If vers.Count = 0 Then Throw New Exception("没有匹配的整合包版本")
            Dim v As ModrinthVersion = vers(0)
            task = DownloadHub.Begin("整合包 " & p.Title, AppConfig.Current.DownloadThreads)
            Dim progress As IProgress(Of JavaProgress) = New Progress(Of JavaProgress)(
                Sub(x)
                    DownloadHub.Report(task.Id, x.Stage, x.Done, x.Total)
                    If x.BytesTotal > 0 OrElse x.Bytes > 0 Then DownloadHub.ReportBytes(task.Id, x.Bytes, x.BytesTotal)
                End Sub)
            Dim id As String = Await ModpackInstaller.InstallAsync(p, v, progress, task.Cts.Token)
            DownloadHub.Finish(task.Id, task.Title)
            Logger.Info("调试安装整合包完成：" & p.Title & " → " & id)
        Catch ex As OperationCanceledException
            If task IsNot Nothing Then DownloadHub.MarkPaused(task.Id)
        Catch ex As Exception
            If task IsNot Nothing Then DownloadHub.Fail(task.Id, ex.Message)
            Logger.Warn("调试安装整合包失败：" & ex.Message)
        End Try
    End Function

    ''' <summary>调试用：把模组装进指定版本（targetId 形如 1.20.1 / 1.20.1-fabric-0.15.11）。</summary>
    Private Shared Function ModInstallJson(slug As String, targetId As String) As String
        If slug = "" OrElse targetId = "" Then Throw New Exception("用法：mod.install <slug> <目标版本id>")
        Dim ignored As Task = RunModInstallAsync(slug, targetId)
        Return OkJson("started", slug)
    End Function

    Private Shared Async Function RunModInstallAsync(slug As String, targetId As String) As Task
        Dim task As DownloadTask = Nothing
        Try
            Dim hits As List(Of ModrinthProject) = Await Modrinth.SearchAsync("mod", slug, "", "", 0, 5)
            If hits.Count = 0 Then Throw New Exception("搜不到模组：" & slug)
            Dim p As ModrinthProject = hits(0)
            Dim mc As String = targetId
            Dim dash As Integer = targetId.IndexOf("-fabric-", StringComparison.OrdinalIgnoreCase)
            If dash < 0 Then dash = targetId.IndexOf("-forge-", StringComparison.OrdinalIgnoreCase)
            If dash < 0 Then dash = targetId.IndexOf("-neoforge-", StringComparison.OrdinalIgnoreCase)
            If dash > 0 Then mc = targetId.Substring(0, dash)
            Dim loader As String = "fabric"
            If targetId.ToLowerInvariant().Contains("neoforge") Then loader = "neoforge"
            If targetId.ToLowerInvariant().Contains("forge") AndAlso loader = "fabric" Then loader = "forge"
            Dim vers As List(Of ModrinthVersion) = Await Modrinth.VersionsAsync(p.Id, mc, loader)
            If vers.Count = 0 Then Throw New Exception("没有适合 " & mc & " / " & loader & " 的模组版本")
            task = DownloadHub.Begin("模组 " & p.Title, AppConfig.Current.DownloadThreads)
            Dim progress As IProgress(Of JavaProgress) = New Progress(Of JavaProgress)(
                Sub(x)
                    DownloadHub.Report(task.Id, x.Stage, x.Done, x.Total)
                    If x.BytesTotal > 0 OrElse x.Bytes > 0 Then DownloadHub.ReportBytes(task.Id, x.Bytes, x.BytesTotal)
                End Sub)
            Dim path As String = Await ModpackInstaller.InstallModAsync(vers(0), targetId, progress, task.Cts.Token)
            DownloadHub.Finish(task.Id, task.Title)
            Logger.Info("调试安装模组完成：" & p.Title & " → " & path)
        Catch ex As OperationCanceledException
            If task IsNot Nothing Then DownloadHub.MarkPaused(task.Id)
        Catch ex As Exception
            If task IsNot Nothing Then DownloadHub.Fail(task.Id, ex.Message)
            Logger.Warn("调试安装模组失败：" & ex.Message)
        End Try
    End Function

    ''' <summary>调试用：非模态打开登录窗，方便截图核对布局（不会自动完成登录）。</summary>
    Private Shared Function AuthDialogJson(kind As String) As String
        _form.BeginInvoke(New Action(Sub()
                                         Dim f As Form
                                         If kind = "external" Then
                                             f = New ExternalLoginForm()
                                         Else
                                             f = New MicrosoftLoginForm()
                                         End If
                                         f.Show(_form)
                                         Theme.ApplyDarkChrome(f)
                                     End Sub))
        Return OkJson("opened", kind)
    End Function

    ''' <summary>调试：直接走一遍皮肤头像流程，返回图片尺寸（诊断头像不显示用）。</summary>
    ''' <summary>调试：设置 3D 预览角度（水平, 俯仰），并把模型停住不转。</summary>
    Private Shared Function SkinViewJson(angleY As String, angleX As String) As String
        Dim jp As JavaPage = RequireJava()
        Dim y As Double = 0, x As Double = 0
        Double.TryParse(angleY, y)
        Double.TryParse(angleX, x)
        jp.DebugSetSkinView(y, x)
        Return OkJson("view", y.ToString() & "," & x.ToString())
    End Function

    Private Shared Function SkinHeadJson(key As String) As String
        Try
            Dim img As Drawing.Image = Task.Run(Function() SkinService.LoadHeadAsync(key)).GetAwaiter().GetResult()
            If img Is Nothing Then Return "{" & Q("ok") & ":false," & Q("error") & ":" & Q("没有拿到图片") & "}"
            Dim rounded As Drawing.Image = SkinService.RoundImage(img, 64, 10)
            Return "{" & Q("ok") & ":true," & Q("size") & ":" & Q(rounded.Width.ToString() & "x" & rounded.Height.ToString()) &
                   "," & Q("key") & ":" & Q(key) & "}"
        Catch ex As Exception
            Return "{" & Q("ok") & ":false," & Q("error") & ":" & Q(ex.Message) & "}"
        End Try
    End Function

    ''' <summary>调试：改离线名并刷新首页/设置页头像（验证「改名换头像」用）。</summary>
    Private Shared Function AuthSetNameJson(name As String) As String
        If name = "" Then Throw New Exception("用法：auth.setname <名称>")
        AppConfig.Current.JavaPlayerName = name
        AppConfig.Current.Save()
        Dim home As HomePage = TryCast(_form.PageAt(0), HomePage)
        If home IsNot Nothing Then home.RefreshPlayer()
        Dim jp As JavaPage = TryCast(_form.PageAt(4), JavaPage)
        If jp IsNot Nothing Then jp.RefreshAccountStatus()
        Return AuthStateJson()
    End Function

    Private Shared Function AuthStateJson() As String
        Dim a As JavaAccount = MinecraftAuth.Current
        Dim sb As New StringBuilder()
        sb.Append("{").Append(Q("ok")).Append(":true,")
        sb.Append(Q("status")).Append(":").Append(Q(MinecraftAuth.StatusText())).Append(",")
        sb.Append(Q("kind")).Append(":").Append(a.Kind.ToString()).Append(",")
        sb.Append(Q("name")).Append(":").Append(Q(a.Name)).Append(",")
        sb.Append(Q("uuid")).Append(":").Append(Q(a.Uuid)).Append(",")
        sb.Append(Q("server")).Append(":").Append(Q(a.Server)).Append(",")
        sb.Append(Q("expired")).Append(":").Append(If(a.Expired, "true", "false")).Append(",")
        sb.Append(Q("hasToken")).Append(":").Append(If(a.AccessToken <> "", "true", "false"))
        sb.Append("}")
        Return sb.ToString()
    End Function

    Private Shared Function AuthDeviceCodeJson() As String
        Dim d As Dictionary(Of String, Object) =
            Task.Run(Function() MinecraftAuth.RequestDeviceCodeAsync(CancellationToken.None)).GetAwaiter().GetResult()
        Dim sb As New StringBuilder()
        sb.Append("{").Append(Q("ok")).Append(":").Append(If(Json.Str(d, "user_code") <> "", "true", "false"))
        sb.Append(",").Append(Q("userCode")).Append(":").Append(Q(Json.Str(d, "user_code")))
        sb.Append(",").Append(Q("uri")).Append(":").Append(Q(Json.Str(d, "verification_uri")))
        sb.Append(",").Append(Q("expiresIn")).Append(":").Append(Json.Int(d, "expires_in").ToString())
        sb.Append(",").Append(Q("raw")).Append(":").Append(Q(If(Json.Str(d, "user_code") = "", Json.Serialize(d), "")))
        sb.Append("}")
        Return sb.ToString()
    End Function

    Private Shared Function RequireBds() As BdsPage
        _form.Navigate(3)
        Dim p As BdsPage = TryCast(_form.PageAt(3), BdsPage)
        If p Is Nothing Then Throw New Exception("BDS 页还没创建")
        Return p
    End Function

    Private Shared Function BdsOpenJson(version As String) As String
        If version = "" Then Throw New Exception("用法：bds.open <版本号>")
        Dim p As BdsPage = RequireBds()
        Dim ok As Boolean = p.DebugOpenVersion(version)
        Return "{" & Q("ok") & ":" & If(ok, "true", "false") & "," & Q("opened") & ":" & Q(version) & "}"
    End Function

    Private Shared Function BdsBackJson() As String
        Dim p As BdsPage = RequireBds()
        p.DebugShowList()
        Return OkJson("view", "list")
    End Function

    Private Shared Function RequireInstances() As InstancesPage
        _form.Navigate(2)
        Dim p As InstancesPage = TryCast(_form.PageAt(2), InstancesPage)
        If p Is Nothing Then Throw New Exception("实例页还没创建")
        Return p
    End Function

    Private Shared Function InstancesJson() As String
        Dim p As InstancesPage = RequireInstances()
        Dim sb As New StringBuilder()
        sb.Append("{").Append(Q("ok")).Append(":true,")
        sb.Append(Q("selected")).Append(":").Append(Q(p.DebugSelectedId)).Append(",")
        sb.Append(Q("primary")).Append(":").Append(Q(p.DebugPrimaryText)).Append(",")
        sb.Append(Q("items")).Append(":[")
        Dim first As Boolean = True
        For Each i As GameInstance In p.DebugItems()
            If Not first Then sb.Append(",")
            first = False
            Dim running As Boolean = RuntimeTracker.IsRunning(i.Id, i.ExecutablePath, i.Build)
            sb.Append("{")
            sb.Append(Q("id")).Append(":").Append(Q(i.Id)).Append(",")
            sb.Append(Q("name")).Append(":").Append(Q(i.Name)).Append(",")
            sb.Append(Q("build")).Append(":").Append(Q(i.Build)).Append(",")
            sb.Append(Q("status")).Append(":").Append(Q(i.Status)).Append(",")
            sb.Append(Q("running")).Append(":").Append(If(running, "true", "false")).Append(",")
            sb.Append(Q("pid")).Append(":").Append(RuntimeTracker.RunningPid(i.Id, i.ExecutablePath, i.Build).ToString())
            sb.Append("}")
        Next
        sb.Append("]}")
        Return sb.ToString()
    End Function

    Private Shared Function InstancesSelectJson(id As String) As String
        Dim p As InstancesPage = RequireInstances()
        Dim found As Boolean = p.DebugSelect(id)
        Return "{" & Q("ok") & ":" & If(found, "true", "false") &
               "," & Q("selected") & ":" & Q(p.DebugSelectedId) &
               "," & Q("primary") & ":" & Q(p.DebugPrimaryText) & "}"
    End Function

    Private Shared Function InstancesToggleJson() As String
        Dim p As InstancesPage = RequireInstances()
        p.DebugToggle()
        Return "{" & Q("ok") & ":true," & Q("primary") & ":" & Q(p.DebugPrimaryText) & "}"
    End Function

    Private Shared Function DownloadStateJson() As String
        DownloadHub.Tick()
        Dim sb As New StringBuilder()
        sb.Append("{").Append(Q("ok")).Append(":true,")
        sb.Append(Q("overall")).Append(":").Append(DownloadHub.Overall().ToString()).Append(",")
        sb.Append(Q("speed")).Append(":").Append(Q(DownloadHub.FormatSpeed(DownloadHub.Speed()))).Append(",")
        sb.Append(Q("tasks")).Append(":[")
        Dim first As Boolean = True
        For Each t As DownloadTask In DownloadHub.Snapshot()
            If Not first Then sb.Append(",")
            first = False
            sb.Append("{")
            sb.Append(Q("id")).Append(":").Append(Q(t.Id)).Append(",")
            sb.Append(Q("title")).Append(":").Append(Q(t.Title)).Append(",")
            sb.Append(Q("state")).Append(":").Append(Q(t.State)).Append(",")
            sb.Append(Q("stage")).Append(":").Append(Q(t.Stage)).Append(",")
            sb.Append(Q("done")).Append(":").Append(t.Done.ToString()).Append(",")
            sb.Append(Q("total")).Append(":").Append(t.Total.ToString()).Append(",")
            sb.Append(Q("percent")).Append(":").Append(t.Percent.ToString()).Append(",")
            sb.Append(Q("speed")).Append(":").Append(Q(DownloadHub.FormatSpeed(t.Speed)))
            sb.Append("}")
        Next
        sb.Append("]}")
        Return sb.ToString()
    End Function

    Private Shared Function LogJson(n As Integer) As String
        Dim lines As New List(Of String)()
        Try
            If File.Exists(AppConfig.LogFile) Then
                Dim all As String() = File.ReadAllLines(AppConfig.LogFile, Encoding.UTF8)
                Dim start As Integer = Math.Max(0, all.Length - n)
                For i As Integer = start To all.Length - 1
                    lines.Add(all(i))
                Next
            End If
        Catch ex As Exception
            lines.Add("读日志失败：" & ex.Message)
        End Try
        Dim sb As New StringBuilder()
        sb.Append("{").Append(Q("ok")).Append(":true,").Append(Q("lines")).Append(":[")
        For i As Integer = 0 To lines.Count - 1
            If i > 0 Then sb.Append(",")
            sb.Append(Q(lines(i)))
        Next
        sb.Append("]}")
        Return sb.ToString()
    End Function

    Private Shared Function CloseToolWindowsJson() As String
        Dim closed As Integer = 0
        For Each f As Form In Application.OpenForms
            If f IsNot _form AndAlso f.Modal = False Then
                Try
                    f.Close()
                    closed += 1
                Catch
                End Try
            End If
        Next
        Return OkJson("closed", closed.ToString())
    End Function

    Private Shared Function KillJson() As String
        Dim response As String = "{" & Q("ok") & ":true," & Q("bye") & ":true}"
        Try
            Dim th As New Thread(Sub()
                                     Thread.Sleep(150)
                                     Environment.Exit(0)
                                 End Sub) With {.IsBackground = True}
            th.Start()
        Catch
        End Try
        Return response
    End Function

    ' ---------------- JSON 小工具 ----------------

    Private Shared Function OkJson(key As String, value As String) As String
        Return "{" & Q("ok") & ":true," & Q(key) & ":" & Q(value) & "}"
    End Function

    Private Shared Function Q(s As String) As String
        Dim quote As Char = ChrW(34)
        Dim sb As New StringBuilder()
        sb.Append(quote)
        For Each c As Char In If(s, "")
            Select Case c
                Case quote : sb.Append("\""")
                Case "\"c : sb.Append("\\")
                Case ControlChars.Cr : sb.Append("\r")
                Case ControlChars.Lf : sb.Append("\n")
                Case ControlChars.Tab : sb.Append("\t")
                Case Else
                    If AscW(c) < 32 Then
                        sb.Append("\u").Append(AscW(c).ToString("x4"))
                    Else
                        sb.Append(c)
                    End If
            End Select
        Next
        sb.Append(quote)
        Return sb.ToString()
    End Function

    Private Shared Function Raw(value As Object) As String
        If value Is Nothing Then Return "null"
        If TypeOf value Is Boolean Then Return If(CBool(value), "true", "false")
        If TypeOf value Is Integer OrElse TypeOf value Is Long Then Return value.ToString()
        Return Q(value.ToString())
    End Function

End Class
