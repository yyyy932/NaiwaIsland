using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

sealed partial class NaiwaIsland
{
    static readonly Color SoundBackground = Color.FromArgb(248, 219, 150);
    static readonly Color SoundInk = Color.FromArgb(74, 51, 13);
    int volumePercent = -1, lastAudibleVolume = 65;
    bool volumeMuted, draggingVolume;
    System.Diagnostics.Stopwatch soundErrorClock;

    void SetSoundView(bool value)
    {
        soundView = value;
        if (value) RefreshSound();
        SyncControls();
        Invalidate(true);
    }

    int AdjustmentAt(int x)
    {
        return Math.Max(0, Math.Min(100, (int)Math.Round(((x - PrimaryPixelLeft) / scale - 65) * 100 / 228)));
    }

    void TrackAdjustment(int x)
    {
        if (!brightnessView) SetVolumePercent(AdjustmentAt(x));
        else if (brightnessPercent >= 0)
        {
            brightnessPreview = AdjustmentAt(x);
            Invalidate();
        }
    }

    void RefreshSound()
    {
        try
        {
            WithSound(endpoint => {
                float volume;
                endpoint.GetMasterVolumeLevelScalar(out volume);
                endpoint.GetMute(out volumeMuted);
                volumePercent = (int)Math.Round(volume * 100);
                if (volumePercent > 0) lastAudibleVolume = volumePercent;
            });
        }
        catch (COMException) { volumePercent = -1; }
        if (muteEntry != null)
        {
            ((PillButton)muteEntry).SpeakerMuted = volumeMuted || volumePercent == 0;
            muteEntry.AccessibleName = volumeMuted || volumePercent == 0 ? "取消静音" : "静音";
            muteEntry.Enabled = volumePercent >= 0;
            muteEntry.Invalidate();
        }
    }

    void SetVolumePercent(int value)
    {
        if (volumePercent < 0) return;
        value = Math.Max(0, Math.Min(100, value));
        if (value == volumePercent && !volumeMuted) return;
        try
        {
            WithSound(endpoint => {
                endpoint.SetMasterVolumeLevelScalar(value / 100f, Guid.Empty);
                if (volumeMuted && value > 0) endpoint.SetMute(false, Guid.Empty);
            });
        }
        catch (COMException) { soundErrorClock = System.Diagnostics.Stopwatch.StartNew(); }
        RefreshSound();
        Invalidate();
    }

    void ToggleSoundMute()
    {
        if (volumePercent < 0) return;
        if (volumePercent == 0) { SetVolumePercent(lastAudibleVolume); return; }
        try { WithSound(endpoint => endpoint.SetMute(!volumeMuted, Guid.Empty)); }
        catch (COMException) { soundErrorClock = System.Diagnostics.Stopwatch.StartNew(); }
        RefreshSound();
        Invalidate();
    }

    void PaintSound(Graphics g)
    {
        using (var brush = new SolidBrush(SoundBackground)) g.FillRectangle(brush, 0, 0, width, height);
        using (var edge = Rounded(width - 1, height - 1, Math.Min(23, (height - 1) / 2)))
        using (var pen = new Pen(Color.FromArgb(179, 137, 62)))
            g.DrawPath(pen, edge);
        PaintWarmHeader(g,brightnessView?"屏幕亮度":"系统音量");
        if (width < 315 || height < 105) return;
        int levelValue = brightnessView ? (draggingVolume && brightnessPreview >= 0 ? brightnessPreview : brightnessPercent)
            : (volumeMuted && volumePercent >= 0 ? 0 : volumePercent);
        if (brightnessView)
        {
            using (var badge = new SolidBrush(Color.FromArgb(255, 226, 160)))
            using (var border = new Pen(Color.FromArgb(177, 138, 65)))
            {
                g.FillEllipse(badge, 16, 57, 37, 37);
                g.DrawEllipse(border, 16, 57, 37, 37);
            }
            DrawSun(g, 34.5f, 75.5f, 1.15f, SoundInk);
        }
        float x = 65 + 228 * Math.Max(0, levelValue) / 100f;
        using (var rail = new Pen(Color.FromArgb(207, 170, 99), 7))
        using (var fill = new Pen(Color.FromArgb(119, 80, 35), 7))
        using (var dot = new SolidBrush(Color.FromArgb(140, 86, 25)))
        using (var trim = new Pen(Color.FromArgb(255, 242, 202), 2))
        {
            rail.StartCap = rail.EndCap = fill.StartCap = fill.EndCap = LineCap.Round;
            g.DrawLine(rail, 65, 75.5f, 293, 75.5f);
            if (x > 65) g.DrawLine(fill, 65, 75.5f, x, 75.5f);
            g.FillEllipse(dot, x - 8, 67.5f, 16, 16);
            g.DrawEllipse(trim, x - 8, 67.5f, 16, 16);
        }
        string level = levelValue < 0 ? "—" : levelValue + "%";
        DrawText(g, level, 304, 66, 15, SoundInk, true);
        if (brightnessView && brightnessError.Length != 0)
            DrawText(g, brightnessError, 65, 98, 12, SoundInk, false);
        if (soundView && soundErrorClock != null && soundErrorClock.ElapsedMilliseconds < 2500)
            DrawText(g, "无法调整输出音量", 65, 98, 12, SoundInk, false);
    }

    static void WithSound(Action<AudioVolume> action)
    {
        var enumerator = (AudioDeviceEnumerator)new AudioDeviceEnumeratorClass();
        AudioDevice device = null;
        object volume = null;
        try
        {
            enumerator.GetDefaultAudioEndpoint(0, 1, out device);
            Guid id = typeof(AudioVolume).GUID;
            device.Activate(ref id, 23, IntPtr.Zero, out volume);
            action((AudioVolume)volume);
        }
        finally
        {
            if (volume != null) Marshal.ReleaseComObject(volume);
            if (device != null) Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class AudioDeviceEnumeratorClass { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface AudioDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, uint state, out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow, int role, out AudioDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface AudioDevice
    {
        void Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface AudioVolume
    {
        void RegisterControlChangeNotify(IntPtr notify);
        void UnregisterControlChangeNotify(IntPtr notify);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float level, [MarshalAs(UnmanagedType.LPStruct)] Guid context);
        void SetMasterVolumeLevelScalar(float level, [MarshalAs(UnmanagedType.LPStruct)] Guid context);
        void GetMasterVolumeLevel(out float level);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float level, [MarshalAs(UnmanagedType.LPStruct)] Guid context);
        void SetChannelVolumeLevelScalar(uint channel, float level, [MarshalAs(UnmanagedType.LPStruct)] Guid context);
        void GetChannelVolumeLevel(uint channel, out float level);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, [MarshalAs(UnmanagedType.LPStruct)] Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
