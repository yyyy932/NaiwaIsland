using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

sealed partial class NaiwaIsland
{
    NotesWindow notesWindow;

    void PositionNotesWindow()
    {
        if (notesWindow == null) return;
        var work = Screen.FromControl(this).WorkingArea;
        notesWindow.Location = new Point(Math.Min(Right + Px(IslandGap), work.Right - notesWindow.Width), Top + notesWindow.TopInset);
    }

    sealed class NotesWindow : Form
    {
        readonly NaiwaIsland island;
        readonly Image standby = Image.FromStream(typeof(NaiwaIsland).Assembly.GetManifestResourceStream("note-standby.jpg"));
        Button noteDirectory, noteSave, noteDelete, noteClose;
        Panel notePaper;
        TextBox noteEditor;
        Label noteStatus;
        readonly string noteFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NaiwaIsland", "Notes");
        string notePath;
        bool notesOpen, noteChanged;
        Color background { get { return island.background; } }
        Color foreground { get { return island.foreground; } }
        Color secondary { get { return island.secondary; } }
        Color accent { get { return island.accent; } }
        int Px(float value) { return island.Px(value); }
        Button MakeButton(string text, int x, int y, int width, int height, EventHandler click)
        {
            return island.MakeButton(text, x, y, width, height, click, this);
        }

        public int TopInset { get { return notesOpen ? 0 : Px((41 - IslandBall) / 2); } }

        protected override bool ShowWithoutActivation { get { return !notesOpen; } }

