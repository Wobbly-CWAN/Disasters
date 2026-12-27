using System;
using System.Collections.Generic;

namespace Disasters.Weather
{
    /// <summary>One filled sheet of sea, relative to its centre on the sea's level. Plain arrays, made once.</summary>
    internal sealed class WaveSheet
    {
        internal readonly float[] Positions = new float[WaveGrid.Points * 3], Normals = new float[WaveGrid.Points * 3],
            Uv = new float[WaveGrid.Points * 2];
        // Where each wave is in its round, for the fill.
        internal readonly double[] Turned = new double[SeaShape.Turned], ChopTurned = new double[4];
        internal readonly byte[] Colours = new byte[WaveGrid.Points * 4];

        // The near points only, from here on: by picture (WaveLay's numbers) its coordinates, patches and opacity, set for the
        // points of that picture's own mesh; then the drawn white.
        internal readonly float[][] Uv4 = Four<float>(2), Patch = Four<float>(1);
        internal readonly byte[][] Alpha = Four<byte>(1);
        internal readonly byte[] White = new byte[WaveGrid.NearPoints];
        internal float[] LaceUv => Uv4[WaveLay.Lace];
        internal byte[] LaceAlpha => Alpha[WaveLay.Lace];
        /// <summary>Fills since the drifting patches were worked out.</summary>
        internal int Drifted;

        private static T[][] Four<T>(int each) => new[]
        {
            new T[WaveGrid.NearPoints * each], new T[WaveGrid.NearPoints * each],
            new T[WaveGrid.NearPoints * each], new T[WaveGrid.NearPoints * each],
        };
        internal readonly WaveFoam Foam = new WaveFoam();
        // Every point's place in the world and the water's depth there, for the same centre.
        internal readonly double[] Wx = new double[WaveGrid.Points], Wz = new double[WaveGrid.Points];
        internal readonly ShorePoint[] Place = new ShorePoint[WaveGrid.Points];
        // By point near land or in shallow water: the ground over the sea's level; NoGround elsewhere.
        internal readonly float[] Ground = new float[WaveGrid.Points];
        /// <summary>The <see cref="ShoreMap.Version"/> those were worked out with.</summary>
        internal int Waterline = -1;
        // By point, while a surge's water is there: how far over the sea's level it has the surface, and whether any is set.
        internal readonly float[] Lift = new float[WaveGrid.Points];
        internal bool Lifted;
        // With it: what is left of the storm's waves, and whether the point is pulled under the ground, the strip being there.
        internal readonly double[] Calm = new double[WaveGrid.Points];
        internal readonly bool[] Hidden = new bool[WaveGrid.Points];
        /// <summary>The centre the places, coordinates and patches were worked out for: they depend on the place alone.</summary>
        internal double LaidX = double.NaN, LaidZ = double.NaN, LaidLevel = double.NaN;
        /// <summary>Whether the last fill worked them out again.</summary>
        internal bool Relaid;
    }

    /// <summary>Unity's fog as it is set for a camera. The crest layer's shader has none of its own.</summary>
    internal struct WaveFog
    {
        internal const int None = 0, Linear = 1, Exponential = 2, ExponentialSquared = 3;
        /// <summary>One of the above; Unity's <c>FogMode</c> numbers.</summary>
        internal int Mode;
        internal double Start, End, Density;
        /// <summary>Its colour.</summary>
        internal double R, G, B;

        /// <summary>How much of a thing at this distance still shows.</summary>
        internal double Factor(double distance)
        {
            double f = Mode == Linear ? (End - distance) / Math.Max(End - Start, 0.01)
                     : Mode == Exponential ? Math.Exp(-Density * distance)
                     : Mode == ExponentialSquared ? Math.Exp(-Density * distance * Density * distance) : 1;
            return f < 0 ? 0 : f > 1 ? 1 : f;
        }
    }

    /// <summary>What one fill of the mesh needs to know beside the sea itself.</summary>
    internal struct WaveLook
    {
        /// <summary>The sea's height; 0 by day to 1 at night.</summary>
        internal double H, Night;
        /// <summary>The sea's level as the job was made; 0 for the flat one.</summary>
        internal double Level;
        /// <summary>The surge as the job was made; null without one.</summary>
        internal SurgeNow Surge;
        /// <summary>The front's strip filled for the same moment and eye; null hides nothing.</summary>
        internal WaveStrip Strip;
        internal double Ripples, Foam, Dark;
        /// <summary>The least wind the ripples have, 0 to 1, however low the sea.</summary>
        internal double Keep;
        /// <summary>The camera's height in pixels over twice the tangent of half its view.</summary>
        internal double Focal;
        /// <summary>Seconds since this camera's last fill.</summary>
        internal double Dt;
        /// <summary>The eye in the world; y over the sea's level.</summary>
        internal V3 Eye;
        /// <summary>0 to 1: how far the water before the camera is kept under it.</summary>
        internal double Dry;
        internal WaveFog Fog;
        /// <summary>Where players, held boats and this camera are: a surge's lip folds into foam near them.</summary>
        internal V3[] People;
        internal int PeopleCount;
        /// <summary>The foam's pictures aren't up yet.</summary>
        internal bool Bare;
    }

