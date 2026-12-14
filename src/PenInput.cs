using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using TrackpadForceClick;

namespace SurfacePenPeek
{
    internal struct PenSample
    {
        internal Point Position;
        internal bool InRange, InContact, HasPosition, ButtonOrEraser;

        internal bool CanHover { get { return InRange && !InContact && HasPosition && !ButtonOrEraser; } }
    }

    internal enum PenDigitizerAvailability { Unavailable, Absent, ExternalOnly, Present }

    internal struct PenCompatibilitySnapshot
    {
        internal readonly PenDigitizerAvailability Digitizer;
        internal readonly bool RawPacketsSeen, HoverActive, HoverSeen, BackgroundHoverSeen;
        internal readonly string Diagnostic;

        internal PenCompatibilitySnapshot(PenDigitizerAvailability digitizer, bool rawPacketsSeen, bool hoverActive,
            bool hoverSeen, bool backgroundHoverSeen, string diagnostic)
        {
            Digitizer = digitizer;
            RawPacketsSeen = rawPacketsSeen;
            HoverActive = hoverActive;
            HoverSeen = hoverSeen;
            BackgroundHoverSeen = backgroundHoverSeen;
            Diagnostic = diagnostic;
        }
    }

    // Uses a hidden window on the tray message loop. Windows continues to route
    // the pen normally while the tray receives a separate copy of its HID reports.
    internal sealed class PenInput : NativeWindow, IDisposable
    {
        private const ushort DesktopPage = 1, DigitizerPage = 0x0d, IntegratedPen = 2;
        private const uint Remove = 1, InputSink = 0x100, DeviceNotify = 0x2000;
        private const uint RawHid = 2, RidInput = 0x10000003, RidiPreparsedData = 0x20000005;
        private const int Input = 0x00ff, InputDeviceChange = 0x00fe, DisplayChange = 0x007e;
        private const int BackgroundInput = 1;
        private const int PointerDeviceChange = 0x0238, PointerOutOfRange = 0x023a;
        private const int PowerBroadcast = 0x0218, SessionChange = 0x02b1;
        private const uint DesktopSwitch = 0x0020;
        private const int BufferTooSmall = 122, UnobservedRangeTimeout = 3000;
        private const int DeviceRetryMs = 1000;
        private const int ToolWindow = 0x80, NoActivate = 0x08000000;
        private const uint IntegratedPointer = 1, ExternalPointer = 2;
        private const string NoDeviceHandle = "收到笔报告，但 Windows 未提供数字化仪标识。";
        private const string UnusableDescriptor = "已收到笔报告，但数字化仪描述符无法读取或缺少悬停字段";
        private const string LengthMismatch = "笔报告长度与数字化仪描述符不一致";
        private const string WaitingForMapping = "已收到有效笔坐标，正在等待屏幕坐标映射";
        private const string AmbiguousMapping = "检测到多个内置笔数字化仪，Windows 暂未提供此笔的屏幕映射";
        private const string WaitingForCoordinates = "笔在感应范围内，等待有效坐标";
        private static readonly uint HeaderSize = (uint)(8 + 2 * IntPtr.Size);
        private static readonly uint RegistrationSize = (uint)Marshal.SizeOf(typeof(Registration));

        private readonly Action<PenSample> receive;
        private readonly Action<string> status;
        private readonly Action<bool> reset;
        private readonly Dictionary<IntPtr, DeviceProbe> devices = new Dictionary<IntPtr, DeviceProbe>();
        private readonly Native.WinEvent desktopChanged;
        private readonly Timer watchdog = new Timer { Interval = 250 };
        private byte[] buffer = new byte[1024];
        private IntPtr active;
        private IntPtr desktopHook;
        private PenSample last;
        private int lastReport;
        private bool disposed;
        private bool registered, sessionRegistered;
        private string lastStatus;
        private PenDigitizerAvailability digitizerAvailability;
        private bool rawPacketsSeen, hoverSeen, backgroundHoverSeen;
        private string compatibilityDiagnostic = string.Empty;

        // The settings form and this window use the same WinForms message loop.
        internal PenCompatibilitySnapshot Compatibility
        {
            get { return new PenCompatibilitySnapshot(digitizerAvailability, rawPacketsSeen, !disposed && last.CanHover,
                hoverSeen, backgroundHoverSeen, compatibilityDiagnostic); }
        }

