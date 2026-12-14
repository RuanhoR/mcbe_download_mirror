' 自检 + 启动失败诊断。检查项来自 help.overlay.json 的 checks 段，
' 实际探测用一次 PowerShell 取回所有系统状态，避免逐项开进程。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Threading.Tasks
Imports System.Web.Script.Serialization

Friend NotInheritable Class Diagnostics

    Private Sub New()
    End Sub

    Public Shared Async Function RunChecksAsync() As Task(Of List(Of CheckItem))
        Return Await Task.Run(Function() RunChecks()).ConfigureAwait(False)
    End Function

    Private Shared Function RunChecks() As List(Of CheckItem)
        Dim result As New List(Of CheckItem)()
        Dim script As String =
            "$ErrorActionPreference='SilentlyContinue'" & vbLf &
            "$build = 0" & vbLf &
            "try { $build = [int](Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').CurrentBuild } catch {}" & vbLf &
            "$gs = @(Get-AppxPackage -Name 'Microsoft.GamingServices').Count" & vbLf &
            "$ai = @(Get-AppxPackage -Name 'Microsoft.DesktopAppInstaller').Count" & vbLf &
            "$store = @(Get-AppxPackage -Name 'Microsoft.WindowsStore').Count" & vbLf &
            "$gi = @(Get-AppxPackage -Name 'Microsoft.GameInput*').Count" & vbLf &
            "if ($gi -eq 0) { $gi = @(Get-ChildItem (Join-Path $env:windir 'System32\GameInput*.dll')).Count }" & vbLf &
            "$fw = @(Get-AppxPackage | Where-Object { $_.Name -like 'Microsoft.VCLibs*' -or $_.Name -like 'Microsoft.NET.Native.Framework*' }).Count" & vbLf &
            "$svc = @{}" & vbLf &
            "foreach ($n in @('GamingServices','MPSsvc','wuauserv')) {" & vbLf &
            "  $s = Get-Service -Name $n" & vbLf &
            "  if ($s) { $svc[$n] = [string]$s.Status + '/' + [string]$s.StartType } else { $svc[$n] = 'missing' }" & vbLf &
            "}" & vbLf &
            "$mc = @(Get-AppxPackage | Where-Object { $_.Name -like 'Microsoft.Minecraft*' } |" & vbLf &
            "   ForEach-Object { [string]$_.Name + ' ' + [string]$_.Version + ' [' + [string]$_.Status + ']' })" & vbLf &
            "ConvertTo-Json -Compress -Depth 5 -InputObject ([ordered]@{ build=$build; gamingServices=$gs; appInstaller=$ai;" & vbLf &
            "  store=$store; gameInput=$gi; frameworks=$fw; services=$svc; minecraft=$mc })"
        Dim res As ShellResult = ShellRunner.RunPowerShell(script, 180000)
        Logger.Info("自检原始输出：" & Left(res.StdOut, 600))
        Dim d As Dictionary(Of String, Object) = Json.ParseObject(res.StdOut.Trim())
        Dim svc As Dictionary(Of String, Object) = Json.Child(d, "services")
        Dim mcList As String = String.Join("；", Json.AsList(If(d.ContainsKey("minecraft"), d("minecraft"), Nothing)).ConvertAll(Function(o) Convert.ToString(o)).ToArray())
        If mcList = "" Then mcList = "未发现已部署的 Minecraft 包"

        For Each c As CheckItem In HelpKnowledge.Checks
            Dim copy As New CheckItem()
            copy.Key = c.Key
            copy.Title = c.Title
            copy.Fix = c.Fix
            copy.Attachments = New List(Of String)(c.Attachments)
            Select Case c.Key
                Case "osBuild"
                    Dim b As Long = Json.Lng(d, "build")
                    copy.Ok = b >= 19041
                    copy.Detail = "Windows 内部版本 " & b.ToString() & If(copy.Ok, "（满足 19041+）", "（低于最新版要求，GDK 至少 18362）")
                Case "gamingServicesPackage"
                    copy.Ok = Json.Lng(d, "gamingServices") > 0
                    copy.Detail = If(copy.Ok, "Microsoft.GamingServices 已安装", "未安装（GDK 安装程序会直接终止）")
                Case "gamingServicesService"
                    Dim state As String = Json.Str(svc, "GamingServices")
                    copy.Ok = state.StartsWith("Running", StringComparison.OrdinalIgnoreCase)
                    copy.Detail = "GamingServices 服务：" & If(state = "", "未找到", state) & If(copy.Ok, "", "（需联网重启一次完成初始化）")
                Case "gameInput"
                    copy.Ok = Json.Lng(d, "gameInput") > 0
                    copy.Detail = If(copy.Ok, "Microsoft GameInput 存在", "未检测到（GDK 打开没反应的常见原因）")
                Case "appInstaller"
                    copy.Ok = Json.Lng(d, "appInstaller") > 0
                    copy.Detail = If(copy.Ok, "应用安装程序已安装", "未检测到，双击 Appx 可能打不开")
                Case "store"
                    copy.Ok = Json.Lng(d, "store") > 0
                    copy.Detail = If(copy.Ok, "Microsoft Store 已安装", "未检测到，无法完成正版验证")
                Case "framework"
                    copy.Ok = Json.Lng(d, "frameworks") > 0
                    copy.Detail = "检测到 " & Json.Lng(d, "frameworks").ToString() & " 个系统框架包（VCLibs / .NET Native）"
                Case "firewall"
                    Dim state As String = Json.Str(svc, "MPSsvc")
                    copy.Ok = state <> "" AndAlso Not state.StartsWith("missing", StringComparison.OrdinalIgnoreCase)
                    copy.Detail = "Windows 防火墙服务：" & If(state = "", "未找到", state)
                Case "windowsUpdate"
                    Dim state As String = Json.Str(svc, "wuauserv")
                    copy.Ok = state <> "" AndAlso Not state.ToLowerInvariant().Contains("disabled")
                    copy.Detail = "Windows Update 服务：" & If(state = "", "未找到", state)
                Case "minecraftPackages"
                    copy.Ok = mcList.StartsWith("Microsoft.Minecraft")
                    copy.Detail = mcList
                Case Else
                    copy.Detail = res.StdErr
            End Select
            result.Add(copy)
        Next
        Return result
    End Function

    ''' <summary>启动失败时按构建类型给一组最可能的修复方案。</summary>
    Public Shared Function DiagnoseLaunch(inst As GameInstance, message As String) As List(Of String)
        Dim ids As List(Of String) = HelpKnowledge.FindByText(message)
        If inst.Build = "gdk" Then
            AddUnique(ids, "gaming-services-missing")
            AddUnique(ids, "gdk-no-response")
            AddUnique(ids, "multi-instance")
        Else
            AddUnique(ids, "store-license")
            AddUnique(ids, "logo-crash")
            AddUnique(ids, "uwp-no-response")
        End If
        Return ids
    End Function

    Public Shared Sub AddUnique(ids As List(Of String), id As String)
        If Not ids.Contains(id) Then ids.Add(id)
    End Sub

    Private Shared Function Left(text As String, n As Integer) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Return If(text.Length <= n, text, text.Substring(0, n))
    End Function

End Class
