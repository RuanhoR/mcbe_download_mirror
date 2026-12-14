' 数据目录迁移：BDS 存档/配置跨实例搬迁、整个数据目录换位置、安装目录换盘。
'
' 原则：
'  1. 动目标目录前先整包备份成 zip（MigrationDir），失败可回滚；
'  2. 默认复制而不是移动，确认无误后用户再自行删源；
'  3. 只搬 BDS 的数据项，不搬可执行文件（版本升级时避免把旧 exe 带过去）。
Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Text

Friend Class MigrationOptions
    Public Property IncludeWorlds As Boolean = True
    Public Property IncludeConfigs As Boolean = True
    Public Property IncludePacks As Boolean = True
    Public Property IncludeAddons As Boolean = False
    Public Property MoveInsteadOfCopy As Boolean = False
    Public Property BackupTarget As Boolean = True
End Class

Friend NotInheritable Class DataMigration

    ''' <summary>BDS 数据目录里需要搬的条目（文件与目录混排）。</summary>
    Private Shared ReadOnly ConfigFiles As String() = New String() {"server.properties", "permissions.json", "allowlist.json", "whitelist.json", "valid_known_packs.json"}

    Private Shared ReadOnly PackDirs As String() = New String() {"behavior_packs", "resource_packs", "development_behavior_packs", "development_resource_packs"}

    Private Sub New()
    End Sub

    Public Shared Function ItemsToMigrate(opt As MigrationOptions) As List(Of String)
        Dim items As New List(Of String)()
        If opt.IncludeWorlds Then items.Add("worlds")
        If opt.IncludeConfigs Then items.AddRange(ConfigFiles)
        If opt.IncludePacks Then items.AddRange(PackDirs)
        If opt.IncludeAddons Then items.AddRange(New String() {"config", "definitions"})
        Dim seen As New HashSet(Of String)()
        Dim result As New List(Of String)()
        For Each s As String In items
            If seen.Add(s) Then result.Add(s)
        Next
        Return result
    End Function

    ''' <summary>先算一遍要动什么，界面里做「预览」用，不写任何文件。</summary>
    Public Shared Function Preview(sourceDir As String, targetDir As String, opt As MigrationOptions) As String
        If Not Directory.Exists(sourceDir) Then Return "源目录不存在：" & sourceDir
        Dim sb As New StringBuilder()
        sb.AppendLine("源：" & sourceDir)
        sb.AppendLine("目标：" & targetDir)
        If opt.BackupTarget AndAlso Directory.Exists(targetDir) AndAlso Directory.GetFileSystemEntries(targetDir).Length > 0 Then
            sb.AppendLine("· 先把目标目录整包备份到 " & AppConfig.MigrationDir)
        End If
        Dim hit As Integer = 0
        For Each name As String In ItemsToMigrate(opt)
            Dim src As String = Path.Combine(sourceDir, name)
            If File.Exists(src) OrElse Directory.Exists(src) Then
                sb.AppendLine("· " & name & If(Path.HasExtension(name), "（文件）", "（目录）"))
                hit += 1
            End If
        Next
        If hit = 0 Then sb.AppendLine("· 源目录里没有可迁移的数据项")
        sb.AppendLine("方式：" & If(opt.MoveInsteadOfCopy, "移动（会删除源）", "复制（保留源）"))
        Return sb.ToString()
    End Function

    Public Shared Function MigrateBdsData(sourceDir As String, targetDir As String, opt As MigrationOptions) As String
        If Not Directory.Exists(sourceDir) Then Return "源目录不存在：" & sourceDir
        If String.IsNullOrWhiteSpace(targetDir) Then Return "目标目录未指定"
        If String.Equals(Path.GetFullPath(sourceDir).TrimEnd("\"c), Path.GetFullPath(targetDir).TrimEnd("\"c),
                         StringComparison.OrdinalIgnoreCase) Then Return "源和目标不能是同一个目录"
        Try
            If Not Directory.Exists(targetDir) Then Directory.CreateDirectory(targetDir)
            Dim backup As String = ""
            If opt.BackupTarget AndAlso Directory.GetFileSystemEntries(targetDir).Length > 0 Then
                backup = BackupDirectory(targetDir, "bds-target")
            End If
            Dim moved As Integer = 0
            For Each name As String In ItemsToMigrate(opt)
                Dim src As String = Path.Combine(sourceDir, name)
                Dim dst As String = Path.Combine(targetDir, name)
                If Directory.Exists(src) Then
                    CopyFolder(src, dst)
                    If opt.MoveInsteadOfCopy Then Directory.Delete(src, True)
                    moved += 1
                ElseIf File.Exists(src) Then
                    File.Copy(src, dst, True)
                    If opt.MoveInsteadOfCopy Then File.Delete(src)
                    moved += 1
                End If
            Next
            Logger.Info("BDS 数据迁移完成：" & moved.ToString() & " 项，" & sourceDir & " → " & targetDir)
            Return "迁移完成：" & moved.ToString() & " 项" & If(backup = "", "", "；原目标已备份为 " & backup)
        Catch ex As Exception
            Logger.Error("BDS 数据迁移失败", ex)
            Return "迁移失败：" & ex.Message & "（备份保留在 " & AppConfig.MigrationDir & "）"
        End Try
    End Function

    ''' <summary>把某个 BDS 实例的整个数据目录换到新位置，并更新实例记录。</summary>
    Public Shared Function RelocateBdsInstance(inst As GameInstance, newDir As String, move As Boolean) As String
        If inst Is Nothing OrElse inst.Build <> "bds" Then Return "只支持 BDS 实例"
        If String.IsNullOrEmpty(inst.DataDir) OrElse Not Directory.Exists(inst.DataDir) Then Return "原数据目录不存在"
        If String.Equals(Path.GetFullPath(inst.DataDir).TrimEnd("\"c), Path.GetFullPath(newDir).TrimEnd("\"c),
                         StringComparison.OrdinalIgnoreCase) Then Return "新旧目录相同"
        Try
            Dim oldDir As String = inst.DataDir
            Dim oldExe As String = inst.ExecutablePath
            If Not Directory.Exists(newDir) Then Directory.CreateDirectory(newDir)
            BackupDirectory(oldDir, "bds-source-" & inst.Id)
            CopyFolder(oldDir, newDir)
            Dim newExe As String = Path.Combine(newDir, Path.GetFileName(oldExe))
            If Not File.Exists(newExe) Then Return "迁移后没找到 " & Path.GetFileName(oldExe) & "，实例路径未改动"
            If move Then
                Try
                    Directory.Delete(oldDir, True)
                Catch ex As Exception
                    Logger.Warn("旧目录删除失败（保留）：" & ex.Message)
                End Try
            End If
            inst.DataDir = newDir
            inst.InstallPath = newDir
            inst.ExecutablePath = newExe
            inst.Status = "数据目录已迁移"
            InstanceStore.AddOrUpdate(inst)
            Return "已迁移到 " & newDir & If(move, "（旧目录已删除）", "（旧目录保留）")
        Catch ex As Exception
            Return "迁移失败：" & ex.Message
        End Try
    End Function

    ''' <summary>GDK 安装目录换盘：先整包复制，成功后才改实例指向；系统快捷方式需要用户自行重建。</summary>
    Public Shared Function RelocateGameInstance(inst As GameInstance, newDir As String) As String
        If inst Is Nothing OrElse inst.Build <> "gdk" Then Return "只支持 GDK 实例（UWP 请用系统设置里的「移动」）"
        If String.IsNullOrEmpty(inst.InstallPath) OrElse Not Directory.Exists(inst.InstallPath) Then Return "原安装目录不存在"
        Try
            If Not Directory.Exists(newDir) Then Directory.CreateDirectory(newDir)
            CopyFolder(inst.InstallPath, newDir)
            Dim exe As String = Installer.FindGameExe(newDir)
            If exe = "" Then Return "复制后没找到游戏 exe，实例路径未改动"
            inst.InstallPath = newDir
            inst.ExecutablePath = exe
            inst.Status = "安装目录已搬迁（快捷方式需重建）"
            inst.Notes = "由 " & inst.InstallPath & " 搬迁；GDK 修补应用注册的 URL 协议仍指向旧位置，可重装修补应用。"
            InstanceStore.AddOrUpdate(inst)
            Return "已复制到 " & newDir & "，旧目录保留，快捷方式请重建"
        Catch ex As Exception
            Return "搬迁失败：" & ex.Message
        End Try
    End Function

    ''' <summary>把目录打成 zip 备份，文件名带时间戳，返回备份路径。</summary>
    Public Shared Function BackupDirectory(dir As String, tag As String) As String
        If Not Directory.Exists(AppConfig.MigrationDir) Then Directory.CreateDirectory(AppConfig.MigrationDir)
        Dim name As String = tag & "-" & DateTime.Now.ToString("yyyyMMdd-HHmmss") & ".zip"
        Dim full As String = Path.Combine(AppConfig.MigrationDir, name)
        ZipFile.CreateFromDirectory(dir, full, CompressionLevel.Fastest, False)
        Return full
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
