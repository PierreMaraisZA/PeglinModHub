using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PeglinModHub
{
    /// <summary>Text that keys and controllers stop at on the way down a page, scrolling through it first if it's long.</summary>
    internal sealed class TextStop : Selectable
    {
        /// <summary>Scrolls down (true) or up through the text; false if there's no more of it that way.</summary>
        internal Func<bool, bool> Scroll;

        public override void OnMove(AxisEventData move)
        {
            bool down = move.moveDir == MoveDirection.Down;
            if ((down || move.moveDir == MoveDirection.Up) && Scroll != null && Scroll(down)) return;
            base.OnMove(move);
        }
    }
}
