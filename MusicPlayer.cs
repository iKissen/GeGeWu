using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using DesktopGrids;

// 简约本地音乐播放器：MCI（winmm）播放 mp3/wav/wma，零第三方库
static class Music
{
    static MusicForm form;

    public static bool IsOpen { get { return form != null && !form.IsDisposed && form.Visible; } }
    public static bool HasEngine { get { return form != null && !form.IsDisposed; } }

    // 灵动岛读取播放状态的轻量桥（由 MusicForm 维护）：没打开过播放器时全部为默认值
    public static string Track = "", Artist = "";
    public static bool HasTrack, Playing;
    public static int PosSec, LenSec;
    public static int Index = -1;
    public static bool HasLyrics;
    public static string LrcPrev = "", LrcNow = "", LrcNext = "";
    public static string[] PlaylistNames = new string[0];
    public static Action Toggle, Next, Prev;
    public static int PlayMode { get { return ((AppData.MusicPlayMode % 3) + 3) % 3; } }

    public static void CyclePlayMode()
    {
        FaultGuard.Run("music.mode", delegate
        {
            EnsureEngine();
            if (form != null) form.CyclePlayModePublic();
            else
            {
                AppData.MusicPlayMode = (PlayMode + 1) % 3;
                AppData.SaveSettings();
            }
        });
    }

    // 隐藏实例：灵动岛内嵌音乐页直接使用引擎，不再弹出独立播放器窗口
    public static void EnsureEngine()
    {
        if (!AppData.MusicEnabled) return;
        if (form == null || form.IsDisposed)
            form = FaultGuard.Get<MusicForm>("music.engine", delegate { return new MusicForm(); }, null);
    }

    public static void SyncPlaylist(List<string> pl)
    {
        string[] names = new string[pl.Count];
        for (int i = 0; i < pl.Count; i++) names[i] = Path.GetFileName(pl[i]);
        bool same = names.Length == PlaylistNames.Length;
        if (same) for (int i = 0; i < names.Length; i++) if (names[i] != PlaylistNames[i]) { same = false; break; }
        if (!same) PlaylistNames = names;
    }

    public static void PlayIndex(int i)
    {
        FaultGuard.Run("music.play", delegate
        {
            EnsureEngine();
            if (form != null) form.PlayIndexPublic(i);
        });
    }

    public static void AddFiles()
    {
        FaultGuard.Run("music.add", delegate
        {
            EnsureEngine();
            if (form != null) form.AddFilesPublic();
        });
    }

    public static void AddFolder()
    {
        FaultGuard.Run("music.addfolder", delegate
        {
            EnsureEngine();
            if (form != null) form.AddFolderPublic();
        });
    }

    public static void SeekRatio(float ratio)
    {
        FaultGuard.Run("music.seek", delegate
        {
            if (form != null) form.SeekRatioPublic(ratio);
        });
    }

    public static void Open()
    {
        if (!AppData.MusicEnabled) return;
        FaultGuard.Run("music.open", delegate
        {
            EnsureEngine();
            Island.ShowModule("music");
        });
    }

    public static void CloseIfDisabled()
    {
        if (AppData.MusicEnabled) return;
        if (form != null && !form.IsDisposed) form.Close();
    }
}

class LrcLine
{
    public int Ms;
    public string Text = "";
}

class MusicForm : Form
{
    const string Alias = "ggmusic";
    [DllImport("winmm.dll", CharSet = CharSet.Auto)]
    static extern int mciSendString(string cmd, StringBuilder ret, int retLen, IntPtr hwnd);

    static string Mci(string cmd)
    {
        StringBuilder sb = new StringBuilder(256);
        int r = mciSendString(cmd, sb, sb.Capacity, IntPtr.Zero);
        return r == 0 ? sb.ToString().Trim() : "";
    }

    readonly List<string> playlist = new List<string>();
    ComboBox combo, skinCombo;
    Label now, artist, lrcPrev, lrcNow, lrcNext, time;
    GlassButton playBtn, prevBtn, stopBtn, nextBtn, modeBtn, menuBtn;
    ToolTip modeTip;
    GlassSlider seek, vol;
    WidgetPalette pal;
    readonly string[] skinKeys = { "lilac", "vermilion", "cloud", "blue", "sand", "night" };
    Timer tick;
    bool opened, playing, paused, dragging, suppressCombo;
    readonly Random rng = new Random();
    int index = -1;
    long lengthMs;
    List<LrcLine> lrc = new List<LrcLine>();
    Rectangle lyricsRect, barRect;
    Image cover;                 // 当前曲目封面（ID3 APIC 或同目录封面图），可空
    int mode;                    // 显示模式：0=歌词 1=封面 2=波形（屏保式线条/海浪）
    double wavePhase;            // 波形动画相位
    Timer waveTimer;             // 波形重绘计时（仅波形模式且可见时运行）
    PcmPlayer pcm = new PcmPlayer();  // MCI 不可用时的 PCM WAV 回退引擎
    WmpPlayer wmp = new WmpPlayer();  // MCI 不可用时的压缩音频（mp3 等）回退引擎
    int engine;                  // 0=MCI  1=PCM(waveOut)  2=WMP(COM)
    bool UsePcm { get { return engine == 1; } }
    bool UseWmp { get { return engine == 2; } }

