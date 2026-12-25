using System;

namespace Disasters.Weather
{
    /// <summary>One point of the sea: its height over the sea's level, its slope, the water's speed (m/s) and how much of it is
    /// white, breaking water (0 to 1).</summary>
    internal struct WavePoint
    {
        internal double Y, Gx, Gz, Ux;
        /// <summary>How fast the surface rises at a fixed place, not the water's own speed: see <see cref="BoatRules.Flow"/>.</summary>
        internal double Uy;
        internal double Uz, White;
    }

    /// <summary>The storm sea at one height and wavelength: 16 fixed waves of a storm spectrum, only their heights change. Never
    /// changed once made, so another thread can read it.
    /// <para>In order: the waves, each with a steeper front; sharper crests; the crests run ahead of their feet (the lean);
    /// shallow water.</para></summary>
    internal sealed partial class SeaShape
    {
        internal const int Count = 16;
        internal const double Gravity = 19.62, Lean = 0.6, Skew = 0.35, Sharp = 0.25, Toward = 0, Most = 20;
        private const double LeanFrom = 0.4, LeanTo = 1.6, LeanCells = 15, Dry = 0.05;
        private const int Rows = 161, Steps = 4096;
        private const double Turn = 2 * Math.PI;
        /// <summary>Over flooded land: the first of the four waves that carry the first <see cref="ShortMost"/> metres there, and
        /// where the open sea's own waves are gone, as <see cref="SeaDepth.Open(double, double, double)"/> says.</summary>
        private const int Short = 12;
        internal const double ShortMost = 1, LandFrom = 0.6;
        // The four at this amplitude make a sea 1 m high: 4 x the root of half the sum of their squares.
        private const double ShortEach = 0.17677669529663687;

        /// <summary>Fixed, longest first. <see cref="K"/> per metre, <see cref="W"/> per second, the direction, radians.</summary>
        internal static readonly double[] Length = { 240, 205, 176, 151, 131, 113, 97, 83, 70, 58, 47, 37, 29, 22.5, 17, 12.7 },
            K = new double[Count], W = new double[Count], Dx = new double[Count], Dz = new double[Count],
            Phase = { 0.9, 4.1, 2.3, 5.6, 0.2, 3.4, 1.7, 4.8, 2.9, 0.6, 5.1, 1.2, 3.8, 2.1, 4.4, 0.4 };

        // Degrees from the main direction.
        private static readonly double[] Degrees = { 3, -4, 1, 5, -3, -6, 4, 8, -9, 6, -14, 17, -20, 24, -28, 32 };
        // By mesh step: how much of each wave is drawn, and how many waves have any of it.
        private static readonly double[] Drawn = new double[Rows * Count], Sine = new double[Steps + 1];
        private static readonly int[] Longest = new int[Rows];
        // Each wave's number along x and z, in steps of the sine table per metre.
        private static readonly double[] TableX = new double[Count], TableZ = new double[Count];

        static SeaShape()
        {
            for (int i = 0; i < Count; i++)
            {
                K[i] = Turn / Length[i];
                W[i] = Math.Sqrt(Gravity * K[i]);
                Dx[i] = Math.Sin((Toward + Degrees[i]) * Math.PI / 180);
                Dz[i] = Math.Cos((Toward + Degrees[i]) * Math.PI / 180);
                TableX[i] = K[i] * Dx[i] * (Steps / Turn);
                TableZ[i] = K[i] * Dz[i] * (Steps / Turn);
            }
            for (int q = 0; q < Rows; q++)
            {
                double cell = 1.25 * Math.Pow(2, q / 20.0);
                for (int i = 0; i < Count; i++)
                {
                    double w = Smooth(1.6, 2.8, Length[i] / cell);
                    Drawn[q * Count + i] = w;
                    if (w > 0.01) Longest[q] = i + 1;
                }
            }
            for (int i = 0; i <= Steps; i++) Sine[i] = Math.Sin(Turn * i / Steps);
        }

