' 微软账号登录（正版 Java 版）。
'
' 走标准「设备代码流」，和 PCL/HMCL 的做法一致，不需要内嵌浏览器、不需要本地回调端口：
'   1. POST /consumers/oauth2/v2.0/devicecode   拿 user_code + verification_uri
'   2. 用户在浏览器输入 code 并同意
'   3. 轮询 /token 拿 Microsoft access_token / refresh_token
'   4. Xbox Live → XSTS → api.minecraftservices.com 换 Minecraft access_token
'   5. GET /minecraft/profile 拿 uuid + 玩家名
'
' 换到的 Minecraft token 有效期 24h，存在 java-auth.json 里；过期后可以用 refresh_token 续。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Net.Http
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>一个可启动的 Java 版身份（微软正版 / 外置登录 / 离线）。</summary>
Friend Class JavaAccount
    Public Property Name As String = ""
    Public Property Uuid As String = ""
    Public Property AccessToken As String = ""
    Public Property RefreshToken As String = ""
    ''' <summary>0 = 离线；1 = 微软；2 = 外置登录（authlib-injector）。</summary>
    Public Property Kind As Integer = 0
    Public Property Xuid As String = ""
    ''' <summary>外置登录：验证服务器根地址，比如 https://littleskin.cn/api/yggdrasil。</summary>
    Public Property Server As String = ""
    ''' <summary>外置登录：yggdrasil 的 clientToken。</summary>
    Public Property ClientToken As String = ""
    ''' <summary>Minecraft token 到期时间（UTC ticks）。</summary>
    Public Property ExpiresUtc As Long = 0

    Public ReadOnly Property IsMicrosoft As Boolean
        Get
            Return Kind = 1 AndAlso AccessToken <> ""
        End Get
    End Property

    Public ReadOnly Property IsExternal As Boolean
        Get
            Return Kind = 2 AndAlso AccessToken <> "" AndAlso Server <> ""
        End Get
    End Property

    Public ReadOnly Property Expired As Boolean
        Get
            If Kind = 2 Then Return False      ' 外置登录的 token 长期有效，不做过期判断
            If ExpiresUtc <= 0 Then Return False
            Return DateTime.UtcNow.Ticks > ExpiresUtc
        End Get
    End Property

    Public ReadOnly Property StatusText As String
        Get
            If IsMicrosoft Then Return "微软账号：" & Name
            If IsExternal Then
                Dim host As String = Server
                Try
                    host = New Uri(Server).Host
                Catch
                End Try
                Return "外置账号：" & Name & "（" & host & "）"
            End If
            Return "离线账号：" & If(Name = "", "Steve", Name)
        End Get
    End Property
End Class

