' 数据模型。全部是 POCO，JavaScriptSerializer 直接序列化成 instances.json。
Imports System
Imports System.Collections.Generic

Public Enum BuildKind
    Unknown = 0
    UwpAppx = 1
    GdkExe = 2
End Enum

Friend Class McVersion
    Public Property Version As String = ""
    Public Property Beta As Boolean = False
    Public Property [Date] As String = ""
    Public Property Size As String = ""
    Public Property Archs As New List(Of String)()

    Public ReadOnly Property KindText As String
        Get
            Return If(Beta, "Preview / Beta", "Release")
        End Get
    End Property

    ''' <summary>按帮助中心的判定规则：2025-09-03 之后（Release 1.21.120 / Preview 1.21.120.21 起）为 GDK。</summary>
    Public ReadOnly Property ExpectedBuild As BuildKind
        Get
            Dim parts As String() = Version.Split("."c)
            If parts.Length < 2 Then Return BuildKind.Unknown
            Dim major As Integer = 0, minor As Integer = 0, patch As Integer = 0, build As Integer = 0
            Integer.TryParse(parts(0), major)
            Integer.TryParse(parts(1), minor)
            If parts.Length > 2 Then Integer.TryParse(parts(2), patch)
            If parts.Length > 3 Then Integer.TryParse(parts(3), build)
            ' 站点现在用 26.xx 版本号，属于新版 GDK 构建
            If major >= 26 Then Return BuildKind.GdkExe
            If major <> 1 OrElse minor < 21 Then Return BuildKind.UwpAppx
            If minor > 21 Then Return BuildKind.GdkExe
            If patch > 120 Then Return BuildKind.GdkExe
            If patch = 120 Then Return If(build >= 21, BuildKind.GdkExe, BuildKind.UwpAppx)
            Return BuildKind.UwpAppx
        End Get
    End Property
End Class


Friend Class BdsVersion
    Public Property Version As String = ""
    Public Property Beta As Boolean = False
    Public Property [Date] As String = ""
    Public Property WindowsSize As String = ""
    Public Property LinuxSize As String = ""
End Class


Friend Class DownloadItem
    Public Property Name As String = ""
    Public Property Url As String = ""
    Public Property Type As String = ""
    Public Property Password As String = ""
    ''' <summary>true 表示这条已经是直链（BDS 移动云盘镜像是预签名 URL），不用再走 share-read 解析。</summary>
    Public Property IsDirect As Boolean = False
    ''' <summary>预签名直链里解析出的真实文件名。</summary>
    Public Property DirectName As String = ""
    ''' <summary>分享内文件下标（本站解析落地页 /a/g/.../:sharekey/:dindex）。</summary>
    Public Property Dindex As Integer = 0

    Public ReadOnly Property IsMirror As Boolean
        Get
            Return Type = "mobile-cloud" OrElse Url.Contains("yun.139.com") OrElse Url.Contains("www.139.com") OrElse
                Name.Contains("移动云盘-本站解析直链")
        End Get
    End Property

    ''' <summary>从 139 分享链接 / 本站解析落地页里拆出 linkID。</summary>
    Public ReadOnly Property LinkId As String
        Get
            If String.IsNullOrEmpty(Url) Then Return ""
            Dim marker As String = "#/w/i/"
            Dim at As Integer = Url.IndexOf(marker, StringComparison.OrdinalIgnoreCase)
            If at >= 0 Then
                Dim tail As String = Url.Substring(at + marker.Length)
                Dim cut As Integer = tail.IndexOfAny(New Char() {"&"c, "?"c, "#"c, "/"c})
                Return If(cut >= 0, tail.Substring(0, cut), tail).Trim()
            End If
            Dim pathMarker As String = "/a/g/download-netdist-files/"
            at = Url.IndexOf(pathMarker, StringComparison.OrdinalIgnoreCase)
            If at >= 0 Then
                Dim tail As String = Url.Substring(at + pathMarker.Length)
                Dim cut As Integer = tail.IndexOfAny(New Char() {"?"c, "#"c})
                If cut >= 0 Then tail = tail.Substring(0, cut)
                Dim segs As String() = tail.Split("/"c)
                Return Uri.UnescapeDataString(segs(0))
            End If
            Return ""
        End Get
    End Property

    Public ReadOnly Property LandingUrl As String
        Get
            Dim id As String = LinkId
            If id = "" Then Return Me.Url
            Dim builtUrl As String = AppConfig.Current.ParseSite.TrimEnd("/"c) & "/a/g/download-netdist-files/" & Uri.EscapeDataString(id)
            If Dindex > 0 Then builtUrl &= "/" & Dindex.ToString()
            If Not String.IsNullOrEmpty(Password) Then builtUrl &= "?code=" & Uri.EscapeDataString(Password)
            Return builtUrl
        End Get
    End Property
End Class


Friend Class MirrorResolution
    Public Property Success As Boolean = False
    Public Property DirectUrl As String = ""
    Public Property FileName As String = ""
    Public Property Size As Long = 0
    Public Property Message As String = ""
    Public Property LandingUrl As String = ""
    Public Property QuotaText As String = ""
End Class


Friend Class InstallOptions
    Public Property InstanceName As String = ""
    Public Property Version As String = ""
    Public Property Arch As String = "x64"
    Public Property Build As BuildKind = BuildKind.Unknown

    ' GDK（exe）参数 —— 见 MCAPPX 开发者文档《GDK 的安装程序文档》
    Public Property SilentMode As String = "SILENT"   ' INTERACTIVE | SILENT | VERYSILENT
    Public Property InstallDir As String = ""
    Public Property EnableLog As Boolean = True
    Public Property LogPath As String = ""
    Public Property DesktopIcon As Boolean = False
    Public Property EditorDesktopIcon As Boolean = False
    Public Property EditorStartMenuIcon As Boolean = False
    Public Property NoRestart As Boolean = True
    Public Property Elevate As Boolean = True
    Public Property ExtraArgs As String = ""
    ''' <summary>高级选项：跳过 GamingServices 前置检查（不推荐，安装程序仍会自己检查并弹框）。</summary>
    Public Property SkipPreflight As Boolean = False

    ' UWP（Appx）参数
    Public Property DependencyPath As String = ""
    Public Property InstallFrameworkFirst As Boolean = False
    Public Property FrameworkPath As String = ""
    Public Property ForceReinstall As Boolean = False

    ''' <summary>拼出给用户的完整命令行（原样显示在界面上，执行前可核对）。</summary>
    Public Function BuildArguments() As String
        Dim parts As New List(Of String)()
        If SilentMode = "SILENT" Then parts.Add("/SILENT")
        If SilentMode = "VERYSILENT" Then parts.Add("/VERYSILENT")
        If Not String.IsNullOrWhiteSpace(InstallDir) Then parts.Add("/DIR=""" & InstallDir.TrimEnd("\"c) & """")
        If EnableLog Then
            If String.IsNullOrWhiteSpace(LogPath) Then
                parts.Add("/LOG")
            Else
                parts.Add("/LOG=""" & LogPath & """")
            End If
        End If
        Dim tasks As New List(Of String)()
        If DesktopIcon Then tasks.Add("desktopicon")
        If EditorDesktopIcon Then tasks.Add("editordesktopicon")
        If EditorStartMenuIcon Then tasks.Add("editorstartmenuicon")
        If tasks.Count > 0 Then parts.Add("/MERGETASKS=""" & String.Join(",", tasks.ToArray()) & """")
        If NoRestart Then parts.Add("/NORESTART")
        If Not String.IsNullOrWhiteSpace(ExtraArgs) Then parts.Add(ExtraArgs.Trim())
        Return String.Join(" ", parts.ToArray())
    End Function

    ''' <summary>校验 /DIR 必须是绝对路径（文档明确禁止相对路径）。</summary>
    Public Function ValidateGdk() As String
        If String.IsNullOrWhiteSpace(InstallDir) Then Return ""  ' 不指定则安装程序用默认 C:\Program Files\
        If Not IO.Path.IsPathRooted(InstallDir) Then Return "/DIR 只允许绝对路径，例如 D:\Minecraft"
        If InstallDir.Contains("..") Then Return "/DIR 不允许相对路径（含 ..）"
        Return ""
    End Function
