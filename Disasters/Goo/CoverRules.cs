using System;

namespace Disasters.Goo
{
    /// <summary>The cover (plan-goo-9 1): how much of the ground and the roofs is green by the distance from the plant, the
    /// seeded blob pattern that draws it, when it arrives and how it is wiped. No puddles and no weight, and no Unity types.
    /// One per leak; nothing is made after the constructor. The look numbers are not const, so the self-test can set them.</summary>
    internal sealed class CoverRules
    {
        /// <summary>The share of ground and roofs that is green, straight lines between these metres from the plant: a Normal
        /// leak's.</summary>
        internal static double[] Far = { 0, 150, 300, 600, 1000, 1600 }, Green = { 0.95, 0.92, 0.80, 0.65, 0.55, 0.45 };
        internal static double SmallBy = 0.8, BigBy = 1.12, BigMost = 0.97;

        /// <summary>The blobs' lattices and the large one's weight; how fast the field rises inwards from a blob's rim; the
        /// patches' share of the fine lattice, what they add and over how much of it they fade in.</summary>
        internal static double Coarse = 24, Fine = 7, CoarseShare = 0.65, Gain = 4, Most = 1.2, PatchUnder = 0.25, PatchHigh = 0.5,
            PatchSoft = 0.15;
        /// <summary>Metres a second the goo arrives at, and seconds from there to all of it; the power of the bar's lying share
        /// that is left of the cover in the clean-up.</summary>
        internal static double Speed = 40, Rise = 20, LeftPower = 0.7;

        private const int Quantiles = 64, Sampled = 64;
        private const double SampleStep = 6.25;
        /// <summary>The steps a level is drawn in.</summary>
        internal const int Steps = 8;
        /// <summary>The mopped store's redraws: one each time a node passes a multiple of this.</summary>
        private const int Redrawn = 64;

        private readonly uint _seed;
        private readonly double _by, _most;
        private readonly double[] _noise = new double[Quantiles + 1], _patch = new double[Quantiles + 1];

        internal CoverRules(uint seed, GooSize size)
        {
            _seed = seed;
            _by = size == GooSize.Small ? SmallBy : size == GooSize.Big ? BigBy : 1;
            _most = size == GooSize.Big ? BigMost : 1;
            var noise = new double[Sampled * Sampled];
            var patch = new double[Sampled * Sampled];
            for (int j = 0; j < Sampled; j++)
                for (int i = 0; i < Sampled; i++)
                {
                    // Round the plant, where most of the goo is: there the share of the ground is the table's.
                    double x = GooPlan.PlantX + (i - (Sampled - 1) / 2.0) * SampleStep, z = GooPlan.PlantZ + (j - (Sampled - 1) / 2.0) * SampleStep,
                        fine = Value(x, z, Fine, 1);
                    patch[j * Sampled + i] = fine;
                    noise[j * Sampled + i] = CoarseShare * Value(x, z, Coarse, 0) + (1 - CoarseShare) * fine;
                }
            Table(noise, _noise);
            Table(patch, _patch);
        }

        private static void Table(double[] samples, double[] table)
        {
            Array.Sort(samples);
            for (int i = 0; i <= Quantiles; i++) table[i] = samples[(int)((long)i * (samples.Length - 1) / Quantiles)];
        }

        private static double Smooth(double u) => u <= 0 ? 0 : u >= 1 ? 1 : u * u * (3 - 2 * u);

        private double Lattice(int ix, int iz, int octave)
        {
            uint h = (_seed + (uint)octave * 0x6C62272Eu) ^ unchecked((uint)ix * 0x85EBCA6Bu) ^ unchecked((uint)iz * 0xC2B2AE35u);
            h = unchecked(h * 0x9E3779B1u);
            h ^= h >> 15;
            h = unchecked(h * 0x2C1B3C6Du);
            h ^= h >> 12;
            return h / 4294967296.0;
        }

