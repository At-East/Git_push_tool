using System.Text;
using GitPushTool.App;

namespace GitPushTool;

internal static class SelfTest
{
    public static (bool Ok, string Log) Run()
    {
        var log = new StringBuilder();
        var failures = 0;

        void Write(string text)
        {
            log.AppendLine(text);
        }

        async Task Test(string name, Func<Task> action)
        {
            try
            {
                await action();
                Write("[通过] " + name);
            }
            catch (Exception ex)
            {
                failures++;
                Write("[失败] " + name + " -> " + ex.Message);
            }
        }

        Write("Git 推送助手自检");
        Write("时间：" + DateTime.Now.ToString("O"));
        Write("");

        var temp = Path.Combine(Path.GetTempPath(), "GitPushTool-SelfTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var gitFound = false;
            Test("查找 Git", async () =>
            {
                gitFound = await GitService.IsGitAvailableAsync(CancellationToken.None);
                if (!gitFound)
                {
                    throw new InvalidOperationException("PATH 中找不到 git.exe");
                }
            }).GetAwaiter().GetResult();

            Test("仓库地址规范化", () =>
            {
                if (!RemoteInfo.TryParse("owner/repo", out var a, out _ ) || a.Url != "https://github.com/owner/repo.git")
                {
                    throw new InvalidOperationException("owner/repo 解析失败");
                }
                if (!RemoteInfo.TryParse("git@github.com:owner/repo.git", out var b, out _) || b.Url != "https://github.com/owner/repo.git")
                {
                    throw new InvalidOperationException("SSH 地址转换失败");
                }
                if (RemoteInfo.TryParse("https://gitlab.com/owner/repo", out _, out _))
                {
                    throw new InvalidOperationException("非 GitHub 地址不应通过");
                }
                if (RemoteInfo.TryParse("https://user:token@github.com/owner/repo", out _, out _))
                {
                    throw new InvalidOperationException("包含凭据的地址不应通过");
                }
                return Task.CompletedTask;
            }).GetAwaiter().GetResult();

            Test("Windows DPAPI 加密往返", () =>
            {
                var secret = "ghp_" + Guid.NewGuid().ToString("N");
                var encrypted = SecureStore.Protect(secret);
                var decrypted = SecureStore.Unprotect(encrypted);
                if (encrypted.Contains(secret, StringComparison.Ordinal) || decrypted != secret)
                {
                    throw new InvalidOperationException("DPAPI 往返不一致");
                }
                return Task.CompletedTask;
            }).GetAwaiter().GetResult();

            if (!gitFound)
            {
                throw new InvalidOperationException("Git 不可用，跳过仓库测试。");
            }

            Test("本地 Git 提交与推送（端到端）", async () =>
            {
                var remote = Path.Combine(temp, "remote.git");
                var repo = Path.Combine(temp, "repo");
                Directory.CreateDirectory(repo);

                var initBare = await GitService.CaptureAsync(
                    new[] { "init", "--bare", remote }, temp, null, CancellationToken.None, false, 30);
                if (initBare.ExitCode != 0)
                {
                    throw new InvalidOperationException("创建裸仓库失败：" + initBare.Text);
                }

                await File.WriteAllTextAsync(Path.Combine(repo, "hello.txt"), "hello git push tool\n");
                await GitService.InitRepositoryAsync(repo, "main", true, null, CancellationToken.None);
                await GitService.SetRemoteAsync(repo, remote, CancellationToken.None);
                await GitService.EnsureIdentityAsync(
                    repo,
                    new AccountInfo { Id = 1, Login = "tester", Name = "Tester" },
                    null,
                    CancellationToken.None);

                await GitService.StageAllAsync(repo, CancellationToken.None);
                if (!await GitService.HasStagedChangesAsync(repo, CancellationToken.None))
                {
                    throw new InvalidOperationException("暂存后未检测到变更");
                }

                var (committed, hash) = await GitService.CommitAsync(repo, "自检提交", CancellationToken.None);
                if (!committed || string.IsNullOrWhiteSpace(hash))
                {
                    throw new InvalidOperationException("提交失败");
                }

                await GitService.PushAsync(repo, "main", remote, null, false, null, CancellationToken.None);

                var remoteLog = await GitService.CaptureAsync(
                    new[] { "--git-dir", remote, "log", "main", "--oneline" },
                    temp,
                    null,
                    CancellationToken.None,
                    false,
                    30);
                if (remoteLog.ExitCode != 0 || !remoteLog.StdOut.Contains("自检提交", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("裸仓库中未找到提交：" + remoteLog.Text);
                }

                var state = await GitService.InspectAsync(repo, CancellationToken.None);
                if (!state.IsRepo || state.Branch != "main" || state.Changes.Count != 0 || !state.HasCommits)
                {
                    throw new InvalidOperationException(
                        $"推送后状态异常：repo={state.IsRepo}, branch={state.Branch}, changes={state.Changes.Count}, commits={state.HasCommits}");
                }
            }).GetAwaiter().GetResult();

            Test("重命名状态解析", async () =>
            {
                var repo = Path.Combine(temp, "rename-repo");
                Directory.CreateDirectory(repo);
                await GitService.InitRepositoryAsync(repo, "main", false, null, CancellationToken.None);
                await GitService.EnsureIdentityAsync(
                    repo,
                    new AccountInfo { Id = 1, Login = "tester", Name = "Tester" },
                    null,
                    CancellationToken.None);
                await File.WriteAllTextAsync(Path.Combine(repo, "old.txt"), "content\n");
                await GitService.StageAllAsync(repo, CancellationToken.None);
                await GitService.CommitAsync(repo, "initial", CancellationToken.None);

                var mv = await GitService.CaptureAsync(new[] { "mv", "old.txt", "new.txt" }, repo, null, CancellationToken.None, false, 30);
                if (mv.ExitCode != 0)
                {
                    throw new InvalidOperationException("git mv 失败：" + mv.Text);
                }

                var state = await GitService.InspectAsync(repo, CancellationToken.None);
                var rename = state.Changes.FirstOrDefault(c => c.StatusText == "重命名");
                if (rename is null || string.IsNullOrWhiteSpace(rename.OriginalPath) || rename.Path != "new.txt")
                {
                    throw new InvalidOperationException("重命名记录不完整");
                }
            }).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            failures++;
            Write("[失败] 测试环境异常 -> " + ex);
        }
        finally
        {
            try
            {
                Directory.Delete(temp, recursive: true);
            }
            catch
            {
                // Best effort cleanup.
            }
        }

        Write("");
        Write(failures == 0 ? "自检结果：全部通过" : $"自检结果：{failures} 项失败");
        return (failures == 0, log.ToString());
    }
}
