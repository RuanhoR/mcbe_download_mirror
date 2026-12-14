' 页面构建小工具：统一 OreUI 排版（标题区、卡片、标签、日志框）。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Windows.Forms

Friend Module Ui

    Public Function Label(text As String, Optional f As Font = Nothing, Optional c As Color = Nothing,
                          Optional align As ContentAlignment = ContentAlignment.MiddleLeft) As Label
        Dim l As New Label()
        l.Text = text
        l.Font = If(f, Theme.BodyFont)
        l.ForeColor = If(c.IsEmpty, Theme.TextDim, c)
        l.BackColor = Color.Transparent
        l.TextAlign = align
        l.AutoSize = False
        l.Height = 24
        Return l
    End Function

    ''' <summary>页面标题区：大标题 + 一行说明，底部 2px 分隔。</summary>
    Public Function Header(title As String, subtitle As String) As Panel
        Dim p As New Panel()
        p.Dock = DockStyle.Top
        ' 高度按实际字体测量算，别再写死 78：125% 缩放下标题会被裁掉半截
        Dim titleH As Integer = TextRenderer.MeasureText(title, Theme.TitleFont).Height
        Dim subH As Integer = TextRenderer.MeasureText(subtitle, Theme.SmallFont).Height
        p.Height = Math.Max(88, 14 + titleH + 6 + subH + 12)
        p.BackColor = Theme.Deep
        p.Padding = New Padding(22, 12, 22, 8)
        Dim t As Label = Label(title, Theme.TitleFont, Theme.Text)
        t.Dock = DockStyle.Top
        t.Height = titleH + 4
        Dim s As Label = Label(subtitle, Theme.SmallFont, Theme.TextDimmer)
        s.Dock = DockStyle.Bottom
        s.Height = subH + 4
        p.Controls.Add(s)
        p.Controls.Add(t)
        AddHandler p.Paint, Sub(sender As Object, e As PaintEventArgs)
                                Theme.Fill(e.Graphics, New Rectangle(0, p.Height - Theme.Unit, p.Width, Theme.Unit), Theme.Border)
                            End Sub
        Return p
    End Function

    Public Function Button(text As String, Optional kind As OreButtonVariant = OreButtonVariant.Primary,
                           Optional width As Integer = 150, Optional height As Integer = 40) As OreButton
        Dim b As New OreButton()
        b.Text = text
        b.Kind = kind
        b.Size = New Size(width, height)
        Return b
    End Function

    Public Function Card() As OreCard
        Return New OreCard()
    End Function

    Public Function Field(labelText As String, Optional value As String = "") As OreTextField
        Dim f As New OreTextField()
        f.LabelText = labelText
        f.TextValue = value
        Return f
    End Function

    Public Function Check(text As String, Optional value As Boolean = False) As OreCheckBox
        Dim c As New OreCheckBox()
        c.Text = text
        c.Checked = value
        Return c
    End Function

    Public Function Tag(text As String, Optional kind As OreTag.TagVariant = OreTag.TagVariant.Neutral) As OreTag
        Dim t As New OreTag()
        t.Text = text
        t.Kind = kind
        Return t
    End Function

    Public Function Progress() As OreProgress
        Dim p As New OreProgress()
        p.Dock = DockStyle.Bottom
        p.Height = 40
        Return p
    End Function

    ''' <summary>多行日志/详情框：等宽字体 + 深色凹陷背景。</summary>
    Public Function LogBox(Optional height As Integer = 120) As TextBox
        Dim t As New TextBox()
        t.Multiline = True
        t.ScrollBars = ScrollBars.Vertical
        t.ReadOnly = True
        t.WordWrap = True
        t.BackColor = Theme.Sunken
        t.ForeColor = Theme.TextDim
        t.Font = Theme.MonoFont
        t.BorderStyle = BorderStyle.FixedSingle
        t.Height = height
        Return t
    End Function

    Public Function PickFolder(Optional initial As String = "") As String
        Using dlg As New FolderBrowserDialog()
            dlg.Description = "选择目录"
            If initial <> "" AndAlso IO.Directory.Exists(initial) Then dlg.SelectedPath = initial
            If dlg.ShowDialog() = DialogResult.OK Then Return dlg.SelectedPath
        End Using
        Return ""
    End Function

    Public Function PickFile(filter As String, Optional initial As String = "") As String
        Using dlg As New OpenFileDialog()
            dlg.Filter = filter
            If initial <> "" Then dlg.InitialDirectory = initial
            If dlg.ShowDialog() = DialogResult.OK Then Return dlg.FileName
        End Using
        Return ""
    End Function

    ''' <summary>
    ''' 页面根布局：每个控件独占一行，height=0 的行自动吃掉剩余高度。
    ''' 不用 Dock 堆叠，避免后来添加的 Top 控件跑到标题栏上面 / Fill 面板压住工具栏。
    ''' </summary>
    Public Function PageTable(rows As List(Of Control), heights As List(Of Integer)) As TableLayoutPanel
        Dim t As New TableLayoutPanel()
        t.Dock = DockStyle.Fill
        t.ColumnCount = 1
        t.RowCount = rows.Count
        t.BackColor = Theme.Deep
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        For i As Integer = 0 To rows.Count - 1
            If heights(i) > 0 Then
                t.RowStyles.Add(New RowStyle(SizeType.Absolute, heights(i)))
            Else
                t.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
            End If
            rows(i).Dock = DockStyle.Fill
            t.Controls.Add(rows(i), 0, i)
        Next
        Return t
    End Function

    ''' <summary>左右分栏：leftWidth=0 表示左列按比例。</summary>
    ''' <summary>
    ''' 左右分栏（左固定 + 6px 可拖拽分隔条 + 右自适应）。
    ''' 分隔条拖动时只改第一列宽度，右侧继续 Percent 100 自动吃掉剩余空间。
    ''' </summary>
    Public Function SplitTable(left As Control, right As Control, leftWidth As Integer) As TableLayoutPanel
        Dim t As New TableLayoutPanel()
        t.Dock = DockStyle.Fill
        t.ColumnCount = 3
        t.RowCount = 1
        t.BackColor = Theme.Deep
        Dim start As Integer = If(leftWidth > 0, leftWidth, 420)
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, start))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 6))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        left.Dock = DockStyle.Fill
        right.Dock = DockStyle.Fill

        Dim sp As New OreSplitter()
        sp.Dock = DockStyle.Fill
        sp.TargetWidth = start
        sp.MinTargetWidth = 300
        ' 上限在拖动时按表格当前宽度实时算，这里先给个宽裕值，避免布局早期被误钳制
        sp.MaxTargetWidth = 4000
        AddHandler sp.Resizing, Sub(w As Integer)
                                    Dim maxW As Integer = Math.Max(320, t.ClientSize.Width - 380)
                                    If w > maxW Then w = maxW
                                    t.ColumnStyles(0).Width = w
                                    sp.TargetWidth = w
                                End Sub

        t.Controls.Add(left, 0, 0)
        t.Controls.Add(sp, 1, 0)
        t.Controls.Add(right, 2, 0)
        Return t
    End Function

    ''' <summary>把一组按钮水平排进一个 Dock 面板。</summary>
    Public Function ButtonRow(ParamArray buttons As Control()) As FlowLayoutPanel
        Dim p As New FlowLayoutPanel()
        p.Dock = DockStyle.Top
        p.AutoSize = True
        p.FlowDirection = FlowDirection.LeftToRight
        p.WrapContents = True
        p.BackColor = Theme.Deep
        p.ForeColor = Theme.TextDim
        p.Padding = New Padding(0, 4, 0, 8)
        For Each b As Control In buttons
            b.Margin = New Padding(0, 4, 8, 4)
            p.Controls.Add(b)
        Next
        Return p
    End Function

    ''' <summary>
    ''' 抓下来的帮助正文是一整段（innerText 丢了换行），直接塞进文本框就是一条长龙。
    ''' 这里按句号/分号重排成段落，再按字宽硬折行，保证任何控件里都能读。
    ''' </summary>
    Public Function WrapText(text As String, Optional columns As Integer = 96) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Dim sb As New System.Text.StringBuilder()
        Dim line As New System.Text.StringBuilder()
        Dim i As Integer = 0
        While i < text.Length
            Dim ch As Char = text(i)
            If ch = ControlChars.Cr Then
                i += 1
                Continue While
            End If
            If ch = ControlChars.Lf Then
                sb.AppendLine(line.ToString().TrimEnd())
                line.Clear()
                i += 1
                Continue While
            End If
            line.Append(ch)
            Dim isBreak As Boolean = (ch = "。"c OrElse ch = "！"c OrElse ch = "？"c OrElse ch = "；"c)
            If isBreak AndAlso line.Length >= columns Then
                sb.AppendLine(line.ToString().TrimEnd())
                line.Clear()
            ElseIf line.Length >= columns + 24 Then
                ' 长时间没遇到句号也不能无限长，兜底硬折
                sb.AppendLine(line.ToString().TrimEnd())
                line.Clear()
            End If
            i += 1
        End While
        If line.Length > 0 Then sb.Append(line.ToString().TrimEnd())
        Return sb.ToString()
    End Function

End Module
