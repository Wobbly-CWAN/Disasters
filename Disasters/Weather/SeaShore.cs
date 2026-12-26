using System;

namespace Disasters.Weather
{
    /// <summary>What the sea needs to know of a place for its shore. <see cref="SeaDepth.Shore"/> fills it.</summary>
    internal struct ShorePoint
    {
        /// <summary>Still water in metres, 0 on land; how open to the sea; metres from the still waterline on land, 0 in the
        /// water, <see cref="ShoreMap.Far"/> where far.</summary>
        internal double Depth, Open, Off;
        /// <summary>Metres of road or square over the bed map, over the flat level.</summary>
        internal double Paving;
        /// <summary>Where open is under 1 and there is a map of the streets: the path from today's sea round the houses, how much
        /// of its waves gets there, and how the path grows per metre along x and z.</summary>
        internal double Way, Reach, Wx, Wz;
        internal bool Ways;
        /// <summary>The still water's height at this place, y.</summary>
        internal double Level;
        /// <summary>With <see cref="Ways"/>: how much of the sea's big waves comes here, houses aside; how high the houses round
        /// about stand, y, 0 for none; how much of the place is under a roof, and that roof's top, y.</summary>
        internal double Swell, Shade, House, Top;
        /// <summary>The share of the run-up the ground's slope leaves; 0, as in a point made by hand, counts as 1. Here, and a
        /// float, it takes no room of its own.</summary>
        internal float Steep;
    }

    /// <summary>What the picture needs besides the height: the shore's share, the open sea's share, and the street's own wave
    /// and the highest it may be.</summary>
    internal struct Washed
    {
        internal double B, Sea, Street, High;
    }

    // The moving shoreline: the water at the sea's edge runs up and draws back with the waves. And over flooded land four waves
    // of their own, which run along the streets' ways in from the sea.
    internal sealed partial class SeaShape
    {
        private const double RunMost = 2, RunPer = 0.45, FarPer = 4.5, DrawBack = 0.6, NoRun = 0.001;
        // The street's waves: the highest crest there ever is, the water's speed per wave height over depth, and its most.
        private const double StreetMost = 2.2, Flowing = 7, FlowMost = 3;
        private const int Streets = 4;
        // Longest first; they run slower than the sea's.
        private static readonly double[] StreetK = { Turn / 46, Turn / 34, Turn / 25, Turn / 18 },
            StreetW = { Turn / 46 * 7.5, Turn / 34 * 7, Turn / 25 * 6.5, Turn / 18 * 6 }, StreetPhase = { 0.9, 4.1, 2.3, 5.6 };

