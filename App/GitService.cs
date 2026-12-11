using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace GitPushTool.App;

public sealed class GitResult
{
    public int ExitCode { get; }
    public string StdOut { get; }
    public string StdErr { get; }

    public GitResult(int exitCode, string stdOut, string stdErr)
    {
        ExitCode = exitCode;
        StdOut = stdOut;
        StdErr = stdErr;
    }

    public string Text => string.IsNullOrEmpty(StdErr) ? StdOut : StdOut + Environment.NewLine + StdErr;
}

public sealed class GitException : Exception
{
    public GitResult? Result { get; }

    public GitException(string message, GitResult? result = null, Exception? inner = null)
        : base(message, inner)
    {
        Result = result;
    }
}

public sealed class RemoteInfo
{
    public string Url { get; init; } = "";
    public string Owner { get; init; } = "";
    public string Repository { get; init; } = "";

    public string FullName => Owner + "/" + Repository;

    public static bool TryParse(string? input, out RemoteInfo info, out string error)
    {
        info = new RemoteInfo();
        error = "";

        var text = (input ?? "").Trim();
        if (text.Length == 0)
        {
            error = "请输入 GitHub 仓库地址，例如 owner/repo。";
            return false;
        }

        if (Regex.IsMatch(text, @"^[A-Za-z0-9._-]+/[A-Za-z0-9._-]+$"))
        {
            text = "https://github.com/" + text;
        }
        else if (Regex.IsMatch(text, @"^git@github\.com:", RegexOptions.IgnoreCase))
        {
            text = Regex.Replace(text, @"^git@github\.com:", "https://github.com/", RegexOptions.IgnoreCase);
        }
        else if (Regex.IsMatch(text, @"^ssh://git@github\.com/", RegexOptions.IgnoreCase))
        {
            text = Regex.Replace(text, @"^ssh://git@github\.com/", "https://github.com/", RegexOptions.IgnoreCase);
        }
        else if (Regex.IsMatch(text, @"^https?://(www\.)?github\.com/", RegexOptions.IgnoreCase))
        {
            text = Regex.Replace(text, @"^http://", "https://", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"^https://www\.github\.com/", "https://github.com/", RegexOptions.IgnoreCase);
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            error = "仓库地址格式不正确。可填写 owner/repo 或 https://github.com/owner/repo.git。";
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        {
            error = "目前仅支持 HTTPS 地址；SSH 地址会自动转换为 HTTPS。";
            return false;
        }

        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            error = "目前仅支持 github.com 上的仓库，避免令牌被发送到其他网站。";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "仓库地址中不能包含账号或令牌，认证会由本程序自动处理。";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            error = "仓库地址不能包含查询参数或锚点。";
            return false;
        }

        var trimmed = uri.AbsolutePath.Trim('/');
        var segments = trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 2)
        {
            error = "仓库地址应指向具体仓库，例如 https://github.com/owner/repo.git。";
            return false;
        }

        var owner = Uri.UnescapeDataString(segments[0]);
        var repository = Uri.UnescapeDataString(segments[1]);
        if (repository.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            repository = repository[..^4];
        }

        if (!Regex.IsMatch(owner, @"^[A-Za-z0-9._-]+$") ||
            !Regex.IsMatch(repository, @"^[A-Za-z0-9._-]+$") ||
            owner is "." or ".." ||
            repository is "." or "..")
        {
            error = "owner 或仓库名包含不支持的字符。";
            return false;
        }

        info = new RemoteInfo
        {
            Url = $"https://github.com/{owner}/{repository}.git",
            Owner = owner,
            Repository = repository,
        };
        return true;
    }

    public static RemoteInfo Parse(string input)
    {
        if (!TryParse(input, out var info, out var error))
        {
            throw new GitException(error);
        }
        return info;
    }
}

public sealed class GitService
{
    public const long WarnFileSize = 50L * 1024 * 1024;
    public const long GitHubMaxFileSize = 100L * 1024 * 1024;
    private const int MaxInspectChanges = 5000;

    private const string DefaultGitIgnore = """
        # Windows
        Thumbs.db
        Desktop.ini
        ehthumbs.db

        # macOS
        .DS_Store

        # IDE / editors
        .vscode/
        .idea/
        *.swp
        *~

        # Common caches / build output
        __pycache__/
        *.py[cod]
        node_modules/
        .venv/
        venv/
        build/
        dist/
        out/
        .env
        .env.local
        """;

