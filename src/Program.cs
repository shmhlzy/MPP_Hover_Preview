using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using TrackpadForceClick;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("Surface Pen Peek")]
[assembly: AssemblyProduct("Surface Pen Peek")]
[assembly: AssemblyDescription("Surface Slim Pen 2 悬停预览")]
[assembly: AssemblyVersion("1.0.3.0")]
[assembly: AssemblyFileVersion("1.0.3.0")]
[assembly: AssemblyInformationalVersion("1.0.3")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace SurfacePenPeek
{
    internal static class Program
    {
        internal const string Title = "Surface 笔悬停预览";

        [STAThread]
        private static void Main(string[] args)
        {
            StandalonePreview.RememberImage();
            if (DesktopPreviewWorker.RunIfRequested(args) || MetafilePreviewWorker.RunIfRequested(args)) return;
            if (LocalPreviewPdf.RunWorkerIfRequested(args)) return;
            if (LocalPreviewDwg.RunWorkerIfRequested(args)) return;
            if ((args.Length == 1 && args[0] == "--cleanup") ||
                (args.Length == 0 && (Control.ModifierKeys & Keys.Shift) != 0))
            {
                Application.EnableVisualStyles();
                StartupCleanup.Show(null, Application.ExecutablePath);
                return;
            }
            bool trayOnly = Array.IndexOf(args, StartupRegistration.TrayArgument) >= 0;
            bool primary;
            Mutex mutex;
            try { mutex = new Mutex(true, @"Local\SurfacePenPeek.Tray.v1", out primary); }
            catch (UnauthorizedAccessException)
            {
                if (!trayOnly) SettingsActivation.RevealExisting();
                return;
            }
            using (mutex)
            {
                if (!primary)
                {
                    if (!trayOnly) SettingsActivation.RevealExisting();
                    return;
                }

                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var panel = new SettingsPanel(SettingsActivation.Message))
                    using (var context = new ApplicationContext())
                    {
                        panel.FormClosed += delegate { context.ExitThread(); };
                        panel.Start(trayOnly);
                        Application.Run(context);
                    }
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

    }

    internal sealed class SettingsPanel : Form, IMessageFilter
    {
        private readonly uint showMessage;
        private readonly HoverSettings settings;
        private readonly HoverDwell dwell;
        private readonly PreviewCloseTracker closeTracker = new PreviewCloseTracker();
        private readonly PenHaptics haptics = new PenHaptics();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly Timer hoverTimer = new Timer { Interval = 15 };
        private readonly Timer statusTimer = new Timer { Interval = 250 };
        private readonly Timer saveTimer = new Timer { Interval = 350 };
        private readonly Label inputStatus = new Label(), previewStatus = new Label(), hapticStatus = new Label();
        private readonly NumericUpDown delay = new NumericUpDown();
        private readonly CheckBox feedback = new CheckBox();
        private readonly CheckBox startup = new CheckBox { AutoSize = true };
        private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
        private readonly ToolStripMenuItem pause = new ToolStripMenuItem("暂停悬停预览") { CheckOnClick = true };
        private PenInput input;
        private TrayIcon tray;
        private CompatibilityWindow compatibility;
        private PenSample lastSample;
        private Point? position;
        private System.Windows.Rect closedByPen = System.Windows.Rect.Empty;
        private HoverRequest pending, shown;
        private bool retained, exiting, dirty, disposed;

        internal SettingsPanel(uint showMessage)
        {
            this.showMessage = showMessage;
            settings = HoverSettings.Load(HoverSettings.SettingsFile);
            dwell = new HoverDwell(settings.Delay);
            haptics.Enabled = settings.Haptics;
            BuildPanel();

            trayMenu.Items.Add("设置", null, (sender, args) => Reveal());
            var close = trayMenu.Items.Add("收起预览", null, (sender, args) => ResetHover());
            trayMenu.Opening += delegate { close.Enabled = shown != null; };
            trayMenu.Items.Add(pause);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("退出", null, (sender, args) => ExitProgram());
            pause.CheckedChanged += delegate
            {
                ResetHover();
                previewStatus.Text = pause.Checked ? "已暂停悬停预览" : "等待笔尖悬停";
            };
            hoverTimer.Tick += (sender, args) => CheckDwell();
            statusTimer.Tick += delegate { UpdateHapticStatus(); };
            saveTimer.Tick += delegate { SaveSettings(); };
            VisibleChanged += delegate { statusTimer.Enabled = Visible && !exiting; if (Visible) UpdateHapticStatus(); };
            Shown += delegate { ReadStartup(); };
        }

        internal void Start(bool trayOnly)
        {
            // A hidden top-level HWND receives the single-instance reveal message.
            if (!IsHandleCreated) CreateHandle();
            StartInput();
            if (haptics.IsAvailable) Application.AddMessageFilter(this);
            if (tray == null) tray = new TrayIcon(trayMenu, Reveal);
            if (!trayOnly) Show();
        }

        private void BuildPanel()
        {
            Text = Program.Title;
            Icon = AppIcon.Window;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(544, 689);
            MinimumSize = new Size(420, 370);
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 1, Padding = new Padding(22, 17, 22, 13) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(layout);
            AddRow(layout, NewLabel("在资源管理器、桌面、系统文件对话框或 Everything 搜索结果中悬停预览。"), 0, 12);

            var threshold = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
            var delayLabel = NewLabel("悬停触发时间");
            delayLabel.Margin = new Padding(0, 6, 8, 0);
            delay.AccessibleName = "悬停触发时间（毫秒）";
            delay.Minimum = HoverSettings.MinimumDelay;
            delay.Maximum = HoverSettings.MaximumDelay;
            delay.Increment = 25;
            delay.Value = settings.Delay;
            delay.Width = 76;
            delay.Margin = new Padding(0, 2, 5, 0);
            var unit = NewLabel("毫秒");
            unit.Margin = new Padding(0, 6, 0, 0);
            threshold.Controls.AddRange(new Control[] { delayLabel, delay, unit });
            AddRow(layout, threshold, 0, 8);
            var check = new Button { Text = "兼容性检查…", AutoSize = true };
            check.Click += delegate { ShowCompatibility(); };
            var quit = new Button { Text = "退出程序", AutoSize = true };
            quit.Click += delegate { ExitProgram(); };
            var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
            actions.Controls.AddRange(new Control[] { check, quit });
            AddRow(layout, actions, 0, 4);
            startup.Text = "登录 Windows 后自动启动";
            startup.Click += delegate { SetStartup(); };
            var remove = new Button { Name = "RemoveStartup", AutoSize = true, Text = "移除启动项…" };
            remove.Click += delegate {
                StartupCleanup.Show(this, Application.ExecutablePath);
                ReadStartup();
            };
            startup.Margin = new Padding(0, 6, 14, 3);
            var loginRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
            loginRow.Controls.AddRange(new Control[] { startup, remove });
            AddRow(layout, loginRow, 0, 3);
            var warning = NewLabel("启用自启后直接移动或删除会留下启动项。请先移除，再退出托盘。旧版清理见 README.md。");
            warning.ForeColor = SystemColors.GrayText;
            warning.Dock = DockStyle.Top;
            layout.ClientSizeChanged += delegate {
                warning.MaximumSize = new Size(Math.Max(180, layout.ClientSize.Width - layout.Padding.Horizontal - 8), 0);
            };
            warning.MaximumSize = new Size(448, 0);
            AddRow(layout, warning, 0, 9);

            TableLayoutPanel dismissOptions;
            var dismissGroup = NewGroup("自动收起预览", out dismissOptions);
            AddDismissOption(dismissOptions, "笔抬出屏幕感应范围", CloseTrigger.Lift);
            AddDismissOption(dismissOptions, "笔尖接触屏幕", CloseTrigger.Touch);
            AddDismissOption(dismissOptions, "笔尖移出原文件或图标", CloseTrigger.MoveAway);
            var focusDismissal = new CheckBox { AutoSize = true, Text = "保留的预览失去焦点时收起",
                AccessibleDescription = "保留后切换窗口或再次点击预览窗外时收起", Checked = settings.CloseRetainedOnFocusLoss };
            focusDismissal.CheckedChanged += delegate
            {
                settings.CloseRetainedOnFocusLoss = focusDismissal.Checked;
                if (retained && shown != null) shown.Session.SetCloseOnFocusLoss(settings.CloseRetainedOnFocusLoss);
                QueueSave();
            };
            AddRow(dismissOptions, focusDismissal, 0, 3);
            AddRow(layout, dismissGroup, 0, 10);

            TableLayoutPanel strengthOptions;
            var hapticGroup = NewGroup("触感反馈", out strengthOptions);
            feedback.Text = "预览弹出和收起时振动";
            feedback.AutoSize = true;
            feedback.Checked = haptics.IsAvailable && settings.Haptics;
            hapticGroup.Enabled = haptics.IsAvailable;
            AddRow(strengthOptions, feedback, 0, 4);
            var openingStrength = AddStrengthRow(strengthOptions, true);
            var closingStrength = AddStrengthRow(strengthOptions, false);
            AddRow(layout, hapticGroup, 0, 10);

            TableLayoutPanel items;
            var diagnostics = NewGroup("状态", out items);
            inputStatus.Text = "笔输入  等待连接";
            previewStatus.Text = "等待笔尖悬停";
            ConfigureStatus(inputStatus);
            ConfigureStatus(previewStatus);
            ConfigureStatus(hapticStatus);
            AddRow(items, inputStatus, 0, 5);
            AddRow(items, previewStatus, 0, 5);
            AddRow(items, hapticStatus, 0, 5);
            AddRow(layout, diagnostics, 0, 0);
            items.SizeChanged += delegate
            {
                var limit = new Size(Math.Max(180, items.ClientSize.Width - 4), 0);
                inputStatus.MaximumSize = previewStatus.MaximumSize = hapticStatus.MaximumSize = limit;
            };

            delay.ValueChanged += delegate
            {
                settings.Delay = Decimal.ToInt32(delay.Value);
                CancelPending();
                hoverTimer.Stop();
                dwell.SetDelay(settings.Delay);
                QueueSave();
            };
            feedback.CheckedChanged += delegate
            {
                settings.Haptics = feedback.Checked;
                haptics.Enabled = settings.Haptics;
                openingStrength.Enabled = closingStrength.Enabled = settings.Haptics;
                UpdateHapticStatus();
                QueueSave();
            };
        }

        private static GroupBox NewGroup(string title, out TableLayoutPanel items)
        {
            var group = new GroupBox { Text = title, Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 8, 10, 7) };
            items = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
            items.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            group.Controls.Add(items);
            return group;
        }

        private void AddDismissOption(TableLayoutPanel group, string text, CloseTrigger trigger)
        {
            var option = new CheckBox { Text = text, AutoSize = true, Checked = (settings.AutoClose & trigger) != 0 };
            option.CheckedChanged += delegate
            {
                if (option.Checked) settings.AutoClose |= trigger;
                else settings.AutoClose &= ~trigger;
                QueueSave();
            };
            AddRow(group, option, 0, 3);
        }

        private Control AddStrengthRow(TableLayoutPanel group, bool opening)
        {
            string caption = opening ? "弹出力度" : "收起力度";
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Enabled = settings.Haptics };
            var label = NewLabel(caption);
            label.Margin = new Padding(0, 6, 8, 0);
            var value = new NumericUpDown {
                AccessibleName = caption + "（百分比）", Minimum = 0, Maximum = HoverSettings.MaximumStrength,
                Value = opening ? settings.OpeningStrength : settings.ClosingStrength, Width = 63, Margin = new Padding(0, 2, 5, 0)
            };
            value.ValueChanged += delegate
            {
                if (opening) settings.OpeningStrength = (int)value.Value;
                else settings.ClosingStrength = (int)value.Value;
                QueueSave();
            };
            var unit = NewLabel("%");
            unit.Margin = new Padding(0, 6, 10, 0);
            var test = new PenHapticButton(haptics) { Text = "试振", AccessibleName = "试振" + caption, AutoSize = true };
            test.Click += delegate
            {
                haptics.Pulse(opening, (int)value.Value, true);
                UpdateHapticStatus();
            };
            row.Controls.AddRange(new Control[] { label, value, unit, test });
            AddRow(group, row, 0, 4);
            return row;
        }

        private static Label NewLabel(string text) { return new Label { Text = text, AutoSize = true }; }
        private static void ConfigureStatus(Label label)
        {
            label.AutoSize = true;
            label.UseMnemonic = false;
            label.UseCompatibleTextRendering = true;
        }
        private static void AddRow(TableLayoutPanel container, Control control, int top, int bottom)
        {
            control.Margin = new Padding(0, top, 0, bottom);
            int row = container.RowCount++;
            container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            container.Controls.Add(control, 0, row);
        }

        private void StartInput()
        {
            try { input = new PenInput(OnPen, message => inputStatus.Text = "笔输入  " + message,
                keepRetained => ResetHover(false, keepRetained)); }
            catch (System.ComponentModel.Win32Exception e) { inputStatus.Text = "笔输入初始化失败。错误码 " + e.NativeErrorCode; }
        }

        private void ReadStartup()
        {
            try
            {
                var state = StartupRegistration.Read(Application.ExecutablePath);
                startup.Enabled = state != StartupState.OtherPath;
                startup.Checked = state == StartupState.Enabled;
                startup.Text = state == StartupState.OtherPath
                    ? "登录启动项指向其他位置" : "登录 Windows 后自动启动";
                startup.AccessibleDescription = state == StartupState.OtherPath
                    ? "请按 README.md 手动核对其他位置的启动项" : null;
            }
            catch (Exception error)
            {
                if (!IsStartupError(error)) throw;
                startup.Enabled = false;
                startup.Text = "登录 Windows 后自动启动";
                startup.AccessibleDescription = "无法读取 Windows 登录启动设置";
                previewStatus.Text = startup.AccessibleDescription;
            }
        }

        private void SetStartup()
        {
            try
            {
                StartupRegistration.Write(Application.ExecutablePath, startup.Checked);
                previewStatus.Text = startup.Checked ? "登录启动已开启" : "登录启动已关闭";
            }
            catch (Exception error)
            {
                if (!IsStartupError(error)) throw;
                startup.Checked = !startup.Checked;
                previewStatus.Text = "无法更改登录启动设置。" + error.Message;
            }
            ReadStartup();
        }

        private static bool IsStartupError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException ||
                error is ArgumentException;
        }

        private void ShowCompatibility()
        {
            if (compatibility != null)
            {
                compatibility.Activate();
                return;
            }
            compatibility = new CompatibilityWindow(input, inputStatus.Text);
            compatibility.FormClosed += delegate { compatibility = null; };
            compatibility.Show(this);
        }

        private void OnPen(PenSample sample)
        {
            if (pause.Checked || exiting) return;
            bool? inside = null;
            bool mayPreviewBehind = false;
            if (shown != null && shown.Session.IsClosed) SessionClosed(shown);
            if (shown != null && !retained && sample.InRange && sample.ButtonOrEraser) CloseShown();
            if (shown != null)
            {
                bool overPreview = false;
                bool? overSource = null;
                if (sample.InRange && sample.HasPosition)
                {
                    overPreview = retained && shown.Session.ContainsInteractionPoint(sample.Position);
                    bool moved = !lastSample.HasPosition || sample.Position != lastSample.Position;
                    overSource = !retained && moved ? shown.Session.HoverContains(sample.Position) :
                        shown.Session.HoverItemContains(sample.Position);
                    inside = overPreview || overSource.Value;
                    mayPreviewBehind = overPreview && !overSource.Value && shown.Session.RetainedHoverLocalWindowHandle != IntPtr.Zero;
                }
                // The retained preview has usable controls, including the manual Peek button.
                var events = closeTracker.Observe(sample, overSource, overPreview);
                var closingEvents = settings.AutoClose & events;
                if (closingEvents != CloseTrigger.None)
                {
                    if ((closingEvents & CloseTrigger.Touch) != 0 && inside != false)
                        closedByPen = shown.Session.HoverItemBounds;
                    CloseShown();
                }
                else if (events != CloseTrigger.None && !retained) RetainShown(events, sample);
                else if (!retained && inside == true) shown.Position.Move(sample.Position);
            }

            if (!sample.InRange || (sample.HasPosition && !closedByPen.Contains(sample.Position.X, sample.Position.Y)))
                closedByPen = System.Windows.Rect.Empty;
            lastSample = sample;
            position = sample.CanHover && closedByPen.IsEmpty && (shown == null || inside != true || mayPreviewBehind)
                ? (Point?)sample.Position : null;
            if (dwell.Track(position, clock.ElapsedMilliseconds, pending != null)) CancelPending();
            if (pending != null && position.HasValue) pending.Position.Move(position.Value);
            if (dwell.IsWaiting && !hoverTimer.Enabled) Preview.WarmPickerDialog(Native.GetForegroundWindow());
            hoverTimer.Enabled = dwell.IsWaiting;
        }

        private void CheckDwell()
        {
            if (!position.HasValue || !dwell.TryTrigger(clock.ElapsedMilliseconds)) return;
            hoverTimer.Stop();
            Point point = position.Value;
            IntPtr covering = IntPtr.Zero, retainedList = IntPtr.Zero;
            if (retained && shown != null)
            {
                covering = shown.Session.RetainedHoverLocalWindowHandle;
                retainedList = shown.Session.RetainedHoverListWindowHandle;
                if (shown.Session.ContainsInteractionPoint(point))
                {
                    if (!PeekImageWindow.CanPreviewBehind(covering, point)) return;
                }
            }
            var request = new HoverRequest(point);
            pending = request;
            request.Session = Preview.OpenHover(point, request.Position.Read, message =>
            {
                if (pending == request || shown == request) previewStatus.Text = message;
            }, delegate
            {
                if (pending != request) return;
                pending = null;
                // When opening succeeds, the shared renderer has already started the old card's shrink animation.
                CloseShown(false);
                shown = request;
                retained = false;
                closeTracker.Begin(lastSample);
                dwell.Reset();
                haptics.Pulse(true, settings.OpeningStrength);
            }, coveringRetainedWindow: covering, retainedListWindow: retainedList);
            if (request.Session == null)
            {
                PendingClosed(request);
                if (shown == null) previewStatus.Text = "等待悬停于文件或文件夹";
            }
            else if (request.Session.IsClosed) SessionClosed(request);
            else
            {
                request.Session.Closed += () => SessionClosed(request);
                if (pending == request && shown == null) previewStatus.Text = "正在定位悬停项目";
            }
        }

        private void SessionClosed(HoverRequest request)
        {
            if (shown == request)
            {
                CloseShown(false);
                if (pending == null) previewStatus.Text = "预览已收起";
            }
            else PendingClosed(request);
        }

        private void PendingClosed(HoverRequest request)
        {
            if (pending != request) return;
            pending = null;
            request.Position.End();
            dwell.Track(position, clock.ElapsedMilliseconds);
            hoverTimer.Enabled = dwell.IsWaiting;
        }

        private void RetainShown(CloseTrigger events, PenSample sample)
        {
            var request = shown;
            Point? retentionPress = null;
            if ((events & CloseTrigger.Touch) != 0)
            {
                if (sample.HasPosition) retentionPress = sample.Position;
                else if (lastSample.HasPosition) retentionPress = lastSample.Position;
            }
            retained = request.Session.TryKeepAfterHover(manual =>
            {
                if (shown != request) return;
                if (manual && lastSample.InRange && lastSample.HasPosition &&
                    request.Session.HoverItemBounds.Contains(lastSample.Position.X, lastSample.Position.Y))
                    closedByPen = request.Session.HoverItemBounds;
                CloseShown();
            }, settings.CloseRetainedOnFocusLoss, retentionPress);
            if (retained) previewStatus.Text = "预览已保留，可用窗口右上角关闭";
            else CloseShown();
        }

        private void CancelPending()
        {
            var request = pending;
            pending = null;
            EndRequest(request);
        }

        private void CloseShown(bool notify = true)
        {
            var request = shown;
            if (request == null) return;
            shown = null;
            retained = false;
            EndRequest(request);
            if (!notify) return;
            previewStatus.Text = "预览已收起";
            if (!exiting) haptics.Pulse(false, settings.ClosingStrength);
        }

        private static void EndRequest(HoverRequest request)
        {
            if (request == null) return;
            request.Position.End();
            if (request.Session != null) request.Session.Close();
        }

        private void ResetHover(bool notify = true, bool keepRetained = false)
        {
            hoverTimer.Stop();
            dwell.Reset();
            lastSample = default(PenSample);
            position = null;
            closedByPen = System.Windows.Rect.Empty;
            closeTracker.Reset();
            CancelPending();
            if (keepRetained && retained) return;
            CloseShown(notify);
            if (!notify) previewStatus.Text = pause.Checked ? "已暂停悬停预览" : "等待笔尖悬停";
        }

        private sealed class HoverRequest
        {
            internal readonly HoverPosition Position;
            internal PreviewSession Session;
            internal HoverRequest(Point point) { Position = new HoverPosition(point); }
        }

        private void UpdateHapticStatus() { hapticStatus.Text = haptics.IsAvailable ? "触感反馈  " + haptics.Status : haptics.Status; }

        private void QueueSave()
        {
            dirty = true;
            saveTimer.Stop();
            saveTimer.Start();
        }

        private void SaveSettings()
        {
            saveTimer.Stop();
            if (!dirty) return;
            try { settings.Save(HoverSettings.SettingsFile); dirty = false; }
            catch (IOException) { previewStatus.Text = "设置已应用，写入本地设置失败"; }
            catch (UnauthorizedAccessException) { previewStatus.Text = "设置已应用，写入本地设置失败"; }
        }

        private void Reveal()
        {
            if (tray != null && !tray.Registered) tray.Refresh();
            ReadStartup();
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        private void ExitProgram()
        {
            exiting = true;
            Close();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (showMessage != 0) SettingsActivation.Register(Handle);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (showMessage != 0 && IsHandleCreated) SettingsActivation.Unregister(Handle);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message message)
        {
            if (showMessage != 0 && (uint)message.Msg == showMessage)
            {
                if (message.WParam == IntPtr.Zero && message.LParam == IntPtr.Zero) Reveal();
                return;
            }
            base.WndProc(ref message);
        }

        bool IMessageFilter.PreFilterMessage(ref Message message)
        {
            haptics.ObservePointerMessage(message.Msg, message.WParam);
            return false;
        }

        protected override void OnFormClosing(FormClosingEventArgs eventArgs)
        {
            if (!exiting && eventArgs.CloseReason == CloseReason.UserClosing)
            {
                eventArgs.Cancel = true;
                SaveSettings();
                Hide();
            }
            else
            {
                exiting = true;
                ResetHover();
                SaveSettings();
            }
            base.OnFormClosing(eventArgs);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                exiting = true;
                Application.RemoveMessageFilter(this);
                ResetHover();
                if (compatibility != null) compatibility.Dispose();
                if (input != null) input.Dispose();
                haptics.Dispose();
                hoverTimer.Dispose();
                statusTimer.Dispose();
                saveTimer.Dispose();
                if (tray != null) tray.Dispose();
                trayMenu.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class PenHapticButton : Button
    {
        private readonly PenHaptics haptics;
        internal PenHapticButton(PenHaptics haptics) { this.haptics = haptics; }

        protected override void WndProc(ref Message message)
        {
            if (Enabled) haptics.ObservePointerMessage(message.Msg, message.WParam);
            base.WndProc(ref message);
        }
    }
}
