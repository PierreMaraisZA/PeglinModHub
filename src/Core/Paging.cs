using System;

namespace PeglinModHub.Core
{
    /// <summary>Reading text that's taller than the screen with a controller, a page at a time.</summary>
    public static class Paging
    {
        /// <summary>
        /// Where to scroll to for the next part of a piece of text, or null if the rest of it is already in view and the
        /// selection should move on. Pages overlap a little, so the reader keeps their place.
        /// </summary>
        /// <param name="top">The text's top, measured down the list.</param>
        /// <param name="scroll">How far down the list the view starts.</param>
        /// <param name="view">The view's height.</param>
        public static float? Next(float top, float bottom, float scroll, float view, bool down)
        {
            float page = view * 0.7f;
            if (down) return bottom > scroll + view + 1 ? Math.Min(scroll + page, bottom - view) : (float?)null;
            return top < scroll - 1 ? Math.Max(scroll - page, top) : (float?)null;
        }
    }
}
