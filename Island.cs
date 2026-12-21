using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using DesktopGrids;

// 灵动岛（P0–P2 完整版）
// · P0：烟熏玻璃单色胶囊 + 强调色状态点 + 自绘线性矢量图标；宽高同一条缓动曲线；点击固定展开；en 日期修正
// · P1：收起态常驻栏（天气 / 正在播放 / 今日待办 / 传书未读 / 下载进度 / 时间，有内容才占位，宽度自适应）；
//       展开态 = 页面（今日 / 音乐 / 工具），底部圆点 + 箭头 + 滚轮翻页；页面 / 常驻项在右键菜单里开关，配置存 AppData
// · P2：4 个停靠锚点（顶部左/中/右、底部中）+ 拖动岛身吸附；80/100/140% 缩放；保持展开（图钉）；
//       被前台窗口压住时收成 6px 细线，鼠标靠近或窗口让开后恢复
static class Island
{
    static IslandForm form;
    static IslandWheelFilter filter;
    public static Func<Rectangle, bool> CoverTest;   // 探针用：替代真实的窗口遮挡检测
    static Graphics measureG;

    public static bool IsOpen { get { return form != null && !form.IsDisposed && form.Visible; } }
    public static IslandForm Form { get { return form; } }

    internal static Graphics MG
    {
        get
        {
            if (measureG == null) measureG = Graphics.FromImage(new Bitmap(1, 1));
            return measureG;
        }
    }

    public static void Toggle()
    {
        AppData.IslandEnabled = !AppData.IslandEnabled;
        AppData.SaveSettings();
        if (TrayApp.Current != null) TrayApp.Current.RefreshIslandState();
        else SetVisible(AppData.IslandEnabled);
    }

    public static void Show()
    {
        if (form == null || form.IsDisposed) form = new IslandForm();
        if (!form.Visible) form.Show();
        if (filter == null) { filter = new IslandWheelFilter(); Application.AddMessageFilter(filter); }
    }

    public static void Hide()
    {
        if (filter != null) { try { Application.RemoveMessageFilter(filter); } catch { } filter = null; }
        if (form != null && !form.IsDisposed) form.Close();
        form = null;
    }

    // 统一入口：按开关 / 隐藏全部 / 全屏的最终结果显示或隐藏
    public static void SetVisible(bool on)
    {
        if (on) Show(); else Hide();
    }

    public static void SyncFromSettings() { SetVisible(AppData.IslandEnabled); }

    // 强调色切换后立刻重绘，不必重启
    public static void Refresh()
    {
        if (form != null && !form.IsDisposed) form.RefreshPalette();
    }

    // 设置变化（页面 / 常驻项 / 停靠 / 缩放 / 图钉）后重排
    public static void Relayout()
    {
        if (form != null && !form.IsDisposed) form.Relayout();
    }

    // 拖动松手时：离哪条边/哪个角最近就吸到哪个锚点（顶部左 / 中 / 右、底部中）
    public static string NearestAnchor(Rectangle wa, Rectangle r)
    {
        int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
        if (cy > wa.Top + wa.Height * 0.62) return "bc";
        if (cx < wa.Left + wa.Width * 0.30) return "tl";
        if (cx > wa.Left + wa.Width * 0.70) return "tr";
        return "tc";
    }

    // 现实遮挡检测：岛所在位置最上面的窗口不是桌面 / 任务栏 / 自己 → 被压住
    public static bool CoveredByWindow(Rectangle screenRect)
    {
        if (CoverTest != null) return CoverTest(screenRect);
        try
        {
            POINT p; p.X = screenRect.Left + screenRect.Width / 2; p.Y = screenRect.Top + screenRect.Height / 2;
            IntPtr h = WindowFromPoint(p);
            if (h == IntPtr.Zero) return false;
            IntPtr root = GetAncestor(h, 2);
            if (root == IntPtr.Zero) root = h;
            uint pid;
            GetWindowThreadProcessId(root, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return false;
            StringBuilder sb = new StringBuilder(128);
            GetClassName(root, sb, sb.Capacity);
            string cls = sb.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd"
                || cls == "TrayNotifyWnd" || cls == "SysListView32" || cls == "DV2ControlHost") return false;
            RECT wr;
            if (!GetWindowRect(root, out wr)) return false;
            Rectangle w = Rectangle.FromLTRB(wr.Left, wr.Top, wr.Right, wr.Bottom);
            return w.IntersectsWith(screenRect);
        }
        catch { return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
}

// 悬停展开时：滚轮在本岛范围内 → 翻页（不抢焦点；应用级消息过滤）
class IslandWheelFilter : IMessageFilter
{
    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != 0x020A) return false;   // WM_MOUSEWHEEL
        IslandForm f = Island.Form;
        if (f == null || f.IsDisposed || !f.Visible || !f.Expanded) return false;
        try { if (!f.Bounds.Contains(Cursor.Position)) return false; } catch { return false; }
        int delta = (short)((long)m.WParam >> 16);
        f.StepPage(delta > 0 ? -1 : 1);
        return true;
    }
}

// 强调色：所有配色都长在同一块烟熏玻璃上，只换强调色（状态点 / 音乐进度 / 激活磁贴 / 图钉 / 下载进度）
static class IslandPalette
{
    public static readonly string[] Keys = { "smoked", "obsidian", "pearl", "sakura", "mint", "sky", "amber", "violet", "cocoa" };

    public class Spec
    {
        public Color Accent, OnAccent;
    }

    static readonly Dictionary<string, Spec> Specs = new Dictionary<string, Spec>
    {
        { "smoked",   new Spec { Accent = Color.FromArgb(233, 198, 125), OnAccent = Color.FromArgb(42, 28, 6) } },     // 烟熏 · 金（默认，配玻璃坞）
        { "obsidian", new Spec { Accent = Color.FromArgb(236, 150, 74),  OnAccent = Color.FromArgb(43, 23, 8) } },     // 暖橙
        { "pearl",    new Spec { Accent = Color.FromArgb(91, 143, 240),  OnAccent = Color.FromArgb(255, 255, 255) } },
        { "sakura",   new Spec { Accent = Color.FromArgb(231, 104, 150), OnAccent = Color.FromArgb(255, 255, 255) } },
        { "mint",     new Spec { Accent = Color.FromArgb(84, 200, 156),  OnAccent = Color.FromArgb(12, 62, 45) } },
        { "sky",      new Spec { Accent = Color.FromArgb(96, 170, 255),  OnAccent = Color.FromArgb(16, 40, 80) } },
        { "amber",    new Spec { Accent = Color.FromArgb(245, 158, 60),  OnAccent = Color.FromArgb(52, 32, 6) } },
        { "violet",   new Spec { Accent = Color.FromArgb(152, 124, 246), OnAccent = Color.FromArgb(255, 255, 255) } },
        { "cocoa",    new Spec { Accent = Color.FromArgb(186, 132, 92),  OnAccent = Color.FromArgb(255, 255, 255) } }
    };

    public static bool IsValid(string key)
    {
        return !string.IsNullOrEmpty(key) && Specs.ContainsKey(key);
    }

    public static Spec Current
    {
        get
        {
            Spec s;
            return Specs.TryGetValue(AppData.IslandPalette, out s) ? s : Specs["smoked"];
        }
    }

    public static string Name(string key)
    {
        return I18n.T("islandPalette_" + key);
    }

    public static void Apply(string key)
    {
        if (!IsValid(key)) return;
        AppData.IslandPalette = key;
        AppData.SaveSettings();
        Island.Refresh();
        if (TrayApp.Current != null) TrayApp.Current.RefreshIslandPaletteMenu();
    }
}

class IslandForm : HubForm
{
    class HitItem { public Rectangle R; public Action Act; }

