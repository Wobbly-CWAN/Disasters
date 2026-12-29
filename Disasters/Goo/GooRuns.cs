using System;
using UnityEngine;
using Object = UnityEngine.Object;
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Disasters.Goo
{
    /// <summary>Goo welling over the cooling towers' rims and running down their sides (<see cref="RunRules"/>): one mesh a
    /// tower, posed like its skin so it rides the swelling tower, and on the game's own tower once the skin has gone.
    /// Drawn only, every PC by itself; broken once, it goes and the leak goes on.</summary>
    internal static class GooRuns
    {
        private const int Towers = 2, Sides = 32, Layer = 14;
        private const int Streaks = RunRules.PerTower * RunRules.Rows * RunRules.Across;
        // The collar's rings, from the skirt's end over the rim to the lip, and the lid's rim and middle.
        private const int Rings = 4, Skirt = 0, OuterTop = 1, InnerTop = 2, Lip = 3;
        private const int Collar = Streaks, Lid = Collar + Rings * Sides, Count = Lid + Sides + 1;
        private const int BeadRow = RunRules.Rows - 2;
        private const double RimIn = 19.10, RimOut = 21.66, LidRadius = 18.9, TopLift = 0.25, Settles = 20, DripsOn = 20;
        // The ramp along u: a dark middle, a bright rim, a thin dark edge.
        private static readonly float[] AcrossU = { 0.98f, 0.80f, 0.45f, 0.80f, 0.98f }, RingU = { 0.97f, 0.6f, 0.45f, 0.5f };
        private static readonly double[] Dome = { 0, 0.7, 1, 0.7, 0 };
        private const float LidU = 0.3f;

        private sealed class Tower
        {
            internal GameObject Object;
            internal Mesh Mesh;
            internal Vector3[] Vertices, Normals;
            internal readonly RunRules.Run[] Runs = new RunRules.Run[RunRules.PerTower];
            internal readonly double[] Skirts = new double[Sides], NextDrip = new double[RunRules.PerTower];
            internal Vector3 Origin;
            internal double Lift;
            internal bool Rested;
#if NET6_0_OR_GREATER
            internal Il2CppStructArray<Vector3> KeptVertices;
#endif
        }

        private static readonly Tower[] Standing = new Tower[Towers];
        private static readonly double[] BulgeAt = new double[ChimneyShape.MostBulges], BulgeSize = new double[ChimneyShape.MostBulges];
        private static readonly float[] Cos = new float[Sides], Sin = new float[Sides];
        private static Transform _holder;
        private static Rng _rng;
        private static double _left = 1;
        private static bool _broken;

        // For the self-test: this leak's, kept until the next begins.
        internal static int Made { get; private set; }
        internal static int Drips { get; private set; }
        internal static double LastMs { get; private set; }
        internal static double WorstMs { get; private set; }

        internal static void Begin(Transform holder)
        {
            _holder = holder;
            _broken = false;
            _left = 1;
            _rng = null;
            Made = Drips = 0;
            LastMs = WorstMs = 0;
            for (int i = 0; i < Sides; i++)
            {
                Cos[i] = (float)Math.Cos(2 * Math.PI * i / Sides);
                Sin[i] = (float)Math.Sin(2 * Math.PI * i / Sides);
            }
        }

        internal static void Frame(GooPlan plan, double age, double stoppedAt)
        {
            if (_broken || !_holder || plan.Bursts.Count == 0) return;
            double since = Math.Min(age, stoppedAt) - plan.Bursts[0].Time;
            if (since < 0) return;
            try
            {
                var material = GooView.WetLook;
                if (!material) return;
                var clock = System.Diagnostics.Stopwatch.GetTimestamp();
                if (_rng == null) _rng = new Rng(plan.Seed ^ 0xd219u);
                // One a frame.
                if (Made < Towers)
                {
                    Standing[Made] = Make(plan, Made, material);
                    Made++;
                }
                bool settled = since >= Settles || age >= stoppedAt;
                for (int t = 0; t < Towers; t++)
                {
                    var tower = Standing[t];
                    if (tower == null) continue;
                    bool skinned = GooClog.SkinAt(t, out _);
                    // At rest on the game's tower nothing moves any more.
                    if (!skinned && settled && tower.Rested) continue;
                    var pose = skinned ? ChimneyShape.At(plan, t, age, stoppedAt, BulgeAt, BulgeSize)
                        : new ChimneyShape.Pose { BulgeAt = BulgeAt, BulgeSize = BulgeSize };
                    Shape(tower, pose, since, skinned, _left, tower.Vertices);
                    Upload(tower);
                    tower.Rested = !skinned && settled;
                }
                if (age <= Math.Min(plan.Begins(GooPhase.Tail) + DripsOn, stoppedAt)) Drip(since);
                LastMs = (System.Diagnostics.Stopwatch.GetTimestamp() - clock) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                WorstMs = Math.Max(WorstMs, LastMs);
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogWarning($"the goo leak goes on without goo on its towers: {e}");
                Destroy();
            }
        }

        /// <summary>Everything goes with the rest when the leak is popped.</summary>
        internal static void Shrink(float left)
        {
            _left = Math.Max(0f, Math.Min(1f, left));
            foreach (var tower in Standing)
            {
                if (tower == null) continue;
                tower.Rested = false;
                if (_left <= 0 && tower.Object) tower.Object.SetActive(false);
            }
        }

        private static void Drip(double since)
        {
            foreach (var tower in Standing)
            {
                if (tower == null) continue;
                for (int k = 0; k < RunRules.PerTower; k++)
                {
                    if (since < tower.NextDrip[k]) continue;
                    // From now, not from when it was due: a hitch doesn't drop a bunch.
                    tower.NextDrip[k] = since + tower.Runs[k].DripGap;
                    var bead = tower.Vertices[(k * RunRules.Rows + BeadRow) * RunRules.Across + RunRules.Across / 2];
                    double radius = Math.Sqrt(bead.x * bead.x + bead.z * bead.z);
                    if (radius <= 0) continue;
                    float out_ = (float)(RunRules.Outward(bead.y, radius) / radius);
                    float size = (float)_rng.Range(RunRules.DripSizeLeast, RunRules.DripSizeMost);
                    if (GooErupt.Drip(tower.Origin + bead, size, new Vector3(bead.x * out_, 0f, bead.z * out_))) Drips++;
                }
            }
        }

        private static Tower Make(GooPlan plan, int t, Material material)
        {
            var tower = new Tower { Vertices = new Vector3[Count], Normals = new Vector3[Count] };
            var chimney = GooPlan.Chimneys[t];
            var planned = new Vector3((float)chimney.X, (float)RunRules.TowerFoot, (float)chimney.Z);
            bool skinned = GooClog.SkinAt(t, out var at);
            tower.Origin = skinned ? at : planned;
            tower.Lift = skinned ? RunRules.Lift : RunRules.LiftNoSkin;
            if (skinned) Plugin.Write.LogInfo($"goo runs: the {chimney.Name}'s skin stands {Vector3.Distance(at, planned):F2} m off the place used without one");
            else Plugin.Write.LogInfo($"goo runs: no skin on the {chimney.Name}, placed by the plan");
            for (int k = 0; k < RunRules.PerTower; k++)
            {
                tower.Runs[k] = RunRules.Of(plan.Seed, t, k);
                tower.NextDrip[k] = tower.Runs[k].FirstDrip;
            }
            for (int i = 0; i < Sides; i++) tower.Skirts[i] = RunRules.Skirt(plan.Seed, t, i);
#if NET6_0_OR_GREATER
            tower.KeptVertices = new Il2CppStructArray<Vector3>(Count);
#endif
            tower.Mesh = new Mesh { name = "Disasters goo runs", hideFlags = HideFlags.DontUnloadUnusedAsset };
            tower.Mesh.MarkDynamic();

            // The normals once, at rest and run full length.
            var rest = new ChimneyShape.Pose { BulgeAt = BulgeAt, BulgeSize = BulgeSize };
            Shape(tower, rest, Settles, false, 1, tower.Vertices);
            Normals(tower);
            Shape(tower, rest, 0, false, _left, tower.Vertices);
            Upload(tower);
#if NET6_0_OR_GREATER
            var normals = new Il2CppStructArray<Vector3>(Count);
            tower.Normals.AsSpan().CopyTo(normals.AsSpan());
            tower.Mesh.normals = normals;
#else
            tower.Mesh.normals = tower.Normals;
#endif
            var uv = new Vector2[Count];
            for (int i = 0; i < Streaks; i++) uv[i] = new Vector2(AcrossU[i % RunRules.Across], 0f);
            for (int i = 0; i < Rings * Sides; i++) uv[Collar + i] = new Vector2(RingU[i / Sides], 0f);
            for (int i = Lid; i < Count; i++) uv[i] = new Vector2(LidU, 0f);
            tower.Mesh.uv = uv;
            tower.Mesh.triangles = Triangles();
            var profile = ChimneyShape.Of(ChimneyShape.Kind.Tower);
            float wide = 2f * (float)profile.Bands[0].R0, tall = (float)profile.Top;
            var box = new Bounds(new Vector3(0f, tall / 2f, 0f), new Vector3(wide, tall, wide));
            box.Expand(80f);
            tower.Mesh.bounds = box;

            var o = new GameObject("Disasters goo runs");
            o.transform.SetParent(_holder, false);
            o.transform.position = tower.Origin;
            o.layer = Layer;
            o.AddComponent<MeshFilter>().sharedMesh = tower.Mesh;
            var renderer = o.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            tower.Object = o;
            return tower;
        }

        private static int[] Triangles()
        {
            var triangles = new int[6 * (RunRules.PerTower * (RunRules.Rows - 1) * (RunRules.Across - 1) + (Rings - 1) * Sides) + 3 * Sides];
            int n = 0;
            // The quad between a lower and a higher ring, two neighbours round.
            void Quad(int low, int high, int lowNext, int highNext)
            {
                triangles[n++] = low; triangles[n++] = high; triangles[n++] = lowNext;
                triangles[n++] = lowNext; triangles[n++] = high; triangles[n++] = highNext;
            }
            for (int k = 0; k < RunRules.PerTower; k++)
                for (int j = 0; j < RunRules.Rows - 1; j++)
                    for (int a = 0; a < RunRules.Across - 1; a++)
                    {
                        // A streak's rows go downward.
                        int high = (k * RunRules.Rows + j) * RunRules.Across + a, low = high + RunRules.Across;
                        Quad(low, high, low + 1, high + 1);
                    }
            for (int j = 0; j < Rings - 1; j++)
                for (int i = 0; i < Sides; i++)
                {
                    int next = (i + 1) % Sides, a = Collar + j * Sides;
                    Quad(a + i, a + Sides + i, a + next, a + Sides + next);
                }
            for (int i = 0; i < Sides; i++)
            {
                triangles[n++] = Lid + i; triangles[n++] = Count - 1; triangles[n++] = Lid + (i + 1) % Sides;
            }
            return triangles;
        }

        // Out of the tower, tipped to the sides over a streak's dome.
        private static void Normals(Tower tower)
        {
            for (int i = 0; i < Streaks; i++)
            {
                var v = tower.Vertices[i];
                var out_ = new Vector3(v.x, 0f, v.z).normalized;
                var round = new Vector3(-out_.z, 0f, out_.x);
                tower.Normals[i] = (out_ + round * (0.35f * (i % RunRules.Across - RunRules.Across / 2))).normalized;
            }
            for (int i = 0; i < Sides; i++)
            {
                var out_ = new Vector3(Cos[i], 0f, Sin[i]);
                tower.Normals[Collar + Skirt * Sides + i] = out_;
                tower.Normals[Collar + OuterTop * Sides + i] = (out_ + Vector3.up).normalized;
                tower.Normals[Collar + InnerTop * Sides + i] = (Vector3.up - out_ * 0.3f).normalized;
                tower.Normals[Collar + Lip * Sides + i] = (Vector3.up * 0.5f - out_).normalized;
                tower.Normals[Lid + i] = Vector3.up;
            }
            tower.Normals[Count - 1] = Vector3.up;
        }

        // Every vertex in this pose. With no skin under it, the skin's room round the tower is taken out again.
        private static void Shape(Tower tower, in ChimneyShape.Pose pose, double since, bool skinned, double left, Vector3[] vertices)
        {
            const ChimneyShape.Kind kind = ChimneyShape.Kind.Tower;
            var profile = ChimneyShape.Of(kind);
            double pad = skinned ? 0 : profile.Pad, lift = tower.Lift;

            for (int k = 0; k < RunRules.PerTower; k++)
            {
                var run = tower.Runs[k];
                double front = RunRules.Front(run, since) * left;
                // Nothing stands out before it runs.
                double out1 = Math.Min(1, front / 3);
                for (int j = 0; j < RunRules.Rows; j++)
                {
                    double s = j / (RunRules.Rows - 1.0), y = profile.Top - 0.05 - s * front;
                    ChimneyShape.Ring(kind, pose, y, profile.RadiusAt(y), false, out double y2, out double r2, out double dx, out double dz);
                    r2 -= pad;
                    double half = RunRules.HalfWidth(run, s) * out1, thick = RunRules.Thickness(run, s) * out1 * left;
                    for (int a = 0; a < RunRules.Across; a++)
                    {
                        double angle = run.Angle + (a - 2) / 2.0 * half / r2, out_ = r2 + lift + thick * Dome[a];
                        vertices[(k * RunRules.Rows + j) * RunRules.Across + a] =
                            new Vector3((float)(out_ * Math.Cos(angle) + dx), (float)y2, (float)(out_ * Math.Sin(angle) + dz));
                    }
                }
            }

            double grow = Math.Max(0, Math.Min(1, since / 2)) * left;
            // The rim's two edges and the lip are the same all the way round.
            ChimneyShape.Ring(kind, pose, profile.Top, RimOut, false, out double outerY, out double outerR, out double ox, out double oz);
            ChimneyShape.Ring(kind, pose, profile.Top, RimIn, true, out double innerY, out double innerR, out double ix, out double iz);
            ChimneyShape.Ring(kind, pose, profile.Top - 2, RimIn, true, out double lipY, out double lipR, out double lx, out double lz);
            ChimneyShape.Ring(kind, pose, profile.Top - 2, LidRadius, true, out double lidY, out double lidR, out double mx, out double mz);
            outerR -= pad;
            innerR += pad;
            lipR += pad - 0.15;
            // The lid stays its full width, past the skin's inner wall, so the mouth is shut.
            lidR += profile.Pad;
            for (int i = 0; i < Sides; i++)
            {
                double y = profile.Top - tower.Skirts[i] * grow;
                ChimneyShape.Ring(kind, pose, y, profile.RadiusAt(y), false, out double y2, out double r2, out double dx, out double dz);
                Round(vertices, Collar + Skirt * Sides + i, i, r2 - pad + lift + 0.2 * left, y2, dx, dz);
                Round(vertices, Collar + OuterTop * Sides + i, i, outerR, outerY + TopLift * left, ox, oz);
                Round(vertices, Collar + InnerTop * Sides + i, i, innerR, innerY + TopLift * left, ix, iz);
                Round(vertices, Collar + Lip * Sides + i, i, lipR, lipY, lx, lz);
                Round(vertices, Lid + i, i, lidR, lidY + TopLift, mx, mz);
            }
            vertices[Count - 1] = new Vector3((float)mx, (float)(lidY + TopLift), (float)mz);
        }

        private static void Round(Vector3[] vertices, int at, int side, double r, double y, double dx, double dz) =>
            vertices[at] = new Vector3((float)(r * Cos[side] + dx), (float)y, (float)(r * Sin[side] + dz));

        private static void Upload(Tower tower)
        {
#if NET6_0_OR_GREATER
            tower.Vertices.AsSpan().CopyTo(tower.KeptVertices.AsSpan());
            tower.Mesh.vertices = tower.KeptVertices;
#else
            tower.Mesh.vertices = tower.Vertices;
#endif
        }

        // The material is the view's: never destroyed here.
        private static void Destroy()
        {
            for (int t = 0; t < Towers; t++)
            {
                var tower = Standing[t];
                if (tower == null) continue;
                Standing[t] = null;
                if (tower.Object) Object.Destroy(tower.Object);
                if (tower.Mesh) Object.Destroy(tower.Mesh);
            }
        }

        internal static void End()
        {
            Destroy();
            _holder = null;
        }

        internal static string Debug() =>
            $"runs on {Made} towers, {Drips} drips, {LastMs:F3} ms last, {WorstMs:F3} worst{(_broken ? ", broken" : "")}";
    }
}
