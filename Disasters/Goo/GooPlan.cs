using System;
using System.Collections.Generic;
using Disasters.Tsunami;

namespace Disasters.Goo
{
    internal enum GooPhase { Warning, Sputter, Tail, CleanUp, Over }
    internal enum GooSize { Small, Normal, Big }
    internal enum GooAim : byte { Player, Town, Plant }

    internal struct GooBlob
    {
        internal int Index, Chimney, Burst;
        /// <summary>An index into <see cref="SirenPlan.Sites"/>; a player's blob goes there when there is nobody to aim at.</summary>
        internal int Site;
        internal GooAim Aim;
        /// <summary>Seconds from the event's start.</summary>
        internal double Launch;
        /// <summary>Metres from the aim point.</summary>
        internal double OffX, OffZ;
        internal double Size;
        internal bool Deep;
        /// <summary>The <see cref="Index"/> of the leader it flies with, its own for a leader.</summary>
        internal int Leader;
        /// <summary><see cref="PoolRules.Leader"/>, <see cref="PoolRules.Near"/> or <see cref="PoolRules.Stray"/>.</summary>
        internal byte Kind;
    }

    internal struct GooCough
    {
        internal double Time, Strength;
        internal int Chimney;
        /// <summary>The choke right before the blow, on the blow's chimney: all six strain, no burp.</summary>
        internal bool Last;
    }

    internal struct GooBurst
    {
        internal double Time;
        internal int Chimney, Blobs;
    }

    /// <summary>Everything a goo leak does, from its seed. No Unity types.</summary>
    internal sealed class GooPlan
    {
        /// <summary>A near follower and a stray fly with every blob (plan-goo-7a 3). Off only in tests.</summary>
        internal static bool Followers = true;
        internal static bool Deadly = false, Money = false, GreenSea = true;
        /// <summary>Cars slide on goo.</summary>
        internal static bool Slick = true;
        /// <summary>The puddles' numbers (plan-goo-23 1.1): not const, so the self-test can set them.</summary>
        internal static double PuddleCap = 256, LooksCap = 16, HighMost = 2.2, OffPlane = 1.2, SlipSpeed = 3, SlipGap = 5, SlipPush = 7,
            SlipUp = 1.5, TintGap = 1, CarGreen = 90, CarSlick = 6, CarGap = 20, CarStep = 8, CarTrail = 40, CarSplats = 40,
            CarWeight = 0.25, CarCap = 8, SlickCarry = 0.8, SlickWobble = 1.4, SlickHz = 0.9, SlickLeast = 3, DryTakes = 450;
        /// <summary>Thin goo, the cover's outside its thick patches: it trips a sprinter only, pulls a walker lightly and
        /// makes a car slide a third as much.</summary>
        internal static double ThinSlipSpeed = 5, ThinSlipGap = 12, ThinSlipPush = 4, ThinSlipUp = 1, ThinSlick = 0.35, ThinDrag = 0.5;
        /// <summary>The clean-up's numbers (plan-goo-23 2.1 and 2.3).</summary>
        internal static double MopTakes = 1.5, WashTakes = 0.75, WetFor = 0.3, CreditReach = 14, PopupGap = 2.5, CarCredit = 4,
            MopsEach = 2, MopCap = 14, MopFar = 60, MopAgain = 30, MopNeed = 40;
        /// <summary>The one-goo bar, in puddle weights: what the whole aims at, the least of it that is the cover's, the percent
        /// that pops while still working, what cars may give back, and the crews: how far ahead of the drying they may be
        /// and what one wipe is worth.</summary>
        internal static double WholeUnits = 97, CoverLeast = 40, PopupStep = 3, SoilCap = 6, CrewAhead = 3, CrewWipe = 0.16;

        /// <summary>How forgiving a mop is (plan-goo-6-bugs F1.1): past a puddle's rim, under and over its plane, off a wall.</summary>
        internal static double MopWide = 0.8, MopUnder = 0.6, MopOver = 1.6, MopWallOff = 1.5;
        /// <summary>And how far past the rim its holder may stand: the mop is 1.7 m long.</summary>
        internal static double MopStand = 1.8;