    // ---- 分层窗（per-pixel alpha）：圆角 / 描边走 GDI+ 抗锯齿，替掉 GDI Region 硬裁剪（锯齿的根因） ----
    [StructLayout(LayoutKind.Sequential)]
    struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER { public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount; public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter; public uint biClrUsed; public uint biClrImportant; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref Point pptDst, ref Size psize, IntPtr hdcSrc, ref Point pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hDC);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObj);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint dw);
    const uint WS_EX_LAYERED = 0x80000;
    const uint ULW_ALPHA = 2;

    // DIB 缓存（只在尺寸变化时重建）
    IntPtr hDib = IntPtr.Zero;
    Bitmap dibBmp;
    int dibW, dibH;
    bool presenting;

    // 数据
    static readonly string[] ToolKeys = { "weather", "music", "todo", "note", "box", "chat", "search" };
    static readonly string[] ToolIcons = { "cloud", "music", "todo", "note", "box", "chat", "search" };

    // 状态
    bool expanded, thin, pinned, avoidHold;
    int page;
    Screen curScreen;
    bool down, dragging;
    Point dragStart, dragOrigin;
    readonly List<HitItem> hits = new List<HitItem>();

    // 几何（当前 / 目标，物理像素）
    int curW, curH, targetW, targetH, colW;

    // 定时器
    Timer clock, collapseTimer, animTimer;

    // 颜色
    static readonly Color TextCol = Color.FromArgb(246, 249, 255);
    static readonly Color SubCol = Color.FromArgb(190, 202, 222);
    static readonly Color BadgeRed = Color.FromArgb(232, 84, 92);
    static readonly StringFormat Typo = StringFormat.GenericTypographic;

    bool En { get { return AppData.Lang == "en"; } }

    // 缩放：Dpi 系数 × 用户选择的 80 / 100 / 140
    float Sc
    {
        get
        {
            int s = AppData.IslandScale;
            if (s != 80 && s != 140) s = 100;
            return Dpi.F * s / 100f;
        }
    }
    int S(int v) { return (int)Math.Round(v * Sc); }
    int S(float v) { return (int)Math.Round(v * Sc); }
    float Sf(float v) { return v * Sc; }
    // 设计稿以 px 标注，GDI+ 按 pt 画 → ×0.75
    Font F(float px, FontStyle st) { return new Font("Microsoft YaHei", px * 0.75f * Sc, st, GraphicsUnit.Point); }

    public bool Expanded { get { return expanded; } }
    public bool IsThin { get { return thin; } }
    public int PageIndex { get { return page; } }

    // ---------------- 数据读取（都用格格坞现成模块） ----------------
    static bool HasWeather()
    {
        CsWeatherInfo w = CsWeather.Current;
        return AppData.WeatherEnabled && w != null && !string.IsNullOrEmpty(w.Temp);
    }
    static string WxTemp() { CsWeatherInfo w = CsWeather.Current; return w != null ? (w.Temp ?? "") : ""; }
    static string WxLine()
    {
        CsWeatherInfo w = CsWeather.Current;
        if (w == null) return "";
        string s = ((w.Text ?? "") + " " + (w.Temp ?? "")).Trim();
        if (!string.IsNullOrEmpty(w.City)) s += " · " + w.City;
        return s;
    }
    static int TodoCount() { try { return AppData.EventsEnabled ? Reminders.TodayOpenCount() : 0; } catch { return 0; } }
    static int UnreadCount() { try { return ChuanShu.TotalUnread(); } catch { return 0; } }
    static int DownloadPercent()
    {
        try
        {
            bool any = false;
            foreach (DmTask t in DmData.Tasks)
            {
                if (t == null || !t.Running) continue;
                any = true;
                if (t.Size > 0) return (int)Math.Max(0, Math.Min(100, t.Done * 100 / t.Size));
            }
            if (any) return 0;
        }
        catch { }
        return -1;
    }

    struct TodoRow { public string Time; public string Title; }
    // 今天还没完成的待办（与 Reminders.TodayOpenCount 同一口径），按时间排前几条
    static List<TodoRow> TodayRows(int max)
    {
        List<TodoRow> l = new List<TodoRow>();
        try
        {
            if (!AppData.EventsEnabled) return l;
            DateTime now = DateTime.Now;
            bool wknd = now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday;
            List<ReminderItem> tmp = new List<ReminderItem>();
            foreach (ReminderItem r in Reminders.Items)
            {
                if (r == null || !r.Enabled) continue;
                DateTime due = new DateTime(r.Ticks);
                bool occurs = r.Repeat == 1 || (r.Repeat == 2 && !wknd) || (r.Repeat == 0 && due.Date == now.Date);
                if (!occurs) continue;
                DateTime fired = r.LastFired > 0 ? new DateTime(r.LastFired) : DateTime.MinValue;
                if (fired.Date == now.Date) continue;
                tmp.Add(r);
            }
            tmp.Sort(delegate(ReminderItem a, ReminderItem b) { return a.Ticks.CompareTo(b.Ticks); });
            foreach (ReminderItem r in tmp)
            {
                if (l.Count >= max) break;
                TodoRow tr = new TodoRow();
                tr.Time = new DateTime(r.Ticks).ToString("HH:mm");
                tr.Title = r.Title ?? "";
                l.Add(tr);
            }
        }
        catch { }
        return l;
    }

    static string CsvHas(string csv, string key)
    {
        foreach (string x in (csv ?? "").Split(',')) if (x.Trim() == key) return key;
        return null;
    }
    static bool CsvOn(string csv, string key) { return CsvHas(csv, key) != null; }
    static string CsvToggle(string csv, string key)
    {
        List<string> l = new List<string>();
        bool had = false;
        foreach (string x in (csv ?? "").Split(','))
        {
            string t = x.Trim();
            if (t.Length == 0) continue;
            if (t == key) { had = true; continue; }
            l.Add(t);
        }
        if (!had) l.Add(key);
        return string.Join(",", l.ToArray());
    }

    // 收起态常驻栏「现在有内容的项」（按固定顺序）：没在放歌 / 没在下载 / 没有未读就不占位
    public static List<string> StripItems()
    {
        List<string> l = new List<string>();
        string on = AppData.IslandStrip ?? "";
        if (CsvOn(on, "weather") && HasWeather()) l.Add("weather");
        if (CsvOn(on, "music") && Music.HasTrack) l.Add("music");
        if (CsvOn(on, "todo") && TodoCount() > 0) l.Add("todo");
        if (CsvOn(on, "chat") && UnreadCount() > 0) l.Add("chat");
        if (CsvOn(on, "download") && DownloadPercent() >= 0) l.Add("download");
        return l;
    }

    // 展开页签列表：今日始终在；音乐 / 工具可在右键菜单里开关
    public static List<string> Pages()
    {
        List<string> l = new List<string>();
        l.Add("today");
        if (CsvOn(AppData.IslandPages, "music")) l.Add("music");
        if (CsvOn(AppData.IslandPages, "tools")) l.Add("tools");
        return l;
    }

    static string Clip(string s, int n)
    {
        s = s ?? "";
        return s.Length > n ? s.Substring(0, n) + "…" : s;
    }

    float MW(Graphics g, string s, Font f)
    {
        return g.MeasureString(s, f, 2000, Typo).Width;
    }

    // ---------------- 生命周期 ----------------
    public IslandForm()
    {
        try { curScreen = Screen.PrimaryScreen; } catch { }
        pinned = AppData.IslandPinned;
        Text = "GeGeWu Island";
        BackColor = Color.Black;
        Font = new Font("Microsoft YaHei", 9f);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

        colW = S(168);
        curW = targetW = colW;
        curH = targetH = S(38);
        ClientSize = new Size(curW, curH);
        Place();

        MouseEnter += delegate
        {
            collapseTimer.Stop();
            avoidHold = true;
            if (!expanded) { thin = false; SetExpanded(true); }
        };
        MouseLeave += delegate { if (!pinned) collapseTimer.Start(); };
        MouseDown += OnMouseDownEv;
        MouseMove += OnMouseMoveEv;
        MouseUp += OnMouseUpEv;
        Paint += OnPaint;

        clock = NewTimer(1000, delegate { OnClock(); }); clock.Start();
        collapseTimer = NewTimer(420, delegate
        {
            collapseTimer.Stop();
            if (down || dragging || pinned) return;
            if (!RectangleToScreen(ClientRectangle).Contains(Cursor.Position)) SetExpanded(false);
        });
        animTimer = NewTimer(15, delegate { OnAnim(); });

        ContextMenuStrip cm = BuildMenu();
        ContextMenuStrip = cm;
        UpdateTargets();
    }

    // ---------------- 尺寸 / 位置 ----------------
    int StripChildWidth(Graphics g, string key)
    {
        int ic = S(15), sp = S(4);
        using (Font f = F(12.6f, FontStyle.Bold))
        using (Font fT = F(13f, FontStyle.Bold))
        {
            switch (key)
            {
                case "weather": return ic + sp + (int)Math.Ceiling(MW(g, WxTemp(), f));
                case "music": return S(14) + sp + (int)Math.Ceiling(MW(g, Clip(Music.Track, 6), f)) + S(5) + S(14);
                case "todo": return S(15) + sp + (int)Math.Ceiling(MW(g, (En ? "Todo " : "待办 ") + TodoCount(), f));
                case "chat": return S(15) + S(5) + S(15);
                case "download": return S(15) + sp + (int)Math.Ceiling(MW(g, DownloadPercent() + "%", f));
                case "time": return (int)Math.Ceiling(MW(g, DateTime.Now.ToString("HH:mm"), fT));
            }
        }
        return 0;
    }

    // 内容自然宽度（不含 168 最小宽度）
    int StripWidth()
    {
        Graphics g = Island.MG;
        int w = S(14) * 2 + S(8);   // 左右内边距 + 状态点
        int G = S(9);
        foreach (string k in StripItems()) w += G + S(1) + G + StripChildWidth(g, k);
        w += G + S(1) + G + StripChildWidth(g, "time");
        return w;
    }

    void UpdateTargets()
    {
        colW = Math.Max(S(168), StripWidth());
        if (expanded) { targetW = S(468); targetH = S(196); }
        else if (thin) { targetW = S(160); targetH = S(6); }
        else { targetW = colW; targetH = S(38); }
    }

    Point AnchorPos(string anchor, Rectangle wa, int w, int h)
    {
        int m = S(6), side = S(12), bottom = S(8);
        if (anchor == "tl") return new Point(wa.Left + side, wa.Top + m);
        if (anchor == "tr") return new Point(wa.Right - w - side, wa.Top + m);
        if (anchor == "bc") return new Point(wa.Left + (wa.Width - w) / 2, wa.Bottom - h - bottom);
        return new Point(wa.Left + (wa.Width - w) / 2, wa.Top + m);
    }

    void Place()
    {
        try
        {
            Rectangle wa = curScreen.WorkingArea;
            Point p = AnchorPos(AppData.IslandAnchor, wa, curW, curH);
            if (Location != p) Location = p;
        }
        catch { }
    }

    // ---------------- 分层窗呈现 ----------------
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= (int)WS_EX_LAYERED;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Present();
    }

    void EnsureDib(int w, int h)
    {
        if (dibBmp != null && dibW == w && dibH == h) return;
        ReleaseDib();
        IntPtr screenDC = GetDC(IntPtr.Zero);
        BITMAPINFOHEADER bi = new BITMAPINFOHEADER();
        bi.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
        bi.biWidth = w; bi.biHeight = -h; bi.biPlanes = 1; bi.biBitCount = 32; bi.biCompression = 0;
        IntPtr ppv;
        hDib = CreateDIBSection(screenDC, ref bi, 0, out ppv, IntPtr.Zero, 0);
        ReleaseDC(IntPtr.Zero, screenDC);
        if (hDib == IntPtr.Zero) return;
        dibBmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppArgb, ppv);
        dibW = w; dibH = h;
    }

    void ReleaseDib()
    {
        if (dibBmp != null) { try { dibBmp.Dispose(); } catch { } dibBmp = null; }
        if (hDib != IntPtr.Zero) { DeleteObject(hDib); hDib = IntPtr.Zero; }
        dibW = dibH = 0;
    }

    void SetupGraphics(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
    }

    // 把当前帧画进 DIB 再整窗贴出去：透明圆角由每个像素的 alpha 决定 → 抗锯齿平滑
    void Present()
    {
        if (presenting || IsDisposed || !IsHandleCreated) return;
        int w = Math.Max(1, curW), h = Math.Max(1, curH);
        presenting = true;
        try
        {
            EnsureDib(w, h);
            if (dibBmp == null || hDib == IntPtr.Zero) return;
            using (Graphics g = Graphics.FromImage(dibBmp))
            {
                g.Clear(Color.FromArgb(0, 0, 0, 0));
                SetupGraphics(g);
                Render(g, w, h);
            }
            IntPtr screenDC = GetDC(IntPtr.Zero);
            IntPtr mdc = CreateCompatibleDC(screenDC);
            IntPtr old = SelectObject(mdc, hDib);
            Point dst = new Point(Left, Top), src = Point.Empty;
            Size sz = new Size(w, h);
            BLENDFUNCTION bf = new BLENDFUNCTION();
            bf.BlendOp = 0; bf.BlendFlags = 0; bf.SourceConstantAlpha = 255; bf.AlphaFormat = 1;
            UpdateLayeredWindow(Handle, screenDC, ref dst, ref sz, mdc, ref src, 0, ref bf, ULW_ALPHA);
            SelectObject(mdc, old);
            DeleteDC(mdc);
            ReleaseDC(IntPtr.Zero, screenDC);
        }
        catch { }
        finally { presenting = false; }
    }

    // 探针用：按当前状态直接渲染一张带 alpha 的位图（不经窗口合成）
    public Bitmap Snapshot()
    {
        int w = Math.Max(1, curW), h = Math.Max(1, curH);
        Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.Clear(Color.FromArgb(0, 0, 0, 0));
            SetupGraphics(g);
            Render(g, w, h);
        }
        return b;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ReleaseDib();
        base.Dispose(disposing);
    }

    void ApplySize()
    {
        curW = Math.Max(1, curW); curH = Math.Max(1, curH);
        if (ClientSize.Width != curW || ClientSize.Height != curH) ClientSize = new Size(curW, curH);
        Place();
        Present();
    }

    // 立即按当前状态重排（设置变化 / 颜色切换 / 探针用）
    public void Relayout()
    {
        UpdateTargets();
        curW = targetW; curH = targetH;
        ApplySize();
    }

    void OnAnim()
    {
        int dw = targetW - curW, dh = targetH - curH;
        if (Math.Abs(dw) <= 1 && Math.Abs(dh) <= 1)
        {
            animTimer.Stop();
            curW = targetW; curH = targetH;
            ApplySize();
            return;
        }
        curW += (int)Math.Round(dw * 0.30);
        curH += (int)Math.Round(dh * 0.30);
        if (curW < 1) curW = 1;
        if (curH < 1) curH = 1;
        ApplySize();
    }

    // ---------------- 展开 / 收起 / 图钉 ----------------
    public void SetExpanded(bool on)
    {
        if (expanded == on) return;
        expanded = on;
        if (on) { thin = false; EnsurePage(); }
        UpdateTargets();
        if (!animTimer.Enabled) animTimer.Start();
        Invalidate();
    }

    void SetPinned(bool on)
    {
        pinned = on;
        AppData.IslandPinned = on;
        AppData.SaveSettings();
        if (on)
        {
            avoidHold = true;
            if (!expanded) SetExpanded(true);
        }
        else
        {
            collapseTimer.Stop();
            if (!RectangleToScreen(ClientRectangle).Contains(Cursor.Position)) collapseTimer.Start();
        }
        Invalidate();
    }

    public void TogglePin() { SetPinned(!pinned); }

    void EnsurePage()
    {
        int n = Pages().Count;
        if (page < 0) page = 0;
        if (page >= n) page = Math.Max(0, n - 1);
    }

    public void SetPage(int i)
    {
        int n = Pages().Count;
        if (n <= 0) return;
        page = ((i % n) + n) % n;
        Invalidate();
    }

    public void StepPage(int dir)
    {
        EnsurePage();
        SetPage(page + dir);
    }

    // ---------------- 定时：状态同步 + 避让 ----------------
    void OnClock()
    {
        UpdateAvoidance();
        UpdateTargets();
        if ((curW != targetW || curH != targetH) && !animTimer.Enabled) animTimer.Start();
        Invalidate();
    }

    Rectangle PillRect()
    {
        Rectangle wa = curScreen.WorkingArea;
        int w = Math.Max(S(168), StripWidth()), h = S(38);
        return new Rectangle(AnchorPos(AppData.IslandAnchor, wa, w, h), new Size(w, h));
    }

    // 被前台窗口压住 → 细线；鼠标靠近细线（或恢复后的胶囊）→ 暂时恢复胶囊；窗口让开 → 自动回胶囊
    public void UpdateAvoidance()
    {
        if (pinned || expanded) return;
        Rectangle pill = PillRect();
        Rectangle near = Rectangle.Inflate(pill, S(24), S(16));
        bool inside = near.Contains(Cursor.Position);
        if (avoidHold && !inside) avoidHold = false;
        bool covered = false;
        if (!avoidHold) covered = Island.CoveredByWindow(pill);
        bool wantThin = covered && !avoidHold;
        if (wantThin != thin)
        {
            thin = wantThin;
            UpdateTargets();
            if (!animTimer.Enabled) animTimer.Start();
            Invalidate();
        }
    }

    // ---------------- 鼠标 ----------------
    HitItem HitAt(Point p)
    {
        for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(p)) return hits[i];
        return null;
    }

    void Hit(int x, int y, int w, int h, Action act)
    {
        HitItem it = new HitItem();
        it.R = new Rectangle(x, y, w, h);
        it.Act = act;
        hits.Add(it);
    }

    void OnMouseDownEv(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        down = true; dragging = false;
        dragStart = Cursor.Position;
        dragOrigin = Location;
    }

    void OnMouseMoveEv(object sender, MouseEventArgs e)
    {
        if (down)
        {
            Point cp = Cursor.Position;
            int dx = cp.X - dragStart.X, dy = cp.Y - dragStart.Y;
            if (!dragging && Math.Abs(dx) + Math.Abs(dy) > S(4)) dragging = true;
            if (dragging)
            {
                Location = new Point(dragOrigin.X + dx, dragOrigin.Y + dy);
                Cursor = Cursors.SizeAll;
            }
            return;
        }
        Cursor = HitAt(e.Location) != null ? Cursors.Hand : Cursors.Default;
        if (!thin) Invalidate();
    }

    void OnMouseUpEv(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !down) return;
        down = false;
        if (dragging)
        {
            dragging = false;
            Cursor = Cursors.Default;
            try { curScreen = Screen.FromPoint(Cursor.Position); } catch { }
            AppData.IslandAnchor = Island.NearestAnchor(curScreen.WorkingArea, Bounds);
            AppData.SaveSettings();
            thin = false; avoidHold = true;
            UpdateTargets();
            curW = targetW; curH = targetH;
            ApplySize();
            return;
        }
        if (thin) return;
        HitItem h = HitAt(e.Location);
        if (h != null && h.Act != null) { try { h.Act(); } catch { } Invalidate(); return; }
        // 空白处 / 胶囊单击：切换「保持展开」图钉
        if (expanded) SetPinned(!pinned); else SetPinned(true);
    }

    // ---------------- 右键菜单 ----------------
    ToolStripMenuItem Sub(ContextMenuStrip cm, ContextMenuStrip owner, string title)
    {
        ToolStripMenuItem it = new ToolStripMenuItem(title);
        it.DropDown.Font = new Font("Microsoft YaHei", 9f);
        it.DropDown.BackColor = Theme.FieldBg;
        it.DropDown.ForeColor = Theme.Text;
        return it;
    }

    ToolStripMenuItem CheckItem(string text, bool on, EventHandler click)
    {
        ToolStripMenuItem it = new ToolStripMenuItem(text);
        it.Checked = on;
        if (click != null) it.Click += click;
        return it;
    }

    ContextMenuStrip BuildMenu()
    {
        ContextMenuStrip cm = new ContextMenuStrip();
        Ui.StyleMenu(cm);

        // 强调色
        ToolStripMenuItem skin = new ToolStripMenuItem(I18n.T("islandPaletteTitle"));
        skin.DropDown.Font = new Font("Microsoft YaHei", 9f);
        skin.DropDown.BackColor = Theme.FieldBg;
        skin.DropDown.ForeColor = Theme.Text;
        foreach (string key in IslandPalette.Keys)
        {
            string k = key;
            ToolStripMenuItem it = CheckItem(IslandPalette.Name(k), AppData.IslandPalette == k, delegate { IslandPalette.Apply(k); });
            skin.DropDownItems.Add(it);
        }
        skin.DropDownOpening += delegate
        {
            foreach (ToolStripItem ti in skin.DropDownItems)
            {
                ToolStripMenuItem mi = ti as ToolStripMenuItem;
                if (mi == null) continue;
                for (int i = 0; i < IslandPalette.Keys.Length; i++)
                    if (IslandPalette.Name(IslandPalette.Keys[i]) == mi.Text) mi.Checked = AppData.IslandPalette == IslandPalette.Keys[i];
            }
        };
        cm.Items.Add(skin);

        // 页面（今日固定，音乐 / 工具可开关）
        ToolStripMenuItem pages = new ToolStripMenuItem(I18n.T("islandPagesTitle"));
        pages.DropDown.Font = new Font("Microsoft YaHei", 9f);
        pages.DropDown.BackColor = Theme.FieldBg;
        pages.DropDown.ForeColor = Theme.Text;
        ToolStripMenuItem tpToday = CheckItem(I18n.T("islandPage_today"), true, null);
        tpToday.Enabled = false;
        pages.DropDownItems.Add(tpToday);
        ToolStripMenuItem tpMusic = CheckItem(I18n.T("islandPage_music"), CsvOn(AppData.IslandPages, "music"), null);
        ToolStripMenuItem tpTools = CheckItem(I18n.T("islandPage_tools"), CsvOn(AppData.IslandPages, "tools"), null);
        tpMusic.Click += delegate { AppData.IslandPages = CsvToggle(AppData.IslandPages, "music"); AppData.SaveSettings(); EnsurePage(); UpdateTargets(); if (!animTimer.Enabled) animTimer.Start(); Invalidate(); };
        tpTools.Click += delegate { AppData.IslandPages = CsvToggle(AppData.IslandPages, "tools"); AppData.SaveSettings(); EnsurePage(); UpdateTargets(); if (!animTimer.Enabled) animTimer.Start(); Invalidate(); };
        pages.DropDownItems.Add(tpMusic);
        pages.DropDownItems.Add(tpTools);
        pages.DropDownOpening += delegate { tpMusic.Checked = CsvOn(AppData.IslandPages, "music"); tpTools.Checked = CsvOn(AppData.IslandPages, "tools"); };
        cm.Items.Add(pages);

        // 收起态常驻栏
        ToolStripMenuItem strip = new ToolStripMenuItem(I18n.T("islandStripTitle"));
        strip.DropDown.Font = new Font("Microsoft YaHei", 9f);
        strip.DropDown.BackColor = Theme.FieldBg;
        strip.DropDown.ForeColor = Theme.Text;
        string[] sk = { "weather", "music", "todo", "chat", "download" };
        for (int i = 0; i < sk.Length; i++)
        {
            string k = sk[i];
            ToolStripMenuItem it = CheckItem(I18n.T("islandStrip_" + k), CsvOn(AppData.IslandStrip, k), null);
            it.Click += delegate { AppData.IslandStrip = CsvToggle(AppData.IslandStrip, k); AppData.SaveSettings(); UpdateTargets(); if (!animTimer.Enabled) animTimer.Start(); Invalidate(); };
            strip.DropDownItems.Add(it);
        }
        strip.DropDownOpening += delegate
        {
            int i = 0;
            foreach (ToolStripItem ti in strip.DropDownItems)
            {
                ToolStripMenuItem mi = ti as ToolStripMenuItem;
                if (mi != null && i < sk.Length) mi.Checked = CsvOn(AppData.IslandStrip, sk[i]);
                i++;
            }
        };
        cm.Items.Add(strip);

        // 停靠位置（P2）
        ToolStripMenuItem anchor = new ToolStripMenuItem(I18n.T("islandAnchorTitle"));
        anchor.DropDown.Font = new Font("Microsoft YaHei", 9f);
        anchor.DropDown.BackColor = Theme.FieldBg;
        anchor.DropDown.ForeColor = Theme.Text;
        string[] aks = { "tc", "tl", "tr", "bc" };
        for (int i = 0; i < aks.Length; i++)
        {
            string a = aks[i];
            ToolStripMenuItem it = CheckItem(I18n.T("islandAnchor_" + a), AppData.IslandAnchor == a, delegate { SetAnchor(a, true); });
            anchor.DropDownItems.Add(it);
        }
        anchor.DropDownOpening += delegate
        {
            int i = 0;
            foreach (ToolStripItem ti in anchor.DropDownItems)
            {
                ToolStripMenuItem mi = ti as ToolStripMenuItem;
                if (mi != null && i < aks.Length) mi.Checked = AppData.IslandAnchor == aks[i];
                i++;
            }
        };
        cm.Items.Add(anchor);

        // 大小（P2）
        ToolStripMenuItem sz = new ToolStripMenuItem(I18n.T("islandScaleTitle"));
        sz.DropDown.Font = new Font("Microsoft YaHei", 9f);
        sz.DropDown.BackColor = Theme.FieldBg;
        sz.DropDown.ForeColor = Theme.Text;
        int[] sv = { 80, 100, 140 };
        for (int i = 0; i < sv.Length; i++)
        {
            int v = sv[i];
            ToolStripMenuItem it = CheckItem(v + "%", AppData.IslandScale == v, delegate { SetScale(v); });
            sz.DropDownItems.Add(it);
        }
        sz.DropDownOpening += delegate
        {
            int i = 0;
            foreach (ToolStripItem ti in sz.DropDownItems)
            {
                ToolStripMenuItem mi = ti as ToolStripMenuItem;
                if (mi != null && i < sv.Length) mi.Checked = AppData.IslandScale == sv[i];
                i++;
            }
        };
        cm.Items.Add(sz);

        ToolStripMenuItem pin = CheckItem(I18n.T("islandPinTitle"), AppData.IslandPinned, delegate { SetPinned(!pinned); });
        cm.Items.Add(pin);
        cm.Opening += delegate { pin.Checked = pinned; };

        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add(new ToolStripMenuItem(En ? "Weather" : "天气", null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenWeather(); }));
        cm.Items.Add(new ToolStripMenuItem(En ? "Music" : "音乐", null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenMusic(); }));
        cm.Items.Add(new ToolStripMenuItem(En ? "Todo" : "待办", null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenEvents(); }));
        cm.Items.Add(new ToolStripMenuItem(En ? "Box" : "宝盒", null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenBox(); }));
        cm.Items.Add(new ToolStripMenuItem(En ? "Chat" : "传书", null, delegate { try { ChuanShu.Open(); } catch { } }));
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add(new ToolStripMenuItem(I18n.T("islandResetPos"), null, delegate { SetAnchor("tc", true); AppData.IslandScale = 100; AppData.SaveSettings(); Relayout(); }));
        ToolStripMenuItem off = new ToolStripMenuItem(En ? "Close Island" : "关闭灵动岛");
        off.Click += delegate { Island.Toggle(); };
        cm.Items.Add(off);
        return cm;
    }

    public void SetAnchor(string a, bool save)
    {
        if (a != "tc" && a != "tl" && a != "tr" && a != "bc") a = "tc";
        AppData.IslandAnchor = a;
        if (save) AppData.SaveSettings();
        thin = false; avoidHold = true;
        UpdateTargets();
        curW = targetW; curH = targetH;
        ApplySize();
    }

    public void SetScale(int v)
    {
        if (v != 80 && v != 100 && v != 140) v = 100;
        AppData.IslandScale = v;
        AppData.SaveSettings();
        UpdateTargets();
        if (!animTimer.Enabled) animTimer.Start();
        Invalidate();
    }

    public void RefreshPalette() { Invalidate(); }
    void ShowOnScreen() { Place(); }

    // ================= 绘制 =================
    static PointF Pt(RectangleF r, float x, float y)
    {
        return new PointF(r.X + r.Width * x / 24f, r.Y + r.Height * y / 24f);
    }

    void Txt(Graphics g, string s, Font f, Color c, float x, float y)
    {
        using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, Typo);
    }

    void TxtR(Graphics g, string s, Font f, Color c, float right, float y)
    {
        float w = MW(g, s, f);
        Txt(g, s, f, c, right - w, y);
    }

    // 自绘线性矢量图标（24×24 设计框），替代原来的系统 Emoji
    void DrawIcon(Graphics g, string kind, RectangleF r, Color col, float sw)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (Pen p = new Pen(col, Math.Max(1.2f, sw)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case "cloud":
                        using (GraphicsPath cp = new GraphicsPath())
                        {
                            cp.StartFigure();
                            cp.AddLine(Pt(r, 7, 18), Pt(r, 16.5f, 18));
                            cp.AddBezier(Pt(r, 16.5f, 18), Pt(r, 19.2f, 18), Pt(r, 21, 16.3f), Pt(r, 21, 14));
                            cp.AddBezier(Pt(r, 21, 14), Pt(r, 21, 11.6f), Pt(r, 19.3f, 9.9f), Pt(r, 17, 9.9f));
                            cp.AddBezier(Pt(r, 17, 9.9f), Pt(r, 16.6f, 6.9f), Pt(r, 14.2f, 4.9f), Pt(r, 11.4f, 4.9f));
                            cp.AddBezier(Pt(r, 11.4f, 4.9f), Pt(r, 8.4f, 4.9f), Pt(r, 6.2f, 7.1f), Pt(r, 6, 9.6f));
                            cp.AddBezier(Pt(r, 6, 9.6f), Pt(r, 4.2f, 10.0f), Pt(r, 3, 11.6f), Pt(r, 3, 13.6f));
                            cp.AddBezier(Pt(r, 3, 13.6f), Pt(r, 3, 16.3f), Pt(r, 5.2f, 18), Pt(r, 7, 18));
                            g.DrawPath(p, cp);
                        }
                        break;
                    case "music":
                        g.DrawLine(p, Pt(r, 9, 18), Pt(r, 9, 6));
                        g.DrawLine(p, Pt(r, 19, 16), Pt(r, 19, 4));
                        g.DrawLine(p, Pt(r, 9, 6), Pt(r, 19, 4));
                        g.FillEllipse(new SolidBrush(col), RectF(r, 4.3f, 15.7f, 4.6f, 4.6f));
                        g.FillEllipse(new SolidBrush(col), RectF(r, 14.3f, 13.7f, 4.6f, 4.6f));
                        break;
                    case "todo":
                        using (GraphicsPath tp = HubForm.RoundedPath(Rc(r, 4, 4, 16, 16), Math.Max(2, (int)(r.Width * 4 / 24f))))
                            g.DrawPath(p, tp);
                        g.DrawLines(p, new PointF[] { Pt(r, 8.3f, 12.2f), Pt(r, 10.8f, 14.7f), Pt(r, 15.6f, 9.4f) });
                        break;
                    case "note":
                        using (GraphicsPath np = new GraphicsPath())
                        {
                            np.AddLines(new PointF[] { Pt(r, 6, 3), Pt(r, 15, 3), Pt(r, 19, 7), Pt(r, 19, 21), Pt(r, 6, 21) });
                            np.CloseFigure();
                            g.DrawPath(p, np);
                        }
                        g.DrawLines(p, new PointF[] { Pt(r, 15, 3), Pt(r, 15, 7), Pt(r, 19, 7) });
                        g.DrawLine(p, Pt(r, 9, 12.5f), Pt(r, 15.5f, 12.5f));
                        g.DrawLine(p, Pt(r, 9, 16.5f), Pt(r, 13.5f, 16.5f));
                        break;
                    case "box":
                        g.DrawRectangle(p, r.X + r.Width * 4 / 24f, r.Y + r.Height * 9 / 24f, r.Width * 16 / 24f, r.Height * 11 / 24f);
                        g.DrawLines(p, new PointF[] { Pt(r, 3, 9), Pt(r, 5, 4), Pt(r, 19, 4), Pt(r, 21, 9), Pt(r, 3, 9) });
                        g.DrawLine(p, Pt(r, 12, 4), Pt(r, 12, 9));
                        g.DrawEllipse(p, r.X + r.Width * 6.2f / 24f, r.Y + r.Height * 9.4f / 24f, r.Width * 4.6f / 24f, r.Height * 3.6f / 24f);
                        g.DrawEllipse(p, r.X + r.Width * 13.2f / 24f, r.Y + r.Height * 9.4f / 24f, r.Width * 4.6f / 24f, r.Height * 3.6f / 24f);
                        break;
                    case "chat":
                        using (GraphicsPath sp = new GraphicsPath())
                        {
                            sp.AddLines(new PointF[] { Pt(r, 21, 4), Pt(r, 10.5f, 14.5f), Pt(r, 14.5f, 21), Pt(r, 10.5f, 14.5f), Pt(r, 4, 10.5f) });
                            sp.CloseFigure();
                            g.DrawPath(p, sp);
                        }
                        break;
                    case "search":
                        g.DrawEllipse(p, r.X + r.Width * 4.5f / 24f, r.Y + r.Height * 4.5f / 24f, r.Width * 13f / 24f, r.Height * 13f / 24f);
                        g.DrawLine(p, Pt(r, 16, 16), Pt(r, 20.5f, 20.5f));
                        break;
                    case "download":
                        g.DrawEllipse(p, r.X + r.Width * 3.5f / 24f, r.Y + r.Height * 3.5f / 24f, r.Width * 17f / 24f, r.Height * 17f / 24f);
                        g.DrawLine(p, Pt(r, 12, 7.5f), Pt(r, 12, 15.5f));
                        g.DrawLines(p, new PointF[] { Pt(r, 8.8f, 12.6f), Pt(r, 12, 15.8f), Pt(r, 15.2f, 12.6f) });
                        break;
                    case "pin":
                        using (GraphicsPath pp = new GraphicsPath())
                        {
                            pp.AddLines(new PointF[] { Pt(r, 9, 4), Pt(r, 15, 4), Pt(r, 14, 10), Pt(r, 17.5f, 13.5f), Pt(r, 6.5f, 13.5f), Pt(r, 10, 10) });
                            pp.CloseFigure();
                            g.DrawPath(p, pp);
                        }
                        g.DrawLine(p, Pt(r, 12, 13.5f), Pt(r, 12, 21));
                        break;
                    case "chevL":
                        g.DrawLines(p, new PointF[] { Pt(r, 15, 5), Pt(r, 8, 12), Pt(r, 15, 19) });
                        break;
                    case "chevR":
                        g.DrawLines(p, new PointF[] { Pt(r, 9, 5), Pt(r, 16, 12), Pt(r, 9, 19) });
                        break;
                    case "clock":
                        g.DrawEllipse(p, r.X + r.Width * 3.5f / 24f, r.Y + r.Height * 3.5f / 24f, r.Width * 17f / 24f, r.Height * 17f / 24f);
                        g.DrawLine(p, Pt(r, 12, 7.5f), Pt(r, 12, 12));
                        g.DrawLine(p, Pt(r, 12, 12), Pt(r, 15.5f, 14));
                        break;
                    case "stop":
                        using (SolidBrush b = new SolidBrush(col)) g.FillRectangle(b, r.X + r.Width * 5 / 24f, r.Y + r.Height * 5 / 24f, r.Width * 14 / 24f, r.Height * 14 / 24f);
                        break;
                }
            }
        }
        finally { g.SmoothingMode = old; }
    }

    // 实心播放控制按钮图标（直接按 rect 填充）
    void DrawSolidIcon(Graphics g, string kind, RectangleF r, Color col)
    {
        using (SolidBrush b = new SolidBrush(col))
        {
            if (kind == "play")
            {
                PointF[] p = new PointF[] { Pt(r, 7, 4), Pt(r, 20, 12), Pt(r, 7, 20) };
                g.FillPolygon(b, p);
            }
            else if (kind == "pause")
            {
                g.FillRectangle(b, r.X + r.Width * 7 / 24f, r.Y + r.Height * 5 / 24f, r.Width * 3.4f / 24f, r.Height * 14 / 24f);
                g.FillRectangle(b, r.X + r.Width * 13.6f / 24f, r.Y + r.Height * 5 / 24f, r.Width * 3.4f / 24f, r.Height * 14 / 24f);
            }
            else if (kind == "prev")
            {
                g.FillRectangle(b, r.X + r.Width * 5.5f / 24f, r.Y + r.Height * 5 / 24f, r.Width * 2.4f / 24f, r.Height * 14 / 24f);
                g.FillPolygon(b, new PointF[] { Pt(r, 19, 5), Pt(r, 19, 19), Pt(r, 9, 12) });
            }
            else if (kind == "next")
            {
                g.FillRectangle(b, r.X + r.Width * 16.1f / 24f, r.Y + r.Height * 5 / 24f, r.Width * 2.4f / 24f, r.Height * 14 / 24f);
                g.FillPolygon(b, new PointF[] { Pt(r, 5, 5), Pt(r, 5, 19), Pt(r, 15, 12) });
            }
        }
    }

    static RectangleF RectF(RectangleF r, float x, float y, float w, float h)
    {
        return new RectangleF(r.X + r.Width * x / 24f, r.Y + r.Height * y / 24f, r.Width * w / 24f, r.Height * h / 24f);
    }
    static Rectangle Rc(RectangleF r, float x, float y, float w, float h)
    {
        return new Rectangle((int)Math.Round(r.X + r.Width * x / 24f), (int)Math.Round(r.Y + r.Height * y / 24f),
            (int)Math.Round(r.Width * w / 24f), (int)Math.Round(r.Height * h / 24f));
    }

    // ---- P0：烟熏玻璃底（单色深底 + 内高光边 + 顶部反光，和玻璃坞同一块玻璃语言）----
    void PaintGlass(Graphics g, Rectangle r, int rad, Color accent)
    {
        if (rad > r.Height / 2) rad = r.Height / 2;
        if (rad > r.Width / 2) rad = r.Width / 2;
        using (GraphicsPath gp = HubForm.RoundedPath(r, Math.Max(1, rad)))
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width, Math.Max(2, r.Height + 1)),
                Color.FromArgb(50, 58, 77), Color.FromArgb(21, 27, 41), 90f))
                g.FillPath(bg, gp);
            GraphicsState st = g.Save();
            g.SetClip(gp, CombineMode.Intersect);
            int gh = Math.Max(2, Math.Min(r.Height / 2, S(26)));
            using (LinearGradientBrush hb = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width, gh),
                Color.FromArgb(30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(hb, r.X, r.Y, r.Width, gh);
            g.Restore(st);
            using (Pen rim = new Pen(Color.FromArgb(58, 236, 246, 255), Math.Max(1f, Sf(1.2f))))
                g.DrawPath(rim, gp);
            Rectangle ir = new Rectangle(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
            if (ir.Width > 4 && ir.Height > 4)
                using (GraphicsPath ip = HubForm.RoundedPath(ir, Math.Max(1, rad - 2)))
                using (Pen hi = new Pen(Color.FromArgb(26, 236, 246, 255), 1f))
                    g.DrawPath(hi, ip);
        }
    }

    void PaintThin(Graphics g, Rectangle r, Color accent)
    {
        using (GraphicsPath gp = HubForm.RoundedPath(r, Math.Max(1, r.Height / 2)))
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width + 1, r.Height + 1),
                Color.FromArgb(46, 54, 72), Color.FromArgb(20, 26, 40), 90f))
                g.FillPath(bg, gp);
            using (Pen rim = new Pen(Color.FromArgb(112, 236, 246, 255), 1f)) g.DrawPath(rim, gp);
        }
        float d = Math.Max(3f, S(4));
        using (SolidBrush b = new SolidBrush(accent))
            g.FillEllipse(b, r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
    }

    // ---- 收起态：常驻栏（天气 · 正在播放 · 待办 · 传书未读 · 下载进度 · 时间）----
    void PaintStrip(Graphics g, Rectangle r, Color accent, Color onAccent)
    {
        bool en = AppData.Lang == "en";
        int pad = S(14), G = S(9), d = S(8);
        float cy = r.Y + r.Height / 2f;
        using (Font f = F(12.6f, FontStyle.Bold))
        using (Font fT = F(13f, FontStyle.Bold))
        {
            // 状态点固定在左端；其余内容（各项 + 分隔线 + 时间）整体靠右：空闲时就是「● …… 14:32」
            float sx = r.X + pad, sy = cy - d / 2f;
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(56, accent)))
                g.FillEllipse(glow, sx - S(3), sy - S(3), d + S(6), d + S(6));
            using (SolidBrush b = new SolidBrush(accent)) g.FillEllipse(b, sx, sy, d, d);

            int slack = Math.Max(0, r.Width - StripWidth());
            float x = sx + d + slack;
            List<string> items = StripItems();
            List<string> all = new List<string>(items);
            all.Add("time");
            for (int n = 0; n < all.Count; n++)
            {
                string k = all[n];
                if (n > 0)
                {
                    // 分隔线
                    x += G;
                    using (SolidBrush dv = new SolidBrush(Color.FromArgb(40, 236, 246, 255)))
                        g.FillRectangle(dv, x, cy - S(7), 1, S(14));
                    x += 1 + G;
                }
                float fh = f.GetHeight();
                float ty = cy - fh / 2f + S(0.5f);
                switch (k)
                {
                    case "weather":
                        DrawIcon(g, "cloud", new RectangleF(x, cy - S(7.5f), S(15), S(15)), TextCol, Sf(1.9f));
                        x += S(15) + S(4);
                        Txt(g, WxTemp(), f, TextCol, x, ty);
                        x += MW(g, WxTemp(), f);
                        break;
                    case "music":
                        DrawIcon(g, "music", new RectangleF(x, cy - S(7), S(14), S(14)), accent, Sf(1.9f));
                        x += S(14) + S(4);
                        string mt = Clip(Music.Track, 6);
                        Txt(g, mt, f, TextCol, x, ty);
                        x += MW(g, mt, f) + S(5);
                        // 跳动均衡器（三条竖条，播放时亮强调色）
                        for (int e = 0; e < 3; e++)
                        {
                            float bh = S(e == 1 ? 11 : (e == 0 ? 6 : 8));
                            using (SolidBrush eb = new SolidBrush(Music.Playing ? accent : SubCol))
                                g.FillRectangle(eb, x + e * S(4.5f), cy + S(5.5f) - bh, Math.Max(2f, S(2.6f)), bh);
                        }
                        x += S(14);
                        break;
                    case "todo":
                        DrawIcon(g, "todo", new RectangleF(x, cy - S(7.5f), S(15), S(15)), accent, Sf(1.9f));
                        x += S(15) + S(4);
                        string tt = (en ? "Todo " : "待办 ") + TodoCount();
                        Txt(g, tt, f, TextCol, x, ty);
                        x += MW(g, tt, f);
                        break;
                    case "chat":
                        DrawIcon(g, "chat", new RectangleF(x, cy - S(7.5f), S(15), S(15)), TextCol, Sf(1.9f));
                        x += S(15) + S(5);
                        int un = UnreadCount();
                        string bs = un > 99 ? "99" : un.ToString();
                        float bw = Math.Max(S(15), S(8) + MW(Island.MG, bs, F(9.5f, FontStyle.Bold)));
                        RectangleF br = new RectangleF(x, cy - S(7.5f), bw, S(15));
                        using (GraphicsPath bp = HubForm.RoundedPath(Rectangle.Round(br), S(7)))
                        using (SolidBrush bb = new SolidBrush(BadgeRed)) g.FillPath(bb, bp);
                        using (Font fb = F(9.5f, FontStyle.Bold))
                        using (StringFormat sf = new StringFormat())
                        {
                            sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                            using (SolidBrush tb = new SolidBrush(Color.White))
                                g.DrawString(bs, fb, tb, new RectangleF(br.X, br.Y, br.Width, br.Height), sf);
                        }
                        x += S(15);
                        break;
                    case "download":
                        DrawIcon(g, "download", new RectangleF(x, cy - S(7.5f), S(15), S(15)), accent, Sf(1.9f));
                        x += S(15) + S(4);
                        string ds = DownloadPercent() + "%";
                        Txt(g, ds, f, accent, x, ty);
                        x += MW(g, ds, f);
                        break;
                    case "time":
                        string tm = DateTime.Now.ToString("HH:mm");
                        Txt(g, tm, fT, TextCol, x, cy - fT.GetHeight() / 2f + S(0.5f));
                        x += MW(g, tm, fT);
                        break;
                }
            }
        }
    }

    // ---- 展开态：烟熏玻璃 + 内嵌内容卡（与玻璃坞同款 LiquidCard）+ 当前页面 ----
    void PaintExpanded(Graphics g, Rectangle r, Color accent, Color onAccent)
    {
        int m = S(10);
        Rectangle card = new Rectangle(r.X + m, r.Y + m, r.Width - m * 2, r.Height - m * 2);
        GlassDock.LiquidCard(g, card, S(18), accent, false, 0.62f);

        EnsurePage();
        List<string> pgs = Pages();
        string pg = pgs[page];
        int x0 = card.X + S(14), right = card.Right - S(14);
        int top = card.Y + S(10);

        // 右上角图钉（保持展开）：亮金=已固定；暗色=未固定，点一下固定
        int pd = S(26);
        Rectangle pr = new Rectangle(right - pd, top, pd, pd);
        bool phov = pr.Contains(PointToClient(Cursor.Position));
        if (pinned)
        {
            using (SolidBrush b = new SolidBrush(accent)) g.FillEllipse(b, pr);
            DrawIcon(g, "pin", new RectangleF(pr.X + S(6), pr.Y + S(6), pd - S(12), pd - S(12)), onAccent, Sf(1.9f));
        }
        else
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(phov ? 40 : 18, 255, 255, 255))) g.FillEllipse(b, pr);
            using (Pen pen = new Pen(Color.FromArgb(phov ? 140 : 70, 236, 246, 255), 1f)) g.DrawEllipse(pen, pr);
            DrawIcon(g, "pin", new RectangleF(pr.X + S(6), pr.Y + S(6), pd - S(12), pd - S(12)), phov ? TextCol : SubCol, Sf(1.9f));
        }
        Hit(pr.X, pr.Y, pr.Width, pr.Height, delegate { SetPinned(!pinned); });
        int capRight = pr.X - S(8);

        if (pg == "today") PaintToday(g, card, x0, right, top, capRight, accent, onAccent, pgs);
        else if (pg == "music") PaintMusic(g, card, x0, right, top, capRight, accent, onAccent, pgs);
        else PaintTools(g, card, x0, right, top, capRight, accent, onAccent, pgs);
    }

    // 页眉：金色小标签（图标 + 页名）+ 右侧说明
    void PageHead(Graphics g, int x0, int top, int capRight, string icon, string title, string caption, Color accent)
    {
        DrawIcon(g, icon, new RectangleF(x0, top + S(1), S(13), S(13)), accent, Sf(2f));
        using (Font ft = F(11.5f, FontStyle.Bold))
            Txt(g, title, ft, accent, x0 + S(17), top - S(1));
        if (!string.IsNullOrEmpty(caption))
            using (Font fc = F(10.8f, FontStyle.Regular))
                TxtR(g, caption, fc, Color.FromArgb(170, 190, 206, 224), capRight, top + S(1));
    }

    // 页脚：圆点指示 + ‹ › 箭头 + 右侧提示
    void PageFoot(Graphics g, int cardBottom, int x0, int right, List<string> pgs, string hint, Color accent)
    {
        float cy = cardBottom - S(22);
        float x = x0;
        for (int i = 0; i < pgs.Count; i++)
        {
            bool on = i == page;
            float dw = on ? S(15) : S(5);
            using (GraphicsPath dp = HubForm.RoundedPath(new Rectangle((int)x, (int)(cy - S(2.5f)), (int)dw, S(5)), S(3)))
            using (SolidBrush db = new SolidBrush(on ? accent : Color.FromArgb(72, 236, 246, 255)))
                g.FillPath(db, dp);
            int idx = i;
            Hit((int)x - S(4), (int)(cy - S(9)), (int)dw + S(8), S(18), delegate { SetPage(idx); });
            x += dw + S(5);
        }
        if (pgs.Count > 1)
        {
            x += S(8);
            Rectangle al = new Rectangle((int)x, (int)(cy - S(8)), S(16), S(16));
            Rectangle ar = new Rectangle(al.Right + S(2), al.Top, S(16), S(16));
            DrawIcon(g, "chevL", new RectangleF(al.X + S(2), al.Y + S(2), S(12), S(12)), SubCol, Sf(2f));
            DrawIcon(g, "chevR", new RectangleF(ar.X + S(2), ar.Y + S(2), S(12), S(12)), SubCol, Sf(2f));
            Hit(al.X, al.Y, al.Width, al.Height, delegate { StepPage(-1); });
            Hit(ar.X, ar.Y, ar.Width, ar.Height, delegate { StepPage(1); });
        }
        if (!string.IsNullOrEmpty(hint))
            using (Font fh = F(10.5f, FontStyle.Regular))
                TxtR(g, hint, fh, Color.FromArgb(160, 190, 206, 224), right, cy - fh.GetHeight() / 2f);
    }

    // ---- 页 1：今日 ----
    void PaintToday(Graphics g, Rectangle card, int x0, int right, int top, int capRight, Color accent, Color onAccent, List<string> pgs)
    {
        PageHead(g, x0, top, capRight, "clock", En ? "Today" : "今日",
            (En ? "Today in front: " : "今日前台使用 ") + ScreenTimeData.Fmt(ScreenTimeData.TodaySeconds()), accent);

        // 大号时间 + 日期 / 天气
        int ty = card.Y + S(26);
        using (Font fb = F(34f, FontStyle.Bold))
            Txt(g, DateTime.Now.ToString("HH:mm"), fb, TextCol, x0, ty);
        int tx = x0 + S(114);
        using (Font fd = F(12.5f, FontStyle.Regular))
            Txt(g, DateTime.Now.ToString(En ? "MMM d ddd" : "M月d日 dddd", new CultureInfo(En ? "en-US" : "zh-CN")), fd, TextCol, tx, ty + S(3));
        if (HasWeather())
        {
            DrawIcon(g, "cloud", new RectangleF(tx, ty + S(24), S(15), S(15)), accent, Sf(1.9f));
            using (Font fw = F(12f, FontStyle.Regular))
                Txt(g, WxLine(), fw, SubCol, tx + S(19), ty + S(23));
        }
        // 分隔线
        using (SolidBrush dv = new SolidBrush(Color.FromArgb(32, 236, 246, 255)))
            g.FillRectangle(dv, x0, card.Y + S(82), right - x0, 1);

        // 今日待办（最多 2 条）
        List<TodoRow> rows = TodayRows(2);
        int ry = card.Y + S(88);
        using (Font ft = F(12f, FontStyle.Bold))
        using (Font fx = F(13f, FontStyle.Regular))
        {
            if (rows.Count == 0)
            {
                Txt(g, En ? "Nothing left on today's list" : "今日待办已清空，歇一会儿", fx, SubCol, x0, ry + S(6));
            }
            else
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    int y = ry + i * S(28);
                    bool hov = new Rectangle(x0, y, right - x0, S(27)).Contains(PointToClient(Cursor.Position));
                    if (hov)
                        using (GraphicsPath hp = HubForm.RoundedPath(new Rectangle(x0 - S(4), y, right - x0 + S(8), S(26)), S(7)))
                        using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                            g.FillPath(hb, hp);
                    using (GraphicsPath cb = HubForm.RoundedPath(new Rectangle(x0, y + S(6), S(15), S(15)), S(4)))
                    using (Pen cp = new Pen(Color.FromArgb(130, 236, 246, 255), Sf(1.6f)))
                        g.DrawPath(cp, cb);
                    Txt(g, rows[i].Time, ft, accent, x0 + S(24), y + S(4));
                    Txt(g, rows[i].Title, fx, TextCol, x0 + S(66), y + S(3));
                    DrawIcon(g, "chevR", new RectangleF(right - S(12), y + S(7), S(11), S(11)), Color.FromArgb(120, 190, 206, 224), Sf(1.9f));
                    Hit(x0 - S(4), y, right - x0 + S(8), S(27), delegate { if (TrayApp.Current != null) TrayApp.Current.OpenEvents(); });
                }
            }
        }
        int tc = TodoCount();
        string hint = (tc > 0 ? (En ? tc + " open · scroll to flip" : "今日待办 " + tc + " 项 · 滚轮翻页") : (En ? "Scroll to flip" : "滚轮翻页"));
        PageFoot(g, card.Bottom, x0, right, pgs, hint, accent);
    }

    // ---- 页 2：音乐 ----
    void PaintMusic(Graphics g, Rectangle card, int x0, int right, int top, int capRight, Color accent, Color onAccent, List<string> pgs)
    {
        bool has = Music.HasTrack;
        PageHead(g, x0, top, capRight, "music", En ? "Music" : "音乐",
            has ? ((Music.Playing ? (En ? "Now playing" : "正在播放") : (En ? "Paused" : "已暂停")) + " · MusicPlayer") : "MusicPlayer", accent);

        int cy = card.Y + S(30);
        int cs = S(84);
        if (!has)
        {
            // 没在放歌：占位 + 点一下打开播放器
            using (GraphicsPath cp = HubForm.RoundedPath(new Rectangle(x0, cy, cs, cs), S(14)))
            using (LinearGradientBrush cb = new LinearGradientBrush(new Rectangle(x0, cy, cs + 1, cs + 1), Color.FromArgb(58, 66, 86), Color.FromArgb(34, 40, 58), 60f))
                g.FillPath(cb, cp);
            DrawIcon(g, "music", new RectangleF(x0 + S(25), cy + S(25), S(34), S(34)), SubCol, Sf(2.2f));
            using (Font f1 = F(16f, FontStyle.Bold))
                Txt(g, En ? "Nothing playing" : "还没有在播放", f1, TextCol, x0 + cs + S(14), cy + S(20));
            using (Font f2 = F(12f, FontStyle.Regular))
                Txt(g, En ? "Tap to open the music player →" : "点这里打开音乐播放器 →", f2, SubCol, x0 + cs + S(14), cy + S(46));
            Hit(x0, cy, right - x0, cs + S(8), delegate { if (TrayApp.Current != null) TrayApp.Current.OpenMusic(); });
        }
        else
        {
            // 封面（渐变色块 + 音符）
            using (GraphicsPath cp = HubForm.RoundedPath(new Rectangle(x0, cy, cs, cs), S(14)))
            {
                using (LinearGradientBrush cb = new LinearGradientBrush(new Rectangle(x0, cy, cs + 1, cs + 1), Color.FromArgb(204, 110, 78), Color.FromArgb(72, 62, 112), 55f))
                    g.FillPath(cb, cp);
                using (SolidBrush hl = new SolidBrush(Color.FromArgb(70, 245, 196, 130)))
                    g.FillEllipse(hl, x0 + S(4), cy + S(2), S(46), S(42));
                DrawIcon(g, "music", new RectangleF(x0 + S(26), cy + S(26), S(32), S(32)), Color.FromArgb(235, 255, 255, 255), Sf(1.9f));
            }
            Hit(x0, cy, cs, cs, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenMusic(); });

            int tx = x0 + cs + S(13);
            int tw = right - tx;
            using (Font fs = F(17f, FontStyle.Bold))
                Txt(g, Clip(Music.Track, 14), fs, TextCol, tx, cy - S(2));
            using (Font fa = F(12f, FontStyle.Regular))
                Txt(g, Clip(Music.Artist, 18), fa, SubCol, tx, cy + S(23));

            // 进度条
            float py = cy + S(50);
            using (GraphicsPath tb = HubForm.RoundedPath(new Rectangle(tx, (int)py, tw, S(4)), S(2)))
            using (SolidBrush tbb = new SolidBrush(Color.FromArgb(42, 236, 246, 255)))
                g.FillPath(tbb, tb);
            float pct = Music.LenSec > 0 ? Math.Max(0f, Math.Min(1f, (float)Music.PosSec / Music.LenSec)) : 0f;
            int fw = (int)(tw * pct);
            if (fw > S(2))
                using (GraphicsPath fb2 = HubForm.RoundedPath(new Rectangle(tx, (int)py, fw, S(4)), S(2)))
                using (SolidBrush fbb = new SolidBrush(accent))
                    g.FillPath(fbb, fb2);
            float kd = S(10);
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, tx + fw - kd / 2f, py + S(2) - kd / 2f, kd, kd);

            using (Font ft2 = F(10.5f, FontStyle.Regular))
            {
                Txt(g, MMSS(Music.PosSec), ft2, SubCol, tx, py + S(6));
                TxtR(g, MMSS(Music.LenSec), ft2, SubCol, right, py + S(6));
            }

            // 控制按钮：上一首 / 播放·暂停 / 下一首
            int ccy = cy + S(84);
            int cx = tx + tw / 2;
            int rSide = S(14), rPlay = S(17), gapC = S(13);
            Rectangle rp = new Rectangle(tx + tw / 2 - rPlay, ccy - rPlay, rPlay * 2, rPlay * 2);
            Rectangle rprev = new Rectangle(rp.X - gapC - rSide * 2, ccy - rSide, rSide * 2, rSide * 2);
            Rectangle rnext = new Rectangle(rp.Right + gapC, ccy - rSide, rSide * 2, rSide * 2);

            using (SolidBrush sb = new SolidBrush(Color.FromArgb(18, 255, 255, 255))) { g.FillEllipse(sb, rprev); g.FillEllipse(sb, rnext); }
            using (Pen sp = new Pen(Color.FromArgb(36, 236, 246, 255), 1f)) { g.DrawEllipse(sp, rprev); g.DrawEllipse(sp, rnext); }
            DrawSolidIcon(g, "prev", new RectangleF(rprev.X + rSide * 0.42f, rprev.Y + rSide * 0.42f, rSide * 1.16f, rSide * 1.16f), TextCol);
            DrawSolidIcon(g, "next", new RectangleF(rnext.X + rSide * 0.42f, rnext.Y + rSide * 0.42f, rSide * 1.16f, rSide * 1.16f), TextCol);

            using (SolidBrush pb = new SolidBrush(accent)) g.FillEllipse(pb, rp);
            string pk = Music.Playing ? "pause" : "play";
            DrawSolidIcon(g, pk, new RectangleF(rp.X + rPlay * 0.62f, rp.Y + rPlay * 0.62f, rPlay * 0.76f, rPlay * 0.76f), onAccent);

            Hit(rprev.X - S(3), rprev.Y - S(3), rprev.Width + S(6), rprev.Height + S(6), delegate { if (Music.Prev != null) Music.Prev(); });
            Hit(rp.X - S(3), rp.Y - S(3), rp.Width + S(6), rp.Height + S(6), delegate { if (Music.Toggle != null) Music.Toggle(); });
            Hit(rnext.X - S(3), rnext.Y - S(3), rnext.Width + S(6), rnext.Height + S(6), delegate { if (Music.Next != null) Music.Next(); });
        }
        PageFoot(g, card.Bottom, x0, right, pgs, En ? "Tap cover to open player" : "点封面打开播放器", accent);
    }

    static string MMSS(int sec)
    {
        if (sec < 0) sec = 0;
        return (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
    }

    // ---- 页 3：工具（原 7 个入口，矢量图标）----
    void PaintTools(Graphics g, Rectangle card, int x0, int right, int top, int capRight, Color accent, Color onAccent, List<string> pgs)
    {
        PageHead(g, x0, top, capRight, "box", En ? "Tools" : "工具", En ? "7 shortcuts · vector icons" : "原 7 个入口 · 矢量图标", accent);
        string[] names = En
            ? new string[] { "Weather", "Music", "Todo", "Notes", "Box", "Chat", "Search" }
            : new string[] { "天气", "音乐", "待办", "便签", "宝盒", "传书", "搜索" };
        Action[] acts =
        {
            delegate { if (TrayApp.Current != null) TrayApp.Current.OpenWeather(); },
            delegate { if (TrayApp.Current != null) TrayApp.Current.OpenMusic(); },
            delegate { if (TrayApp.Current != null) TrayApp.Current.OpenEvents(); },
            delegate { try { Notes.ShowHub(); } catch { } },
            delegate { if (TrayApp.Current != null) TrayApp.Current.OpenBox(); },
            delegate { try { ChuanShu.Open(); } catch { } },
            delegate { if (TrayApp.Current != null) TrayApp.Current.Search(); }
        };
        int n = ToolKeys.Length;
        int span = right - x0;
        int gap = S(8);
        int cell = (span - gap * (n - 1)) / n;
        int sq = Math.Min(S(40), cell);
        int y = card.Y + S(40);
        Point mp = PointToClient(Cursor.Position);
        for (int i = 0; i < n; i++)
        {
            int cx = x0 + i * (cell + gap) + (cell - sq) / 2;
            Rectangle sr = new Rectangle(cx, y, sq, sq);
            bool hov = new Rectangle(x0 + i * (cell + gap), y - S(2), cell, S(66)).Contains(mp);
            using (GraphicsPath sp = HubForm.RoundedPath(sr, S(11)))
            {
                if (hov)
                {
                    using (SolidBrush b = new SolidBrush(accent)) g.FillPath(b, sp);
                }
                else
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(sr.X, sr.Y, sr.Width + 1, sr.Height + 1),
                        Color.FromArgb(28, 255, 255, 255), Color.FromArgb(12, 255, 255, 255), 90f))
                        g.FillPath(lb, sp);
                    using (Pen pen = new Pen(Color.FromArgb(36, 236, 246, 255), 1f)) g.DrawPath(pen, sp);
                }
            }
            float isz = sq * 0.50f;
            DrawIcon(g, ToolIcons[i], new RectangleF(sr.X + (sq - isz) / 2f, sr.Y + (sq - isz) / 2f, isz, isz),
                hov ? onAccent : Color.FromArgb(223, 233, 247), Sf(1.9f));
            using (Font fl = F(11.5f, hov ? FontStyle.Bold : FontStyle.Regular))
            {
                string nm = names[i];
                float lw = MW(g, nm, fl);
                Txt(g, nm, fl, hov ? Color.White : Color.FromArgb(219, 229, 243), sr.X + (sq - lw) / 2f, sr.Bottom + S(4));
            }
            Action act = acts[i];
            Hit(x0 + i * (cell + gap), y - S(2), cell, S(66), delegate { act(); });
        }
        PageFoot(g, card.Bottom, x0, right, pgs, En ? "Right-click island → Pages to toggle / reorder" : "右键灵动岛 →「页面」可开关页面", accent);
    }

    // ================= 绘制 =================
    // 画到逻辑表面 (0,0,w,h)：窗口呈现（Present）与探针快照（Snapshot）共用
    void Render(Graphics g, int w, int h)
    {
        hits.Clear();
        if (w <= 2 || h <= 2) return;
        Rectangle r = new Rectangle(0, 0, w, h);
        IslandPalette.Spec pal = IslandPalette.Current;
        Color accent = pal.Accent, onAccent = pal.OnAccent;

        if (thin && !expanded) { PaintThin(g, r, accent); return; }

        int rad = expanded ? S(26) : h / 2;
        PaintGlass(g, r, rad, accent);
        if (!expanded) { PaintStrip(g, r, accent, onAccent); return; }
        if (w < S(300)) return;   // 展开动画最初几帧还不够宽，先不画内容（避免半截文字）
        PaintExpanded(g, r, accent, onAccent);
    }

    void OnPaint(object sender, PaintEventArgs ev) { Present(); }
}