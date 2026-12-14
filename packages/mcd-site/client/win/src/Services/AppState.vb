' 全局单例：OAuth 会话、实例库在启动时统一初始化，UI 各页共享同一份状态。
Imports System

Friend NotInheritable Class AppState

    Public Shared ReadOnly Auth As New OAuthClient()

    Public Shared Sub Init()
        InstanceStore.Load()
        AddHandler Auth.LoginStateChanged, Sub(text As String, ok As Boolean)
                                              Logger.Info("账号状态：" & text)
                                          End Sub
        If Auth.IsLoggedIn() Then
            Dim ignored = Auth.LoadProfileAsync()
        End If
    End Sub

    Private Sub New()
    End Sub

End Class
