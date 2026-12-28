using System;

namespace Disasters.Weather
{
    /// <summary>Where a surge's front runs at one moment, as columns a strip mesh stands on, and the arrays the tracing needs:
    /// made once, so a fill allocates nothing.</summary>
    internal sealed class FrontLine
    {
        internal const int Columns = 256;
        /// <summary>By column: its toe, the way back from the front (length 1), how far along the front it is and the metres to
        /// the next one.</summary>
        internal readonly double[] X = new double[Columns], Z = new double[Columns], Nx = new double[Columns],
            Nz = new double[Columns], U = new double[Columns], Step = new double[Columns];
        /// <summary>No surface between this column and the next.</summary>
        internal readonly bool[] Break = new bool[Columns];
        internal readonly double[] Evened = new double[Columns];
        internal int Count;

        // The crossing points of the map's edges and the two each joins; by edge, its point's number and one.
        internal const int MostPoints = 16384;
        internal readonly int[] At = new int[2 * SurgeGround.Count];
        internal readonly int[] Key = new int[MostPoints], One = new int[MostPoints], Two = new int[MostPoints];
        internal readonly double[] Px = new double[MostPoints], Pz = new double[MostPoints];
        internal readonly bool[] Seen = new bool[MostPoints];
        // A chain as it is put together, and the runs of it near enough to the eye, one after another.
        internal readonly double[] ChainX = new double[MostPoints + 4], ChainZ = new double[MostPoints + 4];
        internal readonly double[] RunX = new double[MostPoints + 4], RunZ = new double[MostPoints + 4];
        internal const int MostRuns = 128;
        internal readonly int[] RunEnd = new int[MostRuns];
        internal int Runs, Kept;
    }

    /// <summary>Traces a surge's front line: the line of the map's arrival times that is now. No Unity.</summary>
    internal static class SurgeLine
    {
        /// <summary>No front farther than this from the eye gets columns; one off the map is carried on straight this far.
        /// </summary>
        internal const double Near = 1900, On = 2600;
        private const int Short = 12, BorderSquares = 5, Fit = 250, Inward = 10;
        private const double Finest = 2, Widest = 40, PerMetre = 22;

        internal static void Trace(Surge surge, double t, V3 eye, FrontLine into)
        {
            into.Count = 0;
            into.Runs = 0;
            into.Kept = 0;
            double clock = t - Surge.Lead;
            var map = surge.Map;
            int points = March(map, (float)clock, into);
            Array.Clear(into.Seen, 0, points);
            bool any = false;
            // The open chains from their ends first, then the closed ones.
            for (int closed = 0; closed < 2; closed++)
                for (int start = 0; start < points; start++)
                {
                    if (into.Seen[start] || closed == 0 && into.Two[start] >= 0) continue;
                    int length = Walk(start, into);
                    if (length - 1 < Short) continue;
                    any = true;
                    if (closed == 0) length = Extend(surge, eye, length, into);
                    Clip(eye, length, into);
                }
            for (int i = 0; i < points; i++) into.At[into.Key[i]] = 0;
            // Before the front has entered the map: the straight front.
            if (!any && clock * map.Open < 78)
            {
                double w = -SurgeGround.Edge * (Math.Abs(map.Dx) + Math.Abs(map.Dz)) + clock * map.Open;
                double along = surge.Along(eye.X, eye.Z);
                for (int n = 0; n < 2; n++)
                {
                    double u = along + (n == 0 ? -On : On);
                    into.ChainX[n] = map.Dx * w + surge.Ax * u;
                    into.ChainZ[n] = map.Dz * w + surge.Az * u;
                }
                Clip(eye, 2, into);
            }
            Lay(surge, eye, into);
        }

