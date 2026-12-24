using System;
using System.Collections.Generic;
using System.Linq;

namespace PeglinModHub.Core
{
    /// <summary>A mod's DLL, by its path under BepInEx without the ".old" a disabled one carries.</summary>
    public sealed class ModFile
    {
        public string Path;
        public bool Active;

        /// <summary>A ".dll.old" is there (alone when disabled, or beside a newer copy that was put in by hand).</summary>
        public bool HasOld;

        /// <summary>The path of the copy in use, or of the disabled one.</summary>
        public string PathNow => Active ? Path : Path + ".old";
    }

    /// <summary>What a DLL says about itself.</summary>
    public sealed class PluginMeta
    {
        public string Guid;
        public string Name;
        public string Version;
        public List<string> Requires = new List<string>();
    }

    /// <summary>A mod on disk: a folder under plugins and/or patchers, or a single loose DLL.</summary>
    public sealed class InstalledMod
    {
        /// <summary>The folder's name, or the loose DLL's file name.</summary>
        public string Key;

        /// <summary>The mod's folders under BepInEx; empty for a loose DLL.</summary>
        public List<string> Folders = new List<string>();
        public List<ModFile> Files = new List<ModFile>();
        public List<PluginMeta> Plugins = new List<PluginMeta>();
        public string ManifestName;
        public string ManifestVersion;

        /// <summary>Installed from the Mods screen.</summary>
        public bool InstalledHere;

        /// <summary>Installed from the Mods screen, but its folders also have files that didn't come with it or have been changed.</summary>
        public bool HasOtherFiles;

        /// <summary>Everything in its folders can be downloaded again, so nothing is lost by erasing them.</summary>
        public bool CanErase => InstalledHere && !HasOtherFiles;

        /// <summary>The names of the plugins in a folder that was put together by hand and holds more than one; they all change together.</summary>
        public List<string> SharedFolder
        {
            get
            {
                // A manifest only speaks for the whole folder if a mod manager named the folder after it. Several mods unpacked into one leave the last one's.
                bool whole = InstalledHere || IsSelf || (ManifestName != null && Key.EndsWith("-" + ManifestName, StringComparison.OrdinalIgnoreCase));
                List<string> names = whole ? new List<string>() : Plugins.Select(p => p.Name).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
                return names.Count > 1 ? names : new List<string>();
            }
        }

        /// <summary>This mod itself, which can't switch itself off.</summary>
        public bool IsSelf;

        /// <summary>When it was downloaded or put in place.</summary>
        public DateTime Added;

        /// <summary>Its page on Thunderstore, if it could be matched to one.</summary>
        public Package Package;

        /// <summary>Thunderstore's list has been read and doesn't have it.</summary>
        public bool Unlisted;

        /// <summary>Parts of Peglin it uses that this version doesn't have; null until that's been checked.</summary>
        public List<string> Missing;

        public bool Enabled => Files.Any(f => f.Active);

        /// <summary>
        /// The manifest's version, unless the DLL says it's newer (it was replaced by hand and the manifest wasn't).
        /// </summary>
        public string Version
        {
            get
            {
                string plugin = Plugins.Select(p => p.Version).FirstOrDefault(v => v != null);
                return ManifestVersion == null || VersionNumber.IsNewer(plugin, ManifestVersion) ? plugin ?? "" : ManifestVersion;
            }
        }

        public string DisplayName
        {
            get
            {
                if (Package != null) return Package.DisplayName;
                string name = ManifestName ?? Plugins.Select(p => p.Name).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? BaseName(Key);
                return Unlisted || IsSelf ? Names.WithoutPrefix(name) : name.Replace('_', ' ');
            }
        }

        public bool HasUpdate => Package != null && VersionNumber.IsNewer(Package.Version, Version);

        /// <summary>
        /// Whether the readme and icon in the mod's folder are as new as Thunderstore's. They can be older than the mod
        /// itself, when only its DLL was replaced by hand.
        /// </summary>
        public bool FilesAreCurrent => Package == null || (VersionNumber.TryParse(ManifestVersion, out _) && !VersionNumber.IsNewer(Package.Version, ManifestVersion));

        internal static string BaseName(string key) => key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? key.Substring(0, key.Length - 4) : key;
    }

