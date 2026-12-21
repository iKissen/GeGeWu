// 轻量二维码生成（Byte 模式，纠错等级 L，版本 1~5，容量最多 106 字节）
// 纯自写：Reed-Solomon + 矩阵布局 + 固定掩码 0 + 格式信息 BCH；用于手机扫码访问局域网网页。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;

namespace DesktopGrids
{
    static class QrCode
    {
        static readonly int[] DataCw = { 0, 19, 34, 55, 80, 108 };
        static readonly int[] EcCw = { 0, 7, 10, 15, 20, 26 };
        static readonly int[] Dim = { 0, 21, 25, 29, 33, 37 };

        class Bits
        {
            public System.Collections.Generic.List<bool> b = new System.Collections.Generic.List<bool>();
            public void Add(int val, int len)
            {
                for (int i = len - 1; i >= 0; i--) b.Add(((val >> i) & 1) != 0);
            }
        }

        public static Bitmap Render(string text, int moduleSize, int quiet)
        {
            try
            {
                if (string.IsNullOrEmpty(text)) return null;
                byte[] raw = Encoding.UTF8.GetBytes(text);
                int ver = 0;
                for (int v = 1; v <= 5; v++)
                {
                    if (12 + raw.Length * 8 <= DataCw[v] * 8) { ver = v; break; }
                }
                if (ver == 0) return null;
                int cap = DataCw[ver], ecLen = EcCw[ver], size = Dim[ver];

                Bits bw = new Bits();
                bw.Add(4, 4);                 // Byte 模式
                bw.Add(raw.Length, 8);        // 版本 1~9 用 8 位长度
                foreach (byte x in raw) bw.Add(x, 8);
                int capBits = cap * 8;
                int term = Math.Min(4, capBits - bw.b.Count);
                for (int i = 0; i < term; i++) bw.b.Add(false);
                while (bw.b.Count % 8 != 0) bw.b.Add(false);
                byte[] data = new byte[cap];
                int usedBytes = bw.b.Count / 8;
                for (int i = 0; i < usedBytes; i++)
                {
                    int v = 0;
                    for (int j = 0; j < 8; j++) v = (v << 1) | (bw.b[i * 8 + j] ? 1 : 0);
                    data[i] = (byte)v;
                }
                bool alt = false;
                for (int i = usedBytes; i < cap; i++) { data[i] = alt ? (byte)0x11 : (byte)0xEC; alt = !alt; }

                byte[] ec = ReedSolomon(data, ecLen);
                byte[] all = new byte[cap + ecLen];
                Buffer.BlockCopy(data, 0, all, 0, cap);
                Buffer.BlockCopy(ec, 0, all, cap, ecLen);

                bool[,] func = new bool[size, size];
                bool[,] mod = new bool[size, size];

                // 定位图形 + 分隔符
                DrawFinder(mod, func, 0, 0, size);
                DrawFinder(mod, func, size - 7, 0, size);
                DrawFinder(mod, func, 0, size - 7, size);
                // 时序图形
                for (int i = 0; i < size; i++)
                {
                    if (!func[6, i]) { func[6, i] = true; mod[6, i] = (i % 2 == 0); }
                    if (!func[i, 6]) { func[i, 6] = true; mod[i, 6] = (i % 2 == 0); }
                }
                // 校正图形（版本 2~5 各一个，位于右下）
                if (ver >= 2)
                {
                    int c = size - 7;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int x = c + dx, y = c + dy;
                            func[y, x] = true;
                            int m = Math.Max(Math.Abs(dx), Math.Abs(dy));
                            mod[y, x] = (m != 1);
                        }
                }
                // 格式信息区域 + 暗模块
                for (int i = 0; i <= 8; i++) { func[8, i] = true; func[i, 8] = true; }
                for (int i = 0; i < 8; i++) func[8, size - 1 - i] = true;
                for (int i = 0; i < 7; i++) func[size - 7 + i, 8] = true;
                func[size - 8, 8] = true; mod[size - 8, 8] = true;

                // 数据位按 Z 字形填入
                int bitIndex = 0;
                for (int right = size - 1; right >= 1; right -= 2)
                {
                    if (right == 6) right = 5;
                    for (int vert = 0; vert < size; vert++)
                    {
                        for (int j = 0; j < 2; j++)
                        {
                            int x = right - j;
                            bool upward = ((right + 1) & 2) == 0;
                            int y = upward ? size - 1 - vert : vert;
                            if (!func[y, x] && bitIndex < all.Length * 8)
                            {
                                mod[y, x] = ((all[bitIndex >> 3] >> (7 - (bitIndex & 7))) & 1) != 0;
                                bitIndex++;
                            }
                        }
                    }
                }

                // 固定掩码 0：(x+y)%2==0 的区域取反
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        if (!func[y, x] && ((x + y) % 2 == 0)) mod[y, x] = !mod[y, x];

                // 格式信息：ECC L = 01，掩码 0
                int dataBits = (1 << 3) | 0;
                int rem = dataBits;
                for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
                int fmt = ((dataBits << 10) | rem) ^ 0x5412;
                for (int i = 0; i <= 5; i++) SetFmt(mod, 8, i, FmtBit(fmt, i));
                SetFmt(mod, 8, 7, FmtBit(fmt, 6));
                SetFmt(mod, 8, 8, FmtBit(fmt, 7));
                SetFmt(mod, 7, 8, FmtBit(fmt, 8));
                for (int i = 9; i < 15; i++) SetFmt(mod, 14 - i, 8, FmtBit(fmt, i));
                for (int i = 0; i < 8; i++) SetFmt(mod, size - 1 - i, 8, FmtBit(fmt, i));
                for (int i = 8; i < 15; i++) SetFmt(mod, 8, size - 15 + i, FmtBit(fmt, i));

                int total = (size + quiet * 2) * moduleSize;
                Bitmap bmp = new Bitmap(total, total, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.SmoothingMode = SmoothingMode.None;
                    using (SolidBrush black = new SolidBrush(Color.FromArgb(20, 24, 32)))
                    {
                        for (int y = 0; y < size; y++)
                            for (int x = 0; x < size; x++)
                                if (mod[y, x])
                                    g.FillRectangle(black, (x + quiet) * moduleSize, (y + quiet) * moduleSize, moduleSize, moduleSize);
                    }
                }
                return bmp;
            }
            catch { return null; }
        }

