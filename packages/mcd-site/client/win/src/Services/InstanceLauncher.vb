' 启动实例（可同时启动多个）+ 启动失败时给修复建议。
'
' GDK：直接跑安装目录里的 Minecraft.Windows.exe；找不到时退回 MCAPPX 修补应用的
'      URL 协议 mcappx-minecraft: / mcappx-minecraft-preview:。
' UWP：explorer.exe shell:appsFolder\<PackageFamilyName>!<AppId>，并核对包状态。
Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Threading.Tasks

Friend NotInheritable Class InstanceLauncher

    Private Sub New()
    End Sub

    Public Shared Function Launch(inst As GameInstance) As LaunchResult
        Dim r As New LaunchResult()
        If inst Is Nothing Then
            r.Message = "没有选中实例"
            Return r
        End If
        Try
            If inst.Build = "gdk" Then
                Return LaunchGdk(inst)
            Else
                Return LaunchUwp(inst)
            End If
        Catch ex As Exception
            r.Message = "启动异常：" & ex.Message
            r.DiagnosisIds = Diagnostics.DiagnoseLaunch(inst, r.Message)
            Logger.Error("启动失败 " & inst.Name, ex)
            Return r
        End Try
    End Function

    Private Shared Function LaunchGdk(inst As GameInstance) As LaunchResult
        Dim r As New LaunchResult()
        Dim exe As String = inst.ExecutablePath
        If String.IsNullOrWhiteSpace(exe) OrElse Not File.Exists(exe) Then
            exe = Installer.FindGameExe(inst.InstallPath)
        End If
        If String.IsNullOrEmpty(exe) Then
            ' 站点提供的 GDK 功能修补应用注册了这两个协议
            Dim protocol As String = If(inst.Version.Contains("Preview") OrElse inst.Name.Contains("Preview"),
                                        "mcappx-minecraft-preview:", "mcappx-minecraft:")
            Dim psiProtocol As New ProcessStartInfo(protocol) With {.UseShellExecute = True}
            Try
                Process.Start(psiProtocol)
                r.Success = True
                r.Message = "已通过 " & protocol & " 协议启动（未在安装目录找到游戏 exe，建议安装 GDK 功能修补应用）。"
                Return Finish(inst, r)
            Catch ex As Exception
                r.Message = "找不到游戏 exe（" & inst.InstallPath & "），URL 协议也不可用：" & ex.Message
                r.DiagnosisIds = Diagnostics.DiagnoseLaunch(inst, r.Message)
                r.DiagnosisIds.Add("gdk-input-and-invite")
                Return r
            End Try
        End If
        Dim psi As New ProcessStartInfo()
        psi.FileName = exe
        psi.Arguments = inst.LaunchArgs
        psi.WorkingDirectory = Path.GetDirectoryName(exe)
        psi.UseShellExecute = True
        Dim p As Process = Process.Start(psi)
        If p IsNot Nothing Then RuntimeTracker.Track(inst.Id, p)
        r.Success = True
        r.ProcessId = If(p Is Nothing, 0, p.Id)
        r.Message = "已启动 " & Path.GetFileName(exe) & "（PID " & r.ProcessId.ToString() & "）"
        ' 秒退视为启动失败：GDK 常见原因是 GamingServices 未初始化 / GameInput / VC 运行库缺失
        Try
            If p IsNot Nothing AndAlso p.WaitForExit(4000) AndAlso p.HasExited AndAlso p.ExitCode <> 0 Then
                r.Success = False
                r.Message = "游戏在 4 秒内退出（ExitCode " & p.ExitCode.ToString() & "），通常是依赖服务/运行库问题。"
                r.DiagnosisIds = Diagnostics.DiagnoseLaunch(inst, r.Message)
            End If
        Catch
        End Try
        Return Finish(inst, r)
    End Function

    Private Shared Function LaunchUwp(inst As GameInstance) As LaunchResult
        Dim r As New LaunchResult()
        Dim pfn As String = inst.PackageFamilyName
        Dim appId As String = inst.AppId
        If String.IsNullOrEmpty(pfn) OrElse String.IsNullOrEmpty(appId) Then
            For Each p As PackageStatus In Installer.QueryInstalledPackages()
                If inst.Version <> "" AndAlso p.Version.ToString().StartsWith(inst.Version) Then
                    pfn = p.PackageFamilyName
                    appId = p.AppId
                    inst.PackageFamilyName = pfn
                    inst.AppId = appId
                    inst.PackageStatus = p.Status
                    InstanceStore.AddOrUpdate(inst)
                    Exit For
                End If
            Next
        End If
        If String.IsNullOrEmpty(pfn) Then
            r.Message = "没有可用的 PackageFamilyName，请先在实例页「扫描已安装」或重新安装 UWP 版本。"
            r.DiagnosisIds = Diagnostics.DiagnoseLaunch(inst, r.Message)
            Return r
        End If
        If String.IsNullOrEmpty(appId) Then appId = "App"
        Dim target As String = "shell:appsFolder\" & pfn & "!" & appId
        Dim psi As New ProcessStartInfo("explorer.exe", target) With {.UseShellExecute = True}
        Process.Start(psi)
        r.Success = True
        r.Message = "已请求启动 " & target

        ' 包状态不是 Ok 时，即使 explorer 调用成功也给出修复提示
        Dim statuses As List(Of PackageStatus) = Installer.QueryInstalledPackages()
        Dim bad As String = ""
        For Each p As PackageStatus In statuses
            If p.PackageFamilyName = pfn AndAlso p.Status <> "" AndAlso
               Not p.Status.Equals("Ok", StringComparison.OrdinalIgnoreCase) Then
                bad = p.Status
            End If
        Next
        If statuses.Count = 0 Then
            r.Success = False
            r.Message = "Get-AppxPackage 查不到该包，可能已被卸载或部署未完成。"
            r.DiagnosisIds = Diagnostics.DiagnoseLaunch(inst, r.Message)
        ElseIf bad <> "" Then
            r.Message &= "；但包状态为 " & bad & "，可能无法进入游戏。"
            Diagnostics.AddUnique(r.DiagnosisIds, "store-license")
        End If
        Return Finish(inst, r)
    End Function

    Private Shared Function Finish(inst As GameInstance, r As LaunchResult) As LaunchResult
        inst.LastLaunch = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        inst.Status = If(r.Success, "运行中 / 已启动", "启动失败")
        InstanceStore.AddOrUpdate(inst)
        If r.Success Then Logger.Info("启动实例：" & inst.Name & " → " & r.Message) Else Logger.Warn("启动失败：" & inst.Name & " → " & r.Message)
        Return r
    End Function

    ''' <summary>多选同时启动：GDK 每个实例各自独立进程，UWP 同包名只能起一个。</summary>
    Public Shared Function LaunchMany(list As List(Of GameInstance)) As String
        Dim ok As Integer = 0
        Dim fail As New List(Of String)()
        For Each inst As GameInstance In list
            Dim r As LaunchResult = Launch(inst)
            If r.Success Then ok += 1 Else fail.Add(inst.Name & "：" & r.Message)
        Next
        Return "成功启动 " & ok.ToString() & " 个实例" & If(fail.Count > 0, "；失败：" & Environment.NewLine & String.Join(Environment.NewLine, fail.ToArray()), "")
    End Function

End Class
