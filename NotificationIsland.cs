using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

sealed partial class NaiwaIsland
{
    sealed class IslandNotice
    {
        public IntPtr SourceWindow;
        public uint SourcePid;
        public string Key, App, Sender, Preview, AppId;
        public DateTimeOffset Created;
    }

    readonly List<IslandNotice> notices = new List<IslandNotice>();
    readonly HashSet<string> dismissedNotices = new HashSet<string>(StringComparer.Ordinal);
    readonly Dictionary<Control, int> defaultControlLeft = new Dictionary<Control, int>();
    UserNotificationListener notificationListener;
    bool noticesBusy, noticePrimary, noticeExpanded;
    long nextNoticePoll;
    float noticeOtherWidth = IslandBall, noticeOtherHeight = IslandBall;
    const int NoticeCompactWidth = 224, NoticeCompactHeight = 58;
    Button noticeBall, noticeReturn, noticeDismiss, noticeClose, noticeClear;
    NoticeRow noticePeek;
    Panel noticeList;
    readonly Image noticeBackground = Image.FromStream(typeof(NaiwaIsland).Assembly.GetManifestResourceStream("notice-background.png"));
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ShowScrollBar(IntPtr window, int bar, bool show);

    bool HasNoticeSlot { get { return noticePrimary || notices.Count > 0; } }
    int NoticeInset { get { return HasNoticeSlot && !noticePrimary ? Px(noticeOtherWidth) + Px(IslandGap) : 0; } }
    int NoticeGroupWidth { get { return HasNoticeSlot ? Px(noticeOtherWidth) + Px(IslandGap) : 0; } }
    int NoticeOtherLeft { get { return noticePrimary ? Px(width) + Px(IslandGap) : 0; } }
    int NoticeOtherTop { get { return Math.Max(0, Px((41 - noticeOtherHeight) / 2)); } }
    int NoticeGroupHeight { get { return HasNoticeSlot ? NoticeOtherTop + Px(noticeOtherHeight) : 0; } }

    void RememberDefaultControls()
    {
        foreach (Control control in Controls) defaultControlLeft.Add(control, control.Left);
    }

    string DismissedNoticePath {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NaiwaIsland", "dismissed-notifications.txt"); }
    }

    void InitializeNotices()
    {
        if (testOutput == null) LoadDismissedNotices();
        noticeBall = new NoticeSwitchButton {
            Bounds = new Rectangle(0, 0, Px(27), Px(27)),
            BackColor = accent, ForeColor = background, Cursor = Cursors.Hand
        };
        noticeBall.AccessibleName = "切换到通知岛";
        noticeBall.Click += delegate { SetNoticePrimary(true); };
        Controls.Add(noticeBall);
        var clockButton = new IslandSwitchButton {
            Bounds = new Rectangle(0, 0, Px(27), Px(27)),
            BackColor = accent, ForeColor = background, Cursor = Cursors.Hand
        };
        clockButton.SetClockFace(true);
        clockButton.AccessibleName = "从通知岛切回默认岛";
        clockButton.Click += delegate { SetNoticePrimary(false); };
        Controls.Add(clockButton);
        noticeReturn = clockButton;
        noticeDismiss = MakeButton("×", 8, 7, 28, 28, delegate { DismissLatestNotice(); });
        var dismissStyle = (PillButton)noticeDismiss;
        dismissStyle.WarmPalette = true;
        noticeDismiss.BackColor = Color.FromArgb(231, 196, 103);
        noticeDismiss.ForeColor = Color.FromArgb(56, 39, 9);
        noticeDismiss.AccessibleName = "取消最近提醒";
        noticePeek = new NoticeRow {
            BackColor = noticeDismiss.BackColor, ForeColor = noticeDismiss.ForeColor,
            PreviewColor = Color.FromArgb(93, 65, 19), DrawFrame = false,
            Font = new Font("Microsoft YaHei UI", 10), Cursor = Cursors.Hand
        };
        noticePeek.Click += delegate { SetNoticeExpanded(true); };
        Controls.Add(noticePeek);
        noticeClose = MakeButton("×", 313, 7, 31, 31, delegate { SetNoticeExpanded(false); });
        noticeClose.AccessibleName = "收起通知列表";
        noticeClear = MakeButton("清空", 249, 7, 56, 31, delegate { ClearNotices(); });
        noticeClear.AccessibleName = "清空通知列表";
        noticeList = new NoticeListPanel(this) {
            BackColor = background, AutoScroll = true,
            Bounds = new Rectangle(Px(12), Px(42), Px(330), Px(217))
        };
        noticeList.VisibleChanged += delegate { if (noticeList.Visible) ShowScrollBar(noticeList.Handle, 1, false); };
        Controls.Add(noticeList);
        menu.Items.Add("通知权限", null, async delegate { await RequestNoticeAccess(); });
    }

