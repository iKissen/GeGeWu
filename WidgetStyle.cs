using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using DesktopGrids;

// 小组件调色板：每个窗口可用不同皮肤（日历默认朱砂红、音乐默认浅紫）
class WidgetPalette
{
    public string Skin = "cloud";
    public Color Bg1, Bg2, Text, Hint, Accent, ListBg, ListText, Highlight;
    public bool Night, ImageMode;
}

static class WidgetTheme
{
    static readonly Dictionary<string, WidgetPalette> cache = new Dictionary<string, WidgetPalette>();

    public static WidgetPalette Get(string skin)
    {
        if (string.IsNullOrEmpty(skin)) skin = "cloud";
        WidgetPalette p;
        if (cache.TryGetValue(skin, out p)) return p;
        p = new WidgetPalette();
        p.Skin = skin;
        switch (skin)
        {
            case "vermilion":
                p.Bg1 = Color.FromArgb(178, 58, 46); p.Bg2 = Color.FromArgb(108, 28, 22);
                p.Text = Color.FromArgb(252, 244, 232); p.Hint = Color.FromArgb(233, 202, 184);
                p.Accent = Color.FromArgb(201, 162, 39); p.ListBg = Color.FromArgb(250, 243, 232);
                p.ListText = Color.FromArgb(58, 28, 24);
                p.Highlight = Color.FromArgb(214, 116, 42);
                p.Night = true; break;
            case "lilac":
                p.Bg1 = Color.FromArgb(240, 232, 250); p.Bg2 = Color.FromArgb(210, 194, 238);
                p.Text = Color.FromArgb(44, 34, 62); p.Hint = Color.FromArgb(108, 92, 132);
                p.Accent = Color.FromArgb(122, 90, 194); p.ListBg = Color.FromArgb(247, 243, 255);
                p.ListText = Color.FromArgb(44, 34, 62);
                p.Highlight = Color.FromArgb(122, 90, 194);
                p.Night = false; break;
            case "memorial":
                p.Bg1 = Color.FromArgb(74, 74, 74); p.Bg2 = Color.FromArgb(26, 26, 26);
                p.Text = Color.FromArgb(240, 240, 240); p.Hint = Color.FromArgb(190, 190, 190);
                p.Accent = Color.FromArgb(168, 168, 168); p.ListBg = Color.FromArgb(236, 236, 236);
                p.ListText = Color.FromArgb(28, 28, 28);
                p.Highlight = Color.FromArgb(120, 120, 120);
                p.Night = true; break;
            case "night":
                p.Bg1 = Color.FromArgb(30, 36, 48); p.Bg2 = Color.FromArgb(42, 50, 66);
                p.Text = Color.FromArgb(236, 242, 250); p.Hint = Color.FromArgb(154, 167, 184);
                p.Accent = Color.FromArgb(111, 168, 220); p.ListBg = Color.FromArgb(40, 46, 58);
                p.ListText = Color.FromArgb(236, 242, 250);
                p.Highlight = Color.FromArgb(96, 150, 210);
                p.Night = true; break;
            case "sand":
                p.Bg1 = Color.FromArgb(251, 246, 236); p.Bg2 = Color.FromArgb(235, 220, 196);
                p.Text = Color.FromArgb(62, 48, 38); p.Hint = Color.FromArgb(128, 108, 88);
                p.Accent = Color.FromArgb(176, 114, 58); p.ListBg = Color.FromArgb(252, 247, 238);
                p.ListText = Color.FromArgb(62, 48, 38);
                p.Highlight = Color.FromArgb(176, 110, 54);
                p.Night = false; break;
            case "blue":
                p.Bg1 = Color.FromArgb(224, 238, 250); p.Bg2 = Color.FromArgb(176, 205, 232);
                p.Text = Color.FromArgb(28, 44, 62); p.Hint = Color.FromArgb(92, 112, 134);
                p.Accent = Color.FromArgb(47, 111, 176); p.ListBg = Color.FromArgb(240, 247, 253);
                p.ListText = Color.FromArgb(28, 44, 62);
                p.Highlight = Color.FromArgb(47, 111, 176);
                p.Night = false; break;
            case "image":
                p.Bg1 = Color.FromArgb(246, 248, 251); p.Bg2 = Color.FromArgb(226, 232, 240);
                p.Text = Color.FromArgb(28, 34, 44); p.Hint = Color.FromArgb(96, 108, 124);
                p.Accent = Color.FromArgb(62, 124, 177);
                p.ImageMode = !string.IsNullOrEmpty(AppData.WidgetBg) && File.Exists(AppData.WidgetBg);
                p.ListBg = Color.FromArgb(246, 248, 251);
                p.ListText = Color.FromArgb(30, 36, 44);
                p.Highlight = Color.FromArgb(62, 124, 177);
                try
                {
                    using (Bitmap b = new Bitmap(AppData.WidgetBg))
                    {
                        long sum = 0; int n = 0;
                        for (int x = 0; x < b.Width; x += Math.Max(1, b.Width / 16))
                            for (int y = 0; y < b.Height; y += Math.Max(1, b.Height / 16))
                            { Color c = b.GetPixel(x, y); sum += (c.R * 299 + c.G * 587 + c.B * 114) / 1000; n++; }
                        if (n > 0 && sum / n > 145) { p.Text = Color.FromArgb(24, 30, 40); p.Hint = Color.FromArgb(80, 92, 108); p.Night = false; }
                        else { p.Text = Color.FromArgb(244, 248, 252); p.Hint = Color.FromArgb(196, 208, 222); p.Night = true; }
                    }
                }
                catch { }
                break;
            default: // cloud
                p.Bg1 = Color.FromArgb(204, 222, 240); p.Bg2 = Color.FromArgb(148, 176, 205);
                p.Text = Color.FromArgb(22, 32, 44); p.Hint = Color.FromArgb(80, 98, 118);
                p.Accent = Color.FromArgb(40, 98, 158); p.ListBg = Color.FromArgb(240, 246, 252);
                p.ListText = Color.FromArgb(22, 32, 44);
                p.Highlight = Color.FromArgb(40, 98, 158);
                p.Night = false; break;
        }
        cache[skin] = p;
        return p;
    }

