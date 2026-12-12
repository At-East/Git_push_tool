using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using GitPushTool.App;

namespace GitPushTool.Wpf;

public partial class MainWindow : Window
{
    private sealed class ChangeRow
    {
        public string StatusText { get; init; } = "";
        public string DisplayPath { get; init; } = "";
        public string SizeText { get; init; } = "";
    }

    private readonly GitHubClient _github = new();
    private readonly ObservableCollection<ChangeRow> _changeRows = new();
    private readonly bool _demoMode;
    private AppSettings _settings;
    private AccountInfo? _account;
    private string _token = "";
    private RepoState? _state;
    private string _currentFolder = "";
    private CancellationTokenSource? _inspectCts;
    private CancellationTokenSource? _operationCts;
    private bool _busy;
    private bool _remoteEdited;
    private bool _branchEdited;
    private bool _suppressRemoteEvent;
    private bool _suppressBranchEvent;

    public MainWindow(bool demoMode = false)
    {
        _demoMode = demoMode;
        InitializeComponent();
        _settings = SettingsStore.Load();

        ChangeList.ItemsSource = _changeRows;
        Width = Math.Max(900, _settings.WindowWidth);
        Height = Math.Max(900, _settings.WindowHeight);
        var area = SystemParameters.WorkArea;
        Width = Math.Min(Width, area.Width - 40);
        Height = Math.Min(Height, area.Height - 40);

        var session = AuthStore.Load();
        if (session is not null)
        {
            _account = session.Account;
            _token = session.Token;
        }

        FolderTextBox.Text = _settings.LastFolder;
        RemoteTextBox.Text = _settings.RemoteUrl;
        BranchTextBox.Text = string.IsNullOrWhiteSpace(_settings.Branch) ? "main" : _settings.Branch;
        _remoteEdited = false;
        _branchEdited = false;
        GitignoreCheck.IsChecked = _settings.CreateGitIgnore;
        ForceCheck.IsChecked = _settings.ForcePush;
        OpenRepoCheck.IsChecked = _settings.OpenRepoAfterPush;

        ApplyAccountUi();
        UpdateRemoteHint();
        UpdateStats(null);
        UpdateChanges(null);

        FolderTextBox.LostFocus += (_, _) => _ = InspectFolderAsync(force: false);
        RemoteTextBox.TextChanged += (_, _) =>
        {
            if (!_suppressRemoteEvent)
            {
                _remoteEdited = true;
                UpdateRemoteHint();
            }
        };
        RemoteTextBox.LostFocus += (_, _) =>
        {
            if (RemoteInfo.TryParse(RemoteTextBox.Text, out var info, out _))
            {
                SetRemoteText(info.Url, edited: true);
            }
        };
        BranchTextBox.TextChanged += (_, _) =>
        {
            if (!_suppressBranchEvent)
            {
                _branchEdited = true;
            }
        };

        if (_demoMode)
        {
            LoadDemoState();
        }
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_demoMode)
        {
            return;
        }

        if (_account is not null)
        {
            AppendLog("已加载保存的 GitHub 登录，正在验证…", LogKind.Info);
            _ = ValidateSavedLoginAsync();
        }
        else
        {
            AppendLog("欢迎使用 Git 推送助手。请先登录 GitHub，再选择要推送的文件夹。", LogKind.Info);
        }

        if (Directory.Exists(_settings.LastFolder))
        {
            FolderTextBox.Text = _settings.LastFolder;
            await InspectFolderAsync(force: true);
        }
        else
        {
            StatusText.Text = "请选择一个本地文件夹。";
        }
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

