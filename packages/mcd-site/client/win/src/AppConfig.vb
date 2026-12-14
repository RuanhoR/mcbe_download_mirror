' 全局配置与用户设置。默认值与 mcd-site/src/config.ts 保持一致，改站点时这里同步改。
Imports System
Imports System.IO
Imports System.Web.Script.Serialization

Friend NotInheritable Class AppConfig

    ' ---- 站点常量（src/config.ts / src/api.ts） ----
    Public Const ApiBaseDefault As String = "https://a.p.z.ruanhor.dpdns.org"
    Public Const ParseSiteDefault As String = "https://ruanhor.dpdns.org"
    Public Const ParsePathDefault As String = "/a/g/download-netdist-files"
    ''' <summary>杂项依赖所在移动云盘分享（mcd-site/src/config.ts 的 miscShare）。</summary>
    Public Const MiscShare As String = "2yrhRLqd3yrif"
    Public Const HelpHomeUrl As String = "https://www.mcappx.com/help/"
    Public Const GdkInstallUrl As String = "https://www.mcappx.com/help/gdk-install/"
    Public Const UwpInstallUrl As String = "https://www.mcappx.com/help/uwp-install/"
    Public Const GdkInstallerDocsUrl As String = "https://www.mcappx.com/dev-docs/gdk-installer/"

    ' ---- 本站 OAuth（packages/developers/src/zh/oauth/start/） ----
    ' client_id 在协议里是 base64url(rawUUID)；redirect_uri 必须 https 且与应用注册值完全一致。
    Public Const OAuthClientId As String = "OTY2OTczNzEtYjdmMC00NjQ3LWJhNjctZGY5NzRhNzI1NmY1"
    Public Const OAuthClientSecret As String = "MTZmOWEzYTgtNjcwYy00NmZjLWFlMmMtNzUwYmZlMmU2MDBiNDg1NDQ3ODctNjBkYy00YjA1LWJiOTYtYjdjMTgxNmRiMjlk"
    Public Const OAuthAuthorizeUrl As String = "https://account.ruanhor.dpdns.org/oauth2"
    Public Const OAuthCallbackPort As Integer = 28319
    Public Const OAuthRedirectUri As String = "https://127.0.0.1:28319/callback"
    Public Const LocalCertPassword As String = "mcdownload-local-oauth"
    Public Const OAuthScope As String = "profile:read"

    ' ---- 本地数据目录（%LOCALAPPDATA%\MCDownload\Client） ----
    Public Shared ReadOnly DataDir As String =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MCDownload", "Client")
    Public Shared ReadOnly DownloadsDir As String = Path.Combine(DataDir, "downloads")
    Public Shared ReadOnly InstancesDir As String = Path.Combine(DataDir, "instances")
    Public Shared ReadOnly SavesDir As String = Path.Combine(DataDir, "saves")
    Public Shared ReadOnly BdsDir As String = Path.Combine(DataDir, "bds")
    Public Shared ReadOnly MigrationDir As String = Path.Combine(DataDir, "migration-backups")
    Public Shared ReadOnly LogsDir As String = Path.Combine(DataDir, "logs")
    Public Shared ReadOnly InstancesFile As String = Path.Combine(DataDir, "instances.json")
    Public Shared ReadOnly SettingsFile As String = Path.Combine(DataDir, "settings.json")
    Public Shared ReadOnly AuthFile As String = Path.Combine(DataDir, "auth.json")
    Public Shared ReadOnly LogFile As String = Path.Combine(LogsDir, "client.log")

    ''' <summary>exe 旁边带的资源（构建脚本会复制一份），没有时回退到内嵌资源。</summary>
    Public Shared ReadOnly ResourceDir As String = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "resources")

    Public Shared Property Current As AppSettings = AppSettings.Load()

    Private Sub New()
    End Sub

    Public Shared Sub EnsureDirectories()
        For Each dir As String In New String() {DataDir, DownloadsDir, InstancesDir, SavesDir, BdsDir, MigrationDir, LogsDir}
            If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
        Next
    End Sub

    ''' <summary>优先读 exe 目录 resources/，读不到就用内嵌资源，保证单文件也能跑。</summary>
    Public Shared Function ReadResource(fileName As String, embeddedName As String) As String
        Dim external As String = Path.Combine(ResourceDir, fileName)
        Try
            If File.Exists(external) Then Return File.ReadAllText(external, System.Text.Encoding.UTF8)
        Catch
        End Try
        Try
            Dim asm As System.Reflection.Assembly = System.Reflection.Assembly.GetExecutingAssembly()
            Using st As Stream = asm.GetManifestResourceStream(embeddedName)
                If st Is Nothing Then Return ""
                Using sr As New StreamReader(st, System.Text.Encoding.UTF8)
                    Return sr.ReadToEnd()
                End Using
            End Using
        Catch
            Return ""
        End Try
    End Function

    ''' <summary>读二进制资源（本地 OAuth 回调证书 PFX）。</summary>
    Public Shared Function ReadResourceBytes(fileName As String, embeddedName As String) As Byte()
        Dim external As String = Path.Combine(ResourceDir, fileName)
        Try
            If File.Exists(external) Then Return File.ReadAllBytes(external)
        Catch
        End Try
        Try
            Dim asm As System.Reflection.Assembly = System.Reflection.Assembly.GetExecutingAssembly()
            Using st As Stream = asm.GetManifestResourceStream(embeddedName)
                If st Is Nothing Then Return Nothing
                Using ms As New MemoryStream()
                    st.CopyTo(ms)
                    Return ms.ToArray()
                End Using
            End Using
        Catch
            Return Nothing
        End Try
    End Function

