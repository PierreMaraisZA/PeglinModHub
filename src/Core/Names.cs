using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PeglinModHub.Core
{
    /// <summary>How mods and their authors are written on the Mods screen.</summary>
    public static class Names
    {
        public const string FeaturedOwner = "PierreMarais";
        private const string Prefix = "Peglin";
        private const int MaxOwner = 50;

        /// <summary>Underscores become spaces; this mod's author's own mods also lose their "Peglin", as in "Relic Rerolls".</summary>
        public static string Mod(string owner, string name) => owner == FeaturedOwner ? WithoutPrefix(name) : name.Replace('_', ' ');

        /// <summary>"PeglinMaxSpeed" is "Max Speed", but "PeglinilgeP" is one word and stays.</summary>
        public static string WithoutPrefix(string name)
        {
            bool prefixed = name.Length > Prefix.Length && name.StartsWith(Prefix, System.StringComparison.Ordinal) && char.IsUpper(name[Prefix.Length]);
            return prefixed ? SplitWords(name.Substring(Prefix.Length)) : name.Replace('_', ' ');
        }

        /// <summary>"ShowBombChest" is "Show Bomb Chest".</summary>
        public static string SplitWords(string name)
        {
            var text = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                bool starts = i > 0 && char.IsUpper(name[i])
                    && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1])));
                if (starts && name[i - 1] != '_' && name[i - 1] != ' ') text.Append(' ');
                text.Append(name[i] == '_' ? ' ' : name[i]);
            }
            return text.ToString();
        }

        /// <summary>Text from elsewhere on one line, without control characters, and not endless.</summary>
        public static string OneLine(string text, int max = 400)
        {
            var line = new StringBuilder();
            foreach (char c in text ?? "")
            {
                bool space = char.IsWhiteSpace(c) || char.IsControl(c);
                if (space && (line.Length == 0 || line[line.Length - 1] == ' ')) continue;
                line.Append(space ? ' ' : c);
                if (line.Length > max) return line.ToString(0, max - 3).TrimEnd() + "...";
            }
            return line.ToString().TrimEnd();
        }

        /// <summary>"A, B and 3 more", so a long list can't fill a pop-up.</summary>
        public static string List(IReadOnlyList<string> names, int max = 6)
        {
            IEnumerable<string> shown = names.Take(names.Count > max ? max : names.Count).Select(n => OneLine(n, 40));
            return string.Join(", ", shown) + (names.Count > max ? $" and {names.Count - max} more" : "");
        }

        public static string Owner(string owner)
        {
            if (owner == FeaturedOwner) return "Pierre Marais";
            return owner.Length <= MaxOwner ? owner : owner.Substring(0, MaxOwner - 3) + "...";
        }
    }
}
