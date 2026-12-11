using System.Drawing.Imaging;
using System.Text;
using GitPushTool.App;
using GitPushTool.UI;

namespace GitPushTool;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
        {
            var result = SelfTest.Run();
            var path = Path.Combine(Environment.CurrentDirectory, "self-test.log");
            try
            {
                File.WriteAllText(path, result.Log, new UTF8Encoding(false));
            }
            catch
            {
                // The exit code still reports the result.
            }
            Console.WriteLine(result.Log);
            return result.Ok ? 0 : 1;
        }

        if (args.Contains("--version", StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine("Git 推送助手 1.0.2");
            return 0;
        }

        if (args.Contains("--api-test", StringComparer.OrdinalIgnoreCase))
        {
            return RunApiTest();
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            Application.SetDefaultFont(Theme.Font(9F));
        }
        catch
        {
            // The system default font is fine.
        }

        var screenshotIndex = Array.FindIndex(args, a => string.Equals(a, "--screenshot", StringComparison.OrdinalIgnoreCase));
        if (screenshotIndex >= 0)
        {
            return RunScreenshot(args, screenshotIndex);
        }

        var liveShotIndex = Array.FindIndex(args, a => string.Equals(a, "--screenshot-live", StringComparison.OrdinalIgnoreCase));
        if (liveShotIndex >= 0)
        {
            return RunLiveScreenshot(args, liveShotIndex);
        }

        var loginShotIndex = Array.FindIndex(args, a => string.Equals(a, "--screenshot-login", StringComparison.OrdinalIgnoreCase));
        if (loginShotIndex >= 0)
        {
            return RunDialogScreenshot(args, loginShotIndex, () => new LoginForm(new GitHubClient(), ""));
        }

        var oauthShotIndex = Array.FindIndex(args, a => string.Equals(a, "--screenshot-login-oauth", StringComparison.OrdinalIgnoreCase));
        if (oauthShotIndex >= 0)
        {
            return RunDialogScreenshot(args, oauthShotIndex, () => new LoginForm(new GitHubClient(), "", 1));
        }

        var createShotIndex = Array.FindIndex(args, a => string.Equals(a, "--screenshot-create", StringComparison.OrdinalIgnoreCase));
        if (createShotIndex >= 0)
        {
            return RunDialogScreenshot(args, createShotIndex, () => new CreateRepoForm(new GitHubClient(), "demo"));
        }

        var pickerShotIndex = Array.FindIndex(args, a => string.Equals(a, "--screenshot-picker", StringComparison.OrdinalIgnoreCase));
        if (pickerShotIndex >= 0)
        {
            return RunDialogScreenshot(args, pickerShotIndex, () => new RepoPickerForm(new GitHubClient(), "demo", demoMode: true));
        }

        if (args.Contains("--ui-smoke", StringComparer.OrdinalIgnoreCase))
        {
            return RunUiSmoke();
        }

        using var mutex = new Mutex(true, @"Local\GitPushTool.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("Git 推送助手已经在运行。", "Git 推送助手",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        Application.ThreadException += (_, e) => HandleUnhandled(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception)
            {
                HandleUnhandled(exception);
            }
        };

        Application.Run(new MainForm());
        return 0;
    }

    private static int RunScreenshot(string[] args, int index)
    {
        if (index + 1 >= args.Length)
        {
            Console.WriteLine("用法: GitPushTool.exe --screenshot <输出.png>");
            return 2;
        }

        var output = Path.GetFullPath(args[index + 1]);
        using var form = new MainForm(demoMode: true)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-20000, -20000),
            ShowInTaskbar = false,
        };
        form.Show();
        Application.DoEvents();
        Thread.Sleep(250);
        Application.DoEvents();

        if (args.Contains("--bottom", StringComparer.OrdinalIgnoreCase))
        {
            form.DemoScrollToBottom();
            Application.DoEvents();
            Thread.Sleep(150);
            Application.DoEvents();
        }

        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
        Directory.CreateDirectory(Path.GetDirectoryName(output) ?? Environment.CurrentDirectory);
        bitmap.Save(output, ImageFormat.Png);
        Console.WriteLine($"DPI={form.DeviceDpi}, form={form.Width}x{form.Height}, client={form.ClientSize}, " +
                          $"scale={form.AutoScaleDimensions}/{form.CurrentAutoScaleDimensions}");
        form.Close();
        Console.WriteLine("截图已保存：" + output);
        return 0;
    }

    private static int RunLiveScreenshot(string[] args, int index)
    {
        if (index + 2 >= args.Length)
        {
            Console.WriteLine("用法: GitPushTool.exe --screenshot-live <文件夹> <输出.png>");
            return 2;
        }

        var folder = Path.GetFullPath(args[index + 1]);
        var output = Path.GetFullPath(args[index + 2]);
        using var form = new MainForm(demoMode: false, persistSettings: false)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-20000, -20000),
            ShowInTaskbar = false,
        };
        form.SetStartupFolder(folder);
        form.Show();

        var deadline = DateTime.UtcNow.AddSeconds(4);
        while (DateTime.UtcNow < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(50);
        }

        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
        Directory.CreateDirectory(Path.GetDirectoryName(output) ?? Environment.CurrentDirectory);
        bitmap.Save(output, ImageFormat.Png);
        form.Close();
        Console.WriteLine("截图已保存：" + output);
        return 0;
    }

    private static int RunApiTest()
    {
        try
        {
            var client = new GitHubClient();
            var account = client.GetUserAsync("invalid_token_for_connectivity_test", CancellationToken.None)
                .GetAwaiter().GetResult();
            Console.WriteLine("Unexpected success: @" + account.Login);
            return 1;
        }
        catch (GitHubException ex)
        {
            var text = $"HTTP {ex.StatusCode}: {ex.Message}";
            Console.WriteLine(text);
            try
            {
                File.WriteAllText(Path.Combine(Environment.CurrentDirectory, "api-test.log"), text, new UTF8Encoding(false));
            }
            catch
            {
                // Diagnostics only.
            }
            return ex.StatusCode == 401 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return 1;
        }
    }

    private static int RunDialogScreenshot(string[] args, int index, Func<Form> factory)
    {
        if (index + 1 >= args.Length)
        {
            Console.WriteLine("缺少截图输出路径。");
            return 2;
        }

        var output = Path.GetFullPath(args[index + 1]);
        using var form = factory();
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-20000, -20000);
        form.ShowInTaskbar = false;
        form.Show();
        Application.DoEvents();
        Thread.Sleep(200);
        Application.DoEvents();

        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
        Directory.CreateDirectory(Path.GetDirectoryName(output) ?? Environment.CurrentDirectory);
        bitmap.Save(output, ImageFormat.Png);
        form.Close();
        Console.WriteLine("截图已保存：" + output);
        return 0;
    }

    private static int RunUiSmoke()
    {
        try
        {
            using var main = new MainForm(demoMode: true);
            main.CreateControl();
            using var login = new LoginForm(new GitHubClient(), "");
            login.CreateControl();
            using var create = new CreateRepoForm(new GitHubClient(), "demo");
            create.CreateControl();
            using var picker = new RepoPickerForm(new GitHubClient(), "demo");
            picker.CreateControl();
            var log = "UI smoke test passed\r\n"
                      + "MainForm: " + main.ClientSize + "\r\n"
                      + "LoginForm: " + login.ClientSize + "\r\n"
                      + "CreateRepoForm: " + create.ClientSize + "\r\n"
                      + "RepoPickerForm: " + picker.ClientSize + "\r\n";
            File.WriteAllText(Path.Combine(Environment.CurrentDirectory, "ui-smoke.log"), log, new UTF8Encoding(false));
            Console.WriteLine(log);
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(Environment.CurrentDirectory, "ui-smoke.log"), ex.ToString(), new UTF8Encoding(false));
            Console.WriteLine(ex);
            return 1;
        }
    }

    private static void HandleUnhandled(Exception exception)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.AppDirectory);
            File.AppendAllText(
                SettingsStore.CrashLogPath,
                $"[{DateTime.Now:O}]\r\n{exception}\r\n\r\n",
                new UTF8Encoding(false));
        }
        catch
        {
            // Never mask the original error with a logging failure.
        }

        MessageBox.Show(
            "程序遇到未处理的错误：\r\n\r\n" + exception.Message +
            "\r\n\r\n详细信息已写入：\r\n" + SettingsStore.CrashLogPath,
            "Git 推送助手",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
