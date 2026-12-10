using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Security.Principal;

namespace SurfacePenPeek
{
    internal static class PreviewToolPolicy
    {
        internal static readonly bool CanLaunchThirdParty = IsNonAdministrator();

        private static bool IsNonAdministrator()
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                    return !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal static bool VerifyBundledSevenZip(string directory)
        {
            try
            {
                using (var manifest = typeof(PreviewToolPolicy).Assembly.GetManifestResourceStream("SurfacePenPeek.7zip.sha256"))
                {
                    if (manifest == null) return false;
                    var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
                    using (var reader = new StreamReader(manifest))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                            if (line.Length > 66 && line[64] == ' ' && line[65] == ' ')
                                hashes.Add(line.Substring(66), line.Substring(0, 64));
                    }
                    using (var sha = SHA256.Create())
                    {
                        foreach (string name in new[] { "7z.exe", "7z.dll" })
                        {
                            string expected;
                            if (!hashes.TryGetValue(name, out expected)) return false;
                            using (var file = File.OpenRead(Path.Combine(directory, name)))
                            {
                                string actual = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                                if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase)) return false;
                            }
                        }
                    }
                }
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
        }
    }
}