        /// <summary>The height really met: the mean of the highest third; the wavelength setting; the speed of a crest.</summary>
        internal readonly double Height, Stretch, CrestSpeed;
        internal readonly double[] A;
        // The drawn amplitudes by mesh step, and the squared amplitude left out.
        private readonly double[] _drawn = new double[Rows * Count], _slope = new double[Rows * Count], _lost = new double[Rows];
        private readonly double _lean;

        internal SeaShape(double height, double stretch)
        {
            Stretch = stretch;
            A = new double[Count];
            if (!(height >= 0.01)) return;
            Height = height;
            _lean = Lean * height / 2;
            double peak = Math.Max(45, Math.Min(200, stretch * Math.Max(8, Math.Min(10, 11 - height / 4)) * height));
            double wp = Math.Sqrt(Gravity * Turn / peak), sum = 0;
            for (int i = 0; i < Count; i++)
            {
                double w = W[i];
                double from = i > 0 ? (W[i - 1] + w) / 2 : w - (W[1] - w) / 2;
                double to = i < Count - 1 ? (w + W[i + 1]) / 2 : w + (w - W[i - 1]) / 2;
                double s = w < wp ? 0.07 : 0.09;
                double r = Math.Exp(-(w - wp) * (w - wp) / (2 * s * s * wp * wp));
                double energy = Math.Pow(w, -5) * Math.Exp(-1.25 * Math.Pow(wp / w, 4)) * Math.Pow(3.3, r);
                A[i] = Math.Sqrt(2 * energy * (to - from));
                sum += A[i] * A[i] / 2;
            }
            double scale = height / 4 / Math.Sqrt(sum), speed = 0, weight = 0;
            for (int i = 0; i < Count; i++)
            {
                A[i] *= scale;
                speed += A[i] * A[i] * W[i] / K[i];
                weight += A[i] * A[i];
            }
            CrestSpeed = speed / weight;
            for (int q = 0; q < Rows; q++)
                for (int i = 0; i < Count; i++)
                {
                    double w = Drawn[q * Count + i];
                    _drawn[q * Count + i] = w * A[i];
                    _slope[q * Count + i] = w * A[i] * K[i];
                    _lost[q] += A[i] * A[i] * (1 - w * w);
                }
        }

        /// <summary>Breaking water: the top and the front of a high crest of a high sea. The same for boats and picture.</summary>
        /// <param name="h">The water's height over the sea's level.</param>
        /// <param name="gz">Its slope along +z, the way the waves run.</param>
        /// <param name="height">The sea's height.</param>
        internal static double White(double h, double gz, double height) =>
            height <= 0 ? 0 : Smooth(0.5, 1.1, 2 * h / height) * Smooth(-0.05, 0.3, -gz) * Smooth(1.2, 3.5, height);

        /// <param name="depth">The water's depth there.</param>
        /// <param name="open">How open to the sea the place is, from <see cref="SeaDepth.Open(double, double, double)"/>: 1 leaves
        /// every digit as the open sea has it.</param>
        /// <param name="less">A factor for every wave's height, as one boat feels them; null for the drawn sea. A wave at 0 is
        /// skipped.</param>
        internal void At(double x, double z, double t, double depth, double open, double[] less, out WavePoint p)
        {
            p = default;
            if (Height <= 0 || !(depth > Dry)) return;
            double sea = 1, low = 0, small = 0;
            if (open < 1) Land(depth, open, out sea, out low, out small);
            if (sea > 0 || low > 0)
            {
                Raw(x, z, t, less, out p);
                double y = Shore(p.Y, depth, out double f);
                if (open < 1)
                {
                    y = y * sea + p.Y * low;
                    f = f * sea + low;
                    p.Ux *= sea + low;
                    p.Uz *= sea + low;
                }
                p.Y = y;
                p.Gx *= f;
                p.Gz *= f;
                p.Uy *= f;
            }
            if (small > 0) AddShort(x, z, t, small, less, ref p);
            p.White = White(p.Y, p.Gz, Height);
        }

        /// <summary>The open sea's, whatever the sea's level: <see cref="Sea.At"/> is the water of a place.</summary>
        internal void At(double x, double z, double t, double depth, double[] less, out WavePoint p) => At(x, z, t, depth, 1, less, out p);

