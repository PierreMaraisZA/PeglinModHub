using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using PeglinModHub.Core;
using UnityEngine.Networking;

namespace PeglinModHub
{
    /// <summary>The mods on disk, Thunderstore's list, and the changes waiting for the next launch.</summary>
    internal sealed class ModService
    {
        private const string ListUrl = "https://thunderstore.io/c/peglin/api/v1/package/";
        private const long MaxListBytes = 50L * 1024 * 1024;

        private readonly string _root;
        private readonly string _managedPath;
        private readonly DateTime _compatibleSince;
        private readonly string _stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        private readonly List<Pending> _pending = new List<Pending>();
        private readonly HashSet<Package> _refused = new HashSet<Package>();
        private readonly Dictionary<string, List<string>> _checked = new Dictionary<string, List<string>>();

        /// <summary>A change, and the package it installs if it does.</summary>
        private sealed class Pending
        {
            public Change Change;
            public Package Package;
            public Staging Staged;
        }

        /// <summary>How a download went.</summary>
        internal sealed class Staging
        {
            public string Error;
            public bool Cancelled;
            public bool Finished;
            public float Progress;
            public string Folder;
            public List<string> Files;

            /// <summary>It was unpacked switched off.</summary>
            public bool Off;

            /// <summary>Parts of Peglin the mod uses that this version of the game doesn't have.</summary>
            public List<string> Missing;
        }

        internal List<InstalledMod> Installed { get; private set; } = new List<InstalledMod>();
        internal PackageIndex Index { get; private set; }
        internal Catalogue Catalogue { get; private set; }
        internal string ListError { get; private set; }
        internal ModPages Pages { get; }

        /// <summary>What happened to the changes made last time, until the player has seen it.</summary>
        internal List<ChangeResult> Results { get; private set; } = new List<ChangeResult>();

        /// <summary>Why nothing can be changed from here, or null if it can.</summary>
        internal string ReadOnlyReason { get; }

        internal int PendingCount => _pending.Count;

        /// <summary>Something went wrong or still needs doing, so the player should be told without having to look.</summary>
        internal bool HasNews => Results.Any(r => r.Error != null || r.NeedsAnotherRestart);

        internal ModService(string bepInExRoot, string gameRoot, string managedPath, DateTime compatibleSince)
        {
            _root = bepInExRoot;
            Pages = new ModPages(bepInExRoot);
            _managedPath = managedPath;
            _compatibleSince = compatibleSince;

            bool managed = false;
            string game = Path.GetFullPath(gameRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(bepInExRoot).StartsWith(game, StringComparison.OrdinalIgnoreCase))
            {
                managed = true;
                ReadOnlyReason = "Peglin was started by a mod manager, so add and change mods there.";
            }
            else if (!FindPatcher() && !FinishOwnUpdate())
            {
                ReadOnlyReason = "PeglinModHub.Patcher.dll is missing from BepInEx/patchers, so changes can't be made. Reinstall PeglinModHub.";
            }
            try
            {
                // The next launch needs what's left of an unfinished update of this mod's own.
                if (!managed && !_ownUpdateUnfinished) ReadResults();
            }
            catch (Exception e) when (PendingChanges.IsFileProblem(e))
            {
                Plugin.Log.LogWarning($"Couldn't tidy up after the last changes: {e.Message}");
            }
        }

        /// <summary>Carries on with this mod's own update after a launch that was cut off part-way through it.</summary>
        private bool FinishOwnUpdate()
        {
            try
            {
                return PendingChanges.FinishOwnUpdate(_root) && FindPatcher();
            }
            catch (Exception e) when (PendingChanges.IsFileProblem(e))
            {
                Plugin.Log.LogError($"Couldn't finish updating PeglinModHub: {e.Message}");
                _ownUpdateUnfinished = true;
                return false;
            }
        }

        private bool _ownUpdateUnfinished;

