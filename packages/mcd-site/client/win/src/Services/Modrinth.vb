' Modrinth 开放 API：整合包与模组的搜索、版本列表。
'
' 只做客户端用得到的部分（不需要登录、不需要 API Key）：
'   /v2/search                     搜项目（按下载量排序，支持类型/游戏版本/加载器过滤）
'   /v2/project/{id}/version       某个项目在指定游戏版本 + 加载器下的文件列表
' 下载走 CDN 直链，和 PCL 一样对 files[].primary 取主文件。
Imports System
Imports System.Collections.Generic
Imports System.Net.Http
Imports System.Threading.Tasks

Friend Class ModrinthProject
    Public Property Id As String = ""
    Public Property Slug As String = ""
    Public Property Title As String = ""
    Public Property Description As String = ""
    Public Property Author As String = ""
    Public Property IconUrl As String = ""
    Public Property Downloads As Long = 0
    Public Property Categories As String = ""
    Public Property ProjectType As String = "modpack"

    Public ReadOnly Property DownloadsText As String
        Get
            If Downloads >= 1000000 Then Return (Downloads / 1000000.0).ToString("0.0") & "M 次下载"
            If Downloads >= 1000 Then Return (Downloads / 1000.0).ToString("0") & "K 次下载"
            Return Downloads.ToString() & " 次下载"
        End Get
    End Property
End Class