    public MusicForm()
    {
        Text = I18n.T("musicTitle");
        Icon = Ui.AppIcon();
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(Dpi.S(420), Dpi.S(244));
        MinimumSize = new Size(Dpi.S(380), Dpi.S(236));
        MaximumSize = new Size(Dpi.S(600), Dpi.S(340));
        MaximizeBox = false;
        Font = new Font("Microsoft YaHei", 9f);
        pal = WidgetTheme.Get(AppData.MusicSkin);
        WidgetTheme.Apply(this, pal);
        Paint += delegate(object s, PaintEventArgs e)
        {
            FaultGuard.Run("music.paint", delegate
            {
                if (lyricsRect.Width > 4) WidgetTheme.Card(e.Graphics, lyricsRect, Dpi.S(10), pal);
                if (barRect.Width > 4) WidgetTheme.Card(e.Graphics, barRect, Dpi.S(10), pal);
                if (mode == 1 && cover != null) DrawCover(e.Graphics);
                else if (mode == 2) DrawWave(e.Graphics);
            });
        };
        ShowInTaskbar = true;

        now = new Label();
        now.Text = I18n.T("musicNoTrack");
        now.ForeColor = pal.Text;
        now.Font = new Font("Microsoft YaHei", 11f, FontStyle.Bold);
        now.AutoEllipsis = true;
        now.BackColor = Color.Transparent;
        Controls.Add(now);

        artist = new Label();
        artist.ForeColor = pal.Hint;
        artist.Font = new Font("Microsoft YaHei", 8.5f);
        artist.AutoEllipsis = true;
        artist.BackColor = Color.Transparent;
        Controls.Add(artist);

        lrcPrev = LrcLabel(pal.Hint, 8.5f);
        lrcNow = LrcLabel(pal.Accent, 10.5f);
        lrcNow.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
        lrcNext = LrcLabel(pal.Hint, 8.5f);
        lrcPrev.Text = "";
        lrcNow.Text = I18n.T("musicNoLyrics");
        lrcNext.Text = "";
        Controls.Add(lrcPrev); Controls.Add(lrcNow); Controls.Add(lrcNext);

        seek = new GlassSlider();
        seek.Palette = pal;
        seek.Minimum = 0; seek.Maximum = 1000;
        seek.MouseDown += delegate { dragging = true; };
        seek.MouseUp += delegate
        {
            dragging = false;
            if (opened)
            {
                if (UsePcm) pcm.Seek(seek.Value);
                else if (UseWmp) wmp.Seek(seek.Value);
                else { Mci("seek " + Alias + " to " + seek.Value); if (playing && !paused) Mci("play " + Alias); }
            }
        };
        Controls.Add(seek);

        time = new Label();
        time.Text = "00:00 / 00:00";
        time.ForeColor = pal.Hint;
        time.Font = new Font("Microsoft YaHei", 8f);
        time.BackColor = Color.Transparent;
        Controls.Add(time);

        menuBtn = new GlassButton(I18n.T("musicMenu"), false);
        menuBtn.Palette = pal;
        menuBtn.Pill = true;
        menuBtn.Font = new Font("Microsoft YaHei", 8.8f);
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Font = new Font("Microsoft YaHei", 9f);
        menu.Items.Add(I18n.T("musicAddFiles"), null, delegate { AddFiles(); });
        menu.Items.Add(I18n.T("musicAddFolder"), null, delegate { AddFolder(); });
        menu.Items.Add(AppData.Lang == "en" ? "Built-in: Jasmine" : "内置 · 茉莉花", null, delegate { AddBuiltIn(); });
        menuBtn.Click += delegate { menu.Show(menuBtn, new Point(0, menuBtn.Height)); };
        Controls.Add(menuBtn);

        prevBtn = Transport("⏮");
        playBtn = Transport("▶");
        playBtn.Primary = true;
        playBtn.Font = new Font("Microsoft YaHei", 12f, FontStyle.Bold);
        stopBtn = Transport("■");
        nextBtn = Transport("⏭");
        modeBtn = Transport("→");
        modeBtn.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
        prevBtn.Click += delegate { PlayPrev(); };
        playBtn.Click += delegate { TogglePlay(); };
        stopBtn.Click += delegate { Stop(); };
        nextBtn.Click += delegate { PlayNext(); };
        modeBtn.Click += delegate { CyclePlayModePublic(); };
        Music.Toggle = delegate { TogglePlay(); };
        Music.Next = delegate { PlayNext(); };
        Music.Prev = delegate { PlayPrev(); };
        modeTip = new ToolTip();
        Controls.Add(prevBtn); Controls.Add(playBtn); Controls.Add(stopBtn); Controls.Add(nextBtn); Controls.Add(modeBtn);
        UpdateModeButton();

        combo = new ComboBox();
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.FlatStyle = FlatStyle.Flat;
        combo.BackColor = pal.ListBg; combo.ForeColor = pal.Text;
        combo.Font = new Font("Microsoft YaHei", 8.5f);
        combo.SelectedIndexChanged += delegate
        {
            if (suppressCombo) return;
            if (combo.SelectedIndex >= 0) PlayAt(combo.SelectedIndex);
        };
        Controls.Add(combo);

        skinCombo = new ComboBox();
        skinCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        skinCombo.FlatStyle = FlatStyle.Flat;
        skinCombo.BackColor = pal.ListBg; skinCombo.ForeColor = pal.Text;
        skinCombo.Font = new Font("Microsoft YaHei", 8.5f);
        for (int i = 0; i < skinKeys.Length; i++) skinCombo.Items.Add(I18n.T("skin_" + skinKeys[i]));
        int cur = Array.IndexOf(skinKeys, AppData.MusicSkin);
        skinCombo.SelectedIndex = cur < 0 ? 0 : cur;
        skinCombo.SelectedIndexChanged += delegate
        {
            int i = skinCombo.SelectedIndex;
            if (i < 0 || i >= skinKeys.Length) return;
            if (AppData.MusicSkin == skinKeys[i]) return;
            AppData.MusicSkin = skinKeys[i];
            AppData.SaveSettings();
            ReloadSkin();
        };
        Controls.Add(skinCombo);

        vol = new GlassSlider();
        vol.Palette = pal;
        vol.Minimum = 0; vol.Maximum = 100;
        vol.Value = Math.Max(0, Math.Min(100, AppData.MusicVolume));
        vol.ValueChanged += delegate
        {
            AppData.MusicVolume = vol.Value;
            AppData.SaveSettings();
            SetVolume();
        };
        Controls.Add(vol);

        Resize += delegate { LayoutInner(); };
        Shown += delegate { LayoutInner(); };
        tick = new Timer();
        tick.Interval = 400;
        tick.Tick += delegate { FaultGuard.Run("music.tick", OnTick); };
        tick.Start();
        waveTimer = new Timer();
        waveTimer.Interval = 60;
        waveTimer.Tick += delegate
        {
            FaultGuard.Run("music.wave", delegate
            {
                wavePhase += 0.16;
                if (lyricsRect.Width > 4) Invalidate(new Rectangle(lyricsRect.X, lyricsRect.Y, lyricsRect.Width, lyricsRect.Height));
            });
        };
        FormClosed += delegate { try { tick.Stop(); tick.Dispose(); } catch { } try { waveTimer.Stop(); waveTimer.Dispose(); } catch { } FaultGuard.Run("music.close", StopInternal);
            Music.HasTrack = false; Music.Playing = false; Music.Track = ""; Music.Artist = ""; Music.PosSec = 0; Music.LenSec = 0;
            Music.HasLyrics = false; Music.LrcPrev = ""; Music.LrcNow = ""; Music.LrcNext = "";
            Music.Toggle = null; Music.Next = null; Music.Prev = null; };
        LayoutInner();
        SetVolume();
        // 首次/空列表时载入内置茉莉花（公有旋律+自合成，无版权）；只入列不自动播
        if (playlist.Count == 0)
        {
            string bi = BuiltInPath();
            if (bi != null) AddPaths(new string[] { bi });
        }
        ApplyDisplayMode();   // 无曲目时默认进入屏保式波形
        Music.Index = index;
        Music.SyncPlaylist(playlist);
        VisibleChanged += delegate { ApplyDisplayMode(); };
    }

    public void AddFilesPublic() { AddFiles(); }
    public void AddFolderPublic() { AddFolder(); }
    public void PlayIndexPublic(int i) { PlayAt(i); }

    public void CyclePlayModePublic()
    {
        AppData.MusicPlayMode = (Music.PlayMode + 1) % 3;
        AppData.SaveSettings();
        UpdateModeButton();
        Invalidate();
    }

