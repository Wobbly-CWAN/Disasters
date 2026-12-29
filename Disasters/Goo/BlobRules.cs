using System;

namespace Disasters.Goo
{
    /// <summary>The cover's pieces (plan-goo-10 2.1): small rounded domes with a lobed outline, each on the plane of what is
    /// under it. Where they may go comes from the leak's seed and a 4 m grid of sites, jittered; what fits there the caller
    /// finds with rays. No Unity types; nothing is allocated after the tables.</summary>
    internal static class BlobRules
    {
        internal const int Big = 0, Small = 1, Dab = 2, Kinds = 3;
        /// <summary>A tile's sites along a side, the sites in it, the pieces at most (four a site and its filler).</summary>
        internal const int Side = 4, Sites = Side * Side, MostPieces = Sites * 5;
        internal const int Spokes = 12, CoarseSpokes = 8, MostRim = 8;
        /// <summary>Vertices and indices a tile's mesh holds at most (the bubbles of session 2 included).</summary>
        internal const int MostVertices = MostPieces * 51, MostIndices = MostPieces * 84 * 3;
        private const double SiteStep = 4;
        /// <summary>Spoke lengths are this and up to 1 of the piece's radius; a rim lies this far under the plane.</summary>
        private const double SpokeLeast = 0.78, Sunk = 0.04;
        /// <summary>Flatter than this, the surface's up part, or no piece: 60 degrees, goo lies on rock too.</summary>
        internal const double LeastUp = 0.5;

        // By kind. Not const, for tuning.
        internal static double[] RadiusLeast = { 3.0, 1.5, 0.8 }, RadiusMost = { 4.8, 2.6, 1.4 };
        /// <summary>How far off its plane the ground under a piece may lie. The piece is made so much thicker and its rim
        /// so much deeper as the ground under it is off (<see cref="Piece.Lift"/>), so neither shows.</summary>
        internal static double[] Tolerance = { 0.30, 0.20, 0.10 };
        internal static int[] Rim = { 8, 6, 4 };
        /// <summary>How far a big's middle lies from its cell's and a small's from its quarter's, each way, at most.</summary>
        internal static double BigJitter = 1.8, SmallJitter = 0.9;
        /// <summary>The largest radius there is: who may hold a point.</summary>
        internal const double Reaches = 5;

        internal struct Piece
        {
            internal float X, Y, Z, Nx, Ny, Nz, R, Noise, Lift;
            internal double Far;
            internal uint Bits;
            internal byte Kind, Slot;
            internal bool Deep;
        }

        private static double Unit(uint seed, int sx, int sz, int salt) =>
            CoverRules.Hash(unchecked(seed + (uint)(salt + 1) * 0x7F4A7C15u), sx, sz) / 4294967296.0;

        /// <summary>A piece's middle, radius and look bits. <paramref name="site"/> 0 to 15 in the tile;
        /// <paramref name="quarter"/> 0 to 3 for a small and its dab, which share their middle.</summary>
        internal static void Place(uint seed, int tx, int tz, int site, int kind, int quarter, out double x, out double z,
                                   out double r, out uint bits)
        {
            int sx = tx * Side + site % Side, sz = tz * Side + site / Side;
            bool big = kind == Big;
            double cx = (sx + 0.5) * SiteStep, cz = (sz + 0.5) * SiteStep, jitter = big ? BigJitter : SmallJitter;
            if (!big)
            {
                cx += (quarter & 1) == 0 ? -SiteStep / 4 : SiteStep / 4;
                cz += quarter < 2 ? -SiteStep / 4 : SiteStep / 4;
            }
            int place = big ? 0 : 1 + quarter, look = big ? 0 : 1 + quarter + (kind == Dab ? 4 : 0);
            x = cx + (2 * Unit(seed, sx, sz, 4 * place) - 1) * jitter;
            z = cz + (2 * Unit(seed, sx, sz, 4 * place + 1) - 1) * jitter;
            r = RadiusLeast[kind] + (RadiusMost[kind] - RadiusLeast[kind]) * Unit(seed, sx, sz, 40 + look);
            bits = (uint)(Unit(seed, sx, sz, 60 + look) * 4294967296.0);
        }

