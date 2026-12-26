using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Popbeat
{
    // Reads Windows Core Audio peak meters only. No microphone, PCM capture or volume writes.
    public sealed class EdgeAudio : IDisposable
    {
        public volatile float EdgePeak;
        public volatile float MixPeak;
        public volatile int EdgeSessions;
        public volatile bool Ready;
        public volatile string Error = "";

        private readonly Thread worker;
        private readonly object gate = new object();
        private volatile bool enabled;
        private volatile bool stopping;
        private readonly List<IAudioMeterInformation> edge = new List<IAudioMeterInformation>();
        private readonly List<IAudioMeterInformation> outputs = new List<IAudioMeterInformation>();

        public EdgeAudio(bool active = true)
        {
            enabled = active;
            worker = new Thread(Poll) { Name = "Popbeat.CoreAudio", IsBackground = true };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }

        internal bool Enabled { get { return enabled; } }
        internal void SetEnabled(bool value)
        {
            lock (gate)
            {
                if (enabled == value || stopping) return;
                enabled = value;
                if (!value) Reset();
                Monitor.Pulse(gate);
            }
        }
        public void Dispose()
        {
            lock (gate) { stopping = true; Monitor.Pulse(gate); }
            // Never block the UI indefinitely if a driver is unresponsive.
            worker.Join(500);
        }

        // All Core Audio references are acquired, sampled and released on this MTA worker.
        private void Poll()
        {
            var clock = Stopwatch.StartNew();
            long nextScan = 0;
            while (!stopping)
            {
                // Tab audio comes from the browser. Keep the system meters asleep
                // in that mode, during the silent demo and when paused.
                if (!enabled)
                {
                    ClearMeters();
                    Reset();
                    nextScan = 0;
                    lock (gate) while (!enabled && !stopping) Monitor.Wait(gate);
                    continue;
                }
                try
                {
                    if (clock.ElapsedMilliseconds >= nextScan)
                    {
                        ClearMeters();
                        Scan();
                        nextScan = clock.ElapsedMilliseconds + (edge.Count == 0 ? 450 : 1200);
                    }
                    if (stopping || !enabled) continue;
                    EdgePeak = Maximum(edge);
                    MixPeak = Maximum(outputs);
                    EdgeSessions = edge.Count;
                    Ready = outputs.Count != 0 || edge.Count != 0;
                    Error = Ready ? "" : "未检测到音频输出设备";
                }
                catch (Exception)
                {
                    ClearMeters();
                    Reset();
                    Error = "正在重连音频设备";
                    nextScan = clock.ElapsedMilliseconds + 700;
                }
                lock (gate) if (enabled && !stopping) Monitor.Wait(gate, Ready ? 10 : 60);
            }
            ClearMeters();
            Reset();
        }

        private void Reset()
        {
            EdgePeak = MixPeak = 0;
            EdgeSessions = 0;
            Ready = false;
        }

        private static void Release(object value)
        {
            if (value != null) Marshal.ReleaseComObject(value);
        }

        private void ClearMeters()
        {
            foreach (var m in edge) Release(m);
            foreach (var m in outputs) Release(m);
            edge.Clear();
            outputs.Clear();
        }

        private static float Maximum(List<IAudioMeterInformation> meters)
        {
            float peak = 0;
            for (int i = meters.Count - 1; i >= 0; --i)
            {
                float v;
                if (meters[i].GetPeakValue(out v) < 0)
                {
                    // Expired sessions and unplugged devices are rediscovered on the next scan.
                    Release(meters[i]);
                    meters.RemoveAt(i);
                }
                else if (v > peak) peak = Math.Min(1f, v);
            }
            return peak;
        }

        private void Scan()
        {
            // Enumerate every active playback device so app-specific output routing works too.
            var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDeviceCollection list = null;
            try
            {
                uint count;
                if (devices.EnumAudioEndpoints(0, 1, out list) < 0 || list.GetCount(out count) < 0) return;
                for (uint i = 0; i < count && !stopping; ++i)
                {
                    IMMDevice device = null;
                    try
                    {
                        if (list.Item(i, out device) >= 0) ScanDevice(device);
                    }
                    catch (COMException) { /* Other outputs may still be healthy. */ }
                    finally { Release(device); }
                }
            }
            finally
            {
                Release(list);
                Release(devices);
            }
        }

        private void ScanDevice(IMMDevice device)
        {
            const int clsctxAll = 23;
            Guid peakId = typeof(IAudioMeterInformation).GUID;
            Guid managerId = typeof(IAudioSessionManager2).GUID;
            object mix = null, manager = null;
            IAudioSessionEnumerator sessions = null;
            try
            {
                if (device.Activate(ref peakId, clsctxAll, IntPtr.Zero, out mix) >= 0)
                {
                    outputs.Add((IAudioMeterInformation)mix);
                    mix = null; // Ownership moved to outputs.
                }
                if (device.Activate(ref managerId, clsctxAll, IntPtr.Zero, out manager) < 0) return;
                if (((IAudioSessionManager2)manager).GetSessionEnumerator(out sessions) < 0) return;
                int count;
                if (sessions.GetCount(out count) < 0) return;
                for (int i = 0; i < count; ++i)
                {
                    object entry = null;
                    try
                    {
                        if (sessions.GetSession(i, out entry) < 0) continue;
                        var session = entry as IAudioSessionControl2;
                        int state;
                        if (session == null || session.GetState(out state) < 0 || state == 2) continue;
                        if (!IsEdge(session)) continue;
                        var meter = entry as IAudioMeterInformation;
                        if (meter == null) continue;
                        edge.Add(meter);
                        // Casts on the same RCW do not add independent ReleaseComObject calls.
                        entry = null;
                    }
                    catch (COMException) { /* A tab or its audio service may have closed. */ }
                    finally { Release(entry); }
                }
            }
            finally
            {
                Release(sessions);
                Release(manager);
                Release(mix);
            }
        }

        private static bool IsEdge(IAudioSessionControl2 session)
        {
            // Chromium delegates playback to a child msedge.exe. Its PID normally differs
            // from the window owner's PID. Also accept the shared-session success HRESULT.
            int pid;
            if (session.GetProcessId(out pid) < 0 || pid <= 0) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                    return String.Equals(p.ProcessName, "msedge", StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            // Shared sessions can keep the original PID even after that process exits.
            string id;
            return session.GetSessionIdentifier(out id) >= 0 && id != null &&
                (id.IndexOf(@"\msedge.exe%", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 id.EndsWith(@"\msedge.exe", StringComparison.OrdinalIgnoreCase));
        }

        // Only the needed leading vtable entries are declared. PreserveSig keeps
        // success codes distinct from disconnected devices and expired sessions.
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IMMDeviceCollection devices);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index, out IMMDevice device);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters,
                [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        private interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float value);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        private interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr guid, uint flags, out IntPtr control);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr guid, uint flags, out IntPtr volume);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
        private interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int state);
            [PreserveSig] int GetDisplayName(out IntPtr name);
            [PreserveSig] int SetDisplayName(IntPtr name, IntPtr context);
            [PreserveSig] int GetIconPath(out IntPtr path);
            [PreserveSig] int SetIconPath(IntPtr path, IntPtr context);
            [PreserveSig] int GetGroupingParam(out Guid group);
            [PreserveSig] int SetGroupingParam(ref Guid group, IntPtr context);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr handler);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr handler);
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
            [PreserveSig] int GetProcessId(out int pid);
        }
    }
}
