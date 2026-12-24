using System;
using System.Collections.Generic;
using System.Linq;

namespace PeglinModHub.Core
{
    public enum Fit
    {
        /// <summary>Updated for the current generation of Peglin, with everything it needs available.</summary>
        Compatible,

        /// <summary>Last updated before it, so it may not work and isn't offered.</summary>
        Older,

        /// <summary>Not something to install from here: a tool, a modpack, withdrawn, or needing a newer BepInEx.</summary>
        Hidden
    }

    public enum SortOrder
    {
        /// <summary>The newest release first.</summary>
        Latest,
        Popular,
        Name
    }

    /// <summary>Which packages the Browse list offers, and in what order.</summary>
    public sealed class Catalogue
    {
        public const string OwnPackage = PendingChanges.OwnKey;

        // Listed for every game rather than made for Peglin. A mod that needs one still gets it.
        private static readonly HashSet<string> Tools = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ebkr-r2modman", "Kesomannen-GaleModManager", "CrowdControl-CrowdControl_Peglin", "sinai-dev-UnityExplorer",
            "GymMed-Unity_Explorer_Tree_Snapshooter", "Hamunii-AutoHookGenPatcher", "Hamunii-DetourContext_Dispose_Fix", OwnPackage
        };

        private readonly PackageIndex _index;
        private readonly DateTime _compatibleSince;
        private readonly VersionNumber _bepInExPack;

        /// <param name="index">Every package.</param>
        /// <param name="compatibleSince">Mods last updated before this are <see cref="Fit.Older"/>.</param>
        /// <param name="bepInExPack">The installed BepInEx, in Thunderstore's pack numbering.</param>
        public Catalogue(PackageIndex index, DateTime compatibleSince, VersionNumber bepInExPack)
        {
            _index = index;
            _compatibleSince = compatibleSince;
            _bepInExPack = bepInExPack;
        }

        public static bool IsBepInEx(string owner) => string.Equals(owner, "BepInEx", StringComparison.OrdinalIgnoreCase);

        public Fit FitOf(Package p)
        {
            if (p.Deprecated || p.Nsfw || IsBepInEx(p.Owner) || Tools.Contains(p.FullName) || IsModpack(p)) return Fit.Hidden;
            if (!CanRun(p)) return Fit.Hidden;
            return p.Updated >= _compatibleSince ? Fit.Compatible : Fit.Older;
        }

        private static bool IsModpack(Package p) =>
            p.Name.IndexOf("modpack", StringComparison.OrdinalIgnoreCase) >= 0
            || p.Categories.Any(c => c.Equals("Modpacks", StringComparison.OrdinalIgnoreCase));

        /// <summary>Whether everything it needs, all the way down, exists and accepts the installed BepInEx.</summary>
        public bool CanRun(Package p) => CanRun(p, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        private bool CanRun(Package p, HashSet<string> seen)
        {
            if (!seen.Add(p.FullName)) return true;
            foreach (Dependency d in p.Dependencies)
            {
                if (IsBepInEx(d.Owner))
                {
                    if (VersionNumber.TryParse(d.Version, out VersionNumber wanted) && wanted.CompareTo(_bepInExPack) > 0) return false;
                    continue;
                }
                Package needed = _index.Find(d.FullName);
                if (needed == null || !CanRun(needed, seen)) return false;
            }
            return true;
        }

        /// <summary>The Browse list, without older mods.</summary>
        /// <param name="hidden">Which of them to leave out, or null for none.</param>
        public List<Package> Browse(string search, SortOrder order, Func<Package, bool> hidden = null)
        {
            IEnumerable<Package> found = _index.Packages.Where(p => FitOf(p) == Fit.Compatible && hidden?.Invoke(p) != true
                && Search.Matches(search, p.Name, p.DisplayName, p.Owner, p.DisplayOwner, p.Description));
            IOrderedEnumerable<Package> sorted;
            switch (order)
            {
                case SortOrder.Popular: sorted = found.OrderByDescending(p => p.Downloads); break;
                case SortOrder.Name: sorted = found.OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase); break;
                default: sorted = found.OrderByDescending(p => p.Updated); break;
            }
            return sorted.ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
