using System;

namespace Disasters.Goo
{
    /// <summary>The cover's merge (plan-goo-13): each piece is a metaball in its own plane; a tile sums their falloffs on a
    /// grid and cuts the outline of the sum at 1 by marching squares, one welded sheet a tile. A node keeps two layers at
    /// most (ground, and a roof or bridge over it). The joining rule is the shader's: u = 1 - d / k, sum of u^2 = 1.
    /// No Unity types; nothing is allocated after the tables.</summary>
    internal static class MergeRules
    {
        /// <summary>The two look numbers: a piece reaches k = min(JoinBy R, JoinMost) metres out for others.</summary>
        internal static double JoinBy = 0.6, JoinMost = 1.8;
        /// <summary>The light band inside the outline, in parts of the field over 1.</summary>
        internal static double BandBy = 0.45;
        /// <summary>The field over the outline at which the dome is at its full height.</summary>
        internal static double DomeBy = 0.6;
        /// <summary>The pieces' lobed outline; false for a test's round ones.</summary>
        internal static bool Lobed = true;

        private const double UMost = 1.6, Gap = 0.6, OnePlane = 0.7, EdgeHigh = 0.02, Sunk = 0.04;

        private const int FineCells = 32, CoarseCells = 16, MostSide = FineCells + 3, MostNodes = MostSide * MostSide;
        internal const int MostVertices = 2 * 35 * 35 + 2 * 2 * 34 * 35, MostIndices = 2 * 34 * 34 * 12;
        /// <summary>Vertices and indices one cell's cut can add.</summary>
        private const int CellVertices = 8, CellIndices = 12;

        /// <summary>Samples of a third layer, left out, and tiles cut short; for the log.</summary>
        internal static int Dropped, Overruns;

        private const int MostHeld = BlobRules.MostPieces + BlobRules.MostBeside;

        // The held pieces, in the order they are summed in.
        private static readonly BlobRules.Piece[] Held = new BlobRules.Piece[MostHeld];
        private static readonly double[] Radius = new double[MostHeld], High = new double[MostHeld];
        private static readonly int[] Order = new int[MostHeld];

        // By node and layer, at 2 * node + layer: what is summed there. Samples is 0 where the layer is not there.
        private struct Sum
        {
            internal int Samples;
            internal double F, Best, MeanY, FirstX, FirstY, FirstZ, Y, High, Lift, X, Up, Z, BestY, BestHigh, BestLift, BestX, BestUp, BestZ;
        }

        private const int Kept = 2 * MostNodes;
        private static readonly Sum[] Sums = new Sum[Kept];
        // What the cut reads.
        private static readonly double[] V = new double[Kept], Low = new double[Kept], Thick = new double[Kept], Deep = new double[Kept],
            Mx = new double[Kept], My = new double[Kept], Mz = new double[Kept];

        private static readonly int[] CornerAt = new int[Kept], CrossAt = new int[MostNodes * 2 * 9];

        // A cell's corners, round: (0,0), (0,1), (1,1), (1,0).
        private static readonly int[] RoundI = { 0, 0, 1, 1 }, RoundJ = { 0, 1, 1, 0 };
        private static readonly int[] At = new int[4], Layer = new int[4], Polygon = new int[8];
        private static readonly bool[] Used = new bool[8], Inside = new bool[4];
        private static readonly double[] Value = new double[4];

        // The emit at hand.
        private static int _side, _cells, _vertices, _indices;
        private static double _cell;
        private static float[] _points, _normals, _uv;

        private static double Bit(uint bits, int k) => CoverRules.Hash(bits, k, 17) / 4294967296.0;