        private bool FindPatcher()
        {
            string patchers = Path.Combine(_root, "patchers");
            return Directory.Exists(patchers) && Directory.GetFiles(patchers, "PeglinModHub.Patcher.dll", SearchOption.AllDirectories).Length > 0;
        }

        private void ReadResults()
        {
            string result = PendingChanges.Full(_root, PendingChanges.ResultFile);
            if (File.Exists(result))
            {
                Results = PendingChanges.ReadResults(File.ReadAllText(result));
                File.Delete(result);
            }
            foreach (ChangeResult r in PendingChanges.Abandon(_root))
            {
                Results.Add(r);
                Plugin.Log.LogError($"{r.Kind} of {r.Label} wasn't done: {r.Error}");
            }
            PendingChanges.TryDeleteFolder(PendingChanges.Full(_root, PendingChanges.StagedFolder));
        }

        /// <summary>A mod has an update that hasn't been asked for yet and can be made from here.</summary>
        internal bool UpdatesWaiting => ReadOnlyReason == null && Index != null && Installed.Any(IsWorthUpdating);

        /// <summary>Whether to suggest its update: not if it's already waiting, or is known not to work here.</summary>
        internal bool IsWorthUpdating(InstalledMod mod) => CanUpdate(mod) && PendingFor(mod) == null && !_refused.Contains(mod.Package) && Catalogue.CanRun(mod.Package);

        /// <summary>Stops suggesting an update that turned out not to suit this Peglin, until the next launch. It can still be asked for.</summary>
        internal void Refuse(Package package) => _refused.Add(package);

        /// <summary>Finds out whether there are updates without the Mods screen being open. Nothing is said if it fails.</summary>
        internal IEnumerator LookForUpdates()
        {
            if (ReadOnlyReason != null) yield break;
            if (Installed.Count == 0)
            {
                Task<List<InstalledMod>> scan = Task.Run(() => ModScanner.Scan(_root));
                while (!scan.IsCompleted) yield return null;
                if (scan.IsFaulted)
                {
                    Plugin.Log.LogWarning($"Couldn't look for updates: {scan.Exception.GetBaseException().Message}");
                    yield break;
                }
                // The Mods screen may have been opened meanwhile and be showing its own.
                if (Installed.Count == 0)
                {
                    Installed = scan.Result;
                    if (Index != null) InstalledMods.Match(Installed, Index);
                }
            }
            yield return LoadIndex();
        }

        internal void ClearResults() => Results = new List<ChangeResult>();

        internal void Rescan()
        {
            Installed = ModScanner.Scan(_root);
            if (Index != null) InstalledMods.Match(Installed, Index);
        }

        /// <summary>
        /// Fills in <see cref="InstalledMod.Missing"/>. Each file is checked once per session, away from the game's own
        /// thread, since reading every mod takes a moment.
        /// </summary>
        internal IEnumerator CheckAgainstGame()
        {
            List<InstalledMod> mods = Installed;
            Task<List<List<string>>> work = Task.Run(() =>
            {
                using (GameCheck check = NewGameCheck()) return mods.Select(m => m.Files.SelectMany(f => MissingFrom(check, f)).Distinct().ToList()).ToList();
            });
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted)
            {
                Plugin.Log.LogWarning($"Couldn't check the mods against this Peglin: {work.Exception.GetBaseException()}");
                yield break;
            }
            for (int i = 0; i < mods.Count; i++)
            {
                mods[i].Missing = work.Result[i];
                if (work.Result[i].Count > 0) Plugin.Log.LogInfo($"{mods[i].Key} uses parts of Peglin that aren't in this version: {string.Join(", ", work.Result[i])}");
            }
        }

        private List<string> MissingFrom(GameCheck check, ModFile file)
        {
            string path = PendingChanges.Full(_root, file.PathNow);
            string key = path + File.GetLastWriteTimeUtc(path).Ticks;
            lock (_checked)
            {
                if (!_checked.TryGetValue(key, out List<string> missing)) _checked[key] = missing = check.Missing(new[] { path });
                return missing;
            }
        }