        internal const double WarningTime = 40, SputterTime = 80, SmokeIn = 15, SmokeOut = 30, RingTime = 3,
            TintRadius = 8, KnockRadius = 4, TintSeconds = 5, PlantX = -760, PlantZ = -290, Bow = 0.08;

        internal readonly struct Chimney
        {
            internal readonly string Name;
            internal readonly double X, Y, Z, Radius, Share;
            internal readonly int Least, Most;

            internal Chimney(string name, double x, double y, double z, double radius, double share, int least, int most)
            {
                Name = name; X = x; Y = y; Z = z; Radius = radius; Share = share; Least = least; Most = most;
            }

            internal V3 Mouth => new V3(X, Y, Z);
        }

        /// <summary>The blow comes at most this long after the warning.</summary>
        private const double LatestBlow = 6;
        private const int MostCoughs = 40;

        /// <summary>Their mouths, from the scene's mesh bounds.</summary>
        internal static readonly Chimney[] Chimneys =
        {
            new Chimney("west tower", -802.0, 145.5, -328.3, 8, 0.30, 2, 5),
            new Chimney("east tower", -727.0, 145.4, -328.6, 8, 0.30, 2, 5),
            new Chimney("tall stack", -790.2, 148.4, -232.2, 1.5, 0.16, 1, 2),
            new Chimney("thin stack 1", -727.9, 107.6, -290.8, 1, 0.08, 1, 1),
            new Chimney("thin stack 2", -742.6, 107.6, -290.8, 1, 0.08, 1, 1),
            new Chimney("thin stack 3", -756.8, 107.6, -290.8, 1, 0.08, 1, 1),
        };

        internal readonly struct Speaker
        {
            internal readonly string Name;
            internal readonly double X, Y, Z, Delay, Tune;

            internal Speaker(int index, string name, double x, double y, double z)
            {
                Name = name; X = x; Y = y; Z = z;
                Delay = index * 0.09;
                var rng = new Rng(unchecked(0x60a1a2u + (uint)index * 7919u));
                double off = rng.Range(0.003, 0.012);
                Tune = 1 + off * rng.Sign();
            }
        }

        /// <summary>On the plant building's walls.</summary>
        internal static readonly Speaker[] Speakers =
        {
            new Speaker(0, "gate", -743, 90, -167),
            new Speaker(1, "north-east corner", -714, 100, -170),
            new Speaker(2, "east wall", -714, 100, -225),
            new Speaker(3, "south-east corner", -714, 100, -283),
            new Speaker(4, "south-west corner", -772, 100, -283),
            new Speaker(5, "west wall", -772, 100, -225),
        };

        private static readonly int[] Counts = { 24, 42, 60 }, PlayerAims = { 16, 28, 40 }, TownAims = { 6, 10, 14 };

        internal readonly uint Seed;
        internal readonly GooSize Size;
        /// <summary>The near followers of every leader.</summary>
        internal int Nears => Followers ? PoolRules.NearEach[(int)Size] : 0;
        /// <summary>Where the wind blows to, a unit vector; how strong; and the side it comes from.</summary>
        internal readonly double WindX, WindZ;
        internal double WindStrength { get; set; }
        internal readonly string WindFrom;

        private readonly List<GooBlob> _blobs = new List<GooBlob>();
        private readonly List<GooCough> _coughs = new List<GooCough>();
        private readonly List<GooBurst> _bursts = new List<GooBurst>();
        private double _plug = double.PositiveInfinity;

        internal IReadOnlyList<GooBlob> Blobs => _blobs;
        internal IReadOnlyList<GooCough> Coughs => _coughs;
        internal IReadOnlyList<GooBurst> Bursts => _bursts;

