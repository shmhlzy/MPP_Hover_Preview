using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using TrackpadForceClick;
using DependencyObject = System.Windows.DependencyObject;
using PreviewButton = System.Windows.Controls.Button;
using PreviewImage = System.Windows.Controls.Image;
using TextBlock = System.Windows.Controls.TextBlock;

namespace SurfacePenPeek
{
    internal static class Checks
    {
        private static int passed;

        [STAThread]
        private static int Main(string[] args)
        {
            TrackpadForceClick.StandalonePreview.RememberImage();
            if (args.Length == 1 && args[0].EndsWith(".waitfixture", StringComparison.Ordinal) &&
                System.IO.Path.GetFileName(args[0]).StartsWith("PreviewSync-test-", StringComparison.Ordinal))
            { System.Threading.Thread.Sleep(12000); return 0; }
            if (args.Length == 1 && args[0] == "--sync-preview")
            {
                try
                {
                    TrackpadForceClick.LocalPreviewChecks.FallbackRules();
                    TrackpadForceClick.OfficeFormChecks.Run();
                    TrackpadForceClick.PreviewSyncChecks.Run();
                    TrackpadForceClick.PreviewSyncChecks.Metafile();
                    return 0;
                }
                catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            }
            if (args.Length == 1 && (args[0] == "--peek-buttons" || args[0] == "--peek-handoff" || args[0] == "--peek-installed"))
            {
                try
                {
                    System.Windows.Forms.Application.EnableVisualStyles();
                    if (args[0] == "--peek-buttons") TrackpadForceClick.LocalPreviewChecks.PeekMatrix();
                    else TrackpadForceClick.LocalPreviewChecks.HandoffSmoke(args[0] == "--peek-installed");
                    return 0;
                }
                catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            }
            if (TrackpadForceClick.DesktopPreviewWorker.RunIfRequested(args) ||
                TrackpadForceClick.MetafilePreviewWorker.RunIfRequested(args)) return Environment.ExitCode;
            if (LocalPreviewPdf.RunWorkerIfRequested(args) || LocalPreviewDwg.RunWorkerIfRequested(args))
                return Environment.ExitCode;
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (args.Length == 1 && args[0] == "--startup-registry")
                {
                    CheckStartupRegistration();
                    Console.WriteLine("SurfacePenPeek startup: {0} checks passed.", passed);
                    return 0;
                }
                if (args.Length == 2 && args[0] == "--verify-bundled-sevenzip")
                {
                    Expect(PreviewToolPolicy.VerifyBundledSevenZip(args[1]), "bundled 7-Zip matches the executable's embedded digests");
                    Console.WriteLine("SurfacePenPeek bundled 7-Zip verified.");
                    return 0;
                }
                if (args.Length == 3 && args[0] == "--hover-search-smoke")
                {
                    LocalPreviewChecks.SearchSmoke(args[1], args[2]);
                    return 0;
                }
                if (args.Length == 2 && args[0] == "--image-limit-smoke")
                {
                    LocalPreviewChecks.ImageLimitSmoke(Path.GetFullPath(args[1]), CheckImageHover);
                    Console.WriteLine("SurfacePenPeek image hover: {0} checks passed.", passed);
                    return 0;
                }
                if (args.Length == 1 && args[0] == "--haptic-io-smoke")
                {
                    CheckHapticReadDeadline();
                    Console.WriteLine("SurfacePenPeek HID read deadline: {0} checks passed.", passed);
                    return 0;
                }
                if (args.Length == 2 && args[0] == "--settings-link-smoke")
                {
                    bool rejected = false;
                    try { SettingsFile.VerifyPath(args[1], true); }
                    catch (UnauthorizedAccessException) { rejected = true; }
                    Expect(rejected, "strict settings access refuses the redirected ancestor");
                    Console.WriteLine("SurfacePenPeek redirected settings path refused.");
                    return 0;
                }
                CheckDwell();
                CheckPenInput();
                CheckHapticWaveforms();
                CheckCloseTriggers();
                CheckCancellation();
                CheckSettings();
                CheckSettingsDpi();
                CheckCompatibilityStates();
                CheckArchiveFallback();
                CheckCloudAvailability();
                passed += CommonPickerSelectionChecks.Run();
                passed += ExplorerIdentityChecks.Run();
                passed += SelectionWakeChecks.Run();
                passed += SlowShellChecks.Run();
                passed += PreviewLimitChecks.Run();
                passed += LocalPreviewChecks.Run();
                passed += LocalPreviewChecks.RunLargeOffice();
                passed += LocalPreviewChecks.RunFormattedOffice();
                passed += AddedPreviewChecks.Run();
                passed += LocalPreviewChecks.RunNetwork();
                passed += LocalPreviewChecks.RunCad();
                Expect(LocalPreviewDwg.WorkerFailure(new UnauthorizedAccessException(), true) == LocalPreviewIssue.NetworkUnreadable &&
                    LocalPreviewDwg.WorkerFailure(new IOException("fixture sharing conflict", unchecked((int)0x80070020)), true) ==
                        LocalPreviewIssue.NetworkUnreadable, "remote DWG worker preserves file access and sharing failures");
                Expect(LocalPreviewDwg.WorkerFailure(new InvalidDataException(), true) == LocalPreviewIssue.DwgRenderFailed &&
                    LocalPreviewDwg.WorkerFailure(new UnauthorizedAccessException(), false) == LocalPreviewIssue.DwgRenderFailed,
                    "the DWG worker keeps parser and local rendering errors distinct from network failures");
                passed += LocalPreviewChecks.RunCadViews();
                passed += LocalPreviewChecks.RunSearchLists();
                passed += LocalPreviewChecks.RunImageLimits();
                passed += LocalPreviewChecks.RunVisio();
                bool hoverFormats = args.Length == 2 && args[0] == "--hover-formats-smoke";
                passed += LocalPreviewChecks.RunTemplates(hoverFormats ? (Action<string>)CheckRenderedHover : null);
                passed += LocalPreviewChecks.RunPowerPoint();
                passed += PreviewDpiChecks.Run();
                CheckVisioIntegration(args.Length == 2 && args[0] == "--hover-visio-smoke" ? Path.GetFullPath(args[1]) : null);
                if (args.Length == 1 && args[0] == "--hover-cloud-smoke") CheckCloudHover();
                if (args.Length == 1 && args[0] == "--hover-rich-document-smoke") CheckRichDocumentHover();
                if (args.Length == 1 && args[0] == "--office-preview-smoke") LocalPreviewChecks.FormattedOfficeWindowSmoke();
                if (args.Length == 1 && args[0] == "--network-preview-isolation") LocalPreviewChecks.RunNetworkIsolationSmoke();
                if (hoverFormats) CheckCadHover(Path.GetFullPath(args[1]));
                if (args.Length == 2 && args[0] == "--panel-image") DrawPanel(args[1]);
                if (args.Length == 2 && args[0] == "--compatibility-image") DrawCompatibility(args[1]);
                Console.WriteLine("SurfacePenPeek: {0} checks passed.", passed);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }

