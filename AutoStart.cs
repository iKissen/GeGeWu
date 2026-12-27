// 开机自启：优先用 Windows 计划任务在用户登录时无延迟启动，受限环境回退到 HKCU Run。
// 兼容 .NET 2.0 / C# 2 语法，供主程序、安装程序、卸载程序共用。
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

static class GeGeWuStartup
{
    public const string RunName = "GeGeWuAutoStart";
    public const string TaskName = "GeGeWuAutoStart";
    const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsRunKeyEnabled()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
            {
                if (k == null) return false;
                object v = k.GetValue(RunName);
                return v != null && v.ToString().Trim().Length > 0;
            }
        }
        catch { return false; }
    }

    public static bool IsEnabled()
    {
        if (IsRunKeyEnabled()) return true;
        return RunSchTasks("/Query /TN \"" + TaskName + "\"", 4000) == 0;
    }

    public static bool SetEnabled(bool on, string exePath)
    {
        if (on)
        {
            bool taskOk = false;
            try { taskOk = CreateTask(exePath); } catch { taskOk = false; }
            if (taskOk)
            {
                // 计划任务已接管，清掉旧的 Run 项，避免登录时启动两次
                DeleteRunKey();
                return true;
            }
            return SetRunKey(exePath);
        }
        DeleteTask();
        DeleteRunKey();
        return true;
    }

    static bool CreateTask(string exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return false;
        string sid = "";
        try
        {
            WindowsIdentity wi = WindowsIdentity.GetCurrent();
            if (wi != null && wi.User != null) sid = wi.User.Value;
        }
        catch { }
        if (sid.Length == 0)
            sid = Environment.UserDomainName + "\\" + Environment.UserName;
        sid = XmlEsc(sid);

        StringBuilder sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n");
        sb.Append("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n");
        sb.Append("  <RegistrationInfo><Description>GeGeWu autostart at user logon</Description></RegistrationInfo>\r\n");
        sb.Append("  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>").Append(sid).Append("</UserId><StartBoundary>2020-01-01T00:00:00</StartBoundary></LogonTrigger></Triggers>\r\n");
        sb.Append("  <Principals><Principal id=\"Author\"><UserId>").Append(sid).Append("</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\r\n");
        sb.Append("  <Settings>\r\n");
        sb.Append("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n");
        sb.Append("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n");
        sb.Append("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n");
        sb.Append("    <AllowHardTerminate>true</AllowHardTerminate>\r\n");
        sb.Append("    <StartWhenAvailable>true</StartWhenAvailable>\r\n");
        sb.Append("    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n");
        sb.Append("    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>\r\n");
        sb.Append("    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n");
        sb.Append("    <Enabled>true</Enabled>\r\n");
        sb.Append("    <Hidden>false</Hidden>\r\n");
        sb.Append("    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n");
        sb.Append("    <WakeToRun>false</WakeToRun>\r\n");
        sb.Append("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n");
        sb.Append("    <Priority>4</Priority>\r\n");
        sb.Append("  </Settings>\r\n");
        sb.Append("  <Actions Context=\"Author\"><Exec><Command>").Append(XmlEsc(exePath)).Append("</Command></Exec></Actions>\r\n");
        sb.Append("</Task>\r\n");

        string tmp = Path.Combine(Path.GetTempPath(), "GeGeWuAutoStart_" + Process.GetCurrentProcess().Id + ".xml");
        try
        {
            File.WriteAllText(tmp, sb.ToString(), Encoding.Unicode);
            int code = RunSchTasks("/Create /F /TN \"" + TaskName + "\" /XML \"" + tmp + "\"", 8000);
            return code == 0;
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    static bool DeleteTask()
    {
        int code = RunSchTasks("/Delete /TN \"" + TaskName + "\" /F", 6000);
        return code == 0;
    }

    static bool SetRunKey(string exePath)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (k == null) return false;
                k.SetValue(RunName, "\"" + exePath + "\"");
                return true;
            }
        }
        catch { return false; }
    }

    static void DeleteRunKey()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                if (k != null) k.DeleteValue(RunName, false);
        }
        catch { }
    }

    static string XmlEsc(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
            .Replace("\"", "&quot;").Replace("'", "&apos;");
    }

    static int RunSchTasks(string args, int timeoutMs)
    {
        try
        {
            string exe = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return -1;
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    return -1;
                }
                return p.ExitCode;
            }
        }
        catch { return -1; }
    }
}