        /// <summary>A filler's middle, radius and bits: a small at the far corner of the site's cell, where four bigs
        /// leave a hole when they lie away from it.</summary>
        internal static void PlaceFill(uint seed, int tx, int tz, int site, out double x, out double z, out double r, out uint bits)
        {
            int sx = tx * Side + site % Side, sz = tz * Side + site / Side;
            x = (sx + 1) * SiteStep + (2 * Unit(seed, sx, sz, 20) - 1) * SmallJitter;
            z = (sz + 1) * SiteStep + (2 * Unit(seed, sx, sz, 21) - 1) * SmallJitter;
            r = RadiusLeast[Small] + (RadiusMost[Small] - RadiusLeast[Small]) * Unit(seed, sx, sz, 50);
            bits = (uint)(Unit(seed, sx, sz, 70) * 4294967296.0);
        }

        private static double Bit(uint bits, int k) => CoverRules.Hash(bits, k, 17) / 4294967296.0;

        /// <summary>The turn of a piece's spokes round its normal.</summary>
        internal static double Turn(uint bits) => 2 * Math.PI * Bit(bits, 97);

        /// <summary>Two axes in the plane of a normal (of length 1).</summary>
        internal static void Basis(double nx, double ny, double nz, out double ux, out double uy, out double uz,
                                   out double vx, out double vy, out double vz)
        {
            // n x (0, 0, 1), or the x axis when that is short.
            ux = ny;
            uy = -nx;
            uz = 0;
            double length = Math.Sqrt(ux * ux + uy * uy);
            if (length < 0.1)
            {
                ux = 1;
                uy = 0;
            }
            else
            {
                ux /= length;
                uy /= length;
            }
            vx = ny * uz - nz * uy;
            vy = nz * ux - nx * uz;
            vz = nx * uy - ny * ux;
        }

        /// <summary>The plane under a piece: <paramref name="hits"/> is the middle's hit and then the rim's, in order round,
        /// three numbers each. False when it is steeper than 45 degrees or a point lies further than
        /// <paramref name="tolerance"/> off it. The place returned is the middle put onto the plane.</summary>
        internal static bool Fit(double[] hits, int count, double tolerance, out double nx, out double ny, out double nz,
                                 out double px, out double py, out double pz) =>
            Fit(hits, count, tolerance, out nx, out ny, out nz, out px, out py, out pz, out _);

        /// <summary>The same, and how far the furthest point lies off the plane.</summary>
        internal static bool Fit(double[] hits, int count, double tolerance, out double nx, out double ny, out double nz,
                                 out double px, out double py, out double pz, out double worst)
        {
            nx = ny = nz = 0;
            worst = 0;
            double cx = hits[0], cy = hits[1], cz = hits[2], mx = 0, my = 0, mz = 0;
            px = cx;
            py = cy;
            pz = cz;
            for (int i = 0; i < count; i++)
            {
                mx += hits[3 * i];
                my += hits[3 * i + 1];
                mz += hits[3 * i + 2];
            }
            mx /= count;
            my /= count;
            mz /= count;
            int rim = count - 1;
            for (int k = 0; k < rim; k++)
            {
                int a = 3 * (1 + k), b = 3 * (1 + (k + 1) % rim);
                double ax = hits[a] - cx, ay = hits[a + 1] - cy, az = hits[a + 2] - cz;
                double bx = hits[b] - cx, by = hits[b + 1] - cy, bz = hits[b + 2] - cz;
                nx += ay * bz - az * by;
                ny += az * bx - ax * bz;
                nz += ax * by - ay * bx;
            }
            double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (!(length > 1e-9)) return false;
            if (ny < 0) length = -length;
            nx /= length;
            ny /= length;
            nz /= length;
            double off = (cx - mx) * nx + (cy - my) * ny + (cz - mz) * nz;
            px = cx - off * nx;
            py = cy - off * ny;
            pz = cz - off * nz;
            if (ny < LeastUp) return false;
            for (int i = 0; i < count; i++)
                worst = Math.Max(worst, Math.Abs((hits[3 * i] - mx) * nx + (hits[3 * i + 1] - my) * ny + (hits[3 * i + 2] - mz) * nz));
            return worst <= tolerance;
        }

