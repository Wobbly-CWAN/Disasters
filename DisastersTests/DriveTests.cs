using System;
using System.Linq;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The workers and the cars (fix-10).</summary>
    internal static class DriveTests
    {
        internal static void Run(Action<string, bool, string> check)
        {
            var reach = new[] { 2.0, 3, 10, 15, 20, 40 }.Select(DriveRules.Reach).ToArray();
            check("N-drive reach: nothing under 3 m/s, then 5 s of the way, 50 to 150 m",
                  reach.SequenceEqual(new double[] { 0, 50, 50, 75, 100, 150 }), string.Join(", ", reach));

            bool In(double x, double z, double pace = 20) => DriveRules.InPath(x, z, 0, 1, pace);
            check("N-drive the cone ahead of a car",
                  In(0, 99) && In(5, 90) && In(50, 70) && In(0, 7) && !In(0, 101) && !In(0, -20) && !In(80, 30)
                  && !In(0, 99, 0) && !In(0, 7, 0), "");

            Drive(check);

            int Side(double x, double z) => DriveRules.Dodge(x, z, 0, 1, 20);
            // On the line 40 m ahead; it moves 3.6 m/s from then on while the car comes at 20.
            double aside = 0;
            for (double t = 0, step = 1.0 / 30; t < 2; t += step)
            {
                int side = DriveRules.Dodge(aside, 40 - 20 * t, 0, 1, 20);
                if (side != 0) aside += side * 3.6 * step;
            }
            check("N-drive a worker steps to its own side and is out of the way in time",
                  Side(1, 40) == 1 && Side(-1, 40) == -1 && Side(4, 40) == 0 && Side(0, 81) == 0 && Side(0, -3) == 0 && Math.Abs(aside) >= 3.5,
                  $"{aside:F1} m aside after 2 s");

            check("N-drive a worker is soft near a driver", DriveRules.Ghost(12, 0) && DriveRules.Ghost(40, 20) && !DriveRules.Ghost(41, 20), "");

            bool fling = true;
            for (double pace = 3; pace <= 80; pace += 0.5)
            {
                var f = DriveRules.Fling(pace);
                fling &= f.Along <= 8 && f.Along <= pace;
            }
            check("N-drive a hit worker flies no faster than the car, 8 m/s at most", fling, "");
        }

        // 300 m at a steady pace, places offered at random: none taken in the cone, none near the line reached too soon.
        private static void Drive(Action<string, bool, string> check)
        {
            var random = new Random(10);
            bool ok = true;
            int taken = 0;
            double nearest = double.MaxValue, soonest = double.MaxValue;
            foreach (double pace in new[] { 5.0, 10, 20, 30 })
                for (double car = 0; car < 300; car += pace * 0.1)
                    for (int i = 0; i < 20; i++)
                    {
                        double x = random.NextDouble() * 400 - 200, z = car + random.NextDouble() * 400 - 200;
                        double dx = x, dz = z - car, d = Math.Sqrt(dx * dx + dz * dz);
                        if (DriveRules.InPath(dx, dz, 0, 1, pace) || !SiteRules.MayAppear(d, SiteRules.InFront(dx, dz, 0, 1), () => true))
                            continue;
                        taken++;
                        if (dz > 0 && (Math.Abs(dx) <= 6 || dz / d >= Math.Cos(DriveRules.Half * Math.PI / 180)))
                        {
                            ok &= d >= Math.Max(DriveRules.Least, DriveRules.Seconds * pace);
                            nearest = Math.Min(nearest, d);
                        }
                        if (dz > 0 && Math.Abs(dx) <= 6)
                        {
                            soonest = Math.Min(soonest, dz / pace);
                            ok &= dz / pace >= 4.9;
                        }
                    }
            check("N-drive nothing is made in the way of a moving car", ok && taken > 1000,
                  $"{taken} places taken, the nearest in the cone {nearest:F0} m, the soonest reached on the line after {soonest:F1} s");
        }
    }
}
