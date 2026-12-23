using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>What kind of place someone is in, as far as calling a tornado goes.</summary>
    internal enum Place { Open, Cave, Closed }

    /// <summary>Tells a closed room from the open, by what is round someone: whether a way at head height leads out under the
    /// sky. A porch, a bridge, a car park or a room with its door open leads out; a room with its doors shut doesn't.</summary>
    internal static class Enclosure
    {
        /// <summary>Metres free that way, <paramref name="reach"/> at most.</summary>
        internal delegate double Free(V3 from, V3 way, double reach);

        private const double Reach = 40, Farthest = 60, Step = 2, Short = 0.7, LeastWay = 2.5, Apart = 4;
        private const int Views = 16, FirstWays = 48, Ways = 24;

        /// <param name="tunnel">The game's own mark of a tunnel or a cave is there.</param>
        /// <param name="underground">The island's ground is over that point.</param>
        internal static Place Of(V3 head, bool tunnel, Func<V3, bool> underground, Func<V3, bool> sky, Free free)
        {
            // The mark of a tunnel can reach out past its mouth.
            if (underground(head)) return Place.Cave;
            if (sky(head)) return Place.Open;
            if (tunnel) return Place.Cave;
            return Closed(head, p => !underground(p) && sky(p), free) ? Place.Closed : Place.Open;
        }

        private static bool Closed(V3 head, Func<V3, bool> sky, Free free)
        {
            var views = new List<V3> { head };
            var seen = new HashSet<(int, int)>();
            for (int i = 0; i < views.Count; i++)
            {
                var from = views[i];
                int ways = i == 0 ? FirstWays : Ways;
                for (int k = 0; k < ways; k++)
                {
                    double a = 2 * Math.PI * (k + 0.5 * (i % 2)) / ways;
                    var way = new V3(Math.Cos(a), 0, Math.Sin(a));
                    double open = free(from, way, Reach) - 0.3;
                    for (double d = Step; d < open + Step; d += Step)
                    {
                        var p = from + way * Math.Min(d, Math.Max(0, open));
                        // Each spot once.
                        if (seen.Add(((int)Math.Floor(p.X), (int)Math.Floor(p.Z))) && sky(p)) return false;
                    }
                    if (open < LeastWay || views.Count >= Views) continue;
                    // On round the corner from there.
                    var end = from + way * (open - Short + 0.3);
                    if ((end - head).Length > Farthest || Near(views, end)) continue;
                    views.Add(end);
                }
            }
            return true;
        }

        private static bool Near(List<V3> views, V3 p)
        {
            foreach (var v in views) if ((v - p).Length < Apart) return true;
            return false;
        }
    }
}
