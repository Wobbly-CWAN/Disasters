using System;

namespace Disasters.Goo
{
    /// <summary>One pooled puddle's part of the sheet: where its soft disc lies, its wobbling rim, and its bubbles and
    /// drops (offsets from the middle).</summary>
    internal sealed class PoolPart
    {
        internal double X, Z, Radius;
        internal double A2, B2, A3, B3, A5, B5;
        /// <summary>The share of the puddle that is drawn.</summary>
        internal double Shown = 1;
        internal readonly int[] Tiles = new int[PoolRules.MostTiles];
        internal int TileCount = 0;
        internal int Bubbles, Drops;
        internal readonly double[] BubbleX = new double[PoolRules.MostSpots], BubbleZ = new double[PoolRules.MostSpots],
            BubbleR = new double[PoolRules.MostSpots];
        internal readonly double[] DropX = new double[PoolRules.MostSpots], DropZ = new double[PoolRules.MostSpots],
            DropR = new double[PoolRules.MostSpots];
        /// <summary>Places inside the disc where the ground shows, unless another disc lies over them.</summary>
        internal int Holes;
        /// <summary>A hole is longer one way: its long axis is the unit vector (HoleC, HoleS), its short one HoleFlat of it.</summary>
        internal readonly double[] HoleX = new double[PoolRules.MostHoles], HoleZ = new double[PoolRules.MostHoles],
            HoleR = new double[PoolRules.MostHoles], HoleC = new double[PoolRules.MostHoles], HoleS = new double[PoolRules.MostHoles],
            HoleFlat = new double[PoolRules.MostHoles];
    }

    /// <summary>What every rebuild of a tile works in, and the mesh it leaves. Shared: nothing is made per frame.</summary>
    internal sealed class PoolScratch
    {
        internal const int MostVertices = 18000, MostIndices = 90000;

        /// <summary>The field and the ground's height at the nodes, at <see cref="PoolRules.Node"/>.</summary>
        internal readonly double[] F = new double[PoolRules.Side * PoolRules.Side], G = new double[PoolRules.Side * PoolRules.Side];
        internal readonly int[] Corner = new int[PoolRules.Side * PoolRules.Side], AcrossX = new int[PoolRules.Side * PoolRules.Side],
            AcrossZ = new int[PoolRules.Side * PoolRules.Side];
        /// <summary>Three a vertex, x and z from the tile's corner.</summary>
        internal readonly float[] Points = new float[3 * MostVertices], Normals = new float[3 * MostVertices];
        /// <summary>Where on the colour ramp: uv.x.</summary>
        internal readonly float[] Uv = new float[MostVertices];
        internal readonly int[] Triangles = new int[MostIndices], Below = new int[MostVertices];
        internal int Vertices, Indices;
        /// <summary>The indices of the sheet and its skirt; bubbles and drops come after.</summary>
        internal int Sheet;
        /// <summary>The arrays were too small for all of it.</summary>
        internal bool Overrun;
    }

    /// <summary>The goo's pools (plan-goo-7a): which discs melt into one sheet and the mesh of one 16 m tile of it.
    /// No Unity types. The look numbers are not const, so the self-test can set them; wobble and bubbles hold for
    /// puddles made afterwards.</summary>
    internal static class PoolRules
    {
        internal const byte Leader = 0, Near = 1, Stray = 2;

        /// <summary>A splat's body radius as a share of its blob's width.</summary>
        internal const double SplatShare = 0.6;
        /// <summary>A pooled puddle's disc against its splat.</summary>
        internal static double WideBy = 2.2;
        internal static double Wide(double size) => size * SplatShare * WideBy;

        /// <summary>The near followers that fly with every leader of a small, a normal and a big leak; one stray more.
        /// The big one's 60 leaders with three each make 240 puddles of the 256.</summary>
        internal static readonly int[] NearEach = { 3, 3, 2 };
        internal const double FollowerWeight = 0.2;
        /// <summary>A leader's group weighs one, as one blob did.</summary>
        internal static double Weight(byte kind, int nears) => kind != Leader ? FollowerWeight : nears == 0 ? 1 : 1 - FollowerWeight * (nears + 1);