Friend NotInheritable Class MinecraftAuth

    ''' <summary>
    ''' 公共客户端 ID（Azure 应用注册，允许设备代码流）。
    ''' 想换成正版验证的自家应用，设置环境变量 MCD_MSA_CLIENT_ID 即可，不用改代码。
    ''' </summary>
    Private Shared ReadOnly ClientId As String =
        If(Environment.GetEnvironmentVariable("MCD_MSA_CLIENT_ID"),
           "c7104738-eff0-4fc9-a4ad-59e2c72ec691")

    Private Const Scope As String = "XboxLive.signin offline_access"
    Private Const DeviceCodeUrl As String = "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode"
    Private Const TokenUrl As String = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token"

    Private Shared ReadOnly Http As New HttpClient()

    ''' <summary>登录状态变化（文案, 是否成功），界面订阅它刷状态栏。</summary>
    Public Shared Event LoginStateChanged As Action(Of String, Boolean)

    Private Shared _account As JavaAccount = Nothing
    Private Shared _loaded As Boolean = False
    Private Shared ReadOnly Gate As New Object()

    Private Sub New()
    End Sub

    Private Shared ReadOnly Property AuthFile As String
        Get
            Return IO.Path.Combine(AppConfig.DataDir, "java-auth.json")
        End Get
    End Property

    ''' <summary>当前 Java 版身份：登录过就是微软账号，否则用离线名。</summary>
    Public Shared ReadOnly Property Current As JavaAccount
        Get
            EnsureLoaded()
            SyncLock Gate
                If _account IsNot Nothing AndAlso (_account.IsMicrosoft OrElse _account.IsExternal) Then Return _account
            End SyncLock
            Dim offline As New JavaAccount()
            offline.Kind = 0
            offline.Name = If(String.IsNullOrWhiteSpace(AppConfig.Current.JavaPlayerName), "Steve", AppConfig.Current.JavaPlayerName)
            Return offline
        End Get
    End Property

    Public Shared ReadOnly Property SignedIn As Boolean
        Get
            EnsureLoaded()
            SyncLock Gate
                Return _account IsNot Nothing AndAlso (_account.IsMicrosoft OrElse _account.IsExternal)
            End SyncLock
        End Get
    End Property

    Public Shared Function StatusText() As String
        Return Current.StatusText
    End Function

    ''' <summary>首次启动给一个默认离线名：Player + 4 位随机数（和 PCL 的默认手感一致）。</summary>
    Public Shared Sub EnsureOfflineName()
        If Not String.IsNullOrWhiteSpace(AppConfig.Current.JavaPlayerName) Then Return
        AppConfig.Current.JavaPlayerName = "Player" & New Random().Next(1000, 9999).ToString()
        AppConfig.Current.Save()
    End Sub

    Private Shared Sub EnsureLoaded()
        If _loaded Then Return
        SyncLock Gate
            If _loaded Then Return
            _loaded = True
            Try
                If File.Exists(AuthFile) Then
                    Dim d As Dictionary(Of String, Object) = Json.ParseObject(File.ReadAllText(AuthFile))
                    Dim a As New JavaAccount()
                    a.Name = Json.Str(d, "name")
                    a.Uuid = Json.Str(d, "uuid")
                    a.AccessToken = Json.Str(d, "accessToken")
                    a.RefreshToken = Json.Str(d, "refreshToken")
                    a.Xuid = Json.Str(d, "xuid")
                    a.Server = Json.Str(d, "server")
                    a.ClientToken = Json.Str(d, "clientToken")
                    a.Kind = Json.Int(d, "kind")
                    a.ExpiresUtc = Json.Lng(d, "expiresUtc")
                    If a.AccessToken <> "" Then _account = a
                End If
            Catch ex As Exception
                Logger.Warn("读取 java-auth.json 失败：" & ex.Message)
            End Try
        End SyncLock
    End Sub

    ''' <summary>外置登录（authlib-injector）成功后调用：存盘并广播状态。</summary>
    Public Shared Sub SetAccount(a As JavaAccount)
        Save(a)
        RaiseEvent LoginStateChanged("已登录 " & a.StatusText, True)
    End Sub

    ''' <summary>当前保存的账号（没登录返回 Nothing）。</summary>
    Public Shared Function StoredAccount() As JavaAccount
        EnsureLoaded()
        SyncLock Gate
            Return _account
        End SyncLock
    End Function

    Private Shared Sub Save(a As JavaAccount)
        SyncLock Gate
            _account = a
        End SyncLock
        Try
            AppConfig.EnsureDirectories()
            Dim d As New Dictionary(Of String, Object)()
            d("name") = a.Name
            d("uuid") = a.Uuid
            d("accessToken") = a.AccessToken
            d("refreshToken") = a.RefreshToken
            d("xuid") = a.Xuid
            d("server") = a.Server
            d("clientToken") = a.ClientToken
            d("kind") = a.Kind
            d("expiresUtc") = a.ExpiresUtc
            File.WriteAllText(AuthFile, Json.Serialize(d), New UTF8Encoding(False))
        Catch ex As Exception
            Logger.Warn("保存 java-auth.json 失败：" & ex.Message)
        End Try
    End Sub

    Public Shared Sub Logout()
        SyncLock Gate
            _account = Nothing
        End SyncLock
        Try
            If File.Exists(AuthFile) Then File.Delete(AuthFile)
        Catch
        End Try
        RaiseEvent LoginStateChanged("已退出微软账号，当前使用离线账号", True)
    End Sub

    ''' <summary>只申请设备代码（调试/诊断用，不进入轮询）。</summary>
    Public Shared Async Function RequestDeviceCodeAsync(token As CancellationToken) As Task(Of Dictionary(Of String, Object))
        Dim body As New Dictionary(Of String, String) From {
            {"client_id", ClientId}, {"scope", Scope}}
        Dim text As String = Await PostFormAsync(DeviceCodeUrl, body, token).ConfigureAwait(False)
        Return Json.ParseObject(text)
    End Function

    ''' <summary>
    ''' 微软登录：先拿设备码交给界面显示，再后台轮询直到用户完成授权。
    ''' onCode 在拿到设备码时调用一次（userCode, 验证地址），界面据此提示用户。
    ''' </summary>
    Public Shared Async Function LoginAsync(onCode As Action(Of String, String),
                                            token As CancellationToken) As Task(Of Boolean)
        Try
            RaiseEvent LoginStateChanged("正在向微软申请登录代码…", True)
            Dim dc As Dictionary(Of String, Object) = Await RequestDeviceCodeAsync(token).ConfigureAwait(False)
            Dim deviceCode As String = Json.Str(dc, "device_code")
            Dim userCode As String = Json.Str(dc, "user_code")
            Dim verifyUrl As String = Json.Str(dc, "verification_uri")
            Dim interval As Integer = Math.Max(3, Json.Int(dc, "interval"))
            Dim expiresIn As Integer = Math.Max(60, Json.Int(dc, "expires_in"))
            If deviceCode = "" Then
                RaiseEvent LoginStateChanged("微软没有返回登录代码：" & Shorten(Json.Serialize(dc)), False)
                Return False
            End If
            If verifyUrl = "" Then verifyUrl = "https://microsoft.com/link"
            Try
                onCode(userCode, verifyUrl)
            Catch
            End Try
            RaiseEvent LoginStateChanged("请在浏览器输入代码 " & userCode & " 完成登录", True)

            Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(expiresIn)
            Dim msToken As String = ""
            Dim refresh As String = ""
            Do
                If DateTime.UtcNow > deadline Then
                    RaiseEvent LoginStateChanged("登录超时，请重新点「微软登录」", False)
                    Return False
                End If
                Await Task.Delay(interval * 1000, token).ConfigureAwait(False)
                token.ThrowIfCancellationRequested()
                Dim pollBody As New Dictionary(Of String, String) From {
                    {"grant_type", "urn:ietf:params:oauth:grant-type:device_code"},
                    {"client_id", ClientId},
                    {"device_code", deviceCode}}
                Dim pollText As String
                Try
                    pollText = Await PostFormAsync(TokenUrl, pollBody, token).ConfigureAwait(False)
                Catch ex As Exception
                    ' 授权还没完成时微软返回 400，body 里是 authorization_pending
                    pollText = TryCast(ex.Data("body"), String)
                    If pollText Is Nothing Then pollText = ""
                End Try
                Dim pt As Dictionary(Of String, Object) = Json.ParseObject(pollText)
                Dim err As String = Json.Str(pt, "error")
                If err = "authorization_pending" Then Continue Do
                If err = "slow_down" Then
                    interval += 2
                    Continue Do
                End If
                If err = "expired_token" Then
                    RaiseEvent LoginStateChanged("登录代码已过期，请重新点「微软登录」", False)
                    Return False
                End If
                If err = "access_denied" Then
                    RaiseEvent LoginStateChanged("你在授权页面取消了登录", False)
                    Return False
                End If
                If err <> "" Then
                    RaiseEvent LoginStateChanged("微软返回错误：" & err, False)
                    Return False
                End If
                msToken = Json.Str(pt, "access_token")
                refresh = Json.Str(pt, "refresh_token")
                If msToken <> "" Then Exit Do
            Loop

            RaiseEvent LoginStateChanged("微软授权完成，正在换取 Minecraft 令牌…", True)
            Dim account As JavaAccount = Await ExchangeAsync(msToken, refresh, token).ConfigureAwait(False)
            Save(account)
            RaiseEvent LoginStateChanged("登录成功：" & account.Name, True)
            Logger.Info("微软登录成功：" & account.Name & "（" & account.Uuid & "）")
            Return True
        Catch ex As OperationCanceledException
            RaiseEvent LoginStateChanged("已取消登录", False)
            Return False
        Catch ex As Exception
            Logger.Warn("微软登录失败：" & ex.Message)
            RaiseEvent LoginStateChanged("登录失败：" & ex.Message, False)
            Return False
        End Try
    End Function

    ''' <summary>令牌快过期时用 refresh_token 续期（游戏启动前调用，失败不影响离线启动）。</summary>
    Public Shared Async Function RefreshIfNeededAsync() As Task(Of Boolean)
        EnsureLoaded()
        Dim a As JavaAccount
        SyncLock Gate
            a = _account
        End SyncLock
        If a Is Nothing OrElse Not a.IsMicrosoft Then Return False
        If a.RefreshToken = "" Then Return False
        ' 还剩 5 分钟以上就不折腾
        If a.ExpiresUtc > 0 AndAlso DateTime.UtcNow.AddMinutes(5).Ticks < a.ExpiresUtc Then Return True
        Try
            Dim body As New Dictionary(Of String, String) From {
                {"grant_type", "refresh_token"},
                {"client_id", ClientId},
                {"refresh_token", a.RefreshToken},
                {"scope", Scope}}
            Dim text As String = Await PostFormAsync(TokenUrl, body, CancellationToken.None).ConfigureAwait(False)
            Dim t As Dictionary(Of String, Object) = Json.ParseObject(text)
            Dim msToken As String = Json.Str(t, "access_token")
            Dim newRefresh As String = Json.Str(t, "refresh_token")
            If msToken = "" Then Return False
            Dim account As JavaAccount = Await ExchangeAsync(msToken, If(newRefresh, a.RefreshToken), CancellationToken.None).ConfigureAwait(False)
            Save(account)
            RaiseEvent LoginStateChanged("登录已续期：" & account.Name, True)
            Return True
        Catch ex As Exception
            Logger.Warn("刷新微软令牌失败：" & ex.Message)
            RaiseEvent LoginStateChanged("登录状态已过期，请重新登录微软账号", False)
            Return False
        End Try
    End Function

    ''' <summary>Microsoft token → XBL → XSTS → Minecraft token → profile。</summary>
    Private Shared Async Function ExchangeAsync(msToken As String, refreshToken As String,
                                                token As CancellationToken) As Task(Of JavaAccount)
        ' 1. Xbox Live
        Dim xblBody As String = "{""Properties"":{""AuthMethod"":""RPS"",""SiteName"":""user.auth.xboxlive.com""," +
                                """RpsTicket"":""d=" & Escape(msToken) & """}," +
                                """RelyingParty"":""http://auth.xboxlive.com"",""TokenType"":""JWT""}"
        Dim xblText As String = Await PostJsonAsync("https://user.auth.xboxlive.com/user/authenticate", xblBody, token).ConfigureAwait(False)
        Dim xbl As Dictionary(Of String, Object) = Json.ParseObject(xblText)
        Dim xblToken As String = Json.Str(xbl, "Token")
        If xblToken = "" Then Throw New Exception("Xbox Live 认证失败：" & Shorten(xblText))
        Dim uhs As String = ""
        Dim xui As List(Of Dictionary(Of String, Object)) = Json.Children(Json.Child(xbl, "DisplayClaims"), "xui")
        If xui.Count > 0 Then uhs = Json.Str(xui(0), "uhs")

        ' 2. XSTS
        Dim xstsBody As String = "{""Properties"":{""SandboxId"":""RETAIL"",""UserTokens"":[""" & Escape(xblToken) & """]}," +
                                 """RelyingParty"":""rp://api.minecraftservices.com/"",""TokenType"":""JWT""}"
        Dim xstsText As String = Await PostJsonAsync("https://xsts.auth.xboxlive.com/xsts/authorize", xstsBody, token).ConfigureAwait(False)
        Dim xsts As Dictionary(Of String, Object) = Json.ParseObject(xstsText)
        Dim xstsToken As String = Json.Str(xsts, "Token")
        If xstsToken = "" Then
            Dim xerr As String = Json.Str(xsts, "XErr")
            Throw New Exception(XstsMessage(xerr, xstsText))
        End If
        Dim xuid As String = ""
        Dim xui2 As List(Of Dictionary(Of String, Object)) = Json.Children(Json.Child(xsts, "DisplayClaims"), "xui")
        If xui2.Count > 0 Then
            xuid = Json.Str(xui2(0), "xid")
            If uhs = "" Then uhs = Json.Str(xui2(0), "uhs")
        End If

        ' 3. Minecraft
        Dim mcBody As String = "{""identityToken"":""XBL3.0 x=" & Escape(uhs) & ";" & Escape(xstsToken) & """}"
        Dim mcText As String = Await PostJsonAsync("https://api.minecraftservices.com/authentication/login_with_xbox", mcBody, token).ConfigureAwait(False)
        Dim mc As Dictionary(Of String, Object) = Json.ParseObject(mcText)
        Dim mcToken As String = Json.Str(mc, "access_token")
        If mcToken = "" Then Throw New Exception("Minecraft 认证失败：" & Shorten(mcText))
        Dim expiresIn As Integer = Json.Int(mc, "expires_in")

        ' 4. Profile
        Dim profileJson As String = Await GetWithBearerAsync("https://api.minecraftservices.com/minecraft/profile", mcToken, token).ConfigureAwait(False)
        Dim profile As Dictionary(Of String, Object) = Json.ParseObject(profileJson)
        Dim name As String = Json.Str(profile, "name")
        Dim uuid As String = Json.Str(profile, "id")
        If name = "" OrElse uuid = "" Then
            Throw New Exception("这个微软账号没有 Minecraft Java 版（未购买或资料读取失败）")
        End If

        Dim a As New JavaAccount()
        a.Name = name
        a.Uuid = uuid
        a.AccessToken = mcToken
        a.RefreshToken = refreshToken
        a.Xuid = xuid
        a.Kind = 1
        a.ExpiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn)).Ticks
        Return a
    End Function

    Private Shared Function XstsMessage(code As String, raw As String) As String
        Select Case code
            Case "2148916233" : Return "这个微软账号还没有 Xbox 档案，请先到 xbox.com 创建"
            Case "2148916235" : Return "Xbox Live 在你所在地区不可用"
            Case "2148916236", "2148916237" : Return "这个账号需要先完成 Xbox 年龄验证"
            Case "2148916238" : Return "未成年账号需要加入家庭组才能登录"
            Case Else : Return "XSTS 认证失败（" & code & "）：" & Shorten(raw)
        End Select
    End Function

    Private Shared Async Function PostFormAsync(url As String, form As Dictionary(Of String, String),
                                                token As CancellationToken) As Task(Of String)
        Using content As New FormUrlEncodedContent(form)
            Using res As HttpResponseMessage = Await Http.PostAsync(url, content, token).ConfigureAwait(False)
                Dim body As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                If Not res.IsSuccessStatusCode Then
                    Dim err As New Exception("HTTP " & CInt(res.StatusCode).ToString() & "： " & Shorten(body))
                    err.Data("body") = body
                    Throw err
                End If
                Return body
            End Using
        End Using
    End Function

    Private Shared Async Function PostJsonAsync(url As String, json As String, token As CancellationToken) As Task(Of String)
        Using content As New StringContent(json, Encoding.UTF8, "application/json")
            Using res As HttpResponseMessage = Await Http.PostAsync(url, content, token).ConfigureAwait(False)
                Dim body As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                If Not res.IsSuccessStatusCode Then Throw New Exception("HTTP " & CInt(res.StatusCode).ToString() & "： " & Shorten(body))
                Return body
            End Using
        End Using
    End Function

    Private Shared Async Function GetWithBearerAsync(url As String, bearer As String,
                                                     token As CancellationToken) As Task(Of String)
        Using req As New HttpRequestMessage(HttpMethod.Get, url)
            req.Headers.Authorization = New Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer)
            Using res As HttpResponseMessage = Await Http.SendAsync(req, token).ConfigureAwait(False)
                Dim body As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                If Not res.IsSuccessStatusCode Then Throw New Exception("HTTP " & CInt(res.StatusCode).ToString() & "： " & Shorten(body))
                Return body
            End Using
        End Using
    End Function

    Private Shared Function Escape(text As String) As String
        If text Is Nothing Then Return ""
        Return text.Replace("\", "\\").Replace("""", "\""")
    End Function

    Private Shared Function Shorten(text As String) As String
        If text Is Nothing Then Return ""
        If text.Length <= 200 Then Return text
        Return text.Substring(0, 200) & "…"
    End Function

End Class
