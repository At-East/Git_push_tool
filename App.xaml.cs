using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GitPushTool.App;

namespace GitPushTool.Wpf;

public partial class App : Application
{
    private Mutex? _instanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--version", StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine("Git 推送助手 1.0.2 (WPF)");
            Shutdown(0);
            return;
        }

        if (e.Args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
        {
            // Run outside the WPF dispatcher so the async Git tests cannot deadlock.
            var result = Task.Run(() => SelfTest.Run()).GetAwaiter().GetResult();
            try
            {
                File.WriteAllText(Path.Combine(Environment.CurrentDirectory, "self-test.log"), result.Log, new UTF8Encoding(false));
            }
            catch
            {
                // Exit code still reports the result.
            }
            Console.WriteLine(result.Log);
            Shutdown(result.Ok ? 0 : 1);
            return;
        }

        if (e.Args.Contains("--ui-smoke", StringComparer.OrdinalIgnoreCase))
        {
            RunUiSmoke();
            Shutdown(0);
            return;
        }

        var screenshotIndex = Array.FindIndex(e.Args, a => string.Equals(a, "--screenshot", StringComparison.OrdinalIgnoreCase));
        if (screenshotIndex >= 0 && screenshotIndex + 1 < e.Args.Length)
        {
            RunScreenshot(e.Args[screenshotIndex + 1]);
            Shutdown(0);
            return;
        }

        _instanceMutex = new Mutex(true, @"Local\GitPushTool.Wpf.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("Git 推送助手已经在运行。", "Git 推送助手", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                LogCrash(ex);
            }
        };

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    private static void RunUiSmoke()
    {
        try
        {
            var main = new MainWindow(demoMode: true);
            var login = new LoginWindow(new GitHubClient(), "");
            var create = new CreateRepoWindow(new GitHubClient(), "demo");
            var picker = new RepoPickerWindow(new GitHubClient(), "demo");
            var text = "WPF UI smoke test passed\r\n" +
                       $"MainWindow: {main.Width}x{main.Height}\r\n" +
                       $"LoginWindow: {login.Width}x{login.Height}\r\n" +
                       $"CreateRepoWindow: {create.Width}x{create.Height}\r\n" +
                       $"RepoPickerWindow: {picker.Width}x{picker.Height}\r\n";
            File.WriteAllText(Path.Combine(Environment.CurrentDirectory, "ui-smoke.log"), text, new UTF8Encoding(false));
            Console.WriteLine(text);
            main.Close();
            login.Close();
            create.Close();
            picker.Close();
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(Environment.CurrentDirectory, "ui-smoke.log"), ex.ToString(), new UTF8Encoding(false));
            Console.WriteLine(ex);
        }
    }

    private static void RunScreenshot(string output)
    {
        var window = new MainWindow(demoMode: true)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowInTaskbar = false,
        };
        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        var dpi = VisualTreeHelper.GetDpi(window);
        var width = Math.Max(1, (int)Math.Round(window.ActualWidth * dpi.DpiScaleX));
        var height = Math.Max(1, (int)Math.Round(window.ActualHeight * dpi.DpiScaleY));
        var bitmap = new RenderTargetBitmap(width, height, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bitmap.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)) ?? Environment.CurrentDirectory);
        using var stream = File.Create(output);
        encoder.Save(stream);
        window.Close();
        Console.WriteLine($"WPF screenshot {width}x{height} -> {output}");
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogCrash(e.Exception);
        MessageBox.Show("程序遇到未处理的错误：\r\n\r\n" + e.Exception.Message, "Git 推送助手",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void LogCrash(Exception exception)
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
            // Ignore logging failures.
        }
    }
}