        private GameCheck NewGameCheck() =>
            new GameCheck(new[] { "Assembly-CSharp", "Assembly-CSharp-firstpass" }, _managedPath, BepInEx.Paths.BepInExAssemblyDirectory);

        // ---- Thunderstore ----

        /// <summary>Downloads the package list once per session; call again after a failure to retry.</summary>
        internal IEnumerator LoadIndex()
        {
            // The menu and the Mods screen can both want it at once. It carries on if the screen that asked is closed.
            if (!_fetchingIndex)
            {
                _fetchingIndex = true;
                Plugin.Host.StartCoroutine(Finally(ReadIndex(), () => _fetchingIndex = false));
            }
            while (_fetchingIndex) yield return null;
        }

        private bool _fetchingIndex;

        /// <summary>Runs work over several frames and then <paramref name="done"/>, even if the work fails.</summary>
        internal static IEnumerator Finally(IEnumerator work, Action done)
        {
            try
            {
                while (work.MoveNext()) yield return work.Current;
            }
            finally
            {
                done();
            }
        }

        private IEnumerator ReadIndex()
        {
            if (Index != null) yield break;
            ListError = null;
            using (UnityWebRequest own = UnityWebRequest.Get(OwnRelease.Address))
            using (UnityWebRequest request = UnityWebRequest.Get(ListUrl))
            {
                own.timeout = 10;
                own.SendWebRequest();
                request.timeout = 30;
                request.SendWebRequest();
                while (!request.isDone)
                {
                    if (request.downloadedBytes > (ulong)MaxListBytes) request.Abort();
                    yield return null;
                }
                if (request.result != UnityWebRequest.Result.Success)
                {
                    ListError = "Couldn't reach Thunderstore. Check your internet connection and try again.";
                    Plugin.Log.LogWarning($"Package list: {request.error}");
                    yield break;
                }
                string text = request.downloadHandler.text;
                Task<PackageIndex> parse = Task.Run(() => PackageIndex.Parse(text));
                while (!parse.IsCompleted) yield return null;
                if (parse.IsFaulted)
                {
                    ListError = "Thunderstore's mod list couldn't be read. Try again later.";
                    Plugin.Log.LogWarning($"Package list: {parse.Exception.GetBaseException()}");
                    yield break;
                }
                // Everything else works without it, so the list isn't held up for long or lost over it.
                while (!own.isDone) yield return null;
                Package self = own.result == UnityWebRequest.Result.Success ? OwnRelease.Parse(own.downloadHandler.text) : null;
                if (self != null) parse.Result.Add(self);
                else Plugin.Log.LogWarning($"PeglinModHub's own latest version couldn't be read from GitHub: {own.error ?? "unexpected answer"}");
                Index = parse.Result;
                Catalogue = new Catalogue(Index, _compatibleSince, VersionNumber.BepInExPack(typeof(BepInEx.Paths).Assembly.GetName().Version));
                InstalledMods.Match(Installed, Index);
                Plugin.Log.LogInfo($"Thunderstore lists {Index.Packages.Count} packages; {Catalogue.Browse("", SortOrder.Name).Count} suit this Peglin.");
            }
        }

        /// <summary>Downloads and unpacks a package into the staging folder. Nothing the game uses is touched.</summary>
        internal IEnumerator Stage(Package package, bool disabled, Staging staging) =>
            Finally(DownloadAndUnpack(package, disabled, staging), () => staging.Finished = true);