    /// <summary>One picture's part of the near mesh: only as far out as the picture is seen.</summary>
    internal sealed class WaveLayer
    {
        /// <summary>The mesh points it uses, and the ends of the edges its border points lie on.</summary>
        internal int[] Points;
        /// <summary>Indices into <see cref="Points"/>, the farthest first.</summary>
        internal int[] Triangles;
    }

    /// <summary>The sea mesh round a camera: rings of cells from 1.25 m to 80 m out to 2000 m, each on world multiples of its own
    /// cell so that far waves don't jump when the centre moves, then one flat ring to the world's rim.</summary>
    internal static class WaveGrid
    {
        internal const double Cell = 1.25, Rim = 5000;
        // A hidden point's height over the level, and how far from the eye one may be: the strip's front is cut a bit farther.
        private const double HiddenY = -3;
        // Waves fade out toward the last ring's edge, and toward the rim of the world.
        private const double Reach = 2000, EdgeFrom = 0.75 * Reach, EdgeTo = 0.97 * Reach, WorldFade = 4700;
        // A crest this high, measured as -1 in a trough and 1 on a crest, gets a white top.
        private const double CrestAt = 0.85;
        /// <summary>The lowest crest that gets a white top at this wavefoam: lower than <see cref="CrestAt"/> over 1.</summary>
        internal static double Crest(double foam) => Math.Max(0.45, Math.Min(CrestAt, CrestAt - 0.4 * (foam - 1)));

        /// <summary>Where the fog ends over a stormy sea: farther than the game's, never nearer, and well inside the far plane.</summary>
        internal static double FogEnd(double game, double height, double want, double far)
        {
            double target = Math.Min(want, far - 50);
            return target <= game ? game : game + (target - game) * Smooth(4, 10, height);
        }

        // The game's fog hides everything beyond its end.
        private const double PastFog = 1.1;
        // The water before a camera stays under the eye: this far under it close by, rising with the distance.
        private const double Under = 0.6, Rise = 0.8, From = 2;
        // The mesh's own picture coordinates, stretched along the crests, for the game's sea material.
        private const double TextureAlong = 14, TextureAcross = 5;
        // In units of the finest cell: the cell, and the squares it lies between.
        private static readonly (int Size, int From, int To)[] Rings =
            { (1, 0, 16), (2, 16, 32), (4, 32, 72), (8, 72, 192), (16, 192, 384), (32, 384, 768), (64, 768, 1600) };

        /// <summary>Point offsets from the centre before each ring's shift; those from <see cref="Inner"/> on are on the rim.</summary>
        private static readonly double[] X, Z, Step, Edge;
        private static readonly int[] Ring, Rows;
        private static readonly bool[] Leans;
        internal static readonly int Inner;
        internal static readonly int Points;
        /// <summary>Clockwise from above, the farthest first: the see-through layers write no depth.</summary>
        internal static readonly int[] Triangles;
        /// <summary>A fine border point between two coarse ones, and those two: it lies on their edge.</summary>
        internal static readonly (int Mid, int A, int B)[] Means;

        // The foam lines are gone 300 m from the eye: the rings out to 480 m carry them, each picture no farther than it shows.
        private const int NearRings = 5;
        // By WaveLay's numbers: where near ripples, far ripples, streaks and foam lines are gone from the eye.
        private static readonly double[] Ends = { 55, 240, 230, 300 };
        // The eye is at most this far from the mesh's centre.
        private const double Off = 8;
        internal static readonly WaveLayer[] Layers = new WaveLayer[4];
        // The chop: four short waves in the picture only, fading out this far.
        private const double ChopFrom = 35, ChopTo = 60;
        private static readonly double[] ChopLength = { 9.4, 7.0, 5.2, 3.9 }, ChopDegrees = { -37, 42, -48, 54 },
                                         ChopPhase = { 1.1, 4.0, 2.6, 5.5 };
        private static readonly double[] ChopK = new double[4], ChopX = new double[4], ChopZ = new double[4];
        /// <summary>By near point and chop wave: how much of it the cell there can draw.</summary>
        private static readonly float[] ChopShare;
        /// <summary>The first points of the mesh, those of the near rings.</summary>
        internal static readonly int NearPoints;

        /// <summary>The cell the waves are weighed for at a point short of the rim.</summary>
        internal static double StepOf(int point) => Step[point];

        /// <summary>The cell this far from the mesh's centre, along x or z, whichever is more.</summary>
        internal static double CellAt(double reach)
        {
            foreach (var (size, _, to) in Rings)
                if (reach < to * Cell) return size * Cell;
            return Rings[Rings.Length - 1].Size * Cell;
        }

        /// <summary>By point, how far the triangles it is a corner of reach along x or z.</summary>
        private static float[] _spans;
        private static float[] Spans => _spans ??= Reaches();

        private static float[] Reaches()
        {
            var reach = new float[Points];
            for (int i = 0; i < Triangles.Length; i += 3)
                for (int a = 0; a < 3; a++)
                    for (int b = 0; b < 3; b++)
                    {
                        int k = Triangles[i + a], n = Triangles[i + b];
                        reach[k] = Math.Max(reach[k], (float)Math.Max(Math.Abs(X[k] - X[n]), Math.Abs(Z[k] - Z[n])));
                    }
            return reach;
        }