    public static async Task<bool> IsGitAvailableAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await CaptureAsync(new[] { "--version" }, Environment.CurrentDirectory, null, cancellationToken, throwOnError: false, timeoutSeconds: 15);
            return result.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<RepoState> InspectAsync(string folder, CancellationToken cancellationToken)
    {
        var fullFolder = Path.GetFullPath(folder.Trim());
        if (!Directory.Exists(fullFolder))
        {
            throw new GitException("文件夹不存在：" + fullFolder);
        }

        var state = new RepoState
        {
            SelectedFolder = fullFolder,
            Root = fullFolder,
        };

        var rootResult = await CaptureAsync(
            new[] { "rev-parse", "--show-toplevel" },
            fullFolder,
            null,
            cancellationToken,
            throwOnError: false,
            timeoutSeconds: 30);

        if (rootResult.ExitCode != 0)
        {
            return state;
        }

        var root = rootResult.StdOut.Trim();
        if (string.IsNullOrWhiteSpace(root))
        {
            return state;
        }

        root = Path.GetFullPath(root);
        state.IsRepo = true;
        state.Root = root;

        var branchResult = await CaptureAsync(new[] { "branch", "--show-current" }, root, null, cancellationToken, false, 20);
        state.Branch = branchResult.StdOut.Trim();
        if (string.IsNullOrWhiteSpace(state.Branch))
        {
            var symbolic = await CaptureAsync(new[] { "symbolic-ref", "--short", "HEAD" }, root, null, cancellationToken, false, 20);
            state.Branch = symbolic.StdOut.Trim();
        }

        var head = await CaptureAsync(new[] { "rev-parse", "--verify", "--quiet", "HEAD" }, root, null, cancellationToken, false, 20);
        state.HasCommits = head.ExitCode == 0;

        var origin = await CaptureAsync(new[] { "remote", "get-url", "origin" }, root, null, cancellationToken, false, 20);
        state.Remote = origin.StdOut.Trim();
        if (string.IsNullOrWhiteSpace(state.Remote))
        {
            var remotes = await CaptureAsync(new[] { "remote" }, root, null, cancellationToken, false, 20);
            state.Remote = remotes.StdOut
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .FirstOrDefault() ?? "";
        }

        if (!string.IsNullOrWhiteSpace(state.Remote) && RemoteInfo.TryParse(state.Remote, out var remoteInfo, out _))
        {
            state.RemoteFullName = remoteInfo.FullName;
        }

        state.IdentityName = (await CaptureAsync(new[] { "config", "user.name" }, root, null, cancellationToken, false, 20)).StdOut.Trim();
        state.IdentityEmail = (await CaptureAsync(new[] { "config", "user.email" }, root, null, cancellationToken, false, 20)).StdOut.Trim();
        state.HasGitIgnore = File.Exists(Path.Combine(root, ".gitignore"));

        var status = await CaptureAsync(
            new[] { "status", "--porcelain=v1", "-z", "--untracked-files=all" },
            root,
            null,
            cancellationToken,
            false,
            60);

        var changes = ParseStatus(status.StdOut, root);
        if (changes.Count > MaxInspectChanges)
        {
            state.ScanTruncated = true;
            changes = changes.Take(MaxInspectChanges).ToList();
        }
        state.Changes = changes;
        state.LargeFiles = changes
            .Where(c => c.Size >= WarnFileSize)
            .Select(c => new LargeFile { Path = c.Path, Size = c.Size })
            .OrderByDescending(c => c.Size)
            .ToList();

        var aheadBehind = await CaptureAsync(
            new[] { "rev-list", "--left-right", "--count", "HEAD...@{upstream}" },
            root,
            null,
            cancellationToken,
            false,
            30);

        if (aheadBehind.ExitCode == 0)
        {
            var numbers = Regex.Matches(aheadBehind.StdOut, @"\d+").Select(m => int.Parse(m.Value)).ToArray();
            if (numbers.Length >= 2)
            {
                state.HasUpstream = true;
                state.Ahead = numbers[0];
                state.Behind = numbers[1];
            }
        }

        return state;
    }

