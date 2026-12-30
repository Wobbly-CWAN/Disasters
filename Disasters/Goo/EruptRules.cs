using System;

namespace Disasters.Goo
{
    /// <summary>How hard each chimney erupts and how much comes out. From the plan alone. No Unity types.</summary>
    internal static class EruptRules
    {
        /// <summary>Where a landing so far off and so soon goes among the nearest ones taken, its distance written there;
        /// -1: it gets no warning ring (too far, landed, too long to go, or the others are all nearer).</summary>
        internal static int RingPlace(double[] taken, ref int count, double left, double soon, double away, double within, int most)
        {
            if (!(left >= 0 && left <= soon) || away > within || most <= 0) return -1;
            int at = count < most ? count : most;
            while (at > 0 && taken[at - 1] > away) at--;
            if (at >= most) return -1;
            if (count < most) count++;
            for (int i = count - 1; i > at; i--) taken[i] = taken[i - 1];
            taken[at] = away;
            return at;
        }

        // By ChimneyShape.Kind: tower, tall stack, thin stack. Rates are a second at power 1.
        internal static readonly double[] Gobs = { 110, 45, 22 }, Drops = { 90, 36, 16 }, Mists = { 70, 30, 14 },
            SmokeBase = { 4, 2, 1.2 }, SmokeExtra = { 6, 3, 2 }, Disc = { 13, 2.2, 1.1 }, GobSlow = { 38, 40, 30 },
            GobFast = { 52, 62, 48 }, GobCone = { 24, 10, 12 }, GobSmall = { 2.5, 1.4, 1.0 }, GobLarge = { 7, 3.5, 2.5 },
            SmokeFirst = { 66, 14, 8 }, SmokeLast = { 240, 56, 32 }, Rise = { 18, 13, 9 }, RiseMore = { 10, 8, 6 }, RiseLast = { 11, 7, 5 },
            SmokeLife = { 34, 26, 20 }, CoreBase = { 3, 1, 0 }, CoreExtra = { 5, 2, 0 }, CoreFirst = { 16, 5, 0 }, CoreLast = { 55, 16, 0 },
            // A jet's gobs are this wide, so they join into one rope; the comets a second, the big drops with a beaded tail.
            JetGob = { 12, 4, 2.8 }, Comets = { 6, 2, 1 };

        /// <summary>How long a puff of the core glows.</summary>
        internal const double CoreLife = 13;
        /// <summary>The comets never stop altogether while it sputters: their rate is that of at least this power.</summary>
        internal const double CometLeast = 0.15;
        internal const int CometBeads = 12;

        /// <summary>How long ago a comet was where the <paramref name="k"/>th bead of its tail hangs, 3.5 s for the last.</summary>
        internal static double CometBack(int k) => 0.13 * k + 0.0135 * k * k;

        private const double BlowPower = 1.4, BlowHold = 4, Dribble = 0.06, Sympathy = 0.35;

        // The plan's delays, made once: Power is asked every frame.
        private static GooPlan _for;
        private static double[] _delays;

        internal const int MostJets = 6;

        /// <summary>One stream of gobs out of a mouth: its axis (length 1), the gobs' speed, its share of them against the
        /// others, where its foot is from the mouth's middle, how wide its gobs are against the kind's and how bright.</summary>
        internal struct Jet
        {
            internal double X, Y, Z, Speed, Weight, FootX, FootZ, Wide, Shade;
        }

        /// <summary>No two of a chimney's side jets leave within this of each other's direction round the mouth.</summary>
        internal const double JetApart = 0.9;
        private const int JetTries = 16;

        // By kind: how many jets at the blow and after it, and the share of a chimney's gobs that leave in one. Three a
        // tower: the two towers stand in line from most of the island, and ten ropes there ran into one mass.
        internal static readonly int[] JetsAtBlow = { 3, 2, 1 }, JetsLater = { 3, 1, 1 };
        internal static readonly double[] JetShare = { 0.90, 0.80, 0.80 };
        /// <summary>The blow's jets last this long: its hold and the fall after it. The hold is long enough for the first
        /// gobs to top out (3 s) and start down, so each rope is a whole arc while its foot still pours.</summary>
        internal const double BlowJets = BlowHold + 2;

