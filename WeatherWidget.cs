using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using DesktopGrids;

// 桌面天气卡：复用传书 CsWeather 数据源，玻璃小窗，可隐藏、托盘唤回
static class Weather
{
    static WeatherWidget form;

    public static bool IsOpen { get { return form != null && !form.IsDisposed && form.Visible; } }

    public static void Open()
    {
        if (!AppData.WeatherEnabled || AppData.IntranetMode) return;
        Island.ShowModule("weather");
    }

    public static void CloseIfDisabled()
    {
        if (AppData.WeatherEnabled && !AppData.IntranetMode) return;
        if (form != null && !form.IsDisposed) form.Close();
    }
}

class WeatherWidget : Form
{
    WidgetPalette pal;
    Color lastBar = Color.Empty;   // 标题条跟随天色，避免残留朱砂
    System.Windows.Forms.Timer refresh;

    public WeatherWidget()
    {
        Text = I18n.T("weatherTitle");
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(Dpi.S(196), Dpi.S(128));
        pal = WidgetTheme.Get(AppData.WidgetSkin);
        WidgetTheme.Apply(this, pal);
        this.BackColor = Color.FromArgb(70, 110, 150);   // 覆盖日历皮肤的朱砂底，天气卡由 OnPaint 铺满天色
        Chrome.Apply(this);   // 显式套自绘无边框标题栏，避免残留系统标题栏边框
        // 整窗圆角透明（四角裁掉，露出桌面）
        Shown += delegate { ApplyRound(); };
        Resize += delegate { ApplyRound(); };
        Font = new Font("Microsoft YaHei", 9f);
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;

        Paint += OnPaint;
        // 拖动：按住卡片任意处移动（复用统一窗口外壳的拖动）
        MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Chrome.Drag(this);
        };
        // 关闭 = 隐藏（不销毁），托盘可再唤回
        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        };

        refresh = new System.Windows.Forms.Timer();
        refresh.Interval = 600000;   // 10 分钟刷新一次，极低开销
        refresh.Tick += delegate { FaultGuard.Run("weather.refresh", delegate { Invalidate(); }); };
        refresh.Start();
        FormClosed += delegate { try { refresh.Stop(); refresh.Dispose(); } catch { } };

        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Right - ClientSize.Width - Dpi.S(20), Dpi.S(90));
    }

    void OnPaint(object sender, PaintEventArgs e)
    {
        try { PaintCore(e); }
        catch (Exception ex)
        {
            FaultGuard.Report("weather.paint", ex);
            try { e.Graphics.Clear(Color.FromArgb(70, 110, 150)); } catch { }
        }
    }

    void PaintCore(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        int top = Chrome.TitleH(this);
        Rectangle full = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
        Rectangle card = new Rectangle(Dpi.S(10), top + Dpi.S(8), ClientSize.Width - Dpi.S(20), ClientSize.Height - top - Dpi.S(16));

        CsWeatherInfo w = CsWeather.Current;
        bool has = w != null && !string.IsNullOrEmpty(w.Temp);
        string glyph = has ? (w.Glyph ?? "☀") : "≡";

        // 背景随天气：先铺满整个客户区（盖掉 Apply 里 PaintBackdrop 的朱砂底，含圆角外的四角），再画轻装饰
        Color skyTop, skyBot, textCol, subCol;
        SkyColors(glyph, has ? (w.Text ?? "") : "", out skyTop, out skyBot, out textCol, out subCol);
        if (lastBar != skyTop) { lastBar = skyTop; try { Chrome.SetBarColor(this, skyTop); } catch { } }
        using (LinearGradientBrush lb0 = new LinearGradientBrush(full, skyTop, skyBot, LinearGradientMode.Vertical))
            g.FillRectangle(lb0, full);
        Region old = g.Clip;
        using (GraphicsPath gp = Rounded(full, Dpi.S(14)))
        {
            g.SetClip(gp);
            DrawMotif(g, full, glyph, has ? (w.Text ?? "") : "");
            g.ResetClip();
            using (Pen p = new Pen(Color.FromArgb(70, 255, 255, 255))) g.DrawPath(p, gp);
        }
        g.Clip = old;

        // 左：天气图标
        Rectangle iconR = new Rectangle(card.X + Dpi.S(12), card.Y + Dpi.S(10), Dpi.S(48), Dpi.S(48));
        if (has) { try { CsUi.DrawWeatherIcon(g, iconR, w.Glyph); } catch { } }
        else
        {
            using (Font f = new Font("Segoe UI", 22f))
            using (SolidBrush b = new SolidBrush(subCol))
                g.DrawString("≡", f, b, iconR.X + Dpi.S(6), iconR.Y + Dpi.S(2));
        }

        // 右：温度 + 城市/状况
        int tx = iconR.Right + Dpi.S(10);
        using (Font ft = new Font("Microsoft YaHei", 20f, FontStyle.Bold))
        using (SolidBrush b = new SolidBrush(textCol))
            g.DrawString(has ? w.Temp : "--", ft, b, tx, card.Y + Dpi.S(8));

        using (Font fc = new Font("Microsoft YaHei", 9f))
        using (SolidBrush b = new SolidBrush(subCol))
        {
            string city = has && !string.IsNullOrEmpty(w.City) ? w.City : (AppData.Lang == "en" ? "City" : "城市");
            string cond = has && !string.IsNullOrEmpty(w.Text) ? w.Text : (AppData.Lang == "en" ? "Tap tray to fetch" : "离线时不显示");
            g.DrawString(city, fc, b, tx, card.Y + Dpi.S(40));
            g.DrawString(cond, fc, b, tx, card.Y + Dpi.S(58));
        }
    }

    // 依据天气符号（含昼夜）给天色渐变 + 文字色
    static void SkyColors(string glyph, string text, out Color top, out Color bot, out Color textCol, out Color subCol)
    {
        bool night = text.IndexOf('夜') >= 0 || text.IndexOf('晚') >= 0;
        switch (glyph)
        {
            case "☀":
                if (night) { top = Color.FromArgb(28, 38, 66); bot = Color.FromArgb(58, 74, 116); }
                else { top = Color.FromArgb(64, 150, 214); bot = Color.FromArgb(150, 205, 240); }
                textCol = Color.White; subCol = Color.FromArgb(235, 255, 255, 255); break;
            case "⛅":
                if (night) { top = Color.FromArgb(46, 56, 84); bot = Color.FromArgb(96, 110, 140); }
                else { top = Color.FromArgb(120, 150, 186); bot = Color.FromArgb(196, 214, 232); }
                textCol = Color.White; subCol = Color.FromArgb(240, 255, 255, 255); break;
            case "☂":
                top = Color.FromArgb(74, 92, 118); bot = Color.FromArgb(126, 146, 170);
                textCol = Color.White; subCol = Color.FromArgb(235, 255, 255, 255); break;
            case "❄":
                top = Color.FromArgb(120, 160, 200); bot = Color.FromArgb(222, 238, 248);
                textCol = Color.FromArgb(34, 48, 62); subCol = Color.FromArgb(70, 34, 48, 62); break;
            case "⚡":
                top = Color.FromArgb(52, 52, 80); bot = Color.FromArgb(104, 104, 138);
                textCol = Color.White; subCol = Color.FromArgb(235, 255, 255, 255); break;
            case "≡":
                top = Color.FromArgb(120, 130, 142); bot = Color.FromArgb(184, 192, 200);
                textCol = Color.White; subCol = Color.FromArgb(235, 255, 255, 255); break;
            default: // 阴
                top = Color.FromArgb(104, 116, 134); bot = Color.FromArgb(168, 178, 192);
                textCol = Color.White; subCol = Color.FromArgb(235, 255, 255, 255); break;
        }
    }

    // 卡片内的低透明度氛围装饰，避免影响文字可读
    static void DrawMotif(Graphics g, Rectangle card, string glyph, string text)
    {
        bool night = text.IndexOf('夜') >= 0 || text.IndexOf('晚') >= 0;
        if (glyph == "☀")
        {
            if (night)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 255, 255, 235)))
                    g.FillEllipse(b, card.Right - Dpi.S(40), card.Y + Dpi.S(10), Dpi.S(20), Dpi.S(20));
                using (Pen p = new Pen(Color.FromArgb(120, 255, 255, 255)))
                {
                    int[][] pts = { new int[]{40,18}, new int[]{64,30}, new int[]{92,16}, new int[]{120,26} };
                    foreach (int[] pt in pts) { int x = card.X + Dpi.S(pt[0]), y = card.Y + Dpi.S(pt[1]); g.DrawLine(p, x, y, x + 2, y); }
                }
            }
            else
            {
                Rectangle glow = new Rectangle(card.Right - Dpi.S(70), card.Y - Dpi.S(20), Dpi.S(90), Dpi.S(90));
                using (GraphicsPath sp = new GraphicsPath())
                {
                    sp.AddEllipse(glow);
                    using (PathGradientBrush pg = new PathGradientBrush(sp))
                    { pg.CenterColor = Color.FromArgb(90, 255, 244, 180); pg.SurroundColors = new Color[] { Color.FromArgb(0, 255, 244, 180) }; g.FillEllipse(pg, glow); }
                }
            }
        }
        else if (glyph == "☂" || glyph == "⚡")
        {
            using (Pen p = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, (float)Dpi.S(1))))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                for (int i = 0; i < 9; i++)
                {
                    int x = card.X + Dpi.S(16) + i * Dpi.S(20);
                    int y = card.Y + Dpi.S(24) + (i % 3) * Dpi.S(14);
                    g.DrawLine(p, x, y, x - Dpi.S(6), y + Dpi.S(16));
                }
            }
        }
        else if (glyph == "❄")
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 255, 255, 255)))
                for (int i = 0; i < 16; i++)
                {
                    int x = card.X + ((i * 37) % (card.Width - Dpi.S(16))) + Dpi.S(8);
                    int y = card.Y + ((i * 53) % (card.Height - Dpi.S(16))) + Dpi.S(8);
                    g.FillEllipse(b, x, y, Dpi.S(3), Dpi.S(3));
                }
        }
        else if (glyph == "⛅" || glyph == "≡" || glyph == "☁")
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
            {
                g.FillEllipse(b, card.X + Dpi.S(30), card.Y + Dpi.S(60), Dpi.S(46), Dpi.S(24));
                g.FillEllipse(b, card.X + Dpi.S(60), card.Y + Dpi.S(54), Dpi.S(54), Dpi.S(30));
                g.FillEllipse(b, card.X + Dpi.S(96), card.Y + Dpi.S(62), Dpi.S(44), Dpi.S(22));
            }
        }
    }

    void ApplyRound()
    {
        try
        {
            int rad = Dpi.S(16);
            using (GraphicsPath gp = Rounded(new Rectangle(0, 0, Width, Height), rad))
                Region = new Region(gp);
        }
        catch { }
    }

    static GraphicsPath Rounded(Rectangle r, int rad)
    {
        GraphicsPath gp = new GraphicsPath();
        int d = rad * 2;
        gp.AddArc(r.X, r.Y, d, d, 180, 90);
        gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        gp.CloseFigure();
        return gp;
    }
}
