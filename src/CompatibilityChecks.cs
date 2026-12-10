using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using TrackpadForceClick;

namespace SurfacePenPeek
{
    internal enum ComponentState { Missing, Found, Verified, Failed, Restricted }

    internal sealed class ComponentCheck
    {
        internal readonly ComponentState State;
        internal readonly string Path, Detail;

        internal ComponentCheck(ComponentState state, string path = null, string detail = null)
        {
            State = state;
            Path = path;
            Detail = detail;
        }
    }

    internal sealed class CompatibilityReport
    {
        internal readonly ComponentCheck SystemTar, SevenZip, Peek;

        internal CompatibilityReport(ComponentCheck systemTar, ComponentCheck sevenZip, ComponentCheck peek)
        {
            SystemTar = systemTar;
            SevenZip = sevenZip;
            Peek = peek;
        }
    }

    internal static class CompatibilityChecks
    {
        private const int TimeoutMs = 2000;
        private const int PollMs = 30;
        private const int OutputLimit = 64 * 1024;

        // Run on a background worker. Only the two archive tools receive read-only CLI arguments.
        internal static CompatibilityReport Run(CancellationToken token)
        {
            var tar = Check(LocalPreviewSevenZip.SystemTarPath, "--version", token);
            if (!PreviewToolPolicy.CanLaunchThirdParty)
            {
                var restricted = new ComponentCheck(ComponentState.Restricted, detail: "请以普通权限运行以使用第三方预览组件");
                return new CompatibilityReport(tar, restricted, restricted);
            }
            var sevenZip = Check(LocalPreviewSevenZip.SevenZipPath, "i", token);
            var peek = Check(Preview.PeekPath, null, token);
            token.ThrowIfCancellationRequested();
            return new CompatibilityReport(tar, sevenZip, peek);
        }

        private static ComponentCheck Check(Func<string> locate, string arguments, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string path = null;
            try
            {
                path = locate();
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new ComponentCheck(ComponentState.Missing);
                if (arguments == null) return new ComponentCheck(ComponentState.Found, path);
                return VerifyExecutable(path, arguments, token);
            }
            catch (Win32Exception ex) { return Failed(path, "Windows 错误码 " + ex.NativeErrorCode); }
            catch (IOException ex) { return Failed(path, "读写错误 0x" + ex.HResult.ToString("X8")); }
            catch (UnauthorizedAccessException) { return Failed(path, "没有访问权限"); }
            catch (SecurityException) { return Failed(path, "没有访问权限"); }
            catch (InvalidOperationException) { return Failed(path, "无法启动或读取进程状态"); }
            catch (NotSupportedException) { return Failed(path, "当前系统无法执行检查"); }
            catch (ArgumentException) { return Failed(path, "可执行文件路径无效"); }
        }

        private static ComponentCheck VerifyExecutable(string path, string arguments, CancellationToken token)
        {
            var startup = new ProcessStartInfo(path, arguments) {
                WorkingDirectory = Path.GetDirectoryName(path),
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startup.EnvironmentVariables.Remove("TAR_READER_OPTIONS");
            startup.EnvironmentVariables.Remove("TAR_WRITER_OPTIONS");

            token.ThrowIfCancellationRequested();
            using (var process = new Process { StartInfo = startup })
            {
                if (!process.Start()) return Failed(path, "无法启动进程");
                Stream output = null, errors = null;
                try
                {
                    var elapsed = Stopwatch.StartNew();
                    output = process.StandardOutput.BaseStream;
                    errors = process.StandardError.BaseStream;
                    process.StandardInput.Close();
                    Task<bool> outputDrained = DrainOutput(output);
                    Task<bool> errorsDrained = DrainOutput(errors);

                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        if (FailedToRead(outputDrained) || FailedToRead(errorsDrained))
                            return Failed(path, "检查输出无法读取或超过上限");
                        long remaining = TimeoutMs - elapsed.ElapsedMilliseconds;
                        if (remaining <= 0) return Failed(path, "检查超时");
                        if (process.WaitForExit((int)Math.Min(PollMs, remaining)))
                        {
                            if (outputDrained.IsCompleted && errorsDrained.IsCompleted)
                            {
                                if (FailedToRead(outputDrained) || FailedToRead(errorsDrained))
                                    return Failed(path, "检查输出无法读取或超过上限");
                                int exitCode = process.ExitCode;
                                return exitCode == 0 ? new ComponentCheck(ComponentState.Verified, path) :
                                    Failed(path, "进程退出代码 " + exitCode);
                            }
                            // A child can exit before the final pipe read reports end-of-file.
                            Thread.Sleep((int)Math.Min(PollMs, remaining));
                        }
                    }
                }
                finally
                {
                    Stop(process);
                    if (output != null) output.Dispose();
                    if (errors != null) errors.Dispose();
                }
            }
        }

        private static async Task<bool> DrainOutput(Stream stream)
        {
            var buffer = new byte[4096];
            int consumed = 0, received;
            try
            {
                while ((received = await stream.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) != 0)
                {
                    consumed += received;
                    if (consumed > OutputLimit) return false;
                }
                return true;
            }
            catch (IOException) { return false; }
            catch (ObjectDisposedException) { return false; }
        }

        private static bool FailedToRead(Task<bool> pipe)
        {
            // The check is interested in exit status only. Discard the pipe contents.
            return pipe.IsCompleted && !pipe.GetAwaiter().GetResult();
        }

        private static void Stop(Process process)
        {
            try
            {
                if (process.HasExited) return;
                process.Kill();
                process.WaitForExit(150);
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }

        private static ComponentCheck Failed(string path, string detail)
        {
            return new ComponentCheck(ComponentState.Failed, path, detail);
        }
    }
}
