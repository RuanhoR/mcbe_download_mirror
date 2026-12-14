' 下载任务列表小窗：每个任务单独暂停 / 继续 / 取消，顺便看进度和速度。
' 从顶部下载条的「列表」按钮弹出，尺寸固定，跟随任务增删自动刷新。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

Friend Class DownloadListForm
    Inherits Form

    Private ReadOnly _list As New FlowLayoutPanel()
    Private ReadOnly _timer As New Timer()
    Private ReadOnly _rows As New Dictionary(Of String, Row)()
    Private ReadOnly _empty As Label

    Private Class Row
        Public Card As OreCard
        Public Title As Label
        Public Info As Label
        Public Toggle As OreButton
        Public Cancel As OreButton
        Public TaskId As String
    End Class

    Public Sub New()
        Me.Text = "下载任务"
        Me.FormBorderStyle = FormBorderStyle.FixedToolWindow
        Me.StartPosition = FormStartPosition.Manual
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.Text
        Me.Font = Theme.BodyFont
        Me.AutoScaleMode = AutoScaleMode.None
        Me.ShowInTaskbar = False
        Me.MinimizeBox = False
        Me.MaximizeBox = False
        Me.ClientSize = New Size(540, 380)

        _list.Dock = DockStyle.Fill
        _list.AutoScroll = True
        _list.FlowDirection = FlowDirection.TopDown
        _list.WrapContents = False
        _list.BackColor = Theme.Deep
        _list.Padding = New Padding(12)
        _empty = Ui.Label("没有正在进行的下载", Theme.BodyFont, Theme.TextDim)
        _empty.AutoSize = False
        _empty.Height = 40
        _empty.Width = 480
        Me.Controls.Add(_list)

        AddHandler _timer.Tick, Sub() RefreshRows()
        _timer.Interval = 500
        _timer.Start()
        RefreshRows()
    End Sub

    Private Sub RefreshRows()
        If Me.IsDisposed Then Return
        Dim tasks As List(Of DownloadTask) = DownloadHub.Snapshot()

        ' 删掉已经不存在的任务
        Dim alive As New HashSet(Of String)()
        For Each t As DownloadTask In tasks
            alive.Add(t.Id)
        Next
        Dim gone As New List(Of String)()
        For Each kv As KeyValuePair(Of String, Row) In _rows
            If Not alive.Contains(kv.Key) Then gone.Add(kv.Key)
        Next
        For Each id As String In gone
            _list.Controls.Remove(_rows(id).Card)
            _rows(id).Card.Dispose()
            _rows.Remove(id)
        Next

        If tasks.Count = 0 Then
            If Not _list.Controls.Contains(_empty) Then _list.Controls.Add(_empty)
            Return
        End If
        If _list.Controls.Contains(_empty) Then _list.Controls.Remove(_empty)

        For Each t As DownloadTask In tasks
            Dim row As Row = Nothing
            If Not _rows.TryGetValue(t.Id, row) Then
                row = CreateRow(t)
                _rows(t.Id) = row
                _list.Controls.Add(row.Card)
            End If
            row.Title.Text = t.Title
            Dim stateText As String = If(t.State = "paused", "已暂停", If(t.State = "failed", "失败：" & t.ErrorText, t.Stage))
            Dim progressText As String = If(t.Total > 0,
                                            " · " & t.Done.ToString() & "/" & t.Total.ToString() & " · " & t.Percent.ToString() & "%",
                                            "")
            row.Info.Text = stateText & progressText & " · " & DownloadHub.FormatSpeed(t.Speed)
            row.Toggle.Text = If(t.State = "paused", "继续", "暂停")
            row.Toggle.Kind = If(t.State = "paused", OreButtonVariant.Primary, OreButtonVariant.Ghost)
            row.Toggle.Enabled = (t.State = "paused" OrElse t.State = "running")
        Next
    End Sub

    Private Function CreateRow(t As DownloadTask) As Row
        Dim row As New Row()
        row.TaskId = t.Id
        Dim card As OreCard = Ui.Card()
        card.Width = 490
        card.Height = 92
        card.Margin = New Padding(0, 0, 0, 10)
        ' 必须挂回 Row：下面用的是 row.Card，局部变量 card 只是画的时候方便
        row.Card = card

        row.Title = Ui.Label(t.Title, Theme.H2Font, Theme.Text)
        row.Title.AutoSize = False
        row.Title.SetBounds(16, 10, 300, 26)
        row.Info = Ui.Label("", Theme.SmallFont, Theme.TextDim)
        row.Info.AutoSize = False
        row.Info.SetBounds(16, 40, 300, 34)
        row.Info.TextAlign = ContentAlignment.TopLeft

        row.Toggle = Ui.Button("暂停", OreButtonVariant.Ghost, 84, 34)
        row.Toggle.SetBounds(330, 40, 84, 34)
        Dim taskId As String = t.Id
        AddHandler row.Toggle.Click, Sub()
                                         Dim cur As DownloadTask = DownloadHub.Find(taskId)
                                         If cur Is Nothing Then Return
                                         If cur.State = "paused" Then
                                             DownloadHub.ResumeTask(taskId)
                                         Else
                                             DownloadHub.Pause(taskId)
                                         End If
                                         RefreshRows()
                                     End Sub

        row.Cancel = Ui.Button("取消", OreButtonVariant.Destructive, 74, 34)
        row.Cancel.SetBounds(420, 40, 74, 34)
        AddHandler row.Cancel.Click, Sub()
                                         DownloadHub.Remove(taskId)
                                         RefreshRows()
                                     End Sub

        row.Card.Controls.Add(row.Title)
        row.Card.Controls.Add(row.Info)
        row.Card.Controls.Add(row.Toggle)
        row.Card.Controls.Add(row.Cancel)
        Return row
    End Function

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        _timer.Stop()
        MyBase.OnFormClosing(e)
    End Sub
End Class
