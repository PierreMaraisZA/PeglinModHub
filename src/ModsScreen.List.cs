using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PeglinModHub.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PeglinModHub
{
    /// <summary>The list: sections, rows, the opened row, and the buttons around it.</summary>
    internal sealed partial class ModsScreen
    {
        private const float RowHeight = 228f, RowGap = 12f, HeadingHeight = 84f, ButtonHeight = 63f;
        private const float RowSide = 48f, RowPadding = 42f, IconSize = RowHeight - 2 * RowPadding, RightColumn = 390f, RightLine = 38f;

        // A row is always three lines high: the name, then two of description. They run from the top of the icon's frame to the bottom,
        // and so do the buttons and author on the right.
        private const float NameHeight = 56f, RowNameSize = 76f;

        private RectTransform _content;
        private ScrollRect _scroll;

        private enum RowPage
        {
            About,
            Changelog,
            Settings
        }

        /// <summary>The opened row's mod, or null, and which of its pages is showing.</summary>
        private string _open;
        private RowPage _page;

        private float _height;
        private readonly Dictionary<string, float> _tops = new Dictionary<string, float>();

        /// <summary>Where the next line goes: the sheet, or the part of it below the last opened row.</summary>
        private RectTransform _into;

        /// <summary>Redraws everything, keeping the selection and the scrolling where they were.</summary>
        /// <param name="toTop">Scroll back to the start.</param>
        /// <param name="anchor">A row to keep at the same height on screen, when rows above it may change size.</param>
        /// <param name="slide">Slide the new list in from the right (1) or the left (-1).</param>
        /// <param name="slideHead">Whether the sorting words slide with it.</param>
        private void Refresh(bool toTop = false, string anchor = null, int slide = 0, bool slideHead = false)
        {
            if (TypingSetting && !toTop && slide == 0)
            {
                _redraw = true;
                return;
            }
            GameObject selected = Selected;
            string id = selected != null && (selected.transform.IsChildOf(_content) || selected.transform.IsChildOf(_bar)) ? selected.name : null;
            bool settled = anchor != null && selected == _scrolledFor;
            float scrolled = _content.anchoredPosition.y;
            _drawnWith = _title.font;
            _redraw = false;
            if (toTop || (anchor != null && anchor != _anchor)) _travel = null;
            if (toTop) _anchor = null;
            if (anchor != null && _tops.ContainsKey(anchor))
            {
                _anchor = anchor;
                _anchorOffset = ShownTop(anchor) - scrolled;
            }

            if (slide != 0) StartSlide(slide, slideHead);
            else foreach (RectTransform old in new[] { _head, _sheet }.Where(r => r != null)) Remove(old);
            foreach (RectTransform child in _bar.Cast<RectTransform>().ToList()) Remove(child);
            _head = Container("Head", _content);
            _into = _sheet = Container("Sheet", _content);
            foreach (Details d in _details) d.Window = null;
            _lines.Clear();
            _tops.Clear();
            _height = 0;

            AddLine(BarButton("Installed", TabId(false), new Vector2(0, 1), 300, -34, 210, _browsing ? Ui.Look.Brown : Ui.Look.Green, () => ShowTab(false)),
                BarButton("Browse", TabId(true), new Vector2(0, 1), 522, -34, 170, _browsing ? Ui.Look.Green : Ui.Look.Brown, () => ShowTab(true)),
                _ui.RoundButton(Ui.Place(Ui.Rect("bar|help", _bar), Vector2.one, -576, -34, 64, 64), "?", () => StartCoroutine(Help())));
            if (_browsing) FillBrowse();
            else FillInstalled();
            BuildFooter();

            // Rows that are no longer listed, as while searching, have nothing left to move.
            _details.RemoveAll(d => d.Window == null);
            if (!_details.Any(d => d.Key == _open)) _open = null;
            PlaceDetails();
            if (_anchor == null) ScrollTo(toTop ? 0 : scrolled);
            if (_travel == null && !_details.Any(d => d.Fold.Moving)) _anchor = null;
            // The old list looks as if it hasn't scrolled.
            if (slide != 0) foreach (RectTransform old in _leaving) old.anchoredPosition = new Vector2(0, scrolled - _content.anchoredPosition.y);
            PlaceSlide();

            Wire();
            if (id != null && !_modal.activeSelf) SelectId(id);
            // The same button drawn again is no reason to scroll to it.
            if (settled && id != null && Selected != null && Selected.name == id) _scrolledFor = Selected;
            Highlight(Selected);
        }

        private static string TabId(bool browse) => browse ? "tab|browse" : "tab|installed";

        private Button BarButton(string text, string id, Vector2 from, float x, float y, float width, Ui.Look look, Action onClick, float height = ButtonHeight, float size = Ui.TextSize) =>
            _ui.Button(Ui.Place(Ui.Rect(id, _bar), from, x, y, width, height), text, look, onClick, size);

        private void BuildFooter()
        {
            int changes = _mods.PendingCount;
            Vector2 left = Vector2.zero, right = new Vector2(1, 0);
            var buttons = new List<Selectable> { BarButton("Back", "bar|back", left, 76, 40, 140, Ui.Look.Brown, Close) };
            const float textLeft = 244f, footerSize = 60f;
            if (changes > 0)
            {
                bool restarts = Restarter.CanRestart;
                float width = restarts ? 240 : 310, undo = 66 + width + 16, textRight = undo + 190 + 24;
                string text = changes == 1 ? "1 change is waiting for a restart." : $"{changes} changes are waiting for a restart.";
                _ui.Fitted(Ui.Place(Ui.Rect("Footer", _bar), left, textLeft, 30, _panel.rect.width - textLeft - textRight, 84), text, footerSize, Ui.Ink, TextAlignmentOptions.CaplineRight);
                buttons.Add(BarButton("Undo all", "bar|undo", right, -undo, 40, 190, Ui.Look.Brown, () => Do(_mods.UndoAll)));
                buttons.Add(BarButton(restarts ? "Restart" : "Quit Peglin", "bar|restart", right, -66, 30, width, Ui.Look.Green, Restart, 84, Ui.HeadingSize));
            }
            else
            {
                string text = _mods.ReadOnlyReason ?? (!_browsing && !_loading && _mods.ListError != null ? "Couldn't check Thunderstore for updates." : _browsing ? "Mods are made by players and shared on Thunderstore." : "Any changes are applied when Peglin restarts.");
                _ui.Fitted(Ui.Place(Ui.Rect("Footer", _bar), left, textLeft, 30, _panel.rect.width - textLeft - 80, 84), text, footerSize, Ui.Faded);
            }
            AddLine(buttons.ToArray());
        }

        // ---- what's listed ----

        private void FillInstalled()
        {
            List<KeyValuePair<Section, List<InstalledMod>>> sections = InstalledList.Split(_mods.Installed, _search, _mods.CanUpdate);
            foreach (KeyValuePair<Section, List<InstalledMod>> section in sections)
            {
                bool updates = section.Key == Section.UpdatesReady;
                string count = section.Value.Count + (section.Key == Section.Installed ? $" - {section.Value.Count(m => m.Enabled)} enabled" : "");
                RectTransform heading = Heading(updates ? "Updates ready" : section.Key == Section.Installed ? "Installed" : section.Key == Section.Local ? "Local mods" : "No longer compatible", count);
                if (section.Key == Section.Installed && _mods.ReadOnlyReason == null) AddBulkButtons(heading, section.Value);
                if (updates && _mods.ReadOnlyReason == null && section.Value.Any(ForUpdateAll))
                {
                    AddLine(_ui.Button(Ui.Place(Ui.Rect("list|updateall", heading), new Vector2(1, 0.5f), -10, 0, 220, ButtonHeight), "Update all", Ui.Look.Gold, () => StartCoroutine(UpdateAll())));
                }
                foreach (InstalledMod mod in section.Value) Safely(mod.Key, () => InstalledRow(mod));
            }
            if (sections.Count == 0) AddNote(_mods.Installed.Count == 0 ? "No mods yet. Browse has some to try." : "Nothing matches.");
        }

        /// <summary>Enable, disable and remove all, each only while there's something for it to do.</summary>
        private void AddBulkButtons(RectTransform heading, List<InstalledMod> mods)
        {
            var buttons = new List<Selectable>();
            float right = 10;
            foreach ((ChangeKind kind, string text, float width, Ui.Look look) in new[]
            {
                (ChangeKind.Uninstall, "Remove all", 220f, Ui.Look.Red), (ChangeKind.Disable, "Disable all", 220f, Ui.Look.Brown), (ChangeKind.Enable, "Enable all", 210f, Ui.Look.Green)
            })
            {
                List<InstalledMod> affected = BulkChange.Affected(kind, mods, _mods.ChangeFor, _mods.Installed);
                if (affected.Count == 0) continue;
                buttons.Insert(0, _ui.Button(Ui.Place(Ui.Rect("list|all" + kind, heading), new Vector2(1, 0.5f), -right, 0, width, ButtonHeight), text, look, () =>
                {
                    if (kind == ChangeKind.Enable) Do(() => _mods.ChangeAll(kind, affected));
                    else StartCoroutine(TurnOffAll(affected, kind == ChangeKind.Uninstall));
                }));
                right += width + 12;
            }
            if (buttons.Count > 0) AddLine(buttons.ToArray());
        }

        /// <summary>One mod that can't be shown mustn't take the rest of the list with it.</summary>
        private static void Safely(string key, Action draw)
        {
            try
            {
                draw();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't show {key}: {e}");
            }
        }

        private void InstalledRow(InstalledMod m)
        {
            ChangeKind? pending = _mods.PendingFor(m);
            var buttons = new List<RowAction>();
            string note = null;
            // With nothing to click, whether it's on still has to be said.
            string state = _mods.ReadOnlyReason != null ? (m.Enabled ? "On" : "Off") : null;
            if (pending.HasValue)
            {
                buttons.Add(new RowAction("Undo", "undo", 130, Ui.Look.Brown, () => Do(() => _mods.Undo(m.Key))));
                note = After(pending.Value, m.Package);
            }
            else if (_mods.ReadOnlyReason == null)
            {
                if (!m.IsSelf)
                {
                    buttons.Add(new RowAction("X", "delete", 75, Ui.Look.Red, () => StartCoroutine(TurnOff(m, true))));
                    if (m.Enabled) buttons.Add(new RowAction("On", "toggle", 114, Ui.Look.Green, () => StartCoroutine(TurnOff(m, false))));
                    else buttons.Add(new RowAction("Off", "toggle", 114, Ui.Look.Brown, () => Do(() => _mods.Enable(m))));
                }
                if (_mods.CanUpdate(m)) buttons.Add(new RowAction("Update", "update", 156, Ui.Look.Gold, () => StartCoroutine(Install(m.Package))));
            }
            if (note == null && _mods.CanUpdate(m)) note = $"{m.Package.Version} - {ChangelogTitles.Date(m.Package.Updated)}";

            string about = m.IsSelf ? OwnRelease.About
                : m.Package != null ? m.Package.Description
                : !m.Unlisted ? ""
                : m.Files.All(f => f.Path.StartsWith("patchers/", StringComparison.Ordinal)) ? "A startup helper that other mods use." : "Not on Thunderstore, so it can't be updated from here.";
            AddRow(m.Key, m.Package, m, m.Version, about, buttons, state, note, pending.HasValue);
        }

        private void FillBrowse()
        {
            if (_mods.Index == null)
            {
                AddNote(_loading ? "Getting the list from Thunderstore..." : _mods.ListError ?? "");
                if (!_loading)
                {
                    RectTransform line = Next(ButtonHeight);
                    AddLine(_ui.Button(Ui.Place(Ui.Rect("list|retry", line), new Vector2(0.5f, 0.5f), 0, 0, 210, ButtonHeight), "Try again", Ui.Look.Green, () => StartCoroutine(Load())));
                }
                return;
            }
            SortLine();
            List<Package> list = _mods.Catalogue.Browse(_search, _sort, p => _hideInstalled && _mods.InstalledFor(p) != null);
            foreach (Package p in list) Safely(p.FullName, () => BrowseRow(p));
            if (list.Count == 0) AddNote(_hideInstalled && _mods.Catalogue.Browse(_search, _sort).Count > 0 ? "You already have every mod that matches." : "Nothing matches.");
        }

        private void SortLine()
        {
            RectTransform line = Next(ButtonHeight);
            line.SetParent(_head, false);
            TMP_Text label = _ui.Text(Ui.Place(Ui.Rect("Label", line), new Vector2(0, 0.5f), 10, 0, 200, ButtonHeight), "Sort by", Ui.TextSize, Ui.Faded);
            var words = new List<Selectable>();
            float x = 10 + Width(label) + 14;
            foreach ((SortOrder order, string text) in new[]
            {
                (SortOrder.Latest, "Latest release"), (SortOrder.Popular, "Most popular"), (SortOrder.Name, "A to Z")
            })
            {
                Button word = _ui.Word(Ui.Place(Ui.Rect("sort|" + order, line), new Vector2(0, 0.5f), x, 0, 0, ButtonHeight), text, order == _sort, () => { bool changed = _sort != order; _sort = order; Refresh(true, slide: changed ? 1 : 0); });
                words.Add(word);
                x += ((RectTransform)word.transform).sizeDelta.x + 14;
            }
            words.Add(_ui.Button(Ui.Place(Ui.Rect("list|installed", line), new Vector2(1, 0.5f), -10, 0, 290, ButtonHeight), _hideInstalled ? "Show installed" : "Hide installed", Ui.Look.Brown, () =>
            {
                _hideInstalled = !_hideInstalled;
                Refresh(true, slide: _hideInstalled ? 1 : -1);
            }));
            AddLine(words.ToArray());
        }

        private void BrowseRow(Package p)
        {
            InstalledMod have = _mods.InstalledFor(p);
            ChangeKind? pending = have != null ? _mods.PendingFor(have) : _mods.PendingFor(p);
            var buttons = new List<RowAction>();
            string state = null, note = Downloads(p);
            bool canUpdate = have != null && have.HasUpdate;
            if (pending.HasValue)
            {
                buttons.Add(new RowAction("Undo", "undo", 130, Ui.Look.Brown, () => Do(() => { if (have != null) _mods.Undo(have.Key); else _mods.Undo(p); })));
                note = After(pending.Value, p);
            }
            else if (have != null && !canUpdate)
            {
                state = have.Enabled ? "Installed" : "Installed, but off";
            }
            else if (_mods.ReadOnlyReason == null)
            {
                buttons.Add(have != null ? new RowAction("Update", "update", 156, Ui.Look.Gold, () => StartCoroutine(Install(p))) : new RowAction("Install", "install", 156, Ui.Look.Green, () => StartCoroutine(Install(p))));
            }
            if (canUpdate && !pending.HasValue) note = "You have " + have.Version;
            AddRow(p.FullName, p, have, p.Version, p.Description, buttons, state, note, pending.HasValue);
        }

        private static string Downloads(Package p) => p.Downloads.ToString("N0", CultureInfo.InvariantCulture) + (p.Downloads == 1 ? " download" : " downloads");

        /// <summary>What a waiting change will have done.</summary>
        private static string After(ChangeKind kind, Package package)
        {
            switch (kind)
            {
                case ChangeKind.Install: return "Added after a restart";
                case ChangeKind.Update: return $"{package?.Version} after a restart";
                case ChangeKind.Uninstall: return "Gone after a restart";
                case ChangeKind.Enable: return "On after a restart";
                default: return "Off after a restart";
            }
        }

        // ---- pieces of the list ----

        /// <summary>A button on a row, listed from the right edge inwards.</summary>
        private sealed class RowAction
        {
            public readonly string Text, Id;
            public readonly float Width;
            public readonly Ui.Look Look;
            public readonly Action OnClick;

            public RowAction(string text, string id, float width, Ui.Look look, Action onClick)
            {
                Text = text;
                Id = id;
                Width = width;
                Look = look;
                OnClick = onClick;
            }
        }

        private RectTransform Next(float height, float gap = RowGap)
        {
            RectTransform rect = Ui.Across(Ui.Rect("Line", _into), 0, 0, _height, height);
            _height += height + gap;
            return rect;
        }

        private RectTransform Heading(string text, string count)
        {
            RectTransform line = Next(HeadingHeight, 4);
            TMP_Text label = _ui.Text(Ui.Place(Ui.Rect("Label", line), new Vector2(0, 0.5f), 10, 0, 1000, HeadingHeight), text, Ui.HeadingSize, Ui.Ink);
            float width = label.GetPreferredValues(label.text).x;
            _ui.Fitted(Ui.Place(Ui.Rect("Count", line), new Vector2(0, 0.5f), 10 + width + 20, 0, 560, HeadingHeight), count, Ui.HeadingSize, Ui.Faded);
            return line;
        }

        private void AddNote(string text)
        {
            TMP_Text label = _ui.Text(Ui.Fill(Ui.Rect("Label", Next(200))), text, Ui.TextSize, Ui.Brown, TextAlignmentOptions.Center);
            label.enableWordWrapping = true;
        }

        private void AddRow(string key, Package package, InstalledMod mod, string version, string about, List<RowAction> actions, string state, string note, bool noteMatters)
        {
            string title = Names.OneLine(package != null ? package.DisplayName : mod.DisplayName, 128);
            if (title.Length == 0) title = key;
            about = Names.OneLine(about);
            version = Names.OneLine(version, 40);
            _tops[key] = _height;
            RectTransform rect = Next(RowHeight);
            rect.name = key + "|";
            Button row = _ui.RowButton(rect, () => Toggle(key, package, mod));
            var line = new List<Selectable> { row };

            RawImage picture = _ui.Frame(Ui.Place(Ui.Rect("Icon", rect), new Vector2(0, 0.5f), RowSide, 0, IconSize, IconSize), title.Substring(0, Math.Min(1, title.Length)));
            ShowIcon(picture, package, mod);

            const float left = RowSide + IconSize + 27;
            float room = _scroll.viewport.rect.width - left - RowSide - RightColumn - 24;
            string number = string.IsNullOrEmpty(version) ? "" : " - " + version;
            DateTime? released = package?.ReleasedOn(version);
            string date = released.HasValue ? " - " + ChangelogTitles.Date(released.Value) : "";
            float x = left;
            TMP_Text name = _ui.Fitted(Ui.Place(Ui.Rect("Name", rect), new Vector2(0, 1), x, -RowPadding, room, NameHeight), title, RowNameSize, Ui.Ink);
            TMP_Text numberLabel = _ui.Text(Ui.Place(Ui.Rect("Version", rect), new Vector2(0, 1), 0, -RowPadding, room, NameHeight), number, Ui.TextSize, Ui.Ink);
            TMP_Text dateLabel = _ui.Text(Ui.Place(Ui.Rect("Released", rect), new Vector2(0, 1), 0, -RowPadding, room, NameHeight), date, Ui.TextSize, Ui.Faded);
            // The name gives way first, by shrinking and then being cut short; a very long version is only cut short.
            float numberWidth = Mathf.Min(Width(numberLabel), room * 0.3f), dateWidth = Width(dateLabel);
            if (name.text.Length == 0) name.text = Ui.Drawable(name, key); // nothing the font can draw
            float nameWidth = Mathf.Min(FullWidth(name), room - numberWidth - dateWidth);
            Ui.Along(name, x, nameWidth);
            Ui.Along(numberLabel, x + nameWidth, numberWidth);
            Ui.Along(dateLabel, x + nameWidth + numberWidth, dateWidth);

            float nameInk = 0;
            if (Ui.Letters(name, out float inkTop, out float inkBottom))
            {
                nameInk = inkTop - inkBottom;
                foreach (TMP_Text label in new[] { name, numberLabel, dateLabel }) Ui.Lift(label, -RowPadding - inkTop);
            }
            TMP_Text description = _ui.Text(Ui.Across(Ui.Rect("About", rect), left, RowSide + RightColumn + 24, RowPadding, 400), about, Ui.TextSize, Ui.Brown, TextAlignmentOptions.TopLeft);
            description.enableWordWrapping = true;
            Ui.TwoLines(description, IconSize, nameInk);
            if (Ui.Letters(description, out _, out inkBottom)) Ui.Lift(description, RowPadding - RowHeight - inkBottom);

            float right = RowSide;
            var placed = new List<Selectable>();
            foreach (RowAction a in actions)
            {
                placed.Insert(0, _ui.Button(Ui.Place(Ui.Rect(key + "|" + a.Id, rect), Vector2.one, -right, -RowPadding, a.Width, ButtonHeight), a.Text, a.Look, a.OnClick));
                right += a.Width + 12;
            }
            line.AddRange(placed);
            AddLine(line.ToArray());

            // The buttons stay at the top right and the author at the bottom right, with any note midway between them.
            float bottom = RowHeight - RowPadding - RightLine + 3;
            if (state != null) RightText(rect, state, Ui.Faded, RowPadding + (ButtonHeight - RightLine) / 2);
            if (note != null) RightText(rect, note, noteMatters ? Ui.Warning : Ui.Faded, (RowPadding + ButtonHeight + bottom - RightLine) / 2 + 3);
            if (package != null)
            {
                TMP_Text author = RightText(rect, "by " + package.DisplayOwner, Ui.Leaf, bottom);
                if (Ui.Letters(author, out _, out inkBottom)) Ui.Lift(author, RowPadding - RowHeight - inkBottom);
            }

            Details details = _details.FirstOrDefault(d => d.Key == key);
            if (details != null) AddDetails(details, package, mod);
        }

        /// <summary>How wide a label that shrinks to fit would like to be.</summary>
        private static float FullWidth(TMP_Text label)
        {
            label.enableAutoSizing = false;
            label.fontSize = label.fontSizeMax;
            float width = Width(label);
            label.enableAutoSizing = true;
            return width;
        }

        /// <summary>A little more than it needs, since a label exactly as wide as its text may shorten it.</summary>
        private static float Width(TMP_Text label) => label.text.Length == 0 ? 0 : label.GetPreferredValues(label.text).x + 4;

        private TMP_Text RightText(RectTransform row, string text, Color colour, float top) =>
            _ui.Fitted(Ui.Place(Ui.Rect("Right", row), Vector2.one, -RowSide, -top, RightColumn, RightLine), text, Ui.TextSize, colour, TextAlignmentOptions.CaplineRight);

        private void ShowIcon(RawImage picture, Package package, InstalledMod mod)
        {
            void Show()
            {
                // The row may have been redrawn, or the screen closed, while it was loading.
                if (picture == null) return;
                picture.texture = _mods.Pages.Icon(package, mod);
                picture.enabled = picture.texture != null;
            }

            Show();
            if (!picture.enabled) Plugin.Host.StartCoroutine(_mods.Pages.LoadIcon(package, mod, () => { if (picture != null) Show(); else if (_current != null) _current._redraw = true; }));
        }

        // ---- the opened row ----

        private void Toggle(string key, Package package, InstalledMod mod)
        {
            bool opening = _open != key;
            SetOpen(opening ? key : null);
            if (opening) BringUp(key);
            Refresh(anchor: key);
            if (opening) LoadPage(package, mod);
        }

        /// <summary>Starts closing the opened row, and opening another if there is one.</summary>
        private void SetOpen(string key)
        {
            _details.FirstOrDefault(d => d.Key == _open)?.Fold.Close();
            _open = key;
            if (key == null) return;
            Details again = _details.FirstOrDefault(d => d.Key == key);
            if (again != null) again.Fold.Reopen();
            else _details.Add(new Details { Key = key });
            _page = RowPage.About;
        }

        /// <summary>Closes the opened row from somewhere inside it, going back up to the row if it's out of view.</summary>
        private void CloseOpenRow()
        {
            string key = _open;
            Button row = _lines.Select(l => l[0]).FirstOrDefault(s => s.name == key + "|") as Button;
            if (row == null) return;
            float offset = ShownTop(key) - _content.anchoredPosition.y;
            if (offset < 0)
            {
                _anchor = key;
                _travelFrom = Mathf.Max(offset, -_scroll.viewport.rect.height);
                _travel = new Core.Motion();
            }
            Select(row.gameObject);
            row.onClick.Invoke();
        }

        /// <summary>A link to a mod that's listed here opens that mod; anything else opens in the browser.</summary>
        private void FollowLink(string address)
        {
            string name = PageLink.Mod(address);
            Package package = _mods.Index?.Find(name);
            InstalledMod mod = package != null ? _mods.InstalledFor(package) : _mods.Installed.FirstOrDefault(m => string.Equals(m.Key, name, StringComparison.OrdinalIgnoreCase));
            bool browsable = package != null && _mods.Catalogue.FitOf(package) == Fit.Compatible;
            if (mod == null && !browsable)
            {
                Application.OpenURL(address);
                return;
            }

            // Stays on this list if the mod is on it.
            bool browse = browsable && (mod == null || (_browsing && !_hideInstalled));
            string key = browse ? package.FullName : mod.Key;
            int slide = browse == _browsing ? 0 : browse ? 1 : -1;
            if (slide == 0 && _tops.ContainsKey(key))
            {
                BringUp(key);
            }
            else
            {
                // On the other list, or left out by the search.
                _travel = null;
                _anchor = key;
                _anchorOffset = RowGap;
                _browsing = browse;
                _open = null;
                _details.Clear();
                _search = "";
                _searchBox.SetTextWithoutNotify("");
            }
            if (_open != key) SetOpen(key);
            Refresh(slide: slide, slideHead: slide != 0);
            SelectId(key + "|");
            _scrolledFor = Selected; // it's already on its way there
            LoadPage(package, mod);
        }

        private void ShowPage(string key, Package package, InstalledMod mod, RowPage page)
        {
            _page = page;
            if (page != RowPage.Settings) LoadPage(package, mod);
            Refresh(anchor: key);
        }

        private void LoadPage(Package package, InstalledMod mod) => StartCoroutine(WaitForPage(package, mod, _page == RowPage.Changelog));

        private IEnumerator WaitForPage(Package package, InstalledMod mod, bool changelog)
        {
            ModPages.Page page = _mods.Pages.Find(package, mod, changelog);
            if (page.Loaded) yield break;
            Plugin.Host.StartCoroutine(_mods.Pages.Load(package, mod, changelog));
            while (page.Loading) yield return null;
            // Near the end of the list there may not have been room to bring the row all the way up until its text arrived.
            if (_open != null && _tops.ContainsKey(_open) && _travel == null && (_anchor == _open || Mathf.Abs(_content.anchoredPosition.y - _restedAt) < 1)) BringUp(_open);
            Refresh(anchor: _open);
        }

        private void AddDetails(Details details, Package package, InstalledMod mod)
        {
            string key = details.Key;
            const float side = 45f, inner = 36f;
            float start = _height - RowGap - 18;
            RectTransform window = Ui.Rect("Details", _into);
            window.gameObject.AddComponent<RectMask2D>();
            window.SetAsFirstSibling(); // so the row's rolled ends lie over it
            RectTransform edge = Ui.Rect("Edge", window);
            Ui.Box(edge, Ui.Ink);
            RectTransform box = Ui.Fill(Ui.Rect("Paper", edge), 5, 5, 0, 5);
            Ui.Box(box, Ui.Page);

            ModSettings settings = ModSettings.Of(mod);
            RowPage page = settings == null && _page == RowPage.Settings ? RowPage.About : _page;
            float y = 44, tabs = 0;
            var buttons = new List<Selectable>();
            void Tab(RowPage to, string text, string id, float wide)
            {
                buttons.Add(_ui.Button(Ui.Place(Ui.Rect(key + "|" + id, box), new Vector2(0, 1), inner + tabs, -y, wide, ButtonHeight), text, page == to ? Ui.Look.Green : Ui.Look.Brown, () => ShowPage(key, package, mod, to)));
                tabs += wide + 12;
            }

            Tab(RowPage.About, "About", "about", 150);
            Tab(RowPage.Changelog, "Changelog", "changelog", 220);
            if (settings != null) Tab(RowPage.Settings, "Settings", "settings", 190);
            if (package != null) buttons.Add(_ui.Button(Ui.Place(Ui.Rect(key + "|web", box), Vector2.one, -inner, -y, 210, ButtonHeight), "Web page", Ui.Look.Brown, () => OpenPage(package)));
            AddLine(buttons.ToArray());
            float width = _scroll.viewport.rect.width - 2 * side - 10 - 2 * inner;
            List<string> facts = Facts(package, mod).ToList();
            // The first line of facts sits between the tabs and the web page button.
            float web = package != null ? 210 + 24 : 0;
            _ui.Fitted(Ui.Place(Ui.Rect("Facts", box), Vector2.one, -inner - web, -y, width - web - tabs - 24, ButtonHeight), facts[0], Ui.TextSize, Ui.Faded, TextAlignmentOptions.CaplineRight);
            y += ButtonHeight + 12;
            if (page != RowPage.Settings) foreach (string fact in facts.Skip(1)) y = Paragraph(box, fact, Ui.TextSize, Ui.Faded, inner, width, y) + 2;
            y += 12;

            y = page == RowPage.Settings ? AddSettings(box, key, settings, mod, inner, width, y) : AddPage(box, key, package, mod, page == RowPage.Changelog, inner, width, y);
            y += 24;

            Ui.Across(window, side, side, start, y);
            Ui.Across(edge, 0, 0, 0, y);
            details.Window = window;
            details.Paper = edge;
            details.Top = start;
            details.Fold.Resize(y, _scroll.viewport.rect.height);
            _height = start + y + RowGap + 6;
            // Everything after this moves with it.
            details.Below = _into = Container("Below", _into);
        }

        /// <summary>The mod's description or changelog; returns how far down it ends.</summary>
        private float AddPage(RectTransform box, string key, Package package, InstalledMod mod, bool changelog, float inner, float width, float y)
        {
            ModPages.Page page = _mods.Pages.Find(package, mod, changelog);
            List<Block> blocks = page.Blocks;
            // The page's own title only repeats the row's.
            if (blocks.Count > 0 && blocks[0].Kind == BlockKind.Heading && blocks[0].Level == 1) blocks = blocks.Skip(1).ToList();
            if (blocks.Count == 0)
            {
                string text = page.Failed ? "This couldn't be fetched. Check your internet connection, then close and open it again."
                    : !page.Loaded ? "Fetching..." : changelog ? "This mod has no changelog." : "This mod has no longer description.";
                y = Paragraph(box, text, Ui.TextSize, Ui.Brown, inner, width, y);
            }
            // Named by their place on the page, so the selection stays put when a picture arrives.
            int place = 0;
            foreach (Block block in blocks)
            {
                place++;
                if (block.Kind == BlockKind.Picture)
                {
                    y = AddPicture(box, block.Address, inner, width, y, key + "|picture" + place);
                    continue;
                }
                bool heading = block.Kind == BlockKind.Heading;
                string text = heading && changelog ? ChangelogTitles.For(block.Text, package, mod?.Version) : block.Text;
                float indent = block.Kind == BlockKind.Bullet ? 20 + block.Level * 36 : 0;
                if (heading) y += 12;
                y = Paragraph(box, text, heading ? (block.Level <= 2 ? Ui.NameSize : 56f) : Ui.TextSize, heading ? Ui.Ink : Ui.Brown, inner + indent, width - indent, y, key + "|text" + place, text == block.Text ? block.Links : null);
                y += block.Kind == BlockKind.Bullet ? 4 : 12;
            }
            if (blocks.Count >= Markdown.MaxBlocks - 1) y = Paragraph(box, "The rest is on its web page.", Ui.TextSize, Ui.Faded, inner, width, y, key + "|rest");
            return y;
        }

        private IEnumerable<string> Facts(Package package, InstalledMod mod)
        {
            var facts = new List<string>();
            if (package != null)
            {
                facts.Add(Downloads(package));
                facts.Add(Size(package.FileSize));
            }
            if (mod != null) facts.Add((mod.InstalledHere ? "Downloaded " : "Added ") + ChangelogTitles.Date(mod.Added));
            yield return string.Join(" - ", facts);

            if (package != null)
            {
                List<string> needs = package.Dependencies.Where(d => !Catalogue.IsBepInEx(d.Owner)).Select(d => _mods.Index.Find(d.FullName)?.DisplayName ?? Names.Mod(d.Owner, d.Name)).ToList();
                if (needs.Count > 0) yield return "Needs " + Names.List(needs, 12);
            }
            if (mod == null) yield break;
            List<string> neededBy = InstalledMods.Dependents(mod, _mods.Installed).Select(m => m.DisplayName).ToList();
            if (neededBy.Count > 0) yield return "Needed by " + Names.List(neededBy, 12);
            if (mod.Missing != null && mod.Missing.Count > 0) yield return $"It uses {mod.Missing.Count} part{(mod.Missing.Count == 1 ? "" : "s")} of Peglin that this version doesn't have, so it probably won't work.";
        }

        private static string Size(long bytes) => bytes < 1024 * 1024
            ? Math.Max(1, bytes / 1024) + " KB" : (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";

        private float AddPicture(RectTransform box, string address, float left, float width, float y, string id)
        {
            Picture picture = _mods.Pages.FindPicture(address, () => _redraw = true);
            if (picture.Loading) return Paragraph(box, "Fetching a picture...", Ui.TextSize, Ui.Faded, left, width, y) + 12;
            if (picture.Texture == null) return y; // it couldn't be fetched or isn't a kind that can be shown
            const float edge = 8;
            float scale = PictureFile.Scale(picture.Texture.width, picture.Texture.height, width - edge, 620, 2);
            float height = picture.Texture.height * scale + edge;
            AddLine(Ui.PictureButton(Ui.Place(Ui.Rect(id, box), new Vector2(0, 1), left, -y - 4, picture.Texture.width * scale + edge, height), picture, () => StartCoroutine(Enlarge(picture))));
            return y + height + 24;
        }

        /// <summary>
        /// Wrapped text; returns how far down it ends. One with an id is a stop for keys and controllers, which scroll by
        /// moving through the text; if it has links, those are the stops.
        /// </summary>
        private float Paragraph(RectTransform box, string text, float size, Color colour, float left, float width, float y, string id = null, List<TextLink> links = null)
        {
            RectTransform rect = Ui.Place(Ui.Rect(id ?? "Text", box), new Vector2(0, 1), left, -y, width, 40);
            TMP_Text label = _ui.Text(rect, text, size, colour, TextAlignmentOptions.TopLeft);
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Overflow;
            bool linked = links != null && links.Count > 0;
            if (linked) Ui.ShowLinks(label, text, links);
            float height = label.GetPreferredValues(label.text, width, 30000f).y;
            rect.sizeDelta = new Vector2(width, height);
            List<Selectable> buttons = linked ? Ui.LinkButtons(label, id + "|link", links, FollowLink) : new List<Selectable>();
            // Text too tall to be seen at once needs a stop of its own even if it has links.
            if (id != null && (buttons.Count == 0 || height > _scroll.viewport.rect.height * 0.8f))
            {
                var stop = rect.gameObject.AddComponent<TextStop>();
                stop.transition = Selectable.Transition.None;
                stop.Scroll = down => ScrollThrough(rect, down);
                AddLine(stop);
            }
            if (buttons.Count > 0) AddLine(buttons.ToArray());
            return y + height;
        }
    }
}