    private void ApplyAccountUi()
    {
        if (_account is null)
        {
            HeaderAvatarText.Text = "?";
            HeaderAvatarText.Foreground = (Brush)FindResource("FaintBrush");
            HeaderNameText.Text = "未登录";
            HeaderStatusText.Text = "登录后即可推送";
            CardAvatarText.Text = "?";
            CardAvatarText.Foreground = (Brush)FindResource("FaintBrush");
            CardNameText.Text = "未登录";
            CardStatusText.Text = "使用 GitHub 账号登录";
            LoginButton.Content = "登录 GitHub";
            LoginButton.Style = (Style)FindResource("PrimaryButton");
            AccountActionButton.Content = "登录";
            AccountActionButton.Style = (Style)FindResource("PrimaryButton");
        }
        else
        {
            HeaderAvatarText.Text = _account.Initial;
            HeaderAvatarText.Foreground = (Brush)FindResource("AccentBrush");
            HeaderNameText.Text = _account.DisplayName;
            HeaderStatusText.Text = "@" + _account.Login + " · 已连接";
            CardAvatarText.Text = _account.Initial;
            CardAvatarText.Foreground = (Brush)FindResource("AccentBrush");
            CardNameText.Text = _account.DisplayName;
            CardStatusText.Text = "@" + _account.Login + " · 已连接";
            LoginButton.Content = "退出";
            LoginButton.Style = (Style)FindResource("SecondaryButton");
            AccountActionButton.Content = "退出";
            AccountActionButton.Style = (Style)FindResource("SecondaryButton");
        }
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        if (_account is not null)
        {
            if (MessageBox.Show("确定退出 GitHub 登录吗？本机保存的令牌会被删除。", "退出登录",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            _account = null;
            _token = "";
            AuthStore.Clear();
            ApplyAccountUi();
            AppendLog("已退出 GitHub 登录。", LogKind.Info);
            StatusText.Text = "已退出登录。";
            return;
        }

        await ShowLoginDialogAsync();
    }

    private void AccountAction_Click(object sender, RoutedEventArgs e)
    {
        Login_Click(sender, e);
    }

    private Task<bool> ShowLoginDialogAsync()
    {
        var dialog = new LoginWindow(_github, _settings.OAuthClientId) { Owner = this };
        var result = dialog.ShowDialog();
        var clientId = string.IsNullOrWhiteSpace(dialog.OAuthClientId) ? dialog.EnteredClientId : dialog.OAuthClientId;
        if (!string.IsNullOrWhiteSpace(clientId))
        {
            _settings.OAuthClientId = clientId;
            SaveSettings();
        }

        if (result != true || dialog.Account is null)
        {
            return Task.FromResult(false);
        }

        _account = dialog.Account;
        _token = dialog.Token;
        ApplyAccountUi();
        var saved = AuthStore.Save(_account, _token);
        AppendLog($"已登录 GitHub：@{_account.Login}", LogKind.Success);
        if (!saved)
        {
            AppendLog("警告：令牌无法写入本机安全存储；关闭程序后需要重新登录。", LogKind.Warning);
        }
        StatusText.Text = "已登录 GitHub：@" + _account.Login;
        return Task.FromResult(true);
    }

    private async Task<bool> EnsureLoginAsync()
    {
        if (_account is not null && !string.IsNullOrWhiteSpace(_token))
        {
            return true;
        }
        return await ShowLoginDialogAsync();
    }

    private async Task ValidateSavedLoginAsync()
    {
        if (_account is null || string.IsNullOrWhiteSpace(_token))
        {
            return;
        }

        try
        {
            var fresh = await _github.GetUserAsync(_token, CancellationToken.None);
            _account = fresh;
            ApplyAccountUi();
            AuthStore.Save(_account, _token);
            AppendLog($"登录状态有效：@{_account.Login}", LogKind.Success);
        }
        catch (GitHubException ex) when (ex.StatusCode == 401)
        {
            _account = null;
            _token = "";
            AuthStore.Clear();
            ApplyAccountUi();
            AppendLog("保存的 GitHub 登录已失效，请重新登录。", LogKind.Warning);
        }
        catch (Exception ex)
        {
            HeaderStatusText.Text = "@" + _account.Login + " · 离线缓存";
            CardStatusText.Text = "@" + _account.Login + " · 离线缓存";
            AppendLog("暂时无法验证登录状态：" + ex.Message, LogKind.Warning);
        }
    }

    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择要提交并推送的文件夹",
            Multiselect = false,
        };
        if (Directory.Exists(_currentFolder))
        {
            dialog.InitialDirectory = _currentFolder;
        }
        if (dialog.ShowDialog(this) == true)
        {
            FolderTextBox.Text = dialog.FolderName;
            await InspectFolderAsync(force: true);
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await InspectFolderAsync(force: true);

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(_currentFolder))
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + _currentFolder + "\"") { UseShellExecute = true });
            }
            catch
            {
                // Ignore explorer errors.
            }
        }
    }

    private async Task InspectFolderAsync(bool force)
    {
        var folder = (FolderTextBox.Text ?? "").Trim().Trim('"');
        if (!Directory.Exists(folder))
        {
            if (force)
            {
                StatusText.Text = "文件夹不存在。";
            }
            return;
        }

        var full = Path.GetFullPath(folder);
        if (!force && string.Equals(full, _currentFolder, StringComparison.OrdinalIgnoreCase) && _state is not null)
        {
            return;
        }

        if (!string.Equals(full, _currentFolder, StringComparison.OrdinalIgnoreCase))
        {
            _branchEdited = false;
            _remoteEdited = false;
        }
        _currentFolder = full;
        _inspectCts?.Cancel();
        var cts = new CancellationTokenSource();
        _inspectCts = cts;
        FolderStatusText.Text = "正在检测 Git 状态…";
        try
        {
            var state = await GitService.InspectAsync(full, cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }
            _state = state;
            UpdateStateUi();
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer inspection.
        }
        catch (Exception ex)
        {
            _state = null;
            FolderStatusText.Text = "检测失败：" + ex.Message;
            FolderStatusText.Foreground = (Brush)FindResource("RedBrush");
            AppendLog("检测失败：" + ex.Message, LogKind.Error);
        }
        finally
        {
            if (ReferenceEquals(_inspectCts, cts))
            {
                _inspectCts = null;
            }
            cts.Dispose();
        }
    }

    private void UpdateStateUi()
    {
        var state = _state;
        if (state is null)
        {
            UpdateStats(null);
            return;
        }

        if (!state.IsRepo)
        {
            FolderStatusText.Text = "未检测到 Git 仓库，推送时会询问是否初始化。";
            FolderStatusText.Foreground = (Brush)FindResource("AmberBrush");
            UpdateChanges(null);
            UpdateStats(state);
            UpdateRemoteHint();
            PushButton.IsEnabled = !_busy;
            CommitButton.IsEnabled = !_busy;
            return;
        }

        var branch = string.IsNullOrWhiteSpace(state.Branch) ? "main" : state.Branch;
        FolderStatusText.Text = $"Git 仓库 · {branch} · " +
                                (state.HasCommits ? $"{state.ChangeCount} 项变更" : "尚无提交") +
                                (!string.Equals(state.Root, state.SelectedFolder, StringComparison.OrdinalIgnoreCase)
                                    ? " · 使用上级仓库根目录"
                                    : "");
        FolderStatusText.Foreground = (Brush)FindResource("MutedBrush");

        if (!_branchEdited)
        {
            SetBranchText(branch);
        }

        if (!_remoteEdited && !string.IsNullOrWhiteSpace(state.Remote) &&
            RemoteInfo.TryParse(state.Remote, out var remote, out _))
        {
            SetRemoteText(remote.Url, edited: false);
        }

        if (string.IsNullOrWhiteSpace(MessageTextBox.Text))
        {
            MessageTextBox.Text = DefaultMessage(state.SelectedFolder);
        }

        UpdateChanges(state);
        UpdateStats(state);
        UpdateRemoteHint();
        PushButton.IsEnabled = !_busy;
        CommitButton.IsEnabled = !_busy;
    }

    private void UpdateStats(RepoState? state)
    {
        if (state is null || !state.IsRepo)
        {
            StatChangesValue.Text = "0";
            StatChangesValue.Foreground = (Brush)FindResource("MutedBrush");
            StatAheadValue.Text = "0";
            StatAheadValue.Foreground = (Brush)FindResource("MutedBrush");
            StatBranchValue.Text = "无";
            StatBranchValue.Foreground = (Brush)FindResource("MutedBrush");
            return;
        }

        StatChangesValue.Text = state.ChangeCount.ToString("N0");
        StatChangesValue.Foreground = state.ChangeCount > 0
            ? (Brush)FindResource("AmberBrush")
            : (Brush)FindResource("TextBrush");
        StatAheadValue.Text = !state.HasCommits ? "0" : !state.HasUpstream ? "未关联" : state.Ahead.ToString("N0");
        StatAheadValue.Foreground = state.HasUpstream && state.Ahead > 0
            ? (Brush)FindResource("AccentBrush")
            : (Brush)FindResource("TextBrush");
        StatBranchValue.Text = string.IsNullOrWhiteSpace(state.Branch) ? "main" : state.Branch;
        StatBranchValue.Foreground = (Brush)FindResource("TextBrush");
    }

    private void UpdateChanges(RepoState? state)
    {
        _changeRows.Clear();
        if (state is not null)
        {
            foreach (var change in state.Changes)
            {
                _changeRows.Add(new ChangeRow
                {
                    StatusText = change.StatusText,
                    DisplayPath = change.DisplayPath,
                    SizeText = change.IsDeleted ? "—" : Formatting.Bytes(change.Size),
                });
            }
        }
        ChangeSummaryText.Text = state is null
            ? "尚未检测到 Git 仓库。"
            : $"共 {state.ChangeCount:N0} 项变更 · 合计 {Formatting.Bytes(state.TotalChangeBytes)}" +
              (state.ScanTruncated ? " · 仅显示前 5000 项" : "");
    }

    private void SetRemoteText(string value, bool edited)
    {
        _suppressRemoteEvent = true;
        RemoteTextBox.Text = value ?? "";
        _suppressRemoteEvent = false;
        _remoteEdited = edited;
        UpdateRemoteHint();
    }

    private void SetBranchText(string value)
    {
        _suppressBranchEvent = true;
        BranchTextBox.Text = value ?? "";
        _suppressBranchEvent = false;
    }

    private void UpdateRemoteHint()
    {
        var text = (RemoteTextBox.Text ?? "").Trim();
        if (text.Length == 0)
        {
            RemoteHintText.Text = "登录后可点击“选择仓库”从账号中挑选。";
            RemoteHintText.Foreground = (Brush)FindResource("MutedBrush");
            return;
        }

        if (RemoteInfo.TryParse(text, out var info, out var error))
        {
            RemoteHintText.Text = "将推送到 github.com/" + info.FullName;
            RemoteHintText.Foreground = (Brush)FindResource("AccentBrush");
        }
        else
        {
            RemoteHintText.Text = error;
            RemoteHintText.Foreground = (Brush)FindResource("RedBrush");
        }
    }

    private static string DefaultMessage(string folder)
    {
        var name = new DirectoryInfo(folder).Name;
        return $"更新 {name}（{DateTime.Now:yyyy-MM-dd HH:mm}）";
    }

    private async void PickRepo_Click(object sender, RoutedEventArgs e)
    {
        if (!await EnsureLoginAsync())
        {
            return;
        }

        var dialog = new RepoPickerWindow(_github, _token) { Owner = this };
        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.SelectedUrl))
        {
            SetRemoteText(dialog.SelectedUrl, edited: true);
            StatusText.Text = "已选择目标仓库。";
            AppendLog("目标仓库：" + RemoteHintText.Text, LogKind.Info);
        }
    }

    private async void NewRepo_Click(object sender, RoutedEventArgs e)
    {
        if (!await EnsureLoginAsync())
        {
            return;
        }

        var dialog = new CreateRepoWindow(_github, _token) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.CreatedRepository is not null)
        {
            var repo = dialog.CreatedRepository;
            SetRemoteText(repo.CloneUrl, edited: true);
            if (!string.IsNullOrWhiteSpace(repo.DefaultBranch))
            {
                SetBranchText(repo.DefaultBranch);
                _branchEdited = false;
            }
            AppendLog($"已创建仓库：{repo.FullName}", LogKind.Success);
            StatusText.Text = "仓库已创建，可以开始推送。";
        }
    }

    private async void Push_Click(object sender, RoutedEventArgs e) => await StartPushAsync(commitOnly: false);

    private async void Commit_Click(object sender, RoutedEventArgs e) => await StartPushAsync(commitOnly: true);

    private async Task StartPushAsync(bool commitOnly)
    {
        if (_busy)
        {
            return;
        }

        var folder = (FolderTextBox.Text ?? "").Trim().Trim('"');
        if (!Directory.Exists(folder))
        {
            MessageBox.Show("请先选择一个存在的本地文件夹。", "Git 推送助手",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _currentFolder = Path.GetFullPath(folder);

        if (!await GitService.IsGitAvailableAsync(CancellationToken.None))
        {
            MessageBox.Show("未找到 Git。请先安装 Git for Windows，并确认 git.exe 已加入 PATH。",
                "缺少 Git", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        RemoteInfo? remote = null;
        if (!commitOnly)
        {
            if (!RemoteInfo.TryParse(RemoteTextBox.Text, out remote, out var remoteError))
            {
                MessageBox.Show(remoteError, "仓库地址不正确", MessageBoxButton.OK, MessageBoxImage.Warning);
                RemoteTextBox.Focus();
                return;
            }
            if (!await EnsureLoginAsync())
            {
                return;
            }
        }

        var branch = (BranchTextBox.Text ?? "").Trim();
        if (branch.Length == 0)
        {
            MessageBox.Show("请填写要推送的分支名，例如 main。", "分支不能为空",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            await GitService.ValidateBranchNameAsync(branch, CancellationToken.None);
        }
        catch (GitException ex)
        {
            MessageBox.Show(ex.Message, "分支名不正确", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_state is null || !string.Equals(_state.SelectedFolder, _currentFolder, StringComparison.OrdinalIgnoreCase))
        {
            await InspectFolderAsync(force: true);
        }

        var isRepo = _state?.IsRepo == true;
        var root = isRepo ? _state!.Root : _currentFolder;
        if (!isRepo)
        {
            var answer = MessageBox.Show(
                "这个文件夹还不是 Git 仓库。\r\n\r\n是否立即初始化，并继续" + (commitOnly ? "提交" : "提交并推送") + "？",
                "初始化 Git 仓库", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        if (!commitOnly && isRepo && !string.IsNullOrWhiteSpace(_state!.Remote) &&
            RemoteInfo.TryParse(_state.Remote, out var existing, out _) &&
            !string.Equals(existing.Url, remote!.Url, StringComparison.OrdinalIgnoreCase))
        {
            var answer = MessageBox.Show(
                $"当前仓库的 origin 指向：\r\n{existing.FullName}\r\n\r\n本次将改为：\r\n{remote.FullName}\r\n\r\n继续吗？",
                "修改远程仓库", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        if (!commitOnly && ForceCheck.IsChecked == true)
        {
            var answer = MessageBox.Show(
                "强制推送会用本地历史覆盖远程分支（--force-with-lease）。\r\n\r\n" +
                "如果远程分支有其他人的新提交，仍可能造成丢失。确定继续吗？",
                "确认强制推送", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        var message = (MessageTextBox.Text ?? "").Trim();
        if (message.Length == 0)
        {
            message = DefaultMessage(_currentFolder);
            MessageTextBox.Text = message;
        }

        _operationCts = new CancellationTokenSource();
        var token = _operationCts.Token;
        SetBusy(true, commitOnly ? "正在提交…" : "正在推送…");
        AppendLog("────────────────────────────────────────", LogKind.Normal);
        AppendLog(commitOnly ? "开始提交" : "开始提交并推送", LogKind.Step);
        AppendLog("文件夹：" + _currentFolder, LogKind.Info);
        if (remote is not null)
        {
            AppendLog("目标仓库：" + remote.FullName + " · 分支 " + branch, LogKind.Info);
        }

        IProgress<string> gitLog = new Progress<string>(line => AppendLog("  " + line, LogKind.Git));
        IProgress<string> infoLog = new Progress<string>(text => AppendLog(text, LogKind.Info));
        var success = false;
        var hash = "";

        try
        {
            if (!isRepo)
            {
                root = await GitService.InitRepositoryAsync(
                    _currentFolder, branch, GitignoreCheck.IsChecked == true, infoLog.Report, token);
                isRepo = true;
            }

            if (!commitOnly)
            {
                AppendLog("设置远程仓库…", LogKind.Step);
                await GitService.SetRemoteAsync(root, remote!.Url, token);
                _remoteEdited = false;
                SetRemoteText(remote.Url, edited: false);
            }

            await GitService.EnsureIdentityAsync(root, _account, infoLog.Report, token);
            await GitService.CheckoutBranchAsync(root, branch, token);

            var largeFiles = await GitService.FindLargeFilesAsync(root, GitService.WarnFileSize, token);
            if (largeFiles.Count > 0)
            {
                var blocking = largeFiles.Any(f => f.Size >= GitService.GitHubMaxFileSize);
                var preview = string.Join("\r\n", largeFiles.Take(5)
                    .Select(f => "• " + f.Path + "  (" + Formatting.Bytes(f.Size) + ")"));
                if (largeFiles.Count > 5)
                {
                    preview += $"\r\n…另有 {largeFiles.Count - 5} 个文件";
                }
                var question = "发现较大的文件：\r\n\r\n" + preview + "\r\n\r\n" +
                               (blocking
                                   ? "其中有文件达到或超过 GitHub 的 100 MB 单文件限制，推送很可能被拒绝。\r\n" +
                                     "建议先移出仓库、加入 .gitignore，或改用 Git LFS。\r\n\r\n仍要尝试继续吗？"
                                   : "GitHub 对单个文件有 100 MB 限制，超过 50 MB 的文件建议使用 Git LFS。\r\n\r\n仍要继续吗？");
                if (MessageBox.Show(question, "大文件检查", MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    AppendLog("已取消：用户选择先处理大文件。", LogKind.Warning);
                    StatusText.Text = "已取消，请先处理大文件。";
                    return;
                }
            }

            AppendLog("暂存全部变更…", LogKind.Step);
            await GitService.StageAllAsync(root, token);

            var hasStaged = await GitService.HasStagedChangesAsync(root, token);
            if (hasStaged)
            {
                AppendLog("提交说明：" + message, LogKind.Step);
                var (committed, commitHash) = await GitService.CommitAsync(root, message, token);
                if (committed)
                {
                    hash = commitHash;
                    AppendLog("提交完成：" + hash, LogKind.Success);
                }
            }
            else
            {
                AppendLog("工作区没有新的变更。", LogKind.Info);
                if (!await GitService.HasCommitsAsync(root, token))
                {
                    throw new GitException("没有可提交的文件。文件夹为空，或所有文件都被 .gitignore 忽略了。");
                }
            }

            if (!commitOnly)
            {
                AppendLog("推送分支 " + branch + " 到 " + remote!.FullName + " …", LogKind.Step);
                await GitService.PushAsync(root, branch, remote.Url, _token, ForceCheck.IsChecked == true,
                    gitLog.Report, token);
                AppendLog("推送完成。", LogKind.Success);
            }

            success = true;
            StatusText.Text = commitOnly ? "提交完成。" : "推送完成。";
        }
        catch (OperationCanceledException)
        {
            AppendLog("操作已取消。", LogKind.Warning);
            StatusText.Text = "操作已取消。";
        }
        catch (GitException ex)
        {
            var friendly = GitService.FriendlyError(ex.Result?.Text ?? ex.Message);
            AppendLog(friendly, LogKind.Error);
            if (ex.Result is not null && !string.IsNullOrWhiteSpace(ex.Result.Text))
            {
                AppendLog(ex.Result.Text.TrimEnd(), LogKind.Git);
            }
            StatusText.Text = "操作失败。";
            MessageBox.Show(friendly + "\r\n\r\n详细信息见“推送日志”。",
                commitOnly ? "提交失败" : "推送失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            AppendLog("发生错误：" + ex.Message, LogKind.Error);
            StatusText.Text = "操作失败。";
            MessageBox.Show("发生错误：\r\n" + ex.Message, "Git 推送助手",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
            _operationCts?.Dispose();
            _operationCts = null;
            await InspectFolderAsync(force: true);
        }

        if (!success)
        {
            return;
        }

        if (commitOnly)
        {
            MessageBox.Show("提交成功。" + (hash.Length > 0 ? "\r\n\r\n提交：" + hash : ""),
                "提交成功", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            var summary = "推送成功。" + (hash.Length > 0 ? "\r\n提交：" + hash : "") +
                          "\r\n\r\n仓库：https://github.com/" + remote!.FullName;
            if (OpenRepoCheck.IsChecked == true)
            {
                var result = MessageBox.Show(summary + "\r\n\r\n是否在浏览器中打开仓库？", "推送成功",
                    MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (result == MessageBoxResult.Yes)
                {
                    OpenUrl("https://github.com/" + remote.FullName);
                }
            }
            else
            {
                MessageBox.Show(summary, "推送成功", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        ProgressBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        PushButton.IsEnabled = !busy && _state is not null;
        CommitButton.IsEnabled = !busy && _state is not null;
        BrowseButton.IsEnabled = !busy;
        PickRepoButton.IsEnabled = !busy;
        NewRepoButton.IsEnabled = !busy;
        FolderTextBox.IsEnabled = !busy;
        RemoteTextBox.IsEnabled = !busy;
        BranchTextBox.IsEnabled = !busy;
        MessageTextBox.IsEnabled = !busy;
        LoginButton.IsEnabled = !busy;
        AccountActionButton.IsEnabled = !busy;
        ForceCheck.IsEnabled = !busy;
        GitignoreCheck.IsEnabled = !busy;
        OpenRepoCheck.IsEnabled = !busy;
        if (!string.IsNullOrWhiteSpace(status))
        {
            StatusText.Text = status;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _operationCts?.Cancel();
        StatusText.Text = "正在取消…";
        CancelButton.IsEnabled = false;
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        LogBox.Document.Blocks.Clear();
    }

    private void CopyLog_Click(object sender, RoutedEventArgs e)
    {
        var text = new TextRange(LogBox.Document.ContentStart, LogBox.Document.ContentEnd).Text;
        if (!string.IsNullOrWhiteSpace(text))
        {
            Clipboard.SetText(text);
            StatusText.Text = "日志已复制到剪贴板。";
        }
    }

    private void OpenFolderLog_Click(object sender, RoutedEventArgs e) => OpenFolder_Click(sender, e);

    private enum LogKind
    {
        Normal,
        Info,
        Success,
        Warning,
        Error,
        Git,
        Step,
    }

    private void AppendLog(string message, LogKind kind)
    {
        if (LogBox is null)
        {
            return;
        }

        if (LogBox.Document.Blocks.Count > 3000)
        {
            LogBox.Document.Blocks.Clear();
        }

        var color = kind switch
        {
            LogKind.Success => Color.FromRgb(87, 171, 90),
            LogKind.Warning => Color.FromRgb(210, 153, 34),
            LogKind.Error => Color.FromRgb(248, 81, 73),
            LogKind.Info => Color.FromRgb(121, 192, 255),
            LogKind.Git => Color.FromRgb(139, 148, 158),
            LogKind.Step => Color.FromRgb(165, 214, 255),
            _ => Color.FromRgb(201, 209, 217),
        };

        var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 2) };
        paragraph.Inlines.Add(new Run($"[{DateTime.Now:HH:mm:ss}] ")
        {
            Foreground = new SolidColorBrush(Color.FromRgb(139, 148, 158)),
        });
        paragraph.Inlines.Add(new Run(message ?? "") { Foreground = new SolidColorBrush(color) });
        LogBox.Document.Blocks.Add(paragraph);

        if (AutoScrollCheck.IsChecked == true)
        {
            LogBox.ScrollToEnd();
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths &&
            paths.FirstOrDefault(Directory.Exists) is { } folder)
        {
            FolderTextBox.Text = folder;
            await InspectFolderAsync(force: true);
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_busy)
        {
            var answer = MessageBox.Show("当前正在执行 Git 操作。退出会中断操作，确定退出吗？",
                "确认退出", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            _operationCts?.Cancel();
        }

        _inspectCts?.Cancel();
        _operationCts?.Cancel();
        SaveSettings();
    }

    private void SaveSettings()
    {
        if (_demoMode)
        {
            return;
        }

        _settings.LastFolder = _currentFolder;
        _settings.RemoteUrl = RemoteTextBox.Text.Trim();
        _settings.Branch = BranchTextBox.Text.Trim();
        _settings.CreateGitIgnore = GitignoreCheck.IsChecked == true;
        _settings.ForcePush = ForceCheck.IsChecked == true;
        _settings.OpenRepoAfterPush = OpenRepoCheck.IsChecked == true;
        _settings.WindowWidth = (int)Math.Round(RestoreBounds.Width > 0 ? RestoreBounds.Width : Width);
        _settings.WindowHeight = (int)Math.Round(RestoreBounds.Height > 0 ? RestoreBounds.Height : Height);
        _settings.Maximized = WindowState == WindowState.Maximized;
        SettingsStore.Save(_settings);
    }

    private void LoadDemoState()
    {
        _account = new AccountInfo
        {
            Id = 1234567,
            Login = "octocat",
            Name = "Octo Cat",
            Scopes = new List<string> { "repo" },
        };
        _token = "demo";
        ApplyAccountUi();

        _currentFolder = @"D:\Projects\railway-rescue";
        FolderTextBox.Text = _currentFolder;
        RemoteTextBox.Text = "https://github.com/octocat/railway-rescue.git";
        BranchTextBox.Text = "main";
        MessageTextBox.Text = "更新 救援系统报告与界面优化（2026-12-11 21:30）";

        _state = new RepoState
        {
            SelectedFolder = _currentFolder,
            Root = _currentFolder,
            IsRepo = true,
            Branch = "main",
            HasCommits = true,
            Remote = "https://github.com/octocat/railway-rescue.git",
            RemoteFullName = "octocat/railway-rescue",
            HasUpstream = true,
            Ahead = 2,
            Changes = new List<GitChange>
            {
                new() { StatusCode = " M", Path = "main.py", Size = 112_433 },
                new() { StatusCode = "??", Path = "技术特征朗读稿（完整版）.md", Size = 5_047 },
                new() { StatusCode = " M", Path = "assets/screenshot.png", Size = 384_512 },
                new() { StatusCode = " D", Path = "railway_rescue.log", IsDeleted = true },
                new() { StatusCode = " M", Path = "程序技术特征与运行方式.md", Size = 6_302 },
            },
        };
        UpdateStateUi();
        AppendLog("已登录 GitHub：@octocat", LogKind.Success);
        AppendLog("Git 仓库 · main · 5 项变更", LogKind.Info);
        AppendLog("目标仓库：octocat/railway-rescue · 分支 main", LogKind.Info);
        AppendLog("尚未开始推送。准备好后点击“提交并推送”。", LogKind.Normal);
        StatusText.Text = "就绪";
    }
}