    public static class InstalledMods
    {
        /// <summary>
        /// Finds each mod's Thunderstore page: by the Owner-Name folder mod managers use, then the manifest's name,
        /// then the names of the plugin and its DLL. A name two packages share is left unmatched.
        /// </summary>
        public static void Match(IEnumerable<InstalledMod> mods, PackageIndex index)
        {
            ILookup<string, Package> byName = index.Packages.Where(p => !Catalogue.IsBepInEx(p.Owner)).ToLookup(p => Simplify(p.Name));
            foreach (InstalledMod mod in mods)
            {
                // One that came from Thunderstore is only ever updated from its own page, never from one with a similar name.
                mod.Package = index.Find(mod.Key) ?? (mod.IsSelf || mod.InstalledHere ? new string[0] : Names(mod)).Select(n => Single(byName, n)).FirstOrDefault(p => p != null);
                // This mod isn't on the list, but it isn't the player's own either.
                mod.Unlisted = mod.Package == null && !mod.IsSelf;
            }
        }

        private static IEnumerable<string> Names(InstalledMod mod)
        {
            if (mod.ManifestName != null)
            {
                yield return mod.ManifestName;
                yield break;
            }
            foreach (PluginMeta p in mod.Plugins)
            {
                yield return p.Name;
                yield return p.Guid;
            }
            foreach (ModFile f in mod.Files)
            {
                string name = InstalledMod.BaseName(f.Path.Substring(f.Path.LastIndexOf('/') + 1));
                yield return name;
                yield return name.Substring(name.LastIndexOf('.') + 1);
                if (name.EndsWith("Plugin", StringComparison.OrdinalIgnoreCase)) yield return name.Substring(0, name.Length - 6);
            }
        }

        private static Package Single(ILookup<string, Package> byName, string name)
        {
            string key = Simplify(name);
            if (key.Length == 0) return null;
            List<Package> found = byName[key].Take(2).ToList();
            return found.Count == 1 ? found[0] : null;
        }

        private static string Simplify(string name) => new string((name ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        /// <summary>The switched-off mods <paramref name="mod"/> needs, all the way down, so they can be switched on with it.</summary>
        public static List<InstalledMod> DisabledNeeds(InstalledMod mod, IReadOnlyCollection<InstalledMod> all)
        {
            var found = new List<InstalledMod>();
            var queue = new Queue<InstalledMod>(new[] { mod });
            var seen = new HashSet<InstalledMod> { mod };
            while (queue.Count > 0)
            {
                InstalledMod next = queue.Dequeue();
                foreach (InstalledMod other in all.Where(o => Needs(next, o) && IsCurrent(o, all) && seen.Add(o)))
                {
                    if (!other.Enabled) found.Add(other);
                    queue.Enqueue(other);
                }
            }
            return found;
        }

        /// <summary>
        /// The copy of a package that counts when there's more than one, as after updating a mod that was put in by
        /// hand: the one that's on, or else the newest.
        /// </summary>
        public static InstalledMod Current(Package package, IEnumerable<InstalledMod> all)
        {
            InstalledMod best = null;
            foreach (InstalledMod m in all.Where(m => m.Package != null && m.Package.FullName == package.FullName))
            {
                if (best == null || (m.Enabled == best.Enabled ? VersionNumber.IsNewer(m.Version, best.Version) : m.Enabled)) best = m;
            }
            return best;
        }

        /// <summary>Whether it's not just an old copy left beside an updated one.</summary>
        public static bool IsCurrent(InstalledMod mod, IEnumerable<InstalledMod> all) => mod.Package == null || Current(mod.Package, all) == mod;

        public static bool Needs(InstalledMod mod, InstalledMod other) =>
            mod.Plugins.Any(p => p.Requires.Any(r => other.Plugins.Any(o => o.Guid == r)))
            || (mod.Package != null && other.Package != null && mod.Package.Dependencies.Any(d => d.FullName.Equals(other.Package.FullName, StringComparison.OrdinalIgnoreCase)));

        /// <summary>The enabled mods that stop working without <paramref name="mod"/>.</summary>
        public static List<InstalledMod> Dependents(InstalledMod mod, IEnumerable<InstalledMod> all) =>
            all.Where(o => o != mod && o.Enabled && Needs(o, mod)).ToList();
    }
}
