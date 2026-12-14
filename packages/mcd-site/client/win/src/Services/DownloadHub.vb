' 全局下载中心：所有下载任务（Java 版 / 整合包 / 模组 / 基岩版）都登记到这里。
'
' 职责：
'   1. 任务登记与总体进度（界面顶部导航栏那个下载条全靠它）；
'   2. 速度统计（每 250ms 由主窗 Tick 一次，按字节差算 MB/s）；
'   3. 暂停 / 恢复：暂停 = 取消当前 CancellationToken，恢复 = 换新 token 重跑同一个任务
'      （安装逻辑都是幂等的，已下好的文件会跳过，所以「断点续传」天然成立）；
'   4. 并发：任务之间互不影响，多个任务同时跑，速度按总和统计。
Imports System
Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

Friend Class DownloadTask
    Public Property Id As String = Guid.NewGuid().ToString("N").Substring(0, 8)
    Public Property Title As String = ""
    Public Property Stage As String = ""
    Public Property Done As Integer = 0
    Public Property Total As Integer = 0
    Public Property Bytes As Long = 0
    Public Property BytesTotal As Long = 0
    ''' <summary>running | paused | done | failed</summary>
    Public Property State As String = "running"
    Public Property Threads As Integer = 8
    Public Property Cts As CancellationTokenSource = Nothing
    ''' <summary>暂停后点「恢复」时用新 token 重跑这段逻辑。</summary>
    Public Property ResumeAction As Func(Of CancellationToken, Task) = Nothing
    ''' <summary>失败原因（State = failed 时有值）。</summary>
    Public Property ErrorText As String = ""

    Public Property Speed As Long = 0
    Public Property LastBytes As Long = 0
    Public Property LastTick As Integer = 0

    Public ReadOnly Property Percent As Integer
        Get
            If Total <= 0 Then Return If(State = "done", 100, 0)
            Return Math.Min(100, CInt(Done * 100.0 / Total))
        End Get
    End Property

    Public ReadOnly Property SpeedText As String
        Get
            Return DownloadHub.FormatSpeed(Speed)
        End Get
    End Property
End Class

Friend NotInheritable Class DownloadHub

    Private Shared ReadOnly _tasks As New List(Of DownloadTask)()
    Private Shared ReadOnly Gate As New Object()

    ''' <summary>任务列表/进度变化（可能在后台线程触发，订阅方自己切回 UI 线程）。</summary>
    Public Shared Event Changed As Action

    ''' <summary>某个任务完成（参数是任务标题）。</summary>
    Public Shared Event TaskCompleted As Action(Of String)

    Public Shared Function Begin(title As String, Optional threads As Integer = 8) As DownloadTask
        Dim t As New DownloadTask With {
            .Title = title,
            .Stage = "准备中",
            .Threads = If(threads <= 0, 8, threads)}
        t.Cts = New CancellationTokenSource()
        t.LastTick = Environment.TickCount
        SyncLock Gate
            _tasks.Add(t)
        End SyncLock
        Raise()
        Return t
    End Function

    Public Shared Function Find(id As String) As DownloadTask
        SyncLock Gate
            For Each t As DownloadTask In _tasks
                If t.Id = id Then Return t
            Next
        End SyncLock
        Return Nothing
    End Function

    ''' <summary>取任务的取消令牌；没有任务时返回 None。</summary>
    Public Shared Function TokenOf(id As String) As CancellationToken
        Dim t As DownloadTask = Find(id)
        If t Is Nothing OrElse t.Cts Is Nothing Then Return CancellationToken.None
        Return t.Cts.Token
    End Function

    Public Shared Sub Report(id As String, stage As String, done As Integer, total As Integer)
        Dim t As DownloadTask = Find(id)
        If t Is Nothing Then Return
        SyncLock Gate
            If stage <> "" Then t.Stage = stage
            t.Done = done
            t.Total = total
        End SyncLock
        Raise()
    End Sub

    ''' <summary>字节进度：MB/s 统计用这个，比文件数更平滑。</summary>
    Public Shared Sub ReportBytes(id As String, bytes As Long, totalBytes As Long)
        Dim t As DownloadTask = Find(id)
        If t Is Nothing Then Return
        SyncLock Gate
            t.Bytes = bytes
            t.BytesTotal = totalBytes
        End SyncLock
    End Sub

    Public Shared Sub SetStage(id As String, stage As String)
        Dim t As DownloadTask = Find(id)
        If t Is Nothing Then Return
        t.Stage = stage
        Raise()
    End Sub

    Public Shared Sub Finish(id As String, Optional title As String = "")
        Dim doneTitle As String = title
        SyncLock Gate
            For Each t As DownloadTask In _tasks
                If t.Id = id Then
                    If doneTitle = "" Then doneTitle = t.Title
                    If t.Total > 0 Then t.Done = t.Total
                    t.Stage = "完成"
                    t.State = "done"
                    t.Speed = 0
                End If
            Next
        End SyncLock
        Raise()
        RaiseEvent TaskCompleted(doneTitle)
    End Sub

    Public Shared Sub Fail(id As String, message As String)
        Dim t As DownloadTask = Find(id)
        If t Is Nothing Then Return
        t.State = "failed"
        t.ErrorText = message
        t.Stage = "失败"
        t.Speed = 0
        Raise()
    End Sub

    ''' <summary>取消/失败/手动关闭时移除任务（不触发「完成」跳转）。</summary>
    Public Shared Sub Remove(id As String)
        SyncLock Gate
            For i As Integer = _tasks.Count - 1 To 0 Step -1
                If _tasks(i).Id = id Then
                    Try
                        If _tasks(i).Cts IsNot Nothing Then _tasks(i).Cts.Cancel()
                    Catch
                    End Try
                    _tasks.RemoveAt(i)
                End If
            Next
        End SyncLock
        Raise()
    End Sub

    ''' <summary>暂停：取消令牌。下载器抛 OperationCanceledException 后把状态标成 paused。</summary>
    Public Shared Sub Pause(id As String)
        Dim t As DownloadTask = Find(id)
        If t Is Nothing OrElse t.State <> "running" Then Return
        t.State = "paused"
        t.Stage = "已暂停"
        t.Speed = 0
        Try
            If t.Cts IsNot Nothing Then t.Cts.Cancel()
        Catch
        End Try
        Raise()
    End Sub

    Public Shared Sub PauseAll()
        For Each t As DownloadTask In Snapshot()
            Pause(t.Id)
        Next
    End Sub

    ''' <summary>恢复：换一个新的取消令牌，重跑任务逻辑（已下载的文件会跳过 = 断点续传）。</summary>
    Public Shared Sub ResumeTask(id As String)
        Dim t As DownloadTask = Find(id)
        If t Is Nothing OrElse t.State <> "paused" Then Return
        t.Cts = New CancellationTokenSource()
        t.State = "running"
        t.Stage = "继续下载"
        t.Bytes = 0
        t.LastBytes = 0
        t.LastTick = Environment.TickCount
        Dim act As Func(Of CancellationToken, Task) = t.ResumeAction
        Dim token As CancellationToken = t.Cts.Token
        Raise()
        If act IsNot Nothing Then
            Dim ignored As Task = Guard(act, token, id)
        End If
    End Sub

    Public Shared Sub ResumeAll()
        For Each t As DownloadTask In Snapshot()
            ResumeTask(t.Id)
        Next
    End Sub

    Private Shared Async Function Guard(act As Func(Of CancellationToken, Task), token As CancellationToken, id As String) As Task
        Try
            Await act(token).ConfigureAwait(False)
        Catch ex As OperationCanceledException
            MarkPaused(id)
        Catch ex As Exception
            Fail(id, ex.Message)
        End Try
    End Function

    ''' <summary>下载器因为取消而退出时调用：保留任务，标成已暂停，等用户点恢复。</summary>
    Public Shared Sub MarkPaused(id As String)
        Dim t As DownloadTask = Find(id)
        If t Is Nothing OrElse t.State = "done" Then Return
        t.State = "paused"
        t.Stage = "已暂停"
        t.Speed = 0
        Raise()
    End Sub

    Public Shared Function Snapshot() As List(Of DownloadTask)
        SyncLock Gate
            Return New List(Of DownloadTask)(_tasks)
        End SyncLock
    End Function

    Public Shared Function HasActive() As Boolean
        SyncLock Gate
            For Each t As DownloadTask In _tasks
                If t.State = "running" Then Return True
            Next
        End SyncLock
        Return False
    End Function

    ''' <summary>有任务（含暂停/失败）就显示下载条。</summary>
    Public Shared Function HasAny() As Boolean
        SyncLock Gate
            Return _tasks.Count > 0
        End SyncLock
    End Function

    Public Shared Function ActiveTitles() As List(Of String)
        Dim list As New List(Of String)()
        SyncLock Gate
            For Each t As DownloadTask In _tasks
                If t.State = "running" Then list.Add(t.Title)
            Next
        End SyncLock
        Return list
    End Function

    ''' <summary>整体进度：所有任务的平均百分比。</summary>
    Public Shared Function Overall() As Integer
        SyncLock Gate
            If _tasks.Count = 0 Then Return 0
            Dim sum As Integer = 0
            For Each t As DownloadTask In _tasks
                sum += t.Percent
            Next
            Return sum \ _tasks.Count
        End SyncLock
    End Function

    ''' <summary>所有任务加起来的速度（字节/秒）。</summary>
    Public Shared Function Speed() As Long
        Dim total As Long = 0
        SyncLock Gate
            For Each t As DownloadTask In _tasks
                total += t.Speed
            Next
        End SyncLock
        Return total
    End Function

    Public Shared Function CurrentText() As String
        SyncLock Gate
            If _tasks.Count = 0 Then Return ""
            Dim t As DownloadTask = _tasks(_tasks.Count - 1)
            Dim suffix As String = If(t.Total > 0, " " & t.Done.ToString() & "/" & t.Total.ToString(), "")
            Return t.Title & " · " & t.Stage & suffix
        End SyncLock
    End Function

    ''' <summary>每 250ms 调一次：按字节差算每个任务的速度。</summary>
    Public Shared Sub Tick()
        Dim now As Integer = Environment.TickCount
        SyncLock Gate
            For Each t As DownloadTask In _tasks
                If t.State <> "running" Then
                    t.Speed = 0
                    t.LastTick = now
                    t.LastBytes = t.Bytes
                    Continue For
                End If
                Dim dt As Integer = now - t.LastTick
                If dt >= 200 Then
                    Dim delta As Long = t.Bytes - t.LastBytes
                    ' 文件数进度也算一点速度，避免某些源不报字节时一直显示 0
                    Dim inst As Long = Math.Max(0, delta) * 1000L \ Math.Max(1, dt)
                    t.Speed = inst
                    t.LastBytes = t.Bytes
                    t.LastTick = now
                End If
            Next
        End SyncLock
    End Sub

    Public Shared Function FormatSpeed(bytesPerSecond As Long) As String
        If bytesPerSecond <= 0 Then Return "0 B/s"
        If bytesPerSecond >= 1048576L Then Return (bytesPerSecond / 1048576.0).ToString("0.0") & " MB/s"
        If bytesPerSecond >= 1024L Then Return (bytesPerSecond / 1024.0).ToString("0.0") & " KB/s"
        Return bytesPerSecond.ToString() & " B/s"
    End Function

    Private Shared Sub Raise()
        Try
            RaiseEvent Changed()
        Catch
        End Try
    End Sub

End Class
