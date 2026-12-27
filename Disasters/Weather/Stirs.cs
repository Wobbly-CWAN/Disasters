using System;

namespace Disasters.Weather
{
    /// <summary>Places where something turns the water: the waves calm there, and a turning, raised ring stands round a dent.
    /// Set from outside through <c>ModSea</c>. The picture and everything that floats ask here, so what is drawn is what
    /// carries.</summary>
    internal static class Stirs
    {
        internal const int Places = 4;
        /// <summary>Nothing changes farther out than this many radii.</summary>
        internal const double Reach = 2.4;
        // The slope is the difference over this many metres.
        private const double Over = 0.5;

        internal readonly struct One
        {
            internal readonly double X, Z, Radius, Strength, Spin;

            internal One(double x, double z, double radius, double strength, double spin)
            {
                X = x;
                Z = z;
                Radius = radius;
                Strength = strength;
                Spin = spin;
            }
        }

        // Swapped whole, never changed: the mesh's job reads it while the game runs on. Null: nothing is stirred.
        private static volatile One[] _all;

        internal static One[] All => _all;

        internal static void Set(int place, double x, double z, double radius, double strength, double spin)
        {
            if (place < 0 || place >= Places) return;
            var now = _all;
            bool on = strength > 0.001 && radius > 0;
            if (!on && (now == null || !(now[place].Strength > 0))) return;
            var next = now == null ? new One[Places] : (One[])now.Clone();
            next[place] = on ? new One(x, z, radius, Math.Min(1, strength), spin) : default;
            bool any = false;
            foreach (var one in next) any |= one.Strength > 0;
            _all = any ? next : null;
        }

        internal static void Clear() => _all = null;

        private static bool In(in One s, double x, double z)
        {
            double dx = x - s.X, dz = z - s.Z, most = Reach * s.Radius;
            return s.Strength > 0 && dx * dx + dz * dz < most * most;
        }

        // The ring and the dent, in shares of their height. The angle is clockwise from north, so that a positive spin turns
        // the ring with what turns counter-clockwise from the x axis.
        private static double Shape(in One s, double x, double z, double t)
        {
            double dx = x - s.X, dz = z - s.Z, d = Math.Sqrt(dx * dx + dz * dz) / s.Radius, a = Math.Atan2(dx, dz);
            double ring = (d - 1.15) / 0.35, dent = d / 0.6;
            return Math.Exp(-ring * ring) * (1 + 0.3 * Math.Sin(3 * a + s.Spin * 2.5 * t)) - 0.6 * Math.Exp(-dent * dent);
        }

        /// <summary>Changes a place's height and slope; gives back the white on it, 0 to 1.</summary>
        /// <param name="level">The sea's level; the depth is looked up here, the same for the picture and what floats.</param>
        /// <param name="cell">The mesh's cell there, which can't draw a small ring far off; 0 for the water itself.</param>
        /// <param name="calm">What is left of the waves there.</param>
        internal static double Apply(One[] all, double x, double z, double t, double level, double cell, ref double y, ref double gx,
                                     ref double gz, out double calm)
        {
            calm = 1;
            if (all == null) return 0;
            double add = 0, ax = 0, az = 0, white = 0, depth = -1;
            foreach (var s in all)
            {
                if (!In(s, x, z)) continue;
                double dx = x - s.X, dz = z - s.Z, d = Math.Sqrt(dx * dx + dz * dz) / s.Radius, a = Math.Atan2(dx, dz);
                calm *= 1 - 0.65 * s.Strength * (1 - SeaShape.Smooth(0.8, 2.2, d));
                if (depth < 0) depth = Depth(x, z, level);
                double high = 0.9 * s.Strength * Math.Min(1.8, s.Radius / 10) * SeaShape.Smooth(0.3, 3, depth);
                if (cell > 0) high *= SeaShape.Smooth(0.8, 2, s.Radius / cell);
                if (high > 0)
                {
                    add += high * Shape(s, x, z, t);
                    ax += high * (Shape(s, x + Over / 2, z, t) - Shape(s, x - Over / 2, z, t)) / Over;
                    az += high * (Shape(s, x, z + Over / 2, t) - Shape(s, x, z - Over / 2, t)) / Over;
                }
                double foam = 0.9 * s.Strength * (1 - SeaShape.Smooth(1.3, Reach, d))
                              * (0.55 + 0.45 * Math.Sin(2 * a + 4 * Math.Log(d + 0.3) + s.Spin * 2 * t));
                white = Math.Max(white, foam);
            }
            y = y * calm + add;
            gx = gx * calm + ax;
            gz = gz * calm + az;
            return white;
        }

        // Over a raised sea the roads and floors lie over the map's ground.
        private static double Depth(double x, double z, double level)
        {
            double depth = SeaDepth.At(x, z, level);
            return level > Sea.Flat ? Math.Max(0, depth - SeaDepth.Paving(x, z)) : depth;
        }

        private static bool Near(One[] all, double x, double z)
        {
            if (all == null || WaveField.Shape.Height <= 0) return false;
            foreach (var s in all)
                if (In(s, x, z)) return true;
            return false;
        }

        /// <summary>A height over the sea's level with what is stirred there.</summary>
        internal static double Height(double x, double z, double t, double level, double y)
        {
            var all = _all;
            if (!Near(all, x, z)) return y;
            double gx = 0, gz = 0;
            Apply(all, x, z, t, level, 0, ref y, ref gx, ref gz, out _);
            return y;
        }

        /// <summary>The same for the whole answer to a question about a place's water.</summary>
        internal static void At(double x, double z, double t, double level, ref WavePoint p)
        {
            var all = _all;
            if (!Near(all, x, z)) return;
            double y = p.Y, gx = p.Gx, gz = p.Gz;
            Apply(all, x, z, t, level, 0, ref y, ref gx, ref gz, out double calm);
            p.Y = y;
            p.Gx = gx;
            p.Gz = gz;
            p.Ux *= calm;
            p.Uy *= calm;
            p.Uz *= calm;
        }
    }
}
