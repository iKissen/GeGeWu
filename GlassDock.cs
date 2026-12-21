using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DesktopGrids
{
    // 统一玻璃容器（方案 B · 精简版）：所有启用方格共用一块深色烟熏玻璃壳与尺寸，不再内置功能面板。
    // · 页签 = 矢量图标 + 短名（自定义标签优先，否则取名称前 2 个汉字 / 前 4 个字母）；数量角标；hover 出全名 + 数量；> 8 个时横向滚动、两侧出箭头
    // · 常驻格（桌面文件搜索格 / 文件夹格）固定在页签最前、不可编辑；其余普通方格页签可右键：编辑标签 / 重命名 / 上移 / 下移 / 隐藏 / 解散
    // · 高度随当前页签内容自适应（320–820）
    // 关键约束：只改窗体的 Bounds / Visible，不改 GridCfg 的 X/Y/W/H，关闭时 ArrangeRight 即可原样恢复。
    class DockTab
    {
        public string Key;          // "g:"+方格名
        public string Title;        // 全名（hover 提示用）
        public string Short;        // 页签上的短名（自定义标签或默认 2 字）
        public string Icon;         // 矢量图标键：grid/folder/monitor
        public GridCfg Cfg;
    }

    static class GlassDock
    {
        static List<DockTab> tabs = new List<DockTab>();
        static List<Rectangle> tabRects = new List<Rectangle>();
        static List<int> tabRectIdx = new List<int>();
        static Rectangle tabPrevRect, tabNextRect;
        static int tabFirst = 0;
        static Dictionary<string, int> counts = new Dictionary<string, int>();
        static Dictionary<GridCfg, LayeredGrid> registry = new Dictionary<GridCfg, LayeredGrid>();
        static bool autoDark;
        static bool applying;   // 防重入：Apply 期间窗体 Show/Hide 可能再触发 AttachNew 等入口
        public static int HoverTab = -1;

        // ---- 统一版式常量（全部经 Dpi.S）----
        public static int TabTop { get { return Dpi.S(10); } }        // 页签行顶部（不再有 42px 空白带）
        public static int TabH { get { return Dpi.S(40); } }          // 页签高度
        public static int CardGap { get { return Dpi.S(10); } }       // 页签行 → 内容卡
        public static int SidePad { get { return Dpi.S(18); } }       // 内容卡左右边距
        public static int CardPad { get { return Dpi.S(12); } }       // 内容卡内边距（方格内容）
        public static int FooterH { get { return Dpi.S(44); } }       // 底部状态行
        public static int CardRadius { get { return Dpi.S(16); } }
        public static int TabRadius { get { return Dpi.S(11); } }

        // 深色烟熏玻璃 + 高对比浅色文字：亮壁纸下也能稳定可读，不再灰蒙蒙
        public static Color Text { get { return Color.FromArgb(255, 246, 249, 255); } }
        public static Color Sub { get { return Color.FromArgb(238, 190, 202, 222); } }
        public static Color Bar { get { return Color.FromArgb(225, 128, 176, 236); } }
        public static Color TileBg(bool on)
        {
            return on ? Color.FromArgb(205, Skin.BaseColor("auto")) : Color.FromArgb(120, 232, 238, 246);
        }

        // 文字阴影：先偏移 1px 画一层半透明深色，再画主色，保证在残留壁纸纹理上仍清晰
        public static void DrawText(Graphics g, string s, Font f, Color c, float x, float y)
        {
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(150, 8, 12, 20)))
                g.DrawString(s, f, sh, x + 1, y + 1);
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y);
        }

        public static void DrawText(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf)
        {
            RectangleF sr = r; sr.X += 1; sr.Y += 1;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(150, 8, 12, 20)))
                g.DrawString(s, f, sh, sr, sf);
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
        }

        public static bool On { get { return AppData.GlassDock; } }
        public static int Active { get { Ensure(); return AppData.DockActive; } }
        public static DockTab ActiveTab { get { int i = Active; return (i >= 0 && i < tabs.Count) ? tabs[i] : null; } }
        public static List<DockTab> Tabs { get { Ensure(); return tabs; } }

        // ---- 版式几何（窗口坐标）----
        // 内容卡：左右各 SidePad；顶部 = 页签行底 + CardGap；底部让出 FooterH
        public static Rectangle BodyRect(int width, int height)
        {
            int top = TabTop + TabH + CardGap;
            int bottom = height - FooterH;
            return new Rectangle(SidePad, top, Math.Max(1, width - SidePad * 2), Math.Max(1, bottom - top));
        }

        static LayeredGrid ActiveGridForm()
        {
            Ensure();
            if (AppData.DockActive < 0 || AppData.DockActive >= tabs.Count) return null;
            return GridFormOf(tabs[AppData.DockActive].Cfg);
        }

        // 方格窗体登记表（LayeredGrid 构造时登记）：不依赖 TrayApp 也能算出内容所需高度
        public static void RegisterGrid(GridCfg cfg, LayeredGrid f)
        {
            if (cfg == null || f == null) return;
            registry[cfg] = f;
        }

        static LayeredGrid GridFormOf(GridCfg cfg)
        {
            if (cfg == null) return null;
            TrayApp app = TrayApp.Current;
            LayeredGrid f = app != null ? app.FormOf(cfg) : null;
            if (f != null && !f.IsDisposed) return f;
            if (registry.TryGetValue(cfg, out f) && f != null && !f.IsDisposed) return f;
            return null;
        }

        // 当前页签需要的高度：60(页签) + 卡片内容 + 44(页脚)，夹 320..maxH
        static int PreferredHeight(int w, int maxH)
        {
            Ensure();
            int top = TabTop + TabH + CardGap;
            int cardH;
            DockTab t = (AppData.DockActive >= 0 && AppData.DockActive < tabs.Count) ? tabs[AppData.DockActive] : null;
            if (t == null) cardH = Dpi.S(220);
            else
            {
                LayeredGrid f = GridFormOf(t.Cfg);
                cardH = (f != null && !f.IsDisposed) ? f.DockCardPreferredHeight(w - SidePad * 2) : Dpi.S(260);
            }
            int h = top + cardH + FooterH;
            int minH = Dpi.S(320);
            if (h < minH) h = minH;
            if (h > maxH) h = maxH;
            return h;
        }

        static int IndexOfKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            for (int i = 0; i < tabs.Count; i++) if (tabs[i].Key == key) return i;
            return -1;
        }

        public static int IndexOfCfg(GridCfg cfg)
        {
            Ensure();
            if (cfg == null) return -1;
            for (int i = 0; i < tabs.Count; i++)
                if (tabs[i].Cfg == cfg) return i;
            return -1;
        }

        // 常驻格：桌面文件搜索格 / 文件夹格 —— 固定在最前，不可编辑、删除、排序
        public static bool IsResidentCfg(GridCfg g)
        {
            return g != null && (g.Kind == "file" || g.Kind == "folder");
        }

        // 默认短名：第一个字符是中文等非 ASCII 时取前 2 字，否则取前 4 个字母
        static string DefaultShort(string name)
        {
            string s = (name ?? "").Trim();
            if (s.Length == 0) return "";
            if (s[0] > 0x7F) return s.Length > 2 ? s.Substring(0, 2) : s;
            return s.Length > 4 ? s.Substring(0, 4) : s;
        }

        static string ShortFor(GridCfg g)
        {
            if (g.Kind == "file") return I18n.T("dockShortDesk");
            if (g.Kind == "folder") return I18n.T("dockShortFolder");
            string lab = (g.Label ?? "").Trim();     // 用户自定义标签优先
            if (lab.Length > 0) return lab;
            string s = DefaultShort(g.Name);
            return s.Length > 0 ? s : I18n.T("dockShortGrid");
        }

        static string IconFor(GridCfg g)
        {
            if (g.Kind == "file") return "monitor";
            if (g.Kind == "folder") return "folder";
            return "grid";
        }

        static void Ensure()
        {
            tabs.Clear();
            List<GridCfg> res = new List<GridCfg>(), norm = new List<GridCfg>();
            foreach (GridCfg g in AppData.Grids)
            {
                if (!g.Enabled) continue;
                if (IsResidentCfg(g)) res.Add(g); else norm.Add(g);
            }
            Comparison<GridCfg> cmp = delegate(GridCfg a, GridCfg b)
            {
                int c = a.Order.CompareTo(b.Order);
                if (c != 0) return c;
                return a.Name == b.Name ? 0 : (a.Name != null && b.Name != null && string.CompareOrdinal(a.Name, b.Name) < 0 ? -1 : 1);
            };
            res.Sort(cmp); norm.Sort(cmp);
            // 常驻格固定排在最前；普通方格按 Order 排在后面
            foreach (GridCfg g in res) tabs.Add(new DockTab { Key = "g:" + g.Name, Title = g.Name, Short = ShortFor(g), Icon = IconFor(g), Cfg = g });
            foreach (GridCfg g in norm) tabs.Add(new DockTab { Key = "g:" + g.Name, Title = g.Name, Short = ShortFor(g), Icon = IconFor(g), Cfg = g });

            // 先按持久化的 key 找（重命名/隐藏/排序后仍停在同一页签），找不到再退回下标
            int ai = IndexOfKey(AppData.DockActiveKey);
            if (ai < 0)
            {
                string oldKey = AppData.DockActiveKey ?? "";
                // 旧配置停在已去掉的面板页签（p:quick / p:time / p:ai）→ 回到第一个页签
                ai = oldKey.StartsWith("p:") ? 0 : AppData.DockActive;
                if (ai < 0) ai = 0;
                if (ai >= tabs.Count) ai = Math.Max(0, tabs.Count - 1);
            }
            AppData.DockActive = ai;
            if (tabs.Count > 0) AppData.DockActiveKey = tabs[ai].Key;
        }

        // 方格内容数变化时由 LayeredGrid 上报（画在页签角标上）
        public static void SetCount(GridCfg cfg, int n)
        {
            if (cfg == null) return;
            string k = "g:" + cfg.Name;
            int old;
            if (counts.TryGetValue(k, out old) && old == n) return;
            counts[k] = n;
        }

        public static Rectangle Rect()
        {
            Ensure();
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int m = Dpi.S(20);
            int w = Dpi.S(420);
            int maxW = wa.Width - m * 2 - Dpi.S(240);
            if (w > maxW) w = maxW;
            if (w < Dpi.S(280)) w = Dpi.S(280);
            int maxH = Math.Min(wa.Height - m * 2, Dpi.S(820));
            if (maxH < Dpi.S(300)) maxH = Math.Max(Dpi.S(200), wa.Height - m * 2);
            int h = PreferredHeight(w, maxH);
            // 高度随页签变化时锚定顶边（按最大高度算锚点），切换页签不会整体上下跳
            int y = wa.Top + (wa.Height - maxH) / 3;
            if (y + h > wa.Bottom - m) y = Math.Max(wa.Top + m, wa.Bottom - m - h);
            int x = wa.Right - m - w;
            return new Rectangle(x, y, w, h);
        }

        // 统一铺底：所有方格共用同一块玻璃
        public static void PaintGlass(Graphics g, Rectangle r, Rectangle screen, bool hovered)
        {
            int pad = Dpi.S(4);
            Rectangle rr = new Rectangle(pad, pad, r.Width - pad * 2, r.Height - pad * 2);
            int radius = Dpi.S(AppData.Glass ? AppData.GlassRadius : AppData.CardRadius);
            using (GraphicsPath gp = HubForm.RoundedPath(rr, radius))
            {
                if (AppData.Glass)
                {
                    Skin.GlassShadow(g, rr, hovered);
                    if (AppData.Skin == "none") Skin.GlassGlow(g, rr, hovered);
                }
                Color accent = Skin.BaseColor("auto");
                Skin.Paint(g, gp, rr, accent, null, "", hovered, screen);
                // 深色烟熏染层：把亮壁纸/白雾压成稳定的深玻璃底，浅色文字才看得清；
                // 保持半透明（壁纸隐约透出），不回到完全不透明的实心板。
                using (SolidBrush smoke = new SolidBrush(Color.FromArgb(148, 16, 21, 32)))
                    g.FillPath(smoke, gp);
                float gm = Skin.GlassStrength();
                Color gtint = Skin.BaseColor("auto");
                using (Pen tp = new Pen(Color.FromArgb((int)(56 * gm), gtint), Math.Max(1, Dpi.S(1))))
                    g.DrawPath(tp, gp);
                using (Pen rim = new Pen(Color.FromArgb((int)((hovered ? 158 : 108) * gm), 240, 248, 255), Math.Max(1, Dpi.S(1))))
                    g.DrawPath(rim, gp);
            }
        }

        // 液态玻璃卡片（深色烟熏版）：深蓝灰半透明渐变压住壁纸杂乱纹理 + 内侧高光边 +
        // 顶部镜面反光 + 可选 accent 染色。内容区 / 磁贴 / 页签共用。
        public static void LiquidCard(Graphics g, Rectangle r, int radius, Color accent, bool on, float strength)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath gp = HubForm.RoundedPath(r, radius))
            {
                int a1 = (int)((on ? 224 : 205) * strength);
                int a2 = (int)((on ? 200 : 176) * strength);
                using (LinearGradientBrush lg = new LinearGradientBrush(r,
                    Color.FromArgb(a1, 40, 48, 64),
                    Color.FromArgb(a2, 24, 30, 44), 90f))
                    g.FillPath(lg, gp);
                if (on)
                    using (SolidBrush ab = new SolidBrush(Color.FromArgb((int)(70 * strength), accent)))
                        g.FillPath(ab, gp);
                Rectangle ir = new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
                using (GraphicsPath ip = HubForm.RoundedPath(ir, Math.Max(2, radius - 1)))
                using (Pen hi = new Pen(Color.FromArgb((int)(132 * strength), 236, 246, 255), 1f))
                    g.DrawPath(hi, ip);
                int hh = Math.Max(2, r.Height / 5);
                Rectangle top = new Rectangle(r.X + radius, r.Y + 1, Math.Max(2, r.Width - radius * 2), hh);
                using (LinearGradientBrush mg = new LinearGradientBrush(top,
                    Color.FromArgb((int)(52 * strength), 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255), 90f))
                    g.FillRectangle(mg, top);
            }
        }

        static PointF Pt(Rectangle r, float x, float y)
        {
            return new PointF(r.X + r.Width * x, r.Y + r.Height * y);
        }

        // 页签矢量图标（14px 级别的小图标，用图形路径画，不依赖位图资源）：grid / folder / monitor
        public static void DrawTabIcon(Graphics g, string kind, Rectangle r, Color col)
        {
            float sw = Math.Max(1.3f, r.Width * 0.105f);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                using (Pen p = new Pen(col, sw))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    if (kind == "folder")
                    {
                        using (GraphicsPath fp = new GraphicsPath())
                        {
                            fp.AddLines(new PointF[] {
                                Pt(r, 0.07f, 0.84f), Pt(r, 0.07f, 0.20f), Pt(r, 0.40f, 0.20f), Pt(r, 0.50f, 0.33f),
                                Pt(r, 0.93f, 0.33f), Pt(r, 0.93f, 0.84f) });
                            fp.CloseFigure();
                            g.DrawPath(p, fp);
                        }
                    }
                    else if (kind == "monitor")
                    {
                        Rectangle scr = new Rectangle(r.X + (int)Math.Round(r.Width * 0.06f), r.Y + (int)Math.Round(r.Height * 0.12f),
                            Math.Max(2, (int)Math.Round(r.Width * 0.88f)), Math.Max(2, (int)Math.Round(r.Height * 0.56f)));
                        using (GraphicsPath mp = HubForm.RoundedPath(scr, Math.Max(1, r.Width / 8)))
                            g.DrawPath(p, mp);
                        g.DrawLine(p, Pt(r, 0.50f, 0.68f), Pt(r, 0.50f, 0.86f));
                        g.DrawLine(p, Pt(r, 0.30f, 0.90f), Pt(r, 0.70f, 0.90f));
                    }
                    else // grid
                    {
                        using (Brush b = new SolidBrush(col))
                        {
                            float s = 0.36f, a = 0.05f, c = 0.59f;
                            int rad = Math.Max(1, r.Width / 10);
                            int cx0 = r.X + (int)Math.Round(r.Width * a), cx1 = r.X + (int)Math.Round(r.Width * c);
                            int cy0 = r.Y + (int)Math.Round(r.Height * a), cy1 = r.Y + (int)Math.Round(r.Height * c);
                            int cw = Math.Max(2, (int)Math.Round(r.Width * s)), ch = Math.Max(2, (int)Math.Round(r.Height * s));
                            Rectangle[] cells = new Rectangle[] {
                                new Rectangle(cx0, cy0, cw, ch), new Rectangle(cx1, cy0, cw, ch),
                                new Rectangle(cx0, cy1, cw, ch), new Rectangle(cx1, cy1, cw, ch) };
                            foreach (Rectangle rc in cells)
                                using (GraphicsPath qp = HubForm.RoundedPath(rc, rad)) g.FillPath(b, qp);
                        }
                    }
                }
            }
            finally { g.SmoothingMode = old; }
        }

        // 页签带：图标 + 短名胶囊；激活项高亮 + 数量角标；放不下时改「图标上、短名在下」堆叠；> 8 个时两侧出箭头、可横向滚动
        public static void DrawTabs(Graphics g, int width)
        {
            Ensure();
            tabRects.Clear();
            tabRectIdx.Clear();
            tabPrevRect = Rectangle.Empty;
            tabNextRect = Rectangle.Empty;
            int pad = Dpi.S(10);
            int avail = width - pad * 2;
            int n = tabs.Count;
            if (n <= 0 || avail <= 0) return;
            int gap = Dpi.S(3);
            int minTw = Dpi.S(48);
            int tw = (avail - gap * (n - 1)) / n;
            if (tw < minTw) tw = minTw;

            bool over = (avail + gap) / (tw + gap) < n;
            int arrowW = Dpi.S(18);
            int stripX = pad, stripW = avail;
            if (over) { stripX = pad + arrowW; stripW = avail - arrowW * 2; }
            int visible = Math.Max(1, Math.Min(n, (stripW + gap) / (tw + gap)));
            if (tabFirst > n - visible) tabFirst = n - visible;
            if (tabFirst < 0) tabFirst = 0;
            if (AppData.DockActive < tabFirst) tabFirst = AppData.DockActive;
            if (AppData.DockActive >= tabFirst + visible) tabFirst = AppData.DockActive - visible + 1;
            if (tabFirst < 0) tabFirst = 0;

            if (over)
            {
                using (Pen ap = new Pen(Sub, Math.Max(1.6f, Dpi.S(2))))
                {
                    ap.StartCap = LineCap.Round; ap.EndCap = LineCap.Round;
                    int cy = TabTop + TabH / 2, r2 = Dpi.S(4);
                    if (tabFirst > 0)
                    {
                        tabPrevRect = new Rectangle(pad, TabTop, arrowW, TabH);
                        int cx = pad + arrowW / 2;
                        g.DrawLines(ap, new Point[] { new Point(cx + r2 / 2, cy - r2), new Point(cx - r2 / 2, cy), new Point(cx + r2 / 2, cy + r2) });
                    }
                    if (tabFirst + visible < n)
                    {
                        tabNextRect = new Rectangle(width - pad - arrowW, TabTop, arrowW, TabH);
                        int cx = width - pad - arrowW / 2;
                        g.DrawLines(ap, new Point[] { new Point(cx - r2 / 2, cy - r2), new Point(cx + r2 / 2, cy), new Point(cx - r2 / 2, cy + r2) });
                    }
                }
            }

            Color accent = Skin.BaseColor("auto");
            for (int j = tabFirst; j < tabFirst + visible && j < n; j++)
            {
                DockTab t = tabs[j];
                Rectangle r = new Rectangle(stripX + (j - tabFirst) * (tw + gap), TabTop, tw, TabH);
                tabRects.Add(r);
                tabRectIdx.Add(j);
                bool act = j == AppData.DockActive;
                bool hov = j == HoverTab && !act;
                LiquidCard(g, r, TabRadius, accent, act, 1f);
                if (hov)
                {
                    using (GraphicsPath hp = HubForm.RoundedPath(r, TabRadius))
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                        g.FillPath(hb, hp);
                }
                Color fg = act ? Text : (hov ? Color.FromArgb(255, 232, 240, 250) : Sub);
                using (Font f = new Font("Microsoft YaHei", AppData.Lang == "en" ? 8.4f : 8.8f, act ? FontStyle.Bold : FontStyle.Regular))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    int iconSz = Dpi.S(12);
                    int gapI = Dpi.S(3);
                    Size ts = TextRenderer.MeasureText(t.Short, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                    int total = iconSz + gapI + ts.Width;
                    if (total > r.Width - Dpi.S(6))
                    {
                        // 页签过窄（或标签较长）：图标在上、短名在下，超出部分省略号
                        DrawTabIcon(g, t.Icon, new Rectangle(r.X + (r.Width - iconSz) / 2, r.Y + Dpi.S(4), iconSz, iconSz), fg);
                        DrawText(g, t.Short, f, fg, new RectangleF(r.X + 2, r.Y + Dpi.S(19), r.Width - 4, r.Height - Dpi.S(19)), sf);
                    }
                    else
                    {
                        int x0 = r.X + (r.Width - total) / 2;
                        int cy = r.Y + r.Height / 2;
                        DrawTabIcon(g, t.Icon, new Rectangle(x0, cy - iconSz / 2, iconSz, iconSz), fg);
                        RectangleF tr = new RectangleF(x0 + iconSz + gapI, r.Y, ts.Width + Dpi.S(4), r.Height);
                        sf.Alignment = StringAlignment.Near;
                        DrawText(g, t.Short, f, fg, tr, sf);
                    }
                }
                // 角标：方格条目数（金色）
                int badge;
                if (counts.TryGetValue(t.Key, out badge) && badge > 0)
                {
                    string bs = badge > 99 ? "99" : badge.ToString();
                    using (Font fb = new Font("Microsoft YaHei", 7.5f, FontStyle.Bold))
                    {
                        int bw = Math.Max(Dpi.S(15), TextRenderer.MeasureText(bs, fb, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width + Dpi.S(8));
                        int bh = Dpi.S(15);
                        Rectangle br = new Rectangle(r.Right - bw + Dpi.S(3), r.Y - Dpi.S(3), bw, bh);
                        using (GraphicsPath bp = HubForm.RoundedPath(br, bh / 2))
                        {
                            using (SolidBrush bb = new SolidBrush(Color.FromArgb(233, 198, 125))) g.FillPath(bb, bp);
                            using (Pen bord = new Pen(Color.FromArgb(235, 16, 20, 30), Math.Max(1, Dpi.S(2)))) g.DrawPath(bord, bp);
                        }
                        using (StringFormat sb = new StringFormat())
                        {
                            sb.Alignment = StringAlignment.Center; sb.LineAlignment = StringAlignment.Center;
                            using (SolidBrush tb = new SolidBrush(Color.FromArgb(42, 28, 6)))
                                g.DrawString(bs, fb, tb, new RectangleF(br.X, br.Y, br.Width, br.Height), sb);
                        }
                    }
                }
            }
        }

        // hover 全名提示（贴在 hover 的页签下方）
        public static void DrawHoverTip(Graphics g, int width, int height)
        {
            Ensure();
            int i = HoverTab;
            if (i < 0 || i >= tabs.Count) return;
            Rectangle tr = Rectangle.Empty;
            for (int k = 0; k < tabRectIdx.Count; k++) if (tabRectIdx[k] == i) tr = tabRects[k];
            if (tr.Width == 0) return;
            DockTab t = tabs[i];
            string s = t.Title;
            int c;
            if (counts.TryGetValue(t.Key, out c)) s += " · " + I18n.F("dockItemsN", c);
            using (Font f = new Font("Microsoft YaHei", 9f))
            {
                Size ts = TextRenderer.MeasureText(s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                int pw = ts.Width + Dpi.S(20), ph = Dpi.S(26);
                int x = tr.X + tr.Width / 2 - pw / 2;
                if (x < Dpi.S(6)) x = Dpi.S(6);
                if (x + pw > width - Dpi.S(6)) x = width - Dpi.S(6) - pw;
                Rectangle tip = new Rectangle(x, tr.Bottom + Dpi.S(6), pw, ph);
                using (GraphicsPath tp = HubForm.RoundedPath(tip, Dpi.S(9)))
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(242, 10, 14, 22))) g.FillPath(b, tp);
                    using (Pen p = new Pen(Color.FromArgb(80, 236, 246, 255), 1f)) g.DrawPath(p, tp);
                }
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush b = new SolidBrush(Text)) g.DrawString(s, f, b, new RectangleF(tip.X, tip.Y, tip.Width, tip.Height), sf);
                }
            }
        }

        // 底部状态行：时间 + 今日前台时长
        public static void DrawFooter(Graphics g, int width, int height)
        {
            string foot = DateTime.Now.ToString("HH:mm") + "   ·   " +
                I18n.F("dockToday", ScreenTimeData.Fmt(ScreenTimeData.TodaySeconds()));
            using (Font ff = new Font("Microsoft YaHei", 8.6f))
                DrawText(g, foot, ff, Sub, Dpi.S(24), height - Dpi.S(38));
        }

        public static int TabHit(Point pt)
        {
            for (int i = 0; i < tabRects.Count; i++) if (tabRects[i].Contains(pt)) return tabRectIdx[i];
            return -1;
        }

        // 溢出箭头：-1 左 / +1 右 / 0 无
        public static int TabArrowHit(Point pt)
        {
            if (tabPrevRect.Width > 0 && tabPrevRect.Contains(pt)) return -1;
            if (tabNextRect.Width > 0 && tabNextRect.Contains(pt)) return 1;
            return 0;
        }

        public static void ScrollTabs(int dir)
        {
            Ensure();
            int before = tabFirst;
            tabFirst += dir;
            if (tabFirst < 0) tabFirst = 0;
            if (tabFirst > tabs.Count - 1) tabFirst = Math.Max(0, tabs.Count - 1);
            if (tabFirst == before) return;
            RepaintActive();
        }

        // 强制重画当前页签宿主（当前激活的方格窗体）
        public static void RepaintActive()
        {
            if (!On) return;
            LayeredGrid gf = ActiveGridForm();
            if (gf != null && !gf.IsDisposed) gf.Repaint();
        }

        public static void Toggle()
        {
            AppData.GlassDock = !AppData.GlassDock;
            AppData.SaveSettings();
            if (AppData.GlassDock) Apply(); else Restore();
            if (TrayApp.Current != null) TrayApp.Current.RefreshHiddenMenu();
        }

        public static void Activate(int idx)
        {
            Ensure();
            if (idx < 0 || idx >= tabs.Count) return;
            HoverTab = -1;
            AppData.DockActive = idx;
            AppData.DockActiveKey = tabs[idx].Key;
            AppData.SaveSettings();
            Apply();
        }

        // 页签被隐藏/解散后：按 key 重新对齐（找不到就落到同下标的邻近项）
        public static void OnGridRemoved()
        {
            if (!On) return;
            AppData.DockActiveKey = "";
            Ensure();
            Apply();
        }

        // 方格重命名后：key 跟着换，激活项保持在同一个方格
        public static void OnGridRenamed(GridCfg cfg)
        {
            if (!On || cfg == null) return;
            AppData.DockActiveKey = "g:" + cfg.Name;
            Apply();
        }

        // 页签标签改了：重建短名并重画
        public static void OnGridLabelChanged(GridCfg cfg)
        {
            if (!On) return;
            Ensure();
            Apply();
        }

        // 让窗体（方格 / 探针窗口）和 LayeredGrid 一样压在桌面层
        public static void PinToDesktop(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            IntPtr host = Native.DesktopHost();
            if (host == IntPtr.Zero) return;   // 找不到壁纸层句柄时不要当成 HWND_TOP 浮到最上层
            Native.SetWindowPos(hwnd, Native.WinAbove(host), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
        }

        public static void Apply()
        {
            if (!On || applying) return;
            applying = true;
            try { ApplyCore(); }
            finally { applying = false; }
        }

        // 「隐藏全部 / 显示全部」切回显示后：玻璃坞重新只显示当前页签
        public static void OnHiddenChanged()
        {
            if (!On) return;
            if (!AppData.Hidden) Apply();
        }

        static void ApplyCore()
        {
            Ensure();
            Rectangle rc = Rect();
            TrayApp app = TrayApp.Current;
            if (app == null) return;
            foreach (LayeredGrid f in app.AllForms)
            {
                if (f == null || f.IsDisposed) continue;
                int i = IndexOfCfg(f.Cfg);
                if (i < 0) { if (f.Visible) f.Hide(); continue; }
                f.StartPosition = FormStartPosition.Manual;
                f.Bounds = rc;
                bool show = i == AppData.DockActive;
                if (show)
                {
                    f.PrepareForDock();
                    if (!f.Visible) f.Show();
                    f.DockRelayout();
                    app.RaiseToFront(f);
                }
                else if (f.Visible) { f.BlurInput(); f.Hide(); }
            }
            ScreenTimeData.EnsureTimer();
        }

        // 内容变化（拖入/删除/搜索过滤/标签变化）后只同步高度与重画，不切换显隐
        public static void SyncSize()
        {
            if (!On) return;
            TrayApp app = TrayApp.Current;
            if (app == null) return;
            Rectangle rc = Rect();
            foreach (LayeredGrid f in app.AllForms)
            {
                if (f == null || f.IsDisposed || !f.Visible) continue;
                if (f.Bounds != rc) { f.Bounds = rc; f.DockRelayout(); }
            }
        }

        public static void Restore()
        {
            TrayApp app = TrayApp.Current;
            if (app != null)
            {
                foreach (LayeredGrid f in app.AllForms)
                {
                    if (f == null || f.IsDisposed) continue;
                    f.LeaveDock();
                    if (!f.Visible && f.Cfg.Enabled) f.Show();
                }
                app.ArrangeRight(false);
                app.RefreshAll();
            }
        }

        // 滚轮落在页签行上 = 横向滚动页签（WheelRouter 调用）
        public static bool HandleDockWheel(Point screenPt, int delta)
        {
            if (!On) return false;
            TrayApp app = TrayApp.Current;
            if (app == null) return false;
            foreach (LayeredGrid f in app.AllForms)
            {
                if (f == null || f.IsDisposed || !f.Visible || !f.Bounds.Contains(screenPt)) continue;
                Point lp = new Point(screenPt.X - f.Left, screenPt.Y - f.Top);
                if (lp.Y >= 0 && lp.Y <= TabTop + TabH) { ScrollTabs(delta > 0 ? -1 : 1); return true; }
                return false;
            }
            return false;
        }

        // ---- 页签编辑：常驻（文件夹方格 / 文件搜索格）固定在前面且不可编辑；普通方格页签可右键编辑 ----
        public static bool IsResident(DockTab t)
        {
            return t != null && IsResidentCfg(t.Cfg);
        }

        public static bool CanEdit(int idx)
        {
            Ensure();
            if (idx < 0 || idx >= tabs.Count) return false;
            DockTab t = tabs[idx];
            return t.Cfg != null && !IsResident(t);
        }

        // 相邻页签是否也是可编辑的普通方格（常驻格不可被挤动）
        public static bool HasEditableNeighbor(int idx, int dir)
        {
            Ensure();
            int j = idx + dir;
            if (j < 0 || j >= tabs.Count) return false;
            return tabs[j].Cfg != null && !IsResident(tabs[j]);
        }

        public static void MoveTab(int idx, int dir)
        {
            Ensure();
            if (!CanEdit(idx)) return;
            int j = idx + dir;
            if (!HasEditableNeighbor(idx, dir)) return;
            // 先把当前页签顺序固化成 Order，再交换相邻两个普通方格
            int ord = 0;
            foreach (DockTab t in tabs) if (t.Cfg != null) t.Cfg.Order = ord++;
            GridCfg a = tabs[idx].Cfg, b = tabs[j].Cfg;
            int tmp = a.Order; a.Order = b.Order; b.Order = tmp;
            AppData.Save();     // Order 存在 grids.ini
            Ensure();
            Apply();
        }

        public static void ShowTabMenu(int idx)
        {
            Ensure();
            if (idx < 0 || idx >= tabs.Count) return;
            DockTab t = tabs[idx];
            if (t.Cfg == null || IsResident(t)) return;   // 常驻格不允许编辑

            TrayApp app = TrayApp.Current;
            LayeredGrid f = app != null ? app.FormOf(t.Cfg) : null;
            ContextMenuStrip m = new ContextMenuStrip();
            Ui.StyleMenu(m);
            // 标签 = 页签上显示的短名（可自定义）；重命名 = 改方格名称与文件夹
            ToolStripMenuItem lab = new ToolStripMenuItem(I18n.T("dockEditLabel"));
            lab.Font = new Font(lab.Font, FontStyle.Bold);
            lab.Click += delegate { if (f != null && !f.IsDisposed) f.EditLabelFromTab(); };
            m.Items.Add(lab);
            m.Items.Add(I18n.T("renameGrid"), null, delegate { if (f != null && !f.IsDisposed) f.RenameFromTab(); });
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem up = new ToolStripMenuItem(I18n.T("dockMoveUp"));
            up.Enabled = HasEditableNeighbor(idx, -1);
            up.Click += delegate { MoveTab(idx, -1); };
            m.Items.Add(up);
            ToolStripMenuItem down = new ToolStripMenuItem(I18n.T("dockMoveDown"));
            down.Enabled = HasEditableNeighbor(idx, 1);
            down.Click += delegate { MoveTab(idx, 1); };
            m.Items.Add(down);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(I18n.T("dockRemoveTab"), null, delegate { if (f != null && !f.IsDisposed) f.HideFromTab(); });
            m.Items.Add(I18n.T("dissolveGrid"), null, delegate { if (f != null && !f.IsDisposed) f.DissolveFromTab(); });
            m.Show(Cursor.Position);
        }

        // 与实际分层窗渲染共用的绘制入口（也用于验证截图，保证截图即真实效果）
        public static void PaintTo(Graphics g, Rectangle r, Rectangle screen)
        {
            autoDark = AppData.Glass && AppData.GlassAutoText && AppData.Skin == "none" && Frost.Luma(screen) > 0.60;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            PaintGlass(g, r, screen, false);
            DrawTabs(g, r.Width);
            Rectangle body = BodyRect(r.Width, r.Height);
            // 深色玻璃内容区：压住壁纸纹理、承载浅色文字；保留内高光边与顶部反光
            LiquidCard(g, body, CardRadius, Skin.BaseColor("auto"), false, 0.62f);
            DrawFooter(g, r.Width, r.Height);
            DrawHoverTip(g, r.Width, r.Height);
        }

        public static Bitmap Snapshot(Rectangle rc)
        {
            Bitmap b = new Bitmap(rc.Width, rc.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(0, 0, 0, 0));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                PaintTo(g, new Rectangle(0, 0, rc.Width, rc.Height), rc);
            }
            return b;
        }
    }

    // 屏幕前台时长统计：只给玻璃坞底部状态行「今日前台使用 X」提供数据（原「屏幕时间」面板已去掉）
    static class ScreenTimeData
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        static System.Windows.Forms.Timer tick;
        static Dictionary<string, long> daily = new Dictionary<string, long>();   // yyyyMMdd|app -> 秒
        static string FilePath { get { return Path.Combine(AppData.DataRoot, "screentime.txt"); } }

        public static void EnsureTimer()
        {
            if (tick != null) return;
            Load();
            tick = new System.Windows.Forms.Timer();
            tick.Interval = 60000;
            tick.Tick += delegate { Sample(); };
            tick.Start();
            Sample();
        }

        public static void Load()
        {
            daily.Clear();
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string ln in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string[] p = ln.Split('|');
                    if (p.Length < 3) continue;
                    long sec;
                    if (long.TryParse(p[2], out sec)) daily[p[0] + "|" + p[1]] = sec;
                }
            }
            catch { }
        }

        static void Save()
        {
            try
            {
                List<string> ls = new List<string>();
                foreach (KeyValuePair<string, long> kv in daily) ls.Add(kv.Key + "|" + kv.Value);
                File.WriteAllLines(FilePath, ls.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public static void Sample()
        {
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero) return;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid == 0) return;
                string app = "";
                try { using (Process p = Process.GetProcessById((int)pid)) app = p.ProcessName; }
                catch { }
                if (string.IsNullOrEmpty(app)) return;
                string key = DateTime.Now.ToString("yyyyMMdd") + "|" + app;
                long cur;
                daily.TryGetValue(key, out cur);
                daily[key] = cur + 60;
                Save();
            }
            catch { }
        }

        public static long TodaySeconds()
        {
            long sum = 0;
            string d = DateTime.Now.ToString("yyyyMMdd") + "|";
            foreach (KeyValuePair<string, long> kv in daily) if (kv.Key.StartsWith(d)) sum += kv.Value;
            return sum;
        }

        public static string Fmt(long sec)
        {
            long h = sec / 3600, m = (sec % 3600) / 60;
            return h > 0 ? h + "h " + m + "m" : m + "m";
        }
    }
}