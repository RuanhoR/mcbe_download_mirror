' BDS（基岩版专用服务端）实例：解压镜像包 → 独立数据目录 → 多实例并行启动/停止。
' 下载走 /mcdownload/download/bds/download_link 的「移动云盘直链」（预签名 URL，无需 share-read）。
Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading.Tasks

Friend NotInheritable Class BdsManager

    Private Sub New()
    End Sub

    Public Shared Function DefaultDataRoot() As String
        Return AppConfig.BdsDir
    End Function

    ''' <summary>把 BDS zip 解压成独立实例，写 server.properties 并登记到实例库。</summary>
    Public Shared Function CreateInstance(zipPath As String, version As String, name As String,
                                          dataRoot As String, port As Integer, maxPlayers As Integer) As GameInstance
        If Not File.Exists(zipPath) Then Throw New Exception("BDS 安装包不存在：" & zipPath)
        If String.IsNullOrWhiteSpace(name) Then name = "BDS " & version
        If String.IsNullOrWhiteSpace(dataRoot) Then dataRoot = DefaultDataRoot()
        Dim safe As String = CleanFolderName(name)
        Dim dir As String = Path.Combine(dataRoot, safe)
        If Directory.Exists(dir) AndAlso Directory.GetFileSystemEntries(dir).Length > 0 Then
            dir = Path.Combine(dataRoot, safe & "-" & DateTime.Now.ToString("yyyyMMdd-HHmmss"))
        End If
        Directory.CreateDirectory(dir)
        Try
            ZipFile.ExtractToDirectory(zipPath, dir)
        Catch ex As Exception
            Throw New Exception("解压 BDS 失败（包可能损坏或未下载完整）：" & ex.Message)
        End Try
        Dim exe As String = Path.Combine(dir, "bedrock_server.exe")
        If Not File.Exists(exe) Then
            Dim found As String() = Directory.GetFiles(dir, "bedrock_server.exe", SearchOption.AllDirectories)
            If found.Length > 0 Then exe = found(0) Else Throw New Exception("包里没找到 bedrock_server.exe")
        End If
        Dim inst As New GameInstance()
        inst.Name = name
        inst.Version = version
        inst.Build = "bds"
        inst.Arch = "x64"
        inst.DataDir = Path.GetDirectoryName(exe)
        inst.InstallPath = inst.DataDir
        inst.ExecutablePath = exe
        inst.Port = port
        inst.MaxPlayers = maxPlayers
        inst.SourceFile = zipPath
        inst.Status = "已就绪"
        WriteProperties(inst)
        InstanceStore.AddOrUpdate(inst)
        Logger.Info("BDS 实例创建：" & inst.Name & " → " & inst.DataDir)
        Return inst
    End Function

    ''' <summary>改写 server.properties，保留文件里已有的其它键。</summary>
    Public Shared Sub WriteProperties(inst As GameInstance)
        If String.IsNullOrEmpty(inst.DataDir) Then Return
        Dim propPath As String = Path.Combine(inst.DataDir, "server.properties")
        Dim lines As New List(Of String)()
        If File.Exists(propPath) Then lines.AddRange(File.ReadAllLines(propPath))
        SetProp(lines, "server-port", inst.Port.ToString())
        SetProp(lines, "server-portv6", (inst.Port + 1).ToString())
        SetProp(lines, "max-players", inst.MaxPlayers.ToString())
        SetProp(lines, "level-name", "worlds")
        SetProp(lines, "online-mode", "true")
        SetProp(lines, "allow-list", "false")
        File.WriteAllLines(propPath, lines.ToArray(), New UTF8Encoding(False))
    End Sub

    Private Shared Sub SetProp(lines As List(Of String), key As String, value As String)
        For i As Integer = 0 To lines.Count - 1
            If lines(i).StartsWith(key & "=", StringComparison.OrdinalIgnoreCase) Then
                lines(i) = key & "=" & value
                Return
            End If
        Next
        lines.Add(key & "=" & value)
    End Sub

    Public Shared Function Launch(inst As GameInstance) As LaunchResult
        Dim r As New LaunchResult()
        If Not File.Exists(inst.ExecutablePath) Then
            r.Message = "找不到 bedrock_server.exe：" & inst.ExecutablePath
            r.DiagnosisIds.Add("bds-missing-exe")
            Return r
        End If
        Try
            WriteProperties(inst)
            Dim psi As New ProcessStartInfo()
            psi.FileName = inst.ExecutablePath
            psi.WorkingDirectory = inst.DataDir
            psi.UseShellExecute = False
            psi.CreateNoWindow = False
            Dim p As Process = Process.Start(psi)
            RuntimeTracker.Track(inst.Id, p)
            inst.ProcessId = p.Id
            inst.LastLaunch = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            inst.Status = "运行中"
            InstanceStore.AddOrUpdate(inst)
            r.Success = True
            r.ProcessId = p.Id
            r.Message = "BDS 已启动（PID " & p.Id.ToString() & "，端口 " & inst.Port.ToString() & "）"
        Catch ex As Exception
            r.Message = "BDS 启动失败：" & ex.Message
            r.DiagnosisIds.Add("bds-port-conflict")
        End Try
        Return r
    End Function

    Public Shared Function [Stop](inst As GameInstance) As String
        Try
            Dim text As String = RuntimeTracker.Kill(inst.Id, inst.ExecutablePath, "bds", inst.Name)
            inst.ProcessId = 0
            inst.Status = If(text.StartsWith("已停止"), "已停止", inst.Status)
            InstanceStore.AddOrUpdate(inst)
            Return text
        Catch ex As Exception
            inst.ProcessId = 0
            inst.Status = "已停止"
            InstanceStore.AddOrUpdate(inst)
            Return "停止失败：" & ex.Message
        End Try
    End Function

    Public Shared Function IsRunning(inst As GameInstance) As Boolean
        Return RuntimeTracker.IsRunning(inst.Id, inst.ExecutablePath, "bds")
    End Function

    Private Shared Function CleanFolderName(name As String) As String
        For Each c As Char In Path.GetInvalidFileNameChars()
            name = name.Replace(c, "_"c)
        Next
        Return name.Trim()
    End Function

End Class