        /// <summary>The soft disc fades from this far inside its rim to this far outside.</summary>
        internal static double Melt = 1.2;
        /// <summary>The field over the outline at which the colour is darkest (the bright rim's width), and at which the
        /// sheet is at its full height.</summary>
        internal static double RimDepth = 0.5, DomeDepth = 0.5;
        /// <summary>The sheet's height over the ground: at its edge, what the dome adds, and what discs on top of each
        /// other add.</summary>
        internal static double EdgeHigh = 0.02, DomeHigh = 0.14, StackHigh = 0.05;
        /// <summary>The rim's waves of 2, 3 and 5 lobes.</summary>
        internal static double Wobble2 = 0.16, Wobble3 = 0.11, Wobble5 = 0.08;
        /// <summary>Bubbles and drops: most are small, a few large (the share between least and most is squared).
        /// A bubble is so high for its radius; a drop is <see cref="DropHigh"/> and so much of its radius.</summary>
        internal static double BubbleLeast = 0.12, BubbleMost = 0.45, BubbleHigh = 0.65, DropLeast = 0.12, DropMost = 0.45, DropHigh = 0.04,
            DropRound = 0.3;
        internal static int BubblesEach = 6, DropsEach = 12;
        internal const int MostSpots = 12;
        /// <summary>Holes: each of a disc's two has this chance; so far from the middle and so wide, as shares of the
        /// radius, never narrower than <see cref="HoleLeast"/>; the goo fades over <see cref="HoleSoft"/> each side of its rim.</summary>
        internal static double HoleChance = 0.6, HoleNear = 0.4, HoleFar = 0.68, HoleThin = 0.2, HoleWide = 0.34, HoleLeast = 0.9,
            HoleSoft = 0.5, HoleFrom = 2.2;
        internal const int MostHoles = 2;

        private const double BubbleFrom = 0.95, DropUnder = 0.2, DropShown = 0.6;
        /// <summary>A disc with no more than this left is not drawn.</summary>
        internal const double LeastShown = 0.02;

        internal const double Tile = 16, SkirtDown = 0.25;
        /// <summary>Every blob's disc pools: the deep one reaches under 9 m, so three tiles a side.</summary>
        internal const int MostTiles = 9, MostInTile = 32;
        /// <summary>Field nodes a side: 33 for 32 cells of half a metre, and one ring round them.</summary>
        internal const int Side = 35;

        internal static int Node(int i, int j) => (j + 1) * Side + i + 1;
        internal static int Cells(bool coarse) => coarse ? 16 : 32;
        internal static double Cell(bool coarse) => coarse ? 1 : 0.5;

        /// <summary>A tile's heights are needed this far from a disc's middle.</summary>
        internal static double HeightReach(double radius) => RimMost * radius + Melt + 1;

        internal static double RimMost => 1 + Wobble2 + Wobble3 + Wobble5;

        // ------------------------------------------------------------------ what is pooled, redrawn or owed

        internal static bool Poolable(double normalY, bool moving, bool counts, bool fromCar) =>
            normalY >= 0.8 && !moving && counts && !fromCar;

        /// <summary>A ray's hit is the ground there when it lies this close to the puddle's plane.</summary>
        internal static bool OnPlane(double hit, double plane) => Math.Abs(hit - plane) <= 0.45;

        internal static bool GroundEnough(int misses, int nodes) => misses <= 0.3 * nodes;

        /// <summary>Whether a disc has changed enough to draw its tiles again.</summary>
        internal static bool Redraw(double shown, double drawn, bool coarse) =>
            Math.Abs(drawn - shown) >= (coarse ? 0.08 : 0.04) - 1e-9 || drawn <= LeastShown && shown > LeastShown;

        /// <summary>A blob's goo is owed, and laid once its place is loaded, when it came down where nothing is loaded.</summary>
        internal static bool Owed(bool picture, bool ground, bool loaded) => picture || ground && !loaded;

        /// <summary>The most owed goo that looks for its place in one step.</summary>
        internal const int PlacedAStep = 2;

        // ------------------------------------------------------------------ one disc

