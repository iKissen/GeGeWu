using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DesktopGrids;

// 统一窗口外壳 v2：
//  · 所有系统边框窗体在被看到之前就去掉 FormBorderStyle，换成 40px 自绘标题栏（徽标 + 标题 + 34×28 三键）
//  · Win11 走 DWM 原生圆角 14 + 暗色边框 + 细描边；旧系统 / DWM 关闭时降级 SetWindowRgn 圆角
//  · 无边框后由消息过滤器补回八向缩放（四边 6px / 四角 10px）与缩放光标，去掉旧的右下角三角拖柄
//  · 附带 CardForm：无标题栏的圆角卡片弹窗（MsgBox 确认 / 提示、输入框）
static class Chrome
{
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public const int TitleHeight = 40;   // 标题栏逻辑高度
    public const int Radius = 14;        // 窗口圆角逻辑半径

    static readonly HashSet<Form> done = new HashSet<Form>();
    static readonly HashSet<Form> regionFallback = new HashSet<Form>();
    static readonly Dictionary<Form, Color> barColors = new Dictionary<Form, Color>();
    static readonly Dictionary<Form, bool> resizableMap = new Dictionary<Form, bool>();
    static ResizeFilter filter;
    static System.Windows.Forms.Timer watch;
    static bool installed;
    static int lastSweepTick;

    public static int TitleH(Form f)
    {
        return (f != null && done.Contains(f)) ? Dpi.S(TitleHeight) : 0;
    }

    internal static bool IsApplied(Form f) { return f != null && done.Contains(f); }

    internal static bool ResizableOf(Form f)
    {
        bool r;
        return f != null && resizableMap.TryGetValue(f, out r) && r;
    }

    public static void Install()
    {
        if (installed) return;
        installed = true;
        // Idle 在消息队列一空就触发（弹窗 Show 后立刻命中），比旧版 200ms 轮询快得多，不会先亮一帧系统标题栏
        Application.Idle += delegate { Sweep(); };
        if (watch == null)
        {
            watch = new System.Windows.Forms.Timer();
            watch.Interval = 150;
            watch.Tick += delegate { Sweep(); };
            watch.Start();
        }
        if (filter == null)
        {
            filter = new ResizeFilter();
            Application.AddMessageFilter(filter);
        }
    }

    static void Sweep()
    {
        int now = Environment.TickCount;
        if (unchecked(now - lastSweepTick) < 30) return;
        lastSweepTick = now;
        Form[] fs;
        try
        {
            List<Form> list = new List<Form>();
            foreach (Form f in Application.OpenForms) list.Add(f);
            fs = list.ToArray();
        }
        catch { return; }
        for (int i = 0; i < fs.Length; i++)
        {
            Form f = fs[i];
            if (f == null || f.IsDisposed || !f.Visible) continue;
            Apply(f);
        }
    }

    public static void Apply(Form f)
    {
        if (f == null || f.IsDisposed) return;
        if (done.Contains(f)) return;
        // 已经是自绘无边框（灵动岛 / 方格 / 便签 / 暂存架 / Toast 等）不再套壳
        if (f.FormBorderStyle == FormBorderStyle.None) return;
        // 工具小窗（远程徽章等）保持原样
        if (f.FormBorderStyle == FormBorderStyle.FixedToolWindow) return;

        done.Add(f);
        bool resizable = f.FormBorderStyle == FormBorderStyle.Sizable
            || f.FormBorderStyle == FormBorderStyle.SizableToolWindow;
        resizableMap[f] = resizable;
        int h = Dpi.S(TitleHeight);
        bool dark = IsDark(f);

        try { f.SuspendLayout(); } catch { }
        try
        {
            f.FormBorderStyle = FormBorderStyle.None;
            if (f.IsHandleCreated) StripFrame(f);
            else f.HandleCreated += delegate { StripFrame(f); };
        }
        catch { }

        // 绝对定位的控件整体下移，停靠控件由 Padding 让位
        foreach (Control c in f.Controls)
            if (c.Dock == DockStyle.None && !(c is ChromeBar)) c.Top += h;
        Padding pad = f.Padding;
        f.Padding = new Padding(pad.Left, pad.Top + h, pad.Right, pad.Bottom);
        f.ClientSize = new Size(f.ClientSize.Width, f.ClientSize.Height + h);

        ChromeBar bar = new ChromeBar(f, h, resizable);
        f.Controls.Add(bar);
        bar.BringToFront();

        f.Activated += delegate { bar.Invalidate(); };
        f.Deactivate += delegate { bar.Invalidate(); };
        f.Resize += delegate { UpdateRegion(f); };
        f.FormClosed += delegate
        {
            done.Remove(f); regionFallback.Remove(f); resizableMap.Remove(f); barColors.Remove(f);
        };

        try { f.ResumeLayout(); } catch { }
        bar.RefreshButtons();

        if (f.IsHandleCreated) ApplyDwm(f, dark);
        else
        {
            f.HandleCreated += delegate
            {
                SetMaxBounds(f);
                ApplyDwm(f, dark);
            };
        }
        f.Invalidate();
    }

