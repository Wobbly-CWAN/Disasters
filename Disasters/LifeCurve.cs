using System;

namespace Disasters
{
    internal enum TornadoPhase { Gone, Warning, Buildup, Growth, Hold, Dissipation, Ending }

    /// <summary>One tornado at one moment; the model, clouds, sound and physics all read it.</summary>
    internal struct LifeState
    {
        internal TornadoPhase Phase;
        /// <summary>Height of the cloud base and the full funnel, metres.</summary>
        internal double Height;
        /// <summary>Funnel length, 0 to 1, measured down from the cloud.</summary>
        internal double Length;
        /// <summary>Funnel width, 0 to 1 (breathing a little over 1).</summary>
        internal double Width;
        /// <summary>0 to 1: pull, dust and shake follow it.</summary>
        internal double Power;
        internal double Cloud;
        /// <summary>Wind volume, 0 to 1.</summary>
        internal double Wind;
        /// <summary>Times the material's own wobble.</summary>
        internal double Wobble;
        /// <summary>The warning's wind on things, 0 to 1; 0 for a tornado that had none.</summary>
        internal double Breeze;
        /// <summary>Nothing of it is to be seen: it has not begun to form, or was stopped before it did.</summary>
        internal bool Unseen;
        /// <summary>The funnel's colour, 0 its own to 1 the cloud's.</summary>
        internal double Tint;
        internal double Cow;
        /// <summary>This kind's width at full size.</summary>
        internal double FullWidth, Slim;
        // How far each ring has joined, 0 to 1: tight to wide is Rings2, Rings, RingsTop, Rings3.
        internal double Rings2, Rings, RingsTop, Rings3;

        /// <summary>The funnel mesh's top in the model's local units; it stays there whatever the length.</summary>
        internal const double MeshTop = 72.5;

        /// <summary>The way the game's own "Tornado Spin" clip turns the model's parts, in <see cref="FlyingPlan.Spin"/>'s
        /// sense: +Y, clockwise from above, so against the forces.</summary>
        internal const double ClipSpin = -1;
        /// <summary>The model's x scale is mirrored, which turns the clip and the texture scroll the forces' way.</summary>
        internal const double MirrorX = -1;

        /// <summary>localPosition.y of the funnel, whose y scale is Length.</summary>
        internal double FunnelLift => MeshTop * (1 - Length);
        internal bool FunnelVisible => Length >= 0.03;

        // For a ring's value r: renderer on above 0, x and z scale, y scale (lifted as the funnel is), _Cutoff.
        internal static bool RingVisible(double r) => r > 0;
        internal double RingWidth(double r) => LifeCurve.Lerp(0.3, 1, r) * (Width / FullWidth) * Slim * Tuning.Width;
        internal static double RingLength(double r) => LifeCurve.Lerp(0.3, 1, r);
        internal static double RingCutoff(double r) => LifeCurve.Lerp(0.95, 0.5, r);
    }

    /// <summary>The shape of a tornado's life. A pure function of the plan and the age.</summary>
    internal static class LifeCurve
    {
        private const double EndBase = 5;

        /// <summary>How long Stop all, or losing the storm, takes to end it.</summary>
        internal static double EndSeconds(TornadoPlan plan) => EndBase * plan.Spec.EndScale;

        internal static double PullRadius(TornadoPlan plan, LifeState s) => plan.Spec.PullFactor * s.Height * s.Power * Tuning.Drag;

        internal static double InnerRadius(TornadoPlan plan, LifeState s) =>
            Math.Max(3, plan.Spec.InnerFactor * s.Height * s.Power * Tuning.Lift);

        /// <summary>The force model's s.</summary>
        internal static double Strength(LifeState s) => Math.Sqrt(s.Slim * s.Height / 70) * s.Power;

        internal const double RopePower = 0.15;
        private const double BreakAt = 0.60, BreakRamp = 0.57, RopeWidth = 0.14, FeintFrom = 0.38, FeintTo = 0.58;

