using System.Drawing;
using System.Windows.Forms;

namespace SurfacePenPeek
{
    internal static class AppIcon
    {
        // Settings and diagnostics windows share this icon for the lifetime of the app.
        internal static readonly Icon Window = Load(SystemInformation.IconSize);

        internal static Icon Load(Size size)
        {
            using (var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("SurfacePenPeek.App.ico"))
                return new Icon(stream, size.Width, size.Height);
        }
    }
}