        private IEnumerator DownloadAndUnpack(Package package, bool disabled, Staging staging)
        {
            staging.Off = disabled;
            staging.Folder = PendingChanges.StagedFolder + "/" + package.FullName;
            string folder = PendingChanges.Full(_root, staging.Folder);
            using (UnityWebRequest request = UnityWebRequest.Get(package.DownloadUrl))
            {
                request.timeout = 300;
                request.SendWebRequest();
                while (!request.isDone)
                {
                    staging.Progress = (float)Math.Min(1.0, request.downloadedBytes / (double)package.FileSize);
                    if (staging.Cancelled || request.downloadedBytes > (ulong)package.FileSize) request.Abort();
                    yield return null;
                }
                if (staging.Cancelled) yield break;
                byte[] zip = request.result == UnityWebRequest.Result.Success ? request.downloadHandler.data : null;
                // Thunderstore and GitHub hand downloads on to their own file servers; anywhere else is wrong.
                bool expected = package.FullName == Catalogue.OwnPackage ? OwnRelease.IsDownload(request.url) : PackageIndex.IsThunderstoreUrl(request.url);
                if (zip == null || zip.LongLength != package.FileSize || !expected)
                {
                    staging.Error = $"{package.DisplayName} couldn't be downloaded. Try again later.";
                    Plugin.Log.LogWarning($"{package.FullName}: {request.error ?? "unexpected size or address"} ({zip?.LongLength ?? 0} of {package.FileSize} bytes from {request.url}).");
                    yield break;
                }
                Task work = Task.Run(() => Unpack(package, zip, folder, disabled, staging));
                while (!work.IsCompleted) yield return null;
                if (work.IsFaulted)
                {
                    Exception e = work.Exception.GetBaseException();
                    staging.Error = e is PackageException ? $"{package.DisplayName}: {e.Message}" : $"{package.DisplayName} couldn't be unpacked.";
                    Plugin.Log.LogWarning($"{package.FullName}: {e}");
                    PendingChanges.TryDeleteFolder(folder);
                }
            }
        }

