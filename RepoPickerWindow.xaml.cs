using System.Collections.ObjectModel;
using System.Windows;
using GitPushTool.App;

namespace GitPushTool.Wpf;

public partial class RepoPickerWindow : Window
{
    private readonly GitHubClient _client;
    private readonly string _token;
    private readonly ObservableCollection<RepoInfo> _visible = new();
    private List<RepoInfo> _all = new();
    private CancellationTokenSource? _cts;
    private bool _loading;

    public string SelectedUrl { get; private set; } = "";

    public RepoPickerWindow(GitHubClient client, string token)
    {
        InitializeComponent();
        _client = client;
        _token = token;
        RepoList.ItemsSource = _visible;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e) => await LoadAsync();

    private async Task LoadAsync()
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        _cts?.Cancel();
        _cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        Progress.Visibility = Visibility.Visible;
        EmptyText.Text = "正在读取仓库列表…";
        EmptyText.Visibility = Visibility.Visible;
        _all = new List<RepoInfo>();
        _visible.Clear();
        UpdateSelection();

        try
        {
            _all = await _client.GetRepositoriesAsync(_token, _cts.Token);
            ApplyFilter();
            EmptyText.Text = _all.Count == 0
                ? "你的账号下还没有仓库。\r\n点击“新建仓库”创建一个空仓库。"
                : "没有匹配的仓库。";
            EmptyText.Visibility = _visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (OperationCanceledException)
        {
            EmptyText.Text = "读取已取消，点击“刷新列表”重试。";
            EmptyText.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            EmptyText.Text = "读取仓库失败。\r\n" + ex.Message;
            EmptyText.Visibility = Visibility.Visible;
        }
        finally
        {
            _loading = false;
            Progress.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplyFilter()
    {
        var query = SearchBox.Text.Trim();
        _visible.Clear();
        foreach (var repo in _all)
        {
            if (query.Length > 0 &&
                !repo.FullName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !repo.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            _visible.Add(repo);
        }

        EmptyText.Visibility = _visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_visible.Count > 0)
        {
            RepoList.SelectedIndex = 0;
        }
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var repo = RepoList.SelectedItem as RepoInfo;
        if (repo is null)
        {
            SelectedText.Text = "未选择仓库";
            UseButton.IsEnabled = false;
            return;
        }

        SelectedText.Text = repo.FullName + (repo.CanPush ? "" : "（无推送权限）");
        UseButton.IsEnabled = repo.CanPush;
    }

    private void RepoList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        => UpdateSelection();

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!_loading)
        {
            ApplyFilter();
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync();

    private void RepoList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        => UseSelected();

    private void Use_Click(object sender, RoutedEventArgs e) => UseSelected();

    private void UseSelected()
    {
        if (RepoList.SelectedItem is not RepoInfo repo || !repo.CanPush)
        {
            return;
        }

        SelectedUrl = string.IsNullOrWhiteSpace(repo.CloneUrl)
            ? $"https://github.com/{repo.FullName}.git"
            : repo.CloneUrl;
        DialogResult = true;
        Close();
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new CreateRepoWindow(_client, _token) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.CreatedRepository is not null)
        {
            var repo = dialog.CreatedRepository;
            SelectedUrl = string.IsNullOrWhiteSpace(repo.CloneUrl)
                ? $"https://github.com/{repo.FullName}.git"
                : repo.CloneUrl;
            DialogResult = true;
            Close();
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _cts?.Cancel();
    }
}