        // The mopped byte in eighths: 0 to 1.
        private static double Left(byte[] left, int slot) => left == null ? 1 : (left[slot] + 31) / 32 / 8.0;

        /// <summary>A tile's or a panel's mopped bytes, nothing wiped yet.</summary>
        internal static void Full(byte[] left)
        {
            for (int i = 0; i < left.Length; i++) left[i] = 255;
        }

        /// <summary>The piece is there at this level: the sheet's rule, at the piece's middle.</summary>
        internal static bool Shown(in Piece p, CoverRules rules, double level) => level > 0 && rules.Share(p.Far) * level > p.Noise;

        /// <summary>A piece's radius as drawn, as a part of its R; 0 when it is mopped away.</summary>
        internal static double Scale(in Piece p, double level, byte[] left)
        {
            double m = Left(left, p.Slot);
            // Mopped or hosed it shrinks and, flatter still (Height), goes into the ground.
            return m <= 0 ? 0 : (0.55 + 0.45 * level) * (0.35 + 0.65 * m);
        }

        /// <summary>A piece's thickness as drawn.</summary>
        internal static double Height(in Piece p, byte[] left) =>
            SplatShape.Height(p.R) * (0.85 + 0.4 * Bit(p.Bits, 98)) * (p.Deep ? 1.5 : 1) * (0.1 + 0.9 * Left(left, p.Slot));

        /// <summary>The ramp inside a mass: the darker green of a pool's middle.</summary>
        internal const double BodyU = 0;
        // Rings from the rim inwards: how far out, how high, the ramp's u, the normal's parts along the plane's and outwards.
        // Only the rim and the ring next to it are light.
        private static readonly double[] RingOut = { 1.0, 0.88, 0.62 }, RingUp = { 0, 0.5, 0.9 }, RingU = { 1.0, 0.86, BodyU },
            RingN = { 0.35, 0.75, 0.96 }, RingSide = { 0.94, 0.66, 0.28 };
        private static readonly double[] CoarseOut = { 1.0, 0.75 }, CoarseUp = { 0, 0.8 }, CoarseU = { 1.0, 0.8 },
            CoarseN = { 0.35, 0.86 }, CoarseSide = { 0.94, 0.51 };
        private static readonly double[] Fine_ = Directions(Spokes), Coarse_ = Directions(CoarseSpokes);
        private static readonly double[] Lobe = new double[Spokes];
        /// <summary>Two pieces lie on one another, and share an outline, at this dot of their normals and this far off the
        /// other's plane.</summary>
        private const double OnePlane = 0.7, OnePlaneOff = 0.6;
        /// <summary>Pieces of the tiles round about that one mesh takes into account, at most.</summary>
        internal const int MostBeside = MostPieces * 5;
        private const int MostHeld = MostPieces + MostBeside;
        // A tile's pieces as they are drawn, then its neighbours': radius (0 when not there), the spokes' lengths, the plane's
        // axes, the turn.
        private static readonly double[] Drawn = new double[MostHeld], Lengths = new double[MostHeld * Spokes],
            Axes = new double[MostHeld * 6], Turned = new double[MostHeld * 2];
        private static readonly int[] Near = new int[MostHeld];
        internal static readonly Piece[] Others = new Piece[MostBeside];
        internal static readonly double[] OtherRadius = new double[MostBeside];
        private static int _others;