    public static void Apply(Form f, WidgetPalette p)
    {
        f.BackColor = p.Bg1;
        f.ForeColor = p.Text;
        f.Tag = p;
        Chrome.SetBarColor(f, p.Bg1);
        try
        {
            System.Reflection.PropertyInfo dp = typeof(Control).GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (dp != null) dp.SetValue(f, true, null);
        }
        catch { }
        f.Paint += delegate(object s, PaintEventArgs e)
        {
            WidgetPalette cur = f.Tag as WidgetPalette;
            if (cur == null) cur = p;
            PaintBackdrop(e.Graphics, f.ClientRectangle, cur);
        };
        f.Resize += delegate { f.Invalidate(); };
    }

    public static void PaintBackdrop(Graphics g, Rectangle r, WidgetPalette p)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (p.ImageMode)
        {
            try
            {
                using (Image img = Image.FromFile(AppData.WidgetBg))
                {
                    float sc = Math.Max((float)r.Width / img.Width, (float)r.Height / img.Height);
                    int w = (int)(img.Width * sc) + 1, h = (int)(img.Height * sc) + 1;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(img, r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
                }
                using (SolidBrush veil = new SolidBrush(Color.FromArgb(p.Night ? 150 : 120, p.Bg1)))
                    g.FillRectangle(veil, r);
            }
            catch
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(r, p.Bg1, p.Bg2, 90f)) g.FillRectangle(bg, r);
            }
        }
        else
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(r, p.Bg1, p.Bg2, 90f)) g.FillRectangle(bg, r);
        }
        if (!AppData.WidgetGlass) return;
        using (SolidBrush b1 = new SolidBrush(Color.FromArgb(p.Night ? 22 : 34, 255, 255, 255)))
            g.FillEllipse(b1, r.X - Dpi.S(60), r.Y - Dpi.S(90), Dpi.S(280), Dpi.S(280));
        using (SolidBrush b2 = new SolidBrush(Color.FromArgb(20, p.Accent)))
            g.FillEllipse(b2, r.Right - Dpi.S(220), r.Bottom - Dpi.S(180), Dpi.S(300), Dpi.S(300));
        using (LinearGradientBrush sheen = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width, Math.Max(2, r.Height / 2)),
            Color.FromArgb(p.Night ? 22 : 28, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
            g.FillRectangle(sheen, r.X, r.Y, r.Width, r.Height / 2);
        using (SolidBrush shade = new SolidBrush(Color.FromArgb(p.Night ? 34 : 16, 0, 0, 0)))
            g.FillRectangle(shade, r.X, r.Bottom - Dpi.S(42), r.Width, Dpi.S(42));
    }

    public static Color CardFill(WidgetPalette p) { return p.Night ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(196, 255, 255, 255); }
    public static Color CardLine(WidgetPalette p) { return p.Night ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(236, 255, 255, 255); }

    public static void Card(Graphics g, Rectangle r, int radius, WidgetPalette p)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = Round(r, radius))
        {
            using (SolidBrush b = new SolidBrush(CardFill(p))) g.FillPath(b, path);
            using (Pen pen = new Pen(CardLine(p), 1f)) g.DrawPath(pen, path);
        }
        Rectangle hi = new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, Math.Max(2, r.Height / 3));
        using (GraphicsPath hp = Round(hi, Math.Max(2, radius - 2)))
        using (LinearGradientBrush hb = new LinearGradientBrush(hi, Color.FromArgb(p.Night ? 24 : 90, 255, 255, 255),
            Color.FromArgb(0, 255, 255, 255), 90f))
            g.FillPath(hb, hp);
    }

    public static GraphicsPath Round(Rectangle r, int radius)
    {
        GraphicsPath p = new GraphicsPath();
        int d = Math.Max(2, radius * 2);
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void RefreshOpen()
    {
        cache.Clear();
        foreach (Form f in Application.OpenForms)
        {
            if (f == null || f.IsDisposed) continue;
            if (f is MusicForm) { ((MusicForm)f).ReloadSkin(); }
            else if (f is ReminderForm) { ((ReminderForm)f).ReloadSkin(); }
        }
    }
}