    public static async Task<string> InitRepositoryAsync(
        string folder,
        string branch,
        bool createGitIgnore,
        Action<string>? log,
        CancellationToken cancellationToken)
    {
        var fullFolder = Path.GetFullPath(folder.Trim());
        Directory.CreateDirectory(fullFolder);

        var result = await CaptureAsync(new[] { "init", "-b", branch }, fullFolder, null, cancellationToken, false, 60);
        if (result.ExitCode != 0)
        {
            var fallback = await CaptureAsync(new[] { "init" }, fullFolder, null, cancellationToken, false, 60);
            if (fallback.ExitCode != 0)
            {
                throw new GitException("初始化 Git 仓库失败。" + Environment.NewLine + fallback.Text, fallback);
            }

            var symbolic = await CaptureAsync(
                new[] { "symbolic-ref", "HEAD", "refs/heads/" + branch },
                fullFolder,
                null,
                cancellationToken,
                false,
                20);
            if (symbolic.ExitCode != 0)
            {
                throw new GitException("设置初始分支失败。" + Environment.NewLine + symbolic.Text, symbolic);
            }
        }

        var ignorePath = Path.Combine(fullFolder, ".gitignore");
        if (createGitIgnore && !File.Exists(ignorePath))
        {
            await File.WriteAllTextAsync(ignorePath, DefaultGitIgnore + Environment.NewLine, new UTF8Encoding(false), cancellationToken);
            log?.Invoke("已生成基础 .gitignore（系统文件、IDE、常见缓存）。");
        }

        log?.Invoke("已初始化 Git 仓库，初始分支：" + branch);
        return fullFolder;
    }

    public static async Task SetRemoteAsync(
        string root,
        string remoteUrl,
        CancellationToken cancellationToken)
    {
        var existing = await CaptureAsync(new[] { "remote", "get-url", "origin" }, root, null, cancellationToken, false, 20);
        if (existing.ExitCode == 0)
        {
            if (!string.Equals(existing.StdOut.Trim(), remoteUrl, StringComparison.OrdinalIgnoreCase))
            {
                await CaptureCheckedAsync(new[] { "remote", "set-url", "origin", remoteUrl }, root, null, cancellationToken, 30);
            }
            return;
        }

        await CaptureCheckedAsync(new[] { "remote", "add", "origin", remoteUrl }, root, null, cancellationToken, 30);
    }

    public static async Task EnsureIdentityAsync(
        string root,
        AccountInfo? account,
        Action<string>? log,
        CancellationToken cancellationToken)
    {
        var name = (await CaptureAsync(new[] { "config", "user.name" }, root, null, cancellationToken, false, 20)).StdOut.Trim();
        var email = (await CaptureAsync(new[] { "config", "user.email" }, root, null, cancellationToken, false, 20)).StdOut.Trim();

        if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(email))
        {
            return;
        }

        if (account is null || string.IsNullOrWhiteSpace(account.Login))
        {
            throw new GitException("当前仓库没有设置 Git 提交身份。请先登录 GitHub，或在命令行配置 user.name 和 user.email。");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            name = account.DisplayName;
            await CaptureCheckedAsync(new[] { "config", "--local", "user.name", name }, root, null, cancellationToken, 20);
        }
        if (string.IsNullOrWhiteSpace(email))
        {
            email = account.Id > 0
                ? $"{account.Id}+{account.Login}@users.noreply.github.com"
                : $"{account.Login}@users.noreply.github.com";
            await CaptureCheckedAsync(new[] { "config", "--local", "user.email", email }, root, null, cancellationToken, 20);
        }

