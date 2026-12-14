' 自绘下拉选择框（替代系统 ComboBox —— Win10 上那玩意儿永远是白底，深色界面里像块补丁）。
' 外观：凹陷深色框 + 2px 边 + 右侧▼；点开是一个深色浮层列表，悬停高亮、点选即关。
' API 刻意做成和 ComboBox 常用成员一致（Items/SelectedIndex/SelectedItem/SelectedIndexChanged），
' 页面代码基本不用改。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

''' <summary>Items 集合，只暴露页面用得到的几个方法（Add / AddRange / Clear / Count / Item）。</summary>
Friend Class OreSelectItems
    Private ReadOnly _owner As OreSelect
    Friend ReadOnly Inner As New List(Of Object)()

    Friend Sub New(owner As OreSelect)
        _owner = owner
    End Sub

    Public ReadOnly Property Count As Integer
        Get
            Return Inner.Count
        End Get
    End Property

    Public Default Property Item(index As Integer) As Object
        Get
            If index < 0 OrElse index >= Inner.Count Then Return Nothing
            Return Inner(index)
        End Get
        Set(value As Object)
            If index >= 0 AndAlso index < Inner.Count Then
                Inner(index) = value
                _owner.NotifyItemsChanged()
            End If
        End Set
    End Property

    Public Sub Add(item As Object)
        Inner.Add(item)
        _owner.NotifyItemsChanged()
    End Sub

    Public Sub AddRange(items As Array)
        If items Is Nothing Then Return
        For Each o As Object In items
            Inner.Add(o)
        Next
        _owner.NotifyItemsChanged()
    End Sub

    Public Sub Clear()
        Inner.Clear()
        _owner.NotifyItemsChanged()
    End Sub
End Class

Friend Class OreSelect
    Inherits Control

    Private ReadOnly _items As OreSelectItems
    Private _index As Integer = -1
    Private _hover As Boolean = False
    Private _popup As Form = Nothing
    Private _popupList As OreSelectPopup = Nothing

    Public Event SelectedIndexChanged(sender As Object, e As EventArgs)

    Public Sub New()
        _items = New OreSelectItems(Me)
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
        SetStyle(ControlStyles.StandardClick Or ControlStyles.StandardDoubleClick, False)
        Me.Font = Theme.BodyFont
        Me.Height = 32
        Me.BackColor = Theme.Sunken
        Me.Cursor = Cursors.Hand
    End Sub

    Public ReadOnly Property Items As OreSelectItems
        Get
            Return _items
        End Get
    End Property

    Public Property SelectedIndex As Integer
        Get
            Return _index
        End Get
        Set(value As Integer)
            If value < -1 OrElse value >= _items.Count Then value = -1
            If _index <> value Then
                _index = value
                Invalidate()
                RaiseEvent SelectedIndexChanged(Me, EventArgs.Empty)
            End If
        End Set
    End Property

    Public ReadOnly Property SelectedItem As Object
        Get
            If _index >= 0 AndAlso _index < _items.Count Then Return _items.Inner(_index)
            Return Nothing
        End Get
    End Property

    ''' <summary>Items 变化后调用：清掉越界选中，并重绘。</summary>
    Friend Sub NotifyItemsChanged()
        If _index >= _items.Count Then _index = -1
        Invalidate()
    End Sub

    Public Sub ClosePopup()
        If _popup IsNot Nothing Then
            _popup.Close()
            _popup = Nothing
            _popupList = Nothing
        End If
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Dim r As Rectangle = Me.ClientRectangle
        Theme.Fill(g, r, Theme.Backdrop(Me))
        Theme.FillRound(g, r, If(_hover, Theme.Raised, Theme.Sunken), Theme.Radius)
        Theme.RoundBorder(g, r, If(_hover, Theme.PrimaryLight, Theme.Border), Theme.Radius, 2)

        Dim text As String = If(SelectedItem Is Nothing, "", Convert.ToString(SelectedItem))
        Dim tr As New Rectangle(10, 0, r.Width - 40, r.Height)
        Theme.DrawText(g, text, Me.Font, If(SelectedItem Is Nothing, Theme.TextDimmer, Theme.Text), tr,
                       TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or
                       TextFormatFlags.NoPrefix)

        ' 右侧小三角
        Dim cx As Integer = r.Right - 14
        Dim cy As Integer = r.Height \ 2
        Theme.Fill(g, New Rectangle(cx - 5, cy - 2, 10, 2), Theme.TextDim)
        Theme.Fill(g, New Rectangle(cx - 3, cy, 6, 2), Theme.TextDim)
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button = MouseButtons.Left Then TogglePopup()
    End Sub

    Private Sub TogglePopup()
        If _popup IsNot Nothing Then
            ClosePopup()
            Return
        End If
        If _items.Count = 0 Then Return

        Dim rows As Integer = Math.Min(_items.Count, 9)
        Dim h As Integer = rows * 32 + 4
        _popupList = New OreSelectPopup(_items.Inner, _index)
        _popup = New Form()
        _popup.FormBorderStyle = FormBorderStyle.None
        _popup.ShowInTaskbar = False
        _popup.StartPosition = FormStartPosition.Manual
        _popup.BackColor = Theme.Raised
        _popup.TopMost = True
        _popup.Size = New Size(Math.Max(Me.Width, 200), h)
        Dim p As Point = Me.PointToScreen(New Point(0, Me.Height))
        Dim wa As Rectangle = Screen.FromControl(Me).WorkingArea
        If p.Y + h > wa.Bottom Then p = New Point(p.X, Me.PointToScreen(Point.Empty).Y - h)
        _popup.Location = p
        _popupList.Dock = DockStyle.Fill
        AddHandler _popupList.Picked, AddressOf OnPicked
        AddHandler _popup.Deactivate, Sub() ClosePopup()
        _popup.Controls.Add(_popupList)
        ' 圆角窗体：给窗口设一个圆角区域
        Using path As Drawing2D.GraphicsPath = Theme.RoundRect(New Rectangle(0, 0, _popup.Width, _popup.Height), Theme.Radius)
            _popup.Region = New Region(path)
        End Using
        _popup.Show(Me.FindForm())
        _popup.BringToFront()

        ' 点别处就关：Deactivate 已经处理，这里补一个 Esc
        _popup.KeyPreview = True
        AddHandler _popup.KeyDown, Sub(s As Object, e As KeyEventArgs)
                                       If e.KeyCode = Keys.Escape Then ClosePopup()
                                   End Sub
    End Sub

    Private Sub OnPicked(index As Integer)
        SelectedIndex = index
        ClosePopup()
    End Sub

    Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
        ClosePopup()
        MyBase.OnHandleDestroyed(e)
    End Sub
