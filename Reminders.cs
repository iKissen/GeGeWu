using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Media;
using System.Text;
using System.Windows.Forms;
using DesktopGrids;

// 待办提醒：一条待办 = 标题 + 日期时间 + 重复方式（仅一次/每天/工作日）+ 启用
class ReminderItem
{
    public string Id = "";
    public string Title = "";
    public long Ticks;
    public int Repeat;          // 0 一次 / 1 每天 / 2 工作日
    public bool Enabled = true;
    public long LastFired;
}

static class Reminders
{
    static List<ReminderItem> items;
    static Timer timer;
    static bool started;
    const char Sep = '\u0001';

    public static List<ReminderItem> Items { get { Ensure(); return items; } }

    static void Ensure()
    {
        if (items != null) return;
        items = new List<ReminderItem>();
        try
        {
            foreach (string raw in GgDb.GetList("events"))
            {
                string[] a = raw.Split(Sep);
                if (a.Length < 6) continue;
                ReminderItem r = new ReminderItem();
                r.Id = a[0]; r.Title = a[1];
                long.TryParse(a[2], out r.Ticks);
                int.TryParse(a[3], out r.Repeat);
                r.Enabled = a[4] != "0";
                long.TryParse(a[5], out r.LastFired);
                if (r.Ticks > 0) items.Add(r);
            }
        }
        catch { }
        Sort();
    }

    static void Sort() { items.Sort(delegate(ReminderItem x, ReminderItem y) { return x.Ticks.CompareTo(y.Ticks); }); }

    public static void Save()
    {
        Ensure();
        List<string> list = new List<string>();
        foreach (ReminderItem r in items)
            list.Add(r.Id + Sep.ToString() + r.Title + Sep + r.Ticks + Sep + r.Repeat + Sep + (r.Enabled ? "1" : "0") + Sep + r.LastFired);
        try { GgDb.SetList("events", list); } catch { }
    }

    public static void Add(ReminderItem r)
    {
        Ensure();
        if (string.IsNullOrEmpty(r.Id)) r.Id = Guid.NewGuid().ToString("N");
        items.Add(r); Sort(); Save();
    }

    public static void Update(ReminderItem r) { Save(); Sort(); }

    public static void Remove(string id)
    {
        Ensure();
        items.RemoveAll(delegate(ReminderItem r) { return r.Id == id; });
        Save();
    }

    public static void Start()
    {
        if (!AppData.EventsEnabled || started) return;
        started = true;
        timer = new Timer();
        timer.Interval = 30000;
        timer.Tick += delegate { FaultGuard.Run("reminder.tick", Tick); };
        timer.Start();
        try { Tick(); } catch { }
    }

    public static void Stop()
    {
        started = false;
        if (timer != null) { try { timer.Stop(); timer.Dispose(); } catch { } timer = null; }
    }

    public static void Reload() { items = null; Ensure(); }

    // 今日未处理待办数（用于传书左栏待办图标红角标）
    public static int TodayOpenCount()
    {
        int n = 0;
        DateTime now = DateTime.Now;
        bool wknd = now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday;
        foreach (ReminderItem r in Items)
        {
            if (!r.Enabled) continue;
            DateTime due = new DateTime(r.Ticks);
            bool occurs = r.Repeat == 1 || (r.Repeat == 2 && !wknd) || (r.Repeat == 0 && due.Date == now.Date);
            if (!occurs) continue;
            DateTime fired = r.LastFired > 0 ? new DateTime(r.LastFired) : DateTime.MinValue;
            if (fired.Date != now.Date) n++;
        }
        return n;
    }

    static void Tick()
    {
        if (!AppData.EventsEnabled) return;
        if (TrayApp.IsGameDndActive) return;   // 游戏 / 全屏免打扰：待办顺延到退出后再提醒
        long now = DateTime.Now.Ticks;
        bool changed = false;
        foreach (ReminderItem r in Items.ToArray())
        {
            if (!r.Enabled) continue;
            DateTime t = new DateTime(r.Ticks);
            if (r.Repeat == 0)
            {
                if (now >= r.Ticks && r.LastFired < r.Ticks)
                {
                    Fire(r);
                    r.Enabled = false; r.LastFired = now; changed = true;
                }
                continue;
            }
            if (r.Repeat == 2 && (DateTime.Today.DayOfWeek == DayOfWeek.Saturday || DateTime.Today.DayOfWeek == DayOfWeek.Sunday))
                continue;
            DateTime occ = DateTime.Today.Add(t.TimeOfDay);
            if (now < occ.Ticks) continue;
            if (r.LastFired >= occ.Ticks) continue;
            if (now - occ.Ticks > TimeSpan.TicksPerHour * 12)
            {
                r.LastFired = occ.Ticks; changed = true; continue;
            }
            Fire(r);
            r.LastFired = occ.Ticks; changed = true;
        }
        if (changed) Save();
    }

    static void Fire(ReminderItem r)
    {
        if (TrayApp.IsGameDndActive) return;
        try
        {
            if (TrayApp.Current != null) TrayApp.Current.ShowToast(I18n.T("eventTitle"), r.Title);
            SystemSounds.Exclamation.Play();
        }
        catch { }
    }

    public static string RepeatText(int repeat)
    {
        if (repeat == 1) return I18n.T("eventRepeatDaily");
        if (repeat == 2) return I18n.T("eventRepeatWeekday");
        return I18n.T("eventRepeatOnce");
    }

    // 某条提醒在指定日期是否发生（考虑重复：每天 / 工作日 / 单次）
    public static bool OccursOn(ReminderItem r, DateTime day)
    {
        if (r == null || !r.Enabled) return false;
        DateTime due = new DateTime(r.Ticks);
        if (day.Date < due.Date) return false;   // 创建/首次日之前不显示
        if (r.Repeat == 1) return true;
        if (r.Repeat == 2) return day.DayOfWeek != DayOfWeek.Saturday && day.DayOfWeek != DayOfWeek.Sunday;
        return day.Date == due.Date;
    }
    // 某天是否有任意提醒（供日历红点）
    public static bool HasEventOn(DateTime day)
    {
        foreach (ReminderItem r in Items)
            if (OccursOn(r, day)) return true;
        return false;
    }
}

// 传统实物挂历：米色纸张 + 红色月份大字 + 装订孔/挂绳 + 日期格；有待办的日期画红点
class WallCalendar : Control
{
    DateTime month;              // 当前显示的月份（1 号）
    DateTime selected;
    HashSet<DateTime> marks = new HashSet<DateTime>();
    HashSet<DateTime> festivals = new HashSet<DateTime>();
    Dictionary<DateTime, string> festTags = new Dictionary<DateTime, string>();
    Dictionary<DateTime, CsDay> cellWeather = new Dictionary<DateTime, CsDay>();
    Rectangle prevR, nextR, modeMonthR, modeWeekR, yearPrevR, yearNextR;
    bool hotPrev, hotNext;
    readonly List<KeyValuePair<Rectangle, DateTime>> weekHits = new List<KeyValuePair<Rectangle, DateTime>>();
    public int ViewMode;         // 0 月视图 / 1 周视图
    public DateTime DisplayMonth { get { return month; } }
    public DateTime WeekOf { get { return WeekStart(selected); } }

    public DateTime SelectedDate { get { return selected; } }
    public event EventHandler DateChanged;

