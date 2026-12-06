using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

sealed partial class NaiwaIsland
{
    sealed class ChatAudioMeter : IDisposable
    {
        SessionManager manager;
        long reopenAt, retryAt;
        readonly Dictionary<uint, string> apps = new Dictionary<uint, string>();

        public void Read(long now, Action<string, float> sample)
        {
            if (now < retryAt) return;
            try
            {
                if (manager == null || now >= reopenAt) Open(now);

                SessionList sessions;
                manager.GetSessionEnumerator(out sessions);
                try
                {
                    int count;
                    sessions.GetCount(out count);
                    for (int index = 0; index < count; index++)
                    {
                        object raw;
                        sessions.GetSession(index, out raw);
                        try
                        {
                            var session = raw as SessionControl;
                            if (session == null) continue;
                            uint pid;
                            session.GetProcessId(out pid);
                            string app = AppForPid(pid);
                            var peakMeter = raw as PeakMeter;
                            if (app == null || peakMeter == null) continue;
                            float peak;
                            peakMeter.GetPeakValue(out peak);
                            sample(app, peak);
                        }
                        finally { Release(raw); }
                    }
                }
                finally { Release(sessions); }
            }
            catch (COMException) { Dispose(); retryAt = now + 1000; }
            catch (InvalidCastException) { Dispose(); retryAt = now + 1000; }
        }

        void Open(long now)
        {
            Dispose();
            reopenAt = now + 4000;
            var enumerator = (AudioDeviceEnumerator)new AudioDeviceEnumeratorClass();
            AudioDevice endpoint = null;
            try
            {
                enumerator.GetDefaultAudioEndpoint(0, 1, out endpoint);
                Guid id = typeof(SessionManager).GUID;
                object raw;
                endpoint.Activate(ref id, 23, IntPtr.Zero, out raw);
                manager = (SessionManager)raw;
            }
            finally
            {
                Release(endpoint);
                Release(enumerator);
            }
        }

        string AppForPid(uint pid)
        {
            string app;
            if (!apps.TryGetValue(pid, out app))
            {
                app = ChatAppFromProcess(pid);
                apps[pid] = app;
            }
            return app;
        }

        public void Dispose()
        {
            Release(manager);
            manager = null;
            apps.Clear();
        }

        static void Release(object value)
        {
            if (value != null) Marshal.ReleaseComObject(value);
        }
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SessionManager
    {
        void GetAudioSessionControl(IntPtr sessionGuid, uint flags, out IntPtr control);
        void GetSimpleAudioVolume(IntPtr sessionGuid, uint flags, out IntPtr volume);
        void GetSessionEnumerator(out SessionList enumerator);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SessionList
    {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SessionControl
    {
        void GetState(out int state);
        void GetDisplayName(out IntPtr name);
        void SetDisplayName(IntPtr name, IntPtr context);
        void GetIconPath(out IntPtr path);
        void SetIconPath(IntPtr path, IntPtr context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group, IntPtr context);
        void RegisterAudioSessionNotification(IntPtr events);
        void UnregisterAudioSessionNotification(IntPtr events);
        void GetSessionIdentifier(out IntPtr id);
        void GetSessionInstanceIdentifier(out IntPtr id);
        void GetProcessId(out uint processId);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface PeakMeter
    {
        void GetPeakValue(out float peak);
    }
}