        private static void CheckDwell()
        {
            var dwell = new HoverDwell(HoverSettings.DefaultDelay, point => 96);
            var one = new Point(-420, 180);
            var nearby = new Point(-417, 184);
            var two = new Point(-300, 200);
            Expect(!dwell.TryTrigger(800), "no trigger before in-range sample");
            Expect(!dwell.Track(one, 1000) && dwell.IsWaiting, "starts a candidate");
            Expect(!dwell.Track(nearby, 1250) && !dwell.TryTrigger(1449), "jitter preserves dwell and waits 450 ms");
            Expect(dwell.TryTrigger(1450) && !dwell.IsWaiting, "default threshold");
            Expect(!dwell.TryTrigger(2000), "one launch per hold");
            Expect(dwell.Track(two, 2100) && !dwell.TryTrigger(2549), "moving away cancels the request and starts a fresh dwell");
            Expect(dwell.TryTrigger(2550), "new item opens with its own deadline");
            Expect(dwell.Track(null, 2600), "pen lift or contact closes a preview");
            Expect(!dwell.IsWaiting && !dwell.TryTrigger(9999), "no delayed open after lift");
            dwell.Track(one, 10000);
            dwell.Track(two, 10440);
            Expect(!dwell.TryTrigger(10450), "sweeping across projects restarts the deadline");
            Expect(!dwell.Track(null, 10500) && !dwell.TryTrigger(11000), "pending dwell cancels without an open preview");
            dwell.SetDelay(800);
            dwell.Track(one, 12000);
            Expect(!dwell.TryTrigger(12799) && dwell.TryTrigger(12800), "custom threshold applies");

            var scaled = new HoverDwell(450, point => 192);
            scaled.Track(one, 0);
            Expect(!scaled.Track(new Point(one.X + 18, one.Y), 250) && scaled.TryTrigger(450),
                "200% DPI scales the initial dwell tolerance");
            var drifting = new Point(one.X + 26, one.Y);
            Expect(!scaled.Track(drifting, 460, true), "pending lookup tolerates small movement");
            Expect(scaled.Track(drifting, 470) && scaled.IsWaiting,
                "when the lookup closes a moved pen can begin a new dwell");
            Expect(scaled.TryTrigger(920) && scaled.Track(null, 925, true), "lift always cancels a pending lookup");
        }

        private static void CheckPenInput()
        {
            var capability = new PenInput.Capability {
                UsageMin = 0x30, UsageMax = 0x31, IsRange = 1, DataIndex = 10,
                BitSize = 12, LogicalMin = -1000, LogicalMax = 1000
            };
            var axis = new PenInput.Axis(capability, 0x31);
            Expect(capability.Covers(0x30) && !capability.Covers(0x32) && axis.Index == 11, "ranged HID data index");
            Expect(axis.Normalize(0xe0c) == 0.25 && axis.Normalize(0) == 0.5 &&
                axis.Normalize(1000) == 1 && axis.Normalize(1100) < 0, "signed 12-bit axis and out-of-range reports");
            capability.BitSize = 32;
            capability.LogicalMin = int.MinValue;
            capability.LogicalMax = int.MaxValue;
            axis = new PenInput.Axis(capability, 0x30);
            Expect(axis.Normalize(0x80000000) == 0 && axis.Normalize(0x7fffffff) == 1, "signed 32-bit axis without overflow");
            var display = new PenInput.Rect { Left = -200, Top = -50, Right = 0, Bottom = 50 };
            Expect(PenInput.ToScreen(0, 0, display, PenInput.Rotation.Identity) == new Point(-200, -50) &&
                PenInput.ToScreen(0, 0, display, PenInput.Rotation.Clockwise90) == new Point(-1, -50) &&
                PenInput.ToScreen(0, 0, display, PenInput.Rotation.Clockwise180) == new Point(-1, 49) &&
                PenInput.ToScreen(0, 0, display, PenInput.Rotation.Clockwise270) == new Point(-200, 49),
                "four display rotations preserve negative monitor coordinates");
            Expect(!PenInput.DeviceRetryDue(999, 0) && PenInput.DeviceRetryDue(1000, 0) &&
                PenInput.DeviceRetryDue(int.MinValue + 499, int.MaxValue - 500),
                "descriptor retries respect the delay across tick-count wrap");
            var resets = new List<bool>();
            using (var input = new PenInput(sample => { }, null, keepRetained => resets.Add(keepRetained)))
            {
                resets.Clear();
                SendMessage(input.Handle, 0x0218, new IntPtr(0xA), IntPtr.Zero); // PBT_APMPOWERSTATUSCHANGE
                SendMessage(input.Handle, 0x0218, new IntPtr(0x10000000aL), IntPtr.Zero);
                Expect(resets.Count == 0, "power status, including an unrelated high word, leaves hover state intact");
                SendMessage(input.Handle, 0x0218, new IntPtr(4), IntPtr.Zero); // PBT_APMSUSPEND
                SendMessage(input.Handle, 0x0218, new IntPtr(18), IntPtr.Zero); // PBT_APMRESUMEAUTOMATIC
                SendMessage(input.Handle, 0x02B1, new IntPtr(7), IntPtr.Zero); // WTS_SESSION_LOCK
                SendMessage(input.Handle, 0x02B1, new IntPtr(8), IntPtr.Zero); // WTS_SESSION_UNLOCK
                Expect(resets.Count == 4 && !resets.Contains(true), "suspend, resume, lock and unlock close any retained preview");
                SendMessage(input.Handle, 0x0238, IntPtr.Zero, IntPtr.Zero); // WM_POINTERDEVICECHANGE
                Expect(resets.Count == 5 && resets[4], "transient pointer device changes preserve a retained preview");
            }
        }

