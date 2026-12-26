// 格格极磁 · 下载引擎与面板（独立模块）
// 功能思路参考开源项目 Mister Download Manager (GPL-3.0, Rust)，但本模块为 C#/WinForms 独立实现：
// 未使用其源码、图标、界面素材与文案；UI 按格格坞主题重做，下载引擎为自写的 HTTP Range 分片实现。
// 编译目标：.NET Framework 3.5 / C# 3.0，仅依赖 System.dll / System.Drawing.dll / System.Windows.Forms.dll
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace DesktopGrids
{
    public delegate void DmChangedHandler();

    // ---------------------------------------------------------------- 数据层
    static class DmCat
    {
        public static readonly string[] Keys = { "docs", "archive", "music", "video", "program", "other" };
        public static readonly string[] Names = { "文档", "压缩", "音乐", "视频", "程序", "其它" };
        public static readonly Color[] Colors = {
            Color.FromArgb(64, 158, 255), Color.FromArgb(240, 168, 60), Color.FromArgb(232, 96, 136),
            Color.FromArgb(126, 108, 240), Color.FromArgb(56, 190, 168), Color.FromArgb(140, 150, 168) };

        public static string Of(string name)
        {
            string ext = "";
            try { ext = Path.GetExtension(name).ToLowerInvariant(); } catch { }
            if (ext == "") return "other";
            if (".doc.docx.pdf.txt.rtf.xls.xlsx.ppt.pptx.csv.md.epub.chm.wps.et.dps".IndexOf(ext) >= 0) return "docs";
            if (".zip.rar.7z.tar.gz.bz2.xz.iso.apk.dmg.cab.tgz".IndexOf(ext) >= 0) return "archive";
            if (".mp3.wav.flac.aac.ogg.wma.m4a.ape".IndexOf(ext) >= 0) return "music";
            if (".mp4.mkv.avi.mov.wmv.flv.webm.m4v.ts.rmvb.mpg.mpeg".IndexOf(ext) >= 0) return "video";
            if (".exe.msi.bat.cmd.ps1.dll.jar.py.js.sh.deb.rpm.appx".IndexOf(ext) >= 0) return "program";
            return "other";
        }

        static readonly string[] LabelKeys = { "dmCatDocs", "dmCatArchive", "dmCatMusic", "dmCatVideo", "dmCatProgram", "dmCatOther" };

        public static string Name(string key)
        {
            int i = Array.IndexOf(Keys, key);
            return i < 0 ? "其它" : Names[i];
        }

        // 界面显示用的分类名（随语言切换）；目录名仍用 Name()，避免已下载文件路径变化
        public static string Label(string key)
        {
            int i = Array.IndexOf(Keys, key);
            return I18n.T(LabelKeys[i < 0 ? Keys.Length - 1 : i]);
        }

        public static Color ColorOf(string key)
        {
            int i = Array.IndexOf(Keys, key);
            return i < 0 ? Color.FromArgb(140, 150, 168) : Colors[i];
        }
    }

    // 把下载引擎底层的技术错误转成普通用户看得懂、知道下一步怎么做的提示（可重复调用，已友好的文案原样返回）
    static class DmMessages
    {
        // 实在找不到源时的兜底建议：迅雷胜在节点/云端缓存多、离线加速和多线程续传稳定
        public const string ThunderAdvice = "如果长时间没有速度，建议复制链接改用迅雷下载：迅雷在线节点多，还有云端缓存和离线加速，冷门 BT、eD2K 资源更容易找到源，多线程断点续传也更稳。";

        public static string ThunderDialogText(string fileName)
        {
            return "「" + fileName + "」暂时没连上足够的下载源，链接已复制到剪贴板。\n"
                + "可以打开迅雷，新建任务后粘贴链接下载。\n\n"
                + "为什么推荐迅雷、有哪些优势：\n"
                + "1. 节点和资源更多：迅雷有大量在线节点和云端缓存，冷门 BT 种子、eD2K 老资源更容易找到数据。\n"
                + "2. 离线下载与加速：云端离线下载可以先在服务器端把文件下好，本地再取回，弱网或做种者少时成功率更高。\n"
                + "3. 下载更稳定：支持多线程、断点续传和自动重试，长时间下载大文件不容易中断。\n"
                + "4. 协议支持全：BT 磁力、eD2K、HTTP/FTP 链接都可以直接粘贴下载。\n\n"
                + "如果迅雷也长时间没有速度，通常说明这个资源本身已经无源或无人做种，建议更换资源或换个时间再试。";
        }

        static string CleanTech(string raw)
        {
            raw = (raw ?? "").Trim();
            if (raw.StartsWith("错误:") || raw.StartsWith("错误：")) raw = raw.Substring(3).Trim();
            return raw;
        }

        static bool LooksFriendly(string s)
        {
            return s.Contains("点「继续」") || s.Contains("建议") || s.Contains("请检查") || s.Contains("请稍后")
                || s.Contains("请更换") || s.Contains("请处理") || s.Contains("请重新");
        }

        public static string FriendlyBt(string raw, bool hasProgress)
        {
            string s = CleanTech(raw);
            if (s.Length == 0)
                return hasProgress ? "BT 下载已暂停，已保存已下载部分；稍后点「继续」可接着下。"
                    : "BT 下载未能完成，可能是网络或节点问题；请稍后点「继续」重试。";
            if (LooksFriendly(s)) return s;
            if (s.Contains("未找到可用 Peer") || s.Contains("无可用 Peer"))
                return (hasProgress ? "暂时没连上可用节点（Peer），已保存已下载部分；稍后点「继续」可接着下，或切换网络后再试。"
                    : "暂时没连上可用节点（Peer），可能是资源较冷门或当前网络受限；请稍后点「继续」重试，或切换网络后再试。") + " " + ThunderAdvice;
            if (s.Contains("无法获取种子元数据"))
                return "暂时没获取到种子信息，可能当前没有可用节点；请检查网络后稍等，再点「继续」重试。" + " " + ThunderAdvice;
            if (s.Contains("种子元数据无效"))
                return "种子文件信息损坏或不完整，无法解析；请更换种子文件或磁力链接。";
            if (s.Contains("未完成"))
                return "BT 下载中断，已保存已下载部分；点「继续」可接着下。" + " " + ThunderAdvice;
            return "BT 下载未完成：" + s + "；请点「继续」重试，若仍失败请检查网络或更换种子。" + " " + ThunderAdvice;
        }

        public static string FriendlyEd2k(string raw, bool hasProgress)
        {
            string s = CleanTech(raw);
            if (s.Length == 0)
                return hasProgress ? "eD2K 下载已暂停，已保存已下载部分；稍后点「继续」可接着下。"
                    : "eD2K 下载未能完成，可能是网络或源的问题；请稍后点「继续」重试。";
            if (LooksFriendly(s)) return s;
            if (s.Contains("ed2k 链接无效"))
                return "eD2K 链接格式不正确，请检查链接是否复制完整。";
            if (s.Contains("无法创建临时文件"))
                return "无法创建下载临时文件，请检查下载目录的写入权限和磁盘剩余空间。";
            if (s.Contains("缺少分片校验数据"))
                return "eD2K 链接缺少校验信息，无法校验文件内容；请重新复制完整链接后再添加。";
            if (s.Contains("MD4 校验失败"))
                return "文件完整性校验未通过（数据可能损坏）；建议删除该任务后重新添加链接下载。";
            if (s.Contains("完成文件失败"))
            {
                string detail = s.Substring(s.IndexOf("完成文件失败") + "完成文件失败".Length).Trim(' ', ':', '：');
                return "文件已下载完但保存失败（可能被其他程序占用或没有写入权限）"
                    + (detail.Length > 0 ? "：" + detail : "") + "；请处理后点「继续」重试保存。";
            }
            if (s.Contains("未找到可用源") || s.Contains("正在搜索 ed2k 源") || s.Contains("下载中") || s.Contains("已暂停"))
                return (hasProgress ? "暂时没找到可用 eD2K 源（做种者），已保存已下载部分；稍后点「继续」可继续搜索源。"
                    : "暂时没找到可用 eD2K 源（做种者）；冷门资源需要有人在线做种，请稍后点「继续」再试。") + " " + ThunderAdvice;
            return "eD2K 下载未完成：" + s + "；请检查网络后点「继续」重试。" + " " + ThunderAdvice;
        }

        public static string Friendly(string kind, string raw, bool hasProgress)
        {
            if (kind == "bt") return FriendlyBt(raw, hasProgress);
            if (kind == "ed2k") return FriendlyEd2k(raw, hasProgress);
            return raw ?? "";
        }
    }

    class DmTask
    {
        public string Id = "";
        public string Url = "";
        public string FileName = "";
        public string Category = "other";
        public string Desc = "";
        public string Added = "";
        public string Finished = "";
        public string Status = "queued";     // queued / running / paused / done / error
        public string Message = "";
        public long Size = 0;
        public long Done = 0;
        public int Connections = 16;
        public string Parts = "";            // HTTP：各分片已完成字节数；eD2K：分片号:MD4,...（逗号分隔），用于断点续传
        public bool AutoPaused = false;      // 由计划任务自动暂停
        public string Kind = "http";         // http / bt（磁力、种子）/ hls / ed2k
        public string BtPieces = "";         // BT 已完成 piece 索引（逗号分隔）
        public string Referer = "";          // 浏览器接管时透传的 Referer
        public string UserAgent = "";        // 浏览器接管时透传的 User-Agent
        public string CookieHeader = "";     // 浏览器接管时透传的 Cookie（需登录/鉴权的下载）
        public string SelectedFiles = "";    // BT 种子内只下载这些文件（相对路径，| 分隔；空=全部）

        // 计时字段：ElapsedMs 为累计有效下载时长（暂停/退出期间不计），TimedBase 为启用计时前已完成的字节数；
        // 老版本数据库没有 elapsedMs 字段，载入时把已有 Done 记为 TimedBase，避免把历史字节算进本次平均速率。
        public long ElapsedMs = 0;
        public long TimedBase = 0;
        public bool HasElapsedField = false;
        // 运行时字段，不持久化
        public double Speed = 0;            // 字节 / 秒
        public long SpeedBase = 0;
        bool timingOn = false;
        long timingSince = 0;

        public void BeginTiming()
        {
            lock (this)
            {
                if (timingOn) return;
                timingOn = true;
                timingSince = DateTime.UtcNow.Ticks;
            }
        }

        // 把已运行片段结算进 ElapsedMs，同时保持计时继续；定期持久化前调用，异常退出最多丢 1 秒
        public void SyncTiming()
        {
            lock (this)
            {
                if (!timingOn) return;
                long now = DateTime.UtcNow.Ticks;
                long ms = (now - timingSince) / TimeSpan.TicksPerMillisecond;
                if (ms > 0)
                {
                    ElapsedMs += ms;
                    timingSince += ms * TimeSpan.TicksPerMillisecond;
                }
            }
        }

        public void EndTiming()
        {
            lock (this)
            {
                if (!timingOn) return;
                long now = DateTime.UtcNow.Ticks;
                long ms = (now - timingSince) / TimeSpan.TicksPerMillisecond;
                if (ms > 0) ElapsedMs += ms;
                timingOn = false;
                timingSince = 0;
            }
        }

        public long TotalElapsedMs()
        {
            lock (this)
            {
                long ms = ElapsedMs;
                if (timingOn)
                {
                    long now = DateTime.UtcNow.Ticks;
                    ms += Math.Max(0, (now - timingSince) / TimeSpan.TicksPerMillisecond);
                }
                return Math.Max(0, ms);
            }
        }

        public long TimedBytes()
        {
            return Math.Max(0, Done - TimedBase);
        }

        public bool Running { get { return Status == "running"; } }
        public bool FinishedOk { get { return Status == "done"; } }
        public string Dir { get { return Path.Combine(DmData.SaveDir, DmCat.Name(Category)); } }
        public string FullPath { get { return Path.Combine(Dir, FileName); } }
        // 每个任务独立的临时文件：同名任务不共用 .ggwdl，避免相互覆盖或一方占用导致另一方改名失败
        public string TempPath { get { return string.IsNullOrEmpty(Id) ? FullPath + ".ggwdl" : FullPath + "." + Id + ".ggwdl"; } }
        // 旧版本所有同名任务共用的临时文件路径（仅用于迁移旧进度）
        public string LegacyTempPath { get { return FullPath + ".ggwdl"; } }

        public string StatusText()
        {
            switch (Status)
            {
                case "running": return I18n.T("dmStatusRunning");
                case "queued": return I18n.T("dmStatusQueued");
                case "paused": return I18n.T("dmStatusPaused");
                case "done": return I18n.T("dmStatusDone");
                case "error": return I18n.T("dmStatusError");
                default: return Status;
            }
        }
    }

    static class DmData
    {
        public static List<DmTask> Tasks = new List<DmTask>();
        public static string SaveDir = "";
        public static int Connections = 16;      // 每个任务的分片连接数
        public static int MaxTasks = 3;         // 同时下载的任务数
        public static int LimitKBs = 0;         // 全局限速，0 = 不限
        public static bool QueueOn = true;      // 队列自动调度开关
        public static bool ScheduleOn = false;
        public static string SchedStart = "02:00";
        public static string SchedEnd = "07:00";
        // 浏览器扩展接管：默认关闭，需用户在偏好设置里明确同意（扩展端也要单独同意）
        public static bool BrowserOn = false;
        public static int BrowserPort = 48620;
        public static string BrowserKey = "";
        // 下载完成后的动作
        public static bool DoneNotify = true;      // 托盘气泡提示
        public static bool DoneOpen = false;       // 完成后打开文件
        public static bool DoneSha256 = false;     // 完成后生成 .sha256 校验文件
        public static bool DonePowerOff = false;   // 全部完成后关机
        public static string AutoSendCsUid = "";   // 完成后自动发给该传书好友（空=关闭）
        public static bool AvoidSleep = true;      // 下载进行中阻止系统自动睡眠
        public static bool UpnpOn = true;          // 路由器支持时自动做 UPnP 端口映射
        public static int BtPort = 6881;           // BT 监听端口（入站 peer + UPnP 映射）
        static string FilePath;

        public static void Init()
        {
            string root = AppData.DataRoot;
            if (string.IsNullOrEmpty(root))
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                root = Path.Combine(Path.Combine(local, "GeGeWu"), "data");
            }
            FilePath = Path.Combine(root, "dm.ini");
            string home = Environment.GetEnvironmentVariable("USERPROFILE");
            if (string.IsNullOrEmpty(home)) home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            SaveDir = Path.Combine(Path.Combine(home, "Downloads"), "格格坞下载");
            Load();
            if (string.IsNullOrEmpty(BrowserKey)) { BrowserKey = NewBrowserKey(); Save(); }
            DmBrowserBridge.Restart();
        }

        public static string NewBrowserKey()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
        }

        static string TaskText(DmTask t)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("id=").Append(t.Id).Append("\n");
            sb.Append("url=").Append(t.Url).Append("\n");
            sb.Append("fileName=").Append(t.FileName).Append("\n");
            sb.Append("category=").Append(t.Category).Append("\n");
            sb.Append("desc=").Append(t.Desc).Append("\n");
            sb.Append("added=").Append(t.Added).Append("\n");
            sb.Append("finished=").Append(t.Finished).Append("\n");
            sb.Append("status=").Append(t.Status).Append("\n");
            sb.Append("message=").Append(t.Message).Append("\n");
            sb.Append("size=").Append(t.Size).Append("\n");
            sb.Append("done=").Append(t.Done).Append("\n");
            sb.Append("connections=").Append(t.Connections).Append("\n");
            sb.Append("parts=").Append(t.Parts).Append("\n");
            sb.Append("kind=").Append(t.Kind).Append("\n");
            sb.Append("btPieces=").Append(t.BtPieces).Append("\n");
            sb.Append("elapsedMs=").Append(t.ElapsedMs).Append("\n");
            sb.Append("timedBase=").Append(t.TimedBase).Append("\n");
            if (!string.IsNullOrEmpty(t.Referer)) sb.Append("referer=").Append(t.Referer).Append("\n");
            if (!string.IsNullOrEmpty(t.UserAgent)) sb.Append("ua=").Append(t.UserAgent).Append("\n");
            if (!string.IsNullOrEmpty(t.CookieHeader)) sb.Append("cookie=").Append(t.CookieHeader).Append("\n");
            if (!string.IsNullOrEmpty(t.SelectedFiles)) sb.Append("selFiles=").Append(t.SelectedFiles).Append("\n");
            return sb.ToString();
        }

        static DmTask ParseTaskText(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            DmTask t = new DmTask();
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                SetField(t, line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
            }
            return t.Id.Length > 0 ? t : null;
        }

        public static void Load()
        {
            Tasks.Clear();
            BrowserOn = false;
            BrowserPort = 48620;
            BrowserKey = "";
            try
            {
                GgDb.Ensure();
                List<DmTask> legacy = new List<DmTask>();
                if (File.Exists(FilePath))
                {
                    string section = "";
                    DmTask lt = null;
                    foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.StartsWith("[") && line.EndsWith("]"))
                        {
                            section = line;
                            if (section == "[task]") { lt = new DmTask(); legacy.Add(lt); }
                            continue;
                        }
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq).Trim();
                        string v = line.Substring(eq + 1).Trim();
                        if (section == "[settings]")
                        {
                            if (k == "saveDir") SaveDir = v;
                            else if (k == "connections") Connections = ClampInt(v, 1, 32, 16);
                            else if (k == "maxTasks") MaxTasks = ClampInt(v, 1, 8, 3);
                            else if (k == "limitKBs") LimitKBs = ClampInt(v, 0, 102400, 0);
                            else if (k == "queueOn") QueueOn = v == "1";
                            else if (k == "scheduleOn") ScheduleOn = v == "1";
                            else if (k == "schedStart") SchedStart = v;
                            else if (k == "schedEnd") SchedEnd = v;
                            else if (k == "browserOn") BrowserOn = v == "1";
                            else if (k == "browserPort") BrowserPort = ClampInt(v, 1024, 65535, 48620);
                            else if (k == "browserKey") BrowserKey = v;
                            else if (k == "doneNotify") DoneNotify = v != "0";
                            else if (k == "doneOpen") DoneOpen = v == "1";
                            else if (k == "doneSha256") DoneSha256 = v == "1";
                            else if (k == "donePowerOff") DonePowerOff = v == "1";
                            else if (k == "autoSendCs") AutoSendCsUid = v;
                            else if (k == "avoidSleep") AvoidSleep = v != "0";
                            else if (k == "upnpOn") UpnpOn = v != "0";
                            else if (k == "btPort") BtPort = ClampInt(v, 1024, 65535, 6881);
                        }
                        else if (section == "[task]")
                        {
                            if (lt == null) { lt = new DmTask(); legacy.Add(lt); }
                            SetField(lt, k, v);
                        }
                    }
                }

                // 下载任务属于业务数据：从 gege.db 读取；首次启动自动把旧 dm.ini 里的任务迁进库
                List<string> tkeys = GgDb.Keys("dm_tasks");
                if (tkeys.Count > 0)
                {
                    foreach (string id in tkeys)
                    {
                        DmTask t = ParseTaskText(GgDb.Get("dm_tasks", id));
                        if (t != null) Tasks.Add(t);
                    }
                }
                else if (legacy.Count > 0)
                {
                    foreach (DmTask lt in legacy) if (lt.Id.Length > 0) Tasks.Add(lt);
                    Save();   // 写库，同时把 dm.ini 里的 [task] 段清掉
                }

                // 老版本记录没有计时字段：对已开始过的任务用「添加时间 → 当前/完成时间」粗补总用时，