    // 去掉残留的非客户区样式并强制系统重算窗口框：
    // 运行时把 FixedDialog/Sizable 改成 None 后，旧式 DWM/主题会把原系统标题栏继续画在非客户区，这一步让它立刻消失
    static void StripFrame(Form f)
    {
        try
        {
            IntPtr hwnd = f.Handle;
            int style = GetWindowLong(hwnd, -16);   // GWL_STYLE
            style &= ~(0x00C00000   // WS_CAPTION
                      | 0x00800000  // WS_BORDER
                      | 0x00400000  // WS_DLGFRAME
                      | 0x00040000);// WS_THICKFRAME
            SetWindowLong(hwnd, -16, style);
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0027);   // SWP_NOMOVE|NOSIZE|NOZORDER|FRAMECHANGED
        }
        catch { }
    }

    static bool IsDark(Form f)
    {
        try { return f != null && f.BackColor.GetBrightness() < 0.55f; }
        catch { return true; }
    }

    // DWM：Win11 圆角 + 暗色模式 + 1px 细边（随主题）；老系统或 DWM 关闭 → 圆角区域降级
    internal static void ApplyDwm(Form f, bool dark)
    {
        bool rounded = false;
        try
        {
            if (f != null && f.IsHandleCreated)
            {
                IntPtr h = f.Handle;
                int pref = 2;   // DWMWCP_ROUND
                rounded = DwmSetWindowAttribute(h, 33, ref pref, 4) == 0;   // DWMWA_WINDOW_CORNER_PREFERENCE
                int dm = dark ? 1 : 0;
                if (DwmSetWindowAttribute(h, 20, ref dm, 4) != 0)           // DWMWA_USE_IMMERSIVE_DARK_MODE
                    DwmSetWindowAttribute(h, 19, ref dm, 4);                // 旧 build 的属性号
                Color bc = dark ? Color.FromArgb(43, 47, 58) : Color.FromArgb(223, 225, 231);
                int cref = bc.R | (bc.G << 8) | (bc.B << 16);
                DwmSetWindowAttribute(h, 34, ref cref, 4);                  // DWMWA_BORDER_COLOR
            }
        }
        catch { rounded = false; }
        if (rounded)
        {
            regionFallback.Remove(f);
        }
        else
        {
            regionFallback.Add(f);
            ApplyRoundRegion(f);
        }
    }

    // 关闭 Win11 DWM 自带的 1px 窗口描边（卡片自己画圆角边，避免叠成双线）
    internal static void NoSystemBorder(Form f)
    {
        try
        {
            if (f == null || !f.IsHandleCreated) return;
            int none = unchecked((int)0xFFFFFFFE);   // DWMWA_COLOR_NONE
            DwmSetWindowAttribute(f.Handle, 34, ref none, 4);
        }
        catch { }
    }

    static void ApplyRoundRegion(Form f)
    {
        try
        {
            if (f == null || !f.IsHandleCreated) return;
            if (f.WindowState == FormWindowState.Maximized)
            {
                SetWindowRgn(f.Handle, IntPtr.Zero, true);
                return;
            }
            int r = Dpi.S(Radius);
            IntPtr rgn = CreateRoundRectRgn(0, 0, f.Width + 1, f.Height + 1, r * 2, r * 2);
            if (rgn != IntPtr.Zero) SetWindowRgn(f.Handle, rgn, true);   // 区域交给系统托管，不再 DeleteObject
        }
        catch { }
    }

    internal static Color BarColor(Form f)
    {
        Color c;
        if (f != null && barColors.TryGetValue(f, out c)) return c;
        return f == null ? Color.FromArgb(246, 240, 230) : f.BackColor;
    }

    public static void SetBarColor(Form f, Color c)
    {
        if (f == null) return;
        barColors[f] = c;
        foreach (Control ctl in f.Controls)
        {
            ChromeBar cb = ctl as ChromeBar;
            if (cb != null) cb.Invalidate();
        }
    }

    internal static void Drag(Form f)
    {
        ReleaseCapture();
        SendMessage(f.Handle, 0xA1, 0x2, 0);
    }

    // 供 ResizeFilter 调用（消息过滤器与 Chrome 分属两个类）
    internal static void ReleaseCapturePub() { ReleaseCapture(); }
    internal static IntPtr SendMessagePub(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam) { return SendMessage(hWnd, msg, wParam, lParam); }

    // 窗体尺寸变化时：DWM 不可用的环境需要重设圆角区域（最大化时清空）
    internal static void UpdateRegion(Form f)
    {
        if (f != null && regionFallback.Contains(f)) ApplyRoundRegion(f);
    }

    internal static void ToggleMax(Form f)
    {
        if (f == null || !ResizableOf(f) || !f.MaximizeBox) return;
        if (f.WindowState == FormWindowState.Maximized) f.WindowState = FormWindowState.Normal;
        else
        {
            SetMaxBounds(f);
            f.WindowState = FormWindowState.Maximized;
        }
    }

    static void SetMaxBounds(Form f)
    {
        try
        {
            System.Reflection.PropertyInfo pi = typeof(Form).GetProperty("MaximizedBounds",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (pi != null) pi.SetValue(f, Screen.FromControl(f).WorkingArea, null);
        }
        catch { }
    }

    // ---------- 绘图小工具 ----------
    internal static Color Blend(Color a, Color b, float t)
    {
        return Color.FromArgb(a.A,
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    internal static GraphicsPath Round(Rectangle r, int rad)
    {
        GraphicsPath p = new GraphicsPath();
        int d = rad * 2;
        if (d <= 0) { p.AddRectangle(r); return p; }
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    internal static GraphicsPath RoundTop(Rectangle r, int rad)
    {
        GraphicsPath p = new GraphicsPath();
        int d = rad * 2;
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddLine(r.Right, r.Y + d, r.Right, r.Bottom);
        p.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
        p.CloseFigure();
        return p;
    }
}

// 消息过滤器：无边框窗口补回八向缩放（按下边缘 → 交给系统原生缩放循环）与缩放光标
class ResizeFilter : IMessageFilter
{
    const int WM_MOUSEMOVE = 0x0200;
    const int WM_LBUTTONDOWN = 0x0201;
    const int WM_NCLBUTTONDOWN = 0x00A1;
    const int HTCAPTION = 0x2;
    const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

    static bool IsResizeCursor(Cursor c)
    {
        return c == Cursors.SizeWE || c == Cursors.SizeNS || c == Cursors.SizeNWSE || c == Cursors.SizeNESW;
    }

    public bool PreFilterMessage(ref Message m)
    {
        try
        {
            if (m.Msg == WM_MOUSEMOVE)
            {
                Form f = FormOf(m.HWnd);
                int hit = (f != null) ? HitEdge(f, f.PointToClient(Cursor.Position)) : 0;
                if (hit != 0)
                {
                    Cursor target = CursorFor(hit);
                    if (Cursor.Current != target) Cursor.Current = target;
                }
                else if (IsResizeCursor(Cursor.Current))
                {
                    Cursor.Current = Cursors.Default;
                }
                return false;
            }
            if (m.Msg == WM_LBUTTONDOWN)
            {
                Form f = FormOf(m.HWnd);
                if (f == null) return false;
                int hit = HitEdge(f, f.PointToClient(Cursor.Position));
                if (hit == 0) return false;
                Chrome.ReleaseCapturePub();
                Chrome.SendMessagePub(f.Handle, WM_NCLBUTTONDOWN, (IntPtr)hit, IntPtr.Zero);
                return true;
            }
        }
        catch { }
        return false;
    }

    static Form FormOf(IntPtr hwnd)
    {
        Control c = Control.FromHandle(hwnd);
        if (c == null) return null;
        Form f = c as Form;
        if (f == null) f = c.FindForm();
        if (f == null || f.IsDisposed || !Chrome.IsApplied(f) || !Chrome.ResizableOf(f)) return null;
        if (f.WindowState != FormWindowState.Normal) return null;
        return f;
    }

    static Cursor CursorFor(int hit)
    {
        switch (hit)
        {
            case HTLEFT: case HTRIGHT: return Cursors.SizeWE;
            case HTTOP: case HTBOTTOM: return Cursors.SizeNS;
            case HTTOPLEFT: case HTBOTTOMRIGHT: return Cursors.SizeNWSE;
            default: return Cursors.SizeNESW;
        }
    }

    // 四角 10px 优先，其后四边 6px；热区在视觉描边之外，不挡标题栏按钮
    static int HitEdge(Form f, Point p)
    {
        int w = f.Width, h = f.Height;
        if (w <= 0 || h <= 0) return 0;
        int e = Dpi.S(6), cn = Dpi.S(10);
        bool l = p.X < e, r = p.X >= w - e, t = p.Y < e, b = p.Y >= h - e;
        bool cl = p.X < cn, cr = p.X >= w - cn, ct = p.Y < cn, cb = p.Y >= h - cn;
        if (ct && cl) return HTTOPLEFT;
        if (ct && cr) return HTTOPRIGHT;
        if (cb && cl) return HTBOTTOMLEFT;
        if (cb && cr) return HTBOTTOMRIGHT;
        if (l) return HTLEFT;
        if (r) return HTRIGHT;
        if (t) return HTTOP;
        if (b) return HTBOTTOM;
        return 0;
    }
}

// 40px 自绘标题栏：暖橙「格」徽标 + 标题 + 34×28 三键（最小化 / 最大化·还原 / 关闭）
class ChromeBar : Control
{
    readonly Form owner;
    readonly bool resizable;
    readonly Font titleFont;
    readonly Font logoFont;
    Rectangle rMin, rMax, rClose;
    int hot = -1, pressed = -1;

    static readonly Color IconDark = Color.FromArgb(154, 165, 184);
    static readonly Color IconLight = Color.FromArgb(91, 100, 116);
    static readonly Color HoverDark = Color.FromArgb(38, 43, 55);
    static readonly Color HoverLight = Color.FromArgb(227, 229, 234);
    static readonly Color TextDark = Color.FromArgb(238, 243, 250);
    static readonly Color TextLight = Color.FromArgb(31, 35, 41);
    static readonly Color CloseRed = Color.FromArgb(229, 72, 77);
    static readonly Color CloseRedDown = Color.FromArgb(194, 57, 62);

    public ChromeBar(Form f, int h, bool resizable)
    {
        owner = f;
        this.resizable = resizable;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        TabStop = false;
        titleFont = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
        logoFont = new Font("Microsoft YaHei", 6.8f, FontStyle.Bold);
        Height = h;
        SetBounds(0, 0, f.ClientSize.Width, h);
        Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Cursor = Cursors.Default;
        f.TextChanged += delegate { Invalidate(); };
    }

    bool CanClose { get { return owner.ControlBox; } }
    bool CanMax { get { return owner.ControlBox && resizable && owner.MaximizeBox; } }
    bool CanMin { get { return owner.ControlBox && resizable && owner.MinimizeBox; } }

    public void RefreshButtons()
    {
        int bw = Dpi.S(34), bh = Dpi.S(28), gap = Dpi.S(2), right = Dpi.S(8);
        int y = (Height - bh) / 2;
        int x = Width - right - bw;
        rClose = new Rectangle(x, y, bw, bh);
        x -= bw + gap;
        rMax = new Rectangle(x, y, bw, bh);
        x -= bw + gap;
        rMin = new Rectangle(x, y, bw, bh);
        Invalidate();
    }

    protected override void OnResize(EventArgs e) { RefreshButtons(); base.OnResize(e); }

    int Hit(Point p)
    {
        if (!owner.ControlBox) return -1;
        if (rClose.Contains(p)) return 2;
        if (CanMax && rMax.Contains(p)) return 1;
        if (CanMin && rMin.Contains(p)) return 0;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Hit(e.Location);
        if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hot = -1; pressed = -1; Cursor = Cursors.Default; Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int h = Hit(e.Location);
            if (h < 0) Chrome.Drag(owner);
            else { pressed = h; Invalidate(); }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && pressed >= 0)
        {
            int was = pressed;
            pressed = -1;
            if (Hit(e.Location) == was)
            {
                if (was == 2) owner.Close();
                else if (was == 1) Chrome.ToggleMax(owner);
                else if (was == 0) owner.WindowState = FormWindowState.Minimized;
            }
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        if (Hit(PointToClient(Cursor.Position)) < 0) Chrome.ToggleMax(owner);
        base.OnDoubleClick(e);
    }

    void DrawLogo(Graphics g, Rectangle r, bool active)
    {
        int rad = Math.Max(Dpi.S(4), (int)Math.Round(r.Width * 0.34));
        using (GraphicsPath p = Chrome.Round(r, rad))
        {
            Color c1 = active ? Color.FromArgb(255, 198, 104) : Color.FromArgb(126, 112, 82);
            Color c2 = active ? Color.FromArgb(229, 154, 42) : Color.FromArgb(102, 90, 66);
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), c1, c2, 135f))
                g.FillPath(b, p);
        }
        Color glyph = active ? Color.FromArgb(43, 28, 5) : Color.FromArgb(64, 56, 42);
        using (SolidBrush sb = new SolidBrush(glyph))
        using (StringFormat sf = new StringFormat())
        {
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            g.DrawString("格", logoFont, sb, new RectangleF(r.X, r.Y + Dpi.S(1) * 0.5f, r.Width, r.Height), sf);
        }
    }

    void DrawCap(Graphics g, Rectangle r, int kind, bool hover, bool down, bool dark, bool active, Color barColor, bool maximized)
    {
        if (hover || down)
        {
            Color bg;
            if (kind == 2) bg = down ? CloseRedDown : CloseRed;
            else bg = dark ? HoverDark : HoverLight;
            using (GraphicsPath p = Chrome.Round(r, Dpi.S(8)))
            using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, p);
        }
        Color fg = dark ? IconDark : IconLight;
        if (hover && kind != 2) fg = dark ? Color.FromArgb(232, 237, 245) : Color.FromArgb(31, 35, 41);
        if (kind == 2 && (hover || down)) fg = Color.White;
        if (!active) fg = Chrome.Blend(fg, barColor, 0.35f);

        float pw = Math.Max(1f, 1.35f * Dpi.F);
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        int s = Dpi.S(4);
        using (Pen pen = new Pen(fg, pw))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            if (kind == 2)
            {
                g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                g.DrawLine(pen, cx - s, cy + s, cx + s, cy - s);
            }
            else if (kind == 1)
            {
                if (maximized)
                {
                    // 还原：前后两层方框
                    int o = Dpi.S(2);
                    g.DrawRectangle(pen, cx - s, cy - s + o, s * 2 - o, s * 2 - o);
                    g.DrawLines(pen, new Point[] {
                        new Point(cx - s + o, cy - s + o),
                        new Point(cx - s + o, cy - s),
                        new Point(cx + s, cy - s),
                        new Point(cx + s, cy + s - o),
                        new Point(cx + s - o, cy + s - o) });
                }
                else
                {
                    g.DrawRectangle(pen, cx - s, cy - s, s * 2, s * 2);
                }
            }
            else
            {
                g.DrawLine(pen, cx - s, cy, cx + s, cy);
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        Color baseColor = Chrome.BarColor(owner);
        bool dark = baseColor.GetBrightness() < 0.55f;
        Color txt = dark ? TextDark : TextLight;
        Rectangle r = ClientRectangle;

        // 顶部两角与窗口圆角同半径，避免 DWM 圆角裁切处露底
        using (GraphicsPath path = Chrome.RoundTop(r, Dpi.S(Chrome.Radius)))
        using (SolidBrush fill = new SolidBrush(baseColor)) g.FillPath(fill, path);
        // 底部分隔线（很淡）
        using (Pen line = new Pen(dark ? Color.FromArgb(14, 255, 255, 255) : Color.FromArgb(15, 0, 0, 0)))
            g.DrawLine(line, 0, Height - 1, Width, Height - 1);

        bool active = false;
        try { active = owner.ContainsFocus || Form.ActiveForm == owner; } catch { }

        int x = Dpi.S(14);
        int logo = Dpi.S(18);
        DrawLogo(g, new Rectangle(x, (Height - logo) / 2, logo, logo), active);
        x += logo + Dpi.S(9);

        int btnCount = (CanClose ? 1 : 0) + (CanMax ? 1 : 0) + (CanMin ? 1 : 0);
        int reserve = btnCount > 0 ? btnCount * Dpi.S(34) + Dpi.S(18) : Dpi.S(12);
        Rectangle tr = new Rectangle(x, 0, Math.Max(10, Width - x - reserve), Height);
        Color titleCol = active ? txt : Chrome.Blend(txt, baseColor, 0.5f);
        TextRenderer.DrawText(g, owner.Text ?? "", titleFont, tr, titleCol,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        if (owner.ControlBox)
        {
            DrawCap(g, rClose, 2, hot == 2, pressed == 2, dark, active, baseColor, false);
            if (CanMax) DrawCap(g, rMax, 1, hot == 1, pressed == 1, dark, active, baseColor, owner.WindowState == FormWindowState.Maximized);
            if (CanMin) DrawCap(g, rMin, 0, hot == 0, pressed == 0, dark, active, baseColor, false);
        }
    }
}

// 无标题栏的圆角卡片弹窗：确认 / 提示（MsgBox）与短输入（新建·重命名标签等）
class CardForm : Form
{
    internal class BtnDef { public string Text; public DialogResult Result; public int Kind; }   // 0 次级 · 1 主按钮 · 2 危险

    readonly List<BtnDef> btns = new List<BtnDef>();
    Rectangle[] btnRects = new Rectangle[0];
    Rectangle titleRect, descRect, inputRect, closeRect;
    int hot = -1, pressed = -1;
    DialogResult defaultResult = DialogResult.OK;
    bool dark;
    string title = "", desc = "";
    int iconKind;   // 0 无 · 1 信息 · 2 警告 · 3 错误 · 4 询问
    TextBox input;
    bool inputFocus, hasClose;
    readonly int padX, padTop, padBottom, btnH, iconSize, radius;
    readonly Font titleFont, descFont, btnFont, iconFont;
    readonly Color colBg, colBorder, colTitle, colDesc, colField, colFieldBorder, colAccent;

    CardForm()
    {
        dark = !Theme.Light;
        colBg = dark ? Color.FromArgb(24, 28, 37) : Color.White;
        colBorder = dark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(223, 225, 231);
        colTitle = dark ? Color.FromArgb(241, 244, 249) : Color.FromArgb(31, 35, 41);
        colDesc = dark ? Color.FromArgb(139, 150, 170) : Color.FromArgb(107, 115, 130);
        colField = dark ? Color.FromArgb(34, 37, 46) : Color.FromArgb(245, 246, 247);
        colFieldBorder = dark ? Color.FromArgb(56, 60, 70) : Color.FromArgb(223, 225, 231);
        colAccent = dark ? Color.FromArgb(224, 180, 84) : Color.FromArgb(201, 150, 43);

        padX = Dpi.S(20); padTop = Dpi.S(20); padBottom = Dpi.S(18); btnH = Dpi.S(34); iconSize = Dpi.S(36); radius = Dpi.S(8);   // 与 DWM 顶窗圆角一致，避免双线
        titleFont = new Font("Microsoft YaHei", 11.5f, FontStyle.Bold);
        descFont = new Font("Microsoft YaHei", 9.5f);
        btnFont = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
        iconFont = new Font("Microsoft YaHei", 13f, FontStyle.Bold);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        MinimizeBox = false; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = colBg;
        ForeColor = colTitle;
        Font = descFont;
        KeyPreview = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Resize += delegate { Chrome.UpdateRegion(this); };
    }

    public string InputText { get { return input != null ? input.Text.Trim() : ""; } }

    // 探针用只读访问器
    internal int ButtonCount { get { return btns.Count; } }
    internal string ButtonText(int i) { return (i >= 0 && i < btns.Count) ? btns[i].Text : ""; }
    internal int ButtonKind(int i) { return (i >= 0 && i < btns.Count) ? btns[i].Kind : -1; }

    public static CardForm Message(string caption, string text, MessageBoxIcon icon, string[] labels, DialogResult[] results, bool danger)
    {
        CardForm f = new CardForm();
        string app = I18n.T("appName");
        string cap = caption ?? "";
        if (cap.Length == 0 || cap == app) { f.title = ""; f.desc = text ?? ""; }
        else { f.title = cap; f.desc = text ?? ""; }
        f.Text = cap.Length > 0 ? cap : app;
        switch (icon)
        {
            case MessageBoxIcon.Information: f.iconKind = 1; break;
            case MessageBoxIcon.Warning: f.iconKind = 2; break;
            case MessageBoxIcon.Error: f.iconKind = 3; break;   // Hand / Stop 与 Error 同值
            case MessageBoxIcon.Question: f.iconKind = 4; break;
            default: f.iconKind = 0; break;
        }
        int n = Math.Min(labels.Length, results.Length);
        // 列表按左→右排：次级在左、主按钮最右
        for (int i = n - 1; i >= 0; i--)
        {
            BtnDef b = new BtnDef();
            b.Text = labels[i]; b.Result = results[i];
            if (i == 0) b.Kind = (danger && n > 1) ? 2 : 1;
            else b.Kind = 0;
            f.btns.Add(b);
        }
        if (n > 0) f.defaultResult = results[0];
        f.BuildLayout();
        return f;
    }

    public static CardForm CreatePrompt(string title, string hint, string initial, int maxLen)
    {
        CardForm f = new CardForm();
        f.title = title ?? "";
        f.desc = hint ?? "";
        f.Text = f.title.Length > 0 ? f.title : I18n.T("appName");
        f.iconKind = 0;
        f.hasClose = true;
        TextBox box = new TextBox();
        box.BorderStyle = BorderStyle.None;
        box.BackColor = f.colField;
        box.ForeColor = f.colTitle;
        box.Font = new Font("Microsoft YaHei", 10.5f);
        box.MaxLength = maxLen > 0 ? maxLen : 32767;
        box.Text = initial ?? "";
        box.GotFocus += delegate { f.inputFocus = true; f.Invalidate(); };
        box.LostFocus += delegate { f.inputFocus = false; f.Invalidate(); };
        box.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; f.ActivateIndex(f.FindResult(DialogResult.OK)); }
        };
        f.input = box;
        f.Controls.Add(box);
        BtnDef cancel = new BtnDef(); cancel.Text = I18n.T("cancel"); cancel.Result = DialogResult.Cancel; cancel.Kind = 0;
        BtnDef ok = new BtnDef(); ok.Text = I18n.T("ok"); ok.Result = DialogResult.OK; ok.Kind = 1;
        f.btns.Add(cancel); f.btns.Add(ok);
        f.defaultResult = DialogResult.OK;
        f.BuildLayout();
        return f;
    }

    // 返回 null = 取消
    public static string Prompt(string title, string hint, string initial, int maxLen)
    {
        using (CardForm f = CreatePrompt(title, hint, initial, maxLen))
        {
            DialogResult r = f.ShowDialog();
            return r == DialogResult.OK ? f.InputText : null;
        }
    }

    void BuildLayout()
    {
        SuspendLayout();
        int W = Dpi.S(iconKind == 0 && input == null ? 380 : 400);
        if (input != null) W = Dpi.S(360);
        int textX = padX + (iconKind != 0 ? iconSize + Dpi.S(13) : 0);
        int textW = W - textX - padX;
        TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        int titleH = 0, descH = 0;
        if (title.Length > 0) titleH = TextRenderer.MeasureText(title, titleFont, new Size(textW, 0), flags).Height;
        if (desc.Length > 0) descH = TextRenderer.MeasureText(desc, descFont, new Size(textW, 0), flags).Height;
        int gapTD = (titleH > 0 && descH > 0) ? Dpi.S(5) : 0;
        int contentH = Math.Max(titleH + gapTD + descH, iconKind != 0 ? iconSize : 0);
        int y = padTop + (iconKind != 0 ? Dpi.S(2) : 0);
        titleRect = new Rectangle(textX, y, textW, titleH);
        descRect = new Rectangle(textX, y + titleH + gapTD, textW, descH);
        int yy = y + contentH;
        if (input != null)
        {
            yy += Dpi.S(12);
            inputRect = new Rectangle(padX, yy, W - padX * 2, Dpi.S(36));
            int ih = input.Height;
            input.SetBounds(inputRect.X + Dpi.S(12), inputRect.Y + (inputRect.Height - ih) / 2, inputRect.Width - Dpi.S(24), ih);
            yy = inputRect.Bottom;
        }
        yy += Dpi.S(16);
        btnRects = new Rectangle[btns.Count];
        int bx = W - padX;
        for (int i = btns.Count - 1; i >= 0; i--)
        {
            int tw = TextRenderer.MeasureText(btns[i].Text, btnFont, new Size(2000, 100), TextFormatFlags.NoPadding).Width;
            int bw = Math.Max(Dpi.S(72), tw + Dpi.S(36));
            bx -= bw;
            btnRects[i] = new Rectangle(bx, yy, bw, btnH);
            bx -= Dpi.S(10);
        }
        ClientSize = new Size(W, yy + btnH + padBottom);
        if (hasClose) closeRect = new Rectangle(W - Dpi.S(8) - Dpi.S(24), Dpi.S(8), Dpi.S(24), Dpi.S(24));
        ResumeLayout(false);
    }

    void IconColors(out Color tint, out Color fg, out string glyph)
    {
        switch (iconKind)
        {
            case 2:
                tint = Color.FromArgb(dark ? 36 : 22, 224, 180, 84);
                fg = dark ? Color.FromArgb(240, 182, 74) : Color.FromArgb(176, 120, 20);
                glyph = "!";
                break;
            case 3:
                tint = Color.FromArgb(dark ? 40 : 24, 229, 72, 77);
                fg = dark ? Color.FromArgb(255, 123, 128) : Color.FromArgb(196, 48, 54);
                glyph = "×";
                break;
            case 4:
                tint = Color.FromArgb(dark ? 34 : 22, 86, 156, 255);
                fg = dark ? Color.FromArgb(106, 168, 255) : Color.FromArgb(38, 110, 210);
                glyph = "?";
                break;
            case 1:
                tint = Color.FromArgb(dark ? 34 : 22, 86, 156, 255);
                fg = dark ? Color.FromArgb(106, 168, 255) : Color.FromArgb(38, 110, 210);
                glyph = "i";
                break;
            default:
                tint = Color.Transparent; fg = Color.Transparent; glyph = "";
                break;
        }
    }

    void DrawButton(Graphics g, Rectangle r, string text, int kind, bool hover, bool down)
    {
        Color bg, fg;
        bool stroke = false;
        Color sc = Color.Transparent;
        if (kind == 1)
        {
            bg = colAccent; fg = dark ? Color.FromArgb(36, 25, 5) : Color.White;
            if (down) bg = dark ? Color.FromArgb(196, 152, 62) : Color.FromArgb(176, 128, 30);
            else if (hover) bg = dark ? Color.FromArgb(236, 194, 100) : Color.FromArgb(214, 162, 52);
        }
        else if (kind == 2)
        {
            bg = Color.FromArgb(229, 72, 77); fg = Color.White;
            if (down) bg = Color.FromArgb(194, 57, 62);
            else if (hover) bg = Color.FromArgb(240, 86, 91);
        }
        else
        {
            bg = dark ? Color.FromArgb(34, 37, 46) : Color.White;
            fg = dark ? Color.FromArgb(213, 221, 233) : Color.FromArgb(42, 48, 59);
            sc = dark ? Color.FromArgb(58, 64, 76) : Color.FromArgb(217, 220, 227);
            stroke = true;
            if (down) bg = dark ? Color.FromArgb(28, 31, 39) : Color.FromArgb(236, 238, 241);
            else if (hover) bg = dark ? Color.FromArgb(42, 46, 57) : Color.FromArgb(245, 246, 248);
        }
        Rectangle rr = new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1);
        using (GraphicsPath p = Chrome.Round(rr, Dpi.S(8)))
        {
            using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, p);
            if (stroke) using (Pen pen = new Pen(sc, 1f)) g.DrawPath(pen, p);
        }
        TextRenderer.DrawText(g, text, btnFont, r, fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Chrome.ApplyDwm(this, dark);
        Chrome.NoSystemBorder(this);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (input != null) { input.Focus(); input.SelectAll(); }
        else Activate();
    }

    int HitBtn(Point p)
    {
        for (int i = 0; i < btnRects.Length; i++) if (btnRects[i].Contains(p)) return i;
        return -1;
    }

    bool HitClose(Point p) { return hasClose && closeRect.Contains(p); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitBtn(e.Location);
        bool overClose = h < 0 && HitClose(e.Location);
        int key = overClose ? -2 : h;
        if (key != hot)
        {
            hot = key;
            Cursor = (h >= 0 || overClose) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hot != -1 || pressed != -1) { hot = -1; pressed = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (HitClose(e.Location)) { pressed = -2; Invalidate(); }
            else
            {
                int h = HitBtn(e.Location);
                if (h >= 0) { pressed = h; Invalidate(); }
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && pressed != -1)
        {
            int was = pressed;
            pressed = -1;
            if (was == -2)
            {
                if (HitClose(e.Location)) CancelOrClose();
            }
            else if (HitBtn(e.Location) == was) ActivateIndex(was);
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    void CancelOrClose()
    {
        int idx = FindResult(DialogResult.Cancel);
        if (idx >= 0) ActivateIndex(idx);
        else { DialogResult = DialogResult.Cancel; Close(); }
    }

    int FindResult(DialogResult dr)
    {
        for (int i = 0; i < btns.Count; i++) if (btns[i].Result == dr) return i;
        return -1;
    }

    void ActivateIndex(int idx)
    {
        if (idx < 0 || idx >= btns.Count) return;
        DialogResult dr = btns[idx].Result;
        try { DialogResult = dr; } catch { }
        Close();
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            int idx = FindResult(DialogResult.Cancel);
            if (idx < 0) idx = FindResult(DialogResult.No);
            if (idx < 0 && btns.Count > 0) idx = 0;
            if (idx >= 0) { ActivateIndex(idx); return true; }
        }
        else if (keyData == Keys.Enter)
        {
            int idx = FindResult(defaultResult);
            if (idx < 0 && btns.Count > 0) idx = btns.Count - 1;
            if (idx >= 0) { ActivateIndex(idx); return true; }
        }
        return base.ProcessDialogKey(keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        Rectangle full = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
        using (GraphicsPath path = Chrome.Round(full, radius))
        using (SolidBrush b = new SolidBrush(colBg)) g.FillPath(b, path);
        using (GraphicsPath bp = Chrome.Round(new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1), radius))
        using (Pen p = new Pen(colBorder, 1f)) g.DrawPath(p, bp);

        if (iconKind != 0)
        {
            Rectangle ir = new Rectangle(padX, padTop + Dpi.S(2), iconSize, iconSize);
            Color tint, fg; string glyph;
            IconColors(out tint, out fg, out glyph);
            using (SolidBrush tb = new SolidBrush(tint)) g.FillEllipse(tb, ir);
            using (Pen tp = new Pen(Color.FromArgb(dark ? 72 : 92, fg), 1f)) g.DrawEllipse(tp, ir);
            using (SolidBrush fb = new SolidBrush(fg))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                int h1 = Dpi.S(1);
                float dy = glyph == "i" ? h1 * 0.5f : (glyph == "?" ? -h1 * 0.5f : -h1);
                g.DrawString(glyph, iconFont, fb, new RectangleF(ir.X, ir.Y + dy, ir.Width, ir.Height), sf);
            }
        }

        TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        if (title.Length > 0 && titleRect.Height > 0) TextRenderer.DrawText(g, title, titleFont, titleRect, colTitle, flags);
        if (desc.Length > 0 && descRect.Height > 0) TextRenderer.DrawText(g, desc, descFont, descRect, title.Length > 0 ? colDesc : colTitle, flags);

        if (input != null)
        {
            if (inputFocus)
            {
                Rectangle glow = new Rectangle(inputRect.X - Dpi.S(3), inputRect.Y - Dpi.S(3), inputRect.Width + Dpi.S(6), inputRect.Height + Dpi.S(6));
                using (GraphicsPath gp = Chrome.Round(glow, Dpi.S(12)))
                using (SolidBrush gb = new SolidBrush(Color.FromArgb(dark ? 40 : 30, 224, 180, 84))) g.FillPath(gb, gp);
            }
            using (GraphicsPath ip = Chrome.Round(new Rectangle(inputRect.X, inputRect.Y, inputRect.Width - 1, inputRect.Height - 1), Dpi.S(9)))
            {
                using (SolidBrush ib = new SolidBrush(colField)) g.FillPath(ib, ip);
                using (Pen ipen = new Pen(inputFocus ? colAccent : colFieldBorder, inputFocus ? 1.4f : 1f)) g.DrawPath(ipen, ip);
            }
        }

        for (int i = 0; i < btns.Count; i++)
            DrawButton(g, btnRects[i], btns[i].Text, btns[i].Kind, hot == i, pressed == i);

        if (hasClose)
        {
            if (hot == -2 || pressed == -2)
            {
                using (SolidBrush cb = new SolidBrush(dark ? Color.FromArgb(38, 43, 55) : Color.FromArgb(232, 234, 238))) g.FillEllipse(cb, closeRect);
            }
            Color fg = dark ? Color.FromArgb(139, 150, 170) : Color.FromArgb(91, 100, 116);
            float pw = Math.Max(1f, 1.3f * Dpi.F);
            int cx = closeRect.X + closeRect.Width / 2, cy = closeRect.Y + closeRect.Height / 2;
            int s = Dpi.S(4);
            using (Pen pen = new Pen(fg, pw))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                g.DrawLine(pen, cx - s, cy + s, cx + s, cy - s);
            }
        }
    }
}