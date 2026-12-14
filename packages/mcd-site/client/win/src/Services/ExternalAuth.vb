' 外置登录（authlib-injector）：LiteSkin 这类皮肤站用它。
'
' 和 PCL 的做法一致：
'   1. POST <server>/authserver/authenticate 换 accessToken + 角色
'   2. 准备 authlib-injector.jar（BMCLAPI 镜像）
'   3. 启动时加 -javaagent + -Dauthlibinjector.yggdrasil.prefetched=<base64(server 元数据)>
' 这样游戏会把皮肤站的账号当正版账号用，皮肤/披风也跟着皮肤站走。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Net.Http
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Friend NotInheritable Class ExternalAuth

    Public Const DefaultServer As String = "https://littleskin.cn/api/yggdrasil"

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(30)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0")
    End Sub

    Public Shared ReadOnly Property AgentPath As String
        Get
            Return IO.Path.Combine(JavaInstaller.GameRoot(), "authlib-injector.jar")
        End Get
    End Property

    Private Shared ReadOnly Property PrefetchFile As String
        Get
            Return IO.Path.Combine(AppConfig.DataDir, "authlib-prefetched.txt")
        End Get
    End Property

    ''' <summary>用皮肤站账号密码换一个可启动的身份。</summary>
    Public Shared Async Function LoginAsync(server As String, username As String, password As String,
                                            token As CancellationToken) As Task(Of JavaAccount)
        Dim baseUrl As String = NormalizeServer(server)
        If username = "" OrElse password = "" Then Throw New Exception("请填写邮箱/用户名和密码")
        Dim clientToken As String = Guid.NewGuid().ToString("N")
        Dim body As String = "{""username"":""" & Esc(username) & """,""password"":""" & Esc(password) & """," +
                             """clientToken"":""" & clientToken & """," +
                             """agent"":{""name"":""Minecraft"",""version"":1},""requestUser"":false}"
        Dim text As String
        Try
            text = Await PostJsonAsync(baseUrl & "/authserver/authenticate", body, token).ConfigureAwait(False)
        Catch ex As Exception
            Throw New Exception("登录失败：" & ex.Message & "（检查服务器地址与账号密码）")
        End Try
        Dim root As Dictionary(Of String, Object) = Json.ParseObject(text)
        Dim accessToken As String = Json.Str(root, "accessToken")
        If accessToken = "" Then Throw New Exception("皮肤站没有返回 accessToken：" & Shorten(text))
        Dim profile As Dictionary(Of String, Object) = Json.Child(root, "selectedProfile")
        Dim name As String = Json.Str(profile, "name")
        Dim uuid As String = Json.Str(profile, "id")
        If name = "" Then
            Dim profiles As List(Of Dictionary(Of String, Object)) = Json.Children(root, "availableProfiles")
            If profiles.Count > 0 Then
                name = Json.Str(profiles(0), "name")
                uuid = Json.Str(profiles(0), "id")
            End If
        End If
        If name = "" Then Throw New Exception("这个账号还没有创建游戏角色，请先到皮肤站新建角色")

        Dim acct As New JavaAccount()
        acct.Kind = 2
        acct.Name = name
        acct.Uuid = uuid
        acct.AccessToken = accessToken
        acct.ClientToken = Json.Str(root, "clientToken")
        If acct.ClientToken = "" Then acct.ClientToken = clientToken
        acct.Server = baseUrl

        ' 把服务器元数据缓存下来：启动时 base64 直接塞给 authlib-injector，省一次网络请求
        Try
            Dim meta As String = Await Http.GetStringAsync(baseUrl).ConfigureAwait(False)
            If meta <> "" Then File.WriteAllText(PrefetchFile, meta, New UTF8Encoding(False))
        Catch ex As Exception
            Logger.Warn("获取皮肤站元数据失败：" & ex.Message)
        End Try
        ' 准备好注入器，否则启动时游戏还是正版验证
        Try
            Await EnsureAgentAsync(token).ConfigureAwait(False)
        Catch ex As Exception
            Logger.Warn("authlib-injector 下载失败：" & ex.Message)
        End Try
        Return acct
    End Function

    ''' <summary>确保 authlib-injector.jar 存在（BMCLAPI 镜像，几十 KB）。</summary>
    Public Shared Async Function EnsureAgentAsync(token As CancellationToken) As Task(Of String)
        Dim path As String = AgentPath
        Try
            If File.Exists(path) AndAlso New FileInfo(path).Length > 100 * 1024 Then Return path
        Catch
        End Try
        Dim metaText As String = Await Http.GetStringAsync("https://bmclapi2.bangbang93.com/mirrors/authlib-injector/artifact/latest.json").ConfigureAwait(False)
        Dim meta As Dictionary(Of String, Object) = Json.ParseObject(metaText)
        Dim url As String = Json.Str(meta, "download_url")
        If url = "" Then Throw New Exception("镜像没有返回下载地址")
        Dim bytes As Byte() = Await Http.GetByteArrayAsync(url).ConfigureAwait(False)
        If bytes Is Nothing OrElse bytes.Length < 10240 Then Throw New Exception("下载到的注入器文件异常")
        Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
        File.WriteAllBytes(path, bytes)
        Logger.Info("authlib-injector 已下载：" & Json.Str(meta, "version"))
        Return path
    End Function

    ''' <summary>启动参数里要用的 base64 元数据（读不到就走空串，注入器会自己请求）。</summary>
    Public Shared Function PrefetchedBase64() As String
        Try
            If Not File.Exists(PrefetchFile) Then Return ""
            Dim text As String = File.ReadAllText(PrefetchFile, Encoding.UTF8)
            If text.Trim() = "" Then Return ""
            Return Convert.ToBase64String(Encoding.UTF8.GetBytes(text))
        Catch
            Return ""
        End Try
    End Function

    Public Shared Function NormalizeServer(server As String) As String
        Dim s As String = If(server, "").Trim()
        If s = "" Then s = DefaultServer
        If Not s.StartsWith("http", StringComparison.OrdinalIgnoreCase) Then s = "https://" & s
        Return s.TrimEnd("/"c)
    End Function

    Private Shared Async Function PostJsonAsync(url As String, json As String, token As CancellationToken) As Task(Of String)
        Using content As New StringContent(json, Encoding.UTF8, "application/json")
            Using res As HttpResponseMessage = Await Http.PostAsync(url, content, token).ConfigureAwait(False)
                Dim body As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                If Not res.IsSuccessStatusCode Then Throw New Exception("HTTP " & CInt(res.StatusCode).ToString() & " " & Shorten(body))
                Return body
            End Using
        End Using
    End Function

    Private Shared Function Esc(text As String) As String
        If text Is Nothing Then Return ""
        Return text.Replace("\", "\\").Replace("""", "\""")
    End Function

    Private Shared Function Shorten(text As String) As String
        If text Is Nothing Then Return ""
        If text.Length <= 160 Then Return text
        Return text.Substring(0, 160) & "…"
    End Function

End Class
