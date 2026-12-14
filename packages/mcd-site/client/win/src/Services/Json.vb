' 轻量 JSON 与日志工具。System.Web.Script.Serialization 是 .NET Framework 自带的，
' 免 NuGet，编译出来的 exe 拷到任意 Win10/11 都能跑。
Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.IO
Imports System.Web.Script.Serialization

Friend Module Json

    Private ReadOnly Ser As New JavaScriptSerializer()

    Public Function Serialize(value As Object) As String
        Return Ser.Serialize(value)
    End Function

    Public Function ParseObject(text As String) As Dictionary(Of String, Object)
        If String.IsNullOrWhiteSpace(text) Then Return New Dictionary(Of String, Object)()
        Try
            Dim raw As Object = Ser.DeserializeObject(text)
            Return AsDict(raw)
        Catch ex As Exception
            Logger.Warn("JSON 解析失败：" & ex.Message & " / " & Left(text, 200))
            Return New Dictionary(Of String, Object)()
        End Try
    End Function

    Public Function ParseObjectList(text As String) As List(Of Dictionary(Of String, Object))
        Dim result As New List(Of Dictionary(Of String, Object))()
        If String.IsNullOrWhiteSpace(text) Then Return result
        Try
            For Each item As Object In AsList(Ser.DeserializeObject(text))
                result.Add(AsDict(item))
            Next
        Catch ex As Exception
            Logger.Warn("JSON 数组解析失败：" & ex.Message & " / " & Left(text, 200))
        End Try
        Return result
    End Function

    Public Function AsDict(value As Object) As Dictionary(Of String, Object)
        Dim d As Dictionary(Of String, Object) = TryCast(value, Dictionary(Of String, Object))
        If d IsNot Nothing Then Return d
        Return New Dictionary(Of String, Object)()
    End Function

    Public Function AsList(value As Object) As List(Of Object)
        Dim result As New List(Of Object)()
        If value Is Nothing Then Return result
        If TypeOf value Is Object() Then
            For Each o As Object In DirectCast(value, Object())
                result.Add(o)
            Next
        ElseIf TypeOf value Is ArrayList Then
            For Each o As Object In DirectCast(value, ArrayList)
                result.Add(o)
            Next
        ElseIf TypeOf value Is IEnumerable AndAlso Not TypeOf value Is String Then
            For Each o As Object In DirectCast(value, IEnumerable)
                result.Add(o)
            Next
        Else
            result.Add(value)
        End If
        Return result
    End Function

    Public Function Child(d As Dictionary(Of String, Object), key As String) As Dictionary(Of String, Object)
        If d Is Nothing OrElse Not d.ContainsKey(key) Then Return New Dictionary(Of String, Object)()
        Return AsDict(d(key))
    End Function

    Public Function Children(d As Dictionary(Of String, Object), key As String) As List(Of Dictionary(Of String, Object))
        Dim result As New List(Of Dictionary(Of String, Object))()
        If d Is Nothing OrElse Not d.ContainsKey(key) Then Return result
        For Each o As Object In AsList(d(key))
            result.Add(AsDict(o))
        Next
        Return result
    End Function

    ''' <summary>取原始数组（元素可能是 String 也可能是 Dictionary，arguments 这种混排用）。</summary>
    Public Function RawList(d As Dictionary(Of String, Object), key As String) As List(Of Object)
        If d Is Nothing OrElse Not d.ContainsKey(key) Then Return New List(Of Object)()
        Return AsList(d(key))
    End Function

    Public Function Str(d As Dictionary(Of String, Object), key As String) As String
        If d Is Nothing OrElse Not d.ContainsKey(key) OrElse d(key) Is Nothing Then Return ""
        Return Convert.ToString(d(key))
    End Function

    Public Function Lng(d As Dictionary(Of String, Object), key As String) As Long
        If d Is Nothing OrElse Not d.ContainsKey(key) OrElse d(key) Is Nothing Then Return 0
        Dim v As Long = 0
        If Long.TryParse(Convert.ToString(d(key)), v) Then Return v
        Return 0
    End Function

    Public Function Int(d As Dictionary(Of String, Object), key As String) As Integer
        Return CInt(Lng(d, key))
    End Function

    Public Function Bool(d As Dictionary(Of String, Object), key As String) As Boolean
        If d Is Nothing OrElse Not d.ContainsKey(key) OrElse d(key) Is Nothing Then Return False
        Try
            Return Convert.ToBoolean(d(key))
        Catch
            Return Convert.ToString(d(key)) = "1"
        End Try
    End Function

    ''' <summary>把字符串塞进 PowerShell 单引号字面量：单引号翻倍即可，杜绝命令注入。</summary>
    Public Function PsQuote(value As String) As String
        Return "'" & value.Replace("'", "''") & "'"
    End Function

    Private Function Left(text As String, n As Integer) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Return If(text.Length <= n, text, text.Substring(0, n))
    End Function

End Module


Friend Module Logger

    Private ReadOnly Gate As New Object()

    Public Event LineWritten(message As String)

    Public Sub Info(message As String)
        Write("INFO ", message)
    End Sub

    Public Sub Warn(message As String)
        Write("WARN ", message)
    End Sub

    Public Sub [Error](message As String, Optional ex As Exception = Nothing)
        Write("ERROR", message & If(ex Is Nothing, "", " :: " & ex.ToString()))
    End Sub

    Private Sub Write(level As String, message As String)
        Dim line As String = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & " [" & level & "] " & message
        Try
            SyncLock Gate
                If Not Directory.Exists(AppConfig.LogsDir) Then Directory.CreateDirectory(AppConfig.LogsDir)
                File.AppendAllText(AppConfig.LogFile, line & Environment.NewLine, System.Text.Encoding.UTF8)
            End SyncLock
        Catch
        End Try
        Try
            RaiseEvent LineWritten(line)
        Catch
        End Try
    End Sub

End Module
