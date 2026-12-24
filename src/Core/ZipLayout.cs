using System;
using System.Collections.Generic;
using System.Linq;

namespace PeglinModHub.Core
{
    /// <summary>Raised with a message fit to show the player when a package can't be installed.</summary>
    public sealed class PackageException : Exception
    {
        public PackageException(string message) : base(message) { }
    }

    /// <summary>Where each file in a package goes, following the folder rules mod managers use.</summary>
    public static class ZipLayout
    {
        public const int MaxFiles = 5000;
        public const long MaxBytes = 500L * 1024 * 1024;

        public struct Entry
        {
            public string Name;
            public long Size;

            public Entry(string name, long size)
            {
                Name = name;
                Size = size;
            }
        }

        /// <summary>
        /// Maps each file's name in the zip to its place under the BepInEx folder. Files in plugins/ and patchers/
        /// (or loose ones, which count as plugins) go to a folder named after the package; config/ goes to config.
        /// </summary>
        public static Dictionary<string, string> Map(string fullName, IEnumerable<Entry> entries)
        {
            List<Entry> files = entries.Where(e => !e.Name.EndsWith("/") && !e.Name.EndsWith("\\")).ToList();
            if (files.Count > MaxFiles) throw new PackageException("The package has too many files.");
            long total = 0;
            foreach (Entry e in files)
            {
                if (e.Size < 0 || e.Size > MaxBytes || (total += e.Size) > MaxBytes) throw new PackageException("The package is too large.");
            }

            var map = new Dictionary<string, string>();
            var targets = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            bool hasDll = false;
            foreach (Entry e in files)
            {
                string[] parts = SafeParts(e.Name);
                int start = parts.Length > 1 && Is(parts[0], "BepInEx") ? 1 : 0;
                string rest = string.Join("/", parts.Skip(start + 1));
                string target;
                bool inFolder = parts.Length - start > 1;
                if (inFolder && (Is(parts[start], "core") || Is(parts[start], "monomod")))
                {
                    throw new PackageException("This package changes BepInEx itself, so it has to be installed with a mod manager or by hand.");
                }
                if (inFolder && Is(parts[start], "config")) target = "config/" + rest;
                else if (inFolder && Is(parts[start], "patchers")) target = "patchers/" + fullName + "/" + rest;
                else if (inFolder && Is(parts[start], "plugins")) target = "plugins/" + fullName + "/" + rest;
                else target = "plugins/" + fullName + "/" + string.Join("/", parts.Skip(start));

                bool dll = target.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
                if (dll && fullName != PendingChanges.OwnKey && ModScanner.IsOwnFile(target)) throw new PackageException("The package has a file that belongs to PeglinModHub.");
                if (targets.TryGetValue(target, out Entry other))
                {
                    // Some packages have their readme or icon both at the top and in plugins. The one at the top is the package's own.
                    bool otherInFolder = other.Name.IndexOfAny(new[] { '/', '\\' }) >= 0;
                    if (dll || inFolder == otherInFolder) throw new PackageException("The package contains the same file twice.");
                    if (inFolder) continue;
                    map.Remove(other.Name);
                }
                targets[target] = e;
                hasDll |= dll && !target.StartsWith("config/");
                map[e.Name] = target;
            }
            if (!hasDll) throw new PackageException("The package has no mod in it.");
            return map;
        }

        private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>The path's parts, refusing any that could lead outside the folder it's extracted to.</summary>
        internal static string[] SafeParts(string name)
        {
            string[] parts = name.Replace('\\', '/').Split('/');
            // Windows drops trailing dots and spaces, so ".. " is as dangerous as "..".
            if (parts.Any(p => p.TrimEnd('.', ' ').Length == 0 || p.Any(c => c < 32 || "<>:\"|?*".IndexOf(c) >= 0)))
            {
                throw new PackageException("The package has an unsafe file name in it.");
            }
            return parts;
        }
    }
}