        /// <summary>A ring's cell in metres: its points are on multiples of it in the world.</summary>
        internal static double CellOf(int point) => Cell * Rings[Ring[point]].Size;

        static WaveGrid()
        {
            var x = new List<double>();
            var z = new List<double>();
            var rings = new List<int>();
            var ids = new Dictionary<(int, int), int>();
            int ring = 0;
            // A border point belongs to the finer ring, which comes first.
            int Id(int i, int j)
            {
                if (ids.TryGetValue((i, j), out int id)) return id;
                ids[(i, j)] = id = x.Count;
                x.Add(i * Cell);
                z.Add(j * Cell);
                rings.Add(ring);
                return id;
            }
            var triangles = new List<int>();
            var means = new List<(int, int, int)>();
            var corner = new (int I, int J)[4];
            for (ring = 0; ring < Rings.Length; ring++)
            {
                var (size, from, to) = Rings[ring];
                for (int i = -to; i < to; i += size)
                    for (int j = -to; j < to; j += size)
                    {
                        if (i >= -from && i < from && j >= -from && j < from) continue;
                        corner[0] = (i, j);
                        corner[1] = (i, j + size);
                        corner[2] = (i + size, j + size);
                        corner[3] = (i + size, j);
                        // The side that lies on the finer square, if any: its middle point is one of the finer ones.
                        int split = -1, mid = 0;
                        for (int k = 0; from > 0 && k < 4; k++)
                        {
                            var a = corner[k];
                            var b = corner[(k + 1) % 4];
                            int mi = (a.I + b.I) / 2, mj = (a.J + b.J) / 2;
                            if (!(a.I == b.I && Math.Abs(a.I) == from && Math.Abs(mj) < from)
                                && !(a.J == b.J && Math.Abs(a.J) == from && Math.Abs(mi) < from)) continue;
                            split = k;
                            mid = Id(mi, mj);
                            means.Add((mid, Id(a.I, a.J), Id(b.I, b.J)));
                        }
                        int C(int k) => Id(corner[k % 4].I, corner[k % 4].J);
                        if (split >= 0)
                        {
                            for (int k = 1; k <= 3; k++) triangles.AddRange(new[] { mid, C(split + k), C(split + k + 1) });
                            continue;
                        }
                        // A cell that only touches the finer square with a corner is split from there, or it can fold.
                        int first = 0;
                        for (int k = 0; from > 0 && k < 4; k++)
                            if (Math.Abs(corner[k].I) == from && Math.Abs(corner[k].J) == from) first = k;
                        triangles.AddRange(new[] { C(first), C(first + 1), C(first + 2), C(first), C(first + 2), C(first + 3) });
                    }
            }
            ring = Rings.Length - 1;
            Inner = x.Count;
            // Round the far square, clockwise, and the same points pushed out to the rim.
            var (step, _, far_) = Rings[ring];
            var round = new List<(int I, int J)>();
            for (int j = -far_; j < far_; j += step) round.Add((-far_, j));
            for (int i = -far_; i < far_; i += step) round.Add((i, far_));
            for (int j = far_; j > -far_; j -= step) round.Add((far_, j));
            for (int i = far_; i > -far_; i -= step) round.Add((i, -far_));
            foreach (var (i, j) in round)
            {
                x.Add(i * Rim / far_);
                z.Add(j * Rim / far_);
                rings.Add(ring);
            }
            int outer = round.Count;
            for (int k = 0; k < outer; k++)
            {
                int next = (k + 1) % outer;
                int a = Id(round[k].I, round[k].J), b = Id(round[next].I, round[next].J);
                triangles.AddRange(new[] { Inner + k, Inner + next, b, Inner + k, b, a });
            }
            X = x.ToArray();
            Z = z.ToArray();
            Ring = rings.ToArray();
            Points = X.Length;
            Means = means.ToArray();
            while (NearPoints < Inner && Ring[NearPoints] < NearRings) NearPoints++;

            // The cell the waves are weighed for grows smoothly in a ring's outer half, to the next ring's at its border.
            Step = new double[Inner];
            Edge = new double[Inner];
            Rows = new int[Inner];
            Leans = new bool[Inner];
            for (int k = 0; k < Inner; k++)
            {
                var (size, from, to) = Rings[Ring[k]];
                double out_ = Math.Max(Math.Abs(X[k]), Math.Abs(Z[k]));
                Step[k] = size * Cell * (1 + Clamp01(2 * (out_ - from * Cell) / ((to - from) * Cell) - 1));
                Edge[k] = 1 - Smooth(EdgeFrom, EdgeTo, out_);
                Rows[k] = SeaShape.Row(Step[k]);
                Leans[k] = SeaShape.Leans(Step[k]);
            }

            var far = new double[triangles.Count / 3];
            var order = new int[far.Length];
            for (int t = 0; t < far.Length; t++)
            {
                double cx = 0, cz = 0;
                for (int k = 0; k < 3; k++)
                {
                    cx += X[triangles[t * 3 + k]] / 3;
                    cz += Z[triangles[t * 3 + k]] / 3;
                }
                far[t] = -(cx * cx + cz * cz);
                order[t] = t;
            }
            Array.Sort(far, order);
            Triangles = new int[triangles.Count];
            for (int t = 0; t < order.Length; t++)
                for (int k = 0; k < 3; k++) Triangles[t * 3 + k] = triangles[order[t] * 3 + k];

            for (int layer = 0; layer < Layers.Length; layer++) Layers[layer] = Part(Ends[layer] + Off);
            for (int i = 0; i < 4; i++)
            {
                ChopK[i] = 2 * Math.PI / ChopLength[i];
                ChopX[i] = Math.Sin(ChopDegrees[i] * Math.PI / 180);
                ChopZ[i] = Math.Cos(ChopDegrees[i] * Math.PI / 180);
            }
            ChopShare = new float[NearPoints * 4];
            for (int k = 0; k < NearPoints; k++)
                if (Math.Max(Math.Abs(X[k]), Math.Abs(Z[k])) < ChopTo)
                    for (int i = 0; i < 4; i++) ChopShare[k * 4 + i] = (float)Smooth(1.6, 2.8, ChopLength[i] / Step[k]);
        }

