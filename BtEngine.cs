// 格格极磁 · BitTorrent / 磁力下载引擎（独立模块，纯 .NET 3.5 API 自写实现）
// 协议：BEncode(BEP3) / Magnet(BEP9 ut_metadata) / Extension(BEP10) / Peer Wire(BEP3) / HTTP Tracker
// 未使用任何第三方库或 GPL 源码；为格格坞下载模块自研。
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace DesktopGrids
{
    // ---------------- BEncode 编解码 ----------------
    static class BtEncode
    {
        public static byte[] Encode(object o)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                Write(ms, o);
                return ms.ToArray();
            }
        }

        static void Write(Stream s, object o)
        {
            if (o is int || o is long)
            {
                byte[] b = Encoding.ASCII.GetBytes("i" + o.ToString() + "e");
                s.Write(b, 0, b.Length);
            }
            else if (o is byte[])
            {
                byte[] d = (byte[])o;
                byte[] h = Encoding.ASCII.GetBytes(d.Length + ":");
                s.Write(h, 0, h.Length);
                s.Write(d, 0, d.Length);
            }
            else if (o is string)
            {
                Write(s, Encoding.UTF8.GetBytes((string)o));
            }
            else if (o is IList<object>)
            {
                s.WriteByte((byte)'l');
                foreach (object x in (IList<object>)o) Write(s, x);
                s.WriteByte((byte)'e');
            }
            else if (o is IDictionary<string, object>)
            {
                s.WriteByte((byte)'d');
                SortedDictionary<string, object> sd = new SortedDictionary<string, object>((IDictionary<string, object>)o);
                foreach (KeyValuePair<string, object> kv in sd)
                {
                    Write(s, Encoding.UTF8.GetBytes(kv.Key));
                    Write(s, kv.Value);
                }
                s.WriteByte((byte)'e');
            }
            else if (o is Dictionary<string, object>)
            {
                Write(s, (IDictionary<string, object>)o);
            }
        }

        public static object Decode(byte[] buf, ref int pos)
        {
            if (pos >= buf.Length) return null;
            byte c = buf[pos];
            if (c == (byte)'i')
            {
                int e = IndexOf(buf, (byte)'e', pos + 1);
                if (e < 0) return null;
                string n = Encoding.ASCII.GetString(buf, pos + 1, e - pos - 1);
                pos = e + 1;
                long v;
                if (long.TryParse(n, out v)) return v;
                return null;
            }
            if (c == (byte)'l')
            {
                pos++;
                List<object> list = new List<object>();
                while (pos < buf.Length && buf[pos] != (byte)'e')
                {
                    object x = Decode(buf, ref pos);
                    if (x == null) break;
                    list.Add(x);
                }
                pos++;
                return list;
            }
            if (c == (byte)'d')
            {
                pos++;
                Dictionary<string, object> dict = new Dictionary<string, object>();
                while (pos < buf.Length && buf[pos] != (byte)'e')
                {
                    object k = Decode(buf, ref pos);
                    object v = Decode(buf, ref pos);
                    if (k == null || v == null) break;
                    dict[Key(k)] = v;
                }
                pos++;
                return dict;
            }
            // 字符串: <len>:<bytes>
            int colon = IndexOf(buf, (byte)':', pos);
            if (colon < 0) return null;
            int len;
            if (!int.TryParse(Encoding.ASCII.GetString(buf, pos, colon - pos), out len) || len < 0 || colon + 1 + len > buf.Length) return null;
            byte[] data = new byte[len];
            Buffer.BlockCopy(buf, colon + 1, data, 0, len);
            pos = colon + 1 + len;
            return data;
        }

        static string Key(object k)
        {
            if (k is byte[]) return Encoding.UTF8.GetString((byte[])k);
            return k == null ? "" : k.ToString();
        }

        static int IndexOf(byte[] b, byte v, int from)
        {
            for (int i = from; i < b.Length; i++) if (b[i] == v) return i;
            return -1;
        }

        public static Dictionary<string, object> Dict(object o) { return o as Dictionary<string, object>; }
        public static byte[] Bytes(object o) { return o as byte[]; }
        public static long Int(object o)
        {
            if (o is long) return (long)o;
            if (o is int) return (int)o;
            long v; if (o != null && long.TryParse(o.ToString(), out v)) return v;
            return 0;
        }
    }

    // ---------------- Magnet 链接解析 ----------------
    class BtMagnet
    {
        public string InfoHashHex = "";
        public byte[] InfoHash;
        public string Name = "";
        public long Size = 0;
        public List<string> Trackers = new List<string>();

        public static BtMagnet Parse(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            if (url.IndexOf("magnet:?", StringComparison.OrdinalIgnoreCase) < 0) return null;
            BtMagnet m = new BtMagnet();
            string q = url;
            int qm = q.IndexOf('?');
            if (qm >= 0) q = q.Substring(qm + 1);
            string[] parts = q.Split('&');
            foreach (string part in parts)
            {
                int eq = part.IndexOf('=');
                if (eq < 0) continue;
                string k = Uri.UnescapeDataString(part.Substring(0, eq)).ToLowerInvariant();
                string v = Uri.UnescapeDataString(part.Substring(eq + 1));
                if (k == "xt")
                {
                    string s = v;
                    int bi = s.IndexOf("btih:", StringComparison.OrdinalIgnoreCase);
                    if (bi >= 0)
                    {
                        s = s.Substring(bi + 5);
                        if (s.Length == 40)
                        {
                            try { m.InfoHash = Hex(s); m.InfoHashHex = s.ToLowerInvariant(); }
                            catch { }
                        }
                        else if (s.Length == 32)
                        {
                            // Base32 infohash
                            try { m.InfoHash = Base32(s); m.InfoHashHex = ToHex(m.InfoHash); }
                            catch { }
                        }
                    }
                }
                else if (k == "dn") m.Name = v;
                else if (k == "xl") { long x; if (long.TryParse(v, out x)) m.Size = x; }
                else if (k == "tr")
                {
                    if (!m.Trackers.Contains(v)) m.Trackers.Add(v);
                }
            }
            return m.InfoHash != null ? m : null;
        }

        static byte[] Hex(string s)
        {
            byte[] b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16);
            return b;
        }

        static byte[] Base32(string s)
        {
            const string A = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            List<byte> bits = new List<byte>();
            foreach (char c in s.ToUpperInvariant())
            {
                int v = A.IndexOf(c);
                if (v < 0) continue;
                for (int i = 4; i >= 0; i--) bits.Add((byte)((v >> i) & 1));
            }
            byte[] outb = new byte[bits.Count / 8];
            for (int i = 0; i < outb.Length; i++)
            {
                int v = 0;
                for (int j = 0; j < 8; j++) v = (v << 1) | bits[i * 8 + j];
                outb[i] = (byte)v;
            }
            return outb;
        }

        public static string ToHex(byte[] b)
        {
            StringBuilder sb = new StringBuilder();
            foreach (byte x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }
    }

    // ---------------- Torrent 元数据（从 ut_metadata 得到 info 字典）----------------
    class BtMeta
    {
        public string Name = "";
        public long PieceLength = 0;
        public byte[] PieceHashes;    // 每 20 字节一个 SHA1
        public int PieceCount = 0;
        public long TotalLength = 0;
        public List<KeyValuePair<string, long>> Files = new List<KeyValuePair<string, long>>(); // 相对路径, 长度
        public bool MultiFile = false;

        public static BtMeta FromInfoDict(Dictionary<string, object> info)
        {
            BtMeta m = new BtMeta();
            object nm;
            if (info.TryGetValue("name", out nm)) m.Name = Encoding.UTF8.GetString(BtEncode.Bytes(nm) ?? new byte[0]);
            m.PieceLength = BtEncode.Int(info.ContainsKey("piece length") ? info["piece length"] : null);
            m.PieceHashes = BtEncode.Bytes(info.ContainsKey("pieces") ? info["pieces"] : null) ?? new byte[0];
            m.PieceCount = m.PieceHashes.Length / 20;
            object files;
            if (info.TryGetValue("files", out files) && files is List<object>)
            {
                m.MultiFile = true;
                foreach (object fo in (List<object>)files)
                {
                    Dictionary<string, object> fd = BtEncode.Dict(fo);
                    if (fd == null) continue;
                    long len = BtEncode.Int(fd.ContainsKey("length") ? fd["length"] : null);
                    List<string> path = new List<string>();
                    object po;
                    if (fd.TryGetValue("path", out po) && po is List<object>)
                        foreach (object p in (List<object>)po)
                            path.Add(Encoding.UTF8.GetString(BtEncode.Bytes(p) ?? new byte[0]));
                    m.Files.Add(new KeyValuePair<string, long>(string.Join("\\", path.ToArray()), len));
                    m.TotalLength += len;
                }
            }
            else
            {
                object len;
                if (info.TryGetValue("length", out len)) m.TotalLength = BtEncode.Int(len);
                m.Files.Add(new KeyValuePair<string, long>(m.Name, m.TotalLength));
            }
            return m;
        }

        public long PieceSize(int index)
        {
            long start = (long)index * PieceLength;
            return Math.Min(PieceLength, TotalLength - start);
        }

        // 该 piece 覆盖的文件映射: 返回 (相对路径, 文件内偏移, 本段长度)
        public List<BtFileSlice> SlicesOfPiece(int index)
        {
            List<BtFileSlice> res = new List<BtFileSlice>();
            long start = (long)index * PieceLength;
            long end = Math.Min(TotalLength, start + PieceLength);
            long cursor = 0;
            foreach (KeyValuePair<string, long> f in Files)
            {
                long fStart = cursor, fEnd = cursor + f.Value;
                if (fEnd > start && fStart < end)
                {
                    long s = Math.Max(start, fStart) - fStart;
                    long len = Math.Min(end, fEnd) - Math.Max(start, fStart);
                    res.Add(new BtFileSlice(f.Key, s, len));
                }
                cursor = fEnd;
            }
            return res;
        }
    }

    class BtFileSlice
    {
        public string RelPath;
        public long Offset;
        public long Length;
        public BtFileSlice(string p, long o, long l) { RelPath = p; Offset = o; Length = l; }
    }

    // ---------------- .torrent 文件解析 ----------------
    class BtTorrent
    {
        public byte[] InfoHash;
        public string InfoHashHex = "";
        public BtMeta Meta;
        public List<string> Trackers = new List<string>();

        public static BtTorrent Load(string path)
        {
            try
            {
                byte[] buf = File.ReadAllBytes(path);
                int p = 0;
                Dictionary<string, object> root = BtEncode.Dict(BtEncode.Decode(buf, ref p));
                if (root == null) return null;
                object infoObj;
                if (!root.TryGetValue("info", out infoObj)) return null;
                Dictionary<string, object> info = BtEncode.Dict(infoObj);
                if (info == null) return null;
                byte[] infoBytes = BtEncode.Encode(info);
                BtTorrent t = new BtTorrent();
                using (SHA1 sha = SHA1.Create()) t.InfoHash = sha.ComputeHash(infoBytes);
                t.InfoHashHex = BtMagnet.ToHex(t.InfoHash);
                t.Meta = BtMeta.FromInfoDict(info);
                object a;
                if (root.TryGetValue("announce", out a)) AddTracker(t.Trackers, BtEncode.Bytes(a));
                object al;
                if (root.TryGetValue("announce-list", out al) && al is List<object>)
                    foreach (object tier in (List<object>)al)
                    {
                        List<object> tl = tier as List<object>;
                        if (tl == null) continue;
                        foreach (object tr in tl) AddTracker(t.Trackers, BtEncode.Bytes(tr));
                    }
                return t;
            }
            catch { return null; }
        }

        static void AddTracker(List<string> list, byte[] b)
        {
            if (b == null) return;
            string s = Encoding.UTF8.GetString(b).Trim();
            if (s.Length > 0 && !list.Contains(s)) list.Add(s);
        }
    }

    // ---------------- HTTP Tracker ----------------
    static class BtTracker
    {
        public static readonly string[] PublicTrackers = {
            "http://tracker.opentrackr.org:1337/announce",
            "http://tracker.opentrackr.org:6969/announce",
            "http://open.stealth.si:80/announce",
            "http://tracker.torrent.eu.org:451/announce",
            "http://tracker.theoks.net:6969/announce",
            "http://bt1.archive.org:6969/announce",
            "http://tracker.ccc.de/announce",
            "http://tracker.openbittorrent.com:80/announce",
            "http://www.warez-scene.com:2710/announce",
            "http://tracker.bt4g.com:2710/announce",
            "http://tracker.dler.org:6969/announce",
            "udp://tracker.opentrackr.org:1337/announce",
            "udp://open.stealth.si:80/announce",
            "udp://tracker.torrent.eu.org:451/announce",
            "udp://exodus.desync.com:6969/announce",
            "udp://tracker.openbittorrent.com:6969/announce",
        };

        static string PeerId()
        {
            return "-GG0010-" + Guid.NewGuid().ToString("N").Substring(0, 12);
        }

        // 返回 peer 列表 (host, port)；id 用于向 tracker 标识自己（支持 http/https 与 udp://）
        public static List<string[]> Query(string announce, byte[] infoHash, long left, out string peerId)
        {
            return Query(announce, infoHash, left, out peerId, 6881);
        }

        public static List<string[]> Query(string announce, byte[] infoHash, long left, out string peerId, int listenPort)
        {
            peerId = PeerId();
            if (announce != null && announce.StartsWith("udp://", StringComparison.OrdinalIgnoreCase))
                return QueryUdp(announce, infoHash, left, peerId, listenPort);
            return QueryHttp(announce, infoHash, left, ref peerId, listenPort);
        }

        // UDP Tracker 协议（BEP15）：connect → announce
        static List<string[]> QueryUdp(string announce, byte[] infoHash, long left, string peerId, int listenPort)
        {
            List<string[]> result = new List<string[]>();
            UdpClient udp = null;
            try
            {
                Uri u = new Uri(announce);
                string host = u.Host;
                int port = u.Port > 0 ? u.Port : 80;
                udp = new UdpClient();
                udp.Client.ReceiveTimeout = 5000;
                udp.Connect(host, port);
                Random rnd = new Random();
                int tid = rnd.Next(1, int.MaxValue);
                byte[] conn = new byte[16];
                Write64(conn, 0, 0x41727101980L);
                Write32(conn, 8, 0);
                Write32(conn, 12, tid);
                udp.Send(conn, conn.Length);
                IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                byte[] resp = udp.Receive(ref ep);
                if (resp == null || resp.Length < 16 || Read32(resp, 0) != 0 || Read32(resp, 4) != tid) return result;
                long connId = Read64(resp, 8);

                byte[] req = new byte[98];
                Write64(req, 0, connId);
                Write32(req, 8, 1);                 // announce
                Write32(req, 12, ++tid);
                Buffer.BlockCopy(infoHash, 0, req, 16, 20);
                byte[] pid = Encoding.ASCII.GetBytes(peerId);
                Buffer.BlockCopy(pid, 0, req, 36, Math.Min(20, pid.Length));
                Write64(req, 56, 0);                // downloaded
                Write64(req, 64, left < 0 ? 0 : left); // left
                Write64(req, 72, 0);                // uploaded
                Write32(req, 80, 2);                // started
                Write32(req, 84, 0);                // ip
                Write32(req, 88, rnd.Next());       // key
                Write32(req, 92, -1);               // num_want
                int lp = listenPort > 0 ? listenPort : 6881;
                req[96] = (byte)(lp >> 8); req[97] = (byte)(lp & 0xff);
                udp.Send(req, req.Length);
                resp = udp.Receive(ref ep);
                if (resp == null || resp.Length < 20 || Read32(resp, 0) != 1 || Read32(resp, 4) != tid) return result;
                int pos = 20;
                while (pos + 6 <= resp.Length)
                {
                    string ip = resp[pos] + "." + resp[pos + 1] + "." + resp[pos + 2] + "." + resp[pos + 3];
                    int prt = (resp[pos + 4] << 8) | resp[pos + 5];
                    if (ip != "0.0.0.0" && prt > 0) result.Add(new string[] { ip, prt.ToString() });
                    pos += 6;
                }
            }
            catch { }
            finally { try { if (udp != null) udp.Close(); } catch { } }
            return result;
        }

        static void Write32(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
        static void Write64(byte[] b, int o, long v) { Write32(b, o, (int)(v >> 32)); Write32(b, o + 4, (int)v); }
        static int Read32(byte[] b, int o) { return (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]; }
        static long Read64(byte[] b, int o) { return ((long)Read32(b, o) << 32) | (uint)Read32(b, o + 4); }

        static List<string[]> QueryHttp(string announce, byte[] infoHash, long left, ref string peerId, int listenPort)
        {
            List<string[]> result = new List<string[]>();
            try
            {
                StringBuilder sb = new StringBuilder(announce);
                sb.Append(announce.IndexOf('?') >= 0 ? "&" : "?");
                sb.Append("info_hash=").Append(UrlEncode(infoHash));
                sb.Append("&peer_id=").Append(UrlEncode(Encoding.ASCII.GetBytes(peerId)));
                sb.Append("&port=").Append(listenPort > 0 ? listenPort : 6881).Append("&uploaded=0&downloaded=0");
                sb.Append("&left=").Append(left < 0 ? 0 : left);
                sb.Append("&compact=1&numwant=200&event=started");

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(sb.ToString());
                req.Timeout = 8000;
                req.ReadWriteTimeout = 10000;
                req.UserAgent = "BitTorrent/7.0 (GeGeWu)";
                req.ServicePoint.ConnectionLimit = 16;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream st = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[16384];
                    int n;
                    while ((n = st.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                    byte[] data = ms.ToArray();
                    int p = 0;
                    object root = BtEncode.Decode(data, ref p);
                    Dictionary<string, object> d = BtEncode.Dict(root);
                    if (d == null) return result;
                    object peersObj;
                    if (d.TryGetValue("peers", out peersObj))
                    {
                        byte[] peers = BtEncode.Bytes(peersObj);
                        if (peers != null)
                        {
                            for (int i = 0; i + 5 < peers.Length; i += 6)
                            {
                                string ip = peers[i] + "." + peers[i + 1] + "." + peers[i + 2] + "." + peers[i + 3];
                                int port = (peers[i + 4] << 8) | peers[i + 5];
                                if (ip != "0.0.0.0" && port > 0) result.Add(new string[] { ip, port.ToString() });
                            }
                        }
                    }
                }
            }
            catch { }
            return result;
        }

        static string UrlEncode(byte[] b)
        {
            StringBuilder sb = new StringBuilder();
            foreach (byte x in b)
            {
                if ((x >= 'A' && x <= 'Z') || (x >= 'a' && x <= 'z') || (x >= '0' && x <= '9') || x == '-' || x == '_' || x == '.' || x == '~')
                    sb.Append((char)x);
                else
                    sb.Append('%').Append(x.ToString("X2"));
            }
            return sb.ToString();
        }
    }

    // ---------------- 单个 Peer 连接（握手 / 扩展 / ut_metadata / piece 请求）----------------
    // ---------------- DHT（BEP5：find_node / get_peers / announce_peer） ----------------
    // 无 Tracker 的磁力也能找到 peer：向 bootstrap 路由表发 get_peers，迭代查询最近节点，
    // 收集 values 中的 compact peer 并 announce；出站查询、超时受限、不常驻。
    static class BtDht
    {
        static readonly string[] Routers = {
            "router.bittorrent.com:6881",
            "router.utorrent.com:6881",
            "dht.transmissionbt.com:6881",
            "router.bitcomet.com:6881"
        };
        class Node
        {
            public byte[] Id;
            public string Ip;
            public int Port;
            public bool Queried;
            public byte[] Token;
            public string Key { get { return Ip + ":" + Port; } }
        }

        public static List<string[]> Lookup(byte[] infoHash, int timeoutMs)
        {
            return Lookup(infoHash, timeoutMs, 6881);
        }

        public static List<string[]> Lookup(byte[] infoHash, int timeoutMs, int listenPort)
        {
            List<string[]> peers = new List<string[]>();
            UdpClient udp = null;
            try
            {
                byte[] selfId = new byte[20];
                new Random().NextBytes(selfId);
                udp = new UdpClient(0);
                udp.Client.ReceiveTimeout = 180;
                Dictionary<string, Node> table = new Dictionary<string, Node>();
                Dictionary<string, Node> pending = new Dictionary<string, Node>();
                List<Node> routers = new List<Node>();
                foreach (string r in Routers)
                {
                    try
                    {
                        string h = r.Substring(0, r.LastIndexOf(':'));
                        int port = int.Parse(r.Substring(r.LastIndexOf(':') + 1));
                        IPAddress[] addrs = Dns.GetHostAddresses(h);
                        foreach (IPAddress a in addrs)
                        {
                            if (a.AddressFamily != AddressFamily.InterNetwork) continue;
                            Node n = new Node(); n.Id = new byte[20]; n.Ip = a.ToString(); n.Port = port;
                            // 路由器节点 id 未知，先放一个占位 id，收到回复后以回复中的 id 为准
                            routers.Add(n);
                            break;
                        }
                    }
                    catch { }
                }
                int tidSeq = 0;
                DateTime deadline = DateTime.Now.AddMilliseconds(Math.Max(2500, timeoutMs));
                long start = Environment.TickCount;
                int sent = 0;
                SendQuery(udp, selfId, infoHash, null, ref tidSeq, pending, routers.ToArray());

                byte[] buf = new byte[65535];
                IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                while (Environment.TickCount - start < timeoutMs && sent < 90)
                {
                    // 每轮给最近的未查询节点发 get_peers
                    List<Node> cand = new List<Node>();
                    foreach (Node n in table.Values) if (!n.Queried && n.Id != null && n.Id.Length == 20) cand.Add(n);
                    cand.Sort(delegate(Node a, Node b) { return CompareDist(a.Id, b.Id, infoHash); });
                    Node[] batch = new Node[Math.Min(3, cand.Count)];
                    for (int i = 0; i < batch.Length; i++) { batch[i] = cand[i]; batch[i].Queried = true; }
                    if (batch.Length > 0) { SendQuery(udp, selfId, infoHash, null, ref tidSeq, pending, batch); sent += batch.Length; }
                    else if (sent > 0 && pending.Count == 0) { /* 等回复 */ }

                    try { buf = udp.Receive(ref ep); }
                    catch { continue; }
                    if (buf == null || buf.Length < 5) continue;
                    int pos = 0;
                    Dictionary<string, object> d = BtEncode.Dict(BtEncode.Decode(buf, ref pos));
                    if (d == null) continue;
                    string y = Ascii(d, "y");
                    string tid = Ascii(d, "t");
                    if (y == "r")
                    {
                        Dictionary<string, object> r = BtEncode.Dict(Value(d, "r"));
                        if (r == null) continue;
                        Node from;
                        if (tid != null && pending.TryGetValue(tid, out from)) pending.Remove(tid);
                        byte[] id = BtEncode.Bytes(Value(r, "id"));
                        byte[] token = BtEncode.Bytes(Value(r, "token"));
                        string key = ep.Address.ToString() + ":" + ep.Port;
                        Node me;
                        if (!table.TryGetValue(key, out me))
                        {
                            me = new Node(); me.Ip = ep.Address.ToString(); me.Port = ep.Port;
                            table[key] = me;
                        }
                        if (id != null && id.Length == 20) me.Id = id;
                        if (token != null) me.Token = token;
                        if (table.Count > 400) break;

                        object nodesObj;
                        if (r.TryGetValue("nodes", out nodesObj))
                        {
                            byte[] nodes = BtEncode.Bytes(nodesObj);
                            if (nodes != null)
                                for (int i = 0; i + 26 <= nodes.Length; i += 26)
                                {
                                    byte[] nid = new byte[20]; Buffer.BlockCopy(nodes, i, nid, 0, 20);
                                    string nip = nodes[i + 20] + "." + nodes[i + 21] + "." + nodes[i + 22] + "." + nodes[i + 23];
                                    int nport = (nodes[i + 24] << 8) | nodes[i + 25];
                                    if (nip == "0.0.0.0" || nport <= 0) continue;
                                    string nk = nip + ":" + nport;
                                    if (table.ContainsKey(nk)) continue;
                                    Node nn = new Node(); nn.Id = nid; nn.Ip = nip; nn.Port = nport;
                                    table[nk] = nn;
                                }
                        }
                        object vals;
                        if (r.TryGetValue("values", out vals) && vals is List<object>)
                        {
                            foreach (object vo in (List<object>)vals)
                            {
                                byte[] vb = BtEncode.Bytes(vo);
                                if (vb == null || vb.Length < 6) continue;
                                string pip = vb[0] + "." + vb[1] + "." + vb[2] + "." + vb[3];
                                int pport = (vb[4] << 8) | vb[5];
                                if (pip == "0.0.0.0" || pport <= 0) continue;
                                bool dup = false;
                                foreach (string[] x in peers) if (x[0] == pip && x[1] == pport.ToString()) { dup = true; break; }
                                if (!dup) peers.Add(new string[] { pip, pport.ToString() });
                            }
                        }
                    }
                    else if (y == "q")
                    {
                        // 不充当 DHT 节点，只回一个简短错误避免对方重试
                        string qtid = Ascii(d, "t");
                        if (!string.IsNullOrEmpty(qtid))
                        {
                            byte[] err = BtEncode.Encode(new Dictionary<string, object> {
                                { "t", qtid }, { "y", "e" }, { "e", (long)202 } });
                            try { udp.Send(err, err.Length, ep); } catch { }
                        }
                    }
                }
                // 向拿到 token 的最近节点 announce，让其他 peer 也能找到我们
                List<Node> ann = new List<Node>();
                foreach (Node n in table.Values) if (n.Token != null && n.Id != null && n.Id.Length == 20) ann.Add(n);
                ann.Sort(delegate(Node a, Node b) { return CompareDist(a.Id, b.Id, infoHash); });
                for (int i = 0; i < Math.Min(4, ann.Count); i++)
                {
                    Node n = ann[i];
                    string tid = "a" + (++tidSeq);
                    Dictionary<string, object> a = new Dictionary<string, object> {
                        { "id", selfId }, { "info_hash", infoHash }, { "port", (long)(listenPort > 0 ? listenPort : 6881) },
                        { "token", n.Token }, { "implied_port", (long)0 } };
                    Dictionary<string, object> msg = new Dictionary<string, object> {
                        { "t", tid }, { "y", "q" }, { "q", "announce_peer" }, { "a", a } };
                    byte[] data = BtEncode.Encode(msg);
                    try { udp.Send(data, data.Length, n.Ip, n.Port); } catch { }
                }
                if (ann.Count > 0)
                {
                    // 给 announce 回包留一点时间，不阻塞下载启动
                    try { udp.Client.ReceiveTimeout = 150; for (int i = 0; i < 2; i++) udp.Receive(ref ep); } catch { }
                }
            }
            catch { }
            finally { try { if (udp != null) udp.Close(); } catch { } }
            return peers;
        }

        static void SendQuery(UdpClient udp, byte[] selfId, byte[] infoHash, byte[] target, ref int tidSeq, Dictionary<string, Node> pending, Node[] targets)
        {
            foreach (Node n in targets)
            {
                if (n == null) continue;
                string tid = "g" + (++tidSeq);
                Dictionary<string, object> a = new Dictionary<string, object> {
                    { "id", selfId }, { "info_hash", infoHash } };
                Dictionary<string, object> msg = new Dictionary<string, object> {
                    { "t", tid }, { "y", "q" }, { "q", "get_peers" }, { "a", a } };
                byte[] data = BtEncode.Encode(msg);
                try { udp.Send(data, data.Length, n.Ip, n.Port); pending[tid] = n; } catch { }
            }
        }

        static int CompareDist(byte[] a, byte[] b, byte[] target)
        {
            for (int i = 0; i < 20 && i < a.Length && i < b.Length; i++)
            {
                int xa = a[i] ^ target[i], xb = b[i] ^ target[i];
                if (xa != xb) return xa < xb ? -1 : 1;
            }
            return 0;
        }

        static object Value(Dictionary<string, object> d, string k)
        {
            object v; d.TryGetValue(k, out v); return v;
        }

        static string Ascii(Dictionary<string, object> d, string k)
        {
            byte[] b = BtEncode.Bytes(Value(d, k));
            return b == null ? null : Encoding.ASCII.GetString(b);
        }
    }

    class BtPeer : IDisposable
    {
        public string Ip;
        public int Port;
        public bool Handshaked = false;
        public bool SupportsExt = false;
        public bool Choked = true;
        public bool Interested = false;
        public int UtMetadataId = -1;
        public int MetadataSize = 0;
        public bool[] Have;           // 该 peer 拥有的 piece
        public byte[] Reserved;
        public long TotalDownloaded = 0;
        public string LastMetaDiag = "";   // 诊断用：记录元数据交换过程

        TcpClient client;
        NetworkStream ns;
        byte[] infoHash;
        string peerId;
        object writeLock = new object();
        const int BUF = 8192;

        public BtPeer(string ip, int port, byte[] infoHash, string peerId)
        {
            Ip = ip; Port = port;
            this.infoHash = infoHash;
            this.peerId = peerId;
        }

        public bool Connect(int timeoutMs)
        {
            try
            {
                IAsyncResult ar = null;
                try
                {
                    client = new TcpClient();
                    ar = client.BeginConnect(Ip, Port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false)) { client.Close(); return false; }
                    client.EndConnect(ar);
                }
                catch { if (client != null) client.Close(); return false; }
                ns = client.GetStream();
                ns.ReadTimeout = timeoutMs;
                ns.WriteTimeout = timeoutMs;

                // BitTorrent 握手: <len=19><pstr><reserved><info_hash><peer_id>
                byte[] hs = new byte[68];
                hs[0] = 19;
                Buffer.BlockCopy(Encoding.ASCII.GetBytes("BitTorrent protocol"), 0, hs, 1, 19);
                hs[20] = 0; hs[21] = 0; hs[22] = 0; hs[23] = 0; hs[24] = 0; hs[25] = 0x10; hs[26] = 0; hs[27] = 0; // 扩展协议位：reserved[5] & 0x10
                Buffer.BlockCopy(infoHash, 0, hs, 28, 20);
                Buffer.BlockCopy(Encoding.ASCII.GetBytes(peerId), 0, hs, 48, 20);
                WriteRaw(hs, 0, hs.Length);
                byte[] ret = ReadExact(68);
                if (ret == null || ret.Length < 68) return false;
                if (ret[28] != infoHash[0]) // 快速校验，再全比
                {
                    bool same = true;
                    for (int i = 0; i < 20; i++) if (ret[28 + i] != infoHash[i]) { same = false; break; }
                    if (!same) return false;
                }
                bool same2 = true;
                for (int i = 0; i < 20; i++) if (ret[28 + i] != infoHash[i]) { same2 = false; break; }
                if (!same2) return false;
                Reserved = new byte[8];
                Buffer.BlockCopy(ret, 20, Reserved, 0, 8);
                SupportsExt = (Reserved[5] & 0x10) != 0;
                Handshaked = true;
                return true;
            }
            catch { return false; }
        }

        // 被动模式：接受入站连接，读对方握手并回握手
        public static BtPeer Accept(TcpClient c, byte[] infoHash, string peerId)
        {
            try
            {
                c.NoDelay = true;
                NetworkStream s = c.GetStream();
                s.ReadTimeout = 8000; s.WriteTimeout = 8000;
                byte[] hs = new byte[68];
                int got = 0;
                while (got < 68)
                {
                    int n = s.Read(hs, got, 68 - got);
                    if (n <= 0) { c.Close(); return null; }
                    got += n;
                }
                if (hs[0] != 19 || Encoding.ASCII.GetString(hs, 1, 19) != "BitTorrent protocol") { c.Close(); return null; }
                for (int i = 0; i < 20; i++) if (hs[28 + i] != infoHash[i]) { c.Close(); return null; }
                IPEndPoint rep = (IPEndPoint)c.Client.RemoteEndPoint;
                BtPeer p = new BtPeer(rep.Address.ToString(), rep.Port, infoHash, peerId);
                p.client = c; p.ns = s;
                p.Reserved = new byte[8];
                Buffer.BlockCopy(hs, 20, p.Reserved, 0, 8);
                p.SupportsExt = (p.Reserved[5] & 0x10) != 0;
                byte[] reply = new byte[68];
                reply[0] = 19;
                Buffer.BlockCopy(Encoding.ASCII.GetBytes("BitTorrent protocol"), 0, reply, 1, 19);
                reply[25] = 0x10;
                Buffer.BlockCopy(infoHash, 0, reply, 28, 20);
                byte[] pid = Encoding.ASCII.GetBytes(string.IsNullOrEmpty(peerId) ? "-GG0010-000000000000" : peerId);
                Buffer.BlockCopy(pid, 0, reply, 48, Math.Min(20, pid.Length));
                p.WriteRaw(reply, 0, reply.Length);
                p.Handshaked = true;
                return p;
            }
            catch { try { c.Close(); } catch { } return null; }
        }

        public bool SendExtensionHandshake()
        {
            if (!Handshaked || !SupportsExt) return false;
            try
            {
                Dictionary<string, object> m = new Dictionary<string, object>();
                m["ut_metadata"] = 1;
                Dictionary<string, object> top = new Dictionary<string, object>();
                top["m"] = m;
                top["v"] = "GG/1.0";
                byte[] payload = BtEncode.Encode(top);
                byte[] msg = new byte[2 + payload.Length];
                msg[0] = 20; msg[1] = 0;
                Buffer.BlockCopy(payload, 0, msg, 2, payload.Length);
                SendFrame(msg);

                // 现实中的客户端常在握手后先发 bitfield / have / keepalive，再回扩展握手；
                // 以前只读第一帧，遇到这些前置帧就直接失败，误报“无 Peer 支持扩展”。
                DateTime until = DateTime.Now.AddSeconds(14);
                while (DateTime.Now < until)
                {
                    byte[] frame = ReadFrame(4000);
                    if (frame == null) continue;
                    if (frame.Length == 0) continue;                       // keepalive
                    if (frame[0] == 5) { CaptureBitfield(frame); continue; } // bitfield
                    if (frame[0] == 4 && frame.Length >= 5) { CaptureHave(frame); continue; }
                    if (frame.Length < 3 || frame[0] != 20 || frame[1] != 0) continue;
                    byte[] extPayload = new byte[frame.Length - 2];
                    Buffer.BlockCopy(frame, 2, extPayload, 0, extPayload.Length);
                    int p = 0;
                    Dictionary<string, object> reply = BtEncode.Dict(BtEncode.Decode(extPayload, ref p));
                    if (reply == null) continue;
                    object mo;
                    if (!reply.TryGetValue("m", out mo)) continue;
                    Dictionary<string, object> rm = BtEncode.Dict(mo);
                    object ut;
                    if (rm != null && rm.TryGetValue("ut_metadata", out ut))
                    {
                        UtMetadataId = (int)BtEncode.Int(ut);
                        object ms;
                        if (reply.TryGetValue("metadata_size", out ms)) MetadataSize = (int)BtEncode.Int(ms);
                        if (UtMetadataId > 0) return true;
                    }
                }
                return false;
            }
            catch { return false; }
        }

        void CaptureBitfield(byte[] frame)
        {
            try
            {
                int bitCount = (frame.Length - 1) * 8;
                bool[] h = new bool[bitCount];
                for (int i = 1; i < frame.Length; i++)
                    for (int b = 0; b < 8; b++)
                        h[(i - 1) * 8 + b] = (frame[i] & (0x80 >> b)) != 0;
                Have = h;
            }
            catch { }
        }

        void CaptureHave(byte[] frame)
        {
            try
            {
                if (frame.Length < 5) return;
                int idx = (frame[1] << 24) | (frame[2] << 16) | (frame[3] << 8) | frame[4];
                if (Have == null || idx >= Have.Length) Array.Resize(ref Have, idx + 1);
                Have[idx] = true;
            }
            catch { }
        }

        // 读取 ut_metadata 拼出 info 字节；返回 null 表示失败
        public byte[] FetchMetadata(int pieceCountLimit)
        {
            if (UtMetadataId < 0) return null;
            Dictionary<int, byte[]> pieces = new Dictionary<int, byte[]>();
            int total = 0;
            try
            {
                int wantPieces = pieceCountLimit;
                if (MetadataSize > 0) wantPieces = Math.Min(pieceCountLimit, (MetadataSize + 16383) / 16384 + 1);
                for (int idx = 0; idx < wantPieces; idx++)
                {
                    Dictionary<string, object> req = new Dictionary<string, object>();
                    req["msg_type"] = 0;
                    req["piece"] = idx;
                    byte[] pl = BtEncode.Encode(req);
                    byte[] msg = new byte[2 + pl.Length];
                    msg[0] = 20; msg[1] = (byte)UtMetadataId;
                    Buffer.BlockCopy(pl, 0, msg, 2, pl.Length);
                    SendFrame(msg);

                    // 逐帧读到目标分片：忽略 bitfield / have / keepalive / 其它扩展消息
                    DateTime pieceUntil = DateTime.Now.AddSeconds(16);
                    while (DateTime.Now < pieceUntil)
                    {
                        byte[] frame = ReadFrame(5000);
                        if (frame == null) continue;
                        if (frame.Length == 0) continue;
                        if (frame[0] == 5) { CaptureBitfield(frame); continue; }
                        if (frame[0] == 4 && frame.Length >= 5) { CaptureHave(frame); continue; }
                        if (frame.Length < 3 || frame[0] != 20) continue;
                        if (frame[1] == 0) continue;       // 对端也可能补发一次扩展握手
                        byte[] pay = new byte[frame.Length - 2];
                        Buffer.BlockCopy(frame, 2, pay, 0, pay.Length);
                        int p = 0;
                        Dictionary<string, object> d = BtEncode.Dict(BtEncode.Decode(pay, ref p));
                        if (d == null) continue;
                        int mt = (int)BtEncode.Int(d.ContainsKey("msg_type") ? d["msg_type"] : null);
                        if (mt == 2) break; // reject（换下一个 peer）
                        if (mt != 1) continue;
                        int pc = (int)BtEncode.Int(d.ContainsKey("piece") ? d["piece"] : null);
                        byte[] data = BtEncode.Bytes(d.ContainsKey("data") ? d["data"] : null);
                        // 兼容某些客户端的非标准格式：data 裸跟在头字典之后
                        if (data == null && p < pay.Length)
                        {
                            int remain = pay.Length - p;
                            if (remain >= 16 && remain <= 20000)
                            {
                                data = new byte[remain];
                                Buffer.BlockCopy(pay, p, data, 0, remain);
                            }
                        }
                        if (data != null && !pieces.ContainsKey(pc)) { pieces[pc] = data; total += data.Length; }
                        long ts = BtEncode.Int(d.ContainsKey("total_size") ? d["total_size"] : null);
                        if (ts > 0 && total >= ts) return AssemblePieces(pieces, -1);
                        if (pc == idx) break;
                    }
                }
            }
            catch { }
            if (pieces.Count == 0) return null;
            int max = -1;
            foreach (int k in pieces.Keys) if (k > max) max = k;
            return AssemblePieces(pieces, max);
        }

        static byte[] AssemblePieces(Dictionary<int, byte[]> pieces, int max)
        {
            if (pieces.Count == 0) return null;
            if (max < 0) foreach (int k in pieces.Keys) if (k > max) max = k;
            using (MemoryStream ms = new MemoryStream())
            {
                for (int i = 0; i <= max; i++)
                {
                    if (!pieces.ContainsKey(i)) return null; // 元数据分片不完整，换 peer
                    byte[] seg = pieces[i];
                    ms.Write(seg, 0, seg.Length);
                }
                return ms.ToArray();
            }
        }

        // 流水线请求整块 piece：一次发出多个 16KB request（默认窗口 32 = 512KB 在途），
        // 收到一块立刻补发下一块。停等模式在 100ms+ 延迟链路上只能跑 100KB/s 左右，流水线可跑满对端上传。
        public byte[] FetchPiecePipelined(int index, int pieceSize, int window)
        {
            if (pieceSize <= 0) return null;
            const int Chunk = 16384;
            try
            {
                int chunks = (pieceSize + Chunk - 1) / Chunk;
                if (window < 1) window = 1;
                if (window > 128) window = 128;
                byte[] buf = new byte[pieceSize];
                bool[] got = new bool[chunks];
                int sent = 0, received = 0;
                DateTime deadline = DateTime.Now.AddSeconds(300);
                while (received < chunks && DateTime.Now < deadline)
                {
                    while (sent < chunks && sent - received < window)
                    {
                        int off = sent * Chunk;
                        int len = Math.Min(Chunk, pieceSize - off);
                        byte[] frame = new byte[13];
                        frame[0] = 6;
                        frame[1] = (byte)(index >> 24); frame[2] = (byte)(index >> 16); frame[3] = (byte)(index >> 8); frame[4] = (byte)index;
                        frame[5] = (byte)(off >> 24); frame[6] = (byte)(off >> 16); frame[7] = (byte)(off >> 8); frame[8] = (byte)off;
                        frame[9] = (byte)(len >> 24); frame[10] = (byte)(len >> 16); frame[11] = (byte)(len >> 8); frame[12] = (byte)len;
                        SendFrame(frame);
                        sent++;
                    }
                    byte[] msg = ReadFrame(15000);
                    if (msg == null) return null;
                    if (msg.Length == 0) continue;
                    if (msg[0] == 0) return null;             // choke
                    if (msg[0] == 5) { CaptureBitfield(msg); continue; }
                    if (msg[0] == 4 && msg.Length >= 5) { CaptureHave(msg); continue; }
                    if (msg[0] == 20) continue;                // 扩展消息（PEX 等）暂不处理
                    if (msg[0] != 7 || msg.Length < 9) continue;
                    int pi = (msg[1] << 24) | (msg[2] << 16) | (msg[3] << 8) | msg[4];
                    int bo = (msg[5] << 24) | (msg[6] << 16) | (msg[7] << 8) | msg[8];
                    if (pi != index || bo < 0 || bo >= pieceSize) continue;
                    int ci = bo / Chunk;
                    int n = msg.Length - 9;
                    if (ci < 0 || ci >= chunks) continue;
                    if (n <= 0) return null;               // 0 长度块（缺片/反吸血客户端），换 peer
                    if (n > 0 && bo + n <= pieceSize) Buffer.BlockCopy(msg, 9, buf, bo, n);
                    if (!got[ci]) { got[ci] = true; received++; }
                }
                return received >= chunks ? buf : null;
            }
            catch { return null; }
        }

        // 发 interested，等 unchoke（最多等 timeoutMs）
        public bool Unchoke(int timeoutMs)
        {
            try
            {
                SendFrame(new byte[] { 2 }); // interested
                DateTime until = DateTime.Now.AddMilliseconds(timeoutMs);
                while (DateTime.Now < until)
                {
                    byte[] frame = ReadFrame(5000);
                    if (frame == null) continue;
                    if (frame.Length >= 1 && frame[0] == 0) { Choked = true; continue; }  // choke
                    if (frame.Length >= 1 && frame[0] == 1) { Choked = false; return true; }  // unchoke
                    if (frame.Length >= 1 && frame[0] == 5 && frame.Length > 1)
                    {
                        // bitfield
                        int bitCount = (frame.Length - 1) * 8;
                        Have = new bool[bitCount];
                        for (int i = 1; i < frame.Length; i++)
                            for (int b = 0; b < 8; b++)
                                Have[(i - 1) * 8 + b] = (frame[i] & (0x80 >> b)) != 0;
                    }
                    if (frame.Length >= 1 && frame[0] == 4)
                    {
                        // have
                        if (frame.Length >= 5)
                        {
                            int idx = (frame[1] << 24) | (frame[2] << 16) | (frame[3] << 8) | frame[4];
                            if (Have == null || idx >= Have.Length) Array.Resize(ref Have, idx + 1);
                            Have[idx] = true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public bool HasPiece(int index)
        {
            return Have == null || index < Have.Length && Have[index];
        }

        // 请求一个 piece 的一段；返回数据或 null
        public byte[] RequestPiece(int index, int begin, int length)
        {
            try
            {
                byte[] frame = new byte[13];
                frame[0] = 6; // request
                frame[1] = (byte)(index >> 24); frame[2] = (byte)(index >> 16); frame[3] = (byte)(index >> 8); frame[4] = (byte)index;
                frame[5] = (byte)(begin >> 24); frame[6] = (byte)(begin >> 16); frame[7] = (byte)(begin >> 8); frame[8] = (byte)begin;
                frame[9] = (byte)(length >> 24); frame[10] = (byte)(length >> 16); frame[11] = (byte)(length >> 8); frame[12] = (byte)length;
                SendFrame(frame);

                DateTime until = DateTime.Now.AddSeconds(20);
                while (DateTime.Now < until)
                {
                    byte[] msg = ReadFrame(19000);
                    if (msg == null) return null;
                    if (msg.Length >= 9 && msg[0] == 7) // piece
                    {
                        int pi = (msg[1] << 24) | (msg[2] << 16) | (msg[3] << 8) | msg[4];
                        int bo = (msg[5] << 24) | (msg[6] << 16) | (msg[7] << 8) | msg[8];
                        if (pi == index && bo == begin)
                        {
                            byte[] data = new byte[msg.Length - 9];
                            Buffer.BlockCopy(msg, 9, data, 0, data.Length);
                            TotalDownloaded += data.Length;
                            return data;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        void SendFrame(byte[] payload)
        {
            byte[] len = new byte[4];
            len[0] = (byte)(payload.Length >> 24); len[1] = (byte)(payload.Length >> 16);
            len[2] = (byte)(payload.Length >> 8); len[3] = (byte)payload.Length;
            lock (writeLock)
            {
                WriteRaw(len, 0, 4);
                WriteRaw(payload, 0, payload.Length);
            }
        }

        byte[] ReadFrame(int timeoutMs)
        {
            byte[] hdr = ReadExact(4, timeoutMs);
            if (hdr == null) return null;
            int len = (hdr[0] << 24) | (hdr[1] << 16) | (hdr[2] << 8) | hdr[3];
            if (len < 0 || len > 4 * 1024 * 1024) return null;
            return ReadExact(len, timeoutMs);
        }

        void WriteRaw(byte[] b, int off, int len)
        {
            if (ns == null) throw new IOException("no stream");
            ns.Write(b, off, len);
        }

        byte[] ReadExact(int len) { return ReadExact(len, ns != null ? ns.ReadTimeout : 15000); }

        byte[] ReadExact(int len, int timeoutMs)
        {
            if (ns == null) return null;
            byte[] b = new byte[len];
            int got = 0;
            try { ns.ReadTimeout = timeoutMs; } catch { }
            DateTime until = DateTime.Now.AddMilliseconds(timeoutMs + 3000);
            while (got < len && DateTime.Now < until)
            {
                try
                {
                    int n = ns.Read(b, got, len - got);
                    if (n <= 0) break;
                    got += n;
                }
                catch { break; }
            }
            try { ns.ReadTimeout = 15000; } catch { }
            if (got < len) return null; // 不完整帧直接丢弃，避免解析出错
            return b;
        }

        public void Dispose()
        {
            try { if (ns != null) ns.Close(); } catch { }
            try { if (client != null) client.Close(); } catch { }
        }
    }

    // ---------------- BT 下载协调器 ----------------
    // 回调：进度(Done/Size/Speed)、状态消息、是否暂停
    class BtClient
    {
        byte[] infoHash;
        string infoHashHex;
        string displayName;
        long expectedSize;
        string saveDir;
        volatile bool stop = false;
        public volatile bool Paused = false;

        public long Done = 0;
        public long Size = 0;
        public double Speed = 0;
        public string Status = "";
        public BtMeta Meta;
        public string PeerId = "";
        public List<string[]> Peers = new List<string[]>();
        public List<string> Trackers = new List<string>();     // 来自磁力 tr= / 种子 announce
        public BtMeta PreloadedMeta;                            // .torrent 直接带来的元数据（无需网络取 metadata）
        public HashSet<string> SelectedFiles;                   // 种子内文件选择：null=全部；否则只下这些相对路径
        bool[] pieceWanted;                                     // 由 SelectedFiles 推导出的待下载 piece
        public int ListenPort = 0;                              // >0 时开监听接受入站 peer（配合 UPnP 映射）
        TcpListener listen;
        readonly List<BtPeer> inbound = new List<BtPeer>();
        string myPeerIdCached = "";

        public delegate void ProgressHandler(long done, long size, double speed, string status);
        public ProgressHandler OnProgress;
        public delegate bool StopCheck();
        public StopCheck ShouldStop;

        // 已完成 piece 的持久化位（逗号分隔索引）
        public string DonePiecesSerialized = "";
        public string MetaDiag = "";   // 诊断：元数据解析情况
        public int DiagUsable = 0, DiagReqOk = 0, DiagReqFail = 0, DiagVerifyFail = 0;

        public BtClient(byte[] infoHash, string name, long size, string saveDir)
        {
            this.infoHash = infoHash;
            this.infoHashHex = BtMagnet.ToHex(infoHash);
            this.displayName = name;
            this.expectedSize = size;
            this.saveDir = saveDir;
        }

        string MyPeerId()
        {
            if (!string.IsNullOrEmpty(PeerId)) return PeerId;
            if (myPeerIdCached.Length == 0) myPeerIdCached = "-GG0010-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            return myPeerIdCached;
        }

        void StartListener()
        {
            if (ListenPort <= 0 || listen != null) return;
            try
            {
                listen = new TcpListener(IPAddress.Any, ListenPort);
                listen.Start();
                Thread th = new Thread(AcceptLoop);
                th.IsBackground = true;
                th.Name = "GeGeWu-BT-Accept";
                th.Start();
            }
            catch { listen = null; }
        }

        void AcceptLoop()
        {
            while (!Stopped && listen != null)
            {
                TcpClient c = null;
                try { c = listen.AcceptTcpClient(); }
                catch { break; }
                TcpClient cc = c;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    BtPeer p = BtPeer.Accept(cc, infoHash, MyPeerId());
                    if (p == null) return;
                    lock (inbound) { if (inbound.Count < 32) inbound.Add(p); else p.Dispose(); }
                });
            }
        }

        void StopListener()
        {
            try { if (listen != null) listen.Stop(); } catch { }
            listen = null;
            lock (inbound)
            {
                foreach (BtPeer p in inbound) p.Dispose();
                inbound.Clear();
            }
        }

        public bool Run()
        {
            try
            {
                if (Meta == null && PreloadedMeta != null) Meta = PreloadedMeta;
                StartListener();
                Status = "连接 Tracker / DHT";
                Report();
                // 1. 找 peer：Tracker（任务自带 + 公共 HTTP/UDP）与 DHT 并行查询，汇总去重
                List<string[]> found = new List<string[]>();
                object findLock = new object();
                List<string> trs = new List<string>();
                foreach (string tt in Trackers) if (!string.IsNullOrEmpty(tt) && !trs.Contains(tt)) trs.Add(tt);
                foreach (string tt in BtTracker.PublicTrackers) if (!trs.Contains(tt)) trs.Add(tt);
                Thread[] tq = new Thread[trs.Count];
                for (int ti = 0; ti < trs.Count; ti++)
                {
                    string tr = trs[ti];
                    tq[ti] = new Thread(delegate()
                    {
                        string pid;
                        List<string[]> ps = BtTracker.Query(tr, infoHash, expectedSize > 0 ? expectedSize : 0, out pid, ListenPort > 0 ? ListenPort : 6881);
                        lock (findLock)
                        {
                            if (string.IsNullOrEmpty(PeerId)) PeerId = pid;
                            foreach (string[] p in ps)
                                if (!Exists(found, p[0], p[1])) found.Add(p);
                        }
                    });
                    tq[ti].IsBackground = true;
                    tq[ti].Start();
                }
                Thread dhtTh = new Thread(delegate()
                {
                    try
                    {
                        List<string[]> dp = BtDht.Lookup(infoHash, 9000, ListenPort > 0 ? ListenPort : 6881);
                        lock (findLock)
                            foreach (string[] p in dp)
                                if (!Exists(found, p[0], p[1])) found.Add(p);
                    }
                    catch { }
                });
                dhtTh.IsBackground = true;
                dhtTh.Start();
                foreach (Thread th in tq) { try { th.Join(10000); } catch { } }
                try { dhtTh.Join(9500); } catch { }
                // 合并上次运行缓存的 peer（加速启动、抵消 tracker 限流）
                try
                {
                    string cache = Path.Combine(saveDir, "bt_peers_" + infoHashHex + ".txt");
                    if (File.Exists(cache))
                        foreach (string line in File.ReadAllLines(cache))
                        {
                            int c = line.IndexOf(':');
                            if (c <= 0) continue;
                            string ip = line.Substring(0, c);
                            int pr;
                            if (int.TryParse(line.Substring(c + 1), out pr) && pr > 0 && !Exists(found, ip, pr.ToString()))
                                found.Add(new string[] { ip, pr.ToString() });
                        }
                }
                catch { }
                // 若太少，再串行补一轮（tracker 限流恢复）
                if (found.Count < 8)
                {
                    for (int r = 0; r < 2 && found.Count < 15 && !Stopped; r++)
                    {
                        foreach (string tr in trs)
                        {
                            string pid;
                            List<string[]> ps = BtTracker.Query(tr, infoHash, expectedSize > 0 ? expectedSize : 0, out pid, ListenPort > 0 ? ListenPort : 6881);
                            foreach (string[] p in ps)
                                if (!Exists(found, p[0], p[1])) found.Add(p);
                        }
                        if (found.Count < 8)
                        {
                            try
                            {
                                List<string[]> dp = BtDht.Lookup(infoHash, 5000, ListenPort > 0 ? ListenPort : 6881);
                                foreach (string[] p in dp)
                                    if (!Exists(found, p[0], p[1])) found.Add(p);
                            }
                            catch { }
                        }
                    }
                }
                Peers = found;
                if (found.Count == 0)
                {
                    Status = "未找到可用 Peer";
                    Report();
                    StopListener();
                    return false;
                }
                // 缓存 peer 供下次启动加速（保留最近 300 个）
                try
                {
                    string cache = Path.Combine(saveDir, "bt_peers_" + infoHashHex + ".txt");
                    StringBuilder sb = new StringBuilder();
                    int cn = 0;
                    foreach (string[] p in found) { sb.Append(p[0]).Append(':').Append(p[1]).Append("\r\n"); if (++cn >= 300) break; }
                    File.WriteAllText(cache, sb.ToString());
                }
                catch { }

                // 2. 并行握手 + 取元数据（ut_metadata）；.torrent 已带元数据时跳过
                byte[] infoBytes = null;
                object metaLock = new object();
                List<BtPeer> ready = new List<BtPeer>();
                if (Meta == null)
                {
                // 2. 分批并行握手 + 取元数据（ut_metadata）；每批 80 个，拿到即停。
                // 公网 tracker 返回的 peer 常夹带大量不可达/假节点，真实做种者可能在 200 名之后；
                // 以前只探测前 60 个，明明有种子也报“无 Peer 支持扩展”。
                const int WaveSize = 80;
                bool aborted = false;
                DateTime metaDeadline = DateTime.Now.AddSeconds(55);
                for (int baseIdx = 0; baseIdx < found.Count && !Stopped && DateTime.Now < metaDeadline; baseIdx += WaveSize)
                {
                    lock (metaLock) if (infoBytes != null) break;
                    int end = Math.Min(found.Count, baseIdx + WaveSize);
                    List<Thread> wave = new List<Thread>();
                    for (int i = baseIdx; i < end && !Stopped; i++)
                    {
                        string[] pinfo = found[i];
                        Thread th = new Thread(delegate()
                        {
                            BtPeer peer = null;
                            try
                            {
                                lock (metaLock) if (infoBytes != null) return;
                                peer = new BtPeer(pinfo[0], int.Parse(pinfo[1]), infoHash, string.IsNullOrEmpty(PeerId) ? "-GG0010-" + Guid.NewGuid().ToString("N").Substring(0, 12) : PeerId);
                                if (!peer.Connect(2500)) { peer.Dispose(); return; }
                                bool hasMeta;
                                lock (metaLock) hasMeta = infoBytes != null;
                                if (peer.SupportsExt && peer.SendExtensionHandshake() && !hasMeta)
                                {
                                    byte[] ib = peer.FetchMetadata(256);
                                    if (ib != null) lock (metaLock) if (infoBytes == null) infoBytes = ib;
                                }
                                bool drop;
                                lock (metaLock)
                                {
                                    drop = aborted;
                                    if (!drop) { ready.Add(peer); peer = null; }
                                }
                                if (drop && peer != null) { peer.Dispose(); peer = null; }
                            }
                            catch { }
                            finally { if (peer != null) { try { peer.Dispose(); } catch { } } }
                        });
                        th.IsBackground = true;
                        wave.Add(th);
                        th.Start();
                    }
                    DateTime waveDeadline = DateTime.Now.AddSeconds(16);
                    while (DateTime.Now < waveDeadline && !Stopped)
                    {
                        bool haveMeta;
                        lock (metaLock) haveMeta = infoBytes != null;
                        if (haveMeta) { Thread.Sleep(1200); break; }
                        bool alive = false;
                        foreach (Thread th in wave) if (th.IsAlive) { alive = true; break; }
                        if (!alive) break;
                        Thread.Sleep(150);
                    }
                }
                lock (metaLock) aborted = true;
                }
                List<BtPeer> readySnapshot;
                lock (metaLock) readySnapshot = new List<BtPeer>(ready); // 快照，避免探针线程继续 Add 导致枚举异常
                if (infoBytes == null && Meta == null)
                {
                    Status = "无法获取种子元数据（无 Peer 支持扩展）";
                    Report();
                    foreach (BtPeer p in readySnapshot) p.Dispose();
                    StopListener();
                    return false;
                }

                if (Meta == null)
                {
                    int p0 = 0;
                    Dictionary<string, object> infoDict = BtEncode.Dict(BtEncode.Decode(infoBytes, ref p0));
                    MetaDiag = "infoBytes=" + infoBytes.Length + " keys=";
                    if (infoDict != null)
                        foreach (string k in infoDict.Keys)
                        {
                            object kv;
                            infoDict.TryGetValue(k, out kv);
                            MetaDiag += k + "(" + (kv is byte[] ? ((byte[])kv).Length.ToString() : kv == null ? "null" : kv.ToString()) + ") ";
                        }
                    Meta = BtMeta.FromInfoDict(infoDict);
                }
                if (string.IsNullOrEmpty(displayName)) displayName = Meta.Name;
                Size = Meta.TotalLength;
                BuildWanted();
                Status = "下载中";
                Report();

                // 3. 准备文件（稀疏预分配）
                PrepareFiles();

                // 4. 加载已完成 piece
                bool[] pieceDone = new bool[Meta.PieceCount];
                if (!string.IsNullOrEmpty(DonePiecesSerialized))
                    foreach (string s in DonePiecesSerialized.Split(','))
                    {
                        int v;
                        if (int.TryParse(s, out v) && v >= 0 && v < pieceDone.Length) pieceDone[v] = true;
                    }
                Done = 0;
                for (int i = 0; i < pieceDone.Length; i++)
                    if (pieceDone[i] && (pieceWanted == null || pieceWanted[i])) Done += Meta.PieceSize(i);

                // 5. 下载 piece：优先复用已握手连接，地址池补充
                List<string[]> dlAddrs = new List<string[]>();
                foreach (BtPeer p in readySnapshot) dlAddrs.Add(new string[] { p.Ip, p.Port.ToString() });
                foreach (string[] pa in Peers) if (!AddrExists(dlAddrs, pa[0], pa[1])) dlAddrs.Add(pa);
                MetaDiag += " dlAddrs=" + dlAddrs.Count;
                DownloadPiecesV2(readySnapshot, dlAddrs, pieceDone);

                SerializeDone(pieceDone);
                if (Done >= Size && Size > 0)
                {
                    FinalizeFiles();
                    Status = "已完成";
                    Report();
                    foreach (BtPeer p in readySnapshot) p.Dispose();
                    StopListener();
                    return true;
                }
                Status = Stopped ? "已暂停" : "未完成";
                Report();
                foreach (BtPeer p in readySnapshot) p.Dispose();
                StopListener();
                return false;
            }
            catch (Exception ex)
            {
                Status = "错误: " + ex.Message;
                Report();
                StopListener();
                return false;
            }
        }

        // 根据 SelectedFiles 计算要下载的 piece 以及选中文件的总大小
        void BuildWanted()
        {
            pieceWanted = null;
            if (SelectedFiles == null || SelectedFiles.Count == 0 || Meta == null) return;
            bool[] w = new bool[Meta.PieceCount];
            int cnt = 0;
            for (int i = 0; i < w.Length; i++)
            {
                foreach (BtFileSlice sl in Meta.SlicesOfPiece(i))
                    if (SelectedFiles.Contains(sl.RelPath)) { w[i] = true; break; }
                if (w[i]) cnt++;
            }
            if (cnt == 0) return;      // 选择与种子内容对不上时回退为全部下载
            pieceWanted = w;
            long sel = 0;
            for (int i = 0; i < w.Length; i++) if (w[i]) sel += Meta.PieceSize(i);
            Size = sel;
        }

        bool Exists(List<string[]> list, string ip, string port) { return AddrExists(list, ip, port); }

        static bool AddrExists(List<string[]> list, string ip, string port)
        {
            foreach (string[] x in list) if (x[0] == ip && x[1] == port) return true;
            return false;
        }

        bool Stopped { get { return stop || (ShouldStop != null && ShouldStop()); } }

        void Report()
        {
            if (OnProgress != null) { try { OnProgress(Done, Size, Speed, Status); } catch { } }
        }

        string TargetDir
        {
            get
            {
                if (Meta != null && Meta.MultiFile)
                    return Path.Combine(saveDir, SafeName(displayName));
                return saveDir;
            }
        }

        string SafeName(string n)
        {
            if (string.IsNullOrEmpty(n)) n = "bt_download";
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n.Trim();
        }

        void PrepareFiles()
        {
            try
            {
                Directory.CreateDirectory(TargetDir);
                foreach (KeyValuePair<string, long> f in Meta.Files)
                {
                    string rel = string.IsNullOrEmpty(f.Key) ? SafeName(displayName) : f.Key;
                    string full = Path.Combine(TargetDir, rel.Replace('/', '\\'));
                    string dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    using (FileStream fs = new FileStream(full, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
                        if (fs.Length < f.Value) fs.SetLength(f.Value);
                }
            }
            catch { }
        }

        void DownloadPieces(List<BtPeer> handshaked, List<string[]> addrs, bool[] done)
        {
            // 优先复用元数据阶段已握手成功的连接（它们存活且支持扩展）；不足再用地址池新建
            List<BtPeer> usable = new List<BtPeer>();
            object connLock = new object();
            foreach (BtPeer hp in handshaked)
            {
                try { if (hp.Unchoke(8000)) usable.Add(hp); } catch { }
                if (usable.Count >= 8) break;
            }
            DiagUsable = usable.Count;
            if (usable.Count < 6)
            {
                Thread[] cths = new Thread[Math.Min(addrs.Count, 40)];
                for (int ci = 0; ci < cths.Length; ci++)
                {
                    string[] addr = addrs[ci];
                    cths[ci] = new Thread(delegate()
                    {
                        BtPeer np = new BtPeer(addr[0], int.Parse(addr[1]), infoHash, string.IsNullOrEmpty(PeerId) ? "-GG0010-" + Guid.NewGuid().ToString("N").Substring(0, 12) : PeerId);
                        try
                        {
                            if (np.Connect(5000) && np.Unchoke(9000)) { lock (connLock) if (usable.Count < 12) usable.Add(np); else np.Dispose(); return; }
                        }
                        catch { }
                        np.Dispose();
                    });
                    cths[ci].IsBackground = true;
                    cths[ci].Start();
                }
                foreach (Thread ct in cths) { try { ct.Join(12000); } catch { } }
            }
            // 被动连接（UPnP 映射端口进来的 peer）也可以用来下载
            List<BtPeer> inb;
            lock (inbound) inb = new List<BtPeer>(inbound);
            if (inb.Count > 0)
            {
                Thread[] iths = new Thread[inb.Count];
                for (int ii = 0; ii < inb.Count; ii++)
                {
                    BtPeer ip2 = inb[ii];
                    iths[ii] = new Thread(delegate()
                    {
                        try
                        {
                            if (ip2.Unchoke(6000))
                            {
                                lock (connLock) if (!usable.Contains(ip2) && usable.Count < 16) usable.Add(ip2);
                            }
                        }
                        catch { }
                    });
                    iths[ii].IsBackground = true;
                    iths[ii].Start();
                }
                foreach (Thread it in iths) { try { it.Join(7000); } catch { } }
            }
            DiagUsable = usable.Count;
            if (usable.Count == 0)
            {
                Status = "无可用 Peer（全部未响应 unchoke）";
                Report();
                return;
            }

            object queueLock = new object();
            int next = 0;
            object doneLock = new object();
            long lastTick = Environment.TickCount;
            long lastDone = Done;
            int fails = 0;

            Thread[] ths = new Thread[usable.Count];
            for (int w = 0; w < usable.Count; w++)
            {
                BtPeer myPeer = usable[w];
                ths[w] = new Thread(delegate()
                {
                    while (!Stopped)
                    {
                        int idx = -1;
                        lock (queueLock)
                        {
                            while (next < Meta.PieceCount && (done[next] || (pieceWanted != null && !pieceWanted[next]))) next++;
                            if (next < Meta.PieceCount) idx = next++; // 占用该 piece
                        }
                        if (idx < 0) break;
                        if (done[idx]) continue;

                        long psz = Meta.PieceSize(idx);
                        // 流水线取整片（多请求在途），单连接也能吃满对端上传
                        byte[] piece = myPeer.FetchPiecePipelined(idx, (int)psz, 32);
                        if (piece == null || piece.Length < psz)
                        {
                            System.Threading.Interlocked.Increment(ref DiagReqFail);
                            lock (queueLock) { next = Math.Min(next, idx); } // 归还队列重试
                            System.Threading.Thread.Sleep(500);
                            continue;
                        }
                        System.Threading.Interlocked.Increment(ref DiagReqOk);
                        if (!Verify(piece, idx))
                        {
                            System.Threading.Interlocked.Increment(ref DiagVerifyFail);
                            lock (queueLock) { next = Math.Min(next, idx); } // 归还队列重试
                            lock (doneLock) fails++;
                            System.Threading.Thread.Sleep(400);
                            continue;
                        }
                        WritePiece(idx, piece);
                        lock (doneLock)
                        {
                            if (!done[idx]) { done[idx] = true; Done += psz; SerializeDone(done); }
                        }
                        Report();   // 立即回调：把 Done / BtPieces 写回任务，异常退出也能续传
                    }
                });
                ths[w].IsBackground = true;
                ths[w].Start();
            }

            DateTime allDone = DateTime.Now.AddMinutes(60);
            while (DateTime.Now < allDone && !Stopped)
            {
                bool finished = true;
                lock (doneLock)
                {
                    for (int di = 0; di < done.Length; di++)
                    {
                        if (pieceWanted != null && !pieceWanted[di]) continue;
                        if (!done[di]) { finished = false; break; }
                    }
                }
                if (finished) break;
                long now = Environment.TickCount;
                long span = now - lastTick;
                if (span >= 1000)
                {
                    Speed = Math.Max(0, (Done - lastDone) * 1000.0 / span);
                    lastTick = now; lastDone = Done;
                }
                Report();
                System.Threading.Thread.Sleep(500);
            }
            foreach (BtPeer p in usable) if (!Stopped) p.Dispose();
        }

        // 带自动重连的流水线下载：
        // · 每个 peer 用 FetchPiecePipelined 一次在途 8 个块，单连接吃满对端上传；
        // · 连接被对端关闭/超时后自动丢弃旧连接，重新连接地址池里的 peer 接着下已完成片之后的 piece；
        // · 已下完的 piece 索引实时写入 DonePiecesSerialized（任务持久化），异常重启后可续传。
        void DownloadPiecesV2(List<BtPeer> handshaked, List<string[]> addrs, bool[] done)
        {
            List<BtPeer> usable = new List<BtPeer>();
            object connLock = new object();
            HashSet<string> dead = new HashSet<string>();
            object queueLock = new object();
            object doneLock = new object();
            int next = 0;
            int emptyRounds = 0;

            // 地址池：元数据阶段已握手 peer 排最前（重连优先），其余 tracker/DHT 地址在后
            List<string[]> pool = new List<string[]>();
            foreach (BtPeer hp in handshaked)
                if (!AddrExists(pool, hp.Ip, hp.Port.ToString())) pool.Add(new string[] { hp.Ip, hp.Port.ToString() });
            foreach (string[] pa in addrs)
                if (!AddrExists(pool, pa[0], pa[1])) pool.Add(pa);

            // 并行向已握手连接发 interested，最多等 12 秒，避免个别不回应 peer 卡住整轮
            List<Thread> uThreads = new List<Thread>();
            foreach (BtPeer myHp in handshaked)
            {
                BtPeer hp = myHp;
                Thread uth = new Thread(delegate()
                {
                    bool ok = false;
                    try { ok = hp.Unchoke(10000); } catch { }
                    if (ok)
                    {
                        lock (connLock) { if (usable.Count < 8) usable.Add(hp); else { try { hp.Dispose(); } catch { } } }
                    }
                    else { try { hp.Dispose(); } catch { } }
                });
                uth.IsBackground = true;
                uThreads.Add(uth);
                uth.Start();
            }
            foreach (Thread ut in uThreads) { try { ut.Join(12000); } catch { } }
            DiagUsable = usable.Count;

            Func<bool> allDone = delegate()
            {
                lock (doneLock)
                {
                    for (int di = 0; di < done.Length; di++)
                    {
                        if (pieceWanted != null && !pieceWanted[di]) continue;
                        if (!done[di]) return false;
                    }
                    return true;
                }
            };

            DateTime endAt = DateTime.Now.AddHours(12);
            while (!Stopped && DateTime.Now < endAt)
            {
                if (allDone()) break;

                if (usable.Count == 0)
                {
                    // 分小批连接未拉黑地址；这里按池顺序，能快速重连上刚才还活着的 peer
                    List<string[]> cand = new List<string[]>();
                    foreach (string[] pa in pool)
                    {
                        string key = pa[0] + ":" + pa[1];
                        if (!dead.Contains(key)) cand.Add(pa);
                    }
                    for (int baseI = 0; baseI < cand.Count && usable.Count == 0 && !Stopped; baseI += 40)
                    {
                        int cnt = Math.Min(40, cand.Count - baseI);
                        Thread[] cths = new Thread[cnt];
                        for (int ci = 0; ci < cnt; ci++)
                        {
                            string[] addr = cand[baseI + ci];
                            cths[ci] = new Thread(delegate()
                            {
                                BtPeer np = null;
                                try
                                {
                                    np = new BtPeer(addr[0], int.Parse(addr[1]), infoHash, string.IsNullOrEmpty(PeerId) ? "-GG0010-" + Guid.NewGuid().ToString("N").Substring(0, 12) : PeerId);
                                    if (np.Connect(emptyRounds == 0 ? 3500 : 2500) && np.Unchoke(emptyRounds == 0 ? 8000 : 6000))
                                    {
                                        lock (connLock) { if (usable.Count < 8) usable.Add(np); else np.Dispose(); }
                                        return;
                                    }
                                }
                                catch { }
                                if (np != null) { try { np.Dispose(); } catch { } }
                                lock (connLock) dead.Add(addr[0] + ":" + addr[1]);
                            });
                            cths[ci].IsBackground = true;
                            cths[ci].Start();
                        }
                        foreach (Thread ct in cths) { try { ct.Join(emptyRounds == 0 ? 12000 : 9000); } catch { } }
                    }
                    DiagUsable = usable.Count;
                    if (usable.Count == 0)
                    {
                        emptyRounds++;
                        if (cand.Count == 0) dead.Clear();   // 一轮全失败：下轮重试
                        if (emptyRounds >= 5)
                        {
                            Status = "无可用 Peer（全部未响应 unchoke）";
                            Report();
                            return;
                        }
                        Status = "正在重连 Peer（" + emptyRounds + "）...";
                        Report();
                        Thread.Sleep(2500);
                        continue;
                    }
                }
                emptyRounds = 0;

                // 启动本轮 worker；每个 worker 独占一个 peer，失败 3 次自动退出
                List<BtPeer> current = new List<BtPeer>(usable);
                usable.Clear();
                int activeWorkers = current.Count;
                foreach (BtPeer myPeer in current)
                {
                    BtPeer p = myPeer;
                    Thread th = new Thread(delegate()
                    {
                        int failStreak = 0;
                        try
                        {
                            while (!Stopped)
                            {
                                int idx = -1;
                                lock (queueLock)
                                {
                                    while (next < Meta.PieceCount && (done[next] || (pieceWanted != null && !pieceWanted[next]))) next++;
                                    if (next < Meta.PieceCount) idx = next++;
                                }
                                if (idx < 0) break;
                                if (done[idx]) continue;

                                long psz = Meta.PieceSize(idx);
                                byte[] piece = p.FetchPiecePipelined(idx, (int)psz, 128);
                                if (piece == null || piece.Length < psz)
                                {
                                    System.Threading.Interlocked.Increment(ref DiagReqFail);
                                    lock (queueLock) { next = Math.Min(next, idx); }
                                    failStreak++;
                                    if (failStreak >= 3) break;
                                    Thread.Sleep(400);
                                    continue;
                                }
                                System.Threading.Interlocked.Increment(ref DiagReqOk);
                                if (!Verify(piece, idx))
                                {
                                    System.Threading.Interlocked.Increment(ref DiagVerifyFail);
                                    lock (queueLock) { next = Math.Min(next, idx); }
                                    failStreak++;
                                    if (failStreak >= 3) break;
                                    Thread.Sleep(400);
                                    continue;
                                }
                                failStreak = 0;
                                WritePiece(idx, piece);
                                lock (doneLock)
                                {
                                    if (!done[idx]) { done[idx] = true; Done += psz; SerializeDone(done); }
                                }
                                Report();
                            }
                        }
                        catch { }
                        finally
                        {
                            lock (connLock)
                            {
                                try { p.Dispose(); } catch { }
                                activeWorkers--;
                            }
                        }
                    });
                    th.IsBackground = true;
                    th.Start();
                }

                long lastTick = Environment.TickCount;
                long lastDone = Done;
                while (!Stopped && DateTime.Now < endAt)
                {
                    if (allDone()) break;
                    int alive;
                    lock (connLock) alive = activeWorkers;
                    if (alive <= 0) break;
                    long now = Environment.TickCount;
                    long span = now - lastTick;
                    if (span >= 1000)
                    {
                        Speed = Math.Max(0, (Done - lastDone) * 1000.0 / span);
                        lastTick = now; lastDone = Done;
                    }
                    Status = "下载中";
                    Report();
                    Thread.Sleep(500);
                }
                if (allDone()) break;
                if (Stopped) break;
                Thread.Sleep(300);
            }
            Speed = 0;
            if (!Stopped && !allDone())
            {
                Status = "未完成";
                Report();
            }
        }

        bool Verify(byte[] piece, int index)
        {
            try
            {
                using (SHA1 sha = SHA1.Create())
                {
                    byte[] hash = sha.ComputeHash(piece);
                    if (Meta.PieceHashes == null || index * 20 + 20 > Meta.PieceHashes.Length) return false;
                    for (int i = 0; i < 20; i++)
                        if (hash[i] != Meta.PieceHashes[index * 20 + i]) return false;
                    return true;
                }
            }
            catch { return false; }
        }

        void WritePiece(int index, byte[] piece)
        {
            List<BtFileSlice> slices = Meta.SlicesOfPiece(index);
            int rc = 0;
            foreach (BtFileSlice s in slices)
            {
                string full = Path.Combine(TargetDir, (string.IsNullOrEmpty(s.RelPath) ? SafeName(displayName) : s.RelPath).Replace('/', '\\'));
                using (FileStream fs = new FileStream(full, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
                {
                    fs.Seek(s.Offset, SeekOrigin.Begin);
                    fs.Write(piece, rc, (int)s.Length);
                }
                rc += (int)s.Length;
            }
        }

        void SerializeDone(bool[] done)
        {
            StringBuilder sb = new StringBuilder();
            bool first = true;
            for (int i = 0; i < done.Length; i++)
                if (done[i]) { if (!first) sb.Append(','); sb.Append(i); first = false; }
            DonePiecesSerialized = sb.ToString();
        }

        void FinalizeFiles()
        {
            // 校验完成后文件已是完整长度，无需额外操作
        }
    }

    // ---------------- UPnP IGD 端口映射（SSDP 发现 + SOAP 控制，零外部依赖） ----------------
    class UpnpDevice
    {
        public string Location = "";
        public string ControlUrl = "";
        public string ServiceType = "";
    }

    static class UpnpMapper
    {
        public static volatile bool Mapped = false;
        public static string Message = "";
        public static string ExternalIp = "";
        static UpnpDevice dev;
        static int mappedPort;
        static readonly object gate = new object();

        // 映射本机 port（TCP）；成功返回 null，失败返回原因
        public static string TryMap(int port)
        {
            lock (gate)
            {
                if (Mapped && mappedPort == port && dev != null) return null;
                ReleaseLocked();
                string location = Environment.GetEnvironmentVariable("GGW_UPNP_URL");
                if (string.IsNullOrEmpty(location))
                {
                    List<string> locs = Discover(2200);
                    foreach (string l in locs)
                        if (Describe(l) != null) { location = l; break; }
                }
                if (string.IsNullOrEmpty(location)) { Message = "未发现支持 UPnP 的路由器"; return Message; }
                UpnpDevice d = Describe(location);
                if (d == null || d.ControlUrl.Length == 0) { Message = "路由器未提供 WANIPConnection 控制地址"; return Message; }
                Uri lu;
                Uri.TryCreate(d.Location, UriKind.Absolute, out lu);
                string lip = LocalIpFor(lu != null ? lu.Host : "239.255.255.250");
                string ext, err;
                if (!AddMapping(d, port, lip, "GeGeWu BT", out ext, out err))
                {
                    Message = "端口映射失败：" + err;
                    return Message;
                }
                dev = d; mappedPort = port; ExternalIp = ext ?? ""; Mapped = true;
                Message = "UPnP 已映射 TCP " + port + " → " + lip + ":" + port + (ExternalIp.Length > 0 ? "（外网 " + ExternalIp + "）" : "");
                return null;
            }
        }

        public static void Release()
        {
            lock (gate) { ReleaseLocked(); }
        }

        static void ReleaseLocked()
        {
            if (!Mapped || dev == null) { Mapped = false; return; }
            try
            {
                string body =
                    "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>" +
                    "<u:DeletePortMapping xmlns:u=\"" + dev.ServiceType + "\"><NewRemoteHost></NewRemoteHost><NewExternalPort>" + mappedPort +
                    "</NewExternalPort><NewProtocol>TCP</NewProtocol></u:DeletePortMapping></s:Body></s:Envelope>";
                SoapPost(dev.ControlUrl, dev.ServiceType + "#DeletePortMapping", body, 2500);
            }
            catch { }
            dev = null; Mapped = false; mappedPort = 0; Message = ""; ExternalIp = "";
        }

        static List<string> Discover(int timeoutMs)
        {
            List<string> locs = new List<string>();
            UdpClient udp = null;
            try
            {
                udp = new UdpClient();
                udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
                IPEndPoint target = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
                string[] sts = { "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:service:WANIPConnection:1", "upnp:rootdevice" };
                foreach (string st in sts)
                {
                    byte[] b = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: " + st + "\r\n\r\n");
                    try { udp.Send(b, b.Length, target); } catch { }
                }
                DateTime until = DateTime.Now.AddMilliseconds(timeoutMs);
                while (DateTime.Now < until)
                {
                    try
                    {
                        udp.Client.ReceiveTimeout = 250;
                        IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                        byte[] r = udp.Receive(ref ep);
                        string s = Encoding.ASCII.GetString(r);
                        Match m = Regex.Match(s, "(?im)^\\s*LOCATION\\s*:\\s*(\\S+)");
                        if (m.Success)
                        {
                            string loc = m.Groups[1].Value.Trim();
                            if (!locs.Contains(loc)) locs.Add(loc);
                        }
                    }
                    catch (SocketException) { }
                }
            }
            catch { }
            finally { try { if (udp != null) udp.Close(); } catch { } }
            return locs;
        }

        static string HttpGet(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.Proxy = null;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static string SoapPost(string url, string soapAction, string body, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "text/xml; charset=\"utf-8\"";
            req.Headers["SOAPACTION"] = "\"" + soapAction + "\"";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.Proxy = null;
            byte[] data = Encoding.UTF8.GetBytes(body);
            req.ContentLength = data.Length;
            using (Stream rs = req.GetRequestStream()) rs.Write(data, 0, data.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        internal static UpnpDevice Describe(string location)
        {
            try { return ParseDevice(HttpGet(location, 2500), location); }
            catch { return null; }
        }

        internal static UpnpDevice ParseDevice(string xml, string location)
        {
            if (string.IsNullOrEmpty(xml)) return null;
            string baseUrl = "";
            Match mb = Regex.Match(xml, "<URLBase>\\s*([^<]+?)\\s*</URLBase>", RegexOptions.IgnoreCase);
            if (mb.Success && mb.Groups[1].Value.StartsWith("http", StringComparison.OrdinalIgnoreCase)) baseUrl = mb.Groups[1].Value;
            if (baseUrl.Length == 0)
            {
                Uri lu;
                if (!Uri.TryCreate(location, UriKind.Absolute, out lu)) return null;
                baseUrl = lu.Scheme + "://" + lu.Authority + "/";
            }
            Match ms = Regex.Match(xml,
                "<service>(?:(?!</service>).)*?<serviceType>\\s*urn:schemas-upnp-org:service:(WANIPConnection|WANPPPConnection):\\d+\\s*</serviceType>(?:(?!</service>).)*?<controlURL>\\s*([^<]+?)\\s*</controlURL>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!ms.Success) return null;
            string svc = "urn:schemas-upnp-org:service:" + ms.Groups[1].Value + ":1";
            string ctl = ms.Groups[2].Value.Trim();
            if (!ctl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !ctl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                try { ctl = new Uri(new Uri(baseUrl), ctl).ToString(); } catch { return null; }
            }
            UpnpDevice d = new UpnpDevice();
            d.Location = location; d.ControlUrl = ctl; d.ServiceType = svc;
            return d;
        }

        internal static string LocalIpFor(string host)
        {
            try
            {
                using (Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect(host, 1900);
                    IPEndPoint ep = (IPEndPoint)s.LocalEndPoint;
                    if (ep != null && ep.Address != null) return ep.Address.ToString();
                }
            }
            catch { }
            try
            {
                foreach (IPAddress a in Dns.GetHostAddresses(Dns.GetHostName()))
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) return a.ToString();
            }
            catch { }
            return "127.0.0.1";
        }

        internal static bool AddMapping(UpnpDevice d, int port, string localIp, string desc, out string extIp, out string err)
        {
            extIp = ""; err = "";
            try
            {
                string ext, e2;
                if (GetExternalIp(d, out ext, out e2)) extIp = ext ?? "";
                string body =
                    "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>" +
                    "<u:AddPortMapping xmlns:u=\"" + d.ServiceType + "\">" +
                    "<NewRemoteHost></NewRemoteHost><NewExternalPort>" + port + "</NewExternalPort><NewProtocol>TCP</NewProtocol>" +
                    "<NewInternalPort>" + port + "</NewInternalPort><NewInternalClient>" + localIp + "</NewInternalClient>" +
                    "<NewEnabled>1</NewEnabled><NewPortMappingDescription>" + desc + "</NewPortMappingDescription><NewLeaseDuration>0</NewLeaseDuration>" +
                    "</u:AddPortMapping></s:Body></s:Envelope>";
                SoapPost(d.ControlUrl, d.ServiceType + "#AddPortMapping", body, 4000);
                return true;
            }
            catch (WebException we) { err = WebErrorText(we); return false; }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        internal static bool GetExternalIp(UpnpDevice d, out string ip, out string err)
        {
            ip = ""; err = "";
            try
            {
                string body =
                    "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>" +
                    "<u:GetExternalIPAddress xmlns:u=\"" + d.ServiceType + "\"></u:GetExternalIPAddress></s:Body></s:Envelope>";
                string resp = SoapPost(d.ControlUrl, d.ServiceType + "#GetExternalIPAddress", body, 3000);
                Match m = Regex.Match(resp, "<NewExternalIPAddress>\\s*([^<]*?)\\s*</NewExternalIPAddress>", RegexOptions.IgnoreCase);
                if (m.Success) ip = m.Groups[1].Value.Trim();
                return true;
            }
            catch (WebException we) { err = WebErrorText(we); return false; }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        static string WebErrorText(WebException we)
        {
            try
            {
                if (we.Response != null)
                {
                    using (StreamReader sr = new StreamReader(we.Response.GetResponseStream(), Encoding.UTF8))
                    {
                        string t = sr.ReadToEnd();
                        Match m = Regex.Match(t, "<errorDescription>\\s*([^<]+?)\\s*</errorDescription>", RegexOptions.IgnoreCase);
                        if (m.Success) return m.Groups[1].Value;
                    }
                }
            }
            catch { }
            return we.Message;
        }
    }
}
