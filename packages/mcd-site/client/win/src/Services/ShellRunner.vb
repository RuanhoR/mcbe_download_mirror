' PowerShell / 外部进程执行器。
'
' 全部 PowerShell 都用 -EncodedCommand（UTF-16LE + Base64）传脚本：中文路径不会被
' PowerShell 5.1 按 ANSI 读错，也避免引号层层转义；脚本里的路径统一用 PsQuote 包成单引号字面量。
Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.Text

Friend Class ShellResult
    Public Property ExitCode As Integer = -1
    Public Property StdOut As String = ""
    Public Property StdErr As String = ""
    Public Property TimedOut As Boolean = False
End Class

Friend NotInheritable Class ShellRunner

    Private Sub New()
    End Sub

    Public Shared Function RunPowerShell(script As String, Optional timeoutMs As Integer = 180000) As ShellResult
        Dim encoded As String = Convert.ToBase64String(Encoding.Unicode.GetBytes(script))
        Dim psi As New ProcessStartInfo()
        psi.FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")
        If Not File.Exists(psi.FileName) Then psi.FileName = "powershell.exe"
        psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " & encoded
        psi.UseShellExecute = False
        psi.CreateNoWindow = True
        psi.RedirectStandardOutput = True
        psi.RedirectStandardError = True
        psi.StandardOutputEncoding = Encoding.UTF8
        psi.StandardErrorEncoding = Encoding.UTF8
        Dim r As New ShellResult()
        Try
            Using p As Process = Process.Start(psi)
                Dim outTask = p.StandardOutput.ReadToEndAsync()
                Dim errTask = p.StandardError.ReadToEndAsync()
                If Not p.WaitForExit(timeoutMs) Then
                    Try
                        p.Kill()
                    Catch
                    End Try
                    r.TimedOut = True
                End If
                r.StdOut = outTask.Result
                r.StdErr = errTask.Result
                r.ExitCode = If(p.HasExited, p.ExitCode, -1)
            End Using
        Catch ex As Exception
            r.StdErr = ex.Message
        End Try
        Return r
    End Function

    ''' <summary>运行 exe 安装程序。elevate=True 时走 ShellExecute 的 runas（UAC），此时无法重定向输出。</summary>
    Public Shared Function RunExecutable(path As String, arguments As String, elevate As Boolean,
                                         Optional timeoutMs As Integer = 1800000) As ShellResult
        Dim psi As New ProcessStartInfo()
        psi.FileName = path
        psi.Arguments = arguments
        psi.UseShellExecute = elevate
        psi.CreateNoWindow = False
        If elevate Then psi.Verb = "runas"
        If Not elevate Then
            psi.RedirectStandardOutput = True
            psi.RedirectStandardError = True
            psi.StandardOutputEncoding = Encoding.UTF8
            psi.StandardErrorEncoding = Encoding.UTF8
        End If
        Dim r As New ShellResult()
        Try
            Using p As Process = Process.Start(psi)
                If Not elevate Then
                    Dim outTask = p.StandardOutput.ReadToEndAsync()
                    Dim errTask = p.StandardError.ReadToEndAsync()
                    If Not p.WaitForExit(timeoutMs) Then
                        Try
                            p.Kill()
                        Catch
                        End Try
                        r.TimedOut = True
                    End If
                    r.StdOut = outTask.Result
                    r.StdErr = errTask.Result
                Else
                    If Not p.WaitForExit(timeoutMs) Then
                        r.TimedOut = True
                    End If
                End If
                r.ExitCode = If(p.HasExited, p.ExitCode, -1)
            End Using
        Catch ex As Exception
            r.StdErr = ex.Message
            r.ExitCode = -99
        End Try
        Return r
    End Function

    ''' <summary>用系统默认浏览器/协议处理器打开链接（下载附件、帮助页、shell: 协议）。</summary>
    Public Shared Sub Open(target As String)
        If String.IsNullOrWhiteSpace(target) Then Return
        Try
            Dim psi As New ProcessStartInfo(target)
            psi.UseShellExecute = True
            Process.Start(psi)
        Catch ex As Exception
            Logger.Warn("打开链接失败：" & target & " / " & ex.Message)
        End Try
    End Sub

End Class
