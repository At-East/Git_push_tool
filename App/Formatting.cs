using System.Globalization;
using System.Text.RegularExpressions;

namespace GitPushTool.App;

public static class Formatting
{
    private static readonly Regex TokenPattern = new(
        @"(gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,})",
        RegexOptions.Compiled);

    private static readonly Regex UrlCredentialPattern = new(
        @"(https?://)[^/\s@]+@",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string Bytes(long bytes)
    {
        if (bytes < 1024)
        {
            return bytes + " B";
        }
        string[] units = { "KB", "MB", "GB", "TB" };
        double value = bytes;
        var unit = -1;
        do
        {
            value /= 1024;
            unit++;
        } while (value >= 1024 && unit < units.Length - 1);

        return value.ToString(value >= 100 ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + units[unit];
    }

    public static string Count(int count) => count.ToString("N0", CultureInfo.CurrentCulture);

    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }
        text = UrlCredentialPattern.Replace(text, "$1***@");
        return TokenPattern.Replace(text, "***");
    }

    public static string Shorten(string text, int max)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= max)
        {
            return text;
        }
        return text[..Math.Max(0, max - 1)] + "…";
    }
}
