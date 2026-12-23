using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>How often tornados come by themselves. Stored by name in the world's settings.</summary>
    internal enum Frequency { Off, Rare, Sometimes, Often }

    internal enum EventTrigger { None, Gap, NaturalStorm }

    /// <summary>When a random event is due. It counts only the free-roam time it is handed.</summary>
    internal sealed class EventSchedule
    {
        internal const double Cooldown = 300, Retry = 60, StormDelay = 20, StormChance = 0.5;

        private readonly Rng _rng;
        private double _factor, _elapsed, _cooldown, _retry;
        private double? _storm;
        private bool _wasStorm;

        internal EventSchedule(uint seed)
        {
            _rng = new Rng(seed ^ 0x4cf5ad43);
            _factor = Draw();
        }

        internal static double AverageGap(Frequency f) =>
            f == Frequency.Rare ? 3600 : f == Frequency.Sometimes ? 1500 : f == Frequency.Often ? 600 : double.PositiveInfinity;

        /// <summary>Seconds of free roam from now to the next event by the gap alone.</summary>
        internal double Left(Frequency f) => Math.Max(0, _factor * AverageGap(f) - _elapsed);

        /// <summary>One step. Anything but None means: start an event now, then call <see cref="Started"/> or
        /// <see cref="Nobody"/>.</summary>
        /// <param name="eligible">Free roam on the island, offline, nobody on a job that tornados leave alone.</param>
        /// <param name="busy">A disaster is live.</param>
        /// <param name="naturalStorm">The weather is a storm that isn't the mod's.</param>
        internal EventTrigger Tick(double seconds, Frequency f, bool eligible, bool busy, bool naturalStorm)
        {
            if (eligible && !busy && f != Frequency.Off)
            {
                _elapsed += seconds;
                _cooldown = Math.Max(0, _cooldown - seconds);
                _retry = Math.Max(0, _retry - seconds);
            }

            bool began = naturalStorm && !_wasStorm;
            _wasStorm = naturalStorm;
            if (!naturalStorm) _storm = null;
            else if (began && _cooldown <= 0 && f != Frequency.Off && _rng.Next01() < StormChance) _storm = StormDelay;
            if (_storm.HasValue)
            {
                _storm -= seconds;
                if (_storm <= 0)
                {
                    // Whatever stands in the way now, this storm has had its chance.
                    _storm = null;
                    if (eligible && !busy && f != Frequency.Off) return EventTrigger.NaturalStorm;
                }
            }

            if (!eligible || busy || f == Frequency.Off || _cooldown > 0 || _retry > 0) return EventTrigger.None;
            return Left(f) <= 0 ? EventTrigger.Gap : EventTrigger.None;
        }

        internal void Started()
        {
            _elapsed = 0;
            _factor = Draw();
            _cooldown = Cooldown;
            _storm = null;
        }

        /// <summary>There was nobody to head for: try again in a minute.</summary>
        internal void Nobody() => _retry = Retry;

        private double Draw() => _rng.Range(0.6, 1.4);
    }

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

        /// <summary>Empty when there is nobody to head for. Each one is rolled on its own, so any mix can come.</summary>
        /// <param name="all">Every living local player.</param>
        internal static List<EventMember> Build(uint seed, IReadOnlyList<TargetPlayer> players, int most, bool supers,
                                                TerrainProbe terrain = null, IReadOnlyList<Point2> all = null)
        {
            int count = Count(seed, most);
            var targets = Targets.Deal(players, count, new Rng(seed ^ 0x1b873593));
            var members = new List<EventMember>();
            var steps = new Rng(seed ^ 0x6c8e9cf5);
            double delay = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                uint own = seed + (uint)i * 0x9e3779b9u;
                var kind = supers ? KindRoll.Pick(own, KindRoll.RandomEventChance) : TornadoKind.Normal;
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