        /// <summary>The shown pieces and those <see cref="BlobRules.Beside"/> took, as one sheet over the tile's square from
        /// (<paramref name="ox"/>, <paramref name="oz"/>; heights as in the world), into the caller's arrays of
        /// <see cref="MostVertices"/> and <see cref="MostIndices"/>. Half-metre cells, one-metre ones when coarse.
        /// <paramref name="left"/> may be null.</summary>
        internal static void Emit(BlobRules.Piece[] pieces, int count, CoverRules rules, double level, byte[] left, bool coarse,
                                  double ox, double oz, float[] points, float[] normals, float[] uv, int[] triangles,
                                  out int vertices, out int indices)
        {
            _cells = coarse ? CoarseCells : FineCells;
            _cell = 16.0 / _cells;
            _side = _cells + 3;
            _points = points;
            _normals = normals;
            _uv = uv;
            _vertices = _indices = 0;

            int held = 0;
            for (int i = 0; i < count && held < MostHeld; i++)
            {
                ref readonly var p = ref pieces[i];
                double scale = BlobRules.Shown(p, rules, level) ? BlobRules.Scale(p, level, left) : 0;
                if (scale > 0) Hold(ref held, p, p.R * scale, BlobRules.Height(p, left), ox, oz);
            }
            int others = BlobRules.TakeBeside();
            for (int i = 0; i < others && held < MostHeld; i++)
                Hold(ref held, BlobRules.Others[i], BlobRules.OtherRadius[i], BlobRules.Height(BlobRules.Others[i], null), ox, oz);
            vertices = indices = 0;
            if (held == 0) return;
            Sort(held);

            int nodes = _side * _side;
            for (int i = 0; i < 2 * nodes; i++) Sums[i].Samples = 0;
            for (int i = 0; i < held; i++) Sample(Order[i], ox, oz);
            for (int i = 0; i < 2 * nodes; i++)
                if (Sums[i].Samples > 0) Settle(i);

            for (int i = 0; i < 2 * nodes; i++) CornerAt[i] = -1;
            for (int i = 0; i < 18 * nodes; i++) CrossAt[i] = -1;
            bool over = false;
            for (int j = 0; j < _cells && !over; j++)
                for (int i = 0; i < _cells && !over; i++)
                    over = !Cell(i, j, triangles);
            if (over) Overruns++;
            vertices = _vertices;
            indices = _indices;
        }

        // Only a piece that can reach the grid.
        private static void Hold(ref int held, in BlobRules.Piece p, double radius, double thick, double ox, double oz)
        {
            double past = radius + Math.Min(JoinBy * radius, JoinMost) + 1.5 * _cell;
            if (p.X < ox - past || p.X > ox + 16 + past || p.Z < oz - past || p.Z > oz + 16 + past) return;
            Held[held] = p;
            Radius[held] = radius;
            High[held] = thick + p.Lift;
            Order[held] = held;
            held++;
        }

        private static bool Before(int a, int b)
        {
            ref readonly var p = ref Held[a];
            ref readonly var q = ref Held[b];
            if (p.Y != q.Y) return p.Y < q.Y;
            if (p.X != q.X) return p.X < q.X;
            if (p.Z != q.Z) return p.Z < q.Z;
            return p.Slot < q.Slot;
        }

        // By (Y, X, Z, Slot): two tiles then sum the same pieces in the same order at a node they share.
        private static void Sort(int held)
        {
            for (int gap = held / 2; gap > 0; gap /= 2)
                for (int i = gap; i < held; i++)
                {
                    int moved = Order[i], j = i;
                    for (; j >= gap && Before(moved, Order[j - gap]); j -= gap) Order[j] = Order[j - gap];
                    Order[j] = moved;
                }
        }