        // The triangles of the near rings with a corner this close to the centre, with their points.
        private static WaveLayer Part(double radius)
        {
            var at = new int[NearPoints];
            var points = new List<int>();
            var triangles = new List<int>();
            int Local(int point)
            {
                if (at[point] == 0)
                {
                    points.Add(point);
                    at[point] = points.Count;
                }
                return at[point] - 1;
            }
            for (int t = 0; t < Triangles.Length; t += 3)
            {
                int a = Triangles[t], b = Triangles[t + 1], c = Triangles[t + 2];
                if (a >= NearPoints || b >= NearPoints || c >= NearPoints) continue;
                // A ring's points move by up to half a cell each way for the world's multiples.
                double reach = radius + Cell * Rings[Math.Max(Ring[a], Math.Max(Ring[b], Ring[c]))].Size;
                double Far2(int k) => X[k] * X[k] + Z[k] * Z[k];
                if (Math.Min(Far2(a), Math.Min(Far2(b), Far2(c))) >= reach * reach) continue;
                triangles.Add(Local(a));
                triangles.Add(Local(b));
                triangles.Add(Local(c));
            }
            foreach (var (mid, a, b) in Means)
                if (mid < NearPoints && at[mid] != 0)
                {
                    Local(a);
                    Local(b);
                }
            return new WaveLayer { Points = points.ToArray(), Triangles = triangles.ToArray() };
        }

        /// <summary>The chop at a place: height and slope added, at most 0.37 m high.</summary>
        /// <param name="share">By wave from <paramref name="at"/>: how much of it the mesh can draw there.</param>
        /// <param name="strength">The amplitude times the wave number: 0.09, less on a low or shallow sea.</param>
        /// <param name="turned">How far each wave is in its round, from <see cref="ChopTurns"/>.</param>
        internal static void Chop(double x, double z, double[] turned, float[] share, int at, double strength,
                                  ref double y, ref double gx, ref double gz)
        {
            for (int i = 0; i < 4; i++)
            {
                double w = share == null ? strength : strength * share[at + i];
                if (w <= 0) continue;
                double angle = ChopK[i] * (x * ChopX[i] + z * ChopZ[i]) - turned[i] + ChopPhase[i];
                y += w / ChopK[i] * SeaShape.Wave(angle);
                double slope = w * SeaShape.Wave(angle + Math.PI / 2);
                gx += slope * ChopX[i];
                gz += slope * ChopZ[i];
            }
        }

        internal static void ChopTurns(double t, double[] into)
        {
            for (int i = 0; i < 4; i++) into[i] = Math.IEEERemainder(Math.Sqrt(SeaShape.Gravity * ChopK[i]) * t, 2 * Math.PI);
        }

        /// <summary>The chop's strength for <see cref="Chop"/>: <paramref name="ripples"/> over 1 only strengthens the
        /// pictures, so boats never float off the water.</summary>
        internal static double ChopStrength(double height, double depth, double ripples, double open) =>
            height > 0 ? 0.09 * Smooth(0, 3, height) * Math.Min(1, 0.8 * depth * open / height) * Math.Min(1, ripples) : 0;

        /// <summary>How far the water before a camera is kept under it: 1 above the flat level or above the water, and in a
        /// held boat; 0 for a diver.</summary>
        /// <param name="overFlat">The eye over the game's sea level.</param>
        /// <param name="overWater">The eye over our water where it is.</param>
        internal static double Dry(double overFlat, double overWater, bool aboard) =>
            aboard ? 1 : Math.Max(Smooth(-0.3, 0.2, overFlat), Smooth(-0.3, 0.2, overWater));

        /// <summary>The highest the drawn water may be, over the sea's level, this far from a dry eye.</summary>
        internal static double Lowered(double eyeOver, double distance) => eyeOver - Under + Rise * Math.Max(0, distance - From);

        /// <summary>How much of the game's flat mirror image stays. It slides over high waves, and from under its plane it is
        /// junk.</summary>
        /// <param name="height">The sea's height, dip to crest.</param>
        /// <param name="eyeOver">The camera over the sea's level.</param>
        internal static double Reflection(double height, double eyeOver) => eyeOver < 0.2 ? 0 : 1 - Smooth(0.5, 1.5, height);

