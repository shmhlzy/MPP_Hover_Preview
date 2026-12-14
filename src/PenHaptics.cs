using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
        private const int BoundBluetoothRetrySeconds = 45;
        private const int BluetoothWriteTimeoutMs = 350;
        private static readonly long MaxPulseAge = Stopwatch.Frequency * MaxPulseAgeMs / 1000;
        private static readonly bool HapticContractAvailable = HasHapticContract();

        private readonly object gate = new object();
        private readonly Queue<PulseRequest> pending = new Queue<PulseRequest>();
        private bool enabled, disposed;
        private bool findingBluetooth;
        private int generation;
        private long retryBluetoothAt;
        private Thread worker;
        private PointerHaptics pointer;
        private PenConnection readyBluetooth;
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
                    CloseConnection(ref readyBluetooth);
                    retryBluetoothAt = 0;
                    status = "等待首次触感请求";
                    Monitor.PulseAll(gate);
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

        internal void ObservePointerMessage(int message, IntPtr parameter)
        {
            if ((message != 0x0249 && message != 0x0246) || !IsAvailable || !Enabled) return; // WM_POINTERENTER / WM_POINTERDOWN
            uint pointerId = (uint)parameter.ToInt64() & 0xffff;
            uint type;
            if (GetPointerType(pointerId, out type) && type == 3) TryBind(pointerId); // PT_PEN
        }

        private bool TryBind(uint pointerId)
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
            if (!IsAvailable) return;
            lock (gate)
            {
                if (!enabled || disposed) return;
                if (intensityPercent <= 0)
                {
                    if (retryConnection) status = (opening ? "弹出" : "收起") + "力度为 0%，已静音";
                    return;
                }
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
                        }
                        if (bluetooth == null) bluetooth = GetBluetooth(request, bound == null);
                        int remaining = RemainingMs(request);
                        if (remaining == 0)
                        {
                            if (bound == null) SetStatus(request, "等待蓝牙笔触感设备，请确认笔已配对并唤醒");
                            continue;
                        }
                        if (!IsCurrent(request)) continue;
                        string unsuccessful = "未识别到可用的笔触感，请确认笔支持触感并已配对、唤醒";
                        string action = request.Opening ? "弹出" : "收起";
                        if (bluetooth != null)
                        {
                            int error;
                            if (bluetooth.Send(request.Opening, request.Intensity,
                                Math.Min(BluetoothWriteTimeoutMs, remaining), out error))
                            {
                                SetStatus(request, "已发送笔的" + action + "触感（蓝牙）");
                                continue;
                            }
                            CloseConnection(ref bluetooth);
                            lock (gate)
                                if (generation == request.Generation)
                                    retryBluetoothAt = Stopwatch.GetTimestamp() + Stopwatch.Frequency * BluetoothRetrySeconds;
                            unsuccessful = "蓝牙笔触感发送失败，错误码 " + DescribeSendError(error);
                        }
                        if (bound != null && IsCurrent(request))
                        {
                            bool adjustable = bound.Play(request.Opening, request.Intensity);
                            SetStatus(request, "已向 Windows 发送笔的" + action +
                                (adjustable ? "触感" : "触感（设备使用固定强度）"));
                        }
                        else SetStatus(request, unsuccessful);
                    }
                    catch (Exception error)
                    {
                        CloseConnection(ref bluetooth);
                        lock (gate)
                            if (ReferenceEquals(pointer, bound)) pointer = null;
                        SetStatus(request, "笔触感调用失败，错误码 0x" + error.HResult.ToString("X8"));
                    }
                }
            }
            finally { CloseConnection(ref bluetooth); }
        }

        private PenConnection GetBluetooth(PulseRequest request, bool wait)
        {
            lock (gate)
            {
                if (!IsCurrent(request)) return null;
                long now = Stopwatch.GetTimestamp();
                if (readyBluetooth == null && !findingBluetooth && (request.RetryConnection || now >= retryBluetoothAt))
                {
                    findingBluetooth = true;
                    int interval = wait ? BluetoothRetrySeconds : BoundBluetoothRetrySeconds;
                    retryBluetoothAt = now + Stopwatch.Frequency * interval;
                    var discovery = new Thread(() => FindBluetooth(request.Generation)) {
                        IsBackground = true, Name = "SurfacePenPeek.BluetoothDiscovery"
                    };
                    discovery.Start();
                }

                // Windows feedback can play while the synchronous HID discovery runs.
                while (wait && findingBluetooth && readyBluetooth == null && IsCurrent(request))
                {
                    int remaining = RemainingMs(request);
                    if (remaining == 0) break;
                    Monitor.Wait(gate, remaining);
                }
                if (!IsCurrent(request)) return null;
                PenConnection found = readyBluetooth;
                readyBluetooth = null;
                return found;
            }
        }

        private void FindBluetooth(int forGeneration)
        {
            PenConnection found = null;
            try { found = PenConnection.Find(); }
            catch (Exception error) { Debug.WriteLine(error); }
            finally
            {
                lock (gate)
                {
                    findingBluetooth = false;
                    if (enabled && !disposed)
                    {
                        // Discovery has no pulse state. A live connection can be
                        // reused if feedback was switched off and on meanwhile.
                        readyBluetooth = found;
                        found = null;
                        if (readyBluetooth == null && generation != forGeneration) retryBluetoothAt = 0;
                    }
                    Monitor.PulseAll(gate);
                }
                CloseConnection(ref found);
            }
        }

        internal static string DescribeSendError(int error)
        {
            return error < 0 ? "0x" + error.ToString("X8") : error.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static int RemainingMs(PulseRequest request)
        {
            long remaining = MaxPulseAge - (Stopwatch.GetTimestamp() - request.At);
            return remaining <= 0 ? 0 : (int)(remaining * 1000 / Stopwatch.Frequency);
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
                CloseConnection(ref readyBluetooth);
                Monitor.PulseAll(gate);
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

        [DllImport("user32.dll")]
        private static extern bool GetPointerType(uint pointer, out uint type);

        internal sealed class PenConnection : IDisposable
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
            private const uint Overlapped = 0x40000000;
            private static readonly DevicePropertyKey InstanceId = new DevicePropertyKey("78c34fc8-104a-4aca-9ea4-524d52996e57", 256);
            private static readonly DevicePropertyKey IsConnected = new DevicePropertyKey("83da6326-97a6-4088-9453-a1923f573b29", 15);

            private readonly FileStream output;
            private readonly byte opening, closing;

            private PenConnection(FileStream output, byte opening, byte closing)
            {
                this.output = output;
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
                    byte start, end;
                    using (var device = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                        if (device.IsInvalid || !TryReadWaveforms(device, capabilities.FeatureLength, out start, out end)) continue;
                    var writer = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, Overlapped, IntPtr.Zero);
                    if (writer.IsInvalid) { writer.Dispose(); continue; }
                    try { return new PenConnection(new FileStream(writer, FileAccess.Write, 1, true), start, end); }
                    catch { writer.Dispose(); throw; }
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
                if (featureLength < 9 || featureLength > 1020) return false;
                var table = new byte[featureLength];
                table[0] = WaveformReport;
                return ReadFeatureWithDeadline(() => HidD_GetFeature(device, table, table.Length), 1200) &&
                       TryParseWaveforms(table, out opening, out closing);
            }

            // Only run this on the dedicated discovery thread. Drain the timer before
            // returning so cancellation cannot reach the next device's operation.
            internal static bool ReadFeatureWithDeadline(Func<bool> read, int milliseconds)
            {
                const uint cancelSynchronousIoAccess = 1;
                using (var thread = OpenThread(cancelSynchronousIoAccess, false, GetCurrentThreadId()))
                using (var drained = new ManualResetEvent(false))
                {
                    if (thread.IsInvalid) return false;
                    var timer = new Timer(_ => CancelSynchronousIo(thread), null, milliseconds, 100);
                    try { return read(); }
                    finally
                    {
                        if (timer.Dispose(drained)) drained.WaitOne();
                    }
                }
            }

            internal static bool TryParseWaveforms(byte[] table, out byte opening, out byte closing)
            {
                opening = closing = 0;
                const int tableStart = 5;
                if (table == null || table.Length < 9 || table.Length > 1020) return false;
                int slots = (table.Length - tableStart) / 4;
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

            internal bool Send(bool show, byte intensity, int timeoutMs, out int error)
            {
                var report = new byte[] { TriggerReport, 1, intensity, show ? opening : closing, 0, 0, 0 };
                try
                {
                    using (var cancellation = new CancellationTokenSource())
                    {
                        // No managed write buffering. The framework owns the native buffer until completion.
                        Task write = output.WriteAsync(report, 0, report.Length, cancellation.Token);
                        if (write.Wait(timeoutMs)) { error = 0; return true; }
                        write.ContinueWith(failed => Debug.WriteLine(failed.Exception), CancellationToken.None,
                            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                        // The Framework uses CancelIoEx for the specific overlapped write.
                        cancellation.Cancel();
                        error = 1460; // ERROR_TIMEOUT
                        return false;
                    }
                }
                catch (AggregateException failure) { error = failure.GetBaseException().HResult; return false; }
                catch (IOException failure) { error = failure.HResult; return false; }
            }

            public void Dispose() { output.Dispose(); }

            [DllImport("kernel32.dll")]
            private static extern uint GetCurrentThreadId();
            [DllImport("kernel32.dll")]
            private static extern SafeWaitHandle OpenThread(uint access, bool inherit, uint threadId);
            [DllImport("kernel32.dll")]
            private static extern bool CancelSynchronousIo(SafeWaitHandle thread);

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
        }
    }
}
