using System;

namespace Disasters.Goo
{
    /// <summary>How hard each chimney erupts and how much comes out. From the plan alone. No Unity types.</summary>
    internal static class EruptRules
    {
        // By ChimneyShape.Kind: tower, tall stack, thin stack. Rates are a second at power 1.
        internal static readonly double[] Gobs = { 110, 45, 22 }, Drops = { 60, 25, 12 }, Mists = { 40, 18, 9 },
            SmokeBase = { 2.2, 1.6, 1.1 }, SmokeExtra = { 5, 3, 2 }, Disc = { 13, 2.2, 1.1 }, GobSlow = { 38, 40, 30 },
            GobFast = { 62, 62, 48 }, GobCone = { 16, 7, 9 }, GobSmall = { 1.2, 0.7, 0.6 }, GobLarge = { 3.5, 1.8, 1.4 },
            SmokeFirst = { 22, 7, 4.5 }, SmokeLast = { 70, 26, 16 }, Rise = { 14, 12, 9 }, RiseMore = { 10, 8, 6 }, RiseLast = { 5, 5, 4 },
            SmokeLife = { 26, 22, 18 };

        private const double BlowPower = 1.4, BlowHold = 2.5, Dribble = 0.06, Sympathy = 0.35;

        // The plan's delays, made once: Power is asked every frame.
        private static GooPlan _for;
        private static double[] _delays;

        internal static double Delay(uint seed, int burst, int chimney) =>
            new Rng(seed ^ 0xc109u ^ unchecked((uint)(burst * 31 + chimney))).Range(0.1, 0.5);

        // Up over 0.15 s, held, then down over 2 s.
        private static double Surge(double t, double peak, double hold)
        {
            if (t < 0) return 0;
            if (t < 0.15) return peak * t / 0.15;
            if (t < hold) return peak;
            if (t >= hold + 2) return 0;
            double left = 1 - (t - hold) / 2;
            return peak * left * left;
        }

        internal static double Power(GooPlan plan, int chimney, double age, double stoppedAt)
        {
            var bursts = plan.Bursts;
            if (bursts.Count == 0 || age < bursts[0].Time || age >= plan.Begins(GooPhase.Tail) + 3 || age > stoppedAt) return 0;
            if (_for != plan)
            {
                _delays = new double[bursts.Count * GooPlan.Chimneys.Length];
                for (int i = 0; i < _delays.Length; i++) _delays[i] = Delay(plan.Seed, i / GooPlan.Chimneys.Length, i % GooPlan.Chimneys.Length);
                _for = plan;
            }
            double most = age < plan.Begins(GooPhase.Tail) ? Dribble : 0;
            most = Math.Max(most, Surge(age - bursts[0].Time, BlowPower, BlowHold));
            for (int i = 0; i < bursts.Count; i++)
            {
                var burst = bursts[i];
                if (burst.Time > age) break;
                int n = burst.Blobs;
                double peak = Math.Min(1.5, 0.5 + 0.25 * n), hold = 0.6 + 0.25 * n;
                most = Math.Max(most, burst.Chimney == chimney ? Surge(age - burst.Time, peak, hold)
                    : Sympathy * Surge(age - burst.Time - _delays[i * GooPlan.Chimneys.Length + chimney], peak, hold));
            }
            return most;
        }

        /// <summary>Smoke a second from a chimney, before the amount: only wisps get out while it is clogged.</summary>
        internal static double SmokeRate(GooPlan plan, int kind, double age, double stoppedAt, double power) =>
            plan.Smoke(age, stoppedAt) * Calm(plan, age) * (SmokeBase[kind] + SmokeExtra[kind] * power);

        /// <summary>0.35 before the leak's first burst, 1 after.</summary>
        internal static double Calm(GooPlan plan, double age) => plan.Bursts.Count == 0 || age < plan.Bursts[0].Time ? 0.35 : 1;

        internal static double Amount(double tuning, double governor) => Math.Max(0.25, Math.Min(1.5, tuning)) * governor;

        internal static double Govern(double governor, double frameSeconds) =>
            frameSeconds > 0.028 ? Math.Max(0.3, governor * 0.7) : frameSeconds < 0.019 ? Math.Min(1, governor * 1.15) : governor;

        internal static double Jolt(int blobs, bool blow, double distance) =>
            (blow ? 0.22 : 0.04 + 0.012 * blobs) * Math.Max(0, 1 - distance / 400);
    }
}