End Class


''' <summary>下拉浮层里的列表本体：自己画行、自己处理悬停与点击。</summary>
Friend Class OreSelectPopup
    Inherits Control

    Private ReadOnly _items As List(Of Object)
    Private _selected As Integer
    Private _hover As Integer = -1

    Public Event Picked(index As Integer)

    Public Sub New(items As List(Of Object), selected As Integer)
        _items = items
        _selected = selected
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.StandardClick Or ControlStyles.StandardDoubleClick, False)
        Me.Font = Theme.BodyFont
        Me.BackColor = Theme.Raised
    End Sub

    Private Function RowAt(y As Integer) As Integer
        Dim i As Integer = (y - 2) \ 32
        If i < 0 OrElse i >= _items.Count Then Return -1
        Return i
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Theme.FillRound(g, Me.ClientRectangle, Theme.Raised, Theme.Radius)
        Theme.RoundBorder(g, Me.ClientRectangle, Theme.Border, Theme.Radius, 2)
        For i As Integer = 0 To _items.Count - 1
            Dim r As New Rectangle(2, 2 + i * 32, Me.Width - 4, 32)
            If r.Bottom > Me.Height - 2 Then Exit For
            Dim bg As Color = Theme.Raised
            If i = _hover Then bg = Theme.Surface
            If i = _selected Then bg = Theme.Mix(Theme.Raised, Theme.Primary, 0.5)
            If i = _hover OrElse i = _selected Then
                Theme.FillRound(g, New Rectangle(r.Left + 2, r.Top + 1, r.Width - 4, r.Height - 2), bg, Theme.RadiusSmall)
            End If
            Theme.DrawText(g, Convert.ToString(_items(i)), Me.Font, Theme.Text,
                           New Rectangle(r.Left + 10, r.Top, r.Width - 20, r.Height),
                           TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or
                           TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
        Next
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        Dim i As Integer = RowAt(e.Y)
        If i <> _hover Then
            _hover = i
            Invalidate()
        End If
        MyBase.OnMouseMove(e)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = -1 : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        Dim i As Integer = RowAt(e.Y)
        If i >= 0 Then RaiseEvent Picked(i)
    End Sub
End Class
