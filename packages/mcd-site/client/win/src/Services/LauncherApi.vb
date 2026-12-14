' 启动器下载 + 站点额度（签到 / 购买加成）。
'
' 数据链路（与 cf-worker-api/src/routes/mcdownload.ts、mail-worker/src/routes/mail.ts 一致）：
'   GET  /mcdownload/{fcl|axolotl}/version_list          -> {versions:[{name,assets_files:[...]}]}
'   GET  /mcdownload/{fcl|axolotl}/download_link?version=&asset= -> {data:{data:{downloads:[...]}}}
'   GET  https://mail.ruanhor.dpdns.org/mail/score/get   -> {code:0,data:{...}}
'   POST /mail/score/sign
'   GET  /mail/yidong/boost   /  POST /mail/yidong/boost/buy {type,count}
' 邮件那组走 Bearer 令牌（与桌面端 OAuth 同一账号体系）。
Imports System
Imports System.Collections.Generic
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Threading.Tasks

Friend Class LauncherVersion
    Public Property Name As String = ""
    Public Property PublishedAt As String = ""
    Public Property Assets As New List(Of LauncherAsset)()
End Class

Friend Class LauncherAsset
    Public Property Name As String = ""
    Public Property Size As Long = 0
End Class

Friend NotInheritable Class LauncherApi

    Public Const MailBase As String = "https://mail.ruanhor.dpdns.org"

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(40)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36")
    End Sub

    ''' <summary>启动器版本列表（FCL / Axolotl）。source 取 "fcl" 或 "axolotl"。</summary>
    Public Shared Async Function GetVersionsAsync(source As String) As Task(Of List(Of LauncherVersion))
        Dim text As String = Await ApiClient.GetTextPublicAsync("/mcdownload/" & source & "/version_list").ConfigureAwait(False)
        Dim env As Dictionary(Of String, Object) = Json.ParseObject(text)
        If Json.Lng(env, "code") <> 200 Then Throw New Exception(If(Json.Str(env, "message"), "拉取启动器版本失败"))
        Dim result As New List(Of LauncherVersion)()
        For Each row As Dictionary(Of String, Object) In Json.Children(env, "versions")
            Dim v As New LauncherVersion()
            v.Name = Json.Str(row, "name")
            v.PublishedAt = Json.Str(row, "created_at")
            For Each a As Dictionary(Of String, Object) In Json.Children(row, "assets_files")
                Dim asset As New LauncherAsset()
                asset.Name = Json.Str(a, "name")
                asset.Size = Json.Lng(a, "size")
                If asset.Name Like "*.apk" Then v.Assets.Add(asset)
            Next
            If v.Assets.Count > 0 Then result.Add(v)
        Next
        Return result
    End Function

    ''' <summary>某个资产的下载直链（优先移动云盘，回落到 GitHub）。</summary>
    Public Shared Async Function GetDownloadAsync(source As String, version As String, asset As String) As Task(Of String)
        Dim path As String = "/mcdownload/" & source & "/download_link?version=" & Uri.EscapeDataString(version) &
                             "&asset=" & Uri.EscapeDataString(asset)
        Dim text As String = Await ApiClient.GetTextPublicAsync(path).ConfigureAwait(False)
        Dim env As Dictionary(Of String, Object) = Json.ParseObject(text)
        If Json.Lng(env, "code") <> 200 Then Throw New Exception(If(Json.Str(env, "data"), "获取下载地址失败"))
        For Each row As Dictionary(Of String, Object) In Json.Children(Json.Child(Json.Child(env, "data"), "data"), "downloads")
            Dim url As String = Json.Str(row, "url")
            If url <> "" Then Return url
        Next
        Throw New Exception("没有可用的下载地址")
    End Function

    ' ---------------- 站点额度（邮件服务）----------------

    Private Shared Async Function MailRequestAsync(path As String, Optional postJson As String = Nothing) As Task(Of Dictionary(Of String, Object))
        Dim token As String = Await AppState.Auth.EnsureValidTokenAsync().ConfigureAwait(False)
        If String.IsNullOrEmpty(token) Then Throw New Exception("请先在「设置」里登录账号")
        Using req As New HttpRequestMessage(If(postJson Is Nothing, HttpMethod.Get, HttpMethod.Post), MailBase & path)
            req.Headers.Authorization = New AuthenticationHeaderValue("Bearer", token)
            If postJson IsNot Nothing Then
                req.Content = New StringContent(postJson, System.Text.Encoding.UTF8, "application/json")
            End If
            Using res As HttpResponseMessage = Await Http.SendAsync(req).ConfigureAwait(False)
                Dim body As String = Await res.Content.ReadAsStringAsync().ConfigureAwait(False)
                Dim env As Dictionary(Of String, Object)
                Try
                    env = Json.ParseObject(body)
                Catch
                    Throw New Exception("服务返回异常（HTTP " & CInt(res.StatusCode).ToString() & "）")
                End Try
                If CInt(res.StatusCode) = 401 OrElse CInt(res.StatusCode) = 403 Then
                    Throw New Exception("站点额度暂时读不到：当前登录令牌不被额度服务接受（需要服务端放开 scope）")
                End If
                If Json.Lng(env, "code") <> 0 Then Throw New Exception(If(Json.Str(env, "message"), "请求失败（code " & Json.Lng(env, "code").ToString() & "）"))
                Return env
            End Using
        End Using
    End Function

    ''' <summary>额度总览：积分 + 两种加成（下载 / 解析）。</summary>
    Public Class QuotaInfo
        Public Score As Long = 0
        Public DownloadBoost As Long = 0
        Public ListBoost As Long = 0
        Public DownloadCost As Long = 150
        Public ListCost As Long = 120
        ' 站点的基础额度（服务端写死：下载 20/天，解析 4/天）
        Public ReadOnly Property DownloadTotal As Long
            Get
                Return 20 + DownloadBoost
            End Get
        End Property
        Public ReadOnly Property ListTotal As Long
            Get
                Return 4 + ListBoost
            End Get
        End Property
    End Class

    Public Shared Async Function GetQuotaAsync() As Task(Of QuotaInfo)
        Dim env As Dictionary(Of String, Object) = Await MailRequestAsync("/mail/yidong/boost").ConfigureAwait(False)
        Dim d As Dictionary(Of String, Object) = Json.Child(env, "data")
        Dim q As New QuotaInfo()
        q.Score = Json.Lng(d, "score")
        q.DownloadBoost = Json.Lng(d, "downloadBoost")
        q.ListBoost = Json.Lng(d, "listBoost")
        If Json.Lng(d, "downloadCost") > 0 Then q.DownloadCost = Json.Lng(d, "downloadCost")
        If Json.Lng(d, "listCost") > 0 Then q.ListCost = Json.Lng(d, "listCost")
        Return q
    End Function

    ''' <summary>签到；返回提示文案。</summary>
    Public Shared Async Function SignInAsync() As Task(Of String)
        Try
            Dim env As Dictionary(Of String, Object) = Await MailRequestAsync("/mail/score/sign", "{}").ConfigureAwait(False)
            Dim d As Dictionary(Of String, Object) = Json.Child(env, "data")
            Return "签到成功：+" & Json.Lng(d, "scoreReward").ToString() & " 积分，现有 " & Json.Lng(d, "totalScore").ToString()
        Catch ex As Exception
            If ex.Message.Contains("已签到") OrElse ex.Message.Contains("already") Then Return "今天已经签过到了"
            Throw
        End Try
    End Function

    ''' <summary>额度加成情况（每日下载次数上限可买）。</summary>
    Public Shared Async Function GetBoostAsync() As Task(Of String)
        Dim env As Dictionary(Of String, Object) = Await MailRequestAsync("/mail/yidong/boost").ConfigureAwait(False)
        Dim d As Dictionary(Of String, Object) = Json.Child(env, "data")
        Return "下载加成 +" & Json.Lng(d, "download").ToString() &
               " · 列表加成 +" & Json.Lng(d, "list").ToString()
    End Function

    ''' <summary>买加成：type = "download"（150 分）或 "list"（120 分）。</summary>
    Public Shared Async Function BuyBoostAsync(type As String, count As Integer) As Task(Of String)
        Dim body As String = "{""type"":""" & type & """,""count"":" & count.ToString() & "}"
        Dim env As Dictionary(Of String, Object) = Await MailRequestAsync("/mail/yidong/boost/buy", body).ConfigureAwait(False)
        Dim d As Dictionary(Of String, Object) = Json.Child(env, "data")
        Return "兑换成功，花掉 " & Json.Lng(d, "spent").ToString() & " 积分，剩余 " & Json.Lng(d, "score").ToString()
    End Function

End Class
