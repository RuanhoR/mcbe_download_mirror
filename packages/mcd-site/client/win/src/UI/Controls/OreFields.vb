' OreUI Textfield / Dropdown / Progress Bar：深色凹陷输入框、2px 焦点环、方块进度条。
Imports System
Imports System.Drawing
Imports System.Windows.Forms

''' <summary>输入框的圆角外框：自己画底和边，里面放原生 TextBox（去边框）。</summary>
Friend Class OreInputFrame
    Inherits Panel

    Private _edge As Color = Theme.Divider

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
        Me.Padding = New Padding(3)
        Me.BackColor = Theme.Sunken
    End Sub

    Public Property EdgeColor As Color
        Get
            Return _edge
        End Get
        Set(value As Color)
            If _edge <> value Then
                _edge = value
                Invalidate()
            End If
        End Set
    End Property

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Theme.Fill(e.Graphics, Me.ClientRectangle, Theme.Backdrop(Me))
        Theme.FillRound(e.Graphics, Me.ClientRectangle, Theme.Sunken, Theme.RadiusSmall)
        Theme.RoundBorder(e.Graphics, Me.ClientRectangle, _edge, Theme.RadiusSmall, 2)
    End Sub
End Class

Friend Class OreTextField
    Inherits Panel

    Private ReadOnly _label As New Label()
    Private ReadOnly _frame As New OreInputFrame()
    Private ReadOnly _box As New TextBox()

    Public Shadows Event TextChanged(sender As Object, e As EventArgs)

    ''' <summary>按回车：搜索框这类「输入完直接查」的场景用。</summary>
    Public Event EnterPressed As EventHandler

    Public Property LabelText As String
        Get
            Return _label.Text
        End Get
        Set(value As String)
            _label.Text = value
        End Set
    End Property

    Public Property TextValue As String
        Get
            Return _box.Text
        End Get
        Set(value As String)
            _box.Text = value
        End Set
    End Property

    Public Property UsePassword As Boolean
        Get
            Return _box.UseSystemPasswordChar
        End Get
        Set(value As Boolean)
            _box.UseSystemPasswordChar = value
        End Set
    End Property

    Public Property IsReadOnly As Boolean
        Get
            Return _box.ReadOnly
        End Get
        Set(value As Boolean)
            _box.ReadOnly = value
            _box.BackColor = If(value, Theme.Deep, Theme.Sunken)
        End Set
    End Property

    Public Sub New()
        Me.BackColor = Theme.Deep
        Me.Height = 66
        Me.Font = Theme.BodyFont
        _label.Dock = DockStyle.Top
        _label.Height = 22
        _label.ForeColor = Theme.TextDim
        _label.Font = Theme.SmallFont
        _label.TextAlign = ContentAlignment.MiddleLeft
        _frame.Dock = DockStyle.Fill
        _frame.Padding = New Padding(4)
        _box.Dock = DockStyle.Fill
        _box.BorderStyle = BorderStyle.None
        _box.BackColor = Theme.Sunken
        _box.Margin = New Padding(0)
        _box.ForeColor = Theme.Text
        _box.Font = Theme.BodyFont
        _frame.Controls.Add(_box)
        Me.Controls.Add(_frame)
        Me.Controls.Add(_label)
        AddHandler _box.TextChanged, Sub(s As Object, ev As EventArgs)
                                         RaiseEvent TextChanged(Me, EventArgs.Empty)
                                     End Sub
        AddHandler _box.KeyDown, Sub(s As Object, ev As KeyEventArgs)
                                    If ev.KeyCode = Keys.Enter Then
                                        ev.SuppressKeyPress = True
                                        RaiseEvent EnterPressed(Me, EventArgs.Empty)
                                    End If
                                End Sub
        AddHandler _box.Enter, Sub(s As Object, ev As EventArgs)
                                   _frame.EdgeColor = Theme.PrimaryLight
                               End Sub
        AddHandler _box.Leave, Sub(s As Object, ev As EventArgs)
                                   _frame.EdgeColor = Theme.Divider
                               End Sub
    End Sub

    Public Overrides Function ToString() As String
        Return _box.Text
    End Function
End Class


Friend Class OreCombo
    Inherits ComboBox

    Public Sub New()
        Me.DrawMode = DrawMode.OwnerDrawFixed
        Me.DropDownStyle = ComboBoxStyle.DropDownList
        Me.FlatStyle = FlatStyle.Flat
        Me.BackColor = Theme.Sunken
        Me.ForeColor = Theme.Text
        Me.Font = Theme.BodyFont
        Me.ItemHeight = 24
        Me.Height = 30
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        ' Win10 上 ComboBox 默认是白色块，挂 DarkMode_CFD 才会画深色底和深色下拉
        Theme.DarkTheme(Me.Handle, "DarkMode_CFD")
    End Sub

    Protected Overrides Sub OnDrawItem(e As DrawItemEventArgs)
        e.DrawBackground()
        Dim selected As Boolean = (e.State And DrawItemState.Selected) = DrawItemState.Selected
        Dim bg As Color = If(selected, Theme.Primary, Theme.Sunken)
        Using b As New SolidBrush(bg)
            e.Graphics.FillRectangle(b, e.Bounds)
        End Using
        Dim text As String = If(e.Index >= 0 AndAlso e.Index < Me.Items.Count, Me.Items(e.Index).ToString(), "")
        TextRenderer.DrawText(e.Graphics, text, Me.Font,
                              New Rectangle(e.Bounds.Left + 6, e.Bounds.Top, e.Bounds.Width - 6, e.Bounds.Height),
                              If(selected, Theme.Text, Theme.TextDim),
                              TextFormatFlags.Left Or TextFormatFlags.VerticalCenter)
        e.DrawFocusRectangle()
    End Sub
End Class


''' <summary>Progress Bar：2px 边框 + 内缩填充 + 下方状态文字（--ore-progress-bar-*）。</summary>
Friend Class OreProgress
    Inherits Control

    Private _value As Integer = 0
    Private _caption As String = ""

    Public Property Value As Integer
        Get
            Return _value
        End Get
        Set(value As Integer)
            _value = Math.Max(0, Math.Min(100, value))
            Invalidate()
        End Set
    End Property

    Public Property Caption As String
        Get
            Return _caption
        End Get
        Set(value As String)
            _caption = value
            Invalidate()
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
        Me.Height = 40
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.TextDim
        Me.Font = Theme.SmallFont
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        Theme.Fill(g, Me.ClientRectangle, Theme.Deep)
        Dim bar As New Rectangle(0, 0, Me.Width, 16)
        Theme.Fill(g, bar, Theme.Deep)
        Theme.PixelBorder(g, bar, Theme.Border, Theme.Unit)
        Dim inner As New Rectangle(Theme.Unit, Theme.Unit, bar.Width - Theme.Unit * 2, bar.Height - Theme.Unit * 2)
        Dim fillWidth As Integer = CInt((inner.Width - Theme.Unit * 2) * _value / 100.0)
        If fillWidth > 0 Then
            Theme.Fill(g, New Rectangle(inner.Left + Theme.Unit, inner.Top + Theme.Unit, fillWidth, inner.Height - Theme.Unit * 2), Theme.Primary)
        End If
        Dim text As String = If(_caption = "", _value.ToString() & "%", _caption)
        Theme.DrawText(g, text, Me.Font, Theme.TextDim,
                       New Rectangle(0, 18, Me.Width, Me.Height - 18),
                       TextFormatFlags.Left Or TextFormatFlags.VerticalCenter)
    End Sub
End Class