        private double Value(double x, double z, double step, int octave)
        {
            double fx = x / step, fz = z / step, x0 = Math.Floor(fx), z0 = Math.Floor(fz), u = Smooth(fx - x0), v = Smooth(fz - z0);
            int ix = (int)x0, iz = (int)z0;
            double low = Lattice(ix, iz, octave), up = Lattice(ix, iz + 1, octave);
            low += (Lattice(ix + 1, iz, octave) - low) * u;
            up += (Lattice(ix + 1, iz + 1, octave) - up) * u;
            return low + (up - low) * v;
        }

        // Through the quantile table: uniform, so that "under s" is a share s of the ground.
        private static double Uniform(double[] table, double value)
        {
            if (value <= table[0]) return 0;
            if (value >= table[Quantiles]) return 1;
            int low = 0, high = Quantiles;
            while (high - low > 1)
            {
                int mid = (low + high) / 2;
                if (table[mid] <= value) low = mid;
                else high = mid;
            }
            double wide = table[high] - table[low];
            return (low + (wide > 0 ? (value - table[low]) / wide : 0)) / Quantiles;
        }

        internal static double Distance(double x, double z)
        {
            double dx = x - GooPlan.PlantX, dz = z - GooPlan.PlantZ;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        internal double Share(double d)
        {
            int last = Far.Length - 1;
            double share = Green[last];
            for (int i = 1; i <= last; i++)
                if (d < Far[i])
                {
                    share = Green[i - 1] + (Green[i] - Green[i - 1]) * Math.Max(0, d - Far[i - 1]) / (Far[i] - Far[i - 1]);
                    break;
                }
            return Math.Min(_most, share * _by);
        }

        internal double Noise(double x, double z) =>
            Uniform(_noise, CoarseShare * Value(x, z, Coarse, 0) + (1 - CoarseShare) * Value(x, z, Fine, 1));

        /// <summary>The fine octave by itself.</summary>
        internal double Patch(double x, double z) => Uniform(_patch, Value(x, z, Fine, 1));

        /// <summary>The term the cover adds to the pool's field; goo is where it is 0.5 or more.</summary>
        internal double Field(double x, double z, double level)
        {
            if (level <= 0) return 0;
            double over = (Share(Distance(x, z)) * level - Noise(x, z)) * Gain;
            double field = Math.Max(0, Math.Min(Most, 0.5 + over));
            if (over <= 0) return field;
            // The thick domes, faded in from the blob's rim so that the field has no step.
            double patch = Patch(x, z);
            if (patch < PatchUnder) field += PatchHigh * Smooth((PatchUnder - patch) / PatchSoft) * Smooth(over);
            return field;
        }

        /// <summary>Slippery here: the covered ground's thick patches.</summary>
        internal bool Deep(double x, double z, double level) =>
            level > 0 && Share(Distance(x, z)) * level > Noise(x, z) && Patch(x, z) < PatchUnder;

        /// <summary>Seconds after the blow that the goo reaches so far from the plant.</summary>
        internal static double Arrive(double d) => d / Speed;

        /// <summary>0 to 1. <paramref name="left"/>: the share of the bar's goo still lying.</summary>
        internal static double Level(double sinceBlow, double d, double left)
        {
            double arrived = Math.Max(0, Math.Min(1, (sinceBlow - Arrive(d)) / Rise));
            if (left >= 1) return arrived;
            return left <= 0 ? 0 : arrived * Math.Pow(left, LeftPower);
        }

        internal static int Step(double level) => (int)(level * Steps + 0.5);

        // ------------------------------------------------------------------ the mopped store

        /// <summary>A wipe on one tile's 16 x 16 nodes, a metre apart from its corner: <paramref name="left"/> (255 all there)
        /// loses <paramref name="amount"/> within <paramref name="radius"/> of the place, flat, and 2 m up or down where
        /// <paramref name="high"/> (may be null) knows the node's height. True when something was taken;
        /// <paramref name="redraw"/> when a node passed a multiple of 64.</summary>
        internal static bool Take(byte[] left, float[] high, int tx, int tz, double x, double y, double z, double radius, int amount,
                                  out bool redraw)
        {
            redraw = false;
            bool took = false;
            double ox = tx * PoolRules.Tile, oz = tz * PoolRules.Tile;
            int i0 = Math.Max(0, (int)Math.Ceiling(x - radius - ox)), i1 = Math.Min(15, (int)Math.Floor(x + radius - ox));
            int j0 = Math.Max(0, (int)Math.Ceiling(z - radius - oz)), j1 = Math.Min(15, (int)Math.Floor(z + radius - oz));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    int node = j * 16 + i, was = left[node];
                    double dx = ox + i - x, dz = oz + j - z;
                    if (was == 0 || dx * dx + dz * dz > radius * radius) continue;
                    // A height not known (NaN) is not a reason to leave it.
                    if (high != null && Math.Abs(high[node] - y) > 2) continue;
                    int now = Math.Max(0, was - amount);
                    left[node] = (byte)now;
                    took = true;
                    if ((was + Redrawn - 1) / Redrawn != (now + Redrawn - 1) / Redrawn) redraw = true;
                }
            return took;
        }

