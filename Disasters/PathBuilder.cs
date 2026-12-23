using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>A point on the ground plane, in world x and z.</summary>
    internal struct Point2
    {
        internal readonly double X, Z;

        internal Point2(double x, double z) { X = x; Z = z; }

        internal double DistanceTo(Point2 o) => Math.Sqrt((X - o.X) * (X - o.X) + (Z - o.Z) * (Z - o.Z));
    }

    /// <summary>The terrain's height under a point, or false where no terrain is loaded.</summary>
    internal delegate bool TerrainProbe(double x, double z, out double height);

    /// <summary>A fixed line over the ground, travelled at one speed from age 0.</summary>
    internal sealed class TornadoPath
    {
        internal Point2[] Points { get; }
        /// <summary>Metres from the start to each point.</summary>
        internal double[] Arc { get; }
        internal double Speed { get; }
        /// <summary>Metres from the start to the point nearest the target.</summary>
        internal double ClosestArc { get; }
        internal double ArrivalAge => ClosestArc / Speed;
        internal Point2 Start => Points[0];
        /// <summary>What was wrong with the best direction found: 0 is nothing.</summary>
        internal int Faults { get; set; }
        /// <summary>The faults by name, for the log.</summary>
        internal string Why { get; set; } = "";

        internal TornadoPath(Point2[] points, double[] arc, double speed, double closestArc)
        {
            Points = points;
            Arc = arc;
            Speed = speed;
            ClosestArc = closestArc;
        }

        /// <summary>Metres of path between the points of <see cref="Sample"/>.</summary>
        internal const double SampleSpacing = 20;

        /// <summary>Its points every <see cref="SampleSpacing"/>, and its end: enough to rebuild it elsewhere.</summary>
        internal Point2[] Sample()
        {
            double length = Arc[Arc.Length - 1];
            var samples = new List<Point2>();
            for (int i = 0; i * SampleSpacing < length - 0.5; i++) samples.Add(AtArc(i * SampleSpacing));
            samples.Add(Points[Points.Length - 1]);
            return samples.ToArray();
        }

        internal static TornadoPath FromSamples(Point2[] samples, double speed, double closestArc)
        {
            var arc = new double[samples.Length];
            for (int i = 1; i < samples.Length; i++)
                arc[i] = i < samples.Length - 1 ? i * SampleSpacing : arc[i - 1] + samples[i].DistanceTo(samples[i - 1]);
            return new TornadoPath(samples, arc, speed, closestArc);
        }

        /// <summary>Where it is at an age. It stands over the start until touchdown.</summary>
        internal Point2 At(double age) => AtArc(age * Speed);

        private Point2 AtArc(double s)
        {
            if (s <= 0) return Points[0];
            int last = Points.Length - 1;
            if (s >= Arc[last]) return Points[last];
            int i = Array.BinarySearch(Arc, s);
            if (i >= 0) return Points[i];
            i = ~i;
            double t = (s - Arc[i - 1]) / (Arc[i] - Arc[i - 1]);
            return new Point2(Points[i - 1].X + (Points[i].X - Points[i - 1].X) * t,
                              Points[i - 1].Z + (Points[i].Z - Points[i - 1].Z) * t);
        }
    }

    /// <summary>Paths are built outward from the closest approach, so that distance holds: the bends are wider than any
    /// miss distance, so no other point comes nearer.</summary>
    internal static class PathBuilder
    {
        internal const double Edge = 1300;      // the world's walls are at 1495
        internal const double SeaLevel = 6.5;   // terrain under this is sea
        private const double Step = 5, NoiseSpacing = 60, MaxTurn = 50 * Math.PI / 180, MaxTurnAway = 100 * Math.PI / 180, SweepShare = 0.65;
        private const int Tries = 16, SummonTries = 32;
        /// <summary>A path with this many faults or more starts too near a player: the worst there is. A summoned
        /// supertornado with it becomes a normal one instead.</summary>
        internal const int TooCloseFault = 10000;
        internal const int NearAnotherFault = 4;
        internal const double StartApart = 80;

        /// <summary>How far apart two should start: their funnels' tops don't overlap.</summary>
        internal static double Apart(double height, double other) => Math.Max(StartApart, 0.45 * (height + other));
        private const uint ApproachNoise = 0x2545f491, DepartureNoise = 0x6a09e667, DirectionNoise = 0xbb67ae85;

        internal static TornadoPath Natural(TornadoPlan plan, Point2 target, double startDistance, double speedShare,
                                            TerrainProbe terrain, IReadOnlyList<Point2> players)
        {
            var k = plan.Spec;
            var shape = new Shape(plan, k.BendRadius);
            double arc, speed;
            if (k.ArrivalMax > 0)
            {
                // Long enough for the slowest, earliest arrival; no longer than the fastest, latest one.
                arc = Math.Min(shape.ArcAt(startDistance, k.SpeedMinRandom * k.ArrivalMin), k.SpeedMaxRandom * k.ArrivalMax);
                double lo = Math.Max(k.SpeedMinRandom, arc / k.ArrivalMax), hi = Math.Min(k.SpeedMaxRandom, arc / k.ArrivalMin);
                speed = lo + (hi - lo) * speedShare;
            }
            else
            {
                arc = shape.ArcAt(startDistance, 0);
                speed = k.SpeedMinRandom + (k.SpeedMaxRandom - k.SpeedMinRandom) * speedShare;
            }
            speed *= Tuning.Speed;
            double length = k.HoldMax > 0 ? arc + speed * (k.HoldMax + k.LongDissipation * Tuning.Ending) : speed * plan.NaturalLife(arc / speed);
            var directions = new Rng(plan.Seed ^ DirectionNoise);
            return Best(Tries, () => shape.Build(target, arc, directions.Range(0, 2 * Math.PI), speed, length),
                        terrain, null, players, k.PlayerClearRandom);
        }

        internal static TornadoPath Summon(TornadoPlan plan, Point2 presser, double yaw, double startDistance, double speedShare,
                                           double after, TerrainProbe terrain, Func<TornadoPath, bool> clear,
                                           IReadOnlyList<Point2> players, IReadOnlyList<Point2> avoid = null,
                                           IReadOnlyList<double> avoidHeights = null)
        {
            var k = plan.Spec;
            var shape = new Shape(plan, k.SummonApproachRadius);
            double arc = shape.ArcAt(startDistance, 0);
            double speed = (k.SpeedMinSummoned + (k.SpeedMaxSummoned - k.SpeedMinSummoned) * speedShare) * Tuning.Speed;
            double length = arc + speed * (k.HoldMax > 0 ? after + k.LongDissipation * Tuning.Ending
                                                         : after + k.SummonDissipation * Math.Max(0, Tuning.Ending - 1));
            var directions = new Rng(plan.Seed ^ DirectionNoise);
            return Best(SummonTries, () =>
            {
                double a = (yaw + directions.Range(-k.SummonYaw, k.SummonYaw)) * Math.PI / 180;
                // the direction from the presser to the start, as an angle from +x toward +z
                return shape.Build(presser, arc, Math.Atan2(Math.Cos(a), Math.Sin(a)), speed, length);
            }, terrain, clear, players, k.PlayerClearSummoned * Math.Min(1, Tuning.Distance), avoid,
                        avoidHeights, plan.Height);
        }

        /// <summary>The same start aimed at a new position; false to keep the old path.</summary>
        internal static bool Retarget(TornadoPlan plan, Point2 target, out TornadoPath path)
        {
            path = null;
            var k = plan.Spec;
            var old = plan.Path;
            var start = old.Start;
            double distance = start.DistanceTo(target);
            // Nearer the start than the miss distance: it already starts as close as it was going to pass.
            if (distance > k.RetargetMax || distance <= plan.Miss
                || distance < (plan.Summoned ? k.RetargetMinSummoned : k.RetargetMin)) return false;
            double direction = Math.Atan2(start.Z - target.Z, start.X - target.X);
            var shape = new Shape(plan, plan.Summoned ? k.SummonApproachRadius : k.BendRadius);
            double arc = shape.ArcAt(distance, 0);
            // Long enough for the whole life, which grows with a new arrival: all of it with a hold, a later one without.
            double length = k.HoldMax > 0 ? arc + old.Speed * (k.HoldMax + k.LongDissipation * Tuning.Ending)
                                          : old.Speed * (plan.Life + Math.Max(0, arc / old.Speed - old.ArrivalAge));
            path = StopAtEdge(shape.Build(target, arc, direction, old.Speed, length));
            return true;
        }

        // A path that would leave the world after passing its target stops at the edge instead.
        private static TornadoPath StopAtEdge(TornadoPath path)
        {
            for (int i = 1; i < path.Points.Length; i++)
            {
                var p = path.Points[i];
                if (path.Arc[i] <= path.ClosestArc || (Math.Abs(p.X) <= Edge && Math.Abs(p.Z) <= Edge)) continue;
                var points = new Point2[i];
                var arc = new double[i];
                Array.Copy(path.Points, points, i);
                Array.Copy(path.Arc, arc, i);
                return new TornadoPath(points, arc, path.Speed, path.ClosestArc) { Faults = path.Faults, Why = path.Why };
            }
            return path;
        }

        internal static bool InBounds(TornadoPath path)
        {
            foreach (var p in path.Points)
                if (Math.Abs(p.X) > Edge || Math.Abs(p.Z) > Edge) return false;
            return true;
        }

        private static TornadoPath Best(int tries, Func<TornadoPath> next, TerrainProbe terrain, Func<TornadoPath, bool> clear,
                                        IReadOnlyList<Point2> players, double playerClear, IReadOnlyList<Point2> avoid = null,
                                        IReadOnlyList<double> avoidHeights = null, double height = 0)
        {
            TornadoPath best = null;
            double bestApart = 0;
            for (int i = 0; i < tries; i++)
            {
                var path = next();
                Judge(path, terrain, clear);
                if (players != null && NearAny(path.Start, players, playerClear)) Fault(path, TooCloseFault, "near a player");
                double apart = double.MaxValue;
                // 1 is far enough.
                for (int k = 0; avoid != null && k < avoid.Count; k++)
                    apart = Math.Min(apart, path.Start.DistanceTo(avoid[k])
                                            / (avoidHeights != null ? Apart(height, avoidHeights[k]) : StartApart));
                if (apart < 1) Fault(path, NearAnotherFault, "near another");
                if (best == null || path.Faults < best.Faults || path.Faults == best.Faults && apart > bestApart) { best = path; bestApart = apart; }
                if (best.Faults == 0) break;
            }
            return StopAtEdge(best);
        }

        private static bool NearAny(Point2 p, IReadOnlyList<Point2> players, double distance)
        {
            for (int i = 0; i < players.Count; i++)
                if (p.DistanceTo(players[i]) < distance) return true;
            return false;
        }

        private static void Fault(TornadoPath path, int weight, string why)
        {
            path.Faults += weight;
            path.Why += path.Why.Length == 0 ? why : ", " + why;
        }

        // Leaving the world outweighs everything else.
        private static void Judge(TornadoPath path, TerrainProbe terrain, Func<TornadoPath, bool> clear)
        {
            path.Faults = 0;
            path.Why = "";
            if (!InBounds(path)) Fault(path, 1000, "outside");
            if (clear != null && !clear(path)) Fault(path, 1, "view blocked");
            if (terrain == null) return;
            if (terrain(path.Start.X, path.Start.Z, out var h0) && h0 < SeaLevel) Fault(path, 2, "sea");
            var heights = new List<double>();
            for (int i = 0; i < path.Points.Length && path.Arc[i] <= path.ClosestArc; i++)
                heights.Add(terrain(path.Points[i].X, path.Points[i].Z, out var h) ? Math.Max(h, SeaLevel) : double.NaN);
            int span = (int)(20 / Step);
            for (int i = span; i < heights.Count; i++)
                if (Math.Abs(heights[i] - heights[i - span]) > 20) { Fault(path, 1, "steep"); return; }
        }

        /// <summary>The bends either side of the closest point, in its own frame: along the travel there, and across it.</summary>
        private sealed class Shape
        {
            private readonly double _miss, _approach, _departure;
            private readonly int _side;
            private readonly uint _seed;

            internal Shape(TornadoPlan plan, double approachRadius)
            {
                _miss = plan.Miss;
                _side = plan.Side;
                _seed = plan.Seed;
                _approach = 1 / approachRadius;
                _departure = 1 / plan.Spec.BendRadius;
            }

            // Steps of Step metres away from the closest point; sign -1 walks back up the path.
            private IEnumerable<Point2> Walk(int sign, uint noise, double curvature, double most)
            {
                var rng = new Rng(_seed ^ noise);
                double sweep = SweepShare * new Rng(_seed ^ noise ^ 0x5be0cd19).Range(-1, 1);
                double a = rng.Range(-1, 1), b = rng.Range(-1, 1), knot = 0, along = 0, across = 0, heading = 0;
                for (double s = 0; ; s += Step)
                {
                    yield return new Point2(along, across);
                    double mid = s + Step / 2;
                    while (mid > knot + NoiseSpacing)
                    {
                        knot += NoiseSpacing;
                        a = b;
                        b = rng.Range(-1, 1);
                    }
                    double bend = (sweep + (1 - SweepShare) * (a + (b - a) * (mid - knot) / NoiseSpacing)) * curvature;
                    double next = Math.Max(-most, Math.Min(most, heading + bend * Step));
                    double h = (heading + next) / 2;
                    heading = next;
                    along += sign * Step * Math.Cos(h);
                    across += sign * Step * Math.Sin(h);
                }
            }

            // The target sits at (0, -_side * _miss).
            private double FromTarget(Point2 p)
            {
                double across = p.Z + _side * _miss;
                return Math.Sqrt(p.X * p.X + across * across);
            }

            /// <summary>Metres of path before the closest point for the start to be this far from the target, and at
            /// least <paramref name="atLeast"/>.</summary>
            internal double ArcAt(double distance, double atLeast)
            {
                double s = 0;
                var last = new Point2(0, 0);
                foreach (var p in Walk(-1, ApproachNoise, _approach, MaxTurn))
                {
                    if (FromTarget(p) >= distance)
                    {
                        if (s == 0) return atLeast;
                        // Where on the straight piece between the two points the distance is exactly this.
                        double lo = 0, hi = 1;
                        for (int i = 0; i < 40; i++)
                        {
                            double t = (lo + hi) / 2;
                            var q = new Point2(last.X + (p.X - last.X) * t, last.Z + (p.Z - last.Z) * t);
                            if (FromTarget(q) < distance) lo = t; else hi = t;
                        }
                        return Math.Max(s - Step + Step * hi, atLeast);
                    }
                    last = p;
                    s += Step;
                }
                return atLeast; // not reached: the walk has no end
            }

            /// <param name="direction">From the target to the start, radians from +x toward +z.</param>
            internal TornadoPath Build(Point2 target, double arc, double direction, double speed, double length)
            {
                var back = new List<Point2>();   // back[i] is i * Step before the closest point
                foreach (var p in Walk(-1, ApproachNoise, _approach, MaxTurn))
                {
                    back.Add(p);
                    if ((back.Count - 1) * Step >= arc) break;
                }
                var points = new List<Point2>();
                var arcs = new List<double>();
                int whole = back.Count - 1;
                if (whole * Step > arc)
                {
                    double t = (arc - (whole - 1) * Step) / Step;
                    Point2 a = back[whole - 1], b = back[whole];
                    points.Add(new Point2(a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t));
                    arcs.Add(0);
                    whole--;
                }
                for (int i = whole; i >= 0; i--)
                {
                    double at = arc - i * Step;
                    if (arcs.Count > 0 && at - arcs[arcs.Count - 1] < 1e-6) continue;
                    points.Add(back[i]);
                    arcs.Add(at);
                }
                int skip = 1;
                double s = arc;
                foreach (var p in Walk(1, DepartureNoise, _departure, MaxTurnAway))
                {
                    if (skip-- > 0) continue;
                    if (s >= length) break;
                    s += Step;
                    points.Add(p);
                    arcs.Add(s);
                }

                // Turn and move it so the start lies in the wanted direction from the target.
                Point2 from = points[0];
                double turn = direction - Math.Atan2(from.Z + _side * _miss, from.X);
                double cos = Math.Cos(turn), sin = Math.Sin(turn);
                var world = new Point2[points.Count];
                for (int i = 0; i < world.Length; i++)
                {
                    double x = points[i].X, z = points[i].Z + _side * _miss;
                    world[i] = new Point2(target.X + x * cos - z * sin, target.Z + x * sin + z * cos);
                }
                return new TornadoPath(world, arcs.ToArray(), speed, arc);
            }
        }
    }
}