        static bool FmtBit(int fmt, int i) { return ((fmt >> i) & 1) != 0; }
        static void SetFmt(bool[,] mod, int x, int y, bool v) { mod[y, x] = v; }

        static void DrawFinder(bool[,] mod, bool[,] func, int ox, int oy, int size)
        {
            for (int dy = -1; dy <= 7; dy++)
                for (int dx = -1; dx <= 7; dx++)
                {
                    int x = ox + dx, y = oy + dy;
                    if (x < 0 || y < 0 || x >= size || y >= size) continue;
                    func[y, x] = true;
                    if (dx < 0 || dy < 0 || dx > 6 || dy > 6) { mod[y, x] = false; continue; }
                    bool edge = dx == 0 || dy == 0 || dx == 6 || dy == 6;
                    bool center = dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4;
                    mod[y, x] = edge || center;
                }
        }

        static byte GfMul(byte x, byte y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        static byte[] ReedSolomon(byte[] data, int degree)
        {
            byte[] divisor = new byte[degree];
            divisor[degree - 1] = 1;
            byte root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    divisor[j] = GfMul(divisor[j], root);
                    if (j + 1 < degree) divisor[j] ^= divisor[j + 1];
                }
                root = GfMul(root, 0x02);
            }
            byte[] rem = new byte[degree];
            foreach (byte b in data)
            {
                int factor = (b ^ rem[0]) & 0xFF;
                for (int j = 0; j < degree - 1; j++) rem[j] = rem[j + 1];
                rem[degree - 1] = 0;
                for (int j = 0; j < degree; j++) rem[j] ^= GfMul(divisor[j], (byte)factor);
            }
            return rem;
        }
    }
}
