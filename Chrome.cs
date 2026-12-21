using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DesktopGrids;

// 统一窗口外壳：去掉系统标题栏，改为自绘标题条（拖动/最小化/最大化/关闭）
static class Chrome
{
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    static readonly HashSet<Form> done = new HashSet<Form>();
    static readonly Dictionary<Form, Color> barColors = new Dictionary<Form, Color>();
    static Timer watch;

    public static int TitleH(Form f)
    {
        return (f != null && done.Contains(f)) ? Dpi.S(34) : 0;
    }

    public static void Install()
    {
        if (watch != null) return;
        watch = new Timer();
        watch.Interval = 200;
        watch.Tick += delegate { Sweep(); };
        watch.Start();
    }

    static void Sweep()
    {
        Form[] fs;
        try
        {
            List<Form> list = new List<Form>();
            foreach (Form f in Application.OpenForms) list.Add(f);
            fs = list.ToArray();
        }
        catch { return; }
        foreach (Form f in fs)
        {
            if (f == null || f.IsDisposed || !f.Visible) continue;
            Apply(f);
        }
    }

    public static void Apply(Form f)
    {
        if (f == null || f.IsDisposed) return;
        if (done.Contains(f)) return;
        if (f.FormBorderStyle == FormBorderStyle.None) return;
        if (f is LayeredGrid) return;
        done.Add(f);

        bool sizable = f.FormBorderStyle == FormBorderStyle.Sizable
            || f.FormBorderStyle == FormBorderStyle.SizableToolWindow;
        int h = Dpi.S(34);

        try { f.SuspendLayout(); } catch { }
        f.FormBorderStyle = FormBorderStyle.None;
        SetMaxBounds(f);

        // 绝对定位的控件整体下移，停靠控件由 Padding 让位
        foreach (Control c in f.Controls)
            if (c.Dock == DockStyle.None && !(c is ChromeBar)) c.Top += h;
        Padding pad = f.Padding;
        f.Padding = new Padding(pad.Left, pad.Top + h, pad.Right, pad.Bottom);
        f.ClientSize = new Size(f.ClientSize.Width, f.ClientSize.Height + h);

        ChromeBar bar = new ChromeBar(f, h);
        f.Controls.Add(bar);
        bar.BringToFront();

        if (sizable)
        {
            ChromeGrip grip = new ChromeGrip(f);
            f.Controls.Add(grip);
            grip.BringToFront();
        }

        try { f.ResumeLayout(); } catch { }
        bar.RefreshButtons();
        f.Invalidate();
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

    internal static void ToggleMax(Form f)
    {
        if (!f.MaximizeBox) return;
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
}

class ChromeBar : Control
{
    readonly Form owner;
    Rectangle rMin, rMax, rClose;
    int hot = -1;

    public ChromeBar(Form f, int h)
    {
        owner = f;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Height = h;
        SetBounds(0, 0, f.ClientSize.Width, h);
        Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Cursor = Cursors.Default;
        f.TextChanged += delegate { Invalidate(); };
    }

    public void RefreshButtons()
    {
        int bw = Dpi.S(44), h = Height;
        rClose = new Rectangle(Width - bw, 0, bw, h);
        rMax = new Rectangle(Width - bw * 2, 0, bw, h);
        rMin = new Rectangle(Width - bw * 3, 0, bw, h);
        Invalidate();
    }

    protected override void OnResize(EventArgs e) { RefreshButtons(); base.OnResize(e); }

    int Hit(Point p)
    {
        if (!owner.ControlBox) return -1;
        if (rClose.Contains(p)) return 2;
        if (owner.MaximizeBox && rMax.Contains(p)) return 1;
        if (owner.MinimizeBox && rMin.Contains(p)) return 0;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Hit(e.Location);
        if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hot = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Hit(e.Location) < 0) Chrome.Drag(owner);
        base.OnMouseDown(e);
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        Chrome.ToggleMax(owner);
        base.OnDoubleClick(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int h = Hit(e.Location);
            if (h == 2) owner.Close();
            else if (h == 1) Chrome.ToggleMax(owner);
            else if (h == 0) owner.WindowState = FormWindowState.Minimized;
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color baseColor = Chrome.BarColor(owner);
        bool dark = baseColor.GetBrightness() < 0.55f;
        Rectangle r = ClientRectangle;
        using (SolidBrush fill = new SolidBrush(baseColor)) g.FillRectangle(fill, r);
        // 标题栏不再画分隔线/边框，与内容区无缝衔接（更干净）

        // 图标 + 标题
        int x = Dpi.S(12);
        try
        {
            Icon ic = owner.Icon;
            if (ic != null) { g.DrawIcon(ic, new Rectangle(x, (Height - Dpi.S(16)) / 2, Dpi.S(16), Dpi.S(16))); x += Dpi.S(24); }
        }
        catch { }
        Color txt = dark ? Color.FromArgb(240, 244, 248) : Color.FromArgb(64, 48, 42);
        // 预留宽度按实际按钮数算（窄窗只有一个关闭键时不再挤掉标题）
        int btnCount = 0;
        if (owner.ControlBox) { btnCount = 1; if (owner.MaximizeBox) btnCount++; if (owner.MinimizeBox) btnCount++; }
        int reserve = btnCount * Dpi.S(44) + Dpi.S(10);
        Rectangle tr = new Rectangle(x, 0, Math.Max(10, Width - x - reserve), Height);
        TextRenderer.DrawText(g, owner.Text, new Font("Microsoft YaHei", 9.5f), tr, txt,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (owner.ControlBox)
        {
            DrawBtn(g, rClose, 2, hot == 2, dark);
            if (owner.MaximizeBox) DrawBtn(g, rMax, 1, hot == 1, dark);
            if (owner.MinimizeBox) DrawBtn(g, rMin, 0, hot == 0, dark);
        }
    }

    void DrawBtn(Graphics g, Rectangle r, int kind, bool hover, bool dark)
    {
        if (hover)
        {
            Color bg = kind == 2 ? Color.FromArgb(214, 58, 48) : (dark ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0));
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, r);
        }
        Color fg = hover && kind == 2 ? Color.White : (dark ? Color.FromArgb(235, 240, 246) : Color.FromArgb(52, 62, 74));
        using (Pen pen = new Pen(fg, Math.Max(1f, Dpi.S(1))))
        {
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            int s = Dpi.S(4);
            if (kind == 2)
            {
                g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                g.DrawLine(pen, cx - s, cy + s, cx + s, cy - s);
            }
            else if (kind == 1)
            {
                g.DrawRectangle(pen, cx - s, cy - s, s * 2, s * 2);
            }
            else
            {
                g.DrawLine(pen, cx - s, cy, cx + s, cy);
            }
        }
    }

    static Color Lighten(Color c, float k) { return Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * k), (int)(c.G + (255 - c.G) * k), (int)(c.B + (255 - c.B) * k)); }
    static Color Darken(Color c, float k) { return Color.FromArgb(c.A, (int)(c.R * (1 - k)), (int)(c.G * (1 - k)), (int)(c.B * (1 - k))); }
}

// 右下角缩放柄（无边框窗口用）
class ChromeGrip : Control
{
    readonly Form owner;
    bool drag;
    Point start;
    Size startSize;

    public ChromeGrip(Form f)
    {
        owner = f;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        Size = new Size(Dpi.S(16), Dpi.S(16));
        Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        Location = new Point(f.ClientSize.Width - Width, f.ClientSize.Height - Height);
        Cursor = Cursors.SizeNWSE;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            drag = true;
            start = Cursor.Position;
            startSize = owner.Size;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (drag)
        {
            Point p = Cursor.Position;
            int w = Math.Max(owner.MinimumSize.Width, startSize.Width + (p.X - start.X));
            int h = Math.Max(owner.MinimumSize.Height, startSize.Height + (p.Y - start.Y));
            owner.Size = new Size(w, h);
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { drag = false; base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        using (Pen p = new Pen(Color.FromArgb(90, 110, 130)))
            for (int i = 0; i < 3; i++)
                e.Graphics.DrawLine(p, Width - Dpi.S(3) - i * Dpi.S(3), Height - Dpi.S(2),
                    Width - Dpi.S(2), Height - Dpi.S(3) - i * Dpi.S(3));
    }
}