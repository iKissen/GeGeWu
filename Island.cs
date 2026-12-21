using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DesktopGrids;

// 灵动岛（桌面方格并入版）
// · 收起态 = 左右对半的双色胶囊 168×38：左半强调色实块放天气（纯内网/无有效天气回退星期+日期），
//   右半底色渐变按优先级放活动/喝水提醒 › 格格坞消息（图标 + 角标，1–9、>9 显 9+，可切圆点）› 时间；被窗口压住收 6px 细线
// · 展开态 = 720 宽：左侧 64px 槽位放一枚紧凑玻璃胶囊（4 槽高，滚轮隐式翻页：音乐/待办/极磁/搜索 ｜ 传书/宝盒/天气）
//   + 右侧标签行（文档固定第一 + 其余可编辑标签 + 消息小标签 + 排数切换）+ 10 列 44px 图标排
//   （默认 1 排 10 个，可切 2 排 20 个，超出底部出 4px 滑条；1/2 排统一高 210，单排网格垂直居中；文件夹和普通文件常显名称，程序项默认只显示图标、悬停才出名称）
// · 标签即方格（继续读写 grids.ini 的 GridCfg）：右键标签 重命名 / 上移 / 下移 / 新建 / 删除，文档固定不可改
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

    // 配色 / 消息来源切换后立刻重绘，不必重启
    public static void Refresh()
    {
        if (form != null && !form.IsDisposed) form.RefreshPalette();
    }

    // 设置变化（停靠 / 缩放 / 图钉 / 标签）后重排
    public static void Relayout()
    {
        if (form != null && !form.IsDisposed) form.Relayout();
    }

    // 标签被其他入口改过后刷新数据
    public static void RefreshTags()
    {
        if (form != null && !form.IsDisposed) form.RefreshAll(true);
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

// 滚轮在本岛范围内：展开态横向滚动图标列（不抢焦点；应用级消息过滤）
class IslandWheelFilter : IMessageFilter
{
    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != 0x020A) return false;   // WM_MOUSEWHEEL
        IslandForm f = Island.Form;
        if (f == null || f.IsDisposed || !f.Visible || !f.Expanded) return false;
        try { if (!f.Bounds.Contains(Cursor.Position)) return false; } catch { return false; }
        int delta = (short)((long)m.WParam >> 16);
        f.HandleWheel(delta);
        return true;
    }
}

// 8 套双色胶囊配色（草稿 v2）：收起态左半强调色实块 / 右半底色渐变，展开态同一套变量
static class IslandPalette
{
    public static readonly string[] Keys = { "obsidian", "pearl", "sakura", "mint", "sky", "amber", "violet", "cocoa" };

    public class Spec
    {
        public Color Bg1, Bg2, Text, Sub, Tile, TileH, Accent, OnAccent;
        public int InnerHi;
        public Color InnerColor { get { return Color.FromArgb(InnerHi, 255, 255, 255); } }
    }

    static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

    static readonly Dictionary<string, Spec> Specs = new Dictionary<string, Spec>
    {
        { "obsidian", new Spec { Bg1 = C(38,40,47),   Bg2 = C(18,19,23),   Text = C(246,248,252), Sub = C(172,181,198), Tile = C(46,49,58),    TileH = C(64,68,80),    Accent = C(255,159,10), OnAccent = C(40,26,6),    InnerHi = 26 } },
        { "pearl",    new Spec { Bg1 = C(252,253,255), Bg2 = C(232,236,242), Text = C(29,35,48),   Sub = C(96,106,124),  Tile = C(238,241,247), TileH = C(220,226,236), Accent = C(52,120,246), OnAccent = C(255,255,255), InnerHi = 90 } },
        { "sakura",   new Spec { Bg1 = C(255,240,245), Bg2 = C(246,214,225), Text = C(104,40,63),  Sub = C(154,92,116),  Tile = C(250,226,235), TileH = C(244,202,217), Accent = C(231,84,128), OnAccent = C(255,255,255), InnerHi = 90 } },
        { "mint",     new Spec { Bg1 = C(238,252,246), Bg2 = C(206,238,225), Text = C(24,86,67),   Sub = C(74,132,113),  Tile = C(222,244,234), TileH = C(198,232,217), Accent = C(48,190,138), OnAccent = C(12,62,45),    InnerHi = 90 } },
        { "sky",      new Spec { Bg1 = C(238,248,255), Bg2 = C(202,226,247), Text = C(27,72,112),  Sub = C(80,124,158),  Tile = C(220,238,252), TileH = C(196,221,244), Accent = C(10,132,255), OnAccent = C(255,255,255), InnerHi = 90 } },
        { "amber",    new Spec { Bg1 = C(255,248,235), Bg2 = C(246,220,179), Text = C(113,65,19),  Sub = C(153,108,62),  Tile = C(250,234,206), TileH = C(242,215,170), Accent = C(245,149,35), OnAccent = C(52,32,6),     InnerHi = 102 } },
        { "violet",   new Spec { Bg1 = C(246,242,255), Bg2 = C(220,209,246), Text = C(70,50,112),  Sub = C(116,98,154),  Tile = C(232,224,250), TileH = C(214,201,243), Accent = C(138,106,240), OnAccent = C(255,255,255), InnerHi = 90 } },
        { "cocoa",    new Spec { Bg1 = C(250,242,234), Bg2 = C(222,199,177), Text = C(84,57,39),   Sub = C(132,101,76),  Tile = C(238,220,203), TileH = C(221,197,174), Accent = C(158,104,64), OnAccent = C(255,255,255), InnerHi = 90 } }
    };

    public static bool IsValid(string key)
    {
        return !string.IsNullOrEmpty(key) && Specs.ContainsKey(key);
    }

    public static Spec Get(string key)
    {
        Spec s;
        return Specs.TryGetValue(key ?? "", out s) ? s : Specs["obsidian"];
    }

    public static Spec Current
    {
        get { return Get(AppData.IslandPalette); }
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

    // 双色胶囊底：左半强调色实块 + 右半底色渐变 + 中缝 + 上半高光（真实胶囊与设置页配色预览共用）
    public static void PaintCapsule(Graphics g, int w, int h, Spec sp, float seamW)
    {
        using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h + 1), sp.Bg1, sp.Bg2, 90f))
            g.FillRectangle(bg, 0, 0, w, h);
        int half = w / 2;
        using (SolidBrush ab = new SolidBrush(sp.Accent)) g.FillRectangle(ab, 0, 0, half, h);
        using (SolidBrush seam = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
            g.FillRectangle(seam, half, 0, Math.Max(1f, seamW), h);
        int hh = Math.Max(2, h / 2);
        using (LinearGradientBrush hb = new LinearGradientBrush(new Rectangle(0, 0, w + 1, hh), sp.InnerColor, Color.FromArgb(0, 255, 255, 255), 90f))
            g.FillRectangle(hb, 0, 0, w, hh);
    }
}

// 消息来源：待办(活动+喝水) › 微信 › 钉钉 › 飞书 › QQ › 格格传书
// 待办 / 传书读原生计数；微信 / 钉钉 / 飞书 / QQ 低频(约 5s)读窗口标题里的未读数字 (3) / (12)，读不到不显示，不装钩子不读内容
static class IslandMsgs
{
    public class Src { public string Key; public int Count; public bool Hot; public string Label; }

    public static readonly string[] Order = { "todo", "wechat", "ding", "feishu", "qq", "chuanshu" };
    static readonly Dictionary<string, int> outside = new Dictionary<string, int>();
    static DateTime lastPoll = DateTime.MinValue;
    static readonly Regex UnreadRe = new Regex(@"[\(（\[]\s*(\d+)\s*[\)）\]]", RegexOptions.Compiled);

    public static bool Enabled(string key)
    {
        foreach (string x in (AppData.IslandMsgSources ?? "").Split(','))
            if (x.Trim() == key) return true;
        return false;
    }

    public static void Toggle(string key)
    {
        List<string> l = new List<string>();
        bool had = false;
        foreach (string x in (AppData.IslandMsgSources ?? "").Split(','))
        {
            string t = x.Trim();
            if (t.Length == 0) continue;
            if (t == key) { had = true; continue; }
            l.Add(t);
        }
        if (!had) l.Add(key);
        AppData.IslandMsgSources = string.Join(",", l.ToArray());
        AppData.SaveSettings();
        if (Island.Form != null) Island.Form.RefreshMsgs();
    }

    static int ParseUnread(string title)
    {
        if (string.IsNullOrEmpty(title)) return 0;
        int max = 0;
        try
        {
            foreach (Match m in UnreadRe.Matches(title))
            {
                int n;
                if (int.TryParse(m.Groups[1].Value, out n) && n > max) max = n;
            }
        }
        catch { }
        return max;
    }

    static bool IsProc(string proc, string key)
    {
        if (key == "wechat") return proc == "wechat" || proc == "weixin";
        if (key == "ding") return proc == "dingtalk";
        if (key == "feishu") return proc == "feishu" || proc == "lark";
        if (key == "qq") return proc == "qq" || proc == "tim";
        return false;
    }

