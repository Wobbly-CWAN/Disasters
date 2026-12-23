using System;
using System.Collections.Generic;

namespace Disasters
{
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
        internal double Height { get; private set; }
        /// <summary>How far the path passes from the target.</summary>
        internal double Miss { get; private set; }
        /// <summary>Which side of the path the target is on: -1 or 1.</summary>
        internal int Side { get; private set; }
        internal double Buildup { get; private set; }
        internal double Life { get; private set; }
        internal double Growth { get; private set; }
        internal double Dissipation { get; private set; }
        /// <summary>Seconds from the arrival to the dissipation, for a kind that has one.</summary>
        private double Hold { get; set; }
        internal double BreathePeriod { get; private set; }
        /// <summary>The arrival age at planning time; Path.ArrivalAge changes if it re-aims.</summary>
        internal double PlannedArrival { get; private set; }
        internal TornadoPath Path { get; private set; }
        /// <summary>The position the path was last aimed at.</summary>
        internal Point2 Aim { get; private set; }
        internal bool ReAimed { get; private set; }

        private sealed class Draws
        {
            internal double Height, MissShare, BreathePeriod, StartDistance, Speed, Life, After, Stretch;
        }

        /// <summary>One that comes by itself, heading for <paramref name="target"/>.</summary>
        /// <param name="players">Every living local player, for the kinds that must not start near any of them.</param>
        internal static TornadoPlan Natural(uint seed, TornadoKind kind, Point2 target, TerrainProbe terrain = null,
                                            double? height = null, IReadOnlyList<Point2> players = null)
        {
            var plan = Start(seed, kind, false, height, out var d);
            var spec = plan.Spec;
            plan.Miss = d.MissShare * plan.Height;
            plan.Buildup = spec.BuildupRandom * d.Stretch * Tuning.Buildup;
            plan.Aim = target;
            // The path's length depends on the life, so the drawn parts of it are set first.
            plan.Hold = d.After;
            plan.Life = d.Life;
            plan.Path = PathBuilder.Natural(plan, target, d.StartDistance, d.Speed, terrain, players);
            plan.PlannedArrival = plan.Path.ArrivalAge;
            if (plan.HasHold) plan.TimeFromArrival(plan.PlannedArrival);
            else
            {
                plan.Growth = Math.Min(spec.GrowthFraction * plan.Life, spec.GrowthOfArrival * plan.PlannedArrival);
                plan.Dissipation = spec.DissipationFraction * plan.Life * Tuning.Ending;
                plan.Life = plan.NaturalLife(plan.PlannedArrival);
            }
            return plan;
        }

        /// <summary>The whole life of one without a hold that came by itself, from the drawn life: longer or shorter by
        /// what "ending" does to its dying, and never over before it has arrived.</summary>
        internal double NaturalLife(double arrival)
        {
            double drawn = Spec.DissipationFraction * Life, dying = drawn * Tuning.Ending;
            return Math.Max(Life + dying - drawn, arrival + 30 + dying);
        }

        /// <summary>One a player asked for: it starts where their camera looks and comes toward them.</summary>
        /// <param name="yaw">The camera's yaw in degrees, Unity's way: 0 is +z, 90 is +x.</param>
        /// <param name="clear">Whether the player can see the path's start; null for no test.</param>
        /// <param name="players">Every living local player, the presser included.</param>
        internal static TornadoPlan Summon(uint seed, TornadoKind kind, Point2 presser, double yaw, TerrainProbe terrain = null,
                                           Func<TornadoPath, bool> clear = null, double? height = null,
                                           IReadOnlyList<Point2> players = null, IReadOnlyList<Point2> avoid = null,
                                           IReadOnlyList<double> arrivals = null, IReadOnlyList<double> avoidHeights = null)
        {
            var plan = Start(seed, kind, true, height, out var d);
            var spec = plan.Spec;
            double start = Math.Max(d.StartDistance, spec.StartPerHeight * plan.Height) * Tuning.Distance;
            plan.Miss = Math.Min(d.MissShare * plan.Height,
                                 Math.Min(spec.SummonMissMaxOfHeight * plan.Height, spec.SummonMissMaxOfStart * start));
            plan.Buildup = spec.BuildupSummoned * d.Stretch * Tuning.Buildup;
            plan.Aim = presser;
            plan.Hold = d.After;
            plan.Path = PathBuilder.Summon(plan, presser, yaw, start, d.Speed, d.After, terrain, clear, players, avoid, avoidHeights);
            plan.PlannedArrival = plan.Path.ArrivalAge;
            if (arrivals != null) plan.Buildup += Wait(plan.Buildup + plan.PlannedArrival, arrivals);
            if (plan.HasHold) plan.TimeFromArrival(plan.PlannedArrival);
            else
            {
                plan.Life = plan.PlannedArrival + d.After;
                plan.Growth = spec.GrowthOfArrival * plan.PlannedArrival;
                plan.Dissipation = spec.SummonDissipation * Tuning.Ending;
                plan.Life += plan.Dissipation - spec.SummonDissipation;
            }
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
            double before = Path.ArrivalAge;
            Path = path;
            Aim = target;
            // A kind with a hold keeps it, so the whole life follows the new arrival. Nothing shows at touchdown.
            if (HasHold) TimeFromArrival(path.ArrivalAge);
            else
            {
                // A later arrival leaves as long after the pass as before; an earlier one needs to grow sooner.
                Life += Math.Max(0, path.ArrivalAge - before);
                Growth = Math.Min(Growth, Math.Max(8, Spec.GrowthOfArrival * path.ArrivalAge));
            }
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

        private bool HasHold => Spec.HoldMax > 0;

        private void TimeFromArrival(double arrival)
        {
            Growth = Spec.GrowthOfArrival * arrival;
            Dissipation = Spec.LongDissipation * Tuning.Ending;
            Life = arrival + Hold + Dissipation;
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
            d.Life = rng.Range(spec.LifeMin, spec.LifeMax);
            d.After = spec.HoldMax > 0 ? rng.Range(spec.HoldMin, spec.HoldMax) : rng.Range(spec.SummonAfterMin, spec.SummonAfterMax);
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