        private static void CheckHapticWaveforms()
        {
            var table = new byte[5 + 3 * 4];
            table[0] = 0x42;
            table[5] = table[7] = table[9] = 1;
            table[11] = 0x03; table[12] = 0x10; // click
            table[13] = 0x08; table[14] = 0x10; // hover
            table[15] = 0x07; table[16] = 0x10; // release
            byte opening, closing;
            Expect(PenHaptics.PenConnection.TryParseWaveforms(table, out opening, out closing) &&
                opening == 4 && closing == 5, "prefer the advertised hover and release waveforms");
            table[7] = table[9] = 0;
            Expect(PenHaptics.PenConnection.TryParseWaveforms(table, out opening, out closing) &&
                opening == 3 && closing == 3, "unadvertised slots fall back to click");
            Expect(!PenHaptics.PenConnection.TryParseWaveforms(new byte[8], out opening, out closing),
                "incomplete waveform report is ignored");
        }

        private static void CheckCloseTriggers()
        {
            var hover = new PenSample { InRange = true, HasPosition = true };
            var contact = new PenSample { InRange = true, InContact = true, HasPosition = true };
            var unknownPosition = new PenSample { InRange = true };
            var outside = default(PenSample);
            var tracker = new PreviewCloseTracker();

            tracker.Begin(hover);
            var move = tracker.Observe(hover, false);
            Expect(move == CloseTrigger.MoveAway, "leaving the icon does not count as lifting or contact");
            Expect(tracker.Observe(hover, false) == CloseTrigger.None, "movement outside the icon fires only once");
            var liftAfterMove = tracker.Observe(outside, null);
            Expect(liftAfterMove == CloseTrigger.Lift, "lifting still fires after move-away was kept");

            tracker.Begin(hover);
            var touch = tracker.Observe(contact, true);
            Expect(touch == CloseTrigger.Touch, "first contact has an independent close event");
            Expect(tracker.Observe(contact, true) == CloseTrigger.None, "continued contact does not repeat");
            Expect(tracker.Observe(hover, true) == CloseTrigger.None, "return to hover stays in sensing range");
            Expect(tracker.Observe(outside, null) == CloseTrigger.Lift, "lifting still fires after contact was kept");

            tracker.Begin(hover);
            Expect(tracker.Observe(unknownPosition, null) == CloseTrigger.None, "a missing coordinate is not a move-away");
            Expect(tracker.Observe(contact, false) == (CloseTrigger.Touch | CloseTrigger.MoveAway), "contact outside the icon can raise both events");
            tracker.Observe(outside, null);
            Expect(tracker.Observe(hover, false) == CloseTrigger.None, "returning out of the origin is a new hover, not a move-away");
            Expect(tracker.Observe(hover, true) == CloseTrigger.None, "returning inside the origin rearms move-away");
            Expect(tracker.Observe(hover, false) == CloseTrigger.MoveAway, "move-away can fire on a later departure");
            Expect((move & CloseTrigger.Lift) == 0 && (liftAfterMove & CloseTrigger.Lift) != 0,
                "with lift-only enabled, moving keeps the preview and lifting closes it");
            tracker.Begin(hover);
            Expect(tracker.Observe(contact, true, true) == CloseTrigger.None, "pen can tap the retained preview's controls");
            Expect(tracker.Observe(hover, true, true) == CloseTrigger.None, "lifting from a control can continue hovering in the retained preview");
            Expect(tracker.Observe(contact, false) == (CloseTrigger.Touch | CloseTrigger.MoveAway), "a later pen tap outside still applies the close rules");
            tracker.Begin(hover);
            tracker.Observe(outside, null);
            Expect(tracker.Observe(hover, true, true) == CloseTrigger.None &&
                tracker.Observe(contact, false, true) == CloseTrigger.None &&
                tracker.Observe(hover, false) == CloseTrigger.None,
                "operating and leaving a retained window after lifting does not arm move-away");
            tracker.Begin(hover);
            Expect(tracker.Observe(hover, false, true) == CloseTrigger.None &&
                tracker.Observe(hover, false) == CloseTrigger.None,
                "moving from a source into the retained window consumes the departure");
            Expect(tracker.Observe(hover, true) == CloseTrigger.None &&
                tracker.Observe(hover, false) == CloseTrigger.MoveAway, "returning to the real file still rearms move-away");
        }

