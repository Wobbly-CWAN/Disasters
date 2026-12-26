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
    /// and the highest there is over land. <see cref="Full"/> is how much of the sea's force is here, <see cref="Breaks"/> how
    /// far the big waves break over land.</summary>
    internal struct Washed
    {
        internal double B, Sea, Street, High, Full, Breaks;
    }

    // The moving shoreline: the water at the sea's edge runs up and draws back with the waves. And over flooded land the sea's
    // own waves run on, as high as the depth lets them and held back by houses, with four small ones of the streets' own that
    // run along their ways in from the sea.
    internal sealed partial class SeaShape
    {
        private const double RunMost = 2, RunPer = 0.45, FarPer = 4.5, DrawBack = 0.6, NoRun = 0.001;
        // The street's waves: the water's speed per wave height over depth, and its most.
        private const double Flowing = 7, FlowMost = 3;
        // The big waves over flooded land: the water's speed is at least this and at most this, between them this times the
        // root of the depth; the most their run-up is, m.
        private const double LandSlow = 3, LandFast = 6, LandPerRoot = 1.5, LandRun = 1.2;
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
        /// <param name="step">The width of the mesh's cells there; 0 for the finest.</param>
        internal double Picture(double x, double z, double[] turned, in ShorePoint s, int row, bool leans, out double gx,
                                out double gz, out double lost, out Washed washed, double step = 0)
        {
            washed = new Washed { Sea = 1, Full = 1 };
            if (s.Open < 1)
                return s.Ways ? Drawn4(x, z, turned, s, row, leans, step, out gx, out gz, out lost, out washed)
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

        // How the two seas share a place; how high the small street waves may be there; how much of the big ones comes past the
        // houses (none held where the houses are drowned); and each one's run-up.
        private void Shares(in ShorePoint s, out double sea, out double high, out double swell, out double runSea, out double runLand,
                            out double b)
        {
            sea = Smooth(LandFrom, 1, s.Open);
            high = swell = runSea = runLand = b = 0;
            if (!(Height > 0)) return;
            double d = s.Depth, held = Tuning.WaveShelter == 1 ? s.Reach : Math.Pow(s.Reach, Tuning.WaveShelter),
                   free = Tuning.WaveStreets * Tuning.WaveStreetHigh * Math.Min(1.25, Height / 12) * held;
            high = Math.Min(free, Tuning.WaveStreetDeep * d * Math.Sqrt(held));
            swell = Tuning.WaveShelter == 1 ? s.Swell : Math.Pow(s.Swell, Tuning.WaveShelter);
            swell += (1 - swell) * Smooth(-2, 3, s.Level - s.Shade);
            double by = Tuning.WaveShore, root = Math.Sqrt(Height);
            if (!(by > 0)) return;
            double mostSea = Math.Min(RunMost, by * Math.Min(RunMost, RunPer * root)),
                   mostLand = Math.Min(RunMost, by * Math.Min(LandRun, 0.3 * root) * Math.Min(1, Tuning.WaveStreets * Tuning.WaveLand)
                                                * swell * (1 - Smooth(0.2, 0.6, s.House)) * (s.Steep > 0 ? s.Steep : 1)),
                   most = sea * mostSea + (1 - sea) * mostLand;
            if (!(most > 0)) return;
            b = d > 0 ? 1 - Smooth(0, 2.5 * most, d) : 1;
            double far = FarPer * root, fade = 1 - Smooth(0.3 * far, far, s.Off);
            runSea = mostSea * fade;
            runLand = mostLand * fade;
        }

        // The water over flooded land at one moment: the big waves' height and what is left of their slope; how much of them a
        // house leaves; the water's share of their speed; the small street wave and its slope per measure.
        private struct Drowned
        {
            internal double Big, Left, Calm, Share, Small, SmallSlope;
        }

        /// <summary>The one place for the height over flooded land, the boats' and the picture's.</summary>
        /// <param name="h">The open sea's height there, before any shore.</param>
        /// <param name="n">The small street waves' measure.</param>
        /// <param name="near">1 where houses are drawn true; a coarse mesh has less.</param>
        private static void Over(in ShorePoint s, double h, double n, double high, double swell, double near, out Drowned w)
        {
            w = default;
            double d = s.Depth, house = near * Smooth(0.2, 0.6, s.House), v = Tuning.WaveStreets * Tuning.WaveLand * swell * h, q = 0;
            bool deep = d > Dry;
            if (deep)
            {
                double most = v < 0 ? 0.45 * d : Tuning.WaveLandDeep * d;
                q = Math.Tanh(v / most);
                w.Big = most * q;
                w.Left = 1 - q * q;
            }
            // Under a house only once the crest goes over its roof.
            w.Calm = 1 - house * (1 - Smooth(-0.5, 1, w.Big - (s.Top - s.Level)));
            w.Big *= w.Calm;
            if (!deep) return;
            w.Share = Math.Abs(v) > 0.01 ? w.Big / v : w.Calm;
            double small = 0.6 * high * n, cap = small < 0 ? 0.15 * d : Math.Min(0.3 * d, 1.2), r = Math.Tanh(small / cap),
                   indoors = 1 - 0.6 * house;
            w.Small = cap * r * indoors;
            w.SmallSlope = 0.6 * high * (1 - r * r) * indoors;
        }

        private void Inland(double x, double z, double t, in ShorePoint s, double[] less, out WavePoint p)
        {
            p = default;
            if (Height <= 0) return;
            Shares(s, out double sea, out double high, out double swell, out double runSea, out double runLand, out double b);
            bool deep = s.Depth > Dry;
            if (!deep && sea * runSea + (1 - sea) * runLand <= NoRun) return;
            Raw(x, z, t, less, out var open);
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
            double n = r + Skew * (r * r - 1.0 / 16), dn = 1 + 2 * Skew * r;
            Over(s, open.Y, n, high, swell, 1, out var w);
            double f = 0, y = deep && sea > 0 ? Shore(open.Y, s.Depth, out f) : 0, wash = Up(2 * open.Y / Height, out double rise),
                   big = Tuning.WaveStreets * Tuning.WaveLand * swell;
            // Calm is not differentiated: inside a house that would give rises of 30 m/s.
            double ofSea = sea * (f * (1 - b) + runSea * rise * (2 / Height) * b)
                           + (1 - sea) * (w.Left * big * w.Calm * (1 - b) + runLand * rise * (2 / Height) * b),
                   ofStreet = (1 - sea) * dn * w.SmallSlope * (1 - b);
            p.Y = (sea * y + (1 - sea) * (w.Big + w.Small)) * (1 - b) + (sea * runSea + (1 - sea) * runLand) * wash * b;
            p.Gx = ofSea * open.Gx + ofStreet * along * s.Wx;
            p.Gz = ofSea * open.Gz + ofStreet * along * s.Wz;
            p.Uy = ofSea * open.Uy + ofStreet * rising;
            // Over land the big waves' water, and the street's forward on a crest and back in a trough, along the way.
            double ux = open.Ux * big * w.Share, uz = open.Uz * big * w.Share;
            double length = Math.Sqrt(s.Wx * s.Wx + s.Wz * s.Wz);
            if (length >= 0.05)
            {
                double flow = Math.Max(-FlowMost, Math.Min(FlowMost, Flowing * w.Small / Math.Max(s.Depth, 0.8))) / length;
                ux += flow * s.Wx;
                uz += flow * s.Wz;
            }
            double fast = Math.Min(LandFast, Math.Max(LandSlow, LandPerRoot * Math.Sqrt(s.Depth))), speed = Math.Sqrt(ux * ux + uz * uz);
            if (speed > fast)
            {
                ux *= fast / speed;
                uz *= fast / speed;
            }
            p.Ux = (sea * open.Ux + (1 - sea) * ux) * (1 - 0.5 * b);
            p.Uz = (sea * open.Uz + (1 - sea) * uz) * (1 - 0.5 * b);
            // Deep over drowned land the sea hits like the sea.
            double full = sea + (1 - sea) * swell * w.Calm * Smooth(8, 16, s.Depth);
            p.White = full > 0 ? full * White(p.Y, p.Gz, Height) : 0;
        }

        // Inland for the picture: the sine table, no speeds.
        private double Drawn4(double x, double z, double[] turned, in ShorePoint s, int row, bool leans, double step, out double gx,
                              out double gz, out double lost, out Washed washed)
        {
            gx = gz = lost = 0;
            washed = new Washed { Sea = 1, Full = 1 };
            if (Height <= 0) return 0;
            Shares(s, out double sea, out double high, out double swell, out double runSea, out double runLand, out double b);
            washed.Sea = sea;
            washed.Full = sea;
            bool deep = s.Depth > Dry;
            if (!deep && sea * runSea + (1 - sea) * runLand <= NoRun) return 0;
            double h = Raw(x, z, turned, row, leans, out double hx, out double hz);
            double r = 0, along = 0;
            for (int i = 0; i < Streets; i++)
            {
                double th = StreetK[i] * s.Way + turned[Count + i], sin = Wave(th), cos = Wave(th + Math.PI / 2);
                r += ShortEach * sin * (1 - Skew * cos);
                along += ShortEach * StreetK[i] * (cos - Skew * (2 * cos * cos - 1));
            }
            double n = r + Skew * (r * r - 1.0 / 16), dn = 1 + 2 * Skew * r;
            Over(s, h, n, high, swell, 1 - Smooth(2.5, 6, step), out var w);
            double f = 0, y = deep && sea > 0 ? Shore(h, s.Depth, out f) : 0, wash = Up(2 * h / Height, out double rise),
                   big = Tuning.WaveStreets * Tuning.WaveLand * swell;
            double ofSea = sea * (f * (1 - b) + runSea * rise * (2 / Height) * b)
                           + (1 - sea) * (w.Left * big * w.Calm * (1 - b) + runLand * rise * (2 / Height) * b),
                   ofStreet = (1 - sea) * dn * w.SmallSlope * (1 - b);
            gx = ofSea * hx + ofStreet * along * s.Wx;
            gz = ofSea * hz + ofStreet * along * s.Wz;
            double kept = sea * f + (1 - sea) * big * w.Left * w.Calm;
            lost = _lost[row] * kept * kept * (1 - b) * (1 - b);
            washed.B = b;
            washed.Street = w.Small;
            washed.High = Math.Max(high, Math.Min(big * Height, 0.8 * s.Depth));
            washed.Full = sea + (1 - sea) * swell * w.Calm * Smooth(8, 16, s.Depth);
            double up = (sea * y + (1 - sea) * (w.Big + w.Small)) * (1 - b) + (sea * runSea + (1 - sea) * runLand) * wash * b;
            // A big wave too high for the water it is in breaks on its way up.
            if (deep)
            {
                double most = Tuning.WaveLandDeep * s.Depth;
                washed.Breaks = (1 - sea) * w.Calm * Smooth(0.8, 1.8, big * Height / most) * Smooth(0, 0.6, up / most);
            }
            return up;
        }

        /// <summary>How hard the waves are on a boat at a place, 0 to 1: see <see cref="BoatRules.Rough"/>.</summary>
        internal double Rough(in ShorePoint s)
        {
            if (!(s.Open < 1 && s.Ways)) return BoatRules.Rough(Height, s.Depth, s.Open);
            if (!(Height > 0)) return 0;
            Shares(s, out double sea, out _, out double swell, out _, out _, out _);
            // The big waves' highest there, and what a house leaves of that.
            double crest = Math.Min(Tuning.WaveStreets * Tuning.WaveLand * swell * Height, Tuning.WaveLandDeep * s.Depth),
                   calm = 1 - Smooth(0.2, 0.6, s.House) * (1 - Smooth(-0.5, 1, crest - (s.Top - s.Level)));
            return BoatRules.Felt(Height * sea * WaveField.Fade(s.Depth, Height, s.Open) + (1 - sea) * crest * calm);
        }

        /// <summary>The white on the front of a big wave that breaks over land; for the picture only.</summary>
        /// <param name="bgx">The big waves' slope, with <paramref name="bgz"/>.</param>
        /// <param name="foam">The foam setting.</param>
        internal static double LandWhite(in Washed w, double bgx, double bgz, double foam) =>
            w.Breaks * Smooth(0.08, 0.30, -bgz) * 0.9 * foam / 1.4;

        /// <summary>The white on the front of a street's crest; for the picture only, boats are not hit by it.</summary>
        /// <param name="gx">The water's slope, with <paramref name="gz"/>.</param>
        /// <param name="foam">The foam setting.</param>
        internal static double StreetWhite(in Washed w, in ShorePoint s, double gx, double gz, double foam)
        {
            double length = Math.Sqrt(s.Wx * s.Wx + s.Wz * s.Wz);
            if (w.Sea >= 1 || length < 0.05) return 0;
            double front = -(gx * s.Wx + gz * s.Wz) / length;
            return (1 - w.Sea) * Smooth(0.05, 0.45, w.Street / Math.Max(w.High, 0.01)) * Smooth(0.02, 0.10, front)
                   * Smooth(0.25, 0.8, w.High) * (1 - w.Breaks) * 0.8 * foam / 1.4;
        }

        /// <summary>The white at the water's edge: where a high sea's run-up is thin over the sand.</summary>
        /// <param name="b">The shore's share.</param>
        /// <param name="height">The sea's height.</param>
        /// <param name="thin">The water over the ground, in metres; under 0 it has drawn back.</param>
        internal static double EdgeWhite(double b, double height, double thin) =>
            b * Smooth(1, 4, height) * (1 - Smooth(0.15, 0.7, thin)) * Smooth(-0.3, 0, thin) * 0.85 * Math.Min(1, Tuning.WaveShore);
    }
}