        /// <summary>The run-up at a place and the shore's share of the water there; false where the shore changes nothing.
        /// </summary>
        private bool Edge(in ShorePoint s, out double run, out double b)
        {
            run = b = 0;
            double by = Tuning.WaveShore;
            if (!(by > 0) || !(Height > 0)) return false;
            // Never past RunMost, whatever the setting: people who respawn stand higher than that over the water.
            double root = Math.Sqrt(Height), most = Math.Min(RunMost, by * Math.Min(RunMost, RunPer * root));
            // A flat beach gets a lower run-up: there the full one moves the edge many metres at a jump.
            if (s.Steep > 0) most *= s.Steep;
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
                if (s.Ways) Inland(x, z, t, s, less, out p);
                // Without the map of the streets, their waves are as before.
                else At(x, z, t, s.Depth, s.Open, less, out p);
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

        /// <summary>The drawn sea of a place.</summary>
        internal double Picture(double x, double z, double[] turned, in ShorePoint s, int row, bool leans, out double gx,
                                out double gz, out double lost, out Washed washed)
        {
            washed = new Washed { Sea = 1 };
            if (s.Open < 1)
                return s.Ways ? Drawn4(x, z, turned, s, row, leans, out gx, out gz, out lost, out washed)
                              : Picture(x, z, turned, s.Depth, s.Open, row, leans, out gx, out gz, out lost);
            if (!Edge(s, out double run, out double share)) return Picture(x, z, turned, s.Depth, row, leans, out gx, out gz, out lost);
            gx = gz = lost = 0;
            bool deep = s.Depth > Dry;
            if (!deep && run <= NoRun) return 0;
            double b = washed.B = share;
            double h = Raw(x, z, turned, row, leans, out double sx, out double sz);
            double f = 0, y = deep ? Shore(h, s.Depth, out f) : 0, wash = Up(2 * h / Height, out double rise);
            double k = f * (1 - b) + run * rise * (2 / Height) * b;
            gx = sx * k;
            gz = sz * k;
            // The swells that stand in for the waves left out end where the shore begins.
            lost = _lost[row] * (1 - b) * (1 - b);
            return y * (1 - b) + run * wash * b;
        }

        // How the two seas share a place, how high the street's waves may be there, and each one's run-up.
        private void Shares(in ShorePoint s, out double sea, out double high, out double runSea, out double runStreet, out double b)
        {
            sea = Smooth(LandFrom, 1, s.Open);
            high = runSea = runStreet = b = 0;
            if (!(Height > 0)) return;
            double d = s.Depth, held = Tuning.WaveShelter == 1 ? s.Reach : Math.Pow(s.Reach, Tuning.WaveShelter),
                   free = Tuning.WaveStreets * Tuning.WaveStreetHigh * Math.Min(1.25, Height / 12) * held;
            high = Math.Min(free, Tuning.WaveStreetDeep * d * Math.Sqrt(held));
            double by = Tuning.WaveShore, root = Math.Sqrt(Height);
            if (!(by > 0)) return;
            double mostSea = Math.Min(RunMost, by * Math.Min(RunMost, RunPer * root)),
                   mostStreet = Math.Min(RunMost, by * Math.Min(0.6, 0.25 * free)), most = sea * mostSea + (1 - sea) * mostStreet;
            if (!(most > 0)) return;
            b = d > 0 ? 1 - Smooth(0, 2.5 * most, d) : 1;
            double far = FarPer * root, farStreet = 14 * Math.Min(1, free / 2);
            runSea = mostSea * (1 - Smooth(0.3 * far, far, s.Off));
            if (farStreet > 0) runStreet = mostStreet * (1 - Smooth(0.3 * farStreet, farStreet, s.Off));
        }

        // The street's wave of a measure n in water d deep, at most high: never over StreetMost, whatever the settings.
        private static double Capped(double n, double d, double high, out double slope)
        {
            slope = 0;
            if (!(d > Dry)) return 0;
            double v = high * n, m = v < 0 ? 0.45 * d : Math.Min(0.8 * d, StreetMost), q = Math.Tanh(v / m);
            slope = 1 - q * q;
            return m * q;
        }

        private void Inland(double x, double z, double t, in ShorePoint s, double[] less, out WavePoint p)
        {
            p = default;
            if (Height <= 0) return;
            Shares(s, out double sea, out double high, out double runSea, out double runStreet, out double b);
            bool deep = s.Depth > Dry;
            double run = sea * runSea + (1 - sea) * runStreet;
            if (!deep && run <= NoRun) return;
            WavePoint open = default;
            if (sea > 0) Raw(x, z, t, less, out open);
            // The four waves along the way. A boat's own feel for waves doesn't reach them.
            double r = 0, along = 0, rising = 0;
            for (int i = 0; i < Streets; i++)
            {
                double th = StreetK[i] * s.Way - StreetW[i] * t + StreetPhase[i], sin = Math.Sin(th), cos = Math.Cos(th);
                double change = cos - Skew * (2 * cos * cos - 1);
                r += ShortEach * sin * (1 - Skew * cos);
                along += ShortEach * StreetK[i] * change;
                rising -= ShortEach * StreetW[i] * change;
            }
            double n = r + Skew * (r * r - 1.0 / 16), dn = 1 + 2 * Skew * r, street = Capped(n, s.Depth, high, out double ds);
            double f = 0, y = deep && sea > 0 ? Shore(open.Y, s.Depth, out f) : 0, wash = Up(2 * open.Y / Height, out double rise),
                   washStreet = Up(2 * n, out double riseStreet);
            double ofSea = sea * (f * (1 - b) + runSea * rise * (2 / Height) * b),
                   ofStreet = (1 - sea) * dn * (ds * high * (1 - b) + runStreet * riseStreet * 2 * b);
            p.Y = (sea * y + (1 - sea) * street) * (1 - b) + (sea * runSea * wash + (1 - sea) * runStreet * washStreet) * b;
            p.Gx = ofSea * open.Gx + ofStreet * along * s.Wx;
            p.Gz = ofSea * open.Gz + ofStreet * along * s.Wz;
            p.Uy = ofSea * open.Uy + ofStreet * rising;
            p.Ux = sea * open.Ux;
            p.Uz = sea * open.Uz;
            // Forward on a crest and back in a trough, along the way.
            double length = Math.Sqrt(s.Wx * s.Wx + s.Wz * s.Wz);
            if (length >= 0.05)
            {
                double flow = Math.Max(-FlowMost, Math.Min(FlowMost, Flowing * street / Math.Max(s.Depth, 0.8))) * (1 - sea) / length;
                p.Ux += flow * s.Wx;
                p.Uz += flow * s.Wz;
            }
            p.Ux *= 1 - 0.5 * b;
            p.Uz *= 1 - 0.5 * b;
            p.White = sea > 0 ? sea * White(p.Y, p.Gz, Height) : 0;
        }

        // Inland for the picture: the sine table, no speeds.
        private double Drawn4(double x, double z, double[] turned, in ShorePoint s, int row, bool leans, out double gx, out double gz,
                              out double lost, out Washed washed)
        {
            gx = gz = lost = 0;
            washed = new Washed { Sea = 1 };
            if (Height <= 0) return 0;
            Shares(s, out double sea, out double high, out double runSea, out double runStreet, out double b);
            washed.Sea = sea;
            bool deep = s.Depth > Dry;
            double run = sea * runSea + (1 - sea) * runStreet;
            if (!deep && run <= NoRun) return 0;
            double h = 0, hx = 0, hz = 0;
            if (sea > 0) h = Raw(x, z, turned, row, leans, out hx, out hz);
            double r = 0, along = 0;
            for (int i = 0; i < Streets; i++)
            {
                double th = StreetK[i] * s.Way + turned[Count + i], sin = Wave(th), cos = Wave(th + Math.PI / 2);
                r += ShortEach * sin * (1 - Skew * cos);
                along += ShortEach * StreetK[i] * (cos - Skew * (2 * cos * cos - 1));
            }
            double n = r + Skew * (r * r - 1.0 / 16), dn = 1 + 2 * Skew * r, street = Capped(n, s.Depth, high, out double ds);
            double f = 0, y = deep && sea > 0 ? Shore(h, s.Depth, out f) : 0, wash = Up(2 * h / Height, out double rise),
                   washStreet = Up(2 * n, out double riseStreet);
            double ofSea = sea * (f * (1 - b) + runSea * rise * (2 / Height) * b),
                   ofStreet = (1 - sea) * dn * (ds * high * (1 - b) + runStreet * riseStreet * 2 * b);
            gx = ofSea * hx + ofStreet * along * s.Wx;
            gz = ofSea * hz + ofStreet * along * s.Wz;
            lost = _lost[row] * sea * sea * (1 - b) * (1 - b);
            washed.B = b;
            washed.Street = street;
            washed.High = high;
            return (sea * y + (1 - sea) * street) * (1 - b) + (sea * runSea * wash + (1 - sea) * runStreet * washStreet) * b;
        }

        /// <summary>How hard the waves are on a boat at a place, 0 to 1: see <see cref="BoatRules.Rough"/>.</summary>
        internal double Rough(in ShorePoint s)
        {
            if (!(s.Open < 1 && s.Ways)) return BoatRules.Rough(Height, s.Depth, s.Open);
            Shares(s, out double sea, out double high, out _, out _, out _);
            return Height > 0 ? BoatRules.Felt(Height * (sea * WaveField.Fade(s.Depth, Height, s.Open) + (1 - sea) * high / Height)) : 0;
        }

        /// <summary>The white on the front of a street's crest; for the picture only, boats are not hit by it.</summary>
        /// <param name="gx">The water's slope, with <paramref name="gz"/>.</param>
        /// <param name="foam">The foam setting.</param>
        internal static double StreetWhite(in Washed w, in ShorePoint s, double gx, double gz, double foam)
        {
            double length = Math.Sqrt(s.Wx * s.Wx + s.Wz * s.Wz);
            if (w.Sea >= 1 || length < 0.05) return 0;
            double front = -(gx * s.Wx + gz * s.Wz) / length;
            return (1 - w.Sea) * Smooth(0.05, 0.45, w.Street / Math.Max(w.High, 0.01)) * Smooth(0.02, 0.10, front)
                   * Smooth(0.25, 0.8, w.High) * 0.8 * foam / 1.4;
        }

        /// <summary>The white at the water's edge: where a high sea's run-up is thin over the sand.</summary>
        /// <param name="b">The shore's share.</param>
        /// <param name="height">The sea's height.</param>
        /// <param name="thin">The water over the ground, in metres; under 0 it has drawn back.</param>
        internal static double EdgeWhite(double b, double height, double thin) =>
            b * Smooth(1, 4, height) * (1 - Smooth(0.15, 0.7, thin)) * Smooth(-0.3, 0, thin) * 0.85 * Math.Min(1, Tuning.WaveShore);
    }
}