        /// <summary>Heights, normals and the crest layer's colours. Touches nothing but its arguments and the depth map.</summary>
        internal static void Fill(WaveSheet sheet, SeaShape sea, double cx, double cz, double t, in WaveLook look)
        {
            float[] p = sheet.Positions, n = sheet.Normals, uv = sheet.Uv;
            byte[] colours = sheet.Colours;
            var fog = look.Fog;
            var eye = look.Eye;
            double[] turned = sheet.Turned;
            SeaShape.Turns(t, turned);
            double fogEnd = fog.Mode == WaveFog.Linear ? fog.End : double.PositiveInfinity,
                   dim = 1 - 0.75 * look.Night, height = sea.Height, high = Smooth(1.2, 3.5, height),
                   storm = 0.34 * Smooth(1, 8, height) * look.Dark, glow = 0.55 * Smooth(2, 6, height);
            // The swells that stand in for what the coarse mesh leaves out.
            double turn0 = Math.IEEERemainder(Swell0.W * t, 2 * Math.PI), turn1 = Math.IEEERemainder(Swell1.W * t, 2 * Math.PI);
            sheet.Foam.Fade(look.Dt);
            sheet.Relaid = cx != sheet.LaidX || cz != sheet.LaidZ;
            if (sheet.Relaid) Laying(sheet, cx, cz);
            var surge = look.Surge;
            // A surge can take the level to 0 and under it.
            double level = surge != null || look.Level != 0 ? look.Level : Sea.Flat;
            bool lifts = surge != null && surge.Left > 0;
            if (lifts) Lift(sheet, surge, t, level, look.Strip);
            else if (sheet.Lifted)
            {
                Array.Clear(sheet.Lift, 0, Points);
                Array.Clear(sheet.Hidden, 0, Points);
                sheet.Lifted = false;
            }
            // Under a surge the depth moves from place to place with every fill.
            if (lifts || sheet.Relaid || level != sheet.LaidLevel || sheet.Waterline != ShoreMap.Version) Deepen(sheet, level, sheet.Relaid);
            // The ripples' and streaks' patches drift with the wind, slowly enough for every 8th fill.
            if (sheet.Relaid || ++sheet.Drifted >= 8) Drift(sheet, t);
            var chopTurned = sheet.ChopTurned;
            ChopTurns(t, chopTurned);
            double wind = Math.Max(Smooth(0.1, 2.5, height), look.Keep), ripples = look.Ripples, crestAt = Crest(look.Foam);
            var stirs = height > 0 ? Stirs.All : null;
            for (int k = 0; k < Points; k++)
            {
                double wx, wz, y = 0, gx = 0, gz = 0, r = 0, g = 0, b = 0, alpha = 0, drawn = 0, lace = 0;
                double near = 0, far = 0, streak = 0;
                wx = sheet.Wx[k];
                wz = sheet.Wz[k];
                double ex = eye.X - wx, ez = eye.Z - wz, away = Math.Sqrt(ex * ex + ez * ez);
                // y, gx and gz are the storm's own until the end of the point, where a surge's are added.
                double lift = sheet.Lift[k], calm = lifts ? sheet.Calm[k] : surge == null ? 1 : surge.Calm(wx, wz, t);
                bool hidden = lifts && sheet.Hidden[k];
                if (k < Inner && !hidden)
                {
                    if (away < PastFog * fogEnd)
                    {
                        ref readonly var place = ref sheet.Place[k];
                        double depth = place.Depth, open = place.Open, lost;
                        y = sea.Picture(wx, wz, turned, place, Rows[k], Leans[k], out gx, out gz, out lost, out var washed, Step[k]);
                        y *= calm;
                        gx *= calm;
                        gz *= calm;
                        // What hits a boat, from the big waves alone.
                        double hits = SeaShape.White(y, gz, height) * washed.Full;
                        if (lost > 1e-6)
                        {
                            double tall = Math.Sqrt(0.35 * lost) * Smooth(200, 500, away);
                            if (tall > 0.01)
                            {
                                Swell0.Add(wx, wz, turn0, Step[k], tall, ref y, ref gx, ref gz);
                                Swell1.Add(wx, wz, turn1, Step[k], tall, ref y, ref gx, ref gz);
                            }
                        }
                        // The crest's measure, -1 in a trough and 1 on a crest, and the big waves' slope.
                        double cu = height > 0 ? 2 * y * washed.Full / height : 0, bgx = gx, bgz = gz;
                        if (k < NearPoints && away < ChopTo && depth > 0.05)
                        {
                            double close_ = 1 - Smooth(ChopFrom, ChopTo, away);
                            double strength = ChopStrength(height, depth, ripples, open);
                            // In the streets by their own waves' height.
                            if (washed.Sea < 1 && height > 0)
                                strength = washed.Sea * strength + (1 - washed.Sea) * 0.09 * Smooth(0, 3, height) * Math.Min(1, ripples)
                                           * Math.Min(0.4, 0.3 * washed.High);
                            Chop(wx, wz, chopTurned, ChopShare, k * 4, calm * close_ * strength, ref y, ref gx, ref gz);
                        }
                        double stirred = stirs == null ? 0 : Stirs.Apply(stirs, wx, wz, t, level + lift, Step[k], ref y, ref gx, ref gz, out _);
                        double edge = Edge[k] * (1 - Smooth(WorldFade, Rim, Math.Max(Math.Abs(wx), Math.Abs(wz))));
                        y *= edge;
                        gx *= edge;
                        gz *= edge;
                        // Where the run-up lies on the sand.
                        double ground = sheet.Ground[k] - lift;
                        bool over = washed.B > 0 && depth <= 0.05 && y > ground - 0.3;
                        // Land has no storm's dark; a flat sea none either.
                        if ((depth > 0.05 || over) && height > 0)
                        {
                            // How many pixels high a wave is on this screen: below a few, shading only shimmers.
                            double close = Math.Max(away, 1);
                            double pixels = look.Focal * (0.5 * height / close + 60 * Math.Max(eye.Y, 1) / (close * close));
                            double detail = Smooth(1, 5, pixels) * edge;
                            alpha = Shade(gx, gz, bgx, bgz, storm, detail, out r, out g, out b);
                            // The green light through the top of a front.
                            double lit = glow > 0 ? glow * Smooth(0.45, 1.15, cu) * Smooth(0.05, 0.35, -(bgx * 0.34 + bgz * 0.94)) * detail : 0;
                            if (lit > 0) Over_(0.08, 0.47, 0.55, lit, ref r, ref g, ref b, ref alpha);
                            double white = Math.Max(cu > crestAt ? Smooth(crestAt, crestAt + 0.45, cu) * high * look.Foam : 0,
                                                    hits * Math.Max(look.Foam, 0.6));
                            if (washed.Sea < 1)
                                white = Math.Max(white, Math.Max(SeaShape.LandWhite(washed, bgx, bgz, look.Foam),
                                                                 SeaShape.StreetWhite(washed, place, bgx, bgz, look.Foam)));
                            if (washed.B > 0 && k < NearPoints) white = Math.Max(white, SeaShape.EdgeWhite(washed.B, height, y - ground));
                            white = Math.Max(white > 1 ? 1 : white, stirred);
                            double up = eye.Y - y - lift, shows = fog.Factor(Math.Sqrt(away * away + up * up));
                            if (k < NearPoints)
                            {
                                drawn = white;
                                double air = wind * shows, slant = Math.Sqrt(away * away + up * up);
                                if (slant < 55) near = air * (1 - Smooth(30, 55, slant));
                                if (slant < 240)
                                {
                                    far = air * (0.55 + 0.45 * Smooth(15, 60, slant)) * (1 - Smooth(130, 240, slant));
                                    streak = air * (1 - Smooth(110, 230, slant));
                                }
                                // Foam stays behind the crest that left it.
                                if (away < 300)
                                {
                                    double size = CellOf(k);
                                    if (size <= 10) sheet.Foam.Put(wx, wz, white, size > 5 ? 2 : 1);
                                    lace = Math.Min(1, Math.Max(white, 0.7 * sheet.Foam.Sample(wx, wz))) * shows
                                           * (1 - Smooth(200, 300, away)) * (1 - 0.5 * Smooth(0.3, 1, -bgz));
                                }
                            }
                            if (white > 0)
                            {
                                double thick = away < 300 ? 0.6 + 0.25 * Smooth(200, 300, away) : 0.85;
                                double top = white * Math.Max(thick, 0.6 + 0.25 * Smooth(0.3, 1, -bgz)) * detail;
                                // Far white tops get holes, or they are flat strips from a plane.
                                if (away > 120) top *= 1 - Smooth(120, 260, away) * (1 - WaveLay.Gaps(wx, wz));
                                Over_(0.86, 0.92, 0.96, top, ref r, ref g, ref b, ref alpha);
                            }
                            alpha *= shows;
                        }
                    }
                }
                if (lifts) y += lift;
                if (k < Inner && look.Dry > 0)
                {
                    double most = Lowered(eye.Y, away);
                    if (y > most) y += (most - y) * look.Dry;
                }
                // Under the ground where the strip stands instead.
                if (hidden)
                {
                    y = HiddenY;
                    gx = gz = 0;
                }
                double flat = 1 / Math.Sqrt(gx * gx + 1 + gz * gz);
                p[k * 3] = (float)(wx - cx);
                p[k * 3 + 1] = (float)y;
                p[k * 3 + 2] = (float)(wz - cz);
                n[k * 3] = (float)(-gx * flat);
                n[k * 3 + 1] = (float)flat;
                n[k * 3 + 2] = (float)(-gz * flat);
                uv[k * 2] = (float)(wx / TextureAlong);
                uv[k * 2 + 1] = (float)(wz / TextureAcross);
                colours[k * 4] = Byte(r * dim);
                colours[k * 4 + 1] = Byte(g * dim);
                colours[k * 4 + 2] = Byte(b * dim);
                colours[k * 4 + 3] = Byte(alpha);
                if (k < NearPoints)
                {
                    sheet.White[k] = Byte(drawn);
                    sheet.Alpha[WaveLay.Near][k] = Byte(near * sheet.Patch[WaveLay.Near][k]);
                    sheet.Alpha[WaveLay.Far][k] = Byte(far * sheet.Patch[WaveLay.Far][k]);
                    sheet.Alpha[WaveLay.Streak][k] = Byte(streak * sheet.Patch[WaveLay.Streak][k]);
                    sheet.Alpha[WaveLay.Lace][k] = Byte(lace * sheet.Patch[WaveLay.Lace][k] * 1.05);
                }
            }
            foreach (var (mid, a, b) in Means)
            {
                p[mid * 3 + 1] = (p[a * 3 + 1] + p[b * 3 + 1]) / 2;
                float x = n[a * 3] + n[b * 3], y = n[a * 3 + 1] + n[b * 3 + 1], z = n[a * 3 + 2] + n[b * 3 + 2];
                float long_ = (float)Math.Sqrt(x * x + y * y + z * z);
                n[mid * 3] = x / long_;
                n[mid * 3 + 1] = y / long_;
                n[mid * 3 + 2] = z / long_;
                for (int c = 0; c < 4; c++) colours[mid * 4 + c] = (byte)((colours[a * 4 + c] + colours[b * 4 + c]) / 2);
                if (lifts && (sheet.Hidden[a] || sheet.Hidden[b]))
                {
                    p[mid * 3 + 1] = (float)HiddenY;
                    colours[mid * 4 + 3] = 0;
                    if (mid >= NearPoints) continue;
                    sheet.White[mid] = 0;
                    foreach (var opacity in sheet.Alpha) opacity[mid] = 0;
                    continue;
                }
                if (mid >= NearPoints) continue;
                sheet.White[mid] = (byte)((sheet.White[a] + sheet.White[b]) / 2);
                foreach (var opacity in sheet.Alpha) opacity[mid] = (byte)((opacity[a] + opacity[b]) / 2);
            }
        }

