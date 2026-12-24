using System;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PeglinModHub
{
    /// <summary>A text box that can be passed over with keys or a controller: it only takes typing once it's clicked, or Enter is pressed on it.</summary>
    internal sealed class SettingField : TMP_InputField
    {
        /// <summary>Called with the text once typing ends, unless it was ended with Esc.</summary>
        internal Action<string> Typed;
        private bool _typing;

        // The usual box starts typing as soon as it's selected.
        public override void OnSelect(BaseEventData eventData)
        {
        }

        private void Update()
        {
            if (_typing && !isFocused && !wasCanceled) Typed?.Invoke(text);
            _typing = isFocused;
        }
    }

    /// <summary>Makes a - or + button keep going while it's held.</summary>
    internal sealed class StepButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private const float Wait = 0.45f, Interval = 0.08f;

        /// <summary>Moves one step; false to stop.</summary>
        internal Func<bool> Step;

        /// <summary>Called when it's let go or clicked, so what depends on the value can be redrawn.</summary>
        internal Action Done;
        internal Player Player;

        private bool _pointer, _held, _repeated;
        private float _next;

        internal void Click()
        {
            // Letting go after holding isn't another click.
            if (!_repeated) Step();
            _repeated = false;
            Done();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _pointer = eventData.button == PointerEventData.InputButton.Left;
            _repeated = false;
        }

        public void OnPointerUp(PointerEventData eventData) => _pointer = false;

        public void OnPointerExit(PointerEventData eventData) => _pointer = false;

        private void Update()
        {
            bool submit = !_pointer && Player != null && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject && Player.GetButton("UISubmit");
            bool held = _pointer || submit;
            if (held && !_held) _next = Time.unscaledTime + Wait;
            if (!held && _held && _repeated)
            {
                // A pointer's click comes before this; a key's came at the start.
                _repeated = false;
                Done();
            }
            _held = held;
            if (!held || Time.unscaledTime < _next) return;
            _repeated = true;
            _next = Time.unscaledTime + Interval;
            if (!Step()) _next = float.MaxValue;
        }
    }
}