        private static void Sample(int h, double ox, double oz)
        {
            var p = Held[h];
            double radius = Radius[h], k = Math.Min(JoinBy * radius, JoinMost), half = radius + k + _cell, most = radius + k + 1.5 * _cell;
            double nx = p.Nx, ny = p.Ny, nz = p.Nz, thick = High[h];
            BlobRules.Basis(nx, ny, nz, out var ux, out var uy, out var uz, out var vx, out var vy, out var vz);
            double a2 = 0, b2 = 0, a3 = 0, b3 = 0, round = 1;
            if (Lobed)
            {
                double two = 2 * Math.PI * Bit(p.Bits, 101), three = 2 * Math.PI * Bit(p.Bits, 102);
                a2 = 0.07 * Math.Cos(two);
                b2 = 0.07 * Math.Sin(two);
                a3 = 0.04 * Math.Cos(three);
                b3 = 0.04 * Math.Sin(three);
                round = 0.89;
            }
            int j0 = Math.Max(-1, (int)Math.Ceiling((p.Z - half - oz) / _cell)), j1 = Math.Min(_cells + 1, (int)Math.Floor((p.Z + half - oz) / _cell));
            for (int j = j0; j <= j1; j++)
            {
                double dz = oz + j * _cell - p.Z;
                // Of the row, only what can be that near: the way in the plane is no less than the flat one.
                double wide = Math.Min(half, Math.Sqrt(Math.Max(0, most * most - dz * dz)));
                int i0 = Math.Max(-1, (int)Math.Ceiling((p.X - wide - ox) / _cell)), i1 = Math.Min(_cells + 1, (int)Math.Floor((p.X + wide - ox) / _cell));
                for (int i = i0; i <= i1; i++)
                {
                    double dx = ox + i * _cell - p.X, dy = -(nx * dx + nz * dz) / ny;
                    double a = dx * ux + dy * uy + dz * uz, b = dx * vx + dy * vy + dz * vz, away = Math.Sqrt(a * a + b * b);
                    if (away > most) continue;
                    double c = 1, s = 0;
                    if (away >= 1e-6)
                    {
                        c = a / away;
                        s = b / away;
                    }
                    double lobe = round + a2 * (2 * c * c - 1) + b2 * (2 * c * s) + a3 * (4 * c * c * c - 3 * c) + b3 * (3 * s - 4 * s * s * s);
                    double u = Math.Min(UMost, 1 - (away - radius * lobe) / k);
                    Add(2 * ((j + 1) * _side + i + 1), u, p.Y + dy, thick, p.Lift, nx, ny, nz);
                }
            }
        }

        private static void Add(int at, double u, double y, double thick, double lift, double nx, double ny, double nz)
        {
            int layer = at;
            for (; layer < at + 2; layer++)
            {
                ref var there = ref Sums[layer];
                if (there.Samples == 0 || Math.Abs(there.MeanY - y) <= Gap && there.FirstX * nx + there.FirstY * ny + there.FirstZ * nz > OnePlane) break;
            }
            if (layer == at + 2)
            {
                Dropped++;
                return;
            }
            ref var sum = ref Sums[layer];
            if (sum.Samples == 0)
            {
                sum = default;
                sum.Best = double.MinValue;
                sum.MeanY = y;
                sum.FirstX = nx;
                sum.FirstY = ny;
                sum.FirstZ = nz;
            }
            else sum.MeanY += (y - sum.MeanY) / (sum.Samples + 1);
            sum.Samples++;
            if (u > sum.Best)
            {
                sum.Best = u;
                sum.BestY = y;
                sum.BestHigh = thick;
                sum.BestLift = lift;
                sum.BestX = nx;
                sum.BestUp = ny;
                sum.BestZ = nz;
            }
            if (u <= 0) return;
            double w = u * u;
            sum.F += w;
            sum.Y += w * y;
            sum.High += w * thick;
            sum.Lift += w * lift;
            sum.X += w * nx;
            sum.Up += w * ny;
            sum.Z += w * nz;
        }

        private static void Settle(int at)
        {
            ref readonly var sum = ref Sums[at];
            double f = sum.F, x, y, z;
            if (f > 0)
            {
                V[at] = Math.Sqrt(f);
                Low[at] = sum.Y / f;
                Thick[at] = sum.High / f;
                Deep[at] = sum.Lift / f;
                x = sum.X;
                y = sum.Up;
                z = sum.Z;
            }
            else
            {
                V[at] = sum.Best;
                Low[at] = sum.BestY;
                Thick[at] = sum.BestHigh;
                Deep[at] = sum.BestLift;
                x = sum.BestX;
                y = sum.BestUp;
                z = sum.BestZ;
            }
            double length = Math.Sqrt(x * x + y * y + z * z);
            Mx[at] = x / length;
            My[at] = y / length;
            Mz[at] = z / length;
        }