        /// <summary>The shown pieces of a tile beside the one whose corner is (<paramref name="ox"/>, <paramref name="oz"/>) that
        /// may reach into its pieces: taken into account by the next <see cref="Emit"/> or <see cref="MergeRules.Emit"/>, and by no
        /// later one.</summary>
        internal static void Beside(Piece[] pieces, int count, CoverRules rules, double level, double ox, double oz, int landed = 0xffff)
        {
            for (int i = 0; i < count && _others < MostBeside; i++)
            {
                ref readonly var p = ref pieces[i];
                double scale = (landed >> (p.Slot >> 2) & 1) != 0 && Shown(p, rules, level) ? Scale(p, level, null) : 0;
                if (scale <= 0) continue;
                // A tile's own pieces end this far past its sides at most.
                double radius = p.R * scale, past = radius + Reaches + 1;
                if (p.X < ox - past || p.X > ox + 16 + past || p.Z < oz - past || p.Z > oz + 16 + past) continue;
                Others[_others] = p;
                OtherRadius[_others++] = radius;
            }
        }

        /// <summary>How many <see cref="Beside"/> took into <see cref="Others"/>; the next call starts from none.</summary>
        internal static int TakeBeside()
        {
            int taken = _others;
            _others = 0;
            return taken;
        }

        // The outline of a piece as drawn, for those who look whether they are inside it.
        private static void Outline(int i, in Piece p, double radius, int n)
        {
            Drawn[i] = radius;
            if (radius <= 0) return;
            double turn = Turn(p.Bits);
            Turned[2 * i] = Math.Cos(turn);
            Turned[2 * i + 1] = Math.Sin(turn);
            Basis(p.Nx, p.Ny, p.Nz, out Axes[6 * i], out Axes[6 * i + 1], out Axes[6 * i + 2], out Axes[6 * i + 3],
                  out Axes[6 * i + 4], out Axes[6 * i + 5]);
            for (int k = 0; k < n; k++) Lobe[k] = SpokeLeast + (1 - SpokeLeast) * Bit(p.Bits, k);
            for (int k = 0; k < n; k++) Lengths[i * Spokes + k] = (Lobe[(k + n - 1) % n] + 2 * Lobe[k] + Lobe[(k + 1) % n]) / 4;
        }

        private static double[] Directions(int n)
        {
            var at = new double[2 * n];
            for (int k = 0; k < n; k++)
            {
                at[2 * k] = Math.Cos(2 * Math.PI * k / n);
                at[2 * k + 1] = Math.Sin(2 * Math.PI * k / n);
            }
            return at;
        }

