using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using DesktopGrids;

// 日历天气：按选中日期构建当日天气快照（分时段 / 防护建议 / 紫外线 / 空气质量）
class DayWeatherHour
{
    public string TimeLabel = "";
    public string Glyph = "";
    public string Temp = "";
    public int Precip;
    public bool IsNow;
}

class DayWeatherInfo
{
    public DateTime Date;
    public bool Available;
    public bool IsToday;
    public string Glyph = "☀";
    public string Text = "";
    public string Temp = "";
    public double Hi = -999, Lo = -999;
    public bool HasHourly;
    public List<DayWeatherHour> Hours = new List<DayWeatherHour>();
    public bool Rainy;
    public bool SunProtect;
    public string AdviceValue = "";
    public string AdviceSub = "";
    public bool HasUv;
    public double UvShown = -1;
    public double UvMax = -1;
    public string UvKey = "";
    public bool HasAqi;
    public int Aqi = -1;
    public int Pm25 = -1;
    public string AqiKey = "";
    public string City = "";
}

static class CalendarWeather
{
    static string Num(double v) { return Math.Round(v).ToString("0", System.Globalization.CultureInfo.InvariantCulture); }
    static string Deg(double v) { return Num(v) + "°"; }

    static CsDay FindDay(CsWeatherInfo w, DateTime date)
    {
        if (w == null || w.Daily == null) return null;
        foreach (CsDay d in w.Daily)
            if (d.Date.Date == date.Date) return d;
        return null;
    }

    public static DayWeatherInfo Build(CsWeatherInfo w, DateTime day)
    {
        DateTime date = day.Date;
        DateTime today = DateTime.Today;
        DayWeatherInfo info = new DayWeatherInfo();
        info.Date = date;
        info.IsToday = date == today;
        if (w == null) return info;
        // 仅当天及未来 7 天提供天气联动；历史日期不借用今日天气
        if (date < today || date > today.AddDays(7)) return info;
        CsDay d = FindDay(w, date);
        if (!info.IsToday && d == null) return info;
        info.Available = true;
        info.City = w.City ?? "";
        if (info.IsToday)
        {
            info.Glyph = string.IsNullOrEmpty(w.Glyph) ? (d != null ? d.Glyph : "☀") : w.Glyph;
            info.Text = w.Text ?? "";
            info.Temp = w.Temp ?? "";
            if (d != null) { info.Hi = d.Hi; info.Lo = d.Lo; }
        }
        else
        {
            info.Glyph = d.Glyph;
            info.Text = CsWeather.TextFor(d.Code);
            info.Hi = d.Hi; info.Lo = d.Lo;
            info.Temp = Deg(d.Hi) + " / " + Deg(d.Lo);
        }
        // 防护建议（与灵动岛一致）
        info.Rainy = IslandForm.WeatherRainLikelyDay(w, d, info.IsToday);
        info.SunProtect = !info.Rainy && IslandForm.SunUmbrellaRecommendedDay(w, d, info.IsToday);
        info.AdviceValue = I18n.T(info.Rainy ? "islandAdviceUmbrellaRain" : (info.SunProtect ? "islandAdviceUmbrellaSun" : "islandAdviceUmbrellaNone"));
        info.AdviceSub = I18n.T(info.Rainy ? "islandAdviceUmbrellaRainSub" : (info.SunProtect ? "islandAdviceUmbrellaSunSub" : "islandAdviceUmbrellaNoneSub"));
        // 紫外线（今天实时 + 今日最高；未来日取当日最高）
        if (info.IsToday)
        {
            double uvShow = w.Uv >= 0 ? w.Uv : w.UvMax;
            double uvMax = w.UvMax >= 0 ? w.UvMax : (d != null ? d.UvMax : -1);
            if (uvShow >= 0)
            {
                info.HasUv = true;
                info.UvShown = uvShow;
                info.UvMax = uvMax;
                info.UvKey = IslandForm.UvLevelKey(uvShow);
            }
        }
        else if (d != null && d.UvMax >= 0)
        {
            info.HasUv = true;
            info.UvShown = d.UvMax;
            info.UvMax = d.UvMax;
            info.UvKey = IslandForm.UvLevelKey(d.UvMax);
        }
        // 空气质量（今天取实时 current；未来日取当日小时最大值聚合；无数据则暂无）
        if (info.IsToday)
        {
            if (w.Aqi >= 0)
            {
                info.HasAqi = true;
                info.Aqi = w.Aqi;
                info.Pm25 = w.Pm25;
                info.AqiKey = IslandForm.AqiLevelKey(w.Aqi);
            }
        }
        else if (d != null && d.Aqi >= 0)
        {
            info.HasAqi = true;
            info.Aqi = d.Aqi;
            info.Pm25 = d.Pm25;
            info.AqiKey = IslandForm.AqiLevelKey(d.Aqi);
        }
        // 分时段：每 3 小时一格（00/03/06/.../21），只取所选日期
        if (w.Hourly != null)
        {
            int[] marks = { 0, 3, 6, 9, 12, 15, 18, 21 };
            int nowH = DateTime.Now.Hour;
            for (int k = 0; k < marks.Length; k++)
            {
                int target = marks[k];
                CsHour hit = null;
                for (int i = 0; i < w.Hourly.Count; i++)
                {
                    CsHour h = w.Hourly[i];
                    if (h.Time.Date == date && h.Time.Hour == target) { hit = h; break; }
                }
                if (hit == null) continue;
                DayWeatherHour dh = new DayWeatherHour();
                dh.TimeLabel = target.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + ":00";
                dh.Glyph = string.IsNullOrEmpty(hit.Glyph) ? "☀" : hit.Glyph;
                dh.Temp = hit.Temp;
                dh.Precip = hit.Precip;
                dh.IsNow = info.IsToday && nowH >= target && nowH < target + 3;
                info.Hours.Add(dh);
            }
            info.HasHourly = info.Hours.Count > 0;
        }
        return info;
    }
}