        private static void CheckHapticReadDeadline()
        {
            using (var server = new AnonymousPipeServerStream(PipeDirection.In))
            using (var client = new AnonymousPipeClientStream(PipeDirection.Out, server.ClientSafePipeHandle))
            {
                bool issued = false;
                int nativeError = 0;
                Exception fault = null;
                var worker = new Thread(() => {
                    try
                    {
                        PenHaptics.PenConnection.ReadFeatureWithDeadline(() => {
                            issued = true;
                            int read;
                            if (!ReadFile(server.SafePipeHandle, new byte[1], 1, out read, IntPtr.Zero))
                                nativeError = Marshal.GetLastWin32Error();
                            return false;
                        }, 120);
                    }
                    catch (Exception error) { fault = error; }
                }) { IsBackground = true };
                worker.Start();
                bool completed = worker.Join(2000);
                if (!completed)
                {
                    client.Dispose();
                    worker.Join(1000);
                }
                Expect(completed && fault == null && issued && nativeError == 995,
                    string.Format("the dedicated thread cancels a blocked synchronous read (finished={0}, read={1}, error={2}, fault={3})",
                        completed, issued, nativeError, fault));
            }
            Expect(PenHaptics.DescribeSendError(1460) == "1460" &&
                PenHaptics.DescribeSendError(unchecked((int)0x80070005)) == "0x80070005", "feedback errors distinguish Win32 and HRESULT values");
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(SafePipeHandle pipe, [Out] byte[] buffer, int length, out int count, IntPtr overlapped);

        private static void CheckCancellation()
        {
            var point = new Point(120, 80);
            var request = new HoverPosition(point);
            Expect(request.Read() == point, "worker receives current pen position");
            point.Offset(2, 3);
            request.Move(point);
            Expect(request.Read() == point, "worker can revalidate latest point");
            request.End();
            request.Move(Point.Empty);
            Expect(!request.Read().HasValue, "cancelled asynchronous request never revives");

            var sample = new PenSample { InRange = true, HasPosition = true };
            Expect(sample.CanHover, "in-range tip up can preview");
            sample.InContact = true;
            Expect(!sample.CanHover, "contact does not trigger");
            sample.InContact = false;
            sample.ButtonOrEraser = true;
            Expect(!sample.CanHover, "button or eraser does not trigger");
            Expect(!default(PenSample).CanHover, "range loss does not trigger");
        }

        private static void CheckSettings()
        {
            string path = Path.Combine(Path.GetTempPath(), "SurfacePenPeek-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                var defaults = HoverSettings.Load(path);
                Expect(defaults.Delay == 450 && defaults.Haptics && defaults.AutoClose == CloseTrigger.All,
                    "old default behavior remains the default for all three triggers");
                File.WriteAllLines(path, new[] { "HoverDelayMs=650", "Haptics=False" });
                var legacy = HoverSettings.Load(path);
                Expect(legacy.Delay == 650 && !legacy.Haptics && legacy.AutoClose == CloseTrigger.All &&
                    legacy.OpeningStrength == 85 && legacy.ClosingStrength == 85, "0.1 settings load with default new options");
                Expect(!defaults.CloseRetainedOnFocusLoss && !legacy.CloseRetainedOnFocusLoss,
                    "focus dismissal is opt-in for new and existing settings");
                defaults.Delay = 625;
                defaults.Haptics = false;
                defaults.OpeningStrength = 55;
                defaults.ClosingStrength = 0;
                defaults.AutoClose = CloseTrigger.Lift | CloseTrigger.MoveAway;
                defaults.CloseRetainedOnFocusLoss = true;
                defaults.Save(path);
                var saved = HoverSettings.Load(path);
                Expect(saved.Delay == 625 && !saved.Haptics && saved.OpeningStrength == 55 && saved.ClosingStrength == 0 &&
                    saved.AutoClose == (CloseTrigger.Lift | CloseTrigger.MoveAway), "settings preserve separate strengths and a mixed mask");
                Expect(saved.CloseRetainedOnFocusLoss, "focus dismissal persists independently of pen triggers");
                saved.Delay = 1200;
                saved.Save(path);
                Expect(HoverSettings.Load(path).Delay == 1200, "subsequent update replaces settings");
                File.WriteAllLines(path, new[] { "HoverDelayMs=99999", "Haptics=invalid", "AutoClose=8", "OpeningStrength=-1", "ClosingStrength=101" });
                saved = HoverSettings.Load(path);
                Expect(saved.Delay == HoverSettings.MaximumDelay && saved.Haptics && saved.AutoClose == CloseTrigger.All &&
                    saved.OpeningStrength == 0 && saved.ClosingStrength == 100, "invalid values remain bounded");
                File.WriteAllLines(path, new[] { " HoverDelayMs = 525 ", " Haptics = False ", " AutoClose = 1 " });
                saved = HoverSettings.Load(path);
                Expect(saved.Delay == 525 && !saved.Haptics && saved.AutoClose == CloseTrigger.Lift,
                    "manual settings accept whitespace on both sides of the equals sign");
            }
            finally
            {
                File.Delete(path);
            }
            Directory.CreateDirectory(path);
            string occupied = Path.Combine(path, "settings.txt");
            Directory.CreateDirectory(occupied);
            try
            {
                bool failed = false;
                try { SettingsFile.WriteLines(occupied, new[] { "fixture" }); }
                catch (IOException) { failed = true; }
                catch (UnauthorizedAccessException) { failed = true; }
                Expect(failed && Directory.Exists(occupied) && Directory.GetFiles(path).Length == 0,
                    "a failed settings replacement preserves the target and removes its temp file");
            }
            finally
            {
                Directory.Delete(occupied);
                Directory.Delete(path);
            }
        }

        private static void CheckSettingsDpi()
        {
            using (var settings = new SettingsPanel(0))
            using (var compatibility = new CompatibilityWindow(null, ""))
            {
                var perMonitorV2 = new IntPtr(-4);
                Expect(AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(settings.Handle), perMonitorV2) &&
                    AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(compatibility.Handle), perMonitorV2),
                    "settings and compatibility windows opt into per-monitor v2 DPI");
            }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
        [DllImport("user32.dll")] private static extern bool AreDpiAwarenessContextsEqual(IntPtr first, IntPtr second);

