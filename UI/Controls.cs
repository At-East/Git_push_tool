using System.Drawing.Drawing2D;

namespace GitPushTool.UI;

/// <summary>A white card with a rounded border, drawn by WinForms (no external UI toolkit).</summary>
public class RoundedPanel : Panel
{
    private int _radius = 8;
    private Color _borderColor = Theme.BorderSoft;
    private Color _fillColor = Theme.Surface;

    public int Radius
    {
        get => _radius;
        set { _radius = Math.Max(0, value); UpdateRegion(); Invalidate(); }
    }

    public Color BorderColor
    {
        get => _borderColor;
        set { _borderColor = value; Invalidate(); }
    }

    public Color FillColor
    {
        get => _fillColor;
        set { _fillColor = value; BackColor = value; Invalidate(); }
    }

    public RoundedPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Theme.Surface;
        Padding = new Padding(16);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        UpdateRegion();
    }

    private void UpdateRegion()
    {
        if (Width <= 0 || Height <= 0)
        {
            return;
        }
        using var path = Theme.RoundedPath(new Rectangle(0, 0, Width, Height), _radius);
        var old = Region;
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(_fillColor);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), _radius);
        using var border = new Pen(_borderColor);
        e.Graphics.DrawPath(border, path);
    }
}

public class RoundButton : Button
{
    private bool _hover;
    private bool _pressed;

    public Color FillColor { get; set; } = Theme.Accent;
    public Color HoverColor { get; set; } = Theme.AccentHover;
    public Color PressedColor { get; set; } = Theme.AccentPressed;
    public Color TextColor { get; set; } = Color.White;
    public Color BorderColor { get; set; } = Color.Transparent;
    public int CornerRadius { get; set; } = 7;

    public RoundButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        Height = 36;
        Font = Theme.Font(9F, FontStyle.Bold);
        TabStop = true;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        _pressed = true;
        Invalidate();
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);

        var fill = !Enabled
            ? Color.FromArgb(234, 238, 242)
            : _pressed ? PressedColor : _hover ? HoverColor : FillColor;
        var text = !Enabled ? Theme.Faint : TextColor;

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundedPath(bounds, CornerRadius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);

        if (BorderColor.A > 0)
        {
            using var pen = new Pen(BorderColor);
            g.DrawPath(pen, path);
        }

        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g, Text, Font, bounds, text, flags);

        if (Focused && ShowFocusCues)
        {
            var focus = Rectangle.Inflate(bounds, -4, -4);
            ControlPaint.DrawFocusRectangle(g, focus, text, fill);
        }
    }
}

public class NumberBadge : Control
{
    public NumberBadge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(26, 26);
        Font = Theme.Font(9F, FontStyle.Bold);
        ForeColor = Color.White;
        BackColor = Theme.Dark;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Surface);
        using var brush = new SolidBrush(BackColor);
        e.Graphics.FillEllipse(brush, 0, 0, Width - 1, Height - 1);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

public class StepHeader : UserControl
{
    public StepHeader(int number, string title, string subtitle)
    {
        BackColor = Theme.Surface;
        Margin = Padding.Empty;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 38));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var badge = new NumberBadge
        {
            Text = number.ToString(),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Margin = new Padding(0, 0, 0, 0),
        };

        var textStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        textStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        textStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        textStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var titleLabel = Theme.Label(title, 10.5F, FontStyle.Bold);
        titleLabel.BackColor = Theme.Surface;
        titleLabel.Margin = Padding.Empty;
        titleLabel.Dock = DockStyle.Fill;

        var subtitleLabel = Theme.Label(subtitle, 8.5F, FontStyle.Regular, Theme.Muted);
        subtitleLabel.BackColor = Theme.Surface;
        subtitleLabel.Margin = new Padding(0, 3, 0, 0);
        subtitleLabel.Dock = DockStyle.Fill;

        textStack.Controls.Add(titleLabel, 0, 0);
        textStack.Controls.Add(subtitleLabel, 0, 1);

        layout.Controls.Add(badge, 0, 0);
        layout.Controls.Add(textStack, 1, 0);
        Controls.Add(layout);
    }

    public void Reflow()
    {
        // Layout is fully automatic; kept for callers that force a reflow after DPI changes.
        PerformLayout();
    }
}

public class AvatarControl : Control
{
    private bool _active = true;

    public bool Active
    {
        get => _active;
        set { _active = value; Invalidate(); }
    }

    public AvatarControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(42, 42);
        Font = Theme.Font(13F, FontStyle.Bold);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Surface);

        var fill = _active ? Theme.AccentSoft : Color.FromArgb(234, 238, 242);
        var color = _active ? Color.FromArgb(17, 99, 41) : Theme.Faint;
        var bounds = new Rectangle(0, 0, Width - 2, Height - 2);
        using var brush = new SolidBrush(fill);
        e.Graphics.FillEllipse(brush, bounds);
        using var pen = new Pen(_active ? Color.FromArgb(175, 235, 189) : Theme.BorderSoft);
        e.Graphics.DrawEllipse(pen, bounds);

        TextRenderer.DrawText(e.Graphics, Text, Font, bounds, color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

public class StatView : UserControl
{
    private readonly Label _value;
    private readonly Label _caption;

    public string Caption
    {
        get => _caption.Text;
        set => _caption.Text = value;
    }

    public string Value
    {
        get => _value.Text;
        set => _value.Text = value;
    }

    public Color ValueColor
    {
        get => _value.ForeColor;
        set => _value.ForeColor = value;
    }

    public StatView(string caption, string value)
    {
        BackColor = Theme.Surface;
        Margin = Padding.Empty;

        _value = Theme.Label(value, 16F, FontStyle.Bold);
        _value.BackColor = Theme.Surface;
        _value.Location = new Point(0, 0);

        _caption = Theme.Label(caption, 8.5F, FontStyle.Regular, Theme.Muted);
        _caption.BackColor = Theme.Surface;
        // Position relative to the actual (DPI-scaled) value font, not a fixed offset.
        _caption.Location = new Point(0, _value.PreferredHeight + 8);

        Controls.Add(_value);
        Controls.Add(_caption);
    }

    public void Reflow()
    {
        _caption.Top = _value.Bottom + 6;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Reflow();
    }
}

public class FlatTabControl : TabControl
{
    public FlatTabControl()
    {
        DrawMode = TabDrawMode.OwnerDrawFixed;
        SizeMode = TabSizeMode.Fixed;
        ItemSize = new Size(112, 36);
        Appearance = TabAppearance.Normal;
        Font = Theme.Font(9F, FontStyle.Bold);
        Theme.EnableDoubleBuffer(this);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= TabPages.Count)
        {
            return;
        }

        var page = TabPages[e.Index];
        var selected = SelectedIndex == e.Index;
        var bounds = e.Bounds;

        using (var brush = new SolidBrush(selected ? Theme.Surface : Theme.Background))
        {
            e.Graphics.FillRectangle(brush, bounds);
        }

        var color = selected ? Theme.Text : Theme.Muted;
        TextRenderer.DrawText(
            e.Graphics,
            page.Text,
            Font,
            bounds,
            color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        if (selected)
        {
            using var pen = new Pen(Theme.Accent, 2);
            e.Graphics.DrawLine(pen, bounds.Left + 16, bounds.Bottom - 2, bounds.Right - 16, bounds.Bottom - 2);
        }
        else
        {
            using var pen = new Pen(Theme.BorderSoft);
            e.Graphics.DrawLine(pen, bounds.Right - 1, bounds.Top + 9, bounds.Right - 1, bounds.Bottom - 9);
        }
    }
}