End Class


''' <summary>可持久化的用户设置。</summary>
Public Class AppSettings

    Public Property ApiBase As String = AppConfig.ApiBaseDefault
    Public Property ParseSite As String = AppConfig.ParseSiteDefault
    Public Property DownloadDir As String = AppConfig.DownloadsDir
    Public Property DefaultArch As String = "x64"
    ''' <summary>mirror-only | prefer-local-parse | manual。客户端只从移动云盘镜像拉包。</summary>
    Public Property MirrorMode As String = "mirror-only"
    Public Property DefaultInstallRoot As String = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MCDownload", "Games")
    Public Property GdkSilentMode As String = "SILENT"
    Public Property GdkEnableLog As Boolean = True
    Public Property GdkNoRestart As Boolean = True
    Public Property GdkElevate As Boolean = True
    Public Property GdkDesktopIcon As Boolean = False
    Public Property GdkEditorDesktopIcon As Boolean = False
    Public Property GdkEditorStartMenuIcon As Boolean = False
    Public Property AppxFrameworkFirst As Boolean = False
    Public Property AppxForceReinstall As Boolean = False
    Public Property AutoRegisterInstance As Boolean = True
    ''' <summary>安装成功后删除下载下来的 exe/zip/msixvc，别让几个 G 的安装包一直占着盘。</summary>
    Public Property AutoDeleteInstaller As Boolean = True
    Public Property JavaMaxMemory As String = "2G"
    Public Property JavaPlayerName As String = ""
    Public Property JavaJvmArgs As String = ""
    Public Property JavaIsolation As Boolean = False
    ''' <summary>用户手动指定的 java.exe / javaw.exe；空表示自动挑（系统扫描 → 内置运行时 → 按需下载）。</summary>
    Public Property JavaPath As String = ""
    ''' <summary>同时下载的文件数（默认 8，设置里可改 1-32）。</summary>
    Public Property DownloadThreads As Integer = 8
    Public Property Theme As String = "dark"
    Public Property ThemeImage As String = ""
    ''' <summary>应用注册为 confidential 时才需要 client_secret；公开应用走 PKCE。失败会自动退回不带密钥重试。</summary>
    Public Property OAuthUseClientSecret As Boolean = True

    Public Shared Function Load() As AppSettings
        Try
            If File.Exists(AppConfig.SettingsFile) Then
                Dim ser As New JavaScriptSerializer()
                Dim result As AppSettings = ser.Deserialize(Of AppSettings)(File.ReadAllText(AppConfig.SettingsFile, System.Text.Encoding.UTF8))
                If result IsNot Nothing Then Return result
            End If
        Catch ex As Exception
            Logger.Warn("settings.json 读取失败，使用默认值：" & ex.Message)
        End Try
        Return New AppSettings()
    End Function

    Public Sub Save()
        Try
            AppConfig.EnsureDirectories()
            Dim ser As New JavaScriptSerializer()
            File.WriteAllText(AppConfig.SettingsFile, ser.Serialize(Me), System.Text.Encoding.UTF8)
        Catch ex As Exception
            Logger.Warn("settings.json 写入失败：" & ex.Message)
        End Try
    End Sub

End Class
