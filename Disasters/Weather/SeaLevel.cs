using System;

namespace Disasters.Weather
{
    /// <summary>A surge as the sea has it at one moment. Never changed once made, and swapped as one reference, so a job can
    /// keep reading the one it was given.</summary>
    internal sealed class SurgeNow
    {
        /// <summary>The fog opens over these seconds round the launch, and closes over the last once all is covered.</summary>
        private const double OpenFrom = -11, OpenTo = 3, Closes = 20;

        internal readonly Surge Surge;
        /// <summary>Its seconds since the launch at the sea's time <see cref="Set"/>, and how fast they run from there.</summary>
        internal readonly double Time, Set, Pace;
        /// <summary>How much of its water is there, 1 to 0.</summary>
        internal readonly double Left;
        /// <summary>How much of its calming of the storm's waves holds: it outlasts the water where that is handed over.
        /// </summary>
        internal readonly double Hush;
        private readonly bool _stopping;

        internal SurgeNow(Surge surge, double time, double set, double pace, double left, double hush, bool stopping)
        {
            Surge = surge;
            Time = time;
            Set = set;
            Pace = pace;
            Left = left;
            Hush = hush;
            _stopping = stopping;
        }

        /// <summary>Its seconds since the launch at a time of the sea's.</summary>
        internal double At(double t) => Time + Pace * (t - Set);

        /// <summary>The surface without the storm's waves, where the sea otherwise stands at <paramref name="level"/>.</summary>
        internal double LevelAt(double x, double z, double t, double level) =>
            Left > 0 ? level + Left * (Surge.Height(x, z, At(t), level) - level) : level;

        /// <summary>What is left of the storm's waves at a place.</summary>
        internal double Calm(double x, double z, double t) => 1 - Hush * (1 - Surge.Calm(x, z, At(t), Sea.Level));

        /// <summary>How far the fog has opened toward the surge, 0 to 1.</summary>
        internal double Open(double t)
        {
            double s = At(t), open = SurgeMap.Smooth(OpenFrom, OpenTo, s) * (1 - SurgeMap.Smooth(Surge.Covered, Surge.Covered + Closes, s));
            return _stopping ? open * Left : open;
        }
    }

    /// <summary>Where the sea stands, without the game: the one place for its level. <c>RaisedSea</c> moves it, and a surge
    /// lifts it from place to place.</summary>
    internal static partial class Sea
    {
        /// <summary>The game's sea level.</summary>
        internal const double Flat = 6.5;
        /// <summary>Seconds the storm's waves take to come back once a surge's water is the level itself.</summary>
        internal const double HushTime = 20;

        /// <summary>The sea's level now, waves aside: the game's own tiles'. See <see cref="LevelAt"/>.</summary>
        internal static double Level { get; private set; } = Flat;

        internal static void SetLevel(double y) => Level = y;

        private static readonly object Orders = new object();
        private static SurgeGround _ground;
        private static int _order;
        private static volatile bool _asked;
        private static volatile Surge _built;
        private static volatile SurgeNow _surging;
        // The end under way: how long it takes, how much of that is done and what there was as it began.
        private static double _ending, _ended, _leftWas, _hushWas;

        /// <summary>Null without a surge.</summary>
        internal static SurgeNow Surging => _surging;

        /// <summary>The ordered surge once its maps are made; null before, and again once it has ended.</summary>
        internal static Surge Built => _built;

        /// <summary>A surge is ordered or its water is still there.</summary>
        internal static bool SurgeLive
        {
            get
            {
                var now = _surging;
                return now != null ? now.Left > 0 : _asked;
            }
        }

        /// <summary>Drops any surge and gives the number to build the next one by.</summary>
        internal static int SurgeOrder()
        {
            lock (Orders)
            {
                SurgeDrop();
                _asked = true;
                return _order;
            }
        }

        /// <summary>Makes an order's maps, on a worker. One dropped or ordered again meanwhile is thrown away.</summary>
        internal static void SurgeBuild(int order, double from, double top, double open = SurgeMap.StandardSea,
                                        double land = SurgeMap.StandardLand)
        {
            SurgeGround ground;
            lock (Grounds) ground = _ground ?? (_ground = new SurgeGround(SeaDepth.Bed));
            var surge = new Surge(ground, from, top, open, land);
            lock (Orders)
                if (order == _order) _built = surge;
        }

        private static readonly object Grounds = new object();

        /// <summary>The surge's seconds since its launch as of <paramref name="now"/>, the sea's time; they go on from there at
        /// <paramref name="pace"/>. Nothing without a built surge.</summary>
        internal static void SurgeTime(double t, double pace, double now)
        {
            var surge = _built;
            if (surge == null) return;
            var was = _surging;
            _surging = new SurgeNow(surge, t, now, pace, was?.Left ?? 1, was?.Hush ?? 1, was != null && _ending > 0 && _leftWas > 0);
        }

        /// <summary>Ends the surge's water over these seconds, its calm with it. At 0 the water is gone at once, for the level
        /// to stand in its place, and the storm's waves come back over <see cref="HushTime"/>. One that hasn't begun is
        /// dropped.</summary>
        internal static void SurgeEnd(double seconds)
        {
            var was = _surging;
            if (was == null)
            {
                SurgeDrop();
                return;
            }
            if (was.Left <= 0 || seconds > 0 && _ending > 0) return;
            bool at = !(seconds > 0);
            _ending = at ? HushTime : seconds;
            _ended = 0;
            _leftWas = at ? 0 : was.Left;
            _hushWas = was.Hush;
            _surging = new SurgeNow(was.Surge, was.Time, was.Set, was.Pace, _leftWas, _hushWas, !at);
        }

