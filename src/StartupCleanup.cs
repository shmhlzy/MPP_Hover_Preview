using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SurfacePenPeek
{
    // Only a matching Run command proves that the startup state belongs to this package.
    internal static class StartupCleanup
    {
        private const string Name = "SurfacePenPeek";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovalKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        private static string ApprovalPath(string key)
        {
            return key == RunKey ? ApprovalKey : key + ".State";
        }

        private static StartupState Inspect(RegistryKey run, string executable)
        {
            if (run == null || !run.GetValueNames().Contains(Name, StringComparer.OrdinalIgnoreCase))
                return StartupState.Disabled;
            var command = run.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            string expected = "\"" + Path.GetFullPath(executable) + "\" " + StartupRegistration.TrayArgument;
            return run.GetValueKind(Name) == RegistryValueKind.String &&
                string.Equals(command, expected, StringComparison.OrdinalIgnoreCase) &&
                command.EndsWith(" " + StartupRegistration.TrayArgument, StringComparison.Ordinal)
                    ? StartupState.Enabled : StartupState.OtherPath;
        }

        private static byte[] State(RegistryKey key)
        {
            if (key == null || !key.GetValueNames().Contains(Name, StringComparer.OrdinalIgnoreCase)) return null;
            var bytes = key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as byte[];
            if (bytes == null || key.GetValueKind(Name) != RegistryValueKind.Binary)
                throw new IOException("无法核实任务管理器里的启动状态，请按 README.md 手动核对。");
            return bytes;
        }

        internal static bool Remove(string executable, string key, Func<string, bool> confirm)
        {
            string statePath = ApprovalPath(key);
            using (var run = Registry.CurrentUser.OpenSubKey(key))
            {
                var found = Inspect(run, executable);
                if (found == StartupState.Disabled) return false;
                if (found == StartupState.OtherPath)
                    throw new IOException("同名启动项指向其他位置或命令格式不同，已保留。请按 README.md 手动核对。");
            }
            byte[] state;
            using (var approved = Registry.CurrentUser.OpenSubKey(statePath)) state = State(approved);
            if (!confirm("移除当前账户的登录启动项" + (state == null ? "" : "和任务管理器中的启动状态") +
                "？\n\n" + executable + "\n\n预览设置会保留。移除后请从托盘退出，再移动或删除文件夹。")) return false;

            using (var run = Registry.CurrentUser.OpenSubKey(key, true))
            using (var approved = Registry.CurrentUser.OpenSubKey(statePath, state != null))
            {
                var now = State(approved);
                if (Inspect(run, executable) != StartupState.Enabled ||
                    (state == null ? now != null : now == null || !state.SequenceEqual(now)))
                    throw new IOException("检查后启动项发生了变化，请重新检查。");
                run.DeleteValue(Name, false);
                if (Inspect(run, executable) != StartupState.Disabled)
                    throw new IOException("启动项已被重新登记，已保留启动状态。");
                if (state != null)
                {
                    var final = State(approved);
                    if (final != null && !state.SequenceEqual(final))
                        throw new IOException("登录命令已移除，但启动状态已改变，请手动核对。");
                    if (final != null) approved.DeleteValue(Name, false);
                }
            }
            using (var run = Registry.CurrentUser.OpenSubKey(key))
            using (var approved = Registry.CurrentUser.OpenSubKey(statePath))
                if (Inspect(run, executable) != StartupState.Disabled || State(approved) != null)
                    throw new IOException("复查时仍有启动记录，请按 README.md 核对。");
            return true;
        }

        internal static bool Show(IWin32Window owner, string executable, string key = RunKey)
        {
            const string title = "移除当前便携包的启动项";
            bool asked = false;
            try
            {
                bool removed = Remove(executable, key, delegate(string message) {
                    asked = true;
                    return MessageBox.Show(owner, message, title, MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                });
                if (removed || !asked)
                    MessageBox.Show(owner, removed ? "已移除并复查。现在可以从托盘退出了。" :
                        "未找到当前便携包的登录命令。旧版或单独的启动状态请按 README.md 手动核对。",
                        title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return removed;
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException || e is SecurityException || e is ArgumentException)) throw;
                MessageBox.Show(owner, "未完成移除。\n" + e.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }
    }
}
