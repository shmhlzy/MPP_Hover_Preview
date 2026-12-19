using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace TrackpadForceClick
{
    internal static partial class LocalPreviewChecks
    {
        internal static int RunImageLimits()
        {
            int count = 0;
            Action<bool, string> test = (ok, message) => { Check(ok, message); count++; };
            var path = Path.Combine(Path.GetTempPath(), "preview-" + Guid.NewGuid().ToString("N") + ".dng");
            var size = new Size(180, 180);
            try
            {
                test(PeekImagePreviewer.FormatImageBytes(100000000).StartsWith("100 MB"), "decimal image size units");
                WriteRawPreview(path, true, 16001, 16000);
                var fallback = PeekImagePreviewer.DecodePreview(path, size, CancellationToken.None);
                test(fallback.EmbeddedOnly && fallback.Image != null && fallback.Image.IsFrozen &&
                    fallback.Issue == LocalPreviewIssue.None, "a high-pixel-count raw uses only its embedded JPEG");
                WriteRawPreview(path, true);
                using (var raw = File.OpenWrite(path)) raw.SetLength(PeekImagePreviewer.MaxFileBytes + 1);
                var largeRaw = PeekImagePreviewer.DecodePreview(path, size, CancellationToken.None);
                test(largeRaw.EmbeddedOnly && largeRaw.Image != null && BitmapIs(largeRaw.Image, true),
                    "an oversized raw can show its small embedded JPEG");
                using (var raw = File.OpenWrite(path))
                {
                    // The TIFF JPEG length field is at offset 30. A large declaration is rejected.
                    raw.Position = 30;
                    raw.Write(BitConverter.GetBytes(24 * 1024 * 1024 + 1), 0, 4);
                }
                var refused = PeekImagePreviewer.DecodePreview(path, size, CancellationToken.None);
                test(refused.Image == null && refused.Issue == LocalPreviewIssue.ImageFileTooLarge,
                    "an oversized raw without a safe JPEG retains the file-size reason");
                string image = Path.ChangeExtension(path, ".jpg");
                try
                {
                    using (var jpg = File.Create(image)) jpg.SetLength(PeekImagePreviewer.MaxFileBytes + 1);
                    test(PeekImagePreviewer.DecodePreview(image, size, CancellationToken.None).Issue == LocalPreviewIssue.ImageFileTooLarge &&
                        PeekImagePreviewer.DecodeThumbnail(image, 100) == null, "file length checked before decoding");
                    using (var slots = new SemaphoreSlim(1))
                    {
                        var remote = PreviewNetwork.ReadAsync(slots, ct => PeekImagePreviewer.DecodePreview(image, size, ct),
                            CancellationToken.None).GetAwaiter().GetResult();
                        test(remote.Issue == LocalPreviewIssue.ImageFileTooLarge, "network decode preserves size errors");
                    }
                    File.WriteAllBytes(image, new byte[] { 1, 2, 3 });
                    var broken = PeekImagePreviewer.DecodePreview(image, size, CancellationToken.None);
                    test(broken.Issue == LocalPreviewIssue.None && broken.Image == null, "ordinary decode failure is not a size refusal");
                }
                finally { File.Delete(image); }

                var snapshot = PreviewFileAvailability.Read(path).WithIssue(LocalPreviewIssue.ImageTooManyPixels);
                var details = LocalPreviewContent.ReadCloudDetails(path, snapshot, CancellationToken.None, new Size(16001, 16000));
                test(details.Issue == LocalPreviewIssue.ImageTooManyPixels && !PeekFallback.AllowsContent(details.Issue) &&
                    details.Details.Any(pair => pair.Value.Contains("16001 × 16000")) &&
                    details.Details.Any(pair => pair.Value.Contains("2.56 亿")), "details explain the specific limit without re-opening the body");
            }
            finally { File.Delete(path); }
            return count;
        }

        // Use actual large rasters outside the regular CI tests. The caller provides
        // 151/200/256 MP JPEGs, a 200 MP PNG, over-limit JPEG and PNG, and a padded JPEG.
        internal static void ImageLimitSmoke(string samples, Action<string, Func<System.Windows.DependencyObject, bool>> checkHover)
        {
            foreach (var file in new[] { "camera.jpg", "phone.jpg", "edge.jpg", "compressed.png" })
            {
                string path = Path.Combine(samples, file);
                checkHover(path, root => Find<System.Windows.Controls.Image>(root, item => {
                    var bitmap = item.Source as BitmapSource;
                    return bitmap != null && bitmap.PixelWidth > 300;
                }) != null && Find<TextBlock>(root, text => text.Name == "PreviewImageInformation" && text.Text.Contains("像素")) != null);
                Console.WriteLine("Full preview passed: " + file);
            }
            foreach (var file in new[] { "excess.jpg", "oversize.png", "bytes.jpg" })
            {
                string reason = file == "bytes.jpg" ? "100 MB" : "2.56 亿";
                checkHover(Path.Combine(samples, file), root =>
                    Find<TextBlock>(root, text => text.Name == "PreviewIssueText" && text.Text == "图片过大") != null &&
                    Find<TextBlock>(root, text => text.Text.Contains(reason)) != null);
                Console.WriteLine("Size notice passed: " + file);
            }
            var raw = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dng");
            try
            {
                WriteRawPreview(raw, true);
                using (var stream = File.OpenWrite(raw)) stream.SetLength(PeekImagePreviewer.MaxFileBytes + 1);
                checkHover(raw, root => ImageIs(root, true) &&
                    Find<TextBlock>(root, text => text.Name == "PreviewImageInformation" && text.Text.Contains("仅显示内嵌图") &&
                        text.Text.Contains("6000 × 4000")) != null);
                File.WriteAllBytes(raw, new byte[24]);
                using (var stream = File.OpenWrite(raw)) stream.SetLength(PeekImagePreviewer.MaxFileBytes + 1);
                checkHover(raw, root => Find<TextBlock>(root, text => text.Name == "PreviewIssueText" && text.Text == "图片过大") != null);
                Console.WriteLine("RAW preview and refusal passed.");
            }
            finally { File.Delete(raw); }
        }
    }
}
