using System;

namespace Disasters.Weather
{
    /// <summary>One filled strip along a surge's front, relative to its centre in x and z, the world's y. Plain arrays, made
    /// once.</summary>
    internal sealed class WaveStrip
    {
        /// <summary>The foam layers: streaks up the face, the foot's foam and the cap's, each big and small; two of each that
        /// take turns, one after the other.</summary>
        internal const int StreaksBig = 0, StreaksSmall = 2, FootBig = 4, FootSmall = 6, CapBig = 8, CapSmall = 10, Layers = 12;
        /// <summary>By layer, how many of a column's points from the toe on it has.</summary>
        internal static readonly int[] LayerRows =
        {
            WaveFront.Crest + 1, WaveFront.Crest + 1, WaveFront.Crest + 1, WaveFront.Crest + 1, WaveFront.Crest + 1, WaveFront.Crest + 1,
            WaveFront.Crest + 1, WaveFront.Crest + 1, WaveFront.Rows, WaveFront.Rows, WaveFront.Rows, WaveFront.Rows,
        };

        internal readonly FrontLine Line = new FrontLine();
        /// <summary>By column, then from the outermost apron point to the back.</summary>
        internal readonly float[] Positions = new float[WaveFront.Points * 3];
        internal readonly byte[] Colours = new byte[WaveFront.Points * 4];
        /// <summary>By layer, by column, then from the toe back.</summary>
        internal readonly float[][] Uv = New<float>(2);
        internal readonly byte[][] Alpha = New<byte>(1);
        /// <summary>By layer, whether any of it shows; its arrays hold nothing of use otherwise.</summary>
        internal readonly bool[] Worn = new bool[Layers];
        /// <summary>By column, how much the drawn water may leave the pushing one, 0 near people to 1.</summary>
        internal readonly double[] Free = new double[FrontLine.Columns];
        /// <summary>By column, how hard the lip has just come down, 0 to 1.</summary>
        internal readonly double[] Hit = new double[FrontLine.Columns];
        /// <summary>Columns in use; 0 without a front.</summary>
        internal int Count;
        internal double CentreX, CentreZ;
        /// <summary>By column, its lip, how far its base and crest are and the metres of the sheet's cell there.</summary>
        internal readonly double[] Lip = new double[FrontLine.Columns], Base = new double[FrontLine.Columns],
            High = new double[FrontLine.Columns], Sc = new double[FrontLine.Columns], Land = new double[FrontLine.Columns],
            Wide = new double[FrontLine.Columns], End = new double[FrontLine.Columns], Fore = new double[FrontLine.Columns], Firm = new double[FrontLine.Columns];
        internal readonly WaveCover Cover = new WaveCover();
        internal readonly double[] Peak = new double[FrontLine.Columns];
        /// <summary>By point of the column being filled, the share of it the fog leaves.</summary>
        internal readonly double[] Shows = new double[WaveFront.Stride];
        internal readonly double[] Arc = new double[WaveFront.Rows], CapAt = new double[WaveFront.Rows];

        private static T[][] New<T>(int each)
        {
            var all = new T[Layers][];
            for (int q = 0; q < Layers; q++) all[q] = new T[FrontLine.Columns * LayerRows[q] * each];
            return all;
        }
    }

    /// <summary>What a strip covers seen from above, by 4 m squares round its centre: 1 ahead of the toe, 2 behind it as far
    /// as the strip is solid. The sheet hides by this and by nothing else, so it is never hidden where no strip is.</summary>
    internal sealed class WaveCover
    {
        private const double Square = 4, Spare = 3.5;
        private const int Half = 475, Across = 2 * Half;
        private readonly byte[] _at = new byte[Across * Across];
        private double _cx, _cz;

        internal byte At(double x, double z)
        {
            int i = (int)((x - _cx) / Square + Half), j = (int)((z - _cz) / Square + Half);
            return i < 0 || j < 0 || i >= Across || j >= Across ? (byte)0 : _at[i * Across + j];
        }

