' 知识库：读取 resources/help.json（sync-help.mjs 用 Edge CDP 从 mcappx.com 抓的
' 4 个页面全文 + help.overlay.json 人工整理的可执行修复方案）。
' 抓站失败时也有内嵌资源兜底，客户端仍能给出建议。
Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text

Friend NotInheritable Class HelpKnowledge

    Public Shared ReadOnly Solutions As New List(Of SolutionItem)()
    Public Shared ReadOnly Checks As New List(Of CheckItem)()
    Public Shared ReadOnly Guides As New Dictionary(Of String, Dictionary(Of String, Object))()
    Public Shared ReadOnly Sections As New List(Of Dictionary(Of String, Object))()
    Public Shared Property RawText As String = ""
    Public Shared Property ScrapedAt As String = ""
    Public Shared Property SourceUrls As New List(Of String)()

    Private Sub New()
    End Sub

    Public Shared Sub Load()
        Solutions.Clear()
        Checks.Clear()
        Guides.Clear()
        Sections.Clear()
        Dim text As String = AppConfig.ReadResource("help.json", "MCDownload.help.json")
        If String.IsNullOrWhiteSpace(text) Then
            Logger.Warn("help.json 缺失，修复建议将只使用内置兜底")
            Return
        End If
        Dim root As Dictionary(Of String, Object) = Json.ParseObject(text)
        RawText = Json.Str(root, "rawText")
        ScrapedAt = Json.Str(root, "scrapedAt")
        For Each u As Object In Json.AsList(If(root.ContainsKey("source"), root("source"), Nothing))
            SourceUrls.Add(Convert.ToString(u))
        Next
        For Each s As Dictionary(Of String, Object) In Json.Children(root, "sections")
            Sections.Add(s)
        Next
        For Each s As Dictionary(Of String, Object) In Json.Children(root, "solutions")
            Dim item As New SolutionItem()
            item.Id = Json.Str(s, "id")
            item.Title = Json.Str(s, "title")
            item.Summary = Json.Str(s, "summary")
            item.Build = Json.Str(s, "build")
            item.Severity = Json.Str(s, "severity")
            For Each v As Object In Json.AsList(If(s.ContainsKey("codes"), s("codes"), Nothing))
                item.Codes.Add(Convert.ToString(v).ToUpperInvariant())
            Next
            For Each v As Object In Json.AsList(If(s.ContainsKey("keywords"), s("keywords"), Nothing))
                item.Keywords.Add(Convert.ToString(v))
            Next
            For Each v As Object In Json.AsList(If(s.ContainsKey("steps"), s("steps"), Nothing))
                item.Steps.Add(Convert.ToString(v))
            Next
            For Each v As Object In Json.AsList(If(s.ContainsKey("attachments"), s("attachments"), Nothing))
                item.Attachments.Add(Convert.ToString(v))
            Next
            Solutions.Add(item)
        Next
        Dim guidesRaw As Dictionary(Of String, Object) = Json.Child(root, "installGuides")
        For Each kv As KeyValuePair(Of String, Object) In guidesRaw
            Guides(kv.Key) = Json.AsDict(kv.Value)
        Next
        For Each c As Dictionary(Of String, Object) In Json.Children(root, "checks")
            Dim item As New CheckItem()
            item.Key = Json.Str(c, "key")
            item.Title = Json.Str(c, "title")
            item.Fix = Json.Str(c, "fix")
            For Each v As Object In Json.AsList(If(c.ContainsKey("attachments"), c("attachments"), Nothing))
                item.Attachments.Add(Convert.ToString(v))
            Next
            Checks.Add(item)
        Next
        Logger.Info("知识库载入：" & Solutions.Count.ToString() & " 条方案 / " & Checks.Count.ToString() &
                    " 项自检 / " & Sections.Count.ToString() & " 段原文")
    End Sub

    ''' <summary>把 0x800700B 与 0x0800700B 这类不同写法归一成数值比较。</summary>
    Private Shared Function CodeValue(code As String) As Long
        If String.IsNullOrEmpty(code) Then Return -1
        Dim s As String = code.Trim().ToUpperInvariant().Replace("0X", "").Replace(" ", "")
        Dim v As Long = 0
        If Long.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, v) Then Return v
        Return -1
    End Function

    Private Shared Function ExtractCodes(text As String) As List(Of Long)
        Dim result As New List(Of Long)()
        If String.IsNullOrEmpty(text) Then Return result
        Dim upper As String = text.ToUpperInvariant()
        Dim i As Integer = 0
        While i < upper.Length - 2
            If upper.Substring(i, 2) = "0X" Then
                Dim j As Integer = i + 2
                While j < upper.Length AndAlso Uri.IsHexDigit(upper(j))
                    j += 1
                End While
                If j > i + 2 Then
                    Dim v As Long = CodeValue(upper.Substring(i, j - i))
                    If v >= 0 AndAlso Not result.Contains(v) Then result.Add(v)
                End If
                i = j
            Else
                i += 1
            End If
        End While
        Return result
    End Function

    ''' <summary>从安装/启动输出里找错误码，命不中再按关键词找症状方案。</summary>
    Public Shared Function FindByText(text As String) As List(Of String)
        Dim ids As New List(Of String)()
        If String.IsNullOrWhiteSpace(text) Then Return ids
        Dim codes As List(Of Long) = ExtractCodes(text)
        For Each s As SolutionItem In Solutions
            For Each c As String In s.Codes
                Dim v As Long = CodeValue(c)
                If v >= 0 AndAlso codes.Contains(v) Then
                    If Not ids.Contains(s.Id) Then ids.Add(s.Id)
                    Exit For
                End If
            Next
        Next
        If ids.Count = 0 Then
            For Each s As SolutionItem In Solutions
                For Each k As String In s.Keywords
                    If k <> "" AndAlso text.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0 Then
                        If Not ids.Contains(s.Id) Then ids.Add(s.Id)
                        Exit For
                    End If
                Next
                If ids.Count >= 4 Then Exit For
            Next
        End If
        Return ids
    End Function

    Public Shared Function Find(query As String) As List(Of SolutionItem)
        Dim result As New List(Of SolutionItem)()
        If String.IsNullOrWhiteSpace(query) Then Return result
        Dim q As String = query.Trim()
        Dim byText As List(Of String) = FindByText(q)
        For Each s As SolutionItem In Solutions
            If byText.Contains(s.Id) Then
                result.Add(s)
                Continue For
            End If
            Dim hit As Boolean = s.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                s.Summary.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                s.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
            If Not hit Then
                For Each k As String In s.Keywords
                    If k.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 Then hit = True : Exit For
                Next
            End If
            If Not hit Then
                For Each st As String In s.Steps
                    If st.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 Then hit = True : Exit For
                Next
            End If
            If hit Then result.Add(s)
        Next
        ' 错误码精确命中的排前面
        result.Sort(Function(a, b) If(byText.Contains(a.Id), 0, 1).CompareTo(If(byText.Contains(b.Id), 0, 1)))
        Return result
    End Function

    Public Shared Function GetById(id As String) As SolutionItem
        For Each s As SolutionItem In Solutions
            If s.Id = id Then Return s
        Next
        Return Nothing
    End Function

    Public Shared Function GetSolutions(ids As List(Of String)) As List(Of SolutionItem)
        Dim result As New List(Of SolutionItem)()
        For Each id As String In ids
            Dim s As SolutionItem = GetById(id)
            If s IsNot Nothing Then result.Add(s)
        Next
        Return result
    End Function

    ''' <summary>把 GDK/UWP 安装指引渲染成可阅读的纯文本（安装指引页用）。</summary>
    Public Shared Function RenderGuide(key As String) As String
        If Not Guides.ContainsKey(key) Then Return "没有找到这份安装指引。"
        Dim g As Dictionary(Of String, Object) = Guides(key)
        Dim sb As New StringBuilder()
        sb.AppendLine(Json.Str(g, "title")).AppendLine()
        sb.AppendLine(Json.Str(g, "intro")).AppendLine()
        sb.AppendLine("【前置条件】")
        For Each v As Object In Json.AsList(If(g.ContainsKey("requirements"), g("requirements"), Nothing))
            sb.AppendLine("  · " & Convert.ToString(v))
        Next
        sb.AppendLine().AppendLine("【参数 / 操作】")
        For Each a As Object In Json.AsList(If(g.ContainsKey("args"), g("args"), Nothing))
            Dim d As Dictionary(Of String, Object) = Json.AsDict(a)
            sb.AppendLine("  " & Json.Str(d, "flag"))
            sb.AppendLine("      " & Json.Str(d, "label") & "：" & Json.Str(d, "desc"))
        Next
        sb.AppendLine().AppendLine("【示例】")
        For Each v As Object In Json.AsList(If(g.ContainsKey("examples"), g("examples"), Nothing))
            sb.AppendLine("  " & Convert.ToString(v))
        Next
        sb.AppendLine().AppendLine("【注意】")
        For Each v As Object In Json.AsList(If(g.ContainsKey("notes"), g("notes"), Nothing))
            sb.AppendLine("  · " & Convert.ToString(v))
        Next
        Return sb.ToString()
    End Function

End Class
