' 运行状态中心：谁在跑、跑了多久、PID 是多少。
'
' 之前实例卡片上的「运行中」是启动时写进 instances.json 的字符串，进程退了也不会变，
' 所以会出现「明明已经关了还显示运行中」「停止按钮永远是停止 BDS」这种静态假状态。
' 这里用进程句柄实时判断，句柄失效再按 exe 路径兜底（服务端崩溃重启、从别的启动器拉起也能识别）。
Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO

Friend NotInheritable Class RuntimeTracker

    Private Shared ReadOnly Gate As New Object()
    Private Shared ReadOnly Procs As New Dictionary(Of String, Process)(StringComparer.OrdinalIgnoreCase)
    Private Shared ReadOnly Starts As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)

    Private Sub New()
    End Sub

    ''' <summary>启动成功后登记进程句柄，之后所有状态都从这里推。</summary>
    Public Shared Sub Track(id As String, p As Process)
        If String.IsNullOrEmpty(id) OrElse p Is Nothing Then Return
        SyncLock Gate
            Procs(id) = p
            Starts(id) = DateTime.Now
        End SyncLock
    End Sub

    Public Shared Function TrackedProcess(id As String) As Process
        If String.IsNullOrEmpty(id) Then Return Nothing
        SyncLock Gate
            Dim p As Process = Nothing
            If Procs.TryGetValue(id, p) Then Return p
        End SyncLock
        Return Nothing
    End Function

    ''' <summary>已运行时长（没在跑返回 TimeSpan.Zero）。</summary>
    Public Shared Function Uptime(id As String) As TimeSpan
        SyncLock Gate
            Dim t As DateTime
            If Starts.TryGetValue(id, t) Then Return DateTime.Now - t
        End SyncLock
        Return TimeSpan.Zero
    End Function

    ''' <summary>是否在跑：进程句柄优先，其次按 exe 名 + 完整路径匹配（外部启动的也算）。</summary>
    Public Shared Function IsRunning(id As String, exePath As String, build As String) As Boolean
        Dim p As Process = TrackedProcess(id)
        If p IsNot Nothing Then
            Try
                If Not p.HasExited Then Return True
            Catch
            End Try
        End If
        Return FindByPath(exePath, build) IsNot Nothing
    End Function

    Public Shared Function RunningPid(id As String, exePath As String, build As String) As Integer
        Dim p As Process = TrackedProcess(id)
        If p IsNot Nothing Then
            Try
                If Not p.HasExited Then Return p.Id
            Catch
            End Try
        End If
        Dim found As Process = FindByPath(exePath, build)
        If found IsNot Nothing Then Return found.Id
        Return 0
    End Function

    ''' <summary>UWP/GDK 游戏进程名固定，exe 路径缺失时用它兜底。</summary>
    Private Shared Function FindByPath(exePath As String, build As String) As Process
        Dim name As String = ""
        If Not String.IsNullOrEmpty(exePath) Then
            name = Path.GetFileNameWithoutExtension(exePath)
        ElseIf build = "gdk" OrElse build = "uwp" Then
            name = "Minecraft.Windows"
        End If
        If name = "" Then Return Nothing
        Try
            For Each q As Process In Process.GetProcessesByName(name)
                Try
                    If String.IsNullOrEmpty(exePath) Then Return q
                    If String.Equals(q.MainModule.FileName, exePath, StringComparison.OrdinalIgnoreCase) Then Return q
                Catch
                    ' 读不到 MainModule 的（权限/UWP）就当同名即运行
                    If String.IsNullOrEmpty(exePath) Then Return q
                End Try
            Next
        Catch
        End Try
        Return Nothing
    End Function

    ''' <summary>结束进程：先杀跟踪的，再按路径兜底。返回给用户看的说明。</summary>
    Public Shared Function Kill(id As String, exePath As String, build As String, displayName As String) As String
        Dim killed As Integer = 0
        Dim p As Process = TrackedProcess(id)
        If p IsNot Nothing Then
            Try
                If Not p.HasExited Then
                    p.Kill()
                    p.WaitForExit(4000)
                    killed += 1
                End If
            Catch
            End Try
        End If
        If killed = 0 Then
            Dim q As Process = FindByPath(exePath, build)
            If q IsNot Nothing Then
                Try
                    q.Kill()
                    q.WaitForExit(4000)
                    killed += 1
                Catch ex As Exception
                    Return "结束进程失败：" & ex.Message
                End Try
            End If
        End If
        SyncLock Gate
            Procs.Remove(id)
            Starts.Remove(id)
        End SyncLock
        If killed = 0 Then Return displayName & " 没有在运行"
        Return "已停止 " & displayName
    End Function

    ''' <summary>状态文案：运行中 · 5 分钟 / 已停止。</summary>
    Public Shared Function StatusText(id As String, exePath As String, build As String) As String
        If Not IsRunning(id, exePath, build) Then Return "已停止"
        Dim up As TimeSpan = Uptime(id)
        If up.TotalSeconds < 60 Then Return "运行中"
        If up.TotalMinutes < 60 Then Return "运行中 · " & CInt(up.TotalMinutes) & " 分钟"
        Return "运行中 · " & CInt(up.TotalHours) & " 小时"
    End Function

End Class
