using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace TrackpadForceClick
{
    internal static partial class LocalPreviewChecks
    {
        internal static int RunNetwork()
        {
            Check(PickerRowMetadata.FormatSize(9L << 29, false) != PickerRowMetadata.FormatSize(1L << 29, false),
                "StrFormatByteSizeW preserves the high bytes above 4 GiB");
            var dispatcher = PreviewSta.Draw(CancellationToken.None, ct => System.Windows.Threading.Dispatcher.CurrentDispatcher);
            Check(dispatcher.HasShutdownFinished, "drawing STA shuts down its dispatcher before returning");
            Check(PreviewNetwork.IsRemote(@"\\test.invalid\share\sample.pptx") &&
                PreviewNetwork.IsRemote(@"\\?\UNC\test.invalid\share\sample.pdf") &&
                !PreviewNetwork.IsRemote(@"\\.\pipe\preview"), "network paths exclude Windows device names");
            Check(PreviewNetwork.Issue(53) == LocalPreviewIssue.NetworkUnavailable &&
                PreviewNetwork.Issue(121) == LocalPreviewIssue.NetworkTimeout &&
                PreviewNetwork.Issue(5) == LocalPreviewIssue.NetworkUnreadable,
                "SMB unavailability, a timeout and access denied are distinct");

            using (var slots = new SemaphoreSlim(1))
            using (var started = new ManualResetEventSlim(false))
            using (var finish = new ManualResetEventSlim(false))
            {
                var pending = PreviewNetwork.ReadAsync(slots, token => {
                    started.Set();
                    finish.Wait();
                    return true;
                }, CancellationToken.None, 250);
                try
                {
                    Check(started.Wait(1500), "the blocking fixture started");
                    try { pending.GetAwaiter().GetResult(); throw new InvalidOperationException("Network read must time out when it makes no progress"); }
                    catch (TimeoutException) { }
                    Check(slots.CurrentCount == 0, "the blocked worker keeps its slot after timing out");
                    try
                    {
                        PreviewNetwork.ReadAsync(slots, token => true, CancellationToken.None).GetAwaiter().GetResult();
                        throw new InvalidOperationException("a saturated network queue must decline new work");
                    }
                    catch (LocalPreviewReadException ex)
                    { Check(ex.Issue == LocalPreviewIssue.NetworkBusy, "network pool saturation has a visible issue"); }
                }
                finally { finish.Set(); }
                Check(SpinWait.SpinUntil(() => slots.CurrentCount == 1, 1500), "a released network worker restores capacity");
            }

            using (var slots = new SemaphoreSlim(1))
            using (var fixtures = new Fixtures())
            {
                var watch = Stopwatch.StartNew();
                int read = PreviewNetwork.ReadAsync(slots, token => {
                    int count = 0;
                    using (var file = PreviewNetwork.OpenRead(fixtures.Text, FileShare.Read))
                    {
                        for (int i = 0; i < 14; i++)
                        {
                            token.ThrowIfCancellationRequested();
                            Thread.Sleep(60);
                            file.Position = 0;
                            if (file.ReadByte() >= 0) count++;
                        }
                    }
                    return count;
                }, CancellationToken.None, 600).GetAwaiter().GetResult();
                Check(read == 14 && watch.ElapsedMilliseconds > 600, "progress keeps a slow read alive past the idle budget");
            }
            using (var limit = new SemaphoreSlim(1, 1))
            {
                try
                {
                    PreviewNetwork.ReadAsync(limit, ct => {
                        for (int i = 0; i < 150 && !ct.IsCancellationRequested; i++) { PreviewNetwork.Progress(); Thread.Sleep(10); }
                        return false;
                    }, CancellationToken.None, totalMs: 80).GetAwaiter().GetResult();
                    throw new InvalidOperationException("Network deadline was ignored");
                }
                catch (TimeoutException) { Check(limit.Wait(2000), "total timeout cancels a reader even while it reports progress"); }
            }
            return 10;
        }

        internal static void RunNetworkIsolationSmoke()
        {
            using (var fixtures = new Fixtures())
            using (var started = new CountdownEvent(2))
            using (var release = new ManualResetEventSlim(false))
            {
                Func<CancellationToken, LocalPreviewContent> stalled = token => {
                    started.Signal();
                    release.Wait();
                    return null;
                };
                Task<LocalPreviewContent> first = PreviewSession.ReadNetworkContent(stalled, CancellationToken.None);
                Task<LocalPreviewContent> second = PreviewSession.ReadNetworkContent(stalled, CancellationToken.None);
                try
                {
                    Check(started.Wait(2000), "both network content slots are occupied");
                    var area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                    var anchor = new Rectangle(area.Left + 150, area.Top + 150, 48, 48);
                    CheckSession(fixtures.Text, anchor, root => Find<TextBox>(root, text => text.Text.Contains(Marker)) != null);
                    Check(!first.IsCompleted && !second.IsCompleted, "the local preview loads while both network reads are blocked");
                }
                finally { release.Set(); Task.WaitAll(first, second); }
            }
            Console.WriteLine("Local preview rendered with both remote content slots deliberately blocked.");
        }
    }
}
