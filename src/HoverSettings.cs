using System;
using System.Globalization;
using System.IO;

namespace SurfacePenPeek
{
    internal sealed class HoverSettings
    {
        internal const int DefaultDelay = 450, MinimumDelay = 150, MaximumDelay = 2000;
        internal const int DefaultStrength = 85, MaximumStrength = 100;
        internal static readonly string SettingsFile = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "SurfacePenPeek", "settings.txt");

        internal int Delay = DefaultDelay;
        internal bool Haptics = true;
        internal bool CloseRetainedOnFocusLoss;
        internal int OpeningStrength = DefaultStrength, ClosingStrength = DefaultStrength;
        internal CloseTrigger AutoClose = CloseTrigger.All;

        internal static HoverSettings Load(string path)
        {
            var settings = new HoverSettings();
            string[] lines;
            try { lines = File.ReadAllLines(path); }
            catch (IOException) { return settings; }
            catch (UnauthorizedAccessException) { return settings; }

            foreach (string line in lines)
            {
                string[] entry = line.Split(new[] { '=' }, 2);
                if (entry.Length != 2) continue;
                string key = entry[0].Trim(), value = entry[1].Trim();
                int number;
                bool enabled;
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                {
                    switch (key)
                    {
                        case "HoverDelayMs": settings.Delay = Math.Max(MinimumDelay, Math.Min(MaximumDelay, number)); break;
                        case "OpeningStrength": settings.OpeningStrength = ClampStrength(number); break;
                        case "ClosingStrength": settings.ClosingStrength = ClampStrength(number); break;
                        case "AutoClose":
                            if (number >= 0 && number <= (int)CloseTrigger.All) settings.AutoClose = (CloseTrigger)number;
                            break;
                    }
                }
                if (key == "Haptics" && bool.TryParse(value, out enabled)) settings.Haptics = enabled;
                if (key == "CloseRetainedOnFocusLoss" && bool.TryParse(value, out enabled))
                    settings.CloseRetainedOnFocusLoss = enabled;
            }
            return settings;
        }

        internal void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".new";
            File.WriteAllLines(temporary, new[] {
                "HoverDelayMs=" + Delay.ToString(CultureInfo.InvariantCulture), "Haptics=" + Haptics,
                "AutoClose=" + ((int)AutoClose).ToString(CultureInfo.InvariantCulture),
                "CloseRetainedOnFocusLoss=" + CloseRetainedOnFocusLoss,
                "OpeningStrength=" + OpeningStrength.ToString(CultureInfo.InvariantCulture),
                "ClosingStrength=" + ClosingStrength.ToString(CultureInfo.InvariantCulture)
            });
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }

        private static int ClampStrength(int strength) { return Math.Max(0, Math.Min(MaximumStrength, strength)); }
    }
}