        // The crossing points of the time's line over the map's squares, linked square by square; how many there are.
        private static int March(SurgeMap map, float clock, FrontLine f)
        {
            const int side = SurgeGround.Side;
            var time = map.Time;
            int count = 0;
            for (int bx = 0; bx < SurgeMap.Blocks; bx++)
                for (int bz = 0; bz < SurgeMap.Blocks; bz++)
                {
                    int b = bx * SurgeMap.Blocks + bz;
                    if (!(map.BlockLeast[b] < clock && map.BlockMost[b] >= clock)) continue;
                    for (int i = bx * SurgeMap.Block; i < (bx + 1) * SurgeMap.Block; i++)
                        for (int j = bz * SurgeMap.Block; j < (bz + 1) * SurgeMap.Block; j++)
                        {
                            int k = i * side + j;
                            float a = time[k], bb = time[k + side], c = time[k + 1], d = time[k + side + 1];
                            if (a > 1e8f || bb > 1e8f || c > 1e8f || d > 1e8f) continue;
                            bool ina = a < clock, inb = bb < clock, inc = c < clock, ind = d < clock;
                            if (ina == inb && ina == inc && ina == ind) continue;
                            if (count + 4 >= FrontLine.MostPoints) return count;
                            // Bottom, top, left, right: the edges a to b, c to d, a to c and b to d.
                            int bottom = ina != inb ? Point(f, ref count, 2 * k, i, j, a, bb, clock, true) : -1;
                            int top = inc != ind ? Point(f, ref count, 2 * (k + 1), i, j + 1, c, d, clock, true) : -1;
                            int left = ina != inc ? Point(f, ref count, 2 * k + 1, i, j, a, c, clock, false) : -1;
                            int right = inb != ind ? Point(f, ref count, 2 * (k + side) + 1, i + 1, j, bb, d, clock, false) : -1;
                            if (bottom >= 0 && top >= 0 && left >= 0 && right >= 0)
                            {
                                // A saddle: the mean of the four says which corners are joined.
                                if ((a + bb + c + d) / 4 < clock == ina)
                                {
                                    Link(f, bottom, right);
                                    Link(f, left, top);
                                }
                                else
                                {
                                    Link(f, bottom, left);
                                    Link(f, right, top);
                                }
                                continue;
                            }
                            int first = bottom >= 0 ? bottom : top >= 0 ? top : left;
                            int second = right >= 0 && right != first ? right : left >= 0 && left != first ? left : top;
                            Link(f, first, second);
                        }
                }
            return count;
        }

        private static int Point(FrontLine f, ref int count, int key, int i, int j, float from, float to, float clock, bool alongX)
        {
            int at = f.At[key] - 1;
            if (at >= 0) return at;
            at = count++;
            f.At[key] = at + 1;
            f.Key[at] = key;
            f.One[at] = f.Two[at] = -1;
            double part = (clock - from) / (to - from);
            f.Px[at] = -SurgeGround.Edge + SurgeGround.Cell * (i + (alongX ? part : 0));
            f.Pz[at] = -SurgeGround.Edge + SurgeGround.Cell * (j + (alongX ? 0 : part));
            return at;
        }

        private static void Link(FrontLine f, int a, int b)
        {
            if (f.One[a] < 0) f.One[a] = b;
            else f.Two[a] = b;
            if (f.One[b] < 0) f.One[b] = a;
            else f.Two[b] = a;
        }

        // The chain from a point on, into Chain; a closed one ends with its first point again.
        private static int Walk(int start, FrontLine f)
        {
            int length = 0, at = start, was = -1;
            while (at >= 0)
            {
                f.ChainX[length] = f.Px[at];
                f.ChainZ[length] = f.Pz[at];
                length++;
                f.Seen[at] = true;
                int next = f.One[at] != was ? f.One[at] : f.Two[at];
                was = at;
                if (next >= 0 && f.Seen[next])
                {
                    if (next == start && length > 2)
                    {
                        f.ChainX[length] = f.Px[start];
                        f.ChainZ[length] = f.Pz[start];
                        length++;
                    }
                    break;
                }
                at = next;
            }
            return length;
        }