    void UpdateModeButton()
    {
        if (modeBtn == null) return;
        int m = Music.PlayMode;
        modeBtn.Text = m == 0 ? "→" : (m == 1 ? "⇄" : "↻");
        if (modeTip != null)
        {
            string key = m == 0 ? "islandMusicTipModeSeq" : (m == 1 ? "islandMusicTipModeShuffle" : "islandMusicTipModeRepeat");
            modeTip.SetToolTip(modeBtn, I18n.T(key));
        }
    }

    int RandomIndex(int count)
    {
        if (count <= 1) return 0;
        if (index < 0 || index >= count) return rng.Next(count);
        int r = rng.Next(count - 1);
        if (r >= index) r++;
        return r;
    }

    int NextIndex(bool fromEnd)
    {
        int n = playlist.Count;
        if (n <= 0) return -1;
        int m = Music.PlayMode;
        if (fromEnd && m == 2) return index >= 0 && index < n ? index : 0;
        if (m == 1) return RandomIndex(n);
        if (index < 0) return 0;
        return (index + 1) % n;
    }

    int PrevIndex()
    {
        int n = playlist.Count;
        if (n <= 0) return -1;
        if (Music.PlayMode == 1) return RandomIndex(n);
        if (index < 0) return 0;
        return (index - 1 + n) % n;
    }

    void PlayNext()
    {
        if (playlist.Count == 0) return;
        PlayAt(NextIndex(false));
    }

    void PlayPrev()
    {
        if (playlist.Count == 0) return;
        PlayAt(PrevIndex());
    }
    public void SeekRatioPublic(float ratio)
    {
        if (!opened || lengthMs <= 0) return;
        if (ratio < 0f) ratio = 0f; else if (ratio > 1f) ratio = 1f;
        int v = (int)Math.Max(0, Math.Min(seek.Maximum, Math.Round(lengthMs * ratio)));
        seek.Value = v;
        if (UsePcm) pcm.Seek(v);
        else if (UseWmp) wmp.Seek(v);
        else { Mci("seek " + Alias + " to " + v); if (playing && !paused) Mci("play " + Alias); }
    }

    Label LrcLabel(Color c, float size)
    {
        Label l = new Label();
        l.ForeColor = c;
        l.BackColor = Color.Transparent;
        l.Font = new Font("Microsoft YaHei", size);
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.AutoEllipsis = true;
        return l;
    }

    GlassButton Transport(string text)
    {
        GlassButton b = new GlassButton(text, false);
        b.Palette = pal;
        b.Pill = true;
        b.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
        return b;
    }

    void LayoutInner()
    {
        int w = ClientSize.Width;
        int pad = Dpi.S(14);
        int oy = Chrome.TitleH(this);

        // 顶部：文件菜单 / 歌名
        int mw = Dpi.S(72), gap = Dpi.S(8);
        menuBtn.SetBounds(pad, oy + Dpi.S(7), mw, Dpi.S(24));
        now.SetBounds(pad + mw + gap, oy + Dpi.S(6), Math.Max(Dpi.S(120), w - pad * 2 - mw - gap), Dpi.S(24));

        artist.SetBounds(pad + mw + gap, oy + Dpi.S(32), Math.Max(Dpi.S(120), w - pad * 2 - mw - gap), Dpi.S(16));

        int ly = oy + Dpi.S(56);
        lrcPrev.SetBounds(pad, ly, w - pad * 2, Dpi.S(18));
        lrcNow.SetBounds(pad, ly + Dpi.S(20), w - pad * 2, Dpi.S(22));
        lrcNext.SetBounds(pad, ly + Dpi.S(44), w - pad * 2, Dpi.S(18));

        seek.SetBounds(pad, oy + Dpi.S(118), w - pad * 2, Dpi.S(20));
        time.SetBounds(pad, oy + Dpi.S(136), Dpi.S(140), Dpi.S(14));

        int by = oy + Dpi.S(156), bh = Dpi.S(34), bgap = Dpi.S(8);
        int x = pad;
        prevBtn.SetBounds(x, by, Dpi.S(38), bh); x += Dpi.S(38) + bgap;
        playBtn.SetBounds(x, by - Dpi.S(2), Dpi.S(52), Dpi.S(38)); x += Dpi.S(52) + bgap;
        stopBtn.SetBounds(x, by, Dpi.S(34), bh); x += Dpi.S(34) + bgap;
        nextBtn.SetBounds(x, by, Dpi.S(38), bh); x += Dpi.S(38) + bgap + Dpi.S(6);
        modeBtn.SetBounds(x, by, Dpi.S(34), bh); x += Dpi.S(34) + bgap + Dpi.S(6);
        vol.SetBounds(x, by + Dpi.S(6), Math.Max(Dpi.S(60), w - x - pad), Dpi.S(22));

        int cy = oy + Dpi.S(202);
        int sw = Dpi.S(86);
        combo.SetBounds(pad, cy, w - pad * 2 - sw - gap, Dpi.S(24));
        skinCombo.SetBounds(w - pad - sw, cy, sw, Dpi.S(24));

        lyricsRect = new Rectangle(pad - Dpi.S(4), oy + Dpi.S(52), w - (pad - Dpi.S(4)) * 2, Dpi.S(66));
        barRect = new Rectangle(pad - Dpi.S(4), by - Dpi.S(6), w - (pad - Dpi.S(4)) * 2, Dpi.S(48));
        Invalidate();
    }