        /// <summary>One physics step of an end under way.</summary>
        internal static void SurgeStep(double seconds)
        {
            var was = _surging;
            if (was == null || !(_ending > 0)) return;
            _ended += seconds;
            double share = 1 - SurgeMap.Smooth(0, _ending, _ended);
            if (share <= 0) SurgeDrop();
            else _surging = new SurgeNow(was.Surge, was.Time, was.Set, was.Pace, _leftWas * share, _hushWas * share, _leftWas > 0);
        }

        /// <summary>No surge, at once. Safe twice.</summary>
        internal static void SurgeDrop()
        {
            lock (Orders)
            {
                _order++;
                _asked = false;
                _built = null;
                _surging = null;
                _ending = _ended = 0;
            }
        }

        /// <summary>The sea stands over a pond or a pool once it is this far over its water, m.</summary>
        internal const double Covers = 0.3;

        /// <summary>Water at this height that isn't the sea's to move: not at the sea's level, a pond or a pool, and the sea
        /// doesn't stand over it at the place.</summary>
        internal static bool Elsewhere(double water, double x, double z, double t) =>
            Math.Abs(water - Level) > 0.5 && !(LevelAt(x, z, t) > water + Covers);

        /// <summary>The surface at a place and time, the storm's waves aside.</summary>
        internal static double LevelAt(double x, double z, double t)
        {
            var now = _surging;
            return now == null ? Level : now.LevelAt(x, z, t, Level);
        }

        /// <summary>Whether a surge's front has passed a place.</summary>
        internal static bool SurgePassed(double x, double z, double t)
        {
            var now = _surging;
            if (now == null || !(now.Left > 0)) return false;
            now.Surge.Read(x, z, now.At(t), Level, out _, out double q, out _, out _, out _);
            return q > 75;
        }

        /// <summary>The level the map of the waterline is wanted for. A surge's water moves too fast for one: the flat sea's
        /// until the level comes up, and from then the surge's top.</summary>
        internal static double ShoreLevel
        {
            get
            {
                var now = _surging;
                return now == null || !(now.Left > 0) ? Level : Level > Flat ? now.Surge.Top : Flat;
            }
        }

        /// <summary>The water's height at a place and time, waves and all: what the boats ride.</summary>
        internal static double Surface(double x, double z, double t) => LevelAt(x, z, t) + WaveField.Height(x, z, t);

        /// <summary>The water at a place and time, its height over <see cref="Level"/>. Everything that moves in the sea asks here.</summary>
        /// <param name="less">As <see cref="SeaShape.At(double, double, double, double, double, double[], out WavePoint)"/> has it.</param>
        internal static void At(double x, double z, double t, double[] less, out WavePoint p)
        {
            var now = _surging;
            double level = now == null ? Level : now.LevelAt(x, z, t, Level);
            SeaDepth.Shore(x, z, level, out var place);
            WaveField.Shape.At(x, z, t, place, less, out p);
            if (now != null)
            {
                double calm = now.Calm(x, z, t);
                p.Y *= calm;
                p.Gx *= calm;
                p.Gz *= calm;
                p.Ux *= calm;
                p.Uy *= calm;
                p.Uz *= calm;
            }
            Stirs.At(x, z, t, level, ref p);
            if (now == null || !(now.Left > 0)) return;
            var surge = now.Surge.At(x, z, now.At(t), Level);
            double moves = now.Left * now.Pace;
            p.Y += level - Level;
            p.Gx += now.Left * surge.Gx;
            p.Gz += now.Left * surge.Gz;
            // The setting is for the flat speed only, and never past what the game can take.
            double pushes = moves * Tuning.SurgeCurrent, flat = pushes * Math.Sqrt(surge.Ux * surge.Ux + surge.Uz * surge.Uz);
            if (flat > FastestSurge) pushes *= FastestSurge / flat;
            p.Ux += pushes * surge.Ux;
            p.Uy += moves * surge.Uy;
            p.Uz += pushes * surge.Uz;
        }

        private const double FastestSurge = 30;

        /// <summary>A current that carries swimmers besides the waves' water; null for none.</summary>
        internal static ModSea.Current Drift;
        /// <summary>The current also takes boats and what lies on the bed along: a surge's water.</summary>
        internal static bool Sweeps;

        internal static V3 DriftAt(double x, double z)
        {
            if (Drift == null) return default;
            Drift(x, z, out double vx, out double vz);
            return new V3(vx, 0, vz);
        }

        /// <summary><see cref="DriftAt"/> for what still, slow water leaves alone.</summary>
        internal static V3 Sweep(double x, double z) => Sweeps ? DriftAt(x, z) : default;

        /// <summary>The ground at a place, road or square and all.</summary>
        internal static double Ground(double x, double z) => SeaDepth.Bed(x, z) + SeaDepth.Paving(x, z);

        /// <summary>Metres of water, over land a raised sea has covered too; 0 where it is dry. A surge's as of its last
        /// step.</summary>
        internal static double Depth(double x, double z)
        {
            var now = _surging;
            return SeaDepth.At(x, z, now == null ? Level : now.LevelAt(x, z, now.Set, Level));
        }

        /// <summary>The water anyone meets: the game's flat sea until ours is high enough to hold boats.</summary>
        internal static double Met(double x, double z, double t, bool waves) => waves ? Surface(x, z, t) : LevelAt(x, z, t);
    }
}