        // The open sea before the shore bends it.
        private void Raw(double x, double z, double t, double[] less, out WavePoint p)
        {
            Sum(x, z, t, less, out double r, out double gx, out double gz, out double vt, out double ux, out double uz);
            double q = 1 + 2 * Sharp * r / Height, h = Sharpen(r);
            gx *= q;
            gz *= q;
            vt *= q;
            double c = 2 * h / Height;
            if (c > LeanFrom)
            {
                double m = Leaning(c, out double dm), x1 = gx, z1 = gz, t1 = vt;
                Sum(x, z - _lean * m, t, less, out r, out gx, out gz, out vt, out ux, out uz);
                q = 1 + 2 * Sharp * r / Height;
                h = Sharpen(r);
                gx *= q;
                gz *= q;
                vt *= q;
                // The chain rule: how far the crest is moved changes with x, z and t as the first height does.
                double by = gz * _lean * dm;
                gx -= by * x1;
                vt -= by * t1;
                gz -= by * z1;
            }
            p = new WavePoint { Y = h, Gx = gx, Gz = gz, Ux = ux, Uy = vt, Uz = uz };
        }

        /// <summary>What a place on flooded land has of each: the open sea's waves as the shore bends them (a share), the same
        /// waves only lowered (a share), and the short ones, in metres of height. The last two together are at most
        /// 0.8 x depth x open high.</summary>
        internal void Land(double depth, double open, out double sea, out double low, out double small)
        {
            sea = Smooth(LandFrom, 1, open);
            double high = Math.Min(Height, 0.8 * depth * open);
            small = Math.Min(high, ShortMost);
            low = (1 - sea) * Math.Sqrt(high * high - small * small) / Height;
            small *= 1 - sea;
        }

        private static void AddShort(double x, double z, double t, double small, double[] less, ref WavePoint p)
        {
            for (int i = Short; i < Count; i++)
            {
                double a = ShortEach * small * (less == null ? 1 : less[i]);
                double th = K[i] * (x * Dx[i] + z * Dz[i]) - W[i] * t + Phase[i], sin = Math.Sin(th), cos = Math.Cos(th);
                double shape = sin * (1 - Skew * cos), change = cos - Skew * (2 * cos * cos - 1);
                p.Y += a * shape;
                p.Gx += a * K[i] * change * Dx[i];
                p.Gz += a * K[i] * change * Dz[i];
                p.Uy -= a * W[i] * change;
                p.Ux += a * W[i] * shape * Dx[i];
                p.Uz += a * W[i] * shape * Dz[i];
            }
        }

        /// <summary>The same Y as <see cref="At"/> gives the drawn sea, nothing else.</summary>
        internal double HeightAt(double x, double z, double t, double depth, double open = 1)
        {
            if (Height <= 0 || !(depth > Dry)) return 0;
            if (open < 1)
            {
                At(x, z, t, depth, open, null, out var p);
                return p.Y;
            }
            double h = Sharpen(Rise(x, z, t)), c = 2 * h / Height;
            if (c > LeanFrom) h = Sharpen(Rise(x, z - _lean * Leaning(c, out _), t));
            return Shore(h, depth, out _);
        }

        /// <summary>How long <see cref="Turns"/>' array has to be.</summary>
        internal const int Turned = Count + Streets;

        /// <summary>For <see cref="Picture(double, double, double[], double, double, out double, out double, out double)"/>:
        /// where each wave is in its round at a time, so that a late clock loses nothing.</summary>
        internal static void Turns(double t, double[] into)
        {
            for (int i = 0; i < Count; i++) into[i] = (Phase[i] - Math.IEEERemainder(W[i] * t, Turn)) * (Steps / Turn);
            // The streets' four after them, in radians.
            if (into.Length > Count)
                for (int i = 0; i < Streets; i++) into[Count + i] = StreetPhase[i] - Math.IEEERemainder(StreetW[i] * t, Turn);
        }

        internal double Picture(double x, double z, double t, double depth, double step, out double gx, out double gz, out double lost)
        {
            var turned = new double[Count];
            Turns(t, turned);
            return Picture(x, z, turned, depth, step, out gx, out gz, out lost);
        }

