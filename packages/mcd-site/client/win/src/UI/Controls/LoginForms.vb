' 两个登录窗：微软设备代码登录 / 外置登录（LiteSkin 这类皮肤站）。
' 都做成小窗，主界面不跳走；登录过程的状态都写在同一行提示里。
Imports System
Imports System.Diagnostics
Imports System.Drawing
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>微软登录：显示设备代码，用户在浏览器输入后就自动完成后续换取流程。</summary>
Friend Class MicrosoftLoginForm
    Inherits Form

    Private ReadOnly _code As Label = Ui.Label("······", Theme.TitleFont, Theme.Text, ContentAlignment.MiddleCenter)
    Private ReadOnly _hint As Label = Ui.Label("正在向微软申请登录代码…", Theme.SmallFont, Theme.TextDim)
    Private ReadOnly _open As OreButton = Ui.Button("打开登录页面", OreButtonVariant.Primary, 150, 40)
    Private ReadOnly _cancel As OreButton = Ui.Button("取消", OreButtonVariant.Ghost, 96, 40)
    Private ReadOnly _cts As New CancellationTokenSource()
    Private _url As String = "https://microsoft.com/link"

    Public Property Success As Boolean = False

    Public Sub New()
        Me.Text = "登录微软账号"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.StartPosition = FormStartPosition.CenterParent
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.ShowInTaskbar = False
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.Text
        Me.Font = Theme.BodyFont
        Me.AutoScaleMode = AutoScaleMode.None
        Me.ClientSize = New Size(480, 250)

        Dim title As Label = Ui.Label("在浏览器里输入下面的代码", Theme.H2Font, Theme.Text)
        title.SetBounds(24, 18, 420, 28)
        _code.SetBounds(24, 52, 432, 56)
        _code.BackColor = Theme.Sunken
        _hint.SetBounds(24, 116, 432, 40)
        _hint.TextAlign = ContentAlignment.TopLeft
        _open.SetBounds(24, 176, 150, 40)
        _cancel.SetBounds(190, 176, 96, 40)
        AddHandler _open.Click, Sub()
                                    Try
                                        Process.Start(New ProcessStartInfo(_url) With {.UseShellExecute = True})
                                    Catch ex As Exception
                                        _hint.Text = "打不开浏览器，请手动访问 " & _url & "：" & ex.Message
                                    End Try
                                End Sub
        AddHandler _cancel.Click, Sub()
                                      _cts.Cancel()
                                      Me.Close()
                                  End Sub

        Me.Controls.Add(title)
        Me.Controls.Add(_code)
        Me.Controls.Add(_hint)
        Me.Controls.Add(_open)
        Me.Controls.Add(_cancel)
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Theme.ApplyDarkChrome(Me)
        Dim ignored As Task = StartLoginAsync()
    End Sub

    Private Async Function StartLoginAsync() As Task
        Dim ok As Boolean = Await MinecraftAuth.LoginAsync(
            Sub(code As String, url As String)
                _url = url
                _code.Text = code
                _hint.Text = "打开 " & url & "，输入代码 " & code & " 并同意授权；代码已复制到剪贴板。"
                Try
                    Clipboard.SetText(code)
                Catch
                End Try
            End Sub, _cts.Token)
        Success = ok
        If ok Then
            Me.DialogResult = DialogResult.OK
            Me.Close()
        End If
    End Function

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Not Success Then _cts.Cancel()
        MyBase.OnFormClosing(e)
    End Sub
End Class

''' <summary>外置登录（authlib-injector / LiteSkin 等皮肤站）。</summary>
Friend Class ExternalLoginForm
    Inherits Form

    Private ReadOnly _server As OreTextField
    Private ReadOnly _user As OreTextField
    Private ReadOnly _pass As OreTextField
    Private ReadOnly _hint As Label = Ui.Label("", Theme.SmallFont, Theme.TextDim)
    Private ReadOnly _go As OreButton = Ui.Button("登录", OreButtonVariant.Primary, 120, 40)
    Private ReadOnly _cancel As OreButton = Ui.Button("取消", OreButtonVariant.Ghost, 96, 40)

    Public Property Account As JavaAccount = Nothing

    Public Sub New()
        Me.Text = "外置登录（皮肤站）"
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.StartPosition = FormStartPosition.CenterParent
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.ShowInTaskbar = False
        Me.BackColor = Theme.Deep
        Me.ForeColor = Theme.Text
        Me.Font = Theme.BodyFont
        Me.AutoScaleMode = AutoScaleMode.None
        Me.ClientSize = New Size(480, 400)

        Dim saved As JavaAccount = MinecraftAuth.StoredAccount()
        Dim server As String = If(saved IsNot Nothing AndAlso saved.Server <> "", saved.Server, ExternalAuth.DefaultServer)
        _server = Ui.Field("验证服务器地址（皮肤站 API 根地址）", server)
        _user = Ui.Field("邮箱 / 用户名", "")
        _pass = Ui.Field("密码", "")
        _pass.UsePassword = True
        _server.SetBounds(24, 16, 432, 68)
        _user.SetBounds(24, 96, 432, 68)
        _pass.SetBounds(24, 176, 432, 68)
        _hint.SetBounds(24, 252, 432, 44)
        _hint.TextAlign = ContentAlignment.TopLeft
        _go.SetBounds(24, 306, 120, 40)
        _cancel.SetBounds(156, 306, 96, 40)
        AddHandler _go.Click, Sub() LoginAsync()
        AddHandler _cancel.Click, Sub() Me.Close()

        Me.Controls.Add(_server)
        Me.Controls.Add(_user)
        Me.Controls.Add(_pass)
        Me.Controls.Add(_hint)
        Me.Controls.Add(_go)
        Me.Controls.Add(_cancel)
    End Sub

    Private Async Sub LoginAsync()
        _go.Enabled = False
        _hint.Text = "正在登录…（首次会自动下载 authlib-injector）"
        Try
            Dim acct As JavaAccount = Await ExternalAuth.LoginAsync(_server.TextValue, _user.TextValue.Trim(),
                                                                   _pass.TextValue, CancellationToken.None)
            MinecraftAuth.SetAccount(acct)
            Account = acct
            Me.DialogResult = DialogResult.OK
            Me.Close()
        Catch ex As Exception
            _hint.Text = ex.Message
        Finally
            _go.Enabled = True
        End Try
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Theme.ApplyDarkChrome(Me)
    End Sub
End Class
