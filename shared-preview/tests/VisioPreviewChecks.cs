using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screen = System.Windows.Forms.Screen;
using Size = System.Drawing.Size;

namespace TrackpadForceClick
{
    internal static partial class LocalPreviewChecks
    {
        internal static int RunVisio()
        {
            string file = TemporaryVisioPath();
            try
            {
                WriteVisioFixture(file);
                Check(Kind(file) == LocalPreviewKind.Visio, "VSDX opens in the paged Visio viewer");
                var first = LocalPreviewVisio.Read(file, 0, new Size(720, 480), CancellationToken.None);
                Check(first.Kind == LocalPreviewKind.Visio && first.PageIndex == 0 && first.PageCount == 2 &&
                    first.PageTitle == "设备启动", "Visio reads page order and localized titles");
                Check(first.PageImage != null && first.PageImage.IsFrozen && HasDiagram(first.PageImage),
                    "Visio renders actual geometry when the package has no thumbnail");
                var second = LocalPreviewVisio.Read(file, 1, new Size(720, 480), CancellationToken.None);
                Check(second.PageIndex == 1 && second.PageTitle == "故障处理" && second.Text.Contains("切断输出") &&
                    second.PageImage != null && HasDiagram(second.PageImage), "Visio reads the requested drawing and shape labels");
                try
                {
                    LocalPreviewVisio.Read(file, 0, new Size(720, 480), new CancellationToken(true));
                    Check(false, "Visio honors cancellation before opening the package");
                }
                catch (OperationCanceledException) { }
            }
            finally { File.Delete(file); }
            return 5;
        }

        private static bool HasDiagram(BitmapSource source)
        {
            var image = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int stride = image.PixelWidth * 4;
            var pixels = new byte[stride * image.PixelHeight];
            image.CopyPixels(pixels, stride, 0);
            int changed = 0;
            for (int i = 0; i < pixels.Length; i += 4)
                if (pixels[i + 3] > 128 && (pixels[i] < 219 || pixels[i + 1] < 219 || pixels[i + 2] < 219)) changed++;
            return changed > image.PixelWidth * image.PixelHeight / 200;
        }

        private const string VisioNamespace = "http://schemas.microsoft.com/office/visio/2012/main";
        private const string PackageRelations = "http://schemas.openxmlformats.org/package/2006/relationships";
        private const string DocumentRelations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string VisioRelations = "http://schemas.microsoft.com/visio/2010/relationships/";

