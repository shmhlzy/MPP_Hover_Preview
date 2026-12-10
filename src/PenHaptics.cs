using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using Windows.Devices.Haptics;
using Windows.Devices.Input;
using Windows.Foundation.Metadata;

namespace SurfacePenPeek
{
    internal sealed class PenHaptics : IDisposable
    {
        internal const string UnavailableStatus = "触感反馈需要 Windows 11";
        private const ushort Click = 0x1003;
        private const ushort Press = 0x1006;
        private const ushort Release = 0x1007;
        private const ushort Hover = 0x1008;
        private const int MaxPending = 4;
        private const int MaxPulseAgeMs = 650;
        private const int BluetoothRetrySeconds = 8;
        private static readonly long MaxPulseAge = Stopwatch.Frequency * MaxPulseAgeMs / 1000;
        private static readonly bool HapticContractAvailable = HasHapticContract();

        private readonly object gate = new object();
        private readonly Queue<PulseRequest> pending = new Queue<PulseRequest>();
        private bool enabled, disposed;
        private int generation;
        private Thread worker;
        private PointerHaptics pointer;
        private string status;

        internal bool IsAvailable { get { return HapticContractAvailable; } }

        internal bool Enabled
        {
            get { lock (gate) return enabled; }
            set
            {
                if (!IsAvailable) return;
                lock (gate)
                {
                    if (disposed || enabled == value) return;
                    enabled = value;
                    generation++;
                    pending.Clear();
                    pointer = null;
                    status = "等待首次触感请求";
                    Monitor.Pulse(gate);
                }
            }
        }

        internal string Status
        {
            get
            {
                if (!IsAvailable) return UnavailableStatus;
                lock (gate) return enabled ? status : "触感已关闭";
            }
        }

        // Call with a current PT_PEN pointer ID from the settings window's own message.
        internal bool TryBind(uint pointerId)
        {
            if (!IsAvailable || pointerId == 0) return false;
            int current;
            lock (gate)
            {
                if (!enabled || disposed) return false;
                if (pointer != null && pointer.PointerId == pointerId) return true;
                current = generation;
            }

            try
            {
                var candidate = BindWindowsPointer(pointerId);
                if (candidate == null) return false;
                lock (gate)
                {
                    if (generation != current || disposed) return false;
                    pointer = candidate;
                    status = "已识别 Windows 笔触感控制器";
                    return true;
                }
            }
            catch (Exception error)
            {
                Debug.WriteLine(error);
                return false;
            }
        }