        private void Unpack(Package package, byte[] zip, string folder, bool disabled, Staging staging)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            var dlls = new List<string>();
            using (var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
            {
                Dictionary<string, string> map = ZipLayout.Map(package.FullName, archive.Entries.Select(e => new ZipLayout.Entry(e.FullName, e.Length)));
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (!map.TryGetValue(entry.FullName, out string relative)) continue;
                    string target = PendingChanges.Full(folder, relative);
                    bool dll = relative.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
                    // An update to a mod that's switched off stays switched off.
                    if (dll && disabled) target += ".old";
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (Stream from = entry.Open())
                    using (FileStream to = File.Create(target))
                    {
                        CopyExactly(from, to, entry.Length);
                    }
                    if (dll) dlls.Add(target);
                }
                staging.Files = map.Values.ToList();
            }
            if (package.FullName == Catalogue.OwnPackage && !ChangePlanner.IsWholeOwn(staging.Files)) throw new PackageException("The download is missing part of the mod, so it wasn't used.");
            foreach (string kind in new[] { "plugins", "patchers" })
            {
                string installed = Path.Combine(folder, kind, package.FullName);
                if (Directory.Exists(installed)) File.WriteAllText(Path.Combine(installed, ModScanner.Marker), ModScanner.MarkerText(package.Version, folder, staging.Files));
            }
            using (var check = NewGameCheck())
            {
                staging.Missing = check.Missing(dlls);
            }
        }

        /// <summary>A zip can lie about its files' sizes, and the size limits were checked against what it said.</summary>
        private static void CopyExactly(Stream from, Stream to, long length)
        {
            var buffer = new byte[81920];
            long copied = 0;
            int read;
            while ((read = from.Read(buffer, 0, buffer.Length)) > 0)
            {
                copied += read;
                if (copied > length) break;
                to.Write(buffer, 0, read);
            }
            if (copied != length) throw new PackageException("The package is damaged.");
        }

        // ---- changes ----

        internal InstalledMod InstalledFor(Package package) => InstalledMods.Current(package, Installed);

        /// <summary>A newer version is out, and this isn't a leftover copy of a mod that's already been updated.</summary>
        internal bool CanUpdate(InstalledMod mod) => mod.HasUpdate && InstalledFor(mod.Package) == mod;

        private Pending Waiting(string key) => _pending.FirstOrDefault(p => p.Change.Key == key);

        internal Change ChangeFor(InstalledMod mod) => Waiting(mod.Key)?.Change;

        internal ChangeKind? PendingFor(InstalledMod mod) => Waiting(mod.Key)?.Change.Kind;

        internal ChangeKind? PendingFor(Package package) => _pending.FirstOrDefault(p => p.Package == package)?.Change.Kind;

        /// <summary>Whether the mod will be running after the next launch, as things stand.</summary>
        internal bool WillRun(InstalledMod mod) => BulkChange.WillRun(mod, ChangeFor(mod));

        /// <summary>The mods that will stop working without these ones, including any still waiting to be installed.</summary>
        internal List<string> StopWithout(List<InstalledMod> mods) =>
            mods.SelectMany(m => InstalledMods.Dependents(m, Installed)).Where(m => !mods.Contains(m) && WillRun(m)).Select(m => m.DisplayName)
                .Concat(_pending.Where(p => WillRun(p) && !mods.Any(m => m.Key == p.Change.Key) && mods.Any(m => NeedOf(p, m.Package) != null)).Select(p => p.Package.DisplayName))
                .Distinct().ToList();

        private static Dependency NeedOf(Pending pending, Package package) =>
            package == null ? null : pending.Package?.Dependencies.FirstOrDefault(d => d.FullName == package.FullName);

        /// <summary>Whether what's waiting to be installed or updated will be on.</summary>
        private static bool WillRun(Pending pending) => pending.Package != null && (!pending.Change.BringsOff || pending.Change.SwitchesOn);

        /// <summary>Enables, disables or removes several mods, in place of any change already waiting for them.</summary>
        internal void ChangeAll(ChangeKind kind, List<InstalledMod> mods)
        {
            foreach (InstalledMod m in mods)
            {
                if (kind == ChangeKind.Enable)
                {
                    Enable(m);
                    continue;
                }
                Undo(m.Key);
                if (kind == ChangeKind.Uninstall) Uninstall(m);
                else if (m.Enabled) Disable(m);
            }
        }

        internal void Disable(InstalledMod mod) => Add(new Pending { Change = ChangePlanner.Disable(mod, _stamp) });

        internal void Uninstall(InstalledMod mod) => Add(new Pending { Change = ChangePlanner.Uninstall(mod, _stamp) });

        /// <summary>Switches a mod on along with everything it needs. A mod that was about to be switched off just isn't.</summary>
        internal void Enable(InstalledMod mod)
        {
            foreach (InstalledMod m in InstalledMods.DisabledNeeds(mod, Installed).Concat(new[] { mod })) KeepOn(m);
        }

        private void KeepOn(InstalledMod mod)
        {
            ChangeKind? kind = PendingFor(mod);
            if (kind == ChangeKind.Disable || kind == ChangeKind.Uninstall) Undo(mod.Key);
            if (mod.Enabled) return;
            Pending waiting = Waiting(mod.Key);
            if (waiting == null) Add(new Pending { Change = ChangePlanner.Enable(mod) });
            // Its update was going to leave it off, as it is now.
            else if (!WillRun(mod)) Add(new Pending { Change = ChangePlanner.SwitchedOn(waiting.Change, waiting.Staged.Files), Package = waiting.Package, Staged = waiting.Staged });
        }

        /// <summary>What still has to be downloaded for a package, leaving out what already has been.</summary>
        internal InstallPlan PlanInstall(Package package)
        {
            InstallPlan plan = ChangePlanner.PlanInstall(package, Index, Installed);
            plan.Download.RemoveAll(p => PendingFor(p) != null);
            return plan;
        }

        /// <summary>The installed mods a plan needs running. The one asked for is last: if it's off and staying off, what it needs can stay off too.</summary>
        private List<InstalledMod> NeedsOn(InstallPlan plan)
        {
            InstalledMod wanted = plan.Download.Count > 0 ? InstalledFor(plan.Download[plan.Download.Count - 1]) : null;
            return wanted == null || wanted.Enabled ? plan.Uses.Where(m => !plan.Download.Contains(m.Package)).ToList() : new List<InstalledMod>();
        }

        /// <summary>The mods a plan would switch on.</summary>
        internal IEnumerable<string> SwitchesOn(InstallPlan plan) => NeedsOn(plan).Where(m => !WillRun(m)).Select(m => m.DisplayName);

        internal void Install(InstallPlan plan, Dictionary<Package, Staging> staged)
        {
            foreach (InstalledMod mod in NeedsOn(plan)) KeepOn(mod);
            foreach (Package p in plan.Download)
            {
                Staging s = staged[p];
                InstalledMod have = InstalledFor(p);
                List<string> leftovers = new[] { "plugins/", "patchers/" }.Select(root => root + p.FullName)
                    .Where(f => Directory.Exists(PendingChanges.Full(_root, f)) && have?.Folders.Contains(f, StringComparer.OrdinalIgnoreCase) != true).ToList();
                Add(new Pending { Change = ChangePlanner.Install(p, s.Folder, s.Files, have, _stamp, leftovers, s.Off), Package = p, Staged = s });
            }
        }

        internal void Discard(IEnumerable<Staging> staged)
        {
            foreach (Staging s in staged.Where(s => s.Folder != null)) PendingChanges.TryDeleteFolder(PendingChanges.Full(_root, s.Folder));
        }

        private void Add(Pending pending) => Change(() =>
        {
            _pending.RemoveAll(p => p.Change.Key == pending.Change.Key);
            _pending.Add(pending);
        });

        /// <summary>Changes what's waiting and saves it. If it can't be saved it isn't changed, so the screen never shows something that won't happen.</summary>
        private void Change(Action change)
        {
            List<Pending> before = _pending.ToList();
            change();
            try
            {
                Save();
            }
            catch
            {
                _pending.Clear();
                _pending.AddRange(before);
                throw;
            }
        }

        internal void Undo(Package package) => Undo(_pending.FirstOrDefault(p => p.Package == package)?.Change.Key);

        internal void Undo(string key)
        {
            Pending undone = Waiting(key);
            if (undone == null) return;
            Change(() => _pending.Remove(undone));
            if (undone.Staged != null) Discard(new[] { undone.Staged });
            if (undone.Change.Kind == ChangeKind.Disable || undone.Change.Kind == ChangeKind.Uninstall) return;
            // Whatever else was waiting and can't work without it goes too.
            InstalledMod mod = Installed.FirstOrDefault(m => m.Key == undone.Change.Key);
            foreach (Pending p in _pending.Where(p => Loses(p, mod, undone.Package ?? mod?.Package)).ToList()) Undo(p.Change.Key);
        }

        /// <summary>Whether a waiting change needs a mod that, now its own change is undone, will be missing, off or too old.</summary>
        private bool Loses(Pending pending, InstalledMod mod, Package package)
        {
            bool gone = mod == null || !WillRun(mod);
            if (pending.Change.Kind == ChangeKind.Enable)
            {
                InstalledMod other = Installed.FirstOrDefault(m => m.Key == pending.Change.Key);
                return gone && mod != null && other != null && InstalledMods.Needs(other, mod);
            }
            Dependency need = WillRun(pending) ? NeedOf(pending, package) : null;
            return need != null && (gone || VersionNumber.IsNewer(need.Version, mod.Version));
        }

        internal void UndoAll()
        {
            foreach (string key in _pending.Select(p => p.Change.Key).ToList()) Undo(key);
        }

        /// <summary>Saved after every change, so they apply however the game is closed.</summary>
        private void Save()
        {
            if (_pending.Count > 0) PendingChanges.Save(_root, PendingChanges.PendingFile, PendingChanges.Write(_pending.Select(p => p.Change).OrderBy(c => c.Key == PendingChanges.OwnKey)));
            else PendingChanges.Clear(_root);
        }
    }
}
