// 格格坞 2.0 —— 卸载程序
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GeGeWuUninstall
{
    static class Un
    {
        public const string RunName = "GeGeWuAutoStart";
        public const string UninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GeGeWu";

        [System.Runtime.InteropServices.DllImport("shell32.dll")]
        static extern void SHChangeNotify(int e, int f, IntPtr i1, IntPtr i2);

        static string FolderName(string name)
        {
            string s = name.Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            if (s.Length == 0) s = "方格";
            return s;
        }

        // 从 grids.ini 解析方格目录名与背景图文件名；返回 null 表示清单缺失（按目录名白名单兜底）
        static void LoadGridManifest(string ini, out HashSet<string> dirs, out HashSet<string> bgImgs)
        {
            dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bgImgs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(ini)) return;
            foreach (string raw in File.ReadAllLines(ini, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] p = line.Split('|');
                if (p.Length < 5) continue;
                dirs.Add(FolderName(p[0]));
                if (p.Length > 9 && !string.IsNullOrEmpty(p[9])) bgImgs.Add(p[9].Trim());
            }
        }

        static string UniquePath(string desktop, string name, bool isDir)
        {
            string candidate = Path.Combine(desktop, name);
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
            string ext = isDir ? "" : Path.GetExtension(name);
            string stem = isDir ? name : Path.GetFileNameWithoutExtension(name);
            for (int i = 2; i < 999; i++)
            {
                string c = Path.Combine(desktop, stem + " (" + i + ")" + ext);
                if (!File.Exists(c) && !Directory.Exists(c)) return c;
            }
            return candidate;
        }

        // 本应用自身的快捷方式：指向正在卸载的程序，释放回桌面只会留下死图标，一律不还原
        static bool IsAppShortcut(string nm)
        {
            return nm.Equals("格格坞.lnk", StringComparison.OrdinalIgnoreCase)
                || nm.Equals("格格坞 桌面整理.lnk", StringComparison.OrdinalIgnoreCase);
        }

        // 两个文件是否逐字节相同（用于避免把同名同内容的副本还原成「(2)」）
        static bool SameFile(string a, string b)
        {
            try
            {
                FileInfo fa = new FileInfo(a), fb = new FileInfo(b);
                if (fa.Length != fb.Length) return false;
                byte[] ba = File.ReadAllBytes(a), bb = File.ReadAllBytes(b);
                for (int i = 0; i < ba.Length; i++) if (ba[i] != bb[i]) return false;
                return true;
            }
            catch { return false; }
        }

        static readonly string[] SpecialDirs = new string[] { "wallpapers" };

        // 主进程被强杀/异常退出后，数据目录里可能仍残留方格内图标/文件夹；卸载前统一释放回桌面
        public static void ReleaseGridFiles()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string[] roots = new string[] {
                    Path.Combine(Path.Combine(local, "GeGeWu"), "data")
                };
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                foreach (string root in roots)
                {
                    if (!Directory.Exists(root)) continue;
                    HashSet<string> dirs, bgImgs;
                    LoadGridManifest(Path.Combine(root, "grids.ini"), out dirs, out bgImgs);
                    bool hasManifest = dirs.Count > 0;
                    foreach (string gridDir in Directory.GetDirectories(root))
                    {
                        string dn = Path.GetFileName(gridDir);
                        if (hasManifest) { if (!dirs.Contains(dn)) continue; }
                        else if (Array.IndexOf(SpecialDirs, dn.ToLowerInvariant()) >= 0) continue;

                        foreach (string f in Directory.GetFiles(gridDir))
                        {
                            string nm = Path.GetFileName(f);
                            if (nm.Equals("order.txt", StringComparison.OrdinalIgnoreCase)) continue;
                            if (nm.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                            if (bgImgs.Contains(nm)) continue;
                            if (IsAppShortcut(nm)) continue;
                            string dup = Path.Combine(desktop, nm);
                            if (File.Exists(dup) && SameFile(f, dup)) { try { File.Delete(f); } catch { } continue; }
                            try { File.Move(f, UniquePath(desktop, nm, false)); } catch { }
                        }
                        foreach (string d in Directory.GetDirectories(gridDir))
                        {
                            try { Directory.Move(d, UniquePath(desktop, Path.GetFileName(d), true)); } catch { }
                        }
                    }
                }
                SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        // 卸载前把被收进文档标签的桌面文件和文件夹取消隐藏，恢复到桌面
        public static void RestoreFolders()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string root = Path.Combine(Path.Combine(local, "GeGeWu"), "data");
                string hf = Path.Combine(root, "hidden_folders.txt");
                if (!File.Exists(hf)) return;
                foreach (string raw in File.ReadAllLines(hf, Encoding.UTF8))
                {
                    string p = (raw ?? "").Trim();
                    if (p.Length == 0) continue;
                    try
                    {
                        if (Directory.Exists(p) || File.Exists(p))
                        {
                            FileAttributes a = File.GetAttributes(p);
                            if ((a & FileAttributes.Hidden) != 0) File.SetAttributes(p, a & ~FileAttributes.Hidden);
                        }
                    }
                    catch { }
                }
                File.Delete(hf);
                SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        public static string AppDir
        {
            get { return Path.GetDirectoryName(Application.ExecutablePath); }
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

        public static void KillApp()
        {
            foreach (string n in new string[] { "GeGeWu", "格格坞", "TestGrid", "GeGeWuGuard" })
            {
                foreach (Process p in Process.GetProcessesByName(n))
                {
                    try { p.Kill(); p.WaitForExit(3000); } catch { }
                }
            }
        }

        public static void Run(bool keepData)
        {
            RestoreFolders();
            KillApp();
            // 先移除本应用自身的桌面/开始菜单快捷方式，避免与方格释放出来的同名文件叠成「(2)」残留
            try { if (File.Exists(StartMenuLnk)) File.Delete(StartMenuLnk); } catch { }
            try { if (File.Exists(DesktopLnk)) File.Delete(DesktopLnk); } catch { }
            ReleaseGridFiles();

            try { GeGeWuStartup.SetEnabled(false, ""); } catch { }
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    if (k != null) k.DeleteValue(RunName, false);
            }
            catch { }

            try { Registry.CurrentUser.DeleteSubKeyTree(UninstKey); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Directory\Background\shell\GeGeWuNewGrid"); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\*\shell\GeGeWuSendCs"); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Directory\shell\GeGeWuSendCs"); } catch { }
            try { if (File.Exists(Path.Combine(Path.GetTempPath(), "gegewu_cssend.queue"))) File.Delete(Path.Combine(Path.GetTempPath(), "gegewu_cssend.queue")); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\.ggwgrid"); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\GeGeWuGridFile"); } catch { }

            string dir = AppDir;
            string localData = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeGeWu"), "data");
            string keep = Directory.Exists(localData) ? localData : Path.Combine(dir, "data");

            CleanupFiles(keepData, dir, Application.ExecutablePath);
        }

        // 延迟删除安装文件：keepData=true 保留 data 数据目录，其余安装文件清理干净；false 删除整个安装目录
        public static void CleanupFiles(bool keepData, string dir, string selfPath)
        {
            // 用独立 cmd 做延迟删除（自己删不掉自己）；先切到临时目录，避免安装目录是 cmd 当前目录时 rmdir 失败
            string tempDir = Path.GetTempPath();
            StringBuilder sb = new StringBuilder();
            sb.Append("cd /d \"").Append(tempDir).Append("\" & ");
            sb.Append("ping -n 2 127.0.0.1 >nul & ");
            sb.Append("del /f /q \"").Append(Path.Combine(dir, "格格坞.exe")).Append("\" >nul 2>nul & ");
            sb.Append("del /f /q \"").Append(Path.Combine(dir, "GeGeWuGuard.exe")).Append("\" >nul 2>nul & ");
            sb.Append("del /f /q \"").Append(Path.Combine(dir, "使用协议.txt")).Append("\" >nul 2>nul & ");
            if (!keepData)
            {
                string localData = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeGeWu"), "data");
                bool dataInside = localData.TrimEnd('\\').StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
                sb.Append("rmdir /s /q \"").Append(dir).Append("\" >nul 2>nul & ");
                if (!dataInside) sb.Append("rmdir /s /q \"").Append(localData).Append("\" >nul 2>nul & ");
            }
            else
            {
                // 保留 data 数据目录，其余安装文件（配置 / 图标 / 扩展 / 自身）清理干净
                sb.Append("del /f /q \"").Append(Path.Combine(dir, "格格坞.exe.config")).Append("\" >nul 2>nul & ");
                sb.Append("del /f /q \"").Append(Path.Combine(dir, "Uninstall.exe.config")).Append("\" >nul 2>nul & ");
                sb.Append("del /f /q \"").Append(Path.Combine(dir, "app.ico")).Append("\" >nul 2>nul & ");
                sb.Append("rmdir /s /q \"").Append(Path.Combine(dir, "browser-extension")).Append("\" >nul 2>nul & ");
                sb.Append("del /f /q \"").Append(selfPath).Append("\" >nul 2>nul & ");
            }
            sb.Append("del /f /q \"").Append(selfPath).Append("\" >nul 2>nul");

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c " + sb.ToString());
                psi.WorkingDirectory = tempDir;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.CreateNoWindow = true;
                Process.Start(psi);
            }
            catch { }
        }
    }

    class UninstallForm : Form
    {
        CheckBox keep;

        public UninstallForm()
        {
            Text = "卸载 格格坞";
            ClientSize = new Size(460, 260);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Color.FromArgb(251, 247, 240);
            ForeColor = Color.FromArgb(40, 32, 18);
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                foreach (string n in asm.GetManifestResourceNames())
                {
                    if (n.EndsWith("app.ico", StringComparison.OrdinalIgnoreCase))
                    {
                        using (Stream ic = asm.GetManifestResourceStream(n)) { this.Icon = new Icon(ic); }
                        break;
                    }
                }
            }
            catch { }

            Label t = new Label();
            t.Text = "确定要卸载「格格坞」吗？";
            t.Font = new Font("Microsoft YaHei", 13f, FontStyle.Bold);
            t.ForeColor = Color.FromArgb(40, 32, 18);
            t.SetBounds(24, 22, 400, 30);
            Controls.Add(t);

            Label d = new Label();
            d.Text = "会移除：主程序、开机自启、桌面与开始菜单入口、应用列表登记。";
            d.ForeColor = Color.FromArgb(96, 84, 60);
            d.SetBounds(26, 62, 410, 20);
            Controls.Add(d);

            keep = new CheckBox();
            keep.Text = "保留用户数据与方格里的文件（推荐，之后可手动取回）";
            keep.Checked = true;
            keep.SetBounds(26, 100, 400, 24);
            Controls.Add(keep);

            Label tip = new Label();
            tip.Text = "不勾选则一并删除用户数据目录与方格里的文件，无法恢复。";
            tip.ForeColor = Color.FromArgb(140, 124, 96);
            tip.SetBounds(26, 128, 400, 20);
            Controls.Add(tip);

            Button ok = new Button();
            ok.Text = "卸载";
            ok.SetBounds(26, 190, 120, 40);
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderColor = Color.FromArgb(169, 120, 23);
            ok.BackColor = Color.FromArgb(201, 150, 43);
            ok.ForeColor = Color.White;
            ok.Click += delegate
            {
                if (MessageBox.Show("再次确认卸载？", "格格坞", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                Un.Run(keep.Checked);
                Close();
            };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(160, 190, 100, 40);
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(216, 208, 192);
            cancel.BackColor = Color.White;
            cancel.ForeColor = Color.FromArgb(96, 84, 60);
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (Array.IndexOf(args, "/S") >= 0)
            {
                Un.Run(true);
                return;
            }
            Application.Run(new UninstallForm());
        }
    }
}