// 日历右上：当日天气预报卡片绘制
static class CalendarWeatherPaint
{
    public static int BlockHeight() { return Dpi.S(164); }

    public static void DrawGlyph(Graphics g, string glyph, RectangleF r, float px, Color color)
    {
        if (string.IsNullOrEmpty(glyph)) glyph = "☀";
        using (Font f = new Font("Segoe UI Symbol", px, FontStyle.Regular, GraphicsUnit.Pixel))
        using (SolidBrush b = new SolidBrush(color))
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString(glyph, f, b, r, sf);
    }

    static Color AdviceColor(DayWeatherInfo wi)
    {
        if (wi.Rainy) return Color.FromArgb(58, 132, 210);
        if (wi.SunProtect) return Color.FromArgb(230, 140, 40);
        return Color.FromArgb(58, 162, 128);
    }

    static Color UvColor(string key)
    {
        switch (key)
        {
            case "low": return Color.FromArgb(58, 168, 112);
            case "moderate": return Color.FromArgb(214, 158, 40);
            case "high": return Color.FromArgb(232, 124, 44);
            case "veryhigh": return Color.FromArgb(220, 68, 64);
            case "extreme": return Color.FromArgb(146, 72, 190);
            default: return Color.FromArgb(150, 150, 150);
        }
    }

    static Color AqiColor(string key)
    {
        switch (key)
        {
            case "excellent": return Color.FromArgb(48, 164, 112);
            case "good": return Color.FromArgb(126, 170, 62);
            case "light": return Color.FromArgb(220, 160, 48);
            case "moderate": return Color.FromArgb(226, 110, 56);
            case "heavy": return Color.FromArgb(196, 64, 90);
            case "severe": return Color.FromArgb(132, 62, 138);
            default: return Color.FromArgb(150, 150, 150);
        }
    }

