using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GitPushTool.App;

public sealed class GitHubException : Exception
{
    public int? StatusCode { get; }
    public string? ApiMessage { get; }
    public string? DocumentationUrl { get; }

    public GitHubException(string message, int? statusCode = null, string? apiMessage = null, string? documentationUrl = null)
        : base(message)
    {
        StatusCode = statusCode;
        ApiMessage = apiMessage;
        DocumentationUrl = documentationUrl;
    }
}

/// <summary>Small, dependency-free GitHub REST client used by the login and repository pickers.</summary>
public sealed class GitHubClient
{
    private const string ApiBase = "https://api.github.com/";
    private const string UserAgent = "GitPushTool/1.0";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return client;
    }

    public async Task<AccountInfo> GetUserAsync(string token, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Get, "user", token);
        using var response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        var account = new AccountInfo
        {
            Id = GetLong(root, "id"),
            Login = GetString(root, "login"),
            Name = GetString(root, "name"),
            AvatarUrl = GetString(root, "avatar_url"),
            HtmlUrl = GetString(root, "html_url"),
            Scopes = ReadScopes(response),
        };

        if (string.IsNullOrWhiteSpace(account.Login))
        {
            throw new GitHubException("GitHub 返回的账号信息不完整，请稍后重试。");
        }
        return account;
    }

    public async Task<List<RepoInfo>> GetRepositoriesAsync(string token, CancellationToken cancellationToken)
    {
        var result = new List<RepoInfo>();
        for (var page = 1; page <= 5; page++)
        {
            var url = $"user/repos?per_page=100&page={page}&sort=updated&affiliation=owner,collaborator,organization_member";
            using var request = NewRequest(HttpMethod.Get, url, token);
            using var response = await SendAsync(request, cancellationToken);
            await EnsureSuccessAsync(response, cancellationToken);

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                break;
            }

            var count = 0;
            foreach (var item in document.RootElement.EnumerateArray())
            {
                count++;
                result.Add(ParseRepository(item));
            }

            if (count < 100)
            {
                break;
            }
        }

        return result
            .OrderByDescending(r => r.UpdatedAt ?? DateTimeOffset.MinValue)
            .ToList();
    }

    public async Task<RepoInfo> CreateRepositoryAsync(
        string token,
        string name,
        string description,
        bool isPrivate,
        CancellationToken cancellationToken)
    {
        var payload = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["description"] = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            ["private"] = isPrivate,
            ["auto_init"] = false,
            ["has_issues"] = true,
            ["has_wiki"] = false,
        };

        using var request = NewRequest(HttpMethod.Post, "user/repos", token);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return ParseRepository(document.RootElement);
    }

    public async Task<RepoInfo?> GetRepositoryAsync(string token, string fullName, CancellationToken cancellationToken)
    {
        using var request = NewRequest(HttpMethod.Get, "repos/" + fullName, token);
        using var response = await SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        await EnsureSuccessAsync(response, cancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return ParseRepository(document.RootElement);
    }

    public async Task<DeviceCodeInfo> StartDeviceFlowAsync(
        string clientId,
        string scope,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/device/code")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["scope"] = scope,
            }),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.UserAgent.ParseAdd(UserAgent);

        using var response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;

        var error = GetString(root, "error");
        if (!string.IsNullOrWhiteSpace(error))
        {
            throw DeviceFlowError(error, GetString(root, "error_description"));
        }

        var info = new DeviceCodeInfo
        {
            DeviceCode = GetString(root, "device_code"),
            UserCode = GetString(root, "user_code"),
            VerificationUri = GetString(root, "verification_uri"),
            ExpiresIn = (int)Math.Max(60, GetLong(root, "expires_in")),
            Interval = (int)Math.Max(5, GetLong(root, "interval")),
        };
        if (string.IsNullOrWhiteSpace(info.VerificationUri))
        {
            info.VerificationUri = "https://github.com/login/device";
        }
        if (string.IsNullOrWhiteSpace(info.DeviceCode) || string.IsNullOrWhiteSpace(info.UserCode))
        {
            throw new GitHubException("GitHub 没有返回有效的设备授权码，请检查 OAuth App 是否启用了 Device Flow。");
        }
        return info;
    }

    /// <summary>Polls GitHub until the user approves (or rejects) the device authorization.</summary>
    public async Task<string> PollDeviceTokenAsync(
        DeviceCodeInfo info,
        string clientId,
        Action<string>? status,
        CancellationToken cancellationToken)
    {
        var interval = Math.Max(5, info.Interval);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, info.ExpiresIn));

        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken);
            status?.Invoke("正在等待浏览器授权…");

            using var request = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/oauth/access_token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = clientId,
                    ["device_code"] = info.DeviceCode,
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                }),
            };
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.UserAgent.ParseAdd(UserAgent);

            using var response = await SendAsync(request, cancellationToken);
            await EnsureSuccessAsync(response, cancellationToken);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = document.RootElement;

            var accessToken = GetString(root, "access_token");
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                return accessToken;
            }

            var error = GetString(root, "error");
            switch (error)
            {
                case "authorization_pending":
                    continue;
                case "slow_down":
                    interval += 5;
                    continue;
                case "expired_token":
                    throw new GitHubException("授权码已过期，请重新开始浏览器授权。");
                case "access_denied":
                    throw new GitHubException("你取消了 GitHub 授权。");
                case "device_flow_disabled":
                    throw new GitHubException("该 OAuth App 没有启用 Device Flow，请在 GitHub 的 OAuth App 设置中开启。");
                case "incorrect_client_credentials":
                    throw new GitHubException("Client ID 无效，请检查 OAuth App 的 Client ID。");
                default:
                    throw DeviceFlowError(error, GetString(root, "error_description"));
            }
        }

        throw new GitHubException("授权等待超时，请重新开始浏览器授权。");
    }

    private static GitHubException DeviceFlowError(string error, string description)
    {
        var text = string.IsNullOrWhiteSpace(description) ? error : description;
        return error switch
        {
            "unauthorized_client" => new GitHubException("该 OAuth App 不允许使用设备授权，请检查设置。"),
            "unsupported_grant_type" => new GitHubException("GitHub 不接受该授权方式，请检查 OAuth App 设置。"),
            _ => new GitHubException("GitHub 授权失败：" + text),
        };
    }

    private static HttpRequestMessage NewRequest(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, new Uri(new Uri(ApiBase), url));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GitHubException("连接 GitHub 超时，请检查网络后重试。");
        }
        catch (HttpRequestException ex)
        {
            throw new GitHubException(
                "无法连接 GitHub。请检查网络、代理或防火墙设置。" +
                (string.IsNullOrWhiteSpace(ex.Message) ? "" : "\r\n" + ex.Message));
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var (apiMessage, documentationUrl) = ParseApiError(body);
        var status = (int)response.StatusCode;

        var message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "GitHub 登录已失效，请重新登录。",
            HttpStatusCode.Forbidden when response.Headers.TryGetValues("x-ratelimit-remaining", out var values)
                                             && values.FirstOrDefault() == "0" =>
                "GitHub API 请求次数已达上限，请稍后再试。",
            HttpStatusCode.Forbidden => "当前账号没有执行此操作的权限，或组织要求 SAML SSO 授权。",
            HttpStatusCode.NotFound => "仓库不存在，或当前账号没有访问权限。",
            HttpStatusCode.UnprocessableEntity => "GitHub 拒绝了请求：" + (apiMessage ?? "参数不正确。"),
            HttpStatusCode.TooManyRequests => "请求过于频繁，请稍后再试。",
            _ => $"GitHub 请求失败（HTTP {status}）" + (string.IsNullOrWhiteSpace(apiMessage) ? "。" : "：" + apiMessage),
        };

        throw new GitHubException(message, status, apiMessage, documentationUrl);
    }

    private static (string? Message, string? DocumentationUrl) ParseApiError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var message = GetString(root, "message");
            var docs = GetString(root, "documentation_url");
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
            {
                var details = new List<string>();
                foreach (var error in errors.EnumerateArray())
                {
                    var detail = GetString(error, "message");
                    if (string.IsNullOrWhiteSpace(detail))
                    {
                        detail = GetString(error, "code");
                    }
                    if (!string.IsNullOrWhiteSpace(detail))
                    {
                        details.Add(detail);
                    }
                }
                if (details.Count > 0)
                {
                    message = string.IsNullOrWhiteSpace(message)
                        ? string.Join("；", details)
                        : message + "：" + string.Join("；", details);
                }
            }
            return (message, docs);
        }
        catch
        {
            return (null, null);
        }
    }

    private static RepoInfo ParseRepository(JsonElement item)
    {
        var canPush = true;
        if (item.TryGetProperty("permissions", out var permissions) &&
            permissions.ValueKind == JsonValueKind.Object &&
            permissions.TryGetProperty("push", out var push) &&
            push.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            canPush = push.GetBoolean();
        }

        DateTimeOffset? updated = null;
        var updatedText = GetString(item, "updated_at");
        if (DateTimeOffset.TryParse(updatedText, out var parsed))
        {
            updated = parsed;
        }

        return new RepoInfo
        {
            Name = GetString(item, "name"),
            FullName = GetString(item, "full_name"),
            Description = GetString(item, "description"),
            HtmlUrl = GetString(item, "html_url"),
            CloneUrl = GetString(item, "clone_url"),
            DefaultBranch = string.IsNullOrWhiteSpace(GetString(item, "default_branch"))
                ? "main"
                : GetString(item, "default_branch"),
            IsPrivate = item.TryGetProperty("private", out var isPrivate) && isPrivate.ValueKind == JsonValueKind.True,
            CanPush = canPush,
            UpdatedAt = updated,
        };
    }

    private static List<string> ReadScopes(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("x-oauth-scopes", out var values))
        {
            return new List<string>();
        }

        return values
            .SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string GetString(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() ?? "";
        }
        return "";
    }

    private static long GetLong(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt64(out var number))
        {
            return number;
        }
        return 0;
    }
}
