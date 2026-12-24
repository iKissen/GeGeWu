// 格格坞安装程序（版本号统一读取 DesktopGrids.BuildVersion）
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using DesktopGrids;

namespace GeGeWuSetup
{
    static class Inst
    {
        public const string AppName = "格格坞";
        public const string Ver = BuildVersion.AppVersion;
        public const string Publisher = "GeGeWu";
        public const string RunName = "GeGeWuAutoStart";
        public const string MainExe = "格格坞.exe";
        public const string MainConfig = "格格坞.exe.config";
        public const string UninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GeGeWu";

        public delegate void ProgressHandler(int percent, string message);

        public static string DefaultDir
        {
            get
            {
                // 默认装到 D 盘；没有可用的 D 盘时回退到当前用户目录，避免新机安装失败
                try
                {
                    foreach (DriveInfo d in DriveInfo.GetDrives())
                    {
                        if (!string.Equals(d.Name, @"D:\", StringComparison.OrdinalIgnoreCase)) continue;
                        if (d.IsReady && d.TotalFreeSpace > 200L * 1024 * 1024) return @"D:\GeGeWu";
                    }
                }
                catch { }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeGeWu");
            }
        }

        // 自动更新：读取现有安装位置与开机启动/桌面快捷方式状态，原地静默覆盖程序文件并保留用户数据
        public static string InstalledDir()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(UninstKey, false))
                {
                    if (k != null)
                    {
                        string s = (k.GetValue("InstallLocation") as string ?? "").Trim();
                        if (s.Length > 0) return s;
                    }
                }
            }
            catch { }
            return DefaultDir;
        }

