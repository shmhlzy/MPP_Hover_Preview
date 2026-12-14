using System;
using System.Runtime.InteropServices;
using TrackpadForceClick;

namespace SurfacePenPeek
{
    internal static class SettingsActivation
    {
        internal static readonly uint Message = RegisterWindowMessage("SurfacePenPeek.ShowSettings.V1");
        private const string SettingWindowProperty = "SurfacePenPeek.SettingsWindow.V1";

        internal static void Register(IntPtr window)
        {
            // This message only reveals the settings UI and takes no parameters.
            ChangeWindowMessageFilterEx(window, Message, 1, IntPtr.Zero);
            SetProp(window, SettingWindowProperty, new IntPtr(1));
        }

        internal static void Unregister(IntPtr window) { RemoveProp(window, SettingWindowProperty); }

        internal static void RevealExisting()
        {
            if (Message == 0) return;
            bool delivered = false;
            EnumWindows(delegate(IntPtr window, IntPtr unused) {
                if (GetProp(window, SettingWindowProperty) == IntPtr.Zero) return true;
                uint process;
                if (Native.GetWindowThreadProcessId(window, out process) == 0 || process == 0) return true;
                AllowSetForegroundWindow(process);
                delivered = PostMessage(window, Message, IntPtr.Zero, IntPtr.Zero);
                return !delivered;
            }, IntPtr.Zero);
            // An older running instance has no window marker.
            if (!delivered) PostMessage(new IntPtr(0xffff), Message, IntPtr.Zero, IntPtr.Zero);
        }

        private delegate bool EnumWindow(IntPtr window, IntPtr state);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindow callback, IntPtr state);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr window, string name, IntPtr value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr RemoveProp(IntPtr window, string name);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint process);
        [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr filter);
    }
}
