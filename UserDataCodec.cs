// 格格坞用户数据迁移包（.ggwu v2）公共实现：主程序与安装程序共用
// 包格式：GGWU-DATA2 文本外壳（PBKDF2-HMAC-SHA256 + AES-256-CBC + HMAC-SHA256），内层为 GGWU-PAY1 明文清单
// 导出时由用户设置迁移口令；导入时必须输入同一口令，口令错误 / 被篡改统一提示「口令错误或数据包无效」
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace DesktopGrids
{
    static class UserDataCrypto
    {
        public const string PkgMagic = "GGWU-DATA2";
        public const string LegacyMagic = "GGWU-DATA1";
        public const string AlgName = "PBKDF2-HMAC-SHA256|AES-256-CBC|HMAC-SHA256";
        public const int Iterations = 50000;
        public const string BadMessage = "口令错误或数据包无效";

        static byte[] RandomBytes(int n)
        {
            byte[] b = new byte[n];
            new RNGCryptoServiceProvider().GetBytes(b);
            return b;
        }

        public static string Hex(byte[] b)
        {
            StringBuilder sb = new StringBuilder(b.Length * 2);
            for (int i = 0; i < b.Length; i++) sb.Append(b[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        // PBKDF2-HMAC-SHA256（.NET 3.5 自带 Rfc2898DeriveBytes 只有 SHA1，这里手写 SHA256 版本）
        public static byte[] Pbkdf2Sha256(byte[] password, byte[] salt, int iterations, int dkLen)
        {
            int hLen = 32;
            int blocks = (dkLen + hLen - 1) / hLen;
            byte[] dk = new byte[blocks * hLen];
            using (HMACSHA256 hmac = new HMACSHA256(password))
            {
                for (int b = 1; b <= blocks; b++)
                {
                    byte[] input = new byte[salt.Length + 4];
                    Buffer.BlockCopy(salt, 0, input, 0, salt.Length);
                    input[salt.Length] = (byte)(b >> 24);
                    input[salt.Length + 1] = (byte)(b >> 16);
                    input[salt.Length + 2] = (byte)(b >> 8);
                    input[salt.Length + 3] = (byte)b;
                    byte[] u = hmac.ComputeHash(input);
                    byte[] t = (byte[])u.Clone();
                    for (int i = 1; i < iterations; i++)
                    {
                        u = hmac.ComputeHash(u);
                        for (int j = 0; j < hLen; j++) t[j] ^= u[j];
                    }
                    Buffer.BlockCopy(t, 0, dk, (b - 1) * hLen, hLen);
                }
            }
            byte[] res = new byte[dkLen];
            Buffer.BlockCopy(dk, 0, res, 0, dkLen);
            return res;
        }

        static byte[] Hmac(byte[] key, byte[] data)
        {
            using (HMACSHA256 h = new HMACSHA256(key)) return h.ComputeHash(data);
        }

        static bool FixedEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        static byte[] HexToBytes(string s)
        {
            if (s == null || s.Length % 2 != 0) return null;
            byte[] b = new byte[s.Length / 2];
            for (int i = 0; i < b.Length; i++)
            {
                int hi = HexVal(s[i * 2]), lo = HexVal(s[i * 2 + 1]);
                if (hi < 0 || lo < 0) return null;
                b[i] = (byte)((hi << 4) | lo);
            }
            return b;
        }

        static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        static void SplitKeys(string password, byte[] salt, int iterations, out byte[] encKey, out byte[] macKey)
        {
            byte[] keys = Pbkdf2Sha256(Encoding.UTF8.GetBytes(password == null ? "" : password), salt, iterations, 64);
            encKey = new byte[32]; macKey = new byte[32];
            Buffer.BlockCopy(keys, 0, encKey, 0, 32);
            Buffer.BlockCopy(keys, 32, macKey, 0, 32);
        }

        static byte[] AesRun(byte[] data, byte[] key, byte[] iv, bool encrypt)
        {
            using (RijndaelManaged aes = new RijndaelManaged())
            {
                aes.KeySize = 256; aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                aes.Key = key; aes.IV = iv;
                using (ICryptoTransform tr = encrypt ? aes.CreateEncryptor() : aes.CreateDecryptor())
                    return tr.TransformFinalBlock(data, 0, data.Length);
            }
        }

        public static string EncryptPackage(string password, string plain, out string error)
        {
            error = "";
            try
            {
                byte[] salt = RandomBytes(16), iv = RandomBytes(16);
                byte[] encKey, macKey;
                SplitKeys(password, salt, Iterations, out encKey, out macKey);
                byte[] pBytes = Encoding.UTF8.GetBytes(plain == null ? "" : plain);
                byte[] cipher = AesRun(pBytes, encKey, iv, true);
                StringBuilder body = new StringBuilder();
                body.Append(PkgMagic).Append('\n');
                body.Append("alg=").Append(AlgName).Append('\n');
                body.Append("iter=").Append(Iterations).Append('\n');
                body.Append("salt=").Append(Convert.ToBase64String(salt)).Append('\n');
                body.Append("iv=").Append(Convert.ToBase64String(iv)).Append('\n');
                body.Append("data=").Append(Convert.ToBase64String(cipher)).Append('\n');
                string mac = Hex(Hmac(macKey, Encoding.UTF8.GetBytes(body.ToString())));
                return body.ToString() + "mac=" + mac + "\n";
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        // 失败统一返回 null + BadMessage，不区分「口令错」还是「包被改过」，避免被探测
        public static string DecryptPackage(string password, string text, out string error)
        {
            error = BadMessage;
            try
            {
                if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(text)) return null;
                string norm = text.Replace("\r\n", "\n");
                if (norm.Length > 0 && norm[0] == '\uFEFF') norm = norm.Substring(1);
                string[] lines = norm.Split('\n');
                if (lines.Length < 7 || lines[0].Trim() != PkgMagic) return null;
                string alg = "", saltB = "", ivB = "", dataB = "", mac = "";
                int iter = 0;
                for (int i = 1; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = ln.Substring(0, eq).Trim();
                    string v = ln.Substring(eq + 1).Trim();
                    if (k == "alg") alg = v;
                    else if (k == "iter") { int.TryParse(v, out iter); }
                    else if (k == "salt") saltB = v;
                    else if (k == "iv") ivB = v;
                    else if (k == "data") dataB = v;
                    else if (k == "mac") mac = v;
                }
                if (alg != AlgName || iter < 1000 || iter > 500000) return null;
                if (saltB.Length == 0 || ivB.Length == 0 || dataB.Length == 0 || mac.Length != 64) return null;
                byte[] salt = Convert.FromBase64String(saltB);
                byte[] iv = Convert.FromBase64String(ivB);
                byte[] cipher = Convert.FromBase64String(dataB);
                if (salt.Length < 16 || iv.Length != 16 || cipher.Length == 0 || cipher.Length % 16 != 0) return null;
                byte[] encKey, macKey;
                SplitKeys(password, salt, iter, out encKey, out macKey);
                string body = PkgMagic + "\nalg=" + alg + "\niter=" + iter + "\nsalt=" + saltB + "\niv=" + ivB + "\ndata=" + dataB + "\n";
                byte[] want = Hmac(macKey, Encoding.UTF8.GetBytes(body));
                byte[] got = HexToBytes(mac.ToLowerInvariant());
                if (!FixedEquals(want, got)) return null;
                byte[] pBytes = AesRun(cipher, encKey, iv, false);
                return Encoding.UTF8.GetString(pBytes);
            }
            catch { return null; }
        }

        public static bool LooksLegacy(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Replace("\r\n", "\n");
            if (s.Length > 0 && s[0] == '\uFEFF') s = s.Substring(1);
            return s.StartsWith(LegacyMagic + "\n") || s.TrimEnd() == LegacyMagic;
        }
    }

    public class UserDataFile
    {
        public string Name = "";
        public string Base64 = "";
        public string Sha1 = "";
    }

    public class UserDataPackage
    {
        public const string PayMagic = "GGWU-PAY1";
        public string Id = "";
        public string Time = "";
        public List<UserDataFile> Files = new List<UserDataFile>();

        public static string Sha1Hex(string text)
        {
            using (SHA1Managed h = new SHA1Managed())
                return UserDataCrypto.Hex(h.ComputeHash(Encoding.UTF8.GetBytes(text == null ? "" : text)));
        }

        public static string NewId()
        {
            byte[] b = new byte[16];
            new RNGCryptoServiceProvider().GetBytes(b);
            return UserDataCrypto.Hex(b);
        }

        public static bool IsHexId(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 16 || s.Length > 64 || s.Length % 2 != 0) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        // 相对路径白名单：只允许 a/b/c 形式，拒绝绝对路径、盘符、.. 路径段、反斜杠与控制字符（允许文件名里含普通 .. 如 a..b.txt）
        public static bool SafeName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 260) return false;
            if (name[0] == '/' || name[0] == '\\') return false;
            if (name.Contains(":") || name.Contains("\\") || name.Contains("\t") || name.Contains("\r") || name.Contains("\n")) return false;
            string[] parts = name.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p.Length == 0 || p == "." || p == "..") return false;
                for (int j = 0; j < p.Length; j++) if (p[j] < 32) return false;
            }
            return true;
        }

        public static string Build(string id, string time, List<UserDataFile> files)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(PayMagic).Append('\n');
            sb.Append("id=").Append(id).Append('\n');
            sb.Append("ts=").Append(time).Append('\n');
            for (int i = 0; i < files.Count; i++)
            {
                UserDataFile f = files[i];
                if (!SafeName(f.Name)) continue;
                sb.Append("file=").Append(f.Name).Append('\t').Append(f.Base64).Append('\t').Append(f.Sha1).Append('\n');
            }
            return sb.ToString();
        }

        public static UserDataPackage Parse(string plain, out string error)
        {
            error = "";
            UserDataPackage pkg = new UserDataPackage();
            if (string.IsNullOrEmpty(plain)) { error = UserDataCrypto.BadMessage; return null; }
            string[] lines = plain.Replace("\r\n", "\n").Split('\n');
            if (lines.Length < 4 || lines[0] != PayMagic) { error = UserDataCrypto.BadMessage; return null; }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (ln.Length == 0) continue;
                if (ln.StartsWith("id=")) { pkg.Id = ln.Substring(3).Trim(); continue; }
                if (ln.StartsWith("ts=")) { pkg.Time = ln.Substring(3).Trim(); continue; }
                if (!ln.StartsWith("file=")) continue;
                string[] p = ln.Substring(5).Split('\t');
                if (p.Length != 3) { error = UserDataCrypto.BadMessage; return null; }
                string name = p[0];
                if (!SafeName(name) || seen.Contains(name)) { error = UserDataCrypto.BadMessage; return null; }
                if (Sha1Hex(p[1]) != p[2]) { error = UserDataCrypto.BadMessage; return null; }
                try { Convert.FromBase64String(p[1]); } catch { error = UserDataCrypto.BadMessage; return null; }
                UserDataFile f = new UserDataFile();
                f.Name = name; f.Base64 = p[1]; f.Sha1 = p[2];
                pkg.Files.Add(f);
                seen.Add(name);
            }
            if (!IsHexId(pkg.Id) || pkg.Files.Count == 0) { error = UserDataCrypto.BadMessage; return null; }
            return pkg;
        }
    }

    // 落地 / 已导入包追踪 / 头像恢复：主程序与安装程序共用同一套逻辑
    static class UserDataApply
    {
        public const string AvatarName = "profile/avatar.png";

        public static string AvatarPath(string root)
        {
            return Path.Combine(Path.Combine(root, "avatars"), "avatar.png");
        }

        static void CopyDir(string dst, string src)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(src.Length).TrimStart('\\', '/');
                string t = Path.Combine(dst, rel);
                string d = Path.GetDirectoryName(t);
                if (!string.IsNullOrEmpty(d)) Directory.CreateDirectory(d);
                File.Copy(f, t, true);
            }
        }

        // 导入前备份现有 data 目录到 Root\data_backup_时间戳（与 data 同级，不进导出包）
        public static string Backup(string root, string dataRoot)
        {
            try
            {
                if (!Directory.Exists(dataRoot)) return "";
                string bak = Path.Combine(root, "data_backup_" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                CopyDir(bak, dataRoot);
                return bak;
            }
            catch { return ""; }
        }

        public static void PatchIni(string iniFile, string key, string value)
        {
            try
            {
                List<string> lines = new List<string>();
                if (File.Exists(iniFile)) lines.AddRange(File.ReadAllLines(iniFile, Encoding.UTF8));
                bool found = false;
                for (int i = 0; i < lines.Count; i++)
                {
                    string ln = lines[i];
                    int eq = ln.IndexOf('=');
                    if (eq > 0 && ln.Substring(0, eq).Trim() == key)
                    {
                        lines[i] = key + "=" + value;
                        found = true;
                    }
                }
                if (!found) lines.Add(key + "=" + value);
                File.WriteAllLines(iniFile, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public static void ApplyFiles(UserDataPackage pkg, string root, string dataRoot, out int failed, out bool avatarRestored)
        {
            failed = 0; avatarRestored = false;
            string fullData = Path.GetFullPath(dataRoot).TrimEnd('\\') + "\\";
            foreach (UserDataFile f in pkg.Files)
            {
                try
                {
                    byte[] b = Convert.FromBase64String(f.Base64);
                    if (f.Name == AvatarName)
                    {
                        string ap = AvatarPath(root);
                        string ad = Path.GetDirectoryName(ap);
                        if (!string.IsNullOrEmpty(ad)) Directory.CreateDirectory(ad);
                        File.WriteAllBytes(ap, b);
                        avatarRestored = true;
                        continue;
                    }
                    string dst = Path.GetFullPath(Path.Combine(dataRoot, f.Name.Replace('/', Path.DirectorySeparatorChar)));
                    if (!dst.StartsWith(fullData, StringComparison.OrdinalIgnoreCase)) { failed++; continue; }
                    string dir = Path.GetDirectoryName(dst);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllBytes(dst, b);
                }
                catch { failed++; }
            }
            if (avatarRestored)
            {
                string ini = Path.Combine(dataRoot, "settings.ini");
                if (File.Exists(ini)) PatchIni(ini, "csAvatar", AvatarPath(root));
            }
        }

        static string UsedFile(string root) { return Path.Combine(root, "imported_packs.txt"); }

        public static bool IsUsed(string root, string id)
        {
            try
            {
                string uf = UsedFile(root);
                if (!File.Exists(uf) || string.IsNullOrEmpty(id)) return false;
                foreach (string ln in File.ReadAllLines(uf, Encoding.UTF8))
                    if (string.Equals(ln.Trim(), id, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            return false;
        }

        public static void MarkUsed(string root, string id)
        {
            try
            {
                if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(id)) return;
                Directory.CreateDirectory(root);
                string uf = UsedFile(root);
                if (!IsUsed(root, id)) File.AppendAllText(uf, id + "\r\n", Encoding.UTF8);
            }
            catch { }
        }
    }

    // 迁移口令输入框：单个输入框 + 显示口令勾选，回车确认，不要求重复输入；配色自动跟随浅色 / 深色主题
    public class DataPackPassForm : Form
    {
        TextBox box;
        Label err;
        string result = "";

        public string Password { get { return result; } }

        static bool SystemIsLight()
        {
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1);
                return !(v is int && (int)v == 0);
            }
            catch { return true; }
        }

        public DataPackPassForm(string caption, string prompt, string okText)
            : this(caption, prompt, okText, SystemIsLight()) { }

        public DataPackPassForm(string caption, string prompt, string okText, bool light)
        {
            Color surface = light ? Color.White : Color.FromArgb(24, 28, 37);
            Color textCol = light ? Color.FromArgb(31, 35, 41) : Color.FromArgb(238, 243, 250);
            Color subCol = light ? Color.FromArgb(96, 104, 118) : Color.FromArgb(164, 176, 196);
            Color inputBg = light ? Color.FromArgb(250, 248, 244) : Color.FromArgb(34, 37, 46);
            Color border = light ? Color.FromArgb(216, 204, 182) : Color.FromArgb(56, 60, 70);
            Color accent = light ? Color.FromArgb(169, 120, 23) : Color.FromArgb(224, 180, 84);
            Color accentText = light ? Color.White : Color.FromArgb(20, 23, 32);
            Color ghostBg = light ? Color.FromArgb(246, 243, 236) : Color.FromArgb(34, 37, 46);
            Color errCol = light ? Color.FromArgb(200, 60, 60) : Color.FromArgb(248, 128, 128);

            Text = caption;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(392, 200);
            BackColor = surface;
            ForeColor = textCol;
            Font = new Font("Microsoft YaHei", 9f);
            try { Icon = null; } catch { }

            Label tip = new Label();
            tip.Text = prompt ?? "";
            tip.ForeColor = subCol;
            tip.BackColor = surface;
            tip.SetBounds(22, 16, 348, 44);
            Controls.Add(tip);

            Panel boxWrap = new Panel();
            boxWrap.BackColor = inputBg;
            boxWrap.SetBounds(20, 64, 352, 32);
            boxWrap.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(border, 1f)) e.Graphics.DrawRectangle(p, 0, 0, boxWrap.Width - 1, boxWrap.Height - 1);
            };
            Controls.Add(boxWrap);

            box = new TextBox();
            box.UseSystemPasswordChar = true;
            box.MaxLength = 64;
            box.BorderStyle = BorderStyle.None;
            box.Font = new Font("Microsoft YaHei", 10.5f);
            box.BackColor = inputBg;
            box.ForeColor = textCol;
            box.SetBounds(10, 6, 332, 22);
            boxWrap.Controls.Add(box);

            CheckBox show = new CheckBox();
            show.Text = "显示口令";
            show.ForeColor = subCol;
            show.BackColor = surface;
            show.SetBounds(20, 104, 110, 22);
            show.CheckedChanged += delegate { box.UseSystemPasswordChar = !show.Checked; };
            Controls.Add(show);

            err = new Label();
            err.Text = "";
            err.ForeColor = errCol;
            err.BackColor = surface;
            err.SetBounds(20, 128, 352, 20);
            Controls.Add(err);

            Button ok = new Button();
            ok.Text = string.IsNullOrEmpty(okText) ? "确定" : okText;
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderSize = 0;
            ok.BackColor = accent;
            ok.ForeColor = accentText;
            ok.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            ok.Cursor = Cursors.Hand;
            ok.SetBounds(208, 154, 78, 30);
            ok.Click += delegate { Accept(); };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderSize = 1;
            cancel.FlatAppearance.BorderColor = border;
            cancel.BackColor = ghostBg;
            cancel.ForeColor = textCol;
            cancel.Cursor = Cursors.Hand;
            cancel.SetBounds(294, 154, 78, 30);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            Shown += delegate { try { box.Focus(); } catch { } };
        }

        void Accept()
        {
            string p = box.Text == null ? "" : box.Text.Trim();
            if (p.Length < 4)
            {
                err.Text = "迁移口令至少 4 位";
                box.Focus();
                return;
            }
            result = p;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}