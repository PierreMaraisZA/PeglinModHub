using System;
using System.Collections.Generic;
using System.Linq;

namespace PeglinModHub.Core
{
    /// <summary>Finds what a mod's readme says about removing it.</summary>
    public static class UninstallSteps
    {
        private const int MaxLength = 500;

        private static readonly string[] Titles = { "uninstall", "how to remove", "remove the mod", "remove this mod", "removing the mod", "removing this mod" };
        private static readonly string[] WholeTitles = { "removal", "removing", "removing it" };
        private static readonly string[] Mentions = { "uninstall", "remove this mod", "remove the mod", "removing this mod", "removing the mod", "disable this mod", "disabling this mod" };

        /// <summary>The section about uninstalling, or else the lines that mention it; null if there's nothing.</summary>
        public static string Find(IReadOnlyList<Block> readme)
        {
            for (int i = 0; i < readme.Count; i++)
            {
                if (readme[i].Kind != BlockKind.Heading || !(HasAny(readme[i].Text, Titles) || WholeTitles.Contains(readme[i].Text.Trim(' ', ':'), StringComparer.OrdinalIgnoreCase))) continue;
                int level = readme[i].Level;
                string section = Join(readme.Skip(i + 1).TakeWhile(b => b.Kind != BlockKind.Heading || b.Level > level));
                if (section != null) return section;
            }
            return Join(readme.Where(b => (b.Kind == BlockKind.Text || b.Kind == BlockKind.Bullet) && HasAny(b.Text, Mentions)));
        }

        private static bool HasAny(string text, string[] words) => words.Any(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        private static string Join(IEnumerable<Block> blocks)
        {
            string text = string.Join("\n", blocks.Where(b => b.Kind != BlockKind.Picture).Select(b => b.Text));
            if (text.Length == 0) return null;
            return text.Length <= MaxLength ? text : text.Substring(0, MaxLength).TrimEnd() + "...";
        }
    }
}
