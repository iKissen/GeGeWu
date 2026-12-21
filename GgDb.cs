// 格格坞 · 轻量级嵌入式文件数据库（GgDb）
// 用途：保存用户数据 / 业务数据（聊天记录、联系人、群、离线消息、下载任务、便签、搜索历史、书签等）。
// 系统配置（settings.ini、grids.ini、dm.ini 的设置段、ui.txt、hidden_folders.txt 等）保持可读的 ini/txt，不进数据库。
//
// 设计：单文件 data\gege.db，多张表；追加日志 + 定期合并压缩。纯托管实现，不依赖任何第三方库，
// 兼容 .NET 3.5。记录格式：op(1) + tLen(2) + kLen(2) + vLen(4) + crc(4) + table + key + value（UTF-8）。
// 每条记录带 CRC，异常退出造成的半截记录在下次加载时会被忽略，不会破坏已有数据。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DesktopGrids
{
    static class GgDb
    {
        const string MagicText = "GGDB1\r\n";
        const byte OpPut = 1;
        const byte OpDel = 2;
        const byte OpClear = 3;
        const int HeaderSize = 13;          // op(1) + tLen(2) + kLen(2) + vLen(4) + crc(4)
        const int CompactMinRecords = 1500; // 少于这么多条记录不整理，避免小数据频繁重写

        class Table
        {
            public Dictionary<string, string> Map = new Dictionary<string, string>(StringComparer.Ordinal);
            public List<string> Order = new List<string>();
        }

        static readonly object sync = new object();
        static Dictionary<string, Table> tables = new Dictionary<string, Table>(StringComparer.Ordinal);
        static string openPath = null;
        static FileStream appendStream = null;
        static int recordCount = 0;
        static int liveCount = 0;
        static uint[] crcTable;

        // 当前使用的数据库文件：<DataRoot>\gege.db
        public static string DbPath
        {
            get
            {
                string root = AppData.DataRoot;
                if (string.IsNullOrEmpty(root))
                {
                    try { AppData.Init(); } catch { }
                    root = AppData.DataRoot;
                }
                if (string.IsNullOrEmpty(root))
                    root = Path.Combine(Path.GetTempPath(), "GeGeWu");
                return Path.Combine(root, "gege.db");
            }
        }

        // 所有读写入口都会先调用 Ensure：DataRoot 变化时自动关闭旧库、打开新库
        public static void Ensure()
        {
            lock (sync)
            {
                string want = DbPath;
                if (openPath == want) return;
                CloseStream();
                openPath = want;
                tables = new Dictionary<string, Table>(StringComparer.Ordinal);
                recordCount = 0;
                liveCount = 0;
                LoadFile();
            }
        }

        static void CloseStream()
        {
            try { if (appendStream != null) appendStream.Close(); } catch { }
            appendStream = null;
        }

        // 用户数据整包导入后，磁盘上的 gege.db 已被替换，需强制重新加载
        public static void Reload()
        {
            lock (sync)
            {
                CloseStream();
                openPath = null;
                Ensure();
            }
        }

        // ---------- 底层：读写单条记录 ----------
        static uint Crc2(byte[] data, int off1, int len1, int off2, int len2)
        {
            if (crcTable == null)
            {
                uint[] t = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint c = i;
                    for (int k = 0; k < 8; k++)
                        c = ((c & 1) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                    t[i] = c;
                }
                crcTable = t;
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < len1; i++)
                crc = crcTable[(crc ^ data[off1 + i]) & 0xFF] ^ (crc >> 8);
            for (int i = 0; i < len2; i++)
                crc = crcTable[(crc ^ data[off2 + i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        static void LoadFile()
        {
            try
            {
                if (!File.Exists(openPath)) return;
                byte[] all;
                using (FileStream fs = new FileStream(openPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    all = new byte[fs.Length];
                    int got = 0;
                    while (got < all.Length)
                    {
                        int n = fs.Read(all, got, all.Length - got);
                        if (n <= 0) break;
                        got += n;
                    }
                    if (got < all.Length) Array.Resize(ref all, got);
                }
                byte[] magic = Encoding.ASCII.GetBytes(MagicText);
                if (all.Length < magic.Length) return;
                for (int i = 0; i < magic.Length; i++) if (all[i] != magic[i]) return;
                int off = magic.Length;
                while (off + HeaderSize <= all.Length)
                {
                    byte op = all[off];
                    int tLen = all[off + 1] | (all[off + 2] << 8);
                    int kLen = all[off + 3] | (all[off + 4] << 8);
                    int vLen = all[off + 5] | (all[off + 6] << 8) | (all[off + 7] << 16) | (all[off + 8] << 24);
                    uint crc = (uint)(all[off + 9] | (all[off + 10] << 8) | (all[off + 11] << 16) | (all[off + 12] << 24));
                    if (op != OpPut && op != OpDel && op != OpClear) break;
                    if (tLen < 0 || kLen < 0 || vLen < 0) break;
                    int payload = tLen + kLen + vLen;
                    // 末尾半截记录（异常退出）直接丢弃
                    if (off + HeaderSize + payload > all.Length) break;
                    if (Crc2(all, off, 9, off + HeaderSize, payload) != crc) break;
                    int p = off + HeaderSize;
                    string table = Encoding.UTF8.GetString(all, p, tLen); p += tLen;
                    string key = Encoding.UTF8.GetString(all, p, kLen); p += kLen;
                    string val = Encoding.UTF8.GetString(all, p, vLen);
                    ApplyMemory(op, table, key, val);
                    recordCount++;
                    off += HeaderSize + payload;
                }
            }
            catch { }
        }

        static void ApplyMemory(byte op, string table, string key, string value)
        {
            if (string.IsNullOrEmpty(table)) return;
            Table t;
            if (op == OpClear)
            {
                if (tables.TryGetValue(table, out t)) { liveCount -= t.Map.Count; t.Map.Clear(); t.Order.Clear(); }
                return;
            }
            if (op == OpPut)
            {
                if (!tables.TryGetValue(table, out t)) { t = new Table(); tables[table] = t; }
                string old;
                if (!t.Map.TryGetValue(key, out old)) { t.Order.Add(key); liveCount++; }
                t.Map[key] = value;
            }
            else if (op == OpDel)
            {
                if (tables.TryGetValue(table, out t))
                {
                    if (t.Map.Remove(key)) { t.Order.Remove(key); liveCount--; }
                }
            }
        }

        static void WriteRecord(byte op, string table, string key, string value)
        {
            byte[] tb = Encoding.UTF8.GetBytes(table ?? "");
            byte[] kb = Encoding.UTF8.GetBytes(key ?? "");
            byte[] vb = Encoding.UTF8.GetBytes(value ?? "");
            if (tb.Length > 65535 || kb.Length > 65535) return;   // 表名/键过长视为非法
            int payload = tb.Length + kb.Length + vb.Length;
            byte[] buf = new byte[HeaderSize + payload];
            buf[0] = op;
            buf[1] = (byte)(tb.Length & 0xFF); buf[2] = (byte)((tb.Length >> 8) & 0xFF);
            buf[3] = (byte)(kb.Length & 0xFF); buf[4] = (byte)((kb.Length >> 8) & 0xFF);
            buf[5] = (byte)(vb.Length & 0xFF); buf[6] = (byte)((vb.Length >> 8) & 0xFF);
            buf[7] = (byte)((vb.Length >> 16) & 0xFF); buf[8] = (byte)((vb.Length >> 24) & 0xFF);
            int p = HeaderSize;
            Buffer.BlockCopy(tb, 0, buf, p, tb.Length); p += tb.Length;
            Buffer.BlockCopy(kb, 0, buf, p, kb.Length); p += kb.Length;
            Buffer.BlockCopy(vb, 0, buf, p, vb.Length);
            uint crc = Crc2(buf, 0, 9, HeaderSize, payload);
            buf[9] = (byte)(crc & 0xFF); buf[10] = (byte)((crc >> 8) & 0xFF);
            buf[11] = (byte)((crc >> 16) & 0xFF); buf[12] = (byte)((crc >> 24) & 0xFF);
            if (appendStream == null)
            {
                string dir = Path.GetDirectoryName(openPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                bool fresh = !File.Exists(openPath) || new FileInfo(openPath).Length == 0;
                appendStream = new FileStream(openPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                if (fresh)
                {
                    byte[] magic = Encoding.ASCII.GetBytes(MagicText);
                    appendStream.Write(magic, 0, magic.Length);
                }
            }
            appendStream.Write(buf, 0, buf.Length);
            appendStream.Flush();
        }

        static Table GetTable(string table)
        {
            Table t;
            if (!tables.TryGetValue(table, out t)) { t = new Table(); tables[table] = t; }
            return t;
        }

        // ---------- 对外读写 API ----------
        public static string Get(string table, string key)
        {
            lock (sync)
            {
                Ensure();
                Table t;
                string v;
                if (tables.TryGetValue(table, out t) && t.Map.TryGetValue(key, out v)) return v;
                return null;
            }
        }

        public static bool Has(string table, string key)
        {
            return Get(table, key) != null;
        }

        // 返回某张表的全部键（按插入顺序）
        public static List<string> Keys(string table)
        {
            lock (sync)
            {
                Ensure();
                Table t;
                if (tables.TryGetValue(table, out t)) return new List<string>(t.Order);
                return new List<string>();
            }
        }

        public static List<string> KeysPrefix(string table, string prefix)
        {
            lock (sync)
            {
                Ensure();
                List<string> r = new List<string>();
                Table t;
                if (!tables.TryGetValue(table, out t)) return r;
                if (string.IsNullOrEmpty(prefix)) return new List<string>(t.Order);
                foreach (string k in t.Order) if (k.StartsWith(prefix, StringComparison.Ordinal)) r.Add(k);
                return r;
            }
        }

        public static void Put(string table, string key, string value)
        {
            if (string.IsNullOrEmpty(table) || key == null) return;
            if (value == null) value = "";
            lock (sync)
            {
                Ensure();
                Table t = GetTable(table);
                string old;
                bool existed = t.Map.TryGetValue(key, out old);
                if (existed && old == value) return;
                WriteRecord(OpPut, table, key, value);
                if (!existed) { t.Order.Add(key); liveCount++; }
                t.Map[key] = value;
                recordCount++;
                MaybeCompact();
            }
        }

        public static void Delete(string table, string key)
        {
            if (string.IsNullOrEmpty(table) || key == null) return;
            lock (sync)
            {
                Ensure();
                Table t;
                if (!tables.TryGetValue(table, out t) || !t.Map.ContainsKey(key)) return;
                WriteRecord(OpDel, table, key, "");
                t.Map.Remove(key);
                t.Order.Remove(key);
                liveCount--;
                recordCount++;
                MaybeCompact();
            }
        }

        public static void DeletePrefix(string table, string prefix)
        {
            lock (sync)
            {
                Ensure();
                Table t;
                if (!tables.TryGetValue(table, out t)) return;
                List<string> kill = new List<string>();
                foreach (string k in t.Order)
                    if (string.IsNullOrEmpty(prefix) || k.StartsWith(prefix, StringComparison.Ordinal)) kill.Add(k);
                foreach (string k in kill)
                {
                    WriteRecord(OpDel, table, k, "");
                    t.Map.Remove(k);
                    t.Order.Remove(k);
                    liveCount--;
                    recordCount++;
                }
                if (kill.Count > 0) MaybeCompact();
            }
        }

        public static void ClearTable(string table)
        {
            if (string.IsNullOrEmpty(table)) return;
            lock (sync)
            {
                Ensure();
                Table t;
                if (!tables.TryGetValue(table, out t) || t.Map.Count == 0) return;
                WriteRecord(OpClear, table, "", "");
                liveCount -= t.Map.Count;
                t.Map.Clear();
                t.Order.Clear();
                recordCount++;
                MaybeCompact();
            }
        }

        public static void ClearAll()
        {
            lock (sync)
            {
                Ensure();
                List<string> names = new List<string>(tables.Keys);
                foreach (string name in names) ClearTable(name);
            }
        }

        // 无序表：按 key 做差异同步（联系人、群、下载任务、便签等）
        public static void SetMap(string table, List<KeyValuePair<string, string>> items)
        {
            lock (sync)
            {
                Ensure();
                Table t;
                if (!tables.TryGetValue(table, out t)) { t = new Table(); tables[table] = t; }
                Dictionary<string, string> want = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> kv in items)
                    if (kv.Key != null) want[kv.Key] = kv.Value ?? "";
                List<string> gone = new List<string>();
                foreach (string k in t.Order) if (!want.ContainsKey(k)) gone.Add(k);
                foreach (string k in gone) Delete(table, k);
                foreach (KeyValuePair<string, string> kv in items)
                {
                    if (kv.Key == null) continue;
                    string cur;
                    if (t.Map.TryGetValue(kv.Key, out cur) && cur == (kv.Value ?? "")) continue;
                    Put(table, kv.Key, kv.Value ?? "");
                }
            }
        }

        // 有序列表：键为 0000 / 0001…，按顺序存值（最近会话、搜索历史、好友分组、离线队列等）
        public static List<string> GetList(string table)
        {
            List<string> r = new List<string>();
            lock (sync)
            {
                Ensure();
                Table t;
                if (!tables.TryGetValue(table, out t)) return r;
                List<string> keys = new List<string>(t.Order);
                keys.Sort(StringComparer.Ordinal);
                foreach (string k in keys)
                {
                    string v;
                    if (t.Map.TryGetValue(k, out v)) r.Add(v);
                }
            }
            return r;
        }

        public static void SetList(string table, List<string> values)
        {
            if (string.IsNullOrEmpty(table)) return;
            lock (sync)
            {
                Ensure();
                if (values == null) values = new List<string>();
                Table t;
                if (!tables.TryGetValue(table, out t)) { t = new Table(); tables[table] = t; }
                Dictionary<string, string> want = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int i = 0; i < values.Count; i++)
                    want[IndexKey(i)] = values[i] ?? "";
                List<string> gone = new List<string>();
                foreach (string k in t.Order) if (!want.ContainsKey(k)) gone.Add(k);
                foreach (string k in gone) Delete(table, k);
                for (int i = 0; i < values.Count; i++)
                {
                    string k = IndexKey(i);
                    string cur;
                    if (t.Map.TryGetValue(k, out cur) && cur == (values[i] ?? "")) continue;
                    Put(table, k, values[i] ?? "");
                }
            }
        }

        public static void ReplacePrefix(string table, string prefix, List<KeyValuePair<string, string>> items)
        {
            lock (sync)
            {
                Ensure();
                Table t;
                if (!tables.TryGetValue(table, out t)) { t = new Table(); tables[table] = t; }
                Dictionary<string, string> want = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> kv in items)
                    if (kv.Key != null && kv.Key.StartsWith(prefix, StringComparison.Ordinal)) want[kv.Key] = kv.Value ?? "";
                List<string> gone = new List<string>();
                foreach (string k in t.Order)
                    if (k.StartsWith(prefix, StringComparison.Ordinal) && !want.ContainsKey(k)) gone.Add(k);
                foreach (string k in gone) Delete(table, k);
                foreach (KeyValuePair<string, string> kv in items)
                {
                    if (kv.Key == null || !kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    string cur;
                    if (t.Map.TryGetValue(kv.Key, out cur) && cur == (kv.Value ?? "")) continue;
                    Put(table, kv.Key, kv.Value ?? "");
                }
            }
        }

        public static string IndexKey(int i) { return i.ToString("D8"); }

        // 旧 txt/ini 数据导入后改名备份，避免下次误判为“空库”又导入旧数据
        public static void ArchiveLegacy(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                string bak = path + ".migrated";
                try { if (File.Exists(bak)) File.Delete(bak); } catch { }
                File.Move(path, bak);
            }
            catch { }
        }

        // ---------- 合并压缩 ----------
        static void MaybeCompact()
        {
            if (recordCount < CompactMinRecords) return;
            if (recordCount < liveCount * 2 + 500) return;
            Compact();
        }

        // 把当前内存里的最新状态重写成新库文件：只保留有效记录
        public static void Compact()
        {
            lock (sync)
            {
                Ensure();
                string tmp = openPath + ".tmp";
                try
                {
                    CloseStream();
                    List<string> tableNames = new List<string>(tables.Keys);
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] magic = Encoding.ASCII.GetBytes(MagicText);
                        fs.Write(magic, 0, magic.Length);
                        int written = 0;
                        foreach (string name in tableNames)
                        {
                            Table t = tables[name];
                            foreach (string k in t.Order)
                            {
                                string v;
                                if (!t.Map.TryGetValue(k, out v)) continue;
                                byte[] tb = Encoding.UTF8.GetBytes(name);
                                byte[] kb = Encoding.UTF8.GetBytes(k);
                                byte[] vb = Encoding.UTF8.GetBytes(v);
                                if (tb.Length > 65535 || kb.Length > 65535) continue;
                                int payload = tb.Length + kb.Length + vb.Length;
                                byte[] buf = new byte[HeaderSize + payload];
                                buf[0] = OpPut;
                                buf[1] = (byte)(tb.Length & 0xFF); buf[2] = (byte)((tb.Length >> 8) & 0xFF);
                                buf[3] = (byte)(kb.Length & 0xFF); buf[4] = (byte)((kb.Length >> 8) & 0xFF);
                                buf[5] = (byte)(vb.Length & 0xFF); buf[6] = (byte)((vb.Length >> 8) & 0xFF);
                                buf[7] = (byte)((vb.Length >> 16) & 0xFF); buf[8] = (byte)((vb.Length >> 24) & 0xFF);
                                int p = HeaderSize;
                                Buffer.BlockCopy(tb, 0, buf, p, tb.Length); p += tb.Length;
                                Buffer.BlockCopy(kb, 0, buf, p, kb.Length); p += kb.Length;
                                Buffer.BlockCopy(vb, 0, buf, p, vb.Length);
                                uint crc = Crc2(buf, 0, 9, HeaderSize, payload);
                                buf[9] = (byte)(crc & 0xFF); buf[10] = (byte)((crc >> 8) & 0xFF);
                                buf[11] = (byte)((crc >> 16) & 0xFF); buf[12] = (byte)((crc >> 24) & 0xFF);
                                fs.Write(buf, 0, buf.Length);
                                written++;
                            }
                        }
                        fs.Flush();
                        recordCount = written;
                        liveCount = written;
                    }
                    try { File.Replace(tmp, openPath, null); }
                    catch
                    {
                        try { if (File.Exists(openPath)) File.Delete(openPath); } catch { }
                        File.Move(tmp, openPath);
                    }
                }
                catch
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
            }
        }
    }
}
