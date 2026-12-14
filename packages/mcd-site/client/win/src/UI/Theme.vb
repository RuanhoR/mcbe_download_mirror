' OreUI 主题令牌与绘制工具。
'
' 参考：https://katorly.dev/OreUI/zh-CN/docs/ 及 oreui-web/styles.css 的 :root 变量。
' 关键特征：--ore-size-unit = 2px（一切边框/高光都是 2 的倍数）、直角无圆角、
' --ore-color-neutral-surface-* 深色中性面、--ore-color-primary-background = #3c8527、
' 按钮 = 2px 黑边 + 2px 顶部高光 + 4px 底部阴影 + 按下时面下移 4px。
Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Friend Module Theme

    Public ReadOnly Unit As Integer = 2

    Public Border As Color = Color.FromArgb(&H1E, &H1E, &H1F)      ' gray-100 / --ore-color-border
    Public Deep As Color = Color.FromArgb(&H1E, &H1E, &H1F)        ' neutral-surface-deep
    Public Sunken As Color = Color.FromArgb(&H24, &H24, &H25)      ' gray-90 / surface-sunken
    Public Raised As Color = Color.FromArgb(&H31, &H32, &H33)      ' gray-80 / surface-raised
    Public Surface As Color = Color.FromArgb(&H48, &H49, &H4A)     ' gray-70 / surface
    Public Divider As Color = Color.FromArgb(&H58, &H58, &H5A)     ' gray-60

    Public Text As Color = Color.FromArgb(&HFF, &HFF, &HFF)        ' --ore-color-foreground
    Public TextDim As Color = Color.FromArgb(&HD0, &HD1, &HD4)     ' gray-30
    Public TextDimmer As Color = Color.FromArgb(&HB1, &HB2, &HB5)  ' gray-40

    Public Primary As Color = Color.FromArgb(&H3C, &H85, &H27)     ' green-50
    Public PrimaryHover As Color = Color.FromArgb(&H52, &HA5, &H35) ' green-40
    Public PrimaryPressed As Color = Color.FromArgb(&H2A, &H64, &H1C) ' green-60
    Public PrimaryShadow As Color = Color.FromArgb(&H1D, &H4D, &H13) ' green-70
    Public PrimaryHighlight As Color = Color.FromArgb(&H63, &H9D, &H52) ' primary + 20% white
    Public PrimaryLight As Color = Color.FromArgb(&HA0, &HE0, &H81) ' green-10

    Public Secondary As Color = Color.FromArgb(&HD0, &HD1, &HD4)   ' gray-30
    Public SecondaryHover As Color = Color.FromArgb(&HF4, &HF6, &HF9) ' gray-10
    Public SecondaryPressed As Color = Color.FromArgb(&HB1, &HB2, &HB5) ' gray-40
    Public SecondaryShadow As Color = Divider

    Public Destructive As Color = Color.FromArgb(&HCA, &H36, &H36) ' red-50
    Public DestructiveHover As Color = Color.FromArgb(&HD5, &H42, &H42)
    Public DestructiveShadow As Color = Color.FromArgb(&H99, &H0F, &H0F)
    Public InfoBlue As Color = Color.FromArgb(&H2E, &H6B, &HE5)    ' blue-20
    Public InfoBlueLight As Color = Color.FromArgb(&H8C, &HB3, &HFF)
    Public Gold As Color = Color.FromArgb(&HE5, &HC3, &H17)        ' yellow-20
    ' Preview / 快照类标签固定用紫色，不随主题强调色变（语义色，和主色区分开）
    Public Purple As Color = Color.FromArgb(&H8B, &H5C, &HF6)      ' violet-500
    Public PurpleLight As Color = Color.FromArgb(&HB3, &H8B, &HFF)

    Public Disabled As Color = Color.FromArgb(&H8C, &H8D, &H90)    ' gray-50
    Public DisabledText As Color = Color.FromArgb(&H48, &H49, &H4A)

    Private ReadOnly _body As New Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point)
    Private ReadOnly _bodyBold As New Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point)
    Private ReadOnly _title As New Font("Microsoft YaHei UI", 17.0F, FontStyle.Bold, GraphicsUnit.Point)
    Private ReadOnly _h1 As New Font("Microsoft YaHei UI", 20.0F, FontStyle.Bold, GraphicsUnit.Point)
    Private ReadOnly _h2 As New Font("Microsoft YaHei UI", 12.0F, FontStyle.Bold, GraphicsUnit.Point)
    Private ReadOnly _small As New Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point)
    Private ReadOnly _mono As New Font("Consolas", 9.0F, FontStyle.Regular, GraphicsUnit.Point)

    Public ReadOnly Property BodyFont As Font
        Get
            Return _body
        End Get
    End Property
    Public ReadOnly Property BoldFont As Font
        Get
            Return _bodyBold
        End Get
    End Property
    Public ReadOnly Property TitleFont As Font
        Get
            Return _title
        End Get
    End Property
    Public ReadOnly Property H1Font As Font
        Get
            Return _h1
        End Get
    End Property
    Public ReadOnly Property H2Font As Font
        Get
            Return _h2
        End Get
    End Property
    Public ReadOnly Property SmallFont As Font
        Get
            Return _small
        End Get
    End Property
    Public ReadOnly Property MonoFont As Font
        Get
            Return _mono
        End Get
    End Property

    ''' <summary>2px 像素边框：WinForms 的 DrawRectangle 会往内缩，这里手工填四条边。</summary>
    Public Sub PixelBorder(g As Graphics, r As Rectangle, c As Color, Optional thickness As Integer = 2)
        Using b As New SolidBrush(c)
            g.FillRectangle(b, New Rectangle(r.Left, r.Top, r.Width, thickness))
            g.FillRectangle(b, New Rectangle(r.Left, r.Bottom - thickness, r.Width, thickness))
            g.FillRectangle(b, New Rectangle(r.Left, r.Top, thickness, r.Height))
            g.FillRectangle(b, New Rectangle(r.Right - thickness, r.Top, thickness, r.Height))
        End Using
    End Sub

    ' ---- 圆角绘制（现代一点的观感：卡片 10px、控件 6px）----
    Public ReadOnly RadiusSmall As Integer = 4
    Public ReadOnly Radius As Integer = 6
    Public ReadOnly RadiusCard As Integer = 10

    ''' <summary>圆角控件的「背板」色：先铺父容器底色，再画圆角形状，四角才不会露方块。</summary>
    Public Function Backdrop(c As Control) As Color
        Try
            If c IsNot Nothing AndAlso c.Parent IsNot Nothing Then Return c.Parent.BackColor
        Catch
        End Try
        Return Deep
    End Function

    ''' <summary>圆角矩形路径。</summary>
    Public Function RoundRect(r As Rectangle, radius As Integer) As GraphicsPath
        Dim p As New GraphicsPath()
        Dim d As Integer = Math.Max(0, Math.Min(radius * 2, Math.Min(r.Width, r.Height)))
        If d <= 0 Then
            p.AddRectangle(r)
            Return p
        End If
        p.AddArc(r.Left, r.Top, d, d, 180, 90)
        p.AddArc(r.Right - d - 1, r.Top, d, d, 270, 90)
        p.AddArc(r.Right - d - 1, r.Bottom - d - 1, d, d, 0, 90)
        p.AddArc(r.Left, r.Bottom - d - 1, d, d, 90, 90)
        p.CloseFigure()
        Return p
    End Function

    ''' <summary>填充圆角矩形。</summary>
    Public Sub FillRound(g As Graphics, r As Rectangle, c As Color, Optional radius As Integer = 6)
        If r.Width <= 0 OrElse r.Height <= 0 Then Return
        Dim old As GraphicsState = g.Save()
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path As GraphicsPath = RoundRect(r, radius), b As New SolidBrush(c)
            g.FillPath(b, path)
        End Using
        g.Restore(old)
    End Sub

    ''' <summary>画圆角边框（抗锯齿，线宽 2）。</summary>
    Public Sub RoundBorder(g As Graphics, r As Rectangle, c As Color, Optional radius As Integer = 6, Optional thickness As Integer = 2)
        If r.Width <= 0 OrElse r.Height <= 0 Then Return
        Dim old As GraphicsState = g.Save()
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim inner As New Rectangle(r.Left + thickness \ 2, r.Top + thickness \ 2,
                                   r.Width - thickness, r.Height - thickness)
        Using path As GraphicsPath = RoundRect(inner, radius), p As New Pen(c, thickness)
            g.DrawPath(p, path)
        End Using
        g.Restore(old)
    End Sub

    Public Sub Fill(g As Graphics, r As Rectangle, c As Color)
        Using b As New SolidBrush(c)
            g.FillRectangle(b, r)
        End Using
    End Sub

    ''' <summary>OreUI 卡片：深色面 + 2px 边框 + 顶部 2px 高光。</summary>
    Public Sub Card(g As Graphics, r As Rectangle, Optional back As Color = Nothing)
        Dim bg As Color = If(back.IsEmpty, Raised, back)
        FillRound(g, r, bg, RadiusCard)
        RoundBorder(g, r, Border, RadiusCard, 2)
    End Sub

    Public Sub DrawText(g As Graphics, text As String, f As Font, c As Color, r As Rectangle,
                        Optional align As TextFormatFlags = TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
        TextRenderer.DrawText(g, text, f, r, c, align)
    End Sub

    ''' <summary>根据底色亮暗自动选黑/白文字，浅灰按钮上才不会出现白字看不清。</summary>
    Public Function ContrastOn(back As Color) As Color
        Dim lum As Double = (0.299 * back.R + 0.587 * back.G + 0.114 * back.B) / 255.0
        Return If(lum > 0.62, Color.FromArgb(&H1B, &H1B, &H1F), Color.White)
    End Function

    ''' <summary>颜色线性混合：t 会被钳到 0~1，并对 NaN/Inf 兜底，避免 CInt 溢出。</summary>
    Public Function Mix(a As Color, b As Color, t As Double) As Color
        Try
            Dim tt As Double = t
            If Double.IsNaN(tt) OrElse Double.IsInfinity(tt) Then tt = 0
            If tt < 0 Then tt = 0
            If tt > 1 Then tt = 1
            Return Color.FromArgb(MixChannel(a.R, b.R, tt), MixChannel(a.G, b.G, tt), MixChannel(a.B, b.B, tt))
        Catch ex As Exception
            Logger.Warn("颜色混合失败 a=" & a.ToString() & " b=" & b.ToString() & " t=" & t.ToString() & " · " & ex.Message)
            Return a
        End Try
    End Function

    Private Function MixChannel(x As Integer, y As Integer, t As Double) As Integer
        Dim v As Double = x + (y - x) * t
        If v <= 0 Then Return 0
        If v >= 255 Then Return 255
        Return CInt(Math.Round(v))
    End Function

    ' ---- 让原生滚动条也跟着深色走 ----
    ' WinForms 自带的 ScrollableControl 滚动条由系统绘制（默认浅灰），在深色界面里
    ' 就是最扎眼的那几根白条。启用窗口级沉浸式深色 + 给控件挂 DarkMode 主题，
    ' 系统会把滚动条/下拉箭头换成深色；不支持的系统会自动忽略，不会报错。
    Private Declare Auto Function SetWindowTheme Lib "uxtheme.dll" (
        hWnd As IntPtr, pszSubAppName As String, pszSubIdList As String) As Integer
    Private Declare Auto Function DwmSetWindowAttribute Lib "dwmapi.dll" (
        hWnd As IntPtr, dwAttribute As Integer, ByRef pvAttribute As Integer, cbAttribute As Integer) As Integer
    ' Win10 1809+ 的未导出序号：先把整个进程切到「允许深色」，再对窗口放行，
    ' 否则 SetWindowTheme(DarkMode_Explorer) 对滚动条无效。
    Private Declare Auto Function SetPreferredAppMode Lib "uxtheme.dll" Alias "#135" (mode As Integer) As Integer
    Private Declare Auto Function AllowDarkModeForWindow Lib "uxtheme.dll" Alias "#133" (
        hWnd As IntPtr, allow As Boolean) As Boolean
    Private Declare Auto Function FlushMenuThemes Lib "uxtheme.dll" Alias "#136" () As Integer
    Private Declare Auto Function RefreshImmersiveColorPolicyState Lib "uxtheme.dll" Alias "#104" () As Integer
    Private Declare Auto Function FindWindowEx Lib "user32.dll" (
        parent As IntPtr, childAfter As IntPtr, className As String, windowName As String) As IntPtr

    Public Sub ApplyDarkChrome(root As Control)
        Try
            Dim enabled As Integer = 1
            Dim unused As IntPtr = root.Handle
            Try
                SetPreferredAppMode(2)              ' 2 = AllowDark
                AllowDarkModeForWindow(unused, True)
                FlushMenuThemes()
                RefreshImmersiveColorPolicyState()
            Catch
            End Try
            Try
                DwmSetWindowAttribute(unused, 20, enabled, 4)   ' DWMWA_USE_IMMERSIVE_DARK_MODE
            Catch
            End Try
            Try
                DwmSetWindowAttribute(unused, 19, enabled, 4)   ' 旧版 Win10 的属性号
            Catch
            End Try
        Catch
        End Try
        ApplyThemeTo(root)
    End Sub

    Private Sub ApplyThemeTo(c As Control)
        Try
            Dim h As IntPtr = c.Handle
            If h <> IntPtr.Zero Then
                Try
                    SetWindowTheme(h, "DarkMode_Explorer", Nothing)
                Catch
                End Try
                StyleScrollbarWindows(h)
            End If
            For Each child As Control In c.Controls
                ApplyThemeTo(child)
            Next
        Catch
        End Try
    End Sub

    ''' <summary>
    ''' ScrollableControl 的滚动条是独立子窗口（class="ScrollBar"），只给父面板挂主题不会生效。
    ''' 页面布局完成后调用一次，把已经创建出来的滚动条逐个改成深色。
    ''' </summary>
    ''' <summary>给单个控件挂深色系统主题（ComboBox 用 DarkMode_CFD 才有深色下拉与边框）。</summary>
    Public Sub DarkTheme(h As IntPtr, appName As String)
        If h = IntPtr.Zero Then Return
        Try
            SetWindowTheme(h, appName, Nothing)
        Catch
        End Try
    End Sub

    Public Sub StyleScrollbars(root As Control)
        If root Is Nothing Then Return
        Try
            If root.IsHandleCreated Then
                StyleScrollbarWindows(root.Handle)
                SetWindowTheme(root.Handle, "DarkMode_Explorer", Nothing)
            End If
            For Each child As Control In root.Controls
                StyleScrollbars(child)
            Next
        Catch
        End Try
    End Sub

    Private Sub StyleScrollbarWindows(h As IntPtr)
        If h = IntPtr.Zero Then Return
        Try
            Dim sb As IntPtr = FindWindowEx(h, IntPtr.Zero, "ScrollBar", Nothing)
            Dim guard As Integer = 0
            While sb <> IntPtr.Zero AndAlso guard < 8
                SetWindowTheme(sb, "DarkMode_Explorer", Nothing)
                sb = FindWindowEx(h, sb, "ScrollBar", Nothing)
                guard += 1
            End While
        Catch
        End Try
    End Sub


    ' ================= 主题 =================
    ' 预设主题 + 自定义主色 + 自定义背景图。切换时先把旧色记下来，再把打开着的窗口里
    ' 每个控件的 BackColor/ForeColor 按「最近邻」映射到新调色板，这样系统控件也不会残留旧色。
    Friend Enum ThemePreset
        Dark = 0
        Blue = 1
        Green = 2
        Light = 3
        Custom = 4
    End Enum

    Public CurrentPreset As ThemePreset = ThemePreset.Dark
    Public CustomAccent As Color = Color.FromArgb(&H3C, &H85, &H27)
    Public BackgroundImagePath As String = ""

    Private ReadOnly PaletteKeys As String() = {
        "Border", "Deep", "Sunken", "Raised", "Surface", "Divider",
        "Text", "TextDim", "TextDimmer",
        "Primary", "PrimaryHover", "PrimaryPressed", "PrimaryShadow", "PrimaryHighlight", "PrimaryLight",
        "Secondary", "SecondaryHover", "SecondaryPressed", "SecondaryShadow",
        "Destructive", "DestructiveHover", "DestructiveShadow",
        "InfoBlue", "InfoBlueLight", "Gold", "Purple", "PurpleLight", "Disabled", "DisabledText"}

    Private Function Snapshot() As Dictionary(Of String, Color)
        Dim d As New Dictionary(Of String, Color)()
        For Each k As String In PaletteKeys
            d(k) = GetColor(k)
        Next
        Return d
    End Function

    Private Function GetColor(key As String) As Color
        Select Case key
            Case "Border" : Return Border
            Case "Deep" : Return Deep
            Case "Sunken" : Return Sunken
            Case "Raised" : Return Raised
            Case "Surface" : Return Surface
            Case "Divider" : Return Divider
            Case "Text" : Return Text
            Case "TextDim" : Return TextDim
            Case "TextDimmer" : Return TextDimmer
            Case "Primary" : Return Primary
            Case "PrimaryHover" : Return PrimaryHover
            Case "PrimaryPressed" : Return PrimaryPressed
            Case "PrimaryShadow" : Return PrimaryShadow
            Case "PrimaryHighlight" : Return PrimaryHighlight
            Case "PrimaryLight" : Return PrimaryLight
            Case "Secondary" : Return Secondary
            Case "SecondaryHover" : Return SecondaryHover
            Case "SecondaryPressed" : Return SecondaryPressed
            Case "SecondaryShadow" : Return SecondaryShadow
            Case "Destructive" : Return Destructive
            Case "DestructiveHover" : Return DestructiveHover
            Case "DestructiveShadow" : Return DestructiveShadow
            Case "InfoBlue" : Return InfoBlue
            Case "InfoBlueLight" : Return InfoBlueLight
            Case "Gold" : Return Gold
            Case "Purple" : Return Purple
            Case "PurpleLight" : Return PurpleLight
            Case "Disabled" : Return Disabled
            Case "DisabledText" : Return DisabledText
        End Select
        Return Color.Empty
    End Function

    Private Function Shade(c As Color, f As Double) As Color
        If f >= 1 Then
            Return Color.FromArgb(
                Math.Min(255, c.R + CInt((255 - c.R) * (f - 1))),
                Math.Min(255, c.G + CInt((255 - c.G) * (f - 1))),
                Math.Min(255, c.B + CInt((255 - c.B) * (f - 1))))
        End If
        Return Color.FromArgb(CInt(c.R * f), CInt(c.G * f), CInt(c.B * f))
    End Function

    Private Sub ApplyAccent(accent As Color)
        CustomAccent = accent
        Primary = accent
        PrimaryHover = Shade(accent, 1.22)
        PrimaryPressed = Shade(accent, 0.72)
        PrimaryShadow = Shade(accent, 0.55)
        PrimaryHighlight = Shade(accent, 1.35)
        PrimaryLight = Shade(accent, 1.75)
        InfoBlue = accent
        InfoBlueLight = PrimaryLight
    End Sub

    ''' <summary>切换主题并立刻重绘所有打开着的窗口。</summary>
    Public Sub ApplyPreset(preset As ThemePreset, Optional accent As Color = Nothing, Optional imagePath As String = "")
        Dim old As Dictionary(Of String, Color) = Snapshot()
        CurrentPreset = preset
        BackgroundImagePath = If(imagePath, "")

        Select Case preset
            Case ThemePreset.Blue, ThemePreset.Green, ThemePreset.Custom
                ApplyDarkBase()
                If preset = ThemePreset.Blue Then
                    ApplyAccent(Color.FromArgb(&H2E, &H6B, &HE5))
                ElseIf preset = ThemePreset.Green Then
                    ApplyAccent(Color.FromArgb(&H3C, &H85, &H27))
                Else
                    ApplyAccent(If(accent = Nothing OrElse accent = Color.Empty, Color.FromArgb(&H3C, &H85, &H27), accent))
                End If
            Case ThemePreset.Light
                ApplyLightBase()
                ApplyAccent(If(accent = Nothing OrElse accent = Color.Empty, Color.FromArgb(&H2E, &H6B, &HE5), accent))
            Case Else
                ApplyDarkBase()
                ApplyAccent(Color.FromArgb(&H3C, &H85, &H27))
        End Select

        RecolorOpenForms(old)
    End Sub

    Private Sub ApplyDarkBase()
        Border = Color.FromArgb(&H1E, &H1E, &H1F)
        Deep = Color.FromArgb(&H1E, &H1E, &H1F)
        Sunken = Color.FromArgb(&H24, &H24, &H25)
        Raised = Color.FromArgb(&H31, &H32, &H33)
        Surface = Color.FromArgb(&H48, &H49, &H4A)
        Divider = Color.FromArgb(&H58, &H58, &H5A)
        Text = Color.White
        TextDim = Color.FromArgb(&HD0, &HD1, &HD4)
        TextDimmer = Color.FromArgb(&HB1, &HB2, &HB5)
        Secondary = Color.FromArgb(&HD0, &HD1, &HD4)
        SecondaryHover = Color.FromArgb(&HF4, &HF6, &HF9)
        SecondaryPressed = Color.FromArgb(&HB1, &HB2, &HB5)
        SecondaryShadow = Divider
        Destructive = Color.FromArgb(&HCA, &H36, &H36)
        DestructiveHover = Color.FromArgb(&HD5, &H42, &H42)
        DestructiveShadow = Color.FromArgb(&H99, &H0F, &H0F)
        Gold = Color.FromArgb(&HE5, &HC3, &H17)
        Purple = Color.FromArgb(&H8B, &H5C, &HF6)
        PurpleLight = Color.FromArgb(&HB3, &H8B, &HFF)
        Disabled = Color.FromArgb(&H8C, &H8D, &H90)
        DisabledText = Color.FromArgb(&H48, &H49, &H4A)
    End Sub

    Private Sub ApplyLightBase()
        Border = Color.FromArgb(&HD3, &HD3, &HD8)
        Deep = Color.FromArgb(&HF5, &HF5, &HF7)
        Sunken = Color.FromArgb(&HEB, &HEB, &HEF)
        Raised = Color.White
        Surface = Color.FromArgb(&HE2, &HE2, &HE7)
        Divider = Color.FromArgb(&HC6, &HC6, &HCC)
        Text = Color.FromArgb(&H1B, &H1B, &H1F)
        TextDim = Color.FromArgb(&H3C, &H3C, &H43)
        TextDimmer = Color.FromArgb(&H6A, &H6A, &H72)
        Secondary = Color.FromArgb(&HE4, &HE4, &HE9)
        SecondaryHover = Color.FromArgb(&HD5, &HD5, &HDB)
        SecondaryPressed = Color.FromArgb(&HC6, &HC6, &HCC)
        SecondaryShadow = Color.FromArgb(&HA8, &HA8, &HB0)
        Destructive = Color.FromArgb(&HD9, &H3A, &H3A)
        DestructiveHover = Color.FromArgb(&HE4, &H4C, &H4C)
        DestructiveShadow = Color.FromArgb(&HB3, &H22, &H22)
        Gold = Color.FromArgb(&HC7, &HA5, &H00)
        ' 浅色主题下用更深的紫，白字才够对比
        Purple = Color.FromArgb(&H6D, &H28, &HD9)
        PurpleLight = Color.FromArgb(&H8B, &H5C, &HF6)
        Disabled = Color.FromArgb(&HC2, &HC2, &HC8)
        DisabledText = Color.FromArgb(&H8A, &H8A, &H92)
    End Sub

    Private Sub RecolorOpenForms(old As Dictionary(Of String, Color))
        For Each f As Form In Application.OpenForms
            If f Is Nothing Then Continue For
            RecolorControl(f, old)
            ApplyBackgroundImage(f)
            f.Invalidate(True)
        Next
    End Sub

    Private Sub ApplyBackgroundImage(f As Form)
        Try
            If CurrentPreset = ThemePreset.Custom AndAlso BackgroundImagePath <> "" AndAlso IO.File.Exists(BackgroundImagePath) Then
                Using fs As New IO.FileStream(BackgroundImagePath, IO.FileMode.Open, IO.FileAccess.Read, IO.FileShare.Read)
                    f.BackgroundImage = Image.FromStream(fs)
                End Using
                f.BackgroundImageLayout = ImageLayout.Stretch
            Else
                f.BackgroundImage = Nothing
            End If
        Catch
        End Try
    End Sub

    Private Sub RecolorControl(c As Control, old As Dictionary(Of String, Color))
        Try
            c.BackColor = MapColor(c.BackColor, old)
            c.ForeColor = MapColor(c.ForeColor, old)
            For Each child As Control In c.Controls
                RecolorControl(child, old)
            Next
        Catch
        End Try
    End Sub

    Private Function MapColor(c As Color, old As Dictionary(Of String, Color)) As Color
        If c.IsEmpty Then Return c
        For Each kv As KeyValuePair(Of String, Color) In old
            If Math.Abs(c.R - kv.Value.R) <= 6 AndAlso Math.Abs(c.G - kv.Value.G) <= 6 AndAlso Math.Abs(c.B - kv.Value.B) <= 6 Then
                Return GetColor(kv.Key)
            End If
        Next
        Return c
    End Function

End Module

