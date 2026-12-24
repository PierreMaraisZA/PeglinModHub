using System.Collections.Generic;
using System.Linq;
using PeglinModHub.Core;
using UnityEngine;

namespace PeglinModHub
{
    /// <summary>Movement: lists sliding across, details sliding out from under their row, and pop-ups appearing.</summary>
    internal sealed partial class ModsScreen
    {
        /// <summary>A row's details as drawn: a window that grows, the paper sliding down in it, and everything below.</summary>
        private sealed class Details
        {
            public string Key;
            public readonly Fold Fold = new Fold();
            public RectTransform Window, Paper, Below;

            /// <summary>Where it starts in the list, with everything open.</summary>
            public float Top;

            /// <summary>Height not shown yet, which everything below is moved up by.</summary>
            public float Hidden => Fold.Full - Fold.Shown;
        }

        // The current list is in _sheet, except the sorting words, which are in _head and stay put when only the list changes.
        private RectTransform _head, _sheet;
        private readonly List<RectTransform> _leaving = new List<RectTransform>();
        private Core.Motion _slide;
        private int _slideFrom;
        private bool _slideHead;

        private readonly List<Details> _details = new List<Details>();
        private string _anchor;
        private float _anchorOffset;

        // While a row that was just opened is brought to the top of the list, the anchored row moves there instead of staying put.
        private Core.Motion _travel;
        private float _travelFrom;

        /// <summary>Where the list was scrolled to when the last movement ended; anywhere else means the player has scrolled since.</summary>
        private float _restedAt = -1;

        private Core.Motion _modalMotion;

        private static RectTransform Container(string name, Transform parent) => Ui.Across(Ui.Rect(name, parent), 0, 0, 0, 0);

        /// <summary>The list's height as it is now, part-way through any movement.</summary>
        private float ShownHeight => _height - _details.Sum(d => d.Hidden);

        private float ShownTop(string key) => _tops[key] - _details.Where(d => d.Top < _tops[key]).Sum(d => d.Hidden);

        /// <summary>Sets the old list moving off as the new one comes on.</summary>
        /// <param name="from">The side the new list comes from: 1 is the right, -1 the left.</param>
        /// <param name="head">Whether the sorting words move too.</param>
        private void StartSlide(int from, bool head)
        {
            EndSlide();
            foreach (RectTransform old in new[] { _sheet, head ? _head : null })
            {
                if (old == null) continue;
                // It can still be seen, but not clicked.
                old.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                _leaving.Add(old);
            }
            if (!head && _head != null) Remove(_head);
            _slide = new Core.Motion();
            _slideFrom = from;
            _slideHead = head;
        }

        private void EndSlide()
        {
            foreach (RectTransform old in _leaving) Remove(old);
            _leaving.Clear();
            _slide = null;
            PlaceSlide();
        }

        private static void Remove(RectTransform rect)
        {
            rect.gameObject.SetActive(false);
            Destroy(rect.gameObject);
        }

        private void PlaceSlide()
        {
            float width = _scroll.viewport.rect.width + 60;
            float x = _slide != null ? _slideFrom * width * (1 - _slide.Progress) : 0;
            if (_sheet != null) _sheet.anchoredPosition = new Vector2(x, 0);
            if (_head != null) _head.anchoredPosition = new Vector2(_slideHead ? x : 0, 0);
            foreach (RectTransform old in _leaving) old.anchoredPosition = new Vector2(x - _slideFrom * width, old.anchoredPosition.y);
        }

        private void PlaceDetails()
        {
            foreach (Details d in _details.Where(d => d.Window != null))
            {
                d.Window.sizeDelta = new Vector2(d.Window.sizeDelta.x, d.Fold.Shown);
                d.Paper.anchoredPosition = new Vector2(0, d.Fold.Lift);
                d.Below.anchoredPosition = new Vector2(0, d.Hidden);
            }
            _content.sizeDelta = new Vector2(0, ShownHeight);
            if (_travel != null) _anchorOffset = Mathf.Lerp(_travelFrom, RowGap, _travel.Progress);
            // The clicked row stays where it is, whatever opens or closes above it.
            if (_anchor != null && _tops.ContainsKey(_anchor)) ScrollTo(ShownTop(_anchor) - _anchorOffset);
        }

        /// <summary>Starts moving a row to the top of the list, so what's opened under it can be seen.</summary>
        private void BringUp(string key)
        {
            _scroll.StopMovement();
            _anchor = key;
            _travelFrom = ShownTop(key) - _content.anchoredPosition.y;
            _travel = new Core.Motion();
        }

        private void ScrollTo(float y) =>
            _content.anchoredPosition = new Vector2(0, Mathf.Clamp(y, 0, Mathf.Max(0, ShownHeight - _scroll.viewport.rect.height)));

        private void Animate()
        {
            float seconds = Time.unscaledDeltaTime;
            if (_slide != null)
            {
                _slide.Step(seconds);
                if (_slide.Done) EndSlide();
                else PlaceSlide();
            }
            if (_modalMotion != null)
            {
                _modalMotion.Step(seconds);
                PlaceModal();
                if (_modalMotion.Done) _modalMotion = null;
            }
            if (_travel == null && !_details.Any(d => d.Fold.Moving)) return;
            _travel?.Step(seconds);
            foreach (Details d in _details) d.Fold.Step(seconds);
            PlaceDetails();
            if (_travel != null && _travel.Done) _travel = null;
            if (_travel != null || _details.Any(d => d.Fold.Moving)) return;
            _anchor = null;
            _restedAt = _content.anchoredPosition.y;
            if (_details.RemoveAll(d => d.Fold.Closing) > 0) Refresh();
        }

        private void PlaceModal()
        {
            float progress = _modalMotion != null ? _modalMotion.Progress : 1;
            _modalWindow.localScale = Vector3.one * Mathf.Lerp(0.85f, 1, progress);
            _modalFade.alpha = progress;
        }
    }
}
