using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>What decided that a tornado dies. Stored and sent as a byte: never renumber.</summary>
    internal enum EndCause : byte { None = 0, Unseen = 1, OffTheMap = 2, LastLimit = 3 }

    /// <summary>A plan's resolved numbers: with its path's points, all another machine needs to show the same tornado.
    /// </summary>
    internal struct TornadoValues
    {
        /// <summary>Only for looks on the receiving side.</summary>
        internal uint Seed;
        internal TornadoKind Kind;
        internal bool Summoned;
        internal double Height, Buildup, Life, Growth, Dissipation, Speed, Arrival;
    }

    /// <summary>Everything decided about one tornado, from its seed, its kind and the positions it was given. Times are
    /// ages in seconds: 0 is touchdown, the buildup comes before it.</summary>
    internal sealed class TornadoPlan
    {
        internal uint Seed { get; private set; }
        internal TornadoKind Kind { get; private set; }
        internal KindSpec Spec => KindSpec.Of(Kind);
        internal bool Summoned { get; private set; }
        /// <summary>Its size: see <see cref="KindSpec.Stretch"/>.</summary>
        internal double Height { get; private set; }
        /// <summary>How tall it stands, metres.</summary>
        internal double Tall => Height * Spec.Stretch;
        /// <summary>How far the path passes from the target.</summary>
        internal double Miss { get; private set; }
        /// <summary>Which side of the path the target is on: -1 or 1.</summary>
        internal int Side { get; private set; }
        internal double Buildup { get; private set; }
        internal double Life { get; private set; }
        internal double Growth { get; private set; }
        internal double Dissipation { get; private set; }
        /// <summary>The age from which it may die once nobody sees it.</summary>
        internal double Stay { get; private set; }
        /// <summary>The age at which its path should leave the map.</summary>
        internal double Leave { get; private set; }
        /// <summary>The age at which it dies wherever it is.</summary>
        internal double Last { get; private set; }
        /// <summary>When it ends is decided, and <see cref="Life"/> is final. Before that, Life is the longest it can be.</summary>
        internal bool Settled { get; private set; }
        internal double BreathePeriod { get; private set; }
        /// <summary>The arrival age at planning time; Path.ArrivalAge changes if it re-aims.</summary>
        internal double PlannedArrival { get; private set; }
        internal TornadoPath Path { get; private set; }
        /// <summary>The position the path was last aimed at.</summary>
        internal Point2 Aim { get; private set; }
        internal bool ReAimed { get; private set; }

        private sealed class Draws
        {
            internal double Height, MissShare, BreathePeriod, StartDistance, Speed, Stay, Stretch;
        }

        /// <summary>One that comes by itself, heading for <paramref name="target"/>.</summary>
        /// <param name="players">Every living local player, for the kinds that must not start near any of them.</param>
        internal static TornadoPlan Natural(uint seed, TornadoKind kind, Point2 target, TerrainProbe terrain = null,
                                            double? height = null, IReadOnlyList<Point2> players = null)
        {
            var plan = Start(seed, kind, false, height, out var d);
            var spec = plan.Spec;
            plan.Miss = d.MissShare * plan.Height;
            plan.Buildup = spec.Buildup * d.Stretch * Tuning.Buildup;
            plan.Aim = target;
            plan.Draw(d, spec.DissipationRandom);
            plan.Path = PathBuilder.Natural(plan, target, d.StartDistance, d.Speed, terrain, players);
            plan.PlannedArrival = plan.Path.ArrivalAge;
            plan.TimeFromPath();
            return plan;
        }

        /// <summary>One a player asked for: it starts where their camera looks and comes toward them.</summary>
        /// <param name="yaw">The camera's yaw in degrees, Unity's way: 0 is +z, 90 is +x.</param>
        /// <param name="clear">Whether the player can see the path's start; null for no test.</param>
        /// <param name="players">Every living local player, the presser included.</param>
        /// <param name="stay">Seconds it stays at least; null for its own draw.</param>
        internal static TornadoPlan Summon(uint seed, TornadoKind kind, Point2 presser, double yaw, TerrainProbe terrain = null,
                                           Func<TornadoPath, bool> clear = null, double? height = null,
                                           IReadOnlyList<Point2> players = null, IReadOnlyList<Point2> avoid = null,
                                           IReadOnlyList<double> arrivals = null, IReadOnlyList<double> avoidHeights = null,
                                           double? stay = null)
        {
            var plan = Start(seed, kind, true, height, out var d);
            var spec = plan.Spec;
            double start = Math.Max(d.StartDistance, spec.StartPerHeight * plan.Height) * Tuning.Distance;
            plan.Miss = Math.Min(d.MissShare * plan.Height,
                                 Math.Min(spec.SummonMissMaxOfHeight * plan.Height, spec.SummonMissMaxOfStart * start));
            plan.Buildup = spec.Buildup * d.Stretch * Tuning.Buildup;
            plan.Aim = presser;
            plan.Draw(d, spec.Dissipation, stay);
            plan.Path = PathBuilder.Summon(plan, presser, yaw, start, d.Speed, terrain, clear, players, avoid, avoidHeights);
            plan.PlannedArrival = plan.Path.ArrivalAge;
            if (arrivals != null) plan.Buildup += Wait(plan.Buildup + plan.PlannedArrival, arrivals);
            plan.TimeFromPath();
            return plan;
        }

        /// <summary>The one second look, at touchdown: the same start, size, miss and speed, aimed at where the player is
        /// now. Returns false and keeps the path if the player can't be aimed at or <paramref name="allowed"/> turns the new
        /// path down. It only ever acts once.</summary>
        internal bool ReAim(Point2 target, bool targetValid, Func<TornadoPath, bool> allowed = null)
        {
            if (ReAimed) return false;
            ReAimed = true;
            if (!targetValid || !PathBuilder.Retarget(this, target, out var path)) return false;
            if (allowed != null && !allowed(path)) return false;
            Path = path;
            Aim = target;
            TimeFromPath();
            return true;
        }

        internal TornadoValues Values() => new TornadoValues
        {
            Seed = Seed, Kind = Kind, Summoned = Summoned, Height = Height, Buildup = Buildup, Life = Life, Growth = Growth,
            Dissipation = Dissipation, Speed = Path.Speed, Arrival = Path.ArrivalAge,
        };

        /// <summary>A plan made elsewhere, from its numbers and <see cref="TornadoPath.Sample"/>'s points. It is never aimed
        /// again: a new path comes with new values.</summary>
        internal static TornadoPlan FromValues(TornadoValues v, Point2[] samples)
        {
            var plan = Start(v.Seed, v.Kind, v.Summoned, v.Height, out _);
            plan.Buildup = v.Buildup;
            plan.Life = v.Life;
            plan.Growth = v.Growth;
            plan.Dissipation = v.Dissipation;
            plan.PlannedArrival = v.Arrival;
            plan.Path = TornadoPath.FromSamples(samples, v.Speed, v.Arrival * v.Speed);
            plan.ReAimed = true;
            plan.Settled = true;
            return plan;
        }

        private const double ArrivalGap = 10, LongestWait = 20;

        private static double Wait(double arrival, IReadOnlyList<double> others)
        {
            double best = 0, bestGap = -1;
            for (double wait = 0; wait <= LongestWait; wait += 1)
            {
                double gap = double.MaxValue;
                foreach (double other in others) gap = Math.Min(gap, Math.Abs(arrival + wait - other));
                if (gap <= bestGap) continue;
                best = wait;
                bestGap = gap;
                if (gap >= ArrivalGap) break;
            }
            return best;
        }

        private const double ChosenLeave = 1.1;

        private void Draw(Draws d, double dissipation, double? stay = null)
        {
            Stay = stay ?? d.Stay * Tuning.Lifetime;
            // A path may head out up to half a bend before its leave age. With a stay that was chosen, leave a little after it,
            // or a supertornado could end before the stay is over.
            Leave = Stay * (stay.HasValue ? Math.Max(ChosenLeave, Spec.LeaveAfter) : Spec.LeaveAfter);
            Dissipation = dissipation * Tuning.Ending;
        }

        // Until its end is decided it lives to where its path leaves the map.
        private void TimeFromPath()
        {
            // Aimed again at someone close by it may arrive within seconds: it never grows in less than 8.
            Growth = Math.Max(8, Spec.GrowthOfArrival * Path.ArrivalAge);
            Last = Math.Max(KindSpec.StayMost * Tuning.Lifetime, Path.ArrivalAge + LeastStay);
            Stay = Math.Min(Math.Max(Stay, Path.ArrivalAge + LeastStay), Math.Min(Path.OutAge, Last));
            Life = Math.Min(Path.OutAge, Last) + EaseOut + Dissipation;
        }

        // Its full size settles over the last seconds before it thins.
        private const double EaseOut = 2, LeastStay = 45;

        /// <summary>Why it should begin to die at this age, or None.</summary>
        /// <param name="unseen">No local player has seen it for a while.</param>
        internal EndCause Due(double age, bool unseen) =>
            Settled ? EndCause.None
            : age >= Path.OutAge ? EndCause.OffTheMap
            : age >= Last ? EndCause.LastLimit
            : age >= Stay && unseen ? EndCause.Unseen : EndCause.None;

        /// <summary>Its end is decided: from this age it dissipates, watched or not. Nothing jumps.</summary>
        internal void BeginEnd(double age)
        {
            if (Settled) return;
            Settled = true;
            Life = age + EaseOut + Dissipation;
        }

        private static TornadoPlan Start(uint seed, TornadoKind kind, bool summoned, double? height, out Draws d)
        {
            // Drawn in one fixed order, whether used or not: changing it changes every seed's tornado.
            var spec = KindSpec.Of(kind);
            var rng = new Rng(seed);
            d = new Draws { Height = rng.Next01() };
            double band = rng.Next01(), within = rng.Next01();
            int side = rng.Sign();
            d.MissShare = band < spec.DirectShare ? within * spec.DirectMissMax
                        : band < spec.DirectShare + spec.NearShare ? spec.NearMissMin + within * (spec.NearMissMax - spec.NearMissMin)
                        : spec.CloseMissMin + within * (spec.CloseMissMax - spec.CloseMissMin);
            d.BreathePeriod = rng.Range(7, 11);
            d.StartDistance = summoned ? rng.Range(spec.StartMinSummoned, spec.StartMaxSummoned)
                                       : rng.Range(spec.StartMinRandom, spec.StartMaxRandom);
            d.Speed = rng.Next01();
            d.Stay = rng.Range(spec.StayMin, spec.StayMax);
            rng.Next01();   // not used: the draws after it stay as they were
            d.Stretch = rng.Range(0.85, 1.25);
            return new TornadoPlan
            {
                Seed = seed,
                Kind = kind,
                Summoned = summoned,
                Side = side,
                BreathePeriod = d.BreathePeriod,
                Height = height ?? (spec.HeightMin + spec.HeightRange * Math.Pow(d.Height, spec.HeightPower))
                                   * (kind == TornadoKind.Super ? Tuning.SuperSize : Tuning.Size),
            };
        }
    }
}
