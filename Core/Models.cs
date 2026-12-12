using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GitPushTool.App;

public sealed class AccountInfo
{
    public long Id { get; set; }
    public string Login { get; set; } = "";
    public string Name { get; set; } = "";
    public string AvatarUrl { get; set; } = "";
    public string HtmlUrl { get; set; } = "";
    public List<string> Scopes { get; set; } = new();

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Login : Name;

    public string Initial
    {
        get
        {
            var source = string.IsNullOrWhiteSpace(DisplayName) ? "?" : DisplayName.Trim();
            return source[..1].ToUpperInvariant();
        }
    }

    /// <summary>Null means unknown (fine-grained tokens often do not expose scopes).</summary>
    public bool? HasRepoScope
    {
        get
        {
            if (Scopes.Count == 0)
            {
                return null;
            }
            return Scopes.Any(s => string.Equals(s, "repo", StringComparison.OrdinalIgnoreCase));
        }
    }
}

public sealed class AuthSession
{
    public AccountInfo Account { get; set; } = new();
    public string Token { get; set; } = "";
}

public static class AuthStore
{
    private sealed class AuthFile
    {
        public int Version { get; set; } = 1;
        public long Id { get; set; }
        public string Login { get; set; } = "";
        public string Name { get; set; } = "";
        public string AvatarUrl { get; set; } = "";
        public string HtmlUrl { get; set; } = "";
        public List<string> Scopes { get; set; } = new();
        public string ProtectedToken { get; set; } = "";
        public string SavedAt { get; set; } = "";
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static AuthSession? Load()
    {
        try
        {
            if (!File.Exists(SettingsStore.AuthPath))
            {
                return null;
            }

            var json = File.ReadAllText(SettingsStore.AuthPath, Encoding.UTF8);
            var file = JsonSerializer.Deserialize<AuthFile>(json, JsonOptions);
            if (file is null || string.IsNullOrWhiteSpace(file.ProtectedToken))
            {
                return null;
            }

            var token = SecureStore.Unprotect(file.ProtectedToken);
            if (string.IsNullOrWhiteSpace(token))
            {
                return null;
            }

            return new AuthSession
            {
                Token = token,
                Account = new AccountInfo
                {
                    Id = file.Id,
                    Login = file.Login,
                    Name = file.Name,
                    AvatarUrl = file.AvatarUrl,
                    HtmlUrl = file.HtmlUrl,
                    Scopes = file.Scopes ?? new List<string>(),
                },
            };
        }
        catch
        {
            return null;
        }
    }

    public static bool Save(AccountInfo account, string token)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.AppDirectory);
            var file = new AuthFile
            {
                Id = account.Id,
                Login = account.Login,
                Name = account.Name,
                AvatarUrl = account.AvatarUrl,
                HtmlUrl = account.HtmlUrl,
                Scopes = account.Scopes,
                ProtectedToken = SecureStore.Protect(token),
                SavedAt = DateTimeOffset.Now.ToString("O"),
            };

            var json = JsonSerializer.Serialize(file, JsonOptions);
            var temp = SettingsStore.AuthPath + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, SettingsStore.AuthPath, overwrite: true);
            try
            {
                File.SetAttributes(SettingsStore.AuthPath, FileAttributes.Hidden);
            }
            catch
            {
                // Hidden is cosmetic; encryption is what protects the token.
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void Clear()
    {
        try
        {
            if (File.Exists(SettingsStore.AuthPath))
            {
                File.Delete(SettingsStore.AuthPath);
            }
        }
        catch
        {
            // Ignore: signing out in memory is still effective for this session.
        }
    }
}

public sealed class GitChange
{
    public string StatusCode { get; set; } = "";
    public string Path { get; set; } = "";
    public string? OriginalPath { get; set; }
    public long Size { get; set; }
    public bool IsDeleted { get; set; }

    public string StatusText
    {
        get
        {
            if (StatusCode == "??")
            {
                return "未跟踪";
            }
            if (StatusCode.Contains('U') || StatusCode is "AA" or "DD")
            {
                return "冲突";
            }

            var code = StatusCode.Length >= 2 ? StatusCode[0] : ' ';
            if (code == ' ')
            {
                code = StatusCode.Length >= 2 ? StatusCode[1] : ' ';
            }

            return code switch
            {
                'M' => "修改",
                'A' => "新增",
                'D' => "删除",
                'R' => "重命名",
                'C' => "复制",
                'T' => "类型变更",
                _ => "变更",
            };
        }
    }

    public string DisplayPath => string.IsNullOrWhiteSpace(OriginalPath)
        ? Path
        : $"{OriginalPath}  →  {Path}";
}

public sealed class LargeFile
{
    public string Path { get; set; } = "";
    public long Size { get; set; }
}

public sealed class RepoState
{
    public string SelectedFolder { get; set; } = "";
    public bool IsRepo { get; set; }
    public string Root { get; set; } = "";
    public string Branch { get; set; } = "";
    public bool HasCommits { get; set; }
    public string Remote { get; set; } = "";
    public string RemoteFullName { get; set; } = "";
    public string IdentityName { get; set; } = "";
    public string IdentityEmail { get; set; } = "";
    public bool HasGitIgnore { get; set; }
    public bool HasUpstream { get; set; }
    public int Ahead { get; set; }
    public int Behind { get; set; }
    public bool ScanTruncated { get; set; }
    public List<GitChange> Changes { get; set; } = new();
    public List<LargeFile> LargeFiles { get; set; } = new();

    public long TotalChangeBytes => Changes.Sum(c => c.Size);
    public int ChangeCount => Changes.Count;

    public string ShortStatus
    {
        get
        {
            if (!IsRepo)
            {
                return "尚未初始化 Git 仓库";
            }
            if (!HasCommits)
            {
                return $"空仓库 · 分支 {Branch}";
            }
            var sync = HasUpstream ? $"领先 {Ahead} / 落后 {Behind}" : "尚未关联远程分支";
            return $"{Branch} · {ChangeCount} 项变更 · {sync}";
        }
    }
}

public sealed class RepoInfo
{
    public string Name { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Description { get; set; } = "";
    public string HtmlUrl { get; set; } = "";
    public string CloneUrl { get; set; } = "";
    public string DefaultBranch { get; set; } = "main";
    public bool IsPrivate { get; set; }
    public bool CanPush { get; set; } = true;
    public DateTimeOffset? UpdatedAt { get; set; }

    public string VisibilityText => IsPrivate ? "私有" : "公开";
    public string UpdatedText => UpdatedAt is null
        ? ""
        : UpdatedAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
}

public sealed class DeviceCodeInfo
{
    public string DeviceCode { get; set; } = "";
    public string UserCode { get; set; } = "";
    public string VerificationUri { get; set; } = "https://github.com/login/device";
    public int ExpiresIn { get; set; } = 900;
    public int Interval { get; set; } = 5;
}