    public WallCalendar()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        selected = DateTime.Today;
        Cursor = Cursors.Hand;
    }

    public void SetMarks(IEnumerable<DateTime> days)
    {
        marks = new HashSet<DateTime>();
        if (days != null) foreach (DateTime d in days) marks.Add(d.Date);
        Invalidate();
    }

    public void SetWeather(CsWeatherInfo w)
    {
        cellWeather = new Dictionary<DateTime, CsDay>();
        if (w != null && w.Daily != null)
        {
            DateTime t0 = DateTime.Today;
            foreach (CsDay d in w.Daily)
            {
                DateTime dd = d.Date.Date;
                if (dd >= t0 && dd <= t0.AddDays(7)) cellWeather[dd] = d;
            }
        }
        Invalidate();
    }

    public void SetFestivals(IEnumerable<DateTime> days)
    {
        festivals = new HashSet<DateTime>();
        festTags = new Dictionary<DateTime, string>();
        if (days != null)
            foreach (DateTime d in days)
            {
                List<CalEvent> evs = CalendarData.ForDate(d.Date);
                if (evs.Count > 0)
                {
                    festivals.Add(d.Date);
                    festTags[d.Date] = ShortTag(evs[0].Name);
                }
            }
        Invalidate();
    }

    static string ShortTag(string n)
    {
        if (string.IsNullOrEmpty(n)) return "";
        if (n.Contains("公祭")) return "公祭";
        string[] keys = { "春节", "除夕", "元宵", "清明", "端午", "中秋", "重阳", "腊八", "七夕", "元旦",
                          "国庆", "劳动", "儿童", "教师", "建党", "建军", "植树", "母亲", "父亲", "感恩", "圣诞", "万圣", "情人" };
        foreach (string k in keys) if (n.Contains(k)) return k;
        return n.Length > 3 ? n.Substring(0, 3) : n;
    }

    public void SetView(int mode)
    {
        ViewMode = mode == 1 ? 1 : 0;
        Invalidate();
    }

    public void SetSelected(DateTime d)
    {
        d = Clamp(d.Date);
        bool changed = d != selected;
        selected = d;
        month = new DateTime(d.Year, d.Month, 1);
        Invalidate();
        if (changed && DateChanged != null) DateChanged(this, EventArgs.Empty);
    }

    void Shift(int delta)
    {
        if (ViewMode == 1)
        {
            DateTime t = selected.AddDays(7 * delta);
            selected = Clamp(t);
            month = new DateTime(selected.Year, selected.Month, 1);
            Invalidate();
            if (DateChanged != null) DateChanged(this, EventArgs.Empty);
            return;
        }
        month = ClampMonth(month.AddMonths(delta));
        Invalidate();
    }

    void ShiftYear(int delta)
    {
        selected = Clamp(selected.AddYears(delta));
        month = new DateTime(selected.Year, selected.Month, 1);
        Invalidate();
        if (DateChanged != null) DateChanged(this, EventArgs.Empty);
    }

    static DateTime Clamp(DateTime d)
    {
        if (d < new DateTime(1900, 1, 1)) return new DateTime(1900, 1, 1);
        if (d > new DateTime(2100, 12, 31)) return new DateTime(2100, 12, 31);
        return d;
    }

    static DateTime ClampMonth(DateTime m)
    {
        if (m < new DateTime(1900, 1, 1)) return new DateTime(1900, 1, 1);
        if (m > new DateTime(2100, 12, 1)) return new DateTime(2100, 12, 1);
        return m;
    }

    static DateTime WeekStart(DateTime d) { return d.Date.AddDays(-(int)d.DayOfWeek); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool p = prevR.Contains(e.Location), n = nextR.Contains(e.Location);
        if (p != hotPrev || n != hotNext) { hotPrev = p; hotNext = n; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hotPrev = hotNext = false; Invalidate(); base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
        if (modeMonthR.Contains(e.Location)) { SetView(0); return; }
        if (modeWeekR.Contains(e.Location)) { SetView(1); return; }
        if (yearPrevR.Contains(e.Location)) { ShiftYear(-1); return; }
        if (yearNextR.Contains(e.Location)) { ShiftYear(1); return; }
        if (prevR.Contains(e.Location)) { Shift(-1); return; }
        if (nextR.Contains(e.Location)) { Shift(1); return; }
        DateTime? hit = HitDate(e.Location);
        if (hit.HasValue) SetSelected(hit.Value);
        base.OnMouseDown(e);
    }

    Rectangle Paper { get { return new Rectangle(Dpi.S(8), Dpi.S(22), Math.Max(20, Width - Dpi.S(16)), Math.Max(20, Height - Dpi.S(30))); } }

    DateTime? HitDate(Point p)
    {
        Rectangle paper = Paper;
        int head = Dpi.S(96);
        int wd = Dpi.S(30);
        Rectangle grid = new Rectangle(paper.X, paper.Y + head + wd, paper.Width, paper.Height - head - wd - Dpi.S(8));
        if (!grid.Contains(p)) return null;
        if (ViewMode == 1)
        {
            int chh = Math.Max(1, grid.Height / 6);
            Rectangle strip = new Rectangle(grid.X, grid.Y, grid.Width, chh);
            if (strip.Contains(p))
            {
                int col = (p.X - grid.X) * 7 / Math.Max(1, grid.Width);
                return (col >= 0 && col <= 6) ? WeekStart(selected).AddDays(col) : (DateTime?)null;
            }
            foreach (KeyValuePair<Rectangle, DateTime> kv in weekHits)
                if (kv.Key.Contains(p)) return kv.Value;
            return null;
        }
        int col2 = (p.X - grid.X) * 7 / Math.Max(1, grid.Width);
        int row = (p.Y - grid.Y) * 6 / Math.Max(1, grid.Height);
        if (col2 < 0 || col2 > 6 || row < 0 || row > 5) return null;
        int lead = (int)month.DayOfWeek;               // 周日开头
        return month.AddDays(row * 7 + col2 - lead);
    }

    public static bool Memorial;  // 国家公祭日：整历黑白

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            if (!Memorial) { PaintCore(e.Graphics); return; }
            int w = Math.Max(1, Width), h = Math.Max(1, Height);
            using (Bitmap bmp = new Bitmap(w, h))
            {
                using (Graphics gb = Graphics.FromImage(bmp))
                {
                    gb.Clear(Color.Transparent);
                    PaintCore(gb);
                }
                ColorMatrix cm = new ColorMatrix(new float[][] {
                    new float[] { 0.299f, 0.299f, 0.299f, 0f, 0f },
                    new float[] { 0.587f, 0.587f, 0.587f, 0f, 0f },
                    new float[] { 0.114f, 0.114f, 0.114f, 0f, 0f },
                    new float[] { 0f, 0f, 0f, 1f, 0f },
                    new float[] { 0f, 0f, 0f, 0f, 1f }
                });
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    e.Graphics.DrawImage(bmp, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel, ia);
                }
            }
        }
        catch (Exception ex)
        {
            FaultGuard.Report("calendar.paint", ex);
            try { e.Graphics.Clear(BackColor); } catch { }
        }
    }

    void PaintCore(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        Rectangle paper = Paper;

        // 投影
        for (int i = 3; i >= 1; i--)
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(10 + i * 4, 60, 50, 40)))
                g.FillRectangle(sh, paper.X + i, paper.Y + i, paper.Width, paper.Height);

        // 纸张
        using (LinearGradientBrush bg = new LinearGradientBrush(paper, Color.FromArgb(253, 249, 240), Color.FromArgb(244, 236, 220), 90f))
            g.FillRectangle(bg, paper);
        using (Pen edge = new Pen(Color.FromArgb(214, 202, 178)))
            g.DrawRectangle(edge, paper.X, paper.Y, paper.Width - 1, paper.Height - 1);
        // 细横纹（纸张质感）
        using (Pen fiber = new Pen(Color.FromArgb(14, 120, 100, 70)))
            for (int y = paper.Y + Dpi.S(10); y < paper.Bottom; y += Dpi.S(10))
                g.DrawLine(fiber, paper.X + 1, y, paper.Right - 2, y);

        // 装订孔 + 挂绳
        int holeY = paper.Y - Dpi.S(6);
        using (Pen cord = new Pen(Color.FromArgb(178, 58, 46), Dpi.S(2)))
        {
            cord.StartCap = LineCap.Round; cord.EndCap = LineCap.Round;
            g.DrawArc(cord, paper.X + paper.Width / 2 - Dpi.S(60), holeY - Dpi.S(26), Dpi.S(120), Dpi.S(46), 200, 140);
        }
        using (SolidBrush hole = new SolidBrush(Color.FromArgb(120, 90, 70, 50)))
        {
            g.FillEllipse(hole, paper.X + paper.Width / 2 - Dpi.S(34), holeY, Dpi.S(10), Dpi.S(10));
            g.FillEllipse(hole, paper.X + paper.Width / 2 + Dpi.S(24), holeY, Dpi.S(10), Dpi.S(10));
        }

        int head = Dpi.S(96);
        // 月份大字
        string big = month.Month.ToString();
        using (Font mf = new Font("SimSun", Dpi.S(52), FontStyle.Bold, GraphicsUnit.Pixel))
        using (SolidBrush red = new SolidBrush(Color.FromArgb(178, 58, 46)))
            g.DrawString(big, mf, red, paper.X + Dpi.S(22), paper.Y + Dpi.S(6));
        int bigW = TextRenderer.MeasureText(big, new Font("SimSun", Dpi.S(52), FontStyle.Bold, GraphicsUnit.Pixel)).Width;
        using (Font yf = new Font("SimSun", Dpi.S(20), FontStyle.Bold, GraphicsUnit.Pixel))
        using (SolidBrush ink = new SolidBrush(Color.FromArgb(70, 60, 52)))
            g.DrawString(month.Year + (AppData.Lang == "en" ? "" : " 年"), yf, ink, paper.X + Dpi.S(30) + bigW, paper.Y + Dpi.S(42));

        // 右上角红色印章（下移一点，给翻页箭头让位）
        Rectangle seal = new Rectangle(paper.Right - Dpi.S(74), paper.Y + Dpi.S(10), Dpi.S(46), Dpi.S(46));
        using (SolidBrush sb = new SolidBrush(Color.FromArgb(178, 58, 46)))
            g.FillRectangle(sb, seal);
        using (Font sf = new Font("SimSun", Dpi.S(22), FontStyle.Bold, GraphicsUnit.Pixel))
        using (SolidBrush sw = new SolidBrush(Color.FromArgb(250, 246, 238)))
        {
            StringFormat c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(I18n.T("calSeal"), sf, sw, seal, c);
        }

        // 前后月箭头（放在印章下方，避免叠在一起）
        int ay = paper.Y + Dpi.S(64), aw = Dpi.S(24);
        prevR = new Rectangle(paper.Right - Dpi.S(120), ay, aw, aw);
        nextR = new Rectangle(paper.Right - Dpi.S(88), ay, aw, aw);
        using (Font af = new Font("Segoe UI", Dpi.S(22), FontStyle.Bold, GraphicsUnit.Pixel))
        using (SolidBrush ab = new SolidBrush(Color.FromArgb(96, 76, 62)))
        {
            g.DrawString("‹", af, ab, prevR);
            g.DrawString("›", af, ab, nextR);
        }

        // 年份切换（« / »），范围 1900–2100
        yearPrevR = new Rectangle(paper.Right - Dpi.S(184), ay, aw, aw);
        yearNextR = new Rectangle(paper.Right - Dpi.S(152), ay, aw, aw);
        using (Font yf2 = new Font("Segoe UI", Dpi.S(19), FontStyle.Bold, GraphicsUnit.Pixel))
        using (SolidBrush yb2 = new SolidBrush(Color.FromArgb(96, 76, 62)))
        {
            g.DrawString("«", yf2, yb2, yearPrevR);
            g.DrawString("»", yf2, yb2, yearNextR);
        }

        // 月 / 周 视图切换
        modeMonthR = new Rectangle(paper.X + Dpi.S(22), paper.Y + Dpi.S(66), Dpi.S(44), Dpi.S(26));
        modeWeekR = new Rectangle(modeMonthR.Right + Dpi.S(8), paper.Y + Dpi.S(66), Dpi.S(44), Dpi.S(26));
        DrawMode(g, modeMonthR, I18n.T("calMonthShort"), ViewMode == 0);
        DrawMode(g, modeWeekR, I18n.T("calWeekShort"), ViewMode == 1);
        if (ViewMode == 1)
        {
            DateTime ws = WeekStart(selected), we = ws.AddDays(6);
            using (Font rf2 = new Font("SimSun", Dpi.S(11), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush rb2 = new SolidBrush(Color.FromArgb(90, 76, 64)))
                g.DrawString(ws.ToString("M/d") + "–" + we.ToString("M/d"), rf2, rb2,
                    paper.X + modeWeekR.Right + Dpi.S(7), paper.Y + Dpi.S(77));
        }

        // 星期行
        int wy = paper.Y + head;
        string[] wk = I18n.T("calWeek").Split('|');
        for (int i = 0; i < 7 && i < wk.Length; i++)
        {
            Rectangle r = new Rectangle(paper.X + i * paper.Width / 7, wy, paper.Width / 7, Dpi.S(30));
            bool weekend = i == 0 || i == 6;
            using (Font wf = new Font("SimSun", Dpi.S(15), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush wb = new SolidBrush(weekend ? Color.FromArgb(178, 58, 46) : Color.FromArgb(96, 84, 72)))
            {
                StringFormat c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(wk[i], wf, wb, r, c);
            }
        }
        using (Pen line = new Pen(Color.FromArgb(60, 160, 130, 100)))
            g.DrawLine(line, paper.X, wy + Dpi.S(30), paper.Right, wy + Dpi.S(30));

        if (ViewMode == 1)
        {
            DrawWeek(g, paper, wy + Dpi.S(30), paper.Bottom - Dpi.S(8));
            return;
        }

        // 日期格
        int top = wy + Dpi.S(30);
        int gridH = paper.Bottom - Dpi.S(8) - top;
        int cw = paper.Width / 7, chh = Math.Max(1, gridH / 6);
        int lead = (int)month.DayOfWeek;
        DateTime firstCell = month.AddDays(-lead);
        using (Pen gl = new Pen(Color.FromArgb(30, 160, 130, 100)))
        {
            for (int c = 1; c < 7; c++) g.DrawLine(gl, paper.X + c * cw, top, paper.X + c * cw, paper.Bottom - Dpi.S(8));
            for (int r = 1; r < 6; r++) g.DrawLine(gl, paper.X, top + r * chh, paper.Right, top + r * chh);
        }
        for (int r = 0; r < 6; r++)
        {
            for (int c = 0; c < 7; c++)
            {
                DateTime d = firstCell.AddDays(r * 7 + c);
                Rectangle cell = new Rectangle(paper.X + c * cw, top + r * chh, cw, chh);
                DrawDayCell(g, cell, d, d.Month != month.Month, c == 0 || c == 6);
            }
        }
    }

    // 单个日期格：选中/今天用方形徽标；含天气、节日短标签与待办圆点（月视图与周视图共用）
    void DrawDayCell(Graphics g, Rectangle cell, DateTime d, bool other, bool weekend)
    {
        bool sel = d == selected;
        bool today = d == DateTime.Today;
        CsDay wd;
        bool hasWx = cellWeather.TryGetValue(d.Date, out wd) && wd != null;
        int badgeD, badgeY;
        if (hasWx)
        {
            badgeD = Math.Min(cell.Width - Dpi.S(10), Math.Max(Dpi.S(17), cell.Height - Dpi.S(28)));
            badgeY = cell.Y + Dpi.S(1) + (Dpi.S(25) - badgeD) / 2;
        }
        else
        {
            badgeD = Math.Min(cell.Width, cell.Height) - Dpi.S(10);
            badgeY = cell.Y + (cell.Height - badgeD) / 2;
        }
        Rectangle cc = new Rectangle(cell.X + (cell.Width - badgeD) / 2, badgeY, badgeD, badgeD);
        if (sel)
        {
            using (SolidBrush sb2 = new SolidBrush(Color.FromArgb(178, 58, 46)))
                g.FillRectangle(sb2, cc);
        }
        else if (today)
        {
            using (Pen tp = new Pen(Color.FromArgb(178, 58, 46), Dpi.S(2)))
                g.DrawRectangle(tp, cc.X, cc.Y, cc.Width - 1, cc.Height - 1);
        }
        Color num = sel ? Color.FromArgb(252, 248, 240)
            : other ? Color.FromArgb(198, 188, 172)
            : weekend ? Color.FromArgb(170, 56, 46) : Color.FromArgb(64, 56, 48);
        int numSize = hasWx
            ? Math.Max(Dpi.S(11), Math.Min(Dpi.S(15), (int)(badgeD * 0.64f)))
            : Math.Min(Dpi.S(18), Math.Max(Dpi.S(12), cell.Height / 2));
        using (Font df = new Font("SimSun", numSize, FontStyle.Bold, GraphicsUnit.Pixel))
        using (SolidBrush db = new SolidBrush(num))
        {
            StringFormat c2 = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            Rectangle tr = hasWx ? cc : new Rectangle(cell.X, cell.Y + Dpi.S(1), cell.Width, cell.Height - Dpi.S(2));
            g.DrawString(d.Day.ToString(), df, db, tr, c2);
        }
        if (hasWx)
        {
            int wy2 = cc.Bottom + Dpi.S(1);
            int wh = Dpi.S(14);
            string glyph = string.IsNullOrEmpty(wd.Glyph) ? "☀" : wd.Glyph;
            string hi = Math.Round(wd.Hi).ToString("0") + "°";
            Color gcol = other ? Color.FromArgb(198, 188, 172) : Color.FromArgb(78, 100, 126);
            Color tcol = other ? Color.FromArgb(198, 188, 172) : (weekend ? Color.FromArgb(170, 56, 46) : Color.FromArgb(68, 76, 86));
            using (Font gf = new Font("Segoe UI Symbol", Dpi.S(11), FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font tf = new Font("Microsoft YaHei", Dpi.S(10), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush gb = new SolidBrush(gcol))
            using (SolidBrush tb = new SolidBrush(tcol))
            {
                float gw = g.MeasureString(glyph, gf).Width;
                float tw = g.MeasureString(hi, tf).Width;
                float total = gw + tw + Dpi.S(1);
                float sx = cell.X + (cell.Width - total) / 2f;
                StringFormat sf2 = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                g.DrawString(glyph, gf, gb, new RectangleF(sx, wy2, gw + 4, wh), sf2);
                g.DrawString(hi, tf, tb, new RectangleF(sx + gw + Dpi.S(1), wy2, tw + 4, wh), sf2);
            }
        }
        bool hasEv = marks.Contains(d) || Reminders.HasEventOn(d);
        if (hasEv)
        {
            int dr = Dpi.S(4);
            using (SolidBrush dot = new SolidBrush(hasWx ? Color.FromArgb(178, 58, 46) : (sel ? Color.FromArgb(250, 244, 232) : Color.FromArgb(178, 58, 46))))
            {
                if (hasWx) g.FillEllipse(dot, cell.Right - dr - Dpi.S(5), cell.Y + Dpi.S(5), dr, dr);
                else g.FillEllipse(dot, cell.X + cell.Width / 2 - dr / 2, cell.Bottom - dr - Dpi.S(6), dr, dr);
            }
        }
        if (festivals.Contains(d))
        {
            string tag;
            bool hasTag = festTags.TryGetValue(d, out tag) && cell.Height > Dpi.S(44);
            if (hasTag)
            {
                int th = Dpi.S(12);
                Rectangle lr = hasWx
                    ? new Rectangle(cell.X + Dpi.S(2), cell.Bottom - th - Dpi.S(1), cell.Width - Dpi.S(4), th)
                    : new Rectangle(cell.X + Dpi.S(2), cell.Bottom - th - (hasEv ? Dpi.S(10) : Dpi.S(4)), cell.Width - Dpi.S(4), th);
                Color lc = hasWx ? (other ? Color.FromArgb(205, 196, 180) : Color.FromArgb(176, 120, 40))
                    : (sel ? Color.FromArgb(252, 244, 232) : Color.FromArgb(176, 120, 40));
                using (Font lf = new Font("Microsoft YaHei", Dpi.S(10), FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush lb = new SolidBrush(lc))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(tag, lf, lb, lr, sf);
                }
            }
            else
            {
                int dr = Dpi.S(4);
                int fx = hasWx ? cell.X + Dpi.S(5) : cell.Right - dr - Dpi.S(6);
                int fy = hasWx ? cell.Y + Dpi.S(5) : cell.Y + Dpi.S(6);
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(201, 162, 39)))
                    g.FillEllipse(fb, fx, fy, dr, dr);
            }
        }
    }

    void DrawMode(Graphics g, Rectangle r, string text, bool on)
    {
        using (GraphicsPath p = BubblePanel.RoundRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), Dpi.S(10)))
        {
            using (SolidBrush b = new SolidBrush(on ? Color.FromArgb(178, 58, 46) : Color.FromArgb(236, 222, 196)))
                g.FillPath(b, p);
            using (Pen pen = new Pen(on ? Color.FromArgb(150, 46, 38) : Color.FromArgb(150, 128, 100))) g.DrawPath(pen, p);
        }
        using (Font f = new Font("SimSun", Dpi.S(15), FontStyle.Bold, GraphicsUnit.Pixel))
        using (SolidBrush tb = new SolidBrush(on ? Color.FromArgb(253, 249, 240) : Color.FromArgb(66, 50, 38)))
        {
            StringFormat c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(text, f, tb, r, c);
        }
    }

    // 周视图：上方一行与月历格子等大的日期格，下方为按日期分组的本周节日与待办
    class WeekAgendaLine { public string Text; public Color Dot; }
    class WeekAgendaDay { public DateTime Date; public List<WeekAgendaLine> Lines = new List<WeekAgendaLine>(); }

    void DrawWeek(Graphics g, Rectangle paper, int top, int bottom)
    {
        weekHits.Clear();
        int cw = paper.Width / 7;
        int gridH = Math.Max(1, bottom - top);
        int chh = Math.Max(1, gridH / 6);   // 与月历每行等高
        int stripBottom = top + chh;
        DateTime ws = WeekStart(selected);

        using (Pen gl = new Pen(Color.FromArgb(30, 160, 130, 100)))
        {
            for (int c = 1; c < 7; c++) g.DrawLine(gl, paper.X + c * cw, top, paper.X + c * cw, stripBottom);
            g.DrawLine(gl, paper.X, stripBottom, paper.Right, stripBottom);
        }
        for (int c = 0; c < 7; c++)
        {
            DateTime d = ws.AddDays(c);
            Rectangle cell = new Rectangle(paper.X + c * cw, top, cw, chh);
            DrawDayCell(g, cell, d, d.Month != month.Month, c == 0 || c == 6);
        }

        int ax = paper.X + Dpi.S(14);
        int aw = paper.Right - Dpi.S(14) - ax;
        int y0 = stripBottom + Dpi.S(10);
        int ab = bottom - Dpi.S(4);
        if (y0 >= ab) return;

        List<WeekAgendaDay> days = new List<WeekAgendaDay>();
        int totalLines = 0;
        for (int c = 0; c < 7; c++)
        {
            DateTime d = ws.AddDays(c);
            WeekAgendaDay day = new WeekAgendaDay();
            day.Date = d;
            foreach (CalEvent ev in CalendarData.ForDate(d))
                day.Lines.Add(new WeekAgendaLine { Text = ev.Name, Dot = ev.Color });
            foreach (ReminderItem r in Reminders.Items)
            {
                if (!Reminders.OccursOn(r, d)) continue;   // 含每天/工作日重复提醒
                DateTime t = new DateTime(r.Ticks);
                day.Lines.Add(new WeekAgendaLine { Text = t.ToString("HH:mm") + "  " + r.Title, Dot = Color.FromArgb(60, 110, 150) });
            }
            if (day.Lines.Count > 0) { days.Add(day); totalLines += day.Lines.Count; }
        }

        if (totalLines == 0)
        {
            using (Font ef = new Font("Microsoft YaHei", Dpi.S(12), FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush eb = new SolidBrush(Color.FromArgb(150, 128, 112, 94)))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(I18n.T("calWeekEmpty"), ef, eb, new RectangleF(paper.X, stripBottom, paper.Width, Math.Max(1, bottom - stripBottom)), sf);
            return;
        }

        int gap = Dpi.S(4);
        int availH = Math.Max(1, ab - y0);
        int rowH = Math.Min(Dpi.S(18), Math.Max(Dpi.S(10), (availH - gap * 6) / 7));
        int gaps = Math.Max(0, days.Count - 1) * gap;
        int maxLines = Math.Max(1, (availH - gaps) / rowH);
        int[] show = new int[days.Count];
        int used = 0;
        for (int i = 0; i < days.Count && used < maxLines; i++) { show[i] = 1; used++; }
        for (int i = 0; i < days.Count && used < maxLines; i++)
        {
            int extra = Math.Min(days[i].Lines.Count - show[i], maxLines - used);
            if (extra > 0) { show[i] += extra; used += extra; }
        }

        int dateW = Dpi.S(46);
        int lineX = ax + dateW;
        int lineW = Math.Max(10, aw - dateW);
        int y = y0;
        bool first = true;
        using (Font dayF = new Font("SimSun", Dpi.S(12), FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font itemF = new Font("Microsoft YaHei", Dpi.S(11), FontStyle.Regular, GraphicsUnit.Pixel))
        {
            for (int i = 0; i < days.Count && show[i] > 0; i++)
            {
                WeekAgendaDay day = days[i];
                if (!first)
                {
                    using (Pen sep = new Pen(Color.FromArgb(24, 160, 130, 100)))
                        g.DrawLine(sep, ax, y - gap / 2, paper.Right - Dpi.S(14), y - gap / 2);
                }
                int blockH = show[i] * rowH;
                bool selBlock = day.Date == selected;
                if (selBlock)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(16, 178, 58, 46)))
                        g.FillRectangle(hb, paper.X + 1, y, paper.Width - 2, blockH);
                    using (SolidBrush bar = new SolidBrush(Color.FromArgb(178, 58, 46)))
                        g.FillRectangle(bar, paper.X + 1, y, Dpi.S(3), blockH);
                }
                bool wknd = day.Date.DayOfWeek == DayOfWeek.Saturday || day.Date.DayOfWeek == DayOfWeek.Sunday;
                Color dcol = selBlock ? Color.FromArgb(178, 58, 46) : wknd ? Color.FromArgb(156, 74, 52) : Color.FromArgb(110, 92, 74);
                using (SolidBrush db = new SolidBrush(dcol))
                using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(day.Date.ToString("M/d"), dayF, db, new RectangleF(ax, y, dateW - Dpi.S(4), rowH), lsf);
                for (int j = 0; j < show[i]; j++)
                {
                    int ly = y + j * rowH;
                    WeekAgendaLine item = day.Lines[j];
                    int dr = Dpi.S(5);
                    using (SolidBrush dot = new SolidBrush(item.Dot))
                        g.FillEllipse(dot, lineX, ly + (rowH - dr) / 2, dr, dr);
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(84, 72, 62)))
                    using (StringFormat isf = new StringFormat
                    {
                        Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center,
                        FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter
                    })
                        g.DrawString(item.Text, itemF, tb, new RectangleF(lineX + Dpi.S(12), ly, lineW - Dpi.S(12), rowH), isf);
                }
                weekHits.Add(new KeyValuePair<Rectangle, DateTime>(new Rectangle(paper.X, y, paper.Width, blockH), day.Date));
                y += blockH;
                if (i + 1 < days.Count && show[i + 1] > 0) y += gap;
                first = false;
            }
        }
    }
}

