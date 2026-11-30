using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace WhatsAppEmailBot;

public static class Theme
{
    public static readonly Color HeaderDark = Color.FromArgb(15, 81, 73);       // #0F5149
    public static readonly Color HeaderTeal = Color.FromArgb(18, 140, 126);     // #128C7E
    public static readonly Color HeaderBorder = Color.FromArgb(11, 61, 55);     // #0B3D37
    public static readonly Color HeaderSubtext = Color.FromArgb(209, 238, 232);

    public static readonly Color CanvasBg = Color.FromArgb(241, 245, 249);      // #F1F5F9
    public static readonly Color CardBg = Color.White;
    public static readonly Color CardBorder = Color.FromArgb(226, 232, 240);    // #E2E8F0
    public static readonly Color RowStripe = Color.FromArgb(248, 250, 252);     // #F8FAFC

    public static readonly Color TextPrimary = Color.FromArgb(15, 23, 42);      // #0F172A
    public static readonly Color TextSecondary = Color.FromArgb(71, 85, 105);   // #475569
    public static readonly Color TextMuted = Color.FromArgb(100, 116, 139);     // #64748B

    public static readonly Color EmeraldPrimary = Color.FromArgb(18, 140, 126);
    public static readonly Color EmeraldSoftBg = Color.FromArgb(220, 252, 231);
    public static readonly Color EmeraldSoftText = Color.FromArgb(22, 101, 52);
    public static readonly Color EmeraldSoftBorder = Color.FromArgb(134, 239, 172);

    public static readonly Color AmberAccent = Color.FromArgb(217, 119, 6);
    public static readonly Color AmberSoftBg = Color.FromArgb(254, 243, 199);
    public static readonly Color AmberSoftText = Color.FromArgb(146, 64, 14);
    public static readonly Color AmberSoftBorder = Color.FromArgb(252, 211, 77);

    public static readonly Color DangerSolid = Color.FromArgb(200, 48, 48);
    public static readonly Color DangerSoftBg = Color.FromArgb(254, 226, 226);
    public static readonly Color DangerSoftText = Color.FromArgb(153, 27, 27);
    public static readonly Color DangerSoftBorder = Color.FromArgb(252, 165, 165);

    public static readonly Color SecondaryBtnBg = Color.FromArgb(241, 245, 249);
    public static readonly Color SecondaryBtnBorder = Color.FromArgb(203, 213, 225);

    public static readonly Color LogBg = Color.FromArgb(24, 28, 36);
    public static readonly Color LogText = Color.FromArgb(226, 232, 240);

    public static void PaintTealBanner(Graphics g, Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        using var brush = new LinearGradientBrush(bounds, HeaderDark, HeaderTeal, LinearGradientMode.Horizontal);
        g.FillRectangle(brush, bounds);
        using var pen = new Pen(HeaderBorder, 1f);
        g.DrawLine(pen, 0, bounds.Height - 1, bounds.Width, bounds.Height - 1);
    }

