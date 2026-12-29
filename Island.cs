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
using System.Windows.Automation;
using Microsoft.Win32;
using DesktopGrids;

// 灵动岛（桌面方格并入版）
// · 收起态 = 左右对半的双色胶囊 168×38：左半强调色实块放天气（纯内网/无有效天气回退星期+日期），
//   右半底色渐变按优先级放活动/喝水提醒 › 格格坞消息（图标 + 角标，1–9、>9 显 9+，可切圆点）› 时间；被窗口压住优先自动避让，整屏无空位也保持胶囊可见
// · 展开态 = 720 宽：左侧 64px 槽位放一枚紧凑玻璃胶囊（4 槽高，滚轮隐式翻页：音乐/待办/极磁/搜索 ｜ 传书/宝盒/天气）
//   + 右侧标签行（文档固定第一 + 其余可编辑标签 + 消息小标签 + 排数切换）+ 10 列 44px 图标排
//   （默认 1 排 10 个，可切 2 排 20 个，超出底部出 4px 滑条；1/2 排统一高 210，单排网格垂直居中；文件夹和普通文件常显名称，程序项默认只显示图标、悬停才出名称）
// · 标签即方格（继续读写 grids.ini 的 GridCfg）：右键标签 重命名 / 上移 / 下移 / 新建 / 删除，文档固定不可改
// 文件多选 / 右键复制：标准 CF_HDROP 剪贴板，复制后可在任意支持文件粘贴的软件中粘贴
static class IslandShare
{
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    const int SW_SHOW = 5;
    const int SW_RESTORE = 9;
    const int SW_MINIMIZE = 6;

    public static Action<IList<string>> CopyHookForProbe;   // 探针用：拦截真实剪贴板

    public static string[] TargetKeys()
    {
        return new string[] { "chuanshu", "weixin", "dingtalk", "qq", "feishu", "wxwork" };
    }

    public static string TargetNameKey(string key)
    {
        switch (key)
        {
            case "chuanshu": return "islandTargetChuanshu";
            case "weixin": return "islandTargetWeixin";
            case "dingtalk": return "islandTargetDingtalk";
            case "qq": return "islandTargetQQ";
            case "feishu": return "islandTargetFeishu";
            case "wxwork": return "islandTargetWxwork";
            default: return "islandTargetWeixin";
        }
    }

    public static string TargetName(string key)
    {
        return I18n.T(TargetNameKey(key));
    }

    public static DataObject BuildClipboardData(IList<string> paths)
    {
        List<string> ok = new List<string>();
        if (paths != null)
        {
            foreach (string p in paths)
            {
                if (string.IsNullOrEmpty(p)) continue;
                string full = p;
                try { full = Path.GetFullPath(p); } catch { }
                if (!File.Exists(full) && !Directory.Exists(full)) continue;
                bool dup = false;
                foreach (string x in ok) if (string.Equals(x, full, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                if (!dup) ok.Add(full);
            }
        }
        DataObject d = new DataObject();
        d.SetData(DataFormats.FileDrop, ok.ToArray());
        return d;
    }

    public static bool CopyFilesToClipboard(IList<string> paths)
    {
        try
        {
            DataObject d = BuildClipboardData(paths);
            string[] arr = d.GetData(DataFormats.FileDrop) as string[];
            if (arr == null || arr.Length == 0) return false;
            for (int i = 0; i < 6; i++)
            {
                try
                {
                    Clipboard.SetDataObject(d, true, 10, 120);
                    return true;
                }
                catch { System.Threading.Thread.Sleep(60); }
            }
        }
        catch { }
        return false;
    }

    static IntPtr FindMainWindow(string[] processNames)
    {
        if (processNames == null) return IntPtr.Zero;
        foreach (string name in processNames)
        {
            Process[] ps = null;
            try
            {
                ps = Process.GetProcessesByName(name);
                foreach (Process p in ps)
                {
                    try
                    {
                        IntPtr h = p.MainWindowHandle;
                        if (h != IntPtr.Zero && IsWindow(h)) return h;
                    }
                    catch { }
                }
            }
            catch { }
            finally
            {
                if (ps != null)
                    foreach (Process p in ps) { try { p.Dispose(); } catch { } }
            }
        }
        return IntPtr.Zero;
    }

    public static IntPtr FindTargetWindow(string key)
    {
        switch (key)
        {
            case "weixin": return FindMainWindow(new string[] { "Weixin", "WeChat" });
            case "dingtalk": return FindMainWindow(new string[] { "DingTalk", "Dingtalk", "DingtalkLauncher" });
            case "qq": return FindMainWindow(new string[] { "QQ", "QQNT" });
            case "feishu": return FindMainWindow(new string[] { "Feishu", "Lark" });
            case "wxwork": return FindMainWindow(new string[] { "WXWork", "WeCom" });
            default: return IntPtr.Zero;
        }
    }

    public static IntPtr FindWeChatWindow()
    {
        return FindTargetWindow("weixin");
    }

    static string CleanExePath(string raw)
    {
        try
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return null;
            if (s.StartsWith("\""))
            {
                int q = s.IndexOf('"', 1);
                if (q > 1) s = s.Substring(1, q - 1);
            }
            else
            {
                int comma = s.LastIndexOf(',');
                if (comma > 0 && comma > s.LastIndexOf('\\'))
                {
                    int dummy;
                    if (int.TryParse(s.Substring(comma + 1).Trim(), out dummy)) s = s.Substring(0, comma).Trim();
                }
                int exeIdx = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (exeIdx > 0) s = s.Substring(0, exeIdx + 4);
            }
            s = Environment.ExpandEnvironmentVariables(s.Trim());
            return File.Exists(s) ? s : null;
        }
        catch { return null; }
    }

    static string ReadAppPath(string exeName)
    {
        string[] subKeys = new string[]
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exeName,
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\" + exeName
        };
        foreach (string sk in subKeys)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(sk))
                {
                    if (k != null)
                    {
                        string p = CleanExePath(k.GetValue("") as string);
                        if (!string.IsNullOrEmpty(p)) return p;
                    }
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(sk))
                {
                    if (k != null)
                    {
                        string p = CleanExePath(k.GetValue("") as string);
                        if (!string.IsNullOrEmpty(p)) return p;
                    }
                }
            }
            catch { }
        }
        return null;
    }

    static string ReadUninstallIcon(string nameContains)
    {
        string[] roots = new string[]
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        };
        for (int r = 0; r < 3; r++)
        {
            RegistryKey root = r == 0 ? Registry.LocalMachine : (r == 1 ? Registry.LocalMachine : Registry.CurrentUser);
            string rkPath = r == 2 ? @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall" : roots[r];
            try
            {
                using (RegistryKey rootKey = root.OpenSubKey(rkPath))
                {
                    if (rootKey == null) continue;
                    string[] names = rootKey.GetSubKeyNames();
                    foreach (string n in names)
                    {
                        try
                        {
                            using (RegistryKey k = rootKey.OpenSubKey(n))
                            {
                                if (k == null) continue;
                                string dn = k.GetValue("DisplayName") as string;
                                if (string.IsNullOrEmpty(dn)) continue;
                                string dnt = dn.Trim();
                                if (string.Equals(nameContains, "QQ", StringComparison.OrdinalIgnoreCase))
                                {
                                    // 避免匹配到 QQ 浏览器 / QQ 音乐等其他腾讯软件
                                    if (!(string.Equals(dnt, "QQ", StringComparison.OrdinalIgnoreCase)
                                        || string.Equals(dnt, "腾讯QQ", StringComparison.OrdinalIgnoreCase)
                                        || dnt.StartsWith("QQ ", StringComparison.OrdinalIgnoreCase)
                                        || dnt.StartsWith("QQ(", StringComparison.OrdinalIgnoreCase))) continue;
                                }
                                else if (dn.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                                string p = CleanExePath(k.GetValue("DisplayIcon") as string);
                                if (!string.IsNullOrEmpty(p)) return p;
                                string loc = k.GetValue("InstallLocation") as string;
                                if (!string.IsNullOrEmpty(loc))
                                {
                                    loc = Environment.ExpandEnvironmentVariables(loc.Trim().Trim('"'));
                                    if (Directory.Exists(loc))
                                    {
                                        string alt = FindExeInDir(loc, nameContains);
                                        if (!string.IsNullOrEmpty(alt)) return alt;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }
        return null;
    }

    static string FindExeInDir(string dir, string hint)
    {
        try
        {
            string[] exes = Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly);
            foreach (string e in exes)
            {
                string n = Path.GetFileName(e);
                if (n.IndexOf(hint, StringComparison.OrdinalIgnoreCase) >= 0) return e;
            }
        }
        catch { }
        return null;
    }

    static string FindExeOnFixedDrives(string[] relativePaths)
    {
        List<string> roots = new List<string>();
        try
        {
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                    roots.Add(d.RootDirectory.FullName.TrimEnd('\\'));
                }
                catch { }
            }
        }
        catch { }
        foreach (string rel in relativePaths)
        {
            foreach (string root in roots)
            {
                try
                {
                    string p = Path.Combine(root, rel);
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
        }
        return null;
    }

    static string WeChatExePath()
    {
        try
        {
            foreach (string proto in new string[] { "weixin", "xweixin" })
            {
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(proto + @"\shell\open\command"))
                {
                    string cmd = k != null ? (k.GetValue("") as string) : null;
                    if (string.IsNullOrEmpty(cmd)) continue;
                    string p = cmd.Trim();
                    if (p.StartsWith("\""))
                    {
                        int q = p.IndexOf('"', 1);
                        if (q > 1) p = p.Substring(1, q - 1);
                    }
                    else
                    {
                        int sp = p.IndexOf(' ');
                        if (sp > 0) p = p.Substring(0, sp);
                    }
                    p = Environment.ExpandEnvironmentVariables(p);
                    if (File.Exists(p)) return p;
                }
            }
        }
        catch { }
        string ap = ReadAppPath("Weixin.exe");
        if (!string.IsNullOrEmpty(ap)) return ap;
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
        if (string.IsNullOrEmpty(pf86)) pf86 = pf;
        string[] cands = new string[]
        {
            Path.Combine(pf, @"Tencent\Weixin\Weixin.exe"),
            Path.Combine(pf86, @"Tencent\Weixin\Weixin.exe"),
            Path.Combine(pf, @"Tencent\WeChat\WeChat.exe"),
            Path.Combine(pf86, @"Tencent\WeChat\WeChat.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Tencent\Weixin\Weixin.exe")
        };
        foreach (string c in cands) { try { if (File.Exists(c)) return c; } catch { } }
        return FindExeOnFixedDrives(new string[] { @"Program Files\Tencent\Weixin\Weixin.exe", @"Program Files (x86)\Tencent\Weixin\Weixin.exe" });
    }

    // 目标软件的本机可执行文件路径；找不到返回空
    public static string TargetExePath(string key)
    {
        string p = null;
        try
        {
            switch (key)
            {
                case "weixin":
                    return WeChatExePath();
                case "dingtalk":
                    p = ReadAppPath("DingTalk.exe");
                    if (!string.IsNullOrEmpty(p)) return p;
                    p = ReadUninstallIcon("钉钉");
                    if (!string.IsNullOrEmpty(p)) return p;
                    return FindExeOnFixedDrives(new string[]
                    {
                        @"Program Files (x86)\DingDing\DingtalkLauncher.exe",
                        @"Program Files\DingDing\DingtalkLauncher.exe",
                        @"Program Files (x86)\DingDing\main\current\DingTalk.exe",
                        @"Program Files\DingDing\main\current\DingTalk.exe"
                    });
                case "qq":
                    p = ReadAppPath("QQ.exe");
                    if (!string.IsNullOrEmpty(p)) return p;
                    p = ReadUninstallIcon("QQ");
                    if (!string.IsNullOrEmpty(p)) return p;
                    return FindExeOnFixedDrives(new string[]
                    {
                        @"Program Files\Tencent\QQNT\QQ.exe",
                        @"Program Files (x86)\Tencent\QQNT\QQ.exe",
                        @"Program Files\Tencent\QQ\Bin\QQ.exe",
                        @"Program Files (x86)\Tencent\QQ\Bin\QQ.exe"
                    });
                case "feishu":
                    p = ReadAppPath("Feishu.exe");
                    if (!string.IsNullOrEmpty(p)) return p;
                    p = ReadAppPath("Lark.exe");
                    if (!string.IsNullOrEmpty(p)) return p;
                    p = ReadUninstallIcon("飞书");
                    if (!string.IsNullOrEmpty(p)) return p;
                    p = ReadUninstallIcon("Feishu");
                    if (!string.IsNullOrEmpty(p)) return p;
                    p = ReadUninstallIcon("Lark");
                    if (!string.IsNullOrEmpty(p)) return p;
                    string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    string[] fei = new string[]
                    {
                        Path.Combine(local, @"Feishu\Feishu.exe"),
                        Path.Combine(local, @"Programs\Feishu\Feishu.exe"),
                        Path.Combine(local, @"Lark\Lark.exe"),
                        Path.Combine(local, @"Programs\Lark\Lark.exe")
                    };
                    foreach (string c in fei) { try { if (File.Exists(c)) return c; } catch { } }
                    return FindExeOnFixedDrives(new string[]
                    {
                        @"Program Files\Feishu\Feishu.exe",
                        @"Program Files (x86)\Feishu\Feishu.exe",
                        @"Program Files\Lark\Lark.exe",
                        @"Program Files (x86)\Lark\Lark.exe"
                    });
                case "wxwork":
                    p = ReadAppPath("WXWork.exe");
                    if (!string.IsNullOrEmpty(p)) return p;
                    p = ReadUninstallIcon("企业微信");
                    if (!string.IsNullOrEmpty(p)) return p;
                    p = ReadUninstallIcon("WeCom");
                    if (!string.IsNullOrEmpty(p)) return p;
                    return FindExeOnFixedDrives(new string[]
                    {
                        @"Program Files (x86)\WXWork\WXWork.exe",
                        @"Program Files\WXWork\WXWork.exe"
                    });
            }
        }
        catch { }
        return p;
    }

    static bool ActivateWindow(IntPtr hWnd)
    {
        try
        {
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd)) return false;
            if (IsIconic(hWnd)) ShowWindowAsync(hWnd, SW_RESTORE);
            else ShowWindowAsync(hWnd, SW_SHOW);
            uint pid;
            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            uint curThread = GetCurrentThreadId();
            bool attached = false;
            if (fgThread != 0 && fgThread != curThread) attached = AttachThreadInput(curThread, fgThread, true);
            try
            {
                BringWindowToTop(hWnd);
                SetForegroundWindow(hWnd);
            }
            finally
            {
                if (attached) AttachThreadInput(curThread, fgThread, false);
            }
            return GetForegroundWindow() == hWnd;
        }
        catch { return false; }
    }

    // 返回 2=已激活到前台，1=找到窗口但激活未确认，0=未找到目标窗口/未启动
    public static int BringTargetToFront(string key)
    {
        if (key == "chuanshu")
        {
            try { return ChuanShu.BringChatForShare() ? 2 : 0; } catch { return 0; }
        }
        IntPtr h = FindTargetWindow(key);
        if (h != IntPtr.Zero) return ActivateWindow(h) ? 2 : 1;
        string exe = TargetExePath(key);
        if (string.IsNullOrEmpty(exe)) return 0;
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); } catch { return 0; }
        DateTime end = DateTime.Now.AddMilliseconds(4500);
        while (DateTime.Now < end)
        {
            try { Application.DoEvents(); } catch { }
            System.Threading.Thread.Sleep(120);
            h = FindTargetWindow(key);
            if (h != IntPtr.Zero) return ActivateWindow(h) ? 2 : 1;
        }
        return 0;
    }

    public static bool BringWeChatToFront()
    {
        return BringTargetToFront("weixin") == 2;
    }
}

static class Island
{
    static IslandForm form;
    static IslandWheelFilter filter;
    public static Func<Rectangle, bool> CoverTest;                  // 兼容旧探针：是否被遮挡
    public static Func<Rectangle, List<Rectangle>> ObstacleTest;    // 探针用：替代真实的窗口遮挡矩形
    static Graphics measureG;
    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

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
        // 灵动岛为常驻主入口，不再允许关闭；保留方法仅确保其可见
        AppData.IslandEnabled = true;
        AppData.SaveSettings();
        if (TrayApp.Current != null) TrayApp.Current.RefreshIslandState();
        else SetVisible(true);
    }

    public static void Show()
    {
        if (form == null || form.IsDisposed) form = new IslandForm();
        if (!form.Visible) form.Show();
        if (filter == null) { filter = new IslandWheelFilter(); Application.AddMessageFilter(filter); }
    }

    public static void Hide()
    {
        if (filter != null) { try { Application.RemoveMessageFilter(filter); } catch { } try { filter.Dispose(); } catch { } filter = null; }
        if (form != null && !form.IsDisposed) form.Close();
        form = null;
    }

    // 统一入口：从托盘 / 设置 / 组件唤起点直接展开灵动岛的对应岛内页（不再弹独立窗口）
    public static void ShowModule(string key)
    {
        Show();
        if (form != null && !form.IsDisposed) form.ShowModulePage(key);
    }

    public static bool KeyHookActive { get { return filter != null && filter.KeyHookInstalled; } }
    public static bool WheelFilterActive { get { return filter != null; } }

    // 统一入口：按开关 / 隐藏全部 / 全屏的最终结果显示或隐藏
    public static void SetVisible(bool on)
    {
        if (on) Show(); else Hide();
    }

    public static void SyncFromSettings() { SetVisible(true); }   // 常驻，不随旧配置关闭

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

    // 前台窗口切换（如切回桌面 / 窗口最小化）后立即重算避让，不等 300ms 轮询
    public static void RefreshAvoidance()
    {
        if (form != null && !form.IsDisposed) form.RefreshAvoidanceNow();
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

    static bool IsIgnoredWindowClass(string cls)
    {
        if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd"
            || cls == "TrayNotifyWnd" || cls == "SysListView32" || cls == "DV2ControlHost"
            || cls == "tooltips_class32" || cls == "#32768" || cls == "IME" || cls == "MSCTFIME UI"
            || cls == "GDI+ Hook Window Class" || cls == "TaskListThumbnailWnd") return true;
        return false;
    }

    // 枚举屏幕上可见的其它顶层窗口（含同进程的格格传书 / 偏好设置），排除桌面、任务栏、菜单、气泡与灵动岛自身
    public static List<Rectangle> Obstacles(Rectangle searchArea)
    {
        List<Rectangle> list = new List<Rectangle>();
        if (ObstacleTest != null)
        {
            List<Rectangle> over = ObstacleTest(searchArea);
            if (over != null) list.AddRange(over);
            return list;
        }
        if (CoverTest != null)
        {
            if (CoverTest(searchArea)) list.Add(searchArea);
            return list;
        }
        try
        {
            IntPtr self = IntPtr.Zero;
            if (form != null && !form.IsDisposed && form.IsHandleCreated) self = form.Handle;
            EnumWindows(delegate(IntPtr h, IntPtr lp)
            {
                if (h == self) return true;
                try
                {
                    if (!IsWindowVisible(h) || IsIconic(h)) return true;
                    int cloaked = 0;
                    try
                    {
                        if (DwmGetWindowAttribute(h, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
                    }
                    catch { }
                    RECT wr;
                    if (!GetWindowRect(h, out wr)) return true;
                    Rectangle r = Rectangle.FromLTRB(wr.Left, wr.Top, wr.Right, wr.Bottom);
                    if (r.Width <= 1 || r.Height <= 1 || !r.IntersectsWith(searchArea)) return true;
                    StringBuilder sb = new StringBuilder(128);
                    GetClassName(h, sb, sb.Capacity);
                    if (IsIgnoredWindowClass(sb.ToString())) return true;
                    list.Add(r);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return list;
    }

    // 兼容旧接口：是否有可见窗口盖住指定矩形
    public static bool CoveredByWindow(Rectangle screenRect)
    {
        List<Rectangle> os = Obstacles(screenRect);
        for (int i = 0; i < os.Count; i++) if (os[i].IntersectsWith(screenRect)) return true;
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}

// 滚轮 / Tab / 方向键：展开态且鼠标在岛内时生效（应用级消息过滤 + 低级键盘钩子，不抢其他窗口的 Tab 与方向键）
class IslandWheelFilter : IMessageFilter, IDisposable
{
    delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

    const int WH_KEYBOARD_LL = 13;
    IntPtr kbHook = IntPtr.Zero;
    HookProc kbProc;

    public IslandWheelFilter()
    {
        try
        {
            kbProc = KbCallback;
            kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, kbProc, IntPtr.Zero, 0);
        }
        catch { kbHook = IntPtr.Zero; }
    }

    public bool KeyHookInstalled { get { return kbHook != IntPtr.Zero; } }

    public void Dispose()
    {
        if (kbHook != IntPtr.Zero)
        {
            try { UnhookWindowsHookEx(kbHook); } catch { }
            kbHook = IntPtr.Zero;
        }
    }

    IntPtr KbCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0 && (wParam == (IntPtr)0x0100 || wParam == (IntPtr)0x0104))   // WM_KEYDOWN / WM_SYSKEYDOWN
            {
                int vk = Marshal.ReadInt32(lParam);
                bool isTab = vk == 0x09;                                  // VK_TAB
                bool isArrow = vk == 0x25 || vk == 0x26 || vk == 0x27 || vk == 0x28;   // 左 / 上 / 右 / 下
                if (isTab || isArrow)
                {
                    IslandForm f = Island.Form;
                    if (f != null && !f.IsDisposed && f.Visible && f.Expanded && f.Bounds.Contains(Cursor.Position))
                    {
                        if (isTab)
                        {
                            bool shift = (GetAsyncKeyState(0x10) & 0x8000) != 0;
                            if (f.HandleTabKey(shift)) return (IntPtr)1;
                        }
                        else if (f.HandleArrowKey(vk)) return (IntPtr)1;
                    }
                }
            }
        }
        catch { }
        return CallNextHookEx(kbHook, nCode, wParam, lParam);
    }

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

// 消息来源：待办(活动+喝水) › 微信 › 钉钉 › 飞书 › QQ › 企业微信 › 格格传书
// 待办 / 传书读原生计数；微信旧版、钉钉、飞书读窗口标题未读数字 (3) / (12)；
// 微信 4.x 窗口标题恒为“微信”，后台抓图识别左侧导航“消息”图标红色角标；
// QQ 经典版读标题，QQ NT 读会话列表无障碍未读角标；企业微信 5.x 读左侧“消息”导航角标
// （PrintWindow 后台抓图 + 红色角标 OCR，只读未读数字，不接触聊天内容，不装钩子，读不到不显示）
static class IslandMsgs
{
    public class Src { public string Key; public int Count; public bool Hot; public string Label; public bool Newest; }

    public static readonly string[] Order = { "todo", "wechat", "ding", "feishu", "qq", "wecom", "chuanshu" };
    static readonly Dictionary<string, int> outside = new Dictionary<string, int>();
    static readonly Dictionary<string, bool> runningExt = new Dictionary<string, bool>();
    public static List<string> RunningOverrideForProbe; // 探针注入运行中的外部软件
    static readonly Dictionary<string, int> knownCounts = new Dictionary<string, int>();
    static readonly Dictionary<string, long> changeSeq = new Dictionary<string, long>();
    static long seqCounter;
    static string newestKey = "";
    public static string NewestKeyForProbe { get { return newestKey; } }
    static DateTime lastPoll = DateTime.MinValue;
    static readonly Regex UnreadRe = new Regex(@"[\(（\[]\s*(\d+)\s*[\)）\]]", RegexOptions.Compiled);
    static readonly Regex UnreadCnRe = new Regex(@"(\d+)\s*条?\s*(?:未读|新消息)", RegexOptions.Compiled);
    static readonly Regex UnreadLabelRe = new Regex(@"(?:未读|新消息)\s*[:：]?\s*(\d+)", RegexOptions.Compiled);
    static int wechatScanBusy, wechatScanGen;
    static bool wechatActive;
    static IntPtr wechatMainHwnd = IntPtr.Zero;
    static IntPtr wechatMainHint = IntPtr.Zero;
    static int qqScanBusy, qqScanGen;
    static bool qqUiaActive;
    static IntPtr qqMainHwnd = IntPtr.Zero;
    static int wecomScanBusy, wecomScanGen;
    static bool wecomActive;
    static IntPtr wecomMainHwnd = IntPtr.Zero;
    static IntPtr wecomMainHint = IntPtr.Zero;

    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    public static bool IsExternalSource(string key)
    {
        return key == "wechat" || key == "ding" || key == "feishu" || key == "qq" || key == "wecom";
    }

    // 用户是否勾选了该来源（配置持久化，不随内网模式改写）
    public static bool Configured(string key)
    {
        foreach (string x in (AppData.IslandMsgSources ?? "").Split(','))
            if (x.Trim() == key) return true;
        return false;
    }

    // 内网模式：微信 / 钉钉 / 飞书 / QQ / 企业微信 等外部消息来源受约束，不轮询、不显示
    public static bool BlockedByIntranet(string key)
    {
        return AppData.IntranetMode && IsExternalSource(key);
    }

    public static bool Enabled(string key)
    {
        return Configured(key) && !BlockedByIntranet(key);
    }

    // 切换网络模式时清空外部来源的旧未读与“最新消息”记录，避免内网模式仍显示残留角标
    public static void OnModeChanged()
    {
        wechatScanGen++;
        wechatActive = false;
        wechatMainHwnd = IntPtr.Zero;
        wechatMainHint = IntPtr.Zero;
        qqScanGen++;
        qqUiaActive = false;
        qqMainHwnd = IntPtr.Zero;
        wecomScanGen++;
        wecomActive = false;
        wecomMainHwnd = IntPtr.Zero;
        lock (outside)
        {
            outside.Clear();
            knownCounts.Clear();
            changeSeq.Clear();
            newestKey = "";
            foreach (string k in new string[] { "wechat", "ding", "feishu", "qq", "wecom" }) outside[k] = 0;
        }
        lock (runningExt) runningExt.Clear();
        lastPoll = DateTime.MinValue;
        if (Island.Form != null) Island.Form.RefreshMsgs();
    }

    public static void Toggle(string key)
    {
        if (BlockedByIntranet(key)) return;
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
        return ParseUnreadCore(title, false);
    }

    // QQ / 微信等窗口标题未读数：兼容 QQ 经典版 "QQ(3)"、括号/方括号、
    // QQ NT 可能的 "3条未读 / 3条新消息 / 未读 3" 等写法；只读标题，不接触聊天内容。
    static int ParseUnreadCore(string title, bool looseText)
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
            if (looseText)
            {
                foreach (Match m in UnreadCnRe.Matches(title))
                {
                    int n;
                    if (int.TryParse(m.Groups[1].Value, out n) && n > max) max = n;
                }
                foreach (Match m in UnreadLabelRe.Matches(title))
                {
                    int n;
                    if (int.TryParse(m.Groups[1].Value, out n) && n > max) max = n;
                }
            }
        }
        catch { }
        return max > 999 ? 999 : max;
    }

    public static int ParseUnreadForProbe(string title, bool loose)
    {
        return ParseUnreadCore(title, loose);
    }

    static string WindowTitleOf(IntPtr hWnd)
    {
        try
        {
            int len = GetWindowTextLength(hWnd);
            if (len <= 0 || len > 1024) return "";
            StringBuilder sb = new StringBuilder(len + 2);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }
        catch { return ""; }
    }

    // 收集进程的所有顶层窗口标题（含主窗口之外的隐藏窗口/独立会话窗口）。
    // 新版 QQ（NT）常把未读数放在非 MainWindowTitle 的窗口上，只看主窗口会漏报；
    // 同时收集 QQ 窗口句柄，供后台线程通过 UI Automation 读取会话列表未读角标。
    static Dictionary<int, List<string>> TopTitlesOf(Process[] procs, Dictionary<int, string> pidKey, List<IntPtr> wechatHandles, List<IntPtr> qqHandles, List<IntPtr> wecomHandles)
    {
        Dictionary<int, List<string>> res = new Dictionary<int, List<string>>();
        try
        {
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                string key;
                if (!pidKey.TryGetValue((int)pid, out key)) return true;
                if (wechatHandles != null && key == "wechat")
                {
                    lock (wechatHandles) { if (!wechatHandles.Contains(hWnd)) wechatHandles.Add(hWnd); }
                }
                if (qqHandles != null && key == "qq")
                {
                    lock (qqHandles) { if (!qqHandles.Contains(hWnd)) qqHandles.Add(hWnd); }
                }
                if (wecomHandles != null && key == "wecom")
                {
                    lock (wecomHandles) { if (!wecomHandles.Contains(hWnd)) wecomHandles.Add(hWnd); }
                }
                string t = WindowTitleOf(hWnd);
                if (t.Length == 0) return true;
                List<string> l;
                if (!res.TryGetValue((int)pid, out l)) { l = new List<string>(); res[(int)pid] = l; }
                if (!l.Contains(t)) l.Add(t);
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return res;
    }

    static bool IsProc(string proc, string key)
    {
        if (key == "wechat") return proc == "wechat" || proc == "weixin";
        if (key == "ding") return proc == "dingtalk";
        if (key == "feishu") return proc == "feishu" || proc == "lark";
        if (key == "qq") return proc == "qq" || proc == "tim";
        if (key == "wecom") return proc == "wxwork" || proc == "wecom";
        return false;
    }

    // 微信旧版（WeChat.exe）才从主窗口标题“微信(3)”读未读；
    // 微信 4.x（Weixin.exe）窗口标题恒为“微信”，统一由 StartWechatScan 识别左侧“消息”角标。
    // 独立“xxx的聊天记录(59)”（搜索聊天记录结果数）等窗口标题不是未读，不能解析。
    static int ParseWechatTitle(string proc, string title)
    {
        if (string.IsNullOrEmpty(title) || proc == "weixin") return 0;
        if (title.IndexOf("聊天记录", StringComparison.Ordinal) >= 0) return 0;
        return ParseUnreadCore(title, false);
    }

    // 低频轮询其他软件窗口标题未读数（5s 节流）
    public static void Poll(bool force)
    {
        if (AppData.IntranetMode)
        {
            lock (outside)
            {
                outside["wechat"] = 0; outside["ding"] = 0; outside["feishu"] = 0; outside["qq"] = 0; outside["wecom"] = 0;
            }
            lock (runningExt) runningExt.Clear();
            return;
        }
        DateTime now = DateTime.Now;
        if (!force && (now - lastPoll).TotalMilliseconds < 4500) return;
        lastPoll = now;
        Dictionary<string, int> found = new Dictionary<string, int>();
        found["wechat"] = 0; found["ding"] = 0; found["feishu"] = 0; found["qq"] = 0; found["wecom"] = 0;
        Dictionary<string, bool> foundRunning = new Dictionary<string, bool>();
        bool wechatRunning = false;
        bool qqRunning = false;
        bool wecomRunning = false;
        List<IntPtr> wechatHandles = new List<IntPtr>();
        List<IntPtr> qqHandles = new List<IntPtr>();
        List<IntPtr> wecomHandles = new List<IntPtr>();
        try
        {
            Process[] ps = Process.GetProcesses();
            Dictionary<int, string> pidKey = new Dictionary<int, string>();
            foreach (Process p in ps)
            {
                try
                {
                    string pn = (p.ProcessName ?? "").ToLowerInvariant();
                    string key = null;
                    foreach (string k in new string[] { "wechat", "ding", "feishu", "qq", "wecom" })
                        if (IsProc(pn, k)) { key = k; break; }
                    if (key == null) continue;
                    foundRunning[key] = true;
                    if (key == "wechat")
                    {
                        wechatRunning = true;
                        try { if (p.MainWindowHandle != IntPtr.Zero) wechatMainHint = p.MainWindowHandle; } catch { }
                    }
                    if (key == "qq") qqRunning = true;
                    if (key == "wecom")
                    {
                        wecomRunning = true;
                        try { if (p.MainWindowHandle != IntPtr.Zero) wecomMainHint = p.MainWindowHandle; } catch { }
                    }
                    pidKey[p.Id] = key;
                    string t = "";
                    try { t = p.MainWindowTitle ?? ""; } catch { }
                    int n = key == "wechat" ? ParseWechatTitle(pn, t) : ParseUnreadCore(t, key == "qq" || key == "wecom");
                    if (n > found[key]) found[key] = n;
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            // 主窗口标题读不到时，再扫一遍该进程的全部顶层窗口（QQ NT / TIM 多窗口场景）
            if (pidKey.Count > 0)
            {
                Dictionary<int, List<string>> extra = TopTitlesOf(ps, pidKey, wechatHandles, qqHandles, wecomHandles);
                foreach (KeyValuePair<int, List<string>> kv in extra)
                {
                    string key = pidKey[kv.Key];
                    // 微信 4.x / 企业微信只读主窗口左侧导航“消息”角标；
                    // 独立“xxx的聊天记录(59)”窗口标题里的数字是搜索结果/记录数，不是未读数，不能计入
                    if (key == "wechat" || key == "wecom") continue;
                    foreach (string t in kv.Value)
                    {
                        int n = ParseUnreadCore(t, key == "qq" || key == "wecom");
                        if (n > found[key]) found[key] = n;
                    }
                }
            }
        }
        catch { }
        if (!wechatRunning)
        {
            wechatActive = false;
            wechatMainHwnd = IntPtr.Zero;
            wechatMainHint = IntPtr.Zero;
        }
        if (!qqRunning)
        {
            qqUiaActive = false;
            qqMainHwnd = IntPtr.Zero;
        }
        if (!wecomRunning)
        {
            wecomActive = false;
            wecomMainHwnd = IntPtr.Zero;
            wecomMainHint = IntPtr.Zero;
        }
        lock (outside)
        {
            if (found["wechat"] > 0) outside["wechat"] = found["wechat"];
            else if (!wechatRunning || !wechatActive) outside["wechat"] = 0;
            outside["ding"] = found["ding"];
            outside["feishu"] = found["feishu"];
            if (found["qq"] > 0) outside["qq"] = found["qq"];
            else if (!qqRunning || !qqUiaActive) outside["qq"] = 0;
            if (found["wecom"] > 0) outside["wecom"] = found["wecom"];
            else if (!wecomRunning || !wecomActive) outside["wecom"] = 0;
        }
        lock (runningExt)
        {
            runningExt.Clear();
            foreach (KeyValuePair<string, bool> rkv in foundRunning) runningExt[rkv.Key] = rkv.Value;
        }
        // 微信 4.x 的窗口标题恒为“微信”，后台抓图识别左侧“消息”导航红底数字角标
        if (wechatRunning && wechatHandles.Count > 0 && found["wechat"] == 0 && Configured("wechat") && !BlockedByIntranet("wechat"))
            StartWechatScan(wechatHandles, wechatScanGen);
        // QQ NT 的窗口标题恒为 "QQ"，未读数只存在于会话列表无障碍角标里；后台线程扫描避免卡 UI
        if (qqRunning && qqHandles.Count > 0 && Configured("qq") && !BlockedByIntranet("qq"))
            StartQqUiaScan(qqHandles, qqScanGen);
        // 企业微信 5.x 的窗口标题不带未读数，后台抓图识别左侧“消息”导航红底数字角标
        if (wecomRunning && wecomHandles.Count > 0 && Configured("wecom") && !BlockedByIntranet("wecom"))
            StartWecomScan(wecomHandles, wecomScanGen);
    }

    static void StartWechatScan(List<IntPtr> handles, int gen)
    {
        if (System.Threading.Interlocked.CompareExchange(ref wechatScanBusy, 1, 0) != 0) return;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                IntPtr main = WecomBadge.PickMain(handles, wechatMainHint);
                if (main == IntPtr.Zero) main = wechatMainHwnd;
                if (main == IntPtr.Zero) return;
                if (wechatScanGen != gen || AppData.IntranetMode) return;
                int n = WecomBadge.ScanWeChat(main);
                if (wechatScanGen != gen || AppData.IntranetMode) return;
                if (n < 0) return;
                wechatMainHwnd = main;
                wechatActive = true;
                lock (outside) { outside["wechat"] = n > 99 ? 100 : n; }
            }
            catch { }
            finally { System.Threading.Interlocked.Exchange(ref wechatScanBusy, 0); }
        });
    }

    static void StartQqUiaScan(List<IntPtr> handles, int gen)
    {
        if (System.Threading.Interlocked.CompareExchange(ref qqScanBusy, 1, 0) != 0) return;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                int best = -1;
                IntPtr bestMain = IntPtr.Zero;
                bool foundList = false;
                List<IntPtr> ordered = new List<IntPtr>();
                IntPtr cached = qqMainHwnd;
                if (cached != IntPtr.Zero)
                {
                    lock (handles) { if (handles.Contains(cached)) ordered.Add(cached); }
                }
                lock (handles)
                {
                    foreach (IntPtr h in handles) if (!ordered.Contains(h)) ordered.Add(h);
                }
                foreach (IntPtr h in ordered)
                {
                    if (qqScanGen != gen || AppData.IntranetMode) return;
                    bool hasList;
                    int n = QqUia.Scan(h, out hasList);
                    if (n < 0) continue;
                    if (hasList)
                    {
                        if (!foundList || n > best) { best = n; bestMain = h; }
                        foundList = true;
                        if (h == cached) break;
                    }
                    else if (!foundList && n > best) best = n;
                }
                if (qqScanGen != gen || AppData.IntranetMode) return;
                if (foundList && best >= 0)
                {
                    qqMainHwnd = bestMain;
                    qqUiaActive = true;
                    lock (outside) { outside["qq"] = best; }
                }
            }
            catch { }
            finally { System.Threading.Interlocked.Exchange(ref qqScanBusy, 0); }
        });
    }

    static void StartWecomScan(List<IntPtr> handles, int gen)
    {
        if (System.Threading.Interlocked.CompareExchange(ref wecomScanBusy, 1, 0) != 0) return;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                IntPtr main = WecomBadge.PickMain(handles, wecomMainHint);
                if (main == IntPtr.Zero) main = wecomMainHwnd;
                if (main == IntPtr.Zero) return;
                if (wecomScanGen != gen || AppData.IntranetMode) return;
                int n = WecomBadge.Scan(main);
                if (wecomScanGen != gen || AppData.IntranetMode) return;
                if (n < 0) return;
                wecomMainHwnd = main;
                wecomActive = true;
                lock (outside) { outside["wecom"] = n > 99 ? 100 : n; }
            }
            catch { }
            finally { System.Threading.Interlocked.Exchange(ref wecomScanBusy, 0); }
        });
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
        if (TestOverride != null)
        {
            if (!AppData.IntranetMode) return TestOverride;
            List<Src> fl = new List<Src>();
            foreach (Src s in TestOverride) if (s != null && Enabled(s.Key)) fl.Add(s);
            return fl;
        }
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
                // 待办并入灵动岛后只统计喝水 + 活动提醒（不再混入日历待办）
                int due = 0;
                try
                {
                    if (AppData.EventsEnabled)
                    {
                        DateTime now = DateTime.Now;
                        if (AppData.RemindActivity && (ReminderEngine.ActiveKind == 1 || Math.Abs((ReminderEngine.NextActivity - now).TotalMinutes) <= 2.0)) due++;
                        if (AppData.RemindWater && (ReminderEngine.ActiveKind == 2 || Math.Abs((ReminderEngine.NextWater - now).TotalMinutes) <= 2.0)) due++;
                    }
                }
                catch { due = 0; }
                s.Count = due;
                s.Hot = due > 0;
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
        ApplyTracking(l);
        return l;
    }

    // 无未读时，列出探测到正在运行的外部消息软件和格格传书（受来源设置与内网模式约束）
    public static List<Src> RunningSources()
    {
        List<string> ov = RunningOverrideForProbe;
        if (ov == null) Poll(false);
        List<Src> l = new List<Src>();
        foreach (string k in Order)
        {
            if (k == "todo") continue;
            if (!Enabled(k)) continue;
            bool run = false;
            if (k == "chuanshu")
            {
                if (ov != null) run = ov.Contains(k);
                else { try { run = ChuanShu.IsRunning(); } catch { run = false; } }
            }
            else if (ov != null) run = ov.Contains(k);
            else lock (runningExt) { runningExt.TryGetValue(k, out run); }
            if (!run) continue;
            Src s = new Src();
            s.Key = k;
            s.Label = I18n.T("islandSrc_" + k);
            s.Count = 0;
            s.Hot = false;
            l.Add(s);
        }
        return l;
    }

    // 记录各来源未读数变化顺序：数量增加的来源成为「最新消息」，用于图标闪烁
    static void ApplyTracking(List<Src> l)
    {
        foreach (string k in Order)
        {
            bool present = false;
            foreach (Src s in l) if (s.Key == k) { present = true; break; }
            if (!present) knownCounts[k] = 0;
        }
        foreach (Src s in l)
        {
            int old; bool had = knownCounts.TryGetValue(s.Key, out old);
            if (!had || s.Count > old) changeSeq[s.Key] = ++seqCounter;
            knownCounts[s.Key] = s.Count;
        }
        long best = -1; newestKey = "";
        foreach (Src s in l)
        {
            long q;
            if (changeSeq.TryGetValue(s.Key, out q) && q > best) { best = q; newestKey = s.Key; }
        }
        foreach (Src s in l) s.Newest = (s.Key == newestKey);
    }

    public static void ResetTrackForProbe() { knownCounts.Clear(); changeSeq.Clear(); seqCounter = 0; newestKey = ""; }
    public static List<Src> TrackForProbe(Dictionary<string, int> counts)
    {
        List<Src> l = new List<Src>();
        foreach (string k in Order)
        {
            int v;
            if (counts != null && counts.TryGetValue(k, out v) && v > 0)
            {
                Src s = new Src(); s.Key = k; s.Count = v; s.Label = I18n.T("islandSrc_" + k);
                l.Add(s);
            }
        }
        ApplyTracking(l);
        return l;
    }

    public static Src NewestSrc(List<Src> l)
    {
        if (l == null || l.Count == 0) return null;
        foreach (Src s in l) if (s.Newest) return s;
        return l[0];
    }

    public static int TotalCount(List<Src> l)
    {
        int n = 0;
        if (l != null) foreach (Src s in l) if (s.Count > 0) n += s.Count;
        return n;
    }

    public static string CountText(int n) { return n > 99 ? "99+" : n.ToString(); }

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
            Dictionary<int, string> pidKey = new Dictionary<int, string>();
            IntPtr fallback = IntPtr.Zero;
            long bestArea = -1;
            foreach (Process p in ps)
            {
                try
                {
                    string pn = (p.ProcessName ?? "").ToLowerInvariant();
                    if (!IsProc(pn, key)) continue;
                    pidKey[p.Id] = key;
                    if (p.MainWindowHandle != IntPtr.Zero) { SetForegroundWindow(p.MainWindowHandle); return; }
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            // QQ NT 等进程的 MainWindowHandle 可能为 0：找该进程可见窗口里面积最大的一个提到最前
            if (pidKey.Count > 0)
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    if (!pidKey.ContainsKey((int)pid) || !IsWindowVisible(hWnd)) return true;
                    RECT r;
                    if (!GetWindowRect(hWnd, out r)) return true;
                    long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                    if (area > bestArea) { bestArea = area; fallback = hWnd; }
                    return true;
                }, IntPtr.Zero);
                if (fallback != IntPtr.Zero) SetForegroundWindow(fallback);
            }
        }
        catch { }
    }
}

// QQ NT（Electron）窗口标题恒为 "QQ"，未读数只体现在会话列表的角标：
// 无障碍树里每个未读会话有一个 "N条未读" 分组，子节点是界面实际显示的数字（如 "38"）。
// 只读取未读角标数字，不读取联系人与聊天内容。
static class QqUia
{
    static readonly Regex BadgeRe = new Regex(@"^(\d+)\+?\s*(?:条未读|条新消息|unread(?:\s+messages)?)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex NumRe = new Regex(@"^(\d+)\+?$", RegexOptions.Compiled);

    public static int Scan(IntPtr hwnd, out bool hasConversationList)
    {
        hasConversationList = false;
        try
        {
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            if (root == null) return -1;
            AutomationElementCollection all = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            int sum = 0;
            for (int i = 0; i < all.Count; i++)
            {
                AutomationElement e = all[i];
                string nm = "";
                try { nm = e.Current.Name ?? ""; } catch { continue; }
                if (nm.Length == 0) continue;
                if (nm == "会话列表" || nm == "Conversation list") { hasConversationList = true; continue; }
                if (nm.IndexOf("未读") < 0 && nm.IndexOf("新消息") < 0 && nm.IndexOf("unread", StringComparison.OrdinalIgnoreCase) < 0) continue;
                Match m = BadgeRe.Match(nm.Trim());
                if (!m.Success) continue;
                int labelN;
                if (!int.TryParse(m.Groups[1].Value, out labelN) || labelN <= 0) continue;
                int visibleN = VisibleBadgeNumber(e);
                int n = visibleN > 0 ? visibleN : labelN;
                if (n > 999) n = 999;
                sum += n;
                if (sum >= 999) { sum = 999; break; }
            }
            return sum;
        }
        catch { return -1; }
    }

    static int VisibleBadgeNumber(AutomationElement badge)
    {
        try
        {
            TreeWalker walker = TreeWalker.ControlViewWalker;
            AutomationElement ch = walker.GetFirstChild(badge);
            int guard = 0;
            while (ch != null && guard++ < 6)
            {
                string cn = "";
                try { cn = ch.Current.Name ?? ""; } catch { }
                Match cm = NumRe.Match(cn.Trim());
                if (cm.Success)
                {
                    int v;
                    if (int.TryParse(cm.Groups[1].Value, out v) && v > 0) return v;
                }
                ch = walker.GetNextSibling(ch);
            }
        }
        catch { }
        return 0;
    }
}


// 企业微信 5.x（DuiLib 自绘）：UIA 树为空，窗口标题也不带未读数。
// 左侧导航“消息”图标右上角红色数字角标即总未读数（与分组未读合计一致）。
// 微信 4.x（Qt 自绘）同理：会话列表不暴露未读角标，窗口标题恒为“微信”，
// 左侧导航“消息”图标右上角红色角标即全部会话的未读总数。
// 后台 PrintWindow 抓窗口左上区域 -> 红色连通域定位角标 -> 白色数字分割 + 微软雅黑粗体模板匹配。
// 只识别角标数字，不读取会话列表和聊天内容；抓图失败/登录页/无角标返回 0，下次轮询继续。
static class WecomBadge
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct WINDOWPLACEMENT
    {
        public int length, flags, showCmd;
        public POINT ptMinPosition, ptMaxPosition;
        public RECT rcNormalPosition;
    }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT wp);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);

    const int GW = 12, GH = 16;
    static double[][] tpl;
    static readonly object tplLock = new object();

    public static int ParseUnreadTitleForProbe(string title) { return IslandMsgs.ParseUnreadForProbe(title, true); }

    public static IntPtr PickMain(List<IntPtr> handles, IntPtr hint)
    {
        try
        {
            if (hint != IntPtr.Zero && IsWindow(hint))
            {
                lock (handles) { if (handles.Contains(hint)) return hint; }
            }
        }
        catch { }
        IntPtr bestVis = IntPtr.Zero, bestAny = IntPtr.Zero;
        long bestVisArea = 0, bestAnyArea = 0;
        try
        {
            lock (handles)
            {
                foreach (IntPtr h in handles)
                {
                    if (h == IntPtr.Zero || !IsWindow(h)) continue;
                    StringBuilder cn = new StringBuilder(128);
                    try { GetClassName(h, cn, cn.Capacity); } catch { }
                    string cls = cn.ToString();
                    if (cls.IndexOf("Shadow", StringComparison.OrdinalIgnoreCase) >= 0
                        || cls.IndexOf("ToolTip", StringComparison.OrdinalIgnoreCase) >= 0
                        || cls.IndexOf("IME", StringComparison.OrdinalIgnoreCase) >= 0
                        || cls.IndexOf("Notify", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    int w, hgt;
                    if (!WindowSize(h, out w, out hgt)) continue;
                    if (w < 240 || hgt < 240) continue;
                    long area = (long)w * hgt;
                    bool vis = IsWindowVisible(h);
                    if (vis && area > bestVisArea) { bestVisArea = area; bestVis = h; }
                    if (area > bestAnyArea) { bestAnyArea = area; bestAny = h; }
                }
            }
        }
        catch { }
        // 优先取可见窗口：企业微信常驻多个进程，同 class 的隐藏窗口可能是旧占位图，不选
        return bestVis != IntPtr.Zero ? bestVis : bestAny;
    }

    static bool WindowSize(IntPtr h, out int w, out int hgt)
    {
        w = 0; hgt = 0;
        try
        {
            RECT r;
            if (!GetWindowRect(h, out r)) return false;
            w = r.Right - r.Left; hgt = r.Bottom - r.Top;
            if (IsIconic(h))
            {
                WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
                wp.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                if (GetWindowPlacement(h, ref wp))
                {
                    w = wp.rcNormalPosition.Right - wp.rcNormalPosition.Left;
                    hgt = wp.rcNormalPosition.Bottom - wp.rcNormalPosition.Top;
                }
            }
            return w > 0 && hgt > 0;
        }
        catch { return false; }
    }

    public static int Scan(IntPtr hwnd) { return ScanWindow(hwnd, false); }

    public static int ScanWeChat(IntPtr hwnd) { return ScanWindow(hwnd, true); }

    static int ScanWindow(IntPtr hwnd, bool wechat)
    {
        try
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return -1;
            int w, hgt;
            if (!WindowSize(hwnd, out w, out hgt)) return -1;
            if (w < 120 || hgt < 100) return -1;
            float scale = 1f;
            try
            {
                uint dpi = GetDpiForWindow(hwnd);
                if (dpi >= 72 && dpi <= 480) scale = dpi / 96f;
            }
            catch { }
            using (Bitmap bmp = new Bitmap(w, hgt, PixelFormat.Format32bppArgb))
            {
                Capture(hwnd, bmp, 2);
                if (!HasContent(bmp))
                {
                    Capture(hwnd, bmp, 0);
                    if (!HasContent(bmp)) return -1;
                }
                return ScanBitmapCore(bmp, scale, wechat);
            }
        }
        catch { return -1; }
    }

    static void Capture(IntPtr hwnd, Bitmap bmp, uint flags)
    {
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Black);
            IntPtr hdc = g.GetHdc();
            try { PrintWindow(hwnd, hdc, flags); }
            finally { g.ReleaseHdc(hdc); }
        }
    }

    static bool HasContent(Bitmap bmp)
    {
        try
        {
            int hits = 0;
            int stepX = Math.Max(8, bmp.Width / 24), stepY = Math.Max(8, bmp.Height / 18);
            for (int y = 2; y < bmp.Height; y += stepY)
                for (int x = 2; x < bmp.Width; x += stepX)
                {
                    Color c = bmp.GetPixel(x, y);
                    if (c.R + c.G + c.B > 36 || c.A > 24)
                    {
                        if (++hits >= 4) return true;
                    }
                }
            return false;
        }
        catch { return false; }
    }

    // 供探针直接对截图/合成图做识别：返回 -1 无效，0 无未读，>0 未读数（>99 归为 100 显示 99+）
    public static int ScanBitmap(Bitmap src, float scale) { return ScanBitmapCore(src, scale, false); }

    public static int ScanBitmapWeChat(Bitmap src, float scale) { return ScanBitmapCore(src, scale, true); }

    static int ScanBitmapCore(Bitmap src, float scale, bool wechat)
    {
        if (src == null || scale <= 0.2f) return -1;
        Bitmap bmp = src;
        Bitmap copy = null;
        try
        {
            if (src.PixelFormat != PixelFormat.Format32bppArgb)
            {
                copy = src.Clone(new Rectangle(0, 0, src.Width, src.Height), PixelFormat.Format32bppArgb);
                bmp = copy;
            }
            int fw = bmp.Width, fh = bmp.Height;
            if (fw < 100 || fh < 80) return -1;
            int cw = Math.Min(fw, (int)Math.Ceiling(180f * scale) + 4);
            int ch = Math.Min(fh, (int)Math.Ceiling(132f * scale) + 4);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, cw, ch), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] buf = new byte[bd.Stride * ch];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            int stride = bd.Stride;
            bmp.UnlockBits(bd);
            // 企业微信“消息”在 y≈75–83；微信 4.x 左侧“消息”在 y≈104，且避开右侧会话列表的会话角标（x≈115+）
            float minY = wechat ? 50f : 45f;
            float maxY = wechat ? 130f : 98f;
            float maxX = wechat ? 110f : 176f;
            return RecognizeRegion(buf, stride, cw, ch, scale, minY, maxY, maxX);
        }
        catch { return -1; }
        finally { if (copy != null) try { copy.Dispose(); } catch { } }
    }

    static int RecognizeRegion(byte[] buf, int stride, int cw, int ch, float scale, float minY, float maxY, float maxX)
    {
        bool[] red = new bool[cw * ch];
        for (int y = 0; y < ch; y++)
        {
            int row = y * stride;
            for (int x = 0; x < cw; x++)
            {
                int i = row + x * 4;
                int b = buf[i], g = buf[i + 1], r = buf[i + 2];
                if (r >= 190 && g <= 130 && b <= 135 && r - g >= 70 && r - b >= 60)
                    red[y * cw + x] = true;
            }
        }
        bool[] seen = new bool[cw * ch];
        int[] q = new int[cw * ch];
        List<int[]> cands = new List<int[]>(); // minx,miny,maxx,maxy,count
        for (int sy = 0; sy < ch; sy++)
        {
            for (int sx = 0; sx < cw; sx++)
            {
                int si = sy * cw + sx;
                if (!red[si] || seen[si]) continue;
                int head = 0, tail = 0;
                q[tail++] = si; seen[si] = true;
                int minx = sx, maxx = sx, miny = sy, maxy = sy, count = 0;
                while (head < tail)
                {
                    int cur = q[head++];
                    int x = cur % cw, y = cur / cw;
                    count++;
                    if (x < minx) minx = x; if (x > maxx) maxx = x;
                    if (y < miny) miny = y; if (y > maxy) maxy = y;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= cw || ny >= ch) continue;
                            int ni = ny * cw + nx;
                            if (red[ni] && !seen[ni]) { seen[ni] = true; q[tail++] = ni; }
                        }
                }
                int bw = maxx - minx + 1, bh = maxy - miny + 1;
                float cx = (minx + maxx) * 0.5f, cy = (miny + maxy) * 0.5f;
                // 只取左侧导航区域内的角标：企业微信“消息”在 y≈75–83（随缩放/折叠略有变化），
                // 微信 4.x 在 y≈104；同时避开更下方的“邮件”角标、朋友圈红点、顶部头像角标以及会话列表角标
                if (cy < minY * scale || cy > maxY * scale) continue;
                if (cx > maxX * scale) continue;
                if (bw < 4 || bh < 4) continue;
                if (bw > 46f * scale || bh > 27f * scale) continue;
                if (bw < bh * 0.70f || bw > bh * 3.2f) continue;
                if (count < Math.Max(6, (int)(5f * scale * scale))) continue;
                if ((float)count / (float)(bw * bh) < 0.33f) continue;
                cands.Add(new int[] { minx, miny, maxx, maxy, count });
            }
        }
        // 去掉落在其它角标内部的红色空洞（例如数字 9 / 8 / 0 的封闭内孔）
        int bestMinX = -1, bestMinY = -1, bestMaxX = -1, bestMaxY = -1;
        float bestKeyY = float.MaxValue, bestKeyX = float.MaxValue;
        for (int i = 0; i < cands.Count; i++)
        {
            int[] ci = cands[i];
            bool hole = false;
            for (int j = 0; j < cands.Count; j++)
            {
                if (i == j) continue;
                int[] cj = cands[j];
                if (cj[4] <= ci[4]) continue;
                if (ci[0] >= cj[0] && ci[1] >= cj[1] && ci[2] <= cj[2] && ci[3] <= cj[3]) { hole = true; break; }
            }
            if (hole) continue;
            float cy = (ci[1] + ci[3]) * 0.5f, cx = (ci[0] + ci[2]) * 0.5f;
            if (cy < bestKeyY - 2f || (Math.Abs(cy - bestKeyY) <= 2f && cx < bestKeyX))
            {
                bestKeyY = cy; bestKeyX = cx;
                bestMinX = ci[0]; bestMinY = ci[1]; bestMaxX = ci[2]; bestMaxY = ci[3];
            }
        }
        if (bestMinX < 0) return 0;
        int blobW = bestMaxX - bestMinX + 1, blobH = bestMaxY - bestMinY + 1;
        List<int[]> comps = WhiteDigitBoxes(buf, stride, cw, ch, bestMinX, bestMinY, blobW, blobH, scale);
        if (comps.Count == 0) return 1; // 纯红点
        EnsureTemplates();
        int value = 0;
        bool plus = false;
        int digits = 0;
        foreach (int[] box in comps)
        {
            double[] v = ComponentVector(buf, stride, cw, ch, bestMinX + box[0], bestMinY + box[1], box[2], box[3], blobW, blobH);
            if (v == null) continue;
            int best = -1; double bestScore = -2;
            for (int d = 0; d < tpl.Length; d++)
            {
                double sc = 0;
                double[] tv = tpl[d];
                for (int i = 0; i < v.Length; i++) sc += v[i] * tv[i];
                if (sc > bestScore) { bestScore = sc; best = d; }
            }
            if (bestScore < 0.22) continue;
            if (best == 10) { plus = true; continue; }
            value = value * 10 + best;
            digits++;
            if (value > 999) value = 999;
        }
        if (digits == 0) return 1;
        if (plus) return 100;
        if (value <= 0) return 1;
        return value > 99 ? 100 : value;
    }

    static bool IsWhite(byte[] buf, int stride, int cw, int ch, int x, int y)
    {
        if (x < 0 || y < 0 || x >= cw || y >= ch) return false;
        int i = y * stride + x * 4;
        int b = buf[i], g = buf[i + 1], r = buf[i + 2];
        return g > 145 && b > 135 && r > 185 && (r - g) < 62 && (r - b) < 72 && (r + g + b) > 535;
    }

    static List<int[]> WhiteDigitBoxes(byte[] buf, int stride, int cw, int ch, int ox, int oy, int bw, int bh, float scale)
    {
        List<int[]> boxes = new List<int[]>();
        bool[] wm = new bool[bw * bh];
        // 排除角标外圈 1–2px 抗锯齿粉边（红底与浅色界面混合后容易被误判为白字）
        int margin = Math.Max(1, (int)Math.Round(1.5f * scale));
        for (int y = margin; y < bh - margin; y++)
            for (int x = margin; x < bw - margin; x++)
                if (IsWhite(buf, stride, cw, ch, ox + x, oy + y)) wm[y * bw + x] = true;
        bool[] seen = new bool[bw * bh];
        int[] q = new int[bw * bh];
        int minArea = Math.Max(2, (int)(1.2f * scale * scale));
        for (int sy = 0; sy < bh; sy++)
        {
            for (int sx = 0; sx < bw; sx++)
            {
                int si = sy * bw + sx;
                if (!wm[si] || seen[si]) continue;
                int head = 0, tail = 0;
                q[tail++] = si; seen[si] = true;
                int minx = sx, maxx = sx, miny = sy, maxy = sy, count = 0;
                while (head < tail)
                {
                    int cur = q[head++];
                    int x = cur % bw, y = cur / bw;
                    count++;
                    if (x < minx) minx = x; if (x > maxx) maxx = x;
                    if (y < miny) miny = y; if (y > maxy) maxy = y;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= bw || ny >= bh) continue;
                            int ni = ny * bw + nx;
                            if (wm[ni] && !seen[ni]) { seen[ni] = true; q[tail++] = ni; }
                        }
                }
                if (count < minArea) continue;
                int w = maxx - minx + 1, h = maxy - miny + 1;
                if (h < bh * 0.17f || h > bh * 0.95f) continue;
                if (w < 1) continue;
                if (minx == 0 || maxx == bw - 1) continue;
                // 两个数字粘连时按列投影在中间低谷处拆开
                if (w > h * 1.05f)
                {
                    int split = FindSplitColumn(wm, bw, bh, minx, maxx, miny, maxy);
                    if (split > minx && split < maxx)
                    {
                        AddSubBox(wm, bw, bh, minx, miny, split, maxy, boxes, minArea, bh);
                        AddSubBox(wm, bw, bh, split + 1, miny, maxx, maxy, boxes, minArea, bh);
                        continue;
                    }
                }
                boxes.Add(new int[] { minx, miny, w, h });
            }
        }
        boxes.Sort(delegate(int[] a, int[] b) { return a[0].CompareTo(b[0]); });
        return boxes;
    }

    static int FindSplitColumn(bool[] wm, int bw, int bh, int x0, int x1, int y0, int y1)
    {
        int w = x1 - x0 + 1;
        if (w < 4) return -1;
        int bestX = -1, bestCnt = int.MaxValue;
        int from = x0 + Math.Max(1, w / 4), to = x1 - Math.Max(1, w / 4);
        for (int x = from; x <= to; x++)
        {
            int cnt = 0;
            for (int y = y0; y <= y1; y++) if (wm[y * bw + x]) cnt++;
            if (cnt < bestCnt) { bestCnt = cnt; bestX = x; }
        }
        if (bestX < 0) return -1;
        if (bestCnt <= Math.Max(1, (int)((y1 - y0 + 1) * 0.42f))) return bestX;
        return -1;
    }

    static void AddSubBox(bool[] wm, int bw, int bh, int x0, int y0, int x1, int y1, List<int[]> boxes, int minArea, int blobH)
    {
        if (x1 < x0) return;
        int minx = x1 + 1, maxx = x0 - 1, miny = y1 + 1, maxy = y0 - 1, count = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                if (wm[y * bw + x])
                {
                    count++;
                    if (x < minx) minx = x; if (x > maxx) maxx = x;
                    if (y < miny) miny = y; if (y > maxy) maxy = y;
                }
        if (count < minArea || minx > maxx) return;
        int h = maxy - miny + 1;
        if (h < blobH * 0.17f || h > blobH * 0.95f) return;
        boxes.Add(new int[] { minx, miny, maxx - minx + 1, h });
    }

    static double[] ComponentVector(byte[] buf, int stride, int cw, int ch, int x0, int y0, int bw, int bh, int blobW, int blobH)
    {
        if (bw < 1 || bh < 1 || x0 < 0 || y0 < 0 || x0 + bw > cw || y0 + bh > ch) return null;
        double[] crop = new double[bw * bh];
        double min = 255, max = 0;
        for (int y = 0; y < bh; y++)
        {
            for (int x = 0; x < bw; x++)
            {
                int i = (y0 + y) * stride + (x0 + x) * 4;
                double gray = (buf[i + 2] * 299 + buf[i + 1] * 587 + buf[i] * 114) / 1000.0;
                crop[y * bw + x] = gray;
                if (gray < min) min = gray;
                if (gray > max) max = gray;
            }
        }
        double range = Math.Max(1.0, max - min);
        for (int i = 0; i < crop.Length; i++) crop[i] = (crop[i] - min) / range;
        double[] v = Resample(crop, bw, bh);
        return Normalize(v);
    }

    static double[] Resample(double[] crop, int sw, int sh)
    {
        double[] v = new double[GW * GH];
        for (int gy = 0; gy < GH; gy++)
        {
            double sy = ((gy + 0.5) / GH) * sh - 0.5;
            if (sy < 0) sy = 0;
            if (sy > sh - 1) sy = sh - 1;
            int y0 = (int)Math.Floor(sy);
            int y1 = Math.Min(sh - 1, y0 + 1);
            double ty = sy - y0;
            for (int gx = 0; gx < GW; gx++)
            {
                double sx = ((gx + 0.5) / GW) * sw - 0.5;
                if (sx < 0) sx = 0;
                if (sx > sw - 1) sx = sw - 1;
                int x0 = (int)Math.Floor(sx);
                int x1 = Math.Min(sw - 1, x0 + 1);
                double tx = sx - x0;
                double a = crop[y0 * sw + x0] * (1 - tx) + crop[y0 * sw + x1] * tx;
                double b = crop[y1 * sw + x0] * (1 - tx) + crop[y1 * sw + x1] * tx;
                v[gy * GW + gx] = a * (1 - ty) + b * ty;
            }
        }
        return v;
    }

    static double[] Normalize(double[] v)
    {
        double mean = 0;
        for (int i = 0; i < v.Length; i++) mean += v[i];
        mean /= v.Length;
        double norm = 0;
        for (int i = 0; i < v.Length; i++) { v[i] -= mean; norm += v[i] * v[i]; }
        norm = Math.Sqrt(norm);
        if (norm < 1e-6) return null;
        for (int i = 0; i < v.Length; i++) v[i] /= norm;
        return v;
    }

    static void EnsureTemplates()
    {
        if (tpl != null) return;
        lock (tplLock)
        {
            if (tpl != null) return;
            double[][] t = new double[11][];
            FontFamily ff = null;
            foreach (string fn in new string[] { "Microsoft YaHei", "Arial" })
            {
                try { ff = new FontFamily(fn); break; } catch { }
            }
            if (ff == null) ff = FontFamily.GenericSansSerif;
            using (Font f = new Font(ff, 72f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                for (int d = 0; d < 11; d++)
                {
                    string ch = d == 10 ? "+" : d.ToString();
                    using (Bitmap b = new Bitmap(128, 128, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(b))
                        {
                            g.Clear(Color.Black);
                            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                            g.DrawString(ch, f, Brushes.White, 16, 12, StringFormat.GenericTypographic);
                        }
                        int minx = 128, maxx = -1, miny = 128, maxy = -1;
                        for (int y = 0; y < 128; y++)
                            for (int x = 0; x < 128; x++)
                            {
                                Color c = b.GetPixel(x, y);
                                if (c.R > 120)
                                {
                                    if (x < minx) minx = x; if (x > maxx) maxx = x;
                                    if (y < miny) miny = y; if (y > maxy) maxy = y;
                                }
                            }
                        if (maxx < minx || maxy < miny) { t[d] = new double[GW * GH]; continue; }
                        int bw = maxx - minx + 1, bh = maxy - miny + 1;
                        double[] crop = new double[bw * bh];
                        for (int y = 0; y < bh; y++)
                            for (int x = 0; x < bw; x++)
                            {
                                Color c = b.GetPixel(minx + x, miny + y);
                                crop[y * bw + x] = (c.R * 299 + c.G * 587 + c.B * 114) / 255000.0;
                            }
                        double[] v = Resample(crop, bw, bh);
                        t[d] = Normalize(v);
                        if (t[d] == null) t[d] = new double[GW * GH];
                    }
                }
            }
            tpl = t;
        }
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

    // 灵动岛文件拖出：真实文件/文件夹可拖到微信、钉钉等接受 CF_HDROP 的外部程序；
    // 快捷方式不是可发送文件，不参与拖出（拖它仍按原逻辑拖动灵动岛）。
    public static bool CanDragOutFile(string path, bool isDir)
    {
        try
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (isDir) return Directory.Exists(path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".lnk" || ext == ".url" || ext == ".appref-ms") return false;
            return File.Exists(path);
        }
        catch { return false; }
    }

    public static DataObject BuildFileDragData(string path)
    {
        return BuildFileDragData(new string[] { path });
    }

    public static DataObject BuildFileDragData(IList<string> paths)
    {
        List<string> ok = new List<string>();
        if (paths != null)
        {
            foreach (string p in paths)
            {
                if (string.IsNullOrEmpty(p)) continue;
                bool dup = false;
                foreach (string x in ok) if (string.Equals(x, p, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                if (!dup) ok.Add(p);
            }
        }
        DataObject d = new DataObject();
        d.SetData(DataFormats.FileDrop, ok.ToArray());
        return d;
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

    static readonly string[] ExtImage = { "jpg", "jpeg", "png", "gif", "bmp", "webp", "svg", "ico", "tif", "tiff" };
    static readonly string[] ExtDoc = { "doc", "docx", "xls", "xlsx", "ppt", "pptx", "pdf", "txt", "rtf", "md", "csv", "wps", "et", "dps" };
    static readonly string[] ExtVideo = { "mp4", "avi", "mkv", "mov", "wmv", "flv", "webm", "mpeg", "mpg", "m4v" };
    static readonly string[] ExtAudio = { "mp3", "wav", "flac", "aac", "ogg", "wma", "m4a", "ape" };
    static readonly string[] ExtArchive = { "zip", "rar", "7z", "tar", "gz", "bz2", "iso", "cab" };
    static readonly string[] ExtProgram = { "exe", "msi", "dll", "bat", "cmd", "com" };

    // 文档标签文件类型筛选分类（与格格搜索同一套扩展名规则；程序类由独立程序页签管理，
    // 不提供单独筛选按钮，exe 等仍归 program 且仅在「全部」中显示；未知类型归 file，仅在「全部」中显示）
    public static string CategoryOf(string path, bool isDir)
    {
        if (isDir) return "folder";
        string e = (Path.GetExtension(path ?? "") ?? "").TrimStart('.').ToLowerInvariant();
        if (Array.IndexOf(ExtImage, e) >= 0) return "image";
        if (Array.IndexOf(ExtDoc, e) >= 0) return "doc";
        if (Array.IndexOf(ExtVideo, e) >= 0) return "video";
        if (Array.IndexOf(ExtAudio, e) >= 0) return "audio";
        if (Array.IndexOf(ExtArchive, e) >= 0) return "archive";
        if (Array.IndexOf(ExtProgram, e) >= 0) return "program";
        return "file";
    }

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
                HashSet<string> managed = AppData.LoadHiddenPaths();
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
                    if (nm.StartsWith("~$")) continue;
                    // 文档标签只收文件和文件夹，快捷方式（程序入口）不显示
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".lnk" || ext == ".url" || ext == ".appref-ms") continue;
                    // 启动/刷新收纳时被我们隐藏的文件仍要在文档标签显示；用户自己的隐藏/系统文件不混入
                    if (HiddenPath(f) && !managed.Contains(f.TrimEnd('\\', '/'))) continue;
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

    static bool IsDeskTitle(string s)
    {
        s = (s ?? "").Trim();
        return s.Length > 0 && string.Equals(s, I18n.T("islandTagDesk"), StringComparison.OrdinalIgnoreCase);
    }

    // 自定义标签不能与固定「文档」同名：重名时自动顺延编号（文档2、文档3…）
    static string FreeTagLabel(string label)
    {
        if (!IsDeskTitle(label)) return label;
        for (int n = 2; n < 1000; n++)
        {
            string s = label + n;
            bool taken = false;
            foreach (GridCfg g in AppData.Grids)
            {
                if (!g.Enabled || IsResident(g)) continue;
                if (string.Equals(TagTitle(g), s, StringComparison.OrdinalIgnoreCase)) { taken = true; break; }
            }
            if (!taken) return s;
        }
        return label;
    }

    public static GridCfg NewTag(string label)
    {
        label = SafeLabel(label);
        if (label.Length == 0) label = I18n.T("islandTagNew");
        label = FreeTagLabel(label);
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
        if (g == null || IsResident(g)) return;
        string s = SafeLabel(label);
        if (s.Length == 0 || s == (g.Label ?? "")) return;
        if (IsDeskTitle(s)) return;   // 「文档」是固定标签，自定义标签不可占用同名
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

    // 退回桌面（程序 / 文件夹 / 文件统一走这里，绝不物理删除）
    static string MoveFileTo(string f, string dir)
    {
        try
        {
            string dst = UniquePath(dir, Path.GetFileName(f));
            File.Move(f, dst);
            AppData.UnhideMovedToDesktop(dst);
            return dst;
        }
        catch { return null; }
    }

    static string MoveDirTo(string d, string dir)
    {
        try
        {
            string nm = Path.GetFileName(d);
            try { FileAttributes a = File.GetAttributes(d); if ((a & FileAttributes.Hidden) != 0) File.SetAttributes(d, a & ~FileAttributes.Hidden); } catch { }
            string dst = UniquePath(dir, nm);
            Directory.Move(d, dst);
            AppData.UnhideMovedToDesktop(dst);
            return dst;
        }
        catch { return null; }
    }

    // 删除标签：把里面文件/文件夹移回桌面，再移除配置
    // 固定「文档」标签是虚拟 desk 标签，不在此集合中；旧版常驻方格（文件夹/桌面文件）也不允许删除
    public static bool DeleteTag(GridCfg g)
    {
        if (g == null || IsResident(g)) return false;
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

    // 从标签移除一条：移回桌面，并同步删掉 order.txt 记录（否则重启会被 CollectOnStart 重新收回）
    public static void RemoveItem(GridCfg g, string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        RemoveItems(g, new string[] { path });
    }

    // 批量移除：移回桌面并一次性清理 order.txt；返回实际移回桌面的数量
    public static int RemoveItems(GridCfg g, string[] paths)
    {
        if (g == null || paths == null || paths.Length == 0) return 0;
        int moved = 0;
        List<string> removedNames = new List<string>();
        foreach (string path in paths)
        {
            if (string.IsNullOrEmpty(path)) continue;
            string removedName = Path.GetFileName(path);
            if (string.IsNullOrEmpty(removedName)) continue;
            bool dup = false;
            foreach (string x in removedNames) if (string.Equals(x, removedName, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
            if (dup) continue;
            string dst = null;
            bool missing = !File.Exists(path) && !Directory.Exists(path);
            try
            {
                if (File.Exists(path)) dst = MoveFileTo(path, AppData.Desktop);
                else if (Directory.Exists(path)) dst = MoveDirTo(path, AppData.Desktop);
            }
            catch { }
            // 退回失败（如文件被占用）时保留 order.txt 与条目，不把失败当成功
            if (!missing && dst == null) continue;
            removedNames.Add(removedName);
            if (dst != null) moved++;
        }
        if (removedNames.Count == 0) return 0;
        try
        {
            string dir = AppData.GridDir(g);
            string of = Path.Combine(dir, "order.txt");
            if (File.Exists(of))
            {
                List<string> keep = new List<string>();
                foreach (string raw in File.ReadAllLines(of, Encoding.UTF8))
                {
                    string s = raw.Trim();
                    if (s.Length == 0) continue;
                    bool hit = false;
                    foreach (string removedName in removedNames)
                    {
                        if (string.Equals(s, removedName, StringComparison.OrdinalIgnoreCase)) { hit = true; break; }
                        if (Path.GetExtension(s).Length == 0
                            && string.Equals(s, Path.GetFileNameWithoutExtension(removedName), StringComparison.OrdinalIgnoreCase)) { hit = true; break; }
                    }
                    if (!hit) keep.Add(s);
                }
                File.WriteAllLines(of, keep.ToArray(), Encoding.UTF8);
            }
        }
        catch { }
        try { AppData.NotifyDesktopChanged(); } catch { }
        return moved;
    }

    // 标签添加程序/快捷方式：桌面上的移入标签目录（避免桌面残留重复快捷方式），其它位置复制进来；
    // 文件名写入 order.txt，保证退出释放后下次启动还能按名单重新收回本标签。
    public static int AddPrograms(GridCfg g, string[] files)
    {
        if (g == null || files == null || files.Length == 0) return 0;
        int added = 0;
        try
        {
            string dir = AppData.GridDir(g);
            Directory.CreateDirectory(dir);
            string of = Path.Combine(dir, "order.txt");
            List<string> order = new List<string>();
            if (File.Exists(of))
            {
                try
                {
                    foreach (string raw in File.ReadAllLines(of, Encoding.UTF8))
                    {
                        string s = raw.Trim();
                        if (s.Length > 0) order.Add(s);
                    }
                }
                catch { }
            }
            // 没有历史顺序名单时，把标签目录里已有成员按显示顺序落盘，再追加新程序
            if (order.Count == 0)
            {
                List<string> existing = new List<string>();
                try
                {
                    foreach (string f in Directory.GetFiles(dir))
                    {
                        string nm = Path.GetFileName(f);
                        if (nm.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        if (nm.Equals("order.txt", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!string.IsNullOrEmpty(g.BgImage) && nm.Equals(g.BgImage, StringComparison.OrdinalIgnoreCase)) continue;
                        existing.Add(nm);
                    }
                    foreach (string d in Directory.GetDirectories(dir)) existing.Add(Path.GetFileName(d));
                    existing.Sort(CompareName);
                    order.AddRange(existing);
                }
                catch { }
            }
            string deskFull = "";
            try { deskFull = Path.GetFullPath(AppData.Desktop).TrimEnd('\\', '/'); } catch { }
            bool movedFromDesktop = false;
            foreach (string raw in files)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string src = raw;
                try { src = Path.GetFullPath(src); } catch { continue; }
                if (!File.Exists(src)) continue;
                string srcDir = "";
                try { srcDir = Path.GetDirectoryName(src).TrimEnd('\\', '/'); } catch { }
                string srcName = Path.GetFileName(src);
                bool alreadyInTag = string.Equals(srcDir, Path.GetFullPath(dir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
                if (alreadyInTag)
                {
                    bool seen = false;
                    foreach (string x in order) if (string.Equals(x, srcName, StringComparison.OrdinalIgnoreCase)) { seen = true; break; }
                    if (!seen) order.Add(srcName);
                    continue;
                }
                try
                {
                    string dst = UniquePath(dir, srcName);
                    bool srcOnDesktop = deskFull.Length > 0 && string.Equals(srcDir, deskFull, StringComparison.OrdinalIgnoreCase);
                    if (srcOnDesktop)
                    {
                        File.Move(src, dst);
                        movedFromDesktop = true;
                    }
                    else File.Copy(src, dst, false);
                    try
                    {
                        FileAttributes a = File.GetAttributes(dst);
                        if ((a & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                            File.SetAttributes(dst, a & ~(FileAttributes.Hidden | FileAttributes.System));
                    }
                    catch { }
                    string dstName = Path.GetFileName(dst);
                    bool dup = false;
                    foreach (string x in order) if (string.Equals(x, dstName, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    if (!dup) order.Add(dstName);
                    added++;
                }
                catch { }
            }
            if (added > 0 || File.Exists(of))
            {
                try { File.WriteAllLines(of, order.ToArray(), Encoding.UTF8); } catch { }
            }
            if (movedFromDesktop) { try { AppData.NotifyDesktopChanged(); } catch { } }
        }
        catch { }
        return added;
    }

    public static Action<string> OpenHookForProbe;

    public static void Open(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (OpenHookForProbe != null) { try { OpenHookForProbe(path); } catch { } return; }
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { try { AppData.Log("打开失败：" + path + " " + ex.Message); } catch { } }
    }

    public static void Locate(string path)
    {
        AppData.ShowInExplorer(path);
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
    // 覆盖所有已配置标签（包括旧配置遗留的常驻「文件夹」「桌面文件」），退出后桌面程序/文件夹/文档都恢复显示
    public static void ReleaseOnExit()
    {
        HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GridCfg g in AppData.Grids)
        {
            try
            {
                string dir = AppData.GridDir(g);
                if (!Directory.Exists(dir)) continue;
                string fullDir = Path.GetFullPath(dir);
                if (!done.Add(fullDir)) continue;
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
        try { AppData.NotifyDesktopChanged(); } catch { }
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
    const int ExpW = 720, ExpH = 210, ExpHCompact = 136, ExpHWeather = 210;
    const int RailW = 64, RailBarW = 11, RailBarX = 0, RailDockX = 19, RailSlotW = 38;
    const int RailTileSz = 22, RailGlyphSz = 18, RailInsetY = 12;
    const int RailViewSlots = 4;
    const int Cols = 10, IconSz = 44, ItemH = 68, RowGap = 10;
    const int TagIconSz = 28, TagIconGap = 13;
    const int DeskTypeSz = 22, DeskTypeGap = 3, DeskSearchSz = 24, DeskToolGap = 6;
    static readonly string[] DeskTypeKeys = { "all", "folder", "doc", "image", "video", "audio", "archive" };

    // 状态
    bool expanded, thin, pinned, avoidHold, hoverPill, sliderDrag, externalDrag;
    HitItem dragOutHit;
    Point avoidShift;                 // 胶囊为避开遮挡窗口，相对锚点的临时位移（不写入配置）
    Screen curScreen;
    bool down, dragging;
    Point dragStart, dragOrigin;
    int sliderTx, sliderTw;
    readonly List<HitItem> hits = new List<HitItem>();
    readonly Dictionary<string, Rectangle> railSlots = new Dictionary<string, Rectangle>();
    Rectangle railBarRect;
    readonly Dictionary<string, Rectangle> tagSlots = new Dictionary<string, Rectangle>();
    readonly Dictionary<string, Rectangle> deskTypeSlots = new Dictionary<string, Rectangle>();
    Rectangle deskSearchSlot = Rectangle.Empty;
    string deskTypeFilter = "all";     // 文档标签类型筛选：all / folder / doc / image / video / audio / archive（程序不单独筛选）

    // 数据
    List<IslandGrids.Tag> tagsCache;
    DateTime tagsAt = DateTime.MinValue;
    List<IslandGrids.Item> items = new List<IslandGrids.Item>();
    string itemsKey = "";
    DateTime itemsAt = DateTime.MinValue;
    int rowsCur = 1, scrollCols = 0, railPage = 0, msgTick = 0;
    string modulePage = "grid";       // grid / music / todo / weather
    bool msgCenterOpen;               // 方格页上叠加统一消息中心（点击消息入口进入）
    string weatherTab = "hour";       // hour / day
    int weatherHourOffset = 0;
    int weatherDaySel = 0;            // 未来 7 天当前选中的日期索引（0=今天）
    string hoverTagKey = "";
    DateTime hoverTagAt = DateTime.MinValue;
    Rectangle refreshSlot;
    Rectangle progAddSlot, progDelSlot;
    bool progDeleteMode;
    bool modalOpen;
    readonly HashSet<string> progDeleteSel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    bool itemMultiMode;
    string itemSelAnchor;
    readonly HashSet<string> itemSel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    Rectangle musicSeekRect;
    string musicTipText = "";
    Rectangle musicTipAnchor = Rectangle.Empty;
    string tipText = "";
    ToolTip tip;
    ContextMenuStrip ctxMenu;

    // 几何（当前 / 目标，物理像素）
    int curW, curH, targetW, targetH;

    Timer clock, collapseTimer, animTimer, headerClickTimer, avoidTimer;
    bool headerClickPending, suppressMouseUp;
    Point headerClickPt;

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
    public bool MsgCenterOpenForProbe { get { return msgCenterOpen; } }
    public void SetMsgTickForProbe(int v) { msgTick = v; }
    public void OpenMsgCenterForProbe() { OpenMsgCenter(); Invalidate(); }
    public bool HasHitForProbe(string kind)
    {
        foreach (HitItem h in hits) if (h.Kind == kind) return true;
        return false;
    }
    public Rectangle HitRectForProbe(string kind)
    {
        foreach (HitItem h in hits) if (h.Kind == kind) return h.R;
        return Rectangle.Empty;
    }
    public List<Rectangle> HitRectsForProbe(string kind)
    {
        List<Rectangle> l = new List<Rectangle>();
        foreach (HitItem h in hits) if (h.Kind == kind) l.Add(h.R);
        return l;
    }
    public bool TriggerHitKindForProbe(string kind)
    {
        foreach (HitItem h in hits)
            if (h.Kind == kind && h.Act != null) { h.Act(); Invalidate(); return true; }
        return false;
    }
    public bool ProgramDeleteModeForProbe { get { return progDeleteMode; } }
    public int ProgramDeleteSelectedForProbe { get { return ProgramDeleteSelectedCount(); } }
    public Func<GridCfg, int, bool> ProgramDeleteConfirmForProbe;
    public Action DeskSearchJumpForProbe;
    public Action TodoCalendarJumpForProbe;
    public bool TriggerItemPathForProbe(string path)
    {
        foreach (HitItem h in hits)
        {
            if (h.Kind == "item" && h.Act != null && string.Equals(h.ItemPath ?? "", path ?? "", StringComparison.OrdinalIgnoreCase))
            { h.Act(); Invalidate(); return true; }
        }
        return false;
    }
    public string ActiveTagKey { get { return AppData.IslandActiveTag; } }
    public bool DoubleClickHeaderBlankForProbe()
    {
        if (!expanded || thin) return false;
        for (int y = S(12); y < S(42); y += Math.Max(1, S(2)))
            for (int x = S(60); x < Width - S(18); x += Math.Max(1, S(4)))
            {
                Point p = new Point(x, y);
                if (InHeaderBlank(p)) { CollapseNow(); return true; }
            }
        return false;
    }
    public void NetworkModeChanged()
    {
        RefreshMsgs();
        if (modulePage == "weather" && AppData.IntranetMode) { modulePage = "grid"; weatherTab = "hour"; weatherHourOffset = 0; weatherDaySel = 0; UpdateTargets(); if (!animTimer.Enabled) animTimer.Start(); }
        Invalidate();
    }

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

    public string RailNameForProbe(string key)
    {
        foreach (RailItem it in BuildRailItems())
            if (it != null && it.Key == key) return it.Name + "|" + it.Icon;
        return "";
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
    public string ModulePageForProbe { get { return modulePage; } }
    public string WeatherTabForProbe { get { return weatherTab; } }
    public int WeatherHourOffsetForProbe { get { return weatherHourOffset; } }
    public int WeatherDaySelForProbe { get { return weatherDaySel; } }
    public int GridPagesForProbe() { return PageCount(); }
    public int GridPageForProbe() { return PageIndex() + 1; }
    public int GridItemCountForProbe { get { return items != null ? items.Count : 0; } }
    public string DeskTypeFilterForProbe { get { return deskTypeFilter; } }
    public Rectangle DeskFilterRectForProbe(string cat)
    {
        Rectangle r;
        return cat != null && deskTypeSlots.TryGetValue(cat, out r) ? r : Rectangle.Empty;
    }
    public bool SetDeskTypeFilterForProbe(string cat)
    {
        if (cat == deskTypeFilter) return false;
        SetDeskTypeFilter(cat);
        return deskTypeFilter == cat;
    }

    public string TagIconForProbe(string tagKey)
    {
        string title = "";
        if (tagsCache != null) foreach (IslandGrids.Tag t in tagsCache) if (t.Key == tagKey) { title = t.Title; break; }
        return IslandTagIcons.Get(title, tagKey);
    }

    public void SetModuleForProbe(string key)
    {
        ClearProgramDelete(); hoverTagKey = "";
        modulePage = (key == "music" || key == "todo" || key == "weather") ? key : "grid";
        if (modulePage == "music") { try { Music.EnsureEngine(); } catch { } }
        if (modulePage == "weather") { weatherTab = "hour"; weatherHourOffset = 0; weatherDaySel = 0; }
        UpdateTargets();
        if (expanded) { curW = targetW; curH = targetH; ApplySize(); }
        Invalidate();
    }

    public void SetWeatherTabForProbe(string tab)
    {
        weatherTab = tab == "day" ? "day" : "hour";
        weatherHourOffset = 0;
        weatherDaySel = 0;
        Invalidate();
    }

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
    public Rectangle RailBarRectForProbe { get { return railBarRect; } }

    // ---------------- 数据读取 ----------------
    static bool HasWeather()
    {
        CsWeatherInfo w = CsWeather.Current;
        if (AppData.IntranetMode || !AppData.WeatherEnabled || w == null || string.IsNullOrEmpty(w.Temp) || AppData.WeatherStamp <= 0) return false;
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

    // 实际排数：选了双排但图标数 ≤ 一排容量（10 个）时仍按单排从左到右显示，不强制换行
    int EffectiveRows()
    {
        int pref = rowsCur >= 2 ? 2 : 1;
        return pref == 2 && items != null && items.Count > Cols ? 2 : 1;
    }

    void LoadItems(bool force)
    {
        EnsureActiveTag();
        string key = AppData.IslandActiveTag;
        if (!force && itemsKey == key && (DateTime.Now - itemsAt).TotalMilliseconds < 2500) return;
        if (itemsKey != key) scrollCols = 0;
        if (key != IslandGrids.DeskKey) deskTypeFilter = "all";
        itemsKey = key;
        List<IslandGrids.Item> all = IslandGrids.Items(key);
        if (key == IslandGrids.DeskKey && deskTypeFilter != "all")
        {
            List<IslandGrids.Item> filtered = new List<IslandGrids.Item>();
            foreach (IslandGrids.Item it in all)
                if (it != null && IslandGrids.CategoryOf(it.Path, it.IsDir) == deskTypeFilter) filtered.Add(it);
            items = filtered;
        }
        else items = all;
        itemsAt = DateTime.Now;
        rowsCur = IslandGrids.RowsOf(key);
        int rows = EffectiveRows();
        int totalCols = Math.Max(1, (items.Count + rows - 1) / rows);
        int maxS = Math.Max(0, totalCols - Cols);
        if (scrollCols > maxS) scrollCols = maxS;
        if (scrollCols < 0) scrollCols = 0;
    }

    void SetDeskTypeFilter(string cat)
    {
        if (cat == null) cat = "all";
        if (cat != "all" && Array.IndexOf(DeskTypeKeys, cat) < 0) cat = "all";
        if (cat == deskTypeFilter && cat != "all") cat = "all";   // 再次点击当前类型回到全部
        deskTypeFilter = cat;
        ClearItemSelection();
        scrollCols = 0;
        LoadItems(true);
        UpdateTargets();
        if (!animTimer.Enabled) animTimer.Start();
        Invalidate();
    }

    static string DeskTypeLabelKey(string cat)
    {
        switch (cat)
        {
            case "folder": return "islandDeskFilterFolder";
            case "doc": return "islandDeskFilterDoc";
            case "image": return "islandDeskFilterImage";
            case "video": return "islandDeskFilterVideo";
            case "audio": return "islandDeskFilterAudio";
            case "archive": return "islandDeskFilterArchive";
            default: return "islandDeskFilterAll";
        }
    }

    public void RefreshMsgs() { Invalidate(); }
    public void RefreshAll(bool force)
    {
        if (force) { ClearProgramDelete(); ClearItemSelection(); }
        RefreshTags(force);
        EnsureActiveTag();
        LoadItems(force);
        UpdateTargets();
        if (!animTimer.Enabled) { curW = targetW; curH = targetH; ApplySize(); }
        Invalidate();
    }

    void ClearProgramDelete()
    {
        progDeleteMode = false;
        progDeleteSel.Clear();
    }

    void ClearItemSelection()
    {
        itemMultiMode = false;
        itemSel.Clear();
        itemSelAnchor = null;
    }

    int ItemSelCount()
    {
        int n = 0;
        if (items != null)
            foreach (IslandGrids.Item it in items)
                if (it != null && itemSel.Contains(it.Path)) n++;
        return n;
    }

    List<string> SelectedItemPaths()
    {
        List<string> l = new List<string>();
        if (items != null)
            foreach (IslandGrids.Item it in items)
                if (it != null && itemSel.Contains(it.Path) && IslandGrids.CanDragOutFile(it.Path, it.IsDir))
                    l.Add(it.Path);
        return l;
    }

    void ToggleItemSelection(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (itemSel.Contains(path)) itemSel.Remove(path);
        else itemSel.Add(path);
        itemSelAnchor = path;
    }

    void SelectItemRange(string path)
    {
        if (string.IsNullOrEmpty(path) || items == null) return;
        int a = -1, b = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] == null) continue;
            if (string.Equals(items[i].Path, itemSelAnchor, StringComparison.OrdinalIgnoreCase)) a = i;
            if (string.Equals(items[i].Path, path, StringComparison.OrdinalIgnoreCase)) b = i;
        }
        if (a < 0 || b < 0)
        {
            itemSel.Clear();
            itemSel.Add(path);
            itemSelAnchor = path;
            return;
        }
        int lo = Math.Min(a, b), hi = Math.Max(a, b);
        itemSel.Clear();
        for (int i = lo; i <= hi; i++)
        {
            IslandGrids.Item it = items[i];
            if (it != null && IslandGrids.CanDragOutFile(it.Path, it.IsDir)) itemSel.Add(it.Path);
        }
    }

    void EnterItemMulti(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (items != null)
        {
            bool ok = false;
            foreach (IslandGrids.Item it in items)
                if (it != null && string.Equals(it.Path, path, StringComparison.OrdinalIgnoreCase) && IslandGrids.CanDragOutFile(it.Path, it.IsDir)) { ok = true; break; }
            if (!ok) return;
        }
        ClearProgramDelete();
        itemMultiMode = true;
        itemSel.Clear();
        itemSel.Add(path);
        itemSelAnchor = path;
        Invalidate();
    }

    void CopyFilesForPaste(List<string> raw)
    {
        List<string> valid = new List<string>();
        if (raw != null)
        {
            foreach (string p in raw)
            {
                if (string.IsNullOrEmpty(p)) continue;
                bool isDir = Directory.Exists(p);
                if (IslandGrids.CanDragOutFile(p, isDir)) valid.Add(p);
            }
        }
        if (valid.Count == 0) return;
        if (IslandShare.CopyHookForProbe != null)
        {
            try { IslandShare.CopyHookForProbe(valid); } catch { }
            return;
        }
        bool copied = IslandShare.CopyFilesToClipboard(valid);
        string title = I18n.T("islandItemCopyTitle");
        string msg = !copied ? I18n.T("islandItemCopyFail")
            : I18n.F("islandItemCopyDoneFmt", valid.Count);
        try
        {
            if (TrayApp.Current != null)
                TrayApp.Current.ShowToast(title, msg);
        }
        catch { }
    }

    int ProgramDeleteSelectedCount()
    {
        int n = 0;
        if (items != null)
            foreach (IslandGrids.Item it in items)
                if (it != null && progDeleteSel.Contains(it.Path)) n++;
        return n;
    }

    void ToggleProgramDeleteSel(string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (progDeleteSel.Contains(path)) progDeleteSel.Remove(path);
        else progDeleteSel.Add(path);
    }

    void ConfirmProgramDelete()
    {
        GridCfg g = IslandGrids.FindByKey(AppData.IslandActiveTag);
        if (g == null) { ClearProgramDelete(); return; }
        List<string> paths = new List<string>();
        if (items != null)
            foreach (IslandGrids.Item it in items)
                if (it != null && progDeleteSel.Contains(it.Path)) paths.Add(it.Path);
        if (paths.Count == 0) return;
        bool confirmed;
        if (ProgramDeleteConfirmForProbe != null) confirmed = ProgramDeleteConfirmForProbe(g, paths.Count);
        else
        {
            bool wasModal = modalOpen;
            modalOpen = true;
            try
            {
                confirmed = MsgBox.Show(I18n.F("islandProgDeleteConfirmFmt", IslandGrids.TagTitle(g), paths.Count),
                    I18n.T("islandProgDeleteTitle"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
            }
            finally { modalOpen = wasModal; }
        }
        if (!confirmed) return;
        IslandGrids.RemoveItems(g, paths.ToArray());
        ClearProgramDelete();
        RefreshAll(true);
    }

    int ColCount()
    {
        int rows = EffectiveRows();
        return Math.Max(1, (items.Count + rows - 1) / rows);
    }
    public int GridRowsForProbe { get { return EffectiveRows(); } }
    int PageCount() { return Math.Max(1, (ColCount() + Cols - 1) / Cols); }
    int PageIndex() { return Math.Max(0, Math.Min(PageCount() - 1, scrollCols / Cols)); }
    int MaxScroll()
    {
        int cont = Math.Max(0, ColCount() - Cols);
        int pageStart = (PageCount() - 1) * Cols;
        return Math.Max(cont, pageStart);
    }

    public void ScrollBy(int d)
    {
        if (!expanded) return;
        int v = scrollCols + d;
        if (v < 0) v = 0;
        int ms = MaxScroll();
        if (v > ms) v = ms;
        if (v == scrollCols) return;
        scrollCols = v;
        Invalidate();
    }

    // Tab / Shift+Tab：只在方格页生效，整页翻（首尾循环）；单页返回 false 让按键透传
    public bool GoPage(int page)
    {
        if (!expanded || modulePage != "grid") return false;
        int pc = PageCount();
        if (pc <= 1) return false;
        int np = ((page % pc) + pc) % pc;
        int target = np * Cols;
        int ms = MaxScroll();
        if (target > ms) target = ms;
        if (target != scrollCols) { scrollCols = target; Invalidate(); }
        return true;
    }

    public bool HandleTabKey(bool shift)
    {
        if (!expanded) return false;
        if (modulePage != "grid") return false;
        int pc = PageCount();
        if (pc <= 1) return false;
        return GoPage(PageIndex() + (shift ? -1 : 1));
    }

    // 方向键整页翻：左/上与上一页一致，右/下与下一页一致，同样首尾循环，只在方格页多页时生效
    public bool HandleArrowKey(int vk)
    {
        if (vk == 0x25 || vk == 0x26) return HandleTabKey(true);   // ← / ↑：上一页
        if (vk == 0x27 || vk == 0x28) return HandleTabKey(false);  // → / ↓：下一页
        return false;
    }

    // 滚轮统一入口：鼠标在左侧竖栏内翻页（隐式）；天气页切时段；其余横向滚动图标列
    public void HandleWheel(int delta)
    {
        if (!expanded) return;
        Point mp;
        try { mp = PointToClient(Cursor.Position); } catch { return; }
        if (mp.X <= S(RailW) + S(2))
        {
            if (ScrollRailBy(delta > 0 ? -1 : 1)) return;
        }
        if (modulePage == "weather" && weatherTab == "hour")
        {
            ShiftWeatherHours(delta > 0 ? -1 : 1);
            return;
        }
        if (modulePage != "grid") return;
        ScrollBy(delta > 0 ? -2 : 2);
    }

    public void ShiftWeatherHours(int delta)
    {
        CsWeatherInfo w = CsWeather.Current;
        int n = w != null && w.Hourly != null ? w.Hourly.Count : 0;
        int maxOff = Math.Max(0, n - 6);
        int v = weatherHourOffset + delta;
        if (v < 0) v = 0;
        if (v > maxOff) v = maxOff;
        if (v != weatherHourOffset) { weatherHourOffset = v; Invalidate(); }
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
        MouseLeave += delegate
        {
            if (AutoCollapseForProbe && !pinned && !down && !dragging && !externalDrag && !itemMultiMode && itemSel.Count == 0) collapseTimer.Start();
        };
        MouseDown += OnMouseDownEv;
        MouseMove += OnMouseMoveEv;
        MouseUp += OnMouseUpEv;
        Paint += OnPaint;

        clock = NewTimer(1000, delegate { OnClock(); }); clock.Start();
        collapseTimer = NewTimer(280, delegate
        {
            FaultGuard.Run("island.collapse", delegate
            {
                collapseTimer.Stop();
                if (!AutoCollapseForProbe) return;
                if (modalOpen) { collapseTimer.Start(); return; }
                if (ctxMenu != null && ctxMenu.Visible) { collapseTimer.Start(); return; }
                if (externalDrag || down || dragging || pinned || itemMultiMode || itemSel.Count > 0) return;
                if (!RectangleToScreen(ClientRectangle).Contains(Cursor.Position)) SetExpanded(false);
            });
        });
        headerClickTimer = NewTimer(Math.Max(200, SystemInformation.DoubleClickTime), delegate
        {
            FaultGuard.Run("island.header.click", delegate
            {
                headerClickTimer.Stop();
                if (!headerClickPending) return;
                headerClickPending = false;
                if (expanded && !thin) SetPinned(!pinned);
            });
        });
        animTimer = NewTimer(15, delegate { OnAnim(); });
        avoidTimer = NewTimer(300, delegate
        {
            FaultGuard.Run("island.avoid", delegate
            {
                if (!Visible || expanded || pinned || down || dragging) return;
                if (ctxMenu != null && ctxMenu.Visible) return;
                UpdateAvoidance();
            });
        });
        avoidTimer.Start();

        ctxMenu = FaultGuard.Get<ContextMenuStrip>("island.menu", delegate { return BuildMenu(); }, null);
        if (ctxMenu == null) ctxMenu = new ContextMenuStrip();
        FaultGuard.Run("island.init", delegate
        {
            RefreshTags(true);
            EnsureActiveTag();
            LoadItems(true);
            UpdateTargets();
        });
        try { CsWeather.Start(null); } catch { }
    }

    // ---------------- 尺寸 / 位置 ----------------
    void UpdateTargets()
    {
        if (expanded)
        {
            targetW = S(ExpW);
            // 单行方格：高度收紧到刚好容纳标签行 + 一行图标；双排 / 音乐·待办 / 消息中心保持完整高度；天气页额外加高两行放着装建议与出行建议
            bool compactGrid = modulePage == "grid" && !msgCenterOpen && EffectiveRows() == 1;
            int expH = (modulePage == "weather" && !msgCenterOpen) ? ExpHWeather : ExpH;
            targetH = S(compactGrid ? ExpHCompact : expH);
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
            // 收起态胶囊按避让位移临时挪开；展开态 / 细线 / 动画过程中保持锚点，动画结束后再落到避让位置
            if (!expanded && !thin && (animTimer == null || !animTimer.Enabled))
            {
                p.X += avoidShift.X;
                p.Y += avoidShift.Y;
                int minX = wa.Left, maxX = wa.Right - curW;
                int minY = wa.Top, maxY = wa.Bottom - curH;
                if (maxX < minX) maxX = minX;
                if (maxY < minY) maxY = minY;
                if (p.X < minX) p.X = minX; else if (p.X > maxX) p.X = maxX;
                if (p.Y < minY) p.Y = minY; else if (p.Y > maxY) p.Y = maxY;
            }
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
        bool renderOk = false;
        try
        {
            EnsureDib(w, h);
            if (dibBmp == null || hDib == IntPtr.Zero) return;
            using (Graphics g = Graphics.FromImage(dibBmp))
            {
                g.Clear(Color.FromArgb(0, 0, 0, 0));
                SetupGraphics(g);
                try { Render(g, w, h); renderOk = true; }
                catch (Exception ex) { FaultGuard.Report("island.render", ex); }
            }
            if (!renderOk) return;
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
        catch (Exception ex) { FaultGuard.Report("island.present", ex); }
        finally { presenting = false; }
    }

    // 分层窗走 UpdateLayeredWindow 呈现：本机消息路径下 Invalidate 不会触发 Paint 事件，
    // 统一改为直接重绘当前帧（动画期间交给 OnAnim 逐帧 Present，避免首帧以旧尺寸闪空）
    public new void Invalidate()
    {
        if (animTimer != null && animTimer.Enabled) return;
        try { Present(); } catch { }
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

    // 探针用：在指定 msgTick（闪烁相位）下同步渲染，避免定时器跨拍干扰
    public Bitmap SnapshotAtTickForProbe(int tick)
    {
        msgTick = tick;
        return Snapshot();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseDib();
            try { if (avoidTimer != null) avoidTimer.Dispose(); } catch { }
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
        avoidShift = Point.Empty;
        ApplySize();
        if (!expanded && !pinned) UpdateAvoidance();
    }

    void OnAnim()
    {
        FaultGuard.Run("island.anim", delegate
        {
            int dw = targetW - curW, dh = targetH - curH;
            if (Math.Abs(dw) <= 1 && Math.Abs(dh) <= 1)
            {
                animTimer.Stop();
                curW = targetW; curH = targetH;
                ApplySize();
                if (!expanded && !pinned) UpdateAvoidance();
                return;
            }
            curW += (int)Math.Round(dw * 0.30);
            curH += (int)Math.Round(dh * 0.30);
            if (curW < 1) curW = 1;
            if (curH < 1) curH = 1;
            ApplySize();
        });
    }

    // ---------------- 展开 / 收起 / 图钉 ----------------
    public void SetExpanded(bool on)
    {
        if (expanded == on) return;
        expanded = on;
        if (on) { thin = false; RefreshTags(true); LoadItems(true); try { CsWeather.Start(null); } catch { } }
        else
        {
            modulePage = "grid"; msgCenterOpen = false; weatherTab = "hour"; weatherHourOffset = 0; weatherDaySel = 0; hoverTagKey = "";
            ClearProgramDelete();
            ClearItemSelection();
            try { if (headerClickTimer != null) headerClickTimer.Stop(); } catch { }
            headerClickPending = false; suppressMouseUp = false;
        }
        UpdateTargets();
        if (!animTimer.Enabled) animTimer.Start();
        Invalidate();
    }

    // 立即收起：右上角缩小按钮 / 顶栏空白双击；同时解除图钉，避免下次悬停又展开
    void CollapseNow()
    {
        try { if (headerClickTimer != null) headerClickTimer.Stop(); } catch { }
        headerClickPending = false;
        collapseTimer.Stop();
        if (pinned) { pinned = false; AppData.IslandPinned = false; AppData.SaveSettings(); }
        if (expanded) SetExpanded(false);
        else Invalidate();
    }

    // 顶栏空白区域：展开态上方 12..40 逻辑 px 内，且未命中任何标签/按钮/信息入口
    bool InHeaderBlank(Point p)
    {
        if (!expanded || thin) return false;
        if (p.Y < 0 || p.Y > S(43)) return false;
        return HitAt(p) == null;
    }

    // 外部 / 左栏统一入口：直接切到岛内页并展开（不显示独立窗口）
    public void ShowModulePage(string key)
    {
        ClearProgramDelete(); hoverTagKey = "";
        if (key == "weather" && (AppData.IntranetMode || !AppData.WeatherEnabled)) key = "grid";
        if (!expanded) { expanded = true; thin = false; RefreshTags(true); LoadItems(true); UpdateTargets(); }
        msgCenterOpen = false;
        modulePage = (key == "music" || key == "todo" || key == "weather") ? key : "grid";
        if (modulePage == "music") { try { Music.EnsureEngine(); } catch { } }
        if (modulePage == "weather") { weatherTab = "hour"; weatherHourOffset = 0; weatherDaySel = 0; try { CsWeather.Start(null); } catch { } }
        if (modulePage == "todo") { try { ReminderEngine.Start(); } catch { } }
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
            if (AutoCollapseForProbe && !RectangleToScreen(ClientRectangle).Contains(Cursor.Position)) collapseTimer.Start();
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
    public bool AutoCollapseForProbe = true;
    public void SimulateMouseLeaveForProbe()
    {
        if (AutoCollapseForProbe && !pinned && !down && !dragging) collapseTimer.Start();
    }
    public void SetActiveTagForProbe(string key) { ClearProgramDelete(); ClearItemSelection(); hoverTagKey = ""; deskTypeFilter = "all"; AppData.IslandActiveTag = key; scrollCols = 0; LoadItems(true); UpdateTargets(); curW = targetW; curH = targetH; ApplySize(); }
    void ActivateTag(string key)
    {
        if (string.IsNullOrEmpty(key) || key == AppData.IslandActiveTag) return;
        ClearProgramDelete(); ClearItemSelection(); hoverTagKey = "";
        deskTypeFilter = "all";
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
        FaultGuard.Run("island.clock.avoid", UpdateAvoidance);
        FaultGuard.TryRun("island.clock.items", delegate
        {
            RefreshTags(false);
            EnsureActiveTag();
            LoadItems(false);
            UpdateTargets();
        });
        FaultGuard.Run("island.clock.anim", delegate
        {
            if ((curW != targetW || curH != targetH) && !animTimer.Enabled) animTimer.Start();
        });
        if (!expanded)
        {
            string sm = FaultGuard.Get("island.clock.msg", delegate { return IslandMsgs.Summary() ?? ""; }, "");
            if (sm != tipText)
            {
                tipText = sm;
                try { tip.SetToolTip(this, sm.Length > 0 ? sm : (En ? "Click to expand" : "单击展开 · 拖动吸附")); } catch { }
            }
        }
        FaultGuard.Run("island.clock.paint", Invalidate);
    }

    Rectangle PillRect()
    {
        Rectangle wa = curScreen.WorkingArea;
        int w = S(PillW), h = S(PillH);
        return new Rectangle(AnchorPos(AppData.IslandAnchor, wa, w, h), new Size(w, h));
    }

    static bool HitsObstacle(Rectangle r, List<Rectangle> obs)
    {
        for (int i = 0; i < obs.Count; i++) if (r.IntersectsWith(obs[i])) return true;
        return false;
    }

    static void AddCoord(List<int> list, int v, int min, int max)
    {
        if (v < min) v = min; else if (v > max) v = max;
        if (!list.Contains(v)) list.Add(v);
    }

    Rectangle SearchPillSlot(Rectangle pref, List<Rectangle> gridObs, List<Rectangle> blockers, int minX, int maxX, int minY, int maxY)
    {
        int w = pref.Width, h = pref.Height, gap = S(6);
        List<int> xs = new List<int>(), ys = new List<int>();
        AddCoord(xs, pref.X, minX, maxX);
        AddCoord(xs, minX, minX, maxX);
        AddCoord(xs, maxX, minX, maxX);
        AddCoord(xs, (minX + maxX + w) / 2, minX, maxX);
        AddCoord(ys, pref.Y, minY, maxY);
        AddCoord(ys, minY, minY, maxY);
        AddCoord(ys, maxY, minY, maxY);
        for (int i = 0; i < gridObs.Count; i++)
        {
            Rectangle r = gridObs[i];
            // 候选位置留在窗口外侧并保持一点间距；是否压住窗口仍以窗口真实矩形判断
            AddCoord(xs, r.Left - w - gap, minX, maxX);
            AddCoord(xs, r.Right + gap, minX, maxX);
            AddCoord(ys, r.Top - h - gap, minY, maxY);
            AddCoord(ys, r.Bottom + gap, minY, maxY);
        }
        Rectangle best = Rectangle.Empty;
        long bestScore = long.MaxValue;
        for (int ix = 0; ix < xs.Count; ix++)
        {
            for (int iy = 0; iy < ys.Count; iy++)
            {
                Rectangle c = new Rectangle(xs[ix], ys[iy], w, h);
                if (HitsObstacle(c, blockers)) continue;
                long dx = c.X - pref.X, dy = c.Y - pref.Y;
                long score = dx * dx + dy * dy * 2;   // 优先留在原停靠边，必要时再上下移动
                if (score < bestScore) { bestScore = score; best = c; }
            }
        }
        return best;
    }

    // 在屏幕内找离首选锚点位置最近、且不压住遮挡窗口的胶囊位置。
    // 先尝试避开所有可见窗口；若背景有最大化窗口导致无全空位，则至少避开最上层压住胶囊的窗口（如置顶的格格传书）。
    // 连最上层窗口都避不开（它本身占满整屏）时返回空，由调用方保持在锚点位置可见，不再缩成细线。
    Rectangle FindFreePill(Rectangle pref, Rectangle wa, List<Rectangle> obstacles)
    {
        List<Rectangle> obs = new List<Rectangle>();
        if (obstacles != null)
        {
            for (int i = 0; i < obstacles.Count; i++)
            {
                Rectangle r = Rectangle.Intersect(obstacles[i], wa);
                if (r.Width > 0 && r.Height > 0) obs.Add(r);
            }
        }
        if (!HitsObstacle(pref, obs)) return pref;

        int w = pref.Width, h = pref.Height;
        int padX = S(4), padY = S(4);
        int minX = wa.Left + padX, maxX = wa.Right - w - padX;
        int minY = wa.Top + padY, maxY = wa.Bottom - h - padY;
        if (minX > maxX || minY > maxY) return Rectangle.Empty;

        Rectangle best = SearchPillSlot(pref, obs, obs, minX, maxX, minY, maxY);
        if (!best.IsEmpty) return best;

        List<Rectangle> primary = new List<Rectangle>();
        for (int i = 0; i < obs.Count; i++)
        {
            if (obs[i].IntersectsWith(pref)) { primary.Add(obs[i]); break; }
        }
        if (primary.Count > 0) best = SearchPillSlot(pref, obs, primary, minX, maxX, minY, maxY);
        return best;
    }

    // 收起态胶囊自动避开其它可见窗口（含同进程的格格传书）：能挪开就挪到最近空位；
    // 整屏都被窗口占满时保持胶囊原尺寸停在锚点位置（灵动岛置顶显示），不再缩成 6px 细线导致看起来消失。
    public void UpdateAvoidance()
    {
        if (pinned || expanded || down || dragging || externalDrag) return;
        if (ctxMenu != null && ctxMenu.Visible) return;
        Rectangle cur = Bounds;
        Rectangle near = Rectangle.Inflate(cur, S(24), S(16));
        bool inside = near.Contains(Cursor.Position);
        if (avoidHold)
        {
            if (inside) return;
            avoidHold = false;
        }

        Rectangle wa = curScreen.WorkingArea;
        Rectangle pill = PillRect();
        List<Rectangle> obstacles = Island.Obstacles(wa);
        Rectangle free = FindFreePill(pill, wa, obstacles);
        Point newShift = Point.Empty;
        if (!free.IsEmpty) newShift = new Point(free.X - pill.X, free.Y - pill.Y);

        if (thin)
        {
            // 旧版本可能已把胶囊缩成细线；这里恢复为正常胶囊，确保随时可见、可悬停展开。
            thin = false;
            avoidShift = newShift;
            UpdateTargets();
            if (!animTimer.Enabled) animTimer.Start();
            Invalidate();
            return;
        }
        if (avoidShift != newShift)
        {
            avoidShift = newShift;
            if (!animTimer.Enabled) Place();
        }
    }

    // 外部（前台窗口变化）触发的即时避让重算，供 TrayApp 全屏监听调用
    public void RefreshAvoidanceNow()
    {
        if (IsDisposed || !Visible) return;
        UpdateAvoidance();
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

    // 把灵动岛里的文件/文件夹以标准 CF_HDROP 拖给微信、钉钉等外部程序（只允许 Copy，不移动/删除源文件）
    void StartFileDragOut(string path, bool isDir)
    {
        List<string> dragPaths = new List<string>();
        if (!string.IsNullOrEmpty(path) && itemSel.Contains(path))
        {
            List<string> sel = SelectedItemPaths();
            if (sel.Count > 0) dragPaths.AddRange(sel);
        }
        if (dragPaths.Count == 0 && IslandGrids.CanDragOutFile(path, isDir)) dragPaths.Add(path);
        if (dragPaths.Count == 0) return;
        try { if (headerClickTimer != null) headerClickTimer.Stop(); } catch { }
        headerClickPending = false;
        externalDrag = true;
        down = false;
        dragging = false;
        suppressMouseUp = true;
        Cursor = Cursors.Default;
        try
        {
            DoDragDrop(IslandGrids.BuildFileDragData(dragPaths), DragDropEffects.Copy);
        }
        catch (Exception ex) { try { AppData.Log("拖出失败：" + string.Join(",", dragPaths.ToArray()) + " " + ex); } catch { } }
        finally
        {
            externalDrag = false;
            suppressMouseUp = false;
            dragOutHit = null;
            down = false;
            dragging = false;
            Cursor = Cursors.Default;
            try
            {
                if (AutoCollapseForProbe && !pinned && !RectangleToScreen(ClientRectangle).Contains(Cursor.Position))
                    collapseTimer.Start();
            }
            catch { }
            Invalidate();
        }
    }

    void OnMouseDownEv(object sender, MouseEventArgs e)
    {
        dragOutHit = null;
        if (e.Button == MouseButtons.Right)
        {
            HitItem h = HitAt(e.Location);
            if (h != null && h.Kind == "tag" && !string.IsNullOrEmpty(h.TagKey)) { ClearItemSelection(); ShowTagMenu(h.TagKey); return; }
            if (h != null && h.Kind == "item" && !string.IsNullOrEmpty(h.ItemPath))
            {
                if (!progDeleteMode && !itemMultiMode && !itemSel.Contains(h.ItemPath)) ClearItemSelection();
                ShowItemMenu(h);
                return;
            }
            if (itemMultiMode || itemSel.Count > 0) { ClearItemSelection(); Invalidate(); return; }
            if (ctxMenu != null) ctxMenu.Show(this, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        // 顶栏空白双击：立即收起（同时取消第一次单击待定的图钉切换）
        if (headerClickPending && InHeaderBlank(e.Location) &&
            Math.Abs(e.X - headerClickPt.X) <= SystemInformation.DoubleClickSize.Width / 2 + S(2) &&
            Math.Abs(e.Y - headerClickPt.Y) <= SystemInformation.DoubleClickSize.Height / 2 + S(2))
        {
            try { headerClickTimer.Stop(); } catch { }
            headerClickPending = false;
            suppressMouseUp = true;
            CollapseNow();
            return;
        }
        HitItem hs = HitAt(e.Location);
        if (hs != null && hs.Kind == "slider") { sliderDrag = true; UpdateSliderDrag(e.X); return; }
        if (hs != null && hs.Kind == "music_seek")
        {
            if (musicSeekRect.Width > 0)
            {
                float ratio = (e.X - musicSeekRect.X) / (float)musicSeekRect.Width;
                try { Music.SeekRatio(ratio); } catch { }
                Invalidate();
            }
            return;
        }
        down = true; dragging = false;
        dragStart = Cursor.Position;
        dragOrigin = Location;
        if (!progDeleteMode && hs != null && hs.Kind == "item" && IslandGrids.CanDragOutFile(hs.ItemPath, hs.ItemIsDir))
            dragOutHit = hs;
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
                if (dragOutHit != null)
                {
                    HitItem hi = dragOutHit;
                    dragOutHit = null;
                    StartFileDragOut(hi.ItemPath, hi.ItemIsDir);
                    return;
                }
                Location = new Point(dragOrigin.X + dx, dragOrigin.Y + dy);
                Cursor = Cursors.SizeAll;
            }
            return;
        }
        HitItem h = HitAt(e.Location);
        Cursor = h != null ? Cursors.Hand : Cursors.Default;
        if (expanded && modulePage == "grid")
        {
            string hk = "";
            foreach (KeyValuePair<string, Rectangle> kv in tagSlots)
                if (kv.Value.Contains(e.Location)) { hk = kv.Key; break; }
            if (hk.Length == 0 && refreshSlot.Width > 0 && refreshSlot.Contains(e.Location)) hk = "@refresh";
            if (hk.Length == 0 && progAddSlot.Width > 0 && progAddSlot.Contains(e.Location)) hk = "@progadd";
            if (hk.Length == 0 && progDelSlot.Width > 0 && progDelSlot.Contains(e.Location)) hk = "@progdel";
            if (hk.Length == 0 && deskSearchSlot.Width > 0 && deskSearchSlot.Contains(e.Location)) hk = "@desksearch";
            if (hk.Length == 0)
            {
                foreach (KeyValuePair<string, Rectangle> kv in deskTypeSlots)
                    if (kv.Value.Contains(e.Location)) { hk = "@type:" + kv.Key; break; }
            }
            if (hk != hoverTagKey) { hoverTagKey = hk; hoverTagAt = DateTime.Now; }
        }
        else { hoverTagKey = ""; }
        if (!thin && expanded) Invalidate();
    }

    void OnMouseUpEv(object sender, MouseEventArgs e)
    {
        dragOutHit = null;
        if (e.Button != MouseButtons.Left) return;
        if (suppressMouseUp) { suppressMouseUp = false; return; }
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
            thin = false; avoidHold = true; avoidShift = Point.Empty;
            UpdateTargets();
            curW = targetW; curH = targetH;
            ApplySize();
            return;
        }
        if (thin) return;
        HitItem h = HitAt(e.Location);
        if (h != null)
        {
            if (!progDeleteMode && h.Kind == "item" && !string.IsNullOrEmpty(h.ItemPath))
            {
                bool ctrl = (Control.ModifierKeys & Keys.Control) == Keys.Control;
                bool shift = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
                bool eligible = IslandGrids.CanDragOutFile(h.ItemPath, h.ItemIsDir);
                if (itemMultiMode)
                {
                    if (eligible) { ToggleItemSelection(h.ItemPath); Invalidate(); }
                    return;
                }
                if ((ctrl || shift) && eligible)
                {
                    if (shift) SelectItemRange(h.ItemPath);
                    else ToggleItemSelection(h.ItemPath);
                    Invalidate();
                    return;
                }
                if (itemSel.Count > 0)
                {
                    ClearItemSelection();
                    Invalidate();
                }
            }
            if (h.Kind == "tag" && !string.IsNullOrEmpty(h.TagKey)) { ActivateTag(h.TagKey); return; }
            if (h.Act != null) { try { h.Act(); } catch { } Invalidate(); return; }
            return;
        }
        if (itemMultiMode || itemSel.Count > 0) { ClearItemSelection(); Invalidate(); return; }
        // 顶栏空白：延迟等双击判定；单击仍切换「保持展开」图钉，双击立即收起
        if (expanded && InHeaderBlank(e.Location))
        {
            headerClickPending = true;
            headerClickPt = e.Location;
            try
            {
                headerClickTimer.Stop();
                headerClickTimer.Interval = Math.Max(200, SystemInformation.DoubleClickTime);
                headerClickTimer.Start();
            }
            catch { }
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
            bool blocked = IslandMsgs.BlockedByIntranet(k);
            ToolStripMenuItem it = CheckItem(I18n.T("islandSrc_" + k), !blocked && IslandMsgs.Configured(k), delegate { IslandMsgs.Toggle(k); });
            it.Enabled = !blocked;
            src.DropDownItems.Add(it);
        }
        src.DropDownOpening += delegate
        {
            for (int i = 0; i < src.DropDownItems.Count && i < IslandMsgs.Order.Length; i++)
            {
                ToolStripMenuItem mi = src.DropDownItems[i] as ToolStripMenuItem;
                bool blocked = IslandMsgs.BlockedByIntranet(IslandMsgs.Order[i]);
                if (mi != null) { mi.Enabled = !blocked; mi.Checked = !blocked && IslandMsgs.Configured(IslandMsgs.Order[i]); }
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
        ToolStripMenuItem wxItem = (ToolStripMenuItem)cm.Items[cm.Items.Count - 1];
        wxItem.Enabled = AppData.WeatherEnabled && !AppData.IntranetMode;
        cm.Opening += delegate { wxItem.Enabled = AppData.WeatherEnabled && !AppData.IntranetMode; };
        cm.Items.Add(new ToolStripMenuItem(I18n.T("musicTitle"), null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenMusic(); }));
        cm.Items.Add(new ToolStripMenuItem(I18n.T("eventTitle"), null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenEvents(); }));
        cm.Items.Add(new ToolStripMenuItem(I18n.T("pageBox"), null, delegate { if (TrayApp.Current != null) TrayApp.Current.OpenBox(); }));
        cm.Items.Add(new ToolStripMenuItem(I18n.T("pageChuanshu"), null, delegate { try { ChuanShu.Open(); } catch { } }));
        cm.Items.Add(new ToolStripSeparator());
        cm.Items.Add(new ToolStripMenuItem(I18n.T("islandResetPos"), null, delegate { SetAnchor("tc", true); AppData.IslandScale = 100; AppData.SaveSettings(); Relayout(); }));
        return cm;
    }

    ContextMenuStrip BuildTagMenu(string key)
    {
        IslandGrids.Tag tag = null;
        if (tagsCache != null) foreach (IslandGrids.Tag t in tagsCache) if (t.Key == key) { tag = t; break; }
        if (tag == null) return null;
        ContextMenuStrip cm = new ContextMenuStrip();
        Ui.StyleMenu(cm);
        cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagIconTitle"), null, delegate { ShowTagIconPicker(tag); }));
        if (!tag.Fixed)
        {
            GridCfg g = tag.Cfg;
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagAddProgram"), null, delegate { AddProgramsToTag(g); }));
            ToolStripMenuItem rm = new ToolStripMenuItem(I18n.T("islandTagRemoveProgram"));
            List<IslandGrids.Item> cur = IslandGrids.Items(tag.Key);
            if (cur.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem(I18n.T("islandTagRemoveProgramEmpty"));
                none.Enabled = false;
                rm.DropDownItems.Add(none);
            }
            else
            {
                foreach (IslandGrids.Item it in cur)
                {
                    IslandGrids.Item pick = it;
                    GridCfg gg = g;
                    string label = string.IsNullOrEmpty(pick.Label) ? pick.Name : pick.Label;
                    if (label.Length > 16) label = label.Substring(0, 15) + "…";
                    rm.DropDownItems.Add(new ToolStripMenuItem(label, null, delegate
                    {
                        IslandGrids.RemoveItem(gg, pick.Path);
                        RefreshAll(true);
                    }));
                }
            }
            cm.Items.Add(rm);
        }
        cm.Items.Add(new ToolStripSeparator());
        if (tag.Fixed)
        {
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandDeskRefresh"), null, delegate
            {
                if (AppData.IslandActiveTag != IslandGrids.DeskKey) { AppData.IslandActiveTag = IslandGrids.DeskKey; AppData.SaveSettings(); }
                RefreshDeskTag();
            }));
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagShowInExplorer"), null, delegate { AppData.OpenDesktopInExplorer(); }));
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
            // 自定义标签里的程序/文件/文件夹实际存放于标签目录，打开所在文件夹即可在资源管理器中查看
            cm.Items.Add(new ToolStripMenuItem(I18n.T("islandTagShowInExplorer"), null, delegate
            {
                try { IslandGrids.Open(AppData.GridDir(g)); } catch { }
            }));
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
        return cm;
    }

    void ShowTagMenu(string key)
    {
        ContextMenuStrip cm = BuildTagMenu(key);
        if (cm == null) return;
        cm.Show(this, PointToClient(Cursor.Position));
    }

    void AddProgramsToTag(GridCfg g)
    {
        if (g == null) return;
        using (OpenFileDialog dlg = new OpenFileDialog())
        {
            dlg.Title = I18n.F("islandTagAddProgramTitle", IslandGrids.TagTitle(g));
            dlg.Filter = I18n.T("islandTagAddProgramFilter");
            dlg.Multiselect = true;
            dlg.CheckFileExists = true;
            dlg.RestoreDirectory = true;
            try { dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } catch { }
            bool wasModal = modalOpen;
            modalOpen = true;
            try
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                IslandGrids.AddPrograms(g, dlg.FileNames);
                RefreshAll(true);
            }
            finally { modalOpen = wasModal; }
        }
    }

    public string[] CanvasMenuTextsForProbe()
    {
        List<string> l = new List<string>();
        using (ContextMenuStrip cm = BuildMenu())
            foreach (ToolStripItem it in cm.Items) l.Add(it.Text ?? "");
        return l.ToArray();
    }

    public string[] TagMenuTextsForProbe(string key)
    {
        List<string> l = new List<string>();
        using (ContextMenuStrip cm = BuildTagMenu(key))
        {
            if (cm == null) return l.ToArray();
            foreach (ToolStripItem it in cm.Items) l.Add(it.Text ?? "");
        }
        return l.ToArray();
    }

    // 文档标签一键刷新：重新扫描桌面全部文件/文件夹并收进灵动岛文档；新增项一并纳入隐藏与退出恢复管理
    void RefreshDeskTag()
    {
        try { AppData.CollectDesktopItems(); } catch { }
        tagsAt = DateTime.MinValue;
        itemsAt = DateTime.MinValue;
        RefreshAll(true);
    }

    void ShowTagIconPicker(IslandGrids.Tag tag)
{
    if (tag == null) return;
    string cur = IslandTagIcons.Get(tag.Title, tag.Key);
    using (TagIconPicker dlg = new TagIconPicker(cur))
    {
        dlg.Picked += delegate(string icon)
        {
            if (string.IsNullOrEmpty(icon)) return;
            IslandTagIcons.Set(tag.Key, icon);
            RefreshAll(true);
        };
        Point p = PointToScreen(new Point(S(RailW) + S(12), S(38)));
        Rectangle wa = Screen.FromPoint(p).WorkingArea;
        int x = Math.Max(wa.Left + 8, Math.Min(wa.Right - dlg.Width - 8, p.X));
        int y = Math.Max(wa.Top + 8, Math.Min(wa.Bottom - dlg.Height - 8, p.Y));
        dlg.Location = new Point(x, y);
        try { dlg.ShowDialog(this); } catch { }
    }
}

ContextMenuStrip BuildItemMenu(HitItem h)
    {
        ContextMenuStrip cm = new ContextMenuStrip();
        Ui.StyleMenu(cm);
        if (h == null || string.IsNullOrEmpty(h.ItemPath)) return cm;
        string path = h.ItemPath;
        bool eligible = !progDeleteMode && IslandGrids.CanDragOutFile(path, h.ItemIsDir);
        List<string> sendPaths = null;
        if (eligible)
        {
            List<string> sel = SelectedItemPaths();
            if (sel.Count > 0 && (itemSel.Contains(path) || itemMultiMode)) sendPaths = sel;
            else { sendPaths = new List<string>(); sendPaths.Add(path); }
        }
        if (sendPaths != null && sendPaths.Count > 0)
        {
            List<string> captured = new List<string>(sendPaths);
            string label = captured.Count > 1
                ? I18n.F("islandItemCopyFmt", captured.Count)
                : I18n.T("islandItemCopy");
            cm.Items.Add(new ToolStripMenuItem(label, null, delegate
            {
                List<string> now = new List<string>(captured);
                ClearItemSelection();
                Invalidate();
                CopyFilesForPaste(now);
            }));
            if (itemMultiMode || (itemSel.Contains(path) && ItemSelCount() > 1))
                cm.Items.Add(new ToolStripMenuItem(I18n.T("islandItemCancelMulti"), null, delegate { ClearItemSelection(); Invalidate(); }));
            else
                cm.Items.Add(new ToolStripMenuItem(I18n.T("islandItemMultiSelect"), null, delegate { EnterItemMulti(path); }));
            cm.Items.Add(new ToolStripSeparator());
        }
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
        return cm;
    }

    HitItem HitItemForPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        foreach (HitItem h in hits)
            if (h != null && h.Kind == "item" && string.Equals(h.ItemPath ?? "", path, StringComparison.OrdinalIgnoreCase)) return h;
        return null;
    }

    public string[] SelectedPathsForProbe()
    {
        return SelectedItemPaths().ToArray();
    }

    public bool ItemMultiModeForProbe { get { return itemMultiMode; } }

    public Rectangle ItemRectForProbe(string path)
    {
        HitItem h = HitItemForPath(path);
        return h != null ? h.R : Rectangle.Empty;
    }

    public void SelectItemsForProbe(string[] paths)
    {
        ClearProgramDelete();
        ClearItemSelection();
        itemMultiMode = true;
        if (paths == null) return;
        foreach (string p in paths)
        {
            if (string.IsNullOrEmpty(p)) continue;
            bool isDir = Directory.Exists(p);
            if (IslandGrids.CanDragOutFile(p, isDir))
            {
                itemSel.Add(p);
                if (itemSelAnchor == null) itemSelAnchor = p;
            }
        }
        Invalidate();
    }

    public string[] ItemMenuTextsForProbe(string path)
    {
        List<string> l = new List<string>();
        HitItem h = HitItemForPath(path);
        if (h == null) return l.ToArray();
        using (ContextMenuStrip cm = BuildItemMenu(h))
            foreach (ToolStripItem it in cm.Items) l.Add(it.Text ?? "");
        return l.ToArray();
    }

    
    public bool TriggerItemMenuForProbe(string path, string textContains)
    {
        HitItem h = HitItemForPath(path);
        if (h == null) return false;
        using (ContextMenuStrip cm = BuildItemMenu(h))
        {
            foreach (ToolStripItem it in cm.Items)
            {
                if (it == null) continue;
                string t = it.Text ?? "";
                if (textContains != null && t.IndexOf(textContains, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ToolStripMenuItem mi = it as ToolStripMenuItem;
                    // 带子菜单的父项只作为分组标题，不能直接 PerformClick；继续在子项里找
                    if (mi == null || mi.DropDownItems.Count == 0)
                    {
                        it.PerformClick();
                        return true;
                    }
                }
                ToolStripMenuItem parent = it as ToolStripMenuItem;
                if (parent != null && parent.DropDownItems.Count > 0)
                {
                    foreach (ToolStripItem sub in parent.DropDownItems)
                    {
                        if (sub == null) continue;
                        string st = sub.Text ?? "";
                        if (textContains != null && st.IndexOf(textContains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        sub.PerformClick();
                        return true;
                    }
                }
            }
        }
        return false;
    }

    void ShowItemMenu(HitItem h)
    {
        if (h == null || string.IsNullOrEmpty(h.ItemPath)) return;
        ContextMenuStrip cm = BuildItemMenu(h);
        cm.Show(this, PointToClient(Cursor.Position));
    }

    public void SetAnchor(string a, bool save)
    {
        if (a != "tc" && a != "tl" && a != "tr" && a != "bc") a = "tc";
        AppData.IslandAnchor = a;
        if (save) AppData.SaveSettings();
        thin = false; avoidHold = true; avoidShift = Point.Empty;
        UpdateTargets();
        curW = targetW; curH = targetH;
        ApplySize();
        if (!expanded && !pinned) UpdateAvoidance();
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
        if (key == "chuanshu")
        {
            // 格格传书与主程序共用白鸽衔橄榄枝品牌 logo
            try
            {
                using (Bitmap logo = Ui.AppIconBitmap(Math.Max(1, (int)Math.Round(r.Width))))
                {
                    InterpolationMode oldI = g.InterpolationMode;
                    PixelOffsetMode oldP = g.PixelOffsetMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(logo, r.X, r.Y, r.Width, r.Height);
                    g.InterpolationMode = oldI;
                    g.PixelOffsetMode = oldP;
                }
                return;
            }
            catch { }
        }
        int rad = Math.Max(2, (int)Math.Round(r.Width * 0.27f));
        Color bg = Color.FromArgb(122, 90, 240);
        if (key == "wechat") bg = Color.FromArgb(7, 193, 96);
        else if (key == "ding") bg = Color.FromArgb(0, 137, 255);
        else if (key == "feishu") bg = Color.FromArgb(250, 252, 255);
        else if (key == "qq") bg = Color.FromArgb(250, 252, 255);
        else if (key == "wecom") bg = Color.FromArgb(43, 140, 245);
        else if (key == "todo") bg = Color.FromArgb(255, 158, 10);
        using (GraphicsPath gp = HubForm.RoundedPath(Rectangle.Round(r), rad))
        {
            using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
            if (key == "qq" || key == "feishu")
            {
                SmoothingMode oldB = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen ol = new Pen(Color.FromArgb(90, 130, 165, 190), Math.Max(1f, r.Width * 0.045f))) g.DrawPath(ol, gp);
                g.SmoothingMode = oldB;
            }
        }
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
            DrawFeishuLogo(g, r);
        }
        else if (key == "qq")
        {
            DrawQqPenguin(g, r);
        }
        else if (key == "wecom")
        {
            // 企业微信：蓝色圆角块 + 白色气泡环（左下带尾）+ 右下三色节点
            using (Pen p = new Pen(wh, Math.Max(1.2f, w * 0.115f)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                using (GraphicsPath bp = new GraphicsPath())
                {
                    bp.AddArc(x + w * 0.16f, y + h * 0.16f, w * 0.50f, h * 0.52f, 125, 265);
                    g.DrawPath(p, bp);
                }
            }
            using (SolidBrush tb = new SolidBrush(wh))
                g.FillPolygon(tb, new PointF[] { new PointF(x + w * 0.20f, y + h * 0.62f), new PointF(x + w * 0.16f, y + h * 0.80f), new PointF(x + w * 0.36f, y + h * 0.69f) });
            using (SolidBrush b = new SolidBrush(Color.FromArgb(124, 211, 33))) g.FillEllipse(b, x + w * 0.64f, y + h * 0.48f, w * 0.15f, h * 0.15f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 196, 0))) g.FillEllipse(b, x + w * 0.52f, y + h * 0.62f, w * 0.14f, h * 0.14f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 112, 67))) g.FillEllipse(b, x + w * 0.68f, y + h * 0.68f, w * 0.14f, h * 0.14f);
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

    // 飞书 logo：白底圆角块 + 青绿/亮蓝/深蓝三片羽翼
    static PointF FeishuPt(RectangleF s, float px, float py)
    {
        return new PointF(s.X + s.Width * (px / 256f), s.Y + s.Height * (py / 256f));
    }

    void DrawFeishuLogo(Graphics g, RectangleF r)
    {
        float inset = r.Width * 0.025f;
        RectangleF s = new RectangleF(r.X + inset, r.Y + inset, r.Width - inset * 2f, r.Height - inset * 2f);
        SmoothingMode oldSm = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (GraphicsPath tp = new GraphicsPath())
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(0, 214, 188)))
            {
                tp.StartFigure();
                tp.AddBezier(FeishuPt(s, 43, 2), FeishuPt(s, 80, 0), FeishuPt(s, 130, 0), FeishuPt(s, 158, 2));
                tp.AddBezier(FeishuPt(s, 158, 2), FeishuPt(s, 176, 25), FeishuPt(s, 194, 54), FeishuPt(s, 187, 78));
                tp.AddBezier(FeishuPt(s, 187, 78), FeishuPt(s, 178, 106), FeishuPt(s, 154, 122), FeishuPt(s, 132, 136));
                tp.AddBezier(FeishuPt(s, 132, 136), FeishuPt(s, 118, 108), FeishuPt(s, 76, 48), FeishuPt(s, 43, 2));
                tp.CloseFigure();
                g.FillPath(tb, tp);
            }
            using (GraphicsPath bp = new GraphicsPath())
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(51, 112, 255)))
            {
                bp.StartFigure();
                bp.AddLine(FeishuPt(s, 2, 76), FeishuPt(s, 2, 206));
                bp.AddBezier(FeishuPt(s, 2, 206), FeishuPt(s, 3, 222), FeishuPt(s, 16, 235), FeishuPt(s, 36, 241));
                bp.AddBezier(FeishuPt(s, 36, 241), FeishuPt(s, 58, 250), FeishuPt(s, 80, 253), FeishuPt(s, 98, 252));
                bp.AddBezier(FeishuPt(s, 98, 252), FeishuPt(s, 150, 250), FeishuPt(s, 190, 218), FeishuPt(s, 214, 174));
                bp.AddBezier(FeishuPt(s, 214, 174), FeishuPt(s, 175, 190), FeishuPt(s, 140, 184), FeishuPt(s, 124, 176));
                bp.AddBezier(FeishuPt(s, 124, 176), FeishuPt(s, 75, 160), FeishuPt(s, 30, 115), FeishuPt(s, 2, 76));
                bp.CloseFigure();
                g.FillPath(bb, bp);
            }
            using (GraphicsPath dp = new GraphicsPath())
            using (SolidBrush db = new SolidBrush(Color.FromArgb(19, 59, 154)))
            {
                dp.StartFigure();
                dp.AddBezier(FeishuPt(s, 104, 162), FeishuPt(s, 125, 136), FeishuPt(s, 160, 100), FeishuPt(s, 187, 80));
                dp.AddBezier(FeishuPt(s, 187, 80), FeishuPt(s, 206, 75), FeishuPt(s, 232, 76), FeishuPt(s, 248, 82));
                dp.AddBezier(FeishuPt(s, 248, 82), FeishuPt(s, 250, 105), FeishuPt(s, 222, 150), FeishuPt(s, 206, 176));
                dp.AddBezier(FeishuPt(s, 206, 176), FeishuPt(s, 180, 192), FeishuPt(s, 140, 188), FeishuPt(s, 104, 162));
                dp.CloseFigure();
                g.FillPath(db, dp);
            }
        }
        finally { g.SmoothingMode = oldSm; }
    }

    // QQ 企鹅头像：白底圆角方块 + 黑身白肚、红围巾、橙黄嘴脚，小尺寸也能认出是 QQ
    void DrawQqPenguin(Graphics g, RectangleF r)
    {
        float x = r.X, y = r.Y, w = r.Width, h = r.Height;
        Color black = Color.FromArgb(20, 22, 26);
        Color orange = Color.FromArgb(255, 168, 0);
        Color red = Color.FromArgb(238, 36, 42);
        using (SolidBrush bb = new SolidBrush(black))
        using (SolidBrush bw = new SolidBrush(Color.FromArgb(252, 253, 255)))
        using (SolidBrush bo = new SolidBrush(orange))
        using (SolidBrush br = new SolidBrush(red))
        {
            // 脚（在身体后面，露出底部）
            g.FillEllipse(bo, x + w * 0.20f, y + h * 0.865f, w * 0.28f, h * 0.085f);
            g.FillEllipse(bo, x + w * 0.52f, y + h * 0.865f, w * 0.28f, h * 0.085f);
            // 左右翅膀
            using (GraphicsPath lw = new GraphicsPath())
            {
                lw.AddBezier(x + w * 0.25f, y + h * 0.45f, x + w * 0.16f, y + h * 0.50f, x + w * 0.10f, y + h * 0.60f, x + w * 0.085f, y + h * 0.72f);
                lw.AddBezier(x + w * 0.085f, y + h * 0.72f, x + w * 0.09f, y + h * 0.76f, x + w * 0.15f, y + h * 0.73f, x + w * 0.21f, y + h * 0.62f);
                lw.CloseFigure();
                g.FillPath(bb, lw);
                using (GraphicsPath rw = new GraphicsPath())
                {
                    rw.AddBezier(x + w * 0.75f, y + h * 0.45f, x + w * 0.84f, y + h * 0.50f, x + w * 0.90f, y + h * 0.60f, x + w * 0.915f, y + h * 0.72f);
                    rw.AddBezier(x + w * 0.915f, y + h * 0.72f, x + w * 0.91f, y + h * 0.76f, x + w * 0.85f, y + h * 0.73f, x + w * 0.79f, y + h * 0.62f);
                    rw.CloseFigure();
                    g.FillPath(bb, rw);
                }
            }
            // 头和身体
            g.FillEllipse(bb, x + w * 0.19f, y + h * 0.32f, w * 0.62f, h * 0.57f);
            g.FillEllipse(bb, x + w * 0.30f, y + h * 0.075f, w * 0.40f, h * 0.42f);
            // 白肚皮
            g.FillEllipse(bw, x + w * 0.385f, y + h * 0.475f, w * 0.36f, h * 0.395f);
            // 眼睛（白眼白 + 黑眼珠）
            g.FillEllipse(bw, x + w * 0.345f, y + h * 0.185f, w * 0.105f, h * 0.135f);
            g.FillEllipse(bw, x + w * 0.55f, y + h * 0.185f, w * 0.105f, h * 0.135f);
            g.FillEllipse(bb, x + w * 0.393f, y + h * 0.245f, w * 0.05f, h * 0.065f);
            g.FillEllipse(bb, x + w * 0.558f, y + h * 0.245f, w * 0.05f, h * 0.065f);
            // 橙黄嘴
            g.FillEllipse(bo, x + w * 0.405f, y + h * 0.325f, w * 0.19f, h * 0.082f);
            using (SolidBrush bl = new SolidBrush(Color.FromArgb(255, 205, 70)))
                g.FillEllipse(bl, x + w * 0.44f, y + h * 0.336f, w * 0.12f, h * 0.03f);
            // 红围巾 + 垂下的围巾尾
            RectangleF band = new RectangleF(x + w * 0.225f, y + h * 0.408f, w * 0.55f, h * 0.105f);
            using (GraphicsPath bp = HubForm.RoundedPath(Rectangle.Round(band), Math.Max(1, (int)Math.Round(band.Height * 0.5f)))) g.FillPath(br, bp);
            RectangleF tail = new RectangleF(x + w * 0.315f, y + h * 0.475f, w * 0.115f, h * 0.235f);
            using (GraphicsPath tp = HubForm.RoundedPath(Rectangle.Round(tail), Math.Max(1, (int)Math.Round(tail.Width * 0.35f)))) g.FillPath(br, tp);
        }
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
        // 统一消息入口：最新消息来源图标 + 未读总数；图标 1Hz 呼吸闪烁；点击展开并进入消息中心
        IslandMsgs.Src newest = IslandMsgs.NewestSrc(ms);
        int total2 = IslandMsgs.TotalCount(ms);
        string totalTxt = IslandMsgs.CountText(total2);
        bool pulse = (msgTick % 2 == 0);
        using (Font fm = F(12.5f, FontStyle.Bold))
        {
            float ic = S(20), gap2 = S(5);
            float tw = MW(g, totalTxt, fm);
            float totalW = ic + gap2 + tw;
            float x2 = rx + (rw - totalW) / 2f;
            RectangleF ir = new RectangleF(x2, cy - ic / 2f, ic, ic);
            if (newest != null && pulse)
            {
                RectangleF gr = RectangleF.Inflate(ir, Sf(2.4f), Sf(2.4f));
                using (GraphicsPath gp = HubForm.RoundedPath(Rectangle.Round(gr), Math.Max(3, (int)Math.Round(gr.Width * 0.32f))))
                using (Pen pen = new Pen(Color.FromArgb(220, pal.Accent), Math.Max(1f, Sf(1.4f)))) g.DrawPath(pen, gp);
            }
            if (newest != null) DrawMsgIcon(g, newest.Key, ir);
            Txt(g, totalTxt, fm, pulse ? pal.Accent : pal.Text, x2 + ic + gap2, cy - fm.GetHeight() / 2f + S(0.5f));
        }
        AddHit(new Rectangle((int)Math.Floor(rx), r.Y, (int)Math.Ceiling(rw), r.Height), "msgentry", delegate { OpenMsgCenter(); });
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

// ---- 展开态：左栏独立强调色竖条 + 中性图标槽；顶部纯图标标签；方格页 Tab 整页翻；音乐/待办/天气岛内页 ----
    void DrawTagIconButton(Graphics g, IslandGrids.Tag t, Rectangle r, bool on, IslandPalette.Spec pal)
    {
        if (on)
        {
            int gap = Math.Max(1, S(2));
            Rectangle outer = Rectangle.Inflate(r, gap * 2, gap * 2);
            Rectangle inner = Rectangle.Inflate(r, gap, gap);
            using (GraphicsPath ring = new GraphicsPath(FillMode.Alternate))
            {
                using (GraphicsPath op = HubForm.RoundedPath(outer, S(8) + gap * 2))
                using (GraphicsPath ip = HubForm.RoundedPath(inner, S(8) + gap))
                {
                    ring.AddPath(op, false);
                    ring.AddPath(ip, false);
                }
                using (SolidBrush b = new SolidBrush(pal.Accent)) g.FillPath(b, ring);
            }
        }
        IslandIcons.DrawTagTile(g, IslandTagIcons.Get(t.Title, t.Key), r);
    }

    void DrawTagAddButton(Graphics g, Rectangle r, IslandPalette.Spec pal)
    {
        using (GraphicsPath gp = HubForm.RoundedPath(r, S(8)))
        {
            bool light = IsLightColor(pal.Bg1);
            using (SolidBrush b = new SolidBrush(light ? Color.FromArgb(20, pal.Text) : Color.FromArgb(12, 255, 255, 255)))
                g.FillPath(b, gp);
            using (Pen pen = new Pen(Color.FromArgb(145, pal.Sub), Math.Max(1f, Sf(1.2f))))
            {
                pen.DashStyle = DashStyle.Dash;
                g.DrawPath(pen, gp);
            }
        }
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, len = Sf(10);
        using (Pen p = new Pen(pal.Sub, Math.Max(1.3f, Sf(1.6f))))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
            g.DrawLine(p, cx - len / 2f, cy, cx + len / 2f, cy);
            g.DrawLine(p, cx, cy - len / 2f, cx, cy + len / 2f);
        }
    }

    // 文档标签顶栏工具：7 个文件类型小图标（单选，再次点击当前类型回「全部」）+ 打开格格搜索；程序由独立页签管理，不在此列
    void DrawDeskTools(Graphics g, int x, int top, int tagH, IslandPalette.Spec pal, Point mp)
    {
        int chipsW = DeskTypeKeys.Length * S(DeskTypeSz) + (DeskTypeKeys.Length - 1) * S(DeskTypeGap);
        int fy = top + (tagH - S(DeskTypeSz)) / 2;
        int cx = x;
        for (int i = 0; i < DeskTypeKeys.Length; i++)
        {
            string cat = DeskTypeKeys[i];
            Rectangle cr = new Rectangle(cx, fy, S(DeskTypeSz), S(DeskTypeSz));
            bool on = deskTypeFilter == cat;
            bool hov = cr.Contains(mp);
            DrawDeskTypeChip(g, cat, cr, on, hov, pal);
            deskTypeSlots[cat] = cr;
            string c2 = cat;
            AddHit(Rectangle.Inflate(cr, S(1), S(1)), "desktype:" + cat, delegate { SetDeskTypeFilter(c2); });
            cx += S(DeskTypeSz) + S(DeskTypeGap);
        }
        int sx = x + chipsW + S(DeskToolGap);
        int sz = S(DeskSearchSz);
        Rectangle sr = new Rectangle(sx, top + (tagH - sz) / 2, sz, sz);
        DrawDeskSearchButton(g, sr, pal, sr.Contains(mp));
        deskSearchSlot = sr;
        AddHit(Rectangle.Inflate(sr, S(1), S(1)), "desksearch", delegate
        {
            try
            {
                if (DeskSearchJumpForProbe != null) DeskSearchJumpForProbe();
                else if (TrayApp.Current != null) TrayApp.Current.Search();
            }
            catch { }
        });
    }

    void DrawDeskTypeChip(Graphics g, string cat, Rectangle r, bool on, bool hov, IslandPalette.Spec pal)
    {
        bool light = IsLightColor(pal.Bg1);
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            Color bg, bd, fg;
            if (on) { bg = pal.Accent; bd = pal.Accent; fg = pal.OnAccent; }
            else if (hov) { bg = pal.TileH; bd = Color.FromArgb(light ? 125 : 140, pal.Accent); fg = pal.Text; }
            else { bg = Color.FromArgb(light ? 18 : 16, pal.Text); bd = Color.FromArgb(light ? 34 : 32, pal.Text); fg = pal.Sub; }
            using (GraphicsPath gp = HubForm.RoundedPath(r, S(7)))
            {
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
                using (Pen p = new Pen(bd, Math.Max(1f, Sf(1f)))) g.DrawPath(p, gp);
            }
            float pad = r.Width * 0.235f;
            RectangleF gr = new RectangleF(r.X + pad, r.Y + pad, r.Width - pad * 2f, r.Height - pad * 2f);
            DrawDeskTypeGlyph(g, cat, gr, fg, Math.Max(1.2f, Sf(1.45f)));
        }
        finally { g.SmoothingMode = old; }
    }

    void DrawDeskSearchButton(Graphics g, Rectangle r, IslandPalette.Spec pal, bool hov)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (GraphicsPath gp = HubForm.RoundedPath(r, S(8)))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(hov ? 40 : 22, pal.Accent))) g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(hov ? 185 : 95, pal.Accent), Math.Max(1f, Sf(1.1f)))) g.DrawPath(p, gp);
            }
            float pad = r.Width * 0.245f;
            RectangleF gr = new RectangleF(r.X + pad, r.Y + pad, r.Width - pad * 2f, r.Height - pad * 2f);
            DrawDeskTypeGlyph(g, "search", gr, hov ? MixColor(pal.Accent, pal.Text, lightMix(pal)) : pal.Accent, Math.Max(1.3f, Sf(1.65f)));
        }
        finally { g.SmoothingMode = old; }
    }

    static float lightMix(IslandPalette.Spec pal) { return IsLightColor(pal.Bg1) ? 0.35f : 0.12f; }

    void DrawDeskTypeGlyph(Graphics g, string cat, RectangleF r, Color col, float sw)
    {
        float x = r.X, y = r.Y, w = r.Width, h = r.Height;
        using (Pen p = new Pen(col, sw))
        using (SolidBrush b = new SolidBrush(col))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
            if (cat == "all")
            {
                float q = w * 0.36f, gp = w * 0.20f;
                float ox = x + (w - (q * 2f + gp)) / 2f, oy = y + (h - (q * 2f + gp)) / 2f;
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        RectangleF qr = new RectangleF(ox + i * (q + gp), oy + j * (q + gp), q, q);
                        using (GraphicsPath qp = HubForm.RoundedPath(Rectangle.Round(qr), Math.Max(1, S(1)))) g.FillPath(b, qp);
                    }
            }
            else if (cat == "folder")
            {
                using (GraphicsPath fp = new GraphicsPath())
                {
                    fp.AddLines(new PointF[] {
                        new PointF(x + w * 0.06f, y + h * 0.24f), new PointF(x + w * 0.36f, y + h * 0.24f),
                        new PointF(x + w * 0.47f, y + h * 0.38f), new PointF(x + w * 0.94f, y + h * 0.38f),
                        new PointF(x + w * 0.94f, y + h * 0.88f), new PointF(x + w * 0.06f, y + h * 0.88f) });
                    fp.CloseFigure();
                    g.FillPath(b, fp);
                }
            }
            else if (cat == "doc")
            {
                g.DrawPolygon(p, new PointF[] {
                    new PointF(x + w * 0.18f, y + h * 0.06f), new PointF(x + w * 0.58f, y + h * 0.06f),
                    new PointF(x + w * 0.84f, y + h * 0.32f), new PointF(x + w * 0.84f, y + h * 0.94f),
                    new PointF(x + w * 0.18f, y + h * 0.94f) });
                g.DrawLines(p, new PointF[] {
                    new PointF(x + w * 0.58f, y + h * 0.06f), new PointF(x + w * 0.58f, y + h * 0.32f),
                    new PointF(x + w * 0.84f, y + h * 0.32f) });
                g.DrawLine(p, x + w * 0.34f, y + h * 0.56f, x + w * 0.68f, y + h * 0.56f);
                g.DrawLine(p, x + w * 0.34f, y + h * 0.72f, x + w * 0.62f, y + h * 0.72f);
            }
            else if (cat == "image")
            {
                using (GraphicsPath ip = HubForm.RoundedPath(Rectangle.Round(new RectangleF(x + w * 0.06f, y + h * 0.14f, w * 0.88f, h * 0.72f)), Math.Max(1, S(2))))
                    g.DrawPath(p, ip);
                float d = w * 0.16f;
                g.FillEllipse(b, x + w * 0.64f, y + h * 0.27f, d, d);
                g.DrawLines(p, new PointF[] {
                    new PointF(x + w * 0.16f, y + h * 0.76f), new PointF(x + w * 0.38f, y + h * 0.48f),
                    new PointF(x + w * 0.54f, y + h * 0.67f), new PointF(x + w * 0.66f, y + h * 0.57f),
                    new PointF(x + w * 0.85f, y + h * 0.76f) });
            }
            else if (cat == "video")
            {
                using (GraphicsPath vp = HubForm.RoundedPath(Rectangle.Round(new RectangleF(x + w * 0.05f, y + h * 0.18f, w * 0.90f, h * 0.64f)), Math.Max(1, S(2))))
                    g.DrawPath(p, vp);
                g.FillPolygon(b, new PointF[] {
                    new PointF(x + w * 0.41f, y + h * 0.34f), new PointF(x + w * 0.41f, y + h * 0.66f),
                    new PointF(x + w * 0.68f, y + h * 0.50f) });
            }
            else if (cat == "audio")
            {
                float hw = w * 0.28f, hh = h * 0.19f;
                g.FillEllipse(b, x + w * 0.14f, y + h * 0.68f, hw, hh);
                g.FillEllipse(b, x + w * 0.54f, y + h * 0.56f, hw, hh);
                g.DrawLine(p, x + w * 0.41f, y + h * 0.76f, x + w * 0.41f, y + h * 0.18f);
                g.DrawLine(p, x + w * 0.81f, y + h * 0.64f, x + w * 0.81f, y + h * 0.08f);
                g.DrawLine(p, x + w * 0.41f, y + h * 0.18f, x + w * 0.81f, y + h * 0.08f);
            }
            else if (cat == "archive")
            {
                using (GraphicsPath ap = HubForm.RoundedPath(Rectangle.Round(new RectangleF(x + w * 0.10f, y + h * 0.32f, w * 0.80f, h * 0.58f)), Math.Max(1, S(2))))
                    g.DrawPath(p, ap);
                g.DrawLine(p, x + w * 0.04f, y + h * 0.24f, x + w * 0.96f, y + h * 0.24f);
                g.DrawLine(p, x + w * 0.50f, y + h * 0.32f, x + w * 0.50f, y + h * 0.52f);
            }
            else
            {
                float cx = x + w * 0.42f, cy = y + h * 0.42f, rad = w * 0.28f;
                g.DrawEllipse(p, cx - rad, cy - rad, rad * 2f, rad * 2f);
                g.DrawLine(p, cx + rad * 0.74f, cy + rad * 0.74f, x + w * 0.93f, y + h * 0.93f);
            }
        }
    }

    // 文档页签右下角刷新按钮：小号轻量圆形按钮（强调色调淡 + 细线图标），不再用厚重实心圆
    void DrawDeskRefreshButton(Graphics g, Rectangle r, IslandPalette.Spec pal, bool hov)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            // 柔和强调色底：默认很淡，悬停时略加深，保持配色统一但不抢眼
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(hov ? 44 : 20, pal.Accent)))
                g.FillEllipse(bg, r);
            using (Pen ring = new Pen(Color.FromArgb(hov ? 135 : 72, pal.Accent), Math.Max(1f, Sf(1f))))
                g.DrawEllipse(ring, Rectangle.Inflate(r, -1, -1));

            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float rad = Sf(5.9f);
            float sw = Math.Max(1.25f, Sf(1.45f));
            Color ic = hov ? MixColor(pal.Accent, Color.White, 0.16f) : pal.Accent;
            using (Pen p = new Pen(ic, sw))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, cx - rad, cy - rad, rad * 2f, rad * 2f, -35f, 272f);
            }
            // 实心小三角箭头：比粗胳膊折线更干净，小尺寸下也清晰
            double a = 237.0 * Math.PI / 180.0;
            float ex = cx + rad * (float)Math.Cos(a), ey = cy + rad * (float)Math.Sin(a);
            float tx = -(float)Math.Sin(a), ty = (float)Math.Cos(a);
            float nx = -ty, ny = tx;
            float tipLen = Sf(2.1f), baseBack = Sf(0.4f), wing = Sf(2.25f);
            PointF tip = new PointF(ex + tx * tipLen, ey + ty * tipLen);
            PointF b0 = new PointF(ex - tx * baseBack + nx * wing, ey - ty * baseBack + ny * wing);
            PointF b1 = new PointF(ex - tx * baseBack - nx * wing, ey - ty * baseBack - ny * wing);
            using (SolidBrush ab = new SolidBrush(ic))
                g.FillPolygon(ab, new PointF[] { tip, b0, b1 });
        }
        finally { g.SmoothingMode = old; }
    }

    // 程序页签右侧圆形操作按钮（+ 添加 / - 批量删除；删除模式下变为 ✓ 确认 / × 取消）
    void DrawProgramSideButton(Graphics g, Rectangle r, string glyph, IslandPalette.Spec pal, bool hov, bool enabled)
    {
        bool light = IsLightColor(pal.Bg1);
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            Color tint = glyph == "minus" ? Color.FromArgb(224, 82, 82) : pal.Accent;
            Color bg, bd, fg;
            if (!enabled)
            {
                bg = light ? Color.FromArgb(10, pal.Text) : Color.FromArgb(10, 255, 255, 255);
                bd = light ? Color.FromArgb(22, pal.Text) : Color.FromArgb(22, 255, 255, 255);
                fg = Color.FromArgb(95, pal.Sub);
            }
            else if (glyph == "ok")
            {
                bg = hov ? MixColor(pal.Accent, Color.White, 0.12f) : pal.Accent;
                bd = bg;
                fg = pal.OnAccent;
            }
            else if (glyph == "x")
            {
                bg = hov ? pal.TileH : pal.Tile;
                bd = hov ? Color.FromArgb(155, pal.Accent) : (light ? Color.FromArgb(28, pal.Text) : Color.FromArgb(28, 255, 255, 255));
                fg = hov ? pal.Accent : pal.Text;
            }
            else
            {
                bg = Color.FromArgb(hov ? (light ? 56 : 64) : (light ? 24 : 30), tint);
                bd = Color.FromArgb(hov ? 180 : 88, tint);
                fg = hov ? MixColor(tint, light ? Color.Black : Color.White, light ? 0.10f : 0.18f) : tint;
            }
            using (SolidBrush b = new SolidBrush(bg)) g.FillEllipse(b, r);
            using (Pen p = new Pen(bd, Math.Max(1f, Sf(1.1f)))) g.DrawEllipse(p, Rectangle.Inflate(r, -1, -1));
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float len = Sf(4.6f);
            float sw = Math.Max(1.5f, Sf(1.8f));
            using (Pen ip = new Pen(fg, sw))
            {
                ip.StartCap = LineCap.Round; ip.EndCap = LineCap.Round; ip.LineJoin = LineJoin.Round;
                if (glyph == "plus")
                {
                    g.DrawLine(ip, cx - len, cy, cx + len, cy);
                    g.DrawLine(ip, cx, cy - len, cx, cy + len);
                }
                else if (glyph == "minus") g.DrawLine(ip, cx - len, cy, cx + len, cy);
                else if (glyph == "ok")
                {
                    g.DrawLines(ip, new PointF[] {
                        new PointF(cx - len, cy + Sf(0.3f)),
                        new PointF(cx - Sf(1.3f), cy + len - Sf(0.8f)),
                        new PointF(cx + len, cy - len + Sf(0.6f)) });
                }
                else
                {
                    float d = Sf(3.6f);
                    g.DrawLine(ip, cx - d, cy - d, cx + d, cy + d);
                    g.DrawLine(ip, cx + d, cy - d, cx - d, cy + d);
                }
            }
        }
        finally { g.SmoothingMode = old; }
    }

    // 批量退回桌面模式：顶栏右侧显示「点选图标 / 已选 N 项」状态胶囊
    void DrawProgramDeletePill(Graphics g, int right, int top, int maxW, IslandPalette.Spec pal)
    {
        int sel = ProgramDeleteSelectedCount();
        string txt = sel > 0 ? I18n.F("islandProgDeleteSelFmt", sel) : I18n.T("islandProgDeleteHint");
        bool light = IsLightColor(pal.Bg1);
        using (Font f = F(10.5f, FontStyle.Bold))
        {
            float tw = MW(g, txt, f);
            int w = Math.Min(maxW, (int)Math.Ceiling(tw) + S(20));
            int h = S(26);
            Rectangle cr = new Rectangle(right - w, top + S(2), w, h);
            using (GraphicsPath gp = HubForm.RoundedPath(cr, h / 2))
            {
                using (SolidBrush b = new SolidBrush(light ? MixColor(pal.Bg1, pal.Accent, 0.14f) : Color.FromArgb(42, pal.Accent)))
                    g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(150, pal.Accent), Math.Max(1f, Sf(1.1f))))
                    g.DrawPath(p, gp);
            }
            string show = ClipToWidth(g, txt, f, w - S(12));
            float sw = MW(g, show, f);
            Color tc = light ? MixColor(pal.Accent, pal.Text, 0.25f) : MixColor(pal.Accent, Color.White, 0.55f);
            Txt(g, show, f, tc, cr.X + (cr.Width - sw) / 2f, cr.Y + (cr.Height - f.GetHeight()) / 2f + S(0.5f));
        }
    }

    void DrawTipBox(Graphics g, string s, Rectangle anchor, IslandPalette.Spec pal)
    {
        using (Font f = F(10.5f, FontStyle.Regular))
        {
            float tw = MW(g, s, f);
            int w = (int)Math.Ceiling(tw) + S(16), h = S(24);
            int x = anchor.X + anchor.Width / 2 - w / 2;
            int y = anchor.Bottom + S(8);
            // 锚点贴近底部（如文档页右下角刷新按钮）时，提示框改到按钮上方，避免超出面板
            if (y + h > Math.Max(1, Height) - S(6)) y = anchor.Top - S(8) - h;
            x = Math.Max(S(8), Math.Min(S(ExpW) - S(8) - w, x));
            Rectangle box = new Rectangle(x, y, w, h);
            bool light = IsLightColor(pal.Bg1);
            Color bg = light ? Color.White : MixColor(pal.Bg2, Color.Black, 0.20f);
            Color bd = MixColor(bg, pal.Text, 0.16f);
            using (GraphicsPath bp = HubForm.RoundedPath(box, S(8)))
            {
                using (SolidBrush sb = new SolidBrush(bg)) g.FillPath(sb, bp);
                using (Pen p = new Pen(bd, Math.Max(1f, Sf(1f)))) g.DrawPath(p, bp);
            }
            Txt(g, s, f, pal.Text, box.X + (box.Width - tw) / 2f, box.Y + (box.Height - f.GetHeight()) / 2f + S(0.5f));
        }
    }

    void DrawTagTip(Graphics g, IslandGrids.Tag t, Rectangle tagRect, IslandPalette.Spec pal)
    {
        if (t == null) return;
        DrawTipBox(g, t.Title + " · " + I18n.F("islandTagCountFmt", t.Count), tagRect, pal);
    }

    // 1 排 / 2 排切换（顶部最右）
    void DrawRowsSwitch(Graphics g, Rectangle r, bool two, IslandPalette.Spec pal)
    {
        bool light = IsLightColor(pal.Bg1);
        Color bg = light ? Color.FromArgb(16, pal.Text) : Color.FromArgb(14, 255, 255, 255);
        Color bd = light ? Color.FromArgb(24, pal.Text) : Color.FromArgb(20, 255, 255, 255);
        using (GraphicsPath gp = HubForm.RoundedPath(r, S(9)))
        {
            using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
            using (Pen p = new Pen(bd, Math.Max(1f, Sf(1f)))) g.DrawPath(p, gp);
        }
        int pad = S(2), segW = (r.Width - pad * 2 - S(2)) / 2, segH = r.Height - pad * 2;
        for (int i = 0; i < 2; i++)
        {
            bool on = (i == 1) == two;
            Rectangle sr = new Rectangle(r.X + pad + i * (segW + S(2)), r.Y + pad, segW, segH);
            if (on)
            {
                using (GraphicsPath sp = HubForm.RoundedPath(sr, S(7)))
                using (SolidBrush sb = new SolidBrush(light ? Color.White : Color.FromArgb(36, 255, 255, 255))) g.FillPath(sb, sp);
            }
            Color ic = on ? (light ? pal.Accent : Color.White) : pal.Sub;
            float q = Sf(4.2f), gapq = Sf(2.2f);
            float tot = q * 2 + gapq;
            float ox = sr.X + (sr.Width - tot) / 2f, oy = sr.Y + (sr.Height - tot) / 2f;
            using (SolidBrush qb = new SolidBrush(ic))
            {
                if (i == 0)
                {
                    // 单排：两个小方块并排
                    using (GraphicsPath q1 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(ox, oy + q / 2f, q, q)), Math.Max(1, S(1))))
                        g.FillPath(qb, q1);
                    using (GraphicsPath q2 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(ox + q + gapq, oy + q / 2f, q, q)), Math.Max(1, S(1))))
                        g.FillPath(qb, q2);
                }
                else
                {
                    // 双排：2×2 小方块
                    using (GraphicsPath q1 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(ox, oy, q, q)), Math.Max(1, S(1)))) g.FillPath(qb, q1);
                    using (GraphicsPath q2 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(ox + q + gapq, oy, q, q)), Math.Max(1, S(1)))) g.FillPath(qb, q2);
                    using (GraphicsPath q3 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(ox, oy + q + gapq, q, q)), Math.Max(1, S(1)))) g.FillPath(qb, q3);
                    using (GraphicsPath q4 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(ox + q + gapq, oy + q + gapq, q, q)), Math.Max(1, S(1)))) g.FillPath(qb, q4);
                }
            }
            int rows = i == 0 ? 1 : 2;
            AddHit(sr, "rows", delegate { SetRows(rows); });
        }
    }

    int MsgEntryW = 82;
    int MeasureMsgEntry(Graphics g, List<IslandMsgs.Src> ms, int max)
    {
        return ms != null && ms.Count > 0 ? S(MsgEntryW) : 0;
    }

    // 右上角统一消息入口：最新来源图标 + 未读总数；图标随 msgTick 1Hz 闪烁；点击打开统一消息中心
    void DrawMsgEntry(Graphics g, List<IslandMsgs.Src> ms, int right, int top, IslandPalette.Spec pal)
    {
        if (ms == null || ms.Count == 0) return;
        int w = S(MsgEntryW), h = S(26);
        Rectangle cr = new Rectangle(right - w, top + S(2), w, h);
        bool pulse = (msgTick % 2 == 0);
        using (GraphicsPath gp = HubForm.RoundedPath(cr, h / 2))
        {
            using (SolidBrush b = new SolidBrush(pal.Tile)) g.FillPath(b, gp);
            Color bd = pulse ? Color.FromArgb(150, pal.Accent) : (IsLightColor(pal.Bg1) ? Color.FromArgb(26, pal.Text) : Color.FromArgb(26, 255, 255, 255));
            using (Pen pen = new Pen(bd, Math.Max(1f, Sf(1f)))) g.DrawPath(pen, gp);
        }
        IslandMsgs.Src newest = IslandMsgs.NewestSrc(ms);
        string txt = IslandMsgs.CountText(IslandMsgs.TotalCount(ms));
        using (Font ft = F(12f, FontStyle.Bold))
        {
            float isz = S(18), gap = S(5);
            float tw = MW(g, txt, ft);
            float totalW = isz + gap + tw;
            float sx = cr.X + (cr.Width - totalW) / 2f;
            RectangleF ir = new RectangleF(sx, cr.Y + (cr.Height - isz) / 2f, isz, isz);
            if (newest != null && pulse)
            {
                RectangleF gr = RectangleF.Inflate(ir, Sf(2f), Sf(2f));
                using (GraphicsPath hp = HubForm.RoundedPath(Rectangle.Round(gr), Math.Max(3, (int)Math.Round(gr.Width * 0.32f))))
                using (Pen pen = new Pen(Color.FromArgb(210, pal.Accent), Math.Max(1f, Sf(1.3f)))) g.DrawPath(pen, hp);
            }
            if (newest != null) DrawMsgIcon(g, newest.Key, ir);
            Txt(g, txt, ft, pulse ? pal.Accent : pal.Text, sx + isz + gap, cr.Y + (cr.Height - ft.GetHeight()) / 2f + S(0.5f));
        }
        AddHit(cr, "msgentry", delegate { msgCenterOpen = true; UpdateTargets(); if (!animTimer.Enabled) animTimer.Start(); Invalidate(); });
    }

    // 统一消息中心（方格页子视图）：每个来源一张卡片，显示图标/未读数；最新消息来源的图标闪烁并带「最新」标记
    void PaintMsgCenterPage(Graphics g, Rectangle r, IslandPalette.Spec pal, int left, int right, int top)
    {
        List<IslandMsgs.Src> activeMs = IslandMsgs.Active();
        bool runningOnly = activeMs.Count == 0;
        List<IslandMsgs.Src> ms = runningOnly ? IslandMsgs.RunningSources() : activeMs;
        int total = IslandMsgs.TotalCount(ms);
        Point mp;
        try { mp = PointToClient(Cursor.Position); } catch { mp = new Point(-1, -1); }
        int cy = top + S(11);
        using (Font ft = F(13f, FontStyle.Bold))
        {
            string title = I18n.T("islandMsgCenter");
            float tw = MW(g, title, ft);
            Txt(g, title, ft, pal.Text, left + S(2), cy - ft.GetHeight() / 2f + S(0.5f));
            if (ms.Count > 0)
            {
                using (Font fs = F(10.5f, FontStyle.Regular))
                {
                    string sub = runningOnly ? I18n.F("islandMsgRunningFmt", ms.Count) : I18n.F("islandMsgCenterSubFmt", ms.Count, total);
                    Txt(g, sub, fs, pal.Sub, left + S(2) + tw + S(8), cy - fs.GetHeight() / 2f + S(1f));
                }
            }
        }
        bool light = IsLightColor(pal.Bg1);
        using (Font fp = F(10f, FontStyle.Regular))
        {
            string bt = I18n.T("islandMsgBack");
            float bw = MW(g, bt, fp);
            int w = (int)Math.Ceiling(bw) + S(20), h = S(21);
            Rectangle br = new Rectangle(right - S(32) - w, cy - h / 2, w, h);
            using (GraphicsPath gp = HubForm.RoundedPath(br, h / 2))
            {
                using (SolidBrush b = new SolidBrush(light ? Color.FromArgb(16, pal.Text) : Color.FromArgb(15, 255, 255, 255))) g.FillPath(b, gp);
                using (Pen pen = new Pen(light ? Color.FromArgb(24, pal.Text) : Color.FromArgb(22, 255, 255, 255), Math.Max(1f, Sf(1f)))) g.DrawPath(pen, gp);
            }
            Txt(g, bt, fp, pal.Sub, br.X + (br.Width - bw) / 2f, br.Y + (br.Height - fp.GetHeight()) / 2f + S(0.5f));
            AddHit(Rectangle.Inflate(br, S(3), S(3)), "msgback", delegate { msgCenterOpen = false; UpdateTargets(); if (!animTimer.Enabled) animTimer.Start(); Invalidate(); });
        }

        int bodyTop = top + S(34), bodyBottom = r.Bottom - S(15);
        if (ms.Count == 0)
        {
            using (Font fe = F(11.5f, FontStyle.Regular))
            {
                string es = I18n.T("islandMsgEmpty");
                float ew = MW(g, es, fe);
                Txt(g, es, fe, pal.Sub, left + (right - left - ew) / 2f, (bodyTop + bodyBottom) / 2f - fe.GetHeight() / 2f);
            }
            return;
        }
        IslandMsgs.Src newest = runningOnly ? null : IslandMsgs.NewestSrc(ms);
        bool pulse = (msgTick % 2 == 0);
        int cols = Math.Min(5, Math.Max(3, ms.Count)), gapX = S(9), gapY = S(8), cardH = S(62);
        int cardW = Math.Max(1, (right - left - (cols - 1) * gapX) / cols);
        int startY = bodyTop + S(2);
        Color cardBg = pal.Tile;
        Color cardBd = light ? Color.FromArgb(22, pal.Text) : Color.FromArgb(22, 255, 255, 255);

        int showMax = cols * 2;
        for (int i = 0; i < ms.Count && i < showMax; i++)
        {
            IslandMsgs.Src s = ms[i];
            int row = i / cols;
            int cx = left + (i % cols) * (cardW + gapX);
            int cyy = startY + row * (cardH + gapY);
            Rectangle cr = new Rectangle(cx, cyy, cardW, cardH);
            bool compact = cardW < S(140);
            bool isNew = (s == newest);
            bool hov = cr.Contains(mp);
            using (GraphicsPath gp = HubForm.RoundedPath(cr, S(12)))
            {
                using (SolidBrush b = new SolidBrush(hov ? pal.TileH : cardBg)) g.FillPath(b, gp);
                if (isNew)
                {
                    int ba = pulse ? 230 : 90;
                    using (Pen pen = new Pen(Color.FromArgb(ba, pal.Accent), Math.Max(1f, Sf(1.6f)))) g.DrawPath(pen, gp);
                }
                else
                {
                    using (Pen pen = new Pen(cardBd, Math.Max(1f, Sf(1f)))) g.DrawPath(pen, gp);
                }
            }

            int ib = compact ? S(28) : S(36), ix = cr.X + (compact ? S(8) : S(10)), iy = cr.Y + (cr.Height - ib) / 2;
            if (isNew)
            {
                Rectangle hr = Rectangle.Inflate(new Rectangle(ix, iy, ib, ib), S(2), S(2));
                int ha = pulse ? 230 : 36;
                using (GraphicsPath hp = HubForm.RoundedPath(hr, S(14)))
                using (Pen pen = new Pen(Color.FromArgb(ha, pal.Accent), Math.Max(1f, Sf(2f)))) g.DrawPath(pen, hp);
            }
            int isz = compact ? (isNew ? (pulse ? S(26) : S(22)) : S(25)) : (isNew ? (pulse ? S(34) : S(28)) : S(32));
            RectangleF ir = new RectangleF(ix + (ib - isz) / 2f, iy + (ib - isz) / 2f, isz, isz);
            DrawMsgIcon(g, s.Key, ir);

            int tx = ix + ib + (compact ? S(6) : S(9));
            int textMax = Math.Max(S(16), cr.Right - tx - S(6));
            using (Font fn = F(compact ? 10.5f : 12f, FontStyle.Bold))
            {
                float labMax = (isNew && !compact) ? Math.Max(S(16), textMax - Sf(38f)) : textMax;
                string labShow = ClipToWidth(g, s.Label, fn, labMax);
                Txt(g, labShow, fn, pal.Text, tx, cr.Y + (compact ? S(12) : S(10)));
            }
            using (Font fc = F(compact ? 8.5f : 10f, FontStyle.Regular))
            {
                string ct = s.Count > 0 ? I18n.F("islandMsgUnreadFmt", s.Count) : I18n.T(compact ? "islandMsgRunningShort" : "islandMsgRunningState");
                string ctShow = ClipToWidth(g, ct, fc, textMax);
                Txt(g, ctShow, fc, isNew ? pal.Accent : pal.Sub, tx, cr.Y + S(32));
            }
            if (isNew && !compact)
            {
                using (Font fb = F(9f, FontStyle.Bold))
                {
                    string nt = I18n.T("islandMsgNewest");
                    float ntw = MW(g, nt, fb);
                    int bw = (int)Math.Ceiling(ntw) + S(12), bh = S(16);
                    Rectangle nr = new Rectangle(cr.Right - bw - S(8), cr.Y + S(8), bw, bh);
                    int ba = pulse ? 230 : 110;
                    using (GraphicsPath np = HubForm.RoundedPath(nr, bh / 2))
                    using (SolidBrush nb = new SolidBrush(Color.FromArgb(ba, pal.Accent))) g.FillPath(nb, np);
                    Txt(g, nt, fb, pal.OnAccent, nr.X + (nr.Width - ntw) / 2f, nr.Y + (nr.Height - fb.GetHeight()) / 2f + S(0.5f));
                }
            }
            string mk = s.Key;
            AddHit(cr, "msgrow", delegate
            {
                msgCenterOpen = false;
                UpdateTargets();
                if (!animTimer.Enabled) animTimer.Start();
                Invalidate();
                try { IslandMsgs.Activate(mk); } catch { }
            });
        }
    }

    // 右上角：有天气时 天气 ⇄ 时间 轮播（天气优先），无天气只显示时间
    void DrawWeatherTime(Graphics g, int right, int top, IslandPalette.Spec pal)
    {
        int cy = top + S(14);
        bool showWx = HasWeather() && ((msgTick / 5) % 2 == 0);
        if (showWx)
        {
            CsWeatherInfo w = CsWeather.Current;
            string tmp = WxTemp();
            string cond = w != null && w.Text != null ? w.Text.Trim() : "";
            using (Font ft = F(15f, FontStyle.Bold))
            using (Font fc = F(11f, FontStyle.Regular))
            {
                float tw = MW(g, tmp, ft);
                float cw = cond.Length > 0 ? MW(g, cond, fc) + S(4) : 0f;
                float iw = S(19);
                float total = iw + S(4) + tw + cw;
                int x = (int)Math.Round(right - total);
                RectangleF ir = new RectangleF(x, cy - iw / 2f, iw, iw);
                DrawWxIcon(g, ir, w != null ? w.Glyph : "☁", false, pal);
                Txt(g, tmp, ft, pal.Text, x + iw + S(4), cy - ft.GetHeight() / 2f + S(0.5f));
                if (cond.Length > 0) Txt(g, cond, fc, pal.Sub, x + iw + S(4) + tw + S(4), cy - fc.GetHeight() / 2f + S(1f));
                AddHit(new Rectangle(x - S(6), top, (int)total + S(12), S(28)), "openweather", delegate
                {
                    modulePage = "weather"; weatherTab = "hour"; weatherHourOffset = 0; weatherDaySel = 0; Invalidate();
                });
            }
        }
        else
        {
            using (Font ft = F(13.5f, FontStyle.Regular))
            {
                string tm = DateTime.Now.ToString("HH:mm");
                float tw = MW(g, tm, ft);
                Txt(g, tm, ft, pal.Sub, right - tw, cy - ft.GetHeight() / 2f + S(0.5f));
            }
        }
    }

    int PagerW() { return S(26); }
    int PagerH() { return S(26); }

    // 右侧竖列页码：纯页码文字，不加边框/底色；点击循环翻到下一页
    void DrawPager(Graphics g, Rectangle r, int curPage, int totalPages, IslandPalette.Spec pal, Point mp)
    {
        bool hov = r.Contains(mp);
        SmoothingMode oldSm = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            // 页码（紧凑写法 1/3，两位数时自动缩小字号）
            string num = (curPage + 1) + "/" + totalPages;
            float px = 10.5f;
            using (Font ft = F(px, FontStyle.Bold))
            {
                float tw = MW(g, num, ft);
                float maxW = Math.Max(1f, r.Width - Sf(6f));
                if (tw > maxW) px = Math.Max(7.5f, px * maxW / tw);
            }
            using (Font fn = F(px, FontStyle.Bold))
            using (StringFormat sf = new StringFormat())
            using (SolidBrush tb = new SolidBrush(hov ? pal.Accent : pal.Text))
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                // 数字无下伸部，LineAlignment.Center 时字形视觉中心会偏上；整体下移 1.5 逻辑像素做光学居中
                g.DrawString(num, fn, tb, new RectangleF(r.X, r.Y + Sf(1.0f), r.Width, r.Height), sf);
            }
            AddHit(r, "pagernext", delegate { GoPage(PageIndex() + 1); });
        }
        finally { g.SmoothingMode = oldSm; }
    }

    // ---- 天气图标（矢量，支持当前/逐时/7 天/右上角）----
    GraphicsPath CloudShape(RectangleF r)
    {
        GraphicsPath cp = new GraphicsPath();
        cp.StartFigure();
        cp.AddLine(Pt(r, 7, 18), Pt(r, 16.5f, 18));
        cp.AddBezier(Pt(r, 16.5f, 18), Pt(r, 19.2f, 18), Pt(r, 21, 16.3f), Pt(r, 21, 14));
        cp.AddBezier(Pt(r, 21, 14), Pt(r, 21, 11.6f), Pt(r, 19.3f, 9.9f), Pt(r, 17, 9.9f));
        cp.AddBezier(Pt(r, 17, 9.9f), Pt(r, 16.6f, 6.9f), Pt(r, 14.2f, 4.9f), Pt(r, 11.4f, 4.9f));
        cp.AddBezier(Pt(r, 11.4f, 4.9f), Pt(r, 8.4f, 4.9f), Pt(r, 6.2f, 7.1f), Pt(r, 6, 9.6f));
        cp.AddBezier(Pt(r, 6, 9.6f), Pt(r, 4.2f, 10.0f), Pt(r, 3, 11.6f), Pt(r, 3, 13.6f));
        cp.AddBezier(Pt(r, 3, 13.6f), Pt(r, 3, 16.3f), Pt(r, 5.2f, 18), Pt(r, 7, 18));
        cp.CloseFigure();
        return cp;
    }

    void DrawCloudFill(Graphics g, RectangleF r, Color col)
    {
        using (GraphicsPath cp = CloudShape(r))
        using (SolidBrush b = new SolidBrush(col)) g.FillPath(b, cp);
    }

    void DrawSunIcon(Graphics g, RectangleF r, Color col, float sw)
    {
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        float rad = r.Width * 0.21f;
        using (SolidBrush b = new SolidBrush(col)) g.FillEllipse(b, cx - rad, cy - rad, rad * 2, rad * 2);
        using (Pen p = new Pen(col, Math.Max(1.2f, sw)))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
            for (int i = 0; i < 8; i++)
            {
                double ang = Math.PI * 2 * i / 8.0;
                float x1 = cx + (float)Math.Cos(ang) * r.Width * 0.31f;
                float y1 = cy + (float)Math.Sin(ang) * r.Height * 0.31f;
                float x2 = cx + (float)Math.Cos(ang) * r.Width * 0.44f;
                float y2 = cy + (float)Math.Sin(ang) * r.Height * 0.44f;
                g.DrawLine(p, x1, y1, x2, y2);
            }
        }
    }

    void DrawWxIcon(Graphics g, RectangleF r, string glyph, bool big, IslandPalette.Spec pal)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            Color sun = Color.FromArgb(255, 193, 74);
            bool light = IsLightColor(pal.Bg1);
            Color cloud = light ? Color.FromArgb(118, 136, 160) : Color.FromArgb(188, 203, 223);
            Color rain = Color.FromArgb(91, 184, 245);
            float sw = Math.Max(1.2f, r.Width * (big ? 0.065f : 0.08f));
            string c = string.IsNullOrEmpty(glyph) ? "☁" : glyph.Substring(0, 1);
            RectangleF rr = r;
            if (c == "☀")
            {
                DrawSunIcon(g, r, sun, sw);
            }
            else if (c == "⛅")
            {
                DrawSunIcon(g, new RectangleF(r.X + r.Width * 0.34f, r.Y, r.Width * 0.66f, r.Height * 0.66f), sun, sw);
                DrawCloudFill(g, new RectangleF(r.X, r.Y + r.Height * 0.18f, r.Width * 0.86f, r.Height * 0.82f), cloud);
            }
            else if (c == "☂")
            {
                DrawCloudFill(g, new RectangleF(r.X, r.Y, r.Width, r.Height * 0.74f), cloud);
                using (Pen p = new Pen(rain, sw)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; for (int i = 0; i < 3; i++) { float x = r.X + r.Width * (0.32f + i * 0.18f), y = r.Y + r.Height * (0.76f + (i % 2) * 0.06f); g.DrawLine(p, x, y, x - r.Width * 0.05f, y + r.Height * 0.16f); } }
            }
            else if (c == "❄")
            {
                DrawCloudFill(g, new RectangleF(r.X, r.Y, r.Width, r.Height * 0.74f), cloud);
                using (Pen p = new Pen(Color.FromArgb(150, 220, 255), sw)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; for (int i = 0; i < 3; i++) { float x = r.X + r.Width * (0.32f + i * 0.18f), y = r.Y + r.Height * 0.82f; g.DrawLine(p, x - r.Width * 0.04f, y, x + r.Width * 0.04f, y); g.DrawLine(p, x, y - r.Height * 0.05f, x, y + r.Height * 0.06f); } }
            }
            else if (c == "⚡")
            {
                DrawCloudFill(g, new RectangleF(r.X, r.Y, r.Width, r.Height * 0.72f), cloud);
                using (SolidBrush b = new SolidBrush(sun))
                    g.FillPolygon(b, new PointF[] { Pt(r, 13.5f, 13), Pt(r, 8.5f, 19.5f), Pt(r, 12.4f, 19.5f), Pt(r, 10.6f, 24), Pt(r, 16.6f, 16.8f), Pt(r, 12.8f, 16.8f) });
            }
            else if (c == "≡")
            {
                using (Pen p = new Pen(cloud, sw)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; for (int i = 0; i < 3; i++) g.DrawLine(p, r.X + r.Width * 0.18f, r.Y + r.Height * (0.32f + i * 0.18f), r.X + r.Width * (i == 1 ? 0.78f : 0.84f), r.Y + r.Height * (0.32f + i * 0.18f)); }
            }
            else
            {
                DrawCloudFill(g, new RectangleF(r.X, r.Y + r.Height * 0.04f, r.Width, r.Height * 0.88f), cloud);
            }
        }
        finally { g.SmoothingMode = old; }
    }

    // ---- 方格页 ----
    void PaintGridPage(Graphics g, Rectangle r, IslandPalette.Spec pal, int left, int right, int top, Point mp)
    {
        int tagH = S(TagIconSz), tagY = top;
        deskTypeSlots.Clear(); deskSearchSlot = Rectangle.Empty;
        int swW = S(66), swH = S(28);
        // 右上角最外侧预留给「快速收起」按钮，排数切换移到它左边
        Rectangle sw = new Rectangle(right - S(26) - S(6) - swW, top, swW, swH);
        bool two = rowsCur >= 2;

        List<IslandMsgs.Src> ms = IslandMsgs.Active();
        int msgW = ms.Count > 0 ? MeasureMsgEntry(g, ms, 3) : S(112);
        int infoRight = sw.X - S(10);
        if (ms.Count == 0) infoRight = sw.X - S(8);
        int infoLeft = infoRight - msgW;
        int availRight = infoLeft - S(10);

        int pc = PageCount();
        int pagerW = pc > 1 ? PagerW() : 0;
        List<IslandGrids.Tag> tags = tagsCache ?? new List<IslandGrids.Tag>();
        string activeKey = AppData.IslandActiveTag;
        bool deskActive = activeKey == IslandGrids.DeskKey;
        GridCfg activeCfg = IslandGrids.FindByKey(activeKey);
        bool programTag = activeCfg != null;
        bool delMode = programTag && progDeleteMode;
        int deskChipsW = DeskTypeKeys.Length * S(DeskTypeSz) + (DeskTypeKeys.Length - 1) * S(DeskTypeGap);
        int deskToolsW = deskActive ? deskChipsW + S(DeskToolGap) + S(DeskSearchSz) : 0;
        int deskToolsX = availRight - deskToolsW;
        bool light = IsLightColor(pal.Bg1);
        int areaBottom = r.Bottom - S(15);
        // 右侧竖列：文档页签底部放刷新；程序页签底部放 + / -（删除模式变 ✓ / ×）；页码与它们同列
        int rb = S(22);
        int sideW = Math.Max(pagerW, (deskActive || programTag) ? rb : 0);
        int gridRight = right - (sideW > 0 ? sideW + S(8) : 0);
        refreshSlot = Rectangle.Empty;
        progAddSlot = Rectangle.Empty;
        progDelSlot = Rectangle.Empty;
        Rectangle refreshRect = deskActive
            ? new Rectangle(right - (sideW + rb) / 2, areaBottom - rb, rb, rb)
            : Rectangle.Empty;
        Rectangle progDelRect = programTag
            ? new Rectangle(right - (sideW + rb) / 2, areaBottom - rb, rb, rb)
            : Rectangle.Empty;
        Rectangle progAddRect = programTag
            ? new Rectangle(progDelRect.X, progDelRect.Y - S(4) - rb, rb, rb)
            : Rectangle.Empty;
        int tagLimit = deskActive ? deskToolsX - S(8) : availRight;
        int gap = S(TagIconGap);
        int x = left + S(4);
        int activeIdx = -1;
        for (int i = 0; i < tags.Count; i++) if (tags[i].Key == activeKey) { activeIdx = i; break; }
        bool activeFits = true;
        if (activeIdx >= 0)
        {
            int sum = x;
            for (int i = 0; i <= activeIdx; i++) sum += tagH + gap;
            activeFits = sum - gap <= tagLimit;
        }
        for (int i = 0; i < tags.Count; i++)
        {
            IslandGrids.Tag t = tags[i];
            bool on = t.Key == activeKey;
            if (!activeFits && i != activeIdx) continue;
            int tx = !activeFits ? left + S(4) : x;
            if (!activeFits && i > activeIdx) continue;
            if (on && activeIdx >= 0 && !activeFits) tx = left + S(4);
            if (tx + tagH > availRight) break;
            Rectangle tr = new Rectangle(tx, tagY, tagH, tagH);
            DrawTagIconButton(g, t, tr, on, pal);
            tagSlots[t.Key] = tr;
            HitItem h = new HitItem();
            h.R = Rectangle.Inflate(tr, S(3), S(3)); h.Kind = "tag"; h.TagKey = t.Key;
            hits.Add(h);
            x = tx + tagH + gap;
        }

        // 新建标签：虚线加号方块
        if (x + tagH <= tagLimit)
        {
            Rectangle ar = new Rectangle(x, tagY, tagH, tagH);
            DrawTagAddButton(g, ar, pal);
            AddHit(ar, "addtag", delegate
            {
                string s = IslandGrids.PromptText(I18n.T("islandTagNew"), "", I18n.T("islandTagName"));
                if (s == null) return;
                GridCfg ng = IslandGrids.NewTag(s);
                if (ng != null) { AppData.IslandActiveTag = IslandGrids.KeyOf(ng); AppData.SaveSettings(); }
                RefreshAll(true);
            });
            x += tagH + gap;
        }

        // 文档标签：文件类型小图标筛选 + 打开格格搜索（占顶栏右侧，位于天气/消息与标签之间）
        if (deskActive) DrawDeskTools(g, deskToolsX, tagY, tagH, pal, mp);

        // 右侧：退回桌面模式显示状态胶囊；否则消息优先，无消息显示 天气⇄时间 轮播；最右排数切换
        if (delMode) DrawProgramDeletePill(g, infoRight, top, infoRight - infoLeft, pal);
        else if (ms.Count > 0) DrawMsgEntry(g, ms, infoRight, top, pal);
        else DrawWeatherTime(g, infoRight, top, pal);
        DrawRowsSwitch(g, sw, two, pal);

        // 图标排
        int gridTop = top + tagH + S(6);
        int rows = EffectiveRows();
        bool rowLayout = rows >= 2;
        bool hasSlider = items != null && items.Count > Cols * rows;
        int rowBlockH = rows * S(ItemH) + (rows - 1) * S(RowGap);
        int gridStartY = rowLayout ? gridTop : gridTop + Math.Max(0, (areaBottom - gridTop - rowBlockH) / 2);
        int cellW = Math.Max(1, (gridRight - left) / Cols);
        int lblMax = Math.Min(S(58), Math.Max(S(30), cellW - S(4)));
        GraphicsState gs = g.Save();
        try
        {
            g.SetClip(new Rectangle(r.X, gridTop, r.Width, Math.Max(1, areaBottom - gridTop)));
            if (items == null || items.Count == 0)
            {
                using (Font f = F(11.5f, FontStyle.Regular))
                {
                    string es = deskActive && deskTypeFilter != "all"
                        ? I18n.T("islandDeskTypeEmpty")
                        : (En ? "No files in this tag" : "此标签暂无文件");
                    float ew = MW(g, es, f);
                    Txt(g, es, f, pal.Sub, left + (gridRight - left - ew) / 2f, gridTop + S(48));
                }
            }
            for (int c = 0; c < Cols; c++)
            {
                int col = scrollCols + c;
                for (int ri = 0; ri < rows; ri++)
                {
                    int idx = col * rows + ri;
                    if (items == null || idx < 0 || idx >= items.Count) continue;
                    IslandGrids.Item it = items[idx];
                    int cx = left + c * cellW + (cellW - S(IconSz)) / 2;
                    int iy = gridStartY + ri * S(ItemH + RowGap);
                    Rectangle ir = new Rectangle(cx, iy, S(IconSz), S(IconSz));
                    Rectangle cr = new Rectangle(left + c * cellW, iy, cellW, S(ItemH));
                    bool hov = cr.Contains(mp);
                    bool deleteSel = delMode && progDeleteSel.Contains(it.Path);
                    bool shareSel = !delMode && IslandGrids.CanDragOutFile(it.Path, it.IsDir) && itemSel.Contains(it.Path);
                    bool isSel = deleteSel || shareSel;
                    if (isSel)
                    {
                        using (GraphicsPath fp = HubForm.RoundedPath(ir, S(11)))
                        {
                            using (SolidBrush fb = new SolidBrush(Color.FromArgb(light ? 34 : 46, pal.Accent))) g.FillPath(fb, fp);
                        }
                    }
                    else if (hov)
                        using (GraphicsPath hp = HubForm.RoundedPath(ir, S(11)))
                        using (SolidBrush hb = new SolidBrush(pal.TileH)) g.FillPath(hb, hp);
                    try
                    {
                        Bitmap bmp = Icons.Get(it.Path, it.IsDir);
                        if (bmp != null) g.DrawImage(bmp, ir);
                    }
                    catch { }
                    if (isSel)
                    {
                        using (GraphicsPath fp = HubForm.RoundedPath(ir, S(11)))
                        using (Pen pen = new Pen(Color.FromArgb(200, pal.Accent), Math.Max(1.4f, Sf(1.6f)))) g.DrawPath(pen, fp);
                    }
                    bool alwaysLabel = itemsKey == IslandGrids.DeskKey || !IslandGrids.IsProgramItem(it.Path, it.IsDir);
                    if (alwaysLabel || hov || delMode || shareSel)
                    {
                        using (Font fl = F(11f, FontStyle.Regular))
                        {
                            string lb = ClipToWidth(g, it.Label, fl, lblMax);
                            float lw = MW(g, lb, fl);
                            Txt(g, lb, fl, Color.FromArgb(hov || isSel ? 255 : 232, pal.Text), cx + (ir.Width - lw) / 2f, ir.Bottom + S(4));
                        }
                    }
                    bool showCheck = delMode || shareSel || (itemMultiMode && IslandGrids.CanDragOutFile(it.Path, it.IsDir));
                    if (showCheck)
                    {
                        int cb = S(18);
                        Rectangle cbr = new Rectangle(ir.X - S(2), ir.Y + S(1), cb, cb);
                        SmoothingMode oldSm = g.SmoothingMode;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        try
                        {
                            Color cbg = isSel ? pal.Accent : (light ? Color.FromArgb(246, 255, 255, 255) : Color.FromArgb(232, 32, 35, 43));
                            Color cbd = isSel ? pal.Accent : (light ? Color.FromArgb(130, pal.Sub) : Color.FromArgb(170, 214, 223, 238));
                            using (SolidBrush cbb = new SolidBrush(cbg)) g.FillEllipse(cbb, cbr);
                            using (Pen cbp = new Pen(cbd, Math.Max(1.2f, Sf(1.3f)))) g.DrawEllipse(cbp, cbr);
                            if (isSel)
                            {
                                using (Pen cp = new Pen(pal.OnAccent, Math.Max(1.6f, Sf(1.8f))))
                                {
                                    cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round; cp.LineJoin = LineJoin.Round;
                                    float x0 = cbr.X, y0 = cbr.Y, w0 = cbr.Width, h0 = cbr.Height;
                                    g.DrawLines(cp, new PointF[] {
                                        new PointF(x0 + w0 * 0.27f, y0 + h0 * 0.51f),
                                        new PointF(x0 + w0 * 0.43f, y0 + h0 * 0.67f),
                                        new PointF(x0 + w0 * 0.75f, y0 + h0 * 0.34f) });
                                }
                            }
                        }
                        finally { g.SmoothingMode = oldSm; }
                    }
                    HitItem h = new HitItem();
                    h.R = cr; h.Kind = "item"; h.ItemKey = itemsKey; h.ItemPath = it.Path; h.ItemIsDir = it.IsDir;
                    string op = it.Path;
                    bool toggleDel = delMode;
                    h.Act = delegate
                    {
                        if (toggleDel) ToggleProgramDeleteSel(op);
                        else IslandGrids.Open(op);
                    };
                    hits.Add(h);
                }
            }
        }
        finally { g.Restore(gs); }

        // 右侧竖列页码：与上方收起按钮同列；文档页签居中于收起与刷新之间，程序页签位于收起与 + / - 之间
        if (pc > 1)
        {
            int pagerTop;
            if (deskActive)
            {
                int collapseBottom = CollapseRect(r).Bottom;
                int refreshTop = refreshRect.Y;
                pagerTop = (collapseBottom + refreshTop) / 2 - PagerH() / 2;
            }
            else if (programTag)
            {
                int collapseBottom = CollapseRect(r).Bottom;
                int ctrlTop = progAddRect.Y;
                pagerTop = (collapseBottom + ctrlTop) / 2 - PagerH() / 2;
                if (pagerTop < collapseBottom + S(2)) pagerTop = collapseBottom + S(2);
                if (pagerTop + PagerH() > ctrlTop - S(2)) pagerTop = ctrlTop - S(2) - PagerH();
            }
            else
            {
                pagerTop = gridTop + Math.Max(S(10), (areaBottom - gridTop - PagerH()) / 2);
            }
            Rectangle pr = new Rectangle(right - (sideW + pagerW) / 2, pagerTop, pagerW, PagerH());
            DrawPager(g, pr, PageIndex(), pc, pal, mp);
        }

        // 溢出滑条：固定 210 高度内底部 3px 细条（与图标网格同宽，不压右侧分页列）
        if (hasSlider)
        {
            int sy = r.Bottom - S(11);
            int tx = left, tw2 = gridRight - left;
            using (GraphicsPath tp = HubForm.RoundedPath(new Rectangle(tx, sy, tw2, S(3)), S(2)))
            using (SolidBrush tb = new SolidBrush(pal.TileH)) g.FillPath(tb, tp);
            int totalCols = ColCount();
            float thumbW = Math.Max(Sf(24), tw2 * (float)Cols / totalCols);
            int msMax = MaxScroll();
            float ratio = msMax > 0 ? Math.Min(1f, (float)scrollCols / msMax) : 0f;
            float x0 = (tw2 - thumbW) * ratio;
            Rectangle thumb = new Rectangle((int)(tx + x0), sy - S(1), (int)thumbW, S(5));
            using (GraphicsPath thp = HubForm.RoundedPath(thumb, S(3)))
            using (SolidBrush thb = new SolidBrush(pal.Accent)) g.FillPath(thb, thp);
            sliderTx = tx; sliderTw = tw2;
            AddHit(new Rectangle(tx - S(4), sy - S(6), tw2 + S(8), S(14)), "slider", null);
        }

        // 文档页签右下角刷新按钮：小号圆形按钮，只在文档页签出现，一键把桌面文件和文件夹收进灵动岛文档
        if (deskActive)
        {
            refreshSlot = Rectangle.Inflate(refreshRect, S(2), S(2));
            DrawDeskRefreshButton(g, refreshRect, pal, refreshSlot.Contains(mp));
            AddHit(refreshSlot, "refreshdesk", delegate { RefreshDeskTag(); });
        }

        // 程序页签右侧：上 +（批量添加程序）/ 下 -（进入批量退回桌面模式）；退回模式下变为 ✓ 确认 / × 取消
        if (programTag)
        {
            int selN = ProgramDeleteSelectedCount();
            progAddSlot = Rectangle.Inflate(progAddRect, S(2), S(1));
            progDelSlot = Rectangle.Inflate(progDelRect, S(2), S(1));
            bool hovAdd = progAddSlot.Contains(mp);
            bool hovDel = progDelSlot.Contains(mp);
            if (delMode)
            {
                DrawProgramSideButton(g, progAddRect, "ok", pal, hovAdd && selN > 0, selN > 0);
                AddHit(progAddSlot, "progdelok", delegate { ConfirmProgramDelete(); });
                DrawProgramSideButton(g, progDelRect, "x", pal, hovDel, true);
                AddHit(progDelSlot, "progdelcancel", delegate { ClearProgramDelete(); Invalidate(); });
            }
            else
            {
                DrawProgramSideButton(g, progAddRect, "plus", pal, hovAdd, true);
                GridCfg addCfg = activeCfg;
                AddHit(progAddSlot, "progadd", delegate { AddProgramsToTag(addCfg); });
                bool canDel = items != null && items.Count > 0;
                DrawProgramSideButton(g, progDelRect, "minus", pal, hovDel && canDel, canDel);
                AddHit(progDelSlot, "progdel", delegate
                {
                    if (items == null || items.Count == 0) return;
                    ClearItemSelection();
                    progDeleteMode = true;
                    progDeleteSel.Clear();
                    Invalidate();
                });
            }
        }

        // 悬停提示：标签 / 刷新 / 程序页签 + - 按钮
        if (!string.IsNullOrEmpty(hoverTagKey) && (DateTime.Now - hoverTagAt).TotalMilliseconds >= 300)
        {
            if (hoverTagKey == "@refresh" && refreshSlot.Width > 0)
                DrawTipBox(g, I18n.T("islandDeskRefreshTip"), refreshSlot, pal);
            else if (hoverTagKey == "@progadd" && progAddSlot.Width > 0)
            {
                string tipText;
                if (delMode)
                {
                    int selN = ProgramDeleteSelectedCount();
                    tipText = selN > 0 ? I18n.F("islandProgDeleteOkTipFmt", selN) : I18n.T("islandProgDeleteOkEmptyTip");
                }
                else tipText = I18n.T("islandProgAddTip");
                DrawTipBox(g, tipText, progAddSlot, pal);
            }
            else if (hoverTagKey == "@progdel" && progDelSlot.Width > 0)
            {
                string tipText;
                if (delMode) tipText = I18n.T("islandProgDeleteCancelTip");
                else if (items == null || items.Count == 0) tipText = I18n.T("islandProgDeleteEmptyTip");
                else tipText = I18n.T("islandProgDeleteTip");
                DrawTipBox(g, tipText, progDelSlot, pal);
            }
            else if (hoverTagKey == "@desksearch" && !deskSearchSlot.IsEmpty)
                DrawTipBox(g, I18n.T("islandDeskSearchJump"), deskSearchSlot, pal);
            else if (hoverTagKey.StartsWith("@type:"))
            {
                string ck = hoverTagKey.Substring(6);
                Rectangle tr;
                if (deskTypeSlots.TryGetValue(ck, out tr))
                    DrawTipBox(g, I18n.T(DeskTypeLabelKey(ck)), tr, pal);
            }
            else if (tagSlots.ContainsKey(hoverTagKey))
            {
                IslandGrids.Tag ht = null;
                foreach (IslandGrids.Tag t in tags) if (t.Key == hoverTagKey) { ht = t; break; }
                if (ht != null) DrawTagTip(g, ht, tagSlots[hoverTagKey], pal);
            }
        }
    }

    // ---- 展开态左侧模块竖栏（独立强调色竖条 + 中性图标槽；8 项两页：滚轮翻页）----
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

    void OpenMsgCenter()
    {
        ClearProgramDelete(); hoverTagKey = "";
        modulePage = "grid";
        msgCenterOpen = true;
        if (!expanded) SetExpanded(true);
        else { UpdateTargets(); if (!animTimer.Enabled) animTimer.Start(); Invalidate(); }
    }

    void OpenModule(string key)
    {
        ClearProgramDelete(); hoverTagKey = "";
        try
        {
            if (key == "msg") { OpenMsgCenter(); return; }
            if (key == "grid" || key == "music" || key == "todo" || key == "weather")
            {
                string next = (key != "grid" && modulePage == key) ? "grid" : key;
                if (next == "grid") { modulePage = "grid"; msgCenterOpen = false; UpdateTargets(); if (!animTimer.Enabled) animTimer.Start(); }
                else ShowModulePage(next);
                Invalidate();
                return;
            }
            if (key == "magnet") DmForm.Open();
            else if (key == "search") { if (TrayApp.Current != null) TrayApp.Current.Search(); }
            else if (key == "chat") ChuanShu.Open();
            else if (key == "box") { if (TrayApp.Current != null) TrayApp.Current.OpenBox(); }
        }
        catch { }
    }

    List<RailItem> BuildRailItems()
    {
        // 左侧竖栏固定顺序（关闭的组件自动跳过，后续入口顺位前移）：
        // 格格桌面 → 格格提醒 → 消息提醒 → 格格天气 → 格格传书 → 格格搜索 → 格格极磁 → 格格音乐 → 格格宝盒
        // 每页默认 4 项，9 项时自动 5+4 分两页；滚轮隐式翻页；过滤后仍保持此顺序。
        List<RailItem> l = new List<RailItem>();
        l.Add(MakeRail("grid", "grid", I18n.T("islandRailGrid"), I18n.T("islandRailGridSub"), "", modulePage == "grid" && !msgCenterOpen, false));
        if (AppData.EventsEnabled)
        {
            int en = (AppData.RemindActivity ? 1 : 0) + (AppData.RemindWater ? 1 : 0);
            string badge = en > 0 ? en.ToString() : "";
            string sub = "";
            if (ReminderEngine.ActiveKind == 1) sub = I18n.T("islandRemindActivity");
            else if (ReminderEngine.ActiveKind == 2) sub = I18n.T("islandRemindWater");
            else sub = I18n.F("islandPageEnabledFmt", en);
            l.Add(MakeRail("todo", "bell", I18n.T("islandRailTodo"), sub, badge, modulePage == "todo", false));
        }
        {
            // 消息提醒入口：左侧竖栏直接显示最新来源的微信/钉钉/飞书等品牌图标与未读总数
            List<IslandMsgs.Src> ms = IslandMsgs.Active();
            int total = IslandMsgs.TotalCount(ms);
            string badge = total > 0 ? IslandMsgs.CountText(total) : "";
            string sub = ms.Count > 0 ? IslandMsgs.Summary() : I18n.T("islandMsgEmpty");
            l.Add(MakeRail("msg", "mail", I18n.T("islandMsgCenter"), sub, badge, msgCenterOpen, false));
        }
        if (AppData.WeatherEnabled && !AppData.IntranetMode)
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
            l.Add(MakeRail("weather", "weather", I18n.T("islandRailWeather"), sub, "", modulePage == "weather", false));
        }
        if (AppData.CsEnabled)
        {
            int n = 0;
            try { n = ChuanShu.TotalUnread(); } catch { }
            string badge = n > 0 ? (n > 9 ? "9+" : n.ToString()) : "";
            string sub = n > 0 ? I18n.F("islandRailChatFmt", n) : I18n.T("islandRailChatNone");
            l.Add(MakeRail("chat", "chat", I18n.T("islandRailChat"), sub, badge, false, false));
        }
        l.Add(MakeRail("search", "search", I18n.T("islandRailSearch"), I18n.T("islandRailSearchSub"), "", false, false));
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
            l.Add(MakeRail("magnet", "magnet", I18n.T("islandRailMagnet"), sub, badge, false, false));
        }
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
            l.Add(MakeRail("music", "music", I18n.T("islandRailMusic"), sub, "", modulePage == "music", Music.Playing));
        }
        if (AppData.BoxEnabled)
            l.Add(MakeRail("box", "box", I18n.T("islandRailBox"), I18n.T("islandRailBoxSub"), "", false, false));
        return l;
    }

    List<List<RailItem>> BuildRailPages()
    {
        List<List<RailItem>> pages = new List<List<RailItem>>();
        List<RailItem> cur = new List<RailItem>();
        List<RailItem> all = BuildRailItems();
        int per = all.Count > 8 ? 5 : RailViewSlots;
        foreach (RailItem it in all)
        {
            if (it == null)
            {
                if (cur.Count > 0) { pages.Add(cur); cur = new List<RailItem>(); }
                continue;
            }
            cur.Add(it);
            if (cur.Count >= per) { pages.Add(cur); cur = new List<RailItem>(); }
        }
        if (cur.Count > 0) pages.Add(cur);
        return pages;
    }

    void DrawRailIcon(Graphics g, string kind, RectangleF r, Color col, float sw)
    {
        IslandIcons.DrawGlyph(g, kind, r, col, sw);
    }

    // 侧栏白色状态角标（数字 / 百分比）
    void DrawRailBadge(Graphics g, Rectangle tile, string text, IslandPalette.Spec pal, Color ringCol)
    {
        using (Font fb = F(7.5f, FontStyle.Bold))
        {
            float tw = MW(g, text, fb);
            int h = S(13);
            int bw = Math.Max(h, (int)Math.Ceiling(tw) + S(5));
            Rectangle br = new Rectangle(tile.Right - S(2) - bw, tile.Y - S(4), bw, h);
            int ring = Math.Max(1, S(2));
            int rad = h / 2;
            using (GraphicsPath sp = HubForm.RoundedPath(Rectangle.Inflate(br, ring, ring), rad + ring))
            using (SolidBrush sb = new SolidBrush(ringCol)) g.FillPath(sb, sp);
            bool light = IsLightColor(pal.Bg1);
            Color bg = light ? Color.FromArgb(31, 43, 63) : Color.FromArgb(242, 246, 252);
            Color fg = light ? Color.White : Color.FromArgb(23, 32, 51);
            using (GraphicsPath bp = HubForm.RoundedPath(br, rad))
            using (SolidBrush bb = new SolidBrush(bg)) g.FillPath(bb, bp);
            using (StringFormat sf = new StringFormat())
            using (SolidBrush tb = new SolidBrush(fg))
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
        int w = S(15), h = S(11);
        Rectangle r = new Rectangle(tile.Right - S(2) - w, tile.Y - S(4), w, h);
        Color bg = pal.Accent;
        Color bar = Color.White;
        using (GraphicsPath op = HubForm.RoundedPath(Rectangle.Inflate(r, Math.Max(1, S(2)), Math.Max(1, S(2))), h / 2 + S(2)))
        using (SolidBrush ob = new SolidBrush(pal.Bg2)) g.FillPath(ob, op);
        using (GraphicsPath ip = HubForm.RoundedPath(r, h / 2))
        using (SolidBrush ib = new SolidBrush(bg)) g.FillPath(ib, ip);
        float barW = Math.Max(1.2f, Sf(1.5f));
        int cx = r.X + r.Width / 2;
        int baseY = r.Y + r.Height / 2;
        int[] hs = { S(4), S(6), S(3) };
        using (SolidBrush bb = new SolidBrush(bar))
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
        bool light = IsLightColor(pal.Bg1);

        int slotW = S(RailSlotW), dockX = r.X + S(RailDockX);
        int insetY = S(RailInsetY);
        int areaTop = r.Y + insetY, areaH = Math.Max(1, r.Height - insetY * 2);
        int slots = RailViewSlots;
        foreach (List<RailItem> pg in pages) if (pg.Count > slots) slots = pg.Count;
        if (slots > 5) slots = 5;
        int slotH = Math.Max(1, areaH / slots);
        int cx = dockX + slotW / 2;
        railBarRect = Rectangle.Empty;

        // 强调色竖条已与窗体左边缘融为一体（在 PaintExpanded 中按外轮廓裁切通高铺色），这里只记录矩形
        int barW = S(RailBarW);
        railBarRect = new Rectangle(r.X, r.Y, barW, r.Height);

        // 图标列：无底板、无描边、无单项方框，纯图标上下均匀撑满
        Color railRing = light ? MixColor(pal.Bg1, pal.Bg2, 0.45f) : MixColor(pal.Bg1, pal.Bg2, 0.28f);
        int tileSz = Math.Min(S(RailTileSz), Math.Max(S(16), slotH - S(4)));
        int contentH = pageItems.Count * slotH;
        int y = areaTop + Math.Max(0, (areaH - contentH) / 2);
        float glyphSz = Sf(RailGlyphSz);
        float sw = Math.Max(1.2f, Sf(1.65f));
        Color idleGlyph = light ? MixColor(pal.Sub, pal.Text, 0.25f) : Color.FromArgb(174, 189, 210);
        List<IslandMsgs.Src> railMsgs = null;
        IslandMsgs.Src railNewest = null;

        foreach (RailItem it in pageItems)
        {
            it.Slot = new Rectangle(dockX, y, slotW, slotH);
            railSlots[it.Key] = it.Slot;
            int ty = y + (slotH - tileSz) / 2;
            it.Tile = new Rectangle(cx - tileSz / 2, ty, tileSz, tileSz);
            bool hov = it.Slot.Contains(mp);
            if (hov) hover = it;

            Color fg = it.Active ? pal.Accent : (hov ? pal.Text : idleGlyph);
            RectangleF gr = new RectangleF(cx - glyphSz / 2f, y + (slotH - glyphSz) / 2f, glyphSz, glyphSz);
            if (it.Key == "msg")
            {
                if (railMsgs == null) { railMsgs = IslandMsgs.Active(); railNewest = IslandMsgs.NewestSrc(railMsgs); }
                if (railNewest != null)
                {
                    float bsz = Math.Min(Sf(RailGlyphSz + 2f), Math.Max(Sf(14f), slotH - Sf(4f)));
                    RectangleF br = new RectangleF(cx - bsz / 2f, y + (slotH - bsz) / 2f, bsz, bsz);
                    if (it.Active)
                    {
                        RectangleF ar = RectangleF.Inflate(br, Sf(2.5f), Sf(2.5f));
                        using (GraphicsPath ap = HubForm.RoundedPath(Rectangle.Round(ar), Math.Max(3, (int)Math.Round(ar.Width * 0.32f))))
                        using (Pen pen = new Pen(pal.Accent, Math.Max(1f, Sf(1.5f)))) g.DrawPath(pen, ap);
                    }
                    DrawMsgIcon(g, railNewest.Key, br);
                }
                else DrawRailIcon(g, it.Icon, gr, fg, sw);
            }
            else DrawRailIcon(g, it.Icon, gr, fg, sw);
            if (it.Eq) DrawRailEq(g, it.Tile, pal);
            else if (!string.IsNullOrEmpty(it.Badge)) DrawRailBadge(g, it.Tile, it.Badge, pal, railRing);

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
            int minY = r.Y + S(48);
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

    // ---- 岛内页通用页头 ----
    void DrawPageHeader(Graphics g, int left, int right, int top, string title, string sub, string pillText, bool accentPill, IslandPalette.Spec pal)
    {
        int cy = top + S(11);
        using (Font ft = F(13f, FontStyle.Bold))
        {
            float tw = MW(g, title, ft);
            Txt(g, title, ft, pal.Text, left + S(2), cy - ft.GetHeight() / 2f + S(0.5f));
            if (!string.IsNullOrEmpty(sub))
            {
                using (Font fs = F(10.5f, FontStyle.Regular))
                    Txt(g, sub, fs, pal.Sub, left + S(2) + tw + S(8), cy - fs.GetHeight() / 2f + S(1f));
            }
        }
        if (!string.IsNullOrEmpty(pillText))
        {
            using (Font fp = F(10f, FontStyle.Regular))
            {
                float pw = MW(g, pillText, fp);
                int w = (int)Math.Ceiling(pw) + S(18), h = S(21);
                Rectangle pr = new Rectangle(right - w, cy - h / 2, w, h);
                bool light = IsLightColor(pal.Bg1);
                Color bg = accentPill
                    ? (light ? MixColor(pal.Bg1, pal.Accent, 0.16f) : Color.FromArgb(36, pal.Accent))
                    : (light ? Color.FromArgb(16, pal.Text) : Color.FromArgb(15, 255, 255, 255));
                Color bd = accentPill ? MixColor(pal.Accent, Color.White, 0.18f) : (light ? Color.FromArgb(24, pal.Text) : Color.FromArgb(22, 255, 255, 255));
                using (GraphicsPath gp = HubForm.RoundedPath(pr, h / 2))
                {
                    using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
                    using (Pen pen = new Pen(bd, Math.Max(1f, Sf(1f)))) g.DrawPath(pen, gp);
                }
                Color tc = accentPill ? (light ? MixColor(pal.Accent, pal.Text, 0.3f) : MixColor(pal.Accent, Color.White, 0.55f)) : pal.Sub;
                Txt(g, pillText, fp, tc, pr.X + (pr.Width - pw) / 2f, pr.Y + (pr.Height - fp.GetHeight()) / 2f + S(0.5f));
            }
        }
    }

    // ---- 岛内页：音乐 ----
    void DrawAlbumArt(Graphics g, Rectangle r, bool hasTrack)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (GraphicsPath gp = HubForm.RoundedPath(r, S(18)))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width, r.Height), hasTrack ? Color.FromArgb(255, 197, 111) : Color.FromArgb(120, 132, 156), hasTrack ? Color.FromArgb(98, 70, 196) : Color.FromArgb(60, 68, 88), 55f))
                    g.FillPath(bg, gp);
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(gp, CombineMode.Intersect);
                    if (hasTrack)
                    {
                        using (SolidBrush sun = new SolidBrush(Color.FromArgb(235, 255, 242, 191)))
                            g.FillEllipse(sun, r.X + r.Width * 0.58f, r.Y + r.Height * 0.12f, r.Width * 0.23f, r.Height * 0.23f);
                        using (LinearGradientBrush hill = new LinearGradientBrush(new RectangleF(r.X, r.Y + r.Height * 0.55f, r.Width, r.Height * 0.6f), Color.FromArgb(76, 55, 127), Color.FromArgb(33, 26, 59), 90f))
                        using (GraphicsPath hp = new GraphicsPath())
                        {
                            hp.AddBezier(r.X, r.Y + r.Height * 0.70f, r.X + r.Width * 0.25f, r.Y + r.Height * 0.56f, r.X + r.Width * 0.5f, r.Y + r.Height * 0.58f, r.X + r.Width * 0.72f, r.Y + r.Height * 0.66f);
                            hp.AddBezier(r.X + r.Width * 0.72f, r.Y + r.Height * 0.66f, r.X + r.Width * 0.88f, r.Y + r.Height * 0.72f, r.X + r.Width * 0.95f, r.Y + r.Height * 0.68f, r.X + r.Width, r.Y + r.Height * 0.63f);
                            hp.AddLine(r.X + r.Width, r.Y + r.Height, r.X, r.Y + r.Height);
                            hp.CloseFigure();
                            g.FillPath(hill, hp);
                        }
                        // 半透明唱片圈 + 音符
                        using (SolidBrush disc = new SolidBrush(Color.FromArgb(58, 28, 23, 48)))
                            g.FillEllipse(disc, r.X + r.Width * 0.30f, r.Y + r.Height * 0.29f, r.Width * 0.42f, r.Height * 0.42f);
                        using (SolidBrush hole = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                            g.FillEllipse(hole, r.X + r.Width * 0.44f, r.Y + r.Height * 0.44f, r.Width * 0.14f, r.Height * 0.14f);
                    }
                    using (Pen ripple = new Pen(Color.FromArgb(110, 255, 255, 255), Math.Max(1.4f, Sf(1.8f))))
                    {
                        ripple.StartCap = LineCap.Round; ripple.EndCap = LineCap.Round;
                        g.DrawBezier(ripple, r.X + r.Width * 0.16f, r.Y + r.Height * 0.46f, r.X + r.Width * 0.26f, r.Y + r.Height * 0.41f, r.X + r.Width * 0.34f, r.Y + r.Height * 0.42f, r.X + r.Width * 0.40f, r.Y + r.Height * 0.48f);
                        using (Pen ripple2 = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1.1f, Sf(1.5f))))
                            g.DrawBezier(ripple2, r.X + r.Width * 0.24f, r.Y + r.Height * 0.56f, r.X + r.Width * 0.31f, r.Y + r.Height * 0.53f, r.X + r.Width * 0.37f, r.Y + r.Height * 0.54f, r.X + r.Width * 0.42f, r.Y + r.Height * 0.57f);
                    }
                }
                finally { g.Restore(st); }
                using (Pen rim = new Pen(Color.FromArgb(36, 255, 255, 255), Math.Max(1f, Sf(1f)))) g.DrawPath(rim, gp);
            }
        }
        finally { g.SmoothingMode = old; }
    }

    static string FmtSec(int sec)
    {
        if (sec < 0) sec = 0;
        return (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
    }

    void DrawTransportIcon(Graphics g, string kind, RectangleF r, Color col)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (SolidBrush b = new SolidBrush(col))
            {
                if (kind == "prev")
                {
                    g.FillRectangle(b, r.X + r.Width * 0.22f, r.Y + r.Height * 0.24f, r.Width * 0.10f, r.Height * 0.52f);
                    g.FillPolygon(b, new PointF[] { new PointF(r.X + r.Width * 0.32f, cy), new PointF(r.X + r.Width * 0.78f, r.Y + r.Height * 0.24f), new PointF(r.X + r.Width * 0.78f, r.Y + r.Height * 0.76f) });
                }
                else if (kind == "next")
                {
                    g.FillRectangle(b, r.X + r.Width * 0.68f, r.Y + r.Height * 0.24f, r.Width * 0.10f, r.Height * 0.52f);
                    g.FillPolygon(b, new PointF[] { new PointF(r.X + r.Width * 0.68f, cy), new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.24f), new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.76f) });
                }
                else if (kind == "pause")
                {
                    g.FillRectangle(b, r.X + r.Width * 0.26f, r.Y + r.Height * 0.22f, r.Width * 0.16f, r.Height * 0.56f);
                    g.FillRectangle(b, r.X + r.Width * 0.58f, r.Y + r.Height * 0.22f, r.Width * 0.16f, r.Height * 0.56f);
                }
                else if (kind == "mode_seq")
                {
                    using (Pen p = new Pen(col, Math.Max(1.3f, r.Width * 0.12f)))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        float cy0 = r.Y + r.Height * 0.5f;
                        g.DrawLine(p, r.X + r.Width * 0.14f, cy0, r.X + r.Width * 0.68f, cy0);
                    }
                    DrawArrowHead(g, b, r.X + r.Width * 0.86f, r.Y + r.Height * 0.5f, 1f, 0f, r.Width * 0.30f);
                }
                else if (kind == "mode_shuffle")
                {
                    using (Pen p = new Pen(col, Math.Max(1.2f, r.Width * 0.11f)))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        g.DrawLine(p, r.X + r.Width * 0.12f, r.Y + r.Height * 0.24f, r.X + r.Width * 0.68f, r.Y + r.Height * 0.76f);
                        g.DrawLine(p, r.X + r.Width * 0.12f, r.Y + r.Height * 0.76f, r.X + r.Width * 0.68f, r.Y + r.Height * 0.24f);
                    }
                    DrawArrowHead(g, b, r.X + r.Width * 0.88f, r.Y + r.Height * 0.90f, 1f, 0.62f, r.Width * 0.28f);
                    DrawArrowHead(g, b, r.X + r.Width * 0.88f, r.Y + r.Height * 0.10f, 1f, -0.62f, r.Width * 0.28f);
                }
                else if (kind == "mode_repeat")
                {
                    using (Pen p = new Pen(col, Math.Max(1.2f, r.Width * 0.11f)))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        RectangleF er = new RectangleF(r.X + r.Width * 0.12f, r.Y + r.Height * 0.12f, r.Width * 0.76f, r.Height * 0.76f);
                        g.DrawArc(p, er, 48f, 300f);
                        float ang = 348f * (float)Math.PI / 180f;
                        float ax = er.X + er.Width / 2f + (float)Math.Cos(ang) * er.Width / 2f;
                        float ay = er.Y + er.Height / 2f + (float)Math.Sin(ang) * er.Height / 2f;
                        DrawArrowHead(g, b, ax, ay, -(float)Math.Sin(ang), (float)Math.Cos(ang), r.Width * 0.30f);
                        // 中间的小「1」：单曲循环
                        float sx = r.X + r.Width * 0.50f;
                        g.DrawLine(p, sx, r.Y + r.Height * 0.38f, sx, r.Y + r.Height * 0.64f);
                        g.DrawLine(p, r.X + r.Width * 0.40f, r.Y + r.Height * 0.44f, sx, r.Y + r.Height * 0.37f);
                    }
                }
                else
                {
                    g.FillPolygon(b, new PointF[] { new PointF(r.X + r.Width * 0.30f, r.Y + r.Height * 0.20f), new PointF(r.X + r.Width * 0.30f, r.Y + r.Height * 0.80f), new PointF(r.X + r.Width * 0.80f, cy) });
                }
            }
        }
        finally { g.SmoothingMode = old; }
    }

    void DrawArrowHead(Graphics g, SolidBrush b, float x, float y, float dx, float dy, float size)
    {
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 0.0001) return;
        float ux = (float)(dx / len), uy = (float)(dy / len);
        float bx = x - ux * size, by = y - uy * size;
        float px = -uy * size * 0.58f, py = ux * size * 0.58f;
        g.FillPolygon(b, new PointF[] { new PointF(x, y), new PointF(bx + px, by + py), new PointF(bx - px, by - py) });
    }

    void DrawRoundButton(Graphics g, Rectangle r, bool primary, bool big, Action act, string kind, string iconKind, string label, IslandPalette.Spec pal, Point mp, string tip)
    {
        bool light = IsLightColor(pal.Bg1);
        bool hov = r.Contains(mp);
        using (GraphicsPath gp = HubForm.RoundedPath(r, r.Height / 2))
        {
            if (primary)
            {
                Color gTop = hov ? MixColor(pal.Accent, Color.White, 0.32f) : MixColor(pal.Accent, Color.White, 0.18f);
                Color gBot = hov ? MixColor(pal.Accent, Color.White, 0.12f) : pal.Accent;
                using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width, r.Height + 1), gTop, gBot, 90f))
                    g.FillPath(bg, gp);
                using (Pen bp = new Pen(MixColor(pal.Accent, Color.White, hov ? 0.66f : 0.42f), Math.Max(1f, Sf(hov ? 1.4f : 1f)))) g.DrawPath(bp, gp);
            }
            else
            {
                Color fill = hov
                    ? (light ? MixColor(pal.Bg1, pal.Accent, 0.20f) : Color.FromArgb(38, pal.Accent))
                    : (light ? Color.FromArgb(22, pal.Text) : Color.FromArgb(18, 255, 255, 255));
                Color border = hov
                    ? Color.FromArgb(120, pal.Accent)
                    : (light ? Color.FromArgb(30, pal.Text) : Color.FromArgb(22, 255, 255, 255));
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, gp);
                using (Pen bp = new Pen(border, Math.Max(1f, Sf(hov ? 1.4f : 1f)))) g.DrawPath(bp, gp);
            }
        }
        Color fg = primary ? pal.OnAccent : (hov ? MixColor(pal.Accent, pal.Text, light ? 0.12f : 0.4f) : pal.Text);
        if (!string.IsNullOrEmpty(label))
        {
            using (Font f = F(10f, FontStyle.Bold))
            {
                float tw = MW(g, label, f);
                Txt(g, label, f, fg, r.X + (r.Width - tw) / 2f, r.Y + (r.Height - f.GetHeight()) / 2f + S(0.5f));
            }
        }
        else
        {
            float isz = big ? S(15) : S(11);
            DrawTransportIcon(g, iconKind, new RectangleF(r.X + (r.Width - isz) / 2f, r.Y + (r.Height - isz) / 2f, isz, isz), fg);
        }
        if (hov && !string.IsNullOrEmpty(tip)) { musicTipText = tip; musicTipAnchor = r; }
        AddHit(r, kind, act);
    }

    // 音乐页按钮悬停小字提示：按钮上方轻量胶囊，带向下小尖角
    void DrawMusicTip(Graphics g, Rectangle r, IslandPalette.Spec pal, bool light, int left, int right)
    {
        if (string.IsNullOrEmpty(musicTipText) || musicTipAnchor.IsEmpty) return;
        using (Font ft = F(8.2f, FontStyle.Bold))
        {
            float tw = MW(g, musicTipText, ft);
            int tipW = (int)Math.Ceiling(tw) + S(16);
            int tipH = S(18);
            int tipX = musicTipAnchor.X + (musicTipAnchor.Width - tipW) / 2;
            if (tipX < left - S(4)) tipX = left - S(4);
            if (tipX + tipW > right + S(4)) tipX = right + S(4) - tipW;
            int tipY = musicTipAnchor.Y - tipH - S(9);
            if (tipY < r.Y + S(4)) tipY = r.Y + S(4);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                Rectangle pill = new Rectangle(tipX, tipY, tipW, tipH);
                Color bg = light ? Color.FromArgb(238, 36, 40, 48) : Color.FromArgb(244, 246, 248, 252);
                Color fg = light ? Color.FromArgb(250, 250, 252) : Color.FromArgb(28, 32, 40);
                using (GraphicsPath gp = HubForm.RoundedPath(pill, S(9)))
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
                int arrowX = musicTipAnchor.X + musicTipAnchor.Width / 2;
                arrowX = Math.Max(tipX + S(8), Math.Min(tipX + tipW - S(8), arrowX));
                PointF[] tri = new PointF[] {
                    new PointF(arrowX - Sf(4f), tipY + tipH - Sf(0.5f)),
                    new PointF(arrowX + Sf(4f), tipY + tipH - Sf(0.5f)),
                    new PointF(arrowX, tipY + tipH + Sf(4f)) };
                using (SolidBrush ab = new SolidBrush(bg)) g.FillPolygon(ab, tri);
                Txt(g, musicTipText, ft, fg, tipX + (tipW - tw) / 2f, tipY + (tipH - ft.GetHeight()) / 2f + S(0.3f));
            }
            finally { g.SmoothingMode = old; }
        }
    }

    void PaintMusicPage(Graphics g, Rectangle r, IslandPalette.Spec pal, int left, int right, int top, Point mp)
    {
        musicTipText = ""; musicTipAnchor = Rectangle.Empty;
        int cw = right - left;
        bool playing = Music.Playing;
        bool hasTrack = Music.HasTrack;
        string title = I18n.T("islandPageNoTrack");
        string artist = I18n.T("islandPageNoTrackSub");
        string ptitle = Music.Track ?? "";
        if (hasTrack && ptitle.Length == 0 && Music.Index >= 0 && Music.Index < Music.PlaylistNames.Length)
            ptitle = Path.GetFileNameWithoutExtension(Music.PlaylistNames[Music.Index]);
        if (hasTrack && ptitle.Length > 0)
        {
            title = ptitle;
            string ar = Music.Artist ?? "";
            if (ar.Length > 0) artist = ar;
            else
            {
                // 文件名 "歌名 - 歌手" 时分离歌手
                string raw = Music.Index >= 0 && Music.Index < Music.PlaylistNames.Length ? Path.GetFileNameWithoutExtension(Music.PlaylistNames[Music.Index]) : "";
                int dash = raw.LastIndexOf(" - ");
                artist = dash > 0 ? raw.Substring(dash + 3).Trim() : I18n.T("islandPageLocalNote");
            }
        }
        string pill = playing ? I18n.T("islandPagePlaying") : (hasTrack ? I18n.T("islandPagePaused") : I18n.T("islandPageStopped"));
        DrawPageHeader(g, left, right - S(32), top, I18n.T("islandRailMusic"), I18n.T("islandPageMusicSub"), pill, playing, pal);

        int bodyY = top + S(36);
        int alb = Math.Min(S(108), Math.Min(r.Bottom - S(14) - bodyY, S(120)));
        if (alb < S(60)) alb = S(60);
        Rectangle albumR = new Rectangle(left, bodyY, alb, alb);
        DrawAlbumArt(g, albumR, hasTrack);

        int qw = Math.Min(S(156), Math.Max(S(110), cw / 4));
        int qx = right - qw;
        Rectangle queueR = new Rectangle(qx, bodyY, qw, alb);
        bool light = IsLightColor(pal.Bg1);
        Color qbg = light ? Color.FromArgb(120, Color.White) : Color.FromArgb(13, 255, 255, 255);
        Color qbd = light ? Color.FromArgb(24, pal.Text) : Color.FromArgb(18, 255, 255, 255);
        using (GraphicsPath qp = HubForm.RoundedPath(queueR, S(13)))
        {
            using (SolidBrush qb = new SolidBrush(qbg)) g.FillPath(qb, qp);
            using (Pen qpen = new Pen(qbd, Math.Max(1f, Sf(1f)))) g.DrawPath(qpen, qp);
        }
        int qhX = qx + S(10), qhY = bodyY + S(7);
        using (Font fqh = F(10f, FontStyle.Bold))
        using (Font fqc = F(9f, FontStyle.Regular))
        {
            Txt(g, I18n.T("islandPageQueue"), fqh, pal.Text, qhX, qhY);
            string cnt = I18n.F("islandPageSongsFmt", Music.PlaylistNames.Length);
            float cw2 = MW(g, cnt, fqc);
            Txt(g, cnt, fqc, pal.Sub, qx + qw - S(10) - cw2, qhY + S(1));
        }
        int listY = bodyY + S(24);
        int count = Music.PlaylistNames.Length;
        if (count == 0)
        {
            using (Font fe = F(9.5f, FontStyle.Regular))
            {
                string es = I18n.T("islandPageEmptyQueue");
                float ew = MW(g, es, fe);
                float maxw = qw - S(20);
                if (ew > maxw) es = ClipToWidth(g, es, fe, maxw);
                ew = MW(g, es, fe);
                Txt(g, es, fe, pal.Sub, qx + (qw - ew) / 2f, bodyY + alb / 2f - fe.GetHeight() / 2f);
            }
        }
        else
        {
            int curIdx = Music.Index;
            int showN = Math.Min(3, Math.Max(1, (queueR.Bottom - listY - S(2)) / S(26)));
            int start = Math.Max(0, Math.Min(curIdx - showN / 2, count - showN));
            if (start < 0) start = 0;
            Color[] qcols = { Color.FromArgb(255, 170, 70), Color.FromArgb(120, 120, 240), Color.FromArgb(64, 185, 210) };
            for (int i = 0; i < showN && start + i < count; i++)
            {
                int idx = start + i;
                int ry = listY + i * S(26);
                Rectangle rowR = new Rectangle(qx + S(5), ry, qw - S(10), S(25));
                bool on = idx == Music.Index;
                if (on)
                {
                    using (GraphicsPath rp = HubForm.RoundedPath(rowR, S(7)))
                    using (SolidBrush rb = new SolidBrush(light ? MixColor(pal.Bg1, pal.Accent, 0.14f) : Color.FromArgb(34, pal.Accent))) g.FillPath(rb, rp);
                }
                Rectangle covR = new Rectangle(rowR.X + S(3), rowR.Y + S(2), S(21), S(21));
                using (GraphicsPath cp = HubForm.RoundedPath(covR, S(6)))
                using (LinearGradientBrush cb = new LinearGradientBrush(new Rectangle(covR.X, covR.Y, covR.Width, covR.Height + 1), MixColor(qcols[idx % qcols.Length], Color.White, 0.2f), qcols[idx % qcols.Length], 90f))
                    g.FillPath(cb, cp);
                using (Font fn = F(9f, FontStyle.Bold))
                using (StringFormat sf = new StringFormat())
                using (SolidBrush wb = new SolidBrush(Color.White))
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("♪", fn, wb, new RectangleF(covR.X, covR.Y - S(0.5f), covR.Width, covR.Height), sf);
                }
                string full = Music.PlaylistNames[idx] ?? "";
                string nm = Path.GetFileNameWithoutExtension(full);
                string ar2 = I18n.T("islandPageLocalNote");
                int dash = nm.LastIndexOf(" - ");
                if (dash > 0) { ar2 = nm.Substring(dash + 3).Trim(); nm = nm.Substring(0, dash).Trim(); }
                int tx = covR.Right + S(6);
                int tw2 = rowR.Right - S(5) - tx;
                using (Font fb = F(9.5f, FontStyle.Bold))
                using (Font fa = F(8f, FontStyle.Regular))
                {
                    string nmShow = ClipToWidth(g, nm, fb, Math.Max(S(20), tw2));
                    Txt(g, nmShow, fb, on ? MixColor(pal.Accent, pal.Text, light ? 0.36f : 0.3f) : pal.Text, tx, rowR.Y + S(3));
                    string arShow = ClipToWidth(g, ar2, fa, Math.Max(S(20), tw2));
                    Txt(g, arShow, fa, pal.Sub, tx, rowR.Y + S(13));
                }
                if (on)
                {
                    using (SolidBrush db = new SolidBrush(pal.Accent)) g.FillEllipse(db, rowR.Right - S(9), rowR.Y + S(10), S(4), S(4));
                }
                int playIdx = idx;
                AddHit(rowR, "music_track", delegate { Music.PlayIndex(playIdx); });
            }
        }

        // 中间曲目信息与控件
        int tx0 = albumR.Right + S(17);
        int tw0 = Math.Max(S(120), qx - S(17) - tx0);
        int ty0 = bodyY + S(2);
        using (Font ft = F(17f, FontStyle.Bold))
            Txt(g, ClipToWidth(g, title, ft, tw0 - S(24)), ft, pal.Text, tx0, ty0);
        using (Font fa = F(10.5f, FontStyle.Regular))
            Txt(g, ClipToWidth(g, artist, fa, tw0 - S(24)), fa, pal.Sub, tx0, ty0 + S(23));
        using (Font fh = F(15f, FontStyle.Regular))
            Txt(g, "♡", fh, MixColor(pal.Accent, Color.White, 0.1f), tx0 + tw0 - S(16), ty0 + S(1));

        // 进度条
        int py = bodyY + S(51);
        Rectangle barR = new Rectangle(tx0, py, tw0, S(4));
        using (GraphicsPath bp = HubForm.RoundedPath(barR, S(2)))
        using (SolidBrush bb = new SolidBrush(light ? Color.FromArgb(26, pal.Text) : Color.FromArgb(36, 255, 255, 255))) g.FillPath(bb, bp);
        float ratio = Music.LenSec > 0 ? Math.Max(0f, Math.Min(1f, (float)Music.PosSec / Music.LenSec)) : 0f;
        int fillW = (int)Math.Round(tw0 * ratio);
        if (fillW > 0)
        {
            using (GraphicsPath fp = HubForm.RoundedPath(new Rectangle(tx0, py, Math.Max(S(4), fillW), S(4)), S(2)))
            using (LinearGradientBrush fb = new LinearGradientBrush(new Rectangle(tx0, py, Math.Max(1, fillW), S(4) + 1), MixColor(pal.Accent, Color.White, 0.3f), pal.Accent, 0f))
                g.FillPath(fb, fp);
        }
        float thumbX = tx0 + tw0 * ratio;
        float td = Sf(9);
        using (SolidBrush hb = new SolidBrush(Color.White)) g.FillEllipse(hb, thumbX - td / 2f, py + S(2) - td / 2f, td, td);
        using (Pen ring = new Pen(pal.Accent, Math.Max(1.2f, Sf(2f)))) g.DrawEllipse(ring, thumbX - td / 2f - Sf(1f), py + S(2) - td / 2f - Sf(1f), td + Sf(2f), td + Sf(2f));
        musicSeekRect = new Rectangle(tx0 - S(4), py - S(8), tw0 + S(8), S(20));
        AddHit(musicSeekRect, "music_seek", null);
        using (Font ft2 = F(9.5f, FontStyle.Regular))
        {
            Txt(g, FmtSec(Music.PosSec), ft2, pal.Sub, tx0, py + S(8));
            string total = FmtSec(Music.LenSec);
            float totW = MW(g, total, ft2);
            Txt(g, total, ft2, pal.Sub, tx0 + tw0 - totW, py + S(8));
        }

        // 控制按钮
        int by = Math.Min(bodyY + S(80), r.Bottom - S(32));
        int prevS = S(27), playS = S(34), gap = S(9);
        Rectangle pr = new Rectangle(tx0, by + (playS - prevS) / 2, prevS, prevS);
        DrawRoundButton(g, pr, false, false, delegate { if (Music.Prev != null) Music.Prev(); Invalidate(); }, "music_prev", "prev", "", pal, mp, I18n.T("islandMusicTipPrev"));
        Rectangle plr = new Rectangle(pr.Right + gap, by, playS, playS);
        DrawRoundButton(g, plr, true, true, delegate { if (Music.Toggle != null) Music.Toggle(); Invalidate(); }, "music_play", playing ? "pause" : "play", "", pal, mp, I18n.T(playing ? "islandMusicTipPause" : "islandMusicTipPlay"));
        Rectangle nr = new Rectangle(plr.Right + gap, pr.Y, prevS, prevS);
        DrawRoundButton(g, nr, false, false, delegate { if (Music.Next != null) Music.Next(); Invalidate(); }, "music_next", "next", "", pal, mp, I18n.T("islandMusicTipNext"));

        int pMode = Music.PlayMode;
        string pModeIcon = pMode == 1 ? "mode_shuffle" : (pMode == 2 ? "mode_repeat" : "mode_seq");
        string pModeTip = I18n.T(pMode == 1 ? "islandMusicTipModeShuffle" : (pMode == 2 ? "islandMusicTipModeRepeat" : "islandMusicTipModeSeq"));
        int modeS = S(24);
        Rectangle mr = new Rectangle(nr.Right + S(6), by + (playS - modeS) / 2, modeS, modeS);
        DrawRoundButton(g, mr, false, false, delegate { Music.CyclePlayMode(); Invalidate(); }, "music_mode", pModeIcon, "", pal, mp, pModeTip);

        int bx = mr.Right + S(14);
        int bw = S(54), bh = S(24);
        if (bx + bw <= tx0 + tw0)
        {
            DrawRoundButton(g, new Rectangle(bx, by + (playS - bh) / 2, bw, bh), false, false, delegate { Music.AddFiles(); Invalidate(); }, "music_add", "", I18n.T("islandPageAdd"), pal, mp, I18n.T("islandMusicTipAdd"));
            bx += bw + S(6);
            int fw = S(44);
            if (bx + fw <= tx0 + tw0)
                DrawRoundButton(g, new Rectangle(bx, by + (playS - bh) / 2, fw, bh), false, false, delegate { Music.AddFolder(); Invalidate(); }, "music_folder", "", I18n.T("islandPageFolder"), pal, mp, I18n.T("islandMusicTipFolder"));
        }

        // 歌词区：控制按钮下方显示当前/下一句歌词；没有 .lrc 时显示「暂无歌词」
        int lyY = by + playS + S(6);
        if (lyY + S(16) <= r.Bottom - S(6))
        {
            int lyMaxW = Math.Max(S(80), tw0 - S(10));
            if (!Music.HasLyrics)
            {
                string noLrc = I18n.T("islandPageNoLyrics");
                using (Font fl = F(9.2f, FontStyle.Regular))
                {
                    float lw = MW(g, noLrc, fl);
                    Txt(g, noLrc, fl, pal.Sub, tx0 + (tw0 - lw) / 2f, lyY + S(5));
                }
            }
            else
            {
                string nowL = (Music.LrcNow ?? "").Trim();
                string nextL = (Music.LrcNext ?? "").Trim();
                using (Font f1 = F(10.2f, FontStyle.Bold))
                using (Font f2 = F(8.6f, FontStyle.Regular))
                {
                    float lineY = lyY;
                    if (nowL.Length > 0)
                    {
                        string show1 = ClipToWidth(g, nowL, f1, lyMaxW);
                        float w1 = MW(g, show1, f1);
                        Txt(g, show1, f1, MixColor(pal.Accent, pal.Text, light ? 0.05f : 0.42f), tx0 + (tw0 - w1) / 2f, lineY);
                        lineY += f1.GetHeight() + S(1);
                    }
                    if (nextL.Length > 0 && lineY + f2.GetHeight() <= r.Bottom - S(6))
                    {
                        string show2 = ClipToWidth(g, nextL, f2, lyMaxW);
                        float w2 = MW(g, show2, f2);
                        Txt(g, show2, f2, pal.Sub, tx0 + (tw0 - w2) / 2f, lineY);
                    }
                }
            }
        }
        DrawMusicTip(g, r, pal, light, left, right);
    }

    // ---- 岛内页：待办（仅喝水 + 活动提醒）----
    void DrawTodoSwitch(Graphics g, Rectangle r, bool on, Color onCol, IslandPalette.Spec pal)
    {
        bool light = IsLightColor(pal.Bg1);
        using (GraphicsPath gp = HubForm.RoundedPath(r, r.Height / 2))
        using (SolidBrush b = new SolidBrush(on ? onCol : (light ? Color.FromArgb(50, pal.Text) : Color.FromArgb(38, 255, 255, 255))))
            g.FillPath(b, gp);
        float d = r.Height - S(4);
        float dx = on ? r.Right - d - S(2) : r.X + S(2);
        using (SolidBrush kb = new SolidBrush(Color.White)) g.FillEllipse(kb, dx, r.Y + S(2), d, d);
    }

    // 格格提醒页头：打开日历的小图标按钮（暖橙渐变日历徽标，悬停抬起 + 柔光）
    void DrawTodoCalendarButton(Graphics g, Rectangle r, IslandPalette.Spec pal, bool hover)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            int inset = hover ? S(1) : 0;
            Rectangle br = Rectangle.Inflate(r, -inset, -inset);
            if (hover)
            {
                using (GraphicsPath hp = HubForm.RoundedPath(Rectangle.Inflate(r, S(4), S(4)), S(13)))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(48, 255, 136, 78)))
                    g.FillPath(hb, hp);
            }
            using (GraphicsPath sp = HubForm.RoundedPath(new Rectangle(r.X, r.Y + S(2), r.Width, r.Height), S(9)))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(hover ? 74 : 46, 28, 12, 8)))
                g.FillPath(sb, sp);

            Color c1 = hover ? Color.FromArgb(255, 187, 108) : Color.FromArgb(255, 158, 90);
            Color c2 = hover ? Color.FromArgb(246, 95, 62) : Color.FromArgb(226, 70, 52);
            using (GraphicsPath gp = HubForm.RoundedPath(br, S(9)))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(br.X, br.Y, br.Width, br.Height + 1), c1, c2, 55f))
                    g.FillPath(bg, gp);
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(gp, CombineMode.Intersect);
                    using (LinearGradientBrush gl = new LinearGradientBrush(new Rectangle(br.X, br.Y, br.Width, br.Height / 2 + 1), Color.FromArgb(118, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillRectangle(gl, br.X, br.Y, br.Width, br.Height / 2 + 1);
                }
                finally { g.Restore(st); }
                using (Pen rim = new Pen(Color.FromArgb(hover ? 165 : 100, 255, 255, 255), Math.Max(1f, Sf(1f)))) g.DrawPath(rim, gp);
                using (Pen edge = new Pen(Color.FromArgb(42, 118, 24, 12), Math.Max(1f, Sf(0.8f)))) g.DrawPath(edge, gp);
            }

            // 白色日历：圆角页身 + 顶部两个挂环 + 日期圆点（带细微投影）
            float isz = Sf(hover ? 15.6f : 14.4f);
            RectangleF ir = new RectangleF(br.X + (br.Width - isz) / 2f, br.Y + (br.Height - isz) / 2f, isz, isz);
            DrawTodoCalendarGlyph(g, ir, Color.FromArgb(62, 104, 22, 10), Sf(0.8f));
            DrawTodoCalendarGlyph(g, ir, Color.White, 0f);
        }
        finally { g.SmoothingMode = old; }
    }

    void DrawTodoCalendarGlyph(Graphics g, RectangleF ir, Color col, float dy)
    {
        float x = ir.X, y = ir.Y + dy, w = ir.Width, h = ir.Height;
        RectangleF bodyF = new RectangleF(x + w * 0.08f, y + h * 0.17f, w * 0.84f, h * 0.75f);
        Rectangle bodyR = Rectangle.Round(bodyF);
        float sw = Math.Max(1.2f, Sf(1.35f));
        using (GraphicsPath bp = HubForm.RoundedPath(bodyR, Math.Max(2, (int)Math.Round(w * 0.16f))))
        {
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(38, col.R, col.G, col.B))) g.FillPath(fill, bp);
            using (Pen pen = new Pen(col, sw)) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, bp); }
        }
        using (Pen pen = new Pen(col, sw))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
            g.DrawLine(pen, x + w * 0.30f, y + h * 0.05f, x + w * 0.30f, y + h * 0.23f);
            g.DrawLine(pen, x + w * 0.70f, y + h * 0.05f, x + w * 0.70f, y + h * 0.23f);
            g.DrawLine(pen, x + w * 0.10f, y + h * 0.40f, x + w * 0.90f, y + h * 0.40f);
        }
        using (SolidBrush db = new SolidBrush(Color.FromArgb(230, col.R, col.G, col.B)))
        {
            float dd = Math.Max(1.4f, w * 0.105f);
            float ddy = y + h * 0.58f;
            g.FillEllipse(db, x + w * 0.29f - dd / 2f, ddy, dd, dd);
            g.FillEllipse(db, x + w * 0.50f - dd / 2f, ddy, dd, dd);
            g.FillEllipse(db, x + w * 0.71f - dd / 2f, ddy, dd, dd);
        }
    }

    void DrawTodoCard(Graphics g, Rectangle card, bool water, IslandPalette.Spec pal)
    {
        bool light = IsLightColor(pal.Bg1);
        Color tint = water ? Color.FromArgb(52, 168, 255) : pal.Accent;
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (GraphicsPath cp = HubForm.RoundedPath(card, S(16)))
            {
                using (SolidBrush bg = new SolidBrush(light ? MixColor(pal.Bg1, tint, 0.10f) : MixColor(pal.Bg2, tint, 0.13f)))
                    g.FillPath(bg, cp);
                using (Pen pen = new Pen(Color.FromArgb(water ? 66 : 74, tint), Math.Max(1f, Sf(1.1f)))) g.DrawPath(pen, cp);
            }
        }
        finally { g.SmoothingMode = old; }

        int pad = S(12);
        int cx = card.X + pad, cy = card.Y + S(10);
        int isz = S(31);
        Color iconC1 = water ? Color.FromArgb(94, 210, 255) : MixColor(pal.Accent, Color.White, 0.18f);
        Color iconC2 = water ? Color.FromArgb(36, 142, 232) : MixColor(pal.Accent, Color.Black, 0.05f);
        using (GraphicsPath ip = HubForm.RoundedPath(new Rectangle(cx, cy, isz, isz), S(9)))
        using (LinearGradientBrush ib = new LinearGradientBrush(new Rectangle(cx, cy, isz, isz), iconC1, iconC2, 55f))
            g.FillPath(ib, ip);
        // 图标符号
        RectangleF ir = new RectangleF(cx, cy, isz, isz);
        if (water)
        {
            using (GraphicsPath dp = new GraphicsPath())
            using (SolidBrush wb = new SolidBrush(Color.White))
            {
                dp.AddBezier(Pt(ir, 12, 4.5f), Pt(ir, 16.4f, 10f), Pt(ir, 18.2f, 12.8f), Pt(ir, 18.2f, 15.1f));
                dp.AddBezier(Pt(ir, 18.2f, 15.1f), Pt(ir, 18.2f, 18.6f), Pt(ir, 15.4f, 20.6f), Pt(ir, 12, 20.6f));
                dp.AddBezier(Pt(ir, 12, 20.6f), Pt(ir, 8.6f, 20.6f), Pt(ir, 5.8f, 18.6f), Pt(ir, 5.8f, 15.1f));
                dp.AddBezier(Pt(ir, 5.8f, 15.1f), Pt(ir, 5.8f, 12.8f), Pt(ir, 7.6f, 10f), Pt(ir, 12, 4.5f));
                dp.CloseFigure();
                g.FillPath(wb, dp);
                using (Pen hp = new Pen(Color.FromArgb(110, 255, 255, 255), Math.Max(1.1f, Sf(1.4f))))
                {
                    hp.StartCap = LineCap.Round; hp.EndCap = LineCap.Round;
                    g.DrawArc(hp, cx + isz * 0.31f, cy + isz * 0.43f, isz * 0.28f, isz * 0.30f, 20, 80);
                }
            }
        }
        else
        {
            using (Pen wp = new Pen(Color.White, Math.Max(1.4f, Sf(1.9f))))
            using (SolidBrush wb = new SolidBrush(Color.White))
            {
                wp.StartCap = LineCap.Round; wp.EndCap = LineCap.Round; wp.LineJoin = LineJoin.Round;
                g.FillEllipse(wb, cx + isz * 0.50f, cy + isz * 0.16f, isz * 0.17f, isz * 0.17f);
                g.DrawLine(wp, cx + isz * 0.42f, cy + isz * 0.38f, cx + isz * 0.56f, cy + isz * 0.34f);
                g.DrawLine(wp, cx + isz * 0.44f, cy + isz * 0.40f, cx + isz * 0.30f, cy + isz * 0.64f);
                g.DrawLine(wp, cx + isz * 0.46f, cy + isz * 0.42f, cx + isz * 0.62f, cy + isz * 0.50f);
                g.DrawLine(wp, cx + isz * 0.30f, cy + isz * 0.64f, cx + isz * 0.44f, cy + isz * 0.82f);
                g.DrawLine(wp, cx + isz * 0.72f, cy + isz * 0.86f, cx + isz * 0.70f, cy + isz * 0.60f);
            }
        }

        bool enabled = water ? AppData.RemindWater : AppData.RemindActivity;
        int min = Math.Max(1, water ? AppData.RemindWaterMin : AppData.RemindActivityMin);
        int titleX = cx + isz + S(8);
        using (Font ft = F(12.5f, FontStyle.Bold))
            Txt(g, I18n.T(water ? "islandPageWater" : "islandPageMove"), ft, pal.Text, titleX, cy + S(1));
        using (Font fs = F(9.5f, FontStyle.Regular))
            Txt(g, I18n.F("islandPageEveryFmt", min), fs, pal.Sub, titleX, cy + S(17));

        // 开关
        Rectangle swR = new Rectangle(card.Right - S(13) - S(28), cy + S(7), S(28), S(16));
        DrawTodoSwitch(g, swR, enabled, water ? Color.FromArgb(47, 157, 234) : pal.Accent, pal);
        bool isWater = water;
        AddHit(Rectangle.Inflate(swR, S(5), S(5)), "todo_toggle", delegate
        {
            ReminderEngine.SetEnabled(!isWater, !(isWater ? AppData.RemindWater : AppData.RemindActivity));
            Invalidate();
        });

        // 主要数据行
        int my = card.Y + S(50);
        int cups = water ? ReminderEngine.CupsToday() : 0;
        if (water)
        {
            using (Font fb = F(19f, FontStyle.Bold))
            using (Font fu = F(10.5f, FontStyle.Regular))
            {
                string cs = cups.ToString();
                float bw = MW(g, cs, fb);
                Txt(g, cs, fb, pal.Text, cx, my);
                Txt(g, I18n.T("islandPageCupsUnit"), fu, pal.Sub, cx + bw + S(5), my + S(7));
                int cupX = cx + (int)bw + S(5) + (int)MW(g, I18n.T("islandPageCupsUnit"), fu) + S(12);
                for (int i = 0; i < 8 && cupX + i * S(10) < card.Right - S(90); i++)
                {
                    bool full = i < Math.Min(8, cups);
                    Rectangle cr = new Rectangle(cupX + i * S(10), my + S(3), S(7), S(9));
                    using (GraphicsPath cgp = HubForm.RoundedPath(cr, S(2)))
                    using (SolidBrush cb = new SolidBrush(full ? Color.FromArgb(74, 196, 246) : (light ? Color.FromArgb(32, pal.Text) : Color.FromArgb(34, 255, 255, 255))))
                        g.FillPath(cb, cgp);
                }
            }
            using (Font fn = F(9.5f, FontStyle.Regular))
            {
                string nx = enabled ? I18n.F("islandPageNextFmt", ReminderEngine.NextWater.ToString("HH:mm")) : I18n.T("islandPageOff");
                float nw = MW(g, nx, fn);
                Txt(g, nx, fn, pal.Sub, card.Right - S(13) - nw, my + S(7));
            }
        }
        else
        {
            DateTime next = ReminderEngine.NextActivity;
            int remMin = (int)Math.Ceiling((next - DateTime.Now).TotalMinutes);
            if (remMin < 0) remMin = 0;
            using (Font fb = F(19f, FontStyle.Bold))
                Txt(g, next.ToString("HH:mm"), fb, pal.Text, cx, my);
            using (Font fn = F(9.5f, FontStyle.Regular))
            {
                string nx = enabled ? I18n.F("islandPageNextInFmt", remMin) : I18n.T("islandPageOff");
                float nw = MW(g, nx, fn);
                Txt(g, nx, fn, pal.Sub, card.Right - S(13) - nw, my + S(9));
            }
        }

        // 进度线
        int ly = card.Y + S(82);
        int lw = card.Width - pad * 2;
        using (GraphicsPath lp = HubForm.RoundedPath(new Rectangle(cx, ly, lw, S(4)), S(2)))
        using (SolidBrush lb = new SolidBrush(light ? Color.FromArgb(26, pal.Text) : Color.FromArgb(24, 255, 255, 255))) g.FillPath(lb, lp);
        double ratio = water ? Math.Min(1.0, cups / 8.0) : ReminderEngine.ActivityProgress;
        int fw = (int)Math.Round(lw * ratio);
        if (fw > 0)
        {
            using (GraphicsPath fp = HubForm.RoundedPath(new Rectangle(cx, ly, Math.Max(S(4), fw), S(4)), S(2)))
            using (LinearGradientBrush fb = new LinearGradientBrush(new Rectangle(cx, ly, Math.Max(1, fw), S(4) + 1), water ? Color.FromArgb(124, 219, 255) : MixColor(pal.Accent, Color.White, 0.25f), water ? Color.FromArgb(47, 157, 234) : pal.Accent, 0f))
                g.FillPath(fb, fp);
        }

        // 次行
        using (Font fs = F(9f, FontStyle.Regular))
        {
            string l1 = water ? I18n.F("islandPageTodayWaterFmt", cups * 200) : I18n.F("islandPageLastMoveFmt", ReminderEngine.LastActivityAt.ToString("HH:mm"));
            string l2 = water ? I18n.T("islandPageGoal") : I18n.F("islandPageIntervalFmt", min);
            Txt(g, l1, fs, pal.Sub, cx, ly + S(7));
            float w2 = MW(g, l2, fs);
            Txt(g, l2, fs, pal.Sub, card.Right - pad - w2, ly + S(7));
        }

        // 操作按钮
        int ay = card.Bottom - S(10) - S(24);
        int bw2 = water ? S(62) : S(72), bw3 = S(88), gap = S(7);
        Color btnC1 = water ? Color.FromArgb(100, 212, 255) : MixColor(pal.Accent, Color.White, 0.18f);
        Color btnC2 = water ? Color.FromArgb(42, 152, 232) : pal.Accent;
        Rectangle b1 = new Rectangle(cx, ay, bw2, S(24));
        using (GraphicsPath gp = HubForm.RoundedPath(b1, S(12)))
        using (LinearGradientBrush gb = new LinearGradientBrush(new Rectangle(b1.X, b1.Y, b1.Width, b1.Height + 1), btnC1, btnC2, 90f))
            g.FillPath(gb, gp);
        string t1 = water ? I18n.T("islandPageAddCup") : I18n.T("islandPageDoneMove");
        using (Font f = F(10f, FontStyle.Bold))
        {
            float tw = MW(g, t1, f);
            Txt(g, t1, f, water ? Color.FromArgb(5, 33, 51) : pal.OnAccent, b1.X + (b1.Width - tw) / 2f, b1.Y + (b1.Height - f.GetHeight()) / 2f + S(0.5f));
        }
        AddHit(b1, water ? "todo_cup" : "todo_done", delegate
        {
            if (isWater) ReminderEngine.AddWaterCup(); else ReminderEngine.DoneActivity();
            Invalidate();
        });
        Rectangle b2 = new Rectangle(b1.Right + gap, ay, bw3, S(24));
        using (GraphicsPath gp = HubForm.RoundedPath(b2, S(12)))
        {
            using (SolidBrush bg = new SolidBrush(light ? Color.FromArgb(18, pal.Text) : Color.FromArgb(15, 255, 255, 255))) g.FillPath(bg, gp);
            using (Pen pen = new Pen(light ? Color.FromArgb(28, pal.Text) : Color.FromArgb(24, 255, 255, 255), Math.Max(1f, Sf(1f)))) g.DrawPath(pen, gp);
        }
        string t2 = I18n.T("islandPageSnooze");
        using (Font f = F(10f, FontStyle.Regular))
        {
            float tw = MW(g, t2, f);
            Txt(g, t2, f, pal.Text, b2.X + (b2.Width - tw) / 2f, b2.Y + (b2.Height - f.GetHeight()) / 2f + S(0.5f));
        }
        AddHit(b2, water ? "todo_snooze_water" : "todo_snooze_move", delegate
        {
            ReminderEngine.Snooze(!isWater, 10);
            Invalidate();
        });
    }

    void PaintTodoPage(Graphics g, Rectangle r, IslandPalette.Spec pal, int left, int right, int top, Point mp)
    {
        int en = (AppData.RemindActivity ? 1 : 0) + (AppData.RemindWater ? 1 : 0);
        string pillText = I18n.F("islandPageEnabledFmt", en);
        int headerRight = right - S(32);
        DrawPageHeader(g, left, headerRight, top, I18n.T("islandPageTodoTitle"), I18n.T("islandPageTodoSub"), pillText, false, pal);

        // 页头「打开日历」小图标：排在状态胶囊左侧，悬停显示提示
        int pillW;
        using (Font fp = F(10f, FontStyle.Regular)) pillW = (int)Math.Ceiling(MW(g, pillText, fp)) + S(18);
        int headerCy = top + S(11);
        Rectangle calR = new Rectangle(headerRight - pillW - S(8) - S(26), headerCy - S(13), S(26), S(26));
        Rectangle calHit = Rectangle.Inflate(calR, S(3), S(3));
        bool calHover = calHit.Contains(mp);
        DrawTodoCalendarButton(g, calR, pal, calHover);
        AddHit(calHit, "todo_calendar", delegate
        {
            if (TodoCalendarJumpForProbe != null) TodoCalendarJumpForProbe();
            if (AppData.EventsEnabled && TrayApp.Current != null)
            {
                TrayApp.Current.OpenCalendar();
                CollapseNow();
            }
        });

        int gap = S(14);
        int cw = (right - left - gap) / 2;
        int cardH = Math.Min(S(139), r.Bottom - S(14) - (top + S(31)));
        if (cardH < S(108)) cardH = S(108);
        Rectangle wc = new Rectangle(left, top + S(31), cw, cardH);
        Rectangle mc = new Rectangle(wc.Right + gap, wc.Y, right - (wc.Right + gap), cardH);
        DrawTodoCard(g, wc, true, pal);
        DrawTodoCard(g, mc, false, pal);
        if (en == 0)
        {
            using (Font f = F(9.5f, FontStyle.Regular))
            {
                string s = I18n.T("islandPageNoRemind");
                float tw = MW(g, s, f);
                Txt(g, s, f, pal.Sub, left + (right - left - tw) / 2f, r.Bottom - S(16));
            }
        }
        if (calHover) DrawTipBox(g, I18n.T("islandTodoCalendarTip"), calR, pal);
    }

    // ---- 岛内页：天气（今日时段 / 未来 7 天）----
    void DrawWeatherTabs(Graphics g, int right, int top, IslandPalette.Spec pal)
    {
        int w = S(128), h = S(24);
        Rectangle tr = new Rectangle(right - w, top, w, h);
        bool light = IsLightColor(pal.Bg1);
        using (GraphicsPath gp = HubForm.RoundedPath(tr, S(9)))
        using (SolidBrush b = new SolidBrush(light ? Color.FromArgb(18, pal.Text) : Color.FromArgb(18, 255, 255, 255))) g.FillPath(b, gp);
        int pad = S(2), segW = (w - pad * 2 - S(2)) / 2, segH = h - pad * 2;
        for (int i = 0; i < 2; i++)
        {
            bool on = (i == 0) == (weatherTab == "hour");
            Rectangle sr = new Rectangle(tr.X + pad + i * (segW + S(2)), tr.Y + pad, segW, segH);
            if (on)
            {
                using (GraphicsPath sp = HubForm.RoundedPath(sr, S(7)))
                using (SolidBrush sb = new SolidBrush(light ? Color.White : Color.FromArgb(38, 255, 255, 255))) g.FillPath(sb, sp);
            }
            string txt = I18n.T(i == 0 ? "islandPageWeatherHour" : "islandPageWeatherDay");
            using (Font f = F(10f, on ? FontStyle.Bold : FontStyle.Regular))
            {
                float tw = MW(g, txt, f);
                Txt(g, txt, f, on ? pal.Text : pal.Sub, sr.X + (sr.Width - tw) / 2f, sr.Y + (sr.Height - f.GetHeight()) / 2f + S(0.5f));
            }
            string tab = i == 0 ? "hour" : "day";
            AddHit(sr, i == 0 ? "wx_hour" : "wx_day", delegate { weatherTab = tab; weatherHourOffset = 0; weatherDaySel = 0; Invalidate(); });
        }
    }

    string WeekName(DateTime d, bool todayWord)
    {
        if (todayWord && d.Date == DateTime.Today) return I18n.T("islandPageWeatherToday");
        if (En)
        {
            string[] we = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };
            return we[(int)d.DayOfWeek];
        }
        string[] wz = { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
        return wz[(int)d.DayOfWeek];
    }

    // ---- 岛内天气页：图形化着装建议 ----
    static readonly string[] OutfitBandKeys = { "freezing", "cold", "chilly", "cool", "mild", "comfortable", "warm", "hot" };
    static readonly string[][] OutfitItems = new string[][]
    {
        new string[] { "down", "thermalpants", "hat", "gloves" },
        new string[] { "down", "sweater", "thermalpants", "scarf" },
        new string[] { "down", "sweater", "pants", "scarf" },
        new string[] { "jacket", "longsleeve", "pants", "scarf" },
        new string[] { "thincoat", "longsleeve", "pants" },
        new string[] { "shirt", "pants", "thincoat" },
        new string[] { "tshirt", "shorts", "sunglasses" },
        new string[] { "tshirt", "shorts", "sunglasses", "sunhat" }
    };

    public static string OutfitBandKeyForTempForProbe(double t) { return OutfitBandKeys[OutfitBandIndex(t)]; }

    public string WeatherOutfitForProbe
    {
        get
        {
            CsDay d; bool isToday;
            if (SelectedWeatherDay(out d, out isToday) && !isToday)
            {
                double dt = (d.Hi + d.Lo) / 2.0;
                return OutfitBandKeys[OutfitBandIndex(dt)];
            }
            double t;
            return TryWeatherTemp(CsWeather.Current, out t) ? OutfitBandKeys[OutfitBandIndex(t)] : "";
        }
    }

    // 当前天气建议对应的日期：时段页/今天用实时数据，7 日页选中未来某天则用当日高低温
    bool SelectedWeatherDay(out CsDay day, out bool isToday)
    {
        day = null; isToday = true;
        CsWeatherInfo w = CsWeather.Current;
        if (w == null || w.Daily == null || w.Daily.Count == 0) return false;
        int idx = weatherTab == "day" ? weatherDaySel : 0;
        if (idx < 0 || idx >= w.Daily.Count) idx = 0;
        day = w.Daily[idx];
        isToday = weatherTab != "day" || idx == 0;
        return true;
    }

    static int OutfitBandIndex(double t)
    {
        if (t < 0) return 0;
        if (t < 5) return 1;
        if (t < 10) return 2;
        if (t < 15) return 3;
        if (t < 20) return 4;
        if (t < 25) return 5;
        if (t < 30) return 6;
        return 7;
    }

    static Color OutfitAccent(int idx)
    {
        switch (idx)
        {
            case 0: return Color.FromArgb(92, 112, 218);
            case 1: return Color.FromArgb(70, 129, 220);
            case 2: return Color.FromArgb(62, 149, 222);
            case 3: return Color.FromArgb(58, 170, 218);
            case 4: return Color.FromArgb(54, 184, 186);
            case 5: return Color.FromArgb(52, 180, 126);
            case 6: return Color.FromArgb(240, 163, 60);
            default: return Color.FromArgb(242, 114, 72);
        }
    }

    static Color OutfitMercury(int idx)
    {
        if (idx <= 2) return Color.FromArgb(168, 222, 255);
        if (idx <= 4) return Color.FromArgb(150, 236, 226);
        if (idx == 5) return Color.FromArgb(170, 242, 188);
        return Color.FromArgb(255, 224, 150);
    }

    static bool TryParseWeatherTemp(string s, out double v)
    {
        v = 0;
        if (string.IsNullOrEmpty(s)) return false;
        Match m = Regex.Match(s, "-?\\d+(\\.\\d+)?");
        if (!m.Success) return false;
        return double.TryParse(m.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
    }

    static bool TryWeatherTemp(CsWeatherInfo w, out double temp)
    {
        temp = 20;
        if (w == null) return false;
        if (TryParseWeatherTemp(w.Temp, out temp)) return true;
        if (w.Daily != null && w.Daily.Count > 0)
        {
            temp = (w.Daily[0].Hi + w.Daily[0].Lo) / 2.0;
            return true;
        }
        if (w.Hourly != null && w.Hourly.Count > 0)
        {
            DateTime nowH = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, DateTime.Now.Hour, 0, 0);
            for (int i = 0; i < w.Hourly.Count; i++)
                if (w.Hourly[i].Time >= nowH && TryParseWeatherTemp(w.Hourly[i].Temp, out temp)) return true;
            if (TryParseWeatherTemp(w.Hourly[0].Temp, out temp)) return true;
        }
        return false;
    }

    static bool IsRainCode(int code)
    {
        return (code >= 51 && code <= 67) || (code >= 80 && code <= 82) || (code >= 95 && code <= 99);
    }

    static bool WeatherRainLikely(CsWeatherInfo w)
    {
        if (w == null) return false;
        string txt = (w.Text ?? "").ToLowerInvariant();
        if (txt.IndexOf("雨") >= 0 || txt.IndexOf("雷") >= 0 || txt.Contains("rain") || txt.Contains("shower") || txt.Contains("drizzle") || txt.Contains("thunder"))
            return true;
        if (w.Daily != null && w.Daily.Count > 0 && IsRainCode(w.Daily[0].Code)) return true;
        if (w.Hourly != null)
        {
            DateTime now = DateTime.Now;
            int nowH = now.Hour;
            for (int i = 0; i < w.Hourly.Count; i++)
            {
                CsHour h = w.Hourly[i];
                if (h.Time.Date != now.Date) continue;
                int dh = h.Time.Hour - nowH;
                if (dh < 0 || dh > 8) continue;
                if (IsRainCode(h.Code) || h.Precip >= 45) return true;
            }
        }
        return false;
    }

    static bool SunUmbrellaRecommended(CsWeatherInfo w)
    {
        if (w == null) return false;
        double uv = Math.Max(w.Uv, w.UvMax);
        if (uv >= 6) return true;
        string txt = w.Text ?? "";
        return uv >= 5 && (txt.IndexOf("晴") >= 0 || txt.ToLowerInvariant().Contains("sun") || txt.ToLowerInvariant().Contains("clear"));
    }

    static bool OutfitRainy(CsWeatherInfo w) { return WeatherRainLikely(w); }

    // 指定日期的出行建议：今天沿用实时/逐小时判断；未来某天按当日天气码与当日最高紫外线
    public static bool WeatherRainLikelyDay(CsWeatherInfo w, CsDay d, bool today)
    {
        if (today)
        {
            if (WeatherRainLikely(w)) return true;
            if (d != null && (IsRainCode(d.Code) || d.Glyph == "☂" || d.Glyph == "⚡")) return true;
            return false;
        }
        if (d == null) return false;
        return IsRainCode(d.Code) || d.Glyph == "☂" || d.Glyph == "⚡";
    }

    public static bool SunUmbrellaRecommendedDay(CsWeatherInfo w, CsDay d, bool today)
    {
        if (today) return SunUmbrellaRecommended(w);
        if (d == null || d.UvMax < 0) return false;
        if (d.UvMax >= 6) return true;
        return d.UvMax >= 5 && (d.Code == 0 || d.Code == 1);
    }

    public static bool WeatherRainLikelyForProbe(CsWeatherInfo w) { return WeatherRainLikely(w); }
    public static bool SunUmbrellaRecommendedForProbe(CsWeatherInfo w) { return SunUmbrellaRecommended(w); }

    public string WeatherUmbrellaForProbe
    {
        get
        {
            CsWeatherInfo w = CsWeather.Current;
            if (w == null) return "";
            CsDay d; bool isToday;
            CsDay sel = SelectedWeatherDay(out d, out isToday) ? d : null;
            if (WeatherRainLikelyDay(w, sel, isToday)) return "rain";
            return SunUmbrellaRecommendedDay(w, sel, isToday) ? "sun" : "none";
        }
    }

    public static string UvLevelKey(double uv)
    {
        if (uv < 3) return "low";
        if (uv < 6) return "moderate";
        if (uv < 8) return "high";
        if (uv < 11) return "veryhigh";
        return "extreme";
    }

    static Color UvAccent(string key)
    {
        switch (key)
        {
            case "low": return Color.FromArgb(58, 168, 112);
            case "moderate": return Color.FromArgb(224, 158, 44);
            case "high": return Color.FromArgb(236, 124, 44);
            case "veryhigh": return Color.FromArgb(220, 68, 64);
            default: return Color.FromArgb(146, 72, 190);
        }
    }

    public static string AqiLevelKey(int aqi)
    {
        if (aqi <= 50) return "excellent";
        if (aqi <= 100) return "good";
        if (aqi <= 150) return "light";
        if (aqi <= 200) return "moderate";
        if (aqi <= 300) return "heavy";
        return "severe";
    }

    static Color AqiAccent(string key)
    {
        switch (key)
        {
            case "excellent": return Color.FromArgb(52, 168, 108);
            case "good": return Color.FromArgb(218, 156, 42);
            case "light": return Color.FromArgb(234, 122, 48);
            case "moderate": return Color.FromArgb(220, 72, 66);
            case "heavy": return Color.FromArgb(154, 78, 186);
            default: return Color.FromArgb(132, 46, 68);
        }
    }

    void OutfitFillStroke(Graphics g, GraphicsPath p, Color fill, Color stroke, float sw)
    {
        if (fill.A > 0)
            using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
        using (Pen pen = new Pen(stroke, sw))
        {
            pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            g.DrawPath(pen, p);
        }
    }

    void OutfitStroke(Graphics g, Color c, float sw, PointF[] pts, bool closed)
    {
        using (Pen pen = new Pen(c, sw))
        {
            pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            if (closed) g.DrawPolygon(pen, pts); else g.DrawLines(pen, pts);
        }
    }

    void DrawOutfitThermo(Graphics g, RectangleF box, int band, double temp, Color tint)
    {
        float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
        Color white = Color.FromArgb(244, 255, 255, 255);
        // 白色温度计外壳
        using (Pen wp = new Pen(white, Sf(4.0f)))
        {
            wp.StartCap = LineCap.Round; wp.EndCap = LineCap.Round;
            g.DrawLine(wp, cx, cy - Sf(7f), cx, cy + Sf(2f));
        }
        using (SolidBrush wb = new SolidBrush(white)) g.FillEllipse(wb, cx - Sf(4.3f), cy + Sf(0.6f), Sf(8.6f), Sf(8.6f));
        // 内槽 + 汞柱（随温度升降）
        Color channel = MixColor(tint, Color.Black, 0.42f);
        using (Pen cp = new Pen(channel, Sf(1.7f)))
        {
            cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round;
            g.DrawLine(cp, cx, cy - Sf(6.4f), cx, cy + Sf(2.4f));
        }
        float lv = Math.Max(0.16f, Math.Min(1f, (float)((temp + 10.0) / 48.0)));
        float topY = cy - Sf(6.4f) + (1f - lv) * Sf(8.6f);
        Color merc = OutfitMercury(band);
        using (Pen mp = new Pen(merc, Sf(1.5f)))
        {
            mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round;
            g.DrawLine(mp, cx, topY, cx, cy + Sf(2.6f));
        }
        using (SolidBrush mb = new SolidBrush(merc)) g.FillEllipse(mb, cx - Sf(2.4f), cy + Sf(2.5f), Sf(4.8f), Sf(4.8f));
    }

    void DrawOutfitItem(Graphics g, RectangleF box, string kind, Color fill, Color stroke)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float sw = Math.Max(1.15f, Sf(1.2f));
        Color det = Color.FromArgb(165, stroke);
        try
        {
            switch (kind)
            {
                case "tshirt":
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddLines(new PointF[] {
                            Pt(box, 8.2f, 4.2f), Pt(box, 10.3f, 4.2f), Pt(box, 12f, 6.1f), Pt(box, 13.7f, 4.2f), Pt(box, 15.8f, 4.2f),
                            Pt(box, 20.2f, 7.2f), Pt(box, 18.5f, 10.5f), Pt(box, 16.2f, 9.2f), Pt(box, 16.2f, 20f), Pt(box, 7.8f, 20f),
                            Pt(box, 7.8f, 9.2f), Pt(box, 5.5f, 10.5f), Pt(box, 3.8f, 7.2f) });
                        p.CloseFigure();
                        OutfitFillStroke(g, p, fill, stroke, sw);
                    }
                    break;
                case "longsleeve":
                case "shirt":
                case "sweater":
                case "thincoat":
                case "jacket":
                case "down":
                    {
                        bool coat = kind == "thincoat";
                        bool down = kind == "down";
                        bool sweater = kind == "sweater";
                        bool shirt = kind == "shirt";
                        float hem = coat ? 21.2f : (down ? 20.8f : (kind == "jacket" ? 19.6f : 20f));
                        float armX = down ? 21.0f : 20.4f;
                        using (GraphicsPath p = new GraphicsPath())
                        {
                            p.AddLines(new PointF[] {
                                Pt(box, 8.0f, 4.2f), Pt(box, 10.3f, 4.2f), Pt(box, 12f, shirt ? 6.4f : 6.0f), Pt(box, 13.7f, 4.2f), Pt(box, 16.0f, 4.2f),
                                Pt(box, 19.6f, 6.8f), Pt(box, armX, 16.0f), Pt(box, 17.2f, 16.6f), Pt(box, 16.7f, 9.4f), Pt(box, 16.7f, hem),
                                Pt(box, 7.3f, hem), Pt(box, 7.3f, 9.4f), Pt(box, 6.8f, 16.6f), Pt(box, 24f - armX, 16.0f), Pt(box, 4.4f, 6.8f) });
                            p.CloseFigure();
                            OutfitFillStroke(g, p, fill, stroke, sw);
                        }
                        if (coat)
                        {
                            OutfitStroke(g, det, sw * 0.85f, new PointF[] { Pt(box, 10.2f, 4.3f), Pt(box, 12.4f, 8.2f), Pt(box, 9.4f, 7.3f) }, true);
                            OutfitStroke(g, det, sw * 0.85f, new PointF[] { Pt(box, 13.8f, 4.3f), Pt(box, 11.6f, 8.2f), Pt(box, 14.6f, 7.3f) }, true);
                            OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 12f, 8.4f), Pt(box, 12f, 21.2f) }, false);
                        }
                        else if (kind == "jacket")
                        {
                            OutfitStroke(g, det, sw * 0.9f, new PointF[] { Pt(box, 9.7f, 5.4f), Pt(box, 14.3f, 5.4f) }, false);
                            OutfitStroke(g, det, sw * 0.85f, new PointF[] { Pt(box, 12f, 5.6f), Pt(box, 12f, 19.4f) }, false);
                            OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 7.6f, 17.5f), Pt(box, 16.4f, 17.5f) }, false);
                        }
                        else if (down)
                        {
                            for (int i = 0; i < 4; i++)
                            {
                                float yy = 9.2f + i * 3.0f;
                                OutfitStroke(g, det, sw * 0.82f, new PointF[] { Pt(box, 7.6f, yy), Pt(box, 16.4f, yy) }, false);
                            }
                            OutfitStroke(g, det, sw * 0.9f, new PointF[] { Pt(box, 9.6f, 5.6f), Pt(box, 12f, 7.4f), Pt(box, 14.4f, 5.6f) }, false);
                            OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 18.4f, 10.6f), Pt(box, 18.9f, 14.4f) }, false);
                            OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 5.6f, 10.6f), Pt(box, 5.1f, 14.4f) }, false);
                        }
                        else if (sweater)
                        {
                            OutfitStroke(g, det, sw * 0.9f, new PointF[] { Pt(box, 9.6f, 5.8f), Pt(box, 12f, 7.8f), Pt(box, 14.4f, 5.8f) }, false);
                            OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 7.5f, 18.2f), Pt(box, 16.5f, 18.2f) }, false);
                            OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 17.4f, 15.2f), Pt(box, 20.1f, 14.7f) }, false);
                            OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 6.6f, 15.2f), Pt(box, 3.9f, 14.7f) }, false);
                        }
                        else if (shirt)
                        {
                            OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 12f, 7.2f), Pt(box, 12f, 19.6f) }, false);
                            using (SolidBrush db = new SolidBrush(det))
                            {
                                g.FillEllipse(db, Pt(box, 11.3f, 10.2f).X, Pt(box, 11.3f, 10.2f).Y, Sf(1.6f), Sf(1.6f));
                                g.FillEllipse(db, Pt(box, 11.3f, 14.0f).X, Pt(box, 11.3f, 14.0f).Y, Sf(1.6f), Sf(1.6f));
                            }
                        }
                    }
                    break;
                case "pants":
                case "thermalpants":
                    {
                        bool thermal = kind == "thermalpants";
                        using (GraphicsPath p = new GraphicsPath())
                        {
                            p.AddLines(new PointF[] {
                                Pt(box, thermal ? 6.8f : 7.4f, 4.0f), Pt(box, thermal ? 17.2f : 16.6f, 4.0f),
                                Pt(box, thermal ? 18.0f : 17.4f, 20.5f), Pt(box, thermal ? 13.6f : 13.2f, 20.5f),
                                Pt(box, 12f, 10.8f), Pt(box, thermal ? 10.4f : 10.8f, 20.5f), Pt(box, thermal ? 6.0f : 6.6f, 20.5f) });
                            p.CloseFigure();
                            OutfitFillStroke(g, p, fill, stroke, sw);
                        }
                        OutfitStroke(g, det, sw * 0.85f, new PointF[] { Pt(box, 7.3f, 6.4f), Pt(box, 16.7f, 6.4f) }, false);
                        if (thermal)
                        {
                            OutfitStroke(g, det, sw * 0.75f, new PointF[] { Pt(box, 8.0f, 12.0f), Pt(box, 10.4f, 12.0f) }, false);
                            OutfitStroke(g, det, sw * 0.75f, new PointF[] { Pt(box, 7.8f, 16.0f), Pt(box, 10.0f, 16.0f) }, false);
                            OutfitStroke(g, det, sw * 0.75f, new PointF[] { Pt(box, 13.6f, 12.0f), Pt(box, 16.0f, 12.0f) }, false);
                            OutfitStroke(g, det, sw * 0.75f, new PointF[] { Pt(box, 14.0f, 16.0f), Pt(box, 16.2f, 16.0f) }, false);
                        }
                    }
                    break;
                case "shorts":
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddLines(new PointF[] {
                            Pt(box, 6.8f, 5.0f), Pt(box, 17.2f, 5.0f), Pt(box, 18.2f, 15.2f), Pt(box, 13.5f, 15.2f),
                            Pt(box, 12f, 10.4f), Pt(box, 10.5f, 15.2f), Pt(box, 5.8f, 15.2f) });
                        p.CloseFigure();
                        OutfitFillStroke(g, p, fill, stroke, sw);
                        OutfitStroke(g, det, sw * 0.85f, new PointF[] { Pt(box, 6.9f, 7.4f), Pt(box, 17.1f, 7.4f) }, false);
                        OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 11.2f, 7.5f), Pt(box, 11.0f, 10.2f) }, false);
                        OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 12.8f, 7.5f), Pt(box, 13.0f, 10.2f) }, false);
                    }
                    break;
                case "scarf":
                    using (GraphicsPath loop = new GraphicsPath())
                    {
                        loop.AddBezier(Pt(box, 4.8f, 7.8f), Pt(box, 7.4f, 12.6f), Pt(box, 16.6f, 12.6f), Pt(box, 19.2f, 7.8f));
                        using (Pen po = new Pen(stroke, sw * 3.5f)) { po.StartCap = LineCap.Round; po.EndCap = LineCap.Round; g.DrawPath(po, loop); }
                        using (Pen pf = new Pen(fill, sw * 2.1f)) { pf.StartCap = LineCap.Round; pf.EndCap = LineCap.Round; g.DrawPath(pf, loop); }
                    }
                    using (GraphicsPath tail = new GraphicsPath())
                    {
                        tail.AddBezier(Pt(box, 13.2f, 10.4f), Pt(box, 13.6f, 14.0f), Pt(box, 14.6f, 17.2f), Pt(box, 15.5f, 19.8f));
                        using (Pen po = new Pen(stroke, sw * 3.5f)) { po.StartCap = LineCap.Round; po.EndCap = LineCap.Round; g.DrawPath(po, tail); }
                        using (Pen pf = new Pen(fill, sw * 2.1f)) { pf.StartCap = LineCap.Round; pf.EndCap = LineCap.Round; g.DrawPath(pf, tail); }
                    }
                    OutfitStroke(g, stroke, sw * 0.85f, new PointF[] { Pt(box, 14.6f, 20.2f), Pt(box, 14.2f, 22.4f) }, false);
                    OutfitStroke(g, stroke, sw * 0.85f, new PointF[] { Pt(box, 15.8f, 20.5f), Pt(box, 15.7f, 22.8f) }, false);
                    OutfitStroke(g, stroke, sw * 0.85f, new PointF[] { Pt(box, 17.0f, 20.0f), Pt(box, 17.2f, 22.2f) }, false);
                    break;
                case "hat":
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddLines(new PointF[] {
                            Pt(box, 5.4f, 14.2f), Pt(box, 5.8f, 10.4f), Pt(box, 7.4f, 6.8f), Pt(box, 9.8f, 4.8f), Pt(box, 12f, 4.2f),
                            Pt(box, 14.2f, 4.8f), Pt(box, 16.6f, 6.8f), Pt(box, 18.2f, 10.4f), Pt(box, 18.6f, 14.2f) });
                        p.CloseFigure();
                        OutfitFillStroke(g, p, fill, stroke, sw);
                    }
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddLines(new PointF[] { Pt(box, 4.6f, 13.2f), Pt(box, 19.4f, 13.2f), Pt(box, 19.4f, 17.6f), Pt(box, 4.6f, 17.6f) });
                        p.CloseFigure();
                        OutfitFillStroke(g, p, fill, stroke, sw);
                    }
                    using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, Pt(box, 10.2f, 2.2f).X, Pt(box, 10.2f, 2.2f).Y, Sf(3.6f), Sf(3.6f));
                    OutfitStroke(g, det, sw * 0.75f, new PointF[] { Pt(box, 8.0f, 13.5f), Pt(box, 8.0f, 17.3f) }, false);
                    OutfitStroke(g, det, sw * 0.75f, new PointF[] { Pt(box, 12.0f, 13.5f), Pt(box, 12.0f, 17.3f) }, false);
                    OutfitStroke(g, det, sw * 0.75f, new PointF[] { Pt(box, 16.0f, 13.5f), Pt(box, 16.0f, 17.3f) }, false);
                    break;
                case "sunhat":
                    using (GraphicsPath brim = new GraphicsPath())
                    {
                        brim.AddLines(new PointF[] {
                            Pt(box, 2.8f, 15.4f), Pt(box, 6.2f, 13.5f), Pt(box, 12f, 12.9f), Pt(box, 17.8f, 13.5f), Pt(box, 21.2f, 15.4f),
                            Pt(box, 18.6f, 18.2f), Pt(box, 12f, 19.2f), Pt(box, 5.4f, 18.2f) });
                        brim.CloseFigure();
                        OutfitFillStroke(g, brim, fill, stroke, sw);
                    }
                    using (GraphicsPath crown = new GraphicsPath())
                    {
                        crown.AddLines(new PointF[] {
                            Pt(box, 7.8f, 14.8f), Pt(box, 8.2f, 9.8f), Pt(box, 10f, 6.8f), Pt(box, 12f, 5.9f), Pt(box, 14f, 6.8f),
                            Pt(box, 15.8f, 9.8f), Pt(box, 16.2f, 14.8f) });
                        crown.CloseFigure();
                        OutfitFillStroke(g, crown, fill, stroke, sw);
                    }
                    OutfitStroke(g, det, sw * 0.85f, new PointF[] { Pt(box, 8.3f, 12.2f), Pt(box, 15.7f, 12.2f) }, false);
                    break;
                case "gloves":
                    using (GraphicsPath palm = new GraphicsPath())
                    {
                        palm.AddLines(new PointF[] {
                            Pt(box, 7.4f, 11.0f), Pt(box, 7.4f, 8.6f), Pt(box, 8.8f, 6.4f), Pt(box, 12.0f, 5.8f), Pt(box, 15.2f, 6.8f),
                            Pt(box, 16.6f, 9.2f), Pt(box, 16.6f, 15.8f), Pt(box, 15.2f, 17.8f), Pt(box, 12.4f, 18.4f), Pt(box, 9.8f, 17.8f), Pt(box, 7.4f, 15.8f) });
                        palm.CloseFigure();
                        OutfitFillStroke(g, palm, fill, stroke, sw);
                    }
                    using (GraphicsPath thumb = new GraphicsPath())
                    {
                        thumb.AddLines(new PointF[] { Pt(box, 7.4f, 11.0f), Pt(box, 5.2f, 10.6f), Pt(box, 3.8f, 12.0f), Pt(box, 4.2f, 13.9f), Pt(box, 6.2f, 14.4f), Pt(box, 7.4f, 13.4f) });
                        thumb.CloseFigure();
                        OutfitFillStroke(g, thumb, fill, stroke, sw);
                    }
                    using (GraphicsPath cuff = new GraphicsPath())
                    {
                        cuff.AddLines(new PointF[] { Pt(box, 7.2f, 17.4f), Pt(box, 16.8f, 17.4f), Pt(box, 16.4f, 20.6f), Pt(box, 7.6f, 20.6f) });
                        cuff.CloseFigure();
                        OutfitFillStroke(g, cuff, fill, stroke, sw);
                    }
                    OutfitStroke(g, det, sw * 0.75f, new PointF[] { Pt(box, 9.0f, 19.0f), Pt(box, 15.0f, 19.0f) }, false);
                    break;
                case "sunglasses":
                    using (SolidBrush b = new SolidBrush(fill))
                    using (Pen pen = new Pen(stroke, sw))
                    {
                        RectangleF l1 = new RectangleF(Pt(box, 3.4f, 8.8f), new SizeF(Sf(7.4f), Sf(5.4f)));
                        RectangleF l2 = new RectangleF(Pt(box, 13.2f, 8.8f), new SizeF(Sf(7.4f), Sf(5.4f)));
                        g.FillEllipse(b, l1); g.DrawEllipse(pen, l1);
                        g.FillEllipse(b, l2); g.DrawEllipse(pen, l2);
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawLines(pen, new PointF[] { Pt(box, 10.6f, 10.6f), Pt(box, 12f, 10.1f), Pt(box, 13.4f, 10.6f) });
                        g.DrawLine(pen, Pt(box, 3.6f, 10.6f), Pt(box, 2.2f, 9.6f));
                        g.DrawLine(pen, Pt(box, 20.4f, 10.6f), Pt(box, 21.8f, 9.6f));
                    }
                    OutfitStroke(g, det, sw * 0.72f, new PointF[] { Pt(box, 5.2f, 10.5f), Pt(box, 6.2f, 10.1f) }, false);
                    OutfitStroke(g, det, sw * 0.72f, new PointF[] { Pt(box, 15.0f, 10.5f), Pt(box, 16.0f, 10.1f) }, false);
                    break;
                case "umbrella":
                    using (GraphicsPath canopy = new GraphicsPath())
                    {
                        canopy.AddBezier(Pt(box, 3.2f, 12.8f), Pt(box, 4.0f, 7.2f), Pt(box, 7.8f, 4.2f), Pt(box, 12f, 4.2f));
                        canopy.AddBezier(Pt(box, 12f, 4.2f), Pt(box, 16.2f, 4.2f), Pt(box, 20.0f, 7.2f), Pt(box, 20.8f, 12.8f));
                        canopy.AddBezier(Pt(box, 20.8f, 12.8f), Pt(box, 18.6f, 10.9f), Pt(box, 15.6f, 10.9f), Pt(box, 14.4f, 12.6f));
                        canopy.AddBezier(Pt(box, 14.4f, 12.6f), Pt(box, 13.2f, 10.9f), Pt(box, 10.8f, 10.9f), Pt(box, 9.6f, 12.6f));
                        canopy.AddBezier(Pt(box, 9.6f, 12.6f), Pt(box, 8.4f, 10.9f), Pt(box, 5.4f, 10.9f), Pt(box, 3.2f, 12.8f));
                        canopy.CloseFigure();
                        OutfitFillStroke(g, canopy, fill, stroke, sw);
                    }
                    OutfitStroke(g, det, sw * 0.8f, new PointF[] { Pt(box, 12f, 4.4f), Pt(box, 12f, 12.4f) }, false);
                    using (GraphicsPath hk = new GraphicsPath())
                    {
                        hk.AddLine(Pt(box, 12f, 12.6f), Pt(box, 12f, 18.4f));
                        hk.AddBezier(Pt(box, 12f, 18.4f), Pt(box, 12f, 20.8f), Pt(box, 15.2f, 20.8f), Pt(box, 15.2f, 18.6f));
                        using (Pen pen = new Pen(stroke, sw))
                        {
                            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                            g.DrawPath(pen, hk);
                        }
                    }
                    break;
                default:
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddEllipse(Pt(box, 5f, 5f).X, Pt(box, 5f, 5f).Y, Sf(14f), Sf(14f));
                        OutfitFillStroke(g, p, fill, stroke, sw);
                    }
                    break;
            }
        }
        finally { g.SmoothingMode = old; }
    }

    void DrawOutfitSummary(Graphics g, Rectangle seg, CsWeatherInfo w, double temp, int band, bool rainy, IslandPalette.Spec pal, bool light, Color tint)
    {
        int badgeD = S(26);
        int badgeX = seg.X + S(9), badgeY = seg.Y + (seg.Height - badgeD) / 2;
        using (GraphicsPath bp = HubForm.RoundedPath(new Rectangle(badgeX, badgeY, badgeD, badgeD), S(13)))
        using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(badgeX, badgeY, badgeD, badgeD + 1),
            MixColor(tint, Color.White, 0.34f), MixColor(tint, Color.Black, 0.12f), 90f))
            g.FillPath(bg, bp);
        using (SolidBrush ring = new SolidBrush(Color.FromArgb(48, 255, 255, 255))) g.FillEllipse(ring, badgeX + S(1), badgeY + S(1), badgeD - S(2), badgeD - S(2));
        using (SolidBrush core = new SolidBrush(MixColor(tint, Color.White, 0.18f))) g.FillEllipse(core, badgeX + S(3), badgeY + S(3), badgeD - S(6), badgeD - S(6));
        DrawOutfitThermo(g, new RectangleF(badgeX, badgeY, badgeD, badgeD), band, temp, tint);

        int tx = badgeX + badgeD + S(6);
        string title = I18n.T("islandOutfitTitle") + " · " + Math.Round(temp).ToString("0") + "°";
        string label = I18n.T("islandOutfitLabel_" + OutfitBandKeys[band]);
        Color labelCol = light ? MixColor(tint, Color.Black, 0.28f) : MixColor(tint, Color.White, 0.34f);
        using (Font ft = F(8.2f, FontStyle.Regular))
        using (Font fl = F(13.2f, FontStyle.Bold))
        {
            float titleW = MW(g, title, ft), labelW = MW(g, label, fl);
            float blockH = ft.GetHeight() + S(1) + fl.GetHeight();
            float ty = seg.Y + (seg.Height - blockH) / 2f;
            Txt(g, title, ft, pal.Sub, tx, ty);
            Txt(g, label, fl, labelCol, tx, ty + ft.GetHeight() + S(1));
            int textW = (int)Math.Ceiling(Math.Max(titleW, labelW)) + S(3);

            List<string> items = new List<string>(OutfitItems[band]);
            if (rainy)
            {
                if (items.Count < 4) items.Add("umbrella");
                else items[items.Count - 1] = "umbrella";
            }
            int iconsStart = tx + textW + S(5);
            int iconsEnd = seg.Right - S(5);
            int avail = iconsEnd - iconsStart, n = items.Count;
            int gap = S(3);
            if (avail >= S(36) && n > 0)
            {
                int tw = Math.Min(S(27), (avail - (n - 1) * gap) / n);
                if (tw < S(20)) tw = Math.Max(S(18), (avail - (n - 1) * gap) / n);
                if (tw >= S(18))
                {
                    int total = n * tw + (n - 1) * gap;
                    int sx = iconsStart + (iconsEnd - iconsStart - total) / 2;
                    int tileH = S(38), tileY = seg.Y + (seg.Height - tileH) / 2;
                    Color iconFill = light ? MixColor(tint, Color.White, 0.18f) : MixColor(tint, pal.Text, 0.16f);
                    Color iconStroke = MixColor(tint, Color.Black, light ? 0.30f : 0.38f);
                    for (int i = 0; i < n; i++)
                    {
                        Rectangle tr = new Rectangle(sx + i * (tw + gap), tileY, tw, tileH);
                        using (GraphicsPath tp = HubForm.RoundedPath(tr, S(8)))
                        {
                            using (SolidBrush tb = new SolidBrush(light ? Color.FromArgb(168, 255, 255, 255) : Color.FromArgb(26, 255, 255, 255)))
                                g.FillPath(tb, tp);
                            using (Pen tpen = new Pen(Color.FromArgb(light ? 46 : 42, tint), Math.Max(1f, Sf(1f)))) g.DrawPath(tpen, tp);
                        }
                        float isz = S(16.5f);
                        RectangleF ib = new RectangleF(tr.X + (tr.Width - isz) / 2f, tr.Y + S(3.5f), isz, isz);
                        DrawOutfitItem(g, ib, items[i], iconFill, iconStroke);
                        string cap = I18n.T("islandOutfitItem_" + items[i]);
                        float cs = 6.8f;
                        using (Font fcm = F(cs, FontStyle.Regular))
                        {
                            float cw0 = MW(g, cap, fcm);
                            if (cw0 > tw - S(2)) cs = Math.Max(5.2f, cs * (tw - S(2)) / cw0 - 0.1f);
                        }
                        using (Font fc = F(cs, FontStyle.Regular))
                        {
                            float cw = MW(g, cap, fc);
                            Txt(g, cap, fc, pal.Sub, tr.X + (tr.Width - cw) / 2f, tr.Y + S(22));
                        }
                    }
                }
            }
        }
    }

    // 合并成一行：着装建议 + 带伞建议 + 紫外线 + 空气质量
    void DrawWeatherSummary(Graphics g, Rectangle card, CsWeatherInfo w, CsDay day, bool isToday, double temp, int band, IslandPalette.Spec pal, bool light)
    {
        Color tint = OutfitAccent(band);
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (GraphicsPath cp = HubForm.RoundedPath(card, S(14)))
            {
                Color c1 = MixColor(light ? pal.Bg1 : pal.Bg2, tint, light ? 0.13f : 0.17f);
                Color c2 = MixColor(light ? pal.Bg2 : pal.Bg1, tint, light ? 0.05f : 0.055f);
                using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(card.X, card.Y, card.Width, card.Height + 1), c1, c2, 0f))
                    g.FillPath(bg, cp);
                using (Pen pen = new Pen(Color.FromArgb(light ? 74 : 64, tint), Math.Max(1f, Sf(1f)))) g.DrawPath(pen, cp);
            }
            int outfitW = (int)Math.Round(card.Width * 0.385f);
            Rectangle outfitSeg = new Rectangle(card.X, card.Y, outfitW, card.Height);
            Rectangle adviceSeg = new Rectangle(card.X + outfitW, card.Y, card.Right - card.X - outfitW, card.Height);
            bool rainy = WeatherRainLikelyDay(w, day, isToday);
            DrawOutfitSummary(g, outfitSeg, w, temp, band, rainy, pal, light, tint);
            DrawWeatherAdviceInto(g, adviceSeg, w, day, isToday, pal, light);
            using (Pen dv = new Pen(light ? Color.FromArgb(26, pal.Text) : Color.FromArgb(26, 255, 255, 255), Math.Max(1f, Sf(1f))))
                g.DrawLine(dv, adviceSeg.X, card.Y + S(11), adviceSeg.X, card.Bottom - S(11));
        }
        finally { g.SmoothingMode = old; }
    }

    // ---- 岛内天气页：带伞建议 / 紫外线 / 空气质量 图形化信息条 ----
    void DrawAdviceText(Graphics g, string text, FontStyle style, Color col, int x, int y, int maxW, float size, float minSize)
    {
        if (string.IsNullOrEmpty(text) || maxW < S(10)) return;
        using (Font fm = F(size, style))
        {
            float w = MW(g, text, fm);
            if (w > maxW) size = Math.Max(minSize, size * maxW / w - 0.15f);
        }
        using (Font f = F(size, style)) Txt(g, text, f, col, x, y);
    }

    void DrawAdviceBadge(Graphics g, Rectangle box, Color tint, string kind)
    {
        using (GraphicsPath bp = HubForm.RoundedPath(box, box.Width / 2))
        using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(box.X, box.Y, box.Width, box.Height + 1),
            MixColor(tint, Color.White, 0.30f), MixColor(tint, Color.Black, 0.10f), 90f))
            g.FillPath(bg, bp);
        using (SolidBrush ring = new SolidBrush(Color.FromArgb(44, 255, 255, 255)))
            g.FillEllipse(ring, box.X + S(1), box.Y + S(1), box.Width - S(2), box.Height - S(2));
        Color stroke = Color.FromArgb(245, 255, 255, 255);
        Color fill = Color.FromArgb(64, 255, 255, 255);
        float sw = Math.Max(1.1f, Sf(1.35f));
        float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
        if (kind == "umbrella" || kind == "sunhat")
        {
            RectangleF ib = new RectangleF(box.X + box.Width * 0.15f, box.Y + box.Height * 0.13f, box.Width * 0.70f, box.Height * 0.70f);
            DrawOutfitItem(g, ib, kind, fill, stroke);
        }
        else if (kind == "sun")
        {
            float r = Sf(3.3f);
            using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
            using (Pen p = new Pen(stroke, sw))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    float x1 = cx + (float)Math.Cos(a) * r * 1.65f, y1 = cy + (float)Math.Sin(a) * r * 1.65f;
                    float x2 = cx + (float)Math.Cos(a) * r * 2.45f, y2 = cy + (float)Math.Sin(a) * r * 2.45f;
                    g.DrawLine(p, x1, y1, x2, y2);
                }
            }
        }
        else
        {
            using (Pen p = new Pen(stroke, sw))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                g.DrawLine(p, cx - Sf(7.2f), cy - Sf(4.4f), cx + Sf(5.6f), cy - Sf(4.4f));
                g.DrawLine(p, cx - Sf(7.2f), cy, cx + Sf(2.8f), cy);
                g.DrawLine(p, cx - Sf(4.6f), cy + Sf(4.4f), cx + Sf(6.4f), cy + Sf(4.4f));
                using (GraphicsPath curl = new GraphicsPath())
                {
                    curl.AddArc(cx + Sf(2.8f), cy - Sf(7.0f), Sf(5.2f), Sf(5.2f), 90, 205);
                    g.DrawPath(p, curl);
                }
            }
        }
    }

    void DrawWeatherAdviceSeg(Graphics g, Rectangle seg, string kind, Color tint, string title, string val, string sub, IslandPalette.Spec pal, bool light)
    {
        int badgeD = S(26);
        int bx = seg.X + S(8), by = seg.Y + (seg.Height - badgeD) / 2;
        DrawAdviceBadge(g, new Rectangle(bx, by, badgeD, badgeD), tint, kind);
        int tx = bx + badgeD + S(6);
        int maxW = seg.Right - tx - S(4);
        if (maxW < S(24)) return;
        Color valCol = light ? MixColor(tint, Color.Black, 0.25f) : MixColor(tint, Color.White, 0.42f);
        DrawAdviceText(g, title, FontStyle.Regular, pal.Sub, tx, seg.Y + S(6), maxW, 8.0f, 6.8f);
        DrawAdviceText(g, val, FontStyle.Bold, valCol, tx, seg.Y + S(18), maxW, 11.4f, 8.2f);
        DrawAdviceText(g, sub, FontStyle.Regular, pal.Sub, tx, seg.Y + S(34), maxW, 7.8f, 6.6f);
    }

    void DrawWeatherAdviceInto(Graphics g, Rectangle area, CsWeatherInfo w, CsDay day, bool isToday, IslandPalette.Spec pal, bool light)
    {
        bool rainy = WeatherRainLikelyDay(w, day, isToday);
        bool sunUmb = !rainy && SunUmbrellaRecommendedDay(w, day, isToday);
        Color uTint = rainy ? Color.FromArgb(58, 130, 220) : (sunUmb ? Color.FromArgb(238, 142, 48) : Color.FromArgb(64, 168, 136));
        string uVal = I18n.T(rainy ? "islandAdviceUmbrellaRain" : (sunUmb ? "islandAdviceUmbrellaSun" : "islandAdviceUmbrellaNone"));
        string uSub = I18n.T(rainy ? "islandAdviceUmbrellaRainSub" : (sunUmb ? "islandAdviceUmbrellaSunSub" : "islandAdviceUmbrellaNoneSub"));

        bool useToday = isToday || day == null || w == null;
        double uvShow = -1, uvMaxShow = -1;
        if (useToday)
        {
            if (w != null) { uvShow = w.Uv; uvMaxShow = w.UvMax; }
        }
        else uvShow = day.UvMax;
        bool hasUv = uvShow >= 0;
        string uvKey = hasUv ? UvLevelKey(uvShow) : "";
        Color uvTint = hasUv ? UvAccent(uvKey) : Color.FromArgb(120, 132, 152);
        string uvVal = hasUv ? I18n.F("islandAdviceUvValueFmt", Math.Round(uvShow).ToString("0"), I18n.T("islandAdviceUv_" + uvKey)) : I18n.T("islandAdviceNoData");
        string uvSub = (useToday && hasUv && uvMaxShow >= 0) ? I18n.F("islandAdviceUvMaxFmt", Math.Round(uvMaxShow).ToString("0")) : "";

        bool hasAqi = useToday && w != null && w.Aqi >= 0;
        string aKey = hasAqi ? AqiLevelKey(w.Aqi) : "";
        Color aTint = hasAqi ? AqiAccent(aKey) : Color.FromArgb(120, 132, 152);
        string aVal = hasAqi ? I18n.F("islandAdviceAqiValueFmt", I18n.T("islandAdviceAqi_" + aKey), w.Aqi.ToString()) : I18n.T("islandAdviceNoData");
        string aSub = (hasAqi && w.Pm25 >= 0) ? I18n.F("islandAdvicePmFmt", w.Pm25.ToString()) : "";

        int segW = area.Width / 3;
        // 晴雨防护图标随建议切换：下雨用雨伞，强紫外线用遮阳帽（文案同时给出遮阳帽/口罩，也可带太阳伞）
        string guardKind = rainy ? "umbrella" : (sunUmb ? "sunhat" : "umbrella");
        string[] kinds = { guardKind, "sun", "air" };
        Color[] tints = { uTint, uvTint, aTint };
        string[] titles = { I18n.T("islandAdviceUmbrellaTitle"), I18n.T("islandAdviceUvTitle"), I18n.T("islandAdviceAirTitle") };
        string[] vals = { uVal, uvVal, aVal };
        string[] subs = { uSub, uvSub, aSub };
        for (int i = 0; i < 3; i++)
        {
            Rectangle seg = new Rectangle(area.X + i * segW, area.Y, i == 2 ? area.Right - (area.X + i * segW) : segW, area.Height);
            if (i > 0)
            {
                using (Pen dv = new Pen(light ? Color.FromArgb(24, pal.Text) : Color.FromArgb(24, 255, 255, 255), Math.Max(1f, Sf(1f))))
                    g.DrawLine(dv, seg.X, area.Y + S(11), seg.X, area.Bottom - S(11));
            }
            DrawWeatherAdviceSeg(g, seg, kinds[i], tints[i], titles[i], vals[i], subs[i], pal, light);
        }
    }

    void PaintWeatherPage(Graphics g, Rectangle r, IslandPalette.Spec pal, int left, int right, int top)
    {
        CsWeatherInfo w = HasWeather() ? CsWeather.Current : null;
        bool light = IsLightColor(pal.Bg1);
        int headCy = top + S(12);
        if (w != null)
        {
            int x = left + S(2);
            float isz = S(22);
            DrawWxIcon(g, new RectangleF(x, headCy - isz / 2f, isz, isz), w.Glyph, false, pal);
            x += (int)isz + S(6);
            using (Font fc = F(12f, FontStyle.Bold))
            {
                string city = string.IsNullOrEmpty(w.City) ? (AppData.WeatherCity ?? "") : w.City;
                float cw = MW(g, city, fc);
                Txt(g, city, fc, pal.Text, x, headCy - fc.GetHeight() / 2f + S(0.5f));
                x += (int)cw + S(7);
            }
            using (Font ft = F(17f, FontStyle.Bold))
            {
                string tmp = w.Temp ?? "";
                float tw2 = MW(g, tmp, ft);
                Txt(g, tmp, ft, pal.Text, x, headCy - ft.GetHeight() / 2f + S(0.5f));
                x += (int)tw2 + S(6);
            }
            using (Font fcd = F(10.5f, FontStyle.Regular))
            {
                string cond = w.Text ?? "";
                float cw2 = MW(g, cond, fcd);
                Txt(g, cond, fcd, pal.Sub, x, headCy - fcd.GetHeight() / 2f + S(1f));
                x += (int)cw2 + S(8);
            }
            if (w.Daily != null && w.Daily.Count > 0)
            {
                CsDay d0 = w.Daily[0];
                using (Font fhl = F(10f, FontStyle.Regular))
                {
                    string hl = (En ? "H " : "最高 ") + Math.Round(d0.Hi).ToString("0") + "° / " + (En ? "L " : "最低 ") + Math.Round(d0.Lo).ToString("0") + "°";
                    Txt(g, hl, fhl, pal.Sub, x, headCy - fhl.GetHeight() / 2f + S(1.5f));
                }
            }
        }
        DrawWeatherTabs(g, right - S(32), top + S(1), pal);

        if (w == null)
        {
            using (Font f = F(12f, FontStyle.Regular))
            {
                string s = I18n.T("islandPageWeatherNo");
                float tw = MW(g, s, f);
                Txt(g, s, f, pal.Sub, left + (right - left - tw) / 2f, top + S(86));
            }
            return;
        }

        string updatedH = (AppData.WeatherStamp > 0) ? new DateTime(AppData.WeatherStamp).ToString("HH:mm") : "--:--";
        string footL = I18n.F("islandPageWeatherUpdatedFmt", updatedH);
        int footY = r.Bottom - S(19);
        int cyTop = top + S(29);
        int summaryH = S(52);
        int summaryY = footY - S(6) - summaryH;
        int cardsMaxH = Math.Max(S(64), summaryY - S(6) - cyTop);

        if (weatherTab == "hour")
        {
            List<CsHour> hs = w.Hourly ?? new List<CsHour>();
            int baseIdx = -1;
            if (hs.Count > 0)
            {
                DateTime nowH = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, DateTime.Now.Hour, 0, 0);
                for (int i = 0; i < hs.Count; i++) if (hs[i].Time >= nowH) { baseIdx = i; break; }
                if (baseIdx < 0) baseIdx = 0;
            }
            int maxOff = Math.Max(0, hs.Count - 6);
            if (weatherHourOffset < 0) weatherHourOffset = 0;
            if (weatherHourOffset > maxOff) weatherHourOffset = maxOff;
            if (hs.Count == 0)
            {
                using (Font f = F(11.5f, FontStyle.Regular))
                {
                    string es = I18n.T("islandPageWeatherNo");
                    float ew = MW(g, es, f);
                    Txt(g, es, f, pal.Sub, left + (right - left - ew) / 2f, top + S(88));
                }
            }
            else
            {
                int gap = S(7);
                int cellW = (right - left - gap * 5) / 6;
                int cellH = Math.Min(S(84), cardsMaxH);
                int start = baseIdx + weatherHourOffset;
                DateTime nowH = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, DateTime.Now.Hour, 0, 0);
                for (int i = 0; i < 6; i++)
                {
                    int idx = start + i;
                    Rectangle cr = new Rectangle(left + i * (cellW + gap), cyTop, cellW, cellH);
                    if (idx >= hs.Count) continue;
                    CsHour h = hs[idx];
                    bool isNow = h.Time == nowH;
                    using (GraphicsPath cp = HubForm.RoundedPath(cr, S(14)))
                    {
                        Color bg = isNow
                            ? (light ? MixColor(pal.Bg1, pal.Accent, 0.14f) : MixColor(pal.Bg2, pal.Accent, 0.17f))
                            : (light ? Color.FromArgb(14, pal.Text) : Color.FromArgb(12, 255, 255, 255));
                        using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, cp);
                        using (Pen pen = new Pen(isNow ? Color.FromArgb(86, pal.Accent) : (light ? Color.FromArgb(18, pal.Text) : Color.FromArgb(16, 255, 255, 255)), Math.Max(1f, Sf(1f))))
                            g.DrawPath(pen, cp);
                    }
                    int ccx = cr.X + cr.Width / 2;
                    using (Font ft = F(9.4f, isNow ? FontStyle.Bold : FontStyle.Regular))
                    {
                        string tl = isNow ? I18n.T("islandPageWeatherNow") : h.Time.ToString("HH:mm");
                        float tw = MW(g, tl, ft);
                        Txt(g, tl, ft, isNow ? MixColor(pal.Accent, Color.White, light ? 0f : 0.45f) : pal.Sub, ccx - tw / 2f, cr.Y + S(5));
                    }
                    float wisz = S(23);
                    DrawWxIcon(g, new RectangleF(ccx - wisz / 2f, cr.Y + S(19), wisz, wisz), h.Glyph, true, pal);
                    using (Font ftt = F(14.6f, FontStyle.Bold))
                    {
                        float tw = MW(g, h.Temp, ftt);
                        Txt(g, h.Temp, ftt, pal.Text, ccx - tw / 2f, cr.Y + S(44));
                    }
                    using (Font fr = F(8.4f, FontStyle.Regular))
                    {
                        string rainTxt = I18n.F("islandPagePrecipFmt", h.Precip);
                        float tw = MW(g, rainTxt, fr);
                        Txt(g, rainTxt, fr, pal.Sub, ccx - tw / 2f, cr.Y + cr.Height - S(18));
                    }
                }
            }
        }
        else
        {
            List<CsDay> ds = w.Daily ?? new List<CsDay>();
            if (ds.Count == 0)
            {
                using (Font f = F(11.5f, FontStyle.Regular))
                {
                    string es = I18n.T("islandPageWeatherNo");
                    float ew = MW(g, es, f);
                    Txt(g, es, f, pal.Sub, left + (right - left - ew) / 2f, top + S(88));
                }
            }
            else
            {
                int gap = S(7);
                int cellW = (right - left - gap * 6) / 7;
                int cellH = Math.Min(S(84), cardsMaxH);
                if (weatherDaySel < 0 || weatherDaySel >= ds.Count) weatherDaySel = 0;
                double mn = ds[0].Lo, mx = ds[0].Hi;
                for (int i = 1; i < ds.Count; i++) { if (ds[i].Lo < mn) mn = ds[i].Lo; if (ds[i].Hi > mx) mx = ds[i].Hi; }
                if (mx - mn < 1) mx = mn + 1;
                for (int i = 0; i < ds.Count && i < 7; i++)
                {
                    CsDay d = ds[i];
                    Rectangle cr = new Rectangle(left + i * (cellW + gap), cyTop, cellW, cellH);
                    bool isToday = d.Date.Date == DateTime.Today;
                    bool isSel = i == weatherDaySel;
                    using (GraphicsPath cp = HubForm.RoundedPath(cr, S(14)))
                    {
                        Color bg = isSel
                            ? (light ? MixColor(pal.Bg1, pal.Accent, 0.14f) : MixColor(pal.Bg2, pal.Accent, 0.17f))
                            : (light ? Color.FromArgb(14, pal.Text) : Color.FromArgb(12, 255, 255, 255));
                        using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, cp);
                        using (Pen pen = new Pen(isSel ? Color.FromArgb(isSel ? 150 : 86, pal.Accent) : (light ? Color.FromArgb(18, pal.Text) : Color.FromArgb(16, 255, 255, 255)), isSel ? Math.Max(1.4f, Sf(1.4f)) : Math.Max(1f, Sf(1f))))
                            g.DrawPath(pen, cp);
                    }
                    int ccx = cr.X + cr.Width / 2;
                    using (Font fd = F(9.8f, FontStyle.Bold))
                    {
                        string dn = WeekName(d.Date, true);
                        float tw = MW(g, dn, fd);
                        Txt(g, dn, fd, isSel ? MixColor(pal.Accent, Color.White, light ? 0f : 0.5f) : pal.Text, ccx - tw / 2f, cr.Y + S(4));
                    }
                    using (Font fdt = F(7.8f, FontStyle.Regular))
                    {
                        string dt = d.Date.ToString("MM/dd");
                        float tw = MW(g, dt, fdt);
                        Txt(g, dt, fdt, pal.Sub, ccx - tw / 2f, cr.Y + S(16));
                    }
                    float wisz = S(20);
                    DrawWxIcon(g, new RectangleF(ccx - wisz / 2f, cr.Y + S(26), wisz, wisz), d.Glyph, true, pal);
                    using (Font fh = F(11.8f, FontStyle.Bold))
                    using (Font fl = F(8.8f, FontStyle.Regular))
                    {
                        string hi = Math.Round(d.Hi).ToString("0") + "°";
                        string lo = Math.Round(d.Lo).ToString("0") + "°";
                        float hw = MW(g, hi, fh), lw = MW(g, lo, fl);
                        float sx = ccx - (hw + S(4) + lw) / 2f;
                        Txt(g, hi, fh, pal.Text, sx, cr.Y + S(48));
                        Txt(g, lo, fl, pal.Sub, sx + hw + S(4), cr.Y + S(51));
                    }
                    // 温度区间条
                    int barW = Math.Min(S(44), Math.Max(S(20), cellW - S(24)));
                    int barX = ccx - barW / 2, barY = cr.Y + S(70);
                    Rectangle track = new Rectangle(barX, barY, barW, S(3));
                    using (GraphicsPath tp = HubForm.RoundedPath(track, S(2)))
                    using (SolidBrush tb = new SolidBrush(light ? Color.FromArgb(26, pal.Text) : Color.FromArgb(28, 255, 255, 255))) g.FillPath(tb, tp);
                    float p0 = (float)((d.Lo - mn) / (mx - mn));
                    float p1 = (float)((d.Hi - mn) / (mx - mn));
                    int fillX = barX + (int)Math.Round(barW * p0);
                    int fillR = barX + Math.Max((int)Math.Round(barW * p1), (int)Math.Round(barW * p0) + 1);
                    Rectangle seg = new Rectangle(fillX, barY, Math.Max(2, fillR - fillX), S(3));
                    GraphicsState gs = g.Save();
                    try
                    {
                        using (GraphicsPath clip = HubForm.RoundedPath(seg, S(2)))
                        {
                            g.SetClip(clip, CombineMode.Intersect);
                            using (LinearGradientBrush gb = new LinearGradientBrush(new Rectangle(barX, barY, barW, S(3) + 1), Color.FromArgb(89, 182, 255), Color.FromArgb(255, 191, 77), 0f))
                                g.FillRectangle(gb, track);
                        }
                    }
                    finally { g.Restore(gs); }
                    int dayIdx = i;
                    AddHit(cr, "wx_day_" + i, delegate { weatherDaySel = dayIdx; weatherHourOffset = 0; Invalidate(); });
                }
            }
        }

        // 着装建议 + 带伞建议 + 紫外线 + 空气质量合并为一行；支持选中 7 日中的某天查看着装建议
        CsDay selDay; bool selToday = true;
        SelectedWeatherDay(out selDay, out selToday);
        double outfitTemp = 0;
        bool hasOutfit;
        if (selDay != null && !selToday)
        {
            outfitTemp = (selDay.Hi + selDay.Lo) / 2.0;
            hasOutfit = true;
        }
        else hasOutfit = TryWeatherTemp(w, out outfitTemp);
        if (hasOutfit)
        {
            DrawWeatherSummary(g, new Rectangle(left, summaryY, right - left, summaryH), w, selDay, selToday, outfitTemp, OutfitBandIndex(outfitTemp), pal, light);
        }

        // 页脚
        using (Font ff = F(8.5f, FontStyle.Regular))
        {
            Txt(g, footL, ff, MixColor(pal.Sub, pal.Bg2, 0.25f), left, footY);
            string rightTxt = weatherTab == "hour" ? I18n.T("islandPageWeatherSwipe") : I18n.T("islandPageWeatherDayTip");
            float rw = MW(g, rightTxt, ff);
            Txt(g, rightTxt, ff, MixColor(pal.Sub, pal.Bg2, 0.25f), right - rw, footY);
            if (weatherTab == "hour")
            {
                CsWeatherInfo ww = CsWeather.Current;
                int hn = ww != null && ww.Hourly != null ? ww.Hourly.Count : 0;
                if (hn > 6)
                {
                    AddHit(new Rectangle((int)(right - rw - S(6)), (int)(footY - S(4)), (int)rw + S(12), S(20)), "wx_hour_next", delegate { ShiftWeatherHours(1); });
                }
            }
        }
    }

    // 右上角快速收起按钮（全页面共用）：向上尖角，点击立即缩回胶囊
    Rectangle CollapseRect(Rectangle r)
    {
        return new Rectangle(r.Right - S(18) - S(26), r.Y + S(12), S(26), S(28));
    }

    void DrawCollapseButton(Graphics g, Rectangle r, IslandPalette.Spec pal, Point mp)
    {
        Rectangle cr = CollapseRect(r);
        bool hov = cr.Contains(mp);
        bool light = IsLightColor(pal.Bg1);
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            Color bg = hov ? pal.TileH : pal.Tile;
            Color bd = hov ? Color.FromArgb(150, pal.Accent) : (light ? Color.FromArgb(26, pal.Text) : Color.FromArgb(26, 255, 255, 255));
            using (GraphicsPath gp = HubForm.RoundedPath(cr, S(9)))
            using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
            using (GraphicsPath gp = HubForm.RoundedPath(cr, S(9)))
            using (Pen p = new Pen(bd, Math.Max(1f, Sf(1f)))) g.DrawPath(p, gp);
            float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
            using (Pen p = new Pen(hov ? pal.Accent : pal.Text, Math.Max(1.5f, Sf(1.7f))))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[] {
                    new PointF(cx - Sf(4.5f), cy + Sf(1.8f)),
                    new PointF(cx, cy - Sf(3.0f)),
                    new PointF(cx + Sf(4.5f), cy + Sf(1.8f)) });
            }
        }
        finally { g.SmoothingMode = old; }
        AddHit(cr, "collapse", delegate { CollapseNow(); });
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
        // 左侧强调色带：与窗体左边缘融为一体，通高贴边，只保留外轮廓圆角（宽度沿用 RailBarW）
        int bandW = S(RailBarW);
        GraphicsState bandState = g.Save();
        try
        {
            using (GraphicsPath outer = HubForm.RoundedPath(r, rad)) g.SetClip(outer, CombineMode.Intersect);
            Rectangle bandR = new Rectangle(r.X, r.Y, bandW, r.Height);
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(bandR.X, bandR.Y, bandR.Width, bandR.Height + 1),
                MixColor(pal.Accent, Color.White, 0.38f), MixColor(pal.Accent, Color.Black, 0.08f), 90f))
                g.FillRectangle(bg, bandR);
            using (LinearGradientBrush hb = new LinearGradientBrush(new Rectangle(bandR.X, bandR.Y, bandR.Width, S(24) + 1), Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(hb, bandR.X, bandR.Y, bandR.Width, S(24));
        }
        finally { g.Restore(bandState); }

        Point mp;
        try { mp = PointToClient(Cursor.Position); } catch { mp = new Point(-1, -1); }
        RailItem hoverRail = null;
        DrawRail(g, r, pal, mp, out hoverRail);
        tagSlots.Clear();

        if (modulePage == "music") FaultGuard.Run("island.page.music", delegate { PaintMusicPage(g, r, pal, left, right, top, mp); });
        else if (modulePage == "todo") FaultGuard.Run("island.page.todo", delegate { PaintTodoPage(g, r, pal, left, right, top, mp); });
        else if (modulePage == "weather") FaultGuard.Run("island.page.weather", delegate { PaintWeatherPage(g, r, pal, left, right, top); });
        else if (msgCenterOpen) FaultGuard.Run("island.page.msg", delegate { PaintMsgCenterPage(g, r, pal, left, right, top); });
        else FaultGuard.Run("island.page.grid", delegate { PaintGridPage(g, r, pal, left, right, top, mp); });

        FaultGuard.Run("island.page.chrome", delegate
        {
            DrawCollapseButton(g, r, pal, mp);
            if (hoverRail != null && !sliderDrag && (modulePage != "grid" || string.IsNullOrEmpty(hoverTagKey))) DrawRailTip(g, r, hoverRail, pal);
        });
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

// ================= 标签图标 / 彩色图标渲染（18 款） =================
static class IslandIcons
{
    public static readonly string[] Keys = new string[]
    {
        "doc", "folder", "code", "terminal", "chat", "mail", "music", "image", "video",
        "star", "heart", "home", "settings", "cloud", "download", "game", "book", "calendar"
    };

    static PointF Pt(RectangleF r, float x, float y)
    {
        return new PointF(r.X + r.Width * x / 24f, r.Y + r.Height * y / 24f);
    }

    static void Colors(string key, out Color c1, out Color c2)
    {
        switch (key)
        {
            case "doc": c1 = Color.FromArgb(101, 153, 255); c2 = Color.FromArgb(49, 102, 232); break;
            case "folder": c1 = Color.FromArgb(255, 198, 84); c2 = Color.FromArgb(240, 137, 8); break;
            case "code": c1 = Color.FromArgb(150, 132, 255); c2 = Color.FromArgb(89, 74, 232); break;
            case "terminal": c1 = Color.FromArgb(56, 201, 188); c2 = Color.FromArgb(20, 142, 134); break;
            case "chat": c1 = Color.FromArgb(68, 218, 152); c2 = Color.FromArgb(14, 162, 112); break;
            case "mail": c1 = Color.FromArgb(99, 198, 255); c2 = Color.FromArgb(28, 132, 233); break;
            case "music": c1 = Color.FromArgb(255, 128, 162); c2 = Color.FromArgb(229, 58, 111); break;
            case "image": c1 = Color.FromArgb(255, 181, 111); c2 = Color.FromArgb(240, 113, 39); break;
            case "video": c1 = Color.FromArgb(255, 113, 131); c2 = Color.FromArgb(215, 51, 90); break;
            case "star": c1 = Color.FromArgb(255, 216, 90); c2 = Color.FromArgb(242, 162, 0); break;
            case "heart": c1 = Color.FromArgb(255, 120, 134); c2 = Color.FromArgb(226, 47, 79); break;
            case "home": c1 = Color.FromArgb(88, 214, 202); c2 = Color.FromArgb(30, 158, 148); break;
            case "settings": c1 = Color.FromArgb(154, 171, 193); c2 = Color.FromArgb(92, 113, 142); break;
            case "cloud": c1 = Color.FromArgb(130, 206, 255); c2 = Color.FromArgb(56, 148, 232); break;
            case "download": c1 = Color.FromArgb(78, 214, 184); c2 = Color.FromArgb(21, 148, 122); break;
            case "game": c1 = Color.FromArgb(183, 132, 255); c2 = Color.FromArgb(119, 70, 224); break;
            case "book": c1 = Color.FromArgb(86, 205, 242); c2 = Color.FromArgb(34, 134, 214); break;
            case "calendar": c1 = Color.FromArgb(255, 146, 99); c2 = Color.FromArgb(230, 70, 44); break;
            default: c1 = Color.FromArgb(255, 198, 84); c2 = Color.FromArgb(240, 137, 8); break;
        }
    }

    public static void DrawTagTile(Graphics g, string key, Rectangle r)
    {
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            Color c1, c2;
            Colors(key, out c1, out c2);
            int rad = Math.Max(2, (int)Math.Round(r.Width * 8f / 28f));
            using (GraphicsPath gp = HubForm.RoundedPath(r, rad))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width + 1, r.Height + 1), c1, c2, 55f))
                    g.FillPath(bg, gp);
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(gp, CombineMode.Intersect);
                    using (LinearGradientBrush hb = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width, r.Height / 2 + 1), Color.FromArgb(92, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillRectangle(hb, r.X, r.Y, r.Width, r.Height / 2);
                }
                finally { g.Restore(st); }
                using (Pen rim = new Pen(Color.FromArgb(44, 255, 255, 255), Math.Max(1f, r.Width * 0.035f))) g.DrawPath(rim, gp);
            }
            float isz = r.Width * 17f / 28f;
            RectangleF ir = new RectangleF(r.X + (r.Width - isz) / 2f, r.Y + (r.Height - isz) / 2f, isz, isz);
            DrawGlyph(g, key, ir, Color.White, Math.Max(1.25f, r.Width * 0.064f));
        }
        finally { g.SmoothingMode = old; }
    }

    public static void DrawGlyph(Graphics g, string key, RectangleF r, Color col, float sw)
    {
        if (string.IsNullOrEmpty(key)) key = "folder";
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (Pen p = new Pen(col, sw))
            using (SolidBrush b = new SolidBrush(col))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (key)
                {
                    case "doc":
                        g.DrawLines(p, new PointF[] { Pt(r, 6, 3), Pt(r, 14, 3), Pt(r, 19, 8), Pt(r, 19, 21), Pt(r, 6, 21), Pt(r, 6, 3) });
                        g.DrawLines(p, new PointF[] { Pt(r, 14, 3), Pt(r, 14, 8), Pt(r, 19, 8) });
                        g.DrawLine(p, Pt(r, 9, 12), Pt(r, 16, 12));
                        g.DrawLine(p, Pt(r, 9, 16), Pt(r, 16, 16));
                        break;
                    case "folder":
                        g.DrawLines(p, new PointF[] { Pt(r, 3, 7), Pt(r, 9, 7), Pt(r, 11.5f, 9.5f), Pt(r, 21, 9.5f), Pt(r, 21, 19.5f), Pt(r, 3, 19.5f), Pt(r, 3, 7) });
                        g.DrawLine(p, Pt(r, 3, 12.5f), Pt(r, 21, 12.5f));
                        break;
                    case "code":
                        g.DrawLines(p, new PointF[] { Pt(r, 8, 7), Pt(r, 3, 12), Pt(r, 8, 17) });
                        g.DrawLines(p, new PointF[] { Pt(r, 16, 7), Pt(r, 21, 12), Pt(r, 16, 17) });
                        g.DrawLine(p, Pt(r, 14, 5), Pt(r, 10, 19));
                        break;
                    case "terminal":
                        g.DrawLines(p, new PointF[] { Pt(r, 4, 5), Pt(r, 20, 5), Pt(r, 20, 19), Pt(r, 4, 19), Pt(r, 4, 5) });
                        g.DrawLines(p, new PointF[] { Pt(r, 7.5f, 9), Pt(r, 11, 12), Pt(r, 7.5f, 15) });
                        g.DrawLine(p, Pt(r, 12.5f, 15.5f), Pt(r, 16.5f, 15.5f));
                        break;
                    case "chat":
                        g.DrawLines(p, new PointF[] { Pt(r, 8, 19.5f), Pt(r, 9, 15.5f) });
                        using (GraphicsPath bp = new GraphicsPath())
                        {
                            bp.AddArc(r.X + r.Width * 4 / 24f, r.Y + r.Height * 4 / 24f, r.Width * 2 / 24f, r.Height * 2 / 24f, 180, 90);
                            bp.AddArc(r.X + r.Width * 18 / 24f, r.Y + r.Height * 4 / 24f, r.Width * 2 / 24f, r.Height * 2 / 24f, 270, 90);
                            bp.AddArc(r.X + r.Width * 18 / 24f, r.Y + r.Height * 13 / 24f, r.Width * 2 / 24f, r.Height * 2 / 24f, 0, 90);
                            bp.AddArc(r.X + r.Width * 4 / 24f, r.Y + r.Height * 13 / 24f, r.Width * 2 / 24f, r.Height * 2 / 24f, 90, 90);
                            bp.CloseFigure();
                            g.DrawPath(p, bp);
                        }
                        g.FillEllipse(b, r.X + r.Width * 8 / 24f, r.Y + r.Height * 9.5f / 24f, sw, sw);
                        g.FillEllipse(b, r.X + r.Width * 11.5f / 24f, r.Y + r.Height * 9.5f / 24f, sw, sw);
                        g.FillEllipse(b, r.X + r.Width * 15 / 24f, r.Y + r.Height * 9.5f / 24f, sw, sw);
                        break;
                    case "mail":
                        g.DrawRectangle(p, r.X + r.Width * 3 / 24f, r.Y + r.Height * 5.5f / 24f, r.Width * 18 / 24f, r.Height * 13 / 24f);
                        g.DrawLines(p, new PointF[] { Pt(r, 4, 7), Pt(r, 12, 13.5f), Pt(r, 20, 7) });
                        break;
                    case "music":
                        g.DrawLine(p, Pt(r, 9, 17.5f), Pt(r, 9, 6));
                        g.DrawLine(p, Pt(r, 18, 15.5f), Pt(r, 18, 4));
                        g.DrawLines(p, new PointF[] { Pt(r, 9, 6), Pt(r, 18, 4), Pt(r, 18, 8), Pt(r, 9, 10) });
                        g.FillEllipse(b, r.X + r.Width * 4.5f / 24f, r.Y + r.Height * 15f / 24f, r.Width * 5 / 24f, r.Height * 4.5f / 24f);
                        g.FillEllipse(b, r.X + r.Width * 13.5f / 24f, r.Y + r.Height * 13f / 24f, r.Width * 5 / 24f, r.Height * 4.5f / 24f);
                        break;
                    case "image":
                        g.DrawRectangle(p, r.X + r.Width * 3 / 24f, r.Y + r.Height * 4.5f / 24f, r.Width * 18 / 24f, r.Height * 15 / 24f);
                        g.FillEllipse(b, r.X + r.Width * 6.5f / 24f, r.Y + r.Height * 7.5f / 24f, r.Width * 3 / 24f, r.Height * 3 / 24f);
                        g.DrawLines(p, new PointF[] { Pt(r, 4.5f, 17), Pt(r, 9.5f, 12), Pt(r, 13.5f, 15.5f), Pt(r, 16.5f, 12.5f), Pt(r, 20, 16.5f) });
                        break;
                    case "video":
                        g.DrawRectangle(p, r.X + r.Width * 3 / 24f, r.Y + r.Height * 5.5f / 24f, r.Width * 18 / 24f, r.Height * 13 / 24f);
                        g.FillPolygon(b, new PointF[] { Pt(r, 10, 8.5f), Pt(r, 10, 15.5f), Pt(r, 16, 12) });
                        break;
                    case "star":
                        PointF[] sp = new PointF[10];
                        for (int i = 0; i < 10; i++)
                        {
                            double ang = -Math.PI / 2 + Math.PI * i / 5.0;
                            float rad = (i % 2 == 0) ? 9.2f : 4.0f;
                            sp[i] = new PointF(r.X + r.Width * (12f + (float)Math.Cos(ang) * rad) / 24f, r.Y + r.Height * (12.4f + (float)Math.Sin(ang) * rad) / 24f);
                        }
                        g.DrawPolygon(p, sp);
                        break;
                    case "heart":
                        using (GraphicsPath hp = new GraphicsPath())
                        {
                            hp.AddBezier(Pt(r, 12, 20), Pt(r, 5, 15), Pt(r, 3, 11.5f), Pt(r, 3, 8.5f));
                            hp.AddBezier(Pt(r, 3, 8.5f), Pt(r, 3, 5.5f), Pt(r, 5.4f, 4), Pt(r, 8, 4));
                            hp.AddBezier(Pt(r, 8, 4), Pt(r, 10, 4), Pt(r, 11.4f, 5.4f), Pt(r, 12, 7));
                            hp.AddBezier(Pt(r, 12, 7), Pt(r, 12.6f, 5.4f), Pt(r, 14, 4), Pt(r, 16, 4));
                            hp.AddBezier(Pt(r, 16, 4), Pt(r, 18.6f, 4), Pt(r, 21, 5.5f), Pt(r, 21, 8.5f));
                            hp.AddBezier(Pt(r, 21, 8.5f), Pt(r, 21, 11.5f), Pt(r, 19, 15), Pt(r, 12, 20));
                            hp.CloseFigure();
                            g.DrawPath(p, hp);
                        }
                        break;
                    case "home":
                        g.DrawLines(p, new PointF[] { Pt(r, 3, 11.5f), Pt(r, 12, 4), Pt(r, 21, 11.5f) });
                        g.DrawLines(p, new PointF[] { Pt(r, 5.5f, 10.5f), Pt(r, 5.5f, 20), Pt(r, 18.5f, 20), Pt(r, 18.5f, 10.5f) });
                        g.DrawRectangle(p, r.X + r.Width * 10 / 24f, r.Y + r.Height * 14 / 24f, r.Width * 4 / 24f, r.Height * 6 / 24f);
                        break;
                    case "settings":
                        g.DrawEllipse(p, r.X + r.Width * 8 / 24f, r.Y + r.Height * 8 / 24f, r.Width * 8 / 24f, r.Height * 8 / 24f);
                        for (int i = 0; i < 8; i++)
                        {
                            double ang = Math.PI * 2 * i / 8.0;
                            g.DrawLine(p, r.X + r.Width * (12 + (float)Math.Cos(ang) * 6f) / 24f, r.Y + r.Height * (12 + (float)Math.Sin(ang) * 6f) / 24f,
                                r.X + r.Width * (12 + (float)Math.Cos(ang) * 9.2f) / 24f, r.Y + r.Height * (12 + (float)Math.Sin(ang) * 9.2f) / 24f);
                        }
                        break;
                    case "cloud":
                        using (GraphicsPath cp = new GraphicsPath())
                        {
                            cp.AddLine(Pt(r, 7, 18.5f), Pt(r, 16.5f, 18.5f));
                            cp.AddBezier(Pt(r, 16.5f, 18.5f), Pt(r, 19.2f, 18.5f), Pt(r, 21, 16.8f), Pt(r, 21, 14.5f));
                            cp.AddBezier(Pt(r, 21, 14.5f), Pt(r, 21, 12.1f), Pt(r, 19.3f, 10.4f), Pt(r, 17, 10.4f));
                            cp.AddBezier(Pt(r, 17, 10.4f), Pt(r, 16.6f, 7.4f), Pt(r, 14.2f, 5.4f), Pt(r, 11.4f, 5.4f));
                            cp.AddBezier(Pt(r, 11.4f, 5.4f), Pt(r, 8.4f, 5.4f), Pt(r, 6.2f, 7.6f), Pt(r, 6, 10.1f));
                            cp.AddBezier(Pt(r, 6, 10.1f), Pt(r, 4.2f, 10.5f), Pt(r, 3, 12.1f), Pt(r, 3, 14.1f));
                            cp.AddBezier(Pt(r, 3, 14.1f), Pt(r, 3, 16.8f), Pt(r, 5.2f, 18.5f), Pt(r, 7, 18.5f));
                            g.DrawPath(p, cp);
                        }
                        break;
                    case "download":
                        g.DrawLine(p, Pt(r, 12, 4), Pt(r, 12, 15.5f));
                        g.DrawLines(p, new PointF[] { Pt(r, 8, 11.5f), Pt(r, 12, 15.5f), Pt(r, 16, 11.5f) });
                        g.DrawLines(p, new PointF[] { Pt(r, 5, 17.5f), Pt(r, 5, 20), Pt(r, 19, 20), Pt(r, 19, 17.5f) });
                        break;
                    case "game":
                        g.DrawRectangle(p, r.X + r.Width * 3 / 24f, r.Y + r.Height * 7 / 24f, r.Width * 18 / 24f, r.Height * 11 / 24f);
                        g.DrawLine(p, Pt(r, 7.5f, 10.5f), Pt(r, 7.5f, 14.5f));
                        g.DrawLine(p, Pt(r, 5.5f, 12.5f), Pt(r, 9.5f, 12.5f));
                        g.FillEllipse(b, r.X + r.Width * 15.2f / 24f, r.Y + r.Height * 10.2f / 24f, sw, sw);
                        g.FillEllipse(b, r.X + r.Width * 17.5f / 24f, r.Y + r.Height * 13f / 24f, sw, sw);
                        break;
                    case "book":
                        g.DrawLines(p, new PointF[] { Pt(r, 4, 6), Pt(r, 12, 8), Pt(r, 20, 6), Pt(r, 20, 19), Pt(r, 12, 21), Pt(r, 4, 19), Pt(r, 4, 6) });
                        g.DrawLine(p, Pt(r, 12, 8), Pt(r, 12, 21));
                        g.DrawLine(p, Pt(r, 7, 9.5f), Pt(r, 9.5f, 10));
                        g.DrawLine(p, Pt(r, 14.5f, 10), Pt(r, 17, 9.5f));
                        break;
                    case "calendar":
                        g.DrawRectangle(p, r.X + r.Width * 4 / 24f, r.Y + r.Height * 5 / 24f, r.Width * 16 / 24f, r.Height * 15 / 24f);
                        g.DrawLine(p, Pt(r, 4, 10), Pt(r, 20, 10));
                        g.DrawLine(p, Pt(r, 8, 3), Pt(r, 8, 7));
                        g.DrawLine(p, Pt(r, 16, 3), Pt(r, 16, 7));
                        g.FillEllipse(b, r.X + r.Width * 8 / 24f, r.Y + r.Height * 13 / 24f, sw, sw);
                        g.FillEllipse(b, r.X + r.Width * 12 / 24f, r.Y + r.Height * 13 / 24f, sw, sw);
                        g.FillEllipse(b, r.X + r.Width * 16 / 24f, r.Y + r.Height * 13 / 24f, sw, sw);
                        break;
                    case "grid":
                        float gs = r.Width * 0.36f, gr2 = Math.Max(1f, r.Width * 0.07f);
                        using (GraphicsPath g1 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(r.X + r.Width * 0.10f, r.Y + r.Height * 0.10f, gs, gs)), Math.Max(1, (int)Math.Round(gr2)))) g.FillPath(b, g1);
                        using (GraphicsPath g2 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(r.X + r.Width * 0.54f, r.Y + r.Height * 0.10f, gs, gs)), Math.Max(1, (int)Math.Round(gr2)))) g.FillPath(b, g2);
                        using (GraphicsPath g3 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(r.X + r.Width * 0.10f, r.Y + r.Height * 0.54f, gs, gs)), Math.Max(1, (int)Math.Round(gr2)))) g.FillPath(b, g3);
                        using (GraphicsPath g4 = HubForm.RoundedPath(Rectangle.Round(new RectangleF(r.X + r.Width * 0.54f, r.Y + r.Height * 0.54f, gs, gs)), Math.Max(1, (int)Math.Round(gr2)))) g.FillPath(b, g4);
                        break;
                    case "todo":
                        g.DrawRectangle(p, r.X + r.Width * 4 / 24f, r.Y + r.Height * 4 / 24f, r.Width * 16 / 24f, r.Height * 16 / 24f);
                        g.DrawLines(p, new PointF[] { Pt(r, 8, 12.5f), Pt(r, 11, 15.5f), Pt(r, 16.5f, 9) });
                        break;
                    case "bell":
                        using (GraphicsPath bp = new GraphicsPath())
                        {
                            bp.AddLine(Pt(r, 5.5f, 16.5f), Pt(r, 6.8f, 15.2f));
                            bp.AddLine(Pt(r, 6.8f, 15.2f), Pt(r, 6.8f, 11));
                            bp.AddBezier(Pt(r, 6.8f, 11), Pt(r, 6.8f, 6.8f), Pt(r, 8.8f, 4.5f), Pt(r, 12, 4.5f));
                            bp.AddBezier(Pt(r, 12, 4.5f), Pt(r, 15.2f, 4.5f), Pt(r, 17.2f, 6.8f), Pt(r, 17.2f, 11));
                            bp.AddLine(Pt(r, 17.2f, 11), Pt(r, 17.2f, 15.2f));
                            bp.AddLine(Pt(r, 17.2f, 15.2f), Pt(r, 18.5f, 16.5f));
                            bp.AddLine(Pt(r, 18.5f, 16.5f), Pt(r, 5.5f, 16.5f));
                            bp.CloseFigure();
                            g.DrawPath(p, bp);
                        }
                        g.DrawLine(p, Pt(r, 12, 2.8f), Pt(r, 12, 4.5f));
                        g.DrawArc(p, r.X + r.Width * 9.4f / 24f, r.Y + r.Height * 17.5f / 24f, r.Width * 5.2f / 24f, r.Height * 4f / 24f, 0, 180);
                        break;
                    case "search":
                        g.DrawEllipse(p, r.X + r.Width * 3.5f / 24f, r.Y + r.Height * 3.5f / 24f, r.Width * 12 / 24f, r.Height * 12 / 24f);
                        g.DrawLine(p, Pt(r, 15.5f, 15.5f), Pt(r, 20.5f, 20.5f));
                        break;
                    case "box":
                        g.DrawLines(p, new PointF[] { Pt(r, 4, 8), Pt(r, 12, 4), Pt(r, 20, 8), Pt(r, 20, 17), Pt(r, 12, 21), Pt(r, 4, 17), Pt(r, 4, 8) });
                        g.DrawLines(p, new PointF[] { Pt(r, 4, 8), Pt(r, 12, 12), Pt(r, 20, 8) });
                        g.DrawLine(p, Pt(r, 12, 12), Pt(r, 12, 21));
                        break;
                    case "weather":
                        using (GraphicsPath cp = new GraphicsPath())
                        {
                            cp.AddLine(Pt(r, 7, 18.5f), Pt(r, 16.5f, 18.5f));
                            cp.AddBezier(Pt(r, 16.5f, 18.5f), Pt(r, 19.2f, 18.5f), Pt(r, 21, 16.8f), Pt(r, 21, 14.5f));
                            cp.AddBezier(Pt(r, 21, 14.5f), Pt(r, 21, 12.1f), Pt(r, 19.3f, 10.4f), Pt(r, 17, 10.4f));
                            cp.AddBezier(Pt(r, 17, 10.4f), Pt(r, 16.6f, 7.4f), Pt(r, 14.2f, 5.4f), Pt(r, 11.4f, 5.4f));
                            cp.AddBezier(Pt(r, 11.4f, 5.4f), Pt(r, 8.4f, 5.4f), Pt(r, 6.2f, 7.6f), Pt(r, 6, 10.1f));
                            cp.AddBezier(Pt(r, 6, 10.1f), Pt(r, 4.2f, 10.5f), Pt(r, 3, 12.1f), Pt(r, 3, 14.1f));
                            cp.AddBezier(Pt(r, 3, 14.1f), Pt(r, 3, 16.8f), Pt(r, 5.2f, 18.5f), Pt(r, 7, 18.5f));
                            g.DrawPath(p, cp);
                        }
                        break;
                    case "magnet":
                        g.DrawLines(p, new PointF[] { Pt(r, 5, 5), Pt(r, 5, 12), Pt(r, 6, 16), Pt(r, 12, 19), Pt(r, 18, 16), Pt(r, 19, 12), Pt(r, 19, 5) });
                        g.DrawLine(p, Pt(r, 5, 5), Pt(r, 9, 5));
                        g.DrawLine(p, Pt(r, 15, 5), Pt(r, 19, 5));
                        g.DrawLine(p, Pt(r, 5, 10), Pt(r, 9, 10));
                        g.DrawLine(p, Pt(r, 15, 10), Pt(r, 19, 10));
                        break;
                    default:
                        g.DrawLines(p, new PointF[] { Pt(r, 3, 7), Pt(r, 9, 7), Pt(r, 11.5f, 9.5f), Pt(r, 21, 9.5f), Pt(r, 21, 19.5f), Pt(r, 3, 19.5f), Pt(r, 3, 7) });
                        break;
                }
            }
        }
        finally { g.SmoothingMode = old; }
    }
}

static class IslandTagIcons
{
    public static string DefaultFor(string tagTitle, string tagKey)
    {
        if (tagKey == IslandGrids.DeskKey) return "doc";
        string s = (tagTitle ?? "").ToLowerInvariant();
        if (s.Contains("研发") || s.Contains("代码") || s.Contains("dev") || s.Contains("编程")) return "code";
        if (s.Contains("运维") || s.Contains("服务器") || s.Contains("ops") || s.Contains("工具")) return "terminal";
        if (s.Contains("资料") || s.Contains("文件") || s.Contains("目录") || s.Contains("文档")) return "folder";
        if (s.Contains("影音") || s.Contains("视频") || s.Contains("媒体")) return "video";
        if (s.Contains("图片") || s.Contains("相册") || s.Contains("设计") || s.Contains("image")) return "image";
        if (s.Contains("游戏") || s.Contains("game")) return "game";
        if (s.Contains("音乐") || s.Contains("music")) return "music";
        if (s.Contains("学习") || s.Contains("书") || s.Contains("book")) return "book";
        if (s.Contains("聊天") || s.Contains("沟通") || s.Contains("chat")) return "chat";
        if (s.Contains("邮件") || s.Contains("mail")) return "mail";
        if (s.Contains("日程") || s.Contains("日历") || s.Contains("calendar")) return "calendar";
        if (s.Contains("云") || s.Contains("cloud")) return "cloud";
        if (s.Contains("下载") || s.Contains("download")) return "download";
        if (s.Contains("收藏") || s.Contains("星") || s.Contains("star")) return "star";
        if (s.Contains("喜欢") || s.Contains("心") || s.Contains("heart")) return "heart";
        if (s.Contains("设置") || s.Contains("系统") || s.Contains("settings")) return "settings";
        if (s.Contains("首页") || s.Contains("家") || s.Contains("home")) return "home";
        return "folder";
    }

    static bool Valid(string icon)
    {
        if (string.IsNullOrEmpty(icon)) return false;
        for (int i = 0; i < IslandIcons.Keys.Length; i++) if (IslandIcons.Keys[i] == icon) return true;
        return false;
    }

    public static string Get(string tagTitle, string tagKey)
    {
        string ov = LoadOverride(tagKey);
        if (Valid(ov)) return ov;
        return DefaultFor(tagTitle, tagKey);
    }

    static string LoadOverride(string tagKey)
    {
        string s = AppData.IslandTagIcons ?? "";
        foreach (string it in s.Split(';'))
        {
            if (string.IsNullOrEmpty(it)) continue;
            int eq = it.IndexOf('=');
            if (eq <= 0) continue;
            string k = it.Substring(0, eq).Trim();
            string v = it.Substring(eq + 1).Trim();
            if (k == (tagKey ?? "")) return v;
        }
        return "";
    }

    public static void Set(string tagKey, string icon)
    {
        if (string.IsNullOrEmpty(tagKey) || !Valid(icon)) return;
        StringBuilder sb = new StringBuilder();
        string s = AppData.IslandTagIcons ?? "";
        foreach (string it in s.Split(';'))
        {
            if (string.IsNullOrEmpty(it)) continue;
            int eq = it.IndexOf('=');
            if (eq <= 0) continue;
            string k = it.Substring(0, eq).Trim();
            if (k == tagKey) continue;
            if (sb.Length > 0) sb.Append(';');
            sb.Append(k).Append('=').Append(it.Substring(eq + 1).Trim());
        }
        if (sb.Length > 0) sb.Append(';');
        sb.Append(tagKey).Append('=').Append(icon);
        AppData.IslandTagIcons = sb.ToString();
        try { AppData.SaveSettings(); } catch { }
    }
}

// 18 款彩色标签图标选择器（9×2 网格，无系统标题栏）
class TagIconPicker : Form
{
    public event Action<string> Picked;
    string current;
    int hover = -1;
    readonly Rectangle[] cells = new Rectangle[18];
    Font fTitle, fCell;
    IslandPalette.Spec pal;

    public TagIconPicker(string currentIcon)
    {
        current = currentIcon ?? "";
        pal = IslandPalette.Get(AppData.IslandPalette);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = pal.Bg1;
        Text = I18n.T("islandTagIconPick");
        int cols = 9, cw = Dpi.S(58), gap = Dpi.S(4), pad = Dpi.S(14), ch = Dpi.S(56);
        ClientSize = new Size(pad * 2 + cols * cw + (cols - 1) * gap, pad * 2 + Dpi.S(22) + Dpi.S(8) + ch * 2 + Dpi.S(6));
        fTitle = new Font("Microsoft YaHei UI", 11.5f * Dpi.F, FontStyle.Bold, GraphicsUnit.Pixel);
        fCell = new Font("Microsoft YaHei UI", 8.5f * Dpi.F, FontStyle.Regular, GraphicsUnit.Pixel);
        int y0 = pad + Dpi.S(22) + Dpi.S(8);
        int idx = 0;
        for (int row = 0; row < 2; row++)
            for (int col = 0; col < cols && idx < 18; col++, idx++)
                cells[idx] = new Rectangle(pad + col * (cw + gap), y0 + row * (ch + Dpi.S(6)), cw, ch);
        Shown += delegate { try { Activate(); } catch { } };
        Deactivate += delegate { try { Close(); } catch { } };
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        try
        {
            using (GraphicsPath gp = HubForm.RoundedPath(new Rectangle(0, 0, Width, Height), Dpi.S(16)))
            {
                Region old = Region;
                Region = new Region(gp);
                if (old != null) old.Dispose();
            }
        }
        catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, Width, Height + 1), pal.Bg1, pal.Bg2, 90f))
                g.FillRectangle(bg, 0, 0, Width, Height);
            int pad = Dpi.S(14);
            using (SolidBrush tb = new SolidBrush(pal.Text))
                g.DrawString(I18n.T("islandTagIconPick"), fTitle, tb, pad, pad + Dpi.S(1));
            using (Font fh = new Font("Microsoft YaHei UI", 9f * Dpi.F, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush sb = new SolidBrush(pal.Sub))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Far;
                g.DrawString("Esc", fh, sb, new RectangleF(pad, pad + Dpi.S(3), Width - pad * 2, Dpi.S(18)), sf);
            }
            for (int i = 0; i < 18; i++)
            {
                Rectangle cr = cells[i];
                string key = IslandIcons.Keys[i];
                bool on = key == current;
                if (i == hover)
                {
                    using (GraphicsPath hp = HubForm.RoundedPath(cr, Dpi.S(10)))
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, pal.Text))) g.FillPath(hb, hp);
                }
                int tz = Dpi.S(28);
                Rectangle tr = new Rectangle(cr.X + (cr.Width - tz) / 2, cr.Y + Dpi.S(4), tz, tz);
                if (on)
                {
                    int gap = Math.Max(1, Dpi.S(2));
                    using (GraphicsPath rp = HubForm.RoundedPath(Rectangle.Inflate(tr, gap * 2, gap * 2), Dpi.S(8) + gap * 2))
                    using (Pen pen = new Pen(pal.Accent, Math.Max(1.4f, Dpi.S(2)))) g.DrawPath(pen, rp);
                }
                IslandIcons.DrawTagTile(g, key, tr);
                string nm = I18n.T("islandTagIcon_" + key);
                SizeF sz = g.MeasureString(nm, fCell);
                using (SolidBrush lb = new SolidBrush(on ? pal.Text : pal.Sub))
                    g.DrawString(nm, fCell, lb, cr.X + (cr.Width - sz.Width) / 2f, tr.Bottom + Dpi.S(6));
            }
            using (Pen bp = new Pen(Color.FromArgb(IslandForm_IsLight(pal.Bg1) ? 34 : 26, pal.Sub), Math.Max(1f, Dpi.S(1))))
            using (GraphicsPath gp = HubForm.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Dpi.S(16)))
                g.DrawPath(bp, gp);
        }
        finally { g.SmoothingMode = old; }
    }

    bool IslandForm_IsLight(Color c) { return c.R * 299 + c.G * 587 + c.B * 114 > 150000; }

    int CellAt(Point p)
    {
        for (int i = 0; i < 18; i++) if (cells[i].Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int h = CellAt(e.Location);
        if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover != -1) { hover = -1; Invalidate(); }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        int i = CellAt(e.Location);
        if (i < 0) return;
        string key = IslandIcons.Keys[i];
        if (Picked != null) Picked(key);
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (fTitle != null) fTitle.Dispose();
            if (fCell != null) fCell.Dispose();
        }
        base.Dispose(disposing);
    }
}