        // ------------------------------------------------------------------ the far layer's cut

        internal const int FarCells = 16, FarSide = FarCells + 1, FarMostVertices = FarCells * FarCells * 6;
        internal const double FarCell = 8, FarUp = 0.3, FarSpread = 6;

        private static readonly int[] RoundI = { 0, 0, 1, 1 }, RoundJ = { 0, 1, 1, 0 };

        /// <summary>A far tile's sheet: marching squares over its 17 x 17 nodes (field and height, x by x), one fan a cell,
        /// no vertex shared, no skirt. A cell is left out when it is in <paramref name="skip"/> (256, the near tiles draw it),
        /// a corner has no height (NaN) or its heights differ by more than 6 m. Points come from the tile's corner, three a
        /// vertex. The arrays hold <see cref="FarMostVertices"/>.</summary>
        internal static void CutFar(double[] f, double[] high, bool[] skip, float[] points, float[] uv, int[] triangles,
                                    out int vertices, out int indices)
        {
            vertices = indices = 0;
            for (int j = 0; j < FarCells; j++)
                for (int i = 0; i < FarCells; i++)
                {
                    if (skip != null && skip[j * FarCells + i]) continue;
                    int in_ = 0;
                    double low = double.MaxValue, top = double.MinValue;
                    bool known = true;
                    for (int k = 0; k < 4; k++)
                    {
                        int node = (j + RoundJ[k]) * FarSide + i + RoundI[k];
                        double h = high[node];
                        if (double.IsNaN(h)) { known = false; break; }
                        low = Math.Min(low, h);
                        top = Math.Max(top, h);
                        if (f[node] >= 0.5) in_++;
                    }
                    if (!known || in_ == 0 || top - low > FarSpread) continue;
                    int first = vertices;
                    for (int k = 0; k < 4; k++)
                    {
                        int next = (k + 1) % 4;
                        int ai = i + RoundI[k], aj = j + RoundJ[k], bi = i + RoundI[next], bj = j + RoundJ[next];
                        int a = aj * FarSide + ai, b = bj * FarSide + bi;
                        if (f[a] >= 0.5) FarVertex(points, uv, ref vertices, ai * FarCell, high[a], aj * FarCell, f[a]);
                        if (f[a] >= 0.5 == f[b] >= 0.5) continue;
                        double t = Math.Max(0.02, Math.Min(0.98, (0.5 - f[a]) / (f[b] - f[a])));
                        FarVertex(points, uv, ref vertices, (ai + (bi - ai) * t) * FarCell, high[a] + (high[b] - high[a]) * t,
                                  (aj + (bj - aj) * t) * FarCell, 0.5);
                    }
                    for (int k = 2; k < vertices - first; k++)
                    {
                        triangles[indices++] = first;
                        triangles[indices++] = first + k - 1;
                        triangles[indices++] = first + k;
                    }
                }
        }

        private static void FarVertex(float[] points, float[] uv, ref int vertices, double x, double y, double z, double field)
        {
            points[3 * vertices] = (float)x;
            points[3 * vertices + 1] = (float)(y + FarUp);
            points[3 * vertices + 2] = (float)z;
            uv[vertices++] = (float)(1 - Math.Max(0, Math.Min(1, (field - 0.5) / PoolRules.RimDepth)));
        }
    }
}