        /// <summary>The shown pieces as one mesh, from the tile's corner (<paramref name="ox"/>, <paramref name="oz"/>; heights
        /// as in the world), into the caller's arrays. <paramref name="left"/> may be null.</summary>
        internal static void Emit(Piece[] pieces, int count, CoverRules rules, double level, byte[] left, bool coarse, double ox,
                                  double oz, float[] points, float[] normals, float[] uv, int[] triangles,
                                  out int vertices, out int indices, int landed = 0xffff)
        {
            vertices = indices = 0;
            int n = coarse ? CoarseSpokes : Spokes, rings = coarse ? 2 : 3;
            double[] directions = coarse ? Coarse_ : Fine_, ringOut = coarse ? CoarseOut : RingOut, ringUp = coarse ? CoarseUp : RingUp,
                ringU = coarse ? CoarseU : RingU, ringN = coarse ? CoarseN : RingN, ringSide = coarse ? CoarseSide : RingSide;
            for (int i = 0; i < count; i++)
            {
                ref readonly var p = ref pieces[i];
                double scale = (landed >> (p.Slot >> 2) & 1) != 0 && Shown(p, rules, level) ? Scale(p, level, left) : 0;
                Outline(i, p, scale > 0 ? p.R * scale : 0, n);
            }
            int held = count + _others;
            for (int i = 0; i < _others; i++) Outline(count + i, Others[i], OtherRadius[i], n);
            _others = 0;
            for (int i = 0; i < count; i++)
            {
                if (Drawn[i] <= 0) continue;
                ref readonly var p = ref pieces[i];
                double radius = Drawn[i], high = Height(p, left) + p.Lift, cos = Turned[2 * i], sin = Turned[2 * i + 1];
                double ux = Axes[6 * i], uy = Axes[6 * i + 1], uz = Axes[6 * i + 2], vx = Axes[6 * i + 3], vy = Axes[6 * i + 4], vz = Axes[6 * i + 5];
                // Who may hold one of its points.
                int near = 0;
                for (int j = 0; j < held; j++)
                {
                    if (j == i || Drawn[j] <= 0) continue;
                    ref readonly var q = ref (j < count ? ref pieces[j] : ref Others[j - count]);
                    double dx = q.X - p.X, dy = q.Y - p.Y, dz = q.Z - p.Z, reach = radius + Drawn[j] + OnePlaneOff;
                    if (dx * dx + dy * dy + dz * dz < reach * reach && p.Nx * q.Nx + p.Ny * q.Ny + p.Nz * q.Nz > OnePlane) Near[near++] = j;
                }
                int first = vertices;
                double mx = p.X - ox, my = p.Y, mz = p.Z - oz;
                for (int ring = 0; ring < rings; ring++)
                    for (int k = 0; k < n; k++)
                    {
                        double a = Lengths[i * Spokes + k];
                        double dc = directions[2 * k], ds = directions[2 * k + 1], c = dc * cos - ds * sin, s = dc * sin + ds * cos;
                        double wx = ux * c + vx * s, wy = uy * c + vy * s, wz = uz * c + vz * s;
                        double reach = radius * a * ringOut[ring], up = ring == 0 ? -Sunk - p.Lift : ringUp[ring] * high;
                        double u = Joined(pieces, count, near, n, p.X + wx * reach, p.Y + wy * reach, p.Z + wz * reach, ringU[ring]);
                        Vertex(points, normals, uv, ref vertices, mx + wx * reach + p.Nx * up, my + wy * reach + p.Ny * up,
                               mz + wz * reach + p.Nz * up, p.Nx * ringN[ring] + wx * ringSide[ring],
                               p.Ny * ringN[ring] + wy * ringSide[ring], p.Nz * ringN[ring] + wz * ringSide[ring], u);
                    }
                int middle = vertices;
                Vertex(points, normals, uv, ref vertices, mx + p.Nx * high, my + p.Ny * high, mz + p.Nz * high, p.Nx, p.Ny, p.Nz,
                       Joined(pieces, count, near, n, p.X, p.Y, p.Z, BodyU));
                for (int ring = 0; ring < rings; ring++)
                    for (int k = 0; k < n; k++)
                    {
                        int next = (k + 1) % n, a = first + ring * n + k, b = first + ring * n + next;
                        if (ring == rings - 1)
                        {
                            triangles[indices++] = middle;
                            triangles[indices++] = a;
                            triangles[indices++] = b;
                            continue;
                        }
                        int c = a + n, d = b + n;
                        triangles[indices++] = a;
                        triangles[indices++] = b;
                        triangles[indices++] = c;
                        triangles[indices++] = b;
                        triangles[indices++] = d;
                        triangles[indices++] = c;
                    }
            }
        }