// 避免升级时把已有字节当作 0 耗时；从未开始的任务保持 0。已完成但同分钟无差值的保留 —。
                foreach (DmTask t in Tasks)
                {
                    if (!t.HasElapsedField)
                    {
                        t.ElapsedMs = 0;
                        t.TimedBase = 0;
                        t.HasElapsedField = true;
                        bool started = t.Done > 0 || t.Status == "done" || t.Status == "paused" || t.Status == "error";
                        if (started)
                        {
                            DateTime added, end = DateTime.Now, fin;
                            if (DateTime.TryParse(t.Added, out added))
                            {
                                if (t.Status == "done" && DateTime.TryParse(t.Finished, out fin)) end = fin;
                                if (end > added)
                                {
                                    double ms = (end - added).TotalMilliseconds;
                                    long cap = 30L * 24 * 3600 * 1000;
                                    if (ms > cap) ms = cap;
                                    t.ElapsedMs = (long)ms;
                                }
                            }
                            if (t.ElapsedMs <= 0 && t.Done > 0) t.TimedBase = t.Done;
                        }
                    }
                }

                // 上次退出时残留的 running/queued 任务统一转为暂停：重启后不自动下载，等用户点击“开始”再继续
                foreach (DmTask t2 in Tasks)
                {
                    if (t2.Status == "running" || t2.Status == "queued") t2.Status = "paused";
                    t2.AutoPaused = false;
                }
            }
            catch { }
        }

        static void SetField(DmTask t, string k, string v)
        {
            if (k == "id") t.Id = v;
            else if (k == "url") t.Url = v;
            else if (k == "fileName") t.FileName = v;
            else if (k == "category") t.Category = v;
            else if (k == "desc") t.Desc = v;
            else if (k == "added") t.Added = v;
            else if (k == "finished") t.Finished = v;
            else if (k == "status") t.Status = v;
            else if (k == "message") t.Message = v;
            else if (k == "size") { long x; if (long.TryParse(v, out x)) t.Size = x; }
            else if (k == "done") { long x; if (long.TryParse(v, out x)) t.Done = x; }
            else if (k == "connections") t.Connections = ClampInt(v, 1, 32, 16);
            else if (k == "parts") t.Parts = v;
            else if (k == "kind") t.Kind = (v == "bt" || v == "hls" || v == "ed2k") ? v : "http";
            else if (k == "referer") t.Referer = v;
            else if (k == "ua") t.UserAgent = v;
            else if (k == "cookie") t.CookieHeader = v;
            else if (k == "selFiles") t.SelectedFiles = v;
            else if (k == "btPieces") t.BtPieces = v;
            else if (k == "elapsedMs") { long x; if (long.TryParse(v, out x) && x >= 0) t.ElapsedMs = x; t.HasElapsedField = true; }
            else if (k == "timedBase") { long x; if (long.TryParse(v, out x) && x >= 0) t.TimedBase = x; }
        }

        static int ClampInt(string v, int lo, int hi, int def)
        {
            int x;
            if (!int.TryParse(v, out x)) return def;
            return Math.Max(lo, Math.Min(hi, x));
        }

        static object saveLock = new object();
        public static void Save()
        {
            lock (saveLock)
            {
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append("[settings]\r\n");
                    sb.Append("saveDir=").Append(SaveDir).Append("\r\n");
                    sb.Append("connections=").Append(Connections).Append("\r\n");
                    sb.Append("maxTasks=").Append(MaxTasks).Append("\r\n");
                    sb.Append("limitKBs=").Append(LimitKBs).Append("\r\n");
                    sb.Append("queueOn=").Append(QueueOn ? "1" : "0").Append("\r\n");
                    sb.Append("scheduleOn=").Append(ScheduleOn ? "1" : "0").Append("\r\n");
                    sb.Append("schedStart=").Append(SchedStart).Append("\r\n");
                    sb.Append("schedEnd=").Append(SchedEnd).Append("\r\n");
                    if (string.IsNullOrEmpty(BrowserKey)) BrowserKey = NewBrowserKey();
                    sb.Append("browserOn=").Append(BrowserOn ? "1" : "0").Append("\r\n");
                    sb.Append("browserPort=").Append(BrowserPort).Append("\r\n");
                    sb.Append("browserKey=").Append(BrowserKey).Append("\r\n");
                    sb.Append("doneNotify=").Append(DoneNotify ? "1" : "0").Append("\r\n");
                    sb.Append("doneOpen=").Append(DoneOpen ? "1" : "0").Append("\r\n");
                    sb.Append("doneSha256=").Append(DoneSha256 ? "1" : "0").Append("\r\n");
                    sb.Append("donePowerOff=").Append(DonePowerOff ? "1" : "0").Append("\r\n");
                    sb.Append("autoSendCs=").Append(AutoSendCsUid ?? "").Append("\r\n");
                    sb.Append("avoidSleep=").Append(AvoidSleep ? "1" : "0").Append("\r\n");
                    sb.Append("upnpOn=").Append(UpnpOn ? "1" : "0").Append("\r\n");
                    sb.Append("btPort=").Append(BtPort).Append("\r\n");
                    File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
                }
                catch { }
                try
                {
                    List<KeyValuePair<string, string>> items = new List<KeyValuePair<string, string>>();
                    foreach (DmTask t in Tasks) items.Add(new KeyValuePair<string, string>(t.Id, TaskText(t)));
                    GgDb.SetMap("dm_tasks", items);
                }
                catch { }
            }
        }

        public static DmTask Find(string id)
        {
            foreach (DmTask t in Tasks) if (t.Id == id) return t;
            return null;
        }

        public static DmTask Add(string url, string name, string desc)
        {
            DmTask t = new DmTask();
            t.Id = DateTime.Now.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
            t.Url = url;
            // 本地 .torrent 文件：解析出 infohash/元数据/tracker，缓存到 btcache 后按 BT 任务处理
            if (url != null && url.Length > 8 && url.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(url))
            {
                BtTorrent tor = BtTorrent.Load(url);
                if (tor != null && tor.Meta != null)
                {
                    try
                    {
                        string cacheDir = Path.Combine(AppData.DataRoot, "btcache");
                        Directory.CreateDirectory(cacheDir);
                        string cachePath = Path.Combine(cacheDir, tor.InfoHashHex + ".torrent");
                        if (!string.Equals(Path.GetFullPath(url), Path.GetFullPath(cachePath), StringComparison.OrdinalIgnoreCase))
                            File.Copy(url, cachePath, true);
                        t.Kind = "bt";
                        t.Url = "torrent://" + tor.InfoHashHex;
                        if (string.IsNullOrEmpty(name)) name = tor.Meta.Name;
                        t.Size = tor.Meta.TotalLength;
                    }
                    catch { }
                }
            }
            if (t.Kind != "bt" && url != null && url.IndexOf("magnet:?", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                t.Kind = "bt";
                BtMagnet mag = BtMagnet.Parse(url);
                if (mag != null)
                {
                    if (string.IsNullOrEmpty(name)) name = mag.Name;
                    if (mag.Size > 0) t.Size = mag.Size;
                    t.Category = DmCat.Of(name);
                }
            }
            if (t.Kind == "http" && url != null && Ed2kLink.IsEd2k(url))
            {
                Ed2kLink el = Ed2kLink.Parse(url);
                if (el != null)
                {
                    t.Kind = "ed2k";
                    if (string.IsNullOrEmpty(name)) name = el.Name;
                    t.Size = el.Size;
                    t.Url = el.Raw;
                }
            }
            if (string.IsNullOrEmpty(name)) name = GuessName(url);
            if (t.Kind == "http" && url != null)
            {
                bool hls = false;
                try { hls = new Uri(url).AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase); } catch { }
                if (hls)
                {
                    t.Kind = "hls";
                    if (name.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 5) + ".ts";
                    else if (!name.EndsWith(".ts", StringComparison.OrdinalIgnoreCase)) name += ".ts";
                }
            }
            t.FileName = name;
            t.Desc = desc;
            t.Category = DmCat.Of(name);
            t.Added = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            t.Status = "queued";
            t.Connections = Connections;
            t.ElapsedMs = 0;
            t.TimedBase = 0;
            t.HasElapsedField = true;
            Tasks.Insert(0, t);
            Save();
            return t;
        }

        public static void Remove(DmTask t)
        {
            Tasks.Remove(t);
            Save();
        }

        // ---------- 已下载文件 / 文件夹清理 ----------
        public static string SafeOutputName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            n = n.Trim();
            if (n == "" || n == "." || n == "..") return "";
            return n;
        }

        // 返回任务可能落盘的所有路径（仅限保存目录内，避免误删外部文件）；BT 多文件为文件夹、单文件为文件
        public static List<string> OutputPaths(DmTask t)
        {
            List<string> list = new List<string>();
            if (t == null) return list;
            string root = "";
            try { root = Path.GetFullPath(SaveDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); } catch { return list; }
            if (root.Length == 0) return list;
            string[] raw;
            if (t.Kind == "bt")
            {
                string sn = SafeOutputName(t.FileName);
                if (sn == "")
                    raw = new string[] { t.FullPath };
                else
                    raw = new string[] { Path.Combine(SaveDir, sn), t.FullPath };
            }
            else
            {
                raw = new string[] { t.FullPath, t.TempPath, t.LegacyTempPath, t.FullPath + ".sha256" };
            }
            foreach (string p in raw)
            {
                if (string.IsNullOrEmpty(p)) continue;
                try
                {
                    string full = Path.GetFullPath(p);
                    if (full.Length <= root.Length + 1) continue;
                    if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!list.Contains(full)) list.Add(full);
                }
                catch { }
            }
            return list;
        }

        public static bool HasOutput(DmTask t)
        {
            foreach (string p in OutputPaths(t))
            {
                try { if (File.Exists(p) || Directory.Exists(p)) return true; } catch { }
            }
            return false;
        }

        public static bool OutputIsFolder(DmTask t)
        {
            foreach (string p in OutputPaths(t))
            {
                try { if (Directory.Exists(p)) return true; } catch { }
            }
            return false;
        }

        static void ClearReadOnly(string p)
        {
            try
            {
                FileAttributes a = File.GetAttributes(p);
                if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(p, a & ~FileAttributes.ReadOnly);
            }
            catch { }
        }

        static void DeleteDirTree(string dir)
        {
            foreach (string f in Directory.GetFiles(dir))
            {
                ClearReadOnly(f);
                File.Delete(f);
            }
            foreach (string d in Directory.GetDirectories(dir))
            {
                FileAttributes a = File.GetAttributes(d);
                if ((a & FileAttributes.ReparsePoint) != 0) Directory.Delete(d, false);
                else DeleteDirTree(d);
            }
            ClearReadOnly(dir);
            Directory.Delete(dir, false);
        }

        public static bool DeleteOutputs(DmTask t, out string error)
        {
            error = "";
            foreach (string p in OutputPaths(t))
            {
                try
                {
                    if (Directory.Exists(p)) DeleteDirTree(p);
                    else if (File.Exists(p)) { ClearReadOnly(p); File.Delete(p); }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return false;
                }
            }
            return true;
        }

        public static int Count(string filter)
        {
            int n = 0;
            foreach (DmTask t in Tasks) if (Match(t, filter)) n++;
            return n;
        }

        public static bool Match(DmTask t, string filter)
        {
            if (filter == "all") return true;
            if (filter == "unfinished") return t.Status == "queued" || t.Status == "running" || t.Status == "paused" || t.Status == "error";
            if (filter == "finished") return t.Status == "done";
            if (filter == "queue") return t.Status == "queued";
            if (filter.StartsWith("cat:")) return t.Category == filter.Substring(4);
            return true;
        }

        public static string GuessName(string url)
        {
            try
            {
                Uri u = new Uri(url);
                string s = u.AbsolutePath;
                int p = s.LastIndexOf('/');
                if (p >= 0) s = s.Substring(p + 1);
                s = Uri.UnescapeDataString(s);
                foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
                s = s.Trim();
                if (s != "") return s;
            }
            catch { }
            return "download_" + DateTime.Now.ToString("HHmmss");
        }

        public static void EnsureDirs()
        {
            try
            {
                Directory.CreateDirectory(SaveDir);
                foreach (string c in DmCat.Names) Directory.CreateDirectory(Path.Combine(SaveDir, c));
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- 下载引擎
    // 自写实现：先探测服务器是否支持 Range，再按分片各起一条线程写同一文件的不同偏移；
    // 每片已完成字节数持久化到 dm.ini，暂停/崩溃后从断点续传。
    static class DmEngine
    {
        public static event DmChangedHandler Changed;
        static Dictionary<string, DmWorker> active = new Dictionary<string, DmWorker>();
        static Dictionary<string, BtClient> btActive = new Dictionary<string, BtClient>();
        static Dictionary<string, HlsDownloader> hlsActive = new Dictionary<string, HlsDownloader>();
        static Dictionary<string, Ed2kClient> ed2kActive = new Dictionary<string, Ed2kClient>();
        public static object SyncRoot { get { return sync; } }
        public static void RaiseChanged() { Notify(); }
        static System.Windows.Forms.Timer timer;
        static long lastSpeedTick;
        static object sync = new object();
        static bool enabled = false;
        static readonly object upnpLock = new object();
        static bool upnpStarted = false;
        public static string UpnpStatus = "";

        // 路由器支持 UPnP 时映射 BT 监听端口（后台执行，不阻塞下载）
        public static void EnsureUpnp()
        {
            if (!DmData.UpnpOn) { UpnpStatus = ""; return; }
            lock (upnpLock) { if (upnpStarted) return; upnpStarted = true; }
            Thread th = new Thread(delegate()
            {
                try
                {
                    string err = UpnpMapper.TryMap(DmData.BtPort);
                    UpnpStatus = UpnpMapper.Message;
                    if (err != null) System.Diagnostics.Debug.WriteLine("UPnP: " + err);
                }
                catch (Exception ex) { UpnpStatus = "UPnP 错误：" + ex.Message; }
            });
            th.IsBackground = true;
            th.Name = "GeGeWu-UPnP";
            th.Start();
        }

        public static void ReleaseUpnp()
        {
            lock (upnpLock) { upnpStarted = false; }
            try { UpnpMapper.Release(); } catch { }
            UpnpStatus = "";
        }

        // 限速令牌桶（全局共享，所有分片共同消耗）
        static double tokens = 0;
        static long lastFill = 0;

        // .NET 2.0/3.5 默认只启用 Ssl3/Tls1.0，且每主机连接上限为 2：
        // 1) 部分站点（如 work.weixin.qq.com）拒绝 TLS1.0，下载请求会直接失败；
        // 2) HttpWebRequest 自动跳转后的新主机会使用默认值 2，Req 里设置的 ServicePoint.ConnectionLimit=64 不会带过去，
        //    多分片会被排成 2 个一组串行下载，排队等待超过 20 秒超时的分片直接失败（大文件只下完前两个分片就报错）。
        public static void ConfigureHttpNet()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            try { if (ServicePointManager.DefaultConnectionLimit < 64) ServicePointManager.DefaultConnectionLimit = 64; } catch { }
        }

        public static void Init()
        {
            ConfigureHttpNet();
            if (timer != null) return;
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 600;
            timer.Tick += delegate { Pump(); };
            lastSpeedTick = Environment.TickCount;
            lastFill = Environment.TickCount;
            enabled = AppData.DmEnabled;
            MarkDoneSeen();
            if (enabled)
            {
                // 不在启动时自动恢复下载：任务在 Load 时已转为暂停，用户点击“开始/全部开始”后才下载
                timer.Start();
            }
        }

        public static void SetEnabled(bool on)
        {
            enabled = on;
            if (timer == null) Init();
            if (!on)
            {
                timer.Stop();
                foreach (DmTask t in DmData.Tasks) if (t.Running) t.EndTiming();
                List<DmWorker> all;
                List<BtClient> bts;
                List<HlsDownloader> hlss;
                List<Ed2kClient> ed2ks;
                lock (sync)
                {
                    all = new List<DmWorker>(active.Values);
                    bts = new List<BtClient>(btActive.Values);
                    hlss = new List<HlsDownloader>(hlsActive.Values);
                    ed2ks = new List<Ed2kClient>(ed2kActive.Values);
                }
                foreach (DmWorker w in all) w.Stop(false);
                foreach (BtClient bt in bts) { bt.Paused = true; bt.CloseConnections(); }
                foreach (HlsDownloader hx in hlss) hx.Paused = true;
                foreach (Ed2kClient ec in ed2ks) { ec.Paused = true; ec.CloseConnections(); }
                UpdateKeepAwake(false);
                ReleaseUpnp();
            }
            else timer.Start();
            Notify();
        }

        public static bool Enabled { get { return enabled; } }

        // 托盘进度面板用：返回 "N 项下载中 · 速度 · 平均进度"，无任务返回空串
        public static string TraySummary()
        {
            int running = 0;
            double speed = 0;
            long done = 0, size = 0;
            foreach (DmTask t in DmData.Tasks)
            {
                if (t.Running)
                {
                    running++;
                    speed += t.Speed;
                    done += t.Done;
                    if (t.Size > 0) size += t.Size;
                }
            }
            if (running == 0) return "";
            string spd = speed >= 1024 * 1024
                ? (speed / 1024 / 1024).ToString("F1") + " MB/s"
                : (speed / 1024).ToString("F0") + " KB/s";
            string pct = size > 0 ? ((int)(done * 100 / size)).ToString() + "%" : "";
            return running + " 项下载中 · " + spd + (pct != "" ? " · " + pct : "");
        }

        static void Notify()
        {
            try { CheckCompletions(); } catch { }
            DmChangedHandler h = Changed;
            if (h != null) { try { h(); } catch { } }
        }

        // BT / eD2K 出错时除了在任务行显示原因，再给一次托盘气泡提示（截断过长文案）
        static void ShowTaskErrorBalloon(DmTask t)
        {
            try
            {
                if (t == null || string.IsNullOrEmpty(t.Message)) return;
                if (TrayApp.Current == null) return;
                string s = t.Message;
                bool recThunder = s.Contains("迅雷");
                if (s.Length > 68) s = s.Substring(0, 68) + "…";
                if (recThunder && !s.Contains("迅雷")) s += " 可右键选择用迅雷下载";
                TrayApp.Current.ShowDmBalloon(t.FileName + "：" + s);
            }
            catch { }
        }

        // ---------- 下载完成动作（提示 / 打开 / SHA256 / 自动发传书好友 / 关机）----------
        static HashSet<string> doneSeen = new HashSet<string>();

        static void MarkDoneSeen()
        {
            lock (doneSeen)
            {
                doneSeen.Clear();
                foreach (DmTask t in DmData.Tasks) if (t.Status == "done") doneSeen.Add(t.Id);
            }
        }

        static void CheckCompletions()
        {
            List<DmTask> fresh = new List<DmTask>();
            lock (doneSeen)
            {
                foreach (DmTask t in DmData.Tasks)
                    if (t.Status == "done" && !doneSeen.Contains(t.Id)) { doneSeen.Add(t.Id); fresh.Add(t); }
            }
            foreach (DmTask t in fresh)
            {
                DmTask copy = t;
                ThreadPool.QueueUserWorkItem(delegate { try { OnTaskDone(copy); } catch { } });
            }
        }

        static string Sha256File(string path)
        {
            using (SHA256 sha = new SHA256Managed())
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(h.Length * 2);
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        static void OnTaskDone(DmTask t)
        {
            if (t == null) return;
            string path = t.FullPath;
            bool hasFile = false;
            try { hasFile = File.Exists(path); } catch { }
            if (DmData.DoneNotify)
            {
                try { if (TrayApp.Current != null) TrayApp.Current.ShowDmBalloon(I18n.F("dmDoneBalloonFmt", t.FileName)); } catch { }
            }
            if (DmData.DoneSha256 && hasFile)
            {
                try { File.WriteAllText(path + ".sha256", Sha256File(path) + "  " + Path.GetFileName(path) + "\r\n", Encoding.ASCII); } catch { }
            }
            if (!string.IsNullOrEmpty(DmData.AutoSendCsUid) && hasFile)
            {
                try
                {
                    if (AppData.CsEnabled && ChuanShu.IsRunning())
                        CsService.SendFile(DmData.AutoSendCsUid, path);
                }
                catch { }
            }
            if (DmData.DoneOpen && hasFile)
            {
                try { Process.Start(path); } catch { }
            }
            if (DmData.DonePowerOff)
            {
                bool busy = false;
                try { foreach (DmTask o in DmData.Tasks) if (o.Running || o.Status == "queued") { busy = true; break; } } catch { }
                if (!busy)
                {
                    DmData.DonePowerOff = false;   // 只执行一次，下次启动不重复关机
                    try { DmData.Save(); } catch { }
                    try
                    {
                        if (TrayApp.Current != null) TrayApp.Current.ShowDmBalloon(I18n.T("dmPowerOffTip"));
                        Process.Start("shutdown.exe", "/s /t 60");
                    }
                    catch { }
                }
            }
        }

        // 外部入口（传书聊天里的磁力链接、剪贴板、命令行）：加入任务并立即调度
        public static DmTask EnqueueExternal(string url, string name, string desc)
        {
            if (string.IsNullOrEmpty(url)) return null;
            DmTask t = DmData.Add(url, name, desc);
            try { Notify(); } catch { }
            return t;
        }

        public static void Start(DmTask t)
        {
            if (!enabled) return;
            if (t == null || t.Status == "running" || t.Status == "done") return;
            t.BeginTiming();
            lock (sync)
            {
                if (t.Kind == "bt") { StartBt(t); return; }
                if (t.Kind == "ed2k") { StartEd2k(t); return; }
                if (t.Kind == "hls") { StartHls(t); return; }
                if (active.ContainsKey(t.Id)) return;
                DmWorker w = new DmWorker(t);
                active[t.Id] = w;
                t.Status = "running";
                t.Message = "";
                t.AutoPaused = false;
                Thread th = new Thread(new ThreadStart(w.Run));
                th.IsBackground = true;
                th.Name = "GeGeWu-DL-" + t.Id;
                th.Start();
            }
            DmData.Save();
            Notify();
        }

        // 启动一个 BT/磁力任务（BtClient 自管线程，回调写回 DmTask）
        // 每次启动都是一个新的「代次」：旧线程收尾时若发现自己已不是当前实例（btActive 里换成了新实例），
        // 只做收尾清理，不再改任务状态和进度 —— 修复「刚暂停就继续 / 退出 VPN 后重启」被旧线程冲成 paused/error 或把 Done 清 0。
        static void StartBt(DmTask t)
        {
            BtClient old;
            lock (sync) btActive.TryGetValue(t.Id, out old);
            if (old != null)
            {
                old.Paused = true;
                old.CloseConnections();     // 正在阻塞读的线程立刻返回
                for (int i = 0; i < 40 && !old.Finished; i++) Thread.Sleep(50);   // 最多等 2 秒，确保端口/句柄释放
            }
            string dir = DmData.SaveDir;
            BtClient bt = BtClientFromTask(t, dir);
            EnsureUpnp();
            bt.ListenPort = DmData.UpnpOn || DmData.BtPort > 0 ? DmData.BtPort : 0;
            lock (sync) btActive[t.Id] = bt;
            t.Status = "running";
            t.Message = "";
            t.AutoPaused = false;
            bt.OnProgress = delegate(long done, long size, double speed, string status)
            {
                bool changed = false;
                lock (sync)
                {
                    BtClient cur;
                    if (!btActive.TryGetValue(t.Id, out cur) || !ReferenceEquals(cur, bt)) return;   // 旧代次回调：丢弃
                    if (done > 0) { if (done != t.Done) changed = true; t.Done = done; }
                    if (size > 0) t.Size = size;
                    t.Speed = speed;
                    t.Message = status;
                    if (!string.IsNullOrEmpty(bt.DonePiecesSerialized)) t.BtPieces = bt.DonePiecesSerialized;
                }
                if (changed) Notify();
            };
            bt.ShouldStop = delegate { return bt.Paused || t.Status == "paused" || t.Status == "error"; };
            Thread th = new Thread(delegate()
            {
                bool ok = bt.Run();
                t.EndTiming();
                bool current;
                lock (sync)
                {
                    BtClient cur;
                    current = btActive.TryGetValue(t.Id, out cur) && ReferenceEquals(cur, bt);
                    if (current) btActive.Remove(t.Id);
                }
                if (current)
                {
                    if (!string.IsNullOrEmpty(bt.DonePiecesSerialized)) t.BtPieces = bt.DonePiecesSerialized;
                    if (bt.Done > t.Done) t.Done = bt.Done;
                    if (bt.Size > 0) t.Size = bt.Size;
                    // 只有任务仍处于 running 才改状态：用户已暂停（paused）或已重新排队（queued）时不动状态
                    if (t.Status == "running")
                    {
                        if (ok)
                        {
                            if (t.Size > 0) t.Done = t.Size;
                            t.Status = "done";
                            t.Finished = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                            t.Message = "";
                        }
                        else
                        {
                            string raw = bt.Status ?? "";
                            bool fatal = raw.StartsWith("错误") || raw.Contains("种子元数据无效");
                            if (!fatal && t.Done > 0)
                            {
                                t.Status = "paused";
                                t.Message = DmMessages.FriendlyBt(raw, true);
                            }
                            else
                            {
                                t.Status = "error";
                                t.Message = DmMessages.FriendlyBt(raw, t.Done > 0);
                                ShowTaskErrorBalloon(t);
                            }
                        }
                    }
                    DmData.Save();
                }
                Notify();
            });
            th.IsBackground = true;
            th.Name = "GeGeWu-BT-" + t.Id;
            th.Start();
        }

        // 启动一个 ed2k 任务（Ed2kClient 自管线程；同样按「代次」隔离旧线程回调）
        static void StartEd2k(DmTask t)
        {
            Ed2kClient old;
            lock (sync) ed2kActive.TryGetValue(t.Id, out old);
            if (old != null)
            {
                old.Paused = true;
                old.CloseConnections();
                for (int i = 0; i < 40 && !old.Finished; i++) Thread.Sleep(50);
            }
            Ed2kClient ec = Ed2kClientFromTask(t, DmData.SaveDir);
            if (ec == null)
            {
                t.Status = "error";
                t.Message = DmMessages.FriendlyEd2k("ed2k 链接无效", false);
                try { DmData.Save(); } catch { }
                return;
            }
            lock (sync) ed2kActive[t.Id] = ec;
            t.Status = "running";
            t.Message = "";
            t.AutoPaused = false;
            ec.OnProgress = delegate(long done, long size, double speed, string status)
            {
                bool changed = false;
                lock (sync)
                {
                    Ed2kClient cur;
                    if (!ed2kActive.TryGetValue(t.Id, out cur) || !ReferenceEquals(cur, ec)) return;
                    if (done != t.Done) changed = true;
                    t.Done = done;
                    if (size > 0) t.Size = size;
                    t.Speed = speed;
                    t.Message = status;
                    t.Parts = ec.DonePartsSerialized ?? "";
                }
                if (changed) Notify();
            };
            ec.ShouldStop = delegate { return ec.Paused || t.Status == "paused" || t.Status == "error"; };
            Thread th = new Thread(delegate()
            {
                bool ok = ec.Run();
                t.EndTiming();
                bool current;
                lock (sync)
                {
                    Ed2kClient cur;
                    current = ed2kActive.TryGetValue(t.Id, out cur) && ReferenceEquals(cur, ec);
                    if (current) ed2kActive.Remove(t.Id);
                }
                if (current)
                {
                    if (ec.DonePartsSerialized != null) t.Parts = ec.DonePartsSerialized;
                    if (ec.Size > 0) t.Size = ec.Size;
                    if (ec.Done > 0 && ec.Done <= ec.Size) t.Done = ec.Done;
                    if (t.Status == "running")
                    {
                        if (ok)
                        {
                            t.Done = t.Size;
                            t.Status = "done";
                            t.Finished = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                            t.Message = "";
                        }
                        else
                        {
                            string raw = ec.Status ?? "";
                            bool fatal = raw.StartsWith("错误") || raw.Contains("MD4 校验失败") || raw.Contains("完成文件失败")
                                || raw.Contains("缺少分片校验数据") || raw.Contains("ed2k 链接无效") || raw.Contains("无法创建临时文件");
                            if (!fatal && t.Done > 0)
                            {
                                t.Status = "paused";
                                t.Message = DmMessages.FriendlyEd2k(raw, true);
                            }
                            else
                            {
                                t.Status = "error";
                                t.Message = DmMessages.FriendlyEd2k(raw, t.Done > 0);
                                ShowTaskErrorBalloon(t);
                            }
                        }
                    }
                    DmData.Save();
                }
                Notify();
            });
            th.IsBackground = true;
            th.Name = "GeGeWu-ED2K-" + t.Id;
            th.Start();
        }

        static Ed2kClient Ed2kClientFromTask(DmTask t, string dir)
        {
            Ed2kLink link = Ed2kLink.Parse(t.Url);
            if (link == null) return null;
            string name = string.IsNullOrEmpty(t.FileName) ? link.Name : t.FileName;
            string full = Path.Combine(Path.Combine(dir, DmCat.Name(t.Category)), name);
            Ed2kClient c = new Ed2kClient(link, full);
            c.DonePartsSerialized = t.Parts;
            return c;
        }

        // 启动一个 m3u8 / HLS 任务（分片下载 + AES-128 解密 + 顺序拼接为 .ts）
        static void StartHls(DmTask t)
        {
            if (hlsActive.ContainsKey(t.Id)) return;
            HlsDownloader h = new HlsDownloader(t);
            hlsActive[t.Id] = h;
            t.Status = "running";
            t.Message = "";
            t.AutoPaused = false;
            Thread th = new Thread(delegate()
            {
                bool ok = h.Run();
                t.EndTiming();
                lock (sync) hlsActive.Remove(t.Id);
                if (t.Status != "paused" && t.Status != "error")
                {
                    if (ok)
                    {
                        t.Status = "done";
                        t.Finished = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                        t.Message = "";
                    }
                    else
                    {
                        t.Status = "error";
                        t.Message = h.Status;
                    }
                }
                DmData.Save();
                Notify();
            });
            th.IsBackground = true;
            th.Name = "GeGeWu-HLS-" + t.Id;
            th.Start();
        }

        // 用 DmTask 里持久化的信息构造 BtClient（含断点 piece 状态）
        static BtClient BtClientFromTask(DmTask t, string dir)
        {
            BtClient c = null;
            if (t.Url != null && t.Url.StartsWith("torrent://", StringComparison.OrdinalIgnoreCase))
            {
                string hex = t.Url.Substring("torrent://".Length);
                string tp = Path.Combine(Path.Combine(AppData.DataRoot, "btcache"), hex + ".torrent");
                BtTorrent tor = File.Exists(tp) ? BtTorrent.Load(tp) : null;
                if (tor != null && tor.Meta != null)
                {
                    c = new BtClient(tor.InfoHash, string.IsNullOrEmpty(t.FileName) ? tor.Meta.Name : t.FileName, tor.Meta.TotalLength, dir);
                    c.PreloadedMeta = tor.Meta;
                    c.Trackers.AddRange(tor.Trackers);
                }
            }
            if (c == null)
            {
                BtMagnet mag = BtMagnet.Parse(t.Url);
                if (mag != null)
                {
                    c = new BtClient(mag.InfoHash, string.IsNullOrEmpty(t.FileName) ? mag.Name : t.FileName, t.Size > 0 ? t.Size : mag.Size, dir);
                    c.Trackers.AddRange(mag.Trackers);
                }
                else
                    c = new BtClient(new byte[20], t.FileName, t.Size, dir);
            }
            c.DonePiecesSerialized = t.BtPieces;
            try { c.MetaCacheDir = Path.Combine(AppData.DataRoot, "btcache"); } catch { }
            if (!string.IsNullOrEmpty(t.SelectedFiles))
            {
                HashSet<string> hs = new HashSet<string>();
                foreach (string sf in t.SelectedFiles.Split('|')) if (sf.Length > 0) hs.Add(sf);
                if (hs.Count > 0) c.SelectedFiles = hs;
            }
            return c;
        }

        public static void Pause(DmTask t, bool auto)
        {
            if (t == null) return;
            t.EndTiming();
            DmWorker w;
            BtClient bt;
            HlsDownloader hls;
            Ed2kClient ec;
            lock (sync)
            {
                active.TryGetValue(t.Id, out w);
                btActive.TryGetValue(t.Id, out bt);
                hlsActive.TryGetValue(t.Id, out hls);
                ed2kActive.TryGetValue(t.Id, out ec);
            }
            if (bt != null)
            {
                t.Status = "paused";
                bt.Paused = true;
                bt.CloseConnections();     // 立刻断开所有连接：阻塞在 ReadFrame / Connect 的线程马上退出，断点（已完成 piece）已随回调落库
                DmData.Save();
            }
            else if (ec != null)
            {
                t.Status = "paused";
                ec.Paused = true;
                ec.CloseConnections();
                DmData.Save();
            }
            else if (hls != null)
            {
                t.Status = "paused";
                hls.Paused = true;
                DmData.Save();
            }
            else if (w != null) w.Stop(true);
            else if (t.Status == "queued" || t.Status == "error")
            {
                t.Status = "paused";
                t.AutoPaused = auto;
                DmData.Save();
            }
            Notify();
        }

        public static void Resume(DmTask t)
        {
            if (t == null) return;
            if (t.Status == "done") return;
            t.Status = "queued";
            t.AutoPaused = false;
            DmData.Save();
            Pump();
            Notify();
        }

        public static void StopAll()
        {
            foreach (DmTask t in DmData.Tasks) if (t.Running) Pause(t, false);
        }

        public static void ResumeAll()
        {
            foreach (DmTask t in DmData.Tasks) if (t.Status == "paused") Resume(t);
        }

        public static void ClearCompleted()
        {
            List<DmTask> dead = new List<DmTask>();
            foreach (DmTask t in DmData.Tasks) if (t.Status == "done") dead.Add(t);
            foreach (DmTask t in dead) DmData.Remove(t);
            Notify();
        }

        // 一键清空任务列表：停止并移除所有任务，已下载的文件保留
        public static void ClearAllTasks()
        {
            List<DmTask> all = new List<DmTask>(DmData.Tasks);
            foreach (DmTask t in all)
            {
                string err;
                RemoveTask(t, false, out err);
            }
            Notify();
        }

        // 一键清空已下载的文件/文件夹：保留任务记录，跳过正在下载的任务；返回成功清理的任务数
        public static int ClearDownloadedFiles(out int skippedRunning, out int failed, out string firstError)
        {
            skippedRunning = 0;
            failed = 0;
            firstError = "";
            int cleared = 0;
            List<DmTask> all = new List<DmTask>(DmData.Tasks);
            foreach (DmTask t in all)
            {
                if (!DmData.HasOutput(t)) continue;
                if (t.Running) { skippedRunning++; continue; }
                string err;
                if (DmData.DeleteOutputs(t, out err)) cleared++;
                else
                {
                    failed++;
                    if (firstError == "") firstError = t.FileName + "：" + err;
                }
            }
            if (cleared > 0) Notify();
            return cleared;
        }

        public static void RemoveTask(DmTask t)
        {
            string err;
            RemoveTask(t, false, out err);
        }

        // deleteFiles=true 时同时删除已下载的文件 / BT 文件夹；任务仍在下载时先停止，后台等线程退出后再清理
        public static bool RemoveTask(DmTask t, bool deleteFiles, out string error)
        {
            error = "";
            if (t == null) return true;
            DmWorker w;
            BtClient bt;
            HlsDownloader hls;
            Ed2kClient ec;
            lock (sync) { active.TryGetValue(t.Id, out w); btActive.TryGetValue(t.Id, out bt); hlsActive.TryGetValue(t.Id, out hls); ed2kActive.TryGetValue(t.Id, out ec); }
            if (bt != null) { bt.Paused = true; bt.CloseConnections(); }
            if (ec != null) { ec.Paused = true; ec.CloseConnections(); }
            if (hls != null) hls.Paused = true;
            if (w != null) w.Stop(false);
            t.EndTiming();
            bool activeNow = w != null || bt != null || hls != null || ec != null;
            if (deleteFiles)
            {
                if (activeNow)
                {
                    DmData.Remove(t);
                    Thread th = new Thread(delegate()
                    {
                        try
                        {
                            for (int i = 0; i < 600; i++)
                            {
                                bool still;
                                lock (sync) still = active.ContainsKey(t.Id) || btActive.ContainsKey(t.Id) || hlsActive.ContainsKey(t.Id) || ed2kActive.ContainsKey(t.Id);
                                if (!still) break;
                                Thread.Sleep(100);
                            }
                            string err;
                            if (!DmData.DeleteOutputs(t, out err)) { try { AppData.Log("删除下载文件失败：" + err); } catch { } }
                        }
                        catch { }
                        Notify();
                    });
                    th.IsBackground = true;
                    th.Name = "GeGeWu-Del-" + t.Id;
                    th.Start();
                    Notify();
                    return true;
                }
                string de;
                if (!DmData.DeleteOutputs(t, out de))
                {
                    error = de;
                    Notify();
                    return false;
                }
            }
            DmData.Remove(t);
            Notify();
            return true;
        }

        static void Pump()
        {
            if (!enabled) return;
            long now = Environment.TickCount;
            long span = now - lastSpeedTick;
            bool sample = span >= 900;
            if (sample) lastSpeedTick = now;

            // 速度采样
            if (sample)
            {
                int activeNow = 0;
                lock (sync) activeNow = active.Count + btActive.Count + hlsActive.Count + ed2kActive.Count;
                UpdateKeepAwake(DmData.AvoidSleep && activeNow > 0);
                foreach (DmTask t in DmData.Tasks)
                {
                    if (t.Running)
                    {
                        t.Speed = Math.Max(0, (t.Done - t.SpeedBase) * 1000.0 / span);
                        t.SpeedBase = t.Done;
                        t.SyncTiming();
                    }
                    else t.Speed = 0;
                }
            }

            bool inWindow = !DmData.ScheduleOn || InScheduleWindow();

            // 计划任务窗口结束：自动暂停正在跑的任务
            if (!inWindow)
            {
                foreach (DmTask t in DmData.Tasks)
                    if (t.Running) Pause(t, true);
                return;
            }

            // 计划任务窗口开始：恢复被自动暂停的任务
            if (DmData.ScheduleOn)
                foreach (DmTask t in DmData.Tasks)
                    if (t.Status == "paused" && t.AutoPaused) { t.Status = "queued"; t.AutoPaused = false; }

            if (!DmData.QueueOn) return;

            int running = 0;
            lock (sync) running = active.Count + btActive.Count + hlsActive.Count + ed2kActive.Count;
            if (running >= DmData.MaxTasks) return;
            for (int i = DmData.Tasks.Count - 1; i >= 0; i--)
            {
                DmTask t = DmData.Tasks[i];
                if (t.Status != "queued") continue;
                Start(t);
                running++;
                if (running >= DmData.MaxTasks) break;
            }
            if (sample) DmData.Save();
        }

        static bool InScheduleWindow()
        {
            try
            {
                string[] a = DmData.SchedStart.Split(':');
                string[] b = DmData.SchedEnd.Split(':');
                int s = int.Parse(a[0]) * 60 + int.Parse(a[1]);
                int e = int.Parse(b[0]) * 60 + int.Parse(b[1]);
                int n = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
                return s <= e ? (n >= s && n < e) : (n >= s || n < e);
            }
            catch { return true; }
        }

        public static string ScheduleText()
        {
            if (!DmData.ScheduleOn) return I18n.T("dmScheduleOff");
            return I18n.T("dmSchedulePrefix") + DmData.SchedStart + " - " + DmData.SchedEnd
                + (InScheduleWindow() ? I18n.T("dmRunning") : I18n.T("dmWaiting"));
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint esFlags);
        static bool keepingAwake = false;

        // 有任务在跑时阻止系统自动睡眠；任务全部结束/暂停后恢复
        static void UpdateKeepAwake(bool on)
        {
            if (on == keepingAwake) return;
            keepingAwake = on;
            try { SetThreadExecutionState(on ? 0x80000001u : 0x80000000u); } catch { }
        }

        // 重试所有失败任务
        public static int RetryFailed()
        {
            int n = 0;
            foreach (DmTask t in DmData.Tasks)
                if (t.Status == "error") { t.Status = "queued"; t.Message = ""; t.AutoPaused = false; n++; }
            if (n > 0) { DmData.Save(); Pump(); Notify(); }
            return n;
        }

        // 全局令牌桶限速；所有分片共用一份配额
        public static void Throttle(int bytes)
        {
            int limit = DmData.LimitKBs;
            if (limit <= 0) return;
            double cap = limit * 1024.0;
            lock (sync)
            {
                long now = Environment.TickCount;
                double add = (now - lastFill) / 1000.0 * cap;
                if (add > 0) { tokens = Math.Min(cap, tokens + add); lastFill = now; }
                while (tokens < bytes)
                {
                    Monitor.Wait(sync, 20);
                    now = Environment.TickCount;
                    add = (now - lastFill) / 1000.0 * cap;
                    if (add > 0) { tokens = Math.Min(cap, tokens + add); lastFill = now; }
                }
                tokens -= bytes;
                Monitor.PulseAll(sync);
            }
        }

        static void WorkerDone(string id)
        {
            lock (sync) active.Remove(id);
            Notify();
        }

        // 单个任务的下载过程
        class DmWorker
        {
            DmTask t;
            volatile bool stop = false;
            bool saveParts = true;
            long[] partDone;
            int parts = 1;
            long total = 0;
            object fileLock = new object();
            volatile bool fatalError = false;
            volatile string lastError = "";
            const int PartMaxRetries = 6;
            const int ExtraPartRounds = 2;

            public DmWorker(DmTask task) { t = task; }

            public void Stop(bool keep)
            {
                stop = true;
                saveParts = keep;
            }

            public void Run()
            {
                try { DoRun(); }
                catch (Exception ex)
                {
                    t.EndTiming();
                    if (saveParts)
                    {
                        t.Status = "error";
                        t.Message = ex.Message;
                    }
                    DmData.Save();
                }
                finally { WorkerDone(t.Id); }
            }

            void DoRun()
            {
                DmData.EnsureDirs();
                ConfigureHttpNet();
                HttpWebRequest probe = Req(t.Url);
                probe.Method = "HEAD";
                bool rangeOk = false;
                string dispName = "";
                Uri finalUri = null;
                try
                {
                    using (HttpWebResponse r = (HttpWebResponse)probe.GetResponse())
                    {
                        total = r.ContentLength;
                        rangeOk = r.Headers[HttpResponseHeader.AcceptRanges] == "bytes" && total > 0;
                        dispName = NameFromDisposition(r.Headers["Content-Disposition"]);
                        finalUri = r.ResponseUri;
                    }
                }
                catch { }

                if (!rangeOk)
                {
                    // HEAD 不可用时用一次 Range 探测
                    try
                    {
                        HttpWebRequest g = Req(t.Url);
                        g.AddRange(0, 0);
                        using (HttpWebResponse r = (HttpWebResponse)g.GetResponse())
                        {
                            string cr = r.Headers[HttpResponseHeader.ContentRange];
                            if (!string.IsNullOrEmpty(cr))
                            {
                                int slash = cr.LastIndexOf('/');
                                if (slash > 0) { long x; if (long.TryParse(cr.Substring(slash + 1), out x) && x > 0) { total = x; rangeOk = true; } }
                            }
                            if (total <= 0) total = r.ContentLength;
                            if (dispName == "") dispName = NameFromDisposition(r.Headers["Content-Disposition"]);
                            if (finalUri == null) finalUri = r.ResponseUri;
                        }
                    }
                    catch { }
                }

                if (total > 0) t.Size = total;
                // 服务器给了文件名且推断出的名字没有扩展名时，采用服务器的文件名
                if (dispName != "" && t.FileName.IndexOf('.') < 0) { t.FileName = dispName; t.Category = DmCat.Of(dispName); }
                // 302 跳转后的最终地址常带真实文件名（如 commdownload → WeCom_5.0.16.6016.exe），补全无扩展名的任务名并迁移临时文件
                else if (t.FileName.IndexOf('.') < 0)
                {
                    string finalName = NameFromUri(finalUri);
                    if (finalName.IndexOf('.') >= 0)
                    {
                        string oldFileName = t.FileName, oldCategory = t.Category;
                        string oldTemp = t.TempPath;
                        t.FileName = finalName;
                        t.Category = DmCat.Of(finalName);
                        string newTemp = t.TempPath;
                        if (!string.Equals(oldTemp, newTemp, StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                if (File.Exists(oldTemp))
                                {
                                    Directory.CreateDirectory(t.Dir);
                                    if (!File.Exists(newTemp)) File.Move(oldTemp, newTemp);
                                    else { try { File.Delete(oldTemp); } catch { } }
                                }
                            }
                            catch
                            {
                                t.FileName = oldFileName;
                                t.Category = oldCategory;
                                finalName = "";
                            }
                        }
                    }
                }

                // 直接使用 302 后的最终地址：每个分片不再重复跳转，且按最终主机应用 64 连接上限
                string downloadUrl = t.Url;
                if (finalUri != null && (finalUri.Scheme == Uri.UriSchemeHttp || finalUri.Scheme == Uri.UriSchemeHttps))
                {
                    try { ServicePointManager.FindServicePoint(finalUri).ConnectionLimit = 64; } catch { }
                    string fu = finalUri.AbsoluteUri;
                    if (!string.IsNullOrEmpty(fu)) downloadUrl = fu;
                }

                DmData.EnsureDirs();
                string target = t.FullPath;

                // 目标文件已存在且大小与服务器一致（同名任务已完成，或之前下载的成品还在）：
                // 直接视为已完成，不再重复下载，也不会覆盖正在被其他程序使用的成品。
                if (total > 0)
                {
                    try
                    {
                        FileInfo finfo = new FileInfo(target);
                        if (finfo.Exists && finfo.Length == total)
                        {
                            t.Size = total;
                            t.Done = total;
                            t.EndTiming();
                            t.Status = "done";
                            t.Message = "";
                            if (string.IsNullOrEmpty(t.Finished)) t.Finished = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                            t.Parts = "";
                            t.Speed = 0;
                            DmData.Save();
                            return;
                        }
                    }
                    catch { }
                }

                parts = (rangeOk && total > 64 * 1024) ? Math.Max(1, Math.Min(32, t.Connections)) : 1;
                partDone = new long[parts];

                // 临时文件按任务独立命名（FullPath + "." + Id + ".ggwdl"）；旧版本遗留的共享 .ggwdl 在安全条件下接管
                string temp = t.TempPath;
                string legacyTemp = t.LegacyTempPath;
                if (!File.Exists(temp) && !string.Equals(temp, legacyTemp, StringComparison.OrdinalIgnoreCase) && File.Exists(legacyTemp))
                {
                    try
                    {
                        FileInfo lf = new FileInfo(legacyTemp);
                        // 旧版 AddRange(int) 对 >2GB 的分片会截断偏移，遗留的大文件进度不可信，不接管
                        bool lenOk = total > 0 && total <= int.MaxValue && lf.Length == total;
                        if (lenOk && t.Done > 0) File.Move(legacyTemp, temp);
                    }
                    catch { }
                }

                bool tempOk = false;
                long tempLen = 0;
                try { if (File.Exists(temp)) { tempLen = new FileInfo(temp).Length; tempOk = total <= 0 || tempLen == total; } }
                catch { }
                if (!tempOk)
                {
                    try
                    {
                        using (FileStream fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                            if (total > 0) fs.SetLength(total);
                        tempLen = total > 0 ? total : 0;
                    }
                    catch (Exception ex) { throw new Exception("无法创建下载文件：" + ex.Message); }
                    // 临时文件不存在或长度不符：旧分片进度已失效，必须从零开始（否则会跳过没写入的区间，产出损坏文件）
                    t.Parts = "";
                    t.Done = 0;
                }

                string[] saved = tempOk ? (t.Parts ?? "").Split(',') : new string[0];
                long sum = 0;
                for (int i = 0; i < parts; i++)
                {
                    long v = 0;
                    if (i < saved.Length) long.TryParse(saved[i], out v);
                    if (v < 0) v = 0;
                    partDone[i] = v;
                    sum += partDone[i];
                }
                // 临时文件已是完整长度且任务记录为已下完（上次 100% 但改名为成品时被占用报错）：直接进入保存，不重新下载
                if (total > 0 && tempOk && tempLen == total && sum <= 0 && t.Done >= total)
                {
                    long step0 = parts > 1 ? total / parts : total;
                    for (int i = 0; i < parts; i++) partDone[i] = (i == parts - 1) ? total - step0 * (parts - 1) : step0;
                    sum = total;
                }
                if (parts > 1 && sum > 0) { t.Done = total > 0 ? Math.Min(total, sum) : sum; t.SpeedBase = t.Done; }
                else if (parts == 1)
                {
                    if (sum <= 0 && tempOk && t.Done > 0) { partDone[0] = total > 0 ? Math.Min(total, t.Done) : t.Done; sum = partDone[0]; }
                    t.Done = partDone[0]; t.SpeedBase = t.Done;
                }
                else { t.Done = 0; t.SpeedBase = 0; }

                // 分片下载自带重试；如果一轮结束后仍有分片缺失（比如启动瞬间网络不稳定），自动补下剩余分片，不再直接显示出错
                long got = 0;
                for (int round = 0; round <= ExtraPartRounds; round++)
                {
                    if (round > 0)
                    {
                        if (stop) return;
                        int wait = 1500 * round;
                        int slept = 0;
                        while (!stop && slept < wait) { Thread.Sleep(100); slept += 100; }
                        if (stop) return;
                    }
                    Thread[] ths = new Thread[parts];
                    for (int i = 0; i < parts; i++)
                    {
                        int idx = i;
                        ths[i] = new Thread(delegate() { Part(idx, temp, downloadUrl); });
                        ths[i].IsBackground = true;
                        ths[i].Start();
                    }
                    foreach (Thread th in ths) if (th != null) th.Join();

                    SaveParts();
                    if (stop) return;

                    got = 0;
                    foreach (long v in partDone) got += v;
                    if (total <= 0 || got >= total) break;
                    if (fatalError) break;
                    if (round < ExtraPartRounds)
                    {
                        t.Message = "部分分片未完成，正在自动重试（" + (round + 1) + "/" + ExtraPartRounds + "）...";
                        DmData.Save();
                    }
                }
                // 探测失败（HEAD 与 Range 都拿不到长度）且一个字节都没收到时，不能把 0 字节文件当成下载完成
                if (got <= 0)
                {
                    t.EndTiming();
                    t.Status = "error";
                    t.Message = !string.IsNullOrEmpty(lastError) ? lastError
                        : (string.IsNullOrEmpty(t.Message) ? I18n.T("dmNetFail") : t.Message);
                    DmData.Save();
                    return;
                }
                if (total > 0 && got < total)
                {
                    t.EndTiming();
                    t.Status = "error";
                    t.Message = string.IsNullOrEmpty(lastError) ? "数据不完整，可继续下载补齐"
                        : "数据不完整，可继续下载补齐（" + lastError + "）";
                    DmData.Save();
                    return;
                }

                try
                {
                    int tries = 0;
                    while (true)
                    {
                        try
                        {
                            if (File.Exists(target)) File.Delete(target);
                            File.Move(temp, target);
                            break;
                        }
                        catch (Exception ex)
                        {
                            tries++;
                            bool retryable = (ex is IOException || ex is UnauthorizedAccessException) && tries < 20;
                            if (!retryable) throw;
                            // 大文件刚写完常被杀毒软件/索引服务或同名任务短暂占用：等待 1 秒后重试改名，不重新下载数据
                            Thread.Sleep(1000);
                        }
                    }
                    t.Size = total > 0 ? total : got;
                    t.Done = t.Size;
                    t.EndTiming();
                    t.Status = "done";
                    t.Message = "";
                    t.Finished = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    t.Parts = "";
                    t.Speed = 0;
                    DmData.Save();
                }
                catch (Exception ex) { throw new Exception("下载已完成，但保存文件失败（文件可能被其他程序占用）：" + ex.Message + "；请关闭占用它的程序后点「继续」重试保存"); }
            }

            static bool IsRetryableHttpError(Exception ex)
            {
                WebException we = ex as WebException;
                if (we == null) return ex is IOException || ex is SocketException || ex is TimeoutException;
                if (we.Status == WebExceptionStatus.ProtocolError)
                {
                    HttpWebResponse resp = we.Response as HttpWebResponse;
                    if (resp != null)
                    {
                        int code = (int)resp.StatusCode;
                        // 超时、限流、服务端临时错误可重试；400/401/403/404/416 等永久错误不自动重试
                        return code == 408 || code == 429 || code >= 500;
                    }
                }
                if (we.Status == WebExceptionStatus.TrustFailure || we.Status == WebExceptionStatus.SecureChannelFailure) return false;
                return true;
            }

            void Part(int idx, string temp, string url)
            {
                long start = 0, end = total > 0 ? total - 1 : 0;
                if (parts > 1 && total > 0)
                {
                    long step = total / parts;
                    start = idx * step;
                    end = (idx == parts - 1) ? total - 1 : (start + step - 1);
                    if (start > end) start = end;
                }
                long pos = start + partDone[idx];
                if (total > 0 && pos > end) return;
                if (stop) return;

                FileStream fs = null;
                try
                {
                    fs = new FileStream(temp, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                    int attempts = 0;
                    while (!stop)
                    {
                        string err = "";
                        bool retryable = true;
                        try
                        {
                            HttpWebRequest rq = Req(url);
                            bool askedRange = parts > 1 || pos > 0;
                            if (askedRange)
                            {
                                long to = total > 0 ? end : pos + 1024 * 1024 - 1;
                                SetByteRange(rq, pos, to);
                            }
                            using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
                            using (Stream st = rs.GetResponseStream())
                            {
                                // 请求了分片范围但服务器返回 200 全量内容：从偏移写入会错位，不能当成成功
                                if (askedRange && total > 0 && (int)rs.StatusCode != 206)
                                {
                                    fatalError = true;
                                    err = "分片 " + (idx + 1) + "：服务器不支持断点续传（HTTP " + (int)rs.StatusCode + "）";
                                    lastError = err;
                                    if (!stop) t.Message = err;
                                    return;
                                }
                                byte[] buf = new byte[64 * 1024];
                                int n;
                                while (!stop && (n = st.Read(buf, 0, buf.Length)) > 0)
                                {
                                    if (total > 0 && pos + n - 1 > end) n = (int)(end - pos + 1);
                                    if (n <= 0) break;
                                    Throttle(n);
                                    lock (fileLock)
                                    {
                                        fs.Seek(pos, SeekOrigin.Begin);
                                        fs.Write(buf, 0, n);
                                    }
                                    partDone[idx] += n;
                                    Interlocked.Add(ref t.Done, n);
                                    pos += n;
                                    if (total > 0 && pos > end) break;
                                }
                            }
                            if (stop) return;
                            if (total > 0 && pos <= end)
                            {
                                // 连接提前断开/读到 EOF 但分片还没收满，从当前 pos 继续自动重试
                                err = "分片 " + (idx + 1) + "：连接提前结束";
                                retryable = true;
                            }
                            else
                            {
                                return;
                            }
                        }
                        catch (Exception ex)
                        {
                            if (stop) return;
                            retryable = IsRetryableHttpError(ex);
                            err = "分片 " + (idx + 1) + "：" + ex.Message;
                            if (!retryable)
                            {
                                fatalError = true;
                                lastError = err;
                                t.Message = err;
                                return;
                            }
                        }

                        attempts++;
                        if (attempts > PartMaxRetries)
                        {
                            lastError = err;
                            if (!stop) t.Message = err;
                            return;
                        }
                        if (!stop)
                        {
                            t.Message = "分片 " + (idx + 1) + "下载中断，正在自动重试（" + attempts + "/" + PartMaxRetries + "）...";
                            int wait = Math.Min(4000, 800 * attempts);
                            int slept = 0;
                            while (!stop && slept < wait) { Thread.Sleep(100); slept += 100; }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!stop) { lastError = "分片 " + (idx + 1) + "：" + ex.Message; t.Message = lastError; }
                }
                finally { if (fs != null) { try { fs.Flush(); } catch { } fs.Close(); } }
            }

            void SaveParts()
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < partDone.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(partDone[i]);
                }
                t.Parts = sb.ToString();
                t.Done = 0;
                foreach (long v in partDone) t.Done += v;
                t.SpeedBase = t.Done;
                if (stop && saveParts)
                {
                    t.EndTiming();
                    t.Status = "paused";
                    t.Message = "";
                }
                DmData.Save();
            }

            // .NET 2.0/3.5 的 HttpWebRequest.AddRange 只有 int 重载：偏移超过 2GB 会被错误地钳到 int.MaxValue-1，
            // 导致大文件后半段分片请求到错误区间、下载 100% 但内容损坏。这里通过反射临时把内部请求头集合切到
            // 非受限模式，写入 64 位 Range 头（框架自动重定向时会保留该头）。
            static void SetByteRange(HttpWebRequest rq, long from, long to)
            {
                try
                {
                    FieldInfo hf = typeof(HttpWebRequest).GetField("_HttpRequestHeaders", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (hf == null) throw new NotSupportedException("未找到内部请求头字段");
                    object hc = hf.GetValue(rq);
                    FieldInfo tf = hc.GetType().GetField("m_Type", BindingFlags.Instance | BindingFlags.NonPublic);
                    object old = null;
                    if (tf != null) { old = tf.GetValue(hc); tf.SetValue(hc, Enum.ToObject(tf.FieldType, 0)); }
                    try { ((WebHeaderCollection)hc).Add("Range", "bytes=" + from + "-" + to); }
                    finally { if (tf != null) tf.SetValue(hc, old); }
                }
                catch (Exception ex) { throw new Exception("设置分片范围失败：" + ex.Message); }
            }

            HttpWebRequest Req(string url)
            {
                ConfigureHttpNet();
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
                r.UserAgent = string.IsNullOrEmpty(t.UserAgent) ? "Mozilla/5.0 (Windows NT; GeGeWu Downloader)" : t.UserAgent;
                if (!string.IsNullOrEmpty(t.Referer)) { try { r.Referer = t.Referer; } catch { } }
                if (!string.IsNullOrEmpty(t.CookieHeader)) { try { r.Headers["Cookie"] = t.CookieHeader; } catch { } }
                r.Timeout = 20000;
                r.ReadWriteTimeout = 30000;
                r.AllowAutoRedirect = true;
                r.KeepAlive = true;
                r.ServicePoint.ConnectionLimit = 64;
                return r;
            }

            // 从 302 最终 URI 的路径里取文件名（取不到返回空串）
            static string NameFromUri(Uri u)
            {
                if (u == null) return "";
                try
                {
                    string p = Uri.UnescapeDataString(u.AbsolutePath ?? "");
                    string s = Path.GetFileName(p);
                    if (string.IsNullOrEmpty(s)) return "";
                    foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
                    return s.Trim().TrimEnd('.');
                }
                catch { return ""; }
            }

            // 从 Content-Disposition 里取 filename / filename*，取不到返回空串
            static string NameFromDisposition(string h)
            {
                if (string.IsNullOrEmpty(h)) return "";
                try
                {
                    string s = h;
                    string raw = "";
                    int p = s.IndexOf("filename*=", StringComparison.OrdinalIgnoreCase);
                    if (p >= 0)
                    {
                        raw = s.Substring(p + 10).Trim();
                        int sc = raw.IndexOf(';'); if (sc > 0) raw = raw.Substring(0, sc);
                        raw = raw.Trim();
                        if (raw.Length > 0 && raw[0] == '"') { int q = raw.IndexOf('"', 1); if (q > 0) raw = raw.Substring(1, q - 1); }
                        int sep = raw.IndexOf("''"); if (sep >= 0) raw = raw.Substring(sep + 2);
                        raw = Uri.UnescapeDataString(raw);
                    }
                    else
                    {
                        p = s.IndexOf("filename=", StringComparison.OrdinalIgnoreCase);
                        if (p < 0) return "";
                        raw = s.Substring(p + 9).Trim();
                        if (raw.Length > 0 && raw[0] == '"') { int q = raw.IndexOf('"', 1); if (q > 0) raw = raw.Substring(1, q - 1); }
                        else { int sc = raw.IndexOf(';'); if (sc > 0) raw = raw.Substring(0, sc); }
                        raw = Uri.UnescapeDataString(raw.Trim());
                    }
                    foreach (char c in Path.GetInvalidFileNameChars()) raw = raw.Replace(c, '_');
                    return raw.Trim().TrimEnd('.');
                }
                catch { return ""; }
            }
        }
    }

    // ---------------------------------------------------------------- 分类栏（自绘）
    class DmTree : Control
    {
        public string FilterKey = "all";
        public event DmChangedHandler SelectedChanged;
        string[] group1 = { "all", "unfinished", "finished", "queue" };

        public DmTree()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint, true);
            BackColor = Theme.FieldBg;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int y = Dpi.S(34);
            foreach (string k in group1)
            {
                if (e.Y >= y && e.Y < y + Dpi.S(30)) { Select(k); return; }
                y += Dpi.S(30);
            }
            y += Dpi.S(30);
            for (int i = 0; i < DmCat.Keys.Length; i++)
            {
                if (e.Y >= y && e.Y < y + Dpi.S(30)) { Select("cat:" + DmCat.Keys[i]); return; }
                y += Dpi.S(30);
            }
            base.OnMouseDown(e);
        }

        void Select(string k)
        {
            if (FilterKey == k) return;
            FilterKey = k;
            Invalidate();
            if (SelectedChanged != null) SelectedChanged();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Font gf = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold))
            using (SolidBrush gb = new SolidBrush(Theme.Hint))
                g.DrawString(I18n.T("dmTreeTitle"), gf, gb, Dpi.S(14), Dpi.S(10));

            int y = Dpi.S(34);
            string[] group1Names = { I18n.T("dmTreeAll"), I18n.T("dmTreeIncomplete"), I18n.T("dmTreeCompleted"), I18n.T("dmTreeQueue") };
            using (Font nf = new Font("Microsoft YaHei", 9.5f))
            using (Font bf = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
            {
                for (int i = 0; i < group1.Length; i++) y = Row(g, y, group1[i], group1Names[i], nf, bf, Theme.Accent);
                y += Dpi.S(8);
                using (Font gf = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold))
                using (SolidBrush gb = new SolidBrush(Theme.Hint))
                    g.DrawString(I18n.T("dmTreeType"), gf, gb, Dpi.S(14), y + Dpi.S(4));
                y += Dpi.S(22);
                for (int i = 0; i < DmCat.Keys.Length; i++)
                    y = Row(g, y, "cat:" + DmCat.Keys[i], DmCat.Label(DmCat.Keys[i]), nf, bf, DmCat.ColorOf(DmCat.Keys[i]));
            }
            using (Pen p = new Pen(Theme.Border, 1)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
        }

        int Row(Graphics g, int y, string key, string name, Font nf, Font bf, Color dot)
        {
            int h = Dpi.S(30);
            bool on = FilterKey == key;
            if (on)
            {
                using (SolidBrush b = new SolidBrush(Theme.AccentLight)) g.FillRectangle(b, Dpi.S(6), y, Width - Dpi.S(14), h - Dpi.S(2));
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, Dpi.S(6), y, Dpi.S(3), h - Dpi.S(2));
            }
            using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, Dpi.S(16), y + Dpi.S(11), Dpi.S(8), Dpi.S(8));
            using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Text))
                g.DrawString(name, on ? bf : nf, b, Dpi.S(32), y + Dpi.S(6));
            using (SolidBrush b = new SolidBrush(Theme.Hint))
            {
                string cnt = DmData.Count(key).ToString();
                g.DrawString(cnt, nf, b, Width - Dpi.S(34), y + Dpi.S(6));
            }
            return y + h;
        }
    }

    // ---------------------------------------------------------------- 任务列表（自绘）
    class DmList : Control
    {
        public string Filter = "all";
        public int Selected = -1;
        public event DmChangedHandler SelectionChanged;
        public event DmChangedHandler DoubleClickRow;
        const int RowH = 52;
        List<DmTask> shown = new List<DmTask>();
        HashSet<string> selectedIds = new HashSet<string>();
        string primaryId = "";
        string anchorId = "";
        ToolTip tip = new ToolTip();
        string lastTip = "";

        public DmList()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint, true);
            BackColor = Theme.FieldBg;
            tip.AutoPopDelay = 20000;
            tip.InitialDelay = 350;
            tip.ReshowDelay = 150;
            tip.ShowAlways = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            DmTask t = Hit(e.Y);
            string s = "";
            if (t != null && t.Status == "error")
            {
                string m = DmMessages.Friendly(t.Kind, t.Message, t.Done > 0);
                m = m.Replace(" " + DmMessages.ThunderAdvice, "\r\n" + DmMessages.ThunderAdvice);
                if (!string.IsNullOrEmpty(m)) s = t.FileName + "\r\n" + m;
            }
            if (s != lastTip)
            {
                lastTip = s;
                try { tip.SetToolTip(this, s); } catch { }
            }
        }

        public List<DmTask> Shown { get { return shown; } }

        public DmTask Hit(int y)
        {
            int i = IndexOfY(y);
            return (i >= 0 && i < shown.Count) ? shown[i] : null;
        }

        public int IndexOfY(int y)
        {
            return (y - Dpi.S(30)) / Dpi.S(RowH);
        }

        public int SelectedCount { get { return selectedIds.Count; } }

        public bool IsSelectedTask(DmTask t)
        {
            return t != null && selectedIds.Contains(t.Id);
        }

        public bool IsRowSelected(int i)
        {
            return i >= 0 && i < shown.Count && selectedIds.Contains(shown[i].Id);
        }

        public List<DmTask> SelectedTasks()
        {
            List<DmTask> r = new List<DmTask>();
            foreach (DmTask t in shown) if (selectedIds.Contains(t.Id)) r.Add(t);
            return r;
        }

        public void ClearSelection()
        {
            selectedIds.Clear();
            Selected = -1;
            primaryId = "";
            anchorId = "";
        }

        void SelectOnly(int i)
        {
            selectedIds.Clear();
            if (i >= 0 && i < shown.Count)
            {
                selectedIds.Add(shown[i].Id);
                Selected = i;
                primaryId = shown[i].Id;
                anchorId = primaryId;
            }
            else
            {
                Selected = -1;
                primaryId = "";
                anchorId = "";
            }
        }

        void ToggleRow(int i)
        {
            if (i < 0 || i >= shown.Count) return;
            string id = shown[i].Id;
            if (selectedIds.Contains(id)) selectedIds.Remove(id);
            else selectedIds.Add(id);
            anchorId = id;
            SyncPrimary(true);
        }

        void SelectRangeTo(int i)
        {
            if (i < 0 || i >= shown.Count) return;
            int a = 0;
            if (!string.IsNullOrEmpty(anchorId))
                for (int k = 0; k < shown.Count; k++) if (shown[k].Id == anchorId) { a = k; break; }
            int lo = Math.Min(a, i), hi = Math.Max(a, i);
            selectedIds.Clear();
            for (int k = lo; k <= hi; k++) selectedIds.Add(shown[k].Id);
            Selected = i;
            primaryId = shown[i].Id;
            if (string.IsNullOrEmpty(anchorId)) anchorId = shown[a].Id;
        }

        void ToggleSelectAll()
        {
            bool all = shown.Count > 0;
            foreach (DmTask t in shown) if (!selectedIds.Contains(t.Id)) { all = false; break; }
            if (all) { ClearSelection(); return; }
            selectedIds.Clear();
            foreach (DmTask t in shown) selectedIds.Add(t.Id);
            if (shown.Count > 0)
            {
                Selected = 0;
                primaryId = shown[0].Id;
                anchorId = primaryId;
            }
        }

        // 让主选中行始终落在当前选中集合内；keepIfPossible 时保留当前主行
        void SyncPrimary(bool keepIfPossible)
        {
            if (keepIfPossible && !string.IsNullOrEmpty(primaryId))
            {
                for (int k = 0; k < shown.Count; k++)
                    if (shown[k].Id == primaryId && selectedIds.Contains(primaryId)) { Selected = k; return; }
            }
            Selected = -1;
            primaryId = "";
            for (int k = 0; k < shown.Count; k++)
                if (selectedIds.Contains(shown[k].Id)) { Selected = k; primaryId = shown[k].Id; break; }
        }

        // 右键菜单命中：若点在未选中行上则只选它；点在已选中的多选集合内则保留多选
        public void PrepareContext(int i)
        {
            if (i < 0 || i >= shown.Count) return;
            if (!selectedIds.Contains(shown[i].Id)) SelectOnly(i);
            else
            {
                Selected = i;
                primaryId = shown[i].Id;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int checkX = Dpi.S(9), checkSize = Dpi.S(15);
            // 表头全选框
            if (e.Y >= Dpi.S(4) && e.Y <= Dpi.S(28) && e.X >= checkX && e.X <= checkX + checkSize + Dpi.S(4))
            {
                ToggleSelectAll();
                Invalidate();
                if (SelectionChanged != null) SelectionChanged();
                return;
            }
            int i = IndexOfY(e.Y);
            bool inRow = i >= 0 && i < shown.Count;
            bool onCheck = inRow && e.X >= checkX && e.X <= checkX + checkSize + Dpi.S(6);
            bool ctrl = (ModifierKeys & Keys.Control) == Keys.Control;
            bool shift = (ModifierKeys & Keys.Shift) == Keys.Shift;
            if (!inRow) ClearSelection();
            else if (shift && !onCheck) SelectRangeTo(i);
            else if (ctrl || onCheck) ToggleRow(i);
            else SelectOnly(i);
            Invalidate();
            if (SelectionChanged != null) SelectionChanged();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.X > Dpi.S(30) && Selected >= 0 && DoubleClickRow != null) DoubleClickRow();
            base.OnMouseDoubleClick(e);
        }

        public void RefreshView()
        {
            shown.Clear();
            foreach (DmTask t in DmData.Tasks) if (DmData.Match(t, Filter)) shown.Add(t);
            // 按任务 Id 保留选中项：任务在列表顶部新增或从别处移除时不会串行
            HashSet<string> valid = new HashSet<string>();
            foreach (DmTask t in shown) valid.Add(t.Id);
            List<string> stale = new List<string>();
            foreach (string id in selectedIds) if (!valid.Contains(id)) stale.Add(id);
            foreach (string id in stale) selectedIds.Remove(id);
            if (selectedIds.Count == 0) { Selected = -1; primaryId = ""; anchorId = ""; }
            else
            {
                Selected = -1;
                if (!string.IsNullOrEmpty(primaryId))
                    for (int k = 0; k < shown.Count; k++)
                        if (shown[k].Id == primaryId) { Selected = k; break; }
                if (Selected < 0) SyncPrimary(false);
                if (!string.IsNullOrEmpty(anchorId) && !valid.Contains(anchorId)) anchorId = primaryId;
            }
            int h = Math.Max(Height, shown.Count * Dpi.S(RowH) + Dpi.S(4));
            if (Height != h) Height = h;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            int W = Width, rh = Dpi.S(RowH);
            // 右侧四列按内容宽度从右向左排：状态/速度、均速/用时、剩余、添加时间（最后一列补上标题并与值右对齐）
            int dateW = Dpi.S(74), etaW = Dpi.S(52), avgW = Dpi.S(66), statusW = Dpi.S(66);
            int dateX = W - Dpi.S(8) - dateW;
            int etaX = dateX - Dpi.S(4) - etaW;
            int avgX = etaX - Dpi.S(2) - avgW;
            int statusX = avgX - Dpi.S(2) - statusW;
            int sizeX = (int)(W * 0.30);
            int progX = sizeX + Dpi.S(58);
            int checkX = Dpi.S(9), checkSize = Dpi.S(15);
            int dotX = Dpi.S(34);
            int nameX = Dpi.S(50);
            int[] cx = { dotX, sizeX, progX, statusX, avgX, etaX };

            using (Font hf = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold))
            using (SolidBrush hb = new SolidBrush(Theme.Hint))
            using (Pen line = new Pen(Theme.Border, 1))
            {
                int selCount = 0;
                foreach (DmTask t in shown) if (selectedIds.Contains(t.Id)) selCount++;
                DrawCheckBox(g, checkX, Dpi.S(7), checkSize, shown.Count > 0 && selCount == shown.Count, selCount > 0 && selCount < shown.Count);
                string[] heads = { I18n.T("dmHeadName"), I18n.T("dmHeadSize"), I18n.T("dmHeadProgress"), I18n.T("dmHeadStatus"), I18n.T("dmHeadAvgTime"), I18n.T("dmHeadEta") };
                g.DrawString(heads[0], hf, hb, nameX, Dpi.S(8));
                for (int hi = 1; hi < heads.Length; hi++)
                    g.DrawString(heads[hi], hf, hb, cx[hi] + (hi >= 4 ? Dpi.S(2) : 0), Dpi.S(8));
                using (StringFormat ra = new StringFormat())
                {
                    ra.Alignment = StringAlignment.Far;
                    ra.Trimming = StringTrimming.EllipsisCharacter;
                    ra.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(I18n.T("dmHeadAdded"), hf, hb, new RectangleF(dateX, Dpi.S(8), dateW, Dpi.S(20)), ra);
                }
                g.DrawLine(line, 0, Dpi.S(28), W, Dpi.S(28));
            }

            using (Font nf = new Font("Microsoft YaHei", 9.5f))
            using (Font bf = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
            using (Font sf = new Font("Microsoft YaHei", 8.5f))
            using (Font af = new Font("Microsoft YaHei", 8f))
            {
                for (int i = 0; i < shown.Count; i++)
                {
                    DmTask t = shown[i];
                    int y = Dpi.S(30) + i * rh;
                    if (y > e.ClipRectangle.Bottom) break;
                    bool rowSel = selectedIds.Contains(t.Id);
                    bool rowPrimary = i == Selected;
                    if (rowSel)
                    {
                        using (SolidBrush b = new SolidBrush(Theme.AccentLight)) g.FillRectangle(b, 0, y, W, rh - Dpi.S(2));
                        using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, y, Dpi.S(3), rh - Dpi.S(2));
                    }
                    else using (Pen p = new Pen(Theme.Border, 1)) g.DrawLine(p, 0, y + rh - Dpi.S(2), W, y + rh - Dpi.S(2));

                    DrawCheckBox(g, checkX, y + (rh - Dpi.S(2) - checkSize) / 2, checkSize, rowSel, false);
                    Color cc = DmCat.ColorOf(t.Category);
                    using (SolidBrush b = new SolidBrush(cc)) g.FillEllipse(b, cx[0] + Dpi.S(2), y + Dpi.S(14), Dpi.S(9), Dpi.S(9));
                    using (SolidBrush b = new SolidBrush(rowPrimary ? Theme.Accent : Theme.Text))
                    using (StringFormat ell = new StringFormat(StringFormatFlags.NoWrap))
                    {
                        ell.Trimming = StringTrimming.EllipsisCharacter;
                        int nameW = Math.Max(Dpi.S(40), cx[1] - nameX - Dpi.S(6));
                        g.DrawString(t.FileName, bf, b, new RectangleF(nameX, y + Dpi.S(6), nameW, Dpi.S(20)), ell);
                    }
                    bool isError = t.Status == "error";
                    string subText = isError
                        ? DmMessages.Friendly(t.Kind, t.Message, t.Done > 0)
                        : Host(t.Url) + (t.Desc == "" ? "" : " · " + t.Desc);
                    using (SolidBrush b = new SolidBrush(isError ? Color.FromArgb(224, 86, 86) : Theme.Hint))
                    using (StringFormat ell = new StringFormat(StringFormatFlags.NoWrap))
                    {
                        ell.Trimming = StringTrimming.EllipsisCharacter;
                        int nameW = Math.Max(Dpi.S(40), cx[1] - nameX - Dpi.S(6));
                        g.DrawString(subText, sf, b, new RectangleF(nameX, y + Dpi.S(27), nameW, Dpi.S(18)), ell);
                    }

                    using (SolidBrush b = new SolidBrush(Theme.Text))
                        g.DrawString(SizeText(t.Size), nf, b, cx[1], y + Dpi.S(14));

                    int barW = cx[3] - cx[2] - Dpi.S(14);
                    int barY = y + Dpi.S(16);
                    Rectangle bar = new Rectangle(cx[2], barY, barW, Dpi.S(8));
                    using (GraphicsPath p = BubblePanel.RoundRect(bar, Dpi.S(4)))
                    using (SolidBrush b = new SolidBrush(Theme.Light ? Color.FromArgb(230, 232, 237) : Color.FromArgb(54, 59, 70))) g.FillPath(b, p);
                    float pr = t.Size > 0 ? (float)Math.Max(0, Math.Min(1, t.Done / (double)t.Size)) : 0;
                    if (t.Status == "done") pr = 1;
                    if (pr > 0)
                    {
                        int fw = Math.Max(Dpi.S(4), (int)(barW * pr));
                        Rectangle fr = new Rectangle(cx[2], barY, fw, Dpi.S(8));
                        using (GraphicsPath p = BubblePanel.RoundRect(fr, Dpi.S(4)))
                        using (SolidBrush b = new SolidBrush(t.Status == "error" ? Color.FromArgb(232, 96, 96) : (t.Status == "paused" ? Theme.Hint : cc))) g.FillPath(b, p);
                    }
                    using (SolidBrush b = new SolidBrush(Theme.Hint))
                        g.DrawString(((int)(pr * 100)) + "% · " + SizeText(t.Done) + (t.Size > 0 ? " / " + SizeText(t.Size) : ""), sf, b, cx[2], y + Dpi.S(28));

                    using (SolidBrush b = new SolidBrush(t.Status == "error" ? Color.FromArgb(232, 96, 96) : (rowPrimary ? Theme.Accent : Theme.Text)))
                    {
                        string st = t.StatusText();
                        if (t.Running && t.Speed > 0)
                        {
                            g.DrawString(st, nf, b, cx[3], y + Dpi.S(7));
                            using (SolidBrush sb = new SolidBrush(Theme.Hint))
                                g.DrawString(SizeText((long)t.Speed) + "/s", sf, sb, cx[3], y + Dpi.S(28));
                        }
                        else g.DrawString(st, nf, b, cx[3], y + Dpi.S(14));
                    }
                    // 已完成任务：均速 = 计时区间内完成字节 / 有效下载时长；老版本无计时数据的记录显示 —
                    if (t.Status == "done" && t.TotalElapsedMs() > 0 && t.TimedBytes() > 0)
                    {
                        using (SolidBrush b = new SolidBrush(Theme.Text))
                            g.DrawString(AvgSpeedText(t), sf, b, cx[4] + Dpi.S(2), y + Dpi.S(7));
                        using (SolidBrush b = new SolidBrush(Theme.Hint))
                            g.DrawString(DurationText(t.TotalElapsedMs()), sf, b, cx[4] + Dpi.S(2), y + Dpi.S(28));
                    }
                    else
                    {
                        using (SolidBrush b = new SolidBrush(Theme.Hint))
                            g.DrawString("—", sf, b, cx[4] + Dpi.S(2), y + Dpi.S(15));
                    }
                    using (SolidBrush b = new SolidBrush(Theme.Hint))
                        g.DrawString(Eta(t), sf, b, cx[5] + Dpi.S(2), y + Dpi.S(15));
                    using (SolidBrush b = new SolidBrush(Theme.Hint))
                    using (StringFormat ra = new StringFormat())
                    {
                        ra.Alignment = StringAlignment.Far;
                        ra.Trimming = StringTrimming.EllipsisCharacter;
                        ra.FormatFlags = StringFormatFlags.NoWrap;
                        string dt = t.Added.Length > 10 ? t.Added.Substring(5) : t.Added;
                        // 按最后一列实际宽度决定是否省略时间部分（宽窗口/高 DPI 下显示完整的 MM-dd HH:mm）
                        if (dt.Length > 5 && g.MeasureString(dt, af).Width > dateW - Dpi.S(4)) dt = dt.Substring(0, 5);
                        g.DrawString(dt, af, b, new RectangleF(dateX, y + Dpi.S(16), dateW, Dpi.S(18)), ra);
                    }
                }
            }
            if (shown.Count == 0)
            {
                using (Font f = new Font("Microsoft YaHei", 10f))
                using (SolidBrush b = new SolidBrush(Theme.Hint))
                    g.DrawString(I18n.T("dmEmpty"), f, b, Dpi.S(24), Dpi.S(70));
            }
        }

        void DrawCheckBox(Graphics g, int x, int y, int size, bool on, bool partial)
        {
            Rectangle r = new Rectangle(x, y, size, size);
            using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(3)))
            {
                if (on || partial)
                    using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, p);
                else
                    using (SolidBrush b = new SolidBrush(Theme.FieldBg)) g.FillPath(b, p);
                using (Pen pen = new Pen(on || partial ? Theme.Accent : Theme.Border, 1)) g.DrawPath(pen, p);
            }
            using (Pen cp = new Pen(Color.White, Math.Max(1.6f, (float)Dpi.S(2))))
            {
                cp.StartCap = LineCap.Round;
                cp.EndCap = LineCap.Round;
                cp.LineJoin = LineJoin.Round;
                if (on)
                {
                    Point[] pts = {
                        new Point(x + size * 26 / 100, y + size * 52 / 100),
                        new Point(x + size * 43 / 100, y + size * 70 / 100),
                        new Point(x + size * 75 / 100, y + size * 30 / 100) };
                    g.DrawLines(cp, pts);
                }
                else if (partial)
                {
                    g.DrawLine(cp, x + size * 26 / 100, y + size * 50 / 100, x + size * 74 / 100, y + size * 50 / 100);
                }
            }
        }

        static string Host(string url)
        {
            if (url != null && url.StartsWith("ed2k://", StringComparison.OrdinalIgnoreCase)) return "eD2K";
            if (url != null && url.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase)) return "Magnet";
            try { return new Uri(url).Host; } catch { return I18n.T("dmLibLocal"); }
        }

        static string Eta(DmTask t)
        {
            if (t.Status == "done") return "—";
            if (!t.Running || t.Speed < 1024 || t.Size <= t.Done) return "—";
            long s = (long)((t.Size - t.Done) / t.Speed);
            string us = I18n.T("dmShortSec"), um = I18n.T("dmShortMin"), uh = I18n.T("dmShortHour");
            if (s < 60) return s + us;
            if (s < 3600) return (s / 60) + um;
            return (s / 3600) + uh + ((s % 3600) / 60) + um;
        }

        static string DurationText(long ms)
        {
            if (ms <= 0) return "—";
            string us = I18n.T("dmShortSec"), um = I18n.T("dmShortMin"), uh = I18n.T("dmShortHour");
            long sec = (long)Math.Round(ms / 1000.0);
            if (sec < 1) sec = 1;
            if (sec < 60) return sec + us;
            if (sec < 3600) return (sec / 60) + um + (sec % 60) + us;
            return (sec / 3600) + uh + ((sec % 3600) / 60) + um;
        }

        static string AvgSpeedText(DmTask t)
        {
            long ms = t.TotalElapsedMs();
            if (ms <= 0) return "—";
            double sec = ms / 1000.0;
            if (sec <= 0) return "—";
            double bps = t.TimedBytes() / sec;
            if (bps >= 1024.0 * 1024 * 1024) return (bps / (1024.0 * 1024 * 1024)).ToString("F2") + " GB/s";
            if (bps >= 1024.0 * 1024) return (bps / (1024.0 * 1024)).ToString("F1") + " MB/s";
            if (bps >= 1024.0) return (bps / 1024.0).ToString("F0") + " KB/s";
            return bps.ToString("F0") + " B/s";
        }

        public static string SizeText(long n)
        {
            if (n < 1024) return n + " B";
            if (n < 1024 * 1024) return (n / 1024.0).ToString("0.#") + " KB";
            if (n < 1024L * 1024 * 1024) return (n / (1024.0 * 1024)).ToString("0.#") + " MB";
            return (n / (1024.0 * 1024 * 1024)).ToString("0.##") + " GB";
        }
    }

    // ---------------------------------------------------------------- 主窗口
    class DmForm : Form
    {
        static DmForm current;
        DmTree tree;
        DmList list;
        Label status;
        ContextMenuStrip rowMenu;
        ToolStripMenuItem thunderItem;
        System.Windows.Forms.Timer uiTimer;
        DmChangedHandler engineHandler;

        public static DmForm Current { get { return current; } }
        public static bool IsOpen() { return current != null && !current.IsDisposed; }

        public static void Open()
        {
            if (!AppData.DmEnabled) return;
            if (IsOpen()) { current.Activate(); current.BringToFront(); return; }
            DmForm f = new DmForm();
            current = f;
            f.Show();
            f.Activate();
        }

        public static void CloseAll()
        {
            if (IsOpen()) { try { current.Close(); } catch { } }
            current = null;
        }

        public DmForm()
        {
            // 顶部标题条已绘制标题，标题栏只保留 logo
            Text = "";
            Icon = Ui.AppIcon();
            BackColor = Theme.WindowBg;
            Ui.ApplyDialogStyle(this);
            ForeColor = Theme.Text;
            Font = new Font("Microsoft YaHei", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = true; MaximizeBox = true;
            ClientSize = new Size(Dpi.S(860), Dpi.S(500));
            MinimumSize = new Size(Dpi.S(860), Dpi.S(430));

            // 支持把链接文本、.torrent 文件直接拖进面板添加任务
            AllowDrop = true;
            DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.UnicodeText) || e.Data.GetDataPresent(DataFormats.Text) || e.Data.GetDataPresent(DataFormats.FileDrop))
                    e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object s, DragEventArgs e)
            {
                try
                {
                    bool added = false;
                    string text = "";
                    if (e.Data.GetDataPresent(DataFormats.UnicodeText)) text = (string)e.Data.GetData(DataFormats.UnicodeText);
                    else if (e.Data.GetDataPresent(DataFormats.Text)) text = (string)e.Data.GetData(DataFormats.Text);
                    if (!string.IsNullOrEmpty(text))
                    {
                        foreach (string raw in text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string u = raw.Trim();
                            if (DmWebAdd.IsDownloadUrl(u) || (u.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(u)))
                            {
                                DmEngine.EnqueueExternal(u, "", I18n.T("dmFromDrag"));
                                added = true;
                            }
                        }
                    }
                    if (!added && e.Data.GetDataPresent(DataFormats.FileDrop))
                    {
                        string[] fs = (string[])e.Data.GetData(DataFormats.FileDrop);
                        if (fs != null)
                            foreach (string f in fs)
                                if (f.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(f))
                                {
                                    DmEngine.EnqueueExternal(f, "", I18n.T("dmFromDrag"));
                                    added = true;
                                }
                    }
                    if (added) list.RefreshView();
                }
                catch { }
            };

            // 标题条
            Panel top = new Panel();
            top.Height = Dpi.S(52);
            top.Dock = DockStyle.Top;
            top.BackColor = Theme.TopBar;
            top.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, 0, Dpi.S(4), top.Height);
                string ttl = I18n.T("pageDownload");
                using (Font f = new Font("Microsoft YaHei", 13f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Theme.Text)) g.DrawString(ttl, f, b, Dpi.S(18), Dpi.S(10));
                using (Font f = new Font("Microsoft YaHei", 13f, FontStyle.Bold))
                {
                    SizeF ts = g.MeasureString(ttl, f);
                    using (Font f2 = new Font("Microsoft YaHei", 8.5f))
                    using (SolidBrush b = new SolidBrush(Theme.Hint))
                        g.DrawString(I18n.T("dmTagline"), f2, b, Dpi.S(18) + ts.Width + Dpi.S(10), Dpi.S(19));
                }
                using (Pen p = new Pen(Theme.Border, 1)) g.DrawLine(p, 0, top.Height - 1, top.Width, top.Height - 1);
            };
            Controls.Add(top);

            // 工具条
            Panel bar = new Panel();
            bar.Height = Dpi.S(46);
            bar.Dock = DockStyle.Top;
            bar.BackColor = Theme.BarBg;
            bar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1)) e.Graphics.DrawLine(p, 0, bar.Height - 1, bar.Width, bar.Height - 1);
            };
            Controls.Add(bar);
            AddTools(bar);
            // 工具条按实际折行数自适应高度：中文仍单行（46），英文长文案折成两行
            bar.Height = _toolY + Dpi.S(39);

            // 状态栏
            Panel foot = new Panel();
            foot.Height = Dpi.S(26);
            foot.Dock = DockStyle.Bottom;
            foot.BackColor = Theme.BarBg;
            foot.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1)) e.Graphics.DrawLine(p, 0, 0, foot.Width, 0);
            };
            status = new Label();
            status.ForeColor = Theme.Hint;
            status.Font = new Font("Microsoft YaHei", 8.5f);
            status.AutoSize = true;
            status.Location = new Point(Dpi.S(12), Dpi.S(6));
            foot.Controls.Add(status);
            Controls.Add(foot);

            // 左分类 + 右列表
            Panel left = new Panel();
            left.Dock = DockStyle.Left;
            left.Width = Dpi.S(178);
            left.BackColor = Theme.FieldBg;
            Controls.Add(left);
            tree = new DmTree();
            tree.Dock = DockStyle.Fill;
            tree.SelectedChanged += delegate { list.Filter = tree.FilterKey; list.ClearSelection(); list.RefreshView(); };
            left.Controls.Add(tree);

            Panel right = new Panel();
            right.Dock = DockStyle.Fill;
            right.BackColor = Theme.FieldBg;
            right.AutoScroll = false;
            Controls.Add(right);
            list = new DmList();
            list.SetBounds(0, 0, right.ClientSize.Width, right.ClientSize.Height);
            list.SelectionChanged += delegate { UpdateStatus(); };
            list.DoubleClickRow += delegate { OpenFolder(); };
            right.Controls.Add(list);
            ThinScrollBar listBar = new ThinScrollBar();
            listBar.Visible = false;
            listBar.ValueChanged += delegate { list.Top = -listBar.Value; };
            right.Controls.Add(listBar);
            listBar.BringToFront();
            Action syncDmScroll = delegate
            {
                int vh = Math.Max(1, right.ClientSize.Height);
                int contentH = Math.Max(vh, list.Shown.Count * Dpi.S(52) + Dpi.S(4));
                if (list.Height != contentH) list.Height = contentH;
                listBar.SetBounds(right.ClientSize.Width - Dpi.S(16), Dpi.S(4), Dpi.S(16), Math.Max(1, vh - Dpi.S(8)));
                int keep = listBar.Value;
                listBar.LargeChange = vh;
                listBar.Maximum = Math.Max(1, contentH - 1);
                listBar.SetValueSilent(Math.Min(keep, listBar.MaxValue));
                listBar.Visible = listBar.MaxValue > 0;
                list.Top = -listBar.Value;
            };
            MouseEventHandler dmWheel = delegate(object s0, MouseEventArgs e0)
            {
                if (listBar.MaxValue <= 0) return;
                int step = Math.Max(Dpi.S(30), Dpi.S(52) * 2);
                listBar.Value = listBar.Value + (e0.Delta > 0 ? -step : step);
                list.Top = -listBar.Value;
            };
            right.MouseWheel += dmWheel;
            list.MouseWheel += dmWheel;
            right.Resize += delegate { list.Width = Math.Max(Dpi.S(560), right.ClientSize.Width); syncDmScroll(); };
            list.SizeChanged += delegate { syncDmScroll(); };

            rowMenu = new ContextMenuStrip();
            Ui.StyleMenu(rowMenu);
            rowMenu.Items.Add(new ToolStripMenuItem(I18n.T("dmMenuResume"), Ui.MenuIcon("mini"), delegate { Act("resume"); }));
            rowMenu.Items.Add(new ToolStripMenuItem(I18n.T("dmMenuPause"), Ui.MenuIcon("eye"), delegate { Act("pause"); }));
            rowMenu.Items.Add(new ToolStripMenuItem(I18n.T("dmMenuOpenFolder"), Ui.MenuIcon("folder"), delegate { OpenFolder(); }));
            rowMenu.Items.Add(new ToolStripMenuItem(I18n.T("dmMenuCopyLink"), Ui.MenuIcon("chat"), delegate { CopyLink(); }));
            thunderItem = new ToolStripMenuItem("推荐用迅雷下载（复制链接）", Ui.MenuIcon("mini"), delegate { RecommendThunder(); });
            rowMenu.Items.Add(thunderItem);
            rowMenu.Items.Add(new ToolStripMenuItem(I18n.T("dmMenuPickFiles"), Ui.MenuIcon("grid"), delegate { PickTorrentFiles(); }));
            rowMenu.Items.Add(new ToolStripMenuItem(I18n.T("dmMenuSendCs"), Ui.MenuIcon("chat"), delegate { SendTaskToFriend(); }));
            rowMenu.Items.Add(new ToolStripSeparator());
            rowMenu.Items.Add(new ToolStripMenuItem(I18n.T("dmMenuRemove"), Ui.MenuIcon("exit"), delegate { Act("remove"); }));
            rowMenu.Opening += delegate
            {
                DmTask t = CurrentTask();
                thunderItem.Visible = t != null && t.Status == "error" && (t.Kind == "bt" || t.Kind == "ed2k")
                    && !string.IsNullOrEmpty(t.Url) && !t.Url.StartsWith("torrent://", StringComparison.OrdinalIgnoreCase);
            };
            list.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right)
                {
                    DmTask t = list.Hit(e.Y);
                    if (t != null)
                    {
                        list.PrepareContext(list.IndexOfY(e.Y));
                        list.Invalidate();
                        rowMenu.Show(list, new Point(e.X, e.Y));
                    }
                }
            };

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 800;
            uiTimer.Tick += delegate
            {
                if (!IsDisposed) { list.RefreshView(); syncDmScroll(); UpdateStatus(); }
            };
            uiTimer.Start();
            engineHandler = delegate
            {
                if (IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke(new DmChangedHandler(delegate { list.RefreshView(); syncDmScroll(); UpdateStatus(); })); } catch { }
            };
            DmEngine.Changed += engineHandler;
            list.RefreshView();
            syncDmScroll();
            UpdateStatus();
            // Dock 按 z-order 倒序分配：索引大的先贴边。显式排成
            // [right(Fill), foot(Bottom), left(Left), bar(Top), top(Top)]，标题条才会压在工具条上方。
            Controls.SetChildIndex(right, 0);
            Controls.SetChildIndex(foot, 1);
            Controls.SetChildIndex(left, 2);
            Controls.SetChildIndex(bar, 3);
            Controls.SetChildIndex(top, 4);
        }

        // 工具条按钮按序排布，超出窗口宽度时自动折到下一行（英文文案比中文长）
        int _toolX, _toolY;

        void AddTools(Panel bar)
        {
            _toolX = Dpi.S(12); _toolY = Dpi.S(7);
            int rowW = ClientSize.Width - Dpi.S(24);
            Tool(bar, I18n.T("dmToolAdd"), true, rowW, delegate { AddUrl(); });
            Tool(bar, I18n.T("dmToolStart"), false, rowW, delegate { Act("resume"); });
            Tool(bar, I18n.T("dmToolPause"), false, rowW, delegate { Act("pause"); });
            Tool(bar, I18n.T("dmToolRemove"), false, rowW, delegate { Act("remove"); });
            Tool(bar, I18n.T("dmToolClearAll"), false, rowW, delegate { ClearAllTasks(); });
            Tool(bar, I18n.T("dmToolClearFiles"), false, rowW, delegate { ClearDownloadedFiles(); });
            Tool(bar, I18n.T("dmToolClear"), false, rowW, delegate { DmEngine.ClearCompleted(); list.RefreshView(); UpdateStatus(); });
            _toolX += Dpi.S(10);
            Tool(bar, I18n.T("dmResumeAll"), false, rowW, delegate { DmEngine.ResumeAll(); });
            Tool(bar, I18n.T("dmStopAll"), false, rowW, delegate { DmEngine.StopAll(); });
            _toolX += Dpi.S(10);
            Tool(bar, I18n.T("dmToolQueue"), false, rowW, delegate
            {
                DmData.QueueOn = !DmData.QueueOn; DmData.Save(); UpdateStatus();
            });
            Tool(bar, I18n.T("dmToolSchedule"), false, rowW, delegate { Schedule(); });
            Tool(bar, I18n.T("dmToolSettings"), false, rowW, delegate
            {
                using (DmOptionsForm f = new DmOptionsForm()) if (f.ShowDialog(this) == DialogResult.OK) list.RefreshView();
            });
        }

        void Tool(Panel bar, string text, bool primary, int rowW, EventHandler click)
        {
            Button b = Ui.ModernButton(text, primary);
            // 按文字实际宽度定宽：9.5pt 雅黑里 4~5 个汉字约 51~64px，原来固定 66/92 会把
            // 「清除已完成」「全部开始」「全部暂停」「计划任务」截掉尾字；这里量出来再加左右内边距
            Size need = TextRenderer.MeasureText(text, b.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            int w = Math.Max(Dpi.S(72), need.Width + Dpi.S(32));
            if (_toolX > Dpi.S(12) && _toolX + w > rowW) { _toolX = Dpi.S(12); _toolY += Dpi.S(36); }
            b.SetBounds(_toolX, _toolY, w, Dpi.S(32));
            b.Click += click;
            bar.Controls.Add(b);
            _toolX += w + Dpi.S(6);
        }

        DmTask CurrentTask()
        {
            if (list.Selected < 0 || list.Selected >= list.Shown.Count) return null;
            return list.Shown[list.Selected];
        }

        void Act(string what)
        {
            List<DmTask> sel = list.SelectedTasks();
            if (sel.Count == 0) return;
            if (what == "resume")
            {
                foreach (DmTask t in sel) DmEngine.Resume(t);
            }
            else if (what == "pause")
            {
                foreach (DmTask t in sel) DmEngine.Pause(t, false);
            }
            else if (what == "remove")
            {
                if (sel.Count == 1)
                {
                    DmTask t = sel[0];
                    if (DmData.HasOutput(t))
                    {
                        string kind = I18n.T(DmData.OutputIsFolder(t) ? "dmKindFolder" : "dmKindFile");
                        DialogResult dr = MsgBox.Show(this, I18n.F("dmRemoveChoice", t.FileName, kind), I18n.T("pageDownload"),
                            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                        if (dr == DialogResult.Cancel) return;
                        string err = "";
                        if (dr == DialogResult.Yes)
                        {
                            if (!DmEngine.RemoveTask(t, true, out err))
                                MsgBox.Show(this, I18n.F("dmDeleteFailed", err), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        else DmEngine.RemoveTask(t, false, out err);
                    }
                    else
                    {
                        if (MsgBox.Show(this, I18n.F("dmRemoveConfirm", t.FileName), I18n.T("pageDownload"),
                            MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                        string err = "";
                        DmEngine.RemoveTask(t, false, out err);
                    }
                }
                else
                {
                    bool anyOutput = false;
                    foreach (DmTask t in sel) if (DmData.HasOutput(t)) { anyOutput = true; break; }
                    bool deleteFiles = false;
                    if (anyOutput)
                    {
                        DialogResult dr = MsgBox.Show(this, I18n.F("dmRemoveMultiChoice", sel.Count), I18n.T("pageDownload"),
                            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                        if (dr == DialogResult.Cancel) return;
                        deleteFiles = dr == DialogResult.Yes;
                    }
                    else
                    {
                        if (MsgBox.Show(this, I18n.F("dmRemoveMultiConfirm", sel.Count), I18n.T("pageDownload"),
                            MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                    }
                    int failed = 0;
                    string firstErr = "";
                    foreach (DmTask t in sel)
                    {
                        string err = "";
                        if (!DmEngine.RemoveTask(t, deleteFiles, out err))
                        {
                            failed++;
                            if (firstErr == "") firstErr = t.FileName + "：" + err;
                        }
                    }
                    if (failed > 0)
                        MsgBox.Show(this, I18n.F("dmDeleteFailedMulti", failed, firstErr), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            list.RefreshView();
            UpdateStatus();
        }

        void ClearAllTasks()
        {
            int n = DmData.Tasks.Count;
            if (n == 0)
            {
                MsgBox.Show(this, I18n.T("dmClearTasksEmpty"), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MsgBox.Show(this, I18n.F("dmClearTasksConfirm", n), I18n.T("pageDownload"),
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            DmEngine.ClearAllTasks();
            list.ClearSelection();
            list.RefreshView();
            UpdateStatus();
        }

        void ClearDownloadedFiles()
        {
            int candidates = 0, runningWithOutput = 0;
            foreach (DmTask t in DmData.Tasks)
            {
                if (!DmData.HasOutput(t)) continue;
                if (t.Running) runningWithOutput++;
                else candidates++;
            }
            if (candidates == 0)
            {
                string msg = runningWithOutput > 0 ? I18n.T("dmClearFilesOnlyRunning") : I18n.T("dmNoDownloadedFiles");
                MsgBox.Show(this, msg, I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string prompt = I18n.F("dmClearFilesConfirm", candidates);
            if (runningWithOutput > 0) prompt += "\n" + I18n.F("dmClearFilesSkipRunning", runningWithOutput);
            if (MsgBox.Show(this, prompt, I18n.T("pageDownload"),
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            int skipped = 0, failed = 0;
            string firstErr = "";
            DmEngine.ClearDownloadedFiles(out skipped, out failed, out firstErr);
            if (failed > 0)
                MsgBox.Show(this, I18n.F("dmClearFilesFailed", failed, firstErr), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            list.RefreshView();
            UpdateStatus();
        }

        void AddUrl()
        {
            using (DmAddForm f = new DmAddForm())
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                foreach (string u in f.Urls)
                {
                    string url = u.Trim();
                    if (url == "") continue;
                    bool magnet = url.IndexOf("magnet:?", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool ed2k = url.StartsWith("ed2k://", StringComparison.OrdinalIgnoreCase);
                    bool torrentFile = url.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(url);
                    if (!(magnet || ed2k || torrentFile || url.StartsWith("http://") || url.StartsWith("https://") || url.StartsWith("ftp://")))
                    { MsgBox.Show(this, I18n.F("dmUrlSchemeBad", url), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Warning); continue; }
                    string nm = f.FileName.Trim();
                    if (f.Urls.Length > 1 || nm == "") nm = (magnet || ed2k || torrentFile) ? "" : DmData.GuessName(url);
                    DmData.Add(url, nm, "");
                }
                list.RefreshView();
            }
        }

        void Schedule()
        {
            using (DmScheduleForm f = new DmScheduleForm()) f.ShowDialog(this);
            UpdateStatus();
        }

        void OpenFolder()
        {
            DmTask t = CurrentTask();
            if (t == null) return;
            try
            {
                DmData.EnsureDirs();
                string p = t.FinishedOk && File.Exists(t.FullPath) ? t.FullPath : t.Dir;
                if (File.Exists(p)) Process.Start("explorer.exe", "/select,\"" + p + "\"");
                else Process.Start("explorer.exe", "\"" + p + "\"");
            }
            catch { }
        }

        void CopyLink()
        {
            DmTask t = CurrentTask();
            if (t == null) return;
            try { Clipboard.SetText(t.Url); } catch { }
        }

        // BT/eD2K 实在没源时：复制链接并说明为什么推荐迅雷、迅雷有哪些优势
        void RecommendThunder()
        {
            DmTask t = CurrentTask();
            if (t == null) return;
            try { Clipboard.SetText(t.Url ?? ""); } catch { }
            MsgBox.Show(this, DmMessages.ThunderDialogText(t.FileName), "推荐用迅雷下载", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // 种子内文件选择：只对已有元数据的 .torrent 任务可用（磁力任务需先解析出元数据）
        void PickTorrentFiles()
        {
            DmTask t = CurrentTask();
            if (t == null) return;
            if (t.Kind != "bt" || t.Url == null || !t.Url.StartsWith("torrent://", StringComparison.OrdinalIgnoreCase))
            {
                MsgBox.Show(this, I18n.T("dmPickFilesOnlyTorrent"), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string hex = t.Url.Substring("torrent://".Length);
            string tp = Path.Combine(Path.Combine(AppData.DataRoot, "btcache"), hex + ".torrent");
            BtTorrent tor = File.Exists(tp) ? BtTorrent.Load(tp) : null;
            if (tor == null || tor.Meta == null || tor.Meta.Files.Count == 0)
            {
                MsgBox.Show(this, I18n.T("dmPickFilesNoMeta"), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            HashSet<string> chosen = new HashSet<string>();
            if (!string.IsNullOrEmpty(t.SelectedFiles))
                foreach (string sf in t.SelectedFiles.Split('|')) if (sf.Length > 0) chosen.Add(sf);
            bool allChecked = chosen.Count == 0;
            using (Form dlg = new Form())
            {
                dlg.Icon = Ui.AppIcon();
                dlg.Text = I18n.T("dmPickFilesTitle");
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MaximizeBox = false; dlg.MinimizeBox = false; dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(Dpi.S(460), Dpi.S(420));
                dlg.BackColor = Theme.WindowBg; dlg.ForeColor = Theme.Text;
                dlg.Font = new Font("Microsoft YaHei", 9f);
                Label tip = new Label();
                tip.Text = I18n.T("dmPickFilesHint");
                tip.ForeColor = Theme.Hint; tip.AutoSize = true;
                tip.Location = new Point(Dpi.S(16), Dpi.S(12));
                dlg.Controls.Add(tip);
                CheckedListBox lb = new CheckedListBox();
                lb.CheckOnClick = true;
                lb.BackColor = Theme.FieldBg; lb.ForeColor = Theme.Text;
                lb.BorderStyle = BorderStyle.FixedSingle;
                lb.Location = new Point(Dpi.S(16), Dpi.S(40));
                lb.Size = new Size(Dpi.S(428), Dpi.S(320));
                foreach (KeyValuePair<string, long> f in tor.Meta.Files)
                {
                    bool ck = allChecked || chosen.Contains(f.Key);
                    lb.Items.Add(f.Key + "   (" + DmList.SizeText(f.Value) + ")", ck);
                }
                dlg.Controls.Add(lb);
                Button bAll = Ui.ModernButton(I18n.T("dmPickFilesAll"), false);
                bAll.SetBounds(Dpi.S(16), Dpi.S(374), Dpi.S(110), Dpi.S(32));
                bAll.Click += delegate { for (int i = 0; i < lb.Items.Count; i++) lb.SetItemChecked(i, true); };
                Button bNone = Ui.ModernButton(I18n.T("dmPickFilesNone"), false);
                bNone.SetBounds(Dpi.S(136), Dpi.S(374), Dpi.S(110), Dpi.S(32));
                bNone.Click += delegate { for (int i = 0; i < lb.Items.Count; i++) lb.SetItemChecked(i, false); };
                Button bCancel = Ui.ModernButton(I18n.T("cancel"), false);
                bCancel.SetBounds(Dpi.S(252), Dpi.S(374), Dpi.S(92), Dpi.S(32));
                bCancel.Click += delegate { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
                Button bOk = Ui.ModernButton(I18n.T("ok"), true);
                bOk.SetBounds(Dpi.S(352), Dpi.S(374), Dpi.S(92), Dpi.S(32));
                bOk.Click += delegate { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                dlg.Controls.Add(bAll); dlg.Controls.Add(bNone); dlg.Controls.Add(bCancel); dlg.Controls.Add(bOk);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                List<string> pick = new List<string>();
                for (int i = 0; i < lb.Items.Count; i++)
                    if (lb.GetItemChecked(i)) pick.Add(tor.Meta.Files[i].Key);
                if (pick.Count == 0)
                {
                    MsgBox.Show(this, I18n.T("dmPickFilesEmpty"), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                t.SelectedFiles = pick.Count == tor.Meta.Files.Count ? "" : string.Join("|", pick.ToArray());
                bool wasActive = t.Status == "running" || t.Status == "queued";
                DmData.Save();
                if (wasActive)
                {
                    DmEngine.Pause(t, false);
                    t.Status = "queued";
                    t.Message = "";
                    DmData.Save();
                    DmEngine.Resume(t);
                }
                list.RefreshView();
            }
        }

        // 把已完成的任务文件发给传书好友
        void SendTaskToFriend()
        {
            DmTask t = CurrentTask();
            if (t == null) return;
            if (!t.FinishedOk || !File.Exists(t.FullPath))
            {
                MsgBox.Show(this, I18n.T("dmSendCsNotDone"), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!AppData.CsEnabled) return;
            try { ChuanShu.EnsureStarted(); } catch { }
            using (CsGroupPicker dlg = new CsGroupPicker("", true))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                foreach (string uid in dlg.Selected)
                    try { CsService.SendFile(uid, t.FullPath); } catch { }
            }
        }

        void UpdateStatus()
        {
            DmTask sel = CurrentTask();
            if (sel != null && sel.Status == "error")
            {
                string msg = DmMessages.Friendly(sel.Kind, sel.Message, sel.Done > 0);
                if (!string.IsNullOrEmpty(msg))
                {
                    status.ForeColor = Color.FromArgb(210, 78, 78);
                    status.Text = sel.FileName + "：" + msg;
                    return;
                }
            }
            status.ForeColor = Theme.Hint;
            int run = 0, done = 0;
            double speed = 0;
            foreach (DmTask t in DmData.Tasks)
            {
                if (t.Running) { run++; speed += t.Speed; }
                if (t.FinishedOk) done++;
            }
            status.Text = I18n.F("dmStatusFmt", DmData.Tasks.Count, run, done)
                + I18n.F("dmSpeedFmt", DmList.SizeText((long)speed))
                + I18n.F("dmQueueFmt", I18n.T(DmData.QueueOn ? "dmQueueOn" : "dmQueueOff")) + " · " + DmEngine.ScheduleText()
                + (DmData.LimitKBs > 0 ? I18n.F("dmLimitFmt", DmData.LimitKBs) : "")
                + (list.SelectedCount > 1 ? I18n.F("dmSelectedFmt", list.SelectedCount) : "");
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (uiTimer != null) { uiTimer.Stop(); uiTimer.Dispose(); }
            if (engineHandler != null) DmEngine.Changed -= engineHandler;
            if (current == this) current = null;
            base.OnFormClosed(e);
        }
    }

    // ---------------------------------------------------------------- 添加链接
    class DmAddForm : Form
    {
        TextBox urlBox, nameBox;
        public string[] Urls = new string[0];
        public string FileName = "";

        public DmAddForm()
        {
            Text = I18n.T("dmAddTitle");
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            ClientSize = new Size(Dpi.S(460), Dpi.S(236));

            Label l1 = new Label(); l1.Text = I18n.T("dmAddUrlLabel"); l1.ForeColor = Theme.Text;
            l1.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            l1.SetBounds(Dpi.S(18), Dpi.S(16), Dpi.S(420), Dpi.S(22)); Controls.Add(l1);
            urlBox = new TextBox();
            urlBox.Multiline = true; urlBox.ScrollBars = ScrollBars.None;
            urlBox.BorderStyle = BorderStyle.FixedSingle;
            urlBox.BackColor = Theme.FieldBg; urlBox.ForeColor = Theme.Text;
            urlBox.SetBounds(Dpi.S(18), Dpi.S(42), Dpi.S(424), Dpi.S(84)); Controls.Add(urlBox);
            ThinTextScroll.Attach(urlBox);
            try { string c = Clipboard.GetText(); if (c.StartsWith("http://") || c.StartsWith("https://") || c.StartsWith("magnet:?") || c.StartsWith("ed2k://") || c.EndsWith(".torrent")) urlBox.Text = c.Split('\n')[0].Trim(); } catch { }

            Label l2 = new Label(); l2.Text = I18n.T("dmAddSaveAs"); l2.ForeColor = Theme.Hint;
            l2.SetBounds(Dpi.S(18), Dpi.S(134), Dpi.S(420), Dpi.S(20)); Controls.Add(l2);
            nameBox = new TextBox();
            nameBox.BorderStyle = BorderStyle.FixedSingle;
            nameBox.BackColor = Theme.FieldBg; nameBox.ForeColor = Theme.Text;
            nameBox.SetBounds(Dpi.S(18), Dpi.S(156), Dpi.S(424), Dpi.S(28)); Controls.Add(nameBox);

            Button ok = Ui.ModernButton(I18n.T("dmAdd"), true);
            ok.SetBounds(ClientSize.Width - Dpi.S(186), Dpi.S(196), Dpi.S(80), Dpi.S(32));
            ok.Click += delegate
            {
                Urls = urlBox.Text.Replace("\r", "").Split('\n');
                FileName = nameBox.Text;
                if (Urls.Length == 0 || Urls[0].Trim() == "") { MsgBox.Show(this, I18n.T("dmAddEmpty"), I18n.T("pageDownload")); return; }
                DialogResult = DialogResult.OK; Close();
            };
            Controls.Add(ok);
            Button cancel = Ui.ModernButton(I18n.T("dmCancel"), false);
            cancel.SetBounds(ClientSize.Width - Dpi.S(96), Dpi.S(196), Dpi.S(80), Dpi.S(32));
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
        }
    }

    // ---------------------------------------------------------------- 设置
    class DmOptionsForm : Form
    {
        TextBox dirBox, connBox, taskBox, limitBox;

        public DmOptionsForm()
        {
            Text = I18n.T("dmSettingsTitle");
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            ClientSize = new Size(Dpi.S(480), Dpi.S(372));

            int y = Dpi.S(18);
            Button browse = Ui.ModernButton(I18n.T("dmBrowse"), false);
            int browseW = Math.Max(Dpi.S(74), TextRenderer.MeasureText(browse.Text, browse.Font, new Size(0, 0), TextFormatFlags.NoPadding).Width + Dpi.S(30));
            int dirW = ClientSize.Width - Dpi.S(18 + 18 + 12) - browseW;
            dirBox = Field(I18n.T("dmSaveDir"), ref y, DmData.SaveDir, dirW);
            browse.SetBounds(ClientSize.Width - Dpi.S(18) - browseW, Dpi.S(39), browseW, Dpi.S(28));
            browse.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.SelectedPath = dirBox.Text;
                    if (d.ShowDialog(this) == DialogResult.OK) dirBox.Text = d.SelectedPath;
                }
            };
            Controls.Add(browse);
            connBox = Field(I18n.T("dmFieldConn"), ref y, DmData.Connections.ToString(), Dpi.S(424));
            taskBox = Field(I18n.T("dmFieldTasks"), ref y, DmData.MaxTasks.ToString(), Dpi.S(424));
            limitBox = Field(I18n.T("dmFieldLimit"), ref y, DmData.LimitKBs.ToString(), Dpi.S(424));

            // 下载完成后动作（原托盘「完成后动作」7 项移入极磁面板）
            Label doneLbl = new Label();
            doneLbl.Text = I18n.T("dmDoneMenu");
            doneLbl.ForeColor = Theme.Text;
            doneLbl.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            doneLbl.SetBounds(Dpi.S(18), y, ClientSize.Width - Dpi.S(36), Dpi.S(20));
            Controls.Add(doneLbl); y += Dpi.S(24);
            string[] dKeys = { "dmDoneNotify", "dmDoneOpen", "dmDoneSha", "dmDonePower", "dmDoneKeepAwake" };
            bool[] dVals = { DmData.DoneNotify, DmData.DoneOpen, DmData.DoneSha256, DmData.DonePowerOff, DmData.AvoidSleep };
            for (int di = 0; di < dKeys.Length; di++)
            {
                int dk = di;
                CheckBox cb = new CheckBox();
                cb.Text = I18n.T(dKeys[di]);
                cb.ForeColor = Theme.Text; cb.BackColor = Color.Transparent; cb.AutoSize = true;
                cb.Checked = dVals[di];
                cb.Location = new Point(Dpi.S(di % 2 == 0 ? 18 : 238), y + Dpi.S((di / 2) * 26));
                cb.CheckedChanged += delegate
                {
                    if (dk == 0) DmData.DoneNotify = cb.Checked;
                    else if (dk == 1) DmData.DoneOpen = cb.Checked;
                    else if (dk == 2) DmData.DoneSha256 = cb.Checked;
                    else if (dk == 3) DmData.DonePowerOff = cb.Checked;
                    else DmData.AvoidSleep = cb.Checked;
                    DmData.Save();
                };
                Controls.Add(cb);
            }
            y += Dpi.S(3 * 26 + 6);
            Button autoPick = Ui.ModernButton(I18n.T("dmDoneAutoSend"), false);
            autoPick.SetBounds(Dpi.S(18), y, Dpi.S(150), Dpi.S(28));
            autoPick.Click += delegate
            {
                using (CsGroupPicker dlg = new CsGroupPicker(DmData.AutoSendCsUid, true))
                    if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Selected.Count > 0) { DmData.AutoSendCsUid = dlg.Selected[0]; DmData.Save(); }
            };
            Controls.Add(autoPick);
            Button autoOff = Ui.ModernButton(I18n.T("dmDoneAutoSendOff"), false);
            autoOff.SetBounds(Dpi.S(178), y, Dpi.S(150), Dpi.S(28));
            autoOff.Click += delegate { DmData.AutoSendCsUid = ""; DmData.Save(); };
            Controls.Add(autoOff);
            y += Dpi.S(38);

            Label hint = new Label();
            hint.Text = I18n.T("dmRangeHint");
            hint.ForeColor = Theme.Hint; hint.Font = new Font("Microsoft YaHei", 8.5f);
            // 按实际文字宽度测量自动换行后的高度，英文较长时窗体自动加高，提示不会被按钮压住
            Size hintNeed = TextRenderer.MeasureText(hint.Text, hint.Font,
                new Size(ClientSize.Width - Dpi.S(36), Dpi.S(200)),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
            int hintH = Math.Max(Dpi.S(30), hintNeed.Height + Dpi.S(4));
            int needBottom = y + Dpi.S(2) + hintH + Dpi.S(12) + Dpi.S(32) + Dpi.S(12);
            if (needBottom > ClientSize.Height)
                ClientSize = new Size(ClientSize.Width, needBottom);
            hint.SetBounds(Dpi.S(18), y + Dpi.S(2), ClientSize.Width - Dpi.S(36), hintH);
            Controls.Add(hint);

            Button ok = Ui.ModernButton(I18n.T("dmSaveBtn"), true);
            ok.SetBounds(ClientSize.Width - Dpi.S(186), ClientSize.Height - Dpi.S(46), Dpi.S(80), Dpi.S(32));
            ok.Click += delegate
            {
                DmData.SaveDir = dirBox.Text.Trim();
                DmData.Connections = Int(connBox.Text, 1, 32, 16);
                DmData.MaxTasks = Int(taskBox.Text, 1, 8, 3);
                DmData.LimitKBs = Int(limitBox.Text, 0, 102400, 0);
                DmData.EnsureDirs();
                DmData.Save();
                DialogResult = DialogResult.OK; Close();
            };
            Controls.Add(ok);
            Button cancel = Ui.ModernButton(I18n.T("dmCancel"), false);
            cancel.SetBounds(ClientSize.Width - Dpi.S(96), ClientSize.Height - Dpi.S(46), Dpi.S(80), Dpi.S(32));
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
        }

        TextBox Field(string label, ref int y, string val, int w)
        {
            Label l = new Label(); l.Text = label; l.ForeColor = Theme.Text;
            l.Font = new Font("Microsoft YaHei", 9f);
            l.SetBounds(Dpi.S(18), y, ClientSize.Width - Dpi.S(36), Dpi.S(20)); Controls.Add(l);
            y += Dpi.S(22);
            TextBox t = new TextBox();
            t.Text = val; t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = Theme.FieldBg; t.ForeColor = Theme.Text;
            t.SetBounds(Dpi.S(18), y, w, Dpi.S(28)); Controls.Add(t);
            y += Dpi.S(42);
            return t;
        }

        static int Int(string s, int lo, int hi, int def)
        {
            int v; if (!int.TryParse(s.Trim(), out v)) return def;
            return Math.Max(lo, Math.Min(hi, v));
        }
    }

    // ---------------------------------------------------------------- 计划任务
    class DmScheduleForm : Form
    {
        CheckBox on;
        TextBox startBox, endBox;

        public DmScheduleForm()
        {
            Text = I18n.T("dmScheduleTitle");
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            ClientSize = new Size(Dpi.S(400), Dpi.S(216));

            on = new CheckBox();
            on.Text = I18n.T("dmScheduleEnable");
            on.ForeColor = Theme.Text; on.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            on.AutoSize = true; on.Checked = DmData.ScheduleOn;
            on.Location = new Point(Dpi.S(18), Dpi.S(20)); Controls.Add(on);

            Label l1 = new Label(); l1.Text = I18n.T("dmSchedStart"); l1.ForeColor = Theme.Hint;
            l1.SetBounds(Dpi.S(18), Dpi.S(60), Dpi.S(170), Dpi.S(20)); Controls.Add(l1);
            startBox = Box(Dpi.S(18), Dpi.S(82), DmData.SchedStart);
            Label l2 = new Label(); l2.Text = I18n.T("dmSchedEnd"); l2.ForeColor = Theme.Hint;
            l2.SetBounds(Dpi.S(206), Dpi.S(60), Dpi.S(170), Dpi.S(20)); Controls.Add(l2);
            endBox = Box(Dpi.S(206), Dpi.S(82), DmData.SchedEnd);

            Label hint = new Label();
            hint.Text = I18n.T("dmSchedHint");
            hint.ForeColor = Theme.Hint; hint.Font = new Font("Microsoft YaHei", 8.5f);
            hint.SetBounds(Dpi.S(18), Dpi.S(122), Dpi.S(370), Dpi.S(22)); Controls.Add(hint);

            Button ok = Ui.ModernButton(I18n.T("dmSaveBtn"), true);
            ok.SetBounds(ClientSize.Width - Dpi.S(186), ClientSize.Height - Dpi.S(46), Dpi.S(80), Dpi.S(32));
            ok.Click += delegate
            {
                if (on.Checked && (!Time(startBox.Text) || !Time(endBox.Text)))
                { MsgBox.Show(this, I18n.T("dmTimeBad"), I18n.T("dmScheduleTitle")); return; }
                DmData.ScheduleOn = on.Checked;
                DmData.SchedStart = startBox.Text.Trim();
                DmData.SchedEnd = endBox.Text.Trim();
                DmData.Save();
                DialogResult = DialogResult.OK; Close();
            };
            Controls.Add(ok);
            Button cancel = Ui.ModernButton(I18n.T("dmCancel"), false);
            cancel.SetBounds(ClientSize.Width - Dpi.S(96), ClientSize.Height - Dpi.S(46), Dpi.S(80), Dpi.S(32));
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
        }

        TextBox Box(int x, int y, string v)
        {
            TextBox t = new TextBox();
            t.Text = v; t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = Theme.FieldBg; t.ForeColor = Theme.Text;
            t.SetBounds(x, y, Dpi.S(170), Dpi.S(28)); Controls.Add(t);
            return t;
        }

        static bool Time(string s)
        {
            string[] p = s.Trim().Split(':');
            if (p.Length != 2) return false;
            int h, m;
            return int.TryParse(p[0], out h) && int.TryParse(p[1], out m) && h >= 0 && h < 24 && m >= 0 && m < 60;
        }
    }


    // ---------------------------------------------------------------- 浏览器扩展桥
    // 只监听 127.0.0.1，用 TcpListener 自带极简 HTTP/1.1（不用 HttpListener，避免平台/URL ACL 限制）。
    // 安全约束：① 必须用户在应用里打开 BrowserOn；② 请求必须带配对码 X-GGW-Key；
    // ③ Origin 非空时必须是浏览器扩展来源（chrome-extension:// / moz-extension://）。
    static class DmBrowserBridge
    {
        static TcpListener server;
        static Thread loop;
        static volatile bool running;
        static Queue<string[]> pending = new Queue<string[]>();
        static object qlock = new object();
        static System.Windows.Forms.Timer pump;
        public static string LastError = "";

        public static bool Listening { get { return running; } }

        public static void Restart()
        {
            Stop();
            LastError = "";
            if (!DmData.BrowserOn) return;
            try
            {
                server = new TcpListener(IPAddress.Loopback, DmData.BrowserPort);
                server.Start();
                running = true;
                loop = new Thread(new ThreadStart(Loop));
                loop.IsBackground = true;
                loop.Start();
                if (pump == null)
                {
                    pump = new System.Windows.Forms.Timer();
                    pump.Interval = 250;
                    pump.Tick += delegate { Drain(); };
                }
                pump.Start();
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                try { if (server != null) server.Stop(); } catch { }
                server = null;
                running = false;
            }
        }

        static void Stop()
        {
            running = false;
            try { if (pump != null) pump.Stop(); } catch { }
            try { if (server != null) server.Stop(); } catch { }
            server = null;
        }

        static void Loop()
        {
            while (running)
            {
                TcpClient client;
                try { client = server.AcceptTcpClient(); }
                catch { break; }
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Serve(client); }
                    catch { }
                    finally { try { client.Close(); } catch { } }
                });
            }
        }

        static string ReadLine(Stream s)
        {
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) return sb.Length == 0 ? null : sb.ToString();
                if (b == '\n') break;
                if (b != '\r') sb.Append((char)b);
                if (sb.Length > 8192) break;
            }
            return sb.ToString();
        }

        static void Serve(TcpClient client)
        {
            client.ReceiveTimeout = 5000;
            client.SendTimeout = 3000;
            NetworkStream ns = client.GetStream();
            string reqLine = ReadLine(ns);
            if (reqLine == null || reqLine == "") return;
            string[] parts = reqLine.Split(' ');
            string method = parts.Length > 0 ? parts[0].ToUpperInvariant() : "";
            string path = parts.Length > 1 ? parts[1] : "/";
            int qm = path.IndexOf('?');
            if (qm >= 0) path = path.Substring(0, qm);
            path = path.ToLowerInvariant();

            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                string ln = ReadLine(ns);
                if (ln == null || ln == "") break;
                int c = ln.IndexOf(':');
                if (c > 0) headers[ln.Substring(0, c).Trim()] = ln.Substring(c + 1).Trim();
            }
            string body = "";
            string cl;
            if (headers.TryGetValue("Content-Length", out cl))
            {
                int len;
                if (int.TryParse(cl, out len) && len > 0 && len < 262144)
                {
                    byte[] buf = new byte[len];
                    int got = 0;
                    while (got < len)
                    {
                        int n = ns.Read(buf, got, len - got);
                        if (n <= 0) break;
                        got += n;
                    }
                    body = Encoding.UTF8.GetString(buf, 0, got);
                }
            }

            string origin = headers.ContainsKey("Origin") ? headers["Origin"] : "";
            string key = headers.ContainsKey("X-GGW-Key") ? headers["X-GGW-Key"] : "";

            // 浏览器扩展带自定义头 X-GGW-Key 时可能先发 OPTIONS 预检
            if (method == "OPTIONS")
            {
                WritePreflight(ns, origin);
                return;
            }

            if (path == "/ping" && method == "GET")
            {
                Write(ns, 200, "{\"app\":\"gege-magnet\",\"version\":1,\"enabled\":" + (DmData.BrowserOn ? "true" : "false") + "}", origin);
                return;
            }
            if (path == "/verify")
            {
                bool vok = DmData.BrowserOn && DmData.BrowserKey != "" &&
                    string.Compare(key.Trim(), DmData.BrowserKey, true) == 0;
                Write(ns, vok ? 200 : 403, vok ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"forbidden\"}", origin);
                return;
            }
            if (path == "/tasks" && method == "GET")
            {
                if (!DmData.BrowserOn || DmData.BrowserKey == "" || string.Compare(key.Trim(), DmData.BrowserKey, true) != 0)
                { Write(ns, 403, "{\"ok\":false,\"error\":\"forbidden\"}", origin); return; }
                StringBuilder js = new StringBuilder();
                js.Append("{\"ok\":true,\"tasks\":[");
                bool first = true;
                List<DmTask> snap;
                lock (DmEngine.SyncRoot) snap = new List<DmTask>(DmData.Tasks);
                foreach (DmTask t in snap)
                {
                    if (!first) js.Append(",");
                    first = false;
                    js.Append("{\"id\":\"").Append(JsonEsc(t.Id)).Append("\",\"name\":\"").Append(JsonEsc(t.FileName))
                      .Append("\",\"status\":\"").Append(JsonEsc(t.Status)).Append("\",\"kind\":\"").Append(JsonEsc(t.Kind))
                      .Append("\",\"done\":").Append(t.Done).Append(",\"size\":").Append(t.Size)
                      .Append(",\"speed\":").Append((long)t.Speed).Append(",\"category\":\"").Append(JsonEsc(t.Category)).Append("\"}");
                }
                js.Append("]}");
                Write(ns, 200, js.ToString(), origin);
                return;
            }
            if (path != "/add" || method != "POST")
            {
                Write(ns, 404, "{\"ok\":false,\"error\":\"not_found\"}", origin);
                return;
            }
            if (origin != "" && !IsExtensionOrigin(origin))
            {
                Write(ns, 403, "{\"ok\":false,\"error\":\"bad_origin\"}", origin);
                return;
            }
            if (!DmData.BrowserOn || DmData.BrowserKey == "" ||
                string.Compare(key.Trim(), DmData.BrowserKey, true) != 0)
            {
                Write(ns, 403, "{\"ok\":false,\"error\":\"forbidden\"}", origin);
                return;
            }
            string url = JsonField(body, "url");
            string name = JsonField(body, "filename");
            string referer = JsonField(body, "referer");
            if (referer.Length == 0) referer = JsonField(body, "referrer");
            string ua = JsonField(body, "ua");
            if (ua.Length == 0) ua = JsonField(body, "userAgent");
            string cookie = JsonField(body, "cookie");
            if (cookie.Length == 0) cookie = JsonField(body, "cookieHeader");
            cookie = cookie.Replace("\r", "").Replace("\n", "").Trim();
            if (cookie.Length > 16384) cookie = cookie.Substring(0, 16384);
            if (!(url.StartsWith("http://") || url.StartsWith("https://") || url.StartsWith("ftp://")))
            {
                Write(ns, 400, "{\"ok\":false,\"error\":\"bad_url\"}", origin);
                return;
            }
            try { if (name.Length > 0) name = Path.GetFileName(name); } catch { }
            if (name.Length == 0) name = DmData.GuessName(url);
            lock (qlock) pending.Enqueue(new string[] { url, name, referer, ua, cookie });
            Write(ns, 200, "{\"ok\":true}", origin);
        }

        static bool IsExtensionOrigin(string origin)
        {
            if (string.IsNullOrEmpty(origin)) return false;
            if (origin.IndexOf('\r') >= 0 || origin.IndexOf('\n') >= 0) return false;
            return origin.StartsWith("chrome-extension://") || origin.StartsWith("moz-extension://") ||
                   origin.StartsWith("safari-web-extension://");
        }

        static void Drain()
        {
            while (true)
            {
                string[] job = null;
                lock (qlock) { if (pending.Count > 0) job = pending.Dequeue(); }
                if (job == null) break;
                DmTask t = DmData.Add(job[0], job[1], "browser");
                if (job.Length > 2) t.Referer = job[2] ?? "";
                if (job.Length > 3) t.UserAgent = job[3] ?? "";
                if (job.Length > 4) t.CookieHeader = job[4] ?? "";
                DmData.Save();
                if (DmEngine.Enabled) DmEngine.Start(t);
            }
        }

        static string JsonEsc(string v)
        {
            if (v == null) return "";
            return v.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }

        static string JsonField(string body, string key)
        {
            try
            {
                Match m = Regex.Match(body ?? "", "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                if (!m.Success) return "";
                return Regex.Unescape(m.Groups[1].Value).Trim();
            }
            catch { return ""; }
        }

        static void WritePreflight(NetworkStream ns, string origin)
        {
            try
            {
                bool ok = IsExtensionOrigin(origin);
                StringBuilder head = new StringBuilder();
                head.Append("HTTP/1.1 ").Append(ok ? "204 No Content" : "403 Forbidden").Append("\r\n");
                if (ok)
                {
                    head.Append("Access-Control-Allow-Origin: ").Append(origin).Append("\r\n");
                    head.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
                    head.Append("Access-Control-Allow-Headers: Content-Type, X-GGW-Key\r\n");
                    head.Append("Access-Control-Max-Age: 600\r\n");
                    head.Append("Vary: Origin\r\n");
                }
                head.Append("Content-Length: 0\r\nConnection: close\r\n\r\n");
                byte[] hb = Encoding.ASCII.GetBytes(head.ToString());
                ns.Write(hb, 0, hb.Length);
                ns.Flush();
            }
            catch { }
        }

        static void Write(NetworkStream ns, int code, string json, string origin)
        {
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(json);
                StringBuilder head = new StringBuilder();
                head.Append("HTTP/1.1 ").Append(code).Append(code == 200 ? " OK" : (code == 204 ? " No Content" : " Error")).Append("\r\n");
                head.Append("Content-Type: application/json; charset=utf-8\r\n");
                head.Append("Content-Length: ").Append(data.Length).Append("\r\n");
                if (IsExtensionOrigin(origin))
                {
                    head.Append("Access-Control-Allow-Origin: ").Append(origin).Append("\r\n");
                    head.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
                    head.Append("Access-Control-Allow-Headers: Content-Type, X-GGW-Key\r\n");
                    head.Append("Vary: Origin\r\n");
                }
                head.Append("Cache-Control: no-store\r\nConnection: close\r\n\r\n");
                byte[] hb = Encoding.ASCII.GetBytes(head.ToString());
                ns.Write(hb, 0, hb.Length);
                ns.Write(data, 0, data.Length);
                ns.Flush();
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- HLS / m3u8 下载
    // 支持：主播放列表（选最高码率）、AES-128-CBC 解密（显式 IV 或按媒体序号默认 IV）、
    // 顺序拼接分片为 .ts、4 路并发预取；仅支持点播（带 ENDLIST），直播流会明确报错。
    class HlsDownloader
    {
        DmTask task;
        public volatile bool Paused = false;
        public string Status = "";
        volatile bool stop = false;

        class Seg { public string Url; public string KeyUrl; public byte[] Iv; public int Seq; }

        public HlsDownloader(DmTask t) { task = t; }
        bool Stopped { get { return stop || Paused; } }

        public bool Run()
        {
            FileStream outFs = null;
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
                Status = "解析播放列表";
                task.Message = Status;
                string text = FetchText(task.Url);
                if (text == null) { Status = "无法获取播放列表"; task.Message = Status; return false; }

                // 主播放列表：选带宽最高的子列表
                for (int lv = 0; lv < 3 && text.IndexOf("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase) >= 0; lv++)
                {
                    string best = null; int bestBw = -1;
                    string[] lines = text.Replace("\r", "").Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string ln = lines[i].Trim();
                        if (!ln.StartsWith("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase)) continue;
                        int bw = 0;
                        Match mb = Regex.Match(ln, "BANDWIDTH=(\\d+)");
                        if (mb.Success) int.TryParse(mb.Groups[1].Value, out bw);
                        int j = i + 1;
                        while (j < lines.Length && (lines[j].Trim() == "" || lines[j].Trim().StartsWith("#"))) j++;
                        if (j < lines.Length)
                        {
                            string child = Abs(task.Url, lines[j].Trim());
                            if (bw > bestBw) { bestBw = bw; best = child; }
                        }
                    }
                    if (best == null) break;
                    string sub = FetchText(best);
                    if (sub == null) { Status = "无法获取子播放列表"; task.Message = Status; return false; }
                    task.Url = best;
                    text = sub;
                }

                bool hasEnd = text.IndexOf("#EXT-X-ENDLIST", StringComparison.OrdinalIgnoreCase) >= 0;
                int mediaSeq = 0;
                List<Seg> segs = new List<Seg>();
                string keyMethod = "", keyUri = null; string mapUri = null; byte[] pendingIv = null;
                string[] ls = text.Replace("\r", "").Split('\n');
                foreach (string raw in ls)
                {
                    string ln = raw.Trim();
                    if (ln.Length == 0) continue;
                    if (ln.StartsWith("#EXT-X-MEDIA-SEQUENCE:", StringComparison.OrdinalIgnoreCase))
                    { int.TryParse(ln.Substring(ln.IndexOf(':') + 1).Trim(), out mediaSeq); continue; }
                    if (ln.StartsWith("#EXT-X-KEY:", StringComparison.OrdinalIgnoreCase))
                    {
                        Match mm = Regex.Match(ln, "METHOD=([^,\\s]+)", RegexOptions.IgnoreCase);
                        keyMethod = mm.Success ? mm.Groups[1].Value.ToUpperInvariant() : "";
                        Match mu = Regex.Match(ln, "URI=\"([^\"]+)\"");
                        keyUri = mu.Success ? Abs(task.Url, mu.Groups[1].Value) : null;
                        Match mi = Regex.Match(ln, "IV=0[xX]([0-9A-Fa-f]+)");
                        pendingIv = mi.Success ? HexBytes(mi.Groups[1].Value) : null;
                        continue;
                    }
                    if (ln.StartsWith("#EXT-X-MAP:", StringComparison.OrdinalIgnoreCase))
                    {
                        Match mm2 = Regex.Match(ln, "URI=\"([^\"]+)\"");
                        if (mm2.Success) mapUri = Abs(task.Url, mm2.Groups[1].Value);
                        continue;
                    }
                    if (ln.StartsWith("#")) continue;
                    Seg sg = new Seg();
                    sg.Url = Abs(task.Url, ln);
                    sg.Seq = mediaSeq + segs.Count;
                    sg.KeyUrl = keyMethod == "AES-128" ? keyUri : null;
                    sg.Iv = pendingIv;
                    segs.Add(sg);
                }
                if (segs.Count == 0) { Status = "播放列表中没有分片"; task.Message = Status; return false; }
                if (!hasEnd) { Status = "直播流暂不支持（播放列表未结束）"; task.Message = Status; return false; }

                DmData.EnsureDirs();
                string temp = task.TempPath;
                string final = task.FullPath;
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                outFs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.Read);
                if (mapUri != null)
                {
                    byte[] init = FetchBytes(mapUri);
                    if (init != null && init.Length > 0) outFs.Write(init, 0, init.Length);
                }

                Dictionary<string, byte[]> keys = new Dictionary<string, byte[]>();
                object keyLock = new object();
                byte[][] slots = new byte[segs.Count][];
                object bufLock = new object();
                int next = 0, waitAt = 0;
                int workers = Math.Min(4, segs.Count);
                Thread[] ths = new Thread[workers];
                string workerErr = "";
                for (int w = 0; w < workers; w++)
                {
                    ths[w] = new Thread(delegate()
                    {
                        while (!Stopped)
                        {
                            int i;
                            lock (bufLock) { if (next >= segs.Count) return; i = next++; }
                            Seg sg = segs[i];
                            byte[] data = FetchBytes(sg.Url);
                            if (data == null) { lock (bufLock) { workerErr = "分片下载失败"; } Monitor.PulseAll(bufLock); return; }
                            if (sg.KeyUrl != null)
                            {
                                byte[] key;
                                lock (keyLock) keys.TryGetValue(sg.KeyUrl, out key);
                                if (key == null)
                                {
                                    key = FetchBytes(sg.KeyUrl);
                                    if (key == null || key.Length != 16) { lock (bufLock) { workerErr = "密钥获取失败"; } Monitor.PulseAll(bufLock); return; }
                                    lock (keyLock) keys[sg.KeyUrl] = key;
                                }
                                byte[] iv = sg.Iv;
                                if (iv == null)
                                {
                                    iv = new byte[16];
                                    iv[12] = (byte)(sg.Seq >> 24); iv[13] = (byte)(sg.Seq >> 16);
                                    iv[14] = (byte)(sg.Seq >> 8); iv[15] = (byte)sg.Seq;
                                }
                                data = AesDecrypt(data, key, iv);
                            }
                            lock (bufLock) { slots[i] = data; Monitor.PulseAll(bufLock); }
                        }
                    });
                    ths[w].IsBackground = true;
                    ths[w].Start();
                }

                long written = 0;
                task.Size = 0;
                while (waitAt < segs.Count)
                {
                    byte[] data = null;
                    lock (bufLock)
                    {
                        while (!Stopped && slots[waitAt] == null && workerErr == "" && !AllWorkersDead(ths)) Monitor.Wait(bufLock, 300);
                        data = slots[waitAt];
                        if (workerErr != "") { Status = workerErr; task.Message = Status; }
                    }
                    if (workerErr != "") { stop = true; break; }
                    if (Stopped) break;
                    if (data == null)
                    {
                        bool alive = AllWorkersDead(ths);
                        if (alive) continue;
                        if (data == null) { Status = "下载中断"; task.Message = Status; break; }
                    }
                    outFs.Write(data, 0, data.Length);
                    outFs.Flush();
                    written += data.Length;
                    task.Done = written;
                    task.Size = 0;
                    task.Speed = 0;
                    task.Message = "分片 " + (waitAt + 1) + "/" + segs.Count;
                    slots[waitAt] = null;
                    waitAt++;
                    if (waitAt % 3 == 0) { try { NotifyChanged(); } catch { } }
                }
                try { outFs.Close(); } catch { }
                outFs = null;
                if (Stopped || waitAt < segs.Count)
                {
                    Status = "已暂停";
                    task.Message = Status;
                    try { File.Delete(temp); } catch { }
                    return false;
                }
                if (File.Exists(final)) File.Delete(final);
                File.Move(temp, final);
                task.Size = written;
                task.Done = written;
                return true;
            }
            catch (Exception ex)
            {
                Status = "错误: " + ex.Message;
                task.Message = Status;
                try { if (outFs != null) outFs.Close(); } catch { }
                return false;
            }
            finally { stop = true; }
        }

        static bool AllWorkersDead(Thread[] ths)
        {
            foreach (Thread t in ths) if (t != null && t.IsAlive) return false;
            return true;
        }

        static void NotifyChanged()
        {
            try { DmEngine.RaiseChanged(); } catch { }
        }

        static string Abs(string baseUrl, string u)
        {
            try { return new Uri(new Uri(baseUrl), u).AbsoluteUri; } catch { return u; }
        }

        static byte[] HexBytes(string hex)
        {
            if (hex.Length % 2 == 1) hex = "0" + hex;
            byte[] b = new byte[Math.Min(16, hex.Length / 2)];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            if (b.Length < 16) { byte[] full = new byte[16]; Buffer.BlockCopy(b, 0, full, 16 - b.Length, b.Length); return full; }
            return b;
        }

        static byte[] AesDecrypt(byte[] data, byte[] key, byte[] iv)
        {
            try
            {
                using (AesManaged aes = new AesManaged())
                {
                    aes.KeySize = 128; aes.BlockSize = 128;
                    aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                    aes.Key = key; aes.IV = iv;
                    using (ICryptoTransform dec = aes.CreateDecryptor())
                        return dec.TransformFinalBlock(data, 0, data.Length);
                }
            }
            catch { return data; }
        }

        HttpWebRequest Req(string url)
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = string.IsNullOrEmpty(task.UserAgent) ? "Mozilla/5.0 (Windows NT; GeGeWu Downloader)" : task.UserAgent;
            if (!string.IsNullOrEmpty(task.Referer)) { try { r.Referer = task.Referer; } catch { } }
            if (!string.IsNullOrEmpty(task.CookieHeader)) { try { r.Headers["Cookie"] = task.CookieHeader; } catch { } }
            r.Timeout = 20000;
            r.ReadWriteTimeout = 30000;
            r.AllowAutoRedirect = true;
            r.KeepAlive = true;
            return r;
        }

        string FetchText(string url)
        {
            byte[] b = FetchBytes(url);
            return b == null ? null : Encoding.UTF8.GetString(b);
        }

        byte[] FetchBytes(string url)
        {
            for (int attempt = 0; attempt < 2 && !Stopped; attempt++)
            {
                try
                {
                    HttpWebRequest r = Req(url);
                    using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
                    using (Stream st = resp.GetResponseStream())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = st.Read(buf, 0, buf.Length)) > 0) { if (Stopped) return null; ms.Write(buf, 0, n); }
                        return ms.ToArray();
                    }
                }
                catch { if (attempt == 0) Thread.Sleep(400); }
            }
            return null;
        }
    }


    // ===================== 格格极磁：手机扫码投任务（局域网网页 + 二维码） =====================
    static class DmWebAdd
    {
        static TcpListener server;
        static volatile bool running;
        public static int Port = 0;
        public static string Token = "";
        public static int Added = 0;
        public static event Action Changed;

        public static bool Running { get { return running; } }
        public static string Url { get { return running ? "http://" + CsNet.LocalIP() + ":" + Port + "/?t=" + Token : ""; } }

        static string NewToken()
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            Random rnd = new Random(Guid.NewGuid().GetHashCode());
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < 6; i++) sb.Append(chars[rnd.Next(chars.Length)]);
            return sb.ToString();
        }

        public static bool Start()
        {
            if (running) return true;
            Token = NewToken();
            Added = 0;
            server = null;
            for (int p = 48920; p <= 48929; p++)
            {
                try
                {
                    TcpListener l = new TcpListener(IPAddress.Any, p);
                    l.Start();
                    server = l; Port = p;
                    break;
                }
                catch { }
            }
            if (server == null) return false;
            running = true;
            Thread th = new Thread(AcceptLoop);
            th.IsBackground = true;
            th.Name = "GeGeWu-DmWebAdd";
            th.Start();
            Raise();
            return true;
        }

        public static void Stop()
        {
            running = false;
            try { if (server != null) server.Stop(); } catch { }
            server = null;
            Raise();
        }

        static void Raise()
        {
            try { Action h = Changed; if (h != null) h(); } catch { }
        }

        static void AcceptLoop()
        {
            while (running)
            {
                TcpClient c;
                try { c = server.AcceptTcpClient(); }
                catch { break; }
                try { ThreadPool.QueueUserWorkItem(delegate(object o) { try { Serve((TcpClient)o); } catch { } finally { try { ((TcpClient)o).Close(); } catch { } } }, c); }
                catch { try { c.Close(); } catch { } }
            }
        }

        static string ReadLine(Stream s)
        {
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) return sb.Length == 0 ? null : sb.ToString();
                if (b == '\n') break;
                if (b != '\r') sb.Append((char)b);
                if (sb.Length > 8192) break;
            }
            return sb.ToString();
        }

        static Dictionary<string, string> ParseQuery(string q)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(q)) return d;
            foreach (string part in q.Split('&'))
            {
                int eq = part.IndexOf('=');
                string k = eq >= 0 ? part.Substring(0, eq) : part;
                string v = eq >= 0 ? part.Substring(eq + 1) : "";
                try { k = Uri.UnescapeDataString(k.Replace('+', ' ')); v = Uri.UnescapeDataString(v.Replace('+', ' ')); } catch { }
                d[k] = v;
            }
            return d;
        }

        static void Reply(NetworkStream ns, int code, string type, string body)
        {
            byte[] b = Encoding.UTF8.GetBytes(body ?? "");
            string head = "HTTP/1.1 " + code + " " + (code == 200 ? "OK" : code == 403 ? "Forbidden" : "Error") + "\r\n"
                + "Content-Type: " + type + "\r\n"
                + "Content-Length: " + b.Length + "\r\n"
                + "Cache-Control: no-store\r\n"
                + "Connection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(head);
            ns.Write(hb, 0, hb.Length);
            ns.Write(b, 0, b.Length);
            ns.Flush();
        }

        public static bool IsDownloadUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            url = url.Trim();
            return url.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("ed2k://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase);
        }

        static void Serve(TcpClient client)
        {
            client.ReceiveTimeout = 15000;
            client.SendTimeout = 10000;
            NetworkStream ns = client.GetStream();
            string reqLine = ReadLine(ns);
            if (string.IsNullOrEmpty(reqLine)) return;
            string[] parts = reqLine.Split(' ');
            string method = parts.Length > 0 ? parts[0].ToUpperInvariant() : "";
            string target = parts.Length > 1 ? parts[1] : "/";
            int qi = target.IndexOf('?');
            string path = qi >= 0 ? target.Substring(0, qi) : target;
            string query = qi >= 0 ? target.Substring(qi + 1) : "";
            Dictionary<string, string> qs = ParseQuery(query);

            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                string ln = ReadLine(ns);
                if (ln == null || ln == "") break;
                int c = ln.IndexOf(':');
                if (c > 0) headers[ln.Substring(0, c).Trim()] = ln.Substring(c + 1).Trim();
            }
            long clen = 0;
            string cl;
            if (headers.TryGetValue("Content-Length", out cl)) long.TryParse(cl, out clen);

            if (method == "GET" && (path == "/" || path == "/index.html"))
            {
                Reply(ns, 200, "text/html; charset=utf-8", PageHtml(qs.ContainsKey("t") ? qs["t"] : ""));
                return;
            }
            if (method == "GET" && path == "/favicon.ico") { Reply(ns, 204, "image/x-icon", ""); return; }

            string t = qs.ContainsKey("t") ? qs["t"] : "";
            if (!string.Equals(t, Token, StringComparison.Ordinal))
            {
                Reply(ns, 403, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"bad_token\"}");
                return;
            }
            if (method == "POST" && path == "/add")
            {
                if (clen <= 0 || clen > 65536) { Reply(ns, 400, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"bad_len\"}"); return; }
                byte[] buf = new byte[(int)clen];
                int got = 0;
                while (got < buf.Length) { int n = ns.Read(buf, got, buf.Length - got); if (n <= 0) break; got += n; }
                string url = Encoding.UTF8.GetString(buf, 0, got).Replace("\0", "").Trim();
                if (!IsDownloadUrl(url)) { Reply(ns, 400, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"bad_url\"}"); return; }
                string nm = qs.ContainsKey("name") ? qs["name"].Trim() : "";
                DmTask task = DmData.Add(url, nm, I18n.T("dmFromPhone"));
                Added++;
                try { DmEngine.RaiseChanged(); } catch { }
                Raise();
                string json = "{\"ok\":true,\"name\":\"" + JsonEsc(task != null ? task.FileName : "") + "\"}";
                Reply(ns, 200, "application/json; charset=utf-8", json);
                return;
            }
            Reply(ns, 404, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"not_found\"}");
        }

        static string JsonEsc(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }

        static string PageHtml(string t)
        {
            StringBuilder h = new StringBuilder();
            h.Append("<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">");
            h.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>");
            h.Append(I18n.T("dmQrTitle"));
            h.Append("</title><style>");
            h.Append("body{margin:0;padding:18px;font-family:-apple-system,'PingFang SC','Microsoft YaHei',sans-serif;background:#f5f6fa;color:#1f2430}");
            h.Append("h1{font-size:19px;margin:4px 0 12px}p{color:#6b7280;font-size:13px;line-height:1.6;margin:8px 0}");
            h.Append("textarea{width:100%;box-sizing:border-box;height:110px;padding:10px;border:1px solid #d5d9e2;border-radius:10px;font-size:14px;resize:vertical;background:#fff;color:#1f2430}");
            h.Append("button{width:100%;margin-top:10px;padding:12px;border:0;border-radius:10px;background:#2f6bff;color:#fff;font-size:15px;font-weight:600}");
            h.Append("button:disabled{opacity:.6}.msg{margin-top:12px;font-size:13px;padding:10px;border-radius:8px;background:#fff;border:1px solid #e5e7eb;display:none}");
            h.Append(".ok{color:#15803d}.err{color:#b91c1c}</style></head><body>");
            h.Append("<h1>").Append(I18n.T("dmQrTitle")).Append("</h1>");
            h.Append("<p>").Append(I18n.T("dmQrPageHint")).Append("</p>");
            h.Append("<textarea id=\"u\" placeholder=\"magnet:?xt=urn:btih:...&#10;ed2k://|file|name.iso|123456|HASH|/&#10;https://example.com/a.mp4\"></textarea>");
            h.Append("<button id=\"b\" onclick=\"send()\">").Append(I18n.T("dmQrSubmit")).Append("</button>");
            h.Append("<div id=\"m\" class=\"msg\"></div>");
            h.Append("<script>var T='").Append(t.Replace("'", "")).Append("';");
            h.Append("function send(){var u=document.getElementById('u').value.trim();var m=document.getElementById('m');");
            h.Append("if(!u){m.style.display='block';m.className='msg err';m.textContent='")
             .Append(I18n.T("dmQrEmpty")).Append("';return;}");
            h.Append("var b=document.getElementById('b');b.disabled=true;m.style.display='none';");
            h.Append("fetch('/add?t='+T,{method:'POST',body:u}).then(function(r){return r.json();}).then(function(j){");
            h.Append("b.disabled=false;m.style.display='block';");
            h.Append("if(j.ok){m.className='msg ok';m.textContent='")
             .Append(I18n.T("dmQrOkPrefix")).Append("'+j.name;document.getElementById('u').value='';}");
            h.Append("else{m.className='msg err';m.textContent='")
             .Append(I18n.T("dmQrBad")).Append("';}}).catch(function(){b.disabled=false;m.style.display='block';m.className='msg err';m.textContent='")
             .Append(I18n.T("dmQrNetErr")).Append("';});}");
            h.Append("</script></body></html>");
            return h.ToString();
        }
    }

    // 手机扫码投任务窗口：展示二维码与地址，关闭即停止服务
    class DmQrForm : Form
    {
        Label urlLab, countLab;
        PictureBox qr;
        System.Windows.Forms.Timer timer;

        public DmQrForm()
        {
            Icon = Ui.AppIcon();
            // 面板内已有大标题，标题栏只保留 logo
            Text = "";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Dpi.S(380), Dpi.S(480));
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            Font = new Font("Microsoft YaHei", 9f);

            Label title = new Label();
            title.Text = I18n.T("dmQrTitle");
            title.Font = new Font("Microsoft YaHei", 12f, FontStyle.Bold);
            title.ForeColor = Theme.Text; title.AutoSize = true;
            title.Location = new Point(Dpi.S(20), Dpi.S(16));
            Controls.Add(title);

            qr = new PictureBox();
            qr.SizeMode = PictureBoxSizeMode.Zoom;
            qr.BackColor = Color.White;
            qr.SetBounds(Dpi.S(70), Dpi.S(58), Dpi.S(240), Dpi.S(240));
            Controls.Add(qr);

            urlLab = new Label();
            urlLab.AutoSize = false;
            urlLab.TextAlign = ContentAlignment.MiddleCenter;
            urlLab.ForeColor = Theme.Hint;
            urlLab.Font = new Font("Consolas", 8.5f);
            urlLab.SetBounds(Dpi.S(12), Dpi.S(306), Dpi.S(356), Dpi.S(22));
            Controls.Add(urlLab);

            Label hint = new Label();
            hint.AutoSize = false;
            hint.ForeColor = Theme.Hint;
            hint.TextAlign = ContentAlignment.TopCenter;
            hint.Font = new Font("Microsoft YaHei", 8.5f);
            hint.SetBounds(Dpi.S(20), Dpi.S(334), Dpi.S(340), Dpi.S(56));
            hint.Text = I18n.T("dmQrHint");
            Controls.Add(hint);

            countLab = new Label();
            countLab.AutoSize = false;
            countLab.TextAlign = ContentAlignment.MiddleCenter;
            countLab.ForeColor = Theme.Text;
            countLab.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            countLab.SetBounds(Dpi.S(20), Dpi.S(392), Dpi.S(340), Dpi.S(22));
            Controls.Add(countLab);

            Button close = Ui.ModernButton(I18n.T("close"), false);
            close.SetBounds(Dpi.S(140), Dpi.S(426), Dpi.S(100), Dpi.S(32));
            close.Click += delegate { Close(); };
            Controls.Add(close);

            Shown += delegate { StartService(); };
            FormClosed += delegate
            {
                try { if (timer != null) { timer.Stop(); timer.Dispose(); } } catch { }
                try { DmWebAdd.Changed -= OnChanged; } catch { }
                try { DmWebAdd.Stop(); } catch { }
            };
            DmWebAdd.Changed += OnChanged;
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 1000;
            timer.Tick += delegate { if (!IsDisposed) RefreshCount(); };
            timer.Start();
        }

        void OnChanged()
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((MethodInvoker)delegate { RefreshCount(); });
            }
            catch { }
        }

        void StartService()
        {
            if (!DmWebAdd.Start())
            {
                urlLab.Text = I18n.T("dmQrOpenFail");
                return;
            }
            string url = DmWebAdd.Url;
            urlLab.Text = url;
            try { qr.Image = QrCode.Render(url, 5, 2); } catch { }
            RefreshCount();
        }

        void RefreshCount()
        {
            countLab.Text = I18n.F("dmQrCountFmt", DmWebAdd.Added);
        }
    }

}
