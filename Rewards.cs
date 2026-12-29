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

        // 奖励中心按当前积分显示每类「最高可兑档位」；低于最低档时回退显示最低档（用于提示还差多少分）
        public static RewardTier BestTierForPoints(string cat)
        {
            EnsureLoaded();
            RewardTier best = null, lowest = null;
            foreach (RewardTier t in Tiers)
            {
                if (t.Cat != cat) continue;
                if (lowest == null || t.Points < lowest.Points) lowest = t;
                if (balance >= t.Points && (best == null || t.Points > best.Points)) best = t;
            }
            return best ?? lowest;
        }

        // 导入 .ggwr 奖励包时自动兑换：先检查年度额度与积分，失败返回原因且不改账本
        public static string ImportRedeemBlockReason(RewardTier t, out string code)
        {
            EnsureLoaded();
            code = "";
            bool en = AppData.Lang == "en";
            if (t == null)
            {
                code = "format";
                return en ? "Invalid reward tier." : "奖励档位无效。";
            }
            if ((t.Cat == "A" || t.Cat == "B" || t.Cat == "C") && IsCustomQuotaUsed(t.Cat))
            {
                code = "quota";
                return en ? "The " + t.Cat + " category has already been redeemed this calendar year." : "该类别本自然年已兑换过 1 批次名额，无法再次导入兑换。";
            }
            if (balance < t.Points)
            {
                code = "points";
                int lack = t.Points - balance;
                return (en ? "Not enough points: " : "积分不足：") + t.Id + "「" + t.Name + "」" + (en ? " needs " : "需 ") + t.Points
                    + (en ? " pts, current balance " : " 分，当前 ") + balance + (en ? " pts, short " : " 分，还差 ") + lack
                    + (en ? " pts. Package was not applied and no points were deducted." : " 分。奖励包未生效、未扣分。");
            }
            return "";
        }

        public static void ApplyImportRedemption(RewardTier t)
        {
            EnsureLoaded();
            if (t == null) return;
            balance -= t.Points;
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            redemptions.Add(t.Id + "|" + t.Id + "|" + today + "|imported");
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

        // 仅供探针截图：清空内存中的年度兑换标记（不落盘），便于展示 4 类最高可兑档
        public static void ProbeClearRedemptions()
        {
            EnsureLoaded();
            redemptions.Clear();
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

        static string ExpectedCat(string type)
        {
            if (type == "sticker_pack") return "A";
            if (type == "skin") return "B";
            if (type == "nameplate") return "C";
            if (type == "boost") return "D";
            return "";
        }

        // 奖励包携带 tier（A1–A3 / B1–B3 / C1–C3 / D1–D3）；旧版 A/B/C 包缺少 tier 时按该大类最低档兜底
        static RewardTier ResolveTier(string type, Dictionary<string, string> p)
        {
            string cat = ExpectedCat(type);
            if (cat.Length == 0) return null;
            string tierId = "";
            p.TryGetValue("tier", out tierId);
            tierId = (tierId ?? "").Trim().ToUpperInvariant();
            if (tierId.Length > 0)
            {
                RewardTier t = Rewards.FindTier(tierId);
                if (t == null || t.Cat != cat) return null;
                return t;
            }
            if (cat == "D") return null;
            RewardTier low = null;
            foreach (RewardTier x in Rewards.Tiers)
                if (x.Cat == cat && (low == null || x.Points < low.Points)) low = x;
            return low;
        }

        static string DoneMessage(string zh, string en, RewardTier tier)
        {
            if (AppData.Lang == "en")
                return en + " Redeemed " + tier.Id + " automatically (-" + tier.Points + " pts), " + Rewards.Points + " pts left.";
            return zh + "已自动兑换 " + tier.Id + "，扣除 " + tier.Points + " 分，剩余 " + Rewards.Points + " 分。";
        }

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
                RewardTier cost = ResolveTier(h.Type, p);
                if (cost == null)
                    return Fail("format", Msg("奖励包档位无效或与类型不匹配（表情包 A1–A3 / 皮肤 B1–B3 / 铭牌 C1–C3 / 加速 D1–D3）。", "Invalid or mismatched reward tier."));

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
                    string blockCode; string blockMsg = Rewards.ImportRedeemBlockReason(cost, out blockCode);
                    if (blockMsg.Length > 0) return Fail(blockCode, blockMsg);
                    RewardRecord rec = new RewardRecord();
                    rec.Id = SafeId(h.RewardId); rec.Type = "sticker_pack"; rec.Name = name; rec.Count = count;
                    rec.Slot = slot; rec.Date = today; rec.State = "owned";
                    string dir = Path.Combine(Rewards.PacksDir, rec.Id);
                    Directory.CreateDirectory(dir);
                    for (int i = 0; i < imgs.Count; i++) File.WriteAllBytes(Path.Combine(dir, i.ToString() + ".png"), imgs[i]);
                    Rewards.AddRecord(rec);
                    Rewards.MarkNonce(nonceKey);
                    Rewards.ApplyImportRedemption(cost);
                    Rewards.Save();
                    return new RewardPackResult { Ok = true, Code = "ok", Message = DoneMessage(Msg("已导入表情包「" + name + "」，在聊天表情面板即可使用。", ""), "Sticker pack imported: " + name + ".", cost) };
                }
                if (h.Type == "skin")
                {
                    string color = "";
                    if (!p.TryGetValue("color", out color)) return Fail("format", Msg("皮肤缺少主色。", "Skin color missing."));
                    Color c;
                    if (!TryColor(color, out c)) return Fail("format", Msg("皮肤颜色格式无效。", "Invalid skin color."));
                    string blockCode; string blockMsg = Rewards.ImportRedeemBlockReason(cost, out blockCode);
                    if (blockMsg.Length > 0) return Fail(blockCode, blockMsg);
                    RewardRecord rec = new RewardRecord();
                    rec.Id = SafeId(h.RewardId); rec.Type = "skin"; rec.Name = name; rec.Color = c.R + "," + c.G + "," + c.B;
                    rec.Date = today; rec.State = "owned";
                    Rewards.AddRecord(rec);
                    Rewards.MarkNonce(nonceKey);
                    Rewards.ApplyImportRedemption(cost);
                    Rewards.Save();
                    return new RewardPackResult { Ok = true, Code = "ok", Message = DoneMessage(Msg("已导入传书皮肤「" + name + "」，可在换肤列表或奖励中心应用。", ""), "Chat skin imported: " + name + ".", cost) };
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
                    string blockCode; string blockMsg = Rewards.ImportRedeemBlockReason(cost, out blockCode);
                    if (blockMsg.Length > 0) return Fail(blockCode, blockMsg);
                    RewardRecord rec = new RewardRecord();
                    rec.Id = SafeId(h.RewardId); rec.Type = "nameplate"; rec.Name = name; rec.Text = text; rec.Color = color;
                    rec.Date = today; rec.State = "owned";
                    Rewards.AddRecord(rec);
                    Rewards.MarkNonce(nonceKey);
                    Rewards.ApplyImportRedemption(cost);
                    Rewards.Save();
                    return new RewardPackResult { Ok = true, Code = "ok", Message = DoneMessage(Msg("已导入身份铭牌「" + text + "」，在奖励中心可佩戴。", ""), "Nameplate imported: " + text + ".", cost) };
                }
                if (h.Type == "boost")
                {
                    if (cost.Cat != "D") return Fail("format", Msg("加速包档位无效。", "Invalid boost tier."));
                    string blockCode; string blockMsg = Rewards.ImportRedeemBlockReason(cost, out blockCode);
                    if (blockMsg.Length > 0) return Fail(blockCode, blockMsg);
                    RewardRecord rec = new RewardRecord();
                    rec.Id = SafeId(h.RewardId); rec.Type = "boost"; rec.Name = name; rec.Text = cost.Id; rec.Date = today; rec.State = "pending";
                    Rewards.AddRecord(rec);
                    Rewards.MarkNonce(nonceKey);
                    Rewards.ApplyImportRedemption(cost);
                    Rewards.Save();
                    return new RewardPackResult { Ok = true, Code = "ok", Message = DoneMessage(Msg("已导入等级加速包「" + cost.Name + "」，请到奖励中心手动激活。", ""), "Boost imported: " + cost.Name + "; activate it in the Reward Center.", cost) };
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
    // 奖励中心滚动视口：可聚焦（滚轮始终作用于本窗口），关闭系统 AutoScroll，不出现白底滚动条
    class RewardViewport : Panel
    {
        public RewardViewport()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            TabStop = false;
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); }
    }

    public class RewardsForm : Form
    {
        RewardViewport viewport;
        Panel body;
        ThinScrollBar vScroll;
        Label pointsLab;
        Label subLab;
        int y;
        int scrollY;
        int contentHeight;
        bool syncingScroll;

        string L(string zh, string en) { return AppData.Lang == "en" ? en : zh; }

        public int ScrollOffset { get { return scrollY; } }
        public int MaxScroll { get { return viewport == null ? 0 : Math.Max(0, contentHeight - viewport.ClientSize.Height); } }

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

            viewport = new RewardViewport();
            viewport.AutoScroll = false;
            viewport.BackColor = Theme.WindowBg;
            viewport.MouseWheel += OnRewardWheel;
            Controls.Add(viewport);

            vScroll = new ThinScrollBar();
            vScroll.BackColor = Theme.WindowBg;
            vScroll.Visible = false;
            vScroll.ValueChanged += delegate
            {
                if (syncingScroll) return;
                scrollY = vScroll.Value;
                ApplyScroll();
            };
            Controls.Add(vScroll);
            vScroll.BringToFront();
            LayoutViewport();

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
                scrollY = 0;
                ApplyScroll();
                try { viewport.Focus(); } catch { }
                SyncScroll();
            };
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutViewport();
            SyncScroll();
        }

        void LayoutViewport()
        {
            if (viewport == null) return;
            viewport.SetBounds(Dpi.S(14), Dpi.S(74), Math.Max(0, ClientSize.Width - Dpi.S(46)), Math.Max(0, ClientSize.Height - Dpi.S(126)));
            if (vScroll != null)
            {
                vScroll.SetBounds(ClientSize.Width - Dpi.S(26), Dpi.S(74), Dpi.S(12), Math.Max(0, ClientSize.Height - Dpi.S(126)));
                vScroll.BackColor = Theme.WindowBg;
            }
        }

        void ApplyScroll()
        {
            if (body != null) body.Location = new Point(0, -scrollY);
        }

        void OnRewardWheel(object s, MouseEventArgs e)
        {
            if (e.Delta == 0 || viewport == null) return;
            int steps = e.Delta / 120;
            if (steps == 0) steps = e.Delta > 0 ? 1 : -1;
            ScrollBy(-steps * Dpi.S(56));
        }

        public void ScrollBy(int delta)
        {
            int v = Math.Max(0, Math.Min(MaxScroll, scrollY + delta));
            if (v == scrollY) return;
            scrollY = v;
            syncingScroll = true;
            if (vScroll != null) vScroll.Value = scrollY;
            syncingScroll = false;
            ApplyScroll();
        }

        void SyncScroll()
        {
            if (viewport == null || vScroll == null) return;
            int viewH = Math.Max(1, viewport.ClientSize.Height);
            int max = Math.Max(0, contentHeight - viewH);
            if (scrollY > max) scrollY = max;
            if (scrollY < 0) scrollY = 0;
            ApplyScroll();
            if (max <= 0)
            {
                vScroll.Visible = false;
                return;
            }
            LayoutViewport();
            syncingScroll = true;
            vScroll.Minimum = 0;
            vScroll.LargeChange = viewH;
            vScroll.Maximum = Math.Max(0, contentHeight - 1);
            vScroll.SetValueSilent(scrollY);
            syncingScroll = false;
            if (!vScroll.Visible)
            {
                vScroll.Visible = true;
                vScroll.BringToFront();
            }
            vScroll.Invalidate();
        }

        void HookWheel(Control c)
        {
            if (c == null) return;
            c.MouseWheel += OnRewardWheel;
            foreach (Control cc in c.Controls) HookWheel(cc);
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
            scrollY = 0;
            viewport.Controls.Clear();
            body = new Panel();
            body.AutoSize = false;
            body.BackColor = Theme.WindowBg;
            body.Width = Math.Max(Dpi.S(200), viewport.ClientSize.Width - Dpi.S(2));
            viewport.Controls.Add(body);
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

            Section(L("二、四类奖励兑换规则（A / B / C / D 每次选 1 类，仅显示积分最高可兑档位）", "2. Redemption rules (pick 1 of A/B/C/D; only the best affordable tier is shown)"));
            Note(L("本页仅作规则说明，不提供在线即时兑换。选好大类后请联系作者，由作者按当前匹配档位签发对应 .ggwr 加密奖励包；在「关于 > 高级 > 导入加密奖励包…」导入时默认自动兑换并扣除积分。若积分不足，导入会直接失败并提示原因，不扣分、不生效。",
                "This page explains the rules only; there is no instant redemption here. Pick one category and contact the author for a matching .ggwr package. Importing it (About > Advanced > Import encrypted reward pack…) redeems automatically and deducts points; if points are insufficient, import fails with the reason and nothing is deducted."));
            string[] cats = { "A", "B", "C", "D" };
            foreach (string cat in cats) AddCategoryCard(cat);
            Note(L("额度说明：A/B/C 每类每自然年限兑 1 批次，互不占用；D 类不限次数，导入后到本页手动激活并顺延使用。每类只展示按当前积分匹配的最高档，不再逐档罗列；积分不足时展示最低档及所差分数。",
                "Quota: one batch per category per calendar year for A/B/C; D is repeatable. Only the highest affordable tier per category is shown; if points are insufficient, the lowest tier and shortfall are shown."));

            Section(L("三、我的奖励包 / 加速包 / 铭牌", "3. My reward packs / boosts / nameplates"));
            bool any = false;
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
                Note(L("暂无已导入的奖励包。系统默认表情包「十二瑞兽 · 国风雅集」48 枚与「雪梅迎春 · 双旦呈祥」8 枚已随客户端内置，在聊天表情面板直接切换即可，不占积分。",
                    "No imported reward packs yet. The built-in packs 'Zodiac Beasts' (48) and 'Snow Plum · Festive' (8) are available in the chat emoji picker for free."));

            contentHeight = y + Dpi.S(12);
            body.Height = contentHeight;
            body.Location = new Point(0, -scrollY);
            HookWheel(body);
            SyncScroll();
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

        void AddCategoryCard(string cat)
        {
            string catTitle, catBrief;
            if (cat == "A")
            {
                catTitle = L("A  定制传书表情包", "A  Custom sticker packs");
                catBrief = L("1 批 = 12 枚动态 + 静帧，含 3 次修改", "1 batch = 12 dynamic + stills, 3 revisions");
            }
            else if (cat == "B")
            {
                catTitle = L("B  传书皮肤", "B  Chat skins");
                catBrief = L("1 批 = 1 套，含 3 次修改", "1 batch = 1 set, 3 revisions");
            }
            else if (cat == "C")
            {
                catTitle = L("C  身份铭牌", "C  Nameplates");
                catBrief = L("1 批 = 1 个，含 3 次修改", "1 batch = 1 item, 3 revisions");
            }
            else
            {
                catTitle = L("D  等级加速包", "D  Level boost packs");
                catBrief = L("可多次兑换、手动激活、顺延使用，倍率封顶 2×", "repeatable, manual activation, up to 2×");
            }
            RewardTier t = Rewards.BestTierForPoints(cat);
            if (t == null) return;
            bool quota = cat != "D" && Rewards.IsCustomQuotaUsed(cat);
            bool affordable = Rewards.Points >= t.Points;
            bool active = affordable && !quota;

            Panel p = new Panel();
            p.BackColor = Theme.RowBg;
            p.SetBounds(Dpi.S(6), y, body.Width - Dpi.S(18), Dpi.S(84));
            body.Controls.Add(p);

            Label nm = new Label();
            nm.Text = catTitle;
            nm.Font = new Font("Microsoft YaHei", 9.4f, FontStyle.Bold);
            nm.ForeColor = Theme.Text; nm.AutoSize = false; nm.AutoEllipsis = true;
            nm.SetBounds(Dpi.S(12), Dpi.S(5), p.Width - Dpi.S(120), Dpi.S(24));
            p.Controls.Add(nm);

            Label badge = new Label();
            badge.Text = t.Id;
            badge.Font = new Font("Microsoft YaHei", 13f, FontStyle.Bold);
            badge.ForeColor = active ? Theme.Accent : Theme.Hint;
            badge.TextAlign = ContentAlignment.MiddleRight;
            badge.AutoSize = false;
            badge.SetBounds(p.Width - Dpi.S(100), Dpi.S(3), Dpi.S(86), Dpi.S(26));
            p.Controls.Add(badge);

            Label st = new Label();
            if (quota)
                st.Text = L("本年度该类别已兑换，明年再来或选择其他类别", "Already redeemed this year; pick another category");
            else if (affordable)
                st.Text = L("当前最高可兑：", "Best fit: ") + t.Id + " " + t.Name + " · " + t.Points + L(" 分", " pts");
            else
                st.Text = L("积分不足：最低档 ", "Not enough: min ") + t.Id + " " + t.Name + " · " + t.Points + L(" 分（还差 ", " pts (short ") + (t.Points - Rewards.Points) + L(" 分）", " pts)");
            st.Font = new Font("Microsoft YaHei", 8.8f, FontStyle.Bold);
            st.ForeColor = active ? Theme.Accent : Theme.Hint;
            st.AutoSize = false; st.AutoEllipsis = true;
            st.SetBounds(Dpi.S(12), Dpi.S(31), p.Width - Dpi.S(24), Dpi.S(22));
            p.Controls.Add(st);

            Label ds = new Label();
            ds.Text = catBrief + " · " + t.Desc;
            ds.Font = new Font("Microsoft YaHei", 8f);
            ds.ForeColor = Theme.Hint; ds.AutoSize = false; ds.AutoEllipsis = true;
            ds.SetBounds(Dpi.S(12), Dpi.S(55), p.Width - Dpi.S(24), Dpi.S(22));
            p.Controls.Add(ds);
            y += Dpi.S(90);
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


// 内置离线用户手册：左章节 + 右侧图文步骤卡片（自绘细滑条，无系统默认滚动条底色）
    public class ManualItem
    {
        public string Title, Body, Art, Keywords, Chapter;
        public ManualItem(string title, string body, string art, string keywords)
        { Title = title; Body = body; Art = art; Keywords = keywords; Chapter = ""; }
    }

    public class ManualChapter
    {
        public string Title, Subtitle;
        public List<ManualItem> Items = new List<ManualItem>();
        public ManualChapter(string title, string subtitle) { Title = title; Subtitle = subtitle; }
        public ManualChapter Add(string title, string body, string art, string keywords)
        {
            ManualItem it = new ManualItem(title, body, art, keywords);
            it.Chapter = Title;
            Items.Add(it);
            return this;
        }
    }

    public class UserManualForm : Form
    {
        ManualNav nav;
        ManualCanvas canvas;
        Panel searchWrap;
        TextBox search;
        Label hint;
        bool searchFocused;
        List<ManualChapter> chapters = new List<ManualChapter>();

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
            ClientSize = new Size(Dpi.S(1040), Dpi.S(700));
            BuildChapters();

            Label title = new Label();
            title.Text = L("格格坞用户手册", "GeGeWu User Manual");
            title.Font = new Font("Microsoft YaHei", 15f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.BackColor = Color.Transparent;
            title.SetBounds(Dpi.S(24), Dpi.S(12), Dpi.S(420), Dpi.S(34));
            Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = L("图文步骤 · 少读字，跟着做就行", "Visual steps · learn by doing");
            subtitle.Font = new Font("Microsoft YaHei", 9f);
            subtitle.ForeColor = Theme.Hint;
            subtitle.BackColor = Color.Transparent;
            subtitle.SetBounds(Dpi.S(26), Dpi.S(44), Dpi.S(420), Dpi.S(20));
            Controls.Add(subtitle);

            // 搜索框：主题底 + 细描边，聚焦时琥珀色高亮
            searchWrap = new Panel();
            searchWrap.BackColor = Theme.FieldBg;
            searchWrap.Cursor = Cursors.IBeam;
            searchWrap.SetBounds(ClientSize.Width - Dpi.S(354), Dpi.S(20), Dpi.S(330), Dpi.S(34));
            searchWrap.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen p = new Pen(searchFocused ? Theme.Accent : Theme.Border, 1f))
                    g.DrawRectangle(p, 0, 0, searchWrap.Width - 1, searchWrap.Height - 1);
                float cx = Dpi.S(15), cy = searchWrap.Height / 2f, rr = Dpi.S(5);
                using (Pen p = new Pen(searchFocused ? Theme.Accent : Theme.Hint, 1.6f))
                {
                    g.DrawEllipse(p, cx - rr, cy - rr, rr * 2, rr * 2);
                    g.DrawLine(p, cx + rr * 0.7f, cy + rr * 0.7f, cx + rr + Dpi.S(3), cy + rr + Dpi.S(3));
                }
            };
            searchWrap.Click += delegate { search.Visible = true; search.Focus(); UpdateSearchHint(); };
            Controls.Add(searchWrap);

            search = new TextBox();
            search.Font = new Font("Microsoft YaHei", 9.5f);
            search.BackColor = Theme.FieldBg; search.ForeColor = Theme.Text; search.BorderStyle = BorderStyle.None;
            search.SetBounds(Dpi.S(30), Dpi.S(7), searchWrap.Width - Dpi.S(40), Dpi.S(20));
            searchWrap.Controls.Add(search);

            hint = new Label();
            hint.Text = L("搜索关键词（如：皮肤 / ggwr / 防火墙）", "Search (e.g. skin / ggwr / firewall)");
            hint.ForeColor = Theme.Placeholder;
            hint.BackColor = Theme.FieldBg;
            hint.Font = new Font("Microsoft YaHei", 9.5f);
            hint.SetBounds(Dpi.S(30), Dpi.S(7), searchWrap.Width - Dpi.S(40), Dpi.S(20));
            hint.Cursor = Cursors.IBeam;
            hint.Click += delegate { search.Visible = true; search.Focus(); UpdateSearchHint(); };
            searchWrap.Controls.Add(hint);
            hint.BringToFront();
            search.Visible = false;
            search.GotFocus += delegate { searchFocused = true; searchWrap.Invalidate(); UpdateSearchHint(); };
            search.LostFocus += delegate { searchFocused = false; searchWrap.Invalidate(); UpdateSearchHint(); };
            search.TextChanged += delegate
            {
                UpdateSearchHint();
                // 搜索命中全部章节，左侧目录同步高亮「全部章节」，避免仍停在旧章节造成结果范围误解
                if (search.Text.Trim().Length > 0 && nav != null && nav.SelectedIndex != 0)
                    nav.SelectedIndex = 0;
                else
                    Render();
            };

            int bodyTop = Dpi.S(74);
            int bodyH = ClientSize.Height - Dpi.S(128);
            nav = new ManualNav();
            List<string> navItems = new List<string>();
            navItems.Add(L("全部章节", "All chapters"));
            foreach (ManualChapter c in chapters) navItems.Add(c.Title);
            nav.SetItems(navItems);
            int navX = Dpi.S(22), navW = Dpi.S(172), navGap = Dpi.S(14);
            int navH = Math.Min(bodyH, Dpi.S(44 + navItems.Count * 50 + 86));
            nav.SetBounds(navX, bodyTop, navW, navH);
            Controls.Add(nav);

            canvas = new ManualCanvas();
            canvas.SetBounds(navX + navW + navGap, bodyTop, ClientSize.Width - (navX + navW + navGap) - navX, bodyH);
            Controls.Add(canvas);

            nav.SelectionChanged += delegate { Render(); };
            nav.SelectedIndex = 1;

            Label foot = new Label();
            foot.Text = L("左侧选章节 · 顶部搜关键词 · 滚轮或右侧细滑条滚动", "Pick a chapter on the left · search on top · scroll with wheel or thin bar");
            foot.ForeColor = Theme.Hint;
            foot.BackColor = Color.Transparent;
            foot.Font = new Font("Microsoft YaHei", 8.5f);
            foot.SetBounds(Dpi.S(26), ClientSize.Height - Dpi.S(42), Dpi.S(600), Dpi.S(20));
            Controls.Add(foot);

            Button close = Ui.ModernButton(L("关闭", "Close"), true);
            close.SetBounds(ClientSize.Width - Dpi.S(112), ClientSize.Height - Dpi.S(44), Dpi.S(90), Dpi.S(32));
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close;
            Load += delegate { Render(); };
            Shown += delegate { ActiveControl = null; UpdateSearchHint(); };
        }

        void UpdateSearchHint()
        {
            if (hint == null || search == null) return;
            bool showHint = search.TextLength == 0 && !search.Focused;
            if (showHint)
            {
                search.Visible = false;
                hint.Visible = true;
                hint.BringToFront();
            }
            else
            {
                hint.Visible = false;
                search.Visible = true;
            }
        }

        void BuildChapters()
        {
            chapters.Add(new ManualChapter("1 · 3 分钟上手", "从安装到页签、筛选、搜索和增删")
                .Add("首次启动", "桌面图标自动收进顶部「灵动岛」，桌面更清爽；单击展开，移开自动收起。", "island", "首次启动 安装 桌面 灵动岛 置顶 图钉 收起")
                .Add("默认文档页签", "默认只有「文档」一个页签，收纳桌面文件、文件夹与各类文档；默认页签不可删除。", "tabs", "文档 标签 页签 默认 删除 安装包")
                .Add("自定义页签", "其他页签都由你新建，可重命名、删除、调整顺序；想怎么分就怎么分。", "tabsAdd", "自定义 页签 标签 重命名 删除 排序 新建")
                .Add("类型筛选", "文档页顶部 7 个小图标：全部 / 文件夹 / 文档 / 图片 / 视频 / 音频 / 压缩包，一键筛。", "filter", "筛选 类型 图标 文件夹 文档 图片 视频 音频 压缩包 7")
                .Add("格格搜索", "点搜索框或按 Ctrl+Alt+S 呼出；支持 Tab / Shift+Tab 与 ← → ↑ ↓ 循环翻页。", "search", "搜索 格格搜索 快捷键 Ctrl+Alt+S 翻页 Tab 方向键 循环")
                .Add("程序页签", "程序独立成页；右侧竖排「+」「-」：「+」批量添加多个 exe，「-」勾选批量移除。", "programs", "程序 页签 + - 批量 添加 删除 exe 图标")
                .Add("退回桌面", "从灵动岛移除程序、文件夹或文件，只是退回桌面显示，不会删除硬盘里的文件。", "returnDesktop", "删除 移除 退回桌面 文件 文件夹 程序 不删除 物理")
                .Add("右键与刷新", "右键灵动岛可显隐组件、进偏好设置；页签右键可改名/删除，或一键刷新重新收桌面图标。", "refresh", "右键 刷新 偏好设置 隐藏 显示 重命名 删除 组件"));

            chapters.Add(new ManualChapter("2 · 灵动岛技巧", "消息、天气、提醒、分页与个人形象")
                .Add("双色胶囊", "收起态 168×38：左段看天气，右段聚合提醒 / 消息 / 时间；支持格格提醒、微信、钉钉、飞书、QQ、企业微信、格格传书等来源。单击展开 720 宽面板，图钉保持。", "messages", "双色 胶囊 形态 168 38 720 天气 消息 来源 微信 钉钉 飞书 QQ 企业微信 格格传书 聚合 图钉 展开")
                .Add("胶囊配色与避让", "被窗口挡住会优先自动避让到附近空位；若整屏都被窗口占满，则保持在停靠位置可见，不再缩成细线隐藏。8 套双色配色（曜石黑·暖橙 / 珍珠白 / 樱花粉 / 薄荷绿 / 天青蓝 / 琥珀橙 / 星空紫 / 可可棕）右键切换，大小支持 80% / 100% / 140%。", "palette", "胶囊 配色 8 套 曜石黑 珍珠白 樱花粉 薄荷绿 天青蓝 琥珀橙 星空紫 可可棕 可见 避让 尺寸 80 100 140")
                .Add("消息角标", "在偏好设置 → 通用调整来源与顺序；角标可切数字（1–9，超过显示 9+）或圆点。", "badge", "角标 数字 圆点 9+ 消息 顺序 通用 偏好设置 未读")
                .Add("天气与着装", "天气页显示温度、空气质量、紫外线，并给出图形化穿搭建议；内网模式自动停用外网天气。", "weather", "天气 温度 空气质量 紫外线 着装 穿搭 内网 停用")
                .Add("分页与滑条", "页面切换采用右侧竖列分页，不占正文；滑条只负责切换，去掉地图入口避免误触。", "pages", "分页 滑条 竖列 地图 误触 切换 页面 天气 待办")
                .Add("格格提醒", "日历 + 待办双视图，可建一次性或重复提醒；到点通过桌面通知与灵动岛角标提示。", "reminders", "提醒 日历 待办 重复 通知 角标 新建 一次性")
                .Add("音乐歌词", "格格音乐支持本地与在线歌词；播放时灵动岛音乐页会滚动显示歌词。", "music", "音乐 歌词 灵动岛 本地 在线 播放 滚动")
                .Add("个人形象", "传书个人形象只能选内置四季男女立绘（春/夏/秋/冬），不允许自定义上传；头像可另换。", "person", "个人形象 四季 立绘 春 夏 秋 冬 头像 自定义 上传")
                .Add("QQ 与企业微信", "QQ 读取会话列表未读角标，企业微信读取左侧消息角标，聚合到灵动岛角标。", "qq", "QQ 企业微信 未读 消息 角标 扫描 角标 聚合"));

            chapters.Add(new ManualChapter("3 · 格格传书技巧", "内网聊天、大文件、隐私与兼容")
                .Add("局域网直连", "同一局域网自动发现好友；文字、表情、截图、文件、文件夹、群聊、抖一抖都点对点直连。", "chuanshu", "局域网 传书 好友 聊天 表情 截图 文件 文件夹 群聊 抖一抖 点对点 内网 服务器")
                .Add("大文件续传", "支持大文件与断点续传，可设发送限速和缓冲区；接收可选自动接收 / 需确认 / 拒收。", "bigfile", "大文件 断点续传 限速 缓冲区 自动接收 需确认 拒收 传输")
                .Add("接收目录", "收到的文件默认放在程序目录「接收文件」，可改保存位置，并按发送人 / 日期归档。", "folder", "接收文件 保存目录 归档 发送人 日期 文件夹 默认")
                .Add("隐私聊天", "聊天记录只存本机，不上云；已读状态默认关闭，可设屏蔽名单、不共享资料、加密 MAC。", "privacy", "隐私 聊天记录 本地 已读 屏蔽 黑名单 MAC 加密 不共享 个人资料 云端 gege.db chuanshu")
                .Add("兼容飞秋 / 内网通", "内置 IPMsg 兼容层，与飞秋、内网通互通消息和文件；本机用 UDP 2426 发现、TCP 2425 传输。", "compat", "兼容 飞秋 内网通 IPMsg UDP 2426 TCP 2425 互通 消息 文件")
                .Add("防火墙与多网卡", "多机使用请放行 UDP 2426、TCP 2425 与兼容端口 2425；多网卡或 VPN 可指定网段/绑定 IP。", "lan", "防火墙 端口 多网卡 VPN 网段 IP 同网段 多机 安全软件 2425 2426")
                .Add("多机联调检查", "同机多开可自测；真机多机先确认同子网、端口放行、未被安全软件拦截，再互发消息和文件。", "lanCheck", "联调 自测 多开 多机 同子网 安全软件 测试 验证")
                .Add("新手引导", "首次打开传书弹出一次引导：设昵称、认识灵动岛与传书；完成或跳过后可领 +20 梅花积分。", "guide", "新手 引导 昵称 积分 +20 20 首次 跳过"));

            chapters.Add(new ManualChapter("4 · 组件与个性设置", "皮肤、挂件、极磁与偏好")
                .Add("桌面皮肤", "偏好设置 → 格格桌面可切生肖、星座、四君子、水彩花卉或自定义背景；还能叠加液态玻璃和圆角。", "skin", "皮肤 桌面 方格 生肖 星座 四君子 水彩 花卉 自定义 背景 玻璃 圆角")
                .Add("传书换肤", "经典 5 套、五行 5 套、纯色 5 套 + 自选取色；.ggwr 定制皮肤会出现在「定制皮肤」。", "palette", "换肤 皮肤 经典 五行 纯色 自选 ggwr 定制皮肤 云白 青柠 雾蓝 樱粉 暖沙 金木水火土")
                .Add("壁纸挂件", "挂件可贴在桌面壁纸；右键切换皮肤、打开等级规则或隐藏，右上菜单可恢复隐藏项。", "widget", "挂件 壁纸 桌面 右键 等级规则 隐藏 恢复 菜单")
                .Add("格格极磁", "添加磁力 / 种子下载，支持限速与断点续传；完成后显示全程平均速率与有效用时（暂停不计时）。", "magnet", "极磁 磁力 种子 BT 下载 平均速率 均速 用时 限速 断点续传 暂停")
                .Add("极磁清理", "选中已下载任务点删除会询问：是＝同时删文件和任务，否＝只移任务留文件，取消＝不动。", "trash", "极磁 删除 文件 文件夹 任务 清理 是 否 取消 下载完成")
                .Add("宝盒与音乐", "宝盒放常用小工具；音乐支持歌词与灵动岛滚动歌词；偏好里的滑条只调数值，不带地图跳转。", "box", "宝盒 音乐 小工具 歌词 偏好 滑条 地图 数值 跳转"));

            chapters.Add(new ManualChapter("5 · 梅花积分与奖励", "积分、兑换、加密包与常见问题")
                .Add("积分怎么来", "一次性里程碑，不签到不挂机：新手引导 +20，等级、好友数、传书互动都能加分，拿满 3440。", "points", "积分 梅花积分 里程碑 签到 挂机 3440 新手 +20 等级 好友 传书 互动")
                .Add("双旦加成", "2026-12-24 至 2027-01-03 新达成里程碑 ×1.2；奖励积分余额保留、不过期。", "bonus", "双旦 2026 2027 1.2 加成 余额 过期 积分")
                .Add("奖励中心", "四类 A 表情包、B 皮肤、C 铭牌、D 等级加速，每次选 1 类；页面仅作规则说明，按当前积分只显示每类最高可兑档，不能在线即时兑换。", "redeem", "奖励中心 兑换 规则 4类 表情包 皮肤 铭牌 等级加速 A B C D 余额 最高档 4选1")
                .Add("加速规则", "D 类可多次兑换、待激活、顺延使用；倍率取最高且封顶 2×，另记 bonus.ggdat 账本。", "boost", "加速 倍率 2x 2× 封顶 顺延 激活 bonus.ggdat 等级 待激活")
                .Add("加密奖励包 .ggwr", "联系作者拿对应档位的 .ggwr 包，关于 → 高级导入；导入时自动扣分兑换并生效，积分不足会失败并提示原因、不扣分。", "ggwr", "ggwr 加密 奖励包 导入 高级 关于 自动兑换 扣分 积分不足 档位 uidHash AES HMAC 256 CBC SHA 指纹")
                .Add("奖励包安全规则", "拒绝改后缀、普通 ZIP/JSON、过期、非本机、档位不匹配和重复核销；导入后表情/皮肤/铭牌立即生效。", "shield", "ggwr 安全 ZIP JSON 改后缀 过期 非本机 重复 核销 档位 表情 皮肤 铭牌 佩戴")
                .Add("默认表情包", "内置十二生肖 48 枚 + 双旦呈祥 30 枚动态表情包，不占积分、无需导入；聊天表情面板直接切换，悬停看文案。", "emoji", "表情包 默认 十二生肖 48 双旦 双旦呈祥 30 78 免费 聊天 表情 面板 瑞兽")
                .Add("常见问题", "等级看签名 level.ggdat；搜不到好友先查同网段、防火墙和兼容模式；换电脑需重签 ggwr。", "faq", "常见问题 FAQ 等级 level.ggdat 搜不到好友 防火墙 兼容 换电脑 重签 ggwr 不丢 退回桌面"));
        }

        static bool MatchItem(ManualItem it, string q)
        {
            if (it == null || string.IsNullOrEmpty(q)) return true;
            StringComparison cmp = StringComparison.CurrentCultureIgnoreCase;
            return (it.Title != null && it.Title.IndexOf(q, cmp) >= 0)
                || (it.Body != null && it.Body.IndexOf(q, cmp) >= 0)
                || (it.Keywords != null && it.Keywords.IndexOf(q, cmp) >= 0)
                || (it.Chapter != null && it.Chapter.IndexOf(q, cmp) >= 0);
        }

        void Render()
        {
            if (canvas == null) return;
            string q = (search == null ? "" : search.Text).Trim();
            List<ManualItem> list = new List<ManualItem>();
            bool showGroup = false;
            string banner = "";
            string empty = "";
            if (q.Length > 0)
            {
                foreach (ManualChapter c in chapters)
                    foreach (ManualItem it in c.Items)
                        if (MatchItem(it, q)) list.Add(it);
                showGroup = true;
                banner = L("搜索「" + q + "」 · 命中 " + list.Count + " 个步骤", "Search \"" + q + "\" · " + list.Count + " steps");
                empty = L("没有找到匹配的步骤，换个关键词试试。", "No matching steps. Try another keyword.");
            }
            else if (nav.SelectedIndex <= 0)
            {
                foreach (ManualChapter c in chapters)
                    foreach (ManualItem it in c.Items) list.Add(it);
                showGroup = true;
                banner = L("全部章节 · 共 " + list.Count + " 个步骤", "All chapters · " + list.Count + " steps");
            }
            else
            {
                int idx = nav.SelectedIndex - 1;
                if (idx < 0) idx = 0;
                if (idx >= chapters.Count) idx = chapters.Count - 1;
                ManualChapter c = chapters[idx];
                list.AddRange(c.Items);
                showGroup = false;
                banner = c.Subtitle;
            }
            canvas.SetContent(list, showGroup, banner, empty);
        }
    }

    // 左侧章节导航：自绘卡片式目录，无原生 ListBox 白底/蓝选
    class ManualNav : Control
    {
        readonly List<string> items = new List<string>();
        int selectedIndex;
        int hover = -1;
        public event EventHandler SelectionChanged;

        public ManualNav()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.WindowBg;
            Font = new Font("Microsoft YaHei", 9f);
            TabStop = false;
        }

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                int v = items.Count == 0 ? 0 : Math.Max(0, Math.Min(items.Count - 1, value));
                if (v == selectedIndex) return;
                selectedIndex = v;
                Invalidate();
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            }
        }

        public void SetItems(List<string> list)
        {
            items.Clear();
            if (list != null) items.AddRange(list);
            if (selectedIndex >= items.Count) selectedIndex = Math.Max(0, items.Count - 1);
            Invalidate();
        }

        int RowTop { get { return Dpi.S(44); } }
        int RowHeight { get { return Dpi.S(50); } }

        void SelectAt(int y)
        {
            if (y < RowTop) return;
            int idx = (y - RowTop) / Math.Max(1, RowHeight);
            if (idx < 0 || idx >= items.Count) return;
            if (idx == selectedIndex) return;
            SelectedIndex = idx;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            RectangleF box = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath gp = ManualArt.RoundPath(box.X, box.Y, box.Width, box.Height, Dpi.S(14)))
            using (SolidBrush b = new SolidBrush(Theme.Panel)) g.FillPath(b, gp);
            using (GraphicsPath gp = ManualArt.RoundPath(box.X, box.Y, box.Width, box.Height, Dpi.S(14)))
            using (Pen p = new Pen(Theme.Border, 1f)) g.DrawPath(p, gp);

            using (Font hf = new Font("Microsoft YaHei", 8f, FontStyle.Bold))
            using (SolidBrush hb = new SolidBrush(Theme.Hint))
            {
                g.DrawString(AppData.Lang == "en" ? "CONTENTS" : "目录", hf, hb, Dpi.S(16), Dpi.S(14));
            }

            int rowH = RowHeight;
            int y = RowTop;
            for (int i = 0; i < items.Count; i++)
            {
                RectangleF rr = new RectangleF(Dpi.S(8), y, Width - Dpi.S(16), rowH - Dpi.S(6));
                bool sel = i == selectedIndex;
                bool hov = i == hover && !sel;
                if (sel)
                {
                    using (GraphicsPath gp = ManualArt.RoundPath(rr.X, rr.Y, rr.Width, rr.Height, Dpi.S(9)))
                    using (SolidBrush b = new SolidBrush(Theme.AccentLight)) g.FillPath(b, gp);
                    using (GraphicsPath gp = ManualArt.RoundPath(rr.X + 1, rr.Y + Dpi.S(10), Dpi.S(3), rr.Height - Dpi.S(20), 1.5f))
                    using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, gp);
                }
                else if (hov)
                {
                    using (GraphicsPath gp = ManualArt.RoundPath(rr.X, rr.Y, rr.Width, rr.Height, Dpi.S(9)))
                    using (SolidBrush b = new SolidBrush(Theme.RowBg)) g.FillPath(b, gp);
                }

                float cy = rr.Y + rr.Height / 2f;
                float bx = rr.X + Dpi.S(12);
                RectangleF badge = new RectangleF(bx, cy - Dpi.S(10), Dpi.S(20), Dpi.S(20));
                using (GraphicsPath gp = ManualArt.RoundPath(badge.X, badge.Y, badge.Width, badge.Height, badge.Width / 2f))
                {
                    using (SolidBrush b = new SolidBrush(sel ? Theme.Accent : Theme.RowBg)) g.FillPath(b, gp);
                    using (Pen p = new Pen(sel ? Theme.Accent : Theme.Border, 1f)) g.DrawPath(p, gp);
                }
                using (Font nf = new Font("Microsoft YaHei", 7.5f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(sel ? Color.FromArgb(24, 20, 12) : Theme.Hint))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(i == 0 ? (AppData.Lang == "en" ? "A" : "全") : i.ToString(), nf, tb, badge, sf);
                }
                string txt = items[i];
                using (Font tf = new Font("Microsoft YaHei", 9f, sel ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush tb = new SolidBrush(sel ? Theme.Accent : Theme.Text))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Near; sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(txt, tf, tb, new RectangleF(bx + Dpi.S(25), rr.Y, rr.Right - (bx + Dpi.S(25)) - Dpi.S(4), rr.Height), sf);
                }
                y += rowH;
            }

            // 底部小提示
            int tipY = Math.Max(y + Dpi.S(6), Height - Dpi.S(78));
            if (Height - tipY >= Dpi.S(58))
            {
                using (Pen p = new Pen(Theme.Border, 1f)) g.DrawLine(p, Dpi.S(16), tipY, Width - Dpi.S(16), tipY);
                using (Font f = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                    g.DrawString(AppData.Lang == "en" ? "Quick tip" : "小提示", f, b, Dpi.S(16), tipY + Dpi.S(10));
                using (Font f = new Font("Microsoft YaHei", 8f))
                using (SolidBrush b = new SolidBrush(Theme.Hint))
                    g.DrawString(AppData.Lang == "en" ? "Pick a chapter on the left;\nsearch keywords on top." : "左侧选章节看图步骤；\n顶部输入关键词快速定位。", f, b, Dpi.S(16), tipY + Dpi.S(28));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int nh = -1;
            if (e.Y >= RowTop)
            {
                int idx = (e.Y - RowTop) / Math.Max(1, RowHeight);
                if (idx >= 0 && idx < items.Count) nh = idx;
            }
            if (nh != hover)
            {
                hover = nh;
                Cursor = hover >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) SelectAt(e.Y);
        }
    }

    // 右侧图文手册画布：卡片流 + 步骤配图，右侧只画细滑块（无轨道背景色）
    class ManualCanvas : Control
    {
        readonly List<ManualItem> items = new List<ManualItem>();
        readonly List<int> tops = new List<int>();
        readonly List<int> heights = new List<int>();
        bool showGroup;
        string banner = "", emptyText = "";
        int scrollY, contentHeight;
        bool dragThumb, hoverThumb;
        int dragOff;
        Rectangle thumbRect = Rectangle.Empty;

        static readonly Font TitleFont = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
        static readonly Font BodyFont = new Font("Microsoft YaHei", 9f);
        static readonly Font BadgeFont = new Font("Microsoft YaHei", 8f, FontStyle.Bold);
        static readonly Font GroupFont = new Font("Microsoft YaHei", 7.8f);
        static readonly Font BannerFont = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
        static readonly Font EmptyFont = new Font("Microsoft YaHei", 10f);

        public ManualCanvas()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.WindowBg;
            TabStop = false;
            Font = BodyFont;
        }

        public int ItemCount { get { return items.Count; } }
        public int ScrollOffset { get { return scrollY; } }
        public int MaxScroll { get { return Math.Max(0, contentHeight - ClientSize.Height); } }
        public int ContentHeight { get { return contentHeight; } }
        public Rectangle ThumbBounds { get { return thumbRect; } }

        public void SetContent(List<ManualItem> list, bool group, string bannerText, string empty)
        {
            items.Clear();
            if (list != null) items.AddRange(list);
            showGroup = group;
            banner = bannerText ?? "";
            emptyText = empty ?? "";
            scrollY = 0;
            Invalidate();
        }

        public void ScrollBy(int dy)
        {
            if (dy == 0) return;
            int max = MaxScroll;
            if (max <= 0) return;
            int ny = Math.Max(0, Math.Min(max, scrollY + dy));
            if (ny == scrollY) return;
            scrollY = ny;
            Invalidate();
        }

        void DrawCard(Graphics g, ManualItem it, int idx, RectangleF card)
        {
            using (GraphicsPath gp = ManualArt.RoundPath(card.X, card.Y, card.Width, card.Height, Dpi.S(12)))
            using (SolidBrush b = new SolidBrush(Theme.FieldBg)) g.FillPath(b, gp);
            using (GraphicsPath gp = ManualArt.RoundPath(card.X, card.Y, card.Width, card.Height, Dpi.S(12)))
            using (Pen p = new Pen(Theme.Border, 1f)) g.DrawPath(p, gp);

            int pad = Dpi.S(14);
            int badge = Dpi.S(28);
            int artW = Math.Min(Dpi.S(186), Math.Max(Dpi.S(120), (int)(card.Width / 4.2f)));
            int textX = (int)card.X + pad + badge + Dpi.S(10);
            int artX = (int)card.Right - pad - artW;
            int textW = Math.Max(Dpi.S(120), artX - textX - Dpi.S(14));

            RectangleF br = new RectangleF(card.X + pad, card.Y + pad, badge, badge);
            using (GraphicsPath gp = ManualArt.RoundPath(br.X, br.Y, br.Width, br.Height, br.Width / 2f))
            {
                using (SolidBrush b = new SolidBrush(Theme.AccentLight)) g.FillPath(b, gp);
                using (Pen p = new Pen(Color.FromArgb(110, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B), 1f)) g.DrawPath(p, gp);
            }
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(Theme.Accent))
                    g.DrawString((idx + 1).ToString(), BadgeFont, tb, br, sf);
            }

            float titleY = card.Y + pad - Dpi.S(1);
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near; sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush tb = new SolidBrush(Theme.Text))
                    g.DrawString(it.Title, TitleFont, tb, new RectangleF(textX, titleY, textW, Dpi.S(22)), sf);
            }
            if (showGroup && !string.IsNullOrEmpty(it.Chapter))
            {
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Far; sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush tb = new SolidBrush(Theme.Hint))
                        g.DrawString(it.Chapter, GroupFont, tb, new RectangleF(textX, titleY, textW, Dpi.S(22)), sf);
                }
            }

            Color bodyCol = Theme.Light ? Color.FromArgb(74, 82, 96) : Color.FromArgb(186, 196, 212);
            RectangleF bodyRect = new RectangleF(textX, card.Y + pad + Dpi.S(27), textW, card.Height - pad * 2 - Dpi.S(27));
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near; sf.LineAlignment = StringAlignment.Near;
                sf.Trimming = StringTrimming.Word;
                using (SolidBrush tb = new SolidBrush(bodyCol))
                    g.DrawString(it.Body, BodyFont, tb, bodyRect, sf);
            }

            RectangleF ar = new RectangleF(artX, card.Y + pad, artW, Math.Max(Dpi.S(48), card.Height - pad * 2));
            ManualArt.DrawArtBox(g, ar, it.Art);
        }

        void LayoutCards(Graphics g)
        {
            tops.Clear(); heights.Clear();
            int pad = Dpi.S(14);
            int cardW = Math.Max(Dpi.S(280), ClientSize.Width - Dpi.S(14));
            int artW = Math.Min(Dpi.S(186), Math.Max(Dpi.S(120), (int)(cardW / 4.2f)));
            int badge = Dpi.S(28);
            int textX = Dpi.S(2) + pad + badge + Dpi.S(10);
            int textW = Math.Max(Dpi.S(120), cardW - (textX - Dpi.S(2)) - artW - Dpi.S(24));
            int y = Dpi.S(4) + (string.IsNullOrEmpty(banner) ? 0 : Dpi.S(34));
            if (items.Count == 0)
            {
                contentHeight = ClientSize.Height;
                return;
            }
            for (int i = 0; i < items.Count; i++)
            {
                SizeF sz = g.MeasureString(items[i].Body, BodyFont, new SizeF(textW, 2000f));
                int bodyH = (int)Math.Ceiling(sz.Height) + Dpi.S(2);
                int h = Math.Max(Dpi.S(104), pad + Dpi.S(22) + Dpi.S(6) + bodyH + pad);
                tops.Add(y); heights.Add(h);
                y += h + Dpi.S(12);
            }
            contentHeight = y + Dpi.S(4);
        }

        void DrawEmpty(Graphics g)
        {
            float cx = ClientSize.Width / 2f, cy = ClientSize.Height / 2f - Dpi.S(20);
            using (Pen p = new Pen(Theme.Hint, 2f))
            {
                g.DrawEllipse(p, cx - Dpi.S(20), cy - Dpi.S(30), Dpi.S(32), Dpi.S(32));
                g.DrawLine(p, cx + Dpi.S(3), cy - Dpi.S(5), cx + Dpi.S(18), cy + Dpi.S(10));
            }
            string text = string.IsNullOrEmpty(emptyText) ? "没有内容" : emptyText;
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush b = new SolidBrush(Theme.Hint))
                    g.DrawString(text, EmptyFont, b, new RectangleF(0, cy + Dpi.S(18), ClientSize.Width, Dpi.S(40)), sf);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            LayoutCards(g);
            int maxScroll = Math.Max(0, contentHeight - ClientSize.Height);
            if (scrollY > maxScroll) scrollY = maxScroll;
            if (scrollY < 0) scrollY = 0;

            int cardX = Dpi.S(2);
            int cardW = Math.Max(Dpi.S(280), ClientSize.Width - Dpi.S(14));
            int bannerH = string.IsNullOrEmpty(banner) ? 0 : Dpi.S(34);
            if (bannerH > 0)
            {
                float by = Dpi.S(4) - scrollY;
                if (by + bannerH > 0)
                {
                    using (SolidBrush ab = new SolidBrush(Theme.Accent))
                        g.FillRectangle(ab, cardX + Dpi.S(3), by + Dpi.S(10), Dpi.S(3), Dpi.S(14));
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Near; sf.LineAlignment = StringAlignment.Center;
                        sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                        using (SolidBrush tb = new SolidBrush(Theme.Hint))
                            g.DrawString(banner, BannerFont, tb, new RectangleF(cardX + Dpi.S(13), by, cardW - Dpi.S(16), bannerH), sf);
                    }
                }
            }

            if (items.Count == 0)
            {
                DrawEmpty(g);
            }
            else
            {
                for (int i = 0; i < items.Count; i++)
                {
                    int cy = tops[i] - scrollY;
                    int h = heights[i];
                    if (cy + h < -20 || cy > ClientSize.Height + 20) continue;
                    DrawCard(g, items[i], i, new RectangleF(cardX, cy, cardW, h));
                }
            }

            // 主题细滑条：只画滑块，不画轨道底色；无滚动时不显示任何条
            thumbRect = Rectangle.Empty;
            if (maxScroll > 0 && ClientSize.Height > 0)
            {
                int trackTop = Dpi.S(4), trackH = Math.Max(1, ClientSize.Height - Dpi.S(8));
                int th = (int)Math.Round(trackH * (double)ClientSize.Height / Math.Max(1, contentHeight));
                int minTh = Dpi.S(30);
                if (th < minTh) th = minTh;
                if (th > trackH) th = trackH;
                int maxY = Math.Max(0, trackH - th);
                int ty = trackTop + (maxScroll <= 0 ? 0 : (int)Math.Round(maxY * (double)scrollY / maxScroll));
                int tw = Dpi.S(5);
                thumbRect = new Rectangle(ClientSize.Width - Dpi.S(9), ty, tw, th);
                using (GraphicsPath gp = ManualArt.RoundPath(thumbRect.X, thumbRect.Y, thumbRect.Width, thumbRect.Height, tw / 2f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(dragThumb || hoverThumb ? 235 : 150, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B)))
                    g.FillPath(b, gp);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            if (!thumbRect.IsEmpty && HitThumb(e.Location))
            {
                dragThumb = true;
                dragOff = e.Y - thumbRect.Y;
                Capture = true;
                Cursor = Cursors.Hand;
                Invalidate();
                return;
            }
            if (e.X >= ClientSize.Width - Dpi.S(16) && !thumbRect.IsEmpty)
            {
                int step = Math.Max(Dpi.S(100), ClientSize.Height * 4 / 5);
                ScrollBy(e.Y < thumbRect.Y ? -step : step);
            }
        }

        bool HitThumb(Point p)
        {
            if (thumbRect.IsEmpty) return false;
            Rectangle hit = new Rectangle(thumbRect.X - Dpi.S(6), thumbRect.Y - Dpi.S(2), thumbRect.Width + Dpi.S(12), thumbRect.Height + Dpi.S(4));
            return hit.Contains(p);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragThumb && !thumbRect.IsEmpty)
            {
                int trackTop = Dpi.S(4), trackH = Math.Max(1, ClientSize.Height - Dpi.S(8));
                int th = thumbRect.Height;
                int maxY = Math.Max(1, trackH - th);
                int ty = Math.Max(trackTop, Math.Min(trackTop + maxY, e.Y - dragOff));
                int max = MaxScroll;
                scrollY = max <= 0 ? 0 : (int)Math.Round(max * (double)(ty - trackTop) / maxY);
                Invalidate();
                return;
            }
            bool hov = HitThumb(e.Location);
            if (hov != hoverThumb)
            {
                hoverThumb = hov;
                Cursor = hov ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragThumb) return;
            dragThumb = false;
            Capture = false;
            hoverThumb = HitThumb(e.Location);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!dragThumb && hoverThumb) { hoverThumb = false; Invalidate(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int step = Dpi.S(84);
            ScrollBy(e.Delta > 0 ? -step : step);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }
    }

    // 手册步骤配图：统一 186×84 虚拟画布，纯矢量绘制，离线可用、随窗口尺寸缩放
    static class ManualArt
    {
        static readonly Color Ink = Color.FromArgb(13, 18, 27);
        static readonly Color Panel = Color.FromArgb(28, 34, 46);
        static readonly Color Panel2 = Color.FromArgb(41, 49, 64);
        static readonly Color LineC = Color.FromArgb(62, 72, 90);
        static readonly Color Txt = Color.FromArgb(236, 242, 252);
        static readonly Color Dim = Color.FromArgb(138, 150, 170);
        static readonly Color Accent = Color.FromArgb(224, 180, 84);
        static readonly Color Blue = Color.FromArgb(96, 156, 240);
        static readonly Color Green = Color.FromArgb(92, 190, 140);
        static readonly Color Rose = Color.FromArgb(230, 128, 154);
        static readonly Color Violet = Color.FromArgb(160, 132, 232);
        static readonly Color Orange = Color.FromArgb(240, 156, 90);
        static readonly Color Snow = Color.FromArgb(242, 240, 233);

        static readonly Font F65 = new Font("Microsoft YaHei", 6.5f);
        static readonly Font F7 = new Font("Microsoft YaHei", 7f);
        static readonly Font F7B = new Font("Microsoft YaHei", 7f, FontStyle.Bold);
        static readonly Font F8 = new Font("Microsoft YaHei", 8f);
        static readonly Font F8B = new Font("Microsoft YaHei", 8f, FontStyle.Bold);
        static readonly Font F9B = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
        static readonly Font F10B = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
        static readonly Font F14B = new Font("Microsoft YaHei", 14f, FontStyle.Bold);

        public static GraphicsPath RoundPath(float x, float y, float w, float h, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            if (w < 0.5f) w = 0.5f;
            if (h < 0.5f) h = 0.5f;
            float d = Math.Min(Math.Min(w, h), Math.Max(0, rad * 2f));
            if (d <= 0.5f) { p.AddRectangle(new RectangleF(x, y, w, h)); return p; }
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void FR(Graphics g, float x, float y, float w, float h, float rad, Color c)
        {
            using (GraphicsPath p = RoundPath(x, y, w, h, rad))
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        static void SR(Graphics g, float x, float y, float w, float h, float rad, Color c, float pw)
        {
            using (GraphicsPath p = RoundPath(x, y, w, h, rad))
            using (Pen pen = new Pen(c, pw)) g.DrawPath(pen, p);
        }

        static void T(Graphics g, string s, Font f, Color c, float x, float y, float w, float h)
        {
            T(g, s, f, c, x, y, w, h, StringAlignment.Near);
        }

        static void T(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, StringAlignment al)
        {
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = al; sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(s, f, b, new RectangleF(x, y, w, h), sf);
            }
        }

        static void Ln(Graphics g, float x1, float y1, float x2, float y2, Color c, float pw)
        {
            using (Pen p = new Pen(c, pw))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, x1, y1, x2, y2);
            }
        }

        static void Dot(Graphics g, float cx, float cy, float rr, Color c)
        {
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, cx - rr, cy - rr, rr * 2, rr * 2);
        }

        static void Ring(Graphics g, float cx, float cy, float rr, Color c, float pw)
        {
            using (Pen p = new Pen(c, pw)) g.DrawEllipse(p, cx - rr, cy - rr, rr * 2, rr * 2);
        }

        static void Check(Graphics g, float x, float y, float sz, Color c, float pw)
        {
            using (Pen p = new Pen(c, pw))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[] { new PointF(x, y + sz * 0.52f), new PointF(x + sz * 0.36f, y + sz * 0.88f), new PointF(x + sz, y + sz * 0.12f) });
            }
        }

        static void MiniFile(Graphics g, float x, float y, float w, float h, Color c)
        {
            FR(g, x, y, w, h, 3f, Panel2);
            SR(g, x, y, w, h, 3f, c, 1f);
            FR(g, x + 3, y + 3, w - 6, 3f, 1.5f, c);
            FR(g, x + 3, y + h - 6, Math.Max(3, w * 0.5f), 2.2f, 1f, Dim);
        }

        static void Person(Graphics g, float cx, float cy, float rr, Color c)
        {
            using (SolidBrush b = new SolidBrush(c))
            {
                g.FillEllipse(b, cx - rr * 0.28f, cy - rr * 0.62f, rr * 0.56f, rr * 0.56f);
                g.FillEllipse(b, cx - rr * 0.58f, cy - rr * 0.02f, rr * 1.16f, rr * 0.72f);
            }
        }

        static void Bubble(Graphics g, float x, float y, float w, float h, Color fill, Color stroke, bool leftTail)
        {
            FR(g, x, y, w, h, Math.Min(h / 2f, 8f), fill);
            if (stroke.A > 0) SR(g, x, y, w, h, Math.Min(h / 2f, 8f), stroke, 1f);
            float tx = leftTail ? x + 7 : x + w - 15;
            PointF[] tri = leftTail
                ? new PointF[] { new PointF(tx, y + h - 1), new PointF(tx + 9, y + h - 1), new PointF(tx, y + h + 6) }
                : new PointF[] { new PointF(tx + 8, y + h - 1), new PointF(tx, y + h - 1), new PointF(tx + 8, y + h + 6) };
            using (SolidBrush b = new SolidBrush(fill)) g.FillPolygon(b, tri);
        }

        static void Screen(Graphics g, float x, float y, float w, float h, bool stand)
        {
            FR(g, x, y, w, h, 6f, Panel);
            SR(g, x, y, w, h, 6f, LineC, 1f);
            if (stand)
            {
                FR(g, x + w / 2f - 3, y + h - 1, 6, 5, 1f, LineC);
                FR(g, x + w / 2f - 10, y + h + 4, 20, 3, 1.5f, LineC);
            }
        }

        static void Star(Graphics g, float cx, float cy, float r, Color c)
        {
            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                float rr = (i % 2 == 0) ? r : r * 0.45f;
                double a = -Math.PI / 2 + i * Math.PI / 5;
                pts[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + (float)Math.Sin(a) * rr);
            }
            using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, pts);
        }

        static void Key(Graphics g, float x, float y, float w, float h, string label)
        {
            FR(g, x, y, w, h, 4f, Panel2);
            SR(g, x, y, w, h, 4f, LineC, 1f);
            T(g, label, F65, Txt, x, y, w, h, StringAlignment.Center);
        }

        static void Smile(Graphics g, float cx, float cy, float r, Color stroke, bool filled)
        {
            if (filled) Dot(g, cx, cy, r, stroke);
            else Ring(g, cx, cy, r, stroke, 1.3f);
            Color ink = filled ? Ink : stroke;
            Dot(g, cx - r * 0.32f, cy - r * 0.15f, 1.2f, ink);
            Dot(g, cx + r * 0.32f, cy - r * 0.15f, 1.2f, ink);
            using (Pen p = new Pen(ink, 1.2f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, cx - r * 0.42f, cy - r * 0.1f, r * 0.84f, r * 0.6f, 20, 140);
            }
        }

        static void Flower(Graphics g, float cx, float cy, float r, Color petal, Color center)
        {
            for (int i = 0; i < 5; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI * 2 / 5;
                float px = cx + (float)Math.Cos(a) * r * 0.56f;
                float py = cy + (float)Math.Sin(a) * r * 0.56f;
                Dot(g, px, py, r * 0.56f, petal);
            }
            Dot(g, cx, cy, r * 0.28f, center);
        }

        public static void DrawArtBox(Graphics g, RectangleF box, string kind)
        {
            using (GraphicsPath gp = RoundPath(box.X, box.Y, box.Width, box.Height, 9f))
            using (SolidBrush b = new SolidBrush(Ink)) g.FillPath(b, gp);
            using (GraphicsPath gp = RoundPath(box.X, box.Y, box.Width, box.Height, 9f))
            using (Pen p = new Pen(Color.FromArgb(255, 42, 50, 65), 1f)) g.DrawPath(p, gp);

            GraphicsState st = g.Save();
            g.SetClip(box, CombineMode.Intersect);
            float s = Math.Min(box.Width / 186f, box.Height / 84f);
            float ox = box.X + (box.Width - 186f * s) / 2f;
            float oy = box.Y + (box.Height - 84f * s) / 2f;
            g.TranslateTransform(ox, oy);
            g.ScaleTransform(s, s);
            DrawKind(g, kind ?? "");
            g.Restore(st);
        }

        static void DrawKind(Graphics g, string kind)
        {
            switch (kind)
            {
                case "island": ArtIsland(g); break;
                case "tabs": ArtTabs(g, false); break;
                case "tabsAdd": ArtTabs(g, true); break;
                case "filter": ArtFilter(g); break;
                case "search": ArtSearch(g); break;
                case "programs": ArtPrograms(g); break;
                case "returnDesktop": ArtReturn(g); break;
                case "refresh": ArtRefresh(g); break;
                case "messages": ArtMessages(g); break;
                case "badge": ArtBadge(g); break;
                case "weather": ArtWeather(g); break;
                case "pages": ArtPages(g); break;
                case "reminders": ArtReminders(g); break;
                case "music": ArtMusic(g); break;
                case "person": ArtPerson(g); break;
                case "qq": ArtQQ(g); break;
                case "chuanshu": ArtChuanshu(g); break;
                case "bigfile": ArtBigFile(g); break;
                case "folder": ArtFolder(g); break;
                case "privacy": ArtPrivacy(g); break;
                case "compat": ArtCompat(g); break;
                case "lan": ArtLan(g); break;
                case "lanCheck": ArtLanCheck(g); break;
                case "guide": ArtGuide(g); break;
                case "skin": ArtSkin(g); break;
                case "palette": ArtPalette(g); break;
                case "widget": ArtWidget(g); break;
                case "magnet": ArtMagnet(g); break;
                case "trash": ArtTrash(g); break;
                case "box": ArtBox(g); break;
                case "points": ArtPoints(g); break;
                case "bonus": ArtBonus(g); break;
                case "redeem": ArtRedeem(g); break;
                case "boost": ArtBoost(g); break;
                case "ggwr": ArtGgwr(g); break;
                case "shield": ArtShield(g); break;
                case "emoji": ArtEmoji(g); break;
                case "faq": ArtFaq(g); break;
                default: ArtIsland(g); break;
            }
        }

        static void ArtIsland(Graphics g)
        {
            Color[] cols = { Blue, Green, Rose, Violet, Accent, Orange, Blue, Green, Rose, Violet };
            int[] xs = { 16, 49, 82, 115, 148 };
            for (int i = 0; i < 10; i++)
            {
                int col = i % 5, row = i / 5;
                float x = xs[col], y = 48 + row * 17;
                FR(g, x, y, 15, 15, 4f, Panel);
                SR(g, x, y, 15, 15, 4f, LineC, 0.8f);
                FR(g, x + 4, y + 4, 7, 7, 2f, Color.FromArgb(210, cols[i]));
            }
            FR(g, 36, 8, 114, 28, 14f, Panel);
            SR(g, 36, 8, 114, 28, 14f, LineC, 1f);
            FR(g, 38, 10, 52, 24, 12f, Panel2);
            T(g, "09:41", F9B, Txt, 44, 13, 42, 18);
            Dot(g, 106, 22, 4f, Accent);
            FR(g, 116, 14, 26, 15, 7.5f, Color.FromArgb(255, 58, 66, 84));
            T(g, "3", F7B, Txt, 116, 14, 26, 15, StringAlignment.Center);
            Ln(g, 63, 36, 63, 43, Accent, 1.4f);
            using (Pen p = new Pen(Accent, 1.4f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLines(p, new PointF[] { new PointF(59, 40), new PointF(63, 44), new PointF(67, 40) });
            }
        }

        static void ArtTabs(Graphics g, bool custom)
        {
            FR(g, 6, 5, 174, 64, 12f, Panel);
            SR(g, 6, 5, 174, 64, 12f, LineC, 1f);
            if (!custom)
            {
                FR(g, 12, 10, 62, 17, 8.5f, Accent);
                using (Pen p = new Pen(Ink, 1.2f))
                {
                    g.DrawArc(p, 17, 13, 8, 8, 180, 180);
                    FR(g, 16, 17, 10, 8, 2f, Ink);
                }
                T(g, "文档", F7B, Ink, 29, 10, 40, 17);
                FR(g, 79, 10, 34, 17, 8.5f, Panel2);
                T(g, "图片", F7, Dim, 79, 10, 34, 17, StringAlignment.Center);
                FR(g, 117, 10, 34, 17, 8.5f, Panel2);
                T(g, "资料", F7, Dim, 117, 10, 34, 17, StringAlignment.Center);
                T(g, "+", F9B, Dim, 155, 10, 18, 17, StringAlignment.Center);
                Color[] cols = { Blue, Green, Rose, Violet };
                for (int i = 0; i < 4; i++) MiniFile(g, 14 + i * 38, 36, 28, 22, cols[i]);
            }
            else
            {
                FR(g, 12, 10, 42, 17, 8.5f, Panel2);
                T(g, "文档", F7, Dim, 12, 10, 42, 17, StringAlignment.Center);
                FR(g, 59, 10, 56, 17, 8.5f, Accent);
                T(g, "自定义", F7B, Ink, 59, 10, 56, 17, StringAlignment.Center);
                Ring(g, 126, 18.5f, 7.5f, Accent, 1.2f);
                T(g, "+", F7B, Accent, 119, 11, 14, 15, StringAlignment.Center);
                // 铅笔图标
                Ln(g, 145, 23, 160, 12, Blue, 2.4f);
                Ln(g, 145, 23, 148, 23, Accent, 2f);
                Ln(g, 148, 23, 160, 12, Accent, 0.9f);
                MiniFile(g, 14, 36, 26, 22, Blue);
                MiniFile(g, 46, 36, 26, 22, Green);
                MiniFile(g, 78, 36, 26, 22, Rose);
                FR(g, 110, 36, 26, 22, 4f, Panel2);
                SR(g, 110, 36, 26, 22, 4f, Accent, 1f);
                T(g, "+", F8B, Accent, 110, 36, 26, 22, StringAlignment.Center);
            }
        }

        static void ArtFilter(Graphics g)
        {
            FR(g, 4, 23, 178, 36, 10f, Panel);
            SR(g, 4, 23, 178, 36, 10f, LineC, 1f);
            Color[] cols = { Accent, Blue, Rose, Green, Violet, Orange, Blue };
            for (int i = 0; i < 7; i++)
            {
                float x = 10 + i * 16;
                FR(g, x, 30, 13, 22, 5f, i == 0 ? Color.FromArgb(255, 60, 50, 28) : Panel2);
                if (i == 0) SR(g, x, 30, 13, 22, 5f, Accent, 1f);
                if (i == 1) { FR(g, x + 2, 36, 9, 3, 1.5f, cols[i]); FR(g, x + 2, 36, 9, 9, 2f, cols[i]); }
                else if (i == 2) { FR(g, x + 3, 35, 7, 10, 1.5f, cols[i]); }
                else if (i == 3) { FR(g, x + 3, 36, 7, 8, 1.5f, cols[i]); Dot(g, x + 5.3f, 38.5f, 1.1f, Ink); Ln(g, x + 3.5f, 43, x + 7, 39, Ink, 1f); }
                else if (i == 4) { using (SolidBrush b = new SolidBrush(cols[i])) g.FillPolygon(b, new PointF[] { new PointF(x + 4, 36), new PointF(x + 10, 40), new PointF(x + 4, 44) }); }
                else if (i == 5) { Dot(g, x + 4, 44, 2.2f, cols[i]); Ln(g, x + 6, 43, x + 6, 35, cols[i], 1.3f); Ln(g, x + 6, 35, x + 10, 37, cols[i], 1.3f); }
                else { FR(g, x + 3, 35, 7, 9, 1.5f, cols[i]); Ln(g, x + 3, 38, x + 10, 38, Ink, 1f); }
            }
            FR(g, 126, 30, 49, 22, 11f, Panel2);
            Ring(g, 136, 40, 4.2f, Dim, 1.1f);
            Ln(g, 139, 43, 143, 47, Dim, 1.4f);
            T(g, "搜索", F7, Dim, 146, 34, 26, 14);
        }

        static void ArtSearch(Graphics g)
        {
            FR(g, 6, 7, 174, 26, 8f, Panel);
            SR(g, 6, 7, 174, 26, 8f, Accent, 1.2f);
            Ring(g, 20, 19.5f, 5.2f, Accent, 1.6f);
            Ln(g, 24, 23.5f, 28, 27.5f, Accent, 1.8f);
            T(g, "格格搜索", F8B, Txt, 34, 10, 60, 20);
            Ln(g, 84, 14, 84, 26, Accent, 1.4f);
            for (int i = 0; i < 2; i++)
            {
                FR(g, 6, 41 + i * 15, 174, 11, 5.5f, Panel2);
                FR(g, 11, 44 + i * 15, 5, 5, 1.5f, i == 0 ? Blue : Green);
                FR(g, 20, 45 + i * 15, 74 - i * 22, 3, 1.5f, Txt);
                FR(g, 116, 45 + i * 15, 46, 3, 1.5f, Dim);
            }
            Key(g, 108, 69, 26, 12, "Tab");
            FR(g, 138, 69, 30, 12, 4f, Panel2);
            T(g, "2 / 5", F65, Accent, 138, 69, 30, 12, StringAlignment.Center);
            Ln(g, 172, 75, 180, 75, Accent, 1.4f);
            using (Pen p = new Pen(Accent, 1.4f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLines(p, new PointF[] { new PointF(176, 71), new PointF(180, 75), new PointF(176, 79) });
            }
        }

        static void ArtPrograms(Graphics g)
        {
            FR(g, 5, 5, 176, 66, 12f, Panel);
            SR(g, 5, 5, 176, 66, 12f, LineC, 1f);
            FR(g, 11, 10, 46, 16, 8f, Accent);
            T(g, "程序", F7B, Ink, 11, 10, 46, 16, StringAlignment.Center);
            FR(g, 160, 10, 15, 17, 4f, Panel2); SR(g, 160, 10, 15, 17, 4f, Accent, 1f);
            T(g, "+", F9B, Accent, 160, 9, 15, 18, StringAlignment.Center);
            FR(g, 160, 31, 15, 17, 4f, Panel2); SR(g, 160, 31, 15, 17, 4f, Rose, 1f);
            T(g, "−", F9B, Rose, 160, 30, 15, 18, StringAlignment.Center);
            Color[] cols = { Blue, Green, Rose, Violet, Orange, Accent, Blue, Green };
            for (int i = 0; i < 8; i++)
            {
                int col = i % 4, row = i / 4;
                float x = 13 + col * 34, y = 33 + row * 17;
                FR(g, x, y, 21, 13, 4f, Panel2);
                SR(g, x, y, 21, 13, 4f, LineC, 0.8f);
                FR(g, x + 4, y + 3, 8, 8, 2.5f, cols[i]);
                if (i == 1 || i == 4)
                {
                    Dot(g, x + 19, y + 1.5f, 4.5f, Rose);
                    Check(g, x + 16.5f, y - 0.5f, 5f, Txt, 1.2f);
                }
            }
        }

        static void ArtReturn(Graphics g)
        {
            FR(g, 6, 12, 66, 58, 10f, Panel);
            SR(g, 6, 12, 66, 58, 10f, LineC, 1f);
            MiniFile(g, 20, 24, 38, 28, Accent);
            T(g, "文档", F7, Dim, 20, 54, 38, 12, StringAlignment.Center);
            using (Pen p = new Pen(Accent, 1.8f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, 78, 41, 106, 41);
                g.DrawLines(p, new PointF[] { new PointF(100, 35), new PointF(106, 41), new PointF(100, 47) });
            }
            Color[] cols = { Blue, Green, Rose, Violet };
            int[] xs = { 118, 146 };
            for (int i = 0; i < 4; i++)
            {
                float x = xs[i % 2], y = 16 + (i / 2) * 28;
                FR(g, x, y, 24, 24, 6f, Panel);
                SR(g, x, y, 24, 24, 6f, LineC, 0.8f);
                FR(g, x + 6, y + 6, 12, 12, 3.5f, Color.FromArgb(215, cols[i]));
            }
            Star(g, 170, 18, 5f, Accent);
        }

        static void ArtRefresh(Graphics g)
        {
            FR(g, 6, 12, 88, 58, 10f, Panel);
            SR(g, 6, 12, 88, 58, 10f, LineC, 1f);
            MiniFile(g, 16, 24, 28, 26, Blue);
            MiniFile(g, 50, 24, 28, 26, Green);
            FR(g, 16, 56, 42, 4, 2f, Dim);
            using (Pen p = new Pen(Accent, 3f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, 116, 14, 46, 46, -60, 270);
            }
            using (SolidBrush b = new SolidBrush(Accent))
                g.FillPolygon(b, new PointF[] { new PointF(154, 14), new PointF(166, 22), new PointF(153, 29) });
            Star(g, 135, 36, 7f, Accent);
            Star(g, 170, 62, 4.5f, Blue);
            T(g, "刷新", F7B, Accent, 118, 64, 42, 14, StringAlignment.Center);
        }

        static void ArtMessages(Graphics g)
        {
            FR(g, 4, 20, 178, 36, 18f, Panel);
            SR(g, 4, 20, 178, 36, 18f, LineC, 1f);
            FR(g, 6, 22, 72, 32, 16f, Panel2);
            T(g, "09:41", F9B, Txt, 17, 27, 48, 20);
            Color[] cols = { Blue, Green, Accent, Rose };
            for (int i = 0; i < 3; i++)
            {
                float cx = 102 + i * 26;
                Dot(g, cx, 38, 10f, Color.FromArgb(235, cols[i]));
                using (Pen p = new Pen(i == 2 ? Ink : Txt, 1.2f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawArc(p, cx - 5, 38, 10, 7, 10, 160);
                }
                Dot(g, cx + 8, 29, 5.5f, Rose);
                T(g, i == 0 ? "3" : (i == 1 ? "2" : "9+"), F65, Txt, cx + 2, 25, 12, 8, StringAlignment.Center);
            }
            Star(g, 168, 21, 4f, Accent);
        }

        static void ArtBadge(Graphics g)
        {
            FR(g, 6, 18, 174, 40, 20f, Panel);
            SR(g, 6, 18, 174, 40, 20f, LineC, 1f);
            FR(g, 8, 20, 68, 36, 18f, Panel2);
            T(g, "09:41", F9B, Txt, 20, 26, 48, 20);
            Dot(g, 106, 38, 15f, Accent);
            T(g, "9+", F9B, Ink, 91, 28, 30, 20, StringAlignment.Center);
            Dot(g, 146, 38, 5.5f, Rose);
            T(g, "数字", F65, Dim, 76, 62, 40, 12, StringAlignment.Center);
            T(g, "圆点", F65, Dim, 130, 62, 40, 12, StringAlignment.Center);
        }

        static void ArtWeather(Graphics g)
        {
            Dot(g, 28, 26, 11f, Accent);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                Ln(g, 28 + (float)Math.Cos(a) * 14, 26 + (float)Math.Sin(a) * 14, 28 + (float)Math.Cos(a) * 18, 26 + (float)Math.Sin(a) * 18, Accent, 1.3f);
            }
            Dot(g, 42, 43, 11f, Color.FromArgb(220, 214, 224, 236));
            Dot(g, 55, 39, 14f, Color.FromArgb(255, 238, 242, 248));
            Dot(g, 48, 46, 10f, Color.FromArgb(242, 230, 236, 245));
            T(g, "24°", F10B, Txt, 74, 12, 44, 24);
            FR(g, 75, 42, 46, 12, 6f, Panel2);
            Dot(g, 82, 48, 3f, Green);
            FR(g, 89, 46.5f, 24, 3, 1.5f, Green);
            // 穿搭：T 恤 + 裤子
            using (SolidBrush b = new SolidBrush(Blue))
            using (Pen p = new Pen(Blue, 1.2f))
            {
                g.FillPolygon(b, new PointF[] { new PointF(132, 22), new PointF(142, 16), new PointF(156, 16), new PointF(166, 22), new PointF(160, 32), new PointF(154, 29), new PointF(154, 46), new PointF(144, 46), new PointF(144, 29), new PointF(138, 32) });
            }
            FR(g, 144, 52, 18, 20, 3f, Panel2);
            Ln(g, 153, 54, 153, 70, Dim, 1.2f);
            Ln(g, 132, 72, 174, 72, LineC, 1f);
        }

        static void ArtPages(Graphics g)
        {
            FR(g, 6, 5, 174, 68, 12f, Panel);
            SR(g, 6, 5, 174, 68, 12f, LineC, 1f);
            FR(g, 14, 13, 134, 52, 9f, Panel2);
            Dot(g, 36, 30, 9f, Accent);
            FR(g, 54, 23, 46, 5, 2.5f, Txt);
            FR(g, 54, 34, 70, 4, 2f, Dim);
            FR(g, 24, 48, 78, 5, 2.5f, Panel);
            FR(g, 24, 48, 44, 5, 2.5f, Green);
            // 右侧竖列分页：仅圆点/胶囊，无 Tab 字样
            FR(g, 161, 14, 7, 22, 3.5f, Accent);
            Dot(g, 164.5f, 44, 3f, LineC);
            Dot(g, 164.5f, 55, 3f, LineC);
            Dot(g, 164.5f, 66, 3f, LineC);
            Star(g, 128, 24, 4f, Accent);
        }

        static void ArtReminders(Graphics g)
        {
            FR(g, 8, 8, 88, 68, 10f, Panel);
            SR(g, 8, 8, 88, 68, 10f, LineC, 1f);
            Ln(g, 28, 6, 28, 15, Accent, 2.4f);
            Ln(g, 76, 6, 76, 15, Accent, 2.4f);
            T(g, "12 月", F7B, Dim, 16, 17, 44, 12);
            for (int i = 0; i < 9; i++)
            {
                float x = 16 + (i % 3) * 22, y = 32 + (i / 3) * 14;
                FR(g, x, y, 17, 10, 3f, i == 4 ? Accent : Panel2);
                if (i == 4) Dot(g, x + 8.5f, y + 5, 2f, Ink);
            }
            // 铃铛
            FR(g, 120, 22, 34, 28, 14f, Panel);
            SR(g, 120, 22, 34, 28, 14f, Accent, 1.2f);
            using (SolidBrush b = new SolidBrush(Accent))
                g.FillPolygon(b, new PointF[] { new PointF(131, 45), new PointF(143, 45), new PointF(137, 53) });
            Dot(g, 137, 49, 2.6f, Accent);
            Ring(g, 152, 22, 8f, Rose, 1.4f);
            T(g, "1", F7B, Rose, 144, 14, 16, 16, StringAlignment.Center);
            FR(g, 116, 60, 44, 5, 2.5f, Panel2);
            FR(g, 116, 60, 26, 5, 2.5f, Accent);
        }

        static void ArtMusic(Graphics g)
        {
            FR(g, 8, 12, 170, 60, 14f, Panel);
            SR(g, 8, 12, 170, 60, 14f, LineC, 1f);
            Dot(g, 31, 48, 7f, Accent);
            Ln(g, 37, 47, 37, 24, Accent, 2.4f);
            Ln(g, 37, 24, 52, 29, Accent, 2.4f);
            FR(g, 58, 25, 68, 6, 3f, Txt);
            FR(g, 58, 39, 46, 6, 3f, Accent);
            FR(g, 58, 53, 56, 6, 3f, Panel2);
            Dot(g, 142, 42, 13f, Accent);
            using (SolidBrush b = new SolidBrush(Ink)) g.FillPolygon(b, new PointF[] { new PointF(139, 36), new PointF(139, 48), new PointF(149, 42) });
        }

        static void ArtPerson(Graphics g)
        {
            Dot(g, 54, 42, 27f, Panel);
            Ring(g, 54, 42, 27f, Accent, 1.5f);
            Dot(g, 54, 42, 22f, Panel2);
            Person(g, 54, 44, 24f, Txt);
            Color[] cols = { Green, Rose, Accent, Blue };
            string[] labels = { "春", "夏", "秋", "冬" };
            for (int i = 0; i < 4; i++)
            {
                float x = 94 + (i % 2) * 38, y = 15 + (i / 2) * 31;
                FR(g, x, y, 32, 25, 7f, cols[i]);
                T(g, labels[i], F8B, Ink, x, y, 32, 25, StringAlignment.Center);
            }
        }

        static void ArtQQ(Graphics g)
        {
            FR(g, 6, 12, 174, 60, 14f, Panel);
            SR(g, 6, 12, 174, 60, 14f, LineC, 1f);
            FR(g, 13, 20, 84, 44, 12f, Panel2);
            FR(g, 19, 26, 50, 24, 10f, Blue);
            BulletTail(g, 28, 43, Blue);
            T(g, "QQ", F9B, Txt, 22, 28, 44, 20, StringAlignment.Center);
            T(g, "未读", F65, Dim, 74, 30, 20, 12);
            FR(g, 74, 44, 18, 12, 6f, Panel);
            Dot(g, 83, 50, 3f, Accent);
            FR(g, 112, 22, 54, 7, 3.5f, Panel2);
            FR(g, 112, 36, 40, 7, 3.5f, Panel2);
            FR(g, 112, 50, 46, 7, 3.5f, Panel2);
            Dot(g, 156, 25, 11f, Rose);
            T(g, "3", F8B, Txt, 145, 17, 22, 16, StringAlignment.Center);
        }

        static void BulletTail(Graphics g, float x, float y, Color c)
        {
            using (SolidBrush b = new SolidBrush(c))
                g.FillPolygon(b, new PointF[] { new PointF(x, y), new PointF(x + 8, y), new PointF(x, y + 7) });
        }

        static void ArtChuanshu(Graphics g)
        {
            Screen(g, 5, 13, 66, 42, true);
            Screen(g, 115, 13, 66, 42, true);
            FR(g, 12, 20, 30, 15, 7f, Blue);
            T(g, "你好", F65, Ink, 12, 20, 30, 15, StringAlignment.Center);
            FR(g, 24, 39, 38, 10, 5f, Panel2);
            FR(g, 143, 20, 28, 15, 7f, Rose);
            T(g, "收到", F65, Ink, 143, 20, 28, 15, StringAlignment.Center);
            FR(g, 128, 39, 40, 10, 5f, Panel2);
            // 虚线 + 纸飞机
            for (int i = 0; i < 5; i++) Ln(g, 76 + i * 7, 37, 80 + i * 7, 37, Accent, 1.3f);
            using (SolidBrush b = new SolidBrush(Accent))
                g.FillPolygon(b, new PointF[] { new PointF(85, 28), new PointF(107, 34), new PointF(91, 43), new PointF(90, 36) });
            using (Pen p = new Pen(Ink, 1f)) g.DrawLine(p, 85, 28, 90, 36);
            FR(g, 80, 55, 34, 16, 8f, Panel);
            SR(g, 80, 55, 34, 16, 8f, Green, 1f);
            T(g, "点对点", F65, Green, 80, 55, 34, 16, StringAlignment.Center);
        }

        static void ArtBigFile(Graphics g)
        {
            FR(g, 6, 9, 96, 66, 10f, Panel);
            SR(g, 6, 9, 96, 66, 10f, LineC, 1f);
            using (SolidBrush b = new SolidBrush(Accent)) g.FillPolygon(b, new PointF[] { new PointF(84, 9), new PointF(102, 27), new PointF(84, 27) });
            T(g, "大片.mp4", F8B, Txt, 16, 22, 62, 16);
            FR(g, 16, 42, 76, 8, 4f, Panel2);
            FR(g, 16, 42, 55, 8, 4f, Accent);
            T(g, "68%", F8B, Accent, 16, 54, 42, 14);
            FR(g, 56, 57, 36, 3, 1.5f, Panel2);
            FR(g, 56, 57, 24, 3, 1.5f, Green);
            using (Pen p = new Pen(Accent, 2.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, 124, 18, 38, 38, -70, 285);
            }
            using (SolidBrush b = new SolidBrush(Accent))
                g.FillPolygon(b, new PointF[] { new PointF(153, 15), new PointF(166, 23), new PointF(153, 30) });
            T(g, "续传", F7B, Accent, 124, 34, 38, 14, StringAlignment.Center);
            T(g, "1.2 MB/s", F65, Dim, 118, 64, 60, 12, StringAlignment.Center);
        }

        static void ArtFolder(Graphics g)
        {
            FR(g, 18, 20, 36, 12, 3f, Accent);
            FR(g, 18, 26, 84, 46, 8f, Panel);
            SR(g, 18, 26, 84, 46, 8f, Accent, 1.2f);
            using (Pen p = new Pen(Accent, 2.4f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, 60, 38, 60, 56);
                g.DrawLines(p, new PointF[] { new PointF(53, 49), new PointF(60, 56), new PointF(67, 49) });
            }
            FR(g, 116, 18, 28, 18, 5f, Panel2);
            SR(g, 116, 18, 28, 18, 5f, Blue, 1f);
            T(g, "按人", F65, Txt, 116, 18, 28, 18, StringAlignment.Center);
            FR(g, 150, 18, 28, 18, 5f, Panel2);
            SR(g, 150, 18, 28, 18, 5f, Green, 1f);
            T(g, "按日", F65, Txt, 150, 18, 28, 18, StringAlignment.Center);
            FR(g, 116, 44, 62, 28, 6f, Panel);
            SR(g, 116, 44, 62, 28, 6f, LineC, 1f);
            FR(g, 123, 51, 48, 4, 2f, Dim);
            FR(g, 123, 60, 34, 4, 2f, LineC);
        }

        static void ArtPrivacy(Graphics g)
        {
            FR(g, 50, 6, 86, 72, 12f, Panel);
            SR(g, 50, 6, 86, 72, 12f, LineC, 1f);
            Bubble(g, 60, 16, 42, 22, Blue, Color.Transparent, true);
            T(g, "聊天", F65, Ink, 60, 16, 42, 22, StringAlignment.Center);
            Bubble(g, 86, 28, 40, 14, Panel2, LineC, false);
            // 大锁
            using (Pen p = new Pen(Accent, 2.6f)) g.DrawArc(p, 79, 40, 24, 24, 180, 180);
            FR(g, 74, 50, 34, 22, 6f, Accent);
            Dot(g, 91, 59, 3f, Ink);
            FR(g, 89.5f, 60, 3, 6, 1.5f, Ink);
            // 本机硬盘
            FR(g, 8, 38, 32, 24, 6f, Panel2);
            SR(g, 8, 38, 32, 24, 6f, Green, 1f);
            FR(g, 13, 54, 22, 3, 1.5f, LineC);
            Dot(g, 33, 45, 2.5f, Green);
            // 盾牌
            PointF[] sh = { new PointF(156, 20), new PointF(174, 27), new PointF(172, 48), new PointF(156, 62), new PointF(140, 48), new PointF(138, 27) };
            using (SolidBrush b = new SolidBrush(Panel2)) g.FillPolygon(b, sh);
            using (Pen p = new Pen(Green, 1.4f)) g.DrawPolygon(p, sh);
            Check(g, 147, 31, 18, Green, 2f);
        }

        static void ArtCompat(Graphics g)
        {
            Bubble(g, 6, 18, 66, 32, Panel, Blue, true);
            T(g, "格格传书", F8B, Txt, 6, 18, 66, 32, StringAlignment.Center);
            Bubble(g, 114, 18, 66, 32, Panel, Accent, false);
            T(g, "飞秋 / 内网通", F7B, Txt, 112, 18, 70, 32, StringAlignment.Center);
            Ln(g, 78, 29, 108, 29, Blue, 1.6f);
            using (SolidBrush b = new SolidBrush(Blue)) g.FillPolygon(b, new PointF[] { new PointF(108, 29), new PointF(101, 25), new PointF(101, 33) });
            Ln(g, 108, 41, 78, 41, Accent, 1.6f);
            using (SolidBrush b = new SolidBrush(Accent)) g.FillPolygon(b, new PointF[] { new PointF(78, 41), new PointF(85, 37), new PointF(85, 45) });
            string[] ports = { "UDP 2425", "TCP 2425", "UDP 2426" };
            for (int i = 0; i < 3; i++)
            {
                float x = 6 + i * 61;
                FR(g, x, 62, 56, 15, 7.5f, Panel2);
                T(g, ports[i], F65, i == 2 ? Accent : Dim, x, 62, 56, 15, StringAlignment.Center);
            }
        }

        static void ArtLan(Graphics g)
        {
            Screen(g, 5, 12, 58, 36, true);
            Screen(g, 123, 12, 58, 36, true);
            FR(g, 81, 19, 24, 18, 5f, Panel2);
            SR(g, 81, 19, 24, 18, 5f, Accent, 1f);
            Dot(g, 89, 28, 2.3f, Green);
            Dot(g, 97, 28, 2.3f, Accent);
            Ln(g, 63, 30, 81, 28, LineC, 1.4f);
            Ln(g, 105, 28, 123, 30, LineC, 1.4f);
            Ln(g, 93, 37, 93, 58, LineC, 1.4f);
            // 防火墙砖墙 + 勾
            FR(g, 69, 56, 48, 18, 4f, Panel);
            SR(g, 69, 56, 48, 18, 4f, Green, 1f);
            Ln(g, 69, 62, 117, 62, LineC, 1f);
            Ln(g, 69, 68, 117, 68, LineC, 1f);
            Ln(g, 85, 56, 85, 62, LineC, 1f);
            Ln(g, 101, 56, 101, 62, LineC, 1f);
            Ln(g, 77, 62, 77, 68, LineC, 1f);
            Ln(g, 93, 62, 93, 68, LineC, 1f);
            Ln(g, 109, 62, 109, 68, LineC, 1f);
            Dot(g, 122, 57, 7f, Green);
            Check(g, 117.5f, 53.5f, 9f, Ink, 1.6f);
        }

        static void ArtLanCheck(Graphics g)
        {
            FR(g, 16, 8, 154, 68, 12f, Panel);
            SR(g, 16, 8, 154, 68, 12f, LineC, 1f);
            // 两个节点同网段
            Screen(g, 28, 18, 50, 30, false);
            Screen(g, 108, 18, 50, 30, false);
            T(g, "A", F8B, Accent, 28, 24, 50, 18, StringAlignment.Center);
            T(g, "B", F8B, Accent, 108, 24, 50, 18, StringAlignment.Center);
            Ln(g, 78, 32, 108, 32, Green, 1.8f);
            Dot(g, 93, 32, 5f, Green);
            Check(g, 88.5f, 28.5f, 9f, Ink, 1.6f);
            FR(g, 48, 56, 90, 13, 6.5f, Panel2);
            FR(g, 54, 60, 26, 5, 2.5f, Green);
            FR(g, 84, 60, 20, 5, 2.5f, Accent);
            FR(g, 108, 60, 22, 5, 2.5f, Blue);
        }

        static void ArtGuide(Graphics g)
        {
            FR(g, 10, 8, 104, 68, 10f, Panel);
            SR(g, 10, 8, 104, 68, 10f, LineC, 1f);
            Dot(g, 30, 30, 13f, Panel2);
            Ring(g, 30, 30, 13f, Accent, 1.2f);
            Person(g, 30, 31, 20f, Txt);
            FR(g, 50, 20, 50, 14, 5f, Panel2);
            T(g, "昵称", F65, Dim, 55, 20, 40, 14);
            FR(g, 22, 50, 78, 6, 3f, Panel2);
            FR(g, 22, 62, 54, 6, 3f, LineC);
            // +20 徽章
            FR(g, 122, 22, 54, 26, 13f, Accent);
            T(g, "+20", F10B, Ink, 122, 22, 54, 26, StringAlignment.Center);
            Star(g, 166, 15, 6f, Accent);
            Star(g, 130, 60, 4.5f, Blue);
            T(g, "积分", F7B, Accent, 126, 54, 46, 14, StringAlignment.Center);
        }

        static void ArtSkin(Graphics g)
        {
            FR(g, 8, 8, 114, 68, 10f, Panel);
            SR(g, 8, 8, 114, 68, 10f, LineC, 1f);
            Color[] cols = { Rose, Green, Blue, Violet, Accent, Orange };
            for (int i = 0; i < 6; i++)
            {
                float x = 16 + (i % 3) * 33, y = 16 + (i / 3) * 28;
                FR(g, x, y, 26, 21, 6f, Color.FromArgb(255, 44, 52, 68));
                SR(g, x, y, 26, 21, 6f, Color.FromArgb(150, cols[i]), 1f);
                if (i % 3 == 0) Star(g, x + 13, y + 10.5f, 6f, cols[i]);
                else if (i % 3 == 1) Flower(g, x + 13, y + 10.5f, 6f, cols[i], Txt);
                else Dot(g, x + 13, y + 10.5f, 5f, cols[i]);
            }
            // 液态玻璃叠层
            FR(g, 86, 16, 46, 52, 10f, Color.FromArgb(66, 255, 255, 255));
            SR(g, 86, 16, 46, 52, 10f, Color.FromArgb(200, 255, 255, 255), 1f);
            using (Pen p = new Pen(Accent, 2f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, 142, 38, 26, 26, 180, 90);
            }
            Dot(g, 162, 64, 5f, Accent);
            T(g, "玻璃 · 圆角", F65, Txt, 90, 32, 40, 20, StringAlignment.Center);
        }

        static void ArtPalette(Graphics g)
        {
            Color[] cols = { Snow, Color.FromArgb(166, 214, 120), Color.FromArgb(130, 178, 232), Rose, Color.FromArgb(226, 188, 142) };
            for (int i = 0; i < 5; i++)
            {
                float cx = 26 + i * 26;
                Dot(g, cx, 38, 17f, Panel);
                Dot(g, cx, 38, 14f, cols[i]);
                if (i == 2) Ring(g, cx, 38, 16.5f, Accent, 1.8f);
            }
            // 画笔
            Ln(g, 154, 62, 172, 22, Accent, 3f);
            using (SolidBrush b = new SolidBrush(Rose)) g.FillPolygon(b, new PointF[] { new PointF(151, 66), new PointF(148, 74), new PointF(158, 66) });
            Dot(g, 160, 16, 3f, Accent);
            T(g, "5 套经典 · 5 套五行 · 5 套纯色", F65, Dim, 12, 66, 160, 12, StringAlignment.Center);
        }

        static void ArtWidget(Graphics g)
        {
            using (GraphicsPath gp = RoundPath(6, 8, 174, 68, 12f))
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(6, 8, 174, 68), Color.FromArgb(255, 40, 58, 86), Color.FromArgb(255, 24, 30, 44), 25f))
                g.FillPath(lb, gp);
            SR(g, 6, 8, 174, 68, 12f, LineC, 1f);
            // 挂件胶囊
            FR(g, 46, 16, 94, 28, 14f, Color.FromArgb(235, 26, 33, 46));
            SR(g, 46, 16, 94, 28, 14f, Accent, 1f);
            Dot(g, 61, 30, 8f, Accent);
            FR(g, 75, 24, 34, 5, 2.5f, Txt);
            FR(g, 75, 34, 48, 4, 2f, Dim);
            Ring(g, 128, 30, 5f, Blue, 1.3f);
            // 挂绳
            Ln(g, 62, 10, 62, 16, Accent, 1.4f);
            Ln(g, 122, 10, 122, 16, Accent, 1.4f);
            // 右键菜单
            FR(g, 110, 47, 50, 26, 6f, Panel);
            SR(g, 110, 47, 50, 26, 6f, LineC, 1f);
            Ln(g, 116, 54, 150, 54, Dim, 1.6f);
            Ln(g, 116, 60, 142, 60, Dim, 1.6f);
            Ln(g, 116, 66, 136, 66, Accent, 1.6f);
        }

        static void ArtMagnet(Graphics g)
        {
            // U 形磁铁
            using (Pen p = new Pen(Rose, 9f))
            {
                p.StartCap = LineCap.Flat; p.EndCap = LineCap.Flat;
                g.DrawArc(p, 12, 14, 34, 34, 0, 180);
            }
            Ln(g, 16.5f, 31, 16.5f, 15, Rose, 9f);
            Ln(g, 41.5f, 31, 41.5f, 15, Rose, 9f);
            Ln(g, 16.5f, 15, 16.5f, 22, Txt, 9f);
            Ln(g, 41.5f, 15, 41.5f, 22, Txt, 9f);
            Ln(g, 16.5f, 22, 16.5f, 25, Accent, 9f);
            Ln(g, 41.5f, 22, 41.5f, 25, Accent, 9f);
            // 下载统计卡
            FR(g, 68, 10, 112, 64, 10f, Panel);
            SR(g, 68, 10, 112, 64, 10f, LineC, 1f);
            T(g, "均速 12.3 MB/s", F8B, Accent, 77, 16, 94, 14);
            T(g, "总用时 08:21", F7, Dim, 77, 30, 94, 12);
            FR(g, 77, 46, 94, 7, 3.5f, Panel2);
            FR(g, 77, 46, 72, 7, 3.5f, Green);
            FR(g, 77, 59, 42, 5, 2.5f, LineC);
            Check(g, 158, 48, 10f, Green, 1.8f);
        }

        static void ArtTrash(Graphics g)
        {
            FR(g, 8, 12, 80, 60, 10f, Panel);
            SR(g, 8, 12, 80, 60, 10f, LineC, 1f);
            MiniFile(g, 20, 22, 26, 30, Accent);
            T(g, "已下载", F65, Dim, 52, 22, 32, 14);
            Check(g, 52, 34, 14f, Green, 2f);
            FR(g, 20, 58, 56, 5, 2.5f, Panel2);
            FR(g, 20, 58, 56, 5, 2.5f, Green);
            // 删除箭头
            using (Pen p = new Pen(Rose, 1.8f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, 94, 42, 114, 42);
                g.DrawLines(p, new PointF[] { new PointF(108, 36), new PointF(114, 42), new PointF(108, 48) });
            }
            // 垃圾桶
            FR(g, 128, 24, 36, 7, 3f, Rose);
            using (SolidBrush b = new SolidBrush(Panel)) g.FillPolygon(b, new PointF[] { new PointF(132, 33), new PointF(160, 33), new PointF(156, 68), new PointF(136, 68) });
            using (Pen p = new Pen(Rose, 1.5f)) g.DrawPolygon(p, new PointF[] { new PointF(132, 33), new PointF(160, 33), new PointF(156, 68), new PointF(136, 68) });
            Ln(g, 141, 40, 141, 61, LineC, 1.4f);
            Ln(g, 147, 40, 147, 61, LineC, 1.4f);
            Ln(g, 153, 40, 153, 61, LineC, 1.4f);
            FR(g, 141, 17, 10, 7, 3f, Rose);
        }

        static void ArtBox(Graphics g)
        {
            FR(g, 58, 26, 70, 46, 10f, Panel);
            SR(g, 58, 26, 70, 46, 10f, LineC, 1f);
            using (Pen p = new Pen(Accent, 2.2f)) g.DrawArc(p, 78, 16, 30, 22, 180, 180);
            T(g, "宝盒", F8B, Txt, 58, 38, 70, 22, StringAlignment.Center);
            Color[] cols = { Blue, Rose, Green, Violet };
            float[] xs = { 20, 150, 20, 150 };
            float[] ys = { 18, 18, 60, 60 };
            Ln(g, 38, 28, 62, 36, LineC, 1f);
            Ln(g, 148, 28, 124, 36, LineC, 1f);
            Ln(g, 38, 60, 62, 52, LineC, 1f);
            Ln(g, 148, 60, 124, 52, LineC, 1f);
            for (int i = 0; i < 4; i++)
            {
                Dot(g, xs[i], ys[i], 13f, Panel2);
                Ring(g, xs[i], ys[i], 13f, cols[i], 1.3f);
            }
            // 音乐符号
            Dot(g, 17, 22, 3.5f, Blue);
            Ln(g, 20, 21, 20, 11, Blue, 1.8f);
            Ln(g, 20, 11, 27, 13, Blue, 1.8f);
            // 磁铁小图标
            using (Pen p = new Pen(Rose, 3f)) g.DrawArc(p, 144, 12, 12, 12, 0, 180);
            Ln(g, 145.5f, 18, 145.5f, 12, Rose, 3f);
            Ln(g, 154.5f, 18, 154.5f, 12, Rose, 3f);
            // 日历
            FR(g, 14, 55, 13, 11, 2f, Green);
            T(g, "日", F65, Ink, 14, 55, 13, 11, StringAlignment.Center);
            // 音符
            Dot(g, 147, 64, 3.5f, Violet);
            Ln(g, 150, 63, 150, 53, Violet, 1.8f);
            Ln(g, 150, 53, 157, 55, Violet, 1.8f);
        }

        static void ArtPoints(Graphics g)
        {
            Flower(g, 44, 42, 27f, Rose, Accent);
            FR(g, 86, 14, 58, 24, 12f, Accent);
            T(g, "+20", F10B, Ink, 86, 14, 58, 24, StringAlignment.Center);
            FR(g, 86, 46, 86, 9, 4.5f, Panel2);
            FR(g, 86, 46, 50, 9, 4.5f, Green);
            Dot(g, 112, 50.5f, 3f, Txt);
            Dot(g, 138, 50.5f, 3f, LineC);
            Dot(g, 162, 50.5f, 3f, LineC);
            Star(g, 158, 26, 6f, Accent);
            T(g, "3440", F7B, Accent, 100, 64, 60, 14, StringAlignment.Center);
        }

        static void ArtBonus(Graphics g)
        {
            // 礼盒
            FR(g, 36, 30, 72, 42, 8f, Panel);
            SR(g, 36, 30, 72, 42, 8f, Accent, 1.2f);
            FR(g, 30, 22, 84, 16, 6f, Panel2);
            SR(g, 30, 22, 84, 16, 6f, Accent, 1.2f);
            FR(g, 66, 22, 12, 50, 2f, Accent);
            using (Pen p = new Pen(Accent, 2.2f))
            {
                g.DrawArc(p, 50, 9, 20, 16, 200, 220);
                g.DrawArc(p, 68, 9, 20, 16, 120, 220);
            }
            FR(g, 126, 14, 52, 26, 13f, Accent);
            T(g, "×1.2", F9B, Ink, 126, 14, 52, 26, StringAlignment.Center);
            T(g, "双旦加成", F7, Dim, 126, 46, 52, 14, StringAlignment.Center);
            // 雪花
            float cx = 152, cy = 66;
            for (int i = 0; i < 3; i++)
            {
                double a = i * Math.PI / 3;
                Ln(g, cx - (float)Math.Cos(a) * 7, cy - (float)Math.Sin(a) * 7, cx + (float)Math.Cos(a) * 7, cy + (float)Math.Sin(a) * 7, Blue, 1.4f);
            }
            Star(g, 24, 18, 5f, Accent);
        }

        static void ArtRedeem(Graphics g)
        {
            Color[] cols = { Rose, Green, Blue, Accent };
            string[] letters = { "A", "B", "C", "D" };
            for (int i = 0; i < 4; i++)
            {
                float x = 6 + i * 45;
                FR(g, x, 14, 39, 56, 8f, i == 0 ? Color.FromArgb(255, 52, 45, 30) : Panel);
                SR(g, x, 14, 39, 56, 8f, i == 0 ? Accent : LineC, i == 0 ? 1.5f : 1f);
                T(g, letters[i], F10B, cols[i], x, 19, 39, 16, StringAlignment.Center);
                if (i == 0) Smile(g, x + 19.5f, 46, 8f, cols[i], false);
                else if (i == 1) { FR(g, x + 12, 39, 15, 12, 3f, Panel2); SR(g, x + 12, 39, 15, 12, 3f, cols[i], 1.2f); }
                else if (i == 2) { Dot(g, x + 19.5f, 45, 7f, Panel2); Ring(g, x + 19.5f, 45, 7f, cols[i], 1.4f); Check(g, x + 15.5f, 41, 8f, cols[i], 1.5f); }
                else { using (SolidBrush b = new SolidBrush(cols[i])) g.FillPolygon(b, new PointF[] { new PointF(x + 19.5f, 37), new PointF(x + 27, 50), new PointF(x + 12, 50) }); }
                FR(g, x + 9, 60, 21, 4, 2f, i == 0 ? Accent : LineC);
            }
        }

        static void ArtBoost(Graphics g)
        {
            using (Pen p = new Pen(Panel2, 9f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, 14, 22, 78, 78, 180, 180);
            }
            using (Pen p = new Pen(Accent, 6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, 14, 22, 78, 78, 180, 105);
            }
            Ln(g, 53, 61, 80, 32, Txt, 2f);
            Dot(g, 53, 61, 5f, Accent);
            T(g, "×2", F14B, Accent, 106, 18, 66, 26, StringAlignment.Center);
            T(g, "最高倍率", F65, Dim, 104, 42, 70, 12, StringAlignment.Center);
            for (int i = 0; i < 3; i++)
            {
                FR(g, 110 + i * 6, 60 - i * 5, 38 - i * 12, 7, 3.5f, i == 2 ? Accent : Panel2);
            }
        }

        static void ArtGgwr(Graphics g)
        {
            FR(g, 18, 8, 66, 68, 10f, Panel);
            SR(g, 18, 8, 66, 68, 10f, Accent, 1.5f);
            using (SolidBrush b = new SolidBrush(Accent)) g.FillPolygon(b, new PointF[] { new PointF(68, 8), new PointF(84, 24), new PointF(68, 24) });
            using (Pen p = new Pen(Accent, 2.6f)) g.DrawArc(p, 39, 28, 24, 24, 180, 180);
            FR(g, 34, 38, 34, 24, 6f, Accent);
            Dot(g, 51, 48, 3.2f, Ink);
            FR(g, 49.5f, 49, 3, 7, 1.5f, Ink);
            FR(g, 104, 10, 52, 19, 6f, Panel2);
            SR(g, 104, 10, 52, 19, 6f, Blue, 1f);
            T(g, "AES-256", F7B, Blue, 104, 10, 52, 19, StringAlignment.Center);
            FR(g, 104, 33, 62, 19, 6f, Panel2);
            SR(g, 104, 33, 62, 19, 6f, Green, 1f);
            T(g, "HMAC", F7B, Green, 104, 33, 62, 19, StringAlignment.Center);
            FR(g, 104, 56, 52, 19, 6f, Panel2);
            SR(g, 104, 56, 52, 19, 6f, Rose, 1f);
            T(g, "本机指纹", F65, Rose, 104, 56, 52, 19, StringAlignment.Center);
        }

        static void ArtShield(Graphics g)
        {
            PointF[] sh = { new PointF(46, 7), new PointF(78, 18), new PointF(74, 48), new PointF(46, 74), new PointF(18, 48), new PointF(14, 18) };
            using (SolidBrush b = new SolidBrush(Panel)) g.FillPolygon(b, sh);
            using (Pen p = new Pen(Accent, 2f)) g.DrawPolygon(p, sh);
            Check(g, 31, 30, 28f, Green, 3f);
            string[] labels = { "ZIP", "JSON", "过期包" };
            for (int i = 0; i < 3; i++)
            {
                float y = 14 + i * 21;
                FR(g, 92, y, 84, 16, 5f, Panel2);
                MiniFile(g, 98, y + 3, 10, 11, Rose);
                T(g, labels[i], F65, Dim, 113, y, 42, 16);
                Ln(g, 148, y + 4, 168, y + 12, Rose, 1.6f);
                Ln(g, 148, y + 12, 168, y + 4, Rose, 1.6f);
            }
        }

        static void ArtEmoji(Graphics g)
        {
            FR(g, 140, 4, 40, 15, 7.5f, Accent);
            T(g, "48+8", F65, Ink, 140, 4, 40, 15, StringAlignment.Center);
            Color[] cols = { Accent, Rose, Blue, Green, Violet, Orange, Rose, Blue };
            for (int i = 0; i < 8; i++)
            {
                float x = 23 + (i % 4) * 34;
                float y = 34 + (i / 4) * 32;
                Smile(g, x, y, 11f, cols[i], i == 0);
            }
        }

        static void ArtFaq(Graphics g)
        {
            FR(g, 16, 10, 96, 62, 10f, Panel);
            SR(g, 16, 10, 96, 62, 10f, LineC, 1f);
            FR(g, 52, 20, 104, 58, 10f, Panel2);
            SR(g, 52, 20, 104, 58, 10f, Accent, 1.2f);
            T(g, "?", F14B, Accent, 62, 28, 26, 30, StringAlignment.Center);
            FR(g, 92, 30, 52, 6, 3f, Txt);
            FR(g, 92, 42, 38, 6, 3f, Dim);
            Dot(g, 137, 62, 9f, Green);
            Check(g, 131.5f, 57, 11f, Ink, 1.8f);
            Dot(g, 26, 28, 6f, Blue);
            FR(g, 20, 42, 36, 5, 2.5f, LineC);
            FR(g, 20, 54, 24, 5, 2.5f, LineC);
        }
    }
}