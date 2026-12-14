' MCDownload API + 移动云盘镜像直链解析。
'
' 数据链路（与 mcd-site/src/api.ts、cf-worker-api/src/routes/mcdownload.ts 一致）：
'   GET /mcdownload/download/mcpc/list                      -> {code,data:{versions:[...]}}
'   GET /mcdownload/download/mcpc/download_link?version=&arch= -> {code,data:{data:{downloads:[...]}}}
'   下载项里 type=mobile-cloud 是 139 分享，另有一条「移动云盘-本站解析直链」。
'   解析直链：GET /yidong/oneselfuse/share-read/<linkID>?type=download&dindex=<n>[&sharekey=]
'   返回 {code:200,data:{dindex,name,size,url},quota:{used,limit,resetAt}}
'   该接口按 IP 计次（游客 4 次/天），超额时客户端退回落落地页 / 手动粘贴直链。
Imports System
Imports System.Collections.Generic
Imports System.Net
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Threading.Tasks

Friend NotInheritable Class ApiClient

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(40)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0")
    End Sub

    Private Shared Function Base() As String
        Dim s As String = AppConfig.Current.ApiBase
        If String.IsNullOrWhiteSpace(s) Then s = AppConfig.ApiBaseDefault
        Return s.TrimEnd("/"c)
    End Function

    ''' <summary>withAuth=True 时带 OAuth Bearer 令牌：移动云盘解析接口据此把额度从 4 次/天提到 20 次/天。</summary>
    Private Shared Async Function GetTextAsync(path As String, Optional withAuth As Boolean = False) As Task(Of String)
        Using req As New HttpRequestMessage(HttpMethod.Get, Base() & path)
            If withAuth Then
                Dim token As String = Await AppState.Auth.EnsureValidTokenAsync().ConfigureAwait(False)
                If token <> "" Then req.Headers.Authorization = New AuthenticationHeaderValue("Bearer", token)
            End If
            Using res As HttpResponseMessage = Await Http.SendAsync(req).ConfigureAwait(False)
                Dim body As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                If Not res.IsSuccessStatusCode Then
                    ' 业务错误是 {code,data} 信封；网关错误可能直接回 HTML/纯文本，别把 HTML 甩给用户
                    Dim msg As String = ""
                    Try
                        Dim env As Dictionary(Of String, Object) = Json.ParseObject(body)
                        msg = Json.Str(env, "data")
                    Catch
                    End Try
                    If String.IsNullOrEmpty(msg) Then
                        If CInt(res.StatusCode) >= 500 Then
                            msg = "服务器忙（HTTP " & CInt(res.StatusCode).ToString() & "），稍后再试；也可以换个版本"
                        Else
                            msg = "请求失败（HTTP " & CInt(res.StatusCode).ToString() & "）"
                        End If
                    End If
                    Throw New Exception(msg)
                End If
                Return body
            End Using
        End Using
    End Function

    ''' <summary>公开的 GET 文本接口（给其它服务类复用，带业务错误解析）。</summary>
    Public Shared Async Function GetTextPublicAsync(path As String) As Task(Of String)
        Return Await GetTextAsync(path).ConfigureAwait(False)
    End Function

    ''' <summary>版本大列表。失败抛异常，界面负责展示。</summary>
    Public Shared Async Function GetVersionsAsync() As Task(Of List(Of McVersion))
        Dim text As String = Await GetTextAsync("/mcdownload/download/mcpc/list").ConfigureAwait(False)
        Dim env As Dictionary(Of String, Object) = Json.ParseObject(text)
        If Json.Lng(env, "code") <> 200 Then Throw New Exception(Json.Str(env, "data"))
        Dim data As Dictionary(Of String, Object) = Json.Child(env, "data")
        Dim result As New List(Of McVersion)()
        For Each row As Dictionary(Of String, Object) In Json.Children(data, "versions")
            Dim v As New McVersion()
            v.Version = Json.Str(row, "version")
            v.Beta = Json.Bool(row, "beta")
            v.Date = Json.Str(row, "date")
            v.Size = Json.Str(row, "size")
            For Each a As Object In Json.AsList(If(row.ContainsKey("archs"), row("archs"), Nothing))
                v.Archs.Add(Convert.ToString(a))
            Next
            result.Add(v)
        Next
        Return result
    End Function

    ''' <summary>某版本/架构的全部下载项，只返回移动云盘镜像通道（本客户端不从别的源拉包）。</summary>
    Public Shared Async Function GetMirrorDownloadsAsync(version As String, arch As String) As Task(Of List(Of DownloadItem))
        Dim path As String = "/mcdownload/download/mcpc/download_link?version=" & Uri.EscapeDataString(version) &
                            "&arch=" & Uri.EscapeDataString(arch)
        Dim text As String = Await GetTextAsync(path).ConfigureAwait(False)
        Dim env As Dictionary(Of String, Object) = Json.ParseObject(text)
        If Json.Lng(env, "code") <> 200 Then Throw New Exception(Json.Str(env, "data"))
        Dim inner As Dictionary(Of String, Object) = Json.Child(Json.Child(env, "data"), "data")
        Dim result As New List(Of DownloadItem)()
        For Each row As Dictionary(Of String, Object) In Json.Children(inner, "downloads")
            Dim it As New DownloadItem()
            it.Name = Json.Str(row, "name")
            it.Url = Json.Str(row, "url")
            it.Type = Json.Str(row, "type")
            it.Password = Json.Str(row, "password")
            If Not it.IsMirror Then Continue For
            ' 本站解析落地页 .../2yXXXX/3 里的 3 是 dindex
            Dim marker As String = "/a/g/download-netdist-files/"
            Dim at As Integer = it.Url.IndexOf(marker, StringComparison.OrdinalIgnoreCase)
            If at >= 0 Then
                Dim tail As String = it.Url.Substring(at + marker.Length)
                Dim q As Integer = tail.IndexOfAny(New Char() {"?"c, "#"c})
                If q >= 0 Then tail = tail.Substring(0, q)
                Dim segs As String() = tail.Split("/"c)
                If segs.Length > 1 Then Integer.TryParse(segs(1), it.Dindex)
            End If
            result.Add(it)
        Next
        Return result
    End Function

    ''' <summary>把 139 分享换成真实直链；额度用尽时返回落落地页，让用户手动取链。</summary>
    Public Shared Async Function ResolveMirrorAsync(item As DownloadItem) As Task(Of MirrorResolution)
        Dim r As New MirrorResolution()
        r.LandingUrl = item.LandingUrl
        Dim id As String = item.LinkId
        If String.IsNullOrEmpty(id) Then
            r.Message = "无法从下载项里拆出 139 分享 linkID"
            Return r
        End If
        Dim path As String = "/yidong/oneselfuse/share-read/" & Uri.EscapeDataString(id) &
                            "?type=download&dindex=" & item.Dindex.ToString()
        If Not String.IsNullOrEmpty(item.Password) Then path &= "&sharekey=" & Uri.EscapeDataString(item.Password)
        Try
            Dim text As String = Await GetTextAsync(path, True).ConfigureAwait(False)
            Dim env As Dictionary(Of String, Object) = Json.ParseObject(text)
            Dim quota As Dictionary(Of String, Object) = Json.Child(env, "quota")
            If quota.Count > 0 Then r.QuotaText = Json.Str(quota, "used") & "/" & Json.Str(quota, "limit") & " 次（今日）"
            If Json.Lng(env, "code") <> 200 Then
                r.Message = "镜像解析失败：" & Json.Str(env, "data") & If(r.QuotaText = "", "", " · 额度 " & r.QuotaText)
                If Json.Bool(quota, "needLogin") AndAlso Not AppState.Auth.IsLoggedIn() Then
                    r.Message &= "。到「设置 · 账号」登录本站账号可把额度从 4 次/天提高到 20 次/天"
                End If
                Return r
            End If
            Dim data As Dictionary(Of String, Object) = Json.Child(env, "data")
            r.DirectUrl = Json.Str(data, "url")
            r.FileName = Json.Str(data, "name")
            r.Size = Json.Lng(data, "size")
            r.Success = Not String.IsNullOrEmpty(r.DirectUrl)
            If Not r.Success Then r.Message = "解析成功但没有返回直链"
            Return r
        Catch ex As Exception
            r.Message = "镜像解析请求失败：" & ex.Message
            Return r
        End Try
    End Function

    ' ---------------------------------------------------------------- BDS 服务端

    ''' <summary>GET /mcdownload/download/bds/list —— 卡上按平台分条的 sizes。</summary>
    Public Shared Async Function GetBdsVersionsAsync() As Task(Of List(Of BdsVersion))
        Dim text As String = Await GetTextAsync("/mcdownload/download/bds/list").ConfigureAwait(False)
        Dim env As Dictionary(Of String, Object) = Json.ParseObject(text)
        If Json.Lng(env, "code") <> 200 Then Throw New Exception(Json.Str(env, "data"))
        Dim result As New List(Of BdsVersion)()
        For Each row As Dictionary(Of String, Object) In Json.Children(Json.Child(env, "data"), "versions")
            Dim v As New BdsVersion()
            v.Version = Json.Str(row, "version")
            v.Beta = Json.Bool(row, "beta")
            v.Date = Json.Str(row, "date")
            For Each s As Dictionary(Of String, Object) In Json.Children(row, "sizes")
                If Json.Str(s, "label") = "Windows" Then v.WindowsSize = Json.Str(s, "size")
                If Json.Str(s, "label") = "Linux" Then v.LinuxSize = Json.Str(s, "size")
            Next
            result.Add(v)
        Next
        Return result
    End Function

    ''' <summary>
    ''' GET /mcdownload/download/bds/download_link?version=&os=win
    ''' 移动云盘镜像这条已经是带签名的真实直链（15 分钟有效），不需要 share-read 解析。
    ''' </summary>
    Public Shared Async Function GetBdsDownloadsAsync(version As String, os As String) As Task(Of List(Of DownloadItem))
        Dim path As String = "/mcdownload/download/bds/download_link?version=" & Uri.EscapeDataString(version) &
                            "&os=" & Uri.EscapeDataString(os)
        Dim text As String = Await GetTextAsync(path).ConfigureAwait(False)
        Dim env As Dictionary(Of String, Object) = Json.ParseObject(text)
        If Json.Lng(env, "code") <> 200 Then Throw New Exception(Json.Str(env, "data"))
        Dim inner As Dictionary(Of String, Object) = Json.Child(Json.Child(env, "data"), "data")
        Dim result As New List(Of DownloadItem)()
        For Each row As Dictionary(Of String, Object) In Json.Children(inner, "downloads")
            Dim it As New DownloadItem()
            it.Name = Json.Str(row, "name")
            it.Url = Json.Str(row, "url")
            it.Type = Json.Str(row, "type")
            ' 移动云盘直链优先，官方源留作兜底（镜像有时换发失败，官方源一直可用）
            it.IsDirect = (it.Type = "mobile-cloud" OrElse it.Name.Contains("移动云盘"))
            ' 预签名 URL 的 filename*=UTF-8''bedrock-server-x.y.z.zip 里带真实文件名
            Dim m As System.Text.RegularExpressions.Match = System.Text.RegularExpressions.Regex.Match(
                it.Url, "filename%2A%3DUTF-8%27%27([^&]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            If m.Success Then it.DirectName = Uri.UnescapeDataString(m.Groups(1).Value)
            result.Add(it)
        Next
        Return result
    End Function

End Class
