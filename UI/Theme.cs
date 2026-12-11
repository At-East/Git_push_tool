using System.Drawing.Drawing2D;
using System.Reflection;

namespace GitPushTool.UI;

public static class Theme
{
    public static readonly Color Background = Color.FromArgb(246, 248, 250);
    public static readonly Color Surface = Color.White;
    public static readonly Color Border = Color.FromArgb(208, 215, 222);
    public static readonly Color BorderSoft = Color.FromArgb(227, 232, 237);
    public static readonly Color Text = Color.FromArgb(31, 35, 40);
    public static readonly Color Muted = Color.FromArgb(101, 109, 118);
    public static readonly Color Faint = Color.FromArgb(139, 148, 158);
    public static readonly Color Accent = Color.FromArgb(31, 136, 61);
    public static readonly Color AccentHover = Color.FromArgb(26, 127, 55);
    public static readonly Color AccentPressed = Color.FromArgb(22, 111, 47);
    public static readonly Color AccentSoft = Color.FromArgb(218, 251, 225);
    public static readonly Color Blue = Color.FromArgb(9, 105, 218);
    public static readonly Color Red = Color.FromArgb(207, 34, 46);
    public static readonly Color RedSoft = Color.FromArgb(255, 235, 233);
    public static readonly Color Amber = Color.FromArgb(154, 103, 0);
    public static readonly Color AmberSoft = Color.FromArgb(255, 248, 197);
    public static readonly Color Dark = Color.FromArgb(36, 41, 47);
    public static readonly Color LogBackground = Color.FromArgb(13, 17, 23);
    public static readonly Color LogText = Color.FromArgb(201, 209, 217);
    public static readonly Color LogMuted = Color.FromArgb(139, 148, 158);

    public static readonly string UiFontName = "Microsoft YaHei UI";
    public static readonly string MonoFontName = "Cascadia Mono";

    public static Font Font(float size = 9F, FontStyle style = FontStyle.Regular)
        => new(UiFontName, size, style, GraphicsUnit.Point);

    public static Font MonoFont(float size = 9F)
    {
        try
        {
            return new Font(MonoFontName, size, FontStyle.Regular, GraphicsUnit.Point);
        }
        catch
        {
            return new Font("Consolas", size, FontStyle.Regular, GraphicsUnit.Point);
        }
    }

    public static Label Label(string text, float size = 9F, FontStyle style = FontStyle.Regular, Color? color = null)
        => new()
        {
            Text = text,
            AutoSize = true,
            Font = Font(size, style),
            ForeColor = color ?? Text,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
        };

    public static Label MutedLabel(string text, float size = 8.5F)
        => Label(text, size, FontStyle.Regular, Muted);

    public static Label WrapLabel(string text, float size = 8.5F, Color? color = null, int maxWidth = 0)
        => new()
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(maxWidth > 0 ? maxWidth : 430, 0),
            Font = Font(size),
            ForeColor = color ?? Muted,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
        };

    public static LinkLabel Link(string text, string url, float size = 8.5F)
    {
        var link = new LinkLabel
        {
            Text = text,
            AutoSize = true,
            Font = Font(size),
            LinkColor = Blue,
            ActiveLinkColor = Blue,
            VisitedLinkColor = Blue,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Cursor = Cursors.Hand,
        };
        if (!string.IsNullOrWhiteSpace(url))
        {
            link.LinkClicked += (_, _) => OpenUrl(url);
        }
        return link;
    }

    public static void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url)
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            MessageBox.Show("无法打开浏览器，请手动访问：\r\n" + url, "Git 推送助手",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    public static RoundButton PrimaryButton(string text, int width = 128)
        => new()
        {
            Text = text,
            Width = width,
            Height = 36,
            FillColor = Accent,
            HoverColor = AccentHover,
            PressedColor = AccentPressed,
            TextColor = Color.White,
            Font = Font(9F, FontStyle.Bold),
        };

    public static RoundButton SecondaryButton(string text, int width = 110)
        => new()
        {
            Text = text,
            Width = width,
            Height = 36,
            FillColor = Surface,
            HoverColor = Color.FromArgb(243, 244, 246),
            PressedColor = Color.FromArgb(235, 238, 242),
            TextColor = Text,
            BorderColor = Border,
            Font = Font(9F, FontStyle.Bold),
        };

    public static RoundButton DangerButton(string text, int width = 128)
        => new()
        {
            Text = text,
            Width = width,
            Height = 36,
            FillColor = Red,
            HoverColor = Color.FromArgb(183, 28, 39),
            PressedColor = Color.FromArgb(157, 23, 32),
            TextColor = Color.White,
            Font = Font(9F, FontStyle.Bold),
        };

    public static TextBox TextBox(bool multiline = false)
        => new()
        {
            Font = Font(10F),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Surface,
            ForeColor = Text,
            Multiline = multiline,
        };

    public static CheckBox CheckBox(string text)
        => new()
        {
            Text = text,
            AutoSize = true,
            Font = Font(9F),
            ForeColor = Text,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand,
        };

    public static void EnableDoubleBuffer(Control control)
    {
        try
        {
            var property = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
            property?.SetValue(control, true);
        }
        catch
        {
            // Cosmetic only.
        }
    }

    public static Icon AppIcon
    {
        get
        {
            try
            {
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("GitPushTool.icon.ico");
                if (stream is not null)
                {
                    return new Icon(stream);
                }
            }
            catch
            {
                // Fall through.
            }
            return SystemIcons.Application;
        }
    }

    public static GraphicsPath RoundedPath(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return path;
        }

        var d = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
        var arc = new Rectangle(bounds.Location, new Size(d, d));
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - d;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - d;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }
}