        internal static PoolPart Make(uint seed, double x, double z, double radius)
        {
            var part = new PoolPart { X = x, Z = z, Radius = radius };
            var rng = new Rng(seed ^ 0x9001u);
            double two = rng.Range(0, 2 * Math.PI), three = rng.Range(0, 2 * Math.PI), five = rng.Range(0, 2 * Math.PI);
            part.A2 = Wobble2 * Math.Sin(two);
            part.B2 = Wobble2 * Math.Cos(two);
            part.A3 = Wobble3 * Math.Sin(three);
            part.B3 = Wobble3 * Math.Cos(three);
            part.A5 = Wobble5 * Math.Sin(five);
            part.B5 = Wobble5 * Math.Cos(five);
            part.Bubbles = Math.Max(0, Math.Min(MostSpots, BubblesEach));
            for (int i = 0; i < part.Bubbles; i++)
            {
                double far = rng.Range(0.15, 0.8) * radius, a = rng.Range(0, 2 * Math.PI);
                part.BubbleX[i] = far * Math.Cos(a);
                part.BubbleZ[i] = far * Math.Sin(a);
                double u = rng.Next01();
                part.BubbleR[i] = BubbleLeast + (BubbleMost - BubbleLeast) * u * u;
            }
            part.Drops = Math.Max(0, Math.Min(MostSpots, DropsEach));
            for (int i = 0; i < part.Drops; i++)
            {
                double u = rng.Next01(), r = DropLeast + (DropMost - DropLeast) * u * u, a, c, s;
                // Off a bay rather than a far-out lobe, where there is no room beside the rim. A few tries.
                int tries = 0;
                do
                {
                    a = rng.Range(0, 2 * Math.PI);
                    c = Math.Cos(a);
                    s = Math.Sin(a);
                }
                while (++tries < 4 && radius * Rim(part, c, s) + 0.55 > radius + 0.75 - r);
                // Never out of a mop's reach of its own puddle.
                double far = Math.Min(radius * Rim(part, c, s) + rng.Range(0.55, 1.5), radius + 0.75 - r);
                part.DropX[i] = far * c;
                part.DropZ[i] = far * s;
                part.DropR[i] = r;
            }
            for (int i = 0; i < MostHoles; i++)
            {
                // Always the same draws, so that a disc's look does not hang on the chance.
                double chance = rng.Next01(), far = rng.Range(HoleNear, HoleFar) * radius, a = rng.Range(0, 2 * Math.PI);
                double r = Math.Max(HoleLeast, rng.Range(HoleThin, HoleWide) * radius);
                double lie = rng.Range(0, Math.PI), flat = rng.Range(0.5, 0.9);
                if (chance >= HoleChance || radius < HoleFrom) continue;
                // The middle stays goo.
                far = Math.Max(far, r + HoleSoft + 0.1);
                part.HoleX[part.Holes] = far * Math.Cos(a);
                part.HoleZ[part.Holes] = far * Math.Sin(a);
                part.HoleC[part.Holes] = Math.Cos(lie);
                part.HoleS[part.Holes] = Math.Sin(lie);
                part.HoleFlat[part.Holes] = flat;
                part.HoleR[part.Holes++] = r;
            }
            return part;
        }

        /// <summary>The rim's share of the radius towards the unit direction (c, s).</summary>
        internal static double Rim(PoolPart p, double c, double s)
        {
            double c2 = 2 * c * c - 1, s2 = 2 * s * c, c3 = 4 * c * c * c - 3 * c, s3 = 3 * s - 4 * s * s * s;
            double c5 = c2 * c3 - s2 * s3, s5 = s2 * c3 + c2 * s3;
            return 1 + p.A2 * c2 + p.B2 * s2 + p.A3 * c3 + p.B3 * s3 + p.A5 * c5 + p.B5 * s5;
        }

        /// <summary>The same as a puddle's body down to a quarter left, then it closes to nothing.</summary>
        internal static double Grow(double shown) => SplatShape.Scale(shown) * Math.Min(1, shown / 0.25);

        /// <summary>A disc's share of the field, <paramref name="d"/> metres outside its rim.</summary>
        internal static double Soft(double d)
        {
            double u = Math.Max(0, Math.Min(1, (Melt - d) / (2 * Melt)));
            return u * u * (3 - 2 * u);
        }

        private static double Reach(PoolPart p, double grow) => p.Radius * grow * RimMost + Melt;

