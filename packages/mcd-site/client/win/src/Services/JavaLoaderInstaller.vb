' 加载器安装：Fabric 走 meta 接口拿 profile JSON；Forge / NeoForge 跑官方 installer（--installClient）。
' 装完后统一落到 <游戏根>\versions\<版本名>\<版本名>.json，和原版同一套启动逻辑。
Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks

Friend Class LoaderInfo
    Public Property Kind As String = "vanilla"     ' vanilla | fabric | forge | neoforge
    Public Property Version As String = ""
    Public Property GameVersion As String = ""

    Public ReadOnly Property Display As String
        Get
            If Kind = "vanilla" Then Return "原版 " & GameVersion
            Return Kind & " " & Version & "（" & GameVersion & "）"
        End Get
    End Property

    ''' <summary>装完后的版本目录名。</summary>
    Public ReadOnly Property InstalledId As String
        Get
            If Kind = "vanilla" Then Return GameVersion
            If Kind = "fabric" Then Return GameVersion & "-fabric-" & Version
            Return GameVersion & "-" & Kind & "-" & Version
        End Get
    End Property
End Class

Friend NotInheritable Class JavaLoaderInstaller

    Private Shared ReadOnly Http As New HttpClient()

    Shared Sub New()
        Http.Timeout = TimeSpan.FromSeconds(60)
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("MCDownload-WinClient/1.0")
    End Sub

    ''' <summary>Fabric 加载器版本列表（新版在前）。</summary>
    Public Shared Async Function GetFabricLoadersAsync(mc As String) As Task(Of List(Of String))
        Dim text As String = Await Http.GetStringAsync(JavaInstaller.MirrorBase & "/fabric-meta/v2/versions/loader/" & mc).ConfigureAwait(False)
        Dim list As New List(Of String)()
        For Each row As Dictionary(Of String, Object) In Json.ParseObjectList(text)
            Dim loader As Dictionary(Of String, Object) = Json.Child(row, "loader")
            Dim ver As String = Json.Str(loader, "version")
            If ver <> "" AndAlso Not list.Contains(ver) Then list.Add(ver)
        Next
        Return list
    End Function

    ''' <summary>装 Fabric：拿 profile JSON 落盘，再补它自己的库。</summary>
    Public Shared Async Function InstallFabricAsync(mc As String, loader As String,
                                                    progress As IProgress(Of JavaProgress),
                                                    token As CancellationToken) As Task(Of String)
        progress.Report(New JavaProgress With {.Stage = "获取 Fabric 配置", .Total = 1})
        Dim url As String = JavaInstaller.MirrorBase & "/fabric-meta/v2/versions/loader/" & mc & "/" & loader & "/profile/json"
        Dim text As String = Await Http.GetStringAsync(url).ConfigureAwait(False)
        Dim profile As Dictionary(Of String, Object) = Json.ParseObject(text)
        Dim id As String = mc & "-fabric-" & loader
        Dim vdir As String = IO.Path.Combine(JavaInstaller.GameRoot(), "versions", id)
        Directory.CreateDirectory(vdir)
        Dim vjsonPath As String = IO.Path.Combine(vdir, id & ".json")
        File.WriteAllText(vjsonPath, text)

        ' profile 里的 libraries 要单独下（原版的库在原版目录里，启动时会合并）
        Dim jobs As New List(Of Tuple(Of String, String))()
        For Each libItem As Dictionary(Of String, Object) In Json.Children(profile, "libraries")
            Dim name As String = Json.Str(libItem, "name")            ' group:artifact:version
            Dim dl As Dictionary(Of String, Object) = Json.Child(libItem, "downloads")
            Dim artifact As Dictionary(Of String, Object) = Json.Child(dl, "artifact")
            Dim u As String = Json.Str(artifact, "url")
            Dim path As String = Json.Str(artifact, "path")
            If u <> "" AndAlso path <> "" Then
                jobs.Add(Tuple.Create(u, IO.Path.Combine(JavaInstaller.GameRoot(), "libraries", path.Replace("/"c, "\"c))))
            Else
                ' 没有 downloads 段的老格式：按 maven 坐标拼 fabric maven
                Dim parts As String() = name.Split(":"c)
                If parts.Length >= 3 Then
                    Dim p2 As String = parts(0).Replace("."c, "/"c) & "/" & parts(1) & "/" & parts(2) & "/" & parts(1) & "-" & parts(2) & ".jar"
                    jobs.Add(Tuple.Create(MirrorMaven("https://maven.fabricmc.net/" & p2),
                                          IO.Path.Combine(JavaInstaller.GameRoot(), "libraries", p2.Replace("/"c, "\"c))))
                End If
            End If
        Next

        Dim done As Integer = 0
        For Each job As Tuple(Of String, String) In jobs
            token.ThrowIfCancellationRequested()
            Try
                Await DownloadFileAsync(job.Item1, job.Item2, token).ConfigureAwait(False)
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception
                Logger.Warn("Fabric 库下载失败：" & job.Item2 & " · " & ex.Message)
            End Try
            done += 1
            progress.Report(New JavaProgress With {.Stage = "下载 Fabric 库", .Done = done, .Total = jobs.Count})
        Next
        Return id
    End Function

    ''' <summary>Forge / NeoForge：下官方 installer 再跑 --installClient。</summary>
    Public Shared Async Function InstallForgeAsync(kind As String, mc As String, loader As String,
                                                   progress As IProgress(Of JavaProgress),
                                                   token As CancellationToken) As Task(Of String)
        Dim root As String = JavaInstaller.GameRoot()
        Dim installerUrl As String
        If kind = "neoforge" Then
            ' NeoForge 版本号就是它自己的（1.21.1 -> 21.1.x），maven 路径按版本号分段
            installerUrl = "https://maven.neoforged.net/releases/net/neoforged/neoforge/" & loader &
                           "/neoforge-" & loader & "-installer.jar"
        Else
            installerUrl = "https://maven.minecraftforge.net/net/minecraftforge/forge/" & mc & "-" & loader &
                           "/forge-" & mc & "-" & loader & "-installer.jar"
        End If
        Dim instPath As String = IO.Path.Combine(root, "installers", kind & "-" & mc & "-" & loader & "-installer.jar")
        progress.Report(New JavaProgress With {.Stage = "下载安装器", .Total = 1})
        ' 安装器先走 BMCLAPI 的 maven 代理，失败再回官方
        Await DownloadWithFallbackAsync(MirrorMaven(installerUrl), installerUrl, instPath, token).ConfigureAwait(False)

        Dim java As JavaRuntime = JavaEnv.Pick(8)
        If java Is Nothing Then Throw New Exception("没找到 Java，无法运行安装器")

        progress.Report(New JavaProgress With {.Stage = "运行安装器（需要一两分钟）", .Total = 1})
        Dim psi As New ProcessStartInfo(java.Path) With {
            .UseShellExecute = False, .RedirectStandardOutput = True, .RedirectStandardError = True,
            .CreateNoWindow = True, .WorkingDirectory = root}
        psi.Arguments = "-jar " & Chr(34) & instPath & Chr(34) & " --installClient " & Chr(34) & root & Chr(34)
        Dim log As New Text.StringBuilder()
        Using p As Process = Process.Start(psi)
            AddHandler p.OutputDataReceived, Sub(s, e)
                                                 If e.Data IsNot Nothing Then SyncLock log : log.AppendLine(e.Data) : End SyncLock
                                             End Sub
            AddHandler p.ErrorDataReceived, Sub(s, e)
                                                If e.Data IsNot Nothing Then SyncLock log : log.AppendLine(e.Data) : End SyncLock
                                            End Sub
            p.BeginOutputReadLine()
            p.BeginErrorReadLine()
            Await Task.Run(Sub() p.WaitForExit()).ConfigureAwait(False)
            If p.ExitCode <> 0 Then
                Throw New Exception("安装器退出码 " & p.ExitCode.ToString() & "：" & Shorten(log.ToString()))
            End If
        End Using

        Dim id As String = If(kind = "neoforge", mc & "-neoforge-" & loader, mc & "-forge-" & loader)
        If File.Exists(IO.Path.Combine(root, "versions", id, id & ".json")) Then Return id
        ' 有些版本目录名和我们的规则不一致，扫一遍找到最新创建的那个
        Dim latest As String = ""
        Dim latestTime As DateTime = DateTime.MinValue
        For Each d As String In Directory.GetDirectories(IO.Path.Combine(root, "versions"))
            Dim nm As String = IO.Path.GetFileName(d)
            If Not nm.StartsWith(mc & "-" & kind, StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim t As DateTime = Directory.GetLastWriteTime(d)
            If t > latestTime Then latestTime = t : latest = nm
        Next
        If latest = "" Then Throw New Exception("安装器跑完了但没找到版本目录：" & Shorten(log.ToString()))
        Return latest
    End Function

    ''' <summary>Forge 可选版本（promotions 里的 recommended / latest）。</summary>
    Public Shared Async Function GetForgeVersionsAsync(mc As String) As Task(Of List(Of String))
        Dim list As New List(Of String)()
        Try
            Dim text As String = Await Http.GetStringAsync("https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json").ConfigureAwait(False)
            Dim promos As Dictionary(Of String, Object) = Json.Child(Json.ParseObject(text), "promos")
            For Each suffix As String In New String() {"-recommended", "-latest"}
                Dim v As String = Json.Str(promos, mc & suffix)
                If v <> "" AndAlso Not list.Contains(v) Then list.Add(v)
            Next
        Catch ex As Exception
            Logger.Warn("Forge 版本获取失败：" & ex.Message)
        End Try
        Return list
    End Function

    ''' <summary>NeoForge 可选版本：走 BMCLAPI 按 MC 版本的列表，比拉 maven 全量再过滤快得多。</summary>
    Public Shared Async Function GetNeoForgeVersionsAsync(mc As String) As Task(Of List(Of String))
        Dim list As New List(Of String)()
        Try
            Dim text As String = Await Http.GetStringAsync(JavaInstaller.MirrorBase & "/neoforge/list/" & mc).ConfigureAwait(False)
            For Each row As Dictionary(Of String, Object) In Json.ParseObjectList(text)
                Dim v As String = Json.Str(row, "version")
                If v = "" Then v = Json.Str(row, "rawVersion").Replace("neoforge-", "")
                If v = "" OrElse v.Contains("-beta") Then Continue For
                If Not list.Contains(v) Then list.Add(v)
            Next
        Catch ex As Exception
            Logger.Warn("NeoForge 版本获取失败：" & ex.Message)
        End Try
        Return list
    End Function

    ''' <summary>OptiFine 版本列表（BMCLAPI 镜像，返回安装器文件名）。</summary>
    Public Shared Async Function GetOptiFineVersionsAsync(mc As String) As Task(Of List(Of String))
        Dim list As New List(Of String)()
        Try
            Dim text As String = Await Http.GetStringAsync(JavaInstaller.MirrorBase & "/optifine/" & mc).ConfigureAwait(False)
            For Each row As Dictionary(Of String, Object) In Json.ParseObjectList(text)
                Dim fn As String = Json.Str(row, "filename")
                If fn <> "" Then list.Add(fn)
            Next
        Catch ex As Exception
            Logger.Warn("OptiFine 列表获取失败：" & ex.Message)
        End Try
        Return list
    End Function

    ''' <summary>OptiFine 只有图形安装器：下好之后直接拉起来，由用户点 Install。</summary>
    Public Shared Async Function InstallOptiFineAsync(mc As String, fileName As String,
                                                      progress As IProgress(Of JavaProgress),
                                                      token As CancellationToken) As Task(Of String)
        Dim url As String = JavaInstaller.MirrorBase & "/optifine/" & mc & "/" & Uri.EscapeDataString(fileName)
        Dim dest As String = IO.Path.Combine(JavaInstaller.GameRoot(), "installers", fileName)
        progress.Report(New JavaProgress With {.Stage = "下载 OptiFine 安装器", .Total = 1})
        Await DownloadFileAsync(url, dest, token).ConfigureAwait(False)
        Dim java As JavaRuntime = JavaEnv.Pick(8)
        If java Is Nothing Then Throw New Exception("没找到 Java，无法运行 OptiFine 安装器")
        Process.Start(New ProcessStartInfo(java.Path, "-jar " & Chr(34) & dest & Chr(34)) With {.UseShellExecute = False})
        Return "已打开 OptiFine 安装器，点 Install 装到游戏目录即可"
    End Function

    Private Shared Function Shorten(text As String) As String
        If text.Length <= 300 Then Return text
        Return text.Substring(text.Length - 300)
    End Function

    ''' <summary>把各家 maven 地址映射到 BMCLAPI 的 /maven 代理。</summary>
    Private Shared Function MirrorMaven(url As String) As String
        For Each mavenHost As String In New String() {
            "https://maven.fabricmc.net/",
            "https://maven.minecraftforge.net/",
            "https://maven.neoforged.net/releases/",
            "https://libraries.minecraft.net/"}
            If url.StartsWith(mavenHost, StringComparison.OrdinalIgnoreCase) Then
                Return JavaInstaller.MirrorBase & "/maven/" & url.Substring(mavenHost.Length)
            End If
        Next
        Return url
    End Function

    ''' <summary>先试主源，失败自动换备用源。</summary>
    Private Shared Async Function DownloadWithFallbackAsync(primary As String, fallback As String,
                                                           dest As String, token As CancellationToken) As Task
        Dim firstError As Exception = Nothing
        Try
            Await DownloadFileAsync(primary, dest, token).ConfigureAwait(False)
            Return
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception
            firstError = ex
            Logger.Warn("主源下载失败：" & primary & " · " & ex.Message)
        End Try
        If String.IsNullOrEmpty(fallback) OrElse fallback = primary Then Throw firstError
        Await DownloadFileAsync(fallback, dest, token).ConfigureAwait(False)
    End Function

    Public Shared Async Function DownloadFileAsync(url As String, dest As String, token As CancellationToken) As Task
        Dim dir As String = IO.Path.GetDirectoryName(dest)
        If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
        If File.Exists(dest) AndAlso New FileInfo(dest).Length > 0 Then Return
        Dim tmp As String = dest & ".part"
        Using res As HttpResponseMessage = Await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(False)
            res.EnsureSuccessStatusCode()
            Using fs As New FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                Await res.Content.CopyToAsync(fs).ConfigureAwait(False)
            End Using
        End Using
        If File.Exists(dest) Then File.Delete(dest)
        File.Move(tmp, dest)
    End Function
End Class
