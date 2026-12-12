using System.Text.RegularExpressions;
using System.Windows;
using GitPushTool.App;

namespace GitPushTool.Wpf;

public partial class CreateRepoWindow : Window
{
    private readonly GitHubClient _client;
    private readonly string _token;
    private CancellationTokenSource? _cts;
    private bool _busy;

    public RepoInfo? CreatedRepository { get; private set; }

    public CreateRepoWindow(GitHubClient client, string token)
    {
        InitializeComponent();
        _client = client;
        _token = token;
        Loaded += (_, _) => NameBox.Focus();
    }

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            SetStatus("请填写仓库名称。");
            NameBox.Focus();
            return;
        }
        if (name.Length > 100 || !Regex.IsMatch(name, @"^[A-Za-z0-9._-]+$") || name is "." or "..")
        {
            SetStatus("仓库名称只能包含字母、数字、点、下划线和连字符，且不能超过 100 个字符。");
            NameBox.Focus();
            return;
        }

        _cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        SetBusy(true, "正在创建仓库…");
        try
        {
            CreatedRepository = await _client.CreateRepositoryAsync(
                _token, name, DescriptionBox.Text.Trim(), PrivateCheck.IsChecked == true, _cts.Token);
            DialogResult = true;
            Close();
        }
        catch (OperationCanceledException)
        {
            SetStatus("已取消。");
        }
        catch (GitHubException ex)
        {
            SetStatus(ex.Message);
        }
        catch (Exception ex)
        {
            SetStatus("创建仓库失败：" + ex.Message);
        }
        finally
        {
            if (IsLoaded)
            {
                SetBusy(false);
            }
        }
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        NameBox.IsEnabled = !busy;
        DescriptionBox.IsEnabled = !busy;
        PrivateCheck.IsEnabled = !busy;
        CreateButton.IsEnabled = !busy;
        if (!string.IsNullOrWhiteSpace(status))
        {
            SetStatus(status, isError: false);
        }
    }

    private void SetStatus(string text, bool isError = true)
    {
        StatusText.Text = text;
        StatusText.Foreground = (System.Windows.Media.Brush)FindResource(isError ? "RedBrush" : "MutedBrush");
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            _cts?.Cancel();
            return;
        }
        DialogResult = false;
        Close();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _cts?.Cancel();
    }
}