End Class


Friend Class PackageStatus
    Public Property Name As String = ""
    Public Property Version As String = ""
    Public Property PackageFullName As String = ""
    Public Property PackageFamilyName As String = ""
    Public Property InstallLocation As String = ""
    Public Property Status As String = ""
    Public Property IsDevelopmentMode As Boolean = False
    Public Property AppId As String = ""

    Public ReadOnly Property Aumid As String
        Get
            Return PackageFamilyName & "!" & If(String.IsNullOrEmpty(AppId), "App", AppId)
        End Get
    End Property
End Class


Friend Class InstallResult
    Public Property Success As Boolean = False
    Public Property Build As BuildKind = BuildKind.Unknown
    Public Property Message As String = ""
    Public Property CommandLine As String = ""
    Public Property LogPath As String = ""
    Public Property ExecutablePath As String = ""
    Public Property InstallDir As String = ""
    Public Property Packages As New List(Of PackageStatus)()
    Public Property DiagnosisIds As New List(Of String)()
    Public Property RawOutput As String = ""

    Public ReadOnly Property StatusSummary As String
        Get
            If Packages.Count = 0 Then Return ""
            Dim lines As New List(Of String)()
            For Each p As PackageStatus In Packages
                lines.Add(p.Name & " " & p.Version & " | Status=" & p.Status & " | " & p.InstallLocation)
            Next
            Return String.Join(Environment.NewLine, lines.ToArray())
        End Get
    End Property