        /// <summary>A frame so slow that the eruption gives up more than its amounts.</summary>
        internal static bool Lean(double governor) => governor < 0.6;

        /// <summary>The jets of one chimney for one stretch of the eruption, each at its own angle, strength, width and
        /// brightness: no even fan, nothing mirrored. The first is the steepest. Returns how many.</summary>
        internal static int Jets(uint seed, int chimney, int kind, int epoch, bool blow, Jet[] into, bool lean = false)
        {
            var rng = new Rng(seed ^ 0x51e7u ^ unchecked((uint)(epoch * 131 + chimney)));
            int n = Math.Min(into.Length, (blow ? JetsAtBlow : JetsLater)[kind]);
            if (lean && blow && kind == 0) n = Math.Min(n, JetsLater[kind]);
            for (int k = 0; k < n; k++)
            {
                double tilt = (k == 0 ? rng.Range(0, 12) : rng.Range(12, 36)) * Math.PI / 180;
                double turn = rng.Range(0, 2 * Math.PI);
                // A side jet anywhere round the mouth, but not on top of another: a few tries, then as it falls.
                for (int tries = 0; k > 0 && tries < JetTries && !Clear(into, k, turn); tries++) turn = rng.Range(0, 2 * Math.PI);
                double foot = Disc[kind] * (k == 0 ? rng.Range(0, 0.2) : rng.Range(0.25, 0.5));
                into[k] = new Jet
                {
                    X = Math.Sin(tilt) * Math.Cos(turn), Y = Math.Cos(tilt), Z = Math.Sin(tilt) * Math.Sin(turn),
                    Speed = GobFast[kind] * (k == 0 ? rng.Range(0.90, 1.05) : rng.Range(0.62, 0.95)),
                    Weight = k == 0 ? rng.Range(1.0, 1.6) : rng.Range(0.6, 1.3),
                    FootX = Math.Cos(turn) * foot, FootZ = Math.Sin(turn) * foot,
                    Wide = rng.Range(0.75, 1.1), Shade = rng.Range(0.72, 1),
                };
            }
            return n;
        }

        // Whether a turn is far enough from the side jets laid out so far.
        private static bool Clear(Jet[] jets, int count, double turn)
        {
            for (int k = 1; k < count; k++)
                if (Math.Abs(Math.IEEERemainder(turn - Math.Atan2(jets[k].Z, jets[k].X), 2 * Math.PI)) < JetApart) return false;
            return true;
        }

        /// <summary>How hard a burst of so many blobs pushes its chimney at its peak.</summary>
        internal static double BurstPeak(int blobs) => Math.Min(1.5, 0.7 + 0.25 * blobs);

        /// <summary>What a burst throws out at once as it starts, on top of its surge, as a share of a second's rate at
        /// power 1: gobs and drops, mist, comets. The blow counts as 3 blobs on every chimney.</summary>
        internal static double Clump(int blobs) => 0.4 + 0.32 * Math.Min(blobs, 5);

        internal static double ClumpMist(int blobs) => 0.2 + 0.1 * Math.Min(blobs, 5);

        internal static double ClumpComets(int blobs) => 1.5 * (0.3 + 0.25 * Math.Min(blobs, 5));

        /// <summary>How long ago a flying drop was where the <paramref name="k"/>th puff of its tail hangs: close together
        /// behind the head, then ever further apart, 3.5 s for the 30th and 6.2 s for the 40th.</summary>
        internal static double TailBack(int k) => k <= 10 ? 0.05 * k : 0.5 + 0.07 * (k - 10) + 0.004 * (k - 10) * (k - 10);

        /// <summary>A far tail puff's width against the head's: past the 10th they shrink to beads.</summary>
        internal static double TailWidth(int k) => k <= 10 ? 1 : 0.62 - 0.42 * (k - 10) / 30.0;

