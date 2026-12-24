using System;

namespace PeglinModHub.Core
{
    /// <summary>A glow that swells and sinks slowly with a quicker flicker on top, like a flame.</summary>
    public static class Flame
    {
        /// <summary>How bright it is at a time in seconds, from 0 to 1. The quick part is kept faint, so it never flashes.</summary>
        public static float Glow(float time)
        {
            double slow = 0.5 + 0.5 * Math.Sin(time * 2.1);
            double quick = (Math.Sin(time * 11.3) + 0.6 * Math.Sin(time * 17.9 + 1.3) + 0.3 * Math.Sin(time * 29.3 + 0.4)) / 1.9;
            return (float)Math.Max(0, Math.Min(1, 0.2 + 0.6 * slow + 0.2 * quick));
        }
    }
}
