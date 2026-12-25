using System;
using System.Collections.Generic;
using System.Diagnostics;
using Disasters.Weather;

namespace DisastersTests.Weather
{
    /// <summary>The moving shoreline and the waves in the streets (plan-shore-spout.md), without the game: the maps.</summary>
    internal static class ShoreTests
    {
        private static Action<string, bool, string> _check;

        internal static void Run(Action<string, bool, string> check)
        {
            _check = check;
            SeaDepth.Load();
            Maps();
            Waterline();
        }

        private static void Maps()
        {
            var reach = new List<double>();
            for (double x = -460; x <= 60; x += 20)
                for (double z = -480; z <= 0; z += 20) reach.Add(SeaDepth.Reach(x, z));
            reach.Sort();
            double middle = reach[reach.Count / 2];
            _check("B611 the map of the ways loads: the city is some way from the sea, and part of the waves gets there",
                   SeaDepth.Ways && SeaDepth.WayError == null && SeaDepth.Way(-200, -200) > 100 && middle > 0.3 && middle < 0.95
                   && SeaDepth.Way(-1400, -1400) < 1 && SeaDepth.Reach(-1400, -1400) == 1 && SeaDepth.Paving(-1400, -1400) == 0,
                   $"{SeaDepth.WayError} way {SeaDepth.Way(-200, -200):F0} m, reach {middle:F2}");
        }

        private static void Waterline()
        {
            var wrong = new List<string>();
            var times = new List<double>();
            for (int i = 0; i < 9; i++)
            {
                var clock = Stopwatch.StartNew();
                ShoreMap.Build(i < 5 ? 43.3 : Sea.Flat);
                times.Add(clock.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            // The beach at x 160: wet seaward, far inland, and between them rising from 0.
            double sea = ShoreMap.Off(-950, -950), pit = 0, last = 0;
            int land = 0;
            for (double x = -1495; x < 1495; x += 5)
                for (double z = -1495; z < 1495; z += 5)
                {
                    if (SeaDepth.Bed(x, z) >= Sea.Flat - 0.5 || SeaDepth.Open(x, z) > 0.3) continue;
                    land++;
                    if (ShoreMap.Off(x, z) < ShoreMap.Far) pit++;
                }
            for (double z = -760; z <= -720; z += 1)
            {
                double off = ShoreMap.Off(160, z);
                if (off > 0 && off < ShoreMap.Far) last = Math.Max(last, off);
            }
            if (sea != 0) wrong.Add($"at sea {sea:F1}");
            if (ShoreMap.Off(-200, -200) != ShoreMap.Far || ShoreMap.Off(3000, 0) != ShoreMap.Far) wrong.Add("not far inland or past the map");
            if (last < 5) wrong.Add($"no distance on the beach, most {last:F1}");
            if (pit > 0) wrong.Add($"{pit} of {land} places in inland pits near a waterline");
            _check("B610 the waterline's distance: 0 at sea, rising up a beach, none in the inland pits, built under 8 ms",
                   wrong.Count == 0 && times[times.Count / 2] < 8, string.Join("; ", wrong) + $" median {times[times.Count / 2]:F1} ms");
        }
    }
}
