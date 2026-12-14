' 安装器：
'   UWP / Appx -> PowerShell Add-AppxPackage 部署，**安装结束后固定再查一次 Get-AppxPackage 取状态**；
'   GDK / exe  -> 按 MCAPPX 开发者文档拼静默参数（/SILENT /VERYSILENT /DIR /LOG /MERGETASKS /NORESTART）。
'
' 依据：
'   https://www.mcappx.com/help/uwp-install/        （UWP 安装步骤、框架）
'   https://www.mcappx.com/dev-docs/gdk-installer/  （GDK 全部命令行参数与特殊运行流程）
'   https://www.mcappx.com/help/gdk-install/        （Gaming Services 前置、多版本共存模式）
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Threading.Tasks

Friend NotInheritable Class Installer

    Private Sub New()
    End Sub

    Private Const MinecraftPackageNames As String = "Microsoft.Minecraft*"

    Public Shared Async Function InstallAsync(packagePath As String, opt As InstallOptions,
                                              progress As IProgress(Of String)) As Task(Of InstallResult)
        Dim r As New InstallResult()
        r.Build = MirrorDownloader.DetectBuild(packagePath)
        opt.Build = r.Build
        If r.Build = BuildKind.Unknown Then
            r.Message = "无法识别安装包类型（应为 Appx/ZIP 容器或 exe PE 文件）"
            r.DiagnosisIds.Add("corrupt-package")
            Return r
        End If
        If r.Build = BuildKind.UwpAppx Then
            Return Await Task.Run(Function() InstallAppx(packagePath, opt, progress)).ConfigureAwait(False)
        End If
        Return Await Task.Run(Function() InstallGdk(packagePath, opt, progress)).ConfigureAwait(False)
    End Function


    ' ---------------------------------------------------------------- UWP / Appx

    Private Shared Function InstallAppx(packagePath As String, opt As InstallOptions,
                                        progress As IProgress(Of String)) As InstallResult
        Dim r As New InstallResult() With {.Build = BuildKind.UwpAppx}
        Report(progress, "检查系统已部署的 Minecraft 包…")

        If opt.ForceReinstall Then
            Report(progress, "按选项先卸载同族包（存档请先备份）…")
            Dim removeScript As String = "$ErrorActionPreference='SilentlyContinue'; " &
                "@(Get-AppxPackage -Name " & Json.PsQuote(MinecraftPackageNames) & ") | Remove-AppxPackage; 'DONE'"
            Dim rm As ShellResult = ShellRunner.RunPowerShell(removeScript, 180000)
            Logger.Info("卸载同族包：" & rm.StdOut.Trim() & " " & rm.StdErr.Trim())
        End If

        ' 框架包可以单独先装，也可以作为 DependencyPath 一起提交
        Dim deps As String = opt.DependencyPath
        If opt.InstallFrameworkFirst AndAlso Not String.IsNullOrWhiteSpace(opt.FrameworkPath) AndAlso File.Exists(opt.FrameworkPath) Then
            Report(progress, "先安装 Minecraft 框架包…")
            Dim fw As String = "$ErrorActionPreference='Stop'; Add-AppxPackage -Path " & Json.PsQuote(opt.FrameworkPath) & "; 'OK'"
            Dim fwRes As ShellResult = ShellRunner.RunPowerShell(fw, 600000)
            If fwRes.StdOut.Contains("OK") = False Then
                r.Message = "框架包部署失败：" & FirstLine(fwRes.StdErr & fwRes.StdOut)
                r.RawOutput = fwRes.StdErr & fwRes.StdOut
                r.DiagnosisIds = HelpKnowledge.FindByText(r.RawOutput)
                If r.DiagnosisIds.Count = 0 Then r.DiagnosisIds.Add("framework-missing")
                Return r
            End If
            If String.IsNullOrWhiteSpace(deps) Then deps = opt.FrameworkPath
        End If

        Dim script As New StringBuilder()
        script.AppendLine("$ErrorActionPreference='Stop'")
        script.AppendLine("try {")
        script.AppendLine("  $pkg = " & Json.PsQuote(packagePath))
        script.AppendLine("  if (-not (Test-Path -LiteralPath $pkg)) { throw '安装包不存在' }")
        script.AppendLine("  $dep = " & Json.PsQuote(deps))
        script.AppendLine("  if ($dep -and (Test-Path -LiteralPath $dep)) {")
        script.AppendLine("    Add-AppxPackage -Path $pkg -DependencyPath $dep -ForceApplicationShutdown")
        script.AppendLine("  } else {")
        script.AppendLine("    Add-AppxPackage -Path $pkg -ForceApplicationShutdown")
        script.AppendLine("  }")
        script.AppendLine("  'OK'")
        script.AppendLine("} catch { 'ERR:' + $_.Exception.Message; exit 1 }")
        r.CommandLine = "Add-AppxPackage -Path """ & packagePath & """" &
                        If(String.IsNullOrWhiteSpace(deps), "", " -DependencyPath """ & deps & """")

        Report(progress, "部署 Appx 中（Add-AppxPackage），请稍候…")
        Logger.Info("Appx 部署：" & r.CommandLine)
        Dim res As ShellResult = ShellRunner.RunPowerShell(script.ToString(), 1200000)
        r.RawOutput = res.StdOut & Environment.NewLine & res.StdErr
        If res.StdOut.Contains("OK") = False OrElse res.ExitCode <> 0 Then
            r.Message = "Appx 部署失败：" & FirstLine(res.StdErr & res.StdOut)
            r.DiagnosisIds = HelpKnowledge.FindByText(r.RawOutput)
            If r.DiagnosisIds.Count = 0 Then r.DiagnosisIds.Add("framework-missing")
            Return r
        End If

        ' ===== 需求点：安装结束后获取状态 =====
        Report(progress, "安装完成，正在读取 Get-AppxPackage 部署状态…")
        r.Packages = QueryInstalledPackages()
        r.Success = r.Packages.Count > 0
        If r.Success Then
            r.Message = "Appx 部署成功，已读取到 " & r.Packages.Count.ToString() & " 个 Minecraft 包的状态。"
            r.InstallDir = r.Packages(0).InstallLocation
            r.ExecutablePath = r.Packages(0).Aumid
        Else
            r.Message = "Add-AppxPackage 返回成功，但 Get-AppxPackage 未查到已部署的包；请检查是否被策略/杀软拦截。"
            r.DiagnosisIds.Add("queued-forever")
            r.RawOutput &= Environment.NewLine & QueryStatusRaw()
        End If
        Return r
    End Function

    ''' <summary>Get-AppxPackage + Get-AppxPackageManifest，返回结构化状态（含 AUMID 用的 AppId）。</summary>
    Public Shared Function QueryInstalledPackages() As List(Of PackageStatus)
        Dim result As New List(Of PackageStatus)()
        Dim rows As List(Of Dictionary(Of String, Object)) = Json.ParseObjectList(QueryStatusRaw())
        For Each row As Dictionary(Of String, Object) In rows
            If row.ContainsKey("error") Then Continue For
            Dim p As New PackageStatus()
            p.Name = Json.Str(row, "name")
            p.Version = Json.Str(row, "version")
            p.PackageFullName = Json.Str(row, "packageFullName")
            p.PackageFamilyName = Json.Str(row, "packageFamilyName")
            p.InstallLocation = Json.Str(row, "installLocation")
            p.Status = Json.Str(row, "status")
            p.IsDevelopmentMode = Json.Bool(row, "isDevelopmentMode")
            p.AppId = Json.Str(row, "appId")
            If p.Name <> "" Then result.Add(p)
        Next
        Return result
    End Function

    Public Shared Function QueryStatusRaw() As String
        Dim script As String =
            "$ErrorActionPreference='Stop'" & vbLf &
            "try {" & vbLf &
            "  $pkgs = @(Get-AppxPackage | Where-Object { $_.Name -like " & Json.PsQuote(MinecraftPackageNames) & " })" & vbLf &
            "  $out = @(foreach ($p in $pkgs) {" & vbLf &
            "    $manifest = try { Get-AppxPackageManifest -Package $p.PackageFullName } catch { $null }" & vbLf &
            "    $appId = 'App'" & vbLf &
            "    if ($manifest -and $manifest.Package.Applications.Application) {" & vbLf &
            "      $a = @($manifest.Package.Applications.Application)[0]" & vbLf &
            "      if ($a -and $a.Id) { $appId = $a.Id }" & vbLf &
            "    }" & vbLf &
            "    [pscustomobject]@{ name=$p.Name; version=[string]$p.Version; packageFullName=$p.PackageFullName;" & vbLf &
            "      packageFamilyName=$p.PackageFamilyName; installLocation=$p.InstallLocation;" & vbLf &
            "      status=[string]$p.Status; isDevelopmentMode=[bool]$p.IsDevelopmentMode; appId=[string]$appId }" & vbLf &
            "  })" & vbLf &
            "  ConvertTo-Json -Compress -Depth 4 -InputObject @($out)" & vbLf &
            "} catch { ConvertTo-Json -Compress -InputObject @{ error = $_.Exception.Message } }"
        Dim res As ShellResult = ShellRunner.RunPowerShell(script, 180000)
        Return res.StdOut.Trim()
    End Function


    ' ---------------------------------------------------------------- GDK / exe

    Private Shared Function InstallGdk(packagePath As String, opt As InstallOptions,
                                       progress As IProgress(Of String)) As InstallResult
        Dim r As New InstallResult() With {.Build = BuildKind.GdkExe}
        Dim v As String = opt.ValidateGdk()
        If v <> "" Then
            r.Message = v
            r.DiagnosisIds.Add("multi-instance")
            Return r
        End If

        ' 开发者文档「特殊运行流程」：安装程序启动前自己会查 GamingServices，
        ' 没装就直接弹框退出，而该弹框不受 /SILENT /VERYSILENT 控制 —— 客户端先查一次。
        If Not opt.SkipPreflight Then
            Report(progress, "前置检查：Get-AppxPackage -Name Microsoft.GamingServices …")
            Dim pre As ShellResult = ShellRunner.RunPowerShell(
                "$g = @(Get-AppxPackage -Name 'Microsoft.GamingServices'); if ($g.Count -eq 0) { 'MISSING' } else { 'OK' }", 120000)
            If Not pre.StdOut.Contains("OK") Then
                r.Message = "未检测到 Microsoft.GamingServices。GDK 安装程序会直接终止并弹出错误框（静默参数压不住），请先安装 Xbox Gaming Services 并联网重启。"
                r.DiagnosisIds.Add("gaming-services-missing")
                Return r
            End If
        End If

        Dim args As String = opt.BuildArguments()
        r.CommandLine = """" & packagePath & """ " & args
        r.InstallDir = opt.InstallDir
        If opt.EnableLog Then
            r.LogPath = If(String.IsNullOrWhiteSpace(opt.LogPath),
                           Path.Combine(AppConfig.LogsDir, "gdk-install-" & DateTime.Now.ToString("yyyyMMdd-HHmmss") & ".log"),
                           opt.LogPath)
            ' /LOG 不写路径时落 TEMP；这里始终给一个明确路径，方便失败时给修复建议
            If Not args.Contains("/LOG=") Then
                args = args.Replace("/LOG", "/LOG=""" & r.LogPath & """")
                r.CommandLine = """" & packagePath & """ " & args
            End If
        End If

        Logger.Info("GDK 静默安装：" & r.CommandLine)
        Report(progress, "启动 GDK 安装程序（" & opt.SilentMode & "）… GameInput 的 MSI 会自己弹一次框，属正常现象。")
        Dim res As ShellResult = ShellRunner.RunExecutable(packagePath, args, opt.Elevate, 1800000)
        r.RawOutput = res.StdOut & Environment.NewLine & res.StdErr
        If res.TimedOut Then
            r.Message = "安装超时（30 分钟），请查看安装日志。"
            r.DiagnosisIds.Add("queued-forever")
            Return r
        End If
        If res.ExitCode <> 0 Then
            r.Message = "安装程序退出码 " & res.ExitCode.ToString() & "。" & FirstLine(res.StdErr & res.StdOut & ReadTail(r.LogPath))
            r.DiagnosisIds = HelpKnowledge.FindByText(r.RawOutput & ReadTail(r.LogPath))
            If r.DiagnosisIds.Count = 0 Then r.DiagnosisIds.Add("gdk-no-response")
            Return r
        End If

        Dim root As String = If(String.IsNullOrWhiteSpace(opt.InstallDir), "C:\Program Files\Minecraft", opt.InstallDir)
        r.InstallDir = root
        r.ExecutablePath = FindGameExe(root)
        If r.ExecutablePath = "" Then
            r.Message = "安装程序已结束，但在 " & root & " 里没找到游戏 exe。请在实例页手动指定可执行文件，或检查安装日志。"
            r.DiagnosisIds.Add("gdk-dll-missing")
            Return r
        End If
        r.Success = True
        r.Message = "GDK 安装完成：" & r.ExecutablePath
        Return r
    End Function

    Public Shared Function FindGameExe(root As String) As String
        If String.IsNullOrWhiteSpace(root) OrElse Not Directory.Exists(root) Then Return ""
        Try
            Dim files As String() = Directory.GetFiles(root, "Minecraft*.exe", SearchOption.AllDirectories)
            Dim preferred As New List(Of String)()
            For Each f As String In files
                Dim n As String = Path.GetFileName(f).ToLowerInvariant()
                If n.Contains("launchhelper") OrElse n.Contains("editor") OrElse n.Contains("crash") OrElse n.Contains("uninstall") Then Continue For
                If n.StartsWith("minecraft.windows") Then
                    preferred.Insert(0, f)
                Else
                    preferred.Add(f)
                End If
            Next
            If preferred.Count > 0 Then Return preferred(0)
        Catch ex As Exception
            Logger.Warn("扫描安装目录失败：" & ex.Message)
        End Try
        Return ""
    End Function

    Private Shared Function ReadTail(logPath As String) As String
        Try
            If String.IsNullOrEmpty(logPath) OrElse Not File.Exists(logPath) Then Return ""
            Dim lines As String() = File.ReadAllLines(logPath)
            Dim take As Integer = Math.Min(20, lines.Length)
            Dim sb As New StringBuilder()
            For i As Integer = lines.Length - take To lines.Length - 1
                sb.AppendLine(lines(i))
            Next
            Return sb.ToString()
        Catch
            Return ""
        End Try
    End Function

    Private Shared Function FirstLine(text As String) As String
        If String.IsNullOrWhiteSpace(text) Then Return "（无输出，请查看安装日志）"
        Dim lines As String() = text.Trim().Split(New Char() {Chr(10), Chr(13)}, StringSplitOptions.RemoveEmptyEntries)
        For Each l As String In lines
            If l.Trim() <> "" Then Return l.Trim()
        Next
        Return text.Trim()
    End Function

    Private Shared Sub Report(progress As IProgress(Of String), text As String)
        Logger.Info(text)
        If progress IsNot Nothing Then progress.Report(text)
    End Sub

End Class