// 拟物玻璃按钮：渐变、内高光、外阴影、按下位移
class GlassButton : Control, IButtonControl
{
    public bool Primary;
    public bool Pill;
    public int Radius = 10;
    public WidgetPalette Palette = WidgetTheme.Get("cloud");
    public Color TextColor = Color.Empty;
    public Color PrimaryColor = Color.Empty;
    bool hover, down;
    DialogResult dlgResult;

    public DialogResult DialogResult { get { return dlgResult; } set { dlgResult = value; } }
    public void NotifyDefault(bool value) { }
    public void PerformClick() { OnClick(EventArgs.Empty); }

    public GlassButton(string text, bool primary)
    {
        Text = text;
        Primary = primary;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = new Font("Microsoft YaHei", 9f);
        Cursor = Cursors.Hand;
        Size = new Size(72, 30);
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && down)
        {
            down = false; Invalidate();
            if (ClientRectangle.Contains(e.Location)) OnClick(EventArgs.Empty);
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        WidgetPalette p = Palette ?? WidgetTheme.Get("cloud");
        Rectangle r = new Rectangle(0, down ? 1 : 0, Width - 1, Height - 1);
        int radius = Pill ? r.Height / 2 : Radius;

        // 外发光阴影
        using (GraphicsPath sp = WidgetTheme.Round(new Rectangle(1, r.Y + 2, r.Width, r.Height), radius))
        using (SolidBrush sb = new SolidBrush(Color.FromArgb(38, 24, 32, 44)))
            g.FillPath(sb, sp);

        Color txt = Primary ? Color.White : (TextColor.IsEmpty ? p.Text : TextColor);
        using (GraphicsPath path = WidgetTheme.Round(r, radius))
        {
            // 玻璃主体：半透明底 + 色调染色
            int alpha = Primary ? 210 : (p.Night ? 40 : 120);
            if (hover) alpha = Math.Min(255, alpha + 30);
            if (down) alpha = Math.Max(24, alpha - 30);
            Color glass = Primary ? Color.FromArgb(alpha, PrimaryColor.IsEmpty ? p.Accent : PrimaryColor) : Color.FromArgb(alpha, 255, 255, 255);
            using (SolidBrush b = new SolidBrush(glass)) g.FillPath(b, path);
            if (!Primary)
            {
                using (LinearGradientBrush tb = new LinearGradientBrush(r, Color.FromArgb(0, p.Accent), Color.FromArgb(34, p.Accent), 90f))
                    g.FillPath(tb, path);
            }

            // 顶部柔光
            Rectangle top = new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, Math.Max(2, r.Height / 2));
            using (GraphicsPath tp = WidgetTheme.Round(top, Math.Max(2, radius - 2)))
            using (LinearGradientBrush hb = new LinearGradientBrush(top,
                Color.FromArgb(Primary ? 120 : 130, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillPath(hb, tp);

            // 底部内阴影，做出厚度
            Rectangle bot = new Rectangle(r.X + 2, r.Bottom - Math.Max(4, r.Height / 3), r.Width - 4, Math.Max(3, r.Height / 3));
            using (GraphicsPath bp = WidgetTheme.Round(bot, Math.Max(2, radius - 3)))
            using (LinearGradientBrush db = new LinearGradientBrush(bot,
                Color.FromArgb(0, 0, 0, 0), Color.FromArgb(Primary ? 46 : 26, 20, 30, 44), 90f))
                g.FillPath(db, bp);

            // 细边：亮边 + 外侧定义线
            using (Pen pen = new Pen(Primary ? Color.FromArgb(150, 255, 255, 255)
                : (p.Night ? Color.FromArgb(72, 255, 255, 255) : Color.FromArgb(205, 255, 255, 255)))) g.DrawPath(pen, path);
            using (Pen outer = new Pen(Primary ? Color.FromArgb(90, Darken(PrimaryColor.IsEmpty ? p.Accent : PrimaryColor, 0.35f))
                : Color.FromArgb(p.Night ? 60 : 46, 40, 58, 76))) g.DrawPath(outer, path);
        }
        TextRenderer.DrawText(g, Text, Font, r, txt,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }

    static Color Lighten(Color c, float k) { return Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * k), (int)(c.G + (255 - c.G) * k), (int)(c.B + (255 - c.B) * k)); }
    static Color Darken(Color c, float k) { return Color.FromArgb(c.A, (int)(c.R * (1 - k)), (int)(c.G * (1 - k)), (int)(c.B * (1 - k))); }
}

// 玻璃滑杆
class GlassSlider : Control
{
    public WidgetPalette Palette = WidgetTheme.Get("cloud");
    int min, max = 100, val;
    bool drag;
    public event EventHandler ValueChanged;