        /// <summary>The row of weights for a mesh of cells this wide.</summary>
        internal static int Row(double step) => step <= 1.25 ? 0 : Math.Min(Rows - 1, (int)(20 * Math.Log(step / 1.25, 2) + 0.5));

        /// <summary>Cells this wide still show the crests running ahead.</summary>
        internal static bool Leans(double step) => step < LeanCells;

        /// <summary>The drawn sea's height and slope on a mesh of cells <paramref name="step"/> metres wide, 0 for all waves
        /// whole. Waves too short for the cells are left out; <paramref name="lost"/> is their squared height.</summary>
        internal double Picture(double x, double z, double[] turned, double depth, double step, out double gx, out double gz, out double lost) =>
            Picture(x, z, turned, depth, Row(step), Leans(step), out gx, out gz, out lost);

        /// <summary>As the other, for a mesh that works <see cref="Row"/> and <see cref="Leans"/> out once a point.</summary>
        internal double Picture(double x, double z, double[] turned, double depth, int row, bool leans, out double gx, out double gz,
                                out double lost)
        {
            gx = gz = lost = 0;
            if (Height <= 0 || !(depth > Dry)) return 0;
            lost = _lost[row];
            double h = Raw(x, z, turned, row, leans, out double sx, out double sz), y = Shore(h, depth, out double f);
            gx = sx * f;
            gz = sz * f;
            return y;
        }

        /// <summary>The same over what is land at the flat level: <paramref name="open"/> under 1.</summary>
        internal double Picture(double x, double z, double[] turned, double depth, double open, int row, bool leans, out double gx,
                                out double gz, out double lost)
        {
            gx = gz = lost = 0;
            if (Height <= 0 || !(depth > Dry)) return 0;
            double y = 0;
            Land(depth, open, out double sea, out double low, out double small);
            if (sea > 0 || low > 0)
            {
                double h = Raw(x, z, turned, row, leans, out gx, out gz);
                y = Shore(h, depth, out double f) * sea + h * low;
                f = f * sea + low;
                gx *= f;
                gz *= f;
                lost = _lost[row] * (sea + low) * (sea + low);
            }
            if (small > 0) y += DrawShort(x, z, turned, small, row, ref gx, ref gz);
            return y;
        }

        private double Raw(double x, double z, double[] turned, int row, bool leans, out double gx, out double gz)
        {
            double r = Drawing(x, z, turned, row, out double sx, out double sz);
            double q = 1 + 2 * Sharp * r / Height, h = Sharpen(r);
            sx *= q;
            sz *= q;
            double c = 2 * h / Height;
            if (c > LeanFrom && leans)
            {
                double m = Leaning(c, out double dm);
                r = Drawing(x, z - _lean * m, turned, row, out double tx, out double tz);
                q = 1 + 2 * Sharp * r / Height;
                h = Sharpen(r);
                tx *= q;
                tz *= q;
                double by = tz * _lean * dm;
                sx = tx - by * sx;
                sz = tz - by * sz;
            }
            gx = sx;
            gz = sz;
            return h;
        }

        // As AddShort, for the picture.
        private static double DrawShort(double x, double z, double[] turned, double small, int row, ref double gx, ref double gz)
        {
            double y = 0;
            for (int i = Short; i < Longest[row]; i++)
            {
                double a = ShortEach * small * Drawn[row * Count + i];
                double at = x * TableX[i] + z * TableZ[i] + turned[i] + (1 << 30);
                long whole = (long)at;
                double part = at - whole;
                int s = (int)whole & (Steps - 1), c = (s + Steps / 4) & (Steps - 1);
                double sin = Sine[s] + (Sine[s + 1] - Sine[s]) * part, cos = Sine[c] + (Sine[c + 1] - Sine[c]) * part;
                y += a * sin * (1 - Skew * cos);
                double slope = a * K[i] * (cos - Skew * (2 * cos * cos - 1));
                gx += slope * Dx[i];
                gz += slope * Dz[i];
            }
            return y;
        }

        private double Sharpen(double r) => r + Sharp * (r * r - Height * Height / 16) / Height;