    void AddFiles()
    {
        // 被灵动岛文档收纳的桌面文件带隐藏属性，默认不会出现在系统文件选择框里；
        // 打开选择框期间临时放出桌面上的音频文件，选完立即恢复隐藏并默认定位到桌面。
        string[] audioExts = { ".mp3", ".wav", ".wma", ".m4a", ".aac", ".flac" };
        List<string> revealed = AppData.TempRevealHiddenDesktopFiles(audioExts);
        try
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = I18n.T("musicAdd");
                d.Filter = "音频|*.mp3;*.wav;*.wma;*.m4a;*.aac;*.flac";
                d.Multiselect = true;
                try { d.InitialDirectory = AppData.Desktop; } catch { }
                if (d.ShowDialog(Visible ? this : null) != DialogResult.OK) return;
                AppData.ReHideTempRevealedFiles(revealed);
                revealed = null;
                AddPaths(d.FileNames, true);
            }
        }
        finally { if (revealed != null) AppData.ReHideTempRevealedFiles(revealed); }
    }

    void AddFolder()
    {
        using (FolderBrowserDialog d = new FolderBrowserDialog())
        {
            d.Description = I18n.T("musicAddFolder");
            if (d.ShowDialog(Visible ? this : null) != DialogResult.OK) return;
            List<string> found = new List<string>();
            try
            {
                foreach (string f in Directory.GetFiles(d.SelectedPath))
                    found.Add(f);
                foreach (string sub in Directory.GetDirectories(d.SelectedPath))
                {
                    try { found.AddRange(Directory.GetFiles(sub)); } catch { }
                    if (found.Count > 500) break;
                }
            }
            catch { }
            if (found.Count == 0) { Ui.Alert(I18n.T("musicTitle"), I18n.T("musicFolderEmpty")); return; }
            AddPaths(found.ToArray(), true);
        }
    }

    public void ReloadSkin()
    {
        pal = WidgetTheme.Get(AppData.MusicSkin);
        Tag = pal;
        BackColor = pal.Bg1;
        ForeColor = pal.Text;
        now.ForeColor = pal.Text;
        artist.ForeColor = pal.Hint;
        lrcPrev.ForeColor = pal.Hint;
        lrcNow.ForeColor = pal.Accent;
        lrcNext.ForeColor = pal.Hint;
        time.ForeColor = pal.Hint;
        foreach (Control c in Controls)
        {
            GlassButton b = c as GlassButton;
            if (b != null) b.Palette = pal;
            GlassSlider sl = c as GlassSlider;
            if (sl != null) sl.Palette = pal;
            ComboBox cb = c as ComboBox;
            if (cb != null) { cb.BackColor = pal.ListBg; cb.ForeColor = pal.Text; }
        }
        Invalidate(true);
    }

    void AddPaths(string[] fs) { AddPaths(fs, false); }

    void AddPaths(string[] fs, bool autoPlay)
    {
        int added = 0, firstNew = -1;
        suppressCombo = true;
        foreach (string f in fs)
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext != ".mp3" && ext != ".wav" && ext != ".wma" && ext != ".m4a" && ext != ".aac" && ext != ".flac") continue;
            if (playlist.Contains(f)) continue;
            playlist.Add(f);
            combo.Items.Add(Path.GetFileName(f));
            if (firstNew < 0) firstNew = playlist.Count - 1;
            added++;
        }
        suppressCombo = false;
        Music.SyncPlaylist(playlist);
        Music.Index = index;
        if (added == 0) return;
        // 用户主动选的文件：切到新加的第一首并立即播放，避免「选了没反应/列表里看不到」
        if (autoPlay && firstNew >= 0)
        {
            suppressCombo = true;
            combo.SelectedIndex = firstNew;
            suppressCombo = false;
            PlayAt(firstNew);
        }
        else if (index < 0) { index = 0; combo.SelectedIndex = 0; }
    }

    // 从内嵌资源释放内置茉莉花到数据目录，返回完整路径；失败返回 null
    string BuiltInPath()
    {
        try
        {
            string dir = Path.Combine(AppData.DataRoot, "music");
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, "茉莉花.wav");
            if (!File.Exists(target))
            {
                using (Stream src = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("moli.wav"))
                {
                    if (src == null) return null;
                    string tmp = target + ".tmp";
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                    }
                    File.Move(tmp, target);
                }
            }
            return File.Exists(target) ? target : null;
        }
        catch { return null; }
    }

    void AddBuiltIn()
    {
        string p = BuiltInPath();
        if (p == null) { Ui.Alert(I18n.T("musicTitle"), I18n.T("musicCannotPlay")); return; }
        if (playlist.Contains(p)) { int ix = playlist.IndexOf(p); PlayAt(ix); return; }
        AddPaths(new string[] { p }, true);
    }

    void PlayAt(int i)
    {
        if (playlist.Count == 0) return;
        if (i < 0) i = playlist.Count - 1;
        if (i >= playlist.Count) i = 0;
        index = i;
        Music.Index = i;
        Music.SyncPlaylist(playlist);
        if (combo.SelectedIndex != i) { suppressCombo = true; combo.SelectedIndex = i; suppressCombo = false; }
        StopInternal();
        string path = playlist[i];
        LoadMeta(path);
        SyncIsland();
        bool isWav = Path.GetExtension(path).ToLowerInvariant() == ".wav";
        string type = isWav ? "waveaudio" : "mpegvideo";
        Mci("open \"" + path + "\" type " + type + " alias " + Alias);
        if (Mci("status " + Alias + " mode") == "")
        {
            // waveaudio 设备缺失/占用时，关闭别名后退回自动识别设备再试一次
            Mci("close " + Alias);
            Mci("open \"" + path + "\" alias " + Alias);
        }
        bool mciOk = Mci("status " + Alias + " mode") != "";
        if (!mciOk)
        {
            // MCI 设备不可用（如系统未安装 waveaudio/mpegvideo 映射器）：按格式选回退引擎
            Mci("close " + Alias);
            bool ok = isWav ? pcm.Open(path) : wmp.Open(path);
            if (ok)
            {
                engine = isWav ? 1 : 2;
                opened = true;
                SetVolume();
                playing = true; paused = false;
                playBtn.Text = "⏸";
                UpdateLength();
                UpdateLrc(0);
                SyncIsland();
                return;
            }
            now.Text = I18n.T("musicCannotPlay");
            artist.Text = Path.GetFileName(path);
            return;
        }
        engine = 0;
        opened = true;
        SetVolume();
        Mci("play " + Alias);
        playing = true; paused = false;
        playBtn.Text = "⏸";
        UpdateLength();
        UpdateLrc(0);
        SyncIsland();
    }

    void LoadMeta(string path)
    {
        string title = "", singer = "";
        try { ReadId3(path, out title, out singer); } catch { }
        if (string.IsNullOrEmpty(title))
        {
            string n = Path.GetFileNameWithoutExtension(path);
            int dash = n.IndexOf(" - ");
            if (dash > 0) { singer = n.Substring(0, dash).Trim(); title = n.Substring(dash + 3).Trim(); }
            else title = n;
        }
        now.Text = title;
        artist.Text = singer;
        lrc = LoadLrc(path);
        Music.HasLyrics = lrc != null && lrc.Count > 0;
        Music.LrcPrev = ""; Music.LrcNow = ""; Music.LrcNext = "";
        if (Music.HasLyrics)
        {
            Music.LrcNow = lrc[0].Text;
            Music.LrcNext = lrc.Count > 1 ? lrc[1].Text : "";
        }
        try { if (cover != null) { cover.Dispose(); } } catch { }
        cover = LoadCover(path);
        lrcPrev.Text = ""; lrcNext.Text = ""; lrcNow.Text = "";
        ApplyDisplayMode();
    }

    // 显示模式优先级：有歌词→歌词；无歌词但有封面→封面；都没有→屏保式波形
    void ApplyDisplayMode()
    {
        bool hasLrc = lrc != null && lrc.Count > 0;
        Music.HasLyrics = hasLrc;
        if (!hasLrc) { Music.LrcPrev = ""; Music.LrcNow = ""; Music.LrcNext = ""; }
        mode = hasLrc ? 0 : (cover != null ? 1 : 2);
        bool showLrcLabels = mode == 0;
        lrcPrev.Visible = showLrcLabels;
        lrcNow.Visible = showLrcLabels;
        lrcNext.Visible = showLrcLabels;
        if (mode == 2 && Visible && waveTimer != null && !waveTimer.Enabled) waveTimer.Start();
        else if (mode != 2 && waveTimer != null && waveTimer.Enabled) waveTimer.Stop();
        Invalidate(lyricsRect);
    }

    void DrawCover(Graphics g)
    {
        if (cover == null || lyricsRect.Width < 8) return;
        System.Drawing.Drawing2D.GraphicsState st = g.Save();
        try
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            // 歌词卡片区内居中放一张正方形封面，圆角裁切
            int side = Math.Min(lyricsRect.Height - Dpi.S(6), lyricsRect.Width - Dpi.S(6));
            if (side < Dpi.S(20)) side = Dpi.S(20);
            Rectangle dst = new Rectangle(lyricsRect.X + (lyricsRect.Width - side) / 2,
                lyricsRect.Y + (lyricsRect.Height - side) / 2, side, side);
            using (System.Drawing.Drawing2D.GraphicsPath clip = BubblePanel.RoundRect(dst, Dpi.S(8)))
            {
                g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
                g.DrawImage(cover, dst);
                g.ResetClip();
                using (Pen rim = new Pen(Color.FromArgb(120, 255, 255, 255), Math.Max(1, Dpi.S(1))))
                    g.DrawPath(rim, clip);
            }
        }
        catch { }
        finally { g.Restore(st); }
    }

    void DrawWave(Graphics g)
    {
        if (lyricsRect.Width < 8 || lyricsRect.Height < 8) return;
        System.Drawing.Drawing2D.GraphicsState st = g.Save();
        try
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (System.Drawing.Drawing2D.GraphicsPath clip = BubblePanel.RoundRect(lyricsRect, Dpi.S(10)))
                g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
            int w = lyricsRect.Width, h = lyricsRect.Height;
            float mid = lyricsRect.Y + h / 2f;
            bool anim = playing && !paused;
            double ph = anim ? wavePhase : 0.6;
            // 三层海浪：不同振幅/频率/相位，越靠后越淡，营造纵深
            int[][] cfg = new int[][] {
                new int[] { (int)(h * 0.30), 2, 1 },
                new int[] { (int)(h * 0.20), 3, 2 },
                new int[] { (int)(h * 0.12), 4, 3 } };
            for (int li = 0; li < cfg.Length; li++)
            {
                int amp = cfg[li][0], freq = cfg[li][1], off = cfg[li][2];
                int alpha = (int)(150 - li * 40);
                Color col = Blend(pal.Accent, pal.Text, li * 0.22f);
                using (Pen pen = new Pen(Color.FromArgb(alpha, col), Math.Max(1.5f, (float)Dpi.S(2) - li * 0.4f)))
                {
                    PointF[] pts = new PointF[w / 3 + 2];
                    for (int i = 0; i < pts.Length; i++)
                    {
                        float x = lyricsRect.X + i * 3f;
                        double t = (i * 3.0 / w) * Math.PI * freq + ph + off;
                        float y = mid + (float)(Math.Sin(t) * amp * 0.5) + (float)(Math.Sin(t * 0.5 + ph * 0.3) * amp * 0.18);
                        pts[i] = new PointF(x, y);
                    }
                    g.DrawCurve(pen, pts);
                }
            }
        }
        catch { }
        finally { g.Restore(st); }
    }

    static Color Blend(Color a, Color b, float k)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
    }

    // 封面：优先 ID3 APIC 内嵌图，退回同目录常见封面文件名
    static Image LoadCover(string path)
    {
        try
        {
            byte[] pic = ReadId3Picture(path);
            if (pic != null && pic.Length > 200)
            {
                using (MemoryStream ms = new MemoryStream(pic))
                using (Image tmp = Image.FromStream(ms))
                    return new Bitmap(tmp);
            }
        }
        catch { }
        try
        {
            string dir = Path.GetDirectoryName(path);
            string[] names = { "cover.jpg", "cover.png", "folder.jpg", "folder.png", "album.jpg", "album.png", "AlbumArtSmall.jpg", "Folder.jpg" };
            foreach (string n in names)
            {
                string f = Path.Combine(dir, n);
                if (File.Exists(f))
                {
                    using (Image tmp = Image.FromFile(f))
                        return new Bitmap(tmp);
                }
            }
        }
        catch { }
        return null;
    }

    static byte[] ReadId3Picture(string path)
    {
        try
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read))
            {
                byte[] h = new byte[10];
                if (fs.Read(h, 0, 10) < 10) return null;
                if (h[0] != 'I' || h[1] != 'D' || h[2] != '3') return null;
                int ver = h[3];
                int size = (h[6] & 0x7F) << 21 | (h[7] & 0x7F) << 14 | (h[8] & 0x7F) << 7 | (h[9] & 0x7F);
                byte[] buf = new byte[Math.Min(size, 3 * 1024 * 1024)];
                int got = fs.Read(buf, 0, buf.Length);
                int p = 0;
                while (p + 10 <= got)
                {
                    string id = Encoding.ASCII.GetString(buf, p, 4);
                    if (id[0] == 0) break;
                    int fsz;
                    if (ver >= 4)
                        fsz = (buf[p + 4] & 0x7F) << 21 | (buf[p + 5] & 0x7F) << 14 | (buf[p + 6] & 0x7F) << 7 | (buf[p + 7] & 0x7F);
                    else
                        fsz = (buf[p + 4] << 24) | (buf[p + 5] << 16) | (buf[p + 6] << 8) | buf[p + 7];
                    if (fsz <= 0 || p + 10 + fsz > got) break;
                    if (id == "APIC")
                    {
                        int q = p + 10;               // 帧内容起点
                        int end = p + 10 + fsz;
                        // encoding(1) + MIME(latin1, 以 0 结尾) + pictureType(1) + description(按编码，以终止符结尾) + picture
                        q++;                          // 跳过 encoding
                        while (q < end && buf[q] != 0) q++;   // MIME
                        q++;                          // 跳过 MIME 终止 0
                        q++;                          // picture type
                        int enc = buf[p + 10];
                        if (enc == 1 || enc == 2)     // UTF-16：以两个 0 结尾
                        {
                            while (q + 1 < end && !(buf[q] == 0 && buf[q + 1] == 0)) q += 2;
                            q += 2;
                        }
                        else                          // latin1 / utf8：以单 0 结尾
                        {
                            while (q < end && buf[q] != 0) q++;
                            q++;
                        }
                        if (q < end)
                        {
                            byte[] img = new byte[end - q];
                            Array.Copy(buf, q, img, 0, img.Length);
                            return img;
                        }
                        return null;
                    }
                    p += 10 + fsz;
                }
            }
        }
        catch { }
        return null;
    }

    static void ReadId3(string path, out string title, out string artist)
    {
        title = ""; artist = "";
        using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read))
        {
            byte[] h = new byte[10];
            if (fs.Read(h, 0, 10) < 10) return;
            if (h[0] != 'I' || h[1] != 'D' || h[2] != '3') return;
            int ver = h[3];
            int size = (h[6] & 0x7F) << 21 | (h[7] & 0x7F) << 14 | (h[8] & 0x7F) << 7 | (h[9] & 0x7F);
            byte[] buf = new byte[Math.Min(size, 1024 * 1024)];
            fs.Read(buf, 0, buf.Length);
            int p = 0;
            while (p + 10 <= buf.Length)
            {
                string id = Encoding.ASCII.GetString(buf, p, 4);
                if (id[0] == 0) break;
                int fsz;
                if (ver >= 4)
                    fsz = (buf[p + 4] & 0x7F) << 21 | (buf[p + 5] & 0x7F) << 14 | (buf[p + 6] & 0x7F) << 7 | (buf[p + 7] & 0x7F);
                else
                    fsz = (buf[p + 4] << 24) | (buf[p + 5] << 16) | (buf[p + 6] << 8) | buf[p + 7];
                if (fsz <= 0 || p + 10 + fsz > buf.Length) break;
                if (id == "TIT2" || id == "TPE1")
                {
                    int enc = buf[p + 10];
                    string s = DecodeText(buf, p + 11, fsz - 1, enc);
                    if (id == "TIT2") title = s; else artist = s;
                }
                p += 10 + fsz;
            }
        }
    }

    static string DecodeText(byte[] b, int off, int len, int enc)
    {
        try
        {
            if (enc == 0) return Encoding.GetEncoding(28591).GetString(b, off, len).Trim('\0', ' ');
            if (enc == 2) return Encoding.BigEndianUnicode.GetString(b, off, len).Trim('\0', ' ');
            if (enc == 3) return Encoding.UTF8.GetString(b, off, len).Trim('\0', ' ');
            return Encoding.Unicode.GetString(b, off, len).Trim('\0', ' ');
        }
        catch { return ""; }
    }

    static List<LrcLine> LoadLrc(string path)
    {
        List<LrcLine> list = new List<LrcLine>();
        try
        {
            string lrcPath = Path.ChangeExtension(path, ".lrc");
            if (!File.Exists(lrcPath))
            {
                string alt = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + ".LRC");
                if (File.Exists(alt)) lrcPath = alt;
            }
            if (!File.Exists(lrcPath)) return list;
            foreach (string raw in File.ReadAllLines(lrcPath, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length < 5 || line[0] != '[') continue;
                int close = line.IndexOf(']');
                if (close < 4) continue;
                string tag = line.Substring(1, close - 1);
                string text = line.Substring(close + 1).Trim();
                if (tag.IndexOf(':') < 0 || text.Length == 0) continue;
                string[] mm = tag.Split(':');
                int min, sec, frac = 0;
                if (!int.TryParse(mm[0], out min)) continue;
                string s2 = mm[1];
                int dot = s2.IndexOf('.');
                if (dot < 0) dot = s2.IndexOf(':');
                if (dot >= 0)
                {
                    int.TryParse(s2.Substring(0, dot), out sec);
                    string f = s2.Substring(dot + 1);
                    int.TryParse(f, out frac);
                    if (f.Length == 2) frac *= 10;
                }
                else int.TryParse(s2, out sec);
                LrcLine l = new LrcLine();
                l.Ms = (min * 60 + sec) * 1000 + frac;
                l.Text = text;
                list.Add(l);
            }
            list.Sort(delegate(LrcLine a, LrcLine b) { return a.Ms.CompareTo(b.Ms); });
        }
        catch { }
        return list;
    }

    void UpdateLrc(long pos)
    {
        Music.HasLyrics = lrc != null && lrc.Count > 0;
        if (mode != 0 || lrc == null || lrc.Count == 0)
        {
            Music.LrcPrev = ""; Music.LrcNow = ""; Music.LrcNext = "";
            return;
        }
        int idx = -1;
        for (int i = 0; i < lrc.Count; i++) { if (lrc[i].Ms <= pos) idx = i; else break; }
        lrcPrev.Text = idx > 0 ? lrc[idx - 1].Text : "";
        lrcNow.Text = idx >= 0 ? lrc[idx].Text : "";
        lrcNext.Text = idx >= 0 && idx + 1 < lrc.Count ? lrc[idx + 1].Text : "";
        // 同步给灵动岛：歌词开始前先展示首句，避免空白
        int cur = idx >= 0 ? idx : 0;
        Music.LrcPrev = cur > 0 ? lrc[cur - 1].Text : "";
        Music.LrcNow = lrc[cur].Text;
        Music.LrcNext = cur + 1 < lrc.Count ? lrc[cur + 1].Text : "";
    }

    void SyncIsland()
    {
        Music.Track = now != null ? now.Text : "";
        Music.Artist = artist != null ? artist.Text : "";
        Music.HasTrack = index >= 0 && index < playlist.Count;
        Music.Playing = opened && playing && !paused;
        Music.Index = index;
        Music.SyncPlaylist(playlist);
    }

    void TogglePlay()
    {
        if (playlist.Count == 0) { AddFiles(); return; }
        if (!opened) { PlayAt(index < 0 ? 0 : index); return; }
        if (playing && !paused)
        {
            if (UsePcm) pcm.Pause(); else if (UseWmp) wmp.Pause(); else Mci("pause " + Alias);
            paused = true; playBtn.Text = "▶";
        }
        else
        {
            if (UsePcm) pcm.Restart(); else if (UseWmp) wmp.Restart(); else Mci("resume " + Alias);
            paused = false; playing = true; playBtn.Text = "⏸";
        }
        SyncIsland();
    }

    void Stop()
    {
        StopInternal();
        now.Text = index >= 0 && index < playlist.Count ? Path.GetFileNameWithoutExtension(playlist[index]) : I18n.T("musicNoTrack");
        time.Text = "00:00 / 00:00";
        seek.Value = 0;
        if (lrc.Count > 0) UpdateLrc(0);
        SyncIsland();
    }

    void StopInternal()
    {
        if (UsePcm) pcm.Close();
        else if (UseWmp) wmp.Close();
        else if (opened) { Mci("stop " + Alias); Mci("close " + Alias); }
        engine = 0;
        opened = false; playing = false; paused = false;
        if (playBtn != null) playBtn.Text = "▶";
        SyncIsland();
    }

    void SetVolume()
    {
        if (!opened) return;
        if (UsePcm) pcm.SetVolume(vol.Value);
        else if (UseWmp) wmp.SetVolume(vol.Value);
        else Mci("setaudio " + Alias + " volume to " + (vol.Value * 10));
    }

    void UpdateLength()
    {
        if (UsePcm) lengthMs = pcm.LengthMs;
        else if (UseWmp) lengthMs = wmp.LengthMs;
        else long.TryParse(Mci("status " + Alias + " length"), out lengthMs);
        if (lengthMs <= 0) lengthMs = 0;
        seek.Maximum = (int)Math.Min(int.MaxValue, Math.Max(1, lengthMs));
    }

    void OnTick()
    {
        if (!opened) return;
        long pos = 0;
        if (UsePcm) pos = pcm.PositionMs;
        else if (UseWmp) pos = wmp.PositionMs;
        else long.TryParse(Mci("status " + Alias + " position"), out pos);
        // WMP 的 currentMedia 元数据异步就绪，开头若干 tick 可能拿不到时长，需重试
        if (UseWmp && lengthMs <= 0) UpdateLength();
        Music.PosSec = (int)(pos / 1000);
        Music.LenSec = (int)(lengthMs / 1000);
        SyncIsland();
        if (lengthMs > 0)
        {
            if (!dragging)
            {
                int v = (int)Math.Max(0, Math.Min(seek.Maximum, pos));
                if (seek.Value != v) seek.Value = v;
            }
            time.Text = Fmt(pos) + " / " + Fmt(lengthMs);
            UpdateLrc(pos);
            bool ended = (UseWmp && wmp.IsEnded) || pos >= lengthMs - 250;
            if (playing && !paused && ended) PlayAt(NextIndex(true));
        }
    }

    static string Fmt(long ms)
    {
        int s = (int)Math.Max(0, ms / 1000);
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }
}