Friend Class ModrinthVersion
    Public Property Id As String = ""
    Public Property Name As String = ""
    Public Property VersionNumber As String = ""
    Public Property GameVersions As String = ""      ' 逗号分隔
    Public Property Loaders As String = ""           ' 逗号分隔
    Public Property FileUrl As String = ""
    Public Property FileName As String = ""
    Public Property FileSize As Long = 0
    Public Property Sha1 As String = ""
    Public Property ClientEnv As String = "required" ' required / optional / unsupported
    Public Property DatePublished As String = ""
    Public Property Downloads As Long = 0

    ''' <summary>界面上显示的一行说明。</summary>
    Public ReadOnly Property MetaText As String
        Get
            Dim parts As New List(Of String)()
            If VersionNumber <> "" Then parts.Add(VersionNumber)
            If GameVersions <> "" Then parts.Add(GameVersions)
            If Loaders <> "" Then parts.Add(Loaders)
            Return String.Join(" · ", parts.ToArray())
        End Get
    End Property
End Class

Friend NotInheritable Class Modrinth

    Public Const ApiBase As String = "https://api.modrinth.com/v2"

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(30)
        ' Modrinth 要求带能识别应用的 UA，否则会 403
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0 (https://mcd.wei.qzz.io)")
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/json")
    End Sub

    ''' <summary>
    ''' 搜项目。projectType：modpack / mod。
    ''' gameVersion / loader 为空表示不限制（loader 用 fabric/forge/neoforge/quilt）。
    ''' </summary>
    Public Shared Async Function SearchAsync(projectType As String, query As String,
                                             Optional gameVersion As String = "",
                                             Optional loader As String = "",
                                             Optional offset As Integer = 0,
                                             Optional limit As Integer = 20) As Task(Of List(Of ModrinthProject))
        Dim facetParts As New List(Of String)()
        facetParts.Add("[" & Chr(34) & "project_type:" & projectType & Chr(34) & "]")
        If gameVersion <> "" Then facetParts.Add("[" & Chr(34) & "versions:" & gameVersion & Chr(34) & "]")
        If loader <> "" Then facetParts.Add("[" & Chr(34) & "categories:" & loader & Chr(34) & "]")
        Dim facetsJson As String = "[" & String.Join(",", facetParts.ToArray()) & "]"

        Dim url As String = ApiBase & "/search?limit=" & limit.ToString() & "&offset=" & offset.ToString() &
                            "&index=downloads&facets=" & Uri.EscapeDataString(facetsJson)
        If Not String.IsNullOrWhiteSpace(query) Then url &= "&query=" & Uri.EscapeDataString(query.Trim())

        Dim text As String = Await Http.GetStringAsync(url).ConfigureAwait(False)
        Dim root As Dictionary(Of String, Object) = Json.ParseObject(text)
        Dim result As New List(Of ModrinthProject)()
        For Each row As Dictionary(Of String, Object) In Json.Children(root, "hits")
            Dim p As New ModrinthProject()
            p.Id = Json.Str(row, "project_id")
            p.Slug = Json.Str(row, "slug")
            p.Title = Json.Str(row, "title")
            p.Description = Json.Str(row, "description")
            p.Author = Json.Str(row, "author")
            p.IconUrl = Json.Str(row, "icon_url")
            p.Downloads = Json.Lng(row, "downloads")
            p.ProjectType = Json.Str(row, "project_type")
            Dim cats As New List(Of String)()
            For Each o As Object In Json.RawList(row, "display_categories")
                Dim s As String = TryCast(o, String)
                If s IsNot Nothing Then cats.Add(s)
            Next
            p.Categories = String.Join(", ", cats.ToArray())
            If p.Id <> "" Then result.Add(p)
        Next
        Return result
    End Function

    ''' <summary>某个项目在指定游戏版本 / 加载器下的文件（新的在前）。</summary>
    Public Shared Async Function VersionsAsync(projectId As String,
                                               Optional gameVersion As String = "",
                                               Optional loader As String = "") As Task(Of List(Of ModrinthVersion))
        Dim url As String = ApiBase & "/project/" & Uri.EscapeDataString(projectId) & "/version"
        Dim q As New List(Of String)()
        If gameVersion <> "" Then q.Add("game_versions=" & Uri.EscapeDataString("[" & Chr(34) & gameVersion & Chr(34) & "]"))
        If loader <> "" Then q.Add("loaders=" & Uri.EscapeDataString("[" & Chr(34) & loader & Chr(34) & "]"))
        If q.Count > 0 Then url &= "?" & String.Join("&", q.ToArray())

        Dim text As String = Await Http.GetStringAsync(url).ConfigureAwait(False)
        Dim result As New List(Of ModrinthVersion)()
        For Each row As Dictionary(Of String, Object) In Json.ParseObjectList(text)
            Dim v As New ModrinthVersion()
            v.Id = Json.Str(row, "id")
            v.Name = Json.Str(row, "name")
            v.VersionNumber = Json.Str(row, "version_number")
            v.DatePublished = Json.Str(row, "date_published")
            v.GameVersions = JoinRaw(row, "game_versions")
            v.Loaders = JoinRaw(row, "loaders")
            v.Downloads = Json.Lng(row, "downloads")
            Dim env As Dictionary(Of String, Object) = Json.Child(row, "environment")
            Dim client As String = Json.Str(env, "client")
            If client <> "" Then v.ClientEnv = client

            ' files[]：优先 primary，没有就取第一个
            Dim files As List(Of Dictionary(Of String, Object)) = Json.Children(row, "files")
            Dim pick As Dictionary(Of String, Object) = Nothing
            For Each f As Dictionary(Of String, Object) In files
                If Json.Bool(f, "primary") Then pick = f : Exit For
            Next
            If pick Is Nothing AndAlso files.Count > 0 Then pick = files(0)
            If pick IsNot Nothing Then
                v.FileUrl = Json.Str(pick, "url")
                v.FileName = Json.Str(pick, "filename")
                v.FileSize = Json.Lng(pick, "size")
                v.Sha1 = Json.Str(Json.Child(pick, "hashes"), "sha1")
            End If
            If v.Id <> "" Then result.Add(v)
        Next
        Return result
    End Function

    Private Shared Function JoinRaw(d As Dictionary(Of String, Object), key As String) As String
        Dim parts As New List(Of String)()
        For Each o As Object In Json.RawList(d, key)
            Dim s As String = TryCast(o, String)
            If s IsNot Nothing Then parts.Add(s)
        Next
        Return String.Join(", ", parts.ToArray())
    End Function

End Class