End Class


''' <summary>一个「实例」= 一次可独立启动的安装。GDK 每个实例独立目录；UWP 受系统限制只登记已部署包 + 存档快照。</summary>
Public Class GameInstance
    Public Property Id As String = Guid.NewGuid().ToString("N").Substring(0, 12)
    Public Property Name As String = ""
    Public Property Version As String = ""
    Public Property Arch As String = "x64"
    Public Property Build As String = "gdk"      ' gdk | uwp
    Public Property InstallPath As String = ""
    Public Property ExecutablePath As String = ""
    Public Property PackageFamilyName As String = ""
    Public Property AppId As String = ""
    Public Property LaunchArgs As String = ""
    Public Property Status As String = "已登记"
    Public Property PackageStatus As String = ""
    Public Property Notes As String = ""
    Public Property SourceFile As String = ""
    Public Property InstallLog As String = ""
    Public Property CreatedAt As String = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
    Public Property LastLaunch As String = ""
    ' BDS 专用字段（Build="bds"）
    Public Property Port As Integer = 19132
    Public Property MaxPlayers As Integer = 10
    Public Property DataDir As String = ""
    Public Property ProcessId As Integer = 0
    Public Property WorldName As String = "Bedrock level"

    Public ReadOnly Property BuildText As String
        Get
            Select Case Build
                Case "gdk" : Return "GDK / exe"
                Case "bds" : Return "BDS 服务端"
                Case "java" : Return "Java 版"
                Case Else : Return "UWP / Appx"
            End Select
        End Get
    End Property
End Class


Friend Class SolutionItem
    Public Property Id As String = ""
    Public Property Title As String = ""
    Public Property Summary As String = ""
    Public Property Build As String = "any"
    Public Property Severity As String = "info"
    Public Property Codes As New List(Of String)()
    Public Property Keywords As New List(Of String)()
    Public Property Steps As New List(Of String)()
    Public Property Attachments As New List(Of String)()
End Class


Friend Class CheckItem
    Public Property Key As String = ""
    Public Property Title As String = ""
    Public Property Fix As String = ""
    Public Property Attachments As New List(Of String)()
    Public Property Ok As Boolean = False
    Public Property Detail As String = ""
End Class


Friend Class AttachmentItem
    Public Property Key As String = ""
    Public Property Group As String = ""
    Public Property Arch As String = ""
    Public Property Label As String = ""
    Public Property Dindex As Integer = 0
    Public Property Url As String = ""
    Public Property Title As String = ""
End Class


Friend Class LaunchResult
    Public Property Success As Boolean = False
    Public Property Message As String = ""
    Public Property ProcessId As Integer = 0
    Public Property DiagnosisIds As New List(Of String)()
End Class