        // The layer of a node nearest in height to another's, within reach and facing its way (two sheets that cross stay
        // two); -1 when there is none. taken: a cell's used corners.
        private static int Nearest(int node, int like, bool[] taken, int corner)
        {
            int best = -1;
            double least = Gap + _cell;
            for (int l = 0; l < 2; l++)
            {
                int at = 2 * node + l;
                if (Sums[at].Samples == 0 || taken != null && taken[2 * corner + l]) continue;
                if (Mx[at] * Mx[like] + My[at] * My[like] + Mz[at] * Mz[like] <= OnePlane) continue;
                double off = Math.Abs(Low[at] - Low[like]);
                if (off > least || best >= 0 && off >= least) continue;
                least = off;
                best = l;
            }
            return best;
        }

        // False when there is no room left.
        private static bool Cell(int i, int j, int[] triangles)
        {
            for (int k = 0; k < 4; k++) At[k] = (j + RoundJ[k] + 1) * _side + i + RoundI[k] + 1;
            Array.Clear(Used, 0, Used.Length);
            for (int seed = 0; seed < 8; seed++)
            {
                int corner = seed / 2, own = 2 * At[corner] + seed % 2;
                if (Used[seed] || Sums[own].Samples == 0) continue;
                int in_ = 0;
                for (int k = 0; k < 4; k++)
                {
                    int l = k == corner ? seed % 2 : Nearest(At[k], own, Used, k);
                    Layer[k] = l;
                    if (l >= 0) Used[2 * k + l] = true;
                    Value[k] = l >= 0 ? V[2 * At[k] + l] : 0;
                    Inside[k] = Value[k] >= 1;
                    if (Inside[k]) in_++;
                }
                if (in_ == 0) continue;
                if (_vertices + CellVertices > MostVertices || _indices + CellIndices > MostIndices) return false;
                // Two opposite corners in: the middle says whether they are one piece.
                bool apart = in_ == 2 && Inside[0] == Inside[2] && (Value[0] + Value[1] + Value[2] + Value[3]) / 4 < 1;
                int points = 0;
                for (int k = 0; k < 4; k++)
                {
                    int next = (k + 1) % 4, last = (k + 3) % 4;
                    if (apart)
                    {
                        if (!Inside[k]) continue;
                        int before = Crossing(i, j, k, last);
                        int here = Corner(i + RoundI[k], j + RoundJ[k], 2 * At[k] + Layer[k]);
                        int after = Crossing(i, j, k, next);
                        triangles[_indices++] = before;
                        triangles[_indices++] = here;
                        triangles[_indices++] = after;
                        continue;
                    }
                    if (Inside[k]) Polygon[points++] = Corner(i + RoundI[k], j + RoundJ[k], 2 * At[k] + Layer[k]);
                    if (Inside[k] != Inside[next]) Polygon[points++] = Crossing(i, j, k, next);
                }
                for (int k = 2; k < points; k++)
                {
                    triangles[_indices++] = Polygon[0];
                    triangles[_indices++] = Polygon[k - 1];
                    triangles[_indices++] = Polygon[k];
                }
            }
            return true;
        }

        // Which way the field falls at a node's layer, laid into its plane; zero where it is flat.
        private static void Outward(int i, int j, int at, out double x, out double y, out double z)
        {
            int node = at / 2;
            x = -(Beside(node + 1, at) - Beside(node - 1, at));
            z = -(Beside(node + _side, at) - Beside(node - _side, at));
            double along = x * Mx[at] + z * Mz[at];
            x -= along * Mx[at];
            y = -along * My[at];
            z -= along * Mz[at];
            double length = Math.Sqrt(x * x + y * y + z * z);
            if (length < 1e-9)
            {
                x = y = z = 0;
                return;
            }
            x /= length;
            y /= length;
            z /= length;
        }

