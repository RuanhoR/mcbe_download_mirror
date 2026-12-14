' Java 运行环境：先找系统已安装的 JDK/JRE，没有再按需（可选）从 Adoptium 拉一个 JRE。
' Axolotl 也是这个思路（它有完整的运行时下载器），这里先做够用的一版：
'   1) 扫常见安装目录 + PATH
'   2) 逐个跑 `java -version` 拿主版本号
'   3) 按 MC 版本要求的 major 挑一个（>= 要求即可，优先取最接近的）
Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Text.RegularExpressions

Friend Class JavaRuntime
    Public Property Path As String = ""          ' 指向 javaw.exe / java.exe
    Public Property Major As Integer = 0
    Public Property Version As String = ""

    Public ReadOnly Property Display As String
        Get
            Return "Java " & Major.ToString() & "（" & Path & "）"
        End Get
    End Property
End Class

Friend NotInheritable Class JavaEnv

    Private Shared ReadOnly Cache As New List(Of JavaRuntime)()
    Private Shared _scanned As Boolean = False

    ''' <summary>扫描本机所有可用 Java（结果缓存，重新扫描传 force=True）。</summary>
    Public Shared Function Scan(Optional force As Boolean = False) As List(Of JavaRuntime)
        If _scanned AndAlso Not force Then Return Cache
        Cache.Clear()
        Dim candidates As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        ' 常见厂商目录：Java / Adoptium / Zulu / Microsoft / GraalVM / BellSoft
        Dim roots As New List(Of String)()
        For Each base As String In New String() {
            Environment.GetEnvironmentVariable("ProgramFiles"),
            Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
            Environment.GetEnvironmentVariable("LOCALAPPDATA") & "\Programs"} 
            If String.IsNullOrWhiteSpace(base) OrElse Not Directory.Exists(base) Then Continue For
            For Each vendor As String In New String() {"Java", "Eclipse Adoptium", "Eclipse Foundation", "Zulu", "Microsoft", "BellSoft", "Amazon Corretto", "GraalVM"}
                roots.Add(IO.Path.Combine(base, vendor))
            Next
        Next
        For Each r As String In roots
            CollectJavaExe(r, 0, candidates)
        Next

        ' 用户手动指定的 java.exe 优先（设置页可以选，选过就一直用它）
        Dim manual As String = AppConfig.Current.JavaPath
        If Not String.IsNullOrWhiteSpace(manual) AndAlso File.Exists(manual) Then candidates.Add(manual)

        ' JAVA_HOME（很多整合包/启动器就是靠这个）
        Try
            Dim jh As String = Environment.GetEnvironmentVariable("JAVA_HOME")
            If Not String.IsNullOrWhiteSpace(jh) Then
                For Each exe As String In New String() {"javaw.exe", "java.exe"}
                    Dim f As String = IO.Path.Combine(jh.Trim(), "bin", exe)
                    If File.Exists(f) Then candidates.Add(f)
                Next
            End If
        Catch
        End Try

        ' 注册表里登记的 JavaHome（Oracle / Adoptium / Microsoft / Zulu …）
        For Each home As String In RegistryHomes()
            For Each exe As String In New String() {"javaw.exe", "java.exe"}
                Dim f As String = IO.Path.Combine(home, "bin", exe)
                If File.Exists(f) Then candidates.Add(f)
            Next
        Next

        ' PATH 里的 java
        Try
            Dim pathVar As String = Environment.GetEnvironmentVariable("PATH")
            If Not String.IsNullOrEmpty(pathVar) Then
                For Each p As String In pathVar.Split(";"c)
                    If String.IsNullOrWhiteSpace(p) Then Continue For
                    For Each exe As String In New String() {"javaw.exe", "java.exe"}
                        Dim f As String = IO.Path.Combine(p.Trim(), exe)
                        If File.Exists(f) Then candidates.Add(f)
                    Next
                Next
            End If
        Catch
        End Try

        For Each exe As String In candidates
            Dim rt As JavaRuntime = Probe(exe)
            If rt IsNot Nothing Then Cache.Add(rt)
        Next
        Cache.Sort(Function(a, b) b.Major.CompareTo(a.Major))
        _scanned = True
        Logger.Info("Java 扫描到 " & Cache.Count.ToString() & " 个：" &
                    String.Join("、", Cache.ConvertAll(Function(j) "Java" & j.Major.ToString()).ToArray()))
        Return Cache
    End Function

    ''' <summary>注册表里登记的 Java 安装目录（JavaSoft / Adoptium / Microsoft / Zulu）。</summary>
    Private Shared Function RegistryHomes() As List(Of String)
        Dim homes As New List(Of String)()
        Dim keys As String() = {
            "SOFTWARE\JavaSoft\JDK",
            "SOFTWARE\JavaSoft\Java Development Kit",
            "SOFTWARE\JavaSoft\Java Runtime Environment",
            "SOFTWARE\Eclipse Adoptium\JDK",
            "SOFTWARE\Eclipse Foundation\JDK",
            "SOFTWARE\Microsoft\JDK",
            "SOFTWARE\Azul Systems\Zulu"}
        For Each root As String In New String() {"SOFTWARE", "SOFTWARE\WOW6432Node"}
            For Each k As String In keys
                Try
                    Using baseKey As Microsoft.Win32.RegistryKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(root & "\" & k)
                        If baseKey Is Nothing Then Continue For
                        For Each ver As String In baseKey.GetSubKeyNames()
                            Using verKey As Microsoft.Win32.RegistryKey = baseKey.OpenSubKey(ver)
                                If verKey Is Nothing Then Continue For
                                Dim home As Object = verKey.GetValue("JavaHome")
                                If home IsNot Nothing AndAlso Directory.Exists(Convert.ToString(home)) Then
                                    homes.Add(Convert.ToString(home))
                                End If
                            End Using
                        Next
                    End Using
                Catch
                End Try
            Next
        Next
        Return homes
    End Function

    ''' <summary>用户手动指定的 Java（没设置或文件不存在返回 Nothing）。</summary>
    Public Shared Function FromOverride() As JavaRuntime
        Dim manual As String = AppConfig.Current.JavaPath
        If String.IsNullOrWhiteSpace(manual) OrElse Not File.Exists(manual) Then Return Nothing
        Return Probe(manual)
    End Function

    ''' <summary>缓存失效（设置里换了 Java 路径后调用）。</summary>
    Public Shared Sub Invalidate()
        _scanned = False
        Cache.Clear()
    End Sub

    Private Shared Sub CollectJavaExe(dir As String, depth As Integer, into As HashSet(Of String))
        If depth > 3 OrElse Not Directory.Exists(dir) Then Return
        Try
            For Each exe As String In New String() {"javaw.exe", "java.exe"}
                Dim f As String = IO.Path.Combine(dir, "bin", exe)
                If File.Exists(f) Then into.Add(f)
            Next
            For Each sub2 As String In Directory.GetDirectories(dir)
                CollectJavaExe(sub2, depth + 1, into)
            Next
        Catch
        End Try
    End Sub

    ''' <summary>跑一次 java -version 判断主版本（参数输出在 stderr）。</summary>
    Public Shared Function Probe(exe As String) As JavaRuntime
        Try
            Dim psi As New ProcessStartInfo(exe, "-version") With {
                .UseShellExecute = False, .RedirectStandardError = True, .RedirectStandardOutput = True, .CreateNoWindow = True}
            Using p As Process = Process.Start(psi)
                Dim text As String = p.StandardError.ReadToEnd() & p.StandardOutput.ReadToEnd()
                p.WaitForExit(5000)
                Dim m As Match = Regex.Match(text, "version ""(\d+)(?:\.(\d+))?")
                If Not m.Success Then Return Nothing
                Dim major As Integer = Integer.Parse(m.Groups(1).Value)
                If major = 1 AndAlso m.Groups(2).Success Then major = Integer.Parse(m.Groups(2).Value)  ' 1.8 -> 8
                Dim verText As String = m.Groups(1).Value
                If m.Groups(2).Success Then verText &= "." & m.Groups(2).Value
                Return New JavaRuntime With {.Path = exe, .Major = major, .Version = verText}
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>版本号正好等于 major 的 Java（同版本取先扫到的）。</summary>
    Public Shared Function FindExact(major As Integer) As JavaRuntime
        For Each j As JavaRuntime In Scan()
            If j.Major = major Then Return j
        Next
        Return Nothing
    End Function

    ''' <summary>满足 major 的 Java 里版本号最小的那个（越接近越安全）。</summary>
    Public Shared Function FindAtLeast(major As Integer) As JavaRuntime
        Dim best As JavaRuntime = Nothing
        For Each j As JavaRuntime In Scan()
            If j.Major >= major Then
                If best Is Nothing OrElse j.Major < best.Major Then best = j
            End If
        Next
        Return best
    End Function

    ''' <summary>挑一个满足 major 要求的 Java（同版本里取最高）。</summary>
    Public Shared Function Pick(required As Integer) As JavaRuntime
        Return FindAtLeast(required)
    End Function

    ''' <summary>JVM 参数里用 java.exe（能继承控制台输出），启动游戏用 javaw.exe。</summary>
    Public Shared Function ToJavaw(exe As String) As String
        If exe.EndsWith("java.exe", StringComparison.OrdinalIgnoreCase) Then
            Return exe.Substring(0, exe.Length - 8) & "javaw.exe"
        End If
        Return exe
    End Function
End Class
