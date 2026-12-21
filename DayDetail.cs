using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using DesktopGrids;

// 日历右上：当天详情（背景图 + 排版 + 滚动）
class DayDetailPanel : Control
{
    public DateTime Day = DateTime.Today;
    public List<CalEvent> DayEvents = new List<CalEvent>();
    public string Weather = "";
    public string HistoryCaption = "";
    public WidgetPalette Palette;
    public int Highlight = -1;

    class Block
    {
        public string Text = "";
        public Font Font;
        public Color Color;
        public int Gap;
        public int Indent;
    }

    readonly List<Block> blocks = new List<Block>();
    int scroll, contentH;
    const int PadX = 18, PadY = 16;

    public DayDetailPanel()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    public void SetDay(DateTime day, List<CalEvent> evs, string weather)
    {
        Day = day;
        DayEvents = evs ?? new List<CalEvent>();
        Weather = weather ?? "";
        scroll = 0;
        Build();
        Invalidate();
    }

    public void Refresh2() { Build(); Invalidate(); }

    void Add(string text, Font font, Color color, int gap, int indent)
    {
        if (string.IsNullOrEmpty(text)) return;
        Block b = new Block();
        b.Text = text; b.Font = font; b.Color = color; b.Gap = gap; b.Indent = indent;
        blocks.Add(b);
    }

    void Build()
    {
        blocks.Clear();
        WidgetPalette p = Palette ?? WidgetTheme.Get("cloud");
        Color ink = p.ListText;
        Color soft = Color.FromArgb(150, ink);
        string[] wd = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
        Add(Day.ToString("M月d日"), new Font("Microsoft YaHei", 20f, FontStyle.Bold), ink, 0, 0);
        Add(Day.ToString("yyyy") + " · " + wd[(int)Day.DayOfWeek], new Font("Microsoft YaHei", 9f), soft, 2, 2);

        if (DayEvents.Count == 0)
            Add(I18n.T("calNoEvent"), new Font("Microsoft YaHei", 12f, FontStyle.Bold), ink, 12, 0);

        for (int i = 0; i < DayEvents.Count; i++)
        {
            CalEvent ev = DayEvents[i];
            Color title = (i == Highlight) ? p.Accent : ink;
            Add(ev.Name, new Font("Microsoft YaHei", 13f, FontStyle.Bold), title, i == 0 ? 12 : 10, 0);
            Add(ev.Type, new Font("Microsoft YaHei", 8.5f), soft, 1, 2);
            if (!string.IsNullOrEmpty(ev.Desc))
                Add(ev.Desc, new Font("Microsoft YaHei", 9.5f), ink, 6, 2);
            if (!string.IsNullOrEmpty(ev.Advice))
                Add(I18n.T("calDetailAdvice") + "：" + ev.Advice, new Font("Microsoft YaHei", 9f), soft, 5, 2);
        }

        if (!string.IsNullOrEmpty(Weather))
            Add(I18n.T("calDetailWeather") + "：" + Weather, new Font("Microsoft YaHei", 9f), soft, 10, 0);

        List<HistoryItem> hs = CalendarData.HistoryOf(Day);
        Add(I18n.T("calHistory"), new Font("Microsoft YaHei", 9f, FontStyle.Bold), p.Accent, 12, 0);
        if (hs.Count == 0) Add("· " + I18n.T("calHistoryNone"), new Font("Microsoft YaHei", 9f), soft, 4, 2);
        else for (int i = 0; i < hs.Count; i++)
            Add("· " + hs[i].Year + "  " + hs[i].Text, new Font("Microsoft YaHei", 9f), ink, 4, 2);
    }

