﻿// 格格坞 · 桌面便签（壁纸挂件右键：新增便签 / 查看便签）
// 便签正文按 RTF 存放，支持字体、字号、加粗/斜体/下划线、文字颜色与高亮标记
// 索引与正文保存在 data\gege.db 的 notes / note_bodies 表（旧 notes.ini / notes\*.rtf 首次启动自动迁移）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DesktopGrids
{
    class NoteItem
    {
        public string Id = "";
        public int X = -1, Y = -1, W = 0, H = 0;
        public bool Pinned;
        public string Paper = "yellow";
        public bool Open;                 // 是否在桌面上打开着
        public string Preview = "";       // 首行摘要，列表用
        public DateTime Modified = DateTime.Now;
    }

    // 便签纸配色与画笔工具的公共色板
    static class NotePaper
    {
        public static readonly string[] Keys = { "yellow", "pink", "blue", "green", "purple", "gray" };
        public static readonly string[] Names = { "鹅黄", "樱粉", "天蓝", "薄荷", "藕荷", "浅灰" };

        public static Color Of(string key)
        {
            switch (key)
            {
                case "pink": return Color.FromArgb(255, 223, 232);
                case "blue": return Color.FromArgb(214, 236, 255);
                case "green": return Color.FromArgb(220, 243, 214);
                case "purple": return Color.FromArgb(234, 224, 255);
                case "gray": return Color.FromArgb(238, 240, 245);
                default: return Color.FromArgb(255, 244, 186);
            }
        }

        public static string Name(string key)
        {
            switch (key)
            {
                case "pink": return I18n.T("notePaperPink");
                case "blue": return I18n.T("notePaperBlue");
                case "green": return I18n.T("notePaperGreen");
                case "purple": return I18n.T("notePaperPurple");
                case "gray": return I18n.T("notePaperGray");
                default: return I18n.T("notePaperYellow");
            }
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        // 标题条：纸色压暗一点点，和正文区分
        public static Color Head(Color paper) { return Mix(paper, Color.FromArgb(90, 70, 30), 0.10f); }

        public static Color Ink { get { return Color.FromArgb(58, 50, 34); } }
        public static Color InkSoft { get { return Color.FromArgb(128, 116, 92); } }
    }

    // 便签数据与窗口池
    static class Notes
    {
        static readonly Dictionary<string, StickyNoteForm> live = new Dictionary<string, StickyNoteForm>();
        static NotesHub hub;
        public static List<NoteItem> Items = new List<NoteItem>();

        public static string Dir { get { return Path.Combine(AppData.DataRoot, "notes"); } }
        static string IndexFile { get { return Path.Combine(AppData.DataRoot, "notes.ini"); } }

        public static string BodyPath(string id) { return Path.Combine(Dir, id + ".rtf"); }

        static NoteItem ParseBlock(string text)
        {
            NoteItem cur = null;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                int n;
                if (cur == null)
                {
                    if (k != "id" || v.Length == 0) continue;
                    cur = new NoteItem();
                    cur.Id = v;
                    continue;
                }
                switch (k)
                {
                    case "x": if (int.TryParse(v, out n)) cur.X = n; break;
                    case "y": if (int.TryParse(v, out n)) cur.Y = n; break;
                    case "w": if (int.TryParse(v, out n)) cur.W = n; break;
                    case "h": if (int.TryParse(v, out n)) cur.H = n; break;
                    case "pinned": cur.Pinned = v == "1"; break;
                    case "open": cur.Open = v == "1"; break;
                    case "paper": cur.Paper = v; break;
                    case "preview": cur.Preview = v; break;
                    case "modified":
                        try { cur.Modified = DateTime.Parse(v); } catch { }
                        break;
                }
            }
            return cur;
        }

        public static void Load()
        {
            Items = new List<NoteItem>();
            try
            {
                GgDb.Ensure();
                List<string> ids = GgDb.Keys("notes");
                if (ids.Count > 0)
                {
                    // 便签索引与正文都属于用户数据，统一从 gege.db 读取
                    foreach (string id in ids)
                    {
                        NoteItem n = ParseBlock(GgDb.Get("notes", id));
                        if (n != null) Items.Add(n);
                    }
                    Items.Sort(delegate(NoteItem a, NoteItem b) { return b.Modified.CompareTo(a.Modified); });
                    return;
                }

                // 首次升级：从旧 notes.ini + notes\<id>.rtf 迁移进库
                try { Directory.CreateDirectory(Dir); } catch { }
                if (!File.Exists(IndexFile)) return;
                string[] lines;
                try { lines = File.ReadAllLines(IndexFile, Encoding.UTF8); }
                catch { return; }
                NoteItem cur = null;
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";")) continue;
                    if (line.StartsWith("[")) { cur = null; continue; }
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "id")
                    {
                        if (v.Length == 0) { cur = null; continue; }
                        cur = new NoteItem();
                        cur.Id = v;
                        Items.Add(cur);
                        continue;
                    }
                    if (cur == null) continue;
                    int n;
                    switch (k)
                    {
                        case "x": if (int.TryParse(v, out n)) cur.X = n; break;
                        case "y": if (int.TryParse(v, out n)) cur.Y = n; break;
                        case "w": if (int.TryParse(v, out n)) cur.W = n; break;
                        case "h": if (int.TryParse(v, out n)) cur.H = n; break;
                        case "pinned": cur.Pinned = v == "1"; break;
                        case "open": cur.Open = v == "1"; break;
                        case "paper": cur.Paper = v; break;
                        case "preview": cur.Preview = v; break;
                        case "modified":
                            try { cur.Modified = DateTime.Parse(v); } catch { }
                            break;
                    }
                }
                Items.Sort(delegate(NoteItem a, NoteItem b) { return b.Modified.CompareTo(a.Modified); });

                Save();
                foreach (NoteItem n in Items)
                {
                    try
                    {
                        string p = BodyPath(n.Id);
                        if (File.Exists(p)) GgDb.Put("note_bodies", n.Id, File.ReadAllText(p, Encoding.UTF8));
                    }
                    catch { }
                }
                GgDb.ArchiveLegacy(IndexFile);
                try
                {
                    if (Directory.Exists(Dir))
                    {
                        string moved = Dir + ".migrated";
                        if (Directory.Exists(moved)) Directory.Delete(moved, true);
                        Directory.Move(Dir, moved);
                    }
                }
                catch { }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                List<KeyValuePair<string, string>> items = new List<KeyValuePair<string, string>>();
                foreach (NoteItem n in Items)
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append("[note]\n");
                    sb.Append("id=").Append(n.Id).Append("\n");
                    sb.Append("x=").Append(n.X).Append("\n");
                    sb.Append("y=").Append(n.Y).Append("\n");
                    sb.Append("w=").Append(n.W).Append("\n");
                    sb.Append("h=").Append(n.H).Append("\n");
                    sb.Append("pinned=").Append(n.Pinned ? "1" : "0").Append("\n");
                    sb.Append("open=").Append(n.Open ? "1" : "0").Append("\n");
                    sb.Append("paper=").Append(n.Paper).Append("\n");
                    sb.Append("preview=").Append(n.Preview == null ? "" : n.Preview.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ')).Append("\n");
                    sb.Append("modified=").Append(n.Modified.ToString("yyyy-MM-dd HH:mm:ss")).Append("\n");
                    items.Add(new KeyValuePair<string, string>(n.Id, sb.ToString()));
                }
                GgDb.SetMap("notes", items);
            }
            catch (Exception ex) { AppData.Log("保存便签索引失败：" + ex.Message); }
        }

        public static bool HasBody(string id)
        {
            return GgDb.Has("note_bodies", id);
        }

        public static string ReadBody(NoteItem n)
        {
            try
            {
                string v = GgDb.Get("note_bodies", n.Id);
                if (v != null) return v;
                string p = BodyPath(n.Id);
                if (!File.Exists(p)) return "";
                return File.ReadAllText(p, Encoding.UTF8);
            }
            catch { return ""; }
        }

        public static void WriteBody(NoteItem n, string rtf)
        {
            try
            {
                GgDb.Put("note_bodies", n.Id, rtf == null ? "" : rtf);
            }
            catch (Exception ex) { AppData.Log("保存便签正文失败：" + ex.Message); }
        }

        public static NoteItem CreateAt(int x, int y)
        {
            NoteItem n = new NoteItem();
            n.Id = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            n.Paper = "yellow";
            n.Open = true;
            n.Modified = DateTime.Now;
            n.W = Dpi.S(360);
            n.H = Dpi.S(300);

            // 同位置已有便签就向右下错开，避免叠成一摞
            for (int i = 0; i < 10; i++)
            {
                bool clash = false;
                foreach (NoteItem o in Items)
                    if (Math.Abs(o.X - x) < Dpi.S(26) && Math.Abs(o.Y - y) < Dpi.S(26)) { clash = true; break; }
                if (!clash) break;
                x += Dpi.S(28); y += Dpi.S(28);
            }

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            x = Math.Max(wa.Left, Math.Min(wa.Right - n.W - Dpi.S(8), x));
            y = Math.Max(wa.Top, Math.Min(wa.Bottom - n.H - Dpi.S(8), y));
            n.X = x; n.Y = y;

            Items.Insert(0, n);
            Save();
            OpenNote(n);
            return n;
        }

        public static void OpenNote(NoteItem n)
        {
            if (n == null) return;
            StickyNoteForm f;
            if (live.TryGetValue(n.Id, out f) && f != null && !f.IsDisposed)
            {
                if (!f.Visible) f.Show();
                f.Activate();
                f.BringToFront();
                return;
            }
            f = new StickyNoteForm(n);
            live[n.Id] = f;
            n.Open = true;
            f.Show();
            f.Activate();
            RefreshHub();
        }

        public static void Forget(string id)
        {
            live.Remove(id);
        }

        public static void HideAll()
        {
            foreach (StickyNoteForm f in new List<StickyNoteForm>(live.Values))
            {
                try { if (f != null && !f.IsDisposed) f.Close(); } catch { }
            }
        }

        public static void Remove(NoteItem n)
        {
            if (n == null) return;
            StickyNoteForm f;
            if (live.TryGetValue(n.Id, out f) && f != null && !f.IsDisposed) f.Close();
            Items.Remove(n);
            try { GgDb.Delete("note_bodies", n.Id); } catch { }
            try { if (File.Exists(BodyPath(n.Id))) File.Delete(BodyPath(n.Id)); } catch { }
            Save();
            RefreshHub();
        }

        // 启动时把上次开着、且正文还在的便签恢复出来
        public static void Restore()
        {
            foreach (NoteItem n in new List<NoteItem>(Items))
            {
                if (!n.Open) continue;
                if (!HasBody(n.Id)) continue;
                try { OpenNote(n); } catch (Exception ex) { AppData.Log("恢复便签失败：" + ex.Message); }
            }
        }

        public static void SaveAll()
        {
            foreach (StickyNoteForm f in new List<StickyNoteForm>(live.Values))
            {
                try { if (f != null && !f.IsDisposed) f.Commit(); } catch { }
            }
            Save();
        }

        public static void ShowHub()
        {
            if (hub == null || hub.IsDisposed)
            {
                hub = new NotesHub();
                hub.Show();
            }
            else
            {
                if (!hub.Visible) hub.Show();
                hub.Activate();
                hub.BringToFront();
            }
            RefreshHub();
        }

        public static void RefreshHub()
        {
            if (hub != null && !hub.IsDisposed && hub.Visible) hub.ReloadList();
        }
    }

    // ---------------------------------------------------------------- 便签窗口
    class StickyNoteForm : Form
    {
        NoteItem note;
        RichTextBox edit;
        Panel head;
        Label title;
        Button bPaper, bPin, bClose;
        ComboBox fontBox, sizeBox;
        Button bBold, bItalic, bUnder, bColor, bHi, bClear;
        Timer saveTimer;
        bool suppress;
        bool moving, resizing;
        Point dragFrom, startPt;
        Rectangle startBounds;
        Color paper, headBg;

        const int ShadowClassStyle = 0x00020000;   // CS_DROPSHADOW

        int HeadH { get { return Dpi.S(32); } }
        int ToolH { get { return Dpi.S(24); } }
        int Grip { get { return Dpi.S(18); } }
        int Pad { get { return Dpi.S(8); } }

        public StickyNoteForm(NoteItem n)
        {
            note = n;
            paper = NotePaper.Of(n.Paper);
            headBg = NotePaper.Head(paper);

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            Text = I18n.T("noteTitle");
            Icon = Ui.AppIcon();
            DoubleBuffered = true;
            BackColor = paper;
            Font = new Font("Microsoft YaHei", 9f);

            int w = n.W > Dpi.S(200) ? n.W : Dpi.S(360);
            int h = n.H > Dpi.S(160) ? n.H : Dpi.S(300);
            ClientSize = new Size(w, h);

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = n.X >= 0 ? n.X : wa.Right - w - Dpi.S(40);
            int y = n.Y >= 0 ? n.Y : wa.Top + Dpi.S(80);
            x = Math.Max(wa.Left, Math.Min(wa.Right - w - Dpi.S(4), x));
            y = Math.Max(wa.Top, Math.Min(wa.Bottom - h - Dpi.S(4), y));
            Location = new Point(x, y);

            TopMost = n.Pinned;

            BuildHead();
            BuildTool();
            BuildEditor();

            saveTimer = new Timer();
            saveTimer.Interval = 1200;
            saveTimer.Tick += delegate
            {
                FaultGuard.Run("note.autosave", delegate { saveTimer.Stop(); Commit(); });
            };

            LayoutAll();
            ApplyPaper();
            SyncToolbar();
            title.Text = TitleText();
            note.Preview = TitleText();
            note.Open = true;
            Notes.Save();

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.S) { Commit(); e.SuppressKeyPress = true; }
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= ShadowClassStyle;
                return cp;
            }
        }

        // ---------------------------------------------------------- 构建
        void BuildHead()
        {
            head = new Panel();
            head.BackColor = headBg;
            head.MouseDown += HeadDown;
            head.MouseMove += HeadMove;
            head.MouseUp += HeadUp;
            Controls.Add(head);

            title = new Label();
            title.BackColor = headBg;
            title.ForeColor = NotePaper.Ink;
            title.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.AutoEllipsis = true;
            title.MouseDown += HeadDown;
            title.MouseMove += HeadMove;
            title.MouseUp += HeadUp;
            head.Controls.Add(title);

            bPaper = HeadBtn(I18n.T("notePaper"), Dpi.S(40), new Font("Microsoft YaHei", 8.5f));
            bPaper.Click += delegate { ShowPaperMenu(bPaper); };
            head.Controls.Add(bPaper);

            bPin = HeadBtn(I18n.T("notePin"), Dpi.S(AppData.Lang == "en" ? 48 : 40), new Font("Microsoft YaHei", 8.5f));
            bPin.Click += delegate
            {
                TopMost = !TopMost;
                note.Pinned = TopMost;
                ApplyPaper();
                Commit();
            };
            head.Controls.Add(bPin);

            bClose = HeadBtn("×", Dpi.S(26), new Font("Microsoft YaHei", 11f));
            bClose.Click += delegate
            {
                Commit();
                note.Open = false;
                Notes.Save();
                Close();
            };
            head.Controls.Add(bClose);
        }

        Button HeadBtn(string text, int w, Font f)
        {
            Button b = new Button();
            b.Text = text;
            b.Font = f;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = headBg;
            b.ForeColor = NotePaper.Ink;
            b.Cursor = Cursors.Hand;
            b.TabStop = false;
            b.UseVisualStyleBackColor = false;
            return b;
        }

        Button ToolBtn(string text, int w, Font f)
        {
            Button b = new Button();
            b.Text = text;
            b.Font = f;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = headBg;
            b.ForeColor = NotePaper.Ink;
            b.Cursor = Cursors.Hand;
            b.TabStop = false;
            b.UseVisualStyleBackColor = false;
            return b;
        }

        void BuildTool()
        {
            Font small = new Font("Microsoft YaHei", 8.5f);
            Font boldF = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            Font italF = new Font("Microsoft YaHei", 9f, FontStyle.Italic);
            Font underF = new Font("Microsoft YaHei", 9f, FontStyle.Underline);

            fontBox = new ComboBox();
            fontBox.DropDownStyle = ComboBoxStyle.DropDownList;
            fontBox.FlatStyle = FlatStyle.Flat;
            fontBox.Font = new Font("Microsoft YaHei", 8.5f);
            fontBox.BackColor = paper;
            fontBox.ForeColor = NotePaper.Ink;
            fontBox.MaxDropDownItems = 16;
            List<string> fams = new List<string>();
            try
            {
                using (System.Drawing.Text.InstalledFontCollection fc = new System.Drawing.Text.InstalledFontCollection())
                    foreach (FontFamily ff in fc.Families)
                        if (!ff.Name.StartsWith("@")) fams.Add(ff.Name);
            }
            catch { }
            if (fams.Count == 0) fams.AddRange(new string[] { "微软雅黑", "宋体", "楷体", "黑体" });
            fams.Sort(StringComparer.CurrentCulture);
            fontBox.Items.AddRange(fams.ToArray());
            int def = fontBox.Items.IndexOf("微软雅黑");
            fontBox.SelectedIndex = def >= 0 ? def : 0;
            fontBox.SelectedIndexChanged += delegate { ApplyFamily(); };
            Controls.Add(fontBox);

            sizeBox = new ComboBox();
            sizeBox.DropDownStyle = ComboBoxStyle.DropDown;
            sizeBox.FlatStyle = FlatStyle.Flat;
            sizeBox.Font = new Font("Microsoft YaHei", 8.5f);
            sizeBox.BackColor = paper;
            sizeBox.ForeColor = NotePaper.Ink;
            sizeBox.MaxDropDownItems = 10;
            foreach (int s in new int[] { 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 32 })
                sizeBox.Items.Add(s.ToString());
            sizeBox.Text = "11";
            sizeBox.SelectedIndexChanged += delegate { ApplySize(); };
            sizeBox.KeyDown += delegate(object s2, KeyEventArgs k2)
            {
                if (k2.KeyCode == Keys.Enter) { ApplySize(); k2.SuppressKeyPress = true; }
            };
            sizeBox.Leave += delegate { ApplySize(); };
            Controls.Add(sizeBox);

            bBold = ToolBtn("B", Dpi.S(24), boldF);
            bBold.Click += delegate { ToggleStyle(FontStyle.Bold); };
            Controls.Add(bBold);

            bItalic = ToolBtn("I", Dpi.S(24), italF);
            bItalic.Click += delegate { ToggleStyle(FontStyle.Italic); };
            Controls.Add(bItalic);

            bUnder = ToolBtn("U", Dpi.S(24), underF);
            bUnder.Click += delegate { ToggleStyle(FontStyle.Underline); };
            Controls.Add(bUnder);

            bColor = ToolBtn(I18n.T("noteInk"), Dpi.S(38), new Font("Microsoft YaHei", 8f));
            bColor.Click += delegate { ShowInkMenu(); };
            Controls.Add(bColor);

            bHi = ToolBtn(I18n.T("noteHighlight"), Dpi.S(40), new Font("Microsoft YaHei", 8f));
            bHi.Click += delegate { ShowHighlightMenu(); };
            Controls.Add(bHi);

            bClear = ToolBtn(I18n.T("noteClear"), Dpi.S(26), small);
            bClear.Click += delegate
            {
                if (edit.SelectionLength == 0) return;
                Font f = new Font("微软雅黑", 11f);
                edit.SelectionFont = f;
                edit.SelectionColor = NotePaper.Ink;
                edit.SelectionBackColor = paper;
                edit.Focus();
                SyncToolbar();
                ScheduleSave();
            };
            Controls.Add(bClear);
        }

        void BuildEditor()
        {
            edit = new RichTextBox();
            edit.BorderStyle = BorderStyle.None;
            edit.BackColor = paper;
            edit.ForeColor = NotePaper.Ink;
            edit.Font = new Font("微软雅黑", 11f);
            edit.ScrollBars = RichTextBoxScrollBars.None;
            edit.DetectUrls = false;
            edit.AcceptsTab = true;
            edit.HideSelection = false;
            edit.AllowDrop = false;

            string body = Notes.ReadBody(note);
            if (!string.IsNullOrEmpty(body))
            {
                try { edit.Rtf = body; }
                catch { try { edit.Text = body; } catch { } }
            }

            edit.TextChanged += delegate
            {
                if (suppress) return;
                title.Text = TitleText();
                ScheduleSave();
            };
            edit.SelectionChanged += delegate { if (!suppress) SyncToolbar(); };
            edit.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.S) { Commit(); e.SuppressKeyPress = true; }
            };
            Controls.Add(edit);
            ThinTextScroll.Attach(edit);
        }

        // ---------------------------------------------------------- 布局
        void LayoutAll()
        {
            if (head == null || edit == null) return;
            SuspendLayout();
            int w = ClientSize.Width, h = ClientSize.Height;

            head.SetBounds(0, 0, w, HeadH);
            int bw = bPaper.Width, bw2 = bPin.Width, bw3 = bClose.Width;
            int bh = Dpi.S(22);
            bClose.SetBounds(w - bw3 - Dpi.S(6), (HeadH - bh) / 2, bw3, bh);
            bPin.SetBounds(bClose.Left - bw2 - Dpi.S(2), (HeadH - bh) / 2, bw2, bh);
            bPaper.SetBounds(bPin.Left - bw - Dpi.S(2), (HeadH - bh) / 2, bw, bh);
            title.SetBounds(Dpi.S(10), 0, Math.Max(Dpi.S(60), bPaper.Left - Dpi.S(16)), HeadH);

            int ty = HeadH + Dpi.S(4);
            int th = ToolH;
            int x = Dpi.S(8);
            fontBox.SetBounds(x, ty, Dpi.S(86), th); x += Dpi.S(90);
            sizeBox.SetBounds(x, ty, Dpi.S(44), th); x += Dpi.S(48);
            bBold.SetBounds(x, ty, Dpi.S(24), th); x += Dpi.S(26);
            bItalic.SetBounds(x, ty, Dpi.S(24), th); x += Dpi.S(26);
            bUnder.SetBounds(x, ty, Dpi.S(24), th); x += Dpi.S(28);
            bColor.SetBounds(x, ty, Dpi.S(38), th); x += Dpi.S(42);
            bHi.SetBounds(x, ty, Dpi.S(40), th); x += Dpi.S(44);
            bClear.SetBounds(x, ty, Dpi.S(26), th);

            int top = ty + th + Dpi.S(4);
            edit.SetBounds(Pad, top, Math.Max(Dpi.S(40), w - Pad * 2), Math.Max(Dpi.S(40), h - top - Pad));
            ResumeLayout();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutAll();
        }

        // ---------------------------------------------------------- 配色
        void ApplyPaper()
        {
            paper = NotePaper.Of(note.Paper);
            headBg = NotePaper.Head(paper);
            BackColor = paper;
            head.BackColor = headBg;
            title.BackColor = headBg;
            Button[] heads = { bPaper, bPin, bClose };
            foreach (Button c in heads)
            {
                c.BackColor = headBg;
                c.FlatAppearance.MouseOverBackColor = NotePaper.Mix(headBg, Color.White, 0.45f);
                c.FlatAppearance.MouseDownBackColor = NotePaper.Mix(headBg, Color.Black, 0.06f);
            }
            Button[] tools = { bBold, bItalic, bUnder, bColor, bHi, bClear };
            foreach (Button c in tools)
            {
                c.BackColor = headBg;
                c.FlatAppearance.MouseOverBackColor = NotePaper.Mix(headBg, Color.White, 0.45f);
                c.FlatAppearance.MouseDownBackColor = NotePaper.Mix(headBg, Color.Black, 0.06f);
            }
            if (fontBox != null) { fontBox.BackColor = paper; }
            if (sizeBox != null) { sizeBox.BackColor = paper; }
            if (edit != null) edit.BackColor = paper;   // 只换纸底，不动已排好的文字格式
            if (bPin != null)
            {
                bPin.ForeColor = TopMost ? Color.FromArgb(176, 74, 24) : NotePaper.Ink;
                bPin.Text = TopMost ? I18n.T("notePinned") : I18n.T("notePin");
            }
            Invalidate();
        }

        void ShowPaperMenu(Control anchor)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            Ui.StyleMenu(m);
            for (int i = 0; i < NotePaper.Keys.Length; i++)
            {
                string key = NotePaper.Keys[i];
                ToolStripMenuItem mi = new ToolStripMenuItem(NotePaper.Name(key), Swatch(NotePaper.Of(key)));
                mi.Checked = key == note.Paper;
                mi.Click += delegate
                {
                    note.Paper = key;
                    ApplyPaper();
                    Commit();
                };
                m.Items.Add(mi);
            }
            m.Show(anchor, new Point(0, anchor.Height));
        }

        static Bitmap Swatch(Color c)
        {
            Bitmap b = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                using (SolidBrush br = new SolidBrush(c)) g.FillRectangle(br, 1, 1, 14, 14);
                using (Pen p = new Pen(Color.FromArgb(150, 130, 100))) g.DrawRectangle(p, 1, 1, 13, 13);
            }
            return b;
        }

        // ---------------------------------------------------------- 格式
        void ApplyFamily()
        {
            if (suppress || fontBox.SelectedItem == null) return;
            string fam = fontBox.SelectedItem.ToString();
            if (edit == null) return;
            Font cur = edit.SelectionFont;
            float size = cur != null ? cur.Size : 11f;
            FontStyle st = cur != null ? cur.Style : FontStyle.Regular;
            try
            {
                edit.SelectionFont = new Font(fam, size, st);
            }
            catch { }
            edit.Focus();
            ScheduleSave();
        }

        void ApplySize()
        {
            if (suppress) return;
            string raw = sizeBox.SelectedItem != null ? sizeBox.SelectedItem.ToString() : sizeBox.Text;
            float size;
            if (!float.TryParse((raw == null ? "" : raw.Trim()), out size)) return;
            size = Math.Max(6f, Math.Min(72f, size));
            Font cur = edit.SelectionFont;
            string fam = cur != null ? cur.FontFamily.Name : "微软雅黑";
            FontStyle st = cur != null ? cur.Style : FontStyle.Regular;
            try { edit.SelectionFont = new Font(fam, size, st); }
            catch { }
            edit.Focus();
            ScheduleSave();
        }

        void ToggleStyle(FontStyle add)
        {
            Font cur = edit.SelectionFont;
            Font baseFont = cur ?? edit.Font;
            FontStyle st = baseFont.Style;
            if ((st & add) == add) st &= ~add; else st |= add;
            try { edit.SelectionFont = new Font(baseFont.FontFamily, baseFont.Size, st); }
            catch { }
            edit.Focus();
            SyncToolbar();
            ScheduleSave();
        }

        void ShowInkMenu()
        {
            Color[] cols =
            {
                NotePaper.Ink, Color.FromArgb(20, 20, 20), Color.FromArgb(198, 48, 48),
                Color.FromArgb(198, 112, 20), Color.FromArgb(26, 112, 60), Color.FromArgb(28, 92, 182),
                Color.FromArgb(122, 62, 172), Color.White
            };
            string[] names = { I18n.T("noteInkDefault"), I18n.T("noteInkBlack"), I18n.T("noteInkRed"), I18n.T("noteInkOrange"), I18n.T("noteInkGreen"), I18n.T("noteInkIndigo"), I18n.T("noteInkViolet"), I18n.T("noteInkWhite") };
            ContextMenuStrip m = new ContextMenuStrip();
            Ui.StyleMenu(m);
            for (int i = 0; i < cols.Length; i++)
            {
                Color c = cols[i];
                ToolStripMenuItem mi = new ToolStripMenuItem(names[i], Swatch(c));
                mi.Click += delegate
                {
                    if (edit.SelectionLength == 0) edit.SelectionColor = c;
                    else edit.SelectionColor = c;
                    bColor.ForeColor = c == Color.White ? NotePaper.Ink : c;
                    edit.Focus();
                    ScheduleSave();
                };
                m.Items.Add(mi);
            }
            m.Show(bColor, new Point(0, bColor.Height));
        }

        void ShowHighlightMenu()
        {
            Color[] cols =
            {
                Color.FromArgb(255, 226, 110), Color.FromArgb(172, 240, 165), Color.FromArgb(255, 172, 192),
                Color.FromArgb(160, 216, 255), Color.FromArgb(255, 198, 142), Color.FromArgb(214, 196, 255),
                paper
            };
            string[] names = { I18n.T("noteHlYellow"), I18n.T("noteHlGreen"), I18n.T("noteHlPink"), I18n.T("noteHlBlue"), I18n.T("noteHlOrange"), I18n.T("noteHlPurple"), I18n.T("noteHlNone") };
            ContextMenuStrip m = new ContextMenuStrip();
            Ui.StyleMenu(m);
            for (int i = 0; i < cols.Length; i++)
            {
                Color c = cols[i];
                ToolStripMenuItem mi = new ToolStripMenuItem(names[i], Swatch(c));
                mi.Click += delegate
                {
                    edit.SelectionBackColor = c;
                    bHi.BackColor = c == paper ? headBg : c;
                    bHi.ForeColor = NotePaper.Ink;
                    edit.Focus();
                    ScheduleSave();
                };
                m.Items.Add(mi);
            }
            m.Show(bHi, new Point(0, bHi.Height));
        }

        void SyncToolbar()
        {
            if (edit == null || suppress) return;
            suppress = true;
            Font f = edit.SelectionFont ?? edit.Font;
            if (f != null)
            {
                string fam = f.FontFamily.Name;
                int fi = fontBox.Items.IndexOf(fam);
                if (fi < 0 && fam.Length > 0) { fontBox.Items.Add(fam); fi = fontBox.Items.IndexOf(fam); }
                fontBox.SelectedIndex = fi >= 0 ? fi : 0;
                string sz = ((int)Math.Round(f.Size)).ToString();
                int si = sizeBox.Items.IndexOf(sz);
                if (si >= 0) sizeBox.SelectedIndex = si; else sizeBox.Text = sz;
                bBold.ForeColor = (f.Style & FontStyle.Bold) != 0 ? Color.FromArgb(176, 74, 24) : NotePaper.Ink;
                bItalic.ForeColor = (f.Style & FontStyle.Italic) != 0 ? Color.FromArgb(176, 74, 24) : NotePaper.Ink;
                bUnder.ForeColor = (f.Style & FontStyle.Underline) != 0 ? Color.FromArgb(176, 74, 24) : NotePaper.Ink;
                EditBack(edit.SelectionBackColor);
            }
            suppress = false;
        }

        void EditBack(Color c)
        {
            bHi.BackColor = (c.IsEmpty || c == paper || c.A < 40) ? headBg : c;
            bHi.ForeColor = NotePaper.Ink;
        }

        // ---------------------------------------------------------- 保存
        string TitleText()
        {
            string t = edit.Text == null ? "" : edit.Text.Trim();
            if (t.Length == 0) return I18n.T("noteBlank");
            int cut = t.IndexOfAny(new char[] { '\r', '\n' });
            if (cut > 0) t = t.Substring(0, cut);
            t = t.Trim();
            if (t.Length == 0) return I18n.T("noteBlank");
            if (t.Length > 18) t = t.Substring(0, 18) + "…";
            return t;
        }

        void ScheduleSave()
        {
            if (saveTimer == null) return;
            saveTimer.Stop();
            saveTimer.Start();
        }

        public void Commit()
        {
            try
            {
                if (note == null || edit == null) return;
                note.X = Left;
                note.Y = Top;
                note.W = Width;
                note.H = Height;
                note.Pinned = TopMost;
                note.Preview = TitleText();
                note.Modified = DateTime.Now;
                Notes.WriteBody(note, edit.Rtf);
                Notes.Save();
                Notes.RefreshHub();
            }
            catch (Exception ex) { AppData.Log("便签保存失败：" + ex.Message); }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            edit.Focus();          // 直接进正文输入，避免下拉框抢焦点
            edit.SelectionStart = edit.TextLength;
            edit.ScrollToCaret();
            SyncToolbar();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try { Commit(); } catch { }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { if (saveTimer != null) { saveTimer.Stop(); saveTimer.Dispose(); } } catch { }
            Notes.Forget(note.Id);
            base.OnFormClosed(e);
        }

        // ---------------------------------------------------------- 拖动 / 缩放
        void HeadDown(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragFrom = new Point(Cursor.Position.X - Left, Cursor.Position.Y - Top);
            moving = true;
            head.Capture = true;
        }

        void HeadMove(object s, MouseEventArgs e)
        {
            if (!moving) return;
            Location = new Point(Cursor.Position.X - dragFrom.X, Cursor.Position.Y - dragFrom.Y);
        }

        void HeadUp(object s, MouseEventArgs e)
        {
            if (!moving) return;
            moving = false;
            head.Capture = false;
            Commit();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (e.X >= ClientSize.Width - Grip && e.Y >= ClientSize.Height - Grip)
            {
                resizing = true;
                startPt = Cursor.Position;
                startBounds = Bounds;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (resizing)
            {
                int dx = Cursor.Position.X - startPt.X;
                int dy = Cursor.Position.Y - startPt.Y;
                int w = Math.Max(Dpi.S(350), startBounds.Width + dx);
                int h = Math.Max(Dpi.S(200), startBounds.Height + dy);
                Bounds = new Rectangle(startBounds.X, startBounds.Y, w, h);
                return;
            }
            bool onGrip = e.X >= ClientSize.Width - Grip && e.Y >= ClientSize.Height - Grip;
            Cursor = onGrip ? Cursors.SizeNWSE : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (resizing)
            {
                resizing = false;
                Capture = false;
                Commit();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            int w = ClientSize.Width, h = ClientSize.Height;
            using (Pen p = new Pen(NotePaper.Mix(paper, Color.FromArgb(120, 100, 60), 0.22f), 1f))
                g.DrawRectangle(p, 0, 0, w - 1, h - 1);
            // 右下角缩放抓手
            using (Pen p = new Pen(NotePaper.Mix(paper, Color.FromArgb(110, 92, 60), 0.42f), Dpi.S(1) < 1 ? 1f : Dpi.S(1)))
            {
                for (int i = 0; i < 3; i++)
                {
                    int off = Dpi.S(4) + i * Dpi.S(4);
                    g.DrawLine(p, w - off, h - Dpi.S(3), w - Dpi.S(3), h - off);
                }
            }
            // 标题条底部分隔
            using (Pen p = new Pen(NotePaper.Mix(headBg, Color.Black, 0.10f), 1f))
                g.DrawLine(p, 0, HeadH - 1, w, HeadH - 1);
        }
    }

    // ---------------------------------------------------------------- 便签中心
    class NotesHub : Form
    {
        NoteList list;
        Button add, openBtn, del;
        Label stat;

        public NotesHub()
        {
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            ShowInTaskbar = false;
            Text = I18n.T("noteTitle");
            Icon = Ui.AppIcon();
            BackColor = Theme.WindowBg;
            Ui.ApplyDialogStyle(this);
            ForeColor = Theme.Text;
            Font = new Font("Microsoft YaHei", 9f);
            DoubleBuffered = true;
            ClientSize = new Size(Dpi.S(560), Dpi.S(452));

            Panel bar = new Panel();
            bar.BackColor = Theme.BarBg;
            bar.SetBounds(0, 0, ClientSize.Width, Dpi.S(46));
            Controls.Add(bar);

            add = Ui.ModernButton(I18n.T("noteAdd"), true);
            add.Font = new Font("Microsoft YaHei", 9f);
            add.SetBounds(Dpi.S(14), Dpi.S(7), Dpi.S(108), Dpi.S(32));
            add.Click += delegate
            {
                Notes.CreateAt((Right + Left) / 2 - Dpi.S(170), Top + Dpi.S(90));
                ReloadList();
            };
            bar.Controls.Add(add);

            openBtn = Ui.ModernButton(I18n.T("noteOpen"), false);
            openBtn.Font = new Font("Microsoft YaHei", 9f);
            openBtn.SetBounds(Dpi.S(130), Dpi.S(7), Dpi.S(72), Dpi.S(32));
            openBtn.Click += delegate { OpenSelected(); };
            bar.Controls.Add(openBtn);

            del = Ui.ModernButton(I18n.T("noteDelete"), false);
            del.Font = new Font("Microsoft YaHei", 9f);
            del.SetBounds(Dpi.S(208), Dpi.S(7), Dpi.S(72), Dpi.S(32));
            del.Click += delegate { DeleteSelected(); };
            bar.Controls.Add(del);

            stat = new Label();
            stat.ForeColor = Theme.Hint;
            stat.TextAlign = ContentAlignment.MiddleRight;
            stat.SetBounds(ClientSize.Width - Dpi.S(220), Dpi.S(7), Dpi.S(206), Dpi.S(32));
            bar.Controls.Add(stat);

            list = new NoteList();
            list.SetBounds(Dpi.S(14), Dpi.S(58), ClientSize.Width - Dpi.S(28), ClientSize.Height - Dpi.S(96));
            list.ActivateRow += delegate { OpenSelected(); };
            list.SelectionChanged += delegate { UpdateButtons(); };
            Controls.Add(list);

            Label hint = new Label();
            hint.ForeColor = Theme.Hint;
            hint.Font = new Font("Microsoft YaHei", 8.5f);
            hint.Text = I18n.T("noteHint");
            hint.SetBounds(Dpi.S(16), ClientSize.Height - Dpi.S(34), ClientSize.Width - Dpi.S(32), Dpi.S(20));
            Controls.Add(hint);

            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Delete) { DeleteSelected(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Enter) { OpenSelected(); e.SuppressKeyPress = true; }
            };

            ReloadList();
        }

        public void ReloadList()
        {
            string keep = list.SelectedItem != null ? list.SelectedItem.Id : null;
            List<NoteItem> rows = new List<NoteItem>(Notes.Items);
            rows.Sort(delegate(NoteItem a, NoteItem b) { return b.Modified.CompareTo(a.Modified); });
            list.SetRows(rows, keep);
            stat.Text = rows.Count == 0 ? I18n.T("noteEmptyStat") : I18n.F("noteCount", rows.Count);
            UpdateButtons();
        }

        void UpdateButtons()
        {
            bool has = list.SelectedItem != null;
            openBtn.Enabled = has;
            del.Enabled = has;
        }

        void OpenSelected()
        {
            NoteItem n = list.SelectedItem;
            if (n == null) return;
            Notes.OpenNote(n);
            ReloadList();
        }

        void DeleteSelected()
        {
            NoteItem n = list.SelectedItem;
            if (n == null) return;
            bool en = AppData.Lang == "en";
            string preview = n.Preview ?? "";
            string name = string.IsNullOrEmpty(preview)
                ? (en ? "this note" : "该便签")
                : (en ? "\"" + preview + "\"" : "「" + preview + "」");
            string body = en ? "Delete " + name + "? This cannot be undone." : "确定删除" + name + "吗？删除后无法恢复。";
            if (MsgBox.Show(this, body, I18n.T("noteDeleteTitle"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Notes.Remove(n);
            ReloadList();
        }
    }

    // 便签列表：自绘行，左侧纸色条，标题 + 摘要 + 时间
    class NoteList : Control
    {
        public List<NoteItem> Rows = new List<NoteItem>();
        int sel = -1;
        int scroll;

        public event EventHandler ActivateRow;
        public event EventHandler SelectionChanged;

        public NoteList()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            BackColor = Theme.FieldBg;
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public int RowH { get { return Dpi.S(64); } }

        public NoteItem SelectedItem
        {
            get { return (sel >= 0 && sel < Rows.Count) ? Rows[sel] : null; }
        }

        public void SetRows(List<NoteItem> rows, string keepId)
        {
            Rows = rows;
            sel = -1;
            if (keepId != null)
            {
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Id == keepId) { sel = i; break; }
            }
            if (sel < 0 && rows.Count > 0) sel = 0;
            scroll = Math.Max(0, Math.Min(scroll, Math.Max(0, Rows.Count * RowH - Height)));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Theme.FieldBg);

            if (Rows.Count == 0)
            {
                using (Font f = new Font("Microsoft YaHei", 9f))
                using (SolidBrush b = new SolidBrush(Theme.Hint))
                {
                    string t = I18n.T("noteEmptyList");
                    SizeF sz = g.MeasureString(t, f);
                    g.DrawString(t, f, b, (Width - sz.Width) / 2, (Height - sz.Height) / 2);
                }
                return;
            }

            int rh = RowH;
            int first = Math.Max(0, scroll / rh);
            int last = Math.Min(Rows.Count - 1, (scroll + Height) / rh + 1);

            using (Font tf = new Font("Microsoft YaHei", 10f, FontStyle.Bold))
            using (Font pf = new Font("Microsoft YaHei", 8.5f))
            using (Font mf = new Font("Microsoft YaHei", 8f))
            {
                for (int i = first; i <= last; i++)
                {
                    NoteItem n = Rows[i];
                    int y = i * rh - scroll;
                    bool on = i == sel;
                    if (on)
                    {
                        using (SolidBrush b = new SolidBrush(Theme.AccentLight))
                            g.FillRectangle(b, 0, y, Width, rh - Dpi.S(2));
                        using (SolidBrush b = new SolidBrush(Theme.Accent))
                            g.FillRectangle(b, 0, y, Dpi.S(3), rh - Dpi.S(2));
                    }
                    else
                    {
                        using (Pen p = new Pen(Theme.Border, 1))
                            g.DrawLine(p, 0, y + rh - Dpi.S(2), Width, y + rh - Dpi.S(2));
                    }

                    using (SolidBrush pb = new SolidBrush(NotePaper.Of(n.Paper)))
                        g.FillRectangle(pb, Dpi.S(14), y + Dpi.S(12), Dpi.S(34), Dpi.S(40));
                    using (Pen p = new Pen(Theme.Border, 1))
                        g.DrawRectangle(p, Dpi.S(14), y + Dpi.S(12), Dpi.S(34), Dpi.S(40));

                    string t = string.IsNullOrEmpty(n.Preview) ? I18n.T("noteBlank") : n.Preview;
                    using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Text))
                        g.DrawString(t, tf, b, Dpi.S(60), y + Dpi.S(10));

                    string when = n.Modified.ToString("MM-dd HH:mm");
                    using (SolidBrush b = new SolidBrush(Theme.Hint))
                    {
                        SizeF sz = g.MeasureString(when, mf);
                        g.DrawString(when, mf, b, Width - sz.Width - Dpi.S(14), y + Dpi.S(12));
                    }

                    string sub = n.Open ? I18n.T("noteOpenedDesktop") : I18n.T("noteInHub");
                    if (n.Pinned) sub += " · " + I18n.T("notePinned");
                    using (SolidBrush b = new SolidBrush(Theme.Hint))
                        g.DrawString(sub, pf, b, Dpi.S(60), y + Dpi.S(34));
                }
            }
        }

        int Hit(MouseEventArgs e)
        {
            int i = (e.Y + scroll) / RowH;
            return (i >= 0 && i < Rows.Count) ? i : -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int i = Hit(e);
            if (i != sel)
            {
                sel = i;
                Invalidate();
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int i = Hit(e);
            if (i >= 0 && ActivateRow != null) ActivateRow(this, EventArgs.Empty);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int max = Math.Max(0, Rows.Count * RowH - Height);
            scroll = Math.Max(0, Math.Min(max, scroll - e.Delta / 2));
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Rows.Count == 0) return;
            if (e.KeyCode == Keys.Down && sel < Rows.Count - 1) sel++;
            else if (e.KeyCode == Keys.Up && sel > 0) sel--;
            else if (e.KeyCode == Keys.Enter && ActivateRow != null) { ActivateRow(this, EventArgs.Empty); return; }
            else return;
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            // 让选中行保持可见
            int y = sel * RowH;
            if (y < scroll) scroll = y;
            else if (y + RowH > scroll + Height) scroll = y + RowH - Height;
            Invalidate();
        }
    }
}