        // For a new centre: every point's place, on a multiple of its ring's cell in the world, the depth there, and the near
        // points' picture coordinates and patches.
        private static void Laying(WaveSheet sheet, double cx, double cz)
        {
            sheet.LaidX = cx;
            sheet.LaidZ = cz;
            for (int k = 0; k < Points; k++)
            {
                double wx = X[k], wz = Z[k];
                if (k < Inner)
                {
                    double size = Cell * Rings[Ring[k]].Size;
                    wx += Math.Floor(cx / size + 0.5) * size;
                    wz += Math.Floor(cz / size + 0.5) * size;
                    wx = wx < -Rim ? -Rim : wx > Rim ? Rim : wx;
                    wz = wz < -Rim ? -Rim : wz > Rim ? Rim : wz;
                }
                sheet.Wx[k] = wx;
                sheet.Wz[k] = wz;
            }
            // Whole tiles taken off, or floats get coarse far from the world's middle.
            var whole = new double[8];
            for (int layer = 0; layer < 4; layer++)
            {
                WaveLay.Lay(layer, cx, cz, out double u0, out double v0);
                whole[layer * 2] = Math.Floor(u0);
                whole[layer * 2 + 1] = Math.Floor(v0);
            }
            // The foam lines reach farthest, so their points are every picture's: each point's two bends are worked out once.
            foreach (int k in Layers[WaveLay.Lace].Points)
            {
                double wx = sheet.Wx[k], wz = sheet.Wz[k];
                WaveLay.Bends(wx, wz, out double nx, out double nz, out double fx, out double fz);
                for (int layer = 0; layer < 4; layer++)
                {
                    double dx = layer == WaveLay.Near ? nx : layer == WaveLay.Far ? fx : nx + fx,
                           dz = layer == WaveLay.Near ? nz : layer == WaveLay.Far ? fz : nz + fz;
                    WaveLay.Lay(layer, wx + dx, wz + dz, out double u, out double v);
                    sheet.Uv4[layer][k * 2] = (float)(u - whole[layer * 2]);
                    sheet.Uv4[layer][k * 2 + 1] = (float)(v - whole[layer * 2 + 1]);
                }
                // Foam stands still.
                sheet.Patch[WaveLay.Lace][k] = (float)WaveLay.Patch(WaveLay.Lace, wx, wz, 0);
            }
            // A fine border point between two coarse ones gets the mean, as with its height.
            foreach (var (mid, a, b) in Means)
            {
                if (mid >= NearPoints) continue;
                foreach (var uv in sheet.Uv4)
                {
                    uv[mid * 2] = (uv[a * 2] + uv[b * 2]) / 2;
                    uv[mid * 2 + 1] = (uv[a * 2 + 1] + uv[b * 2 + 1]) / 2;
                }
                var patch = sheet.Patch[WaveLay.Lace];
                patch[mid] = (patch[a] + patch[b]) / 2;
            }
        }