        private static void CheckStartupRegistration()
        {
            string key = @"Software\SurfacePenPeek-Checks-" + Guid.NewGuid().ToString("N");
            string app = typeof(Checks).Assembly.Location;
            try
            {
                Expect(StartupRegistration.Read(app, key) == StartupState.Disabled, "missing startup value is disabled");
                StartupRegistration.Write(app, true, key);
                Expect(StartupRegistration.Read(app, key) == StartupState.Enabled, "current executable is registered with the tray argument");
                Expect(StartupRegistration.Read(Path.ChangeExtension(app, ".old"), key) == StartupState.OtherPath,
                    "a moved application detects the old startup path");
                using (var fixture = Registry.CurrentUser.OpenSubKey(key, true))
                    fixture.SetValue("SurfacePenPeek", "\"" + app + "\" --tray", RegistryValueKind.ExpandString);
                Expect(StartupRegistration.Read(app, key) == StartupState.OtherPath, "an expandable registry command is distinct");
                bool preserved = false;
                try { StartupRegistration.Write(app, false, key); } catch (IOException) { preserved = true; }
                Expect(preserved && StartupRegistration.Read(app, key) == StartupState.OtherPath, "preserve unknown registration");
                using (var fixture = Registry.CurrentUser.OpenSubKey(key, true))
                    fixture.DeleteValue("SurfacePenPeek");
                StartupRegistration.Write(app, true, key);
                string stateKey = key + ".State";
                try
                {
                    using (var approved = Registry.CurrentUser.CreateSubKey(stateKey))
                    {
                        approved.SetValue("SurfacePenPeek", new byte[] { 2, 0, 0, 0 }, RegistryValueKind.Binary);
                        approved.SetValue("Neighbor", "keep");
                    }
                    bool rejectedForeign = false;
                    try { StartupCleanup.Remove(Path.ChangeExtension(app, ".old"), key, message => true); }
                    catch (IOException) { rejectedForeign = true; }
                    Expect(rejectedForeign && StartupRegistration.Read(app, key) == StartupState.Enabled, "preserve another package");
                    Expect(!StartupCleanup.Remove(app, key, message => false) && StartupRegistration.Read(app, key) == StartupState.Enabled, "cancel before changes");
                    bool changed = false;
                    try
                    {
                        StartupCleanup.Remove(app, key, delegate(string message) {
                            using (var approved = Registry.CurrentUser.OpenSubKey(stateKey, true))
                                approved.SetValue("SurfacePenPeek", new byte[] { 3, 0, 0, 0 }, RegistryValueKind.Binary);
                            return true;
                        });
                    }
                    catch (IOException) { changed = true; }
                    Expect(changed && StartupRegistration.Read(app, key) == StartupState.Enabled, "recheck the approved state");
                    Expect(StartupCleanup.Remove(app, key, message => message.Contains(app)), "remove matching package");
                    using (var approved = Registry.CurrentUser.OpenSubKey(stateKey, true))
                    {
                        Expect(approved.GetValue("SurfacePenPeek") == null &&
                            (string)approved.GetValue("Neighbor") == "keep", "only matching state removed");
                        approved.SetValue("SurfacePenPeek", new byte[] { 2, 0, 0, 0 }, RegistryValueKind.Binary);
                        Expect(!StartupCleanup.Remove(app, key, message => true) &&
                            approved.GetValue("SurfacePenPeek") != null, "orphan status stays");
                    }
                }
                finally { Registry.CurrentUser.DeleteSubKey(stateKey, false); }
                Expect(StartupRegistration.Read(app, key) == StartupState.Disabled, "startup value can be removed");
            }
            finally { Registry.CurrentUser.DeleteSubKeyTree(key, false); }
        }

