' 程序入口。目标框架：.NET Framework 4.8（Windows 自带 vbc.exe 即可编译，无需安装 SDK）。
Imports System
Imports System.Net
Imports System.Windows.Forms

Friend Module Program

    <STAThread()>
    Friend Sub Main()
        ' .NET Framework 默认可能不含 TLS 1.2，访问 a.p.z.* 与 139 直链前必须打开
        Try
            ServicePointManager.SecurityProtocol = CType(3072, SecurityProtocolType) ' Tls12
        Catch
        End Try
        Try
            ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol Or
                SecurityProtocolType.Tls11 Or SecurityProtocolType.Tls
        Catch
        End Try
        ' .NET Framework 默认每个域名只给 2 条连接：8 个下载线程实际只有 2 条在跑，
        ' 几千个资源文件能拖到一个小时。放开到 64 才能跑满带宽。
        Try
            Net.ServicePointManager.DefaultConnectionLimit = 64
            Net.ServicePointManager.Expect100Continue = False
            Net.ServicePointManager.UseNagleAlgorithm = False
        Catch
        End Try

        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        ' 界面线程出异常不要让 .NET 弹「未处理的异常」原始对话框：记日志 + 中文提示，程序继续跑
        AddHandler Application.ThreadException, AddressOf OnUiException
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
        AddHandler AppDomain.CurrentDomain.UnhandledException,
            Sub(s As Object, e As UnhandledExceptionEventArgs)
                Try
                    Logger.Error("未捕获异常", TryCast(e.ExceptionObject, Exception))
                Catch
                End Try
            End Sub
        Try
            AppConfig.EnsureDirectories()
            HelpKnowledge.Load()
            AttachmentCatalog.Load()
            AppState.Init()
            MinecraftAuth.EnsureOfflineName()
            Theme.ApplyPreset(ParseTheme(AppConfig.Current.Theme), Theme.CustomAccent, AppConfig.Current.ThemeImage)
            Logger.Info("客户端启动，数据目录 " & AppConfig.DataDir)
            ' 崩溃/断电留下的半截分片不会自己消失，启动时清掉一天前的
            MirrorDownloader.PurgeStaleParts(AppConfig.Current.DownloadDir)
            Application.Run(New MainForm())
        Catch ex As Exception
            Logger.Error("启动失败", ex)
            MessageBox.Show("客户端启动失败：" & ex.Message & vbCrLf & "详情见 " & AppConfig.LogFile,
                            "MCDownload", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>把设置里存的字符串还原成主题枚举。</summary>
    Friend Function ParseTheme(name As String) As Theme.ThemePreset
        Select Case (If(name, "")).ToLowerInvariant()
            Case "blue" : Return Theme.ThemePreset.Blue
            Case "green", "oreui-dark" : Return Theme.ThemePreset.Green
            Case "light" : Return Theme.ThemePreset.Light
            Case "custom" : Return Theme.ThemePreset.Custom
            Case Else : Return Theme.ThemePreset.Dark
        End Select
    End Function

    ''' <summary>界面线程兜底：记录完整堆栈，只给用户一句简短提示，不中断使用。</summary>
    Private Sub OnUiException(sender As Object, e As System.Threading.ThreadExceptionEventArgs)
        Try
            Logger.Error("界面异常（已忽略）", e.Exception)
        Catch
        End Try
        Try
            MessageBox.Show("这一步出了点问题：" & e.Exception.Message & vbCrLf & vbCrLf &
                            "已记录到日志，可以继续使用其它功能。" & vbCrLf & AppConfig.LogFile,
                            "MCDownload", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Catch
        End Try
    End Sub

End Module