        public NotesWindow(NaiwaIsland island)
        {
            this.island = island;
            Text = "小笔记本灵动岛";
            AccessibleName = Text;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = background;
            MouseClick += delegate(object sender, MouseEventArgs e) {
                if (!notesOpen && e.Button == MouseButtons.Left) SetOpen(true);
            };
            KeyDown += delegate(object sender, KeyEventArgs e) {
                if (notesOpen && e.KeyCode == Keys.Escape) { SetOpen(false); e.SuppressKeyPress = true; }
                else if (!notesOpen && e.KeyCode == Keys.Enter) { SetOpen(true); e.SuppressKeyPress = true; }
            };
            noteClose = MakeButton("×", 313, 7, 31, 31, delegate { SetOpen(false); });
            noteClose.AccessibleName = "收起小笔记本";
            notePaper = new Panel {
                Bounds = new Rectangle(Px(17), Px(46), Px(262), Px(163)),
                BackColor = secondary, Padding = new Padding(Px(10))
            };
            using (var outline = Rounded(notePaper.Width, notePaper.Height, Px(14)))
                notePaper.Region = new Region(outline);
            Controls.Add(notePaper);
            noteEditor = new TextBox {
                Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.None,
                BackColor = secondary, ForeColor = foreground, BorderStyle = BorderStyle.None,
                Font = new Font("Microsoft YaHei UI", 11), AccessibleName = "笔记正文",
                Dock = DockStyle.Fill, MaxLength = 0
            };
            notePaper.Controls.Add(noteEditor);noteEditor.GotFocus+=delegate{Invalidate();};noteEditor.LostFocus+=delegate{Invalidate();};
            noteStatus = new Label { Text = "新笔记", Font=new Font("Microsoft YaHei UI",10,FontStyle.Bold), ForeColor = accent, BackColor = background,
                Bounds = new Rectangle(Px(16), Px(12), Px(115), Px(25)), AutoEllipsis = true };
            Controls.Add(noteStatus);
            noteEditor.TextChanged += delegate { noteChanged = true; noteStatus.Text = "未保存"; };
            noteEditor.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Control && e.KeyCode == Keys.S) { SaveNote(); e.SuppressKeyPress = true; }
            };
            noteDirectory = MakeButton("目录", 288, 48, 49, 49, delegate { OpenNoteDirectory(); });
            noteSave = MakeButton("保存", 288, 106, 49, 49, delegate { SaveNote(); });
            ((PillButton)noteSave).Primary=true;noteSave.ForeColor=background;
            noteDelete = MakeButton("删除", 288, 164, 49, 49, delegate {
                if (notePath == null && noteEditor.TextLength == 0) return;
                if (MessageBox.Show(this, "确定删除这页笔记吗？", "小笔记本", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                    DeleteCurrentNote();
            });
            SetOpen(false);
        }

        void SetOpen(bool open)
        {
            notesOpen = open;
            notePaper.Visible = noteStatus.Visible = noteDirectory.Visible = noteSave.Visible = noteDelete.Visible = noteClose.Visible = open;
            Cursor = open ? Cursors.Default : Cursors.Hand;
            ClientSize = new Size(Px(open ? 354 : IslandBall), Px(open ? 228 : IslandBall));
            using (var shape = Rounded(Width, Height, Math.Min(Px(23), Height / 2f)))
            {
                var old = Region;
                Region = new Region(shape);
                if (old != null) old.Dispose();
            }
            island.PositionNotesWindow();
            Invalidate();
            if (open) { Activate(); noteEditor.Focus(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (!notesOpen)
            {
                g.Clear(accent);
                using (var ink = new SolidBrush(background))
                    g.FillPolygon(ink, new[] { new Point(Px(8), Px(19)), new Point(Px(9), Px(15)),
                        new Point(Px(17), Px(7)), new Point(Px(20), Px(10)), new Point(Px(12), Px(18)) });
            }
            else
            {
                Tile(g,Px(14),Px(43),Px(268),Px(169),Px(14),Ink.Paper,noteEditor.Focused?Ink.Gold:Ink.Rule);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                using (var colors = new System.Drawing.Imaging.ImageAttributes())
                {
                    colors.SetColorKey(Color.FromArgb(222, 222, 205), Color.White);
                    colors.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix {
                        Matrix00 = .99f, Matrix11 = .91f, Matrix22 = .79f
                    });
                    g.DrawImage(standby, new Rectangle(Px(139), Px(1), Px(163), Px(42)),
                        standby.Width * .12f, 0, standby.Width * .75f, standby.Height,
                        GraphicsUnit.Pixel, colors);
                }
            }
            using (var line = new Pen(Color.FromArgb(135, 106, 61)))
            using (var shape = Rounded(Width - 1, Height - 1, Math.Min(Px(23), (Height - 1) / 2f)))
                g.DrawPath(line, shape);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) standby.Dispose();
            base.Dispose(disposing);
        }

        void SaveNote()
        {
            string temp = null;
            try {
                Directory.CreateDirectory(noteFolder);
                string path = notePath ?? Path.Combine(noteFolder, Guid.NewGuid().ToString("N") + ".txt");
                temp = Path.Combine(noteFolder, Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(temp, noteEditor.Text);
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                notePath = path;
                noteChanged = false;
                noteStatus.Text = "已保存";
            } catch (Exception ex) { MessageBox.Show(this, ex.Message, "保存失败"); }
            finally { if (temp != null && File.Exists(temp)) { try { File.Delete(temp); } catch (IOException) {} } }
        }

        public bool ConfirmExit(){
            if(!noteChanged)return true;
            var answer=MessageBox.Show(island,"退出前保存这页笔记吗？","小笔记本",MessageBoxButtons.YesNoCancel);
            if(answer==DialogResult.Yes){SaveNote();return !noteChanged;}
            return answer==DialogResult.No;
        }
        public void InsertClip(string value) {
            SetOpen(true);
            noteEditor.SelectedText = value;
            noteEditor.Focus();
        }

        void OpenNoteDirectory()
        {
            var list = new ContextMenuStrip { ShowImageMargin = false, BackColor = secondary, ForeColor = foreground };
            list.Closed += delegate { BeginInvoke(new Action(list.Dispose)); };
            list.Items.Add("剪贴板历史",null,delegate { island.OpenDrawer(true); });
            list.Items.Add("文件置物架",null,delegate { island.OpenDrawer(false); });
            list.Items.Add("＋ 新建笔记", null, delegate { SelectNote(null); });
            try {
                if (Directory.Exists(noteFolder))
                    foreach (var file in new DirectoryInfo(noteFolder).GetFiles("*.txt").OrderByDescending(f => f.LastWriteTime)) {
                        string title = File.ReadLines(file.FullName).FirstOrDefault(line => !string.IsNullOrWhiteSpace(line)) ?? "空白笔记";
                        string path = file.FullName;
                        title = title.Trim();
                        list.Items.Add((title.Length > 24 ? title.Substring(0, 24) + "…" : title).Replace("&", "&&"), null, delegate { SelectNote(path); });
                    }
            } catch (Exception ex) { MessageBox.Show(this, ex.Message, "读取目录失败"); }
            StyleMenu(list);list.Show(noteDirectory, new Point(0, noteDirectory.Height));
        }

        void DeleteCurrentNote()
        {
            try {
                if (notePath != null) File.Delete(notePath);
            } catch (Exception ex) { MessageBox.Show(this, ex.Message, "删除失败"); return; }
            noteChanged = false;
            SelectNote(null);
        }

        void SelectNote(string path)
        {
            if (path != null && path == notePath) return;
            if (noteChanged) {
                var answer = MessageBox.Show(this, "要保存当前笔记的修改吗？", "小笔记本", MessageBoxButtons.YesNoCancel);
                if (answer == DialogResult.Cancel) return;
                if (answer == DialogResult.Yes) { SaveNote(); if (noteChanged) return; }
            }
            try {
                noteEditor.Text = path == null ? "" : File.ReadAllText(path);
                notePath = path;
                noteChanged = false;
                noteStatus.Text = path == null ? "新笔记" : "已保存";
                noteEditor.Focus();
            } catch (Exception ex) { MessageBox.Show(this, ex.Message, "打开笔记失败"); }
        }
    }
}