    public GlassSlider()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Height = 22;
    }

    public int Minimum { get { return min; } set { min = value; Invalidate(); } }
    public int Maximum { get { return max; } set { max = Math.Max(min + 1, value); Invalidate(); } }
    public int Value
    {
        get { return val; }
        set
        {
            int v = Math.Max(min, Math.Min(max, value));
            if (v == val) return;
            val = v; Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    int KnobX { get { return Dpi.S(8) + (Width - Dpi.S(16)) * (val - min) / Math.Max(1, max - min); } }

    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { drag = true; SetFromX(e.X); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetFromX(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { drag = false; base.OnMouseUp(e); }

    void SetFromX(int x)
    {
        int span = Math.Max(1, Width - Dpi.S(16));
        Value = min + (int)((long)(x - Dpi.S(8)) * (max - min) / span);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        WidgetPalette p = Palette ?? WidgetTheme.Get("cloud");
        int cy = Height / 2, h = Dpi.S(6);
        Rectangle track = new Rectangle(Dpi.S(8), cy - h / 2, Math.Max(4, Width - Dpi.S(16)), h);
        using (GraphicsPath path = WidgetTheme.Round(track, h / 2))
        using (SolidBrush b = new SolidBrush(p.Night ? Color.FromArgb(56, 255, 255, 255) : Color.FromArgb(120, 40, 60, 80)))
            g.FillPath(b, path);
        int kw = Math.Max(2, KnobX - track.X);
        Rectangle fill = new Rectangle(track.X, track.Y, kw, track.Height);
        if (fill.Width > 2)
            using (GraphicsPath path = WidgetTheme.Round(fill, h / 2))
            using (LinearGradientBrush b = new LinearGradientBrush(fill, Lighten(p.Accent, 0.25f), p.Accent, 90f))
                g.FillPath(b, path);
        int kr = Dpi.S(14);
        Rectangle knob = new Rectangle(KnobX - kr / 2, cy - kr / 2, kr, kr);
        using (GraphicsPath path = WidgetTheme.Round(knob, kr / 2))
        {
            using (LinearGradientBrush b = new LinearGradientBrush(knob, Color.White, Color.FromArgb(226, 232, 240), 90f))
                g.FillPath(b, path);
            using (Pen pen = new Pen(Color.FromArgb(90, 120, 140))) g.DrawPath(pen, path);
        }
    }

    static Color Lighten(Color c, float k) { return Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * k), (int)(c.G + (255 - c.G) * k), (int)(c.B - (c.B) * 0 + (255 - c.B) * k)); }
}

// 统一极简滚动条：只画胶囊滑块，不画轨道底图/箭头，外观与偏好设置右侧滑条一致
class ThinScrollBar : Control
{
    int min, max = 100, large = 10, small = 10, val;
    bool drag, hover;
    int dragOff;
    public event EventHandler ValueChanged;

    public ThinScrollBar()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        TabStop = false;
    }

    public int Minimum { get { return min; } set { min = value; ClampValue(); Invalidate(); } }
    public int Maximum { get { return max; } set { max = Math.Max(min, value); ClampValue(); Invalidate(); } }
    public int LargeChange { get { return large; } set { large = Math.Max(1, value); ClampValue(); Invalidate(); } }
    public int SmallChange { get { return small; } set { small = Math.Max(1, value); Invalidate(); } }
    public int Value
    {
        get { return val; }
        set
        {
            int v = Math.Max(min, Math.Min(MaxValue, value));
            if (v == val) return;
            val = v; Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }
    public int MaxValue { get { return Math.Max(min, max - large + 1); } }
    public bool Scrollable { get { return MaxValue > min; } }
    // 改 Range 后静默复位当前值，不触发 ValueChanged
    public void SetValueSilent(int v) { val = Math.Max(min, Math.Min(MaxValue, v)); Invalidate(); }
    void ClampValue() { if (val < min) val = min; if (val > MaxValue) val = MaxValue; }

    static Color Mix(Color a, Color b, float t)
    {
        t = Math.Max(0f, Math.Min(1f, t));
        return Color.FromArgb(255, (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    static Rectangle ThumbRectIn(Rectangle bounds, int min, int max, int large, int val)
    {
        int maxVal = Math.Max(min, max - large + 1);
        if (maxVal <= min || bounds.Width <= 0 || bounds.Height <= 0) return Rectangle.Empty;
        int top = Dpi.S(4), trackH = Math.Max(1, bounds.Height - Dpi.S(8));
        int total = maxVal - min + large;
        int th = (int)Math.Round(trackH * (double)large / Math.Max(1, total));
        int minTh = Dpi.S(26);
        if (th < minTh) th = minTh;
        if (th > trackH) th = trackH;
        int maxY = Math.Max(0, trackH - th);
        int ty = top + (int)Math.Round(maxY * (double)(val - min) / (maxVal - min));
        int w = Dpi.S(6);
        return new Rectangle(bounds.X + Math.Max(0, bounds.Width - Dpi.S(3) - w), bounds.Y + ty, w, th);
    }

    public Rectangle ThumbRect
    {
        get
        {
            if (!Scrollable) return Rectangle.Empty;
            return ThumbRectIn(new Rectangle(0, 0, Width, Height), min, max, large, val);
        }
    }

    void PaintThumbCore(Graphics g, Rectangle tr, bool active)
    {
        if (tr.Width < 1 || tr.Height < 1) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        IslandPalette.Spec pal = IslandPalette.Current;
        using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(tr.X, tr.Y, tr.Width, tr.Height + 1), Mix(pal.Accent, Color.White, 0.22f), pal.Accent, 90f))
        using (GraphicsPath gp = HubForm.RoundedPath(tr, Math.Max(1, tr.Width / 2)))
        {
            g.FillPath(lb, gp);
            using (Pen bp = new Pen(Color.FromArgb(active ? 72 : 34, 255, 255, 255), Math.Max(1f, Dpi.S(1))))
                g.DrawPath(bp, gp);
        }
    }

    // 供拖动预览层等自绘表面在指定矩形内复用同一套胶囊滑条外观（不擦除底图，只画滑块）
    public void PaintThumbAt(Graphics g, Rectangle bounds, bool active)
    {
        if (!Scrollable) return;
        PaintThumbCore(g, ThumbRectIn(bounds, min, max, large, val), active);
    }

    Rectangle HitArea
    {
        get
        {
            Rectangle r = ThumbRect;
            if (r.IsEmpty) return r;
            int pad = Dpi.S(4);
            return new Rectangle(r.X - pad, r.Y, r.Width + pad * 2, r.Height);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!Scrollable) return;
        PaintThumbCore(e.Graphics, ThumbRect, hover || drag);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Scrollable) return;
        Rectangle tr = ThumbRect;
        if (HitArea.Contains(e.Location))
        {
            drag = true; hover = true;
            dragOff = e.Y - tr.Y;
            Capture = true;
            Invalidate();
            return;
        }
        // 点空白处翻页
        int step = Math.Max(small, large);
        Value = Value + (e.Y < tr.Y ? -step : step);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!Scrollable) return;
        if (drag)
        {
            int top = Dpi.S(4), trackH = Math.Max(1, Height - Dpi.S(8));
            int th = ThumbRect.Height;
            int maxY = Math.Max(1, trackH - th);
            int ty = Math.Max(top, Math.Min(top + maxY, e.Y - dragOff));
            Value = min + (int)Math.Round((MaxValue - min) * (double)(ty - top) / maxY);
            return;
        }
        bool hov = HitArea.Contains(e.Location);
        if (hov != hover)
        {
            hover = hov;
            Cursor = hov ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!drag) return;
        drag = false;
        Capture = false;
        hover = HitArea.Contains(e.Location);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!drag && hover) { hover = false; Invalidate(); }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Scrollable) return;
        Value = Value - (e.Delta > 0 ? small : -small);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}

