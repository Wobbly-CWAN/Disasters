using System;

namespace Disasters
{
    /// <summary>Everything decided about one tornado, from its seed, its kind and the positions it was given. Times are
    /// ages in seconds: 0 is touchdown, the buildup comes before it.</summary>
    internal sealed class TornadoPlan
    {
        internal uint Seed { get; private set; }
        internal TornadoKind Kind { get; private set; }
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
        internal double BreathePeriod { get; private set; }
        /// <summary>The arrival age at planning time; Path.ArrivalAge changes if it re-aims.</summary>
        internal double PlannedArrival { get; private set; }
        internal TornadoPath Path { get; private set; }
        internal bool ReAimed { get; private set; }

        private sealed class Draws
        {
            internal double Height, MissShare, BreathePeriod, StartDistance, Speed, Life, After;
        }

        /// <summary>One that comes by itself, heading for <paramref name="target"/>.</summary>
        internal static TornadoPlan Natural(uint seed, TornadoKind kind, Point2 target, TerrainProbe terrain = null,
                                            double? height = null)
        {
            var plan = Start(seed, kind, false, height, out var d);
            plan.Miss = d.MissShare * plan.Height;
            plan.Buildup = kind.Buildup;
            plan.Life = d.Life;
            plan.Path = PathBuilder.Natural(plan, target, d.StartDistance, d.Speed, terrain);
            plan.PlannedArrival = plan.Path.ArrivalAge;
            plan.Growth = Math.Min(kind.GrowthFraction * plan.Life, kind.GrowthOfArrival * plan.PlannedArrival);
            plan.Dissipation = kind.DissipationFraction * plan.Life;
            return plan;
        }

        /// <summary>One a player asked for: it starts where their camera looks and comes toward them.</summary>
        /// <param name="yaw">The camera's yaw in degrees, Unity's way: 0 is +z, 90 is +x.</param>
        /// <param name="clear">Whether the player can see the path's start; null for no test.</param>
        internal static TornadoPlan Summon(uint seed, TornadoKind kind, Point2 presser, double yaw, TerrainProbe terrain = null,
                                           Func<TornadoPath, bool> clear = null, double? height = null)
        {
            var plan = Start(seed, kind, true, height, out var d);
            double start = d.StartDistance;
            plan.Miss = Math.Min(d.MissShare * plan.Height,
                                 Math.Min(kind.SummonMissMaxOfHeight * plan.Height, kind.SummonMissMaxOfStart * start));
            plan.Buildup = kind.SummonBuildup;
            plan.Path = PathBuilder.Summon(plan, presser, yaw, start, d.Speed, d.After, terrain, clear);
            plan.PlannedArrival = plan.Path.ArrivalAge;
            plan.Life = plan.PlannedArrival + d.After;
            plan.Growth = kind.GrowthOfArrival * plan.PlannedArrival;
            plan.Dissipation = kind.SummonDissipation;
            return plan;
        }

        /// <summary>The one second look, at touchdown: the same start, size, miss and speed, aimed at where the player is
        /// now. Returns false and keeps the path if the player can't be aimed at. It only ever acts once.</summary>
        internal bool ReAim(Point2 target, bool targetValid)
        {
            if (ReAimed) return false;
            ReAimed = true;
            if (!targetValid) return false;
            var path = PathBuilder.ReAim(this, target);
            if (path == null) return false;
            Path = path;
            return true;
        }

        private static TornadoPlan Start(uint seed, TornadoKind kind, bool summoned, double? height, out Draws d)
        {
            // Drawn in one fixed order, whether used or not: changing it changes every seed's tornado.
            var rng = new Rng(seed);
            d = new Draws { Height = rng.Next01() };
            double band = rng.Next01(), within = rng.Next01();
            int side = rng.Sign();
            d.MissShare = band < kind.DirectShare ? within * kind.DirectMissMax
                        : band < kind.DirectShare + kind.NearShare ? kind.NearMissMin + within * (kind.NearMissMax - kind.NearMissMin)
                        : kind.NearMissMax + within * (kind.CloseMissMax - kind.NearMissMax);
            d.BreathePeriod = rng.Range(7, 11);
            d.StartDistance = summoned ? rng.Range(kind.SummonStartMin, kind.SummonStartMax) : rng.Range(kind.StartMin, kind.StartMax);
            d.Speed = rng.Next01();
            d.Life = rng.Range(kind.LifeMin, kind.LifeMax);
            d.After = rng.Range(kind.SummonAfterMin, kind.SummonAfterMax);
            return new TornadoPlan
            {
                Seed = seed,
                Kind = kind,
                Summoned = summoned,
                Side = side,
                BreathePeriod = d.BreathePeriod,
                Height = height ?? kind.MinHeight + kind.HeightRange * Math.Pow(d.Height, kind.HeightExponent),
            };
        }
    }
}