        // An end by the map's border goes on straight along the front, away from the map.
        private static int Extend(Surge surge, V3 eye, int length, FrontLine f)
        {
            double rim = SurgeGround.Edge - BorderSquares * SurgeGround.Cell;
            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : length - 1;
                double x = f.ChainX[i], z = f.ChainZ[i];
                if (Math.Abs(x) < rim && Math.Abs(z) < rim) continue;
                // The way the chain was going as it reached the border.
                int back = end == 0 ? Math.Min(Inward, length - 1) : Math.Max(length - 1 - Inward, 0);
                double sign = (x - f.ChainX[back]) * surge.Ax + (z - f.ChainZ[back]) * surge.Az >= 0 ? 1 : -1,
                       dx = sign * surge.Ax, dz = sign * surge.Az;
                double rx = x - eye.X, rz = z - eye.Z, b = rx * dx + rz * dz, c = rx * rx + rz * rz - On * On;
                if (c >= 0) continue;
                double far = -b + Math.Sqrt(b * b - c);
                if (end == 0)
                {
                    Array.Copy(f.ChainX, 0, f.ChainX, 1, length);
                    Array.Copy(f.ChainZ, 0, f.ChainZ, 1, length);
                    f.ChainX[0] = x + far * dx;
                    f.ChainZ[0] = z + far * dz;
                }
                else
                {
                    f.ChainX[length] = x + far * dx;
                    f.ChainZ[length] = z + far * dz;
                }
                length++;
            }
            return length;
        }

        // What of a chain is near enough to the eye, as runs.
        private static void Clip(V3 eye, int length, FrontLine f)
        {
            bool open = false;
            for (int i = 0; i + 1 < length; i++)
            {
                double x = f.ChainX[i] - eye.X, z = f.ChainZ[i] - eye.Z, dx = f.ChainX[i + 1] - f.ChainX[i], dz = f.ChainZ[i + 1] - f.ChainZ[i];
                double a = dx * dx + dz * dz, b = x * dx + z * dz, c = x * x + z * z - Near * Near;
                if (a < 1e-12) continue;
                double disc = b * b - a * c;
                double from = 1, to = 0;
                if (disc > 0)
                {
                    double root = Math.Sqrt(disc);
                    from = Math.Max(0, (-b - root) / a);
                    to = Math.Min(1, (-b + root) / a);
                }
                if (!(from < to))
                {
                    if (open) Close(f);
                    open = false;
                    continue;
                }
                if (from > 0 && open)
                {
                    Close(f);
                    open = false;
                }
                if (!open)
                {
                    if (f.Runs >= FrontLine.MostRuns || f.Kept + 2 >= f.RunX.Length) return;
                    open = true;
                    f.RunX[f.Kept] = f.ChainX[i] + from * dx;
                    f.RunZ[f.Kept++] = f.ChainZ[i] + from * dz;
                }
                if (f.Kept >= f.RunX.Length) break;
                f.RunX[f.Kept] = f.ChainX[i] + to * dx;
                f.RunZ[f.Kept++] = f.ChainZ[i] + to * dz;
                if (to < 1)
                {
                    Close(f);
                    open = false;
                }
            }
            if (open) Close(f);
        }

        private static void Close(FrontLine f) => f.RunEnd[f.Runs++] = f.Kept;

        // Columns along the runs, closer near the eye, one at each end; spread wider until they fit.
        private static void Lay(Surge surge, V3 eye, FrontLine f)
        {
            double scale = 1;
            int total = Columns(eye, scale, f, false);
            for (int again = 0; total > FrontLine.Columns && again < 8; again++)
            {
                scale *= total / (double)Fit;
                total = Columns(eye, scale, f, false);
            }
            f.Count = Columns(eye, scale, f, true);
            Back(surge, f);
        }

