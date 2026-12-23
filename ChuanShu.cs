using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Media;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace DesktopGrids
{
    // ===================== 格格传书：协议与本机信息 =====================
    static class CsNet
    {
        public static int UdpPort { get { return AppData.CliUdpPort > 0 ? AppData.CliUdpPort : (AppData.CsUdpPort > 0 ? AppData.CsUdpPort : 2426); } }
        public static int TcpPort { get { return AppData.CliTcpPort > 0 ? AppData.CliTcpPort : (AppData.CsTcpPort > 0 ? AppData.CsTcpPort : 2425); } }
        public const string Magic = "GGCS1";

        class NicInfo { public string Ip = ""; public string Mask = ""; public string Broadcast = ""; public bool HasGateway; public bool Apipa; public int Metric; }

        // 枚举已连通的 IPv4 网卡：优先有默认网关、非 169.254 自动地址、跃点数小的网卡。
        // 这样多网卡 / 虚拟机 / VPN 环境下不会误把 vEthernet 或失效网卡当作本机内网 IP。
        static List<NicInfo> Nics()
        {
            List<NicInfo> l = new List<NicInfo>();
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface ni in nics)
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    bool gw = false;
                    try
                    {
                        foreach (GatewayIPAddressInformation g in props.GatewayAddresses)
                            if (g.Address != null && g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) { gw = true; break; }
                    }
                    catch { }
                    int metric = 0;
                    try { IPv4InterfaceProperties p4 = props.GetIPv4Properties(); if (p4 != null) metric = p4.Index; } catch { }
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address == null || ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("127.")) continue;
                        NicInfo info = new NicInfo();
                        info.Ip = ip; info.HasGateway = gw; info.Metric = metric;
                        info.Apipa = ip.StartsWith("169.254.");
                        try
                        {
                            if (ua.IPv4Mask != null)
                            {
                                info.Mask = ua.IPv4Mask.ToString();
                                byte[] a = ua.Address.GetAddressBytes();
                                byte[] m = ua.IPv4Mask.GetAddressBytes();
                                if (a.Length == 4 && m.Length == 4)
                                {
                                    byte[] b = new byte[4];
                                    for (int i = 0; i < 4; i++) b[i] = (byte)((a[i] & m[i]) | (~m[i]));
                                    info.Broadcast = new IPAddress(b).ToString();
                                }
                            }
                        }
                        catch { }
                        l.Add(info);
                    }
                }
            }
            catch { }
            l.Sort(delegate(NicInfo x, NicInfo y)
            {
                int c = x.Apipa.CompareTo(y.Apipa);
                if (c != 0) return c;
                c = y.HasGateway.CompareTo(x.HasGateway);
                if (c != 0) return c;
                return x.Metric.CompareTo(y.Metric);
            });
            return l;
        }

        public static string LocalIP()
        {
            if (!string.IsNullOrEmpty(AppData.CsIP)) return AppData.CsIP.Trim();
            try
            {
                foreach (NicInfo n in Nics())
                    if (!n.Apipa && !string.IsNullOrEmpty(n.Ip)) return n.Ip;
            }
            catch { }
            try
            {
                IPAddress[] addrs = Dns.GetHostAddresses(Dns.GetHostName());
                foreach (IPAddress a in addrs)
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && !a.ToString().StartsWith("169.254."))
                        return a.ToString();
            }
            catch { }
            return "127.0.0.1";
        }

        public static string Uid()
        {
            // 同一台机器上可能跑多个实例（双端口自测），用 PID 区分身份，避免被当作自己跳过
            return LocalIP() + ":" + System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        // 从身份串（IP:PID）取回裸 IP，用于 TCP 连接
        public static string IpOf(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return LocalIP();
            int colon = uid.IndexOf(':');
            return colon >= 0 ? uid.Substring(0, colon) : uid;
        }

        public static string DisplayName()
        {
            if (!string.IsNullOrEmpty(AppData.CsNick)) return CsUi.ClipNick(AppData.CsNick);
            string ip = LocalIP();
            int dot = ip.LastIndexOf('.');
            if (AppData.Lang == "en") return "GeGe" + (dot >= 0 ? ip.Substring(dot + 1) : "");
            return "格格" + (dot >= 0 ? ip.Substring(dot + 1) : "友");
        }

        public static string DataDir()
        {
            string d = Path.Combine(AppData.DataRoot, "chuanshu");
            Directory.CreateDirectory(d);
            return d;
        }

        public static string[] LocalIps()
        {
            List<string> ips = new List<string>();
            try
            {
                foreach (NicInfo n in Nics())
                    if (!n.Apipa && !string.IsNullOrEmpty(n.Ip) && !ips.Contains(n.Ip)) ips.Add(n.Ip);
            }
            catch { }
            if (ips.Count == 0)
            {
                try
                {
                    foreach (IPAddress a in Dns.GetHostAddresses(Dns.GetHostName()))
                    {
                        string s = a.ToString();
                        if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a) && !s.StartsWith("169.254.") && !ips.Contains(s)) ips.Add(s);
                    }
                }
                catch { }
            }
            return ips.ToArray();
        }

        // 各实际内网网卡的定向广播地址（如 192.168.77.255）+ 有限广播 255.255.255.255。
        // 仅发 255.255.255.255 时，Windows 可能从错误网卡（VPN/虚拟网卡）发出而搜不到同网段同事。
        public static string LocalIpForBroadcast(string broadcast)
        {
            try
            {
                foreach (NicInfo n in Nics())
                    if (!n.Apipa && string.Equals(n.Broadcast, broadcast, StringComparison.Ordinal)) return n.Ip;
            }
            catch { }
            return "";
        }

        public static string[] BroadcastTargets()
        {
            List<string> targets = new List<string>();
            try
            {
                foreach (NicInfo n in Nics())
                {
                    if (n.Apipa || string.IsNullOrEmpty(n.Broadcast)) continue;
                    if (string.Equals(n.Broadcast, n.Ip, StringComparison.Ordinal)) continue;
                    if (!targets.Contains(n.Broadcast)) targets.Add(n.Broadcast);
                }
            }
            catch { }
            if (!targets.Contains("255.255.255.255")) targets.Add("255.255.255.255");
            return targets.ToArray();
        }

        public static bool MatchSubnet(string uid)
        {
            if (string.IsNullOrEmpty(AppData.CsSubnet)) return true;
            if (string.IsNullOrEmpty(uid)) return false;
            string ip = IpOf(uid);
            string[] p = AppData.CsSubnet.Split('.');
            string[] a = ip.Split('.');
            if (p.Length != 4 || a.Length != 4) return true;
            for (int i = 0; i < 4; i++)
            {
                if (p[i] == "*") continue;
                if (!string.Equals(p[i], a[i], StringComparison.Ordinal)) return false;
            }
            return true;
        }

        // 接收归档子目录：none / sender / date / both（发送人\日期）
        public static string ArchiveSub(string senderUid, string senderName)
        {
            string mode = AppData.CsArchive ?? "";
            if (mode.Length == 0 || mode == "none") return "";
            string who = !string.IsNullOrEmpty(senderName) ? senderName : "";
            if (who.Length == 0 && !string.IsNullOrEmpty(senderUid))
            {
                CsPeer pp = null;
                lock (CsStore.Peers) CsStore.Peers.TryGetValue(senderUid, out pp);
                if (pp != null && !string.IsNullOrEmpty(pp.Name)) who = pp.Name;
                if (who.Length == 0) who = senderUid;
            }
            foreach (char c in Path.GetInvalidFileNameChars()) who = who.Replace(c, '_');
            who = who.Trim().TrimEnd('.');
            if (who.Length == 0) who = "好友";
            string date = DateTime.Now.ToString("yyyy-MM-dd");
            if (mode == "sender") return who;
            if (mode == "date") return date;
            return Path.Combine(who, date);
        }

        // 某条消息里的文件保存目录（FileDone 的 Extra 以 arc:<子目录> 记录归档目录）
        public static string SaveDirOf(CsMessage m)
        {
            string dir = SaveDir();
            string sub = m == null ? "" : (m.Extra ?? "");
            if (!sub.StartsWith("arc:")) return dir;
            sub = sub.Substring(4);
            if (sub.Length == 0) return dir;
            return Path.Combine(dir, sub);
        }

        // 在接收目录（含归档子目录）中找已保存的文件
        public static string FindSavedPath(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return "";
            string dir = SaveDir();
            string p = Path.Combine(dir, fileName);
            try { if (File.Exists(p)) return p; } catch { }
            try
            {
                string[] hits = Directory.GetFiles(dir, Path.GetFileName(fileName), SearchOption.AllDirectories);
                if (hits.Length > 0) return hits[0];
            }
            catch { }
            return p;
        }

        public static string SaveDir()
        {
            if (!string.IsNullOrEmpty(AppData.CsSavePath))
            {
                try { Directory.CreateDirectory(AppData.CsSavePath); } catch { }
                return AppData.CsSavePath;
            }
            // 默认存到程序安装目录下的“接收文件”，首次使用时自动创建
            string d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "接收文件");
            try
            {
                Directory.CreateDirectory(d);
                return d;
            }
            catch
            {
                // 安装目录不可写时回退到用户数据目录，保证自动接收不中断
                d = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeGeWu"), "接收文件");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        // 简易字典序列化：Text 等含换行/unicode 的字段走 Base64
        public static string Ser(Dictionary<string, string> d)
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in d)
            {
                string v = kv.Value ?? "";
                if (kv.Key == "Text" || kv.Key == "Name" || kv.Key == "Sign" || kv.Key == "Topic")
                    v = Convert.ToBase64String(Encoding.UTF8.GetBytes(v));
                sb.Append(kv.Key).Append('=').Append(v).Append('\n');
            }
            return sb.ToString();
        }

        public static Dictionary<string, string> DeSer(string text)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            foreach (string raw in text.Split('\n'))
            {
                if (raw.Length == 0) continue;
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq);
                string v = raw.Substring(eq + 1);
                if (k == "Text" || k == "Name" || k == "Sign" || k == "Topic")
                {
                    try { v = Encoding.UTF8.GetString(Convert.FromBase64String(v)); }
                    catch { }
                }
                d[k] = v;
            }
            return d;
        }

        public static string Get(Dictionary<string, string> d, string k, string def)
        {
            string v;
            return d.TryGetValue(k, out v) ? v : def;
        }
    }

    // ===================== 数据模型 =====================
    class CsPeer
    {
        public string Uid;
        public string Name;
        public string IP;
        public string Status;
        public string Sign;
        public string AvatarKey;
        public string Avatar;
        public string AvatarData;
        public int TcpPort;
        public long LastSeen;
        public bool IsSelf;
        public string Group = "我的好友";   // 好友分组（好友管理器可改）
        public string Remark = "";          // 好友备注（好友管理器可改，peers.txt 第 9 字段）
        // 个人形象（与头像分开）：对端是否设置过、选的是男/女、季节穿搭；FigureData 仅兼容旧版自定义图片
        public bool FigureSet;
        public string FigureGender = "";
        public string FigureOutfit = "";
        public string FigureData = "";
        public int Level = -1;              // 对端格格坞等级索引（0-21）；-1=未知，随 Hello 广播同步
        public bool Pinned;                 // S1：置顶该好友（本地偏好，peers.txt 第 11 字段）
        public bool Special;                // S1：特别关心该好友（本地偏好，peers.txt 第 12 字段）
    }

    class CsGroup
    {
        public string Id;
        public string Name;
        public string Owner;
        public string Topic = "";
        public string Notice = "";            // 群公告（群主可编辑，随 GroupOp notice 广播）
        public List<string> Admins = new List<string>();
        public List<string> Members = new List<string>();
        public bool Pinned;                   // S1：置顶该群（本地偏好，groups.txt 第 7 字段）
    }

    // 群文件登记项（谁在群里共享过哪个文件；Path 仅分享人本机有效）
    class GroupFileInfo
    {
        public string Name = "";
        public long Size = 0;
        public string Sender = "";
        public string SenderName = "";
        public string Time = "";
        public string Path = "";
    }

    class CsMessage
    {
        public string Id = "";
        public string Type = "";      // Hello Chat Group FileOffer FileAccept FileRefuse FileStart FileDone Shake GroupOp Ping
        public string From = "";
        public string To = "";
        public string Group = "";
        public string Text = "";
        public string FileName = "";
        public long FileSize;
        public long FileOffset;
        public string AvatarKey = "";
        public string Name = "";
        public string Sign = "";
        public string Op = "";
        public string Extra = "";
        public string AvatarData = "";
        public string Status = "";
        public string Level = "";          // 发送方等级索引（随消息广播，空=未携带）
        public int TcpPort;
        public bool Read;                  // 已读回执：对方是否已读我发出的这条消息（仅我发出的消息有意义）
        public bool FigureSet;             // 发送方的「个人形象」设置（与头像无关）
        public string FigureGender = "";   // male / female
        public string FigureOutfit = "";   // spring / summer / autumn / winter
        public string FigureData = "";     // 旧版自定义形象图片（新版恒为空，仅兼容读取）
        public DateTime Time = DateTime.Now;

        public Dictionary<string, string> ToDict()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            d["Type"] = Type; d["From"] = From; d["To"] = To; d["Group"] = Group ?? "";
            d["Text"] = Text ?? ""; d["FileName"] = FileName ?? "";
            d["FileSize"] = FileSize.ToString(); d["FileOffset"] = FileOffset.ToString();
            d["AvatarKey"] = AvatarKey ?? ""; d["Name"] = Name ?? ""; d["Sign"] = Sign ?? "";
            d["Op"] = Op ?? ""; d["Extra"] = Extra ?? ""; d["Id"] = Id ?? "";
            d["AvatarData"] = AvatarData ?? ""; d["TcpPort"] = TcpPort.ToString();
            d["Status"] = Status ?? "";
            // 等级随消息广播：本机发出的消息自动带上当前等级；转发/存盘保留原值不覆盖
            string lv = Level;
            if (string.IsNullOrEmpty(lv) && From == CsNet.Uid()) lv = DesktopGrids.Level.Index().ToString();
            d["Level"] = lv ?? "";
            d["Read"] = Read ? "1" : "0";
            d["FigureSet"] = FigureSet ? "1" : "0";
            d["FigureGender"] = FigureGender ?? "";
            d["FigureOutfit"] = FigureOutfit ?? "";
            d["FigureData"] = FigureData ?? "";
            d["TimeTicks"] = Time.Ticks.ToString();
            return d;
        }

        public static CsMessage FromDict(Dictionary<string, string> d)
        {
            CsMessage m = new CsMessage();
            m.Type = CsNet.Get(d, "Type", "Chat");
            m.From = CsNet.Get(d, "From", "");
            m.To = CsNet.Get(d, "To", "");
            m.Group = CsNet.Get(d, "Group", "");
            m.Text = CsNet.Get(d, "Text", "");
            m.FileName = CsNet.Get(d, "FileName", "");
            long sz, off;
            long.TryParse(CsNet.Get(d, "FileSize", "0"), out sz); m.FileSize = sz;
            long.TryParse(CsNet.Get(d, "FileOffset", "0"), out off); m.FileOffset = off;
            m.AvatarKey = CsNet.Get(d, "AvatarKey", "");
            m.Name = CsNet.Get(d, "Name", "");
            m.Sign = CsNet.Get(d, "Sign", "");
            m.Op = CsNet.Get(d, "Op", "");
            m.Extra = CsNet.Get(d, "Extra", "");
            m.Id = CsNet.Get(d, "Id", "");
            m.AvatarData = CsNet.Get(d, "AvatarData", "");
            m.Status = CsNet.Get(d, "Status", "");
            m.Level = CsNet.Get(d, "Level", "");
            m.Read = CsNet.Get(d, "Read", "0") != "0";
            m.FigureSet = CsNet.Get(d, "FigureSet", "0") != "0";
            m.FigureGender = CsNet.Get(d, "FigureGender", "");
            m.FigureOutfit = CsNet.Get(d, "FigureOutfit", "");
            m.FigureData = CsNet.Get(d, "FigureData", "");
            int tp; int.TryParse(CsNet.Get(d, "TcpPort", "0"), out tp); m.TcpPort = tp;
            long ticks;
            if (long.TryParse(CsNet.Get(d, "TimeTicks", "0"), out ticks) && ticks > 0) m.Time = new DateTime(ticks);
            return m;
        }
    }

    // ===================== 本地存储 =====================
    static class CsStore
    {
        public static Dictionary<string, CsPeer> Peers = new Dictionary<string, CsPeer>();
        public static Dictionary<string, CsGroup> Groups = new Dictionary<string, CsGroup>();
        public static Dictionary<string, List<CsMessage>> History = new Dictionary<string, List<CsMessage>>();
        public static List<string> Recent = new List<string>();
        public static HashSet<string> Blocked = new HashSet<string>();
        public static List<string> ContactGroups = new List<string> { "我的好友", "同事", "其他" };
        public static event Action OnChanged;

        // 默认分组名以中文存盘；英文界面只换显示，不改数据
        public static string GroupLabel(string g)
        {
            if (AppData.Lang == "en")
            {
                if (g == "我的好友") return "My friends";
                if (g == "同事") return "Colleagues";
                if (g == "其他") return "Other";
            }
            return g;
        }

        public static void RaiseChanged() { if (OnChanged != null) OnChanged(); }

        // ---------- 界面小设置（贴边自动隐藏等） ----------
        public static bool PanAutoHide = true;   // 默认开启：鼠标移到顶部就下来，移开自动收起

        public static void LoadUi()
        {
            try
            {
                string f = SafeFile("ui.txt");
                if (!File.Exists(f)) return;
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    string s = line.Trim();
                    if (s.StartsWith("panAutoHide=")) PanAutoHide = s.EndsWith("1");
                }
            }
            catch { }
        }

        public static void SaveUi()
        {
            try
            {
                File.WriteAllText(SafeFile("ui.txt"),
                    "panAutoHide=" + (PanAutoHide ? "1" : "0") + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        public static string ConvId(string peerOrGroup) { return peerOrGroup; }

        public static List<CsMessage> Hist(string conv)
        {
            List<CsMessage> l;
            if (!History.TryGetValue(conv, out l)) { l = new List<CsMessage>(); History[conv] = l; }
            return l;
        }

        static void Touch(string conv)
        {
            if (string.IsNullOrEmpty(conv)) return;
            if (Recent.Contains(conv)) Recent.Remove(conv);
            Recent.Insert(0, conv);
            if (Recent.Count > 30) Recent.RemoveAt(Recent.Count - 1);
        }

        public static bool IsBlocked(string uid)
        {
            return !string.IsNullOrEmpty(uid) && Blocked.Contains(uid);
        }

        public static void Add(CsMessage m)
        {
            string conv = !string.IsNullOrEmpty(m.Group) ? m.Group : (m.To == CsNet.Uid() ? m.From : m.To);
            if (string.IsNullOrEmpty(conv)) conv = m.From;
            if (conv == CsNet.Uid()) conv = "self";   // 和自己聊天用固定会话名，重启后记录不会丢
            if (string.IsNullOrEmpty(m.Id)) m.Id = Guid.NewGuid().ToString("N");
            Hist(conv).Add(m);
            Touch(conv);
            SaveHistory(conv);
            SaveRecent();
            RaiseChanged();
        }

        // 系统提示（如"已补发 N 条离线消息"）：只入库、渲染成居中灰字，不参与未读/已读回执
        // 会话内是否已有相同 Id 的消息（离线补发重发时用于去重）
        public static bool HasId(string conv, string id)
        {
            if (string.IsNullOrEmpty(conv) || string.IsNullOrEmpty(id)) return false;
            List<CsMessage> l;
            if (!History.TryGetValue(conv, out l)) return false;
            foreach (CsMessage m in l) if (m.Id == id) return true;
            return false;
        }

        public static void AddSys(string conv, string text)
        {
            if (string.IsNullOrEmpty(conv) || string.IsNullOrEmpty(text)) return;
            CsMessage m = new CsMessage();
            m.Type = "Sys"; m.Text = text; m.From = CsNet.Uid(); m.To = conv;
            m.Id = Guid.NewGuid().ToString("N"); m.Time = DateTime.Now;
            Hist(conv).Add(m);
            SaveHistory(conv);
            RaiseChanged();
        }

        public static CsPeer SelfPeer()
        {
            CsPeer p = new CsPeer();
            p.Uid = CsNet.Uid(); p.IP = CsNet.LocalIP(); p.IsSelf = true;
            p.Name = CsNet.DisplayName(); p.Status = AppData.CsStatus;
            p.Sign = AppData.CsSign; p.AvatarKey = AppData.CsAvatarKey; p.Avatar = AppData.CsAvatar;
            p.FigureSet = AppData.CsFigureSet; p.FigureGender = AppData.CsAvatarGender;
            p.FigureOutfit = FigureArt.OutfitOf(AppData.CsFigureOutfit); p.FigureData = "";
            return p;
        }

        // ---------- 落盘持久化 ----------
        static string Dir() { return CsNet.DataDir(); }

        static string SafeFile(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return Path.Combine(Dir(), name);
        }

        static void ParsePeerLine(string line)
        {
            string[] a = line.Split('|');
            if (a.Length < 2) return;
            CsPeer p = new CsPeer();
            p.Uid = a[0]; p.IP = a[1];
            p.Name = a.Length > 2 ? a[2] : a[0];
            p.Status = a.Length > 3 ? a[3] : "offline";
            if (p.Status == "online" || p.Status == "away" || p.Status == "busy" || p.Status == "qme" || p.Status == "dnd") p.Status = "offline";
            p.Sign = a.Length > 4 ? a[4] : "";
            p.AvatarKey = a.Length > 5 ? a[5] : "";
            p.Avatar = a.Length > 6 ? a[6] : "";
            p.Group = a.Length > 7 && a[7].Trim().Length > 0 ? a[7].Trim() : ContactGroups[0];
            if (!ContactGroups.Contains(p.Group)) ContactGroups.Add(p.Group);
            p.Remark = a.Length > 8 ? a[8] : "";   // 旧数据无第 9 字段时留空
            int lv;                              // 第 10 字段：对端等级，旧数据无该字段时为 -1
            p.Level = a.Length > 9 && int.TryParse(a[9], out lv) && lv >= 0 && lv < Level.Count ? lv : -1;
            p.Pinned = a.Length > 10 && a[10] == "1";   // 第 11 字段：置顶（旧数据无=不置顶）
            p.Special = a.Length > 11 && a[11] == "1";  // 第 12 字段：特别关心（旧数据无=否）
            Peers[p.Uid] = p;
        }

        static void ParseGroupLine(string line)
        {
            string[] a = line.Split('|');
            if (a.Length < 3) return;
            CsGroup g = new CsGroup();
            g.Id = a[0]; g.Name = a[1]; g.Owner = a[2];
            g.Topic = a.Length > 3 ? a[3] : "";
            if (a.Length > 5 && a[5].Length > 0)
            {
                try { g.Notice = Encoding.UTF8.GetString(Convert.FromBase64String(a[5])); } catch { g.Notice = ""; }
            }
            if (a.Length > 4) foreach (string mem in a[4].Split(',')) if (mem.Length > 0) g.Members.Add(mem);
            if (!g.Members.Contains(CsNet.Uid())) g.Members.Add(CsNet.Uid());
            g.Pinned = a.Length > 6 && a[6] == "1";   // 第 7 字段：置顶该群（旧数据无=否）
            Groups[g.Id] = g;
        }

        static string HistKey(string conv, int index)
        {
            return conv + "\u0001" + GgDb.IndexKey(index);
        }

        public static void Load()
        {
            try
            {
                GgDb.Ensure();

                // 黑名单（表为空时尝试导入旧 blocked.txt）
                List<string> blocked = GgDb.GetList("blocked");
                if (blocked.Count == 0)
                {
                    string bf = SafeFile("blocked.txt");
                    if (File.Exists(bf))
                    {
                        foreach (string line in File.ReadAllLines(bf, Encoding.UTF8))
                            if (line.Trim().Length > 0) Blocked.Add(line.Trim());
                        SaveBlocked();
                        GgDb.ArchiveLegacy(bf);
                    }
                }
                else foreach (string line in blocked) if (line.Trim().Length > 0) Blocked.Add(line.Trim());

                // 好友分组
                List<string> fgs = GgDb.GetList("friendgroups");
                if (fgs.Count == 0)
                {
                    string cgf = SafeFile("friendgroups.txt");
                    if (File.Exists(cgf))
                    {
                        ContactGroups.Clear();
                        foreach (string line in File.ReadAllLines(cgf, Encoding.UTF8))
                        {
                            string nm = line.Trim();
                            if (nm.Length > 0 && !ContactGroups.Contains(nm)) ContactGroups.Add(nm);
                        }
                        SaveContactGroups();
                        GgDb.ArchiveLegacy(cgf);
                    }
                }
                else
                {
                    ContactGroups.Clear();
                    foreach (string line in fgs) if (line.Trim().Length > 0 && !ContactGroups.Contains(line.Trim())) ContactGroups.Add(line.Trim());
                }
                if (ContactGroups.Count == 0) { ContactGroups.Add("我的好友"); ContactGroups.Add("同事"); ContactGroups.Add("其他"); }

                // 好友
                List<string> pkeys = GgDb.Keys("peers");
                if (pkeys.Count == 0)
                {
                    string pf = SafeFile("peers.txt");
                    if (File.Exists(pf))
                    {
                        foreach (string line in File.ReadAllLines(pf, Encoding.UTF8)) ParsePeerLine(line);
                        SavePeers();
                        GgDb.ArchiveLegacy(pf);
                    }
                }
                else
                {
                    foreach (string k in pkeys)
                    {
                        string line = GgDb.Get("peers", k);
                        if (!string.IsNullOrEmpty(line)) ParsePeerLine(line);
                    }
                }

                // 群
                List<string> gkeys = GgDb.Keys("groups");
                if (gkeys.Count == 0)
                {
                    string gf = SafeFile("groups.txt");
                    if (File.Exists(gf))
                    {
                        foreach (string line in File.ReadAllLines(gf, Encoding.UTF8)) ParseGroupLine(line);
                        SaveGroups();
                        GgDb.ArchiveLegacy(gf);
                    }
                }
                else
                {
                    foreach (string k in gkeys)
                    {
                        string line = GgDb.Get("groups", k);
                        if (!string.IsNullOrEmpty(line)) ParseGroupLine(line);
                    }
                }

                // 历史记录：表 history 的键为「会话\u0001序号」，值为 Base64(序列化消息)
                List<string> hkeys = GgDb.Keys("history");
                if (hkeys.Count == 0)
                {
                    string hdir = Path.Combine(Dir(), "history");
                    if (Directory.Exists(hdir))
                    {
                        foreach (string f in Directory.GetFiles(hdir, "*.txt"))
                        {
                            string conv = Uri.UnescapeDataString(Path.GetFileNameWithoutExtension(f));
                            List<CsMessage> l = Hist(conv);
                            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                            {
                                if (line.Length == 0) continue;
                                try
                                {
                                    string dict = Encoding.UTF8.GetString(Convert.FromBase64String(line));
                                    CsMessage m = CsMessage.FromDict(CsNet.DeSer(dict));
                                    l.Add(m);
                                }
                                catch { }
                            }
                            SaveHistory(conv);
                            Touch(conv);
                        }
                        try
                        {
                            string moved = hdir + ".migrated";
                            if (Directory.Exists(moved)) Directory.Delete(moved, true);
                            Directory.Move(hdir, moved);
                        }
                        catch { }
                    }
                }
                else
                {
                    // 同一会话内按序号排列，跨会话按在库中的先后顺序恢复
                    Dictionary<string, List<KeyValuePair<int, string>>> byConv = new Dictionary<string, List<KeyValuePair<int, string>>>();
                    List<string> convOrder = new List<string>();
                    foreach (string k in hkeys)
                    {
                        int sep = k.LastIndexOf('\u0001');
                        if (sep <= 0) continue;
                        string conv = k.Substring(0, sep);
                        int idx = 0;
                        int.TryParse(k.Substring(sep + 1), out idx);
                        string line = GgDb.Get("history", k);
                        if (string.IsNullOrEmpty(line)) continue;
                        List<KeyValuePair<int, string>> l;
                        if (!byConv.TryGetValue(conv, out l)) { l = new List<KeyValuePair<int, string>>(); byConv[conv] = l; convOrder.Add(conv); }
                        l.Add(new KeyValuePair<int, string>(idx, line));
                    }
                    foreach (string conv in convOrder)
                    {
                        List<KeyValuePair<int, string>> l = byConv[conv];
                        l.Sort(delegate(KeyValuePair<int, string> x, KeyValuePair<int, string> y) { return x.Key.CompareTo(y.Key); });
                        List<CsMessage> h = Hist(conv);
                        foreach (KeyValuePair<int, string> kv in l)
                        {
                            try
                            {
                                string dict = Encoding.UTF8.GetString(Convert.FromBase64String(kv.Value));
                                CsMessage m = CsMessage.FromDict(CsNet.DeSer(dict));
                                h.Add(m);
                            }
                            catch { }
                        }
                        Touch(conv);
                    }
                }

                // 最近会话顺序（老版本只有写没有读，这里顺手恢复回来）
                List<string> rec = GgDb.GetList("recent");
                if (rec.Count > 0)
                {
                    Recent.Clear();
                    foreach (string rc in rec)
                        if (!string.IsNullOrEmpty(rc) && !Recent.Contains(rc)) Recent.Add(rc);
                }
            }
            catch { }
        }

        public static void SavePeers()
        {
            try
            {
                List<KeyValuePair<string, string>> items = new List<KeyValuePair<string, string>>();
                foreach (CsPeer p in Peers.Values)
                {
                    string line = p.Uid + "|" + p.IP + "|" + p.Name + "|" + p.Status + "|" +
                        (p.Sign ?? "") + "|" + (p.AvatarKey ?? "") + "|" + (p.Avatar ?? "") + "|" +
                        (p.Group ?? ContactGroups[0]) + "|" + (p.Remark ?? "").Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ') +
                        "|" + (p.Level >= 0 ? p.Level.ToString() : "") +
                        "|" + (p.Pinned ? "1" : "0") + "|" + (p.Special ? "1" : "0");
                    items.Add(new KeyValuePair<string, string>(p.Uid, line));
                }
                GgDb.SetMap("peers", items);
            }
            catch { }
        }

        public static void SaveContactGroups()
        {
            try { GgDb.SetList("friendgroups", new List<string>(ContactGroups)); }
            catch { }
        }

        public static void AddContactGroup(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || ContactGroups.Contains(name)) return;
            ContactGroups.Add(name);
            SaveContactGroups();
        }

        public static void RenameContactGroup(string oldName, string newName)
        {
            newName = (newName ?? "").Trim();
            int idx = ContactGroups.IndexOf(oldName);
            if (idx < 0 || newName.Length == 0 || ContactGroups.Contains(newName)) return;
            ContactGroups[idx] = newName;
            lock (Peers) foreach (CsPeer p in Peers.Values) if (p.Group == oldName) p.Group = newName;
            SaveContactGroups(); SavePeers(); RaiseChanged();
        }

        public static void DeleteContactGroup(string name)
        {
            if (ContactGroups.Count <= 1 || !ContactGroups.Contains(name)) return;
            string fallback = ContactGroups[0] == name ? ContactGroups[1] : ContactGroups[0];
            ContactGroups.Remove(name);
            lock (Peers) foreach (CsPeer p in Peers.Values) if (p.Group == name) p.Group = fallback;
            SaveContactGroups(); SavePeers(); RaiseChanged();
        }

        public static void SetPeerGroup(string uid, string group)
        {
            lock (Peers)
            {
                CsPeer p;
                if (!Peers.TryGetValue(uid, out p)) return;
                p.Group = string.IsNullOrEmpty(group) ? ContactGroups[0] : group;
            }
            SavePeers(); RaiseChanged();
        }

        public static void SetPeerRemark(string uid, string remark)
        {
            lock (Peers)
            {
                CsPeer p;
                if (!Peers.TryGetValue(uid, out p)) return;
                p.Remark = remark ?? "";
            }
            SavePeers(); RaiseChanged();
        }

        // S1：置顶 / 特别关心（本地偏好，仅存 peers/groups，不广播）
        public static void TogglePeerPin(string uid)
        {
            lock (Peers) { CsPeer p; if (Peers.TryGetValue(uid, out p)) p.Pinned = !p.Pinned; }
            SavePeers(); RaiseChanged();
        }
        public static bool IsPeerPinned(string uid)
        {
            lock (Peers) { CsPeer p; return Peers.TryGetValue(uid, out p) && p.Pinned; }
        }
        public static void TogglePeerSpecial(string uid)
        {
            lock (Peers) { CsPeer p; if (Peers.TryGetValue(uid, out p)) p.Special = !p.Special; }
            SavePeers(); RaiseChanged();
        }
        public static bool IsPeerSpecial(string uid)
        {
            lock (Peers) { CsPeer p; return Peers.TryGetValue(uid, out p) && p.Special; }
        }
        public static void ToggleGroupPin(string gid)
        {
            lock (Groups) { CsGroup g; if (Groups.TryGetValue(gid, out g)) g.Pinned = !g.Pinned; }
            SaveGroups(); RaiseChanged();
        }
        public static bool IsGroupPinned(string gid)
        {
            lock (Groups) { CsGroup g; return Groups.TryGetValue(gid, out g) && g.Pinned; }
        }
        public static bool IsGroupMine(string gid)
        {
            lock (Groups) { CsGroup g; return Groups.TryGetValue(gid, out g) && g.Owner == CsNet.Uid(); }
        }
        public static bool IsGroupAdmin(string gid)
        {
            lock (Groups) { CsGroup g; return Groups.TryGetValue(gid, out g) && g.Owner != CsNet.Uid() && g.Admins.Contains(CsNet.Uid()); }
        }

        public static void SaveGroups()
        {
            try
            {
                List<KeyValuePair<string, string>> items = new List<KeyValuePair<string, string>>();
                foreach (CsGroup g in Groups.Values)
                {
                    string line = g.Id + "|" + g.Name + "|" + g.Owner + "|" + (g.Topic ?? "") + "|" + string.Join(",", g.Members.ToArray())
                        + "|" + (string.IsNullOrEmpty(g.Notice) ? "" : Convert.ToBase64String(Encoding.UTF8.GetBytes(g.Notice)))
                        + "|" + (g.Pinned ? "1" : "0");
                    items.Add(new KeyValuePair<string, string>(g.Id, line));
                }
                GgDb.SetMap("groups", items);
            }
            catch { }
        }

        // ---------- 群文件登记 ----------
        public static void AddGroupFile(string gid, GroupFileInfo f)
        {
            if (string.IsNullOrEmpty(gid) || f == null || string.IsNullOrEmpty(f.Name)) return;
            try
            {
                string line = gid + "|" + f.Name.Replace('|', '_') + "|" + f.Size + "|" + (f.Sender ?? "") + "|" +
                    (f.SenderName ?? "").Replace('|', '_').Replace('\n', ' ') + "|" + (f.Time ?? "") + "|" + (f.Path ?? "");
                GgDb.Put("group_files", gid + "\u0001" + f.Name, line);
            }
            catch { }
        }

        public static List<GroupFileInfo> GroupFiles(string gid)
        {
            List<GroupFileInfo> list = new List<GroupFileInfo>();
            try
            {
                foreach (string line in GgDb.GetList("group_files"))
                {
                    string[] a = line.Split(new char[] { '|' }, 7);
                    if (a.Length < 6 || a[0] != gid) continue;
                    GroupFileInfo f = new GroupFileInfo();
                    f.Name = a[1];
                    long.TryParse(a[2], out f.Size);
                    f.Sender = a[3]; f.SenderName = a[4]; f.Time = a[5];
                    f.Path = a.Length > 6 ? a[6] : "";
                    list.Add(f);
                }
            }
            catch { }
            list.Sort(delegate(GroupFileInfo x, GroupFileInfo y) { return string.Compare(y.Time, x.Time); });
            return list;
        }

        public static void RemoveGroupFile(string gid, string name)
        {
            try { GgDb.Delete("group_files", gid + "\u0001" + name); } catch { }
        }

        public static void SaveBlocked()
        {
            try { GgDb.SetList("blocked", new List<string>(Blocked)); }
            catch { }
        }

        static void SaveRecent()
        {
            try { GgDb.SetList("recent", Recent); }
            catch { }
        }

        // 删除单条本机消息（仅本地记录，不通知对端）
        public static void RemoveMessage(string conv, string id)
        {
            List<CsMessage> l;
            if (!History.TryGetValue(conv, out l)) return;
            for (int i = l.Count - 1; i >= 0; i--)
            {
                if (l[i].Id == id) { l.RemoveAt(i); break; }
            }
            SaveHistory(conv);
            RaiseChanged();
        }

        // 收到对端撤回通知：优先按 Id 精确匹配；文件/图片消息 Id 可能为空，
        // 退化为「发送者 + 文件名 + 3 分钟时间窗」定位，避免误删同名文件。
        public static void RemoveByRecall(string conv, CsMessage recall)
        {
            List<CsMessage> l;
            if (!History.TryGetValue(conv, out l)) return;
            bool removed = false;
            if (!string.IsNullOrEmpty(recall.Extra))
            {
                for (int i = l.Count - 1; i >= 0; i--)
                {
                    if (l[i].Id == recall.Extra) { l.RemoveAt(i); removed = true; break; }
                }
            }
            if (!removed && !string.IsNullOrEmpty(recall.FileName))
            {
                for (int i = l.Count - 1; i >= 0; i--)
                {
                    CsMessage x = l[i];
                    if (x.From == recall.From && x.FileName == recall.FileName &&
                        Math.Abs((x.Time - recall.Time).TotalMinutes) <= 3)
                    { l.RemoveAt(i); removed = true; break; }
                }
            }
            if (removed) { SaveHistory(conv); RaiseChanged(); }
        }

        // 收到已读回执：把我发出的、Id 在列表中的消息标记为已读
        public static void MarkRead(string conv, HashSet<string> ids)
        {
            List<CsMessage> l;
            if (!History.TryGetValue(conv, out l)) return;
            bool changed = false;
            foreach (CsMessage m in l)
            {
                if (m.From == CsNet.Uid() && ids.Contains(m.Id) && !m.Read) { m.Read = true; changed = true; }
            }
            if (changed) { SaveHistory(conv); RaiseChanged(); }
        }

        public static void ClearHistory()
        {
            History.Clear();
            Recent.Clear();
            try { GgDb.ClearTable("history"); GgDb.ClearTable("recent"); } catch { }
            try
            {
                string hdir = Path.Combine(Dir(), "history");
                if (Directory.Exists(hdir)) Directory.Delete(hdir, true);
            }
            catch { }
            SaveRecent();
            RaiseChanged();
        }

        // 只清某个会话的本机记录
        public static void ClearConv(string conv)
        {
            History.Remove(conv);
            Recent.Remove(conv);
            ClearConvSilent(conv);
        }

        static void ClearConvSilent(string conv)
        {
            try { GgDb.DeletePrefix("history", conv + "\u0001"); } catch { }
            try
            {
                string fn = Path.Combine(Path.Combine(Dir(), "history"), Uri.EscapeDataString(conv) + ".txt");
                if (File.Exists(fn)) File.Delete(fn);
            }
            catch { }
            SaveRecent();
            RaiseChanged();
        }

        static void SaveHistory(string conv)
        {
            try
            {
                List<CsMessage> l = Hist(conv);
                List<KeyValuePair<string, string>> items = new List<KeyValuePair<string, string>>();
                for (int i = 0; i < l.Count; i++)
                {
                    string val = Convert.ToBase64String(Encoding.UTF8.GetBytes(CsNet.Ser(l[i].ToDict())));
                    items.Add(new KeyValuePair<string, string>(HistKey(conv, i), val));
                }
                GgDb.ReplacePrefix("history", conv + "\u0001", items);
            }
            catch { }
        }
    }

    // ===================== 通信服务（后台单例）=====================
    static class CsService
    {
        static UdpClient udp;
        static TcpListener listener, compatListener;
        static volatile bool running;
        static Thread udpThread, tcpThread;
        static System.Threading.Timer heartbeat;
        static int autoRefreshTicks;   // D：累计心跳次数，到 CsRefreshMin 触发一次 Rescan
        static bool udpBound, tcpBound;
        static string bindError = "";
        static Thread bootThread;
        public static event Action<CsMessage> OnMessage;
        public static event Action<CsMessage> OnFileOffer;
        public static event Action OnPeersChanged;
        static readonly object lockObj = new object();
        static long lastProbeReply = 0;
        static readonly Dictionary<string, string> uidAlias = new Dictionary<string, string>();

        // 好友重启后进程号变化会得到新的 IP:PID：按同 IP（同端口优先）归并到旧好友记录，
        // 让会话、离线消息与待发文件在对方重新上线后仍能续上。
        static CsPeer FindAliasPeer(string uid, int tcpPort)
        {
            string ip = CsNet.IpOf(uid);
            if (string.IsNullOrEmpty(ip)) return null;
            if (CsIpmsg.IsPeer(uid)) return null;
            CsPeer best = null;
            foreach (CsPeer p in CsStore.Peers.Values)
            {
                if (p.IsSelf || p.Uid == uid) continue;
                if (CsIpmsg.IsPeer(p.Uid)) continue;
                if (!string.Equals(p.IP, ip, StringComparison.Ordinal)) continue;
                if (p.Uid.IndexOf(':') < 0) continue;
                if (tcpPort > 0 && p.TcpPort > 0 && p.TcpPort != tcpPort) continue;
                if (best == null || p.LastSeen > best.LastSeen) best = p;
            }
            return best;
        }

        static string CanonicalUid(string uid, int tcpPort)
        {
            if (string.IsNullOrEmpty(uid)) return uid;
            lock (lockObj)
            {
                if (CsStore.Peers.ContainsKey(uid)) return uid;
                string canon;
                if (uidAlias.TryGetValue(uid, out canon)) return canon;
                CsPeer old = FindAliasPeer(uid, tcpPort);
                if (old != null)
                {
                    uidAlias[uid] = old.Uid;
                    return old.Uid;
                }
            }
            return uid;
        }

        public static bool Running { get { return running; } }
        public static bool UdpBound { get { return udpBound; } }
        public static bool TcpBound { get { return tcpBound; } }
        public static string BindError { get { return bindError; } }

        // 供偏好设置与日志展示的一行网络自检结果
        public static string HealthText()
        {
            if (!running) return AppData.Lang == "en" ? "Messenger not started" : "传书服务未启动";
            if (!udpBound || !tcpBound)
            {
                string en = "Port bind failed: " + bindError;
                string zh = "端口绑定失败：" + bindError;
                return AppData.Lang == "en" ? en : zh;
            }
            if (AppData.Lang == "en")
                return "Listening " + CsNet.LocalIP() + " · UDP " + CsNet.UdpPort + " · TCP " + CsNet.TcpPort + " OK";
            return "监听 " + CsNet.LocalIP() + " · UDP " + CsNet.UdpPort + " · TCP " + CsNet.TcpPort + " 正常";
        }

        public static void Start()
        {
            if (running) return;
            running = true;
            udpBound = false; tcpBound = false; bindError = "";
            onlineNotifyReadyAt = DateTime.Now.AddSeconds(12);   // 上线提醒静默期，避开启动批量上线
            CsStore.Load();
            try { LoadPendingFiles(); } catch { }
            try
            {
                UdpClient u = new UdpClient();
                u.ExclusiveAddressUse = false;   // 允许本机多实例复用同一发现端口
                u.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                u.Client.Bind(new IPEndPoint(IPAddress.Any, CsNet.UdpPort));
                u.EnableBroadcast = true;
                udp = u; udpBound = true;
            }
            catch (Exception ex)
            {
                udp = null;
                bindError = "UDP " + CsNet.UdpPort + " " + ex.Message;
                try { AppData.Log("[传书] UDP 发现端口绑定失败: " + ex.Message); } catch { }
            }
            try
            {
                TcpListener lis = new TcpListener(IPAddress.Any, CsNet.TcpPort);
                lis.Start();
                listener = lis; tcpBound = true;
            }
            catch (Exception ex)
            {
                listener = null;
                string msg = "TCP " + CsNet.TcpPort + " " + ex.Message;
                bindError = bindError.Length > 0 ? bindError + "；" + msg : msg;
                try { AppData.Log("[传书] TCP 消息端口绑定失败: " + ex.Message); } catch { }
            }
            // 飞秋兼容端口若与自有 TCP 端口不同，再开一个监听，专门接原始文件流
            try
            {
                if (AppData.CsCompatEnabled && CsIpmsg.Port != CsNet.TcpPort)
                {
                    compatListener = new TcpListener(IPAddress.Any, CsIpmsg.Port);
                    compatListener.Start();
                }
            }
            catch { compatListener = null; }

            if (udp != null)
            {
                udpThread = new Thread(UdpListen); udpThread.IsBackground = true; udpThread.Start();
            }
            if (listener != null)
            {
                tcpThread = new Thread(new ParameterizedThreadStart(TcpAcceptObj));
                tcpThread.IsBackground = true; tcpThread.Start(listener);
            }
            if (compatListener != null)
            {
                Thread ct = new Thread(new ParameterizedThreadStart(TcpAcceptObj));
                ct.IsBackground = true; ct.Start(compatListener);
            }

            heartbeat = new System.Threading.Timer(delegate
            {
                try { CheckIdle(); } catch { }
                Announce();
                SweepOffline();
                try { FlushOfflineAll(); } catch { }
                try { RetryPendingFiles(); } catch { }
                try { CsIpmsg.Tick(); } catch { }
                // D：定时自动重扫在线好友（默认开·5 分钟）
                try
                {
                    if (AppData.CsAutoRefresh)
                    {
                        autoRefreshTicks++;
                        int need = Math.Max(1, AppData.CsRefreshMin) * 12;   // 心跳 5s → 12 次/分钟
                        if (autoRefreshTicks >= need) { autoRefreshTicks = 0; Rescan(); }
                    }
                    else autoRefreshTicks = 0;
                }
                catch { }
            }, null, 1000, 5000);
            Announce();
            // 启动后 1.2 秒补一次主动探测（单播扫本网段），覆盖广播被路由器/AP 隔离或默认网卡不对的情况
            bootThread = new Thread(delegate()
            {
                try
                {
                    Thread.Sleep(1200);
                    if (!running) return;
                    SendProbeSweep();
                    Thread.Sleep(2500);
                    if (running) Announce();
                }
                catch { }
            });
            bootThread.IsBackground = true;
            bootThread.Start();
            try { CsIpmsg.Start(); } catch { }
        }

        static void SendProbeSweep()
        {
            if (!running) return;
            CsMessage probe = ProbeMessage();
            try { Broadcast(probe); } catch { }
            foreach (string ip in ProbeTargets())
            {
                if (!running) break;
                try { Unicast(probe, ip); } catch { }
            }
        }

        // 15 秒没收到心跳就判离线；内网好友列表随登录/退出自动刷新
        static void SweepOffline()
        {
            bool changed = false;
            long now = DateTime.Now.Ticks;
            lock (lockObj)
            {
                foreach (CsPeer p in CsStore.Peers.Values)
                {
                    if (p.Status == "offline") continue;
                    if (CsIpmsg.IsPeer(p.Uid)) continue;   // 兼容好友由 CsIpmsg 自己的 90 秒超时管理
                    if (p.LastSeen <= 0 || (now - p.LastSeen) > TimeSpan.TicksPerSecond * 15)
                    {
                        p.Status = "offline"; changed = true;
                    }
                }
            }
            if (changed)
            {
                try { CsStore.SavePeers(); } catch { }
                if (OnPeersChanged != null) OnPeersChanged();
            }
        }

        public static void Reannounce() { try { Announce(); } catch { } }

        // ---------- 空闲自动离开 ----------
        // 已登录（服务运行中）且当前为「在线」时，超过 5 分钟没有任何键鼠操作 → 自动改为「离开」；
        // 自动离开后一旦有操作 → 立即回到「在线」。忙碌 / 请勿打扰 / 隐身 / 离线以及用户手动选的「离开」
        // 都不受空闲检测影响，必须手动设置（手动改状态时会把 AppData.CsAutoAway 清掉）。
        public const int IdleAwayMs = 5 * 60 * 1000;
        const int IdleBackMs = 12000;   // 心跳 5 秒一拍，留够余量，保证一次操作必被下一拍看到

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        // 距最后一次键盘/鼠标输入的毫秒数；取不到时返回 0（宁可不自动离开）
        public static long IdleMs()
        {
            try
            {
                LASTINPUTINFO lii = new LASTINPUTINFO();
                lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (GetLastInputInfo(ref lii))
                    return (long)((uint)Environment.TickCount - lii.dwTime);
            }
            catch { }
            return 0;
        }

        // 空闲检测；idleOverride >= 0 时用指定空闲毫秒数（供自测），否则读系统最后输入时间
        public static void CheckIdle(long idleOverride)
        {
            long idle = idleOverride >= 0 ? idleOverride : IdleMs();
            bool changed = false;
            if (AppData.CsAutoAway)
            {
                if (AppData.CsStatus != "away") { AppData.CsAutoAway = false; changed = true; }
                else if (idle < IdleBackMs)
                {
                    AppData.CsAutoAway = false;
                    AppData.CsStatus = "online";
                    changed = true;
                }
            }
            else if (AppData.CsStatus == "online" && idle >= IdleAwayMs)
            {
                AppData.CsAutoAway = true;
                AppData.CsStatus = "away";
                changed = true;
            }
            if (!changed) return;
            try { AppData.SaveSettings(); } catch { }
            try { Announce(); } catch { }
            try { ChuanShu.NotifyStatusChanged(); } catch { }
        }

        public static void CheckIdle() { CheckIdle(-1); }

        // 手动重新检索局域网：先把已知好友全部置为离线，再逐个询问网段内主机，
        // 在线的一端会回一个 Hello 把自己重新点亮；5 秒后没回声的仍保持离线。
        public static void Rescan()
        {
            if (!running) return;
            onlineNotifyReadyAt = DateTime.Now.AddSeconds(8);   // 重新检索会批量点亮好友，静默期避免刷屏
            lock (lockObj)
            {
                foreach (CsPeer p in CsStore.Peers.Values)
                {
                    if (CsIpmsg.IsPeer(p.Uid)) continue;
                    p.Status = "offline";
                    p.LastSeen = 0;
                }
            }
            try { CsStore.SavePeers(); } catch { }
            if (OnPeersChanged != null) OnPeersChanged();
            CompatNotify(I18n.T("csRescanning"));

            Thread t = new Thread(delegate()
            {
                try { Announce(); } catch { }
                SendProbeSweep();
                Thread.Sleep(1200);
                if (!running) return;
                try { Broadcast(ProbeMessage()); } catch { }        // 补一次广播，覆盖启动稍慢的一端
                try { CsIpmsg.Rescan(); } catch { }        // 飞秋兼容好友也重新通告一遍
                Thread.Sleep(5000);   // 等一轮 5 秒心跳，兼容没有 Probe 应答的老版本
                int n = 0;
                lock (lockObj)
                    foreach (CsPeer p in CsStore.Peers.Values)
                        if (CsUi.IsOnline(p.Status)) n++;
                CompatNotify(I18n.F("csRescanDone", n));
            });
            t.IsBackground = true;
            t.Start();
        }

        static CsMessage ProbeMessage()
        {
            CsMessage probe = new CsMessage();
            probe.Type = "Probe"; probe.From = CsNet.Uid(); probe.To = "*";
            probe.Name = CsNet.DisplayName(); probe.TcpPort = CsNet.TcpPort;
            return probe;
        }

        // 检索目标：本机各网卡的 /24 全段 + 历史好友 IP + 用户配置的额外网段
        static List<string> ProbeTargets()
        {
            HashSet<string> set = new HashSet<string>();
            HashSet<string> prefixes = new HashSet<string>();
            foreach (string local in CsNet.LocalIps())
            {
                string[] a = local.Split('.');
                if (a.Length != 4) continue;
                string pre = a[0] + "." + a[1] + "." + a[2] + ".";
                if (!prefixes.Add(pre)) continue;
                for (int i = 1; i <= 254; i++)
                {
                    string ip = pre + i;
                    if (ip != local) set.Add(ip);
                }
            }
            lock (lockObj)
                foreach (CsPeer p in CsStore.Peers.Values)
                    if (!string.IsNullOrEmpty(p.IP) && p.IP != "127.0.0.1") set.Add(p.IP);
            try
            {
                if (AppData.CsSegmentRanges.Trim().Length > 0)
                    foreach (string ip in CsIpmsg.ExpandRangesPublic()) set.Add(ip);
            }
            catch { }
            List<string> ips = new List<string>(set);
            if (ips.Count > 1024) ips.RemoveRange(1024, ips.Count - 1024);
            return ips;
        }

        public static void Stop()
        {
            running = false;
            udpBound = false; tcpBound = false; bindError = "";
            try { CsIpmsg.Stop(); } catch { }
            try { if (heartbeat != null) heartbeat.Dispose(); } catch { }
            try { if (udp != null) udp.Close(); } catch { }
            try { if (listener != null) listener.Stop(); } catch { }
            try { if (compatListener != null) compatListener.Stop(); } catch { }
            udp = null; listener = null;
            compatListener = null;
            try { CsStore.SavePeers(); CsStore.SaveGroups(); CsStore.SaveBlocked(); } catch { }
            lock (lockObj) CsStore.Peers.Clear();
        }

        static void Announce()
        {
            try
            {
                CsMessage hello = HelloMessage();
                Broadcast(hello);
                // 已知好友单播补发：即使广播被交换机/AP 隔离或只放行单播，也能持续保活并重新上线
                List<string> ips = new List<string>();
                lock (lockObj)
                {
                    foreach (CsPeer p in CsStore.Peers.Values)
                    {
                        if (p == null || string.IsNullOrEmpty(p.IP) || p.IP == "127.0.0.1") continue;
                        if (CsIpmsg.IsPeer(p.Uid)) continue;
                        if (!ips.Contains(p.IP)) ips.Add(p.IP);
                        if (ips.Count >= 64) break;
                    }
                }
                foreach (string ip in ips) Unicast(hello, ip);
            }
            catch { }
        }

        static CsMessage HelloMessage()
        {
            CsMessage hello = new CsMessage();
            hello.Type = "Hello"; hello.From = CsNet.Uid(); hello.To = "*";
            hello.Name = CsNet.DisplayName(); hello.Sign = AppData.CsSign;
            hello.AvatarKey = AppData.CsAvatarKey;
            hello.AvatarData = CsUi.SelfAvatarData();
            hello.FigureSet = AppData.CsFigureSet;
            hello.FigureGender = AppData.CsAvatarGender;
            hello.FigureOutfit = FigureArt.OutfitOf(AppData.CsFigureOutfit);
            hello.FigureData = "";
            hello.TcpPort = CsNet.TcpPort;
            hello.Status = AppData.CsStatus;
            return hello;
        }

        // ---------- UDP 发现 ----------
        static void UdpListen()
        {
            if (udp == null) return;
            IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
            while (running)
            {
                try
                {
                    if (udp == null) return;
                    byte[] buf = udp.Receive(ref ep);
                    string text = Encoding.UTF8.GetString(buf);
                    if (!text.StartsWith(CsNet.Magic)) continue;
                    CsMessage m = CsMessage.FromDict(CsNet.DeSer(text.Substring(CsNet.Magic.Length)));
                    if (m.From == CsNet.Uid()) continue;
                    HandleMessage(m, ep.Address.ToString());
                }
                catch (ThreadAbortException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { if (!running) break; Thread.Sleep(200); }
                catch { Thread.Sleep(200); }
            }
        }

        static void Broadcast(CsMessage m)
        {
            byte[] payload = Encoding.UTF8.GetBytes(CsNet.Magic + CsNet.Ser(m.ToDict()));
            // 逐个网卡发定向广播（指定出口网卡，避免多网卡时从虚拟网卡/VPN 发出）
            foreach (string target in CsNet.BroadcastTargets())
            {
                UdpClient u = null;
                try
                {
                    string local = CsNet.LocalIpForBroadcast(target);
                    if (local.Length > 0) u = new UdpClient(new IPEndPoint(IPAddress.Parse(local), 0));
                    else u = new UdpClient();
                    u.EnableBroadcast = true;
                    u.Connect(target, CsNet.UdpPort);
                    u.Send(payload, payload.Length);
                }
                catch { }
                finally { try { if (u != null) u.Close(); } catch { } }
            }
            // 回环本机，便于单进程自测
            try
            {
                UdpClient u2 = new UdpClient();
                u2.Connect(IPAddress.Loopback, CsNet.UdpPort);
                u2.Send(payload, payload.Length);
                u2.Close();
            }
            catch { }
        }

        static void Unicast(CsMessage m, string ip)
        {
            if (string.IsNullOrEmpty(ip)) return;
            byte[] payload = Encoding.UTF8.GetBytes(CsNet.Magic + CsNet.Ser(m.ToDict()));
            try
            {
                UdpClient u = new UdpClient();
                u.Connect(ip, CsNet.UdpPort);
                u.Send(payload, payload.Length);
                u.Close();
            }
            catch { }
        }

        // ---------- TCP 消息 ----------
        static void TcpAcceptObj(object o) { TcpAccept((TcpListener)o); }

        static void TcpAccept(TcpListener lis)
        {
            if (lis == null) return;
            while (running)
            {
                TcpClient c;
                try { c = lis.AcceptTcpClient(); }
                catch
                {
                    // 端口扫描/半开连接可能导致 accept 抛错（Windows 上为 10054）；
                    // 不能退出循环，否则接收通道永久失效
                    if (!running) break;
                    Thread.Sleep(50);
                    continue;
                }
                Thread t = new Thread(new ParameterizedThreadStart(HandleConnectionObj));
                t.IsBackground = true; t.Start(c);
            }
        }

        static void HandleConnectionObj(object o) { HandleConnection((TcpClient)o); }

        static void HandleConnection(TcpClient c)
        {
            string ip = "";
            try
            {
                c.ReceiveTimeout = 15000;
                NetworkStream ns = c.GetStream();
                try { ip = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString(); } catch { }
                // 首包分流：自有协议是 8 位 ASCII 长度帧；飞秋文件流是原始字节，直接落到接收文件
                byte[] head = ReadExact(ns, 8);
                if (head == null) return;
                bool frame = true;
                for (int i = 0; i < head.Length; i++) if (head[i] < (byte)'0' || head[i] > (byte)'9') { frame = false; break; }
                if (!frame)
                {
                    // "1:..." 是 IPMsg 的 TCP 命令包（GETFILEDATA），否则是原始文件字节流
                    if (head.Length > 1 && head[0] == (byte)'1' && head[1] == (byte)':')
                        CsIpmsg.HandleTcpCommand(ns, head, ip);
                    return;
                }
                CsMessage m = ReadFrame(ns, head);
                if (m == null) return;
                if (m.Type == "FileStart") { HandleFileChannel(ns, m); return; }
                HandleMessage(m, null);
            }
            catch { }
            finally { try { c.Close(); } catch { } }
        }

        static CsMessage ReadFrame(NetworkStream ns, byte[] head)
        {
            int len;
            if (!int.TryParse(Encoding.ASCII.GetString(head), out len) || len <= 0 || len > 8 * 1024 * 1024) return null;
            byte[] body = ReadExact(ns, len);
            if (body == null) return null;
            return CsMessage.FromDict(CsNet.DeSer(Encoding.UTF8.GetString(body)));
        }

        static byte[] ReadExact(NetworkStream ns, int n)
        {
            byte[] buf = new byte[n]; int got = 0;
            while (got < n)
            {
                int r = ns.Read(buf, got, n - got);
                if (r <= 0) return null;
                got += r;
            }
            return buf;
        }

        static void WriteFrame(NetworkStream ns, CsMessage m)
        {
            byte[] body = Encoding.UTF8.GetBytes(CsNet.Ser(m.ToDict()));
            string head = body.Length.ToString().PadLeft(8, '0');
            byte[] hb = Encoding.ASCII.GetBytes(head);
            ns.Write(hb, 0, 8);
            ns.Write(body, 0, body.Length);
            ns.Flush();
        }

        static int PeerPort(string uid)
        {
            lock (lockObj)
            {
                CsPeer p;
                if (CsStore.Peers.TryGetValue(uid, out p) && p.TcpPort > 0) return p.TcpPort;
            }
            // 自己发给自己（单机自测）
            if (uid == CsNet.Uid()) return CsNet.TcpPort;
            // 未知对端不要猜端口：回退到本机端口会把消息发回自己
            return 0;
        }

        static string PeerIp(string uid)
        {
            lock (lockObj)
            {
                CsPeer p;
                if (CsStore.Peers.TryGetValue(uid, out p) && !string.IsNullOrEmpty(p.IP)) return p.IP;
            }
            return CsNet.IpOf(uid);
        }

        static bool SendTcp(string uid, CsMessage m)
        {
            // 飞秋 / 内网通好友不认识我们的长度帧协议，绝不向其 TCP 端口写自有报文
            if (CsIpmsg.IsPeer(uid)) return false;
            int port = PeerPort(uid);
            if (port <= 0) return false;
            TcpClient c = null;
            bool ok = false;
            try
            {
                c = new TcpClient();
                IAsyncResult ar = c.BeginConnect(PeerIp(uid), port, null, null);
                // 对端离线/防火墙丢包时不阻塞 UI：2.5 秒内连不上就判定失败，由离线队列稍后补发
                if (!ar.AsyncWaitHandle.WaitOne(2500, false)) { try { c.Close(); } catch { } return false; }
                c.EndConnect(ar);
                c.SendTimeout = 4000; c.ReceiveTimeout = 4000;
                NetworkStream ns = c.GetStream();
                WriteFrame(ns, m);
                ok = true;
            }
            catch { }
            finally { try { if (c != null) c.Close(); } catch { } }
            return ok;
        }

        // ---------- 消息分发 ----------
        static void HandleMessage(CsMessage m, string ip)
        {
            // 检索询问：回一个单播 Hello 把自己报上去；限流避免整段扫描时重复应答
            if (m.Type == "Probe")
            {
                if (!CsNet.MatchSubnet(m.From)) return;
                long now = DateTime.Now.Ticks;
                if (now - lastProbeReply < TimeSpan.TicksPerSecond * 3) return;
                lastProbeReply = now;
                try { Unicast(HelloMessage(), ip); } catch { }
                return;
            }

            if (m.Type == "Hello")
            {
                if (!CsNet.MatchSubnet(m.From)) return;
                string onlineUid = m.From;
                bool becameOnline = false;
                lock (lockObj)
                {
                    CsPeer p;
                    bool isNew = !CsStore.Peers.TryGetValue(m.From, out p);
                    bool aliased = false;
                    if (isNew)
                    {
                        CsPeer old = FindAliasPeer(m.From, m.TcpPort);
                        if (old != null)
                        {
                            uidAlias[m.From] = old.Uid;
                            p = old; isNew = false; aliased = true;
                            onlineUid = old.Uid;
                        }
                        else { p = new CsPeer(); p.Group = CsStore.ContactGroups[0]; CsStore.Peers[m.From] = p; }
                    }
                    string st = string.IsNullOrEmpty(m.Status) ? "online" : m.Status;
                    if (st == "invisible" || st == "offline") st = "offline";
                    // 上线提醒：仅「离线→在线」的真实上线才提醒；首次发现的新好友也算上线。
                    // 在线心跳重复到达不提醒，避免每 5 秒刷屏（托盘上线提醒）。
                    bool wasOnline = !isNew && CsUi.IsOnline(p.Status);
                    bool nowOnline = CsUi.IsOnline(st);
                    if (!string.IsNullOrEmpty(m.Name) && nowOnline && (isNew || !wasOnline))
                        OnlineArrived(onlineUid, m.Name);
                    if (!aliased) p.Uid = m.From;
                    p.IP = ip ?? CsNet.IpOf(m.From); p.Name = m.Name; p.Status = st;
                    p.Sign = m.Sign; p.AvatarKey = m.AvatarKey; p.LastSeen = DateTime.Now.Ticks;
                    p.AvatarData = m.AvatarData ?? ""; p.TcpPort = m.TcpPort > 0 ? m.TcpPort : CsNet.TcpPort;
                    p.FigureSet = m.FigureSet; p.FigureGender = m.FigureGender ?? ""; p.FigureOutfit = m.FigureOutfit ?? ""; p.FigureData = m.FigureData ?? "";
                    int peerLv;                       // 对端等级随 Hello 广播，空值为旧版本对端（未知）
                    if (int.TryParse(m.Level, out peerLv) && peerLv >= 0 && peerLv < Level.Count) p.Level = peerLv;
                    becameOnline = nowOnline && !wasOnline;
                }
                CsStore.SavePeers();
                if (OnPeersChanged != null) OnPeersChanged();
                if (OfflineCount(onlineUid) > 0)
                    ThreadPool.QueueUserWorkItem(delegate { try { FlushOfflineFor(onlineUid); } catch { } });
                if (PendingFileCount(onlineUid) > 0)
                {
                    string ku = onlineUid; bool reconnect = becameOnline;
                    ThreadPool.QueueUserWorkItem(delegate { try { KickPendingFiles(ku, reconnect); } catch { } });
                }
                return;
            }

            // 非 Hello 消息：把对方重启后的新 IP:PID 归并回旧好友 uid，保证会话与队列连续
            {
                string canonFrom = CanonicalUid(m.From, m.TcpPort);
                if (canonFrom != m.From) m.From = canonFrom;
            }

            if (m.Type == "Ping") return;

            // 已屏蔽的联系人：忽略其私聊/群聊/抖动等消息
            if (CsStore.IsBlocked(m.From)) return;
            // 网段限制：不在允许网段内的对端消息直接忽略
            if (!CsNet.MatchSubnet(m.From)) return;

            // 远程协助信令：交远程模块处理，不进聊天记录
            if (m.Type.StartsWith("Remote")) { CsRemote.HandleSignal(m); return; }

            // 文件协商（服务层先处理，不打扰聊天记录）
            if (m.Type == "FileOffer") { ProcessFileOffer(m); return; }
            if (m.Type == "FileAccept") { OnFileAccepted(m); return; }
            if (m.Type == "FileRefuse") { LoadPendingFiles(); lock (pendingFiles) pendingFiles.Remove(m.From); SavePendingFiles(); return; }
            if (m.Type == "FileDone")
            {
                // 文件已落地：只推进发送队列。发送方在发出时已本地归档并回显，
                // 这条完成回执不能再当成新消息渲染，否则同一张图会出现两条气泡。
                string peer = (m.From == CsNet.Uid()) ? m.To : m.From;
                if (string.IsNullOrEmpty(peer)) peer = m.From;
                SendNextOffer(peer);
                return;
            }
            if (m.Type == "Shake") { CsStore.Add(m); if (OnMessage != null) OnMessage(m); return; }
            if (m.Type == "GroupOp" && m.Op == "notice")
            {
                CsGroup ng;
                if (CsStore.Groups.TryGetValue(m.Group, out ng))
                {
                    ng.Notice = m.Text ?? "";
                    CsStore.SaveGroups();
                    CsStore.RaiseChanged();
                    string nname = string.IsNullOrEmpty(m.Name) ? m.From : m.Name;
                    RaiseSys(m.Group, I18n.F("csGroupNoticeUpdated", nname));
                }
                return;
            }
            if (m.Type == "GroupFile")
            {
                GroupFileInfo gf = new GroupFileInfo();
                gf.Name = m.FileName; gf.Size = m.FileSize; gf.Sender = m.From;
                gf.SenderName = string.IsNullOrEmpty(m.Name) ? m.From : m.Name;
                gf.Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                CsStore.AddGroupFile(m.Group, gf);
                string gname = string.IsNullOrEmpty(m.Name) ? m.From : m.Name;
                RaiseSys(m.Group, I18n.F("csGroupFileIncoming", gname, m.FileName));
                return;
            }

            // 撤回通知：删除本机对应记录，通知聊天窗重载；通知本身不入库
            if (m.Type == "Recall")
            {
                string conv = !string.IsNullOrEmpty(m.Group) ? m.Group : (m.To == CsNet.Uid() ? m.From : m.To);
                CsStore.RemoveByRecall(conv, m);
                if (OnMessage != null) OnMessage(m);
                return;
            }

            // 已读回执：把我方发出的对应消息标记为已读；回执本身不入库
            if (m.Type == "ReadAck")
            {
                string conv = !string.IsNullOrEmpty(m.Group) ? m.Group : (m.To == CsNet.Uid() ? m.From : m.To);
                HashSet<string> ids = new HashSet<string>();
                if (!string.IsNullOrEmpty(m.Extra))
                    foreach (string id in m.Extra.Split(',')) if (!string.IsNullOrEmpty(id)) ids.Add(id);
                CsStore.MarkRead(conv, ids);
                if (OnMessage != null) OnMessage(m);
                return;
            }

            // 离线补发/重试可能让同一条消息重复到达：同一会话内按消息 Id 去重
            if (!string.IsNullOrEmpty(m.Id) && (m.Type == "Chat" || m.Type == "Group"))
            {
                string dconv = !string.IsNullOrEmpty(m.Group) ? m.Group : (m.To == CsNet.Uid() ? m.From : m.To);
                if (dconv == CsNet.Uid()) dconv = "self";
                if (CsStore.HasId(dconv, m.Id)) return;
            }

            // 记录历史并通知 UI
            CsStore.Add(m);
            if (OnMessage != null) OnMessage(m);

            if (m.Type == "GroupOp") HandleGroupOp(m);
        }

        // ---------- 文件协商 ----------
        static void ProcessFileOffer(CsMessage m)
        {
            string dir = CsNet.SaveDir();
            string sub = CsNet.ArchiveSub(m.From, m.Name);
            if (sub.Length > 0)
            {
                dir = Path.Combine(dir, sub);
                try { Directory.CreateDirectory(dir); } catch { }
            }
            string safe = SafeRelative(m.FileName);
            string full = Path.Combine(dir, safe);
            long existing = File.Exists(full) ? new FileInfo(full).Length : 0;
            // C：接收文件三态（"" 沿用旧 CsAutoReceive | auto 免确认 | confirm 需确认 | refuse 拒收）
            string policy = AppData.CsFilePolicy;
            if (string.IsNullOrEmpty(policy)) policy = AppData.CsAutoReceive ? "auto" : "confirm";
            if (policy == "refuse")
            {
                RespondFileOffer(m, false);
                CsStore.Add(m);
                if (OnMessage != null) OnMessage(m);
                return;
            }
            if (policy == "auto")
            {
                CsMessage acc = new CsMessage();
                acc.Type = "FileAccept"; acc.From = CsNet.Uid(); acc.To = m.From;
                acc.FileName = m.FileName; acc.FileSize = m.FileSize; acc.FileOffset = existing;
                SendTcp(m.From, acc);
            }
            else if (OnFileOffer != null)
            {
                // 需确认：交 UI 弹确认框，由 RespondFileOffer 回包
                OnFileOffer(m);
            }
            CsStore.Add(m);
            if (OnMessage != null) OnMessage(m);
        }

        // 接收方确认文件：accept=true 回 FileAccept（断点续传），否则回 FileRefuse
        public static void RespondFileOffer(CsMessage m, bool accept)
        {
            if (CsIpmsg.IsPeer(m.From))
            {
                if (accept) CsIpmsg.RequestFile(m);
                return;
            }
            string dir = CsNet.SaveDir();
            string sub = CsNet.ArchiveSub(m.From, m.Name);
            if (sub.Length > 0)
            {
                dir = Path.Combine(dir, sub);
                try { Directory.CreateDirectory(dir); } catch { }
            }
            string safe = SafeRelative(m.FileName);
            string full = Path.Combine(dir, safe);
            long existing = File.Exists(full) ? new FileInfo(full).Length : 0;
            if (accept)
            {
                CsMessage acc = new CsMessage();
                acc.Type = "FileAccept"; acc.From = CsNet.Uid(); acc.To = m.From;
                acc.FileName = m.FileName; acc.FileSize = m.FileSize; acc.FileOffset = existing;
                SendTcp(m.From, acc);
            }
            else
            {
                CsMessage refu = new CsMessage();
                refu.Type = "FileRefuse"; refu.From = CsNet.Uid(); refu.To = m.From;
                SendTcp(m.From, refu);
            }
        }

        // 待发送文件队列：对端身份 -> 待发文件（支持文件夹批量传输，按相对路径排队）
        // 队列整体落盘到 gege.db（cs_pending_files 表）：对方离线时也能放心发送/重启后继续补发
        class QueueItem
        {
            public string To;       // 目标 uid（持久化用）
            public string Abs;      // 本机绝对路径
            public string Rel;      // 相对路径（文件夹名/子目录/文件名）
            public long Size;
            public int Tries;       // 在线传输失败重试次数（0 表示尚未失败，按正常 Ask/Accept 流程走）
            public long LastFail;   // 最近一次失败时间
            public long Added;      // 入队时间（离线保留期判断）
            public bool Offered;    // 是否已向在线对端发出过 FileOffer
            public long OfferAt;    // 最近一次发出 FileOffer 的时间
        }
        static Dictionary<string, Queue<QueueItem>> pendingFiles = new Dictionary<string, Queue<QueueItem>>();
        static bool pendingLoaded = false;
        static readonly HashSet<string> offerBusy = new HashSet<string>();

        static void LoadPendingFiles()
        {
            lock (pendingFiles)
            {
                if (pendingLoaded) return;
                pendingLoaded = true;
                try
                {
                    foreach (string line in GgDb.GetList("cs_pending_files"))
                    {
                        if (string.IsNullOrEmpty(line)) continue;
                        try
                        {
                            Dictionary<string, string> d = CsNet.DeSer(Encoding.UTF8.GetString(Convert.FromBase64String(line)));
                            QueueItem it = new QueueItem();
                            it.To = CsNet.Get(d, "To", "");
                            it.Abs = CsNet.Get(d, "Abs", "");
                            it.Rel = CsNet.Get(d, "Rel", "");
                            long v; long.TryParse(CsNet.Get(d, "Size", "0"), out v); it.Size = v;
                            int t; int.TryParse(CsNet.Get(d, "Tries", "0"), out t); it.Tries = t;
                            long.TryParse(CsNet.Get(d, "LastFail", "0"), out it.LastFail);
                            long.TryParse(CsNet.Get(d, "Added", "0"), out it.Added);
                            if (it.Added <= 0) it.Added = DateTime.Now.Ticks;
                            it.Offered = CsNet.Get(d, "Offered", "0") == "1";
                            long.TryParse(CsNet.Get(d, "OfferAt", "0"), out it.OfferAt);
                            if (it.To.Length == 0 || it.Abs.Length == 0 || it.Rel.Length == 0) continue;
                            Queue<QueueItem> q;
                            if (!pendingFiles.TryGetValue(it.To, out q)) { q = new Queue<QueueItem>(); pendingFiles[it.To] = q; }
                            q.Enqueue(it);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        static void SavePendingFiles()
        {
            List<string> lines = new List<string>();
            lock (pendingFiles)
            {
                foreach (KeyValuePair<string, Queue<QueueItem>> kv in pendingFiles)
                {
                    if (kv.Value == null) continue;
                    foreach (QueueItem it in kv.Value)
                    {
                        try
                        {
                            Dictionary<string, string> d = new Dictionary<string, string>();
                            d["To"] = string.IsNullOrEmpty(it.To) ? kv.Key : it.To;
                            d["Abs"] = it.Abs ?? "";
                            d["Rel"] = it.Rel ?? "";
                            d["Size"] = it.Size.ToString();
                            d["Tries"] = it.Tries.ToString();
                            d["LastFail"] = it.LastFail.ToString();
                            d["Added"] = it.Added.ToString();
                            d["Offered"] = it.Offered ? "1" : "0";
                            d["OfferAt"] = it.OfferAt.ToString();
                            lines.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(CsNet.Ser(d))));
                        }
                        catch { }
                    }
                }
            }
            try { GgDb.SetList("cs_pending_files", lines); } catch { }
        }

        // 待补发文件数；to 传 null 表示总计
        public static int PendingFileCount(string to)
        {
            LoadPendingFiles();
            int n = 0;
            lock (pendingFiles)
            {
                if (to == null) { foreach (Queue<QueueItem> q in pendingFiles.Values) n += q.Count; }
                else { Queue<QueueItem> q; if (pendingFiles.TryGetValue(to, out q)) n = q.Count; }
            }
            return n;
        }

        static bool PeerOnline(string uid)
        {
            if (uid == CsNet.Uid()) return true;
            lock (lockObj)
            {
                CsPeer p;
                if (!CsStore.Peers.TryGetValue(uid, out p)) return false;
                return CsUi.IsOnline(p.Status);
            }
        }

        // 对方上线后唤醒待发文件：重连时把队首邀请状态复位，立即重发 FileOffer
        static void KickPendingFiles(string uid, bool reconnect)
        {
            LoadPendingFiles();
            QueueItem it = null;
            bool need = false;
            lock (pendingFiles)
            {
                Queue<QueueItem> q;
                if (pendingFiles.TryGetValue(uid, out q) && q.Count > 0) it = q.Peek();
                if (it != null)
                {
                    if (reconnect && it.Tries == 0) it.Offered = false;
                    need = !it.Offered;
                }
            }
            if (it != null)
            {
                if (reconnect) SavePendingFiles();
                if (need) SendNextOffer(uid);
            }
        }

        // ---------- 离线消息暂存：发送失败时落盘，对方上线后自动补发 ----------
        class OfflineItem
        {
            public string To;      // 目标 uid（群消息为具体成员 uid）
            public string Group;   // 群号（群消息才有）
            public string Text;
            public string Id;
            public long Ticks;
            public int Tries;
        }
        static List<OfflineItem> offlineQueue = new List<OfflineItem>();
        static bool offlineLoaded = false;
        static bool offlineFlushing = false;
        static readonly object offlineLock = new object();
        const int OfflineMaxPerConv = 100;
        const int OfflineMaxTries = 8;
        const int OfflineRetentionDays = 7;

        static string OfflineFile() { return Path.Combine(CsNet.DataDir(), "offline.txt"); }

        static void AddOfflineLine(string line)
        {
            if (line.Length == 0) return;
            try
            {
                Dictionary<string, string> d = CsNet.DeSer(Encoding.UTF8.GetString(Convert.FromBase64String(line)));
                OfflineItem it = new OfflineItem();
                it.To = CsNet.Get(d, "To", ""); it.Group = CsNet.Get(d, "Group", "");
                it.Text = CsNet.Get(d, "Text", ""); it.Id = CsNet.Get(d, "Id", "");
                long ticks; long.TryParse(CsNet.Get(d, "TimeTicks", "0"), out ticks);
                it.Ticks = ticks;
                if (it.To.Length > 0 && it.Text.Length > 0) offlineQueue.Add(it);
            }
            catch { }
        }

        static void LoadOffline()
        {
            lock (offlineLock)
            {
                if (offlineLoaded) return;
                offlineLoaded = true;
                try
                {
                    List<string> lines = GgDb.GetList("offline");
                    if (lines.Count > 0)
                    {
                        foreach (string line in lines) AddOfflineLine(line);
                        return;
                    }
                    string f = OfflineFile();
                    if (!File.Exists(f)) return;
                    foreach (string line in File.ReadAllLines(f, Encoding.UTF8)) AddOfflineLine(line);
                    SaveOffline();
                    GgDb.ArchiveLegacy(f);
                }
                catch { }
            }
        }

        static void SaveOffline()
        {
            lock (offlineLock)
            {
                try
                {
                    List<string> lines = new List<string>();
                    foreach (OfflineItem it in offlineQueue)
                    {
                        Dictionary<string, string> d = new Dictionary<string, string>();
                        d["To"] = it.To; d["Group"] = it.Group ?? ""; d["Text"] = it.Text ?? "";
                        d["Id"] = it.Id ?? ""; d["TimeTicks"] = it.Ticks.ToString();
                        lines.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(CsNet.Ser(d))));
                    }
                    GgDb.SetList("offline", lines);
                }
                catch { }
            }
        }

        // 发送失败时调用：按「目标 + 会话」限流暂存
        public static void QueueOffline(CsMessage m, string to)
        {
            if (m == null || string.IsNullOrEmpty(to) || string.IsNullOrEmpty(m.Text)) return;
            if (to == CsNet.Uid() || CsIpmsg.IsPeer(to)) return;
            LoadOffline();
            string grp = m.Group ?? "";
            lock (offlineLock)
            {
                for (int i = 0; i < offlineQueue.Count; i++)
                {
                    OfflineItem o = offlineQueue[i];
                    if (o.To != to || (o.Group ?? "") != grp) continue;
                    if (DateTime.Now.Ticks - o.Ticks > TimeSpan.TicksPerDay * OfflineRetentionDays) { offlineQueue.RemoveAt(i); i--; continue; }
                }
                int same = 0;
                for (int i = 0; i < offlineQueue.Count; i++)
                    if (offlineQueue[i].To == to && (offlineQueue[i].Group ?? "") == grp) same++;
                if (same >= OfflineMaxPerConv)
                    for (int i = offlineQueue.Count - 1; i >= 0; i--)
                        if (offlineQueue[i].To == to && (offlineQueue[i].Group ?? "") == grp) { offlineQueue.RemoveAt(i); break; }
                OfflineItem it = new OfflineItem();
                it.To = to; it.Group = grp; it.Text = m.Text; it.Id = m.Id;
                it.Ticks = m.Time.Ticks > 0 ? m.Time.Ticks : DateTime.Now.Ticks;
                offlineQueue.Add(it);
            }
            SaveOffline();
        }

        // 待补发条数；to 传 null 表示总计
        public static int OfflineCount(string to)
        {
            LoadOffline();
            int n = 0;
            lock (offlineLock)
                foreach (OfflineItem it in offlineQueue)
                    if (to == null || it.To == to) n++;
            return n;
        }

        static void RaiseSys(string conv, string text)
        {
            try
            {
                CsStore.AddSys(conv, text);
                CsMessage sm = new CsMessage();
                sm.Type = "Sys"; sm.Text = text; sm.From = CsNet.Uid(); sm.To = conv;
                if (CsStore.Groups.ContainsKey(conv)) sm.Group = conv;
                if (OnMessage != null) OnMessage(sm);
            }
            catch { }
        }

        static void FlushOfflineAll()
        {
            LoadOffline();
            List<string> targets = new List<string>();
            lock (offlineLock)
                foreach (OfflineItem it in offlineQueue)
                    if (!targets.Contains(it.To)) targets.Add(it.To);
            foreach (string uid in targets) FlushOfflineFor(uid);
        }

        // 对方上线后补发：一条条按原会话发出，全部成功后给对应会话留一条系统提示
        static void FlushOfflineFor(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return;
            LoadOffline();
            lock (offlineLock)
            {
                if (offlineFlushing) return;
                offlineFlushing = true;
            }
            try
            {
                CsPeer p = null;
                lock (lockObj) { CsStore.Peers.TryGetValue(uid, out p); }
                if (p == null || !CsUi.IsOnline(p.Status)) return;
                List<OfflineItem> todo = new List<OfflineItem>();
                lock (offlineLock)
                {
                    long now = DateTime.Now.Ticks;
                    foreach (OfflineItem it in offlineQueue)
                        if (it.To == uid) todo.Add(it);
                }
                if (todo.Count == 0) return;
                Dictionary<string, int> deliveredByConv = new Dictionary<string, int>();
                bool changed = false;
                foreach (OfflineItem it in todo)
                {
                    if (DateTime.Now.Ticks - it.Ticks > TimeSpan.TicksPerDay * OfflineRetentionDays)
                    {
                        lock (offlineLock) { offlineQueue.Remove(it); changed = true; }
                        continue;
                    }
                    CsMessage m = new CsMessage();
                    m.Type = string.IsNullOrEmpty(it.Group) ? "Chat" : "Group";
                    m.From = CsNet.Uid(); m.To = uid; m.Group = it.Group ?? ""; m.Text = it.Text;
                    m.Id = string.IsNullOrEmpty(it.Id) ? Guid.NewGuid().ToString("N") : it.Id;
                    m.Name = CsNet.DisplayName(); m.AvatarData = CsUi.SelfAvatarData(); m.TcpPort = CsNet.TcpPort;
                    m.Time = it.Ticks > 0 ? new DateTime(it.Ticks) : DateTime.Now;
                    bool ok = SendTcp(uid, m);
                    if (!ok)
                    {
                        it.Tries++;
                        if (it.Tries >= OfflineMaxTries)
                        {
                            lock (offlineLock) { offlineQueue.Remove(it); changed = true; }
                            RaiseSys(string.IsNullOrEmpty(it.Group) ? uid : it.Group, I18n.F("csOfflineDropFmt", it.Text.Length > 20 ? it.Text.Substring(0, 20) + "…" : it.Text));
                        }
                        continue;
                    }
                    lock (offlineLock) { offlineQueue.Remove(it); changed = true; }
                    string conv = string.IsNullOrEmpty(it.Group) ? uid : it.Group;
                    int c; deliveredByConv.TryGetValue(conv, out c);
                    deliveredByConv[conv] = c + 1;
                }
                if (changed) SaveOffline();
                foreach (KeyValuePair<string, int> kv in deliveredByConv)
                    RaiseSys(kv.Key, I18n.F("csOfflineDeliveredFmt", kv.Value));
            }
            finally
            {
                lock (offlineLock) { offlineFlushing = false; }
            }
        }

        static void OnFileAccepted(CsMessage m)
        {
            LoadPendingFiles();
            Queue<QueueItem> q;
            lock (pendingFiles) { if (!pendingFiles.TryGetValue(m.From, out q) || q.Count == 0) return; }
            QueueItem it = q.Peek();
            if (it == null) return;
            if (!string.IsNullOrEmpty(m.FileName) && m.FileName != it.Rel) return; // 回执与队首不匹配
            PushFile(m.From, it, m.FileOffset);
        }

        // 队首文件彻底失败（超重试次数 / 文件丢失 / 对端长时间离线）：出队并提示
        static void DropPending(string to, QueueItem it, string msgKey)
        {
            LoadPendingFiles();
            Queue<QueueItem> q = null;
            lock (pendingFiles)
            {
                Queue<QueueItem> qq;
                if (pendingFiles.TryGetValue(to, out qq) && qq.Count > 0 && qq.Peek() == it) qq.Dequeue();
                q = qq;
                if (q != null && q.Count == 0) pendingFiles.Remove(to);
            }
            SavePendingFiles();
            RaiseSys(to, I18n.F(msgKey, it.Rel));
            if (q != null && q.Count > 0) SendNextOffer(to);
        }

        static void PushFile(string to, QueueItem it, long offset)
        {
            if (!File.Exists(it.Abs)) { DropPending(to, it, "csFileGoneFmt"); return; }
            int port = PeerPort(to);
            if (port <= 0) { it.Tries++; it.LastFail = DateTime.Now.Ticks; return; }
            if (offset < 0 || offset > it.Size) offset = 0;   // 对端偏移异常时整文件重传
            TcpClient c = null;
            bool ok = false;
            try
            {
                c = new TcpClient(PeerIp(to), port);
                NetworkStream ns = c.GetStream();
                CsMessage start = new CsMessage();
                start.Type = "FileStart"; start.From = CsNet.Uid(); start.To = to;
                start.FileName = it.Rel; start.FileSize = it.Size; start.FileOffset = offset;
                WriteFrame(ns, start);
                using (FileStream fs = new FileStream(it.Abs, FileMode.Open, FileAccess.Read))
                {
                    fs.Seek(offset, SeekOrigin.Begin);
                    byte[] buf = new byte[64 * 1024];
                    long remain = it.Size - offset;
                    while (remain > 0)
                    {
                        int r = fs.Read(buf, 0, (int)Math.Min(buf.Length, remain));
                        if (r <= 0) break;
                        ns.Write(buf, 0, r);
                        remain -= r;
                    }
                    ns.Flush();
                }
                ok = true;
                Queue<QueueItem> q;
                lock (pendingFiles)
                {
                    if (pendingFiles.TryGetValue(to, out q) && q.Count > 0) q.Dequeue();
                    if (q != null && q.Count == 0) pendingFiles.Remove(to);
                }
                it.Tries = 0;
            }
            catch
            {
                // 传输中断：留在队首，等心跳定时重试（见 RetryPendingFiles）
                it.Tries++;
                it.LastFail = DateTime.Now.Ticks;
            }
            finally { try { if (c != null) c.Close(); } catch { } }
            SavePendingFiles();
            if (ok)
            {
                Queue<QueueItem> q2;
                lock (pendingFiles) pendingFiles.TryGetValue(to, out q2);
                if (q2 != null && q2.Count > 0) SendNextOffer(to);
            }
        }

        // 心跳每 5 秒调一次：对方离线时保留队列等其上线补发（保留 7 天）；
        // 在线时对失败项重试（最多 5 次），未发出过的立即发 FileOffer，长时间无应答则重发邀请
        static void RetryPendingFiles()
        {
            LoadPendingFiles();
            List<string> targets;
            lock (pendingFiles) targets = new List<string>(pendingFiles.Keys);
            foreach (string to in targets)
            {
                QueueItem it = null;
                lock (pendingFiles)
                {
                    Queue<QueueItem> q;
                    if (!pendingFiles.TryGetValue(to, out q) || q.Count == 0) continue;
                    it = q.Peek();
                }
                if (it == null) continue;
                long now = DateTime.Now.Ticks;
                if (it.Added > 0 && now - it.Added > TimeSpan.TicksPerDay * OfflineRetentionDays)
                {
                    DropPending(to, it, "csFileExpiredFmt");
                    continue;
                }
                if (!PeerOnline(to)) continue;                 // 对方离线：保留待发队列，上线后自动补发
                if (!File.Exists(it.Abs)) { DropPending(to, it, "csFileGoneFmt"); continue; }
                if (it.Tries > 0)
                {
                    if (now - it.LastFail < TimeSpan.TicksPerSecond * 5) continue;
                    if (it.Tries >= 5) { DropPending(to, it, "csFileFailFmt"); continue; }
                    lock (pendingFiles) { it.Tries++; it.LastFail = now; }
                    SavePendingFiles();
                    SendNextOffer(to);
                }
                else if (!it.Offered)
                {
                    SendNextOffer(to);
                }
                else if (it.OfferAt > 0 && now - it.OfferAt > TimeSpan.TicksPerMinute * 3)
                {
                    // 发出邀请后长时间没有应答（对方可能重启或提示被忽略）：轻量重发邀请
                    SendNextOffer(to);
                }
            }
        }

        // 一个文件发完后，继续发送队列里的下一个（文件夹批量传输）
        static void SendNextOffer(string to)
        {
            LoadPendingFiles();
            QueueItem it = null;
            lock (pendingFiles)
            {
                if (offerBusy.Contains(to)) return;
                offerBusy.Add(to);
                Queue<QueueItem> q;
                if (pendingFiles.TryGetValue(to, out q) && q.Count > 0) it = q.Peek();
            }
            if (it == null) { lock (pendingFiles) offerBusy.Remove(to); return; }
            try
            {
                if (it.Added > 0 && DateTime.Now.Ticks - it.Added > TimeSpan.TicksPerDay * OfflineRetentionDays)
                {
                    DropPending(to, it, "csFileExpiredFmt");
                    return;
                }
                if (!File.Exists(it.Abs)) { DropPending(to, it, "csFileGoneFmt"); return; }
                if (!PeerOnline(to)) return;          // 对方离线：留在队列里，等上线后由 Kick/心跳补发
                CsMessage offer = new CsMessage();
                offer.Type = "FileOffer"; offer.From = CsNet.Uid(); offer.To = to;
                offer.FileName = it.Rel; offer.FileSize = it.Size;
                bool ok = SendTcp(to, offer);
                lock (pendingFiles) { it.Offered = ok; if (ok) it.OfferAt = DateTime.Now.Ticks; }
                SavePendingFiles();
            }
            finally
            {
                lock (pendingFiles) offerBusy.Remove(to);
            }
        }

        // ---------- 兼容网关回注入口 ----------
        public static void RaiseMessage(CsMessage m) { if (OnMessage != null) OnMessage(m); }

        public static void InjectIncoming(CsMessage m) { HandleMessage(m, CsNet.IpOf(m.From)); }

        public static void InjectFileOffer(CsMessage m)
        {
            if (CsStore.IsBlocked(m.From) || !CsNet.MatchSubnet(m.From)) return;
            if (AppData.CsAutoReceive) CsIpmsg.RequestFile(m);
            else if (OnFileOffer != null) OnFileOffer(m);
            CsStore.Add(m);
            if (OnMessage != null) OnMessage(m);
        }

        public static string CompatSafeRelative(string rel) { return SafeRelative(rel); }

        // 兼容好友进/出好友列表（uid 固定为 ip:0，与自有 ip:PID 不冲突）
        public static void CompatPeer(string ip, string name, string host, string sign, bool remove)
        {
            string uid = CsIpmsg.UidOf(ip);
            bool changed = false;
            lock (lockObj)
            {
                CsPeer p;
                if (remove)
                {
                    if (CsStore.Peers.Remove(uid)) changed = true;
                }
                else
                {
                    if (!CsStore.Peers.TryGetValue(uid, out p)) { p = new CsPeer(); p.Group = CsStore.ContactGroups[0]; CsStore.Peers[uid] = p; changed = true; }
                    if (p.Uid != uid) changed = true;
                    p.Uid = uid; p.IP = ip; p.Name = name; p.Status = "online";
                    p.Sign = sign; p.AvatarKey = ""; p.AvatarData = "";
                    p.TcpPort = CsIpmsg.Port; p.LastSeen = DateTime.Now.Ticks;
                }
            }
            if (changed)
            {
                try { CsStore.SavePeers(); } catch { }
                if (OnPeersChanged != null) OnPeersChanged();
            }
        }

        public static void CompatNotify(string text)
        {
            try
            {
                if (TrayApp.Current != null)
                    TrayApp.Current.ShowCsBalloon(I18n.T("pageChuanshu"), text);
            }
            catch { }
        }

        // 用户上线提醒（托盘）：仅在开关打开时通知，独立走 ShowOnlineBalloon，
        // 不受「收到消息桌面通知」限制。加启动静默与去重，避免开机/重扫时整屏好友集中弹窗。
        static DateTime onlineNotifyReadyAt = DateTime.MinValue;
        static string lastOnlineKey = "";
        static DateTime lastOnlineAt = DateTime.MinValue;
        public static void OnlineArrived(string uid, string name)
        {
            try
            {
                if (!AppData.CsOnlineNotify || string.IsNullOrEmpty(name)) return;
                if (DateTime.Now < onlineNotifyReadyAt) return;               // 启动后 12 秒内静默
                string key = (uid ?? "") + "|" + name;
                if (key == lastOnlineKey && (DateTime.Now - lastOnlineAt).TotalSeconds < 5) return; // 同一人 5 秒内去重
                lastOnlineKey = key; lastOnlineAt = DateTime.Now;
                if (TrayApp.Current != null) TrayApp.Current.ShowOnlineBalloon(name);
            }
            catch { }
        }

        // ---------- 对外发送 ----------
        public static bool SendChat(string to, string text)
        {
            CsMessage m = new CsMessage();
            m.Type = "Chat"; m.From = CsNet.Uid(); m.To = to; m.Text = text;
            m.Name = CsNet.DisplayName(); m.Id = Guid.NewGuid().ToString("N");
            m.AvatarData = CsUi.SelfAvatarData(); m.TcpPort = CsNet.TcpPort;
            if (to == CsNet.Uid())
            {
                // 发给自己：本地直落库并回显，不走网络
                CsStore.Add(m);
                if (OnMessage != null) OnMessage(m);
                return true;
            }
            bool ok;
            if (CsIpmsg.IsPeer(to)) ok = CsIpmsg.SendChat(to, text, m);
            else ok = SendTcp(to, m);
            if (!ok) QueueOffline(m, to);
            CsStore.Add(m);
            return ok;
        }

        public static int SendGroup(string groupId, string text)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return 0;
            CsMessage m = new CsMessage();
            m.Type = "Group"; m.From = CsNet.Uid(); m.Group = groupId; m.Text = text;
            m.Name = CsNet.DisplayName(); m.Id = Guid.NewGuid().ToString("N");
            m.AvatarData = CsUi.SelfAvatarData(); m.TcpPort = CsNet.TcpPort;
            int ok = 0;
            foreach (string mem in g.Members)
            {
                if (mem == CsNet.Uid()) continue;
                if (SendTcp(mem, m)) ok++;
                else QueueOffline(m, mem);      // 离线的群成员单独暂存，上线后补发
            }
            CsStore.Add(m);
            return ok;
        }

        public static void SendBroadcast(string text)
        {
            CsMessage m = new CsMessage();
            m.Type = "Chat"; m.From = CsNet.Uid(); m.To = "*"; m.Text = text; m.Name = CsNet.DisplayName();
            Broadcast(m);
            try { CsIpmsg.SendBroadcast(text); } catch { }
            CsStore.Add(m);
        }

        // 撤回通知：把原消息的 Id / 文件名 / 发送时间发给对端，让其删除对应记录
        public static void SendRecall(string to, string groupId, string origId, string fileName, DateTime origTime)
        {
            CsMessage r = new CsMessage();
            r.Type = "Recall"; r.From = CsNet.Uid();
            r.Group = groupId ?? ""; r.To = to ?? "";
            r.Extra = origId ?? ""; r.FileName = fileName ?? ""; r.Time = origTime;
            if (!string.IsNullOrEmpty(groupId))
            {
                CsGroup g;
                if (CsStore.Groups.TryGetValue(groupId, out g))
                    foreach (string mem in g.Members)
                        if (mem != CsNet.Uid()) SendTcp(mem, r);
            }
            else if (!string.IsNullOrEmpty(to)) SendTcp(to, r);
        }

        // 已读回执：把对方发来的一批消息 Id 回传，让其标记"已读"（受 CsReadReceipt 控制）
        public static void SendReadAck(string to, string groupId, List<string> ids)
        {
            if (ids == null || ids.Count == 0) return;
            CsMessage r = new CsMessage();
            r.Type = "ReadAck"; r.From = CsNet.Uid();
            r.Group = groupId ?? ""; r.To = to ?? "";
            r.Extra = string.Join(",", ids.ToArray());
            if (!string.IsNullOrEmpty(groupId))
            {
                CsGroup g;
                if (CsStore.Groups.TryGetValue(groupId, out g))
                    foreach (string mem in g.Members)
                        if (mem != CsNet.Uid()) SendTcp(mem, r);
            }
            else if (!string.IsNullOrEmpty(to)) SendTcp(to, r);
        }

        public static bool Shake(string to)
        {
            CsMessage m = new CsMessage();
            m.Type = "Shake"; m.From = CsNet.Uid(); m.To = to;
            return SendTcp(to, m);
        }

        // 远程协助信令走同一条 TCP 短连接（不进聊天记录）
        public static bool SendRaw(CsMessage m)
        {
            return SendTcp(m.To, m);
        }

        // ---------- 群管理 ----------
        public static CsGroup CreateGroup(string name, List<string> members)
        {
            CsGroup g = new CsGroup();
            g.Id = "g_" + Guid.NewGuid().ToString("N").Substring(0, 10);
            g.Name = name; g.Owner = CsNet.Uid();
            g.Members.Add(CsNet.Uid());
            foreach (string mem in members) if (!g.Members.Contains(mem)) g.Members.Add(mem);
            CsStore.Groups[g.Id] = g;
            CsStore.SaveGroups();

            CsMessage op = new CsMessage();
            op.Type = "GroupOp"; op.Op = "create"; op.From = CsNet.Uid();
            op.Extra = g.Id + "|" + string.Join(",", g.Members.ToArray());
            op.Text = g.Name;
            foreach (string mem in members) SendTcp(mem, op);
            return g;
        }

        // 邀请好友进已有群：本地合并成员，广播完整成员表，离线成员上线后由 create/add 同步
        public static bool AddGroupMembers(string groupId, List<string> uids)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return false;
            if (uids == null || uids.Count == 0) return false;
            List<string> added = new List<string>();
            foreach (string u in uids)
            {
                if (string.IsNullOrEmpty(u) || g.Members.Contains(u)) continue;
                g.Members.Add(u); added.Add(u);
            }
            if (added.Count == 0) return false;
            CsStore.SaveGroups();

            CsMessage op = new CsMessage();
            op.Type = "GroupOp"; op.Op = "add"; op.From = CsNet.Uid();
            op.Group = groupId; op.Text = g.Name;
            op.Extra = string.Join(",", g.Members.ToArray());
            op.Name = CsNet.DisplayName(); op.Id = Guid.NewGuid().ToString("N");
            foreach (string mem in g.Members) if (mem != CsNet.Uid()) SendTcp(mem, op);

            string who = CsNet.DisplayName();
            StringBuilder names = new StringBuilder();
            foreach (string u in added)
            {
                CsPeer p; string nm = u;
                lock (CsStore.Peers) if (CsStore.Peers.TryGetValue(u, out p) && !string.IsNullOrEmpty(p.Name)) nm = p.Name;
                if (names.Length > 0) names.Append("、");
                names.Append(nm);
            }
            RaiseSys(groupId, I18n.F("csGroupInvited", who, names.ToString()));
            CsStore.RaiseChanged();
            return true;
        }

        // 群主改名：广播 rename，成员端同步
        public static bool RenameGroup(string groupId, string name)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return false;
            if (g.Owner != CsNet.Uid()) return false;
            name = (name ?? "").Trim();
            if (name.Length == 0) return false;
            if (name.Length > 30) name = name.Substring(0, 30);
            g.Name = name;
            CsStore.SaveGroups();
            CsMessage op = new CsMessage();
            op.Type = "GroupOp"; op.Op = "rename"; op.From = CsNet.Uid();
            op.Group = groupId; op.Text = name; op.Name = CsNet.DisplayName();
            op.Id = Guid.NewGuid().ToString("N");
            foreach (string mem in g.Members) if (mem != CsNet.Uid()) SendTcp(mem, op);
            RaiseSys(groupId, I18n.F("csGroupRenamed", name));
            CsStore.RaiseChanged();
            return true;
        }

        // 群公告：仅群主可改，改动通过 GroupOp notice 广播
        public static void SetGroupNotice(string groupId, string notice)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return;
            notice = (notice ?? "").Trim();
            if (notice.Length > 500) notice = notice.Substring(0, 500);
            g.Notice = notice;
            CsStore.SaveGroups();
            CsMessage op = new CsMessage();
            op.Type = "GroupOp"; op.Group = groupId; op.Op = "notice"; op.From = CsNet.Uid();
            op.Text = notice; op.Name = CsNet.DisplayName(); op.Id = Guid.NewGuid().ToString("N");
            foreach (string mem in g.Members) if (mem != CsNet.Uid()) SendTcp(mem, op);
            CsStore.RaiseChanged();
            RaiseSys(groupId, I18n.T("csGroupNoticeSaved"));
        }

        public static bool IsGroupOwner(string groupId)
        {
            CsGroup g;
            return CsStore.Groups.TryGetValue(groupId, out g) && g.Owner == CsNet.Uid();
        }

        // 群文件：登记并广播（接收方只记清单，文件本体仍走普通文件发送）
        public static void ShareGroupFile(string groupId, string path)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            FileInfo fi = new FileInfo(path);
            string name = Path.GetFileName(path);
            GroupFileInfo f = new GroupFileInfo();
            f.Name = name; f.Size = fi.Length; f.Sender = CsNet.Uid();
            f.SenderName = CsNet.DisplayName(); f.Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm"); f.Path = path;
            CsStore.AddGroupFile(groupId, f);
            CsMessage m = new CsMessage();
            m.Type = "GroupFile"; m.Group = groupId; m.From = CsNet.Uid(); m.To = "";
            m.FileName = name; m.FileSize = fi.Length; m.Name = CsNet.DisplayName();
            m.Id = Guid.NewGuid().ToString("N"); m.Time = DateTime.Now;
            foreach (string mem in g.Members) if (mem != CsNet.Uid()) SendTcp(mem, m);
            RaiseSys(groupId, I18n.F("csGroupFileShared", CsNet.DisplayName(), name));
        }

        // 文本里是否 @ 了我（或 @全体成员 / @all）
        public static bool MentionsMe(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('@') < 0) return false;
            string me = CsNet.DisplayName();
            if (!string.IsNullOrEmpty(me) && text.IndexOf("@" + me, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (text.IndexOf("@全体成员", StringComparison.Ordinal) >= 0) return true;
            if (text.IndexOf("@所有人", StringComparison.Ordinal) >= 0) return true;
            if (text.IndexOf("@all", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static void HandleGroupOp(CsMessage m)
        {
            switch (m.Op)
            {
                case "create":
                {
                    string[] parts = m.Extra.Split('|');
                    string gid = parts[0];
                    string mem = parts.Length > 1 ? parts[1] : "";
                    CsGroup g;
                    if (!CsStore.Groups.TryGetValue(gid, out g))
                    {
                        g = new CsGroup(); g.Id = gid; g.Owner = m.From;
                        CsStore.Groups[gid] = g;
                    }
                    g.Name = m.Text;
                    g.Members.Clear();
                    foreach (string x in mem.Split(',')) if (x.Length > 0 && !g.Members.Contains(x)) g.Members.Add(x);
                    if (!g.Members.Contains(CsNet.Uid())) g.Members.Add(CsNet.Uid());
                    if (!g.Members.Contains(m.From)) g.Members.Add(m.From);
                    CsStore.SaveGroups();
                    CsStore.RaiseChanged();
                    break;
                }
                case "add":
                {
                    CsGroup ag;
                    if (!CsStore.Groups.TryGetValue(m.Group, out ag))
                    {
                        ag = new CsGroup(); ag.Id = m.Group; ag.Owner = m.From;
                        CsStore.Groups[ag.Id] = ag;
                    }
                    if (!string.IsNullOrEmpty(m.Text)) ag.Name = m.Text;
                    if (!string.IsNullOrEmpty(m.Extra))
                        foreach (string x in m.Extra.Split(','))
                            if (x.Length > 0 && !ag.Members.Contains(x)) ag.Members.Add(x);
                    if (!ag.Members.Contains(CsNet.Uid())) ag.Members.Add(CsNet.Uid());
                    CsStore.SaveGroups();
                    CsStore.RaiseChanged();
                    break;
                }
                case "rename":
                {
                    CsGroup rg;
                    if (CsStore.Groups.TryGetValue(m.Group, out rg) && !string.IsNullOrEmpty(m.Text))
                    {
                        rg.Name = m.Text;
                        CsStore.SaveGroups();
                        CsStore.RaiseChanged();
                    }
                    break;
                }
                case "leave":
                {
                    CsGroup g;
                    if (CsStore.Groups.TryGetValue(m.Group, out g))
                    {
                        g.Members.Remove(m.From);
                        CsStore.SaveGroups();
                        CsStore.RaiseChanged();
                    }
                    break;
                }
                case "dismiss":
                    if (CsStore.Groups.ContainsKey(m.Group))
                    {
                        CsStore.Groups.Remove(m.Group);
                        CsStore.SaveGroups();
                        CsStore.RaiseChanged();
                    }
                    break;
                case "kick":
                {
                    CsGroup g;
                    if (CsStore.Groups.TryGetValue(m.Group, out g))
                    {
                        g.Members.Remove(m.Extra);
                        if (g.Admins != null) g.Admins.Remove(m.Extra);
                        CsStore.SaveGroups();
                        CsStore.RaiseChanged();
                        if (m.Extra == CsNet.Uid()) RaiseSys(m.Group, I18n.T("csKicked"));
                    }
                    break;
                }
                case "admin":
                {
                    CsGroup g;
                    if (CsStore.Groups.TryGetValue(m.Group, out g))
                    {
                        string[] pp = (m.Extra ?? "").Split('|');
                        string uid = pp.Length > 0 ? pp[0] : "";
                        bool on = pp.Length > 1 && pp[1] == "1";
                        if (g.Admins == null) g.Admins = new List<string>();
                        if (on) { if (!g.Admins.Contains(uid)) g.Admins.Add(uid); } else g.Admins.Remove(uid);
                        CsStore.SaveGroups();
                        CsStore.RaiseChanged();
                    }
                    break;
                }
                case "transfer":
                {
                    CsGroup g;
                    if (CsStore.Groups.TryGetValue(m.Group, out g))
                    {
                        g.Owner = m.Extra;
                        if (g.Admins != null) g.Admins.Remove(m.Extra);
                        CsStore.SaveGroups();
                        CsStore.RaiseChanged();
                        if (m.Extra == CsNet.Uid()) RaiseSys(m.Group, I18n.T("csYouAreOwner"));
                    }
                    break;
                }
            }
        }

        public static void LeaveGroup(string groupId)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return;
            CsMessage op = new CsMessage();
            op.Type = "GroupOp"; op.Group = groupId; op.Op = "leave"; op.From = CsNet.Uid();
            foreach (string mem in g.Members) if (mem != CsNet.Uid()) SendTcp(mem, op);
            g.Members.Remove(CsNet.Uid());
            if (g.Members.Count <= 1) CsStore.Groups.Remove(groupId);
            CsStore.SaveGroups();
            CsStore.RaiseChanged();
        }

        public static void DismissGroup(string groupId)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return;
            bool owner = g.Owner == CsNet.Uid();
            CsMessage op = new CsMessage();
            op.Type = "GroupOp"; op.Group = groupId; op.Op = owner ? "dismiss" : "dismissRequest"; op.From = CsNet.Uid();
            foreach (string mem in g.Members) SendTcp(mem, op);
            if (owner) CsStore.Groups.Remove(groupId);
        }

        // S5：群主移出成员（广播 kick）
        public static void KickMember(string groupId, string uid)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return;
            if (g.Owner != CsNet.Uid() || uid == g.Owner) return;
            g.Members.Remove(uid);
            if (g.Admins != null) g.Admins.Remove(uid);
            CsStore.SaveGroups(); CsStore.RaiseChanged();
            CsMessage op = new CsMessage();
            op.Type = "GroupOp"; op.Group = groupId; op.Op = "kick"; op.From = CsNet.Uid(); op.Extra = uid;
            foreach (string mem in g.Members) SendTcp(mem, op);
            SendTcp(uid, op);
            RaiseSys(groupId, I18n.T("csKickDone"));
        }

        // S5：群主设/取消管理员（广播 admin）
        public static void SetAdmin(string groupId, string uid, bool on)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return;
            if (g.Owner != CsNet.Uid() || uid == g.Owner) return;
            if (g.Admins == null) g.Admins = new List<string>();
            if (on) { if (!g.Admins.Contains(uid)) g.Admins.Add(uid); } else g.Admins.Remove(uid);
            CsStore.SaveGroups(); CsStore.RaiseChanged();
            CsMessage op = new CsMessage();
            op.Type = "GroupOp"; op.Group = groupId; op.Op = "admin"; op.From = CsNet.Uid(); op.Extra = uid + "|" + (on ? "1" : "0");
            foreach (string mem in g.Members) if (mem != CsNet.Uid()) SendTcp(mem, op);
        }

        // S5：转让群主（广播 transfer）
        public static void TransferOwner(string groupId, string uid)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(groupId, out g)) return;
            if (g.Owner != CsNet.Uid() || uid == g.Owner || !g.Members.Contains(uid)) return;
            g.Owner = uid;
            if (g.Admins != null) g.Admins.Remove(uid);
            CsStore.SaveGroups(); CsStore.RaiseChanged();
            CsMessage op = new CsMessage();
            op.Type = "GroupOp"; op.Group = groupId; op.Op = "transfer"; op.From = CsNet.Uid(); op.Extra = uid;
            foreach (string mem in g.Members) if (mem != CsNet.Uid()) SendTcp(mem, op);
            RaiseSys(groupId, I18n.T("csOwnerTransferred"));
        }

        // ---------- 文件传输（含断点续传）----------
        public static void SendFile(string to, string path) { SendFile(to, path, null); }

        // relName 可指定对方看到/保存的文件名：多图合并时会带上组前缀，供双方折叠渲染识别
        public static void SendFile(string to, string path, string relName)
        {
            if (CsIpmsg.IsPeer(to)) { try { CsIpmsg.SendFile(to, path); } catch { } return; }
            LoadPendingFiles();
            bool wasEmpty = true;
            lock (pendingFiles)
            {
                Queue<QueueItem> q0;
                if (pendingFiles.TryGetValue(to, out q0) && q0.Count > 0) wasEmpty = false;
            }
            if (File.Exists(path))
            {
                FileInfo fi = new FileInfo(path);
                string rel = string.IsNullOrEmpty(relName) ? Path.GetFileName(path) : relName;
                Enqueue(to, new QueueItem { Abs = path, Rel = rel, Size = fi.Length });
            }
            else if (Directory.Exists(path))
            {
                SendFolder(to, path);
            }
            else return;
            if (wasEmpty) SendNextOffer(to);
        }

        // 递归打包整个文件夹：按相对路径排队，逐文件发送
        static void SendFolder(string to, string dir)
        {
            string baseName = Path.GetFileName(dir.TrimEnd('\\', '/'));
            string[] files;
            try { files = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories); }
            catch { return; }
            string root = dir.TrimEnd('\\', '/');
            foreach (string f in files)
            {
                string relUnder = f.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
                string rel = baseName + "/" + relUnder;
                FileInfo fi = new FileInfo(f);
                Enqueue(to, new QueueItem { Abs = f, Rel = rel, Size = fi.Length });
            }
        }

        static void Enqueue(string to, QueueItem it)
        {
            LoadPendingFiles();
            if (string.IsNullOrEmpty(it.To)) it.To = to;
            if (it.Added <= 0) it.Added = DateTime.Now.Ticks;
            lock (pendingFiles)
            {
                Queue<QueueItem> q;
                if (!pendingFiles.TryGetValue(to, out q)) { q = new Queue<QueueItem>(); pendingFiles[to] = q; }
                q.Enqueue(it);
            }
            SavePendingFiles();
        }

        static void HandleFileChannel(NetworkStream ns, CsMessage m)
        {
            // 对端作为接收方：m.FileName/FileSize/FileOffset，把剩余字节写入保存目录
            try
            {
                string dir = CsNet.SaveDir();
                string sub = CsNet.ArchiveSub(m.From, m.Name);
                if (sub.Length > 0)
                {
                    dir = Path.Combine(dir, sub);
                    try { Directory.CreateDirectory(dir); } catch { }
                }
                string safe = SafeRelative(m.FileName);
                string full = Path.Combine(dir, safe);
                string fdir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(fdir) && !Directory.Exists(fdir)) Directory.CreateDirectory(fdir);
                long existing = File.Exists(full) ? new FileInfo(full).Length : 0;
                long offset = m.FileOffset;
                if (offset < 0) offset = 0;
                if (offset > m.FileSize) offset = 0;
                using (FileStream fs = new FileStream(full, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read))
                {
                    // 幂等：重复收到同一文件时按偏移覆盖，不做无限追加
                    if (fs.Length > offset) fs.SetLength(offset);
                    fs.Seek(offset, SeekOrigin.Begin);
                    byte[] buf = new byte[64 * 1024];
                    long remain = m.FileSize - offset;
                    while (remain > 0)
                    {
                        int r = ns.Read(buf, 0, (int)Math.Min(buf.Length, remain));
                        if (r <= 0) break;
                        fs.Write(buf, 0, r);
                        remain -= r;
                    }
                }
                CsMessage done = new CsMessage();
                // From 必须是真正的发送方，否则接收方窗口会把收到的图片画成自己发的
                done.Type = "FileDone"; done.From = m.From; done.To = CsNet.Uid(); done.FileName = m.FileName;
                done.Extra = sub.Length > 0 ? "arc:" + sub : "";
                SendTcp(m.From, done);
                CsStore.Add(done);
                if (OnMessage != null) OnMessage(done);
            }
            catch { }
        }

        static string Sanitize(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        // 保留相对目录结构：逐段清洗，拒绝返回上级（..）
        static string SafeRelative(string rel)
        {
            string[] segs = rel.Replace('\\', '/').Split('/');
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < segs.Length; i++)
            {
                string s = Sanitize(segs[i]).Trim('.', ' ', '\t');
                if (s.Length == 0 || s == "..") continue;
                if (sb.Length > 0) sb.Append(Path.DirectorySeparatorChar);
                sb.Append(s);
            }
            return sb.ToString();
        }
    }

    // ===================== 格格传书：内置皮肤 / 表情 / 提示音 =====================
    class ChatSkin
    {
        public static string Label(ChatSkin s)
        {
            string k = "skin_" + s.Key;
            string t = I18n.T(k);
            return t == k ? s.Name : t;
        }

        public string Key;
        public string Name;
        public Color Body;
        public Color Card;
        public Color Rail;
        public Color Line;
        public Color Accent;
        public Color Highlight;
        public string Group;    // classic 经典 / element 五行 / solid 纯色 / custom 自选纯色

        public ChatSkin(string key, string name, Color body, Color card, Color rail, Color line, Color accent, Color highlight)
            : this(key, name, body, card, rail, line, accent, highlight, "classic") { }

        public ChatSkin(string key, string name, Color body, Color card, Color rail, Color line, Color accent, Color highlight, string group)
        {
            Key = key; Name = name; Body = body; Card = card; Rail = rail;
            Line = line; Accent = accent; Highlight = highlight; Group = group;
        }

        // 经典 5 套 + 五行（金木水火土）5 套，以 5 列网格展示
        public static readonly ChatSkin[] All = new ChatSkin[] {
            new ChatSkin("cloud",  "云白", Color.FromArgb(246,247,249), Color.White, Color.FromArgb(255,255,255), Color.FromArgb(229,231,235), Color.FromArgb(201,150,43), Color.FromArgb(251,243,226)),
            new ChatSkin("mint",   "青柠", Color.FromArgb(241,249,244), Color.White, Color.FromArgb(250,255,252), Color.FromArgb(218,235,225), Color.FromArgb(47,158,104), Color.FromArgb(226,246,235)),
            new ChatSkin("mist",   "雾蓝", Color.FromArgb(243,247,253), Color.White, Color.FromArgb(250,252,255), Color.FromArgb(218,228,243), Color.FromArgb(71,119,214), Color.FromArgb(230,238,252)),
            new ChatSkin("sakura", "樱粉", Color.FromArgb(255,247,250), Color.White, Color.FromArgb(255,251,253), Color.FromArgb(242,222,231), Color.FromArgb(214,95,134), Color.FromArgb(253,234,241)),
            new ChatSkin("sand",   "暖沙", Color.FromArgb(252,248,241), Color.FromArgb(255,253,249), Color.FromArgb(255,251,244), Color.FromArgb(238,226,210), Color.FromArgb(193,132,70), Color.FromArgb(248,238,224)),
            // 五行：金（素白 + 鎏金）、木（新芽绿）、水（湖水蓝）、火（朱焰红）、土（赭土黄）
            new ChatSkin("jin",  "金", Color.FromArgb(251,248,240), Color.FromArgb(255,253,247), Color.FromArgb(254,251,244), Color.FromArgb(230,220,198), Color.FromArgb(160,124,48), Color.FromArgb(248,240,218), "element"),
            new ChatSkin("mu",   "木", Color.FromArgb(242,250,244), Color.FromArgb(253,255,253), Color.FromArgb(248,254,249), Color.FromArgb(210,232,214), Color.FromArgb(44,142,80),  Color.FromArgb(228,245,232), "element"),
            new ChatSkin("shui", "水", Color.FromArgb(240,247,253), Color.FromArgb(252,255,255), Color.FromArgb(246,251,255), Color.FromArgb(205,228,243), Color.FromArgb(36,120,196), Color.FromArgb(224,240,252), "element"),
            new ChatSkin("huo",  "火", Color.FromArgb(255,245,241), Color.FromArgb(255,252,250), Color.FromArgb(255,248,244), Color.FromArgb(245,217,206), Color.FromArgb(214,72,54),  Color.FromArgb(255,231,222), "element"),
            new ChatSkin("tu",   "土", Color.FromArgb(251,246,238), Color.FromArgb(255,253,246), Color.FromArgb(254,250,241), Color.FromArgb(234,222,201), Color.FromArgb(160,104,46), Color.FromArgb(247,237,220), "element")
        };

        // 纯色皮肤：参考飞秋，只用一种主色，由它推出一整套同色系配色
        public static readonly ChatSkin[] Solids = new ChatSkin[] {
            FromSolid("solid_indigo", "靛蓝", Color.FromArgb(58, 112, 210), "solid"),
            FromSolid("solid_pine",   "松绿", Color.FromArgb(36, 150, 112), "solid"),
            FromSolid("solid_amber",  "琥珀", Color.FromArgb(214, 146, 30), "solid"),
            FromSolid("solid_red",    "朱砂", Color.FromArgb(204, 68, 58), "solid"),
            FromSolid("solid_plum",   "紫檀", Color.FromArgb(126, 84, 172), "solid")
        };

        static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        // 用单一主色生成纯色皮肤：底色/卡片/边线/高亮都是主色向白色淡化的同色系
        public static ChatSkin FromSolid(string key, string name, Color raw, string group)
        {
            float lum = (0.299f * raw.R + 0.587f * raw.G + 0.114f * raw.B) / 255f;
            Color accent = raw;
            if (lum > 0.72f) accent = Mix(raw, Color.Black, (lum - 0.72f) * 1.6f + 0.16f);
            else if (lum < 0.20f) accent = Mix(raw, Color.White, 0.24f);
            return new ChatSkin(key, name,
                Mix(accent, Color.White, 0.90f),
                Mix(accent, Color.White, 0.975f),
                Mix(accent, Color.White, 0.94f),
                Mix(accent, Color.White, 0.74f),
                accent,
                Mix(accent, Color.White, 0.85f), group);
        }

        public static Color CustomColor()
        {
            string s = AppData.CsSkinCustom;
            if (!string.IsNullOrEmpty(s))
            {
                string[] p = s.Split(',');
                int r, g, b;
                if (p.Length == 3 && int.TryParse(p[0].Trim(), out r) && int.TryParse(p[1].Trim(), out g) && int.TryParse(p[2].Trim(), out b)
                    && r >= 0 && r <= 255 && g >= 0 && g <= 255 && b >= 0 && b <= 255)
                    return Color.FromArgb(r, g, b);
            }
            return Color.FromArgb(58, 112, 210);
        }

        public static ChatSkin Custom { get { return FromSolid("custom", "自选", CustomColor(), "custom"); } }

        public static ChatSkin Get(string key)
        {
            string raw = key ?? "";
            if (raw.StartsWith("ggwr_"))
            {
                string col = Rewards.SkinColor(raw);
                if (!string.IsNullOrEmpty(col))
                {
                    string[] a = col.Split(',');
                    int r, g, b;
                    if (a.Length == 3 && int.TryParse(a[0], out r) && int.TryParse(a[1], out g) && int.TryParse(a[2], out b))
                        return FromSolid(raw, Rewards.SkinName(raw), Color.FromArgb(r, g, b), "imported");
                }
                return All[0];
            }
            string k = string.IsNullOrEmpty(key) ? "cloud" : key.ToLowerInvariant();
            if (k == "default") k = "cloud";
            if (k == "custom") return Custom;
            foreach (ChatSkin s in All) if (s.Key == k) return s;
            foreach (ChatSkin s in Solids) if (s.Key == k) return s;
            return All[0];
        }

        // 已通过 .ggwr 导入的传书皮肤（出现在换肤面板的「定制皮肤」区）
        public static ChatSkin[] Imported()
        {
            try
            {
                List<RewardRecord> l = Rewards.ImportedSkins();
                List<ChatSkin> r = new List<ChatSkin>();
                foreach (RewardRecord rec in l)
                {
                    string key = "ggwr_" + rec.Id;
                    if (rec != null && !string.IsNullOrEmpty(rec.Color)) r.Add(Get(key));
                }
                return r.ToArray();
            }
            catch { return new ChatSkin[0]; }
        }

        public static ChatSkin Current { get { return Get(AppData.CsSkin); } }
    }

    // ===================== 五行聊天皮肤：国风底纹 / 气泡 / 控件装饰 =====================
    // 金木水火土五套皮肤不只是一套配色，每个元素都有专属底纹、气泡形状、输入框与选择器缩略图
    static class ElementArt
    {
        public static bool Is(string key)
        {
            return key == "jin" || key == "mu" || key == "shui" || key == "huo" || key == "tu";
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        static Color A(Color c, int alpha)
        {
            if (alpha < 0) alpha = 0; else if (alpha > 255) alpha = 255;
            return Color.FromArgb(alpha, c.R, c.G, c.B);
        }

        // 我方可读渐变气泡（白字）+ 输入框描边共用的主色
        public static void BubbleColors(string key, out Color top, out Color bottom)
        {
            switch (key)
            {
                case "mu": top = Color.FromArgb(72, 158, 104); bottom = Color.FromArgb(32, 108, 62); return;
                case "shui": top = Color.FromArgb(66, 144, 212); bottom = Color.FromArgb(28, 92, 160); return;
                case "huo": top = Color.FromArgb(232, 102, 70); bottom = Color.FromArgb(176, 50, 28); return;
                case "tu": top = Color.FromArgb(190, 136, 80); bottom = Color.FromArgb(128, 82, 38); return;
                default: top = Color.FromArgb(196, 148, 64); bottom = Color.FromArgb(134, 92, 28); return;   // jin
            }
        }

        static GraphicsPath RoundPath(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            p.FillMode = FillMode.Winding;
            float d = rad * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d < 2f) d = 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // 气泡：自己的右上角收尖（朝向右侧头像），对方左上角收尖，像 QQ 主题气泡
        static GraphicsPath AsymPath(Rectangle r, int rad, int sharp, bool mine)
        {
            GraphicsPath p = new GraphicsPath();
            p.FillMode = FillMode.Winding;
            int d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d < 2) d = 2;
            int s = Math.Min(sharp * 2, Math.Min(r.Width, r.Height));
            if (s < 1) s = 1;
            if (mine) p.AddArc(r.X, r.Y, d, d, 180, 90);
            else p.AddArc(r.X, r.Y, s, s, 180, 90);
            if (mine) p.AddArc(r.Right - s, r.Y, s, s, 270, 90);
            else p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static PointF Bez(PointF a, PointF b, PointF c, PointF d, float t)
        {
            float u = 1f - t;
            float x = u * u * u * a.X + 3f * u * u * t * b.X + 3f * u * t * t * c.X + t * t * t * d.X;
            float y = u * u * u * a.Y + 3f * u * u * t * b.Y + 3f * u * t * t * c.Y + t * t * t * d.Y;
            return new PointF(x, y);
        }

        static void Star4(Graphics g, float cx, float cy, float rad, Color c)
        {
            if (rad < 0.8f) return;
            float inner = rad * 0.26f;
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddPolygon(new PointF[] {
                    new PointF(cx, cy - rad), new PointF(cx + inner, cy - inner),
                    new PointF(cx + rad, cy), new PointF(cx + inner, cy + inner),
                    new PointF(cx, cy + rad), new PointF(cx - inner, cy + inner),
                    new PointF(cx - rad, cy), new PointF(cx - inner, cy - inner) });
                using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
            }
        }

        static void Leaf(Graphics g, float cx, float cy, float len, float wid, float angleDeg, Color fill, Color vein)
        {
            if (len < 2f) return;
            GraphicsState st = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform(angleDeg);
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddBezier(0f, 0f, len * 0.35f, -wid, len * 0.78f, -wid * 0.60f, len, 0f);
                    p.AddBezier(len, 0f, len * 0.78f, wid * 0.60f, len * 0.35f, wid, 0f, 0f);
                    p.CloseFigure();
                    using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                    using (Pen pen = new Pen(vein, Math.Max(0.8f, len * 0.03f))) g.DrawLine(pen, len * 0.08f, 0f, len * 0.84f, 0f);
                }
            }
            finally { g.Restore(st); }
        }

        static void Flame(Graphics g, float cx, float baseY, float w, float h, Color col)
        {
            if (w < 4f || h < 4f) return;
            using (GraphicsPath p = new GraphicsPath())
            {
                PointF tip = new PointF(cx + w * 0.06f, baseY - h);
                p.AddBezier(cx - w * 0.50f, baseY, cx - w * 0.58f, baseY - h * 0.42f, cx - w * 0.10f, baseY - h * 0.56f, tip.X, tip.Y);
                p.AddBezier(tip.X, tip.Y, cx + w * 0.24f, baseY - h * 0.62f, cx + w * 0.54f, baseY - h * 0.36f, cx + w * 0.48f, baseY);
                p.AddBezier(cx + w * 0.48f, baseY, cx + w * 0.20f, baseY - h * 0.10f, cx - w * 0.20f, baseY - h * 0.10f, cx - w * 0.50f, baseY);
                p.CloseFigure();
                using (SolidBrush b = new SolidBrush(col)) g.FillPath(b, p);
            }
        }

        // 五行小图标：纯图形，不带汉字。金=铜钱+星芒，木=双叶，水=水滴，火=火舌，土=远山
        public static void DrawIcon(Graphics g, float x, float y, float size, ChatSkin s, Color col, bool medal)
        {
            if (size < 5f) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = x + size * 0.5f, cy = y + size * 0.5f;
            if (medal)
            {
                RectangleF halo = new RectangleF(x - size * 0.06f, y - size * 0.06f, size * 1.12f, size * 1.12f);
                using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(col.A * 0.16f), col.R, col.G, col.B)))
                    g.FillEllipse(hb, halo);
                using (Pen hp = new Pen(Color.FromArgb((int)(col.A * 0.42f), col.R, col.G, col.B), Math.Max(0.8f, size * 0.045f)))
                    g.DrawEllipse(hp, halo);
            }
            Color vein = Color.FromArgb((int)(col.A * 0.6f), Mix(col, Color.White, 0.72f));
            Color light = Color.FromArgb(col.A, Mix(col, Color.White, 0.62f));
            using (SolidBrush b = new SolidBrush(col))
            using (Pen pen = new Pen(col, Math.Max(1f, size * 0.085f)))
            using (Pen thin = new Pen(col, Math.Max(0.8f, size * 0.055f)))
            {
                switch (s.Key)
                {
                    case "jin":   // 铜钱 + 一点星芒
                        {
                            float rr = size * 0.33f;
                            g.DrawEllipse(pen, cx - rr, cy - rr, rr * 2f, rr * 2f);
                            float q = size * 0.19f;
                            g.DrawRectangle(thin, cx - q / 2f, cy - q / 2f, q, q);
                            Star4(g, x + size * 0.90f, y + size * 0.10f, size * 0.16f, col);
                            break;
                        }
                    case "mu":    // 斜枝两片新叶
                        {
                            using (Pen stem = new Pen(col, Math.Max(0.9f, size * 0.065f)))
                                g.DrawLine(stem, x + size * 0.16f, y + size * 0.86f, x + size * 0.82f, y + size * 0.18f);
                            Leaf(g, x + size * 0.36f, y + size * 0.62f, size * 0.42f, size * 0.17f, -38f, col, vein);
                            Leaf(g, x + size * 0.52f, y + size * 0.42f, size * 0.36f, size * 0.15f, -112f, col, vein);
                            break;
                        }
                    case "shui":  // 水滴 + 内高光
                        {
                            using (GraphicsPath dp = new GraphicsPath())
                            {
                                dp.AddBezier(cx, y + size * 0.07f,
                                    cx + size * 0.13f, y + size * 0.40f, cx + size * 0.37f, y + size * 0.48f, cx + size * 0.37f, cy + size * 0.09f);
                                dp.AddBezier(cx + size * 0.37f, cy + size * 0.09f,
                                    cx + size * 0.37f, y + size * 0.94f, cx - size * 0.37f, y + size * 0.94f, cx - size * 0.37f, cy + size * 0.09f);
                                dp.AddBezier(cx - size * 0.37f, cy + size * 0.09f,
                                    cx - size * 0.37f, y + size * 0.48f, cx - size * 0.13f, y + size * 0.40f, cx, y + size * 0.07f);
                                dp.CloseFigure();
                                g.FillPath(b, dp);
                            }
                            using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(col.A * 0.55f), Color.White)))
                                g.FillEllipse(hb, cx - size * 0.17f, cy + size * 0.04f, size * 0.12f, size * 0.18f);
                            break;
                        }
                    case "huo":   // 火舌 + 内焰
                        {
                            Flame(g, cx, y + size * 0.90f, size * 0.72f, size * 0.82f, col);
                            Flame(g, cx, y + size * 0.88f, size * 0.34f, size * 0.44f, light);
                            break;
                        }
                    default:      // tu：远山近山 + 地平线
                        {
                            PointF[] peaks = new PointF[] {
                                new PointF(x + size * 0.04f, y + size * 0.82f),
                                new PointF(x + size * 0.31f, y + size * 0.28f),
                                new PointF(x + size * 0.51f, y + size * 0.64f),
                                new PointF(x + size * 0.69f, y + size * 0.40f),
                                new PointF(x + size * 0.96f, y + size * 0.82f) };
                            g.FillPolygon(b, peaks);
                            using (Pen gl = new Pen(col, Math.Max(0.9f, size * 0.06f)))
                                g.DrawLine(gl, x + size * 0.02f, y + size * 0.88f, x + size * 0.98f, y + size * 0.88f);
                            using (SolidBrush sb = new SolidBrush(light))
                                g.FillEllipse(sb, x + size * 0.70f, y + size * 0.10f, size * 0.16f, size * 0.16f);
                            break;
                        }
                }
            }
        }

        // ---------------- 主题前缘造型（Crest）----------------
        // 扩展点：以后加动物主题（猫 / 狗 …）只需三步：
        //   1) ChatSkin.All 增加皮肤（Group 用 "animal"）；
        //   2) BubbleColors 增加该 key 的渐变色；
        //   3) CrestKind 增加映射、DrawMarkGlyph 增加对应画法。
        // 造型固定画在气泡「前缘」并向外横向生长，不占高度，所以多行气泡不会显粗。
        public static string CrestKind(string key)
        {
            if (Is(key)) return key;
            if (key == "animal_cat" || key == "cat") return "cat";
            if (key == "animal_dog" || key == "dog") return "dog";
            return "";
        }

        public static bool HasCrest(string key) { return CrestKind(key) != ""; }

        // 外凸的前缘造型已废弃：主题识别统一收进气泡内的“消息头徽章”，不再加宽也不加高气泡
        public static int CrestWidth()
        {
            return 0;
        }

        // 文字前面的小图标 + 间距（与文字同一行，不另起一行）
        public static int MarkWidth()
        {
            return HasCrest(ChatSkin.Current.Key) ? Math.Max(14, Dpi.S(20)) : 0;
        }

        // 造型坐标系：tx=0 在气泡根部、tx=1 在最外侧；非我方消息水平镜像
        static PointF Q(RectangleF r, float tx, float ty, bool mirror)
        {
            return new PointF(r.X + r.Width * (mirror ? 1f - tx : tx), r.Y + r.Height * ty);
        }

        // 消息头徽章：气泡内、第一行文字前的一枚主题印章（圆底 + 五行/动物线描图标）
        // 后续动物主题（猫 / 狗…）只需在 DrawMarkGlyph 里加 case，不需要改布局或气泡形状。
        public static void PaintBubbleMark(Graphics g, Rectangle body, bool mine, ChatSkin s)
        {
            int mark = MarkWidth();
            if (mark <= 0 || body.Width < 40 || body.Height < 12) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float firstLine = Dpi.S(18);
            float d = Math.Max(12f, Math.Min(mark - Dpi.S(4), Dpi.S(18)));
            float cx = body.X + Dpi.S(10) + d / 2f;
            float cy = body.Y + Dpi.S(8) + firstLine / 2f;
            Color ink = mine ? Color.FromArgb(232, 255, 255, 255) : Mix(s.Accent, Color.Black, 0.06f);
            RectangleF disc = new RectangleF(cx - d / 2f, cy - d / 2f, d, d);
            using (SolidBrush fb = new SolidBrush(mine ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(38, s.Accent)))
                g.FillEllipse(fb, disc);
            using (Pen rp = new Pen(mine ? Color.FromArgb(110, 255, 255, 255) : Color.FromArgb(72, s.Accent), Math.Max(1f, Dpi.S(1))))
                g.DrawEllipse(rp, disc);
            string kind = CrestKind(s.Key);
            float sz = d * 0.62f;
            DrawMarkGlyph(g, kind, s, cx, cy, sz, ink, mine);
        }

        // 徽章里的线描图形：五行 + 预留动物（cat / dog）
        static void DrawMarkGlyph(Graphics g, string kind, ChatSkin s, float cx, float cy, float sz, Color ink, bool mine)
        {
            if (kind == "cat" || kind == "dog")
            {
                // 动物主题：一枚圆脸剪影 + 猫耳 / 垂耳，后续可继续细化
                float r = sz * 0.42f;
                using (SolidBrush b = new SolidBrush(ink))
                {
                    g.FillEllipse(b, cx - r, cy - r * 0.82f, r * 2f, r * 1.72f);
                    if (kind == "cat")
                        g.FillPolygon(b, new PointF[] {
                            new PointF(cx - r * 0.86f, cy - r * 0.50f), new PointF(cx - r * 0.62f, cy - r * 1.42f), new PointF(cx - r * 0.16f, cy - r * 0.80f) });
                    else
                        g.FillEllipse(b, cx - r * 1.42f, cy - r * 0.60f, r * 0.72f, r * 1.42f);
                    if (kind == "cat")
                        g.FillPolygon(b, new PointF[] {
                            new PointF(cx + r * 0.86f, cy - r * 0.50f), new PointF(cx + r * 0.62f, cy - r * 1.42f), new PointF(cx + r * 0.16f, cy - r * 0.80f) });
                    else
                        g.FillEllipse(b, cx + r * 0.70f, cy - r * 0.60f, r * 0.72f, r * 1.42f);
                }
                return;
            }
            DrawIcon(g, cx - sz / 2f, cy - sz / 2f, sz, s, ink, false);
        }

        // ---------------- 聊天区底纹：每一屏高度铺一张国风纹样，随消息滚动 ----------------
        public static void PaintBackdrop(Graphics g, Rectangle r, ChatSkin s)
        {
            if (!Is(s.Key) || r.Width < 8 || r.Height < 8) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(s.Body)) g.FillRectangle(bg, r);
            int tileH = Math.Max(200, Dpi.S(280));
            Rectangle vis = r;
            try
            {
                Rectangle cb = Rectangle.Round(g.ClipBounds);
                if (cb.Width > 0 && cb.Height > 0) vis = cb;
            }
            catch { }
            int t0 = (vis.Top - r.Y) / tileH - 1;
            int t1 = (vis.Bottom - r.Y) / tileH + 1;
            if (t0 < 0) t0 = 0;
            if (t1 < t0) t1 = t0;
            for (int t = t0; t <= t1; t++)
                PaintTile(g, r.X, r.Y + t * tileH, r.Width, tileH, s);
            // 顶部轻轻提亮一下，避免整片底色发闷
            int topH = Math.Min(r.Height, Dpi.S(128));
            if (topH > 4)
            {
                Rectangle tr = new Rectangle(r.X, r.Y, r.Width, topH);
                using (LinearGradientBrush lb = new LinearGradientBrush(tr, A(Color.White, 46), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    g.FillRectangle(lb, tr);
            }
        }

        static void PaintTile(Graphics g, float x, float y, float w, float h, ChatSkin s)
        {
            if (w < 8f || h < 8f) return;
            float k = h / 300f;
            Color ac = s.Accent;
            switch (s.Key)
            {
                case "jin":
                    {
                        // 鎏金：斜向光带 + 铜钱暗纹 + 回纹角花 + 星芒
                        using (SolidBrush b = new SolidBrush(A(ac, 22)))
                            g.FillPolygon(b, new PointF[] {
                                new PointF(x + w * 0.60f, y), new PointF(x + w * 0.70f, y),
                                new PointF(x + w * 0.34f, y + h), new PointF(x + w * 0.24f, y + h) });
                        using (SolidBrush b = new SolidBrush(A(ac, 13)))
                            g.FillPolygon(b, new PointF[] {
                                new PointF(x + w * 0.75f, y), new PointF(x + w * 0.79f, y),
                                new PointF(x + w * 0.43f, y + h), new PointF(x + w * 0.39f, y + h) });
                        float cx = x + w * 0.80f, cy = y + h * 0.33f, rad = 60f * k;
                        using (Pen p = new Pen(A(ac, 34), Math.Max(1f, 1.8f * k)))
                        {
                            g.DrawEllipse(p, cx - rad, cy - rad, rad * 2f, rad * 2f);
                            g.DrawEllipse(p, cx - rad * 0.80f, cy - rad * 0.80f, rad * 1.60f, rad * 1.60f);
                            float sq = rad * 0.30f;
                            g.DrawRectangle(p, cx - sq, cy - sq, sq * 2f, sq * 2f);
                        }
                        using (Pen p = new Pen(A(ac, 40), Math.Max(1f, 1.4f * k)))
                        {
                            float m = 18f * k, ln = 46f * k;
                            g.DrawLines(p, new PointF[] { new PointF(x + m, y + m + ln), new PointF(x + m, y + m), new PointF(x + m + ln, y + m) });
                            g.DrawLines(p, new PointF[] { new PointF(x + m + 7f * k, y + m + ln * 0.62f), new PointF(x + m + 7f * k, y + m + 7f * k), new PointF(x + m + ln * 0.62f, y + m + 7f * k) });
                            float rx = x + w - m, by = y + h - m;
                            g.DrawLines(p, new PointF[] { new PointF(rx - ln, by), new PointF(rx, by), new PointF(rx, by - ln) });
                            g.DrawLines(p, new PointF[] { new PointF(rx - ln * 0.62f, by - 7f * k), new PointF(rx - 7f * k, by - 7f * k), new PointF(rx - 7f * k, by - ln * 0.62f) });
                        }
                        Star4(g, x + w * 0.55f, y + h * 0.16f, 9f * k, A(ac, 95));
                        Star4(g, x + w * 0.88f, y + h * 0.62f, 7f * k, A(ac, 80));
                        Star4(g, x + w * 0.12f, y + h * 0.48f, 6f * k, A(ac, 70));
                        Star4(g, x + w * 0.70f, y + h * 0.80f, 8f * k, A(ac, 70));
                        break;
                    }
                case "mu":
                    {
                        // 青木：竹枝新叶从角落斜出 + 飘叶
                        PointF p0 = new PointF(x + w * 0.00f, y + h * 0.99f);
                        PointF p1 = new PointF(x + w * 0.13f, y + h * 0.72f);
                        PointF p2 = new PointF(x + w * 0.28f, y + h * 0.70f);
                        PointF p3 = new PointF(x + w * 0.42f, y + h * 0.46f);
                        using (Pen stem = new Pen(A(Mix(ac, Color.Black, 0.15f), 44), Math.Max(1.2f, 2.4f * k)))
                            g.DrawBezier(stem, p0, p1, p2, p3);
                        float[] ts = { 0.18f, 0.32f, 0.46f, 0.60f, 0.74f, 0.88f };
                        for (int i = 0; i < ts.Length; i++)
                        {
                            PointF q = Bez(p0, p1, p2, p3, ts[i]);
                            float sign = (i % 2 == 0) ? -1f : 1f;
                            float ang = -38f + sign * 34f + i * 6f;
                            Leaf(g, q.X + sign * 10f * k, q.Y - 6f * k, (40f + (i % 3) * 8f) * k, 19f * k, ang,
                                A(ac, 44), A(Mix(ac, Color.White, 0.35f), 38));
                        }
                        Leaf(g, x + w * 0.78f, y + h * 0.16f, 30f * k, 14f * k, 28f, A(ac, 34), A(ac, 20));
                        Leaf(g, x + w * 0.90f, y + h * 0.30f, 24f * k, 12f * k, 70f, A(ac, 28), A(ac, 16));
                        Leaf(g, x + w * 0.62f, y + h * 0.30f, 22f * k, 11f * k, -18f, A(ac, 26), A(ac, 14));
                        using (Pen p = new Pen(A(ac, 26), Math.Max(1f, 1.4f * k)))
                        {
                            g.DrawBezier(p, x + w * 0.72f, y + h * 0.95f, x + w * 0.78f, y + h * 0.86f, x + w * 0.84f, y + h * 0.92f, x + w * 0.92f, y + h * 0.84f);
                            g.DrawBezier(p, x + w * 0.78f, y + h * 0.74f, x + w * 0.84f, y + h * 0.66f, x + w * 0.90f, y + h * 0.72f, x + w * 0.96f, y + h * 0.64f);
                        }
                        break;
                    }
                case "shui":
                    {
                        // 流水：底部三层水波 + 右上涟漪 + 水滴
                        for (int layer = 0; layer < 3; layer++)
                        {
                            float baseY = y + h - (14f + layer * 16f) * k;
                            float amp = (16f - layer * 3f) * k;
                            using (GraphicsPath p = new GraphicsPath())
                            {
                                p.AddLine(x - 4f, y + h + 4f, x - 4f, baseY);
                                int segs = 2;
                                float step = w / segs;
                                for (int i = 0; i < segs; i++)
                                {
                                    float sx = x + i * step;
                                    float ex = sx + step;
                                    p.AddBezier(sx, baseY, sx + step * 0.34f, baseY - amp, sx + step * 0.66f, baseY + amp, ex, baseY);
                                }
                                p.AddLine(x + w + 4f, baseY, x + w + 4f, y + h + 4f);
                                p.CloseFigure();
                                using (SolidBrush b = new SolidBrush(A(ac, 15 + layer * 11))) g.FillPath(b, p);
                            }
                        }
                        float rcx = x + w * 0.82f, rcy = y + h * 0.24f;
                        using (Pen p = new Pen(A(ac, 34), Math.Max(1f, 1.5f * k)))
                        {
                            for (int i = 0; i < 3; i++)
                            {
                                float rr = (14f + i * 13f) * k;
                                g.DrawEllipse(p, rcx - rr, rcy - rr * 0.62f, rr * 2f, rr * 1.24f);
                            }
                        }
                        using (SolidBrush b = new SolidBrush(A(ac, 42)))
                        {
                            g.FillEllipse(b, x + w * 0.16f, y + h * 0.18f, 7f * k, 7f * k);
                            g.FillEllipse(b, x + w * 0.24f, y + h * 0.30f, 4f * k, 4f * k);
                            g.FillEllipse(b, x + w * 0.70f, y + h * 0.58f, 5f * k, 5f * k);
                        }
                        break;
                    }
                case "huo":
                    {
                        // 流火：底部火舌 + 飘逸火线 + 火星
                        Flame(g, x + w * 0.80f, y + h * 0.985f, 150f * k, 190f * k, A(ac, 30));
                        Flame(g, x + w * 0.86f, y + h * 0.985f, 92f * k, 122f * k, A(Mix(ac, Color.Yellow, 0.25f), 42));
                        Flame(g, x + w * 0.12f, y + h * 0.985f, 110f * k, 130f * k, A(ac, 22));
                        using (Pen p = new Pen(A(ac, 40), Math.Max(1f, 1.8f * k)))
                        {
                            g.DrawBezier(p, x + w * 0.10f, y + h * 0.34f, x + w * 0.22f, y + h * 0.20f, x + w * 0.34f, y + h * 0.42f, x + w * 0.46f, y + h * 0.26f);
                            g.DrawBezier(p, x + w * 0.16f, y + h * 0.48f, x + w * 0.26f, y + h * 0.36f, x + w * 0.36f, y + h * 0.54f, x + w * 0.46f, y + h * 0.42f);
                        }
                        using (SolidBrush b = new SolidBrush(A(ac, 60)))
                        {
                            g.FillEllipse(b, x + w * 0.56f, y + h * 0.20f, 5f * k, 5f * k);
                            g.FillEllipse(b, x + w * 0.40f, y + h * 0.62f, 4f * k, 4f * k);
                            g.FillEllipse(b, x + w * 0.66f, y + h * 0.46f, 3f * k, 3f * k);
                        }
                        break;
                    }
                default: // tu
                    {
                        // 厚土：远山近山 + 暖阳 + 祥云 + 梯田等高线
                        using (SolidBrush b = new SolidBrush(A(ac, 16)))
                        using (GraphicsPath p = new GraphicsPath())
                        {
                            p.AddLine(x, y + h, x, y + h * 0.82f);
                            p.AddBezier(x, y + h * 0.82f, x + w * 0.10f, y + h * 0.62f, x + w * 0.18f, y + h * 0.74f, x + w * 0.28f, y + h * 0.80f);
                            p.AddBezier(x + w * 0.28f, y + h * 0.80f, x + w * 0.38f, y + h * 0.64f, x + w * 0.48f, y + h * 0.60f, x + w * 0.58f, y + h * 0.78f);
                            p.AddBezier(x + w * 0.58f, y + h * 0.78f, x + w * 0.68f, y + h * 0.70f, x + w * 0.76f, y + h * 0.56f, x + w * 0.84f, y + h * 0.74f);
                            p.AddBezier(x + w * 0.84f, y + h * 0.74f, x + w * 0.92f, y + h * 0.66f, x + w * 0.96f, y + h * 0.72f, x + w, y + h * 0.78f);
                            p.AddLine(x + w, y + h * 0.78f, x + w, y + h);
                            p.CloseFigure();
                            g.FillPath(b, p);
                        }
                        using (SolidBrush b = new SolidBrush(A(ac, 24)))
                        using (GraphicsPath p = new GraphicsPath())
                        {
                            p.AddLine(x, y + h, x, y + h * 0.90f);
                            p.AddBezier(x, y + h * 0.90f, x + w * 0.12f, y + h * 0.72f, x + w * 0.22f, y + h * 0.86f, x + w * 0.34f, y + h * 0.90f);
                            p.AddBezier(x + w * 0.34f, y + h * 0.90f, x + w * 0.48f, y + h * 0.74f, x + w * 0.60f, y + h * 0.72f, x + w * 0.74f, y + h * 0.88f);
                            p.AddBezier(x + w * 0.74f, y + h * 0.88f, x + w * 0.86f, y + h * 0.78f, x + w * 0.94f, y + h * 0.82f, x + w, y + h * 0.88f);
                            p.AddLine(x + w, y + h * 0.88f, x + w, y + h);
                            p.CloseFigure();
                            g.FillPath(b, p);
                        }
                        float sx = x + w * 0.78f, sy = y + h * 0.18f, sr = 24f * k;
                        using (SolidBrush b = new SolidBrush(A(ac, 16))) g.FillEllipse(b, sx - sr, sy - sr, sr * 2f, sr * 2f);
                        using (Pen p = new Pen(A(ac, 46), Math.Max(1f, 1.6f * k))) g.DrawEllipse(p, sx - sr, sy - sr, sr * 2f, sr * 2f);
                        using (Pen p = new Pen(A(ac, 40), Math.Max(1f, 1.6f * k)))
                        {
                            float c1x = x + w * 0.16f, c1y = y + h * 0.22f, r1 = 20f * k;
                            g.DrawArc(p, c1x - r1, c1y - r1, r1 * 2f, r1 * 2f, 140, 250);
                            g.DrawArc(p, c1x + r1 * 0.50f, c1y + r1 * 0.45f, r1 * 1.3f, r1 * 1.3f, 170, 230);
                            g.DrawBezier(p, c1x + r1 * 0.55f, c1y + r1 * 0.95f, c1x + r1 * 2.1f, c1y + r1 * 1.25f, c1x + r1 * 3.0f, c1y + r1 * 0.65f, c1x + r1 * 4.2f, c1y + r1 * 0.95f);
                        }
                        using (Pen p = new Pen(A(ac, 30), Math.Max(1f, 1.3f * k)))
                        {
                            g.DrawBezier(p, x + w * 0.34f, y + h * 0.86f, x + w * 0.44f, y + h * 0.78f, x + w * 0.54f, y + h * 0.90f, x + w * 0.66f, y + h * 0.82f);
                            g.DrawBezier(p, x + w * 0.44f, y + h * 0.92f, x + w * 0.54f, y + h * 0.86f, x + w * 0.62f, y + h * 0.95f, x + w * 0.74f, y + h * 0.88f);
                        }
                        break;
                    }
            }
        }

        // ---------------- 顶部标题条：渐变 + 细饰线 + 印章 ----------------
        public static void PaintHeader(Graphics g, Rectangle r, ChatSkin s, int rightReserve)
        {
            if (!Is(s.Key) || r.Width < 16 || r.Height < 8) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush baseB = new SolidBrush(s.Card)) g.FillRectangle(baseB, r);
            int end = Math.Max(Dpi.S(150), r.Width - Dpi.S(rightReserve));
            Rectangle band = new Rectangle(0, 0, end, r.Height - 1);
            using (LinearGradientBrush lb = new LinearGradientBrush(band, Mix(s.Accent, Color.White, 0.80f), s.Card, 0f))
                g.FillRectangle(lb, band);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                g.FillPolygon(b, new PointF[] {
                    new PointF(end * 0.56f, 0), new PointF(end * 0.74f, 0),
                    new PointF(end * 0.52f, r.Height), new PointF(end * 0.34f, r.Height) });
            float seal = Dpi.S(24);
            if (end > seal + Dpi.S(70))
                DrawIcon(g, end - seal - Dpi.S(14), (r.Height - seal) / 2f - 1f, seal, s,
                    Color.FromArgb(215, Mix(s.Accent, Color.Black, 0.06f)), true);
            int lineH = Math.Max(1, Dpi.S(2));
            Rectangle lr = new Rectangle(0, r.Height - lineH - 1, end, lineH);
            using (LinearGradientBrush lg = new LinearGradientBrush(new Rectangle(0, r.Height - lineH - 1, Math.Max(4, end), Math.Max(2, lineH + 1)), s.Accent, Mix(s.Accent, s.Card, 0.72f), 0f))
                g.FillRectangle(lg, lr);
            using (Pen p = new Pen(s.Line, 1f)) g.DrawLine(p, 0, r.Height - 1, r.Width, r.Height - 1);
        }

        // ---------------- 气泡：前缘主题造型 + 渐变主体 + 文字前小图标 ----------------
        public static void PaintBubble(Graphics g, Rectangle r, bool mine, ChatSkin s)
        {
            if (!HasCrest(s.Key) || r.Width < 4 || r.Height < 4) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color top, bottom;
            BubbleColors(s.Key, out top, out bottom);
            int crest = CrestWidth();
            int norm = Math.Max(6, Dpi.S(13));
            int sharp = Math.Max(2, Dpi.S(4));
            // 主体让出前缘造型的宽度；气泡高度完全沿用文字高度，不另起图标行
            Rectangle body = mine
                ? new Rectangle(r.X, r.Y, Math.Max(4, r.Width - crest), r.Height)
                : new Rectangle(r.X + crest, r.Y, Math.Max(4, r.Width - crest), r.Height);

            // 1) 主体：阴影 + 渐变 + 顶部高光 + 描边（消息头在左，两侧都用“左上收尖”的朝向）
            if (mine)
            {
                using (GraphicsPath sp = AsymPath(new Rectangle(body.X, body.Y + Dpi.S(2), body.Width, body.Height), norm, sharp, false))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(26, bottom.R, bottom.G, bottom.B)))
                    g.FillPath(sb, sp);
                Rectangle br = new Rectangle(body.X, body.Y, body.Width, Math.Max(2, body.Height - Dpi.S(2)));
                using (GraphicsPath bp = AsymPath(br, norm, sharp, false))
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(br, top, bottom, 90f))
                        g.FillPath(lb, bp);
                    GraphicsState st = g.Save();
                    try
                    {
                        g.SetClip(bp, CombineMode.Intersect);
                        Rectangle gr = new Rectangle(br.X, br.Y, br.Width, Math.Max(2, br.Height / 2));
                        using (LinearGradientBrush hl = new LinearGradientBrush(gr, Color.FromArgb(56, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                            g.FillRectangle(hl, gr);
                    }
                    finally { g.Restore(st); }
                    using (Pen pen = new Pen(Color.FromArgb(96, 255, 255, 255), 1f)) g.DrawPath(pen, bp);
                }
            }
            else
            {
                using (GraphicsPath sp = AsymPath(new Rectangle(body.X + Dpi.S(1), body.Y + Dpi.S(2), body.Width, body.Height), norm, sharp, false))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(14, 60, 60, 70)))
                    g.FillPath(sb, sp);
                Rectangle br = new Rectangle(body.X, body.Y, body.Width, Math.Max(2, body.Height - Dpi.S(2)));
                using (GraphicsPath bp = AsymPath(br, norm, sharp, false))
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(br, Mix(s.Card, Color.White, 0.4f), Mix(s.Accent, s.Card, 0.90f), 90f))
                        g.FillPath(lb, bp);
                    using (Pen pen = new Pen(Mix(s.Accent, Color.White, 0.40f), 1.2f)) g.DrawPath(pen, bp);
                }
            }

            // 3) 文字前面的小图标（同色系线条，不出现汉字、不增加高度）
            PaintBubbleMark(g, body, mine, s);
        }

        // ---------------- 输入框外框：渐变描边 + 外发光 ----------------
        public static void PaintInputFrame(Graphics g, Rectangle r, bool active, ChatSkin s)
        {
            if (!Is(s.Key) || r.Width < 16 || r.Height < 16) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color top, bottom;
            BubbleColors(s.Key, out top, out bottom);
            using (GraphicsPath p = RoundPath(r, Dpi.S(12)))
            {
                using (Pen gl = new Pen(A(s.Accent, active ? 46 : 24), Dpi.S(5))) g.DrawPath(gl, p);
                if (active)
                    using (Pen gl2 = new Pen(A(s.Accent, 86), Dpi.S(2) * 1.2f)) g.DrawPath(gl2, p);
                using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(r.X, r.Y, Math.Max(2, r.Width), Math.Max(2, r.Height)), top, bottom, 35f))
                using (Pen pen = new Pen(lb, active ? 2.2f : 1.5f))
                    g.DrawPath(pen, p);
            }
        }

        // 输入卡顶部细饰：短渐变条 + 细线 + 小印章
        public static void PaintInputTrim(Graphics g, Rectangle r, ChatSkin s)
        {
            if (!Is(s.Key) || r.Width < 80 || r.Height < 20) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int x = Dpi.S(16), y = Dpi.S(5), hgt = Math.Max(2, Dpi.S(3));
            int bw = Math.Min(Dpi.S(62), Math.Max(Dpi.S(24), r.Width / 5));
            Color top, bottom;
            BubbleColors(s.Key, out top, out bottom);
            Rectangle bar = new Rectangle(x, y, bw, hgt);
            using (GraphicsPath p = RoundPath(bar, hgt / 2f))
            using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(bar.X, bar.Y, bar.Width, Math.Max(2, bar.Height + 1)), top, bottom, 0f))
                g.FillPath(lb, p);
            int seal = Math.Max(10, Dpi.S(13));
            int sealX = r.Right - seal - Dpi.S(14), sealY = Dpi.S(2);
            using (Pen pen = new Pen(Mix(s.Accent, Color.White, 0.55f), 1f))
                g.DrawLine(pen, bar.Right + Dpi.S(8), y + hgt / 2f, Math.Max(bar.Right + Dpi.S(9), sealX - Dpi.S(8)), y + hgt / 2f);
            DrawIcon(g, sealX, sealY, seal, s, Color.FromArgb(220, Mix(s.Accent, Color.Black, 0.05f)), false);
        }

        // ---------------- 选择器缩略图：迷你主题场景（底纹 + 一对气泡 + 印章） ----------------
        public static void PaintPickerTile(Graphics g, Rectangle r, ChatSkin s)
        {
            if (!Is(s.Key) || r.Width < 16 || r.Height < 12) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color top, bottom;
            BubbleColors(s.Key, out top, out bottom);
            using (GraphicsPath p = RoundPath(r, Dpi.S(7)))
            {
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(p, CombineMode.Intersect);
                    Rectangle wash = new Rectangle(r.X, r.Y, r.Width, r.Height);
                    using (LinearGradientBrush lb = new LinearGradientBrush(wash, Mix(s.Accent, Color.White, 0.78f), s.Body, 115f))
                        g.FillRectangle(lb, wash);
                    // 迷你底纹（同一套纹样按小尺寸画）
                    PaintTile(g, r.X, r.Y, r.Width, r.Height, s);
                    int pad = Math.Max(3, Dpi.S(4));
                    int bh = Math.Max(8, (int)(r.Height * 0.26f));
                    int av = Math.Max(5, (int)(bh * 0.62f));
                    int bwIn = Math.Max(12, (int)(r.Width * 0.48f));
                    // 对方白色气泡 + 头像圆点
                    Rectangle rbIn = new Rectangle(r.X + pad + av + 2, r.Y + pad, bwIn, bh);
                    using (GraphicsPath bp = RoundPath(rbIn, bh * 0.40f))
                    {
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(242, 255, 255, 255))) g.FillPath(sb, bp);
                        using (Pen pen = new Pen(Mix(s.Accent, Color.White, 0.35f), Math.Max(1f, r.Height * 0.022f))) g.DrawPath(pen, bp);
                    }
                    using (SolidBrush wb = new SolidBrush(Mix(s.Accent, Color.White, 0.55f)))
                    {
                        g.FillRectangle(wb, rbIn.X + 3, rbIn.Y + bh * 0.30f, Math.Max(2, bwIn * 0.52f), Math.Max(1, bh * 0.14f));
                        g.FillRectangle(wb, rbIn.X + 3, rbIn.Y + bh * 0.58f, Math.Max(2, bwIn * 0.34f), Math.Max(1, bh * 0.14f));
                    }
                    using (SolidBrush ab = new SolidBrush(Mix(s.Accent, Color.White, 0.42f)))
                        g.FillEllipse(ab, r.X + pad, r.Y + pad + (bh - av) / 2f, av, av);
                    using (Pen ap = new Pen(Mix(s.Accent, Color.White, 0.15f), Math.Max(1f, r.Height * 0.018f)))
                        g.DrawEllipse(ap, r.X + pad, r.Y + pad + (bh - av) / 2f, av, av);
                    // 我的渐变气泡 + 头像圆点
                    int bwOut = Math.Max(12, (int)(r.Width * 0.46f));
                    Rectangle rbOut = new Rectangle(r.Right - pad - av - 2 - bwOut, r.Bottom - pad - bh, bwOut, bh);
                    using (GraphicsPath bp = RoundPath(rbOut, bh * 0.40f))
                    {
                        using (LinearGradientBrush lb2 = new LinearGradientBrush(rbOut, top, bottom, 90f)) g.FillPath(lb2, bp);
                    }
                    using (SolidBrush wb = new SolidBrush(Color.FromArgb(205, 255, 255, 255)))
                    {
                        g.FillRectangle(wb, rbOut.X + 3, rbOut.Y + bh * 0.30f, Math.Max(2, bwOut * 0.50f), Math.Max(1, bh * 0.14f));
                        g.FillRectangle(wb, rbOut.X + 3, rbOut.Y + bh * 0.58f, Math.Max(2, bwOut * 0.30f), Math.Max(1, bh * 0.14f));
                    }
                    Rectangle avOut = new Rectangle(r.Right - pad - av, r.Bottom - pad - bh + (bh - av) / 2, av, av);
                    using (GraphicsPath ap = RoundPath(avOut, av / 2f))
                    using (LinearGradientBrush ab = new LinearGradientBrush(avOut, top, bottom, 90f))
                        g.FillPath(ab, ap);
                    // 右上角小印章
                    float seal = Math.Max(11f, r.Height * 0.34f);
                    if (r.Width > seal + pad * 2 + bwIn + av)
                        DrawIcon(g, r.Right - pad - seal, r.Y + pad - 1, seal, s,
                            Color.FromArgb(190, Mix(s.Accent, Color.Black, 0.08f)), false);
                }
                finally { g.Restore(st); }
            }
        }
    }

    // 五行皮肤用的自绘小控件：透明行容器、底纹画布、渐变标题条、渐变发送按钮、圆角时间药丸
    class RowPanel : Panel
    {
        public RowPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }
    }

    class SkinRowsPanel : Panel
    {
        public SkinRowsPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            ChatSkin s = ChatSkin.Current;
            if (ElementArt.Is(s.Key) && Width > 0 && Height > 0)
                ElementArt.PaintBackdrop(e.Graphics, ClientRectangle, s);
            else
                base.OnPaintBackground(e);
        }
    }

    class SkinHeaderPanel : Panel
    {
        public int RightReserve = 150;   // 右侧工具栏预留宽度（逻辑像素），避免标题条印章与群工具按钮重叠
        public SkinHeaderPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ChatSkin s = ChatSkin.Current;
            if (ElementArt.Is(s.Key))
                ElementArt.PaintHeader(g, ClientRectangle, s, RightReserve);
            else
            {
                using (SolidBrush b = new SolidBrush(s.Card)) g.FillRectangle(b, ClientRectangle);
                using (Pen pen = new Pen(s.Line, 1)) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            }
            base.OnPaint(e);
        }
    }

    class PillLabel : Control
    {
        public PillLabel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = new Font("Microsoft YaHei", 8.5f);
            TabStop = false;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (r.Width < 4 || r.Height < 4) return;
            using (GraphicsPath p = BubblePanel.RoundRect(r, r.Height / 2))
            {
                using (SolidBrush b = new SolidBrush(BackColor)) g.FillPath(b, p);
                ChatSkin s = ChatSkin.Current;
                if (ElementArt.Is(s.Key))
                    using (Pen pen = new Pen(ElementArt.Mix(s.Accent, Color.White, 0.55f), 1f)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    class SkinSendButton : Button
    {
        bool hot, down;
        public SkinSendButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent) { down = true; Invalidate(); base.OnMouseDown(mevent); }
        protected override void OnMouseUp(MouseEventArgs mevent) { down = false; Invalidate(); base.OnMouseUp(mevent); }
        protected override void OnPaint(PaintEventArgs e)
        {
            ChatSkin s = ChatSkin.Current;
            if (!ElementArt.Is(s.Key)) { base.OnPaint(e); return; }
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color top, bottom;
            ElementArt.BubbleColors(s.Key, out top, out bottom);
            if (down) { Color t = top; top = bottom; bottom = t; }
            else if (hot) { top = ElementArt.Mix(top, Color.White, 0.16f); bottom = ElementArt.Mix(bottom, Color.White, 0.10f); }
            Color parentBg = (Parent != null) ? Parent.BackColor : Color.White;
            using (SolidBrush bg = new SolidBrush(parentBg)) g.FillRectangle(bg, ClientRectangle);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(9)))
            {
                using (LinearGradientBrush lb = new LinearGradientBrush(r, top, bottom, 90f)) g.FillPath(lb, p);
                using (Pen pen = new Pen(Color.FromArgb(84, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }


    class CsEmojiPack
    {
        public string Key;
        public string Name;
        public string[] Items;
        public CsEmojiPack(string key, string name, string[] items) { Key = key; Name = name; Items = items; }
    }

    static class CsEmoji
    {
        public static readonly CsEmojiPack[] BuiltinPacks = new CsEmojiPack[] {
            new CsEmojiPack("super", "超级表情", EmojiArt.Tokens(0, 48)),
            new CsEmojiPack("small", "小黄脸表情", EmojiArt.Tokens(1, 64)),
            new CsEmojiPack("classic", "经典表情", EmojiArt.Tokens(2, 64)),
            new CsEmojiPack("emoji", "emoji 表情", EmojiArt.Tokens(3, 64)),
            new CsEmojiPack("round", "圆脸萌", EmojiArt.Tokens(4, 32)),
            new CsEmojiPack("mood", "心情日记", EmojiArt.Tokens(5, 32)),
            new CsEmojiPack("festival", "节日祝福", EmojiArt.Tokens(6, 32)),
            new CsEmojiPack("animal", "软萌动物", EmojiArt.Tokens(7, 24)),
            new CsEmojiPack("zodiac", "十二瑞兽 · 国风雅集", EmojiArt.Tokens(8, 48)),
            new CsEmojiPack("festive", "雪梅迎春 · 双旦呈祥", EmojiArt.Tokens(9, 8))
        };

        // 内置 10 套 + 通过 .ggwr 导入的定制表情包（运行时动态追加）
        public static CsEmojiPack[] Packs
        {
            get
            {
                List<CsEmojiPack> l = new List<CsEmojiPack>(BuiltinPacks);
                try
                {
                    foreach (RewardRecord r in RewardPack.ImportedPacks())
                    {
                        if (r == null || r.Slot < 0 || r.Count < 1) continue;
                        string[] toks = EmojiArt.CustomTokens(r.Slot, Math.Min(r.Count, EmojiArt.Span));
                        l.Add(new CsEmojiPack("ggwr_" + r.Id, r.Name, toks));
                    }
                }
                catch { }
                return l.ToArray();
            }
        }

        public static CsEmojiPack Get(string key)
        {
            CsEmojiPack[] packs = Packs;
            string raw = key ?? "";
            string k = raw.Length == 0 ? "zodiac" : raw.ToLowerInvariant();
            if (k == "default") k = "zodiac";
            foreach (CsEmojiPack p in packs) if (p.Key.ToLowerInvariant() == k) return p;
            return packs[0];
        }

        public static int IndexOfKey(string key)
        {
            CsEmojiPack[] packs = Packs;
            string k = string.IsNullOrEmpty(key) ? "zodiac" : key.ToLowerInvariant();
            if (k == "default") k = "zodiac";
            for (int i = 0; i < packs.Length; i++) if (packs[i].Key.ToLowerInvariant() == k) return i;
            return 0;
        }

        public static string Label(CsEmojiPack p)
        {
            string k = "emoji_" + p.Key;
            string t = I18n.T(k);
            return t == k ? p.Name : t;
        }

        public static CsEmojiPack Current { get { return Get(AppData.CsEmotePack); } }

        public static string[] AllItems()
        {
            List<string> all = new List<string>();
            foreach (CsEmojiPack p in Packs)
                foreach (string e in p.Items)
                    if (!all.Contains(e)) all.Add(e);
            return all.ToArray();
        }

        public static string StripTokens(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in text)
                if (!EmojiArt.IsToken(c)) sb.Append(c);
            return sb.ToString();
        }

        // 把私有区表情码位换成可见占位符，供 ListBox / 搜索等纯文本控件显示
        public static string VisibleText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string label = I18n.T("csEmojiTag");   // "[表情]" / "[Emoji]"
            if (label == "csEmojiTag") label = "[表情]";
            StringBuilder sb = new StringBuilder();
            foreach (char c in text)
                sb.Append(EmojiArt.IsToken(c) ? label : c.ToString());
            return sb.ToString();
        }
    }

    // 自绘表情：不依赖系统 emoji 字体，8 套表情包全部矢量绘制，小尺寸也能看清
    static class EmojiArt
    {
        const int Base = 0xE100;
        public const int Span = 64;            // 每套 64 个码位
        public const int PackCount = 10;       // 8 套原有 + 十二瑞兽 + 双旦
        public const int CustomBase = 0xE800;  // 导入的定制表情包使用独立私有区段
        public const int MaxCustomPacks = 32;

        public static string[] Tokens(int pack, int count)
        {
            if (count > Span) count = Span;
            string[] a = new string[count];
            for (int i = 0; i < count; i++) a[i] = ((char)(Base + pack * Span + i)).ToString();
            return a;
        }

        public static string[] CustomTokens(int slot, int count)
        {
            if (count > Span) count = Span;
            if (count < 0) count = 0;
            string[] a = new string[count];
            for (int i = 0; i < count; i++) a[i] = ((char)(CustomBase + slot * Span + i)).ToString();
            return a;
        }

        public static bool IsToken(char c)
        {
            if (c >= Base && c < Base + Span * PackCount) return true;
            return c >= CustomBase && c < CustomBase + Span * MaxCustomPacks;
        }

        public static void DrawToken(Graphics g, string token, Rectangle r)
        {
            DrawTokenCore(g, token, r, true);
        }

        // 静态绘制：输入框小字形、表情面板未悬停格子、表情包选择器预览等不参与动效的位置使用（画静帧第 0 帧）
        public static void DrawTokenStatic(Graphics g, string token, Rectangle r)
        {
            DrawTokenCore(g, token, r, false);
        }

        static void DrawTokenCore(Graphics g, string token, Rectangle r, bool animate)
        {
            if (string.IsNullOrEmpty(token) || token.Length != 1 || !IsToken(token[0])) return;
            int raw = token[0];
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 64f, r.Height / 64f);
            if (raw >= CustomBase)
            {
                int cc = raw - CustomBase;
                int slot = cc / Span, ci = cc % Span;
                DrawCustom(g, slot, ci);
                g.Restore(st);
                return;
            }
            int code = raw - Base;
            int pack = code / Span, idx = code % Span;
            if (pack == 8) { if (!(animate && DrawZodiacAnimated(g, idx)) && !DrawZodiacBitmap(g, idx)) DrawZodiac(g, idx); }
            else if (pack == 9) DrawFestive(g, idx);
            else if (pack == 7) DrawAnimal(g, idx % 24);
            else if (pack == 3) DrawEmoji(g, idx);
            else if (pack == 2 && idx >= 32) DrawEmoji(g, idx - 32);
            else DrawFace(g, pack, idx);
            g.Restore(st);
        }

        static void DrawCustom(Graphics g, int slot, int idx)
        {
            try
            {
                RewardRecord rec = Rewards.PackBySlot(slot);
                if (rec == null || idx >= rec.Count) return;
                Bitmap b = RewardPack.PackBitmap(rec, idx);
                if (b != null) g.DrawImage(b, 0, 0, 64, 64);
            }
            catch { }
        }

        // 十二瑞兽：12 生肖 × 4 动作（拜年 / 比心 / 加油 / 晚安），共 48 枚
        static readonly string[] ZodiacGlyph = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
        static readonly string[] ZodiacAct = { "拜年", "比心", "加油", "晚安" };
        static readonly Color[] ZodiacBg = {
            Color.FromArgb(255,221,186), Color.FromArgb(236,214,176), Color.FromArgb(255,206,154),
            Color.FromArgb(247,225,232), Color.FromArgb(214,236,244), Color.FromArgb(196,226,190),
            Color.FromArgb(250,230,176), Color.FromArgb(238,232,214), Color.FromArgb(244,206,168),
            Color.FromArgb(250,214,176), Color.FromArgb(228,206,170), Color.FromArgb(248,216,210)
        };
        static readonly Color[] ZodiacDeep = {
            Color.FromArgb(178,110,72), Color.FromArgb(140,108,68), Color.FromArgb(190,96,40),
            Color.FromArgb(176,96,124), Color.FromArgb(58,132,158), Color.FromArgb(60,128,76),
            Color.FromArgb(176,124,32), Color.FromArgb(140,132,100), Color.FromArgb(178,104,52),
            Color.FromArgb(166,96,44), Color.FromArgb(138,102,56), Color.FromArgb(170,86,86)
        };

        // 十二生肖瑞兽：240×240 透明 PNG 静帧（编译期内嵌资源 zd_00.png ~ zd_47.png，按 12 生肖 × 4 动作排列）。
        // 懒加载 + 静态缓存：真正画到某一枚时才解码，未用到的表情不占内存；资源缺失时回退到旧的矢量字牌。
        static readonly Bitmap[] ZodiacBits = new Bitmap[48];
        static readonly object ZodiacBitsLock = new object();

        public static bool IsZodiacSticker(char c)
        {
            if (c < Base) return false;
            int code = c - Base;
            return code >= 0 && code < Span * PackCount && code / Span == 8;
        }

        static Bitmap ZodiacBitmap(int idx)
        {
            idx = ((idx % 48) + 48) % 48;
            Bitmap cached = ZodiacBits[idx];
            if (cached != null) return cached;
            lock (ZodiacBitsLock)
            {
                if (ZodiacBits[idx] != null) return ZodiacBits[idx];
                try
                {
                    using (Stream st = typeof(EmojiArt).Assembly.GetManifestResourceStream("zd_" + idx.ToString("00") + ".png"))
                    {
                        if (st == null) return null;
                        using (Bitmap raw = new Bitmap(st))
                        {
                            // 复制一份脱离流的 32bpp 位图，避免 GDI+ 原图依赖已关闭的流
                            Bitmap copy = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppArgb);
                            using (Graphics cg = Graphics.FromImage(copy))
                            {
                                cg.Clear(Color.Transparent);
                                cg.CompositingMode = CompositingMode.SourceCopy;
                                cg.DrawImage(raw, new Rectangle(0, 0, raw.Width, raw.Height));
                            }
                            ZodiacBits[idx] = copy;
                            return copy;
                        }
                    }
                }
                catch { return null; }
            }
        }

        static bool DrawZodiacBitmap(Graphics g, int idx)
        {
            Bitmap b = ZodiacBitmap(idx);
            if (b == null) return false;
            InterpolationMode oldIm = g.InterpolationMode;
            CompositingQuality oldCq = g.CompositingQuality;
            PixelOffsetMode oldPo = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(b, new RectangleF(0f, 0f, 64f, 64f));
            g.InterpolationMode = oldIm;
            g.CompositingQuality = oldCq;
            g.PixelOffsetMode = oldPo;
            return true;
        }

        // ================= 十二生肖贴纸动效（12fps，24 帧 / 2 秒无缝循环） =================
        // 纸偶微动效：基于 240×240 静帧做绕脚底的旋转 / 缩放 / 切变（呼吸、作揖、蹦跳、摇篮），
        // 再叠加与动作匹配的手绘粒子（拜年：金屑；比心：爱心；加油：火花；晚安：月牙 + Zzz）。
        // 不内嵌额外序列帧：运行时按 12fps 实时绘制，聊天与表情面板悬停共用同一套算法，exe 不增重。
        public const int AnimFrames = 24;
        public const int AnimFps = 12;
        public static int ZodiacAnimFrameForProbe = -1;   // 探针用：固定帧号（0..23），-1 表示跟随系统时钟

        struct ZodiacMotion { public float theta, sx, sy, tx, ty, shear; }

        static ZodiacMotion ZodiacMotionAt(int action, double p)
        {
            ZodiacMotion m;
            m.theta = 0f; m.sx = 1f; m.sy = 1f; m.tx = 0f; m.ty = 0f; m.shear = 0f;
            double w = 2 * Math.PI * p;
            float H = 240f;
            if (action == 0)
            {
                // 拜年：两次作揖压身 + 轻摇摆
                double bow = 0.5 * (1 - Math.Cos(2 * w));
                m.theta = (float)(2.2 * Math.Sin(w));
                m.sx = (float)(1 + 0.045 * bow);
                m.sy = (float)(1 - 0.105 * bow);
                m.tx = (float)(0.006 * H * Math.Sin(w));
                m.ty = (float)(0.020 * H * bow);
                m.shear = (float)(0.020 * Math.Sin(w + 0.6) * (0.55 + 0.45 * (1 - bow)));
            }
            else if (action == 1)
            {
                // 比心：左右轻摆 + 小弹 + 顶部柔软摇摆
                m.theta = (float)(4.6 * Math.Sin(w));
                m.sx = (float)(1 + 0.014 * Math.Sin(2 * w));
                m.sy = (float)(1 + 0.020 * Math.Sin(2 * w));
                m.tx = (float)(0.008 * H * Math.Sin(w));
                m.ty = (float)(-0.014 * H * Math.Abs(Math.Sin(w)));
                m.shear = (float)(0.036 * Math.Sin(w));
            }
            else if (action == 2)
            {
                // 加油：两次蹦跳（落地压扁、腾空拉伸）
                double u = (2 * p) % 1.0;
                double s = Math.Sin(Math.PI * u);
                double land = Math.Pow(1 - s, 4);
                m.theta = (float)(2.6 * Math.Sin(2 * w) * s);
                m.sx = (float)(1 - 0.028 * s + 0.05 * land);
                m.sy = (float)(1 + 0.06 * s - 0.06 * land);
                m.tx = (float)(0.006 * H * Math.Sin(2 * w) * s);
                m.ty = (float)(-0.072 * H * s + 0.008 * H * land);
                m.shear = (float)(0.022 * Math.Sin(2 * w) * s);
            }
            else
            {
                // 晚安：缓慢深呼吸 + 摇篮轻晃
                double b = Math.Sin(w);
                m.theta = (float)(2.6 * Math.Sin(w));
                m.sx = (float)(1 + 0.018 * b);
                m.sy = (float)(1 + 0.030 * b);
                m.tx = (float)(0.006 * H * Math.Sin(w));
                m.ty = (float)(0.012 * H * b);
                m.shear = (float)(0.036 * Math.Sin(w));
            }
            return m;
        }

        static int ZodiacAnimFrame(int idx)
        {
            if (ZodiacAnimFrameForProbe >= 0)
                return ((ZodiacAnimFrameForProbe + idx * 5) % AnimFrames + AnimFrames) % AnimFrames;
            uint tick = unchecked((uint)Environment.TickCount);
            long k = (tick * (long)AnimFps / 1000L) % AnimFrames;
            return (int)((k + idx * 5) % AnimFrames);
        }

        public static bool IsZodiacToken(string token)
        {
            return !string.IsNullOrEmpty(token) && token.Length == 1 && IsZodiacSticker(token[0]);
        }

        public static bool ContainsZodiacSticker(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
                if (IsZodiacSticker(text[i])) return true;
            return false;
        }

        // ---------------- 动画驱动登记：12fps 定时让在屏控件重绘，无目标时自动停表 ----------------
        static System.Windows.Forms.Timer zodiacAnimTimer;
        static readonly List<WeakReference> zodiacAnimTargets = new List<WeakReference>();

        public static void RegisterAnimated(Control c)
        {
            if (c == null) return;
            lock (zodiacAnimTargets)
            {
                for (int i = zodiacAnimTargets.Count - 1; i >= 0; i--)
                {
                    Control t = zodiacAnimTargets[i].Target as Control;
                    if (t == null || t.IsDisposed) { zodiacAnimTargets.RemoveAt(i); continue; }
                    if (t == c) { EnsureZodiacAnimTimer(); return; }
                }
                zodiacAnimTargets.Add(new WeakReference(c));
                EnsureZodiacAnimTimer();
            }
        }

        static void EnsureZodiacAnimTimer()
        {
            if (zodiacAnimTimer == null)
            {
                zodiacAnimTimer = new System.Windows.Forms.Timer();
                zodiacAnimTimer.Interval = 1000 / AnimFps;   // 83ms ≈ 12fps
                zodiacAnimTimer.Tick += ZodiacAnimTick;
            }
            if (!zodiacAnimTimer.Enabled) zodiacAnimTimer.Start();
        }

        public static void UnregisterAnimated(Control c)
        {
            if (c == null) return;
            lock (zodiacAnimTargets)
            {
                for (int i = zodiacAnimTargets.Count - 1; i >= 0; i--)
                {
                    Control t = zodiacAnimTargets[i].Target as Control;
                    if (t == null || t == c) zodiacAnimTargets.RemoveAt(i);
                }
                if (zodiacAnimTargets.Count == 0 && zodiacAnimTimer != null) zodiacAnimTimer.Stop();
            }
        }

        static void ZodiacAnimTick(object sender, EventArgs e)
        {
            lock (zodiacAnimTargets)
            {
                int alive = 0;
                for (int i = zodiacAnimTargets.Count - 1; i >= 0; i--)
                {
                    Control t = zodiacAnimTargets[i].Target as Control;
                    if (t == null || t.IsDisposed) { zodiacAnimTargets.RemoveAt(i); continue; }
                    alive++;
                    try { t.Invalidate(); } catch { }
                }
                if (alive == 0 && zodiacAnimTimer != null) zodiacAnimTimer.Stop();
            }
        }

        // ---------------- 手绘粒子 / 符号（240 设计坐标，与贴纸静帧同画布） ----------------
        static Color ZodiacAlpha(Color c, double a)
        {
            int al = (int)Math.Round(Math.Max(0.0, Math.Min(1.0, a)) * 255.0);
            return Color.FromArgb(al, c.R, c.G, c.B);
        }

        static PointF[] ZodiacRotPts(float[] ux, float[] uy, float cx, float cy, double rot, float scale)
        {
            float c = (float)Math.Cos(rot), s = (float)Math.Sin(rot);
            PointF[] pts = new PointF[ux.Length];
            for (int i = 0; i < ux.Length; i++)
                pts[i] = new PointF(cx + (ux[i] * c - uy[i] * s) * scale, cy + (ux[i] * s + uy[i] * c) * scale);
            return pts;
        }

        static readonly float[] ZodiacSparkleUx = { 0f, 0.24f, 1f, 0.24f, 0f, -0.24f, -1f, -0.24f };
        static readonly float[] ZodiacSparkleUy = { -1f, -0.24f, 0f, 0.24f, 1f, 0.24f, 0f, -0.24f };

        static void ZodiacDrawSparkle(Graphics g, float cx, float cy, float r, Color rgb, double alpha, double rot)
        {
            if (alpha <= 0.02 || r <= 0.5f) return;
            PointF[] pts = ZodiacRotPts(ZodiacSparkleUx, ZodiacSparkleUy, cx, cy, rot, r);
            using (SolidBrush b = new SolidBrush(ZodiacAlpha(rgb, alpha))) g.FillPolygon(b, pts);
            float cr = Math.Max(1.2f, r * 0.18f);
            using (SolidBrush b2 = new SolidBrush(ZodiacAlpha(Color.FromArgb(255, 250, 235), Math.Min(1.0, alpha * 1.1))))
                g.FillEllipse(b2, cx - cr, cy - cr, cr * 2f, cr * 2f);
        }

        static void ZodiacDrawDot(Graphics g, float cx, float cy, float r, Color rgb, double alpha)
        {
            if (alpha <= 0.02 || r <= 0.3f) return;
            using (SolidBrush b = new SolidBrush(ZodiacAlpha(rgb, alpha))) g.FillEllipse(b, cx - r, cy - r, r * 2f, r * 2f);
        }

        static void ZodiacDrawHeart(Graphics g, float cx, float cy, float size, Color rgb, double alpha, double rot)
        {
            if (alpha <= 0.02 || size < 1f) return;
            float[] ux = new float[36];
            float[] uy = new float[36];
            for (int k = 0; k < 36; k++)
            {
                double t = 2 * Math.PI * k / 36.0;
                ux[k] = (float)(16.0 * Math.Pow(Math.Sin(t), 3) / 32.0);
                uy[k] = (float)(-(13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t)) / 32.0);
            }
            PointF[] pts = ZodiacRotPts(ux, uy, cx, cy, rot, size);
            using (SolidBrush b = new SolidBrush(ZodiacAlpha(rgb, alpha))) g.FillPolygon(b, pts);
            using (SolidBrush hl = new SolidBrush(ZodiacAlpha(Color.FromArgb(255, 235, 238), alpha * 0.72)))
                g.FillEllipse(hl, cx - 0.23f * size, cy - 0.24f * size, 0.13f * size, 0.11f * size);
        }

        static void ZodiacDrawCrescent(Graphics g, float cx, float cy, float r, Color rgb, double alpha, float rotDeg)
        {
            if (alpha <= 0.02 || r < 1f) return;
            GraphicsState st = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);
                if (rotDeg != 0f) g.RotateTransform(rotDeg);
                using (GraphicsPath p = new GraphicsPath(FillMode.Alternate))
                {
                    p.AddEllipse(-r, -r, r * 2f, r * 2f);
                    float dx = r * 0.40f, dy = -r * 0.18f, r2 = r * 0.86f;
                    p.AddEllipse(dx - r2, dy - r2, r2 * 2f, r2 * 2f);
                    using (SolidBrush b = new SolidBrush(ZodiacAlpha(rgb, alpha))) g.FillPath(b, p);
                }
            }
            finally { g.Restore(st); }
        }

        static FontFamily zodiacZFamily;
        static FontFamily ZodiacZFamily()
        {
            if (zodiacZFamily == null)
            {
                try { zodiacZFamily = new FontFamily("Segoe UI"); }
                catch
                {
                    try { zodiacZFamily = new FontFamily("Arial"); }
                    catch { zodiacZFamily = FontFamily.GenericSansSerif; }
                }
            }
            return zodiacZFamily;
        }

        static void ZodiacDrawZText(Graphics g, string text, float cx, float cy, float emPx, Color rgb, double alpha, float rotDeg)
        {
            if (alpha <= 0.02 || emPx <= 2f) return;
            try
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                    {
                        sf.FormatFlags |= StringFormatFlags.NoClip;
                        path.AddString(text, ZodiacZFamily(), (int)FontStyle.Bold, emPx, new PointF(0f, 0f), sf);
                    }
                    RectangleF b = path.GetBounds();
                    if (b.Width <= 0f || b.Height <= 0f) return;
                    using (Matrix m = new Matrix())
                    {
                        m.Translate(-(b.X + b.Width / 2f), -(b.Y + b.Height / 2f));
                        if (rotDeg != 0f) m.Rotate(rotDeg);
                        m.Translate(cx, cy);
                        path.Transform(m);
                    }
                    using (Pen edge = new Pen(ZodiacAlpha(Color.FromArgb(120, 108, 160), alpha * 0.55), 1.6f))
                    {
                        edge.LineJoin = LineJoin.Round;
                        g.DrawPath(edge, path);
                    }
                    using (SolidBrush fb = new SolidBrush(ZodiacAlpha(rgb, alpha))) g.FillPath(fb, path);
                }
            }
            catch { }
        }

        static void DrawZodiacEffects(Graphics g, int action, double p)
        {
            const float W = 240f;
            double w = 2 * Math.PI * p;
            Color gold = Color.FromArgb(255, 214, 110);
            Color gold2 = Color.FromArgb(255, 238, 176);
            Color red = Color.FromArgb(226, 74, 54);
            Color pink = Color.FromArgb(255, 92, 122);
            Color pink2 = Color.FromArgb(255, 150, 170);

            if (action == 0)
            {
                // 拜年：金色光点 + 红金小纸屑从两侧升起，顶部常驻小星闪烁
                for (int i = 0; i < 8; i++)
                {
                    double ph = i / 8.0;
                    double q = (p + ph) % 1.0;
                    float side = (i % 2 == 0) ? -1f : 1f;
                    float bx = W * (float)(0.5 + side * (0.36 + 0.045 * Math.Sin(i * 2.1)));
                    float by = W * (float)(0.60 - 0.48 * q);
                    float drift = W * (float)(0.022 * Math.Sin(2 * Math.PI * q + i * 1.7) * side);
                    double alpha = Math.Pow(Math.Sin(Math.PI * q), 0.8);
                    float r = W * (float)(0.012 + 0.006 * (i % 3));
                    if (i % 3 == 0)
                        ZodiacDrawSparkle(g, bx + drift, by, r * 2.1f, (i % 2 == 0) ? gold2 : gold, alpha, q * 0.9);
                    else
                    {
                        Color col = (i % 4 == 1) ? red : gold;
                        ZodiacDrawDot(g, bx + drift, by, r * 1.15f, col, alpha * 0.95);
                    }
                }
                for (int k = 0; k < 3; k++)
                {
                    double tw = 0.5 + 0.5 * Math.Sin(w * 2 + k * 2.1);
                    float sx = W * (k == 0 ? 0.12f : (k == 1 ? 0.88f : 0.80f));
                    float sy = W * (k == 0 ? 0.17f : (k == 1 ? 0.14f : 0.36f));
                    ZodiacDrawSparkle(g, sx, sy, W * (float)(0.022 + 0.012 * tw), gold2, 0.45 + 0.5 * tw, w * 0.4 + k);
                }
            }
            else if (action == 1)
            {
                // 比心：粉色爱心从两侧冒出上浮 + 小闪星
                double[] phs = { 0.0, 0.5, 0.25, 0.75 };
                float[] bxs = { 0.77f, 0.80f, 0.20f, 0.17f };
                float[] bys = { 0.58f, 0.52f, 0.55f, 0.50f };
                float[] szs = { 0.075f, 0.058f, 0.052f, 0.042f };
                Color[] cols = { pink, pink2, pink2, pink };
                for (int i = 0; i < 4; i++)
                {
                    double ph = phs[i];
                    double q = (p + ph) % 1.0;
                    float cx = W * (float)(bxs[i] + 0.035 * Math.Sin(2 * Math.PI * q + ph * 6));
                    float cy = W * (float)(bys[i] - 0.42 * q);
                    double alpha = Math.Pow(Math.Sin(Math.PI * q), 0.7);
                    double scale = 0.62 + 0.50 * q;
                    ZodiacDrawHeart(g, cx, cy, W * szs[i] * (float)scale, cols[i], alpha, 0.18 * Math.Sin(2 * Math.PI * q + ph * 4));
                }
                for (int k = 0; k < 4; k++)
                {
                    double tw = 0.5 + 0.5 * Math.Sin(w * 2 + k * 1.57);
                    float sx = W * ((k % 2 == 0) ? 0.12f : 0.88f);
                    float sy = W * (0.22f + 0.12f * (k / 2));
                    ZodiacDrawSparkle(g, sx, sy, W * (float)(0.016 + 0.01 * tw), Color.FromArgb(255, 225, 236), 0.35 + 0.55 * tw, k);
                }
            }
            else if (action == 2)
            {
                // 加油：四角火花迸发 + 与角色同步弹起的小星
                for (int k = 0; k < 4; k++)
                {
                    double tw = 0.5 + 0.5 * Math.Sin(w * 2 + k * 1.57);
                    float sx = W * ((k % 2 == 0) ? 0.11f : 0.89f);
                    float sy = W * (k < 2 ? 0.14f : 0.30f);
                    Color col = (k % 2 == 0) ? gold : Color.FromArgb(255, 170, 70);
                    ZodiacDrawSparkle(g, sx, sy, W * (float)(0.022 + 0.026 * tw), col, 0.55 + 0.45 * tw, 0.4 * k + 0.3 * Math.Sin(w));
                }
                for (int k = 0; k < 2; k++)
                {
                    double u = (2 * p + k * 0.5) % 1.0;
                    double s = Math.Sin(Math.PI * u);
                    float bx = W * (k == 0 ? 0.16f : 0.85f);
                    float by = W * (float)(0.72 - 0.16 * s);
                    ZodiacDrawSparkle(g, bx, by, W * (float)(0.016 + 0.01 * s), gold2, 0.25 + 0.65 * s, u * Math.PI);
                }
            }
            else
            {
                // 晚安：月牙 + 星星闪烁 + Zzz 上浮
                ZodiacDrawCrescent(g, W * 0.19f, W * 0.20f, W * 0.070f, Color.FromArgb(255, 226, 140), 0.95, -20f);
                for (int k = 0; k < 5; k++)
                {
                    double tw = 0.5 + 0.5 * Math.Sin(w + k * 1.3);
                    float sx = W * (k < 2 ? (0.11f + 0.08f * (k % 2)) : (0.78f + 0.06f * ((k - 2) % 2)));
                    float sy = W * (0.11f + 0.09f * (k / 2));
                    ZodiacDrawSparkle(g, sx, sy, W * (float)(0.012 + 0.012 * tw), Color.FromArgb(255, 246, 210), 0.35 + 0.55 * tw, k * 0.7);
                }
                for (int k = 0; k < 3; k++)
                {
                    double q = (p + k / 3.0) % 1.0;
                    float cx = W * (float)(0.74 + 0.11 * q);
                    float cy = W * (float)(0.56 - 0.42 * q);
                    double alpha = Math.Pow(Math.Sin(Math.PI * q), 0.85);
                    float px = W * (float)(0.085 + 0.045 * q);
                    ZodiacDrawZText(g, "Z", cx, cy, px, Color.FromArgb(222, 214, 255), alpha, -10f);
                }
                ZodiacDrawZText(g, "z", W * 0.80f, W * 0.54f, W * 0.055f, Color.FromArgb(222, 214, 255), 0.85 * (0.6 + 0.4 * Math.Sin(w)), -8f);
            }
        }

        static bool DrawZodiacAnimated(Graphics g, int idx)
        {
            Bitmap bmp = ZodiacBitmap(idx);
            if (bmp == null) return false;
            int frame = ZodiacAnimFrame(idx);
            double p = frame / (double)AnimFrames;
            ZodiacMotion m = ZodiacMotionAt(idx & 3, p);
            const float S = 64f / 240f;     // 切到 240×240 设计坐标
            const float ax = 120f, ay = 222f;   // 脚底锚点

            // 1) 角色本体：绕脚底锚点的旋转 / 缩放 / 顶部切变
            GraphicsState stImg = g.Save();
            try
            {
                g.ScaleTransform(S, S);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.CompositingQuality = CompositingQuality.HighQuality;
                double th = m.theta * Math.PI / 180.0;
                float c = (float)Math.Cos(th), s = (float)Math.Sin(th);
                float m11 = c * m.sx, m12 = s * m.sx;
                float m21 = -s * m.sy - m.shear, m22 = c * m.sy;
                float dx = ax - m11 * ax - m21 * ay + m.tx;
                float dy = ay - m12 * ax - m22 * ay + m.ty;
                using (Matrix mat = new Matrix(m11, m12, m21, m22, dx, dy))
                {
                    g.MultiplyTransform(mat);
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(bmp, new Rectangle(0, 0, 240, 240), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                    }
                }
            }
            finally { g.Restore(stImg); }

            // 2) 粒子层：不随角色变形，画在贴纸画布坐标上
            GraphicsState stFx = g.Save();
            try
            {
                g.ScaleTransform(S, S);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                DrawZodiacEffects(g, idx & 3, p);
            }
            finally { g.Restore(stFx); }
            return true;
        }

        // 旧版矢量字牌：仅在资源缺失时兜底
        static void DrawZodiac(Graphics g, int idx)
        {
            int a = (idx / 4) % 12, act = idx % 4;
            Color bg = ZodiacBg[a], deep = ZodiacDeep[a];
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(30, 40, 25, 10))) g.FillEllipse(sh, 6, 8, 54, 54);
            Rectangle rr = new Rectangle(4, 3, 56, 56);
            using (LinearGradientBrush lb = new LinearGradientBrush(rr, MixCol(Color.White, bg, 0.25f), bg, 60f))
                g.FillEllipse(lb, rr);
            using (Pen gold = new Pen(Color.FromArgb(212, 168, 82), 2.6f)) g.DrawEllipse(gold, rr);
            using (Pen inner = new Pen(Color.FromArgb(255, 246, 224), 1.1f)) g.DrawEllipse(inner, 8, 7, 48, 48);
            using (Font f = new Font("Microsoft YaHei", 27f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(deep))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                g.DrawString(ZodiacGlyph[a], f, tb, new RectangleF(0, -2, 64, 58), sf);
            }
            // 动作角标与道具
            if (act == 0) // 拜年：红围巾 + 福
            {
                using (SolidBrush red = new SolidBrush(Color.FromArgb(214, 58, 46))) g.FillPie(red, 8, 42, 48, 20, 15, 150);
                using (Font f2 = new Font("Microsoft YaHei", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush wb = new SolidBrush(Color.FromArgb(255, 240, 190)))
                    g.DrawString("福", f2, wb, 44, 42);
            }
            else if (act == 1) // 比心
            {
                DrawHeart(g, 42, 40, 16, Color.FromArgb(232, 64, 86));
            }
            else if (act == 2) // 加油：小拳头 / 火苗
            {
                using (SolidBrush flame = new SolidBrush(Color.FromArgb(246, 138, 40)))
                {
                    PointF[] pts = { new PointF(50, 58), new PointF(42, 48), new PointF(48, 44), new PointF(46, 36), new PointF(58, 46), new PointF(55, 60) };
                    g.FillPolygon(flame, pts);
                }
                using (SolidBrush fh = new SolidBrush(Color.FromArgb(255, 232, 120)))
                    g.FillEllipse(fh, 49, 51, 6, 8);
            }
            else // 晚安：月牙与星
            {
                using (SolidBrush moon = new SolidBrush(Color.FromArgb(250, 220, 118)))
                {
                    g.FillEllipse(moon, 42, 39, 17, 17);
                    using (SolidBrush cut = new SolidBrush(bg)) g.FillEllipse(cut, 47, 37, 14, 14);
                }
                using (SolidBrush star = new SolidBrush(Color.FromArgb(255, 250, 220)))
                    g.FillEllipse(star, 54, 32, 4, 4);
            }
            // 底部动作小字
            using (Font fa = new Font("Microsoft YaHei", 13f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush ab = new SolidBrush(Color.FromArgb(120, 74, 40)))
            using (StringFormat sf2 = new StringFormat())
            {
                sf2.Alignment = StringAlignment.Center;
                g.DrawString(ZodiacAct[act], fa, ab, new RectangleF(0, 46, 64, 16), sf2);
            }
        }

        static Color MixCol(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        static void DrawHeart(Graphics g, float x, float y, float s, Color c)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddBezier(x + s * 0.5f, y + s * 0.92f, x - s * 0.25f, y + s * 0.52f, x + s * 0.02f, y + s * 0.05f, x + s * 0.5f, y + s * 0.34f);
                p.AddBezier(x + s * 0.5f, y + s * 0.34f, x + s * 0.98f, y + s * 0.05f, x + s * 1.25f, y + s * 0.52f, x + s * 0.5f, y + s * 0.92f);
                using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(170, 30, 34), 1.4f)) g.DrawPath(pen, p);
            }
        }

        // 雪梅迎春 · 双旦呈祥：8 枚（圣诞树 / 雪人 / 礼物 / 梅花 / 灯笼 / 铃铛 / 驯鹿 / 红包）
        static void DrawFestive(Graphics g, int idx)
        {
            int i = ((idx % 8) + 8) % 8;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(28, 30, 50, 70))) g.FillEllipse(sh, 7, 9, 50, 50);
            if (i == 0) // 圣诞树
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(46, 134, 82)))
                {
                    g.FillPolygon(b, new PointF[] { new PointF(32, 5), new PointF(16, 28), new PointF(48, 28) });
                    g.FillPolygon(b, new PointF[] { new PointF(32, 19), new PointF(12, 46), new PointF(52, 46) });
                }
                using (SolidBrush tr = new SolidBrush(Color.FromArgb(122, 78, 40))) g.FillRectangle(tr, 28, 46, 8, 10);
                using (SolidBrush st = new SolidBrush(Color.FromArgb(255, 214, 92)))
                {
                    g.FillEllipse(st, 11, 42, 8, 8); g.FillEllipse(st, 44, 34, 7, 7); g.FillEllipse(st, 26, 32, 7, 7);
                }
                DrawStar(g, 32, 8, 7, Color.FromArgb(250, 204, 64));
            }
            else if (i == 1) // 雪人
            {
                using (SolidBrush w = new SolidBrush(Color.FromArgb(248, 251, 255))) { g.FillEllipse(w, 15, 32, 34, 26); g.FillEllipse(w, 20, 14, 24, 24); }
                using (Pen p = new Pen(Color.FromArgb(170, 196, 214), 1.6f)) { g.DrawEllipse(p, 15, 32, 34, 26); g.DrawEllipse(p, 20, 14, 24, 24); }
                using (SolidBrush k = new SolidBrush(Color.FromArgb(48, 52, 60))) { g.FillEllipse(k, 26, 23, 3.5f, 3.5f); g.FillEllipse(k, 34, 23, 3.5f, 3.5f); }
                using (SolidBrush n = new SolidBrush(Color.FromArgb(242, 132, 48))) g.FillPolygon(n, new PointF[] { new PointF(30, 27), new PointF(40, 30), new PointF(30, 31) });
                using (SolidBrush r = new SolidBrush(Color.FromArgb(212, 58, 52))) g.FillRectangle(r, 21, 11, 22, 5);
                using (SolidBrush btn = new SolidBrush(Color.FromArgb(64, 70, 80))) { g.FillEllipse(btn, 30, 39, 5, 5); g.FillEllipse(btn, 30, 48, 5, 5); }
            }
            else if (i == 2) // 礼物
            {
                using (SolidBrush box = new SolidBrush(Color.FromArgb(214, 62, 56))) g.FillRectangle(box, 12, 24, 40, 34);
                using (SolidBrush lid = new SolidBrush(Color.FromArgb(230, 82, 70))) g.FillRectangle(lid, 9, 18, 46, 10);
                using (SolidBrush rib = new SolidBrush(Color.FromArgb(248, 208, 92))) { g.FillRectangle(rib, 28, 18, 8, 40); }
                using (Pen bow = new Pen(Color.FromArgb(248, 208, 92), 3.2f))
                {
                    g.DrawBezier(bow, 32, 18, 18, 4, 20, 18, 32, 18);
                    g.DrawBezier(bow, 32, 18, 46, 4, 44, 18, 32, 18);
                }
            }
            else if (i == 3) // 梅花
            {
                using (Pen br = new Pen(Color.FromArgb(112, 74, 46), 3f)) g.DrawBezier(br, 8, 58, 30, 46, 34, 30, 48, 10);
                Color[] pet = { Color.FromArgb(236, 92, 118), Color.FromArgb(250, 150, 172) };
                int[][] cs = { new int[] { 30, 24 }, new int[] { 45, 30 }, new int[] { 38, 45 }, new int[] { 18, 38 }, new int[] { 52, 46 } };
                for (int k = 0; k < cs.Length; k++)
                {
                    int cx = cs[k][0], cy = cs[k][1];
                    for (int p = 0; p < 5; p++)
                    {
                        double ang = Math.PI * 2 * p / 5 - Math.PI / 2;
                        using (SolidBrush b = new SolidBrush(pet[k % 2]))
                            g.FillEllipse(b, cx + (float)Math.Cos(ang) * 5 - 4.5f, cy + (float)Math.Sin(ang) * 5 - 4.5f, 9, 9);
                    }
                    using (SolidBrush y = new SolidBrush(Color.FromArgb(252, 214, 84))) g.FillEllipse(y, cx - 2.2f, cy - 2.2f, 4.4f, 4.4f);
                }
            }
            else if (i == 4) // 灯笼
            {
                using (Pen line = new Pen(Color.FromArgb(170, 110, 40), 1.8f)) g.DrawLine(line, 32, 4, 32, 12);
                using (SolidBrush cap = new SolidBrush(Color.FromArgb(206, 156, 62))) { g.FillRectangle(cap, 22, 11, 20, 5); g.FillRectangle(cap, 24, 50, 16, 5); }
                using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(14, 15, 36, 36), Color.FromArgb(242, 86, 62), Color.FromArgb(182, 40, 34), 0f))
                    g.FillEllipse(lb, 14, 15, 36, 36);
                using (Pen rib = new Pen(Color.FromArgb(252, 204, 118), 1.3f)) { g.DrawEllipse(rib, 22, 16, 20, 34); g.DrawLine(rib, 32, 16, 32, 50); }
                using (Pen tas = new Pen(Color.FromArgb(230, 170, 70), 2.2f)) { g.DrawLine(tas, 28, 55, 26, 61); g.DrawLine(tas, 32, 55, 32, 62); g.DrawLine(tas, 36, 55, 38, 61); }
            }
            else if (i == 5) // 铃铛
            {
                using (SolidBrush gold = new SolidBrush(Color.FromArgb(242, 192, 72))) g.FillPie(gold, 12, 10, 40, 46, 180, 180);
                using (SolidBrush gold2 = new SolidBrush(Color.FromArgb(242, 192, 72))) g.FillRectangle(gold2, 12, 33, 40, 10);
                using (SolidBrush red = new SolidBrush(Color.FromArgb(212, 58, 52))) { g.FillRectangle(red, 26, 5, 12, 6); g.FillEllipse(red, 28, 43, 8, 8); }
                using (Pen rim = new Pen(Color.FromArgb(178, 126, 34), 1.8f)) g.DrawLine(rim, 11, 43, 53, 43);
            }
            else if (i == 6) // 驯鹿
            {
                using (Pen horn = new Pen(Color.FromArgb(138, 92, 52), 2.6f))
                {
                    g.DrawLine(horn, 25, 20, 17, 6); g.DrawLine(horn, 17, 10, 10, 8); g.DrawLine(horn, 21, 14, 24, 5);
                    g.DrawLine(horn, 39, 20, 47, 6); g.DrawLine(horn, 47, 10, 54, 8); g.DrawLine(horn, 43, 14, 40, 5);
                }
                using (SolidBrush brown = new SolidBrush(Color.FromArgb(178, 118, 72))) g.FillEllipse(brown, 15, 18, 34, 36);
                using (SolidBrush dark = new SolidBrush(Color.FromArgb(124, 78, 46))) g.FillEllipse(dark, 22, 39, 20, 14);
                using (SolidBrush eye = new SolidBrush(Color.FromArgb(44, 36, 30))) { g.FillEllipse(eye, 23, 29, 5, 5); g.FillEllipse(eye, 36, 29, 5, 5); }
                using (SolidBrush red = new SolidBrush(Color.FromArgb(226, 48, 44))) g.FillEllipse(red, 28, 39, 8, 7);
                using (SolidBrush ear = new SolidBrush(Color.FromArgb(156, 100, 60))) { g.FillEllipse(ear, 10, 24, 10, 6); g.FillEllipse(ear, 44, 24, 10, 6); }
            }
            else // 红包 / 雪梅福袋
            {
                using (SolidBrush red = new SolidBrush(Color.FromArgb(216, 52, 48))) g.FillRectangle(red, 14, 10, 36, 48);
                using (SolidBrush flap = new SolidBrush(Color.FromArgb(240, 90, 72))) g.FillPie(flap, 14, 4, 36, 24, 0, 180);
                using (Pen gold = new Pen(Color.FromArgb(250, 212, 110), 2f)) g.DrawEllipse(gold, 22, 26, 20, 20);
                using (Font f = new Font("Microsoft YaHei", 17f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(255, 224, 130)))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("吉", f, gb, new RectangleF(22, 24, 20, 22), sf);
            }
            // 雪点装饰
            using (SolidBrush snow = new SolidBrush(Color.FromArgb(235, 250, 255)))
            {
                g.FillEllipse(snow, 7, 12, 4, 4); g.FillEllipse(snow, 53, 16, 3, 3); g.FillEllipse(snow, 10, 52, 3, 3);
            }
        }

        static void DrawStar(Graphics g, float cx, float cy, float r, Color c)
        {
            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double ang = -Math.PI / 2 + i * Math.PI / 5;
                float rr = (i % 2 == 0) ? r : r * 0.45f;
                pts[i] = new PointF(cx + (float)Math.Cos(ang) * rr, cy + (float)Math.Sin(ang) * rr);
            }
            using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, pts);
        }

        // 每套配色：渐变亮部、渐变暗部、描边
        static readonly Color[][] Skins = new Color[][] {
            new Color[] { Color.FromArgb(255,228,118), Color.FromArgb(255,178,45),  Color.FromArgb(205,124,33) },
            new Color[] { Color.FromArgb(255,232,140), Color.FromArgb(255,186,60),  Color.FromArgb(205,124,33) },
            new Color[] { Color.FromArgb(255,228,118), Color.FromArgb(255,178,45),  Color.FromArgb(205,124,33) },
            new Color[] { Color.FromArgb(255,228,118), Color.FromArgb(255,178,45),  Color.FromArgb(205,124,33) },
            new Color[] { Color.FromArgb(255,238,186), Color.FromArgb(255,192,112), Color.FromArgb(214,150,70) },
            new Color[] { Color.FromArgb(255,210,226), Color.FromArgb(255,142,180), Color.FromArgb(196,92,132) },
            new Color[] { Color.FromArgb(255,214,158), Color.FromArgb(240,92,74),   Color.FromArgb(176,58,48) },
            new Color[] { Color.FromArgb(190,234,216), Color.FromArgb(68,160,142),  Color.FromArgb(40,110,96) }
        };

        // 所有可用的人脸表情键；每套按不同起点循环取用，形成不同组合
        static readonly string[] FaceExprs = new string[] {
            "smile",
            "grin",
            "laugh",
            "cry",
            "angry",
            "shy",
            "cool",
            "sweat",
            "think",
            "surprise",
            "wink",
            "kiss",
            "sad",
            "tongue",
            "sleepy",
            "smug",
            "speechless",
            "love",
            "wow",
            "awkward",
            "pout",
            "dizzy",
            "star",
            "kiss2",
            "dazed",
            "naughty",
            "proud",
            "freak",
            "doubt",
            "shh",
            "sly",
            "wronged",
            "happy",
            "blush",
            "greedy",
            "hehe",
            "squint",
            "cat",
            "yeah",
            "tearful",
            "cheer",
            "yes",
            "amazed",
            "pity",
            "smirkface",
            "scared",
            "disappointed",
            "facepalm",
            "smart",
            "frownface",
            "lineface",
            "sick",
            "clap",
            "sleepZ",
            "love2",
            "star2",
            "cry2",
            "grin2",
            "mask",
            "angel",
            "rich",
            "boss",
            "vomit",
            "shock",
            "bored",
            "sweaty",
            "giggle",
            "wink2",
            "hug",
            "pray",
            "cheers",
            "confused",
            "nope",
            "fist",
            "wow2",
            "sparkle",
            "crownface",
            "gift",
            "flower",
            "halfcool",
            "shades2",
            "sly2",
        };

        static readonly int[] ExprOffsets = { 0, 11, 23, 35, 47, 59, 7, 0 };

        static string ExprFor(int pack, int idx)
        {
            return FaceExprs[(idx + ExprOffsets[pack % ExprOffsets.Length]) % FaceExprs.Length];
        }

        static void DrawFace(Graphics g, int pack, int idx)
        {
            FaceDef d = Def(ExprFor(pack, idx));
            Color[] skin = Skins[pack % Skins.Length];

            using (SolidBrush sh = new SolidBrush(Color.FromArgb(28, 60, 30, 0)))
                g.FillEllipse(sh, 7, 9, 52, 52);
            Rectangle head = new Rectangle(5, 4, 54, 54);
            using (LinearGradientBrush b = new LinearGradientBrush(head, skin[0], skin[1], 55f))
                g.FillEllipse(b, head);
            using (Pen p = new Pen(skin[2], 2.2f)) g.DrawEllipse(p, head);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(105, 255, 255, 235)))
                g.FillEllipse(b, 14, 10, 22, 13);
            if (d.Blush)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(105, 255, 102, 120)))
                {
                    g.FillEllipse(b, 13, 37, 12, 7);
                    g.FillEllipse(b, 39, 37, 12, 7);
                }

            DrawEyes(g, d.Eyes);
            DrawBrows(g, d.Brows);
            DrawMouth(g, d.Mouth);
            DrawDecor(g, d.Decor);
            if (pack == 0) DrawProp(g, idx);   // 超级表情：叠加一件大道具
        }

        class FaceDef
        {
            public string Eyes, Brows, Mouth, Decor;
            public bool Blush;
            public FaceDef(string e, string b, string m, string d, bool bl)
            { Eyes = e; Brows = b; Mouth = m; Decor = d; Blush = bl; }
        }

        static readonly Dictionary<string, FaceDef> Defs = BuildDefs();

        static Dictionary<string, FaceDef> BuildDefs()
        {
            Dictionary<string, FaceDef> d = new Dictionary<string, FaceDef>();
            // 基础表情
            d["smile"]      = new FaceDef("normal",   "",      "smile",  "",        false);
            d["grin"]       = new FaceDef("normal",   "",      "open",   "",        false);
            d["laugh"]      = new FaceDef("arc-up",   "",      "open",   "",        true);
            d["cry"]        = new FaceDef("arc-down", "",      "frown",  "tears",   false);
            d["angry"]      = new FaceDef("normal",   "angry", "frown",  "anger",   false);
            d["shy"]        = new FaceDef("arc-up",   "",      "smile",  "",        true);
            d["cool"]       = new FaceDef("shades",   "",      "smirk",  "",        false);
            d["sweat"]      = new FaceDef("normal",   "",      "line",   "sweat",   false);
            d["think"]      = new FaceDef("think",    "raised","line",   "",        false);
            d["surprise"]   = new FaceDef("surprise", "",      "o",      "",        false);
            d["wink"]       = new FaceDef("wink",     "",      "smile",  "",        false);
            d["kiss"]       = new FaceDef("normal",   "",      "kiss",   "",        true);
            d["sad"]        = new FaceDef("arc-down", "sad",   "frown",  "tears",   false);
            d["tongue"]     = new FaceDef("wink",     "",      "tongue", "",        false);
            d["sleepy"]     = new FaceDef("arc-up",   "",      "sleepy", "zzz",     false);
            d["smug"]       = new FaceDef("half",     "",      "smirk",  "",        false);
            d["speechless"] = new FaceDef("line",     "",      "line",   "sweat",   false);
            d["love"]       = new FaceDef("heart",    "",      "kiss",   "hearts",  true);
            d["wow"]        = new FaceDef("surprise", "",      "o",      "stars",   false);
            d["awkward"]    = new FaceDef("normal",   "worry", "line",   "sweat2",  false);
            d["pout"]       = new FaceDef("normal",   "",      "pout",   "",        false);
            d["dizzy"]      = new FaceDef("dizzy",    "",      "wavy",   "stars",   false);
            d["star"]       = new FaceDef("star",     "",      "open",   "stars",   true);
            d["kiss2"]      = new FaceDef("heart",    "",      "kiss",   "hearts",  true);
            // 新增表情
            d["dazed"]        = new FaceDef("line",     "",      "line",   "",        false);
            d["naughty"]      = new FaceDef("wink",     "",      "tongue", "",        true);
            d["proud"]        = new FaceDef("half",     "raised","smirk",  "",        false);
            d["freak"]        = new FaceDef("x",        "",      "wide",   "lightning",false);
            d["doubt"]        = new FaceDef("normal",   "raised","smirk",  "question",false);
            d["shh"]          = new FaceDef("closed",   "",      "line",   "exclaim",false);
            d["sly"]          = new FaceDef("half",     "",      "smirk",  "shade",   false);
            d["wronged"]      = new FaceDef("arc-down", "sad",   "pout",   "tear1",   true);
            d["happy"]        = new FaceDef("arc-up",   "",      "open",   "",        true);
            d["blush"]        = new FaceDef("normal",   "",      "smile",  "",        true);
            d["greedy"]       = new FaceDef("heart",    "",      "tongue", "",        false);
            d["hehe"]         = new FaceDef("squint",   "",      "open",   "",        true);
            d["squint"]       = new FaceDef("squint",   "",      "smile",  "",        false);
            d["cat"]          = new FaceDef("arc-up",   "",      "cat",    "",        false);
            d["yeah"]         = new FaceDef("sparkle",  "",      "open",   "stars",   true);
            d["tearful"]      = new FaceDef("tear",     "",      "open",   "tear1",   true);
            d["cheer"]        = new FaceDef("arc-up",   "",      "open",   "stars",   true);
            d["yes"]          = new FaceDef("wink",     "",      "smile",  "check",   false);
            d["amazed"]       = new FaceDef("surprise", "",      "o",      "question",false);
            d["pity"]         = new FaceDef("tear",     "sad",   "frown",  "tear1",   true);
            d["smirkface"]    = new FaceDef("half",     "",      "smirk",  "sweat",   false);
            d["scared"]       = new FaceDef("surprise", "worry", "wide",   "lightning",false);
            d["disappointed"] = new FaceDef("arc-down", "sad",   "line",   "",        false);
            d["facepalm"]     = new FaceDef("closed",   "",      "line",   "hand",    false);
            d["smart"]        = new FaceDef("normal",   "raised","smirk",  "bulb",    false);
            d["frownface"]    = new FaceDef("normal",   "angry", "frown",  "",        false);
            d["lineface"]     = new FaceDef("line",     "",      "line",   "",        false);
            d["sick"]         = new FaceDef("closed",   "sad",   "wavy",   "bandage", false);
            d["clap"]         = new FaceDef("arc-up",   "",      "open",   "clap",    false);
            d["sleepZ"]       = new FaceDef("closed",   "",      "sleepy", "zzz",     false);
            d["love2"]        = new FaceDef("heart",    "",      "smile",  "hearts",  true);
            d["star2"]        = new FaceDef("sparkle",  "",      "open",   "stars",   true);
            d["cry2"]         = new FaceDef("tear",     "",      "frown",  "tears",   true);
            d["grin2"]        = new FaceDef("squint",   "",      "grit",   "",        false);
            d["mask"]         = new FaceDef("normal",   "",      "none",   "mask",    false);
            d["angel"]        = new FaceDef("closed",   "",      "smile",  "halo",    true);
            d["rich"]         = new FaceDef("star",     "",      "open",   "crown",   false);
            d["boss"]         = new FaceDef("shades",   "",      "smirk",  "crown",   false);
            d["vomit"]        = new FaceDef("x",        "",      "wide",   "flower",  false);
            d["shock"]        = new FaceDef("x",        "",      "o",      "lightning",false);
            d["bored"]        = new FaceDef("line",     "",      "line",   "zzz",     false);
            d["sweaty"]       = new FaceDef("normal",   "worry", "line",   "sweat2",  true);
            d["giggle"]       = new FaceDef("arc-up",   "",      "open",   "hearts",  true);
            d["wink2"]        = new FaceDef("wink",     "",      "open",   "",        true);
            d["hug"]          = new FaceDef("normal",   "",      "smile",  "hearts",  true);
            d["pray"]         = new FaceDef("closed",   "",      "line",   "halo",    false);
            d["cheers"]       = new FaceDef("sparkle",  "",      "open",   "gift",    true);
            d["confused"]     = new FaceDef("normal",   "raised","line",   "question",false);
            d["nope"]         = new FaceDef("half",     "worry", "line",   "cross",   false);
            d["fist"]         = new FaceDef("normal",   "angry", "grit",   "clap",    false);
            d["wow2"]         = new FaceDef("sparkle",  "",      "o",      "stars",   false);
            d["sparkle"]      = new FaceDef("sparkle",  "",      "open",   "stars",   true);
            d["crownface"]    = new FaceDef("star",     "",      "smile",  "crown",   true);
            d["gift"]         = new FaceDef("heart",    "",      "smile",  "gift",    true);
            d["flower"]       = new FaceDef("arc-up",   "",      "smile",  "flower",  true);
            d["halfcool"]     = new FaceDef("half",     "raised","smirk",  "shade",   false);
            d["shades2"]      = new FaceDef("shades",   "",      "grit",   "",        false);
            d["sly2"]         = new FaceDef("squint",   "angry", "smirk",  "shade",   false);
            return d;
        }

        static FaceDef Def(string expr)
        {
            FaceDef d;
            return Defs.TryGetValue(expr, out d) ? d : Defs["smile"];
        }

        static void DrawEyes(Graphics g, string kind)
        {
            int lx = 21, rx = 36, y = 26;
            using (SolidBrush black = new SolidBrush(Color.FromArgb(58, 42, 28)))
            using (SolidBrush white = new SolidBrush(Color.FromArgb(245, 255, 255, 250)))
            using (Pen pen = new Pen(Color.FromArgb(58, 42, 28), 2.4f))
            {
                switch (kind)
                {
                    case "arc-up":
                    case "closed":
                        g.DrawArc(pen, lx - 1, y + 1, 10, 8, 200, 140);
                        g.DrawArc(pen, rx - 1, y + 1, 10, 8, 200, 140);
                        break;
                    case "arc-down":
                        g.DrawArc(pen, lx - 1, y + 3, 10, 7, 20, 140);
                        g.DrawArc(pen, rx - 1, y + 3, 10, 7, 20, 140);
                        break;
                    case "line":
                    case "squint":
                        g.DrawLine(pen, lx - 1, y + 5, lx + 9, y + 5);
                        g.DrawLine(pen, rx - 1, y + 5, rx + 9, y + 5);
                        if (kind == "squint")
                        {
                            g.FillEllipse(black, lx + 2, y + 3, 4, 4);
                            g.FillEllipse(black, rx + 2, y + 3, 4, 4);
                        }
                        break;
                    case "shades":
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(45, 38, 34)))
                        {
                            g.FillRectangle(b, 15, y - 1, 16, 9);
                            g.FillRectangle(b, 34, y - 1, 16, 9);
                            g.FillRectangle(b, 30, y + 1, 5, 3);
                        }
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(100, 255, 255, 255)))
                        {
                            g.FillRectangle(b, 18, y + 1, 5, 2);
                            g.FillRectangle(b, 37, y + 1, 5, 2);
                        }
                        break;
                    case "wink":
                        g.FillEllipse(black, lx, y, 8, 10);
                        g.FillEllipse(white, lx + 2, y + 2, 2.5f, 3);
                        g.DrawArc(pen, rx - 1, y + 2, 10, 8, 200, 140);
                        break;
                    case "half":
                        g.FillEllipse(black, lx, y + 2, 8, 8);
                        g.FillEllipse(black, rx, y + 2, 8, 8);
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 190, 150, 60)))
                        {
                            g.FillRectangle(b, lx - 1, y - 1, 11, 6);
                            g.FillRectangle(b, rx - 1, y - 1, 11, 6);
                        }
                        g.DrawLine(pen, lx - 1, y + 4, lx + 9, y + 4);
                        g.DrawLine(pen, rx - 1, y + 4, rx + 9, y + 4);
                        break;
                    case "surprise":
                        g.FillEllipse(white, lx - 1, y - 2, 11, 14);
                        g.FillEllipse(white, rx - 1, y - 2, 11, 14);
                        g.FillEllipse(black, lx + 2, y + 1, 5, 7);
                        g.FillEllipse(black, rx + 2, y + 1, 5, 7);
                        break;
                    case "heart":
                        Heart(g, lx - 1, y - 1, 11, new SolidBrush(Color.FromArgb(225, 48, 92)));
                        Heart(g, rx - 1, y - 1, 11, new SolidBrush(Color.FromArgb(225, 48, 92)));
                        break;
                    case "star":
                        Star(g, lx + 4, y + 4, 6, Color.FromArgb(255, 190, 35));
                        Star(g, rx + 4, y + 4, 6, Color.FromArgb(255, 190, 35));
                        break;
                    case "dizzy":
                        g.DrawArc(pen, lx, y, 9, 9, 0, 300);
                        g.DrawArc(pen, lx + 3, y + 3, 4, 4, 100, 280);
                        g.DrawArc(pen, rx, y, 9, 9, 0, 300);
                        g.DrawArc(pen, rx + 3, y + 3, 4, 4, 100, 280);
                        break;
                    case "x":
                        g.DrawLine(pen, lx, y, lx + 9, y + 9);
                        g.DrawLine(pen, lx + 9, y, lx, y + 9);
                        g.DrawLine(pen, rx, y, rx + 9, y + 9);
                        g.DrawLine(pen, rx + 9, y, rx, y + 9);
                        break;
                    case "think":
                        g.FillEllipse(black, lx + 1, y - 2, 8, 10);
                        g.FillEllipse(black, rx + 1, y - 2, 8, 10);
                        g.FillEllipse(white, lx + 4, y, 2.5f, 3);
                        g.FillEllipse(white, rx + 4, y, 2.5f, 3);
                        break;
                    case "tear":
                    case "sparkle":
                        g.FillEllipse(white, lx - 1, y - 2, 11, 14);
                        g.FillEllipse(white, rx - 1, y - 2, 11, 14);
                        g.FillEllipse(black, lx + 1, y + 1, 7, 9);
                        g.FillEllipse(black, rx + 1, y + 1, 7, 9);
                        g.FillEllipse(white, lx + 3, y + 2, 3, 3.5f);
                        g.FillEllipse(white, rx + 3, y + 2, 3, 3.5f);
                        if (kind == "sparkle")
                        {
                            g.FillEllipse(white, lx + 6, y + 7, 2, 2);
                            g.FillEllipse(white, rx + 6, y + 7, 2, 2);
                        }
                        break;
                    default:
                        g.FillEllipse(black, lx, y, 8, 10);
                        g.FillEllipse(black, rx, y, 8, 10);
                        g.FillEllipse(white, lx + 2, y + 2, 2.6f, 3);
                        g.FillEllipse(white, rx + 2, y + 2, 2.6f, 3);
                        break;
                }
            }
        }

        static void DrawBrows(Graphics g, string kind)
        {
            if (string.IsNullOrEmpty(kind)) return;
            using (Pen p = new Pen(Color.FromArgb(120, 76, 36), 2f))
            {
                if (kind == "angry")
                {
                    g.DrawLine(p, 19, 20, 29, 23);
                    g.DrawLine(p, 35, 23, 45, 20);
                }
                else if (kind == "sad" || kind == "worry")
                {
                    g.DrawLine(p, 19, 23, 29, 20);
                    g.DrawLine(p, 35, 20, 45, 23);
                }
                else if (kind == "raised")
                {
                    g.DrawLine(p, 19, 19, 29, 17);
                    g.DrawLine(p, 35, 17, 45, 19);
                }
                else
                {
                    g.DrawLine(p, 20, 21, 28, 20);
                    g.DrawLine(p, 36, 20, 44, 21);
                }
            }
        }

        static void DrawMouth(Graphics g, string kind)
        {
            if (kind == "none") return;
            using (Pen p = new Pen(Color.FromArgb(92, 44, 30), 2.4f))
            using (SolidBrush dark = new SolidBrush(Color.FromArgb(105, 36, 30)))
            using (SolidBrush tongue = new SolidBrush(Color.FromArgb(255, 116, 126)))
            using (SolidBrush teeth = new SolidBrush(Color.FromArgb(255, 252, 240)))
            {
                switch (kind)
                {
                    case "open":
                    case "wide":
                        {
                            GraphicsPath mp = new GraphicsPath();
                            mp.AddBezier(22, 38, 27, 54, 38, 54, 43, 38);
                            mp.AddBezier(43, 38, 38, 48, 27, 48, 22, 38);
                            mp.CloseFigure();
                            g.FillPath(dark, mp);
                            g.FillRectangle(teeth, 25, 39, 15, 4);
                            g.FillEllipse(tongue, 28, 45, 8, 4);
                            g.DrawArc(p, 22, 37, 21, 12, 0, 180);
                            mp.Dispose();
                        }
                        break;
                    case "frown":
                        g.DrawArc(p, 24, 40, 16, 9, 200, 140);
                        g.FillEllipse(tongue, 29, 44, 6, 3);
                        break;
                    case "o":
                        g.FillEllipse(dark, 28, 40, 8, 10);
                        g.FillEllipse(tongue, 30, 46, 4, 3);
                        break;
                    case "tongue":
                        g.FillPie(dark, 25, 39, 15, 10, 0, 180);
                        g.FillEllipse(tongue, 28, 45, 9, 7);
                        g.DrawArc(p, 25, 39, 15, 10, 0, 180);
                        break;
                    case "kiss":
                        {
                            GraphicsPath lp = new GraphicsPath();
                            lp.AddBezier(27, 43, 28, 39, 35, 39, 36, 43);
                            lp.AddBezier(36, 43, 35, 48, 28, 48, 27, 43);
                            lp.CloseFigure();
                            g.FillPath(tongue, lp);
                            g.DrawPath(p, lp);
                            lp.Dispose();
                        }
                        break;
                    case "smirk":
                        g.DrawArc(p, 28, 39, 12, 8, 0, 110);
                        break;
                    case "line":
                        g.DrawLine(p, 27, 43, 38, 43);
                        break;
                    case "pout":
                        g.FillEllipse(tongue, 28, 41, 8, 6);
                        g.DrawEllipse(p, 28, 41, 8, 6);
                        break;
                    case "sleepy":
                        g.DrawArc(p, 28, 41, 8, 5, 200, 140);
                        break;
                    case "wavy":
                        g.DrawArc(p, 24, 40, 16, 9, 0, 180);
                        g.DrawArc(p, 27, 40, 10, 9, 180, 180);
                        break;
                    case "grit":
                        g.FillRectangle(teeth, 25, 39, 15, 7);
                        g.DrawRectangle(p, 25, 39, 15, 7);
                        g.DrawLine(p, 30, 39, 30, 46);
                        g.DrawLine(p, 35, 39, 35, 46);
                        break;
                    case "cat":
                        g.DrawArc(p, 25, 39, 8, 8, 0, 180);
                        g.DrawArc(p, 32, 39, 8, 8, 0, 180);
                        break;
                    default:
                        g.DrawArc(p, 24, 37, 16, 10, 20, 140);
                        break;
                }
            }
        }


        static void DrawDecor(Graphics g, string kind)
        {
            if (string.IsNullOrEmpty(kind)) return;
            using (Pen pen = new Pen(Color.FromArgb(70, 120, 190), 1f))
            using (SolidBrush blue = new SolidBrush(Color.FromArgb(140, 106, 205, 255)))
            using (SolidBrush red = new SolidBrush(Color.FromArgb(225, 60, 78)))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(255, 186, 40)))
            using (SolidBrush white = new SolidBrush(Color.FromArgb(245, 250, 252)))
            using (Font f = new Font("Arial", 13f, FontStyle.Bold))
            {
                switch (kind)
                {
                    case "sweat":
                    case "sweat2":
                        {
                            int n = kind == "sweat2" ? 2 : 1;
                            for (int i = 0; i < n; i++)
                            {
                                float ox = i * 6;
                                GraphicsPath hp = new GraphicsPath();
                                hp.AddBezier(51 - ox, 17, 45 - ox, 25, 46 - ox, 31, 51 - ox, 32);
                                hp.AddBezier(51 - ox, 32, 56 - ox, 31, 57 - ox, 25, 51 - ox, 17);
                                hp.CloseFigure();
                                g.FillPath(blue, hp); g.DrawPath(pen, hp); hp.Dispose();
                            }
                        }
                        break;
                    case "tears":
                        g.FillEllipse(blue, 20, 35, 5, 9);
                        g.FillEllipse(blue, 39, 35, 5, 9);
                        break;
                    case "tear1":
                        g.FillEllipse(blue, 39, 35, 5, 10);
                        break;
                    case "zzz":
                        using (Font zf = new Font("Arial", 11f, FontStyle.Bold))
                        using (SolidBrush zb = new SolidBrush(Color.FromArgb(150, 90, 70, 40)))
                        {
                            g.DrawString("z", zf, zb, 47, 3);
                            g.DrawString("z", zf, zb, 52, 12);
                        }
                        break;
                    case "hearts":
                        Heart(g, 46, 5, 10, red);
                        Heart(g, 5, 8, 7, red);
                        break;
                    case "stars":
                        Star(g, 52, 10, 5, Color.FromArgb(255, 190, 35));
                        Star(g, 9, 14, 4, Color.FromArgb(255, 190, 35));
                        break;
                    case "anger":
                    case "lightning":
                        using (Pen ap = new Pen(Color.FromArgb(220, 70, 50), 2.2f))
                        {
                            g.DrawLine(ap, 48, 8, 55, 15); g.DrawLine(ap, 55, 8, 48, 15);
                            g.DrawLine(ap, 6, 12, 12, 18); g.DrawLine(ap, 12, 12, 6, 18);
                        }
                        break;
                    case "question":
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 130, 200)))
                            g.DrawString("?", f, b, 49, 4);
                        break;
                    case "exclaim":
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 90, 60)))
                            g.DrawString("!", f, b, 50, 4);
                        break;
                    case "hand":
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 255, 226, 184)))
                        {
                            g.FillEllipse(b, 17, 18, 31, 20);
                            g.DrawEllipse(Pens.SaddleBrown, 17, 18, 31, 20);
                        }
                        break;
                    case "mask":
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 248, 250, 252)))
                        {
                            g.FillEllipse(b, 15, 38, 34, 18);
                            g.DrawEllipse(Pens.LightGray, 15, 38, 34, 18);
                        }
                        g.DrawLine(Pens.LightGray, 15, 42, 8, 38);
                        g.DrawLine(Pens.LightGray, 49, 42, 56, 38);
                        break;
                    case "bandage":
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 226, 176)))
                        {
                            g.FillRectangle(b, 8, 15, 19, 7);
                            g.DrawRectangle(Pens.Tan, 8, 15, 19, 7);
                        }
                        break;
                    case "shade":
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(45, 60, 30, 20)))
                            g.FillEllipse(b, 5, 4, 54, 27);
                        break;
                    case "bulb":
                        g.FillEllipse(gold, 47, 5, 12, 12);
                        g.FillRectangle(gold, 50, 16, 6, 3);
                        break;
                    case "flower":
                        for (int i = 0; i < 6; i++)
                        {
                            double a = i * Math.PI / 3;
                            g.FillEllipse(red, (float)(49 + Math.Cos(a) * 5) - 3, (float)(12 + Math.Sin(a) * 5) - 3, 6, 6);
                        }
                        g.FillEllipse(gold, 46, 9, 6, 6);
                        break;
                    case "gift":
                        g.FillRectangle(red, 46, 12, 14, 11);
                        g.FillRectangle(gold, 51, 12, 4, 11);
                        g.FillRectangle(gold, 46, 16, 14, 3);
                        break;
                    case "crown":
                    case "halo":
                        if (kind == "halo")
                            using (Pen hp = new Pen(Color.FromArgb(255, 206, 70), 3f))
                                g.DrawEllipse(hp, 18, 0, 28, 7);
                        else
                        {
                            Point[] cr = { new Point(17, 13), new Point(21, 3), new Point(32, 9),
                                           new Point(43, 3), new Point(47, 13) };
                            g.FillPolygon(gold, cr);
                        }
                        break;
                    case "check":
                        using (Pen cp = new Pen(Color.FromArgb(60, 170, 100), 3f))
                        {
                            g.DrawLine(cp, 47, 12, 51, 17);
                            g.DrawLine(cp, 51, 17, 58, 6);
                        }
                        break;
                    case "cross":
                        using (Pen cp = new Pen(Color.FromArgb(220, 70, 60), 3f))
                        {
                            g.DrawLine(cp, 48, 7, 57, 16);
                            g.DrawLine(cp, 57, 7, 48, 16);
                        }
                        break;
                    case "clap":
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(170, 255, 210, 150)))
                        {
                            g.FillEllipse(b, 45, 6, 10, 14);
                            g.FillEllipse(b, 54, 9, 8, 12);
                        }
                        break;
                }
            }
        }

        // 第 8 套：手势与符号，彩色圆牌 + 矢量符号
        // 超级表情：在人脸之上叠加一件大道具（帽子、小旗、伞、蛋糕、玫瑰…）
        static void DrawProp(Graphics g, int idx)
        {
            int k = idx % 20;
            using (SolidBrush yellow = new SolidBrush(Color.FromArgb(255, 206, 62)))
            using (SolidBrush red = new SolidBrush(Color.FromArgb(232, 72, 78)))
            using (SolidBrush blue = new SolidBrush(Color.FromArgb(96, 176, 240)))
            using (SolidBrush green = new SolidBrush(Color.FromArgb(92, 186, 118)))
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush pink = new SolidBrush(Color.FromArgb(248, 146, 176)))
            using (Pen dark = new Pen(Color.FromArgb(110, 76, 44), 1.6f))
            {
                switch (k)
                {
                    case 0: // 生日帽
                        g.FillPolygon(red, new Point[] { new Point(32, 0), new Point(44, 15), new Point(20, 15) });
                        g.FillEllipse(yellow, 29, 0, 6, 6);
                        break;
                    case 1: // Hi 小旗
                        g.DrawLine(dark, 52, 8, 52, 30);
                        g.FillPolygon(blue, new Point[] { new Point(52, 8), new Point(63, 12), new Point(52, 18) });
                        using (Font ff = new Font("Arial", 7f, FontStyle.Bold)) g.DrawString("Hi", ff, Brushes.White, 51, 8);
                        break;
                    case 2: // 雨伞
                        g.FillPie(blue, 8, 6, 46, 30, 180, 180);
                        g.DrawLine(dark, 31, 21, 31, 36);
                        g.DrawArc(dark, 26, 33, 10, 8, 0, 180);
                        break;
                    case 3: // 大泪柱
                        g.FillRectangle(blue, 17, 26, 6, 26);
                        g.FillRectangle(blue, 41, 26, 6, 26);
                        g.FillEllipse(blue, 15, 46, 10, 8);
                        g.FillEllipse(blue, 39, 46, 10, 8);
                        break;
                    case 4: // 蛋糕
                        g.FillRectangle(pink, 20, 40, 26, 15);
                        g.FillRectangle(white, 20, 40, 26, 5);
                        g.FillRectangle(yellow, 31, 31, 4, 9);
                        g.FillEllipse(red, 30, 27, 6, 6);
                        break;
                    case 5: // 玫瑰
                        g.DrawLine(new Pen(green, 2.5f), 48, 54, 48, 34);
                        g.FillEllipse(red, 42, 22, 14, 14);
                        g.FillEllipse(pink, 45, 25, 8, 8);
                        break;
                    case 6: // 大墨镜
                        g.FillRectangle(new SolidBrush(Color.FromArgb(45, 42, 48)), 12, 22, 19, 11);
                        g.FillRectangle(new SolidBrush(Color.FromArgb(45, 42, 48)), 33, 22, 19, 11);
                        g.FillRectangle(new SolidBrush(Color.FromArgb(45, 42, 48)), 30, 25, 5, 3);
                        break;
                    case 7: // 呆毛 / 绿毛
                        g.FillEllipse(green, 24, 0, 16, 14);
                        g.FillEllipse(green, 12, 4, 12, 11);
                        g.FillEllipse(green, 40, 4, 12, 11);
                        break;
                    case 8: // 大爱心
                        Heart(g, 38, 2, 22, red);
                        break;
                    case 9: // 大星星
                        Star(g, 49, 12, 12, Color.FromArgb(255, 196, 40));
                        break;
                    case 10: // 烟花
                        using (Pen fp = new Pen(Color.FromArgb(240, 96, 72), 2f))
                            for (int i = 0; i < 8; i++)
                            {
                                double a = i * Math.PI / 4;
                                g.DrawLine(fp, 50, 13, (float)(50 + Math.Cos(a) * 11), (float)(13 + Math.Sin(a) * 11));
                            }
                        g.FillEllipse(yellow, 47, 10, 6, 6);
                        break;
                    case 11: // 篮球
                        g.FillEllipse(new SolidBrush(Color.FromArgb(238, 142, 58)), 40, 32, 22, 22);
                        g.DrawEllipse(dark, 40, 32, 22, 22);
                        g.DrawLine(dark, 51, 32, 51, 54);
                        g.DrawLine(dark, 40, 43, 62, 43);
                        break;
                    case 12: // 茶壶
                        g.FillEllipse(blue, 40, 36, 20, 16);
                        g.FillRectangle(blue, 58, 38, 6, 4);
                        g.DrawArc(dark, 38, 30, 12, 14, 180, 180);
                        break;
                    case 13: // 中国结 / 灯笼
                        g.FillEllipse(red, 40, 4, 20, 20);
                        g.FillRectangle(yellow, 48, 0, 4, 5);
                        g.FillRectangle(yellow, 48, 24, 4, 6);
                        break;
                    case 14: // 围巾
                        g.FillRectangle(red, 10, 48, 44, 9);
                        g.FillRectangle(red, 44, 52, 9, 12);
                        break;
                    case 15: // 礼物
                        g.FillRectangle(green, 40, 34, 22, 18);
                        g.FillRectangle(yellow, 49, 34, 4, 18);
                        g.FillRectangle(yellow, 40, 41, 22, 4);
                        break;
                    case 16: // 棒棒糖
                        g.DrawLine(dark, 52, 26, 52, 52);
                        g.FillEllipse(pink, 43, 12, 18, 18);
                        g.DrawArc(Pens.White, 46, 15, 12, 12, 0, 300);
                        break;
                    case 17: // 猫耳
                        g.FillPolygon(green, new Point[] { new Point(10, 22), new Point(12, 3), new Point(28, 14) });
                        g.FillPolygon(green, new Point[] { new Point(36, 14), new Point(52, 3), new Point(54, 22) });
                        break;
                    case 18: // 兔耳
                        g.FillEllipse(white, 17, 0, 11, 24);
                        g.FillEllipse(white, 36, 0, 11, 24);
                        g.FillEllipse(pink, 19, 3, 7, 17);
                        g.FillEllipse(pink, 38, 3, 7, 17);
                        break;
                    default: // 花束
                        g.DrawLine(new Pen(green, 2.5f), 51, 54, 51, 30);
                        for (int i = 0; i < 5; i++)
                        {
                            double a = i * Math.PI * 2 / 5;
                            g.FillEllipse(pink, (float)(51 + Math.Cos(a) * 7) - 4, (float)(22 + Math.Sin(a) * 7) - 4, 8, 8);
                        }
                        g.FillEllipse(yellow, 47, 18, 8, 8);
                        break;
                }
            }
        }


        // 经典表情后半 / emoji 表情：彩色圆牌上的 64 个矢量图形（黄脸、手势、物品、食物、动物、天气）
        static void DrawEmoji(Graphics g, int idx)
        {
            int k = idx % 64;
            if (k < 12) { DrawFace(g, 1, k + 20); return; }

            Color[] cols = {
                Color.FromArgb(255,146,84), Color.FromArgb(240,96,128), Color.FromArgb(96,168,240),
                Color.FromArgb(92,196,152), Color.FromArgb(168,132,232), Color.FromArgb(248,190,64) };
            Color c = cols[k % cols.Length];
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(28, 60, 30, 0))) g.FillEllipse(sh, 7, 9, 52, 52);
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(5, 5, 54, 54),
                Color.FromArgb(235, c), Color.FromArgb(255, c), 55f)) g.FillEllipse(b, 5, 5, 54, 54);
            using (Pen p = new Pen(Color.FromArgb(90, 90, 90, 90), 1.8f)) g.DrawEllipse(p, 5, 5, 54, 54);
            using (SolidBrush w = new SolidBrush(Color.White))
            using (Pen wp = new Pen(Color.White, 3.2f))
            using (Font f = new Font("Arial", 17f, FontStyle.Bold))
            {
                switch (k)
                {
                    case 12: Star(g, 32, 32, 16, Color.White); break;
                    case 13: // 花
                        for (int i = 0; i < 6; i++)
                        {
                            double a = i * Math.PI / 3;
                            g.FillEllipse(w, (float)(32 + Math.Cos(a) * 11) - 6, (float)(32 + Math.Sin(a) * 11) - 6, 12, 12);
                        }
                        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 206, 70)), 26, 26, 12, 12);
                        break;
                    case 14: // 礼盒
                        g.FillRectangle(w, 19, 28, 26, 20);
                        g.FillRectangle(new SolidBrush(c), 29, 28, 6, 20);
                        g.FillRectangle(new SolidBrush(c), 19, 35, 26, 5);
                        break;
                    case 15: // 气球
                        g.FillEllipse(w, 21, 13, 22, 27);
                        g.DrawLine(wp, 32, 40, 32, 50);
                        break;
                    case 16: // 蛋糕
                        g.FillRectangle(w, 18, 30, 28, 16);
                        g.FillRectangle(new SolidBrush(c), 30, 20, 4, 10);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 206, 70)), 29, 16, 6, 6);
                        break;
                    case 17: // 太阳
                        g.FillEllipse(w, 24, 24, 16, 16);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4;
                            g.DrawLine(wp, (float)(32 + Math.Cos(a) * 13), (float)(32 + Math.Sin(a) * 13),
                                (float)(32 + Math.Cos(a) * 20), (float)(32 + Math.Sin(a) * 20));
                        }
                        break;
                    case 18: // 月亮
                        g.FillEllipse(w, 18, 16, 28, 28);
                        g.FillEllipse(new SolidBrush(c), 27, 12, 26, 26);
                        break;
                    case 19: // 雪花
                        for (int i = 0; i < 6; i++)
                        {
                            double a = i * Math.PI / 3;
                            g.DrawLine(wp, 32, 32, (float)(32 + Math.Cos(a) * 17), (float)(32 + Math.Sin(a) * 17));
                        }
                        break;
                    case 20: // 火焰
                        {
                            GraphicsPath fp = new GraphicsPath();
                            fp.AddBezier(32, 12, 46, 26, 44, 42, 32, 48);
                            fp.AddBezier(32, 48, 18, 44, 19, 28, 32, 12);
                            fp.CloseFigure();
                            g.FillPath(w, fp); fp.Dispose();
                        }
                        break;
                    case 21: // 闪电
                        g.FillPolygon(w, new Point[] { new Point(35, 12), new Point(22, 34),
                            new Point(31, 34), new Point(27, 50), new Point(44, 26), new Point(34, 26) });
                        break;
                    case 22: // 皇冠
                        g.FillPolygon(w, new Point[] { new Point(16, 44), new Point(18, 20),
                            new Point(27, 30), new Point(32, 16), new Point(38, 30),
                            new Point(47, 20), new Point(48, 44) });
                        break;
                    case 23: // 灯泡
                        g.FillEllipse(w, 21, 16, 22, 22);
                        g.FillRectangle(w, 26, 38, 12, 8);
                        break;
                    case 24: // 苹果
                        g.FillEllipse(w, 20, 20, 24, 24);
                        g.FillEllipse(w, 28, 24, 16, 20);
                        g.DrawLine(new Pen(Color.FromArgb(92, 168, 96), 3f), 32, 20, 36, 12);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(92, 168, 96)), 34, 11, 9, 5);
                        break;
                    case 25: // 草莓
                        Heart(g, 20, 20, 24, w);
                        g.FillPolygon(new SolidBrush(Color.FromArgb(92, 168, 96)),
                            new Point[] { new Point(22, 22), new Point(32, 16), new Point(42, 22), new Point(32, 26) });
                        break;
                    case 26: // 西瓜
                        g.FillPie(w, 14, 20, 36, 32, 0, 180);
                        g.FillPie(new SolidBrush(c), 18, 24, 28, 26, 0, 180);
                        for (int i = 0; i < 4; i++) g.FillEllipse(new SolidBrush(Color.FromArgb(60, 60, 60)), 22 + i * 6, 28 + (i % 2) * 5, 3, 4);
                        break;
                    case 27: // 柠檬
                        g.FillEllipse(w, 18, 24, 28, 16);
                        g.FillPolygon(w, new Point[] { new Point(18, 32), new Point(12, 28), new Point(12, 36) });
                        g.FillPolygon(w, new Point[] { new Point(46, 32), new Point(52, 28), new Point(52, 36) });
                        break;
                    case 28: // 葡萄
                        for (int i = 0; i < 3; i++)
                            for (int j = 0; j < 3; j++)
                                g.FillEllipse(w, 20 + j * 10 + (i % 2) * 5, 18 + i * 9, 10, 10);
                        break;
                    case 29: // 樱桃
                        g.FillEllipse(w, 20, 32, 13, 13);
                        g.FillEllipse(w, 34, 34, 13, 13);
                        g.DrawLine(new Pen(Color.FromArgb(92, 168, 96), 2.5f), 27, 32, 34, 14);
                        g.DrawLine(new Pen(Color.FromArgb(92, 168, 96), 2.5f), 40, 34, 34, 14);
                        break;
                    case 30: // 咖啡
                        g.FillRectangle(w, 20, 28, 22, 18);
                        g.DrawArc(new Pen(Color.White, 3f), 40, 31, 10, 12, 270, 180);
                        using (Pen sp = new Pen(Color.White, 1.6f))
                        { g.DrawLine(sp, 26, 24, 26, 18); g.DrawLine(sp, 32, 24, 32, 16); }
                        break;
                    case 31: // 啤酒
                        g.FillRectangle(w, 22, 24, 20, 24);
                        g.FillEllipse(w, 20, 18, 24, 9);
                        g.FillRectangle(new SolidBrush(c), 26, 30, 4, 14);
                        break;
                    case 32: // 碰杯
                        g.FillPolygon(w, new Point[] { new Point(16, 20), new Point(30, 20), new Point(27, 44), new Point(19, 44) });
                        g.FillPolygon(w, new Point[] { new Point(34, 20), new Point(48, 20), new Point(45, 44), new Point(37, 44) });
                        break;
                    case 33: // 冰淇淋
                        g.FillEllipse(w, 22, 14, 20, 20);
                        g.FillPolygon(w, new Point[] { new Point(23, 30), new Point(41, 30), new Point(32, 50) });
                        break;
                    case 34: // 面包
                        g.FillEllipse(w, 16, 24, 32, 22);
                        using (Pen bp = new Pen(new SolidBrush(c), 2f))
                        { g.DrawLine(bp, 24, 27, 28, 43); g.DrawLine(bp, 34, 26, 38, 42); }
                        break;
                    case 35: // 生日蛋糕
                        g.FillRectangle(w, 18, 32, 28, 16);
                        g.FillRectangle(new SolidBrush(c), 18, 36, 28, 4);
                        g.FillRectangle(new SolidBrush(Color.FromArgb(255, 206, 70)), 30, 22, 4, 10);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 120, 80)), 29, 18, 6, 6);
                        break;
                    case 36: // 便便
                        g.FillEllipse(w, 22, 36, 20, 12);
                        g.FillEllipse(w, 24, 26, 16, 12);
                        g.FillEllipse(w, 27, 17, 10, 11);
                        break;
                    case 37: // 炸弹
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 19, 22, 26, 26);
                        g.DrawLine(new Pen(Color.White, 2.5f), 42, 22, 48, 14);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 186, 50)), 47, 10, 6, 6);
                        break;
                    case 38: // 水滴
                        {
                            GraphicsPath dp = new GraphicsPath();
                            dp.AddBezier(32, 12, 46, 30, 44, 42, 32, 48);
                            dp.AddBezier(32, 48, 18, 44, 18, 30, 32, 12);
                            dp.CloseFigure();
                            g.FillPath(new SolidBrush(Color.FromArgb(96, 186, 240)), dp); dp.Dispose();
                        }
                        break;
                    case 39: // 火
                        g.FillPolygon(new SolidBrush(Color.FromArgb(255, 146, 48)),
                            new Point[] { new Point(32, 10), new Point(44, 30), new Point(40, 48),
                                          new Point(24, 48), new Point(20, 30) });
                        g.FillPolygon(new SolidBrush(Color.FromArgb(255, 226, 96)),
                            new Point[] { new Point(32, 26), new Point(38, 38), new Point(32, 46), new Point(26, 38) });
                        break;
                    case 40: // 睡觉
                        using (Font zf = new Font("Arial", 15f, FontStyle.Bold))
                        { g.DrawString("Z", zf, w, 20, 16); g.DrawString("Z", zf, w, 32, 26); }
                        break;
                    case 41: // 彩虹
                        for (int i = 0; i < 4; i++)
                            g.DrawArc(new Pen(cols[i], 3f), 12 + i * 5, 16 + i * 5, 40 - i * 10, 40 - i * 10, 180, 180);
                        break;
                    case 42: // 眼睛
                        g.FillEllipse(w, 12, 24, 18, 14);
                        g.FillEllipse(w, 34, 24, 18, 14);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 18, 27, 7, 8);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 40, 27, 7, 8);
                        break;
                    case 43: // 嘴唇
                        g.FillEllipse(new SolidBrush(Color.FromArgb(232, 72, 96)), 16, 24, 16, 12);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(232, 72, 96)), 32, 24, 16, 12);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 150, 160)), 24, 30, 16, 8);
                        break;
                    case 44: // 玫瑰
                        g.DrawLine(new Pen(Color.FromArgb(92, 168, 96), 3f), 32, 50, 32, 30);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(232, 72, 96)), 22, 16, 20, 18);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 150, 160)), 27, 20, 10, 10);
                        break;
                    case 45: // 心
                        Heart(g, 17, 20, 30, new SolidBrush(Color.FromArgb(240, 80, 110)));
                        break;
                    case 46: // 破碎心
                        Heart(g, 17, 20, 30, new SolidBrush(Color.FromArgb(240, 80, 110)));
                        g.DrawLine(new Pen(c, 3f), 32, 18, 26, 30);
                        g.DrawLine(new Pen(c, 3f), 26, 30, 34, 34);
                        g.DrawLine(new Pen(c, 3f), 34, 34, 30, 48);
                        break;
                    case 47: // 双心
                        Heart(g, 12, 24, 22, new SolidBrush(Color.FromArgb(248, 120, 150)));
                        Heart(g, 30, 16, 26, new SolidBrush(Color.FromArgb(232, 72, 110)));
                        break;
                    case 48: // 礼花
                        for (int i = 0; i < 10; i++)
                        {
                            double a = i * Math.PI / 5;
                            g.DrawLine(new Pen(cols[i % cols.Length], 2.2f), 32, 32,
                                (float)(32 + Math.Cos(a) * 20), (float)(32 + Math.Sin(a) * 20));
                        }
                        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 206, 70)), 28, 28, 8, 8);
                        break;
                    case 49: // 礼物
                        g.FillRectangle(new SolidBrush(Color.FromArgb(96, 176, 140)), 18, 28, 28, 20);
                        g.FillRectangle(new SolidBrush(Color.FromArgb(255, 206, 70)), 29, 28, 6, 20);
                        g.FillRectangle(new SolidBrush(Color.FromArgb(255, 206, 70)), 18, 35, 28, 5);
                        break;
                    case 50: // 气球
                        g.FillEllipse(new SolidBrush(Color.FromArgb(240, 96, 128)), 21, 12, 22, 28);
                        g.DrawLine(new Pen(Color.White, 1.6f), 32, 40, 32, 52);
                        break;
                    case 51: // 皇冠
                        g.FillPolygon(new SolidBrush(Color.FromArgb(255, 206, 70)),
                            new Point[] { new Point(14, 46), new Point(16, 20), new Point(26, 30),
                                          new Point(32, 14), new Point(38, 30), new Point(48, 20), new Point(50, 46) });
                        break;
                    case 52: // 狗
                        g.FillEllipse(new SolidBrush(Color.FromArgb(238, 186, 120)), 16, 18, 32, 30);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(176, 116, 68)), 12, 16, 12, 20);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(176, 116, 68)), 40, 16, 12, 20);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 24, 28, 5, 6);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 35, 28, 5, 6);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 28, 36, 8, 6);
                        break;
                    case 53: // 猫
                        g.FillEllipse(new SolidBrush(Color.FromArgb(240, 240, 246)), 16, 20, 32, 28);
                        g.FillPolygon(new SolidBrush(Color.FromArgb(240, 240, 246)),
                            new Point[] { new Point(16, 24), new Point(18, 8), new Point(30, 20) });
                        g.FillPolygon(new SolidBrush(Color.FromArgb(240, 240, 246)),
                            new Point[] { new Point(34, 20), new Point(46, 8), new Point(48, 24) });
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 24, 28, 5, 6);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 35, 28, 5, 6);
                        break;
                    case 54: // 猪
                        g.FillEllipse(new SolidBrush(Color.FromArgb(248, 168, 184)), 15, 18, 34, 30);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(232, 120, 148)), 25, 30, 14, 10);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(160, 70, 96)), 29, 33, 2.5f, 4);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(160, 70, 96)), 34, 33, 2.5f, 4);
                        break;
                    case 55: // 兔
                        g.FillEllipse(new SolidBrush(Color.FromArgb(250, 250, 252)), 18, 24, 28, 24);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(250, 250, 252)), 20, 6, 9, 24);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(250, 250, 252)), 35, 6, 9, 24);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(248, 168, 184)), 22, 9, 5, 18);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(248, 168, 184)), 37, 9, 5, 18);
                        break;
                    case 56: // 熊猫
                        g.FillEllipse(new SolidBrush(Color.White), 16, 16, 32, 32);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(48, 46, 50)), 14, 14, 12, 12);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(48, 46, 50)), 38, 14, 12, 12);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(48, 46, 50)), 22, 26, 9, 11);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(48, 46, 50)), 33, 26, 9, 11);
                        break;
                    case 57: // 企鹅
                        g.FillEllipse(new SolidBrush(Color.FromArgb(48, 46, 52)), 18, 12, 28, 40);
                        g.FillEllipse(new SolidBrush(Color.White), 23, 20, 18, 26);
                        g.FillPolygon(new SolidBrush(Color.FromArgb(255, 176, 50)),
                            new Point[] { new Point(28, 30), new Point(36, 30), new Point(32, 36) });
                        break;
                    case 58: // 青蛙
                        g.FillEllipse(new SolidBrush(Color.FromArgb(120, 202, 96)), 14, 20, 36, 30);
                        g.FillEllipse(Brushes.White, 18, 12, 13, 14);
                        g.FillEllipse(Brushes.White, 33, 12, 13, 14);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(48, 46, 50)), 22, 17, 5, 6);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(48, 46, 50)), 37, 17, 5, 6);
                        g.DrawArc(new Pen(Color.FromArgb(48, 46, 50), 2f), 22, 34, 20, 10, 0, 180);
                        break;
                    case 59: // 幽灵
                        g.FillEllipse(new SolidBrush(Color.FromArgb(236, 240, 250)), 18, 14, 28, 30);
                        g.FillRectangle(new SolidBrush(Color.FromArgb(236, 240, 250)), 18, 34, 28, 12);
                        g.FillPolygon(new SolidBrush(c), new Point[] { new Point(18, 46), new Point(24, 40),
                            new Point(30, 46), new Point(36, 40), new Point(42, 46), new Point(46, 40), new Point(46, 50), new Point(18, 50) });
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 25, 26, 5, 6);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 34, 26, 5, 6);
                        break;
                    case 60: // 骷髅
                        g.FillEllipse(new SolidBrush(Color.FromArgb(232, 234, 238)), 18, 14, 28, 30);
                        g.FillRectangle(new SolidBrush(Color.FromArgb(232, 234, 238)), 26, 40, 12, 8);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 23, 25, 8, 9);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(56, 54, 60)), 33, 25, 8, 9);
                        break;
                    case 61: // 蝴蝶
                        g.FillEllipse(new SolidBrush(Color.FromArgb(248, 160, 200)), 12, 16, 18, 16);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(248, 160, 200)), 34, 16, 18, 16);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(168, 132, 232)), 16, 32, 14, 14);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(168, 132, 232)), 34, 32, 14, 14);
                        g.FillRectangle(new SolidBrush(Color.FromArgb(80, 70, 60)), 30, 20, 4, 26);
                        break;
                    case 62: // 点赞手势
                        g.FillRectangle(new SolidBrush(Color.FromArgb(255, 216, 168)), 22, 28, 20, 20);
                        g.FillRectangle(new SolidBrush(Color.FromArgb(255, 216, 168)), 24, 18, 9, 18);
                        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 216, 168)), 27, 14, 10, 10);
                        break;
                    default: // 胜利手势
                        g.FillEllipse(new SolidBrush(Color.FromArgb(255, 216, 168)), 22, 28, 20, 20);
                        g.DrawLine(new Pen(Color.FromArgb(255, 216, 168), 6f), 26, 30, 24, 12);
                        g.DrawLine(new Pen(Color.FromArgb(255, 216, 168), 6f), 36, 30, 42, 12);
                        break;
                }
            }
        }


        static void Heart(Graphics g, float x, float y, float s, Brush b)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddBezier(x + s * .5f, y + s * .25f, x + s * .2f, y - s * .05f, x + s * .0f, y + s * .15f, x + s * .1f, y + s * .4f);
            p.AddBezier(x + s * .1f, y + s * .4f, x + s * .1f, y + s * .55f, x + s * .35f, y + s * .8f, x + s * .5f, y + s);
            p.AddBezier(x + s * .5f, y + s, x + s * .65f, y + s * .8f, x + s * .9f, y + s * .55f, x + s * .9f, y + s * .4f);
            p.AddBezier(x + s * .9f, y + s * .4f, x + s * 1f, y + s * .15f, x + s * .8f, y - s * .05f, x + s * .5f, y + s * .25f);
            p.CloseFigure();
            g.FillPath(b, p);
            p.Dispose();
        }

        static void Star(Graphics g, float cx, float cy, float r, Color c)
        {
            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5;
                float rr = (i % 2 == 0) ? r : r * .45f;
                pts[i] = new PointF((float)(cx + Math.Cos(a) * rr), (float)(cy + Math.Sin(a) * rr));
            }
            using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, pts);
            using (Pen p = new Pen(Color.FromArgb(150, 150, 90, 20), 1f)) g.DrawPolygon(p, pts);
        }

        static int animalMood;   // 动物包第二组用笑眼，形成 12×2 = 24 个不同表情
        static void DrawAnimal(Graphics g, int idx)
        {
            int kind = idx % 12;
            animalMood = (idx / 12) % 2;
            switch (kind)
            {
                case 0: Cat(g); break;
                case 1: Dog(g); break;
                case 2: Bear(g); break;
                case 3: Panda(g); break;
                case 4: Rabbit(g); break;
                case 5: Fox(g); break;
                case 6: Pig(g); break;
                case 7: Frog(g); break;
                case 8: Tiger(g); break;
                case 9: Cow(g); break;
                case 10: Chick(g); break;
                default: Penguin(g); break;
            }
            if (animalMood == 1)   // 第二组加角标，避免和第一组看起来一样
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(225, 60, 100)))
                    Heart(g, 47, 4, 10, hb);
        }

        static void AnimalBase(Graphics g, Color light, Color dark, Color outline)
        {
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(30, 30, 20, 10))) g.FillEllipse(sh, 7, 9, 52, 52);
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(5, 5, 54, 54), light, dark, 55f))
                g.FillEllipse(b, 5, 5, 54, 54);
            using (Pen p = new Pen(outline, 2.1f)) g.DrawEllipse(p, 5, 5, 54, 54);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(95, 255, 255, 245))) g.FillEllipse(b, 13, 10, 20, 11);
        }

        static void Eyes(Graphics g, bool happy, bool big)
        {
            using (SolidBrush black = new SolidBrush(Color.FromArgb(48, 40, 36)))
            using (SolidBrush white = new SolidBrush(Color.White))
            using (Pen p = new Pen(Color.FromArgb(48, 40, 36), 2.2f))
            {
                if (happy || animalMood == 1)
                {
                    g.DrawArc(p, 20, 29, 9, 7, 200, 140);
                    g.DrawArc(p, 35, 29, 9, 7, 200, 140);
                }
                else
                {
                    int s = big ? 11 : 9;
                    g.FillEllipse(black, 21, 28, s, s + 1);
                    g.FillEllipse(black, 36, 28, s, s + 1);
                    g.FillEllipse(white, 23, 30, 3, 3);
                    g.FillEllipse(white, 38, 30, 3, 3);
                }
            }
        }

        static void Muzzle(Graphics g, Color c, int y, int w)
        {
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, 32 - w / 2, y, w, w * 3 / 5);
            using (SolidBrush n = new SolidBrush(Color.FromArgb(70, 44, 38)))
                g.FillEllipse(n, 29, y + 2, 6, 4);
            using (Pen p = new Pen(Color.FromArgb(92, 52, 44), 1.6f))
            {
                g.DrawLine(p, 32, y + 6, 32, y + 9);
                g.DrawArc(p, 26, y + 7, 6, 5, 0, 180);
                g.DrawArc(p, 32, y + 7, 6, 5, 0, 180);
            }
        }

        static void Cat(Graphics g)
        {
            using (SolidBrush ear = new SolidBrush(Color.FromArgb(242, 158, 72)))
            using (Pen p = new Pen(Color.FromArgb(160, 96, 42), 2f))
            {
                Point[] l = { new Point(10, 24), new Point(13, 5), new Point(28, 14) };
                Point[] r = { new Point(36, 14), new Point(51, 5), new Point(54, 24) };
                g.FillPolygon(ear, l); g.DrawPolygon(p, l);
                g.FillPolygon(ear, r); g.DrawPolygon(p, r);
                using (SolidBrush pink = new SolidBrush(Color.FromArgb(255, 172, 168)))
                {
                    g.FillPolygon(pink, new Point[] { new Point(15, 20), new Point(16, 10), new Point(24, 16) });
                    g.FillPolygon(pink, new Point[] { new Point(40, 16), new Point(48, 10), new Point(49, 20) });
                }
            }
            AnimalBase(g, Color.FromArgb(255, 206, 132), Color.FromArgb(244, 150, 62), Color.FromArgb(166, 96, 40));
            Eyes(g, false, false);
            Muzzle(g, Color.FromArgb(255, 242, 214), 37, 22);
            using (Pen p = new Pen(Color.FromArgb(120, 90, 56), 1.2f))
            {
                g.DrawLine(p, 11, 38, 24, 40); g.DrawLine(p, 11, 44, 24, 43);
                g.DrawLine(p, 53, 38, 40, 40); g.DrawLine(p, 53, 44, 40, 43);
            }
        }

        static void Dog(Graphics g)
        {
            using (SolidBrush ear = new SolidBrush(Color.FromArgb(146, 94, 56)))
            using (Pen p = new Pen(Color.FromArgb(102, 62, 36), 2f))
            {
                g.FillEllipse(ear, 2, 17, 15, 26); g.DrawEllipse(p, 2, 17, 15, 26);
                g.FillEllipse(ear, 47, 17, 15, 26); g.DrawEllipse(p, 47, 17, 15, 26);
            }
            AnimalBase(g, Color.FromArgb(232, 188, 132), Color.FromArgb(190, 132, 78), Color.FromArgb(112, 72, 42));
            Eyes(g, false, false);
            Muzzle(g, Color.FromArgb(249, 231, 198), 38, 26);
            using (SolidBrush t = new SolidBrush(Color.FromArgb(248, 124, 132)))
                g.FillEllipse(t, 29, 44, 7, 7);
        }

        static void Bear(Graphics g)
        {
            using (SolidBrush ear = new SolidBrush(Color.FromArgb(166, 112, 70)))
            using (Pen p = new Pen(Color.FromArgb(110, 72, 44), 2f))
            {
                g.FillEllipse(ear, 6, 6, 18, 18); g.DrawEllipse(p, 6, 6, 18, 18);
                g.FillEllipse(ear, 40, 6, 18, 18); g.DrawEllipse(p, 40, 6, 18, 18);
            }
            AnimalBase(g, Color.FromArgb(220, 170, 116), Color.FromArgb(160, 108, 66), Color.FromArgb(104, 68, 42));
            Eyes(g, false, false);
            Muzzle(g, Color.FromArgb(244, 218, 178), 37, 24);
        }

        static void Panda(Graphics g)
        {
            using (SolidBrush ear = new SolidBrush(Color.FromArgb(48, 46, 48)))
            {
                g.FillEllipse(ear, 5, 5, 19, 19);
                g.FillEllipse(ear, 40, 5, 19, 19);
            }
            AnimalBase(g, Color.FromArgb(255, 255, 252), Color.FromArgb(226, 228, 228), Color.FromArgb(92, 92, 96));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(56, 54, 58)))
            {
                g.FillEllipse(b, 17, 25, 12, 14);
                g.FillEllipse(b, 35, 25, 12, 14);
            }
            using (SolidBrush w = new SolidBrush(Color.White))
            {
                g.FillEllipse(w, 20, 29, 3.5f, 4);
                g.FillEllipse(w, 38, 29, 3.5f, 4);
            }
            Muzzle(g, Color.FromArgb(236, 238, 238), 40, 18);
        }

        static void Rabbit(Graphics g)
        {
            using (SolidBrush ear = new SolidBrush(Color.FromArgb(248, 238, 235)))
            using (Pen p = new Pen(Color.FromArgb(170, 146, 146), 2f))
            using (SolidBrush pink = new SolidBrush(Color.FromArgb(255, 180, 188)))
            {
                g.FillEllipse(ear, 15, -1, 14, 28); g.DrawEllipse(p, 15, -1, 14, 28);
                g.FillEllipse(ear, 35, -1, 14, 28); g.DrawEllipse(p, 35, -1, 14, 28);
                g.FillEllipse(pink, 19, 4, 6, 18);
                g.FillEllipse(pink, 39, 4, 6, 18);
            }
            AnimalBase(g, Color.FromArgb(255, 255, 250), Color.FromArgb(232, 226, 224), Color.FromArgb(172, 150, 150));
            Eyes(g, false, false);
            Muzzle(g, Color.FromArgb(255, 240, 234), 38, 18);
            using (SolidBrush te = new SolidBrush(Color.FromArgb(255, 255, 250)))
            using (Pen p = new Pen(Color.FromArgb(160, 130, 130), 1f))
            {
                g.FillRectangle(te, 29, 46, 3, 6); g.DrawRectangle(p, 29, 46, 3, 6);
                g.FillRectangle(te, 33, 46, 3, 6); g.DrawRectangle(p, 33, 46, 3, 6);
            }
        }

        static void Fox(Graphics g)
        {
            using (SolidBrush ear = new SolidBrush(Color.FromArgb(236, 128, 58)))
            using (Pen p = new Pen(Color.FromArgb(148, 82, 36), 2f))
            {
                Point[] l = { new Point(8, 25), new Point(11, 2), new Point(29, 13) };
                Point[] r = { new Point(35, 13), new Point(53, 2), new Point(56, 25) };
                g.FillPolygon(ear, l); g.DrawPolygon(p, l);
                g.FillPolygon(ear, r); g.DrawPolygon(p, r);
            }
            AnimalBase(g, Color.FromArgb(255, 184, 112), Color.FromArgb(228, 110, 44), Color.FromArgb(148, 78, 32));
            using (SolidBrush w = new SolidBrush(Color.FromArgb(255, 246, 224)))
            {
                GraphicsPath mp = new GraphicsPath();
                mp.AddBezier(13, 35, 24, 34, 28, 46, 32, 52);
                mp.AddBezier(32, 52, 36, 46, 40, 34, 51, 35);
                mp.AddBezier(51, 35, 48, 51, 38, 57, 32, 57);
                mp.AddBezier(32, 57, 26, 57, 16, 51, 13, 35);
                g.FillPath(w, mp);
            }
            Eyes(g, false, false);
            using (SolidBrush n = new SolidBrush(Color.FromArgb(66, 42, 36))) g.FillEllipse(n, 29, 45, 6, 4);
        }

        static void Pig(Graphics g)
        {
            using (SolidBrush ear = new SolidBrush(Color.FromArgb(248, 164, 172)))
            using (Pen p = new Pen(Color.FromArgb(190, 108, 122), 2f))
            {
                Point[] l = { new Point(9, 20), new Point(17, 4), new Point(27, 17) };
                Point[] r = { new Point(37, 17), new Point(47, 4), new Point(55, 20) };
                g.FillPolygon(ear, l); g.DrawPolygon(p, l);
                g.FillPolygon(ear, r); g.DrawPolygon(p, r);
            }
            AnimalBase(g, Color.FromArgb(255, 202, 208), Color.FromArgb(246, 152, 164), Color.FromArgb(188, 106, 120));
            Eyes(g, false, false);
            using (SolidBrush s = new SolidBrush(Color.FromArgb(255, 150, 166)))
            using (Pen p = new Pen(Color.FromArgb(184, 96, 112), 1.8f))
            {
                g.FillEllipse(s, 24, 39, 16, 12); g.DrawEllipse(p, 24, 39, 16, 12);
                using (SolidBrush n = new SolidBrush(Color.FromArgb(150, 66, 82)))
                {
                    g.FillEllipse(n, 28, 43, 2.5f, 4);
                    g.FillEllipse(n, 34, 43, 2.5f, 4);
                }
            }
        }

        static void Frog(Graphics g)
        {
            using (SolidBrush eye = new SolidBrush(Color.FromArgb(124, 200, 88)))
            using (Pen p = new Pen(Color.FromArgb(66, 120, 54), 2f))
            {
                g.FillEllipse(eye, 11, 3, 20, 20); g.DrawEllipse(p, 11, 3, 20, 20);
                g.FillEllipse(eye, 33, 3, 20, 20); g.DrawEllipse(p, 33, 3, 20, 20);
            }
            AnimalBase(g, Color.FromArgb(174, 226, 118), Color.FromArgb(104, 178, 72), Color.FromArgb(58, 112, 46));
            using (SolidBrush w = new SolidBrush(Color.White))
            {
                g.FillEllipse(w, 16, 8, 10, 11);
                g.FillEllipse(w, 38, 8, 10, 11);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(46, 44, 40)))
            {
                g.FillEllipse(b, 19, 11, 4, 6);
                g.FillEllipse(b, 41, 11, 4, 6);
            }
            using (Pen p = new Pen(Color.FromArgb(58, 88, 44), 2.4f))
                g.DrawArc(p, 21, 38, 22, 14, 10, 160);
        }

        static void Tiger(Graphics g)
        {
            using (SolidBrush ear = new SolidBrush(Color.FromArgb(236, 154, 54)))
            using (Pen p = new Pen(Color.FromArgb(142, 88, 32), 2f))
            {
                g.FillEllipse(ear, 5, 6, 18, 18); g.DrawEllipse(p, 5, 6, 18, 18);
                g.FillEllipse(ear, 41, 6, 18, 18); g.DrawEllipse(p, 41, 6, 18, 18);
            }
            AnimalBase(g, Color.FromArgb(255, 198, 90), Color.FromArgb(236, 142, 38), Color.FromArgb(148, 88, 30));
            using (Pen p = new Pen(Color.FromArgb(92, 58, 30), 2.4f))
            {
                g.DrawLine(p, 26, 8, 26, 17);
                g.DrawLine(p, 32, 7, 32, 17);
                g.DrawLine(p, 38, 8, 38, 17);
                g.DrawLine(p, 10, 30, 16, 33);
                g.DrawLine(p, 54, 30, 48, 33);
            }
            Eyes(g, false, false);
            Muzzle(g, Color.FromArgb(255, 242, 218), 38, 24);
        }

        static void Cow(Graphics g)
        {
            using (SolidBrush horn = new SolidBrush(Color.FromArgb(245, 230, 190)))
            using (Pen p = new Pen(Color.FromArgb(160, 138, 98), 1.6f))
            {
                g.FillEllipse(horn, 4, 5, 12, 8); g.DrawEllipse(p, 4, 5, 12, 8);
                g.FillEllipse(horn, 48, 5, 12, 8); g.DrawEllipse(p, 48, 5, 12, 8);
            }
            AnimalBase(g, Color.FromArgb(255, 255, 250), Color.FromArgb(226, 224, 218), Color.FromArgb(140, 132, 124));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(58, 54, 52)))
            {
                g.FillEllipse(b, 9, 12, 13, 12);
                g.FillEllipse(b, 41, 18, 10, 9);
            }
            Eyes(g, false, false);
            using (SolidBrush sn = new SolidBrush(Color.FromArgb(246, 176, 180)))
            using (Pen p = new Pen(Color.FromArgb(180, 120, 126), 1.6f))
            {
                g.FillEllipse(sn, 22, 41, 20, 11); g.DrawEllipse(p, 22, 41, 20, 11);
                g.FillEllipse(new SolidBrush(Color.FromArgb(150, 82, 92)), 27, 45, 2.5f, 3);
                g.FillEllipse(new SolidBrush(Color.FromArgb(150, 82, 92)), 35, 45, 2.5f, 3);
            }
        }

        static void Chick(Graphics g)
        {
            using (SolidBrush tuft = new SolidBrush(Color.FromArgb(255, 198, 62)))
            {
                g.FillEllipse(tuft, 26, 0, 6, 12);
                g.FillEllipse(tuft, 32, 1, 5, 10);
            }
            AnimalBase(g, Color.FromArgb(255, 236, 120), Color.FromArgb(255, 186, 42), Color.FromArgb(196, 134, 30));
            Eyes(g, false, false);
            using (SolidBrush beak = new SolidBrush(Color.FromArgb(250, 156, 44)))
            using (Pen p = new Pen(Color.FromArgb(188, 108, 28), 1.6f))
            {
                Point[] b = { new Point(26, 42), new Point(38, 42), new Point(32, 49) };
                g.FillPolygon(beak, b); g.DrawPolygon(p, b);
            }
            using (SolidBrush blush = new SolidBrush(Color.FromArgb(90, 255, 128, 120)))
            {
                g.FillEllipse(blush, 12, 37, 10, 6);
                g.FillEllipse(blush, 42, 37, 10, 6);
            }
        }

        static void Penguin(Graphics g)
        {
            AnimalBase(g, Color.FromArgb(78, 86, 104), Color.FromArgb(38, 44, 58), Color.FromArgb(24, 28, 38));
            using (SolidBrush w = new SolidBrush(Color.FromArgb(244, 246, 250)))
            {
                g.FillEllipse(w, 17, 25, 30, 32);
                g.FillEllipse(w, 20, 28, 24, 22);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(38, 40, 46)))
            {
                g.FillEllipse(b, 23, 28, 7, 8);
                g.FillEllipse(b, 34, 28, 7, 8);
            }
            using (SolidBrush w = new SolidBrush(Color.White))
            {
                g.FillEllipse(w, 24, 30, 2.5f, 2.5f);
                g.FillEllipse(w, 35, 30, 2.5f, 2.5f);
            }
            using (SolidBrush beak = new SolidBrush(Color.FromArgb(248, 158, 44)))
                g.FillPolygon(beak, new Point[] { new Point(28, 38), new Point(38, 38), new Point(33, 44) });
        }
    }

    // 消息正文：文字 + 自绘表情混排，自动换行
    class EmojiLabel : Control
    {
        class Piece
        {
            public string S;
            public bool Emoji;
            public int X;
            public int W;
            public int H;   // 仅表情使用：该枚表情占用的行高（普通表情 = emojiSize，生肖贴纸 = stickerSize）
        }
        class Line
        {
            public List<Piece> Pieces = new List<Piece>();
            public int Width;
            public int Height;
        }

        int emojiSize = 20;
        int stickerSize = 96;   // 十二生肖贴纸在消息里的显示尺寸（Dpi.S(96)，接近 96~120px 规格）
        bool animRegistered;    // 含十二生肖贴纸时登记 12fps 重绘

        public EmojiLabel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public int EmojiSize { get { return emojiSize; } set { emojiSize = Math.Max(12, value); Invalidate(); } }
        public int StickerSize { get { return stickerSize; } set { stickerSize = Math.Max(24, value); Invalidate(); } }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (animRegistered && !EmojiArt.ContainsZodiacSticker(Text))
            {
                animRegistered = false;
                EmojiArt.UnregisterAnimated(this);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && animRegistered)
            {
                animRegistered = false;
                EmojiArt.UnregisterAnimated(this);
            }
            base.Dispose(disposing);
        }

        // 单字符直接用 TextRenderer.MeasureText 会附带左右留白（英文字符实测 16px，
        // 而整句测量只有 135px/22 字符），导致气泡按近两倍宽度提前换行、右侧留白很大。
        // 用尾随哨兵相减得到与 DrawText 一致的真实 advance。
        static int MeasureAdvance(string s, Font font)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            TextFormatFlags fl = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int withSentinel = TextRenderer.MeasureText(s + "|", font, Size.Empty, fl).Width;
            int sentinel = TextRenderer.MeasureText("|", font, Size.Empty, fl).Width;
            return Math.Max(1, withSentinel - sentinel);
        }

        static List<Line> LayoutText(string text, Font font, int maxWidth, int emojiSize, int stickerSize)
        {
            List<Line> lines = new List<Line>();
            Line line = new Line();
            lines.Add(line);
            int x = 0;
            if (maxWidth <= 0) maxWidth = 10000;
            if (text == null) text = "";
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\r') continue;
                if (c == '\n')
                {
                    line = new Line(); lines.Add(line); x = 0; continue;
                }
                string s;
                bool em = false;
                int eh = 0;
                if (IsEmoji(c))
                {
                    s = c.ToString(); em = true;
                    // 十二生肖贴纸用大尺寸显示（96px 档），其余表情仍按正文字号显示
                    eh = EmojiArt.IsZodiacSticker(c) ? stickerSize : emojiSize;
                }
                else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    s = text.Substring(i, 2); i++;
                }
                else s = c.ToString();
                int w = em ? eh : MeasureAdvance(s, font);
                if (x + w > maxWidth && x > 0)
                {
                    // 英文等空格分词的语言：优先回退到最近的空格处换行，避免把单词劈成两半
                    int cut = -1;
                    if (!em && IsWordChar(c))
                    {
                        for (int k = line.Pieces.Count - 1; k >= 0; k--)
                        {
                            string ps = line.Pieces[k].S;
                            if (ps == " ") { cut = k; break; }
                            if (!IsWordChar(ps[0])) break;
                        }
                    }
                    if (cut > 0)
                    {
                        List<Piece> carry = line.Pieces.GetRange(cut + 1, line.Pieces.Count - cut - 1);
                        line.Pieces.RemoveRange(cut, line.Pieces.Count - cut);
                        line.Width = 0;
                        foreach (Piece q in line.Pieces) line.Width = Math.Max(line.Width, q.X + q.W);
                        line = new Line(); lines.Add(line);
                        x = 0;
                        foreach (Piece q in carry)
                        {
                            q.X = x;
                            line.Pieces.Add(q);
                            line.Width = Math.Max(line.Width, x + q.W);
                            x += q.W;
                        }
                    }
                    else
                    {
                        line = new Line(); lines.Add(line); x = 0;
                    }
                    if (c == ' ') continue;   // 换行处的空格不带到下一行行首
                }
                Piece p = new Piece();
                p.S = s; p.Emoji = em; p.X = x; p.W = w; p.H = em ? eh : 0;
                line.Pieces.Add(p);
                line.Width = Math.Max(line.Width, x + w);
                x += w;
            }
            // 每行高度：正文行高与行内最高的一枚表情取大（贴纸 96px 时该行自动加高）
            int baseH = Math.Max(font.Height, emojiSize);
            foreach (Line l in lines)
            {
                int mh = baseH;
                foreach (Piece q in l.Pieces) if (q.H > mh) mh = q.H;
                l.Height = mh + 3;
            }
            return lines;
        }

        static bool IsEmoji(char c) { return EmojiArt.IsToken(c); }

        // 视作“单词内字符”的范围：ASCII 可见字符（英文、数字、常见标点）
        static bool IsWordChar(char c) { return c > ' ' && c <= '~'; }

        public static Size Measure(string text, Font font, int maxWidth, int emojiSize, int stickerSize)
        {
            List<Line> lines = LayoutText(text, font, maxWidth, emojiSize, stickerSize);
            int w = 0, h = 0;
            foreach (Line l in lines) { w = Math.Max(w, l.Width); h += l.Height; }
            return new Size(Math.Max(1, w), Math.Max(1, h));
        }

        public static void Draw(Graphics g, string text, Font font, Color color, Rectangle bounds, int emojiSize, int stickerSize)
        {
            List<Line> lines = LayoutText(text, font, bounds.Width, emojiSize, stickerSize);
            int baseH = Math.Max(font.Height, emojiSize);
            int lineTop = bounds.Y;
            for (int li = 0; li < lines.Count; li++)
            {
                Line line = lines[li];
                int lineH = line.Height;
                // 只有含大尺寸贴纸的行才需要把文字在行内垂直居中，普通行保持原有对齐不变
                int textY = (lineH - 3 > baseH) ? lineTop + Math.Max(0, (lineH - 3 - font.Height) / 2) : lineTop;
                int runX = 0;
                StringBuilder run = new StringBuilder();
                for (int i = 0; i < line.Pieces.Count; i++)
                {
                    Piece p = line.Pieces[i];
                    if (p.Emoji)
                    {
                        if (run.Length > 0)
                        {
                            TextRenderer.DrawText(g, run.ToString(), font, new Point(bounds.X + runX, textY),
                                color, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                            run.Length = 0;
                        }
                        Rectangle er = new Rectangle(bounds.X + p.X, lineTop + (lineH - p.W) / 2, p.W, p.W);
                        EmojiArt.DrawToken(g, p.S, er);
                    }
                    else
                    {
                        if (run.Length == 0) runX = p.X;
                        run.Append(p.S);
                    }
                }
                if (run.Length > 0)
                    TextRenderer.DrawText(g, run.ToString(), font, new Point(bounds.X + runX, textY),
                        color, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                lineTop += lineH;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // 含十二生肖贴纸时登记到 12fps 动效定时器（首次真正绘制时才登记，隐藏/无贴纸的标签不占开销）
            if (!animRegistered && EmojiArt.ContainsZodiacSticker(Text))
            {
                animRegistered = true;
                EmojiArt.RegisterAnimated(this);
            }
            Draw(e.Graphics, Text, Font, ForeColor, ClientRectangle, emojiSize, stickerSize);
        }
    }

    // 输入框：自绘私有区表情码位，避免选了表情后 TextBox 显示空白。
    // 文本里仍保存原始 token（发送 / 历史都不变），只在原生绘制之上把 token 覆盖成表情图。
    class EmojiTextBox : TextBox
    {
        public int GlyphSize = Dpi.S(18);
        const int WM_PAINT = 0x000F;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);   // 先让原生控件画好文字 / 光标 / 选区
            if (m.Msg != WM_PAINT) return;
            try
            {
                string t = Text ?? "";
                if (t.Length == 0) return;
                using (Graphics g = Graphics.FromHwnd(Handle))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Font f = Font;
                    int lineH = Math.Max(f.Height, GlyphSize) + 2;
                    int x0 = ClientRectangle.X + 2;
                    int y0 = ClientRectangle.Y + 1;
                    int x = x0, y = y0;
                    Color fg = ForeColor;
                    for (int i = 0; i < t.Length; i++)
                    {
                        char c = t[i];
                        if (c == '\n' || c == '\r')
                        {
                            x = x0; y += lineH; continue;
                        }
                        if (EmojiArt.IsToken(c))
                        {
                            int gy = y + (lineH - GlyphSize) / 2;
                            // 用背景色盖掉原生绘制的空白 / 豆腐块字形
                            using (SolidBrush bg = new SolidBrush(BackColor))
                                g.FillRectangle(bg, x, gy, GlyphSize, GlyphSize);
                            EmojiArt.DrawTokenStatic(g, c.ToString(), new Rectangle(x, gy, GlyphSize, GlyphSize));
                            x += GlyphSize;
                        }
                        else
                            x += TextRenderer.MeasureText(c.ToString(), f, Size.Empty,
                                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                    }
                }
            }
            catch { }
        }
    }

    class EmojiTile : Control
    {
        bool hot;
        public string Token;
        public EmojiTile(string token)
        {
            Token = token;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e)
        {
            hot = true;
            if (EmojiArt.IsZodiacToken(Token))
            {
                EmojiArt.RegisterAnimated(this);
            }
            Invalidate();
            base.OnMouseEnter(e);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            hot = false;
            EmojiArt.UnregisterAnimated(this);
            Invalidate();
            base.OnMouseLeave(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) EmojiArt.UnregisterAnimated(this);
            base.Dispose(disposing);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (hot)
            {
                using (GraphicsPath p = BubblePanel.RoundRect(new Rectangle(1, 1, Width - 3, Height - 3), Dpi.S(6)))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(236, 239, 244)))
                    g.FillPath(b, p);
            }
            int pad = Dpi.S(6);
            Rectangle tr = new Rectangle(pad, pad, Width - pad * 2, Height - pad * 2);
            // 悬停时播放 12fps 动效，其余格子画静帧第 0 帧，避免 48 枚同时乱动
            if (hot) EmojiArt.DrawToken(g, Token, tr);
            else EmojiArt.DrawTokenStatic(g, Token, tr);
        }
    }

    static class CsSound
    {
        static SoundPlayer player;
        static MemoryStream playing;
        public static readonly string[] Keys = { "chime", "drop", "pop" };

        public static string Name(string key)
        {
            switch (key)
            {
                case "drop": return I18n.T("sndDrop");
                case "pop": return I18n.T("sndPop");
                default: return I18n.T("sndChime");
            }
        }

        public static void Play(string key)
        {
            if (!AppData.CsSound) return;
            Preview(key);
        }

        public static void Preview(string key)
        {
            try
            {
                MemoryStream ms = BuildWav(key);
                if (player != null) { try { player.Stop(); } catch { } player.Dispose(); }
                player = new SoundPlayer(ms);
                player.Load();
                player.Play();
                if (playing != null) playing.Dispose();
                playing = ms;
            }
            catch { }
        }

        // 内存 WAV，不依赖安装目录写权限；程序目录不可写时也能试听和提醒
        static MemoryStream BuildWav(string key)
        {
            if (Array.IndexOf(Keys, key) < 0) key = "chime";
            List<short> data = new List<short>();
            if (key == "drop")
            {
                Note(data, 660, 0.10, 0.28); Silence(data, 0.025); Note(data, 880, 0.17, 0.30);
            }
            else if (key == "pop")
            {
                Note(data, 1046, 0.08, 0.25); Silence(data, 0.02); Note(data, 1318, 0.08, 0.22); Silence(data, 0.02); Note(data, 1568, 0.08, 0.18);
            }
            else
            {
                Note(data, 880, 0.12, 0.28); Silence(data, 0.035); Note(data, 1175, 0.20, 0.26);
            }
            return WavStream(data);
        }

        static void Note(List<short> data, double freq, double seconds, double volume)
        {
            int rate = 22050, n = (int)(rate * seconds);
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / rate;
                double env = Math.Exp(-4.2 * t / Math.Max(0.04, seconds));
                data.Add((short)(Math.Sin(2 * Math.PI * freq * t) * 32767 * volume * env));
            }
        }

        static void Silence(List<short> data, double seconds)
        {
            int n = (int)(22050 * seconds);
            for (int i = 0; i < n; i++) data.Add(0);
        }

        static MemoryStream WavStream(List<short> data)
        {
            int rate = 22050, bytes = data.Count * 2;
            MemoryStream ms = new MemoryStream(44 + bytes);
            byte[] h = new byte[44];
            PutAscii(h, 0, "RIFF"); PutInt(h, 4, 36 + bytes); PutAscii(h, 8, "WAVE");
            PutAscii(h, 12, "fmt "); PutInt(h, 16, 16); PutShort(h, 20, 1); PutShort(h, 22, 1);
            PutInt(h, 24, rate); PutInt(h, 28, rate * 2); PutShort(h, 32, 2); PutShort(h, 34, 16);
            PutAscii(h, 36, "data"); PutInt(h, 40, bytes);
            ms.Write(h, 0, h.Length);
            for (int i = 0; i < data.Count; i++)
            {
                short s = data[i];
                ms.WriteByte((byte)(s & 0xff));
                ms.WriteByte((byte)((s >> 8) & 0xff));
            }
            ms.Position = 0;
            return ms;
        }

        static void PutAscii(byte[] b, int at, string s)
        {
            for (int i = 0; i < s.Length; i++) b[at + i] = (byte)s[i];
        }

        static void PutShort(byte[] b, int at, int v)
        {
            b[at] = (byte)(v & 0xff); b[at + 1] = (byte)((v >> 8) & 0xff);
        }

        static void PutInt(byte[] b, int at, int v)
        {
            b[at] = (byte)(v & 0xff); b[at + 1] = (byte)((v >> 8) & 0xff);
            b[at + 2] = (byte)((v >> 16) & 0xff); b[at + 3] = (byte)((v >> 24) & 0xff);
        }
    }

    // ===================== 内置头像：现代扁平风格，GDI 矢量自绘 =====================
    // 参考飞秋「常用头像」下拉的选型方式，但造型全部重画：渐变圆底 + 简洁人物剪影 +
    // 差异化配色/配饰/表情，避免老式卡通贴图，小尺寸也清晰，且不依赖外部图片资源。
    static class AvatarArt
    {
        public struct Spec
        {
            public string Key, Name;
            public Color C1, C2;
            public int Decor, Face;
            public Spec(string key, string name, int r1, int g1, int b1, int r2, int g2, int b2, int decor, int face)
            {
                Key = key; Name = name;
                C1 = Color.FromArgb(r1, g1, b1); C2 = Color.FromArgb(r2, g2, b2);
                Decor = decor; Face = face;
            }
        }

        public static readonly Spec[] Items = new Spec[] {
            new Spec("bi01", "晴空",   79, 140, 255, 126, 183, 255, 0, 0),
            new Spec("bi02", "蜜桃",  255, 132, 120, 255, 192, 150, 4, 2),
            new Spec("bi03", "薄荷",   46, 204, 176, 128, 230, 205, 1, 0),
            new Spec("bi04", "暮紫",  140, 110, 255, 190, 152, 255, 2, 1),
            new Spec("bi05", "柠檬",  255, 190,  70, 255, 226, 130, 3, 2),
            new Spec("bi06", "海盐",   66, 166, 220, 130, 205, 235, 5, 0),
            new Spec("bi07", "珊瑚",  255, 108, 140, 255, 166, 182, 4, 0),
            new Spec("bi08", "森林",   76, 180, 130, 150, 215, 165, 1, 1),
            new Spec("bi09", "星夜",   60,  84, 160, 112, 134, 212, 2, 0),
            new Spec("bi10", "暖沙",  226, 168, 118, 245, 212, 166, 3, 1),
            new Spec("bi11", "冰川",  108, 198, 226, 180, 230, 245, 5, 2),
            new Spec("bi12", "樱粉",  240, 138, 200, 255, 192, 226, 0, 2),
        };

        public static int IndexOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            for (int i = 0; i < Items.Length; i++) if (Items[i].Key == key) return i;
            return -1;
        }
        public static bool IsBuiltin(string key) { return IndexOf(key) >= 0; }

        public static Bitmap Get(int index, int size)
        {
            Bitmap bmp = new Bitmap(Math.Max(8, size), Math.Max(8, size), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                Draw(g, index, bmp.Width);
            }
            return bmp;
        }

        // 以 100x100 为设计基准等比缩放；Save/Restore 保证不污染调用方 Graphics 状态
        public static void Draw(Graphics g, int index, int size)
        {
            if (index < 0 || index >= Items.Length) return;
            Spec s = Items[index];
            GraphicsState st = g.Save();
            try
            {
                g.ScaleTransform(size / 100f, size / 100f);
                GraphicsPath circle = new GraphicsPath();
                circle.AddEllipse(0, 0, 100, 100);
                g.SetClip(circle);

                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new Rectangle(0, 0, 100, 100), s.C1, s.C2, LinearGradientMode.ForwardDiagonal))
                    g.FillEllipse(bg, 0, 0, 100, 100);
                using (SolidBrush w1 = new SolidBrush(Color.FromArgb(38, Color.White))) g.FillEllipse(w1, 62, -18, 62, 62);
                using (SolidBrush w2 = new SolidBrush(Color.FromArgb(24, Color.White))) g.FillEllipse(w2, -16, 66, 50, 50);

                Color dark = Color.FromArgb(48, 60, 88);
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(232, Color.White))) g.FillEllipse(sh, 14, 68, 72, 52);
                using (SolidBrush hd = new SolidBrush(Color.White)) g.FillEllipse(hd, 30, 20, 40, 42);

                using (Pen dp = new Pen(dark, 2.2f))
                using (SolidBrush db = new SolidBrush(dark))
                {
                    // 配饰：0 无 / 1 眼镜 / 2 耳机 / 3 帽子 / 4 呆毛发夹 / 5 围巾
                    switch (s.Decor)
                    {
                        case 1:
                            g.DrawEllipse(dp, 36, 38, 13, 11);
                            g.DrawEllipse(dp, 51, 38, 13, 11);
                            g.DrawLine(dp, 49, 43, 51, 43);
                            break;
                        case 2:
                            g.DrawArc(new Pen(dark, 4f), 27, 12, 46, 48, 180, 180);
                            using (SolidBrush e = new SolidBrush(dark))
                            {
                                g.FillRectangle(e, 24, 38, 8, 16);
                                g.FillRectangle(e, 68, 38, 8, 16);
                            }
                            break;
                        case 3:
                            using (SolidBrush cap = new SolidBrush(Color.FromArgb(235, Color.White)))
                            {
                                g.FillEllipse(cap, 27, 8, 46, 30);
                                g.FillRectangle(cap, 22, 30, 56, 6);
                            }
                            break;
                        case 4:
                            g.DrawArc(new Pen(dark, 2.6f), 42, 8, 18, 20, 200, 150);
                            using (SolidBrush clip = new SolidBrush(s.C1)) g.FillEllipse(clip, 62, 26, 8, 8);
                            break;
                        case 5:
                            using (SolidBrush scarf = new SolidBrush(Color.FromArgb(225, s.C1)))
                            {
                                g.FillRectangle(scarf, 26, 68, 48, 10);
                                g.FillRectangle(scarf, 46, 76, 10, 18);
                            }
                            break;
                    }

                    // 五官
                    g.FillEllipse(db, 41, 44, 3.6f, 3.6f);
                    g.FillEllipse(db, 55, 44, 3.6f, 3.6f);
                    if (s.Face == 0) g.DrawArc(dp, 44, 48, 12, 10, 20, 140);
                    else if (s.Face == 1) g.DrawLine(dp, 46, 55, 54, 55);
                    else g.DrawArc(new Pen(dark, 2.8f), 42, 47, 16, 13, 20, 140);
                }
            }
            finally { g.Restore(st); }
        }
    }

    // ===================== 内置头像 · 三十六计人物 =====================
    // 母图为 6x6 圆形水墨肖像墙（Qwen 设计），tools/make_avatar36.py 用霍夫圆定位、按圆内缩
    // 80% 裁切并烘焙圆形 alpha，排成一张 960x960 精灵图，再压成 128 色 PNG 由 build.bat
    // 以 av36_sheet.png 内嵌。这样不含圆环描边、红色序号角标与底部水印，离线对端也能收到。
    static class SgjArt
    {
        public const int Tiles = 6;
        static Bitmap sheet;
        static int tile;

        public static readonly string[] Names = new string[] {
            "瞒天过海", "围魏救赵", "借刀杀人", "以逸待劳", "趁火打劫", "声东击西",
            "无中生有", "暗度陈仓", "隔岸观火", "笑里藏刀", "李代桃僵", "顺手牵羊",
            "打草惊蛇", "借尸还魂", "调虎离山", "欲擒故纵", "抛砖引玉", "擒贼擒王",
            "釜底抽薪", "混水摸鱼", "金蝉脱壳", "关门捉贼", "远交近攻", "假道伐虢",
            "偷梁换柱", "指桑骂槐", "假痴不癫", "上屋抽梯", "树上开花", "反客为主",
            "美人计", "空城计", "反间计", "苦肉计", "连环计", "走为上计"
        };

        // 英文界面用的短名（瓦片宽度有限，控制在 15 字符内）
        public static readonly string[] NamesEn = new string[] {
            "Cross the Sea", "Besiege Wei", "Borrowed Knife", "Wait at Ease", "Loot the Fire", "Feint East",
            "Out of Nothing", "Secret Chencang", "Watch the Fire", "Smiling Knife", "Plum for Peach", "Lead the Goat",
            "Startle Snake", "Borrowed Soul", "Lure the Tiger", "Let Go to Catch", "Brick for Jade", "Capture the King",
            "Pull the Fuel", "Muddy Waters", "Golden Cicada", "Shut the Door", "Befriend Afar", "Borrow a Road",
            "Swap the Beams", "Curse Locust", "Feign Madness", "Pull the Ladder", "Tree Flowers", "Guest to Host",
            "Beauty Trap", "Empty Fort", "Double Agents", "Self-Harm Plot", "Chain Plots", "Run Away"
        };

        public static string Label(int index)
        {
            if (AppData.Lang == "en" && index >= 0 && index < NamesEn.Length) return NamesEn[index];
            return Names[index];
        }

        public static string KeyOf(int index) { return "sgj" + (index + 1).ToString("00"); }

        public static int IndexOf(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length != 5 || !key.StartsWith("sgj")) return -1;
            int n;
            if (!int.TryParse(key.Substring(3), out n)) return -1;
            if (n < 1 || n > Names.Length) return -1;
            return n - 1;
        }

        public static bool IsSgj(string key) { return IndexOf(key) >= 0; }

        static Bitmap Sheet()
        {
            if (sheet != null) return sheet;
            try
            {
                using (Stream st = typeof(SgjArt).Assembly.GetManifestResourceStream("av36_sheet.png"))
                {
                    if (st == null) return null;
                    using (Image src = Image.FromStream(st)) sheet = new Bitmap(src);
                }
                if (sheet != null) tile = Math.Max(1, sheet.Width / Tiles);
            }
            catch { sheet = null; }
            return sheet;
        }

        public static Bitmap Get(int index, int size)
        {
            int px = Math.Max(8, size);
            Bitmap bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            Bitmap src = Sheet();
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                if (src == null || tile <= 0 || index < 0 || index >= Names.Length) return bmp;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (GraphicsPath clip = new GraphicsPath())
                {
                    clip.AddEllipse(0, 0, px - 1, px - 1);
                    g.SetClip(clip);
                    g.DrawImage(src, new Rectangle(0, 0, px, px),
                        new Rectangle((index % Tiles) * tile, (index / Tiles) * tile, tile, tile), GraphicsUnit.Pixel);
                }
            }
            return bmp;
        }
    }

    // ===================== 内置头像 · 系统头像（风景 / 自然 / 禅意）=====================
    // 由一组公开壁纸文章图片裁剪压缩而成，独立分组，不并入三十六计；作为内置资源不可被用户删除。
    // 精灵图 skins/sysavatars/sheet.jpg（6 列）由 build.bat 以 sys_sheet.jpg 内嵌。
    static class SysArt
    {
        public const int Tiles = 6;
        static Bitmap sheet;
        static int tile;

        public static readonly string[] Names = new string[] {
            "童话小镇", "富士山下", "绿野", "孤树", "亭台", "红枫",
            "海", "夜浪", "云海", "梅窗", "梅枝", "古镇",
            "竹影", "苍松", "荷", "扁舟", "湖光", "绿叶",
            "玉兔", "向阳花", "雏菊", "山居",
            "云栖01", "云栖02", "云栖03", "云栖04", "云栖05", "云栖06",
            "云栖07", "云栖08", "云栖09", "云栖10", "云栖11", "云栖12",
            "云栖13", "云栖14", "云栖15", "云栖16", "云栖17", "云栖18", "云栖19",
            "云栖20", "云栖21", "云栖22", "云栖23", "云栖24", "云栖25",
            "云栖26", "云栖27", "云栖28", "云栖29", "云栖30", "云栖31",
            "云栖32", "云栖33", "云栖34", "云栖35", "云栖36", "云栖37",
            "云栖38", "云栖39"
        };
        public static readonly string[] NamesEn = new string[] {
            "Fairy Town", "Mt. Fuji", "Green Field", "Lonely Tree", "Pavilion", "Red Maple",
            "Sea", "Night Waves", "Cloud Sea", "Plum Window", "Plum Branch", "Old Town",
            "Bamboo", "Pine", "Lotus", "Boat", "Lake", "Green Leaf",
            "Bunny", "Sunflower", "Daisy", "Mountain Home",
            "Yunqi 01", "Yunqi 02", "Yunqi 03", "Yunqi 04", "Yunqi 05", "Yunqi 06",
            "Yunqi 07", "Yunqi 08", "Yunqi 09", "Yunqi 10", "Yunqi 11", "Yunqi 12",
            "Yunqi 13", "Yunqi 14", "Yunqi 15", "Yunqi 16", "Yunqi 17", "Yunqi 18", "Yunqi 19",
            "Yunqi 20", "Yunqi 21", "Yunqi 22", "Yunqi 23", "Yunqi 24", "Yunqi 25",
            "Yunqi 26", "Yunqi 27", "Yunqi 28", "Yunqi 29", "Yunqi 30", "Yunqi 31",
            "Yunqi 32", "Yunqi 33", "Yunqi 34", "Yunqi 35", "Yunqi 36", "Yunqi 37",
            "Yunqi 38", "Yunqi 39"
        };

        public static string Label(int index)
        {
            if (AppData.Lang == "en" && index >= 0 && index < NamesEn.Length) return NamesEn[index];
            return Names[index];
        }

        public static string KeyOf(int index) { return "sc" + (index + 1).ToString("00"); }

        public static int IndexOf(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length != 4 || !key.StartsWith("sc")) return -1;
            int n;
            if (!int.TryParse(key.Substring(2), out n)) return -1;
            if (n < 1 || n > Names.Length) return -1;
            return n - 1;
        }

        static Bitmap Sheet()
        {
            if (sheet != null) return sheet;
            try
            {
                using (Stream st = typeof(SysArt).Assembly.GetManifestResourceStream("sys_sheet.jpg"))
                {
                    if (st == null) return null;
                    using (Image src = Image.FromStream(st)) sheet = new Bitmap(src);
                }
                if (sheet != null) tile = Math.Max(1, sheet.Width / Tiles);
            }
            catch { sheet = null; }
            return sheet;
        }

        public static Bitmap Get(int index, int size)
        {
            int px = Math.Max(8, size);
            Bitmap bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            Bitmap src = Sheet();
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                if (src == null || tile <= 0 || index < 0 || index >= Names.Length) return bmp;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (GraphicsPath clip = new GraphicsPath())
                {
                    clip.AddEllipse(0, 0, px - 1, px - 1);
                    g.SetClip(clip);
                    g.DrawImage(src, new Rectangle(0, 0, px, px),
                        new Rectangle((index % Tiles) * tile, (index / Tiles) * tile, tile, tile), GraphicsUnit.Pixel);
                }
            }
            return bmp;
        }
    }

    // ===================== 内置头像 · 生肖（扁平圆牌 + 生肖字，B 版矢量，零版权、Win7 可显）=====================
    static class ZodiacArt
    {
        public static readonly string[] Chars = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
        public static readonly string[] NamesEn = { "Rat", "Ox", "Tiger", "Rabbit", "Dragon", "Snake", "Horse", "Goat", "Monkey", "Rooster", "Dog", "Pig" };
        static readonly Color[] Col = {
            Color.FromArgb(126,140,160), Color.FromArgb(169,138,107), Color.FromArgb(201,123,78), Color.FromArgb(201,140,166),
            Color.FromArgb(111,160,138), Color.FromArgb(138,154,114), Color.FromArgb(169,113,79), Color.FromArgb(183,165,131),
            Color.FromArgb(181,130,79), Color.FromArgb(192,106,94), Color.FromArgb(126,147,174), Color.FromArgb(192,138,160)
        };
        public static string Label(int i) { return AppData.Lang == "en" ? NamesEn[i] : Chars[i]; }
        public static string KeyOf(int i) { return "zod" + (i + 1).ToString("00"); }
        public static int IndexOf(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length != 5 || !key.StartsWith("zod")) return -1;
            int n; if (!int.TryParse(key.Substring(3), out n) || n < 1 || n > Chars.Length) return -1;
            return n - 1;
        }
        public static Bitmap Get(int index, int size)
        {
            int px = Math.Max(8, size);
            Bitmap bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                if (index < 0 || index >= Chars.Length) return bmp;
                Rectangle r = new Rectangle(0, 0, px - 1, px - 1);
                using (SolidBrush b = new SolidBrush(Col[index])) g.FillEllipse(b, r);
                using (Pen p = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, px * 0.02f))) g.DrawEllipse(p, r);
                using (Font f = new Font("Microsoft YaHei", px * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush w = new SolidBrush(Color.FromArgb(250, 252, 255)))
                {
                    StringFormat sf = new StringFormat(); sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(Chars[index], f, w, new RectangleF(0, 0, px, px), sf);
                }
            }
            return bmp;
        }
    }

    // ===================== 内置头像 · 星座（深色圆 + 连线星图，B 版矢量）=====================
    static class ConstArt
    {
        public static readonly string[] Names = { "白羊座", "金牛座", "双子座", "巨蟹座", "狮子座", "处女座", "天秤座", "天蝎座", "射手座", "摩羯座", "水瓶座", "双鱼座" };
        public static readonly string[] NamesEn = { "Aries", "Taurus", "Gemini", "Cancer", "Leo", "Virgo", "Libra", "Scorpio", "Sagittarius", "Capricorn", "Aquarius", "Pisces" };
        // 星点（归一化 0..1，成对 x,y）
        static readonly float[][] Stars = {
            new float[]{0.30f,0.62f,0.52f,0.40f,0.70f,0.30f,0.78f,0.48f},                         // 白羊
            new float[]{0.30f,0.60f,0.46f,0.44f,0.60f,0.30f,0.72f,0.40f,0.50f,0.66f},             // 金牛(V+角)
            new float[]{0.36f,0.28f,0.34f,0.52f,0.38f,0.74f,0.62f,0.28f,0.66f,0.52f,0.62f,0.74f}, // 双子(两列)
            new float[]{0.50f,0.30f,0.50f,0.56f,0.34f,0.72f,0.66f,0.72f},                          // 巨蟹(Y)
            new float[]{0.28f,0.34f,0.34f,0.56f,0.50f,0.66f,0.66f,0.56f,0.74f,0.36f,0.56f,0.30f}, // 狮子(镰+三角)
            new float[]{0.30f,0.34f,0.46f,0.48f,0.62f,0.40f,0.50f,0.66f,0.70f,0.72f,0.38f,0.70f}, // 处女
            new float[]{0.30f,0.60f,0.42f,0.38f,0.58f,0.38f,0.70f,0.60f,0.50f,0.70f},             // 天秤
            new float[]{0.28f,0.34f,0.40f,0.46f,0.52f,0.56f,0.64f,0.62f,0.74f,0.54f,0.72f,0.72f}, // 天蝎(弯尾)
            new float[]{0.30f,0.40f,0.44f,0.40f,0.58f,0.44f,0.52f,0.64f,0.36f,0.66f,0.66f,0.30f}, // 射手(茶壶)
            new float[]{0.30f,0.40f,0.46f,0.30f,0.62f,0.44f,0.70f,0.66f,0.50f,0.68f},             // 摩羯
            new float[]{0.26f,0.44f,0.38f,0.60f,0.50f,0.44f,0.62f,0.60f,0.74f,0.44f},             // 水瓶(折线)
            new float[]{0.30f,0.36f,0.42f,0.54f,0.58f,0.54f,0.70f,0.36f,0.50f,0.70f},             // 双鱼
        };
        // 连线（星点索引对，扁平）
        static readonly int[][] Edges = {
            new int[]{0,1,1,2,2,3},
            new int[]{0,1,1,2,2,3,1,4},
            new int[]{0,1,1,2,3,4,4,5,1,4},
            new int[]{0,1,1,2,1,3},
            new int[]{0,1,1,2,2,3,3,4,4,5,5,0},
            new int[]{0,1,1,2,1,3,3,4,3,5},
            new int[]{0,1,1,3,3,2,2,4,1,2},
            new int[]{0,1,1,2,2,3,3,4,4,5},
            new int[]{0,1,1,2,2,3,3,4,4,0,2,5},
            new int[]{0,1,1,2,2,3,3,4,4,0},
            new int[]{0,1,1,2,2,3,3,4},
            new int[]{0,1,1,4,4,2,2,3,3,4},
        };
        public static string Label(int i) { return AppData.Lang == "en" ? NamesEn[i] : Names[i]; }
        public static string KeyOf(int i) { return "con" + (i + 1).ToString("00"); }
        public static int IndexOf(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length != 5 || !key.StartsWith("con")) return -1;
            int n; if (!int.TryParse(key.Substring(3), out n) || n < 1 || n > Names.Length) return -1;
            return n - 1;
        }
        public static Bitmap Get(int index, int size)
        {
            int px = Math.Max(8, size);
            Bitmap bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                if (index < 0 || index >= Names.Length) return bmp;
                Rectangle r = new Rectangle(0, 0, px - 1, px - 1);
                using (LinearGradientBrush lg = new LinearGradientBrush(r, Color.FromArgb(38, 48, 78), Color.FromArgb(20, 26, 46), 90f))
                    g.FillEllipse(lg, r);
                using (Pen p = new Pen(Color.FromArgb(60, 150, 180, 220), Math.Max(1f, px * 0.012f))) g.DrawEllipse(p, r);
                float[] st = Stars[index]; int[] eg = Edges[index];
                int n = st.Length / 2;
                float[] xs = new float[n], ys = new float[n];
                float m = px * 0.16f; // 内缩边距，星图落在圆内
                for (int i = 0; i < n; i++) { xs[i] = m + st[i * 2] * (px - 2 * m); ys[i] = m + st[i * 2 + 1] * (px - 2 * m); }
                using (Pen lp = new Pen(Color.FromArgb(150, 150, 190, 240), Math.Max(1f, px * 0.012f)))
                {
                    lp.StartCap = LineCap.Round; lp.EndCap = LineCap.Round;
                    for (int i = 0; i + 1 < eg.Length; i += 2) g.DrawLine(lp, xs[eg[i]], ys[eg[i]], xs[eg[i + 1]], ys[eg[i + 1]]);
                }
                float sr = Math.Max(1.4f, px * 0.045f);
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(240, 245, 255)))
                    for (int i = 0; i < n; i++) g.FillEllipse(sb, xs[i] - sr, ys[i] - sr, sr * 2, sr * 2);
            }
            return bmp;
        }
    }

    // ===================== 界面通用辅助 =====================
    // ===================== 默认形象 =====================
    // 未设置个人头像时显示矢量绘制的男 / 女卡通形象（含轻微呼吸、眨眼、星光动画），
    // 不显示文字 / 字母。key 为 male / female 时直接指定默认形象，default 时按自身设置或昵称哈希选择。
    static class FigureArt
    {
        public static readonly Dictionary<string, bool> Overrides = new Dictionary<string, bool>();
        public static readonly string[] Outfits = { "spring", "summer", "autumn", "winter" };

        public static bool IsOutfitKey(string key)
        {
            return key == "spring" || key == "summer" || key == "autumn" || key == "winter";
        }

        // 默认穿搭：3-5 春、6-8 夏、9-11 秋、12-2 冬
        public static string CurrentSeasonKey()
        {
            int m = DateTime.Now.Month;
            if (m >= 3 && m <= 5) return "spring";
            if (m >= 6 && m <= 8) return "summer";
            if (m >= 9 && m <= 11) return "autumn";
            return "winter";
        }

        // 用户已选季节就用已选，否则跟随当前季节
        public static string OutfitOf(string saved)
        {
            return IsOutfitKey(saved) ? saved : CurrentSeasonKey();
        }

        public static string OutfitNameKey(string outfit)
        {
            if (outfit == "summer") return "csFigureSummer";
            if (outfit == "autumn") return "csFigureAutumn";
            if (outfit == "winter") return "csFigureWinter";
            return "csFigureSpring";
        }

        public static bool IsDefaultKey(string key)
        {
            return string.IsNullOrEmpty(key) || key == "default" || key == "male" || key == "female";
        }

        public static bool FemaleOf(string key, string name)
        {
            if (key == "female") return true;
            if (key == "male") return false;
            if (!string.IsNullOrEmpty(name) && Overrides.ContainsKey(name)) return Overrides[name];
            if (!string.IsNullOrEmpty(name) && name == CsNet.DisplayName()) return AppData.CsAvatarGender == "female";
            if (string.IsNullOrEmpty(name)) return false;
            int h = 0;
            for (int i = 0; i < name.Length; i++) h = h * 31 + name[i];
            return (h & 1) != 0;
        }

        // 是否已经明确选过形象（男 / 女）：没选过的对端才做男女轮播，自己始终按设置固定
        public static bool HasExplicitGender(string key, string name)
        {
            if (key == "male" || key == "female") return true;
            if (!string.IsNullOrEmpty(name) && Overrides.ContainsKey(name)) return true;
            if (!string.IsNullOrEmpty(name) && name == CsNet.DisplayName()) return true;
            return false;
        }

        // 轮播当前该显示女还是男：按系统时钟每 5 秒切换，用名字做相位，
        // 保证同一好友的标题头像与右侧大形象始终同步，不会一个男一个女
        public static bool RotationFemale(string name)
        {
            int h = 0;
            if (!string.IsNullOrEmpty(name))
                for (int i = 0; i < name.Length; i++) h = h * 31 + name[i];
            long slot = ((long)Environment.TickCount + (h & 0x7fffffff) % 5000) / 5000;
            return (slot & 1) == 1;
        }

        static Bitmap artMale, artFemale;
        static bool artLoaded;

        public static bool HasArt { get { return Art(false) != null || Art(true) != null; } }

        // 内置插画形象（skins/figures，编译时内嵌为 fig_male.png / fig_female.png）；
        // 资源缺失时回退到下面的矢量绘制，保证探针/旧包也能显示
        static Bitmap Art(bool female)
        {
            if (!artLoaded)
            {
                artLoaded = true;
                try
                {
                    using (Stream st = typeof(FigureArt).Assembly.GetManifestResourceStream("fig_male.png"))
                    {
                        if (st != null) { using (Image img = Image.FromStream(st)) artMale = new Bitmap(img); }
                    }
                    using (Stream st = typeof(FigureArt).Assembly.GetManifestResourceStream("fig_female.png"))
                    {
                        if (st != null) { using (Image img = Image.FromStream(st)) artFemale = new Bitmap(img); }
                    }
                }
                catch { }
            }
            return female ? artFemale : artMale;
        }

        static Bitmap fullMale, fullFemale;
        static bool fullLoaded;

        public static bool HasFullArt { get { return FullArt(false) != null || FullArt(true) != null; } }

        // 全身立绘（skins/figures/*_full.png，内嵌为 fig_male_full.png / fig_female_full.png）
        static Bitmap FullArt(bool female)
        {
            if (!fullLoaded)
            {
                fullLoaded = true;
                try
                {
                    using (Stream st = typeof(FigureArt).Assembly.GetManifestResourceStream("fig_male_full.png"))
                    {
                        if (st != null) { using (Image img = Image.FromStream(st)) fullMale = new Bitmap(img); }
                    }
                    using (Stream st = typeof(FigureArt).Assembly.GetManifestResourceStream("fig_female_full.png"))
                    {
                        if (st != null) { using (Image img = Image.FromStream(st)) fullFemale = new Bitmap(img); }
                    }
                }
                catch { }
            }
            return female ? fullFemale : fullMale;
        }

        static readonly Dictionary<string, Bitmap> seasonArts = new Dictionary<string, Bitmap>();
        static readonly HashSet<string> seasonTried = new HashSet<string>();

        // 季节穿搭全身立绘（skins/figures/{male|female}_{spring|summer|autumn|winter}.png）
        static Bitmap SeasonalArt(bool female, string outfit)
        {
            if (!IsOutfitKey(outfit)) outfit = CurrentSeasonKey();
            string tail = (female ? "female_" : "male_") + outfit;
            if (seasonTried.Contains(tail))
            {
                Bitmap cached;
                return seasonArts.TryGetValue(tail, out cached) ? cached : null;
            }
            seasonTried.Add(tail);
            try
            {
                using (Stream st = typeof(FigureArt).Assembly.GetManifestResourceStream("fig_" + tail + ".png"))
                {
                    if (st != null)
                    {
                        using (Image img = Image.FromStream(st))
                        {
                            Bitmap bmp = new Bitmap(img);
                            seasonArts[tail] = bmp;
                            return bmp;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool HasAllSeasonArt
        {
            get
            {
                foreach (bool fem in new bool[] { false, true })
                    foreach (string o in Outfits)
                        if (SeasonalArt(fem, o) == null) return false;
                return true;
            }
        }

        // 形象区专用：季节穿搭全身立绘按 contain 缩放到圆角卡片内、底部对齐；缺资源时退回旧立绘/半身插画
        public static void DrawFull(Graphics g, Rectangle r, bool female, string outfit)
        {
            Bitmap art = SeasonalArt(female, outfit);
            if (art == null) art = FullArt(female);
            if (art == null) { Draw(g, r, female, 0, false); return; }
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                Rectangle box = new Rectangle(r.X, r.Y, Math.Max(2, r.Width - 1), Math.Max(2, r.Height - 1));
                using (GraphicsPath clip = BubblePanel.RoundRect(box, Dpi.S(8)))
                {
                    g.SetClip(clip, CombineMode.Intersect);
                    float sc = Math.Min((float)r.Width / art.Width, (float)r.Height / art.Height);
                    int w = Math.Max(8, (int)(art.Width * sc)), h = Math.Max(8, (int)(art.Height * sc));
                    Rectangle dst = new Rectangle(r.X + (r.Width - w) / 2, r.Y + r.Height - h, w, h);
                    g.DrawImage(art, dst);
                }
            }
            finally { g.Restore(st); }
        }

        public static void DrawFull(Graphics g, Rectangle r, bool female)
        {
            DrawFull(g, r, female, CurrentSeasonKey());
        }

        // 方形预览：季节穿搭全身立绘居中显示
        public static Bitmap RenderFull(bool female, string outfit, int side)
        {
            int s = Math.Max(16, side);
            Bitmap bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                DrawFull(g, new Rectangle(0, 0, s, s), female, outfit);
            }
            return bmp;
        }

        const float ArtRim = 225f;

        static void DrawArt(Graphics g, Rectangle r, Bitmap art, bool gray)
        {
            int side = Math.Min(r.Width, r.Height);
            Rectangle dst = new Rectangle(r.X + (r.Width - side) / 2, r.Y + (r.Height - side) / 2, side, side);
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (GraphicsPath clip = new GraphicsPath())
                {
                    clip.AddEllipse(dst);
                    g.SetClip(clip, CombineMode.Intersect);
                    if (gray)
                    {
                        ColorMatrix cm = new ColorMatrix(new float[][] {
                            new float[] { 0.30f, 0.30f, 0.30f, 0f, 0f },
                            new float[] { 0.59f, 0.59f, 0.59f, 0f, 0f },
                            new float[] { 0.11f, 0.11f, 0.11f, 0f, 0f },
                            new float[] { 0f, 0f, 0f, 0.92f, 0f },
                            new float[] { 0f, 0f, 0f, 0f, 1f } });
                        using (ImageAttributes ia = new ImageAttributes())
                        {
                            ia.SetColorMatrix(cm);
                            g.DrawImage(art, dst, 0, 0, art.Width, art.Height, GraphicsUnit.Pixel, ia);
                        }
                    }
                    else g.DrawImage(art, dst);
                }
                float rw = Math.Max(0.5f, Math.Min(3f, 110f / Math.Max(8, side)));
                using (Pen ring = new Pen(Color.FromArgb((int)ArtRim, 255, 255, 255), rw))
                    g.DrawEllipse(ring, dst.X + rw / 2f, dst.Y + rw / 2f, dst.Width - rw, dst.Height - rw);
            }
            finally { g.Restore(st); }
        }

        public static Bitmap Render(bool female, int size, int tick, bool gray)
        {
            Bitmap bmp = new Bitmap(Math.Max(8, size), Math.Max(8, size), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                Draw(g, new Rectangle(0, 0, bmp.Width, bmp.Height), female, tick, gray);
            }
            return bmp;
        }

        public static void Draw(Graphics g, Rectangle r, bool female, int tick, bool gray)
        {
            if (r.Width < 6 || r.Height < 6) return;
            Bitmap art = Art(female);
            if (art != null) { DrawArt(g, r, art, gray); return; }
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float scale = Math.Min(r.Width, r.Height) / 100f;
                g.TranslateTransform(r.X + (r.Width - 100f * scale) / 2f, r.Y + (r.Height - 100f * scale) / 2f);
                g.ScaleTransform(scale, scale);

                // 早期 QQ 头像那种平涂 + 深色描边的半身像：干净的底色、清晰的轮廓、简化的五官
                Color bg1 = gray ? Color.FromArgb(214, 218, 225) : (female ? Color.FromArgb(255, 235, 241) : Color.FromArgb(233, 244, 255));
                Color bg2 = gray ? Color.FromArgb(174, 180, 191) : (female ? Color.FromArgb(255, 199, 215) : Color.FromArgb(196, 224, 250));
                Color cloth = gray ? Color.FromArgb(138, 144, 156) : (female ? Color.FromArgb(243, 124, 152) : Color.FromArgb(66, 126, 198));
                Color clothDark = gray ? Color.FromArgb(112, 118, 130) : (female ? Color.FromArgb(201, 80, 110) : Color.FromArgb(46, 98, 162));
                Color hair = gray ? Color.FromArgb(86, 92, 104) : (female ? Color.FromArgb(62, 42, 40) : Color.FromArgb(42, 44, 53));
                Color skin = gray ? Color.FromArgb(208, 210, 216) : Color.FromArgb(255, 225, 198);
                Color line = gray ? Color.FromArgb(62, 68, 80) : (female ? Color.FromArgb(78, 48, 54) : Color.FromArgb(40, 38, 46));
                Color accent = gray ? Color.FromArgb(186, 190, 198) : (female ? Color.FromArgb(226, 78, 118) : Color.FromArgb(52, 112, 182));
                // 小尺寸（36px 标题头像）下线条太细会糊成一团：按实际像素反算描边宽度，任何尺寸都保持约 1.5px
                int px = Math.Max(8, Math.Min(r.Width, r.Height));
                float lineW = Math.Max(0.6f, Math.Min(5f, 150f / px));

                using (GraphicsPath clip = new GraphicsPath())
                {
                    clip.AddEllipse(0, 0, 100, 100);
                    g.SetClip(clip);
                    using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, 100, 100), bg1, bg2, 90f))
                        g.FillRectangle(bg, 0, 0, 100, 100);
                    // 顶部柔光
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(gray ? 30 : 55, 255, 255, 255)))
                        g.FillEllipse(glow, 8, 4, 84, 60);

                    float bob = (float)Math.Sin(tick * 0.09) * 1.1f;

                    using (SolidBrush clothB = new SolidBrush(cloth))
                    using (SolidBrush clothD = new SolidBrush(clothDark))
                    using (SolidBrush hairB = new SolidBrush(hair))
                    using (SolidBrush skinB = new SolidBrush(skin))
                    using (SolidBrush whiteB = new SolidBrush(gray ? Color.FromArgb(238, 240, 244) : Color.White))
                    using (SolidBrush accentB = new SolidBrush(accent))
                    using (Pen outline = new Pen(line, lineW))
                    {
                        outline.StartCap = LineCap.Round; outline.EndCap = LineCap.Round; outline.LineJoin = LineJoin.Round;

                        // 女生后发（先画，肩膀会压住下半段）
                        if (female)
                        {
                            using (GraphicsPath bh = new GraphicsPath())
                            {
                                bh.AddEllipse(21, 16 + bob, 58, 76);
                                bh.AddEllipse(17, 34 + bob, 18, 52);
                                bh.AddEllipse(65, 34 + bob, 18, 52);
                                g.FillPath(hairB, bh); g.DrawPath(outline, bh);
                            }
                        }

                        // 肩膀与衣服
                        using (GraphicsPath body = new GraphicsPath())
                        {
                            body.AddBezier(14, 101, 14, 85, 22, 75, 36, 70);
                            body.AddBezier(36, 70, 43, 67, 57, 67, 64, 70);
                            body.AddBezier(64, 70, 78, 75, 86, 85, 86, 101);
                            body.CloseFigure();
                            g.FillPath(clothB, body); g.DrawPath(outline, body);
                        }
                        // 衣服暗部
                        using (GraphicsPath shade = new GraphicsPath())
                        {
                            shade.AddBezier(64, 70, 78, 75, 86, 85, 86, 101);
                            shade.AddLine(86, 101, 78, 101);
                            shade.AddBezier(78, 101, 77, 86, 71, 77, 62, 73);
                            shade.CloseFigure();
                            g.FillPath(clothD, shade);
                        }

                        // 领口
                        if (female)
                        {
                            using (Pen p2 = new Pen(clothDark, 2f))
                            {
                                p2.StartCap = LineCap.Round; p2.EndCap = LineCap.Round;
                                g.DrawArc(p2, 38, 66, 24, 16, 20, 140);
                            }
                            PointF[] bow1 = { new PointF(50, 77), new PointF(41, 72), new PointF(43, 82) };
                            PointF[] bow2 = { new PointF(50, 77), new PointF(59, 72), new PointF(57, 82) };
                            g.FillPolygon(accentB, bow1); g.FillPolygon(accentB, bow2);
                            g.FillEllipse(accentB, 47.2f, 74.4f, 5.6f, 5.6f);
                        }
                        else
                        {
                            PointF[] shirt = { new PointF(41, 69), new PointF(50, 82), new PointF(59, 69) };
                            g.FillPolygon(whiteB, shirt);
                            using (Pen p2 = new Pen(line, 1.2f)) g.DrawPolygon(p2, shirt);
                            using (Pen zp = new Pen(clothDark, 1.4f)) g.DrawLine(zp, 50, 82, 50, 99);
                        }

                        // 脖子与下颌阴影
                        g.FillRectangle(skinB, 44, 56 + bob, 12, 15);
                        using (SolidBrush chin = new SolidBrush(Color.FromArgb(gray ? 40 : 34, line)))
                            g.FillEllipse(chin, 44, 56 + bob, 12, 8);

                        // 耳朵
                        using (GraphicsPath ear = new GraphicsPath())
                        {
                            ear.AddEllipse(28, 42 + bob, 8, 11);
                            ear.AddEllipse(64, 42 + bob, 8, 11);
                            g.FillPath(skinB, ear); g.DrawPath(outline, ear);
                        }
                        // 脸
                        using (GraphicsPath head = new GraphicsPath())
                        {
                            head.AddEllipse(31, 24 + bob, 38, 40);
                            g.FillPath(skinB, head); g.DrawPath(outline, head);
                        }
                        // 头发（男：短碎发；女：中分刘海）
                        using (GraphicsPath hp = new GraphicsPath())
                        {
                            if (female)
                            {
                                hp.AddBezier(30, 44 + bob, 29, 23 + bob, 71, 21 + bob, 70, 44 + bob);
                                hp.AddBezier(70, 44 + bob, 66, 34 + bob, 59, 40 + bob, 52, 33 + bob);
                                hp.AddBezier(52, 33 + bob, 46, 40 + bob, 38, 33 + bob, 30, 44 + bob);
                            }
                            else
                            {
                                hp.AddBezier(30, 40 + bob, 28, 21 + bob, 71, 19 + bob, 70, 36 + bob);
                                hp.AddBezier(70, 36 + bob, 63, 29 + bob, 57, 33 + bob, 52, 28 + bob);
                                hp.AddBezier(52, 28 + bob, 45, 34 + bob, 36, 30 + bob, 30, 40 + bob);
                            }
                            hp.CloseFigure();
                            g.FillPath(hairB, hp); g.DrawPath(outline, hp);
                        }
                        // 发丝高光
                        using (Pen hl = new Pen(Color.FromArgb(gray ? 40 : 95, 255, 255, 255), Math.Max(0.6f, lineW * 0.9f)))
                        {
                            hl.StartCap = LineCap.Round; hl.EndCap = LineCap.Round;
                            g.DrawArc(hl, 38, 27 + bob, 24, 17, 205, 68);
                        }
                        // 女生发饰
                        if (female)
                        {
                            g.FillEllipse(accentB, 65.5f, 25 + bob, 5.4f, 5.4f);
                            g.FillEllipse(accentB, 70.5f, 22.5f + bob, 4f, 4f);
                        }

                        // 眼睛（周期性眨眼）
                        float eyeH = (tick % 52) < 5 ? 2.2f : 10f;
                        float ey = 46 + bob + (10f - eyeH) / 2f;
                        g.FillEllipse(whiteB, 38.5f, ey, 9, eyeH);
                        g.FillEllipse(whiteB, 52.5f, ey, 9, eyeH);
                        if (eyeH > 4f)
                        {
                            using (SolidBrush iris = new SolidBrush(gray ? line : (female ? Color.FromArgb(92, 62, 56) : Color.FromArgb(58, 64, 78))))
                            {
                                g.FillEllipse(iris, 41.4f, ey + 1.4f, 5.6f, 6.6f);
                                g.FillEllipse(iris, 55.4f, ey + 1.4f, 5.6f, 6.6f);
                            }
                            g.FillEllipse(whiteB, 42.6f, ey + 2.4f, 2f, 2.2f);
                            g.FillEllipse(whiteB, 56.6f, ey + 2.4f, 2f, 2.2f);
                        }
                        if (female)
                        {
                            using (Pen lp = new Pen(line, 1.2f))
                            {
                                lp.StartCap = LineCap.Round; lp.EndCap = LineCap.Round;
                                g.DrawLine(lp, 37.8f, ey + 1.2f, 35.2f, ey - 1.4f);
                                g.DrawLine(lp, 62.4f, ey + 1.2f, 65f, ey - 1.4f);
                            }
                        }
                        // 眉毛
                        using (Pen bp = new Pen(hair, female ? 1.4f : 2.2f))
                        {
                            bp.StartCap = LineCap.Round; bp.EndCap = LineCap.Round;
                            g.DrawArc(bp, 37.5f, 39.5f + bob, 10, 6, 200, 130);
                            g.DrawArc(bp, 52.5f, 39.5f + bob, 10, 6, 200, 130);
                        }
                        // 鼻子
                        using (Pen np = new Pen(Color.FromArgb(120, line), 1.1f))
                            g.DrawArc(np, 48, 53 + bob, 4.5f, 4, 40, 100);
                        // 嘴
                        if (female)
                        {
                            using (SolidBrush lip = new SolidBrush(gray ? line : Color.FromArgb(224, 104, 126)))
                            using (GraphicsPath lips = new GraphicsPath())
                            {
                                lips.AddBezier(45.5f, 61 + bob, 48, 64 + bob, 52, 64 + bob, 54.5f, 61 + bob);
                                lips.AddBezier(54.5f, 61 + bob, 52, 66.5f + bob, 48, 66.5f + bob, 45.5f, 61 + bob);
                                lips.CloseFigure();
                                g.FillPath(lip, lips);
                            }
                        }
                        else
                        {
                            using (Pen mp = new Pen(line, 1.4f))
                            {
                                mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round;
                                g.DrawArc(mp, 46, 59 + bob, 9, 6, 20, 140);
                            }
                        }
                        // 腮红
                        if (female)
                        {
                            using (SolidBrush bl = new SolidBrush(Color.FromArgb(gray ? 50 : 85, 255, 148, 158)))
                            {
                                g.FillEllipse(bl, 34, 56 + bob, 8, 4.4f);
                                g.FillEllipse(bl, 58, 56 + bob, 8, 4.4f);
                            }
                        }
                    }
                }
                // 外圈与内侧柔光
                using (Pen ring = new Pen(Color.FromArgb(235, 255, 255, 255), 2f))
                    g.DrawEllipse(ring, 1, 1, 98, 98);
                using (Pen soft = new Pen(Color.FromArgb(55, 255, 255, 255), 1f))
                    g.DrawEllipse(soft, 4, 4, 92, 92);
            }
            finally { g.Restore(st); }
        }

        }

    // 可显示自定义图片或默认动画形象的头像控件；默认形象时悬停左右侧出现切换箭头
    class AvatarView : Control
    {
        static readonly List<AvatarView> Views = new List<AvatarView>();
        static System.Windows.Forms.Timer clock;
        static int frame;
        static readonly object sync = new object();

        public Image Picture;
        public bool Default;
        public bool Female;
        public bool Gray;
        public string Status = "";
        public string Uid = "";
        public bool ShowArrows;
        public Action<bool> OnSwitch;
        public bool RotateAllowed = true;   // 未设置形象时是否参与男女轮播（消息行小头像可关掉）
        public bool AutoRotate;
        public string PersonName = "";      // 轮播相位用（同一好友的标题头像与大形象同步）
        bool hover;

        static AvatarView()
        {
            clock = new System.Windows.Forms.Timer();
            clock.Interval = 110;
            clock.Tick += delegate
            {
                frame++;
                lock (sync)
                {
                    foreach (AvatarView v in Views)
                    {
                        if (v == null || v.IsDisposed || !v.Visible || !v.Default) continue;
                        if (FigureArt.HasArt && !v.AutoRotate) continue;   // 静态插画无需逐帧重绘
                        try { v.Invalidate(); } catch { }
                    }
                }
            };
        }

        public AvatarView()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            lock (sync) { if (!Views.Contains(this)) Views.Add(this); }
            if (!clock.Enabled) clock.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                lock (sync) { Views.Remove(this); }
                if (Picture != null) { try { Picture.Dispose(); } catch { } Picture = null; }
            }
            base.Dispose(disposing);
        }

        public void SetAvatar(string name, string file, string data, string key, bool gray, string status)
        {
            Gray = gray; Status = status ?? ""; Uid = name ?? ""; PersonName = name ?? "";
            bool customImage = (!string.IsNullOrEmpty(data) || (!string.IsNullOrEmpty(file) && File.Exists(file)));
            if (FigureArt.IsDefaultKey(key) && !customImage)
            {
                Default = true;
                Female = FigureArt.FemaleOf(key, name);
                AutoRotate = RotateAllowed && !FigureArt.HasExplicitGender(key, name);
                if (Picture != null) { try { Picture.Dispose(); } catch { } Picture = null; }
            }
            else
            {
                Default = false;
                Image made = CsUi.Avatar(name, file, data, key, Math.Max(32, Math.Max(Width, Height)));
                Image old = Picture; Picture = made;
                if (old != null) { try { old.Dispose(); } catch { } }
            }
            Invalidate();
        }

        // 当前该显示哪一性别：没设置过形象的对端按统一时钟轮播
        bool FemaleNow()
        {
            if (AutoRotate && Default) return FigureArt.RotationFemale(PersonName);
            return Female;
        }

        Rectangle ArrowLeft { get { int d = Math.Max(14, Dpi.S(20)); return new Rectangle(Dpi.S(1), (Height - d) / 2, d, d); } }
        Rectangle ArrowRight { get { int d = Math.Max(14, Dpi.S(20)); return new Rectangle(Width - d - Dpi.S(1), (Height - d) / 2, d, d); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!ShowArrows || !Default) return;
            bool h = ArrowLeft.Contains(e.Location) || ArrowRight.Contains(e.Location);
            if (h != hover) { hover = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover) { hover = false; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (ShowArrows && Default && OnSwitch != null)
            {
                if (ArrowLeft.Contains(e.Location)) { OnSwitch(!FemaleNow()); return; }
                if (ArrowRight.Contains(e.Location)) { OnSwitch(!FemaleNow()); return; }
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Default) FigureArt.Draw(g, ClientRectangle, FemaleNow(), frame, Gray);
            else if (Picture != null)
            {
                if (Gray)
                {
                    using (Bitmap faded = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppArgb))
                    using (Graphics fg = Graphics.FromImage(faded))
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ColorMatrix cm = new ColorMatrix(new float[][] {
                            new float[] { 0.30f, 0.30f, 0.30f, 0f, 0f },
                            new float[] { 0.59f, 0.59f, 0.59f, 0f, 0f },
                            new float[] { 0.11f, 0.11f, 0.11f, 0f, 0f },
                            new float[] { 0f, 0f, 0f, 0.55f, 0f },
                            new float[] { 0f, 0f, 0f, 0f, 1f } });
                        ia.SetColorMatrix(cm);
                        fg.DrawImage(Picture, new Rectangle(0, 0, Width, Height), 0, 0, Picture.Width, Picture.Height, GraphicsUnit.Pixel, ia);
                        g.DrawImage(faded, 0, 0);
                    }
                }
                else g.DrawImage(Picture, 0, 0, Width, Height);
            }
            if (!string.IsNullOrEmpty(Status))
                CsUi.DrawStatusDot(g, ClientRectangle, Status, Dpi.S(Width < 44 ? 11 : 13));
            if (ShowArrows && Default && hover)
            {
                DrawArrow(g, ArrowLeft, true);
                DrawArrow(g, ArrowRight, false);
            }
        }

        static void DrawArrow(Graphics g, Rectangle r, bool left)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 255, 255, 255))) g.FillEllipse(b, r);
            using (Pen p = new Pen(Color.FromArgb(80, 70, 80), 1.7f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                float d = Math.Min(r.Width, r.Height) * 0.20f;
                g.DrawLine(p, left ? cx + d * 0.5f : cx - d * 0.5f, cy - d, left ? cx - d * 0.5f : cx + d * 0.5f, cy);
                g.DrawLine(p, left ? cx - d * 0.5f : cx + d * 0.5f, cy, left ? cx + d * 0.5f : cx - d * 0.5f, cy + d);
            }
        }
    }

    // 群/好友默认图标：群图标为男女并排的小圆，好友为单人剪影
static class CsIcons
{
    static ImageList treeIcons;
    static readonly Dictionary<string, int> avatarIdx = new Dictionary<string, int>();

    public static int AvatarIndex(string uid, string name, string avatarFile, string avatarKey)
    {
        Tree();
        string k = uid + "|" + name + "|" + avatarKey + "|" + avatarFile + "|" +
                   (string.IsNullOrEmpty(avatarFile) || !File.Exists(avatarFile) ? "0" : File.GetLastWriteTime(avatarFile).Ticks.ToString());
        int i;
        if (avatarIdx.TryGetValue(k, out i)) return i;
        try
        {
            Bitmap b = CsUi.AvatarByKey(name, avatarFile, avatarKey, Dpi.S(18));
            treeIcons.Images.Add(b);
            i = treeIcons.Images.Count - 1;
        }
        catch { i = 1; }
        avatarIdx[k] = i;
        return i;
    }

    public static ImageList Tree()
    {
        if (treeIcons != null) return treeIcons;
        int s = Dpi.S(18);
        treeIcons = new ImageList();
        treeIcons.ImageSize = new Size(s, s);
        treeIcons.ColorDepth = ColorDepth.Depth32Bit;
        treeIcons.Images.Add(Group(s));
        treeIcons.Images.Add(Person(s));
        return treeIcons;
    }

    // S2：owner-draw 列表用，按需尺寸取群/人默认图标
    public static Bitmap GroupBmp(int s) { return Group(s); }
    public static Bitmap PersonBmp(int s) { return Person(s); }

    static Bitmap groupSrc;
    static bool groupLoaded;
    static Bitmap GroupSrc()
    {
        if (!groupLoaded)
        {
            groupLoaded = true;
            try
            {
                using (System.IO.Stream st = typeof(CsIcons).Assembly.GetManifestResourceStream("fig_group.png"))
                { if (st != null) groupSrc = new Bitmap(st); }
            }
            catch { groupSrc = null; }
        }
        return groupSrc;
    }

    static Bitmap Group(int s)
    {
        Bitmap src = GroupSrc();
        if (src != null)
        {
            Bitmap b = new Bitmap(s, s, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.DrawImage(src, 0, 0, s, s);
            }
            return b;
        }
        // 回退：矢量男女版
        Bitmap b2 = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b2))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);   // 透明背景，只留两个人像

            // 男左略高、女右略低，仅底部身体轻微交叠，两张脸都不被遮
            int d = (int)(s * 0.56f);
            Rectangle maleR = new Rectangle((int)(s * 0.31f) - d / 2, (int)(s * 0.42f) - d / 2, d, d);
            Rectangle femaleR = new Rectangle((int)(s * 0.69f) - d / 2, (int)(s * 0.58f) - d / 2, d, d);
            try
            {
                FigureArt.Draw(g, maleR, false, 0, false);    // 男（后）
                FigureArt.Draw(g, femaleR, true, 0, false);   // 女（前）
            }
            catch
            {
                DrawFace(g, maleR, Color.FromArgb(86, 140, 220));
                DrawFace(g, femaleR, Color.FromArgb(226, 140, 172));
            }
        }
        return b2;
    }

    static Bitmap Person(int s)
    {
        Bitmap b = new Bitmap(s, s);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            DrawFace(g, new Rectangle(0, 0, s, s), Color.FromArgb(150, 160, 172));
        }
        return b;
    }

    static void DrawFace(Graphics g, Rectangle r, Color tone)
    {
        using (SolidBrush b = new SolidBrush(tone)) g.FillEllipse(b, r);
        int hd = Math.Max(3, (int)(r.Width * 0.34f));
        int hx = r.X + (r.Width - hd) / 2, hy = r.Y + (int)(r.Height * 0.18f);
        using (SolidBrush w = new SolidBrush(Color.FromArgb(245, 248, 252))) g.FillEllipse(w, hx, hy, hd, hd);
        int bw = (int)(r.Width * 0.56f), bh = (int)(r.Height * 0.30f);
        using (SolidBrush w = new SolidBrush(Color.FromArgb(235, 242, 248)))
        using (GraphicsPath p = BubblePanel.RoundRect(new Rectangle(r.X + (r.Width - bw) / 2, r.Y + (int)(r.Height * 0.56f), bw, bh), Math.Max(2, bh / 2)))
            g.FillPath(w, p);
    }
}

static class CsUi
    {
        // 统一显示名：备注 > 昵称 > IP > uid（有昵称就不显示 IP/端口）
        public static string PeerName(CsPeer p)
        {
            if (p == null) return "";
            if (!string.IsNullOrEmpty(p.Remark)) return ClipNick(p.Remark);
            if (!string.IsNullOrEmpty(p.Name)) return ClipNick(p.Name);
            if (!string.IsNullOrEmpty(p.IP)) return p.IP;
            return p.Uid;
        }
        public static string PeerNameOf(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return "";
            if (uid == CsNet.Uid()) return CsNet.DisplayName();
            CsPeer p = null; lock (CsStore.Peers) CsStore.Peers.TryGetValue(uid, out p);
            return p != null ? PeerName(p) : uid;
        }
        public static bool HasNick(CsPeer p)
        {
            return p != null && (!string.IsNullOrEmpty(p.Remark) || !string.IsNullOrEmpty(p.Name));
        }

        public static readonly string[] Emojis = { "😊", "😄", "😅", "😂", "🙂", "😉", "😍", "😎", "🤔", "😮", "😢", "😡", "👍", "👎", "🙏", "💪", "🎉", "🌹", "☕", "❤", "🔥" };

        public static string[] EmoteList() { return CsEmoji.Current.Items; }
        public static string[] AllEmojis() { return CsEmoji.AllItems(); }

        // 快捷短语是系统枚举值（非用户配置），随界面语言切换；每组第一个元素是分组标题
        public static string[][] SystemPhrases()
        {
            return new string[][] {
                new string[] { I18n.T("csPhraseGroupCommon"), I18n.T("csPhrase01"), I18n.T("csPhrase02"), I18n.T("csPhrase03"),
                    I18n.T("csPhrase04"), I18n.T("csPhrase05"), I18n.T("csPhrase06"), I18n.T("csPhrase07"), I18n.T("csPhrase08") },
                new string[] { I18n.T("csPhraseGroupReply"), I18n.T("csPhrase09"), I18n.T("csPhrase10"), I18n.T("csPhrase11"),
                    I18n.T("csPhrase12"), I18n.T("csPhrase13"), I18n.T("csPhrase14"), I18n.T("csPhrase18"), I18n.T("csPhrase19"),
                    I18n.T("csPhrase31"), I18n.T("csPhrase32"), I18n.T("csPhrase35"), I18n.T("csPhrase36") },
                new string[] { I18n.T("csPhraseGroupWork"), I18n.T("csPhrase15"), I18n.T("csPhrase16"), I18n.T("csPhrase17"),
                    I18n.T("csPhrase33"), I18n.T("csPhrase34") },
                new string[] { I18n.T("csPhraseGroupGreet"), I18n.T("csPhrase20"), I18n.T("csPhrase21"), I18n.T("csPhrase22"),
                    I18n.T("csPhrase23"), I18n.T("csPhrase24"), I18n.T("csPhrase25") },
                new string[] { I18n.T("csPhraseGroupWish"), I18n.T("csPhrase26"), I18n.T("csPhrase27"), I18n.T("csPhrase28"),
                    I18n.T("csPhrase29"), I18n.T("csPhrase30") },
            };
        }

        public static string StatusText(string s)
        {
            switch (s)
            {
                case "qme": return I18n.T("stQme");
                case "away": return I18n.T("stAway");
                case "busy": return I18n.T("stBusy");
                case "dnd": return I18n.T("stDnd");
                case "invisible": return I18n.T("stInvisible");
                case "offline": return I18n.T("stOffline");
                default: return I18n.T("stOnline");
            }
        }

        public static bool IsOnline(string s)
        {
            return s != null && s != "offline" && s != "invisible";
        }

        public static Color StatusColor(string s)
        {
            switch (s)
            {
                case "qme": return Color.FromArgb(44, 188, 102);
                case "away": return Color.FromArgb(230, 160, 40);
                case "busy": return Color.FromArgb(214, 72, 72);
                case "dnd": return Color.FromArgb(196, 54, 70);
                case "invisible": return Color.FromArgb(150, 156, 168);
                case "offline": return Color.FromArgb(150, 156, 168);
                default: return Color.FromArgb(70, 178, 106);
            }
        }

        // 状态图标配色：参考 QQ 习惯（隐身用橙色、忙碌与请勿打扰用不同深浅的红）
        public static Color StatusIconColor(string s)
        {
            switch (s)
            {
                case "away": return Color.FromArgb(232, 158, 42);
                case "busy": return Color.FromArgb(238, 76, 82);
                case "dnd": return Color.FromArgb(214, 48, 68);
                case "invisible": return Color.FromArgb(246, 146, 44);
                case "offline": return Color.FromArgb(150, 156, 168);
                default: return Color.FromArgb(45, 190, 100);
            }
        }

        // 参考 QQ 的状态图标：不同状态配不同符号，避免只靠圆点颜色区分。
        // x/y/d 为彩色圆的左上角与直径，外侧带一圈白色描边。
        public static void DrawStatusIcon(Graphics g, string s, float x, float y, float d)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush halo = new SolidBrush(Color.White)) g.FillEllipse(halo, x - 1, y - 1, d + 2, d + 2);
                using (SolidBrush fill = new SolidBrush(StatusIconColor(s))) g.FillEllipse(fill, x, y, d, d);
                float cx = x + d / 2f, cy = y + d / 2f;
                using (Pen pen = new Pen(Color.White, Math.Max(1f, d / 9f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    switch (s)
                    {
                        case "away":      // 时钟
                            g.DrawLine(pen, cx, cy, cx, cy - d * 0.27f);
                            g.DrawLine(pen, cx, cy, cx + d * 0.22f, cy + d * 0.07f);
                            break;
                        case "busy":      // 横杠
                            g.DrawLine(pen, cx - d * 0.26f, cy, cx + d * 0.26f, cy);
                            break;
                        case "dnd":       // 禁止斜杠
                            g.DrawLine(pen, cx - d * 0.22f, cy + d * 0.22f, cx + d * 0.22f, cy - d * 0.22f);
                            break;
                        case "invisible": // 两横
                            g.DrawLine(pen, cx - d * 0.24f, cy - d * 0.12f, cx + d * 0.24f, cy - d * 0.12f);
                            g.DrawLine(pen, cx - d * 0.24f, cy + d * 0.12f, cx + d * 0.24f, cy + d * 0.12f);
                            break;
                    }
                }
            }
            finally { g.Restore(st); }
        }

        // 底部天气小图标：矢量绘制，避免字体雪花/云朵糊成一团
        public static void DrawWeatherIcon(Graphics g, Rectangle r, string glyph)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = Math.Min(r.Width, r.Height);
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            Color sunC = Color.FromArgb(244, 168, 40);
            Color cloudC = Color.FromArgb(138, 148, 166);
            Color rainC = Color.FromArgb(70, 140, 210);
            Color snowC = Color.FromArgb(120, 170, 220);

            Action<float, float, float, float> cloud = delegate(float x, float y, float w, float h)
            {
                using (SolidBrush b = new SolidBrush(cloudC))
                {
                    g.FillEllipse(b, x, y + h * 0.34f, w * 0.46f, h * 0.46f);
                    g.FillEllipse(b, x + w * 0.24f, y + h * 0.10f, w * 0.52f, h * 0.58f);
                    g.FillEllipse(b, x + w * 0.52f, y + h * 0.32f, w * 0.46f, h * 0.48f);
                    g.FillRectangle(b, x + w * 0.14f, y + h * 0.56f, w * 0.72f, h * 0.26f);
                }
            };
            Action<float, float, float> sun = delegate(float x, float y, float d)
            {
                using (SolidBrush b = new SolidBrush(sunC)) g.FillEllipse(b, x, y, d, d);
                using (Pen p = new Pen(sunC, Math.Max(1.2f, s * 0.07f)))
                {
                    float ccx = x + d / 2f, ccy = y + d / 2f;
                    for (int i = 0; i < 8; i++)
                    {
                        double a = Math.PI * i / 4.0;
                        float r1 = d * 0.62f, r2 = d * 0.86f;
                        g.DrawLine(p, ccx + (float)Math.Cos(a) * r1, ccy + (float)Math.Sin(a) * r1,
                                      ccx + (float)Math.Cos(a) * r2, ccy + (float)Math.Sin(a) * r2);
                    }
                }
            };

            switch (glyph)
            {
                case "☀":
                    {
                        sun(r.X + s * 0.13f, r.Y + s * 0.13f, s * 0.52f);
                        break;
                    }
                case "⛅":
                    {
                        sun(r.X + s * 0.48f, r.Y + s * 0.06f, s * 0.34f);
                        cloud(r.X + s * 0.04f, r.Y + s * 0.30f, s * 0.80f, s * 0.56f);
                        break;
                    }
                case "☂":
                    {
                        cloud(r.X + s * 0.04f, r.Y + s * 0.04f, s * 0.92f, s * 0.58f);
                        using (Pen p = new Pen(rainC, Math.Max(1.2f, s * 0.075f)))
                        {
                            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                            for (int i = 0; i < 3; i++)
                            {
                                float x = r.X + s * (0.28f + i * 0.20f);
                                g.DrawLine(p, x, r.Y + s * 0.68f, x - s * 0.05f, r.Y + s * 0.92f);
                            }
                        }
                        break;
                    }
                case "❄":
                    {
                        using (Pen p = new Pen(snowC, Math.Max(1.2f, s * 0.075f)))
                        {
                            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                            for (int i = 0; i < 3; i++)
                            {
                                double a = Math.PI / 2 + Math.PI * i / 3.0;
                                float dx = (float)Math.Cos(a) * s * 0.34f, dy = (float)Math.Sin(a) * s * 0.34f;
                                g.DrawLine(p, cx - dx, cy - dy, cx + dx, cy + dy);
                            }
                        }
                        break;
                    }
                case "⚡":
                    {
                        cloud(r.X + s * 0.04f, r.Y, s * 0.92f, s * 0.56f);
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(246, 190, 40)))
                        {
                            PointF[] bolt = new PointF[] {
                                new PointF(cx + s*0.04f, cy + s*0.02f),
                                new PointF(cx - s*0.10f, cy + s*0.34f),
                                new PointF(cx + s*0.02f, cy + s*0.30f),
                                new PointF(cx - s*0.04f, cy + s*0.52f),
                                new PointF(cx + s*0.20f, cy + s*0.18f),
                                new PointF(cx + s*0.06f, cy + s*0.22f)
                            };
                            g.FillPolygon(b, bolt);
                        }
                        break;
                    }
                case "≡":
                    {
                        using (Pen p = new Pen(cloudC, Math.Max(1.2f, s * 0.07f)))
                        {
                            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                            for (int i = 0; i < 3; i++)
                            {
                                float y = r.Y + s * (0.30f + i * 0.20f);
                                g.DrawLine(p, r.X + s * 0.16f, y, r.X + s * 0.84f, y);
                            }
                        }
                        break;
                    }
                default:
                    {
                        cloud(r.X + s * 0.04f, r.Y + s * 0.10f, s * 0.92f, s * 0.62f);
                        break;
                    }
            }
        }

        public static void DrawStatusDot(Graphics g, Rectangle avatarRect, string status, int dotSize)
        {
            if (dotSize < 6) dotSize = 6;
            int pad = Math.Max(1, dotSize / 6);
            int x = avatarRect.Right - dotSize - pad;
            int y = avatarRect.Bottom - dotSize - pad;
            Rectangle r = new Rectangle(x, y, dotSize, dotSize);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(250, 251, 253)))
                g.FillEllipse(b, r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2);
            using (SolidBrush b = new SolidBrush(StatusColor(status)))
                g.FillEllipse(b, r);
        }

        // ---------- 昵称等级颜色 / 会员式角标 ----------
        // 22 级花名映射到 6 档色阶，参考 QQ 会员的「等级越高越醒目」：从青绿一路到金红。
        // 明暗主题各一套，保证对比度；低等级(0-2)不着色，避免新用户昵称过艳。
        static readonly Color[] RankLight = {
            Color.FromArgb(96,102,112),   // 未着色档（回退用）
            Color.FromArgb(46,164,140),   // Lv.4-6 青绿
            Color.FromArgb(43,126,214),   // Lv.7-10 蓝
            Color.FromArgb(143,86,199),   // Lv.11-14 紫
            Color.FromArgb(214,138,38),   // Lv.15-18 橙金
            Color.FromArgb(206,66,86)     // Lv.19-22 绯红
        };
        static readonly Color[] RankDark = {
            Color.FromArgb(190,196,208),
            Color.FromArgb(94,216,186),
            Color.FromArgb(103,174,255),
            Color.FromArgb(191,140,244),
            Color.FromArgb(245,183,84),
            Color.FromArgb(255,122,142)
        };

        // 等级索引(0-21) → 色阶档(0-5)；0 表示低等级不着色
        public static int RankTier(int idx)
        {
            if (idx < 0 || idx < 3) return 0;
            if (idx < 6) return 1;
            if (idx < 10) return 2;
            if (idx < 14) return 3;
            if (idx < 18) return 4;
            return 5;
        }

        public static Color RankColor(int idx)
        {
            int t = RankTier(idx);
            if (t == 0) return FQ.Text;   // 低等级不着色，保持默认文字色
            return RankLight[t];
        }

        // 会员式角标：低等级空，其余一个 ◆ 并用等级色高亮（在昵称后以独立 Label 绘制）
        public static string RankMark(int idx)
        {
            return RankTier(idx) == 0 ? "" : "◆";
        }

        // 从消息序列化字段解析等级索引，失败返回 -1（未知）
        public static int ParseRank(string s)
        {
            int v;
            return int.TryParse(s, out v) && v >= 0 && v < Level.Count ? v : -1;
        }

        // ---------- 昵称统一约束 ----------
        // 最多 15 个「字」：按 Unicode 文本元素计数，emoji / 组合字符不会被从中间截断
        public const int NickMax = 15;

        public static string[] NickElements(string s)
        {
            if (string.IsNullOrEmpty(s)) return new string[0];
            List<string> list = new List<string>();
            System.Globalization.TextElementEnumerator en = System.Globalization.StringInfo.GetTextElementEnumerator(s);
            while (en.MoveNext()) list.Add(en.GetTextElement());
            return list.ToArray();
        }

        public static string ClipNick(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length <= NickMax) return s;      // 快路径：纯中英文时字符数即字数
            string[] e = NickElements(s);
            if (e.Length <= NickMax) return s;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < NickMax; i++) sb.Append(e[i]);
            return sb.ToString();
        }

        // 按当前可用宽度显示：放不下时尾部加 "..."，宽度拉大则自动多显示几个字
        public static string FitNick(string full, Font font, int width)
        {
            if (string.IsNullOrEmpty(full)) return "";
            if (width <= Dpi.S(8) || font == null) return "";
            TextFormatFlags fl = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            if (TextRenderer.MeasureText(full, font, new Size(int.MaxValue, int.MaxValue), fl).Width <= width) return full;
            string[] e = NickElements(full);
            if (e.Length == 0) return "";
            string dots = "...";
            int dw = TextRenderer.MeasureText(dots, font, new Size(int.MaxValue, int.MaxValue), fl).Width;
            if (dw >= width) return dots;
            StringBuilder sb = new StringBuilder();
            int fit = 0;
            for (int i = 0; i < e.Length; i++)
            {
                sb.Append(e[i]);
                if (TextRenderer.MeasureText(sb.ToString(), font, new Size(int.MaxValue, int.MaxValue), fl).Width + dw > width) break;
                fit = i + 1;
            }
            if (fit <= 0) return dots;
            sb.Length = 0;
            for (int i = 0; i < fit; i++) sb.Append(e[i]);
            return sb.ToString() + dots;
        }

        // 输入框实时限制到 15 个字（保留光标位置，超出部分直接不接收）
        public static void HookNickBox(TextBox t)
        {
            t.MaxLength = 64;
            t.TextChanged += delegate
            {
                string raw = t.Text;
                string[] e = NickElements(raw);
                if (e.Length <= NickMax) return;
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < NickMax; i++) sb.Append(e[i]);
                int caret = t.SelectionStart;
                t.Text = sb.ToString();
                t.SelectionStart = Math.Min(caret, t.Text.Length);
            };
        }

        // 当前生效的季节穿搭：未手动选择时跟随当前季节
        public static string FigureOutfitKey()
        {
            return FigureArt.OutfitOf(AppData.CsFigureOutfit);
        }

        public static bool IsAutoFigureOutfit()
        {
            return !FigureArt.IsOutfitKey(AppData.CsFigureOutfit);
        }

        // 设置自己的个人形象性别（男 / 女）：资料弹窗与偏好设置共用同一份配置，任一处理即生效
        public static void SetSelfFigure(bool female)
        {
            AppData.CsAvatarGender = female ? "female" : "male";
            AppData.CsFigureSet = true;
            AppData.CsFigure = "";
            AppData.SaveSettings();
            RefreshFigureEverywhere();
        }

        // 季节穿搭：spring / summer / autumn / winter（个人版仅限内置四季，不再支持自定义图片）
        public static void SetSelfFigureOutfit(string outfit)
        {
            if (!FigureArt.IsOutfitKey(outfit)) return;
            AppData.CsFigureOutfit = outfit;
            AppData.CsFigureSet = true;
            AppData.CsFigure = "";
            AppData.SaveSettings();
            RefreshFigureEverywhere();
        }

        // 恢复默认：跟随当前季节穿搭
        public static void ResetSelfFigureOutfit()
        {
            AppData.CsFigureOutfit = "";
            AppData.CsFigureSet = true;
            AppData.SaveSettings();
            RefreshFigureEverywhere();
        }

        static void RefreshFigureEverywhere()
        {
            try { CsService.Reannounce(); } catch { }
            try { CsIpmsg.ReannounceInfo(); } catch { }
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    CsProfileForm pf = f as CsProfileForm;
                    if (pf != null && !pf.IsDisposed) pf.RefreshFigure();
                    SettingsForm sf = f as SettingsForm;
                    if (sf != null && !sf.IsDisposed) sf.RefreshFigure();
                    CsMainForm mf = f as CsMainForm;
                    if (mf != null && !mf.IsDisposed) mf.RefreshHeader();
                    CsChatForm cf = f as CsChatForm;
                    if (cf != null && !cf.IsDisposed) cf.RefreshSelfFigure();
                }
            }
            catch { }
        }

        // 切换默认形象（男 / 女）：自己写全局设置，对端写好友记录，重新打开的资料 / 聊天窗同步刷新
        public static void SwitchFigure(string uid, bool female)
        {
            string key = female ? "female" : "male";
            if (string.IsNullOrEmpty(uid) || uid == "self" || uid == CsNet.Uid())
            {
                SetSelfFigure(female);
                return;
            }
            else
            {
                CsPeer p = null;
                lock (CsStore.Peers) { CsStore.Peers.TryGetValue(uid, out p); }
                if (p != null)
                {
                    p.AvatarKey = key;
                    CsStore.SavePeers();
                }
                else FigureArt.Overrides[uid] = female;
            }
            ChuanShu.RefreshProfile();
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    CsMainForm mf = f as CsMainForm;
                    if (mf != null && !mf.IsDisposed) mf.RefreshHeader();
                    CsProfileForm pf = f as CsProfileForm;
                    if (pf != null && !pf.IsDisposed) pf.RefreshAvatar();
                }
            }
            catch { }
        }

        // 标签用「完整文字 + AutoEllipsis」显示；返回真实可见文字宽度，便于把等级徽章紧跟在昵称后面
        public static int NickTextWidth(Label lab)
        {
            if (lab == null || string.IsNullOrEmpty(lab.Text)) return 0;
            int full = TextRenderer.MeasureText(lab.Text, lab.Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            return Math.Min(lab.ClientSize.Width, full);
        }

        public static string FormatSize(long n)
        {
            if (n <= 0) return "0 B";
            string[] u = { "B", "KB", "MB", "GB" }; double v = n; int i = 0;
            while (v >= 1024 && i < 3) { v /= 1024; i++; }
            return v.ToString("0.##") + " " + u[i];
        }

        public static Bitmap Avatar(string name, string avatarFile, int size)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                // 自定义头像
                if (!string.IsNullOrEmpty(avatarFile) && File.Exists(avatarFile))
                {
                    try
                    {
                        using (Image img = Image.FromFile(avatarFile))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(img, 0, 0, size, size);
                        }
                        return bmp;
                    }
                    catch { }
                }
                // 未设置个人形象：默认男 / 女动画形象的静态帧，不再显示文字或首字母
                FigureArt.Draw(g, new Rectangle(0, 0, size, size),
                    FigureArt.FemaleOf("default", name), 0, false);
            }
            return bmp;
        }

        // 本机头像渲染：优先内置头像键（现代 / 三十六计 / 系统头像），其次自定义图片，最后默认首字圆底
        public static Bitmap AvatarByKey(string name, string avatarFile, string avatarKey, int size)
        {
            int si = SgjArt.IndexOf(avatarKey);
            if (si >= 0) return SgjArt.Get(si, size);
            int ci = SysArt.IndexOf(avatarKey);
            if (ci >= 0) return SysArt.Get(ci, size);
            int zi = ZodiacArt.IndexOf(avatarKey);
            if (zi >= 0) return ZodiacArt.Get(zi, size);
            int kn = ConstArt.IndexOf(avatarKey);
            if (kn >= 0) return ConstArt.Get(kn, size);
            int bi = AvatarArt.IndexOf(avatarKey);
            if (bi >= 0) return AvatarArt.Get(bi, size);
            return Avatar(name, avatarFile, size);
        }

        // 本机头像缩略图（base64 PNG，随消息/发现包带给对端）；内置头像同样渲染后下发
        public static string SelfAvatarData()
        {
            try
            {
                Image img = null;
                int si = SgjArt.IndexOf(AppData.CsAvatarKey);
                int ci = SysArt.IndexOf(AppData.CsAvatarKey);
                int zi = ZodiacArt.IndexOf(AppData.CsAvatarKey);
                int kn = ConstArt.IndexOf(AppData.CsAvatarKey);
                int bi = AvatarArt.IndexOf(AppData.CsAvatarKey);
                if (si >= 0) img = SgjArt.Get(si, 40);
                else if (ci >= 0) img = SysArt.Get(ci, 40);
                else if (zi >= 0) img = ZodiacArt.Get(zi, 40);
                else if (kn >= 0) img = ConstArt.Get(kn, 40);
                else if (bi >= 0) img = AvatarArt.Get(bi, 40);
                else if (!string.IsNullOrEmpty(AppData.CsAvatar) && File.Exists(AppData.CsAvatar))
                    img = Image.FromFile(AppData.CsAvatar);
                if (img == null) return "";
                using (img)
                using (Bitmap bmp = new Bitmap(40, 40))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img, 0, 0, 40, 40);
                    }
                    using (MemoryStream ms = new MemoryStream())
                    {
                        bmp.Save(ms, ImageFormat.Png);
                        return Convert.ToBase64String(ms.ToArray());
                    }
                }
            }
            catch { return ""; }
        }

        // 个人形象已改为内置四季穿搭，不再上传/广播自定义图片
        public static string SelfFigureData()
        {
            return "";
        }

        // 用对端传来的头像数据解码绘制；无数据时回退内置头像键或默认首字圆底
        public static Bitmap Avatar(string name, string avatarFile, string avatarData, int size)
        {
            return Avatar(name, avatarFile, avatarData, "", size);
        }

        public static Bitmap Avatar(string name, string avatarFile, string avatarData, string avatarKey, int size)
        {
            if (!string.IsNullOrEmpty(avatarData))
            {
                try
                {
                    byte[] raw = Convert.FromBase64String(avatarData);
                    using (MemoryStream ms = new MemoryStream(raw))
                    using (Image img = Image.FromStream(ms))
                    {
                        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(img, 0, 0, size, size);
                        }
                        return bmp;
                    }
                }
                catch { }
            }
            int si = SgjArt.IndexOf(avatarKey);
            if (si >= 0) return SgjArt.Get(si, size);
            int ci = SysArt.IndexOf(avatarKey);
            if (ci >= 0) return SysArt.Get(ci, size);
            int zi = ZodiacArt.IndexOf(avatarKey);
            if (zi >= 0) return ZodiacArt.Get(zi, size);
            int kn = ConstArt.IndexOf(avatarKey);
            if (kn >= 0) return ConstArt.Get(kn, size);
            int bi = AvatarArt.IndexOf(avatarKey);
            if (bi >= 0) return AvatarArt.Get(bi, size);
            return Avatar(name, avatarFile, size);
        }

        // 标题栏/任务栏统一使用格格坞 logo。
        // 旧实现用 ShowIcon=false + WM_SETICON 清空来“隐藏标题图标”：但句柄创建后 ShowIcon 不生效，
        // 清空图标反而回退成系统默认方块图标（发起群聊、相册、文件等弹窗都中招，主窗任务栏图标也被它清掉）。
        // 方法名保留兼容各调用点，内部改为直接设成 app logo。
        public static void HideTitleIcon(Form f)
        {
            try { f.Icon = Ui.AppIcon(); } catch { }
        }

        public static Button ToolBtn(string text, int x, int y, int w, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.ForeColor = FQ.Text; b.BackColor = FQ.White;
            b.FlatAppearance.BorderColor = FQ.Border;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = FQ.Head;
            b.SetBounds(x, y, w, Dpi.S(30));
            b.Click += onClick;
            return b;
        }
    }

    // ===================== 门面：生命周期与窗口 =====================
    static class ChuanShu
    {
        static CsMainForm main;
        public static Form UiOwner { get { return (main != null && !main.IsDisposed) ? (Form)main : null; } }
        static Dictionary<string, CsChatForm> chats = new Dictionary<string, CsChatForm>();
        static Dictionary<string, int> unread = new Dictionary<string, int>();
        static bool hooked;

        public static int UnreadOf(string conv)
        {
            lock (unread) { int n; return unread.TryGetValue(conv, out n) ? n : 0; }
        }

        // 所有会话未读之和，供托盘角标显示（自测#18）
        public static int TotalUnread()
        {
            int sum = 0;
            lock (unread) foreach (int n in unread.Values) sum += n;
            return sum;
        }

        public static void ClearUnread(string conv)
        {
            lock (unread) { unread.Remove(conv); }
            if (main != null && !main.IsDisposed) main.RefreshContacts();
        }

        static void BumpUnread(string conv)
        {
            lock (unread) { int n; unread.TryGetValue(conv, out n); unread[conv] = n + 1; }
        }

        public static void EnsureStarted()
        {
            if (!AppData.CsEnabled) return;
            if (!CsService.Running) CsService.Start();
            if (!hooked)
            {
                hooked = true;
                CsService.OnMessage += delegate(CsMessage m)
                {
                    try
                    {
                        if (m.From != CsNet.Uid() && m.Type != "Recall" && m.Type != "ReadAck" && m.Type != "Sys")
                        {
                            // B：群消息提示音策略（仅@我 / 每条 / 关）；私聊仍按 CsSound
                            bool play = AppData.CsSound;
                            if (m.Type == "Group")
                            {
                                string gs = AppData.CsGroupSound ?? "mention";
                                if (gs == "off") play = false;
                                else if (gs == "mention" && !CsService.MentionsMe(m.Text)) play = false;
                            }
                            if (play) CsSound.Play(AppData.CsSoundKey);
                        }
                        // 群聊里 @ 到我：即使没开窗口也弹气泡提醒
                        if (m.Type == "Group" && m.From != CsNet.Uid() && CsService.MentionsMe(m.Text))
                        {
                            CsPeer mp;
                            string mwho = (CsStore.Peers.TryGetValue(m.From, out mp) && !string.IsNullOrEmpty(mp.Name)) ? mp.Name
                                : (!string.IsNullOrEmpty(m.Name) ? m.Name : "好友");
                            string mtxt = (m.Text ?? "").Replace('\r', ' ').Replace('\n', ' ');
                            if (mtxt.Length > 60) mtxt = mtxt.Substring(0, 60) + "…";
                            CsService.CompatNotify(I18n.F("csMentionNotify", mwho, mtxt));
                        }
                        // 路由到对应聊天窗
                        string conv = !string.IsNullOrEmpty(m.Group) ? m.Group : (m.To == CsNet.Uid() ? m.From : m.To);
                        if (conv == CsNet.Uid()) conv = "self";
                        CsChatForm f;
                        if (chats.TryGetValue(conv, out f) && f != null && !f.IsDisposed)
                            f.BeginInvoke((MethodInvoker)delegate { f.Incoming(m); });
                        else
                        {
                            // 没开窗的消息累计未读，主窗列表右上角显示
                            if (m.From != CsNet.Uid() && m.Type != "FileDone" && m.Type != "Recall" && m.Type != "ReadAck" && m.Type != "Sys") BumpUnread(conv);
                            bool real = m.From != CsNet.Uid()
                                && (m.Type == "Chat" || m.Type == "Group" || m.Type == "FileOffer" || m.Type == "FileDone");
                            string amode = AppData.CsArriveMode ?? "flash";
                            bool mention = m.Type == "Group" && CsService.MentionsMe(m.Text);
                            bool openable = m.Type == "Chat" || (m.Type == "Group" && mention) || m.Type == "FileOffer";
                            if (real && amode == "popup" && openable)
                            {
                                OpenChat(conv);   // A：自动弹出会话窗
                            }
                            else
                            {
                                // 桌面气泡：silent 模式不发；停留时间由「信息提示停留时间」控制
                                if (real && amode != "silent" && AppData.CsNotify)
                                {
                                    CsPeer pp;
                                    string who = (CsStore.Peers.TryGetValue(m.From, out pp) && !string.IsNullOrEmpty(pp.Name)) ? pp.Name
                                        : (!string.IsNullOrEmpty(m.Name) ? m.Name : "好友");
                                    string body = (m.Type == "FileOffer" || m.Type == "FileDone") ? "[文件] " + m.FileName : m.Text;
                                    if (body == null) body = "";
                                    body = body.Replace('\r', ' ').Replace('\n', ' ');
                                    if (body.Length > 70) body = body.Substring(0, 70) + "…";
                                    CsService.CompatNotify(who + "：" + body);
                                }
                                if (real && amode == "flash") FlashConv(conv);   // A：任务栏闪烁，不抢焦点
                            }
                            if (main != null && !main.IsDisposed)
                                main.BeginInvoke((MethodInvoker)main.RefreshContacts);
                        }
                    }
                    catch { }
                };
                CsService.OnFileOffer += delegate(CsMessage m)
                {
                    try
                    {
                        Form ui = (main != null && !main.IsDisposed) ? main : null;
                        MethodInvoker act = delegate
                        {
                            string who = m.Name.Length > 0 ? m.Name : CsUi.PeerNameOf(m.From);
                            string msg = who + " 发来文件：\n" + m.FileName + "（" + CsUi.FormatSize(m.FileSize) + "）\n是否接收？";
                            DialogResult r = MsgBox.Show(ui, msg, "接收文件", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                            CsService.RespondFileOffer(m, r == DialogResult.Yes);
                        };
                        if (ui != null && !ui.IsDisposed) ui.BeginInvoke(act);
                        else act();
                    }
                    catch { }
                };
                CsService.OnPeersChanged += delegate
                {
                    try { if (main != null && !main.IsDisposed) main.BeginInvoke((MethodInvoker)main.RefreshContacts); } catch { }
                };
            }
        }

        public static void Open()
        {
            EnsureStarted();
            if (main == null || main.IsDisposed) { main = new CsMainForm(); }
            main.Show();
            main.WindowState = FormWindowState.Normal;
            main.BringToFront();
            main.Activate();
            CsShellMenu.Sync(true);
        }

        // E：全局热键切换传书主窗显示 / 隐藏
        public static void ToggleMain()
        {
            try
            {
                if (main == null || main.IsDisposed) { Open(); return; }
                if (main.Visible) main.Hide();
                else { main.Show(); main.WindowState = FormWindowState.Normal; main.BringToFront(); main.Activate(); }
            }
            catch { }
        }

        // A：任务栏闪烁（不抢焦点）—— FlashWindowEx，直到窗口进入前台自动停
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool FlashWindowEx(ref FLASHWINFO pwfi);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }

        static void Flash(IntPtr h)
        {
            if (h == IntPtr.Zero) return;
            try
            {
                FLASHWINFO fi = new FLASHWINFO();
                fi.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(FLASHWINFO));
                fi.hwnd = h; fi.dwFlags = 3 | 12; fi.uCount = 0; fi.dwTimeout = 0;   // ALL | TIMERNOFG
                FlashWindowEx(ref fi);
            }
            catch { }
        }

        static void FlashConv(string conv)
        {
            try
            {
                CsChatForm cf;
                if (chats.TryGetValue(conv, out cf) && cf != null && !cf.IsDisposed && cf.IsHandleCreated) { Flash(cf.Handle); return; }
                if (main != null && !main.IsDisposed && main.IsHandleCreated) Flash(main.Handle);
            }
            catch { }
        }

        public static void OpenChat(string conv)
        {
            EnsureStarted();
            if (conv == CsNet.Uid()) conv = "self";
            ClearUnread(conv);
            CsChatForm f;
            if (chats.TryGetValue(conv, out f) && f != null && !f.IsDisposed)
            {
                f.Show(); f.BringToFront(); f.Activate();
                return;
            }
            f = new CsChatForm(conv);
            chats[conv] = f;
            f.FormClosed += delegate { chats.Remove(conv); };
            f.Show();
        }

        // 聊天窗口内就地切换会话后，把「会话 -> 窗口」映射从旧会话改到新会话，
        // 否则新会话的入站消息会另开一个窗口、旧会话的消息会画到切换后的窗口里
        public static void RebindChat(CsChatForm f, string from, string to)
        {
            if (f == null || string.IsNullOrEmpty(to) || from == to) return;
            CsChatForm other;
            if (chats.TryGetValue(to, out other) && other != null && other != f && !other.IsDisposed)
            {
                chats.Remove(to);
                try { other.Close(); } catch { }
            }
            CsChatForm cur;
            if (chats.TryGetValue(from, out cur) && cur == f) chats.Remove(from);
            chats[to] = f;
            // 关闭时按切换后的会话键移除（原来的 FormClosed 只认创建时的会话）
            f.FormClosed += delegate { chats.Remove(to); };
        }

        public static void OpenSettings()
        {
            EnsureStarted();
            // 传书配置并入主程序偏好设置的「格格传书」页签，不再弹独立面板
            if (TrayApp.Current != null) TrayApp.Current.OpenSettings("chuanshu");
        }

        static CsProfileForm profileForm;
        static CsFriendManagerForm friendManagerForm;
        static CsWebInboxForm webInboxForm;

        // 手机收件箱：局域网网页收文字/文件到「我的设备」会话
        public static void OpenWebInbox()
        {
            EnsureStarted();
            if (webInboxForm == null || webInboxForm.IsDisposed) webInboxForm = new CsWebInboxForm();
            webInboxForm.Show();
            webInboxForm.Activate();
        }

        // 好友管理器：分组、备注和批量移动，QQ 式独立窗口
        // 托盘扩展入口·截图：交给当前打开的聊天窗抓屏发图；没有会话就打开传书主窗
        public static void QuickCapture()
        {
            EnsureStarted();
            foreach (CsChatForm f in chats.Values)
            {
                if (f != null && !f.IsDisposed)
                {
                    f.Show(); f.BringToFront(); f.Activate();
                    f.CaptureScreen();
                    return;
                }
            }
            Open();
        }

        // 托盘扩展入口·闪传：打开传书主窗，从联系人双击进入会话即可发文件
        public static void QuickFlash()
        {
            Open();
        }

        public static void OpenFriendManager()
        {
            EnsureStarted();
            if (friendManagerForm != null && !friendManagerForm.IsDisposed)
            {
                friendManagerForm.Reload();
                friendManagerForm.Show();
                friendManagerForm.BringToFront();
                friendManagerForm.Activate();
                return;
            }
            friendManagerForm = new CsFriendManagerForm();
            friendManagerForm.FormClosed += delegate { friendManagerForm = null; };
            friendManagerForm.Show();
            friendManagerForm.BringToFront();
        }

        // 我的资料：QQ 式独立弹窗；昵称/头像/签名/状态可改，等级只读
        public static void OpenProfile()
        {
            EnsureStarted();
            if (profileForm != null && !profileForm.IsDisposed)
            {
                profileForm.Show();
                profileForm.BringToFront();
                profileForm.Activate();
                return;
            }
            profileForm = new CsProfileForm();
            profileForm.FormClosed += delegate { profileForm = null; };
            profileForm.Show();
            profileForm.BringToFront();
        }

        // 远程协助状态提示：有对应聊天窗就写进去，没有就安静处理，不弹模态框
        public static void NotifyRemote(string uid, string text)
        {
            CsChatForm f;
            if (!string.IsNullOrEmpty(uid) && chats.TryGetValue(uid, out f) && f != null && !f.IsDisposed)
            {
                f.SystemNote(text);
            }
        }

        public static string CsNetLocalIp()
        {
            string[] ips = CsNet.LocalIps();
            return ips.Length > 0 ? ips[0] : "127.0.0.1";
        }

        public static void SetStatus(string s)
        {
            AppData.CsAutoAway = false;   // 任何手动选择都视为用户意图，空闲检测不再自动改回
            AppData.CsStatus = s;
            AppData.SaveSettings();
            try { CsService.Reannounce(); } catch { }
            RefreshStatusUi();
        }

        // 状态变化后刷新主窗列表与资料页头部（后台线程调用时切回 UI 线程）
        public static void NotifyStatusChanged()
        {
            if (main != null && !main.IsDisposed && main.IsHandleCreated)
            {
                if (main.InvokeRequired)
                {
                    try { main.BeginInvoke((MethodInvoker)delegate { RefreshStatusUi(); }); } catch { }
                    return;
                }
            }
            RefreshStatusUi();
        }

        static void RefreshStatusUi()
        {
            try { RefreshProfile(); } catch { }
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    CsProfileForm p = f as CsProfileForm;
                    if (p != null && !p.IsDisposed) p.RefreshHeader();
                }
            }
            catch { }
        }

        // 资料页修改后同步主窗和已打开的聊天窗
        public static void RefreshProfile()
        {
            try { if (main != null && !main.IsDisposed) main.RefreshContacts(); } catch { }
            try
            {
                foreach (CsChatForm f in chats.Values)
                    if (f != null && !f.IsDisposed) f.RefreshPeerInfo();
            }
            catch { }
        }

        // 偏好设置改了组件显隐 / 待办变化后，刷新传书左栏组件抽屉
        public static void RefreshWidgets()
        {
            try { if (main != null && !main.IsDisposed) main.UpdateRailWidgets(); } catch { }
        }

        // 资料弹窗改动联系方式后，同步偏好设置里已打开的「兼容与高级设置 · 个人资料」
        public static void SyncSettingsContacts()
        {
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    CsCompatForm c = f as CsCompatForm;
                    if (c != null && !c.IsDisposed) c.RefreshContacts();
                }
            }
            catch { }
        }

        // 偏好设置面板应用后，同步刷新已打开的「我的资料」弹窗
        public static void SyncProfileContacts()
        {
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    CsProfileForm p = f as CsProfileForm;
                    if (p != null && !p.IsDisposed) p.RefreshContacts();
                }
            }
            catch { }
        }

        // 切换语言后重建传书主窗，让标题 / 搜索提示 / 右键菜单全部跟随语言
        public static void RefreshLang()
        {
            try
            {
                if (main != null && !main.IsDisposed)
                {
                    bool vis = main.Visible;
                    main.Close();
                    main.Dispose();
                    main = null;
                    if (vis) Open();
                }
            }
            catch { }
        }

        // 切换聊天皮肤：已打开的窗户同步换色
        public static void ApplySkin()
        {
            FQ.ApplySkin();
            try
            {
                foreach (Form f in Application.OpenForms)
                {
                    CsMainForm m = f as CsMainForm;
                    if (m != null) m.RefreshSkin();
                    CsChatForm c = f as CsChatForm;
                    if (c != null) c.RefreshSkin();
                }
            }
            catch { }
        }

        public static List<string> RecentConvs() { return CsStore.Recent; }

        public static string ConvName(string conv)
        {
            if (conv.StartsWith("g_"))
            {
                CsGroup g;
                if (CsStore.Groups.TryGetValue(conv, out g)) return g.Name;
                return conv;
            }
            CsPeer p;
            lock (CsStore.Peers) { if (CsStore.Peers.TryGetValue(conv, out p)) return p.Name; }
            return conv;
        }

        public static void Broadcast(string text) { CsService.SendBroadcast(text); }

        public static void SetEnabled(bool on)
        {
            AppData.CsEnabled = on;
            if (on) { EnsureStarted(); }
            else { CsService.Stop(); }
            CsShellMenu.Sync(on && IsPanelOpen());
        }

        // 托盘开关用：后台服务是否正在运行
        public static bool IsRunning() { return CsService.Running; }

        // 托盘开关文案用：好友面板（主窗）是否正打开着
        public static bool IsPanelOpen()
        {
            return main != null && !main.IsDisposed && main.Visible;
        }

        // 仅关闭传书窗口并停止传书后台服务，不退出整个程序
        public static void ExitCs()
        {
            try { if (main != null && !main.IsDisposed) main.Close(); } catch { }
            foreach (KeyValuePair<string, CsChatForm> kv in chats)
            {
                try { if (kv.Value != null && !kv.Value.IsDisposed) kv.Value.Close(); } catch { }
            }
            chats.Clear();
            try { CsService.Stop(); } catch { }
            CsShellMenu.Sync(false);
        }

        // 选择好友后把文件/文件夹发出去（桌面格子右键、资源管理器右键共用）
        public static void SendPathsInteractive(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;
            if (!AppData.CsEnabled) return;
            EnsureStarted();
            using (CsGroupPicker dlg = new CsGroupPicker("", true))
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                foreach (string uid in dlg.Selected)
                    foreach (string p in paths)
                        try { CsService.SendFile(uid, p); } catch { }
            }
        }

        // 资源管理器右键菜单唤起：选择好友后把文件/文件夹发出去
        public static void SendFromShell(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;
            if (!AppData.CsEnabled) return;
            EnsureStarted();
            using (CsGroupPicker dlg = new CsGroupPicker("", true))
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                foreach (string uid in dlg.Selected)
                    foreach (string p in paths)
                        try { CsService.SendFile(uid, p); } catch { }
            }
            if (main != null && !main.IsDisposed) { main.Show(); main.BringToFront(); }
        }
    }

    // 资源管理器右键「发送到格格传书好友」：仅在传书面板打开时注册，关闭/退出时卸载
    static class CsShellMenu
    {
        const string Verb = "GeGeWuSendCs";
        const string FileKey = @"Software\Classes\*\shell\" + Verb;
        const string DirKey = @"Software\Classes\Directory\shell\" + Verb;
        public const string EventName = "GeGeWu_CsSend_Event";
        const string QMutex = "GeGeWu_CsSend_QueueMutex";

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);

        public static string QueueFile
        {
            get { return Path.Combine(Path.GetTempPath(), "gegewu_cssend.queue"); }
        }

        static int lastState = -1;
        public static void Sync(bool on)
        {
            int v = on ? 1 : 0;
            if (lastState == v) return;   // 托盘 Opening 会频繁调用，避免反复写注册表
            lastState = v;
            try { if (on) Register(); else Unregister(); } catch { }
        }

        static void NotifyShell()
        {
            try { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); } catch { }  // SHCNE_ASSOCCHANGED
        }

        static void Register()
        {
            string exe = Application.ExecutablePath;
            Write(FileKey, exe);
            Write(DirKey, exe);
            NotifyShell();
        }

        static void Write(string key, string exe)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(key))
            {
                if (k == null) return;
                k.SetValue("", I18n.T("csShellSend"));
                k.SetValue("Icon", "\"" + exe + "\",0");
                using (RegistryKey c = k.CreateSubKey("command"))
                    if (c != null) c.SetValue("", "\"" + exe + "\" --cssend \"%1\"");
            }
        }

        public static void Unregister()
        {
            bool existed = false;
            try
            {
                using (RegistryKey a = Registry.CurrentUser.OpenSubKey(FileKey))
                using (RegistryKey b = Registry.CurrentUser.OpenSubKey(DirKey))
                    existed = a != null || b != null;
            }
            catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(FileKey); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(DirKey); } catch { }
            if (existed) NotifyShell();   // 只在实际删掉菜单时刷新外壳，避免每次启动都闪桌面
        }

        // 第二实例：路径追加到交接文件，再唤醒主实例（多选文件时由多个短命进程汇总）
        public static void QueuePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            bool owned = false;
            Mutex m = new Mutex(false, QMutex);
            try
            {
                try { owned = m.WaitOne(1500); } catch { }
                File.AppendAllText(QueueFile, path + "\r\n");
            }
            catch { }
            finally
            {
                if (owned) m.ReleaseMutex();
                m.Close();
            }
            try
            {
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting(EventName)) ev.Set();
            }
            catch { }
        }

        // 主实例：取出并清空待发送队列，过滤掉已不存在的路径
        public static string[] Drain()
        {
            string[] lines = new string[0];
            bool owned = false;
            Mutex m = new Mutex(false, QMutex);
            try
            {
                try { owned = m.WaitOne(1500); } catch { }
                if (!File.Exists(QueueFile)) return new string[0];
                try { lines = File.ReadAllLines(QueueFile); } catch { return new string[0]; }
                try { File.Delete(QueueFile); } catch { }
            }
            finally
            {
                if (owned) m.ReleaseMutex();
                m.Close();
            }
            List<string> paths = new List<string>();
            foreach (string s in lines)
            {
                string p = s.Trim();
                if (p.Length == 0 || paths.Contains(p)) continue;
                if (File.Exists(p) || Directory.Exists(p)) paths.Add(p);
            }
            return paths.ToArray();
        }
    }

    // ===================== 好友列表主窗 =====================
    // 统一浅色蓝调配色（与主程序 Theme 一致，传书仅局域网使用）
    // 传书新手引导：首次打开传书弹一次，4 步（资料 / 发现 / 兼容 / 顺手），可跳过
    class CsOnboardForm : Form
    {
        int step = 0;
        const int Steps = 4;
        Panel head, left, right, foot;
        Label stepTag, dots;
        Button prevBtn, nextBtn, skipBtn;
        FigureTile[] seasonTiles = new FigureTile[4];   // 第 1 步个人形象：春夏秋冬穿搭卡片
        FigurePick genderPick;
        bool en = AppData.Lang == "en";

        public CsOnboardForm()
        {
            Text = en ? "Chuanshu · Quick Start" : "传书 · 新手引导";
            Icon = Ui.AppIcon();
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Dpi.S(860), Dpi.S(500));
            BackColor = FQ.Body; ForeColor = FQ.Text;
            Font = new Font("Microsoft YaHei", 9.5f);

            head = new Panel(); head.Height = Dpi.S(56); head.BackColor = FQ.Head;
            head.Paint += delegate(object s, PaintEventArgs e) { using (Pen p = new Pen(FQ.Border)) e.Graphics.DrawLine(p, 0, head.Height - 1, head.Width, head.Height - 1); };
            Label title = new Label();
            title.Text = en ? "Welcome to Chuanshu" : "欢迎使用格格传书";
            title.Font = new Font("Microsoft YaHei", 13f, FontStyle.Bold);
            title.ForeColor = FQ.Text; title.AutoSize = true; title.BackColor = Color.Transparent;
            title.Location = new Point(Dpi.S(20), Dpi.S(16));
            head.Controls.Add(title);
            stepTag = new Label();
            stepTag.ForeColor = FQ.Hint; stepTag.AutoSize = true; stepTag.BackColor = Color.Transparent;
            stepTag.Font = new Font("Microsoft YaHei", 9f);
            stepTag.Location = new Point(Dpi.S(680), Dpi.S(22));
            stepTag.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            head.Controls.Add(stepTag);
            Controls.Add(head);

            foot = new Panel(); foot.Height = Dpi.S(60); foot.BackColor = FQ.Head;
            foot.Paint += delegate(object s, PaintEventArgs e) { using (Pen p = new Pen(FQ.Border)) e.Graphics.DrawLine(p, 0, 0, foot.Width, 0); };
            dots = new Label(); dots.AutoSize = true; dots.BackColor = Color.Transparent; dots.ForeColor = FQ.Hint;
            dots.Font = new Font("Microsoft YaHei", 11f); dots.Location = new Point(Dpi.S(20), Dpi.S(22));
            foot.Controls.Add(dots);
            // 底部按钮靠右锚定：窗口加宽/缩放时保持右对齐，不与左侧页码圆点挤在一起
            skipBtn = Ui.ModernButton(en ? "Skip" : "跳过", false); skipBtn.SetBounds(Dpi.S(520), Dpi.S(15), Dpi.S(80), Dpi.S(32));
            skipBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            skipBtn.Click += delegate { Finish(); };
            prevBtn = Ui.ModernButton(en ? "Back" : "上一步", false); prevBtn.SetBounds(Dpi.S(620), Dpi.S(15), Dpi.S(96), Dpi.S(32));
            prevBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            prevBtn.Click += delegate { if (step > 0) { step--; RenderStep(); } };
            nextBtn = Ui.ModernButton(en ? "Next" : "下一步", true); nextBtn.SetBounds(Dpi.S(736), Dpi.S(15), Dpi.S(110), Dpi.S(32));
            nextBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            nextBtn.Click += delegate { if (step < Steps - 1) { step++; RenderStep(); } else Finish(); };
            foot.Controls.Add(skipBtn); foot.Controls.Add(prevBtn); foot.Controls.Add(nextBtn);
            Controls.Add(foot);

            // 四个面板统一用显式坐标定位（FixedDialog 尺寸固定，不缩放），
            // 避免 Dock 的 z-order 歧义导致 right 占满、left 覆盖表单或 head/foot 被挤到右侧。
            left = new Panel(); left.BackColor = FQ.Body; left.Padding = new Padding(Dpi.S(22));
            right = new Panel(); right.BackColor = FQ.Card;
            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(head);
            Controls.Add(foot);
            LayoutOnboard();

            RenderStep();
        }

        void LayoutOnboard()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            int hh = Dpi.S(56), fh = Dpi.S(60), lw = Dpi.S(260);
            head.SetBounds(0, 0, w, hh);
            foot.SetBounds(0, h - fh, w, fh);
            left.SetBounds(0, hh, lw, h - hh - fh);
            right.SetBounds(lw, hh, w - lw, h - hh - fh);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (head != null && right != null) LayoutOnboard();
        }

        Label Lbl(string text, int y, float size, bool bold, Color col)
        {
            Label l = new Label();
            l.Text = text; l.ForeColor = col; l.BackColor = Color.Transparent;
            l.Font = new Font("Microsoft YaHei", size, bold ? FontStyle.Bold : FontStyle.Regular);
            l.AutoSize = false; l.SetBounds(Dpi.S(22), Dpi.S(y), left.Width - Dpi.S(44), Dpi.S(200));
            return l;
        }

        void RenderStep()
        {
            stepTag.Text = (en ? "Step " : "第 ") + (step + 1) + (en ? " / " : " 步 / 共 ") + Steps + (en ? "" : " 步");
            dots.Text = "";
            for (int i = 0; i < Steps; i++) dots.Text += (i == step ? "● " : "○ ");
            prevBtn.Enabled = step > 0;
            nextBtn.Text = step == Steps - 1 ? (en ? "Done, open Chuanshu ✓" : "完成，打开传书 ✓") : (en ? "Next ›" : "下一步 ›");

            left.Controls.Clear(); right.Controls.Clear();
            seasonTiles = new FigureTile[4]; genderPick = null;   // 旧卡片已被移除，避免选中态刷到失效控件
            if (step == 0) StepProfile();
            else if (step == 1) StepDiscover();
            else if (step == 2) StepCompat();
            else StepOrganize();
        }

        void StepProfile()
        {
            left.Controls.Add(Lbl(en ? "Step 1 · Be recognizable" : "第 1 步 · 让同事认出你", 20, 14f, true, FQ.Text));
            left.Controls.Add(Lbl(en
                ? "Your avatar and nickname show in everyone's list. Fill them in so people know who is messaging.\n\nThe level badge is worn automatically by days of use — nothing to set."
                : "你的头像和昵称会出现在每台同事的传书列表里。填清楚，别人才知道是谁在发消息。\n\n等级徽章按使用天数自动佩戴，无需设置。", 56, 10f, false, FQ.Hint));

            int y = 16;
            right.Controls.Add(Fld(en ? "昵称 Nickname" : "昵称", y));
            TextBox nick = Box(y); nick.Text = AppData.CsNick;
            nick.Leave += delegate { AppData.CsNick = CsUi.ClipNick(nick.Text.Trim()); nick.Text = AppData.CsNick; Save(); ChuanShu.RefreshProfile(); };
            y += 44;
            right.Controls.Add(Fld(en ? "状态 Status" : "状态", y));
            ComboBox st = new ComboBox(); st.DropDownStyle = ComboBoxStyle.DropDownList; st.FlatStyle = FlatStyle.Flat;
            st.BackColor = FQ.White; st.ForeColor = FQ.Text;
            string[] sKeys = { "online", "away", "busy", "dnd", "invisible" };
            string[] sNames = { en ? "Online" : "在线", en ? "Away" : "离开", en ? "Busy" : "忙碌", en ? "DND" : "勿扰", en ? "Invisible" : "隐身" };
            foreach (string n in sNames) st.Items.Add(n);
            int si = Array.IndexOf(sKeys, AppData.CsStatus); st.SelectedIndex = si < 0 ? 0 : si;
            st.SetBounds(Dpi.S(120), Dpi.S(y - 4), Dpi.S(180), Dpi.S(26));
            st.SelectedIndexChanged += delegate { if (st.SelectedIndex >= 0) { AppData.CsAutoAway = false; ChuanShu.SetStatus(sKeys[st.SelectedIndex]); } };
            right.Controls.Add(st);
            y += 44;
            right.Controls.Add(Fld(en ? "签名 Status note" : "个性签名", y));
            TextBox sign = Box(y); sign.Multiline = true; sign.Height = Dpi.S(56); sign.MaxLength = 150;
            sign.Text = AppData.CsSign ?? ""; sign.SetBounds(Dpi.S(120), Dpi.S(y - 4), Dpi.S(360), Dpi.S(56));
            sign.Leave += delegate { AppData.CsSign = sign.Text.Trim(); Save(); ChuanShu.RefreshProfile(); };
            y += 68;
            right.Controls.Add(Fld(en ? "形象 Figure" : "个人形象", y));
            // 个人形象：内置四季穿搭点选（禁止自定义图片），上方切换男女
            genderPick = new FigurePick();
            genderPick.Female = AppData.CsAvatarGender == "female";
            genderPick.SetBounds(Dpi.S(466), Dpi.S(y), Dpi.S(112), Dpi.S(24));
            genderPick.Font = new Font("Microsoft YaHei", 8.5f);
            genderPick.Changed += delegate { CsUi.SetSelfFigure(genderPick.Female); Save(); ChuanShu.RefreshProfile(); RefreshFigureTiles(); };
            right.Controls.Add(genderPick);
            int fy = y + 30;
            for (int i = 0; i < 4; i++)
            {
                FigureTile tile = new FigureTile();
                tile.Outfit = FigureArt.Outfits[i];
                tile.Caption = I18n.T(FigureArt.OutfitNameKey(tile.Outfit));
                tile.SetBounds(Dpi.S(120 + i * 112), Dpi.S(fy), Dpi.S(106), Dpi.S(94));
                tile.Picked += delegate { CsUi.SetSelfFigureOutfit(tile.Outfit); Save(); ChuanShu.RefreshProfile(); RefreshFigureTiles(); };
                seasonTiles[i] = tile;
                right.Controls.Add(tile);
            }
            Label figHint = new Label();
            figHint.Text = I18n.T("csFigureSeasonHint");
            figHint.ForeColor = FQ.Hint; figHint.BackColor = Color.Transparent;
            figHint.Font = new Font("Microsoft YaHei", 8f);
            figHint.AutoEllipsis = true;
            figHint.SetBounds(Dpi.S(120), Dpi.S(fy + 98), Dpi.S(458), Dpi.S(20));
            right.Controls.Add(figHint);
            RefreshFigureTiles();
        }

        void RefreshFigureTiles()
        {
            string key = CsUi.FigureOutfitKey();
            bool female = AppData.CsAvatarGender == "female";
            if (genderPick != null) { genderPick.Female = female; genderPick.Invalidate(); }
            for (int i = 0; i < 4; i++)
            {
                FigureTile t = seasonTiles[i];
                if (t == null) continue;
                t.Female = female;
                t.Selected = t.Outfit == key;
                t.Invalidate();
            }
        }

        void StepDiscover()
        {
            left.Controls.Add(Lbl(en ? "Step 2 · Find each other" : "第 2 步 · 找到同事", 20, 14f, true, FQ.Text));
            left.Controls.Add(Lbl(en
                ? "On the same LAN, colleagues are discovered automatically — usually you don't need to set anything.\n\nOnly if you span multiple subnets (or can't find people) add a subnet here.\nNever goes online; LAN only."
                : "同一个局域网会自动发现同事，通常什么都不用设。\n\n只有跨多个网段、或搜不到人时，才在这里添加网段。\n全程不联网、只在局域网内。", 56, 10f, false, FQ.Hint));

            int y = 20;
            right.Controls.Add(Fld(en ? "本机 IP" : "本机 IP", y));
            TextBox ip = Box(y); ip.Text = ChuanShu.CsNetLocalIp() + (en ? " (auto)" : "（自动）"); ip.ReadOnly = true; ip.BackColor = FQ.Panel;
            y += 44;
            right.Controls.Add(Fld(en ? "Subnets" : "网段", y));
            TextBox sub = Box(y); sub.Text = AppData.CsSubnet ?? "";
            sub.SetBounds(Dpi.S(120), Dpi.S(y - 4), Dpi.S(300), Dpi.S(26));
            sub.Leave += delegate { AppData.CsSubnet = sub.Text.Trim(); Save(); };
            Button rescan = Ui.ModernButton(en ? "Rescan now" : "立即重新扫描", false); rescan.SetBounds(Dpi.S(120), Dpi.S(y + 34), Dpi.S(150), Dpi.S(32));
            rescan.Click += delegate { try { CsService.Rescan(); } catch { } };
            right.Controls.Add(rescan);
            y += 90;
            Label hint = new Label(); hint.AutoSize = false; hint.ForeColor = FQ.Hint; hint.BackColor = Color.Transparent;
            hint.SetBounds(Dpi.S(120), Dpi.S(y), Dpi.S(420), Dpi.S(80));
            hint.Text = en
                ? "Single subnet? Leave this blank and just click Next.\nPorts: UDP 2426 / TCP 2425 — allow them in the firewall on first run."
                : "只有一个网段的话，这里留空，直接下一步。\n端口：UDP 2426 / TCP 2425，首次运行请在防火墙放行。";
            right.Controls.Add(hint);
        }

        void StepCompat()
        {
            left.Controls.Add(Lbl(en ? "Step 3 · Talk to legacy tools" : "第 3 步 · 兼容老工具", 20, 14f, true, FQ.Text));
            left.Controls.Add(Lbl(en
                ? "If colleagues still use 内网通 / 飞秋, enable IPMsg compatibility to exchange messages and files.\n\nNote: 内网通 exclusively holds UDP 2425, so on the SAME PC the two can't both handshake — install the other client on a second device to test."
                : "单位里若有人用内网通/飞秋，可开启 IPMsg 兼容互发消息、传文件。\n\n注意：内网通会独占本机 UDP 2425，同一台电脑两者不能同时握手——请在第二台设备上运行内网通/飞秋来实测。", 56, 10f, false, FQ.Hint));

            int y = 24;
            CheckBox cb = new CheckBox();
            cb.Text = en ? "Enable 内网通 / 飞秋 compatibility" : "开启与内网通 / 飞秋 互通";
            cb.ForeColor = FQ.Text; cb.BackColor = Color.Transparent; cb.AutoSize = true;
            cb.Checked = AppData.CsCompatEnabled; cb.Location = new Point(Dpi.S(120), Dpi.S(y));
            cb.CheckedChanged += delegate { AppData.CsCompatEnabled = cb.Checked; Save(); };
            right.Controls.Add(cb);
            y += 40;
            Label port = new Label(); port.AutoSize = true; port.ForeColor = FQ.Hint; port.BackColor = Color.Transparent;
            port.Text = (en ? "Interop port: " : "互通端口：") + "2425";
            port.Location = new Point(Dpi.S(120), Dpi.S(y)); right.Controls.Add(port);
            y += 34;
            Label warn = new Label(); warn.AutoSize = false; warn.ForeColor = FQ.Accent; warn.BackColor = Color.Transparent;
            warn.SetBounds(Dpi.S(120), Dpi.S(y), Dpi.S(430), Dpi.S(90));
            warn.Text = en
                ? "If 2425 is taken, Chuanshu auto-falls back to a random port (unicast still works) and won't crash. You can change this later in Settings → Chuanshu → Advanced."
                : "若本机 2425 被占用，传书会自动降级为随机端口（仍可收单播），不会崩溃。此开关之后可在「偏好设置 → 格格传书 → 高级」里改。";
            right.Controls.Add(warn);
        }

        void StepOrganize()
        {
            left.Controls.Add(Lbl(en ? "Step 4 · Make it yours" : "第 4 步 · 用起来更顺手", 20, 14f, true, FQ.Text));
            left.Controls.Add(Lbl(en
                ? "Group friends; pin 📌 or mark special ⭐ (right-click a contact). Scan the QR in “My Device” to pass text/files between PC and phone. You can also pin desktop widgets."
                : "好友可分组；重要的右键设为「置顶 📌 / 特别关心 ⭐」。手机扫码进「我的设备」，文字/文件在电脑↔手机互传。桌面还能挂待办/天气/音乐组件。", 56, 10f, false, FQ.Hint));

            int y = 24;
            CheckBox cTodo = Chk(en ? "Todo widget" : "待办组件", AppData.EventsEnabled, y);
            cTodo.CheckedChanged += delegate { AppData.EventsEnabled = cTodo.Checked; Save(); try { if (TrayApp.Current != null) TrayApp.Current.RefreshEventEntry(); } catch { } };
            right.Controls.Add(cTodo); y += 40;
            CheckBox cWx = Chk(en ? "Weather widget" : "天气组件", AppData.ShowWeather, y);
            cWx.CheckedChanged += delegate { AppData.ShowWeather = cWx.Checked; Save(); try { if (TrayApp.Current != null) TrayApp.Current.RefreshWeatherEntry(); } catch { } };
            right.Controls.Add(cWx); y += 40;
            CheckBox cMus = Chk(en ? "Music widget" : "音乐组件", AppData.MusicEnabled, y);
            cMus.CheckedChanged += delegate { AppData.MusicEnabled = cMus.Checked; Save(); try { if (TrayApp.Current != null) TrayApp.Current.RefreshMusicEntry(); } catch { } };
            right.Controls.Add(cMus); y += 48;
            Label note = new Label(); note.AutoSize = false; note.ForeColor = FQ.Hint; note.BackColor = Color.Transparent;
            note.SetBounds(Dpi.S(24), Dpi.S(y), Dpi.S(430), Dpi.S(90));
            note.Text = en
                ? "All of this can be changed later in Settings → Chuanshu. Click Done to enter."
                : "以上都可之后在「偏好设置 → 格格传书」里改。点「完成」进入传书。";
            right.Controls.Add(note);
        }

        CheckBox Chk(string text, bool on, int y)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.ForeColor = FQ.Text; c.BackColor = Color.Transparent; c.AutoSize = true;
            c.Checked = on; c.Location = new Point(Dpi.S(24), Dpi.S(y));
            return c;
        }

        Label Fld(string text, int y)
        {
            Label l = new Label(); l.Text = text; l.ForeColor = FQ.Text; l.BackColor = Color.Transparent;
            l.AutoSize = false; l.SetBounds(Dpi.S(24), Dpi.S(y), Dpi.S(92), Dpi.S(24));
            return l;
        }

        TextBox Box(int y)
        {
            TextBox t = new TextBox();
            t.ForeColor = FQ.Text; t.BackColor = FQ.White; t.BorderStyle = BorderStyle.FixedSingle;
            t.SetBounds(Dpi.S(120), Dpi.S(y - 4), Dpi.S(360), Dpi.S(26));
            right.Controls.Add(t);
            return t;
        }

        void Save() { AppData.SaveSettings(); }

        void Finish()
        {
            AppData.CsOnboarded = true; AppData.SaveSettings();
            try { ChuanShu.RefreshProfile(); } catch { }
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            // 关闭（含 X）也视为已完成，避免反复弹
            if (!AppData.CsOnboarded) { AppData.CsOnboarded = true; AppData.SaveSettings(); }
            base.OnFormClosed(e);
        }
    }

    // S5：独立群管理面板（群名 / 公告 / 成员角色管理 / 转让 / 邀请 / 退群 / 解散）
    class CsGroupMgrForm : Form
    {
        string gid;
        ListBox members;
        Label nameLab, ownerLab, cntLab, noticeCap, memCap;
        TextBox noticeBox;
        class MR { public string Uid, Name; public bool Online; public int Role; }
        readonly List<MR> rows = new List<MR>();
        Font fBadge;
        bool en = AppData.Lang == "en";
        bool IsOwner
        {
            get { CsGroup g; return CsStore.Groups.TryGetValue(gid, out g) && g.Owner == CsNet.Uid(); }
        }

        public CsGroupMgrForm(string groupId)
        {
            gid = groupId;
            Text = en ? "Group management" : "群管理";
            Icon = Ui.AppIcon();
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Dpi.S(560), Dpi.S(540));
            BackColor = FQ.Body; ForeColor = FQ.Text;
            Font = new Font("Microsoft YaHei", 9.5f);

            int pad = 18;
            Label t = new Label(); t.Text = en ? "Group name" : "群名称"; t.ForeColor = FQ.Hint; t.AutoSize = true; t.Location = new Point(pad, Dpi.S(14)); Controls.Add(t);
            nameLab = new Label(); nameLab.ForeColor = FQ.Text; nameLab.Font = new Font("Microsoft YaHei", 12f, FontStyle.Bold);
            nameLab.AutoEllipsis = true; nameLab.SetBounds(pad, Dpi.S(34), ClientSize.Width - pad * 2 - Dpi.S(90), Dpi.S(26)); Controls.Add(nameLab);
            Button rename = Ui.ModernButton(en ? "Rename" : "改名", false); rename.SetBounds(ClientSize.Width - pad - Dpi.S(80), Dpi.S(32), Dpi.S(80), Dpi.S(28));
            rename.Visible = IsOwner; rename.Click += delegate { DoRename(); }; Controls.Add(rename);

            ownerLab = new Label(); ownerLab.ForeColor = FQ.Hint; ownerLab.AutoSize = true; ownerLab.Location = new Point(pad, Dpi.S(66)); Controls.Add(ownerLab);
            cntLab = new Label(); cntLab.ForeColor = FQ.Hint; cntLab.AutoSize = true; cntLab.Location = new Point(pad, Dpi.S(88)); Controls.Add(cntLab);

            noticeCap = new Label(); noticeCap.Text = en ? "Notice" : "群公告"; noticeCap.ForeColor = FQ.Hint; noticeCap.AutoSize = true; noticeCap.Location = new Point(pad, Dpi.S(116)); Controls.Add(noticeCap);
            Button editNotice = Ui.ModernButton(en ? "Edit notice" : "编辑公告", false); editNotice.SetBounds(ClientSize.Width - pad - Dpi.S(96), Dpi.S(112), Dpi.S(96), Dpi.S(26));
            editNotice.Visible = IsOwner; editNotice.Click += delegate { DoNotice(); }; Controls.Add(editNotice);
            noticeBox = new TextBox(); noticeBox.Multiline = true; noticeBox.ReadOnly = true; noticeBox.ScrollBars = ScrollBars.None;
            noticeBox.BackColor = FQ.White; noticeBox.ForeColor = FQ.Text; noticeBox.BorderStyle = BorderStyle.FixedSingle;
            noticeBox.SetBounds(pad, Dpi.S(140), ClientSize.Width - pad * 2, Dpi.S(70)); Controls.Add(noticeBox);
            ThinTextScroll.Attach(noticeBox);

            memCap = new Label(); memCap.Text = en ? "Members" : "成员"; memCap.ForeColor = FQ.Hint; memCap.AutoSize = true; memCap.Location = new Point(pad, Dpi.S(222)); Controls.Add(memCap);
            members = new ListBox(); members.BackColor = FQ.White; members.ForeColor = FQ.Text;
            members.BorderStyle = BorderStyle.FixedSingle; members.DrawMode = DrawMode.OwnerDrawFixed; members.ItemHeight = Dpi.S(28);
            members.SetBounds(pad, Dpi.S(244), ClientSize.Width - pad * 2, Dpi.S(244));
            members.DrawItem += Members_DrawItem;
            members.DoubleClick += delegate { int i = members.SelectedIndex; if (i >= 0 && i < rows.Count && rows[i].Uid != CsNet.Uid()) ChuanShu.OpenChat(rows[i].Uid); };
            members.ContextMenuStrip = BuildMemberMenu();
            Controls.Add(members);

            Button invite = Ui.ModernButton(en ? "Invite" : "邀请成员", false); invite.SetBounds(pad, Dpi.S(498), Dpi.S(110), Dpi.S(32)); invite.Click += delegate { Invite(); }; Controls.Add(invite);
            Button leave = Ui.ModernButton(en ? "Leave" : "退群", false); leave.SetBounds(ClientSize.Width - pad - Dpi.S(200), Dpi.S(498), Dpi.S(90), Dpi.S(32));
            leave.Click += delegate { if (Confirm(en ? "Leave this group?" : "确定退出该群？")) { CsService.LeaveGroup(gid); Close(); } }; Controls.Add(leave);
            Button dismiss = Ui.ModernButton(en ? "Dismiss" : "解散群", false); dismiss.SetBounds(ClientSize.Width - pad - Dpi.S(96), Dpi.S(498), Dpi.S(96), Dpi.S(32));
            dismiss.Visible = IsOwner; dismiss.Click += delegate { if (Confirm(en ? "Dismiss this group?" : "确定解散该群？")) { CsService.DismissGroup(gid); Close(); } }; Controls.Add(dismiss);

            RefreshData();
        }

        ContextMenuStrip BuildMemberMenu()
        {
            ContextMenuStrip cm = new ContextMenuStrip();
            Ui.StyleMenu(cm);
            cm.Opening += delegate
            {
                cm.Items.Clear();
                int i = members.SelectedIndex;
                if (i < 0 || i >= rows.Count || !IsOwner) { return; }
                MR r = rows[i];
                if (r.Uid == CsNet.Uid() || r.Uid == GroupOwner()) return;
                bool isAdmin = r.Role == 2;
                ToolStripMenuItem sa = new ToolStripMenuItem(isAdmin ? I18n.T("csUnsetAdmin") : I18n.T("csSetAdmin"));
                string u = r.Uid; sa.Click += delegate { CsService.SetAdmin(gid, u, !isAdmin); RefreshData(); };
                ToolStripMenuItem ki = new ToolStripMenuItem(I18n.T("csKick"));
                string u2 = r.Uid; string nm = r.Name;
                ki.Click += delegate { if (Confirm(I18n.F("csKickConfirm", nm))) { CsService.KickMember(gid, u2); RefreshData(); } };
                ToolStripMenuItem tr = new ToolStripMenuItem(I18n.T("csTransferOwner"));
                string u3 = r.Uid;
                tr.Click += delegate { if (Confirm(en ? "Transfer owner to this member?" : "把群主转让给该成员？")) { CsService.TransferOwner(gid, u3); RefreshData(); } };
                cm.Items.Add(sa); cm.Items.Add(ki); cm.Items.Add(tr);
            };
            return cm;
        }

        string GroupOwner() { CsGroup g; return CsStore.Groups.TryGetValue(gid, out g) ? g.Owner : ""; }

        void RefreshData()
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(gid, out g)) { Close(); return; }
            nameLab.Text = g.Name;
            string ownerName = PeerDisp(g.Owner);
            ownerLab.Text = (en ? "Owner: " : "群主：") + ownerName;
            cntLab.Text = (en ? "Members: " : "成员：") + g.Members.Count;
            noticeBox.Text = string.IsNullOrEmpty(g.Notice) ? (en ? "(no notice)" : "（暂无公告）") : g.Notice;
            memCap.Text = (en ? "Members (right-click a member to manage)" : "成员（右键成员可管理）");

            rows.Clear(); members.Items.Clear();
            foreach (string uid in g.Members)
            {
                CsPeer p = null; lock (CsStore.Peers) CsStore.Peers.TryGetValue(uid, out p);
                MR r = new MR();
                r.Uid = uid;
                r.Name = uid == CsNet.Uid() ? CsNet.DisplayName() + I18n.T("csMeSuffix") : PeerDisp(uid);
                r.Online = uid == CsNet.Uid() || (p != null && CsUi.IsOnline(p.Status));
                r.Role = uid == g.Owner ? 1 : (g.Admins != null && g.Admins.Contains(uid) ? 2 : 0);
                rows.Add(r); members.Items.Add(r.Name);
            }
            bool owner = IsOwner;
            foreach (Control c in Controls) { }
            members.Invalidate();
        }

        string PeerDisp(string uid)
        {
            CsPeer p = null; lock (CsStore.Peers) CsStore.Peers.TryGetValue(uid, out p);
            if (p == null) return uid;
            return !string.IsNullOrEmpty(p.Remark) ? CsUi.ClipNick(p.Remark) : CsUi.ClipNick(p.Name);
        }

        void Members_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= rows.Count) return;
            Graphics g = e.Graphics; MR r = rows[e.Index]; Rectangle b = e.Bounds;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush bg = new SolidBrush(sel ? FQ.Highlight : FQ.White)) g.FillRectangle(bg, b);
            int dr = Dpi.S(8);
            Rectangle dot = new Rectangle(b.X + Dpi.S(6), b.Y + (b.Height - dr) / 2, dr, dr);
            using (SolidBrush db = new SolidBrush(r.Online ? Color.FromArgb(57, 178, 106) : Color.FromArgb(176, 182, 192))) g.FillEllipse(db, dot);
            TextRenderer.DrawText(g, r.Name, Font, new Point(dot.Right + Dpi.S(8), b.Y + Dpi.S(5)), FQ.Text, TextFormatFlags.Left | TextFormatFlags.NoPadding);
            if (r.Role != 0)
            {
                if (fBadge == null) fBadge = new Font("Microsoft YaHei", 7.5f, FontStyle.Bold);
                string tag = r.Role == 1 ? I18n.T("csRoleOwner") : I18n.T("csRoleAdmin");
                Size ts = TextRenderer.MeasureText(tag, fBadge);
                int bw = ts.Width + Dpi.S(8), bh = Dpi.S(16);
                Rectangle br = new Rectangle(b.Right - bw - Dpi.S(8), b.Y + (b.Height - bh) / 2, bw, bh);
                Color bc = r.Role == 1 ? Color.FromArgb(169, 121, 31) : Color.FromArgb(106, 95, 71);
                Color bb = r.Role == 1 ? Color.FromArgb(246, 226, 192) : Color.FromArgb(230, 221, 200);
                using (GraphicsPath gp = BubblePanel.RoundRect(br, bh / 2))
                using (SolidBrush fb = new SolidBrush(bb)) g.FillPath(fb, gp);
                TextRenderer.DrawText(g, tag, fBadge, br, bc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        void DoRename()
        {
            CsGroup g; if (!CsStore.Groups.TryGetValue(gid, out g)) return;
            string nm = Prompt(en ? "Group name" : "群名称", g.Name);
            if (string.IsNullOrEmpty(nm)) return;
            CsService.RenameGroup(gid, nm.Trim()); RefreshData();
        }

        void DoNotice()
        {
            CsGroup g; if (!CsStore.Groups.TryGetValue(gid, out g)) return;
            string n = PromptMultiline(en ? "Group notice" : "群公告", g.Notice);
            if (n == null) return;
            CsService.SetGroupNotice(gid, n); RefreshData();
        }

        void Invite()
        {
            CsGroup g; if (!CsStore.Groups.TryGetValue(gid, out g)) return;
            using (CsGroupPicker pick = new CsGroupPicker(null, false))
            {
                if (pick.ShowDialog(this) != DialogResult.OK) return;
                List<string> add = new List<string>();
                foreach (string u in pick.Selected)
                    if (!g.Members.Contains(u) && u != CsNet.Uid()) add.Add(u);
                if (add.Count == 0) return;
                CsService.AddGroupMembers(gid, add);
                RefreshData();
            }
        }

        bool Confirm(string msg)
        {
            return MsgBox.Show(this, msg, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        string Prompt(string title, string val)
        {
            using (Form d = new Form())
            {
                d.Text = title; d.FormBorderStyle = FormBorderStyle.FixedDialog; d.StartPosition = FormStartPosition.CenterParent;
                d.MinimizeBox = false; d.MaximizeBox = false; d.ShowInTaskbar = false; d.BackColor = FQ.Body; d.ForeColor = FQ.Text;
                d.ClientSize = new Size(Dpi.S(360), Dpi.S(140));
                TextBox tb = new TextBox(); tb.Text = val; tb.SetBounds(Dpi.S(16), Dpi.S(20), Dpi.S(328), Dpi.S(26));
                tb.BackColor = FQ.White; tb.ForeColor = FQ.Text; tb.BorderStyle = BorderStyle.FixedSingle; d.Controls.Add(tb);
                string result = null;
                Button ok = Ui.ModernButton(en ? "OK" : "确定", true); ok.SetBounds(Dpi.S(180), Dpi.S(92), Dpi.S(80), Dpi.S(30));
                ok.Click += delegate { result = tb.Text; d.DialogResult = DialogResult.OK; d.Close(); };
                Button cc = Ui.ModernButton(en ? "Cancel" : "取消", false); cc.SetBounds(Dpi.S(268), Dpi.S(92), Dpi.S(76), Dpi.S(30));
                cc.Click += delegate { d.DialogResult = DialogResult.Cancel; d.Close(); };
                d.Controls.Add(ok); d.Controls.Add(cc);
                d.AcceptButton = ok;
                return d.ShowDialog(this) == DialogResult.OK ? result : null;
            }
        }

        string PromptMultiline(string title, string val)
        {
            using (Form d = new Form())
            {
                d.Text = title; d.FormBorderStyle = FormBorderStyle.FixedDialog; d.StartPosition = FormStartPosition.CenterParent;
                d.MinimizeBox = false; d.MaximizeBox = false; d.ShowInTaskbar = false; d.BackColor = FQ.Body; d.ForeColor = FQ.Text;
                d.ClientSize = new Size(Dpi.S(400), Dpi.S(200));
                TextBox tb = new TextBox(); tb.Multiline = true; tb.ScrollBars = ScrollBars.None; tb.MaxLength = 500;
                tb.Text = val ?? ""; tb.SetBounds(Dpi.S(16), Dpi.S(16), Dpi.S(368), Dpi.S(130));
                tb.BackColor = FQ.White; tb.ForeColor = FQ.Text; tb.BorderStyle = BorderStyle.FixedSingle; d.Controls.Add(tb);
                ThinTextScroll.Attach(tb);
                string result = null;
                Button ok = Ui.ModernButton(en ? "OK" : "确定", true); ok.SetBounds(Dpi.S(220), Dpi.S(158), Dpi.S(80), Dpi.S(30));
                ok.Click += delegate { result = tb.Text; d.DialogResult = DialogResult.OK; d.Close(); };
                Button cc = Ui.ModernButton(en ? "Cancel" : "取消", false); cc.SetBounds(Dpi.S(308), Dpi.S(158), Dpi.S(76), Dpi.S(30));
                cc.Click += delegate { d.DialogResult = DialogResult.Cancel; d.Close(); };
                d.Controls.Add(ok); d.Controls.Add(cc); d.AcceptButton = ok;
                return d.ShowDialog(this) == DialogResult.OK ? result : null;
            }
        }
    }

    static class FQ
    {
        public static Color Body = Theme.WindowBg;
        public static Color Head = Color.FromArgb(0xFF, 0xFF, 0xFF);
        public static Color Panel = Theme.Panel;
        public static Color White = Color.FromArgb(0xFF, 0xFF, 0xFF);
        public static Color Card = Color.FromArgb(0xFF, 0xFF, 0xFF);
        public static Color Border = Theme.Border;
        public static Color Text = Theme.Text;
        public static Color Hint = Theme.Hint;
        public static Color Accent = Theme.Accent;
        public static Color Highlight = Theme.AccentLight;
        public static Color FieldBg = Color.FromArgb(242, 243, 245);
        public static Color FieldLine = Color.FromArgb(235, 236, 240);
        public static Color TrackBg = Color.FromArgb(239, 241, 244);
        public static Color PillLine = Color.FromArgb(225, 227, 232);

        static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        static FQ() { ApplySkin(); }

        public static void ApplySkin()
        {
            ChatSkin s = ChatSkin.Current;
            Body = s.Body; Head = s.Card; Panel = s.Rail; White = s.Card; Card = s.Card;
            Border = s.Line; Accent = s.Accent; Highlight = s.Highlight;
            // 搜索条与分段标签按当前皮肤在卡片色和边线色之间取同色系浅色，避免冷灰和皮肤底色冲突
            FieldBg = Mix(Card, s.Line, 0.22f);
            FieldLine = Mix(Card, s.Line, 0.65f);
            TrackBg = Mix(Card, s.Line, 0.45f);
            PillLine = Mix(Card, s.Line, 0.55f);
            // 传书皮肤全部是浅色表面，文字固定用深墨色/中灰蓝，不跟随全局深色主题，避免白底白字
            Text = Color.FromArgb(31, 35, 41); Hint = Color.FromArgb(106, 114, 128);
        }
    }

    // QQ 风格搜索条：浅灰圆角底，聚焦时描边变主题色
    class SearchFieldPanel : Panel
    {
        public bool Active;
        public SearchFieldPanel()
        {
            DoubleBuffered = true;
            BackColor = FQ.White;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = ClientRectangle; r.Width -= 1; r.Height -= 1;
            if (r.Width < 8 || r.Height < 8) return;
            using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(13)))
            {
                using (SolidBrush b = new SolidBrush(FQ.FieldBg))
                    g.FillPath(b, p);
                Color line = Active ? FQ.Accent : FQ.FieldLine;
                using (Pen pen = new Pen(line, Active ? 1.4f : 1f)) g.DrawPath(pen, p);
            }
            base.OnPaint(e);
        }
    }

    // QQ 联系人面板顶部的分段切换：好友 / 群聊
    class SwitchTabs : Control
    {
        public string[] Items = new string[0];
        int sel, hot = -1;
        public int Selected { get { return sel; } set { sel = value; Invalidate(); } }
        public event EventHandler SelectedChanged;

        public SwitchTabs()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint, true);
            BackColor = FQ.White;
            Cursor = Cursors.Hand;
            Height = Dpi.S(34);
            Font = new Font("Microsoft YaHei", 9f);
        }

        Rectangle Track()
        {
            int pad = Dpi.S(12), top = Dpi.S(3);
            return new Rectangle(pad, top, Math.Max(8, ClientSize.Width - pad * 2), Math.Max(8, ClientSize.Height - Dpi.S(8)));
        }

        int Hit(Point p)
        {
            if (Items.Length == 0) return -1;
            Rectangle t = Track();
            int w = t.Width / Items.Length;
            for (int i = 0; i < Items.Length; i++)
                if (new Rectangle(t.X + i * w, t.Y, w, t.Height).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h >= 0 && h != sel)
            {
                sel = h; Invalidate();
                if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
            Rectangle t = Track();
            using (GraphicsPath tp = BubblePanel.RoundRect(t, t.Height / 2))
            {
                using (SolidBrush b = new SolidBrush(FQ.TrackBg))
                    g.FillPath(b, tp);
            }
            if (Items.Length == 0) return;
            int w = t.Width / Items.Length;
            int padIn = Dpi.S(2);
            for (int i = 0; i < Items.Length; i++)
            {
                Rectangle seg = new Rectangle(t.X + i * w, t.Y, w, t.Height);
                Rectangle r = new Rectangle(seg.X + padIn, seg.Y + padIn, seg.Width - padIn * 2, seg.Height - padIn * 2);
                bool on = i == sel;
                if (on)
                {
                    using (GraphicsPath p = BubblePanel.RoundRect(r, r.Height / 2))
                    {
                        using (SolidBrush b = new SolidBrush(FQ.Card))
                            g.FillPath(b, p);
                        using (Pen pen = new Pen(FQ.PillLine))
                            g.DrawPath(pen, p);
                    }
                }
                Color c = on ? FQ.Accent : (i == hot ? FQ.Text : FQ.Hint);
                TextRenderer.DrawText(g, Items[i], Font, seg, c,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    class CsHour
    {
        public DateTime Time;
        public string Temp = "";
        public int Code;
        public int Precip;
        public string Glyph = "☀";
        public double Uv = -1;
    }

    class CsDay
    {
        public DateTime Date;
        public int Code;
        public double Lo, Hi;
        public string Glyph = "☀";
        public double UvMax = -1;   // 当日最高紫外线指数（-1=暂无）
    }

    class CsWeatherInfo
    {
        public string City = "";
        public string Text = "";
        public string Temp = "";
        public string Glyph = "☀";
        public List<CsHour> Hourly = new List<CsHour>();
        public List<CsDay> Daily = new List<CsDay>();
        public double Uv = -1;       // 当前紫外线指数（-1=暂无）
        public double UvMax = -1;    // 今日最高紫外线指数
        public int Aqi = -1;         // 空气质量 US AQI（-1=暂无）
        public int Pm25 = -1;        // PM2.5 μg/m³
    }

    // 底部天气：ip-api 定位 → open-meteo 取温度/天气码，失败回退 wttr.in；结果缓存 6 小时
    static class CsWeather
    {
        public static CsWeatherInfo Current;
        static bool _busy;
        static System.Windows.Forms.Timer _timer;

        public static void Start(Form owner)
        {
            if (AppData.IntranetMode) { try { if (_timer != null) _timer.Stop(); } catch { } return; }
            if (Current == null && !string.IsNullOrEmpty(AppData.WeatherTemp))
            {
                Current = new CsWeatherInfo();
                Current.City = AppData.WeatherCity;
                Current.Text = ZhOf(AppData.WeatherText);
                string dt = Regex.Replace(AppData.WeatherTemp ?? "", "[^0-9-]", "");
                Current.Temp = dt.Length == 0 ? "" : dt + "°";
                Current.Glyph = string.IsNullOrEmpty(AppData.WeatherGlyph) ? "☀" : AppData.WeatherGlyph;
                LoadCached(Current);
            }
            if (_timer == null)
            {
                _timer = new System.Windows.Forms.Timer();
                _timer.Interval = 30 * 60 * 1000;
                _timer.Tick += delegate { Refresh(owner, true); };
                _timer.Start();
            }
            Refresh(owner, false);
        }

        public static void Prefetch()
        {
            if (AppData.IntranetMode || !AppData.CsEnabled) return;
            Refresh(null, false);
        }

        public static void Refresh(Form owner, bool force)
        {
            if (AppData.IntranetMode) return;
            if (_busy) return;
            if (!force && Current != null && AppData.WeatherStamp > 0 &&
                (DateTime.Now - new DateTime(AppData.WeatherStamp)).TotalHours < 6 &&
                Current.Daily.Count > 0 && Current.Hourly.Count > 0 &&
                Current.Uv >= 0 && Current.UvMax >= 0 && Current.Aqi >= 0 &&
                Current.Daily[0].UvMax >= 0) return;
            _busy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                CsWeatherInfo info = null;
                try { info = Fetch(); }
                catch { }
                finally { _busy = false; }
                if (info != null)
                {
                    Current = info;
                    AppData.WeatherCity = info.City;
                    AppData.WeatherText = info.Text;
                    AppData.WeatherTemp = info.Temp;
                    AppData.WeatherGlyph = info.Glyph;
                    AppData.WeatherStamp = DateTime.Now.Ticks;
                    if (info.Hourly.Count > 0) AppData.WeatherHourly = SaveHourly(info);
                    if (info.Daily.Count > 0) AppData.WeatherDaily = SaveDaily(info);
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    AppData.WeatherUv = info.Uv >= 0 ? info.Uv.ToString("0.#", inv) : "";
                    AppData.WeatherUvMax = info.UvMax >= 0 ? info.UvMax.ToString("0.#", inv) : "";
                    AppData.WeatherAqi = info.Aqi >= 0 ? info.Aqi.ToString("0", inv) : "";
                    AppData.WeatherPm25 = info.Pm25 >= 0 ? info.Pm25.ToString("0", inv) : "";
                    try { AppData.SaveSettings(); } catch { }
                }
                if (owner != null && owner.IsHandleCreated)
                {
                    try { owner.BeginInvoke((MethodInvoker)delegate { CsMainForm.ApplyWeather(); }); }
                    catch { }
                }
            });
        }

        public static void ApplyMode()
        {
            if (AppData.IntranetMode)
            {
                try { if (_timer != null) _timer.Stop(); } catch { }
            }
            else
            {
                try { if (ChuanShu.IsRunning()) Start(null); } catch { }
            }
        }

        static string Get(string url, int timeoutMs)
        {
            return Get(url, timeoutMs, true);
        }

        static string Get(string url, int timeoutMs, bool direct)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "GeGeWu/1.0";
            if (direct) req.Proxy = null;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream st = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        // 部分网络直连 HTTPS 会超时、系统代理又可能证书失败：直连与系统代理互为兜底
        static string GetResilient(string url, int timeoutMs)
        {
            try { return Get(url, timeoutMs, true); }
            catch
            {
                try { return Get(url, timeoutMs, false); }
                catch { return Get(url, timeoutMs, true); }
            }
        }

        public static string TextFor(int code) { return TextOf(code); }

        static string[] CleanArr(string arr)
        {
            if (string.IsNullOrEmpty(arr)) return new string[0];
            string[] raw = arr.Split(',');
            for (int i = 0; i < raw.Length; i++) raw[i] = raw[i].Trim().Trim('"');
            return raw;
        }

        static string ArrOf(string block, string key)
        {
            Match m = Regex.Match(block, "\"" + key + "\"\\s*:\\s*\\[([^\\]]*)\\]", RegexOptions.Singleline);
            return m.Success ? m.Groups[1].Value : "";
        }

        static void ParseForecast(string js, CsWeatherInfo info)
        {
            try
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                Match mh = Regex.Match(js, "\"hourly\"\\s*:\\s*\\{([^}]*)\\}", RegexOptions.Singleline);
                if (mh.Success)
                {
                    string hb = mh.Groups[1].Value;
                    string[] times = CleanArr(ArrOf(hb, "time"));
                    string[] temps = CleanArr(ArrOf(hb, "temperature_2m"));
                    string[] codes = CleanArr(ArrOf(hb, "weather_code"));
                    string[] prec = CleanArr(ArrOf(hb, "precipitation_probability"));
                    string[] uvs = CleanArr(ArrOf(hb, "uv_index"));
                    int n = Math.Min(times.Length, Math.Min(temps.Length, codes.Length));
                    DateTime today = DateTime.Today;
                    for (int i = 0; i < n; i++)
                    {
                        DateTime dt;
                        if (!DateTime.TryParseExact(times[i], "yyyy-MM-ddTHH:mm", inv, System.Globalization.DateTimeStyles.None, out dt) &&
                            !DateTime.TryParse(times[i], inv, System.Globalization.DateTimeStyles.None, out dt)) continue;
                        if (dt.Date < today || dt.Date > today.AddDays(2)) continue;
                        double tv; if (!double.TryParse(temps[i], System.Globalization.NumberStyles.Float, inv, out tv)) continue;
                        int cv; if (!int.TryParse(codes[i], out cv)) cv = 3;
                        double pv = 0;
                        if (i < prec.Length) double.TryParse(prec[i], System.Globalization.NumberStyles.Float, inv, out pv);
                        CsHour h = new CsHour();
                        h.Time = dt;
                        h.Temp = Math.Round(tv).ToString("0", inv) + "°";
                        h.Code = cv;
                        h.Glyph = GlyphOf(cv);
                        h.Precip = (int)Math.Round(pv);
                        if (i < uvs.Length) double.TryParse(uvs[i], System.Globalization.NumberStyles.Float, inv, out h.Uv);
                        info.Hourly.Add(h);
                        if (info.Uv < 0 && dt.Date == DateTime.Today && dt.Hour == DateTime.Now.Hour && h.Uv >= 0) info.Uv = h.Uv;
                    }
                }
                Match md = Regex.Match(js, "\"daily\"\\s*:\\s*\\{([^}]*)\\}", RegexOptions.Singleline);
                if (md.Success)
                {
                    string db = md.Groups[1].Value;
                    string[] dates = CleanArr(ArrOf(db, "time"));
                    string[] codes = CleanArr(ArrOf(db, "weather_code"));
                    string[] his = CleanArr(ArrOf(db, "temperature_2m_max"));
                    string[] los = CleanArr(ArrOf(db, "temperature_2m_min"));
                    string[] duvs = CleanArr(ArrOf(db, "uv_index_max"));
                    int n = Math.Min(dates.Length, Math.Min(codes.Length, Math.Min(his.Length, los.Length)));
                    for (int i = 0; i < n && i < 7; i++)
                    {
                        DateTime dt;
                        if (!DateTime.TryParseExact(dates[i], "yyyy-MM-dd", inv, System.Globalization.DateTimeStyles.None, out dt)) continue;
                        int cv; if (!int.TryParse(codes[i], out cv)) cv = 3;
                        double hi, lo;
                        if (!double.TryParse(his[i], System.Globalization.NumberStyles.Float, inv, out hi)) continue;
                        if (!double.TryParse(los[i], System.Globalization.NumberStyles.Float, inv, out lo)) continue;
                        CsDay d = new CsDay();
                        d.Date = dt;
                        d.Code = cv;
                        d.Hi = hi;
                        d.Lo = lo;
                        d.Glyph = GlyphOf(cv);
                        if (i < duvs.Length)
                        {
                            double uvm;
                            if (double.TryParse(duvs[i], System.Globalization.NumberStyles.Float, inv, out uvm))
                            {
                                d.UvMax = uvm;
                                if (i == 0) info.UvMax = uvm;
                            }
                        }
                        info.Daily.Add(d);
                    }
                }
            }
            catch { }
        }

        static string SaveHourly(CsWeatherInfo info)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < info.Hourly.Count; i++)
            {
                CsHour h = info.Hourly[i];
                if (sb.Length > 0) sb.Append(';');
                sb.Append(h.Time.ToString("yyyy-MM-ddTHH:mm", inv)).Append(',')
                  .Append(h.Temp.TrimEnd('°')).Append(',')
                  .Append(h.Code).Append(',').Append(h.Precip);
            }
            return sb.ToString();
        }

        static string SaveDaily(CsWeatherInfo info)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < info.Daily.Count && i < 7; i++)
            {
                CsDay d = info.Daily[i];
                if (sb.Length > 0) sb.Append(';');
                sb.Append(d.Date.ToString("yyyy-MM-dd", inv)).Append(',')
                  .Append(d.Code).Append(',')
                  .Append(d.Lo.ToString("0.#", inv)).Append(',')
                  .Append(d.Hi.ToString("0.#", inv));
                if (d.UvMax >= 0) sb.Append(',').Append(d.UvMax.ToString("0.#", inv));
            }
            return sb.ToString();
        }

        static void LoadCached(CsWeatherInfo info)
        {
            if (info == null) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            try
            {
                if (!string.IsNullOrEmpty(AppData.WeatherHourly) && info.Hourly.Count == 0)
                {
                    foreach (string it in AppData.WeatherHourly.Split(';'))
                    {
                        string[] p = it.Split(',');
                        if (p.Length < 4) continue;
                        DateTime dt;
                        if (!DateTime.TryParseExact(p[0], "yyyy-MM-ddTHH:mm", inv, System.Globalization.DateTimeStyles.None, out dt)) continue;
                        double tv; double.TryParse(p[1], System.Globalization.NumberStyles.Float, inv, out tv);
                        int cv; int.TryParse(p[2], out cv);
                        int pv; int.TryParse(p[3], out pv);
                        CsHour h = new CsHour();
                        h.Time = dt; h.Temp = Math.Round(tv).ToString("0", inv) + "°"; h.Code = cv; h.Glyph = GlyphOf(cv); h.Precip = pv;
                        info.Hourly.Add(h);
                    }
                }
                if (!string.IsNullOrEmpty(AppData.WeatherDaily) && info.Daily.Count == 0)
                {
                    foreach (string it in AppData.WeatherDaily.Split(';'))
                    {
                        string[] p = it.Split(',');
                        if (p.Length < 4) continue;
                        DateTime dt;
                        if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd", inv, System.Globalization.DateTimeStyles.None, out dt)) continue;
                        int cv; int.TryParse(p[1], out cv);
                        double lo, hi;
                        if (!double.TryParse(p[2], System.Globalization.NumberStyles.Float, inv, out lo)) continue;
                        if (!double.TryParse(p[3], System.Globalization.NumberStyles.Float, inv, out hi)) continue;
                        CsDay d = new CsDay();
                        d.Date = dt; d.Code = cv; d.Lo = lo; d.Hi = hi; d.Glyph = GlyphOf(cv);
                        if (p.Length > 4)
                        {
                            double uv; if (double.TryParse(p[4], System.Globalization.NumberStyles.Float, inv, out uv)) d.UvMax = uv;
                        }
                        info.Daily.Add(d);
                    }
                }
                double dvv; int ivv;
                if (!string.IsNullOrEmpty(AppData.WeatherUv) && double.TryParse(AppData.WeatherUv, System.Globalization.NumberStyles.Float, inv, out dvv)) info.Uv = dvv;
                if (!string.IsNullOrEmpty(AppData.WeatherUvMax) && double.TryParse(AppData.WeatherUvMax, System.Globalization.NumberStyles.Float, inv, out dvv)) info.UvMax = dvv;
                if (!string.IsNullOrEmpty(AppData.WeatherAqi) && int.TryParse(AppData.WeatherAqi, out ivv)) info.Aqi = ivv;
                if (!string.IsNullOrEmpty(AppData.WeatherPm25) && int.TryParse(AppData.WeatherPm25, out ivv)) info.Pm25 = ivv;
            }
            catch { }
        }

        static string GlyphOf(int code)
        {
            if (code == 0) return "☀";
            if (code == 1 || code == 2) return "⛅";
            if (code == 3) return "☁";
            if (code == 45 || code == 48) return "≡";
            if (code >= 51 && code <= 67) return "☂";
            if (code >= 71 && code <= 77) return "❄";
            if (code >= 80 && code <= 82) return "☂";
            if (code >= 85 && code <= 86) return "❄";
            if (code >= 95) return "⚡";
            return "☁";
        }

        static string TextOf(int code)
        {
            if (code == 0) return "晴";
            if (code == 1) return "晴间多云";
            if (code == 2) return "多云";
            if (code == 3) return "阴";
            if (code == 45 || code == 48) return "雾";
            if (code >= 51 && code <= 57) return "毛毛雨";
            if (code >= 61 && code <= 67) return "雨";
            if (code >= 71 && code <= 77) return "雪";
            if (code >= 80 && code <= 82) return "阵雨";
            if (code >= 85 && code <= 86) return "阵雪";
            if (code >= 95) return "雷雨";
            return "多云";
        }

        // wttr.in 的 %C 即便带 lang=zh 仍可能返回英文（如 "Moderate snow"），这里统一翻成中文，
        // 保证日历/传书底部显示与「含雪/含雨」的提示判定一致；已是中文则原样返回。
        static string ZhOf(string en)
        {
            if (string.IsNullOrEmpty(en)) return "多云";
            string s = en.ToLowerInvariant();
            if (s.Contains("thunder") || s.Contains("雷")) return "雷雨";
            if (s.Contains("snow") || s.Contains("blizzard") || s.Contains("sleet") || s.Contains("冰") || s.Contains("雪")) return "雪";
            if (s.Contains("rain") || s.Contains("drizzle") || s.Contains("shower") || s.Contains("雨")) return "雨";
            if (s.Contains("fog") || s.Contains("mist") || s.Contains("haze") || s.Contains("smoke") || s.Contains("雾")) return "雾";
            if (s.Contains("overcast") || s.Contains("阴")) return "阴";
            if (s.Contains("cloud") || s.Contains("云")) return "多云";
            if (s.Contains("sunny") || s.Contains("clear") || s.Contains("晴")) return "晴";
            return en;
        }

        static void FetchAirQuality(double lat, double lon, CsWeatherInfo info)
        {
            if (info == null) return;
            try
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                string u = "https://air-quality-api.open-meteo.com/v1/air-quality?latitude=" +
                    lat.ToString("0.####", inv) + "&longitude=" + lon.ToString("0.####", inv) +
                    "&current=us_aqi,pm2_5&timezone=auto";
                string js = GetResilient(u, 6000);
                Match mc = Regex.Match(js, "\"current\"\\s*:\\s*\\{([^}]*)\\}", RegexOptions.Singleline);
                string b = mc.Success ? mc.Groups[1].Value : js;
                Match ma = Regex.Match(b, "\"us_aqi\"\\s*:\\s*(-?[0-9.]+)");
                Match mp = Regex.Match(b, "\"pm2_5\"\\s*:\\s*(-?[0-9.]+)");
                double v;
                if (ma.Success && double.TryParse(ma.Groups[1].Value, System.Globalization.NumberStyles.Float, inv, out v)) info.Aqi = (int)Math.Round(v);
                if (mp.Success && double.TryParse(mp.Groups[1].Value, System.Globalization.NumberStyles.Float, inv, out v)) info.Pm25 = (int)Math.Round(v);
            }
            catch { }
        }

        static CsWeatherInfo Fetch()
        {
            if (AppData.IntranetMode) return null;
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }

            string city = ""; double lat = 0, lon = 0; bool hasPos = false;

            // 手动指定城市优先（避免代理/VPN 出口 IP 定位到别的城市）
            string manual = (AppData.WeatherCityManual == null ? "" : AppData.WeatherCityManual.Trim());
            if (manual.Length > 0)
            {
                try
                {
                    string gj = GetResilient("https://geocoding-api.open-meteo.com/v1/search?name=" +
                        Uri.EscapeDataString(manual) + "&count=1&language=zh&format=json", 6000);
                    Match mlat = Regex.Match(gj, "\"latitude\"\\s*:\\s*(-?[0-9.]+)");
                    Match mlon = Regex.Match(gj, "\"longitude\"\\s*:\\s*(-?[0-9.]+)");
                    Match mn = Regex.Match(gj, "\"name\"\\s*:\\s*\"([^\"]*)\"");
                    if (mlat.Success && mlon.Success &&
                        double.TryParse(mlat.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lat) &&
                        double.TryParse(mlon.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lon))
                    {
                        hasPos = true;
                        city = mn.Success ? mn.Groups[1].Value : manual;
                    }
                }
                catch { }
            }

            if (!hasPos && manual.Length == 0)
            {
                try
                {
                    string ip = "";
                    try { ip = Get("http://ip-api.com/json/?fields=status,city,lat,lon&lang=zh-CN", 5000); }
                    catch { ip = Get("http://ip-api.com/json/?fields=status,city,lat,lon&lang=zh-CN", 5000, false); }
                    Match mc = Regex.Match(ip, "\"city\"\\s*:\\s*\"([^\"]*)\"");
                    Match mlat = Regex.Match(ip, "\"lat\"\\s*:\\s*(-?[0-9.]+)");
                    Match mlon = Regex.Match(ip, "\"lon\"\\s*:\\s*(-?[0-9.]+)");
                    if (mc.Success) city = mc.Groups[1].Value;
                    if (mlat.Success && mlon.Success &&
                        double.TryParse(mlat.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lat) &&
                        double.TryParse(mlon.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lon))
                        hasPos = true;
                }
                catch { }
            }

            if (hasPos)
            {
                try
                {
                    string u = "https://api.open-meteo.com/v1/forecast?latitude=" +
                        lat.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + "&longitude=" +
                        lon.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) +
                        "&current=temperature_2m,weather_code,uv_index" +
                        "&hourly=temperature_2m,weather_code,precipitation_probability,uv_index" +
                        "&daily=weather_code,temperature_2m_max,temperature_2m_min,uv_index_max" +
                        "&forecast_days=7&timezone=auto";
                    string js = GetResilient(u, 7000);
                    Match mcur = Regex.Match(js, "\"current\"\\s*:\\s*\\{([^}]*)\\}", RegexOptions.Singleline);
                    string cblock = mcur.Success ? mcur.Groups[1].Value : js;
                    Match mt = Regex.Match(cblock, "\"temperature_2m\"\\s*:\\s*(-?[0-9.]+)");
                    Match mw = Regex.Match(cblock, "\"weather_code\"\\s*:\\s*([0-9]+)");
                    Match mu = Regex.Match(cblock, "\"uv_index\"\\s*:\\s*(-?[0-9.]+)");
                    if (mt.Success)
                    {
                        int code = 3;
                        if (mw.Success) int.TryParse(mw.Groups[1].Value, out code);
                        CsWeatherInfo info = new CsWeatherInfo();
                        info.City = city;
                        info.Temp = Math.Round(double.Parse(mt.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToString("0") + "°";
                        info.Text = TextOf(code);
                        info.Glyph = GlyphOf(code);
                        double uvNow;
                        if (mu.Success && double.TryParse(mu.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out uvNow))
                            info.Uv = uvNow;
                        ParseForecast(js, info);
                        FetchAirQuality(lat, lon, info);
                        return info;
                    }
                }
                catch { }
            }

            // 手动城市查不到就保持无数据，别退回 IP 显示成别的城市
            if (manual.Length > 0) return null;

            try
            {
                string txt = "";
                try { txt = Get("http://wttr.in/?format=%l|%C|%t&lang=zh", 6000).Trim(); }
                catch { txt = Get("http://wttr.in/?format=%l|%C|%t&lang=zh", 6000, false).Trim(); }
                string[] p = txt.Split('|');
                if (p.Length >= 3)
                {
                    CsWeatherInfo info = new CsWeatherInfo();
                    info.City = p[0].Trim();
                    info.Text = ZhOf(p[1].Trim());
                    string dg = System.Text.RegularExpressions.Regex.Replace(p[2], "[^0-9-]", "");
                    info.Temp = dg.Length == 0 ? "" : dg + "°";
                    info.Glyph = GlyphOf(3);
                    string t = info.Text;
                    if (t.Contains("晴")) info.Glyph = "☀";
                    if (t.Contains("云")) info.Glyph = "⛅";
                    if (t.Contains("雨")) info.Glyph = "☂";
                    if (t.Contains("雪")) info.Glyph = "❄";
                    if (t.Contains("雷")) info.Glyph = "⚡";
                    if (t.Contains("雾")) info.Glyph = "≡";
                    return info;
                }
            }
            catch { }
            return null;
        }
    }

    // ===================== 手机收件箱（局域网网页收件） =====================
    // 手机扫码打开电脑上的局域网网页：发文字、传照片/文件，直接落到「我的设备（self）」会话。
    // 只监听局域网、不需要外网/账号；关闭窗口即停止；一次性 token 防止同网段误访问。
    static class CsWebInbox
    {
        static TcpListener server;
        static volatile bool running;
        public static int CurrentPort = 0;
        public static string Token = "";
        public static int Received = 0;
        public static event Action Changed;

        public static bool Running { get { return running; } }
        public static string Url
        {
            get { return running ? "http://" + CsNet.LocalIP() + ":" + CurrentPort + "/?t=" + Token : ""; }
        }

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
            Received = 0;
            server = null;
            for (int port = 48910; port <= 48919; port++)
            {
                try
                {
                    TcpListener l = new TcpListener(IPAddress.Any, port);
                    l.Start();
                    server = l; CurrentPort = port;
                    break;
                }
                catch { }
            }
            if (server == null) return false;
            running = true;
            Thread th = new Thread(AcceptLoop);
            th.IsBackground = true;
            th.Name = "GeGeWu-WebInbox";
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
                Reply(ns, 200, "text/html; charset=utf-8", PageHtml());
                return;
            }
            if (method == "GET" && path == "/favicon.ico") { Reply(ns, 204, "image/x-icon", ""); return; }

            string t = qs.ContainsKey("t") ? qs["t"] : "";
            if (!string.Equals(t, Token, StringComparison.Ordinal))
            {
                Reply(ns, 403, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"bad_token\"}");
                return;
            }

            if (method == "POST" && path == "/text")
            {
                if (clen <= 0 || clen > 200000) { Reply(ns, 400, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"too_long\"}"); return; }
                byte[] buf = new byte[(int)clen];
                int got = 0;
                while (got < buf.Length) { int n = ns.Read(buf, got, buf.Length - got); if (n <= 0) break; got += n; }
                string text = Encoding.UTF8.GetString(buf, 0, got).Replace("\0", "").Trim();
                if (text.Length == 0) { Reply(ns, 400, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"empty\"}"); return; }
                AddText(text);
                Reply(ns, 200, "application/json; charset=utf-8", "{\"ok\":true}");
                return;
            }

            if (method == "POST" && path == "/upload")
            {
                if (clen <= 0) { Reply(ns, 400, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"empty\"}"); return; }
                if (clen > 2L * 1024 * 1024 * 1024) { Reply(ns, 413, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"too_big\"}"); return; }
                string rawName = qs.ContainsKey("name") ? qs["name"] : "";
                string safe = Path.GetFileName(rawName ?? "");
                foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
                safe = safe.Trim();
                if (safe.Length == 0) safe = "手机文件_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                if (safe.Length > 120)
                {
                    string ext = Path.GetExtension(safe);
                    if (ext.Length > 16) ext = "";
                    safe = safe.Substring(0, 120 - ext.Length) + ext;
                }
                string dir = CsNet.SaveDir();
                string final = UniquePath(Path.Combine(dir, safe));
                string tmp = final + ".part";
                long remain = clen;
                try
                {
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[64 * 1024];
                        while (remain > 0)
                        {
                            int want = (int)Math.Min(buf.Length, remain);
                            int n = ns.Read(buf, 0, want);
                            if (n <= 0) break;
                            fs.Write(buf, 0, n);
                            remain -= n;
                        }
                    }
                    if (remain > 0) { try { File.Delete(tmp); } catch { } Reply(ns, 500, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"upload_incomplete\"}"); return; }
                    File.Move(tmp, final);
                }
                catch
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    Reply(ns, 500, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"write_failed\"}");
                    return;
                }
                string rel = Path.GetFileName(final);
                AddFile(rel, clen);
                Reply(ns, 200, "application/json; charset=utf-8", "{\"ok\":true,\"name\":\"" + rel.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"}");
                return;
            }

            if (method == "GET" && path == "/pull")
            {
                Reply(ns, 200, "application/json; charset=utf-8", PullJson());
                return;
            }

            Reply(ns, 404, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"not_found\"}");
        }

        // 电脑端在「我的设备」里发出的文字，回推给手机浏览（跨设备文本快传的另一半）
        static string PullJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"msgs\":[");
            try
            {
                List<CsMessage> list = new List<CsMessage>(CsStore.Hist("self"));
                long minTicks = DateTime.Now.AddHours(-12).Ticks;
                List<CsMessage> pick = new List<CsMessage>();
                for (int i = list.Count - 1; i >= 0 && pick.Count < 20; i--)
                {
                    CsMessage m = list[i];
                    if (m.Type != "Chat" || m.Extra == "phone") continue;
                    if (m.From != CsNet.Uid() || m.To != CsNet.Uid()) continue;
                    if (m.Time.Ticks < minTicks) continue;
                    if (string.IsNullOrEmpty(m.Text)) continue;
                    pick.Add(m);
                }
                pick.Reverse();
                bool first = true;
                foreach (CsMessage m in pick)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"id\":\"").Append(m.Id ?? "").Append("\",\"t\":\"").Append(m.Time.ToString("HH:mm")).Append("\",\"x\":\"");
                    sb.Append(JsonEsc(m.Text)).Append("\"}");
                }
            }
            catch { }
            sb.Append("]}");
            return sb.ToString();
        }

        static string JsonEsc(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '\\') sb.Append("\\\\");
                else if (c == '"') sb.Append("\\\"");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < ' ') sb.Append(' ');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static string UniquePath(string p)
        {
            if (!File.Exists(p)) return p;
            string d = Path.GetDirectoryName(p), n = Path.GetFileNameWithoutExtension(p), e = Path.GetExtension(p);
            for (int i = 2; i < 999; i++)
            {
                string c = Path.Combine(d, n + " (" + i + ")" + e);
                if (!File.Exists(c)) return c;
            }
            return p;
        }

        static void AddText(string text)
        {
            try
            {
                CsMessage m = new CsMessage();
                m.Type = "Chat"; m.From = CsNet.Uid(); m.To = CsNet.Uid();
                m.Text = text; m.Name = CsNet.DisplayName(); m.Time = DateTime.Now;
                m.Extra = "phone";     // 标记来源：手机发来的，不再回推给手机
                m.Id = Guid.NewGuid().ToString("N");
                CsStore.Add(m);
                CsService.RaiseMessage(m);
                Received++;
                Raise();
                string preview = text.Replace('\r', ' ').Replace('\n', ' ');
                if (preview.Length > 40) preview = preview.Substring(0, 40) + "…";
                CsService.CompatNotify((AppData.Lang == "en" ? "Phone inbox: " : "手机收件箱：") + preview);
            }
            catch { }
        }

        static void AddFile(string relName, long size)
        {
            try
            {
                CsMessage m = new CsMessage();
                m.Type = "FileDone"; m.From = CsNet.Uid(); m.To = CsNet.Uid();
                m.FileName = relName; m.FileSize = size; m.Name = CsNet.DisplayName(); m.Time = DateTime.Now;
                m.Id = Guid.NewGuid().ToString("N");
                CsStore.Add(m);
                CsService.RaiseMessage(m);
                Received++;
                Raise();
                CsService.CompatNotify((AppData.Lang == "en" ? "Phone inbox: file " : "手机收件箱：收到文件 ") + relName);
            }
            catch { }
        }

        static void Reply(NetworkStream ns, int code, string ctype, string body)
        {
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(body ?? "");
                string reason = code == 200 ? "OK" : code == 204 ? "No Content" : code == 403 ? "Forbidden" : code == 404 ? "Not Found" : "Error";
                string head = "HTTP/1.1 " + code + " " + reason + "\r\n"
                    + "Content-Type: " + ctype + "\r\n"
                    + "Content-Length: " + data.Length + "\r\n"
                    + "Cache-Control: no-store\r\n"
                    + "Connection: close\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(head);
                ns.Write(hb, 0, hb.Length);
                if (data.Length > 0) ns.Write(data, 0, data.Length);
                ns.Flush();
            }
            catch { }
        }

        static string PageHtml()
        {
            return @"<!doctype html><html lang=""zh-CN""><head><meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1,maximum-scale=1"">
<title>格格传书 · 手机收件箱</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#f2f5fa;color:#1f2733;font:15px/1.6 -apple-system,'PingFang SC','Microsoft YaHei',sans-serif}
.wrap{max-width:520px;margin:0 auto;padding:18px 14px 36px}
h1{font-size:19px;margin:6px 0 2px;text-align:center}
.sub{text-align:center;color:#6b778c;font-size:13px;margin:0 0 14px}
.card{background:#fff;border-radius:16px;padding:14px;margin:12px 0;box-shadow:0 4px 18px rgba(30,60,110,.08)}
.label{font-weight:600;margin-bottom:8px}
textarea{width:100%;height:92px;border:1px solid #d7deea;border-radius:10px;padding:10px;font:inherit;resize:vertical;outline:none}
textarea:focus{border-color:#2f7de1}
button{width:100%;height:44px;border:0;border-radius:12px;background:#2f7de1;color:#fff;font-size:16px;font-weight:600;margin-top:10px}
button:active{opacity:.8}button:disabled{background:#a9b7cc}
input[type=file]{width:100%;padding:10px;border:1px dashed #b9c5d8;border-radius:12px;background:#fafbfe}
#prog{margin-top:8px;font-size:13px;color:#4a5770;min-height:20px}
.tip{color:#7c879b;font-size:12px;text-align:center;margin-top:14px}
.ok{color:#1a9b62;font-weight:600}.err{color:#d9534f;font-weight:600}
</style></head><body><div class=""wrap"">
<h1>格格传书 · 手机收件箱</h1>
<p class=""sub"" id=""sub"">正在连接电脑…</p>
<div class=""card""><div class=""label"">发文字到电脑</div>
<textarea id=""msg"" placeholder=""输入要发到电脑的文字…""></textarea>
<button id=""send"">发送文字</button></div>
<div class=""card""><div class=""label"">电脑发来的文字（自动刷新）</div>
<div id=""pull"" style=""font-size:14px;color:#7c879b"">暂无电脑发来的文字。在电脑上打开「格格传书 → 我的设备」发送文字，就会出现在这里。</div></div>
<div class=""card""><div class=""label"">传照片 / 文件到电脑（可多选）</div>
<input type=""file"" id=""file"" multiple>
<div id=""prog""></div>
<button id=""up"">上传到电脑</button></div>
<p class=""tip"">只在局域网内传输，不经过互联网。收到后可在电脑「格格传书 → 我的设备」查看。</p>
</div><script>
var q=new URLSearchParams(location.search),t=q.get('t')||'';
var sub=document.getElementById('sub'),prog=document.getElementById('prog');
if(!t){sub.textContent='请用手机扫描电脑窗口里的二维码，或输入完整地址。';}
else{sub.textContent='已连接电脑，可以发送了';}
function setProg(txt,cls){prog.textContent=txt;prog.className=cls||'';}
document.getElementById('send').onclick=async function(){
  var box=document.getElementById('msg'),v=box.value.trim();if(!v){setProg('请先输入文字','err');return;}
  try{var r=await fetch('/text?t='+encodeURIComponent(t),{method:'POST',body:v});
    if(r.ok){box.value='';setProg('文字已发送到电脑','ok');}else{setProg('发送失败：'+r.status,'err');}
  }catch(e){setProg('连接失败，请确认电脑窗口仍打开','err');}
};
document.getElementById('up').onclick=async function(){
  var fs=document.getElementById('file').files;if(!fs.length){setProg('请先选择文件','err');return;}
  var btn=this;btn.disabled=true;var n=0;
  for(var i=0;i<fs.length;i++){
    var f=fs[i];setProg('正在上传 '+(i+1)+'/'+fs.length+'：'+f.name,'');
    try{var r=await fetch('/upload?t='+encodeURIComponent(t)+'&name='+encodeURIComponent(f.name),{method:'POST',body:f});
      if(r.ok)n++;else setProg('第 '+(i+1)+' 个失败：HTTP '+r.status,'err');
    }catch(e){setProg('连接失败，请确认电脑窗口仍打开','err');}
  }
  btn.disabled=false;document.getElementById('file').value='';
  if(n>0)setProg('已上传 '+n+' 个文件到电脑','ok');
};
var seen={};
async function pullMsgs(){
  if(!t)return;
  try{
    var r=await fetch('/pull?t='+encodeURIComponent(t));if(!r.ok)return;
    var j=await r.json();if(!j||!j.ok||!j.msgs||!j.msgs.length)return;
    var box=document.getElementById('pull');
    if(box.dataset.init!=='1'){box.textContent='';box.dataset.init='1';box.style.color='#1f2733';}
    for(var i=0;i<j.msgs.length;i++){
      var m=j.msgs[i];if(seen[m.id])continue;seen[m.id]=1;
      var row=document.createElement('div');
      row.style.cssText='padding:8px 0;border-bottom:1px solid #eef1f6';
      var tm=document.createElement('div');tm.textContent=m.t;tm.style.cssText='font-size:11px;color:#8a94a6';
      var tx=document.createElement('div');tx.textContent=m.x;tx.style.cssText='white-space:pre-wrap;word-break:break-all;margin:2px 0 4px';
      var cp=document.createElement('button');cp.textContent='复制';
      cp.style.cssText='width:auto;height:28px;padding:0 12px;font-size:12px;margin:0;border-radius:8px;background:#eaf1fd;color:#2f6bff';
      cp.onclick=function(txt){return function(){try{navigator.clipboard.writeText(txt);cp.textContent='已复制';}catch(e){}};}(m.x);
      row.appendChild(tm);row.appendChild(tx);row.appendChild(cp);
      box.insertBefore(row,box.firstChild);
    }
  }catch(e){}
}
pullMsgs();setInterval(pullMsgs,2500);
</script></body></html>";
        }
    }

    // 手机收件箱窗口：二维码 + 地址 + 收发计数，关闭窗口即停止服务
    class CsWebInboxForm : Form
    {
        PictureBox qr;
        Label stat, addr;
        Button openSelf, copyBtn;
        bool changing;
        static string L(string zh, string en) { return AppData.Lang == "en" ? en : zh; }

        public CsWebInboxForm()
        {
            Text = L("扫码传文件", "Scan to Send Files");
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei", 9.5f);
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            ClientSize = new Size(Dpi.S(430), Dpi.S(560));

            Label title = new Label();
            title.Text = L("手机扫码打开收件箱", "Scan with your phone");
            title.Font = new Font("Microsoft YaHei", 12f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.TextAlign = ContentAlignment.MiddleCenter;
            title.SetBounds(Dpi.S(16), Dpi.S(14), ClientSize.Width - Dpi.S(32), Dpi.S(28));
            Controls.Add(title);

            Label hint = new Label();
            hint.Text = L("手机与电脑连接同一 Wi-Fi，扫码后可直接发文字、照片和文件。", "Phone and PC on the same Wi-Fi; scan to send text, photos and files.");
            hint.ForeColor = Theme.Hint;
            hint.TextAlign = ContentAlignment.MiddleCenter;
            hint.SetBounds(Dpi.S(18), Dpi.S(44), ClientSize.Width - Dpi.S(36), Dpi.S(34));
            Controls.Add(hint);

            Panel qrWrap = new Panel();
            qrWrap.BackColor = Color.White;
            qrWrap.SetBounds((ClientSize.Width - Dpi.S(240)) / 2, Dpi.S(86), Dpi.S(240), Dpi.S(240));
            qr = new PictureBox();
            qr.Dock = DockStyle.Fill;
            qr.SizeMode = PictureBoxSizeMode.Zoom;
            qr.BackColor = Color.White;
            qrWrap.Controls.Add(qr);
            Controls.Add(qrWrap);

            addr = new Label();
            addr.Font = new Font("Consolas", 9.5f);
            addr.ForeColor = Theme.Text;
            addr.BackColor = Theme.FieldBg;
            addr.BorderStyle = BorderStyle.FixedSingle;
            addr.TextAlign = ContentAlignment.MiddleCenter;
            addr.AutoEllipsis = true;
            addr.SetBounds(Dpi.S(24), Dpi.S(340), ClientSize.Width - Dpi.S(48), Dpi.S(28));
            Controls.Add(addr);

            stat = new Label();
            stat.ForeColor = Theme.Hint;
            stat.TextAlign = ContentAlignment.MiddleCenter;
            stat.SetBounds(Dpi.S(20), Dpi.S(378), ClientSize.Width - Dpi.S(40), Dpi.S(24));
            Controls.Add(stat);

            copyBtn = Ui.ModernButton(L("复制地址", "Copy address"), false);
            copyBtn.SetBounds(Dpi.S(28), Dpi.S(414), Dpi.S(180), Dpi.S(34));
            copyBtn.Click += delegate
            {
                try { Clipboard.SetText(CsWebInbox.Url ?? ""); copyBtn.Text = L("已复制", "Copied"); }
                catch { }
            };
            Controls.Add(copyBtn);

            openSelf = Ui.ModernButton(L("打开「我的设备」", "Open My Device"), true);
            openSelf.SetBounds(ClientSize.Width - Dpi.S(208), Dpi.S(414), Dpi.S(180), Dpi.S(34));
            openSelf.Click += delegate { ChuanShu.OpenChat(CsNet.Uid()); };
            Controls.Add(openSelf);

            Label tip = new Label();
            tip.Text = L("仅局域网可访问；关闭本窗口即停止服务。\n客户端不会上传到互联网。", "LAN only; closing this window stops the service.\nNothing is sent to the internet.");
            tip.ForeColor = Theme.Hint;
            tip.TextAlign = ContentAlignment.MiddleCenter;
            tip.SetBounds(Dpi.S(18), Dpi.S(462), ClientSize.Width - Dpi.S(36), Dpi.S(44));
            Controls.Add(tip);

            Button close = Ui.ModernButton(L("关闭", "Close"), false);
            close.SetBounds((ClientSize.Width - Dpi.S(110)) / 2, Dpi.S(512), Dpi.S(110), Dpi.S(34));
            close.Click += delegate { Close(); };
            Controls.Add(close);

            Load += delegate
            {
                if (!CsWebInbox.Start())
                {
                    stat.Text = L("无法启动本地服务（端口被占用）", "Cannot start local service (port busy)");
                    return;
                }
                RefreshInfo();
            };
            FormClosing += delegate { CsWebInbox.Stop(); try { CsWebInbox.Changed -= OnChanged; } catch { } };
            CsWebInbox.Changed += OnChanged;
        }

        void OnChanged()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)RefreshInfo); } catch { }
        }

        void RefreshInfo()
        {
            if (changing) return;
            changing = true;
            try
            {
                string url = CsWebInbox.Url;
                addr.Text = url;
                stat.Text = L("已收到 " + CsWebInbox.Received + " 条（打开「我的设备」查看）", "Received " + CsWebInbox.Received + " item(s) — open My Device to view");
                Bitmap old = qr.Image as Bitmap;
                if (old != null) { qr.Image = null; try { old.Dispose(); } catch { } }
                qr.Image = QrCode.Render(url, 6, 3);
            }
            catch { }
            finally { changing = false; }
        }
    }

    // 关闭格格传书主窗时的选择：到托盘（默认）或退出应用，可勾选记住
    class CsCloseForm : Form
    {
        public string Choice = "tray";
        public bool Remember;

        public CsCloseForm()
        {
            Text = I18n.T("csCloseTitle");
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(Dpi.S(404), Dpi.S(198));
            BackColor = FQ.Card; ForeColor = FQ.Text;
            Font = new Font("Microsoft YaHei", 9.5f);
            KeyPreview = true;

            Label title = new Label();
            title.Text = I18n.T("csCloseTitle");
            title.ForeColor = FQ.Text;
            title.Font = new Font("Microsoft YaHei", 11.5f, FontStyle.Bold);
            title.SetBounds(Dpi.S(20), Dpi.S(18), Dpi.S(364), Dpi.S(24));
            Controls.Add(title);

            Label body = new Label();
            body.Text = I18n.T("csCloseBody");
            body.ForeColor = FQ.Hint;
            body.Font = new Font("Microsoft YaHei", 9f);
            body.SetBounds(Dpi.S(20), Dpi.S(50), Dpi.S(364), Dpi.S(40));
            Controls.Add(body);

            CheckBox rem = new CheckBox();
            rem.Text = I18n.T("csCloseRemember");
            rem.ForeColor = FQ.Text;
            rem.Font = new Font("Microsoft YaHei", 9f);
            rem.AutoSize = true;
            rem.SetBounds(Dpi.S(20), Dpi.S(102), Dpi.S(260), Dpi.S(22));
            rem.CheckedChanged += delegate { Remember = rem.Checked; };
            Controls.Add(rem);

            Button exit = Ui.ModernButton(I18n.T("csCloseExit"), false);
            exit.SetBounds(Dpi.S(192), Dpi.S(146), Dpi.S(88), Dpi.S(32));
            exit.Click += delegate { Choice = "exit"; DialogResult = DialogResult.OK; Close(); };
            Controls.Add(exit);

            Button tray = Ui.ModernButton(I18n.T("csCloseTray"), true);
            tray.SetBounds(Dpi.S(288), Dpi.S(146), Dpi.S(96), Dpi.S(32));
            tray.Click += delegate { Choice = "tray"; DialogResult = DialogResult.OK; Close(); };
            Controls.Add(tray);

            AcceptButton = tray;
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
        }
    }

    class CsMainForm : Form
    {
        TreeView tree;
        TextBox searchBox;
        Label searchHint;
        Label nameLab, signLab, ipLab;
        TextBox signEdit;
        AvatarView headAvatar;
        Panel content, rail;
        Panel headPanel, searchPanel, bottomPanel;
        Panel searchField;
        Button plusBtn, weatherBtn, skinBtn;
        Button clockBtn;                       // P1-7 时间/农历组件（30s 刷新，仅分钟变化时重绘）
        System.Windows.Forms.Timer clockTick;
        Form skinPopup;
        DateTime skinClosedAt = DateTime.MinValue;
        PictureBox levelPic;
        SwitchTabs tabs;
        int mode = 1;                 // 0 消息 1 联系人
        int contactTab = 0;           // 0 好友 1 群聊
        Button[] railBtns;
        Button railTodo, railMusic, railMore, railNotes, railSearch, railBox;   // 组件抽屉：待办 / 音乐 / 更多 / 便签 / 搜索 / 宝盒
        bool railManageMode;                                            // 更多面板：管理态

        // ---------- 贴边自动隐藏 ----------
        const int AutoPeek = 6;          // 收起后仍露在屏幕顶部的高度
        const int AutoHideDelay = 650;   // 鼠标移开后多久收起
        bool autoHide;
        bool autoHidden;
        int autoDockTop;
        int autoDockLeft;
        int autoAnimTo;
        bool menuOpen;
        System.Windows.Forms.Timer autoAnim;
        System.Windows.Forms.Timer autoWatch;
        DateTime autoLeftAt = DateTime.MinValue;
        public CsMainForm()
        {
            Text = I18n.T("pageChuanshu");
            Icon = Ui.AppIcon();   // 任务栏使用白鸽 logo，避免 WinForms 默认图标
            StartPosition = FormStartPosition.CenterScreen;
            WindowState = FormWindowState.Normal;
            MaximizeBox = false;
            // 默认尺寸按验收截图比例：96 DPI 下 326×716，175% 缩放约 571×1253
            Size = new Size(Dpi.S(326), Dpi.S(716));
            BackColor = FQ.Body; ForeColor = FQ.Text;
            Font = new Font("Microsoft YaHei", 9.5f);
            ShowInTaskbar = true; MinimizeBox = true; MaximizeBox = false;
            Icon = Ui.AppIcon();   // 任务栏/标题栏使用格格坞 logo，避免默认 .NET 方块图标

            BuildUi();
            RefreshContacts();
            CsService.OnPeersChanged += SafeRefresh;
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    string act = AppData.CsCloseAction;
                    if (string.IsNullOrEmpty(act))
                    {
                        using (CsCloseForm d = new CsCloseForm())
                        {
                            if (d.ShowDialog(this) != DialogResult.OK) { e.Cancel = true; return; }
                            act = d.Choice;
                            if (d.Remember) { AppData.CsCloseAction = act; AppData.SaveSettings(); }
                        }
                    }
                    e.Cancel = true;                       // 两种选择都不真正销毁窗口
                    if (act == "exit") BeginInvoke((MethodInvoker)ExitWholeApp);
                    else HideToTray();
                    return;
                }
                CsService.OnPeersChanged -= SafeRefresh; CsShellMenu.Sync(false);
            };
            Activated += delegate { if (autoHidden) AutoShow(); };
            Shown += delegate
            {
                CsUi.HideTitleIcon(this);
                CsWeather.Start(this);
                UpdateWeatherButton();
                CsStore.LoadUi();
                if (CsStore.PanAutoHide) SetAutoHide(true);
                // 新手引导：仅首次打开传书弹一次
                if (!AppData.CsOnboarded)
                    BeginInvoke(new MethodInvoker(delegate { using (CsOnboardForm ob = new CsOnboardForm()) ob.ShowDialog(this); }));
            };
        }

        void SafeRefresh() { try { if (IsHandleCreated) BeginInvoke((MethodInvoker)RefreshContacts); } catch { } }

        // 关闭时留在托盘：隐藏窗口，托盘图标继续接收消息
        void HideToTray()
        {
            Hide();
            try { if (TrayApp.Current != null) TrayApp.Current.ShowToast(I18n.T("pageChuanshu"), I18n.T("csCloseTrayTip")); } catch { }
        }

        // 关闭时退出整个应用（托盘、方格一起退出）
        static void ExitWholeApp()
        {
            try
            {
                if (TrayApp.Current != null) TrayApp.Current.ExitNow();
                else Application.Exit();
            }
            catch { try { Application.Exit(); } catch { } }
        }

        // ================= 贴边自动隐藏 =================
        // 开：窗口贴到屏幕最上沿；鼠标移开一会儿就滑上去，只留 6px 在屏幕边；
        //     鼠标移到屏幕顶部这一条上，再滑下来。
        public void SetAutoHide(bool on)
        {
            autoHide = on;
            CsStore.PanAutoHide = on;
            CsStore.SaveUi();
            if (on)
            {
                autoHidden = false;
                StartPosition = FormStartPosition.Manual;
                Rectangle scr = Screen.FromControl(this).Bounds;
                autoDockTop = scr.Top;
                autoDockLeft = Math.Max(scr.Left + 8, Math.Min(Left, scr.Right - Width - 8));
                Left = autoDockLeft;
                Top = autoDockTop;
                if (autoWatch == null)
                {
                    autoWatch = new System.Windows.Forms.Timer();
                    autoWatch.Interval = 120;
                    autoWatch.Tick += AutoWatchTick;
                }
                autoWatch.Start();
            }
            else
            {
                if (autoWatch != null) autoWatch.Stop();
                if (autoAnim != null) autoAnim.Stop();
                Rectangle scr = Screen.FromControl(this).Bounds;
                if (autoHidden || Top < scr.Top)
                {
                    autoHidden = false;
                    autoLeftAt = DateTime.MinValue;
                    autoDockTop = scr.Top;
                    autoDockLeft = Math.Max(scr.Left, Math.Min(Left, scr.Right - Width));
                    Left = autoDockLeft;
                    Top = scr.Top;
                }
            }
        }

        void AutoAnimTo(int top)
        {
            autoAnimTo = top;
            if (autoAnim == null)
            {
                autoAnim = new System.Windows.Forms.Timer();
                autoAnim.Interval = 15;
                autoAnim.Tick += AutoAnimTick;
            }
            autoAnim.Start();
        }

        void AutoAnimTick(object s, EventArgs e)
        {
            int d = autoAnimTo - Top;
            if (Math.Abs(d) <= 5) { Top = autoAnimTo; autoAnim.Stop(); return; }
            int step = Math.Max(6, Math.Abs(d) / 3);
            Top += d > 0 ? step : -step;
        }

        bool InPeekZone(Point p)
        {
            Rectangle scr = Screen.FromControl(this).Bounds;
            // 屏幕最上沿一条，横向放宽一点，鼠标扫过去就能带出来
            return p.Y <= scr.Top + 4 && p.X >= Left - 80 && p.X <= Right + 80;
        }

        void AutoWatchTick(object s, EventArgs e)
        {
            if (!autoHide || !Visible || WindowState != FormWindowState.Normal) return;
            if (menuOpen || Modal || Control.MouseButtons != MouseButtons.None) return;
            Point p = Cursor.Position;
            if (autoHidden)
            {
                if (InPeekZone(p)) AutoShow();
                return;
            }
            bool inside = Bounds.Contains(p) || InPeekZone(p);
            if (inside)
            {
                autoLeftAt = DateTime.MinValue;
                if (autoAnim == null || !autoAnim.Enabled)
                {
                    Rectangle scr = Screen.FromControl(this).Bounds;
                    autoDockLeft = Left;
                    // 只记录完整可见的位置，绝不把滑出动画中途的负坐标记成停靠点
                    autoDockTop = Math.Max(scr.Top, Top);
                }
                return;
            }
            if (autoLeftAt == DateTime.MinValue) autoLeftAt = DateTime.Now;
            else if ((DateTime.Now - autoLeftAt).TotalMilliseconds >= AutoHideDelay) AutoHideNow();
        }

        void AutoHideNow()
        {
            if (!autoHide || autoHidden) return;
            if (autoAnim != null && autoAnim.Enabled) autoAnim.Stop();
            autoHidden = true;
            Rectangle scr = Screen.FromControl(this).Bounds;
            if (autoDockTop < scr.Top || autoDockTop > scr.Bottom - Dpi.S(60)) autoDockTop = scr.Top;
            autoDockLeft = Math.Max(scr.Left, Math.Min(autoDockLeft, scr.Right - Width));
            AutoAnimTo(scr.Top - Height + AutoPeek);
        }

        void AutoShow()
        {
            if (!autoHidden) return;
            autoHidden = false;
            autoLeftAt = DateTime.MinValue;
            Rectangle scr = Screen.FromControl(this).Bounds;
            if (autoDockTop < scr.Top || autoDockTop > scr.Bottom - Dpi.S(60)) autoDockTop = scr.Top;
            autoDockLeft = Math.Max(scr.Left, Math.Min(autoDockLeft, scr.Right - Width));
            Left = autoDockLeft;
            AutoAnimTo(autoDockTop);
        }

        public static void ApplyWeather()
        {
            foreach (Form f in Application.OpenForms)
            {
                CsMainForm m = f as CsMainForm;
                if (m != null) { try { m.UpdateWeatherButton(); } catch { } }
            }
        }

        ToolTip weatherTipTip, levelTipTip;

        void UpdateWeatherButton()
        {
            if (weatherBtn == null) return;
            CsWeatherInfo w = CsWeather.Current;
            if (weatherTipTip == null) weatherTipTip = new ToolTip();
            if (w == null || string.IsNullOrEmpty(w.Temp)) weatherTipTip.SetToolTip(weatherBtn, I18n.T("csMenuTooltip"));
            else weatherTipTip.SetToolTip(weatherBtn, (string.IsNullOrEmpty(w.City) ? "" : w.City + " · ") + w.Text + " " + w.Temp + I18n.T("csWeatherTipSuffix"));
            weatherBtn.Invalidate();
        }

        Button RailButton(string key)
        {
            Button b = new Button();
            b.Text = key == "+" ? "+" : ""; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.Font = new Font("Microsoft YaHei", 14f);
            b.ForeColor = FQ.Hint; b.BackColor = FQ.Panel;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = FQ.Highlight;
            b.Size = new Size(Dpi.S(40), Dpi.S(40));
            b.TextAlign = ContentAlignment.MiddleCenter;
            if (key != "+" && key != "")
            {
                b.Paint += delegate(object s, PaintEventArgs pe)
                {
                    PaintRailIcon(pe.Graphics, b.ClientRectangle, key, b.ForeColor);
                };
            }
            return b;
        }

        // 侧栏统一矢量图标：不依赖系统 Emoji 字体，Win7 也能清晰显示
        static GraphicsPath RailRound(RectangleF r, float rad)
        {
            float d = rad * 2f;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void PaintRailIcon(Graphics g, Rectangle bounds, string kind, Color col)
        {
            if (kind == null || kind == "") return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float k = Dpi.S(20) / 24f;
            GraphicsState st = g.Save();
            g.TranslateTransform(bounds.Width / 2f, bounds.Height / 2f);
            g.ScaleTransform(k, k);
            using (Pen pen = new Pen(col, 1.75f))
            using (SolidBrush brush = new SolidBrush(col))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case "chat":
                        using (GraphicsPath p = RailRound(new RectangleF(-9f, -8.5f, 18f, 13.5f), 4f))
                            g.DrawPath(pen, p);
                        g.DrawLines(pen, new PointF[] { new PointF(-3.2f, 5f), new PointF(-5.2f, 9.2f), new PointF(1.6f, 5f) });
                        g.FillEllipse(brush, -4.6f, -2.8f, 2.3f, 2.3f);
                        g.FillEllipse(brush, -1.1f, -2.8f, 2.3f, 2.3f);
                        g.FillEllipse(brush, 2.4f, -2.8f, 2.3f, 2.3f);
                        break;
                    case "person":
                        g.DrawEllipse(pen, -3.9f, -8.2f, 7.8f, 7.8f);
                        using (GraphicsPath p = new GraphicsPath())
                        {
                            p.AddBezier(-7.6f, 8.8f, -7.6f, 3.2f, -4.2f, 1.2f, 0f, 1.2f);
                            p.AddBezier(0f, 1.2f, 4.2f, 1.2f, 7.6f, 3.2f, 7.6f, 8.8f);
                            p.CloseFigure();
                            g.DrawPath(pen, p);
                        }
                        break;
                    case "calendar":
                        using (GraphicsPath p = RailRound(new RectangleF(-8.4f, -7.2f, 16.8f, 15.2f), 2.6f))
                            g.DrawPath(pen, p);
                        g.DrawLine(pen, -4.6f, -9.4f, -4.6f, -5.4f);
                        g.DrawLine(pen, 4.6f, -9.4f, 4.6f, -5.4f);
                        g.DrawLine(pen, -8.4f, -1.9f, 8.4f, -1.9f);
                        g.FillEllipse(brush, -5.1f, 1.4f, 2.2f, 2.2f);
                        g.FillEllipse(brush, -1.1f, 1.4f, 2.2f, 2.2f);
                        g.FillEllipse(brush, 2.9f, 1.4f, 2.2f, 2.2f);
                        g.FillEllipse(brush, -5.1f, 5.1f, 2.2f, 2.2f);
                        g.FillEllipse(brush, -1.1f, 5.1f, 2.2f, 2.2f);
                        break;
                    case "music":
                        g.DrawLine(pen, -2.6f, 5.6f, -2.6f, -7.4f);
                        g.DrawLine(pen, 5.8f, 3.6f, 5.8f, -5.8f);
                        g.DrawLine(pen, -2.6f, -7.4f, 5.8f, -5.8f);
                        g.FillEllipse(brush, -6.4f, 4.4f, 5.0f, 3.6f);
                        g.FillEllipse(brush, 2.0f, 2.4f, 5.0f, 3.6f);
                        break;
                    case "notes":
                        using (GraphicsPath p = RailRound(new RectangleF(-7.2f, -8.6f, 14.4f, 17.2f), 2.4f))
                            g.DrawPath(pen, p);
                        g.DrawLine(pen, -3.6f, -3.6f, 3.6f, -3.6f);
                        g.DrawLine(pen, -3.6f, 0.2f, 3.6f, 0.2f);
                        g.DrawLine(pen, -3.6f, 4.0f, 1.6f, 4.0f);
                        break;
                    case "search":
                        g.DrawEllipse(pen, -8.2f, -8.2f, 12.2f, 12.2f);
                        using (Pen hp = new Pen(col, 2.3f))
                        {
                            hp.StartCap = LineCap.Round; hp.EndCap = LineCap.Round;
                            g.DrawLine(hp, 2.8f, 2.8f, 8.2f, 8.2f);
                        }
                        break;
                    case "box":
                        using (GraphicsPath p = RailRound(new RectangleF(-8.2f, -4.8f, 16.4f, 12.4f), 2.4f))
                            g.DrawPath(pen, p);
                        g.DrawLines(pen, new PointF[] { new PointF(-3.8f, -4.8f), new PointF(-3.8f, -8.2f), new PointF(3.8f, -8.2f), new PointF(3.8f, -4.8f) });
                        g.DrawLine(pen, -2.4f, 0.4f, 2.4f, 0.4f);
                        break;
                }
            }
            g.Restore(st);
        }

        void PaintRail()
        {
            if (railBtns == null) return;
            for (int i = 0; i < railBtns.Length; i++)
            {
                bool on = i == mode;
                railBtns[i].ForeColor = on ? FQ.Accent : FQ.Hint;
                railBtns[i].BackColor = on ? FQ.Highlight : FQ.Panel;
                railBtns[i].Invalidate();
            }
        }

        // 侧栏组件按钮动态竖排：待办/音乐/便签/搜索（按钉选）+ 更多
        void LayoutRailWidgets()
        {
            int y = 104, step = 46;
            Button[] seq = { railTodo, railMusic, railNotes, railSearch, railBox };
            foreach (Button b in seq)
            {
                if (b == null) continue;
                if (b.Visible) { b.Location = new Point(Dpi.S(3), Dpi.S(y)); y += step; }
            }
            if (railMore != null) railMore.Location = new Point(Dpi.S(3), Dpi.S(y + 4));
        }

        // 组件显隐随偏好设置同步：待办 / 音乐 / 便签 / 搜索 / 天气
        internal void UpdateRailWidgets()
        {
            if (railTodo != null) { railTodo.Visible = AppData.EventsEnabled; railTodo.Invalidate(); }
            if (railMusic != null) railMusic.Visible = AppData.MusicEnabled;
            if (railNotes != null) railNotes.Visible = AppData.RailNotes;
            if (railSearch != null) railSearch.Visible = AppData.RailSearch;
            if (railBox != null) railBox.Visible = AppData.BoxEnabled;
            if (weatherBtn != null) weatherBtn.Visible = AppData.ShowWeather && !AppData.IntranetMode;
            LayoutRailWidgets();
        }

        void OpenRailMore()
        {
            try { using (RailMoreForm f = new RailMoreForm(this)) f.ShowDialog(this); }
            catch (Exception ex) { AppData.Log("更多面板失败：" + ex.Message); }
            UpdateRailWidgets();
        }

        // RailMoreForm 确定时调用：切换某功能是否钉到侧栏（写回同一份开关，与偏好设置同步）
        internal void SetFeaturePinned(string id, bool on)
        {
            switch (id)
            {
                case "todo": AppData.EventsEnabled = on; if (TrayApp.Current != null) TrayApp.Current.RefreshEventEntry(); break;
                case "weather": AppData.ShowWeather = on; break;
                case "music": AppData.MusicEnabled = on; if (TrayApp.Current != null) { TrayApp.Current.RefreshMusicEntry(); Music.CloseIfDisabled(); } break;
                case "notes": AppData.RailNotes = on; break;
                case "search": AppData.RailSearch = on; break;
                case "box": AppData.BoxEnabled = on; if (TrayApp.Current != null) TrayApp.Current.RefreshBoxEntry(); break;
            }
            AppData.SaveSettings();
            ChuanShu.RefreshWidgets();
        }

        void LayoutMain()
        {
            if (rail == null || content == null) return;
            // Chrome 自绘标题条占顶部 34px；绝对定位重排时必须留出，否则资料头部被标题条盖住
            int oy = Chrome.TitleH(this);
            rail.SetBounds(0, oy, rail.Width, Math.Max(0, ClientSize.Height - oy));
            content.Bounds = new Rectangle(rail.Width, oy, Math.Max(0, ClientSize.Width - rail.Width), Math.Max(0, ClientSize.Height - oy));
        }

        void LayoutContent(Panel header, Panel search, Panel bottom)
        {
            int w = content.ClientSize.Width, h = content.ClientSize.Height;
            header.Width = w; search.Width = w;
            bool showTabs = mode == 1 && tabs != null;
            if (tabs != null)
            {
                tabs.Visible = showTabs;
                tabs.SetBounds(0, header.Height + search.Height, w, Dpi.S(34));
            }
            int top = header.Height + search.Height + (showTabs ? tabs.Height : 0);
            bottom.SetBounds(0, h - Dpi.S(38), w, Dpi.S(38));
            tree.SetBounds(Dpi.S(6), top + Dpi.S(6), w - Dpi.S(12), h - top - Dpi.S(38) - Dpi.S(12));
            if (nameLab != null)
            {
                // 昵称可用宽度随面板拉宽而增加，放不下时由 AutoEllipsis 显示 ...
                int nw = Math.Max(Dpi.S(40), w - Dpi.S(64) - Dpi.S(74));
                nameLab.SetBounds(Dpi.S(64), Dpi.S(14), nw, Dpi.S(22));
            }
            if (levelPic != null && nameLab != null)
                levelPic.Location = new Point(Dpi.S(64) + CsUi.NickTextWidth(nameLab) + Dpi.S(5), Dpi.S(9));
            if (signLab != null) signLab.Width = Math.Max(Dpi.S(40), w - Dpi.S(64) - Dpi.S(30));
            if (ipLab != null) ipLab.Width = Math.Max(Dpi.S(40), w - Dpi.S(64));            if (plusBtn != null) plusBtn.Location = new Point(w - Dpi.S(42), Dpi.S(9));
            if (skinBtn != null) skinBtn.Location = new Point(w - Dpi.S(30), Dpi.S(8));
            if (searchField != null) searchField.SetBounds(Dpi.S(10), Dpi.S(9), w - Dpi.S(10) - Dpi.S(48), Dpi.S(28));
        }

        // 换肤按钮图标：一件小衣服，填充当前皮肤主色；缩小到按钮内约 2/3，避免撑满顶栏
        void PaintSkinButton(object s, PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            GraphicsState st = g.Save();
            float bw = skinBtn.Width, bh = skinBtn.Height;
            float k = Math.Min(bw / 26f, bh / 26f) * 0.80f;
            float tx = (bw - 22f * k) / 2f - 2f * k;
            float ty = (bh - 20f * k) / 2f - 2f * k;
            using (Matrix mx = new Matrix(k, 0, 0, k, tx, ty))
            {
                g.Transform = mx;
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddLine(9, 4, 5, 6); p.AddLine(5, 6, 2, 10); p.AddLine(2, 10, 5, 13);
                    p.AddLine(5, 13, 7, 11); p.AddLine(7, 11, 7, 22); p.AddLine(7, 22, 19, 22);
                    p.AddLine(19, 22, 19, 11); p.AddLine(19, 11, 21, 13); p.AddLine(21, 13, 24, 10);
                    p.AddLine(24, 10, 21, 6); p.AddLine(21, 6, 17, 4);
                    p.AddArc(9, 2, 8, 6, 0, 180);
                    p.CloseFigure();
                    using (SolidBrush b = new SolidBrush(FQ.Accent)) g.FillPath(b, p);
                    using (Pen pen = new Pen(FQ.Hint, 1.4f)) g.DrawPath(pen, p);
                }
            }
            g.Restore(st);
        }

        // 换肤面板：仿飞秋下拉调色板，点选即时应用到所有传书窗口
        void PickSkin()
        {
            // 点击按钮本身会让已打开的浮层失活关闭，这里短暂抑制，避免"闪一下又打开"
            if ((DateTime.Now - skinClosedAt).TotalMilliseconds < 350) return;
            if (skinPopup != null && !skinPopup.IsDisposed) return;

            Form f = new Form();
            f.FormBorderStyle = FormBorderStyle.None;
            f.ShowInTaskbar = false;
            f.StartPosition = FormStartPosition.Manual;
            f.BackColor = FQ.Card;
            f.Padding = new Padding(1);

            int w = Dpi.S(360);
            Label title = new Label();
            title.AutoSize = false;
            title.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            title.ForeColor = FQ.Text;
            title.BackColor = FQ.Card;
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.Text = I18n.T("csSkinTitle") + " · " + ChatSkin.Label(ChatSkin.Current);
            title.SetBounds(Dpi.S(12), Dpi.S(6), w - Dpi.S(90), Dpi.S(24));
            f.Controls.Add(title);

            Label hint = new Label();
            hint.AutoSize = false;
            hint.Font = new Font("Microsoft YaHei", 8f);
            hint.ForeColor = FQ.Hint;
            hint.BackColor = FQ.Card;
            hint.TextAlign = ContentAlignment.MiddleRight;
            hint.Text = I18n.T("csSkinHint");
            hint.SetBounds(w - Dpi.S(140), Dpi.S(6), Dpi.S(128), Dpi.S(24));
            f.Controls.Add(hint);

            Label moreLabel = new Label();
            SkinPicker picker = new SkinPicker();
            picker.Selected = ChatSkin.Current.Key;
            int skExtra = SkinPicker.ExtraHeight();
            picker.SetBounds(Dpi.S(12), Dpi.S(34), w - Dpi.S(24), Dpi.S(204 + skExtra));
            picker.SelectedChanged += delegate
            {
                AppData.CsSkin = picker.Selected;
                AppData.SaveSettings();
                ChuanShu.ApplySkin();
                title.Text = I18n.T("csSkinTitle") + " · " + ChatSkin.Label(ChatSkin.Current);
                f.BackColor = FQ.Card;
                title.BackColor = FQ.Card; hint.BackColor = FQ.Card; moreLabel.BackColor = FQ.Card;
                f.Invalidate(true);
            };
            f.Controls.Add(picker);

            moreLabel.AutoSize = false;
            moreLabel.Font = new Font("Microsoft YaHei", 8.5f);
            moreLabel.ForeColor = FQ.Accent;
            moreLabel.BackColor = FQ.Card;
            moreLabel.TextAlign = ContentAlignment.MiddleLeft;
            moreLabel.Text = I18n.T("csSkinMore");
            moreLabel.Cursor = Cursors.Hand;
            moreLabel.SetBounds(Dpi.S(12), Dpi.S(244 + skExtra), w - Dpi.S(24), Dpi.S(26));
            moreLabel.Click += delegate { f.Close(); ChuanShu.OpenSettings(); };
            f.Controls.Add(moreLabel);

            f.ClientSize = new Size(w, Dpi.S(280 + skExtra));
            f.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen pen = new Pen(FQ.Border, 1)) pe.Graphics.DrawRectangle(pen, 0, 0, f.Width - 1, f.Height - 1);
            };

            Rectangle scr = Screen.FromControl(this).WorkingArea;
            Point p = skinBtn.PointToScreen(new Point(0, skinBtn.Height + Dpi.S(3)));
            int fx = p.X + skinBtn.Width - w;
            int fy = p.Y;
            if (fx < scr.Left + 8) fx = scr.Left + 8;
            if (fx + w > scr.Right - 8) fx = scr.Right - w - 8;
            if (fy + f.Height > scr.Bottom - 8) fy = scr.Top + 8;
            f.Location = new Point(fx, fy);
            f.Deactivate += delegate { if (picker.ModalOpen) return; f.Close(); };
            f.FormClosed += delegate { if (skinPopup == f) skinPopup = null; skinClosedAt = DateTime.Now; };
            skinPopup = f;
            f.Show(this);
        }

        void ShowMainMenu(Button anchor)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            if (!AppData.IntranetMode)
                AddItem(m, I18n.T("csWeatherCity") + (string.IsNullOrEmpty(AppData.WeatherCityManual) ? I18n.T("csAutoLoc") : AppData.WeatherCityManual), delegate { SetWeatherCity(); });
            AddItem(m, I18n.T("csProfile"), delegate { ChuanShu.OpenProfile(); });
            AddItem(m, I18n.T("csFriendMgr"), delegate { ChuanShu.OpenFriendManager(); });
            AddItem(m, I18n.T("csBroadcast"), delegate { PromptBroadcast(); });
            AddItem(m, I18n.T("csNewGroup"), delegate { NewGroup(); });
            ToolStripMenuItem ah = new ToolStripMenuItem(I18n.T("csDockHide"));
            ah.Checked = autoHide;
            ah.Click += delegate { SetAutoHide(!autoHide); };
            m.Items.Add(ah);
            AddItem(m, I18n.T("csExit"), delegate { ChuanShu.ExitCs(); });
            Ui.StyleMenuLight(m);   // 左下角菜单固定白底深字，不与深色偏好面板一起变黑
            m.Closed += delegate { menuOpen = false; };
            menuOpen = true;
            m.Show(anchor, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
        }

        void BuildUi()
        {
            // 左侧竖排图标栏
            rail = new Panel();
            rail.Dock = DockStyle.Left; rail.Width = Dpi.S(46); rail.BackColor = FQ.Panel;
            Controls.Add(rail);

            string[] sym = { "chat", "person" };
            railBtns = new Button[2];
            for (int i = 0; i < 2; i++)
            {
                Button rb = RailButton(sym[i]);
                rb.Location = new Point(Dpi.S(3), Dpi.S(12 + i * 46));
                int mi = i;
                rb.Click += delegate { mode = mi; PaintRail(); RefreshContacts(); Relayout(); };
                rail.Controls.Add(rb);
                railBtns[i] = rb;
            }
            // 组件抽屉：待办 / 音乐 / 更多（常驻最左侧竖排，点击打开组件；显隐与偏好设置同步）
            railTodo = RailButton("calendar");
            railTodo.Click += delegate { if (TrayApp.Current != null) TrayApp.Current.OpenCalendar(); if (railTodo != null) railTodo.Invalidate(); };
            railTodo.Paint += delegate(object s, PaintEventArgs pe)
            {
                int c = 0; try { c = Reminders.TodayOpenCount(); } catch { }
                if (c <= 0) return;
                Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                string t = c > 9 ? "9+" : c.ToString();
                using (Font fb = new Font("Microsoft YaHei", 7.5f, FontStyle.Bold))
                {
                    int d = Dpi.S(16);
                    Rectangle br = new Rectangle(railTodo.Width - d - Dpi.S(1), Dpi.S(1), d, d);
                    using (SolidBrush bb = new SolidBrush(Color.FromArgb(224, 80, 63))) g.FillEllipse(bb, br);
                    TextRenderer.DrawText(g, t, fb, br, Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            };
            rail.Controls.Add(railTodo);

            railMusic = RailButton("music");
            railMusic.Click += delegate { if (TrayApp.Current != null) TrayApp.Current.OpenMusic(); };
            rail.Controls.Add(railMusic);

            railNotes = RailButton("notes");
            railNotes.Click += delegate { try { Notes.ShowHub(); } catch { } };
            rail.Controls.Add(railNotes);

            railSearch = RailButton("search");
            railSearch.Click += delegate { if (TrayApp.Current != null) TrayApp.Current.Search(); };
            rail.Controls.Add(railSearch);

            railBox = RailButton("box");
            railBox.Click += delegate { if (TrayApp.Current != null) TrayApp.Current.OpenBox(); };
            rail.Controls.Add(railBox);

            railMore = RailButton("");
            railMore.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                bool hot = railMore.ClientRectangle.Contains(railMore.PointToClient(Cursor.Position));
                using (SolidBrush b = new SolidBrush(hot ? FQ.Accent : FQ.Hint))
                {
                    int step = Dpi.S(7), rr = Math.Max(1, Dpi.S(2));
                    int x0 = railMore.Width / 2 - step, y0 = railMore.Height / 2 - step;
                    for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++)
                        g.FillEllipse(b, x0 + i * step - rr, y0 + j * step - rr, rr * 2, rr * 2);
                }
            };
            railMore.Click += delegate { OpenRailMore(); };
            rail.Controls.Add(railMore);
            LayoutRailWidgets();
            UpdateRailWidgets();
            Activated += delegate { UpdateRailWidgets(); };

            // 左下角：天气 / 菜单（联网显示当地天气，断网只显示 ≡）
            weatherBtn = new Button();
            weatherBtn.FlatStyle = FlatStyle.Flat; weatherBtn.Cursor = Cursors.Hand;
            weatherBtn.FlatAppearance.BorderSize = 0;
            weatherBtn.FlatAppearance.MouseOverBackColor = FQ.Highlight;
            weatherBtn.BackColor = FQ.Panel; weatherBtn.ForeColor = FQ.Hint;
            weatherBtn.Font = new Font("Segoe UI Symbol", 8.25f);
            weatherBtn.Text = "";
            weatherBtn.SetBounds(Dpi.S(3), rail.Height - Dpi.S(52), rail.Width - Dpi.S(6), Dpi.S(44));
            weatherBtn.Click += delegate { ShowMainMenu(weatherBtn); };
            weatherBtn.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                CsWeatherInfo w = CsWeather.Current;
                Color c = FQ.Text;
                if (w == null || string.IsNullOrEmpty(w.Temp))
                {
                    using (Font f = new Font("Segoe UI", 13f))
                        TextRenderer.DrawText(g, "≡", f, weatherBtn.ClientRectangle, FQ.Hint,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                else
                {
                    Rectangle iconR = new Rectangle((weatherBtn.Width - Dpi.S(24)) / 2, Dpi.S(3), Dpi.S(24), Dpi.S(24));
                    Rectangle botR = new Rectangle(0, Dpi.S(26), weatherBtn.Width, Dpi.S(16));
                    try { CsUi.DrawWeatherIcon(g, iconR, w.Glyph); }
                    catch { }
                    using (Font ft = new Font("Microsoft YaHei", 8.25f))
                        TextRenderer.DrawText(g, w.Temp, ft, botR, c,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            };
            rail.Controls.Add(weatherBtn);
            weatherBtn.Visible = AppData.ShowWeather && !AppData.IntranetMode;   // P1-7 天气组件开关（内网模式隐藏）

            // P1-7 时间组件：30 秒一次，只在分钟变化时更新文本（极低开销），关闭时不创建定时器
            if (AppData.ShowClock)
            {
                clockBtn = new Button();
                clockBtn.FlatStyle = FlatStyle.Flat; clockBtn.Cursor = Cursors.Hand;
                clockBtn.FlatAppearance.BorderSize = 0;
                clockBtn.FlatAppearance.MouseOverBackColor = FQ.Highlight;
                clockBtn.BackColor = FQ.Panel; clockBtn.ForeColor = FQ.Text;
                clockBtn.Font = new Font("Segoe UI", 9f);
                clockBtn.SetBounds(Dpi.S(3), rail.Height - Dpi.S(96), rail.Width - Dpi.S(6), Dpi.S(40));
                clockBtn.Click += delegate { ShowMainMenu(clockBtn); };
                string lastMin = "";
                clockTick = new System.Windows.Forms.Timer(); clockTick.Interval = 30000;
                clockTick.Tick += delegate
                {
                    if (clockBtn == null || clockBtn.IsDisposed) return;
                    string mm = DateTime.Now.ToString("HH:mm");
                    if (mm == lastMin) return;
                    lastMin = mm;
                    clockBtn.Text = mm;
                };
                clockBtn.Text = DateTime.Now.ToString("HH:mm");
                lastMin = clockBtn.Text;
                clockTick.Start();
                rail.Controls.Add(clockBtn);
            }

            rail.Resize += delegate
            {
                weatherBtn.SetBounds(Dpi.S(3), rail.Height - Dpi.S(52), rail.Width - Dpi.S(6), Dpi.S(44));
                if (clockBtn != null) clockBtn.SetBounds(Dpi.S(3), rail.Height - Dpi.S(96), rail.Width - Dpi.S(6), Dpi.S(40));
            };

            content = new Panel();
            content.BackColor = FQ.Body;
            Controls.Add(content);

            // 顶部资料区
            Panel header = new Panel();
            headPanel = header;
            header.Location = new Point(0, 0); header.Height = Dpi.S(78); header.BackColor = FQ.Head;
            header.Paint += delegate(object s, PaintEventArgs e) { e.Graphics.DrawLine(new Pen(FQ.Border), 0, header.Height - 1, header.Width, header.Height - 1); };
            content.Controls.Add(header);

            headAvatar = new AvatarView();
            headAvatar.Size = new Size(Dpi.S(40), Dpi.S(40));
            headAvatar.Location = new Point(Dpi.S(14), Dpi.S(16));
            headAvatar.ShowArrows = true;
            headAvatar.OnSwitch = delegate(bool female) { CsUi.SwitchFigure("self", female); };
            new ToolTip().SetToolTip(headAvatar, I18n.T("csAvatarSwitch"));
            header.Controls.Add(headAvatar);
            headAvatar.Cursor = Cursors.Hand;
            headAvatar.DoubleClick += delegate { ChuanShu.OpenProfile(); };

            nameLab = new Label();
            nameLab.ForeColor = FQ.Text; nameLab.Font = new Font("Microsoft YaHei", 11f, FontStyle.Bold);
            nameLab.AutoSize = false; nameLab.AutoEllipsis = true;
            nameLab.TextAlign = ContentAlignment.MiddleLeft;
            nameLab.SetBounds(Dpi.S(64), Dpi.S(14), Dpi.S(200), Dpi.S(22));
            nameLab.Cursor = Cursors.Hand;
            nameLab.DoubleClick += delegate { ChuanShu.OpenProfile(); };
            header.Controls.Add(nameLab);

            signLab = new Label();
            signLab.ForeColor = FQ.Hint; signLab.AutoSize = false; signLab.AutoEllipsis = true;
            signLab.SetBounds(Dpi.S(64), Dpi.S(38), Dpi.S(200), Dpi.S(18));
            signLab.Cursor = Cursors.Hand;
            signLab.Click += delegate { BeginSignEdit(); };
            new ToolTip().SetToolTip(signLab, I18n.T("csSignTip"));
            header.Controls.Add(signLab);

            ipLab = new Label();
            ipLab.ForeColor = FQ.Hint; ipLab.Location = new Point(Dpi.S(64), Dpi.S(58));
            ipLab.AutoSize = false; ipLab.Height = Dpi.S(18); ipLab.AutoEllipsis = true;
            header.Controls.Add(ipLab);

            // 名字右侧的格格坞等级徽章
            levelPic = new PictureBox();
            levelPic.Size = new Size(Dpi.S(26), Dpi.S(26));
            levelPic.SizeMode = PictureBoxSizeMode.Zoom;
            levelPic.BackColor = Color.Transparent;
            levelPic.Location = new Point(Dpi.S(64), Dpi.S(9));
            header.Controls.Add(levelPic);

            // 右上角换肤按钮：参考飞秋标题栏的换肤入口，点击弹出配色面板
            skinBtn = new Button();
            skinBtn.FlatStyle = FlatStyle.Flat;
            skinBtn.Cursor = Cursors.Hand;
            skinBtn.BackColor = FQ.Head;
            skinBtn.ForeColor = FQ.Hint;
            skinBtn.FlatAppearance.BorderSize = 0;
            skinBtn.FlatAppearance.MouseOverBackColor = FQ.Highlight;
            skinBtn.Size = new Size(Dpi.S(22), Dpi.S(22));
            skinBtn.Location = new Point(header.Width - Dpi.S(30), Dpi.S(8));
            skinBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            skinBtn.Paint += PaintSkinButton;
            skinBtn.Click += delegate { PickSkin(); };
            new ToolTip().SetToolTip(skinBtn, I18n.T("csSkinTip"));
            header.Controls.Add(skinBtn);

            // 搜索行：QQ 式浅灰圆角输入条 + 右侧加号
            searchPanel = new Panel();
            searchPanel.Location = new Point(0, header.Height); searchPanel.Height = Dpi.S(46); searchPanel.BackColor = FQ.White;
            content.Controls.Add(searchPanel);

            searchField = new SearchFieldPanel();
            searchPanel.Controls.Add(searchField);

            searchBox = new TextBox();
            searchBox.BackColor = FQ.FieldBg;
            searchBox.ForeColor = FQ.Text;
            searchBox.BorderStyle = BorderStyle.None;
            searchBox.TextChanged += delegate { RefreshContacts(); UpdateSearchHint(); };
            searchBox.GotFocus += delegate { ((SearchFieldPanel)searchField).Active = true; searchField.Invalidate(); UpdateSearchHint(); };
            searchBox.LostFocus += delegate { ((SearchFieldPanel)searchField).Active = false; searchField.Invalidate(); UpdateSearchHint(); };
            searchField.Controls.Add(searchBox);

            searchHint = new Label();
            searchHint.Text = I18n.T("csSearch");
            searchHint.ForeColor = FQ.Hint;
            searchHint.BackColor = searchBox.BackColor;
            searchHint.AutoSize = false;
            searchHint.TextAlign = ContentAlignment.MiddleLeft;
            searchHint.Font = new Font("Microsoft YaHei", 9f);
            searchHint.Cursor = Cursors.IBeam;
            searchHint.Click += delegate { searchBox.Focus(); };
            searchField.Controls.Add(searchHint);
            searchHint.BringToFront();
            searchField.Resize += delegate
            {
                int fw = searchField.ClientSize.Width, fh = searchField.ClientSize.Height;
                searchBox.SetBounds(Dpi.S(11), (fh - Dpi.S(18)) / 2, Math.Max(Dpi.S(20), fw - Dpi.S(22)), Dpi.S(18));
                searchHint.SetBounds(Dpi.S(12), 0, Math.Max(Dpi.S(40), fw - Dpi.S(24)), fh);
            };

            plusBtn = RailButton("+");
            plusBtn.Size = new Size(Dpi.S(30), Dpi.S(28));
            plusBtn.BackColor = FQ.White;
            plusBtn.FlatAppearance.BorderColor = FQ.Border;
            plusBtn.FlatAppearance.BorderSize = 1;
            plusBtn.ForeColor = FQ.Accent;
            plusBtn.Click += delegate { NewGroup(); };
            new ToolTip().SetToolTip(plusBtn, I18n.T("csNewGroup"));
            searchPanel.Controls.Add(plusBtn);

            // 联系人面板内的“好友 / 群聊”切换
            tabs = new SwitchTabs();
            tabs.Items = new string[] { I18n.T("csTabFriends"), I18n.T("csTabGroups") };
            tabs.Selected = contactTab;
            tabs.SelectedChanged += delegate
            {
                contactTab = tabs.Selected;
                UpdateSearchHint();
                RefreshContacts();
            };
            content.Controls.Add(tabs);

            // 列表
            tree = new TreeView();
            tree.DrawMode = TreeViewDrawMode.OwnerDrawText;   // S2：QQ 式自绘行（头像+状态点+昵称+签名）
            tree.ItemHeight = Dpi.S(48);
            tree.Indent = Dpi.S(14);
            tree.BackColor = FQ.White; tree.BorderStyle = BorderStyle.None; tree.ForeColor = FQ.Text;
            tree.HideSelection = false;
            tree.ShowNodeToolTips = true;
            tree.DrawNode += Tree_DrawNode;
            tree.DoubleClick += delegate { OnDoubleClick(); };
            tree.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right) return;
                TreeNode hit = tree.GetNodeAt(e.X, e.Y);
                if (hit != null) tree.SelectedNode = hit;
            };
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Opening += delegate { BuildMenu(menu); };
            Ui.StyleMenu(menu);
            tree.ContextMenuStrip = menu;
            content.Controls.Add(tree);

            bottomPanel = new Panel();
            bottomPanel.BackColor = FQ.Panel;
            content.Controls.Add(bottomPanel);

            Resize += delegate { LayoutMain(); Relayout(); };
            LayoutMain();
            content.Resize += delegate { Relayout(); };
            Relayout();
            PaintRail();
            RefreshHeader();
            UpdateSearchHint();
        }

        void Relayout()
        {
            if (headPanel == null || searchPanel == null || bottomPanel == null) return;
            LayoutContent(headPanel, searchPanel, bottomPanel);
            if (tabs != null) tabs.BringToFront();
            if (tree != null) tree.BringToFront();
        }

        public void RefreshHeader()
        {
            CsPeer self = CsStore.SelfPeer();
            nameLab.Text = CsNet.DisplayName();
            nameLab.ForeColor = CsUi.RankColor(Level.Index());   // 昵称按等级着色（已有独立徽章，不再拼角标字符）
            ipLab.Text = self.IP + " · " + CsUi.StatusText(self.Status);
            signLab.Text = string.IsNullOrEmpty(self.Sign) ? I18n.T("csSignEmpty") : self.Sign.Replace('\r', ' ').Replace('\n', ' ');
            headAvatar.SetAvatar(self.Name, self.Avatar, self.AvatarData, self.AvatarKey, false, self.Status);
            if (levelPic != null)
            {
                levelPic.Size = new Size(Dpi.S(20), Dpi.S(20));
                levelPic.Image = Level.Badge(Dpi.S(20));
                int parentW = levelPic.Parent != null ? levelPic.Parent.Width : Dpi.S(320);
                int nw = Math.Max(Dpi.S(40), Math.Min(parentW - Dpi.S(100), CsUi.NickTextWidth(nameLab) + Dpi.S(2)));
                nameLab.Width = nw;
                levelPic.Left = Dpi.S(64) + nw + Dpi.S(4);
                levelPic.Top = Dpi.S(12);
                levelPic.BringToFront();
                if (levelTipTip == null) levelTipTip = new ToolTip();
                levelTipTip.SetToolTip(levelPic, Level.Tip());
            }
            headAvatar.Invalidate();
        }

        // 顶部签名：点击就地编辑，回车保存、Esc 取消、失焦自动保存
        void BeginSignEdit()
        {
            if (headPanel == null) return;
            if (signEdit != null && !signEdit.IsDisposed) { signEdit.Focus(); signEdit.SelectAll(); return; }
            TextBox t = new TextBox();
            t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = FQ.White; t.ForeColor = FQ.Text;
            t.Font = new Font("Microsoft YaHei", 9f);
            t.MaxLength = 150;
            t.Text = AppData.CsSign;
            t.SetBounds(Dpi.S(64), Dpi.S(34), Math.Max(Dpi.S(160), headPanel.Width - Dpi.S(80)), Dpi.S(22));
            t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            t.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitSignEdit(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CancelSignEdit(); }
            };
            t.Leave += delegate { if (signEdit != null) BeginInvoke(new MethodInvoker(CommitSignEdit)); };
            signEdit = t;
            signLab.Visible = false;
            headPanel.Controls.Add(t);
            t.BringToFront();
            t.Focus();
            t.SelectAll();
        }

        void CancelSignEdit()
        {
            TextBox t = signEdit;
            if (t == null) return;
            signEdit = null;
            if (headPanel != null) headPanel.Controls.Remove(t);
            t.Dispose();
            if (signLab != null) signLab.Visible = true;
        }

        void CommitSignEdit()
        {
            TextBox t = signEdit;
            if (t == null || t.IsDisposed) return;
            string s = t.Text.Trim();
            if (s.Length > 150) s = s.Substring(0, 150);
            CancelSignEdit();
            if (s == AppData.CsSign) return;
            AppData.CsSign = s;
            AppData.SaveSettings();
            try { CsService.Reannounce(); } catch { }   // 立即广播新签名，好友侧无需重登
            ChuanShu.RefreshProfile();
        }

        // 切换皮肤后刷新主窗背景和侧栏
        internal void RefreshSkin()
        {
            BackColor = FQ.Body;
            if (content != null) content.BackColor = FQ.Body;
            if (rail != null) rail.BackColor = FQ.Panel;
            if (headPanel != null) { headPanel.BackColor = FQ.Head; headPanel.Invalidate(); }
            if (searchPanel != null) searchPanel.BackColor = FQ.White;
            if (bottomPanel != null) bottomPanel.BackColor = FQ.Panel;
            if (tree != null) { tree.BackColor = FQ.White; tree.ForeColor = FQ.Text; }
            if (plusBtn != null)
            {
                plusBtn.BackColor = FQ.White;
                plusBtn.ForeColor = FQ.Accent;
                plusBtn.FlatAppearance.BorderColor = FQ.Border;
            }
            if (weatherBtn != null) weatherBtn.BackColor = FQ.Panel;
            if (skinBtn != null)
            {
                skinBtn.BackColor = FQ.Head;
                skinBtn.ForeColor = FQ.Hint;
                skinBtn.FlatAppearance.MouseOverBackColor = FQ.Highlight;
                skinBtn.Invalidate();
            }
            if (nameLab != null) nameLab.ForeColor = CsUi.RankColor(Level.Index());
            if (signLab != null) signLab.ForeColor = FQ.Hint;
            if (ipLab != null) ipLab.ForeColor = FQ.Hint;
            if (searchBox != null)
            {
                searchBox.BackColor = FQ.FieldBg;
                searchBox.ForeColor = FQ.Text;
            }
            if (searchField != null) searchField.BackColor = FQ.White;
            if (tabs != null) { tabs.BackColor = FQ.White; tabs.Invalidate(); }
            if (searchHint != null) { searchHint.ForeColor = FQ.Hint; searchHint.BackColor = searchBox == null ? FQ.White : searchBox.BackColor; }
            if (searchField != null) searchField.Invalidate();
            if (railBtns != null) for (int i = 0; i < railBtns.Length; i++)
            {
                bool on = i == mode;
                railBtns[i].BackColor = on ? FQ.Highlight : FQ.Panel;
                railBtns[i].ForeColor = on ? FQ.Accent : FQ.Hint;
            }
            PaintRail();
            RefreshContacts();
            Invalidate(true);
        }

        static string GroupName(string gid)
        {
            CsGroup g;
            if (CsStore.Groups.TryGetValue(gid, out g)) return g.Name;
            return gid;
        }

        void UpdateSearchHint()
        {
            if (searchHint == null || searchBox == null) return;
            searchHint.Text = I18n.T("csSearchAll");
            searchHint.Visible = searchBox.Text.Length == 0 && !searchBox.Focused;
        }

        string WithUnread(string conv, string text)
        {
            int n = ChuanShu.UnreadOf(conv);
            return n > 0 ? text + " (" + n + ")" : text;
        }

        // 飞秋式显示设置：有备注时按配置隐藏主机名/IP；是否显示 IP
        static string PeerListText(CsPeer p)
        {
            // 有昵称/备注就只显示昵称，不再显示 IP/端口；无昵称才退回 IP
            bool hasName = !string.IsNullOrEmpty(p.Remark) || !string.IsNullOrEmpty(p.Name);
            if (hasName) return !string.IsNullOrEmpty(p.Remark) ? p.Remark : p.Name;
            return !string.IsNullOrEmpty(p.IP) ? p.IP : p.Uid;
        }

        TreeNode PeerNode(CsPeer p)
        {
            TreeNode n = new TreeNode(WithUnread(p.Uid, PeerListText(p)));
            n.Tag = "p:" + p.Uid;
            n.ImageIndex = CsIcons.AvatarIndex(p.Uid, p.Name, p.Avatar, p.AvatarKey);
            n.ForeColor = ChuanShu.UnreadOf(p.Uid) > 0 ? FQ.Accent
                : (CsStore.IsBlocked(p.Uid) ? FQ.Hint : (CsUi.IsOnline(p.Status) ? FQ.Text : FQ.Hint));
            n.ToolTipText = p.Name + " · " + CsUi.StatusText(p.Status) + " · " + p.IP;
            return n;
        }

        // ===== S2：QQ 式列表行自绘 =====
        Font fName, fSub, fSec;
        readonly Dictionary<string, Bitmap> avCache = new Dictionary<string, Bitmap>();

        static GraphicsPath RoundRect(Rectangle r, int rad)
        {
            GraphicsPath gp = new GraphicsPath();
            int d = rad * 2;
            if (d <= 0) { gp.AddRectangle(r); gp.CloseFigure(); return gp; }
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        static string ConvOf(string tag)
        {
            if (tag == "self") return "self";
            if (tag != null && tag.StartsWith("p:")) return tag.Substring(2);
            if (tag != null && tag.StartsWith("g:")) return tag.Substring(2);
            return "";
        }

        Bitmap CachedAvatar(string key, int size, Func<Bitmap> make)
        {
            Bitmap b;
            if (avCache.TryGetValue(key, out b) && b != null) return b;
            try { b = make(); } catch { b = null; }
            avCache[key] = b;
            return b;
        }

        void Tree_DrawNode(object sender, DrawTreeNodeEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle b = e.Bounds;
            if (fName == null)
            {
                fName = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
                fSub = new Font("Microsoft YaHei", 8.5f);
                fSec = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            }
            string tag = e.Node.Tag as string;
            bool leaf = tag != null && (tag == "self" || tag.StartsWith("p:") || tag.StartsWith("g:"));

            if (e.Node == tree.SelectedNode)
                using (SolidBrush sb = new SolidBrush(FQ.Highlight))
                    g.FillRectangle(sb, new Rectangle(b.X, b.Y, tree.Width, b.Height));

            if (!leaf)
            {
                Color c = e.Node.ForeColor.IsEmpty ? FQ.Hint : e.Node.ForeColor;
                TextRenderer.DrawText(g, e.Node.Text, fSec, new Point(b.X + Dpi.S(2), b.Y + Dpi.S(4)), c,
                    TextFormatFlags.Left | TextFormatFlags.NoPadding);
                return;
            }

            int av = Dpi.S(34);
            Rectangle avR = new Rectangle(b.X + Dpi.S(2), b.Y + (b.Height - av) / 2, av, av);
            Bitmap bmp = null; string name = ""; string sub = ""; bool online = false;
            if (tag == "self")
            {
                name = CsNet.DisplayName(); sub = AppData.CsSign; online = true;
                bmp = CachedAvatar("self|" + av, av, delegate { return CsIcons.PersonBmp(av); });
            }
            else if (tag.StartsWith("g:"))
            {
                string gid = tag.Substring(2); CsGroup gg;
                bool has = CsStore.Groups.TryGetValue(gid, out gg);
                name = has ? gg.Name : GroupName(gid);
                if (has) sub = gg.Members.Count + (AppData.Lang == "en" ? " members" : " 人");
                online = true;
                bmp = CachedAvatar("grp|" + gid + "|" + av, av, delegate { return CsIcons.GroupBmp(av); });
            }
            else
            {
                string uid = tag.Substring(2); CsPeer p;
                if (CsStore.Peers.TryGetValue(uid, out p))
                {
                    name = CsUi.PeerName(p);   // 备注>昵称>IP>uid
                    // 副标题显示签名/状态；无昵称时名字行已是 IP，副标题不再重复 IP
                    sub = !string.IsNullOrEmpty(p.Sign) ? p.Sign : CsUi.StatusText(p.Status);
                    online = CsUi.IsOnline(p.Status);
                    string ck = uid + "|" + p.Name + "|" + p.AvatarKey + "|" + p.Avatar + "|" + av;
                    bmp = CachedAvatar(ck, av, delegate { return CsUi.AvatarByKey(p.Name, p.Avatar, p.AvatarKey, av); });
                }
                else name = uid;
            }

            if (bmp != null)
            {
                Region old = g.Clip;
                using (GraphicsPath gp = RoundRect(avR, Dpi.S(8)))
                {
                    g.SetClip(gp);
                    g.DrawImage(bmp, avR);
                    g.ResetClip(); g.Clip = old;
                }
            }
            Color dotc = online ? Color.FromArgb(57, 178, 106) : Color.FromArgb(176, 182, 192);
            int dr = Dpi.S(10);
            Rectangle dotR = new Rectangle(avR.Right - dr, avR.Bottom - dr, dr, dr);
            using (SolidBrush wb = new SolidBrush(FQ.White)) g.FillEllipse(wb, dotR.X - 1, dotR.Y - 1, dotR.Width + 2, dotR.Height + 2);
            using (SolidBrush db = new SolidBrush(dotc)) g.FillEllipse(db, dotR);

            int tx = avR.Right + Dpi.S(10);
            Color nameCol = CsStore.IsBlocked(ConvOf(tag)) ? FQ.Hint : FQ.Text;
            TextRenderer.DrawText(g, name, fName, new Point(tx, b.Y + Dpi.S(6)), nameCol, TextFormatFlags.Left | TextFormatFlags.NoPadding);
            if (!string.IsNullOrEmpty(sub))
                TextRenderer.DrawText(g, sub, fSub, new Point(tx, b.Y + Dpi.S(27)), FQ.Hint, TextFormatFlags.Left | TextFormatFlags.NoPadding);

            int un = ChuanShu.UnreadOf(ConvOf(tag));
            if (un > 0)
            {
                string t = un > 99 ? "99+" : un.ToString();
                Size sz = TextRenderer.MeasureText(t, fSub);
                int bw = Math.Max(Dpi.S(18), sz.Width + Dpi.S(8)), bh = Dpi.S(18);
                Rectangle br = new Rectangle(b.Right - bw - Dpi.S(8), b.Y + (b.Height - bh) / 2, bw, bh);
                using (GraphicsPath bp = RoundRect(br, bh / 2))
                using (SolidBrush bb = new SolidBrush(FQ.Accent)) g.FillPath(bb, bp);
                TextRenderer.DrawText(g, t, fSub, br, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        public void RefreshContacts()
        {
            if (tree == null) return;
            RefreshHeader();
            string q = (searchBox == null ? "" : searchBox.Text.Trim().ToLowerInvariant());
            tree.BeginUpdate();
            tree.Nodes.Clear();

            int friendCount = 0, groupCount = CsStore.Groups.Count;
            lock (CsStore.Peers)
            {
                string selfUid = CsNet.Uid();
                foreach (CsPeer p in CsStore.Peers.Values) if (p.Uid != selfUid) friendCount++;
            }
            if (tabs != null)
            {
                tabs.Visible = mode == 1;
                tabs.Items = new string[] { I18n.T("csTabFriends") + " " + friendCount, I18n.T("csTabGroups") + " " + groupCount };
                tabs.Selected = contactTab;
            }

            if (q.Length > 0)
            {
                // 一个输入框同时搜好友和群：结果分两组，忽略当前页签
                List<CsPeer> hits = new List<CsPeer>();
                lock (CsStore.Peers)
                {
                    string selfUid = CsNet.Uid();
                    foreach (CsPeer p in CsStore.Peers.Values)
                    {
                        if (p.Uid == selfUid) continue;
                        string hay = ((p.Name ?? "") + " " + (p.Remark ?? "") + " " + (p.IP ?? "")).ToLowerInvariant();
                        if (hay.IndexOf(q) >= 0) hits.Add(p);
                    }
                }
                List<CsGroup> ghits = new List<CsGroup>();
                foreach (CsGroup g in CsStore.Groups.Values)
                    if ((g.Name ?? "").ToLowerInvariant().IndexOf(q) >= 0) ghits.Add(g);

                TreeNode fr = new TreeNode(I18n.T("csTabFriends") + "  " + hits.Count);
                fr.Tag = "root:friends"; fr.ForeColor = FQ.Hint; fr.ImageIndex = 1;
                fr.NodeFont = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
                foreach (CsPeer p in hits) fr.Nodes.Add(PeerNode(p));
                fr.Expand();

                TreeNode gr = new TreeNode(I18n.T("csTabGroups") + "  " + ghits.Count);
                gr.Tag = "root:groups"; gr.ForeColor = FQ.Hint; gr.ImageIndex = 0;
                gr.NodeFont = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
                foreach (CsGroup g in ghits)
                {
                    TreeNode n = new TreeNode(WithUnread(g.Id, g.Name));
                    n.Tag = "g:" + g.Id;
                    n.ImageIndex = 0;
                    if (ChuanShu.UnreadOf(g.Id) > 0) n.ForeColor = FQ.Accent;
                    gr.Nodes.Add(n);
                }
                gr.Expand();

                tree.Nodes.Add(fr);
                tree.Nodes.Add(gr);
                if (hits.Count == 0 && ghits.Count == 0)
                {
                    TreeNode none = new TreeNode(I18n.T("csSearchNone"));
                    none.ForeColor = FQ.Hint;
                    tree.Nodes.Add(none);
                }
                tree.EndUpdate();
                return;
            }

            TreeNode root;
            if (mode == 1 && contactTab == 1) { root = new TreeNode(I18n.T("csMyGroups")); root.Tag = "root:groups"; root.ImageIndex = 0; }
            else if (mode == 0) { root = new TreeNode(I18n.T("csRootRecent")); root.Tag = "root:recent"; root.ImageIndex = 1; }
            else { root = new TreeNode(I18n.T("csMyFriends")); root.Tag = "root:friends"; root.ImageIndex = 1; }

            if (mode == 0)
            {
                foreach (string conv in CsStore.Recent)
                {
                    if (conv.StartsWith("g_"))
                    {
                        TreeNode n = new TreeNode(WithUnread(conv, GroupName(conv)));
                        n.Tag = "g:" + conv;
                        n.ImageIndex = 0;
                        if (ChuanShu.UnreadOf(conv) > 0) n.ForeColor = FQ.Accent;
                        root.Nodes.Add(n);
                    }
                    else
                    {
                        CsPeer p;
                        lock (CsStore.Peers) CsStore.Peers.TryGetValue(conv, out p);
                        string nm = p != null ? p.Name : (conv == "self" ? CsNet.DisplayName() + I18n.T("csMeSuffix") : conv);
                        string hay = (nm + " " + (p != null ? (p.IP ?? "") + " " + (p.Remark ?? "") : conv)).ToLowerInvariant();
                        if (q.Length > 0 && hay.IndexOf(q) < 0) continue;   // 支持昵称/备注/IP 检索
                        TreeNode n = new TreeNode(WithUnread(conv, p != null ? PeerListText(p) : nm));
                        n.Tag = "p:" + conv;
                        n.ImageIndex = p != null ? CsIcons.AvatarIndex(p.Uid, p.Name, p.Avatar, p.AvatarKey) : 1;
                        if (ChuanShu.UnreadOf(conv) > 0) n.ForeColor = FQ.Accent;
                        root.Nodes.Add(n);
                    }
                }
            }
            else if (mode == 1 && contactTab == 0)
            {
                int others = 0;
                List<CsPeer> list = new List<CsPeer>();
                lock (CsStore.Peers)
                {
                    string selfUid = CsNet.Uid();
                    foreach (CsPeer p in CsStore.Peers.Values)
                    {
                        if (p.Uid == selfUid) continue;
                        others++;
                        list.Add(p);
                    }
                }
                // 按昵称排序，在线优先，和 QQ 好友列表一致
                list.Sort(delegate(CsPeer a, CsPeer b)
                {
                    bool ao = CsUi.IsOnline(a.Status), bo = CsUi.IsOnline(b.Status);
                    if (ao != bo) return ao ? -1 : 1;
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
                List<CsPeer> shown = new List<CsPeer>();
                foreach (CsPeer p in list)
                {
                    if (q.Length > 0 && p.Name.ToLowerInvariant().IndexOf(q) < 0 && p.IP.IndexOf(q) < 0) continue;
                    shown.Add(p);
                }
                if (q.Length > 0)
                {
                    foreach (CsPeer p in shown) root.Nodes.Add(PeerNode(p));
                }
                else
                {
                    // S1：置顶 / 特别关心 先作为独立段，其余好友按分组（已从分组中排除，避免重复）
                    List<CsPeer> pinned = shown.FindAll(delegate(CsPeer p) { return p.Pinned; });
                    List<CsPeer> special = shown.FindAll(delegate(CsPeer p) { return !p.Pinned && p.Special; });
                    AddPeerSection(root, "📌 " + I18n.T("csSectionPinned"), pinned);
                    AddPeerSection(root, "⭐ " + I18n.T("csSectionSpecial"), special);
                    foreach (string gname in CsStore.ContactGroups)
                    {
                        List<CsPeer> inGroup = new List<CsPeer>();
                        foreach (CsPeer p in shown) if (!p.Pinned && !p.Special && (p.Group ?? CsStore.ContactGroups[0]) == gname) inGroup.Add(p);
                        if (inGroup.Count == 0 && (pinned.Count > 0 || special.Count > 0)) continue;
                        TreeNode gn = new TreeNode(CsStore.GroupLabel(gname) + "  " + inGroup.Count);
                        gn.ForeColor = FQ.Hint;
                        gn.NodeFont = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
                        foreach (CsPeer p in inGroup) gn.Nodes.Add(PeerNode(p));
                        gn.Expand();
                        root.Nodes.Add(gn);
                    }
                    // 兼容历史数据里未落组的好友
                    List<CsPeer> loose = new List<CsPeer>();
                    foreach (CsPeer p in shown) if (!p.Pinned && !p.Special && !CsStore.ContactGroups.Contains(p.Group ?? CsStore.ContactGroups[0])) loose.Add(p);
                    if (loose.Count > 0)
                    {
                        TreeNode gn = new TreeNode(I18n.T("csUngrouped") + "  " + loose.Count);
                        gn.ForeColor = FQ.Hint;
                        foreach (CsPeer p in loose) gn.Nodes.Add(PeerNode(p));
                        gn.Expand();
                        root.Nodes.Add(gn);
                    }
                    // 一个好友都没有时，列表里显示自己，双击可直接打开自己的窗口
                    if (others == 0)
                    {
                        CsPeer self = CsStore.SelfPeer();
                        TreeNode n = new TreeNode(self.Name + I18n.T("csMeSuffix"));
                        n.Tag = "self";
                        n.ForeColor = FQ.Accent;
                        n.ToolTipText = self.IP;
                        root.Nodes.Add(n);
                    }
                }
                if (CsStore.Blocked.Count > 0)
                {
                    TreeNode black = new TreeNode(I18n.T("csBlacklist") + "(" + CsStore.Blocked.Count + ")");
                    foreach (string uid in CsStore.Blocked)
                    {
                        CsPeer p;
                        lock (CsStore.Peers) CsStore.Peers.TryGetValue(uid, out p);
                        string nm = p != null ? p.Name : uid;
                        TreeNode n = new TreeNode(nm + "  " + uid);
                        n.Tag = "p:" + uid;
                        n.ForeColor = FQ.Hint;
                        black.Nodes.Add(n);
                    }
                    root.Nodes.Add(black);
                }
            }
            else
            {
                string meUid = CsNet.Uid();
                List<CsGroup> gp = new List<CsGroup>();
                foreach (CsGroup g in CsStore.Groups.Values) gp.Add(g);
                if (gp.Count == 0)
                {
                    TreeNode e = new TreeNode(I18n.T("csNoGroups"));
                    e.ForeColor = FQ.Hint;
                    root.Nodes.Add(e);
                }
                else
                {
                    // S1：置顶 / 我创建的(Owner=我) / 我管理的(我是管理员) / 我加入的
                    List<CsGroup> gPin = gp.FindAll(delegate(CsGroup g) { return g.Pinned; });
                    List<CsGroup> gMine = gp.FindAll(delegate(CsGroup g) { return !g.Pinned && g.Owner == meUid; });
                    List<CsGroup> gMgr = gp.FindAll(delegate(CsGroup g) { return !g.Pinned && g.Owner != meUid && g.Admins.Contains(meUid); });
                    List<CsGroup> gJoin = gp.FindAll(delegate(CsGroup g) { return !g.Pinned && g.Owner != meUid && !g.Admins.Contains(meUid); });
                    AddGroupSection(root, "📌 " + I18n.T("csSectionPinned"), gPin);
                    AddGroupSection(root, I18n.T("csSectionCreated"), gMine);
                    AddGroupSection(root, I18n.T("csSectionManaged"), gMgr);
                    AddGroupSection(root, I18n.T("csSectionJoined"), gJoin);
                }
            }

            tree.Nodes.Add(root);
            root.ExpandAll();
            tree.EndUpdate();
        }

        // S1：QQ 式分组段（可折叠、加粗、带计数）
        void AddPeerSection(TreeNode root, string title, List<CsPeer> ps)
        {
            if (ps.Count == 0) return;
            TreeNode gn = new TreeNode(title + "  " + ps.Count);
            gn.ForeColor = FQ.Hint;
            gn.NodeFont = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
            foreach (CsPeer p in ps) gn.Nodes.Add(PeerNode(p));
            gn.Expand();
            root.Nodes.Add(gn);
        }

        void AddGroupSection(TreeNode root, string title, List<CsGroup> gs)
        {
            if (gs.Count == 0) return;
            TreeNode gn = new TreeNode(title + "  " + gs.Count);
            gn.ForeColor = FQ.Hint;
            gn.NodeFont = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
            foreach (CsGroup g in gs)
            {
                TreeNode n = new TreeNode(WithUnread(g.Id, g.Name));
                n.Tag = "g:" + g.Id;
                n.ImageIndex = 0;
                if (ChuanShu.UnreadOf(g.Id) > 0) n.ForeColor = FQ.Accent;
                gn.Nodes.Add(n);
            }
            gn.Expand();
            root.Nodes.Add(gn);
        }

        void OnDoubleClick()
        {
            TreeNode n = tree.SelectedNode;
            if (n == null || n.Tag == null) return;
            string tag = n.Tag.ToString();
            if (tag == "self") { ChuanShu.OpenChat(CsNet.Uid()); return; }
            if (tag.StartsWith("p:")) ChuanShu.OpenChat(tag.Substring(2));
            else if (tag.StartsWith("g:")) ChuanShu.OpenChat(tag.Substring(2));
        }

        void BuildMenu(ContextMenuStrip menu)
        {
            menu.Items.Clear();
            TreeNode n = tree.SelectedNode;
            if (n == null || n.Tag == null) return;
            string tag = n.Tag.ToString();

            if (tag == "root:friends")
            {
                AddItem(menu, I18n.T("csRescan"), delegate { CsService.Rescan(); });
                AddItem(menu, I18n.T("csCleanOffline"), delegate { CleanOfflinePeers(); });
                return;
            }

            if (tag == "self")
            {
                AddItem(menu, I18n.T("csSendMsg"), delegate { ChuanShu.OpenChat(CsNet.Uid()); });
                AddItem(menu, I18n.T("csProfile"), delegate { ChuanShu.OpenProfile(); });
                return;
            }
            if (tag.StartsWith("p:"))
            {
                string uid = tag.Substring(2);
                AddItem(menu, I18n.T("csSendMsg"), delegate { ChuanShu.OpenChat(uid); });
                // S1：置顶 / 特别关心（本地偏好，切换即重建列表）
                AddItem(menu, CsStore.IsPeerPinned(uid) ? I18n.T("csMenuUnpin") : I18n.T("csMenuPin"),
                    delegate { CsStore.TogglePeerPin(uid); });
                AddItem(menu, CsStore.IsPeerSpecial(uid) ? I18n.T("csMenuUnspecial") : I18n.T("csMenuSpecial"),
                    delegate { CsStore.TogglePeerSpecial(uid); });
                bool blocked = CsStore.IsBlocked(uid);
                AddItem(menu, blocked ? I18n.T("csUnblock") : I18n.T("csBlockPerson"), delegate { ToggleBlock(uid); });
                return;
            }
            if (tag.StartsWith("g:"))
            {
                string gid = tag.Substring(2);
                AddItem(menu, I18n.T("csOpenGroup"), delegate { ChuanShu.OpenChat(gid); });
                AddItem(menu, CsStore.IsGroupPinned(gid) ? I18n.T("csMenuUnpin") : I18n.T("csMenuPin"),
                    delegate { CsStore.ToggleGroupPin(gid); });
                AddItem(menu, I18n.T("csInviteToGroup"), delegate { InviteToGroup(gid); });
                CsGroup gg;
                if (CsStore.Groups.TryGetValue(gid, out gg) && gg.Owner == CsNet.Uid())
                    AddItem(menu, I18n.T("csGroupRename"), delegate { RenameGroupUi(gid); });
                AddItem(menu, I18n.T("csGroupNoticeMenu"), delegate { ShowGroupNoticeFor(gid); });
                AddItem(menu, I18n.T("csGroupFilesMenu"), delegate
                {
                    using (CsGroupFilesForm dlg = new CsGroupFilesForm(gid)) dlg.ShowDialog(this);
                });
                AddItem(menu, I18n.T("csGroupAlbum"), delegate
                {
                    using (CsGroupAlbumForm dlg = new CsGroupAlbumForm(gid)) dlg.ShowDialog(this);
                });
                AddItem(menu, I18n.T("csLeaveGroupChat"), delegate { CsService.LeaveGroup(gid); RefreshContacts(); });
                CsGroup g;
                if (CsStore.Groups.TryGetValue(gid, out g) && g.Owner == CsNet.Uid())
                    AddItem(menu, I18n.T("csDismissGroupChat"), delegate { CsService.DismissGroup(gid); RefreshContacts(); });
            }
        }

        void CleanOfflinePeers()
        {
            List<string> dead = new List<string>();
            lock (CsStore.Peers)
            {
                foreach (CsPeer p in CsStore.Peers.Values)
                {
                    if (p.Uid == CsNet.Uid()) continue;
                    if (CsIpmsg.IsPeer(p.Uid)) continue;     // 兼容协议的在线好友
                    if (CsUi.IsOnline(p.Status)) continue;
                    dead.Add(p.Uid);
                }
            }
            if (dead.Count == 0)
            {
                MsgBox.Show(this, I18n.T("csNoOffline"), I18n.T("csCleanOffline"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MsgBox.Show(this,
                I18n.F("csCleanConfirm", dead.Count),
                I18n.T("csCleanOffline"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            lock (CsStore.Peers)
                foreach (string uid in dead) CsStore.Peers.Remove(uid);
            CsStore.SavePeers();
            CsStore.RaiseChanged();
            RefreshContacts();
            try { CsService.CompatNotify(I18n.F("csCleaned", dead.Count)); } catch { }
        }

        static void AddItem(ContextMenuStrip menu, string text, EventHandler onClick)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            it.Click += onClick;
            menu.Items.Add(it);
        }

        void ToggleBlock(string uid)
        {
            if (CsStore.IsBlocked(uid)) { CsStore.Blocked.Remove(uid); }
            else { CsStore.Blocked.Add(uid); }
            CsStore.SaveBlocked();
            RefreshContacts();
        }

        void NewGroup()
        {
            using (CsGroupPicker pick = new CsGroupPicker(null, false))
            {
                if (pick.ShowDialog(this) != DialogResult.OK) return;
                if (pick.Selected.Count == 0)
                {
                    MsgBox.Show(this, I18n.T("csPickFirst"), I18n.T("csStartGroup"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string name = Prompt(I18n.T("csGroupNamePrompt"));
                if (name == null) return;
                if (name.Trim().Length == 0) name = I18n.T("csGroupDefault");
                CsService.CreateGroup(name.Trim(), pick.Selected);
            }
            mode = 1; contactTab = 1; PaintRail(); Relayout();
            RefreshContacts();
        }

        // 右键群聊：改名（仅群主）
        void RenameGroupUi(string gid)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(gid, out g)) return;
            if (g.Owner != CsNet.Uid()) return;
            string name = Prompt(I18n.T("csGroupRename"), g.Name);
            if (name == null) return;
            if (name.Trim().Length == 0) return;
            CsService.RenameGroup(gid, name.Trim());
            RefreshContacts();
        }

        // 右键群聊：查看群公告（群主要编辑可在群聊「群工具」里改）
        void ShowGroupNoticeFor(string gid)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(gid, out g)) return;
            string notice = string.IsNullOrEmpty(g.Notice) ? I18n.T("csGroupNoticeEmpty") : g.Notice;
            MsgBox.Show(this, notice, I18n.T("csGroupNoticeTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        void InviteToGroup(string gid)
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(gid, out g)) return;
            using (CsGroupPicker pick = new CsGroupPicker(null, false))
            {
                if (pick.ShowDialog(this) != DialogResult.OK) return;
                List<string> add = new List<string>();
                foreach (string u in pick.Selected)
                    if (!g.Members.Contains(u) && u != CsNet.Uid()) add.Add(u);
                if (add.Count == 0)
                {
                    MsgBox.Show(this, I18n.T("csPickFirst"), I18n.T("csInviteToGroup"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                CsService.AddGroupMembers(gid, add);
                RefreshContacts();
            }
        }

        // 飞秋特色：向局域网在线成员广播一条消息
        void SetWeatherCity()
        {
            string s = Prompt(I18n.T("csWeatherPrompt"));
            if (s == null) return;
            AppData.WeatherCityManual = s.Trim();
            AppData.WeatherCity = "";
            AppData.WeatherText = ""; AppData.WeatherTemp = ""; AppData.WeatherGlyph = "";
            AppData.WeatherStamp = 0;
            CsWeather.Current = null;
            try { AppData.SaveSettings(); } catch { }
            UpdateWeatherButton();
            CsWeather.Refresh(this, true);
        }

        void PromptBroadcast()
        {
            string text = Prompt(I18n.T("csBroadcastPrompt"));
            if (text == null || text.Trim().Length == 0) return;
            ChuanShu.Broadcast(text.Trim());
        }

        string Prompt(string label) { return Prompt(label, ""); }

        string Prompt(string label, string def)
        {
            using (Form dlg = new Form())
            {
                dlg.Shown += delegate { CsUi.HideTitleIcon(dlg); };
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MaximizeBox = false; dlg.MinimizeBox = false; dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(Dpi.S(300), Dpi.S(128));
                dlg.BackColor = FQ.Body; dlg.ForeColor = FQ.Text;
                dlg.Font = new Font("Microsoft YaHei", 9f);

                Label l = new Label();
                l.Text = label; l.Left = Dpi.S(16); l.Top = Dpi.S(14); l.Width = Dpi.S(268); l.ForeColor = FQ.Text;
                TextBox t = new TextBox();
                t.Left = Dpi.S(16); t.Top = Dpi.S(42); t.Width = Dpi.S(268);
                t.BackColor = FQ.White; t.ForeColor = FQ.Text; t.BorderStyle = BorderStyle.FixedSingle;
                t.Text = def ?? "";

                Button cancel = Ui.ModernButton(I18n.T("dmCancel"), false);
                cancel.SetBounds(Dpi.S(16), Dpi.S(84), Dpi.S(120), Dpi.S(32));
                Button ok = Ui.ModernButton(I18n.T("ok"), true);
                ok.SetBounds(Dpi.S(164), Dpi.S(84), Dpi.S(120), Dpi.S(32));

                string result = null;
                ok.Click += delegate { result = t.Text; dlg.Close(); };
                cancel.Click += delegate { dlg.Close(); };
                t.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { result = t.Text; dlg.Close(); } };
                dlg.Controls.AddRange(new Control[] { l, t, cancel, ok });
                dlg.AcceptButton = ok; dlg.CancelButton = cancel;
                dlg.ShowDialog(this);
                return result;
            }
        }
    }

    // ===================== 独立聊天窗 =====================
    // 圆角消息气泡（QQ 风格：自己右侧蓝、对方左侧白）
    class BubblePanel : Panel
    {
        bool mine;
        public BubblePanel(bool mine)
        {
            this.mine = mine;
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }
        internal static GraphicsPath RoundRect(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            p.FillMode = FillMode.Winding;
            int d = rad * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d < 2) d = 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = ClientRectangle;
            if (r.Width < 4 || r.Height < 4) return;
            ChatSkin skin = ChatSkin.Current;
            if (ElementArt.Is(skin.Key))
            {
                ElementArt.PaintBubble(g, r, mine, skin);
                base.OnPaint(e);
                return;
            }
            using (GraphicsPath p = RoundRect(r, Dpi.S(8)))
            {
                using (SolidBrush b = new SolidBrush(mine ? FQ.Accent : FQ.Card))
                    g.FillPath(b, p);
                if (!mine)
                    using (Pen pen = new Pen(FQ.Border, 1))
                        g.DrawPath(pen, p);
            }
            base.OnPaint(e);
        }
    }

    // QQ 风格输入卡：圆角白底 + 边框都在卡片自身绘制（同一路径），聚焦时描主题色边
    class InputCard : Panel
    {
        public bool Active;
        public InputCard()
        {
            DoubleBuffered = true;
            BackColor = ChatSkin.Current.Card;
            Resize += delegate { UpdateShape(); };
        }
        int Radius { get { return Dpi.S(10); } }
        // 用圆角路径裁剪子控件（工具条 / 待发送托盘），底角不会被方形子面板盖成缺角
        void UpdateShape()
        {
            Rectangle r = ClientRectangle;
            if (r.Width < 8 || r.Height < 8) { Region = null; return; }
            using (GraphicsPath p = BubblePanel.RoundRect(r, Radius))
                Region = new Region(p);
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateShape();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = ClientRectangle;
            if (r.Width < 8 || r.Height < 8) return;
            ChatSkin s = ChatSkin.Current;
            if (ElementArt.Is(s.Key))
            {
                using (GraphicsPath p = BubblePanel.RoundRect(r, Radius))
                using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, r.Width), Math.Max(2, r.Height)),
                    Color.White, ElementArt.Mix(s.Accent, Color.White, 0.92f), 90f))
                    g.FillPath(lb, p);
                // 边框与填充共用同一圆角路径并内缩 1px，保证圆角闭合完整；
                // 不再依赖父容器额外画一圈（两者半径/位置不同，缩放后会留下断弧「毛边」）。
                Rectangle ibr = new Rectangle(0, 0, Math.Max(1, r.Width - 1), Math.Max(1, r.Height - 1));
                using (GraphicsPath bp = BubblePanel.RoundRect(ibr, Radius))
                using (Pen pen = new Pen(ElementArt.Mix(s.Accent, Color.Black, 0.18f), Active ? 1.6f : 1.2f))
                    g.DrawPath(pen, bp);
                ElementArt.PaintInputTrim(g, r, s);
                return;
            }
            using (GraphicsPath p = BubblePanel.RoundRect(r, Radius))
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillPath(b, p);
            // 边框与填充共用圆角矩形并内缩 1px，圆角闭合完整，缩放 / 聚焦重绘时不会出现断线
            Rectangle br = new Rectangle(0, 0, Math.Max(1, r.Width - 1), Math.Max(1, r.Height - 1));
            using (GraphicsPath bp = BubblePanel.RoundRect(br, Radius))
            using (Pen pen = new Pen(Active ? FQ.Accent : (Color.FromArgb(226, 228, 233)), Active ? 1.6f : 1f))
                g.DrawPath(pen, bp);
        }
    }

    // 截图框选层：覆盖整个虚拟屏，先抓屏做底图，拖拽选区后输出该区域位图
    class ShotCropForm : Form
    {
        Bitmap back;
        Point start, cur;
        bool dragging;
        public Bitmap Result;

        public ShotCropForm(Rectangle virtualScreen)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = virtualScreen;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            BackColor = Color.Black;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            back = new Bitmap(Math.Max(1, virtualScreen.Width), Math.Max(1, virtualScreen.Height));
            using (Graphics g = Graphics.FromImage(back))
                g.CopyFromScreen(virtualScreen.X, virtualScreen.Y, 0, 0, back.Size);
        }

        Rectangle Sel()
        {
            int x = Math.Min(start.X, cur.X), y = Math.Min(start.Y, cur.Y);
            int w = Math.Abs(cur.X - start.X), h = Math.Abs(cur.Y - start.Y);
            if (x < 0) { w += x; x = 0; }
            if (y < 0) { h += y; y = 0; }
            if (x + w > ClientSize.Width) w = ClientSize.Width - x;
            if (y + h > ClientSize.Height) h = ClientSize.Height - y;
            return new Rectangle(x, y, Math.Max(0, w), Math.Max(0, h));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImage(back, 0, 0, ClientSize.Width, ClientSize.Height);
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(105, 0, 0, 0)))
                g.FillRectangle(dim, ClientRectangle);
            if (dragging)
            {
                Rectangle r = Sel();
                if (r.Width > 1 && r.Height > 1)
                {
                    g.DrawImage(back, r, r, GraphicsUnit.Pixel);
                    using (Pen pen = new Pen(Color.FromArgb(242, 122, 46), 2)) g.DrawRectangle(pen, r);
                    string txt = r.Width + " × " + r.Height;
                    using (Font f = new Font("Microsoft YaHei", 9f))
                    using (SolidBrush b = new SolidBrush(Color.White))
                        g.DrawString(txt, f, b, r.X + 3, Math.Max(1, r.Y - Dpi.S(20)));
                }
            }
            using (Font f = new Font("Microsoft YaHei", 10f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(Color.White))
                g.DrawString(I18n.T("csDragSelect"), f, b, Dpi.S(16), Dpi.S(14));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            start = e.Location; cur = e.Location; dragging = true; Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging) { cur = e.Location; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!dragging) { base.OnMouseUp(e); return; }
            dragging = false;
            Rectangle r = Sel();
            if (r.Width > 8 && r.Height > 8)
            {
                Result = new Bitmap(r.Width, r.Height);
                using (Graphics g = Graphics.FromImage(Result))
                    g.DrawImage(back, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
                DialogResult = DialogResult.OK;
            }
            else DialogResult = DialogResult.Cancel;
            Close();
            base.OnMouseUp(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && back != null) { back.Dispose(); back = null; }
            base.Dispose(disposing);
        }
    }

    // QQ 工具条小图标：GDI 自绘，避免 emoji 字体大小不一
    class IconToolButton : Control
    {
        public enum Kind { Smile, Shot, Image, File, Folder, Bolt, Monitor, Plus, More, Clock, Phrase }
        Kind kind; bool hot;
        public bool Chevron;
        public IconToolButton(Kind k, string tip)
        {
            kind = k;
            Size = new Size(Dpi.S(30), Dpi.S(28));
            Cursor = Cursors.Hand; TabStop = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            if (tip != null) { ToolTip t = new ToolTip(); t.SetToolTip(this, tip); }
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (hot)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(236, 238, 242)))
                    g.FillRectangle(b, ClientRectangle);
            Color c = Color.FromArgb(88, 92, 100);
            using (Pen pen = new Pen(c, 1.5f))
            using (SolidBrush br = new SolidBrush(c))
            {
                int cx = Width / 2, cy = Height / 2;
                switch (kind)
                {
                    case Kind.Smile:
                        g.DrawEllipse(pen, cx - 8, cy - 8, 16, 16);
                        g.FillEllipse(br, cx - 4, cy - 4, 2, 2);
                        g.FillEllipse(br, cx + 2, cy - 4, 2, 2);
                        g.DrawArc(pen, cx - 4, cy - 1, 8, 6, 20, 140);
                        break;
                    case Kind.Shot:
                        g.DrawLine(pen, cx - 6, cy - 7, cx + 6, cy + 3);
                        g.DrawLine(pen, cx + 6, cy - 7, cx - 6, cy + 3);
                        g.DrawEllipse(pen, cx - 9, cy + 2, 5, 5);
                        g.DrawEllipse(pen, cx + 4, cy + 2, 5, 5);
                        break;
                    case Kind.Image:
                        g.DrawRectangle(pen, cx - 9, cy - 7, 18, 14);
                        g.DrawLine(pen, cx - 8, cy + 5, cx - 2, cy - 1);
                        g.DrawLine(pen, cx - 2, cy - 1, cx + 8, cy + 6);
                        g.FillEllipse(br, cx + 2, cy - 5, 3, 3);
                        break;
                    case Kind.File:
                        g.DrawLines(pen, new Point[] {
                            new Point(cx - 6, cy - 8), new Point(cx + 2, cy - 8),
                            new Point(cx + 7, cy - 3), new Point(cx + 7, cy + 8),
                            new Point(cx - 6, cy + 8), new Point(cx - 6, cy - 8) });
                        g.DrawLine(pen, cx + 2, cy - 8, cx + 2, cy - 3);
                        g.DrawLine(pen, cx + 2, cy - 3, cx + 7, cy - 3);
                        break;
                    case Kind.Folder:
                        g.DrawLines(pen, new Point[] {
                            new Point(cx - 9, cy - 5), new Point(cx - 2, cy - 5),
                            new Point(cx, cy - 3), new Point(cx + 9, cy - 3),
                            new Point(cx + 9, cy + 6), new Point(cx - 9, cy + 6),
                            new Point(cx - 9, cy - 5) });
                        break;
                    case Kind.Bolt:
                        g.FillPolygon(br, new Point[] {
                            new Point(cx + 2, cy - 9), new Point(cx - 6, cy + 1),
                            new Point(cx - 1, cy + 1), new Point(cx - 3, cy + 9),
                            new Point(cx + 6, cy - 2), new Point(cx + 1, cy - 2) });
                        break;
                    case Kind.Monitor:
                    {
                        int mw = Chevron ? 17 : 19;
                        int ox = Chevron ? 3 : 0;
                        g.DrawRectangle(pen, cx - mw / 2 - ox, cy - 8, mw, 12);
                        g.DrawLine(pen, cx - 3 - ox, cy + 4, cx - 3 - ox, cy + 6);
                        g.DrawLine(pen, cx + 3 - ox, cy + 4, cx + 3 - ox, cy + 6);
                        g.DrawLine(pen, cx - 6 - ox, cy + 6, cx - ox, cy + 6);
                        if (Chevron)
                        {
                            g.DrawLine(pen, cx + 8, cy - 3, cx + 11, cy);
                            g.DrawLine(pen, cx + 11, cy, cx + 8, cy + 3);
                        }
                        break;
                    }
                    case Kind.Plus:
                        g.DrawEllipse(pen, cx - 8, cy - 8, 16, 16);
                        g.DrawLine(pen, cx - 4, cy, cx + 4, cy);
                        g.DrawLine(pen, cx, cy - 4, cx, cy + 4);
                        break;
                    case Kind.More:
                        g.FillEllipse(br, cx - 7, cy - 2, 4, 4);
                        g.FillEllipse(br, cx - 2, cy - 2, 4, 4);
                        g.FillEllipse(br, cx + 3, cy - 2, 4, 4);
                        break;
                    case Kind.Clock:
                        g.DrawEllipse(pen, cx - 8, cy - 8, 16, 16);
                        g.DrawLine(pen, cx, cy - 4, cx, cy);
                        g.DrawLine(pen, cx, cy, cx + 4, cy + 2);
                        break;
                    case Kind.Phrase:
                        // 对话气泡：三条文字线
                        g.DrawRectangle(pen, cx - 9, cy - 8, 18, 13);
                        g.FillPolygon(br, new Point[] {
                            new Point(cx - 5, cy + 5), new Point(cx - 5, cy + 9), new Point(cx - 1, cy + 5) });
                        g.DrawLine(pen, cx - 5, cy - 4, cx + 5, cy - 4);
                        g.DrawLine(pen, cx - 5, cy - 1, cx + 5, cy - 1);
                        g.DrawLine(pen, cx - 5, cy + 2, cx + 1, cy + 2);
                        break;
                }
            }
            base.OnPaint(e);
        }
    }

    // 对方资料：两列键值排版（键浅色、值深色，长名字自动换行）
class PeerInfoBox : Control
{
    public readonly System.Collections.Generic.List<string[]> Rows = new System.Collections.Generic.List<string[]>();
    public Font KeyFont = new Font("Microsoft YaHei", 8.5f);
    public Font ValFont = new Font("Microsoft YaHei", 9.5f);
    public Color KeyColor = FQ.Hint;
    public Color ValColor = FQ.Text;

    public PeerInfoBox()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    int KeyW { get { return Dpi.S(56); } }

    public int MeasureHeight(int width)
    {
        int y = Dpi.S(2);
        foreach (string[] row in Rows)
        {
            int w = Math.Max(Dpi.S(30), width - KeyW - Dpi.S(4));
            Size vs = TextRenderer.MeasureText(row.Length > 1 ? row[1] : "", ValFont,
                new Size(w, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            y += Math.Max(Dpi.S(18), vs.Height) + Dpi.S(6);
        }
        return y + Dpi.S(2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        int y = Dpi.S(2);
        foreach (string[] row in Rows)
        {
            string k = row.Length > 0 ? row[0] : "";
            string v = row.Length > 1 ? row[1] : "";
            int w = Math.Max(Dpi.S(30), Width - KeyW - Dpi.S(4));
            Size vs = TextRenderer.MeasureText(g, v, ValFont, new Size(w, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            int h = Math.Max(Dpi.S(18), vs.Height);
            TextRenderer.DrawText(g, k, KeyFont, new Rectangle(0, y, KeyW - Dpi.S(4), h), KeyColor,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, v, ValFont, new Rectangle(KeyW, y, w, h), ValColor,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            y += h + Dpi.S(6);
        }
    }
}

    // 双缓冲面板：对方形象展示区自绘时不闪
    class ShapePanel : Panel
    {
        public ShapePanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            ResizeRedraw = true;
        }
    }

    // 聊天窗右侧资料栏的收放细条：竖线 + 中部胶囊三角，点击折叠/展开资料栏
    class InfoCollapseBar : Control
    {
        public bool Collapsed;
        bool hover;

        public InfoCollapseBar()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Width = Dpi.S(10);
            TabStop = false;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen line = new Pen(ChatSkin.Current.Line, 1))
            {
                g.DrawLine(line, 0, 0, 0, Height);
                g.DrawLine(line, Width - 1, 0, Width - 1, Height);
            }

            int w = Math.Max(Dpi.S(6), Width - Dpi.S(2)), h = Dpi.S(28);
            Rectangle cap = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
            using (GraphicsPath p = BubblePanel.RoundRect(cap, Dpi.S(4)))
            {
                Color bg = hover ? FQ.Accent
                    : (Color.FromArgb(206, 211, 220));
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, p);
            }

            // 三角：收起时指向左「◀」（点一下把栏拉出来），展开时指向右「▶」
            int cx = cap.X + cap.Width / 2, cy = cap.Y + cap.Height / 2, t = Math.Max(3, Dpi.S(4));
            Point[] pts = Collapsed
                ? new Point[] { new Point(cx + t, cy - t - 1), new Point(cx - t, cy), new Point(cx + t, cy + t + 1) }
                : new Point[] { new Point(cx - t, cy - t - 1), new Point(cx + t, cy), new Point(cx - t, cy + t + 1) };
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillPolygon(b, pts);
        }
    }

    // 聊天窗左侧会话栏的收放细条：竖线 + 中部胶囊三角，点击展开/收起左侧好友与群聊列表
    // 与右侧 InfoCollapseBar 镜像：收起时三角指向右（提示可展开），展开时指向左
    class SideCollapseBar : Control
    {
        public bool Collapsed;
        bool hover;

        public SideCollapseBar()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Width = Dpi.S(10);
            TabStop = false;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen line = new Pen(ChatSkin.Current.Line, 1))
                g.DrawLine(line, Width - 1, 0, Width - 1, Height);

            int w = Math.Max(Dpi.S(6), Width - Dpi.S(2)), h = Dpi.S(28);
            Rectangle cap = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
            using (GraphicsPath p = BubblePanel.RoundRect(cap, Dpi.S(4)))
            {
                Color bg = hover ? FQ.Accent
                    : (Color.FromArgb(206, 211, 220));
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, p);
            }

            // 三角：收起时指向右「▶」（点一下把左栏拉出来），展开时指向左「◀」
            int cx = cap.X + cap.Width / 2, cy = cap.Y + cap.Height / 2, t = Math.Max(3, Dpi.S(4));
            Point[] pts = Collapsed
                ? new Point[] { new Point(cx - t, cy - t - 1), new Point(cx + t, cy), new Point(cx - t, cy + t + 1) }
                : new Point[] { new Point(cx + t, cy - t - 1), new Point(cx - t, cy), new Point(cx + t, cy + t + 1) };
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillPolygon(b, pts);
        }
    }

    // 群文件：列出群内成员共享过的文件，可登记新文件（广播给群成员）
    // 群相册：把群文件里的图片以缩略图列出（图片本体仍由分享者发送）
class CsGroupAlbumForm : Form
{
    public CsGroupAlbumForm(string groupId)
    {
        Text = I18n.T("csGroupAlbum");
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(Dpi.S(680), Dpi.S(500));
        BackColor = FQ.Body; ForeColor = FQ.Text;
        Font = new Font("Microsoft YaHei", 9f);
        MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;

        ImageList thumbs = new ImageList();
        thumbs.ImageSize = new Size(Dpi.S(96), Dpi.S(96));
        thumbs.ColorDepth = ColorDepth.Depth32Bit;

        ListView list = new ListView();
        list.View = View.LargeIcon;
        list.LargeImageList = thumbs;
        list.BorderStyle = BorderStyle.None;
        list.BackColor = FQ.Card; list.ForeColor = FQ.Text;
        list.SetBounds(Dpi.S(14), Dpi.S(14), ClientSize.Width - Dpi.S(28), ClientSize.Height - Dpi.S(28));
        Controls.Add(list);

        int n = 0;
        foreach (GroupFileInfo f in CsStore.GroupFiles(groupId))
        {
            if (!IsImg(f.Name)) continue;
            Bitmap b = null;
            try { if (!string.IsNullOrEmpty(f.Path) && File.Exists(f.Path)) b = new Bitmap(f.Path); } catch { }
            if (b == null) b = Placeholder(f.Name);
            thumbs.Images.Add(b);
            ListViewItem it = new ListViewItem(f.Name, n);
            it.Tag = f.Path;
            it.ToolTipText = (string.IsNullOrEmpty(f.SenderName) ? "" : f.SenderName + " · ") + f.Time;
            list.Items.Add(it);
            n++;
        }
        if (n == 0)
        {
            Label empty = new Label();
            empty.Text = I18n.T("csGroupAlbumEmpty");
            empty.ForeColor = FQ.Hint;
            empty.TextAlign = ContentAlignment.MiddleCenter;
            empty.Dock = DockStyle.Fill;
            list.Controls.Add(empty);
            empty.BringToFront();
        }
        list.DoubleClick += delegate
        {
            if (list.SelectedItems.Count == 0) return;
            string p = list.SelectedItems[0].Tag as string;
            if (!string.IsNullOrEmpty(p) && File.Exists(p))
            {
                try { System.Diagnostics.Process.Start(p); } catch { }
            }
            else MsgBox.Show(this, I18n.T("csGroupAlbumMissing"), I18n.T("csGroupAlbum"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
    }

    static bool IsImg(string name)
    {
        string e = Path.GetExtension(name ?? "").ToLowerInvariant();
        return e == ".jpg" || e == ".jpeg" || e == ".png" || e == ".gif" || e == ".bmp" || e == ".webp";
    }

    static Bitmap Placeholder(string name)
    {
        int s = Dpi.S(96);
        Bitmap b = new Bitmap(s, s);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.Clear(Color.FromArgb(238, 240, 244));
            using (Font f = new Font("Microsoft YaHei", 7.5f))
            using (SolidBrush br = new SolidBrush(FQ.Hint))
            {
                StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(name, f, br, new RectangleF(4, 4, s - 8, s - 8), sf);
            }
        }
        return b;
    }
}

class CsGroupFilesForm : Form
    {
        string gid;
        ListView list;
        List<GroupFileInfo> data = new List<GroupFileInfo>();

        public CsGroupFilesForm(string groupId)
        {
            gid = groupId;
            Text = I18n.T("csGroupFilesTitle");
            Icon = Ui.AppIcon();
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Dpi.S(640), Dpi.S(420));
            MinimumSize = new Size(Dpi.S(480), Dpi.S(300));
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            ShowInTaskbar = false;
            Shown += delegate { CsUi.HideTitleIcon(this); FitColumns(); RefreshList(); };

            list = new ListView();
            list.Dock = DockStyle.Fill;
            list.View = View.Details;
            list.FullRowSelect = true;
            list.HideSelection = false;
            list.Columns.Add(I18n.T("csGroupFilesColName"), Dpi.S(250));
            list.Columns.Add(I18n.T("csGroupFilesColSize"), Dpi.S(90));
            list.Columns.Add(I18n.T("csGroupFilesColBy"), Dpi.S(110));
            list.Columns.Add(I18n.T("csGroupFilesColTime"), Dpi.S(140));
            list.DoubleClick += delegate { OpenSelected(); };
            list.Resize += delegate { FitColumns(); };

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top; bar.Height = Dpi.S(48);
            bar.BackColor = Theme.WindowBg;
            Button add = Ui.ModernButton(I18n.T("csGroupFilesAdd"), true);
            add.SetBounds(Dpi.S(12), Dpi.S(10), Dpi.S(110), Dpi.S(30));
            add.Click += delegate { AddFiles(); };
            Button open = Ui.ModernButton(I18n.T("csGroupFilesOpen"), false);
            open.SetBounds(Dpi.S(130), Dpi.S(10), Dpi.S(86), Dpi.S(30));
            open.Click += delegate { OpenSelected(); };
            Button del = Ui.ModernButton(I18n.T("csGroupFilesDel"), false);
            del.SetBounds(Dpi.S(224), Dpi.S(10), Dpi.S(110), Dpi.S(30));
            del.Click += delegate { RemoveSelected(); };
            bar.Controls.Add(add); bar.Controls.Add(open); bar.Controls.Add(del);

            Controls.Add(list);
            Controls.Add(bar);
            Activated += delegate { RefreshList(); };
        }

        void FitColumns()
        {
            if (list == null || list.Columns.Count < 4) return;
            int w = list.ClientSize.Width - Dpi.S(8);
            int s1 = Dpi.S(90), s2 = Dpi.S(110), s3 = Dpi.S(140);
            list.Columns[0].Width = Math.Max(Dpi.S(160), w - s1 - s2 - s3);
            list.Columns[1].Width = s1; list.Columns[2].Width = s2; list.Columns[3].Width = s3;
        }

        void RefreshList()
        {
            if (list == null || list.IsDisposed) return;
            data = CsStore.GroupFiles(gid);
            list.BeginUpdate();
            list.Items.Clear();
            foreach (GroupFileInfo f in data)
            {
                ListViewItem it = new ListViewItem(f.Name);
                it.SubItems.Add(CsUi.FormatSize(f.Size));
                it.SubItems.Add(f.SenderName);
                it.SubItems.Add(f.Time);
                it.Tag = f;
                list.Items.Add(it);
            }
            list.EndUpdate();
        }

        void AddFiles()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = I18n.T("csGroupFilesAdd");
                d.Multiselect = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                foreach (string f in d.FileNames) CsService.ShareGroupFile(gid, f);
            }
            RefreshList();
        }

        void OpenSelected()
        {
            if (list.SelectedItems.Count == 0) return;
            GroupFileInfo f = list.SelectedItems[0].Tag as GroupFileInfo;
            if (f == null) return;
            string p = f.Path;
            if (string.IsNullOrEmpty(p) || !File.Exists(p)) p = CsNet.FindSavedPath(f.Name);
            if (!string.IsNullOrEmpty(p) && File.Exists(p))
            {
                try { System.Diagnostics.Process.Start(p); } catch { }
            }
            else MsgBox.Show(this, I18n.T("csGroupFileMissing"), I18n.T("csGroupFilesTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void RemoveSelected()
        {
            if (list.SelectedItems.Count == 0) return;
            GroupFileInfo f = list.SelectedItems[0].Tag as GroupFileInfo;
            if (f == null) return;
            CsStore.RemoveGroupFile(gid, f.Name);
            RefreshList();
        }
    }

    class CsChatForm : Form
    {
        string conv;
        bool isGroup;
        ToolTip titleRankTip;             // 单聊昵称等级提示（复用，避免每次刷新新建）
        Panel scroll;
        Panel rowsPanel;
        ThinScrollBar vScroll;              // 消息区自定义极简竖向滑条（无轨道底图，不用 AutoScroll）
        bool rowsScrollable;                // 内容是否超出视口（不能看 Visible：窗口未显示时它恒为 false）
        ChatWheelFilter wheelFilter;        // 把滚轮按光标位置路由给消息区
        Panel topPanel, infoPanel, infoContent, bottomPanel;
        ThinScrollBar infoVScroll;          // 右侧资料栏极简胶囊滑条（无轨道底图）
        Panel rightHost;                    // 右侧栏容器：细收放条 + 资料栏
        Panel centerPanel;                  // 标题条与输入区之间的容器（消息区 + 右侧栏）
        ToolTip infoTip;
        InfoCollapseBar infoBar;
        // ---------- 左侧会话栏（好友 + 群聊，默认隐藏，点小箭头展开） ----------
        Panel leftHost;                     // 左栏容器：细收放条 + 会话列表
        Panel sidePanel;
        SideCollapseBar sideBar;
        TreeView convTree;
        ToolTip sideTip;
        bool sideOpen;                      // 左栏默认收起，每次打开聊天窗都从隐藏状态开始
        bool infoOpen = AppData.CsChatInfoShow;  // 本窗口右栏状态，避免收放影响其它已打开的聊天窗
        Font sideBold;                      // 会话列表里「当前会话 / 分组标题」的粗体
        Label peerCap, shapeCap, fileCap, openDir;
        PeerInfoBox peerDetail;
        Panel shapeBox;                     // 对方形象：圆角展示区
        Bitmap shapeBmp;
        string lastShapeKey = "";           // 形象图的去重键，避免反复重建大图
        bool shapeFigure;                   // 当前形象是否为默认矢量人物（未设置头像）
        bool shapeRotate;                   // 未设置形象时男女轮播
        bool shapeFemale;                   // 轮播起点 / 显式性别
        string shapeOutfit = "spring";      // 季节穿搭（spring/summer/autumn/winter）
        string shapeName = "";              // 轮播相位（与标题头像同一名字，保证同步）
        int shapeFrame;                     // 形象动画帧（呼吸、眨眼、轮播共用）
        System.Windows.Forms.Timer shapeTimer;
        TextBox input;
        ListBox fileList;
        ListBox memberList;
        Label memberCap;
        TextBox memberSearch;                              // S4：成员搜索
        class MemberRow { public string Uid; public string Name; public bool Online; public int Role; }  // Role 0成员/1群主/2管理员
        readonly List<MemberRow> _members = new List<MemberRow>();
        Label titleLab, infoLab, topTitle, subTitle, placeholder;
        AvatarView avatarBox;               // 资料栏默认动画形象（悬停箭头切换男/女）
        PictureBox levelPic2;
        AvatarView headAvatar;              // 标题条头像（默认形象时带动画和切换箭头）
        Panel inputGrip;                    // 输入区顶部的拖动分隔条
        InputCard inputCard;                // 输入卡（五行皮肤时顶部留出装饰条）
        ToolTip gripTip;
        bool gripDrag; int gripStartY, gripStartH; bool gripHot;
        Label levelLab;
        string peerStatus = "online";
        DateTime lastTime = DateTime.MinValue;
        System.Windows.Forms.Timer shakeTimer; int shakeStep; Point home;
        System.Windows.Forms.Timer avatarTimer; int avatarStep; Size avatarHome; Point avatarLoc;
        // 聊天窗位置/大小：记住启动时的 AppData 快照，关闭时落盘（仅在窗口关闭时写一次，无轮询开销）
        static Rectangle lastBounds = (AppData.RememberWindowPos && AppData.ChatWinW > Dpi.S(480) && AppData.ChatWinH > Dpi.S(360))
            ? new Rectangle(AppData.ChatWinX, AppData.ChatWinY, AppData.ChatWinW, AppData.ChatWinH)
            : Rectangle.Empty;
        ChatHistoryForm historyForm;
        HashSet<string> ackedIds = new HashSet<string>();   // 本会话已上报已读的消息 Id，避免重复发回执

        // ---------- 待发送图片（截图 / 粘贴 / 选图都先落进输入框） ----------
        class PendingImg { public string Path; public string Name; public Bitmap Thumb; }
        class GroupTag { public string Id; public List<CsMessage> Items; public bool Mine; }
        List<PendingImg> pendingImgs = new List<PendingImg>();
        Panel pendingBar;
        ToolTip pendingTip;
        List<Control> baseRows = new List<Control>();          // 未经折叠的原始行序列
        HashSet<string> expandedGroups = new HashSet<string>();
        bool regrouping;

        public CsChatForm(string conv)
        {
            this.conv = conv;
            isGroup = conv.StartsWith("g_");
            Text = I18n.T("pageChuanshu");
            StartPosition = FormStartPosition.CenterScreen;
            WindowState = FormWindowState.Normal;
            MaximizeBox = false;
            Size = new Size(Dpi.S(720), Dpi.S(640));
            MinimumSize = new Size(Dpi.S(560), Dpi.S(460));
            if (AppData.RememberWindowPos && !lastBounds.IsEmpty && lastBounds.Width > Dpi.S(480) && lastBounds.Height > Dpi.S(360))
            {
                Rectangle wa = Screen.FromRectangle(lastBounds).WorkingArea;
                if (wa.IntersectsWith(lastBounds)) { StartPosition = FormStartPosition.Manual; Bounds = lastBounds; }
            }
            FormClosed += delegate
            {
                if (WindowState == FormWindowState.Normal)
                {
                    lastBounds = Bounds;
                    // P0-1 窗口位置记忆：关闭时写一次到 settings.ini（低频，不影响 CPU）
                    if (AppData.RememberWindowPos)
                    {
                        AppData.ChatWinX = Bounds.X; AppData.ChatWinY = Bounds.Y;
                        AppData.ChatWinW = Bounds.Width; AppData.ChatWinH = Bounds.Height;
                        AppData.SaveSettings();
                    }
                }
            };
            // 拖拽文件：按配置直接发送，或先填入输入框等待点击发送
            AllowDrop = true;
            DragEnter += delegate(object s, DragEventArgs e)
            {
                e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs == null || input == null) return;
                foreach (string f in fs)
                {
                    // 图片一律先进入输入框的待发托盘，点「发送」才发出
                    if (File.Exists(f) && IsImageFile(f)) { AddPendingImage(f, Path.GetFileName(f)); continue; }
                    if (AppData.CsDragDirectSend)
                    {
                        bool reachable = TargetReachable();
                        CsService.SendFile(TargetUid(), f);
                        AppendSystem(I18n.F(reachable ? "csFileSentFmt" : "csOfflineFileQueuedFmt", Path.GetFileName(f)));
                    }
                    else
                    {
                        if (input.Text.Length > 0) input.AppendText(Environment.NewLine);
                        input.AppendText(f);
                        input.Focus();
                    }
                }
            };
            BackColor = ChatBg(); ForeColor = FQ.Text;
            Font = new Font("Microsoft YaHei", 9.5f);
            ShowInTaskbar = true; MinimizeBox = true; MaximizeBox = false;

            BuildUi();
            // 右侧「对方形象」动画：呼吸 / 眨眼 / 未设置时男女轮播（资料栏收起时不重绘）
            shapeTimer = new System.Windows.Forms.Timer();
            shapeTimer.Interval = 110;
            shapeTimer.Tick += delegate
            {
                if (!shapeFigure || shapeBox == null || shapeBox.IsDisposed || !shapeBox.Visible) return;
                if (FigureArt.HasArt && !shapeRotate) return;   // 静态插画不逐帧重绘，轮播时才有必要刷新
                shapeFrame++;
                shapeBox.Invalidate();
            };
            shapeTimer.Start();
            FormClosed += delegate { try { shapeTimer.Stop(); shapeTimer.Dispose(); } catch { } };
            LoadHistory();
            RefreshPeerInfo();
            Shown += delegate { CsUi.HideTitleIcon(this); LayoutFrames(); LayoutInfo(); MarkVisibleAsRead(); };
            Activated += delegate { MarkVisibleAsRead(); };
            wheelFilter = new ChatWheelFilter(this);
            Application.AddMessageFilter(wheelFilter);
            FormClosed += delegate { try { Application.RemoveMessageFilter(wheelFilter); } catch { } };
            // 好友上下线 / 改名后刷新左侧会话列表（只在左栏展开时重建）
            CsService.OnPeersChanged += SidePeersChanged;
            FormClosed += delegate { try { CsService.OnPeersChanged -= SidePeersChanged; } catch { } };
        }

        // Ctrl+V：剪贴板里的图片 / 图片文件进输入框托盘；纯文字也显式粘贴，保证一定能贴上
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) && input != null && (input.Focused || ActiveControl == input))
            {
                if (TryPaste()) return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        bool TryPaste()
        {
            try
            {
                IDataObject d = Clipboard.GetDataObject();
                if (d != null && d.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] fs = d.GetData(DataFormats.FileDrop) as string[];
                    int added = 0;
                    if (fs != null)
                        foreach (string f in fs)
                            if (File.Exists(f) && IsImageFile(f)) { AddPendingImage(f, Path.GetFileName(f)); added++; }
                    if (added > 0) return true;
                }
                if (Clipboard.ContainsImage())
                {
                    using (Image img = Clipboard.GetImage())
                    {
                        if (img != null)
                        {
                            string dir = Path.Combine(CsNet.DataDir(), "shots");
                            Directory.CreateDirectory(dir);
                            string p = Path.Combine(dir, "paste_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                            using (Bitmap b = new Bitmap(img)) b.Save(p, ImageFormat.Png);
                            AddPendingImage(p, I18n.T("csPastedImg") + " " + DateTime.Now.ToString("HHmmss") + ".png");
                            return true;
                        }
                    }
                }
                if (Clipboard.ContainsText()) { input.SelectedText = Clipboard.GetText(); return true; }
            }
            catch { }
            return false;
        }

        // 图片先落到输入框：缩略图立即可见，可逐张移除，点「发送」才真正发出
        void AddPendingImage(string path, string name)
        {
            try
            {
                if (!File.Exists(path) || pendingImgs.Count >= 20) return;
                Bitmap thumb = LoadThumb(path, Dpi.S(46));
                if (thumb == null) return;
                pendingImgs.Add(new PendingImg { Path = path, Name = name, Thumb = thumb });
                RefreshPending();
                UpdatePlaceholder();
                if (input != null) input.Focus();
            }
            catch { }
        }

        void RemovePending(PendingImg p)
        {
            pendingImgs.Remove(p);
            try { if (p.Thumb != null) p.Thumb.Dispose(); } catch { }
            RefreshPending();
            UpdatePlaceholder();
            if (input != null) input.Focus();
        }

        void RefreshPending()
        {
            if (pendingBar == null) return;
            pendingBar.Controls.Clear();
            int n = pendingImgs.Count;
            if (n == 0) { pendingBar.Height = 0; pendingBar.Visible = false; return; }
            pendingBar.Visible = true;
            pendingBar.Height = Dpi.S(62);
            int s = Dpi.S(46), pad = Dpi.S(6);
            for (int i = 0; i < n; i++)
            {
                int x = Dpi.S(4) + i * (s + pad);
                if (x + s > pendingBar.Width - Dpi.S(14))
                {
                    Label more = new Label();
                    more.Text = "+" + (n - i) + I18n.T("csImgSuffix");
                    more.ForeColor = FQ.Hint; more.Font = new Font("Microsoft YaHei", 8.5f);
                    more.AutoSize = true; more.Location = new Point(x + Dpi.S(2), Dpi.S(22));
                    pendingBar.Controls.Add(more);
                    break;
                }
                PendingImg p = pendingImgs[i];
                PictureBox pb = new PictureBox();
                pb.Image = p.Thumb; pb.SizeMode = PictureBoxSizeMode.Zoom;
                pb.BackColor = InputBg(); pb.Cursor = Cursors.Hand;
                pb.SetBounds(x, Dpi.S(9), s, s);
                string open = p.Path, nm = p.Name;
                pb.Click += delegate { try { System.Diagnostics.Process.Start(open); } catch { } };
                if (pendingTip != null) pendingTip.SetToolTip(pb, I18n.T("csPendingTip") + nm);
                pendingBar.Controls.Add(pb);

                Label del = new Label();
                del.Text = "×"; del.Font = new Font("Arial", 11f, FontStyle.Bold);
                del.ForeColor = Color.FromArgb(224, 84, 84); del.BackColor = InputBg();
                del.TextAlign = ContentAlignment.MiddleCenter;
                del.Size = new Size(Dpi.S(18), Dpi.S(18));
                del.Location = new Point(x + s - Dpi.S(10), Dpi.S(1));
                del.Cursor = Cursors.Hand;
                del.Click += delegate { RemovePending(p); };
                if (pendingTip != null) pendingTip.SetToolTip(del, I18n.T("csPendingDel"));
                pendingBar.Controls.Add(del);
            }
            Label cap = new Label();
            cap.Text = I18n.F("csPendingCap", n);
            cap.ForeColor = FQ.Hint; cap.Font = new Font("Microsoft YaHei", 8.5f);
            cap.AutoSize = true; cap.BackColor = InputBg();
            cap.Location = new Point(Dpi.S(4) + Math.Min(n, 8) * (s + pad) + Dpi.S(6), Dpi.S(24));
            if (cap.Right < pendingBar.Width - Dpi.S(4)) pendingBar.Controls.Add(cap);
        }

        // ---------- 多图折叠：连续同组图片合并成一条可展开 / 收起的气泡 ----------
        // 组标记编码在文件名前缀：ig<组号>_<序号>_<原文件名>，双方各自渲染时都认得
        static string ImgGroupId(CsMessage m)
        {
            if (m == null || m.Type != "FileDone" || !IsImageFile(m.FileName)) return null;
            string n = m.FileName ?? "";
            if (!n.StartsWith("ig", StringComparison.Ordinal)) return null;
            string[] a = n.Split(new char[] { '_' }, 3);
            if (a.Length != 3 || a[0].Length < 6) return null;
            int idx;
            if (!int.TryParse(a[1], out idx)) return null;
            return a[0];
        }

        static string ImageDisplayName(CsMessage m)
        {
            string n = m == null ? "" : (m.FileName ?? "");
            if (ImgGroupId(m) != null)
            {
                string[] a = n.Split(new char[] { '_' }, 3);
                if (a.Length == 3) return a[2];
            }
            return n;
        }

        void AddRow(Control c) { baseRows.Add(c); rowsPanel.Controls.Add(c); }

        void RegroupRows()
        {
            if (rowsPanel == null || regrouping) return;
            regrouping = true;
            try
            {
                List<Control> disp = new List<Control>();
                int i = 0;
                while (i < baseRows.Count)
                {
                    CsMessage m = baseRows[i].Tag as CsMessage;
                    string gid = ImgGroupId(m);
                    if (gid != null)
                    {
                        bool mine = m.From == CsNet.Uid();
                        List<CsMessage> grp = new List<CsMessage>();
                        int j = i;
                        while (j < baseRows.Count)
                        {
                            CsMessage mm = baseRows[j].Tag as CsMessage;
                            if (ImgGroupId(mm) != gid || (mm != null && (mm.From == CsNet.Uid()) != mine)) break;
                            grp.Add(mm); j++;
                        }
                        if (grp.Count >= 2) { disp.Add(BuildGroupRow(gid, grp, mine)); i = j; continue; }
                    }
                    disp.Add(baseRows[i]); i++;
                }
                List<Control> oldDisp = new List<Control>();
                foreach (Control c in rowsPanel.Controls) oldDisp.Add(c);
                rowsPanel.Controls.Clear();
                if (disp.Count > 0) rowsPanel.Controls.AddRange(disp.ToArray());
                // 被折叠 / 重建替换掉的旧展示行及时释放，避免反复展开收起累积 GDI 句柄
                foreach (Control c in oldDisp)
                    if (!rowsPanel.Controls.Contains(c)) { try { c.Dispose(); } catch { } }
            }
            finally { regrouping = false; }
        }

        Control BuildGroupRow(string gid, List<CsMessage> msgs, bool mine)
        {
            RowPanel row = new RowPanel();
            row.BackColor = RowBg();
            row.Width = RowWidthNow();
            row.Tag = new GroupTag { Id = gid, Items = msgs, Mine = mine };
            int avatar = Dpi.S(40), gap = Dpi.S(10), side = Dpi.S(14);
            int maxW = Math.Max(90, row.Width - side * 2 - avatar - gap * 2
                - ElementArt.MarkWidth() - ElementArt.CrestWidth());
            int mark = ElementArt.MarkWidth(), crest = ElementArt.CrestWidth();
            int xoff = mine ? 0 : crest;
            bool open = expandedGroups.Contains(gid);
            int cell = Dpi.S(74), pad = Dpi.S(6);
            int cardW = Math.Min(Dpi.S(292), Math.Max(Dpi.S(168), maxW - mark - crest));
            int cols = Math.Max(1, Math.Min(4, (cardW - Dpi.S(20)) / (cell + pad)));
            int rowsN = (msgs.Count + cols - 1) / cols;
            int headH = Dpi.S(32);
            int gridH = open ? rowsN * (cell + pad) + pad : 0;

            BubblePanel bubble = new BubblePanel(mine);
            bubble.Size = new Size(cardW + mark + crest, headH + gridH + Dpi.S(10));
            Label head = new Label();
            head.Text = (open ? I18n.T("csCollapse") : I18n.T("csExpand")) + "   " + I18n.F("csImagesCount", msgs.Count);
            head.ForeColor = mine ? Color.White : FQ.Text;
            head.BackColor = Color.Transparent;
            head.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            head.TextAlign = ContentAlignment.MiddleLeft;
            head.Cursor = Cursors.Hand;
            head.SetBounds(Dpi.S(10) + mark + xoff, Dpi.S(6), bubble.Width - Dpi.S(20) - mark - crest, headH);
            head.Click += delegate { ToggleGroup(gid); };
            bubble.Controls.Add(head);

            if (open)
            {
                for (int k = 0; k < msgs.Count; k++)
                {
                    CsMessage mm = msgs[k];
                    string ip = ReceivedImagePath(mm);
                    Bitmap th = ip != null ? LoadThumb(ip, cell) : null;
                    Control cellCtl;
                    if (th != null)
                    {
                        PictureBox pic = new PictureBox();
                        pic.Image = th; pic.SizeMode = PictureBoxSizeMode.Zoom;
                        pic.BackColor = Color.Transparent; pic.Cursor = Cursors.Hand;
                        pic.Size = new Size(cell, cell);
                        string op = ip;
                        pic.Click += delegate { try { System.Diagnostics.Process.Start(op); } catch { } };
                        ToolTip t = new ToolTip(); t.SetToolTip(pic, I18n.T("csViewLarge") + ImageDisplayName(mm));
                        cellCtl = pic;
                    }
                    else
                    {
                        Label lb = new Label();
                        lb.Text = I18n.T("csImageTag"); lb.ForeColor = mine ? Color.White : FQ.Text;
                        lb.BackColor = Color.Transparent; lb.TextAlign = ContentAlignment.MiddleCenter;
                        lb.Size = new Size(cell, cell);
                        cellCtl = lb;
                    }
                    cellCtl.Location = new Point(Dpi.S(10) + xoff + (k % cols) * (cell + pad),
                        headH + Dpi.S(6) + (k / cols) * (cell + pad));
                    bubble.Controls.Add(cellCtl);
                    AttachMenu(cellCtl, mm);
                }
            }
            AttachMenu(head, msgs[0]);
            AttachMenu(bubble, msgs[0]);

            PictureBox av = new PictureBox();
            av.SizeMode = PictureBoxSizeMode.Zoom;
            av.Size = new Size(avatar, avatar);
            av.Image = mine ? CsUi.AvatarByKey(CsNet.DisplayName(), AppData.CsAvatar, AppData.CsAvatarKey, avatar)
                : CsUi.Avatar(msgs[0].Name.Length > 0 ? msgs[0].Name : msgs[0].From, "", msgs[0].AvatarData, msgs[0].AvatarKey, avatar);
            row.Controls.Add(av);
            row.Controls.Add(bubble);
            int topPad = isGroup ? Dpi.S(22) : Dpi.S(12);
            if (mine)
            {
                av.Location = new Point(row.Width - avatar - side, Dpi.S(12));
                bubble.Location = new Point(row.Width - side - avatar - gap - bubble.Width, topPad);
            }
            else
            {
                av.Location = new Point(side, Dpi.S(12));
                bubble.Location = new Point(side + avatar + gap, topPad);
            }
            row.Height = topPad + bubble.Height + Dpi.S(10);
            return row;
        }

        void ToggleGroup(string gid)
        {
            if (expandedGroups.Contains(gid)) expandedGroups.Remove(gid);
            else expandedGroups.Add(gid);
            // 保持当前滚动位置，展开 / 收起都不会把视线甩到别处
            RegroupRows();
            LayoutRows();
        }

        void BuildUi()
        {
            // 顶部标题条（QQ 风格：标题 + 灰色副标题；五行皮肤由 SkinHeaderPanel 画渐变与饰线）
            SkinHeaderPanel top = new SkinHeaderPanel();
            top.RightReserve = isGroup ? 226 : 150;
            topPanel = top;
            top.Dock = DockStyle.None; top.BackColor = CardBg();   // 位置由 LayoutFrames 统一分配
            topTitle = new Label();
            topTitle.ForeColor = FQ.Text;
            topTitle.BackColor = Color.Transparent;
            topTitle.Font = new Font("Microsoft YaHei", 11.5f, FontStyle.Bold);
            topTitle.AutoSize = false; topTitle.AutoEllipsis = true;
            topTitle.TextAlign = ContentAlignment.MiddleLeft;
            topTitle.SetBounds(Dpi.S(58), Dpi.S(6), Dpi.S(200), Dpi.S(22));
            top.Controls.Add(topTitle);
            subTitle = new Label();
            subTitle.ForeColor = FQ.Hint;
            subTitle.BackColor = Color.Transparent;
            subTitle.Font = new Font("Microsoft YaHei", 8.5f);
            subTitle.AutoSize = false; subTitle.AutoEllipsis = true;
            subTitle.TextAlign = ContentAlignment.MiddleLeft;
            subTitle.SetBounds(Dpi.S(59), Dpi.S(28), Dpi.S(200), Dpi.S(18));
            top.Controls.Add(subTitle);

            // 左上角对方头像：在线彩色、离线灰化，右下角带状态圆点
            headAvatar = new AvatarView();
            headAvatar.Size = new Size(Dpi.S(36), Dpi.S(36));
            headAvatar.Location = new Point(Dpi.S(15), Dpi.S(8));
            headAvatar.BackColor = Color.Transparent;
            headAvatar.ShowArrows = true;
            headAvatar.OnSwitch = delegate(bool female) { CsUi.SwitchFigure(conv == "self" ? "self" : conv, female); };
            headAvatar.Cursor = Cursors.Hand;
            top.Controls.Add(headAvatar);

            // 顶部工具栏（QQ 风格：远程控制 / 发起群聊 / 更多，右侧竖居中）
            FlowLayoutPanel tools = new FlowLayoutPanel();
            tools.Dock = DockStyle.Right;
            tools.Width = Dpi.S(132);
            tools.FlowDirection = FlowDirection.RightToLeft;
            tools.WrapContents = false;
            tools.BackColor = CardBg();
            tools.Padding = new Padding(0, Dpi.S(12), Dpi.S(12), 0);
            top.Controls.Add(tools);

            IconToolButton remote = new IconToolButton(IconToolButton.Kind.Monitor, I18n.T("csRemoteCtl"));
            remote.Chevron = true;
            remote.Size = new Size(Dpi.S(48), Dpi.S(28));
            remote.Margin = new Padding(0, 0, Dpi.S(2), 0);
            remote.Click += delegate { ShowRemoteMenu(remote); };
            IconToolButton addGroup = new IconToolButton(IconToolButton.Kind.Plus, I18n.T("csStartGroup"));
            addGroup.Margin = new Padding(0, 0, Dpi.S(2), 0);
            addGroup.Click += delegate { StartGroupChat(); };
            IconToolButton more = new IconToolButton(IconToolButton.Kind.More, I18n.T("csMore"));
            more.Margin = new Padding(0);
            more.Click += delegate { ShowMoreMenu(more); };
            tools.Controls.Add(more);
            tools.Controls.Add(addGroup);
            tools.Controls.Add(remote);
            if (isGroup)
            {
                tools.Width = Dpi.S(206);
                Button gtools = GhostBtn(I18n.T("csGroupTools"), null);
                gtools.Size = new Size(Dpi.S(64), Dpi.S(28));
                gtools.Margin = new Padding(0, 0, Dpi.S(2), 0);
                gtools.Click += delegate { ShowMoreMenu(gtools); };
                tools.Controls.Add(gtools);
            }
            Controls.Add(top);

            // 左侧会话栏（默认隐藏）：细收放条贴在中部左边缘，点小箭头才把
            // 「好友 / 群聊」列表拉出来；展开时自动收起右侧资料栏（两栏互斥，避免聊天区过窄）
            leftHost = new Panel();
            leftHost.Dock = DockStyle.None;
            leftHost.BackColor = CardBg();
            leftHost.Width = Dpi.S(10);

            sideBar = new SideCollapseBar();
            sideBar.Dock = DockStyle.None;
            sideBar.Collapsed = !sideOpen;
            sideBar.Click += delegate { SetSideVisible(!sideOpen, true); };
            leftHost.Controls.Add(sideBar);
            sideTip = new ToolTip();
            sideTip.SetToolTip(sideBar, sideOpen ? I18n.T("csSideCollapse") : I18n.T("csSideExpand"));

            sidePanel = new Panel();
            sidePanel.Dock = DockStyle.None;
            sidePanel.BackColor = CardBg();
            sidePanel.Padding = new Padding(Dpi.S(6), Dpi.S(4), Dpi.S(4), Dpi.S(6));
            sidePanel.Visible = sideOpen;
            sideBold = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            convTree = new TreeView();
            convTree.ImageList = CsIcons.Tree();
            convTree.Dock = DockStyle.Fill;
            convTree.BorderStyle = BorderStyle.None;
            convTree.BackColor = CardBg();
            convTree.ForeColor = FQ.Text;
            convTree.HideSelection = false;
            convTree.FullRowSelect = true;
            convTree.ShowLines = false;
            convTree.ShowRootLines = false;
            convTree.ShowPlusMinus = false;
            convTree.ItemHeight = Dpi.S(21);
            convTree.NodeMouseClick += delegate(object s, TreeNodeMouseClickEventArgs e) { OnSideNodeClick(e); };
            sidePanel.Controls.Add(convTree);
            leftHost.Controls.Add(sidePanel);

            // 右侧资料栏（QQ 风格：头像居中、昵称、状态、签名、对方资料、对方形象、聊天文件）
            // 外层容器承载「细收放条 + 资料栏」，收起后只剩细条，点一下再展开
            rightHost = new Panel();
            rightHost.Dock = DockStyle.None;
            rightHost.BackColor = CardBg();
            rightHost.Width = infoOpen ? Dpi.S(208) : Dpi.S(10);

            infoBar = new InfoCollapseBar();
            infoBar.Dock = DockStyle.None;
            infoBar.Collapsed = !infoOpen;
            infoBar.Click += delegate { SetInfoVisible(!infoOpen, true); };
            rightHost.Controls.Add(infoBar);
            infoTip = new ToolTip();
            infoTip.SetToolTip(infoBar, infoOpen ? I18n.T("csInfoCollapse") : I18n.T("csInfoExpand"));

            Panel info = new Panel();
            infoPanel = info;
            info.Dock = DockStyle.None; info.BackColor = CardBg();
            info.Visible = infoOpen;
            infoContent = new Panel();
            infoContent.BackColor = CardBg();
            infoContent.Location = Point.Empty;
            info.Controls.Add(infoContent);
            avatarBox = new AvatarView();
            avatarBox.Size = new Size(Dpi.S(56), Dpi.S(56));
            avatarHome = avatarBox.Size; avatarLoc = avatarBox.Location;
            avatarBox.ShowArrows = true;
            avatarBox.OnSwitch = delegate(bool female) { CsUi.SwitchFigure(conv == "self" ? "self" : conv, female); };
            new ToolTip().SetToolTip(avatarBox, I18n.T("csAvatarSwitch"));
            avatarBox.Cursor = Cursors.Hand;
            avatarBox.DoubleClick += delegate { if (conv == "self") ChuanShu.OpenProfile(); };
            infoContent.Controls.Add(avatarBox);
            titleLab = new Label();
            titleLab.ForeColor = FQ.Text; titleLab.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
            titleLab.TextAlign = ContentAlignment.MiddleCenter;
            titleLab.AutoSize = false; titleLab.AutoEllipsis = true;
            titleLab.Cursor = Cursors.Hand;
            titleLab.DoubleClick += delegate { if (conv == "self") ChuanShu.OpenProfile(); };
            infoContent.Controls.Add(titleLab);
            infoLab = new Label();
            infoLab.ForeColor = FQ.Hint; infoLab.TextAlign = ContentAlignment.MiddleCenter;
            infoLab.Font = new Font("Microsoft YaHei", 8.5f);
            infoContent.Controls.Add(infoLab);

            // 只在自己的资料卡显示格格坞等级（徽章 + Lv.x 段位）
            levelPic2 = new PictureBox();
            levelPic2.Size = new Size(Dpi.S(26), Dpi.S(26));
            levelPic2.SizeMode = PictureBoxSizeMode.Zoom;
            levelPic2.BackColor = Color.Transparent;
            levelPic2.Visible = false;
            infoContent.Controls.Add(levelPic2);
            levelLab = new Label();
            levelLab.ForeColor = FQ.Accent;
            levelLab.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
            levelLab.AutoSize = true;
            levelLab.BackColor = Color.Transparent;
            levelLab.Visible = false;
            infoContent.Controls.Add(levelLab);
            memberCap = new Label();
            memberCap.Text = I18n.T("csGroupMembers"); memberCap.ForeColor = FQ.Hint;
            memberCap.Font = new Font("Microsoft YaHei", 8.5f);
            memberCap.AutoSize = true;
            memberCap.Visible = false;
            infoContent.Controls.Add(memberCap);
            memberList = new ListBox();
            memberList.BackColor = CardBg(); memberList.ForeColor = FQ.Text;
            memberList.BorderStyle = BorderStyle.None;
            memberList.ItemHeight = Dpi.S(18);
            memberList.Visible = false;
            memberList.DoubleClick += delegate
            {
                int i = memberList.SelectedIndex;
                if (i < 0 || i >= _members.Count) return;
                string uid = _members[i].Uid;
                if (uid == CsNet.Uid()) return;
                ChuanShu.OpenChat(uid);
            };
            // S4：owner-draw 角色徽标 + 在线点
            memberList.DrawMode = DrawMode.OwnerDrawFixed;
            memberList.ItemHeight = Dpi.S(26);
            memberList.DrawItem += Member_DrawItem;
            infoContent.Controls.Add(memberList);
            memberSearch = new TextBox();
            memberSearch.ForeColor = FQ.Text; memberSearch.BackColor = CardBg();
            memberSearch.BorderStyle = BorderStyle.FixedSingle;
            memberSearch.Font = new Font("Microsoft YaHei", 8.5f);
            memberSearch.Visible = false;
            memberSearch.TextChanged += delegate { RefreshMembers(); };
            infoContent.Controls.Add(memberSearch);
            fileCap = new Label();
            fileCap.Text = I18n.T("csChatFiles"); fileCap.ForeColor = FQ.Hint;
            fileCap.Font = new Font("Microsoft YaHei", 8.5f);
            fileCap.AutoSize = true;
            infoContent.Controls.Add(fileCap);
            openDir = new Label();
            openDir.Text = I18n.T("csOpenDir"); openDir.ForeColor = FQ.Accent;
            openDir.Cursor = Cursors.Hand; openDir.Font = new Font("Microsoft YaHei", 8.5f);
            openDir.AutoSize = true;
            openDir.Click += delegate { OpenSaveDir(); };
            infoContent.Controls.Add(openDir);

            // 对方资料：用户名 / 分组 / IP / 端口 / 状态 / 备注，对应飞秋右侧资料块
            peerCap = new Label();
            peerCap.Text = I18n.T("csPeerInfo"); peerCap.ForeColor = FQ.Hint;
            peerCap.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
            peerCap.AutoSize = true;
            infoContent.Controls.Add(peerCap);
            peerDetail = new PeerInfoBox();
            infoContent.Controls.Add(peerDetail);

            // 对方形象：圆角展示区，点击放大预览
            shapeCap = new Label();
            shapeCap.Text = I18n.T("csPeerShape"); shapeCap.ForeColor = FQ.Hint;
            shapeCap.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
            shapeCap.AutoSize = true;
            infoContent.Controls.Add(shapeCap);
            shapeBox = new ShapePanel();
            shapeBox.Cursor = Cursors.Hand;
            shapeBox.Paint += delegate(object s, PaintEventArgs pe) { PaintShape(pe.Graphics); };
            shapeBox.Click += delegate { ShowShapePreview(); };
            infoContent.Controls.Add(shapeBox);

            fileList = new ListBox();
            fileList.BackColor = CardBg(); fileList.ForeColor = FQ.Text;
            fileList.BorderStyle = BorderStyle.None;
            fileList.ItemHeight = Dpi.S(18);
            fileList.DoubleClick += delegate
            {
                if (fileList.SelectedItem == null) return;
                try { System.Diagnostics.Process.Start(CsNet.FindSavedPath(fileList.SelectedItem.ToString())); } catch { }
            };
            infoContent.Controls.Add(fileList);
            // 右侧资料栏：内容放进独立面板，用极简胶囊滑条手动滚动，不再出现系统灰轨
            info.AutoScroll = false;
            infoVScroll = new ThinScrollBar();
            infoVScroll.SmallChange = Dpi.S(36);
            infoVScroll.Visible = false;
            infoVScroll.ValueChanged += delegate { if (infoContent != null) infoContent.Top = -infoVScroll.Value; };
            info.Controls.Add(infoVScroll);
            infoVScroll.BringToFront();
            info.Resize += delegate { LayoutInfo(); };
            rightHost.Controls.Add(info);
            rightHost.Controls.SetChildIndex(infoBar, 0);   // 细条先切 10 宽
            rightHost.Controls.SetChildIndex(info, 1);      // 资料栏 Fill 拿剩余

            // 中间区容器：让右侧资料栏只占「标题条之下、输入区之上」的高度，
            // 避免资料栏一直延伸到窗口底部被输入区盖住
            centerPanel = new Panel();
            centerPanel.Dock = DockStyle.None;
            centerPanel.BackColor = ChatBg();

            // 消息记录区（浅灰底，QQ 聊天区观感）
            // 不用 AutoScroll：横竖两条滚动条会互相锁死（出现竖条→客户区变窄→又冒出横条），
            // 这里自己放一条竖滚动条，位置和显隐完全可控
            scroll = new Panel();
            scroll.Dock = DockStyle.None; scroll.AutoScroll = false;
            scroll.BackColor = ChatBg(); scroll.BorderStyle = BorderStyle.None;
            scroll.Resize += delegate { LayoutRows(); };
            rowsPanel = new SkinRowsPanel();
            rowsPanel.AutoSize = false;
            rowsPanel.BackColor = ChatBg();
            scroll.Controls.Add(rowsPanel);
            vScroll = new ThinScrollBar();
            vScroll.SetBounds(0, 0, Dpi.S(16), 10);
            vScroll.Visible = false;
            vScroll.SmallChange = Dpi.S(40);
            vScroll.ValueChanged += delegate { if (rowsPanel != null) rowsPanel.Top = -vScroll.Value; };
            scroll.Controls.Add(vScroll);
            vScroll.BringToFront();
            scroll.MouseWheel += delegate(object s, MouseEventArgs e) { WheelRows(e.Delta); };
            rowsPanel.MouseWheel += delegate(object s, MouseEventArgs e) { WheelRows(e.Delta); };
            centerPanel.Controls.Add(leftHost);
            centerPanel.Controls.Add(rightHost);
            centerPanel.Controls.Add(scroll);
            centerPanel.Controls.SetChildIndex(leftHost, 0);    // 左栏先切走 lw 宽
            centerPanel.Controls.SetChildIndex(rightHost, 1);   // 右栏再切走 208 宽
            centerPanel.Controls.SetChildIndex(scroll, 2);      // 消息区 Fill 拿剩余

            // 右侧文件列表已在资料栏创建
            RefreshFileList();

            // 底部输入区：白色圆角输入卡，工具条压在卡底，发送/关闭靠右
            Panel bottom = new Panel();
            bottomPanel = bottom;
            bottom.Dock = DockStyle.None; bottom.BackColor = ChatBg();
            bottom.Padding = new Padding(Dpi.S(13), Dpi.S(9), Dpi.S(13), Dpi.S(11));

            InputCard card = new InputCard();
            inputCard = card;
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(Dpi.S(13), Dpi.S(ElementArt.Is(ChatSkin.Current.Key) ? 17 : 9), Dpi.S(11), Dpi.S(5));
            bottom.Controls.Add(card);

            // 输入区顶部的拖动分隔条：上下拖可放大 / 缩小输入框，双击在默认与加高之间切换
            inputGrip = new Panel();
            inputGrip.BackColor = ChatBg();
            inputGrip.Cursor = Cursors.SizeNS;
            inputGrip.Height = Dpi.S(8);
            inputGrip.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int w = Dpi.S(38);
                Rectangle r = new Rectangle((inputGrip.Width - w) / 2, Dpi.S(2), w, Dpi.S(4));
                using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(2)))
                using (SolidBrush b = new SolidBrush(gripHot
                    ? (Color.FromArgb(160, 166, 178))
                    : (Color.FromArgb(200, 205, 214))))
                    g.FillPath(b, p);
            };
            inputGrip.MouseEnter += delegate { gripHot = true; inputGrip.Invalidate(); };
            inputGrip.MouseLeave += delegate { gripHot = false; inputGrip.Invalidate(); };
            inputGrip.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                gripDrag = true;
                gripStartY = inputGrip.PointToScreen(e.Location).Y;
                gripStartH = bottom.Height;
            };
            inputGrip.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!gripDrag) return;
                int dy = gripStartY - inputGrip.PointToScreen(e.Location).Y;
                SetInputHeight(gripStartH + dy, false);
            };
            inputGrip.MouseUp += delegate
            {
                if (!gripDrag) return;
                gripDrag = false;
                AppData.CsChatInputH = bottom.Height;
                AppData.SaveSettings();
            };
            inputGrip.DoubleClick += delegate
            {
                int def = Dpi.S(178);
                int big = Math.Max(def + Dpi.S(90), (int)(ClientSize.Height * 0.46));
                SetInputHeight(bottom.Height > def + Dpi.S(30) ? def : big, true);
            };
            inputGrip.Resize += delegate { inputGrip.Invalidate(); };
            bottom.Controls.Add(inputGrip);
            inputGrip.BringToFront();
            gripTip = new ToolTip();
            gripTip.SetToolTip(inputGrip, I18n.T("csGripTip"));

            // 五行皮肤边框已统一由 InputCard 自绘（与填充共用同一圆角路径），
            // 底板不再额外画一圈，避免缩放后两层圆角错位留下断弧「毛边」。

            input = new EmojiTextBox();
            input.Multiline = true; input.Dock = DockStyle.Fill;
            input.BorderStyle = BorderStyle.None;
            input.BackColor = InputBg(); input.ForeColor = FQ.Text;
            input.Font = new Font("Microsoft YaHei", 10f);
            input.ScrollBars = ScrollBars.None;
            CaretFx.Set(input);
            card.Controls.Add(input);

            placeholder = new Label();
            placeholder.Text = I18n.T("csInputHint");
            placeholder.ForeColor = FQ.Hint;
            placeholder.BackColor = InputBg();
            placeholder.AutoSize = true;
            placeholder.Font = new Font("Microsoft YaHei", 9f);
            placeholder.Cursor = Cursors.IBeam;
            placeholder.Location = new Point(Dpi.S(14), Dpi.S(10));
            placeholder.Click += delegate { input.Focus(); };
            card.Controls.Add(placeholder);
            placeholder.BringToFront();

            // 待发送图片托盘：截图 / 粘贴 / 选图都先出现在这里，点「发送」才发出
            pendingBar = new Panel();
            pendingBar.Dock = DockStyle.Bottom;
            pendingBar.Height = 0;
            pendingBar.BackColor = InputBg();
            pendingBar.Visible = false;
            card.Controls.Add(pendingBar);
            pendingTip = new ToolTip();

            // 工具条与「关闭 / 发送」合并成同一排：左边功能图标，右边收发送
            Panel bar = new Panel();
            bar.Dock = DockStyle.Bottom; bar.Height = Dpi.S(42); bar.BackColor = CardBg();
            card.Controls.Add(bar);

            IconToolButton emo = new IconToolButton(IconToolButton.Kind.Smile, I18n.T("csEmojiTip"));
            IconToolButton shot = new IconToolButton(IconToolButton.Kind.Shot, I18n.T("csShotTip"));
            IconToolButton img = new IconToolButton(IconToolButton.Kind.Image, I18n.T("csImageTip"));
            IconToolButton file = new IconToolButton(IconToolButton.Kind.File, I18n.T("csFileTip"));
            IconToolButton folder = new IconToolButton(IconToolButton.Kind.Folder, I18n.T("csFolderTip"));
            IconToolButton shake = new IconToolButton(IconToolButton.Kind.Bolt, I18n.T("csShakeTip"));
            IconToolButton histBtn = new IconToolButton(IconToolButton.Kind.Clock, I18n.T("csHistoryTip"));
            IconToolButton phrase = new IconToolButton(IconToolButton.Kind.Phrase, I18n.T("csPhraseTip"));
            emo.Click += delegate { PickEmoji(emo); };
            phrase.Click += delegate { PickPhrase(); };
            shot.Click += delegate { CaptureScreen(); };
            img.Click += delegate { PickImages(); };
            file.Click += delegate { SendAnyFile(); };
            folder.Click += delegate { SendFolder(); };
            shake.Click += delegate { SendShake(); };
            histBtn.Click += delegate { OpenHistory(); };
            const int pitch = 32;
            int iy = Dpi.S(7);
            IconToolButton[] leftIcons = { emo, shot, img, file, folder, shake, phrase };
            for (int i = 0; i < leftIcons.Length; i++)
            {
                leftIcons[i].Location = new Point(Dpi.S(i * pitch), iy);
                bar.Controls.Add(leftIcons[i]);
            }

            Button closeBtn = GhostBtn(I18n.T("csCloseBtn"), delegate { Close(); });
            Button send = SendBtn(I18n.T("csSendBtn"), delegate { DoSend(); });
            bar.Controls.Add(closeBtn); bar.Controls.Add(send); bar.Controls.Add(histBtn);
            bar.Resize += delegate
            {
                send.Location = new Point(bar.Width - send.Width, iy);
                closeBtn.Location = new Point(send.Left - closeBtn.Width - Dpi.S(4), iy);
                histBtn.Location = new Point(closeBtn.Left - histBtn.Width - Dpi.S(8), iy);
                // 窗口很窄时从右往左收起左侧图标，保证不会压到「聊天记录 / 关闭 / 发送」
                int limit = histBtn.Left - Dpi.S(6);
                for (int i = leftIcons.Length - 1; i >= 0; i--)
                {
                    IconToolButton b2 = leftIcons[i];
                    b2.Visible = b2.Right <= limit;
                    if (b2.Visible) break;
                }
            };

            input.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    DoSend();
                }
                // 输入框为空时按退格，删掉最后一张待发图片（截图粘贴后可直接删）
                else if ((e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete) && input.TextLength == 0
                    && pendingImgs != null && pendingImgs.Count > 0)
                {
                    e.SuppressKeyPress = true;
                    RemovePending(pendingImgs[pendingImgs.Count - 1]);
                }
            };
            input.TextChanged += delegate { UpdatePlaceholder(); };
            input.KeyPress += delegate(object s, KeyPressEventArgs e)
            {
                if (isGroup && e.KeyChar == '@')
                {
                    try { BeginInvoke((MethodInvoker)delegate { ShowMentionMenu(); }); } catch { }
                }
            };
            input.GotFocus += delegate { UpdatePlaceholder(); card.Active = true; card.Invalidate(); bottom.Invalidate(); };
            input.LostFocus += delegate { UpdatePlaceholder(); card.Active = false; card.Invalidate(); bottom.Invalidate(); };

            Controls.Add(bottom);
            Controls.Add(centerPanel);
            Resize += delegate { LayoutFrames(); };
            SetInfoVisible(infoOpen, false);
            LayoutFrames();
            UpdatePlaceholder();
        }

        static Color ChatBg() { return ChatSkin.Current.Body; }
        static Color CardBg() { return ChatSkin.Current.Card; }
        static Color LineCol() { return ChatSkin.Current.Line; }
        // 五行皮肤：消息行透明，让底纹透出来；输入框用极淡的同色系底
        static Color RowBg() { ChatSkin s = ChatSkin.Current; return ElementArt.Is(s.Key) ? Color.Transparent : s.Body; }
        static Color InputBg() { ChatSkin s = ChatSkin.Current; return ElementArt.Is(s.Key) ? ElementArt.Mix(s.Accent, Color.White, 0.955f) : s.Card; }

        // 自己的个人形象改了：只刷新自己的会话窗口（标题头像 / 右侧我的形象）
        internal void RefreshSelfFigure()
        {
            if (conv != "self") return;
            RefreshPeerInfo();
            if (headAvatar != null) headAvatar.Invalidate();
        }

        internal void RefreshSkin()
        {
            FQ.ApplySkin();
            BackColor = ChatBg();
            ChatSkin nowSkin = ChatSkin.Current;
            bool el = ElementArt.Is(nowSkin.Key);
            if (topPanel != null) { topPanel.BackColor = CardBg(); topPanel.Invalidate(true); }
            if (infoPanel != null) { infoPanel.BackColor = CardBg(); infoPanel.Invalidate(); }
            if (leftHost != null) leftHost.BackColor = CardBg();
            if (sidePanel != null) sidePanel.BackColor = CardBg();
            if (convTree != null) { convTree.BackColor = CardBg(); convTree.ForeColor = FQ.Text; }
            if (sideBar != null) sideBar.Invalidate();
            if (sideOpen) RefreshSideList();
            if (scroll != null) scroll.BackColor = ChatBg();
            if (rowsPanel != null)
            {
                rowsPanel.BackColor = ChatBg();
                foreach (Control c in rowsPanel.Controls) c.BackColor = RowBg();
                rowsPanel.Invalidate(true);
            }
            if (bottomPanel != null) { bottomPanel.BackColor = ChatBg(); bottomPanel.Invalidate(); }
            if (inputGrip != null) { inputGrip.BackColor = ChatBg(); inputGrip.Invalidate(); }
            if (headAvatar != null) headAvatar.BackColor = Color.Transparent;   // 换肤后头像底色也要重画
            // 换肤后保持顶栏昵称等级色：群聊不着色；单聊自己取本机等级、对方取好友等级
            int topRank = -1;
            if (!isGroup)
            {
                if (conv == "self") topRank = Level.Index();
                else { CsPeer tp; lock (CsStore.Peers) { CsStore.Peers.TryGetValue(conv, out tp); } if (tp != null) topRank = tp.Level; }
            }
            if (topTitle != null) { topTitle.ForeColor = topRank >= 0 ? CsUi.RankColor(topRank) : FQ.Text; topTitle.BackColor = Color.Transparent; }
            if (subTitle != null) { subTitle.ForeColor = FQ.Hint; subTitle.BackColor = Color.Transparent; }
            if (titleLab != null) titleLab.ForeColor = FQ.Text;
            if (infoLab != null) infoLab.ForeColor = FQ.Hint;
            if (levelLab != null) levelLab.ForeColor = FQ.Accent;
            if (inputCard != null)
            {
                inputCard.Padding = new Padding(Dpi.S(13), Dpi.S(el ? 17 : 9), Dpi.S(11), Dpi.S(5));
                inputCard.Invalidate();
            }
            if (input != null) { input.BackColor = InputBg(); input.ForeColor = FQ.Text; }
            if (placeholder != null) { placeholder.BackColor = InputBg(); placeholder.ForeColor = FQ.Hint; }
            if (pendingBar != null) { pendingBar.BackColor = InputBg(); pendingBar.Invalidate(true); }
            if (bottomPanel != null) PaintSkinSubtree(bottomPanel);
            if (topPanel != null) PaintSkinSubtree(topPanel);
            if (infoPanel != null) PaintSkinSubtree(infoPanel);
            RefreshPeerInfo();
            if (rowsPanel != null && rowsPanel.Controls.Count > 0) LoadHistory();
            Invalidate(true);
        }

        // 换肤时统一刷新输入卡、工具条、按钮等子控件，避免只换背景不换强调色
        void PaintSkinSubtree(Control parent)
        {
            if (parent == null) return;
            foreach (Control c in parent.Controls)
            {
                if (c is TextBox)
                {
                    c.BackColor = InputBg();
                    c.ForeColor = FQ.Text;
                }
                else if (c is ListBox)
                {
                    c.BackColor = CardBg();
                    c.ForeColor = FQ.Text;
                }
                else if (c is Button)
                {
                    Button b = (Button)c;
                    if (b.Text == I18n.T("csSendBtn")) b.BackColor = FQ.Accent;
                    else if (b.Text == I18n.T("csCloseBtn")) b.ForeColor = FQ.Hint;
                    else if (b.FlatStyle == FlatStyle.Flat && b.BackColor != Color.Transparent)
                        b.BackColor = CardBg();
                }
                else if (c is Panel)
                {
                    if (c == inputGrip) c.BackColor = ChatBg();
                    else if (c == pendingBar) c.BackColor = InputBg();
                    else c.BackColor = CardBg();
                }
                else if (c is Label)
                {
                    if (c == placeholder) { c.BackColor = InputBg(); c.ForeColor = FQ.Hint; }
                    else if (c == topTitle || c == subTitle) c.BackColor = Color.Transparent;
                    else c.BackColor = CardBg();
                }
                c.Invalidate();
                PaintSkinSubtree(c);
            }
        }

        void UpdatePlaceholder()
        {
            if (placeholder == null || input == null) return;
            int n = pendingImgs == null ? 0 : pendingImgs.Count;
            placeholder.Text = n > 0
                ? I18n.F("csAddedImages", n)
                : I18n.T("csInputHint");
            placeholder.Visible = input.Text.Length == 0 && !input.Focused;
        }

        Button IconBtn(string glyph, string tip, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = glyph; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.Font = new Font("Segoe UI Emoji", 13f);
            b.ForeColor = FQ.Text; b.BackColor = CardBg();
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(238, 240, 243);
            b.Size = new Size(Dpi.S(30), Dpi.S(28));
            b.TabStop = false;
            b.Click += onClick;
            if (tip != null) { ToolTip t = new ToolTip(); t.SetToolTip(b, tip); }
            return b;
        }

        Button SendBtn(string text, EventHandler onClick)
        {
            Button b = new SkinSendButton();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.BackColor = FQ.Accent; b.ForeColor = Color.White;
            b.Font = new Font("Microsoft YaHei", 9.5f);
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(FQ.Accent);
            b.Size = new Size(Dpi.S(84), Dpi.S(28));
            b.Click += onClick;
            return b;
        }

        // 手动分配顶栏 / 输入区 / 中间区的边界：Dock 顺序一旦变化，
        // 右侧资料栏就会被输入区压住，所以这里全部按尺寸显式计算
        void LayoutFrames()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            // Chrome 自绘标题条占顶部 34px，绝对定位重排要整体下移，否则标题条盖住资料头部
            int oy = Chrome.TitleH(this);
            int th = Dpi.S(52), bh = ClampInputH(AppData.CsChatInputH);
            if (topPanel != null) topPanel.SetBounds(0, oy, w, th);
            // 标题条文字随窗口左右拉宽尽量显示，显示不完由 AutoEllipsis 补 ...
            int titleW = Math.Max(Dpi.S(40), w - Dpi.S(58) - Dpi.S(148));
            if (topTitle != null) topTitle.SetBounds(Dpi.S(58), Dpi.S(6), titleW, Dpi.S(22));
            if (subTitle != null) subTitle.SetBounds(Dpi.S(59), Dpi.S(28), titleW, Dpi.S(18));
            // 窗口尺寸变化时终止头像抖动并归位，避免动画中的临时坐标被当成基准
            if (avatarTimer != null)
            {
                avatarTimer.Stop(); avatarTimer.Dispose(); avatarTimer = null;
                if (avatarBox != null && avatarBox.Visible) avatarBox.Bounds = new Rectangle(
                    avatarBox.Bounds.X, avatarBox.Bounds.Y, Dpi.S(56), Dpi.S(56));
            }
            if (headAvatar != null) headAvatar.SetBounds(Dpi.S(15), Dpi.S(8), Dpi.S(36), Dpi.S(36));
            if (bottomPanel != null) bottomPanel.SetBounds(0, h - bh, w, bh);
            if (inputGrip != null) inputGrip.SetBounds(0, 0, Math.Max(0, w), Dpi.S(8));
            int ch = Math.Max(Dpi.S(80), h - oy - th - bh);
            if (centerPanel != null) centerPanel.SetBounds(0, oy + th, w, ch);
            if (scroll != null)
            {
                int lw = sideOpen ? Dpi.S(190) : Dpi.S(10);
                int rw = infoOpen ? Dpi.S(208) : Dpi.S(10);
                if (leftHost != null) leftHost.SetBounds(0, 0, lw, ch);
                if (rightHost != null) rightHost.SetBounds(w - rw, 0, rw, ch);
                scroll.SetBounds(lw, 0, Math.Max(0, w - lw - rw), ch);
            }
            LayoutLeftHost();
            LayoutRightHost();
            if (infoPanel != null && infoPanel.Visible) LayoutInfo();   // 抖动被中断后头像位置需要重排
        }

        // 输入区默认高度；用户拖动过后用保存值，并限制在当前窗口可用范围内
        static int DefaultInputH() { return Dpi.S(178); }

        int ClampInputH(int want)
        {
            int def = DefaultInputH();
            if (want <= 0) return def;
            int max = ClientSize.Height - Chrome.TitleH(this) - Dpi.S(52) - Dpi.S(150);
            if (max < def) max = def + Dpi.S(60);
            return Math.Max(Dpi.S(120), Math.Min(max, want));
        }

        // 设置输入区高度：save=true 时写入配置（拖动过程中只重排，不落盘）
        void SetInputHeight(int px, bool save)
        {
            int v = ClampInputH(px);
            AppData.CsChatInputH = v;
            LayoutFrames();
            if (save) AppData.SaveSettings();
        }

        // 右侧栏内部：细收放条 10 宽靠左，资料栏吃满其余宽度
        void LayoutRightHost()
        {
            if (rightHost == null || infoBar == null || infoPanel == null) return;
            int h = rightHost.ClientSize.Height, w = rightHost.ClientSize.Width;
            if (w <= 0) return;
            infoBar.SetBounds(0, 0, Dpi.S(10), h);
            if (infoPanel.Visible) infoPanel.SetBounds(Dpi.S(10), 0, Math.Max(0, w - Dpi.S(10)), h);
        }

        // 左侧栏内部：会话列表吃满左侧，收放细条贴右边缘（与消息区相邻）
        void LayoutLeftHost()
        {
            if (leftHost == null || sideBar == null || sidePanel == null) return;
            int h = leftHost.ClientSize.Height, w = leftHost.ClientSize.Width;
            if (w <= 0) return;
            sideBar.SetBounds(Math.Max(0, w - Dpi.S(10)), 0, Dpi.S(10), h);
            if (sidePanel.Visible) sidePanel.SetBounds(0, 0, Math.Max(0, w - Dpi.S(10)), h);
        }

        // 右侧资料栏排版：窗口缩放 / 收放切换时统一重排，避免各处零散定位
        void LayoutInfo()
        {
            if (infoPanel == null || avatarBox == null) return;
            int contentW = Math.Max(Dpi.S(40), infoPanel.ClientSize.Width - Dpi.S(18));
            if (infoContent != null && infoContent.Width != contentW) infoContent.Width = contentW;
            int w = contentW - Dpi.S(2);
            int h = infoPanel.ClientSize.Height;
            if (w <= Dpi.S(8)) return;

            avatarBox.Location = new Point((w - avatarBox.Width) / 2, Dpi.S(10));
            avatarLoc = avatarBox.Location; avatarHome = avatarBox.Size;
            titleLab.SetBounds(0, Dpi.S(62), w, Dpi.S(22));

            if (isGroup)
            {
                avatarBox.Visible = true;
                titleLab.Visible = true; infoLab.Visible = true;
                avatarBox.Location = new Point((w - avatarBox.Width) / 2, Dpi.S(10));
                titleLab.SetBounds(0, Dpi.S(62), w, Dpi.S(22));
                infoLab.SetBounds(Dpi.S(12), Dpi.S(86), w - Dpi.S(24), Dpi.S(34));
                memberCap.Location = new Point(Dpi.S(16), Dpi.S(126));
                int listTop = Dpi.S(178);
                int listW = w - Dpi.S(24);
                if (memberSearch != null)
                {
                    memberSearch.Visible = true;
                    // 单行 TextBox 实际高度由字体决定（高 DPI 下可能大于 Dpi.S(24)），按真实高度顺延列表顶部，避免压住第一位成员
                    int searchH = Math.Max(Dpi.S(24), memberSearch.PreferredHeight);
                    memberSearch.SetBounds(Dpi.S(12), Dpi.S(148), listW, searchH);
                    // 保留原有最小间距；若系统字体使搜索框实际更高，再顺延列表顶部
                    listTop = Math.Max(Dpi.S(178), memberSearch.Bottom + Dpi.S(10));
                }
                memberList.IntegralHeight = false;
                memberList.SetBounds(Dpi.S(12), listTop, listW, Math.Max(Dpi.S(40), h - listTop - Dpi.S(12)));
                memberCap.Visible = true; memberList.Visible = true;
                peerCap.Visible = false; peerDetail.Visible = false;
                shapeCap.Visible = false; shapeBox.Visible = false;
                fileCap.Visible = false; openDir.Visible = false; fileList.Visible = false;
                LayoutInfoScroll(0);
                return;
            }

            // 单聊：右栏专注「对方资料 + 对方形象」，头像与昵称已在标题条和气泡里，不重复占位
            bool selfCard = (conv == "self");
            avatarBox.Visible = false; titleLab.Visible = false; infoLab.Visible = false;
            levelPic2.Visible = false; levelLab.Visible = false;

            peerCap.Text = selfCard ? I18n.T("csMyInfo") : I18n.T("csPeerInfo");
            peerCap.Location = new Point(Dpi.S(16), Dpi.S(12));
            int detailH = peerDetail != null ? peerDetail.MeasureHeight(w - Dpi.S(30)) : Dpi.S(60);
            if (detailH < Dpi.S(56)) detailH = Dpi.S(56);
            peerDetail.SetBounds(Dpi.S(16), Dpi.S(32), w - Dpi.S(30), detailH);
            shapeCap.Location = new Point(Dpi.S(16), Dpi.S(32) + detailH + Dpi.S(12));
            // 全身立绘需要更高一些：优先给形象留出高度，聊天文件保持在下方可滚动
            int shapeTop = shapeCap.Top + Dpi.S(18);
            int shapeH = Math.Max(Dpi.S(140), Math.Min(Dpi.S(340), h - shapeTop - Dpi.S(96)));
            shapeBox.SetBounds(Dpi.S(14), shapeTop, w - Dpi.S(28), shapeH);
            int y = shapeTop + shapeH + Dpi.S(8);

            fileCap.Location = new Point(Dpi.S(16), y);
            openDir.Location = new Point(w - Dpi.S(16) - openDir.Width, y);
            fileList.SetBounds(Dpi.S(12), y + Dpi.S(22), w - Dpi.S(24), Math.Max(Dpi.S(52), h - y - Dpi.S(30)));
            peerCap.Visible = true; peerDetail.Visible = true;
            shapeCap.Visible = true; shapeBox.Visible = true;
            memberCap.Visible = false; memberList.Visible = false;
            if (memberSearch != null) memberSearch.Visible = false;
            fileCap.Visible = true; openDir.Visible = true; fileList.Visible = true;
            // 内容超出可见高度时允许滚动，不挤掉下方聊天文件
            LayoutInfoScroll(y + Dpi.S(84));
        }

        void LayoutInfoScroll(int contentH)
        {
            if (infoPanel == null || infoContent == null || infoVScroll == null || infoPanel.IsDisposed) return;
            int vw = Math.Max(1, infoPanel.ClientSize.Width);
            int vh = Math.Max(1, infoPanel.ClientSize.Height);
            int cw = Math.Max(Dpi.S(40), vw - Dpi.S(18));
            int need = Math.Max(vh, contentH);
            int keep = infoVScroll.Value;
            infoContent.SetBounds(0, 0, cw, need);
            infoVScroll.SetBounds(vw - Dpi.S(16), Dpi.S(4), Dpi.S(16), Math.Max(1, vh - Dpi.S(8)));
            infoVScroll.LargeChange = vh;
            infoVScroll.Maximum = Math.Max(1, need - 1);
            infoVScroll.SetValueSilent(Math.Min(keep, infoVScroll.MaxValue));
            infoVScroll.Visible = infoVScroll.MaxValue > 0;
            infoContent.Top = -infoVScroll.Value;
            infoVScroll.BringToFront();
        }

        void WheelInfo(int delta)
        {
            if (infoVScroll == null || infoContent == null || infoVScroll.MaxValue <= 0) return;
            int step = Math.Max(Dpi.S(36), infoVScroll.LargeChange / 4);
            infoVScroll.Value = infoVScroll.Value + (delta > 0 ? -step : step);
            infoContent.Top = -infoVScroll.Value;
        }

        // 显示 / 隐藏右侧资料栏；细条始终保留，随时可再展开
        // 与左侧会话栏互斥：打开右栏时先收起左栏，保证消息区宽度
        void SetInfoVisible(bool on, bool save)
        {
            if (rightHost == null || infoBar == null) return;
            if (on && sideOpen) SetSideVisible(false, false);
            infoOpen = on;
            infoBar.Collapsed = !on;
            infoBar.Invalidate();
            if (infoPanel != null) infoPanel.Visible = on;
            if (infoTip != null) infoTip.SetToolTip(infoBar, on ? I18n.T("csInfoCollapse") : I18n.T("csInfoExpand"));
            LayoutFrames();
            if (on) LayoutInfo();
            if (save) { AppData.CsChatInfoShow = on; AppData.SaveSettings(); }
        }

        // 显示 / 隐藏左侧会话栏；展开时自动收起右侧资料栏（两栏互斥）
        void SetSideVisible(bool on, bool save)
        {
            if (leftHost == null || sideBar == null || sidePanel == null) return;
            if (on && infoOpen) SetInfoVisible(false, false);
            sideOpen = on;
            sideBar.Collapsed = !on;
            sideBar.Invalidate();
            sidePanel.Visible = on;
            if (sideTip != null) sideTip.SetToolTip(sideBar, on ? I18n.T("csSideCollapse") : I18n.T("csSideExpand"));
            if (on) RefreshSideList();
            LayoutFrames();
            // 左栏「默认隐藏」，状态不落盘：每次打开聊天窗都从收起开始
        }

        // 左侧会话列表：好友（在线优先）+ 群聊，未读高亮，当前会话加粗并选中
        void RefreshSideList()
        {
            if (convTree == null) return;
            string selfUid = CsNet.Uid();
            convTree.BeginUpdate();
            try
            {
                // ImageList 绑定后动态 Add 图像不会刷新 TreeView 的原生图像列表，
                // 新头像索引会回退到 index 0（群图标）→ 表现为「好友显示默认群头像」。
                // 先解绑，待 AvatarIndex 把头像全部加入后末尾重新绑定（同 好友管理器 自测#19）。
                convTree.ImageList = null;
                convTree.Nodes.Clear();

                List<CsPeer> list = new List<CsPeer>();
                lock (CsStore.Peers)
                    foreach (CsPeer p in CsStore.Peers.Values)
                        if (p.Uid != selfUid) list.Add(p);
                list.Sort(delegate(CsPeer a, CsPeer b)
                {
                    bool ao = CsUi.IsOnline(a.Status), bo = CsUi.IsOnline(b.Status);
                    if (ao != bo) return ao ? -1 : 1;
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });

                TreeNode friends = new TreeNode(I18n.T("csTabFriends") + "  " + list.Count);
                friends.Tag = "root:friends";
                friends.ImageIndex = 1;   // 好友用「人」图标（1=Person，2+=头像），不要用群图标
                friends.ForeColor = FQ.Hint;
                friends.NodeFont = sideBold;
                foreach (CsPeer p in list) friends.Nodes.Add(SidePeerNode(p));
                if (list.Count == 0)
                {
                    CsPeer self = CsStore.SelfPeer();
                    TreeNode sn = new TreeNode(self.Name + I18n.T("csMeSuffix"));
                    sn.Tag = "self";
                    sn.ImageIndex = 1;   // 自己也是「人」图标，不要用群图标
                    sn.ForeColor = FQ.Accent;
                    friends.Nodes.Add(sn);
                }

                TreeNode groups = new TreeNode(I18n.T("csTabGroups") + "  " + CsStore.Groups.Count);
                groups.Tag = "root:groups";
                groups.ImageIndex = 0;   // 群聊用群图标
                groups.ForeColor = FQ.Hint;
                groups.NodeFont = sideBold;
                foreach (KeyValuePair<string, CsGroup> g in CsStore.Groups)
                {
                    int gu = ChuanShu.UnreadOf(g.Key);
                    string gt = g.Value.Name + (gu > 0 ? " (" + gu + ")" : "");
                    TreeNode n = new TreeNode(gt);
                    n.Tag = "g:" + g.Key;
                    n.ImageIndex = 0;
                    if (ChuanShu.UnreadOf(g.Key) > 0) n.ForeColor = FQ.Accent;
                    groups.Nodes.Add(n);
                }

                convTree.Nodes.Add(friends);
                convTree.Nodes.Add(groups);
                friends.Expand();
                groups.Expand();

                TreeNode cur = FindSideNode(conv);
                if (cur != null) { cur.NodeFont = sideBold; convTree.SelectedNode = cur; }
            }
            finally { convTree.EndUpdate(); }
        }

        TreeNode FindSideNode(string target)
        {
            if (convTree == null || convTree.Nodes.Count == 0) return null;
            string want = target == "self" ? "self" : (target.StartsWith("g_") ? "g:" + target : "p:" + target);
            foreach (TreeNode root in convTree.Nodes)
                foreach (TreeNode n in root.Nodes)
                    if (n.Tag != null && n.Tag.ToString() == want) return n;
            return null;
        }

        TreeNode SidePeerNode(CsPeer p)
        {
            int unread = ChuanShu.UnreadOf(p.Uid);
            bool hasRemark = !string.IsNullOrEmpty(p.Remark);
            string text = hasRemark ? p.Remark : (p.Name ?? "");
            bool showIp = AppData.CsShowIpInList && !(hasRemark && AppData.CsHideHostOnRemark);
            if (showIp && !string.IsNullOrEmpty(p.IP)) text += "  " + p.IP;
            TreeNode n = new TreeNode(unread > 0 ? text + " (" + unread + ")" : text);
            n.Tag = "p:" + p.Uid;
            n.ImageIndex = CsIcons.AvatarIndex(p.Uid, p.Name, p.Avatar, p.AvatarKey);
            n.ForeColor = unread > 0 ? FQ.Accent
                : (CsStore.IsBlocked(p.Uid) ? FQ.Hint : (CsUi.IsOnline(p.Status) ? FQ.Text : FQ.Hint));
            n.ToolTipText = p.Name + " · " + CsUi.StatusText(p.Status) + " · " + p.IP;
            return n;
        }

        void OnSideNodeClick(TreeNodeMouseClickEventArgs e)
        {
            if (e.Node == null || e.Node.Tag == null) return;
            string tag = e.Node.Tag.ToString();
            if (tag.StartsWith("p:")) SwitchConv(tag.Substring(2));
            else if (tag.StartsWith("g:")) SwitchConv(tag.Substring(2));
            else if (tag == "self") SwitchConv("self");
        }

        // 窗口内就地切换会话：保留窗口位置，不新开窗
        void SwitchConv(string target)
        {
            if (string.IsNullOrEmpty(target) || target == conv) return;
            string old = conv;

            // 清掉上一个会话的临时状态，避免待发图片 / 已读回执 / 形象缓存串到新会话
            foreach (PendingImg p in pendingImgs) { try { if (p.Thumb != null) p.Thumb.Dispose(); } catch { } }
            pendingImgs.Clear();
            RefreshPending();
            if (historyForm != null && !historyForm.IsDisposed) { try { historyForm.Close(); } catch { } }
            ackedIds.Clear();
            expandedGroups.Clear();
            lastShapeKey = "";
            if (shapeBmp != null) { try { shapeBmp.Dispose(); } catch { } shapeBmp = null; }
            shapeFrame = 0;
            lastTime = DateTime.MinValue;
            if (input != null) input.Clear();

            conv = target;
            isGroup = conv.StartsWith("g_");

            ChuanShu.RebindChat(this, old, conv);
            ChuanShu.ClearUnread(conv);

            LayoutFrames();
            LoadHistory();
            RefreshPeerInfo();
            if (infoOpen) LayoutInfo();
            MarkVisibleAsRead();
            if (sideOpen) RefreshSideList();
            UpdatePlaceholder();
        }

        // 好友列表变化（上线 / 下线 / 改名）：左栏展开时重建列表，收起时无需处理
        void SidePeersChanged()
        {
            try
            {
                if (!IsHandleCreated || IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate { if (sideOpen) RefreshSideList(); });
            }
            catch { }
        }

        // 对方形象展示区：圆角卡片 + 居中方形头像
        void PaintShape(Graphics g)
        {
            if (shapeBox == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, shapeBox.Width - 1, shapeBox.Height - 1);
            if (r.Width < Dpi.S(16) || r.Height < Dpi.S(16)) return;
            if (shapeFigure)
            {
                // 默认形象：透明背景的全身立绘，直接浮在资料栏上，不垫卡片底色
                bool fem = shapeFemale;
                if (shapeRotate) fem = FigureArt.RotationFemale(shapeName);
                Rectangle fdst = new Rectangle(r.X + Dpi.S(4), r.Y + Dpi.S(2),
                    Math.Max(8, r.Width - Dpi.S(8)), Math.Max(8, r.Height - Dpi.S(4)));
                FigureArt.DrawFull(g, fdst, fem, shapeOutfit);
                return;
            }
            using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(8)))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(246, 247, 250)))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(LineCol(), 1)) g.DrawPath(pen, p);
            }
            if (shapeBmp == null)
            {
                using (Font f = new Font("Microsoft YaHei", 8.5f))
                using (SolidBrush b = new SolidBrush(FQ.Hint))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(conv == "self" ? I18n.T("csNoShapeSelf") : I18n.T("csNoShapePeer"), f, b, r, sf);
                return;
            }
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float sc = Math.Min((float)(r.Width - Dpi.S(12)) / shapeBmp.Width, (float)(r.Height - Dpi.S(12)) / shapeBmp.Height);
            int dw = Math.Max(2, (int)(shapeBmp.Width * sc)), dh = Math.Max(2, (int)(shapeBmp.Height * sc));
            g.DrawImage(shapeBmp, (shapeBox.Width - dw) / 2, (shapeBox.Height - dh) / 2, dw, dh);
        }

        void ShowShapePreview()
        {
            string nm = titleLab != null ? titleLab.Text : "";
            Bitmap bmp = shapeBmp;
            bool temp = false;
            if (shapeFigure)
            {
                bool fem = shapeFemale;
                if (shapeRotate) fem = FigureArt.RotationFemale(shapeName);
                bmp = FigureArt.RenderFull(fem, shapeOutfit, Dpi.S(260));
                temp = true;
            }
            if (bmp == null) return;
            try { using (AvatarPreviewForm f = new AvatarPreviewForm(bmp, nm)) f.ShowDialog(this); }
            finally { if (temp) { try { bmp.Dispose(); } catch { } } }
        }

        Button GhostBtn(string text, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.BackColor = CardBg(); b.ForeColor = FQ.Hint;
            b.Font = new Font("Microsoft YaHei", 9f);
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(238, 240, 243);
            b.Size = new Size(Dpi.S(60), Dpi.S(28));
            b.Click += onClick;
            return b;
        }

        // 标题条头像：在线用原色，离线套一层灰度（半透明更像"灰头像"）
        void SetHeadAvatar(string name, string file, string data, string key, bool online)
        {
            if (headAvatar == null) return;
            headAvatar.SetAvatar(name, file, data, key, !online, online ? "online" : "offline");
        }

        // 灰度 + 半透明：离线头像的常见观感
        static Bitmap GrayImage(Bitmap src)
        {
            if (src == null) return null;
            Bitmap dst = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            using (ImageAttributes ia = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix(new float[][] {
                    new float[] { 0.30f, 0.30f, 0.30f, 0f, 0f },
                    new float[] { 0.59f, 0.59f, 0.59f, 0f, 0f },
                    new float[] { 0.11f, 0.11f, 0.11f, 0f, 0f },
                    new float[] { 0f, 0f, 0f, 0.55f, 0f },
                    new float[] { 0f, 0f, 0f, 0f, 1f } });
                ia.SetColorMatrix(cm);
                g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height),
                    0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            src.Dispose();
            return dst;
        }

        // 消息区改用自己画的滚动条后，滚轮事件不会再自动落到它身上
        //（WM_MOUSEWHEEL 只发给焦点窗口），这里按光标位置把滚轮路由过去
        class ChatWheelFilter : IMessageFilter
        {
            CsChatForm form;
            public ChatWheelFilter(CsChatForm f) { form = f; }
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x020A) return false;              // WM_MOUSEWHEEL
                CsChatForm f = form;
                if (f == null || f.IsDisposed || !f.Visible) return false;
                Point mp = Control.MousePosition;
                if (f.rowsScrollable && f.scroll != null)
                {
                    Rectangle r = f.scroll.RectangleToScreen(f.scroll.ClientRectangle);
                    if (r.Contains(mp))
                    {
                        int delta = (short)((long)m.WParam >> 16);
                        f.WheelRows(delta);
                        return true;
                    }
                }
                if (f.infoOpen && f.infoPanel != null && f.infoPanel.Visible && f.infoVScroll != null
                    && f.infoVScroll.Visible && f.infoVScroll.MaxValue > 0)
                {
                    Rectangle ir = f.infoPanel.RectangleToScreen(f.infoPanel.ClientRectangle);
                    if (ir.Contains(mp))
                    {
                        // 文件列表 / 群成员列表自身可滚动时优先让原生列表处理
                        if (f.fileList != null && f.fileList.Visible && f.fileList.RectangleToScreen(f.fileList.ClientRectangle).Contains(mp)) return false;
                        if (f.memberList != null && f.memberList.Visible && f.memberList.RectangleToScreen(f.memberList.ClientRectangle).Contains(mp)) return false;
                        int delta = (short)((long)m.WParam >> 16);
                        f.WheelInfo(delta);
                        return true;
                    }
                }
                return false;
            }
        }

        internal void RefreshPeerInfo()
        {
            if (isGroup)
            {
                CsGroup g;
                string name = conv; int members = 0;
                if (CsStore.Groups.TryGetValue(conv, out g)) { name = g.Name; members = g.Members.Count; }
                titleLab.Text = name;
                infoLab.Text = I18n.F("csGroupFmt", members) + "\n" + I18n.T("csGroupNo") + conv;
                avatarBox.RotateAllowed = false;   // 群头像不做男女轮播
                avatarBox.SetAvatar(name, "", "", "", false, "online");
                peerStatus = "online";
                headAvatar.RotateAllowed = false;
                SetHeadAvatar(name, "", "", "", true);
                if (levelPic2 != null) { levelPic2.Visible = false; levelLab.Visible = false; }
                avatarBox.Invalidate();
                Text = I18n.T("pageChuanshu");
                if (topTitle != null) { topTitle.Text = name; topTitle.ForeColor = FQ.Text; }  // 群名不着色
                if (subTitle != null) subTitle.Text = I18n.F("csGroupFmt", members);
                RefreshMembers();
                return;
            }
            CsPeer p = null;
            lock (CsStore.Peers) { CsStore.Peers.TryGetValue(conv, out p); }
            if (p == null && conv == "self") p = CsStore.SelfPeer();   // 自己的窗口
            string nm = p != null ? CsUi.PeerName(p) : conv;   // 备注>昵称>IP
            if (conv == "self") nm = nm + I18n.T("csMeSuffix");
            string ip = p != null ? p.IP : conv;
            bool hasNick = conv == "self" || (p != null && CsUi.HasNick(p));
            titleLab.Text = nm;
            string status = p != null ? CsUi.StatusText(p.Status) : I18n.T("stOffline");
            string sign = p != null ? p.Sign : "";
            // 有昵称：第二行显示签名，不显示 IP；无昵称才退回显示 IP
            string line2 = !string.IsNullOrEmpty(sign) ? sign : (hasNick ? "" : ip);
            infoLab.Text = status + (hasNick ? "" : " · " + ip) + (line2.Length == 0 ? "" : "\n" + line2);
            bool selfCard = (conv == "self");
            string avFile0 = p != null ? p.Avatar : "";
            string avData0 = p != null ? p.AvatarData : "";
            string avKey0 = p != null ? p.AvatarKey : "";
            // 自己的默认形象按「个人形象」设置固定（昵称带「我」后缀，不能走昵称哈希）
            if (selfCard && FigureArt.IsDefaultKey(avKey0) && string.IsNullOrEmpty(avData0))
                avKey0 = AppData.CsAvatarGender == "female" ? "female" : "male";
            avatarBox.SetAvatar(nm, avFile0, avData0, avKey0,
                !(conv == "self" || (p != null && CsUi.IsOnline(p.Status))), conv == "self" ? "online" : (p != null ? p.Status : "offline"));
            peerStatus = p != null ? p.Status : "offline";
            headAvatar.RotateAllowed = true;   // 单聊标题头像：对方未设置形象时参与男女轮播
            SetHeadAvatar(nm, avFile0, avData0, avKey0,
                conv == "self" || CsUi.IsOnline(peerStatus));
            avatarBox.Invalidate();
            // 等级展示已统一到单聊标题 titleLab（着色 + 角标）与气泡发送者，此处不再重复放徽章
            if (levelPic2 != null) { levelPic2.Visible = false; levelLab.Visible = false; }
            // 对方资料明细（对应飞秋右侧资料块）
            if (peerCap != null)
            {
                peerCap.Text = selfCard ? I18n.T("csMyInfo") : I18n.T("csPeerInfo");
                string grp = (p != null && !string.IsNullOrEmpty(p.Group)) ? CsStore.GroupLabel(p.Group) : I18n.T("csMyFriends");
                peerDetail.Rows.Clear();
                peerDetail.Rows.Add(new string[] { I18n.T("csUserInfoName"), nm });
                if (selfCard)
                {
                    try
                    {
                        RewardRecord wp = Rewards.WornNameplate();
                        if (wp != null && !string.IsNullOrEmpty(wp.Text))
                            peerDetail.Rows.Add(new string[] { AppData.Lang == "en" ? "Nameplate" : "身份铭牌", wp.Text });
                    }
                    catch { }
                }
                peerDetail.Rows.Add(new string[] { I18n.T("csUserInfoGroup"), selfCard ? I18n.T("csThisDevice") : grp });
                peerDetail.Rows.Add(new string[] { I18n.T("csUserInfoIp"), ip });
                peerDetail.Rows.Add(new string[] { selfCard ? I18n.T("csUserInfoLevel") : I18n.T("csUserInfoStatus"),
                    selfCard ? Level.Title() : status });
                peerDetail.ValColor = FQ.Text; peerDetail.KeyColor = FQ.Hint;
                peerDetail.Invalidate();
                LayoutInfo();
            }

            // 个人形象：只跟「形象」设置有关，和头像（照片/内置头像）互不影响
            if (shapeBox != null)
            {
                shapeCap.Text = selfCard ? I18n.T("csMyShape") : I18n.T("csPeerShape");
                shapeName = nm;
                string figFile = "";   // 个人形象已禁止自定义，自己始终使用内置四季穿搭
                string figData = selfCard ? "" : (p != null ? (p.FigureData ?? "") : "");
                bool hasFile = !string.IsNullOrEmpty(figFile) && File.Exists(figFile);
                bool hasData = !string.IsNullOrEmpty(figData);
                if (hasFile || hasData)
                {
                    // 自定义形象：按文件时间 / 数据长度缓存
                    shapeFigure = false;
                    shapeRotate = false;
                    string sk = hasFile ? ("f|" + figFile + "|" + File.GetLastWriteTime(figFile).Ticks)
                                        : ("d|" + conv + "|" + figData.Length);
                    if (sk != lastShapeKey)
                    {
                        lastShapeKey = sk;
                        if (shapeBmp != null) { try { shapeBmp.Dispose(); } catch { } }
                        shapeBmp = hasFile ? CsUi.Avatar(nm, figFile, "", "", Dpi.S(220))
                                           : CsUi.Avatar(nm, "", figData, "", Dpi.S(220));
                    }
                }
                else
                {
                    // 男女形象：设置过就固定，没设置过才轮播
                    shapeFigure = true;
                    shapeRotate = selfCard ? false : !(p != null && p.FigureSet);
                    shapeFemale = selfCard
                        ? (AppData.CsAvatarGender == "female")
                        : ((p != null && p.FigureSet) ? p.FigureGender == "female" : FigureArt.FemaleOf("", nm));
                    shapeOutfit = selfCard
                        ? CsUi.FigureOutfitKey()
                        : FigureArt.OutfitOf(p != null ? p.FigureOutfit : "");
                    lastShapeKey = "";
                    if (shapeBmp != null) { try { shapeBmp.Dispose(); } catch { } shapeBmp = null; }
                }
                shapeBox.Invalidate();
            }

            Text = I18n.T("pageChuanshu");
            if (topTitle != null)
            {
                topTitle.Text = nm;
                // 顶栏昵称按等级着色：自己取本机等级，对方取随 Hello 同步的等级
                int topRank = conv == "self" ? Level.Index() : (p != null ? p.Level : -1);
                topTitle.ForeColor = topRank >= 0 ? CsUi.RankColor(topRank) : FQ.Text;
                if (topRank >= 0)
                {
                    if (titleRankTip == null) titleRankTip = new ToolTip();
                    titleRankTip.SetToolTip(topTitle, I18n.F("csNickRank", topRank + 1, Level.Name(topRank)));
                }
            }
            if (subTitle != null) subTitle.Text = status + " · " + ip;
        }

        // ---------- 消息渲染 ----------
        void RefreshMembers()
        {
            if (memberList == null) return;
            memberList.Items.Clear();
            _members.Clear();
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(conv, out g)) return;
            string me = CsNet.Uid();
            string q = (memberSearch == null ? "" : memberSearch.Text.Trim().ToLowerInvariant());
            foreach (string uid in g.Members)
            {
                CsPeer p = null;
                lock (CsStore.Peers) { CsStore.Peers.TryGetValue(uid, out p); }
                string nm;
                if (uid == me) nm = CsNet.DisplayName() + I18n.T("csMeSuffix");
                else nm = p != null ? (!string.IsNullOrEmpty(p.Remark) ? CsUi.ClipNick(p.Remark) : CsUi.ClipNick(p.Name)) : uid;
                bool online = uid == me || (p != null && CsUi.IsOnline(p.Status));
                int role = uid == g.Owner ? 1 : (g.Admins != null && g.Admins.Contains(uid) ? 2 : 0);
                if (q.Length > 0 && nm.ToLowerInvariant().IndexOf(q) < 0
                    && (p == null || (p.IP ?? "").IndexOf(q) < 0) && uid.IndexOf(q) < 0) continue;   // 支持按昵称/备注/IP/uid 检索
                MemberRow r = new MemberRow(); r.Uid = uid; r.Name = nm; r.Online = online; r.Role = role;
                _members.Add(r);
                memberList.Items.Add(nm);
            }
        }

        Font _mName, _mBadge;
        void Member_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _members.Count) return;
            Graphics g = e.Graphics;
            MemberRow r = _members[e.Index];
            Rectangle b = e.Bounds;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush bg = new SolidBrush(sel ? FQ.Highlight : CardBg())) g.FillRectangle(bg, b);
            if (_mName == null) { _mName = new Font("Microsoft YaHei", 9f); _mBadge = new Font("Microsoft YaHei", 7.5f, FontStyle.Bold); }
            // 在线点
            int dr = Dpi.S(8);
            Rectangle dotR = new Rectangle(b.X + Dpi.S(4), b.Y + (b.Height - dr) / 2, dr, dr);
            using (SolidBrush db = new SolidBrush(r.Online ? Color.FromArgb(57, 178, 106) : Color.FromArgb(176, 182, 192)))
                g.FillEllipse(db, dotR);
            // 名字
            int tx = dotR.Right + Dpi.S(8);
            TextRenderer.DrawText(g, r.Name, _mName, new Point(tx, b.Y + Dpi.S(4)), FQ.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            // 角色徽标（右侧）
            if (r.Role != 0)
            {
                string tag = r.Role == 1 ? I18n.T("csRoleOwner") : I18n.T("csRoleAdmin");
                Size ts = TextRenderer.MeasureText(tag, _mBadge);
                int bw = ts.Width + Dpi.S(8), bh = Dpi.S(16);
                Rectangle br = new Rectangle(b.Right - bw - Dpi.S(6), b.Y + (b.Height - bh) / 2, bw, bh);
                Color bc = r.Role == 1 ? Color.FromArgb(169, 121, 31) : Color.FromArgb(106, 95, 71);
                Color bb = r.Role == 1 ? Color.FromArgb(246, 226, 192) : Color.FromArgb(230, 221, 200);
                using (GraphicsPath gp = BubblePanel.RoundRect(br, bh / 2))
                using (SolidBrush fb = new SolidBrush(bb)) g.FillPath(fb, gp);
                TextRenderer.DrawText(g, tag, _mBadge, br, bc,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        void AppendGroupNoticeIfAny()
        {
            if (!isGroup) return;
            CsGroup gg;
            if (CsStore.Groups.TryGetValue(conv, out gg) && !string.IsNullOrEmpty(gg.Notice))
                AppendNoticeRow(gg.Notice);
        }

        void AppendNoticeRow(string text)
        {
            RowPanel row = new RowPanel();
            row.BackColor = RowBg();
            row.Width = RowWidthNow();
            row.Height = Dpi.S(38);
            row.Tag = "notice";
            row.Cursor = Cursors.Hand;
            Label lab = new Label();
            string one = (text ?? "").Replace("\r", " ").Replace("\n", " ");
            if (one.Length > 120) one = one.Substring(0, 120) + "…";
            lab.Text = I18n.T("csGroupNoticeTitle") + "：" + one;
            lab.ForeColor = FQ.Accent;
            lab.BackColor = RowBg();
            lab.Font = new Font("Microsoft YaHei", 9f);
            lab.AutoEllipsis = true;
            lab.TextAlign = ContentAlignment.MiddleLeft;
            lab.Dock = DockStyle.Fill;
            lab.Padding = new Padding(Dpi.S(14), 0, Dpi.S(14), 0);
            row.Controls.Add(lab);
            row.Click += delegate { ShowGroupNotice(); };
            lab.Click += delegate { ShowGroupNotice(); };
            AddRow(row);
        }

        void LoadHistory()
        {
            DisposeRows();
            lastTime = DateTime.MinValue;
            AppendGroupNoticeIfAny();
            foreach (CsMessage m in CsStore.Hist(conv))
            {
                if (m.Type == "Sys") { AppendSystem(m.Text); continue; }
                AppendMsg(m);
            }
            if (baseRows.Count == 0) AppendEmptyHint();
            RegroupRows();
            builtRowW = Math.Max(1, rowsPanel.Width);
            LayoutRows();
            ScrollToEnd();
            // 窗体显示时还会再排一次版（LayoutFrames→scroll.Resize），
            // 会让滚动位置回到顶部，这里再补一次贴底
            try { BeginInvoke((MethodInvoker)delegate { LayoutRows(); ScrollToEnd(); }); } catch { }
            RefreshFileList();
        }

        // 查看聊天窗时，若本机允许，向对方上报"我已读"回执（每批消息只上报一次）
        void MarkVisibleAsRead()
        {
            if (!AppData.CsReadReceipt) return;
            if (conv == "self") return;
            List<string> ids = new List<string>();
            lock (CsStore.History)
            {
                foreach (CsMessage m in CsStore.Hist(conv))
                {
                    if (m.From != CsNet.Uid() && !string.IsNullOrEmpty(m.Id) &&
                        (m.Type == "Chat" || m.Type == "Group" || m.Type == "FileDone" || m.Type == "FileOffer") &&
                        !ackedIds.Contains(m.Id))
                        ids.Add(m.Id);
                }
            }
            if (ids.Count == 0) return;
            foreach (string id in ids) ackedIds.Add(id);
            string to = isGroup ? "" : conv;
            string gid = isGroup ? conv : "";
            CsService.SendReadAck(to, gid, ids);
        }

        void AppendEmptyHint()
        {
            RowPanel row = new RowPanel();
            row.BackColor = RowBg();
            row.Tag = "empty";
            row.Height = Dpi.S(90);
            Label l = new Label();
            l.Text = I18n.T("csNoHistory");
            l.ForeColor = FQ.Hint;
            l.Font = new Font("Microsoft YaHei", 9f);
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleCenter;
            row.Controls.Add(l);
            AddRow(row);
        }

        public void Incoming(CsMessage m)
        {
            if (m.Type == "Sys")
            {
                bool sr = m.Group == conv || m.To == conv || m.From == conv;
                if (sr) AppendSystem(m.Text);
                return;
            }
            bool relevant = m.Group == conv || m.From == conv || m.To == conv;
            if (conv == "self" && m.From == CsNet.Uid() && m.To == CsNet.Uid()) relevant = true;
            if (m.Type == "Recall")
            {
                if (relevant) { LoadHistory(); AppendSystem(m.From == CsNet.Uid() ? I18n.T("csYouRecalled") : I18n.T("csPeerRecalled")); }
                return;
            }
            if (m.Type == "ReadAck")
            {
                if (relevant) LoadHistory();   // 刷新气泡上的"已读"标记
                return;
            }
            if (relevant) { AppendMsg(m); RegroupRows(); LayoutRows(); ScrollToEnd(); }
            if (relevant && m.From != CsNet.Uid() && Visible && (Form.ActiveForm == this)) MarkVisibleAsRead();
            if (relevant && m.From != CsNet.Uid()) PulseAvatar();
            if (m.Type == "Shake") DoShake();
        }

        // 从消息文本里取出第一条磁力链接或 ed2k 电驴链接（遇到空白/引号/尖括号/中文标点为止）
        static string ExtractMagnet(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int mg = text.IndexOf("magnet:?", StringComparison.OrdinalIgnoreCase);
            int ed = text.IndexOf("ed2k://", StringComparison.OrdinalIgnoreCase);
            int i;
            if (mg < 0 && ed < 0) return "";
            if (mg < 0) i = ed;
            else if (ed < 0) i = mg;
            else i = Math.Min(mg, ed);
            int j = i;
            while (j < text.Length)
            {
                char ch = text[j];
                if (char.IsWhiteSpace(ch) || ch == '"' || ch == '<' || ch == '>' || ch == '\u3002' || ch == '\uff0c' || ch == '\uff1b' || ch == '\uff09' || ch == '\u300b' || ch == '\u3001' || ch == '\uff01' || ch == '\uff1f') break;
                j++;
            }
            return text.Substring(i, j - i);
        }

        static string BodyText(CsMessage m)
        {
            if (m.Type == "FileOffer") return I18n.F("csFileOfferFmt", m.FileName, CsUi.FormatSize(m.FileSize));
            // 图片分支必须排在通用 FileDone 之前，否则永远显示成"[文件]…"（自测#17）
            if (m.Type == "FileDone" && IsImageFile(m.FileName)) return I18n.T("csMediaImage") + ImageDisplayName(m);
            if (m.Type == "FileDone") return I18n.F("csFileSavedFmt", m.FileName, CsNet.SaveDirOf(m));
            if (m.Type == "Shake") return I18n.T("csShakeTag");
            return m.Text;
        }

        // 收到的图片已经落盘到接收目录，这里拼出完整路径供缩略图与看大图使用
        static string ReceivedImagePath(CsMessage m)
        {
            if (m.Type != "FileDone" || !IsImageFile(m.FileName)) return null;
            try
            {
                string p = Path.Combine(CsNet.SaveDirOf(m), m.FileName);
                if (File.Exists(p)) return p;
                string alt = CsNet.FindSavedPath(m.FileName);
                return File.Exists(alt) ? alt : null;
            }
            catch { return null; }
        }

        // 普通文字气泡内容（含表情混排），供 AppendMsg 与图片回退共用
        EmojiLabel MakeTextContent(string body, bool mine, int maxW)
        {
            EmojiLabel txt = new EmojiLabel();
            txt.Text = body;
            txt.Font = new Font("Microsoft YaHei", 9.5f);
            txt.ForeColor = mine ? Color.White : FQ.Text;
            txt.BackColor = Color.Transparent;
            txt.EmojiSize = Dpi.S(20);
            txt.StickerSize = Dpi.S(96);
            Size sz = EmojiLabel.Measure(body, txt.Font, maxW, txt.EmojiSize, txt.StickerSize);
            txt.Size = sz;
            return txt;
        }

        // 内存方式加载缩略图：不用 Image.FromFile，避免锁住文件导致后续无法覆盖/删除
        static Bitmap LoadThumb(string path, int maxSide)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image img = Image.FromStream(fs))
                {
                    int w = img.Width, h = img.Height;
                    if (w <= 0 || h <= 0) return null;
                    double scale = Math.Min((double)maxSide / w, (double)maxSide / h);
                    if (scale > 1) scale = 1;
                    int nw = Math.Max(1, (int)Math.Round(w * scale));
                    int nh = Math.Max(1, (int)Math.Round(h * scale));
                    Bitmap bmp = new Bitmap(nw, nh);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img, new Rectangle(0, 0, nw, nh));
                    }
                    return bmp;
                }
            }
            catch { return null; }
        }

        void AppendMsg(CsMessage m)
        {
            bool mine = m.From == CsNet.Uid();
            string who = mine ? I18n.T("csMe") : (m.Name.Length > 0 ? CsUi.ClipNick(m.Name) : CsUi.PeerNameOf(m.From));
            string body = BodyText(m);

            AddTimePill(m.Time);

            RowPanel row = new RowPanel();
            row.BackColor = RowBg();
            row.Width = RowWidthNow();
            row.Tag = m;
            AddRow(row);

            int avatar = Dpi.S(40);
            int gap = Dpi.S(10);
            int side = Dpi.S(14);
            int maxW = Math.Max(90, row.Width - side * 2 - avatar - gap * 2
                - ElementArt.MarkWidth() - ElementArt.CrestWidth());

            AvatarView av = new AvatarView();
            av.Size = new Size(avatar, avatar);
            av.ShowArrows = true;
            string switchUid = mine ? "self" : m.From;
            av.OnSwitch = delegate(bool female) { CsUi.SwitchFigure(switchUid, female); };
            if (mine)
            {
                av.SetAvatar(CsNet.DisplayName(), AppData.CsAvatar, "", AppData.CsAvatarKey, false, AppData.CsStatus);
            }
            else
            {
                CsPeer p = null;
                lock (CsStore.Peers) { CsStore.Peers.TryGetValue(m.From, out p); }
                // S3：发送者名优先显示本地备注/真名（QQ 式），无备注才用昵称
                if (p != null && !string.IsNullOrEmpty(p.Remark)) who = CsUi.ClipNick(p.Remark);
                string avFile = p != null ? p.Avatar : "";
                string avKey = p != null ? p.AvatarKey : "";
                av.SetAvatar(who, avFile, m.AvatarData, avKey, false, p != null ? p.Status : "");
            }
            row.Controls.Add(av);

            Label whoLab = new Label();
            whoLab.Font = new Font("Microsoft YaHei", 8.5f);
            whoLab.ForeColor = FQ.Hint;
            whoLab.AutoSize = true;
            // 昵称等级色 + 会员式角标：角标拼进名字一起省略，避免增加控件打乱气泡定位
            int whoRank = mine ? Level.Index() : CsUi.ParseRank(m.Level);
            string rankMark = CsUi.RankMark(whoRank);
            whoLab.Text = CsUi.FitNick(who + rankMark, whoLab.Font, Math.Max(Dpi.S(60), maxW));
            if (whoRank >= 0) whoLab.ForeColor = CsUi.RankColor(whoRank);
            whoLab.Visible = isGroup;
            if (isGroup && !mine && CsService.MentionsMe(m.Text))
            {
                whoLab.Text = CsUi.FitNick(who + rankMark + "  " + I18n.T("csMentionTag"), whoLab.Font, Math.Max(Dpi.S(60), maxW));
                whoLab.ForeColor = FQ.Accent;
            }
            row.Controls.Add(whoLab);

            BubblePanel bubble = new BubblePanel(mine);
            string imgPath = ReceivedImagePath(m);
            Control content;
            if (imgPath != null)
            {
                int maxSide = Math.Min(Dpi.S(180), Math.Max(60, maxW - Dpi.S(16)));
                Bitmap thumb = LoadThumb(imgPath, maxSide);
                if (thumb != null)
                {
                    PictureBox pic = new PictureBox();
                    pic.Image = thumb;
                    pic.SizeMode = PictureBoxSizeMode.Zoom;
                    pic.Size = new Size(thumb.Width, thumb.Height);
                    pic.Cursor = Cursors.Hand;
                    pic.BackColor = Color.Transparent;
                    string openPath = imgPath;
                    ToolTip tip = new ToolTip();
                    tip.SetToolTip(pic, I18n.T("csViewLarge") + m.FileName);
                    pic.Click += delegate { try { System.Diagnostics.Process.Start(openPath); } catch { } };
                    content = pic;
                }
                else
                {
                    content = MakeTextContent(body, mine, maxW);
                }
            }
            else
            {
                content = MakeTextContent(body, mine, maxW);
            }
            int mark = ElementArt.MarkWidth(), crest = ElementArt.CrestWidth();
            int bw = content.Width + Dpi.S(20) + mark + crest;
            int bh = content.Height + Dpi.S(16);
            bubble.Size = new Size(bw, bh);
            content.Location = new Point(Dpi.S(10) + mark + (mine ? 0 : crest), Dpi.S(8));
            bubble.Controls.Add(content);
            row.Controls.Add(bubble);

            int topPad = isGroup ? Dpi.S(22) : Dpi.S(12);
            if (mine)
            {
                av.Location = new Point(row.Width - avatar - side, Dpi.S(12));
                int bx = row.Width - side - avatar - gap - bw;   // 气泡放在头像左侧，避免压住头像
                bubble.Location = new Point(bx, topPad);
                // 群聊里自己的「我」昵称放在气泡上方并与气泡右缘对齐，避免压到头像右上角被遮挡
                whoLab.Location = new Point(Math.Max(Dpi.S(4), bx + bw - whoLab.Width), Dpi.S(2));
            }
            else
            {
                av.Location = new Point(side, Dpi.S(12));
                int bx = side + avatar + gap;
                bubble.Location = new Point(bx, topPad);
                whoLab.Location = new Point(bx, Dpi.S(2));
            }
            row.Height = topPad + bh + Dpi.S(10);

            // 已读标记：只要对方（或群成员）回过执就显示，不再受「我自己是否愿意回执」影响；
            // 这样单聊和群聊对所有好友都一致可见
            if (mine && m.Read)
            {
                Label readLab = new Label();
                readLab.Text = I18n.T("csRead");
                readLab.ForeColor = FQ.Hint;
                readLab.Font = new Font("Microsoft YaHei", 7.5f);
                readLab.AutoSize = true;
                readLab.BackColor = Color.Transparent;
                readLab.Location = new Point(bubble.Location.X + Dpi.S(2), topPad + bh + Dpi.S(1));
                row.Controls.Add(readLab);
                row.Height += Dpi.S(13);
            }

            AttachMenu(row, m);
            AttachMenu(bubble, m);
            AttachMenu(content, m);
            AttachMenu(av, m);
        }

        // 间隔超过 1 分钟才插入居中时间药丸；跨天补日期
        void AddTimePill(DateTime t)
        {
            if (lastTime != DateTime.MinValue && (t - lastTime).TotalMinutes <= 1) return;
            bool newDay = lastTime == DateTime.MinValue || lastTime.Date != t.Date;
            lastTime = t;
            RowPanel row = new RowPanel();
            row.BackColor = RowBg();
            row.Width = RowWidthNow();
            row.Height = Dpi.S(26);
            row.Tag = "time";
            PillLabel pill = new PillLabel();
            ChatSkin psk = ChatSkin.Current;
            pill.Text = newDay ? (AppData.Lang == "en" ? t.ToString("MMM d HH:mm", System.Globalization.CultureInfo.InvariantCulture) : t.ToString("M月d日 HH:mm")) : t.ToString("HH:mm");
            if (ElementArt.Is(psk.Key))
            {
                pill.ForeColor = ElementArt.Mix(psk.Accent, Color.Black, 0.28f);
                pill.BackColor = ElementArt.Mix(psk.Accent, Color.White, 0.86f);
            }
            else
            {
                pill.ForeColor = FQ.Hint;
                pill.BackColor = Color.FromArgb(226, 228, 232);
            }
            pill.Font = new Font("Microsoft YaHei", 8.5f);
            Size sz = TextRenderer.MeasureText(pill.Text, pill.Font);
            pill.Size = new Size(sz.Width + Dpi.S(18), Dpi.S(22));
            pill.Location = new Point((row.Width - pill.Width) / 2, Dpi.S(2));
            row.Controls.Add(pill);
            AddRow(row);
        }

        void AttachMenu(Control c, CsMessage m)
        {
            c.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right) return;
                ContextMenuStrip cm = new ContextMenuStrip();
                Ui.StyleMenu(cm);
                CsMessage mm = m;
                string body = BodyText(mm);
                ToolStripMenuItem copy = new ToolStripMenuItem(I18n.T("csCopy"));
                copy.Click += delegate { try { Clipboard.SetText(body); } catch { } };
                cm.Items.Add(copy);

                // 消息里带磁力链接：右键直接投给格格极磁下载
                if ((mm.Type == "Chat" || mm.Type == "Group") && AppData.DmEnabled)
                {
                    string magnet = ExtractMagnet(mm.Text);
                    if (magnet.Length > 0)
                    {
                        ToolStripMenuItem toDm = new ToolStripMenuItem(I18n.T("csSendToDm"));
                        toDm.Click += delegate
                        {
                            DmTask dt = DmEngine.EnqueueExternal(magnet, "", I18n.T("csFromChuanshu"));
                            if (dt != null) AppendSystem(I18n.F("dmQueuedFmt", dt.FileName));
                            else AppendSystem(I18n.T("dmAddFail"));
                        };
                        cm.Items.Add(toDm);
                    }
                }

                // 撤回：仅自己发出、2 分钟内、可撤回类型（文字/图片/文件）
                bool mine = mm.From == CsNet.Uid();
                bool fresh = (DateTime.Now - mm.Time).TotalMinutes <= 2 && mm.Time <= DateTime.Now.AddSeconds(5);
                bool recallable = mm.Type == "Chat" || mm.Type == "Group" || mm.Type == "FileOffer" || mm.Type == "FileDone";
                if (mine && fresh && recallable)
                {
                    ToolStripMenuItem recall = new ToolStripMenuItem(I18n.T("csRecall"));
                    recall.Click += delegate { DoRecall(mm, false); };
                    cm.Items.Add(recall);
                    if (mm.Type == "Chat" || mm.Type == "Group")
                    {
                        ToolStripMenuItem reedit = new ToolStripMenuItem(I18n.T("csRecallEdit"));
                        reedit.Click += delegate { DoRecall(mm, true); };
                        cm.Items.Add(reedit);
                    }
                }

                ToolStripMenuItem del = new ToolStripMenuItem(I18n.T("csDeleteLocal"));
                del.Click += delegate
                {
                    CsStore.RemoveMessage(conv, mm.Id);
                    LoadHistory();
                };
                cm.Items.Add(del);
                cm.Show(Cursor.Position);
            };
        }

        // 撤回消息：本机删除 + 通知对端删除；reedit=true 时把原文回填输入框
        void DoRecall(CsMessage orig, bool reedit)
        {
            string toUid = isGroup ? "" : (conv == "self" ? "" : conv);
            string gid = isGroup ? conv : "";
            // 和自己聊天无需发网络通知（本机即全部），避免 TCP 回环重复提示
            if (!(conv == "self")) CsService.SendRecall(toUid, gid, orig.Id, orig.FileName, orig.Time);
            CsStore.RemoveMessage(conv, orig.Id);
            // 文件类消息 Id 可能为空，本机按文件名+时间再清一次
            if (string.IsNullOrEmpty(orig.Id) && !string.IsNullOrEmpty(orig.FileName))
            {
                CsMessage fake = new CsMessage();
                fake.From = CsNet.Uid(); fake.FileName = orig.FileName; fake.Time = orig.Time;
                CsStore.RemoveByRecall(conv, fake);
            }
            LoadHistory();
            AppendSystem(I18n.T("csYouRecalled"));
            if (reedit)
            {
                input.Text = orig.Text ?? "";
                input.Focus();
                UpdatePlaceholder();
            }
        }

        bool layingOut;
        int buildRowW;            // 重建消息行时统一的排版宽度（0 = 用 rowsPanel.Width）
        int builtRowW = -1;       // 当前消息行内容实际按哪个宽度排版，变化时触发重建

        int RowWidthNow() { return buildRowW > 0 ? buildRowW : Math.Max(1, rowsPanel.Width); }

        // 释放当前全部消息行（含折叠组里未展示的原始行），重建或重新加载前调用
        void DisposeRows()
        {
            List<Control> old = new List<Control>();
            foreach (Control c in rowsPanel.Controls) old.Add(c);
            rowsPanel.Controls.Clear();
            foreach (Control c in old) { try { c.Dispose(); } catch { } }
            for (int i = 0; i < baseRows.Count; i++)
            {
                Control c = baseRows[i];
                if (c != null && !c.IsDisposed) { try { c.Dispose(); } catch { } }
            }
            baseRows.Clear();
        }

        // 窗口 / 资料栏宽度变化后，按新可用宽度重建文本气泡与行，长链接不再压到滚动条
        void RebuildRowsAtWidth(int w)
        {
            if (rowsPanel == null || w < Dpi.S(80)) return;
            DisposeRows();
            lastTime = DateTime.MinValue;
            buildRowW = w;
            try
            {
                AppendGroupNoticeIfAny();
                foreach (CsMessage m in CsStore.Hist(conv))
                {
                    if (m.Type == "Sys") { AppendSystem(m.Text); continue; }
                    AppendMsg(m);
                }
                if (baseRows.Count == 0) AppendEmptyHint();
                RegroupRows();
                builtRowW = w;
            }
            finally { buildRowW = 0; }
        }

        void LayoutRows()
        {
            if (rowsPanel == null || scroll == null || layingOut) return;
            layingOut = true;
            try
            {
                // 最多迭代 3 次：重建后行高变化可能让滚动条出现 / 消失，需要再收敛一次
                for (int pass = 0; pass < 3; pass++)
                {
                    int total = 0;
                    foreach (Control c in rowsPanel.Controls) total += c.Height;
                    int viewH = Math.Max(Dpi.S(10), scroll.ClientSize.Height);
                    int viewW = Math.Max(Dpi.S(10), scroll.ClientSize.Width);
                    bool needV = total > viewH;
                    int vsw = needV ? SystemInformation.VerticalScrollBarWidth : 0;
                    int rowW = Math.Max(1, viewW - vsw);

                    // 可用宽度变了：按新宽度重建气泡内容，否则气泡还是按旧宽度排的，右边会溢出
                    if (pass < 2 && baseRows.Count > 0 && builtRowW > 0 && rowW != builtRowW && rowW > Dpi.S(80))
                    {
                        RebuildRowsAtWidth(rowW);
                        continue;
                    }

                    rowsScrollable = needV;
                    rowsPanel.Width = rowW;
                    int contentH = Math.Max(total, viewH);
                    rowsPanel.Height = contentH;
                    // 消息少时贴底显示（QQ 观感），多时从顶部排列
                    int y = contentH - total;
                    foreach (Control c in rowsPanel.Controls)
                    {
                        c.Top = y;
                        c.Left = 0;
                        c.Width = rowW;
                        y += c.Height;
                    }

                    if (vScroll != null)
                    {
                        vScroll.Visible = needV;
                        if (needV)
                        {
                            int keep = vScroll.Value;                 // 改 Range 前先记住位置，否则会被重置到 0
                            vScroll.SetBounds(viewW - vsw, 0, vsw, viewH);
                            int lc = Math.Max(1, viewH);
                            int mx = Math.Max(lc, total - 1);
                            if (vScroll.LargeChange != lc) vScroll.LargeChange = lc;
                            if (vScroll.Maximum != mx) vScroll.Maximum = mx;
                            int maxVal = Math.Max(0, mx - lc + 1);
                            vScroll.Value = Math.Max(0, Math.Min(maxVal, keep));
                        }
                    }
                    rowsPanel.Top = (vScroll != null && needV) ? -vScroll.Value : 0;
                    break;
                }
            }
            finally { layingOut = false; }
        }

        // 滚轮：一格约 3 行，滚动条不存在时忽略
        void WheelRows(int delta)
        {
            if (vScroll == null || !rowsScrollable) return;
            int maxVal = Math.Max(0, vScroll.Maximum - vScroll.LargeChange + 1);
            int nv = vScroll.Value + (delta > 0 ? -Dpi.S(60) : Dpi.S(60));
            nv = Math.Max(0, Math.Min(maxVal, nv));
            vScroll.Value = nv;
            rowsPanel.Top = -vScroll.Value;
        }

        void ScrollToEnd()
        {
            if (vScroll == null || rowsPanel == null) return;
            LayoutRows();                       // 先保证 Maximum 是新的内容高度
            if (!rowsScrollable) return;
            int maxVal = Math.Max(0, vScroll.Maximum - vScroll.LargeChange + 1);
            vScroll.Value = maxVal;
            rowsPanel.Top = -vScroll.Value;
        }

        // ---------- 发送 ----------
        string TargetUid() { return conv == "self" ? CsNet.Uid() : conv; }

        void DoSend()
        {
            string text = input.Text.Trim();
            List<PendingImg> imgs = new List<PendingImg>(pendingImgs);
            if (text.Length == 0 && imgs.Count == 0) return;

            // 多张图片：每次发送都征询发送方，是否像微信那样合并成一条折叠消息
            bool fold = false;
            string gid = "";
            if (imgs.Count >= 2)
            {
                DialogResult r = MsgBox.Show(this,
                    I18n.F("csMultiImgConfirm", imgs.Count)
                    + I18n.T("csFoldYes")
                    + I18n.T("csFoldNo"),
                    I18n.T("csMultiImgTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                fold = (r == DialogResult.Yes);
                if (fold) gid = DateTime.Now.ToString("HHmmss") + new Random().Next(100, 999).ToString();
            }

            bool ok = true;
            if (text.Length > 0)
            {
                if (isGroup) ok = CsService.SendGroup(conv, text) > 0;
                else ok = CsService.SendChat(TargetUid(), text);
                input.Text = "";
            }

            bool offlineQueued = false;
            if (imgs.Count > 0)
            {
                if (!isGroup && conv != "self" && !TargetReachable()) offlineQueued = true;
                string dir = CsNet.SaveDir();
                try { Directory.CreateDirectory(dir); } catch { }
                for (int i = 0; i < imgs.Count; i++)
                {
                    string nm = imgs[i].Name ?? Path.GetFileName(imgs[i].Path);
                    foreach (char c in Path.GetInvalidFileNameChars()) nm = nm.Replace(c, '_');
                    string rel = fold ? "ig" + gid + "_" + i.ToString("00") + "_" + nm : nm;
                    // 本机留一份副本，自己的聊天窗才能显示缩略图 / 看大图；也作为离线补发的文件源
                    string copy = Path.Combine(dir, rel);
                    string sendPath = imgs[i].Path;
                    try
                    {
                        if (!File.Exists(copy)) File.Copy(imgs[i].Path, copy, true);
                        if (File.Exists(copy)) sendPath = copy;
                    }
                    catch { }
                    if (conv != "self" && !isGroup) CsService.SendFile(TargetUid(), sendPath, rel);
                    else if (isGroup)
                    {
                        CsGroup g;
                        if (CsStore.Groups.TryGetValue(conv, out g))
                            foreach (string mem in g.Members)
                                if (mem != CsNet.Uid()) CsService.SendFile(mem, sendPath, rel);
                    }
                    CsMessage m = new CsMessage();
                    m.Type = "FileDone"; m.From = CsNet.Uid(); m.To = conv;
                    m.FileName = rel; m.Id = Guid.NewGuid().ToString("N"); m.Time = DateTime.Now;
                    CsStore.Add(m);
                }
                pendingImgs.Clear();
                RefreshPending();
                UpdatePlaceholder();
            }
            LoadHistory();
            if (offlineQueued) AppendSystem(I18n.T("csOfflineFileQueued"));
            if (!ok)
            {
                bool queued = isGroup ? (CsService.OfflineCount(null) > 0) : (CsService.OfflineCount(TargetUid()) > 0);
                if (queued) AppendSystem(I18n.T("csOfflineQueued"));
                else AppendSystem(isGroup ? I18n.T("csNoMembers") : I18n.T("csPeerOfflineMsg"));
            }
        }

        // 文件类操作前的可达性检查：离线就别假装发成功
        bool TargetReachable()
        {
            if (isGroup) return true;
            string uid = TargetUid();
            if (uid == CsNet.Uid()) return true;
            CsPeer p = null;
            lock (CsStore.Peers) { CsStore.Peers.TryGetValue(uid, out p); }
            return p != null && CsUi.IsOnline(p.Status);
        }

        // 「图片」按钮：可一次选多张，先放进输入框托盘，点发送时再征询是否折叠
        void PickImages()
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Multiselect = true;
            d.Filter = I18n.T("csImgFilter");
            if (d.ShowDialog(this) != DialogResult.OK) return;
            foreach (string f in d.FileNames)
                if (File.Exists(f) && IsImageFile(f)) AddPendingImage(f, Path.GetFileName(f));
        }

        void SendAnyFile()
        {
            OpenFileDialog d = new OpenFileDialog();
            if (d.ShowDialog(this) != DialogResult.OK) return;
            bool reachable = TargetReachable();
            CsService.SendFile(TargetUid(), d.FileName);
            AppendSystem(I18n.F(reachable ? "csFileSentFmt" : "csOfflineFileQueuedFmt", Path.GetFileName(d.FileName)));
        }

        void SendFolder()
        {
            FolderBrowserDialog d = new FolderBrowserDialog();
            d.Description = I18n.T("csPickFolderDesc");
            if (d.ShowDialog(this) != DialogResult.OK) return;
            bool reachable = TargetReachable();
            CsService.SendFile(TargetUid(), d.SelectedPath);
            AppendSystem(I18n.F(reachable ? "csFolderSentFmt" : "csOfflineFileQueuedFmt", Path.GetFileName(d.SelectedPath.TrimEnd('\\', '/'))));
        }

        void ExportHistory(string conv)
        {
            try
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Title = I18n.T("csExportHistory");
                    d.Filter = "Text (*.txt)|*.txt";
                    string who = GroupNameSafe(conv);
                    d.FileName = "格格传书_" + who + "_" + DateTime.Now.ToString("yyyyMMdd") + ".txt";
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    List<CsMessage> list = new List<CsMessage>(CsStore.Hist(conv));
                    StringBuilder sb = new StringBuilder();
                    foreach (CsMessage m in list)
                    {
                        string time = m.Time.ToString("yyyy-MM-dd HH:mm:ss");
                        if (m.Type == "FileOffer" || m.Type == "FileDone")
                            sb.AppendLine("[" + time + "] " + (m.From == CsNet.Uid() ? I18n.T("csMe") : (string.IsNullOrEmpty(m.Name) ? m.From : m.Name)) + ": [文件] " + m.FileName);
                        else if (m.Type == "Shake") sb.AppendLine("[" + time + "] " + I18n.T("csShakeTag"));
                        else if (m.Type == "Chat" || m.Type == "Group") sb.AppendLine("[" + time + "] " + (m.From == CsNet.Uid() ? I18n.T("csMe") : (string.IsNullOrEmpty(m.Name) ? m.From : m.Name)) + ": " + (m.Text ?? ""));
                    }
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
                    MsgBox.Show(this, I18n.T("csExportOk"), I18n.T("csExportHistory"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex) { MsgBox.Show(this, I18n.T("csExportFail") + ex.Message, I18n.T("csExportHistory"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        string GroupNameSafe(string conv)
        {
            string n = conv == "self" ? "我的设备" : conv;
            if (n.StartsWith("g_")) n = "群_" + n.Substring(2);
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n;
        }

        void OpenSaveDir()
        {
            try { System.Diagnostics.Process.Start(CsNet.SaveDir()); } catch { }
        }

        string PeerName()
        {
            if (topTitle != null && !string.IsNullOrEmpty(topTitle.Text))
                return topTitle.Text.Replace(I18n.T("csMeSuffix"), "");
            if (titleLab != null) return titleLab.Text.Replace(I18n.T("csMeSuffix"), "");
            return conv;
        }

        // 顶部“远程控制”下拉（QQ：远程控制对方电脑 / 邀请对方远程协助）
        void ShowRemoteMenu(Control anchor)
        {
            ContextMenuStrip cm = new ContextMenuStrip();
            Ui.StyleMenu(cm);
            bool priv = !isGroup && conv != "self";
            ToolStripMenuItem a = new ToolStripMenuItem(I18n.T("csRemotePc"));
            a.Enabled = priv && !CsRemote.Busy;
            a.Click += delegate { CsRemote.RequestControl(conv, PeerName()); };
            ToolStripMenuItem b = new ToolStripMenuItem(I18n.T("csRemoteAssist"));
            b.Enabled = priv && !CsRemote.Busy;
            b.Click += delegate { CsRemote.InviteAssist(conv, PeerName()); };
            cm.Items.Add(a);
            cm.Items.Add(b);
            if (!priv)
            {
                ToolStripMenuItem tip = new ToolStripMenuItem(isGroup ? I18n.T("csRemoteGroupNo") : I18n.T("csRemoteSelfNo"));
                tip.Enabled = false;
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add(tip);
            }
            cm.Show(anchor, new Point(0, anchor.Height + Dpi.S(4)));
        }

        // 顶部“更多”
        void ShowMoreMenu(Control anchor)
        {
            ContextMenuStrip cm = new ContextMenuStrip();
            Ui.StyleMenu(cm);
            if (isGroup)
            {
                ToolStripMenuItem notice = new ToolStripMenuItem(I18n.T("csGroupNoticeMenu"));
                notice.Click += delegate { ShowGroupNotice(); };
                cm.Items.Add(notice);
                ToolStripMenuItem gfiles = new ToolStripMenuItem(I18n.T("csGroupFilesMenu"));
                gfiles.Click += delegate { ShowGroupFiles(); };
                cm.Items.Add(gfiles);
                ToolStripMenuItem galbum = new ToolStripMenuItem(I18n.T("csGroupAlbum"));
                galbum.Click += delegate { ShowGroupAlbum(); };
                cm.Items.Add(galbum);
                if (CsService.IsGroupOwner(conv))
                {
                    ToolStripMenuItem rn = new ToolStripMenuItem(I18n.T("csGroupRename"));
                    rn.Click += delegate
                    {
                        CsGroup gg;
                        if (!CsStore.Groups.TryGetValue(conv, out gg)) return;
                        string nm = Prompt(I18n.T("csGroupRename"), gg.Name);
                        if (nm == null || nm.Trim().Length == 0) return;
                        CsService.RenameGroup(conv, nm.Trim());
                        LoadHistory();
                    };
                    cm.Items.Add(rn);
                    // S5：成员管理（设/取消管理员、移出）
                    ToolStripMenuItem mm = new ToolStripMenuItem(I18n.T("csMemberMgr"));
                    CsGroup mg;
                    if (CsStore.Groups.TryGetValue(conv, out mg))
                    {
                        foreach (string uid in new List<string>(mg.Members))
                        {
                            if (uid == CsNet.Uid() || uid == mg.Owner) continue;
                            CsPeer pp = null;
                            lock (CsStore.Peers) CsStore.Peers.TryGetValue(uid, out pp);
                            string nm = pp != null ? (!string.IsNullOrEmpty(pp.Remark) ? pp.Remark : pp.Name) : uid;
                            bool isAdmin = mg.Admins != null && mg.Admins.Contains(uid);
                            ToolStripMenuItem mi = new ToolStripMenuItem(nm);
                            ToolStripMenuItem sa = new ToolStripMenuItem(isAdmin ? I18n.T("csUnsetAdmin") : I18n.T("csSetAdmin"));
                            string u = uid; bool ia = isAdmin;
                            sa.Click += delegate { CsService.SetAdmin(conv, u, !ia); };
                            ToolStripMenuItem ki = new ToolStripMenuItem(I18n.T("csKick"));
                            ki.Click += delegate
                            {
                                if (MsgBox.Show(this, I18n.F("csKickConfirm", nm), I18n.T("csKick"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                                CsService.KickMember(conv, u);
                            };
                            mi.DropDownItems.Add(sa); mi.DropDownItems.Add(ki);
                            mm.DropDownItems.Add(mi);
                        }
                    }
                    if (mm.DropDownItems.Count > 0) cm.Items.Add(mm);
                    // S5：打开独立群管理面板
                    ToolStripMenuItem gm = new ToolStripMenuItem(I18n.T("csGroupMgr"));
                    gm.Click += delegate { using (CsGroupMgrForm f = new CsGroupMgrForm(conv)) f.ShowDialog(this); };
                    cm.Items.Add(gm);
                }
                cm.Items.Add(new ToolStripSeparator());
            }
            if (!isGroup && conv != "self")
            {
                bool blocked = CsStore.IsBlocked(conv);
                ToolStripMenuItem block = new ToolStripMenuItem(blocked ? I18n.T("csUnblock") : I18n.T("csBlockPerson"));
                block.Click += delegate
                {
                    if (CsStore.IsBlocked(conv)) CsStore.Blocked.Remove(conv);
                    else CsStore.Blocked.Add(conv);
                    CsStore.SaveBlocked();
                    CsStore.RaiseChanged();
                };
                cm.Items.Add(block);
            }
            ToolStripMenuItem files = new ToolStripMenuItem(I18n.T("csFileList"));
            files.Click += delegate { OpenSaveDir(); };
            cm.Items.Add(files);
            ToolStripMenuItem clear = new ToolStripMenuItem(I18n.T("csClearHistory"));
            clear.Click += delegate
            {
                if (MsgBox.Show(this, I18n.T("csClearHistoryConfirm"), I18n.T("csClearHistory"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                CsStore.ClearConv(conv);
                LoadHistory();
                RefreshFileList();
            };
            cm.Items.Add(clear);
            ToolStripMenuItem export = new ToolStripMenuItem(I18n.T("csExportHistory"));
            export.Click += delegate { ExportHistory(conv); };
            cm.Items.Add(export);
            if (!isGroup && conv != "self")
            {
                cm.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem del = new ToolStripMenuItem(I18n.T("csDelFriend"));
                del.Click += delegate
                {
                    if (MsgBox.Show(this, I18n.F("csDelFriendConfirm", PeerName()), I18n.T("csDelFriend"),
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    lock (CsStore.Peers) CsStore.Peers.Remove(conv);
                    CsStore.SavePeers();
                    CsStore.RaiseChanged();
                    Close();
                };
                cm.Items.Add(del);
            }
            cm.Show(anchor, new Point(0, anchor.Height + Dpi.S(4)));
        }

        void ShowGroupFiles()
        {
            using (CsGroupFilesForm dlg = new CsGroupFilesForm(conv))
                dlg.ShowDialog(this);
            LoadHistory();
        }

        void ShowGroupAlbum()
        {
            using (CsGroupAlbumForm dlg = new CsGroupAlbumForm(conv))
                dlg.ShowDialog(this);
        }

        void ShowGroupNotice()
        {
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(conv, out g)) return;
            if (!CsService.IsGroupOwner(conv))
            {
                MsgBox.Show(this, string.IsNullOrEmpty(g.Notice) ? I18n.T("csGroupNoticeEmpty") : g.Notice,
                    I18n.T("csGroupNoticeTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string result = PromptMulti(I18n.T("csGroupNoticeEdit"), g.Notice);
            if (result == null) return;
            CsService.SetGroupNotice(conv, result);
            LoadHistory();
        }

        string PromptMulti(string label, string def)
        {
            using (Form dlg = new Form())
            {
                dlg.Shown += delegate { CsUi.HideTitleIcon(dlg); };
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MaximizeBox = false; dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(Dpi.S(400), Dpi.S(230));
                dlg.BackColor = CardBg(); dlg.ForeColor = FQ.Text;
                dlg.Font = new Font("Microsoft YaHei", 9f);
                Label l = new Label();
                l.Text = label; l.Left = Dpi.S(16); l.Top = Dpi.S(12); l.Width = Dpi.S(368); l.ForeColor = FQ.Text;
                TextBox t = new TextBox();
                t.Multiline = true; t.ScrollBars = ScrollBars.None;
                t.Left = Dpi.S(16); t.Top = Dpi.S(38); t.Width = Dpi.S(368); t.Height = Dpi.S(130);
                t.MaxLength = 500;
                t.Text = def ?? "";
                t.BackColor = Color.White;
                t.ForeColor = FQ.Text; t.BorderStyle = BorderStyle.FixedSingle;
                Button cancel = Ui.ModernButton(I18n.T("dmCancel"), false);
                cancel.SetBounds(Dpi.S(16), Dpi.S(184), Dpi.S(176), Dpi.S(32));
                Button ok = Ui.ModernButton(I18n.T("ok"), true);
                ok.SetBounds(Dpi.S(208), Dpi.S(184), Dpi.S(176), Dpi.S(32));
                string result = null;
                ok.Click += delegate { result = t.Text; dlg.Close(); };
                cancel.Click += delegate { dlg.Close(); };
                dlg.Controls.AddRange(new Control[] { l, t, cancel, ok });
                ThinTextScroll.Attach(t);
                dlg.AcceptButton = ok; dlg.CancelButton = cancel;
                dlg.ShowDialog(this);
                return result;
            }
        }

        void ShowMentionMenu()
        {
            if (!isGroup || input == null) return;
            CsGroup g;
            if (!CsStore.Groups.TryGetValue(conv, out g)) return;
            ContextMenuStrip cm = new ContextMenuStrip();
            Ui.StyleMenu(cm);
            ToolStripMenuItem all = new ToolStripMenuItem(I18n.T("csMentionAll"));
            all.Click += delegate { InsertMention(I18n.T("csMentionAllName")); };
            cm.Items.Add(all);
            foreach (string uid in g.Members)
            {
                if (uid == CsNet.Uid()) continue;
                CsPeer p = null;
                lock (CsStore.Peers) { CsStore.Peers.TryGetValue(uid, out p); }
                string nm = p != null && !string.IsNullOrEmpty(p.Name) ? p.Name : uid;
                string mem = nm;
                ToolStripMenuItem it = new ToolStripMenuItem(nm);
                it.Click += delegate { InsertMention(mem); };
                cm.Items.Add(it);
            }
            Point pt = input.GetPositionFromCharIndex(input.SelectionStart);
            pt = input.PointToScreen(pt);
            cm.Show(pt);
        }

        void InsertMention(string name)
        {
            if (input == null || string.IsNullOrEmpty(name)) return;
            string add = name + " ";
            int pos = Math.Max(0, Math.Min(input.TextLength, input.SelectionStart));
            input.Text = input.Text.Insert(pos, add);
            input.SelectionStart = pos + add.Length;
            input.Focus();
        }

        // 顶部“+”：QQ 式选择联系人后发起群聊
        void StartGroupChat()
        {
            string preselect = (!isGroup && conv != "self") ? conv : null;
            using (CsGroupPicker dlg = new CsGroupPicker(preselect, false))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Selected.Count == 0) return;
                string name = Prompt(I18n.T("csGroupNamePrompt"), I18n.T("csGroupDefault"));
                if (name == null) return;
                name = name.Trim();
                if (name.Length == 0) name = I18n.T("csGroupDefault");
                CsGroup g = CsService.CreateGroup(name, dlg.Selected);
                ChuanShu.OpenChat(g.Id);
            }
        }

        string Prompt(string label, string def)
        {
            using (Form dlg = new Form())
            {
                dlg.Shown += delegate { CsUi.HideTitleIcon(dlg); };
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MaximizeBox = false; dlg.MinimizeBox = false; dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(Dpi.S(320), Dpi.S(132));
                dlg.BackColor = CardBg(); dlg.ForeColor = FQ.Text;
                dlg.Font = new Font("Microsoft YaHei", 9f);

                Label l = new Label();
                l.Text = label; l.Left = Dpi.S(16); l.Top = Dpi.S(14); l.Width = Dpi.S(288); l.ForeColor = FQ.Text;
                TextBox t = new TextBox();
                t.Left = Dpi.S(16); t.Top = Dpi.S(42); t.Width = Dpi.S(288);
                t.Text = def;
                t.BackColor = Color.White;
                t.ForeColor = FQ.Text; t.BorderStyle = BorderStyle.FixedSingle;

                Button cancel = Ui.ModernButton(I18n.T("dmCancel"), false);
                cancel.SetBounds(Dpi.S(16), Dpi.S(88), Dpi.S(136), Dpi.S(32));
                Button ok = Ui.ModernButton(I18n.T("ok"), true);
                ok.SetBounds(Dpi.S(168), Dpi.S(88), Dpi.S(136), Dpi.S(32));

                string result = null;
                ok.Click += delegate { result = t.Text; dlg.Close(); };
                cancel.Click += delegate { dlg.Close(); };
                t.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { result = t.Text; dlg.Close(); } };
                dlg.Controls.AddRange(new Control[] { l, t, cancel, ok });
                dlg.AcceptButton = ok; dlg.CancelButton = cancel;
                dlg.ShowDialog(this);
                return result;
            }
        }

        void RefreshFileList()
        {
            fileList.Items.Clear();
            try
            {
                // 只列本会话提到过的文件，避免把全目录文件都堆进来
                System.Collections.Generic.Dictionary<string, bool> names =
                    new System.Collections.Generic.Dictionary<string, bool>();
                foreach (CsMessage m in CsStore.Hist(conv))
                {
                    if ((m.Type == "FileOffer" || m.Type == "FileStart" || m.Type == "FileDone")
                        && !string.IsNullOrEmpty(m.FileName))
                        names[m.FileName] = true;
                }
                foreach (string f in names.Keys)
                    if (File.Exists(CsNet.FindSavedPath(f))) fileList.Items.Add(f);
            }
            catch { }
        }

        public void SystemNote(string s)
        {
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke((MethodInvoker)delegate { AppendSystem(s); });
                else AppendSystem(s);
            }
            catch { }
        }

        void AppendSystem(string s)
        {
            RowPanel row = new RowPanel();
            row.BackColor = RowBg(); row.Width = RowWidthNow(); row.Height = Dpi.S(24);
            Label lab = new Label();
            lab.Text = s; lab.ForeColor = FQ.Hint; lab.AutoSize = true;
            lab.Font = new Font("Microsoft YaHei", 8.5f);
            row.Controls.Add(lab);
            AddRow(row);
            lab.Location = new Point((row.Width - lab.Width) / 2, Dpi.S(4));
            RegroupRows(); LayoutRows(); ScrollToEnd();
        }

        // QQ 式表情面板：下拉弹层承载网格，点选插入输入框（与托盘菜单同机制，点外部自动收起）
        void PickEmoji(Control anchor)
        {
            Panel host = new Panel();
            host.BackColor = CardBg();

            Label title = new Label();
            title.AutoSize = false;
            title.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
            title.ForeColor = FQ.Text;
            title.BackColor = CardBg();
            title.TextAlign = ContentAlignment.MiddleLeft;
            host.Controls.Add(title);

            Label sw = new Label();
            sw.AutoSize = false;
            sw.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            sw.ForeColor = FQ.Accent;
            sw.BackColor = CardBg();
            sw.TextAlign = ContentAlignment.MiddleCenter;
            sw.Text = ">";
            sw.Cursor = Cursors.Hand;
            host.Controls.Add(sw);

            Label prev = new Label();
            prev.AutoSize = false;
            prev.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            prev.ForeColor = FQ.Accent;
            prev.BackColor = CardBg();
            prev.TextAlign = ContentAlignment.MiddleCenter;
            prev.Text = "<";
            prev.Cursor = Cursors.Hand;
            host.Controls.Add(prev);

            Panel grid = new Panel();
            grid.BackColor = CardBg();
            host.Controls.Add(grid);

            ToolStripDropDown dd = null;
            ToolStripControlHost tsh = null;
            Action fill = null;
            fill = delegate
            {
                CsEmojiPack pack = CsEmoji.Current;
                // 十二生肖是 240×240 插画贴纸，格子放大到 60px（8 列 × 6 行），小黄脸等矢量表情保持 38px / 10 列
                bool stickerPack = pack.Key == "zodiac";
                int cell = stickerPack ? Dpi.S(60) : Dpi.S(38);
                int cols = stickerPack ? 8 : 10;
                int rows = (pack.Items.Length + cols - 1) / cols;
                int w = cols * cell + Dpi.S(16);
                host.Size = new Size(w, rows * cell + Dpi.S(48));
                int pi = CsEmoji.IndexOfKey(pack.Key) + 1;
                title.Text = I18n.T("csEmojiTitle") + " · " + CsEmoji.Label(pack) + " (" + pi + "/" + CsEmoji.Packs.Length + ")";
                title.SetBounds(Dpi.S(12), Dpi.S(4), w - Dpi.S(76), Dpi.S(24));
                prev.SetBounds(w - Dpi.S(60), Dpi.S(4), Dpi.S(24), Dpi.S(24));
                sw.SetBounds(w - Dpi.S(32), Dpi.S(4), Dpi.S(24), Dpi.S(24));
                grid.SetBounds(0, Dpi.S(30), w, rows * cell + Dpi.S(14));
                grid.Controls.Clear();
                int x = Dpi.S(8), y = Dpi.S(6);
                for (int i = 0; i < pack.Items.Length; i++)
                {
                    string tok = pack.Items[i];
                    EmojiTile b = new EmojiTile(tok);
                    b.SetBounds(x, y, cell, cell);
                    b.Click += delegate { input.AppendText(tok); input.Focus(); if (dd != null) dd.Close(); };
                    grid.Controls.Add(b);
                    x += cell;
                    if (x + cell > w - Dpi.S(8)) { x = Dpi.S(8); y += cell; }
                }
                if (tsh != null) tsh.Size = host.Size;
                if (dd != null) dd.PerformLayout();
            };
            Action<int> turn = delegate(int delta)
            {
                int i0 = CsEmoji.IndexOfKey(CsEmoji.Current.Key);
                CsEmojiPack next = CsEmoji.Packs[(i0 + delta + CsEmoji.Packs.Length) % CsEmoji.Packs.Length];
                AppData.CsEmotePack = next.Key;
                AppData.SaveSettings();
                fill();
            };
            sw.Click += delegate { turn(1); };
            prev.Click += delegate { turn(-1); };
            fill();

            host.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen pen = new Pen(LineCol(), 1)) pe.Graphics.DrawRectangle(pen, 0, 0, host.Width - 1, host.Height - 1);
            };

            tsh = new ToolStripControlHost(host);
            tsh.Margin = Padding.Empty; tsh.Padding = Padding.Empty;
            tsh.AutoSize = false; tsh.Size = host.Size;
            dd = new ToolStripDropDown();
            dd.AutoClose = true;
            dd.DropShadowEnabled = true;
            dd.BackColor = CardBg();
            dd.Items.Add(tsh);
            dd.Show(anchor, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
        }

        // 快捷短语：系统枚举值，中英文随语言切换；点选即发送，不再需要确认
        void PickPhrase()
        {
            string[][] groups = CsUi.SystemPhrases();
            Form f = new Form();
            f.FormBorderStyle = FormBorderStyle.None;
            f.ShowInTaskbar = false;
            f.StartPosition = FormStartPosition.Manual;
            f.BackColor = CardBg();
            f.Padding = new Padding(1);

            Label title = new Label();
            title.AutoSize = false;
            title.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
            title.ForeColor = FQ.Text;
            title.BackColor = CardBg();
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.Text = I18n.T("csPhraseTitle");
            title.SetBounds(Dpi.S(12), Dpi.S(3), Dpi.S(220), Dpi.S(24));
            f.Controls.Add(title);

            Panel list = new Panel();
            list.BackColor = CardBg();
            list.AutoScroll = true;
            int w = Dpi.S(238), headY = Dpi.S(30);
            Rectangle screen = Screen.FromControl(this).WorkingArea;
            int maxH = Math.Max(Dpi.S(200), Math.Min(Dpi.S(560), screen.Height - Dpi.S(120)));
            list.SetBounds(Dpi.S(4), headY, w - Dpi.S(8), maxH);
            f.Controls.Add(list);

            int y = 0;
            int rowH = Dpi.S(28), groupH = Dpi.S(26);
            for (int gi = 0; gi < groups.Length; gi++)
            {
                string[] group = groups[gi];
                Label cap = new Label();
                cap.Text = group[0];
                cap.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
                cap.ForeColor = FQ.Accent;
                cap.BackColor = CardBg();
                cap.AutoSize = false; cap.TextAlign = ContentAlignment.MiddleLeft;
                cap.SetBounds(Dpi.S(6), y, list.Width - Dpi.S(12), groupH);
                list.Controls.Add(cap);
                y += groupH;

                for (int i = 1; i < group.Length; i++)
                {
                    string val = group[i];
                    if (string.IsNullOrEmpty(val)) continue;
                    Label it = new Label();
                    it.AutoSize = false;
                    it.Text = "   " + val;
                    it.Font = new Font("Microsoft YaHei", 9.5f);
                    it.ForeColor = FQ.Text;
                    it.BackColor = CardBg();
                    it.TextAlign = ContentAlignment.MiddleLeft;
                    it.Cursor = Cursors.Hand;
                    it.SetBounds(Dpi.S(6), y, list.Width - Dpi.S(12), rowH);
                    it.MouseEnter += delegate { it.BackColor = Color.FromArgb(236, 238, 242); };
                    it.MouseLeave += delegate { it.BackColor = CardBg(); };
                    it.Click += delegate
                    {
                        input.Text = val;
                        input.SelectionStart = input.TextLength;
                        input.Focus();
                        f.Close();
                        DoSend();
                    };
                    list.Controls.Add(it);
                    y += rowH;
                }
                y += Dpi.S(6);
            }
            list.AutoScrollMinSize = new Size(0, y + Dpi.S(6));
            ThinAutoScroll.Convert(list);
            f.ClientSize = new Size(w, headY + maxH + Dpi.S(8));

            f.Paint += delegate(object sp, PaintEventArgs pe)
            {
                using (Pen pen = new Pen(LineCol(), 1)) pe.Graphics.DrawRectangle(pen, 0, 0, f.Width - 1, f.Height - 1);
            };
            int fx = Left + Dpi.S(24);
            int fy = Bottom - f.Height - Dpi.S(60);
            if (fy < screen.Top + 8) fy = screen.Top + 8;
            if (fx + f.Width > screen.Right) fx = screen.Right - f.Width - 8;
            f.Location = new Point(fx, fy);
            f.Deactivate += delegate { f.Close(); };
            f.Show(this);
        }

        // ---------- 头像抖动动画（收到新消息时） ----------
        // 左右快速位移并逐渐衰减，同时带一点回弹放大；标题条头像与右侧大头像一起抖
        void PulseAvatar()
        {
            if (!AppData.CsAvatarFlash || avatarTimer != null) return;
            if (headAvatar == null) return;
            Rectangle baseHead = headAvatar.Bounds;
            Rectangle baseBig = (avatarBox != null && avatarBox.Visible) ? avatarBox.Bounds : Rectangle.Empty;
            avatarStep = 0;
            const int N = 10;
            avatarTimer = new System.Windows.Forms.Timer();
            avatarTimer.Interval = 33;
            avatarTimer.Tick += delegate
            {
                avatarStep++;
                double k = Math.Max(0.0, 1.0 - avatarStep / (double)N);      // 线性衰减
                int dx = (int)Math.Round(Math.Sin(avatarStep * 2.4) * Dpi.S(5) * k);
                int dy = (int)Math.Round(Math.Cos(avatarStep * 2.4) * Dpi.S(2) * k);
                double grow = 0.10 * Math.Sin(Math.PI * Math.Min(1.0, avatarStep / (double)N));
                ShakeBox(headAvatar, baseHead, dx, dy, grow);
                if (!baseBig.IsEmpty) ShakeBox(avatarBox, baseBig, dx, dy, grow);
                if (avatarStep >= N)
                {
                    avatarTimer.Stop(); avatarTimer.Dispose(); avatarTimer = null;
                    headAvatar.Bounds = baseHead;
                    if (!baseBig.IsEmpty) avatarBox.Bounds = baseBig;
                }
            };
            avatarTimer.Start();
        }

        static void ShakeBox(Control c, Rectangle baseRect, int dx, int dy, double grow)
        {
            if (c == null || c.IsDisposed) return;
            int dw = (int)Math.Round(baseRect.Width * grow);
            int dh = (int)Math.Round(baseRect.Height * grow);
            c.Bounds = new Rectangle(baseRect.X + dx - dw / 2, baseRect.Y + dy - dh / 2,
                Math.Max(Dpi.S(8), baseRect.Width + dw), Math.Max(Dpi.S(8), baseRect.Height + dh));
        }

        static bool IsImageFile(string n)
        {
            if (string.IsNullOrEmpty(n)) return false;
            n = n.ToLowerInvariant();
            return n.EndsWith(".jpg") || n.EndsWith(".jpeg") || n.EndsWith(".png")
                || n.EndsWith(".gif") || n.EndsWith(".bmp") || n.EndsWith(".webp");
        }

        // 截图：框选完成后立即出现在输入框，可继续加图 / 打字，点「发送」才发出
        public void CaptureScreen()
        {
            bool hid = false;
            try
            {
                if (AppData.CsHideWindowMs > 0)
                {
                    Hide(); hid = true;
                    Application.DoEvents();
                    Thread.Sleep(AppData.CsHideWindowMs);
                }
                Rectangle b = SystemInformation.VirtualScreen;
                using (ShotCropForm crop = new ShotCropForm(b))
                {
                    if (crop.ShowDialog() != DialogResult.OK || crop.Result == null) return;  // 用户取消
                    string dir = Path.Combine(CsNet.DataDir(), "shots");
                    Directory.CreateDirectory(dir);
                    string tmp = Path.Combine(dir, "shot_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                    crop.Result.Save(tmp, ImageFormat.Png);
                    try { Clipboard.SetImage(crop.Result); } catch { }
                    AddPendingImage(tmp, I18n.T("csShotTip") + " " + DateTime.Now.ToString("HHmmss") + ".png");
                }
            }
            catch { AppendSystem(I18n.T("csShotFail")); }
            finally { if (hid) { Show(); BringToFront(); if (input != null) input.Focus(); } }
        }

        // ---------- 抖一抖 ----------
        // 点「抖一抖」：发出信令 + 本机落记录（接收端在 OnMessage 里另有一条，不在此处重复）
        void SendShake()
        {
            if (!isGroup && TargetUid() != CsNet.Uid() && !CsService.Shake(TargetUid()))
            { AppendSystem(I18n.T("csPeerOfflineShake")); return; }
            try
            {
                CsMessage sm = new CsMessage();
                sm.Type = "Shake"; sm.From = CsNet.Uid(); sm.To = conv;
                sm.Id = Guid.NewGuid().ToString("N"); sm.Time = DateTime.Now;
                CsStore.Add(sm);
                AppendMsg(sm); RegroupRows(); LayoutRows(); ScrollToEnd();
            }
            catch { }
            DoShake();
        }

        void DoShake()
        {
            if (!AppData.CsShakeFx || shakeTimer != null) return;
            home = Location; shakeStep = 0;
            shakeTimer = new System.Windows.Forms.Timer(); shakeTimer.Interval = 40;
            shakeTimer.Tick += delegate
            {
                shakeStep++;
                int dx = (shakeStep % 2 == 0 ? 6 : -6);
                Location = new Point(home.X + dx, home.Y + (shakeStep % 2 == 0 ? 3 : -3));
                if (shakeStep >= 8) { shakeTimer.Stop(); shakeTimer.Dispose(); shakeTimer = null; Location = home; }
            };
            shakeTimer.Start();
        }

        // ---------- 聊天记录查询 ----------
        internal string ConvId { get { return conv; } }

        internal string HistoryPeerName() { return PeerName(); }

        internal void OpenHistory()
        {
            if (historyForm != null && !historyForm.IsDisposed)
            {
                historyForm.Activate();
                return;
            }
            historyForm = new ChatHistoryForm(this);
            historyForm.FormClosed += delegate { historyForm = null; };
            historyForm.Show(this);
        }

        internal void JumpToMessage(CsMessage m)
        {
            if (m == null || rowsPanel == null) return;
            Control target = FindRow(m);
            if (target == null)
            {
                LoadHistory();
                target = FindRow(m);
            }
            if (target == null) return;
            if (vScroll != null && rowsScrollable)
            {
                int maxVal = Math.Max(0, vScroll.Maximum - vScroll.LargeChange + 1);
                vScroll.Value = Math.Max(0, Math.Min(maxVal, target.Top - Dpi.S(40)));
                rowsPanel.Top = -vScroll.Value;
            }
            Color old = target.BackColor;
            target.BackColor = Color.FromArgb(255, 246, 214);
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 1100;
            t.Tick += delegate
            {
                t.Stop(); t.Dispose();
                if (!target.IsDisposed) target.BackColor = old;
            };
            t.Start();
        }

        Control FindRow(CsMessage m)
        {
            foreach (Control c in rowsPanel.Controls)
                if (object.ReferenceEquals(c.Tag, m) || (c.Tag is CsMessage && ((CsMessage)c.Tag).Id == m.Id && !string.IsNullOrEmpty(m.Id)))
                    return c;
            return null;
        }
    }

    // 对方形象放大预览：无边框深色卡片，点任意处或按 Esc 关闭
    class AvatarPreviewForm : Form
    {
        Bitmap img;
        string who;

        public AvatarPreviewForm(Bitmap image, string name)
        {
            img = image; who = name;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(20, 24, 32);
            ClientSize = new Size(Dpi.S(360), Dpi.S(404));
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                int side = ClientSize.Width - Dpi.S(24);
                if (img != null) g.DrawImage(img, new Rectangle(Dpi.S(12), Dpi.S(12), side, side));
                using (Font f = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(238, 243, 250)))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
                    g.DrawString(who ?? "", f, b,
                        new RectangleF(Dpi.S(12), ClientSize.Height - Dpi.S(40), ClientSize.Width - Dpi.S(24), Dpi.S(26)), sf);
            };
            Click += delegate { Close(); };
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        }
    }

    // ===================== 聊天记录查询 =====================
    // QQ 风格：搜索 + 全部/图片视频/表情/文件/链接分类，双击结果回到聊天位置。
    class ChatHistoryForm : Form
    {
        readonly CsChatForm owner;
        readonly string conv;
        TextBox search;
        Label searchHint, clearBtn, countLab, locateHint;
        Panel searchBox, tabsPanel, listHost, emptyPanel, headPanel, footPanel;
        Label[] tabs;
        Panel underline;
        HistoryFilter filter;
        ListBox list;
        int tabIndex;
        int days;
        List<CsMessage> shown = new List<CsMessage>();
        Font whoFont, bodyFont, timeFont, emptyFont, tabFont, tabBoldFont;

        public ChatHistoryForm(CsChatForm owner)
        {
            this.owner = owner;
            conv = owner.ConvId;
            Text = I18n.F("csHistoryTitle", owner.HistoryPeerName());
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Dpi.S(560), Dpi.S(700));
            MinimumSize = new Size(Dpi.S(440), Dpi.S(420));
            BackColor = Bg();
            ForeColor = FQ.Text;
            Font = new Font("Microsoft YaHei", 9.5f);
            ShowInTaskbar = false;
            KeyPreview = true;
            whoFont = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            bodyFont = new Font("Microsoft YaHei", 9f);
            timeFont = new Font("Microsoft YaHei", 8f);
            emptyFont = new Font("Microsoft YaHei", 10f);
            tabFont = new Font("Microsoft YaHei", 9.5f);
            tabBoldFont = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.Control && e.KeyCode == Keys.F) { search.Focus(); search.SelectAll(); e.SuppressKeyPress = true; }
            };
            Build();
            SelectTab(0);
            Shown += delegate { CsUi.HideTitleIcon(this); };
        }

        Color Bg() { return Color.FromArgb(247, 248, 250); }
        Color CardBg() { return ChatSkin.Current.Card; }
        Color SearchBg() { return Color.FromArgb(241, 242, 245); }
        Color LineCol() { return ChatSkin.Current.Line; }
        Color SelBg() { return Color.FromArgb(232, 242, 255); }
        Color BodyCol() { return Color.FromArgb(78, 82, 90); }

        void Build()
        {
            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = Dpi.S(104);
            head.BackColor = Bg();
            headPanel = head;
            Controls.Add(head);

            searchBox = new Panel();
            searchBox.BackColor = Bg();
            searchBox.SetBounds(Dpi.S(16), Dpi.S(14), head.ClientSize.Width - Dpi.S(32), Dpi.S(40));
            searchBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            searchBox.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = BubblePanel.RoundRect(new Rectangle(0, 0, searchBox.Width - 1, searchBox.Height - 1), Dpi.S(8)))
                using (SolidBrush b = new SolidBrush(SearchBg()))
                    g.FillPath(b, p);
                Color c = search.Focused ? FQ.Accent : FQ.Hint;
                using (Pen pen = new Pen(c, 1.6f))
                {
                    int cy = searchBox.Height / 2;
                    g.DrawEllipse(pen, Dpi.S(14), cy - Dpi.S(6), Dpi.S(12), Dpi.S(12));
                    g.DrawLine(pen, Dpi.S(24), cy + Dpi.S(4), Dpi.S(30), cy + Dpi.S(10));
                }
            };
            head.Controls.Add(searchBox);

            search = new TextBox();
            search.BorderStyle = BorderStyle.None;
            search.BackColor = SearchBg();
            search.ForeColor = FQ.Text;
            search.Font = new Font("Microsoft YaHei", 10f);
            search.SetBounds(Dpi.S(40), Dpi.S(10), searchBox.Width - Dpi.S(74), Dpi.S(22));
            search.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            search.TextChanged += delegate { UpdateSearchUi(); RefreshList(); };
            search.GotFocus += delegate { UpdateSearchUi(); searchBox.Invalidate(); };
            search.LostFocus += delegate { UpdateSearchUi(); searchBox.Invalidate(); };
            searchBox.Controls.Add(search);

            searchHint = new Label();
            searchHint.Text = I18n.T("csSearchShort");
            searchHint.ForeColor = FQ.Hint;
            searchHint.BackColor = SearchBg();
            searchHint.AutoSize = true;
            searchHint.Font = new Font("Microsoft YaHei", 9.5f);
            searchHint.Cursor = Cursors.IBeam;
            searchHint.Location = new Point(Dpi.S(40), Dpi.S(11));
            searchHint.Click += delegate { search.Focus(); };
            searchBox.Controls.Add(searchHint);
            searchHint.BringToFront();

            clearBtn = new Label();
            clearBtn.Text = "×";
            clearBtn.ForeColor = FQ.Hint;
            clearBtn.BackColor = SearchBg();
            clearBtn.Font = new Font("Microsoft YaHei", 12f);
            clearBtn.TextAlign = ContentAlignment.MiddleCenter;
            clearBtn.Cursor = Cursors.Hand;
            clearBtn.SetBounds(searchBox.Width - Dpi.S(30), Dpi.S(8), Dpi.S(22), Dpi.S(24));
            clearBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            clearBtn.Visible = false;
            clearBtn.Click += delegate { search.Text = ""; search.Focus(); };
            searchBox.Controls.Add(clearBtn);
            clearBtn.BringToFront();

            tabsPanel = new Panel();
            tabsPanel.BackColor = CardBg();
            tabsPanel.SetBounds(0, Dpi.S(60), head.ClientSize.Width, Dpi.S(44));
            tabsPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            tabsPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(LineCol(), 1))
                    e.Graphics.DrawLine(p, 0, tabsPanel.Height - 1, tabsPanel.Width, tabsPanel.Height - 1);
            };
            head.Controls.Add(tabsPanel);

            string[] names = new string[] { I18n.T("csFilterAll"), I18n.T("csFilterImage"), I18n.T("csFilterEmoji"), I18n.T("csFilterFile"), I18n.T("csFilterLink") };
            tabs = new Label[names.Length];
            int x = Dpi.S(12);
            for (int i = 0; i < names.Length; i++)
            {
                Label l = new Label();
                l.Text = names[i];
                l.AutoSize = false;
                l.TextAlign = ContentAlignment.MiddleCenter;
                l.Cursor = Cursors.Hand;
                l.Font = tabFont;
                l.ForeColor = FQ.Hint;
                int w = TextRenderer.MeasureText(names[i], l.Font).Width + Dpi.S(28);
                l.SetBounds(x, 0, w, Dpi.S(43));
                int idx = i;
                l.Click += delegate { SelectTab(idx); };
                tabsPanel.Controls.Add(l);
                tabs[i] = l;
                x += w;
            }
            underline = new Panel();
            underline.Height = 2;
            underline.BackColor = FQ.Accent;
            tabsPanel.Controls.Add(underline);

            filter = new HistoryFilter();
            filter.Size = new Size(Dpi.S(66), Dpi.S(43));
            filter.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            filter.Location = new Point(tabsPanel.Width - filter.Width - Dpi.S(10), 0);
            filter.Click += delegate { ShowFilterMenu(); };
            tabsPanel.Controls.Add(filter);
            tabsPanel.Resize += delegate { filter.Location = new Point(tabsPanel.Width - filter.Width - Dpi.S(10), 0); };
            head.Resize += delegate
            {
                searchBox.Width = head.ClientSize.Width - Dpi.S(32);
                search.Width = searchBox.Width - Dpi.S(74);
                clearBtn.Left = searchBox.Width - Dpi.S(30);
                tabsPanel.Width = head.ClientSize.Width;
            };

            Panel foot = new Panel();
            foot.Dock = DockStyle.Bottom;
            foot.Height = Dpi.S(28);
            foot.BackColor = CardBg();
            footPanel = foot;
            foot.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(LineCol(), 1)) e.Graphics.DrawLine(p, 0, 0, foot.Width, 0);
            };
            Controls.Add(foot);

            countLab = new Label();
            countLab.Text = I18n.F("csCountFmt", 0);
            countLab.ForeColor = FQ.Hint;
            countLab.Font = new Font("Microsoft YaHei", 8.5f);
            countLab.AutoSize = true;
            countLab.Location = new Point(Dpi.S(16), Dpi.S(6));
            foot.Controls.Add(countLab);

            locateHint = new Label();
            locateHint.Text = I18n.T("csLocateHint");
            locateHint.ForeColor = FQ.Hint;
            locateHint.Font = new Font("Microsoft YaHei", 8.5f);
            locateHint.AutoSize = false;
            locateHint.Dock = DockStyle.Right;
            locateHint.Width = Math.Max(Dpi.S(112), TextRenderer.MeasureText(locateHint.Text, locateHint.Font, new Size(0, 0), TextFormatFlags.NoPadding).Width + Dpi.S(30));
            locateHint.TextAlign = ContentAlignment.MiddleRight;
            locateHint.Padding = new Padding(0, 0, Dpi.S(16), 0);
            foot.Controls.Add(locateHint);

            listHost = new Panel();
            listHost.BackColor = CardBg();
            listHost.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(listHost);
            LayoutList();

            list = new ListBox();
            list.Dock = DockStyle.Fill;
            list.BorderStyle = BorderStyle.None;
            list.BackColor = CardBg();
            list.ForeColor = FQ.Text;
            list.Font = bodyFont;
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = Dpi.S(60);
            list.IntegralHeight = false;
            list.DrawItem += delegate(object s, DrawItemEventArgs e) { DrawHistoryItem(e); };
            list.DoubleClick += delegate
            {
                HistoryItem it = list.SelectedItem as HistoryItem;
                if (it == null) return;
                owner.JumpToMessage(it.Msg);
                Close();
            };
            listHost.Controls.Add(list);

            emptyPanel = new Panel();
            emptyPanel.Dock = DockStyle.Fill;
            emptyPanel.BackColor = CardBg();
            emptyPanel.Paint += delegate(object s, PaintEventArgs e) { DrawEmpty(e.Graphics, emptyPanel.ClientSize); };
            listHost.Controls.Add(emptyPanel);
            emptyPanel.BringToFront();
        }

        void LayoutList()
        {
            if (listHost == null) return;
            int top = headPanel != null ? headPanel.Height : Dpi.S(104);
            int bottom = footPanel != null ? footPanel.Height : Dpi.S(28);
            listHost.SetBounds(0, top, ClientSize.Width, Math.Max(1, ClientSize.Height - top - bottom));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutList();
        }

        internal int ResultCount { get { return shown.Count; } }

        void UpdateSearchUi()
        {
            if (searchHint != null) searchHint.Visible = search.Text.Length == 0;
            if (clearBtn != null) clearBtn.Visible = search.Text.Length > 0;
            if (searchBox != null) searchBox.Invalidate();
        }

        internal void SelectTab(int i)
        {
            tabIndex = i;
            for (int n = 0; n < tabs.Length; n++)
            {
                bool on = n == i;
                tabs[n].ForeColor = on ? FQ.Accent : FQ.Hint;
                tabs[n].Font = on ? tabBoldFont : tabFont;
            }
            underline.Width = tabs[i].Width;
            underline.Left = tabs[i].Left;
            underline.Top = tabsPanel.Height - 3;
            RefreshList();
        }

        void ShowFilterMenu()
        {
            ContextMenuStrip cm = new ContextMenuStrip();
            Ui.StyleMenu(cm);
            ToolStripMenuItem a = new ToolStripMenuItem(I18n.T("csTimeAll")); a.Checked = days == 0;
            ToolStripMenuItem b = new ToolStripMenuItem(I18n.T("csTime7")); b.Checked = days == 7;
            ToolStripMenuItem c = new ToolStripMenuItem(I18n.T("csTime30")); c.Checked = days == 30;
            a.Click += delegate { days = 0; filter.Active = false; filter.Invalidate(); RefreshList(); };
            b.Click += delegate { days = 7; filter.Active = true; filter.Invalidate(); RefreshList(); };
            c.Click += delegate { days = 30; filter.Active = true; filter.Invalidate(); RefreshList(); };
            cm.Items.Add(a); cm.Items.Add(b); cm.Items.Add(c);
            cm.Show(filter, new Point(0, filter.Height));
        }

        void RefreshList()
        {
            if (list == null || search == null) return;
            string q = (search.Text ?? "").Trim();
            List<CsMessage> src = new List<CsMessage>(CsStore.Hist(conv));
            shown.Clear();
            DateTime floor = days > 0 ? DateTime.Now.AddDays(-days) : DateTime.MinValue;
            for (int i = src.Count - 1; i >= 0; i--)
            {
                CsMessage m = src[i];
                if (!ShowInHistory(m)) continue;
                if (days > 0 && m.Time < floor) continue;
                if (tabIndex == 1 && !IsImage(m)) continue;
                if (tabIndex == 2 && !IsEmoji(m)) continue;
                if (tabIndex == 3 && !IsFile(m)) continue;
                if (tabIndex == 4 && !IsLink(m)) continue;
                if (q.Length > 0 && !Match(m, q)) continue;
                shown.Add(m);
            }
            list.BeginUpdate();
            list.Items.Clear();
            foreach (CsMessage m in shown) list.Items.Add(new HistoryItem(m, Who(m), When(m), Body(m)));
            list.EndUpdate();
            if (list.Items.Count > 0) list.TopIndex = 0;
            emptyPanel.Visible = shown.Count == 0;
            countLab.Text = I18n.F("csCountFmt", shown.Count);
            locateHint.Visible = shown.Count > 0;
        }

        static bool ShowInHistory(CsMessage m)
        {
            return m.Type == "Chat" || m.Type == "FileOffer" || m.Type == "FileDone" || m.Type == "Shake";
        }

        static bool IsImage(CsMessage m)
        {
            if (m.FileName != null && m.FileName.Length > 0)
            {
                string n = m.FileName.ToLower();
                if (n.EndsWith(".jpg") || n.EndsWith(".jpeg") || n.EndsWith(".png") || n.EndsWith(".gif")
                    || n.EndsWith(".bmp") || n.EndsWith(".webp") || n.EndsWith(".mp4") || n.EndsWith(".mov")
                    || n.EndsWith(".avi") || n.EndsWith(".mkv")) return true;
            }
            string t = m.Text ?? "";
            return t.IndexOf("[图片]", StringComparison.Ordinal) >= 0 || t.IndexOf("[视频]", StringComparison.Ordinal) >= 0;
        }

        static bool IsFile(CsMessage m)
        {
            return (m.Type == "FileOffer" || m.Type == "FileDone") && !IsImage(m);
        }

        static bool IsEmoji(CsMessage m)
        {
            if (m.Type != "Chat" && m.Type != "Group") return false;
            string t = (m.Text ?? "").Trim();
            if (t.Length == 0) return false;
            foreach (string e in CsUi.AllEmojis()) if (t == e) return true;
            int n = 0;
            foreach (char c in t)
            {
                if (char.IsWhiteSpace(c)) continue;
                // 自绘表情（私有区 U+E100 起）也是表情，必须纳入「表情」分类
                if (EmojiArt.IsToken(c) || char.IsSurrogate(c) || (c >= 0x2600 && c <= 0x27BF) || c == 0xFE0F) n++;
                else return false;
            }
            return n > 0;
        }

        static bool IsLink(CsMessage m)
        {
            return m.Type == "Chat" && Regex.IsMatch(m.Text ?? "", @"(https?://|www\.)", RegexOptions.IgnoreCase);
        }

        static bool Match(CsMessage m, string q)
        {
            if (Contains(m.Text, q) || Contains(m.FileName, q) || Contains(m.Name, q)) return true;
            return Contains(Body(m), q);
        }

        static bool Contains(string s, string q)
        {
            return !string.IsNullOrEmpty(s) && s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string Body(CsMessage m)
        {
            if (m.Type == "FileOffer") return MediaLabel(m) + m.FileName + " (" + CsUi.FormatSize(m.FileSize) + ") " + I18n.T("csPendingTag");
            if (m.Type == "FileDone") return MediaLabel(m) + m.FileName;
            if (m.Type == "Shake") return I18n.T("csShakeTag");
            // 自绘表情是私有区码位，ListBox 里画出来是空白；显示成可读占位，否则看起来像"查不到"
            return CsEmoji.VisibleText(m.Text ?? "");
        }

        static string MediaLabel(CsMessage m)
        {
            string n = (m.FileName ?? "").ToLower();
            if (n.EndsWith(".mp4") || n.EndsWith(".mov") || n.EndsWith(".avi") || n.EndsWith(".mkv")) return I18n.T("csMediaVideo");
            return IsImage(m) ? I18n.T("csMediaImage") : I18n.T("csMediaFile");
        }

        string Who(CsMessage m)
        {
            if (m.From == CsNet.Uid()) return I18n.T("csMe");
            if (!string.IsNullOrEmpty(m.Name)) return m.Name;
            CsPeer p = null;
            lock (CsStore.Peers) { CsStore.Peers.TryGetValue(m.From, out p); }
            return p != null && !string.IsNullOrEmpty(p.Name) ? p.Name : m.From;
        }

        static string When(CsMessage m)
        {
            DateTime t = m.Time;
            if (t.Date == DateTime.Today) return t.ToString("HH:mm");
            if (t.Year == DateTime.Now.Year) return AppData.Lang == "en" ? t.ToString("MMM d HH:mm", System.Globalization.CultureInfo.InvariantCulture) : t.ToString("M月d日 HH:mm");
            return t.ToString("yyyy/M/d HH:mm");
        }

        void DrawHistoryItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            HistoryItem it = (HistoryItem)list.Items[e.Index];
            Graphics g = e.Graphics;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush bg = new SolidBrush(sel ? SelBg() : CardBg()))
                g.FillRectangle(bg, e.Bounds);
            int left = e.Bounds.Left + Dpi.S(16);
            int right = e.Bounds.Right - Dpi.S(16);
            int top = e.Bounds.Top + Dpi.S(9);
            int w = right - left;
            TextRenderer.DrawText(g, it.Who, whoFont,
                new Rectangle(left, top, Math.Max(10, w - Dpi.S(100)), Dpi.S(20)),
                FQ.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            Size ws = TextRenderer.MeasureText(it.When, timeFont);
            TextRenderer.DrawText(g, it.When, timeFont,
                new Rectangle(right - ws.Width, top, ws.Width, Dpi.S(20)),
                FQ.Hint, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, it.Body, bodyFont,
                new Rectangle(left, top + Dpi.S(23), w, Dpi.S(20)),
                sel ? FQ.Text : BodyCol(), TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (Pen p = new Pen(LineCol(), 1))
                g.DrawLine(p, left, e.Bounds.Bottom - 1, right, e.Bounds.Bottom - 1);
        }

        void DrawEmpty(Graphics g, Size s)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = s.Width / 2;
            int cy = s.Height / 2 - Dpi.S(34);
            Rectangle r = new Rectangle(cx - Dpi.S(40), cy - Dpi.S(42), Dpi.S(80), Dpi.S(80));
            using (Pen pen = new Pen(FQ.Hint, 2f))
            {
                g.DrawEllipse(pen, r);
                g.DrawLine(pen, cx + Dpi.S(24), cy + Dpi.S(30), cx + Dpi.S(38), cy + Dpi.S(44));
                g.DrawLine(pen, cx + Dpi.S(38), cy + Dpi.S(44), cx + Dpi.S(12), cy + Dpi.S(37));
            }
            string text = I18n.T("csNoMsg");
            Size ts = TextRenderer.MeasureText(text, emptyFont);
            TextRenderer.DrawText(g, text, emptyFont,
                new Point(cx - ts.Width / 2, cy + Dpi.S(56)), FQ.Hint, TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (whoFont != null) whoFont.Dispose();
                if (bodyFont != null) bodyFont.Dispose();
                if (timeFont != null) timeFont.Dispose();
                if (emptyFont != null) emptyFont.Dispose();
                if (tabFont != null) tabFont.Dispose();
                if (tabBoldFont != null) tabBoldFont.Dispose();
            }
            base.Dispose(disposing);
        }

        class HistoryItem
        {
            public readonly CsMessage Msg;
            public readonly string Who;
            public readonly string When;
            public readonly string Body;
            public HistoryItem(CsMessage m, string who, string when, string body)
            {
                Msg = m; Who = who; When = when; Body = body;
            }
            public override string ToString() { return Who + "  " + Body; }
        }
    }

    // “筛选”小按钮：漏斗 + 文字
    class HistoryFilter : Control
    {
        bool hot;
        public bool Active;
        public HistoryFilter()
        {
            Size = new Size(Dpi.S(66), Dpi.S(43));
            Font = new Font("Microsoft YaHei", 8.5f);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint, true);
            BackColor = Color.White;
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (hot)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(244, 245, 247)))
                    g.FillRectangle(b, ClientRectangle);
            Color c = Active ? FQ.Accent : FQ.Hint;
            using (Pen pen = new Pen(c, 1.4f))
            {
                int x = Dpi.S(10), y = Height / 2 - Dpi.S(4);
                g.DrawLines(pen, new Point[] {
                    new Point(x, y), new Point(x + Dpi.S(12), y),
                    new Point(x + Dpi.S(8), y + Dpi.S(5)), new Point(x + Dpi.S(8), y + Dpi.S(10)),
                    new Point(x + Dpi.S(5), y + Dpi.S(12)), new Point(x + Dpi.S(5), y + Dpi.S(5)),
                    new Point(x, y) });
            }
            TextRenderer.DrawText(g, I18n.T("csFilter"), Font, new Rectangle(Dpi.S(28), 0, Width - Dpi.S(28), Height),
                c, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // ===================== 远程协助 =====================
    // 局域网内点对点：被控端抓屏 + 注入鼠标键盘，控制端显示并回传操作。
    // 每次会话都必须对方在弹窗里明确同意，会话结束立即断开。
    static class CsRemote
    {
        static TcpListener listener;
        static TcpClient conn;
        static NetworkStream stream;
        static Thread acceptThread, readThread, capThread, waitThread;
        static volatile bool stopFlag;
        static volatile bool active;
        static int connected;
        static int generation;             // 会话代次：旧连接的收尾不能误杀新会话
        static string token = "", peerUid = "", peerName = "";
        static bool iControl;              // 我方是否为控制端
        static int listenPort;
        static RemoteViewForm view;
        static RemoteBadgeForm badge;
        static readonly object sendLock = new object();
        static readonly object frameLock = new object();
        static Bitmap frame;
        static int frameW, frameH;
        // 画质档 / 多屏 / 黑屏：由控制端通过数据连接下发（type 6/7/8），剪贴板走 10/12/13
        static volatile int capMaxW = 1280, capQuality = 60, capInterval = 140;
        static volatile int capScreen = -1;               // -1=全部屏幕；>=0=指定屏幕索引
        static Rectangle capBounds = Rectangle.Empty;     // 当前抓屏区域（虚拟屏坐标）
        static volatile bool blackOn = false;
        static int remoteScreenCount = 1;

        class IoCtx
        {
            public int Gen;
            public TcpClient Conn;
        }

        public static bool Busy { get { return active || listener != null || conn != null; } }

        public static void RequestControl(string uid, string name)
        {
            Begin(uid, name, true);
        }

        public static void InviteAssist(string uid, string name)
        {
            Begin(uid, name, false);
        }

        static void Begin(string uid, string name, bool asController)
        {
            if (Busy) { Msg(uid, I18n.T("csRemoteBusy")); return; }
            if (string.IsNullOrEmpty(uid) || uid == CsNet.Uid()) return;
            peerUid = uid; peerName = name; iControl = asController;
            stopFlag = false; active = true; connected = 0;
            capScreen = -1; capMaxW = 1280; capQuality = 60; capInterval = 140;
            blackOn = false; capBounds = Rectangle.Empty;
            generation++;
            if (!StartListener()) { active = false; return; }
            CsMessage m = new CsMessage();
            m.Type = asController ? "RemoteReq" : "RemoteInvite";
            m.From = CsNet.Uid(); m.To = uid; m.Name = CsNet.DisplayName();
            m.Extra = listenPort + "|" + token;
            if (!CsService.SendRaw(m))
            {
                Stop(I18n.T("csRmPeerOffline"));
                return;
            }
            Msg(uid, asController ? I18n.F("csRmSentCtl", name)
                                  : I18n.F("csRmSentAssist", name));
            StartWaitTimeout();
        }

        static void StartWaitTimeout()
        {
            waitThread = new Thread(delegate()
            {
                for (int i = 0; i < 90 && !stopFlag && connected == 0; i++) Thread.Sleep(500);
                if (!stopFlag && connected == 0) Stop(I18n.T("csRmNoResp"));
            });
            waitThread.IsBackground = true;
            waitThread.Start();
        }

        static bool StartListener()
        {
            try
            {
                listener = new TcpListener(IPAddress.Any, 0);
                listener.Start();
                listenPort = ((IPEndPoint)listener.LocalEndpoint).Port;
                token = Guid.NewGuid().ToString("N");
                acceptThread = new Thread(AcceptLoop);
                acceptThread.IsBackground = true;
                acceptThread.Start();
                return true;
            }
            catch (Exception ex)
            {
                Msg(peerUid, I18n.T("csRmPortFail") + ex.Message);
                return false;
            }
        }

        static void AcceptLoop()
        {
            while (!stopFlag && listener != null)
            {
                TcpClient c = null;
                try
                {
                    c = listener.AcceptTcpClient();
                    c.NoDelay = true;
                    NetworkStream s = c.GetStream();
                    string t = ReadLine(s);
                    if (t != token) { c.Close(); continue; }
                    lock (sendLock) { conn = c; stream = s; }
                    Interlocked.Exchange(ref connected, 1);
                    StartIo();
                    return;
                }
                catch
                {
                    try { if (c != null) c.Close(); } catch { }
                    if (stopFlag) return;
                }
            }
        }

        // 收到对方同意后，由发起方主动连过去；或同意对方请求后连到对方
        static void ConnectAsync(string ip, int port, string tok, bool asController)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                TcpClient c = null;
                try
                {
                    c = new TcpClient();
                    c.NoDelay = true;
                    c.Connect(ip, port);
                    NetworkStream s = c.GetStream();
                    byte[] b = Encoding.UTF8.GetBytes(tok + "\n");
                    s.Write(b, 0, b.Length); s.Flush();
                    lock (sendLock) { conn = c; stream = s; }
                    Interlocked.Exchange(ref connected, 1);
                    StartIo();
                }
                catch (Exception ex)
                {
                    try { if (c != null) c.Close(); } catch { }
                    try { File.AppendAllText(Path.Combine(CsNet.DataDir(), "remote.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + ex + "\r\n"); } catch { }
                    if (!stopFlag)
                    {
                        try { SendSignal("RemoteEnd", peerUid, "", ""); } catch { }
                        Stop(I18n.T("csRmConnectFail"));
                    }
                }
            });
        }

        static string BuildScreenInfo()
        {
            StringBuilder sb = new StringBuilder();
            Screen[] ss = Screen.AllScreens;
            sb.Append(ss.Length);
            foreach (Screen sc in ss)
                sb.Append('|').Append(sc.Bounds.Width).Append('x').Append(sc.Bounds.Height);
            return sb.ToString();
        }

        static void UpdateCaptureBounds()
        {
            Screen[] ss = Screen.AllScreens;
            int idx = capScreen;
            if (idx >= 0 && idx < ss.Length) { capBounds = ss[idx].Bounds; return; }
            capBounds = SystemInformation.VirtualScreen;
        }

        static string ReadClipboard()
        {
            string r = "";
            MethodInvoker act = delegate { try { r = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { r = ""; } };
            Form f = ChuanShu.UiOwner;
            if (f != null && f.IsHandleCreated && f.InvokeRequired)
            {
                try { f.Invoke(act); return r; } catch { }
            }
            act();
            return r;
        }

        static void StartIo()
        {
            if (stopFlag) return;
            IoCtx ctx = new IoCtx();
            ctx.Gen = generation;
            ctx.Conn = conn;
            if (iControl)
            {
                Ui(delegate { ShowViewer(); });
                readThread = new Thread(ControllerRead);
                readThread.IsBackground = true;
                readThread.Start(ctx);
            }
            else
            {
                Ui(delegate { ShowBadge(); });
                try
                {
                    UpdateCaptureBounds();
                    SendMsg(5, Encoding.UTF8.GetBytes(BuildScreenInfo()));
                }
                catch { }
                capThread = new Thread(CaptureLoop);
                capThread.IsBackground = true;
                capThread.Start(ctx);
                readThread = new Thread(InputLoop);
                readThread.IsBackground = true;
                readThread.Start(ctx);
            }
        }

        // ---------- 控制端：收画面 ----------
        static void ControllerRead(object o)
        {
            IoCtx ctx = (IoCtx)o;
            int gen = ctx.Gen;
            while (!stopFlag)
            {
                try
                {
                    byte type; byte[] data;
                    if (!ReadMsg(out type, out data)) break;
                    if (type == 1)
                    {
                        if (data.Length < 12) continue;
                        int w = BitConverter.ToInt32(data, 0);
                        int h = BitConverter.ToInt32(data, 4);
                        int n = BitConverter.ToInt32(data, 8);
                        if (n <= 0 || n > data.Length - 12) continue;
                        Bitmap bmp = null;
                        using (MemoryStream ms = new MemoryStream(data, 12, n))
                        using (Image im = Image.FromStream(ms))
                            bmp = new Bitmap(im);
                        frameW = w; frameH = h;
                        lock (frameLock)
                        {
                            if (frame != null) frame.Dispose();
                            frame = bmp;
                        }
                        if (view != null && !view.IsDisposed) view.InvalidateCanvas();
                    }
                    else if (type == 5)
                    {
                        string[] parts = Encoding.UTF8.GetString(data).Split('|');
                        string[] names = new string[Math.Max(0, parts.Length - 1)];
                        for (int si = 1; si < parts.Length; si++) names[si - 1] = parts[si];
                        if (parts.Length > 0)
                        {
                            int cnt;
                            if (int.TryParse(parts[0], out cnt) && cnt > 0) remoteScreenCount = cnt;
                        }
                        string[] names2 = names;
                        Ui(delegate { if (view != null && !view.IsDisposed) view.SetScreens(names2); });
                    }
                    else if (type == 13)
                    {
                        string ct = Encoding.UTF8.GetString(data);
                        int clen = ct.Length;
                        Ui(delegate
                        {
                            try { if (clen > 0) Clipboard.SetText(ct); } catch { }
                            if (view != null && !view.IsDisposed) view.SetStatus(I18n.F("csRmClipGot", clen));
                        });
                    }
                    else if (type == 9) { StopCtx(ctx, I18n.T("csRmAssistEnd")); return; }
                }
                catch { break; }
            }
            if (!stopFlag) StopCtx(ctx, I18n.T("csRmDisconnected"));
        }

        // ---------- 被控端：抓屏 ----------
        static void CaptureLoop(object o)
        {
            IoCtx ctx = (IoCtx)o;
            int gen = ctx.Gen;
            while (!stopFlag)
            {
                try
                {
                    Rectangle b = capBounds;
                    if (b.Width <= 0 || b.Height <= 0) b = SystemInformation.VirtualScreen;
                    int w = Math.Min(capMaxW > 0 ? capMaxW : 1280, b.Width);
                    int h = (int)(b.Height * (w / (double)b.Width));
                    if (w < 1) w = 1;
                    if (h < 1) h = 1;
                    frameW = w; frameH = h;     // 注入鼠标时按这个比例还原到真实屏幕
                    bool hideBlack = blackOn && !RmBlack.CaptureExcluded;
                    if (hideBlack) RmBlack.SetVisible(false);
                    try
                    {
                        using (Bitmap full = new Bitmap(b.Width, b.Height))
                        {
                            using (Graphics g = Graphics.FromImage(full))
                                g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                            using (Bitmap small = new Bitmap(w, h))
                            {
                                using (Graphics g2 = Graphics.FromImage(small))
                                {
                                    g2.InterpolationMode = InterpolationMode.HighQualityBilinear;
                                    g2.DrawImage(full, 0, 0, w, h);
                                }
                                byte[] jpg = EncodeJpeg(small, capQuality);
                                byte[] head = new byte[12];
                                Buffer.BlockCopy(BitConverter.GetBytes(w), 0, head, 0, 4);
                                Buffer.BlockCopy(BitConverter.GetBytes(h), 0, head, 4, 4);
                                Buffer.BlockCopy(BitConverter.GetBytes(jpg.Length), 0, head, 8, 4);
                                byte[] data = new byte[12 + jpg.Length];
                                Buffer.BlockCopy(head, 0, data, 0, 12);
                                Buffer.BlockCopy(jpg, 0, data, 12, jpg.Length);
                                if (!SendMsg(1, data)) break;
                            }
                        }
                    }
                    finally
                    {
                        if (hideBlack && !stopFlag) RmBlack.SetVisible(true);
                    }
                }
                catch { }
                Thread.Sleep(Math.Max(40, capInterval));
            }
            if (!stopFlag) StopCtx(ctx, I18n.T("csRmDisconnected"));
        }

        // ---------- 被控端：收操作 ----------
        static void InputLoop(object o)
        {
            IoCtx ctx = (IoCtx)o;
            int gen = ctx.Gen;
            while (!stopFlag)
            {
                try
                {
                    byte type; byte[] data;
                    if (!ReadMsg(out type, out data)) break;
                    if (type == 2 && data.Length >= 16)                    {
                        int x = BitConverter.ToInt32(data, 0);
                        int y = BitConverter.ToInt32(data, 4);
                        int btn = BitConverter.ToInt32(data, 8);
                        int delta = BitConverter.ToInt32(data, 12);
                        InjectMouse(x, y, btn, delta);
                    }
                    else if (type == 3 && data.Length >= 5)
                    {
                        int vk = BitConverter.ToInt32(data, 0);
                        InjectKey(vk, data[4] != 0);
                    }
                    else if (type == 6 && data.Length >= 4)
                    {
                        capScreen = BitConverter.ToInt32(data, 0);
                        UpdateCaptureBounds();
                    }
                    else if (type == 7 && data.Length >= 12)
                    {
                        capMaxW = Math.Max(480, Math.Min(2560, BitConverter.ToInt32(data, 0)));
                        capQuality = Math.Max(20, Math.Min(95, BitConverter.ToInt32(data, 4)));
                        capInterval = Math.Max(40, Math.Min(1000, BitConverter.ToInt32(data, 8)));
                    }
                    else if (type == 8 && data.Length >= 4)
                    {
                        bool on = BitConverter.ToInt32(data, 0) != 0;
                        blackOn = on;
                        Ui(delegate { RmBlack.Set(on); });
                    }
                    else if (type == 10)
                    {
                        string ct = Encoding.UTF8.GetString(data);
                        if (ct.Length > 0) Ui(delegate { try { Clipboard.SetText(ct); } catch { } });
                    }
                    else if (type == 12)
                    {
                        string ct = ReadClipboard();
                        SendMsg(13, Encoding.UTF8.GetBytes(ct ?? ""));
                    }
                    else if (type == 9) { StopCtx(ctx, I18n.T("csRmAssistEnd")); return; }
                }
                catch { break; }
            }
            if (!stopFlag) StopCtx(ctx, I18n.T("csRmDisconnected"));
        }

        static void InjectMouse(int x, int y, int btn, int delta)
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            Rectangle ps = capBounds;
            if (ps.Width <= 0 || ps.Height <= 0) ps = Screen.PrimaryScreen.Bounds;
            int sx = frameW > 0 ? ps.Left + x * ps.Width / frameW : ps.Left + x;
            int sy = frameH > 0 ? ps.Top + y * ps.Height / frameH : ps.Top + y;
            int nx = (int)((sx + ps.Left - vs.Left) * 65535.0 / Math.Max(1, vs.Width - 1));
            int ny = (int)((sy + ps.Top - vs.Top) * 65535.0 / Math.Max(1, vs.Height - 1));
            mouse_event(0x8000 | 0x0001 | 0x4000, nx, ny, 0, UIntPtr.Zero);
            switch (btn)
            {
                case 1: mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); break;
                case 2: mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); break;
                case 3: mouse_event(0x0008, 0, 0, 0, UIntPtr.Zero); break;
                case 4: mouse_event(0x0010, 0, 0, 0, UIntPtr.Zero); break;
                case 5: mouse_event(0x0800, 0, 0, (uint)delta, UIntPtr.Zero); break;
            }
        }

        static void InjectKey(int vk, bool down)
        {
            keybd_event((byte)vk, 0, down ? 0u : 2u, UIntPtr.Zero);
        }

        [DllImport("user32.dll")]
        static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")]
        static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        // ---------- 控制端：发操作 ----------
        public static void SendMouse(int x, int y, int button, int delta)
        {
            SendMouse(x, y, button, delta, generation);
        }

        internal static void SendMouse(int x, int y, int button, int delta, int gen)
        {
            if (gen != generation) return;
            byte[] d = new byte[16];
            Buffer.BlockCopy(BitConverter.GetBytes(x), 0, d, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(y), 0, d, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(button), 0, d, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(delta), 0, d, 12, 4);
            if (!SendMsg(2, d) && !stopFlag) Stop(I18n.T("csRmDisconnected"));
        }

        public static void SendKey(int vk, bool down)
        {
            SendKey(vk, down, generation);
        }

        internal static void SendKey(int vk, bool down, int gen)
        {
            if (gen != generation) return;
            byte[] d = new byte[5];
            Buffer.BlockCopy(BitConverter.GetBytes(vk), 0, d, 0, 4);
            d[4] = (byte)(down ? 1 : 0);
            if (!SendMsg(3, d) && !stopFlag) Stop(I18n.T("csRmDisconnected"));
        }

        public static int SessionScreens { get { return remoteScreenCount; } }

        internal static void SetQuality(int level, int gen)
        {
            if (gen != generation) return;
            int w = level == 0 ? 960 : (level >= 2 ? 1920 : 1280);
            int q = level == 0 ? 45 : (level >= 2 ? 80 : 60);
            int iv = level == 0 ? 220 : (level >= 2 ? 70 : 140);
            byte[] d = new byte[12];
            Buffer.BlockCopy(BitConverter.GetBytes(w), 0, d, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(q), 0, d, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(iv), 0, d, 8, 4);
            SendMsg(7, d);
        }

        internal static void SetScreen(int index, int gen)
        {
            if (gen != generation) return;
            SendMsg(6, BitConverter.GetBytes(index));
        }

        internal static void SetBlack(bool on, int gen)
        {
            if (gen != generation) return;
            SendMsg(8, BitConverter.GetBytes(on ? 1 : 0));
        }

        internal static void SendClipboard(int gen)
        {
            if (gen != generation) return;
            string t = "";
            try { if (Clipboard.ContainsText()) t = Clipboard.GetText(); } catch { }
            if (string.IsNullOrEmpty(t))
            {
                Ui(delegate { if (view != null && !view.IsDisposed) view.SetStatus(I18n.T("csRmClipEmpty")); });
                return;
            }
            SendMsg(10, Encoding.UTF8.GetBytes(t));
            Ui(delegate { if (view != null && !view.IsDisposed) view.SetStatus(I18n.F("csRmClipSent", t.Length)); });
        }

        internal static void RequestClipboard(int gen)
        {
            if (gen != generation) return;
            SendMsg(12, new byte[0]);
        }

        static bool SendMsg(byte type, byte[] data)
        {
            NetworkStream s;
            lock (sendLock) s = stream;
            if (s == null) return false;
            try
            {
                byte[] buf = new byte[1 + data.Length];
                buf[0] = type;
                Buffer.BlockCopy(data, 0, buf, 1, data.Length);
                byte[] len = BitConverter.GetBytes(buf.Length);
                lock (sendLock)
                {
                    s.Write(len, 0, 4);
                    s.Write(buf, 0, buf.Length);
                    s.Flush();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        static bool ReadMsg(out byte type, out byte[] data)
        {
            type = 0; data = null;
            NetworkStream s;
            lock (sendLock) s = stream;
            if (s == null) return false;
            byte[] len = new byte[4];
            if (!ReadExact(s, len, 4)) return false;
            int n = BitConverter.ToInt32(len, 0);
            if (n < 1 || n > 8 * 1024 * 1024) return false;
            byte[] buf = new byte[n];
            if (!ReadExact(s, buf, n)) return false;
            type = buf[0];
            data = new byte[n - 1];
            Buffer.BlockCopy(buf, 1, data, 0, n - 1);
            return true;
        }

        static bool ReadExact(NetworkStream s, byte[] buf, int len)
        {
            int off = 0;
            while (off < len)
            {
                int r;
                try { r = s.Read(buf, off, len - off); }
                catch { return false; }
                if (r <= 0) return false;
                off += r;
            }
            return true;
        }

        static string ReadLine(NetworkStream s)
        {
            MemoryStream ms = new MemoryStream();
            for (int i = 0; i < 128; i++)
            {
                int b = s.ReadByte();
                if (b < 0 || b == '\n') break;
                if (b != '\r') ms.WriteByte((byte)b);
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        static byte[] EncodeJpeg(Bitmap bmp, long quality)
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            ImageCodecInfo jpg = null;
            foreach (ImageCodecInfo c in codecs) if (c.MimeType == "image/jpeg") { jpg = c; break; }
            EncoderParameters ep = new EncoderParameters(1);
            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
            using (MemoryStream ms = new MemoryStream())
            {
                if (jpg != null) bmp.Save(ms, jpg, ep); else bmp.Save(ms, ImageFormat.Jpeg);
                return ms.ToArray();
            }
        }

        // ---------- 信令 ----------
        public static void HandleSignal(CsMessage m)
        {
            Ui(delegate { HandleSignalUi(m); });
        }

        static void HandleSignalUi(CsMessage m)
        {
            if (m == null || string.IsNullOrEmpty(m.From)) return;
            switch (m.Type)
            {
                case "RemoteReq": OnRequest(m); break;
                case "RemoteInvite": OnInvite(m); break;
                case "RemoteAccept": break;   // 数据连接随后建立
                case "RemoteReject":
                    if (Busy && connected == 0) Stop(m.Text.Length > 0 ? m.Text : I18n.T("csRmRejectedAssist"));
                    break;
                case "RemoteEnd":
                    if (Busy) Stop(I18n.T("csRmSessionEnd"));
                    break;
            }
        }

        static void RmLog(string text)
        {
            try { File.AppendAllText(Path.Combine(CsNet.DataDir(), "remote.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text + "\r\n"); } catch { }
        }

        static bool KnownSender(string uid)
        {
            try
            {
                lock (CsStore.Peers) if (CsStore.Peers.ContainsKey(uid)) return true;
                if (CsIpmsg.IsPeer(uid)) return true;
            }
            catch { }
            return false;
        }

        static void OnRequest(CsMessage m)
        {
            if (Busy) { Reject(m.From, I18n.T("csRmPeerBusy")); return; }
            if (!KnownSender(m.From))
            {
                Reject(m.From, I18n.T("csRmRejectedCtl"));
                RmLog("拒绝陌生设备的远程控制请求：" + m.From);
                CsService.CompatNotify(AppData.Lang == "en" ? "Blocked a remote-control request from an unknown device" : "已拒绝陌生设备的远程控制请求");
                return;
            }
            string[] pp = (m.Extra ?? "").Split('|');
            int port; string tok;
            if (pp.Length < 2 || !int.TryParse(pp[0], out port)) return;
            tok = pp[1];
            string who = string.IsNullOrEmpty(m.Name) ? CsUi.PeerNameOf(m.From) : m.Name;
            Form owner = ChuanShu.UiOwner;
            DialogResult r = Ask(owner,
                I18n.F("csRmReqCtlBody", who),
                I18n.T("csRmReqCtlTitle"), MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) { Reject(m.From, I18n.T("csRmRejectedCtl")); RmLog("拒绝远程控制请求：" + who + " (" + m.From + ")"); return; }
            RmLog("同意远程控制请求：" + who + " (" + m.From + ")");
            peerUid = m.From; peerName = who; iControl = false;
            stopFlag = false; active = true; connected = 0;
            generation++;
            SendSignal("RemoteAccept", m.From, "", tok);
            ConnectAsync(CsNet.IpOf(m.From), port, tok, false);
            Msg(peerUid, I18n.T("csRmCtlAccepted"));
        }

        static void OnInvite(CsMessage m)
        {
            if (Busy) { Reject(m.From, I18n.T("csRmPeerBusy")); return; }
            if (!KnownSender(m.From))
            {
                Reject(m.From, I18n.T("csRmRejectedInvite"));
                RmLog("拒绝陌生设备的远程协助邀请：" + m.From);
                CsService.CompatNotify(AppData.Lang == "en" ? "Blocked a remote-assistance invite from an unknown device" : "已拒绝陌生设备的远程协助邀请");
                return;
            }
            string[] pp = (m.Extra ?? "").Split('|');
            int port; string tok;
            if (pp.Length < 2 || !int.TryParse(pp[0], out port)) return;
            tok = pp[1];
            string who = string.IsNullOrEmpty(m.Name) ? CsUi.PeerNameOf(m.From) : m.Name;
            Form owner = ChuanShu.UiOwner;
            DialogResult r = Ask(owner,
                I18n.F("csRmInviteBody", who),
                I18n.T("csRmInviteTitle"), MessageBoxIcon.Question);
            if (r != DialogResult.Yes) { Reject(m.From, I18n.T("csRmRejectedInvite")); RmLog("拒绝远程协助邀请：" + who + " (" + m.From + ")"); return; }
            RmLog("接受远程协助邀请：" + who + " (" + m.From + ")");
            peerUid = m.From; peerName = who; iControl = true;
            stopFlag = false; active = true; connected = 0;
            generation++;
            SendSignal("RemoteAccept", m.From, "", tok);
            ConnectAsync(CsNet.IpOf(m.From), port, tok, true);
            Msg(peerUid, I18n.T("csRmInviteAccepted"));
        }

        static void Reject(string to, string reason)
        {
            CsMessage m = new CsMessage();
            m.Type = "RemoteReject"; m.From = CsNet.Uid(); m.To = to; m.Text = reason;
            CsService.SendRaw(m);
        }

        static DialogResult Ask(Form owner, string text, string title, MessageBoxIcon icon)
        {
            try
            {
                using (RmConsentForm f = new RmConsentForm(text, title, icon == MessageBoxIcon.Warning))
                {
                    f.ShowDialog();
                    return f.Allowed ? DialogResult.Yes : DialogResult.No;
                }
            }
            catch
            {
                // 兜底：默认选中「否」，主窗在托盘时也用桌面级弹窗
                if (owner != null && owner.Visible && owner.IsHandleCreated)
                    return MsgBox.Show(owner, text, title, MessageBoxButtons.YesNo, icon, MessageBoxDefaultButton.Button2);
                return MsgBox.Show(text, title, MessageBoxButtons.YesNo, icon,
                    MessageBoxDefaultButton.Button2, MessageBoxOptions.DefaultDesktopOnly);
            }
        }

        static void SendSignal(string type, string to, string text, string extra)
        {
            CsMessage m = new CsMessage();
            m.Type = type; m.From = CsNet.Uid(); m.To = to; m.Text = text; m.Extra = extra;
            m.Name = CsNet.DisplayName();
            CsService.SendRaw(m);
        }

        // ---------- 窗口 ----------
        static void ShowViewer()
        {
            if (view != null && !view.IsDisposed) { view.Activate(); return; }
            view = new RemoteViewForm(peerName);
            view.Show();
        }

        static void ShowBadge()
        {
            if (badge != null && !badge.IsDisposed) { badge.Activate(); return; }
            badge = new RemoteBadgeForm(peerName);
            badge.Show();
        }

        static void StopCtx(IoCtx ctx, string reason)
        {
            if (ctx != null && ctx.Gen == generation && object.ReferenceEquals(ctx.Conn, conn)) Stop(reason);
        }

        public static void Stop(string reason)
        {
            if (stopFlag && !active && listener == null && conn == null) return;
            stopFlag = true; active = false; connected = 0;
            generation++;
            try { if (stream != null) stream.Close(); } catch { }
            try { if (conn != null) conn.Close(); } catch { }
            try { if (listener != null) listener.Stop(); } catch { }
            stream = null; conn = null; listener = null;
            capScreen = -1; capMaxW = 1280; capQuality = 60; capInterval = 140;
            blackOn = false; capBounds = Rectangle.Empty; remoteScreenCount = 1;
            Ui(delegate
            {
                try { RmBlack.Set(false); } catch { }
                try { if (view != null && !view.IsDisposed) view.CloseQuiet(); } catch { }
                try { if (badge != null && !badge.IsDisposed) badge.CloseQuiet(); } catch { }
                view = null; badge = null;
                lock (frameLock) { if (frame != null) { frame.Dispose(); frame = null; } }
                if (!string.IsNullOrEmpty(reason)) Msg(peerUid, reason);
            });
        }

        public static void EndByUser()
        {
            if (Busy) SendMsg(9, new byte[0]);
            Stop(I18n.T("csRmAssistEnd"));
        }

        internal static void EndByUser(int gen)
        {
            if (gen == generation) EndByUser();
        }

        internal static int SessionGen { get { return generation; } }

        internal static void PaintFrame(Graphics g, Rectangle bounds, out Rectangle fit)
        {
            fit = bounds;
            lock (frameLock)
            {
                if (frame == null)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(28, 31, 38)))
                        g.FillRectangle(b, bounds);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(170, 176, 188)))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(I18n.T("csRmWaiting"), new Font("Microsoft YaHei", 10f), b, bounds, sf);
                    }
                    return;
                }
                double k = Math.Min(bounds.Width / (double)frame.Width, bounds.Height / (double)frame.Height);
                int w = (int)(frame.Width * k), h = (int)(frame.Height * k);
                fit = new Rectangle(bounds.X + (bounds.Width - w) / 2, bounds.Y + (bounds.Height - h) / 2, w, h);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(frame, fit);
            }
        }

        internal static int FrameW { get { return frameW; } }
        internal static int FrameH { get { return frameH; } }

        static void Msg(string uid, string text)
        {
            try { ChuanShu.NotifyRemote(uid, text); } catch { }
        }

        static void Ui(Action a)
        {
            Form f = ChuanShu.UiOwner;
            if (f != null && f.IsHandleCreated)
            {
                try { f.BeginInvoke((MethodInvoker)delegate { try { a(); } catch { } }); return; } catch { }
            }
            try { a(); } catch { }
        }
    }

    class RemoteCanvas : Panel
    {
        Rectangle fit;
        int gen;
        public RemoteCanvas(int sessionGen)
        {
            gen = sessionGen;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(24, 27, 33);
            TabStop = true;
            Cursor = Cursors.Cross;
            SetStyle(ControlStyles.Selectable, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            CsRemote.PaintFrame(e.Graphics, ClientRectangle, out fit);
        }
        Point Map(Point p)
        {
            if (fit.Width <= 0 || fit.Height <= 0) return Point.Empty;
            int x = (p.X - fit.X) * CsRemote.FrameW / Math.Max(1, fit.Width);
            int y = (p.Y - fit.Y) * CsRemote.FrameH / Math.Max(1, fit.Height);
            return new Point(Math.Max(0, Math.Min(CsRemote.FrameW - 1, x)),
                             Math.Max(0, Math.Min(CsRemote.FrameH - 1, y)));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = Map(e.Location);
            CsRemote.SendMouse(p.X, p.Y, 0, 0, gen);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            Point p = Map(e.Location);
            CsRemote.SendMouse(p.X, p.Y, e.Button == MouseButtons.Right ? 3 : 1, 0, gen);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Point p = Map(e.Location);
            CsRemote.SendMouse(p.X, p.Y, e.Button == MouseButtons.Right ? 4 : 2, 0, gen);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Point p = Map(e.Location);
            CsRemote.SendMouse(p.X, p.Y, 5, e.Delta, gen);
        }
    }

    class RemoteViewForm : Form
    {
        RemoteCanvas canvas;
        bool quiet;
        int gen;
        Label tipLabel;
        string baseTip = "";
        ComboBox screenBox, qualBox;
        bool suppressScreen;
        bool blackToggle;

        Button ToolBtn(string text, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.BackColor = Color.FromArgb(52, 58, 70); b.ForeColor = Color.White;
            b.FlatAppearance.BorderColor = Color.FromArgb(76, 84, 100);
            b.FlatAppearance.BorderSize = 1;
            b.Font = new Font("Microsoft YaHei", 8.5f);
            b.Size = new Size(Dpi.S(78), Dpi.S(26));
            b.Margin = new Padding(Dpi.S(4), 0, 0, 0);
            b.Click += onClick;
            return b;
        }

        public void SetScreens(string[] sizes)
        {
            if (screenBox == null || screenBox.IsDisposed) return;
            suppressScreen = true;
            try
            {
                int keep = Math.Max(0, screenBox.SelectedIndex);
                screenBox.Items.Clear();
                screenBox.Items.Add(I18n.T("csRmScreenAll"));
                for (int i = 0; i < sizes.Length; i++)
                    screenBox.Items.Add(I18n.F("csRmScreenN", i + 1) + (string.IsNullOrEmpty(sizes[i]) ? "" : " · " + sizes[i]));
                screenBox.SelectedIndex = Math.Min(keep, screenBox.Items.Count - 1);
            }
            catch { }
            suppressScreen = false;
        }

        public void SetStatus(string s)
        {
            if (tipLabel != null && !tipLabel.IsDisposed)
                tipLabel.Text = baseTip + (string.IsNullOrEmpty(s) ? "" : " · " + s);
        }

        public RemoteViewForm(string peer)
        {
            gen = CsRemote.SessionGen;
            Text = I18n.T("csRmWinTitle") + peer;
            Icon = Ui.AppIcon();
            Size = new Size(Dpi.S(1060), Dpi.S(700));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(24, 27, 33);
            Font = new Font("Microsoft YaHei", 9f);
            KeyPreview = true;
            Shown += delegate { CsUi.HideTitleIcon(this); };

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top; bar.Height = Dpi.S(44);
            bar.BackColor = Color.FromArgb(34, 38, 46);
            Label tip = new Label();
            baseTip = I18n.F("csRmWinTip", peer);
            tip.Text = baseTip;
            tip.ForeColor = Color.FromArgb(214, 219, 228);
            tip.AutoSize = true;
            tip.Location = new Point(Dpi.S(16), Dpi.S(13));
            bar.Controls.Add(tip);
            tipLabel = tip;
            Button end = new Button();
            end.Text = I18n.T("csRmEndCtl"); end.FlatStyle = FlatStyle.Flat; end.Cursor = Cursors.Hand;
            end.BackColor = FQ.Accent; end.ForeColor = Color.White;
            end.FlatAppearance.BorderSize = 0;
            end.Size = new Size(Dpi.S(88), Dpi.S(28));
            end.Location = new Point(bar.Width - end.Width - Dpi.S(12), Dpi.S(8));
            end.Click += delegate { CsRemote.EndByUser(gen); };
            bar.Controls.Add(end);
            bar.Resize += delegate { end.Location = new Point(bar.Width - end.Width - Dpi.S(12), Dpi.S(8)); };

            // 远程工具栏：画质档、屏幕、黑屏、剪贴板
            FlowLayoutPanel tbar = new FlowLayoutPanel();
            tbar.FlowDirection = FlowDirection.LeftToRight;
            tbar.WrapContents = false;
            tbar.AutoSize = true;
            tbar.Location = new Point(Dpi.S(330), Dpi.S(9));
            tbar.BackColor = Color.FromArgb(34, 38, 46);

            Label ql = new Label();
            ql.Text = I18n.T("csRmQuality"); ql.ForeColor = Color.FromArgb(190, 197, 210);
            ql.AutoSize = true; ql.Margin = new Padding(0, 6, Dpi.S(4), 0);
            qualBox = new ComboBox();
            qualBox.DropDownStyle = ComboBoxStyle.DropDownList;
            qualBox.Width = Dpi.S(70);
            qualBox.Items.Add(I18n.T("csRmQ0")); qualBox.Items.Add(I18n.T("csRmQ1")); qualBox.Items.Add(I18n.T("csRmQ2"));
            qualBox.SelectedIndex = 1;
            qualBox.SelectedIndexChanged += delegate { try { CsRemote.SetQuality(qualBox.SelectedIndex, gen); } catch { } };
            tbar.Controls.Add(ql);
            tbar.Controls.Add(qualBox);

            Label sl = new Label();
            sl.Text = I18n.T("csRmScreen"); sl.ForeColor = Color.FromArgb(190, 197, 210);
            sl.AutoSize = true; sl.Margin = new Padding(Dpi.S(8), 6, Dpi.S(4), 0);
            screenBox = new ComboBox();
            screenBox.DropDownStyle = ComboBoxStyle.DropDownList;
            screenBox.Width = Dpi.S(112);
            screenBox.Items.Add(I18n.T("csRmScreenAll"));
            screenBox.SelectedIndex = 0;
            screenBox.SelectedIndexChanged += delegate
            {
                if (suppressScreen) return;
                try { CsRemote.SetScreen(screenBox.SelectedIndex - 1, gen); } catch { }
            };
            tbar.Controls.Add(sl);
            tbar.Controls.Add(screenBox);

            tbar.Controls.Add(ToolBtn(I18n.T("csRmBlack"), delegate { blackToggle = !blackToggle; CsRemote.SetBlack(blackToggle, gen); }));
            tbar.Controls.Add(ToolBtn(I18n.T("csRmClipSend"), delegate { CsRemote.SendClipboard(gen); }));
            tbar.Controls.Add(ToolBtn(I18n.T("csRmClipGet"), delegate { CsRemote.RequestClipboard(gen); }));
            bar.Controls.Add(tbar);
            Controls.Add(bar);

            canvas = new RemoteCanvas(gen);
            canvas.Dock = DockStyle.Fill;
            Controls.Add(canvas);
            canvas.BringToFront();

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.None) return;
                CsRemote.SendKey(e.KeyValue, true, gen);
                e.Handled = true;
            };
            KeyUp += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.None) return;
                CsRemote.SendKey(e.KeyValue, false, gen);
                e.Handled = true;
            };
            Deactivate += delegate
            {
                // 焦点离开时松开修饰键，避免对面键盘“粘键”
                CsRemote.SendKey(16, false, gen);
                CsRemote.SendKey(17, false, gen);
                CsRemote.SendKey(18, false, gen);
            };
            FormClosing += delegate { if (!quiet) CsRemote.EndByUser(gen); };
        }
        public void InvalidateCanvas() { if (!IsDisposed) canvas.Invalidate(); }
        public void CloseQuiet() { quiet = true; Close(); }
    }

    // 被控端黑屏遮罩：控制端仍能看到画面（优先 WDA_EXCLUDEFROMCAPTURE，不支持时抓屏瞬间隐藏）
    class RmBlack : Form
    {
        public static bool CaptureExcluded = false;
        static RmBlack inst;
        [DllImport("user32.dll")]
        static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

        public RmBlack()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            BackColor = Color.Black;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { CaptureExcluded = SetWindowDisplayAffinity(Handle, 0x11); } catch { CaptureExcluded = false; }
        }
        public static void Set(bool on)
        {
            if (on)
            {
                if (inst != null && !inst.IsDisposed) { inst.Bounds = SystemInformation.VirtualScreen; inst.Show(); return; }
                inst = new RmBlack();
                inst.Show();
            }
            else
            {
                if (inst != null) { try { inst.Close(); } catch { } inst = null; }
                CaptureExcluded = false;
            }
        }
        public static void SetVisible(bool v)
        {
            RmBlack b = inst;
            if (b == null || b.IsDisposed) return;
            try
            {
                if (b.InvokeRequired)
                    b.Invoke((MethodInvoker)delegate { try { if (v) b.Show(); else b.Hide(); } catch { } });
                else { if (v) b.Show(); else b.Hide(); }
            }
            catch { }
        }
    }

    // 远程请求确认框：倒计时自动拒绝、默认按钮为「拒绝」、置顶显示，降低误点同意风险

    class RmConsentForm : Form

    {

        public bool Allowed = false;

        int remain = 20;

        Label count;

        System.Windows.Forms.Timer timer;

        bool en = AppData.Lang == "en";



        public RmConsentForm(string text, string title, bool warning)

        {

            // 面板内 head 已显示标题，标题栏只保留 logo
            Text = "";

            Icon = Ui.AppIcon();

            AutoScaleMode = AutoScaleMode.None;

            FormBorderStyle = FormBorderStyle.FixedDialog;

            MaximizeBox = false; MinimizeBox = false;

            ShowInTaskbar = true;

            TopMost = true;

            StartPosition = FormStartPosition.CenterScreen;

            Font = new Font("Microsoft YaHei", 9.5f);

            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);

            ClientSize = new Size(Dpi.S(440), Dpi.S(268));



            Label head = new Label();

            head.Text = title;

            head.Font = new Font("Microsoft YaHei", 11.5f, FontStyle.Bold);

            head.ForeColor = warning ? Color.FromArgb(214, 110, 40) : Theme.Text;

            head.SetBounds(Dpi.S(20), Dpi.S(16), Dpi.S(400), Dpi.S(26));

            Controls.Add(head);



            Label body = new Label();

            body.Text = text;

            body.ForeColor = Theme.Text;

            body.SetBounds(Dpi.S(20), Dpi.S(50), Dpi.S(400), Dpi.S(132));

            Controls.Add(body);



            count = new Label();

            count.ForeColor = Theme.Hint;

            count.TextAlign = ContentAlignment.MiddleLeft;

            count.SetBounds(Dpi.S(20), Dpi.S(186), Dpi.S(230), Dpi.S(24));

            Controls.Add(count);



            Button no = Ui.ModernButton(en ? "Reject" : "拒绝", true);

            no.SetBounds(ClientSize.Width - Dpi.S(210), Dpi.S(212), Dpi.S(92), Dpi.S(36));

            no.Click += delegate { Allowed = false; Close(); };

            Controls.Add(no);



            Button yes = Ui.ModernButton(en ? "Allow" : "同意", false);

            yes.SetBounds(ClientSize.Width - Dpi.S(110), Dpi.S(212), Dpi.S(92), Dpi.S(36));

            yes.Click += delegate { Allowed = true; Close(); };

            Controls.Add(yes);



            AcceptButton = no;

            CancelButton = no;

            FormClosed += delegate { try { timer.Stop(); timer.Dispose(); } catch { } };



            UpdateCount();

            timer = new System.Windows.Forms.Timer();

            timer.Interval = 500;

            timer.Tick += delegate

            {

                remain = Math.Max(0, remain - 1);

                UpdateCount();

                if (remain <= 0) { Allowed = false; Close(); }

            };

            timer.Start();

        }



        void UpdateCount()

        {

            count.Text = en ? ("Auto-reject in " + remain + " s if no action")

                            : ("若 " + remain + " 秒内未操作将自动拒绝");

        }

    }



    class RemoteBadgeForm : Form
    {
        bool quiet;
        int gen;
        public RemoteBadgeForm(string peer)
        {
            gen = CsRemote.SessionGen;
            Text = I18n.T("csRmBadgeTitle");
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(Dpi.S(380), Dpi.S(128));
            BackColor = Color.FromArgb(34, 38, 46);
            ForeColor = Color.White;
            Font = new Font("Microsoft YaHei", 9f);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Dpi.S(16), wa.Bottom - Height - Dpi.S(16));
            Shown += delegate { CsUi.HideTitleIcon(this); };

            Label l = new Label();
            l.Text = I18n.F("csRmBadgeLine", peer);
            l.ForeColor = Color.White; l.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            l.AutoSize = true; l.Location = new Point(Dpi.S(16), Dpi.S(16));
            Controls.Add(l);
            Label sub = new Label();
            sub.Text = I18n.T("csRmBadgeSub");
            sub.ForeColor = Color.FromArgb(170, 176, 188);
            sub.AutoSize = true; sub.Location = new Point(Dpi.S(16), Dpi.S(44));
            Controls.Add(sub);
            Button stop = new Button();
            stop.Text = I18n.T("csRmDisconnect"); stop.FlatStyle = FlatStyle.Flat; stop.Cursor = Cursors.Hand;
            stop.BackColor = Color.FromArgb(204, 68, 68); stop.ForeColor = Color.White;
            stop.FlatAppearance.BorderSize = 0;
            stop.Size = new Size(Dpi.S(108), Dpi.S(30));
            stop.Location = new Point(Dpi.S(16), Dpi.S(78));
            stop.Click += delegate { CsRemote.EndByUser(gen); };
            Controls.Add(stop);
            FormClosing += delegate { if (!quiet) CsRemote.EndByUser(gen); };
        }
        public void CloseQuiet() { quiet = true; Close(); }
    }

    // QQ 式发起群聊：左侧按最近/好友分组勾选，右侧已选列表
    class CsGroupPicker : Form
    {
        public List<string> Selected = new List<string>();
        TreeView tree;
        ListBox chosen;
        Label cap;
        TextBox search;
        bool syncing;
        string preselect;
        bool sendMode;

        class PickItem
        {
            public string Uid;
            public string Name;
            public override string ToString() { return Name; }
        }

        public CsGroupPicker(string preselected, bool forSend)
        {
            preselect = preselected;
            sendMode = forSend;
            if (!string.IsNullOrEmpty(preselect)) Selected.Add(preselect);
            Text = sendMode ? I18n.T("csShellSend") : I18n.T("csStartGroup");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Dpi.S(660), Dpi.S(500));
            BackColor = FQ.Body;
            ForeColor = FQ.Text;
            Font = new Font("Microsoft YaHei", 9f);
            Shown += delegate { CsUi.HideTitleIcon(this); };

            Label leftCap = new Label();
            leftCap.Text = I18n.T("csPickContacts"); leftCap.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            leftCap.ForeColor = FQ.Text; leftCap.AutoSize = true; leftCap.Location = new Point(Dpi.S(16), Dpi.S(14));
            Controls.Add(leftCap);
            Label hint = new Label();
            hint.Text = sendMode ? I18n.T("csPickSendHint") : I18n.T("csPickGroupHint"); hint.ForeColor = FQ.Hint; hint.AutoSize = true;
            hint.Location = new Point(Dpi.S(16), Dpi.S(38));
            Controls.Add(hint);

            search = new TextBox();
            search.BorderStyle = BorderStyle.FixedSingle;
            search.BackColor = Color.FromArgb(246, 247, 250);
            search.ForeColor = FQ.Text;
            search.SetBounds(Dpi.S(16), Dpi.S(62), Dpi.S(300), Dpi.S(26));
            search.TextChanged += delegate { BuildTree(); };
            Controls.Add(search);
            Label searchHint = new Label();
            searchHint.Text = I18n.T("csPickSearch");
            searchHint.ForeColor = FQ.Hint;
            searchHint.BackColor = Color.FromArgb(246, 247, 250);
            searchHint.AutoSize = true;
            searchHint.Location = new Point(Dpi.S(22), Dpi.S(68));
            searchHint.Cursor = Cursors.IBeam;
            searchHint.Click += delegate { search.Focus(); };
            Controls.Add(searchHint);
            searchHint.BringToFront();
            search.TextChanged += delegate { searchHint.Visible = search.Text.Length == 0; };
            search.GotFocus += delegate { searchHint.Visible = search.Text.Length == 0; };
            search.LostFocus += delegate { searchHint.Visible = search.Text.Length == 0; };

            tree = new TreeView();
            tree.SetBounds(Dpi.S(16), Dpi.S(98), Dpi.S(300), Dpi.S(340));
            tree.CheckBoxes = true;
            tree.FullRowSelect = true;
            tree.HideSelection = false;
            tree.ShowLines = false;
            tree.ShowPlusMinus = true;
            tree.BorderStyle = BorderStyle.FixedSingle;
            tree.BackColor = Color.White;
            tree.ForeColor = FQ.Text;
            tree.AfterCheck += delegate(object s, TreeViewEventArgs e)
            {
                if (syncing || e.Node == null) return;
                if (e.Node.Tag == null)
                {
                    // 分组节点：全选/全不选
                    syncing = true;
                    foreach (TreeNode ch in e.Node.Nodes)
                    {
                        ch.Checked = e.Node.Checked;
                        string cuid = (string)ch.Tag;
                        if (e.Node.Checked) { if (!Selected.Contains(cuid)) Selected.Add(cuid); }
                        else Selected.Remove(cuid);
                    }
                    syncing = false;
                    RefreshChosen();
                    return;
                }
                string uid = (string)e.Node.Tag;
                if (e.Node.Checked) { if (!Selected.Contains(uid)) Selected.Add(uid); }
                else Selected.Remove(uid);
                if (e.Node.Parent != null)
                {
                    bool all = e.Node.Parent.Nodes.Count > 0;
                    foreach (TreeNode ch in e.Node.Parent.Nodes) if (!ch.Checked) { all = false; break; }
                    syncing = true;
                    e.Node.Parent.Checked = all;
                    syncing = false;
                }
                RefreshChosen();
            };
            Controls.Add(tree);

            Label rightCap = new Label();
            rightCap.Text = I18n.T("csPickChosen"); rightCap.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            rightCap.ForeColor = FQ.Text; rightCap.AutoSize = true;
            rightCap.Location = new Point(Dpi.S(340), Dpi.S(14));
            Controls.Add(rightCap);
            cap = new Label();
            cap.Text = I18n.F("csPickCount", 0); cap.ForeColor = FQ.Hint; cap.AutoSize = true;
            cap.Location = new Point(Dpi.S(340) + rightCap.Width + Dpi.S(8), Dpi.S(20));
            Controls.Add(cap);

            chosen = new ListBox();
            chosen.SetBounds(Dpi.S(340), Dpi.S(42), Dpi.S(304), Dpi.S(352));
            chosen.BorderStyle = BorderStyle.FixedSingle;
            chosen.BackColor = Color.FromArgb(249, 250, 252);
            chosen.ForeColor = FQ.Text;
            chosen.Font = new Font("Microsoft YaHei", 9.5f);
            chosen.DoubleClick += delegate
            {
                if (chosen.SelectedIndex < 0) return;
                PickItem it = chosen.SelectedItem as PickItem;
                if (it == null) return;
                Selected.Remove(it.Uid);
                BuildTree();
                RefreshChosen();
            };
            Controls.Add(chosen);
            Label chosenHint = new Label();
            chosenHint.Text = I18n.T("csPickRemoveHint");
            chosenHint.ForeColor = FQ.Hint;
            chosenHint.AutoSize = true;
            chosenHint.Location = new Point(Dpi.S(340), Dpi.S(398));
            Controls.Add(chosenHint);

            Button cancel = Ui.ModernButton(I18n.T("dmCancel"), false);
            cancel.SetBounds(Dpi.S(440), Dpi.S(444), Dpi.S(96), Dpi.S(34));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Button ok = Ui.ModernButton(sendMode ? I18n.T("csBtnSend") : I18n.T("csBtnOk"), true);
            ok.SetBounds(Dpi.S(548), Dpi.S(444), Dpi.S(96), Dpi.S(34));
            ok.Click += delegate
            {
                if (Selected.Count == 0) { MsgBox.Show(this, I18n.T("csPickAtLeast"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                DialogResult = DialogResult.OK; Close();
            };
            Controls.Add(cancel); Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;

            BuildTree();
            RefreshChosen();
        }

        void BuildTree()
        {
            if (tree == null) return;
            string filter = search.Text.Trim();
            syncing = true;
            tree.BeginUpdate();
            tree.Nodes.Clear();
            TreeNode recent = new TreeNode(I18n.T("csRecentChats"));
            TreeNode friends = new TreeNode(I18n.T("csMyFriends"));
            HashSet<string> seen = new HashSet<string>();
            lock (CsStore.Peers)
            {
                foreach (string conv in CsStore.Recent)
                {
                    if (conv.StartsWith("g_") || conv == "self" || seen.Contains(conv)) continue;
                    CsPeer p;
                    if (!CsStore.Peers.TryGetValue(conv, out p)) continue;
                    if (filter.Length > 0 && p.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    recent.Nodes.Add(PeerNode(p));
                    seen.Add(conv);
                }
                List<CsPeer> all = new List<CsPeer>(CsStore.Peers.Values);
                all.Sort(delegate(CsPeer a, CsPeer b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
                foreach (CsPeer p in all)
                {
                    if (p.Uid == CsNet.Uid() || CsStore.IsBlocked(p.Uid)) continue;
                    if (filter.Length > 0 && (p.Name ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    friends.Nodes.Add(PeerNode(p));
                }
            }
            if (recent.Nodes.Count > 0) tree.Nodes.Add(recent);
            tree.Nodes.Add(friends);
            friends.Expand();
            if (recent.Nodes.Count > 0) recent.Expand();
            foreach (TreeNode root in tree.Nodes)
            {
                bool all = root.Nodes.Count > 0;
                foreach (TreeNode ch in root.Nodes) if (!ch.Checked) { all = false; break; }
                root.Checked = all;
            }
            tree.EndUpdate();
            syncing = false;
        }

        TreeNode PeerNode(CsPeer p)
        {
            string nm = string.IsNullOrEmpty(p.Name) ? p.Uid : p.Name;
            if (!CsUi.IsOnline(p.Status)) nm += I18n.T("csOfflineSuffix");
            TreeNode n = new TreeNode(nm);
            n.Tag = p.Uid;
            n.Checked = Selected.Contains(p.Uid);
            return n;
        }

        void RefreshChosen()
        {
            chosen.Items.Clear();
            foreach (string uid in Selected)
            {
                CsPeer p = null;
                lock (CsStore.Peers) { CsStore.Peers.TryGetValue(uid, out p); }
                PickItem it = new PickItem();
                it.Uid = uid; it.Name = p != null ? p.Name : uid;
                chosen.Items.Add(it);
            }
            cap.Text = I18n.F("csPickCount", Selected.Count);
        }
    }

    // 头像选择器：36 款三十六计人物（内嵌精灵图）+ 自定义图片上传 + 恢复默认
    // 后续新增头像套系时，在这里加分页即可（现在只有三十六计一组，不显示页签）
    class AvatarPickerForm : Form
    {
        List<Panel> tiles = new List<Panel>();
        Panel host, grid;
        ThinScrollBar avBar;
        Label sub;
        ToolTip tip = new ToolTip();
        int Cols = 5;

        public AvatarPickerForm()
        {
            // 面板内已有大标题，标题栏只保留 logo
            Text = "";
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(Dpi.S(560), Dpi.S(620));
            BackColor = FQ.Card; ForeColor = FQ.Text;
            Font = new Font("Microsoft YaHei", 9.5f);
            DoubleBuffered = true;
            BuildUi();
        }

        void BuildUi()
        {
            Label title = new Label();
            title.Text = I18n.T("csAvatarTitle");
            title.Font = new Font("Microsoft YaHei", 13f, FontStyle.Bold);
            title.ForeColor = FQ.Text;
            title.SetBounds(Dpi.S(24), Dpi.S(12), Dpi.S(200), Dpi.S(26));
            Controls.Add(title);

            sub = new Label();
            sub.Text = I18n.T("csAvatarSub");
            sub.Font = new Font("Microsoft YaHei", 8.5f);
            sub.ForeColor = FQ.Hint;
            sub.SetBounds(Dpi.S(24), Dpi.S(42), Dpi.S(500), Dpi.S(18));
            Controls.Add(sub);

            host = new Panel();
            host.SetBounds(Dpi.S(24), Dpi.S(70), Dpi.S(512), Dpi.S(466));
            host.BackColor = FQ.Card;
            host.AutoScroll = false;
            Controls.Add(host);

            grid = new Panel();
            grid.BackColor = FQ.Card;
            host.Controls.Add(grid);

            avBar = new ThinScrollBar();
            avBar.SetBounds(host.Width - Dpi.S(16), Dpi.S(4), Dpi.S(16), host.Height - Dpi.S(8));
            avBar.Visible = false;
            avBar.ValueChanged += delegate { if (grid != null) grid.Top = -avBar.Value; };
            host.Controls.Add(avBar);
            avBar.BringToFront();
            MouseEventHandler avWheel = delegate(object s0, MouseEventArgs e0)
            {
                if (avBar.MaxValue <= 0) return;
                int step = Math.Max(Dpi.S(30), Dpi.S(104));
                avBar.Value = avBar.Value + (e0.Delta > 0 ? -step : step);
            };
            host.MouseWheel += avWheel;
            grid.MouseWheel += avWheel;

            Button upload = PickerBtn(I18n.T("csAvatarUpload"), Dpi.S(24), Dpi.S(110), Dpi.S(556));
            upload.Click += delegate { UploadCustom(); };
            Controls.Add(upload);
            Button reset = PickerBtn(I18n.T("csAvatarReset"), Dpi.S(142), Dpi.S(110), Dpi.S(556));
            reset.Click += delegate
            {
                AppData.CsAvatar = ""; AppData.CsAvatarKey = "default";
                Done();
            };
            Controls.Add(reset);
            Button cancel = PickerBtn(I18n.T("csBtnCancel"), Dpi.S(436), Dpi.S(100), Dpi.S(556));
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;
            FillGrid();
        }

        void FillGrid()
        {
            foreach (Panel t in tiles)
                foreach (Control c in t.Controls)
                {
                    PictureBox p = c as PictureBox;
                    if (p != null && p.Image != null) { p.Image.Dispose(); p.Image = null; }
                }
            tiles.Clear();
            grid.Controls.Clear();

            int w = Dpi.S(92), h = Dpi.S(104), gap = Dpi.S(8), av = Dpi.S(56);
            int titleH = Dpi.S(30);
            string sel = AppData.CsAvatarKey == null ? "" : AppData.CsAvatarKey;
            int y = 0;

            // 顺序：系统头像 → 生肖 → 星座 → 三十六计
            y = AddGroupTitle(I18n.T("csAvatarGroupSys"), y);
            y = AddTiles("sys", SysArt.Names.Length, y, w, h, gap, av, sel);

            y += Dpi.S(6);
            y = AddGroupTitle(I18n.T("csAvatarGroupZod"), y);
            y = AddTiles("zod", ZodiacArt.Chars.Length, y, w, h, gap, av, sel);

            y += Dpi.S(6);
            y = AddGroupTitle(I18n.T("csAvatarGroupCon"), y);
            y = AddTiles("con", ConstArt.Names.Length, y, w, h, gap, av, sel);

            y += Dpi.S(6);
            y = AddGroupTitle(I18n.T("csAvatarGroupSgj"), y);
            y = AddTiles("sgj", SgjArt.Names.Length, y, w, h, gap, av, sel);

            grid.SetBounds(0, 0, Cols * (w + gap) - gap, y);
            grid.Top = 0;
            avBar.SetBounds(host.Width - Dpi.S(16), Dpi.S(4), Dpi.S(16), host.Height - Dpi.S(8));
            avBar.LargeChange = Math.Max(1, host.Height);
            avBar.Maximum = Math.Max(1, y - 1);
            avBar.SetValueSilent(0);
            avBar.Visible = y > host.Height;
        }

        // 渲染一组头像瓦片，返回新的 y 游标。group: sys / zod / con / sgj
        int AddTiles(string group, int count, int startY, int w, int h, int gap, int av, string sel)
        {
            for (int i = 0; i < count; i++)
            {
                int idx = i;
                string key, nmText, tipText;
                Bitmap img;
                if (group == "sgj") { key = SgjArt.KeyOf(idx); nmText = SgjArt.Label(idx); img = SgjArt.Get(idx, av); tipText = I18n.F("csAvatarTip", idx + 1, nmText); }
                else if (group == "zod") { key = ZodiacArt.KeyOf(idx); nmText = ZodiacArt.Label(idx); img = ZodiacArt.Get(idx, av); tipText = nmText; }
                else if (group == "con") { key = ConstArt.KeyOf(idx); nmText = ConstArt.Label(idx); img = ConstArt.Get(idx, av); tipText = nmText; }
                else { key = SysArt.KeyOf(idx); nmText = SysArt.Label(idx); img = SysArt.Get(idx, av); tipText = I18n.F("csAvatarTipSys", nmText); }
                bool picked = key == sel;
                bool hot = false;

                Panel tile = new Panel();
                tile.SetBounds((i % Cols) * (w + gap), startY + (i / Cols) * (h + gap), w, h);
                tile.BackColor = Color.Transparent;
                tile.Cursor = Cursors.Hand;
                tile.Paint += delegate(object s, PaintEventArgs e)
                {
                    Graphics g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Rectangle r = new Rectangle(1, 1, tile.Width - 3, tile.Height - 3);
                    using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(10)))
                    {
                        using (SolidBrush b = new SolidBrush(hot ? FQ.Highlight : FQ.Card)) g.FillPath(b, p);
                        using (Pen pen = new Pen(picked ? FQ.Accent : (hot ? FQ.Accent : FQ.Border), picked ? 2f : 1f)) g.DrawPath(pen, p);
                    }
                };
                tile.MouseEnter += delegate { hot = true; tile.Invalidate(); };
                tile.MouseLeave += delegate { hot = false; tile.Invalidate(); };

                PictureBox pic = new PictureBox();
                pic.SetBounds((w - av) / 2, Dpi.S(6), av, av);
                pic.BackColor = Color.Transparent;
                pic.Image = img;
                pic.Cursor = Cursors.Hand;
                tile.Controls.Add(pic);

                Label nm = new Label();
                nm.Text = nmText;
                nm.Font = new Font("Microsoft YaHei", AppData.Lang == "en" ? 7.4f : 8.3f);
                nm.ForeColor = picked ? FQ.Accent : FQ.Text;
                nm.TextAlign = ContentAlignment.MiddleCenter;
                nm.SetBounds(0, Dpi.S(64), w, Dpi.S(18));
                nm.Cursor = Cursors.Hand;
                tile.Controls.Add(nm);

                EventHandler pick = delegate { ApplyPick(key); };
                tile.Click += pick; pic.Click += pick; nm.Click += pick;
                tip.SetToolTip(pic, tipText);
                grid.Controls.Add(tile);
                tiles.Add(tile);
            }
            int rows = (count + Cols - 1) / Cols;
            return startY + rows * (h + gap);
        }

        int AddGroupTitle(string text, int y)
        {
            Label lab = new Label();
            lab.Text = text;
            lab.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            lab.ForeColor = FQ.Accent;
            lab.TextAlign = ContentAlignment.MiddleLeft;
            lab.SetBounds(Dpi.S(2), y, Cols * Dpi.S(100), Dpi.S(26));
            grid.Controls.Add(lab);
            return y + Dpi.S(30);
        }

        Button PickerBtn(string text, int x, int w, int y)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.FlatAppearance.BorderColor = FQ.Border; b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = FQ.Highlight;
            b.BackColor = FQ.Card; b.ForeColor = FQ.Text;
            b.Font = new Font("Microsoft YaHei", 9f);
            b.SetBounds(x, y, w, Dpi.S(32));
            return b;
        }

        void ApplyPick(string key)
        {
            AppData.CsAvatarKey = key;
            AppData.CsAvatar = "";
            Done();
        }

        void UploadCustom()
        {
            using (OpenFileDialog of = new OpenFileDialog())
            {
                of.Filter = I18n.T("csImgFilter2");
                of.Title = I18n.T("csAvatarTitle");
                if (of.ShowDialog(this) != DialogResult.OK) return;
                using (AvatarCropForm crop = new AvatarCropForm(of.FileName))
                {
                    if (crop.ShowDialog(this) != DialogResult.OK || crop.Result == null) return;
                    string path = AppData.StoreAvatar(crop.Result);
                    if (string.IsNullOrEmpty(path))
                    {
                        MsgBox.Show(this, I18n.T("csAvatarFail"), I18n.T("csChangeAvatar"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    AppData.CsAvatar = path;
                    AppData.CsAvatarKey = "default";
                    Done();
                }
            }
        }

        void Done()
        {
            AppData.SaveSettings();
            try { CsService.Reannounce(); } catch { }   // 立即广播新头像，好友侧无需重登
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { tip.Dispose(); } catch { }
                foreach (Panel t in tiles)
                    foreach (Control c in t.Controls)
                    {
                        PictureBox p = c as PictureBox;
                        if (p != null && p.Image != null) { p.Image.Dispose(); p.Image = null; }
                    }
            }
            base.Dispose(disposing);
        }
    }

    // 联系方式单元格：与「兼容与高级设置 · 个人资料」共用同一组 AppData 字段
    // 有值显示文字（点击就地编辑，Enter 保存 / Esc 取消 / 失焦自动保存）；未设置直接显示输入框
    class CsContactCell : Panel
    {
        internal string key;
        internal Label cap, val;
        internal TextBox box;
        bool hint, editing, busy;
        ToolTip tip;

        public CsContactCell(string fieldKey, string caption)
        {
            key = fieldKey;
            SetStyle(ControlStyles.Selectable, true);
            SetBounds(0, 0, Dpi.S(166), Dpi.S(42));
            BackColor = Color.Transparent;

            cap = new Label();
            cap.Text = caption;
            cap.ForeColor = FQ.Hint;
            cap.Font = new Font("Microsoft YaHei", 8f);
            cap.SetBounds(0, 0, Dpi.S(166), Dpi.S(15));
            Controls.Add(cap);

            val = new Label();
            val.ForeColor = FQ.Text;
            val.Font = new Font("Microsoft YaHei", 9f);
            val.SetBounds(0, Dpi.S(16), Dpi.S(166), Dpi.S(22));
            val.AutoEllipsis = true;
            val.Cursor = Cursors.Hand;
            Font n = val.Font;
            Font h = new Font(n, n.Style | FontStyle.Underline);
            val.MouseEnter += delegate { val.Font = h; };
            val.MouseLeave += delegate { val.Font = n; };
            val.Click += delegate { BeginEdit(); };
            Controls.Add(val);

            box = new TextBox();
            box.BorderStyle = BorderStyle.FixedSingle;
            box.BackColor = FQ.White;
            box.ForeColor = FQ.Text;
            box.Font = new Font("Microsoft YaHei", 9f);
            box.MaxLength = 80;
            box.SetBounds(0, Dpi.S(16), Dpi.S(166), Dpi.S(23));
            box.GotFocus += delegate { if (hint) { hint = false; box.Text = ""; box.ForeColor = FQ.Text; } };
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Commit(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Cancel(); }
            };
            box.Leave += delegate
            {
                if (busy || IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke(new MethodInvoker(Commit)); } catch { }
            };
            Controls.Add(box);

            tip = new ToolTip();
            Sync();
        }

        internal static string Get(string k)
        {
            switch (k)
            {
                case "email": return AppData.CsEmail ?? "";
                case "mobile": return AppData.CsMobile ?? "";
                case "office": return AppData.CsOfficeTel ?? "";
                case "home": return AppData.CsHomeTel ?? "";
                case "qq": return AppData.CsOther ?? "";
                case "addr": return AppData.CsAddress ?? "";
            }
            return "";
        }

        internal static void Set(string k, string v)
        {
            if (k == "email") AppData.CsEmail = v;
            else if (k == "mobile") AppData.CsMobile = v;
            else if (k == "office") AppData.CsOfficeTel = v;
            else if (k == "home") AppData.CsHomeTel = v;
            else if (k == "qq") AppData.CsOther = v;
            else if (k == "addr") AppData.CsAddress = v;
        }

        // 依据当前值决定「文字」还是「输入框」；正在输入时外部同步不打断
        public void Sync()
        {
            if (IsDisposed || box == null || box.IsDisposed) return;
            if (box.Focused) return;
            string s = Get(key).Trim();
            editing = false;
            if (s.Length == 0)
            {
                val.Visible = false;
                box.Visible = true;
                box.Text = I18n.T("csContactEmpty");
                box.ForeColor = FQ.Hint;
                hint = true;
                tip.SetToolTip(box, I18n.T("csContactTip"));
            }
            else
            {
                box.Visible = false;
                val.Visible = true;
                val.Text = s;
                hint = false;
                tip.SetToolTip(val, s + "\n" + I18n.T("csContactTip"));
            }
        }

        void BeginEdit()
        {
            if (editing) { box.Focus(); return; }
            editing = true;
            string s = Get(key);
            val.Visible = false;
            box.Visible = true;
            hint = false;
            box.Text = s;
            box.ForeColor = FQ.Text;
            box.Focus();
            box.SelectAll();
        }

        void DropFocus()
        {
            if (box == null || box.IsDisposed || !box.Focused) return;
            busy = true;
            try { Focus(); } catch { }
            busy = false;
        }

        void Commit()
        {
            if (IsDisposed || box == null || box.IsDisposed) return;
            string s = hint ? "" : box.Text.Trim();
            if (s.Length > 80) s = s.Substring(0, 80);
            DropFocus();
            editing = false;
            if (s != Get(key))
            {
                Set(key, s);
                AppData.SaveSettings();
                try { CsService.Reannounce(); } catch { }
                try { CsIpmsg.ReannounceInfo(); } catch { }
                ChuanShu.SyncSettingsContacts();
            }
            Sync();
        }

        void Cancel()
        {
            DropFocus();
            editing = false;
            Sync();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && tip != null) { try { tip.Dispose(); } catch { } tip = null; }
            base.Dispose(disposing);
        }
    }

    // QQ 式“我的资料”弹窗：展示昵称/头像/签名/等级/状态/联系方式，资料字段可直接修改
    // 个人形象选择（男 / 女）：资料弹窗与偏好设置共用，点一下即保存
    // 个人形象：直接展示形象图片供点选（男 / 女 / 自定义）
// 传书九宫格「更多功能 / 管理侧栏」——QQ 式圆角卡片面板
class RailMoreForm : Form
{
    CsMainForm owner;
    bool manage;
    Dictionary<string, bool> pending = new Dictionary<string, bool>();
    string[] ids = { "todo", "weather", "music", "notes", "search", "box" };
    string[] icons = { "📅", "⛅", "🎵", "📝", "🔍", "🧰" };
    string[] labels;
    Rectangle[] cardRects;
    Rectangle rManage, rClose, rOk, rCancel;
    int hot = -2;

    public RailMoreForm(CsMainForm o)
    {
        owner = o;
        manage = false;
        bool en = AppData.Lang == "en";
        labels = en ? new string[] { "To-do", "Weather", "Music", "Notes", "Search", "Box" }
                    : new string[] { "待办", "天气", "音乐", "便签", "搜索", "宝盒" };
        for (int i = 0; i < ids.Length; i++) pending[ids[i]] = Pinned(ids[i]);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(251, 249, 243);
        Font = new Font("Microsoft YaHei", 9f);
        ClientSize = new Size(Dpi.S(300), Dpi.S(300));
        Location = new Point(owner.Left + Dpi.S(50), owner.Top + Dpi.S(90));
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
        Paint += OnPaint;
        MouseMove += delegate(object s, MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hot) { hot = h; Invalidate(); }
            Cursor = (h == -1 || h == -3 || h == -4 || h == -5 || h >= 0) ? Cursors.Hand : Cursors.Default;
        };
        MouseLeave += delegate { if (hot != -2) { hot = -2; Invalidate(); } };
        MouseDown += delegate(object s, MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h == -3) { Close(); return; }
            if (h == -1) { manage = !manage; Invalidate(); return; }
            if (manage)
            {
                if (h == -4) { foreach (KeyValuePair<string, bool> kv in pending) owner.SetFeaturePinned(kv.Key, kv.Value); Close(); return; }
                if (h == -5) { Close(); return; }
                if (h >= 0) { pending[ids[h]] = !pending[ids[h]]; Invalidate(); return; }
            }
            else if (h >= 0) { OpenFeature(ids[h]); return; }
            Chrome.Drag(this);
        };
    }

    bool Pinned(string id)
    {
        switch (id)
        {
            case "todo": return AppData.EventsEnabled;
            case "weather": return AppData.ShowWeather;
            case "music": return AppData.MusicEnabled;
            case "notes": return AppData.RailNotes;
            case "search": return AppData.RailSearch;
            case "box": return AppData.BoxEnabled;
        }
        return false;
    }

    void OpenFeature(string id)
    {
        try
        {
            switch (id)
            {
                case "todo": if (TrayApp.Current != null) TrayApp.Current.OpenCalendar(); break;
                case "weather": Weather.Open(); break;
                case "music": if (TrayApp.Current != null) TrayApp.Current.OpenMusic(); break;
                case "notes": Notes.ShowHub(); break;
                case "search": if (TrayApp.Current != null) TrayApp.Current.Search(); break;
                case "box": if (TrayApp.Current != null) TrayApp.Current.OpenBox(); break;
            }
        }
        catch { }
        Close();
    }

    void Layout()
    {
        cardRects = new Rectangle[ids.Length];
        int cols = 3, pad = Dpi.S(16), gap = Dpi.S(10);
        int cw = (ClientSize.Width - pad * 2 - gap * (cols - 1)) / cols;
        int ch = Dpi.S(74), top = Dpi.S(56);
        for (int i = 0; i < ids.Length; i++)
        {
            int col = i % cols, row = i / cols;
            cardRects[i] = new Rectangle(pad + col * (cw + gap), top + row * (ch + gap), cw, ch);
        }
        rManage = new Rectangle(ClientSize.Width - Dpi.S(80), Dpi.S(14), Dpi.S(66), Dpi.S(24));
        rClose = new Rectangle(ClientSize.Width - Dpi.S(30), Dpi.S(12), Dpi.S(22), Dpi.S(22));
        int footY = ClientSize.Height - Dpi.S(44);
        rOk = new Rectangle(ClientSize.Width / 2 - Dpi.S(110), footY, Dpi.S(100), Dpi.S(30));
        rCancel = new Rectangle(ClientSize.Width / 2 + Dpi.S(10), footY, Dpi.S(100), Dpi.S(30));
    }

    int Hit(Point p)
    {
        Layout();
        if (rClose.Contains(p)) return -3;
        if (rManage.Contains(p)) return -1;
        if (manage) { if (rOk.Contains(p)) return -4; if (rCancel.Contains(p)) return -5; }
        for (int i = 0; i < cardRects.Length; i++) if (cardRects[i].Contains(p)) return i;
        return -2;
    }

    void OnPaint(object s, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        Layout();
        using (GraphicsPath rp = BubblePanel.RoundRect(new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1), Dpi.S(14)))
        {
            Region old = g.Clip;
            g.Clip = new Region(rp);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(251, 249, 243))) g.FillRectangle(b, ClientRectangle);
            g.Clip = old;
            using (Pen pen = new Pen(Color.FromArgb(230, 223, 206))) g.DrawPath(pen, rp);
        }

        bool en = AppData.Lang == "en";
        using (Font ft = new Font("Microsoft YaHei", 13f, FontStyle.Bold))
        using (SolidBrush tb = new SolidBrush(Color.FromArgb(52, 42, 36)))
            g.DrawString(manage ? (en ? "Manage sidebar" : "管理侧栏功能") : (en ? "More" : "更多功能"), ft, tb, Dpi.S(16), Dpi.S(14));
        using (Font fh = new Font("Microsoft YaHei", 9.5f))
        using (SolidBrush hb = new SolidBrush(hot == -1 ? FQ.Accent : Color.FromArgb(120, 108, 92)))
            g.DrawString(manage ? (en ? "Back" : "返回") : (en ? "Manage" : "管理"), fh, hb, rManage.X, rManage.Y + Dpi.S(3));
        using (Font fx = new Font("Microsoft YaHei", 12f))
        using (SolidBrush xb = new SolidBrush(hot == -3 ? FQ.Accent : Color.FromArgb(150, 140, 120)))
            g.DrawString("✕", fx, xb, rClose.X, rClose.Y);

        for (int i = 0; i < ids.Length; i++)
        {
            Rectangle cr = cardRects[i];
            bool on = pending[ids[i]];
            using (GraphicsPath cp = BubblePanel.RoundRect(cr, Dpi.S(12)))
            {
                using (SolidBrush cb = new SolidBrush(hot == i ? Color.FromArgb(246, 240, 226) : Color.White)) g.FillPath(cb, cp);
                using (Pen pen = new Pen(Color.FromArgb(232, 226, 210))) g.DrawPath(pen, cp);
            }
            using (Font fi = new Font("Segoe UI Symbol", 18f))
            using (SolidBrush ib = new SolidBrush(Color.FromArgb(90, 83, 68)))
                g.DrawString(icons[i], fi, ib, cr.X + (cr.Width - Dpi.S(26)) / 2, cr.Y + Dpi.S(12));
            using (Font fl = new Font("Microsoft YaHei", 9f))
            using (SolidBrush lb = new SolidBrush(Color.FromArgb(74, 74, 68)))
            {
                StringFormat sf = new StringFormat(); sf.Alignment = StringAlignment.Center;
                g.DrawString(labels[i], fl, lb, new RectangleF(cr.X, cr.Bottom - Dpi.S(24), cr.Width, Dpi.S(20)), sf);
            }
            if (ids[i] == "todo")
            {
                int c = 0; try { c = Reminders.TodayOpenCount(); } catch { }
                if (c > 0)
                {
                    int d = Dpi.S(15);
                    Rectangle br = new Rectangle(cr.Right - d - Dpi.S(2), cr.Y + Dpi.S(2), d, d);
                    using (SolidBrush bb = new SolidBrush(Color.FromArgb(224, 80, 63))) g.FillEllipse(bb, br);
                    using (Font fb = new Font("Microsoft YaHei", 7f, FontStyle.Bold))
                    using (SolidBrush wb = new SolidBrush(Color.White))
                    {
                        StringFormat sf = new StringFormat();
                        sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(c > 9 ? "9+" : c.ToString(), fb, wb, br, sf);
                    }
                }
            }
            if (ids[i] == "weather")
            {
                CsWeatherInfo w = CsWeather.Current;
                if (w != null && !string.IsNullOrEmpty(w.Temp))
                {
                    using (Font ft2 = new Font("Microsoft YaHei", 8f))
                    using (SolidBrush tb2 = new SolidBrush(FQ.Hint))
                        g.DrawString(w.Temp, ft2, tb2, cr.X + Dpi.S(6), cr.Y + Dpi.S(4));
                }
            }
            if (manage)
            {
                string mark = on ? "✓" : "+";
                Color mc = on ? Color.FromArgb(31, 157, 107) : Color.FromArgb(58, 134, 200);
                int d = Dpi.S(18);
                Rectangle mr = new Rectangle(cr.Right - d - Dpi.S(4), cr.Y + Dpi.S(4), d, d);
                using (GraphicsPath mp = BubblePanel.RoundRect(mr, Dpi.S(5)))
                using (SolidBrush mb = new SolidBrush(on ? Color.FromArgb(231, 244, 236) : Color.FromArgb(232, 240, 251)))
                    g.FillPath(mb, mp);
                using (Font fm = new Font("Microsoft YaHei", 9f, FontStyle.Bold))
                using (SolidBrush fb = new SolidBrush(mc))
                using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(mark, fm, fb, mr, sf); }
            }
        }

        if (manage)
        {
            DrawBtn(g, rOk, en ? "OK" : "确定", true, hot == -4);
            DrawBtn(g, rCancel, en ? "Cancel" : "取消", false, hot == -5);
        }
    }

    void DrawBtn(Graphics g, Rectangle r, string text, bool pri, bool hover)
    {
        using (GraphicsPath p = BubblePanel.RoundRect(r, r.Height / 2))
        {
            if (pri) { using (LinearGradientBrush b = new LinearGradientBrush(r, Color.FromArgb(231, 194, 90), Color.FromArgb(199, 154, 46), 90f)) g.FillPath(b, p); }
            else { using (SolidBrush b = new SolidBrush(hover ? Color.FromArgb(246, 240, 226) : Color.White)) g.FillPath(b, p); }
            using (Pen pen = new Pen(pri ? Color.FromArgb(169, 121, 31) : Color.FromArgb(217, 207, 182))) g.DrawPath(pen, p);
        }
        using (Font f = new Font("Microsoft YaHei", 9.5f, pri ? FontStyle.Bold : FontStyle.Regular))
        using (SolidBrush b = new SolidBrush(pri ? Color.White : Color.FromArgb(90, 83, 68)))
        using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
            g.DrawString(text, f, b, r, sf); }
    }
}

class FigureTile : Control
{
    public bool Female;
    public string Outfit = "spring";   // spring / summer / autumn / winter
    public bool Dark;                  // 深色偏好设置卡片内使用深色底
    public bool Selected;
    public string Caption = "";
    public event EventHandler Picked;
    bool hovered;

    public FigureTile()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Font = new Font("Microsoft YaHei", 8.5f);
    }

    protected override void OnClick(EventArgs e) { if (Picked != null) Picked(this, EventArgs.Empty); base.OnClick(e); }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill;
        if (Dark)
            fill = Selected ? Color.FromArgb(72, Theme.Accent) : (hovered ? Color.FromArgb(42, 46, 56) : Color.FromArgb(34, 38, 47));
        else
            fill = Selected ? Color.FromArgb(48, FQ.Accent) : (hovered ? Color.FromArgb(250, 252, 255) : Color.FromArgb(210, 255, 255, 255));
        Color border = Selected ? (Dark ? Theme.Accent : FQ.Accent) : (Dark ? Color.FromArgb(60, 66, 78) : FQ.Border);
        using (GraphicsPath path = BubblePanel.RoundRect(r, Dpi.S(10)))
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
            using (Pen pen = new Pen(border, Selected ? Dpi.S(2) : 1f)) g.DrawPath(pen, path);
        }
        Rectangle art = new Rectangle(Dpi.S(6), Dpi.S(4), Width - Dpi.S(12), Height - Dpi.S(26));
        try { FigureArt.DrawFull(g, art, Female, Outfit); } catch { }
        Color capCol = Selected ? (Dark ? Color.FromArgb(255, 214, 102) : FQ.Accent) : (Dark ? Color.FromArgb(206, 213, 224) : FQ.Text);
        using (SolidBrush tb = new SolidBrush(capCol))
        {
            StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Caption, Font, tb, new RectangleF(0, Height - Dpi.S(22), Width, Dpi.S(19)), sf);
        }
    }
}

class FigurePick : Control
    {
        public bool Female;
        public event EventHandler Changed;
        bool hotMale, hotFemale;

        public FigurePick()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(Dpi.S(124), Dpi.S(24));
            Cursor = Cursors.Hand;
            Font = new Font("Microsoft YaHei", 9f);
        }

        Rectangle MaleRect { get { return new Rectangle(0, 0, (Width - Dpi.S(4)) / 2, Height); } }
        Rectangle FemaleRect { get { return new Rectangle((Width + Dpi.S(4)) / 2, 0, (Width - Dpi.S(4)) / 2, Height); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool m = MaleRect.Contains(e.Location), f = FemaleRect.Contains(e.Location);
            if (m != hotMale || f != hotFemale) { hotMale = m; hotFemale = f; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hotMale = hotFemale = false; Invalidate(); base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                bool want;
                if (MaleRect.Contains(e.Location)) want = false;
                else if (FemaleRect.Contains(e.Location)) want = true;
                else { base.OnMouseDown(e); return; }
                if (want != Female)
                {
                    Female = want; Invalidate();
                    if (Changed != null) Changed(this, EventArgs.Empty);
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawPill(g, MaleRect, I18n.T("csFigureMale"), !Female, hotMale);
            DrawPill(g, FemaleRect, I18n.T("csFigureFemale"), Female, hotFemale);
        }

        void DrawPill(Graphics g, Rectangle r, string text, bool on, bool hot)
        {
            using (GraphicsPath p = BubblePanel.RoundRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), Dpi.S(11)))
            {
                Color fill = on ? FQ.Accent : (hot ? FQ.Highlight : FQ.Card);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(on ? FQ.Accent : FQ.Border)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, text, Font, r, on ? Color.White : FQ.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    class CsProfileForm : Form
    {
        Bitmap avatarBmp;
        PictureBox avatarPic;
        Panel header;
        Label nameLab, statusLab, signShow, lvName, lvMeta;
        TextBox nameEdit, signEdit;       // 就地编辑框（点击昵称 / 签名时创建）
        ContextMenuStrip statusMenu;      // 状态菜单：关闭后保留到下次打开再释放，避免关闭瞬间访问已释放对象
        ToolTip tips = new ToolTip();
        LevelMeter lvMeter;
        List<CsContactCell> contactCells = new List<CsContactCell>();
        FigureTile[] seasonTiles = new FigureTile[4];   // 个人形象：春夏秋冬穿搭
        FigurePick genderPick;

        public CsProfileForm()
        {
            Text = I18n.T("csProfileTitle");
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(Dpi.S(420), Dpi.S(604));
            BackColor = FQ.Card;
            ForeColor = FQ.Text;
            Font = new Font("Microsoft YaHei", 9.5f);
            DoubleBuffered = true;

            BuildUi();
            LoadProfile();
        }

        void BuildUi()
        {
            // 顶部资料封面（昵称 / 状态 / 签名均可点击就地修改）
            header = new Panel();
            header.SetBounds(0, 0, ClientSize.Width, Dpi.S(160));
            header.BackColor = FQ.Card;
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (LinearGradientBrush b = new LinearGradientBrush(header.ClientRectangle,
                    FQ.Highlight, FQ.Card, LinearGradientMode.Vertical))
                    g.FillRectangle(b, header.ClientRectangle);
                using (Pen p = new Pen(Color.FromArgb(28, FQ.Accent), Dpi.S(2)))
                {
                    g.DrawEllipse(p, header.Width - Dpi.S(104), -Dpi.S(48), Dpi.S(150), Dpi.S(150));
                    g.DrawEllipse(p, header.Width - Dpi.S(72), -Dpi.S(16), Dpi.S(92), Dpi.S(92));
                }
                using (Pen p = new Pen(FQ.Border))
                    g.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            Controls.Add(header);

            avatarPic = new PictureBox();
            avatarPic.SetBounds(Dpi.S(20), Dpi.S(46), Dpi.S(84), Dpi.S(84));
            avatarPic.BackColor = Color.Transparent;
            avatarPic.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(Dpi.S(2), Dpi.S(2), avatarPic.Width - Dpi.S(5), avatarPic.Height - Dpi.S(5));
                using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(18)))
                {
                    g.SetClip(p);
                    if (avatarBmp != null) g.DrawImage(avatarBmp, r);
                    g.ResetClip();
                    using (Pen pen = new Pen(Color.White, Dpi.S(3))) g.DrawPath(pen, p);
                    using (Pen pen = new Pen(Color.FromArgb(45, FQ.Text), 1f)) g.DrawPath(pen, p);
                }
                CsUi.DrawStatusDot(g, new Rectangle(0, 0, avatarPic.Width, avatarPic.Height), AppData.CsStatus, Dpi.S(16));
            };
            header.Controls.Add(avatarPic);

            Button change = new Button();
            change.Text = I18n.T("csChangeAvatar");
            change.FlatStyle = FlatStyle.Flat; change.Cursor = Cursors.Hand;
            change.FlatAppearance.BorderColor = FQ.Border; change.FlatAppearance.BorderSize = 1;
            change.FlatAppearance.MouseOverBackColor = FQ.Highlight;
            change.BackColor = FQ.Card; change.ForeColor = FQ.Accent;
            change.Font = new Font("Microsoft YaHei", 8.5f);
            change.SetBounds(Dpi.S(20), Dpi.S(132), Math.Max(Dpi.S(84), TextRenderer.MeasureText(change.Text, change.Font).Width + Dpi.S(18)), Dpi.S(24));
            change.Click += delegate { PickAvatar(); };
            header.Controls.Add(change);

            nameLab = new Label();
            nameLab.ForeColor = FQ.Text;
            nameLab.Font = new Font("Microsoft YaHei", 15f, FontStyle.Bold);
            nameLab.SetBounds(Dpi.S(122), Dpi.S(46), Dpi.S(256), Dpi.S(30));
            nameLab.AutoEllipsis = true;
            nameLab.Click += delegate { BeginNameEdit(); };
            MakeEditable(nameLab, I18n.T("csEditNameTip"));
            header.Controls.Add(nameLab);

            statusLab = new Label();
            statusLab.Font = new Font("Microsoft YaHei", 9f);
            statusLab.SetBounds(Dpi.S(122), Dpi.S(78), Dpi.S(256), Dpi.S(20));
            statusLab.Click += delegate { ShowStatusMenu(); };
            MakeEditable(statusLab, I18n.T("csEditStatusTip"));
            header.Controls.Add(statusLab);

            signShow = new Label();
            signShow.ForeColor = FQ.Hint;
            signShow.Font = new Font("Microsoft YaHei", 9f);
            signShow.SetBounds(Dpi.S(122), Dpi.S(100), Dpi.S(256), Dpi.S(52));
            signShow.AutoEllipsis = true;
            signShow.Click += delegate { BeginSignEdit(); };
            MakeEditable(signShow, I18n.T("csEditSignTip"));
            header.Controls.Add(signShow);

            // 等级卡：徽章 + 段位 + 累计登录 + 升级进度（只读）
            Panel lvCard = new Panel();
            lvCard.SetBounds(Dpi.S(20), Dpi.S(174), Dpi.S(360), Dpi.S(74));
            lvCard.BackColor = FQ.Card;
            lvCard.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(0, 0, lvCard.Width - 1, lvCard.Height - 1);
                using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(9)))
                {
                    using (SolidBrush b = new SolidBrush(FQ.Body)) g.FillPath(b, p);
                    using (Pen pen = new Pen(FQ.Border)) g.DrawPath(pen, p);
                }
            };
            Controls.Add(lvCard);

            PictureBox badge = new PictureBox();
            badge.SetBounds(Dpi.S(12), Dpi.S(11), Dpi.S(52), Dpi.S(52));
            badge.SizeMode = PictureBoxSizeMode.Zoom;
            badge.BackColor = Color.Transparent;
            badge.Image = Level.Badge(Dpi.S(52));
            lvCard.Controls.Add(badge);

            lvName = new Label();
            lvName.ForeColor = FQ.Text;
            lvName.Font = new Font("Microsoft YaHei", 11.5f, FontStyle.Bold);
            lvName.SetBounds(Dpi.S(74), Dpi.S(7), Dpi.S(170), Dpi.S(25));
            lvCard.Controls.Add(lvName);

            lvMeta = new Label();
            lvMeta.ForeColor = FQ.Hint;
            lvMeta.Font = new Font("Microsoft YaHei", 8f);
            lvMeta.SetBounds(Dpi.S(74), Dpi.S(30), Dpi.S(272), Dpi.S(18));
            lvCard.Controls.Add(lvMeta);

            lvMeter = new LevelMeter();
            lvMeter.Value = Level.Progress();
            lvMeter.SetBounds(Dpi.S(74), Dpi.S(54), Dpi.S(268), Dpi.S(7));
            lvCard.Controls.Add(lvMeter);
            tips.SetToolTip(lvCard, Level.Tip());

            // 联系方式卡：与偏好设置「兼容与高级设置 · 个人资料」共用字段，就地编辑
            Panel contactCard = new Panel();
            contactCard.SetBounds(Dpi.S(20), Dpi.S(256), Dpi.S(360), Dpi.S(130));
            contactCard.BackColor = FQ.Card;
            contactCard.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(0, 0, contactCard.Width - 1, contactCard.Height - 1);
                using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(9)))
                {
                    using (SolidBrush b = new SolidBrush(FQ.Body)) g.FillPath(b, p);
                    using (Pen pen = new Pen(FQ.Border)) g.DrawPath(pen, p);
                }
            };
            Controls.Add(contactCard);

            Label cTitle = new Label();
            cTitle.Text = I18n.T("csContactTitle");
            cTitle.ForeColor = FQ.Text;
            cTitle.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            cTitle.SetBounds(Dpi.S(12), Dpi.S(6), Dpi.S(168), Dpi.S(18));
            contactCard.Controls.Add(cTitle);

            Label cSync = new Label();
            cSync.Text = I18n.T("csContactSync");
            cSync.ForeColor = FQ.Hint;
            cSync.Font = new Font("Microsoft YaHei", 8f);
            cSync.TextAlign = ContentAlignment.MiddleRight;
            cSync.SetBounds(Dpi.S(180), Dpi.S(6), Dpi.S(168), Dpi.S(18));
            contactCard.Controls.Add(cSync);

            string[,] fields = new string[,]
            {
                { "email",  I18n.T("csContactEmail") },
                { "mobile", I18n.T("csContactMobile") },
                { "qq",     I18n.T("csContactQQ") },
                { "addr",   I18n.T("csContactAddr") }
            };
            for (int i = 0; i < 4; i++)
            {
                CsContactCell cell = new CsContactCell(fields[i, 0], fields[i, 1]);
                cell.SetBounds(Dpi.S(12) + (i % 2) * Dpi.S(174),
                               Dpi.S(28) + (i / 2) * Dpi.S(46),
                               Dpi.S(166), Dpi.S(42));
                contactCard.Controls.Add(cell);
                contactCells.Add(cell);
            }

            // 个人形象：内置春夏秋冬四季穿搭（禁止自定义图片），男女形象在右上切换
            Label figLab = new Label();
            figLab.Text = I18n.T("csFigure");
            figLab.ForeColor = FQ.Text;
            figLab.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            figLab.SetBounds(Dpi.S(22), Dpi.S(398), Dpi.S(120), Dpi.S(20));
            Controls.Add(figLab);

            genderPick = new FigurePick();
            genderPick.Female = AppData.CsAvatarGender == "female";
            genderPick.SetBounds(Dpi.S(290), Dpi.S(396), Dpi.S(108), Dpi.S(24));
            genderPick.Font = new Font("Microsoft YaHei", 8.5f);
            genderPick.Changed += delegate { CsUi.SetSelfFigure(genderPick.Female); RefreshFigureTiles(); };
            Controls.Add(genderPick);

            for (int i = 0; i < 4; i++)
            {
                FigureTile tile = new FigureTile();
                tile.Outfit = FigureArt.Outfits[i];
                tile.Caption = I18n.T(FigureArt.OutfitNameKey(tile.Outfit));
                tile.SetBounds(Dpi.S(22 + i * 96), Dpi.S(424), Dpi.S(90), Dpi.S(106));
                tile.Picked += delegate { CsUi.SetSelfFigureOutfit(tile.Outfit); RefreshFigureTiles(); };
                seasonTiles[i] = tile;
                Controls.Add(tile);
            }

            Label figHint = new Label();
            figHint.Text = I18n.T("csFigureSeasonHint");
            figHint.ForeColor = FQ.Hint;
            figHint.BackColor = Color.Transparent;
            figHint.Font = new Font("Microsoft YaHei", 8f);
            figHint.AutoEllipsis = true;
            figHint.SetBounds(Dpi.S(22), Dpi.S(534), Dpi.S(376), Dpi.S(20));
            Controls.Add(figHint);
            RefreshFigureTiles();

            Button done = new Button();
            done.Text = I18n.T("csBtnDone");
            done.FlatStyle = FlatStyle.Flat; done.Cursor = Cursors.Hand;
            done.FlatAppearance.BorderSize = 0;
            done.FlatAppearance.MouseOverBackColor = Color.FromArgb(235, FQ.Accent);
            done.BackColor = FQ.Accent; done.ForeColor = Color.White;
            done.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            done.SetBounds(Dpi.S(316), Dpi.S(560), Dpi.S(82), Dpi.S(32));
            done.Click += delegate { Close(); };
            Controls.Add(done);

            AcceptButton = done;
        }

        void RefreshFigureTiles()
        {
            string key = CsUi.FigureOutfitKey();
            bool female = AppData.CsAvatarGender == "female";
            if (genderPick != null) { genderPick.Female = female; genderPick.Invalidate(); }
            for (int i = 0; i < 4; i++)
            {
                FigureTile t = seasonTiles[i];
                if (t == null) continue;
                t.Female = female;
                t.Selected = t.Outfit == key;
                t.Invalidate();
            }
        }

        // 可点击字段：悬停显示手型 + 下划线，附提示
        void MakeEditable(Label l, string tipText)
        {
            Font normal = l.Font;
            Font hot = new Font(normal, normal.Style | FontStyle.Underline);
            l.Cursor = Cursors.Hand;
            l.MouseEnter += delegate { l.Font = hot; };
            l.MouseLeave += delegate { l.Font = normal; };
            tips.SetToolTip(l, tipText);
        }

        public void RefreshHeader()
        {
            nameLab.Text = CsNet.DisplayName();
            nameLab.ForeColor = CsUi.RankColor(Level.Index());
            string sign = AppData.CsSign == null ? "" : AppData.CsSign.Trim();
            signShow.Text = sign.Length == 0 ? I18n.T("csAddSign") : sign;
            statusLab.Text = "● " + CsUi.StatusText(AppData.CsStatus);
            statusLab.ForeColor = CsUi.StatusColor(AppData.CsStatus);
            avatarPic.Invalidate();
        }

        // 偏好设置面板改动联系方式后，同步刷新资料弹窗（正在输入的格子不打断）
        public void RefreshContacts()
        {
            foreach (CsContactCell c in contactCells)
                if (c != null && !c.IsDisposed) c.Sync();
        }

        void LoadProfile()
        {
            RefreshHeader();
            RefreshFigure();
            lvName.Text = "Lv." + (Level.Index() + 1) + " " + Level.Name(Level.Index());
            int nd = Level.DaysToNext();
            string next = nd < 0 ? I18n.T("csTopRank") : nd == 0 ? I18n.T("csNextDay") : I18n.F("csRankGap", Level.NextName(), nd);
            lvMeta.Text = I18n.F("csLoginDays", AppData.LevelDays) + next;
        }

        public void RefreshAvatar()
        {
            if (avatarBmp != null) { avatarBmp.Dispose(); avatarBmp = null; }
            avatarBmp = CsUi.AvatarByKey(CsNet.DisplayName(), AppData.CsAvatar, AppData.CsAvatarKey, Dpi.S(84));
            if (avatarPic != null) avatarPic.Invalidate();
        }

        // 另一处（偏好设置 / 聊天窗）改了形象后同步到这里，头像预览一起刷新
        public void RefreshFigure()
        {
            RefreshFigureTiles();
            RefreshAvatar();
        }

        void PickAvatar()
        {
            using (AvatarPickerForm p = new AvatarPickerForm())
            {
                if (p.ShowDialog(this) != DialogResult.OK) return;
                RefreshAvatar();
                ChuanShu.RefreshProfile();
            }
        }

        // ---------- 昵称就地编辑：点击昵称变输入框，Enter 保存、Esc 取消、失焦自动保存 ----------
        void BeginNameEdit()
        {
            if (nameEdit != null && !nameEdit.IsDisposed) { nameEdit.Focus(); nameEdit.SelectAll(); return; }
            CommitSignEdit();   // 正在编辑签名时先保存签名，避免丢失
            TextBox t = new TextBox();
            t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = FQ.White; t.ForeColor = FQ.Text;
            t.Font = new Font("Microsoft YaHei", 12f, FontStyle.Bold);
            CsUi.HookNickBox(t);
            t.Text = CsUi.ClipNick(AppData.CsNick == null ? "" : AppData.CsNick);
            t.SetBounds(Dpi.S(120), Dpi.S(47), Dpi.S(260), Dpi.S(28));
            t.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitNameEdit(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CancelNameEdit(); }
            };
            t.Leave += delegate { if (nameEdit != null) BeginInvoke(new MethodInvoker(CommitNameEdit)); };
            nameEdit = t;
            nameLab.Visible = false;
            header.Controls.Add(t);
            t.BringToFront();
            t.Focus();
            t.SelectAll();
        }

        void CancelNameEdit()
        {
            TextBox t = nameEdit;
            if (t == null) return;
            nameEdit = null;
            if (header != null && !header.IsDisposed)
            {
                try { header.Controls.Remove(t); } catch { }
            }
            t.Dispose();
            if (nameLab != null) nameLab.Visible = true;
        }

        void CommitNameEdit()
        {
            if (IsDisposed) return;
            TextBox t = nameEdit;
            if (t == null || t.IsDisposed) return;
            string s = t.Text.Trim();
            CancelNameEdit();
            s = CsUi.ClipNick(s);
            if (s.Length == 0 || s == AppData.CsNick) { RefreshHeader(); return; }   // 空昵称不接受，恢复原值
            AppData.CsNick = s;
            AppData.SaveSettings();
            try { CsService.Reannounce(); } catch { }
            ChuanShu.RefreshProfile();
            RefreshHeader();
        }

        // ---------- 签名就地编辑：点击签名变多行输入框，Ctrl+Enter 保存、Esc 取消、失焦自动保存 ----------
        void BeginSignEdit()
        {
            if (signEdit != null && !signEdit.IsDisposed) { signEdit.Focus(); return; }
            CommitNameEdit();
            TextBox t = new TextBox();
            t.Multiline = true;
            t.ScrollBars = ScrollBars.None;
            t.AcceptsReturn = true;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = FQ.White; t.ForeColor = FQ.Text;
            t.Font = new Font("Microsoft YaHei", 9f);
            t.MaxLength = 150;
            t.Text = AppData.CsSign == null ? "" : AppData.CsSign;
            t.SetBounds(Dpi.S(120), Dpi.S(98), Dpi.S(260), Dpi.S(56));
            t.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitSignEdit(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CancelSignEdit(); }
            };
            t.Leave += delegate { if (signEdit != null) BeginInvoke(new MethodInvoker(CommitSignEdit)); };
            signEdit = t;
            signShow.Visible = false;
            header.Controls.Add(t);
            t.BringToFront();
            t.Focus();
            t.SelectAll();
            ThinTextScroll.Attach(t);
        }

        void CancelSignEdit()
        {
            TextBox t = signEdit;
            if (t == null) return;
            signEdit = null;
            if (header != null && !header.IsDisposed)
            {
                try { header.Controls.Remove(t); } catch { }
            }
            t.Dispose();
            if (signShow != null) signShow.Visible = true;
        }

        void CommitSignEdit()
        {
            if (IsDisposed) return;
            TextBox t = signEdit;
            if (t == null || t.IsDisposed) return;
            string s = t.Text.Trim();
            if (s.Length > 150) s = s.Substring(0, 150);
            CancelSignEdit();
            if (s == AppData.CsSign) { RefreshHeader(); return; }
            AppData.CsSign = s;
            AppData.SaveSettings();
            try { CsService.Reannounce(); } catch { }
            ChuanShu.RefreshProfile();
            RefreshHeader();
        }

        // ---------- 状态：点击状态弹出菜单，选择后立即生效 ----------
        void ShowStatusMenu()
        {
            CommitNameEdit();
            CommitSignEdit();
            DisposeStatusMenu();
            ContextMenuStrip m = new ContextMenuStrip();
            string[] keys = new string[] { "online", "away", "busy", "dnd", "invisible", "offline" };
            foreach (string k in keys)
            {
                string key = k;
                ToolStripMenuItem it = new ToolStripMenuItem(CsUi.StatusText(key));
                it.Image = StatusMenuIcon(key);
                it.ImageScaling = ToolStripItemImageScaling.None;
                bool on = key == AppData.CsStatus;
                it.Font = new Font("Microsoft YaHei", 9f, on ? FontStyle.Bold : FontStyle.Regular);
                it.ForeColor = on ? FQ.Accent : FQ.Text;
                it.Click += delegate { SetStatus(key); };
                m.Items.Add(it);
            }
            statusMenu = m;
            m.Show(statusLab, new Point(0, statusLab.Height + 2));
        }

        void DisposeStatusMenu()
        {
            if (statusMenu == null) return;
            try
            {
                foreach (ToolStripItem it in statusMenu.Items)
                    if (it.Image != null) { it.Image.Dispose(); it.Image = null; }
                statusMenu.Dispose();
            }
            catch { }
            statusMenu = null;
        }

        Bitmap StatusMenuIcon(string key)
        {
            Bitmap b = new Bitmap(Dpi.S(16), Dpi.S(16));
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                CsUi.DrawStatusIcon(g, key, Dpi.S(2), Dpi.S(2), Dpi.S(12));
            }
            return b;
        }

        void SetStatus(string key)
        {
            if (key == AppData.CsStatus && !AppData.CsAutoAway) return;
            AppData.CsAutoAway = false;   // 手动选择优先，空闲检测不再覆盖
            AppData.CsStatus = key;
            AppData.SaveSettings();
            try { CsService.Reannounce(); } catch { }
            ChuanShu.RefreshProfile();
            RefreshHeader();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { tips.Dispose(); } catch { }
                DisposeStatusMenu();
                if (avatarBmp != null) { avatarBmp.Dispose(); avatarBmp = null; }
            }
            base.Dispose(disposing);
        }
    }

    // QQ 式好友管理器：左侧分组，右侧好友表；支持搜索、批量移动、分组增删改
    class CsFriendManagerForm : Form
    {
        // 下拉项：显示名可本地化，值始终是存盘用的原始分组名
    class MoveItem
    {
        public string Value;
        public MoveItem(string v) { Value = v; }
        public override string ToString() { return CsStore.GroupLabel(Value); }
    }

    class GroupEntry
        {
            public string Name;
            public int Count;
            public int Online;
            public GroupEntry(string name, int count, int online) { Name = name; Count = count; Online = online; }
            public override string ToString() { return Name + "  " + Online + "/" + Count; }
        }

        ListBox groupList;
        ListView list;
        TextBox search;
        Label countLab;
        ComboBox moveCombo;
        Button moveBtn, addBtn, renameBtn, delBtn;
        ImageList avatars;
        string currentGroup = null;

        public CsFriendManagerForm()
        {
            // 顶部渐变栏已绘制标题，标题栏只保留 logo
            Text = "";
            Icon = Ui.AppIcon();
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = FQ.Body;
            ForeColor = FQ.Text;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(Dpi.S(760), Dpi.S(520));

            Panel head = new Panel();
            head.Dock = DockStyle.Top; head.Height = Dpi.S(66);
            head.Paint += delegate(object s, PaintEventArgs e)
            {
                Rectangle r = head.ClientRectangle;
                using (LinearGradientBrush b = new LinearGradientBrush(r,
                    FQ.Accent, Color.FromArgb(124, 92, 255), LinearGradientMode.Horizontal))
                    e.Graphics.FillRectangle(b, r);
                using (Font f = new Font("Microsoft YaHei", 15f, FontStyle.Bold))
                    TextRenderer.DrawText(e.Graphics, I18n.T("csFriendMgr"), f,
                        new Rectangle(Dpi.S(18), Dpi.S(8), Dpi.S(260), Dpi.S(30)), Color.White,
                        TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
                using (Font f = new Font("Microsoft YaHei", 8.5f))
                    TextRenderer.DrawText(e.Graphics, I18n.T("csFriendMgrSub"), f,
                        new Rectangle(Dpi.S(18), Dpi.S(37), Dpi.S(360), Dpi.S(20)), Color.FromArgb(225, 255, 255, 255),
                        TextFormatFlags.NoPadding);
            };
            Controls.Add(head);

            Panel left = new Panel();
            left.Dock = DockStyle.Left; left.Width = Dpi.S(190);
            left.BackColor = FQ.White;
            left.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(FQ.Border, 1)) e.Graphics.DrawLine(p, left.Width - 1, 0, left.Width - 1, left.Height);
                using (Font f = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold))
                    TextRenderer.DrawText(e.Graphics, I18n.T("csGrpTitle"), f, new Point(Dpi.S(14), Dpi.S(12)), FQ.Hint);
            };
            Controls.Add(left);

            groupList = new ListBox();
            groupList.BorderStyle = BorderStyle.None;
            groupList.DrawMode = DrawMode.OwnerDrawFixed;
            groupList.ItemHeight = Dpi.S(36);
            groupList.BackColor = FQ.White;
            groupList.ForeColor = FQ.Text;
            groupList.SetBounds(Dpi.S(6), Dpi.S(34), Dpi.S(178), Dpi.S(360));
            groupList.DrawItem += delegate(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) != 0;
                using (SolidBrush b = new SolidBrush(sel ? FQ.Highlight : FQ.White)) e.Graphics.FillRectangle(b, e.Bounds);
                GroupEntry ge = groupList.Items[e.Index] as GroupEntry;
                if (ge == null) return;
                using (Font f = new Font("Microsoft YaHei", 9f, sel ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush b = new SolidBrush(sel ? FQ.Accent : FQ.Text))
                    e.Graphics.DrawString(ge.Name, f, b, e.Bounds.X + Dpi.S(10), e.Bounds.Y + Dpi.S(9));
                using (Font f = new Font("Microsoft YaHei", 8f))
                using (SolidBrush b = new SolidBrush(FQ.Hint))
                {
                    string n = ge.Online + "/" + ge.Count;
                    Size sz = TextRenderer.MeasureText(n, f);
                    e.Graphics.DrawString(n, f, b, e.Bounds.Right - sz.Width - Dpi.S(10), e.Bounds.Y + Dpi.S(11));
                }
            };
            groupList.SelectedIndexChanged += delegate { currentGroup = GroupAt(groupList.SelectedIndex); RefreshList(); };
            left.Controls.Add(groupList);

            addBtn = MiniBtn(left, I18n.T("csGrpNew"), Dpi.S(8), Dpi.S(398), Dpi.S(84));
            renameBtn = MiniBtn(left, I18n.T("csGrpRename"), Dpi.S(96), Dpi.S(398), Dpi.S(76));
            delBtn = MiniBtn(left, I18n.T("csGrpDel"), Dpi.S(8), Dpi.S(430), Dpi.S(84));
            addBtn.Click += delegate { AddGroup(); };
            renameBtn.Click += delegate { RenameGroup(); };
            delBtn.Click += delegate { DeleteGroup(); };

            Panel right = new Panel();
            // 显式定位（不靠 Dock 顺序），保证列表永远从顶栏下方开始，英文长副标题也不会被盖住
            right.Location = new Point(left.Width, head.Height);
            right.Size = new Size(Math.Max(10, ClientSize.Width - left.Width), Math.Max(10, ClientSize.Height - head.Height));
            right.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            right.BackColor = FQ.White;
            Controls.Add(right);

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top; bar.Height = Dpi.S(48);
            bar.BackColor = FQ.White;
            bar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(FQ.Border, 1)) e.Graphics.DrawLine(p, 0, bar.Height - 1, bar.Width, bar.Height - 1);
            };
            right.Controls.Add(bar);

            search = new TextBox();
            search.BorderStyle = BorderStyle.FixedSingle;
            search.BackColor = Color.FromArgb(244, 246, 249);
            search.ForeColor = FQ.Text;
            search.SetBounds(Dpi.S(14), Dpi.S(12), Dpi.S(260), Dpi.S(25));
            search.TextChanged += delegate { RefreshList(); };
            bar.Controls.Add(search);
            Label sh = new Label();
            sh.Text = I18n.T("csSearchFriend");
            sh.ForeColor = FQ.Hint;
            sh.BackColor = search.BackColor;
            sh.AutoSize = true;
            sh.Font = new Font("Microsoft YaHei", 8.5f);
            sh.Location = new Point(Dpi.S(19), Dpi.S(16));
            sh.Click += delegate { search.Focus(); };
            bar.Controls.Add(sh);
            sh.BringToFront();
            search.GotFocus += delegate { sh.Visible = search.Text.Length == 0; };
            search.LostFocus += delegate { sh.Visible = search.Text.Length == 0; };
            search.TextChanged += delegate { sh.Visible = search.Text.Length == 0; };

            countLab = new Label();
            countLab.AutoSize = false;
            countLab.TextAlign = ContentAlignment.MiddleRight;
            countLab.ForeColor = FQ.Hint;
            countLab.Font = new Font("Microsoft YaHei", 8.5f);
            countLab.Dock = DockStyle.Right;
            countLab.Width = Dpi.S(176);
            bar.Controls.Add(countLab);

            list = new ListView();
            list.Dock = DockStyle.Fill;
            list.View = View.Details;
            list.FullRowSelect = true;
            list.MultiSelect = true;
            list.HideSelection = false;
            list.BorderStyle = BorderStyle.None;
            list.BackColor = FQ.White;
            list.ForeColor = FQ.Text;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.Columns.Add(I18n.T("csColName"), Dpi.S(140));
            list.Columns.Add(I18n.T("csColRemark"), Dpi.S(110));
            list.Columns.Add(I18n.T("csColStatus"), Dpi.S(68));
            list.Columns.Add(I18n.T("csColIp"), Dpi.S(115));
            list.Columns.Add(I18n.T("csColGroup"), Dpi.S(95));
            list.Columns.Add(I18n.T("csColPerm"), Dpi.S(76));
            list.Columns.Add(I18n.T("csColSign"), Dpi.S(160));
            list.DoubleClick += delegate { OpenSelected(); };
            // 双击"备注"列就地编辑，回车保存、Esc 取消
            list.MouseDoubleClick += delegate(object s, MouseEventArgs e)
            {
                ListViewItem hit = list.GetItemAt(e.X, e.Y);
                if (hit == null || hit.SubItems.Count < 2) return;
                if (e.X < list.Columns[0].Width || e.X > list.Columns[0].Width + list.Columns[1].Width) return;
                string uid = hit.Tag as string;
                if (string.IsNullOrEmpty(uid)) return;
                CsPeer p = null;
                lock (CsStore.Peers) { CsStore.Peers.TryGetValue(uid, out p); }
                if (p == null) return;
                using (Form d = new Form())
                {
                    d.Text = I18n.T("csEditRemark");
                    d.FormBorderStyle = FormBorderStyle.FixedDialog;
                    d.StartPosition = FormStartPosition.CenterParent;
                    d.MaximizeBox = false; d.MinimizeBox = false;
                    d.ClientSize = new Size(Dpi.S(320), Dpi.S(96));
                    d.BackColor = FQ.Body; d.ForeColor = FQ.Text;
                    d.Font = new Font("Microsoft YaHei", 9f);
                    TextBox tb = new TextBox();
                    tb.Text = p.Remark ?? "";
                    tb.SetBounds(Dpi.S(16), Dpi.S(16), Dpi.S(288), Dpi.S(26));
                    d.Controls.Add(tb);
                    Button ok = new Button();
                    ok.Text = I18n.T("csBtnSave"); ok.DialogResult = DialogResult.OK;
                    ok.SetBounds(Dpi.S(168), Dpi.S(54), Dpi.S(66), Dpi.S(28));
                    d.Controls.Add(ok);
                    d.AcceptButton = ok;
                    d.CancelButton = new Button();
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        CsStore.SetPeerRemark(uid, tb.Text.Trim());
                        RefreshList();
                    }
                }
            };
            avatars = new ImageList();
            avatars.ImageSize = new Size(Dpi.S(26), Dpi.S(26));
            avatars.ColorDepth = ColorDepth.Depth32Bit;
            list.SmallImageList = avatars;
            Native.EnableListViewDoubleBuffer(list);
            right.Controls.Add(list);

            ContextMenuStrip cm = new ContextMenuStrip();
            Ui.StyleMenu(cm);
            cm.Items.Add(new ToolStripMenuItem(I18n.T("csOpenChat"), null, delegate { OpenSelected(); }));
            cm.Items.Add(new ToolStripMenuItem(I18n.T("csMoveTo"), null, delegate { MoveSelected(); }));
            list.ContextMenuStrip = cm;

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom; bottom.Height = Dpi.S(50);
            bottom.BackColor = FQ.White;
            bottom.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(FQ.Border, 1)) e.Graphics.DrawLine(p, 0, 0, bottom.Width, 0);
            };
            right.Controls.Add(bottom);

            Label ml = new Label();
            ml.Text = I18n.T("csMoveToCap");
            ml.AutoSize = true;
            ml.ForeColor = FQ.Hint;
            ml.Font = new Font("Microsoft YaHei", 8.5f);
            // bottom 位于右侧面板内（已避开左栏），按面板内坐标摆放
            ml.Location = new Point(Dpi.S(14), Dpi.S(17));
            bottom.Controls.Add(ml);

            moveCombo = new ComboBox();
            moveCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            moveCombo.SetBounds(Dpi.S(118), Dpi.S(12), Dpi.S(132), Dpi.S(25));
            bottom.Controls.Add(moveCombo);
            moveBtn = MiniBtn(bottom, I18n.T("csGrpMove"), Dpi.S(256), Dpi.S(11), Dpi.S(66));
            moveBtn.Click += delegate { MoveSelected(); };

            Button close = MiniBtn(bottom, I18n.T("csBtnClose"), 0, Dpi.S(11), Dpi.S(70));
            close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            close.Left = bottom.Width - Dpi.S(84);
            close.Click += delegate { Close(); };
            bottom.Resize += delegate { close.Left = bottom.Width - Dpi.S(84); };

            Reload();
        }

        Button MiniBtn(Control parent, string text, int x, int y, int w)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.Font = new Font("Microsoft YaHei", 8.5f);
            b.BackColor = FQ.White;
            b.ForeColor = FQ.Text;
            b.Cursor = Cursors.Hand;
            b.FlatAppearance.BorderColor = FQ.Border;
            b.FlatAppearance.MouseOverBackColor = FQ.Highlight;
            b.SetBounds(x, y, w, Dpi.S(27));
            parent.Controls.Add(b);
            return b;
        }

        string GroupAt(int i)
        {
            if (i <= 0) return null;
            return CsStore.ContactGroups[i - 1];
        }

        public void Reload()
        {
            if (groupList == null) return;
            string keep = currentGroup;
            groupList.BeginUpdate();
            groupList.Items.Clear();
            moveCombo.Items.Clear();
            int total = 0, totalOnline = 0;
            lock (CsStore.Peers)
            {
                foreach (CsPeer p in CsStore.Peers.Values)
                {
                    if (p.Uid == CsNet.Uid()) continue;
                    total++;
                    if (CsUi.IsOnline(p.Status)) totalOnline++;
                }
            }
            groupList.Items.Add(new GroupEntry(I18n.T("csAllFriends"), total, totalOnline));
            foreach (string g in CsStore.ContactGroups)
            {
                int n = 0, on = 0;
                lock (CsStore.Peers)
                    foreach (CsPeer p in CsStore.Peers.Values)
                        if (p.Uid != CsNet.Uid() && (p.Group ?? CsStore.ContactGroups[0]) == g)
                        {
                            n++;
                            if (CsUi.IsOnline(p.Status)) on++;
                        }
                groupList.Items.Add(new GroupEntry(CsStore.GroupLabel(g), n, on));
                moveCombo.Items.Add(new MoveItem(g));
            }
            int idx = 0;
            if (!string.IsNullOrEmpty(keep))
            {
                int gi = CsStore.ContactGroups.IndexOf(keep);
                if (gi >= 0) idx = gi + 1;
            }
            groupList.SelectedIndex = idx;
            groupList.EndUpdate();
            currentGroup = GroupAt(idx);
            RefreshList();
        }

        void RefreshList()
        {
            if (list == null) return;
            string q = (search == null ? "" : search.Text.Trim().ToLowerInvariant());
            list.BeginUpdate();
            list.Items.Clear();
            // 先解绑再清空 ImageList，避免 comctl32 缓存失效句柄导致原生崩溃（自测#19）
            if (avatars != null) list.SmallImageList = null;
            if (avatars != null) avatars.Images.Clear();
            List<CsPeer> arr = new List<CsPeer>();
            lock (CsStore.Peers)
            {
                foreach (CsPeer p in CsStore.Peers.Values)
                {
                    if (p.Uid == CsNet.Uid()) continue;
                    if (currentGroup != null && (p.Group ?? CsStore.ContactGroups[0]) != currentGroup) continue;
                    if (q.Length > 0 && p.Name.ToLowerInvariant().IndexOf(q) < 0
                        && (p.Remark ?? "").ToLowerInvariant().IndexOf(q) < 0 && (p.IP ?? "").IndexOf(q) < 0) continue;
                    arr.Add(p);
                }
            }
            arr.Sort(delegate(CsPeer a, CsPeer b)
            {
                bool ao = CsUi.IsOnline(a.Status), bo = CsUi.IsOnline(b.Status);
                if (ao != bo) return ao ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            int n = 0;
            foreach (CsPeer p in arr)
            {
                n++;
                Bitmap bmp = CsUi.Avatar(p.Name, p.Avatar, p.AvatarData, p.AvatarKey, Dpi.S(26));
                if (bmp != null) { avatars.Images.Add(bmp); }
                ListViewItem it = new ListViewItem(p.Name, avatars.Images.Count - 1);
                it.Tag = p.Uid;
                it.SubItems.Add(p.Remark ?? "");
                it.SubItems.Add(CsUi.StatusText(p.Status));
                it.SubItems.Add(p.IP ?? "");
                it.SubItems.Add(CsStore.GroupLabel(p.Group ?? CsStore.ContactGroups[0]));
                it.SubItems.Add(CsUi.IsOnline(p.Status) ? I18n.T("csPermAllow") : "—");
                it.SubItems.Add((p.Sign ?? "").Replace('\r', ' ').Replace('\n', ' '));
                it.UseItemStyleForSubItems = false;
                it.SubItems[2].ForeColor = CsUi.StatusColor(p.Status);
                if (!CsUi.IsOnline(p.Status)) it.ForeColor = FQ.Hint;
                list.Items.Add(it);
            }
            if (avatars != null) list.SmallImageList = avatars;
            countLab.Text = I18n.F("csFriendCount", n);
            list.EndUpdate();
        }

        string SelectedUid()
        {
            if (list.SelectedItems.Count == 0) return null;
            return list.SelectedItems[0].Tag as string;
        }

        void OpenSelected()
        {
            string uid = SelectedUid();
            if (!string.IsNullOrEmpty(uid)) ChuanShu.OpenChat(uid);
        }

        void MoveSelected()
        {
            if (moveCombo.SelectedIndex < 0 || list.SelectedItems.Count == 0)
            {
                MsgBox.Show(this, I18n.T("csPickFirst"), I18n.T("csFriendMgr"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            MoveItem mi = moveCombo.SelectedItem as MoveItem;
            string g = mi != null ? mi.Value : (moveCombo.SelectedItem as string);
            List<string> uids = new List<string>();
            foreach (ListViewItem it in list.SelectedItems) uids.Add(it.Tag as string);
            foreach (string uid in uids) CsStore.SetPeerGroup(uid, g);
            Reload();
            ChuanShu.RefreshProfile();
        }

        void AddGroup()
        {
            string name = Prompt(this, I18n.T("csGrpNew"), I18n.T("csGroupName"), "");
            if (string.IsNullOrEmpty(name)) return;
            if (CsStore.ContactGroups.Contains(name))
            {
                MsgBox.Show(this, I18n.T("csGroupExists"), I18n.T("csFriendMgr"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            CsStore.AddContactGroup(name);
            Reload();
            ChuanShu.RefreshProfile();
        }

        void RenameGroup()
        {
            if (string.IsNullOrEmpty(currentGroup))
            {
                MsgBox.Show(this, I18n.T("csPickGroupRename"), I18n.T("csFriendMgr"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string name = Prompt(this, I18n.T("csRenameGroup"), I18n.T("csNewGroupName"), currentGroup);
            if (string.IsNullOrEmpty(name) || name == currentGroup) return;
            CsStore.RenameContactGroup(currentGroup, name);
            currentGroup = name;
            Reload();
            ChuanShu.RefreshProfile();
        }

        void DeleteGroup()
        {
            if (string.IsNullOrEmpty(currentGroup))
            {
                MsgBox.Show(this, I18n.T("csPickGroupFirst"), I18n.T("csFriendMgr"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MsgBox.Show(this, I18n.F("csDelGroupConfirm", currentGroup), I18n.T("csFriendMgr"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            CsStore.DeleteContactGroup(currentGroup);
            currentGroup = null;
            Reload();
            ChuanShu.RefreshProfile();
        }

        static string Prompt(IWin32Window owner, string title, string label, string initial)
        {
            Form f = new Form();
            f.Text = title;
            f.Icon = Ui.AppIcon();
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.MinimizeBox = false; f.MaximizeBox = false;
            f.ShowInTaskbar = false;
            f.ClientSize = new Size(Dpi.S(360), Dpi.S(150));
            f.BackColor = FQ.White;
            f.Font = new Font("Microsoft YaHei", 9f);
            Label l = new Label();
            l.Text = label; l.AutoSize = true; l.ForeColor = FQ.Text;
            l.Location = new Point(Dpi.S(18), Dpi.S(18));
            f.Controls.Add(l);
            TextBox t = new TextBox();
            t.Text = initial ?? "";
            t.SetBounds(Dpi.S(18), Dpi.S(44), Dpi.S(324), Dpi.S(25));
            f.Controls.Add(t);
            Button ok = new Button();
            ok.Text = I18n.T("csBtnOk"); ok.DialogResult = DialogResult.OK;
            ok.SetBounds(Dpi.S(176), Dpi.S(98), Dpi.S(78), Dpi.S(30));
            Button cancel = new Button();
            cancel.Text = I18n.T("csBtnCancel"); cancel.DialogResult = DialogResult.Cancel;
            cancel.SetBounds(Dpi.S(264), Dpi.S(98), Dpi.S(78), Dpi.S(30));
            f.Controls.Add(ok); f.Controls.Add(cancel);
            f.AcceptButton = ok; f.CancelButton = cancel;
            f.Shown += delegate { t.Focus(); t.SelectAll(); };
            return f.ShowDialog(owner) == DialogResult.OK ? t.Text.Trim() : null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && avatars != null) { avatars.Dispose(); avatars = null; }
            base.Dispose(disposing);
        }
    }

    // ===================== 飞秋 / 内网通 / IPMsg 兼容网关 =====================
    // 飞秋、内网通都以 IP Messenger 协议为基础：UDP 2425 做广播发现与文字消息，
    // 文件通过 SENDMSG 附件通告 + GETFILEDATA（对方 TCP 直连）传输，中文用系统 GBK 编码。
    // 本网关与自有 GGCS1 协议并行：自有协议仍走 UDP 2426 / TCP 2425 的长度帧，
    // 飞秋报文走 UDP 2425，原始文件流由 CsService 的 TCP 首包分流识别。
    static class CsIpmsg
    {
        const uint BR_ENTRY = 0x01, BR_EXIT = 0x02, ANSENTRY = 0x03, BR_ABSENCE = 0x04;
        const uint SENDMSG = 0x20, RECVMSG = 0x21;
        const uint READMSG = 0x30, ANSREADMSG = 0x32;
        const uint GETINFO = 0x40, SENDINFO = 0x41;
        const uint GETFILEDATA = 0x60, RELEASEFILES = 0x61;
        const uint SENDCHECKOPT = 0x00000100;   // 要求对方回 RECVMSG
        const uint BROADCASTOPT = 0x00000400;
        const uint MULTICASTOPT = 0x00000800;
        const uint READCHECKOPT = 0x00100000;
        const uint FILEATTACHOPT = 0x00200000;
        const uint FILE_DIR = 0x02;
        const uint CMD_MASK = 0x000000FF;

        static UdpClient udp;
        static Thread thread;
        static volatile bool running;
        static uint seq = (uint)(DateTime.Now.Ticks & 0x3FFFFFFF) + 1;
        static readonly object sync = new object();
        static Encoding enc;
        static long lastDirected;

        class PeerInfo { public string Ip, User, Host, Extra; public long Seen; }
        static Dictionary<string, PeerInfo> peers = new Dictionary<string, PeerInfo>();

        class Attach { public uint Id; public string Abs, Name; public long Size; public bool Image; }
        static Dictionary<uint, List<Attach>> offered = new Dictionary<uint, List<Attach>>();

        static Dictionary<uint, string> sentIds = new Dictionary<uint, string>();

        public static int Port { get { return AppData.CsCompatPort > 0 ? AppData.CsCompatPort : 2425; } }
        public static bool Running { get { return running; } }
        static Encoding Enc
        {
            get
            {
                if (enc == null) { try { enc = Encoding.GetEncoding(936); } catch { enc = Encoding.Default; } }
                return enc;
            }
        }

        public static string UidOf(string ip) { return ip + ":0"; }

        public static bool IsPeer(string uid)
        {
            if (string.IsNullOrEmpty(uid) || !uid.EndsWith(":0")) return false;
            lock (sync) return peers.ContainsKey(CsNet.IpOf(uid));
        }

        public static string PeerIp(string uid) { return CsNet.IpOf(uid); }

        // IPMsg 状态面板用
        public static int BoundPort;          // 实际绑定的源端口（2425 或降级后的随机端口）
        public static bool BoundOk;           // 是否成功绑到标准 2425
        public static int RecvCount;          // 收到的 IPMsg 报文计数
        public static List<string> PeerStatus()
        {
            List<string> r = new List<string>();
            lock (sync)
                foreach (KeyValuePair<string, PeerInfo> kv in peers)
                    r.Add(kv.Value.User + " @ " + kv.Key + (string.IsNullOrEmpty(kv.Value.Host) ? "" : "  (" + kv.Value.Host + ")"));
            return r;
        }
        public static void AnnounceNow() { try { Announce(true); } catch { } }

        static uint NextNo()
        {
            lock (sync) { seq++; if (seq == 0 || seq > 0x7FFFFFFF) seq = 1; return seq; }
        }

        static string HostName()
        {
            string host;
            try { host = Environment.MachineName; } catch { host = "PC"; }
            if (AppData.CsMacEncrypt)
            {
                uint h = 2166136261;
                foreach (char c in host) { h ^= c; h *= 16777619; }
                host = h.ToString("X8");
            }
            return "GGW-" + host.Replace(':', '_');
        }

        static string UserName() { return CsNet.DisplayName().Replace(':', '_'); }

        static string EntryExtra()
        {
            string s = "格格坞";
            if (!string.IsNullOrEmpty(AppData.CsSign)) s += "\0" + AppData.CsSign.Replace('\n', ' ');
            return s;
        }

        static string InfoExtra()
        {
            if (!AppData.CsShareInfo) return "";
            return "手机:" + AppData.CsMobile + ";邮箱:" + AppData.CsEmail
                + ";地址:" + AppData.CsAddress + ";其他:" + AppData.CsOther;
        }

        static string Build(uint no, uint cmd, string extra)
        {
            return "1:" + no + ":" + UserName() + ":" + HostName() + ":" + cmd + ":" + (extra ?? "");
        }

        static void SendTo(string ip, uint no, uint cmd, string extra)
        {
            try
            {
                byte[] b = Enc.GetBytes(Build(no, cmd, extra));
                // 必须复用已绑定 2425 的 socket：内网通 / 飞秋只响应源端口同为 2425 的 BR_ENTRY
                if (udp != null)
                {
                    udp.Send(b, b.Length, ip, Port);
                    return;
                }
            }
            catch { }
            try
            {
                byte[] b = Enc.GetBytes(Build(no, cmd, extra));
                using (UdpClient u = new UdpClient())
                {
                    u.EnableBroadcast = true;
                    u.Connect(ip, Port);
                    u.Send(b, b.Length);
                }
            }
            catch { }
        }

        static uint Send(string ip, uint cmd, string extra)
        {
            uint no = NextNo();
            SendTo(ip, no, cmd, extra);
            return no;
        }

        public static void Start()
        {
            if (running || !AppData.CsCompatEnabled) return;
            running = true;
            try
            {
                udp = new UdpClient();
                udp.ExclusiveAddressUse = false;
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
                udp.EnableBroadcast = true;
                BoundPort = Port; BoundOk = true;
            }
            catch
            {
                // 同机已运行飞秋且它独占 2425 时，退到随机源端口：仍可收飞秋的单播回执/消息
                try
                {
                    udp = new UdpClient();
                    udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
                    udp.EnableBroadcast = true;
                    try { BoundPort = ((IPEndPoint)udp.Client.LocalEndPoint).Port; } catch { BoundPort = 0; }
                    BoundOk = false;
                    try { AppData.Log("飞秋兼容：2425 被占用，降级为随机端口（同机飞秋独占时收不到其广播）"); } catch { }
                }
                catch { running = false; return; }
            }
            thread = new Thread(UdpListen);
            thread.IsBackground = true;
            thread.Start();
            Announce(true);
        }

        public static void Stop()
        {
            if (!running) return;
            try { Send(IPAddress.Broadcast.ToString(), BR_EXIT, UserName()); } catch { }
            running = false;
            try { if (udp != null) udp.Close(); } catch { }
            lock (sync)
            {
                foreach (string ip in new List<string>(peers.Keys)) CsService.CompatPeer(ip, "", "", "", true);
                peers.Clear(); offered.Clear(); sentIds.Clear();
            }
        }

        // 由 CsService 的 5 秒心跳调用：重新宣告、刷新兼容好友、清理超时
        public static void Tick()
        {
            if (!running) return;
            Announce(false);
            List<string> dead = new List<string>();
            long now = DateTime.Now.Ticks;
            lock (sync)
            {
                foreach (KeyValuePair<string, PeerInfo> kv in peers)
                    if (now - kv.Value.Seen > TimeSpan.TicksPerSecond * 90) dead.Add(kv.Key);
                foreach (string ip in dead)
                {
                    peers.Remove(ip);
                    CsService.CompatPeer(ip, "", "", "", true);
                }
                // 附件通告保留 10 分钟，避免无限堆积
                List<uint> old = new List<uint>();
                foreach (KeyValuePair<uint, List<Attach>> kv in offered) if (kv.Key + 100000 < seq) old.Add(kv.Key);
                foreach (uint k in old) offered.Remove(k);
            }
        }

        // 联系方式改动后立即补一轮通告，飞秋侧下次取资料即为新值
        public static void ReannounceInfo() { if (running) try { Announce(false); } catch { } }

        // 手动重新检索时由自有协议触发，强制补一轮定向通告
        public static void Rescan() { try { Announce(true); } catch { } }
        public static List<string> ExpandRangesPublic() { return ExpandRanges(); }

        static void Announce(bool forceDirected)
        {
            uint no = NextNo();
            uint cmd = BR_ENTRY;   // 纯 0x1，不带任何选项位：内网通只响应纯 BR_ENTRY
            string extra = EntryExtra();
            // 本网段广播保证首次发现；定向模式再逐个向已知好友/其它网段定向发送
            SendTo(IPAddress.Broadcast.ToString(), no, cmd, extra);
            if (AppData.CsBroadcastMode == "directed")
            {
                List<string> known = new List<string>();
                lock (sync) foreach (string k in peers.Keys) known.Add(k);
                foreach (string ip in known) SendTo(ip, no, cmd, extra);
            }
            if (AppData.CsSegmentRanges.Trim().Length > 0)
            {
                long now = DateTime.Now.Ticks;
                long gap = TimeSpan.TicksPerSecond * Math.Max(1, AppData.CsSegInterval);
                if (forceDirected || now - lastDirected > gap * 10)
                {
                    lastDirected = now;
                    List<string> ips = ExpandRanges();
                    if (ips.Count > 0)
                    {
                        Thread t = new Thread(new ParameterizedThreadStart(DirectedAnnounceObj));
                        t.IsBackground = true;
                        t.Start(new object[] { no, cmd, extra, ips });
                    }
                }
            }
        }

        static void DirectedAnnounceObj(object o)
        {
            object[] a = (object[])o;
            uint no = (uint)a[0], cmd = (uint)a[1];
            string extra = (string)a[2];
            List<string> ips = (List<string>)a[3];
            int batch = Math.Max(1, AppData.CsSegBatchIps);
            for (int i = 0; i < ips.Count && running; i += batch)
            {
                int end = Math.Min(ips.Count, i + batch);
                for (int j = i; j < end; j++) SendTo(ips[j], no, cmd, extra);
                Thread.Sleep(Math.Max(1, AppData.CsSegInterval) * 1000);
            }
        }

        // 解析「从-到;从-到」网段，按每次发送的 IP 数上限展开
        static List<string> ExpandRanges()
        {
            List<string> list = new List<string>();
            int cap = Math.Max(1, AppData.CsSegBatchIps) * 8;
            foreach (string seg in AppData.CsSegmentRanges.Split(';', ',', '\n'))
            {
                string s = seg.Trim();
                if (s.Length == 0) continue;
                int dash = s.IndexOf('-');
                if (dash <= 0) continue;
                IPAddress a, b;
                if (!IPAddress.TryParse(s.Substring(0, dash).Trim(), out a)) continue;
                if (!IPAddress.TryParse(s.Substring(dash + 1).Trim(), out b)) continue;
                uint x = IpNum(a), y = IpNum(b);
                if (x == 0 || y == 0 || y < x) continue;
                for (uint v = x; v <= y && list.Count < cap; v++) list.Add(IpStr(v));
                if (list.Count >= cap) break;
            }
            return list;
        }

        static bool TryHex(string s, out uint v)
        {
            if (uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out v)) return true;
            return uint.TryParse(s, out v);
        }
        static bool TryHexLong(string s, out long v)
        {
            if (long.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out v)) return true;
            return long.TryParse(s, out v);
        }

        static uint IpNum(IPAddress a)
        {
            byte[] b = a.GetAddressBytes();
            if (b.Length != 4) return 0;
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }
        static string IpStr(uint v)
        {
            return ((v >> 24) & 255) + "." + ((v >> 16) & 255) + "." + ((v >> 8) & 255) + "." + (v & 255);
        }

        // 同机运行飞秋时源 IP 也是本机 IP，不能据此过滤；靠主机名前缀 GGW- 区分自有报文
        static bool IsLocal(string ip)
        {
            return ip == "127.0.0.1";
        }

        static void UdpListen()
        {
            IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
            while (running)
            {
                try
                {
                    byte[] buf = udp.Receive(ref ep);
                    try { RecvCount++; } catch { }
                    Parse(Enc.GetString(buf), ep.Address.ToString());
                }
                catch (ThreadAbortException) { break; }
                catch { if (!running) break; Thread.Sleep(100); }
            }
        }

        static void Parse(string text, string ip)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] p = text.Split(new char[] { ':' }, 6);
            if (p.Length < 6 || !p[0].StartsWith("1")) return;             // 版本 1 或 1@... 变体
            if (p[3].StartsWith("GGW-", StringComparison.OrdinalIgnoreCase)) return; // 自己或其他格格坞实例
            if (IsLocal(ip)) return;
            if (!CsNet.MatchSubnet(UidOf(ip))) return;   // 网段限制同样作用于飞秋好友
            uint cmd;
            if (!uint.TryParse(p[4], out cmd)) return;
            uint no; uint.TryParse(p[1], out no);
            uint op = cmd & CMD_MASK;
            string extra = p[5];
            switch (op)
            {
                case BR_ENTRY:
                case ANSENTRY:
                case BR_ABSENCE:
                    UpsertPeer(ip, p[2], p[3], extra, no);
                    if (op == BR_ENTRY) SendTo(ip, NextNo(), ANSENTRY, EntryExtra());
                    break;
                case BR_EXIT:
                    lock (sync) peers.Remove(ip);
                    CsService.CompatPeer(ip, "", "", "", true);
                    break;
                case SENDMSG:
                    OnSendMsg(ip, p[2], no, cmd, extra);
                    break;
                case RECVMSG:
                    break;
                case READMSG:
                case ANSREADMSG:
                    OnReadMsg(ip, no, extra);
                    break;
                case GETINFO:
                    if (AppData.CsShareInfo) SendTo(ip, NextNo(), SENDINFO, InfoExtra());
                    break;
                case GETFILEDATA:
                    // 标准中 GETFILEDATA 走 TCP 命令包，UDP 分支留作兼容少数变体
                    OnGetFileData(ip, extra, null);
                    break;
                case RELEASEFILES:
                    break;
            }
        }

        static void UpsertPeer(string ip, string user, string host, string extra, uint pkt)
        {
            string sign = "";
            int z = extra.IndexOf('\0');
            if (z >= 0) sign = extra.Substring(z + 1);
            else if (extra.Length > 0 && extra.Length < 80) sign = extra;
            bool isNew;
            lock (sync)
            {
                PeerInfo pi;
                isNew = !peers.TryGetValue(ip, out pi);
                if (isNew) { pi = new PeerInfo(); peers[ip] = pi; }
                pi.Ip = ip; pi.User = user; pi.Host = host; pi.Extra = extra;
                pi.Seen = DateTime.Now.Ticks;
            }
            string name = string.IsNullOrEmpty(user) ? ip : user;
            CsService.CompatPeer(ip, name, host, sign, false);
            if (isNew) CsService.OnlineArrived(ip, name);   // 飞秋兼容发现：同样走上线提醒（内含开关/静默/去重）
        }

        static void OnSendMsg(string ip, string user, uint no, uint cmd, string extra)
        {
            if ((cmd & SENDCHECKOPT) != 0) SendTo(ip, NextNo(), RECVMSG, no.ToString());
            string body = extra ?? "";
            string files = "";
            int z = body.IndexOf('\0');
            if (z >= 0) { files = body.Substring(z + 1); body = body.Substring(0, z); }
            if ((cmd & FILEATTACHOPT) != 0 || files.Length > 0) ParseFiles(ip, no, files);
            if (body.Length == 0) return;
            CsMessage m = new CsMessage();
            m.Type = "Chat"; m.From = UidOf(ip); m.To = CsNet.Uid();
            m.Text = body; m.Name = string.IsNullOrEmpty(user) ? ip : user;
            m.Id = Guid.NewGuid().ToString("N");
            CsService.InjectIncoming(m);
            // 对方要求已读回执，且我方允许查看已读状态时回复 READMSG
            if ((cmd & READCHECKOPT) != 0 && AppData.CsReadReceipt)
                SendTo(ip, NextNo(), READMSG | READCHECKOPT, no.ToString());
        }

        static void ParseFiles(string ip, uint pkt, string files)
        {
            foreach (string raw in files.Split('\a'))
            {
                if (raw.Trim().Length == 0) continue;
                string[] a = raw.Split(new char[] { ':' }, 5);
                if (a.Length < 3) continue;
                uint fid; long size;
                if (!TryHex(a[0], out fid)) continue;
                if (!TryHexLong(a[2], out size)) continue;
                string name = a[1].Replace("::", ":");
                if (a.Length >= 5)
                {
                    uint attr;
                    if (!uint.TryParse(a[4], System.Globalization.NumberStyles.HexNumber, null, out attr)) uint.TryParse(a[4], out attr);
                    if ((attr & FILE_DIR) != 0) continue; // 目录由对方按 GETDIRFILES 展开
                }
                if (name.Length == 0) continue;
                CsMessage offer = new CsMessage();
                offer.Type = "FileOffer"; offer.From = UidOf(ip); offer.To = CsNet.Uid();
                offer.FileName = name; offer.FileSize = size;
                offer.Extra = pkt + "|" + fid;
                offer.Id = Guid.NewGuid().ToString("N");
                CsService.InjectFileOffer(offer);
            }
        }

        static void OnReadMsg(string ip, uint no, string extra)
        {
            uint orig = no;
            uint v;
            if (!string.IsNullOrEmpty(extra) && uint.TryParse(extra.Trim(), out v)) orig = v;
            string id;
            lock (sync) { if (!sentIds.TryGetValue(orig, out id)) return; sentIds.Remove(orig); }
            HashSet<string> ids = new HashSet<string>();
            ids.Add(id);
            CsStore.MarkRead(UidOf(ip), ids);
            CsMessage ack = new CsMessage();
            ack.Type = "ReadAck"; ack.Extra = id; ack.From = UidOf(ip); ack.To = CsNet.Uid();
            CsService.RaiseMessage(ack);
        }

        // ---------- 接收飞秋发来的文件（含图片文件）----------
        // 标准：接收方主动 TCP 连到发送方 2425，写入 GETFILEDATA 命令包，然后在同一连接读原始字节
        public static void RequestFile(CsMessage offer)
        {
            string ip = CsNet.IpOf(offer.From);
            string[] a = (offer.Extra ?? "").Split('|');
            uint pkt, fid;
            if (a.Length < 2 || !uint.TryParse(a[0], out pkt) || !uint.TryParse(a[1], out fid)) return;
            string sub = CsNet.ArchiveSub(offer.From, offer.Name);
            string baseDir = CsNet.SaveDir();
            if (sub.Length > 0) { baseDir = Path.Combine(baseDir, sub); try { Directory.CreateDirectory(baseDir); } catch { } }
            string full = Path.Combine(baseDir, CsService.CompatSafeRelative(offer.FileName));
            long offset = 0;
            if (AppData.CsResumeEnabled && offer.FileSize > (long)AppData.CsResumeKB * 1024 && File.Exists(full))
            {
                long ex = new FileInfo(full).Length;
                if (ex < offer.FileSize) offset = ex;
            }
            Thread t = new Thread(new ParameterizedThreadStart(PullFileObj));
            t.IsBackground = true;
            t.Start(new object[] { ip, pkt, fid, offset, full, offer.FileName, offer.FileSize, sub });
        }

        static void PullFileObj(object o)
        {
            object[] a = (object[])o;
            string ip = (string)a[0]; uint pkt = (uint)a[1]; uint fid = (uint)a[2];
            long offset = (long)a[3]; string full = (string)a[4];
            string name = (string)a[5]; long size = (long)a[6];
            TcpClient c = null;
            try
            {
                c = new TcpClient(ip, Port);
                c.ReceiveTimeout = 30000;
                NetworkStream ns = c.GetStream();
                string extra = pkt.ToString("X") + ":" + fid.ToString("X") + ":" + offset.ToString("X") + "\0";
                byte[] req = Enc.GetBytes(Build(NextNo(), GETFILEDATA, extra));
                ns.Write(req, 0, req.Length);
                ns.Flush();
                string dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                using (FileStream fs = new FileStream(full, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read))
                {
                    if (fs.Length > offset) fs.SetLength(offset);
                    fs.Seek(offset, SeekOrigin.Begin);
                    int bufSize = Math.Max(1024, Math.Min(1048576, AppData.CsRecvBuf));
                    byte[] buf = new byte[bufSize];
                    long remain = size - offset;
                    while (remain > 0)
                    {
                        int r = ns.Read(buf, 0, (int)Math.Min(buf.Length, remain));
                        if (r <= 0) break;
                        fs.Write(buf, 0, r);
                        remain -= r;
                    }
                }
                CsMessage done = new CsMessage();
                done.Type = "FileDone"; done.From = UidOf(ip); done.To = CsNet.Uid();
                done.FileName = name; done.FileSize = size;
                string psub = a.Length > 7 ? ((string)a[7] ?? "") : "";
                done.Extra = psub.Length > 0 ? "arc:" + psub : "";
                done.Id = Guid.NewGuid().ToString("N");
                CsStore.Add(done);
                CsService.RaiseMessage(done);
            }
            catch { }
            finally { try { if (c != null) c.Close(); } catch { } }
        }

        // 飞秋 / 内网通作为接收方连到我们的 TCP 2425，发来 GETFILEDATA 命令包
        public static void HandleTcpCommand(NetworkStream ns, byte[] first, string ip)
        {
            try
            {
                List<byte> buf = new List<byte>(first);
                byte[] one = new byte[1];
                try { ns.ReadTimeout = 1200; } catch { }
                while (buf.Count < 8192)
                {
                    int r;
                    try { r = ns.Read(one, 0, 1); } catch { break; }
                    if (r <= 0) break;
                    if (one[0] == 0) break;
                    buf.Add(one[0]);
                }
                string text = Enc.GetString(buf.ToArray());
                string[] p = text.Split(new char[] { ':' }, 6);
                if (p.Length < 6) return;
                uint cmd;
                if (!uint.TryParse(p[4], out cmd)) return;
                if ((cmd & CMD_MASK) == GETFILEDATA) OnGetFileData(ip, p[5], ns);
            }
            catch { }
        }

        // 我方是发送方：把被请求的文件原始字节写回同一条 TCP 连接
        static void OnGetFileData(string ip, string extra, NetworkStream ns)
        {
            string[] a = (extra ?? "").Replace("\0", "").Trim().Split(':');
            uint pkt, fid; long offset = 0;
            if (a.Length < 2 || !TryHex(a[0], out pkt) || !TryHex(a[1], out fid)) return;
            if (a.Length > 2) TryHexLong(a[2], out offset);
            Attach at = null;
            lock (sync)
            {
                List<Attach> list;
                if (offered.TryGetValue(pkt, out list))
                    foreach (Attach x in list) if (x.Id == fid) { at = x; break; }
            }
            if (at == null || !File.Exists(at.Abs)) return;
            if (ns != null) { PushFile(ns, at, offset); return; }
            // UDP 变体兜底：主动连过去推数据
            Thread t = new Thread(new ParameterizedThreadStart(PushFileObj));
            t.IsBackground = true;
            t.Start(new object[] { ip, at, offset });
        }

        static void PushFileObj(object o)
        {
            object[] a = (object[])o;
            string ip = (string)a[0]; Attach at = (Attach)a[1]; long offset = (long)a[2];
            TcpClient c = null;
            try
            {
                c = new TcpClient(ip, Port);
                PushFile(c.GetStream(), at, offset);
            }
            catch { }
            finally { try { if (c != null) c.Close(); } catch { } }
        }

        static void PushFile(NetworkStream ns, Attach at, long offset)
        {
            if (offset < 0 || offset > at.Size) offset = 0;
            try
            {
                int bufSize = at.Image ? Math.Max(64, Math.Min(8192, AppData.CsImageSeg))
                                       : Math.Max(1024, Math.Min(1048576, AppData.CsSendBuf));
                using (FileStream fs = new FileStream(at.Abs, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    fs.Seek(offset, SeekOrigin.Begin);
                    byte[] buf = new byte[bufSize];
                    long remain = at.Size - offset;
                    while (remain > 0)
                    {
                        int r = fs.Read(buf, 0, (int)Math.Min(buf.Length, remain));
                        if (r <= 0) break;
                        ns.Write(buf, 0, r);
                        remain -= r;
                        if (AppData.CsSpeedLimit > 0) Thread.Sleep(Math.Min(200, AppData.CsSpeedLimit / 10));
                    }
                    ns.Flush();
                }
            }
            catch { }
        }

        // ---------- 发文字 / 广播 / 文件（图片按附件文件发送）----------
        public static bool SendChat(string uid, string text, CsMessage own)
        {
            string ip = CsNet.IpOf(uid);
            uint no = NextNo();
            uint cmd = SENDMSG | SENDCHECKOPT;
            if (AppData.CsReadReceipt) cmd |= READCHECKOPT;
            SendTo(ip, no, cmd, (text ?? "") + "\0");
            if (own != null && own.Id.Length > 0) lock (sync) sentIds[no] = own.Id;
            return true;
        }

        public static void SendBroadcast(string text)
        {
            uint cmd = SENDMSG | BROADCASTOPT;
            Send(IPAddress.Broadcast.ToString(), cmd, (text ?? "") + "\0");
            IPAddress mc;
            if (IPAddress.TryParse(AppData.CsGroupCast, out mc))
                Send(AppData.CsGroupCast, SENDMSG | MULTICASTOPT, (text ?? "") + "\0");
        }

        static bool IsImageName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return n.EndsWith(".jpg") || n.EndsWith(".jpeg") || n.EndsWith(".png")
                || n.EndsWith(".gif") || n.EndsWith(".bmp") || n.EndsWith(".webp");
        }

        public static bool SendFile(string uid, string path)
        {
            string ip = CsNet.IpOf(uid);
            List<Attach> list = new List<Attach>();
            if (File.Exists(path))
            {
                FileInfo fi = new FileInfo(path);
                list.Add(new Attach { Abs = path, Name = fi.Name, Size = fi.Length, Image = IsImageName(fi.Name) });
            }
            else if (Directory.Exists(path))
            {
                string root = path.TrimEnd('\\', '/');
                string baseName = Path.GetFileName(root);
                string[] files;
                try { files = Directory.GetFiles(root, "*.*", SearchOption.AllDirectories); } catch { return false; }
                foreach (string f in files)
                {
                    string rel = f.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
                    FileInfo fi = new FileInfo(f);
                    list.Add(new Attach { Abs = f, Name = baseName + "/" + rel, Size = fi.Length, Image = IsImageName(f) });
                }
            }
            if (list.Count == 0) return false;
            uint pkt = NextNo();
            StringBuilder sb = new StringBuilder();
            sb.Append('\0');
            for (int i = 0; i < list.Count; i++)
            {
                Attach at = list[i];
                at.Id = (uint)i;
                long mt = 0;
                try { mt = (new FileInfo(at.Abs).LastWriteTimeUtc - new DateTime(1970, 1, 1)).TotalSeconds < 0 ? 0 : (long)(new FileInfo(at.Abs).LastWriteTimeUtc - new DateTime(1970, 1, 1)).TotalSeconds; } catch { }
                // IPMsg 附件：size / mtime / attr 均为十六进制，文件名里的 : 转义为 ::
                sb.Append(at.Id.ToString("X")).Append(':').Append(at.Name.Replace(":", "::")).Append(':')
                  .Append(at.Size.ToString("X")).Append(':').Append(mt.ToString("X")).Append(":1").Append('\a');
            }
            lock (sync) offered[pkt] = list;
            int retry = Math.Max(1, AppData.CsImageRetry);
            // 图片等大附件按配置重发通告，减少 UDP 丢包导致的漏收
            bool anyImage = false;
            foreach (Attach at in list) if (at.Image) { anyImage = true; break; }
            if (!anyImage) retry = 1;
            for (int i = 0; i < retry; i++) SendTo(ip, pkt, SENDMSG | FILEATTACHOPT | SENDCHECKOPT, sb.ToString());
            foreach (Attach at in list)
            {
                CsMessage m = new CsMessage();
                m.Type = "FileOffer"; m.From = CsNet.Uid(); m.To = uid;
                m.FileName = at.Name; m.FileSize = at.Size; m.Id = Guid.NewGuid().ToString("N");
                CsStore.Add(m);
                CsService.RaiseMessage(m);
            }
            return true;
        }
    }

}



