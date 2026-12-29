using System.Collections.Generic;

namespace Disasters.Goo
{
    /// <summary>One group of the goo's one-shots: its files, level, pitch range and reach (plan-goo-sound 3).</summary>
    internal readonly struct GooShotSpec
    {
        internal readonly int First, Count;
        internal readonly float Level, LeastPitch, MostPitch, Near, Far;

        internal GooShotSpec(int first, int count, float level, float leastPitch, float mostPitch, float near, float far)
        {
            First = first; Count = count; Level = level; LeastPitch = leastPitch; MostPitch = mostPitch; Near = near; Far = far;
        }
    }

    /// <summary>How many may start in any second, and how many falls may be heard at once.</summary>
    internal sealed class SoundCaps
    {
        private readonly Queue<double> _shots = new Queue<double>(), _splats = new Queue<double>(), _bursts = new Queue<double>();
        private readonly List<double> _falls = new List<double>();

        private static int Within(Queue<double> starts, double now)
        {
            while (starts.Count > 0 && now - starts.Peek() >= 1) starts.Dequeue();
            return starts.Count;
        }

        /// <summary>Whether one of the group that begins at <paramref name="first"/> may start now; if so it is counted.</summary>
        internal bool Take(int first, double now)
        {
            var own = first == OwnSounds.Burst ? _bursts
                : first == OwnSounds.SplatSmall || first == OwnSounds.SplatMedium || first == OwnSounds.SplatBig ? _splats : null;
            if (own != null && Within(own, now) >= (own == _bursts ? GooSoundRules.MostBursts : GooSoundRules.MostSplats)) return false;
            if (Within(_shots, now) >= GooSoundRules.MostShots && !GooSoundRules.Important(first)) return false;
            _shots.Enqueue(now);
            own?.Enqueue(now);
            return true;
        }

        /// <summary>Whether one more fall would be too many.</summary>
        internal bool FallsFull(double now)
        {
            _falls.RemoveAll(end => end <= now);
            return _falls.Count >= GooSoundRules.MostFalls;
        }

        internal void Fell(double ends) => _falls.Add(ends);
    }

    /// <summary>The choices behind the goo's sounds. No Unity types; every level is a first guess, to be tuned by ear.</summary>
    internal static class GooSoundRules
    {
        /// <summary>One-shots, splats and bursts in any second. Over the first only the blow, bursts and big splats still play.</summary>
        internal const int MostShots = 20, MostSplats = 6, MostBursts = 4, MostFalls = 4, MostBubbles = 3;

        internal static float FallLength = 2.4f, FallReach = 150f;

        // The six the eruption's cues will play.
        internal static GooShotSpec Gurgle(float s) => new GooShotSpec(OwnSounds.Gurgle, 1, 0.35f + 0.35f * s, 1.05f - 0.25f * s, 1.05f - 0.25f * s, 40f, 1200f);
        internal static GooShotSpec Strain(float s) => new GooShotSpec(OwnSounds.Strain, 1, 0.4f + 0.4f * s, 1f - 0.2f * s, 1f - 0.2f * s, 40f, 1200f);
        internal static GooShotSpec Burp(float s) => new GooShotSpec(OwnSounds.Burp, 2, 0.3f + 0.4f * s, 1.15f - 0.3f * s, 1.15f - 0.3f * s, 40f, 1200f);
        internal static readonly GooShotSpec Blow = new GooShotSpec(OwnSounds.Blow, 1, 1f, 1f, 1f, 150f, 3000f);
        /// <summary>Beyond this from the nearest camera the blow is dull.</summary>
        internal const float BlowDull = 600f;

        internal static GooShotSpec Burst(int blobs, bool thin)
        {
            float level = System.Math.Min(0.8f, 0.45f + 0.08f * blobs) * (thin ? 0.75f : 1f);
            return new GooShotSpec(OwnSounds.Burst, 3, level, 0.92f - 0.03f * blobs, 1.08f - 0.03f * blobs, 80f, 2000f);
        }

        // A blob on its way down and where it lands.
        internal static GooShotSpec Fall(GooSize size) =>
            size == GooSize.Big ? new GooShotSpec(OwnSounds.Fall, 1, 0.6f, 0.8f, 0.9f, 15f, 150f)
            : size == GooSize.Small ? new GooShotSpec(OwnSounds.Fall, 1, 0.4f, 1.15f, 1.25f, 15f, 150f)
            : new GooShotSpec(OwnSounds.Fall, 1, 0.5f, 0.95f, 1.05f, 15f, 150f);

        internal static GooShotSpec Splat(GooSize size) =>
            size == GooSize.Big ? new GooShotSpec(OwnSounds.SplatBig, 4, 0.9f, 0.92f, 1.06f, 20f, 350f)
            : size == GooSize.Small ? new GooShotSpec(OwnSounds.SplatSmall, 3, 0.5f, 0.9f, 1.1f, 8f, 120f)
            : new GooShotSpec(OwnSounds.SplatMedium, 3, 0.7f, 0.92f, 1.08f, 12f, 200f);

        /// <summary>A car's trail puddle, and a slip.</summary>
        internal const float TrailLevel = 0.35f, SlipLevel = 0.5f;

        internal static readonly GooShotSpec Splash = new GooShotSpec(OwnSounds.Splash, 2, 0.7f, 0.92f, 1.08f, 15f, 250f);
        internal static readonly GooShotSpec Step = new GooShotSpec(OwnSounds.Step, 6, 0.3f, 0.9f, 1.1f, 3f, 30f);
        internal static readonly GooShotSpec Car = new GooShotSpec(OwnSounds.Car, 2, 0.6f, 0.9f, 1.05f, 8f, 90f);
        internal static readonly GooShotSpec Mop = new GooShotSpec(OwnSounds.Mop, 3, 0.35f, 0.92f, 1.1f, 3f, 30f);

        internal static float StepGap = 0.42f, SlipStepGap = 0.3f, StepSpeed = 1f, MopGap = 0.55f, MopSpeed = 0.5f;
        internal static float RumbleLevel = 0.5f, RumbleIn = 0.5f, RumbleOut = 4f, RumbleSpread = 120f;
        internal static float BubbleLevel = 0.18f, BubbleReach = 25f, BubbleLeast = 1.5f, BubbleSpread = 60f;

        /// <summary>The file of a group to play, never the one of last time. <paramref name="u"/> is in 0 to 1.</summary>
        internal static int Pick(int first, int count, ref int last, double u)
        {
            bool again = last >= first && last < first + count && count > 1;
            int n = again ? count - 1 : count;
            int pick = first + System.Math.Min(n - 1, (int)(u * n));
            if (again && pick >= last) pick++;
            return last = pick;
        }

        /// <summary>Whether a sound this far from the nearest camera is played at all.</summary>
        internal static bool Reaches(double distance, double far) => distance <= far;

        internal static bool Important(int first) => first == OwnSounds.Blow || first == OwnSounds.Burst || first == OwnSounds.SplatBig;

        /// <summary>The rumble's level by distance, before its fade.</summary>
        internal static double Rumble(double distance) => RumbleLevel * (1 - LifeCurve.S(150, 1500, distance));

        /// <summary>A puddle's bubbling: <paramref name="left"/> is the share of it that is left.</summary>
        internal static double Bubble(double distance, double left) =>
            distance >= BubbleReach ? 0 : BubbleLevel * (1 - distance / BubbleReach) * System.Math.Sqrt(System.Math.Max(0, left));

        internal static float BubblePitch(int puddle) => 0.9f + 0.2f * (puddle % 5) / 4f;
    }
}
