using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed partial class NaiwaIsland
{
    bool openingQq;
    const ushort ControlKey = 0x11, AltKey = 0x12, MessageKey = 0x5A;

    async Task OpenQqNotification()
    {
        if (openingQq) return;
        openingQq = true;
        try { await RevealQqSession(); }
        finally { openingQq = false; }
    }

    static async Task<bool> RevealQqSession()
    {
        var sessions = Process.GetProcessesByName("QQ");
        try
        {
            if (sessions.Length == 0) return false;
            if (TryQqMessageShortcut())
            {
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    await Task.Delay(60);
                    if (IsQqInForeground(sessions)) return true;
                }
            }

            foreach (var session in sessions)
            {
                session.Refresh();
                if (session.HasExited) continue;
                IntPtr window = session.MainWindowHandle;
                if (window == IntPtr.Zero) continue;
                ShowWindow(window, 9);
                if (SetForegroundWindow(window) || GetForegroundWindow() == window) return true;
            }
            return false;
        }
        finally { foreach (var session in sessions) session.Dispose(); }
    }

    static bool IsQqInForeground(Process[] sessions)
    {
        uint foregroundPid;
        GetWindowThreadProcessId(GetForegroundWindow(), out foregroundPid);
        foreach (var session in sessions)
            if ((uint)session.Id == foregroundPid) return true;
        return false;
    }

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    static bool TryQqMessageShortcut()
    {
        // Trigger the legacy QQ client's own message retrieval shortcut.
        if (KeyIsDown(ControlKey) || KeyIsDown(AltKey) || KeyIsDown(MessageKey) ||
            KeyIsDown(0x10) || KeyIsDown(0x5B) || KeyIsDown(0x5C)) return false;
        var sequence = new[] {
            KeyEvent(ControlKey, false), KeyEvent(AltKey, false), KeyEvent(MessageKey, false),
            KeyEvent(MessageKey, true), KeyEvent(AltKey, true), KeyEvent(ControlKey, true)
        };
        int size = Marshal.SizeOf(typeof(KeyboardInputPacket));
        uint sent = SendInput((uint)sequence.Length, sequence, size);
        if (sent == sequence.Length) return true;
        if (sent > 0)
        {
            var release = new[] { KeyEvent(MessageKey, true), KeyEvent(AltKey, true), KeyEvent(ControlKey, true) };
            SendInput((uint)release.Length, release, size);
        }
        return false;
    }

    static bool KeyIsDown(ushort key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }

    static KeyboardInputPacket KeyEvent(ushort key, bool released)
    {
        return new KeyboardInputPacket {
            Type = 1, Data = new InputPayload { Keyboard = new KeyPayload { VirtualKey = key, Flags = released ? 2u : 0u } }
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInputPacket
    {
        public uint Type;
        public InputPayload Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputPayload
    {
        [FieldOffset(0)] public KeyPayload Keyboard;
        [FieldOffset(0)] public MousePayload Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyPayload
    {
        public ushort VirtualKey, ScanCode;
        public uint Flags, Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MousePayload
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, KeyboardInputPacket[] inputs, int packetSize);
}
