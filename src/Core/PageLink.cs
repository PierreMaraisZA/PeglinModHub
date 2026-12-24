using System;

namespace ModHub.Core
{
    /// <summary>The links on a mod's page: which can be clicked, and which are to another mod.</summary>
    public static class PageLink
    {
        /// <summary>The address to open, or null for a link that's shown as plain text. Only Thunderstore and Ko-fi can be opened.</summary>
        public static string Address(string url)
        {
            url = (url ?? "").Trim();
            return PackageIndex.IsPlainHttps(url, out Uri u) && (PackageIndex.IsThunderstoreUrl(url) || u.Host == "ko-fi.com" || u.Host == "www.ko-fi.com") ? u.AbsoluteUri : null;
        }

        /// <summary>The Owner-Name of the mod whose Thunderstore page this is, or null for any other page.</summary>
        public static string Mod(string address)
        {
            if (!PackageIndex.IsThunderstoreUrl(address)) return null;
            // thunderstore.io/c/peglin/p/Owner/Name/ or the older thunderstore.io/package/Owner/Name/
            string[] parts = new Uri(address).AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            int owner = parts.Length > 0 && parts[0] == "package" ? 1 : parts.Length > 2 && parts[0] == "c" && parts[2] == "p" ? 3 : -1;
            return owner > 0 && parts.Length > owner + 1 && PackageIndex.IsSafeName(parts[owner]) && PackageIndex.IsSafeName(parts[owner + 1])
                ? parts[owner] + "-" + parts[owner + 1] : null;
        }
    }
}
