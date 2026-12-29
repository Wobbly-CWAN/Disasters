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
        /// <summary>The middle of a lobed outline, in parts of the radius: at 1 lobed pieces reach as far as round ones.</summary>
        internal static double LobeMid = 1.0;
        /// <summary>The body's form (owner: "specular up close"): every ball is a hummock, and the body is as thick as the
        /// largest of them there, softly: <see cref="DipBy"/> of a piece's thickness where balls meet, <see cref="HumpBy"/> more
        /// on a crown. Fine tiles only; the normal leans <see cref="NormalBy"/> times the top's slope.</summary>
        internal static double DipBy = 0.6, HumpBy = 1.2, NormalBy = 1.5;
        /// <summary>Shade without light green, at every detail: the body a little lighter on the side of a hummock that faces
        /// (<see cref="LightX"/>, <see cref="LightZ"/>) and darker on the other, by so much for a slope of 1 a metre.</summary>
        internal static double[] LeanOf = { 0.6, 0.8, 1.0 };
        internal static double LightX = -0.6, LightZ = 0.8;
        /// <summary>On a slope two pieces are still one sheet when their planes part by this much more a metre, for a slope
        /// of 90 degrees: a hillside's pieces are no two storeys.</summary>
        internal static double SlopeGap = 0.8;
        /// <summary>The body's shade at each vertex of the last cut: 0.5 as it was, less darker, more lighter.</summary>
        internal static readonly float[] Tone = new float[MostVertices];

        /// <summary>Detail by distance: every piece its own ball on half-metre cells; the pieces of a 4 m square as one oval
        /// on 1 m cells; those of an 8 m square (2 m cells cut the outlines into straight sides: offline drawing).</summary>
        internal const int Fine = 0, Middle = 1, Far = 2;
        internal static double[] CellOf = { 0.5, 1, 1 }, BucketOf = { 0, 4, 8 }, LinkOf = { 0, 1, 2 };
        /// <summary>No ball is smaller than this at a detail: far off a dab would fall between the cells and come and go.</summary>
        internal static double[] LeastOf = { 0, 0, 1.2 };
        /// <summary>An oval's axes, in parts of the box round its pieces.</summary>
        internal static double OvalBy = 1.0;
        /// <summary>Pieces given and balls kept since the last reset; for the log.</summary>
        internal static int Given, Balls;

        // Two pieces are one sheet when each one's middle lies this near the other's plane: Gap and GapBy for each metre
        // between them. By pair and not by node, or the sheet tears along a line on rough ground.
        private const double UMost = 1.6, Gap = 0.6, GapBy = 0.1, OnePlane = 0.7, EdgeHigh = 0.02, Sunk = 0.04;

        private const int FineCells = 32, CoarseCells = 16, MostSide = FineCells + 3, MostNodes = MostSide * MostSide;
        internal const int MostVertices = 2 * 35 * 35 + 2 * 2 * 34 * 35, MostIndices = 2 * 34 * 34 * 12;
        /// <summary>Vertices and indices one cell's cut can add.</summary>
        private const int CellVertices = 8, CellIndices = 12;

        /// <summary>Samples of a third layer, left out, and tiles cut short; for the log.</summary>
        internal static int Dropped, Overruns;

        private const int MostHeld = BlobRules.MostPieces * 9;

        // The held pieces, in the order they are summed in.
        private static readonly BlobRules.Piece[] Held = new BlobRules.Piece[MostHeld];
        // An oval's short half axis, its long one in parts of that, and the long one's way in the plane's axes.
        private static readonly double[] Radius = new double[MostHeld], High = new double[MostHeld], Long = new double[MostHeld],
            WayC = new double[MostHeld], WayS = new double[MostHeld];
        // One tile's shown pieces before they are combined, and their groups.
        private const int MostStaged = BlobRules.MostPieces;
        private static readonly int[] Staged = new int[MostStaged], StagedGroup = new int[MostStaged], GroupBucket = new int[MostStaged],
            GroupSeed = new int[MostStaged], GroupCount = new int[MostStaged];
        private static readonly double[] StagedR = new double[MostStaged], StagedHigh = new double[MostStaged];
        // By group, 16 numbers: area, middle, normal, height, lift, moments aa bb ab, the way's cos and sin, least and most
        // along and across.
        private const int Ga = 0, Gx = 1, Gy = 2, Gz = 3, Gnx = 4, Gny = 5, Gnz = 6, Gh = 7, Glift = 8, Saa = 9, Sbb = 10, Sab = 11,
            Lo1 = 12, Hi1 = 13, Lo2 = 14, Hi2 = 15, Per = 16;
        private static readonly double[] Group = new double[MostStaged * Per], Axes = new double[MostStaged * 6], Turn = new double[MostStaged * 2];
        private static readonly int[] Order = new int[MostHeld];

        // By node and layer, at 2 * node + layer: what is summed there. Samples is 0 where the layer is not there.
        private struct Sum
        {
            internal int Samples;
            internal int First;
            internal double F, Hump, Best, Y, High, Lift, X, Up, Z, BestY, BestHigh, BestLift, BestX, BestUp, BestZ;
        }

        private const int Kept = 2 * MostNodes;
        private static readonly Sum[] Sums = new Sum[Kept];
        // What the cut reads.
        private static readonly double[] V = new double[Kept], Low = new double[Kept], Thick = new double[Kept], Deep = new double[Kept],
            Mx = new double[Kept], My = new double[Kept], Mz = new double[Kept], Hp = new double[Kept];

        private static readonly int[] CornerAt = new int[Kept], CrossAt = new int[MostNodes * 2 * 9];

        // A cell's corners, round: (0,0), (0,1), (1,1), (1,0).
        private static readonly int[] RoundI = { 0, 0, 1, 1 }, RoundJ = { 0, 1, 1, 0 };
        private static readonly int[] At = new int[4], Layer = new int[4], Polygon = new int[8];
        private static readonly bool[] Used = new bool[8], Inside = new bool[4];
        private static readonly double[] Value = new double[4];

        // The emit at hand.
        private static int _side, _cells, _vertices, _indices, _held;
        private static double _cell, _bucket, _link, _ox, _oz, _least, _lean, _hx, _hz;
        private static bool _humps;
        // Whether two held pieces are one sheet: 0 not asked yet, 1 yes, 2 no.
        private static readonly byte[] Pair = new byte[MostHeld * MostHeld];
        private static int _pairs;
        private static float[] _points, _normals, _uv;

        private static double Bit(uint bits, int k) => CoverRules.Hash(bits, k, 17) / 4294967296.0;

        /// <summary>The shown pieces and those <see cref="BlobRules.Beside"/> took, as one sheet over the tile's square from
        /// (<paramref name="ox"/>, <paramref name="oz"/>; heights as in the world), into the caller's arrays of
        /// <see cref="MostVertices"/> and <see cref="MostIndices"/>. Half-metre cells, one-metre ones when coarse; every
        /// piece its own ball. <paramref name="left"/> may be null.</summary>
        internal static void Emit(BlobRules.Piece[] pieces, int count, CoverRules rules, double level, byte[] left, bool coarse,
                                  double ox, double oz, float[] points, float[] normals, float[] uv, int[] triangles,
                                  out int vertices, out int indices)
        {
            Start(coarse ? 1 : 0.5, 0, 0, 0, ox, oz);
            _humps = false;
            _lean = 0;
            Add(pieces, count, rules, level, left, ox, oz);
            int others = BlobRules.TakeBeside();
            for (int i = 0; i < others; i++)
                Hold(BlobRules.Others[i], BlobRules.OtherRadius[i], BlobRules.Height(BlobRules.Others[i], null) + BlobRules.Others[i].Lift, 1, 1, 0);
            Cut(points, normals, uv, triangles, out vertices, out indices);
        }

        /// <summary>A tile's sheet at a detail: this, then <see cref="Add"/> for its own pieces and for each tile's round it,
        /// then <see cref="Cut"/>.</summary>
        internal static void Start(int detail, double ox, double oz) => Start(detail, true, ox, oz);

        /// <summary>The same; not <paramref name="combine"/>: every piece its own ball at any detail.</summary>
        internal static void Start(int detail, bool combine, double ox, double oz)
        {
            Start(CellOf[detail], combine ? BucketOf[detail] : 0, LinkOf[detail], combine ? LeastOf[detail] : 0, ox, oz);
            _humps = detail == Fine;
            _lean = LeanOf[detail];
        }

        private static void Start(double cell, double bucket, double link, double least, double ox, double oz)
        {
            _least = least;
            _cell = cell;
            _cells = (int)Math.Round(16 / cell);
            _side = _cells + 3;
            _bucket = bucket;
            _link = link;
            _ox = ox;
            _oz = oz;
            _held = 0;
        }

        /// <summary>The shown pieces of the tile whose corner is (<paramref name="fromX"/>, <paramref name="fromZ"/>): as they
        /// are, or combined into ovals by that tile's squares, the same whoever asks. <paramref name="left"/> may be null.</summary>
        internal static void Add(BlobRules.Piece[] pieces, int count, CoverRules rules, double level, byte[] left, double fromX, double fromZ)
        {
            int staged = 0;
            for (int i = 0; i < count; i++)
            {
                ref readonly var p = ref pieces[i];
                double scale = BlobRules.Shown(p, rules, level) ? BlobRules.Scale(p, level, left) : 0;
                if (scale <= 0) continue;
                Given++;
                double radius = p.R * scale, high = BlobRules.Height(p, left) + p.Lift;
                if (_bucket <= 0)
                {
                    Hold(p, radius, high, 1, 1, 0);
                    continue;
                }
                if (staged == MostStaged) break;
                Staged[staged] = i;
                StagedR[staged] = radius;
                StagedHigh[staged++] = high;
            }
            if (staged > 0) Combine(pieces, staged, fromX, fromZ);
        }

        // The staged pieces by square and sheet, each within reach of its group's first; a group of several becomes one oval:
        // the box round its pieces along the group's long way, and the ellipse in it.
        private static void Combine(BlobRules.Piece[] pieces, int staged, double fromX, double fromZ)
        {
            int along = (int)Math.Round(16 / _bucket), groups = 0;
            for (int s = 0; s < staged; s++)
            {
                ref readonly var p = ref pieces[Staged[s]];
                int bx = Math.Max(0, Math.Min(along - 1, (int)Math.Floor((p.X - fromX) / _bucket)));
                int bz = Math.Max(0, Math.Min(along - 1, (int)Math.Floor((p.Z - fromZ) / _bucket)));
                int bucket = bz * along + bx, g = 0;
                double r = StagedR[s];
                for (; g < groups; g++)
                {
                    if (GroupBucket[g] != bucket) continue;
                    ref readonly var q = ref pieces[Staged[GroupSeed[g]]];
                    double dx = p.X - q.X, dy = p.Y - q.Y, dz = p.Z - q.Z, reach = r + StagedR[GroupSeed[g]] + _link;
                    if (dx * dx + dy * dy + dz * dz <= reach * reach && Same(p, q)) break;
                }
                int at = g * Per;
                if (g == groups)
                {
                    GroupBucket[g] = bucket;
                    GroupSeed[g] = s;
                    GroupCount[g] = 0;
                    Array.Clear(Group, at, Per);
                    groups++;
                }
                StagedGroup[s] = g;
                GroupCount[g]++;
                double area = r * r;
                Group[at + Ga] += area;
                Group[at + Gx] += area * p.X;
                Group[at + Gy] += area * p.Y;
                Group[at + Gz] += area * p.Z;
                Group[at + Gnx] += area * p.Nx;
                Group[at + Gny] += area * p.Ny;
                Group[at + Gnz] += area * p.Nz;
                Group[at + Gh] += area * StagedHigh[s];
                Group[at + Glift] = Math.Max(Group[at + Glift], p.Lift);
            }
            for (int g = 0; g < groups; g++)
            {
                int at = g * Per;
                double area = Group[at + Ga], nx = Group[at + Gnx], ny = Group[at + Gny], nz = Group[at + Gnz];
                double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                Group[at + Gx] /= area;
                Group[at + Gy] /= area;
                Group[at + Gz] /= area;
                Group[at + Gh] /= area;
                Group[at + Gnx] = nx /= length;
                Group[at + Gny] = ny /= length;
                Group[at + Gnz] = nz /= length;
                BlobRules.Basis(nx, ny, nz, out Axes[6 * g], out Axes[6 * g + 1], out Axes[6 * g + 2], out Axes[6 * g + 3],
                                out Axes[6 * g + 4], out Axes[6 * g + 5]);
                Group[at + Lo1] = Group[at + Lo2] = double.MaxValue;
                Group[at + Hi1] = Group[at + Hi2] = double.MinValue;
            }
            // The long way, from the pieces' second moments; then the box along it.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int s = 0; s < staged; s++)
                {
                    int g = StagedGroup[s], at = g * Per;
                    if (GroupCount[g] < 2) continue;
                    ref readonly var p = ref pieces[Staged[s]];
                    double dx = p.X - Group[at + Gx], dy = p.Y - Group[at + Gy], dz = p.Z - Group[at + Gz], r = StagedR[s];
                    double a = dx * Axes[6 * g] + dy * Axes[6 * g + 1] + dz * Axes[6 * g + 2];
                    double b = dx * Axes[6 * g + 3] + dy * Axes[6 * g + 4] + dz * Axes[6 * g + 5];
                    if (pass == 0)
                    {
                        double area = r * r;
                        Group[at + Saa] += area * a * a;
                        Group[at + Sbb] += area * b * b;
                        Group[at + Sab] += area * a * b;
                        continue;
                    }
                    double one = a * Turn[2 * g] + b * Turn[2 * g + 1], two = b * Turn[2 * g] - a * Turn[2 * g + 1];
                    Group[at + Lo1] = Math.Min(Group[at + Lo1], one - r);
                    Group[at + Hi1] = Math.Max(Group[at + Hi1], one + r);
                    Group[at + Lo2] = Math.Min(Group[at + Lo2], two - r);
                    Group[at + Hi2] = Math.Max(Group[at + Hi2], two + r);
                }
                if (pass == 1) break;
                for (int g = 0; g < groups; g++)
                {
                    int at = g * Per;
                    double turn = 0.5 * Math.Atan2(2 * Group[at + Sab], Group[at + Saa] - Group[at + Sbb]);
                    Turn[2 * g] = Math.Cos(turn);
                    Turn[2 * g + 1] = Math.Sin(turn);
                }
            }
            for (int g = 0; g < groups; g++)
            {
                int at = g * Per, seed = GroupSeed[g];
                if (GroupCount[g] < 2)
                {
                    Hold(pieces[Staged[seed]], StagedR[seed], StagedHigh[seed], 1, 1, 0);
                    continue;
                }
                double c = Turn[2 * g], s = Turn[2 * g + 1];
                double one = (Group[at + Lo1] + Group[at + Hi1]) / 2, two = (Group[at + Lo2] + Group[at + Hi2]) / 2;
                double far = (Group[at + Hi1] - Group[at + Lo1]) / 2 * OvalBy, wide = (Group[at + Hi2] - Group[at + Lo2]) / 2 * OvalBy;
                double a = one * c - two * s, b = one * s + two * c;
                if (wide > far)
                {
                    (far, wide) = (wide, far);
                    (c, s) = (-s, c);
                }
                var oval = pieces[Staged[seed]];
                oval.X = (float)(Group[at + Gx] + a * Axes[6 * g] + b * Axes[6 * g + 3]);
                oval.Y = (float)(Group[at + Gy] + a * Axes[6 * g + 1] + b * Axes[6 * g + 4]);
                oval.Z = (float)(Group[at + Gz] + a * Axes[6 * g + 2] + b * Axes[6 * g + 5]);
                oval.Nx = (float)Group[at + Gnx];
                oval.Ny = (float)Group[at + Gny];
                oval.Nz = (float)Group[at + Gnz];
                oval.Lift = (float)Group[at + Glift];
                Hold(oval, wide, Group[at + Gh], far / wide, c, s);
            }
        }

        private static bool Same(in BlobRules.Piece p, in BlobRules.Piece q)
        {
            if (p.Nx * q.Nx + p.Ny * q.Ny + p.Nz * q.Nz <= OnePlane) return false;
            double dx = q.X - p.X, dy = q.Y - p.Y, dz = q.Z - p.Z, up = Math.Min(p.Ny, q.Ny);
            double most = Gap + (GapBy + SlopeGap * Math.Sqrt(Math.Max(0, 1 - up * up))) * Math.Sqrt(dx * dx + dy * dy + dz * dz);
            return Math.Abs(dx * p.Nx + dy * p.Ny + dz * p.Nz) <= most && Math.Abs(dx * q.Nx + dy * q.Ny + dz * q.Nz) <= most;
        }

        private static bool Sheet(int first, int h)
        {
            int at = first * _pairs + h;
            if (Pair[at] == 0) Pair[at] = (byte)(Same(Held[first], Held[h]) ? 1 : 2);
            return Pair[at] == 1;
        }

        /// <summary>The sheet of what was added, into the caller's arrays.</summary>
        internal static void Cut(float[] points, float[] normals, float[] uv, int[] triangles, out int vertices, out int indices)
        {
            _points = points;
            _normals = normals;
            _uv = uv;
            _vertices = _indices = 0;
            vertices = indices = 0;
            int held = _held;
            _held = 0;
            Balls += held;
            if (held == 0) return;
            Sort(held);
            _pairs = held;
            Array.Clear(Pair, 0, held * held);

            int nodes = _side * _side;
            for (int i = 0; i < 2 * nodes; i++) Sums[i].Samples = 0;
            for (int i = 0; i < held; i++) Sample(Order[i], _ox, _oz);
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

        // Only a ball that can reach the grid. radius: the short half axis; far: the long one in parts of it, along (c, s).
        private static void Hold(in BlobRules.Piece p, double radius, double high, double far, double c, double s)
        {
            if (_held == MostHeld) return;
            radius = Math.Max(radius, _least);
            double past = radius * far + Math.Min(JoinBy * radius, JoinMost) + 1.5 * _cell;
            if (p.X < _ox - past || p.X > _ox + 16 + past || p.Z < _oz - past || p.Z > _oz + 16 + past) return;
            Held[_held] = p;
            Radius[_held] = radius;
            High[_held] = high;
            Long[_held] = far;
            WayC[_held] = c;
            WayS[_held] = s;
            Order[_held] = _held;
            _held++;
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
            double radius = Radius[h], far = Long[h], wc = WayC[h], ws = WayS[h], k = Math.Min(JoinBy * radius, JoinMost);
            double half = radius * far + k + _cell, most = radius * far + k + 1.5 * _cell;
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
                round = LobeMid;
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
                    double edge = radius;
                    if (far > 1 && away >= 1e-6)
                    {
                        // An ellipse's radius that way.
                        double one = a * wc + b * ws, two = b * wc - a * ws;
                        edge = radius * far * away / Math.Sqrt(one * one + far * far * two * two);
                    }
                    double u = Math.Min(UMost, 1 - (away - edge * lobe) / k);
                    // The ball's hummock: 1 at its middle, 0 at its own edge, no crease at either.
                    double part = away / (edge * lobe), hump = part < 1 ? (1 - part * part) * (1 - part * part) : 0;
                    Add(2 * ((j + 1) * _side + i + 1), h, u, hump, p.Y + dy, thick, p.Lift, nx, ny, nz);
                }
            }
        }

        // A sample goes to the layer whose first piece is of its sheet. One from outside its piece's reach opens none but a
        // node's first, and gives that up to the first one from inside.
        private static void Add(int at, int h, double u, double hump, double y, double thick, double lift, double nx, double ny, double nz)
        {
            int layer = at;
            for (; layer < at + 2; layer++)
            {
                ref var there = ref Sums[layer];
                if (there.Samples == 0 || there.F <= 0 && u > 0 || there.First == h || Sheet(there.First, h)) break;
            }
            if (layer == at + 2)
            {
                if (u > 0) Dropped++;
                return;
            }
            ref var sum = ref Sums[layer];
            if (sum.Samples == 0 || sum.F <= 0 && u > 0)
            {
                if (u <= 0 && layer > at) return;
                sum = default;
                sum.Best = double.MinValue;
                sum.First = h;
            }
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
            sum.Hump += hump * hump * hump;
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
            // The largest ball's hummock, softly, and no higher than 1.5 where many lie over each other.
            Hp[at] = sum.Hump > 0 ? Math.Pow(sum.Hump / (1 + 0.3 * sum.Hump), 1.0 / 3) : 0;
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
            double least = Gap + 1.8 * _cell;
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
            int east = Side(node + 1, at), west = Side(node - 1, at), north = Side(node + _side, at), south = Side(node - _side, at);
            x = -((east >= 0 ? V[east] : 0) - (west >= 0 ? V[west] : 0));
            z = -((north >= 0 ? V[north] : 0) - (south >= 0 ? V[south] : 0));
            // The hummocks' slope a metre, for the caller.
            _hx = ((east >= 0 ? Hp[east] : 0) - (west >= 0 ? Hp[west] : 0)) / (2 * _cell);
            _hz = ((north >= 0 ? Hp[north] : 0) - (south >= 0 ? Hp[south] : 0)) / (2 * _cell);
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

        private static int Side(int node, int at)
        {
            int l = Nearest(node, at, null, 0);
            return l >= 0 ? 2 * node + l : -1;
        }

        private static int Corner(int i, int j, int at)
        {
            if (CornerAt[at] >= 0) return CornerAt[at];
            double v = V[at], t = Math.Max(0, Math.Min(1, (v - 1) / DomeBy)), high = Thick[at], body = Math.Max(0, high - Deep[at]);
            if (_humps) high = Deep[at] + body * (DipBy + HumpBy * Hp[at]);
            double rise = 1 - (1 - t) * (1 - t), top = Low[at] + EdgeHigh + (high - EdgeHigh) * rise;
            double u = 1 - Math.Max(0, Math.Min(1, (v - 1) / BandBy));
            Outward(i, j, at, out var x, out var y, out var z);
            // Inside the light band the outline has the say.
            double inside = 1 - u, tone = 0.5 - _lean * inside * (_hx * LightX + _hz * LightZ);
            double lean = _humps ? NormalBy * body * HumpBy * rise * inside : 0;
            return CornerAt[at] = Vertex(i * _cell, top, j * _cell, Mx[at], My[at], Mz[at], x, y, z, u, lean * _hx, lean * _hz, tone);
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
                                         x, y, z, 1, 0, 0, 0.5);
        }

        // The normal turns from the plane's towards outwards with the light, and only there: inside a mass it is the plane's,
        // so the body is calm and has one sheen.
        // (sx, sz): the top's slope east and north, which the normal leans against.
        private static int Vertex(double x, double y, double z, double mx, double my, double mz, double ox, double oy, double oz, double u,
                                  double sx, double sz, double tone)
        {
            double flat = 1 + (0.35 - 1) * u, side = 0.94 * u;
            double nx = mx * flat + ox * side - sx, ny = my * flat + oy * side, nz = mz * flat + oz * side - sz;
            Tone[_vertices] = (float)Math.Max(0.03, Math.Min(0.97, tone));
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
