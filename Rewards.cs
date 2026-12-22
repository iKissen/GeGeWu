using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace DesktopGrids
{
    public class RewardTier
    {
        public string Id;
        public string Cat;          // A 表情包 / B 皮肤 / C 铭牌 / D 等级加速
        public string Name;
        public string Desc;
        public int Points;
        public float Mult;          // 仅 D 类
        public int Days;            // 仅 D 类
        public RewardTier(string id, string cat, string name, string desc, int points, float mult, int days)
        { Id = id; Cat = cat; Name = name; Desc = desc; Points = points; Mult = mult; Days = days; }
    }

    public class RewardRecord
    {
        public string Id = "";
        public string Type = "";    // sticker_pack / skin / nameplate / boost
        public string Name = "";
        public string Text = "";
        public string Color = "";
        public int Count = 0;
        public int Slot = -1;
        public string Date = "";
        public string State = "";   // pending / active / owned / worn
        public string StartDate = "";
    }

    public class RewardPackResult
    {
        public bool Ok;
        public string Code = "";    // ok / format / tamper / device / expired / replayed / quota / io / size
        public string Message = "";
    }

    // 梅花积分、奖励中心与加密定制奖励包（.ggwr）
    public static class Rewards
    {
        public const string ActivityStart = "2026-12-24";
        public const string ActivityEnd = "2027-01-03";

        public static readonly int[] LevelMilestoneIdx = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 20, 21 };
        public static readonly int[] LevelMilestonePts = { 20, 30, 40, 60, 80, 120, 160, 260, 400, 600, 1000 };
        public static readonly int[] FriendMilestones = { 3, 8, 15, 30 };
        public static readonly int[] FriendMilestonePts = { 30, 80, 150, 300 };

        public static readonly RewardTier[] Tiers = new RewardTier[] {
            new RewardTier("A1", "A", "轻定制 · 模板主题", "官方模板选 1 套：可改主色、3 个高频场景文案与局部装饰；交付 12 枚动态表情 + 静帧，含 3 次修改。", 180, 0, 0),
            new RewardTier("A2", "A", "主题定制 · 原创风格", "原创主题概念 1 套：命名、角色设定、12 枚动作设计、表情面板封面；含 3 次修改。", 360, 0, 0),
            new RewardTier("A3", "A", "专属形象 · 深度定制", "按个人形象 / 宠物 / 团队元素原创角色，12 枚动态 + 设定稿 + 专属令牌前缀；含 3 次修改。", 600, 0, 0),
            new RewardTier("B1", "B", "轻定制 · 换色主题", "现有模板换色 / 换底纹：聊天背景、双方气泡、基础窗花装饰；1 套可导入的传书皮肤，含 3 次修改。", 120, 0, 0),
            new RewardTier("B2", "B", "主题定制 · 整套皮肤", "完整 1 套：聊天背景、双方气泡、输入框、会话选中态、标题栏装饰、资料卡背景 + 主题命名；含 3 次修改。", 260, 0, 0),
            new RewardTier("B3", "B", "专属定制 · 个人主题", "按个人 / 宠物 / 团队元素定制完整 1 套：背景、气泡、窗饰、表情面板皮肤与气泡动态装饰；含 3 次修改。", 420, 0, 0),
            new RewardTier("C1", "C", "纪念铭牌 · 文字自选", "自选 6 个汉字（或 12 个英文字符）以内；3 款官方底框 / 配色任选 1 个；展示于传书资料卡，含 3 次修改。", 120, 0, 0),
            new RewardTier("C2", "C", "专属铭牌 · 专属视觉", "自选 10 个汉字以内；专属配色 + 边框 + 徽记组合；展示于传书昵称旁 + 资料卡，含 3 次修改。", 240, 0, 0),
            new RewardTier("C3", "C", "典藏铭牌 · 编号动态", "自选 12 个汉字以内 + 专属称号；动态边框 + 典藏编号（如「典藏 No.0001」）；展示于昵称旁、资料卡与关于页，含 3 次修改。", 420, 0, 0),
            new RewardTier("D1", "D", "轻加速", "×1.25，持续 3 天（每 4 个实际使用日额外 +1 天）；兑换后进入待激活。", 60, 1.25f, 3),
            new RewardTier("D2", "D", "标准加速", "×1.5，持续 7 天（每 2 个实际使用日额外 +1 天）；兑换后进入待激活。", 150, 1.5f, 7),
            new RewardTier("D3", "D", "极速加速", "×2.0，持续 3 天（每 1 个实际使用日额外 +1 天）；全体系最高倍率，封顶 2×。", 300, 2.0f, 3)
        };

        static bool loaded = false;
        static int balance = 0;
        static int totalEarned = 0;
        static List<string> claimed = new List<string>();
        static List<string> usedNonces = new List<string>();
        static List<string> redemptions = new List<string>();   // base64(id|tier|date|state)
        static List<RewardRecord> records = new List<RewardRecord>();

        public static int Points { get { EnsureLoaded(); return balance; } }
        public static int TotalEarned { get { EnsureLoaded(); return totalEarned; } }
        public static List<RewardRecord> Records { get { EnsureLoaded(); return new List<RewardRecord>(records); } }
        public static List<string> Redemptions { get { EnsureLoaded(); return new List<string>(redemptions); } }

        static string LedgerFile { get { return Path.Combine(AppData.DataRoot, "rewards.ggdat"); } }
        public static string PacksDir { get { return Path.Combine(Path.Combine(AppData.DataRoot, "rewards"), "packs"); } }

        public static RewardTier FindTier(string id)
        {
            foreach (RewardTier t in Tiers) if (t.Id == id) return t;
            return null;
        }

        public static byte[] Secret()
        {
            string[] parts = { "GeGeWu", "Rewards", "Plum", "0x7E2A", "GGWR1", "2026", "MeiHua" };
            byte[] raw = new byte[32];
            for (int i = 0; i < raw.Length; i++) raw[i] = (byte)(0x3C ^ (i * 11));
            foreach (string p in parts)
            {
                byte[] b = Encoding.UTF8.GetBytes(p);
                for (int j = 0; j < b.Length; j++) raw[(j * 5 + b.Length) % raw.Length] ^= (byte)(b[j] ^ (j * 17));
            }
            using (SHA256 sha = SHA256.Create()) return sha.ComputeHash(raw);
        }

        public static string Hex(byte[] b)
        {
            StringBuilder sb = new StringBuilder(b.Length * 2);
            for (int i = 0; i < b.Length; i++) sb.Append(b[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public static byte[] Hmac(byte[] key, string text)
        {
            using (HMACSHA256 h = new HMACSHA256(key)) return h.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
        }

        public static string HmacHex(byte[] key, string text) { return Hex(Hmac(key, text)); }

        public static bool FixedEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            byte[] x = Encoding.UTF8.GetBytes(a), y = Encoding.UTF8.GetBytes(b);
            if (x.Length != y.Length) return false;
            int d = 0;
            for (int i = 0; i < x.Length; i++) d |= x[i] ^ y[i];
            return d == 0;
        }

        static string Enc(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? "")); }
        static string Dec(string s) { try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); } catch { return ""; } }
        static string Clean(string s) { return (s ?? "").Replace("\u0001", " ").Replace("\r", " ").Replace("\n", " "); }

        static string EncRecord(RewardRecord r)
        {
            return Enc(string.Join("\u0001", new string[] {
                Clean(r.Id), Clean(r.Type), Clean(r.Name), Clean(r.Text), Clean(r.Color),
                r.Count.ToString(), r.Slot.ToString(), Clean(r.Date), Clean(r.State), Clean(r.StartDate) }));
        }

        static RewardRecord DecRecord(string b64)
        {
            string[] a = Dec(b64).Split('\u0001');
            if (a.Length < 9) return null;
            RewardRecord r = new RewardRecord();
            r.Id = a[0]; r.Type = a[1]; r.Name = a[2]; r.Text = a[3]; r.Color = a[4];
            int c, sl;
            int.TryParse(a[5], out c); int.TryParse(a[6], out sl);
            r.Count = c; r.Slot = sl; r.Date = a[7]; r.State = a[8];
            r.StartDate = a.Length > 9 ? a[9] : "";
            return r;
        }

        static string LedgerBody()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("GGWU-RWD1");
            sb.AppendLine("balance=" + balance.ToString());
            sb.AppendLine("earned=" + totalEarned.ToString());
            sb.AppendLine("claimed=" + string.Join(",", claimed.ToArray()));
            sb.AppendLine("nonces=" + string.Join(",", usedNonces.ToArray()));
            List<string> rr = new List<string>();
            foreach (string s in redemptions) rr.Add(Enc(s));
            sb.AppendLine("redemptions=" + string.Join(",", rr.ToArray()));
            List<string> rp = new List<string>();
            foreach (RewardRecord r in records) rp.Add(EncRecord(r));
            sb.AppendLine("records=" + string.Join(",", rp.ToArray()));
            return sb.ToString();
        }

        static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (!File.Exists(LedgerFile)) return;
                string text = File.ReadAllText(LedgerFile, Encoding.UTF8);
                string[] lines = text.Replace("\r\n", "\n").Split('\n');
                if (lines.Length == 0 || lines[0] != "GGWU-RWD1") return;
                string body = "", sig = "";
                int sigIdx = -1;
                for (int i = 1; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith("sig=")) { sig = lines[i].Substring(4).Trim(); sigIdx = i; break; }
                }
                if (sigIdx < 0) return;
                body = string.Join("\n", lines, 0, sigIdx).TrimEnd('\n') + "\n";
                if (!FixedEquals(HmacHex(Secret(), body), sig)) return;
                int b = 0, e = 0;
                for (int i = 1; i < sigIdx; i++)
                {
                    string ln = lines[i];
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = ln.Substring(0, eq), v = ln.Substring(eq + 1).Trim();
                    if (k == "balance") int.TryParse(v, out b);
                    else if (k == "earned") int.TryParse(v, out e);
                    else if (k == "claimed") { claimed.Clear(); if (v.Length > 0) claimed.AddRange(v.Split(',')); }
                    else if (k == "nonces") { usedNonces.Clear(); if (v.Length > 0) usedNonces.AddRange(v.Split(',')); }
                    else if (k == "redemptions")
                    {
                        redemptions.Clear();
                        if (v.Length > 0) foreach (string s in v.Split(',')) { string d = Dec(s); if (d.Length > 0) redemptions.Add(d); }
                    }
                    else if (k == "records")
                    {
                        records.Clear();
                        if (v.Length > 0) foreach (string s in v.Split(',')) { RewardRecord r = DecRecord(s); if (r != null) records.Add(r); }
                    }
                }
                balance = Math.Max(0, b);
                totalEarned = Math.Max(0, e);
            }
            catch { }
        }

        public static void Reload() { loaded = false; EnsureLoaded(); }

        public static void Save()
        {
            try
            {
                EnsureLoaded();
                string dir = AppData.DataRoot;
                if (string.IsNullOrEmpty(dir)) return;
                Directory.CreateDirectory(dir);
                string body = LedgerBody();
                string text = body + "sig=" + HmacHex(Secret(), body);
                string tmp = LedgerFile + ".tmp";
                File.WriteAllText(tmp, text, Encoding.UTF8);
                if (File.Exists(LedgerFile)) File.Delete(LedgerFile);
                File.Move(tmp, LedgerFile);
            }
            catch { }
        }

        public static bool IsClaimed(string key) { EnsureLoaded(); return claimed.Contains(key); }

        static bool Claim(string key, int basePts)
        {
            if (claimed.Contains(key)) return false;
            int pts = basePts;
            if (ActivityActive) pts = (int)Math.Round(basePts * 1.2, MidpointRounding.AwayFromZero);
            balance += pts;
            totalEarned += pts;
            claimed.Add(key);
            return true;
        }

        public static bool ActivityActive
        {
            get
            {
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                return string.CompareOrdinal(today, ActivityStart) >= 0 && string.CompareOrdinal(today, ActivityEnd) <= 0;
            }
        }

        public static string ActivityRangeText { get { return ActivityStart + " ~ " + ActivityEnd; } }

        public static int FriendsCount()
        {
            try
            {
                string me = CsNet.Uid();
                int n = 0;
                HashSet<string> seen = new HashSet<string>();
                lock (CsStore.Peers)
                {
                    foreach (CsPeer p in CsStore.Peers.Values)
                    {
                        if (p == null || p.IsSelf || string.IsNullOrEmpty(p.Uid) || p.Uid == me) continue;
                        if (seen.Add(p.Uid)) n++;
                    }
                }
                return n;
            }
            catch { return 0; }
        }

        static void UsageStats(out int msgs, out bool sentText, out bool sentFile)
        {
            msgs = 0; sentText = false; sentFile = false;
            try
            {
                string me = CsNet.Uid();
                foreach (KeyValuePair<string, List<CsMessage>> kv in CsStore.History)
                {
                    List<CsMessage> l = kv.Value;
                    if (l == null) continue;
                    for (int i = 0; i < l.Count; i++)
                    {
                        CsMessage m = l[i];
                        if (m == null || m.Type != "Chat") continue;
                        bool mine = (m.From == me);
                        bool file = !string.IsNullOrEmpty(m.FileName) || m.FileSize > 0;
                        if (file) { if (mine) sentFile = true; continue; }
                        msgs++;
                        if (mine && !string.IsNullOrEmpty(CsEmoji.StripTokens(m.Text ?? "").Trim())) sentText = true;
                        if (mine && !string.IsNullOrEmpty(m.Text)) sentText = true;
                    }
                }
            }
            catch { }
        }

        public static bool UsedText, UsedFile, UsedGroup;

        // 惰性结算：启动/打开奖励中心/打开关于页时调用，不签到、不挂机、无后台轮询
        public static void Refresh()
        {
            EnsureLoaded();
            bool changed = false;
            int before = balance;
            if (AppData.CsOnboarded) changed |= Claim("onboard", 20);
            int lv = Level.Index();
            for (int i = 0; i < LevelMilestoneIdx.Length; i++)
                if (lv >= LevelMilestoneIdx[i]) changed |= Claim("lv" + LevelMilestoneIdx[i], LevelMilestonePts[i]);
            int fr = FriendsCount();
            for (int i = 0; i < FriendMilestones.Length; i++)
                if (fr >= FriendMilestones[i]) changed |= Claim("fr" + FriendMilestones[i], FriendMilestonePts[i]);
            int msgCount; bool txt, file;
            UsageStats(out msgCount, out txt, out file);
            bool grp = false;
            try { lock (CsStore.Groups) grp = CsStore.Groups.Count > 0; } catch { }
            UsedText = txt; UsedFile = file; UsedGroup = grp;
            if (txt) changed |= Claim("use_text", 10);
            if (file) changed |= Claim("use_file", 20);
            if (grp) changed |= Claim("use_group", 20);
            if (msgCount >= 100) changed |= Claim("msgs100", 40);
            if (changed || balance != before) Save();
        }

        public static int BonusDays()
        {
            try { return BonusStore.TotalBonusDays(); } catch { return 0; }
        }

        public static int EffectiveDays()
        {
            return Math.Max(0, AppData.LevelDays) + BonusDays();
        }

        public static string BoostSummary()
        {
            int b = BonusDays();
            bool en = AppData.Lang == "en";
            string s = (en ? "Actual usage " : "实际使用 ") + AppData.LevelDays + (en ? " days" : " 天");
            if (b > 0) s += (en ? " + boost " : " + 加速 ") + b + (en ? " days" : " 天");
            return s;
        }

        public static bool IsCustomQuotaUsed(string cat)
        {
            EnsureLoaded();
            string yr = DateTime.Now.Year.ToString();
            foreach (string r in redemptions)
            {
                string[] a = r.Split('|');
                if (a.Length < 3) continue;
                string tierId = a[1];
                if (tierId.Length > 0 && tierId.Substring(0, 1) == cat && a[2].StartsWith(yr)) return true;
            }
            return false;
        }

        public static bool Redeem(string tierId, out string message)
        {
            EnsureLoaded();
            Refresh();
            message = "";
            RewardTier t = FindTier(tierId);
            if (t == null) { message = "未找到该奖励档位"; return false; }
            bool en = AppData.Lang == "en";
            if ((t.Cat == "A" || t.Cat == "B" || t.Cat == "C") && IsCustomQuotaUsed(t.Cat))
            {
                message = en ? "This category has already been redeemed this year." : "该类别本自然年已兑换过 1 批次，明年再来或选择其他类别。";
                return false;
            }
            if (balance < t.Points)
            {
                message = (en ? "Not enough points. Need " : "积分不足，还差 ") + (t.Points - balance) + (en ? " more." : " 分。");
                return false;
            }
            balance -= t.Points;
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            redemptions.Add(tierId + "|" + tierId + "|" + today + "|pending");
            if (t.Cat == "D")
            {
                RewardRecord r = new RewardRecord();
                r.Id = "boost_" + Guid.NewGuid().ToString("N").Substring(0, 10);
                r.Type = "boost"; r.Name = t.Name; r.Text = tierId; r.Date = today; r.State = "pending";
                records.Add(r);
            }
            Save();
            message = en ? "Redeemed " + t.Id + " " + t.Name + ". Remaining points: " + balance : "已兑换 " + t.Id + "「" + t.Name + "」，扣除 " + t.Points + " 分，剩余 " + balance + " 分。";
            return true;
        }

        public static bool ActivateBoost(string recordId, out string message)
        {
            EnsureLoaded();
            message = "";
            RewardRecord rec = null;
            foreach (RewardRecord r in records) if (r.Id == recordId && r.Type == "boost") { rec = r; break; }
            if (rec == null) { message = "未找到加速包"; return false; }
            if (rec.State == "active") { message = "该加速包已激活"; return false; }
            DateTime start = DateTime.Now.Date;
            try { start = BonusStore.NextStartDate(rec.Text); } catch { }
            rec.State = "active";
            rec.StartDate = start.ToString("yyyy-MM-dd");
            BonusStore.Add(rec.Id, rec.Text, start);
            Save();
            message = "加速包已激活，生效起始日：" + rec.StartDate;
            return true;
        }

        public static void SetBoostStateForProbe(string recordId, string state, string start) { }

        public static bool WearNameplate(string recordId)
        {
            EnsureLoaded();
            RewardRecord target = null;
            foreach (RewardRecord r in records) if (r.Id == recordId && r.Type == "nameplate") { target = r; break; }
            if (target == null) return false;
            foreach (RewardRecord r in records)
                if (r.Type == "nameplate") r.State = (r == target) ? (r.State == "worn" ? "owned" : "worn") : "owned";
            Save();
            return true;
        }

        public static RewardRecord WornNameplate()
        {
            EnsureLoaded();
            foreach (RewardRecord r in records) if (r.Type == "nameplate" && r.State == "worn") return r;
            return null;
        }

        public static void AddRecord(RewardRecord r) { EnsureLoaded(); records.Add(r); }
        public static bool IsNonceUsed(string key) { EnsureLoaded(); return usedNonces.Contains(key); }
        public static void MarkNonce(string key) { EnsureLoaded(); if (!usedNonces.Contains(key)) usedNonces.Add(key); }
        public static int NextPackSlot()
        {
            EnsureLoaded();
            int slot = 0;
            while (true)
            {
                bool used = false;
                foreach (RewardRecord r in records) if (r.Type == "sticker_pack" && r.Slot == slot) { used = true; break; }
                if (!used && slot < EmojiArt.MaxCustomPacks) return slot;
                slot++;
                if (slot >= EmojiArt.MaxCustomPacks) return -1;
            }
        }
        public static RewardRecord PackBySlot(int slot)
        {
            EnsureLoaded();
            foreach (RewardRecord r in records) if (r.Type == "sticker_pack" && r.Slot == slot) return r;
            return null;
        }
        public static string PackImagePath(RewardRecord r, int idx)
        {
            string safe = RewardPack.SafeId(r.Id);
            return Path.Combine(Path.Combine(PacksDir, safe), idx.ToString() + ".png");
        }
        public static string SkinColor(string key)
        {
            EnsureLoaded();
            if (key == null || !key.StartsWith("ggwr_")) return null;
            string id = key.Substring(5);
            foreach (RewardRecord r in records) if (r.Type == "skin" && r.Id == id) return r.Color;
            return null;
        }
        public static string SkinName(string key)
        {
            EnsureLoaded();
            if (key == null || !key.StartsWith("ggwr_")) return "";
            string id = key.Substring(5);
            foreach (RewardRecord r in records) if (r.Type == "skin" && r.Id == id) return r.Name;
            return "";
        }
        public static List<RewardRecord> ImportedSkins()
        {
            EnsureLoaded();
            List<RewardRecord> l = new List<RewardRecord>();
            foreach (RewardRecord r in records) if (r.Type == "skin") l.Add(r);
            return l;
        }
        public static List<RewardRecord> ImportedPacks()
        {
            EnsureLoaded();
            List<RewardRecord> l = new List<RewardRecord>();
            foreach (RewardRecord r in records) if (r.Type == "sticker_pack") l.Add(r);
            return l;
        }

        // 仅供探针/截图在进程内演示积分与记录，不改用户真实账本
        public static bool ProbeMode = false;
        public static void ProbeSet(int pts)
        {
            ProbeMode = true; loaded = true; balance = pts; totalEarned = Math.Max(totalEarned, pts);
        }
    }

    // 等级加速独立账本 data\bonus.ggdat：记录激活的加速包，不改写 level.ggdat 原始天数
    public static class BonusStore
    {
        public class Entry { public string Id = ""; public string Tier = ""; public string Start = ""; }
        static List<Entry> entries = new List<Entry>();
        static bool loaded = false;
        static string FilePath { get { return Path.Combine(AppData.DataRoot, "bonus.ggdat"); } }

        static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            entries.Clear();
            try
            {
                if (!File.Exists(FilePath)) return;
                string text = File.ReadAllText(FilePath, Encoding.UTF8);
                string[] lines = text.Replace("\r\n", "\n").Split('\n');
                if (lines.Length == 0 || lines[0] != "GGWU-BON1") return;
                string body = "", sig = "";
                int sigIdx = -1;
                for (int i = 1; i < lines.Length; i++) if (lines[i].StartsWith("sig=")) { sig = lines[i].Substring(4).Trim(); sigIdx = i; break; }
                if (sigIdx < 0) return;
                body = string.Join("\n", lines, 0, sigIdx).TrimEnd('\n') + "\n";
                if (!Rewards.FixedEquals(Rewards.HmacHex(Rewards.Secret(), body), sig)) return;
                for (int i = 1; i < sigIdx; i++)
                {
                    if (!lines[i].StartsWith("e=")) continue;
                    string d = "";
                    try { d = Encoding.UTF8.GetString(Convert.FromBase64String(lines[i].Substring(2).Trim())); } catch { continue; }
                    string[] a = d.Split('\u0001');
                    if (a.Length < 3) continue;
                    Entry e = new Entry(); e.Id = a[0]; e.Tier = a[1]; e.Start = a[2]; entries.Add(e);
                }
            }
            catch { }
        }

        static void Save()
        {
            try
            {
                string dir = AppData.DataRoot;
                if (string.IsNullOrEmpty(dir)) return;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("GGWU-BON1");
                foreach (Entry e in entries)
                {
                    string s = e.Id + "\u0001" + e.Tier + "\u0001" + e.Start;
                    sb.AppendLine("e=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(s)));
                }
                string body = sb.ToString();
                File.WriteAllText(FilePath, body + "sig=" + Rewards.HmacHex(Rewards.Secret(), body), Encoding.UTF8);
            }
            catch { }
        }

        static DateTime ParseDate(string s)
        {
            DateTime d;
            if (DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            return DateTime.Now.Date;
        }

        static int DaysOf(string tier) { return tier == "D2" ? 7 : 3; }
        static double ExtraRate(string tier)
        {
            if (tier == "D1") return 0.25;
            if (tier == "D2") return 0.5;
            if (tier == "D3") return 1.0;
            return 0;
        }

        public static DateTime NextStartDate(string tier)
        {
            EnsureLoaded();
            DateTime today = DateTime.Now.Date;
            DateTime latestEnd = today.AddDays(-1);
            foreach (Entry e in entries)
            {
                DateTime s = ParseDate(e.Start);
                DateTime end = s.AddDays(DaysOf(e.Tier) - 1);
                if (end > latestEnd) latestEnd = end;
            }
            if (latestEnd >= today) return latestEnd.AddDays(1);
            return today;
        }

        public static void Add(string id, string tier, DateTime start)
        {
            EnsureLoaded();
            Entry e = new Entry(); e.Id = id; e.Tier = tier; e.Start = start.ToString("yyyy-MM-dd");
            entries.Add(e);
            Save();
        }

        public static int TotalBonusDays()
        {
            EnsureLoaded();
            DateTime today = DateTime.Now.Date;
            int total = 0;
            foreach (Entry e in entries)
            {
                DateTime s = ParseDate(e.Start);
                if (today < s) continue;
                int elapsed = (today - s).Days + 1;
                int dur = DaysOf(e.Tier);
                if (elapsed > dur) elapsed = dur;
                double extra = elapsed * ExtraRate(e.Tier);
                total += (int)Math.Round(extra, MidpointRounding.AwayFromZero);
            }
            return total;
        }

        public static int ActiveCount()
        {
            EnsureLoaded();
            DateTime today = DateTime.Now.Date;
            int n = 0;
            foreach (Entry e in entries)
            {
                DateTime s = ParseDate(e.Start);
                if (today >= s && today <= s.AddDays(DaysOf(e.Tier) - 1)) n++;
            }
            return n;
        }

        public static void Reload() { loaded = false; EnsureLoaded(); }
        public static void ClearForProbe() { loaded = true; entries.Clear(); }
    }

    // .ggwr 加密定制奖励包：GGWR1 容器 + AES-256-CBC(PKCS7) + HMAC-SHA256(Encrypt-then-MAC)
    public static class RewardPack
    {
        const long MaxFile = 30L * 1024 * 1024;
        const int MaxImages = 12;
        const int MaxImageBytes = 2 * 1024 * 1024;

        public static string SafeId(string id)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in (id ?? ""))
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-') sb.Append(c);
            string s = sb.ToString();
            return s.Length == 0 ? "pack" : s;
        }

        static string InstallId()
        {
            try
            {
                string dir = AppData.DataRoot;
                Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, "install.id");
                if (File.Exists(f))
                {
                    string s = File.ReadAllText(f, Encoding.UTF8).Trim();
                    if (s.Length >= 16) return s;
                }
                byte[] rnd = new byte[16];
                RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider();
                rng.GetBytes(rnd);
                string v = Rewards.Hex(rnd);
                File.WriteAllText(f, v, Encoding.UTF8);
                return v;
            }
            catch { return "fallback-install"; }
        }

        public static string UidMaterial()
        {
            return InstallId() + "|" + Environment.MachineName.ToLowerInvariant();
        }

        public static string UidHash()
        {
            return Rewards.HmacHex(Rewards.Secret(), "uid|" + UidMaterial());
        }

        class Header
        {
            public int Version;
            public string RewardId = "", Type = "", Name = "", UidHash = "", Salt = "", Nonce = "", Expires = "";
            public byte[] Payload;
            public byte[] Mac;
        }

        static void WriteStr(BinaryWriter w, string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s ?? "");
            if (b.Length > 65535) b = new byte[0];
            w.Write((ushort)b.Length);
            w.Write(b);
        }

        static string ReadStr(BinaryReader r, int len)
        {
            if (len <= 0 || len > 65535 || r.BaseStream.Position + 2 > r.BaseStream.Length) return null;
            int n = r.ReadUInt16();
            if (r.BaseStream.Position + n > r.BaseStream.Length) return null;
            byte[] b = r.ReadBytes(n);
            if (b.Length != n) return null;
            return Encoding.UTF8.GetString(b);
        }

        static byte[] DeriveKey(string saltB64, string purpose)
        {
            byte[] k = Rewards.Hmac(Rewards.Secret(), "GGWR-KEY|" + UidMaterial() + "|" + (saltB64 ?? ""));
            return Rewards.Hmac(k, purpose);
        }

        static byte[] AesCrypt(byte[] data, byte[] key, byte[] iv, bool encrypt)
        {
            using (RijndaelManaged aes = new RijndaelManaged())
            {
                aes.KeySize = 256; aes.BlockSize = 128; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                aes.Key = key; aes.IV = iv;
                using (ICryptoTransform tr = encrypt ? aes.CreateEncryptor() : aes.CreateDecryptor())
                    return tr.TransformFinalBlock(data, 0, data.Length);
            }
        }

        static Dictionary<string, string> ParsePayload(string text)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq).Trim();
                string v = raw.Substring(eq + 1).Trim();
                if (!d.ContainsKey(k)) d[k] = v;
            }
            return d;
        }

        static RewardPackResult Fail(string code, string msg)
        {
            RewardPackResult r = new RewardPackResult(); r.Ok = false; r.Code = code; r.Message = msg; return r;
        }

        static string Msg(string zh, string en) { return AppData.Lang == "en" ? en : zh; }

        public static RewardPackResult Import(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return Fail("io", Msg("找不到文件。", "File not found."));
                FileInfo fi = new FileInfo(path);
                if (fi.Length <= 0 || fi.Length > MaxFile) return Fail("size", Msg("奖励包大小超出限制（≤30MB）。", "Package is larger than 30 MB."));
                if (fi.Extension.ToLowerInvariant() != ".ggwr") return Fail("format", Msg("不是有效的 .ggwr 加密奖励包（拒绝普通 ZIP/JSON 或改后缀文件）。", "Not a valid .ggwr encrypted package."));
                byte[] all = File.ReadAllBytes(path);
                Header h = Parse(all);
                if (h == null) return Fail("format", Msg("奖励包格式不受支持或已损坏。", "Unsupported or damaged reward package."));
                if (h.Version != 1) return Fail("format", Msg("奖励包版本不受支持。", "Unsupported package version."));
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                if (!string.IsNullOrEmpty(h.Expires))
                {
                    DateTime exp;
                    if (!DateTime.TryParseExact(h.Expires, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out exp))
                        return Fail("format", Msg("有效期字段无效。", "Invalid expiry field."));
                    if (string.CompareOrdinal(today, exp.ToString("yyyy-MM-dd")) > 0)
                        return Fail("expired", Msg("奖励包已过期。", "This reward package has expired."));
                }
                if (!Rewards.FixedEquals(h.UidHash, UidHash()))
                    return Fail("device", Msg("此奖励包不是签发给本机 / 本安装的，无法导入。", "This package was not issued for this installation."));
                byte[] macKey = DeriveKey(h.Salt, "mac");
                int signedLen = all.Length - 32;
                if (signedLen <= 0) return Fail("tamper", Msg("奖励包校验失败（内容被改动）。", "Package verification failed."));
                byte[] body = new byte[signedLen];
                Array.Copy(all, 0, body, 0, signedLen);
                // 直接对原始字节做 HMAC，避免 UTF-8 解码损失二进制（header 与密文均为任意字节）
                byte[] calc;
                using (HMACSHA256 hm = new HMACSHA256(macKey)) calc = hm.ComputeHash(body);
                string calcHex = Rewards.Hex(calc);
                byte[] sig = new byte[32];
                Array.Copy(all, signedLen, sig, 0, 32);
                string sigHex = Rewards.Hex(sig);
                if (!Rewards.FixedEquals(calcHex, sigHex))
                    return Fail("tamper", Msg("奖励包校验失败（签名不匹配或内容被改动）。", "Package signature mismatch."));
                string nonceKey = h.RewardId + "|" + h.Nonce;
                if (Rewards.IsNonceUsed(nonceKey))
                    return Fail("replayed", Msg("该奖励包已在本机导入核销过，不能重复使用。", "This package has already been redeemed on this device."));
                byte[] encKey = DeriveKey(h.Salt, "enc");
                byte[] iv;
                try { iv = Convert.FromBase64String(h.Nonce); } catch { return Fail("format", Msg("随机数字段无效。", "Invalid nonce.")); }
                if (iv.Length != 16) return Fail("format", Msg("随机数长度无效。", "Invalid nonce length."));
                byte[] plain;
                try { plain = AesCrypt(h.Payload, encKey, iv, false); }
                catch { return Fail("tamper", Msg("奖励包解密失败（密钥不匹配或内容损坏）。", "Package decryption failed.")); }
                string payloadText = Encoding.UTF8.GetString(plain);
                Dictionary<string, string> p = ParsePayload(payloadText);
                string type = "";
                p.TryGetValue("type", out type);
                if (type != h.Type) return Fail("format", Msg("奖励包类型与内容不一致。", "Package type mismatch."));
                string name = "";
                if (!p.TryGetValue("name", out name) || string.IsNullOrEmpty(name)) name = h.Name;
                if (string.IsNullOrEmpty(name)) name = h.Type;

                if (h.Type == "sticker_pack")
                {
                    int count = 0;
                    string countStr = "";
                    if (p.TryGetValue("count", out countStr)) int.TryParse(countStr, out count);
                    if (count < 1 || count > MaxImages) return Fail("format", Msg("表情包数量无效（应为 1–12 枚）。", "Invalid sticker count (1–12)."));
                    int slot = Rewards.NextPackSlot();
                    if (slot < 0) return Fail("quota", Msg("本机导入的表情包数量已达上限。", "Imported sticker pack limit reached."));
                    List<byte[]> imgs = new List<byte[]>();
                    for (int i = 0; i < count; i++)
                    {
                        string b64;
                        if (!p.TryGetValue("img" + i, out b64)) return Fail("format", Msg("表情包图片缺失。", "Sticker image missing."));
                        byte[] img;
                        try { img = Convert.FromBase64String(b64); } catch { return Fail("format", Msg("表情包图片编码无效。", "Invalid sticker encoding.")); }
                        if (img.Length < 8 || img.Length > MaxImageBytes) return Fail("size", Msg("单枚表情图片大小无效（≤2MB）。", "Invalid sticker image size (≤2 MB)."));
                        if (img[0] != 0x89 || img[1] != 0x50 || img[2] != 0x4E || img[3] != 0x47) return Fail("format", Msg("表情包仅支持 PNG 图片。", "Stickers must be PNG images."));
                        imgs.Add(img);
                    }
                    RewardRecord rec = new RewardRecord();
                    rec.Id = SafeId(h.RewardId); rec.Type = "sticker_pack"; rec.Name = name; rec.Count = count;
                    rec.Slot = slot; rec.Date = today; rec.State = "owned";
                    string dir = Path.Combine(Rewards.PacksDir, rec.Id);
                    Directory.CreateDirectory(dir);
                    for (int i = 0; i < imgs.Count; i++) File.WriteAllBytes(Path.Combine(dir, i.ToString() + ".png"), imgs[i]);
                    Rewards.AddRecord(rec);
                    Rewards.MarkNonce(nonceKey);
                    Rewards.Save();
                    return new RewardPackResult { Ok = true, Code = "ok", Message = Msg("已导入表情包「" + name + "」，在聊天表情面板即可使用。", "Sticker pack imported: " + name) };
                }
                if (h.Type == "skin")
                {
                    string color = "";
                    if (!p.TryGetValue("color", out color)) return Fail("format", Msg("皮肤缺少主色。", "Skin color missing."));
                    Color c;
                    if (!TryColor(color, out c)) return Fail("format", Msg("皮肤颜色格式无效。", "Invalid skin color."));
                    RewardRecord rec = new RewardRecord();
                    rec.Id = SafeId(h.RewardId); rec.Type = "skin"; rec.Name = name; rec.Color = c.R + "," + c.G + "," + c.B;
                    rec.Date = today; rec.State = "owned";
                    Rewards.AddRecord(rec);
                    Rewards.MarkNonce(nonceKey);
                    Rewards.Save();
                    return new RewardPackResult { Ok = true, Code = "ok", Message = Msg("已导入传书皮肤「" + name + "」，可在换肤列表或奖励中心应用。", "Chat skin imported: " + name) };
                }
                if (h.Type == "nameplate")
                {
                    string text = "";
                    if (!p.TryGetValue("text", out text) || text.Trim().Length == 0) return Fail("format", Msg("铭牌缺少文字。", "Nameplate text missing."));
                    text = text.Trim();
                    if (text.Length > 12) text = text.Substring(0, 12);
                    string color = "201,150,43";
                    string cs;
                    if (p.TryGetValue("color", out cs)) { Color c; if (TryColor(cs, out c)) color = c.R + "," + c.G + "," + c.B; }
                    RewardRecord rec = new RewardRecord();
                    rec.Id = SafeId(h.RewardId); rec.Type = "nameplate"; rec.Name = name; rec.Text = text; rec.Color = color;
                    rec.Date = today; rec.State = "owned";
                    Rewards.AddRecord(rec);
                    Rewards.MarkNonce(nonceKey);
                    Rewards.Save();
                    return new RewardPackResult { Ok = true, Code = "ok", Message = Msg("已导入身份铭牌「" + text + "」，在奖励中心可佩戴。", "Nameplate imported: " + text) };
                }
                if (h.Type == "boost")
                {
                    string tier = "";
                    if (!p.TryGetValue("tier", out tier) || (tier != "D1" && tier != "D2" && tier != "D3"))
                        return Fail("format", Msg("加速包档位无效。", "Invalid boost tier."));
                    RewardTier t = Rewards.FindTier(tier);
                    RewardRecord rec = new RewardRecord();
                    rec.Id = SafeId(h.RewardId); rec.Type = "boost"; rec.Name = name; rec.Text = tier; rec.Date = today; rec.State = "pending";
                    Rewards.AddRecord(rec);
                    Rewards.MarkNonce(nonceKey);
                    Rewards.Save();
                    return new RewardPackResult { Ok = true, Code = "ok", Message = Msg("已导入等级加速包「" + t.Name + "」，请到奖励中心手动激活。", "Boost imported; activate it in the Reward Center.") };
                }
                return Fail("format", Msg("不支持的奖励包类型。", "Unsupported reward type."));
            }
            catch (Exception ex)
            {
                try { AppData.Log("导入奖励包失败：" + ex.Message); } catch { }
                return Fail("io", Msg("导入失败：文件无法读取或写入失败。", "Import failed: file I/O error."));
            }
        }

        static bool TryColor(string s, out Color c)
        {
            c = Color.Empty;
            string[] a = (s ?? "").Split(',');
            int r, g, b;
            if (a.Length != 3 || !int.TryParse(a[0].Trim(), out r) || !int.TryParse(a[1].Trim(), out g) || !int.TryParse(a[2].Trim(), out b)) return false;
            if (r < 0 || r > 255 || g < 0 || g > 255 || b < 0 || b > 255) return false;
            c = Color.FromArgb(r, g, b);
            return true;
        }

        static Header Parse(byte[] all)
        {
            try
            {
                if (all.Length < 5 + 1 + 2 * 7 + 4 + 32) return null;
                if (Encoding.ASCII.GetString(all, 0, 5) != "GGWR1") return null;
                int len = all.Length - 32;
                using (MemoryStream ms = new MemoryStream(all, 0, len, false))
                using (BinaryReader r = new BinaryReader(ms, Encoding.UTF8))
                {
                    r.ReadBytes(5);
                    Header h = new Header();
                    h.Version = r.ReadByte();
                    h.RewardId = ReadStr(r, 64); h.Type = ReadStr(r, 64); h.Name = ReadStr(r, 64);
                    h.UidHash = ReadStr(r, 128); h.Salt = ReadStr(r, 128); h.Nonce = ReadStr(r, 128); h.Expires = ReadStr(r, 128);
                    if (h.RewardId == null || h.Type == null || h.Name == null || h.UidHash == null || h.Salt == null || h.Nonce == null || h.Expires == null) return null;
                    if (ms.Position + 4 > len) return null;
                    int plen = r.ReadInt32();
                    if (plen <= 0 || plen > 25 * 1024 * 1024 || ms.Position + plen != len) return null;
                    h.Payload = r.ReadBytes(plen);
                    if (h.Payload.Length != plen) return null;
                    return h;
                }
            }
            catch { return null; }
        }

        // 读取已导入的表情包（用于 CsEmoji 与 EmojiArt）
        public static List<RewardRecord> ImportedPacks() { try { return Rewards.ImportedPacks(); } catch { return new List<RewardRecord>(); } }

        static Dictionary<string, Bitmap> bmpCache = new Dictionary<string, Bitmap>();
        public static Bitmap PackBitmap(RewardRecord rec, int idx)
        {
            string f = Rewards.PackImagePath(rec, idx);
            string key = rec.Id + "|" + idx + "|" + f;
            Bitmap b;
            if (bmpCache.TryGetValue(key, out b)) return b;
            try
            {
                if (!File.Exists(f)) return null;
                using (FileStream fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (Image img = Image.FromStream(fs))
                    b = new Bitmap(img);
                bmpCache[key] = b;
                return b;
            }
            catch { return null; }
        }

        public static void ClearCache() { bmpCache.Clear(); }

        // 仅供内部/测试：生成一个与当前安装绑定且签名合法的 .ggwr（签发工具逻辑同源）
        public static bool SignForTest(string outPath, string rewardId, string type, string name, string payloadText, string expires)
        {
            try
            {
                string rid = SafeId(rewardId);
                byte[] salt = new byte[16], nonce = new byte[16];
                RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider();
                rng.GetBytes(salt); rng.GetBytes(nonce);
                string saltB64 = Convert.ToBase64String(salt), nonceB64 = Convert.ToBase64String(nonce);
                byte[] encKey = DeriveKey(saltB64, "enc"), macKey = DeriveKey(saltB64, "mac");
                byte[] plain = Encoding.UTF8.GetBytes(payloadText ?? "");
                byte[] cipher = AesCrypt(plain, encKey, nonce, true);
                byte[] saltRaw = salt, nonceRaw = nonce;
                // 与导入端 DeriveKey 使用相同的 Salt 字符串（Base64）与 UidMaterial
                byte[] hdrMacKey = DeriveKey(saltB64, "mac");
                using (MemoryStream ms = new MemoryStream())
                using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8))
                {
                    w.Write(Encoding.ASCII.GetBytes("GGWR1"));
                    w.Write((byte)1);
                    WriteStr(w, rid); WriteStr(w, type); WriteStr(w, name); WriteStr(w, UidHash());
                    WriteStr(w, saltB64); WriteStr(w, nonceB64); WriteStr(w, expires ?? "");
                    w.Write(cipher.Length); w.Write(cipher);
                    byte[] body = ms.ToArray();
                    byte[] mac;
                    using (HMACSHA256 hm = new HMACSHA256(hdrMacKey)) mac = hm.ComputeHash(body);
                    byte[] all = new byte[body.Length + 32];
                    Array.Copy(body, 0, all, 0, body.Length);
                    Array.Copy(mac, 0, all, body.Length, 32);
                    File.WriteAllBytes(outPath, all);
                }
                return true;
            }
            catch { return false; }
        }
    }

    // 梅花积分与奖励中心
    public class RewardsForm : Form
    {
        Panel scroll;
        Panel body;
        Label pointsLab;
        Label subLab;
        int y;

        string L(string zh, string en) { return AppData.Lang == "en" ? en : zh; }

        public RewardsForm()
        {
            Text = L("梅花积分与奖励中心", "Plum Points & Rewards");
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            ClientSize = new Size(Dpi.S(840), Dpi.S(700));

            Label title = new Label();
            title.Text = L("梅花积分与奖励中心", "Plum Points & Rewards");
            title.Font = new Font("Microsoft YaHei", 14f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.SetBounds(Dpi.S(20), Dpi.S(14), Dpi.S(420), Dpi.S(28));
            Controls.Add(title);

            pointsLab = new Label();
            pointsLab.Font = new Font("Microsoft YaHei", 16f, FontStyle.Bold);
            pointsLab.ForeColor = Theme.Accent;
            pointsLab.TextAlign = ContentAlignment.MiddleRight;
            pointsLab.SetBounds(ClientSize.Width - Dpi.S(270), Dpi.S(10), Dpi.S(250), Dpi.S(34));
            Controls.Add(pointsLab);

            subLab = new Label();
            subLab.Font = new Font("Microsoft YaHei", 8.5f);
            subLab.ForeColor = Theme.Hint;
            subLab.TextAlign = ContentAlignment.MiddleRight;
            subLab.SetBounds(ClientSize.Width - Dpi.S(430), Dpi.S(44), Dpi.S(410), Dpi.S(22));
            Controls.Add(subLab);

            scroll = new Panel();
            scroll.SetBounds(Dpi.S(14), Dpi.S(74), ClientSize.Width - Dpi.S(28), ClientSize.Height - Dpi.S(126));
            scroll.AutoScroll = true;
            scroll.BackColor = Theme.WindowBg;
            Controls.Add(scroll);

            Button close = Ui.ModernButton(L("关闭", "Close"), true);
            close.SetBounds(ClientSize.Width - Dpi.S(108), ClientSize.Height - Dpi.S(42), Dpi.S(90), Dpi.S(30));
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close;

            Load += delegate
            {
                try { Rewards.Refresh(); } catch { }
                BuildBody();
            };
            Shown += delegate
            {
                try { scroll.AutoScrollPosition = new Point(0, 0); } catch { }
            };
        }

        void BuildHeader()
        {
            pointsLab.Text = Rewards.Points + L(" 分", " pts");
            int lv = Level.Index();
            subLab.Text = "Lv." + (lv + 1) + " " + Level.Name(lv) + " · " + L("好友 ", "Friends ") + Rewards.FriendsCount()
                + " · " + (Rewards.ActivityActive ? L("双旦活动 ×1.2 进行中", "×1.2 event active") : L("双旦加成 " + Rewards.ActivityRangeText, "Event " + Rewards.ActivityRangeText));
        }

        void BuildBody()
        {
            BuildHeader();
            scroll.AutoScrollPosition = new Point(0, 0);
            scroll.Controls.Clear();
            body = new Panel();
            body.AutoSize = false;
            body.BackColor = Theme.WindowBg;
            body.Width = scroll.ClientSize.Width - 22;
            scroll.Controls.Add(body);
            y = Dpi.S(4);

            // 总览
            Panel ov = Block(Dpi.S(94));
            AddIn(ov, "L", L("当前积分  ", "Points  ") + Rewards.Points + L(" 分", " pts"), 16, 10, new Font("Microsoft YaHei", 11f, FontStyle.Bold), Theme.Accent, ov.Width - 20);
            AddIn(ov, "L", L("累计获得 ", "Total earned ") + Rewards.TotalEarned + L(" 分（剩余积分永久保留、不过期）", " pts (points never expire)"), 16, 36, new Font("Microsoft YaHei", 8.5f), Theme.Hint, ov.Width - 20);
            AddIn(ov, "L", L("等级加速：", "Boost: ") + (Rewards.BonusDays() > 0 ? L("已累计 +", "total +") + Rewards.BonusDays() + L(" 天", " days") : L("暂无生效中的加速天数", "none yet"))
                + " · " + L("活动加成：", "Event: ") + Rewards.ActivityRangeText + " ×1.2", 16, 62, new Font("Microsoft YaHei", 8.5f), Theme.Text, ov.Width - 20);

            Section(L("一、积分获取规则（一次性里程碑，不做签到 / 挂机刷分）", "1. How to earn points (one-off milestones, no check-in / idling)"));
            Row(L("· 新手引导完成首次设置（设置昵称 / 了解灵动岛）  +20", "· Finish first-run guide  +20"), Rewards.IsClaimed("onboard"));
            for (int i = 0; i < Rewards.LevelMilestoneIdx.Length; i++)
            {
                int li = Rewards.LevelMilestoneIdx[i];
                Row(L("· 等级里程碑 Lv." + (li + 1) + " " + Level.Name(li) + "（" + Level.Days[li] + " 天）  +" + Rewards.LevelMilestonePts[i],
                    "· Level milestone Lv." + (li + 1) + " " + Level.Name(li) + "  +" + Rewards.LevelMilestonePts[i]), Rewards.IsClaimed("lv" + li));
            }
            for (int i = 0; i < Rewards.FriendMilestones.Length; i++)
                Row(L("· 双向握手好友达到 " + Rewards.FriendMilestones[i] + " 人  +" + Rewards.FriendMilestonePts[i],
                    "· " + Rewards.FriendMilestones[i] + " friends (handshake, UID dedup)  +" + Rewards.FriendMilestonePts[i]), Rewards.IsClaimed("fr" + Rewards.FriendMilestones[i]));
            Row(L("· 传书首次发送文字消息  +10", "· First text message in ChuanShu  +10"), Rewards.IsClaimed("use_text"));
            Row(L("· 传书首次发送文件 / 截图  +20", "· First file / screenshot in ChuanShu  +20"), Rewards.IsClaimed("use_file"));
            Row(L("· 首次创建或加入群聊  +20", "· First group created or joined  +20"), Rewards.IsClaimed("use_group"));
            Row(L("· 累计互发消息达到 100 条  +40", "· 100 chat messages exchanged  +40"), Rewards.IsClaimed("msgs100"));
            Note(L("说明：好友按双向握手 UID 去重；双旦活动 " + Rewards.ActivityRangeText + " 期间新达成的等级 / 好友 / 传书里程碑按 ×1.2 计分，结束后恢复 ×1.0，已得积分不变。一次性全部拿满 3440 分（不含活动加成）。",
                "Friends are deduplicated by handshake UID. Milestones reached during " + Rewards.ActivityRangeText + " earn ×1.2 points. All one-off milestones total 3440 pts before event bonus."));

            Section(L("二、四类 12 档兑换（每次任选 1 档，不支持组合；扣除后余额保留）", "2. 4 categories, 12 tiers (one tier per redemption; balance is kept)"));
            string lastCat = "";
            foreach (RewardTier t in Rewards.Tiers)
            {
                if (t.Cat != lastCat)
                {
                    lastCat = t.Cat;
                    string catName = t.Cat == "A" ? L("A 定制传书表情包（1 批 = 12 枚动态 + 静帧，含 3 次修改）", "A Custom sticker packs (12 dynamic + stills, 3 revisions)")
                        : t.Cat == "B" ? L("B 传书皮肤（1 批 = 1 套，含 3 次修改）", "B Chat skins (1 set, 3 revisions)")
                        : t.Cat == "C" ? L("C 身份铭牌（1 批 = 1 个，含 3 次修改）", "C Nameplates (1 item, 3 revisions)")
                        : L("D 等级加速包（可多次兑换、手动激活、顺延使用、倍率封顶 2×）", "D Level boost packs (repeatable, manual activation, up to 2×)");
                    Sub(catName);
                }
                AddTierRow(t);
            }
            Note(L("定制额度（建议）：A/B/C 每类每自然年限兑 1 批次，互不占用；D 类不限次数。A/B/C 兑换后由作者按排期确认需求并签发 .ggwr 加密奖励包；导入入口：关于 > 高级 > 导入加密奖励包…。",
                "A/B/C: one batch per category per calendar year; D: unlimited. A/B/C orders are fulfilled by the author with a signed .ggwr package (About > Advanced > Import encrypted reward pack…)."));

            Section(L("三、我的奖励包 / 加速包 / 铭牌", "3. My reward packs / boosts / nameplates"));
            bool any = false;
            foreach (string r in Rewards.Redemptions)
            {
                string[] a = r.Split('|');
                if (a.Length < 3) continue;
                RewardTier t = Rewards.FindTier(a[1]);
                if (t == null) continue;
                any = true;
                string rdState = t.Cat == "D" ? L("加速包见下方待激活列表", "boost listed below") : L("待作者确认需求并签发 .ggwr", "waiting for author's .ggwr");
                Row(L("· 兑换单 " + t.Id + " " + t.Name + "（" + a[2] + "） · " + rdState, "· Redemption " + t.Id + " " + t.Name + " (" + a[2] + ")"), true);
            }
            List<RewardRecord> recs = Rewards.Records;
            foreach (RewardRecord rec in recs)
            {
                if (rec.Type == "boost")
                {
                    any = true;
                    string suffix = rec.State == "active" ? (L("已激活，起始日 ", "active from ") + rec.StartDate) : L("待激活", "pending activation");
                    AddActionRow(L("· 加速包 " + rec.Name + "（" + rec.Text + "） · " + suffix, "· Boost " + rec.Name + " (" + rec.Text + ") · " + suffix),
                        rec.State == "active" ? "" : L("激活", "Activate"), rec.Id, "boost");
                }
                else if (rec.Type == "nameplate")
                {
                    any = true;
                    string txt = rec.Text + (rec.State == "worn" ? L("（佩戴中）", " (wearing)") : "");
                    AddActionRow(L("· 身份铭牌 " + rec.Name + " · " + txt, "· Nameplate " + rec.Name + " · " + txt),
                        rec.State == "worn" ? L("卸下", "Take off") : L("佩戴", "Wear"), rec.Id, "nameplate");
                }
                else if (rec.Type == "skin")
                {
                    any = true;
                    bool cur = AppData.CsSkin == "ggwr_" + rec.Id;
                    AddActionRow(L("· 传书皮肤 " + rec.Name + (cur ? L("（使用中）", " (in use)") : "") + " · " + L("在换肤面板「定制皮肤」中也可切换", "also available in skin picker"),
                        "· Chat skin " + rec.Name), cur ? "" : L("应用皮肤", "Apply skin"), rec.Id, "skin");
                }
                else if (rec.Type == "sticker_pack")
                {
                    any = true;
                    bool cur = AppData.CsEmotePack == "ggwr_" + rec.Id;
                    AddActionRow(L("· 定制表情包 " + rec.Name + "（" + rec.Count + L(" 枚）", " stickers)") + (cur ? L("（当前使用）", " (in use)") : ""),
                        "· Custom sticker pack " + rec.Name), cur ? "" : L("用作当前表情包", "Use pack"), rec.Id, "sticker");
                }
            }
            if (!any)
                Note(L("暂无兑换或导入记录。系统默认表情包「十二瑞兽 · 国风雅集」48 枚与「雪梅迎春 · 双旦呈祥」8 枚已随客户端内置，在聊天表情面板直接切换即可，不占积分。",
                    "No records yet. The built-in packs 'Zodiac Beasts' (48) and 'Snow Plum · Festive' (8) are available in the chat emoji picker for free."));

            body.Height = y + Dpi.S(12);
            try { scroll.AutoScrollPosition = new Point(0, 0); } catch { }
        }

        Panel Block(int h)
        {
            Panel p = new Panel();
            p.BackColor = Theme.RowBg;
            p.SetBounds(Dpi.S(2), y, body.Width - Dpi.S(8), h);
            body.Controls.Add(p);
            y += h + Dpi.S(8);
            return p;
        }

        void AddIn(Panel p, string tag, string text, int x, int yy, Font f, Color c, int w)
        {
            Label l = new Label();
            l.Tag = tag; l.Text = text; l.Font = f; l.ForeColor = c;
            l.AutoSize = false; l.AutoEllipsis = true;
            l.SetBounds(Dpi.S(x), Dpi.S(yy), w, Dpi.S(20));
            p.Controls.Add(l);
        }

        void Section(string text)
        {
            y += Dpi.S(4);
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            l.ForeColor = Theme.Text;
            l.AutoSize = false;
            l.SetBounds(Dpi.S(4), y, body.Width - Dpi.S(16), Dpi.S(24));
            body.Controls.Add(l);
            y += Dpi.S(26);
        }

        void Sub(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei", 8.8f, FontStyle.Bold);
            l.ForeColor = Theme.Accent;
            l.AutoSize = false;
            l.SetBounds(Dpi.S(8), y, body.Width - Dpi.S(20), Dpi.S(22));
            body.Controls.Add(l);
            y += Dpi.S(24);
        }

        void Note(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei", 8.2f);
            l.ForeColor = Theme.Hint;
            int w = body.Width - Dpi.S(24);
            Size sz = TextRenderer.MeasureText(l.Text, l.Font, new Size(w, 2000), TextFormatFlags.WordBreak);
            int h = Math.Max(Dpi.S(22), sz.Height + Dpi.S(6));
            l.AutoSize = false;
            l.SetBounds(Dpi.S(10), y, w, h);
            body.Controls.Add(l);
            y += h + Dpi.S(6);
        }

        void Row(string text, bool done)
        {
            Label st = new Label();
            st.Text = done ? L("已领取", "Claimed") : L("未达成", "Locked");
            st.Font = new Font("Microsoft YaHei", 8f, done ? FontStyle.Bold : FontStyle.Regular);
            st.ForeColor = done ? Theme.Accent : Theme.Hint;
            st.TextAlign = ContentAlignment.MiddleRight;
            st.AutoSize = false;
            st.SetBounds(body.Width - Dpi.S(86), y, Dpi.S(76), Dpi.S(22));
            body.Controls.Add(st);
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei", 8.8f);
            l.ForeColor = Theme.Text;
            l.AutoSize = false; l.AutoEllipsis = true;
            l.SetBounds(Dpi.S(10), y, body.Width - Dpi.S(104), Dpi.S(22));
            body.Controls.Add(l);
            y += Dpi.S(24);
        }

        void AddTierRow(RewardTier t)
        {
            Panel p = new Panel();
            p.BackColor = Theme.RowBg;
            p.SetBounds(Dpi.S(6), y, body.Width - Dpi.S(18), Dpi.S(54));
            body.Controls.Add(p);
            Label nm = new Label();
            nm.Text = t.Id + "  " + t.Name + "  ·  " + t.Points + L(" 分", " pts");
            nm.Font = new Font("Microsoft YaHei", 9.3f, FontStyle.Bold);
            nm.ForeColor = Theme.Text; nm.AutoSize = false; nm.AutoEllipsis = true;
            nm.SetBounds(Dpi.S(12), Dpi.S(4), p.Width - Dpi.S(150), Dpi.S(24));
            p.Controls.Add(nm);
            Label ds = new Label();
            ds.Text = t.Desc;
            ds.Font = new Font("Microsoft YaHei", 8f);
            ds.ForeColor = Theme.Hint; ds.AutoSize = false; ds.AutoEllipsis = true;
            ds.SetBounds(Dpi.S(12), Dpi.S(27), p.Width - Dpi.S(150), Dpi.S(22));
            p.Controls.Add(ds);
            bool quota = (t.Cat == "A" || t.Cat == "B" || t.Cat == "C") && Rewards.IsCustomQuotaUsed(t.Cat);
            Button b = Ui.ModernButton(quota ? L("本年度已兑", "Used this year") : (Rewards.Points >= t.Points ? L("兑换", "Redeem") : L("积分不足", "Not enough")), Rewards.Points >= t.Points && !quota);
            b.SetBounds(p.Width - Dpi.S(136), Dpi.S(10), Dpi.S(124), Dpi.S(34));
            b.Enabled = Rewards.Points >= t.Points && !quota;
            b.Click += delegate
            {
                if (MessageBox.Show(this, L("确认使用 " + t.Points + " 分兑换 " + t.Id + "「" + t.Name + "」？\n兑换后余额保留，不可组合其他档位。",
                    "Redeem " + t.Id + " " + t.Name + " for " + t.Points + " points?"), L("确认兑换", "Confirm"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                string msg;
                bool ok = Rewards.Redeem(t.Id, out msg);
                MsgBox.Show(this, msg, L("积分与奖励", "Points & Rewards"), MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                BuildBody();
            };
            p.Controls.Add(b);
            y += Dpi.S(60);
        }

        void AddActionRow(string text, string btnText, string recId, string kind)
        {
            Panel p = new Panel();
            p.BackColor = Theme.RowBg;
            p.SetBounds(Dpi.S(6), y, body.Width - Dpi.S(18), Dpi.S(36));
            body.Controls.Add(p);
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei", 8.6f);
            l.ForeColor = Theme.Text;
            l.AutoSize = false; l.AutoEllipsis = true;
            l.SetBounds(Dpi.S(10), 0, p.Width - Dpi.S(150), p.Height);
            p.Controls.Add(l);
            if (!string.IsNullOrEmpty(btnText))
            {
                Button b = Ui.ModernButton(btnText, true);
                b.SetBounds(p.Width - Dpi.S(130), Dpi.S(4), Dpi.S(120), Dpi.S(28));
                b.Click += delegate
                {
                    string msg = "";
                    if (kind == "boost") { Rewards.ActivateBoost(recId, out msg); MsgBox.Show(this, msg, L("积分与奖励", "Points & Rewards"), MessageBoxButtons.OK, MessageBoxIcon.Information); }
                    else if (kind == "nameplate") { Rewards.WearNameplate(recId); }
                    else if (kind == "skin") { AppData.CsSkin = "ggwr_" + recId; AppData.SaveSettings(); try { ChuanShu.ApplySkin(); } catch { } }
                    else if (kind == "sticker") { AppData.CsEmotePack = "ggwr_" + recId; AppData.SaveSettings(); }
                    BuildBody();
                };
                p.Controls.Add(b);
            }
            y += Dpi.S(40);
        }
    }

    // 内置离线用户手册：5 章 + 全文搜索
    public class UserManualForm : Form
    {
        ListBox nav;
        TextBox view;
        TextBox search;
        Label hint;

        static readonly string[][] Chapters = new string[][] {
            new string[] { "1 · 3 分钟上手", 
"【首次启动】安装后桌面图标会自动收纳进顶部「灵动岛」，桌面保持整洁。灵动岛常驻置顶，单击展开，鼠标移开自动收起（可在偏好设置中切换图钉保持展开）。\n\n" +
"【文件与程序】展开灵动岛后，顶部页签默认只有一个「文档」标签：这里收纳桌面文件、文件夹、图片、视频、音频、压缩包等。程序不在文档里，程序页签单独存在，安装包只内置「文档」一个标签；其他标签都是你自己创建的，可以重命名、删除、调整顺序，但默认「文档」标签不允许删除。\n\n" +
"【搜索与筛选】文档页上方有类型小图标筛选：全部 / 文件夹 / 文档 / 图片 / 视频 / 音频 / 压缩包（程序已有独立页签，因此筛选栏不再重复放程序图标）。右侧搜索框直接输入关键字；Ctrl+Alt+S 可呼出格格搜索。\n\n" +
"【添加与退回】在程序页签右侧有竖向「+」「-」按钮：「+」可一次选择多个 exe 加入，批量添加；「-」进入批量勾选模式，可一次删除多个已添加的程序。注意：程序、文件夹、文件从灵动岛移除只是「退回桌面显示」，不会物理删除磁盘文件。\n\n" +
"【删除与编辑】右键灵动岛可隐藏/显示组件、打开偏好设置。文档标签支持右键重命名、删除（文档标签除外）、新建与一键刷新；刷新后会把桌面上新出现的图标重新收进来。" },
            new string[] { "2 · 灵动岛技巧",
"【双色胶囊与消息区】灵动岛由左右两段组成：左段显示时间/日期/状态，右段是消息聚合区，支持格格提醒、微信、钉钉、飞书、QQ、格格传书等来源。可在偏好设置 → 通用中调整消息来源的显示与顺序，角标可切换数字（1–9，超过 9 显示 9+）或圆点。\n\n" +
"【天气与着装】天气组件显示当前天气、温度、空气质量与紫外线，并给出图形化着装建议；左右滑动或点击分页可切换天气、待办、音乐歌词等页面。天气数据来自外网，内网模式下自动停用外网天气与检查更新。\n\n" +
"【分页与滑条】灵动岛内部页面切换采用右侧竖列分页，不额外显示 Tab 文字提示。天气、待办、音乐等页面底部/侧边的滑条只用于页面切换，去掉了自带的「地图」入口，避免误触打开浏览器地图。\n\n" +
"【格格提醒】提醒页支持日历视图与待办列表，可新建一次性/重复提醒；到点后通过桌面通知、灵动岛角标提醒。待办与日历联动，点日期可查看当天日程。\n\n" +
"【个人形象】格格传书的个人形象只允许从内置四季男女立绘中选择（春/夏/秋/冬），不允许自定义上传图片，保证不同机器上显示一致。头像仍可独立选择内置头像或照片，两者互不影响。\n\n" +
"【QQ 未读】消息来源新增 QQ：通过扫描 QQ 窗口标题中的未读数聚合到灵动岛右上角标，与微信/钉钉等统一显示。" },
            new string[] { "3 · 格格传书技巧",
"【是什么】格格传书是格格坞内置的局域网即时通信与文件传输模块：不经过外网服务器，在同一局域网内自动发现好友，支持文字、表情、截图、文件、文件夹、群聊、群文件、抖一抖等。\n\n" +
"【大文件传输】文件直接在两台电脑之间点对点传输，支持大文件、断点续传、发送限速、发送缓冲区设置；默认开启「自动接收」，也可在偏好设置 → 传书中改为「需确认」或「拒收」。接收文件默认保存在程序目录的「接收文件」下，可设置保存目录与按发送人/日期归档。\n\n" +
"【隐私与保密】聊天记录仅保存在本机 data\\chuanshu 与 gege.db 中，不经过云端；「允许好友查看已读状态」默认关闭，保护隐私；支持屏蔽名单、不向好友共享个人资料；广播包可选择加密本机 MAC，避免暴露真实硬件地址。\n\n" +
"【兼容飞秋 / 内网通】默认启用 IPMsg 兼容层（UDP 2425），可与飞秋、内网通等软件互通消息与文件；格格传书自身使用 UDP 2426 发现、TCP 2425 聊天与传输。两台电脑需在同一网段，并在 Windows 防火墙放行 UDP 2426、TCP 2425 与兼容端口 2425。若电脑有多网卡/VPN，可在高级设置中指定网段或手动绑定本机 IP。\n\n" +
"【多人联调提示】同机多开可用于自测（不同 PID 视为不同身份）；真实内网多机使用时，请确认各机处于同一子网、防火墙已放行端口、未被安全软件拦截。\n\n" +
"【新手引导】首次打开传书会弹出一次新手引导：设置昵称、了解灵动岛与传书基本操作；完成或跳过后记为已完成，并在梅花积分中领取「新手引导」+20 分。" },
            new string[] { "4 · 其他组件与个性设置",
"【皮肤】偏好设置 → 格格桌面可切换桌面方格皮肤：生肖、星座、四君子、水彩花卉与自定义背景等；可叠加液态玻璃材质并调节圆角。格格传书有独立换肤：经典 5 套（云白/青柠/雾蓝/樱粉/暖沙）、五行 5 套（金木水火土）、纯色 5 套 + 自选取色；通过 .ggwr 导入的定制皮肤会出现在换肤面板的「定制皮肤」区域。\n\n" +
"【挂件】壁纸挂件可显示在桌面壁纸上，右键可切换皮肤、打开等级规则、隐藏挂件；右上角菜单可恢复已隐藏的项目。\n\n" +
"【格格宝盒 / 格格极磁 / 格格音乐】宝盒提供常用小工具页面；格格极磁是 BT/磁力下载管理，支持添加磁力链接或种子、查看进度、限速与断点续传；下载完成后列表会显示全程平均速率与有效下载总用时（暂停期间不计时），老版本已有记录因缺少计时数据会显示「—」；选中任务点「删除」时，对已落盘的任务会询问：是＝同时删除已下载的文件或 BT 文件夹，否＝仅移除任务记录并保留文件，取消＝不操作；格格音乐支持本地与在线歌词展示，灵动岛音乐页可显示滚动歌词。\n\n" +
"【偏好配置滑条】偏好设置中的滑条（透明度、圆角、音量等）仅调整数值，不自带地图或外部跳转入口；拖动即时预览，松开保存。" },
            new string[] { "5 · 梅花积分、奖励与常见问题",
"【积分怎么来】梅花积分采用一次性里程碑，不做每日签到、不挂机刷分：新手引导 +20；等级里程碑（Lv.2 蔷薇 +20、Lv.4 梨花 +40、Lv.6 杏花 +80、Lv.10 海棠 +160、Lv.14 桂花 +260、Lv.18 荷花 +400、Lv.21 牡丹 +600、Lv.22 梅花 +1000 等，共 11 档）；好友 3/8/15/30 人分别 +30/+80/+150/+300（双向握手 UID 去重）；传书首次发文字 +10、首次发文件/截图 +20、首次建群/加群 +20、累计互发 100 条 +40。全部拿满 3440 分。双旦活动 2026-12-24 ~ 2027-01-03 新达成里程碑 ×1.2。\n\n" +
"【兑换与余额】奖励分 4 类 12 档：A 定制表情包（180/360/600）、B 传书皮肤（120/260/420）、C 身份铭牌（120/240/420）、D 等级加速（60/150/300）。每次任选 1 档，不能组合；扣分后余额保留、不过期。A/B/C 每类每自然年建议限兑 1 批次，每批含 3 次修改；D 可多次兑换、待激活、顺延使用，倍率取最高且封顶 2×。\n\n" +
"【加密定制包 .ggwr】兑换定制类后由作者按排期确认需求并签发 .ggwr；在「关于 > 高级 > 导入加密奖励包…」选择文件导入。奖励包绑定本机安装指纹（uidHash），采用 AES-256-CBC + HMAC-SHA256 校验，拒绝普通 ZIP/JSON/改后缀文件、过期包、非本机包与重复核销。导入后：表情包立即出现在聊天表情面板；皮肤出现在换肤「定制皮肤」；铭牌可在奖励中心佩戴（资料卡与关于页展示）；加速包进入待激活列表，激活后写入独立 bonus.ggdat 账本。\n\n" +
"【默认表情包】十二生肖「十二瑞兽 · 国风雅集」48 枚（12 生肖 × 拜年/比心/加油/晚安）与双旦「雪梅迎春 · 双旦呈祥」8 枚已内置为系统默认表情包，聊天表情面板可直接切换，不占积分、不需要导入。\n\n" +
"【常见问题】1) 等级会因改 settings.ini 变化吗？不会，等级以带签名的 level.ggdat 账本为准；加速包另记 bonus.ggdat，显示为「实际使用 X 天 + 加速 Y 天」。2) 检索不到好友？检查是否同一网段、防火墙放行 UDP 2426/TCP 2425 与兼容 2425、是否开启兼容模式。3) 导入奖励包提示不是本机？每台电脑安装指纹不同，需用本机 uidHash 重新签发。4) 删除灵动岛里的文件会丢吗？不会，只是退回桌面。" }
        };

        string L(string zh, string en) { return AppData.Lang == "en" ? en : zh; }

        public UserManualForm()
        {
            Text = L("格格坞用户手册", "GeGeWu User Manual");
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            ClientSize = new Size(Dpi.S(880), Dpi.S(620));

            Label title = new Label();
            title.Text = L("格格坞用户手册", "GeGeWu User Manual");
            title.Font = new Font("Microsoft YaHei", 14f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.SetBounds(Dpi.S(18), Dpi.S(14), Dpi.S(300), Dpi.S(28));
            Controls.Add(title);

            search = new TextBox();
            search.Font = new Font("Microsoft YaHei", 9.5f);
            search.BackColor = Theme.FieldBg; search.ForeColor = Theme.Text; search.BorderStyle = BorderStyle.FixedSingle;
            search.SetBounds(Dpi.S(360), Dpi.S(14), Dpi.S(340), Dpi.S(28));
            Controls.Add(search);
            hint = new Label();
            hint.Text = L("搜索关键词（如：滑条 / 皮肤 / ggwr / 防火墙）", "Search (e.g. skin / ggwr / firewall)");
            hint.ForeColor = Theme.Hint;
            hint.BackColor = Theme.WindowBg;
            hint.Font = new Font("Microsoft YaHei", 8.5f);
            hint.SetBounds(Dpi.S(366), Dpi.S(18), Dpi.S(320), Dpi.S(20));
            hint.Click += delegate { search.Focus(); };
            Controls.Add(hint);
            hint.BringToFront();
            search.TextChanged += delegate
            {
                hint.Visible = search.Text.Length == 0;
                Render();
            };
            search.GotFocus += delegate { hint.Visible = search.Text.Length == 0; };

            nav = new ListBox();
            nav.BorderStyle = System.Windows.Forms.BorderStyle.None;
            nav.BackColor = Theme.FieldBg; nav.ForeColor = Theme.Text;
            nav.Font = new Font("Microsoft YaHei", 9.5f);
            nav.SetBounds(Dpi.S(18), Dpi.S(56), Dpi.S(190), ClientSize.Height - Dpi.S(112));
            nav.Items.Add(L("全部章节", "All chapters"));
            foreach (string[] c in Chapters) nav.Items.Add(AppData.Lang == "en" ? "Chapter " + c[0].Substring(0, 1) : c[0]);
            nav.SelectedIndex = 1;
            nav.SelectedIndexChanged += delegate { Render(); };
            Controls.Add(nav);

            view = new TextBox();
            view.Multiline = true;
            view.ReadOnly = true;
            view.ScrollBars = ScrollBars.Vertical;
            view.BorderStyle = System.Windows.Forms.BorderStyle.None;
            view.BackColor = Theme.FieldBg; view.ForeColor = Theme.Text;
            view.Font = new Font("Microsoft YaHei", 10f);
            view.SetBounds(Dpi.S(220), Dpi.S(56), ClientSize.Width - Dpi.S(240), ClientSize.Height - Dpi.S(112));
            Controls.Add(view);

            Button close = Ui.ModernButton(L("关闭", "Close"), true);
            close.SetBounds(ClientSize.Width - Dpi.S(108), ClientSize.Height - Dpi.S(42), Dpi.S(90), Dpi.S(30));
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close;
            Load += delegate { Render(); };
        }

        void Render()
        {
            string q = (search.Text ?? "").Trim();
            StringBuilder sb = new StringBuilder();
            if (q.Length > 0)
            {
                sb.AppendLine(L("搜索：", "Search: ") + q);
                sb.AppendLine();
                int hits = 0;
                foreach (string[] c in Chapters)
                {
                    foreach (string para in c[1].Split(new string[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (para.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                        hits++;
                        sb.AppendLine("【" + c[0] + "】");
                        sb.AppendLine(para);
                        sb.AppendLine();
                    }
                }
                if (hits == 0) sb.Append(L("没有找到匹配的内容，换个关键词试试。", "No matches found."));
            }
            else if (nav.SelectedIndex <= 0)
            {
                foreach (string[] c in Chapters) { sb.AppendLine(c[0]); sb.AppendLine(); sb.AppendLine(c[1].Replace("\n\n", "\r\n\r\n")); sb.AppendLine(); sb.AppendLine("────────────────────────"); sb.AppendLine(); }
            }
            else
            {
                int i = nav.SelectedIndex - 1;
                if (i >= 0 && i < Chapters.Length) { sb.AppendLine(Chapters[i][0]); sb.AppendLine(); sb.AppendLine(Chapters[i][1].Replace("\n\n", "\r\n\r\n")); }
            }
            view.Text = sb.ToString();
            view.Select(0, 0);
        }
    }
}