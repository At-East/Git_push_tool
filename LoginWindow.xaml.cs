using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using GitPushTool.App;

namespace GitPushTool.Wpf;

public partial class LoginWindow : Window
{
    private readonly GitHubClient _client;
    private CancellationTokenSource? _cts;
    private DeviceCodeInfo? _deviceInfo;
    private bool _busy;

    public AccountInfo? Account { get; private set; }
    public string Token { get; private set; } = "";
    public string OAuthClientId { get; private set; } = "";
    public string EnteredClientId => ClientIdBox.Text.Trim();

    public LoginWindow(GitHubClient client, string initialClientId)
    {
        InitializeComponent();
        _client = client;
        OAuthClientId = initialClientId ?? "";
        ClientIdBox.Text = OAuthClientId;
        UpdatePrimaryText();
    }

    private void Tabs_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdatePrimaryText();
        if (CodePanel is not null)
        {
            CodePanel.Visibility = Tabs.SelectedIndex == 1 && _deviceInfo is not null
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private void UpdatePrimaryText()
    {
        if (PrimaryButton is null || Tabs is null || _busy)
        {
            return;
        }

        PrimaryButton.Content = Tabs.SelectedIndex == 0 ? "登录 GitHub" : "开始浏览器授权";
        StatusText.Text = Tabs.SelectedIndex == 0
            ? "令牌只保存在本机，不会上传。"
            : "需要已启用 Device Flow 的 OAuth App。";
        StatusText.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
    }

    private async void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        if (Tabs.SelectedIndex == 0)
        {
            await LoginWithTokenAsync();
        }
        else
        {
            await LoginWithDeviceFlowAsync();
        }
    }

    private async Task LoginWithTokenAsync()
    {
        var token = TokenBox.Password.Trim();
        if (token.Length == 0)
        {
            SetStatus("请粘贴 GitHub 访问令牌。", isError: true);
            TokenBox.Focus();
            return;
        }

        _cts = new CancellationTokenSource();
        SetBusy(true, "正在验证令牌…");
        try
        {
            var account = await _client.GetUserAsync(token, _cts.Token);
            Token = token;
            Account = account;
            DialogResult = true;
            Close();
        }
        catch (OperationCanceledException)
        {
            SetStatus("已取消。");
        }
        catch (GitHubException ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        catch (Exception ex)
        {
            SetStatus("登录失败：" + ex.Message, isError: true);
        }
        finally
        {
            if (IsLoaded)
            {
                SetBusy(false);
            }
        }
    }

    private async Task LoginWithDeviceFlowAsync()
    {
        var clientId = ClientIdBox.Text.Trim();
        if (clientId.Length == 0)
        {
            SetStatus("请填写 OAuth App 的 Client ID。", isError: true);
            ClientIdBox.Focus();
            return;
        }

        OAuthClientId = clientId;
        _cts = new CancellationTokenSource(TimeSpan.FromMinutes(16));
        SetBusy(true, "正在向 GitHub 申请设备授权码…");
        CodePanel.Visibility = Visibility.Collapsed;

        try
        {
            var info = await _client.StartDeviceFlowAsync(clientId, "repo read:user", _cts.Token);
            _deviceInfo = info;
            CodeText.Text = info.UserCode;
            CodePanel.Visibility = Visibility.Visible;
            try
            {
                Clipboard.SetText(info.UserCode);
                SetStatus("授权码已复制，请在浏览器中粘贴并确认。");
            }
            catch
            {
                SetStatus("请在浏览器中输入下面的授权码。");
            }

            OpenUrl(info.VerificationUri);
            var token = await _client.PollDeviceTokenAsync(info, clientId,
                message => SetStatus(message), _cts.Token);
            SetStatus("授权成功，正在读取账号信息…");
            var account = await _client.GetUserAsync(token, _cts.Token);
            Token = token;
            Account = account;
            DialogResult = true;
            Close();
        }
        catch (OperationCanceledException)
        {
            SetStatus("已取消浏览器授权。");
        }
        catch (GitHubException ex)
        {
            SetStatus(ex.Message, isError: true);
        }
        catch (Exception ex)
        {
            SetStatus("浏览器授权失败：" + ex.Message, isError: true);
        }
        finally
        {
            if (IsLoaded)
            {
                SetBusy(false);
            }
        }
    }

    private void CopyCode_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceInfo is null)
        {
            return;
        }
        try
        {
            Clipboard.SetText(_deviceInfo.UserCode);
            SetStatus("授权码已复制。", isError: false);
        }
        catch
        {
            SetStatus("复制失败，请手动选中授权码。", isError: true);
        }
    }

    private void OpenDevice_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceInfo is not null)
        {
            OpenUrl(_deviceInfo.VerificationUri);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            _cts?.Cancel();
            SetStatus("正在取消…");
            CancelButton.IsEnabled = false;
            return;
        }
        DialogResult = false;
        Close();
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        PrimaryButton.IsEnabled = !busy;
        Tabs.IsEnabled = !busy;
        CancelButton.IsEnabled = true;
        if (!string.IsNullOrWhiteSpace(status))
        {
            SetStatus(status);
        }
    }

    private void SetStatus(string text, bool isError = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = (System.Windows.Media.Brush)FindResource(isError ? "RedBrush" : "MutedBrush");
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            MessageBox.Show("无法打开浏览器，请手动访问：\r\n" + url, "Git 推送助手",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OpenLink(object sender, RequestNavigateEventArgs e)
    {
        OpenUrl(e.Uri.AbsoluteUri);
        e.Handled = true;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _cts?.Cancel();
    }
}
