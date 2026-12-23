using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>One puff, speck or bit at one moment. X and Z are the world's, Y is above the ground under the funnel,
    /// Size its width in metres, Alpha 0 to 1.</summary>
    internal struct Speck
    {
        internal double X, Y, Z, Size, Alpha, Shade, Turn;
    }

    /// <summary>Where the cloud puffs, dust, debris and flashes of one tornado are: a function of its plan and the age.
    /// </summary>
    internal sealed class SkyPlan
    {
        private struct Seeded
        {
            internal double U, V, Phase, Omega, Size, Shade;
        }

        private const double Settle = 4;
        private readonly TornadoPlan _plan;
        private readonly Seeded[] _cloud, _dust, _debris;
        private readonly double[] _flashes;
        private readonly double[] _flashU, _flashA;
        private readonly bool _super;

        /// <summary>Times its own height: how far the land round it keeps its top up now (<see cref="Footing.Raise"/>).</summary>
        internal double Raised = 1;

        internal int Clouds => _cloud.Length;
        internal int Dusts => _dust.Length;
        internal int Debris => _debris.Length;

        internal SkyPlan(TornadoPlan plan, int order = 0)
        {
            _plan = plan;
            _super = plan.Kind == TornadoKind.Super;
            _cloud = Draw(new Rng(plan.Seed ^ 0x1c2b3a49), _super ? Fewer(100, order, 1) : order > 1 ? 40 : 60);
            _dust = Draw(new Rng(plan.Seed ^ 0x7a5e3c11), _super ? Fewer(240, order, Tuning.Debris) : Fewer(order > 1 ? 70 : 120, 0, Tuning.Debris));
            _debris = Draw(new Rng(plan.Seed ^ 0x39d1f0b7), _super ? Fewer(120, order, Tuning.Debris) : Fewer(order > 1 ? 30 : 60, 0, Tuning.Debris));

            var rng = new Rng(plan.Seed ^ 0x51f15eed);
            // A supertornado flashes in its cloud; a normal one inside its funnel, shown at night only.
            // Enough for the longest life it can have; aimed again at touchdown, that may still grow.
            double until = plan.Life + 300;
            List<double> flashes = new List<double>(), us = new List<double>(), angles = new List<double>();
            double at = -0.9 * plan.Buildup;
            double min = _super ? 1.5 : 3, max = _super ? 4 : 8;
            while (at < until)
            {
                flashes.Add(at);
                us.Add(rng.Next01());
                angles.Add(rng.Range(0, 2 * Math.PI));
                at += rng.Range(min, max);
            }
            _flashes = flashes.ToArray();
            _flashU = us.ToArray();
            _flashA = angles.ToArray();
        }

        // Several supertornados share the cost: the second has 0.7 of the first's, the rest half.
        private static int Fewer(int count, int order, double times) =>
            (int)Math.Round(count * times * (order > 1 ? 0.5 : order > 0 ? 0.7 : 1));

        private static Seeded[] Draw(Rng rng, int count)
        {
            var all = new Seeded[count];
            for (int i = 0; i < count; i++)
                all[i] = new Seeded
                {
                    U = rng.Next01(), V = rng.Next01(), Phase = rng.Range(0, 2 * Math.PI), Omega = rng.Next01(),
                    Size = rng.Next01(), Shade = rng.Range(0.85, 1.1),
                };
            return all;
        }

        /// <summary>The age from which the dust and debris stop being fed and settle.</summary>
        private double SettleAge(double? stopAge) =>
            Math.Min(FlyingPlan.BreakAge(_plan), stopAge ?? double.MaxValue);

        private LifeState Life(double age, double? stopAge)
        {
            if (stopAge.HasValue && age > stopAge.Value)
                return LifeCurve.EndEarly(_plan, LifeCurve.At(_plan, stopAge.Value), age - stopAge.Value);
            return LifeCurve.At(_plan, age);
        }

        /// <summary>The cloud disc's radius in heights: wide enough to hide the funnel's top and the top ring.</summary>
        internal double CloudRadius(double age, double? stopAge = null)
        {
                        double calm = stopAge.HasValue ? Math.Min(age, stopAge.Value) : age;
            var life = LifeCurve.At(_plan, calm);
            double radius;
            if (calm < 0) radius = LifeCurve.Lerp(0.6, 0.9, 1 + calm / _plan.Buildup);
            else
            {
                double gone = _plan.Life - _plan.Dissipation;
                radius = LifeCurve.Lerp(0.9, 1.1, LifeCurve.S(0, 0.7, calm / _plan.Growth));
                radius = LifeCurve.Lerp(radius, 1.3, LifeCurve.S(0.6, 1, (calm - gone) / _plan.Dissipation));
            }
            if (stopAge.HasValue && age > stopAge.Value)
                radius *= LifeCurve.Lerp(1, 1.18, LifeCurve.S(2, 5, (age - stopAge.Value) / _plan.Spec.EndScale));
            return radius * _plan.Spec.Slim * _plan.Spec.CloudWider;
        }

        /// <summary>Cloud puff <paramref name="i"/>. Shade is its own brightness; the colour follows the cloud.</summary>
        internal Speck Cloud(int i, double age, double? stopAge = null)
        {
            var s = _cloud[i];
            var life = Life(age, stopAge);
            double h = life.Height, top = life.Tall * Raised, disc = CloudRadius(age, stopAge) * h;
            double size = (0.35 + 0.25 * s.Size) * h * _plan.Spec.Slim * _plan.Spec.PuffsBigger;
            // The first puff fills the middle; the rest are denser there.
            double r = i < 2 ? 0 : Math.Max(0, disc - size / 2) * Math.Pow(s.U, 0.7);
            double omega = (8 + 7 * s.Omega) * Math.PI / 180 * (_super ? 0.6 : 1);
            double angle = s.Phase + FlyingPlan.Spin * omega * age;
            var at = _plan.Path.At(age);
            // Gathering: they come one after another, the middle ones first.
            double offset = i < 2 ? 0 : 0.35 * s.V;
            double y = top + (i % 3 == 1 ? 0.1 : 0) * h + 0.03 * h * (s.V - 0.5);
            // A ring of eight hides the funnel's flat top: only puffs on the near side can cover it.
            if (i >= 2 && i < 10)
            {
                r = Math.Min(disc, (life.Width * FlyingPlan.Funnel(1) + 0.08) * h);
                double shared = 10 * Math.PI / 180 * (_super ? 0.6 : 1);
                angle = (i - 2) * Math.PI / 4 + FlyingPlan.Spin * shared * age;
                size = (0.42 + 0.10 * s.Size) * h * _plan.Spec.Slim * _plan.Spec.PuffsBigger;
                y = top - 0.02 * h;
                offset = 0;
            }
            return new Speck
            {
                X = at.X + r * Math.Cos(angle),
                Z = at.Z + r * Math.Sin(angle),
                Y = y,
                Size = size,
                Alpha = 0.92 * LifeCurve.S(offset, offset + 0.4, life.Cloud),
                Shade = s.Shade,
                Turn = s.Phase * 180 / Math.PI + omega * age * 180 / Math.PI,
            };
        }

        // How much dust there is: it follows the power, with a burst at touchdown.
        private double Amount(double age, out double burst)
        {
            burst = LifeCurve.S(0, 0.4, age) * (1 - LifeCurve.S(1.5, 4, age));
            // Just before the break the power ramps away; the dust in the air stays and settles instead.
            double fed = Math.Min(age, _plan.Life - 0.43 * _plan.Dissipation);
            return Math.Max(LifeCurve.At(_plan, fed).Power, burst);
        }

        /// <summary>Dust puff <paramref name="i"/> at the foot.</summary>
        internal Speck Dust(int i, double age, double? stopAge = null)
        {
            var s = _dust[i];
            double settle = SettleAge(stopAge), fed = Math.Min(age, settle), since = Math.Max(0, age - settle);
            var life = LifeCurve.At(_plan, fed);
            double amount = Amount(fed, out double burst), h = life.Height, reach = _super ? 0.4 : 0.3;
            double share = (double)i / _dust.Length;
            double r = (0.12 + (reach - 0.12) * s.U) * h * _plan.Spec.Slim;
            double omega = 1.2 + 1.2 * s.Omega;
            double angle = s.Phase + FlyingPlan.Spin * omega * (_super ? 0.6 : 1) * (fed + 0.25 * since);
            var at = _plan.Path.At(fed);
            double y = (0.01 + 0.07 * s.V + 0.015 * Math.Sin(1.7 * fed + s.Phase)) * Math.Min(h, 200);   // a supertornado's is no wall
            return new Speck
            {
                X = at.X + r * Math.Cos(angle),
                Z = at.Z + r * Math.Sin(angle),
                Y = y * (1 - 0.8 * LifeCurve.S(0, Settle, since)),
                // Capped, so a supertornado's puffs don't grow as big as houses.
                Size = (0.08 + 0.07 * s.Size) * Math.Min(h * _plan.Spec.Slim, _super ? 220 : 100) * LifeCurve.Lerp(0.5, 1, amount) * (1 + 0.4 * burst),
                Alpha = 0.45 * LifeCurve.S(0.8 * share, 0.8 * share + 0.2, amount) * (1 - LifeCurve.S(0, Settle, since)),
                Shade = s.Shade,
                Turn = s.Phase * 180 / Math.PI + 40 * fed,
            };
        }

        /// <summary>A small dark bit rising with the spin; at the break it falls.</summary>
        internal Speck Bit(int i, double age, double? stopAge = null)
        {
            var s = _debris[i];
            double settle = SettleAge(stopAge), fed = Math.Min(age, settle), since = Math.Max(0, age - settle);
            var life = LifeCurve.At(_plan, fed);
            double h = life.Height, period = 2 + 2 * s.Omega;
            double cycle = fed / period + s.V;
            double f = cycle - Math.Floor(cycle);
            double r = life.Width * h * FlyingPlan.Funnel(0.6 * f) * 1.15 + 1 + 0.1 * h * s.U;
            double omega = (1.4 + 1.2 * s.Size) * (_super ? 0.6 : 1);
            double angle = s.Phase + FlyingPlan.Spin * omega * (fed + 0.3 * since);
            var at = _plan.Path.At(fed);
            double share = (double)i / _debris.Length;
            // Fades by size, which works for a cut-out puff too.
            double size = (0.008 + 0.007 * s.Size) * Math.Min(h * _plan.Spec.Slim, _super ? 220 : 100) * LifeCurve.S(0, 0.1, f) * (1 - LifeCurve.S(0.85, 1, f))
                          * LifeCurve.S(0.8 * share, 0.8 * share + 0.2,
                                      LifeCurve.At(_plan, Math.Min(fed, _plan.Life - 0.43 * _plan.Dissipation)).Power)
                          * (1 - LifeCurve.S(2, 3.5, since));
            return new Speck
            {
                X = at.X + r * Math.Cos(angle),
                Z = at.Z + r * Math.Sin(angle),
                Y = Math.Max(0, 0.6 * life.Tall * Raised * f - 9.81 * since * since),
                Size = size,
                Alpha = size > 0 ? 1 : 0,
                Shade = s.Shade,
                Turn = s.Phase * 180 / Math.PI + 200 * fed,
            };
        }

        /// <summary>A flash now: where, above the ground under the funnel.</summary>
        internal bool Flash(double age, out Speck at, double? stopAge = null)
        {
            at = default;
            if (_flashes.Length == 0 || stopAge.HasValue && age >= stopAge.Value || age >= FlyingPlan.BreakAge(_plan))
                return false;
            int i = Array.BinarySearch(_flashes, age);
            if (i < 0) i = ~i - 1;
            if (i < 0 || age - _flashes[i] > 0.15) return false;
            var life = LifeCurve.At(_plan, age);
            if (life.Cloud < 0.5) return false;
            // A normal one's is inside the funnel once there is one.
            bool inFunnel = !_super && age >= 0;
            double r = inFunnel ? 0 : 0.5 * _flashU[i] * CloudRadius(age, stopAge) * life.Height;
            var centre = _plan.Path.At(age);
            at = new Speck
            {
                X = centre.X + r * Math.Cos(_flashA[i]),
                Z = centre.Z + r * Math.Sin(_flashA[i]),
                Y = (inFunnel ? 0.4 : 0.97) * life.Tall * Raised,
                Size = Math.Max(1.5 * life.Height, 1.1 * life.Tall * Raised),
                Alpha = 1,
            };
            return true;
        }
    }
}
