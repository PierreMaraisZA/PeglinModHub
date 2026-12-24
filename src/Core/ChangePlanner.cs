using System;
using System.Collections.Generic;
using System.Linq;

namespace PeglinModHub.Core
{
    /// <summary>What installing a package involves, dependencies first.</summary>
    public sealed class InstallPlan
    {
        /// <summary>Packages to download, in the order to install them; the one asked for is last.</summary>
        public List<Package> Download = new List<Package>();

        /// <summary>Every installed mod it needs, on or off; none of them may be switched off along with this.</summary>
        public List<InstalledMod> Uses = new List<InstalledMod>();
    }

    /// <summary>Turns what the player asked for into file moves.</summary>
    public static class ChangePlanner
    {
        private const string Off = ".old";

        /// <summary>Works out what to download. Throws <see cref="PackageException"/> if something it needs isn't available.</summary>
        public static InstallPlan PlanInstall(Package package, PackageIndex index, IReadOnlyCollection<InstalledMod> installed)
        {
            var plan = new InstallPlan();
            Visit(package, null, index, installed, plan, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            return plan;
        }

        private static void Visit(Package package, Dependency why, PackageIndex index, IReadOnlyCollection<InstalledMod> installed, InstallPlan plan, HashSet<string> seen)
        {
            if (!seen.Add(package.FullName)) return;
            InstalledMod have = why == null ? null : InstalledMods.Current(package, installed);
            bool download = have == null || (have.HasUpdate && VersionNumber.IsNewer(why.Version, have.Version));
            Package needs = download ? package : have.Package;
            foreach (Dependency d in needs.Dependencies.Where(d => !Catalogue.IsBepInEx(d.Owner)))
            {
                Package needed = index.Find(d.FullName);
                if (needed == null) throw new PackageException($"{package.DisplayName} needs {d.FullName}, which isn't on Thunderstore any more.");
                Visit(needed, d, index, installed, plan, seen);
            }
            if (have != null) plan.Uses.Add(have);
            if (download) plan.Download.Add(package);
        }

        public static Change Disable(InstalledMod mod, string stamp)
        {
            var change = new Change { Key = mod.Key, Kind = ChangeKind.Disable, Label = mod.DisplayName };
            change.Moves.AddRange(SwitchOff(mod, stamp));
            return change;
        }

        public static Change Enable(InstalledMod mod)
        {
            var change = new Change { Key = mod.Key, Kind = ChangeKind.Enable, Label = mod.DisplayName };
            change.Moves.AddRange(mod.Files.Where(f => !f.Active && f.HasOld).Select(f => new Move(f.Path + Off, f.Path)));
            return change;
        }

        private static IEnumerable<Move> SwitchOff(InstalledMod mod, string stamp)
        {
            foreach (ModFile f in mod.Files.Where(f => f.Active))
            {
                // An older disabled copy is in the way: keep it, out of BepInEx's sight.
                if (f.HasOld) yield return new Move(f.Path + Off, Replaced(stamp) + f.Path + Off);
                yield return new Move(f.Path, f.Path + Off);
            }
        }

        private static string Replaced(string stamp) => PendingChanges.ReplacedFolder + "/" + stamp + "/";

        private static string Away(InstalledMod mod, string stamp) => mod.CanErase ? Trash(stamp) : Replaced(stamp);

        private static string Trash(string stamp) => PendingChanges.TrashFolder + "/" + stamp + "/";

        /// <summary>
        /// A mod installed from the Mods screen is thrown away, since it can be downloaded again. Any other, or one with the
        /// player's own files in its folder, is only moved out of BepInEx's sight, because it may be the one copy.
        /// </summary>
        public static Change Uninstall(InstalledMod mod, string stamp)
        {
            if (mod.IsSelf) throw new InvalidOperationException("The Mods screen can't remove itself.");
            string away = Away(mod, stamp);
            var change = new Change { Key = mod.Key, Kind = ChangeKind.Uninstall, Label = mod.DisplayName };
            change.Moves.AddRange(mod.Folders.Select(f => new Move(f, away + f)));
            foreach (ModFile f in mod.Files.Where(f => !mod.Folders.Any(folder => f.Path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))))
            {
                if (f.Active) change.Moves.Add(new Move(f.Path, away + f.Path));
                if (f.HasOld) change.Moves.Add(new Move(f.Path + Off, away + f.Path + Off));
            }
            return change;
        }

