using System;
using System.Collections.Generic;
using System.Linq;

namespace PeglinModHub.Core
{
    /// <summary>Enabling, disabling or removing a whole section of the Installed list.</summary>
    public static class BulkChange
    {
        /// <summary>
        /// The mods it would change, never including the Mods screen's own. One that's already waiting to be removed
        /// stays that way, so enabling the rest can't quietly bring it back.
        /// </summary>
        /// <param name="kind">Enable, Disable or Uninstall.</param>
        /// <param name="pending">The change already waiting for a mod, if any.</param>
        /// <param name="all">Every installed mod. An old copy left beside an updated one isn't enabled again.</param>
        public static List<InstalledMod> Affected(ChangeKind kind, IEnumerable<InstalledMod> mods, Func<InstalledMod, Change> pending, IReadOnlyCollection<InstalledMod> all) =>
            mods.Where(m => !m.IsSelf && pending(m)?.Kind != ChangeKind.Uninstall && (kind != ChangeKind.Enable || InstalledMods.IsCurrent(m, all))
                && (kind == ChangeKind.Uninstall || WillRun(m, pending(m)) != (kind == ChangeKind.Enable))).ToList();

        /// <summary>Whether a mod will be running after the next launch.</summary>
        public static bool WillRun(InstalledMod mod, Change pending)
        {
            switch (pending?.Kind)
            {
                case null: return mod.Enabled;
                case ChangeKind.Enable: return true;
                case ChangeKind.Install:
                case ChangeKind.Update: return !pending.BringsOff || pending.SwitchesOn;
                default: return false;
            }
        }
    }
}
