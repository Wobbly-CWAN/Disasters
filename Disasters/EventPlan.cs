using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>Only read from worlds saved before <see cref="Pace"/>. Stored by name.</summary>
    internal enum Frequency { Off, Rare, Sometimes, Often }

    /// <summary>One tornado of a random event: its plan, and how long after the first one's it begins.</summary>
    internal struct EventMember
    {
        internal TornadoPlan Plan;
        internal double Delay;
        /// <summary>Whom it heads for.</summary>
        internal int Target;
    }

    /// <summary>Another live tornado, as far as the spacing between them goes.</summary>
    internal struct Neighbour
    {
        internal TornadoPlan Plan;
        /// <summary>The clock when its buildup began.</summary>
        internal double Born;
        /// <summary>Whom it heads for.</summary>
        internal int Target;
    }

    /// <summary>What a random event is made of: how many, at whom, from where and when.</summary>
    internal static class RandomEvent
    {
        private const double OneShare = 0.70, TwoShare = 0.18, ThreeShare = 0.07, FourShare = 0.03;
        internal const double MinStep = 5, MaxStep = 25, ArrivalApart = 20, HeadingApart = 40;
        private const int HeadingTries = 64;

        internal static int Count(uint seed, int most)
        {
            double u = new Rng(seed ^ 0x8da6b343).Next01();
            int count = u < OneShare ? 1 : u < OneShare + TwoShare ? 2
                      : u < OneShare + TwoShare + ThreeShare ? 3 : u < OneShare + TwoShare + ThreeShare + FourShare ? 4 : 5;
            return Math.Max(1, Math.Min(count, most));
        }

        /// <summary>Empty when there is nobody to head for. All are of one kind, and a supertornado comes alone.</summary>
        /// <param name="all">Every living local player.</param>
        internal static List<EventMember> Build(uint seed, IReadOnlyList<TargetPlayer> players, int most, TornadoKind kind,
                                                TerrainProbe terrain = null, IReadOnlyList<Point2> all = null)
        {
            int count = kind == TornadoKind.Super ? 1 : Count(seed, most);
            var targets = Targets.Deal(players, count, new Rng(seed ^ 0x1b873593));
            var members = new List<EventMember>();
            var steps = new Rng(seed ^ 0x6c8e9cf5);
            double delay = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                uint own = seed + (uint)i * 0x9e3779b9u;
                var plan = Apart(own, kind, target, members, terrain, all);
                if (i > 0) delay += steps.Range(MinStep, MaxStep);
                // Only later, never sooner, so this settles.
                for (bool moved = true; moved;)
                {
                    moved = false;
                    foreach (var other in members)
                    {
                        if (other.Target != target.Key) continue;
                        double theirs = Arrival(other.Plan, other.Delay);
                        if (Math.Abs(Arrival(plan, delay) - theirs) >= ArrivalApart - 1e-6) continue;
                        delay = theirs + ArrivalApart - Arrival(plan, 0);
                        moved = true;
                    }
                }
                members.Add(new EventMember { Plan = plan, Delay = delay, Target = target.Key });
            }
            return members;
        }

        /// <summary>Seconds from the event's start to this one reaching its player, as planned.</summary>
        internal static double Arrival(TornadoPlan plan, double delay) => delay + plan.Buildup + plan.PlannedArrival;

        /// <summary>The direction from the target to the path's start, degrees.</summary>
        internal static double Heading(TornadoPlan plan, Point2 target) => Heading(plan.Path, target);

        private static double Heading(TornadoPath path, Point2 target) =>
            Math.Atan2(path.Start.Z - target.Z, path.Start.X - target.X) * 180 / Math.PI;

        internal static double Between(double a, double b) => Math.Abs(((a - b) % 360 + 540) % 360 - 180);

        /// <summary>Whether two at one player come from well apart and arrive well apart. Born is the clock when a buildup
        /// began, aim the position its path is aimed at.</summary>
        internal static bool Spaced(TornadoPlan plan, TornadoPath path, Point2 aim, double born, Neighbour other)
        {
            double arrives = born + plan.Buildup + path.ArrivalAge;
            double theirs = other.Born + other.Plan.Buildup + other.Plan.Path.ArrivalAge;
            return Math.Abs(arrives - theirs) >= ArrivalApart - 1e-6
                   && Between(Heading(path, aim), Heading(other.Plan.Path, other.Plan.Aim)) >= HeadingApart - 1e-6;
        }

        /// <summary>The re-aim at touchdown. The old path stays when the new one would bring it too close to another at the
        /// same player.</summary>
        /// <param name="key">Whom it headed for until now.</param>
        /// <param name="newKey">Whom the new aim is at.</param>
        internal static bool ReAim(TornadoPlan plan, double born, int key, int newKey, Point2 at, bool valid,
                                   IReadOnlyList<Neighbour> others) =>
            plan.ReAim(at, valid, path =>
            {
                foreach (var other in others)
                    // One that wasn't spaced before has nothing to lose.
                    if (other.Target == newKey && !Spaced(plan, path, at, born, other)
                        && (newKey != key || Spaced(plan, plan.Path, plan.Aim, born, other))) return false;
                return true;
            });

        // A plan that comes from well apart from the others at the same player: other seeds are tried until one does.
        private static TornadoPlan Apart(uint seed, TornadoKind kind, TargetPlayer target, List<EventMember> others,
                                         TerrainProbe terrain, IReadOnlyList<Point2> all)
        {
            TornadoPlan best = null;
            double bestApart = -1;
            for (int i = 0; i < HeadingTries && bestApart < 1; i++)
            {
                var plan = TornadoPlan.Natural(seed + (uint)i * 0x632be5abu, kind, target.Point, terrain, null, all);
                // 1 is far enough, for the headings at one player and for all the starts.
                double apart = 2;
                foreach (var other in others)
                {
                    apart = Math.Min(apart, plan.Path.Start.DistanceTo(other.Plan.Path.Start)
                                            / PathBuilder.Apart(plan.Height, other.Plan.Height));
                    if (other.Target == target.Key)
                        apart = Math.Min(apart, Between(Heading(plan, target.Point), Heading(other.Plan, target.Point)) / HeadingApart);
                }
                if (apart <= bestApart) continue;
                best = plan;
                bestApart = apart;
            }
            return best;
        }
    }
}