        // Every point's place as the sea asks about it, at a level: again only when either or the map of the waterline moved.
        // Behind the front, as far as the strip reaches and near enough to the eye to have one, the point is hidden.
        private static void Lift(WaveSheet sheet, SurgeNow surge, double t, double level, WaveStrip strip)
        {
            var cover = strip != null && strip.Count > 0 ? strip.Cover : null;
            var spans = Spans;
            double at = surge.At(t), left = surge.Left, hush = surge.Hush;
            for (int k = 0; k < Points; k++)
            {
                double wx = sheet.Wx[k], wz = sheet.Wz[k];
                surge.Surge.Read(wx, wz, at, level, out double y, out double q, out _, out _, out double calm);
                sheet.Lift[k] = (float)(left * (y - level));
                sheet.Calm[k] = 1 - hush * (1 - calm);
                sheet.Hidden[k] = cover != null && cover.Hides(wx, wz, spans[k]);
                // Under the strip's rim, where it can't be hidden: low, so that it never stands through the face.
                if (cover != null && !sheet.Hidden[k] && (cover.At(wx, wz) == 4 || q > 0 && q < 60 && cover.At(wx, wz) != 0)) sheet.Lift[k] = 0;
            }
            sheet.Lifted = true;
        }

        // The places at the level each has, the ground over the sea's own.
        private static void Deepen(WaveSheet sheet, double level, bool moved)
        {
            sheet.LaidLevel = sheet.Lifted ? double.NaN : level;
            sheet.Waterline = ShoreMap.Version;
            for (int k = 0; k < Inner; k++)
            {
                double x = sheet.Wx[k], z = sheet.Wz[k];
                if (moved) sheet.Place[k] = default;
                SeaDepth.Refresh(x, z, level + sheet.Lift[k], ref sheet.Place[k]);
                ref readonly var place = ref sheet.Place[k];
                sheet.Ground[k] = k < NearPoints && (place.Off < ShoreMap.Far || place.Depth < 5)
                    ? (float)(SeaDepth.Bed(x, z) + SeaDepth.Paving(x, z) - level) : -100;
            }
        }

