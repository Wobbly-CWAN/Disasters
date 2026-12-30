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

    /// <summary>A place that bubbles, or could: <see cref="Away"/> is from the nearest player, <see cref="Player"/>.</summary>
    internal struct BubbleSpot
    {
        internal double X, Y, Z, Away;
        internal int Player;
        /// <summary>For one a source holds: it is one, and it is fading out to be free.</summary>
        internal bool Used, Leaving;
    }

    /// <summary>The choices behind the goo's sounds. No Unity types; every level is a first guess, to be tuned by ear.</summary>
    internal static class GooSoundRules
    {
        /// <summary>One-shots, splats and bursts in any second. Over the first only the blow, bursts and big splats still play.</summary>
        internal const int MostShots = 20, MostSplats = 6, MostBursts = 4, MostFalls = 4, MostBubbles = 3;

        internal static float FallLength = 2.4f, FallReach = 150f;

        // The six the eruption's cues will play.
        internal static GooShotSpec Gurgle(float s) => new GooShotSpec(OwnSounds.Gurgle, 1, 0.5f + 0.4f * s, 1.05f - 0.25f * s, 1.05f - 0.25f * s, 40f, 1200f);
        internal static GooShotSpec Strain(float s) => new GooShotSpec(OwnSounds.Strain, 1, 0.55f + 0.45f * s, 1f - 0.2f * s, 1f - 0.2f * s, 40f, 1200f);
        internal static GooShotSpec Burp(float s) => new GooShotSpec(OwnSounds.Burp, 2, 0.45f + 0.45f * s, 1.1f - 0.25f * s, 1.1f - 0.25f * s, 40f, 1200f);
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
            size == GooSize.Big ? new GooShotSpec(OwnSounds.Fall, 1, 1f, 0.8f, 0.9f, 15f, 150f)
            : size == GooSize.Small ? new GooShotSpec(OwnSounds.Fall, 1, 0.7f, 1.15f, 1.25f, 15f, 150f)
            : new GooShotSpec(OwnSounds.Fall, 1, 0.85f, 0.95f, 1.05f, 15f, 150f);

        internal static GooShotSpec Splat(GooSize size) =>
            size == GooSize.Big ? new GooShotSpec(OwnSounds.SplatBig, 4, 1f, 0.92f, 1.06f, 20f, 350f)
            : size == GooSize.Small ? new GooShotSpec(OwnSounds.SplatSmall, 3, 0.5f, 0.9f, 1.1f, 8f, 120f)
            : new GooShotSpec(OwnSounds.SplatMedium, 3, 0.7f, 0.92f, 1.08f, 12f, 200f);

        /// <summary>A car's trail puddle, and a slip.</summary>
        internal const float TrailLevel = 0.35f, SlipLevel = 0.5f;
        /// <summary>A falling thing's landing near a player.</summary>
        internal const float LandLevel = TrailLevel;

        internal static readonly GooShotSpec Splash = new GooShotSpec(OwnSounds.Splash, 2, 0.5f, 0.92f, 1.08f, 15f, 250f);
        internal static readonly GooShotSpec Step = new GooShotSpec(OwnSounds.Step, 6, 0.38f, 0.9f, 1.1f, 3f, 30f);
        internal static readonly GooShotSpec Car = new GooShotSpec(OwnSounds.Car, 2, 0.45f, 0.9f, 1.05f, 8f, 90f);
        internal static readonly GooShotSpec Mop = new GooShotSpec(OwnSounds.Mop, 3, 0.3f, 0.92f, 1.1f, 3f, 30f);

        internal static float StepGap = 0.42f, SlipStepGap = 0.3f, StepSpeed = 1f, MopGap = 0.55f, MopSpeed = 0.5f;
        internal static float RumbleLevel = 0.12f, RumbleIn = 0.5f, RumbleOut = 4f, RumbleSpread = 120f;
        internal static float BubbleLevel = 0.18f, BubbleReach = 25f, BubbleLeast = 1.5f, BubbleSpread = 60f;

        /// <summary>The sources on the goo masses: at most so many round one player, and in all with several.</summary>
        internal const int MostMassesEach = 4, MostMasses = 6;

        internal static float MassLevel = RumbleLevel, MassMost = BubbleLevel, MassStep = 0.012f, MassNear = 4f, MassFar = 45f,
            MassGone = 50f, MassApart = 12f, MassFade = 0.5f, MassLook = 1f;

        /// <summary>A mass's level by the pieces of goo at it, before distance and fade.</summary>
        internal static double MassVolume(int pieces) => System.Math.Min(MassMost, MassLevel + MassStep * System.Math.Max(0, pieces));

        /// <summary>A source stays where it is while there is goo and a player is near enough.</summary>
        internal static bool MassStays(bool goo, double away) => goo && away <= MassGone;

        internal static int MassCap(int players) => players > 1 ? MostMasses : players * MostMassesEach;

        private static readonly System.Comparison<BubbleSpot> Nearer = (a, b) => a.Away.CompareTo(b.Away);

        /// <summary>Gives the free sources the nearest places found that are apart from every held one. Held ones don't
        /// move; over the cap the last are let go.</summary>
        internal static void PickMasses(BubbleSpot[] held, List<BubbleSpot> found, int players)
        {
            int cap = MassCap(players), count = 0;
            for (int i = 0; i < held.Length; i++)
            {
                if (!held[i].Used || held[i].Leaving) continue;
                if (count < cap) count++;
                else held[i].Leaving = true;
            }
            found.Sort(Nearer);
            for (int k = 0; k < found.Count && count < cap; k++)
            {
                var spot = found[k];
                int free = -1, own = 0;
                bool apart = true;
                for (int i = 0; i < held.Length; i++)
                {
                    if (!held[i].Used)
                    {
                        if (free < 0) free = i;
                        continue;
                    }
                    if (held[i].Leaving) continue;
                    double dx = held[i].X - spot.X, dy = held[i].Y - spot.Y, dz = held[i].Z - spot.Z;
                    apart &= dx * dx + dy * dy + dz * dz >= MassApart * MassApart;
                    if (held[i].Player == spot.Player) own++;
                }
                if (free < 0) return;
                if (!apart || own >= MostMassesEach) continue;
                spot.Used = true;
                spot.Leaving = false;
                held[free] = spot;
                count++;
            }
        }

        /// <summary>The file of a group to play, never the one of last time. <paramref name="u"/> is in 0 to 1.</summary>
        internal static int Pick(int first, int count, ref int last, double u)
        {
            bool again = last >= first && last < first + count && count > 1;
            int n = again ? count - 1 : count;
            int pick = first + System.Math.Min(n - 1, (int)(u * n));
            if (again && pick >= last) pick++;
            return last = pick;
        }

        // Push, pull, push, pull: files a, b, c, b.
        private static readonly int[] Strokes = { 0, 1, 2, 1 };

        /// <summary>The file of a mop's stroke, counted from its first.</summary>
        internal static int MopFile(int stroke) => OwnSounds.Mop + Strokes[stroke % Strokes.Length];

        /// <summary>No one-shot starts this long before the blow.</summary>
        internal const double Hush = 0.6;

        /// <summary>A leak shut off before its blow has none, and nothing is held back for it.</summary>
        internal static bool Hushed(double age, double blow, double stoppedAt) => blow <= stoppedAt && age >= blow - Hush && age < blow;

        /// <summary>The share of its level the plant's alarm keeps: less from the first gurgle to the blow, and a dip from
        /// just before the blow to 4 s after it.</summary>
        internal static double AlarmShare(double age, double firstGurgle, double blow, double stoppedAt)
        {
            if (stoppedAt < blow && age >= stoppedAt) return 1;
            double t = age - blow;
            double clog = t < 0 && age >= firstGurgle ? 0.85 : 1;
            double dip = t < -0.55 ? 1
                       : t < -0.4 ? LifeCurve.Lerp(1, 0.15, (t + 0.55) / 0.15)
                       : t < 0 ? 0.15
                       : t < 1 ? LifeCurve.Lerp(0.15, 0.6, t)
                       : t < 4 ? LifeCurve.Lerp(0.6, 1, (t - 1) / 3)
                       : 1;
            return clog * dip;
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
