using System.Windows;
using FntvWin.Core;

namespace FntvWin.App;

public partial class LoginWindow : Window
{
    private readonly App _app = (App)Application.Current;
    private bool _busy;

    public LoginWindow()
    {
        InitializeComponent();
        WindowChrome.Attach(this);
        ServerBox.Text = _app.Settings.ServerUrl;
        UserBox.Text = _app.Settings.Username;
        Loaded += (_, _) => { if (string.IsNullOrEmpty(UserBox.Text)) UserBox.Focus(); else PassBox.Focus(); };
    }

    private async void LoginBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        string server = (ServerBox.Text ?? "").Trim();
        string user = (UserBox.Text ?? "").Trim();
        string pass = PassBox.Password;
        if (string.IsNullOrWhiteSpace(server)) { ErrorText.Text = "请填写服务器地址，例如 http://192.168.31.97:8005"; return; }
        if (!server.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !server.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            server = "http://" + server;
        if (!Uri.TryCreate(server, UriKind.Absolute, out _)) { ErrorText.Text = "服务器地址格式不正确"; return; }
        if (string.IsNullOrWhiteSpace(user)) { ErrorText.Text = "请填写用户名"; return; }
        if (string.IsNullOrEmpty(pass)) { ErrorText.Text = "请填写密码"; return; }

        _busy = true;
        LoginBtn.IsEnabled = false;
        ErrorText.Text = "";
        LoginBtn.Content = "登录中…";
        try
        {
            var api = new FnApiClient(server);
            var resp = await api.LoginAsync(user, pass);
            if (!resp.IsSuccess || string.IsNullOrEmpty(resp.Data?.Token))
            {
                ErrorText.Text = resp.Msg switch
                {
                    "Password Incorrect" => "用户名或密码错误",
                    "User not exist" or "User Not Exist" => "用户不存在",
                    "" => "登录失败，请检查服务器地址与账号",
                    _ => "登录失败：" + resp.Msg,
                };
                return;
            }

            var settings = _app.Settings;
            settings.ServerUrl = server;
            settings.Username = user;
            _app.Store.Save(settings);
            _app.Store.SaveToken(api.Token);
            _app.Api = api;
            _app.ShowMain();
            Close();
        }
        catch (FnException ex)
        {
            ErrorText.Text = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorText.Text = "登录失败：" + ex.Message;
        }
        finally
        {
            _busy = false;
            LoginBtn.IsEnabled = true;
            LoginBtn.Content = "登 录";
        }
    }
}