        private static void Drift(WaveSheet sheet, double t)
        {
            sheet.Drifted = 0;
            for (int layer = 0; layer < 3; layer++)
            {
                float[] patch = sheet.Patch[layer];
                WaveLay.Patches(layer, Layers[layer].Points, sheet.Wx, sheet.Wz, t, patch);
                foreach (var (mid, a, b) in Means)
                    if (mid < NearPoints) patch[mid] = (patch[a] + patch[b]) / 2;
            }
        }

        // A long, low wave the boats don't feel: its length, direction and phase.
        private struct Swell
        {
            private readonly double _length, _k, _x, _z, _phase;
            internal readonly double W;

            internal Swell(double length, double degrees, double phase)
            {
                _length = length;
                _k = 2 * Math.PI / length;
                W = Math.Sqrt(SeaShape.Gravity * _k);
                _x = Math.Sin(degrees * Math.PI / 180);
                _z = Math.Cos(degrees * Math.PI / 180);
                _phase = phase;
            }

            internal void Add(double x, double z, double turned, double cell, double tall, ref double y, ref double gx, ref double gz)
            {
                double share = Smooth(1.6, 2.8, _length / cell);
                if (share <= 0) return;
                double angle = _k * (x * _x + z * _z) - turned + _phase, slope = tall * share * _k * Math.Cos(angle);
                y += tall * share * Math.Sin(angle);
                gx += slope * _x;
                gz += slope * _z;
            }
        }

        private static readonly Swell Swell0 = new Swell(230, 13, 0), Swell1 = new Swell(170, -16, 2);

        /// <summary>The shade layer under the white: the storm's own dark, and over it the light from one fixed side, along the
        /// waves, on the slope: dark fronts, light backs. The opacity, and the colour.</summary>
        /// <param name="gx">The water's slope, with <paramref name="gz"/>.</param>
        /// <param name="bgx">The big waves' slope alone, with <paramref name="bgz"/>.</param>
        /// <param name="storm">The storm's own dark's opacity.</param>
        /// <param name="detail">How much of the slope is shown, 0 to 1.</param>
        internal static double Shade(double gx, double gz, double bgx, double bgz, double storm, double detail,
                                     out double r, out double g, out double b)
        {
            double lean = (0.7 * gx + 0.3 * bgx) * 0.34 + (0.7 * gz + 0.3 * bgz) * 0.94, side;
            if (lean < 0)
            {
                r = 0.01;
                g = 0.06;
                b = 0.14;
                side = 0.80 * Soft((-lean - 0.02) / 0.25);
            }
            else
            {
                r = 0.38;
                g = 0.60;
                b = 0.72;
                side = 0.30 * Soft((lean - 0.02) / 0.30);
            }
            side *= detail;
            double under = storm * (1 - side), alpha = side + under;
            if (alpha > 0)
            {
                r = (r * side + 0.05 * under) / alpha;
                g = (g * side + 0.15 * under) / alpha;
                b = (b * side + 0.23 * under) / alpha;
            }
            return alpha;
        }

        // Grows forever, ever slower, so that a steeper sea is always darker.
        private static double Soft(double x)
        {
            if (x <= 0) return 0;
            double y = x * (1 + 0.35 * x);
            return y / (1 + y);
        }

        // A colour laid over the layer so far.
        private static void Over_(double cr, double cg, double cb, double a, ref double r, ref double g, ref double b, ref double alpha)
        {
            double all = alpha + a * (1 - alpha);
            if (all <= 0) return;
            double share = a / all;
            r += (cr - r) * share;
            g += (cg - g) * share;
            b += (cb - b) * share;
            alpha = all;
        }

        private static double Smooth(double from, double to, double value)
        {
            double s = Clamp01((value - from) / (to - from));
            return s * s * (3 - 2 * s);
        }

        private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        private static byte Byte(double v) => (byte)(Clamp01(v) * 255 + 0.5);
    }
}
