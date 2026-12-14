' 轻量过渡：整页视图切换时做一次很短的滑入（16px / 约 110ms）。
'
' 踩过的坑：
'   1. WinForms 的 UserControl 没有 Opacity，只能靠位移；
'   2. Dock.Fill 的控件不能直接改 Left，动画期间必须临时取消 Dock；
'   3. 连续切换时如果同时跑多个 Timer，会互相抢 Bounds，看起来像抽搐 ——
'      所以这里用单例：新动画开始前先把旧的停掉。
Imports System
Imports System.Drawing
Imports System.Windows.Forms

Friend Module UiAnim
    Private Const Frames As Integer = 8
    Private Const FrameMs As Integer = 14
    Private Const OffsetPx As Integer = 16

    Private _timer As Timer = Nothing
    Private _target As Control = Nothing

    ''' <summary>把 view 从右侧（或左侧）轻滑到原位。同一时间只允许一个动画。</summary>
    Public Sub SlideIn(view As Control, Optional fromRight As Boolean = True)
        If view Is Nothing Then Return
        Dim host As Control = view.Parent
        If host Is Nothing Then Return
        Dim w As Integer = host.ClientSize.Width
        Dim h As Integer = host.ClientSize.Height
        If w <= 40 OrElse h <= 40 Then Return

        StopRunning()

        Dim dir As Integer = If(fromRight, 1, -1)
        Try
            view.Dock = DockStyle.None
            view.Bounds = New Rectangle(OffsetPx * dir, 0, w, h)
        Catch
            Return
        End Try

        _target = view
        Dim hostSize As New Size(w, h)
        Dim frame As Integer = 0
        _timer = New Timer() With {.Interval = FrameMs}
        AddHandler _timer.Tick, Sub(s As Object, e As EventArgs)
                                    frame += 1
                                    Dim p As Double = Math.Min(1.0, frame / CDbl(Frames))
                                    Dim eased As Double = 1 - Math.Pow(1 - p, 3)
                                    Try
                                        If _target IsNot Nothing AndAlso _target.IsHandleCreated Then
                                            _target.Bounds = New Rectangle(CInt(OffsetPx * dir * (1 - eased)), 0,
                                                                           hostSize.Width, hostSize.Height)
                                        End If
                                    Catch
                                    End Try
                                    If p >= 1.0 Then Finish()
                                End Sub
        _timer.Start()
    End Sub

    Private Sub Finish()
        Try
            If _timer IsNot Nothing Then
                _timer.Stop()
                _timer.Dispose()
            End If
        Catch
        End Try
        _timer = Nothing
        Try
            If _target IsNot Nothing AndAlso _target.IsHandleCreated Then _target.Dock = DockStyle.Fill
        Catch
        End Try
        _target = Nothing
    End Sub

    ''' <summary>立刻结束上一个动画，把它的视图恢复成 Dock.Fill（防止留下半截位置）。</summary>
    Private Sub StopRunning()
        If _timer Is Nothing AndAlso _target Is Nothing Then Return
        Dim old As Control = _target
        Try
            If _timer IsNot Nothing Then
                _timer.Stop()
                _timer.Dispose()
            End If
        Catch
        End Try
        _timer = Nothing
        _target = Nothing
        Try
            If old IsNot Nothing AndAlso old.IsHandleCreated Then old.Dock = DockStyle.Fill
        Catch
        End Try
    End Sub
End Module