    int TextWidth { get { return Math.Max(40, Width - PadX * 2 - (contentH > Height ? 8 : 0)); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        Rectangle r = ClientRectangle;

        DayArt.Paint(g, r, Day, DayEvents, WallCalendar.Memorial);

        WidgetPalette p = Palette ?? WidgetTheme.Get("cloud");
        using (SolidBrush veil = new SolidBrush(Color.FromArgb(WallCalendar.Memorial ? 198 : 146, 252, 250, 246)))
            g.FillRectangle(veil, r);

        // 顶部强调线
        using (Pen pen = new Pen(Color.FromArgb(120, p.Accent), 2f))
            g.DrawLine(pen, PadX, PadY + 2, PadX + 28, PadY + 2);

        int y = PadY + 12 - scroll;
        foreach (Block b in blocks)
        {
            y += b.Gap;
            int w = TextWidth - b.Indent;
            Size sz = TextRenderer.MeasureText(g, b.Text, b.Font, new Size(w, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            if (y + sz.Height >= 0 && y <= Height)
                TextRenderer.DrawText(g, b.Text, b.Font, new Rectangle(PadX + b.Indent, y, w, sz.Height), b.Color,
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            y += sz.Height;
        }
        contentH = y + scroll + PadY;

        if (contentH > Height)
        {
            int trackW = 6, x = Width - trackW - 3;
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(26, 0, 0, 0)))
                g.FillRectangle(tb, x, 6, trackW, Height - 12);
            int thumbH = Math.Max(28, (Height - 12) * Height / contentH);
            int maxScroll = contentH - Height;
            int ty = 6 + (int)((Height - 12 - thumbH) * (scroll / (float)Math.Max(1, maxScroll)));
            using (SolidBrush th = new SolidBrush(Color.FromArgb(120, 70, 80, 92)))
                g.FillRectangle(th, x, ty, trackW, thumbH);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (contentH <= Height) return;
        scroll = Math.Max(0, Math.Min(contentH - Height, scroll - e.Delta / 3));
        Invalidate();
        base.OnMouseWheel(e);
    }
}

// 当日背景插画：按季节与节日生成，离线、无外部资源
static class DayArt
{
    public static void Paint(Graphics g, Rectangle r, DateTime day, List<CalEvent> events, bool memorial)
    {
        if (r.Width < 10 || r.Height < 10) return;
        int season = day.Month >= 3 && day.Month <= 5 ? 0 : day.Month >= 6 && day.Month <= 8 ? 1 : day.Month >= 9 && day.Month <= 11 ? 2 : 3;
        Color top, bottom, hill, accent;
        switch (season)
        {
            case 0: top = Color.FromArgb(255, 208, 218); bottom = Color.FromArgb(190, 222, 188); hill = Color.FromArgb(138, 178, 132); accent = Color.FromArgb(224, 118, 148); break;
            case 1: top = Color.FromArgb(184, 226, 236); bottom = Color.FromArgb(150, 204, 184); hill = Color.FromArgb(84, 146, 124); accent = Color.FromArgb(46, 124, 104); break;
            case 2: top = Color.FromArgb(255, 220, 178); bottom = Color.FromArgb(226, 178, 124); hill = Color.FromArgb(186, 128, 72); accent = Color.FromArgb(190, 94, 40); break;
            default: top = Color.FromArgb(212, 226, 244); bottom = Color.FromArgb(178, 194, 218); hill = Color.FromArgb(132, 152, 178); accent = Color.FromArgb(96, 126, 166); break;
        }
        if (memorial) { top = Gray(top); bottom = Gray(bottom); hill = Gray(hill); accent = Gray(accent); }

        using (LinearGradientBrush bg = new LinearGradientBrush(r, top, bottom, 90f)) g.FillRectangle(bg, r);

        // 光源
        int cx = r.Right - r.Width / 4, cy = r.Y + r.Height / 5;
        int rad = Math.Max(24, r.Width / 7);
        using (GraphicsPath gp = new GraphicsPath())
        {
            gp.AddEllipse(cx - rad, cy - rad, rad * 2, rad * 2);
            using (PathGradientBrush pb = new PathGradientBrush(gp))
            {
                pb.CenterColor = Color.FromArgb(memorial ? 150 : 205, 255, 255, 255);
                pb.SurroundColors = new Color[] { Color.FromArgb(0, 255, 255, 255) };
                g.FillPath(pb, gp);
            }
        }

        // 远山
        using (GraphicsPath hillPath = new GraphicsPath())
        {
            hillPath.AddBezier(r.X, r.Bottom, r.X + r.Width / 4, r.Bottom - r.Height / 3,
                r.X + r.Width / 2, r.Bottom - r.Height / 8, r.Right, r.Bottom - r.Height / 4);
            hillPath.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            hillPath.CloseFigure();
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(105, hill))) g.FillPath(hb, hillPath);
        }
        using (GraphicsPath hill2 = new GraphicsPath())
        {
            hill2.AddBezier(r.X, r.Bottom, r.X + r.Width / 3, r.Bottom - r.Height / 6,
                r.X + r.Width * 2 / 3, r.Bottom - r.Height / 3, r.Right, r.Bottom - r.Height / 7);
            hill2.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            hill2.CloseFigure();
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(72, hill))) g.FillPath(hb, hill2);
        }