    public static void Paint(Graphics g, Rectangle r, DayWeatherInfo wi, WidgetPalette p)
    {
        if (r.Width < 60 || r.Height < 30) return;
        if (wi == null) wi = new DayWeatherInfo();
        Color accent = p.Accent;
        using (GraphicsPath path = WidgetTheme.Round(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), Dpi.S(12)))
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(232, 255, 255, 255)))
                g.FillPath(bg, path);
            using (Pen pen = new Pen(Color.FromArgb(46, accent), 1f))
                g.DrawPath(pen, path);
        }
        int pad = Dpi.S(10);
        Rectangle inner = new Rectangle(r.X + pad, r.Y + pad, r.Width - pad * 2, r.Height - pad * 2);
        Color ink = p.ListText;
        Color soft = Color.FromArgb(150, ink);
        if (!wi.Available)
        {
            using (Font f = new Font("Microsoft YaHei", Dpi.S(12), FontStyle.Regular, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, I18n.T("calWeatherNoData"), f, inner, soft,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return;
        }

        int topH = Dpi.S(20);
        int gap1 = Dpi.S(5);
        int hourH = Dpi.S(60);
        int gap2 = Dpi.S(6);
        int metH = inner.Height - topH - gap1 - hourH - gap2;

        // 顶部：图标 + 天气 + 温度 / 当天高低温
        Rectangle topR = new Rectangle(inner.X, inner.Y, inner.Width, topH);
        RectangleF glyphR = new RectangleF(topR.X, topR.Y, Dpi.S(22), topH);
        DrawGlyph(g, wi.Glyph, glyphR, Dpi.S(18), Color.FromArgb(68, 104, 146));
        using (Font condF = new Font("Microsoft YaHei", Dpi.S(12), FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font tempF = new Font("Microsoft YaHei", Dpi.S(14), FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font hiF = new Font("Microsoft YaHei", Dpi.S(11), FontStyle.Bold, GraphicsUnit.Pixel))
        {
            string cond = string.IsNullOrEmpty(wi.Text) ? "" : wi.Text;
            int condX = topR.X + Dpi.S(24);
            int condW = wi.IsToday ? Dpi.S(44) : Dpi.S(120);
            TextRenderer.DrawText(g, cond, condF, new Rectangle(condX, topR.Y, condW, topH), ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            string temp = wi.IsToday ? wi.Temp : "";
            if (!string.IsNullOrEmpty(temp))
                TextRenderer.DrawText(g, temp, tempF, new Rectangle(condX + Dpi.S(48), topR.Y, Dpi.S(64), topH), Color.FromArgb(52, 88, 132),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            string right = "";
            if (wi.IsToday)
            {
                if (wi.Hi > -900 && wi.Lo > -900)
                    right = I18n.F("calWeatherHiLoFmt", Math.Round(wi.Hi).ToString("0") + "°", Math.Round(wi.Lo).ToString("0") + "°");
            }
            else
            {
                right = (Math.Round(wi.Hi).ToString("0") + "° / " + Math.Round(wi.Lo).ToString("0") + "°");
            }
            if (!string.IsNullOrEmpty(right))
                TextRenderer.DrawText(g, right, hiF, new Rectangle(topR.X + Dpi.S(150), topR.Y, Math.Max(Dpi.S(40), topR.Width - Dpi.S(150)), topH), ink,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        // 分时段 8 格
        Rectangle hr = new Rectangle(inner.X, inner.Y + topH + gap1, inner.Width, hourH);
        if (!wi.HasHourly)
        {
            using (Font f = new Font("Microsoft YaHei", Dpi.S(11), FontStyle.Regular, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, I18n.T("calWeatherHourlyNoData"), f, hr, soft,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        else
        {
            int n = wi.Hours.Count;
            int gap = Dpi.S(4);
            int tw = Math.Max(Dpi.S(28), (hr.Width - gap * (n - 1)) / Math.Max(1, n));
            int totalW = tw * n + gap * (n - 1);
            int sx = hr.X + Math.Max(0, (hr.Width - totalW) / 2);
            using (Font timeF = new Font("Microsoft YaHei", Dpi.S(9), FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font tempF = new Font("Microsoft YaHei", Dpi.S(11), FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font rainF = new Font("Microsoft YaHei", Dpi.S(9), FontStyle.Regular, GraphicsUnit.Pixel))
            {
                for (int i = 0; i < n; i++)
                {
                    DayWeatherHour dh = wi.Hours[i];
                    Rectangle tile = new Rectangle(sx + i * (tw + gap), hr.Y, tw, hr.Height);
                    using (GraphicsPath tp = WidgetTheme.Round(tile, Dpi.S(7)))
                    {
                        using (SolidBrush tb = new SolidBrush(dh.IsNow ? Color.FromArgb(34, 70, 118, 196) : Color.FromArgb(18, 70, 110, 160)))
                            g.FillPath(tb, tp);
                        if (dh.IsNow)
                            using (Pen tpen = new Pen(Color.FromArgb(120, 70, 118, 196), 1f)) g.DrawPath(tpen, tp);
                    }
                    Color timeC = dh.IsNow ? Color.FromArgb(46, 94, 168) : soft;
                    TextRenderer.DrawText(g, dh.TimeLabel, timeF, new Rectangle(tile.X, tile.Y + Dpi.S(2), tile.Width, Dpi.S(13)), timeC,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    DrawGlyph(g, dh.Glyph, new RectangleF(tile.X, tile.Y + Dpi.S(14), tile.Width, Dpi.S(19)), Dpi.S(16), Color.FromArgb(70, 104, 146));
                    TextRenderer.DrawText(g, dh.Temp, tempF, new Rectangle(tile.X, tile.Y + Dpi.S(31), tile.Width, Dpi.S(15)), ink,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    if (dh.Precip > 0)
                        TextRenderer.DrawText(g, dh.Precip.ToString() + "%", rainF, new Rectangle(tile.X, tile.Y + Dpi.S(46), tile.Width, Dpi.S(13)), Color.FromArgb(68, 128, 202),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }
        }

        // 底部三列：防护建议 / 紫外线 / 空气质量
        Rectangle mr = new Rectangle(inner.X, hr.Bottom + gap2, inner.Width, metH);
        int colW = mr.Width / 3;
        using (Pen sep = new Pen(Color.FromArgb(24, accent), 1f))
        {
            g.DrawLine(sep, mr.X + colW, mr.Y + Dpi.S(2), mr.X + colW, mr.Bottom - Dpi.S(2));
            g.DrawLine(sep, mr.X + colW * 2, mr.Y + Dpi.S(2), mr.X + colW * 2, mr.Bottom - Dpi.S(2));
        }
        string uvVal = wi.HasUv
            ? I18n.F("islandAdviceUvValueFmt", Math.Round(wi.UvShown).ToString("0"), I18n.T("islandAdviceUv_" + wi.UvKey))
            : I18n.T("islandAdviceNoData");
        string uvSub = wi.HasUv && wi.UvMax >= 0
            ? I18n.F(wi.IsToday ? "islandAdviceUvMaxFmt" : "calWeatherUvMaxFmt", Math.Round(wi.UvMax).ToString("0"))
            : "";
        string aqiVal = wi.HasAqi
            ? I18n.F("islandAdviceAqiValueFmt", I18n.T("islandAdviceAqi_" + wi.AqiKey), wi.Aqi.ToString())
            : I18n.T("islandAdviceNoData");
        string aqiSub = (wi.HasAqi && wi.Pm25 >= 0) ? I18n.F("islandAdvicePmFmt", wi.Pm25.ToString()) : "";
        DrawMetric(g, new Rectangle(mr.X, mr.Y, colW - Dpi.S(6), mr.Height),
            I18n.T("islandAdviceUmbrellaTitle"), wi.AdviceValue, wi.AdviceSub,
            AdviceColor(wi), ink, soft);
        DrawMetric(g, new Rectangle(mr.X + colW + Dpi.S(6), mr.Y, colW - Dpi.S(12), mr.Height),
            I18n.T("islandAdviceUvTitle"), uvVal, uvSub,
            wi.HasUv ? UvColor(wi.UvKey) : Color.FromArgb(150, 150, 150), ink, soft);
        DrawMetric(g, new Rectangle(mr.X + colW * 2 + Dpi.S(6), mr.Y, colW - Dpi.S(6), mr.Height),
            I18n.T("islandAdviceAirTitle"), aqiVal, aqiSub,
            wi.HasAqi ? AqiColor(wi.AqiKey) : Color.FromArgb(150, 150, 150), ink, soft);
    }

    static void DrawMetric(Graphics g, Rectangle r, string title, string value, string sub, Color tint, Color ink, Color soft)
    {
        using (SolidBrush dot = new SolidBrush(tint))
            g.FillEllipse(dot, r.X, r.Y + Dpi.S(4), Dpi.S(6), Dpi.S(6));
        using (Font titleF = new Font("Microsoft YaHei", Dpi.S(9), FontStyle.Regular, GraphicsUnit.Pixel))
        using (Font valF = new Font("Microsoft YaHei", Dpi.S(12), FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font subF = new Font("Microsoft YaHei", Dpi.S(9), FontStyle.Regular, GraphicsUnit.Pixel))
        {
            TextRenderer.DrawText(g, title, titleF, new Rectangle(r.X + Dpi.S(10), r.Y, r.Width - Dpi.S(10), Dpi.S(15)), soft,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, value, valF, new Rectangle(r.X + Dpi.S(10), r.Y + Dpi.S(16), r.Width - Dpi.S(10), Dpi.S(18)), ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            if (!string.IsNullOrEmpty(sub))
                TextRenderer.DrawText(g, sub, subF, new Rectangle(r.X + Dpi.S(10), r.Y + Dpi.S(35), r.Width - Dpi.S(10), Dpi.S(15)), soft,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }
}

// 日历右上：当天详情（背景图 + 排版 + 滚动）
class DayDetailPanel : Control
{
    public DateTime Day = DateTime.Today;
    public List<CalEvent> DayEvents = new List<CalEvent>();
    public string Weather = "";
    public DayWeatherInfo WeatherInfo;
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
        public string Kind = "";
        public int FixedH;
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

    public void SetDay(DateTime day, List<CalEvent> evs, DayWeatherInfo weather)
    {
        Day = day;
        DayEvents = evs ?? new List<CalEvent>();
        WeatherInfo = weather;
        Weather = "";
        scroll = 0;
        Build();
        Invalidate();
    }

    public void SetDay(DateTime day, List<CalEvent> evs, string weather)
    {
        Day = day;
        DayEvents = evs ?? new List<CalEvent>();
        WeatherInfo = null;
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
        if (WeatherInfo != null)
        {
            Block wb = new Block();
            wb.Kind = "weather";
            wb.Gap = 10;
            wb.Indent = 0;
            wb.FixedH = CalendarWeatherPaint.BlockHeight();
            blocks.Add(wb);
            // 该日天气卡片已替代旧的一行天气文本
            Weather = "";
        }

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
            if (b.Kind == "weather")
            {
                if (y + b.FixedH >= 0 && y <= Height)
                    CalendarWeatherPaint.Paint(g, new Rectangle(PadX + b.Indent, y, w, b.FixedH), WeatherInfo, p);
                y += b.FixedH;
                continue;
            }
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