        private static int Columns(V3 eye, double scale, FrontLine f, bool write)
        {
            int count = 0, from = 0;
            for (int run = 0; run < f.Runs; run++)
            {
                int to = f.RunEnd[run], segment = from;
                double x = f.RunX[from], z = f.RunZ[from];
                while (true)
                {
                    double away = Math.Sqrt((x - eye.X) * (x - eye.X) + (z - eye.Z) * (z - eye.Z));
                    double step = Math.Max(Finest, Math.Min(Widest, away / PerMetre)) * scale;
                    bool last = segment + 1 >= to;
                    if (write && count < FrontLine.Columns)
                    {
                        f.X[count] = x;
                        f.Z[count] = z;
                        f.Step[count] = step;
                        f.Break[count] = last;
                    }
                    count++;
                    if (last) break;
                    double left = step;
                    while (segment + 1 < to)
                    {
                        double dx = f.RunX[segment + 1] - x, dz = f.RunZ[segment + 1] - z, length = Math.Sqrt(dx * dx + dz * dz);
                        if (length > left)
                        {
                            x += dx * left / length;
                            z += dz * left / length;
                            break;
                        }
                        left -= length;
                        x = f.RunX[segment + 1];
                        z = f.RunZ[segment + 1];
                        segment++;
                    }
                }
                from = to;
            }
            return write ? Math.Min(count, FrontLine.Columns) : count;
        }

        internal const double Window = 70;

        // The ways back as a mean over the columns within the window along the line, so that the strip's columns, up to 100 m
        // long, don't cross where the front bends.
        private static void Even(FrontLine f)
        {
            Even(f, f.Nx, Window);
            Even(f, f.Nz, Window);
            for (int i = 0; i < f.Count; i++)
            {
                double length = Math.Sqrt(f.Nx[i] * f.Nx[i] + f.Nz[i] * f.Nz[i]);
                if (!(length > 1e-6)) continue;
                f.Nx[i] /= length;
                f.Nz[i] /= length;
            }
        }

        /// <summary>A value of each column as its mean over the columns within so many metres along the line, nearer ones more.</summary>
        internal static void Even(FrontLine f, double[] of, double within)
        {
            for (int i = 0; i < f.Count; i++)
            {
                double own = 0.5 * ((i > 0 && !f.Break[i - 1] ? f.Step[i - 1] : 0) + (f.Break[i] ? 0 : f.Step[i])), sum = of[i] * own, all = own, gone = 0;
                for (int j = i; j > 0 && !f.Break[j - 1] && (gone += f.Step[j - 1]) < within; j--)
                {
                    double by = (1 - gone / within) * f.Step[j - 1];
                    sum += by * of[j - 1];
                    all += by;
                }
                gone = 0;
                for (int j = i; j + 1 < f.Count && !f.Break[j] && (gone += f.Step[j]) < within; j++)
                {
                    double by = (1 - gone / within) * f.Step[j];
                    sum += by * of[j + 1];
                    all += by;
                }
                f.Evened[i] = all > 0 ? sum / all : of[i];
            }
            Array.Copy(f.Evened, of, f.Count);
        }

        // The way back from the front at each column, evened with its neighbours', and how far along it is.
        private static void Back(Surge surge, FrontLine f)
        {
            for (int i = 0; i < f.Count; i++)
            {
                surge.Way(f.X[i], f.Z[i], out double dx, out double dz);
                f.Nx[i] = -dx;
                f.Nz[i] = -dz;
                f.U[i] = surge.Along(f.X[i], f.Z[i]);
            }
            for (int pass = 0; pass < 2; pass++) Even(f);
            double wasX = 0, wasZ = 0;
            bool start = true;
            for (int i = 0; i < f.Count; i++)
            {
                double x = f.Nx[i], z = f.Nz[i], sx = x, sz = z;
                if (!start)
                {
                    sx += wasX;
                    sz += wasZ;
                }
                if (!f.Break[i] && i + 1 < f.Count)
                {
                    sx += f.Nx[i + 1];
                    sz += f.Nz[i + 1];
                }
                double length = Math.Sqrt(sx * sx + sz * sz);
                wasX = x;
                wasZ = z;
                start = f.Break[i];
                if (length > 1e-6)
                {
                    f.Nx[i] = sx / length;
                    f.Nz[i] = sz / length;
                }
            }
        }
    }
}