        private static double Beside(int node, int at)
        {
            int l = Nearest(node, at, null, 0);
            return l >= 0 ? V[2 * node + l] : 0;
        }

        private static int Corner(int i, int j, int at)
        {
            if (CornerAt[at] >= 0) return CornerAt[at];
            double v = V[at], t = Math.Max(0, Math.Min(1, (v - 1) / DomeBy)), high = Thick[at];
            double top = Low[at] + EdgeHigh + (high - EdgeHigh) * (1 - (1 - t) * (1 - t));
            double u = 1 - Math.Max(0, Math.Min(1, (v - 1) / BandBy));
            Outward(i, j, at, out var x, out var y, out var z);
            return CornerAt[at] = Vertex(i * _cell, top, j * _cell, Mx[at], My[at], Mz[at], x, y, z, u);
        }

        // Where the outline crosses the side of a cell between its corners k and m, always worked out from the lower one.
        private static int Crossing(int i, int j, int k, int m)
        {
            int ai = i + RoundI[k], aj = j + RoundJ[k], bi = i + RoundI[m], bj = j + RoundJ[m], la = Layer[k], lb = Layer[m];
            if (ai > bi || aj > bj)
            {
                (ai, bi) = (bi, ai);
                (aj, bj) = (bj, aj);
                (la, lb) = (lb, la);
                (k, m) = (m, k);
            }
            int key = (2 * At[k] + (aj == bj ? 0 : 1)) * 9 + 3 * (la < 0 ? 2 : la) + (lb < 0 ? 2 : lb);
            if (CrossAt[key] >= 0) return CrossAt[key];
            double va = Value[k], vb = Value[m];
            double t = Math.Max(0.02, Math.Min(0.98, (1 - va) / (vb - va)));
            // A corner with no layer takes the other's height and normal.
            int a = la >= 0 ? 2 * At[k] + la : 2 * At[m] + lb, b = lb >= 0 ? 2 * At[m] + lb : a;
            int gi = la >= 0 ? ai : bi, gj = la >= 0 ? aj : bj;
            Outward(gi, gj, a, out var x, out var y, out var z);
            if (b != a)
            {
                Outward(bi, bj, b, out var x2, out var y2, out var z2);
                x += (x2 - x) * t;
                y += (y2 - y) * t;
                z += (z2 - z) * t;
            }
            double ground = Low[a] + (Low[b] - Low[a]) * t, lift = Deep[a] + (Deep[b] - Deep[a]) * t;
            return CrossAt[key] = Vertex((ai + (bi - ai) * t) * _cell, ground - Sunk - lift, (aj + (bj - aj) * t) * _cell,
                                         Mx[a] + (Mx[b] - Mx[a]) * t, My[a] + (My[b] - My[a]) * t, Mz[a] + (Mz[b] - Mz[a]) * t,
                                         x, y, z, 1);
        }

        // The normal turns from the plane's towards outwards with the light: the numbers of the pieces' rings.
        private static int Vertex(double x, double y, double z, double mx, double my, double mz, double ox, double oy, double oz, double u)
        {
            double flat = 0.96 + (0.35 - 0.96) * u, side = 0.28 + (0.94 - 0.28) * u;
            double nx = mx * flat + ox * side, ny = my * flat + oy * side, nz = mz * flat + oz * side;
            double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            int at = 3 * _vertices;
            _points[at] = (float)x;
            _points[at + 1] = (float)y;
            _points[at + 2] = (float)z;
            _normals[at] = (float)(nx / length);
            _normals[at + 1] = (float)(ny / length);
            _normals[at + 2] = (float)(nz / length);
            _uv[_vertices] = (float)u;
            return _vertices++;
        }
    }
}