        internal GooPlan(uint seed, GooSize size)
        {
            Seed = seed;
            Size = size;

            var wind = new Rng(seed ^ 0x11d5u);
            double u = wind.Next01();
            double angle = (u < 0.75 ? wind.Range(-70, 70) : wind.Range(-180, 180)) * Math.PI / 180;
            WindX = Math.Cos(angle);
            WindZ = Math.Sin(angle);
            WindStrength = wind.Range(0.3, 1);
            // Degrees clockwise from north (+z), of where it comes from.
            double from = Math.Atan2(-WindX, -WindZ) * 180 / Math.PI;
            WindFrom = TsunamiTexts.Side((from + 360) % 360);

            int left = Counts[(int)size];
            var deal = new Rng(seed ^ 0x2b07u);
            while (left > 0)
            {
                int chimney = ByShare(deal.Next01());
                var c = Chimneys[chimney];
                int n = c.Least + (int)(deal.Next01() * (c.Most - c.Least + 1));
                if (_bursts.Count < 3) n = Math.Min(n, 2);
                n = Math.Min(n, left);
                _bursts.Add(new GooBurst { Chimney = chimney, Blobs = n });
                left -= n;
            }

            var when = new Rng(seed ^ 0x3c19u);
            var t = new double[_bursts.Count];
            for (int i = 0; i < t.Length; i++) t[i] = when.Next01();
            Array.Sort(t);
            for (int i = 0; i < t.Length; i++)
            {
                t[i] *= SputterTime;
                if (i > 0) t[i] = Math.Max(t[i], t[i - 1] + 0.8);
                // The first is the blow: the alarm and the clog run to it, so it doesn't keep them waiting.
                else t[0] = Math.Min(t[0], LatestBlow);
            }
            // Back from the end, keeping the gaps: scaling them all down would shrink them.
            if (t[t.Length - 1] > SputterTime - 1)
            {
                t[t.Length - 1] = SputterTime - 1;
                for (int i = t.Length - 2; i >= 0; i--) t[i] = Math.Min(t[i], t[i + 1] - 0.8);
            }
            for (int i = 0; i < t.Length; i++)
            {
                var burst = _bursts[i];
                burst.Time = t[i] + WarningTime;
                _bursts[i] = burst;
            }

            var launch = new Rng(seed ^ 0x4e2du);
            for (int i = 0; i < _bursts.Count; i++)
            {
                var burst = _bursts[i];
                for (int j = 0; j < burst.Blobs; j++)
                {
                    bool deep = j == 0 && burst.Blobs >= 4;
                    // The first opens the burst; the rest leave any time while the chimney surges, or they fly in a string.
                    double after = j == 0 ? 0 : launch.Range(0, 0.6 + 0.25 * burst.Blobs);
                    _blobs.Add(new GooBlob
                    {
                        Index = _blobs.Count, Chimney = burst.Chimney, Burst = i, Deep = deep,
                        Launch = burst.Time + after,
                        Size = deep ? 4.5 : launch.Range(2.5, 3.2),
                    });
                }
            }
            // Dealt in launch order: a burst's late blob can leave after the next burst's first.
            _blobs.Sort((a, b) => a.Launch.CompareTo(b.Launch));

            Aim(new Rng(seed ^ 0x5f33u), (int)size);
            if (Followers) Follow(new Rng(seed ^ 0x7d55u));

            var cough = new Rng(seed ^ 0x6a41u);
            double choke = _bursts[0].Time - GooSoundRules.Hush;
            double at = 8;
            // Bounded: the steps shrink with the time, and would never pass a late enough end.
            while (_coughs.Count < MostCoughs)
            {
                at += cough.Range(1.5, 6) * (1 - 0.6 * at / WarningTime);
                if (at >= choke - 3.4) break;
                _coughs.Add(new GooCough { Time = at, Chimney = ByShare(cough.Next01()), Strength = Math.Min(1, 0.2 + 0.8 * at / WarningTime) });
            }
            _coughs.Add(new GooCough { Time = choke, Chimney = _bursts[0].Chimney, Strength = 1, Last = true });
        }

