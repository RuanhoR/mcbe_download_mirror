' OreUI Table：深色行、2px 分隔、绿色选中态，OwnerDraw 自绘（不用系统高亮蓝）。
'
' 重要：ListView 在滚动 / 悬停 / 局部失效时可能只发「整行」绘制通知（DrawItem），
' 不发 DrawSubItem。若文字只在 DrawSubItem 里画，这些行就会只剩背景 + 第一列，
' 表现就是「鼠标划过去别的列文字全没了」。所以整行的所有列都在 OnDrawItem 里一次画完，
' OnDrawSubItem 再画一遍做兜底（同一份内容，重复绘制无害）。
Imports System
Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Friend Class OreListView
    Inherits ListView

    ' 悬浮提示：浏览器 title 那种小框，深色自绘，显示被截断单元格的完整文字
    <StructLayout(LayoutKind.Sequential)>
    Private Structure LVHITTESTINFO
        Public pt As Point
        Public flags As Integer
        Public iItem As Integer
        Public iSubItem As Integer
        Public iGroup As Integer
    End Structure

    Private Declare Auto Function SendMessage Lib "user32.dll" (
        hWnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As LVHITTESTINFO) As IntPtr

    Private Const LVM_SUBITEMHITTEST As Integer = &H1039

    Private ReadOnly _tip As New ToolTip()
    Private _tipText As String = ""
    Private _tipCell As String = ""
    Private _autoSizing As Boolean = False
    Private _userSized As Boolean = False

    Public Sub New()
        Me.View = View.Details
        Me.OwnerDraw = True
        Me.FullRowSelect = True
        Me.GridLines = False
        Me.HideSelection = False
        Me.MultiSelect = True
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.TextDim
        Me.Font = Theme.BodyFont
        Me.BorderStyle = BorderStyle.None
        Me.HeaderStyle = ColumnHeaderStyle.Nonclickable
        Me.SetStyle(ControlStyles.OptimizedDoubleBuffer Or ControlStyles.AllPaintingInWmPaint, True)

        Me.ShowItemToolTips = False
        _tip.OwnerDraw = True
        _tip.InitialDelay = 380
        _tip.AutoPopDelay = 20000
        _tip.ReshowDelay = 80
        AddHandler _tip.Popup, AddressOf TipPopup
        AddHandler _tip.Draw, AddressOf TipDraw
        ' 用户自己拖过列宽后就不再自动调整，避免「刚拖好又被抢回去」
        AddHandler Me.ColumnWidthChanged, Sub(s As Object, ev As ColumnWidthChangedEventArgs)
                                              If Not _autoSizing Then _userSized = True
                                          End Sub
    End Sub

    Private Sub TipPopup(sender As Object, e As PopupEventArgs)
        Dim w As Integer = 0
        Dim h As Integer = 0
        For Each ln As String In _tipText.Split(ControlChars.Lf, ControlChars.Cr)
            If ln.Length = 0 Then Continue For
            Dim sz As Size = TextRenderer.MeasureText(ln, Theme.SmallFont)
            w = Math.Max(w, sz.Width)
            h += sz.Height + 2
        Next
        If h = 0 Then h = 20
        e.ToolTipSize = New Size(Math.Min(620, w + 28), h + 14)
    End Sub

    Private Sub TipDraw(sender As Object, e As DrawToolTipEventArgs)
        Theme.Fill(e.Graphics, e.Bounds, Theme.Raised)
        Theme.PixelBorder(e.Graphics, New Rectangle(0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1), Theme.Border, 2)
        TextRenderer.DrawText(e.Graphics, _tipText, Theme.SmallFont,
                              New Rectangle(11, 7, e.Bounds.Width - 22, e.Bounds.Height - 14),
                              Theme.Text, TextFormatFlags.Left Or TextFormatFlags.Top Or TextFormatFlags.NoPrefix)
    End Sub

    ''' <summary>
    ''' 悬浮到某一行：弹出深色小框显示整行完整内容（列被挤成省略号时也能看全）。
    ''' 用 LVM_SUBITEMHITTEST 拿真实命中行，避免自绘模式下 GetItemAt 的偏差。
    ''' </summary>
    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Try
            Dim hit As New LVHITTESTINFO()
            hit.pt = New Point(e.X, e.Y)
            SendMessage(Me.Handle, LVM_SUBITEMHITTEST, IntPtr.Zero, hit)
            If hit.iItem < 0 OrElse hit.iItem >= Me.Items.Count Then
                HideTip()
                Return
            End If
            Dim item As ListViewItem = Me.Items(hit.iItem)
            If item Is Nothing Then
                HideTip()
                Return
            End If

            ' 整行内容：版本 / 类型 / 日期 / 体积 …（列名 + 值，一行一个字段）
            Dim sb As New System.Text.StringBuilder()
            For i As Integer = 0 To Me.Columns.Count - 1
                Dim value As String = ""
                If i = 0 Then
                    value = item.Text
                ElseIf i < item.SubItems.Count Then
                    value = item.SubItems(i).Text
                End If
                If String.IsNullOrWhiteSpace(value) Then Continue For
                Dim head As String = If(Me.Columns(i) IsNot Nothing, Me.Columns(i).Text, "")
                If sb.Length > 0 Then sb.AppendLine()
                sb.Append(head).Append("："c).Append(value.Trim())
            Next

            Dim text As String = sb.ToString()
            If text = "" Then
                HideTip()
                Return
            End If
            If hit.iItem.ToString() = _tipCell Then Return
            _tipCell = hit.iItem.ToString()
            _tipText = text
            _tip.Hide(Me)
            _tip.Show(text, Me, e.X + 18, e.Y + 24, 20000)
        Catch
        End Try
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        HideTip()
        MyBase.OnMouseLeave(e)
    End Sub

    Private Sub HideTip()
        _tipCell = ""
        Try
            _tip.Hide(Me)
        Catch
        End Try
    End Sub

    Protected Overrides Sub OnDrawColumnHeader(e As DrawListViewColumnHeaderEventArgs)
        e.DrawDefault = False
        Dim g As Graphics = e.Graphics
        Theme.Fill(g, e.Bounds, Theme.Surface)
        Theme.Fill(g, New Rectangle(e.Bounds.Left, e.Bounds.Bottom - Theme.Unit, e.Bounds.Width, Theme.Unit), Theme.Border)
        TextRenderer.DrawText(g, e.Header.Text, Theme.BoldFont,
                              New Rectangle(e.Bounds.Left + 8, e.Bounds.Top, e.Bounds.Width - 10, e.Bounds.Height),
                              Theme.Text, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis)
    End Sub

    Private Shared Function RowBack(item As ListViewItem) As Color
        If item.Selected Then Return Theme.Mix(Theme.Deep, Theme.Primary, 0.45)
        Return If(item.Index Mod 2 = 0, Theme.Deep, Theme.Sunken)
    End Function

    ''' <summary>画单元格：底色 + 文本。column 0 用亮白，其余用次级灰。</summary>
    Private Sub PaintCell(g As Graphics, item As ListViewItem, column As Integer, bounds As Rectangle)
        If bounds.Width <= 0 OrElse bounds.Height <= 0 Then Return
        Theme.Fill(g, bounds, RowBack(item))
        Dim text As String = ""
        If column = 0 Then
            text = item.Text
        ElseIf column < item.SubItems.Count Then
            text = item.SubItems(column).Text
        End If
        If column = 0 AndAlso item.Tag IsNot Nothing Then
            Theme.Fill(g, New Rectangle(bounds.Left, bounds.Top + 4, 3, bounds.Height - 8), Theme.PrimaryLight)
        End If
        Dim fore As Color = If(item.Selected OrElse column = 0, Theme.Text, Theme.TextDim)
        Dim r As New Rectangle(bounds.Left + 8, bounds.Top, bounds.Width - 12, bounds.Height)
        TextRenderer.DrawText(g, text, Me.Font, r, fore,
                              TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or
                              TextFormatFlags.NoPrefix)
    End Sub

    Protected Overrides Sub OnDrawItem(e As DrawListViewItemEventArgs)
        e.DrawDefault = False
        If e.ItemIndex < 0 Then Return

        Dim g As Graphics = e.Graphics
        Dim row As Rectangle = e.Bounds

        ' 整行底色一次刷完，避免逐列刷时留下接缝
        Theme.Fill(g, row, RowBack(e.Item))
        Theme.Fill(g, New Rectangle(row.Left, row.Bottom - 1, row.Width, 1), Theme.Border)

        ' 关键：所有列都在这画，不依赖 DrawSubItem
        For i As Integer = 0 To e.Item.SubItems.Count - 1
            Dim cell As Rectangle = e.Item.SubItems(i).Bounds
            If cell.Width <= 0 Then Continue For
            If cell.Right < row.Left OrElse cell.Left > row.Right Then Continue For
            ' 首列单独处理左侧绿色标记条，所以传 i 而不是重算
            Dim clipped As New Rectangle(Math.Max(cell.Left, row.Left), row.Top,
                                         Math.Min(cell.Right, row.Right) - Math.Max(cell.Left, row.Left), row.Height)
            PaintCell(g, e.Item, i, clipped)
        Next
    End Sub

    Protected Overrides Sub OnDrawSubItem(e As DrawListViewSubItemEventArgs)
        e.DrawDefault = False
        If e.ItemIndex < 0 Then Return
        PaintCell(e.Graphics, e.Item, e.ColumnIndex, e.Bounds)
    End Sub

    ''' <summary>
    ''' 按内容实测宽度排列表格列：标题 + 前 40 行取样，留 26px 内边距；
    ''' 总和超出可视宽度就按比例压缩，保证不出现横向滚动条、也不把日期/体积挤成省略号。
    ''' </summary>
    Public Sub AutoSizeColumns()
        ' 这个函数会在 OnResize 里被调，而 ListView 在构造/布局过程中可能还没有完整的
        ' 列头或行对象（Columns(i) 取到 Nothing）。测量失败只影响美观，绝不能让界面报错。
        Try
            If Me.IsDisposed OrElse Me.Columns Is Nothing OrElse Me.Columns.Count = 0 Then Return
            If _userSized Then Return
            ' 构造期间列表还没拿到真实宽度，此时算出来的「可用宽度」会把列压扁
            Dim avail As Integer = Me.ClientSize.Width - 20   ' 预留竖向滚动条
            If avail < 300 Then Return

            Dim widths(Me.Columns.Count - 1) As Integer
            Dim total As Integer = 0
            Dim sample As Integer = Math.Min(Me.Items.Count, 40)
            For i As Integer = 0 To Me.Columns.Count - 1
                Dim col As ColumnHeader = Me.Columns(i)
                If col Is Nothing Then Return
                Dim w As Integer = TextRenderer.MeasureText(If(col.Text, ""), Theme.BoldFont).Width + 26
                For r As Integer = 0 To sample - 1
                    Dim item As ListViewItem = Me.Items(r)
                    If item Is Nothing Then Continue For
                    Dim t As String = ""
                    If i = 0 Then
                        t = item.Text
                    ElseIf i < item.SubItems.Count AndAlso item.SubItems(i) IsNot Nothing Then
                        t = item.SubItems(i).Text
                    End If
                    If Not String.IsNullOrEmpty(t) Then w = Math.Max(w, TextRenderer.MeasureText(t, Me.Font).Width + 26)
                Next
                widths(i) = Math.Max(56, w)
                total += widths(i)
            Next

            If total < avail Then
                ' 只补余量：多余宽度给「版本」列；绝不压缩，避免把日期/体积挤成省略号
                widths(0) += avail - total
            Else
                ' 内容比可视区宽时保持显式列宽，横向滚动条总比丢字好
                Return
            End If

            _autoSizing = True
            For i As Integer = 0 To widths.Length - 1
                Dim col As ColumnHeader = Me.Columns(i)
                If col IsNot Nothing Then col.Width = widths(i)
            Next
        Catch ex As Exception
            Logger.Warn("表格列宽自适应跳过：" & ex.Message)
        Finally
            _autoSizing = False
        End Try
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        ' 布局还没结束时 AutoSizeColumns 会自己退出，这里不额外判断，避免再抛异常
        If Me.IsHandleCreated AndAlso Me.Visible Then AutoSizeColumns()
    End Sub

    ''' <summary>页面切到前台时才拿到正确宽度，这里补一次列宽计算。</summary>
    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        If Me.Visible AndAlso Me.IsHandleCreated AndAlso Me.Columns.Count > 0 AndAlso Me.Items.Count > 0 Then
            Try
                BeginInvoke(New Action(AddressOf AutoSizeColumns))
            Catch
            End Try
        End If
    End Sub

End Class
