using System;
using System.Collections.Generic;
using System.Linq;

namespace PeglinModHub.Core
{
    public enum Section
    {
        UpdatesReady,
        Installed,

        /// <summary>On this computer but not on Thunderstore. Until Thunderstore's list is read, nothing counts as local.</summary>
        Local,
        NoLongerCompatible
    }

    /// <summary>The Installed list: what can be updated first, and what this Peglin can't run last.</summary>
    public static class InstalledList
    {
        public static List<KeyValuePair<Section, List<InstalledMod>>> Split(IEnumerable<InstalledMod> mods, string search, Func<InstalledMod, bool> canUpdate) =>
            mods.Where(m => Search.Matches(search, m.DisplayName, m.Key, m.Package?.Name, m.Package?.Owner, m.Package?.DisplayOwner, m.Package?.Description))
                .GroupBy(m => canUpdate(m) ? Section.UpdatesReady : m.Missing != null && m.Missing.Count > 0 ? Section.NoLongerCompatible : m.Unlisted ? Section.Local : Section.Installed)
                .OrderBy(g => g.Key)
                .Select(g => new KeyValuePair<Section, List<InstalledMod>>(g.Key, g.OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase).ToList()))
                .ToList();
    }

    public static class Search
    {
        /// <summary>Every word typed appears somewhere in the fields.</summary>
        public static bool Matches(string search, params string[] fields) =>
            (search ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .All(w => fields.Any(f => f != null && f.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));
    }
}
