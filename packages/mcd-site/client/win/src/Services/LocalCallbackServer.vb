' 本地 OAuth 回调服务器：https://127.0.0.1:28319/callback
'
' 站点 OAuth 的 redirect_uri 硬性要求 https，所以这里不是普通 HttpListener，
' 而是 TcpListener + SslStream，用构建时生成的自签证书（SAN: IP 127.0.0.1 / DNS localhost）。
' 证书只用于本机环回，浏览器首次会提示不受信任，可在设置页一键加入当前用户根证书。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Net
Imports System.Net.Security
Imports System.Net.Sockets
Imports System.Security.Authentication
Imports System.Security.Cryptography.X509Certificates
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Friend NotInheritable Class LocalCallbackServer

    Public Event CallbackReceived(code As String, state As String, errorCode As String, errorDescription As String)
    Public Event StatusChanged(text As String)

    Private _listener As TcpListener = Nothing
    Private _cert As X509Certificate2 = Nothing
    Private _cts As CancellationTokenSource = Nothing
    Private _running As Boolean = False

    Public ReadOnly Property IsRunning As Boolean
        Get
            Return _running
        End Get
    End Property

    Public Function Start() As Boolean
        If _running Then Return True
        Try
            Dim bytes As Byte() = AppConfig.ReadResourceBytes("localhost.pfx", "MCDownload.localhost.pfx")
            If bytes Is Nothing OrElse bytes.Length = 0 Then
                RaiseEvent StatusChanged("缺少本地回调证书 localhost.pfx，请重新运行构建脚本")
                Return False
            End If
            _cert = New X509Certificate2(bytes, AppConfig.LocalCertPassword,
                                         X509KeyStorageFlags.Exportable Or X509KeyStorageFlags.PersistKeySet)
            _listener = New TcpListener(IPAddress.Loopback, AppConfig.OAuthCallbackPort)
            _listener.Start()
            _cts = New CancellationTokenSource()
            _running = True
            RaiseEvent StatusChanged("本地回调服务已启动：https://127.0.0.1:" & AppConfig.OAuthCallbackPort.ToString() & "/callback")
            Dim ignore = Task.Run(Function() ListenLoopAsync(_cts.Token))
            Return True
        Catch ex As Exception
            _running = False
            RaiseEvent StatusChanged("本地回调服务启动失败：" & ex.Message & "（端口 " & AppConfig.OAuthCallbackPort.ToString() & " 可能被占用）")
            Logger.Error("本地回调服务启动失败", ex)
            Return False
        End Try
    End Function

    Public Sub [Stop]()
        _running = False
        Try
            If _cts IsNot Nothing Then _cts.Cancel()
        Catch
        End Try
        Try
            If _listener IsNot Nothing Then _listener.Stop()
        Catch
        End Try
        RaiseEvent StatusChanged("本地回调服务已停止")
    End Sub

    Private Async Function ListenLoopAsync(token As CancellationToken) As Task
        Try
            While Not token.IsCancellationRequested
                Dim tcp As TcpClient = Await _listener.AcceptTcpClientAsync().ConfigureAwait(False)
                Dim ignored = Task.Run(Function() HandleClientAsync(tcp, token))
            End While
        Catch ex As ObjectDisposedException
        Catch ex As SocketException
        Catch ex As Exception
            Logger.Warn("回调监听循环结束：" & ex.Message)
        End Try
    End Function

    Private Async Function HandleClientAsync(tcp As TcpClient, token As CancellationToken) As Task
        Dim requestLine As String = ""
        Try
            Using tcp
                tcp.ReceiveTimeout = 15000
                tcp.SendTimeout = 15000
                Using ssl As New SslStream(tcp.GetStream(), False)
                    Dim protocols As SslProtocols = CType(3072, SslProtocols) ' Tls12
                    Try
                        protocols = protocols Or CType(768, SslProtocols)      ' Tls11
                        protocols = protocols Or CType(192, SslProtocols)      ' Tls
                    Catch
                    End Try
                    Await ssl.AuthenticateAsServerAsync(_cert, False, protocols, False).ConfigureAwait(False)
                    Using reader As New StreamReader(ssl, Encoding.ASCII, False, 1024, True)
                        Dim line As String = Await reader.ReadLineAsync().ConfigureAwait(False)
                        If line IsNot Nothing Then requestLine = line
                        ' 读完请求头，避免半关闭连接卡住
                        For i As Integer = 0 To 40
                            Dim h As String = Await reader.ReadLineAsync().ConfigureAwait(False)
                            If h Is Nothing OrElse h = "" Then Exit For
                        Next
                    End Using
                    Await SendPageAsync(ssl, "登录请求已收到", "可以关闭这个页面，回到 MCDownload 客户端继续。").ConfigureAwait(False)
                End Using
            End Using
        Catch ex As Exception
            Logger.Warn("回调连接处理失败：" & ex.Message)
            Return
        End Try

        If Not requestLine.StartsWith("GET ", StringComparison.OrdinalIgnoreCase) Then Return
        Dim parts As String() = requestLine.Split(" "c)
        If parts.Length < 2 Then Return
        Dim raw As String = parts(1)
        If Not raw.StartsWith("/callback", StringComparison.OrdinalIgnoreCase) Then Return
        Dim qAt As Integer = raw.IndexOf("?"c)
        Dim query As String = If(qAt >= 0, raw.Substring(qAt + 1), "")
        Dim p As Dictionary(Of String, String) = ParseQuery(query)
        Dim code As String = Q(p, "code")
        Dim state As String = Q(p, "state")
        Dim errCode As String = Q(p, "error")
        Dim errDesc As String = Q(p, "error_description")
        Logger.Info("收到 OAuth 回调（code=" & If(code = "", "无", "有") & "，error=" & errCode & "）")
        RaiseEvent CallbackReceived(code, state, errCode, errDesc)
    End Function

    Private Shared Async Function SendPageAsync(ssl As SslStream, title As String, body As String) As Task
        Dim html As String = "<!doctype html><html lang=""zh-CN""><head><meta charset=""utf-8"">" &
            "<title>" & title & "</title><style>body{background:#1e1e1f;color:#f4f6f9;font-family:Segoe UI,Microsoft YaHei,sans-serif;" &
            "display:flex;align-items:center;justify-content:center;height:100vh;margin:0}div{border:2px solid #000;" &
            "background:#313233;padding:28px 36px;max-width:520px;line-height:1.8}h1{font-size:18px;color:#a0e081;margin:0 0 12px}" &
            "</style></head><body><div><h1>" & title & "</h1><p>" & body & "</p></div></body></html>"
        Dim payload As Byte() = Encoding.UTF8.GetBytes(html)
        Dim header As String = "HTTP/1.1 200 OK" & vbCrLf &
            "Content-Type: text/html; charset=utf-8" & vbCrLf &
            "Content-Length: " & payload.Length.ToString() & vbCrLf &
            "Connection: close" & vbCrLf &
            "Cache-Control: no-store" & vbCrLf & vbCrLf
        Dim headBytes As Byte() = Encoding.ASCII.GetBytes(header)
        Await ssl.WriteAsync(headBytes, 0, headBytes.Length).ConfigureAwait(False)
        Await ssl.WriteAsync(payload, 0, payload.Length).ConfigureAwait(False)
        Await ssl.FlushAsync().ConfigureAwait(False)
    End Function

    Private Shared Function ParseQuery(query As String) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each pair As String In query.Split("&"c)
            If pair = "" Then Continue For
            Dim i As Integer = pair.IndexOf("="c)
            Dim k As String = If(i >= 0, pair.Substring(0, i), pair)
            Dim v As String = If(i >= 0, pair.Substring(i + 1), "")
            result(Uri.UnescapeDataString(k.Replace("+"c, " "c))) = Uri.UnescapeDataString(v.Replace("+"c, " "c))
        Next
        Return result
    End Function

    Private Shared Function Q(d As Dictionary(Of String, String), key As String) As String
        If d.ContainsKey(key) Then Return d(key)
        Return ""
    End Function

End Class