// 待办提醒：左侧月历（有待办的日期加粗），右侧显示所选日期的待办，可增删改
class ReminderForm : Form
{
    WallCalendar cal;
    ListView list;
    Label dayLab;
    ListBox festList;
    Label festLab;
    DayDetailPanel detail;
    SplitBar splitter;
    Font listHeadFont, listSubFont;
    Panel bar;
    GlassButton menuBtn;
    Rectangle rightCard;
    WidgetPalette pal;
    System.Windows.Forms.Timer wxTimer;
    long wxStamp;
    CsWeatherInfo wxRef;
    double split = 0.56;

    public ReminderForm()
    {
        Text = I18n.T("eventTitle");
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(Dpi.S(1000), Dpi.S(740));
        MinimumSize = new Size(Dpi.S(940), Dpi.S(660));
        Font = new Font("Microsoft YaHei", 9f);
        AutoScaleMode = AutoScaleMode.None;   // 所有坐标已由 Dpi.S 换算，禁止 WinForms 再按字体二次缩放
        pal = WidgetTheme.Get(IsMemorialDay() ? "memorial" : AppData.WidgetSkin);
        WallCalendar.Memorial = IsMemorialDay();
        WidgetTheme.Apply(this, pal);
        Paint += delegate(object s, PaintEventArgs e)
        {
            FaultGuard.Run("calendar.form.paint", delegate
            {
                if (rightCard.Width > 4)
                {
                    using (GraphicsPath path = WidgetTheme.Round(rightCard, Dpi.S(12)))
                    {
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(236, pal.ListBg))) e.Graphics.FillPath(b, path);
                        using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255))) e.Graphics.DrawPath(pen, path);
                    }
                }
            });
        };
        ShowInTaskbar = true;

        Panel bar = new Panel();
        bar.Dock = DockStyle.Top; bar.Height = Dpi.S(52);
        bar.BackColor = pal.Bg1;
        this.bar = bar;
        Controls.Add(bar);

        menuBtn = new GlassButton(I18n.T("eventMenu") + "  ▾", false);
        menuBtn.Palette = pal;
        menuBtn.TextColor = pal.ListText;
        menuBtn.Pill = true;
        menuBtn.Font = new Font("Microsoft YaHei", 9f);
        ContextMenuStrip mnu = new ContextMenuStrip();
        mnu.Font = new Font("Microsoft YaHei", 9f);
        mnu.Items.Add(I18n.T("eventAdd"), null, delegate { AddTodo(); });
        mnu.Items.Add(I18n.T("eventEdit"), null, delegate { EditTodo(); });
        mnu.Items.Add(new ToolStripSeparator());
        mnu.Items.Add(I18n.T("eventDelete"), null, delegate { DeleteTodo(); });
        menuBtn.Click += delegate { mnu.Show(menuBtn, new Point(0, menuBtn.Height)); };
        menuBtn.SetBounds(Dpi.S(16), Dpi.S(10), Dpi.S(96), Dpi.S(32));
        bar.Controls.Add(menuBtn);

        cal = new WallCalendar();
        cal.SetBounds(Dpi.S(16), Dpi.S(62), Dpi.S(420), Dpi.S(380));
        cal.DateChanged += delegate { RefreshList(); RefreshFests(); };
        Controls.Add(cal);

