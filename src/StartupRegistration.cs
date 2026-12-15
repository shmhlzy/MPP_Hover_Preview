using System;
using System.IO;
using Microsoft.Win32;

namespace SurfacePenPeek
{
    internal enum StartupState { Disabled, Enabled, OtherPath }

    internal static class StartupRegistration
    {
        internal const string TrayArgument = "--tray";
        private const string TraySuffix = " " + TrayArgument;
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SurfacePenPeek";
        private const int MaximumCommandLength = 260;

        internal static StartupState Read(string executablePath, string key = RunKey)
        {
            using (var run = Registry.CurrentUser.OpenSubKey(key, false))
            {
                if (run == null) return StartupState.Disabled;
                var value = run.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                // The registry API can return its default for an unrecognized value kind.
                if (value == null) return ContainsOwnValue(run) ? StartupState.OtherPath : StartupState.Disabled;
                string command = value as string;
                if (command == null || !command.EndsWith(TraySuffix, StringComparison.Ordinal) ||
                    !string.Equals(command, BuildCommand(executablePath), StringComparison.OrdinalIgnoreCase))
                    return StartupState.OtherPath;

                try { return run.GetValueKind(ValueName) == RegistryValueKind.String ? StartupState.Enabled : StartupState.OtherPath; }
                catch (IOException)
                {
                    if (!ContainsOwnValue(run)) return StartupState.Disabled;
                    throw;
                }
            }
        }

        internal static void Write(string executablePath, bool enabled, string key = RunKey)
        {
            if (Read(executablePath, key) == StartupState.OtherPath)
                throw new IOException("同名启动项不属于当前便携包，请按 README.md 手动核对。");
            if (!enabled)
            {
                using (var run = Registry.CurrentUser.OpenSubKey(key, true))
                    if (run != null) run.DeleteValue(ValueName, false);
                return;
            }

            string command = BuildCommand(executablePath);
            if (command.Length > MaximumCommandLength)
                throw new ArgumentException("程序路径过长，请将程序移至较短的路径后再启用登录启动。", "executablePath");
            using (var run = Registry.CurrentUser.CreateSubKey(key))
            {
                if (run == null) throw new IOException("无法打开当前用户的登录启动注册表项。");
                run.SetValue(ValueName, command, RegistryValueKind.String);
            }
        }

        private static bool ContainsOwnValue(RegistryKey run)
        {
            return Array.Exists(run.GetValueNames(), name => string.Equals(name, ValueName, StringComparison.OrdinalIgnoreCase));
        }

        private static string BuildCommand(string executablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath) || executablePath.IndexOf('"') >= 0)
                throw new ArgumentException("程序路径无效。", "executablePath");
            string fullPath = Path.GetFullPath(executablePath);
            if (string.IsNullOrEmpty(Path.GetFileName(fullPath)))
                throw new ArgumentException("程序路径无效。", "executablePath");
            return "\"" + fullPath + "\"" + TraySuffix;
        }
    }
}