        /// <summary>Rays for the splashes on the plant's walls and the cooling towers' sides.</summary>
        internal const int SideRays = 180;

        /// <summary>The <paramref name="k"/>th side ray: from outside, level, inward. Every third is at a tower; the others
        /// go round the building. Where each goes is the seed's. The radius is the splash's.</summary>
        internal static void Side(uint seed, int k, out V3 from, out V3 way, out double reach, out double radius)
        {
            var rng = new Rng(seed ^ 0x51deu ^ unchecked((uint)(k + 1) * 2654435761u));
            double a = rng.Next01(), h = rng.Next01(), r = rng.Next01();
            if (k % 3 == 0)
            {
                int tower = k / 3 % 2;
                double round = rng.Range(0, 2 * Math.PI);
                var out_ = new V3(Math.Cos(round), 0, Math.Sin(round));
                from = new V3((tower == 0 ? -727.0 : -802.0) + out_.X * 45, 74 + h * 46, -328.4 + out_.Z * 45);
                way = new V3(-out_.X, 0, -out_.Z);
                reach = 45;
                radius = 2 + 1.5 * r;
                return;
            }
            const double west = -770.8, east = -715.1, south = -282.3, north = -167.8, off = 8;
            double wide = east - west, deep = north - south, y = 72.5 + h * 40, along = a * 2 * (wide + deep);
            if (along < deep) { from = new V3(east + off, y, south + along); way = new V3(-1, 0, 0); }
            else if (along < deep + wide) { from = new V3(east - (along - deep), y, north + off); way = new V3(0, 0, -1); }
            else if (along < 2 * deep + wide) { from = new V3(west - off, y, north - (along - deep - wide)); way = new V3(1, 0, 0); }
            else { from = new V3(west + (along - 2 * deep - wide), y, south - off); way = new V3(0, 0, 1); }
            reach = 40;
            radius = 2.5 + 2 * r;
        }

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
                double peak = BurstPeak(n), hold = 0.6 + 0.25 * n;
                most = Math.Max(most, burst.Chimney == chimney ? Surge(age - burst.Time, peak, hold)
                    : Sympathy * Surge(age - burst.Time - _delays[i * GooPlan.Chimneys.Length + chimney], peak, hold));
            }
            return most;
        }

        /// <summary>Smoke a second from a chimney, before the amount: only wisps get out while it is clogged.</summary>
        internal static double SmokeRate(GooPlan plan, int kind, double age, double stoppedAt, double power) =>
            plan.Smoke(age, stoppedAt) * Calm(plan, age) * (SmokeBase[kind] + SmokeExtra[kind] * power);

        /// <summary>Puffs of the glowing core a second, before the amount: none while the chimney is clogged.</summary>
        internal static double CoreRate(GooPlan plan, int kind, double age, double stoppedAt, double power) =>
            Calm(plan, age) < 1 ? 0 : plan.Smoke(age, stoppedAt) * (CoreBase[kind] + CoreExtra[kind] * power);

        /// <summary>0.35 before the leak's first burst, 1 after.</summary>
        internal static double Calm(GooPlan plan, double age) => plan.Bursts.Count == 0 || age < plan.Bursts[0].Time ? 0.35 : 1;

        /// <summary>The governor cannot take what a burst throws at once under this.</summary>
        internal const double BurstFloor = 0.6;

        internal static double Amount(double tuning, double governor, double floor = 0) =>
            Math.Max(0.25, Math.Min(1.5, tuning)) * Math.Max(governor, floor);

        internal static double Govern(double governor, double frameSeconds) =>
            frameSeconds > 0.028 ? Math.Max(0.3, governor * 0.7) : frameSeconds < 0.019 ? Math.Min(1, governor * 1.15) : governor;

        internal static double Jolt(int blobs, bool blow, double distance) =>
            (blow ? 0.22 : 0.04 + 0.012 * blobs) * Math.Max(0, 1 - distance / 400);
    }
}