        private static string TemporaryVisioPath()
        {
            return Path.Combine(Path.GetTempPath(), "设备启动流程-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".vsdx");
        }

        private static void WriteVisioFixture(string file)
        {
            using (var output = new FileStream(file, FileMode.CreateNew))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
            {
                WriteVisioPart(zip, "[Content_Types].xml", "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>" +
                    "<Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/>" +
                    "<Default Extension='xml' ContentType='application/xml'/>" +
                    "<Override PartName='/visio/document.xml' ContentType='application/vnd.ms-visio.drawing.main+xml'/>" +
                    "<Override PartName='/visio/pages/pages.xml' ContentType='application/vnd.ms-visio.pages+xml'/>" +
                    "<Override PartName='/visio/pages/page1.xml' ContentType='application/vnd.ms-visio.page+xml'/>" +
                    "<Override PartName='/visio/pages/page2.xml' ContentType='application/vnd.ms-visio.page+xml'/></Types>");
                WriteVisioPart(zip, "_rels/.rels", VisioRelationship("document", "visio/document.xml"));
                WriteVisioPart(zip, "visio/document.xml", "<VisioDocument xmlns='" + VisioNamespace + "'/>");
                WriteVisioPart(zip, "visio/_rels/document.xml.rels", VisioRelationship("pages", "pages/pages.xml"));
                string sheet = "<PageSheet>" + VCell("PageWidth", 10) + VCell("PageHeight", 6) + "</PageSheet>";
                WriteVisioPart(zip, "visio/pages/pages.xml", "<Pages xmlns='" + VisioNamespace + "' xmlns:r='" + DocumentRelations + "'>" +
                    "<Page ID='0' Name='设备启动' NameU='Startup'>" + sheet + "<Rel r:id='rId1'/></Page>" +
                    "<Page ID='1' Name='故障处理' NameU='Fault'>" + sheet + "<Rel r:id='rId2'/></Page></Pages>");
                WriteVisioPart(zip, "visio/pages/_rels/pages.xml.rels", "<Relationships xmlns='" + PackageRelations + "'>" +
                    "<Relationship Id='rId1' Type='" + VisioRelations + "page' Target='page1.xml'/>" +
                    "<Relationship Id='rId2' Type='" + VisioRelations + "page' Target='page2.xml'/></Relationships>");
                WriteVisioPart(zip, "visio/pages/page1.xml", DiagramPage("启动设备", "联锁确认", "开启输出", "#D8E8FF"));
                WriteVisioPart(zip, "visio/pages/page2.xml", DiagramPage("检测告警", "切断输出", "记录故障", "#FFE0CC"));
            }
        }

        private static string VisioRelationship(string type, string target)
        {
            return "<Relationships xmlns='" + PackageRelations + "'><Relationship Id='rId1' Type='" +
                VisioRelations + type + "' Target='" + target + "'/></Relationships>";
        }

        private static void WriteVisioPart(ZipArchive zip, string path, string content)
        {
            using (var file = zip.CreateEntry(path).Open())
            using (var writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(content);
        }

        private static string DiagramPage(string start, string decision, string end, string fill)
        {
            return "<PageContents xmlns='" + VisioNamespace + "'><Shapes>" +
                Box(1, 2, start, fill) + Box(2, 5, decision, fill) + Box(3, 8, end, fill) +
                Link(4, 3.1, 3.9) + Link(5, 6.1, 6.9) + "</Shapes></PageContents>";
        }

        private static string Box(int id, double x, string label, string fill)
        {
            return "<Shape ID='" + id + "' Type='Shape'>" + VCell("PinX", x) + VCell("PinY", 3) +
                VCell("Width", 2.2) + VCell("Height", 1.2) + VCell("LocPinX", 1.1) + VCell("LocPinY", 0.6) +
                VCell("LineWeight", 0.025) + VCell("LineColor", "#23508B") + VCell("FillForegnd", fill) +
                VCell("FillPattern", 1) + VCell("LinePattern", 1) +
                "<Section N='Geometry' IX='0'>" + VRow(1, "MoveTo", 0, 0) + VRow(2, "LineTo", 2.2, 0) +
                VRow(3, "LineTo", 2.2, 1.2) + VRow(4, "LineTo", 0, 1.2) + VRow(5, "LineTo", 0, 0) +
                "</Section><Section N='Character'><Row IX='0'>" + VCell("Size", 0.25) + VCell("Color", "#102F4E") +
                "</Row></Section><Text>" + label + "</Text></Shape>";
        }

        private static string Link(int id, double left, double right)
        {
            return "<Shape ID='" + id + "' Type='Shape'>" + VCell("PinX", (left + right) / 2) + VCell("PinY", 3) +
                VCell("Width", right - left) + VCell("Height", 0) + VCell("LocPinX", (right - left) / 2) +
                VCell("BeginX", left) + VCell("BeginY", 3) + VCell("EndX", right) + VCell("EndY", 3) +
                VCell("LineColor", "#23508B") + VCell("LineWeight", 0.025) + VCell("LinePattern", 1) + VCell("EndArrow", 4) +
                "</Shape>";
        }

        private static string VCell(string name, double value) { return VCell(name, value.ToString(CultureInfo.InvariantCulture)); }
        private static string VCell(string name, string value) { return "<Cell N='" + name + "' V='" + value + "'/>"; }
        private static string VRow(int index, string type, double x, double y)
        {
            return "<Row IX='" + index + "' T='" + type + "'>" + VCell("X", x) + VCell("Y", y) + "</Row>";
        }
    }
}
