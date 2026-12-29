using System;
using System.Linq;
using Disasters;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The plant's fire engines and workers (plan-goo-trucks 7).</summary>
    internal static class TruckTests
    {
        internal static void Run(Action<string, bool, string> check)
        {
            Paint(check);
            Plate(check);
            Dry(check);
            Places(check);
        }

        private static void Paint(Action<string, bool, string> check)
        {
            var rng = new Rng(77u);
            var given = Enumerable.Range(0, 400).Select(_ => (byte)(rng.Next01() * 256)).ToArray();
            var work = (byte[])given.Clone();
            TruckRules.SwapRedGreen(work, 0, 100);
            bool swapped = Enumerable.Range(0, 100).All(i => work[4 * i] == given[4 * i + 1] && work[4 * i + 1] == given[4 * i]
                && work[4 * i + 2] == given[4 * i + 2] && work[4 * i + 3] == given[4 * i + 3]);
            TruckRules.SwapRedGreen(work, 0, 100);
            check("N60 truck paint: red and green swap, twice gives it back, blue and alpha stay", swapped && work.SequenceEqual(given), "");
            TruckRules.SwapRedGreen(work, 10, 5);
            bool only = Enumerable.Range(0, 400).All(i => i / 4 >= 10 && i / 4 < 15 || work[i] == given[i]);
            TruckRules.SwapRedGreen(work, 98, 50);
            check("N60 truck paint: a slice touches only its pixels and stops at the end", only, "");
        }

        private static void Plate(Action<string, bool, string> check)
        {
            var whole = new byte[256 * 128 * 4];
            TruckRules.Sign(256, 128, 0, 128, whole);
            bool Black(int x, int y) => whole[4 * (y * 256 + x)] == 0;
            bool Yellow(int x, int y) => whole[4 * (y * 256 + x)] == 255 && whole[4 * (y * 256 + x) + 1] == 204 && whole[4 * (y * 256 + x) + 2] == 0;
            check("N61 truck plate: border, ground, hub, the gap above and the blade below",
                  Black(0, 0) && Yellow(20, 20) && Black(64, 64) && Yellow(64, 94) && Black(64, 34), "");
            var rng = new Rng(61u);
            int wrong = 0;
            for (int i = 0; i < 200; i++)
            {
                double r = rng.Range(0, 45.9), a = rng.Range(0, 2 * Math.PI), b = a + 2 * Math.PI / 3;
                if (TruckRules.Black(64 + r * Math.Cos(a), 64 + r * Math.Sin(a)) != TruckRules.Black(64 + r * Math.Cos(b), 64 + r * Math.Sin(b))) wrong++;
            }
            check("N61 truck plate: the trefoil is the same turned by a third", wrong == 0, $"{wrong} of 200 differ");
            double least = 1, most = 0;
            foreach (int row in new[] { 68, 16 })
                for (int cell = 0; cell < 5; cell++)
                {
                    int n = 0;
                    for (int y = row; y < row + 44; y++)
                        for (int x = 132 + 22 * cell; x < 154 + 22 * cell; x++)
                            if (Black(x, y)) n++;
                    least = Math.Min(least, n / 968.0);
                    most = Math.Max(most, n / 968.0);
                }
            check("N61 truck plate: each of the ten letters is 8 to 60 % black", least >= 0.08 && most <= 0.6, $"{least:P0} to {most:P0}");
            var sliced = new byte[whole.Length];
            for (int row = 0; row < 128; row += 32) TruckRules.Sign(256, 128, row, 32, sliced);
            check("N61 truck plate: four slices equal one fill", sliced.SequenceEqual(whole), "");
        }

        private static void Dry(Action<string, bool, string> check)
        {
            var parked = new[] { true, false, false };
            var far = new[] { 1.0, 30, 2 };
            check("N62 truck crew: a mopped puddle before a parked one, of two the one with less left",
                  TruckRules.NextToDry(parked, far, new[] { -1.0, -1, 0.9 }, 3) == 2
                  && TruckRules.NextToDry(parked, far, new[] { -1.0, 0.4, 0.9 }, 3) == 1, "");
            var rng = new Rng(62u);
            int wrong = 0;
            for (int i = 0; i < 1000; i++)
            {
                int n = (int)(rng.Next01() * 8);
                var p = Enumerable.Range(0, n).Select(_ => rng.Next01() < 0.2).ToArray();
                var f = Enumerable.Range(0, n).Select(_ => Math.Floor(rng.Next01() * 5)).ToArray();
                if (TruckRules.NextToDry(p, f, Enumerable.Repeat(-1.0, n).ToArray(), n) != CleanRules.NextToDry(p, f, n)) wrong++;
            }
            check("N62 truck crew: with nothing mopped the old rule", wrong == 0, $"{wrong} of 1000 differ");

            foreach (int count in new[] { 1, 10, 24, 48 })
            {
                var left = Enumerable.Repeat(1.0, count).ToArray();
                var parkedNone = new bool[count];
                var farness = Enumerable.Range(0, count).Select(i => (double)i).ToArray();
                var crewed = new double[count];
                var ledger = new Ledger();
                ledger.Add(count, false);
                double time = 0;
                while (ledger.Left > 1e-6 && time < 2000)
                {
                    // A worker always mops some puddle that has goo left.
                    int some = Array.FindIndex(left, x => x > 0);
                    for (int i = 0; i < count; i++) crewed[i] = i == some ? left[i] : -1;
                    int next = TruckRules.NextToDry(parkedNone, farness, crewed, count);
                    double take = Math.Min(left[next], CleanRules.Dry(0.02, ledger.Laid));
                    left[next] -= take;
                    ledger.Take(take, false);
                    time += 0.02;
                }
                // A step's rest is lost as each puddle goes.
                check($"N62 truck crew: {count} puddles alone still take 900 s", Math.Abs(time - 900) <= 0.5 + 0.02 * count, $"{time:F1}");
            }
        }

        private static void Places(Action<string, bool, string> check)
        {
            check("N63 truck spot: to the kerb", TruckRules.Kerb(k => k >= -2 && k <= 3, 5) == 3 && TruckRules.Kerb(k => k == 0, 5) == 0
                && TruckRules.Kerb(k => k >= 0 && k != 2, 5) == 1 && TruckRules.Kerb(k => Math.Abs(k) <= 2, 5) == 2
                && TruckRules.Kerb(k => k <= 1, 5) == -5, "");
            var (s0, a0) = TruckRules.Post(0, 2);
            var (s1, a1) = TruckRules.Post(1, 2);
            check("N64 truck crew: two posts 1.8 m apart, 2.6 m to the goo's side", s0 == 2.6 && s1 == 2.6 && Math.Abs(a1 - a0 - 1.8) < 1e-9
                && Math.Abs(a0 + a1) < 1e-9, $"{a0}, {a1}");
            check("N64 truck crew: rim and step", TruckRules.Rim(1.5) == 1.8 && TruckRules.StepOk(70, 70.5) && !TruckRules.StepOk(70, 69.4), "");
            int removed = 0;
            for (int i = 0; i < 8; i++) if (CleanRules.MayRemove((i & 1) != 0, (i & 2) != 0, (i & 4) != 0)) removed += 1 + i;
            var angles = Enumerable.Range(0, 13).Select(k => TruckRules.Offset(k)).ToArray();
            check("N67 truck spot: the angles fan out from the first way, right then left",
                  90 + angles[0] == 90 && 90 + angles[1] == 120 && 90 + angles[2] == 60 && 90 + angles[3] == 150
                  && angles.Select(a => ((a % 360) + 360) % 360).Distinct().Count() == 12 && angles[11] == 180, string.Join(" ", angles));

            check("N65 a truck goes only unused, far and unseen", removed == 1, $"{removed}");
        }
    }
}
