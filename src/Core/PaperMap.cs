namespace PeglinModHub.Core
{
    /// <summary>
    /// Makes a small pixel picture bigger without stretching it: the ends stay as they are and the middle repeats, every
    /// other time backwards so that no seam shows.
    /// </summary>
    public static class PaperMap
    {
        /// <summary>Which of the picture's pixels to draw at <paramref name="i"/>, along one direction.</summary>
        /// <param name="size">The length wanted.</param>
        /// <param name="source">The picture's own length.</param>
        /// <param name="start">How much of its start never repeats.</param>
        /// <param name="end">How much of its end never repeats.</param>
        public static int Source(int i, int size, int source, int start, int end)
        {
            int middle = source - start - end;
            // Too small for both ends: some of each.
            if (size <= start + end || middle <= 0) return i < size / 2 ? System.Math.Min(i, source - 1) : System.Math.Max(0, source - (size - i));
            if (i < start) return i;
            if (i >= size - end) return source - (size - i);
            int step = (i - start) % (2 * middle);
            return start + (step < middle ? step : 2 * middle - 1 - step);
        }
    }
}