        // 季节元素
        Random rnd = new Random(day.DayOfYear * 97 + day.Year);
        int n = Math.Max(14, r.Width / 14);
        for (int i = 0; i < n; i++)
        {
            int x = rnd.Next(r.X, r.Right), y = rnd.Next(r.Y, r.Bottom - r.Height / 6);
            int s = rnd.Next(3, 7);
            Color c = Color.FromArgb(rnd.Next(70, 150), accent);
            if (memorial) c = Color.FromArgb(120, 200, 200, 200);
            using (SolidBrush b = new SolidBrush(c))
            {
                if (season == 0) g.FillEllipse(b, x, y, s + 2, s);           // 花瓣
                else if (season == 2) g.FillEllipse(b, x, y, s + 3, s);       // 落叶
                else if (season == 3) g.FillEllipse(b, x, y, s, s);           // 雪点
                else g.FillEllipse(b, x, y, 2, 2);                            // 萤火
            }
        }

        // 节日点缀
        string names = "";
        foreach (CalEvent ev in events) names += ev.Name;
        if (names.Contains("公祭")) Chrysanthemum(g, r);
        else if (names.Contains("春节") || names.Contains("元宵")) Lanterns(g, r);
        else if (names.Contains("中秋")) Moon(g, r);
        else if (names.Contains("国庆")) Ribbon(g, r, Color.FromArgb(196, 62, 52));
        else if (names.Contains("端午")) Ribbon(g, r, Color.FromArgb(70, 132, 96));
    }

    static void Lanterns(Graphics g, Rectangle r)
    {
        for (int i = 0; i < 3; i++)
        {
            int x = r.Right - 40 - i * 34, y = r.Y + 18 + (i % 2) * 12;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 196, 58, 48)))
                g.FillEllipse(b, x, y, 18, 22);
            using (Pen p = new Pen(Color.FromArgb(120, 160, 40, 34)))
                g.DrawLine(p, x + 9, y - 6, x + 9, y);
        }
    }

    static void Moon(Graphics g, Rectangle r)
    {
        int d = Math.Max(30, r.Width / 8);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 250, 240, 214)))
            g.FillEllipse(b, r.Right - d - 24, r.Y + 16, d, d);
    }

    static void Ribbon(Graphics g, Rectangle r, Color c)
    {
        using (Pen p = new Pen(Color.FromArgb(120, c), 3f))
            g.DrawArc(p, r.Right - 90, r.Y + 10, 54, 54, 200, 140);
    }

    static void Chrysanthemum(Graphics g, Rectangle r)
    {
        int cx = r.Right - 54, cy = r.Y + 40;
        using (Pen p = new Pen(Color.FromArgb(150, 240, 240, 240), 2f))
            for (int i = 0; i < 12; i++)
            {
                double a = Math.PI * 2 * i / 12;
                g.DrawLine(p, cx, cy, cx + (int)(Math.Cos(a) * 16), cy + (int)(Math.Sin(a) * 16));
            }
        using (SolidBrush b = new SolidBrush(Color.FromArgb(180, 250, 250, 250)))
            g.FillEllipse(b, cx - 5, cy - 5, 10, 10);
    }

    static Color Gray(Color c)
    {
        int v = (int)(c.R * 0.299 + c.G * 0.587 + c.B * 0.114);
        return Color.FromArgb(c.A, v, v, v);
    }
}

// 上下比例拖动条
class SplitBar : Control
{
    public double Ratio = 0.56;      // 上半占比
    public event EventHandler RatioChanged;
    bool drag;
    int startY;
    double startRatio;

    public SplitBar()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        Height = Dpi.S(14);
        Cursor = Cursors.SizeNS;
        BackColor = Color.Transparent;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { drag = true; startY = Cursor.Position.Y; startRatio = Ratio; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!drag) return;
        Control p = Parent;
        if (p == null) return;
        int span = Math.Max(40, p.ClientSize.Height - Dpi.S(34) * 2);
        double r = startRatio + (Cursor.Position.Y - startY) / (double)span;
        Ratio = Math.Max(0.30, Math.Min(0.80, r));
        if (RatioChanged != null) RatioChanged(this, EventArgs.Empty);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { drag = false; base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int cy = Height / 2;
        Rectangle pill = new Rectangle(Dpi.S(6), cy - Dpi.S(4), Width - Dpi.S(12), Dpi.S(8));
        using (GraphicsPath path = WidgetTheme.Round(pill, Dpi.S(4)))
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 255, 255, 255))) g.FillPath(b, path);
            using (Pen pen = new Pen(Color.FromArgb(90, 120, 130, 144))) g.DrawPath(pen, path);
        }
        int cx = Width / 2;
        using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 90, 100, 112)))
        {
            g.FillEllipse(b, cx - 14, cy - 1, 3, 3);
            g.FillEllipse(b, cx - 1, cy - 1, 3, 3);
            g.FillEllipse(b, cx + 12, cy - 1, 3, 3);
        }
    }
}