        private static void CheckArchiveFallback()
        {
            var primary = new IOException("archive tool failed");
            bool preserved = false;
            try { LocalPreviewSevenZip.ReadWithFallback(() => { throw primary; }, () => null); }
            catch (IOException actual) { preserved = ReferenceEquals(actual, primary); }
            Expect(preserved, "when the optional helper is unavailable, preserve the primary archive error");
            Expect(LocalPreviewSevenZip.ReadWithFallback(() => { throw primary; }, () => true),
                "an available archive helper can supply a listing after a tool failure");
            if (!PreviewToolPolicy.CanLaunchThirdParty)
            {
                Expect(LocalPreviewSevenZip.SevenZipPath() == null && Preview.PeekPath() == null,
                    "elevated builds omit optional third-party executables");
                var compatibility = CompatibilityChecks.Run(CancellationToken.None);
                Expect(compatibility.SevenZip.State == ComponentState.Restricted && compatibility.Peek.State == ComponentState.Restricted,
                    "compatibility check follows the elevated process policy");
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        private static void CheckCompatibilityStates()
        {
            string detail;
            var available = new PenCompatibilitySnapshot(PenDigitizerAvailability.Present, false, false, false, false, null);
            Expect(CompatibilityWindow.DescribePen(available, out detail) == "已识别内置笔，等待报告", "device discovery does not count as received hover");
            var rawWithoutMap = new PenCompatibilitySnapshot(PenDigitizerAvailability.Present, true, false, false, false, "等待屏幕坐标映射");
            Expect(CompatibilityWindow.DescribePen(rawWithoutMap, out detail) == "已收到笔报告，暂未确认悬停" && detail == "等待屏幕坐标映射",
                "raw pen input is distinct from mapped hover");
            var foreground = new PenCompatibilitySnapshot(PenDigitizerAvailability.Present, true, false, true, false, null);
            Expect(CompatibilityWindow.DescribePen(foreground, out detail) == "已收到悬停，待验证后台", "foreground reports do not verify background hover");
            var background = new PenCompatibilitySnapshot(PenDigitizerAvailability.Present, true, false, true, true, null);
            Expect(CompatibilityWindow.DescribePen(background, out detail) == "已验证后台笔悬停", "background evidence stays visible after pen lift");
            var external = new PenCompatibilitySnapshot(PenDigitizerAvailability.ExternalOnly, false, false, false, false, null);
            Expect(CompatibilityWindow.DescribePen(external, out detail) == "Windows 仅检测到外置数字化仪", "external-only hosts are reported separately");
            var absent = new PenCompatibilitySnapshot(PenDigitizerAvailability.Absent, false, false, false, false, null);
            Expect(CompatibilityWindow.DescribePen(absent, out detail) == "Windows 暂未检测到内置笔", "missing digitizer is reported without a launch error");
        }

        private static void CheckCloudAvailability()
        {
            const FileAttributes recallOnOpen = (FileAttributes)0x00040000;
            const FileAttributes recallOnAccess = (FileAttributes)0x00400000;
            const uint cloudTag = 0x9000001a;
            string executable = typeof(Checks).Assembly.Location;
            var local = PreviewFileAvailability.Read(executable);
            Expect(local.State == CloudAvailability.Available && local.HasMetadata && local.Length == new FileInfo(executable).Length,
                "a fully resident file is eligible for the shared hover renderer");
            Expect(PreviewFileAvailability.Classify(FileAttributes.ReparsePoint, cloudTag, 0x09) == CloudAvailability.Available,
                "a fully downloaded cloud placeholder is eligible for the shared hover renderer");
            Expect(PreviewFileAvailability.Classify(FileAttributes.Offline, 0, 0) == CloudAvailability.Incomplete,
                "offline data blocks content reads even without a Cloud Files tag");
            Expect(PreviewFileAvailability.Classify(FileAttributes.ReparsePoint | recallOnAccess, cloudTag, 0x29) == CloudAvailability.Incomplete,
                "recall-on-access data is not fully present");
            Expect(PreviewFileAvailability.Classify(FileAttributes.ReparsePoint | recallOnOpen, cloudTag, 0x19) == CloudAvailability.CloudOnly,
                "recall-on-open data is online-only");
            Expect(PreviewFileAvailability.Classify(FileAttributes.ReparsePoint, cloudTag, 0x11) == CloudAvailability.Unknown,
                "indeterminate provider state cannot authorize content reads");
            Expect(PreviewFileAvailability.ClassifyEntry(recallOnOpen, 0, 0) == CloudAvailability.CloudOnly &&
                PreviewFileAvailability.ClassifyEntry(FileAttributes.ReparsePoint, 0xa000000c, 0) == CloudAvailability.Unknown,
                "unavailable directory entries and symbolic links block content reads");
            Expect(PreviewFileAvailability.SettingsMissing(2) && PreviewFileAvailability.SettingsMissing(18) &&
                !PreviewFileAvailability.SettingsMissing(5), "only absent folder settings can be ignored");
            FileAttributes taggedDirectory = FileAttributes.Directory | FileAttributes.ReparsePoint;
            var availableDirectory = new PreviewFileAvailability(CloudAvailability.Available, FileAttributes.Directory, 0, DateTime.MinValue, true);
            var availableCloud = new PreviewFileAvailability(CloudAvailability.Available, taggedDirectory, 0, DateTime.MinValue, true, true);
            var junction = new PreviewFileAvailability(CloudAvailability.Available, taggedDirectory, 0, DateTime.MinValue, true);
            var onDemand = new PreviewFileAvailability(CloudAvailability.Incomplete, taggedDirectory | recallOnAccess, 0, DateTime.MinValue, true, true);
            Expect(PreviewFileAvailability.CanEnumerateDirectory(availableCloud) &&
                !PreviewFileAvailability.CanEnumerateDirectory(onDemand), "picker searches only enumerate resident cloud directories");
            var visited = new List<string>();
            Expect(!PickerSearchSelection.CanEnumeratePath(@"C:\Fixture\Mount\Child", path => {
                    visited.Add(path);
                    return path.EndsWith(@"\Mount", StringComparison.Ordinal) ? junction : availableDirectory;
                }) && string.Join("|", visited) == @"C:\|C:\Fixture|C:\Fixture\Mount",
                "picker searches verify ancestors before listing a directory through a junction");
            bool exists;
            Expect(PreviewFileAvailability.CanInspectFolderSettings(executable + "." + Guid.NewGuid().ToString("N") + ".ini", out exists) &&
                !exists, "picker directory settings can distinguish a missing file");
            Expect(!PreviewFileAvailability.CanInspectFolderSettings(Path.GetDirectoryName(executable), out exists) &&
                exists, "picker directory settings only open a regular file");

            string unused = Path.Combine(Path.GetTempPath(), "SurfacePenPeek-" + Guid.NewGuid().ToString("N") + ".pdf");
            var modified = new DateTime(2026, 1, 2, 3, 4, 5);
            foreach (var state in new[] { CloudAvailability.CloudOnly, CloudAvailability.Incomplete })
            {
                var snapshot = new PreviewFileAvailability(state, FileAttributes.Offline, 16384, modified, true, true);
                var details = LocalPreviewContent.ReadCloudDetails(unused, snapshot, CancellationToken.None);
                var issue = state == CloudAvailability.CloudOnly ? LocalPreviewIssue.CloudOnly : LocalPreviewIssue.CloudIncomplete;
                Expect(details.Kind == LocalPreviewKind.Details && details.Issue == issue && details.Icon != null &&
                    details.PageImage == null && !PeekFallback.AllowsContent(details.Issue), "cloud details display type artwork without content or a Peek action");
                Expect(Array.Exists(details.Details, row => row.Key == "大小" && row.Value == LocalPreviewContent.FormatSize(snapshot.Length)) &&
                    Array.Exists(details.Details, row => row.Key == "修改日期" && row.Value == modified.ToString("yyyy/MM/dd HH:mm:ss")),
                    "cloud size and modified date come from the snapshot even when the test path does not exist");
            }
        }

        private static void CheckCloudHover()
        {
            string fixture = Path.Combine(Path.GetTempPath(), "SurfacePenPeek-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(fixture, "Surface cloud-smoke fixture content");
                File.SetAttributes(fixture, FileAttributes.Offline);
                Expect(PreviewFileAvailability.Read(fixture).State == CloudAvailability.Incomplete,
                    "the scratch file exposes a real offline metadata flag");
                CheckRetainedHover(fixture, delegate(PreviewSession session, IntPtr handle, DependencyObject root)
                {
                    WaitForPreview(delegate { return FindPreview<TextBlock>(root, x => x.Name == "PreviewIssueText" &&
                        x.IsVisible && x.Text == "文件内容尚未完整下载") != null; }, "offline metadata in the hover window");
                    Expect(FindPreview<PreviewImage>(root, x => x.Name == "PreviewDetailArtwork" && x.Source != null) != null &&
                        FindPreview<TextBlock>(root, x => x.Text == "修改日期") != null,
                        "the retained offline hover shows type artwork and file properties");
                    Expect(FindPreview<System.Windows.Controls.TextBox>(root, x => x.IsVisible) == null &&
                        FindPreview<PreviewButton>(root, x => x.IsVisible && x.Name == "OpenInPeekButton") == null &&
                        session.WindowHandle == handle && session.ProcessId == 0,
                        "the same local preview window has neither text content nor an external Peek action");
                });
            }
            finally { File.Delete(fixture); }
        }

        private static void CheckVisioIntegration(string twoPageSample)
        {
            const string documentPart = "visio/document.xml";
            string damaged = Path.Combine(Path.GetTempPath(), "SurfacePenPeek-" + Guid.NewGuid().ToString("N") + ".vsdx");
            try
            {
                using (var archive = new ZipArchive(File.Create(damaged), ZipArchiveMode.Create))
                using (var content = archive.CreateEntry(documentPart).Open())
                    content.Write(new byte[128], 0, 128);
                using (var file = File.OpenWrite(damaged)) file.SetLength(30 + documentPart.Length + 1);

                Expect(LocalPreviewContent.Classify(damaged, null) == LocalPreviewKind.Visio,
                    "shared .vsdx routing is available in the Surface build");
                var fallback = LocalPreviewContent.ReadFallbackDetails(damaged, CancellationToken.None);
                Expect(fallback.Issue == LocalPreviewIssue.Damaged && fallback.Kind == LocalPreviewKind.Details &&
                    !PeekFallback.AllowsContent(fallback.Issue) && fallback.Icon != null, "Surface links the shared Visio damage evidence and metadata artwork");
                if (twoPageSample == null) return;

                CheckRetainedHover(twoPageSample, delegate(PreviewSession session, IntPtr handle, DependencyObject root)
                {
                    var first = WaitForVisioPage(root, "1 / 2");
                    var next = FindPreview<PreviewButton>(root, x => (x.Content as string) == "下一页");
                    Expect(next != null && next.IsVisible && next.IsEnabled, "retained hover makes Visio page navigation available");
                    next.RaiseEvent(new System.Windows.RoutedEventArgs(PreviewButton.ClickEvent));
                    var second = WaitForVisioPage(root, "2 / 2");
                    Expect(!ReferenceEquals(first, second) && session.WindowHandle == handle && session.ProcessId == 0,
                        "the second Visio page renders in the same local hover window");
                });

                CheckRetainedHover(damaged, delegate(PreviewSession session, IntPtr handle, DependencyObject root)
                {
                    WaitForPreview(delegate { return FindPreview<TextBlock>(root,
                        x => x.IsVisible && x.Name == "PreviewIssueText" && x.Text == "文件损坏") != null; }, "damaged Visio issue");
                    var properties = FindPreview<System.Windows.Controls.Grid>(root, x => x.Name == "PreviewDetailProperties");
                    Expect(FindPreview<TextBlock>(properties, x => x.Text == "大小") != null &&
                        FindPreview<TextBlock>(properties, x => x.Text == "修改日期") != null,
                        "Visio issue keeps file metadata in the retained hover window");
                    Expect(FindPreview<PreviewButton>(root, x => x.IsVisible && x.Name == "OpenInPeekButton") == null &&
                        session.WindowHandle == handle && session.ProcessId == 0, "damage hides Peek and keeps the original local hover window");
                });
            }
            finally { File.Delete(damaged); }
        }

        private static void CheckRichDocumentHover()
        {
            string stem = Path.Combine(Path.GetTempPath(), "SurfacePenPeek-rich-" + Guid.NewGuid().ToString("N"));
            string html = stem + ".html", rtf = stem + ".rtf";
            try
            {
                File.WriteAllText(html, "<html><body><h1>Saved page</h1><p>Hover preview</p></body></html>");
                File.WriteAllText(rtf, @"{\rtf1\ansi\fs36\b Formatted memo}");
                foreach (string file in new[] { html, rtf })
                {
                    CheckRetainedHover(file, delegate(PreviewSession session, IntPtr handle, DependencyObject root)
                    {
                        WaitForPreview(delegate { return FindPreview<PreviewImage>(root, image =>
                            image.Name == "RichDocumentPreviewPage" && image.IsVisible && image.Source != null) != null; },
                            "rendered " + Path.GetExtension(file) + " hover");
                        Expect(session.WindowHandle == handle && session.ProcessId == 0,
                            "rich document is rendered in the original local hover window");
                    });
                }
            }
            finally
            {
                File.Delete(html);
                File.Delete(rtf);
            }
        }

        private static void CheckCadHover(string samples)
        {
            foreach (string name in new[] { "blocks-and-tables.dwg", "example_2018.dwg", "drawing.dxf",
                "binary-2018.dxf", "blocks-and-tables.dwf" })
                CheckRenderedHover(Path.Combine(samples, name));
            string template = Path.Combine(Path.GetTempPath(), "SurfacePenPeek-" + Guid.NewGuid().ToString("N") + ".dwt");
            File.Copy(Path.Combine(samples, "blocks-and-tables.dwg"), template);
            try { CheckRenderedHover(template); }
            finally { File.Delete(template); }
        }

        private static void CheckRenderedHover(string file)
        {
            var kind = LocalPreviewContent.Classify(file, null);
            CheckRetainedHover(file, delegate(PreviewSession session, IntPtr handle, DependencyObject root)
            {
                WaitForPreview(delegate
                {
                    if (kind == LocalPreviewKind.Office && FindPreview<ExcelSheetView>(root, x => x.IsVisible) != null)
                        return true;
                    var artwork = FindPreview<PreviewImage>(root, x => x.IsVisible && x.Source != null &&
                        (x.Name == "PreviewPageImage" || x.Name == "WordPreviewPage" ||
                         x.Name == "PowerPointSlideArtwork" || x.Name == "OfficePreviewArtwork"));
                    if (LocalPreviewCad.IsDwg(file))
                    {
                        var bitmap = artwork == null ? null : artwork.Source as BitmapSource;
                        return bitmap != null && Math.Max(bitmap.PixelWidth, bitmap.PixelHeight) >= 1200;
                    }
                    return artwork != null || (kind == LocalPreviewKind.Office &&
                        FindPreview<System.Windows.Controls.TextBox>(root, x => x.IsVisible && !string.IsNullOrWhiteSpace(x.Text)) != null);
                }, "rendered hover for " + Path.GetFileName(file));
                var next = FindPreview<PreviewButton>(root, x => x.IsVisible && x.IsEnabled &&
                    string.Equals(x.Content as string, "下一页", StringComparison.Ordinal));
                if (next != null && (kind == LocalPreviewKind.Visio || kind == LocalPreviewKind.Cad))
                {
                    next.RaiseEvent(new System.Windows.RoutedEventArgs(PreviewButton.ClickEvent));
                    WaitForVisioPage(root, "2 /");
                }
                Expect(session.WindowHandle == handle && session.ProcessId == 0, "the retained hover uses the original preview window");
            });
            Console.WriteLine("Verified hover for " + Path.GetExtension(file));
        }

        private static void CheckImageHover(string file, Func<DependencyObject, bool> ready)
        {
            CheckRetainedHover(file, (session, window, root) => {
                WaitForPreview(() => ready(root), "image preview for " + Path.GetFileName(file));
                Expect(session.WindowHandle == window && session.ProcessId == 0,
                    "image content or its size notice appears in the original hover window");
            });
        }

        private static void CheckRetainedHover(string file, Action<PreviewSession, IntPtr, DependencyObject> verify)
        {
            var bounds = Screen.PrimaryScreen.WorkingArea;
            var anchor = new Rectangle(bounds.Left + 40, bounds.Top + 56, 40, 40);
            var point = new Point(anchor.Left + 1, anchor.Top + 1);
            var pen = new HoverPosition(point);
            var target = new PreviewTarget {
                Point = point, ImageAnchor = anchor, HoverPosition = pen.Read,
                ResolvedItem = ShellPreviewItem.FromNames(Path.GetFileName(file), file, file)
            };
            var resolved = new PreviewPreparation(target, false,
                delegate(PreviewTarget candidate, AutomationElement cached, out SelectionIssue issue)
                { issue = SelectionIssue.None; return file; }, candidate => pen.Read().HasValue);
            var session = PreviewSession.Resolve(target, resolved, null, null, null);
            try
            {
                WaitForPreview(delegate { return session.WindowHandle != IntPtr.Zero; }, "local hover preview window");
                IntPtr handle = session.WindowHandle;
                var source = HwndSource.FromHwnd(handle);
                Expect(source != null && source.RootVisual != null, "hover preview opens its own WPF window");
                DependencyObject root = source.RootVisual;
                var close = FindPreview<PreviewButton>(root, x => x.Name == "PreviewCloseButton");
                Expect(close != null && !close.IsVisible, "passive hover waits before exposing the close button");
                int dismissals = 0;
                bool manually = false;
                bool dismissalBeforeClose = false;
                session.Closed += () => dismissalBeforeClose = dismissals == 1 && manually;
                Expect(session.TryKeepAfterHover(manual => { manually = manual; dismissals++; }), "Surface hover session retains its window");
                pen.End();
                verify(session, handle, root);
                Expect(close.IsVisible, "retained hover exposes the manual close button");
                var buttonCenter = close.PointToScreen(new System.Windows.Point(close.ActualWidth / 2, close.ActualHeight / 2));
                var closePoint = new Point((int)Math.Round(buttonCenter.X), (int)Math.Round(buttonCenter.Y));
                Expect(PeekImageWindow.RetainedWindowCovers(handle, closePoint) && !PeekImageWindow.CanPreviewBehind(handle, closePoint),
                    "hover through a retained preview leaves the close button available");
                close.RaiseEvent(new System.Windows.RoutedEventArgs(PreviewButton.ClickEvent));
                WaitForPreview(delegate { return session.IsClosed && !Native.IsWindowVisible(handle); }, "manual closure of the retained hover window");
                Expect(dismissals == 1 && manually, "manual closure is reported to the Surface hover controller once");
                Expect(dismissalBeforeClose, "manual dismissal is reported before the general close event");
            }
            finally { session.Close(); PeekImageWindow.DismissActive(); }
        }

        private static BitmapSource WaitForVisioPage(DependencyObject root, string page)
        {
            BitmapSource bitmap = null;
            WaitForPreview(delegate
            {
                var number = FindPreview<TextBlock>(root, x => x.Name == "PreviewPageNumber");
                var image = FindPreview<PreviewImage>(root, x => x.Name == "PreviewPageImage");
                bitmap = image == null ? null : image.Source as BitmapSource;
                return number != null && number.Text.StartsWith(page, StringComparison.Ordinal) && image != null && image.IsVisible &&
                    image.ActualWidth > 0 && bitmap != null;
            }, "Visio page " + page);
            return bitmap;
        }

        private static T FindPreview<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
        {
            if (root == null) return null;
            var found = root as T;
            if (found != null && match(found)) return found;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                found = FindPreview(VisualTreeHelper.GetChild(root, i), match);
                if (found != null) return found;
            }
            return null;
        }

        private static void WaitForPreview(Func<bool> ready, string name)
        {
            var wait = Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 12000)
            {
                Application.DoEvents();
                if (ready()) return;
                Thread.Sleep(10);
            }
            throw new TimeoutException("Timed out waiting for " + name);
        }