        log?.Invoke($"已为当前仓库设置提交身份：{name} <{email}>");
    }

    public static async Task ValidateBranchNameAsync(string branch, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(branch))
        {
            throw new GitException("请填写要推送的分支名。");
        }

        var check = await CaptureAsync(
            new[] { "check-ref-format", "--branch", branch },
            Environment.CurrentDirectory,
            null,
            cancellationToken,
            false,
            20);
        if (check.ExitCode != 0)
        {
            throw new GitException("分支名不合法：" + branch + "。可填写 main、dev 或 feature/xxx。");
        }
    }

    public static async Task CheckoutBranchAsync(
        string root,
        string branch,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(branch))
        {
            throw new GitException("请填写要推送的分支名。");
        }

        var check = await CaptureAsync(new[] { "check-ref-format", "--branch", branch }, root, null, cancellationToken, false, 20);
        if (check.ExitCode != 0)
        {
            throw new GitException("分支名不合法：" + branch);
        }

        var current = (await CaptureAsync(new[] { "branch", "--show-current" }, root, null, cancellationToken, false, 20)).StdOut.Trim();
        if (string.Equals(current, branch, StringComparison.Ordinal))
        {
            return;
        }

        var exists = await CaptureAsync(
            new[] { "show-ref", "--verify", "--quiet", "refs/heads/" + branch },
            root,
            null,
            cancellationToken,
            false,
            20);

        if (exists.ExitCode == 0)
        {
            await CaptureCheckedAsync(new[] { "checkout", branch }, root, null, cancellationToken, 60);
        }
        else
        {
            await CaptureCheckedAsync(new[] { "checkout", "-b", branch }, root, null, cancellationToken, 60);
        }
    }

    public static async Task StageAllAsync(string root, CancellationToken cancellationToken)
    {
        await CaptureCheckedAsync(new[] { "add", "-A" }, root, null, cancellationToken, 180);
    }

    public static async Task<bool> HasStagedChangesAsync(string root, CancellationToken cancellationToken)
    {
        var result = await CaptureAsync(
            new[] { "diff", "--cached", "--quiet", "--exit-code" },
            root,
            null,
            cancellationToken,
            false,
            60);

        return result.ExitCode switch
        {
            0 => false,
            1 => true,
            _ => throw new GitException("检查暂存区失败。" + Environment.NewLine + result.Text, result),
        };
    }

    public static async Task<(bool Committed, string Hash)> CommitAsync(
        string root,
        string message,
        CancellationToken cancellationToken)
    {
        var commit = await CaptureAsync(new[] { "commit", "-m", message }, root, null, cancellationToken, false, 120);
        if (commit.ExitCode != 0)
        {
            var text = commit.Text;
            if (text.Contains("nothing to commit", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "");
            }
            throw new GitException("提交失败。" + Environment.NewLine + text, commit);
        }

        var hash = (await CaptureAsync(new[] { "rev-parse", "--short", "HEAD" }, root, null, cancellationToken, false, 20)).StdOut.Trim();
        return (true, hash);
    }

    public static async Task<bool> HasCommitsAsync(string root, CancellationToken cancellationToken)
    {
        var result = await CaptureAsync(
            new[] { "rev-parse", "--verify", "--quiet", "HEAD" },
            root,
            null,
            cancellationToken,
            false,
            20);
        return result.ExitCode == 0;
    }

    public static async Task PushAsync(
        string root,
        string branch,
        string remoteUrl,
        string? token,
        bool force,
        Action<string>? log,
        CancellationToken cancellationToken)
    {
        var args = new List<string>();
        if (force)
        {
            args.Add("push");
            args.Add("--force-with-lease");
            args.Add("-u");
            args.Add("origin");
            args.Add(branch);
        }
        else
        {
            args.Add("push");
            args.Add("-u");
            args.Add("origin");
            args.Add(branch);
        }

        // Never send a GitHub token to a non-GitHub remote.
        var useToken = RemoteInfo.TryParse(remoteUrl, out _, out _) ? token : null;

        log?.Invoke("git " + string.Join(" ", args));
        await RunCheckedAsync(args, root, useToken, log, cancellationToken, 0);
    }

    public static async Task<List<LargeFile>> FindLargeFilesAsync(
        string root,
        long threshold,
        CancellationToken cancellationToken)
    {
        var status = await CaptureAsync(
            new[] { "status", "--porcelain=v1", "-z", "--untracked-files=all" },
            root,
            null,
            cancellationToken,
            false,
            90);

        var changes = ParseStatus(status.StdOut, root);
        return changes
            .Where(c => c.Size >= threshold)
            .Select(c => new LargeFile { Path = c.Path, Size = c.Size })
            .OrderByDescending(c => c.Size)
            .ToList();
    }

    public static string FriendlyError(string output)
    {
        var text = output.ToLowerInvariant();
        if (text.Contains("authentication failed") ||
            text.Contains("bad credentials") ||
            text.Contains("could not read username") ||
            text.Contains("terminal prompts disabled") ||
            text.Contains("http 401"))
        {
            return "GitHub 认证失败。请重新登录，并确认访问令牌有读写仓库内容的权限。";
        }
        if (text.Contains("repository not found") || text.Contains("http 404"))
        {
            return "远程仓库不存在，或当前账号没有访问权限。请检查仓库地址，必要时先新建仓库。";
        }
        if (text.Contains("non-fast-forward") || text.Contains("fetch first") || text.Contains("rejected"))
        {
            return "远程分支包含本地没有的提交，推送被拒绝。请先拉取并合并，或在确认不会覆盖他人工作后使用“强制推送”。";
        }
        if (text.Contains("protected branch") || text.Contains("pre-receive hook declined") || text.Contains("gh006"))
        {
            return "目标分支受保护，当前账号不能直接推送。请改用新分支并通过 Pull Request 合并。";
        }
        if (text.Contains("gh013") || text.Contains("push protection"))
        {
            return "GitHub 推送保护拦截了本次推送，可能包含密钥或敏感信息。请检查被拦截的文件。";
        }
        if (text.Contains("exceeds github's file size limit") || text.Contains("file is") && text.Contains("larger than"))
        {
            return "仓库中有超过 GitHub 100 MB 限制的文件，需要移出仓库或改用 Git LFS。";
        }
        if (text.Contains("http 403"))
        {
            return "GitHub 拒绝了推送（403）。请确认令牌权限，以及组织是否要求 SAML SSO 授权。";
        }
        if (text.Contains("rpc failed") || text.Contains("http 413"))
        {
            return "推送数据量过大或网络中断。可尝试增大 Git 的 http.postBuffer，或分批提交。";
        }
        if (text.Contains("could not resolve host") || text.Contains("failed to connect") || text.Contains("timed out"))
        {
            return "无法连接 GitHub。请检查网络、代理或防火墙设置。";
        }
        if (text.Contains("index.lock"))
        {
            return "Git 索引被其他程序占用，请关闭其他 Git 工具后重试。";
        }

        var tail = output
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .TakeLast(4)
            .ToArray();
        return tail.Length > 0 ? string.Join(Environment.NewLine, tail) : "推送失败，请查看日志。";
    }

    public static List<GitChange> ParseStatus(string text, string root)
    {
        var result = new List<GitChange>();
        if (string.IsNullOrEmpty(text))
        {
            return result;
        }

        var parts = text.Split('\0');
        for (var i = 0; i < parts.Length; i++)
        {
            var entry = parts[i];
            if (entry.Length < 4)
            {
                continue;
            }

            var code = entry[..2];
            var path = entry[3..];
            string? original = null;

            if ((code[0] is 'R' or 'C' || code[1] is 'R' or 'C') && i + 1 < parts.Length)
            {
                original = parts[++i];
            }

            var fullPath = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
            long size = 0;
            var deleted = code.Contains('D');
            if (!deleted)
            {
                try
                {
                    var info = new FileInfo(fullPath);
                    if (info.Exists)
                    {
                        size = info.Length;
                    }
                }
                catch
                {
                    size = 0;
                }
            }

            result.Add(new GitChange
            {
                StatusCode = code,
                Path = path,
                OriginalPath = original,
                Size = size,
                IsDeleted = deleted,
            });
        }

        return result;
    }

    private static async Task<GitResult> RunCheckedAsync(
        IReadOnlyList<string> args,
        string workDirectory,
        string? token,
        Action<string>? log,
        CancellationToken cancellationToken,
        int timeoutSeconds)
    {
        var result = await RunAsync(args, workDirectory, token, log, cancellationToken, throwOnError: false, timeoutSeconds);
        if (result.ExitCode != 0)
        {
            throw new GitException("Git 命令执行失败。" + Environment.NewLine + result.Text, result);
        }
        return result;
    }

    private static async Task<GitResult> CaptureCheckedAsync(
        IReadOnlyList<string> args,
        string workDirectory,
        string? token,
        CancellationToken cancellationToken,
        int timeoutSeconds)
    {
        var result = await CaptureAsync(args, workDirectory, token, cancellationToken, throwOnError: false, timeoutSeconds);
        if (result.ExitCode != 0)
        {
            throw new GitException("Git 命令执行失败。" + Environment.NewLine + result.Text, result);
        }
        return result;
    }

    public static async Task<GitResult> RunAsync(
        IReadOnlyList<string> args,
        string workDirectory,
        string? token,
        Action<string>? onLine,
        CancellationToken cancellationToken,
        bool throwOnError = true,
        int timeoutSeconds = 0)
    {
        using var process = StartProcess(args, workDirectory, token, out var startError);
        if (process is null)
        {
            throw new GitException(startError);
        }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var gate = new object();

        async Task Pump(StreamReader reader, StringBuilder target)
        {
            while (true)
            {
                var line = await reader.ReadLineAsync();
                if (line is null)
                {
                    break;
                }
                lock (gate)
                {
                    target.AppendLine(line);
                    if (target.Length > 300_000)
                    {
                        target.Remove(0, 100_000);
                    }
                }
                if (onLine is not null)
                {
                    try
                    {
                        onLine(Formatting.Redact(line));
                    }
                    catch
                    {
                        // Logging must never break a Git operation.
                    }
                }
            }
        }

        var stdoutTask = Pump(process.StandardOutput, stdout);
        var stderrTask = Pump(process.StandardError, stderr);

        var timedOut = false;
        try
        {
            if (timeoutSeconds > 0)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    timedOut = true;
                    Kill(process);
                }
            }
            else
            {
                await process.WaitForExitAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await DrainAsync(process, stdoutTask, stderrTask);
            throw;
        }

        await DrainAsync(process, stdoutTask, stderrTask);

        if (timedOut)
        {
            throw new GitException($"Git 命令执行超时（{timeoutSeconds} 秒）。");
        }

        var outText = stdout.ToString();
        var errText = stderr.ToString();
        var result = new GitResult(process.ExitCode, outText, errText);
        if (throwOnError && result.ExitCode != 0)
        {
            throw new GitException("Git 命令执行失败。" + Environment.NewLine + result.Text, result);
        }
        return result;
    }

    public static async Task<GitResult> CaptureAsync(
        IReadOnlyList<string> args,
        string workDirectory,
        string? token,
        CancellationToken cancellationToken,
        bool throwOnError = true,
        int timeoutSeconds = 0)
    {
        using var process = StartProcess(args, workDirectory, token, out var startError);
        if (process is null)
        {
            throw new GitException(startError);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        var timedOut = false;

        try
        {
            if (timeoutSeconds > 0)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    timedOut = true;
                    Kill(process);
                }
            }
            else
            {
                await process.WaitForExitAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }

        string outText;
        string errText;
        try
        {
            outText = await stdoutTask.WaitAsync(TimeSpan.FromSeconds(5));
            errText = await stderrTask.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch
        {
            outText = "";
            errText = "";
        }

        if (timedOut)
        {
            throw new GitException($"Git 命令执行超时（{timeoutSeconds} 秒）。");
        }

        var result = new GitResult(process.ExitCode, outText, errText);
        if (throwOnError && result.ExitCode != 0)
        {
            throw new GitException("Git 命令执行失败。" + Environment.NewLine + result.Text, result);
        }
        return result;
    }

    private static Process? StartProcess(
        IReadOnlyList<string> args,
        string workDirectory,
        string? token,
        out string error)
    {
        error = "";
        var info = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = workDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        info.ArgumentList.Add("-c");
        info.ArgumentList.Add("core.quotepath=false");
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["GCM_INTERACTIVE"] = "never";

        if (!string.IsNullOrWhiteSpace(token))
        {
            var count = 0;
            if (info.Environment.TryGetValue("GIT_CONFIG_COUNT", out var countText))
            {
                int.TryParse(countText, out count);
            }
            if (count < 0)
            {
                count = 0;
            }

            var credential = Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + token));
            info.Environment["GIT_CONFIG_COUNT"] = (count + 1).ToString();
            info.Environment[$"GIT_CONFIG_KEY_{count}"] = "http.https://github.com/.extraheader";
            info.Environment[$"GIT_CONFIG_VALUE_{count}"] = "Authorization: Basic " + credential;
        }

        var process = new Process { StartInfo = info };
        try
        {
            if (!process.Start())
            {
                process.Dispose();
                error = "无法启动 Git 进程。";
                return null;
            }
            return process;
        }
        catch (Win32Exception ex)
        {
            process.Dispose();
            error = "未找到 Git。请先安装 Git for Windows，并确认 git.exe 已加入 PATH。" +
                    Environment.NewLine + ex.Message;
            return null;
        }
        catch (Exception ex)
        {
            process.Dispose();
            error = "启动 Git 失败：" + ex.Message;
            return null;
        }
    }

    private static async Task DrainAsync(Process process, Task stdoutTask, Task stderrTask)
    {
        try
        {
            await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch
        {
            // Streams can be closed abruptly when the process is killed.
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // The process may already be gone.
        }
    }
}
