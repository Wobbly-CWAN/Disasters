using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>The way on after a tornado has passed its player: across the island from one place inland to the next, in wide
    /// bends, and in the end out over the sea. It keeps away from where it passed, so it comes by once.</summary>
    internal static class Onward
    {
        private const double Step = 10, Settle = 60, NoiseSpacing = 90, NoiseShare = 0.3, GiveUp = 4000;
        private const int Tries = 12, Places = 24;
        private const uint Noise = 0x6a09e667;

        internal static TornadoPath From(TornadoPlan plan, Point2 passed, TornadoPath approach)
        {
            TornadoPath best = null;
            double least = double.MaxValue;
            for (uint i = 0; i < Tries && least > 1; i++)
            {
                var path = Walk(plan, passed, approach, new Rng(plan.Seed ^ Noise ^ (i * 0x9e3779b1u)), out double bad);
                if (bad >= least) continue;
                least = bad;
                best = path;
            }
            return best;
        }

        private static double Wrap(double a) => Math.IEEERemainder(a, 2 * Math.PI);

        // Over 1 is worth another try.
        private static TornadoPath Walk(TornadoPlan plan, Point2 passed, TornadoPath approach, Rng rng, out double bad)
        {
            double radius = plan.Spec.BendRadius, speed = approach.Speed, away = 1.3 * plan.Spec.PullFactor * plan.Height;
            var points = new List<Point2>(approach.Points);
            var arcs = new List<double>(approach.Arc);
            var at = points[points.Count - 1];
            var before = points[Math.Max(0, points.Count - 2)];
            double heading = Math.Atan2(at.Z - before.Z, at.X - before.X), bend = 0, arc = approach.ClosestArc;
            double leave = Math.Max(plan.Leave * speed, arc + radius);
            var to = Place(rng, at, heading, radius, passed, away);
            double since = 0, reach = 1.6 * at.DistanceTo(to), a = rng.Range(-1, 1), b = rng.Range(-1, 1), knot = 0, walked = 0;
            double? gone = null;
            bool leaving = false, clear = false, back = false;
            int steps = 0, land = 0;
            for (double end = arc + 1e5; arc < end; walked += Step)
            {
                if (!gone.HasValue && Island.Outside(at) && (leaving || arc >= leave - 0.5 * radius))
                {
                    gone = arc;
                    end = arc + speed * (plan.Dissipation + 15);
                    double way = OpenSea(at, heading, end - arc);
                    to = new Point2(at.X + 1e5 * Math.Cos(way), at.Z + 1e5 * Math.Sin(way));
                    leaving = true;
                }
                if (!gone.HasValue && arc > leave + GiveUp) break;
                // The turn it takes to head out is worth up to a few bends.
                if (!leaving && arc + Island.OutsideIn(at) + 2 * radius >= leave)
                {
                    var exit = Exit(at, heading, radius, passed, away, out double cost);
                    if (arc + cost >= leave) { leaving = true; to = exit; }
                }
                if (!leaving && (at.DistanceTo(to) < 0.8 * radius || since > reach))
                {
                    to = Place(rng, at, heading, radius, passed, away);
                    since = 0;
                    reach = 1.6 * at.DistanceTo(to);
                }
                // An exit it circles round: straight on for it, or for another.
                else if (leaving && !gone.HasValue && at.DistanceTo(to) < Step) to = new Point2(at.X + 1e4 * Math.Cos(heading), at.Z + 1e4 * Math.Sin(heading));
                while (walked > knot + NoiseSpacing) { knot += NoiseSpacing; a = b; b = rng.Range(-1, 1); }
                double wanted = Wrap(Math.Atan2(to.Z - at.Z, to.X - at.X) - heading) / (0.6 * radius), most = (1 - NoiseShare) / radius;
                wanted = Math.Max(-most, Math.Min(most, wanted)) + NoiseShare / radius * (a + (b - a) * (walked - knot) / NoiseSpacing);
                double change = Step / Settle / radius;
                bend += Math.Max(-change, Math.Min(change, wanted - bend));
                double middle = heading + bend * Step / 2;
                heading += bend * Step;
                at = new Point2(at.X + Step * Math.Cos(middle), at.Z + Step * Math.Sin(middle));
                arc += Step;
                since += Step;
                points.Add(at);
                arcs.Add(arc);
                if (at.DistanceTo(passed) > away) clear = true;
                else back |= clear;
                if (leaving) continue;
                steps++;
                if (Island.Land(at)) land++;
            }
            double late = gone.HasValue ? Math.Max(0, Math.Abs(gone.Value - leave) / leave - 0.15) : 100;
            bad = (back ? 10 : 0) + (steps > 0 ? 5 * (1 - (double)land / steps) : 0) + 10 * late;
            return new TornadoPath(points.ToArray(), arcs.ToArray(), speed, approach.ClosestArc, gone) { Faults = approach.Faults, Why = approach.Why };
        }

        // The least turn that keeps it off the land while it dies.
        private static double OpenSea(Point2 at, double heading, double length)
        {
            for (int i = 0; i < 12; i++)
            {
                double way = heading + (i + 1) / 2 * (i % 2 == 0 ? 1 : -1) * Math.PI / 12;
                bool open = true;
                for (double s = 100; s < length + 100 && open; s += 50)
                    open = Island.LandIn(new Point2(at.X + s * Math.Cos(way), at.Z + s * Math.Sin(way))) >= 100;
                if (open) return way;
            }
            return heading;
        }

        // The nearest way out, counting the turn it takes.
        private static Point2 Exit(Point2 at, double heading, double radius, Point2 passed, double away, out double cost)
        {
            var best = at;
            cost = double.MaxValue;
            foreach (var p in Island.Exits)
            {
                double d = at.DistanceTo(p);
                if (d >= cost) continue;
                double all = d + 0.6 * radius * Math.Abs(Wrap(Math.Atan2(p.Z - at.Z, p.X - at.X) - heading));
                // Not back over the player, unless there is no other way.
                if (FromLine(passed, at, p) < away) all += 800;
                if (all >= cost) continue;
                cost = all;
                best = p;
            }
            return best;
        }

        // A place inland to head for: well ahead, mostly over land, and not back past the player.
        private static Point2 Place(Rng rng, Point2 at, double heading, double radius, Point2 passed, double away)
        {
            var best = new Point2(0, 0);
            double most = double.MinValue;
            for (int i = 0; i < Places; i++)
            {
                var p = new Point2(rng.Range(-1300, 1300), rng.Range(-1300, 1300));
                double d = at.DistanceTo(p), turn = Math.Abs(Wrap(Math.Atan2(p.Z - at.Z, p.X - at.X) - heading));
                double score = -Math.Max(0, turn - 0.8) - (d < 2 * radius ? 1.5 : 0) - Math.Max(0, d - 1100) / 400
                               - (Island.Land(p) ? 0 : 1) - (Island.OutsideIn(p) < 200 ? 1 : 0);
                if (Math.Min(FromLine(passed, at, p), p.DistanceTo(passed)) < away + 0.3 * radius) score -= 2;
                int land = 0;
                for (int k = 1; k <= 8; k++)
                    if (Island.Land(new Point2(at.X + (p.X - at.X) * k / 8, at.Z + (p.Z - at.Z) * k / 8))) land++;
                score -= 2 * (1 - land / 8.0);
                if (score <= most) continue;
                most = score;
                best = p;
            }
            return best;
        }

        private static double FromLine(Point2 p, Point2 a, Point2 b)
        {
            double x = b.X - a.X, z = b.Z - a.Z, length = x * x + z * z;
            // Just past it, the start of the line is always near.
            double t = Math.Max(0.3, Math.Min(1, length <= 0 ? 0 : ((p.X - a.X) * x + (p.Z - a.Z) * z) / length));
            return p.DistanceTo(new Point2(a.X + x * t, a.Z + z * t));
        }
    }
}
