using System;

namespace PeglinModHub.Core
{
    /// <summary>Something moving from one place to another over 0.3 seconds, slowing down as it arrives.</summary>
    public sealed class Motion
    {
        public const float Duration = 0.3f;

        private float _time;

        public bool Done => _time >= Duration;

        /// <summary>From 0 at the start to 1 at the end.</summary>
        public float Progress
        {
            get
            {
                float left = 1 - Math.Min(1, _time / Duration);
                return 1 - left * left * left;
            }
        }

        /// <summary>A slow frame counts as a short one, so a pause while the list is drawn doesn't skip the movement.</summary>
        public void Step(float seconds) => _time += Math.Max(0, Math.Min(seconds, 1f / 30));
    }

    /// <summary>
    /// An opened mod's details, sliding out from under its row and back in. Only what fits on screen is animated, so a
    /// long description takes no longer than a short one.
    /// </summary>
    public sealed class Fold
    {
        private Motion _motion = new Motion();
        private float _visible, _shownFrom, _liftFrom;

        /// <summary>The details' whole height.</summary>
        public float Full { get; private set; }
        public bool Closing { get; private set; }
        public bool Moving => !_motion.Done;

        /// <summary>How much height it takes up now.</summary>
        public float Shown => _motion.Done ? (Closing ? 0 : Full) : Between(_shownFrom, Closing ? 0 : _visible);

        /// <summary>How far the details are still tucked up under the row.</summary>
        public float Lift => Between(_liftFrom, Closing ? _visible : 0);

        private float Between(float from, float to) => from + (to - from) * _motion.Progress;

        /// <summary>Call whenever the details are drawn: a new height, as when text arrives, is moved to rather than jumped to.</summary>
        public void Resize(float full, float view)
        {
            if (Math.Abs(full - Full) < 1) return;
            bool first = Full == 0;
            float shown = Shown, lift = Lift;
            Full = full;
            _visible = Math.Min(full, view);
            if (Closing) return;
            Start(first ? 0 : shown, first ? _visible : lift);
        }

        public void Close()
        {
            float shown = Shown, lift = Lift;
            Closing = true;
            Start(shown, lift);
        }

        /// <summary>Opens again before it has finished closing.</summary>
        public void Reopen()
        {
            float shown = Shown, lift = Lift;
            Closing = false;
            Start(shown, lift);
        }

        private void Start(float shown, float lift)
        {
            _shownFrom = Math.Min(shown, _visible);
            _liftFrom = Math.Min(lift, _visible);
            _motion = new Motion();
        }

        public void Step(float seconds) => _motion.Step(seconds);
    }
}
