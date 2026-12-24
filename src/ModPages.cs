using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PeglinModHub.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace PeglinModHub
{
    /// <summary>Mods' descriptions, changelogs, pictures and icons: from the mod's own folder if they're there, or else Thunderstore.</summary>
    internal sealed class ModPages
    {
        private const int MaxPageBytes = 1024 * 1024;
        private const int MaxIconBytes = 2 * 1024 * 1024;
        private const int MaxPictureBytes = 16 * 1024 * 1024;

        internal sealed class Page
        {
            public bool Loaded;
            public bool Loading;

            /// <summary>It couldn't be fetched; asking again tries again.</summary>
            public bool Failed;
            public List<Block> Blocks = new List<Block>();
        }

        private readonly string _root;
        private readonly string _iconFolder;
        private readonly Dictionary<string, Page> _pages = new Dictionary<string, Page>();
        private readonly Dictionary<string, Texture2D> _icons = new Dictionary<string, Texture2D>();
        private readonly HashSet<string> _iconsAsked = new HashSet<string>();
        private readonly HashSet<string> _iconsFailed = new HashSet<string>();

        internal ModPages(string bepInExRoot)
        {
            _root = bepInExRoot;
            _iconFolder = Path.Combine(BepInEx.Paths.CachePath, "PeglinModHub");
        }

        /// <summary>The mod's readme or changelog, loaded or not; run <see cref="Load"/> to fill it, on <see cref="ModHost"/> so closing the screen can't cut it short.</summary>
        internal Page Find(Package package, InstalledMod mod, bool changelog)
        {
            string key = (package != null ? package.FullName + " " + package.Version : mod.Key) + (changelog ? " changelog" : " readme");
            if (!_pages.TryGetValue(key, out Page page)) _pages[key] = page = new Page();
            return page;
        }

        internal IEnumerator Load(Package package, InstalledMod mod, bool changelog)
        {
            Page page = Find(package, mod, changelog);
            if (page.Loaded || page.Loading) yield break;
            page.Loading = true;
            page.Failed = false;
            yield return ModService.Finally(Fill(page, package, mod, changelog), () => page.Loading = false);
        }

        private IEnumerator Fill(Page page, Package package, InstalledMod mod, bool changelog)
        {
            string local = mod != null ? ModScanner.FindFile(_root, mod, changelog ? "CHANGELOG.md" : "README.md") : null;
            // Thunderstore's page is the one worth reading if the copy on disk is from an older version.
            if (local != null && mod.FilesAreCurrent)
            {
                yield return Read(local, page);
                if (page.Loaded) yield break;
            }
            if (package != null)
            {
                bool own = package.FullName == Catalogue.OwnPackage;
                string url = own ? OwnRelease.FileAddress(package.Version, changelog ? "CHANGELOG.md" : "README.md")
                    : $"https://thunderstore.io/api/experimental/package/{package.Owner}/{package.Name}/{Uri.EscapeDataString(package.Version)}/{(changelog ? "changelog" : "readme")}/";
                using (UnityWebRequest request = UnityWebRequest.Get(url))
                {
                    request.timeout = 15;
                    yield return Send(request, MaxPageBytes);
                    if (request.result == UnityWebRequest.Result.Success)
                    {
                        string text = request.downloadHandler.text;
                        Task<List<Block>> parse = Task.Run(() => Markdown.Parse(own ? text : (string)JObject.Parse(text)["markdown"]));
                        while (!parse.IsCompleted) yield return null;
                        if (!parse.IsFaulted)
                        {
                            page.Blocks = parse.Result;
                            page.Loaded = true;
                            yield break;
                        }
                        Plugin.Log.LogWarning($"{url}: {parse.Exception.GetBaseException().Message}");
                    }
                    else
                    {
                        Plugin.Log.LogWarning($"{url}: {request.error}");
                    }
                }
            }
            if (local != null) yield return Read(local, page);
            if (page.Loaded) yield break;
            if (package == null) page.Loaded = true;
            else page.Failed = true;
        }

        /// <summary>Reads a page from disk away from the game's own thread, since an odd one can take a while.</summary>
        private static IEnumerator Read(string path, Page page)
        {
            Task<List<Block>> read = Task.Run(() => new FileInfo(path).Length <= MaxPageBytes ? Markdown.Parse(File.ReadAllText(path)) : null);
            while (!read.IsCompleted) yield return null;
            if (read.IsFaulted)
            {
                Plugin.Log.LogWarning($"{path}: {read.Exception.GetBaseException().Message}");
            }
            else if (read.Result != null)
            {
                page.Blocks = read.Result;
                page.Loaded = true;
            }
        }

        private static IEnumerator Send(UnityWebRequest request, int maxBytes, Func<bool> cancelled = null)
        {
            request.SendWebRequest();
            while (!request.isDone)
            {
                if (request.downloadedBytes > (ulong)maxBytes || (cancelled != null && cancelled())) request.Abort();
                yield return null;
            }
        }

        // ---- pictures ----

        private readonly Dictionary<string, Picture> _pictures = new Dictionary<string, Picture>();

        /// <summary>A picture from a mod's page, fetched the first time it's asked for.</summary>
        internal Picture FindPicture(string address, Action loaded)
        {
            if (_pictures.TryGetValue(address, out Picture picture)) return picture;
            _pictures[address] = picture = new Picture();
            Plugin.Host.StartCoroutine(LoadPicture(picture, address, loaded));
            return picture;
        }

        /// <summary>Pictures are big, so they're only kept while the screen is open.</summary>
        internal void ScreenClosed()
        {
            foreach (Picture picture in _pictures.Values) picture.Release();
            _pictures.Clear();
            // Tried again the next time the screen is opened.
            _iconsAsked.ExceptWith(_iconsFailed);
            _iconsFailed.Clear();
        }

        private static IEnumerator LoadPicture(Picture picture, string address, Action loaded)
        {
            byte[] file = null;
            using (UnityWebRequest request = UnityWebRequest.Get(address))
            {
                request.timeout = 60;
                request.redirectLimit = 0; // so it can't be passed on to another site
                yield return Send(request, MaxPictureBytes, () => picture.Unwanted);
                if (request.result == UnityWebRequest.Result.Success) file = request.downloadHandler.data;
                else if (!picture.Unwanted) Plugin.Log.LogWarning($"{address}: {request.error}");
            }
            PictureKind kind = file != null && file.Length <= MaxPictureBytes ? Picture.Check(file) : PictureKind.Unknown;
            if (kind == PictureKind.Moving)
            {
                Task<Gif> open = Task.Run(() => Picture.OpenGif(file));
                while (!open.IsCompleted) yield return null;
                if (open.IsFaulted) Plugin.Log.LogWarning($"{address}: {open.Exception.GetBaseException().Message}");
                else if (open.Result != null && !picture.Unwanted) picture.ShowMoving(open.Result);
            }
            else if (kind == PictureKind.Still && !picture.Unwanted)
            {
                picture.ShowStill(file);
            }
            picture.Loading = false;
            if (!picture.Unwanted) loaded();
        }

        // ---- icons ----

        private static string IconKey(Package package, InstalledMod mod) => package != null ? package.FullName + "-" + package.Version : mod.Key;

        internal Texture2D Icon(Package package, InstalledMod mod) => _icons.TryGetValue(IconKey(package, mod), out Texture2D icon) ? icon : null;

        /// <summary>Fetches an icon once per session, keeping downloads for next time. A mod without one stays without.</summary>
        internal IEnumerator LoadIcon(Package package, InstalledMod mod, Action loaded)
        {
            string key = IconKey(package, mod);
            if (_icons.ContainsKey(key) || !_iconsAsked.Add(key)) yield break;
            string local = mod != null ? ModScanner.FindFile(_root, mod, "icon.png") : null;
            string cached = package != null ? Path.Combine(_iconFolder, key + ".png") : null;
            Texture2D icon = (local != null && mod.FilesAreCurrent ? ReadIcon(local) : null) ?? ReadIcon(cached);
            // The same places as pictures: Thunderstore, and GitHub for this mod's own.
            if (icon == null && package != null && PictureFile.Address(package.IconUrl) != null)
            {
                using (UnityWebRequest request = UnityWebRequest.Get(package.IconUrl))
                {
                    request.timeout = 20;
                    yield return Send(request, MaxIconBytes);
                    if (request.result == UnityWebRequest.Result.Success && PictureFile.Address(request.url) != null)
                    {
                        byte[] png = request.downloadHandler.data;
                        icon = Decode(png);
                        if (icon != null) SaveIcon(cached, png);
                    }
                }
            }
            // An old icon is better than none.
            if (icon == null) icon = ReadIcon(local);
            if (icon == null)
            {
                _iconsFailed.Add(key);
                yield break;
            }
            _icons[key] = icon;
            loaded();
        }

        private static Texture2D ReadIcon(string path)
        {
            try
            {
                return path != null && File.Exists(path) && new FileInfo(path).Length <= MaxIconBytes ? Decode(File.ReadAllBytes(path)) : null;
            }
            catch (Exception e) when (PendingChanges.IsFileProblem(e))
            {
                return null;
            }
        }

        private static void SaveIcon(string path, byte[] png)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, png);
            }
            catch (Exception e) when (PendingChanges.IsFileProblem(e))
            {
                // It's downloaded again next time.
            }
        }

        /// <summary>Thunderstore only takes 256 x 256 PNGs, so anything else isn't an icon worth unpacking.</summary>
        private static Texture2D Decode(byte[] png)
        {
            if (!PngSize.TryRead(png, out int width, out int height) || width > 512 || height > 512) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave };
            if (texture.LoadImage(png, true)) return texture;
            UnityEngine.Object.Destroy(texture);
            return null;
        }
    }
}