        // Light on the outline of a mass only: the ramp at a point is the least of its own and of every piece that lies there
        // and holds the point, so it goes by the point's depth in all of them together. The others count by the finer rings
        // however this tile is drawn: the coarse ones would stay half lit far inside.
        private static double Joined(Piece[] pieces, int count, int near, int n, double x, double y, double z, double u)
        {
            for (int m = 0; m < near; m++)
            {
                int j = Near[m];
                ref readonly var q = ref (j < count ? ref pieces[j] : ref Others[j - count]);
                double dx = x - q.X, dy = y - q.Y, dz = z - q.Z;
                if (Math.Abs(dx * q.Nx + dy * q.Ny + dz * q.Nz) > OnePlaneOff) continue;
                double a = dx * Axes[6 * j] + dy * Axes[6 * j + 1] + dz * Axes[6 * j + 2];
                double b = dx * Axes[6 * j + 3] + dy * Axes[6 * j + 4] + dz * Axes[6 * j + 5];
                double along = a * Turned[2 * j] + b * Turned[2 * j + 1], across = b * Turned[2 * j] - a * Turned[2 * j + 1];
                double away = Math.Sqrt(along * along + across * across);
                if (away >= Drawn[j]) continue;
                double turns = Math.Atan2(across, along) / (2 * Math.PI) * n;
                if (turns < 0) turns += n;
                int k = (int)turns;
                double part = turns - k;
                k %= n;
                double length = Lengths[j * Spokes + k] * (1 - part) + Lengths[j * Spokes + (k + 1) % n] * part;
                double t = away / (Drawn[j] * length);
                if (t >= 1) continue;
                int ring = 1;
                while (ring < RingOut.Length && t < RingOut[ring]) ring++;
                double inner = ring < RingOut.Length ? RingOut[ring] : 0, at = ring < RingOut.Length ? RingU[ring] : BodyU;
                u = Math.Min(u, at + (RingU[ring - 1] - at) * (t - inner) / (RingOut[ring - 1] - inner));
            }
            return u;
        }

        private static void Vertex(float[] points, float[] normals, float[] uv, ref int vertices, double x, double y, double z,
                                   double nx, double ny, double nz, double u)
        {
            int at = 3 * vertices;
            points[at] = (float)x;
            points[at + 1] = (float)y;
            points[at + 2] = (float)z;
            double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            normals[at] = (float)(nx / length);
            normals[at + 1] = (float)(ny / length);
            normals[at + 2] = (float)(nz / length);
            uv[vertices++] = (float)u;
        }

        /// <summary>The point is on the piece: within 0.6 m of its plane and inside 0.85 of its radius, measured in the plane.</summary>
        internal static bool Holds(in Piece p, double x, double y, double z, double scale)
        {
            double dx = x - p.X, dy = y - p.Y, dz = z - p.Z, off = dx * p.Nx + dy * p.Ny + dz * p.Nz;
            if (!(Math.Abs(off) <= 0.6)) return false;
            double within = 0.85 * p.R * scale;
            return dx * dx + dy * dy + dz * dz - off * off <= within * within;
        }

        /// <summary>A wipe: every piece whose middle is within R + radius of the place, in the plane, and 1 m off
        /// it loses part of its byte. <paramref name="redraw"/> when one passed a multiple of 32.</summary>
        internal static bool Take(Piece[] pieces, int count, byte[] left, double x, double y, double z, double radius, int amount,
                                  out bool redraw)
        {
            redraw = false;
            bool took = false;
            for (int i = 0; i < count; i++)
            {
                ref readonly var p = ref pieces[i];
                double dx = x - p.X, dy = y - p.Y, dz = z - p.Z, off = dx * p.Nx + dy * p.Ny + dz * p.Nz, reach = p.R + radius;
                int was = left[p.Slot];
                if (was == 0 || !(Math.Abs(off) <= 1) || dx * dx + dy * dy + dz * dz - off * off > reach * reach) continue;
                int now = Math.Max(0, was - (int)Math.Max(1, amount * Math.Min(1, radius * radius / (p.R * p.R))));
                left[p.Slot] = (byte)now;
                took = true;
                if ((was + 31) / 32 != (now + 31) / 32) redraw = true;
            }
            return took;
        }
    }
}