    sealed class NoticeSwitchButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float unit = Math.Min(Width, Height) / 27f;
            e.Graphics.TranslateTransform(Width / 2f, Height / 2f);
            e.Graphics.ScaleTransform(unit, unit);
            using (var bell = new GraphicsPath())
            using (var ink = new SolidBrush(ForeColor))
            {
                bell.AddBezier(-4.5f, 0, -4.5f, -7.5f, 4.5f, -7.5f, 4.5f, 0);
                bell.AddLine(4.5f, 0, 6.3f, 3.5f);
                bell.AddLine(6.3f, 3.5f, -6.3f, 3.5f);
                bell.CloseFigure();
                e.Graphics.FillPath(ink, bell);
                e.Graphics.FillEllipse(ink, -1.6f, 4.4f, 3.2f, 2.4f);
            }
        }
    }

    bool AdvanceNoticeSlot()
    {
        float nextWidth = Ease(noticeOtherWidth, IslandBall);
        float nextHeight = Ease(noticeOtherHeight, IslandBall);
        bool changed = nextWidth != noticeOtherWidth || nextHeight != noticeOtherHeight;
        noticeOtherWidth = nextWidth;
        noticeOtherHeight = nextHeight;
        return changed;
    }

    void SetNoticePrimary(bool value)
    {
        if (noticePrimary == value || (value && notices.Count == 0)) return;
        if (value && musicPrimary) SetMusicPrimary(false);
        if (value && expanded) SetExpanded(false);
        if (notices.Count > 0)
        {
            float formerWidth = width, formerHeight = height;
            width = noticeOtherWidth;
            height = noticeOtherHeight;
            noticeOtherWidth = formerWidth;
            noticeOtherHeight = formerHeight;
        }
        else
        {
            noticeOtherWidth = noticeOtherHeight = IslandBall;
        }
        noticePrimary = value;
        noticeExpanded = false;
        ApplyGeometry();
        SyncControls();
        Invalidate(true);
    }

    void SetNoticeExpanded(bool value)
    {
        noticeExpanded = value;
        if (value) UpdateNoticeList();
        SyncControls();
        Invalidate(true);
    }

    bool HandleNoticeClick(int x)
    {
        if (!noticePrimary)
        {
            if (HasNoticeSlot && x < NoticeInset) { SetNoticePrimary(true); return true; }
            return false;
        }
        if (ShowMusicSwitch && x >= SecondaryPixelLeft) { SetMusicPrimary(true); return true; }
        if (x >= NoticeOtherLeft) { SetNoticePrimary(false); return true; }
        SetNoticeExpanded(!noticeExpanded);
        return true;
    }

    void SyncNoticeControls()
    {
        foreach (var control in defaultControlLeft)
            if(page==null||(control.Key!=close&&control.Key!=back))control.Key.Left = control.Value + NoticeInset + (AgendaHome && control.Key!=agenda ? Px(Math.Max(0,width-354)) : 0);
        var ballPosition = new Point(NoticeOtherLeft + (Px(noticeOtherWidth) - Px(IslandBall)) / 2,
            NoticeOtherTop + (Px(noticeOtherHeight) - Px(IslandBall)) / 2);
        noticeBall.Location = noticeReturn.Location = ballPosition;
        noticeBall.Visible = HasNoticeSlot && !noticePrimary;
        noticeReturn.Visible = noticePrimary;
        bool compact = noticePrimary && !noticeExpanded && width >= 145 && height >= 48 && notices.Count > 0;
        noticeDismiss.Top = Px((height - 28) / 2);
        noticeDismiss.Visible = noticePeek.Visible = compact;
        if (compact)
        {
            var latest = notices[0];
            noticePeek.Bounds = new Rectangle(Px(43), Px(5), Px(width - 58), Px(height - 10));
            string title = latest.Sender.Length > 0 ? latest.App + " · " + latest.Sender : latest.App;
            noticePeek.SetText(title, latest.Preview);
            noticePeek.AccessibleName = "展开通知列表：" + noticePeek.Sender +
                (noticePeek.Preview.Length > 0 ? "，" + noticePeek.Preview : "");
        }
        noticeClose.Visible = noticeClear.Visible = noticeList.Visible = noticePrimary && noticeExpanded && width >= 345 && height >= 238;
    }

    void UnionNoticeSlot(Region shape)
    {
        if (!HasNoticeSlot) return;
        int w = Px(noticeOtherWidth), h = Px(noticeOtherHeight);
        using (var path = Rounded(w, h, Math.Min(Px(23), h / 2f)))
        using (var offset = new Matrix())
        {
            offset.Translate(NoticeOtherLeft, NoticeOtherTop);
            path.Transform(offset);
            shape.Union(path);
        }
    }

    void PaintNoticeSlot(Graphics g)
    {
        if (!HasNoticeSlot) return;
        using (var brush = new SolidBrush(accent))
            g.FillRectangle(brush, NoticeOtherLeft, NoticeOtherTop, Px(noticeOtherWidth), Px(noticeOtherHeight));
    }

    float NoticeEyeAspect { get { return standbyEyes.Width * .40f / standbyEyes.Height; } }

    void PaintNotices(Graphics g)
    {
        var skin = noticeExpanded ? background : Color.FromArgb(231, 196, 103);
        var ink = noticeExpanded ? foreground : Color.FromArgb(56, 39, 9);
        if (noticeExpanded) PaintExpandedNoticeBackground(g);
        else using (var fill = new SolidBrush(skin))
            g.FillRectangle(fill, 0, 0, width, height);
        if (!noticeExpanded && width >= NoticeCompactWidth - 8)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var eye = new RectangleF(standbyEyes.Width * .21f, 0,
                standbyEyes.Width * .40f, standbyEyes.Height);
            float eyeWidth = height * NoticeEyeAspect;
            using (var attributes = new System.Drawing.Imaging.ImageAttributes())
            {
                attributes.SetColorKey(Color.FromArgb(193, 193, 179), Color.White);
                g.DrawImage(standbyEyes, Rectangle.Round(new RectangleF(width - eyeWidth, 0, eyeWidth, height)),
                    eye.X, eye.Y, eye.Width, eye.Height, GraphicsUnit.Pixel, attributes);
            }
        }
        using (var outline = Rounded(width - 1, height - 1, Math.Min(23, (height - 1) / 2)))
        using (var pen = new Pen(Color.FromArgb(135, 106, 61)))
            g.DrawPath(pen, outline);

        if (!noticeExpanded || width < 145) return;
        string text = "通知 · " + notices.Count + " 条新消息";
        const float left = 15;
        using (var font = new Font("Microsoft YaHei UI", 15, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(ink))
        using (var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString(text, font, brush, new RectangleF(left, 11, Math.Max(1, width - left - 12), 26), format);
    }

    sealed class NoticeListPanel : Panel
    {
        readonly NaiwaIsland island;

        public NoticeListPanel(NaiwaIsland island)
        {
            this.island = island;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var state = e.Graphics.Save();
            e.Graphics.TranslateTransform(island.PrimaryPixelLeft - Left, -Top);
            e.Graphics.ScaleTransform(island.scale, island.scale);
            island.PaintExpandedNoticeBackground(e.Graphics);
            e.Graphics.Restore(state);
        }
    }

    void PaintExpandedNoticeBackground(Graphics g)
    {
        using (var fill = new SolidBrush(background)) g.FillRectangle(fill, 0, 0, width, height);
        float imageHeight = height * 1.03f;
        float imageWidth = imageHeight * noticeBackground.Width / noticeBackground.Height;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using (var opacity = new System.Drawing.Imaging.ImageAttributes())
        {
            opacity.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = .62f });
            g.DrawImage(noticeBackground, Rectangle.Round(new RectangleF(width - imageWidth - 6, 6, imageWidth, imageHeight)),
                0, 0, noticeBackground.Width, noticeBackground.Height, GraphicsUnit.Pixel, opacity);
        }
        var fade = new RectangleF(0, height * .73f, width, height * .27f);
        using (var shade = new LinearGradientBrush(fade, Color.FromArgb(0, background), background, LinearGradientMode.Vertical))
            g.FillRectangle(shade, fade);
    }

    void DismissLatestNotice()
    {
        if (notices.Count > 0) MarkNoticeRead(notices[0]);
    }

    void ClearNotices()
    {
        dismissedNotices.UnionWith(notices.Where(item => !signalNotices.Any(signal => signal.Key == item.Key))
            .Select(item => item.Key));
        signalNotices.Clear();
        if (testOutput == null) SaveDismissedNotices();
        ReplaceNotices(new List<IslandNotice>());
    }

    void MarkNoticeRead(IslandNotice notice)
    {
        if (signalNotices.RemoveAll(item => item.Key == notice.Key) == 0)
        {
            if (!dismissedNotices.Add(notice.Key)) return;
            if (testOutput == null) SaveDismissedNotices();
        }
        ReplaceNotices(notices.Where(item => item.Key != notice.Key).ToList());
    }

    void ReplaceNotices(List<IslandNotice> current)
    {
        if (current.Count == notices.Count && current.Zip(notices, (next, previous) =>
            next.Key == previous.Key && next.Sender == previous.Sender && next.Preview == previous.Preview).All(same => same))
            return;
        bool hadSlot = HasNoticeSlot;
        bool wasPrimary = noticePrimary;
        notices.Clear();
        notices.AddRange(current);
        if (notices.Count == 0 && noticePrimary) SetNoticePrimary(false);
        if (noticeExpanded) UpdateNoticeList();
        if (wasPrimary == noticePrimary && hadSlot != HasNoticeSlot) ApplyGeometry();
        SyncControls();
        Invalidate(true);
    }
    void UpdateNoticeList()
    {
        bool freeze = noticeList.IsHandleCreated && noticeList.Visible;
        if(freeze) Redraw(noticeList.Handle,11,IntPtr.Zero,IntPtr.Zero);
        int scroll = -noticeList.AutoScrollPosition.Y;
        noticeList.SuspendLayout();
        try
        {
            while (noticeList.Controls.Count > 0) noticeList.Controls[0].Dispose();
            noticeList.AutoScrollPosition = Point.Empty;
            int y = 0;
            foreach (string app in new[] { "微信", "QQ", "GPT" })
            {
                var items = notices.Where(item => item.App == app).ToList();
                if (items.Count == 0) continue;
                var heading = new Label {
                    Text = app + " · " + items.Count + " 条", BackColor=Color.Transparent,
                    Bounds = new Rectangle(Px(9), Px(y), Px(295), Px(21)), ForeColor = accent,
                    Font = new Font("Microsoft YaHei UI", 9, FontStyle.Bold)
                };
                noticeList.Controls.Add(heading);
                y += 23;
                foreach (IslandNotice item in items)
                {
                    var row = new NoticeRow {
                        Bounds = new Rectangle(Px(6), Px(y), Px(263), Px(43)),
                        BackColor = background, ForeColor = foreground, Cursor = Cursors.Hand,
                        Sender = item.Sender.Length > 0 ? item.Sender : app, Preview = item.Preview,
                        AccessibleName = app + (item.Sender.Length > 0 ? "：" + item.Sender : "") +
                            (item.Preview.Length > 0 ? "，" + item.Preview : ""),
                        Font = new Font("Microsoft YaHei UI", 9)
                    };
                    row.Click += delegate { OpenNoticeApp(item); };
                    noticeList.Controls.Add(row);
                    var markRead = MakeButton("×", 276, y + 6, 31, 31,
                        delegate { MarkNoticeRead(item); }, noticeList);
                    markRead.AccessibleName = "标为已读：" + app + (item.Sender.Length > 0 ? " · " + item.Sender : "");
                    y += 48;
                }
                y += 4;
            }
            noticeList.AutoScrollMinSize = new Size(0, Px(y));
            noticeList.AutoScrollPosition = new Point(0, scroll);
        }
        finally {
            noticeList.ResumeLayout();
            if(freeze) {Redraw(noticeList.Handle,11,new IntPtr(1),IntPtr.Zero);noticeList.Invalidate(true);}
            if (noticeList.IsHandleCreated) ShowScrollBar(noticeList.Handle, 1, false);
        }
    }

    sealed class NoticeRow : Button
    {
        public NoticeRow() { DoubleBuffered = true; }

        public string Sender, Preview;
        public Color PreviewColor = Ink.Sub;
        public bool DrawFrame = true;
        bool over;

        public void SetText(string sender, string preview)
        {
            if (Sender == sender && Preview == preview) return;
            Sender = sender;
            Preview = preview;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var island = Parent as NaiwaIsland;
            if (!DrawFrame && island != null)
            {
                var state = e.Graphics.Save();
                e.Graphics.TranslateTransform(island.PrimaryPixelLeft - Left, -Top);
                e.Graphics.ScaleTransform(island.scale, island.scale);
                island.PaintNotices(e.Graphics);
                e.Graphics.Restore(state);
            }
            else if (DrawFrame && Parent is Panel && FindForm() is NaiwaIsland)
            {
                island = (NaiwaIsland)FindForm();
                var state = e.Graphics.Save();
                e.Graphics.TranslateTransform(island.PrimaryPixelLeft - Parent.Left - Left, -Parent.Top - Top);
                e.Graphics.ScaleTransform(island.scale, island.scale);
                island.PaintExpandedNoticeBackground(e.Graphics);
                e.Graphics.Restore(state);
            }
            else e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (DrawFrame)
            using (var path = Rounded(Width - 2, Height - 2, (Height - 2) / 2f))
            using (var fill = new SolidBrush(over ? Color.FromArgb(230, Ink.Lift) : Color.FromArgb(225, Ink.Paper)))
            using (var border = new Pen(Focused ? Ink.Gold : Ink.Rule))
            {
                e.Graphics.TranslateTransform(1, 1);
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
                e.Graphics.ResetTransform();
            }
            const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            int inset = DrawFrame ? Height / 4 : 2;
            int half = Height / 2;
            bool hasPreview = !String.IsNullOrEmpty(Preview);
            using (var bold = new Font(Font, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, Sender, bold,
                    new Rectangle(inset, 2, Width - inset * 2, (hasPreview ? half : Height) - 2), ForeColor, flags);
            if (hasPreview)
                TextRenderer.DrawText(e.Graphics, Preview, Font,
                    new Rectangle(inset, half, Width - inset * 2, half - 3), PreviewColor, flags);
        }
    }

    async void PollNotices(long now)
    {
        if (noticesBusy || now < nextNoticePoll) return;
        lastQuery=now;
        nextNoticePoll = now + (watching ? 15000 : 1800);
        noticesBusy = true;
        try
        {
            if (notificationListener == null) notificationListener = UserNotificationListener.Current;
            if (notificationListener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed)
            {
                if (++emptyReads >= 2) SetToastNotices(new List<IslandNotice>());
                nextNoticePoll = now + 4000;
                return;
            }
            var toasts = await ReadMedia(notificationListener.GetNotificationsAsync(NotificationKinds.Toast));
            if (IsDisposed) return;
            var current = new List<IslandNotice>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var toast in toasts)
            {
                try
                {
                    var info = toast.AppInfo;
                    string id = info.AppUserModelId ?? "";
                    string name = info.DisplayInfo.DisplayName ?? "";
                    string app = MatchNoticeApp(name, id);
                    if (app == null) continue;
                    string key;
                    using (var digest = SHA256.Create())
                        key = Convert.ToBase64String(digest.ComputeHash(Encoding.UTF8.GetBytes(
                            id + "|" + toast.Id + "|" + toast.CreationTime.UtcTicks)));
                    if(!seen.Add(key))continue;
                    if (dismissedNotices.Contains(key)) continue;
                    var binding = toast.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                    if (binding == null) continue;
                    var lines = binding.GetTextElements().Select(line => (line.Text ?? "").Trim())
                        .Where(line => line.Length != 0).ToArray();
                    if (lines.Length == 0) continue;
                    string sender, preview;
                    if (app == "QQ") ReadQqToast(lines, name, out sender, out preview);
                    else ReadNoticeMessage(lines, name, out sender, out preview);
                    if (preview.Length == 0) continue;
                    current.Add(new IslandNotice {
                        Key = key, App = app, AppId = id, Created = toast.CreationTime,
                        Sender = sender,
                        Preview = preview
                    });
                }
                catch (System.Runtime.InteropServices.COMException) { }
            }
            if (current.Count<toastNotices.Count && ++emptyReads<2) {nextNoticePoll=now+900;return;}
            emptyReads=0;
            if (dismissedNotices.RemoveWhere(key => !seen.Contains(key)) > 0) SaveDismissedNotices();
            SetToastNotices(current);
        }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine(error.Message);
            nextNoticePoll = now + 5000;
        }
        finally { noticesBusy = false; }
    }

    static void ReadNoticeMessage(string[] lines, string sourceName, out string sender, out string preview)
    {
        sender = "";
        preview = "";
        if (lines.Length == 0) return;

        var title = lines[0].Split(new[] { ": ", "：" }, 2, StringSplitOptions.None);
        if (lines.Length > 1 || title.Length > 1)
        {
            sender = title[0].Trim();
            if (String.Equals(sender, sourceName, StringComparison.OrdinalIgnoreCase)) sender = "";
        }
        preview = lines.Length > 1 ? String.Join(" ", lines.Skip(1)) :
            title.Length > 1 ? title[1].Trim() : lines[0];
        if (lines.Length == 1 && title.Length == 1 &&
            String.Equals(preview, sourceName, StringComparison.OrdinalIgnoreCase)) preview = "";
    }
    static void ReadQqToast(string[] lines, string sourceName, out string sender, out string preview)
    {
        // QQ NT can include an app label before the actual title and message lines.
        if (lines.Length > 1 &&
            (String.Equals(lines[0], sourceName, StringComparison.OrdinalIgnoreCase) ||
             String.Equals(lines[0], "QQ", StringComparison.OrdinalIgnoreCase)))
            lines = lines.Skip(1).ToArray();

        if (lines.Length >= 2)
        {
            int colon = lines[1].IndexOfAny(new[] { ':', '：' });
            if (colon > 0 && colon < lines[1].Length - 1)
            {
                string prefix = lines[1].Substring(0, colon).Trim();
                string text = lines[1].Substring(colon + 1).Trim();
                if (prefix.Length <= 48 && !prefix.All(Char.IsDigit) && !text.StartsWith("//", StringComparison.Ordinal))
                {
                    sender = prefix;
                    preview = String.Join(" ", new[] { text }.Concat(lines.Skip(2)));
                    return;
                }
            }
            if (lines.Length >= 3)
            {
                sender = lines[1];
                preview = String.Join(" ", lines.Skip(2));
                return;
            }
        }
        ReadNoticeMessage(lines, sourceName, out sender, out preview);
    }
    void LoadDismissedNotices()
    {
        try
        {
            if (File.Exists(DismissedNoticePath))
                dismissedNotices.UnionWith(File.ReadLines(DismissedNoticePath).Where(line => line.Length == 44));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void SaveDismissedNotices()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DismissedNoticePath));
            File.WriteAllLines(DismissedNoticePath, dismissedNotices);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static string MatchNoticeApp(string name, string id)
    {
        string identity = id.ToLowerInvariant();
        if (name == "微信" || name.Equals("WeChat", StringComparison.OrdinalIgnoreCase) ||
            identity.Contains("weixin") || identity.Contains("wechat")) return "微信";
        if (name.Equals("QQ", StringComparison.OrdinalIgnoreCase) || name == "腾讯QQ" ||
            identity == "qq" || identity == "tencent.qq" || identity == "qq.exe" ||
            identity.EndsWith("\\qq.exe", StringComparison.Ordinal)) return "QQ";
        if (name.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase) || name.Equals("Codex", StringComparison.OrdinalIgnoreCase) ||
            identity.StartsWith("openai.chatgpt", StringComparison.Ordinal) || identity.StartsWith("openai.codex", StringComparison.Ordinal) ||
            identity == "com.openai.codex") return "GPT";
        return null;
    }

    async System.Threading.Tasks.Task RequestNoticeAccess()
    {
        try
        {
            if (notificationListener == null) notificationListener = UserNotificationListener.Current;
            if (notificationListener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed)
            {
                var request = notificationListener.RequestAccessAsync();
                while (request.Status == Windows.Foundation.AsyncStatus.Started)
                    await System.Threading.Tasks.Task.Delay(100);
                var result = request.GetResults();
                if (result != UserNotificationListenerAccessStatus.Allowed)
                    MessageBox.Show(this, "请在 Windows 的通知访问权限中允许奶娃灵动岛读取通知。", Text);
            }
            nextNoticePoll = 0;
        }
        catch (Exception) { MessageBox.Show(this, "Windows 暂时无法提供通知访问权限。", Text); }
    }

    async void OpenNoticeApp(IslandNotice item)
    {
        try
        {
            if (TryOriginalWindow(item)) return;
            if (item.App == "QQ")
            {
                await OpenQqNotification();
                return;
            }
            string[] processes = item.App == "微信" ? new[] { "Weixin", "WeChat" } : new[] { "ChatGPT", "Codex" };
            foreach (string name in processes)
            {
                var running = System.Diagnostics.Process.GetProcessesByName(name);
                try
                {
                    foreach (var process in running)
                    {
                        if (process.MainWindowHandle == IntPtr.Zero) continue;
                        ShowWindow(process.MainWindowHandle, 9);
                        if (SetForegroundWindow(process.MainWindowHandle)) return;
                    }
                }
                finally { foreach (var process in running) process.Dispose(); }
            }
            if (String.IsNullOrEmpty(item.AppId))
            {
                if (item.App == "微信") OpenRunningWeChat();
                return;
            }
            if (item.AppId.IndexOfAny(new[] { (char)34, (char)13, (char)10 }) >= 0) return;
            var launch = new System.Diagnostics.ProcessStartInfo("explorer.exe",
                (char)34 + @"shell:AppsFolder\" + item.AppId + (char)34);
            System.Diagnostics.Process.Start(launch);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, "暂时无法打开 " + item.App + "。", Text);
        }
    }
}
