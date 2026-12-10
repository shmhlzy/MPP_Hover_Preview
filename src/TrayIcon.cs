using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SurfacePenPeek
{
    internal sealed class TrayIcon : NativeWindow, IDisposable
    {
        private const int Callback = 0x8010, IconId = 1;
        private const uint Add = 0, Modify = 1, Delete = 2, SetFocus = 3, SetVersion = 4;
        private const uint MessageFlag = 1, IconFlag = 2, TipFlag = 4;
        private const int MaxRetries = 12;
        private static readonly uint TaskbarCreated = RegisterWindowMessage("TaskbarCreated");
        private static readonly string Caption = Program.Title + " " + typeof(TrayIcon).Assembly.GetName().Version.ToString(3);

        private readonly ContextMenuStrip menu;
        private readonly Action reveal;
        private readonly Timer retry = new Timer { Interval = 1500 };
        private Icon icon;
        private Size iconSize;
        private int failures;
        private bool disposed;
        internal bool Registered { get; private set; }

        internal TrayIcon(ContextMenuStrip menu, Action reveal)
        {
            this.menu = menu;
            this.reveal = reveal;
            retry.Tick += Retry;
            menu.Closed += MenuClosed;
            CreateHandle(new CreateParams { Caption = "SurfacePenPeek.Tray", ExStyle = 0x08000080 });
            Refresh();
        }

        internal void Refresh()
        {
            failures = 0;
            Publish();
        }

        private void Retry(object sender, EventArgs args) { Publish(); }

        private void Publish()
        {
            if (disposed) return;
            Size requested = GetTraySize();
            Icon candidate = icon == null || requested != iconSize ? AppIcon.Load(requested) : icon;
            var data = CreateData();
            data.Flags = MessageFlag | IconFlag | TipFlag;
            data.CallbackMessage = Callback;
            data.Icon = candidate.Handle;
            data.Tooltip = Caption;

            // Explorer can recreate the tray or retain the item across a DPI change.
            // A successful add/modify acknowledges registration of this exact HICON.
            Registered = Registered
                ? ShellNotifyIcon(Modify, ref data) || ShellNotifyIcon(Add, ref data)
                : ShellNotifyIcon(Add, ref data) || ShellNotifyIcon(Modify, ref data);
            if (Registered)
            {
                data.Version = 3;
                ShellNotifyIcon(SetVersion, ref data);
                failures = 0;
            }
            else failures++;

            if (candidate != icon)
            {
                if (icon != null) icon.Dispose();
                icon = candidate;
                iconSize = requested;
            }
            retry.Enabled = !Registered && failures <= MaxRetries;
        }

        private static Size GetTraySize()
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar != IntPtr.Zero)
            {
                uint dpi = GetDpiForWindow(taskbar);
                if (dpi != 0)
                {
                    int width = GetSystemMetricsForDpi(49, dpi); // SM_CXSMICON
                    int height = GetSystemMetricsForDpi(50, dpi); // SM_CYSMICON
                    if (width > 0 && height > 0) return new Size(width, height);
                }
            }
            return SystemInformation.SmallIconSize;
        }

        protected override void WndProc(ref Message message)
        {
            if (!disposed && TaskbarCreated != 0 && (uint)message.Msg == TaskbarCreated)
            {
                Registered = false;
                Refresh();
                return;
            }
            if (!disposed && (message.Msg == 0x001A || message.Msg == 0x007E || message.Msg == 0x02E0) &&
                GetTraySize() != iconSize) Refresh(); // Settings, display, or DPI changed.
            if (!disposed && message.Msg == Callback && message.WParam.ToInt64() == IconId)
            {
                switch (message.LParam.ToInt64())
                {
                    case 0x0203: // WM_LBUTTONDBLCLK
                    case 0x0400: // NIN_SELECT
                    case 0x0401: // NIN_KEYSELECT
                        reveal();
                        return;
                    case 0x0205: // WM_RBUTTONUP
                    case 0x007B: // WM_CONTEXTMENU
                        if (!menu.Visible)
                        {
                            SetForegroundWindow(Handle);
                            menu.Show(Cursor.Position);
                            PostMessage(Handle, 0, IntPtr.Zero, IntPtr.Zero); // WM_NULL restores proper menu dismissal.
                        }
                        return;
                }
            }
            base.WndProc(ref message);
        }

        private void MenuClosed(object sender, ToolStripDropDownClosedEventArgs args)
        {
            if (!Registered || disposed || args.CloseReason == ToolStripDropDownCloseReason.ItemClicked) return;
            var data = CreateData();
            ShellNotifyIcon(SetFocus, ref data);
        }

        private NotifyIconData CreateData()
        {
            return new NotifyIconData { Size = (uint)Marshal.SizeOf(typeof(NotifyIconData)), Window = Handle, Id = IconId };
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            retry.Dispose();
            menu.Closed -= MenuClosed;
            if (Handle != IntPtr.Zero)
            {
                var data = CreateData();
                ShellNotifyIcon(Delete, ref data);
                DestroyHandle();
            }
            if (icon != null) icon.Dispose();
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NotifyIconData
        {
            internal uint Size;
            internal IntPtr Window;
            internal uint Id, Flags, CallbackMessage;
            internal IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Tooltip;
            internal uint State, StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] internal string Info;
            internal uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] internal string InfoTitle;
            internal uint InfoFlags;
            internal Guid Guid;
            internal IntPtr BalloonIcon;
        }

        [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern bool ShellNotifyIcon(uint command, ref NotifyIconData data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string message);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    }
}