        private static void DrawPanel(string path)
        {
            using (var panel = new SettingsPanel(0))
            {
                panel.ShowInTaskbar = false;
                panel.StartPosition = FormStartPosition.Manual;
                panel.Location = new Point(SystemInformation.VirtualScreen.Left - 2000, SystemInformation.VirtualScreen.Top);
                panel.Start(false);
                Application.DoEvents();
                using (var image = new Bitmap(panel.Width, panel.Height))
                {
                    panel.DrawToBitmap(image, new Rectangle(Point.Empty, panel.Size));
                    image.Save(path);
                    Expect(panel.ClientSize.Width > 350 && panel.ClientSize.Height > 280, "panel builds and renders");
                }
            }
        }

        private static void DrawCompatibility(string path)
        {
            using (var input = new PenInput(sample => { }, null))
            using (var panel = new CompatibilityWindow(input, "等待报告"))
            {
                panel.StartPosition = FormStartPosition.Manual;
                panel.Location = new Point(SystemInformation.VirtualScreen.Left - 2000, SystemInformation.VirtualScreen.Top);
                panel.Show();
                Application.DoEvents();
                var refresh = FindRefresh(panel);
                Expect(refresh != null, "compatibility window provides refresh");
                var wait = Stopwatch.StartNew();
                while ((!refresh.Enabled || HasCheckingLabels(panel)) && wait.ElapsedMilliseconds < 7000)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
                Expect(refresh.Enabled && !HasCheckingLabels(panel), "all optional dependency checks complete and return control to the settings window");
                Expect(FindRefresh(panel) == refresh && panel.Visible, "compatibility window remains open when an optional tool is missing");
                using (var image = new Bitmap(panel.Width, panel.Height))
                {
                    panel.DrawToBitmap(image, new Rectangle(Point.Empty, panel.Size));
                    image.Save(path);
                }
            }
        }

        private static bool HasCheckingLabels(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if ((child is Label && child.Text == "正在检查…") || HasCheckingLabels(child)) return true;
            }
            return false;
        }

        private static Button FindRefresh(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                var button = child as Button;
                if (button != null && button.Text == "刷新组件") return button;
                var nested = FindRefresh(child);
                if (nested != null) return nested;
            }
            return null;
        }

        private static void Expect(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
            passed++;
        }
    }
}
