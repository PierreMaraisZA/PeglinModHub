using System;

namespace PeglinModHub.Core
{
    /// <summary>Spacing a row's name and description out over the height of its icon.</summary>
    public static class RowText
    {
        /// <summary>
        /// How far apart the description's two lines should be for the gap between them to look the same as the gap under
        /// the name. Never closer than the font's own spacing, nor so far apart that they stop reading as one text.
        /// </summary>
        /// <param name="height">From the top of the name to the bottom of the description.</param>
        /// <param name="name">The height of the name's letters.</param>
        /// <param name="below">How far the last line's letters reach below the line.</param>
        /// <param name="natural">The font's own spacing between lines.</param>
        public static float LinePitch(float height, float name, float below, float natural) =>
            Math.Max(natural, Math.Min(natural * 1.4f, (height - name - below) / 2));
    }
}
