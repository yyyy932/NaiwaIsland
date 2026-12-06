using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Management;

sealed partial class NaiwaIsland
{
    int brightnessPercent = -1, brightnessPreview = -1;
    long nextBrightnessRead;
    string brightnessError = "";

    void SetBrightnessView(bool value)
    {
        brightnessView = value;
        brightnessPreview = -1;
        brightnessError = "";
        if (value)
        {
            RefreshBrightness();
            nextBrightnessRead = clock.ElapsedMilliseconds + 1200;
        }
        SyncControls();
        Invalidate(true);
    }

    void RefreshBrightness()
    {
        brightnessPercent = -1;
        try
        {
            using (var query = new ManagementObjectSearcher(@"root\WMI",
                "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE"))
            using (var monitors = query.Get())
            {
                foreach (ManagementObject monitor in monitors)
                {
                    using (monitor) brightnessPercent = Convert.ToInt32(monitor["CurrentBrightness"]);
                    break;
                }
            }
        }
        catch (ManagementException) { }
        catch (System.Runtime.InteropServices.COMException) { }
        if (brightnessPercent < 0) brightnessError = "当前屏幕未提供亮度控制";
    }

    void SetBrightnessPercent(int value)
    {
        if (brightnessPercent < 0) return;
        value = Math.Max(0, Math.Min(100, value));
        brightnessPreview = -1;
        if (brightnessPercent == value) return;
        brightnessError = "";
        try
        {
            using (var query = new ManagementObjectSearcher(@"root\WMI",
                "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE"))
            using (var monitors = query.Get())
            {
                foreach (ManagementObject monitor in monitors)
                {
                    using (monitor)
                    using (var args = monitor.GetMethodParameters("WmiSetBrightness"))
                    {
                        args["Timeout"] = 0u;
                        args["Brightness"] = (byte)value;
                        // Some display drivers complete the write without returning an output object.
                        using (monitor.InvokeMethod("WmiSetBrightness", args, null)) { }
                        RefreshBrightness();
                    }
                    break;
                }
            }
        }
        catch (ManagementException) { }
        catch (System.Runtime.InteropServices.COMException) { }
        if (brightnessPercent != value) brightnessError = "无法调整当前屏幕亮度";
        nextBrightnessRead = clock.ElapsedMilliseconds + 1200;
        Invalidate();
    }

    static void DrawSun(Graphics g, float x, float y, float scale, Color color)
    {
        using (var pen = new Pen(color, 1.25f * scale))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            float radius = 4 * scale;
            g.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2);
            for (int ray = 0; ray < 8; ray++)
            {
                double angle = ray * Math.PI / 4;
                float dx = (float)Math.Cos(angle) * scale, dy = (float)Math.Sin(angle) * scale;
                g.DrawLine(pen, x + dx * 6, y + dy * 6, x + dx * 8, y + dy * 8);
            }
        }
    }
}
