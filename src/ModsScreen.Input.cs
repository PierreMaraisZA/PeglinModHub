using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using PeglinModHub.Core;
using PeglinUI.ControllerSupport;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PeglinModHub
{
    /// <summary>Pop-ups, and getting around with keys or a controller.</summary>
    internal sealed partial class ModsScreen
    {
        private GameObject _modal;
        private RectTransform _modalWindow;
        private CanvasGroup _modalFade;
        private TMP_Text _modalTitle, _modalText;
        private readonly List<Selectable> _modalButtons = new List<Selectable>();
        private int _modalChoice;

        /// <summary>A step of something is using the pop-up. It stays open for a moment between steps, so the next one only changes what it says.</summary>
        private bool _modalBusy;
        private int _modalCloseFrame;
        private float _modalReady;
        private string _beforeModal;

        /// <summary>Everything that can be selected, line by line down the screen, each from left to right.</summary>
        private readonly List<Selectable[]> _lines = new List<Selectable[]>();
        private GameObject _outlined;
        private GameObject _scrolledFor;
        private bool _wasTyping;

        /// <summary>Icons or pictures have arrived since the list was drawn. Several are shown at once.</summary>
        private bool _redraw;
        private float _nextRedraw;

        // ---- pop-up ----

        private void BuildModal()
        {
            RectTransform shade = Ui.Fill(Ui.Rect("Modal", transform));
            Ui.Box(shade, new Color(0.04f, 0.05f, 0.09f, 0.72f));
            _modal = shade.gameObject;
            _modalFade = _modal.AddComponent<CanvasGroup>();
            _modalWindow = Ui.Place(Ui.Rect("Window", shade), new Vector2(0.5f, 0.5f), 0, 0, 1240, 700);
            _ui.NotePanel(_modalWindow);
            _modalTitle = _ui.Fitted(Ui.Across(Ui.Rect("Title", _modalWindow), 90, 90, 56, 80), "", 81f, Ui.Ink);
            _modalText = _ui.Fitted(Ui.Fill(Ui.Rect("Text", _modalWindow), 90, 90, 146, 156), "", Ui.TextSize, Ui.Brown, TextAlignmentOptions.TopLeft);
            _modalText.enableWordWrapping = true;
            _modal.SetActive(false);
        }

        private IEnumerator Ask(string title, string text, Package page, params string[] options) => Ask(title, text, page, false, options);

        /// <summary>Shows a question and waits; <see cref="_modalChoice"/> is then the option picked, 0 being the way out.</summary>
        /// <param name="page">A mod whose web page to offer, or null.</param>
        /// <param name="risky">Whether the way out is the option to favour.</param>
        private IEnumerator Ask(string title, string text, Package page, bool risky, params string[] options)
        {
            // One at a time: a second question waits for the first to be answered.
            while (_modalBusy) yield return null;
            ShowModal(title, text, page, risky, options);
            while (_modalChoice < 0) yield return null;
            HideModal();
        }

        /// <summary>Shows a picture as big as the screen allows, until anything is clicked or pressed.</summary>
        private IEnumerator Enlarge(Picture picture)
        {
            while (_modalBusy) yield return null;
            if (picture.Texture == null) yield break;
            ShowModal("", "", null, false, "OK");
            _modalWindow.gameObject.SetActive(false);
            Rect screen = ((RectTransform)transform).rect;
            float scale = PictureFile.Scale(picture.Texture.width, picture.Texture.height, screen.width - 120, screen.height - 80, 4);
            RectTransform cover = Ui.Fill(Ui.Rect("Enlarged", _modal.transform));
            Button close = Ui.PictureButton(Ui.Place(Ui.Rect("Picture", cover), new Vector2(0.5f, 0.5f), 0, 0, picture.Texture.width * scale + 8, picture.Texture.height * scale + 8), picture, () => _modalChoice = 0);
            // Clicking beside it closes it too.
            var around = cover.gameObject.AddComponent<Button>();
            around.targetGraphic = Ui.Box(cover, Color.clear);
            around.transition = Selectable.Transition.None;
            around.navigation = new Navigation { mode = Navigation.Mode.None };
            around.onClick.AddListener(() => _modalChoice = 0);
            close.navigation = new Navigation { mode = Navigation.Mode.None };
            _modalButtons.Insert(0, close);
            Select(close.gameObject);
            while (_modalChoice < 0) yield return null;
            _modalButtons.Remove(close);
            Destroy(cover.gameObject);
            _modalWindow.gameObject.SetActive(true);
            CloseModal();
        }

        private void ShowModal(string title, string text, Package page, bool risky, params string[] options)
        {
            GameObject selected = Selected;
            if (!_modal.activeSelf)
            {
                _beforeModal = selected != null ? selected.name : null;
                _modalMotion = new Core.Motion();
                PlaceModal();
            }
            // Its buttons can appear under the pointer, so a click meant for what was there, or a double-click, mustn't answer it.
            _modalReady = Time.unscaledTime + 0.4f;
            _modalBusy = true;
            _modalChoice = -1;
            _modal.SetActive(true);
            _modalText.richText = false;
            _modalTitle.text = Ui.Drawable(_modalTitle, Names.OneLine(title, 100));
            _modalText.text = Ui.Drawable(_modalText, text);

            foreach (Selectable old in _modalButtons)
            {
                old.gameObject.SetActive(false);
                Destroy(old.gameObject);
            }
            _modalButtons.Clear();
            float x = 84;
            for (int i = options.Length - 1; i >= 0; i--)
            {
                int choice = i;
                Ui.Look look = options.Length == 1 || (i == 0) == risky ? Ui.Look.Green : Ui.Look.Brown;
                float width = Mathf.Max(170, 70 + options[i].Length * 19);
                _modalButtons.Insert(0, _ui.Button(Ui.Place(Ui.Rect("Choice", _modalWindow), new Vector2(1, 0), -x, 62, width, 66), options[i], look, () => { if (Time.unscaledTime >= _modalReady) _modalChoice = choice; }));
                x += width + 16;
            }
            Selectable first = _modalButtons[0];
            if (page != null) _modalButtons.Insert(0, _ui.Button(Ui.Place(Ui.Rect("Web", _modalWindow), Vector2.zero, 84, 62, 220, 66), "Web page", Ui.Look.Brown, () => OpenPage(page)));
            for (int i = 0; i < _modalButtons.Count; i++) Link(_modalButtons[i], null, null, At(_modalButtons, i - 1), At(_modalButtons, i + 1));
            Select(first.gameObject);
        }

        /// <summary>Done with the pop-up. It closes unless the next step uses it straight away.</summary>
        private void HideModal()
        {
            _modalBusy = false;
            _modalCloseFrame = Time.frameCount + 2;
        }

        private void CloseModal()
        {
            _modalBusy = false;
            _modal.SetActive(false);
            SelectId(_beforeModal);
        }

        // ---- keyboard and controller ----

        private void AddLine(params Selectable[] line) => _lines.Add(line);

        private static void Link(Selectable s, Selectable up, Selectable down, Selectable left, Selectable right) =>
            s.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down, selectOnLeft = left, selectOnRight = right };

        private void Wire()
        {
            for (int l = 0; l < _lines.Count; l++)
            {
                Selectable[] line = _lines[l];
                for (int i = 0; i < line.Length; i++)
                {
                    // Up from the top goes to the buttons at the bottom, which are a long way down past every mod.
                    Link(line[i], Across(line, i, _lines[l > 0 ? l - 1 : _lines.Count - 1]), l + 1 < _lines.Count ? Across(line, i, _lines[l + 1]) : null, At(line, i - 1), At(line, i + 1));
                }
            }
        }

        /// <summary>From a line's first item to the next line's first; from its buttons, which are lined up on the right, to the one above or below.</summary>
        private static Selectable Across(Selectable[] from, int i, Selectable[] to) =>
            i == 0 ? to[0] : to[Mathf.Clamp(to.Length - (from.Length - i), Math.Min(1, to.Length - 1), to.Length - 1)];

        private static Selectable At(IReadOnlyList<Selectable> list, int i) => i >= 0 && i < list.Count ? list[i] : null;

        /// <summary>Selects by name, or else that mod's row, or else the current tab.</summary>
        private void SelectId(string id)
        {
            Selectable Find(string name) => _lines.SelectMany(l => l).FirstOrDefault(s => s.name == name);

            Selectable found = id == null ? null : Find(id) ?? Find(id.Substring(0, id.IndexOf('|') + 1));
            Select((found != null ? found : _lines[0][_browsing ? 1 : 0]).gameObject);
        }

        /// <summary>A frame later, so the Enter that ended typing doesn't open the row too.</summary>
        private IEnumerator SelectFirstRow()
        {
            yield return null;
            Selectable first = _lines.Select(l => l[0]).FirstOrDefault(s => s.name.EndsWith("|", StringComparison.Ordinal));
            SelectId(first != null ? first.name : null);
        }

        private static GameObject Selected => EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

        /// <summary>Whether an arrow key or a stick is being used.</summary>
        private bool Steering => Mathf.Abs(_player.GetAxis("UIVertical")) > 0.5f || Mathf.Abs(_player.GetAxis("UIHorizontal")) > 0.5f;

        private static void Select(GameObject target)
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(target);
        }

        private void Update()
        {
            if (_screen.x != Screen.width || _screen.y != Screen.height)
            {
                FitToScreen();
                Refresh();
            }
            else if (_title.font != _drawnWith)
            {
                Refresh();
            }
            // Not in the middle of a click, which would be lost along with its button.
            else if (_redraw && !TypingSetting && Time.unscaledTime >= _nextRedraw && !Rewired.ReInput.controllers.Mouse.GetButton(0))
            {
                _nextRedraw = Time.unscaledTime + 0.2f;
                Refresh(anchor: _open);
            }
            Animate();
            if (_modal.activeSelf && !_modalBusy && Time.frameCount >= _modalCloseFrame) CloseModal();
            GameObject selected = Selected;
            Highlight(selected);

            // Picking up a controller while typing leaves the box, which it couldn't otherwise.
            TMP_InputField box = Typing();
            if (box != null && _player != null && !_modal.activeSelf && ControllerInputManager.primaryInputType == InputType.Controller && Steering)
            {
                box.DeactivateInputField();
                if (box == _searchBox) SelectId(null);
            }

            bool typing = _searchBox.isFocused || TypingSetting;
            bool wasTyping = _wasTyping;
            _wasTyping = typing;
            // Esc while typing only leaves the box.
            if (typing || wasTyping || _player == null) return;

            if (selected == null || !selected.activeInHierarchy || !selected.transform.IsChildOf(_modal.activeSelf ? _modal.transform : transform))
            {
                // Clicking empty space drops the selection; pick it up again when keys or a controller are used. With a
                // controller that has to be at once, because the game then selects Play on the menu underneath.
                if (!ControllerInputManager.IsPointerBased || Steering)
                {
                    if (_modal.activeSelf) Select(_modalButtons[0].gameObject);
                    else SelectId(null);
                }
            }
            bool cancel = _player.GetButtonDown("UICancel");
            if (cancel || _player.GetButtonDown("Pause"))
            {
                if (_modal.activeSelf) _modalChoice = 0;
                // From an opened mod, however far down its description, this is the quick way back to the list.
                else if (cancel && ControllerInputManager.primaryInputType == InputType.Controller && _open != null && selected != null
                    && selected.name.StartsWith(_open + "|", StringComparison.Ordinal) && selected.transform.IsChildOf(_content)) CloseOpenRow();
                else Close();
            }
        }

        /// <summary>Scrolls a page through text that doesn't fit the view; false if there's no more of it that way.</summary>
        private bool ScrollThrough(RectTransform text, bool down)
        {
            Extent(text, out float top, out float bottom);
            float? y = Paging.Next(top, bottom, _content.anchoredPosition.y, _scroll.viewport.rect.height, down);
            if (y == null) return false;
            _scroll.StopMovement();
            ScrollTo(y.Value);
            return true;
        }

        /// <summary>Where something is, measured down the list.</summary>
        private void Extent(RectTransform rect, out float top, out float bottom)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            top = -_content.InverseTransformPoint(corners[1]).y;
            bottom = -_content.InverseTransformPoint(corners[0]).y;
        }

        private void Highlight(GameObject selected)
        {
            if (selected == _outlined) return;
            Mark(_outlined, false);
            _outlined = selected != null && selected.transform.IsChildOf(transform) ? selected : null;
            Mark(_outlined, true);
        }

        private static void Mark(GameObject target, bool on)
        {
            if (target == null) return;
            if (target.TryGetComponent(out Outline outline)) outline.enabled = on;
            // Text that's only a stop for scrolling darkens instead.
            else if (target.TryGetComponent(out TMP_Text text)) text.color = on || text.fontSize > Ui.TextSize ? Ui.Ink : Ui.Brown;
        }

        private void LateUpdate()
        {
            GameObject selected = Selected;
            if (selected == _scrolledFor) return;
            if (_anchor != null)
            {
                // A row that's opening or closing is already being kept in view; anything else waits until it's done.
                if (selected != null && selected.name == _anchor + "|") _scrolledFor = selected;
                return;
            }
            _scrolledFor = selected;
            // With a mouse, the wheel is in charge.
            if (selected == null || ControllerInputManager.IsPointerBased || !selected.transform.IsChildOf(_content)) return;

            // A row's buttons bring the whole row into view.
            var rect = (RectTransform)selected.transform;
            if (rect.parent is RectTransform parent && parent.name.EndsWith("|", StringComparison.Ordinal)) rect = parent;
            Extent(rect, out float top, out float bottom);
            float view = _scroll.viewport.rect.height;
            // The first thing in the list brings its heading with it, and so does the first after any other heading.
            top = top < 2 * HeadingHeight ? 0 : top - HeadingHeight;
            float y = Mathf.Min(Mathf.Max(_content.anchoredPosition.y, bottom + RowGap - view), top);
            _scroll.StopMovement();
            ScrollTo(y);
        }
    }
}
