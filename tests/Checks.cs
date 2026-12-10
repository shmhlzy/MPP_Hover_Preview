using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
            try
            {
                CheckDwell();
                CheckCloseTriggers();
                CheckCancellation();
                CheckSettings();
                CheckCompatibilityStates();
                CheckCloudAvailability();
                passed += CommonPickerSelectionChecks.Run();
                passed += PreviewLimitChecks.Run();
                passed += LocalPreviewChecks.RunLargeOffice();
                CheckVisioIntegration(args.Length == 2 && args[0] == "--hover-visio-smoke" ? Path.GetFullPath(args[1]) : null);
                if (args.Length == 1 && args[0] == "--hover-cloud-smoke") CheckCloudHover();
                if (args.Length == 2 && args[0] == "--panel-image") DrawPanel(args[1]);
                if (args.Length == 2 && args[0] == "--compatibility-image") DrawCompatibility(args[1]);
                Console.WriteLine("SurfacePenPeek: {0} checks passed.", passed);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }

        private static void CheckDwell()
        {
            var dwell = new HoverDwell(HoverSettings.DefaultDelay);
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
        }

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
            }
            finally
            {
                File.Delete(path);
                File.Delete(path + ".new");
            }
        }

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

            string unused = Path.Combine(Path.GetTempPath(), "SurfacePenPeek-" + Guid.NewGuid().ToString("N") + ".pdf");
            var modified = new DateTime(2026, 1, 2, 3, 4, 5);
            foreach (var state in new[] { CloudAvailability.CloudOnly, CloudAvailability.Incomplete })
            {
                var snapshot = new PreviewFileAvailability(state, FileAttributes.Offline, 16384, modified, true, true);
                var details = LocalPreviewContent.ReadCloudDetails(unused, snapshot, CancellationToken.None);
                var issue = state == CloudAvailability.CloudOnly ? LocalPreviewIssue.CloudOnly : LocalPreviewIssue.CloudIncomplete;
                Expect(details.Kind == LocalPreviewKind.Details && details.Issue == issue && details.Icon != null &&
                    details.PageImage == null && !details.OfferPeek, "cloud details display type artwork without content or a Peek action");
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
                    !fallback.OfferPeek && fallback.Icon != null, "Surface links the shared Visio damage evidence and metadata artwork");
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
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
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
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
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