        private static double At(PoolPart p, double grow, double reach, double x, double z)
        {
            double dx = x - p.X, dz = z - p.Z, far2 = dx * dx + dz * dz;
            if (far2 >= reach * reach) return 0;
            double far = Math.Sqrt(far2);
            double rim = far < 0.001 ? 1 : Rim(p, dx / far, dz / far);
            double soft = Soft(far - p.Radius * grow * rim);
            for (int h = 0; h < p.Holes && soft > 0; h++)
            {
                double hx = dx - p.HoleX[h], hz = dz - p.HoleZ[h], open = p.HoleR[h] + HoleSoft, off2 = hx * hx + hz * hz;
                if (off2 >= open * open) continue;
                // Across its short axis the distance counts for more.
                double along = hx * p.HoleC[h] + hz * p.HoleS[h], across = (hz * p.HoleC[h] - hx * p.HoleS[h]) / p.HoleFlat[h];
                double off = Math.Sqrt(along * along + across * across);
                if (off >= open) continue;
                double u = Math.Max(0, (off - p.HoleR[h] + HoleSoft) / (2 * HoleSoft));
                soft *= u * u * (3 - 2 * u);
            }
            return soft;
        }

        /// <summary>The field at a world point; goo is where it is 0.5 or more.</summary>
        internal static double Field(PoolPart[] parts, int count, double x, double z)
        {
            double sum = 0;
            for (int k = 0; k < count; k++)
            {
                var p = parts[k];
                if (p.Shown <= LeastShown) continue;
                double grow = Grow(p.Shown);
                sum += At(p, grow, Reach(p, grow), x, z);
            }
            return sum;
        }

        private static double Deep(double field, double depth) => Math.Max(0, Math.Min(1, (field - 0.5) / depth));

        internal static double Colour(double field) => 1 - Deep(field, RimDepth);

        internal static double Top(double field)
        {
            double q = Deep(field, DomeDepth);
            return EdgeHigh + DomeHigh * q * (2 - q) + StackHigh * Math.Max(0, Math.Min(1, field - 1));
        }

        // ------------------------------------------------------------------ tiles

        internal static long Key(int tx, int tz) => (long)tx << 32 | (uint)tz;

        /// <summary>The tiles a disc can show in. Their count, or -1 when it needs more than <see cref="MostTiles"/>.</summary>
        internal static int TilesOf(double x, double z, double radius, int[] tx, int[] tz)
        {
            double reach = RimMost * radius + 2 * Melt + 1;
            int count = 0;
            int x0 = (int)Math.Floor((x - reach - 0.5) / Tile), x1 = (int)Math.Floor((x + reach + 0.5) / Tile);
            int z0 = (int)Math.Floor((z - reach - 0.5) / Tile), z1 = (int)Math.Floor((z + reach + 0.5) / Tile);
            // No blob's disc spans more; a wider one is refused before it costs anything.
            if (x1 - x0 > 2 || z1 - z0 > 2) return -1;
            for (int i = x0; i <= x1; i++)
                for (int j = z0; j <= z1; j++)
                {
                    double dx = Math.Max(0, Math.Max(i * Tile - 0.5 - x, x - ((i + 1) * Tile + 0.5)));
                    double dz = Math.Max(0, Math.Max(j * Tile - 0.5 - z, z - ((j + 1) * Tile + 0.5)));
                    if (dx * dx + dz * dz > reach * reach) continue;
                    if (count >= MostTiles) return -1;
                    tx[count] = i;
                    tz[count] = j;
                    count++;
                }
            return count;
        }

        // ------------------------------------------------------------------ the field and the cut

        /// <summary>The field at the nodes of the tile whose corner is (ox, oz). The discs come in ascending order of
        /// their puddles' ids, so that two tiles add up the same at a node they share.</summary>
        internal static void Fill(PoolScratch s, PoolPart[] parts, int count, double ox, double oz, bool coarse)
        {
            Array.Clear(s.F, 0, s.F.Length);
            int cells = Cells(coarse);
            double cell = Cell(coarse);
            for (int k = 0; k < count; k++)
            {
                var p = parts[k];
                if (p.Shown <= LeastShown) continue;
                double grow = Grow(p.Shown), reach = Reach(p, grow);
                int i0 = Math.Max(-1, (int)Math.Floor((p.X - reach - ox) / cell)), i1 = Math.Min(cells + 1, (int)Math.Ceiling((p.X + reach - ox) / cell));
                int j0 = Math.Max(-1, (int)Math.Floor((p.Z - reach - oz) / cell)), j1 = Math.Min(cells + 1, (int)Math.Ceiling((p.Z + reach - oz) / cell));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                        s.F[Node(i, j)] += At(p, grow, reach, ox + i * cell, oz + j * cell);
            }
        }

