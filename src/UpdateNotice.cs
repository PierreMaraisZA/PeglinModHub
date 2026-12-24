using PeglinModHub.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PeglinModHub
{
    /// <summary>Shows a flickering "Updates available" button beside the main menu's Mods entry while any mod has an update.</summary>
    internal sealed class UpdateNotice : MonoBehaviour
    {
        /// <summary>The menu is laid out at 512 units across, and the Mods screen's buttons at 1920.</summary>
        private const float Size = 512f / 1920f;

        private const float Gap = 9f;

        private static readonly Color Ember = new Color(1f, 0.72f, 0.5f);

        private RectTransform _button;
        private CanvasGroup _group;
        private Image _image;
        private Motion _appear;
        private float _nextLook;

        private void Update()
        {
            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + 0.25f;
                Look();
            }
            if (_button == null || !_button.gameObject.activeSelf) return;
            _appear.Step(Time.unscaledDeltaTime);
            float glow = Flame.Glow(Time.unscaledTime);
            _group.alpha = _appear.Progress * (0.6f + 0.4f * glow);
            _image.color = Color.Lerp(Ember, Color.white, glow);
            // Taller more than wider, as a flame is.
            _button.localScale = new Vector3(Size * (0.98f + 0.04f * glow), Size * (0.94f + 0.12f * glow), 1);
        }

        private void Look()
        {
#if PREVIEW_NOTICE
            const bool show = true;
#else
            bool show = Plugin.Mods.UpdatesWaiting;
#endif
            if (show && _button == null) Make();
            if (_button == null) return;
            if (show && !_button.gameObject.activeSelf) _appear = new Motion();
            _button.gameObject.SetActive(show);
            // The font can be changed while the menu is open.
            TMP_Text word = transform.GetComponentInChildren<TMP_Text>();
            if (word != null) _button.anchoredPosition = new Vector2(word.preferredWidth / 2 + Gap, 0);
        }

        private void Make()
        {
            RectTransform rect = Ui.Rect("PeglinModHub_Updates", transform);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0, 0.5f);
            rect.sizeDelta = new Vector2(400, 66);
            var button = new Ui().Button(rect, "Updates available", Ui.Look.Gold, () => ModsScreen.Open(gameObject));
            // Mods does the same thing, so keys and controllers don't need to stop here too.
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            _group = rect.gameObject.AddComponent<CanvasGroup>();
            _image = rect.GetComponent<Image>();
            _appear = new Motion();
            _button = rect;
        }
    }
}
