' 多实例管理：instances.json 持久化 + 扫描系统已装包 + UWP 存档隔离。
Imports System
Imports System.Text
Imports System.Collections.Generic
Imports System.IO
Imports System.Web.Script.Serialization

Friend NotInheritable Class InstanceStore

    Public Shared ReadOnly Items As New List(Of GameInstance)()

    Private Sub New()
    End Sub

    Public Shared Sub Load()
        Items.Clear()
        Try
            If File.Exists(AppConfig.InstancesFile) Then
                Dim ser As New JavaScriptSerializer()
                Dim loaded As List(Of GameInstance) = ser.Deserialize(Of List(Of GameInstance))(
                    File.ReadAllText(AppConfig.InstancesFile, System.Text.Encoding.UTF8))
                If loaded IsNot Nothing Then Items.AddRange(loaded)
            End If
        Catch ex As Exception
            Logger.Warn("instances.json 读取失败：" & ex.Message)
        End Try
    End Sub

    Public Shared Sub Save()
        Try
            AppConfig.EnsureDirectories()
            Dim ser As New JavaScriptSerializer()
            File.WriteAllText(AppConfig.InstancesFile, ser.Serialize(Items), System.Text.Encoding.UTF8)
        Catch ex As Exception
            Logger.Error("instances.json 写入失败", ex)
        End Try
    End Sub

    Public Shared Function RegisterFromInstall(result As InstallResult, opt As InstallOptions, name As String) As GameInstance
        Dim inst As New GameInstance()
        inst.Name = If(String.IsNullOrWhiteSpace(name), opt.Version & " " & opt.Arch, name.Trim())
        inst.Version = opt.Version
        inst.Arch = opt.Arch
        inst.SourceFile = ""
        inst.InstallLog = result.LogPath
        If result.Build = BuildKind.GdkExe Then
            inst.Build = "gdk"
            inst.InstallPath = result.InstallDir
            inst.ExecutablePath = result.ExecutablePath
            inst.Status = "已安装（GDK 独立目录）"
        Else
            inst.Build = "uwp"
            If result.Packages.Count > 0 Then
                Dim p As PackageStatus = result.Packages(0)
                inst.PackageFamilyName = p.PackageFamilyName
                inst.AppId = p.AppId
                inst.InstallPath = p.InstallLocation
                inst.Status = "已部署"
                inst.PackageStatus = p.Status
                inst.Notes = result.StatusSummary
            End If
        End If
        AddOrUpdate(inst)
        Return inst
    End Function

    Public Shared Sub AddOrUpdate(inst As GameInstance)
        For i As Integer = 0 To Items.Count - 1
            If Items(i).Id = inst.Id Then
                Items(i) = inst
                Save()
                Return
            End If
        Next
        Items.Add(inst)
        Save()
    End Sub

    Public Shared Sub Remove(id As String)
        For i As Integer = Items.Count - 1 To 0 Step -1
            If Items(i).Id = id Then Items.RemoveAt(i)
        Next
        Save()
    End Sub

    ''' <summary>删除实例并清掉磁盘上的安装目录 / 数据目录（先删记录再删文件，删不掉也不影响登记状态）。</summary>
    Public Shared Function RemoveWithFiles(id As String) As String
        Dim inst As GameInstance = Find(id)
        If inst Is Nothing Then Return "记录不存在"
        Remove(id)
        Dim sb As New Text.StringBuilder()
        For Each dir As String In New String() {inst.DataDir, inst.InstallPath}
            If String.IsNullOrWhiteSpace(dir) Then Continue For
            Try
                If IO.Directory.Exists(dir) Then
                    ' 有 unins000.exe 就先卸载（清掉快捷方式/注册表项），再删残留
                    sb.AppendLine(InstallerCleanup.UninstallThenDelete(dir))
                End If
            Catch ex As Exception
                sb.AppendLine("删除失败（可能被占用）：" & dir & " · " & ex.Message)
            End Try
        Next
        If sb.Length = 0 Then sb.AppendLine("记录已删除（没有找到安装目录）")
        Return sb.ToString().TrimEnd()
    End Function

    ''' <summary>把已安装的 Java 版本包装成实例（不写进 instances.json，每次扫描得到）。</summary>
    Public Shared Function JavaInstance(ver As String) As GameInstance
        Dim path As String = JavaInstaller.VersionDir(ver)
        Dim g As New GameInstance()
        g.Id = "java:" & ver
        g.Name = "Java " & ver
        g.Version = ver
        g.Build = "java"
        g.InstallPath = path
        g.DataDir = JavaInstaller.GameDirFor(ver)
        g.Status = "已安装"
        Try
            If Directory.Exists(path) Then g.LastLaunch = File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm")
            ' 整合包版本用包名显示
            Dim jp As String = IO.Path.Combine(path, ver & ".json")
            If File.Exists(jp) Then
                Dim v As Dictionary(Of String, Object) = Json.ParseObject(File.ReadAllText(jp))
                Dim marker As Dictionary(Of String, Object) = Json.Child(v, "mcdownload")
                Dim packName As String = Json.Str(marker, "packName")
                Dim packVer As String = Json.Str(marker, "packVersion")
                If packName <> "" Then g.Name = packName & If(packVer <> "", " " & packVer, "")
            End If
        Catch
        End Try
        Return g
    End Function

    Public Shared Function Find(id As String) As GameInstance
        For Each i As GameInstance In Items
            If i.Id = id Then Return i
        Next
        Return Nothing
    End Function

    ''' <summary>扫描系统里已部署的 Minecraft UWP 包，登记成可启动实例。</summary>
    Public Shared Function ScanInstalled() As Integer
        Dim added As Integer = 0
        For Each p As PackageStatus In Installer.QueryInstalledPackages()
            Dim exists As Boolean = False
            For Each i As GameInstance In Items
                If i.PackageFamilyName = p.PackageFamilyName Then exists = True : Exit For
            Next
            If exists Then Continue For
            Dim inst As New GameInstance()
            inst.Name = p.Name & " " & p.Version
            inst.Version = p.Version.ToString()
            inst.Build = "uwp"
            inst.PackageFamilyName = p.PackageFamilyName
            inst.AppId = p.AppId
            inst.InstallPath = p.InstallLocation
            inst.PackageStatus = p.Status
            inst.Status = "系统扫描登记"
            Items.Add(inst)
            added += 1
        Next
        If added > 0 Then Save()
        Return added
    End Function

    ''' <summary>UWP 同包名不能并存，切换版本前后靠存档快照隔离。返回提示文本。</summary>
    Public Shared Function BackupSaves(inst As GameInstance) As String
        If inst.Build <> "uwp" OrElse String.IsNullOrEmpty(inst.PackageFamilyName) Then
            Return "GDK 实例请直接在安装目录内管理存档；UWP 才能做包级存档快照。"
        End If
        Dim src As String = UwpWorldsPath(inst.PackageFamilyName)
        Dim dst As String = Path.Combine(AppConfig.SavesDir, inst.Id)
        Try
            If Not Directory.Exists(src) Then Return "没找到存档目录：" & src
            If Not Directory.Exists(dst) Then Directory.CreateDirectory(dst)
            CopyFolder(src, Path.Combine(dst, "minecraftWorlds"))
            inst.Notes = "存档快照 " & DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") & " → " & dst
            Save()
            Return "存档已备份到 " & dst
        Catch ex As Exception
            Return "备份失败：" & ex.Message
        End Try
    End Function

    Public Shared Function RestoreSaves(inst As GameInstance) As String
        If inst.Build <> "uwp" OrElse String.IsNullOrEmpty(inst.PackageFamilyName) Then
            Return "只有 UWP 实例支持恢复存档快照。"
        End If
        Dim src As String = Path.Combine(AppConfig.SavesDir, inst.Id, "minecraftWorlds")
        Dim dst As String = UwpWorldsPath(inst.PackageFamilyName)
        Try
            If Not Directory.Exists(src) Then Return "没有该实例的存档快照"
            If Not Directory.Exists(dst) Then Directory.CreateDirectory(dst)
            CopyFolder(src, dst)
            Return "存档已恢复到 " & dst
        Catch ex As Exception
            Return "恢复失败：" & ex.Message
        End Try
    End Function

    Private Shared Function UwpWorldsPath(pfn As String) As String
        Dim local As String = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        Return Path.Combine(local, "Packages", pfn, "LocalState", "games", "com.mojang", "minecraftWorlds")
    End Function

    Private Shared Sub CopyFolder(src As String, dst As String)
        If Not Directory.Exists(dst) Then Directory.CreateDirectory(dst)
        For Each f As String In Directory.GetFiles(src)
            File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), True)
        Next
        For Each d As String In Directory.GetDirectories(src)
            CopyFolder(d, Path.Combine(dst, Path.GetFileName(d)))
        Next
    End Sub

End Class