        private static readonly int[] RoundI = { 0, 0, 1, 1 }, RoundJ = { 0, 1, 1, 0 };
        private static readonly double[] RoundC = Round(Math.Cos), RoundS = Round(Math.Sin);
        private static readonly int[] Polygon = new int[8];
        private static readonly bool[] Crossed = new bool[8], Inside = new bool[4];
        /// <summary>No cell adds more than this.</summary>
        private const int CellVertices = 16, CellIndices = 36, SpotSides = 8, SpotVertices = 2 * SpotSides + 1, SpotIndices = 9 * SpotSides;

        private static double[] Round(Func<double, double> of)
        {
            var all = new double[SpotSides];
            for (int i = 0; i < SpotSides; i++) all[i] = of(i * 2 * Math.PI / SpotSides);
            return all;
        }

        /// <summary>The tile's mesh from <see cref="PoolScratch.F"/> and <see cref="PoolScratch.G"/>, filled before:
        /// marching squares with a skirt round the outline, then the bubbles and drops.</summary>
        internal static void Cut(PoolScratch s, PoolPart[] parts, int count, double ox, double oz, bool coarse)
        {
            s.Vertices = s.Indices = 0;
            s.Overrun = false;
            for (int i = 0; i < s.Corner.Length; i++) s.Corner[i] = s.AcrossX[i] = s.AcrossZ[i] = -1;
            int cells = Cells(coarse);
            double cell = Cell(coarse);
            for (int j = 0; j < cells && !s.Overrun; j++)
                for (int i = 0; i < cells; i++)
                {
                    int in_ = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        Inside[k] = s.F[Node(i + RoundI[k], j + RoundJ[k])] >= 0.5;
                        if (Inside[k]) in_++;
                    }
                    if (in_ == 0) continue;
                    if (s.Vertices + CellVertices > PoolScratch.MostVertices || s.Indices + CellIndices > PoolScratch.MostIndices)
                    {
                        s.Overrun = true;
                        break;
                    }
                    // Two opposite corners in: the middle says whether they are one piece.
                    bool apart = in_ == 2 && Inside[0] == Inside[2]
                        && (s.F[Node(i, j)] + s.F[Node(i + 1, j)] + s.F[Node(i, j + 1)] + s.F[Node(i + 1, j + 1)]) / 4 < 0.5;
                    int points = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int next = (k + 1) % 4, last = (k + 3) % 4;
                        int ci = i + RoundI[k], cj = j + RoundJ[k];
                        if (apart)
                        {
                            if (!Inside[k]) continue;
                            int before = Crossing(s, ci, cj, i + RoundI[last], j + RoundJ[last], cell);
                            int here = Corner(s, ci, cj, cell);
                            int after = Crossing(s, ci, cj, i + RoundI[next], j + RoundJ[next], cell);
                            Triangle(s, before, here, after);
                            Skirt(s, after, before);
                            continue;
                        }
                        if (Inside[k])
                        {
                            Crossed[points] = false;
                            Polygon[points++] = Corner(s, ci, cj, cell);
                        }
                        if (Inside[k] != Inside[next])
                        {
                            Crossed[points] = true;
                            Polygon[points++] = Crossing(s, ci, cj, i + RoundI[next], j + RoundJ[next], cell);
                        }
                    }
                    for (int k = 2; k < points; k++) Triangle(s, Polygon[0], Polygon[k - 1], Polygon[k]);
                    // From one crossing straight to the next is the outline; every other side is shared with a neighbour.
                    for (int k = 0; k < points; k++)
                        if (Crossed[k] && Crossed[(k + 1) % points]) Skirt(s, Polygon[k], Polygon[(k + 1) % points]);
                }
            Spots(s, parts, count, ox, oz, coarse);
        }

        private static void Triangle(PoolScratch s, int a, int b, int c)
        {
            s.Triangles[s.Indices++] = a;
            s.Triangles[s.Indices++] = b;
            s.Triangles[s.Indices++] = c;
        }

        private static int Vertex(PoolScratch s, double x, double y, double z, double nx, double ny, double nz, double u)
        {
            int at = s.Vertices++, three = 3 * at;
            double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            s.Points[three] = (float)x;
            s.Points[three + 1] = (float)y;
            s.Points[three + 2] = (float)z;
            s.Normals[three] = (float)(nx / length);
            s.Normals[three + 1] = (float)(ny / length);
            s.Normals[three + 2] = (float)(nz / length);
            s.Uv[at] = (float)u;
            s.Below[at] = -1;
            return at;
        }

        // From the sheet's own height alone: the ground's tilt would need the next tile's heights.
        private static void Normal(PoolScratch s, int i, int j, double cell, out double x, out double y, out double z)
        {
            double dx = (Top(s.F[Node(i + 1, j)]) - Top(s.F[Node(i - 1, j)])) / (2 * cell);
            double dz = (Top(s.F[Node(i, j + 1)]) - Top(s.F[Node(i, j - 1)])) / (2 * cell);
            double length = Math.Sqrt(dx * dx + 1 + dz * dz);
            x = -dx / length;
            y = 1 / length;
            z = -dz / length;
        }

        private static int Corner(PoolScratch s, int i, int j, double cell)
        {
            int node = Node(i, j);
            if (s.Corner[node] >= 0) return s.Corner[node];
            Normal(s, i, j, cell, out var x, out var y, out var z);
            double f = s.F[node];
            return s.Corner[node] = Vertex(s, i * cell, s.G[node] + Top(f), j * cell, x, y, z, Colour(f));
        }

        // Between two neighbouring nodes, one of them inside; always worked out from the lower one.
        private static int Crossing(PoolScratch s, int i, int j, int i2, int j2, double cell)
        {
            var kept = i == i2 ? s.AcrossZ : s.AcrossX;
            int ai = Math.Min(i, i2), aj = Math.Min(j, j2), bi = Math.Max(i, i2), bj = Math.Max(j, j2);
            int a = Node(ai, aj), b = Node(bi, bj);
            if (kept[a] >= 0) return kept[a];
            double t = Math.Max(0.02, Math.Min(0.98, Between(s.F[a - (b - a)], s.F[a], s.F[b], s.F[b + (b - a)])));
            Normal(s, ai, aj, cell, out var x, out var y, out var z);
            Normal(s, bi, bj, cell, out var x2, out var y2, out var z2);
            double ground = s.G[a] + (s.G[b] - s.G[a]) * t;
            return kept[a] = Vertex(s, (ai + (bi - ai) * t) * cell, ground + Top(0.5), (aj + (bj - aj) * t) * cell,
                x + (x2 - x) * t, y + (y2 - y) * t, z + (z2 - z) * t, Colour(0.5));
        }

        // Where the curve through four nodes in a row is a half, between the middle two: a wavy rim bends too much for a
        // straight line. Halved, so it can't leave them; the two tiles that share an edge read the same four.
        private static double Between(double f0, double f1, double f2, double f3)
        {
            double c1 = (f2 - f0) / 2, c2 = f0 - 2.5 * f1 + 2 * f2 - f3 / 2, c3 = (f3 - f0) / 2 + 1.5 * (f1 - f2);
            double low = 0, high = 1;
            for (int i = 0; i < 7; i++)
            {
                double mid = (low + high) / 2;
                if (f1 + mid * (c1 + mid * (c2 + mid * c3)) >= 0.5 == f1 >= 0.5) low = mid;
                else high = mid;
            }
            return (low + high) / 2;
        }

        private static int Under(PoolScratch s, int top, double ground)
        {
            if (s.Below[top] >= 0) return s.Below[top];
            int three = 3 * top;
            return s.Below[top] = Vertex(s, s.Points[three], ground - SkirtDown, s.Points[three + 2],
                s.Normals[three], s.Normals[three + 1], s.Normals[three + 2], 1);
        }

        // The wall under one outline edge, a to b as its top triangle runs. An outline vertex lies at Top(0.5).
        private static void Skirt(PoolScratch s, int a, int b)
        {
            int under = Under(s, b, s.Points[3 * b + 1] - Top(0.5));
            Triangle(s, under, b, a);
            Triangle(s, under, a, Under(s, a, s.Points[3 * a + 1] - Top(0.5)));
        }

        // The ground at a point of the tile, mixed two ways from the nodes round it.
        private static double GroundAt(PoolScratch s, double x, double z, double cell, int cells)
        {
            int i = Math.Min(cells - 1, (int)(x / cell)), j = Math.Min(cells - 1, (int)(z / cell));
            double u = x / cell - i, v = z / cell - j;
            double low = s.G[Node(i, j)] + (s.G[Node(i + 1, j)] - s.G[Node(i, j)]) * u;
            double high = s.G[Node(i, j + 1)] + (s.G[Node(i + 1, j + 1)] - s.G[Node(i, j + 1)]) * u;
            return low + (high - low) * v;
        }

        // Each spot belongs to the one tile its middle lies in.
        private static void Spots(PoolScratch s, PoolPart[] parts, int count, double ox, double oz, bool coarse)
        {
            s.Sheet = s.Indices;
            int cells = Cells(coarse);
            double cell = Cell(coarse);
            for (int k = 0; k < count; k++)
            {
                var p = parts[k];
                if (p.Shown <= LeastShown) continue;
                for (int n = 0; n < p.Bubbles; n++)
                {
                    double x = p.X + p.BubbleX[n] - ox, z = p.Z + p.BubbleZ[n] - oz;
                    if (x < 0 || x >= Tile || z < 0 || z >= Tile) continue;
                    double f = Field(parts, count, x + ox, z + oz);
                    if (f < BubbleFrom) continue;
                    // Where discs lie on each other only the first one's bubbles rise, or a crowded place is all bubbles.
                    bool under = false;
                    for (int o = 0; o < k && !under; o++)
                    {
                        var first = parts[o];
                        if (first.Shown <= LeastShown) continue;
                        double grow = Grow(first.Shown);
                        under = At(first, grow, Reach(first, grow), x + ox, z + oz) >= BubbleFrom;
                    }
                    if (under) continue;
                    double y = GroundAt(s, x, z, cell, cells) + Top(f), r = p.BubbleR[n];
                    Dome(s, x, z, r, y - 0.03, y - 0.03 + BubbleHigh * r, 0.4, 0.62, 0.88);
                }
                if (p.Shown < DropShown) continue;
                for (int n = 0; n < p.Drops; n++)
                {
                    double x = p.X + p.DropX[n] - ox, z = p.Z + p.DropZ[n] - oz;
                    if (x < 0 || x >= Tile || z < 0 || z >= Tile) continue;
                    if (Field(parts, count, x + ox, z + oz) >= DropUnder) continue;
                    double y = GroundAt(s, x, z, cell, cells) + 0.02;
                    Dome(s, x, z, p.DropR[n], y, y + DropHigh + DropRound * p.DropR[n], 1, 0.86, 0.4);
                }
            }
        }

        // A ring on the ground or the sheet, a second one most of the way up, and the top.
        private static void Dome(PoolScratch s, double x, double z, double r, double low, double high, double rimU, double midU, double topU)
        {
            if (s.Vertices + SpotVertices > PoolScratch.MostVertices || s.Indices + SpotIndices > PoolScratch.MostIndices)
            {
                s.Overrun = true;
                return;
            }
            int first = s.Vertices, n = SpotSides;
            double mid = low + 0.72 * (high - low);
            for (int k = 0; k < n; k++) Vertex(s, x + r * RoundC[k], low, z + r * RoundS[k], RoundC[k], 0.35, RoundS[k], rimU);
            for (int k = 0; k < n; k++) Vertex(s, x + 0.7 * r * RoundC[k], mid, z + 0.7 * r * RoundS[k], 0.7 * RoundC[k], 0.75, 0.7 * RoundS[k], midU);
            int top = Vertex(s, x, high, z, 0, 1, 0, topU);
            for (int k = 0; k < n; k++)
            {
                int next = (k + 1) % n;
                Triangle(s, first + n + k, first + next, first + k);
                Triangle(s, first + n + k, first + n + next, first + next);
                Triangle(s, top, first + n + next, first + n + k);
            }
        }
    }
}