        internal void ResetCompatibilityObservation()
        {
            rawPacketsSeen = hoverSeen = backgroundHoverSeen = false;
            compatibilityDiagnostic = string.Empty;
            digitizerAvailability = DetectDigitizerAvailability();
        }

        internal PenInput(Action<PenSample> receive, Action<string> status, Action<bool> reset = null)
        {
            if (receive == null) throw new ArgumentNullException("receive");
            this.receive = receive;
            this.status = status;
            this.reset = reset;
            desktopChanged = delegate { if (!disposed) ResetDevices(); };
            try
            {
                CreateHandle(new CreateParams { Caption = "SurfacePenPeek.Input", ExStyle = ToolWindow | NoActivate });
                if (!RegisterRawInputDevices(new[] { new Registration(InputSink | DeviceNotify, Handle) }, 1, RegistrationSize))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                registered = true;
                RegisterPointerDeviceNotifications(Handle, true);
                sessionRegistered = WTSRegisterSessionNotification(Handle, 0);
                desktopHook = Native.SetWinEventHook(DesktopSwitch, DesktopSwitch, IntPtr.Zero, desktopChanged, 0, 0, 0);
                watchdog.Tick += OnWatchdog;
                ReportDeviceAvailability();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (!disposed)
            {
                switch (message.Msg)
                {
                    case Input:
                        ReadInput(message.LParam, (message.WParam.ToInt64() & 0xff) == BackgroundInput);
                        break;
                    case InputDeviceChange:
                        if (active == message.LParam) EndRange();
                        devices.Remove(message.LParam);
                        RefreshDeviceAvailability();
                        break;
                    case DisplayChange:
                        ResetDevices();
                        break;
                    case PointerDeviceChange:
                        ResetDevices(keepRetained: true);
                        break;
                    case PowerBroadcast:
                        long powerEvent = message.WParam.ToInt64();
                        if (powerEvent == 4 || powerEvent == 7 || powerEvent == 18) ResetDevices(); // suspend, user resume, automatic resume
                        break;
                    case SessionChange:
                        long sessionEvent = message.WParam.ToInt64();
                        if (sessionEvent >= 1 && sessionEvent <= 8) ResetDevices(); // connection, logon, lock and unlock
                        break;
                    case PointerOutOfRange:
                        ObserveRangeExit(message.WParam, message.LParam);
                        break;
                }
            }
            base.WndProc(ref message);
        }

        private void ReadInput(IntPtr rawInput, bool background)
        {
            uint bytes = (uint)buffer.Length;
            uint read = GetRawInputData(rawInput, RidInput, buffer, ref bytes, HeaderSize);
            if (read == uint.MaxValue && Marshal.GetLastWin32Error() == BufferTooSmall)
            {
                bytes = 0;
                if (GetRawInputData(rawInput, RidInput, null, ref bytes, HeaderSize) == uint.MaxValue ||
                    bytes <= buffer.Length || bytes > 262144) return;
                buffer = new byte[bytes];
                read = GetRawInputData(rawInput, RidInput, buffer, ref bytes, HeaderSize);
            }
            int start = (int)HeaderSize + 8;
            if (read == uint.MaxValue || read < start || read > buffer.Length ||
                BitConverter.ToUInt32(buffer, 0) != RawHid) return;

            uint reportLength = BitConverter.ToUInt32(buffer, (int)HeaderSize);
            uint reportCount = BitConverter.ToUInt32(buffer, (int)HeaderSize + 4);
            bool validPacket = reportLength > 0 && reportCount > 0 && reportCount <= (read - start) / reportLength;
            if (validPacket) rawPacketsSeen = true;

            IntPtr handle = IntPtr.Size == 8 ? new IntPtr(BitConverter.ToInt64(buffer, 8)) : new IntPtr(BitConverter.ToInt32(buffer, 8));
            if (handle == IntPtr.Zero)
            {
                compatibilityDiagnostic = NoDeviceHandle;
                Report(NoDeviceHandle);
                return;
            }
            if (!validPacket)
            {
                compatibilityDiagnostic = "Windows 返回的原始笔报告长度或数量无效";
                return;
            }

            DeviceProbe probe;
            int now = Environment.TickCount;
            if (!devices.TryGetValue(handle, out probe) || (probe.Device == null && DeviceRetryDue(now, probe.AttemptedAt)))
            {
                probe = new DeviceProbe(Digitizer.Open(handle), now);
                devices[handle] = probe;
                if (probe.Device == null) Report(UnusableDescriptor);
            }
            Digitizer digitizer = probe.Device;
            if (digitizer == null)
            {
                compatibilityDiagnostic = UnusableDescriptor;
                return;
            }
            if (reportLength != digitizer.ReportLength)
            {
                compatibilityDiagnostic = LengthMismatch;
                Report(LengthMismatch);
                return;
            }

            for (int i = 0; i < reportCount; i++)
            {
                PenSample sample;
                bool hasRawPosition, parseFailed;
                if (digitizer.Read(buffer, start + i * digitizer.ReportLength, out sample, out hasRawPosition, out parseFailed))
                {
                    if (sample.HasPosition) compatibilityDiagnostic = string.Empty;
                    if (sample.CanHover)
                    {
                        hoverSeen = true;
                        backgroundHoverSeen |= background;
                    }
                    else if (sample.InRange && !sample.InContact && !sample.ButtonOrEraser)
                        compatibilityDiagnostic = hasRawPosition ? MappingStatus(digitizer) : WaitingForCoordinates;
                    Accept(handle, digitizer, sample, hasRawPosition);
                }
                else if (parseFailed) compatibilityDiagnostic = "Windows 无法解析笔报告中的悬停字段";
            }
        }

        private void Accept(IntPtr handle, Digitizer digitizer, PenSample sample, bool hasRawPosition)
        {
            if (!sample.InRange)
            {
                if (digitizer.SeenInRange) digitizer.SeenRangeExit = true;
                if (active == handle) EndRange();
                else if (active == IntPtr.Zero && !digitizer.SeenInRange) Report("已收到笔报告，等待笔进入感应范围");
                return;
            }
            if (active != IntPtr.Zero && active != handle) EndRange();

            digitizer.SeenInRange = true;
            lastReport = Environment.TickCount;
            if (!digitizer.SeenRangeExit && !watchdog.Enabled) watchdog.Start();
            if (sample.CanHover) Report("笔尖悬停中");
            else if (sample.InContact) Report("笔尖已接触屏幕");
            else if (sample.ButtonOrEraser) Report("收到侧键或橡皮擦输入");
            else if (hasRawPosition) Report(MappingStatus(digitizer));
            else Report(WaitingForCoordinates);

            bool changed = active == IntPtr.Zero || last.HasPosition != sample.HasPosition ||
                last.InContact != sample.InContact || last.ButtonOrEraser != sample.ButtonOrEraser ||
                (sample.HasPosition && last.Position != sample.Position);
            active = handle;
            last = sample;
            if (changed) receive(sample);
        }

        private void ObserveRangeExit(IntPtr first, IntPtr second)
        {
            DeviceProbe probe;
            if (active == IntPtr.Zero || !devices.TryGetValue(active, out probe) || probe.Device == null) return;
            Digitizer device = probe.Device;
            // The message parameters are sparsely documented. Only trust a match
            // to the already identified raw or Windows pointer-device handle.
            if (!device.MatchesHandle(first) && !device.MatchesHandle(second)) return;
            device.SeenRangeExit = true;
            EndRange();
        }

        private void ResetDevices(bool keepRetained = false)
        {
            bool wasInRange = active != IntPtr.Zero;
            active = IntPtr.Zero;
            last = default(PenSample);
            watchdog.Stop();
            devices.Clear();
            compatibilityDiagnostic = string.Empty;
            if (reset != null) reset(keepRetained);
            else if (wasInRange) receive(last);
            if (registered) ReportDeviceAvailability();
        }

        internal static bool DeviceRetryDue(int now, int attemptedAt)
        {
            return unchecked((uint)(now - attemptedAt)) >= DeviceRetryMs;
        }

        private static string MappingStatus(Digitizer digitizer)
        {
            return digitizer.MappingAmbiguous ? AmbiguousMapping : WaitingForMapping;
        }

        private void OnWatchdog(object sender, EventArgs args)
        {
            // Some devices only report movement. Once explicit lift-off has
            // worked, keep a still pen in range until its next explicit exit.
            if (active == IntPtr.Zero || unchecked((uint)(Environment.TickCount - lastReport)) < UnobservedRangeTimeout) return;
            EndRange("3 秒未收到笔报告，已结束悬停");
        }

        private void EndRange(string message = "笔已离开感应范围")
        {
            if (active == IntPtr.Zero) return;
            active = IntPtr.Zero;
            last = default(PenSample);
            watchdog.Stop();
            receive(last);
            Report(message);
        }

        private void Report(string message)
        {
            if (status == null || message == lastStatus) return;
            lastStatus = message;
            status(message);
        }

        private void RefreshDeviceAvailability()
        {
            if (!registered) return;
            if (devices.Count == 0) ReportDeviceAvailability();
            else digitizerAvailability = DetectDigitizerAvailability();
        }

        private void ReportDeviceAvailability()
        {
            digitizerAvailability = DetectDigitizerAvailability();
            switch (digitizerAvailability)
            {
                case PenDigitizerAvailability.Present:
                    Report("已检测到内置笔数字化仪，正在等待后台笔报告");
                    break;
                case PenDigitizerAvailability.ExternalOnly:
                    Report("Windows 仅检测到外置笔数字化仪，悬停预览使用内置数字化仪");
                    break;
                case PenDigitizerAvailability.Absent:
                    Report("Windows 暂未检测到内置笔数字化仪，正在等待设备");
                    break;
                default:
                    Report("暂无法读取 Windows 笔设备列表，正在等待笔报告");
                    break;
            }
        }

        private static PenDigitizerAvailability DetectDigitizerAvailability()
        {
            var pointers = ReadPointerDevices();
            if (pointers == null) return PenDigitizerAvailability.Unavailable;
            bool external = false;
            foreach (PointerDeviceInfo pointer in pointers)
            {
                if (pointer.Device == IntPtr.Zero) continue;
                if (pointer.Type == IntegratedPointer) return PenDigitizerAvailability.Present;
                external |= pointer.Type == ExternalPointer;
            }
            return external ? PenDigitizerAvailability.ExternalOnly : PenDigitizerAvailability.Absent;
        }

        private static PointerDeviceInfo[] ReadPointerDevices()
        {
            uint count = 0;
            if (!GetPointerDevices(ref count, null) || count > 128) return null;
            var pointers = new PointerDeviceInfo[count];
            if (count == 0) return pointers;
            if (!GetPointerDevices(ref count, pointers) || count > pointers.Length) return null;
            if (count != pointers.Length) Array.Resize(ref pointers, (int)count);
            return pointers;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            watchdog.Dispose();
            if (desktopHook != IntPtr.Zero) Native.UnhookWinEvent(desktopHook);
            if (sessionRegistered) WTSUnRegisterSessionNotification(Handle);
            if (registered)
                RegisterRawInputDevices(new[] { new Registration(Remove, IntPtr.Zero) }, 1, RegistrationSize);
            if (Handle != IntPtr.Zero) DestroyHandle();
        }

        private struct DeviceProbe
        {
            internal readonly Digitizer Device;
            internal readonly int AttemptedAt;

            internal DeviceProbe(Digitizer device, int attemptedAt)
            {
                Device = device;
                AttemptedAt = attemptedAt;
            }
        }

        private sealed class Digitizer
        {
            private readonly IntPtr rawDevice;
            private readonly byte[] descriptor;
            private readonly byte[] report;
            private readonly HidData[] values;
            private readonly Dictionary<byte, ReportLayout> layouts;
            private bool hasMapping;
            private Rect display;
            private Rotation rotation;
            private IntPtr pointerDevice;
            private int lastMappingLookup;
            private bool attemptedMapping;

            internal int ReportLength { get { return report.Length; } }
            internal bool SeenInRange, SeenRangeExit, MappingAmbiguous;

            private Digitizer(IntPtr rawDevice, byte[] descriptor, int size, int maxData, Dictionary<byte, ReportLayout> layouts)
            {
                this.rawDevice = rawDevice;
                this.descriptor = descriptor;
                this.layouts = layouts;
                report = new byte[size];
                values = new HidData[maxData];
            }

            internal static Digitizer Open(IntPtr device)
            {
                uint bytes = 0;
                if (GetRawInputDeviceInfo(device, RidiPreparsedData, null, ref bytes) == uint.MaxValue || bytes == 0 || bytes > 1048576) return null;
                var descriptor = new byte[bytes];
                if (GetRawInputDeviceInfo(device, RidiPreparsedData, descriptor, ref bytes) == uint.MaxValue) return null;

                HidCaps caps;
                if (HidP_GetCaps(descriptor, out caps) < 0 || caps.UsagePage != DigitizerPage || caps.Usage != IntegratedPen ||
                    caps.InputReportLength == 0 || caps.ButtonCaps > 4096 || caps.ValueCaps > 4096) return null;
                uint maxData = HidP_MaxDataListLength(0, descriptor);
                if (maxData == 0 || maxData > 8192) return null;

                var layouts = new Dictionary<byte, ReportLayout>();
                ushort valueCount = caps.ValueCaps, buttonCount = caps.ButtonCaps;
                var values = new Capability[valueCount];
                var buttons = new Capability[buttonCount];
                if ((valueCount > 0 && HidP_GetValueCaps(0, values, ref valueCount, descriptor) < 0) ||
                    (buttonCount > 0 && HidP_GetButtonCaps(0, buttons, ref buttonCount, descriptor) < 0)) return null;
                AddCapabilities(layouts, values, valueCount, false);
                AddCapabilities(layouts, buttons, buttonCount, true);

                foreach (ReportLayout layout in layouts.Values)
                {
                    if (layout.IsPen) return new Digitizer(device, descriptor, caps.InputReportLength, (int)maxData, layouts);
                }
                return null;
            }

            private static void AddCapabilities(Dictionary<byte, ReportLayout> layouts, Capability[] caps, int count, bool buttons)
            {
                for (int i = 0; i < count; i++)
                {
                    Capability cap = caps[i];
                    if (cap.Alias != 0 || (cap.Page != DesktopPage && cap.Page != DigitizerPage)) continue;
                    ReportLayout layout;
                    if (!layouts.TryGetValue(cap.ReportId, out layout))
                    {
                        layout = new ReportLayout();
                        layouts.Add(cap.ReportId, layout);
                    }
                    if (cap.Page == DesktopPage && !buttons && cap.Absolute != 0 && cap.LogicalMin < cap.LogicalMax &&
                        cap.BitSize > 0 && cap.BitSize <= 32)
                    {
                        if (layout.X == null && cap.Covers(0x30)) layout.X = new Axis(cap, 0x30);
                        if (layout.Y == null && cap.Covers(0x31)) layout.Y = new Axis(cap, 0x31);
                    }
                    if (cap.Page == DigitizerPage)
                    {
                        if (layout.Range < 0 && cap.Covers(0x32)) layout.Range = cap.Index(0x32);
                        if (layout.Tip < 0 && cap.Covers(0x42)) layout.Tip = cap.Index(0x42);
                        if (layout.Barrel < 0 && cap.Covers(0x44)) layout.Barrel = cap.Index(0x44);
                        if (layout.Invert < 0 && cap.Covers(0x3c)) layout.Invert = cap.Index(0x3c);
                        if (layout.Eraser < 0 && cap.Covers(0x45)) layout.Eraser = cap.Index(0x45);
                        if (layout.SecondBarrel < 0 && cap.Covers(0x5a)) layout.SecondBarrel = cap.Index(0x5a);
                    }
                }
            }

            internal bool Read(byte[] buffer, int start, out PenSample sample, out bool hasRawPosition, out bool parseFailed)
            {
                sample = default(PenSample);
                hasRawPosition = parseFailed = false;
                ReportLayout layout;
                if (!layouts.TryGetValue(buffer[start], out layout) || !layout.IsPen) return false;
                Buffer.BlockCopy(buffer, start, report, 0, report.Length);
                uint count = (uint)values.Length;
                if (HidP_GetData(0, values, ref count, descriptor, report, (uint)report.Length) < 0 || count > values.Length)
                {
                    parseFailed = true;
                    return false;
                }

                double x = -1, y = -1;
                for (int i = 0; i < count; i++)
                {
                    HidData value = values[i];
                    int index = value.Index;
                    if (index == layout.X.Index) x = layout.X.Normalize(value.Value);
                    else if (index == layout.Y.Index) y = layout.Y.Normalize(value.Value);
                    else if (index == layout.Range) sample.InRange = (value.Value & 1) != 0;
                    else if (index == layout.Tip) sample.InContact = (value.Value & 1) != 0;
                    else if (index == layout.Barrel || index == layout.Invert || index == layout.Eraser || index == layout.SecondBarrel)
                        sample.ButtonOrEraser |= (value.Value & 1) != 0;
                }
                // A contact report cannot represent a hover, even if a digitizer
                // omitted its range flag on this one sample.
                sample.InRange |= sample.InContact;
                hasRawPosition = x >= 0 && y >= 0;
                if (sample.InRange && hasRawPosition && ResolveMapping())
                {
                    sample.Position = ToScreen(x, y, display, rotation);
                    sample.HasPosition = true;
                }
                return true;
            }

            internal bool MatchesHandle(IntPtr reported)
            {
                return reported != IntPtr.Zero && (reported == rawDevice || reported == pointerDevice);
            }

            private bool ResolveMapping()
            {
                if (hasMapping) return true;
                int now = Environment.TickCount;
                if (attemptedMapping && !DeviceRetryDue(now, lastMappingLookup)) return false;
                attemptedMapping = true;
                lastMappingLookup = now;

                PointerDeviceInfo info;
                MappingAmbiguous = false;
                if ((!GetPointerDevice(rawDevice, out info) || info.Type != IntegratedPointer) &&
                    !GetSoleIntegratedPointer(out info, out MappingAmbiguous))
                    return false;
                pointerDevice = info.Device;
                Rect digitizer;
                if (!GetPointerDeviceRects(info.Device, out digitizer, out display)) return false;
                rotation = info.Orientation;
                hasMapping = display.Right > display.Left && display.Bottom > display.Top &&
                    rotation >= Rotation.Identity && rotation <= Rotation.Clockwise270;
                return hasMapping;
            }

            private static bool GetSoleIntegratedPointer(out PointerDeviceInfo match, out bool ambiguous)
            {
                match = default(PointerDeviceInfo);
                ambiguous = false;
                var pointers = ReadPointerDevices();
                if (pointers == null) return false;
                foreach (PointerDeviceInfo pointer in pointers)
                {
                    if (pointer.Type != IntegratedPointer || pointer.Device == IntPtr.Zero) continue;
                    if (match.Device != IntPtr.Zero) { ambiguous = true; return false; }
                    match = pointer;
                }
                return match.Device != IntPtr.Zero;
            }
        }

        internal static Point ToScreen(double x, double y, Rect display, Rotation rotation)
        {
            // Raw HID coordinates follow the digitizer's natural axes. The
            // clockwise panel orientation rotates those axes into desktop space.
            double rotatedX = x, rotatedY = y;
            switch (rotation)
            {
                case Rotation.Clockwise90: rotatedX = 1 - y; rotatedY = x; break;
                case Rotation.Clockwise180: rotatedX = 1 - x; rotatedY = 1 - y; break;
                case Rotation.Clockwise270: rotatedX = y; rotatedY = 1 - x; break;
            }
            return new Point(display.Left + (int)Math.Round(rotatedX * (display.Right - display.Left - 1)),
                display.Top + (int)Math.Round(rotatedY * (display.Bottom - display.Top - 1)));
        }

        private sealed class ReportLayout
        {
            internal Axis X, Y;
            internal int Range = -1, Tip = -1, Barrel = -1, Invert = -1, Eraser = -1, SecondBarrel = -1;
            internal bool IsPen { get { return X != null && Y != null && Range >= 0 && Tip >= 0; } }
        }

        internal sealed class Axis
        {
            internal readonly int Index;
            private readonly int minimum, maximum, bits;

            internal Axis(Capability cap, ushort usage)
            {
                Index = cap.Index(usage);
                minimum = cap.LogicalMin;
                maximum = cap.LogicalMax;
                bits = cap.BitSize;
            }

            internal double Normalize(uint raw)
            {
                long coordinate = raw & ((1L << bits) - 1);
                if (minimum < 0 && (raw & (1u << (bits - 1))) != 0)
                    coordinate -= 1L << bits;
                if (coordinate < minimum || coordinate > maximum) return -1;
                return (coordinate - minimum) / (double)((long)maximum - minimum);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Registration
        {
            public ushort Page, Usage;
            public uint Flags;
            public IntPtr Target;

            internal Registration(uint flags, IntPtr target)
            {
                Page = DigitizerPage; Usage = IntegratedPen; Flags = flags; Target = target;
            }
        }

        [StructLayout(LayoutKind.Explicit, Size = 64)]
        private struct HidCaps
        {
            [FieldOffset(0)] public ushort Usage;
            [FieldOffset(2)] public ushort UsagePage;
            [FieldOffset(4)] public ushort InputReportLength;
            [FieldOffset(46)] public ushort ButtonCaps;
            [FieldOffset(48)] public ushort ValueCaps;
        }

        // The Windows SDK's HIDP_VALUE_CAPS and HIDP_BUTTON_CAPS share the
        // report identity and usage/data-index fields. Only values have axis limits.
        [StructLayout(LayoutKind.Explicit, Size = 72)]
        internal struct Capability
        {
            [FieldOffset(0)] public ushort Page;
            [FieldOffset(2)] public byte ReportId;
            [FieldOffset(3)] public byte Alias;
            [FieldOffset(12)] public byte IsRange;
            [FieldOffset(15)] public byte Absolute;
            [FieldOffset(18)] public ushort BitSize;
            [FieldOffset(40)] public int LogicalMin;
            [FieldOffset(44)] public int LogicalMax;
            [FieldOffset(56)] public ushort UsageMin;
            [FieldOffset(58)] public ushort UsageMax;
            [FieldOffset(68)] public ushort DataIndex;

            internal bool Covers(ushort usage)
            {
                return IsRange == 0 ? usage == UsageMin : usage >= UsageMin && usage <= UsageMax;
            }

            internal int Index(ushort usage) { return DataIndex + usage - UsageMin; }
        }

        [StructLayout(LayoutKind.Explicit, Size = 8)]
        private struct HidData
        {
            [FieldOffset(0)] public ushort Index;
            [FieldOffset(4)] public uint Value;
        }

        internal enum Rotation : uint { Identity = 1, Clockwise90, Clockwise180, Clockwise270 }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PointerDeviceInfo
        {
            public Rotation Orientation;
            public IntPtr Device;
            public uint Type;
            public IntPtr Monitor;
            public uint StartingCursorId;
            public ushort MaxActiveContacts;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 520)] public string ProductString;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(Registration[] devices, uint count, uint size);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputData(IntPtr input, uint command, [Out] byte[] data, ref uint size, uint headerSize);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", SetLastError = true)]
        private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, [Out] byte[] data, ref uint size);
        [DllImport("user32.dll")]
        private static extern bool RegisterPointerDeviceNotifications(IntPtr window, bool notifyRange);
        [DllImport("user32.dll")]
        private static extern bool GetPointerDevice(IntPtr device, out PointerDeviceInfo info);
        [DllImport("user32.dll")]
        private static extern bool GetPointerDevices(ref uint count, [Out] PointerDeviceInfo[] devices);
        [DllImport("user32.dll")]
        private static extern bool GetPointerDeviceRects(IntPtr device, out Rect digitizer, out Rect display);
        [DllImport("wtsapi32.dll")]
        private static extern bool WTSRegisterSessionNotification(IntPtr window, uint flags);
        [DllImport("wtsapi32.dll")]
        private static extern bool WTSUnRegisterSessionNotification(IntPtr window);
        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(byte[] descriptor, out HidCaps caps);
        [DllImport("hid.dll")]
        private static extern uint HidP_MaxDataListLength(int type, byte[] descriptor);
        [DllImport("hid.dll")]
        private static extern int HidP_GetValueCaps(int type, [Out] Capability[] caps, ref ushort count, byte[] descriptor);
        [DllImport("hid.dll")]
        private static extern int HidP_GetButtonCaps(int type, [Out] Capability[] caps, ref ushort count, byte[] descriptor);
        [DllImport("hid.dll")]
        private static extern int HidP_GetData(int type, [Out] HidData[] values, ref uint count, byte[] descriptor, byte[] data, uint length);
    }
}
