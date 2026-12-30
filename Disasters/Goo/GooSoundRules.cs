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

    /// <summary>A pop to start: the source it comes from, its file counted from the first pop, its pitch, the cutoff of
    /// its low-pass and its share of the source's level.</summary>
    internal struct GooPop
    {
        internal int Source, File;
        internal float Pitch, Cutoff, Gain;
    }

    /// <summary>One clock for all the goo masses: single pops, now here, now there, unevenly, like foam.</summary>
    internal sealed class PopClock
    {
        private Rng _rng = new Rng(0);
        private double _wait;
        private int _source = -1, _file = -1;
        private bool _paired;

        internal void Seed(uint seed)
        {
            _rng = new Rng(seed ^ 0xb0bb1e5u);
            _source = _file = -1;
            _paired = false;
            _wait = _rng.Range(0.1, 0.5);
        }

        /// <summary>Every frame; true when a pop is to start now. <paramref name="sounding"/> pops are still heard, and
        /// <paramref name="held"/> are the sources; the nearer come a little more often, none twice running.</summary>
        internal bool Next(double seconds, int sounding, BubbleSpot[] held, bool little, out GooPop pop)
        {
            pop = default;
            if (_wait > 0) _wait -= seconds;
            if (_wait > 0 || sounding >= GooSoundRules.MostPops) return false;
            int sources = 0;
            for (int i = 0; i < held.Length; i++)
                if (held[i].Used && !held[i].Leaving) sources++;
            if (sources == 0) return false;
            double all = 0;
            for (int i = 0; i < held.Length; i++) all += Weight(held, i, sources);
            double at = _rng.Next01() * all;
            int source = -1;
            for (int i = 0; i < held.Length && at >= 0; i++)
            {
                double weight = Weight(held, i, sources);
                if (weight <= 0) continue;
                source = i;
                at -= weight;
            }
            pop.Source = _source = source;
            pop.File = GooSoundRules.Pick(0, OwnSounds.Pops, ref _file, _rng.Next01());
            pop.Pitch = (float)_rng.Range(GooSoundRules.PopPitchLeast, GooSoundRules.PopPitchMost);
            pop.Cutoff = (float)_rng.Range(GooSoundRules.PopToneLeast, GooSoundRules.PopToneMost);
            pop.Gain = (float)System.Math.Pow(10, _rng.Range(-GooSoundRules.PopSpreadDb, GooSoundRules.PopSpreadDb) / 20);
            // No pair after a pair, so it takes a larger share of the other gaps to be one in five of all. A pair needs
            // two places.
            double u = _rng.Next01(), pairs = _paired || sources < 2 ? 0 : GooSoundRules.PairShare / (1 - GooSoundRules.PairShare);
            _paired = u < pairs;
            _wait = _paired ? _rng.Range(GooSoundRules.PairLeast, GooSoundRules.PairMost)
                  : u < pairs + GooSoundRules.HushShare ? _rng.Range(GooSoundRules.HushLeast, GooSoundRules.HushMost)
                  : _rng.Range(GooSoundRules.PopGapLeast, GooSoundRules.PopGapMost);
            if (little) _wait *= GooSoundRules.LittleStretch;
            return true;
        }

        private double Weight(BubbleSpot[] held, int i, int sources) =>
            !held[i].Used || held[i].Leaving || (i == _source && sources > 1) ? 0 : 1 / (1 + held[i].Away / 15);
    }

    /// <summary>The choices behind the goo's sounds. No Unity types; every level is a first guess, to be tuned by ear.</summary>
    internal static class GooSoundRules
    {
        /// <summary>One-shots, splats and bursts in any second. Over the first only the blow, bursts and big splats still play.</summary>
        internal const int MostShots = 20, MostSplats = 6, MostBursts = 4, MostFalls = 4, MostBubbles = 3, MostPops = 2;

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

        internal static float MassLevel = 0.2f, MassMost = 0.3f, MassStep = 0.015f, MassNear = 6f, MassFar = 45f,
            MassGone = 50f, MassApart = 12f, MassFade = 0.5f, MassLook = 1f;

        // The pops' gaps, from start to start: mostly Gap, sometimes a quick pair or a longer silence.
        internal static float PopGapLeast = 0.35f, PopGapMost = 1.6f, PairLeast = 0.12f, PairMost = 0.25f, HushLeast = 2f, HushMost = 3.5f,
            PairShare = 0.2f, HushShare = 0.125f, LittleStretch = 2f;
        internal static float PopPitchLeast = 0.85f, PopPitchMost = 1.18f, PopSpreadDb = 3f, PopToneLeast = 1200f, PopToneMost = 3500f;

        /// <summary>With one mass only, or none with more than a piece of goo, the pops come half as often.</summary>
        internal static bool LittleGoo(BubbleSpot[] held, int[] pieces)
        {
            int sources = 0, most = 0;
            for (int i = 0; i < held.Length; i++)
            {
                if (!held[i].Used || held[i].Leaving) continue;
                sources++;
                if (pieces[i] > most) most = pieces[i];
            }
            return sources < 2 || most <= 1;
        }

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
