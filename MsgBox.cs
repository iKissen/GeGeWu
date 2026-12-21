using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using DesktopGrids;

// 自绘消息框：替代系统 MessageBox，避免 Win7 风格的白色标题栏
static class MsgBox
{
    public static DialogResult Show(string text) { return Core(null, text, "", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(string text, string caption) { return Core(null, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons) { return Core(null, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return Core(null, text, caption, buttons, icon, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def) { return Core(null, text, caption, buttons, icon, def); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def, MessageBoxOptions opts) { return Core(null, text, caption, buttons, icon, def); }

    public static DialogResult Show(IWin32Window owner, string text) { return Core(owner, text, "", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(IWin32Window owner, string text, string caption) { return Core(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons) { return Core(owner, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return Core(owner, text, caption, buttons, icon, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def) { return Core(owner, text, caption, buttons, icon, def); }
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def, MessageBoxOptions opts) { return Core(owner, text, caption, buttons, icon, def); }

    static DialogResult Core(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def)
    {
        using (Form f = Build(text, caption, buttons, icon))
        {
            if (owner != null) f.StartPosition = FormStartPosition.CenterParent;
            return f.ShowDialog(owner);
        }
    }

    public static Form Build(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
    {
        if (string.IsNullOrEmpty(caption)) caption = I18n.T("appName");
        Form f = new Form();
        {
            // 固定中性对话框调色板：米白纸张 + 金色强调，不随组件/工具皮肤变化（深浅主题仅切明暗底）
            bool dark = !Theme.Light;
            WidgetPalette pal = new WidgetPalette();
            pal.Night = dark;
            if (dark)
            {
                pal.Bg1 = Color.FromArgb(46, 50, 60); pal.Bg2 = Color.FromArgb(28, 31, 38);
                pal.Text = Color.FromArgb(232, 236, 242); pal.Hint = Color.FromArgb(160, 168, 180);
                pal.Accent = Color.FromArgb(201, 162, 39); pal.ListBg = Color.FromArgb(40, 44, 54);
                pal.ListText = Color.FromArgb(232, 236, 242); pal.Highlight = Color.FromArgb(201, 162, 39);
            }
            else
            {
                pal.Bg1 = Color.FromArgb(252, 248, 242); pal.Bg2 = Color.FromArgb(240, 232, 219);
                pal.Text = Color.FromArgb(52, 42, 36); pal.Hint = Color.FromArgb(120, 108, 92);
                pal.Accent = Color.FromArgb(184, 137, 43); pal.ListBg = Color.FromArgb(250, 243, 232);
                pal.ListText = Color.FromArgb(52, 42, 36); pal.Highlight = Color.FromArgb(184, 137, 43);
            }
            Color bgTop = pal.Bg1;
            Color bgBottom = pal.Bg2;
            Color cardFill = dark ? Color.FromArgb(244, 54, 58, 68) : Color.FromArgb(244, 255, 255, 255);
            Color cardText = pal.Text;
            f.Text = caption;
            f.Icon = Ui.AppIcon();
            f.StartPosition = FormStartPosition.CenterScreen;
            f.MinimizeBox = false; f.MaximizeBox = false;
            f.ShowInTaskbar = false;
            f.BackColor = dark ? Color.FromArgb(34, 37, 46) : pal.ListBg;
            Chrome.SetBarColor(f, f.BackColor);
            f.ForeColor = Theme.Text;
            f.Font = new Font("Microsoft YaHei", 9.5f);
            f.ClientSize = new Size(Dpi.S(400), Dpi.S(154));
            Chrome.Apply(f);
            int h = Chrome.TitleH(f);

            Rectangle card = new Rectangle(Dpi.S(16), h + Dpi.S(12), f.ClientSize.Width - Dpi.S(32), Dpi.S(84));
            Bitmap bg = Skin.DialogBgImage();
            f.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (LinearGradientBrush b = new LinearGradientBrush(f.ClientRectangle, bgTop, bgBottom, 90f))
                    g.FillRectangle(b, f.ClientRectangle);
                if (bg != null)
                {
                    try
                    {
                        float sc = Math.Max((float)f.ClientSize.Width / bg.Width, (float)f.ClientSize.Height / bg.Height);
                        int dw = (int)(bg.Width * sc) + 1, dh = (int)(bg.Height * sc) + 1;
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(bg, (f.ClientSize.Width - dw) / 2, (f.ClientSize.Height - dh) / 2, dw, dh);
                        using (SolidBrush veil = new SolidBrush(Color.FromArgb(120, bgTop))) g.FillRectangle(veil, f.ClientRectangle);
                    }
                    catch { }
                }
                using (GraphicsPath path = WidgetTheme.Round(card, Dpi.S(12)))
                {
                    using (SolidBrush b = new SolidBrush(cardFill)) g.FillPath(b, path);
                    using (Pen pen = new Pen(Color.FromArgb(dark ? 60 : 200, 255, 255, 255))) g.DrawPath(pen, path);
                }
            };
            f.FormClosed += delegate { if (bg != null) bg.Dispose(); };

            if (icon != MessageBoxIcon.None)
            {
                Label badge = new Label();
                badge.Text = IconGlyph(icon);
                badge.TextAlign = ContentAlignment.MiddleCenter;
                badge.Font = new Font("Microsoft YaHei", 14f, FontStyle.Bold);
                badge.ForeColor = IconColor(icon);
                badge.BackColor = cardFill;
                badge.SetBounds(Dpi.S(30), card.Y + (card.Height - Dpi.S(30)) / 2, Dpi.S(30), Dpi.S(30));
                f.Controls.Add(badge);
            }

            Label msg = new Label();
            msg.Text = text;
            msg.AutoSize = false;
            msg.BackColor = Color.Transparent;
            msg.ForeColor = cardText;
            msg.Font = new Font("Microsoft YaHei", 10f);
            msg.SetBounds(icon == MessageBoxIcon.None ? Dpi.S(30) : Dpi.S(72), card.Y + Dpi.S(16),
                f.ClientSize.Width - (icon == MessageBoxIcon.None ? Dpi.S(60) : Dpi.S(102)), Dpi.S(52));
            f.Controls.Add(msg);

            string[] labels = ButtonLabels(buttons);
            DialogResult[] results = ButtonResults(buttons);
            int bw = Dpi.S(84), bh = Dpi.S(30), gap = Dpi.S(10);
            int totalW = labels.Length * bw + (labels.Length - 1) * gap;
            int bx = f.ClientSize.Width - Dpi.S(18) - totalW;
            int by = card.Bottom + Dpi.S(12);
            GlassButton first = null;
            for (int i = 0; i < labels.Length; i++)
            {
                GlassButton b = new GlassButton(labels[i], i == 0);
                b.Palette = pal;
                b.TextColor = cardText;
                if (i == 0) b.PrimaryColor = pal.Highlight;
                b.Pill = true;
                b.SetBounds(bx + i * (bw + gap), by, bw, bh);
                DialogResult dr = results[i];
                b.Click += delegate { f.DialogResult = dr; f.Close(); };
                f.Controls.Add(b);
                if (i == 0) first = b;
            }
            if (first != null) f.AcceptButton = first;
            if (buttons == MessageBoxButtons.OKCancel || buttons == MessageBoxButtons.YesNoCancel || buttons == MessageBoxButtons.RetryCancel)
            {
                GlassButton cancel = null;
                foreach (Control c in f.Controls) { GlassButton gb = c as GlassButton; if (gb != null && gb.Text == I18n.T("cancel")) cancel = gb; }
                if (cancel != null) f.CancelButton = cancel;
            }
            f.Shown += delegate { if (first != null) first.Focus(); };
            return f;
        }
    }

    static string IconGlyph(MessageBoxIcon i)
    {
        switch (i)
        {
            case MessageBoxIcon.Question: return "?";
            case MessageBoxIcon.Warning: return "!";
            case MessageBoxIcon.Error: return "×";
            default: return "i";
        }
    }

    static Color IconColor(MessageBoxIcon i)
    {
        switch (i)
        {
            case MessageBoxIcon.Warning: return Color.FromArgb(214, 150, 40);
            case MessageBoxIcon.Error: return Color.FromArgb(190, 60, 54);
            case MessageBoxIcon.Question: return Color.FromArgb(62, 124, 186);
            default: return Color.FromArgb(84, 150, 110);
        }
    }

    static string[] ButtonLabels(MessageBoxButtons b)
    {
        switch (b)
        {
            case MessageBoxButtons.OKCancel: return new string[] { I18n.T("ok"), I18n.T("cancel") };
            case MessageBoxButtons.YesNo: return new string[] { I18n.T("yes"), I18n.T("no") };
            case MessageBoxButtons.YesNoCancel: return new string[] { I18n.T("yes"), I18n.T("no"), I18n.T("cancel") };
            case MessageBoxButtons.RetryCancel: return new string[] { I18n.T("retry"), I18n.T("cancel") };
            case MessageBoxButtons.AbortRetryIgnore: return new string[] { I18n.T("abort"), I18n.T("retry"), I18n.T("ignore") };
            default: return new string[] { I18n.T("ok") };
        }
    }

    static DialogResult[] ButtonResults(MessageBoxButtons b)
    {
        switch (b)
        {
            case MessageBoxButtons.OKCancel: return new DialogResult[] { DialogResult.OK, DialogResult.Cancel };
            case MessageBoxButtons.YesNo: return new DialogResult[] { DialogResult.Yes, DialogResult.No };
            case MessageBoxButtons.YesNoCancel: return new DialogResult[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel };
            case MessageBoxButtons.RetryCancel: return new DialogResult[] { DialogResult.Retry, DialogResult.Cancel };
            case MessageBoxButtons.AbortRetryIgnore: return new DialogResult[] { DialogResult.Abort, DialogResult.Retry, DialogResult.Ignore };
            default: return new DialogResult[] { DialogResult.OK };
        }
    }
}