        // How much of the lean a crest of measure c has, and how that changes with the height.
        private double Leaning(double c, out double perMetre)
        {
            double u = Math.Max(0, Math.Min(1, (c - LeanFrom) / (LeanTo - LeanFrom)));
            perMetre = 6 * u * (1 - u) / (LeanTo - LeanFrom) * 2 / Height;
            return u * u * (3 - 2 * u);
        }

        // Shallow water: the waves don't shrink, their troughs do.
        private static double Shore(double h, double depth, out double slope)
        {
            double most = h < 0 ? 0.45 * depth : depth * (0.5 + 0.9 * Smooth(4, 6.5, depth));
            double q = Math.Tanh(h / most);
            slope = 1 - q * q;
            return most * q;
        }

        private double Rise(double x, double z, double t)
        {
            double r = 0;
            for (int i = 0; i < Count; i++)
            {
                double th = K[i] * (x * Dx[i] + z * Dz[i]) - W[i] * t + Phase[i];
                r += A[i] * Math.Sin(th) * (1 - Skew * Math.Cos(th));
            }
            return r;
        }

        // The waves added up before the crests are sharpened, with the slope, the rising speed and the water's sideways speed.
        private void Sum(double x, double z, double t, double[] less, out double r, out double gx, out double gz, out double vt,
                         out double ux, out double uz)
        {
            r = gx = gz = vt = ux = uz = 0;
            for (int i = 0; i < Count; i++)
            {
                double a = less == null ? A[i] : A[i] * less[i];
                if (a == 0) continue;
                double th = K[i] * (x * Dx[i] + z * Dz[i]) - W[i] * t + Phase[i];
                double sin = Math.Sin(th), cos = Math.Cos(th);
                double shape = sin * (1 - Skew * cos), change = cos - Skew * (2 * cos * cos - 1);
                r += a * shape;
                double slope = a * K[i] * change;
                gx += slope * Dx[i];
                gz += slope * Dz[i];
                vt -= a * W[i] * change;
                double speed = a * W[i] * shape;
                ux += speed * Dx[i];
                uz += speed * Dz[i];
            }
        }

        // As Sum, for the picture: the drawn waves only, from the sine table.
        private double Drawing(double x, double z, double[] turned, int row, out double gx, out double gz)
        {
            // Sums in locals: adding straight into the out arguments goes to memory every time.
            double r = 0, sx = 0, sz = 0;
            double[] sine = Sine, tx = TableX, tz = TableZ, dx = Dx, dz = Dz, drawn = _drawn, slopes = _slope;
            for (int i = 0, n = Longest[row], from = row * Count; i < n; i++)
            {
                double a = drawn[from + i];
                // Shifted by many whole rounds, so it is never negative.
                double at = x * tx[i] + z * tz[i] + turned[i] + (1 << 30);
                long whole = (long)at;
                double part = at - whole;
                int s = (int)whole & (Steps - 1), c = (s + Steps / 4) & (Steps - 1);
                double s0 = sine[s], c0 = sine[c], sin = s0 + (sine[s + 1] - s0) * part, cos = c0 + (sine[c + 1] - c0) * part;
                r += a * sin * (1 - Skew * cos);
                double slope = slopes[from + i] * (cos - Skew * (2 * cos * cos - 1));
                sx += slope * dx[i];
                sz += slope * dz[i];
            }
            gx = sx;
            gz = sz;
            return r;
        }

        /// <summary>The sine from the table, for what is only drawn. Off by less than 1e-6.</summary>
        internal static double Wave(double angle)
        {
            // Shifted by many whole rounds, so it is never negative.
            double at = angle * (Steps / Turn) + (1 << 30);
            long whole = (long)at;
            int s = (int)whole & (Steps - 1);
            var sine = Sine;
            double from = sine[s];
            return from + (sine[s + 1] - from) * (at - whole);
        }

        internal static double Smooth(double from, double to, double value)
        {
            double s = (value - from) / (to - from);
            s = s < 0 ? 0 : s > 1 ? 1 : s;
            return s * s * (3 - 2 * s);
        }
    }
}
