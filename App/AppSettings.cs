using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GitPushTool.App;

/// <summary>Persisted, non-sensitive application settings.</summary>
public sealed class AppSettings
{
    public string LastFolder { get; set; } = "";
    public string RemoteUrl { get; set; } = "";
    public string Branch { get; set; } = "main";
    public List<string> RecentFolders { get; set; } = new();
    public string OAuthClientId { get; set; } = "";
    public bool CreateGitIgnore { get; set; } = true;
    public bool ForcePush { get; set; }
    public bool OpenRepoAfterPush { get; set; } = true;
    public int WindowWidth { get; set; } = 1220;
    public int WindowHeight { get; set; } = 810;
    public int WindowX { get; set; } = int.MinValue;
    public int WindowY { get; set; } = int.MinValue;
    public bool Maximized { get; set; }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string AppDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(root))
            {
                root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
            return Path.Combine(root, "GitPushTool");
        }
    }

    public static string SettingsPath => Path.Combine(AppDirectory, "settings.json");
    public static string AuthPath => Path.Combine(AppDirectory, "auth.dat");
    public static string CrashLogPath => Path.Combine(AppDirectory, "crash.log");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(SettingsPath, Encoding.UTF8);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (settings is null)
            {
                return new AppSettings();
            }

            settings.RecentFolders ??= new List<string>();
            settings.LastFolder ??= "";
            settings.RemoteUrl ??= "";
            settings.Branch = string.IsNullOrWhiteSpace(settings.Branch) ? "main" : settings.Branch;
            settings.OAuthClientId ??= "";
            return settings;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppDirectory);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var temp = SettingsPath + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, SettingsPath, overwrite: true);
        }
        catch
        {
            // Settings are a convenience; never break the app because they cannot be saved.
        }
    }

    public static void AddRecentFolder(AppSettings settings, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        var full = Path.GetFullPath(folder);
        settings.RecentFolders.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
        settings.RecentFolders.Insert(0, full);
        if (settings.RecentFolders.Count > 8)
        {
            settings.RecentFolders.RemoveRange(8, settings.RecentFolders.Count - 8);
        }
    }
}
