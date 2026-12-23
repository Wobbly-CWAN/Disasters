using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>Where the tornado model's parts are, measured from its meshes, and how far one has to be shortened from
    /// below to end over a ceiling. A unit is height / 74.86 metres; one up is that
    /// times how far it is stretched. No Unity here.</summary>
    internal static class PartReach
    {
        internal const int Funnel = 0, Rings2 = 1, Rings = 2, Rings3 = 3, Parts = 4;
        internal const double Units = 74.86, Margin = 5, Clear = 0.7, Least = 0.5;
        private const double From = -5, Step = 5;
        private static readonly double[] Lowest = { -2.4, -2.4, 3.1, -1.7 };

        // Inner and outer radius by 5-unit band from -5 up; the last goes on upwards. A band with no vertex in it has the
        // smallest inner and largest outer radius of its neighbours, as a triangle can span it.
        private static readonly double[][] Inner =
        {
            new[] { 2.6, 6.9, 2.9, 8.3, 3.9, 5.1, 5.5, 8.2, 8.2 },
            new[] { 17, 11.6, 11.6, 12.2, 14.1, 3.8, 3.8, 3.8, 3.8 },
            new[] { 14.3, 14.3, 14.5, 13.3, 13.7, 12.7, 12.7, 15.5, 15.5 },
            new[] { 22.9, 14.4, 14.4, 15.2, 23.2, 42.6, 39.1, 27.1, 27.1 },
        };
        private static readonly double[][] Outer =
        {
            new[] { 7.8, 9.5, 9.8, 10.4, 12, 12, 13.3, 14.6, 14.6 },
            new[] { 19, 19, 14.4, 14.7, 14.8, 19.3, 19.3, 19.3, 19.3 },
            new[] { 14.6, 14.6, 14.7, 16.7, 24, 24.1, 15.7, 27.5, 27.5 },
            new[] { 27.7, 27.7, 17.4, 27.2, 30.4, 48.8, 48.7, 86.5, 86.5 },
        };

        private static int Band(double y) => (int)Math.Max(0, Math.Min(Inner[0].Length - 1, Math.Floor((y - From) / Step)));

        /// <summary>The y of the part's lowest point, in units.</summary>
        internal static double Bottom(int part) => Lowest[part];

        /// <summary>Is any of the part, with its margin, at this distance from the axis between these heights (units over the
        /// foot).</summary>
        internal static bool Crosses(int part, double distance, double y0, double y1, double unit, double width, double margin = Margin)
        {
            if (y1 < Lowest[part]) return false;
            double scale = unit * width;
            for (int i = Band(y0), last = Band(y1); i <= last; i++)
                if (distance >= Inner[part][i] * scale - margin && distance <= Outer[part][i] * scale + margin) return true;
            return false;
        }

        /// <summary>The highest ceiling, in metres over the foot, of the rooms the part crosses; 0 when it crosses none.</summary>
        internal static double Crossed(int part, List<RoomCell> cells, double footX, double footY, double footZ, double unit, double width, double up = 0)
        {
            if (up <= 0) up = unit;
            double widest = 0, highest = 0;
            foreach (var r in Outer[part]) widest = Math.Max(widest, r);
            widest = widest * unit * width + Margin;
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                double over = c.Ceiling - footY;
                if (over <= highest) continue;
                double dx = c.X - footX, dz = c.Z - footZ, square = dx * dx + dz * dz;
                if (square > widest * widest) continue;
                if (Crosses(part, Math.Sqrt(square), (c.Floor - footY) / up, over / up, unit, width)) highest = over;
            }
            return highest;
        }

        /// <summary>The y scale at which the part ends just over the ceiling (metres over the foot), never longer than it is
        /// and never under a half. The unit is the one up.</summary>
        internal static double Length(int part, double length, double ceiling, double unit) =>
            Math.Min(length, Math.Max(Least, (LifeState.MeshTop - (ceiling + Clear) / unit) / (LifeState.MeshTop - Lowest[part])));
    }

    /// <summary>How far one part is lifted, in metres: up fast, so it is there in time, and down only after a moment.</summary>
    internal struct Raise
    {
        internal const double Rise = 15, Fall = 6, Wait = 1.5;
        internal double Height;
        private double _held;

        internal void Step(double want, double seconds)
        {
            if (want >= Height)
            {
                Height = Math.Min(want, Height + Rise * seconds);
                _held = 0;
                return;
            }
            _held += seconds;
            if (_held >= Wait) Height = Math.Max(want, Height - Fall * seconds);
        }
    }
}