// 给原生多行 TextBox 加极简胶囊滚动条：隐藏系统滚动条（无灰色轨道/箭头），保留滚轮/拖拽
class ThinTextScroll : Control
{
    readonly TextBoxBase box;
    System.Windows.Forms.Timer timer;
    Rectangle thumb = Rectangle.Empty;
    bool drag, hover, scrollable;
    int dragOff, lastFirst = -1, lastTotal = -1, lastVisible = -1;

    const int EM_LINESCROLL = 0x00B6;
    const int EM_GETLINECOUNT = 0x00BA;
    const int EM_GETFIRSTVISIBLELINE = 0x00CE;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    ThinTextScroll(TextBoxBase b)
    {
        box = b;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = b.BackColor;
        TabStop = false;
        if (box.Parent != null)
        {
            box.Parent.Controls.Add(this);
            Reposition();
            BringToFront();
        }
        box.MouseWheel += delegate(object s, MouseEventArgs e) { OnWheel(e.Delta); };
        box.Resize += delegate { Reposition(); Sync(true); };
        box.LocationChanged += delegate { Reposition(); };
        box.VisibleChanged += delegate { UpdateVisibility(); };
        box.TextChanged += delegate { Sync(true); };
        box.Disposed += delegate { try { Dispose(); } catch { } };
        timer = new System.Windows.Forms.Timer();
        timer.Interval = 120;
        timer.Tick += delegate { FaultGuard.Run("textscroll.sync", delegate { Sync(false); }); };
        timer.Start();
        Sync(true);
    }