        internal static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>Smoothstep from a to b.</summary>
        internal static double S(double a, double b, double x)
        {
            double t = Math.Max(0, Math.Min(1, (x - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }

        internal static LifeState At(TornadoPlan plan, double age)
        {
            var spec = plan.Spec;
            var state = new LifeState { Height = 0.6 * plan.Height, Width = 0.08, Wobble = 1, FullWidth = spec.FullWidth * Tuning.Width, Slim = spec.Slim };
            if (age < -plan.Buildup) return state;

            if (age < 0)
            {
                double x = (age + plan.Buildup) / plan.Buildup;
                double y = Math.Max(0, (x - spec.FunnelStartX) / (1 - spec.FunnelStartX));
                state.Phase = TornadoPhase.Buildup;
                state.Cloud = S(0, spec.CloudUntilX, x);
                double f = Math.Max(0, Math.Min(1, (x - FeintFrom) / (FeintTo - FeintFrom)));
                double feint = Math.Sin(Math.PI * f) * Math.Sin(Math.PI * f);
                state.Length = x < spec.FunnelStartX ? 0.25 * feint : 0.02 + 0.98 * y * y;
                state.Width = Lerp(0.08, 0.30, y);
                state.Power = RopePower * S(0.75, 1, x);
                state.Wind = Lerp(spec.BuildupWind, 1, state.Power) * S(0, 0.8, x);
                return Finish(state);
            }

            double gone = plan.Life - plan.Dissipation;
            double q = age / plan.Growth;
            double grown = S(0, 1, q);
            state.Height = plan.Height * Lerp(0.6, 1, grown);
            state.Length = 1;
            state.Width = Lerp(0.30, spec.FullWidth, S(spec.GrowWidthFrom, 1, q));
            state.Power = Lerp(RopePower, 1, grown);
            state.Cloud = 1;
            state.Phase = q < 1 ? TornadoPhase.Growth : TornadoPhase.Hold;
            if (q >= 1 && age < gone)
            {
                // Breathing, eased in and out so the width has no step at either end of the hold.
                double envelope = S(0, 2, age - plan.Growth) * S(0, 2, gone - age);
                state.Width = spec.FullWidth * (1 + 0.06 * envelope * Math.Sin(2 * Math.PI * (age - plan.Growth) / plan.BreathePeriod));
            }
            state.Rings2 = S(0.10, 0.35, q);
            state.Rings = S(0.25, 0.55, q);
            state.RingsTop = S(0.40, 0.70, q);
            state.Rings3 = S(0.60, 1.00, q);

            if (age >= gone)
            {
                double z = (age - gone) / plan.Dissipation;
                double thin = S(0, BreakAt, z);
                double y = Math.Max(0, Math.Min(1, (z - BreakAt) / 0.22));
                state.Phase = z < 1 ? TornadoPhase.Dissipation : TornadoPhase.Gone;
                state.Width = Lerp(state.Width, RopeWidth, thin)
                              * (1 + 0.15 * S(0, 0.1, z) * (1 - S(0.5, BreakAt, z)) * Math.Sin(2 * Math.PI * (age - gone) / 7));
                double power = Lerp(state.Power, RopePower, thin);
                if (z >= BreakAt) power = 0;
                else if (z > BreakRamp)
                    power = Lerp(state.Power, RopePower, S(0, BreakAt, BreakRamp)) * (BreakAt - z) / (BreakAt - BreakRamp);
                state.Power = power;
                state.Wobble = Lerp(1, 2.5, thin);
                state.Length = 1 - y * Math.Sqrt(y);
                state.Tint = S(BreakAt, 0.80, z);
                // Not before the funnel's stub has stopped showing (z 0.82).
                state.Cloud = 1 - S(0.80, 1, z);
                state.Rings3 *= 1 - S(0, 0.30, z);
                state.RingsTop *= 1 - S(0.10, 0.35, z);
                state.Rings *= 1 - S(0.30, 0.55, z);
                state.Rings2 *= 1 - S(0.40, 0.60, z);
                state.Wind = Lerp(spec.BuildupWind, 1, state.Power) * (1 - S(BreakAt, 1, z));
                return Finish(state);
            }

            state.Wind = Lerp(spec.BuildupWind, 1, state.Power);
            return Finish(state);
        }

        /// <summary>The ending when it is stopped early, <paramref name="t"/> seconds after the stop, from the state it had
        /// then. It is over at <see cref="EndSeconds"/>; a bigger kind takes its steps more slowly. Caught bodies are the engine's to release at once.</summary>
        internal static LifeState EndEarly(TornadoPlan plan, LifeState from, double t)
        {
            var state = from;
            if (from.Phase == TornadoPhase.Gone) return state;
            double seconds = EndSeconds(plan);
            t /= plan.Spec.EndScale;
            double thin = S(0, 2, t), lift = S(2, 4, t), fade = S(3, 5, t);
            state.Phase = t * plan.Spec.EndScale < seconds ? TornadoPhase.Ending : TornadoPhase.Gone;
            state.Width = Lerp(from.Width, Math.Min(from.Width, RopeWidth), thin);
            state.Power = from.Power * (1 - thin);
            state.Cow = from.Cow * (1 - thin);
            state.Rings2 = from.Rings2 * (1 - thin);
            state.Rings = from.Rings * (1 - thin);
            state.RingsTop = from.RingsTop * (1 - thin);
            state.Rings3 = from.Rings3 * (1 - thin);
            state.Length = from.Length * (1 - lift);
            state.Cloud = from.Cloud * (1 - S(3.6, 5, t));
            state.Wind = from.Wind * (1 - fade);
            state.Breeze = from.Breeze * (1 - fade);
            return state;
        }

        // The cow comes and goes with the width instead of popping.
        private static LifeState Finish(LifeState state)
        {
            state.Width *= Tuning.Width;
            state.Cow = S(0.7, 0.9, state.Width / state.FullWidth);
            return state;
        }
    }
}
