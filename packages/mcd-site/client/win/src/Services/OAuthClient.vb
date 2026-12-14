' 本站 OAuth 2.0 登录（PKCE S256 + state），依据：
'   packages/developers/src/zh/oauth/start/create.md 与 start/callback.md
'
' 为什么客户端要登录：移动云盘直链解析 /yidong/oneselfuse/share-read 有鉴权与配额，
' 游客按 IP 4 次/天，带 Bearer 令牌的登录用户 20 次/天（yidong.ts: uid 判定）。
' 登录后 ApiClient 会在解析请求上带 Authorization: Bearer <token>。
'
' 流程：随机 state + code_verifier → SHA256 得 code_challenge → 浏览器打开授权页
'       → 本地 https://127.0.0.1:28319/callback 收 code → 先验 state → 换 token → 落盘 auth.json
'       → 过期用 refresh_token 轮换（旧的立即作废，必须覆盖本地值）。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading.Tasks
Imports System.Web.Script.Serialization

Public Class AuthSession
    Public Property Token As String = ""
    Public Property RefreshToken As String = ""
    Public Property ExpiresAt As String = ""
    Public Property RefreshExpiresAt As String = ""
    Public Property Scope As String = ""
    Public Property UserName As String = ""
    Public Property Mail As String = ""
    Public Property Uid As String = ""
End Class

