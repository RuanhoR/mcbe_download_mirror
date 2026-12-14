' 删目录之前先让安装包自己的卸载程序跑一遍。
'
' 为什么：GDK/exe 那套是 NSIS 装的（目录里有 unins000.exe），直接删目录会留下
' 开始菜单快捷方式、注册表里的卸载项、GameInput 之类的系统组件登记，
' 下次再装同一个版本时就会撞「已安装」或者装到一半失败。
' 有卸载程序就静默跑（/S），没有（比如 Java 版、BDS 解压出来的）就直接删目录。
Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.Threading.Tasks

Friend NotInheritable Class InstallerCleanup

    Private Shared ReadOnly UninstallNames As String() = {"unins000.exe", "unins001.exe", "unins002.exe",
                                                          "uninstall.exe", "Uninstall.exe", "uninst.exe"}

    ''' <summary>先静默卸载（有 uninstall.exe 时），再删目录；返回给用户看的一句话。</summary>
    Public Shared Function UninstallThenDelete(dir As String) As String
        If String.IsNullOrWhiteSpace(dir) Then Return ""
        If Not Directory.Exists(dir) Then Return "目录不存在：" & dir

        Dim uninstaller As String = FindUninstaller(dir)
        Dim note As String = ""
        If uninstaller <> "" Then
            Try
                Dim psi As New ProcessStartInfo(uninstaller, "/S") With {
                    .UseShellExecute = False,
                    .WorkingDirectory = dir,
                    .CreateNoWindow = True}
                Using p As Process = Process.Start(psi)
                    ' 卸载程序会自己删文件，等它退出（最多 3 分钟），期间目录会被它锁着
                    If Not p.WaitForExit(180000) Then
                        Try
                            p.Kill()
                        Catch
                        End Try
                        note = "卸载程序超时，已强制结束；"
                    End If
                    p.WaitForExit(15000)
                End Using
                note = "已运行卸载程序 " & IO.Path.GetFileName(uninstaller) & "；"
            Catch ex As Exception
                note = "卸载程序没跑起来（" & ex.Message & "）；"
            End Try
        End If

        ' 卸载完还有残留（自己放的 mods/saves 之类），重试几次再删
        For attempt As Integer = 1 To 3
            Try
                If Not Directory.Exists(dir) Then Return note & "目录已清空：" & dir
                Directory.Delete(dir, True)
                Return note & "已删除目录：" & dir
            Catch ex As Exception
                If attempt = 3 Then Return note & "删除失败（可能被占用）：" & dir & " · " & ex.Message
                Threading.Thread.Sleep(700)
            End Try
        Next
        Return note & "删除失败：" & dir
    End Function

    Public Shared Function FindUninstaller(dir As String) As String
        Try
            For Each name As String In UninstallNames
                Dim f As String = IO.Path.Combine(dir, name)
                If File.Exists(f) Then Return f
            Next
            ' 大小写不敏感兜底（有些安装包写的是 Uninst.exe）
            For Each f As String In Directory.GetFiles(dir, "un*.exe")
                Dim n As String = IO.Path.GetFileName(f).ToLowerInvariant()
                If n.StartsWith("unins") OrElse n.StartsWith("uninst") Then Return f
            Next
        Catch
        End Try
        Return ""
    End Function
End Class
