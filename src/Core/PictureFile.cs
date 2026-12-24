using System;

namespace PeglinModHub.Core
{
    public enum PictureKind
    {
        Unknown,
        Still,
        Moving
    }

    /// <summary>The pictures on a mod's page: which addresses may be used, and what a downloaded file is.</summary>
    public static class PictureFile
    {
        private const string GitHubFiles = "raw.githubusercontent.com";

        /// <summary>
        /// The address to fetch a picture from, or null. Only Thunderstore's and GitHub's files are used: any other site a
        /// page names would learn the player's internet address.
        /// </summary>
        public static string Address(string url)
        {
            if (!PackageIndex.IsPlainHttps((url ?? "").Trim(), out Uri u)) return null;
            if (u.Host == "github.com")
            {
                // The page about a file, not the file: github.com/owner/repository/blob/branch/picture.png
                string[] parts = u.AbsolutePath.Trim('/').Split(new[] { '/' }, 4);
                return parts.Length == 4 && (parts[2] == "blob" || parts[2] == "raw") ? $"https://{GitHubFiles}/{parts[0]}/{parts[1]}/{parts[3]}" : null;
            }
            return PackageIndex.IsThunderstoreUrl(url.Trim()) || u.Host == GitHubFiles || u.Host == "user-images.githubusercontent.com" ? u.AbsoluteUri : null;
        }

        /// <summary>Reads what it is and its size from its start, before anything is spent on unpacking it.</summary>
        public static PictureKind Read(byte[] file, out int width, out int height)
        {
            if (PngSize.TryRead(file, out width, out height) || TryReadJpg(file, out width, out height)) return PictureKind.Still;
            return Gif.TryReadSize(file, out width, out height) ? PictureKind.Moving : PictureKind.Unknown;
        }

        private static bool TryReadJpg(byte[] b, out int width, out int height)
        {
            width = height = 0;
            if (b == null || b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return false;
            int i = 2;
            while (i + 8 < b.Length && b[i] == 0xFF)
            {
                int kind = b[i + 1];
                if (kind == 0xFF)
                {
                    i++;
                    continue;
                }
                // The frame header, in any of its forms; C4, C8 and CC are other things.
                if (kind >= 0xC0 && kind <= 0xCF && kind != 0xC4 && kind != 0xC8 && kind != 0xCC)
                {
                    height = b[i + 5] << 8 | b[i + 6];
                    width = b[i + 7] << 8 | b[i + 8];
                    return width > 0 && height > 0;
                }
                i += 2 + (b[i + 2] << 8 | b[i + 3]);
            }
            return false;
        }

        /// <summary>How much to enlarge or shrink a picture by to fit, without blowing up a small one.</summary>
        public static float Scale(int width, int height, float maxWidth, float maxHeight, float maxScale) =>
            Math.Max(0.01f, Math.Min(maxScale, Math.Min(maxWidth / width, maxHeight / height)));
    }
}