        /// <summary>Whether everything within a sheet's cell of a place behind the toe is covered.</summary>
        internal bool Hides(double x, double z, double span)
        {
            if (At(x, z) < 3) return false;
            // The squares know a place to 3 m only.
            span += 3;
            // Near the eye no square is stepped over.
            int steps = span < 12 ? (int)Math.Ceiling(span / Square) : span > 15 ? 2 : 1;
            double each = span / steps;
            for (int i = -steps; i <= steps; i++)
                for (int j = -steps; j <= steps; j++)
                    if (At(x + i * each, z + j * each) < 2) return false;
            return true;
        }

        internal void Lay(WaveStrip strip, double cx, double cz)
        {
            Array.Clear(_at, 0, _at.Length);
            _cx = cx;
            _cz = cz;
            var line = strip.Line;
            for (int c = 0; c + 1 < strip.Count; c++)
            {
                if (line.Break[c]) continue;
                Quad(line, strip.Fore[c], 0, strip.Fore[c + 1], 0, c, 2);
                Quad(line, 0, strip.Firm[c] + Spare, 0, strip.Firm[c + 1] + Spare, c, 1);
                Quad(line, 0, strip.Firm[c] - Spare, 0, strip.Firm[c + 1] - Spare, c, 3);
                Quad(line, 0, 60 * strip.Wide[c], 0, 60 * strip.Wide[c + 1], c, 4);
            }
        }

        private void Quad(FrontLine f, double from0, double to0, double from1, double to1, int c, byte mark)
        {
            double ax = f.X[c] + f.Nx[c] * from0, az = f.Z[c] + f.Nz[c] * from0, bx = f.X[c] + f.Nx[c] * to0, bz = f.Z[c] + f.Nz[c] * to0;
            double dx = f.X[c + 1] + f.Nx[c + 1] * from1, dz = f.Z[c + 1] + f.Nz[c + 1] * from1,
                   ex = f.X[c + 1] + f.Nx[c + 1] * to1, ez = f.Z[c + 1] + f.Nz[c + 1] * to1;
            Fill(ax, az, bx, bz, ex, ez, mark);
            Fill(ax, az, ex, ez, dx, dz, mark);
        }

