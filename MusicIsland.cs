using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Point = System.Drawing.Point;

sealed partial class NaiwaIsland
{
    Bitmap musicBackgroundFrame;
    readonly Image musicStandbyEyes = Image.FromStream(typeof(NaiwaIsland).Assembly.GetManifestResourceStream("music-standby-eyes.png"));
    float renderedMusicWidth, renderedMusicHeight;
    readonly Image musicBackground = Image.FromStream(typeof(NaiwaIsland).Assembly.GetManifestResourceStream("music-background.png"));
    Button lyricEntry,switchIsland, musicPrevious, musicToggle, musicNext, musicClose, musicDirectory;
    bool musicPrimary, musicExpanded, mediaBusy;
    long nextMediaPoll;
    string song = "暂无媒体播放", artist = "";
    string mediaMessage = "";
    bool mediaAvailable, mediaPlaying, canPrevious, canNext, canToggle;
    string playerId = "";

    GlobalSystemMediaTransportControlsSessionManager mediaManager;

    const float IslandGap = 9;
    const float IslandBall = 27;
    float secondaryWidth = IslandBall, secondaryHeight = IslandBall;

    int PrimaryPixelLeft { get { return noticePrimary ? 0 : NoticeInset + (musicPrimary ? Px(secondaryWidth) + Px(IslandGap) : 0); } }
    int SecondaryPixelLeft { get { return noticePrimary ? NoticeOtherLeft + Px(noticeOtherWidth) + Px(IslandGap) :
        NoticeInset + (musicPrimary ? 0 : Px(width) + Px(IslandGap)); } }
    int SecondaryPixelTop { get { return Math.Max(0, Px((41 - secondaryHeight) / 2)); } }

    bool ShowMusicSwitch { get { return musicPrimary || (!expanded && mediaAvailable); } }

    void InitializeMusic()
    {
        switchIsland = new IslandSwitchButton {
            Bounds = new Rectangle(0, Px(7), Px(27), Px(27)),
            BackColor = accent, ForeColor = background, Cursor = Cursors.Hand
        };
        switchIsland.Click += delegate { SetMusicPrimary(!musicPrimary); };
        Controls.Add(switchIsland);
        musicPrevious = MakeButton("上一首", 15, 94, 102, 32, async delegate { await SendMedia("previous"); });
        musicToggle = MakeButton("播放", 125, 94, 102, 32, async delegate { await SendMedia("toggle"); });
        musicNext = MakeButton("下一首", 235, 94, 102, 32, async delegate { await SendMedia("next"); });
        musicDirectory = MakeButton("目录 · 打开播放器", 15, 136, 280, 29, delegate { OpenPlayer(); });
        lyricEntry=MakeButton("",304,135,31,31,delegate{ImportLyrics();});
        ((PillButton)lyricEntry).Glyph=ToolIcon.Lyrics;
        lyricEntry.AccessibleName="导入同步歌词";hints.SetToolTip(lyricEntry,"导入当前歌曲的 LRC 歌词");
        musicClose = MakeButton("×", 313, 7, 31, 31, delegate { SetMusicExpanded(false); });
        musicClose.AccessibleName = "收起音乐控制";
        hints.SetToolTip(musicPrevious,"上一首");hints.SetToolTip(musicNext,"下一首");hints.SetToolTip(musicToggle,"播放 / 暂停");
        foreach (var button in new[] { musicPrevious, musicToggle, musicNext, musicDirectory, lyricEntry, musicClose })
            ((PillButton)button).OutlineOnly = true;
    }

    void SetMusicPrimary(bool value)
    {
        if (value && noticePrimary) SetNoticePrimary(false);
        if (musicPrimary != value && mediaAvailable)
        {
            float formerWidth = width, formerHeight = height;
            width = secondaryWidth;
            height = secondaryHeight;
            secondaryWidth = formerWidth;
            secondaryHeight = formerHeight;
        }
        else if (musicPrimary != value)
        {
            secondaryWidth = secondaryHeight = IslandBall;
        }
        musicPrimary = value;
        musicExpanded = false;
        if (musicBackgroundFrame != null) { musicBackgroundFrame.Dispose(); musicBackgroundFrame = null; }
        nextMediaPoll = 0;
        ApplyGeometry();
        SyncControls();
        Invalidate();
    }

