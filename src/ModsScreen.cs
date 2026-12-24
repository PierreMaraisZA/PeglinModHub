using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PeglinModHub.Core;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PeglinModHub
{
    /// <summary>
    /// The Mods screen: what's installed, what Thunderstore offers, and the changes waiting for a restart. This part
    /// opens and closes it, lays it out and carries out what's clicked.
    /// </summary>
    internal sealed partial class ModsScreen : MonoBehaviour
    {
        private const string BackupFolder = "BepInEx/" + PendingChanges.ReplacedFolder;

        private static ModsScreen _current;
        private static int _blockUntilFrame = -1;

        /// <summary>True while the screen is open and for a moment after, so the press that closes it does nothing else.</summary>
        internal static bool BlocksGameMenus => _current != null || Time.frameCount <= _blockUntilFrame;

        private readonly ModService _mods = Plugin.Mods;
        private Ui _ui;
        private GameObject _returnTo;
        private Player _player;
        private bool _hadKeyTriggers;

        private bool _browsing;
        private bool _loading;
        private SortOrder _sort = SortOrder.Latest;

        /// <summary>Whether Browse leaves out installed mods. Kept until Peglin closes.</summary>
        private static bool _hideInstalled;
        private string _search = "";

        private RectTransform _panel;
        private RectTransform _bar;
        private TMP_InputField _searchBox;

        // ---- opening and closing ----

        internal static void Open(GameObject returnTo)
        {
            if (_current != null || EventSystem.current == null) return;
            var go = new GameObject("PeglinModHub_Screen");
            try
            {
                var screen = go.AddComponent<ModsScreen>();
                screen._returnTo = returnTo;
                screen.Build();
                screen._hadKeyTriggers = PixelCrushers.UIButtonKeyTrigger.monitorInput;
                _current = screen;
                // The menu underneath has buttons that answer to keys wherever the selection is.
                PixelCrushers.UIButtonKeyTrigger.monitorInput = false;
                screen.Refresh();
                screen.SelectId(TabId(false));
                screen.StartCoroutine(screen.Begin());
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't open the Mods screen: {e}");
                Destroy(go);
            }
        }

        private void Close()
        {
            Destroy(gameObject);
            if (_returnTo != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(_returnTo);
        }

        private void OnDestroy()
        {
            _mods.Pages.ScreenClosed();
            // Also reached if the scene changes underneath the screen.
            if (_current != this) return;
            _current = null;
            _blockUntilFrame = Time.frameCount + 2;
            PixelCrushers.UIButtonKeyTrigger.monitorInput = _hadKeyTriggers;
        }

        private IEnumerator Begin()
        {
            StartCoroutine(CheckMods());
            if (_mods.Results.Count > 0)
            {
                List<ChangeResult> results = _mods.Results;
                bool ask = _mods.HasNews;
                _mods.ClearResults();
                if (ask) yield return Ask(results.Any(r => r.Error != null) ? "Some changes didn't work" : "One more restart", Describe(results), null, "OK");
            }
            yield return Load();
#if SCREENSHOTS
            yield return Tour();
#endif
        }

        private IEnumerator CheckMods()
        {
            yield return _mods.CheckAgainstGame();
            Refresh();
        }

        private static string Describe(List<ChangeResult> results)
        {
            var lines = results.Where(r => r.Error != null).Select(r => string.IsNullOrEmpty(r.Label) ? $"The list of changes was damaged, so some weren't made. If a mod is missing, look in {BackupFolder}."
                : r.NotPutBack ? $"{Verb(r.Kind)} {r.Label} didn't work, and it couldn't all be put back. Its old files are in {BackupFolder}."
                : $"{Verb(r.Kind)} {r.Label} didn't work, so it was left as it was.").ToList();
            if (lines.Count > 0) lines.Add("BepInEx/LogOutput.log has the details.");
            List<string> again = results.Where(r => r.Error == null && r.NeedsAnotherRestart).Select(r => r.Label).ToList();
            if (again.Count > 0) lines.Add($"Restart Peglin once more to finish setting up {Names.List(again)}.");
            return string.Join("\n", lines);
        }

        private static string Verb(ChangeKind kind)
        {
            switch (kind)
            {
                case ChangeKind.Install: return "Installing";
                case ChangeKind.Update: return "Updating";
                case ChangeKind.Uninstall: return "Deleting";
                case ChangeKind.Enable: return "Turning on";
                default: return "Turning off";
            }
        }

        private IEnumerator Load()
        {
            if (_loading) yield break;
            _loading = true;
            if (_browsing) Refresh();
            yield return _mods.LoadIndex();
            _loading = false;
            Refresh();
        }

        // ---- layout ----

        private void Build()
        {
            _player = ReInput.players.GetPlayer(0);
            _ui = new Ui();
            _mods.Rescan();

            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();

            // Covers the menu, so clicks don't reach it.
            _ui.Background(Ui.Fill(Ui.Rect("Background", transform)));
            _panel = Ui.Rect("Scroll", transform);
            FitToScreen();
            _title = _ui.Fitted(Ui.Place(Ui.Rect("Title", _panel), new Vector2(0, 1), 70, -12, 215, 108), "Mods", Ui.TitleSize, Ui.Ink);
            _searchBox = _ui.Input(Ui.Place(Ui.Rect("Search", _panel), Vector2.one, -80, -34, 480, 64), "Search...", value => { _search = value; Refresh(true); });
            _searchBox.onSubmit.AddListener(_ => StartCoroutine(SelectFirstRow()));

            RectTransform view = Ui.Fill(Ui.Rect("View", _panel), 70, 70, 150, 128);
            Ui.Box(view, new Color(0, 0, 0, 0)); // so the wheel scrolls between rows too
            view.gameObject.AddComponent<RectMask2D>();
            _content = Ui.Rect("Content", view);
            _content.anchorMin = new Vector2(0, 1);
            _content.anchorMax = Vector2.one;
            _content.pivot = new Vector2(0.5f, 1);
            _scroll = view.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = view;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 45f;
            BuildScrollbar();

            // The buttons above and below the list, remade with it.
            _bar = Ui.Fill(Ui.Rect("Buttons", _panel));
            BuildModal();
        }

        /// <summary>Its font is watched: PeglinFonts can change every text's font while the screen is open, and everything is laid out to fit.</summary>
        private TMP_Text _title;
        private TMP_FontAsset _drawnWith;
        private Vector2Int _screen;

        /// <summary>
        /// Sizes the parchment for the screen. The canvas is at least 1920 x 1080 units at any resolution, with more height
        /// or width on squarer and wider screens; up to a point that's used to show more.
        /// </summary>
        private void FitToScreen()
        {
            _screen = new Vector2Int(Screen.width, Screen.height);
            float unit = Mathf.Max(0.01f, Mathf.Min(Screen.width / 1920f, Screen.height / 1080f));
            Ui.Place(_panel, new Vector2(0.5f, 0.5f), 0, 0, Mathf.Clamp(Screen.width / unit - 90, 1830, 2300), Mathf.Clamp(Screen.height / unit - 18, 1062, 1500));
            _ui.ScrollPanel(_panel);
        }

        private void BuildScrollbar()
        {
            RectTransform track = Ui.Rect("Scrollbar", _panel);
            track.anchorMin = new Vector2(1, 0);
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(-62, 134);
            track.offsetMax = new Vector2(-48, -160);
            Ui.Box(track, new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.12f));
            Image handle = Ui.Box(Ui.Fill(Ui.Rect("Handle", track)), Ui.Faded);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.handleRect = handle.rectTransform;
            bar.targetGraphic = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            _scroll.verticalScrollbar = bar;
            _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        // ---- actions ----

        private void ShowTab(bool browse)
        {
            int slide = browse == _browsing ? 0 : browse ? 1 : -1;
            _browsing = browse;
            _open = null;
            _details.Clear();
            Refresh(true, slide: slide, slideHead: true);
            if (browse && _mods.Index == null) StartCoroutine(Load());
        }

        /// <summary>Runs a change and redraws; a file problem is shown rather than lost.</summary>
        private void Do(Action change)
        {
            if (!Try(change)) StartCoroutine(Ask("That didn't work", "The change couldn't be saved. BepInEx/LogOutput.log has the details.", null, "OK"));
            Refresh();
        }

        private static bool Try(Action change)
        {
            try
            {
                change();
                return true;
            }
            catch (Exception e) when (PendingChanges.IsFileProblem(e))
            {
                Plugin.Log.LogError(e);
                return false;
            }
        }

        private void Restart()
        {
            if (!Restarter.CanRestart) Application.Quit();
            else if (!Restarter.Restart()) StartCoroutine(Ask("Peglin couldn't restart itself", "Close it and open it again. Your changes are saved, and are made when it opens.", null, "OK"));
        }

        private static void OpenPage(Package package)
        {
            if (PackageIndex.IsThunderstoreUrl(package.PageUrl) || OwnRelease.IsOwnPage(package.PageUrl)) Application.OpenURL(package.PageUrl);
        }

        private IEnumerator Help()
        {
            while (_modalBusy) yield return null;
            ShowModal("How mods work", "", null, false, "OK");
            // Only this text of our own has tags; anything from a mod is shown as typed.
            _modalText.richText = true;
            _modalText.text = string.Join("\n\n",
                _mods.ReadOnlyReason ?? Lead("Installing") + "the mod is downloaded from Thunderstore, with anything else it needs. It then waits, and nothing in your game changes yet.",
                Lead("Restarting") + "Peglin only loads mods as it starts. Your waiting changes are made first, then every mod that's on is loaded.",
                Lead("Turning off") + "the mod stays on your computer but isn't loaded. You can turn it back on at any time.",
                Lead("Settings") + "open a mod to change them. They're saved straight away, though some mods only notice after a restart.",
                Lead("Deleting") + "the mod's files are removed, or moved to a backup folder if you added it by hand. Its settings are kept.",
                "Any change can be undone until you restart. Finish your run before turning off or deleting a mod it uses.");
            while (_modalChoice < 0) yield return null;
            HideModal();
        }

        private static string Lead(string title) => $"<b><size=118%>{title}:</size></b> ";

        /// <summary>Asks before a mod is turned off or deleted, with its own uninstall steps if it has any.</summary>
        private IEnumerator TurnOff(InstalledMod mod, bool delete)
        {
            if (_checking) yield break;
            string verb = delete ? "Delete" : "Turn off";
            ModPages.Page readme = _mods.Pages.Find(mod.Package, mod, false);
            var check = new Fetch();
            yield return ReadPages($"{verb} {mod.DisplayName}?", "Checking whether it has uninstall steps...", new List<InstalledMod> { mod }, check);
            if (check.Cancelled) yield break;

            var about = new List<string>();
            if (mod.SharedFolder.Count > 0) about.Add($"Its folder holds several plugins, which change together: {Names.List(mod.SharedFolder)}.");
            List<string> dependents = _mods.StopWithout(new List<InstalledMod> { mod });
            if (dependents.Count > 0) about.Add($"These mods need it and will stop working: {Names.List(dependents)}.");
            string steps = readme.Loaded ? UninstallSteps.Find(readme.Blocks) : null;
            string page = mod.Package != null ? " Check its web page first, in case it needs any." : " If you know of any, follow them first.";
            about.Add(steps != null ? "What the mod says about removing it:\n" + steps
                : (readme.Loaded ? "This mod doesn't come with uninstall steps." : "Its uninstall steps couldn't be checked.") + page);
            about.Add(RunWarning(delete ? "Deleting" : "Turning off"));
            if (delete) about.Add((mod.CanErase ? "" : (mod.InstalledHere ? "Its folder has files that were added or changed" : "It wasn't installed from here") + $", so it's moved to {BackupFolder} instead of being erased. ") + "Its settings are kept.");

            yield return Ask($"{verb} {mod.DisplayName}?", string.Join("\n\n", about), mod.Package, true, delete ? "Keep it" : "Keep it on", verb);
            if (_modalChoice == 1) Do(() => { if (delete) _mods.Uninstall(mod); else _mods.Disable(mod); });
        }

        private static string RunWarning(string doing) => $"{doing} a mod can break a run that uses it."
            + (SaveManager.Instance != null && SaveManager.Instance.HasRunSaveData() ? " You have a run in progress, so finish it first if you can." : "");

        /// <summary>Between a click and its pop-up, when another click mustn't ask again.</summary>
        private bool _checking;

        /// <summary>Gets mods' descriptions, for the uninstall steps in them, without waiting long for any that are slow.</summary>
        private IEnumerator ReadPages(string title, string text, List<InstalledMod> mods, Fetch check)
        {
            List<ModPages.Page> pages = mods.Select(m => _mods.Pages.Find(m.Package, m, false)).ToList();
            if (pages.All(p => p.Loaded)) yield break;
            foreach (InstalledMod m in mods) Plugin.Host.StartCoroutine(_mods.Pages.Load(m.Package, m, false));
            float giveUp = Time.unscaledTime + 6f, show = Time.unscaledTime + 0.25f;
            // Most are quick, and then there's no need to say anything.
            _checking = true;
            while (pages.Any(p => p.Loading) && Time.unscaledTime < show) yield return null;
            _checking = false;
            // Another question may have been asked meanwhile, and mustn't be replaced by this one.
            while (_modalBusy) yield return null;
            if (!pages.Any(p => p.Loading)) yield break;
            ShowModal(title, text, null, false, "Cancel");
            while (pages.Any(p => p.Loading) && Time.unscaledTime < giveUp && _modalChoice != 0) yield return null;
            check.Cancelled = _modalChoice == 0;
            HideModal();
        }

        /// <summary>Asks once before disabling or removing a whole section, naming the mods that need care.</summary>
        private IEnumerator TurnOffAll(List<InstalledMod> mods, bool delete)
        {
            if (_checking) yield break;
            string mod = mods.Count == 1 ? "1 mod" : $"{mods.Count} mods", title = $"{(delete ? "Remove" : "Disable")} {mod}?";
            var check = new Fetch();
            yield return ReadPages(title, "Checking whether they have uninstall steps...", mods, check);
            if (check.Cancelled) yield break;

            var about = new List<string> { Names.List(mods.Select(m => m.DisplayName).ToList(), 12) + $".\n\nPeglinModHub itself {(delete ? "is kept" : "stays on")}." };
            List<string> steps = mods.Where(m => _mods.Pages.Find(m.Package, m, false) is ModPages.Page p && p.Loaded && UninstallSteps.Find(p.Blocks) != null).Select(m => m.DisplayName).ToList();
            if (steps.Count > 0) about.Add($"These have their own uninstall steps, so read them on their pages first: {Names.List(steps)}.");
            int unread = mods.Count(m => !_mods.Pages.Find(m.Package, m, false).Loaded);
            if (unread > 0) about.Add($"Uninstall steps couldn't be checked for {unread} of them.");
            List<string> dependents = _mods.StopWithout(mods);
            if (dependents.Count > 0) about.Add($"These other mods need some of them and will stop working: {Names.List(dependents)}.");
            about.Add(RunWarning(delete ? "Removing" : "Disabling"));
            if (delete) about.Add("Their settings are kept." + (mods.All(m => m.CanErase) ? "" : $" Ones that weren't installed from here, or whose files were changed, are moved to {BackupFolder} instead of being erased."));

            yield return Ask(title, string.Join("\n\n", about), null, true, "Keep them", delete ? "Remove all" : "Disable all");
            if (_modalChoice == 1) Do(() => _mods.ChangeAll(delete ? ChangeKind.Uninstall : ChangeKind.Disable, mods));
        }

        private sealed class Fetch
        {
            public readonly Dictionary<Package, ModService.Staging> Staged = new Dictionary<Package, ModService.Staging>();
            public bool Cancelled;
            public string Error;
        }

        private InstallPlan Plan(Package package, out string problem)
        {
            problem = null;
            // Any other mod can be put right from here afterwards.
            if (package.FullName == Catalogue.OwnPackage && !_mods.Catalogue.CanRun(package))
            {
                problem = $"{package.DisplayName} {package.Version} needs a newer BepInEx than yours. Update BepInExPack_Peglin by hand first.";
                return null;
            }
            try
            {
                return _mods.PlanInstall(package);
            }
            catch (PackageException e)
            {
                problem = e.Message;
                return null;
            }
        }

        private IEnumerator Install(Package package)
        {
            InstallPlan plan = Plan(package, out string problem);
            if (plan == null)
            {
                yield return Ask("That can't be installed", problem, null, "OK");
                yield break;
            }
            string verb = _mods.InstalledFor(package) != null ? "Update" : "Install";
            var about = new List<string> { $"Version {package.Version} by {package.DisplayOwner}." };
            List<string> extras = plan.Download.Where(p => p != package).Select(p => $"{p.DisplayName} by {p.DisplayOwner}").ToList();
            if (extras.Count > 0) about.Add($"It needs these too: {Names.List(extras, 30)}.");
            List<string> on = _mods.SwitchesOn(plan).ToList();
            if (on.Count > 0) about.Add($"This also turns on: {Names.List(on)}.");
            if (_mods.Catalogue.FitOf(package) == Fit.Older) about.Add($"It was last updated on {ChangelogTitles.Date(package.Updated)}, before Peglin 2.0.3, so it may not work.");
            if (!_mods.Catalogue.CanRun(package)) about.Add("It asks for a newer BepInEx than yours, so it may not work.");
            List<string> shared = _mods.InstalledFor(package)?.SharedFolder;
            if (shared != null && shared.Count > 0) about.Add($"Its folder holds several plugins, and this switches off the old copies of all of them: {Names.List(shared)}.");
            if (_mods.InstalledFor(package) is InstalledMod changed && changed.InstalledHere && changed.HasOtherFiles) about.Add($"Its folder has files that were added or changed, so the old folder is moved to {BackupFolder} instead of being erased.");
            about.Add("Mods run their own code on your computer. Only install ones you trust.");
            yield return Ask($"{verb} {package.DisplayName}?", string.Join("\n\n", about), package, "Cancel", verb);
            if (_modalChoice != 1) yield break;

            var fetch = new Fetch();
            yield return Download(plan, package, "", true, fetch);
            if (fetch.Error != null) yield return Ask("That didn't work", fetch.Error, null, "OK");
            else if (!fetch.Cancelled) Do(() => _mods.Install(plan, fetch.Staged));
        }

        /// <summary>One in a folder with other plugins has to be updated by itself, as that affects them too.</summary>
        private bool ForUpdateAll(InstalledMod mod) => _mods.IsWorthUpdating(mod) && mod.SharedFolder.Count == 0;

        private IEnumerator UpdateAll()
        {
            List<Package> updates = _mods.Installed.Where(ForUpdateAll).Select(m => m.Package).ToList();
            // One that can't be planned is reported when its turn comes.
            List<InstallPlan> plans = updates.Select(p => Plan(p, out _)).Where(p => p != null).ToList();
            var about = new List<string> { Names.List(updates.Select(p => $"{p.DisplayName} {p.Version} by {p.DisplayOwner}").ToList(), 10) + "." };
            List<string> extras = plans.SelectMany(p => p.Download).Distinct().Where(p => !updates.Contains(p)).Select(p => $"{p.DisplayName} by {p.DisplayOwner}").ToList();
            if (extras.Count > 0) about.Add($"They need these too: {Names.List(extras, 30)}.");
            List<string> on = plans.SelectMany(p => _mods.SwitchesOn(p)).Distinct().ToList();
            if (on.Count > 0) about.Add($"This also turns on: {Names.List(on)}.");
            about.Add("Mods run their own code on your computer. Only install ones you trust.");
            yield return Ask($"Update {updates.Count} mod{(updates.Count == 1 ? "" : "s")}?", string.Join("\n\n", about), null, "Cancel", "Update all");
            if (_modalChoice != 1) yield break;

            var failed = new List<string>();
            for (int i = 0; i < updates.Count; i++)
            {
                Package package = updates[i];
                InstallPlan plan = Plan(package, out string problem);
                var fetch = new Fetch { Error = problem };
                // Already fetched for one of the others.
                if (plan != null && plan.Download.Count == 0) continue;
                if (plan != null) yield return Download(plan, package, updates.Count > 1 ? $"Mod {i + 1} of {updates.Count}. " : "", false, fetch);
                if (fetch.Cancelled) break;
                if (plan == null) _mods.Refuse(package);
                if (fetch.Error != null) failed.Add(fetch.Error);
                else if (!Try(() => _mods.Install(plan, fetch.Staged))) failed.Add($"{package.DisplayName}'s update couldn't be saved.");
                Refresh();
            }
            if (failed.Count > 0) yield return Ask("Some mods weren't updated", string.Join("\n\n", failed.Take(5)) + (failed.Count > 5 ? $"\n\nAnd {failed.Count - 5} more." : ""), null, "OK");
        }

        /// <summary>Downloads everything a plan needs, throwing it all away if any of it can't be used.</summary>
        /// <param name="ask">Whether to ask about a mod made for another version of Peglin, or else just refuse it.</param>
        private IEnumerator Download(InstallPlan plan, Package wanted, string progress, bool ask, Fetch fetch)
        {
            for (int i = 0; i < plan.Download.Count && fetch.Error == null && !fetch.Cancelled; i++)
            {
                Package p = plan.Download[i];
                ModService.Staging staging = fetch.Staged[p] = new ModService.Staging();
                InstalledMod have = _mods.InstalledFor(p);
                // A mod something else needs is wanted on, whatever it was before.
                bool stayOff = p == wanted && have != null && !have.Enabled;
                ShowModal("Downloading " + p.DisplayName, "", null, false, "Cancel");
                StartCoroutine(_mods.Stage(p, stayOff, staging));
                while (!staging.Finished)
                {
                    if (_modalChoice == 0) staging.Cancelled = true;
                    _modalText.text = progress + staging.Progress.ToString("P0", System.Globalization.CultureInfo.InvariantCulture);
                    yield return null;
                }
                fetch.Cancelled = _modalChoice == 0;
                HideModal();
                if (fetch.Cancelled) break;
                if (staging.Error != null || staging.Missing == null)
                {
                    fetch.Error = staging.Error ?? $"{p.DisplayName} couldn't be installed.";
                }
                else if (staging.Missing.Count > 0)
                {
                    Plugin.Log.LogWarning($"{p.FullName} {p.Version} uses parts of Peglin that aren't in this version: {string.Join(", ", staging.Missing)}");
                    _mods.Refuse(p);
                    _mods.Refuse(wanted);
                    string problem = $"{p.DisplayName} {p.Version} was made for a different version of Peglin and probably won't work.";
                    if (!ask || p.FullName == Catalogue.OwnPackage)
                    {
                        fetch.Error = problem;
                        break;
                    }
                    yield return Ask("This may not work", problem, p, true, "Cancel", "Use anyway");
                    fetch.Cancelled = _modalChoice != 1;
                }
            }
            if (fetch.Error != null || fetch.Cancelled) _mods.Discard(fetch.Staged.Values);
        }
    }
}
