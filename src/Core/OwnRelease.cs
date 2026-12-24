using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PeglinModHub.Core
{
    /// <summary>This mod's own latest version, which comes from its GitHub releases rather than the package list.</summary>
    public static class OwnRelease
    {
        private const string Account = "PierreMaraisZA";
        private const string Page = "https://github.com/" + Account + "/PeglinModHub";

        /// <summary>Where GitHub describes the latest release.</summary>
        public const string Address = "https://api.github.com/repos/" + Account + "/PeglinModHub/releases/latest";

        public const string About = "A Mods screen on Peglin's main menu: browse, install, update, enable and disable mods without leaving the game.";

        /// <summary>Reads GitHub's answer, or gives null if it doesn't have a usable download in it.</summary>
        public static Package Parse(string json)
        {
            try
            {
                JObject release;
                using (var reader = new JsonTextReader(new System.IO.StringReader(json ?? "")) { DateParseHandling = DateParseHandling.None })
                {
                    release = JToken.ReadFrom(reader) as JObject;
                }
                string tag = (string)release?["tag_name"];
                if (tag == null || !tag.StartsWith("v", StringComparison.Ordinal)) return null;
                string version = tag.Substring(1);
                // It becomes part of a file name and addresses, so only numbers and dots.
                if (!version.All(c => (c >= '0' && c <= '9') || c == '.') || !VersionNumber.TryParse(version, out _)) return null;

                Dependency own = Dependency.Parse(PendingChanges.OwnKey + "-" + version);
                string file = PendingChanges.OwnKey + "-" + version + ".zip";
                JObject zip = (release["assets"] as JArray)?.OfType<JObject>().FirstOrDefault(a => (string)a["name"] == file);
                long size = (long?)zip?["size"] ?? 0;
                if (size <= 0) return null;
                DateTime.TryParse((string)release["published_at"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime published);
                var package = new Package
                {
                    Owner = own.Owner,
                    Name = own.Name,
                    Description = About,
                    Version = version,
                    // Built here instead of taken from the answer, so it can't lead anywhere else.
                    DownloadUrl = $"{Page}/releases/download/{tag}/{file}",
                    PageUrl = Page,
                    IconUrl = FileAddress(version, "icon.png"),
                    FileSize = size,
                    Downloads = (long?)zip["download_count"] ?? 0,
                    Updated = published
                };
                package.Released[version] = published;
                return package;
            }
            catch (Exception e) when (e is JsonException || e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException)
            {
                return null;
            }
        }

        /// <summary>A file from the source of one version, such as its readme.</summary>
        public static string FileAddress(string version, string file) => $"https://raw.githubusercontent.com/{Account}/PeglinModHub/v{version}/{file}";

        /// <summary>Whether a finished download came from GitHub's file servers, which it hands releases on to.</summary>
        public static bool IsDownload(string url) => PackageIndex.IsPlainHttps(url, out Uri u) && u.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);

        /// <summary>Whether it's one of the author's own GitHub pages.</summary>
        public static bool IsOwnPage(string url) =>
            PackageIndex.IsPlainHttps(url, out Uri u) && u.Host == "github.com" && u.AbsolutePath.StartsWith("/" + Account + "/", StringComparison.OrdinalIgnoreCase);
    }
}