    void SetMusicExpanded(bool value)
    {
        musicExpanded = value;
        if (musicBackgroundFrame != null) { musicBackgroundFrame.Dispose(); musicBackgroundFrame = null; }
        SyncControls();
        Invalidate();
    }

    void SyncMusicControls()
    {
        switchIsland.Location = new Point(SecondaryPixelLeft + (Px(secondaryWidth) - Px(IslandBall)) / 2,
            SecondaryPixelTop + (Px(secondaryHeight) - Px(IslandBall)) / 2);
        int origin = PrimaryPixelLeft;
        musicPrevious.Left = origin + Px(15);
        musicToggle.Left = origin + Px(125);
        musicNext.Left = origin + Px(235);
        musicDirectory.Left = origin + Px(15);
        lyricEntry.Left=origin+Px(304);
        musicClose.Left = origin + Px(313);
        switchIsland.Visible = ShowMusicSwitch;
        ((IslandSwitchButton)switchIsland).SetClockFace(musicPrimary);
        switchIsland.AccessibleName = musicPrimary ? "切回默认灵动岛" : "切换到音乐岛";
        bool panel = musicPrimary && musicExpanded && width >= 347 && height >= 170;
        musicPrevious.Enabled = canPrevious;
        musicToggle.Enabled = canToggle;
        musicNext.Enabled = canNext;
        musicDirectory.Enabled = playerId.Length > 0;
        musicClose.Visible = musicPrevious.Visible = musicToggle.Visible = musicNext.Visible = musicDirectory.Visible = lyricEntry.Visible = panel;
        musicToggle.Text = mediaPlaying ? "暂停" : "播放";
    }

    sealed class IslandSwitchButton : Button
    {
        bool clockFace;

        public void SetClockFace(bool value)
        {
            if (clockFace == value) return;
            clockFace = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float unit = Math.Min(Width, Height) / 27f;
            e.Graphics.ScaleTransform(unit, unit);
            using (var ink = new SolidBrush(ForeColor))
            using (var line = new Pen(ForeColor, 1.65f))
            {
                line.StartCap = line.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                if (clockFace)
                {
                    e.Graphics.DrawEllipse(line, 7.5f, 7.5f, 12, 12);
                    e.Graphics.DrawLines(line, new[] { new PointF(13.5f, 10),
                        new PointF(13.5f, 13.5f), new PointF(16, 15) });
                }
                else
                {
                    e.Graphics.FillEllipse(ink, 6.5f, 15.5f, 5.5f, 4);
                    e.Graphics.FillEllipse(ink, 14.5f, 13.8f, 5.5f, 4);
                    e.Graphics.DrawLine(line, 11.3f, 17, 11.3f, 9.5f);
                    e.Graphics.DrawLine(line, 19.3f, 15.5f, 19.3f, 7.8f);
                    e.Graphics.DrawLine(line, 11.3f, 9.5f, 19.3f, 7.8f);
                }
            }
        }
    }

    RectangleF QuickActionBounds(bool right)
    {
        return new RectangleF(right ? width - 40 : 9, 7, 31, 30);
    }

    string CompactActionAt(Point point)
    {
        if (musicExpanded) return null;
        float x = (point.X - PrimaryPixelLeft) / scale, y = point.Y / scale;
        if (QuickActionBounds(false).Contains(x, y)) return "next";
        if (QuickActionBounds(true).Contains(x, y)) return "toggle";
        return null;
    }

    void PaintQuickAction(Graphics g, bool right)
    {
        var bounds = QuickActionBounds(right);
        bool enabled = right ? canToggle : canNext;
        var color = Color.FromArgb(enabled ? 255 : 145, 116, 68, 0);
        float x = bounds.Left + bounds.Width / 2;
        float y = bounds.Top + bounds.Height / 2;
        using (var brush = new SolidBrush(color))
        {
            if (right && mediaPlaying)
            {
                g.FillRectangle(brush, x - 5.5f, y - 6.5f, 3.5f, 13);
                g.FillRectangle(brush, x + 2, y - 6.5f, 3.5f, 13);
                return;
            }
            float left = x - (right ? 4 : 6);
            g.FillPolygon(brush, new[] {
                new PointF(left, y - 6.5f), new PointF(left + 10, y), new PointF(left, y + 6.5f)
            });
            if (!right) g.FillRectangle(brush, left + 10.5f, y - 6.5f, 2.5f, 13);
        }
    }

