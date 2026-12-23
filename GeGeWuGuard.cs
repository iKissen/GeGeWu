using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// 格格坞桌面守护：随主进程启动，隐藏运行；主进程正常退出、崩溃或被强杀后，
// 静默把方格里的程序/文件夹/文档移回桌面，并取消桌面文件夹和文件的隐藏属性。不弹任何提示。
static class GeGeWuGuard
{
    const string GuardMutexName = "GeGeWu_DesktopGuard";
    static readonly string[] SpecialDirs = new string[] { "chuanshu", "music", "notes.migrated", "wallpapers" };

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);

    [STAThread]
    static int Main(string[] args)
    {
        int pid = 0;
        if (args.Length < 1 || !int.TryParse(args[0], out pid) || pid <= 0) return 0;

        Process parent = null;
        try { parent = Process.GetProcessById(pid); } catch { parent = null; }

        Mutex guard = null;
        bool held = false;
        try
        {
            try { guard = new Mutex(true, GuardMutexName, out held); } catch { guard = null; }
            if (guard != null && !held)
            {
                // 上一轮守护若刚开始收尾，等它结束再接管
                try { held = guard.WaitOne(8000); } catch { }
            }

            if (parent != null)
            {
                try { parent.WaitForExit(); } catch { }
                try { parent.Dispose(); } catch { }
            }

            try { Thread.Sleep(250); } catch { }   // 给正常退出流程里的释放留出收尾时间
            Recover();
        }
        catch { }
        finally
        {
            if (guard != null)
            {
                try { if (held) guard.ReleaseMutex(); } catch { }
                try { guard.Close(); } catch { }
            }
        }
        return 0;
    }

    static void Recover()
    {
        try
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string data = Path.Combine(Path.Combine(local, "GeGeWu"), "data");
            // 程序默认安装到 D 盘后，数据目录仍固定在用户目录；若该 data 不存在则回退到程序目录下的 data
            if (!Directory.Exists(data))
            {
                try
                {
                    string exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                    if (!string.IsNullOrEmpty(exeDir))
                    {
                        string alt = Path.Combine(exeDir, "data");
                        if (Directory.Exists(alt)) data = alt;
                    }
                }
                catch { }
            }
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!Directory.Exists(desktop)) return;

            RestoreHiddenItems(data);
            ReleaseGridDirs(data, desktop);
            try { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); } catch { }
        }
        catch { }
    }

    static void RestoreHiddenItems(string data)
    {
        try
        {
            string hf = Path.Combine(data, "hidden_folders.txt");
            if (!File.Exists(hf)) return;
            foreach (string raw in File.ReadAllLines(hf, Encoding.UTF8))
            {
                string p = (raw ?? "").Trim();
                if (p.Length == 0) continue;
                try
                {
                    if (!Directory.Exists(p) && !File.Exists(p)) continue;
                    FileAttributes a = File.GetAttributes(p);
                    if ((a & FileAttributes.Hidden) != 0) File.SetAttributes(p, a & ~FileAttributes.Hidden);
                }
                catch { }
            }
            try { File.Delete(hf); } catch { }
        }
        catch { }
    }

    static string FolderName(string name)
    {
        string s = (name ?? "").Trim();
        char[] bad = Path.GetInvalidFileNameChars();
        for (int i = 0; i < bad.Length; i++) s = s.Replace(bad[i], '_');
        if (s.Length == 0) s = "方格";
        return s;
    }

    static void LoadManifest(string data, List<string> dirs, List<string> bgImgs)
    {
        try
        {
            string ini = Path.Combine(data, "grids.ini");
            if (!File.Exists(ini)) return;
            foreach (string raw in File.ReadAllLines(ini, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] p = line.Split('|');
                if (p.Length < 5) continue;
                string dn = FolderName(p[0]);
                if (!dirs.Contains(dn)) dirs.Add(dn);
                if (p.Length > 9 && !string.IsNullOrEmpty(p[9])) bgImgs.Add(p[9].Trim());
            }
        }
        catch { }
    }

    static void ReleaseGridDirs(string data, string desktop)
    {
        if (!Directory.Exists(data)) return;
        List<string> dirs = new List<string>(), bgImgs = new List<string>();
        LoadManifest(data, dirs, bgImgs);
        bool hasManifest = dirs.Count > 0;
        if (!hasManifest)
        {
            try
            {
                foreach (string d in Directory.GetDirectories(data))
                {
                    string dn = Path.GetFileName(d);
                    if (Array.IndexOf(SpecialDirs, dn.ToLowerInvariant()) >= 0) continue;
                    dirs.Add(dn);
                }
            }
            catch { }
        }

        foreach (string dn in dirs)
        {
            string dir = Path.Combine(data, dn);
            if (!Directory.Exists(dir)) continue;
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    string nm = Path.GetFileName(f);
                    if (nm.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if (nm.Equals("order.txt", StringComparison.OrdinalIgnoreCase)) continue;
                    if (bgImgs.Contains(nm)) continue;
                    MoveFile(f, desktop, nm);
                }
                foreach (string d in Directory.GetDirectories(dir))
                {
                    string nm = Path.GetFileName(d);
                    try
                    {
                        FileAttributes a = File.GetAttributes(d);
                        if ((a & FileAttributes.Hidden) != 0) File.SetAttributes(d, a & ~FileAttributes.Hidden);
                    }
                    catch { }
                    MoveDir(d, desktop, nm);
                }
            }
            catch { }
        }
    }

    static string UniquePath(string desktop, string name, bool isDir)
    {
        string dst = Path.Combine(desktop, name);
        if (!File.Exists(dst) && !Directory.Exists(dst)) return dst;
        string ext = isDir ? "" : Path.GetExtension(name);
        string stem = isDir ? name : Path.GetFileNameWithoutExtension(name);
        for (int i = 1; i < 999; i++)
        {
            dst = Path.Combine(desktop, stem + " (" + i + ")" + ext);
            if (!File.Exists(dst) && !Directory.Exists(dst)) return dst;
        }
        return Path.Combine(desktop, name);
    }

    static void MoveFile(string src, string desktop, string name)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                string dst = UniquePath(desktop, name, false);
                File.Move(src, dst);
                return;
            }
            catch { try { Thread.Sleep(80); } catch { } }
        }
    }

    static void MoveDir(string src, string desktop, string name)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                string dst = UniquePath(desktop, name, true);
                Directory.Move(src, dst);
                return;
            }
            catch { try { Thread.Sleep(80); } catch { } }
        }
    }
}