    public static ThinTextScroll Attach(TextBoxBase b)
    {
        if (b == null || b.Parent == null) return null;
        ThinTextScroll t = new ThinTextScroll(b);
        b.Tag = (b.Tag == null ? "" : b.Tag + "|") + "thinTextScroll";
        return t;
    }

    public Rectangle ThumbForProbe { get { return thumb; } }
    public bool ScrollableForProbe { get { return scrollable; } }

    void Reposition()
    {
        if (box == null || box.IsDisposed || box.Parent == null || IsDisposed) return;
        int w = Dpi.S(10);
        SetBounds(box.Left + box.Width - w - 1, box.Top + Dpi.S(3), w, Math.Max(0, box.Height - Dpi.S(6)));
        if (BackColor != box.BackColor) BackColor = box.BackColor;
        Invalidate();
    }

    void UpdateVisibility()
    {
        if (box == null || box.IsDisposed) return;
        Reposition();
        Sync(true);
    }

    int LineCount()
    {
        if (box == null || !box.IsHandleCreated) return 0;
        return (int)SendMessage(box.Handle, EM_GETLINECOUNT, IntPtr.Zero, IntPtr.Zero);
    }

    int FirstLine()
    {
        if (box == null || !box.IsHandleCreated) return 0;
        return (int)SendMessage(box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
    }

    int VisibleLines()
    {
        int lh = TextRenderer.MeasureText("测Ag", box.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Height;
        if (lh < 1) lh = box.Font.Height;
        return Math.Max(1, (box.ClientSize.Height - Dpi.S(4)) / Math.Max(1, lh));
    }

    void Sync(bool force)
    {
        if (box == null || box.IsDisposed || IsDisposed) return;
        if (box.Parent == null) { Dispose(); return; }
        if (box.IsHandleCreated && box.FindForm() == null) { Dispose(); return; }
        if (!box.IsHandleCreated || !box.Visible) { if (Visible) Visible = false; return; }
        if (BackColor != box.BackColor) BackColor = box.BackColor;
        int total = LineCount();
        int vis = VisibleLines();
        int first = FirstLine();
        if (!force && total == lastTotal && vis == lastVisible && first == lastFirst) return;
        lastTotal = total; lastVisible = vis; lastFirst = first;
        scrollable = total > vis && total > 1 && Height > 0;
        if (!scrollable)
        {
            thumb = Rectangle.Empty;
            if (Visible) Visible = false;
            return;
        }
        if (!Visible) Visible = true;
        int maxFirst = Math.Max(1, total - vis);
        if (first < 0) first = 0;
        if (first > maxFirst) first = maxFirst;
        int pad = Dpi.S(1);
        int trackH = Math.Max(1, Height - pad * 2);
        int th = (int)Math.Round(trackH * (double)vis / total);
        int minTh = Dpi.S(22);
        if (th < minTh) th = minTh;
        if (th > trackH) th = trackH;
        int maxY = Math.Max(0, trackH - th);
        int ty = pad + (int)Math.Round(maxY * (double)first / maxFirst);
        int tw = Dpi.S(5);
        thumb = new Rectangle(Width - Dpi.S(2) - tw, ty, tw, th);
        Invalidate();
    }

    void ScrollByLines(int lines)
    {
        if (box == null || box.IsDisposed || !box.IsHandleCreated || lines == 0) return;
        SendMessage(box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)lines);
        Sync(true);
    }

    void OnWheel(int delta)
    {
        if (!scrollable || delta == 0) return;
        int lines = delta > 0 ? -3 : 3;
        ScrollByLines(lines);
    }

    Rectangle HitArea
    {
        get
        {
            if (thumb.IsEmpty) return Rectangle.Empty;
            return new Rectangle(thumb.X - Dpi.S(3), thumb.Y, thumb.Width + Dpi.S(6), thumb.Height);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!scrollable || thumb.IsEmpty) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        IslandPalette.Spec pal = IslandPalette.Current;
        bool active = hover || drag;
        using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(thumb.X, thumb.Y, thumb.Width, thumb.Height + 1), ThinColor.Mix(pal.Accent, Color.White, 0.22f), pal.Accent, 90f))
        using (GraphicsPath gp = HubForm.RoundedPath(thumb, Math.Max(1, thumb.Width / 2)))
        {
            g.FillPath(lb, gp);
            using (Pen bp = new Pen(Color.FromArgb(active ? 72 : 34, 255, 255, 255), Math.Max(1f, Dpi.S(1))))
                g.DrawPath(bp, gp);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !scrollable || thumb.IsEmpty) return;
        if (HitArea.Contains(e.Location))
        {
            drag = true; hover = true;
            dragOff = e.Y - thumb.Y;
            Capture = true;
            Invalidate();
            return;
        }
        ScrollByLines(e.Y < thumb.Y ? -lastVisible : lastVisible);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!scrollable) return;
        if (drag)
        {
            int total = lastTotal, vis = lastVisible;
            int maxFirst = Math.Max(1, total - vis);
            int pad = Dpi.S(1);
            int trackH = Math.Max(1, Height - pad * 2);
            int th = thumb.Height;
            int maxY = Math.Max(1, trackH - th);
            int ty = Math.Max(pad, Math.Min(pad + maxY, e.Y - dragOff));
            int target = (int)Math.Round(maxFirst * (double)(ty - pad) / maxY);
            int cur = FirstLine();
            if (target != cur) ScrollByLines(target - cur);
            return;
        }
        bool hov = HitArea.Contains(e.Location);
        if (hov != hover)
        {
            hover = hov;
            Cursor = hov ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!drag) return;
        drag = false;
        Capture = false;
        hover = HitArea.Contains(e.Location);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!drag && hover) { hover = false; Invalidate(); }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        OnWheel(e.Delta);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && timer != null) { try { timer.Stop(); timer.Dispose(); } catch { } timer = null; }
        base.Dispose(disposing);
    }
}