    // 低频轮询其他软件窗口标题未读数（5s 节流）
    public static void Poll(bool force)
    {
        DateTime now = DateTime.Now;
        if (!force && (now - lastPoll).TotalMilliseconds < 4500) return;
        lastPoll = now;
        Dictionary<string, int> found = new Dictionary<string, int>();
        found["wechat"] = 0; found["ding"] = 0; found["feishu"] = 0; found["qq"] = 0;
        try
        {
            Process[] ps = Process.GetProcesses();
            foreach (Process p in ps)
            {
                try
                {
                    string pn = (p.ProcessName ?? "").ToLowerInvariant();
                    string key = null;
                    foreach (string k in new string[] { "wechat", "ding", "feishu", "qq" })
                        if (IsProc(pn, k)) { key = k; break; }
                    if (key == null) continue;
                    string t = "";
                    try { t = p.MainWindowTitle ?? ""; } catch { }
                    int n = ParseUnread(t);
                    if (n > found[key]) found[key] = n;
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
        lock (outside)
        {
            foreach (KeyValuePair<string, int> kv in found) outside[kv.Key] = kv.Value;
        }
    }

    static bool TodoDue()
    {
        try
        {
            if (!AppData.EventsEnabled) return false;
            DateTime now = DateTime.Now;
            foreach (ReminderItem r in Reminders.Items)
            {
                if (r == null || !r.Enabled || r.Repeat == 0) continue;
                DateTime due = new DateTime(r.Ticks);
                DateTime t = new DateTime(now.Year, now.Month, now.Day, due.Hour, due.Minute, 0);
                if (Math.Abs((now - t).TotalMinutes) <= 2.0) return true;
            }
        }
        catch { }
        return false;
    }

    public static List<Src> TestOverride;   // 仅供探针注入确定性的消息数据
    public static List<Src> Active()
    {
        if (TestOverride != null) return TestOverride;
        Poll(false);
        List<Src> l = new List<Src>();
        foreach (string k in Order)
        {
            if (!Enabled(k)) continue;
            Src s = new Src();
            s.Key = k;
            s.Label = I18n.T("islandSrc_" + k);
            if (k == "todo")
            {
                try { s.Count = AppData.EventsEnabled ? Reminders.TodayOpenCount() : 0; } catch { s.Count = 0; }
                s.Hot = TodoDue();
            }
            else if (k == "chuanshu")
            {
                try { s.Count = ChuanShu.TotalUnread(); } catch { s.Count = 0; }
            }
            else
            {
                lock (outside) { int v; if (outside.TryGetValue(k, out v)) s.Count = v; }
            }
            if (s.Count > 0) l.Add(s);
        }
        return l;
    }

    public static string Summary()
    {
        List<Src> a = Active();
        if (a.Count == 0) return "";
        StringBuilder sb = new StringBuilder();
        foreach (Src s in a)
        {
            if (sb.Length > 0) sb.Append(" · ");
            sb.Append(s.Label).Append(' ').Append(s.Count);
        }
        return sb.ToString();
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

    // 点消息来源：待办 → 打开待办面板；传书 → 打开传书；其他 → 把对应软件窗口提到最前
    public static void Activate(string key)
    {
        if (key == "todo") { if (TrayApp.Current != null) TrayApp.Current.OpenEvents(); return; }
        if (key == "chuanshu") { try { ChuanShu.Open(); } catch { } return; }
        try
        {
            Process[] ps = Process.GetProcesses();
            foreach (Process p in ps)
            {
                try
                {
                    string pn = (p.ProcessName ?? "").ToLowerInvariant();
                    if (IsProc(pn, key) && p.MainWindowHandle != IntPtr.Zero) { SetForegroundWindow(p.MainWindowHandle); return; }
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
    }
}

// 标签（= 方格 GridCfg）与条目（桌面文件/文件夹、方格目录内容）的数据访问 + 新建/重命名/移动/删除 + 启动收回/退出释放
static class IslandGrids
{
    public const string DeskKey = "desk";
    public class Tag { public string Key, Title; public GridCfg Cfg; public bool Fixed; public int Count; }
    public class Item { public string Path, Name, Label; public bool IsDir; }

    static bool HiddenPath(string p)
    {
        try { return (File.GetAttributes(p) & (FileAttributes.Hidden | FileAttributes.System)) != 0; }
        catch { return true; }
    }

    // 默认标签短名：优先 Label；否则中文取前 2 字、英文取前 4 字母
    public static string ShortGridName(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) return "";
        int han = 0;
        for (int i = 0; i < name.Length; i++) if (name[i] >= 0x4E00 && name[i] <= 0x9FFF) han++;
        if (han > 0) return name.Length > 2 ? name.Substring(0, 2) : name;
        return name.Length > 4 ? name.Substring(0, 4) : name;
    }

    public static string TagTitle(GridCfg g)
    {
        if (g == null) return "";
        string s = (g.Label ?? "").Trim();
        return s.Length > 0 ? s : ShortGridName(g.Name);
    }

    static bool IsResident(GridCfg g) { return g != null && (g.Kind == "file" || g.Kind == "folder"); }

    // 程序项（快捷方式 / 便携程序）：图标本身可辨认，默认只显示图标、悬停再出名称；
    // 文件夹和普通文件使用通用图标，必须常显名称才能区分。
    public static bool IsProgramItem(string path, bool isDir)
    {
        if (isDir) return false;
        string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
        return ext == ".lnk" || ext == ".url" || ext == ".appref-ms" || ext == ".exe";
    }

    // 可编辑标签：启用中的普通方格按 Order 升序（Order 相同按原顺序）
    public static List<GridCfg> EditableGrids()
    {
        List<KeyValuePair<int, GridCfg>> tmp = new List<KeyValuePair<int, GridCfg>>();
        for (int i = 0; i < AppData.Grids.Count; i++)
        {
            GridCfg g = AppData.Grids[i];
            if (!g.Enabled || IsResident(g)) continue;
            tmp.Add(new KeyValuePair<int, GridCfg>(i, g));
        }
        tmp.Sort(delegate(KeyValuePair<int, GridCfg> a, KeyValuePair<int, GridCfg> b)
        {
            int c = a.Value.Order.CompareTo(b.Value.Order);
            return c != 0 ? c : a.Key.CompareTo(b.Key);
        });
        List<GridCfg> l = new List<GridCfg>();
        foreach (KeyValuePair<int, GridCfg> kv in tmp) l.Add(kv.Value);
        return l;
    }

    public static GridCfg FindByKey(string key)
    {
        if (string.IsNullOrEmpty(key) || !key.StartsWith("g:")) return null;
        string nm = key.Substring(2);
        foreach (GridCfg g in AppData.Grids) if (g.Name == nm) return g;
        return null;
    }

    public static string KeyOf(GridCfg g) { return "g:" + g.Name; }

    static Item MakeItem(string path, bool isDir)
    {
        Item it = new Item();
        it.Path = path; it.IsDir = isDir; it.Name = Path.GetFileName(path);
        string label = it.Name;
        if (!isDir)
        {
            string ext = Path.GetExtension(label).ToLowerInvariant();
            if (ext == ".lnk" || ext == ".url") label = Path.GetFileNameWithoutExtension(label);
        }
        it.Label = label;
        return it;
    }

    static int CompareName(string a, string b) { return string.Compare(a, b, StringComparison.OrdinalIgnoreCase); }

    public static List<Item> Items(string key)
    {
        List<Item> l = new List<Item>();
        if (key == DeskKey)
        {
            try
            {
                List<string> dirs = new List<string>(Directory.GetDirectories(AppData.Desktop));
                dirs.Sort(delegate(string a, string b) { return CompareName(Path.GetFileName(a), Path.GetFileName(b)); });
                foreach (string d in dirs)
                {
                    if (Path.GetFileName(d).Length == 0) continue;
                    l.Add(MakeItem(d, true));
                }
                List<string> files = new List<string>(Directory.GetFiles(AppData.Desktop));
                files.Sort(delegate(string a, string b)
                {
                    int c = CompareName(Path.GetExtension(a), Path.GetExtension(b));
                    return c != 0 ? c : CompareName(Path.GetFileName(a), Path.GetFileName(b));
                });
                foreach (string f in files)
                {
                    string nm = Path.GetFileName(f);
                    if (nm.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if (HiddenPath(f)) continue;
                    // 文档标签只收文件和文件夹，快捷方式（程序入口）不显示
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".lnk" || ext == ".url" || ext == ".appref-ms") continue;
                    l.Add(MakeItem(f, false));
                }
            }
            catch { }
            return l;
        }
        GridCfg g = FindByKey(key);
        if (g == null) return l;
        try
        {
            string dir = AppData.GridDir(g);
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string d in Directory.GetDirectories(dir)) map[Path.GetFileName(d)] = d;
            foreach (string f in Directory.GetFiles(dir))
            {
                string nm = Path.GetFileName(f);
                if (nm.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                if (nm.Equals("order.txt", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(g.BgImage) && nm.Equals(g.BgImage, StringComparison.OrdinalIgnoreCase)) continue;
                map[nm] = f;
            }
            List<string> ordered = new List<string>();
            string of = Path.Combine(dir, "order.txt");
            if (File.Exists(of))
            {
                try
                {
                    foreach (string raw in File.ReadAllLines(of, Encoding.UTF8))
                    {
                        string s = raw.Trim();
                        if (s.Length > 0 && map.ContainsKey(s) && !ordered.Contains(s)) ordered.Add(s);
                    }
                }
                catch { }
            }
            List<string> rest = new List<string>();
            foreach (string k in map.Keys) if (!ordered.Contains(k)) rest.Add(k);
            rest.Sort(CompareName);
            ordered.AddRange(rest);
            foreach (string nm in ordered)
            {
                string p = map[nm];
                bool isDir = Directory.Exists(p);
                if (!isDir && HiddenPath(p)) continue;
                l.Add(MakeItem(p, isDir));
            }
        }
        catch { }
        return l;
    }

    public static List<Tag> Tags()
    {
        List<Tag> l = new List<Tag>();
        Tag d = new Tag();
        d.Key = DeskKey; d.Title = I18n.T("islandTagDesk"); d.Fixed = true;
        d.Count = Items(DeskKey).Count;
        l.Add(d);
        foreach (GridCfg g in EditableGrids())
        {
            Tag t = new Tag();
            t.Key = KeyOf(g); t.Title = TagTitle(g); t.Cfg = g;
            t.Count = Items(t.Key).Count;
            l.Add(t);
        }
        return l;
    }

    // ---- 排数记忆："g:研发=2;desk=1" ----
    public static int RowsOf(string key)
    {
        foreach (string part in (AppData.IslandTagRows ?? "").Split(';'))
        {
            string x = part.Trim();
            if (x.Length == 0) continue;
            int eq = x.LastIndexOf('=');
            if (eq <= 0) continue;
            if (x.Substring(0, eq) == key) return x.Substring(eq + 1) == "2" ? 2 : 1;
        }
        return 1;
    }

    public static void SetRows(string key, int rows)
    {
        rows = rows >= 2 ? 2 : 1;
        List<string> parts = new List<string>();
        bool found = false;
        foreach (string part in (AppData.IslandTagRows ?? "").Split(';'))
        {
            string x = part.Trim();
            if (x.Length == 0) continue;
            int eq = x.LastIndexOf('=');
            if (eq > 0 && x.Substring(0, eq) == key) { parts.Add(key + "=" + rows); found = true; }
            else parts.Add(x);
        }
        if (!found) parts.Add(key + "=" + rows);
        AppData.IslandTagRows = string.Join(";", parts.ToArray());
        AppData.SaveSettings();
    }

    // ---- 标签编辑 ----
    public static string SafeLabel(string s)
    {
        s = (s ?? "").Trim();
        s = s.Replace("|", "").Replace("\r", "").Replace("\n", "");
        if (s.Length > 8) s = s.Substring(0, 8);
        return s;
    }

    static bool NameTaken(string name)
    {
        foreach (GridCfg g in AppData.Grids)
            if (string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static GridCfg NewTag(string label)
    {
        label = SafeLabel(label);
        if (label.Length == 0) label = I18n.T("islandTagNew");
        string name = label;
        int n = 2;
        while (NameTaken(name)) { name = label + n; n++; }
        GridCfg g = new GridCfg();
        g.Name = name; g.Label = label; g.Id = AppData.FolderName(name);
        g.Kind = "normal"; g.Mode = "grid"; g.Enabled = true; g.W = 320; g.H = 260;
        int maxO = -1;
        foreach (GridCfg x in AppData.Grids) if (x.Order > maxO) maxO = x.Order;
        g.Order = maxO + 1;
        Directory.CreateDirectory(AppData.GridDir(g));
        AppData.Grids.Add(g);
        AppData.Save();
        return g;
    }

    public static void RenameTag(GridCfg g, string label)
    {
        if (g == null) return;
        string s = SafeLabel(label);
        if (s.Length == 0 || s == (g.Label ?? "")) return;
        g.Label = s;
        AppData.Save();
    }

    static void NormalizeOrder(List<GridCfg> l)
    {
        for (int i = 0; i < l.Count; i++) l[i].Order = i;
    }

    public static bool MoveTag(GridCfg g, int dir)
    {
        if (g == null || dir == 0) return false;
        List<GridCfg> l = EditableGrids();
        int i = l.IndexOf(g);
        int j = i + (dir < 0 ? -1 : 1);
        if (i < 0 || j < 0 || j >= l.Count) return false;
        NormalizeOrder(l);
        GridCfg t = l[i]; l[i] = l[j]; l[j] = t;
        for (int k = 0; k < l.Count; k++) l[k].Order = k;
        AppData.Save();
        return true;
    }

    static string UniquePath(string dir, string name)
    {
        string dst = Path.Combine(dir, name);
        if (!File.Exists(dst) && !Directory.Exists(dst)) return dst;
        string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
        for (int i = 1; i < 1000; i++)
        {
            dst = Path.Combine(dir, stem + " (" + i + ")" + ext);
            if (!File.Exists(dst) && !Directory.Exists(dst)) return dst;
        }
        return Path.Combine(dir, name);
    }

    static void MoveFileTo(string f, string dir)
    {
        try { File.Move(f, UniquePath(dir, Path.GetFileName(f))); } catch { }
    }

    static void MoveDirTo(string d, string dir)
    {
        try
        {
            string nm = Path.GetFileName(d);
            try { FileAttributes a = File.GetAttributes(d); if ((a & FileAttributes.Hidden) != 0) File.SetAttributes(d, a & ~FileAttributes.Hidden); } catch { }
            Directory.Move(d, UniquePath(dir, nm));
        }
        catch { }
    }

    // 删除标签：把里面文件/文件夹移回桌面，再移除配置
    public static bool DeleteTag(GridCfg g)
    {
        if (g == null) return false;
        try
        {
            string dir = AppData.GridDir(g);
            foreach (string f in Directory.GetFiles(dir))
            {
                string nm = Path.GetFileName(f);
                if (nm.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                if (nm.Equals("order.txt", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(g.BgImage) && nm.Equals(g.BgImage, StringComparison.OrdinalIgnoreCase)) continue;
                MoveFileTo(f, AppData.Desktop);
            }
            foreach (string d in Directory.GetDirectories(dir)) MoveDirTo(d, AppData.Desktop);
            try { Directory.Delete(dir, true); } catch { }
        }
        catch { }
        AppData.Grids.Remove(g);
        AppData.Save();
        return true;
    }

    // 从标签移除一条：移回桌面
    public static void RemoveItem(GridCfg g, string path)
    {
        if (g == null || string.IsNullOrEmpty(path)) return;
        try
        {
            if (File.Exists(path)) MoveFileTo(path, AppData.Desktop);
            else if (Directory.Exists(path)) MoveDirTo(path, AppData.Desktop);
        }
        catch { }
    }

    public static void Open(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { try { AppData.Log("打开失败：" + path + " " + ex.Message); } catch { } }
    }

    public static void Locate(string path)
    {
        try
        {
            if (File.Exists(path) || Directory.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
            else Process.Start("explorer.exe", "\"" + AppData.Desktop + "\"");
        }
        catch { }
    }

    // 简单输入框（无标题栏圆角卡片）：返回 null = 取消
    public static string PromptText(string title, string initial, string hint)
    {
        return CardForm.Prompt(title, hint, initial, 12);
    }

    // 启动时按 order.txt 把桌面上的成员收进方格目录（原 LayeredGrid.CollectFromDesktop 的无窗口版）
    public static void CollectOnStart()
    {
        foreach (GridCfg g in EditableGrids())
        {
            try
            {
                string dir = AppData.GridDir(g);
                string of = Path.Combine(dir, "order.txt");
                if (!File.Exists(of)) continue;
                foreach (string raw in File.ReadAllLines(of, Encoding.UTF8))
                {
                    string name = raw.Trim();
                    if (name.Length == 0) continue;
                    string hit = null;
                    foreach (string f in Directory.GetFiles(AppData.Desktop))
                    {
                        string fn = Path.GetFileName(f);
                        if (fn.Equals(name, StringComparison.OrdinalIgnoreCase)
                            || Path.GetFileNameWithoutExtension(fn).Equals(name, StringComparison.OrdinalIgnoreCase)) { hit = f; break; }
                    }
                    if (hit == null)
                    {
                        foreach (string d in Directory.GetDirectories(AppData.Desktop))
                            if (Path.GetFileName(d).Equals(name, StringComparison.OrdinalIgnoreCase)) { hit = d; break; }
                    }
                    if (hit == null) continue;
                    try
                    {
                        if (File.Exists(hit)) File.Move(hit, UniquePath(dir, Path.GetFileName(hit)));
                        else Directory.Move(hit, UniquePath(dir, Path.GetFileName(hit)));
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    // 退出时把方格成员释放回桌面（原 LayeredGrid.ReleaseToDesktop 的无窗口版）
    public static void ReleaseOnExit()
    {
        foreach (GridCfg g in EditableGrids())
        {
            try
            {
                string dir = AppData.GridDir(g);
                if (!Directory.Exists(dir)) continue;
                foreach (string f in Directory.GetFiles(dir))
                {
                    string nm = Path.GetFileName(f);
                    if (nm.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if (nm.Equals("order.txt", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(g.BgImage) && nm.Equals(g.BgImage, StringComparison.OrdinalIgnoreCase)) continue;
                    MoveFileTo(f, AppData.Desktop);
                }
                foreach (string d in Directory.GetDirectories(dir)) MoveDirTo(d, AppData.Desktop);
            }
            catch { }
        }
    }
}

class IslandForm : HubForm
{
    class HitItem
    {
        public Rectangle R;
        public Action Act;
        public string Kind;       // tag / addtag / item / msg / rows / slider / rail
        public string TagKey;
        public string ItemKey;
        public string ItemPath;
        public bool ItemIsDir;
        public string MsgKey;
    }

    class RailItem
    {
        public string Key, Icon, Name, Sub, Badge;
        public bool Active, Eq;
        public Rectangle Slot, Tile;
    }

    // ---- 分层窗（per-pixel alpha）：圆角 / 描边走 GDI+ 抗锯齿 ----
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

    IntPtr hDib = IntPtr.Zero;
    Bitmap dibBmp;
    int dibW, dibH;
    bool presenting;

    // 设计尺寸（逻辑 px，按缩放系数 Sc 换算为物理像素）
    const int PillW = 168, PillH = 38;
    const int ExpW = 720, ExpH = 210, SliderH = 16;
    const int RailW = 64, RailTileSz = 24, RailGlyphSz = 14, RailSlotH = 28;
    const int RailViewSlots = 4, RailCapW = 44, RailCapPadY = 6;   // 竖栏玻璃胶囊：固定 4 槽视口，滚轮隐式翻页
    const int Cols = 10, IconSz = 44, ItemH = 68, RowGap = 10;

    // 状态
    bool expanded, thin, pinned, avoidHold, hoverPill, sliderDrag;
    Screen curScreen;
    bool down, dragging;
    Point dragStart, dragOrigin;
    int sliderTx, sliderTw;
    readonly List<HitItem> hits = new List<HitItem>();
    readonly Dictionary<string, Rectangle> railSlots = new Dictionary<string, Rectangle>();

    // 数据
    List<IslandGrids.Tag> tagsCache;
    DateTime tagsAt = DateTime.MinValue;
    List<IslandGrids.Item> items = new List<IslandGrids.Item>();
    string itemsKey = "";
    DateTime itemsAt = DateTime.MinValue;
    int rowsCur = 1, scrollCols = 0, railPage = 0, msgTick = 0;
    string tipText = "";
    ToolTip tip;
    ContextMenuStrip ctxMenu;

    // 几何（当前 / 目标，物理像素）
    int curW, curH, targetW, targetH;

    Timer clock, collapseTimer, animTimer;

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
    // 设计稿以 px 标注：用像素单位，避免高 DPI 下 Graphics 再按系统 DPI 二次放大字体
    Font F(float px, FontStyle st) { return new Font("Microsoft YaHei", px * Sc, st, GraphicsUnit.Pixel); }

    public bool Expanded { get { return expanded; } }
    public bool IsThin { get { return thin; } }
    public string ActiveTagKey { get { return AppData.IslandActiveTag; } }

    // 探针用：当前竖栏模块顺序（| 为分组线）、当前页可见项、页码与槽位（物理像素，客户区坐标）
    public string RailKeysForProbe()
    {
        StringBuilder sb = new StringBuilder();
        foreach (RailItem it in BuildRailItems())
        {
            if (it == null) { sb.Append("|"); continue; }
            if (sb.Length > 0 && sb[sb.Length - 1] != '|') sb.Append(",");
            sb.Append(it.Key);
        }
        return sb.ToString();
    }

    public string RailVisibleKeysForProbe()
    {
        List<List<RailItem>> pages = BuildRailPages();
        if (pages.Count == 0) return "";
        int pg = Math.Max(0, Math.Min(pages.Count - 1, railPage));
        StringBuilder sb = new StringBuilder();
        foreach (RailItem it in pages[pg])
        {
            if (sb.Length > 0) sb.Append(",");
            sb.Append(it.Key);
        }
        return sb.ToString();
    }

    public int RailPageForProbe { get { return railPage; } }
    public int RailPagesForProbe() { return BuildRailPages().Count; }

    // 探针用：当前离线日期文案在左半胶囊内是否放得下（与绘制同一套自动缩字号逻辑）
    public bool OfflineDateFitsForProbe()
    {
        using (Bitmap b = new Bitmap(1, 1))
        using (Graphics g = Graphics.FromImage(b))
        {
            bool enabled = AppData.WeatherEnabled; long stamp = AppData.WeatherStamp;
            Font fw = F(10f, FontStyle.Bold);
            try
            {
                AppData.WeatherEnabled = false; AppData.WeatherStamp = 0;
                float half = S(PillW) / 2f, maxW = half - S(8), fs = 10f;
                string wt = WxDateText();
                while (fs > 7f && MW(g, wt, fw) > maxW) { fw.Dispose(); fs -= 0.5f; fw = F(fs, FontStyle.Bold); }
                return MW(g, wt, fw) <= maxW;
            }
            finally { fw.Dispose(); AppData.WeatherEnabled = enabled; AppData.WeatherStamp = stamp; }
        }
    }

    public Rectangle RailSlotForProbe(string key)
    {
        Rectangle r;
        return key != null && railSlots.TryGetValue(key, out r) ? r : Rectangle.Empty;
    }

    // ---------------- 数据读取 ----------------
    static bool HasWeather()
    {
        CsWeatherInfo w = CsWeather.Current;
        if (!AppData.WeatherEnabled || w == null || string.IsNullOrEmpty(w.Temp) || AppData.WeatherStamp <= 0) return false;
        // 天气缓存 6 小时有效：纯内网/断网导致缓存过期后不再显示旧温度，回退离线日期
        return (DateTime.Now - new DateTime(AppData.WeatherStamp)).TotalHours < 6;
    }
    static string WxTemp() { CsWeatherInfo w = CsWeather.Current; return w != null ? (w.Temp ?? "") : ""; }

    // 纯内网 / 无有效天气数据：左半显示星期 + 日期（如「周一 12/21」），不依赖外网
    static string WxDateText()
    {
        DateTime n = DateTime.Now;
        if (AppData.Lang == "en")
        {
            string[] we = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };
            return we[(int)n.DayOfWeek] + " " + n.ToString("MM/dd");
        }
        string[] wz = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
        return wz[(int)n.DayOfWeek] + " " + n.ToString("M/d");
    }

    void RefreshTags(bool force)
    {
        if (!force && tagsCache != null && (DateTime.Now - tagsAt).TotalMilliseconds < 2500) return;
        tagsCache = IslandGrids.Tags();
        tagsAt = DateTime.Now;
    }

    void EnsureActiveTag()
    {
        string k = AppData.IslandActiveTag ?? "";
        if (k.Length == 0) { AppData.IslandActiveTag = IslandGrids.DeskKey; return; }
        if (k == IslandGrids.DeskKey) return;
        GridCfg g = IslandGrids.FindByKey(k);
        if (g == null || !g.Enabled) AppData.IslandActiveTag = IslandGrids.DeskKey;
    }

    void LoadItems(bool force)
    {
        EnsureActiveTag();
        string key = AppData.IslandActiveTag;
        if (!force && itemsKey == key && (DateTime.Now - itemsAt).TotalMilliseconds < 2500) return;
        if (itemsKey != key) scrollCols = 0;
        itemsKey = key;
        items = IslandGrids.Items(key);
        itemsAt = DateTime.Now;
        rowsCur = IslandGrids.RowsOf(key);
        int rows = rowsCur >= 2 ? 2 : 1;
        int totalCols = Math.Max(1, (items.Count + rows - 1) / rows);
        int maxS = Math.Max(0, totalCols - Cols);
        if (scrollCols > maxS) scrollCols = maxS;
        if (scrollCols < 0) scrollCols = 0;
    }

    public void RefreshMsgs() { Invalidate(); }
    public void RefreshAll(bool force)
    {
        RefreshTags(force);
        EnsureActiveTag();
        LoadItems(force);
        UpdateTargets();
        if (!animTimer.Enabled) { curW = targetW; curH = targetH; ApplySize(); }
        Invalidate();
    }

    int ColCount()
    {
        int rows = rowsCur >= 2 ? 2 : 1;
        return Math.Max(1, (items.Count + rows - 1) / rows);
    }
    int MaxScroll() { return Math.Max(0, ColCount() - Cols); }

    public void ScrollBy(int d)
    {
        if (!expanded) return;
        int v = scrollCols + d;
        if (v < 0) v = 0;
        if (v > MaxScroll()) v = MaxScroll();
        if (v == scrollCols) return;
        scrollCols = v;
        Invalidate();
    }

    // 滚轮统一入口：鼠标在左侧竖栏内翻页（隐式），否则横向滚动图标列
    public void HandleWheel(int delta)
    {
        if (!expanded) return;
        Point mp;
        try { mp = PointToClient(Cursor.Position); } catch { return; }
        if (mp.X <= S(RailW) + S(2))
        {
            if (ScrollRailBy(delta > 0 ? -1 : 1)) return;
        }
        ScrollBy(delta > 0 ? -2 : 2);
    }

    // 竖栏翻页：true=已处理（含到边界），false=只有一页无需翻页
    public bool ScrollRailBy(int d)
    {
        List<List<RailItem>> pages = BuildRailPages();
        if (pages.Count <= 1) { railPage = 0; return false; }
        int np = railPage + (d > 0 ? 1 : (d < 0 ? -1 : 0));
        if (np < 0) np = 0;
        if (np > pages.Count - 1) np = pages.Count - 1;
        if (np != railPage) { railPage = np; Invalidate(); }
        return true;
    }

    static string ClipToWidth(Graphics g, string s, Font f, float maxW)
    {
        s = s ?? "";
        if (g.MeasureString(s, f, 2000, Typo).Width <= maxW) return s;
        for (int n = s.Length - 1; n > 0; n--)
        {
            string t = s.Substring(0, n) + "…";
            if (g.MeasureString(t, f, 2000, Typo).Width <= maxW) return t;
        }
        return "…";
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

        curW = targetW = S(PillW);
        curH = targetH = S(PillH);
        ClientSize = new Size(curW, curH);
        Place();

        tip = new ToolTip();
        tip.InitialDelay = 500;
        tip.ReshowDelay = 200;

        MouseEnter += delegate
        {
            collapseTimer.Stop();
            avoidHold = true;
            hoverPill = true;
            if (!expanded) { thin = false; SetExpanded(true); }
        };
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

        ctxMenu = BuildMenu();
        RefreshTags(true);
        EnsureActiveTag();
        LoadItems(true);
        UpdateTargets();
    }

    // ---------------- 尺寸 / 位置 ----------------
    void UpdateTargets()
    {
        if (expanded)
        {
            int rows = rowsCur >= 2 ? 2 : 1;
            int cap = Cols * rows;
            bool sl = items != null && items.Count > cap;
            targetW = S(ExpW);
            targetH = S(ExpH + (sl ? SliderH : 0));
        }
        else if (thin) { targetW = S(160); targetH = S(6); }
        else { targetW = S(PillW); targetH = S(PillH); }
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
        dibBmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, ppv);   // ULW 需要预乘 alpha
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
        if (disposing)
        {
            ReleaseDib();
            try { if (tip != null) tip.Dispose(); } catch { }
            try { if (ctxMenu != null) ctxMenu.Dispose(); } catch { }
        }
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
        RefreshTags(true);
        EnsureActiveTag();
        LoadItems(true);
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
        if (on) { thin = false; RefreshTags(true); LoadItems(true); }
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
    public void SyncPin(bool on)
    {
        pinned = on;
        if (on) { avoidHold = true; if (!expanded) SetExpanded(true); }
        Invalidate();
    }

    public void SetRows(int r)
    {
        if (r != 1 && r != 2) r = 1;
        rowsCur = r;
        IslandGrids.SetRows(AppData.IslandActiveTag, r);
        int maxS = MaxScroll();
        if (scrollCols > maxS) scrollCols = maxS;
        UpdateTargets();
        if (!animTimer.Enabled) animTimer.Start();
        Invalidate();
    }

    public void SelectTag(string key) { ActivateTag(key); }
    public void SetActiveTagForProbe(string key) { AppData.IslandActiveTag = key; scrollCols = 0; LoadItems(true); UpdateTargets(); curW = targetW; curH = targetH; ApplySize(); }
    void ActivateTag(string key)
    {
        if (string.IsNullOrEmpty(key) || key == AppData.IslandActiveTag) return;
        AppData.IslandActiveTag = key;
        AppData.SaveSettings();
        scrollCols = 0;
        LoadItems(true);
        UpdateTargets();
        if (!animTimer.Enabled) animTimer.Start();
        Invalidate();
    }

    // ---------------- 定时：状态同步 + 避让 ----------------
    void OnClock()
    {
        msgTick++;
        UpdateAvoidance();
        RefreshTags(false);
        EnsureActiveTag();
        LoadItems(false);
        UpdateTargets();
        if ((curW != targetW || curH != targetH) && !animTimer.Enabled) animTimer.Start();
        if (!expanded)
        {
            string sm = IslandMsgs.Summary();
            if (sm != tipText)
            {
                tipText = sm;
                try { tip.SetToolTip(this, sm.Length > 0 ? sm : (En ? "Click to expand" : "单击展开 · 拖动吸附")); } catch { }
            }
        }
        Invalidate();
    }

    Rectangle PillRect()
    {
        Rectangle wa = curScreen.WorkingArea;
        int w = S(PillW), h = S(PillH);
        return new Rectangle(AnchorPos(AppData.IslandAnchor, wa, w, h), new Size(w, h));
    }

    // 被前台窗口压住 → 细线；鼠标靠近或窗口让开后恢复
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

    void AddHit(Rectangle r, string kind, Action act)
    {
        HitItem it = new HitItem();
        it.R = r; it.Kind = kind; it.Act = act;
        hits.Add(it);
    }

    void UpdateSliderDrag(int x)
    {
        if (sliderTw <= 0) return;
        int maxS = MaxScroll();
        if (maxS <= 0) return;
        int totalCols = ColCount();
        float thumbW = Math.Max(Sf(24), sliderTw * (float)Cols / totalCols);
        float span = Math.Max(1f, sliderTw - thumbW);
        float ratio = (x - sliderTx - thumbW / 2f) / span;
        if (ratio < 0) ratio = 0;
        if (ratio > 1) ratio = 1;
        int v = (int)Math.Round(ratio * maxS);
        if (v != scrollCols) { scrollCols = v; Invalidate(); }
    }

    void OnMouseDownEv(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            HitItem h = HitAt(e.Location);
            if (h != null && h.Kind == "tag" && !string.IsNullOrEmpty(h.TagKey)) { ShowTagMenu(h.TagKey); return; }
            if (h != null && h.Kind == "item" && !string.IsNullOrEmpty(h.ItemPath)) { ShowItemMenu(h); return; }
            if (ctxMenu != null) ctxMenu.Show(this, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        HitItem hs = HitAt(e.Location);
        if (hs != null && hs.Kind == "slider") { sliderDrag = true; UpdateSliderDrag(e.X); return; }
        down = true; dragging = false;
        dragStart = Cursor.Position;
        dragOrigin = Location;
    }

    void OnMouseMoveEv(object sender, MouseEventArgs e)
    {
        if (sliderDrag) { UpdateSliderDrag(e.X); return; }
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
        HitItem h = HitAt(e.Location);
        Cursor = h != null ? Cursors.Hand : Cursors.Default;
        if (!thin && expanded) Invalidate();
    }

    void OnMouseUpEv(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (sliderDrag) { sliderDrag = false; return; }
        if (!down) return;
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
        if (h != null)
        {
            if (h.Kind == "tag" && !string.IsNullOrEmpty(h.TagKey)) { ActivateTag(h.TagKey); return; }
            if (h.Act != null) { try { h.Act(); } catch { } Invalidate(); return; }
            return;
        }
        // 空白处 / 胶囊单击：切换「保持展开」图钉
        if (expanded) SetPinned(!pinned); else SetPinned(true);
    }

    // ---------------- 右键菜单 ----------------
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

        // 配色
        ToolStripMenuItem skin = new ToolStripMenuItem(I18n.T("islandPaletteTitle"));
        foreach (string key in IslandPalette.Keys)
        {
            string k = key;
            skin.DropDownItems.Add(CheckItem(IslandPalette.Name(k), AppData.IslandPalette == k, delegate { IslandPalette.Apply(k); }));
        }
        skin.DropDownOpening += delegate
        {
            for (int i = 0; i < skin.DropDownItems.Count && i < IslandPalette.Keys.Length; i++)
            {
                ToolStripMenuItem mi = skin.DropDownItems[i] as ToolStripMenuItem;
                if (mi != null) mi.Checked = AppData.IslandPalette == IslandPalette.Keys[i];
            }
        };
        cm.Items.Add(skin);

        // 消息来源（与托盘 / 偏好设置同一份配置）
        ToolStripMenuItem src = new ToolStripMenuItem(I18n.T("islandMsgSourcesTitle"));
        foreach (string key in IslandMsgs.Order)
        {
            string k = key;
            ToolStripMenuItem it = CheckItem(I18n.T("islandSrc_" + k), IslandMsgs.Enabled(k), delegate { IslandMsgs.Toggle(k); });
            src.DropDownItems.Add(it);
        }
        src.DropDownOpening += delegate
        {
            for (int i = 0; i < src.DropDownItems.Count && i < IslandMsgs.Order.Length; i++)
            {
                ToolStripMenuItem mi = src.DropDownItems[i] as ToolStripMenuItem;
                if (mi != null) mi.Checked = IslandMsgs.Enabled(IslandMsgs.Order[i]);
            }
        };
        cm.Items.Add(src);

        // 位置
        ToolStripMenuItem anchor = new ToolStripMenuItem(I18n.T("islandAnchorTitle"));
        string[] aks = { "tc", "tl", "tr", "bc" };
        for (int i = 0; i < aks.Length; i++)
        {
            string a = aks[i];
            anchor.DropDownItems.Add(CheckItem(I18n.T("islandAnchor_" + a), AppData.IslandAnchor == a, delegate { SetAnchor(a, true); }));
        }
        anchor.DropDownItems.Add(new ToolStripSeparator());
        anchor.DropDownItems.Add(new ToolStripMenuItem(I18n.T("islandResetMain"), null, delegate { curScreen = Screen.PrimaryScreen; SetAnchor("tc", true); }));
        anchor.DropDownOpening += delegate
        {
            for (int i = 0; i < aks.Length; i++)
            {
                ToolStripMenuItem mi = anchor.DropDownItems[i] as ToolStripMenuItem;
                if (mi != null) mi.Checked = AppData.IslandAnchor == aks[i];
            }
        };
        cm.Items.Add(anchor);

        // 大小
        ToolStripMenuItem sz = new ToolStripMenuItem(I18n.T("islandScaleTitle"));
        int[] sv = { 80, 100, 140 };
        for (int i = 0; i < sv.Length; i++)
        {
            int v = sv[i];
            sz.DropDownItems.Add(CheckItem(v + "%", AppData.IslandScale == v, delegate { SetScale(v); }));
        }
        sz.DropDownOpening += delegate
        {
            for (int i = 0; i < sv.Length; i++)
            {
                ToolStripMenuItem mi = sz.DropDownItems[i] as ToolStripMenuItem;
                if (mi != null) mi.Checked = AppData.IslandScale == sv[i];
            }
        };
        cm.Items.Add(sz);

        ToolStripMenuItem pin = CheckItem(I18n.T("islandPinTitle"), AppData.IslandPinned, delegate { SetPinned(!pinned); });
        cm.Items.Add(pin);
        cm.Opening += delegate { pin.Checked = pinned; };
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add(new ToolStripMenuItem(I18n.T("weatherTitle"), null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenWeather(); }));
        cm.Items.Add(new ToolStripMenuItem(I18n.T("musicTitle"), null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenMusic(); }));
        cm.Items.Add(new ToolStripMenuItem(I18n.T("eventTitle"), null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenEvents(); }));
        cm.Items.Add(new ToolStripMenuItem(I18n.T("pageBox"), null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenBox(); }));
        cm.Items.Add(new ToolStripMenuItem(I18n.T("pageChuanshu"), null, delegate { try { ChuanShu.Open(); } catch { } }));
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add(new ToolStripMenuItem(I18n.T("islandResetPos"), null, delegate { SetAnchor("tc", true); AppData.IslandScale = 100; AppData.SaveSettings(); Relayout(); }));
        ToolStripMenuItem off = new ToolStripMenuItem(I18n.T("islandClose"));
        off.Click += delegate { Island.Toggle(); };
        cm.Items.Add(off);
        return cm;
    }

    void ShowTagMenu(string key)
    {
        IslandGrids.Tag tag = null;
        if (tagsCache != null) foreach (IslandGrids.Tag t in tagsCache) if (t.Key == key) { tag = t; break; }
        if (tag == null) return;
        ContextMenuStrip cm = new ContextMenuStrip();
        Ui.StyleMenu(cm);
        if (tag.Fixed)
        {
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagShowInExplorer"), null, delegate { IslandGrids.Open(AppData.Desktop); }));
        }
        else
        {
            GridCfg g = tag.Cfg;
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagRename"), null, delegate
            {
                string s = IslandGrids.PromptText(I18n.T("islandTagRename"), tag.Title, I18n.T("islandTagName"));
                if (s != null) { IslandGrids.RenameTag(g, s); RefreshAll(true); }
            }));
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagUp"), null, delegate { if (IslandGrids.MoveTag(g, -1)) RefreshAll(true); }));
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagDown"), null, delegate { if (IslandGrids.MoveTag(g, 1)) RefreshAll(true); }));
            cm.Items.Add(new ToolStripSeparator());
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagNew"), null, delegate
            {
                string s = IslandGrids.PromptText(I18n.T("islandTagNew"), "", I18n.T("islandTagName"));
                if (s != null)
                {
                    GridCfg ng = IslandGrids.NewTag(s);
                    if (ng != null) { AppData.IslandActiveTag = IslandGrids.KeyOf(ng); AppData.SaveSettings(); }
                    RefreshAll(true);
                    if (pinned && !expanded) SetExpanded(true);
                }
            }));
            cm.Items.Add(new ToolStripSeparator());
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagDelete"), null, delegate
            {
                if (MsgBox.Show(I18n.F("islandTagDeleteConfirm", tag.Title), I18n.T("islandTagDelete"),
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                string k = IslandGrids.KeyOf(g);
                IslandGrids.DeleteTag(g);
                if (AppData.IslandActiveTag == k) { AppData.IslandActiveTag = IslandGrids.DeskKey; AppData.SaveSettings(); }
                RefreshAll(true);
            }));
        }
        cm.Show(this, PointToClient(Cursor.Position));
    }

    void ShowItemMenu(HitItem h)
    {
        if (h == null || string.IsNullOrEmpty(h.ItemPath)) return;
        ContextMenuStrip cm = new ContextMenuStrip();
        Ui.StyleMenu(cm);
        string path = h.ItemPath;
        cm.Items.Add(new ToolStripMenuItem(I18n.T("islandItemOpen"), null, delegate { IslandGrids.Open(path); }));
        cm.Items.Add(new ToolStripMenuItem(I18n.T("islandItemLocate"), null, delegate { IslandGrids.Locate(path); }));
        string key = h.ItemKey;
        if (!string.IsNullOrEmpty(key) && key != IslandGrids.DeskKey)
        {
            GridCfg g = IslandGrids.FindByKey(key);
            if (g != null)
            {
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add(new ToolStripMenuItem(I18n.T("islandItemRemove"), null, delegate { IslandGrids.RemoveItem(g, path); RefreshAll(true); }));
            }
        }
        cm.Show(this, PointToClient(Cursor.Position));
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

    // ================= 绘制基础 =================
    static PointF Pt(RectangleF r, float x, float y)
    {
        return new PointF(r.X + r.Width * x / 24f, r.Y + r.Height * y / 24f);
    }

    void Txt(Graphics g, string s, Font f, Color c, float x, float y)
    {
        using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, Typo);
    }

    float MW(Graphics g, string s, Font f)
    {
        return g.MeasureString(s, f, 2000, Typo).Width;
    }

    // 自绘线性矢量图标（云朵等，24×24 设计框）
    void DrawCloud(Graphics g, RectangleF r, Color col, float sw)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (Pen p = new Pen(col, Math.Max(1.2f, sw)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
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
            }
        }
        finally { g.SmoothingMode = old; }
    }

    // 消息来源小图标（品牌色圆角块 + 白色符号），r 为图标方框
    void DrawMsgIcon(Graphics g, string key, RectangleF r)
    {
        int rad = Math.Max(2, (int)Math.Round(r.Width * 0.27f));
        Color bg = Color.FromArgb(122, 90, 240);
        if (key == "wechat") bg = Color.FromArgb(7, 193, 96);
        else if (key == "ding") bg = Color.FromArgb(0, 137, 255);
        else if (key == "feishu") bg = Color.FromArgb(51, 112, 255);
        else if (key == "qq") bg = Color.FromArgb(18, 183, 245);
        else if (key == "todo") bg = Color.FromArgb(255, 158, 10);
        using (GraphicsPath gp = HubForm.RoundedPath(Rectangle.Round(r), rad))
        using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float x = r.X, y = r.Y, w = r.Width, h = r.Height;
        Color wh = Color.White;
        if (key == "wechat")
        {
            using (SolidBrush b = new SolidBrush(wh))
            {
                g.FillEllipse(b, x + w * 0.10f, y + h * 0.19f, w * 0.50f, h * 0.40f);
                g.FillPolygon(b, new PointF[] { new PointF(x + w * 0.20f, y + h * 0.50f), new PointF(x + w * 0.16f, y + h * 0.68f), new PointF(x + w * 0.36f, y + h * 0.56f) });
                g.FillEllipse(b, x + w * 0.42f, y + h * 0.44f, w * 0.46f, h * 0.37f);
                g.FillPolygon(b, new PointF[] { new PointF(x + w * 0.72f, y + h * 0.73f), new PointF(x + w * 0.84f, y + h * 0.86f), new PointF(x + w * 0.64f, y + h * 0.79f) });
            }
            using (SolidBrush b = new SolidBrush(bg))
            {
                g.FillEllipse(b, x + w * 0.23f, y + h * 0.34f, w * 0.07f, h * 0.08f);
                g.FillEllipse(b, x + w * 0.41f, y + h * 0.34f, w * 0.07f, h * 0.08f);
                g.FillEllipse(b, x + w * 0.54f, y + h * 0.56f, w * 0.06f, h * 0.07f);
                g.FillEllipse(b, x + w * 0.68f, y + h * 0.56f, w * 0.06f, h * 0.07f);
            }
        }
        else if (key == "ding")
        {
            using (SolidBrush b = new SolidBrush(wh))
                g.FillPolygon(b, new PointF[] { new PointF(x + w * 0.58f, y + h * 0.12f), new PointF(x + w * 0.22f, y + h * 0.56f), new PointF(x + w * 0.45f, y + h * 0.56f), new PointF(x + w * 0.38f, y + h * 0.88f), new PointF(x + w * 0.78f, y + h * 0.42f), new PointF(x + w * 0.54f, y + h * 0.42f) });
        }
        else if (key == "feishu")
        {
            using (SolidBrush b = new SolidBrush(wh))
            {
                g.FillPolygon(b, new PointF[] { new PointF(x + w * 0.18f, y + h * 0.33f), new PointF(x + w * 0.82f, y + h * 0.18f), new PointF(x + w * 0.54f, y + h * 0.46f) });
                g.FillPolygon(b, new PointF[] { new PointF(x + w * 0.54f, y + h * 0.46f), new PointF(x + w * 0.82f, y + h * 0.47f), new PointF(x + w * 0.18f, y + h * 0.78f), new PointF(x + w * 0.38f, y + h * 0.54f) });
            }
        }
        else if (key == "qq")
        {
            using (Font fq = new Font("Arial", h * 0.62f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat())
            using (SolidBrush b = new SolidBrush(wh))
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                g.DrawString("Q", fq, b, new RectangleF(x, y - h * 0.04f, w, h), sf);
            }
        }
        else if (key == "todo")
        {
            using (Pen p = new Pen(wh, Math.Max(1.4f, w * 0.085f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawEllipse(p, x + w * 0.22f, y + h * 0.22f, w * 0.56f, h * 0.56f);
                g.DrawLine(p, x + w * 0.5f, y + h * 0.34f, x + w * 0.5f, y + h * 0.52f);
                g.DrawLine(p, x + w * 0.5f, y + h * 0.52f, x + w * 0.64f, y + h * 0.60f);
            }
        }
        else // chuanshu：信封
        {
            using (SolidBrush b = new SolidBrush(wh)) g.FillRectangle(b, x + w * 0.2f, y + h * 0.28f, w * 0.6f, h * 0.44f);
            using (Pen p = new Pen(bg, Math.Max(1.2f, w * 0.075f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[] { new PointF(x + w * 0.24f, y + h * 0.33f), new PointF(x + w * 0.5f, y + h * 0.54f), new PointF(x + w * 0.76f, y + h * 0.33f) });
            }
        }
        g.SmoothingMode = old;
    }

    // 活动 / 喝水提醒小图标（强调色圆角块 + 对比色符号），r 为图标方框
    void DrawRemindIcon(Graphics g, RectangleF r, bool activity, IslandPalette.Spec pal)
    {
        int rad = Math.Max(2, (int)Math.Round(r.Width * 0.27f));
        using (GraphicsPath gp = HubForm.RoundedPath(Rectangle.Round(r), rad))
        using (SolidBrush b = new SolidBrush(pal.Accent)) g.FillPath(b, gp);
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (activity)
        {
            using (Pen p = new Pen(pal.OnAccent, Math.Max(1.3f, r.Width * 0.085f)))
            using (SolidBrush hb = new SolidBrush(pal.OnAccent))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                PointF hd = Pt(r, 12, 5.4f);
                float hw = r.Width * 0.17f;
                g.FillEllipse(hb, hd.X - hw / 2f, hd.Y - hw / 2f, hw, hw);
                g.DrawLine(p, Pt(r, 11.4f, 9.2f), Pt(r, 10.4f, 14.2f));
                g.DrawLine(p, Pt(r, 11.0f, 10.4f), Pt(r, 6.8f, 8.4f));
                g.DrawLine(p, Pt(r, 11.0f, 10.4f), Pt(r, 15.8f, 8.2f));
                g.DrawLine(p, Pt(r, 10.4f, 14.2f), Pt(r, 6.8f, 19.4f));
                g.DrawLine(p, Pt(r, 10.4f, 14.2f), Pt(r, 15.6f, 18.8f));
            }
        }
        else
        {
            using (SolidBrush b = new SolidBrush(pal.OnAccent))
            {
                PointF tl = Pt(r, 7.0f, 10.4f), br = Pt(r, 17.0f, 19.4f);
                g.FillEllipse(b, tl.X, tl.Y, br.X - tl.X, br.Y - tl.Y);
                g.FillPolygon(b, new PointF[] { Pt(r, 12, 3.6f), Pt(r, 7.8f, 12.6f), Pt(r, 16.2f, 12.6f) });
            }
        }
        g.SmoothingMode = old;
    }

    // 角标：叠在图标右上角（数字 1–9、>9 显 9+ / 圆点），外圈底色描边隔开；hot = 待办到点多一圈强调色细环
    void DrawBadge(Graphics g, RectangleF icon, int count, string mode, Color bg, Color fg, Color stroke, bool small, bool hot, Color hotCol)
    {
        if (count <= 0) return;
        int ring = Math.Max(1, S(2));
        if (mode == "dot")
        {
            float d = small ? Sf(7) : Sf(8);
            float drx = icon.Right + Sf(1) - d, dry = icon.Y - Sf(1);
            using (SolidBrush sb = new SolidBrush(stroke)) g.FillEllipse(sb, drx - ring, dry - ring, d + ring * 2, d + ring * 2);
            if (hot)
                using (Pen hp = new Pen(hotCol, Math.Max(1f, Sf(1.5f)))) g.DrawEllipse(hp, drx - ring - Sf(1.5f), dry - ring - Sf(1.5f), d + ring * 2 + Sf(3f), d + ring * 2 + Sf(3f));
            using (SolidBrush bb = new SolidBrush(bg)) g.FillEllipse(bb, drx, dry, d, d);
            return;
        }
        string txt = count > 9 ? "9+" : count.ToString();
        int h = small ? S(12) : S(13);
        int rightOff = small ? S(4) : S(5);
        int topOff = small ? S(3) : S(4);
        using (Font fb = F(small ? 7f : 7.5f, FontStyle.Bold))
        {
            float tw = MW(g, txt, fb);
            int bw = Math.Max(h, (int)Math.Ceiling(tw) + S(5));
            Rectangle br = new Rectangle((int)Math.Round(icon.Right + rightOff - bw), (int)Math.Round(icon.Y - topOff), bw, h);
            int r = h / 2;
            using (GraphicsPath sp = HubForm.RoundedPath(Rectangle.Inflate(br, ring, ring), r + ring))
            using (SolidBrush sb = new SolidBrush(stroke)) g.FillPath(sb, sp);
            if (hot)
            {
                int extra = ring + Math.Max(1, S(1));
                using (GraphicsPath hp = HubForm.RoundedPath(Rectangle.Inflate(br, extra, extra), r + extra))
                using (Pen hpen = new Pen(hotCol, Math.Max(1f, Sf(1.5f)))) g.DrawPath(hpen, hp);
            }
            using (GraphicsPath bp = HubForm.RoundedPath(br, r))
            using (SolidBrush bb = new SolidBrush(bg)) g.FillPath(bb, bp);
            using (StringFormat sf = new StringFormat())
            using (SolidBrush tb = new SolidBrush(fg))
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(txt, fb, tb, new RectangleF(br.X, br.Y - S(0.5f), br.Width, br.Height), sf);
            }
        }
    }

    // ---- 收起态：左右对半双色胶囊（左天气/离线日期；右活动·喝水提醒 > 消息区 > 时间）----
    void PaintPill(Graphics g, Rectangle r, IslandPalette.Spec pal)
    {
        int rad = r.Height / 2;
        int half = r.Width / 2;
        // 先画到离屏位图，再用圆角路径作 TextureBrush 填充：边缘走 AntiAlias，不会被硬裁剪切成锯齿
        using (Bitmap tex = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb))
        {
            using (Graphics cg = Graphics.FromImage(tex))
                IslandPalette.PaintCapsule(cg, r.Width, r.Height, pal, S(1));
            using (GraphicsPath gp = HubForm.RoundedPath(r, Math.Max(1, rad)))
            using (TextureBrush tb = new TextureBrush(tex, WrapMode.Clamp))
                g.FillPath(tb, gp);
        }

        float cy = r.Y + r.Height / 2f;
        // 左半：天气
        if (HasWeather())
        {
            using (Font f = F(12.5f, FontStyle.Bold))
            {
                string tmp = WxTemp();
                float tw = MW(g, tmp, f);
                float iw = Sf(15), gap = S(4);
                float total = iw + gap + tw;
                float x = r.X + (half - total) / 2f;
                DrawCloud(g, new RectangleF(x, cy - iw / 2f, iw, iw), pal.OnAccent, Math.Max(1.4f, Sf(1.7f)));
                Txt(g, tmp, f, pal.OnAccent, x + iw + gap, cy - f.GetHeight() / 2f + S(0.5f));
            }
        }
        else
        {
            // 纯内网 / 无有效天气数据：左半显示星期 + 日期，不依赖外网；放不下时自动缩字号，避免被左右裁切
            Font fw = F(10f, FontStyle.Bold);
            try
            {
                float fs = 10f, maxW = half - S(8);
                string wt = WxDateText();
                while (fs > 7f && MW(g, wt, fw) > maxW) { fw.Dispose(); fs -= 0.5f; fw = F(fs, FontStyle.Bold); }
                float ww = MW(g, wt, fw);
                float wx = r.X + Math.Max(S(3), (half - ww) / 2f);
                Txt(g, wt, fw, pal.OnAccent, wx, cy - fw.GetHeight() / 2f + S(0.5f));
            }
            finally { fw.Dispose(); }
        }

        // 右半：活动/喝水提醒 > 格格坞消息 > 时间
        float rx = r.X + half, rw = r.Width - half;
        int rem = ReminderEngine.ActiveKind;
        if (rem != 0)
        {
            bool act = rem == 1;
            string rt = I18n.T(act ? "islandRemindActivity" : "islandRemindWater");
            using (Font fr = F(11f, FontStyle.Bold))
            {
                float tw = MW(g, rt, fr);
                float icR = S(20), gapR = S(5);
                float totalR = icR + gapR + tw;
                float xr = rx + (rw - totalR) / 2f;
                DrawRemindIcon(g, new RectangleF(xr, cy - icR / 2f, icR, icR), act, pal);
                Txt(g, rt, fr, pal.Text, xr + icR + gapR, cy - fr.GetHeight() / 2f + S(0.5f));
            }
            return;
        }
        List<IslandMsgs.Src> ms = IslandMsgs.Active();
        if (ms.Count == 0)
        {
            using (Font ft = F(13.5f, FontStyle.Bold))
            {
                string tm = DateTime.Now.ToString("HH:mm");
                float tw = MW(g, tm, ft);
                Txt(g, tm, ft, pal.Text, rx + (rw - tw) / 2f, cy - ft.GetHeight() / 2f + S(0.5f));
            }
            return;
        }
        int total2 = ms.Count, max = 2;
        int off = 0;
        if (total2 > max && !hoverPill) off = (msgTick / 3) % total2;
        List<IslandMsgs.Src> shown = new List<IslandMsgs.Src>();
        for (int i = 0; i < Math.Min(max, total2); i++) shown.Add(ms[(off + i) % total2]);
        int more = total2 > max ? total2 - max : 0;
        int ic = S(20), gap2 = S(8);
        Font fm = more > 0 ? F(10.5f, FontStyle.Bold) : null;
        float moreW = more > 0 ? MW(g, "+" + more, fm) : 0f;
        float totalW = shown.Count * ic + (shown.Count - 1) * gap2 + (more > 0 ? gap2 + moreW : 0);
        float x2 = rx + (rw - totalW) / 2f;
        foreach (IslandMsgs.Src s in shown)
        {
            RectangleF ir = new RectangleF(x2, cy - ic / 2f, ic, ic);
            DrawMsgIcon(g, s.Key, ir);
            DrawBadge(g, ir, s.Count, AppData.IslandBadgeMode, pal.Accent, pal.OnAccent, pal.Bg1, false, s.Hot, pal.Accent);
            x2 += ic + gap2;
        }
        if (more > 0)
        {
            Txt(g, "+" + more, fm, pal.Sub, x2, cy - fm.GetHeight() / 2f + S(0.5f));
            fm.Dispose();
        }
    }

    void PaintThin(Graphics g, Rectangle r, IslandPalette.Spec pal)
    {
        using (GraphicsPath gp = HubForm.RoundedPath(r, Math.Max(1, r.Height / 2)))
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width + 1, r.Height + 1), pal.Bg1, pal.Bg2, 90f))
                g.FillPath(bg, gp);
        }
        float d = Math.Max(3f, Sf(4));
        using (SolidBrush b = new SolidBrush(pal.Accent))
            g.FillEllipse(b, r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
    }

    // ---- 展开态：左 20px 粗强调线 + 标签行 + 图标排 + 滑条 ----
    int MeasureTag(Graphics g, IslandGrids.Tag t, bool on)
    {
        using (Font f = F(12.5f, on ? FontStyle.Bold : FontStyle.Regular))
        using (Font fb = F(11f, FontStyle.Regular))
        {
            float w = S(22) + MW(g, t.Title, f) + S(5) + MW(g, t.Count.ToString(), fb);
            return (int)Math.Ceiling(w);
        }
    }

    void DrawTagPill(Graphics g, IslandGrids.Tag t, Rectangle r, bool on, IslandPalette.Spec pal)
    {
        using (GraphicsPath gp = HubForm.RoundedPath(r, r.Height / 2))
        using (SolidBrush b = new SolidBrush(on ? pal.Accent : pal.Tile))
            g.FillPath(b, gp);
        Color fg = on ? pal.OnAccent : Color.FromArgb(228, pal.Text);
        using (Font f = F(12.5f, on ? FontStyle.Bold : FontStyle.Regular))
        using (Font fb = F(11f, FontStyle.Regular))
        {
            float cy = r.Y + r.Height / 2f;
            float x = r.X + S(11);
            Txt(g, t.Title, f, fg, x, cy - f.GetHeight() / 2f + S(0.5f));
            x += MW(g, t.Title, f) + S(5);
            Color cnt = on ? Color.FromArgb(185, pal.OnAccent) : pal.Sub;
            Txt(g, t.Count.ToString(), fb, cnt, x, cy - fb.GetHeight() / 2f + S(1f));
        }
    }

    int MeasureAddTag(Graphics g)
    {
        using (Font f = F(12f, FontStyle.Regular))
            return (int)Math.Ceiling(S(20) + MW(g, I18n.T("islandTagAdd"), f));
    }

    void DrawAddTag(Graphics g, Rectangle r, IslandPalette.Spec pal)
    {
        using (GraphicsPath gp = HubForm.RoundedPath(r, r.Height / 2))
        using (Pen pen = new Pen(Color.FromArgb(150, pal.Sub), Math.Max(1f, Sf(1f))))
        {
            pen.DashStyle = DashStyle.Dash;
            g.DrawPath(pen, gp);
        }
        using (Font f = F(12f, FontStyle.Regular))
        {
            string s = I18n.T("islandTagAdd");
            float tw = MW(g, s, f);
            Txt(g, s, f, pal.Sub, r.X + (r.Width - tw) / 2f, r.Y + r.Height / 2f - f.GetHeight() / 2f + S(0.5f));
        }
    }

    int MeasureMTags(Graphics g, List<IslandMsgs.Src> ms, int max)
    {
        if (ms == null || ms.Count == 0)
        {
            using (Font ft = F(12.5f, FontStyle.Regular))
                return (int)Math.Ceiling(MW(g, "14:32", ft)) + S(6);
        }
        int n = Math.Min(max, ms.Count), more = ms.Count - n;
        int w = n * S(34) + (n - 1) * S(4);
        if (more > 0)
        {
            using (Font fm = F(11f, FontStyle.Bold))
                w += S(6) + (int)Math.Ceiling(MW(g, "+" + more, fm));
        }
        return w;
    }

    // 标签行右侧消息小标签：18px 图标 + 右上角角标，最多 3 个 +N；无消息显示时间
    void DrawMTags(Graphics g, List<IslandMsgs.Src> ms, int max, int right, int top, IslandPalette.Spec pal)
    {
        int totalW = MeasureMTags(g, ms, max);
        int x = right - totalW;
        if (ms == null || ms.Count == 0)
        {
            using (Font ft = F(12.5f, FontStyle.Regular))
            {
                string tm = DateTime.Now.ToString("HH:mm");
                Txt(g, tm, ft, pal.Sub, x, top + S(15) - ft.GetHeight() / 2f + S(0.5f));
            }
            return;
        }
        int n = Math.Min(max, ms.Count), more = ms.Count - n;
        int cw = S(34), ch = S(26);
        int cy = top + S(2);
        for (int i = 0; i < n; i++)
        {
            IslandMsgs.Src s = ms[i];
            Rectangle cr = new Rectangle(x, cy, cw, ch);
            using (GraphicsPath gp = HubForm.RoundedPath(cr, ch / 2))
            using (SolidBrush b = new SolidBrush(pal.Tile)) g.FillPath(b, gp);
            if (s.Hot)
            {
                Rectangle hr = Rectangle.Inflate(cr, -1, -1);
                using (GraphicsPath hp = HubForm.RoundedPath(hr, hr.Height / 2))
                using (Pen hpen = new Pen(pal.Accent, Math.Max(1f, Sf(1.5f)))) g.DrawPath(hpen, hp);
            }
            int isz = S(18);
            RectangleF ir = new RectangleF(cr.X + (cw - isz) / 2f, cr.Y + (ch - isz) / 2f, isz, isz);
            DrawMsgIcon(g, s.Key, ir);
            DrawBadge(g, ir, s.Count, AppData.IslandBadgeMode, pal.Accent, pal.OnAccent, pal.Tile, true, s.Hot, pal.Accent);
            string mk = s.Key;
            AddHit(cr, "msg", delegate { IslandMsgs.Activate(mk); });
            x += cw + S(4);
        }
        if (more > 0)
        {
            using (Font fm = F(11f, FontStyle.Bold))
            {
                string str = "+" + more;
                Txt(g, str, fm, pal.Sub, x + S(3), top + S(15) - fm.GetHeight() / 2f + S(0.5f));
            }
        }
    }

    void DrawRowsSwitch(Graphics g, Rectangle sw, bool two, IslandPalette.Spec pal)
    {
        using (GraphicsPath gp = HubForm.RoundedPath(sw, S(9)))
        using (SolidBrush b = new SolidBrush(pal.Tile)) g.FillPath(b, gp);
        int pad = S(2), seg = S(30), gap = S(2);
        int bw = Math.Max(3, S(12)), bh = Math.Max(2, S(4));
        for (int i = 0; i < 2; i++)
        {
            bool on = (i == 1) == two;
            Rectangle sr = new Rectangle(sw.X + pad + i * (seg + gap), sw.Y + pad, seg, sw.Height - pad * 2);
            if (on)
                using (GraphicsPath sp = HubForm.RoundedPath(sr, S(7)))
                using (SolidBrush sb = new SolidBrush(pal.TileH)) g.FillPath(sb, sp);
            Color ic = on ? pal.Text : pal.Sub;
            float cx = sr.X + (sr.Width - bw) / 2f, cy = sr.Y + sr.Height / 2f;
            using (SolidBrush ib = new SolidBrush(ic))
            {
                if (i == 0)
                {
                    using (GraphicsPath bp = HubForm.RoundedPath(new Rectangle((int)Math.Round(cx), (int)Math.Round(cy - bh / 2f), bw, bh), bh / 2))
                        g.FillPath(ib, bp);
                }
                else
                {
                    int off = Math.Max(1, S(2));
                    using (GraphicsPath b1 = HubForm.RoundedPath(new Rectangle((int)Math.Round(cx), (int)Math.Round(cy - bh - off / 2f), bw, bh), bh / 2))
                        g.FillPath(ib, b1);
                    using (GraphicsPath b2 = HubForm.RoundedPath(new Rectangle((int)Math.Round(cx), (int)Math.Round(cy + off / 2f), bw, bh), bh / 2))
                        g.FillPath(ib, b2);
                }
            }
            int rv = i + 1;
            AddHit(sr, "rows", delegate { SetRows(rv); });
        }
    }

    // ---- 展开态左侧模块竖栏（音乐 / 待办 / 极磁 / 搜索 ｜ 传书 / 宝盒 / 天气）----
    static Color MixColor(Color a, Color b, float t)
    {
        if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
        return Color.FromArgb(
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    static bool IsLightColor(Color c)
    {
        return c.R * 299 + c.G * 587 + c.B * 114 > 150000;
    }

    RailItem MakeRail(string key, string icon, string name, string sub, string badge, bool active, bool eq)
    {
        RailItem it = new RailItem();
        it.Key = key; it.Icon = icon; it.Name = name; it.Sub = sub ?? ""; it.Badge = badge ?? "";
        it.Active = active; it.Eq = eq;
        return it;
    }

    void OpenModule(string key)
    {
        try
        {
            if (key == "music") { if (TrayApp.Current != null) TrayApp.Current.OpenMusic(); }
            else if (key == "todo") { if (TrayApp.Current != null) TrayApp.Current.OpenEvents(); }
            else if (key == "magnet") DmForm.Open();
            else if (key == "search") { if (TrayApp.Current != null) TrayApp.Current.Search(); }
            else if (key == "chat") ChuanShu.Open();
            else if (key == "box") { if (TrayApp.Current != null) TrayApp.Current.OpenBox(); }
            else if (key == "weather") { if (TrayApp.Current != null) TrayApp.Current.OpenWeather(); }
        }
        catch { }
    }

    List<RailItem> BuildRailItems()
    {
        List<RailItem> top = new List<RailItem>();
        List<RailItem> bottom = new List<RailItem>();
        if (AppData.MusicEnabled)
        {
            string sub = I18n.T("islandRailMusicSub");
            if (Music.Playing)
            {
                sub = I18n.T("islandRailPlaying");
                if (!string.IsNullOrEmpty(Music.Track)) sub += " · " + Music.Track;
            }
            else if (Music.HasTrack)
            {
                sub = I18n.T("islandRailPaused");
                if (!string.IsNullOrEmpty(Music.Track)) sub += " · " + Music.Track;
            }
            top.Add(MakeRail("music", "music", I18n.T("islandRailMusic"), sub, "", Music.Playing, Music.Playing));
        }
        if (AppData.EventsEnabled)
        {
            int n = 0;
            try { n = Reminders.TodayOpenCount(); } catch { }
            string badge = n > 0 ? (n > 9 ? "9+" : n.ToString()) : "";
            string sub = n > 0 ? I18n.F("islandRailTodoFmt", n) : I18n.T("islandRailTodoNone");
            top.Add(MakeRail("todo", "todo", I18n.T("islandRailTodo"), sub, badge, false, false));
        }
        if (AppData.DmEnabled)
        {
            int run = 0;
            long done = 0, size = 0;
            double speed = 0;
            try
            {
                lock (DmEngine.SyncRoot)
                {
                    foreach (DmTask t in DmData.Tasks)
                    {
                        if (t == null || !t.Running) continue;
                        run++;
                        done += t.Done;
                        if (t.Size > 0) size += t.Size;
                        speed += t.Speed;
                    }
                }
            }
            catch { }
            string badge = "";
            string sub = I18n.T("islandRailMagnetIdle");
            if (run > 0)
            {
                string ps = "--";
                if (size > 0)
                {
                    int pct = (int)Math.Max(0, Math.Min(100, done * 100 / size));
                    ps = pct.ToString();
                    badge = ps + "%";
                }
                string sp = speed >= 1024 * 1024
                    ? (speed / 1024 / 1024).ToString("F1") + " MB/s"
                    : (speed / 1024).ToString("F0") + " KB/s";
                sub = I18n.F("islandRailMagnetFmt", run, ps, sp);
            }
            top.Add(MakeRail("magnet", "download", I18n.T("islandRailMagnet"), sub, badge, false, false));
        }
        top.Add(MakeRail("search", "search", I18n.T("islandRailSearch"), I18n.T("islandRailSearchSub"), "", false, false));

        if (AppData.CsEnabled)
        {
            int n = 0;
            try { n = ChuanShu.TotalUnread(); } catch { }
            string badge = n > 0 ? (n > 9 ? "9+" : n.ToString()) : "";
            string sub = n > 0 ? I18n.F("islandRailChatFmt", n) : I18n.T("islandRailChatNone");
            bottom.Add(MakeRail("chat", "chat", I18n.T("islandRailChat"), sub, badge, false, false));
        }
        if (AppData.BoxEnabled)
            bottom.Add(MakeRail("box", "box", I18n.T("islandRailBox"), I18n.T("islandRailBoxSub"), "", false, false));
        if (AppData.WeatherEnabled)
        {
            string sub = I18n.T("islandRailWeatherOffline");
            if (HasWeather())
            {
                CsWeatherInfo w = CsWeather.Current;
                if (w != null)
                {
                    string t = (w.Temp ?? "").Trim();
                    string tx = (w.Text ?? "").Trim();
                    if (t.Length > 0) sub = tx.Length > 0 ? t + " · " + tx : t;
                    else if (tx.Length > 0) sub = tx;
                }
            }
            bottom.Add(MakeRail("weather", "weather", I18n.T("islandRailWeather"), sub, "", false, false));
        }

        List<RailItem> l = new List<RailItem>();
        l.AddRange(top);
        if (top.Count > 0 && bottom.Count > 0) l.Add(null);   // 高频 4 项 ｜ 工具 3 项
        l.AddRange(bottom);
        return l;
    }

    // 竖栏分页：每页最多 RailViewSlots 项（组间以 null 分隔；当前正好 高频 4 项 / 工具 3 项两页）
    List<List<RailItem>> BuildRailPages()
    {
        List<List<RailItem>> pages = new List<List<RailItem>>();
        List<RailItem> cur = new List<RailItem>();
        foreach (RailItem it in BuildRailItems())
        {
            if (it == null)
            {
                if (cur.Count > 0) { pages.Add(cur); cur = new List<RailItem>(); }
                continue;
            }
            cur.Add(it);
            if (cur.Count >= RailViewSlots) { pages.Add(cur); cur = new List<RailItem>(); }
        }
        if (cur.Count > 0) pages.Add(cur);
        return pages;
    }

    // 自绘线性矢量图标（24×24 设计框），复用旧版灵动岛的图标路径
    void DrawRailIcon(Graphics g, string kind, RectangleF r, Color col, float sw)
    {
        if (kind == "weather") { DrawCloud(g, r, col, sw); return; }
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (Pen p = new Pen(col, Math.Max(1.1f, sw)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case "music":
                        g.DrawLine(p, Pt(r, 9, 18), Pt(r, 9, 6));
                        g.DrawLine(p, Pt(r, 19, 16), Pt(r, 19, 4));
                        g.DrawLine(p, Pt(r, 9, 6), Pt(r, 19, 4));
                        using (SolidBrush mb = new SolidBrush(col))
                        {
                            g.FillEllipse(mb, r.X + r.Width * 4.3f / 24f, r.Y + r.Height * 15.7f / 24f, r.Width * 4.6f / 24f, r.Height * 4.6f / 24f);
                            g.FillEllipse(mb, r.X + r.Width * 14.3f / 24f, r.Y + r.Height * 13.7f / 24f, r.Width * 4.6f / 24f, r.Height * 4.6f / 24f);
                        }
                        break;
                    case "todo":
                        using (GraphicsPath tp = HubForm.RoundedPath(
                            new Rectangle((int)Math.Round(r.X + r.Width * 4f / 24f), (int)Math.Round(r.Y + r.Height * 4f / 24f),
                                (int)Math.Round(r.Width * 16f / 24f), (int)Math.Round(r.Height * 16f / 24f)),
                            Math.Max(2, (int)Math.Round(r.Width * 4f / 24f))))
                            g.DrawPath(p, tp);
                        g.DrawLines(p, new PointF[] { Pt(r, 8.3f, 12.2f), Pt(r, 10.8f, 14.7f), Pt(r, 15.6f, 9.4f) });
                        break;
                    case "box":
                        g.DrawRectangle(p, r.X + r.Width * 4f / 24f, r.Y + r.Height * 9f / 24f, r.Width * 16f / 24f, r.Height * 11f / 24f);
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
                }
            }
        }
        finally { g.SmoothingMode = old; }
    }

    void DrawRailBadge(Graphics g, Rectangle tile, string text, IslandPalette.Spec pal, Color ringCol)
    {
        using (Font fb = F(7.5f, FontStyle.Bold))
        {
            float tw = MW(g, text, fb);
            int h = S(12);
            int bw = Math.Max(h, (int)Math.Ceiling(tw) + S(5));
            Rectangle br = new Rectangle(tile.Right + S(5) - bw, tile.Y - S(4), bw, h);
            int ring = Math.Max(1, S(1));
            int rad = h / 2;
            using (GraphicsPath sp = HubForm.RoundedPath(Rectangle.Inflate(br, ring, ring), rad + ring))
            using (SolidBrush sb = new SolidBrush(ringCol)) g.FillPath(sb, sp);
            using (GraphicsPath bp = HubForm.RoundedPath(br, rad))
            using (SolidBrush bb = new SolidBrush(pal.Accent)) g.FillPath(bb, bp);
            using (StringFormat sf = new StringFormat())
            using (SolidBrush tb = new SolidBrush(pal.OnAccent))
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, fb, tb, new RectangleF(br.X, br.Y - S(0.5f), br.Width, br.Height), sf);
            }
        }
    }

    // 音乐播放中：图标右上角小均衡器胶囊
    void DrawRailEq(Graphics g, Rectangle tile, IslandPalette.Spec pal)
    {
        int w = S(14), h = S(10);
        Rectangle r = new Rectangle(tile.Right + S(5) - w, tile.Y - S(4), w, h);
        bool light = IsLightColor(pal.Bg1);
        Color bd = light ? MixColor(pal.Accent, pal.Bg1, 0.35f) : MixColor(pal.Bg2, pal.Text, 0.22f);
        Color bg = light ? pal.Bg1 : MixColor(pal.Bg2, Color.Black, 0.22f);
        using (GraphicsPath op = HubForm.RoundedPath(r, h / 2))
        using (SolidBrush ob = new SolidBrush(bd)) g.FillPath(ob, op);
        int inset = Math.Max(1, S(1));
        Rectangle ir = Rectangle.Inflate(r, -inset, -inset);
        using (GraphicsPath ip = HubForm.RoundedPath(ir, Math.Max(1, ir.Height / 2)))
        using (SolidBrush ib = new SolidBrush(bg)) g.FillPath(ib, ip);
        float barW = Math.Max(1.2f, Sf(1.5f));
        int cx = r.X + r.Width / 2;
        int baseY = r.Y + r.Height / 2;
        int[] hs = { S(4), S(6), S(3) };
        using (SolidBrush bb = new SolidBrush(pal.Accent))
        {
            for (int i = 0; i < 3; i++)
            {
                int bh = hs[i];
                int bx = (int)Math.Round(cx + (i - 1) * Sf(3.2f) - barW / 2f);
                int by = baseY - bh / 2;
                using (GraphicsPath bp = HubForm.RoundedPath(new Rectangle(bx, by, Math.Max(1, (int)Math.Round(barW)), bh), Math.Max(1, (int)Math.Round(barW / 2f))))
                    g.FillPath(bb, bp);
            }
        }
    }

    void DrawRail(Graphics g, Rectangle r, IslandPalette.Spec pal, Point mp, out RailItem hover)
    {
        hover = null;
        railSlots.Clear();
        List<List<RailItem>> pages = BuildRailPages();
        if (railPage < 0 || railPage >= pages.Count) railPage = 0;
        if (pages.Count == 0) return;
        List<RailItem> pageItems = pages[railPage];
        int railW = S(RailW), slotH = S(RailSlotH), padY = S(RailCapPadY);
        int capW = S(RailCapW), capH = padY * 2 + RailViewSlots * slotH;
        int capX = r.X + (railW - capW) / 2, capY = r.Y + (r.Height - capH) / 2;
        Rectangle capR = new Rectangle(capX, capY, capW, capH);
        int rad = Math.Max(1, capW / 2);
        bool light = IsLightColor(pal.Bg1);
        Color railTop = MixColor(pal.Bg1, pal.Bg2, 0.42f);
        Color railBot = MixColor(pal.Bg1, pal.Bg2, 0.88f);
        Color railMid = MixColor(railTop, railBot, 0.5f);
        Color tileHov = MixColor(railMid, pal.Text, 0.16f);
        Color tileHovBd = MixColor(railMid, pal.Text, 0.24f);
        Color glyph = MixColor(pal.Sub, pal.Text, 0.38f);
        Color ringCol = railMid;

        // 紧凑玻璃胶囊：左 3px 强调色 + 渐变底，仅 4 槽高；更多模块靠滚轮隐式翻页
        using (GraphicsPath cp = HubForm.RoundedPath(capR, rad))
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(capR.X, capR.Y, capR.Width, capR.Height + 1), railTop, railBot, 90f))
                g.FillPath(bg, cp);
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(cp, CombineMode.Intersect);
                int bandW = Math.Max(1, S(3));
                using (LinearGradientBrush ab = new LinearGradientBrush(new Rectangle(capR.X, capR.Y, bandW, capR.Height + 1), MixColor(pal.Accent, Color.White, 0.18f), pal.Accent, 90f))
                    g.FillRectangle(ab, capR.X, capR.Y, bandW, capR.Height);
                int hh = Math.Max(2, S(16));
                using (LinearGradientBrush hb = new LinearGradientBrush(new Rectangle(capR.X, capR.Y, capR.Width, hh + 1), Color.FromArgb(light ? 36 : 20, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillRectangle(hb, capR.X, capR.Y, capR.Width, hh);
            }
            finally { g.Restore(st); }
            using (Pen bp = new Pen(MixColor(railBot, pal.Text, 0.14f), Math.Max(1f, Sf(1f)))) g.DrawPath(bp, cp);
        }

        int cx = capX + capW / 2 + S(1);
        int tileSz = S(RailTileSz), tileRad = S(7);
        int contentH = pageItems.Count * slotH;
        int y = capY + padY + Math.Max(0, (RailViewSlots * slotH - contentH) / 2);
        float glyphSz = Sf(RailGlyphSz);
        float sw = Math.Max(1.15f, Sf(1.35f));

        foreach (RailItem it in pageItems)
        {
            it.Slot = new Rectangle(capX, y, capW, slotH);
            railSlots[it.Key] = it.Slot;
            int ty = y + (slotH - tileSz) / 2;
            it.Tile = new Rectangle(cx - tileSz / 2, ty, tileSz, tileSz);
            bool hov = it.Slot.Contains(mp);
            if (hov) hover = it;

            Color fg = it.Active ? pal.OnAccent : (hov ? pal.Text : glyph);
            if (it.Active)
            {
                using (GraphicsPath tp = HubForm.RoundedPath(it.Tile, tileRad))
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(it.Tile.X, it.Tile.Y, it.Tile.Width, it.Tile.Height + 1), MixColor(pal.Accent, Color.White, 0.16f), pal.Accent, 90f))
                        g.FillPath(lb, tp);
                    Color border = MixColor(pal.Accent, Color.White, 0.28f);
                    using (Pen bp = new Pen(border, Math.Max(1f, Sf(1f)))) g.DrawPath(bp, tp);
                }
            }
            else if (hov)
            {
                using (GraphicsPath tp = HubForm.RoundedPath(it.Tile, tileRad))
                {
                    using (SolidBrush sb = new SolidBrush(tileHov)) g.FillPath(sb, tp);
                    using (Pen bp = new Pen(tileHovBd, Math.Max(1f, Sf(1f)))) g.DrawPath(bp, tp);
                }
            }
            RectangleF gr = new RectangleF(it.Tile.X + (it.Tile.Width - glyphSz) / 2f, it.Tile.Y + (it.Tile.Height - glyphSz) / 2f, glyphSz, glyphSz);
            DrawRailIcon(g, it.Icon, gr, fg, sw);
            if (it.Eq) DrawRailEq(g, it.Tile, pal);
            else if (!string.IsNullOrEmpty(it.Badge)) DrawRailBadge(g, it.Tile, it.Badge, pal, ringCol);

            string key = it.Key;
            AddHit(it.Slot, "rail", delegate { OpenModule(key); });
            y += slotH;
        }
    }

    // 悬停竖栏图标：右侧浮出「名称 · 状态」小胶囊
    void DrawRailTip(Graphics g, Rectangle r, RailItem it, IslandPalette.Spec pal)
    {
        if (it == null || string.IsNullOrEmpty(it.Name)) return;
        using (Font fn = F(11.5f, FontStyle.Bold))
        using (Font fs = F(11f, FontStyle.Regular))
        {
            int h = S(26), padL = S(11), padR = S(12);
            int x = r.X + S(RailW) + S(8);
            int maxW = r.Right - S(8) - x;
            float dot = Math.Max(4f, Sf(5f)), gap1 = Sf(7f), gap2 = Sf(8f);
            string sub = it.Sub ?? "";
            float nameW = MW(g, it.Name, fn);
            float subW = sub.Length > 0 ? MW(g, sub, fs) : 0f;
            float fixedW = padL + dot + gap1 + nameW + padR;
            float availSub = maxW - fixedW - (sub.Length > 0 ? gap2 : 0f);
            string subShow = sub;
            if (sub.Length > 0 && subW > availSub)
            {
                if (availSub > S(24)) { subShow = ClipToWidth(g, sub, fs, availSub); subW = MW(g, subShow, fs); }
                else { subShow = ""; subW = 0f; }
            }
            int w = (int)Math.Ceiling(fixedW + (subShow.Length > 0 ? gap2 + subW : 0f));
            if (w > maxW) w = maxW;
            if (w < S(40)) return;
            int y = it.Slot.Y + (it.Slot.Height - h) / 2;
            int minY = r.Y + S(48); // 避开顶部标签行，提示浮在标签下方
            if (y < minY) y = minY;
            if (y + h > r.Bottom - S(6)) y = r.Bottom - S(6) - h;
            Rectangle box = new Rectangle(x, y, w, h);
            bool light = IsLightColor(pal.Bg1);
            Color bg = light ? pal.Bg1 : MixColor(pal.Bg2, Color.Black, 0.22f);
            Color bd = MixColor(bg, pal.Text, light ? 0.16f : 0.14f);
            using (GraphicsPath bp = HubForm.RoundedPath(box, S(9)))
            {
                using (SolidBrush sb = new SolidBrush(bg)) g.FillPath(sb, bp);
                using (Pen p = new Pen(bd, Math.Max(1f, Sf(1f)))) g.DrawPath(p, bp);
            }
            float cy = box.Y + box.Height / 2f;
            using (SolidBrush db = new SolidBrush(pal.Accent)) g.FillEllipse(db, box.X + padL, cy - dot / 2f, dot, dot);
            float tx = box.X + padL + dot + gap1;
            Txt(g, it.Name, fn, pal.Text, tx, box.Y + (box.Height - fn.GetHeight()) / 2f + S(0.5f));
            if (subShow.Length > 0)
            {
                float sx = tx + nameW + gap2;
                Txt(g, subShow, fs, MixColor(pal.Sub, pal.Text, 0.45f), sx, box.Y + (box.Height - fs.GetHeight()) / 2f + S(0.8f));
            }
        }
    }

    void PaintExpanded(Graphics g, Rectangle r, IslandPalette.Spec pal)
    {
        if (items == null || tagsCache == null) { RefreshTags(true); EnsureActiveTag(); LoadItems(true); }
        int rad = S(24);
        using (Bitmap tex = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb))
        {
            using (Graphics cg = Graphics.FromImage(tex))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, r.Width, r.Height + 1), pal.Bg1, pal.Bg2, 90f))
                    cg.FillRectangle(bg, 0, 0, r.Width, r.Height);
                int hh = Math.Max(2, Math.Min(r.Height / 2, S(26)));
                using (LinearGradientBrush hb = new LinearGradientBrush(new Rectangle(0, 0, r.Width, hh + 1), pal.InnerColor, Color.FromArgb(0, 255, 255, 255), 90f))
                    cg.FillRectangle(hb, 0, 0, r.Width, hh);
            }
            using (GraphicsPath gp = HubForm.RoundedPath(r, rad))
            using (TextureBrush tb = new TextureBrush(tex, WrapMode.Clamp))
                g.FillPath(tb, gp);
        }

        int left = r.X + S(RailW) + S(8), right = r.X + r.Width - S(18), top = r.Y + S(12);
        Point mp = PointToClient(Cursor.Position);
        RailItem hoverRail = null;
        DrawRail(g, r, pal, mp, out hoverRail);
        int tagH = S(28), tagY = top + S(1);
        int swW = S(66), swH = S(28);
        Rectangle sw = new Rectangle(right - swW, top, swW, swH);
        bool two = rowsCur >= 2;

        List<IslandMsgs.Src> ms = IslandMsgs.Active();
        int msgW = MeasureMTags(g, ms, 3);
        int msgRight = sw.X - S(8);
        int msgLeft = msgRight - msgW;
        int availRight = msgLeft - S(8);

        // 标签行
        int x = left;
        int addW = MeasureAddTag(g);
        List<IslandGrids.Tag> tags = tagsCache ?? new List<IslandGrids.Tag>();
        string activeKey = AppData.IslandActiveTag;
        int activeIdx = -1;
        for (int i = 0; i < tags.Count; i++) if (tags[i].Key == activeKey) { activeIdx = i; break; }
        bool activeFits = false;
        int reserveForActive = 0;
        if (activeIdx >= 0)
        {
            reserveForActive = MeasureTag(g, tags[activeIdx], true) + S(6);
            int sum = 0;
            for (int i = 0; i <= activeIdx; i++) sum += MeasureTag(g, tags[i], tags[i].Key == activeKey) + S(6);
            activeFits = left + sum + addW <= availRight;
        }
        bool activeDrawn = false;
        for (int i = 0; i < tags.Count; i++)
        {
            IslandGrids.Tag t = tags[i];
            bool on = t.Key == activeKey;
            if (!activeFits && i != activeIdx && on) continue;
            if (!activeFits && i > activeIdx && !activeDrawn) continue;
            int tw = MeasureTag(g, t, on);
            int limit = activeFits || activeDrawn ? availRight : availRight - reserveForActive;
            if (x + tw > limit) continue;
            DrawTagPill(g, t, new Rectangle(x, tagY, tw, tagH), on, pal);
            HitItem h = new HitItem();
            h.R = new Rectangle(x, tagY, tw, tagH); h.Kind = "tag"; h.TagKey = t.Key;
            hits.Add(h);
            if (on) activeDrawn = true;
            x += tw + S(6);
        }
        if (x + addW <= availRight)
        {
            DrawAddTag(g, new Rectangle(x, tagY, addW, tagH), pal);
            AddHit(new Rectangle(x, tagY, addW, tagH), "addtag", delegate
            {
                string s = IslandGrids.PromptText(I18n.T("islandTagNew"), "", I18n.T("islandTagName"));
                if (s == null) return;
                GridCfg ng = IslandGrids.NewTag(s);
                if (ng != null) { AppData.IslandActiveTag = IslandGrids.KeyOf(ng); AppData.SaveSettings(); }
                RefreshAll(true);
            });
        }

        // 右侧消息小标签 + 排数切换
        DrawMTags(g, ms, 3, msgRight, top, pal);
        DrawRowsSwitch(g, sw, two, pal);

        // 图标排：1 排时在内容区垂直居中，2 排顶部对齐（统一高 210）
        int gridTop = top + S(30) + S(10);
        int rows = two ? 2 : 1;
        bool hasSlider = items.Count > Cols * rows;
        int areaBottom = r.Bottom - S(12) - (hasSlider ? S(SliderH) : 0);
        int rowBlockH = rows * S(ItemH) + (rows - 1) * S(RowGap);
        int gridStartY = two ? gridTop : gridTop + Math.Max(0, (areaBottom - gridTop - rowBlockH) / 2);
        int cellW = Math.Max(1, (right - left) / Cols);
        GraphicsState gs = g.Save();
        g.SetClip(new Rectangle(r.X, gridTop, r.Width, Math.Max(1, areaBottom - gridTop)));
        for (int c = 0; c < Cols; c++)
        {
            int col = scrollCols + c;
            for (int ri = 0; ri < rows; ri++)
            {
                int idx = col * rows + ri;
                if (idx < 0 || idx >= items.Count) continue;
                IslandGrids.Item it = items[idx];
                int cx = left + c * cellW + (cellW - S(IconSz)) / 2;
                int iy = gridStartY + ri * S(ItemH + RowGap);
                Rectangle ir = new Rectangle(cx, iy, S(IconSz), S(IconSz));
                Rectangle cr = new Rectangle(left + c * cellW, iy, cellW, S(ItemH));
                bool hov = cr.Contains(mp);
                if (hov)
                    using (GraphicsPath hp = HubForm.RoundedPath(ir, S(11)))
                    using (SolidBrush hb = new SolidBrush(pal.TileH)) g.FillPath(hb, hp);
                try
                {
                    Bitmap bmp = Icons.Get(it.Path, it.IsDir);
                    if (bmp != null) g.DrawImage(bmp, ir);
                }
                catch { }
                // 文档标签全是文件/文件夹，一律常显名称；其它标签里程序项只显示图标，悬停再出名称
                bool alwaysLabel = itemsKey == IslandGrids.DeskKey || !IslandGrids.IsProgramItem(it.Path, it.IsDir);
                if (alwaysLabel || hov)
                {
                    using (Font fl = F(11f, FontStyle.Regular))
                    {
                        string lb = ClipToWidth(g, it.Label, fl, S(58));
                        float lw = MW(g, lb, fl);
                        Txt(g, lb, fl, Color.FromArgb(hov ? 255 : 232, pal.Text), cx + (ir.Width - lw) / 2f, ir.Bottom + S(4));
                    }
                }
                HitItem h = new HitItem();
                h.R = cr; h.Kind = "item"; h.ItemKey = itemsKey; h.ItemPath = it.Path; h.ItemIsDir = it.IsDir;
                string op = it.Path;
                h.Act = delegate { IslandGrids.Open(op); };
                hits.Add(h);
            }
        }
        g.Restore(gs);

        // 溢出滑条：可见列 / 总列数
        if (hasSlider)
        {
            int sy = r.Bottom - S(12) - S(7);
            int tx = left, tw2 = right - left;
            using (GraphicsPath tp = HubForm.RoundedPath(new Rectangle(tx, sy - S(2), tw2, S(4)), S(2)))
            using (SolidBrush tb = new SolidBrush(pal.TileH)) g.FillPath(tb, tp);
            int totalCols = ColCount();
            float thumbW = Math.Max(Sf(24), tw2 * (float)Cols / totalCols);
            float x0 = MaxScroll() > 0 ? (tw2 - thumbW) * scrollCols / MaxScroll() : 0f;
            Rectangle thumb = new Rectangle((int)(tx + x0), sy - S(3), (int)thumbW, S(6));
            using (GraphicsPath thp = HubForm.RoundedPath(thumb, S(3)))
            using (SolidBrush thb = new SolidBrush(pal.Accent)) g.FillPath(thb, thp);
            sliderTx = tx; sliderTw = tw2;
            AddHit(new Rectangle(tx - S(4), sy - S(8), tw2 + S(8), S(16)), "slider", null);
        }

        if (hoverRail != null && !sliderDrag) DrawRailTip(g, r, hoverRail, pal);
    }

    // ================= 绘制入口 =================
    // 画到逻辑表面 (0,0,w,h)：窗口呈现（Present）与探针快照（Snapshot）共用
    void Render(Graphics g, int w, int h)
    {
        hits.Clear();
        if (w <= 2 || h <= 2) return;
        Rectangle r = new Rectangle(0, 0, w, h);
        IslandPalette.Spec pal = IslandPalette.Current;
        if (thin && !expanded) { PaintThin(g, r, pal); return; }
        if (!expanded) { PaintPill(g, r, pal); return; }
        if (w < S(300)) return;
        PaintExpanded(g, r, pal);
    }

    void OnPaint(object sender, PaintEventArgs ev) { Present(); }
}