using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PeglinModHub.Core
{
    /// <summary>Lists the mods on disk, switched on or off. Reads DLLs without loading them.</summary>
    public static class ModScanner
    {
        /// <summary>Left in each folder this mod installs, so it knows which ones it may remove.</summary>
        public const string Marker = ".installed-by-PeglinModHub";

        private const string SelfName = "PeglinModHub";

        /// <summary>Whether a path is to one of this mod's own two DLLs.</summary>
        public static bool IsOwnFile(string path)
        {
            string name = path.Substring(path.LastIndexOf('/') + 1);
            return name.Equals(SelfName + ".dll", StringComparison.OrdinalIgnoreCase) || name.Equals(SelfName + ".Patcher.dll", StringComparison.OrdinalIgnoreCase);
        }

        public static List<InstalledMod> Scan(string root)
        {
            var mods = new Dictionary<string, InstalledMod>(StringComparer.OrdinalIgnoreCase);
            foreach (string kind in new[] { "plugins", "patchers" })
            {
                string top = Path.Combine(root, kind);
                if (!Directory.Exists(top)) continue;
                foreach (string file in Directory.GetFiles(top, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    bool old = file.EndsWith(".dll.old", StringComparison.OrdinalIgnoreCase);
                    if (!old && !file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                    string full = old ? file.Substring(0, file.Length - 4) : file;
                    string relative = kind + full.Substring(top.Length).Replace('\\', '/');
                    string[] parts = relative.Split('/');
                    string key = parts[1];
                    if (!mods.TryGetValue(key, out InstalledMod mod)) mods[key] = mod = new InstalledMod { Key = key };
                    if (parts.Length > 2)
                    {
                        string folder = kind + "/" + key;
                        if (!mod.Folders.Contains(folder)) mod.Folders.Add(folder);
                    }
                    ModFile entry = mod.Files.FirstOrDefault(f => f.Path.Equals(relative, StringComparison.OrdinalIgnoreCase));
                    if (entry == null) mod.Files.Add(entry = new ModFile { Path = relative });
                    if (old) entry.HasOld = true; else entry.Active = true;
                }
            }
            // A package's readme and icon are in plugins even if its only DLL is a startup patcher.
            foreach (InstalledMod mod in mods.Values.Where(m => m.Folders.Count == 1))
            {
                string other = mod.Folders[0].StartsWith("plugins/", StringComparison.Ordinal) ? "patchers/" + mod.Key : "plugins/" + mod.Key;
                if (Directory.Exists(PendingChanges.Full(root, other))) mod.Folders.Add(other);
            }
            using (var resolver = new DefaultAssemblyResolver())
            {
                // Dependency flags are one of BepInEx's own types, so reading them means finding BepInEx.
                foreach (string folder in resolver.GetSearchDirectories()) resolver.RemoveSearchDirectory(folder);
                resolver.AddSearchDirectory(Path.Combine(root, "core"));
                foreach (InstalledMod mod in mods.Values) ReadDetails(root, mod, resolver);
            }
            return JoinOwn(mods.Values.Where(IsMod).ToList()).OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// Makes one entry of this mod's own plugin and patcher, which are two loose files when put in by hand, and of any
        /// second copy. The running plugin's details come first.
        /// </summary>
        private static List<InstalledMod> JoinOwn(List<InstalledMod> mods)
        {
            List<InstalledMod> own = mods.Where(m => m.IsSelf).OrderByDescending(m => m.Plugins.Count > 0).ThenByDescending(m => m.Enabled)
                .ThenByDescending(m => VersionNumber.TryParse(m.Version, out VersionNumber v) ? v : default(VersionNumber)).ToList();
            if (own.Count == 0) return mods;
            InstalledMod self = own[0];
            self.Key = PendingChanges.OwnKey;
            foreach (InstalledMod m in own.Skip(1))
            {
                self.Folders.AddRange(m.Folders);
                self.Files.AddRange(m.Files);
                self.Plugins.AddRange(m.Plugins);
                self.InstalledHere |= m.InstalledHere;
                self.HasOtherFiles |= m.HasOtherFiles;
                mods.Remove(m);
            }
            return mods;
        }

        /// <summary>A file that came with the mod, such as its README.md or icon.png, or null.</summary>
        public static string FindFile(string root, InstalledMod mod, string name) =>
            mod.Folders.Select(f => Path.Combine(PendingChanges.Full(root, f), name)).FirstOrDefault(File.Exists);

        /// <summary>Leaves out folders of generated or helper DLLs, such as MMHOOK.</summary>
        private static bool IsMod(InstalledMod mod) =>
            mod.Plugins.Count > 0 || mod.ManifestName != null || mod.InstalledHere || mod.Files.Any(f => f.Path.StartsWith("patchers/", StringComparison.Ordinal));

        private static void ReadDetails(string root, InstalledMod mod, IAssemblyResolver resolver)
        {
            foreach (ModFile f in mod.Files.Where(f => f.Path.StartsWith("plugins/", StringComparison.Ordinal)))
            {
                mod.Plugins.AddRange(ReadPlugins(PendingChanges.Full(root, f.PathNow), resolver));
            }
            mod.InstalledHere = mod.Folders.Any(f => File.Exists(Path.Combine(PendingChanges.Full(root, f), Marker)));
            foreach (string folder in mod.Folders)
            {
                string path = PendingChanges.Full(root, folder);
                if (mod.InstalledHere)
                {
                    string marker = Path.Combine(path, Marker);
                    if (File.Exists(marker)) mod.Added = File.GetLastWriteTime(marker);
                    mod.HasOtherFiles |= HasOtherFiles(path, folder, marker);
                }
                string manifest = Path.Combine(path, "manifest.json");
                if (mod.ManifestName == null && File.Exists(manifest)) ReadManifest(mod, manifest);
            }
            ModFile first = mod.Files[0];
            // Copying a file into place gives it a new creation date.
            if (!mod.InstalledHere) mod.Added = File.GetCreationTime(PendingChanges.Full(root, first.PathNow));
            mod.IsSelf = mod.Files.Any(f => IsOwnFile(f.Path));
        }

        /// <summary>What goes in <see cref="Marker"/>: the version, then the files that came with it, each with its size and date.</summary>
        /// <param name="folder">Where the files are now, switched on or off.</param>
        public static string MarkerText(string version, string folder, IEnumerable<string> files) =>
            version + "\n" + string.Join("\n", files.Select(f =>
            {
                var file = new FileInfo(PendingChanges.Full(folder, f));
                if (!file.Exists) file = new FileInfo(file.FullName + ".old");
                return string.Join("\t", f, file.Length, file.LastWriteTimeUtc.Ticks);
            }));

        /// <summary>Whether a folder installed from the Mods screen has files that didn't come with the mod, or were changed since.</summary>
        private static bool HasOtherFiles(string path, string folder, string marker)
        {
            try
            {
                if (!File.Exists(marker)) return true;
                Dictionary<string, string[]> came = File.ReadAllLines(marker).Skip(1).Select(l => l.Split('\t')).Where(l => l.Length == 3)
                    .GroupBy(l => l[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                {
                    if (string.Equals(file, marker, StringComparison.OrdinalIgnoreCase)) continue;
                    string relative = folder + file.Substring(path.Length).Replace('\\', '/');
                    if (relative.EndsWith(".dll.old", StringComparison.OrdinalIgnoreCase)) relative = relative.Substring(0, relative.Length - 4);
                    if (!came.TryGetValue(relative, out string[] was) || !IsAsItCame(new FileInfo(file), was[1], was[2])) return true;
                }
                return false;
            }
            catch (Exception e) when (PendingChanges.IsFileProblem(e))
            {
                return true;
            }
        }

        /// <summary>A copy put in by hand can be older or newer than the one it replaced. Some disks round dates by a second or two.</summary>
        private static bool IsAsItCame(FileInfo file, string size, string date) =>
            long.TryParse(size, out long length) && long.TryParse(date, out long ticks)
            && file.Length == length && Math.Abs(file.LastWriteTimeUtc.Ticks - ticks) <= 3 * TimeSpan.TicksPerSecond;

        private static void ReadManifest(InstalledMod mod, string path)
        {
            try
            {
                JObject o = JObject.Parse(File.ReadAllText(path));
                string name = (string)o["name"];
                if (string.IsNullOrEmpty(name)) return;
                mod.ManifestName = name;
                mod.ManifestVersion = (string)o["version_number"];
            }
            catch (Exception e) when (e is JsonException || PendingChanges.IsFileProblem(e) || e is ArgumentException || e is InvalidCastException)
            {
                // Only a nicer name is lost.
            }
        }

        private static List<PluginMeta> ReadPlugins(string path, IAssemblyResolver resolver)
        {
            var found = new List<PluginMeta>();
            try
            {
                using (ModuleDefinition module = ModuleDefinition.ReadModule(path, new ReaderParameters { AssemblyResolver = resolver }))
                {
                    foreach (TypeDefinition type in module.Types.Where(t => t.HasCustomAttributes))
                    {
                        CustomAttribute plugin = type.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == "BepInEx.BepInPlugin");
                        if (plugin == null || plugin.ConstructorArguments.Count < 3) continue;
                        found.Add(new PluginMeta
                        {
                            Guid = plugin.ConstructorArguments[0].Value as string,
                            Name = plugin.ConstructorArguments[1].Value as string,
                            Version = plugin.ConstructorArguments[2].Value as string,
                            Requires = type.CustomAttributes.Where(IsHardDependency).Select(a => a.ConstructorArguments[0].Value as string).ToList()
                        });
                    }
                }
            }
            catch (Exception)
            {
                // A damaged DLL can fail in any way, and must still be listed so it can be removed.
            }
            return found;
        }

        private static bool IsHardDependency(CustomAttribute a)
        {
            if (a.AttributeType.FullName != "BepInEx.BepInDependency") return false;
            try
            {
                return a.ConstructorArguments.Count > 0
                    && (a.ConstructorArguments.Count < 2 || !(a.ConstructorArguments[1].Value is int flags) || (flags & 1) != 0);
            }
            catch (AssemblyResolutionException)
            {
                // Only a warning is lost; the mod itself must still be listed.
                return false;
            }
        }
    }
}
