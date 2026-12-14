' 开发用：把窗口控件树（类型 / 文本 / Bounds / Dock / 背景色）导成文本，
' 便于核对自绘深色控件有没有漏设背景（环境变量 MCD_UI_DUMP=1 时由 MainForm 调用）。
Imports System
Imports System.IO
Imports System.Text
Imports System.Windows.Forms

Friend Module UiDump

    Public Sub Dump(root As Control, filePath As String)
        Dim sb As New StringBuilder()
        Walk(root, 0, sb)
        File.WriteAllText(filePath, sb.ToString(), New UTF8Encoding(False))
    End Sub

    Private Sub Walk(c As Control, depth As Integer, sb As StringBuilder)
        Dim text As String = c.Text
        If text Is Nothing Then text = ""
        If text.Length > 40 Then text = text.Substring(0, 40) & "…"
        text = text.Replace(vbCr, " ").Replace(vbLf, " ")
        sb.Append(New String(" "c, depth * 2))
        sb.Append(c.GetType().Name).Append(" [").Append(text).Append("] ")
        sb.Append("bounds=").Append(c.Bounds.ToString())
        sb.Append(" dock=").Append(c.Dock.ToString())
        sb.Append(" back=#").Append(c.BackColor.ToArgb().ToString("X8"))
        sb.Append(" fore=#").Append(c.ForeColor.ToArgb().ToString("X8"))
        sb.Append(" visible=").Append(c.Visible.ToString())
        sb.AppendLine()
        For Each child As Control In c.Controls
            Walk(child, depth + 1, sb)
        Next
    End Sub

End Module