    public static Button MakeButton(
        string text,
        Color backColor,
        Color foreColor,
        int width,
        int height = 34,
        Color? borderColor = null,
        bool bold = false)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(width, height),
            MaximumSize = new Size(0, height),
            Padding = new Padding(10, 0, 10, 0),
            BackColor = backColor,
            ForeColor = foreColor,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 9.25F, bold ? FontStyle.Bold : FontStyle.Regular),
            UseVisualStyleBackColor = false,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 8, 0)
        };

        btn.FlatAppearance.BorderSize = borderColor.HasValue ? 1 : 0;
        if (borderColor.HasValue)
        {
            btn.FlatAppearance.BorderColor = borderColor.Value;
        }

        AttachHoverTransition(btn, backColor);
        return btn;
    }

    public static void AttachHoverTransition(Button btn, Color baseColor)
    {
        btn.Tag = baseColor;
        var hoverColor = ShiftColor(baseColor, baseColor.GetBrightness() < 0.5f ? 0.10f : -0.06f);
        var downColor = ShiftColor(baseColor, baseColor.GetBrightness() < 0.5f ? 0.16f : -0.11f);
        btn.FlatAppearance.MouseOverBackColor = hoverColor;
        btn.FlatAppearance.MouseDownBackColor = downColor;

        btn.MouseEnter += (_, _) =>
        {
            if (!btn.Enabled) return;
            var currentBase = btn.Tag is Color c ? c : baseColor;
            btn.BackColor = ShiftColor(currentBase, currentBase.GetBrightness() < 0.5f ? 0.10f : -0.06f);
        };
        btn.MouseLeave += (_, _) =>
        {
            var currentBase = btn.Tag is Color c ? c : baseColor;
            btn.BackColor = currentBase;
        };
    }

    public static void UpdateButtonBaseColor(Button btn, Color newBase)
    {
        btn.Tag = newBase;
        btn.BackColor = newBase;
        btn.FlatAppearance.MouseOverBackColor = ShiftColor(newBase, newBase.GetBrightness() < 0.5f ? 0.10f : -0.06f);
        btn.FlatAppearance.MouseDownBackColor = ShiftColor(newBase, newBase.GetBrightness() < 0.5f ? 0.16f : -0.11f);
    }

    public static Color ShiftColor(Color color, float delta)
    {
        int Shift(int channel) => Math.Clamp((int)Math.Round(channel + 255 * delta), 0, 255);
        return Color.FromArgb(color.A, Shift(color.R), Shift(color.G), Shift(color.B));
    }

    public static void StyleListView(ListView lv, int rowHeight = 28)
    {
        lv.View = View.Details;
        lv.FullRowSelect = true;
        lv.GridLines = false;
        lv.BorderStyle = BorderStyle.None;
        lv.BackColor = Color.White;
        lv.ForeColor = TextPrimary;
        lv.Font = new Font("Segoe UI", 9F);
        lv.HideSelection = false;
        lv.SmallImageList = new ImageList
        {
            ImageSize = new Size(1, rowHeight),
            ColorDepth = ColorDepth.Depth32Bit
        };
    }

    public static void ApplyRowStriping(ListView lv)
    {
        for (int i = 0; i < lv.Items.Count; i++)
        {
            lv.Items[i].BackColor = (i % 2 == 1) ? RowStripe : Color.White;
        }
    }

    public static GraphicsPath CreateRoundedRectPath(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Max(1, radius * 2);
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

public sealed class RoundedCardPanel : Panel
{
    private int _cornerRadius = 10;
    private Color _borderColor = Theme.CardBorder;
    private Color _fillColor = Theme.CardBg;
    private Color? _topAccentColor;

    public RoundedCardPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = Theme.CanvasBg;
        Padding = new Padding(14, 12, 14, 12);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set { _cornerRadius = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor
    {
        get => _borderColor;
        set { _borderColor = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor
    {
        get => _fillColor;
        set { _fillColor = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? TopAccentColor
    {
        get => _topAccentColor;
        set { _topAccentColor = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 4 || Height < 4) return;

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);

        using var path = Theme.CreateRoundedRectPath(rect, _cornerRadius);
        using var fillBrush = new SolidBrush(_fillColor);
        e.Graphics.FillPath(fillBrush, path);

        if (_topAccentColor.HasValue)
        {
            var prevClip = e.Graphics.Clip;
            e.Graphics.SetClip(path);
            using var accentBrush = new SolidBrush(_topAccentColor.Value);
            e.Graphics.FillRectangle(accentBrush, 0, 0, Width, 4);
            e.Graphics.Clip = prevClip;
        }

        using var borderPen = new Pen(_borderColor, 1f);
        e.Graphics.DrawPath(borderPen, path);
    }
}

public sealed class PillBadge : Control
{
    private Color _pillBack = Theme.SecondaryBtnBg;
    private Color _pillBorder = Theme.SecondaryBtnBorder;

    public PillBadge()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = Color.White;
        ForeColor = Theme.TextSecondary;
        Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        Size = new Size(120, 24);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color PillBackColor
    {
        get => _pillBack;
        set { _pillBack = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color PillBorderColor
    {
        get => _pillBorder;
        set { _pillBorder = value; Invalidate(); }
    }

    public void SetBadge(string text, Color back, Color fore, Color border)
    {
        Text = text;
        _pillBack = back;
        ForeColor = fore;
        _pillBorder = border;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 6 || Height < 6) return;

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        int radius = Math.Max(4, Math.Min(Height / 2, 12));

        using var path = Theme.CreateRoundedRectPath(rect, radius);
        using var fill = new SolidBrush(_pillBack);
        e.Graphics.FillPath(fill, path);
        using var pen = new Pen(_pillBorder, 1f);
        e.Graphics.DrawPath(pen, path);

        TextRenderer.DrawText(
            e.Graphics,
            Text,
            Font,
            new Rectangle(8, 0, Math.Max(1, Width - 16), Height),
            ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}
