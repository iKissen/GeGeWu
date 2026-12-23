using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DesktopGrids
{
    // ===================== 内置头像 · 星座（夜空徽章 + 具象星座图形）=====================
    // 12 星座以“主体形象”为准：白羊=卷角公羊、金牛=牛首、双子=双生子、巨蟹=螃蟹、狮子=狮首、
    // 处女=持麦穗少女、天秤=天平、天蝎=蝎子、射手=半人马弓箭手、摩羯=羊首鱼尾、水瓶=倒水陶瓶、双鱼=双鱼。
    // 全部图形化的矢量剪影（无文字、无字母），统一“奶油星光剪影 + 四象配色夜空徽章”风格。
    static class ConstArt
    {
        public static readonly string[] Names = { "白羊座", "金牛座", "双子座", "巨蟹座", "狮子座", "处女座", "天秤座", "天蝎座", "射手座", "摩羯座", "水瓶座", "双鱼座" };
        public static readonly string[] NamesEn = { "Aries", "Taurus", "Gemini", "Cancer", "Leo", "Virgo", "Libra", "Scorpio", "Sagittarius", "Capricorn", "Aquarius", "Pisces" };
        // 四象配色：火（橙金）/ 土（青绿）/ 风（天蓝）/ 水（紫蓝）
        static readonly Color[] Accent = {
            Color.FromArgb(238,174,96), Color.FromArgb(112,198,160), Color.FromArgb(122,186,244), Color.FromArgb(172,146,240),
            Color.FromArgb(244,158,92), Color.FromArgb(150,206,142), Color.FromArgb(138,196,248), Color.FromArgb(160,132,236),
            Color.FromArgb(244,176,96), Color.FromArgb(122,200,170), Color.FromArgb(118,190,246), Color.FromArgb(150,166,244)
        };
        static readonly Color DarkCol = Color.FromArgb(255, 22, 30, 60);

        public static string Label(int i) { return AppData.Lang == "en" ? NamesEn[i] : Names[i]; }
        public static string KeyOf(int i) { return "con" + (i + 1).ToString("00"); }
        public static int IndexOf(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length != 5 || !key.StartsWith("con")) return -1;
            int n; if (!int.TryParse(key.Substring(3), out n) || n < 1 || n > Names.Length) return -1;
            return n - 1;
        }

        class Ctx
        {
            public Graphics G;
            public float K;
            public Color Accent;
            public Brush Cream, Warm, Tint, Skin, Dark, White, Water;
        }

        // ---------- 基础绘图辅助（坐标统一 0..100，圆心 50,50） ----------
        static PointF[] P(float[] c, float k)
        {
            PointF[] pts = new PointF[c.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(c[i * 2] * k, c[i * 2 + 1] * k);
            return pts;
        }
        static GraphicsPath ClosedPath(float[] p, float k, float tension)
        {
            PointF[] pts = P(p, k);
            GraphicsPath gp = new GraphicsPath();
            if (pts.Length >= 3) gp.AddClosedCurve(pts, tension);
            else if (pts.Length == 2) gp.AddLine(pts[0], pts[1]);
            return gp;
        }
        static GraphicsPath OpenPath(float[] p, float k, float tension)
        {
            PointF[] pts = P(p, k);
            GraphicsPath gp = new GraphicsPath();
            if (pts.Length >= 3) gp.AddCurve(pts, tension);
            else if (pts.Length == 2) gp.AddLine(pts[0], pts[1]);
            return gp;
        }
        static void FillCurve(Ctx c, Brush b, float[] pts) { FillCurve(c, b, pts, 0.5f); }
        static void FillCurve(Ctx c, Brush b, float[] pts, float tension)
        {
            using (GraphicsPath gp = ClosedPath(pts, c.K, tension)) c.G.FillPath(b, gp);
        }
        static void FillPoly(Ctx c, Brush b, float[] pts)
        {
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddPolygon(P(pts, c.K));
                c.G.FillPath(b, gp);
            }
        }
        static void FillEll(Ctx c, Brush b, float cx, float cy, float rx, float ry)
        {
            c.G.FillEllipse(b, (cx - rx) * c.K, (cy - ry) * c.K, rx * 2f * c.K, ry * 2f * c.K);
        }
        static void FillRotEll(Ctx c, Brush b, float cx, float cy, float rx, float ry, float ang)
        {
            GraphicsState st = c.G.Save();
            c.G.TranslateTransform(cx * c.K, cy * c.K);
            c.G.RotateTransform(ang);
            c.G.FillEllipse(b, -rx * c.K, -ry * c.K, rx * 2f * c.K, ry * 2f * c.K);
            c.G.Restore(st);
        }
        static void Dot(Ctx c, Color col, float x, float y, float r)
        {
            using (SolidBrush b = new SolidBrush(col)) c.G.FillEllipse(b, (x - r) * c.K, (y - r) * c.K, r * 2f * c.K, r * 2f * c.K);
        }
        static void Spot(Ctx c, Color col, float cx, float cy, float rx, float ry)
        {
            using (SolidBrush b = new SolidBrush(col)) c.G.FillEllipse(b, (cx - rx) * c.K, (cy - ry) * c.K, rx * 2f * c.K, ry * 2f * c.K);
        }
        static void StrokeB(Ctx c, Brush b, float width, float[] pts)
        {
            using (GraphicsPath gp = OpenPath(pts, c.K, 0.5f))
            using (Pen pen = new Pen(b, Math.Max(1f, width * c.K)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                c.G.DrawPath(pen, gp);
            }
        }
        static void StrokeC(Ctx c, Color col, float width, float[] pts)
        {
            using (GraphicsPath gp = OpenPath(pts, c.K, 0.5f))
            using (Pen pen = new Pen(col, Math.Max(1f, width * c.K)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                c.G.DrawPath(pen, gp);
            }
        }
        static void LineC(Ctx c, Color col, float width, float[] pts)
        {
            using (Pen pen = new Pen(col, Math.Max(1f, width * c.K)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                c.G.DrawLines(pen, P(pts, c.K));
            }
        }
        static void Eye(Ctx c, float x, float y, float rx, float ry)
        {
            FillEll(c, c.Dark, x, y, rx, ry);
            FillEll(c, c.White, x - rx * 0.30f, y - ry * 0.34f, rx * 0.36f, ry * 0.36f);
        }
        static void Sparkle(Ctx c, float x, float y, float r, Color col)
        {
            using (Pen p = new Pen(Color.FromArgb(205, col), Math.Max(1f, 0.9f * c.K)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                c.G.DrawLine(p, (x - r * 2.1f) * c.K, y * c.K, (x + r * 2.1f) * c.K, y * c.K);
                c.G.DrawLine(p, x * c.K, (y - r * 2.1f) * c.K, x * c.K, (y + r * 2.1f) * c.K);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(245, 255, 252, 242)))
                c.G.FillEllipse(b, (x - r * 0.7f) * c.K, (y - r * 0.7f) * c.K, r * 1.4f * c.K, r * 1.4f * c.K);
        }

        // ---------- 夜空徽章底 ----------
        static void DrawSky(Graphics g, float k, Color accent, int index)
        {
            Color top = AvatarBadge.Mix(Color.FromArgb(255, 38, 54, 102), accent, 0.22f);
            Color bot = AvatarBadge.Mix(Color.FromArgb(255, 8, 13, 34), accent, 0.05f);
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(1.6f * k, 1.6f * k, 96.8f * k, 96.8f * k), top, bot, 64f))
                g.FillEllipse(bg, 1.6f * k, 1.6f * k, 96.8f * k, 96.8f * k);
            using (GraphicsPath gp = new GraphicsPath())
            {
                RectangleF nr = new RectangleF(8f * k, 5f * k, 84f * k, 84f * k);
                gp.AddEllipse(nr);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterPoint = new PointF(41f * k, 34f * k);
                    pg.CenterColor = Color.FromArgb(84, accent);
                    pg.SurroundColors = new Color[] { Color.FromArgb(0, accent) };
                    g.FillEllipse(pg, nr);
                }
            }
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(4f * k, 4f * k, 92f * k, 92f * k);
                g.SetClip(clip);
                using (GraphicsPath bp = new GraphicsPath())
                {
                    bp.AddCurve(new PointF[] {
                        new PointF(16 * k, 86 * k), new PointF(30 * k, 64 * k), new PointF(48 * k, 48 * k),
                        new PointF(66 * k, 34 * k), new PointF(84 * k, 16 * k) }, 0.5f);
                    using (Pen b1 = new Pen(Color.FromArgb(8, accent), 18f * k)) { b1.StartCap = LineCap.Round; b1.EndCap = LineCap.Round; g.DrawPath(b1, bp); }
                    using (Pen b2 = new Pen(Color.FromArgb(10, Color.FromArgb(190, 214, 255)), 6.5f * k)) { b2.StartCap = LineCap.Round; b2.EndCap = LineCap.Round; g.DrawPath(b2, bp); }
                }
                g.ResetClip();
            }
            for (int j = 0; j < 24; j++)
            {
                float ang = (j * 137.5f + index * 43f) * (float)Math.PI / 180f;
                float rad = 9f + ((j * 47 + index * 23) % 34);
                float sx = 50f + rad * (float)Math.Cos(ang), sy = 50f + rad * (float)Math.Sin(ang);
                float sr = 0.34f + ((j * 13 + index * 7) % 8) * 0.085f;
                int al = 55 + ((j * 29 + index * 17) % 75);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(al, 232, 240, 255)))
                    g.FillEllipse(b, (sx - sr) * k, (sy - sr) * k, sr * 2f * k, sr * 2f * k);
            }
        }
        static void DrawRing(Graphics g, float k, Color accent)
        {
            Color ringCol = AvatarBadge.Mix(accent, Color.White, 0.16f);
            using (Pen p = new Pen(Color.FromArgb(240, ringCol), 2.8f * k))
                g.DrawEllipse(p, 2f * k, 2f * k, 96f * k, 96f * k);
            using (Pen p = new Pen(Color.FromArgb(85, 245, 248, 255), 0.8f * k))
                g.DrawEllipse(p, 4.8f * k, 4.8f * k, 90.4f * k, 90.4f * k);
        }

        // ---------- 01 白羊座：卷角公羊 ----------
        static void DrawAries(Ctx c)
        {
            Color horn = AvatarBadge.Mix(Color.FromArgb(255, 252, 226, 170), c.Accent, 0.50f);
            // 一对大卷角（左右对称，由头顶向外下再向内卷）
            StrokeC(c, horn, 8.2f, new float[] { 36, 41, 27, 36, 18, 39, 14, 50, 17, 61, 26, 67, 35, 63, 36, 54, 30, 49, 24, 52 });
            StrokeC(c, horn, 8.2f, new float[] { 64, 41, 73, 36, 82, 39, 86, 50, 83, 61, 74, 67, 65, 63, 64, 54, 70, 49, 76, 52 });
            // 蓬松羊毛
            FillEll(c, c.Cream, 32, 43, 12, 12); FillEll(c, c.Cream, 38, 31, 12, 12); FillEll(c, c.Cream, 50, 26, 13, 13);
            FillEll(c, c.Cream, 62, 31, 12, 12); FillEll(c, c.Cream, 68, 43, 12, 12); FillEll(c, c.Cream, 50, 40, 15, 14);
            // 耳朵
            FillRotEll(c, c.Skin, 25, 52, 8.5f, 5f, -18); FillRotEll(c, c.Skin, 75, 52, 8.5f, 5f, 18);
            // 脸
            FillEll(c, c.Skin, 50, 54, 13.5f, 15.5f);
            // 额前羊毛卷
            FillEll(c, c.Cream, 43, 42, 5.5f, 5f); FillEll(c, c.Cream, 50, 39.5f, 6.2f, 5.5f); FillEll(c, c.Cream, 57, 42, 5.5f, 5f);
            // 五官
            Eye(c, 44, 54, 2.3f, 2.9f); Eye(c, 56, 54, 2.3f, 2.9f);
            Spot(c, Color.FromArgb(80, c.Accent), 38.5f, 61.5f, 3.2f, 2.0f); Spot(c, Color.FromArgb(80, c.Accent), 61.5f, 61.5f, 3.2f, 2.0f);
            FillCurve(c, c.Dark, new float[] { 48.6f, 59.6f, 51.4f, 59.6f, 50.6f, 61.5f, 49.4f, 61.5f });
            StrokeC(c, DarkCol, 1.4f, new float[] { 50, 61.5f, 49.2f, 64f, 46.5f, 65.5f });
            StrokeC(c, DarkCol, 1.4f, new float[] { 50, 61.5f, 50.8f, 64f, 53.5f, 65.5f });
        }

        // ---------- 02 金牛座：公牛头 ----------
        static void DrawTaurus(Ctx c)
        {
            Color horn = AvatarBadge.Mix(Color.FromArgb(255, 252, 226, 170), c.Accent, 0.50f);
            // 大牛角
            StrokeC(c, horn, 8.4f, new float[] { 36, 44, 27, 44, 20, 38, 20, 28, 24, 22 });
            StrokeC(c, horn, 8.4f, new float[] { 64, 44, 73, 44, 80, 38, 80, 28, 76, 22 });
            // 耳朵
            FillRotEll(c, c.Skin, 24, 51, 8.2f, 4.8f, -12); FillRotEll(c, c.Skin, 76, 51, 8.2f, 4.8f, 12);
            FillRotEll(c, c.Tint, 24, 51, 4.3f, 2.4f, -12); FillRotEll(c, c.Tint, 76, 51, 4.3f, 2.4f, 12);
            // 牛头
            FillCurve(c, c.Cream, new float[] { 31, 44, 38, 34, 50, 31, 62, 34, 69, 44, 73, 54, 69, 64, 60, 71, 50, 73, 40, 71, 31, 64, 27, 54 }, 0.45f);
            FillEll(c, c.Cream, 44, 32, 4.6f, 4.2f); FillEll(c, c.Cream, 50, 29, 5.2f, 4.6f); FillEll(c, c.Cream, 56, 32, 4.6f, 4.2f);
            // 口鼻
            FillEll(c, c.Skin, 50, 64.5f, 15.5f, 11f);
            FillRotEll(c, c.Dark, 43, 63, 2.5f, 1.7f, -8); FillRotEll(c, c.Dark, 57, 63, 2.5f, 1.7f, 8);
            StrokeC(c, horn, 1.8f, new float[] { 45.5f, 67.5f, 50, 71.5f, 54.5f, 67.5f });
            // 眼睛与腮红
            Eye(c, 40, 50, 2.4f, 3.0f); Eye(c, 60, 50, 2.4f, 3.0f);
            Spot(c, Color.FromArgb(70, c.Accent), 34, 58, 3.0f, 2.0f); Spot(c, Color.FromArgb(70, c.Accent), 66, 58, 3.0f, 2.0f);
        }

        // ---------- 03 双子座：并肩牵手的双生子 ----------
        static void DrawGemini(Ctx c)
        {
            // 左：奶油色
            FillEll(c, c.Cream, 34, 32, 9, 9.5f);
            FillEll(c, c.Cream, 35, 23, 4.6f, 4.2f);
            FillCurve(c, c.Cream, new float[] { 27, 46, 34, 42, 41, 44, 44, 54, 44, 68, 43, 80, 29, 81, 25, 67, 24, 55 });
            // 右：天蓝色
            FillEll(c, c.Tint, 66, 32, 9, 9.5f);
            FillEll(c, c.Tint, 74, 25, 4.6f, 4.2f);
            FillCurve(c, c.Tint, new float[] { 73, 46, 66, 42, 59, 44, 56, 54, 56, 68, 57, 80, 71, 81, 75, 67, 76, 55 });
            // 眼睛
            Eye(c, 30.5f, 32.5f, 1.7f, 2.0f); Eye(c, 37.5f, 32.5f, 1.7f, 2.0f);
            Eye(c, 62.5f, 32.5f, 1.7f, 2.0f); Eye(c, 69.5f, 32.5f, 1.7f, 2.0f);
            // 相牵的手臂
            StrokeB(c, c.Cream, 4.2f, new float[] { 41, 49, 46, 53, 50, 54 });
            StrokeB(c, c.Tint, 4.2f, new float[] { 59, 49, 54, 53, 50, 54 });
            FillEll(c, c.Cream, 50, 54.5f, 3.0f, 3.0f);
            // 头顶的星
            Sparkle(c, 50, 20, 1.9f, AvatarBadge.Mix(c.Accent, Color.White, 0.35f));
            // 衣带
            StrokeC(c, AvatarBadge.Mix(c.Accent, Color.FromArgb(255, 40, 50, 80), 0.30f), 1.7f, new float[] { 28, 62, 42, 64 });
            StrokeC(c, AvatarBadge.Mix(c.Accent, Color.FromArgb(255, 40, 50, 80), 0.30f), 1.7f, new float[] { 72, 62, 58, 64 });
        }

        // ---------- 04 巨蟹座：举钳螃蟹 ----------
        static void DrawCancer(Ctx c)
        {
            // 蟹腿
            StrokeB(c, c.Cream, 4.2f, new float[] { 36, 62, 28, 68, 23, 77 });
            StrokeB(c, c.Cream, 4.2f, new float[] { 41, 66, 34, 73, 30, 81 });
            StrokeB(c, c.Cream, 4.2f, new float[] { 46, 68, 43, 76, 41, 82 });
            StrokeB(c, c.Cream, 4.2f, new float[] { 64, 62, 72, 68, 77, 77 });
            StrokeB(c, c.Cream, 4.2f, new float[] { 59, 66, 66, 73, 70, 81 });
            StrokeB(c, c.Cream, 4.2f, new float[] { 54, 68, 57, 76, 59, 82 });
            // 蟹钳臂
            StrokeB(c, c.Cream, 5.5f, new float[] { 37, 49, 32, 41, 30, 35 });
            StrokeB(c, c.Cream, 5.5f, new float[] { 63, 49, 68, 41, 70, 35 });
            // 蟹身
            FillEll(c, c.Cream, 50, 56, 20, 14);
            // 左钳
            FillEll(c, c.Cream, 30, 34, 8, 7.2f);
            FillCurve(c, c.Cream, new float[] { 27, 29, 22, 26, 20, 22, 23, 19, 28, 24, 33, 29 });
            FillCurve(c, c.Cream, new float[] { 27, 35, 20, 35, 16, 31, 19, 27, 24, 29, 29, 35 });
            // 右钳
            FillEll(c, c.Cream, 70, 34, 8, 7.2f);
            FillCurve(c, c.Cream, new float[] { 73, 29, 78, 26, 80, 22, 77, 19, 72, 24, 67, 29 });
            FillCurve(c, c.Cream, new float[] { 73, 35, 80, 35, 84, 31, 81, 27, 76, 29, 71, 35 });
            // 眼柄与眼睛
            StrokeB(c, c.Cream, 3.2f, new float[] { 44, 46, 43, 40, 42, 37 });
            StrokeB(c, c.Cream, 3.2f, new float[] { 56, 46, 57, 40, 58, 37 });
            Eye(c, 42, 36, 2.6f, 2.6f); Eye(c, 58, 36, 2.6f, 2.6f);
            // 微笑与蟹壳小点
            StrokeC(c, DarkCol, 1.5f, new float[] { 46, 60, 50, 62.5f, 54, 60 });
            Spot(c, Color.FromArgb(80, c.Accent), 40, 51, 2.1f, 1.6f); Spot(c, Color.FromArgb(80, c.Accent), 60, 51, 2.1f, 1.6f);
        }

        // ---------- 05 狮子座：金色鬃毛狮首 ----------
        static void DrawLeo(Ctx c)
        {
            // 一圈蓬松鬃毛
            for (int j = 0; j < 12; j++)
            {
                double a = j * Math.PI / 6.0;
                float mx = 50f + 23f * (float)Math.Cos(a), my = 52f + 23f * (float)Math.Sin(a);
                FillEll(c, c.Warm, mx, my, 10.8f, 10.8f);
            }
            FillEll(c, c.Warm, 50, 52, 24, 24);
            // 耳朵
            FillEll(c, c.Cream, 33, 34, 6.8f, 6.8f); FillEll(c, c.Cream, 67, 34, 6.8f, 6.8f);
            FillEll(c, c.Tint, 33, 34, 3.4f, 3.4f); FillEll(c, c.Tint, 67, 34, 3.4f, 3.4f);
            // 狮脸
            FillEll(c, c.Cream, 50, 52, 18.5f, 19.5f);
            // 吻部
            FillEll(c, c.White, 45, 62.5f, 8.2f, 6.5f); FillEll(c, c.White, 55, 62.5f, 8.2f, 6.5f);
            // 鼻子与嘴
            FillCurve(c, c.Dark, new float[] { 45.6f, 57.4f, 54.4f, 57.4f, 50, 62.2f });
            StrokeC(c, DarkCol, 1.5f, new float[] { 50, 62, 50, 64.4f });
            StrokeC(c, DarkCol, 1.5f, new float[] { 50, 64.4f, 46.4f, 66.4f, 43.6f, 64.8f });
            StrokeC(c, DarkCol, 1.5f, new float[] { 50, 64.4f, 53.6f, 66.4f, 56.4f, 64.8f });
            // 眼睛
            Eye(c, 41.2f, 49, 2.5f, 3.0f); Eye(c, 58.8f, 49, 2.5f, 3.0f);
            // 胡须
            Color whisk = Color.FromArgb(185, 22, 30, 60);
            StrokeC(c, whisk, 1.1f, new float[] { 38, 63, 30, 61 }); StrokeC(c, whisk, 1.1f, new float[] { 38, 66, 30, 69 });
            StrokeC(c, whisk, 1.1f, new float[] { 62, 63, 70, 61 }); StrokeC(c, whisk, 1.1f, new float[] { 62, 66, 70, 69 });
        }

        // ---------- 06 处女座：手持麦穗的少女 ----------
        static void DrawVirgo(Ctx c)
        {
            Color hair = AvatarBadge.Mix(Color.FromArgb(255, 250, 228, 184), c.Accent, 0.22f);
            Color wheat = AvatarBadge.Mix(Color.FromArgb(255, 255, 232, 170), c.Accent, 0.28f);
            using (SolidBrush hb = new SolidBrush(hair))
            {
                FillEll(c, hb, 47, 31, 13.5f, 12.5f);
                StrokeB(c, hb, 5.6f, new float[] { 36, 37, 31, 48, 30, 58 });
                FillEll(c, hb, 36, 22, 5.5f, 5.0f);
            }
            // 脸
            FillEll(c, c.Skin, 49, 33, 8.6f, 9.6f);
            Eye(c, 46, 34, 1.6f, 1.9f); Eye(c, 52, 34, 1.6f, 1.9f);
            StrokeC(c, DarkCol, 1.1f, new float[] { 47.6f, 37.4f, 50, 38.6f, 52.4f, 37.4f });
            // 长裙
            FillCurve(c, c.Cream, new float[] { 43, 42, 36, 45, 35, 55, 29, 78, 39, 82, 50, 81, 61, 82, 71, 78, 65, 55, 64, 45, 57, 42 }, 0.45f);
            // 腰带
            StrokeC(c, AvatarBadge.Mix(c.Accent, Color.FromArgb(255, 30, 60, 50), 0.25f), 2.2f, new float[] { 36, 55.5f, 50, 57, 64, 55.5f });
            // 手臂与麦穗
            StrokeB(c, c.Cream, 4.6f, new float[] { 60, 48, 67, 54, 71, 49 });
            FillEll(c, c.Cream, 71, 49, 3.0f, 3.0f);
            StrokeC(c, wheat, 2.0f, new float[] { 70, 51, 75, 38, 78, 24 });
            using (SolidBrush wb = new SolidBrush(wheat))
            {
                FillRotEll(c, wb, 73.5f, 43, 2.3f, 4.0f, -10);
                FillRotEll(c, wb, 76.5f, 39, 2.3f, 4.0f, 35);
                FillRotEll(c, wb, 72.5f, 35.5f, 2.3f, 4.0f, -28);
                FillRotEll(c, wb, 76.0f, 31.5f, 2.3f, 4.0f, 35);
                FillRotEll(c, wb, 73.0f, 28.0f, 2.2f, 3.8f, -28);
                FillRotEll(c, wb, 77.0f, 24.5f, 2.2f, 4.2f, 18);
            }
        }

        // ---------- 07 天秤座：对称天平 ----------
        static void DrawLibra(Ctx c)
        {
            Color metal = Color.FromArgb(255, 255, 246, 222);
            Color chain = AvatarBadge.Mix(Color.FromArgb(255, 255, 250, 230), c.Accent, 0.30f);
            // 立柱
            StrokeC(c, metal, 4.6f, new float[] { 50, 78, 50, 30 });
            // 底座与顶饰
            FillEll(c, c.Warm, 50, 81, 14, 4.2f);
            FillEll(c, c.Warm, 50, 76.5f, 8.5f, 3.2f);
            FillEll(c, c.Warm, 50, 24.5f, 5.2f, 5.2f);
            // 横梁
            StrokeC(c, metal, 4.2f, new float[] { 20, 37, 35, 33.5f, 50, 32.5f, 65, 33.5f, 80, 37 });
            FillEll(c, c.Warm, 20, 37, 3.2f, 3.2f); FillEll(c, c.Warm, 80, 37, 3.2f, 3.2f);
            // 吊链
            StrokeC(c, chain, 1.5f, new float[] { 20, 38, 12, 56 }); StrokeC(c, chain, 1.5f, new float[] { 20, 38, 30, 56 });
            StrokeC(c, chain, 1.5f, new float[] { 80, 38, 88, 56 }); StrokeC(c, chain, 1.5f, new float[] { 80, 38, 70, 56 });
            // 秤盘
            FillCurve(c, c.Warm, new float[] { 10, 57, 21, 57, 32, 57, 29, 65, 21, 69, 13, 65 }, 0.4f);
            FillCurve(c, c.Warm, new float[] { 68, 57, 79, 57, 90, 57, 87, 65, 79, 69, 71, 65 }, 0.4f);
            StrokeC(c, Color.FromArgb(190, metal), 1.2f, new float[] { 10, 57, 32, 57 });
            StrokeC(c, Color.FromArgb(190, metal), 1.2f, new float[] { 68, 57, 90, 57 });
            // 盘心星点
            Sparkle(c, 21, 51.5f, 1.3f, AvatarBadge.Mix(c.Accent, Color.White, 0.35f));
            Sparkle(c, 79, 51.5f, 1.3f, AvatarBadge.Mix(c.Accent, Color.White, 0.35f));
        }

        // ---------- 08 天蝎座：卷尾毒针蝎子 ----------
        static void DrawScorpio(Ctx c)
        {
            // 步足
            StrokeB(c, c.Cream, 3.8f, new float[] { 40, 65, 36, 73, 32, 80 });
            StrokeB(c, c.Cream, 3.8f, new float[] { 47, 67, 45, 75, 42, 82 });
            StrokeB(c, c.Cream, 3.8f, new float[] { 55, 67, 55, 75, 54, 82 });
            StrokeB(c, c.Cream, 3.8f, new float[] { 62, 65, 65, 73, 66, 80 });
            // 高卷尾与毒针
            StrokeB(c, c.Cream, 6.4f, new float[] { 62, 59, 70, 57, 77, 50, 80, 40, 76, 31, 68, 25, 60, 26 });
            FillCurve(c, c.Warm, new float[] { 59, 22, 64, 25, 63, 31, 55, 36, 50, 38, 54, 31, 56, 26 });
            // 头胸与腹节
            FillEll(c, c.Cream, 40, 58, 12.5f, 10);
            FillEll(c, c.Cream, 50, 59, 10.5f, 9.0f);
            FillEll(c, c.Cream, 59, 58, 9, 8);
            FillEll(c, c.Cream, 67, 56, 7, 6.5f);
            Color seg = AvatarBadge.Mix(c.Accent, Color.FromArgb(255, 30, 30, 60), 0.40f);
            StrokeC(c, seg, 1.2f, new float[] { 46, 52, 45, 60, 47, 66 });
            StrokeC(c, seg, 1.2f, new float[] { 54, 52, 53, 60, 55, 66 });
            StrokeC(c, seg, 1.2f, new float[] { 62, 52, 61, 60, 62, 64 });
            // 双钳臂
            StrokeB(c, c.Cream, 5.2f, new float[] { 33, 54, 26, 47, 23, 41 });
            StrokeB(c, c.Cream, 5.2f, new float[] { 33, 62, 27, 68, 23, 72 });
            // 上钳
            FillRotEll(c, c.Cream, 22, 36, 7.6f, 6.6f, -30);
            FillCurve(c, c.Cream, new float[] { 22, 31, 18, 28, 17, 24, 21, 22, 25, 27, 27, 32 });
            FillCurve(c, c.Cream, new float[] { 25, 36, 18, 36, 14, 32, 17, 28, 22, 30, 26, 35 });
            // 下钳
            FillRotEll(c, c.Cream, 22, 71, 7.2f, 6.2f, 25);
            FillCurve(c, c.Cream, new float[] { 21, 66, 16, 66, 13, 70, 15, 74, 20, 73, 24, 69 });
            FillCurve(c, c.Cream, new float[] { 24, 74, 21, 80, 24, 82, 29, 80, 28, 75, 24, 72 });
            // 眼睛
            Dot(c, DarkCol, 34, 55.5f, 1.4f); Dot(c, DarkCol, 34, 60.5f, 1.4f);
        }

        // ---------- 09 射手座：半人马弓箭手 ----------
        static void DrawSagittarius(Ctx c)
        {
            Color gold = AvatarBadge.Mix(Color.FromArgb(255, 255, 234, 176), c.Accent, 0.38f);
            // 马尾
            StrokeC(c, gold, 4.6f, new float[] { 24, 59, 15, 57, 11, 49, 13, 41, 18, 36 });
            // 四条马腿
            StrokeB(c, c.Cream, 4.8f, new float[] { 30, 68, 26, 76, 25, 82 });
            StrokeB(c, c.Cream, 4.8f, new float[] { 38, 70, 36, 77, 34, 82 });
            StrokeB(c, c.Cream, 4.8f, new float[] { 50, 70, 52, 77, 53, 82 });
            StrokeB(c, c.Cream, 4.8f, new float[] { 58, 68, 60, 76, 61, 81 });
            // 马身
            FillEll(c, c.Cream, 44, 62, 20, 12);
            // 人躯与头
            FillCurve(c, c.Cream, new float[] { 43, 56, 44, 45, 47, 36, 54, 34, 58, 39, 59, 47, 57, 56 }, 0.5f);
            FillEll(c, c.Warm, 53, 23, 8.2f, 4.8f);
            FillEll(c, c.Skin, 55, 28, 7.8f, 8.2f);
            Eye(c, 58.5f, 27.5f, 1.5f, 1.8f);
            // 持弓手臂
            StrokeB(c, c.Cream, 4.2f, new float[] { 56, 40, 64, 37, 70, 35 });
            FillEll(c, c.Skin, 70, 35, 3.0f, 3.0f);
            // 弓与箭
            StrokeC(c, gold, 3.8f, new float[] { 66, 17, 76, 23, 82, 36, 78, 49, 68, 56 });
            StrokeC(c, Color.FromArgb(165, 255, 248, 228), 1.1f, new float[] { 66, 17, 68, 56 });
            StrokeC(c, gold, 2.6f, new float[] { 57, 35, 85, 33 });
            FillPoly(c, c.Warm, new float[] { 87, 33, 78, 28.5f, 80.5f, 37 });
            StrokeC(c, gold, 2.0f, new float[] { 59, 35, 53, 31 });
            StrokeC(c, gold, 2.0f, new float[] { 59, 35, 53, 39 });
        }

        // ---------- 10 摩羯座：羊首 + 鱼尾 ----------
        static void DrawCapricorn(Ctx c)
        {
            Color horn = AvatarBadge.Mix(Color.FromArgb(255, 255, 235, 180), c.Accent, 0.35f);
            // 长弯角与耳朵
            StrokeC(c, horn, 5.6f, new float[] { 32, 31, 36, 23, 45, 19, 54, 22, 58, 30 });
            FillRotEll(c, c.Warm, 41, 36, 6.4f, 3.4f, 28);
            // 山羊头
            FillEll(c, c.Cream, 32, 41, 12, 11);
            FillEll(c, c.Cream, 23, 46, 8.5f, 6.8f);
            FillEll(c, c.Cream, 30, 48, 9, 8);
            Eye(c, 28.5f, 39.5f, 2.0f, 2.3f);
            Dot(c, DarkCol, 18.5f, 45.5f, 1.3f);
            // 山羊胡
            FillCurve(c, c.Warm, new float[] { 23, 52, 27, 53, 25, 61, 20, 56 });
            // 胸颈
            FillCurve(c, c.Cream, new float[] { 32, 48, 42, 47, 46, 54, 45, 63, 37, 66, 31, 61, 28, 53 }, 0.5f);
            // 前腿
            StrokeB(c, c.Cream, 5.0f, new float[] { 35, 63, 34, 73, 34, 81 });
            StrokeB(c, c.Cream, 5.0f, new float[] { 43, 64, 44, 73, 45, 81 });
            // 鱼尾（青绿鳞光，尾身由粗渐细，金色两瓣扇尾）
            StrokeB(c, c.Tint, 9.6f, new float[] { 41, 57, 50, 60, 60, 63, 70, 62, 77, 56, 80, 48, 80, 43 });
            FillCurve(c, c.Warm, new float[] { 80, 42, 72, 33, 75, 23, 81, 27, 85, 38 }, 0.45f);
            FillCurve(c, c.Warm, new float[] { 82, 42, 88, 35, 90, 43, 86, 52, 80, 47 }, 0.45f);
            Spot(c, Color.FromArgb(150, 235, 255, 245), 54, 61.5f, 2.2f, 1.4f);
            Spot(c, Color.FromArgb(150, 235, 255, 245), 64, 62.6f, 2.0f, 1.3f);
            Spot(c, Color.FromArgb(150, 235, 255, 245), 73, 59.5f, 1.7f, 1.2f);
        }

        // ---------- 11 水瓶座：倾斜倒水的陶瓶 ----------
        static void DrawAquarius(Ctx c)
        {
            Color gold = AvatarBadge.Mix(Color.FromArgb(255, 255, 236, 186), c.Accent, 0.40f);
            Color wave = AvatarBadge.Mix(Color.FromArgb(255, 176, 228, 255), c.Accent, 0.26f);
            // 底部水波纹
            StrokeC(c, wave, 3.6f, new float[] { 18, 78, 25, 73, 32, 78, 39, 74 });
            StrokeC(c, wave, 3.6f, new float[] { 58, 80, 66, 75, 74, 80, 81, 76 });
            // 倾斜的陶瓶（绕瓶身中心旋转 23°）
            GraphicsState st = c.G.Save();
            c.G.TranslateTransform(45 * c.K, 44 * c.K);
            c.G.RotateTransform(23f);
            c.G.TranslateTransform(-45 * c.K, -44 * c.K);
            // 双耳
            StrokeC(c, gold, 3.6f, new float[] { 35, 27, 26, 27, 21, 36, 23, 45, 32, 50 });
            StrokeC(c, gold, 3.6f, new float[] { 55, 27, 64, 27, 69, 36, 67, 45, 58, 50 });
            // 瓶身、瓶颈、瓶口、底座
            FillEll(c, c.Cream, 45, 45, 19, 15.5f);
            FillCurve(c, c.Cream, new float[] { 37, 24, 53, 24, 57, 33, 45, 36, 33, 33 }, 0.4f);
            FillEll(c, c.Warm, 45, 21.5f, 12.5f, 4.4f);
            FillEll(c, c.Dark, 45, 21.8f, 7.4f, 1.9f);
            FillEll(c, c.Warm, 45, 62.5f, 9.2f, 3.4f);
            // 瓶身水纹
            StrokeC(c, AvatarBadge.Mix(c.Accent, Color.FromArgb(255, 40, 70, 120), 0.25f), 2.4f, new float[] { 29, 45, 35, 41, 41, 45, 47, 41, 53, 45, 59, 41, 63, 44 });
            c.G.Restore(st);
            // 倾倒出的水流
            StrokeC(c, wave, 6.6f, new float[] { 58, 25, 66, 26, 74, 32, 79, 42, 78, 54, 72, 64, 62, 70 });
            StrokeC(c, Color.FromArgb(195, 236, 250, 255), 2.0f, new float[] { 60, 25, 67, 27, 73, 32 });
            StrokeC(c, wave, 3.2f, new float[] { 62, 70, 68, 67, 74, 70, 80, 66 });
            Dot(c, wave, 76, 31, 2.0f); Dot(c, wave, 82, 40, 1.6f); Dot(c, wave, 69, 65, 1.8f);
            Sparkle(c, 24, 25, 1.9f, AvatarBadge.Mix(c.Accent, Color.White, 0.40f));
        }

        // ---------- 12 双鱼座：一上一下的双鱼 ----------
        static void DrawPisces(Ctx c)
        {
            // 上鱼（朝左，奶油色）
            FillPoly(c, c.Warm, new float[] { 52, 38, 67, 26, 64, 38, 67, 49 });
            FillCurve(c, c.Warm, new float[] { 34, 29, 42, 21, 49, 28 });
            FillCurve(c, c.Cream, new float[] { 21, 38, 27, 30, 39, 27, 50, 30, 57, 38, 50, 45, 39, 48, 27, 45 }, 0.45f);
            FillCurve(c, c.Warm, new float[] { 38, 44, 46, 49, 40, 50 });
            Eye(c, 29, 36, 2.2f, 2.4f);
            StrokeC(c, DarkCol, 1.3f, new float[] { 22.5f, 39, 26, 40 });
            StrokeC(c, AvatarBadge.Mix(c.Accent, Color.FromArgb(255, 40, 40, 80), 0.20f), 1.3f, new float[] { 33, 31, 31, 38, 33, 45 });
            // 下鱼（朝右，星蓝色）
            FillPoly(c, c.Warm, new float[] { 48, 63, 33, 51, 36, 63, 33, 75 });
            FillCurve(c, c.Warm, new float[] { 66, 54, 58, 46, 51, 53 });
            FillCurve(c, c.Tint, new float[] { 79, 62, 73, 54, 61, 52, 50, 55, 43, 63, 50, 70, 61, 74, 73, 70 }, 0.45f);
            FillCurve(c, c.Warm, new float[] { 62, 71, 54, 76, 60, 78 });
            Eye(c, 71, 61, 2.2f, 2.4f);
            StrokeC(c, DarkCol, 1.3f, new float[] { 77.5f, 64, 74, 63 });
            StrokeC(c, AvatarBadge.Mix(c.Accent, Color.FromArgb(255, 40, 40, 80), 0.20f), 1.3f, new float[] { 67, 55, 69, 62, 67, 69 });
            // 两鱼之间的星芒
            Sparkle(c, 50, 50, 1.8f, AvatarBadge.Mix(c.Accent, Color.White, 0.38f));
        }

        public static Bitmap Get(int index, int size)
        {
            int px = Math.Max(8, size);
            if (index < 0 || index >= Names.Length) return new Bitmap(px, px, PixelFormat.Format32bppArgb);
            Color accent = Accent[index];
            return AvatarBadge.Render(px, delegate(Graphics g, int W)
            {
                float k = W / 100f;
                DrawSky(g, k, accent, index);
                RectangleF figRect = new RectangleF(8f * k, 10f * k, 84f * k, 80f * k);
                using (Brush cream = new LinearGradientBrush(figRect, Color.FromArgb(255, 255, 251, 238), AvatarBadge.Mix(Color.FromArgb(255, 242, 222, 180), accent, 0.22f), 68f))
                using (Brush warm = new LinearGradientBrush(figRect, Color.FromArgb(255, 255, 243, 214), AvatarBadge.Mix(Color.FromArgb(255, 238, 205, 142), accent, 0.42f), 68f))
                using (Brush tint = new LinearGradientBrush(figRect, AvatarBadge.Mix(Color.FromArgb(255, 255, 255, 255), accent, 0.32f), AvatarBadge.Mix(Color.FromArgb(255, 244, 246, 255), accent, 0.68f), 68f))
                using (Brush skin = new LinearGradientBrush(figRect, Color.FromArgb(255, 255, 243, 228), Color.FromArgb(255, 248, 214, 184), 68f))
                using (Brush dark = new SolidBrush(DarkCol))
                using (Brush white = new SolidBrush(Color.FromArgb(255, 255, 252, 242)))
                using (Brush water = new SolidBrush(AvatarBadge.Mix(Color.FromArgb(255, 174, 228, 255), accent, 0.22f)))
                {
                    Ctx c = new Ctx();
                    c.G = g; c.K = k; c.Accent = accent; c.Cream = cream; c.Warm = warm; c.Tint = tint; c.Skin = skin; c.Dark = dark; c.White = white; c.Water = water;
                    switch (index)
                    {
                        case 0: DrawAries(c); break;
                        case 1: DrawTaurus(c); break;
                        case 2: DrawGemini(c); break;
                        case 3: DrawCancer(c); break;
                        case 4: DrawLeo(c); break;
                        case 5: DrawVirgo(c); break;
                        case 6: DrawLibra(c); break;
                        case 7: DrawScorpio(c); break;
                        case 8: DrawSagittarius(c); break;
                        case 9: DrawCapricorn(c); break;
                        case 10: DrawAquarius(c); break;
                        case 11: DrawPisces(c); break;
                    }
                }
                DrawRing(g, k, accent);
            });
        }
    }
}