' 皮肤 / 披风接口。
'
' 微软账号走官方 API（需要 Minecraft access_token）：
'   GET    /minecraft/profile                       取当前皮肤、披风列表
'   POST   /minecraft/profile/skins                 multipart 上传皮肤（variant=classic/slim）
'   DELETE /minecraft/profile/skins/active          恢复默认皮肤
'   PUT    /minecraft/profile/capes/active          切换披风（只能换账号已有的披风）
' 外置登录走 yggdrasil 的 sessionserver，只读（换肤要在皮肤站网页里做）。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Friend Class SkinCape
    Public Property Id As String = ""
    Public Property CapeAlias As String = ""
    Public Property Url As String = ""
    Public Property Active As Boolean = False
End Class

Friend Class SkinProfileInfo
    Public Property Name As String = ""
    Public Property Uuid As String = ""
    Public Property SkinUrl As String = ""
    Public Property Slim As Boolean = False
    Public Property Capes As New List(Of SkinCape)()
End Class

Friend NotInheritable Class SkinApi

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(30)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0")
    End Sub

    ''' <summary>本地皮肤的保存位置（离线 / 手动选的皮肤都放这）。</summary>
    Public Shared ReadOnly Property LocalSkinFile As String
        Get
            Return IO.Path.Combine(AppConfig.DataDir, "skin-local.png")
        End Get
    End Property

    ''' <summary>拉取当前账号的皮肤与披风信息。</summary>
    Public Shared Async Function GetProfileAsync(token As CancellationToken) As Task(Of SkinProfileInfo)
        Dim acct As JavaAccount = MinecraftAuth.Current
        If acct.IsMicrosoft Then Return Await GetMicrosoftProfileAsync(acct.AccessToken, token).ConfigureAwait(False)
        If acct.IsExternal Then Return Await GetExternalProfileAsync(acct, token).ConfigureAwait(False)
        Return Nothing
    End Function

    Private Shared Async Function GetMicrosoftProfileAsync(mcToken As String, token As CancellationToken) As Task(Of SkinProfileInfo)
        Dim payload As String = Await GetBearerAsync("https://api.minecraftservices.com/minecraft/profile", mcToken, token).ConfigureAwait(False)
        Dim d As Dictionary(Of String, Object) = Json.ParseObject(payload)
        Dim info As New SkinProfileInfo()
        info.Name = Json.Str(d, "name")
        info.Uuid = Json.Str(d, "id")
        For Each s As Dictionary(Of String, Object) In Json.Children(d, "skins")
            If Json.Str(s, "state").Equals("ACTIVE", StringComparison.OrdinalIgnoreCase) Then
                info.SkinUrl = Json.Str(s, "url")
                info.Slim = Json.Str(s, "variant").Equals("SLIM", StringComparison.OrdinalIgnoreCase)
            End If
        Next
        For Each c As Dictionary(Of String, Object) In Json.Children(d, "capes")
            Dim cape As New SkinCape()
            cape.Id = Json.Str(c, "id")
            cape.CapeAlias = Json.Str(c, "alias")
            cape.Url = Json.Str(c, "url")
            cape.Active = Json.Str(c, "state").Equals("ACTIVE", StringComparison.OrdinalIgnoreCase)
            info.Capes.Add(cape)
        Next
        Return info
    End Function

    ''' <summary>外置登录：读 sessionserver 的 textures（base64 JSON 里的 SKIN/CAPE）。</summary>
    Private Shared Async Function GetExternalProfileAsync(acct As JavaAccount, token As CancellationToken) As Task(Of SkinProfileInfo)
        Try
            Dim url As String = acct.Server & "/sessionserver/session/minecraft/profile/" & acct.Uuid & "?unsigned=false"
            Dim payload As String = Await Http.GetStringAsync(url).ConfigureAwait(False)
            Dim d As Dictionary(Of String, Object) = Json.ParseObject(payload)
            Dim info As New SkinProfileInfo()
            info.Name = Json.Str(d, "name")
            info.Uuid = Json.Str(d, "id")
            For Each p As Dictionary(Of String, Object) In Json.Children(d, "properties")
                If Json.Str(p, "name") = "textures" Then
                    Dim raw As String = Encoding.UTF8.GetString(Convert.FromBase64String(Json.Str(p, "value")))
                    Dim tex As Dictionary(Of String, Object) = Json.ParseObject(raw)
                    Dim textures As Dictionary(Of String, Object) = Json.Child(tex, "textures")
                    Dim skin As Dictionary(Of String, Object) = Json.Child(textures, "SKIN")
                    info.SkinUrl = Json.Str(skin, "url")
                    If Json.Str(Json.Child(skin, "metadata"), "model") = "slim" Then info.Slim = True
                    Dim capeNode As Dictionary(Of String, Object) = Json.Child(textures, "CAPE")
                    If Json.Str(capeNode, "url") <> "" Then
                        Dim cape As New SkinCape()
                        cape.CapeAlias = "皮肤站披风"
                        cape.Url = Json.Str(capeNode, "url")
                        cape.Active = True
                        info.Capes.Add(cape)
                    End If
                End If
            Next
            Return info
        Catch ex As Exception
            Logger.Warn("读取皮肤站皮肤失败：" & ex.Message)
            Return Nothing
        End Try
    End Function

    ''' <summary>上传皮肤到微软账号（variant: classic / slim）。</summary>
    Public Shared Async Function UploadSkinAsync(pngPath As String, slim As Boolean,
                                                 token As CancellationToken) As Task(Of String)
        Dim acct As JavaAccount = MinecraftAuth.Current
        If Not acct.IsMicrosoft Then Throw New Exception("只有微软正版账号能直接换肤；外置账号请去皮肤站网页更换")
        Dim bytes As Byte() = File.ReadAllBytes(pngPath)
        If bytes.Length < 64 Then Throw New Exception("皮肤文件太小，可能不是 PNG")
        Using form As New MultipartFormDataContent()
            form.Add(New StringContent(If(slim, "slim", "classic")), "variant")
            Dim fileContent As New ByteArrayContent(bytes)
            fileContent.Headers.ContentType = New MediaTypeHeaderValue("image/png")
            form.Add(fileContent, "file", "skin.png")
            Using req As New HttpRequestMessage(HttpMethod.Post, "https://api.minecraftservices.com/minecraft/profile/skins")
                req.Headers.Authorization = New AuthenticationHeaderValue("Bearer", acct.AccessToken)
                req.Content = form
                Using res As HttpResponseMessage = Await Http.SendAsync(req, token).ConfigureAwait(False)
                    Dim body As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                    If Not res.IsSuccessStatusCode Then Throw New Exception("上传失败（HTTP " & CInt(res.StatusCode).ToString() & "）：" & Shorten(body))
                    Return "皮肤已更新" & If(slim, "（Alex 细手臂）", "（Steve 粗手臂）")
                End Using
            End Using
        End Using
    End Function

    ''' <summary>恢复默认皮肤（正版）。</summary>
    Public Shared Async Function ResetSkinAsync(token As CancellationToken) As Task(Of String)
        Dim acct As JavaAccount = MinecraftAuth.Current
        If Not acct.IsMicrosoft Then Throw New Exception("只有微软正版账号能恢复默认皮肤")
        Using req As New HttpRequestMessage(HttpMethod.Delete, "https://api.minecraftservices.com/minecraft/profile/skins/active")
            req.Headers.Authorization = New AuthenticationHeaderValue("Bearer", acct.AccessToken)
            Using res As HttpResponseMessage = Await Http.SendAsync(req, token).ConfigureAwait(False)
                Dim body As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                If Not res.IsSuccessStatusCode Then Throw New Exception("恢复失败（HTTP " & CInt(res.StatusCode).ToString() & "）：" & Shorten(body))
                Return "已恢复默认皮肤"
            End Using
        End Using
    End Function

    ''' <summary>切换披风（只能用账号已拥有的披风）。</summary>
    Public Shared Async Function SetCapeAsync(capeId As String, token As CancellationToken) As Task(Of String)
        Dim acct As JavaAccount = MinecraftAuth.Current
        If Not acct.IsMicrosoft Then Throw New Exception("只有微软正版账号能切换披风")
        Dim body As String = "{""capeId"":""" & capeId & """}"
        Using req As New HttpRequestMessage(HttpMethod.Put, "https://api.minecraftservices.com/minecraft/profile/capes/active")
            req.Headers.Authorization = New AuthenticationHeaderValue("Bearer", acct.AccessToken)
            req.Content = New StringContent(body, Encoding.UTF8, "application/json")
            Using res As HttpResponseMessage = Await Http.SendAsync(req, token).ConfigureAwait(False)
                Dim text As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                If Not res.IsSuccessStatusCode Then Throw New Exception("切换披风失败（HTTP " & CInt(res.StatusCode).ToString() & "）：" & Shorten(text))
                Return "披风已切换"
            End Using
        End Using
    End Function

    ''' <summary>下载图片字节（皮肤 / 披风贴图），失败返回 Nothing。</summary>
    Public Shared Async Function DownloadImageAsync(url As String, token As CancellationToken) As Task(Of Byte())
        If String.IsNullOrWhiteSpace(url) Then Return Nothing
        Try
            Return Await Http.GetByteArrayAsync(url).ConfigureAwait(False)
        Catch ex As Exception
            Logger.Warn("下载皮肤贴图失败：" & ex.Message)
            Return Nothing
        End Try
    End Function

    ''' <summary>本地皮肤文件（离线账号用）。</summary>
    Public Shared Function LoadLocalSkin() As SkinTexture
        Try
            If File.Exists(LocalSkinFile) Then Return SkinTexture.FromFile(LocalSkinFile)
        Catch
        End Try
        Return Nothing
    End Function

    Public Shared Sub SaveLocalSkin(pngPath As String)
        File.Copy(pngPath, LocalSkinFile, True)
    End Sub

    Private Shared Async Function GetBearerAsync(url As String, bearer As String, token As CancellationToken) As Task(Of String)
        Using req As New HttpRequestMessage(HttpMethod.Get, url)
            req.Headers.Authorization = New AuthenticationHeaderValue("Bearer", bearer)
            Using res As HttpResponseMessage = Await Http.SendAsync(req, token).ConfigureAwait(False)
                Dim body As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                If Not res.IsSuccessStatusCode Then Throw New Exception("HTTP " & CInt(res.StatusCode).ToString() & "：" & Shorten(body))
                Return body
            End Using
        End Using
    End Function

    Private Shared Function Shorten(text As String) As String
        If text Is Nothing Then Return ""
        If text.Length <= 180 Then Return text
        Return text.Substring(0, 180) & "…"
    End Function

End Class