        private void Aim(Rng rng, int size)
        {
            var aims = new GooAim[_blobs.Count];
            for (int i = 0; i < aims.Length; i++)
                aims[i] = i < PlayerAims[size] ? GooAim.Player : i < PlayerAims[size] + TownAims[size] ? GooAim.Town : GooAim.Plant;
            for (int i = aims.Length - 1; i > 0; i--)
            {
                int j = (int)(rng.Next01() * (i + 1));
                (aims[i], aims[j]) = (aims[j], aims[i]);
            }
            var weights = new double[SirenPlan.Sites.Length];
            double all = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                double x = SirenPlan.Sites[i].X - PlantX, z = SirenPlan.Sites[i].Z - PlantZ;
                double length = Math.Sqrt(x * x + z * z);
                double cos = length > 0 ? (x * WindX + z * WindZ) / length : 0;
                weights[i] = 1 + 2 * WindStrength * Math.Max(0, cos);
                all += weights[i];
            }
            for (int i = 0; i < _blobs.Count; i++)
            {
                var blob = _blobs[i];
                blob.Index = blob.Leader = i;
                blob.Aim = aims[i];
                double pick = rng.Next01() * all;
                int site = 0;
                while (site < weights.Length - 1 && pick >= weights[site]) pick -= weights[site++];
                blob.Site = site;
                double r = blob.Aim == GooAim.Player ? Close(rng)
                         : blob.Aim == GooAim.Town ? rng.Range(10, 90) : rng.Range(60, 220);
                double a = rng.Range(0, 2 * Math.PI);
                blob.OffX = r * Math.Cos(a);
                blob.OffZ = r * Math.Sin(a);
                _blobs[i] = blob;
            }
        }

        /// <summary>How far from its leader's aim a stray comes down.</summary>
        internal static double StrayLeast = 25, StrayMost = 90;

        // More with every leader, from their own stream so that the leaders stay as they were: near ones that land so
        // close that they often melt into one sheet with it, any way round it, and one far from where the leader was aimed.
        private void Follow(Rng rng)
        {
            int leaders = _blobs.Count, nears = Nears;
            for (int i = 0; i < leaders; i++)
            {
                var leader = _blobs[i];
                for (int k = 0; k <= nears; k++)
                {
                    bool near = k < nears;
                    var blob = leader;
                    blob.Index = _blobs.Count;
                    blob.Kind = near ? PoolRules.Near : PoolRules.Stray;
                    blob.Deep = false;
                    blob.Launch = leader.Launch + rng.Range(0.15, 0.4);
                    blob.Size = near ? rng.Range(1.4, 3.0) : rng.Range(2.0, 2.6);
                    double d = near ? rng.Range(0.5, 1.6) * (PoolRules.Wide(leader.Size) + PoolRules.Wide(blob.Size)) : rng.Range(StrayLeast, StrayMost);
                    double a = rng.Range(0, 2 * Math.PI);
                    blob.OffX = (near ? leader.OffX : 0) + d * Math.Cos(a);
                    blob.OffZ = (near ? leader.OffZ : 0) + d * Math.Sin(a);
                    _blobs.Add(blob);
                }
            }
            _blobs.Sort((a, b) => a.Launch != b.Launch ? a.Launch.CompareTo(b.Launch) : a.Index.CompareTo(b.Index));
        }

        /// <summary>Where most of a player's blobs come down, metres from them.</summary>
        internal static double CloseFrom = 10, CloseTo = 40;

        // How far off a player's blob is aimed: a quarter within 8 m, one in nine within 4 m or so.
        private static double Close(Rng rng)
        {
            double u = rng.Next01();
            return u < 0.08 ? rng.Range(0, 3) : u < 0.25 ? rng.Range(3, 8) : rng.Range(CloseFrom, CloseTo);
        }

        private static int ByShare(double u)
        {
            int i = 0;
            while (i < Chimneys.Length - 1 && u >= Chimneys[i].Share) u -= Chimneys[i++].Share;
            return i;
        }

        /// <summary>What the plant's own blobs are aimed round: a little downwind of it.</summary>
        internal Point2 PlantAim => new Point2(PlantX + 80 * WindStrength * WindX, PlantZ + 80 * WindStrength * WindZ);