        /// <summary>
        /// Puts an unpacked package in place, replacing <paramref name="current"/> if it's installed. A copy installed
        /// here is discarded; any other copy is kept, switched off.
        /// </summary>
        /// <param name="staged">The unpacked package's folder, relative to BepInEx.</param>
        /// <param name="files">Its files, as mapped by <see cref="ZipLayout"/>.</param>
        /// <param name="leftovers">Folders already in the package's place that aren't part of <paramref name="current"/>; they're kept, out of the way.</param>
        /// <param name="off">Whether it was unpacked switched off.</param>
        /// <remarks>This mod's own update has to pass <see cref="IsWholeOwn"/> first.</remarks>
        public static Change Install(Package package, string staged, IEnumerable<string> files, InstalledMod current, string stamp, IEnumerable<string> leftovers = null, bool off = false)
        {
            var change = new Change
            {
                Key = current?.Key ?? package.FullName,
                Kind = current == null ? ChangeKind.Install : ChangeKind.Update,
                Label = package.DisplayName,
                BringsOff = off
            };
            if (leftovers != null) change.Moves.AddRange(leftovers.Select(f => new Move(f, Replaced(stamp) + f)));
            if (current != null && current.IsSelf)
            {
                change.Moves.AddRange(ReplaceOwn(staged, current, stamp));
            }
            else if (current != null)
            {
                bool sameFolder = current.Folders.Any(f => f.EndsWith("/" + package.FullName, StringComparison.OrdinalIgnoreCase));
                if (current.InstalledHere || sameFolder) change.Moves.AddRange(current.Folders.Select(f => new Move(f, Away(current, stamp) + f)));
                else change.Moves.AddRange(SwitchOff(current, stamp));
            }
            List<string> list = files.ToList();
            foreach (string root in new[] { "patchers/", "plugins/" })
            {
                string folder = root + package.FullName;
                if (current?.IsSelf != true && list.Any(f => f.StartsWith(folder + "/", StringComparison.Ordinal))) change.Moves.Add(new Move(staged + "/" + folder, folder));
            }
            change.Moves.AddRange(list.Where(f => f.StartsWith("config/", StringComparison.Ordinal)).Select(f => new Move(staged + "/" + f, f, keepExisting: true)));
            return change;
        }

        /// <summary>The same update, but to a mod that was off and now has to be on. One that's going to be on already is left as it is.</summary>
        public static Change SwitchedOn(Change update, IEnumerable<string> files)
        {
            if (!update.BringsOff || update.SwitchesOn) return update;
            var change = new Change { Key = update.Key, Kind = update.Kind, Label = update.Label, BringsOff = true };
            change.Moves.AddRange(update.Moves);
            change.Moves.AddRange(files.Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && !f.StartsWith("config/", StringComparison.Ordinal)).Select(f => new Move(f + Off, f)));
            return change;
        }

        /// <summary>Whether an update to this mod has both its plugin and its patcher, without which it couldn't update again.</summary>
        public static bool IsWholeOwn(IReadOnlyCollection<string> files) =>
            new[] { "plugins/", "patchers/" }.All(root => files.Any(f => f.StartsWith(root + PendingChanges.OwnKey + "/", StringComparison.Ordinal) && ModScanner.IsOwnFile(f)));

        /// <summary>
        /// Replaces this mod's own files, wherever they are. The patcher goes last: if the launch is cut off, there's always
        /// either a patcher or a new plugin to carry on. Only its own files are taken from a folder that may be shared.
        /// </summary>
        private static IEnumerable<Move> ReplaceOwn(string staged, InstalledMod current, string stamp)
        {
            foreach (string root in new[] { "plugins/", "patchers/" })
            {
                string folder = root + PendingChanges.OwnKey;
                foreach (ModFile f in current.Files.Where(f => ModScanner.IsOwnFile(f.Path) && f.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    && !f.Path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)))
                {
                    if (f.HasOld) yield return new Move(f.Path + Off, Replaced(stamp) + f.Path + Off);
                    if (f.Active) yield return new Move(f.Path, Replaced(stamp) + f.Path);
                }
                if (current.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) yield return new Move(folder, Away(current, stamp) + folder);
                yield return new Move(staged + "/" + folder, folder);
            }
        }
    }
}