festLab = new Label();
        festLab.Text = I18n.T("calEvents");
        festLab.ForeColor = pal.Text;
        festLab.BackColor = Color.Transparent;
        festLab.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
        Controls.Add(festLab);

        festList = new ListBox();
        festList.BorderStyle = BorderStyle.None;
        festList.BackColor = pal.ListBg; festList.ForeColor = pal.ListText;
        festList.Font = new Font("Microsoft YaHei", 9f);
        festList.ItemHeight = Dpi.S(22);
        festList.IntegralHeight = false;
        festList.DrawMode = DrawMode.OwnerDrawFixed;
        festList.DrawItem += delegate(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush b = new SolidBrush(sel ? pal.Highlight : pal.ListBg))
                e.Graphics.FillRectangle(b, e.Bounds);
            Color fg = sel ? Color.White : pal.ListText;
            TextRenderer.DrawText(e.Graphics, festList.Items[e.Index].ToString(), festList.Font, e.Bounds, fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        };
        festList.SelectedIndexChanged += delegate { ShowDetail(festList.SelectedIndex); };
        Controls.Add(festList);

        // 右上：当天全部详情（内嵌、可滚动、带当日插画）
        detail = new DayDetailPanel();
        detail.Palette = pal;
        Controls.Add(detail);

        splitter = new SplitBar();
        split = Math.Max(0.30, Math.Min(0.80, AppData.CalSplit));
        splitter.Ratio = split;
        splitter.RatioChanged += delegate
        {
            split = splitter.Ratio;
            LayoutInner();
        };
        splitter.MouseUp += delegate
        {
            AppData.CalSplit = split;
            AppData.SaveSettings();
        };
        Controls.Add(splitter);

        dayLab = new Label();
        dayLab.ForeColor = pal.ListText;
        dayLab.BackColor = Color.Transparent;
        dayLab.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
        Controls.Add(dayLab);

        list = new ListView();
        listHeadFont = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
        listSubFont = new Font("Microsoft YaHei", 9f);
        list.View = View.Details;
        list.FullRowSelect = true;
        list.HideSelection = false;
        list.Scrollable = true;
        list.BorderStyle = BorderStyle.None;
        list.BackColor = pal.ListBg; list.ForeColor = pal.ListText;
        list.Columns.Add(I18n.T("eventTime"), Dpi.S(96));
        list.Columns.Add(I18n.T("eventName"), Dpi.S(230));
        list.Columns.Add(I18n.T("eventRepeat"), Dpi.S(90));
        list.Columns.Add(I18n.T("eventState"), Dpi.S(80));
        list.DoubleClick += delegate { EditTodo(); };
        list.OwnerDraw = true;
        list.DrawItem += delegate(object s, DrawListViewItemEventArgs e) { e.DrawDefault = false; };
        list.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(28, pal.Accent))) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, listHeadFont, e.Bounds,
                pal.ListText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        };
        list.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e)
        {
            bool sel = e.Item.Selected;
            using (SolidBrush b = new SolidBrush(sel ? pal.Highlight : pal.ListBg))
                e.Graphics.FillRectangle(b, e.Bounds);
            Color fg = sel ? Color.White : pal.ListText;
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, listSubFont, e.Bounds, fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        };
        list.SetBounds(Dpi.S(456), Dpi.S(92), Dpi.S(440), Dpi.S(510));
        Controls.Add(list);

        Resize += delegate { LayoutInner(); };
        Shown += delegate { RefreshBold(); RefreshList(); RefreshFests(); LayoutInner(); StartWeatherWatch(); };
        Activated += delegate { RefreshBold(); RefreshList(); RefreshFests(); };
        FormClosed += delegate
        {
            if (wxTimer != null) { wxTimer.Stop(); wxTimer.Dispose(); wxTimer = null; }
        };
    }

    void LayoutInner()
    {
        int w = ClientSize.Width, h = ClientSize.Height, pad = Dpi.S(16), top = Dpi.S(62) + Chrome.TitleH(this);
        int calW = Math.Max(Dpi.S(380), (int)(w * 0.44f));
        int cell = Math.Max(Dpi.S(30), (calW - Dpi.S(16)) / 7);
        int calH = Math.Min(h - top - Dpi.S(150), Dpi.S(96) + Dpi.S(30) + cell * 6 + Dpi.S(20));

        // 左侧整组（挂历 + 节日列表）垂直居中，日历尽量占满
        int avail = Math.Max(Dpi.S(200), h - top - Dpi.S(14));
        int nfest = (festList == null || festList.Items.Count == 0) ? 1 : festList.Items.Count;
        int listH = Math.Max(Dpi.S(46), Math.Min(Dpi.S(130), Dpi.S(10) + nfest * Dpi.S(22)));
        calH = Math.Min(calH, avail - Dpi.S(34) - listH);
        int groupH = calH + Dpi.S(34) + listH;
        int gy = top + Math.Max(0, (avail - groupH) / 2) - Dpi.S(10);
        if (cal != null) cal.SetBounds(pad, gy, calW, calH);

        // 左侧：挂历 + 当日节日/节气列表
        if (festLab != null) festLab.SetBounds(pad, gy + calH + Dpi.S(10), calW, Dpi.S(20));
        if (festList != null) festList.SetBounds(pad, gy + calH + Dpi.S(34), calW, listH);

        // 右侧：详情（上） + 比例条 + 待办（下）
        int left = pad + calW + Dpi.S(14);
        int rightW = Math.Max(Dpi.S(300), w - left - Dpi.S(18));
        rightCard = new Rectangle(left - Dpi.S(10), top - Dpi.S(10), rightW + Dpi.S(20), Math.Max(Dpi.S(60), h - top - Dpi.S(6)));

        int rightH = Math.Max(Dpi.S(260), h - top - Dpi.S(14));
        int detailH = (int)(rightH * split);
        detailH = Math.Max(Dpi.S(150), Math.Min(rightH - Dpi.S(150), detailH));

        if (detail != null) detail.SetBounds(left, top, rightW, detailH);
        int sy = top + detailH;
        if (splitter != null) splitter.SetBounds(left, sy, rightW, Dpi.S(14));

        int todoTop = sy + Dpi.S(18);
        if (dayLab != null) dayLab.SetBounds(left, todoTop, rightW, Dpi.S(22));
        int listY = todoTop + Dpi.S(26);
        if (list != null) list.SetBounds(left, listY, rightW, Math.Max(Dpi.S(90), h - Dpi.S(14) - listY));

        if (list != null && list.Columns.Count >= 4)
        {
            int t = Dpi.S(88), r = Dpi.S(76), s = Dpi.S(62);
            int nameW = Math.Max(Dpi.S(110), list.ClientSize.Width - t - r - s - Dpi.S(8));
            list.Columns[0].Width = t; list.Columns[1].Width = nameW;
            list.Columns[2].Width = r; list.Columns[3].Width = s;
        }
    }

    // 节日/节气/纪念日：挂历标记 + 当日列表
    void StartWeatherWatch()
    {
        wxRef = CsWeather.Current;
        wxStamp = AppData.WeatherStamp;
        if (cal != null) cal.SetWeather(CsWeather.Current);
        try { CsWeather.Start(this); } catch { }
        if (wxTimer == null)
        {
            wxTimer = new System.Windows.Forms.Timer();
            wxTimer.Interval = 1500;
            wxTimer.Tick += delegate
            {
                FaultGuard.Run("calendar.weather", delegate
                {
                    if (CsWeather.Current != wxRef || AppData.WeatherStamp != wxStamp)
                    {
                        wxRef = CsWeather.Current;
                        wxStamp = AppData.WeatherStamp;
                        RefreshWeather();
                    }
                });
            };
        }
        wxTimer.Start();
    }

    void RefreshWeather()
    {
        if (cal == null) return;
        cal.SetWeather(CsWeather.Current);
        ShowDetail(festList == null ? -1 : festList.SelectedIndex);
    }

    void RefreshFests()
    {
        if (cal == null) return;
        cal.SetWeather(CsWeather.Current);
        HashSet<DateTime> marks = new HashSet<DateTime>();
        if (cal.ViewMode == 1)
        {
            DateTime ws = cal.WeekOf;
            for (int i = 0; i < 7; i++) marks.Add(ws.AddDays(i));
        }
        else
        {
            DateTime m = cal.DisplayMonth;
            marks = CalendarData.MonthMarks(m.Year, m.Month);
        }
        cal.SetFestivals(marks);

        if (festList != null)
        {
            festList.BeginUpdate();
            festList.Items.Clear();
            foreach (CalEvent ev in CalendarData.ForDate(cal.SelectedDate))
                festList.Items.Add(ev.Type + " · " + ev.Name);
            if (festList.Items.Count == 0) festList.Items.Add(I18n.T("calNoEvent"));
            festList.EndUpdate();
            if (festList.Items.Count > 0) festList.SelectedIndex = 0;
            ShowDetail(festList.SelectedIndex);
            LayoutInner();
        }
    }

    public static bool IsMemorialDay()
    {
        DateTime d = DateTime.Today;
        return d.Month == 12 && d.Day == 13;
    }

    public void ReloadSkin()
    {
        WallCalendar.Memorial = IsMemorialDay();
        pal = WidgetTheme.Get(IsMemorialDay() ? "memorial" : AppData.WidgetSkin);
        Tag = pal;
        BackColor = pal.Bg1;
        ForeColor = pal.Text;
        if (bar != null) bar.BackColor = pal.Bg1;
        if (cal != null) cal.Invalidate();
        if (festLab != null) festLab.ForeColor = pal.Text;
        if (dayLab != null) dayLab.ForeColor = pal.ListText;
        if (detail != null) { detail.Palette = pal; detail.Refresh2(); }
        if (festList != null) { festList.BackColor = pal.ListBg; festList.ForeColor = pal.ListText; }
        if (list != null) { list.BackColor = pal.ListBg; list.ForeColor = pal.ListText; }
        if (detail != null) detail.Palette = pal;
        if (bar != null)
            foreach (Control c in bar.Controls)
            {
                GlassButton gb = c as GlassButton;
                if (gb != null) { gb.Palette = pal; gb.TextColor = pal.ListText; }
            }
        Invalidate(true);
        ShowDetail(festList == null ? -1 : festList.SelectedIndex);
    }

    // 右上详情：显示当天全部信息（节日/节气、说明、衣食住行、天气、历史）
    void ShowDetail(int i)
    {
        if (detail == null || cal == null) return;
        List<CalEvent> evs = CalendarData.ForDate(cal.SelectedDate);
        detail.Highlight = i;
        detail.Palette = pal;
        DayWeatherInfo wx = CalendarWeather.Build(CsWeather.Current, cal.SelectedDate);
        detail.SetDay(cal.SelectedDate, evs, wx);
        if (i < 0 || i >= evs.Count) detail.Highlight = -1;
        detail.Refresh2();
    }

    void RefreshBold()
    {
        if (cal == null) return;
        List<DateTime> days = new List<DateTime>();
        foreach (ReminderItem r in Reminders.Items)
            if (r.Enabled) days.Add(new DateTime(r.Ticks).Date);
        cal.SetMarks(days);
    }

    void RefreshList()
    {
        if (list == null || list.IsDisposed || cal == null) return;
        DateTime d = cal.SelectedDate.Date;
        list.BeginUpdate();
        list.Items.Clear();
        int n = 0;
        foreach (ReminderItem r in Reminders.Items)
        {
            DateTime t = new DateTime(r.Ticks);
            if (!Reminders.OccursOn(r, d)) continue;   // 含每天/工作日重复提醒
            ListViewItem it = new ListViewItem(t.ToString("HH:mm"));
            it.SubItems.Add(r.Title);
            it.SubItems.Add(Reminders.RepeatText(r.Repeat));
            it.SubItems.Add(r.Enabled ? I18n.T("eventOn") : I18n.T("eventOff"));
            it.Tag = r;
            if (!r.Enabled) it.ForeColor = pal.Skin == "night" ? pal.Hint : Color.FromArgb(138, 116, 102);
            list.Items.Add(it);
            n++;
        }
        list.EndUpdate();
        dayLab.Text = d.ToString("yyyy-MM-dd") + " · " + I18n.F("eventDayCount", n);
    }

    ReminderItem Selected()
    {
        if (list.SelectedItems.Count == 0) return null;
        return list.SelectedItems[0].Tag as ReminderItem;
    }

    void AddTodo()
    {
        DateTime def = cal.SelectedDate.Date;
        def = def == DateTime.Today ? DateTime.Now.AddMinutes(5) : def.AddHours(9);
        using (ReminderEditForm d = new ReminderEditForm(null, def))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            Reminders.Add(d.Item);
            // 跳到该待办所在日期，便于立刻看到
            cal.SetSelected(new DateTime(d.Item.Ticks));
            RefreshBold();
            RefreshList();
        }
    }

    void EditTodo()
    {
        ReminderItem r = Selected();
        if (r == null) return;
        using (ReminderEditForm d = new ReminderEditForm(r))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            Reminders.Update(r);
            RefreshBold();
            RefreshList();
        }
    }

    void DeleteTodo()
    {
        ReminderItem r = Selected();
        if (r == null) return;
        if (MsgBox.Show(this, I18n.T("eventDeleteConfirm"), I18n.T("eventTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Reminders.Remove(r.Id);
        RefreshBold();
        RefreshList();
    }
}

// 节日详情：配图（自绘装饰画）+ 说明 + 衣食住行/天气提示
class FestivalDetailForm : Form
{
    public FestivalDetailForm(CalEvent ev, DateTime day)
    {
        Text = ev.Name;
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        ClientSize = new Size(Dpi.S(600), Dpi.S(720));
        AutoScroll = true;
        BackColor = Theme.WindowBg; ForeColor = Theme.Text;
        Font = new Font("Microsoft YaHei", 9f);
        Ui.ApplyDialogStyle(this);

        Panel art = new Panel();
        art.SetBounds(Dpi.S(20), Dpi.S(20), Dpi.S(520), Dpi.S(180));
        art.Paint += delegate(object s, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, art.Width - 1, art.Height - 1);
            using (LinearGradientBrush bg = new LinearGradientBrush(r, ev.Color, Mix(ev.Color, Color.White, 0.55f), 35f))
                g.FillRectangle(bg, r);
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(28, 255, 255, 255)))
            {
                g.FillEllipse(halo, r.Width - Dpi.S(150), -Dpi.S(40), Dpi.S(220), Dpi.S(220));
                g.FillEllipse(halo, -Dpi.S(40), r.Height - Dpi.S(90), Dpi.S(160), Dpi.S(160));
            }
            using (Font gf = new Font("SimSun", Dpi.S(112), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush gb = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            {
                StringFormat c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(ev.Glyph, gf, gb, new Rectangle(0, 0, r.Width, r.Height), c);
            }
            using (Font tf2 = new Font("Microsoft YaHei", Dpi.S(13), FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush tb2 = new SolidBrush(Color.FromArgb(205, 255, 255, 255)))
                g.DrawString(ev.Type, tf2, tb2, new RectangleF(r.Width - Dpi.S(96), Dpi.S(18), Dpi.S(74), Dpi.S(20)));
            using (Font df = new Font("Microsoft YaHei", Dpi.S(14), FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush db = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                g.DrawString(day.ToString("yyyy-MM-dd"), df, db, Dpi.S(30), r.Height - Dpi.S(38));
        };
        Controls.Add(art);

        Label title = new Label();
        title.Text = ev.Name;
        title.Font = new Font("Microsoft YaHei", 15f, FontStyle.Bold);
        title.ForeColor = Theme.Text;
        title.SetBounds(Dpi.S(22), Dpi.S(214), Dpi.S(400), Dpi.S(30));
        Controls.Add(title);

        Label type = new Label();
        type.Text = ev.Type;
        type.Font = new Font("Microsoft YaHei", 9f);
        type.ForeColor = Color.White;
        type.BackColor = ev.Color;
        type.TextAlign = ContentAlignment.MiddleCenter;
        type.SetBounds(Dpi.S(452), Dpi.S(218), Dpi.S(84), Dpi.S(22));
        Controls.Add(type);

        string desc = ev.Desc;
        int w = Dpi.S(516);
        Size ds = TextRenderer.MeasureText(desc, new Font("Microsoft YaHei", 9.5f), new Size(w, int.MaxValue), TextFormatFlags.WordBreak);
        Label dl = new Label();
        dl.Text = desc;
        dl.ForeColor = Theme.Text;
        dl.Font = new Font("Microsoft YaHei", 9.5f);
        dl.SetBounds(Dpi.S(22), Dpi.S(254), w, Math.Max(Dpi.S(40), ds.Height + Dpi.S(6)));
        Controls.Add(dl);

        int ay = dl.Bottom + Dpi.S(14);
        Label advice = new Label();
        advice.Text = I18n.T("calDetailAdvice") + "：" + ev.Advice;
        advice.ForeColor = Theme.Hint;
        advice.Font = new Font("Microsoft YaHei", 9f);
        Size asz = TextRenderer.MeasureText(advice.Text, advice.Font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak);
        advice.SetBounds(Dpi.S(22), ay, w, Math.Max(Dpi.S(34), asz.Height + Dpi.S(6)));
        Controls.Add(advice);

        Label weather = new Label();
        weather.Text = I18n.T("calDetailWeather") + "：" + CalendarData.WeatherAdvice(ev);
        weather.ForeColor = Theme.Hint;
        weather.Font = new Font("Microsoft YaHei", 8.5f);
        Size wsz = TextRenderer.MeasureText(weather.Text, weather.Font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak);
        weather.SetBounds(Dpi.S(22), advice.Bottom + Dpi.S(10), w, Math.Max(Dpi.S(40), wsz.Height + Dpi.S(6)));
        Controls.Add(weather);

        // 历史上的今天
        int hy = weather.Bottom + Dpi.S(16);
        Label hcap = new Label();
        hcap.Text = I18n.T("calHistory");
        hcap.ForeColor = Theme.Text;
        hcap.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
        hcap.SetBounds(Dpi.S(22), hy, w, Dpi.S(22));
        Controls.Add(hcap);

        int y = hy + Dpi.S(26);
        List<HistoryItem> his = CalendarData.HistoryOf(day);
        if (his.Count == 0)
        {
            Label none = new Label();
            none.Text = I18n.T("calHistoryNone");
            none.ForeColor = Theme.Hint;
            none.Font = new Font("Microsoft YaHei", 9f);
            none.SetBounds(Dpi.S(22), y, w, Dpi.S(22));
            Controls.Add(none);
            y += Dpi.S(26);
        }
        else
        {
            foreach (HistoryItem it in his)
            {
                string line = (it.Year < 0 ? "公元前 " + (-it.Year) + " 年" : it.Year + " 年") + " · " + it.Text;
                Size ls = TextRenderer.MeasureText(line, new Font("Microsoft YaHei", 9f), new Size(w, int.MaxValue), TextFormatFlags.WordBreak);
                Label l = new Label();
                l.Text = line;
                l.ForeColor = Theme.Text;
                l.Font = new Font("Microsoft YaHei", 9f);
                l.SetBounds(Dpi.S(26), y, w - Dpi.S(4), Math.Max(Dpi.S(22), ls.Height + Dpi.S(4)));
                Controls.Add(l);
                y += l.Height + Dpi.S(4);
            }
        }

        Button close = Ui.ModernButton(I18n.T("eventCancel"), true);
        close.SetBounds(Dpi.S(478), y + Dpi.S(10), Dpi.S(90), Dpi.S(32));
        close.Click += delegate { Close(); };
        Controls.Add(close);
        AcceptButton = close;
        CancelButton = close;
        ThinAutoScroll.Convert(this);
    }

    static Color Mix(Color a, Color b, float k)
    {
        return Color.FromArgb(
            (int)(a.R + (b.R - a.R) * k),
            (int)(a.G + (b.G - a.G) * k),
            (int)(a.B + (b.B - a.B) * k));
    }
}

class ReminderEditForm : Form
{
    public ReminderItem Item;
    TextBox title;
    DateTimePicker when;
    ComboBox repeat;
    CheckBox enabled;
    bool isNew;

    public ReminderEditForm(ReminderItem src) : this(src, DateTime.Now.AddMinutes(5)) { }

    public ReminderEditForm(ReminderItem src, DateTime defTime)
    {
        isNew = src == null;
        Item = src ?? new ReminderItem();
        Text = I18n.T(isNew ? "eventAdd" : "eventEdit");
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        ClientSize = new Size(Dpi.S(420), Dpi.S(300));
        BackColor = Theme.WindowBg; ForeColor = Theme.Text;
        Font = new Font("Microsoft YaHei", 9f);
        Ui.ApplyDialogStyle(this);

        Label l1 = new Label(); l1.Text = I18n.T("eventName"); l1.AutoSize = true;
        l1.SetBounds(Dpi.S(24), Dpi.S(22), Dpi.S(80), Dpi.S(20));
        Controls.Add(l1);
        title = new TextBox();
        title.SetBounds(Dpi.S(24), Dpi.S(44), Dpi.S(372), Dpi.S(26));
        title.Text = Item.Title;
        Controls.Add(title);

        Label l2 = new Label(); l2.Text = I18n.T("eventTime"); l2.AutoSize = true;
        l2.SetBounds(Dpi.S(24), Dpi.S(82), Dpi.S(80), Dpi.S(20));
        Controls.Add(l2);
        when = new DateTimePicker();
        when.Format = DateTimePickerFormat.Custom;
        when.CustomFormat = "yyyy-MM-dd HH:mm";
        when.ShowUpDown = false;
        when.SetBounds(Dpi.S(24), Dpi.S(104), Dpi.S(200), Dpi.S(26));
        when.Value = Item.Ticks > 0 ? new DateTime(Item.Ticks) : defTime;
        Controls.Add(when);

        Label l3 = new Label(); l3.Text = I18n.T("eventRepeat"); l3.AutoSize = true;
        l3.SetBounds(Dpi.S(240), Dpi.S(82), Dpi.S(80), Dpi.S(20));
        Controls.Add(l3);
        repeat = new ComboBox();
        repeat.DropDownStyle = ComboBoxStyle.DropDownList;
        repeat.Items.Add(I18n.T("eventRepeatOnce"));
        repeat.Items.Add(I18n.T("eventRepeatDaily"));
        repeat.Items.Add(I18n.T("eventRepeatWeekday"));
        repeat.SelectedIndex = Math.Max(0, Math.Min(2, Item.Repeat));
        repeat.SetBounds(Dpi.S(240), Dpi.S(104), Dpi.S(156), Dpi.S(26));
        Controls.Add(repeat);

        enabled = new CheckBox();
        enabled.Text = I18n.T("eventEnableChk");
        enabled.AutoSize = true;
        enabled.Checked = isNew ? true : Item.Enabled;
        enabled.SetBounds(Dpi.S(24), Dpi.S(150), Dpi.S(200), Dpi.S(22));
        Controls.Add(enabled);

        Button ok = Ui.ModernButton(I18n.T("csBtnDone"), true);
        ok.SetBounds(Dpi.S(212), Dpi.S(244), Dpi.S(88), Dpi.S(32));
        ok.Click += delegate { Save(); };
        Controls.Add(ok);

        Button cancel = Ui.ModernButton(I18n.T("eventCancel"), false);
        cancel.SetBounds(Dpi.S(308), Dpi.S(244), Dpi.S(88), Dpi.S(32));
        cancel.DialogResult = DialogResult.Cancel;
        Controls.Add(cancel);
        AcceptButton = ok; CancelButton = cancel;
    }

    void Save()
    {
        string t = title.Text.Trim();
        if (t.Length == 0)
        {
            MsgBox.Show(this, I18n.T("eventNeedTitle"), I18n.T("eventTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            title.Focus();
            return;
        }
        Item.Title = t;
        Item.Ticks = when.Value.Ticks;
        Item.Repeat = repeat.SelectedIndex;
        Item.Enabled = enabled.Checked;
        Item.LastFired = 0;
        if (string.IsNullOrEmpty(Item.Id)) Item.Id = Guid.NewGuid().ToString("N");
        DialogResult = DialogResult.OK;
        Close();
    }
}