        private static bool HasHapticContract()
        {
            try { return ProbeWinRtContract(); }
            catch (Exception error)
            {
                Debug.WriteLine(error);
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ProbeWinRtContract()
        {
            // The pen-specific controller property was added in Windows 11, build 22000.
            return ApiInformation.IsPropertyPresent("Windows.Devices.Input.PenDevice", "SimpleHapticsController");
        }

        internal void Pulse(bool opening, int intensityPercent, bool retryConnection = false)
        {
            if (!IsAvailable || intensityPercent <= 0) return;
            lock (gate)
            {
                if (!enabled || disposed) return;
                if (pending.Count == MaxPending) pending.Dequeue();
                pending.Enqueue(new PulseRequest {
                    Opening = opening,
                    Intensity = (byte)Math.Min(100, intensityPercent),
                    RetryConnection = retryConnection,
                    At = Stopwatch.GetTimestamp(),
                    Generation = generation
                });
                if (worker == null)
                {
                    worker = new Thread(PlayQueued) { IsBackground = true, Name = "SurfacePenPeek.Haptics" };
                    worker.Start();
                }
                Monitor.Pulse(gate);
            }
        }

        private void PlayQueued()
        {
            PenConnection bluetooth = null;
            int connectionGeneration = -1;
            long retryBluetoothAt = 0;
            try
            {
                while (true)
                {
                    PulseRequest request = default(PulseRequest);
                    PointerHaptics bound = null;
                    bool play;
                    lock (gate)
                    {
                        while (!disposed && pending.Count == 0 && (enabled || bluetooth == null)) Monitor.Wait(gate);
                        if (disposed) return;
                        play = enabled;
                        if (play)
                        {
                            request = pending.Dequeue();
                            bound = pointer;
                        }
                    }
                    if (!play) { CloseConnection(ref bluetooth); continue; }
                    if (!IsCurrent(request)) continue;
                    try
                    {
                        if (connectionGeneration != request.Generation)
                        {
                            CloseConnection(ref bluetooth);
                            connectionGeneration = request.Generation;
                            retryBluetoothAt = 0;
                        }
                        // Background HID writes are independent of the foreground Explorer window.
                        if (bluetooth == null && (request.RetryConnection || Stopwatch.GetTimestamp() >= retryBluetoothAt))
                        {
                            retryBluetoothAt = Stopwatch.GetTimestamp() + Stopwatch.Frequency * BluetoothRetrySeconds;
                            bluetooth = PenConnection.Find();
                        }
                        if (!IsCurrent(request)) continue;
                        if (bluetooth != null)
                        {
                            int error;
                            if (bluetooth.Send(request.Opening, request.Intensity, out error))
                            {
                                SetStatus(request, "已发送笔的" + (request.Opening ? "弹出" : "收起") + "触感（蓝牙）");
                                continue;
                            }
                            CloseConnection(ref bluetooth);
                            retryBluetoothAt = Stopwatch.GetTimestamp() + Stopwatch.Frequency * BluetoothRetrySeconds;
                            SetStatus(request, "笔触感发送失败，Windows 错误码 " + error);
                        }
                        else SetStatus(request, "未识别到可用的笔触感，请确认笔支持触感并已配对、唤醒");

                        if (bound != null && IsCurrent(request))
                        {
                            bool adjustable = bound.Play(request.Opening, request.Intensity);
                            SetStatus(request, "已向 Windows 发送笔的" + (request.Opening ? "弹出" : "收起") +
                                (adjustable ? "触感" : "触感（设备使用固定强度）"));
                        }
                    }
                    catch (Exception error)
                    {
                        CloseConnection(ref bluetooth);
                        SetStatus(request, "笔触感调用失败，错误码 0x" + error.HResult.ToString("X8"));
                    }
                }
            }
            finally { CloseConnection(ref bluetooth); }
        }

        private bool IsCurrent(PulseRequest request)
        {
            lock (gate)
                return enabled && !disposed && generation == request.Generation &&
                    Stopwatch.GetTimestamp() - request.At <= MaxPulseAge;
        }

        private void SetStatus(PulseRequest request, string message)
        {
            lock (gate)
                if (!disposed && generation == request.Generation) status = message;
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                enabled = false;
                pending.Clear();
                pointer = null;
                Monitor.Pulse(gate);
            }
        }

        private static void CloseConnection(ref PenConnection connection)
        {
            if (connection == null) return;
            connection.Dispose();
            connection = null;
        }

        private struct PulseRequest
        {
            internal bool Opening, RetryConnection;
            internal byte Intensity;
            internal long At;
            internal int Generation;
        }

        private sealed class PointerHaptics
        {
            internal readonly uint PointerId;
            internal readonly Func<bool, byte, bool> Play;

            internal PointerHaptics(uint pointerId, Func<bool, byte, bool> play)
            {
                PointerId = pointerId;
                Play = play;
            }
        }

        // Keep newer WinRT types in a method the runtime only compiles after the contract check.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static PointerHaptics BindWindowsPointer(uint pointerId)
        {
            var pen = PenDevice.GetFromPointerId(pointerId);
            var controller = pen == null ? null : pen.SimpleHapticsController;
            if (controller == null) return null;
            SimpleHapticsControllerFeedback hover = null, press = null, release = null, click = null;
            foreach (SimpleHapticsControllerFeedback feedback in controller.SupportedFeedback)
            {
                switch (feedback.Waveform)
                {
                    case Hover: hover = feedback; break;
                    case Press: press = feedback; break;
                    case Release: release = feedback; break;
                    case Click: click = feedback; break;
                }
            }
            var opening = hover ?? press ?? click;
            var closing = release ?? click;
            if (opening == null || closing == null) return null;
            return new PointerHaptics(pointerId, delegate(bool show, byte intensity) {
                var waveform = show ? opening : closing;
                bool adjustable = controller.IsIntensitySupported;
                if (adjustable) controller.SendHapticFeedback(waveform, intensity / 100.0);
                else controller.SendHapticFeedback(waveform);
                return adjustable;
            });
        }

        private sealed class PenConnection : IDisposable
        {
            private const ushort MicrosoftVendor = 0x045E;
            private const ushort SlimPen2Product = 0x0C0F;
            private const ushort Digitizer = 0x0D;
            private const byte TriggerReport = 0x41;
            private const byte WaveformReport = 0x42;
            private const int TriggerLength = 7;
            private const int HidSuccess = 0x00110000;
            private const uint BufferTooSmall = 0x1A;
            private const uint PresentInterfaces = 0;
            private const uint ConfigSuccess = 0;
            private static readonly DevicePropertyKey InstanceId = new DevicePropertyKey("78c34fc8-104a-4aca-9ea4-524d52996e57", 256);
            private static readonly DevicePropertyKey IsConnected = new DevicePropertyKey("83da6326-97a6-4088-9453-a1923f573b29", 15);

            private readonly SafeFileHandle handle;
            private readonly byte opening, closing;

            private PenConnection(SafeFileHandle handle, byte opening, byte closing)
            {
                this.handle = handle;
                this.opening = opening;
                this.closing = closing;
            }

            internal static PenConnection Find()
            {
                Guid hidClass;
                HidD_GetHidGuid(out hidClass);
                foreach (string path in PresentHidPaths(hidClass))
                {
                    HidCaps capabilities;
                    // Request metadata access first. BLE device paths can encode the
                    // VID/PID differently from USB paths, so use the HID attributes.
                    using (var metadata = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                        if (metadata.IsInvalid || !TryReadCapabilities(metadata, out capabilities)) continue;
                    if (!IsBluetoothPenPath(path)) continue;
                    var device = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    byte start, end;
                    if (!device.IsInvalid && TryReadWaveforms(device, capabilities.FeatureLength, out start, out end))
                        return new PenConnection(device, start, end);
                    device.Dispose();
                }
                return null;
            }

            private static string[] PresentHidPaths(Guid hidClass)
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    uint count;
                    if (CM_Get_Device_Interface_List_SizeW(out count, ref hidClass, null, PresentInterfaces) != ConfigSuccess || count <= 1)
                        break;
                    var paths = new char[count];
                    uint result = CM_Get_Device_Interface_ListW(ref hidClass, null, paths, count, PresentInterfaces);
                    if (result == ConfigSuccess) return new string(paths).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                    if (result != BufferTooSmall) break;
                }
                return new string[0];
            }

            private static bool IsBluetoothPenPath(string path)
            {
                var key = InstanceId;
                uint type, size = 0, node;
                if (CM_Get_Device_Interface_PropertyW(path, ref key, out type, null, ref size, 0) != BufferTooSmall || size < 2)
                    return false;
                var value = new byte[size];
                if (CM_Get_Device_Interface_PropertyW(path, ref key, out type, value, ref size, 0) != ConfigSuccess ||
                    CM_Locate_DevNodeW(out node, Encoding.Unicode.GetString(value, 0, (int)size).TrimEnd('\0'), 0) != ConfigSuccess)
                    return false;
                var instance = new char[512];
                for (int depth = 0; depth < 10; depth++)
                {
                    if (CM_Get_Device_IDW(node, instance, (uint)instance.Length, 0) != ConfigSuccess) return false;
                    if (new string(instance, 0, 10).Equals(@"BTHLE\DEV_", StringComparison.OrdinalIgnoreCase))
                    {
                        key = IsConnected;
                        var connected = new byte[1];
                        size = (uint)connected.Length;
                        return CM_Get_DevNode_PropertyW(node, ref key, out type, connected, ref size, 0) != ConfigSuccess ||
                            size == 0 || connected[0] != 0;
                    }
                    if (CM_Get_Parent(out node, node, 0) != ConfigSuccess) return false;
                }
                return false;
            }

            private static bool TryReadCapabilities(SafeFileHandle device, out HidCaps capabilities)
            {
                capabilities = default(HidCaps);
                var identity = new HidAttributes { Size = Marshal.SizeOf(typeof(HidAttributes)) };
                IntPtr descriptor;
                if (!HidD_GetAttributes(device, ref identity) || identity.Vendor != MicrosoftVendor ||
                    identity.Product != SlimPen2Product || !HidD_GetPreparsedData(device, out descriptor)) return false;
                try
                {
                    return HidP_GetCaps(descriptor, out capabilities) == HidSuccess &&
                        capabilities.UsagePage == Digitizer && capabilities.OutputLength == TriggerLength;
                }
                finally { HidD_FreePreparsedData(descriptor); }
            }

            // The Slim Pen 2's paired HID collection uses report 0x42 for its waveform
            // table and 0x41 for single-shot output. Protocol reference: Slim Pen Tool
            // (stephenlwaldron/windows-slim-pen-2-tool, HapticEngine.cs) and the Windows
            // Haptic Pen Implementation Guide. Only advertised discrete waveforms are sent.
            private static bool TryReadWaveforms(SafeFileHandle device, int featureLength, out byte opening, out byte closing)
            {
                opening = closing = 0;
                const int tableStart = 5;
                int slots = (featureLength - tableStart) / 4;
                if (slots <= 0 || slots > 253) return false;
                var table = new byte[featureLength];
                table[0] = WaveformReport;
                if (!HidD_GetFeature(device, table, table.Length)) return false;

                byte hover = 0, press = 0, release = 0, click = 0;
                for (int index = 0; index < slots; index++)
                {
                    if (BitConverter.ToUInt16(table, tableStart + index * 2) == 0) continue;
                    byte ordinal = (byte)(index + 3);
                    switch (BitConverter.ToUInt16(table, tableStart + (slots + index) * 2))
                    {
                        case Hover: hover = ordinal; break;
                        case Press: press = ordinal; break;
                        case Release: release = ordinal; break;
                        case Click: click = ordinal; break;
                    }
                }
                opening = hover != 0 ? hover : (press != 0 ? press : click);
                closing = release != 0 ? release : click;
                return opening != 0 && closing != 0;
            }

            internal bool Send(bool show, byte intensity, out int error)
            {
                var report = new byte[] { TriggerReport, 1, intensity, show ? opening : closing, 0, 0, 0 };
                uint written;
                bool sent = WriteFile(handle, report, (uint)report.Length, out written, IntPtr.Zero);
                error = sent ? (written == report.Length ? 0 : 29) : Marshal.GetLastWin32Error();
                return error == 0;
            }

            public void Dispose() { handle.Dispose(); }

            [StructLayout(LayoutKind.Sequential)]
            private struct DevicePropertyKey
            {
                internal Guid Format;
                internal uint Id;
                internal DevicePropertyKey(string format, uint id) { Format = new Guid(format); Id = id; }
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct HidAttributes
            {
                internal int Size;
                internal ushort Vendor, Product, Version;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct HidCaps
            {
                internal ushort Usage, UsagePage, InputLength, OutputLength, FeatureLength;
                [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)]
                internal ushort[] OtherCaps;
            }

            [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid value);
            [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
            private static extern bool HidD_GetAttributes(SafeFileHandle device, ref HidAttributes attributes);
            [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
            private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr preparsed);
            [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
            private static extern bool HidD_FreePreparsedData(IntPtr preparsed);
            [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr preparsed, out HidCaps caps);
            [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
            private static extern bool HidD_GetFeature(SafeFileHandle device, [In, Out] byte[] report, int length);

            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern uint CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid category, string device, uint flags);
            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern uint CM_Get_Device_Interface_ListW(ref Guid category, string device, [Out] char[] paths, uint length, uint flags);
            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern uint CM_Get_Device_Interface_PropertyW(string path, ref DevicePropertyKey key, out uint type, [Out] byte[] value, ref uint size, uint flags);
            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern uint CM_Locate_DevNodeW(out uint node, string instance, uint flags);
            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern uint CM_Get_Device_IDW(uint node, [Out] char[] id, uint length, uint flags);
            [DllImport("cfgmgr32.dll")] private static extern uint CM_Get_Parent(out uint parent, uint node, uint flags);
            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern uint CM_Get_DevNode_PropertyW(uint node, ref DevicePropertyKey key, out uint type, [Out] byte[] value, ref uint size, uint flags);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern SafeFileHandle CreateFileW(string path, uint access, uint sharing, IntPtr security, uint mode, uint flags, IntPtr template);
            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool WriteFile(SafeFileHandle file, byte[] bytes, uint length, out uint written, IntPtr overlapped);
        }
    }
}
