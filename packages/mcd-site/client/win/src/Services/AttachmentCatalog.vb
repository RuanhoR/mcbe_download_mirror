' 附件目录：由 scripts/sync-attachments.mjs 从 mcd-site 的 Misc.vue / config.ts 生成。
' 帮助中心提到的框架、MCDP、应用安装程序、Store、Xbox Gaming Services、
' Xbox Identity Provider、GDK 修补应用，本站 /misc 页都有，且都指向移动云盘镜像。
Imports System
Imports System.Collections.Generic

Friend NotInheritable Class AttachmentCatalog

    Public Shared ReadOnly ByKey As New Dictionary(Of String, List(Of AttachmentItem))()
    Public Shared ReadOnly All As New List(Of AttachmentItem)()
    Public Shared ReadOnly Groups As New List(Of Dictionary(Of String, Object))()
    Public Shared Property Share As String = ""
    Public Shared Property ShareUrl As String = ""
    Public Shared Property SourceSite As String = ""
    Private Shared ReadOnly Priority As New List(Of String)(New String() {"x86x64", "x64", "x86", "arm", "winPhoneArm64", "winPhoneArm"})

    Private Sub New()
    End Sub

    Public Shared Sub Load()
        ByKey.Clear()
        All.Clear()
        Groups.Clear()
        Dim text As String = AppConfig.ReadResource("attachments.json", "MCDownload.attachments.json")
        If String.IsNullOrWhiteSpace(text) Then
            Logger.Warn("attachments.json 缺失，修复建议里的附件按钮不可用")
            Return
        End If
        Dim root As Dictionary(Of String, Object) = Json.ParseObject(text)
        Share = Json.Str(root, "share")
        ShareUrl = Json.Str(root, "shareUrl")
        SourceSite = Json.Str(root, "sourceSite")
        For Each g As Dictionary(Of String, Object) In Json.Children(root, "groups")
            Groups.Add(g)
        Next
        Dim byKeyRaw As Dictionary(Of String, Object) = Json.Child(root, "byKey")
        For Each kv As KeyValuePair(Of String, Object) In byKeyRaw
            Dim list As New List(Of AttachmentItem)()
            For Each raw As Object In Json.AsList(kv.Value)
                Dim d As Dictionary(Of String, Object) = Json.AsDict(raw)
                Dim it As New AttachmentItem()
                it.Key = Json.Str(d, "key")
                it.Group = kv.Key
                it.Arch = Json.Str(d, "arch")
                it.Label = Json.Str(d, "label")
                it.Dindex = Json.Int(d, "dindex")
                it.Url = Json.Str(d, "url")
                it.Title = GroupTitle(kv.Key)
                list.Add(it)
                All.Add(it)
            Next
            ByKey(kv.Key) = list
        Next
        Logger.Info("附件目录载入：" & All.Count.ToString() & " 项，镜像分享 " & Share)
    End Sub

    Public Shared Function GroupTitle(key As String) As String
        For Each g As Dictionary(Of String, Object) In Groups
            If Json.Str(g, "key") = key Then Return Json.Str(g, "title")
        Next
        Return key
    End Function

    ''' <summary>按架构优先级挑一个下载地址；x64/x86 机器默认拿 x86x64 包。</summary>
    Public Shared Function Resolve(key As String, Optional arch As String = "") As AttachmentItem
        If Not ByKey.ContainsKey(key) Then Return Nothing
        Dim list As List(Of AttachmentItem) = ByKey(key)
        If list.Count = 0 Then Return Nothing
        If Not String.IsNullOrEmpty(arch) Then
            For Each it As AttachmentItem In list
                If it.Arch = arch Then Return it
            Next
        End If
        For Each p As String In Priority
            For Each it As AttachmentItem In list
                If it.Arch = p Then Return it
            Next
        Next
        Return list(0)
    End Function

    Public Shared Function Open(key As String, Optional arch As String = "") As Boolean
        Dim it As AttachmentItem = Resolve(key, arch)
        If it Is Nothing Then Return False
        ShellRunner.Open(it.Url)
        Return True
    End Function

End Class
