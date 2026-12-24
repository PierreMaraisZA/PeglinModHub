using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PeglinModHub.Core
{
    /// <summary>One package on Thunderstore, at its latest version.</summary>
    public sealed class Package
    {
        public string Owner;
        public string Name;
        public string Description = "";
        public string Version;
        public string DownloadUrl;
        public string PageUrl;
        public string IconUrl;
        public long FileSize;
        public long Downloads;
        public DateTime Updated;
        public bool Deprecated;
        public bool Nsfw;
        public List<string> Categories = new List<string>();
        public List<Dependency> Dependencies = new List<Dependency>();

        /// <summary>When each version came out.</summary>
        public Dictionary<string, DateTime> Released = new Dictionary<string, DateTime>();

        /// <summary>Owner-Name, which is unique on Thunderstore and is also the folder the package is installed in.</summary>
        public string FullName => Owner + "-" + Name;

        public string DisplayName => Names.Mod(Owner, Name);

        public string DisplayOwner => Names.Owner(Owner);

        /// <summary>When a version came out, or null if Thunderstore never had it.</summary>
        public DateTime? ReleasedOn(string version)
        {
            if (!VersionNumber.TryParse(version, out VersionNumber wanted)) return null;
            foreach (KeyValuePair<string, DateTime> r in Released)
            {
                if (r.Value != DateTime.MinValue && VersionNumber.TryParse(r.Key, out VersionNumber n) && n.CompareTo(wanted) == 0) return r.Value;
            }
            return null;
        }
    }

    /// <summary>A package another one needs, from a string such as "BepInEx-BepInExPack_Peglin-5.4.2100".</summary>
    public sealed class Dependency
    {
        public string Owner;
        public string Name;
        public string Version;

        public string FullName => Owner + "-" + Name;

        public static Dependency Parse(string text)
        {
            // Owners may contain dashes; names and versions can't.
            if (string.IsNullOrEmpty(text)) return null;
            int v = text.LastIndexOf('-');
            int n = v > 0 ? text.LastIndexOf('-', v - 1) : -1;
            if (n <= 0 || n + 1 == v || v + 1 == text.Length) return null;
            return new Dependency { Owner = text.Substring(0, n), Name = text.Substring(n + 1, v - n - 1), Version = text.Substring(v + 1) };
        }
    }

    /// <summary>Every package in the Peglin community, read from Thunderstore's package list.</summary>
    public sealed class PackageIndex
    {
        private readonly Dictionary<string, Package> _byFullName = new Dictionary<string, Package>(StringComparer.OrdinalIgnoreCase);

        public PackageIndex(IEnumerable<Package> packages)
        {
            foreach (Package p in packages) _byFullName[p.FullName] = p;
        }

        public IReadOnlyCollection<Package> Packages => _byFullName.Values;

        /// <summary>Adds a package, in place of one with the same name.</summary>
        public void Add(Package package) => _byFullName[package.FullName] = package;

        public Package Find(string fullName) => fullName != null && _byFullName.TryGetValue(fullName, out Package p) ? p : null;

        /// <summary>
        /// Reads the package list. An entry that can't be used (no active version, or a name or download address that
        /// isn't what Thunderstore uses) is left out; text that isn't a list throws <see cref="FormatException"/>.
        /// </summary>
        public static PackageIndex Parse(string json)
        {
            JArray list;
            try
            {
                using (var reader = new JsonTextReader(new System.IO.StringReader(json ?? "")) { DateParseHandling = DateParseHandling.None })
                {
                    list = JToken.ReadFrom(reader) as JArray;
                }
            }
            catch (JsonException e)
            {
                throw new FormatException("Thunderstore's answer isn't a package list.", e);
            }
            if (list == null) throw new FormatException("Thunderstore's answer isn't a package list.");
            return new PackageIndex(list.OfType<JObject>().Select(ReadPackage).Where(p => p != null));
        }

        private static Package ReadPackage(JObject o)
        {
            try
            {
                List<JObject> versions = (o["versions"] as JArray)?.OfType<JObject>().ToList() ?? new List<JObject>();
                JObject latest = null;
                VersionNumber best = default;
                foreach (JObject v in versions.Where(v => (bool?)v["is_active"] ?? true))
                {
                    // It becomes part of a file name too, so only numbers and dots.
                    string number = (string)v["version_number"];
                    if (number != null && number.All(c => (c >= '0' && c <= '9') || c == '.') && VersionNumber.TryParse(number, out VersionNumber n) && (latest == null || n.CompareTo(best) > 0))
                    {
                        latest = v;
                        best = n;
                    }
                }
                if (latest == null) return null;
                var package = new Package
                {
                    Owner = (string)o["owner"],
                    Name = (string)o["name"],
                    Description = (string)latest["description"] ?? "",
                    Version = (string)latest["version_number"],
                    DownloadUrl = (string)latest["download_url"],
                    PageUrl = (string)o["package_url"],
                    IconUrl = (string)latest["icon"],
                    FileSize = (long?)latest["file_size"] ?? 0,
                    Downloads = versions.Sum(v => (long?)v["downloads"] ?? 0),
                    Updated = Date((string)latest["date_created"]),
                    Deprecated = (bool?)o["is_deprecated"] ?? false,
                    Nsfw = (bool?)o["has_nsfw_content"] ?? false,
                    Categories = (o["categories"] as JArray)?.Select(c => (string)c).Where(c => c != null).ToList() ?? new List<string>(),
                    Dependencies = (latest["dependencies"] as JArray)?.Select(d => Dependency.Parse((string)d)).Where(d => d != null).ToList() ?? new List<Dependency>()
                };
                foreach (JObject v in versions)
                {
                    string number = (string)v["version_number"];
                    if (number != null) package.Released[number] = Date((string)v["date_created"]);
                }
                // These names become folder names, so nothing but the characters Thunderstore allows.
                return IsSafeName(package.Owner) && IsSafeName(package.Name) && IsDownloadable(package) ? package : null;
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException)
            {
                return null;
            }
        }

        private static DateTime Date(string text) =>
            DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime d) ? d : DateTime.MinValue;

        internal static bool IsSafeName(string name) =>
            !string.IsNullOrEmpty(name) && name.All(c => c < 128 && (char.IsLetterOrDigit(c) || c == '_' || c == '-'));

        private static bool IsDownloadable(Package p) => IsThunderstoreUrl(p.DownloadUrl) && p.FileSize > 0;

        /// <summary>An HTTPS address with no port or sign-in details in it.</summary>
        internal static bool IsPlainHttps(string url, out Uri address) =>
            Uri.TryCreate(url, UriKind.Absolute, out address) && address.Scheme == "https" && address.IsDefaultPort && address.UserInfo.Length == 0;

        /// <summary>Only HTTPS addresses on Thunderstore itself.</summary>
        public static bool IsThunderstoreUrl(string url) => IsPlainHttps(url, out Uri u) && (u.Host == "thunderstore.io" || u.Host.EndsWith(".thunderstore.io", StringComparison.Ordinal));
    }
}