        /// <summary>CleanUp and Over are the event's to say.</summary>
        internal double Begins(GooPhase phase) =>
            phase == GooPhase.Warning ? 0 : phase == GooPhase.Sputter ? WarningTime
            : phase == GooPhase.Tail ? WarningTime + SputterTime : double.PositiveInfinity;

        /// <summary>The alarm sounds until the blow, the leak's first burst.</summary>
        internal bool AlarmAt(double age) => age < _bursts[0].Time;

        /// <summary>The green in the chimneys' smoke, 0 to 1.</summary>
        internal double Smoke(double age, double stoppedAt)
        {
            double end = Math.Min(Begins(GooPhase.Tail), stoppedAt);
            double share = Clamp01(Math.Min(age, end) / SmokeIn);
            return age <= end ? share : share * Clamp01(1 - (age - end) / SmokeOut);
        }

        internal static double Flight(double distance) => Math.Max(6, Math.Min(14, 6 + distance / 250));

        internal static double Bulge(double distance) => 40 + 0.13 * distance;

        /// <summary>A blob's place <paramref name="t"/> seconds into its flight: slow at both ends, fast in the middle, bowed
        /// by the wind. <paramref name="loft"/> and <paramref name="side"/> are the blob's own: how high it goes, and how far
        /// it swings out to one side, as a share of the distance.</summary>
        internal V3 At(V3 from, V3 to, double flight, double t, double loft = 1, double side = 0)
        {
            double p = Clamp01(t / flight);
            double x = to.X - from.X, z = to.Z - from.Z, far = Math.Sqrt(x * x + z * z);
            double mean = far / flight;
            double a = mean <= 30 ? 0 : Math.Min(0.85, 1 - 30 / mean);
            double u = p - a * Math.Sin(2 * Math.PI * p) / (2 * Math.PI);
            double arch = 4 * u * (1 - u), bow = Bow * WindStrength * far * arch, swing = side * arch;
            return new V3(from.X + x * u + WindX * bow - z * swing,
                          from.Y + (to.Y - from.Y) * u + loft * Bulge(far) * arch,
                          from.Z + z * u + WindZ * bow + x * swing);
        }

        internal static double DrawnSize(double size, double away, double least = 0.03) => Math.Max(size, least * away);

        // The tornado sirens' own curve, so it is heard across town; gone at 1600 m, so it still belongs to the plant.
        private static readonly double[] Distances = { 60, 400, 800, 1200, 1600 }, Decibels = { 0, -8, -14, -22, -60 };

        internal static double AlarmGain(double distance)
        {
            int last = Distances.Length - 1;
            if (distance <= Distances[0]) return 1;
            if (distance >= Distances[last]) return 0;
            int i = 0;
            while (distance > Distances[i + 1]) i++;
            double db = LifeCurve.Lerp(Decibels[i], Decibels[i + 1], (distance - Distances[i]) / (Distances[i + 1] - Distances[i]));
            return Math.Pow(10, db / 20);
        }

        /// <summary>The share that goes through the dull, echoing path.</summary>
        internal static double AlarmFar(double distance, bool indoors) => Math.Max(indoors ? 0.85 : 0, LifeCurve.S(300, 1000, distance));

        /// <summary>Six gains whose squares add to less than this are not scaled up; at the gate they add to more, so the
        /// six together are one at full there.</summary>
        private const double AlarmFloor = 4.26;

        /// <summary>So that all of them together are never louder than one at full, and no place is louder than the gate
        /// just because fewer of them are near it.</summary>
        internal static double AlarmScale(IReadOnlyList<double> gains)
        {
            double sum = 0;
            for (int i = 0; i < gains.Count; i++) sum += gains[i] * gains[i];
            return 1 / Math.Sqrt(Math.Max(AlarmFloor, sum));
        }

        /// <summary>The leak is shut off: nothing more leaves.</summary>
        internal void Plug(double age) => _plug = Math.Min(_plug, age);

        internal bool Launches(GooBlob blob) => blob.Launch <= _plug;

        private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }
}
