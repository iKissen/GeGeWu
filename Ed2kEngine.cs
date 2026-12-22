using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace DesktopGrids
{
    // ---------------- MD4（RFC 1320）：eD2K 文件哈希 / 分片校验用，.NET 3.5 自带库没有 ----------------
    static class Md4
    {
        static uint Rotl(uint x, int s) { return (x << s) | (x >> (32 - s)); }

        public static byte[] Hash(byte[] data) { return Hash(data, 0, data == null ? 0 : data.Length); }

        public static byte[] Hash(byte[] data, int offset, int count)
        {
            uint a = 0x67452301, b = 0xefcdab89, c = 0x98badcfe, d = 0x10325476;
            int n = count;
            int i = offset;
            int fullEnd = offset + (n & ~63);
            for (; i < fullEnd; i += 64) Transform(ref a, ref b, ref c, ref d, data, i);

            int tail = n & 63;
            byte[] blk = new byte[128];
            if (tail > 0) Buffer.BlockCopy(data, i, blk, 0, tail);
            blk[tail] = 0x80;
            int totalLen = tail < 56 ? 64 : 128;
            ulong bits = (ulong)n * 8UL;
            for (int k = 0; k < 8; k++) blk[totalLen - 8 + k] = (byte)(bits >> (8 * k));
            Transform(ref a, ref b, ref c, ref d, blk, 0);
            if (totalLen == 128) Transform(ref a, ref b, ref c, ref d, blk, 64);

            byte[] outb = new byte[16];
            PutLE(outb, 0, a); PutLE(outb, 4, b); PutLE(outb, 8, c); PutLE(outb, 12, d);
            return outb;
        }

        static void PutLE(byte[] b, int off, uint v)
        {
            b[off] = (byte)v; b[off + 1] = (byte)(v >> 8); b[off + 2] = (byte)(v >> 16); b[off + 3] = (byte)(v >> 24);
        }

        static void Transform(ref uint a, ref uint b, ref uint c, ref uint d, byte[] x, int off)
        {
            uint[] X = new uint[16];
            for (int i = 0; i < 16; i++)
                X[i] = (uint)(x[off + i * 4] | (x[off + i * 4 + 1] << 8) | (x[off + i * 4 + 2] << 16) | (x[off + i * 4 + 3] << 24));
            uint A = a, B = b, C = c, D = d;

            // Round 1
            a = Rotl(a + ((b & c) | (~b & d)) + X[0], 3);
            d = Rotl(d + ((a & b) | (~a & c)) + X[1], 7);
            c = Rotl(c + ((d & a) | (~d & b)) + X[2], 11);
            b = Rotl(b + ((c & d) | (~c & a)) + X[3], 19);
            a = Rotl(a + ((b & c) | (~b & d)) + X[4], 3);
            d = Rotl(d + ((a & b) | (~a & c)) + X[5], 7);
            c = Rotl(c + ((d & a) | (~d & b)) + X[6], 11);
            b = Rotl(b + ((c & d) | (~c & a)) + X[7], 19);
            a = Rotl(a + ((b & c) | (~b & d)) + X[8], 3);
            d = Rotl(d + ((a & b) | (~a & c)) + X[9], 7);
            c = Rotl(c + ((d & a) | (~d & b)) + X[10], 11);
            b = Rotl(b + ((c & d) | (~c & a)) + X[11], 19);
            a = Rotl(a + ((b & c) | (~b & d)) + X[12], 3);
            d = Rotl(d + ((a & b) | (~a & c)) + X[13], 7);
            c = Rotl(c + ((d & a) | (~d & b)) + X[14], 11);
            b = Rotl(b + ((c & d) | (~c & a)) + X[15], 19);

            // Round 2
            a = Rotl(a + ((b & c) | (b & d) | (c & d)) + X[0] + 0x5a827999, 3);
            d = Rotl(d + ((a & b) | (a & c) | (b & c)) + X[4] + 0x5a827999, 5);
            c = Rotl(c + ((d & a) | (d & b) | (a & b)) + X[8] + 0x5a827999, 9);
            b = Rotl(b + ((c & d) | (c & a) | (d & a)) + X[12] + 0x5a827999, 13);
            a = Rotl(a + ((b & c) | (b & d) | (c & d)) + X[1] + 0x5a827999, 3);
            d = Rotl(d + ((a & b) | (a & c) | (b & c)) + X[5] + 0x5a827999, 5);
            c = Rotl(c + ((d & a) | (d & b) | (a & b)) + X[9] + 0x5a827999, 9);
            b = Rotl(b + ((c & d) | (c & a) | (d & a)) + X[13] + 0x5a827999, 13);
            a = Rotl(a + ((b & c) | (b & d) | (c & d)) + X[2] + 0x5a827999, 3);
            d = Rotl(d + ((a & b) | (a & c) | (b & c)) + X[6] + 0x5a827999, 5);
            c = Rotl(c + ((d & a) | (d & b) | (a & b)) + X[10] + 0x5a827999, 9);
            b = Rotl(b + ((c & d) | (c & a) | (d & a)) + X[14] + 0x5a827999, 13);
            a = Rotl(a + ((b & c) | (b & d) | (c & d)) + X[3] + 0x5a827999, 3);
            d = Rotl(d + ((a & b) | (a & c) | (b & c)) + X[7] + 0x5a827999, 5);
            c = Rotl(c + ((d & a) | (d & b) | (a & b)) + X[11] + 0x5a827999, 9);
            b = Rotl(b + ((c & d) | (c & a) | (d & a)) + X[15] + 0x5a827999, 13);

            // Round 3
            a = Rotl(a + (b ^ c ^ d) + X[0] + 0x6ed9eba1, 3);
            d = Rotl(d + (a ^ b ^ c) + X[8] + 0x6ed9eba1, 9);
            c = Rotl(c + (d ^ a ^ b) + X[4] + 0x6ed9eba1, 11);
            b = Rotl(b + (c ^ d ^ a) + X[12] + 0x6ed9eba1, 15);
            a = Rotl(a + (b ^ c ^ d) + X[2] + 0x6ed9eba1, 3);
            d = Rotl(d + (a ^ b ^ c) + X[10] + 0x6ed9eba1, 9);
            c = Rotl(c + (d ^ a ^ b) + X[6] + 0x6ed9eba1, 11);
            b = Rotl(b + (c ^ d ^ a) + X[14] + 0x6ed9eba1, 15);
            a = Rotl(a + (b ^ c ^ d) + X[1] + 0x6ed9eba1, 3);
            d = Rotl(d + (a ^ b ^ c) + X[9] + 0x6ed9eba1, 9);
            c = Rotl(c + (d ^ a ^ b) + X[5] + 0x6ed9eba1, 11);
            b = Rotl(b + (c ^ d ^ a) + X[13] + 0x6ed9eba1, 15);
            a = Rotl(a + (b ^ c ^ d) + X[3] + 0x6ed9eba1, 3);
            d = Rotl(d + (a ^ b ^ c) + X[11] + 0x6ed9eba1, 9);
            c = Rotl(c + (d ^ a ^ b) + X[7] + 0x6ed9eba1, 11);
            b = Rotl(b + (c ^ d ^ a) + X[15] + 0x6ed9eba1, 15);

            a += A; b += B; c += C; d += D;
        }
    }

    // ---------------- ed2k:// 链接解析 ----------------
    // 支持：ed2k://|file|名称|大小|MD4哈希|/ 以及带 h= / sources,ip:port,... 的可选段
    class Ed2kLink
    {
        public string Raw = "";
        public string Name = "";
        public long Size = 0;
        public string HashHex = "";
        public byte[] Hash;
        public List<string[]> Sources = new List<string[]>();   // ip, port

        public const long PartSize = 9728000;

        public static bool IsEd2k(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            return s.TrimStart().StartsWith("ed2k://", StringComparison.OrdinalIgnoreCase);
        }

        public static Ed2kLink Parse(string url)
        {
            if (!IsEd2k(url)) return null;
            try
            {
                string s = url.Trim();
                string body = s.Substring("ed2k://".Length);
                string[] tok = body.Split('|');
                int t = 0;
                if (t < tok.Length && tok[t].Length == 0) t++;          // 开头的 "|"
                if (t >= tok.Length || !string.Equals(tok[t], "file", StringComparison.OrdinalIgnoreCase)) return null;
                t++;
                if (t + 2 >= tok.Length) return null;
                string name = tok[t++];
                string sizeStr = tok[t++];
                string hashHex = tok[t++];
                long size;
                if (!long.TryParse(sizeStr, out size) || size <= 0) return null;
                hashHex = hashHex.Trim();
                if (hashHex.Length != 32) return null;
                byte[] hash = new byte[16];
                for (int i = 0; i < 16; i++)
                {
                    int hi = HexVal(hashHex[i * 2]), lo = HexVal(hashHex[i * 2 + 1]);
                    if (hi < 0 || lo < 0) return null;
                    hash[i] = (byte)((hi << 4) | lo);
                }
                Ed2kLink l = new Ed2kLink();
                l.Raw = s;
                try { name = Uri.UnescapeDataString(name); } catch { }
                l.Name = SanitizeName(name);
                l.Size = size;
                l.HashHex = hashHex.ToUpperInvariant();
                l.Hash = hash;
                for (; t < tok.Length; t++)
                {
                    string opt = tok[t].Trim();
                    if (opt.Length == 0 || opt == "/") continue;
                    string low = opt.ToLowerInvariant();
                    if (low.StartsWith("sources"))
                    {
                        string[] items = opt.Split(',');
                        for (int i = 1; i < items.Length; i++)
                        {
                            string it = items[i].Trim();
                            int c = it.LastIndexOf(':');
                            if (c <= 0) continue;
                            int port;
                            if (!int.TryParse(it.Substring(c + 1), out port) || port <= 0 || port > 65535) continue;
                            string ip = it.Substring(0, c).Trim();
                            if (ip.Length == 0) continue;
                            l.Sources.Add(new string[] { ip, port.ToString() });
                        }
                    }
                }
                return l;
            }
            catch { return null; }
        }

        static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        public static string SanitizeName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "ed2k_download";
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            n = n.Trim();
            if (n.Length == 0) return "ed2k_download";
            return n;
        }

        // eD2K 根哈希：≤1 个分片 = MD4(整文件)；多分片 = MD4(各分片 MD4 拼接)；eMule 对「分片整数倍且 >1 片」的文件会追加一个空分片哈希
        public static byte[] ComputeRootHash(List<byte[]> partHashes, long size)
        {
            if (partHashes == null || partHashes.Count == 0) return Md4.Hash(new byte[0]);
            if (partHashes.Count == 1 && size <= PartSize) return partHashes[0];
            bool extraEmpty = size > PartSize && (size % PartSize) == 0;
            int total = partHashes.Count * 16 + (extraEmpty ? 16 : 0);
            byte[] cat = new byte[total];
            int off = 0;
            foreach (byte[] h in partHashes) { Buffer.BlockCopy(h, 0, cat, off, 16); off += 16; }
            if (extraEmpty) { byte[] eh = Md4.Hash(new byte[0]); Buffer.BlockCopy(eh, 0, cat, off, 16); }
            return Md4.Hash(cat);
        }

        public static string Hex(byte[] b)
        {
            StringBuilder sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("X2"));
            return sb.ToString();
        }

        public static byte[] FromHex(string hex)
        {
            if (hex == null || hex.Length != 32) return null;
            byte[] b = new byte[16];
            for (int i = 0; i < 16; i++)
            {
                int hi = HexVal(hex[i * 2]), lo = HexVal(hex[i * 2 + 1]);
                if (hi < 0 || lo < 0) return null;
                b[i] = (byte)((hi << 4) | lo);
            }
            return b;
        }
    }

    class Ed2kServer
    {
        public string Host;
        public int Port;
        public Ed2kServer(string host, int port) { Host = host; Port = port; }
    }

    // eD2K 服务器列表：内置 eMule-security 列表，启动时尝试从网络刷新（缓存 7 天）
    static class Ed2kServers
    {
        const string MetUrl = "http://upd.emule-security.org/server.met";
        static readonly string[,] Builtin = new string[,]
        {
            {"176.123.5.89","4725"},{"176.125.242.230","5555"},{"85.17.116.222","6082"},{"91.208.162.87","4232"},
            {"176.116.0.51","6555"},{"85.121.5.137","4232"},{"176.116.0.62","7555"},{"91.208.162.182","4232"},
            {"54.37.74.32","4661"},{"77.42.68.79","4232"},{"212.95.35.240","4232"},{"91.208.162.55","4235"},
            {"57.128.161.24","6666"},{"146.19.248.158","4325"},{"57.131.35.107","4232"},{"82.192.72.186","4661"},
            {"85.137.248.210","56612"},{"37.15.63.130","4232"},{"143.246.192.192","4232"}
        };
        static List<Ed2kServer> cached;
        static object gate = new object();

        static string CacheDir()
        {
            string root = AppData.DataRoot;
            if (string.IsNullOrEmpty(root))
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                root = Path.Combine(Path.Combine(local, "GeGeWu"), "data");
            }
            return root;
        }

        public static List<Ed2kServer> Load()
        {
            lock (gate)
            {
                if (cached != null) return cached;
                string file = Path.Combine(CacheDir(), "ed2k_servers.txt");
                bool needRefresh = true;
                try
                {
                    if (File.Exists(file))
                    {
                        DateTime wt = File.GetLastWriteTimeUtc(file);
                        if ((DateTime.UtcNow - wt).TotalDays < 7)
                        {
                            List<Ed2kServer> list = ParseText(File.ReadAllText(file));
                            if (list.Count > 0) { cached = list; needRefresh = false; }
                        }
                    }
                }
                catch { }
                if (needRefresh)
                {
                    List<Ed2kServer> fetched = FetchMet();
                    if (fetched != null && fetched.Count > 0)
                    {
                        cached = fetched;
                        try
                        {
                            Directory.CreateDirectory(CacheDir());
                            StringBuilder sb = new StringBuilder();
                            foreach (Ed2kServer sv in fetched) sb.Append(sv.Host).Append(':').Append(sv.Port).Append("\r\n");
                            File.WriteAllText(file, sb.ToString());
                        }
                        catch { }
                    }
                    else if (cached == null) cached = ParseText(File.Exists(file) ? TryRead(file) : "");
                    if (cached == null || cached.Count == 0) cached = BuiltinList();
                }
                return cached;
            }
        }

        static string TryRead(string f) { try { return File.ReadAllText(f); } catch { return ""; } }

        static List<Ed2kServer> BuiltinList()
        {
            List<Ed2kServer> list = new List<Ed2kServer>();
            for (int i = 0; i < Builtin.GetLength(0); i++)
            {
                int port;
                if (int.TryParse(Builtin[i, 1], out port)) list.Add(new Ed2kServer(Builtin[i, 0], port));
            }
            return list;
        }

        static List<Ed2kServer> ParseText(string text)
        {
            List<Ed2kServer> list = new List<Ed2kServer>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                int c = line.LastIndexOf(':');
                if (c <= 0) continue;
                int port;
                if (!int.TryParse(line.Substring(c + 1), out port) || port <= 0 || port > 65535) continue;
                list.Add(new Ed2kServer(line.Substring(0, c).Trim(), port));
            }
            return list;
        }

        // 下载并解析 server.met：header(1) + count(4) + entries[ip4, port2, tagcount4, tags...]
        static List<Ed2kServer> FetchMet()
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(MetUrl);
                req.Proxy = null;
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.KeepAlive = false;
                byte[] data;
                using (WebResponse resp = req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[4096];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, n);
                        if (ms.Length > 512 * 1024) break;
                    }
                    data = ms.ToArray();
                }
                return ParseMet(data);
            }
            catch { return null; }
        }

        public static List<Ed2kServer> ParseMet(byte[] d)
        {
            List<Ed2kServer> list = new List<Ed2kServer>();
            try
            {
                if (d == null || d.Length < 6) return list;
                if (d[0] != 0xE0 && d[0] != 0x0E && d[0] != 0xE1) return list;
                int cnt = (int)(d[1] | (d[2] << 8) | (d[3] << 16) | (d[4] << 24));
                if (cnt < 0 || cnt > 5000) return list;
                int p = 5;
                for (int i = 0; i < cnt; i++)
                {
                    if (p + 10 > d.Length) break;
                    string ip = d[p] + "." + d[p + 1] + "." + d[p + 2] + "." + d[p + 3];
                    int port = d[p + 4] | (d[p + 5] << 8);
                    int tc = (int)(d[p + 6] | (d[p + 7] << 8) | (d[p + 8] << 16) | (d[p + 9] << 24));
                    p += 10;
                    if (tc < 0 || tc > 200) break;
                    bool bad = false;
                    for (int j = 0; j < tc; j++)
                    {
                        if (p + 3 > d.Length) { bad = true; break; }
                        int tt = d[p]; p++;
                        int nl = d[p] | (d[p + 1] << 8); p += 2;
                        p += nl;
                        if (p > d.Length) { bad = true; break; }
                        int valSize = -1;
                        if (tt == 2) { if (p + 2 > d.Length) { bad = true; break; } int vl = d[p] | (d[p + 1] << 8); p += 2; p += vl; }
                        else if (tt == 1) valSize = 16;
                        else if (tt == 3 || tt == 4) valSize = 4;
                        else if (tt == 5) valSize = 1;
                        else if (tt == 8) valSize = 2;
                        else if (tt == 9) valSize = 1;
                        else if (tt == 11) valSize = 8;
                        else if (tt == 7) { if (p + 4 > d.Length) { bad = true; break; } int bl = d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (d[p + 3] << 24); p += 4 + bl; }
                        else { bad = true; break; }
                        if (valSize >= 0) p += valSize;
                        if (p > d.Length) { bad = true; break; }
                    }
                    if (bad) break;
                    if (port > 0 && ip != "0.0.0.0") list.Add(new Ed2kServer(ip, port));
                }
            }
            catch { }
            return list;
        }

        public static string UserHashHex()
        {
            try
            {
                byte[] h = Md4.Hash(Encoding.UTF8.GetBytes("GeGeWu-ed2k|" + Environment.MachineName + "|" + Environment.UserName));
                return Ed2kLink.Hex(h);
            }
            catch { return "474757550B0C0D0E0F10111213141516"; }
        }
    }

    // eD2K TCP 底层：封包读写 + 服务器/客户端用到的 tag 编码
    static class Ed2kWire
    {
        public static byte[] TagStr(string name, string val)
        {
            byte[] nb = Encoding.GetEncoding(28591).GetBytes(name);
            byte[] vb = Encoding.UTF8.GetBytes(val ?? "");
            byte[] r = new byte[1 + 2 + nb.Length + 2 + vb.Length];
            int p = 0;
            r[p++] = 2; r[p++] = (byte)nb.Length; r[p++] = (byte)(nb.Length >> 8);
            Buffer.BlockCopy(nb, 0, r, p, nb.Length); p += nb.Length;
            r[p++] = (byte)vb.Length; r[p++] = (byte)(vb.Length >> 8);
            Buffer.BlockCopy(vb, 0, r, p, vb.Length);
            return r;
        }

        public static byte[] TagInt(string name, uint val)
        {
            byte[] nb = Encoding.GetEncoding(28591).GetBytes(name);
            byte[] r = new byte[1 + 2 + nb.Length + 4];
            int p = 0;
            r[p++] = 3; r[p++] = (byte)nb.Length; r[p++] = (byte)(nb.Length >> 8);
            Buffer.BlockCopy(nb, 0, r, p, nb.Length); p += nb.Length;
            r[p++] = (byte)val; r[p++] = (byte)(val >> 8); r[p++] = (byte)(val >> 16); r[p++] = (byte)(val >> 24);
            return r;
        }

        public static byte[] Packet(byte prot, byte op, byte[] payload)
        {
            int plen = payload == null ? 0 : payload.Length;
            byte[] pkt = new byte[5 + plen + 1];
            pkt[0] = prot;
            int len = plen + 1;
            pkt[1] = (byte)len; pkt[2] = (byte)(len >> 8); pkt[3] = (byte)(len >> 16); pkt[4] = (byte)(len >> 24);
            pkt[5] = op;
            if (plen > 0) Buffer.BlockCopy(payload, 0, pkt, 6, plen);
            return pkt;
        }

        public static void Send(NetworkStream ns, byte prot, byte op, byte[] payload)
        {
            byte[] pkt = Packet(prot, op, payload);
            ns.Write(pkt, 0, pkt.Length);
        }

        public static uint U32(byte[] b, int off)
        {
            return (uint)(b[off] | (b[off + 1] << 8) | (b[off + 2] << 16) | (b[off + 3] << 24));
        }

        public static ulong U64(byte[] b, int off)
        {
            return (ulong)U32(b, off) | ((ulong)U32(b, off + 4) << 32);
        }
    }

    // 带缓冲状态的 TCP 帧读取器：超时返回 0 且保留已读到的半帧，下次调用继续拼（慢速链路不断帧）
    class Ed2kStream
    {
        NetworkStream ns;
        byte[] hdr = new byte[5];
        int hdrGot = 0;
        byte[] body;
        int bodySize = -1;
        int bodyGot = 0;

        public Ed2kStream(NetworkStream ns) { this.ns = ns; }

        // 1=读到完整一帧；0=超时（状态保留）；-1=连接关闭/出错
        public int ReadPacket(int timeoutMs, out byte prot, out byte op, out byte[] payload)
        {
            prot = 0; op = 0; payload = null;
            if (ns == null) return -1;
            try { ns.ReadTimeout = timeoutMs; } catch { return -1; }
            while (hdrGot < 5)
            {
                int n;
                try { n = ns.Read(hdr, hdrGot, 5 - hdrGot); }
                catch (IOException) { return 0; }
                catch { return -1; }
                if (n <= 0) return -1;
                hdrGot += n;
            }
            if (bodySize < 0)
            {
                int size = hdr[1] | (hdr[2] << 8) | (hdr[3] << 16) | (hdr[4] << 24);
                if (size < 0 || size > 8 * 1024 * 1024) return -1;
                bodySize = size;
                body = new byte[size];
                bodyGot = 0;
            }
            while (bodyGot < bodySize)
            {
                int n;
                try { n = ns.Read(body, bodyGot, bodySize - bodyGot); }
                catch (IOException) { return 0; }
                catch { return -1; }
                if (n <= 0) return -1;
                bodyGot += n;
            }
            prot = hdr[0];
            op = bodySize > 0 ? body[0] : (byte)0;
            payload = new byte[bodySize > 0 ? bodySize - 1 : 0];
            if (bodySize > 1) Buffer.BlockCopy(body, 1, payload, 0, bodySize - 1);
            hdrGot = 0; bodySize = -1; body = null; bodyGot = 0;
            return 1;
        }
    }

    // ---------------- eD2K 服务器查询（登录 + 查源） ----------------
    static class Ed2kDiscovery
    {
        public static int LastLoginClientId = 0;
        public static string LastServerIp = "";
        public static int LastServerPort = 0;
        static readonly object infoLock = new object();

        public static byte[] BuildLogin(out string userHashHex)
        {
            userHashHex = Ed2kServers.UserHashHex();
            byte[] uh = Ed2kLink.FromHex(userHashHex);
            if (uh == null) uh = new byte[16];
            int port = 4662;
            byte[] tags = Concat(
                Ed2kWire.TagStr("\x01", "GeGeWu"),
                Ed2kWire.TagInt("\x11", 0x3C),
                Ed2kWire.TagInt("\x0F", (uint)port),
                Ed2kWire.TagInt("\x20", 1));
            byte[] pay = new byte[16 + 4 + 2 + 4 + tags.Length];
            int p = 0;
            Buffer.BlockCopy(uh, 0, pay, p, 16); p += 16;
            pay[p++] = 0; pay[p++] = 0; pay[p++] = 0; pay[p++] = 0;
            pay[p++] = (byte)port; pay[p++] = (byte)(port >> 8);
            pay[p++] = 4; pay[p++] = 0; pay[p++] = 0; pay[p++] = 0;
            Buffer.BlockCopy(tags, 0, pay, p, tags.Length);
            return pay;
        }

        public static byte[] Concat(params byte[][] arrs)
        {
            int total = 0;
            foreach (byte[] a in arrs) if (a != null) total += a.Length;
            byte[] r = new byte[total];
            int p = 0;
            foreach (byte[] a in arrs) if (a != null) { Buffer.BlockCopy(a, 0, r, p, a.Length); p += a.Length; }
            return r;
        }

        // 对单个服务器：登录 → OP_GETSOURCES → 读 OP_FOUNDSOURCES / OP_FOUNDSOURCES_OBFU；返回找到的源 ip,port
        public static List<string[]> QueryOne(Ed2kServer sv, byte[] fileHash, long fileSize, int timeoutMs, bool recordLogin)
        {
            List<string[]> res = new List<string[]>();
            TcpClient tcp = null;
            try
            {
                tcp = new TcpClient();
                IAsyncResult ar = tcp.BeginConnect(sv.Host, sv.Port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(4000, false)) return res;
                tcp.EndConnect(ar);
                tcp.NoDelay = true;
                NetworkStream ns = tcp.GetStream();
                Ed2kStream st = new Ed2kStream(ns);
                string uhHex;
                byte[] login = BuildLogin(out uhHex);
                Ed2kWire.Send(ns, 0xE3, 0x01, login);

                DateTime deadline = DateTime.Now.AddMilliseconds(timeoutMs);
                bool gotId = false;
                byte prot, op; byte[] pl;
                while (DateTime.Now < deadline && !gotId)
                {
                    int r = st.ReadPacket(600, out prot, out op, out pl);
                    if (r < 0) return res;
                    if (r == 0) continue;
                    if (prot == 0xE3 && op == 0x40 && pl.Length >= 16)
                    {
                        gotId = true;
                        if (recordLogin)
                        {
                            lock (infoLock)
                            {
                                LastLoginClientId = (int)Ed2kWire.U32(pl, 0);
                                if (string.IsNullOrEmpty(LastServerIp)) { LastServerIp = sv.Host; LastServerPort = sv.Port; }
                            }
                        }
                    }
                    else if (prot == 0xE3 && op == 0x38) { /* 服务器公告/错误信息：忽略 */ }
                }
                if (!gotId) return res;

                byte[] req = new byte[20];
                Buffer.BlockCopy(fileHash, 0, req, 0, 16);
                uint sz = (uint)(fileSize & 0xFFFFFFFFL);
                req[16] = (byte)sz; req[17] = (byte)(sz >> 8); req[18] = (byte)(sz >> 16); req[19] = (byte)(sz >> 24);
                Ed2kWire.Send(ns, 0xE3, 0x19, req);

                DateTime until = DateTime.Now.AddSeconds(4);
                while (DateTime.Now < until)
                {
                    int r = st.ReadPacket(700, out prot, out op, out pl);
                    if (r < 0) break;
                    if (r == 0) continue;
                    if (prot == 0xE3 && op == 0x42 && pl.Length >= 17)
                    {
                        int cnt = pl[16];
                        for (int i = 0; i < cnt; i++)
                        {
                            int o = 17 + i * 6;
                            if (o + 6 > pl.Length) break;
                            uint sid = Ed2kWire.U32(pl, o);
                            int sport = pl[o + 4] | (pl[o + 5] << 8);
                            string ip = (sid & 0xFF) + "." + ((sid >> 8) & 0xFF) + "." + ((sid >> 16) & 0xFF) + "." + ((sid >> 24) & 0xFF);
                            if (sport > 0 && ip != "0.0.0.0") res.Add(new string[] { ip, sport.ToString() });
                        }
                        if (cnt > 0) break;
                    }
                    else if (prot == 0xE3 && op == 0x44 && pl.Length >= 17)
                    {
                        // 混淆源：只取 obf==0 的（未混淆）条目
                        int cnt = pl[16];
                        int o = 17;
                        for (int i = 0; i < cnt; i++)
                        {
                            if (o + 6 > pl.Length) break;
                            uint sid = Ed2kWire.U32(pl, o);
                            int sport = pl[o + 4] | (pl[o + 5] << 8);
                            int obf = pl[o + 6];
                            o += 7;
                            if ((obf & 0x08) != 0) o += 16;   // 附带 userhash
                            if (obf == 0)
                            {
                                string ip = (sid & 0xFF) + "." + ((sid >> 8) & 0xFF) + "." + ((sid >> 16) & 0xFF) + "." + ((sid >> 24) & 0xFF);
                                if (sport > 0 && ip != "0.0.0.0") res.Add(new string[] { ip, sport.ToString() });
                            }
                        }
                        if (res.Count > 0) break;
                    }
                    else if (prot == 0xE3 && op == 0x34) { /* server status */ }
                }
            }
            catch { }
            finally { try { if (tcp != null) tcp.Close(); } catch { } }
            return res;
        }

        // 并行查询全部服务器（最多 16 个并发）；返回去重后的源列表
        public static List<string[]> QuerySources(byte[] fileHash, long fileSize, List<Ed2kServer> servers, int timeoutMs)
        {
            List<string[]> all = new List<string[]>();
            if (servers == null || servers.Count == 0) return all;
            object gate = new object();
            List<Thread> threads = new List<Thread>();
            int maxConc = 16;
            int idx = 0;
            int loginRecorded = 0;
            while (idx < servers.Count)
            {
                int batchEnd = Math.Min(servers.Count, idx + maxConc);
                threads.Clear();
                for (int i = idx; i < batchEnd; i++)
                {
                    Ed2kServer sv = servers[i];
                    bool rec = true;
                    Thread th = new Thread(delegate()
                    {
                        try
                        {
                            List<string[]> srcs = QueryOne(sv, fileHash, fileSize, timeoutMs, rec);
                            if (srcs.Count > 0) lock (gate) { all.AddRange(srcs); }
                        }
                        catch { }
                    });
                    th.IsBackground = true;
                    th.Start();
                    threads.Add(th);
                }
                foreach (Thread th in threads) { try { th.Join(12000); } catch { } }
                idx = batchEnd;
            }
            // 去重
            List<string[]> uniq = new List<string[]>();
            HashSet<string> seen = new HashSet<string>();
            foreach (string[] s in all)
            {
                string k = s[0] + ":" + s[1];
                if (seen.Contains(k)) continue;
                seen.Add(k);
                uniq.Add(s);
            }
            return uniq;
        }
    }

    // ---------------- eMule 客户端-客户端 TCP 会话（从单个源下载） ----------------
    class Ed2kPeerSession : IDisposable
    {
        Ed2kLink link;
        string ip; int port;
        TcpClient tcp;
        NetworkStream ns;
        Ed2kStream st;
        volatile bool disposed = false;
        public bool IsDisposed { get { return disposed; } }
        public long RecvBytes = 0;
        public int QueueRank = -1;       // 排队名次（-1=未知）
        public int CompleteFileParts = -1; // 对端 FILESTATUS：0=完整文件；>0=该源只有部分分片
        public string DiagStage = "";
        public bool PeerHasIncompleteFile = false;

        public Ed2kPeerSession(Ed2kLink link, string ip, int port)
        {
            this.link = link; this.ip = ip; this.port = port;
        }

        public bool Connect(int timeoutMs)
        {
            try
            {
                tcp = new TcpClient();
                IAsyncResult ar = tcp.BeginConnect(ip, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false)) { Close(); return false; }
                tcp.EndConnect(ar);
                tcp.NoDelay = true;
                ns = tcp.GetStream();
                st = new Ed2kStream(ns);
                return true;
            }
            catch { Close(); return false; }
        }

        byte[] HelloPayload()
        {
            byte[] uh = Ed2kLink.FromHex(Ed2kServers.UserHashHex());
            if (uh == null) uh = new byte[16];
            int port2 = 4662;
            uint mis1 = (1u << 28) | (4u << 24) | (4u << 12);
            uint mis2 = (1u << 4);   // 声明支持大文件（>4GB 必须）
            uint ver = (0u << 17) | (60u << 10);
            byte[] tags = Ed2kDiscovery.Concat(
                Ed2kWire.TagStr("\x01", "GeGeWu"),
                Ed2kWire.TagInt("\x11", 0x3C),
                Ed2kWire.TagInt("\xF9", 4662),
                Ed2kWire.TagInt("\xFA", mis1),
                Ed2kWire.TagInt("\xFE", mis2),
                Ed2kWire.TagInt("\xFB", ver));
            byte[] pay = new byte[1 + 16 + 4 + 2 + 4 + tags.Length + 4 + 2];
            int p = 0;
            pay[p++] = 0x10;
            Buffer.BlockCopy(uh, 0, pay, p, 16); p += 16;
            uint cid = 0;   // 不携带服务器分配的 clientID（避免与 serverIP/serverPort=0 不一致被对端当作伪造 HighID）
            pay[p++] = (byte)cid; pay[p++] = (byte)(cid >> 8); pay[p++] = (byte)(cid >> 16); pay[p++] = (byte)(cid >> 24);
            pay[p++] = (byte)port2; pay[p++] = (byte)(port2 >> 8);
            pay[p++] = 6; pay[p++] = 0; pay[p++] = 0; pay[p++] = 0;
            Buffer.BlockCopy(tags, 0, pay, p, tags.Length); p += tags.Length;
            // serverIP（4）+ serverPort（2）：0 表示未知
            pay[p++] = 0; pay[p++] = 0; pay[p++] = 0; pay[p++] = 0;
            pay[p++] = 0; pay[p++] = 0;
            return pay;
        }

        // 握手 + 请求文件信息 + 申请上传槽位；返回 false 表示对方没有该文件/断开
        public bool PrepareUpload(int timeoutMs)
        {
            DateTime deadline = DateTime.Now.AddMilliseconds(timeoutMs);
            try
            {
                DiagStage = "hello";
                Ed2kWire.Send(ns, 0xE3, 0x01, HelloPayload());
                bool helloOk = false;
                byte prot, op; byte[] pl;
                while (DateTime.Now < deadline && !helloOk)
                {
                    int r = st.ReadPacket(500, out prot, out op, out pl);
                    if (r < 0) { DiagStage += ":eof"; return false; }
                    if (r == 0) continue;
                    if (prot == 0xE3 && op == 0x4C) helloOk = true;
                    else if (prot == 0xE3 && op == 0x48) { DiagStage += ":nofil"; return false; }
                }
                if (!helloOk) { DiagStage += ":timeout"; return false; }

                // OP_REQUESTFILENAME：等文件名回复（非 eMule 客户端可能不回，不阻塞：最多 2.5 秒）
                DiagStage = "reqfile";
                Ed2kWire.Send(ns, 0xE3, 0x58, link.Hash);
                DateTime d1 = DateTime.Now.AddMilliseconds(Math.Min(2500, Remaining(deadline)));
                while (DateTime.Now < d1)
                {
                    int r = st.ReadPacket(400, out prot, out op, out pl);
                    if (r < 0) { DiagStage += ":eof"; return false; }
                    if (r == 0) continue;
                    if (prot == 0xE3 && op == 0x59) break;
                    if (prot == 0xE3 && op == 0x48) { DiagStage += ":nofil"; return false; }
                }

                // OP_SETREQFILEID：取 FILESTATUS
                DiagStage = "setreq";
                Ed2kWire.Send(ns, 0xE3, 0x4F, link.Hash);
                DateTime d2 = DateTime.Now.AddMilliseconds(Math.Min(2500, Remaining(deadline)));
                while (DateTime.Now < d2)
                {
                    int r = st.ReadPacket(400, out prot, out op, out pl);
                    if (r < 0) { DiagStage += ":eof"; return false; }
                    if (r == 0) continue;
                    if (prot == 0xE3 && op == 0x50 && pl.Length >= 18)
                    {
                        CompleteFileParts = pl[16] | (pl[17] << 8);
                        PeerHasIncompleteFile = CompleteFileParts > 0;
                        break;
                    }
                    if (prot == 0xE3 && op == 0x48) { DiagStage += ":nofil"; return false; }
                }

                // OP_STARTUPLOADREQ：申请上传（可能立刻 ACCEPT，也可能进入排队）
                DiagStage = "startupload";
                Ed2kWire.Send(ns, 0xE3, 0x54, link.Hash);
                return true;
            }
            catch { return false; }
        }

        static int Remaining(DateTime d)
        {
            int ms = (int)(d - DateTime.Now).TotalMilliseconds;
            return ms < 0 ? 0 : ms;
        }

        // 已发 STARTUPLOADREQ，等待 ACCEPTUPLOADREQ：1=已接受；0=超时（仍排队）；-1=失败
        public int WaitForUpload(int timeoutMs, Ed2kClient.StopCheck stop)
        {
            DateTime until = DateTime.Now.AddMilliseconds(timeoutMs);
            byte prot, op; byte[] pl;
            while (DateTime.Now < until)
            {
                if (disposed) return -1;
                if (stop != null && stop()) return -1;
                int r = st.ReadPacket(500, out prot, out op, out pl);
                if (r < 0) return -1;
                if (r == 0) continue;
                if (prot == 0xE3 && op == 0x55) return 1;                  // OP_ACCEPTUPLOADREQ
                if (prot == 0xE3 && op == 0x48) return -1;                 // OP_FILEREQANSNOFIL
                if (prot == 0xE3 && op == 0x4D) return -1;                 // OP_CANCELTRANSFER
                if (prot == 0xC5 && op == 0x60 && pl.Length >= 2) QueueRank = pl[0] | (pl[1] << 8);
                else if (prot == 0xE3 && op == 0x5C && pl.Length >= 2) QueueRank = pl[0] | (pl[1] << 8);
            }
            return 0;
        }

        // 下载一个完整分片到 buf；失败/中断返回 false（调用方释放分片）
        public bool DownloadPart(int partIndex, byte[] buf, int len, Ed2kClient.StopCheck stop, out int gotBytes)
        {
            gotBytes = 0;
            const int EMBLOCK = 184320;
            int nblocks = (len + EMBLOCK - 1) / EMBLOCK;
            long partStart = (long)partIndex * Ed2kLink.PartSize;
            long[] bStart = new long[nblocks];
            long[] bEnd = new long[nblocks];
            for (int i = 0; i < nblocks; i++)
            {
                bStart[i] = partStart + (long)i * EMBLOCK;
                long e = bStart[i] + EMBLOCK;
                long partEnd = partStart + len;
                bEnd[i] = e < partEnd ? e : partEnd;
            }
            bool[] requested = new bool[nblocks];
            int[] recv = new int[nblocks];
            int blocksDone = 0, inflight = 0;
            const int window = 6;
            int nextSend = 0;
            byte prot, op; byte[] pl;
            long lastData = Environment.TickCount;
            try
            {
                while (blocksDone < nblocks)
                {
                    if (disposed) return false;
                    if (stop != null && stop()) return false;
                    // 补发请求：窗口内最多 3 个/包
                    while (inflight < window && nextSend < nblocks)
                    {
                        int c = Math.Min(3, Math.Min(window - inflight, nblocks - nextSend));
                        // 跳过已请求的
                        int[] pick = new int[3];
                        int pc = 0;
                        while (nextSend < nblocks && pc < c)
                        {
                            if (!requested[nextSend]) { requested[nextSend] = true; pick[pc++] = nextSend; }
                            nextSend++;
                        }
                        if (pc == 0) break;
                        bool i64 = false;
                        for (int i = 0; i < pc; i++) if (bStart[pick[i]] > 0xFFFFFFFFL || bEnd[pick[i]] >= 0xFFFFFFFFL) i64 = true;
                        if (!i64)
                        {
                            byte[] request = new byte[16 + 12 + 12];
                            Buffer.BlockCopy(link.Hash, 0, request, 0, 16);
                            for (int i = 0; i < 3; i++)
                            {
                                uint sv = i < pc ? (uint)bStart[pick[i]] : 0U;
                                uint ev = i < pc ? (uint)bEnd[pick[i]] : 0U;
                                int o = 16 + i * 4;
                                request[o] = (byte)sv; request[o + 1] = (byte)(sv >> 8); request[o + 2] = (byte)(sv >> 16); request[o + 3] = (byte)(sv >> 24);
                                int o2 = 28 + i * 4;
                                request[o2] = (byte)ev; request[o2 + 1] = (byte)(ev >> 8); request[o2 + 2] = (byte)(ev >> 16); request[o2 + 3] = (byte)(ev >> 24);
                            }
                            Ed2kWire.Send(ns, 0xE3, 0x47, request);
                        }
                        else
                        {
                            byte[] request = new byte[16 + 24 + 24];
                            Buffer.BlockCopy(link.Hash, 0, request, 0, 16);
                            for (int i = 0; i < 3; i++)
                            {
                                ulong sv = i < pc ? (ulong)bStart[pick[i]] : 0UL;
                                ulong ev = i < pc ? (ulong)bEnd[pick[i]] : 0UL;
                                int o = 16 + i * 8;
                                for (int k = 0; k < 8; k++) request[o + k] = (byte)(sv >> (8 * k));
                                int o2 = 40 + i * 8;
                                for (int k = 0; k < 8; k++) request[o2 + k] = (byte)(ev >> (8 * k));
                            }
                            Ed2kWire.Send(ns, 0xC5, 0xA3, request);
                        }
                        inflight += pc;
                    }

                    int r = st.ReadPacket(700, out prot, out op, out pl);
                    if (r < 0) return false;
                    if (r == 0)
                    {
                        if (Environment.TickCount - lastData > 25000) return false;   // 25 秒没有任何数据：放弃该源
                        continue;
                    }
                    if (prot == 0xE3 && op == 0x48) return false;              // NOFIL
                    if (prot == 0xE3 && op == 0x4D) return false;              // CANCELTRANSFER
                    long pst, pend;
                    int dataOff;
                    if (prot == 0xE3 && op == 0x46 && pl.Length >= 24)
                    {
                        pst = Ed2kWire.U32(pl, 16); pend = Ed2kWire.U32(pl, 20); dataOff = 24;
                    }
                    else if (prot == 0xC5 && op == 0xA2 && pl.Length >= 32)
                    {
                        pst = (long)Ed2kWire.U64(pl, 16); pend = (long)Ed2kWire.U64(pl, 24); dataOff = 32;
                    }
                    else continue;
                    bool hashOk = true;
                    for (int i = 0; i < 16; i++) if (pl[i] != link.Hash[i]) { hashOk = false; break; }
                    if (!hashOk) continue;
                    int dataLen = pl.Length - dataOff;
                    if (dataLen <= 0) continue;
                    long off = pst - partStart;
                    if (off < 0 || off + dataLen > len) continue;             // 不属于本分片的数据：丢弃
                    int bi = (int)(off / EMBLOCK);
                    if (bi < 0 || bi >= nblocks) continue;
                    Buffer.BlockCopy(pl, dataOff, buf, (int)off, dataLen);
                    RecvBytes += dataLen;
                    gotBytes += dataLen;
                    lastData = Environment.TickCount;
                    if (recv[bi] < bEnd[bi] - bStart[bi])
                    {
                        recv[bi] += dataLen;
                        if (recv[bi] >= bEnd[bi] - bStart[bi])
                        {
                            recv[bi] = (int)(bEnd[bi] - bStart[bi]);
                            blocksDone++;
                            inflight--;
                            if (inflight < 0) inflight = 0;
                        }
                    }
                }
                return blocksDone >= nblocks;
            }
            catch { return false; }
        }

        void Close()
        {
            try { if (ns != null) ns.Close(); } catch { }
            try { if (tcp != null) tcp.Close(); } catch { }
        }

        public void Dispose()
        {
            disposed = true;
            Close();
        }
    }

    // ---------------- eD2K 下载协调器 ----------------
    // 流程：源 = 链接自带 sources + eD2K 服务器查源；对每个源建立 eMule 客户端会话，拿到上传槽位后按分片（9.72MB）下载；
    // 分片完成即写盘并持久化「分片号:MD4」，全部完成后按 eD2K 规则校验根哈希，通过后改名为最终文件。
    class Ed2kClient
    {
        public Ed2kLink Link;
        public string SavePath = "";
        public string TempPath = "";
        public string DonePartsSerialized = "";   // "分片号:MD4HEX,..."（兼容旧格式纯分片号）
        public long Done = 0;
        public long Size = 0;
        public double Speed = 0;
        public string Status = "";
        public volatile bool Paused = false;
        public volatile bool Finished = false;
        public int MaxSessions = 6;
        public string Diag = "";
        public int DiagSources = 0, DiagSessions = 0, DiagAccepted = 0;

        public delegate void ProgressHandler(long done, long size, double speed, string status);
        public ProgressHandler OnProgress;
        public delegate bool StopCheck();
        public StopCheck ShouldStop;

        FileStream tmpFs;
        readonly object fsLock = new object();
        readonly object gate = new object();
        readonly List<Ed2kPeerSession> sessions = new List<Ed2kPeerSession>();
        List<string[]> knownSources = new List<string[]>();
        readonly HashSet<string> seenSources = new HashSet<string>();
        readonly Dictionary<string, long> deadUntil = new Dictionary<string, long>();
        readonly HashSet<string> activeSrc = new HashSet<string>();

        bool[] partDone;
        bool[] partBusy;
        byte[][] partHash;
        int parts = 0;
        int workers = 0;
        long recvBytesTotal = 0;
        long lastDoneTicks = 0;

        public Ed2kClient(Ed2kLink link, string fullPath)
        {
            this.Link = link;
            this.SavePath = fullPath;
            this.TempPath = fullPath + ".ggwdl";
            this.Size = link != null ? link.Size : 0;
        }

        bool Stopped { get { return Paused || (ShouldStop != null && ShouldStop()); } }

        // 暂停/删除任务时由外部调用：关闭所有在途 socket，阻塞读立刻返回
        public void CloseConnections()
        {
            List<Ed2kPeerSession> list;
            lock (gate) list = new List<Ed2kPeerSession>(sessions);
            foreach (Ed2kPeerSession s in list) { try { s.Dispose(); } catch { } }
        }

        void Report()
        {
            if (OnProgress != null) { try { OnProgress(Done, Size, Speed, Status); } catch { } }
        }

        static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        void LoadProgress()
        {
            parts = (int)((Size + Ed2kLink.PartSize - 1) / Ed2kLink.PartSize);
            partDone = new bool[parts];
            partBusy = new bool[parts];
            partHash = new byte[parts][];
            if (!string.IsNullOrEmpty(DonePartsSerialized))
            {
                foreach (string raw in DonePartsSerialized.Split(','))
                {
                    string item = raw.Trim();
                    if (item.Length == 0) continue;
                    int c = item.IndexOf(':');
                    int idx; string hx = null;
                    if (c > 0) { if (!int.TryParse(item.Substring(0, c), out idx)) continue; hx = item.Substring(c + 1); }
                    else { if (!int.TryParse(item, out idx)) continue; }
                    if (idx < 0 || idx >= parts) continue;
                    partDone[idx] = true;
                    if (hx != null) partHash[idx] = Ed2kLink.FromHex(hx);
                }
            }
        }

        // 打开/准备临时文件；返回 false 表示磁盘不可写
        bool OpenTemp()
        {
            try
            {
                string dir = Path.GetDirectoryName(TempPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                bool existed = File.Exists(TempPath);
                tmpFs = new FileStream(TempPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
                if (!existed || tmpFs.Length != Size)
                {
                    if (tmpFs.Length != Size)
                    {
                        // 长度不符（首次/被截断/被改）：当作全新下载，预分配长度
                        tmpFs.SetLength(Size);
                        for (int i = 0; i < parts; i++) { partDone[i] = false; partHash[i] = null; }
                    }
                }
                return true;
            }
            catch { return false; }
        }

        void ComputeMissingHashes()
        {
            // 旧格式（只有分片号没有 MD4）或中断导致缺少哈希：从临时文件补算
            for (int i = 0; i < parts; i++)
            {
                if (!partDone[i] || partHash[i] != null) continue;
                try
                {
                    int partLen = (int)Math.Min(Ed2kLink.PartSize, Size - (long)i * Ed2kLink.PartSize);
                    byte[] buf = new byte[partLen];
                    lock (fsLock)
                    {
                        tmpFs.Seek((long)i * Ed2kLink.PartSize, SeekOrigin.Begin);
                        int got = 0;
                        while (got < partLen) { int n = tmpFs.Read(buf, got, partLen - got); if (n <= 0) break; got += n; }
                    }
                    if (buf.Length == partLen) partHash[i] = Md4.Hash(buf);
                    else partDone[i] = false;
                }
                catch { partDone[i] = false; }
            }
        }

        string SerializeDone()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < parts; i++)
            {
                if (!partDone[i]) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(i).Append(':').Append(partHash[i] != null ? Ed2kLink.Hex(partHash[i]) : "");
            }
            return sb.ToString();
        }

        bool AllDone()
        {
            for (int i = 0; i < parts; i++) if (!partDone[i]) return false;
            return true;
        }

        int ClaimPart()
        {
            lock (gate)
            {
                for (int i = 0; i < parts; i++)
                {
                    if (!partDone[i] && !partBusy[i]) { partBusy[i] = true; return i; }
                }
                return -1;
            }
        }

        void ReleasePart(int p)
        {
            lock (gate) { if (p >= 0 && p < parts) partBusy[p] = false; }
        }

        bool CompletePart(int p, byte[] hash)
        {
            try
            {
                lock (fsLock) { tmpFs.Flush(); }
            }
            catch { }
            lock (gate)
            {
                partHash[p] = hash;
                partBusy[p] = false;
                if (!partDone[p])
                {
                    partDone[p] = true;
                    Done += Math.Min(Ed2kLink.PartSize, Size - (long)p * Ed2kLink.PartSize);
                }
                DonePartsSerialized = SerializeDone();
            }
            return true;
        }

        // 临时文件是否写入了至少 1 个完整分片：用于判断是否属于断点续传（没写满一个分片前不改名，丢了也不算损失）
        public bool HasAnyPart { get { return Done > 0; } }

        public bool Run()
        {
            try
            {
                if (Link == null) { Status = "ed2k 链接无效"; Report(); return false; }
                Size = Link.Size;
                LoadProgress();
                if (!OpenTemp()) { Status = "无法创建临时文件（检查下载目录权限/磁盘空间）"; Report(); return false; }
                ComputeMissingHashes();
                Done = 0;
                for (int i = 0; i < parts; i++)
                    if (partDone[i]) Done += Math.Min(Ed2kLink.PartSize, Size - (long)i * Ed2kLink.PartSize);
                DonePartsSerialized = SerializeDone();
                // 旧分片标记里可能混杂已恢复的：重新报告一次
                if (AllDone())
                {
                    bool okv = VerifyAndFinalize();
                    Report();
                    return okv;
                }

                // 链接自带 sources 先入池（有自带源时先直连，60 秒后再去服务器补充源）
                foreach (string[] s in Link.Sources) AddSource(s[0], s[1]);

                List<Ed2kServer> servers = null;
                long nextServerQuery = knownSources.Count > 0 ? Environment.TickCount + 60000 : 0;
                long lastTick = Environment.TickCount;
                long lastRecv = 0, lastDone = Done;
                long noWorkerSince = 0;
                DateTime endAt = DateTime.Now.AddHours(48);

                while (!Stopped && DateTime.Now < endAt)
                {
                    if (AllDone()) break;
                    long now = Environment.TickCount;

                    // 到点查一轮服务器（找源/更新源）
                    if (now >= nextServerQuery && servers == null) servers = Ed2kServers.Load();
                    if (now >= nextServerQuery)
                    {
                        if (workers == 0) { Status = "正在搜索 ed2k 源"; Report(); }
                        List<string[]> fresh = Ed2kDiscovery.QuerySources(Link.Hash, Size, servers, 7000);
                        int added = 0;
                        foreach (string[] s in fresh) if (AddSource(s[0], s[1])) added++;
                        if (fresh.Count > 0) ClearDead();
                        nextServerQuery = now + (fresh.Count > 0 ? 60000 : 45000);
                        now = Environment.TickCount;
                    }

                    // 补足源会话（不超过 MaxSessions）
                    int w;
                    lock (gate) w = workers;
                    if (w < MaxSessions)
                    {
                        List<string[]> cand = CandidateSources(MaxSessions - w);
                        foreach (string[] src in cand)
                        {
                            string key = src[0] + ":" + src[1];
                            lock (gate)
                            {
                                if (activeSrc.Contains(key) || workers >= MaxSessions) continue;
                                activeSrc.Add(key);
                                workers++;
                            }
                            string sip = src[0]; int sport;
                            if (!int.TryParse(src[1], out sport)) { ReleaseSource(key); continue; }
                            Thread th = new Thread(delegate() { RunSession(sip, sport, key); });
                            th.IsBackground = true;
                            th.Name = "GeGeWu-ED2K-" + key;
                            th.Start();
                        }
                    }

                    // 状态与心跳
                    lock (gate) w = workers;
                    if (w == 0)
                    {
                        if (noWorkerSince == 0) noWorkerSince = now;
                    }
                    else noWorkerSince = 0;

                    long span = now - lastTick;
                    if (span >= 1000)
                    {
                        long recvNow;
                        lock (gate) { recvNow = recvBytesTotal; foreach (Ed2kPeerSession ss in sessions) recvNow += ss.RecvBytes; }
                        Speed = Math.Max(0, (recvNow - lastRecv) * 1000.0 / span);
                        lastRecv = recvNow;
                        lastTick = now; lastDone = Done;
                        lock (gate) { DiagSources = knownSources.Count; DiagSessions = workers; }
                        if (workers == 0)
                        {
                            if (knownSources.Count == 0) Status = "未找到可用源，持续重试";
                            else if (noWorkerSince != 0 && now - noWorkerSince > 8000) { Status = "未找到可用源，持续重试"; noWorkerSince = now; ClearDead(); }
                            Report();
                        }
                        else if (Status != "下载中")
                        {
                            int busy = 0;
                            for (int i = 0; i < parts; i++) if (partDone[i]) busy++;
                            Status = "下载中（" + workers + " 个源，已完成 " + busy + "/" + parts + " 分片)";
                            Report();
                        }
                    }
                    Thread.Sleep(350);
                }

                Speed = 0;
                if (Stopped)
                {
                    DonePartsSerialized = SerializeDone();
                    Status = "已暂停";
                    Report();
                    return false;
                }
                if (AllDone()) return VerifyAndFinalize();
                return false;
            }
            catch (Exception ex)
            {
                Status = "错误: " + ex.Message;
                Report();
                return false;
            }
            finally
            {
                Speed = 0;
                CloseConnections();
                try { lock (fsLock) { if (tmpFs != null) { tmpFs.Flush(); tmpFs.Close(); tmpFs = null; } } } catch { }
                Finished = true;
                DonePartsSerialized = SerializeDoneSafe();
            }
        }

        string SerializeDoneSafe()
        {
            try { if (partDone != null && parts > 0) return SerializeDone(); } catch { }
            return DonePartsSerialized;
        }

        bool AddSource(string ip, string port)
        {
            string key = ip + ":" + port;
            lock (gate)
            {
                if (seenSources.Contains(key)) return false;
                seenSources.Add(key);
                knownSources.Add(new string[] { ip, port });
                return true;
            }
        }

        void ClearDead()
        {
            lock (gate) deadUntil.Clear();
        }

        List<string[]> CandidateSources(int max)
        {
            List<string[]> res = new List<string[]>();
            lock (gate)
            {
                long now = Environment.TickCount;
                for (int i = 0; i < knownSources.Count && res.Count < max; i++)
                {
                    string[] s = knownSources[i];
                    string key = s[0] + ":" + s[1];
                    if (activeSrc.Contains(key)) continue;
                    long t;
                    if (deadUntil.TryGetValue(key, out t) && now < t) continue;
                    res.Add(s);
                }
            }
            return res;
        }

        void MarkDead(string key, int seconds)
        {
            lock (gate) deadUntil[key] = Environment.TickCount + seconds * 1000L;
        }

        void ReleaseSource(string key)
        {
            lock (gate)
            {
                activeSrc.Remove(key);
                if (workers > 0) workers--;
            }
        }

        void RunSession(string ip, int port, string key)
        {
            Ed2kPeerSession s = null;
            bool released = false;
            try
            {
                if (Stopped) return;
                s = new Ed2kPeerSession(Link, ip, port);
                if (!s.Connect(5000)) { MarkDead(key, 180); Diag += "!" + ip + ":" + port + "(conn);"; return; }
                lock (gate) { if (sessions.Count < 64) sessions.Add(s); }
                if (!s.PrepareUpload(12000)) { MarkDead(key, 300); if (Diag.Length < 600) Diag += "!" + ip + ":" + port + "(prep " + s.DiagStage + ");"; return; }
                StopCheck stopNow = delegate { return Stopped; };
                int w = s.WaitForUpload(45000, stopNow);
                if (w != 1)
                {
                    MarkDead(key, w == 0 ? 90 : 300);
                    if (Diag.Length < 600) Diag += "!" + ip + ":" + port + (w == 0 ? "(queue " + s.QueueRank + ");" : "(wait);");
                    return;
                }
                Interlocked.Increment(ref DiagAccepted);
                // 拿到上传槽位：循环领分片下载
                while (!Stopped)
                {
                    int p = ClaimPart();
                    if (p < 0) break;
                    int partLen = (int)Math.Min(Ed2kLink.PartSize, Size - (long)p * Ed2kLink.PartSize);
                    byte[] buf = new byte[partLen];
                    int got;
                    bool ok = s.DownloadPart(p, buf, partLen, stopNow, out got);
                    if (!ok)
                    {
                        ReleasePart(p);
                        MarkDead(key, 120);
                        if (Diag.Length < 600) Diag += "!" + ip + ":" + port + "(part" + p + " got=" + got + "/" + partLen + ");";
                        return;
                    }
                    byte[] hash = Md4.Hash(buf);
                    lock (fsLock)
                    {
                        tmpFs.Seek((long)p * Ed2kLink.PartSize, SeekOrigin.Begin);
                        tmpFs.Write(buf, 0, partLen);
                        tmpFs.Flush();
                    }
                    CompletePart(p, hash);
                    Report();   // 每个分片完成立刻回调：Done/Parts 已持久化字段写回任务
                }
            }
            catch { MarkDead(key, 60); }
            finally
            {
                if (s != null) { lock (gate) { sessions.Remove(s); recvBytesTotal += s.RecvBytes; } try { s.Dispose(); } catch { } }
                if (!released)
                {
                    lock (gate)
                    {
                        activeSrc.Remove(key);
                        if (workers > 0) workers--;
                    }
                }
            }
        }

        bool VerifyAndFinalize()
        {
            try
            {
                // 根哈希校验
                List<byte[]> hs = new List<byte[]>();
                for (int i = 0; i < parts; i++)
                {
                    if (partHash[i] == null) { Status = "缺少分片校验数据"; Report(); return false; }
                    hs.Add(partHash[i]);
                }
                byte[] root = Ed2kLink.ComputeRootHash(hs, Size);
                bool match = true;
                for (int i = 0; i < 16; i++) if (root[i] != Link.Hash[i]) { match = false; break; }
                if (!match)
                {
                    Status = "MD4 校验失败（数据可能损坏，请删除任务后重试）";
                    Report();
                    return false;
                }
                // 关闭临时文件并改名
                lock (fsLock)
                {
                    if (tmpFs != null) { tmpFs.Flush(); tmpFs.Close(); tmpFs = null; }
                }
                try { if (File.Exists(SavePath)) File.Delete(SavePath); } catch { }
                File.Move(TempPath, SavePath);
                Done = Size;
                Status = "已完成";
                Report();
                return true;
            }
            catch (Exception ex)
            {
                Status = "完成文件失败: " + ex.Message;
                Report();
                return false;
            }
        }
    }
}