    void OpenPlayer()
    {
        if (playerId.Length == 0) return;
        try
        {
            var running = System.Diagnostics.Process.GetProcessesByName("QQMusic");
            try
            {
                if (activeSession!=null && KeepMusic()) return;
            activeSession=null; canSeek=false;trackLength=0;
            if (playerId == "Tencent.QQMusic")
                {
                    foreach (var process in running)
                    {
                        if (process.MainWindowHandle == IntPtr.Zero) continue;
                        ShowWindow(process.MainWindowHandle, 9);
                        SetForegroundWindow(process.MainWindowHandle);
                        return;
                    }
                }
            }
            finally { foreach (var process in running) process.Dispose(); }

            var start = new System.Diagnostics.ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + playerId);
            System.Diagnostics.Process.Start(start);
        }
        catch (Exception) { mediaMessage = "无法打开当前播放器"; }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);
    float MusicBackgroundLight { get { return Math.Max(0, Math.Min(1, (181 - height) / 137)); } }

    void PaintMusicBackground(Graphics g)
    {
        float light = MusicBackgroundLight;
        Color skin = Color.FromArgb((int)(25 + 206 * light), (int)(23 + 173 * light), (int)(20 + 83 * light));
        using (var brush = new SolidBrush(skin)) g.FillRectangle(brush, 0, 0, width, height);
        if (musicExpanded && width > 145 && height > 50)
        {
            const float left = 104;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(musicBackground, left, -5, width - left, height + 34);
            var fade = new RectangleF(left, height * .74f, width - left, height * .26f);
            using (var shade = new System.Drawing.Drawing2D.LinearGradientBrush(fade,
                Color.FromArgb(0, skin), skin, System.Drawing.Drawing2D.LinearGradientMode.Vertical))
                g.FillRectangle(shade, fade);
        }
    }

    void PaintSharedMusicBackground(Graphics g, int x, int y)
    {
        // The panel and its child controls blit the same physical pixels at every DPI.
        if (musicBackgroundFrame == null || renderedMusicWidth != width || renderedMusicHeight != height)
        {
            if (musicBackgroundFrame != null) musicBackgroundFrame.Dispose();
            musicBackgroundFrame = new Bitmap(Px(width), Px(height));
            renderedMusicWidth = width;
            renderedMusicHeight = height;
            using (var graphics = Graphics.FromImage(musicBackgroundFrame))
            {
                graphics.ScaleTransform(scale, scale);
                PaintMusicBackground(graphics);
            }
        }
        g.DrawImageUnscaled(musicBackgroundFrame, x, y);
    }

    void PaintMusic(Graphics g)
    {
        float light = MusicBackgroundLight;
        Color ink = light > .48f ? Color.FromArgb(56, 39, 9) : foreground;
        PaintMusicBackground(g);
        if (!musicExpanded)
        {
            g.DrawImage(musicStandbyEyes, 0, 0, width, height);
            PaintQuickAction(g, false);
            PaintQuickAction(g, true);
        }
        using (var outline = Rounded(width - 1, height - 1, Math.Min(23, (height - 1) / 2)))
        using (var pen = new Pen(Color.FromArgb(105, 86, 59)))
            g.DrawPath(pen, outline);
        using (var brush = new SolidBrush(light > .48f ? Color.FromArgb(143, 82, 3) : accent))
        {
            for (int bar = 0; bar < 3; bar++)
            {
                float length = mediaPlaying ? (float)(8 + 5 * Math.Sin(clock.ElapsedMilliseconds / 90.0 + bar * 1.6)) : 4;
                g.FillRectangle(brush, 48 + bar * 4, 22 - length / 2, 2, length);
            }
        }
        using (var font = new Font("Microsoft YaHei UI",14,musicExpanded?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(ink))
        using (var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString(!musicExpanded && lyricsOn && CurrentLine().Length>0 ? CurrentLine() : song, font, brush, new RectangleF(65, 12, Math.Max(30, width - (musicExpanded ? 119 : 130)), 25), format);
        if (musicExpanded && height > 145)
        {
            string detail = mediaMessage.Length > 0 ? mediaMessage : artist;
            PaintTimeline(g,detail,ink);
        }
    }

    static async Task<T> ReadMedia<T>(IAsyncOperation<T> operation)
    {
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (operation.Status == AsyncStatus.Started)
        {
            if (timeout.ElapsedMilliseconds > 2500) throw new TimeoutException();
            await Task.Delay(30);
        }
        return operation.GetResults();
    }

    async void PollMusic(long now)
    {
        if (seeking || mediaBusy || now < nextMediaPoll) return;
        nextMediaPoll = now + (musicPrimary ? 850 : mediaAvailable ? 1600 : 2500);
        mediaBusy = true;
        bool switchWasVisible = ShowMusicSwitch;
        try { await RefreshMusic(); }
        catch (Exception) { mediaManager=null; if (!KeepMusic()) ClearMusic("无法读取 Windows 媒体会话"); }
        finally
        {
            mediaBusy = false;
            if (!IsDisposed)
            {
                if (musicPrimary && !mediaAvailable) SetMusicPrimary(false);
                else if (switchWasVisible != ShowMusicSwitch) ApplyGeometry();
                SyncMusicControls();
                if (musicPrimary) Invalidate();
            }
        }
    }

    void ClearMusic(string message)
    {
        activeSession=null;trackLength=0;canSeek=false;mediaAvailable = false;
        song = "暂无媒体播放";
        artist = "";
        mediaMessage = message;
        mediaPlaying = canPrevious = canNext = canToggle = false;
    }

    static bool IsQqMusicRunning()
    {
        var running = System.Diagnostics.Process.GetProcessesByName("QQMusic");
        try { return running.Length > 0; }
        finally { foreach (var process in running) process.Dispose(); }
    }

    async Task RefreshMusic()
    {
        if (mediaManager == null)
            mediaManager = await ReadMedia(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
        var session = PickAudio();
        if (session == null || session.GetPlaybackInfo().PlaybackType == MediaPlaybackType.Video)
        {
            if (playerId == "Tencent.QQMusic" && IsQqMusicRunning())
            {
                mediaAvailable = true;
                mediaPlaying = canPrevious = canNext = canToggle = false;
                mediaMessage = "QQ 音乐仍在后台";
                return;
            }
            ClearMusic("请在音乐软件里开始播放");
            playerId = "";
            return;
        }
        var info = session.GetPlaybackInfo();
        var properties = await ReadMedia(session.TryGetMediaPropertiesAsync());
        if ((properties==null || string.IsNullOrWhiteSpace(properties.Title)) && KeepMusic()) return;
        if(IsDisposed)return;
        mediaAvailable = true;
        gapSince=-1;
        activeSession=session;
        song = properties == null || String.IsNullOrWhiteSpace(properties.Title) ? "当前媒体" : properties.Title;
        artist = properties == null ? "" : properties.Artist ?? "";
        playerId = session.SourceAppUserModelId ?? "";
        mediaPlaying = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing &&
            info.PlaybackType != MediaPlaybackType.Video;
        canPrevious = info.Controls.IsPreviousEnabled;
        canNext = info.Controls.IsNextEnabled;
        canToggle = info.Controls.IsPlayPauseToggleEnabled ||
            (mediaPlaying ? info.Controls.IsPauseEnabled : info.Controls.IsPlayEnabled);
        mediaMessage = "";
        UpdateTimeline(session,info);
        LoadLyrics();
    }

    async Task SendMedia(string command)
    {
        if (mediaBusy || mediaManager == null || seeking) return;
        mediaBusy = true;
        try
        {
            var session = activeSession;
            if (session == null) return;
            bool accepted;
            switch (command)
            {
                case "next": accepted = await ReadMedia(session.TrySkipNextAsync()); break;
                case "previous": accepted = await ReadMedia(session.TrySkipPreviousAsync()); break;
                case "toggle":
                    var info = session.GetPlaybackInfo();
                    accepted = info.Controls.IsPlayPauseToggleEnabled
                        ? await ReadMedia(session.TryTogglePlayPauseAsync())
                        : await ReadMedia(info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                            ? session.TryPauseAsync() : session.TryPlayAsync());
                    break;
                default: return;
            }
            await RefreshMusic();
            if (!accepted) mediaMessage = "播放器未接受这项操作";
        }
        catch (Exception) { mediaMessage = "无法控制当前播放器"; }
        finally { mediaBusy = false; if (!IsDisposed) SyncMusicControls(); }
    }
}