// 轻量 PCM WAV 播放引擎：直接用 winmm 的 waveOut 系列 API，绕开 MCI。
// 部分精简/云桌面系统未安装 MCI 的 waveaudio 设备（sysinfo waveaudio quantity = 0），
// 此时 mciSendString("open ... type waveaudio") 一律返回 306「未安装指定的设备」，
// 即使声卡正常、文件合法也无法播放。waveOut 直接对接声卡驱动，不依赖 MCI 映射器。
// 仅支持未压缩 PCM（内置茉莉花即 22.05kHz 单声道 16bit PCM）。
class PcmPlayer
{
    [StructLayout(LayoutKind.Sequential)]
    struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [DllImport("winmm.dll")]
    static extern uint waveOutOpen(out IntPtr phwo, uint uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
    [DllImport("winmm.dll")]
    static extern uint waveOutClose(IntPtr hwo);
    // WAVEHDR 必须用非托管内存：waveOut 在驱动线程异步读写该结构，
    // 放在托管栈上会被 GC/栈布局改动破坏，导致 0xC0000005 访问冲突崩溃。
    [DllImport("winmm.dll")]
    static extern uint waveOutPrepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")]
    static extern uint waveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")]
    static extern uint waveOutWrite(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")]
    static extern uint waveOutPause(IntPtr hwo);
    [DllImport("winmm.dll")]
    static extern uint waveOutRestart(IntPtr hwo);
    [DllImport("winmm.dll")]
    static extern uint waveOutReset(IntPtr hwo);
    [DllImport("winmm.dll")]
    static extern uint waveOutGetPosition(IntPtr hwo, IntPtr pmmt, uint cbmmt);
    [DllImport("winmm.dll")]
    static extern uint waveOutSetVolume(IntPtr hwo, uint dwVolume);
    [DllImport("winmm.dll")]
    static extern uint waveOutGetNumDevs();

    const uint WAVE_MAPPER = 0xFFFFFFFF;
    const uint TIME_MS = 0x0001;

    IntPtr hwo = IntPtr.Zero;
    byte[] pcm;
    GCHandle pin;
    IntPtr hdr = IntPtr.Zero;      // WAVEHDR 非托管内存
    const int HDR_SIZE = 64;       // 32/64 位下均足够容纳 WAVEHDR
    bool prepared, paused;
    int dataOffset, dataLen;
    int bytesPerSec;               // 字节/秒，用于 TIME_BYTES → 毫秒换算
    int samplesPerSec;
    long seekMs;                   // seek 起点对应的时间偏移；实际位置 = seekMs + waveOut 位置

    public bool IsOpen { get { return hwo != IntPtr.Zero; } }
    public bool IsPaused { get { return paused; } }
    public long LengthMs { get { return bytesPerSec > 0 ? (long)dataLen * 1000 / bytesPerSec : 0; } }

    public bool Open(string path)
    {
        Close();
        try
        {
            byte[] all = File.ReadAllBytes(path);
            WAVEFORMATEX wfx;
            if (!ParseWav(all, out wfx, out dataOffset, out dataLen)) return false;
            if (wfx.wFormatTag != 1) return false;   // 只处理未压缩 PCM
            bytesPerSec = (int)wfx.nAvgBytesPerSec;
            samplesPerSec = (int)wfx.nSamplesPerSec;
            if (bytesPerSec < 1) bytesPerSec = 1;
            pcm = all;
            pin = GCHandle.Alloc(pcm, GCHandleType.Pinned);

            // WAVE_MAPPER 在部分精简系统返回 BADDEVICEID，回退到实际设备 0
            uint r = waveOutOpen(out hwo, WAVE_MAPPER, ref wfx, IntPtr.Zero, IntPtr.Zero, 0);
            if (r != 0)
            {
                hwo = IntPtr.Zero;
                uint n = waveOutGetNumDevs();
                for (uint d = 0; d < n && d < 8; d++)
                {
                    r = waveOutOpen(out hwo, d, ref wfx, IntPtr.Zero, IntPtr.Zero, 0);
                    if (r == 0) break;
                    hwo = IntPtr.Zero;
                }
            }
            if (hwo == IntPtr.Zero) { Close(); return false; }

            hdr = Marshal.AllocHGlobal(HDR_SIZE);
            for (int i = 0; i < HDR_SIZE; i++) Marshal.WriteByte(hdr, i, 0);
            WriteFrom(0);
            return true;
        }
        catch { Close(); return false; }
    }

    void WriteFrom(int byteOffset)
    {
        if (hwo == IntPtr.Zero || hdr == IntPtr.Zero || !pin.IsAllocated) return;
        if (prepared) { waveOutUnprepareHeader(hwo, hdr, HDR_SIZE); prepared = false; }
        for (int i = 0; i < HDR_SIZE; i++) Marshal.WriteByte(hdr, i, 0);
        long baseAddr = pin.AddrOfPinnedObject().ToInt64();
        Marshal.WriteIntPtr(hdr, 0, new IntPtr(baseAddr + dataOffset + byteOffset));  // lpData
        Marshal.WriteInt32(hdr, 8, dataLen - byteOffset);                             // dwBufferLength
        waveOutPrepareHeader(hwo, hdr, HDR_SIZE);
        prepared = true;
        waveOutWrite(hwo, hdr, HDR_SIZE);
        seekMs = (long)byteOffset * 1000 / bytesPerSec;
        paused = false;
    }

    public void Pause() { if (hwo != IntPtr.Zero && !paused) { waveOutPause(hwo); paused = true; } }
    public void Restart() { if (hwo != IntPtr.Zero && paused) { waveOutRestart(hwo); paused = false; } }

    public void Seek(long ms)
    {
        if (hwo == IntPtr.Zero) return;
        waveOutReset(hwo);
        long target = Math.Max(0, Math.Min(LengthMs, ms));
        int off = (int)(target * bytesPerSec / 1000);
        WriteFrom(off);
    }

    public long PositionMs
    {
        get
        {
            if (hwo == IntPtr.Zero) return 0;
            const int size = 32;
            IntPtr p = Marshal.AllocHGlobal(size);
            try
            {
                for (int i = 0; i < size; i++) Marshal.WriteByte(p, i, 0);
                Marshal.WriteInt32(p, 0, (int)TIME_MS);   // 请求毫秒；驱动可能改写为 TIME_BYTES
                if (waveOutGetPosition(hwo, p, size) != 0) return seekMs;
                uint type = (uint)Marshal.ReadInt32(p, 0);
                uint u = (uint)Marshal.ReadInt32(p, 4);   // union 首 DWORD
                long rel;
                if (type == TIME_MS) rel = u;                                   // 毫秒
                else if (type == 4) rel = (long)u * 1000 / bytesPerSec;        // TIME_BYTES
                else if (type == 2 && samplesPerSec > 0) rel = (long)u * 1000 / samplesPerSec; // TIME_SAMPLES
                else if (type == 1) rel = u;
                else rel = (long)u * 1000 / bytesPerSec;                       // 兜底按字节
                long result = seekMs + rel;
                if (result < 0) result = 0;
                if (result > LengthMs) result = LengthMs;
                return result;
            }
            catch { return seekMs; }
            finally { Marshal.FreeHGlobal(p); }
        }
    }

    public void SetVolume(int v0to100)
    {
        if (hwo == IntPtr.Zero) return;
        uint v = (uint)(Math.Max(0, Math.Min(100, v0to100)) * 0xFFFF / 100);
        waveOutSetVolume(hwo, (v << 16) | v);   // 左右声道同值
    }

    public void Close()
    {
        try
        {
            if (hwo != IntPtr.Zero)
            {
                waveOutReset(hwo);
                if (prepared) { waveOutUnprepareHeader(hwo, hdr, HDR_SIZE); prepared = false; }
                waveOutClose(hwo);
                hwo = IntPtr.Zero;
            }
        }
        catch { }
        try { if (hdr != IntPtr.Zero) { Marshal.FreeHGlobal(hdr); hdr = IntPtr.Zero; } } catch { }
        try { if (pin.IsAllocated) pin.Free(); } catch { }
        pcm = null;
        seekMs = 0;
        paused = false;
    }

    // 解析标准 RIFF/WAVE，定位 fmt 与 data 块
    static bool ParseWav(byte[] b, out WAVEFORMATEX wfx, out int dataOffset, out int dataLen)
    {
        wfx = new WAVEFORMATEX(); dataOffset = 0; dataLen = 0;
        if (b == null || b.Length < 44) return false;
        if (b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F') return false;
        if (b[8] != 'W' || b[9] != 'A' || b[10] != 'V' || b[11] != 'E') return false;
        int p = 12;
        bool gotFmt = false;
        while (p + 8 <= b.Length)
        {
            string id = Encoding.ASCII.GetString(b, p, 4);
            uint szu = (uint)(b[p + 4] | (b[p + 5] << 8) | (b[p + 6] << 16) | (b[p + 7] << 24));
            int body = p + 8;
            if (szu > (uint)(b.Length - body)) return false;
            int sz = (int)szu;
            if (id == "fmt " && sz >= 16)
            {
                wfx.wFormatTag = (ushort)(b[body] | (b[body + 1] << 8));
                wfx.nChannels = (ushort)(b[body + 2] | (b[body + 3] << 8));
                wfx.nSamplesPerSec = (uint)(b[body + 4] | (b[body + 5] << 8) | (b[body + 6] << 16) | (b[body + 7] << 24));
                wfx.nAvgBytesPerSec = (uint)(b[body + 8] | (b[body + 9] << 8) | (b[body + 10] << 16) | (b[body + 11] << 24));
                wfx.nBlockAlign = (ushort)(b[body + 12] | (b[body + 13] << 8));
                wfx.wBitsPerSample = (ushort)(b[body + 14] | (b[body + 15] << 8));
                wfx.cbSize = 0;
                gotFmt = true;
            }
            else if (id == "data")
            {
                dataOffset = body;
                dataLen = sz;
                return gotFmt && dataLen > 0;
            }
            p = body + sz + (sz & 1);   // RIFF 块按偶数字节对齐
        }
        return false;
    }
}

// 压缩音频回退引擎：用系统自带 Windows Media Player COM（WMPlayer.OCX）播放 mp3/wma/m4a/aac/flac。
// 部分系统 MCI 的 mpegvideo 设备缺失，open 一律返回 306；WMP 走自己的解码管线，
// 不依赖 MCI 映射器，且 Win7 及以上自带，无需第三方库/引用（全程后期绑定 IDispatch）。
class WmpPlayer
{
    object wmp, ctl, set;
    bool paused;

    public bool IsOpen { get { return wmp != null; } }

    static object Get(object o, string n)
    {
        return o.GetType().InvokeMember(n, System.Reflection.BindingFlags.GetProperty, null, o, null);
    }
    static object Set(object o, string n, object v)
    {
        return o.GetType().InvokeMember(n, System.Reflection.BindingFlags.SetProperty, null, o, new object[] { v });
    }
    static object Call(object o, string n, params object[] a)
    {
        return o.GetType().InvokeMember(n, System.Reflection.BindingFlags.InvokeMethod, null, o, a);
    }
    static double Num(object o)
    {
        try { return Convert.ToDouble(o); } catch { return 0; }
    }

    public bool Open(string path)
    {
        Close();
        try
        {
            Type t = Type.GetTypeFromProgID("WMPlayer.OCX");
            if (t == null) return false;
            wmp = Activator.CreateInstance(t);
            try { Set(wmp, "uiMode", "invisible"); } catch { }
            Set(wmp, "URL", path);
            ctl = Get(wmp, "controls");
            set = Get(wmp, "settings");
            if (ctl == null) { Close(); return false; }
            Call(ctl, "play");
            paused = false;
            return true;
        }
        catch { Close(); return false; }
    }

    public long LengthMs
    {
        get
        {
            try { object m = Get(wmp, "currentMedia"); return m == null ? 0 : (long)(Num(Get(m, "duration")) * 1000); }
            catch { return 0; }
        }
    }

    public long PositionMs
    {
        get
        {
            try { return ctl == null ? 0 : (long)(Num(Get(ctl, "currentPosition")) * 1000); }
            catch { return 0; }
        }
    }

    public void Pause() { try { if (!paused) { Call(ctl, "pause"); paused = true; } } catch { } }
    public void Restart() { try { if (paused) { Call(ctl, "play"); paused = false; } } catch { } }
    public bool IsPaused { get { return paused; } }

    // playState: 1=stopped 2=paused 3=playing；播放自然结束会变成 stopped
    public bool IsEnded
    {
        get
        {
            try { return wmp != null && !paused && (int)Convert.ToInt32(Get(wmp, "playState")) == 1; }
            catch { return false; }
        }
    }

    public void Seek(long ms)
    {
        try { Set(ctl, "currentPosition", ms / 1000.0); } catch { }
    }

    public void SetVolume(int v0to100)
    {
        try { if (set != null) Set(set, "volume", Math.Max(0, Math.Min(100, v0to100))); } catch { }
    }

    public void Close()
    {
        try { if (ctl != null) Call(ctl, "stop"); } catch { }
        try { if (wmp != null) { Call(wmp, "close"); System.Runtime.InteropServices.Marshal.ReleaseComObject(wmp); } } catch { }
        wmp = null; ctl = null; set = null;
        paused = false;
    }
}

