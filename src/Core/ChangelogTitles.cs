using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PeglinModHub.Core
{
    /// <summary>Adds what the player wants to know to a changelog's version headings.</summary>
    public static class ChangelogTitles
    {
        private static readonly Regex Version = new Regex(@"^\W*(?:v|version\s*)?(\d+(?:\.\d+){1,3})", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <param name="installed">The version the player has, or null.</param>
        public static string For(string heading, Package package, string installed)
        {
            Group match = Version.Match(heading).Groups[1];
            // A number past the newest version is something else, such as a date.
            if (!match.Success || (package?.Version != null && VersionNumber.IsNewer(match.Value, package.Version))) return heading;
            // Some headings already carry the date, in one form or another.
            DateTime? released = match.Length == heading.Trim(' ', '[', ']', 'v', 'V').Length ? package?.ReleasedOn(match.Value) : null;
            if (released.HasValue) heading += " - " + Date(released.Value);
            if (!VersionNumber.TryParse(installed, out _)) return heading;
            if (VersionNumber.IsNewer(match.Value, installed)) return heading + " - new";
            return VersionNumber.IsNewer(installed, match.Value) ? heading : heading + " - you have this one";
        }

        public static string Date(DateTime date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    }
}