static class ThinColor
{
    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Max(0f, Math.Min(1f, t));
        return Color.FromArgb(255, (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
    }
}

// 把绝对定位子控件的 AutoScroll 容器/表单改成手动滚动 + 极简胶囊滑条：去掉系统自带灰色轨道与箭头
static class ThinAutoScroll
{
    public static ThinScrollBar Convert(ScrollableControl sc)
    {
        if (sc == null) return null;
        int viewW = Math.Max(1, sc.ClientSize.Width);
        int viewH = Math.Max(1, sc.ClientSize.Height);
        int maxBottom = sc.AutoScrollMinSize.Height;
        List<Control> kids = new List<Control>();
        foreach (Control c in sc.Controls) { kids.Add(c); }
        foreach (Control c in kids) if (c.Bottom > maxBottom) maxBottom = c.Bottom;
        sc.AutoScroll = false;
        int contentH = Math.Max(viewH, maxBottom + Dpi.S(6));

        // 独立视口：Chrome 安装自绘标题栏时只会把视口整体下移 40 DIP，不会把滚动内容/滑块一起挪走
        Panel host = new Panel();
        host.BackColor = sc.BackColor;
        host.SetBounds(0, 0, viewW, viewH);
        host.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;

        Panel content = new Panel();
        content.BackColor = sc.BackColor;
        content.Location = Point.Empty;
        content.Size = new Size(viewW, contentH);
        content.SuspendLayout();
        foreach (Control c in kids)
        {
            sc.Controls.Remove(c);
            content.Controls.Add(c);
        }
        content.ResumeLayout(false);
        host.Controls.Add(content);
        content.BringToFront();

        ThinScrollBar bar = new ThinScrollBar();
        bar.SetBounds(viewW - Dpi.S(16), Dpi.S(4), Dpi.S(16), Math.Max(1, viewH - Dpi.S(8)));
        bar.LargeChange = viewH;
        bar.Maximum = Math.Max(1, contentH - 1);
        bar.ValueChanged += delegate { content.Top = -bar.Value; };
        bar.Visible = bar.MaxValue > 0;
        host.Controls.Add(bar);
        bar.BringToFront();
        sc.Controls.Add(host);

        EventHandler sync = delegate
        {
            if (sc.IsDisposed || host.IsDisposed || bar.IsDisposed) return;
            int vh = Math.Max(1, host.ClientSize.Height);
            int vw = Math.Max(1, host.ClientSize.Width);
            content.Width = vw;
            bar.SetBounds(vw - Dpi.S(16), Dpi.S(4), Dpi.S(16), Math.Max(1, vh - Dpi.S(8)));
            int keep = bar.Value;
            bar.LargeChange = vh;
            bar.Maximum = Math.Max(1, content.Height - 1);
            bar.SetValueSilent(Math.Min(keep, bar.MaxValue));
            bar.Visible = bar.MaxValue > 0;
            content.Top = -bar.Value;
            bar.BringToFront();
        };
        host.Resize += sync;
        content.SizeChanged += sync;
        MouseEventHandler wheel = delegate(object s0, MouseEventArgs e0)
        {
            if (bar.MaxValue <= 0) return;
            int step = Math.Max(Dpi.S(36), bar.LargeChange / 3);
            bar.Value = bar.Value + (e0.Delta > 0 ? -step : step);
            content.Top = -bar.Value;
        };
        sc.MouseWheel += wheel;
        host.MouseWheel += wheel;
        content.MouseWheel += wheel;
        foreach (Control c in kids) c.MouseWheel += wheel;
        return bar;
    }
}

// 偏好设置里的极简滑杆：去掉系统 TrackBar 自带的灰色底槽与刻度，暖金细轨 + 圆钮
class ThinTrackSlider : Control
{
    int min, max = 100, val, tick = 1;
    bool drag, hover;
    public event EventHandler ValueChanged;