Friend NotInheritable Class OAuthClient

    Public Event LoginStateChanged(text As String, success As Boolean)
    Public Event StatusChanged(text As String)

    Private Shared ReadOnly Http As New HttpClient()
    Private ReadOnly Server As New LocalCallbackServer()
    Private _state As String = ""
    Private _verifier As String = ""
    Private ReadOnly _session As AuthSession = LoadSession()

    ''' <summary>当前令牌会话（auth.json）。vbc 不支持自动属性初始化器，这里用显式属性。</summary>
    Public ReadOnly Property Session As AuthSession
        Get
            Return _session
        End Get
    End Property

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(30)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0")
    End Sub

    Public Sub New()
        AddHandler Server.CallbackReceived, AddressOf OnCallback
        AddHandler Server.StatusChanged, AddressOf OnServerStatus
    End Sub

    Private Sub OnServerStatus(text As String)
        RaiseEvent StatusChanged(text)
    End Sub

    Private Sub OnCallback(code As String, state As String, errorCode As String, errorDescription As String)
        Dim ignored = HandleCallbackAsync(code, state, errorCode, errorDescription)
    End Sub

    Public Function IsLoggedIn() As Boolean
        Return Not String.IsNullOrEmpty(Session.Token)
    End Function

    ''' <summary>退出程序/取消登录时释放 28319 端口。</summary>
    Public Sub StopServer()
        Server.Stop()
    End Sub

    Public Function StatusText() As String
        ' 面向用户的一句话状态，不暴露令牌/额度等技术细节
        If Not IsLoggedIn() Then Return "未登录 · 点「设置」登录后下载更顺畅"
        Dim who As String = If(String.IsNullOrEmpty(Session.UserName), "已登录", Session.UserName)
        Return "已登录：" & who
    End Function

    ''' <summary>发起登录：起本地 HTTPS 回调 → 可选 /oauth/check 预检 → 打开授权页。</summary>
    Public Async Function StartLoginAsync(Optional preflight As Boolean = True) As Task(Of Boolean)
        If Not Server.Start() Then
            RaiseEvent LoginStateChanged("本地回调服务未启动，无法登录", False)
            Return False
        End If
        _state = RandomString(32)
        _verifier = RandomString(64)
        Dim challenge As String = PkceChallenge(_verifier)
        If preflight Then
            Dim check As New Dictionary(Of String, Object) From {
                {"client_id", AppConfig.OAuthClientId},
                {"redirect_uri", AppConfig.OAuthRedirectUri},
                {"response_type", "code"},
                {"state", _state},
                {"scope", AppConfig.OAuthScope},
                {"code_challenge", challenge},
                {"code_challenge_method", "S256"}
            }
            Dim resp As Dictionary(Of String, Object) = Await PostJsonAsync("/oauth/check", check).ConfigureAwait(False)
            If Json.Lng(resp, "code") <> 200 AndAlso Json.Lng(resp, "code") <> 0 Then
                Dim msg As String = Json.Str(resp, "data")
                Logger.Warn("/oauth/check 预检未通过：" & msg & "（仍尝试打开授权页）")
                RaiseEvent StatusChanged("授权预检提示：" & msg)
            End If
        End If
        Dim url As String = AppConfig.OAuthAuthorizeUrl & "?response_type=code" &
            "&client_id=" & Uri.EscapeDataString(AppConfig.OAuthClientId) &
            "&redirect_uri=" & Uri.EscapeDataString(AppConfig.OAuthRedirectUri) &
            "&state=" & Uri.EscapeDataString(_state) &
            "&scope=" & Uri.EscapeDataString(AppConfig.OAuthScope) &
            "&code_challenge=" & Uri.EscapeDataString(challenge) &
            "&code_challenge_method=S256"
        Logger.Info("打开 OAuth 授权页：" & Left(url, 160))
        ShellRunner.Open(url)
        RaiseEvent StatusChanged("浏览器已打开授权页，完成后会自动回到客户端；首次可能提示证书不受信任，请选择继续访问。")
        Return True
    End Function

    ''' <summary>回调第一件事：校验 state，用完即弃；再用 code + verifier 换令牌。</summary>
    Public Async Function HandleCallbackAsync(code As String, state As String,
                                              errorCode As String, errorDescription As String) As Task
        Dim expected As String = _state
        _state = ""
        Dim verifier As String = _verifier
        _verifier = ""
        If errorCode <> "" OrElse code = "" Then
            Dim msg As String = "授权未完成：" & If(errorDescription = "", errorCode, errorDescription)
            Logger.Warn(msg)
            RaiseEvent LoginStateChanged(msg, False)
            Return
        End If
        If expected = "" OrElse state <> expected Then
            RaiseEvent LoginStateChanged("state 校验失败，已中止本次登录（防 CSRF / 授权码注入）", False)
            Return
        End If

        Dim body As New Dictionary(Of String, Object) From {
            {"code", code},
            {"client_id", AppConfig.OAuthClientId},
            {"redirect_uri", AppConfig.OAuthRedirectUri},
            {"code_verifier", verifier}
        }
        If AppConfig.Current.OAuthUseClientSecret Then body("client_secret") = AppConfig.OAuthClientSecret
        Dim resp As Dictionary(Of String, Object) = Await PostJsonAsync("/oauth/token", body).ConfigureAwait(False)
        If Json.Lng(resp, "code") <> 200 Then
            Dim msg As String = Json.Str(resp, "data")
            If AppConfig.Current.OAuthUseClientSecret AndAlso msg.ToLowerInvariant().Contains("client_secret") Then
                Logger.Warn("带密钥换令牌失败（" & msg & "），按公开应用 PKCE 重试")
                body.Remove("client_secret")
                AppConfig.Current.OAuthUseClientSecret = False
                AppConfig.Current.Save()
                resp = Await PostJsonAsync("/oauth/token", body).ConfigureAwait(False)
                msg = Json.Str(resp, "data")
            End If
            If Json.Lng(resp, "code") <> 200 Then
                RaiseEvent LoginStateChanged("令牌兑换失败：" & msg, False)
                Return
            End If
        End If
        ApplyToken(Json.Child(resp, "data"))
        Await LoadProfileAsync().ConfigureAwait(False)
        RaiseEvent LoginStateChanged("登录成功：" & StatusText(), True)
        Server.Stop()
    End Function

    ''' <summary>确保令牌可用：快过期就用 refresh_token 轮换（服务端会作废旧 refresh）。</summary>
    Public Async Function EnsureValidTokenAsync() As Task(Of String)
        If Not IsLoggedIn() Then Return ""
        Dim expires As DateTime
        If DateTime.TryParse(Session.ExpiresAt, Globalization.CultureInfo.InvariantCulture,
                             Globalization.DateTimeStyles.AdjustToUniversal, expires) AndAlso
           expires > DateTime.UtcNow.AddMinutes(2) Then
            Return Session.Token
        End If
        If String.IsNullOrEmpty(Session.RefreshToken) Then Return Session.Token
        Dim ok As Boolean = Await RefreshAsync().ConfigureAwait(False)
        Return If(ok, Session.Token, "")
    End Function

    Public Async Function RefreshAsync() As Task(Of Boolean)
        If String.IsNullOrEmpty(Session.RefreshToken) Then Return False
        Dim body As New Dictionary(Of String, Object) From {
            {"grant_type", "refresh_token"},
            {"refresh_token", Session.RefreshToken},
            {"client_id", AppConfig.OAuthClientId}
        }
        Dim resp As Dictionary(Of String, Object) = Await PostJsonAsync("/oauth/token", body).ConfigureAwait(False)
        If Json.Lng(resp, "code") <> 200 Then
            Dim msg As String = Json.Str(resp, "data")
            Logger.Warn("刷新令牌失败：" & msg)
            ' 403 authorization has been revoked：授权被撤销，清掉本地令牌让用户重新登录
            If msg.ToLowerInvariant().Contains("revoked") Then Logout()
            Return False
        End If
        ApplyToken(Json.Child(resp, "data"))
        RaiseEvent StatusChanged("令牌已刷新（refresh token 已轮换）")
        Return True
    End Function

    Public Sub Logout()
        Session.Token = ""
        Session.RefreshToken = ""
        Session.ExpiresAt = ""
        Session.RefreshExpiresAt = ""
        Session.UserName = ""
        Session.Mail = ""
        Session.Uid = ""
        Persist()
        RaiseEvent LoginStateChanged("已退出登录（游客额度 4 次/天）", False)
    End Sub

    Public Async Function LoadProfileAsync() As Task
        If Not IsLoggedIn() Then Return
        Dim resp As Dictionary(Of String, Object) = Await PostJsonAsync("/serive/v0/self_info",
            New Dictionary(Of String, Object)(), Session.Token).ConfigureAwait(False)
        Dim d As Dictionary(Of String, Object) = Json.Child(resp, "data")
        If d.Count > 0 Then
            Session.UserName = Json.Str(d, "name")
            Session.Mail = Json.Str(d, "mail")
            Session.Uid = Json.Str(d, "uid")
            Persist()
        End If
    End Function

    Private Sub ApplyToken(d As Dictionary(Of String, Object))
        Session.Token = Json.Str(d, "token")
        Dim refresh As String = Json.Str(d, "refresh_token")
        If refresh <> "" Then Session.RefreshToken = refresh
        Dim ttl As Long = Json.Lng(d, "expires_in")
        If ttl <= 0 Then ttl = 604800
        Session.ExpiresAt = DateTime.UtcNow.AddSeconds(ttl).ToString("o")
        Dim rttl As Long = Json.Lng(d, "refresh_expires_in")
        If rttl > 0 Then Session.RefreshExpiresAt = DateTime.UtcNow.AddSeconds(rttl).ToString("o")
        Session.Scope = Json.Str(d, "scope")
        Persist()
        Logger.Info("OAuth 令牌已保存，scope=" & Session.Scope)
    End Sub

    Private Shared Function PostJsonAsync(path As String, body As Dictionary(Of String, Object),
                                          Optional bearer As String = "") As Task(Of Dictionary(Of String, Object))
        Return PostJsonInternalAsync(path, body, bearer)
    End Function

    Private Shared Async Function PostJsonInternalAsync(path As String, body As Dictionary(Of String, Object),
                                                       bearer As String) As Task(Of Dictionary(Of String, Object))
        Try
            Dim payload As String = Json.Serialize(body)
            Using req As New HttpRequestMessage(HttpMethod.Post, AppConfig.Current.ApiBase.TrimEnd("/"c) & path)
                req.Content = New StringContent(payload, Encoding.UTF8, "application/json")
                If bearer <> "" Then req.Headers.Authorization = New AuthenticationHeaderValue("Bearer", bearer)
                Dim res As HttpResponseMessage = Await Http.SendAsync(req).ConfigureAwait(False)
                Dim text As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                Dim parsed As Dictionary(Of String, Object) = Json.ParseObject(text)
                If Not parsed.ContainsKey("code") Then parsed("code") = CInt(res.StatusCode)
                Return parsed
            End Using
        Catch ex As Exception
            Logger.Warn("POST " & path & " 失败：" & ex.Message)
            Return New Dictionary(Of String, Object)() From {{"code", -1}, {"data", ex.Message}}
        End Try
    End Function

    Public Shared Function LoadSession() As AuthSession
        Try
            If File.Exists(AppConfig.AuthFile) Then
                Dim ser As New JavaScriptSerializer()
                Dim s As AuthSession = ser.Deserialize(Of AuthSession)(File.ReadAllText(AppConfig.AuthFile, Encoding.UTF8))
                If s IsNot Nothing Then Return s
            End If
        Catch ex As Exception
            Logger.Warn("auth.json 读取失败：" & ex.Message)
        End Try
        Return New AuthSession()
    End Function

    Private Sub Persist()
        Try
            AppConfig.EnsureDirectories()
            Dim ser As New JavaScriptSerializer()
            File.WriteAllText(AppConfig.AuthFile, ser.Serialize(Session), Encoding.UTF8)
        Catch ex As Exception
            Logger.Warn("auth.json 写入失败：" & ex.Message)
        End Try
    End Sub

    Private Shared Function RandomString(length As Integer) As String
        Const alphabet As String = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~"
        Dim bytes(length - 1) As Byte
        Using rng As New RNGCryptoServiceProvider()
            rng.GetBytes(bytes)
        End Using
        Dim sb As New StringBuilder()
        For Each b As Byte In bytes
            sb.Append(alphabet(b Mod alphabet.Length))
        Next
        Return sb.ToString()
    End Function

    Private Shared Function PkceChallenge(verifier As String) As String
        Dim hash As Byte()
        Using sha As New SHA256Managed()
            hash = sha.ComputeHash(Encoding.ASCII.GetBytes(verifier))
        End Using
        Return Convert.ToBase64String(hash).TrimEnd("="c).Replace("+"c, "-"c).Replace("/"c, "_"c)
    End Function

    Private Shared Function Left(text As String, n As Integer) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Return If(text.Length <= n, text, text.Substring(0, n))
    End Function

End Class
