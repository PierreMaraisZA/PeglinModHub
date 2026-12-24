using System;

namespace PeglinModHub.Core
{
    /// <summary>A dotted version such as 1.2.0. Missing parts count as 0, and anything after a '-' or '+' is ignored.</summary>
    public struct VersionNumber : IComparable<VersionNumber>, IEquatable<VersionNumber>
    {
        private readonly long _major, _minor, _patch, _build;

        public VersionNumber(long major, long minor = 0, long patch = 0, long build = 0)
        {
            _major = major;
            _minor = minor;
            _patch = patch;
            _build = build;
        }

        public static bool TryParse(string text, out VersionNumber version)
        {
            version = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string[] parts = text.Trim().TrimStart('v', 'V').Split('-', '+')[0].Split('.');
            if (parts.Length > 4) return false;
            var numbers = new long[4];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n)) return false;
                numbers[i] = n;
            }
            version = new VersionNumber(numbers[0], numbers[1], numbers[2], numbers[3]);
            return true;
        }

        /// <summary>True only when both parse and <paramref name="candidate"/> is newer.</summary>
        public static bool IsNewer(string candidate, string current) =>
            TryParse(candidate, out VersionNumber a) && TryParse(current, out VersionNumber b) && a.CompareTo(b) > 0;

        /// <summary>
        /// Thunderstore's BepInEx packs fold the last two parts together: BepInEx 5.4.21.0 is pack 5.4.2100.
        /// </summary>
        public static VersionNumber BepInExPack(Version bepInEx) =>
            new VersionNumber(bepInEx.Major, bepInEx.Minor, Math.Max(0, bepInEx.Build) * 100L + Math.Max(0, bepInEx.Revision));

        public int CompareTo(VersionNumber other)
        {
            int c = _major.CompareTo(other._major);
            if (c == 0) c = _minor.CompareTo(other._minor);
            if (c == 0) c = _patch.CompareTo(other._patch);
            return c != 0 ? c : _build.CompareTo(other._build);
        }

        public bool Equals(VersionNumber other) => CompareTo(other) == 0;
        public override bool Equals(object obj) => obj is VersionNumber v && Equals(v);
        public override int GetHashCode() => (_major * 397 ^ _minor * 31 ^ _patch * 7 ^ _build).GetHashCode();
        public override string ToString() => _build == 0 ? $"{_major}.{_minor}.{_patch}" : $"{_major}.{_minor}.{_patch}.{_build}";
    }
}