    public ThinTrackSlider()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Height = Dpi.S(32);
        TabStop = true;
    }

    public int Minimum { get { return min; } set { min = value; Clamp(); Invalidate(); } }
    public int Maximum { get { return max; } set { max = Math.Max(min + 1, value); Clamp(); Invalidate(); } }
    public int TickFrequency { get { return tick; } set { tick = Math.Max(1, value); } }
    public int SmallChange { get; set; }
    public int LargeChange { get; set; }
    public int Value
    {
        get { return val; }
        set
        {
            int v = Math.Max(min, Math.Min(max, value));
            if (v == val) return;
            val = v; Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }
    void Clamp() { if (val < min) val = min; if (val > max) val = max; }

    int KnobX { get { return Dpi.S(10) + (int)Math.Round((Width - Dpi.S(20)) * (double)(val - min) / Math.Max(1, max - min)); } }
    Rectangle KnobRect { get { int r = Dpi.S(7); return new Rectangle(KnobX - r, Height / 2 - r, r * 2, r * 2); } }

    void SetFromX(int x)
    {
        int span = Math.Max(1, Width - Dpi.S(20));
        int raw = min + (int)Math.Round((max - min) * (double)(x - Dpi.S(10)) / span);
        raw = Math.Max(min, Math.Min(max, raw));
        if (tick > 1) raw = min + (int)Math.Round((double)(raw - min) / tick) * tick;
        Value = Math.Max(min, Math.Min(max, raw));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color accent = Theme.Accent;
        int cy = Height / 2;
        int pad = Dpi.S(10);
        int h = Dpi.S(3);
        Rectangle track = new Rectangle(pad, cy - h / 2, Math.Max(4, Width - pad * 2), h);
        using (GraphicsPath p = HubForm.RoundedPath(track, Math.Max(1, h / 2)))
        using (SolidBrush b = new SolidBrush(Theme.Border)) g.FillPath(b, p);
        int kx = KnobX;
        Rectangle fill = new Rectangle(track.X, track.Y, Math.Max(0, kx - track.X), h);
        if (fill.Width > 1)
            using (GraphicsPath p = HubForm.RoundedPath(fill, Math.Max(1, h / 2)))
            using (SolidBrush b = new SolidBrush(accent)) g.FillPath(b, p);
        Rectangle kr = KnobRect;
        using (GraphicsPath kp = HubForm.RoundedPath(kr, kr.Width / 2))
        {
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(26, 40, 30, 20)))
                g.FillEllipse(sh, kr.X - Dpi.S(1), kr.Y + Dpi.S(2), kr.Width + Dpi.S(2), kr.Height + Dpi.S(1));
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillPath(b, kp);
            using (Pen pen = new Pen(accent, (float)Dpi.S(hover || drag ? 2 : 1))) g.DrawPath(pen, kp);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        drag = true; hover = true; Capture = true; Focus();
        SetFromX(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (drag) { SetFromX(e.X); return; }
        Rectangle hr = KnobRect; hr.Inflate(Dpi.S(5), Dpi.S(5));
        bool hov = hr.Contains(e.Location);
        if (hov != hover) { hover = hov; Cursor = hov ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!drag) return;
        drag = false; Capture = false; Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!drag && hover) { hover = false; Invalidate(); }
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int step = (e.Shift ? 5 : 1) * Math.Max(1, tick);
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Value = Math.Max(min, val - step); e.Handled = true; }
        else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Value = Math.Min(max, val + step); e.Handled = true; }
    }
}