        private void Fill(double ax, double az, double bx, double bz, double cx, double cz, byte mark)
        {
            ax = (ax - _cx) / Square + Half; bx = (bx - _cx) / Square + Half; cx = (cx - _cx) / Square + Half;
            az = (az - _cz) / Square + Half; bz = (bz - _cz) / Square + Half; cz = (cz - _cz) / Square + Half;
            int from = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) - 0.5)),
                to = Math.Min(Across - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx)) - 0.5));
            for (int i = from; i <= to; i++)
            {
                double x = i + 0.5, low = double.MaxValue, high = double.MinValue;
                Cut(ax, az, bx, bz, x, ref low, ref high);
                Cut(bx, bz, cx, cz, x, ref low, ref high);
                Cut(cx, cz, ax, az, x, ref low, ref high);
                if (low > high) continue;
                int zFrom = Math.Max(0, (int)Math.Ceiling(low - 0.5)), zTo = Math.Min(Across - 1, (int)Math.Floor(high - 0.5));
                for (int k = i * Across + zFrom; k <= i * Across + zTo; k++) if (_at[k] < mark) _at[k] = mark;
            }
        }

        private static void Cut(double ax, double az, double bx, double bz, double x, ref double low, ref double high)
        {
            if (ax < x == bx < x) return;
            double z = az + (bz - az) * (x - ax) / (bx - ax);
            if (z < low) low = z;
            if (z > high) high = z;
        }
    }

    /// <summary>Fills the strip along a surge's front from the surge's own formula, so drawn and pushing water agree. The
    /// curling lip is an offset of the drawn points alone and goes to nothing near players, boats and the camera. No Unity.
    /// </summary>
    internal static class WaveFront
    {
        /// <summary>A column's points from the toe to the back, the one on the crest, and those ahead of the toe.</summary>
        internal const int Rows = 40, Crest = 25, Apron = 3, Stride = Rows + Apron, Points = FrontLine.Columns * Stride;
        /// <summary>The last of a column's points the depth pass draws: the rest of the back fades.</summary>
        internal const int Solid = 34;
        private const double Lift = 0.5, Toe = 58, Past = 60, FarFrom = 120, FarFull = 200;
        private static readonly double[] Ahead = { 1.5, 0.8, 0.3 };

        // The outline of a breaking wave seen from the side: the outline's units behind the toe, the share of the height.
        private static readonly double[] CurveX = { 0, 8, 17, 25, 31, 34.5, 35, 32.5, 27.5, 22, 17.5, 16.5, 17.5, 21, 28, 37, 47, 60 },
                                         CurveY = { 0, 0.03, 0.085, 0.19, 0.35, 0.53, 0.69, 0.82, 0.89, 0.885, 0.80, 0.76, 0.84, 0.95, 1.04, 1.075, 1.05, 0.97 };
        private const int Last = 16, Tip = 11;
        private const double Over = 1.05;
        /// <summary>The lip's points, evenly by length along the curve, and the body's.</summary>
        internal static readonly double[] LipX = new double[Crest + 1], LipY = new double[Crest + 1], BodyX = new double[Crest + 1], BodyY = new double[Crest + 1];
        private static readonly double[] Back = new double[Rows - Crest];
        // By point, its share of the crest's heave, up to the crest and behind it, and of the foot's rolling.
        private const int Rolls = 9;
        private static readonly double[] Rise = new double[Crest + 1], Sink = new double[Rows - Crest], Roll = new double[Rolls];
        private static readonly int TipRow;

        static WaveFront()
        {
            const int each = 100, all = Last * each + 1;
            var x = new double[all];
            var y = new double[all];
            var length = new double[all];
            for (int i = 0; i < Last; i++)
                for (int q = 0; q < each; q++)
                {
                    x[i * each + q] = Spline(CurveX, i, q / (double)each);
                    y[i * each + q] = Spline(CurveY, i, q / (double)each);
                }
            x[all - 1] = CurveX[Last];
            y[all - 1] = CurveY[Last];
            for (int i = 1; i < all; i++)
            {
                double dx = x[i] - x[i - 1], dy = 50 * (y[i] - y[i - 1]);
                length[i] = length[i - 1] + Math.Sqrt(dx * dx + dy * dy);
            }
            for (int j = 0, at = 0; j <= Crest; j++)
            {
                double want = length[all - 1] * j / Crest;
                while (at < all - 1 && length[at] < want) at++;
                LipX[j] = x[at];
                LipY[j] = y[at] / Over;
                BodyX[j] = Toe * Math.Pow(j / (double)Crest, 0.9);
                BodyY[j] = Surge.Body(BodyX[j]);
            }
            for (int r = Crest; r < Rows; r++) Back[r - Crest] = Math.Pow((r - Crest) / (double)(Rows - 1 - Crest), 1.6);
            for (int r = 0; r <= Crest; r++) Rise[r] = SurgeMap.Smooth(0.15, 0.9, r / (double)Crest);
            for (int r = Crest; r < Rows; r++) Sink[r - Crest] = 1 - SurgeMap.Smooth(Crest, Solid, r);
            for (int r = 0; r < Rolls; r++) Roll[r] = Math.Sin(Math.PI * r / Rolls);
            TipRow = (int)(length[Tip * each] / length[all - 1] * Crest);
        }

        private static double Spline(double[] p, int i, double t)
        {
            double a = p[i > 0 ? i - 1 : 0], b = p[i], c = p[i + 1], d = p[i + 2 < p.Length ? i + 2 : p.Length - 1];
            double t2 = t * t, t3 = t2 * t;
            return 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t2 + (3 * b - a - 3 * c + d) * t3);
        }

        /// <summary>Fills the strip for one eye. <paramref name="t"/> is the sea's time.</summary>
        internal static void Fill(WaveStrip strip, SeaShape sea, double cx, double cz, double t, in WaveLook look)
        {
            var now = look.Surge;
            strip.Count = 0;
            strip.CentreX = cx;
            strip.CentreZ = cz;
            if (now == null || !(now.Left > 0)) return;
            var surge = now.Surge;
            double at = now.At(t), left = now.Left, level = look.Level, show = SurgeMap.Smooth(0, 0.1, left);
            var line = strip.Line;
            SurgeLine.Trace(surge, at, look.Eye, line);
            int count = line.Count;
            double dim = 1 - 0.75 * look.Night;
            double off96 = Math.Floor(surge.Along(cx, cz) / 96), off24 = Math.Floor(surge.Along(cx, cz) / 24);
            var fog = look.Fog;
            double eyeY = look.Eye.Y + level;
            float[] p = strip.Positions;
            byte[] colours = strip.Colours;
            var arc = strip.Arc;
            double[] peak = strip.Peak;
            Array.Clear(strip.Worn, 0, WaveStrip.Layers);
            for (int c = 0; c < count; c++)
            {
                double tx = line.X[c], tz = line.Z[c], nx = line.Nx[c], nz = line.Nz[c];
                surge.Sized(tx, tz, level, out _, out _, out double first, out _, out _);
                // The base, height and width are the column's, read where the crest is.
                surge.Sized(tx + nx * Toe * first, tz + nz * Toe * first, level, out strip.Base[c], out strip.High[c], out strip.Wide[c],
                            out strip.Sc[c], out strip.Land[c]);
                peak[c] = strip.Base[c] + strip.High[c];
            }
            // Evened along the line for the outline's own crest, the one far from everyone.
            for (int pass = 0; pass < 2; pass++) SurgeLine.Even(line, peak, 110);
            for (int c = 0; c < count; c++)
            {
                double tx = line.X[c], tz = line.Z[c], nx = line.Nx[c], nz = line.Nz[c], u = line.U[c];
                double ground = strip.Base[c], high = strip.High[c], wide = strip.Wide[c], sc = strip.Sc[c], land = strip.Land[c];
                double cell = WaveGrid.CellAt(Math.Max(Math.Abs(tx - cx), Math.Abs(tz - cz)));
                double end = Past * wide + 3 * cell + 17, crest = Toe * wide;
                double step = line.Step[c], small = 1 - SurgeMap.Smooth(0.35, 0.6, sc);
                double fold = WaveLife.Fold(u, at, small);
                double nearest = double.MaxValue;
                for (int i = 0; i < look.PeopleCount; i++)
                {
                    double px = look.People[i].X - tx, pz = look.People[i].Z - tz;
                    nearest = Math.Min(nearest, px * px + pz * pz);
                }
                double real = ground + high, own = 1 - SurgeMap.Smooth(FarFrom, FarFull, Math.Sqrt(nearest));
                // Far from everyone the strip is the outline itself, without the ground's and the times' unevenness.
                high = real + (peak[c] - real) * (1 - own) - ground;
                double free = SurgeMap.Smooth(25, 60, Math.Sqrt(nearest) / sc) * left, lip = fold * free * Mix(1, 0.5, land);
                // The body itself moves only where nobody floats on it.
                double loose = SurgeMap.Smooth(45, 150, Math.Sqrt(nearest) / sc) * left, heave = loose > 0 ? high * loose * WaveLife.Heave(u, at, step) : 0,
                       churn = loose > 0 && step < 11 ? 3.4 * sc * loose * WaveLife.Churn(u, at, step) : 0;
                // Where the lip came down a moment ago the foot's foam jumps.
                double hit = free <= 0 || step > 20 ? 0 : Clamp01(WaveLife.Fold(u, at - 1.5, small) - WaveLife.Fold(u, at - 0.3, small));
                strip.Free[c] = free;
                strip.Hit[c] = hit;
                strip.Lip[c] = lip;
                strip.High[c] = high;
                strip.End[c] = end;
                strip.Fore[c] = -(Ahead[0] * cell + 2);
                strip.Firm[c] = crest + (end - crest) * Back[Solid - Crest];
                double foot = level + left * (ground - level), tall = left * high;
                double side = 0.86 + 0.28 * WaveLife.Noise(u / 26, at / 9, 407);

                for (int j = 0; j < Stride; j++)
                {
                    int r = j - Apron, k = c * Stride + j;
                    double d = r < 0 ? -(Ahead[j] * cell + 2)
                             : r <= Crest ? BodyX[r] * wide
                             : crest + (end - crest) * Back[r - Crest];
                    double x = tx + nx * d, z = tz + nz * d;
                    double y = level, calm = 0;
                    // Where the lip is all the way out it says where the point is: no need to ask the surge.
                    bool asks = own > 0 && !(lip >= 1 && r >= 0 && r <= Crest);
                    if (asks)
                    {
                        surge.Read(x, z, at, level, out y, out _, out _, out _, out calm);
                        y = level + left * (y - level);
                    }
                    if (own < 1)
                    {
                        double q = d / wide;
                        double ideal = r <= 0 ? level : level + left * ((r <= Crest ? ground + high * BodyY[r] : surge.Top + (ground + high - surge.Top) * (1 - SurgeMap.Smooth(Toe, Surge.Tail, q))) - level);
                        y = ideal + (y - ideal) * own;
                    }
                    if (asks && calm * sea.Height > 0.05) y += Storm(sea, x, z, t, y, 1 - now.Hush * (1 - calm));
                    if (own > 0 && r > Solid - 2) y += Lift * left * SurgeMap.Smooth(Solid - 2, Solid + 1, r);
                    if (r >= 0 && r <= Crest && lip > 0)
                    {
                        x += (tx + nx * LipX[r] * wide - x) * lip;
                        z += (tz + nz * LipX[r] * wide - z) * lip;
                        y += (level + left * (ground + high * LipY[r] - level) - y) * lip;
                    }
                    if (heave != 0 && r > 0 && r < Solid) y += heave * (r <= Crest ? Rise[r] : Sink[r - Crest]);
                    if (churn != 0 && r > 0 && r < Rolls) y += churn * (1 + hit) * Roll[r];
                    double away = Math.Sqrt((x - look.Eye.X) * (x - look.Eye.X) + (z - look.Eye.Z) * (z - look.Eye.Z));
                    if (look.Dry > 0)
                    {
                        double most = level + WaveGrid.Lowered(look.Eye.Y, away);
                        if (y > most) y += (most - y) * look.Dry;
                    }
                    p[k * 3] = (float)(x - cx);
                    p[k * 3 + 1] = (float)y;
                    p[k * 3 + 2] = (float)(z - cz);

                    double h = tall > 1e-3 ? Clamp01((y - foot) / tall) : 0, red, green, blue;
                    if (h < 0.45)
                    {
                        double s = h / 0.45;
                        red = Mix(11, 20, s);
                        green = Mix(44, 80, s);
                        blue = Mix(82, 128, s);
                    }
                    else
                    {
                        double s = SurgeMap.Smooth(0.45, 0.95, h);
                        red = Mix(20, 58, s);
                        green = Mix(80, 152, s);
                        blue = Mix(128, 176, s);
                    }
                    double shade = side;
                    if (r >= 0 && r <= TipRow && LipY[r] > 0.6 && LipX[r] < 38) shade *= 1 - 0.42 * lip;
                    double behind = d - crest;
                    if (behind > 0)
                    {
                        double b = SurgeMap.Smooth(5, 45, behind / sc);
                        red = Mix(red, 21, b);
                        green = Mix(green, 66, b);
                        blue = Mix(blue, 112, b);
                        shade = Mix(shade, 1, b);
                    }
                    red *= shade * dim / 255;
                    green *= shade * dim / 255;
                    blue *= shade * dim / 255;
                    // Until the foam's pictures are there the crest is just white.
                    if (look.Bare && r >= Crest - 3 && r <= Crest + 3) red = green = blue = dim;
                    double up = eyeY - y, shows = fog.Factor(Math.Sqrt(away * away + up * up));
                    strip.Shows[j] = shows;
                    colours[k * 4] = Byte(Mix(fog.R, red, shows));
                    colours[k * 4 + 1] = Byte(Mix(fog.G, green, shows));
                    colours[k * 4 + 2] = Byte(Mix(fog.B, blue, shows));
                    double alpha = r < 0 ? j == 0 ? 0 : 1 : r <= Crest ? 1 : Math.Min(1, 3 * (1 - (r - Crest) / (double)(Rows - 1 - Crest)));
                    colours[k * 4 + 3] = Byte(alpha * show);
                }
                Foam(strip, c, u, at, step, off96, off24, sc, land, lip, hit);
            }
            strip.Count = count;
            strip.Cover.Lay(strip, cx, cz);
        }

        // The foam layers' picture places and opacity on a column's points. Every sheet of foam moves only one way in its life,
        // as the water does: up the face and out of the foot, down from the crest. It then starts again with other foam.
        private static void Foam(WaveStrip strip, int c, double u, double t, double step, double off96, double off24, double sc,
                                 double land, double lip, double hit)
        {
            float[] p = strip.Positions;
            var arc = strip.Arc;
            int from = c * Stride + Apron;
            arc[0] = 0;
            for (int r = 1; r < Rows; r++)
            {
                int k = (from + r) * 3, b = k - 3;
                double dx = p[k] - p[b], dy = p[k + 1] - p[b + 1], dz = p[k + 2] - p[b + 2];
                arc[r] = arc[r - 1] + Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }
            double top = arc[Crest], tip = arc[TipRow], down = 14 * sc;
            // On land, where the lip is weak, the cap reaches far down the face.
            double white = SurgeMap.Smooth(0.3, 0.7, land) * (1 - SurgeMap.Smooth(0.1, 0.5, lip));
            down += (0.75 * tip - down) * white;
            double large = SurgeMap.Smooth(0.35, 0.6, sc), late = WaveLife.Late(u, step);
            // The cap's picture is 59 m: 14 under the lip's tip, 35 from there to the crest, the rest behind.
            double[] capAt = strip.CapAt;
            for (int r = 0; r < Rows; r++)
                capAt[r] = arc[r] < tip ? 14 * (arc[r] - tip + down) / down : arc[r] < top ? 14 + 35 * (arc[r] - tip) / (top - tip) : 49 + (arc[r] - top) / sc;
            for (int size = 0; size < 2; size++)
            {
                double share = size == 0 ? large : 1 - large;
                if (!(share > 0))
                {
                    for (int which = 0; which < 2; which++)
                        for (int first = WaveStrip.StreaksBig; first < WaveStrip.Layers; first += 4)
                        {
                            int q = first + 2 * size + which, rows = WaveStrip.LayerRows[q];
                            Array.Clear(strip.Alpha[q], c * rows, rows);
                        }
                    continue;
                }
                double along = size == 0 ? u / 96 - off96 : u / 24 - off24;
                for (int which = 0; which < 2; which++)
                {
                    var streaks = WaveLife.Turn(t, WaveLife.StreaksLast[size], which, 1.7 * late, 411);
                    var foot = WaveLife.Turn(t, WaveLife.FootLasts[size], which, 1.3 * late, 412);
                    var cap = WaveLife.Turn(t, WaveLife.CapLasts[size], which, late, 413);
                    // Drawn up out of the toe.
                    double tall = 26 * sc * (1 + land) * (0.6 + 0.9 * foot.Part) * (1 + 0.5 * hit);
                    // Metres of the picture the cap has come down: slowly at first, then falling, in some places farther. The white
                    // front of a street rolls less, or it would flash as its sheets take turns.
                    double fall = -7 * (1 - 0.8 * white) + 19 * (1 - 0.5 * white) * Math.Pow(cap.Part, 1.35) * (0.55 + 0.9 * WaveLife.Noise(u / (size == 0 ? 26 : 7), cap.Turn, 414));
                    double rise = 0.75 * streaks.Part, spot = u / (size == 0 ? 8 : 2.5);
                    float us = (float)(along + streaks.Shift), uf = (float)(along + foot.Shift), uc = (float)(along + cap.Shift);
                    Sheet(strip, WaveStrip.CapBig + 2 * size + which, c, uc, cap, share, spot, 421 + which, 0, fall);
                    Sheet(strip, WaveStrip.FootBig + 2 * size + which, c, uf, foot, share, spot, 423 + which, 1 / tall, 0);
                    Sheet(strip, WaveStrip.StreaksBig + 2 * size + which, c, us, streaks, 0.6 * share, spot, 0, 1 / (50 * sc), rise);
                }
            }
        }

        // One sheet of foam on one column: a cap's by the cap's metres and how far it has come down, the others' by their picture's
        // share of a metre of the outline, the streaks' from the crest down.
        private static void Sheet(WaveStrip strip, int layer, int c, float u, in WaveLife.Sheet sheet, double share, double spot, int seed,
                                  double by, double on)
        {
            int rows = WaveStrip.LayerRows[layer], at = c * rows, first = (c * Stride + Apron) * 4 + 3;
            byte[] alpha = strip.Alpha[layer];
            double shows = sheet.Shows * share;
            if (seed == 0) shows *= 1 - sheet.Gone;
            if (!(shows > 0) || sheet.Gone >= 1)
            {
                Array.Clear(alpha, at, rows);
                return;
            }
            strip.Worn[layer] = true;
            float[] uv = strip.Uv[layer];
            double[] arc = strip.Arc, cap = strip.CapAt, seen = strip.Shows;
            byte[] colours = strip.Colours;
            bool goes = seed != 0 && sheet.Gone > 0;
            double top = arc[Crest];
            for (int r = 0; r < rows; r++, at++)
            {
                double v;
                if (by == 0) v = (cap[r] + (cap[r] < 14 ? on : cap[r] < 59 ? on * (59 - cap[r]) / 45 : 0)) / 59;
                else if (seed != 0) v = arc[r] * by;
                else v = (top - arc[r]) * by + on;
                uv[at * 2] = u;
                uv[at * 2 + 1] = (float)v;
                // Nothing of the cap's and the foot's pictures is outside them.
                double a = seed != 0 && (v < 0 || v > 1.3) || seed == 0 && (r == 0 || r == Crest) ? 0 : shows * seen[Apron + r] * colours[first + r * 4] / 255;
                if (goes && a > 0) a *= WaveLife.Left(sheet, spot, r * 0.45, seed);
                alpha[at] = Byte(a);
            }
        }

        // The storm's own waves on a point, as the sea has them.
        private static double Storm(SeaShape sea, double x, double z, double t, double level, double calm)
        {
            if (calm <= 0 || sea.Height <= 0) return 0;
            SeaDepth.Shore(x, z, level, out var place);
            sea.At(x, z, t, place, null, out var p);
            return p.Y * calm;
        }

        private static double Mix(double from, double to, double by) => from + (to - from) * by;

        private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        private static byte Byte(double v) => (byte)(Clamp01(v) * 255 + 0.5);
    }
}
