using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed partial class NaiwaIsland
{
    const int ShellFlash = 0x8006;
    readonly List<IslandNotice> signalNotices = new List<IslandNotice>();
    List<IslandNotice> toastNotices = new List<IslandNotice>();
    readonly Dictionary<string, DateTimeOffset> lastChatSignal = new Dictionary<string, DateTimeOffset>();
    CancellationTokenSource chatMonitor;
    uint shellHookMessage;
    bool shellHookRegistered;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (testOutput != null) return;
        StartPlus();
        shellHookMessage = RegisterWindowMessage("SHELLHOOK");
        shellHookRegistered = shellHookMessage != 0 && RegisterShellHookWindow(Handle);
        chatMonitor = new CancellationTokenSource();
        var cancellation = chatMonitor.Token;
        Task.Run(() => WatchChatAudio(cancellation));
    }

    protected override void WndProc(ref Message message)
    {
        if (shellHookRegistered && message.Msg == shellHookMessage && message.WParam.ToInt64() == ShellFlash)
        {
            string app = ChatAppFromWindow(message.LParam);
            if (app != null && app != ChatAppFromWindow(GetForegroundWindow())) { ReceiveChatSignal(app, message.LParam); WakeNotices(); }
        }
        if (message.Msg == 0x31D && clipOn) CaptureClip();
        base.WndProc(ref message);
    }

    void StopChatSignals()
    {
        if (shellHookRegistered && IsHandleCreated) DeregisterShellHookWindow(Handle);
        shellHookRegistered = false;
        if (chatMonitor == null) return;
        chatMonitor.Cancel();
        chatMonitor.Dispose();
        chatMonitor = null;
    }

    sealed class ChatPulse
    {
        long first = -1, last;

        public bool Observe(long now, bool audible)
        {
            if (audible)
            {
                if (first < 0) first = now;
                last = now;
                return false;
            }
            if (first < 0 || now - last < 230) return false;
            long duration = last - first;
            first = -1;
            return duration >= 28 && duration <= 1500;
        }
    }

    async Task WatchChatAudio(CancellationToken cancellation)
    {
        var elapsed = Stopwatch.StartNew();
        var wechat = new ChatPulse();
        var qq = new ChatPulse();
        using (var meter = new ChatAudioMeter())
        {
            try
            {
                while (!cancellation.IsCancellationRequested)
                {
                    if (!audioOn) { await Task.Delay(1500,cancellation).ConfigureAwait(false); continue; }
                    long now = elapsed.ElapsedMilliseconds;
                    bool heardWechat = false, heardQq = false;
                    meter.Read(now, (app, peak) => {
                        if (peak < .006f) return;
                        if (app == "微信") heardWechat = true;
                        if (app == "QQ") heardQq = true;
                    });
                    if (wechat.Observe(now, heardWechat)) NotifyBackgroundChat("微信", cancellation);
                    if (qq.Observe(now, heardQq)) NotifyBackgroundChat("QQ", cancellation);
                    await Task.Delay(35, cancellation).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
        }
    }

    void NotifyBackgroundChat(string app, CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested || app == ChatAppFromWindow(GetForegroundWindow())) return;
        try
        {
            BeginInvoke((Action)delegate
            {
                if (!IsDisposed && !cancellation.IsCancellationRequested) ReceiveChatSignal(app);
            });
        }
        catch (InvalidOperationException) { }
    }

    static string ChatAppFromWindow(IntPtr window)
    {
        if (window == IntPtr.Zero) return null;
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        return ChatAppFromProcess(pid);
    }

    static string ChatAppFromProcess(uint pid)
    {
        if (pid == 0) return null;
        try
        {
            using (var process = Process.GetProcessById((int)pid))
            {
                string name = process.ProcessName;
                if (name.Equals("QQ", StringComparison.OrdinalIgnoreCase)) return "QQ";
                if (name.Equals("Weixin", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("WeChat", StringComparison.OrdinalIgnoreCase)) return "微信";
            }
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
        return null;
    }

    void ReceiveChatSignal(string app, IntPtr source = default(IntPtr))
    {
        var now = DateTimeOffset.UtcNow;
        uint pid = 0;
        if(source!=IntPtr.Zero) GetWindowThreadProcessId(source,out pid);
        string identity=app+"|"+pid;
        DateTimeOffset last;
        if (lastChatSignal.TryGetValue(identity, out last) && now - last < TimeSpan.FromSeconds(1.8)) return;
        lastChatSignal[identity] = now;
        var recent = toastNotices.Where(item=>item.App==app && NearChatSignal(item.Created,now)
            && (item.SourcePid==0 || pid==0 || item.SourcePid==pid)).OrderByDescending(item=>item.Created).FirstOrDefault();
        if(recent!=null){
            if(pid!=0){recent.SourcePid=pid;recent.SourceWindow=source;}
            return;
        }
        if (signalNotices.Any(item => item.App == app && (item.Preview.Length > 0 || item.SourcePid==pid || pid==0 || item.SourcePid==0) && NearChatSignal(item.Created, now)))
            return;
        signalNotices.Add(new IslandNotice {
            SourceWindow=source, SourcePid=pid, Key = "chat-signal|" + identity + "|" + now.UtcTicks,
            App = app,
            AppId = "",
            Created = now,
            Sender = "",
            Preview = ""
        });
        if (signalNotices.Count > 24) signalNotices.RemoveAt(0);
        PublishNotices();
    }

    static bool NearChatSignal(DateTimeOffset first, DateTimeOffset second)
    {
        return (first - second).Duration() < TimeSpan.FromSeconds(4);
    }

    void SetToastNotices(List<IslandNotice> current)
    {
        foreach(var item in current) {
            var prior=toastNotices.FirstOrDefault(x=>x.Key==item.Key);
            if(prior==null) prior=signalNotices.Where(x=>x.App==item.App && NearChatSignal(x.Created,item.Created))
                .OrderBy(x=>(x.Created-item.Created).Duration()).FirstOrDefault();
            if(prior!=null) {item.SourceWindow=prior.SourceWindow;item.SourcePid=prior.SourcePid;}
        }
        toastNotices = current;
        signalNotices.RemoveAll(signal => current.Any(item => item.App == signal.App &&
            (item.SourcePid==0 || signal.SourcePid==0 || signal.SourcePid==item.SourcePid) && NearChatSignal(item.Created, signal.Created) &&
            (signal.Preview.Length == 0 || signal.Preview == item.Preview)));
        PublishNotices();
    }

    void PublishNotices()
    {
        ReplaceNotices(toastNotices.Concat(signalNotices)
            .Where(item => !dismissedNotices.Contains(item.Key)).OrderByDescending(item => item.Created).ToList());
    }

    static void OpenRunningWeChat()
    {
        foreach (string name in new[] { "Weixin", "WeChat" })
        {
            var running = Process.GetProcessesByName(name);
            try
            {
                foreach (var process in running)
                {
                    string executable;
                    try { executable = process.MainModule.FileName; }
                    catch (System.ComponentModel.Win32Exception) { continue; }
                    catch (InvalidOperationException) { continue; }
                    Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true });
                    return;
                }
            }
            finally { foreach (var process in running) process.Dispose(); }
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint RegisterWindowMessage(string message);
    [DllImport("user32.dll")]
    static extern bool RegisterShellHookWindow(IntPtr window);
    [DllImport("user32.dll")]
    static extern bool DeregisterShellHookWindow(IntPtr window);
}
