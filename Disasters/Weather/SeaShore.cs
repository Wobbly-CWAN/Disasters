using System;

namespace Disasters.Weather
{
    /// <summary>What the sea needs to know of a place for its shore. <see cref="SeaDepth.Shore"/> fills it.</summary>
    internal struct ShorePoint
    {
        /// <summary>Still water in metres, 0 on land; how open to the sea; metres from the still waterline on land, 0 in the
        /// water, <see cref="ShoreMap.Far"/> where far.</summary>
        internal double Depth, Open, Off;
    }

    // The moving shoreline: the water at the sea's edge runs up and draws back with the waves.
    internal sealed partial class SeaShape
    {
        private const double RunMost = 2, RunPer = 0.45, FarPer = 4.5, DrawBack = 0.6, NoRun = 0.001;

        /// <summary>The run-up at a place and the shore's share of the water there; false where the shore changes nothing.
        /// </summary>
        private bool Edge(in ShorePoint s, out double run, out double b)
        {
            run = b = 0;
            double by = Tuning.WaveShore;
            if (!(by > 0) || !(Height > 0)) return false;
            // Never past RunMost, whatever the setting: people who respawn stand higher than that over the water.
            double root = Math.Sqrt(Height), most = Math.Min(RunMost, by * Math.Min(RunMost, RunPer * root));
            b = s.Depth > 0 ? 1 - Smooth(0, 2.5 * most, s.Depth) : 1;
            if (b <= 0) return false;
            double far = FarPer * root;
            run = most * (1 - Smooth(0.3 * far, far, s.Off));
            return true;
        }

        // The run-up's shape of a measure of the wave: full up the beach, less far back.
        private static double Up(double u, out double slope)
        {
            double most = u > 0 ? 1 : DrawBack, q = Math.Tanh(u / most);
            slope = 1 - q * q;
            return most * q;
        }

        /// <summary>The water of a place, its shore and all.</summary>
        internal void At(double x, double z, double t, in ShorePoint s, double[] less, out WavePoint p)
        {
            if (s.Open < 1)
            {
                At(x, z, t, s.Depth, s.Open, less, out p);
                return;
            }
            if (!Edge(s, out double run, out double b))
            {
                At(x, z, t, s.Depth, 1, less, out p);
                return;
            }
            p = default;
            bool deep = s.Depth > Dry;
            if (!deep && run <= NoRun) return;
            Raw(x, z, t, less, out p);
            double f = 0, y = deep ? Shore(p.Y, s.Depth, out f) : 0, wash = Up(2 * p.Y / Height, out double rise);
            double k = f * (1 - b) + run * rise * (2 / Height) * b;
            p.Y = y * (1 - b) + run * wash * b;
            p.Gx *= k;
            p.Gz *= k;
            p.Uy *= k;
            p.Ux *= 1 - 0.5 * b;
            p.Uz *= 1 - 0.5 * b;
            p.White = White(p.Y, p.Gz, Height);
        }

        /// <summary>The same Y as <see cref="At(double, double, double, in ShorePoint, double[], out WavePoint)"/> gives the
        /// drawn sea.</summary>
        internal double HeightAt(double x, double z, double t, in ShorePoint s)
        {
            if (s.Open >= 1 && !Edge(s, out _, out _)) return HeightAt(x, z, t, s.Depth);
            At(x, z, t, s, null, out var p);
            return p.Y;
        }

        /// <summary>The drawn sea of a place; <paramref name="b"/> is the shore's share of it.</summary>
        internal double Picture(double x, double z, double[] turned, in ShorePoint s, int row, bool leans, out double gx,
                                out double gz, out double lost, out double b)
        {
            b = 0;
            if (s.Open < 1) return Picture(x, z, turned, s.Depth, s.Open, row, leans, out gx, out gz, out lost);
            if (!Edge(s, out double run, out double share)) return Picture(x, z, turned, s.Depth, row, leans, out gx, out gz, out lost);
            gx = gz = lost = 0;
            bool deep = s.Depth > Dry;
            if (!deep && run <= NoRun) return 0;
            b = share;
            double h = Raw(x, z, turned, row, leans, out double sx, out double sz);
            double f = 0, y = deep ? Shore(h, s.Depth, out f) : 0, wash = Up(2 * h / Height, out double rise);
            double k = f * (1 - b) + run * rise * (2 / Height) * b;
            gx = sx * k;
            gz = sz * k;
            // The swells that stand in for the waves left out end where the shore begins.
            lost = _lost[row] * (1 - b) * (1 - b);
            return y * (1 - b) + run * wash * b;
        }

        /// <summary>The white at the water's edge: where a high sea's run-up is thin over the sand.</summary>
        /// <param name="b">The shore's share.</param>
        /// <param name="height">The sea's height.</param>
        /// <param name="thin">The water over the ground, in metres; under 0 it has drawn back.</param>
        internal static double EdgeWhite(double b, double height, double thin) =>
            b * Smooth(1, 4, height) * (1 - Smooth(0.15, 0.7, thin)) * Smooth(-0.3, 0, thin) * 0.85 * Math.Min(1, Tuning.WaveShore);
    }
}