        public static bool InstalledAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                    return k != null && k.GetValue(RunName) != null;
            }
            catch { return false; }
        }

        public static bool InstalledDesktopShortcut()
        {
            try { return File.Exists(DesktopLnk); } catch { return false; }
        }

        public static string StartMenuLnk
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Start Menu\Programs\格格坞.lnk");
            }
        }

        public static string DesktopLnk
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "格格坞.lnk");
            }
        }

        public static Stream Res(string name)
        {
            Assembly a = Assembly.GetExecutingAssembly();
            foreach (string n in a.GetManifestResourceNames())
                if (n.EndsWith(name, StringComparison.OrdinalIgnoreCase)) return a.GetManifestResourceStream(n);
            return null;
        }

        public static bool Extract(string resName, string dest)
        {
            Stream s = Res(resName);
            if (s == null) return false;
            using (s)
            using (FileStream fs = new FileStream(dest, FileMode.Create, FileAccess.Write))
            {
                byte[] buf = new byte[81920];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
            }
            return true;
        }

        // 读取内嵌协议并把版本行统一为当前 BuildVersion，避免安装器/协议/关于页版本不一致
        public static string AgreementText()
        {
            string t = null;
            using (Stream s = Res("eula.txt"))
            {
                if (s != null) using (StreamReader sr = new StreamReader(s, Encoding.UTF8)) t = sr.ReadToEnd();
            }
            if (t == null)
            {
                using (Stream s = Res("使用协议.txt"))
                {
                    if (s != null) using (StreamReader sr = new StreamReader(s, Encoding.UTF8)) t = sr.ReadToEnd();
                }
            }
            return t == null ? null : BuildVersion.NormalizeAgreement(t);
        }

        public static bool WriteAgreement(string dest)
        {
            string t = AgreementText();
            if (t == null) return false;
            File.WriteAllText(dest, t, new UTF8Encoding(false));
            return true;
        }

        public static void KillApp() { KillApp(false); }

        public static void KillApp(bool updateMode)
        {
            int selfPid = Process.GetCurrentProcess().Id;
            if (updateMode)
            {
                // 自动更新：先结束守护进程，避免主程序被杀时把已收纳的方格文件恢复到桌面；新版启动后继续使用原方格
                foreach (Process p in Process.GetProcessesByName("GeGeWuGuard"))
                {
                    try { p.Kill(); p.WaitForExit(2000); } catch { }
                }
                foreach (string n in new string[] { "GeGeWu", "格格坞" })
                {
                    foreach (Process p in Process.GetProcessesByName(n))
                    {
                        if (p.Id == selfPid) continue;
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                    }
                }
                return;
            }
            // 发布包可能改名为 GeGeWu.exe，进程名与主程序候选名相同；先排除安装包自身，避免静默退出
            foreach (string n in new string[] { "GeGeWu", "格格坞" })
            {
                foreach (Process p in Process.GetProcessesByName(n))
                {
                    if (p.Id == selfPid) continue;
                    try { p.Kill(); p.WaitForExit(3000); } catch { }
                }
            }
            // 守护进程在主进程结束后会静默恢复桌面并自行退出；稍等后仍存活再结束，避免占用文件
            try { System.Threading.Thread.Sleep(600); } catch { }
            foreach (Process p in Process.GetProcessesByName("GeGeWuGuard"))
            {
                if (!p.WaitForExit(1500)) { try { p.Kill(); } catch { } }
            }
        }

        public static void Shortcut(string lnk, string target, string workdir)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workdir });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "格格坞：桌面分区整理" });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch (Exception ex) { File.AppendAllText(LogPath, "快捷方式失败：" + ex.Message + "\r\n", Encoding.UTF8); }
        }

        public static string LogPath
        {
            get
            {
                string d = Path.Combine(Path.GetTempPath(), "GeGeWuSetup");
                Directory.CreateDirectory(d);
                return Path.Combine(d, "setup.log");
            }
        }

        static void Report(ProgressHandler cb, int percent, string message)
        {
            if (cb == null) return;
            try { cb(percent, message); } catch { }
        }

        static bool HasNetFx4()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("Release");
                        if (v != null && Convert.ToInt32(v) >= 378389) return true;
                    }
                }
            }
            catch { }
            try { if (Environment.Version.Major >= 4) return true; } catch { }
            return false;
        }

        static bool HasNetFx35()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("Install");
                        if (v != null && Convert.ToInt32(v) == 1) return true;
                    }
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v2.0.50727"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("Install");
                        if (v != null && Convert.ToInt32(v) == 1) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        static bool TryAutoEnableNetFx35()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("dism.exe", "/Online /Enable-Feature /FeatureName:NetFx3 /All /NoRestart");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit();
                    return p.ExitCode == 0 || p.ExitCode == 3010;
                }
            }
            catch { return false; }
        }

        static bool EnsureRuntime(ProgressHandler progress, out string err)
        {
            err = "";
            if (HasNetFx4() || HasNetFx35()) return true;
            Report(progress, 2, "正在自动安装 .NET Framework 3.5…");
            try { File.AppendAllText(LogPath, DateTime.Now + " 未检测到 .NET 4.x/3.5，尝试自动启用 NetFx3\r\n", Encoding.UTF8); } catch { }
            if (TryAutoEnableNetFx35()) return true;
            err = "未检测到 .NET Framework 4.x 或 3.5，自动安装失败。请安装 .NET Framework 4.8 后重试。";
            return false;
        }

        public static string Install(string dir, bool autostart, bool desktop, out string msg)
        {
            return Install(dir, autostart, desktop, out msg, null);
        }

        public static string Install(string dir, bool autostart, bool desktop, out string msg, ProgressHandler progress)
        {
            return Install(dir, autostart, desktop, out msg, progress, false);
        }

        public static string Install(string dir, bool autostart, bool desktop, out string msg, ProgressHandler progress, bool updateMode)
        {
            msg = "";
            try
            {
                Report(progress, 2, "正在检查 .NET 运行环境…");
                string rtErr;
                if (!EnsureRuntime(progress, out rtErr)) { msg = rtErr; return "fail"; }
                Report(progress, 3, "正在准备安装环境…");
                KillApp(updateMode);
                Report(progress, 12, "正在创建安装目录…");
                Directory.CreateDirectory(dir);
                string mainPath = Path.Combine(dir, MainExe);
                Report(progress, 24, "正在释放主程序…");
                if (!Extract("GeGeWu.exe", mainPath)) { msg = "安装包缺少主程序资源"; return "fail"; }
                Extract("GeGeWuGuard.exe", Path.Combine(dir, "GeGeWuGuard.exe"));
                Extract("GeGeWuGuard.exe.config", Path.Combine(dir, "GeGeWuGuard.exe.config"));
                Extract("Uninstall.exe", Path.Combine(dir, "Uninstall.exe"));
                Extract("app.ico", Path.Combine(dir, "app.ico"));
                // .NET 运行配置：优先使用 Win10/11 自带的 4.x，Win7 未装 4.x 时回落自带的 2.0/3.5
                Extract("GeGeWu.exe.config", Path.Combine(dir, MainConfig));
                Extract("Uninstall.exe.config", Path.Combine(dir, "Uninstall.exe.config"));
                WriteAgreement(Path.Combine(dir, "使用协议.txt"));
                // 浏览器扩展：装到程序目录 browser-extension\gege-magnet，供偏好设置里「打开扩展文件夹」一键加载
                Report(progress, 48, "正在释放卸载程序与浏览器扩展…");
                try
                {
                    string extDir = Path.Combine(Path.Combine(dir, "browser-extension"), "gege-magnet");
                    Directory.CreateDirectory(Path.Combine(extDir, "icons"));
                    Extract("ext_manifest.json", Path.Combine(extDir, "manifest.json"));
                    Extract("ext_background.js", Path.Combine(extDir, "background.js"));
                    Extract("ext_popup.html", Path.Combine(extDir, "popup.html"));
                    Extract("ext_popup.js", Path.Combine(extDir, "popup.js"));
                    Extract("ext_welcome.html", Path.Combine(extDir, "welcome.html"));
                    Extract("ext_README.md", Path.Combine(extDir, "README.md"));
                    Extract("ext_icon16.png", Path.Combine(extDir, "icons\\icon16.png"));
                    Extract("ext_icon48.png", Path.Combine(extDir, "icons\\icon48.png"));
                    Extract("ext_icon128.png", Path.Combine(extDir, "icons\\icon128.png"));
                }
                catch { }

                Report(progress, 68, "正在写入运行项与开机启动…");
                // 自启（受限策略下写入失败只记日志，不中断主体安装）
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    {
                        if (k != null)
                        {
                            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\GeGeWu"); } catch { }
                            if (autostart) k.SetValue(RunName, "\"" + mainPath + "\"");
                            else k.DeleteValue(RunName, false);
                        }
                    }
                }
                catch (Exception ex) { try { File.AppendAllText(LogPath, DateTime.Now + " 写入开机启动失败：" + ex.Message + "\r\n", Encoding.UTF8); } catch { } }

                Report(progress, 82, "正在创建快捷方式…");
                // 开始菜单（默认创建）
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(StartMenuLnk));
                    Shortcut(StartMenuLnk, mainPath, dir);
                }
                catch { }

                // 桌面快捷方式（默认不创建，按勾选决定）
                try
                {
                    if (desktop) Shortcut(DesktopLnk, mainPath, dir);
                    else try { File.Delete(DesktopLnk); } catch { }
                }
                catch { }

                Report(progress, 93, "正在登记卸载信息…");
                // 卸载信息（受限策略下写入失败只记日志，不中断主体安装）
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstKey))
                    {
                        if (k != null)
                        {
                            k.SetValue("DisplayName", AppName);
                            k.SetValue("DisplayVersion", Ver);
                            k.SetValue("Publisher", Publisher);
                            k.SetValue("InstallLocation", dir);
                            k.SetValue("DisplayIcon", mainPath);
                            k.SetValue("UninstallString", "\"" + Path.Combine(dir, "Uninstall.exe") + "\"");
                            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                        }
                    }
                }
                catch (Exception ex) { try { File.AppendAllText(LogPath, DateTime.Now + " 登记卸载信息失败：" + ex.Message + "\r\n", Encoding.UTF8); } catch { } }
                Report(progress, 100, "安装完成");
                return "ok";
            }
            catch (UnauthorizedAccessException)
            {
                msg = "没有写入该目录的权限，请换一个有写入权限的安装位置，或以管理员身份运行安装程序";
                return "fail";
            }
            catch (ArgumentException)
            {
                msg = "安装路径包含无效字符，请重新选择安装位置";
                return "fail";
            }
            catch (IOException ex)
            {
                msg = "安装路径无效或磁盘不可写：" + ex.Message;
                return "fail";
            }
            catch (Exception ex)
            {
                msg = ex.Message;
                return "fail";
            }
        }
    }

    // 系统深色 / 浅色主题探测：读取 Windows 10/11 的应用主题设置，Win7 或读取失败时按浅色处理
    static class SysTheme
    {
        public static bool IsDark()
        {
            try
            {
                string ov = Environment.GetEnvironmentVariable("GGW_SETUP_THEME");
                if (!string.IsNullOrEmpty(ov))
                    return ov.Equals("dark", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AppsUseLightTheme");
                        if (v is int) return ((int)v) == 0;
                    }
                }
            }
            catch { }
            return false;
        }
    }

    class EulaForm : Form
    {
        public EulaForm(string text)
        {
            bool dark = SysTheme.IsDark();
            Color bg = dark ? Color.FromArgb(22, 26, 35) : Color.FromArgb(251, 247, 240);
            Color fg = dark ? Color.FromArgb(230, 236, 245) : Color.FromArgb(40, 32, 18);
            Color boxBg = dark ? Color.FromArgb(30, 34, 45) : Color.White;
            Color boxFg = dark ? Color.FromArgb(220, 226, 236) : Color.FromArgb(46, 38, 24);
            Text = "使用协议";
            ClientSize = new Size(660, 520);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = bg;
            ForeColor = fg;
            try { using (Stream ic = Inst.Res("app.ico")) { if (ic != null) this.Icon = new Icon(ic); } } catch { }

            RichTextBox r = new RichTextBox();
            r.SetBounds(14, 14, 632, 440);
            r.ReadOnly = true;
            r.BorderStyle = BorderStyle.None;
            r.BackColor = boxBg;
            r.ForeColor = boxFg;
            r.Font = new Font("Microsoft YaHei", 9.5f);
            r.Text = text;
            Controls.Add(r);

            Button ok = new Button();
            ok.Text = "关闭";
            ok.SetBounds(566, 466, 80, 32);
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderColor = dark ? Color.FromArgb(180, 130, 40) : Color.FromArgb(169, 120, 23);
            ok.BackColor = dark ? Color.FromArgb(180, 130, 40) : Color.FromArgb(201, 150, 43);
            ok.ForeColor = Color.White;
            ok.Click += delegate { Close(); };
            Controls.Add(ok);
        }
    }

    class CarouselPanel : Panel
    {
        public CarouselPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
    }

    // 完全自绘按钮：不继承原生 Button，避免系统在圆角外再画一圈方角边框
    class CleanButton : Control
    {
        public PaintEventHandler Painted;

        public CleanButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        protected override bool ShowFocusCues { get { return false; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Painted != null) Painted(this, e);
            else base.OnPaint(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
                return;
            }
            base.OnKeyDown(e);
        }
    }

    // 自绘圆角复选框，替代原生旧样式 CheckBox
    class NiceCheck : Control
    {
        bool _checked;
        public Color BoxBg, BoxBorder, CheckedFill, CheckMark;
        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }
        public event EventHandler CheckedChanged;

        public NiceCheck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            Font = new Font("Microsoft YaHei", 9.3f);
        }

        protected override void OnClick(EventArgs e)
        {
            if (Enabled) Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            int bs = 17, by = (Height - bs) / 2;
            RectangleF r = new RectangleF(1f, by + 0.5f, bs, bs);
            Color bd = Enabled ? BoxBorder : Color.FromArgb(120, BoxBorder);
            using (GraphicsPath p = RoundRectF(r, 4.5f))
            {
                using (SolidBrush fb = new SolidBrush(_checked ? (Enabled ? CheckedFill : Color.FromArgb(150, CheckedFill)) : BoxBg))
                    g.FillPath(fb, p);
                using (Pen pen = new Pen(_checked ? (Enabled ? CheckedFill : Color.FromArgb(150, CheckedFill)) : bd, 1.3f))
                    g.DrawPath(pen, p);
            }
            if (_checked)
            {
                using (Pen ck = new Pen(CheckMark, 1.9f))
                {
                    ck.StartCap = LineCap.Round;
                    ck.EndCap = LineCap.Round;
                    ck.LineJoin = LineJoin.Round;
                    g.DrawLines(ck, new PointF[] {
                        new PointF(4.8f, by + 8.8f), new PointF(8.0f, by + 12.0f), new PointF(14.0f, by + 5.6f)
                    });
                }
            }
            if (Text.Length > 0)
            {
                Color tc = Enabled ? ForeColor : Color.FromArgb(150, ForeColor);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(bs + 10, 0, Width - bs - 10, Height), tc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }

        static GraphicsPath RoundRectF(RectangleF r, float rad)
        {
            float d = rad * 2f;
            GraphicsPath p = new GraphicsPath();
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180f, 90f);
            p.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }
    }

    class SetupForm : Form
    {
        // ---- 调色板（根据系统深色 / 浅色主题切换） ----
        bool dark;
        Color Surface, SurfaceAlt, Line, Line2, TextColor, Sub, Hint, InputBg, InputBorder;
        Color SlideTop, SlideBottom, DescText, BulletText, DotOff, ChipFill, ChipText, MiniTagBg;
        Color ArtFill, ArtCard, ArtLine, ArtDot, OnAccent, ShadowColor;
        Color Primary1, Primary2, PrimaryHover1, PrimaryHover2, PrimaryText, PrimaryDis1, PrimaryDis2, PrimaryDisText;
        Color GhostBg, GhostHover, GhostBorder, GhostText;
        Color LinkColor, LinkHot;
        Color[] Accent, Accent2;

        // 旧版 logo（橙色圆底「格」字），保留备用：如需回退，把轮播中的 BrandLogo.Render 换成调用 PaintOldLogo(g) 即可
        static readonly Color Amber = Color.FromArgb(255, 176, 64);
        static readonly Color Amber2 = Color.FromArgb(255, 132, 26);
        static readonly Color Ink = Color.FromArgb(28, 18, 4);

        // 轮播文案
        static readonly string[] SlideTags = { "格格坞", "01 · 桌面整理", "02 · 局域网传书", "03 · 磁力下载", "04 · 离线工具箱" };
        static readonly string[] SlideTitles = { "格格坞", "格格桌面", "格格传书", "格格极磁", "格格宝盒" };
        static readonly string[] SlideDescs = {
            "",
            "为桌面图标划分清晰区域，让每一份文件各归其位。",
            "同一局域网内点对点直传，大文件也能从容送达。",
            "化繁为简的下载体验，资源获取稳妥而高效。",
            "常用工具集于一处，无需配置环境，打开即可使用。"
        };
        static readonly string[][] SlideBullets = {
            new string[0],
            new string[] {
                "透明分区收纳图标，拖拽之间各归其位",
                "按类筛选与排序，支持颜色标记与星标",
                "多屏协同适配，分区自动回到可见范围",
                "暂存架、剪贴板与截图，随手整理资料"
            },
            new string[] {
                "文件与文件夹局域网直传，离线自动补发",
                "群公告、群文件与提醒，协作井然有序",
                "远程协助：多屏查看、画质调节、剪贴板同步",
                "网页收件箱，手机与电脑随手互传"
            },
            new string[] {
                "磁力、种子与在线视频，皆可轻松下载",
                "智能寻源与分片校验，支持断点续传",
                "自动优化网络连接，提升下载连通性",
                "扫码添加任务，手机随时查看进度"
            },
            new string[] {
                "集结常用工具，一个入口高效调用",
                "二维码、便签、搜索历史与书签，收纳有序",
                "离线可用，无网络环境亦能从容使用",
                "数据留存本地，个人资料安心掌控"
            }
        };
        static readonly string[] BrandChips = { "桌面分区", "局域网传书", "磁力下载", "离线宝盒" };

        enum Phase { Idle, Installing, Done }
        Phase phase = Phase.Idle;
        int progTarget;
        volatile string workerMsg = "";
        volatile bool workerDone;
        string workerResult = "", workerError = "";
        DateTime installStart;
        string installDir = "";
        bool optAuto, optDesk;
        float progShown;

        TextBox path;
        Panel pathBox;
        CleanButton browse, install, cancel, importOld;
        NiceCheck auto, desk, agree;
        Label status, pctLabel, lblPath;
        LinkLabel link;
        Panel progressPanel;
        CarouselPanel carousel;
        System.Windows.Forms.Timer animTimer;
        int hotBtn;
        DateTime lastTick;
        int slideCur = 0, slidePrev = -1;
        float slideT = 1f, slideMs = 0f, ambient = 0f;

        Font fTag, fTitle, fBrand, fSlogan, fDesc, fBullet, fPct, fSmall, fChip, fStar;

        static void PaintOldLogo(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(4, 4, 56, 56);
            using (LinearGradientBrush br = new LinearGradientBrush(r, Amber, Amber2, 45f))
                g.FillEllipse(br, r);
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            using (Font f = new Font("Microsoft YaHei", 23f, FontStyle.Bold))
            using (SolidBrush ink = new SolidBrush(Ink))
            {
                RectangleF fr = new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 1);
                g.DrawString("格", f, ink, fr, sf);
            }
        }

        void SetPalette()
        {
            if (dark)
            {
                Surface = Color.FromArgb(20, 23, 32);
                SurfaceAlt = Color.FromArgb(30, 35, 48);
                Line = Color.FromArgb(42, 48, 65);
                Line2 = Color.FromArgb(66, 75, 96);
                TextColor = Color.FromArgb(240, 244, 250);
                Sub = Color.FromArgb(164, 176, 196);
                Hint = Color.FromArgb(116, 127, 148);
                InputBg = Color.FromArgb(15, 18, 26);
                InputBorder = Color.FromArgb(56, 65, 84);
                SlideTop = Color.FromArgb(22, 29, 41);
                SlideBottom = Color.FromArgb(13, 17, 25);
                DescText = Color.FromArgb(208, 220, 236);
                BulletText = Color.FromArgb(220, 228, 240);
                DotOff = Color.FromArgb(95, 174, 190, 210);
                ChipFill = Color.FromArgb(22, 255, 255, 255);
                ChipText = Color.FromArgb(226, 235, 246);
                MiniTagBg = Color.FromArgb(214, 22, 28, 40);
                ArtFill = Color.FromArgb(18, 255, 255, 255);
                ArtCard = Color.FromArgb(36, 42, 58);
                ArtLine = Color.FromArgb(196, 230, 240);
                ArtDot = Color.FromArgb(64, 255, 255, 255);
                OnAccent = Color.FromArgb(20, 28, 38);
                ShadowColor = Color.FromArgb(56, 0, 0, 0);
                Primary1 = Color.FromArgb(224, 180, 84);
                Primary2 = Color.FromArgb(180, 130, 40);
                PrimaryHover1 = Color.FromArgb(236, 196, 110);
                PrimaryHover2 = Color.FromArgb(196, 148, 54);
                PrimaryText = Color.FromArgb(28, 20, 6);
                PrimaryDis1 = Color.FromArgb(96, 88, 70);
                PrimaryDis2 = Color.FromArgb(76, 70, 56);
                PrimaryDisText = Color.FromArgb(160, 152, 134);
                GhostBg = Surface;
                GhostHover = Color.FromArgb(44, 40, 30);
                GhostBorder = Line2;
                GhostText = Sub;
                LinkColor = Color.FromArgb(224, 180, 84);
                LinkHot = Color.FromArgb(240, 208, 140);
                Accent = new Color[] {
                    Color.FromArgb(224, 180, 84), Color.FromArgb(210, 164, 64),
                    Color.FromArgb(232, 196, 120), Color.FromArgb(190, 140, 44),
                    Color.FromArgb(160, 116, 30)
                };
                Accent2 = new Color[] {
                    Color.FromArgb(180, 130, 40), Color.FromArgb(168, 120, 32),
                    Color.FromArgb(196, 148, 54), Color.FromArgb(150, 106, 24),
                    Color.FromArgb(120, 86, 18)
                };
            }
            else
            {
                Surface = Color.FromArgb(255, 255, 255);
                SurfaceAlt = Color.FromArgb(250, 246, 238);
                Line = Color.FromArgb(236, 228, 214);
                Line2 = Color.FromArgb(216, 204, 182);
                TextColor = Color.FromArgb(40, 32, 18);
                Sub = Color.FromArgb(96, 84, 60);
                Hint = Color.FromArgb(140, 124, 96);
                InputBg = Color.FromArgb(251, 248, 242);
                InputBorder = Color.FromArgb(216, 204, 182);
                SlideTop = Color.FromArgb(251, 246, 232);
                SlideBottom = Color.FromArgb(244, 230, 200);
                DescText = Color.FromArgb(58, 76, 84);
                BulletText = Color.FromArgb(46, 62, 70);
                DotOff = Color.FromArgb(255, 190, 204, 198);
                ChipFill = Color.FromArgb(210, 255, 255, 255);
                ChipText = Color.FromArgb(44, 66, 64);
                MiniTagBg = Color.FromArgb(235, 255, 255, 255);
                ArtFill = Color.FromArgb(238, 255, 255, 255);
                ArtCard = Color.FromArgb(255, 255, 255);
                ArtLine = Color.FromArgb(72, 92, 100);
                ArtDot = Color.FromArgb(255, 158, 178, 170);
                OnAccent = Color.White;
                ShadowColor = Color.FromArgb(22, 90, 60, 18);
                Primary1 = Color.FromArgb(219, 176, 79);
                Primary2 = Color.FromArgb(169, 120, 23);
                PrimaryHover1 = Color.FromArgb(227, 186, 96);
                PrimaryHover2 = Color.FromArgb(184, 134, 32);
                PrimaryText = Color.White;
                PrimaryDis1 = Color.FromArgb(224, 216, 200);
                PrimaryDis2 = Color.FromArgb(210, 200, 180);
                PrimaryDisText = Color.FromArgb(168, 158, 140);
                GhostBg = Surface;
                GhostHover = Color.FromArgb(248, 244, 236);
                GhostBorder = Color.FromArgb(216, 208, 192);
                GhostText = Color.FromArgb(96, 84, 60);
                LinkColor = Color.FromArgb(169, 120, 23);
                LinkHot = Color.FromArgb(138, 99, 16);
                Accent = new Color[] {
                    Color.FromArgb(201, 150, 43), Color.FromArgb(176, 126, 24),
                    Color.FromArgb(214, 168, 60), Color.FromArgb(150, 108, 20),
                    Color.FromArgb(120, 86, 16)
                };
                Accent2 = new Color[] {
                    Color.FromArgb(169, 120, 23), Color.FromArgb(150, 108, 20),
                    Color.FromArgb(184, 134, 32), Color.FromArgb(128, 92, 14),
                    Color.FromArgb(100, 72, 12)
                };
            }
        }

        void InitFonts()
        {
            fTag = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            fTitle = new Font("Microsoft YaHei", 27f, FontStyle.Bold);
            fBrand = new Font("Microsoft YaHei", 38f, FontStyle.Bold);
            fSlogan = new Font("Microsoft YaHei", 15f, FontStyle.Bold);
            fDesc = new Font("Microsoft YaHei", 10.5f);
            fBullet = new Font("Microsoft YaHei", 9.8f);
            fPct = new Font("Microsoft YaHei", 20f, FontStyle.Bold);
            fSmall = new Font("Microsoft YaHei", 8.3f);
            fChip = new Font("Microsoft YaHei", 9f);
            fStar = new Font("Microsoft YaHei", 11f, FontStyle.Bold);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (animTimer != null) animTimer.Stop(); } catch { }
                try { if (animTimer != null) animTimer.Dispose(); } catch { }
                Font[] fs = new Font[] { fTag, fTitle, fBrand, fSlogan, fDesc, fBullet, fPct, fSmall, fChip, fStar };
                foreach (Font f in fs) { try { if (f != null) f.Dispose(); } catch { } }
            }
            base.Dispose(disposing);
        }

        public SetupForm()
        {
            dark = SysTheme.IsDark();
            SetPalette();
            Text = Inst.AppName + " 安装程序";
            ClientSize = new Size(760, 620);
            StartPosition = FormStartPosition.CenterScreen;
            // 自绘标题栏：无系统标题条，也不显示小图标和“格格坞 安装”字样
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Surface;
            ForeColor = TextColor;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            try { using (Stream ic = Inst.Res("app.ico")) { if (ic != null) this.Icon = new Icon(ic); } } catch { }
            InitFonts();

            // ---- 顶部功能轮播（PPT 式自动播放） ----
            carousel = new CarouselPanel();
            carousel.Location = new Point(0, 0);
            carousel.Size = new Size(ClientSize.Width, 340);
            carousel.BackColor = SlideTop;
            carousel.Paint += delegate(object s, PaintEventArgs e) { PaintCarousel(e.Graphics); };
            carousel.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                int h = HitCaption(e.Location);
                if (h == 2) { Close(); return; }
                if (h == 1) { WindowState = FormWindowState.Minimized; return; }
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 0x2, 0); // 拖动窗口
            };
            carousel.MouseMove += delegate(object s, MouseEventArgs e)
            {
                int h = HitCaption(e.Location);
                if (h != hotBtn)
                {
                    hotBtn = h;
                    carousel.Cursor = h == 0 ? Cursors.Default : Cursors.Hand;
                    carousel.Invalidate();
                }
            };
            carousel.MouseLeave += delegate
            {
                if (hotBtn != 0)
                {
                    hotBtn = 0;
                    carousel.Cursor = Cursors.Default;
                    carousel.Invalidate();
                }
            };
            Controls.Add(carousel);

            // ---- 安装位置 ----
            lblPath = new Label();
            lblPath.Text = "安装位置";
            lblPath.ForeColor = Sub;
            lblPath.BackColor = Surface;
            lblPath.Font = new Font("Microsoft YaHei", 8.8f);
            lblPath.Location = new Point(40, 353);
            lblPath.Size = new Size(200, 18);
            Controls.Add(lblPath);

            pathBox = new Panel();
            pathBox.Location = new Point(40, 375);
            pathBox.Size = new Size(548, 38);
            pathBox.BackColor = Surface;
            pathBox.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF r = new RectangleF(0.5f, 0.5f, pathBox.Width - 1f, pathBox.Height - 1f);
                using (GraphicsPath p = RoundRectF(r, 9f))
                using (SolidBrush fb = new SolidBrush(path.Enabled ? InputBg : SurfaceAlt))
                using (Pen pen = new Pen(InputBorder, 1f))
                {
                    g.FillPath(fb, p);
                    g.DrawPath(pen, p);
                }
            };
            Controls.Add(pathBox);

            path = new TextBox();
            path.Text = Inst.DefaultDir;
            path.ReadOnly = true;
            path.TabStop = false;
            path.BorderStyle = BorderStyle.None;
            path.AutoSize = false;
            path.Location = new Point(14, 9);
            path.Size = new Size(520, 21);
            path.Font = new Font("Microsoft YaHei", 9.5f);
            path.BackColor = InputBg;
            path.ForeColor = TextColor;
            pathBox.Controls.Add(path);

            browse = MakeGhostButton("浏览…", 9f);
            browse.Location = new Point(600, 375);
            browse.Size = new Size(120, 38);
            browse.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.Description = "选择安装目录";
                    if (Directory.Exists(path.Text)) d.SelectedPath = path.Text;
                    if (d.ShowDialog() == DialogResult.OK) path.Text = Path.Combine(d.SelectedPath, "GeGeWu");
                }
            };
            Controls.Add(browse);

            // ---- 选项 ----
            auto = MakeCheck("开机自动启动（推荐）", true);
            auto.Location = new Point(40, 428);
            auto.Size = new Size(236, 24);
            Controls.Add(auto);

            desk = MakeCheck("创建桌面快捷方式", false);
            desk.Location = new Point(286, 428);
            desk.Size = new Size(220, 24);
            Controls.Add(desk);

            agree = MakeCheck("", false);
            agree.Location = new Point(40, 466);
            agree.Size = new Size(22, 24);
            Controls.Add(agree);

            link = new LinkLabel();
            link.Text = "我已阅读并同意《使用协议》";
            link.LinkArea = new LinkArea(7, 6);
            link.LinkColor = LinkColor;
            link.ActiveLinkColor = LinkHot;
            link.VisitedLinkColor = LinkColor;
            link.ForeColor = Sub;
            link.BackColor = Surface;
            link.LinkBehavior = LinkBehavior.HoverUnderline;
            link.Font = new Font("Microsoft YaHei", 9.3f);
            link.Location = new Point(64, 468);
            link.Size = new Size(320, 22);
            link.LinkClicked += delegate
            {
                string t = Inst.AgreementText();
                if (t == null) t = "协议文件缺失。";
                using (EulaForm f = new EulaForm(t)) f.ShowDialog(this);
            };
            Controls.Add(link);

            // ---- 状态与进度 ----
            status = new Label();
            status.ForeColor = Hint;
            status.BackColor = Surface;
            status.Font = new Font("Microsoft YaHei", 8.8f);
            status.Location = new Point(40, 504);
            status.Size = new Size(590, 20);
            status.Text = Inst.DefaultDir.StartsWith(@"D:\", StringComparison.OrdinalIgnoreCase)
                ? "默认安装到 D 盘，可点击「浏览…」更换位置"
                : "安装到当前用户目录，无需管理员权限";
            Controls.Add(status);

            pctLabel = new Label();
            pctLabel.ForeColor = Primary2;
            pctLabel.BackColor = Surface;
            pctLabel.Font = new Font("Microsoft YaHei", 8.8f, FontStyle.Bold);
            pctLabel.Location = new Point(640, 504);
            pctLabel.Size = new Size(80, 20);
            pctLabel.TextAlign = ContentAlignment.TopRight;
            pctLabel.Visible = false;
            Controls.Add(pctLabel);

            progressPanel = new Panel();
            progressPanel.Location = new Point(40, 531);
            progressPanel.Size = new Size(680, 9);
            progressPanel.BackColor = Surface;
            progressPanel.Visible = false;
            progressPanel.Paint += delegate(object s, PaintEventArgs e) { PaintProgress(e.Graphics); };
            Controls.Add(progressPanel);

            // ---- 操作按钮 ----
            install = new CleanButton();
            install.Text = "立即安装";
            install.Location = new Point(40, 556);
            install.Size = new Size(488, 48);
            install.BackColor = Surface;
            install.Font = new Font("Microsoft YaHei", 12f, FontStyle.Bold);
            install.ForeColor = PrimaryText;
            install.Cursor = Cursors.Hand;
            install.Painted += delegate(object s, PaintEventArgs e) { PaintPrimaryButton(install, e); };
            install.MouseEnter += delegate { install.Tag = true; install.Invalidate(); };
            install.MouseLeave += delegate { install.Tag = false; install.Invalidate(); };
            install.Click += delegate
            {
                if (phase == Phase.Done)
                {
                    try
                    {
                        // 安装释放的主程序名为 Inst.MainExe（格格坞.exe）
                        ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(installDir, Inst.MainExe));
                        psi.WorkingDirectory = installDir;
                        Process.Start(psi);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("启动失败：" + ex.Message, Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    Close();
                    return;
                }
                if (phase != Phase.Idle) return;
                if (!agree.Checked)
                {
                    MessageBox.Show("请先勾选同意《使用协议》。", Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                StartInstall();
            };
            Controls.Add(install);

            cancel = MakeGhostButton("取消", 10.5f);
            cancel.Location = new Point(544, 556);
            cancel.Size = new Size(176, 48);
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);

            importOld = MakeGhostButton("导入旧机数据", 10.5f);
            importOld.Location = new Point(544, 556);
            importOld.Size = new Size(176, 48);
            importOld.Visible = false;
            importOld.Click += delegate { ImportOldData(); };
            Controls.Add(importOld);

            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 33;
            animTimer.Tick += delegate { OnAnimTick(); };
            lastTick = DateTime.Now;
            animTimer.Start();

            ApplyTheme();
        }

        NiceCheck MakeCheck(string text, bool checkedState)
        {
            NiceCheck c = new NiceCheck();
            c.Text = text;
            c.Checked = checkedState;
            c.BackColor = Surface;
            c.ForeColor = TextColor;
            return c;
        }

        CleanButton MakeGhostButton(string text, float fontSize)
        {
            CleanButton b = new CleanButton();
            b.Text = text;
            b.BackColor = Surface;
            b.ForeColor = GhostText;
            b.Font = new Font("Microsoft YaHei", fontSize);
            b.Cursor = Cursors.Hand;
            b.Painted += delegate(object s, PaintEventArgs e) { PaintGhostButton(b, e); };
            b.MouseEnter += delegate { b.Tag = true; b.Invalidate(); };
            b.MouseLeave += delegate { b.Tag = false; b.Invalidate(); };
            return b;
        }

        void ApplyTheme()
        {
            SetPalette();
            BackColor = Surface;
            ForeColor = TextColor;
            if (carousel != null) { carousel.BackColor = SlideTop; carousel.Invalidate(); }
            if (pathBox != null) pathBox.BackColor = Surface;
            if (pathBox != null) pathBox.Invalidate();
            if (path != null) { path.BackColor = InputBg; path.ForeColor = TextColor; }
            if (lblPath != null) { lblPath.BackColor = Surface; lblPath.ForeColor = Sub; }
            NiceCheck[] cks = new NiceCheck[] { auto, desk, agree };
            foreach (NiceCheck c in cks)
            {
                if (c == null) continue;
                c.BackColor = Surface;
                c.ForeColor = TextColor;
                c.BoxBg = InputBg;
                c.BoxBorder = InputBorder;
                c.CheckedFill = dark ? Primary2 : Primary2;
                c.CheckMark = dark ? Color.FromArgb(15, 34, 26) : Color.White;
                c.Invalidate();
            }
            if (link != null)
            {
                link.BackColor = Surface;
                link.ForeColor = Sub;
                link.LinkColor = LinkColor;
                link.ActiveLinkColor = LinkHot;
                link.VisitedLinkColor = LinkColor;
                link.Invalidate();
            }
            if (status != null) { status.BackColor = Surface; status.ForeColor = Hint; }
            if (pctLabel != null) { pctLabel.BackColor = Surface; pctLabel.ForeColor = Primary2; }
            if (progressPanel != null) { progressPanel.BackColor = Surface; progressPanel.Invalidate(); }
            CleanButton[] bs = new CleanButton[] { browse, install, cancel, importOld };
            foreach (CleanButton b in bs) { if (b == null) continue; b.BackColor = Surface; b.ForeColor = TextColor; b.Invalidate(); }
            Refresh();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { install.Focus(); } catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 安装进行中不允许用户关闭窗口，避免进程退出导致半成品安装
            if (phase == Phase.Installing && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // WM_SETTINGCHANGE / WM_SYSCOLORCHANGE：系统切换深色浅色时实时跟随
            if (m.Msg == 0x001A || m.Msg == 0x0015)
            {
                bool d = SysTheme.IsDark();
                if (d != dark)
                {
                    dark = d;
                    ApplyTheme();
                }
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Normal && Width > 0 && Height > 0)
            {
                using (GraphicsPath p = RoundRect(new Rectangle(0, 0, Width, Height), 14))
                    Region = new Region(p);
            }
            else
            {
                Region = null;
            }
        }

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW：无边框窗口保留系统投影
                return cp;
            }
        }

        // 右上角自绘窗口按钮（叠在轮播画面上）
        int HitCaption(Point p)
        {
            if (p.Y >= 10 && p.Y <= 40)
            {
                if (p.X >= carousel.Width - 40 && p.X <= carousel.Width - 8) return 2;
                if (p.X >= carousel.Width - 72 && p.X <= carousel.Width - 40) return 1;
            }
            return 0;
        }

        // ---------------- 安装流程 ----------------
        void SetInputsEnabled(bool on)
        {
            if (path != null) path.Enabled = on;
            if (browse != null) { browse.Enabled = on; browse.Invalidate(); }
            if (auto != null) { auto.Enabled = on; auto.Invalidate(); }
            if (desk != null) { desk.Enabled = on; desk.Invalidate(); }
            if (agree != null) { agree.Enabled = on; agree.Invalidate(); }
            if (link != null) link.Enabled = on;
            if (pathBox != null) pathBox.Invalidate();
        }

        void StartInstall()
        {
            installDir = path.Text.Trim();
            if (installDir.Length == 0)
            {
                MessageBox.Show("请选择安装位置。", Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            optAuto = auto.Checked;
            optDesk = desk.Checked;
            phase = Phase.Installing;
            progShown = 0f;
            progTarget = 0;
            workerMsg = "正在准备安装环境…";
            workerDone = false;
            workerResult = "";
            workerError = "";
            installStart = DateTime.Now;
            SetInputsEnabled(false);
            cancel.Enabled = false;
            cancel.Invalidate();
            if (importOld != null) { importOld.Visible = false; importOld.Enabled = true; }
            install.Enabled = false;
            install.Tag = false;
            install.Text = "安装中 0%";
            install.Invalidate();
            pctLabel.Text = "0%";
            pctLabel.Visible = true;
            progressPanel.Visible = true;
            progressPanel.Invalidate();
            status.Text = workerMsg;

            Thread th = new Thread(delegate()
            {
                string msg;
                string r = Inst.Install(installDir, optAuto, optDesk, out msg, delegate(int p, string t)
                {
                    progTarget = p;
                    workerMsg = t;
                });
                workerError = msg;
                workerResult = r;
                workerDone = true;
            });
            th.IsBackground = true;
            th.Start();
        }

        void FinishInstall()
        {
            if (workerResult == "ok")
            {
                phase = Phase.Done;
                progShown = 1f;
                pctLabel.Text = "100%";
                status.Text = "安装完成，点击「立即体验」启动格格坞";
                install.Enabled = true;
                install.Text = "立即体验";
                install.Location = new Point(40, 556);
                install.Size = new Size(488, 48);
                install.Tag = false;
                install.Invalidate();
                cancel.Visible = false;
                if (importOld != null)
                {
                    importOld.Text = "导入旧机数据";
                    importOld.Enabled = true;
                    importOld.Visible = true;
                    importOld.Tag = false;
                    importOld.Invalidate();
                }
                status.Text = "安装完成，点击「立即体验」启动格格坞；换机可先导入旧机数据包";
                progressPanel.Invalidate();
            }
            else
            {
                phase = Phase.Idle;
                install.Enabled = true;
                install.Text = "立即安装";
                install.Tag = false;
                install.Invalidate();
                pctLabel.Visible = false;
                progressPanel.Visible = false;
                progShown = 0f;
                SetInputsEnabled(true);
                cancel.Enabled = true;
                cancel.Invalidate();
                if (importOld != null) importOld.Visible = false;
                status.Text = "安装失败：" + workerError;
                MessageBox.Show("安装失败：" + workerError, Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            Refresh();
        }

        // 安装完成页：从旧机导出的加密数据包（.ggwu）恢复用户数据与自定义头像
        void ImportOldData()
        {
            if (phase != Phase.Done) return;
            string file = "";
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "选择旧机导出的用户数据包";
                d.Filter = "GeGeWu user data (*.ggwu)|*.ggwu|All files (*.*)|*.*";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                file = d.FileName;
            }
            try
            {
                string head = "";
                using (StreamReader sr = new StreamReader(file, Encoding.UTF8, true))
                {
                    char[] buf = new char[32];
                    int n = sr.Read(buf, 0, buf.Length);
                    head = new string(buf, 0, n);
                }
                if (head.Replace("\r\n", "\n").TrimStart('\uFEFF').StartsWith(UserDataCrypto.LegacyMagic))
                {
                    MessageBox.Show("旧版明文数据包已停用，请在旧机升级格格坞后重新导出加密数据包。", Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string pwd;
                using (DataPackPassForm pf = new DataPackPassForm(
                    "导入旧机数据", "请输入旧机导出数据包时设置的迁移口令。", "下一步", !dark))
                {
                    if (pf.ShowDialog(this) != DialogResult.OK) return;
                    pwd = pf.Password;
                }
                UserDataPackage pkg = null;
                Cursor oldCur = Cursor;
                Cursor = Cursors.WaitCursor;
                try
                {
                    string text = File.ReadAllText(file, Encoding.UTF8);
                    if (UserDataCrypto.LooksLegacy(text))
                    {
                        MessageBox.Show("旧版明文数据包已停用，请在旧机升级格格坞后重新导出加密数据包。", Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    string err;
                    string plain = UserDataCrypto.DecryptPackage(pwd, text, out err);
                    if (plain != null) pkg = UserDataPackage.Parse(plain, out err);
                    if (pkg == null)
                    {
                        MessageBox.Show(UserDataCrypto.BadMessage, Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
                finally { Cursor = oldCur; }

                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeGeWu");
                if (UserDataApply.IsUsed(root, pkg.Id))
                {
                    MessageBox.Show("该数据包已在本机导入过，不能重复导入。", Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string dataRoot = Path.Combine(root, "data");
                int failed; bool avatar;
                Cursor = Cursors.WaitCursor;
                try
                {
                    UserDataApply.Backup(root, dataRoot);
                    UserDataApply.ApplyFiles(pkg, root, dataRoot, out failed, out avatar);
                    if (failed == 0) UserDataApply.MarkUsed(root, pkg.Id);
                }
                finally { Cursor = oldCur; }
                if (failed > 0)
                {
                    MessageBox.Show("导入未完成：" + failed + " 个文件写入失败，请检查磁盘权限后重试。", Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                status.Text = "已导入旧机数据 " + pkg.Files.Count + " 个文件" + (avatar ? "（含自定义头像）" : "") + "，点击「立即体验」启动";
                importOld.Text = "已导入旧机数据";
                importOld.Enabled = false;
                importOld.Tag = false;
                importOld.Invalidate();
                Refresh();
                MessageBox.Show("导入成功：已恢复 " + pkg.Files.Count + " 个文件" + (avatar ? "（含自定义头像）" : "") + "。\n点击「立即体验」启动格格坞。",
                    Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("导入失败：" + ex.Message, Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---------------- 轮播动画 ----------------
        void OnAnimTick()
        {
            DateTime now = DateTime.Now;
            float dt = (float)(now - lastTick).TotalMilliseconds;
            lastTick = now;
            if (dt < 0f) dt = 0f;
            if (dt > 120f) dt = 120f;
            ambient += dt;
            if (slidePrev >= 0)
            {
                slideT += dt / 520f;
                if (slideT >= 1f) { slideT = 1f; slidePrev = -1; }
            }
            else
            {
                slideMs += dt;
                if (slideMs >= 4300f)
                {
                    slidePrev = slideCur;
                    slideCur = (slideCur + 1) % SlideTags.Length;
                    slideT = 0f;
                    slideMs = 0f;
                }
            }
            if (phase == Phase.Installing)
            {
                float elapsed = (float)(now - installStart).TotalMilliseconds;
                float target;
                if (workerDone) target = 1f;
                else
                {
                    float byStage = progTarget / 100f;
                    float byTime = Math.Min(0.9f, elapsed / 1600f * 0.9f);
                    target = Math.Max(byStage, byTime);
                }
                if (target > progShown)
                {
                    float k = 1f - (float)Math.Exp(-dt / 150f);
                    progShown += (target - progShown) * k;
                    if (progShown > target - 0.002f) progShown = target;
                }
                int pct = (int)(progShown * 100f);
                if (pct > 100) pct = 100;
                string m = workerMsg;
                if (m == null) m = "";
                if (status != null) status.Text = m;
                if (pctLabel != null) pctLabel.Text = pct + "%";
                if (install != null && install.Enabled == false) { install.Text = "安装中 " + pct + "%"; install.Invalidate(); }
                if (progressPanel != null) progressPanel.Invalidate();
                if (workerDone && elapsed >= 1500f && progShown >= 0.988f)
                {
                    progShown = 1f;
                    FinishInstall();
                }
            }
            if (carousel != null) carousel.Invalidate();
        }

        static float Ease(float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return t * t * (3f - 2f * t);
        }

        // ---------------- 按钮与进度条绘制 ----------------
        void PaintPrimaryButton(CleanButton b, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool hot = b.Tag is bool && (bool)b.Tag && b.Enabled;
            using (SolidBrush parent = new SolidBrush(Surface))
                g.FillRectangle(parent, 0, 0, b.Width, b.Height);
            if (b.Enabled)
            {
                using (SolidBrush sh = new SolidBrush(ShadowColor))
                using (GraphicsPath sp = RoundRectF(new RectangleF(2f, 5f, b.Width - 4f, b.Height - 4f), 12f))
                    g.FillPath(sh, sp);
            }
            Color c1, c2;
            if (!b.Enabled) { c1 = PrimaryDis1; c2 = PrimaryDis2; }
            else if (hot) { c1 = PrimaryHover1; c2 = PrimaryHover2; }
            else { c1 = Primary1; c2 = Primary2; }
            RectangleF rr = new RectangleF(0.5f, 0.5f, b.Width - 1f, b.Height - 1f);
            using (GraphicsPath p = RoundRectF(rr, 12f))
            using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(0, 0, b.Width, b.Height), c1, c2, 90f))
            {
                g.FillPath(br, p);
                if (b.Enabled)
                    using (Pen gloss = new Pen(Color.FromArgb(dark ? 38 : 46, 255, 255, 255), 1f))
                        g.DrawLine(gloss, 16f, 1.5f, b.Width - 17f, 1.5f);
            }
            Color tc = b.Enabled ? PrimaryText : PrimaryDisText;
            TextRenderer.DrawText(g, b.Text, b.Font, new Rectangle(0, 0, b.Width, b.Height - 1), tc,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void PaintGhostButton(CleanButton b, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool hot = b.Tag is bool && (bool)b.Tag && b.Enabled;
            using (SolidBrush parent = new SolidBrush(Surface))
                g.FillRectangle(parent, 0, 0, b.Width, b.Height);
            RectangleF rr = new RectangleF(0.5f, 0.5f, b.Width - 1f, b.Height - 1f);
            Color fill = !b.Enabled ? Surface : (hot ? GhostHover : GhostBg);
            Color border = !b.Enabled ? Line : GhostBorder;
            Color tc = !b.Enabled ? Hint : (hot ? TextColor : GhostText);
            float rad = b.Height >= 44 ? 12f : 9f;
            using (GraphicsPath p = RoundRectF(rr, rad))
            using (SolidBrush fb = new SolidBrush(fill))
            using (Pen pen = new Pen(border, 1f))
            {
                g.FillPath(fb, p);
                g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, b.Text, b.Font, new Rectangle(0, 0, b.Width, b.Height - 1), tc,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void PaintProgress(Graphics g)
        {
            int W = progressPanel.Width, H = progressPanel.Height;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush parent = new SolidBrush(Surface))
                g.FillRectangle(parent, 0, 0, W, H);
            using (GraphicsPath tp = RoundRect(new Rectangle(0, 0, W, H), H / 2))
            using (SolidBrush tb = new SolidBrush(dark ? SurfaceAlt : Color.FromArgb(231, 240, 236)))
                g.FillPath(tb, tp);
            float p = progShown;
            if (p < 0f) p = 0f;
            if (p > 1f) p = 1f;
            float fw = W * p;
            if (fw > 1f)
            {
                if (fw < H) fw = H;
                RectangleF fr = new RectangleF(0f, 0f, fw, H);
                using (GraphicsPath fp = RoundRectF(fr, H / 2f))
                using (LinearGradientBrush br = new LinearGradientBrush(new RectangleF(0f, 0f, Math.Max(fw, 1f), H), Primary1, Primary2, 0f))
                    g.FillPath(br, fp);
                GraphicsState st = g.Save();
                try
                {
                    using (GraphicsPath cp = RoundRectF(fr, H / 2f))
                        g.SetClip(cp);
                    float sweep = (ambient % 1400f) / 1400f;
                    float sx = sweep * (fw + 90f) - 90f;
                    using (SolidBrush band = new SolidBrush(Color.FromArgb(58, 255, 255, 255)))
                        g.FillRectangle(band, sx, 0f, 38f, H);
                }
                finally { g.Restore(st); }
            }
        }

        void PaintCarousel(Graphics g)
        {
            int W = carousel.Width, H = carousel.Height;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            if (slidePrev >= 0)
            {
                float e = Ease(slideT);
                DrawSlide(g, slidePrev, -W * e, W, H);
                DrawSlide(g, slideCur, W * (1f - e), W, H);
            }
            else
            {
                DrawSlide(g, slideCur, 0f, W, H);
            }
            DrawDots(g, W, H);
            DrawCaptionButtons(g, W);
        }

        void DrawCaptionButtons(Graphics g, int W)
        {
            Rectangle rClose = new Rectangle(W - 40, 10, 32, 30);
            Rectangle rMin = new Rectangle(W - 72, 10, 32, 30);
            if (hotBtn == 2)
            {
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(196, 64, 64)))
                    g.FillRectangle(bg, rClose);
            }
            else if (hotBtn == 1)
            {
                using (SolidBrush bg = new SolidBrush(dark ? Color.FromArgb(46, 55, 72) : Color.FromArgb(222, 234, 229)))
                    g.FillRectangle(bg, rMin);
            }
            Color glyph = dark ? Color.FromArgb(206, 218, 234) : Color.FromArgb(86, 102, 110);
            using (Pen p = new Pen(hotBtn == 2 ? Color.White : glyph, 1.5f))
            {
                // 关闭：×
                g.DrawLine(p, rClose.X + 11, 19, rClose.X + 21, 31);
                g.DrawLine(p, rClose.X + 21, 19, rClose.X + 11, 31);
                // 最小化：—
                g.DrawLine(p, rMin.X + 10, 25, rMin.X + 22, 25);
            }
        }

        void DrawSlide(Graphics g, int idx, float ox, int W, int H)
        {
            GraphicsState st = g.Save();
            try
            {
                g.TranslateTransform(ox, 0f);
                Color accent = Accent[idx];
                Color accent2 = Accent2[idx];
                using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0, 0, W, H), SlideTop, SlideBottom, 90f))
                    g.FillRectangle(bg, 0, 0, W, H);

                // 光晕与漂浮圆点
                float pulse = (float)Math.Sin(ambient / 1500.0) * 8f;
                using (SolidBrush b1 = new SolidBrush(Color.FromArgb(30, accent)))
                    g.FillEllipse(b1, 406 - pulse, -32 - pulse, 376, 376);
                using (SolidBrush b2 = new SolidBrush(Color.FromArgb(dark ? 18 : 16, accent2)))
                    g.FillEllipse(b2, -130, 196, 340, 290);
                for (int i = 0; i < 6; i++)
                {
                    float ang = ambient / 2400f + i * 1.05f;
                    float px = 448 + (i * 53) % 250 + (float)Math.Sin(ang) * 8f;
                    float py = 36 + (i * 47) % 240 + (float)Math.Cos(ang * 0.8f) * 8f;
                    int a = 26 + (i % 3) * 14;
                    using (SolidBrush db = new SolidBrush(Color.FromArgb(a, accent)))
                        g.FillEllipse(db, px, py, 5 + (i % 2) * 3, 5 + (i % 2) * 3);
                }
                using (Pen bp = new Pen(Color.FromArgb(dark ? 52 : 36, accent), 1f))
                    g.DrawLine(bp, 0, H - 1, W, H - 1);

                if (idx == 0) DrawBrandSlide(g, accent, accent2, W, H);
                else DrawFeatureSlide(g, idx, accent, accent2, W, H);
            }
            finally
            {
                g.Restore(st);
            }
        }

        void DrawDots(Graphics g, int W, int H)
        {
            int n = SlideTags.Length;
            float dotW = 18f, small = 6f, gap = 10f, total = 0f;
            for (int i = 0; i < n; i++) total += (i == slideCur ? dotW : small) + (i < n - 1 ? gap : 0f);
            float x = (W - total) / 2f;
            float y = H - 24f;
            for (int i = 0; i < n; i++)
            {
                bool on = (i == slideCur);
                float w = on ? dotW : small;
                Color c = on ? Accent[slideCur] : DotOff;
                using (SolidBrush b = new SolidBrush(c))
                    g.FillEllipse(b, x, y, w, small);
                x += w + gap;
            }
        }

        void DrawTag(Graphics g, float x, float y, string text, Color accent)
        {
            Size sz = TextRenderer.MeasureText(text, fTag);
            float w = sz.Width + 22f, h = 26f;
            RectangleF r = new RectangleF(x, y, w, h);
            using (GraphicsPath p = RoundRectF(r, 13f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(dark ? 38 : 22, accent)))
            using (Pen pen = new Pen(Color.FromArgb(dark ? 125 : 95, accent), 1f))
            {
                g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, text, fTag, new Rectangle((int)x, (int)y, (int)w, (int)h), accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void DrawMiniTag(Graphics g, float x, float y, string text, Color accent)
        {
            Size sz = TextRenderer.MeasureText(text, fSmall);
            float w = sz.Width + 20f, h = 24f;
            RectangleF r = new RectangleF(x, y, w, h);
            using (GraphicsPath p = RoundRectF(r, 12f))
            using (SolidBrush fill = new SolidBrush(MiniTagBg))
            using (Pen pen = new Pen(Color.FromArgb(dark ? 78 : 80, accent), 1f))
            {
                g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, text, fSmall, new Rectangle((int)x, (int)y, (int)w, (int)h), Color.FromArgb(dark ? 216 : 255, accent),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void DrawBrandSlide(Graphics g, Color accent, Color accent2, int W, int H)
        {
            using (SolidBrush tb = new SolidBrush(TextColor))
                g.DrawString("格格坞", fBrand, tb, 50, 62);
            using (SolidBrush sb = new SolidBrush(accent))
                g.DrawString("格物致知，律韵祺祥", fSlogan, sb, 56, 138);
            using (SolidBrush db = new SolidBrush(DescText))
                g.DrawString("把桌面整理、局域网传书、磁力下载与离线工具，\n收进同一个轻巧的客户端。", fDesc, db, 56, 180);

            float cx = 56f, cy = 248f;
            for (int i = 0; i < BrandChips.Length; i++)
            {
                string chip = BrandChips[i];
                Size sz = TextRenderer.MeasureText(chip, fChip);
                float cw = sz.Width + 26f;
                if (cx + cw > 446f) { cx = 56f; cy += 38f; }
                RectangleF r = new RectangleF(cx, cy, cw, 30f);
                using (GraphicsPath p = RoundRectF(r, 8f))
                using (SolidBrush fill = new SolidBrush(ChipFill))
                using (Pen pen = new Pen(Color.FromArgb(dark ? 54 : 70, accent), 1f))
                {
                    g.FillPath(fill, p);
                    g.DrawPath(pen, p);
                }
                TextRenderer.DrawText(g, chip, fChip, new Rectangle((int)cx, (int)cy, (int)cw, 30), ChipText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                cx += cw + 10f;
            }

            // 右侧大 logo（不再显示版本胶囊）
            float lx = 592f, ly = 152f;
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(dark ? 34 : 30, accent)))
                g.FillEllipse(glow, lx - 106, ly - 106, 212, 212);
            using (Pen ring = new Pen(Color.FromArgb(dark ? 72 : 58, accent), 1.5f))
                g.DrawEllipse(ring, lx - 90, ly - 90, 180, 180);
            using (Pen ring2 = new Pen(Color.FromArgb(dark ? 30 : 28, accent), 1f))
                g.DrawEllipse(ring2, lx - 102, ly - 102, 204, 204);
            for (int i = 0; i < 3; i++)
            {
                double a = ambient / 1800.0 + i * 2.094;
                float px = lx + (float)Math.Cos(a) * 90f;
                float py = ly + (float)Math.Sin(a) * 90f;
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(dark ? 190 : 210, accent)))
                    g.FillEllipse(dot, px - 4, py - 4, 8, 8);
            }
            using (Bitmap bmp = BrandLogo.Render(150))
                g.DrawImage(bmp, lx - 75, ly - 75, 150, 150);
        }

        void DrawFeatureSlide(Graphics g, int idx, Color accent, Color accent2, int W, int H)
        {
            DrawTag(g, 56, 46, SlideTags[idx], accent);
            using (SolidBrush tb = new SolidBrush(TextColor))
                g.DrawString(SlideTitles[idx], fTitle, tb, 52, 82);
            using (SolidBrush db = new SolidBrush(Color.FromArgb(dark ? 170 : 190, accent)))
                g.DrawString(SlideDescs[idx], fDesc, db, 56, 144);
            string[] items = SlideBullets[idx];
            for (int i = 0; i < items.Length; i++)
            {
                float y = 188f + i * 30f;
                using (SolidBrush dot = new SolidBrush(accent))
                    g.FillEllipse(dot, 57, y + 8, 6, 6);
                using (SolidBrush b = new SolidBrush(BulletText))
                    g.DrawString(items[i], fBullet, b, 74, y);
            }
            if (idx == 1) DrawDesktopArt(g, accent);
            else if (idx == 2) DrawChuanShuArt(g, accent);
            else if (idx == 3) DrawCiArt(g, accent, accent2);
            else DrawBaoHeArt(g, accent);
        }

        void DrawArtFrame(Graphics g, RectangleF frame, Color accent, float rad)
        {
            using (SolidBrush sh = new SolidBrush(ShadowColor))
            using (GraphicsPath sp = RoundRectF(new RectangleF(frame.X + 3, frame.Y + 7, frame.Width, frame.Height), rad + 2f))
                g.FillPath(sh, sp);
            using (GraphicsPath p = RoundRectF(frame, rad))
            using (SolidBrush fill = new SolidBrush(ArtFill))
            using (Pen pen = new Pen(Color.FromArgb(dark ? 70 : 88, accent), 1.2f))
            {
                g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
        }

        void DrawDesktopArt(Graphics g, Color accent)
        {
            RectangleF frame = new RectangleF(452, 50, 264, 224);
            DrawArtFrame(g, frame, accent, 14f);
            using (SolidBrush d1 = new SolidBrush(Color.FromArgb(190, accent)))
            using (SolidBrush d2 = new SolidBrush(ArtDot))
            {
                g.FillEllipse(d1, 466, 64, 6, 6);
                g.FillEllipse(d2, 478, 64, 6, 6);
                g.FillEllipse(d2, 490, 64, 6, 6);
            }
            float gx = 466, gy = 84;
            for (int r = 0; r < 2; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    RectangleF tile = new RectangleF(gx + c * 106, gy + r * 84, 96, 74);
                    bool hi = (r == 0 && c == 1);
                    using (GraphicsPath tp = RoundRectF(tile, 10f))
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(hi ? 58 : 22, accent)))
                    using (Pen pen = new Pen(Color.FromArgb(hi ? 166 : 64, accent), 1f))
                    {
                        g.FillPath(fill, tp);
                        g.DrawPath(pen, tp);
                    }
                    using (SolidBrush ib = new SolidBrush(Color.FromArgb(hi ? 236 : 172, accent)))
                    {
                        g.FillRectangle(ib, tile.X + 10, tile.Y + 10, 18, 18);
                        g.FillRectangle(ib, tile.X + 34, tile.Y + 13, 48, 4);
                        g.FillRectangle(ib, tile.X + 34, tile.Y + 22, 32, 4);
                        g.FillRectangle(ib, tile.X + 10, tile.Y + 46, 40, 4);
                    }
                    if (hi)
                    {
                        using (SolidBrush dot = new SolidBrush(accent))
                            g.FillEllipse(dot, tile.Right - 22, tile.Y + 11, 7, 7);
                        using (SolidBrush sb = new SolidBrush(accent))
                            g.DrawString("★", fStar, sb, tile.Right - 30, tile.Y + 40);
                    }
                }
            }
            using (Pen cursor = new Pen(Color.FromArgb(235, accent), 1.8f))
            {
                PointF[] arrow = new PointF[] {
                    new PointF(596, 214), new PointF(596, 244), new PointF(603, 237),
                    new PointF(608, 248), new PointF(613, 246), new PointF(608, 235), new PointF(618, 234)
                };
                g.DrawPolygon(cursor, arrow);
                using (SolidBrush af = new SolidBrush(Color.FromArgb(210, accent)))
                    g.FillPolygon(af, arrow);
            }
            DrawMiniTag(g, 478, 286, "拖拽归位 · 颜色标记与星标", accent);
        }

        void DrawChuanShuArt(Graphics g, Color accent)
        {
            RectangleF b1 = new RectangleF(456, 56, 168, 58);
            DrawBubble(g, b1, ArtFill, Color.FromArgb(dark ? 60 : 80, accent), accent, false);
            RectangleF b2 = new RectangleF(548, 130, 160, 58);
            DrawBubble(g, b2, Color.FromArgb(56, accent), Color.FromArgb(150, accent), accent, true);

            using (SolidBrush fill = new SolidBrush(accent))
                g.FillEllipse(fill, 566, 104, 34, 34);
            using (Pen p = new Pen(OnAccent, 2f))
            {
                g.DrawLine(p, 574, 116, 590, 116);
                g.DrawLine(p, 590, 116, 585, 111);
                g.DrawLine(p, 585, 116, 590, 121);
                g.DrawLine(p, 592, 127, 576, 127);
                g.DrawLine(p, 576, 127, 581, 122);
                g.DrawLine(p, 576, 127, 581, 132);
            }

            RectangleF card = new RectangleF(462, 208, 244, 66);
            using (SolidBrush sh = new SolidBrush(ShadowColor))
            using (GraphicsPath sp = RoundRectF(new RectangleF(card.X + 2, card.Y + 5, card.Width, card.Height), 14f))
                g.FillPath(sh, sp);
            using (GraphicsPath p = RoundRectF(card, 12f))
            using (SolidBrush fill = new SolidBrush(ArtCard))
            using (Pen pen = new Pen(Color.FromArgb(dark ? 90 : 90, accent), 1f))
            {
                g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
            RectangleF ico = new RectangleF(476, 222, 30, 36);
            using (GraphicsPath p = RoundRectF(ico, 6f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(dark ? 80 : 44, accent)))
                g.FillPath(fill, p);
            using (Pen p = new Pen(Color.FromArgb(235, accent), 1.6f))
                g.DrawLines(p, new PointF[] { new PointF(485, 232), new PointF(497, 232), new PointF(497, 246) });
            using (SolidBrush line = new SolidBrush(ArtLine))
            {
                g.FillRectangle(line, 518, 222, 112, 6);
                g.FillRectangle(line, 518, 234, 66, 4);
            }
            using (GraphicsPath track = RoundRectF(new RectangleF(518, 248, 164, 6), 3f))
            using (GraphicsPath bar = RoundRectF(new RectangleF(518, 248, 118, 6), 3f))
            using (SolidBrush tb = new SolidBrush(dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(34, accent)))
            using (SolidBrush bb = new SolidBrush(accent))
            {
                g.FillPath(tb, track);
                g.FillPath(bb, bar);
            }
            DrawMiniTag(g, 474, 288, "局域网直传 · 离线自动补发", accent);
        }

        void DrawBubble(Graphics g, RectangleF r, Color fillColor, Color borderColor, Color accent, bool right)
        {
            using (GraphicsPath p = RoundRectF(r, 14f))
            using (SolidBrush fill = new SolidBrush(fillColor))
            using (Pen pen = new Pen(borderColor, 1f))
            {
                g.FillPath(fill, p);
                g.DrawPath(pen, p);
            }
            using (SolidBrush line = new SolidBrush(Color.FromArgb(right ? 225 : 150, accent)))
            {
                float lx = r.X + 16;
                g.FillRectangle(line, lx, r.Y + 16, r.Width - 52, 5);
                g.FillRectangle(line, lx, r.Y + 28, r.Width - 88, 5);
            }
            using (SolidBrush av = new SolidBrush(Color.FromArgb(120, accent)))
                g.FillEllipse(av, right ? r.X - 26 : r.Right + 10, r.Y + 16, 18, 18);
        }

        void DrawCiArt(Graphics g, Color accent, Color accent2)
        {
            float cx = 590f, cy = 144f, rad = 62f;
            RectangleF ring = new RectangleF(cx - rad, cy - rad, rad * 2, rad * 2);
            using (Pen track = new Pen(Color.FromArgb(dark ? 36 : 34, accent), 11f))
                g.DrawEllipse(track, ring);
            using (Pen prog = new Pen(accent, 11f))
            {
                prog.StartCap = LineCap.Round;
                prog.EndCap = LineCap.Round;
                g.DrawArc(prog, ring, -90f, 248f);
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(TextColor))
                    g.DrawString("68%", fPct, tb, new RectangleF(cx - 60, cy - 28, 120, 34), sf);
                using (SolidBrush sb = new SolidBrush(Sub))
                    g.DrawString("下载中", fSmall, sb, new RectangleF(cx - 60, cy + 6, 120, 20), sf);
            }
            // 磁铁（U 形）
            float mx = 480f, my = 252f;
            using (Pen mag = new Pen(accent, 12f))
            {
                mag.StartCap = LineCap.Round;
                mag.EndCap = LineCap.Round;
                g.DrawArc(mag, mx - 26, my - 26, 52, 52, 0f, 180f);
                g.DrawLine(mag, mx - 26, my, mx - 26, my - 22);
                g.DrawLine(mag, mx + 26, my, mx + 26, my - 22);
            }
            DrawMiniTag(g, 512, 282, "高速下载 · 连接已优化", accent);
            // 右上闪电
            using (Pen bolt = new Pen(Color.FromArgb(230, accent2), 2.2f))
            {
                bolt.LineJoin = LineJoin.Round;
                g.DrawLines(bolt, new PointF[] { new PointF(680, 58), new PointF(668, 86), new PointF(682, 86), new PointF(670, 112) });
            }
        }

        void DrawBaoHeArt(Graphics g, Color accent)
        {
            RectangleF frame = new RectangleF(452, 50, 264, 228);
            DrawArtFrame(g, frame, accent, 14f);
            using (SolidBrush d1 = new SolidBrush(Color.FromArgb(190, accent)))
            using (SolidBrush d2 = new SolidBrush(ArtDot))
            {
                g.FillEllipse(d1, 466, 64, 6, 6);
                g.FillEllipse(d2, 478, 64, 6, 6);
                g.FillEllipse(d2, 490, 64, 6, 6);
            }
            for (int i = 0; i < 6; i++)
            {
                int r = i / 3, c = i % 3;
                RectangleF tile = new RectangleF(466 + c * 78, 84 + r * 86, 68, 76);
                using (GraphicsPath tp = RoundRectF(tile, 10f))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(24, accent)))
                using (Pen pen = new Pen(Color.FromArgb(70, accent), 1f))
                {
                    g.FillPath(fill, tp);
                    g.DrawPath(pen, tp);
                }
                DrawToolGlyph(g, i, tile, accent);
            }
            DrawMiniTag(g, 478, 288, "二维码 · 便签 · 书签 · 离线工具", accent);
        }

        void DrawToolGlyph(Graphics g, int i, RectangleF tile, Color accent)
        {
            float cx = tile.X + 34f, cy = tile.Y + 32f;
            using (Pen p = new Pen(Color.FromArgb(225, accent), 1.7f))
            {
                p.LineJoin = LineJoin.Round;
                if (i == 0)
                {
                    g.DrawRectangle(p, cx - 11, cy - 11, 9, 9);
                    g.DrawRectangle(p, cx + 2, cy - 11, 9, 9);
                    g.DrawRectangle(p, cx - 11, cy + 2, 9, 9);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(200, accent)))
                    {
                        g.FillRectangle(b, cx + 3, cy + 3, 4, 4);
                        g.FillRectangle(b, cx + 8, cy + 8, 3, 3);
                    }
                }
                else if (i == 1)
                {
                    g.DrawLine(p, cx - 12, cy - 8, cx + 12, cy - 8);
                    g.DrawLine(p, cx - 12, cy, cx + 5, cy);
                    g.DrawLine(p, cx - 12, cy + 8, cx + 9, cy + 8);
                }
                else if (i == 2)
                {
                    g.DrawEllipse(p, cx - 13, cy - 6, 15, 12);
                    g.DrawEllipse(p, cx - 2, cy - 6, 15, 12);
                }
                else if (i == 3)
                {
                    g.DrawEllipse(p, cx - 11, cy - 11, 16, 16);
                    g.DrawLine(p, cx + 4, cy + 4, cx + 12, cy + 12);
                }
                else if (i == 4)
                {
                    g.DrawLines(p, new PointF[] { new PointF(cx - 3, cy - 9), new PointF(cx - 12, cy), new PointF(cx - 3, cy + 9) });
                    g.DrawLines(p, new PointF[] { new PointF(cx + 3, cy - 9), new PointF(cx + 12, cy), new PointF(cx + 3, cy + 9) });
                }
                else
                {
                    g.DrawRectangle(p, cx - 13, cy - 5, 26, 18);
                    g.DrawArc(p, cx - 7, cy - 14, 14, 18, 180f, 180f);
                    g.DrawLine(p, cx - 13, cy + 2, cx + 13, cy + 2);
                }
            }
            using (SolidBrush bar = new SolidBrush(Color.FromArgb(120, accent)))
                g.FillRectangle(bar, tile.X + 16, tile.Y + 56, 36, 4);
        }

        static GraphicsPath RoundRect(Rectangle r, int rad)
        {
            int d = rad * 2;
            GraphicsPath p = new GraphicsPath();
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static GraphicsPath RoundRectF(RectangleF r, float rad)
        {
            float d = rad * 2f;
            GraphicsPath p = new GraphicsPath();
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180f, 90f);
            p.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }
    }

    static class Program
    {
        static string ArgValue(string[] args, string prefix)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    string v = args[i].Substring(prefix.Length).Trim().Trim('"');
                    if (v.Length > 0) return v;
                }
            }
            return "";
        }

        [STAThread]
        static void Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                bool silent = Array.IndexOf(args, "/S") >= 0;
                bool update = Array.IndexOf(args, "/UPDATE") >= 0;
                if (update)
                {
                    // 自动更新：不显示安装向导，原地静默覆盖程序目录，只弹出更新结果
                    string dir = ArgValue(args, "/DIR=");
                    if (dir.Length == 0) dir = Inst.InstalledDir();
                    bool autostart = Inst.InstalledAutoStart();
                    bool desktop = Inst.InstalledDesktopShortcut();
                    bool quiet = Array.IndexOf(args, "/QUIET") >= 0;
                    bool noLaunch = Array.IndexOf(args, "/NOLAUNCH") >= 0;
                    string msg;
                    string r = Inst.Install(dir, autostart, desktop, out msg, null, true);
                    try
                    {
                        File.AppendAllText(Inst.LogPath, DateTime.Now + " update " + r + " " + msg + " -> " + dir + "\r\n", Encoding.UTF8);
                    }
                    catch { }
                    string mainPath = Path.Combine(dir, Inst.MainExe);
                    bool launched = false;
                    if (!noLaunch)
                    {
                        try
                        {
                            if (!string.IsNullOrEmpty(mainPath) && File.Exists(mainPath))
                            {
                                ProcessStartInfo psi = new ProcessStartInfo(mainPath);
                                psi.WorkingDirectory = dir;
                                Process.Start(psi);
                                launched = true;
                            }
                        }
                        catch { }
                    }
                    if (!quiet)
                    {
                        if (r == "ok")
                        {
                            string body = "格格坞已更新到 v" + Inst.Ver + "。" + (launched ? "\n\n新版已自动启动。" : "");
                            MessageBox.Show(body, "格格坞 更新完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            MessageBox.Show("更新失败：" + (string.IsNullOrEmpty(msg) ? "未知错误" : msg), "格格坞 更新失败",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }
                    Environment.ExitCode = r == "ok" ? 0 : 1;
                    return;
                }
                if (silent)
                {
                    string dir = Inst.DefaultDir;
                    string msg;
                    string r = Inst.Install(dir, true, false, out msg);
                    File.AppendAllText(Inst.LogPath, DateTime.Now + " silent install " + r + " " + msg + " -> " + dir + "\r\n", Encoding.UTF8);
                    return;
                }
                Application.Run(new SetupForm());
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(Inst.LogPath, DateTime.Now + " setup crash: " + ex + "\r\n", Encoding.UTF8); } catch { }
                MessageBox.Show(ex.ToString(), Inst.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
