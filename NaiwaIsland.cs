using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

sealed partial class NaiwaIsland : Form
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect bounds);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(IntPtr window, StringBuilder title, int capacity);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    const uint WmSysCommand = 0x0112;
    const int ScMonitorPower = 0xF170;
    const int MonitorOff = 2;
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    enum Mode { Idle, Running, Paused, Done }

    readonly Color background = Ink.Base;
    readonly Color foreground = Ink.Type;
    readonly Color accent = Ink.Gold;
    readonly Color secondary = Ink.Paper;
    readonly System.Windows.Forms.Timer update = new System.Windows.Forms.Timer { Interval = 16 };
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Image mascot = Image.FromStream(typeof(NaiwaIsland).Assembly.GetManifestResourceStream("mascot.png"));
    readonly Image standbyEyes = Image.FromStream(typeof(NaiwaIsland).Assembly.GetManifestResourceStream("standby-eyes.jpg"));
    readonly Bitmap fadedMascot;
    readonly NumericUpDown minutes, seconds;
    readonly Button close, start, action, reset, ten, one, five, timerEntry, soundEntry, brightnessEntry, locationEntry, screenOffEntry, muteEntry, back;
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    Mode mode;
    bool expanded, timerView, soundView, brightnessView, locationView, fullscreenHidden;
    long duration = 10000, remaining = 10000, deadline;
    int shownSeconds = -1;
    Point lastPaintPointer;
    bool lastPaintBlink;
    long nextFullscreenCheck;
    PowerLineStatus powerLine;
    float batteryLevel = -1;
    float width = 170, height = 41, mascotX, mascotY = -35, mascotWidth = 510;
    readonly float scale;
    readonly string testOutput;
    int testStage;
    long testAt;
    Form testForeground;
    IntPtr foregroundBeforeReminder;

    protected override bool ShowWithoutActivation { get { return true; } }

    public NaiwaIsland(string testOutput)
    {
        this.testOutput = testOutput;
        Text = "奶娃灵动岛";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        fadedMascot = CreateFadedMascot();
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        BackColor = background;
        ForeColor = foreground;
        KeyPreview = true;
        using (var graphics = Graphics.FromHwnd(IntPtr.Zero)) scale = graphics.DpiX / 96f;
        close = MakeButton("×", 313, 7, 31, 31, delegate { Collapse(); });
        close.AccessibleName = "收起灵动岛";
        timerEntry = MakeButton("", 114, 5, 34, 34, delegate { SetTimerView(true); });
        ((PillButton)timerEntry).ClockIcon = true;
        timerEntry.AccessibleName = "倒计时";
        soundEntry = MakeButton("", 156, 5, 34, 34, delegate { SetSoundView(true); });
        ((PillButton)soundEntry).SpeakerIcon = true;
        soundEntry.AccessibleName = "声音";
        brightnessEntry = MakeButton("", 198, 5, 34, 34, delegate { SetBrightnessView(true); });
        ((PillButton)brightnessEntry).SunIcon = true;
        brightnessEntry.AccessibleName = "亮度";
        locationEntry = MakeButton("", 240, 5, 34, 34, delegate { SetLocationView(true); });
        ((PillButton)locationEntry).PinIcon = true;
        locationEntry.AccessibleName = "IP 位置";

        // Add future default-menu buttons to the right of this button on the second row.
        screenOffEntry = MakeButton("", 114, 47, 34, 34, delegate {
            DefWindowProc(Handle, WmSysCommand, new IntPtr(ScMonitorPower), new IntPtr(MonitorOff));
        });
        ((PillButton)screenOffEntry).PowerIcon = true;
        screenOffEntry.AccessibleName = "熄屏";
        InitializeLocation();
        back = MakeButton("‹ 返回", 115, 8, 64, 27, delegate {
            if (page!=null) ReturnPage();
            else if (locationView) SetLocationView(false);
            else if (brightnessView) SetBrightnessView(false);
            else if (soundView) SetSoundView(false);
            else SetTimerView(false);
        });
        muteEntry = MakeButton("", 16, 57, 37, 37, delegate { ToggleSoundMute(); });
        ((PillButton)muteEntry).SpeakerIcon = true;
        minutes = MakeNumber("分钟", 115, 72, 0, 99);
        seconds = MakeNumber("秒数", 205, 72, 10, 59);
        ten = MakeButton("10 秒", 115, 111, 58, 29, delegate { SetDuration(10); });
        one = MakeButton("1 分钟", 180, 111, 66, 29, delegate { SetDuration(60); });
        five = MakeButton("5 分钟", 253, 111, 66, 29, delegate { SetDuration(300); });
        start = MakeButton("开始计时", 115, 153, 204, 34, delegate { StartSelected(); });
        action = MakeButton("暂停", 115, 149, 108, 34, delegate { PerformAction(); });
        reset = MakeButton("结束", 230, 149, 68, 34, delegate { ResetClock(); });
        foreach (var button in new[] { start, action }) { ((PillButton)button).Primary = true; button.ForeColor = background; }
        ReadPowerStatus();
        InitializeTools();
        soundEntry.ForeColor=Ink.Mist;brightnessEntry.ForeColor=Ink.Gold;locationEntry.ForeColor=Ink.Peach;
        screenOffEntry.ForeColor=Ink.Coral;timerEntry.ForeColor=Ink.Gold;
        RememberDefaultControls();
        InitializeMusic();
        InitializeNotices();
        SetupPlus();
        menu.Items.Add("退出奶娃灵动岛", null, delegate { Close(); });
        StyleMenu(menu);
        ContextMenuStrip = menu;
        KeyDown += delegate(object sender, KeyEventArgs e) {
            if(page!=null){
                if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;ReturnPage();}
                else if(e.KeyCode==Keys.Enter&&page.AcceptButton!=null){e.SuppressKeyPress=true;page.AcceptButton.PerformClick();}
                return;
            }
            if ((soundView || brightnessView) && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Home || e.KeyCode == Keys.End))
            {
                int current = brightnessView ? brightnessPercent : volumePercent;
                int target = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? 100 : current + (e.KeyCode == Keys.Left ? -2 : 2);
                if (brightnessView) SetBrightnessPercent(target); else SetVolumePercent(target);
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.Escape && noticeExpanded) { SetNoticeExpanded(false); e.SuppressKeyPress = true; return; }
            if (e.KeyCode == Keys.Escape && musicExpanded) { SetMusicExpanded(false); e.SuppressKeyPress = true; return; }
            if (e.KeyCode == Keys.Escape && expanded) { Collapse(); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.Enter && expanded && timerView && mode == Mode.Idle) { StartSelected(); e.SuppressKeyPress = true; }
        };
        MouseDown += async delegate(object sender, MouseEventArgs e) {
            if (e.Button != MouseButtons.Left) return;
            if (HandleNoticeClick(e.X)) return;
            int mainX = e.X - PrimaryPixelLeft;
            if ((soundView || brightnessView) && mainX >= Px(60) && mainX <= Px(300) && e.Y >= Px(51) && e.Y <= Px(94))
            {
                Capture = draggingVolume = true;
                TrackAdjustment(e.X);
                return;
            }
            if (musicPrimary)
            {
                if (e.X < PrimaryPixelLeft) { SetMusicPrimary(false); return; }
                if (StartSeek(mainX,e.Y)) return;
                string command = CompactActionAt(e.Location);
                if (command == null) SetMusicExpanded(!musicExpanded);
                else if (command == "next" ? canNext : canToggle) await SendMedia(command);
                return;
            }
            if (ShowMusicSwitch && e.X >= SecondaryPixelLeft) { SetMusicPrimary(true); return; }
            if (!expanded) SetExpanded(true);
        };
        MouseMove += delegate(object sender, MouseEventArgs e) { if (seeking) MoveSeek(e.X); if (draggingVolume) TrackAdjustment(e.X); };
        MouseUp += delegate(object sender, MouseEventArgs e) {
            if (seeking) { EndSeek(); return; }
            if (!draggingVolume) return;
            if (brightnessView) SetBrightnessPercent(AdjustmentAt(e.X));
            Capture = draggingVolume = false;
        };
        MouseCaptureChanged += delegate { if (!Capture) draggingVolume = seeking = false; };
        update.Tick += delegate { Frame(); };
        ApplyGeometry();
        SyncControls();
        if (testOutput == null)
            Shown += delegate {
                notesWindow = new NotesWindow(this);
                PositionNotesWindow();
                AttachDrop(notesWindow); notesWindow.Show(this);
            };
        update.Start();
    }

    static double Ramp(double position, double start, double end)
    {
        return Math.Max(0, Math.Min(1, (position - start) / (end - start)));
    }

    Bitmap CreateFadedMascot()
    {
        var bitmap = new Bitmap(mascot);
        for (int y = 0; y < bitmap.Height; y++)
        {
            double bottom = 1 - Ramp((double)y / (bitmap.Height - 1), .43, .93);
            for (int x = 0; x < bitmap.Width; x++)
            {
                double fraction = (double)x / (bitmap.Width - 1);
                double sides = Ramp(fraction, .10, .27) * (1 - Ramp(fraction, .73, .90));
                Color pixel = bitmap.GetPixel(x, y);
                bitmap.SetPixel(x, y, Color.FromArgb((int)Math.Round(pixel.A * bottom * sides), pixel));
            }
        }
        return bitmap;
    }

    int Px(float value) { return (int)Math.Round(value * scale); }

    Button MakeButton(string label, int x, int y, int w, int h, EventHandler click, Control container = null)
    {
        var button = new PillButton {
            Text = label, Font = new Font("Microsoft YaHei UI", 10),
            BackColor = background, ForeColor = foreground,
            Bounds = new Rectangle(Px(x), Px(y), Px(w), Px(h)), Cursor = Cursors.Hand
        };
        if(label=="×")button.AccessibleName="收起";
        if(label=="‹ 返回")button.AccessibleName="返回上一级";
        button.Click += click;
        (container ?? this).Controls.Add(button);
        return button;
    }

    sealed partial class PillButton : Button
    {
        bool hovered;
        public PillButton() { DoubleBuffered = true; }
        public bool Primary { get; set; }
        public bool OutlineOnly { get; set; }
        public ToolIcon Glyph;
        public bool ClockIcon { get; set; }
        public bool SpeakerIcon { get; set; }
        public bool SunIcon { get; set; }
        public bool PinIcon { get; set; }
        public bool PowerIcon { get; set; }
        public bool SpeakerMuted { get; set; }
        public bool WarmPalette { get; set; }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            var island = Parent as NaiwaIsland;
            if (OutlineOnly && island != null)
            {
                island.PaintSharedMusicBackground(e.Graphics, island.PrimaryPixelLeft - Left, -Top);
            }
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Chrome(e.Graphics);
            if(Text=="×")return;
            if (Glyph!=ToolIcon.None){
                PaintTool(e.Graphics,Glyph,Text.Length>0?Height*.57f:Width/2f,Height/2f,Height,IconColor(Glyph));
                if(Text.Length>0)TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(Height-4,0,Width-Height,Height),ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
                return;
            }
            if (ClockIcon)
            {
                float x = Width / 2f, y = Height / 2f, radius = Height * .19f;
                using (var pen = new Pen(ForeColor, Math.Max(1, Height / 27f)))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    e.Graphics.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2);
                    e.Graphics.DrawLines(pen, new[] { new PointF(x, y - radius * .57f),
                        new PointF(x, y), new PointF(x + radius * .46f, y) });
                }
                return;
            }
            if (PowerIcon)
            {
                float x = Width / 2f, y = Height / 2f, u = Height / 34f;
                using (var pen = new Pen(ForeColor, 1.6f * u))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    e.Graphics.DrawArc(pen, x - 6 * u, y - 5 * u, 12 * u, 12 * u, -47, 274);
                    e.Graphics.DrawLine(pen, x, y - 8 * u, x, y);
                }
                return;
            }
            if (PinIcon)
            {
                PaintLocationPin(e.Graphics, Width / 2f, Height / 2f, Height / 34f, ForeColor);
                return;
            }
            if (SunIcon)
            {
                DrawSun(e.Graphics, Width / 2f, Height / 2f, Height / 34f, ForeColor);
                return;
            }
            if (SpeakerIcon)
            {
                float x = Width / 2f, y = Height / 2f, u = Height / 34f;
                using (var ink = new SolidBrush(ForeColor))
                using (var pen = new Pen(ForeColor, 1.2f * u))
                {
                    e.Graphics.FillPolygon(ink, new[] {
                        new PointF(x - 8 * u, y - 3 * u), new PointF(x - 5 * u, y - 3 * u),
                        new PointF(x, y - 7 * u), new PointF(x, y + 7 * u),
                        new PointF(x - 5 * u, y + 3 * u), new PointF(x - 8 * u, y + 3 * u)
                    });
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    if (SpeakerMuted)
                        e.Graphics.DrawLine(pen, x + 3 * u, y + 2.5f * u, x + 7 * u, y - 2.5f * u);
                    else
                        e.Graphics.DrawArc(pen, x - 1 * u, y - 4 * u, 8 * u, 8 * u, -57, 114);
                }
                return;
            }
            var textFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            if(OutlineOnly&&(Text=="上一首"||Text=="下一首"||Text=="播放"||Text=="暂停")){
                PaintTransport(e.Graphics,Text,Width,Height,Enabled);
                return;
            }
            if (OutlineOnly)
            {
                var shadow = ClientRectangle;
                shadow.Offset(1, 1);
                TextRenderer.DrawText(e.Graphics, Text, Font, shadow, Color.FromArgb(35, 25, 13), textFlags);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, !Enabled?Color.FromArgb(156,148,134):Text=="删除"||Text=="清空"||Text=="确认删除"?Ink.Coral:ForeColor, textFlags);
        }
    }

    NumericUpDown MakeNumber(string label, int x, int y, int value, int max)
    {
        var input = new StepInput {
            AccessibleName = label, Minimum = 0, Maximum = max, Value = value,
            TextAlign = HorizontalAlignment.Center, Font = new Font("Microsoft YaHei UI", 11),
            BackColor = secondary, ForeColor = foreground, Location = new Point(Px(x+4), Px(y+4)), Width = Px(53)
        };
        input.Enter+=delegate{Invalidate();};input.Leave+=delegate{Invalidate();};
        Controls.Add(input);
        return input;
    }

    void SetDuration(int total)
    {
        minutes.Value = total / 60;
        seconds.Value = total % 60;
        start.Text = "开始计时";
    }

    void StartSelected()
    {
        long selected = ((long)minutes.Value * 60 + (long)seconds.Value) * 1000;
        if (selected == 0) { start.Text = "请设置时间"; seconds.Focus(); return; }
        duration = remaining = selected;
        RunClock();
    }

    void RunClock()
    {
        deadline = clock.ElapsedMilliseconds + remaining;
        mode = Mode.Running;
        SetExpanded(false);
    }

    void AdvanceClock()
    {
        if (mode != Mode.Running) return;
        remaining = Math.Max(0, deadline - clock.ElapsedMilliseconds);
        if (remaining == 0) { mode = Mode.Done; SetNoticePrimary(false); SetMusicPrimary(false); SetExpanded(true); }
    }

    void PerformAction()
    {
        if (mode == Mode.Running)
        {
            AdvanceClock();
            if (mode != Mode.Running) return;
            mode = Mode.Paused;
            SyncControls();
            Invalidate();
        }
        else if (mode == Mode.Paused || mode == Mode.Done)
        {
            if (mode == Mode.Done) remaining = duration;
            RunClock();
        }
    }

    void ResetClock() { mode = Mode.Idle; SetExpanded(false); }
    void Collapse() { if (mode == Mode.Done) ResetClock(); else SetExpanded(false); }

    void SetExpanded(bool value)
    {
        ClearPages();
        expanded = value;
        soundView = brightnessView = locationView = false;
        locationRequest++;
        if (draggingVolume) Capture = draggingVolume = false;
        timerView = value && mode == Mode.Done;
        SyncControls();
        Invalidate();
    }

    void SetTimerView(bool value)
    {
        timerView = value;
        SyncControls();
        Invalidate();
    }

    void SyncControls()
    {
        SyncNoticeControls();
        SyncMusicControls();
        bool open = page==null && !musicPrimary && !noticePrimary && expanded && width >= 346 && height >= 112;
        bool timerOpen = open && timerView && height >= 195;
        if(page==null)close.Visible = open;
        timerEntry.Visible = soundEntry.Visible = brightnessEntry.Visible = locationEntry.Visible = screenOffEntry.Visible =
            open && !timerView && !soundView && !brightnessView && !locationView;
        if(page==null)back.Visible = open && (timerView || soundView || brightnessView || locationView) && mode != Mode.Done;
        if(page==null)back.Left = NoticeInset + Px(soundView || brightnessView || locationView ? 16 : 115);
        foreach (var control in new[] { close, back, muteEntry })
        {
            bool warm = soundView || brightnessView || locationView;
            ((PillButton)control).WarmPalette = warm;
            control.BackColor = warm ? SoundBackground : background;
            control.ForeColor = warm ? SoundInk : foreground;
        }
        SyncLocationControls(open && locationView);
        muteEntry.Visible = open && soundView;
        muteEntry.Enabled = volumePercent >= 0;
        bool edit = timerOpen && mode == Mode.Idle;
        minutes.Visible = seconds.Visible = ten.Visible = one.Visible = five.Visible = start.Visible = edit;
        action.Visible = reset.Visible = timerOpen && !edit;
        action.Text = mode == Mode.Done ? "再来一次" : mode == Mode.Paused ? "继续" : "暂停";
        reset.Text = mode == Mode.Done ? "关闭" : "结束";
        SyncPage();
        SyncAgenda();
        Cursor = expanded ? Cursors.Default : Cursors.Hand;
    }

    static float Ease(float current, float target)
    {
        return Math.Abs(target - current) < .55f ? target : current + (target - current) * .21f;
    }

    void Frame()
    {
        AdvanceClock();
        long now = clock.ElapsedMilliseconds;
        if (testOutput == null) { PollMusic(now); PollNotices(now); }
        if (now >= nextFullscreenCheck)
        {
            nextFullscreenCheck = now + 270;
            if (expanded && !musicPrimary) ReadPowerStatus();
            if (soundView && !draggingVolume) RefreshSound();
            if (brightnessView && !draggingVolume && now >= nextBrightnessRead)
            {
                nextBrightnessRead = now + 1200;
                RefreshBrightness();
            }
            if (!capturing && testOutput == null) CheckFullscreen(GetForegroundWindow());
        }
        bool counting = mode == Mode.Running || mode == Mode.Paused;
        float newWidth = Ease(width, noticePrimary ? (noticeExpanded ? 354 : NoticeCompactWidth) : musicPrimary ? (musicExpanded ? 354 : 202) : page!=null ? 420 : AgendaHome ? HomeWidth : expanded ? 354 : counting ? 202 : 170);
        float newHeight = Ease(height, noticePrimary ? (noticeExpanded ? 268 : NoticeCompactHeight) : musicPrimary ? (musicExpanded ? 181 : 44) : page!=null ? PageHeight : expanded ? (locationView ? 166 : soundView || brightnessView ? 124 : timerView ? 205 : HomeHeight) : counting ? 48 : 41);
        float newX = Ease(mascotX, AgendaHome ? HomeWidth/2f-292 : expanded ? -116 : counting ? -54 : 0);
        float newY = Ease(mascotY, AgendaHome ? 34 : expanded ? (timerView ? 26 : 17) : counting ? 12 : -35);
        float newMascotWidth = Ease(mascotWidth, expanded ? 126 : counting ? 180 : 510);
        bool mascotMoving = mascotX != newX || mascotY != newY || mascotWidth != newMascotWidth;
        mascotWidth = newMascotWidth;
        float newSecondaryWidth = Ease(secondaryWidth, IslandBall);
        float newSecondaryHeight = Ease(secondaryHeight, IslandBall);
        bool noticeResizing = AdvanceNoticeSlot();
        float cardTarget=Ease(cardHeight,visibleCard==null?0:61);
        bool resizing = cardHeight!=cardTarget || noticeResizing || newWidth != width || newHeight != height ||
            newSecondaryWidth != secondaryWidth || newSecondaryHeight != secondaryHeight;
        cardHeight=cardTarget;
        secondaryWidth = newSecondaryWidth;
        secondaryHeight = newSecondaryHeight;
        width = newWidth;
        height = newHeight;
        mascotX = newX;
        mascotY = newY;
        if (resizing)
        {
            ApplyGeometry();
            SyncControls();
            if ((musicPrimary && musicExpanded) || (noticePrimary && noticeExpanded)) Invalidate(true);
        }
        int totalSeconds = (int)((remaining + 999) / 1000);
        bool changed = shownSeconds != totalSeconds;
        shownSeconds = totalSeconds;
        bool mascotVisible = page==null && !musicPrimary && !noticePrimary &&
            !soundView && !brightnessView && !locationView;
        Point pointer = MousePosition;
        bool blink = now % 5800 > 5660;
        bool mascotChanged = mascotVisible && (mascotMoving || pointer != lastPaintPointer || blink != lastPaintBlink);
        lastPaintPointer = pointer;
        lastPaintBlink = blink;
        if (!fullscreenHidden && (resizing || changed || mascotChanged || (musicPrimary && mediaPlaying)))
            Invalidate();
        if (testOutput != null) Verify();
        else if (!IsDisposed) {
            bool motion = resizing || mascotMoving || seeking || draggingVolume;
            int ms = fullscreenHidden ? 250 : motion ? 16 : musicPrimary && mediaPlaying ? 33 :
                mascotChanged ? 32 : eco ? 90 : 32;
            if (update.Interval != ms) update.Interval = ms;
        }
    }

    void CheckFullscreen(IntPtr window)
    {
        bool hide = false;
        if (window != IntPtr.Zero && window != Handle && (notesWindow == null || window != notesWindow.Handle) && window != GetShellWindow())
        {
            Rect candidate;
            var screen = Screen.PrimaryScreen.Bounds;
            hide = GetWindowRect(window, out candidate) &&
                candidate.Left <= screen.Left && candidate.Right >= screen.Right &&
                candidate.Top <= screen.Top && candidate.Bottom >= screen.Bottom &&
                !IsScreenshotOverlay(window);
        }
        if (hide == fullscreenHidden) return;
        fullscreenHidden = hide;
        ShowWindow(Handle, hide ? 0 : 4);
        if (notesWindow != null) ShowWindow(notesWindow.Handle, hide ? 0 : 4);
    }

    static bool IsScreenshotOverlay(IntPtr window)
    {
        const string screenshotOverlayTitle = "奶图截图选区";
        var title = new StringBuilder(screenshotOverlayTitle.Length + 2);
        return GetWindowText(window, title, title.Capacity) == screenshotOverlayTitle.Length &&
            title.ToString() == screenshotOverlayTitle;
    }

    static GraphicsPath Rounded(float w, float h, float radius)
    {
        float diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(0, 0, diameter, diameter, 180, 90);
        path.AddArc(w - diameter, 0, diameter, diameter, 270, 90);
        path.AddArc(w - diameter, h - diameter, diameter, diameter, 0, 90);
        path.AddArc(0, h - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    void ApplyGeometry()
    {
        var screen = Screen.PrimaryScreen.WorkingArea;
        int w = Px(width), h = Px(height)+Px(cardHeight);
        bool pair = ShowMusicSwitch;
        int otherW = Px(secondaryWidth), otherH = Px(secondaryHeight);
        int groupWidth = w + NoticeGroupWidth + (pair ? Px(IslandGap) + otherW : 0);
        int screenLeft = screen.Left + (screen.Width - groupWidth) / 2;
        Bounds = new Rectangle(screenLeft, screen.Top + Px(8), groupWidth,
            Math.Max(NoticeGroupHeight, pair ? Math.Max(h, SecondaryPixelTop + otherH) : h));
        PositionNotesWindow();
        PositionCard();
        using (var path = Rounded(w, h, Math.Min(Px(23), h / 2f)))
        {
            using (var shift = new Matrix())
            {
                shift.Translate(PrimaryPixelLeft, 0);
                path.Transform(shift);
            }
            var old = Region;
            var shape = new Region(path);
            if (pair && otherW > 0 && otherH > 0)
            {
                using (var other = Rounded(otherW, otherH, Math.Min(Px(23), otherH / 2f)))
                using (var shift = new Matrix())
                {
                    shift.Translate(SecondaryPixelLeft, SecondaryPixelTop);
                    other.Transform(shift);
                    shape.Union(other);
                }
            }
            UnionNoticeSlot(shape);
            Region = shape;
            if (old != null) old.Dispose();
        }
    }

    void ReadPowerStatus()
    {
        var status = SystemInformation.PowerStatus;
        powerLine = status.PowerLineStatus;
        batteryLevel = (status.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0 ||
            status.BatteryChargeStatus == BatteryChargeStatus.Unknown ? -1 : status.BatteryLifePercent;
    }

    void PaintPowerStatus(Graphics g, PowerLineStatus source, float level)
    {
        const float x = 29, y = 27;
        if (source == PowerLineStatus.Online)
        {
            using (var halo = new GraphicsPath())
            {
                halo.AddEllipse(x - 26, y - 26, 52, 52);
                using (var glow = new PathGradientBrush(halo))
                {
                    glow.CenterColor = Color.FromArgb(148, 255, 190, 68);
                    glow.SurroundColors = new[] { Color.FromArgb(0, 255, 190, 68) };
                    g.FillPath(glow, halo);
                }
            }
            using (var light = new SolidBrush(Color.FromArgb(255, 221, 111)))
                g.FillEllipse(light, x - 5.7f, y - 8, 11.4f, 11.4f);
            using (var baseLine = new Pen(accent, 1.5f))
            {
                baseLine.StartCap = baseLine.EndCap = LineCap.Round;
                g.DrawLine(baseLine, x - 2.6f, y + 4, x + 2.6f, y + 4);
                g.DrawLine(baseLine, x - 1.6f, y + 6.4f, x + 1.6f, y + 6.4f);
            }
        }
        else
        {
            string label = level >= 0 && level <= 1 ? level.ToString("0%") : "—";
            using (var font = new Font("Consolas", 14, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var ink = new SolidBrush(foreground))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(label, font, ink, new PointF(x, y), center);
        }
    }

    void DrawText(Graphics g, string value, float x, float y, float points, Color color, bool mono)
    {
        using (var font = new Font(mono ? "Consolas" : "Microsoft YaHei UI", points, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(color))
            g.DrawString(value, font, brush, x, y);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        PaintNoticeSlot(g);
        if (ShowMusicSwitch)
        {
            using (var brush = new SolidBrush(accent))
                g.FillRectangle(brush, SecondaryPixelLeft, SecondaryPixelTop, Px(secondaryWidth), Px(secondaryHeight));
        }
        g.SetClip(new Rectangle(PrimaryPixelLeft, 0, Px(width), Px(height)));
        g.TranslateTransform(PrimaryPixelLeft, 0);
        g.ScaleTransform(scale, scale);
        if (noticePrimary) { PaintNotices(g); return; }
        if (musicPrimary) { PaintMusic(g); return; }
        if(page!=null){PaintPage(g);return;}
        if (locationView) { PaintLocation(g); return; }
        if (soundView || brightnessView) { PaintSound(g); return; }
        bool standby = !expanded && mode == Mode.Idle;
        float crop = Math.Max(0, Math.Min(1, (mascotWidth - 180) / 330));
        using (var skin = new SolidBrush(Color.FromArgb(
            (int)(25 + 206 * crop), (int)(23 + 173 * crop), (int)(20 + 83 * crop))))
            g.FillRectangle(skin, 0, 0, width, height);
        using (var outline = Rounded(width - 1, height - 1, Math.Min(23, (height - 1) / 2)))
        using (var pen = new Pen(Color.FromArgb(126, 103, 72), 1))
            g.DrawPath(pen, outline);

        BehindPortrait(g);
        if (expanded && width >= 300 && height >= 100) {
            var saved=g.Save();
            if(AgendaHome)g.TranslateTransform(Math.Max(0,width-354),0);
            PaintPowerStatus(g,powerLine,batteryLevel);
            g.Restore(saved);
        }
        var pointer = PointToClient(MousePosition);
        pointer.X -= PrimaryPixelLeft;
        float center = width / 2 + mascotX;
        if (!DrawSkiaPortrait(g,center))
            g.DrawImage(expanded ? fadedMascot : mascot, center - mascotWidth / 2, mascotY, mascotWidth, mascotWidth * 317 / 360);
        float eyeScale = mascotWidth / 180;
        float dx = expanded ? 1.1f : 0, dy = 0;
        if (pointer.X >= -Px(38) && pointer.X <= Width + Px(38) &&
            pointer.Y >= -Px(38) && pointer.Y <= Height + Px(38))
        {
            dx = Math.Max(-1.5f, Math.Min(1.5f, (pointer.X / scale - center) / 34));
            dy = Math.Max(-1.2f, Math.Min(1.2f, (pointer.Y / scale - mascotY - 20) / 44));
        }
        bool blink = clock.ElapsedMilliseconds % 5800 > 5660;
        using (var iris = new SolidBrush(Color.FromArgb(116, 136, 91)))
        using (var pupil = new SolidBrush(Color.FromArgb(19, 23, 16)))
        using (var eyelid = new SolidBrush(Color.FromArgb(222, 187, 93)))
        {
            foreach (float offset in new[] { -16f, 14f })
            {
                float x = center + offset * eyeScale;
                if (standby && !blink)
                {
                    PaintStandbyEye(g, x, mascotY, eyeScale, dx, dy);
                    continue;
                }
                g.FillEllipse(blink ? eyelid : iris, x - 5.5f * eyeScale, mascotY + 14 * eyeScale, 11 * eyeScale, 12 * eyeScale);
                if (!blink) g.FillEllipse(pupil, x - 3 * eyeScale + dx, mascotY + 17 * eyeScale + dy, 6 * eyeScale, 7 * eyeScale);
            }
        }


        if (standby && crop >= .96)
        {
            using (var font = new Font("Consolas", 18, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(Color.FromArgb(56, 39, 9)))
            using (var alignment = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(DateTime.Now.ToString("HH:mm"), font, brush,
                    new RectangleF(0, 0, width, height), alignment);
        }
        int total = Math.Max(0, shownSeconds);
        string time = String.Format("{0:00}:{1:00}", total / 60, total % 60);
        if (!expanded && (mode == Mode.Running || mode == Mode.Paused) && width >= 176)
            DrawText(g, time, width - 105, 11, 24, accent, true);
        if (!expanded || !timerView || width < 346 || height < 195) return;
        DrawText(g, mode == Mode.Done ? "时间到" : mode == Mode.Paused ? "已暂停" : mode == Mode.Running ? "计时中" : "倒计时", 113, 41, 18, foreground, false);
        if (mode == Mode.Idle)
        {
            foreach(var number in new[]{minutes,seconds})
                Tile(g,(number.Left-NoticeInset)/scale-5,number.Top/scale-5,number.Width/scale+9,number.Height/scale+10,8,Ink.Paper,number.ContainsFocus?accent:Ink.Rule);
            DrawText(g, "分", 181, 74, 15, foreground, false);
            DrawText(g, "秒", 271, 74, 15, foreground, false);
        }
        else DrawText(g, time, 111, 77, 47, accent, true);
    }

    static void PaintStandbyEye(Graphics g, float x, float top, float scale, float dx, float dy)
    {
        var iris = new RectangleF(x - 5.5f * scale, top + 14 * scale, 11 * scale, 12 * scale);
        using (var shadow = new SolidBrush(Color.FromArgb(86, 80, 55, 30)))
            g.FillEllipse(shadow, iris.X, iris.Y + .85f, iris.Width, iris.Height);
        ShadeEllipse(g, iris, Color.FromArgb(193, 208, 129), Color.FromArgb(58, 75, 41), .36f, .28f);

        var pupil = new RectangleF(x - 3 * scale + dx, top + 17 * scale + dy, 6 * scale, 7 * scale);
        ShadeEllipse(g, pupil, Color.FromArgb(53, 68, 43), Color.FromArgb(9, 15, 10), .42f, .30f);
        using (var glint = new SolidBrush(Color.FromArgb(88, 193, 212, 156)))
            g.FillEllipse(glint, pupil.X + pupil.Width * .62f, pupil.Y + pupil.Height * .69f,
                pupil.Width * .19f, pupil.Height * .17f);
        ShadeEllipse(g, new RectangleF(pupil.X + pupil.Width * .20f, pupil.Y + pupil.Height * .13f,
            pupil.Width * .30f, pupil.Height * .30f), Color.FromArgb(252, 255, 242),
            Color.FromArgb(0, 221, 236, 190), .46f, .42f);
    }

    static void ShadeEllipse(Graphics g, RectangleF bounds, Color bright, Color edge, float fx, float fy)
    {
        using (var shape = new GraphicsPath())
        {
            shape.AddEllipse(bounds);
            using (var shading = new PathGradientBrush(shape))
            {
                shading.CenterPoint = new PointF(bounds.X + bounds.Width * fx, bounds.Y + bounds.Height * fy);
                shading.CenterColor = bright;
                shading.SurroundColors = new[] { edge };
                g.FillPath(shading, shape);
            }
        }
    }

    void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    void Verify()
    {
        try
        {
            if (clock.ElapsedMilliseconds < testAt) return;
            switch (testStage++)
            {
                case 0:
                    Expect(TopMost && Visible && !ShowInTaskbar && !Region.IsVisible(0, 0), "Window flags or rounded hit region");
                    Expect(fadedMascot.GetPixel(180, 309).A == 0 && fadedMascot.GetPixel(180, 70).A > 200 &&
                        fadedMascot.GetPixel(71, 190).A < fadedMascot.GetPixel(180, 190).A &&
                        fadedMascot.GetPixel(280, 190).A < fadedMascot.GetPixel(180, 190).A,
                        "Expanded portrait edge fades");
                    Expect(!ShowMusicSwitch && !switchIsland.Visible, "Hide selector when nothing is playing");
                    mediaAvailable = true;
                    mediaPlaying = true;
                    ApplyGeometry();
                    SyncControls();
                    Expect(ShowMusicSwitch && switchIsland.Visible && switchIsland is IslandSwitchButton, "Music selector when playing");
                    switchIsland.PerformClick();
                    Expect(musicPrimary && switchIsland.Left < PrimaryPixelLeft &&
                        secondaryWidth > width && !timerEntry.Visible, "Default shrinks on left and music grows on right");
                    Expect(((PillButton)musicNext).OutlineOnly && ((PillButton)musicDirectory).OutlineOnly,
                        "Music background continues through outline buttons");
                    Expect(musicPrevious.TabIndex < musicToggle.TabIndex && musicToggle.TabIndex < musicNext.TabIndex, "Music action order");
                    SetMusicExpanded(true);
                    Expect(musicExpanded && CompactActionAt(new Point(Px(22), Px(22))) == null && !timerEntry.Visible,
                        "Music expands independently");
                    switchIsland.PerformClick();
                    Expect(!musicPrimary && !musicExpanded && switchIsland.Left >= Px(width),
                        "Switch back keeps the music selector on the right");
                    mediaPlaying = false;
                    SyncMusicControls();
                    Expect(ShowMusicSwitch && switchIsland.Visible, "Paused session keeps selector");
                    ReplaceNotices(new System.Collections.Generic.List<IslandNotice> {
                        new IslandNotice { Key = "one", App = "微信", Sender = "测试甲", Preview = "内容一" },
                        new IslandNotice { Key = "two", App = "QQ", Sender = "测试乙", Preview = "内容二" },
                        new IslandNotice { Key = "three", App = "GPT", Sender = "测试丙", Preview = "内容三" }
                    });
                    Expect(noticeBall.Visible && noticeBall.Left < PrimaryPixelLeft && switchIsland.Left > PrimaryPixelLeft,
                        "Notification, default and music preserve left-to-right order");
                    using (var icon = new Bitmap(noticeBall.Width, noticeBall.Height))
                    {
                        noticeBall.DrawToBitmap(icon, noticeBall.ClientRectangle);
                        Expect(icon.GetPixel(icon.Width / 2, icon.Height / 2).ToArgb() == noticeBall.ForeColor.ToArgb(),
                            "Notification switch renders the bell");
                    }
                    noticeBall.PerformClick();
                    Expect(noticePrimary && noticeReturn.Visible && noticeReturn.Left > PrimaryPixelLeft, "Notification takes primary slot on left");
                    width = NoticeCompactWidth;
                    height = NoticeCompactHeight;
                    ApplyGeometry();
                    SyncControls();
                    Expect(noticePeek.Visible && noticePeek.Sender == "微信 · 测试甲" && noticePeek.Preview == "内容一",
                        "Standby notice shows app, sender and message excerpt");
                    DismissLatestNotice();
                    Expect(notices[0].App == "QQ" && noticePeek.Sender == "QQ · 测试乙" && noticePeek.Preview == "内容二",
                        "Dismiss only the latest reminder and update both preview lines");
                    noticePeek.PerformClick();
                    Expect(noticeList.Controls.Count == 6, "Each grouped row has its own read button");
                    var markThirdRead = noticeList.Controls.OfType<Button>()
                        .Single(button => button.AccessibleName == "标为已读：GPT · 测试丙");
                    // Exercise the buttons before the expansion animation settles.
                    noticeList.Show();
                    markThirdRead.PerformClick();
                    Expect(noticeExpanded && notices.Count == 1 && notices[0].Key == "two" &&
                        dismissedNotices.Contains("three") && !dismissedNotices.Contains("two"),
                        "Reading one expanded row leaves the other notification");
                    noticeList.Show();
                    noticeList.Controls.OfType<Button>()
                        .Single(button => button.AccessibleName == "标为已读：QQ · 测试乙").PerformClick();
                    Expect(!noticePrimary && !noticeBall.Visible && notices.Count == 0, "Empty notifications hide the left dot");
                    ClearMusic("");
                    ApplyGeometry();
                    SyncControls();
                    Expect(!ShowMusicSwitch && !switchIsland.Visible, "Closed session removes selector");
                    string sender, preview;
                    ReadNoticeMessage(new[] { "测试甲：发送的内容" }, "QQ", out sender, out preview);
                    Expect(sender == "测试甲" && preview == "发送的内容", "Display the actual sender and message body");
                    ReadNoticeMessage(new[] { "QQ", "单行消息" }, "QQ", out sender, out preview);
                    Expect(sender.Length == 0 && preview == "单行消息", "Display body without a fabricated sender");
                    ReadNoticeMessage(new[] { "微信" }, "微信", out sender, out preview);
                    Expect(preview.Length == 0, "An app name alone is not a message preview");
                    ReadQqToast(new[] { "QQ", "项目讨论群", "测试乙：10:30 开始" }, "腾讯QQ", out sender, out preview);
                    Expect(sender == "测试乙" && preview == "10:30 开始", "QQ NT group notification sends the member and full excerpt");
                    ReadQqToast(new[] { "QQ", "测试甲", "这里是私聊正文" }, "QQ", out sender, out preview);
                    Expect(sender == "测试甲" && preview == "这里是私聊正文", "QQ NT private toast skips the app label");
                    ReceiveChatSignal("QQ");
                    Expect(noticeBall.Visible && notices.Count == 1 && notices[0].Sender == "" && notices[0].Preview == "",
                        "Signal keeps the yellow dot without an invented message or sender");
                    SetToastNotices(new System.Collections.Generic.List<IslandNotice> { new IslandNotice {
                        Key = "qq-text", App = "QQ", Sender = "测试乙", Preview = "真实摘要", Created = notices[0].Created
                    } });
                    Expect(notices.Count == 1 && signalNotices.Count == 0 && notices[0].Preview == "真实摘要",
                        "A real toast replaces its signal instead of creating a duplicate");
                    SetToastNotices(new System.Collections.Generic.List<IslandNotice>());
                    SetExpanded(true);
                    testAt = clock.ElapsedMilliseconds + 950;
                    break;
                case 1:
                    Expect(timerEntry.Visible && soundEntry.Visible && ((PillButton)soundEntry).SpeakerIcon &&
                        soundEntry.Left > timerEntry.Right && !start.Visible && Width > Px(340) &&
                        ((PillButton)timerEntry).ClockIcon && timerEntry.Width == timerEntry.Height &&
                        timerEntry.Text.Length == 0 && close is PillButton && mascotWidth <= 135 &&
                        screenOffEntry.Visible && ((PillButton)screenOffEntry).PowerIcon &&
                        screenOffEntry.Left == timerEntry.Left && screenOffEntry.Top > timerEntry.Bottom,
                        "Feature menu pill controls and complete portrait layout");
                    soundEntry.PerformClick();
                    Expect(soundView && muteEntry.Visible && !soundEntry.Visible && !screenOffEntry.Visible, "Inline sound view");
                    back.PerformClick();
                    Expect(!soundView && soundEntry.Visible && brightnessEntry.Visible, "Back from sound view");
                    brightnessEntry.PerformClick();
                    Expect(brightnessView && brightnessPercent >= 0 && !muteEntry.Visible && !brightnessEntry.Visible,
                        "Inline screen brightness reads the active display");
                    back.PerformClick();
                    Expect(!brightnessView && brightnessEntry.Visible && locationEntry.Visible, "Back from brightness view");
                    locationEntry.PerformClick();
                    Expect(locationView && locationLabel.Visible && !locationEntry.Visible, "Inline IP location view");
                    back.PerformClick();
                    Expect(!locationView && locationEntry.Visible, "Back from IP location view");
                    timerEntry.PerformClick();
                    testAt = clock.ElapsedMilliseconds + 450;
                    break;
                case 2:
                    Expect(start.Visible && back.Visible && !timerEntry.Visible && !soundEntry.Visible, "Countdown entry");
                    back.PerformClick();
                    Expect(timerEntry.Visible && !start.Visible, "Back to menu");
                    timerEntry.PerformClick();
                    SetDuration(0);
                    start.PerformClick();
                    Expect(mode == Mode.Idle, "Zero should be rejected");
                    SetDuration(2);
                    start.PerformClick();
                    Expect(mode == Mode.Running && !expanded, "Start and collapse");
                    SetExpanded(true);
                    SetTimerView(true);
                    testAt = clock.ElapsedMilliseconds + 550;
                    break;
                case 3:
                    action.PerformClick();
                    Expect(mode == Mode.Paused && remaining > 0, "Pause");
                    action.PerformClick();
                    Expect(mode == Mode.Running && !expanded, "Resume");
                    testForeground = new Form { Text = "Naiwa foreground verification", StartPosition = FormStartPosition.CenterScreen };
                    testForeground.Show();
                    testForeground.Activate();
                    foregroundBeforeReminder = GetForegroundWindow();
                    testAt = clock.ElapsedMilliseconds + remaining + 450;
                    break;
                case 4:
                    Expect(mode == Mode.Done && expanded && action.Visible, "Automatic expiry and expansion");
                    Expect(GetForegroundWindow() == foregroundBeforeReminder, "Reminder must preserve foreground window");
                    action.PerformClick();
                    Expect(mode == Mode.Running && !expanded, "Restart");
                    testForeground.Bounds = Screen.PrimaryScreen.Bounds;
                    testAt = clock.ElapsedMilliseconds + 450;
                    break;
                case 5:
                    CheckFullscreen(testForeground.Handle);
                    Expect(fullscreenHidden, "Fullscreen auto-hide");
                    testForeground.Text = "奶图截图选区";
                    CheckFullscreen(testForeground.Handle);
                    Expect(!fullscreenHidden && Visible, "Naitu screenshot overlay keeps the island visible");
                    testForeground.Close();
                    testAt = clock.ElapsedMilliseconds + 450;
                    break;
                case 6:
                    CheckFullscreen(IntPtr.Zero);
                    Expect(!fullscreenHidden && Visible, "Fullscreen restore");
                    ResetClock();
                    Expect(mode == Mode.Idle && !expanded, "Reset");
                    System.IO.File.WriteAllText(testOutput, "PASS: music island navigation, portrait gradient, features menu, back, countdown, pause, resume, expiry, restart, focus, fullscreen, hit region");
                    Close();
                    break;
            }
        }
        catch (Exception error)
        {
            System.IO.File.WriteAllText(testOutput, error.ToString());
            Close();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { hints.Dispose();pageFont.Dispose();DisposeSkia(); StopPlus(); StopChatSignals(); update.Dispose(); fadedMascot.Dispose(); mascot.Dispose(); musicBackground.Dispose(); musicStandbyEyes.Dispose(); if (musicBackgroundFrame != null) musicBackgroundFrame.Dispose(); menu.Dispose(); }
        base.Dispose(disposing);
    }

    [STAThread] static void Main(string[] args)
    {
        bool testing = args.Length == 2 && args[0] == "--verify";
        bool first;
        using (var instance = new Mutex(true, testing ? "NaiwaIslandVerification" : "NaiwaIslandDesktop", out first))
        {
            if (!first) return;
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new NaiwaIsland(testing ? args[1] : null));
        }
    }
}
