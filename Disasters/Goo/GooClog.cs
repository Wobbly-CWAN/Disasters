using System;
using UnityEngine;
using Object = UnityEngine.Object;
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Disasters.Goo
{
    /// <summary>The clogged chimneys: our own skin over each, swelling and shivering (<see cref="ChimneyShape"/>). Drawn only,
    /// every PC by itself; broken once, the skins go and the leak goes on.</summary>
    internal static class GooClog
    {
        private const float Place = 3f, FarBeyondFog = 100f;
        private const int Tries = 10;

        private sealed class Skin
        {
            internal GameObject Object;
            internal Mesh Mesh;
            internal Vector3[] Vertices, Normals;
#if NET6_0_OR_GREATER
            internal Il2CppStructArray<Vector3> KeptVertices, KeptNormals;
#endif
        }

        private static readonly Skin[] Skins = new Skin[6];
        private static readonly Vector3[] Mouths = new Vector3[6];
        private static readonly double[] BulgeAt = new double[ChimneyShape.MostBulges], BulgeSize = new double[ChimneyShape.MostBulges];
        private static float[] _cos, _sin;
        private static Transform _holder;
        private static float _nextFind;
        private static int _tries, _rose, _strained;
        private static bool _done, _broken;
        private static readonly bool[] Had = new bool[6];

        /// <summary>For the self-test: the skins made this leak.</summary>
        internal static int Made { get; private set; }
        /// <summary>For the self-test: what the last frame's skins took.</summary>
        internal static double LastMs { get; private set; }

        internal static void Begin(Transform holder)
        {
            _holder = holder;
            _done = _broken = false;
            Made = 0;
            LastMs = 0;
            Array.Clear(Had, 0, Had.Length);
        }

        internal static Vector3 Mouth(int chimney)
        {
            if (Skins[chimney] != null) return Mouths[chimney];
            var c = GooPlan.Chimneys[chimney];
            return new Vector3((float)c.X, (float)c.Y, (float)c.Z);
        }

        /// <summary>Where a chimney's skin stands, while it has one.</summary>
        internal static bool SkinAt(int chimney, out Vector3 at)
        {
            var skin = Skins[chimney];
            bool there = skin != null && skin.Object;
            at = there ? skin.Object.transform.position : default;
            return there;
        }

        internal static void Frame(GooPlan plan, double age, double stoppedAt)
        {
            Cues(plan, age, stoppedAt);
            if (_done || _broken || !_holder) return;
            try
            {
                // Long before the clean-up is over, the chimneys are the game's own again.
                if (age > plan.Begins(GooPhase.Tail) + 4 || age > stoppedAt + 1)
                {
                    Destroy();
                    _done = true;
                    return;
                }
                var clock = System.Diagnostics.Stopwatch.GetTimestamp();
                if (Made < Skins.Length && _tries < Tries && Time.time >= _nextFind)
                {
                    _tries++;
                    _nextFind = Time.time + 1f;
                    // One skin a frame: a frame that made one is no try, and the next goes on.
                    if (Find())
                    {
                        _tries--;
                        _nextFind = 0f;
                    }
                }
                float far = RenderSettings.fog ? RenderSettings.fogEndDistance + FarBeyondFog : float.MaxValue;
                for (int c = 0; c < Skins.Length; c++)
                {
                    if (Skins[c] == null) continue;
                    var pose = ChimneyShape.At(plan, c, age, stoppedAt, BulgeAt, BulgeSize);
                    var m = ChimneyShape.MouthNow(ChimneyShape.KindOf(c), GooPlan.Chimneys[c].Mouth, pose);
                    Mouths[c] = new Vector3((float)m.X, (float)m.Y, (float)m.Z);
                    if (GooView.CameraDistance(Mouths[c]) > far) continue;
                    Shape(Skins[c], ChimneyShape.KindOf(c), pose);
                }
                LastMs = (System.Diagnostics.Stopwatch.GetTimestamp() - clock) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogWarning($"the goo leak goes on without its clogged chimneys: {e}");
                Destroy();
            }
        }

        // Once each for every cough, with or without skins.
        private static void Cues(GooPlan plan, double age, double stoppedAt)
        {
            var coughs = plan.Coughs;
            double now = Math.Min(age, stoppedAt);
            while (_rose < coughs.Count && coughs[_rose].Time - 2.6 <= now)
            {
                var cough = coughs[_rose++];
                GooSounds.Cue(GooCue.ClogRise, Mouth(cough.Chimney), (float)cough.Strength);
            }
            while (_strained < coughs.Count && coughs[_strained].Time - 1.2 <= now)
            {
                var cough = coughs[_strained++];
                GooSounds.Cue(GooCue.ClogStrain, Mouth(cough.Chimney), (float)cough.Strength);
            }
        }

        // The chimneys the game's smoke systems hang on: true when it made one skin.
        private static bool Find()
        {
            foreach (var system in GooView.GameSmoke())
            {
                if (!system) continue;
                var parent = system.transform.parent;
                if (!parent) continue;
                var at = parent.position;
                for (int c = 0; c < Skins.Length; c++)
                {
                    var chimney = GooPlan.Chimneys[c];
                    if (Mathf.Abs(at.x - (float)chimney.X) > Place || Mathf.Abs(at.z - (float)chimney.Z) > Place) continue;
                    // The west tower is in the scene twice: one skin.
                    if (Skins[c] != null) break;
                    var original = parent.GetComponent<MeshRenderer>();
                    if (!original || !original.sharedMaterial) break;
                    Skins[c] = Make(c, parent.gameObject.layer, at, original);
                    Mouths[c] = new Vector3((float)chimney.X, (float)chimney.Y, (float)chimney.Z);
                    Had[c] = true;
                    Made++;
                    return true;
                }
            }
            if (Made == Skins.Length || _tries < Tries) return false;
            Plugin.Write.LogInfo($"goo: no skin for {Missing()}: their mouths stay where the plan has them");
            return false;
        }

        private static string Missing()
        {
            string names = "";
            for (int c = 0; c < Skins.Length; c++)
                if (!Had[c]) names += (names.Length > 0 ? ", " : "") + GooPlan.Chimneys[c].Name;
            return names.Length > 0 ? names : "none";
        }

        private static Skin Make(int chimney, int layer, Vector3 at, MeshRenderer original)
        {
            var kind = ChimneyShape.KindOf(chimney);
            var profile = ChimneyShape.Of(kind);
            var rows = profile.Rows;
            int sides = profile.Sides, count = rows.Length * sides;
            var skin = new Skin { Vertices = new Vector3[count], Normals = new Vector3[count] };
#if NET6_0_OR_GREATER
            skin.KeptVertices = new Il2CppStructArray<Vector3>(count);
            skin.KeptNormals = new Il2CppStructArray<Vector3>(count);
#endif
            skin.Mesh = new Mesh { name = "Disasters goo chimney", hideFlags = HideFlags.DontUnloadUnusedAsset };
            skin.Mesh.MarkDynamic();
            Shape(skin, kind, new ChimneyShape.Pose { BulgeAt = BulgeAt, BulgeSize = BulgeSize });
            var uv = new Vector2[count];
            var triangles = new System.Collections.Generic.List<int>();
            for (int j = 0; j < rows.Length; j++)
                for (int i = 0; i < sides; i++)
                {
                    uv[j * sides + i] = new Vector2((float)rows[j].U, (float)rows[j].V);
                    if (!rows[j].Joins) continue;
                    int a = j * sides + i, b = a + sides, next = j * sides + (i + 1) % sides, over = next + sides;
                    triangles.Add(a); triangles.Add(b); triangles.Add(next);
                    triangles.Add(next); triangles.Add(b); triangles.Add(over);
                }
            skin.Mesh.uv = uv;
            skin.Mesh.triangles = triangles.ToArray();
            var box = new Bounds(skin.Vertices[0], Vector3.zero);
            foreach (var v in skin.Vertices) box.Encapsulate(v);
            // Bulged, a tower is some 35 m wider on a side.
            box.Expand(80f);
            skin.Mesh.bounds = box;

            var o = new GameObject("Disasters goo chimney");
            o.transform.SetParent(_holder, false);
            o.transform.position = at;
            o.layer = layer;
            o.AddComponent<MeshFilter>().sharedMesh = skin.Mesh;
            var renderer = o.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = original.sharedMaterial;
            renderer.shadowCastingMode = original.shadowCastingMode;
            renderer.receiveShadows = true;
            skin.Object = o;
            return skin;
        }

        private static void Shape(Skin skin, ChimneyShape.Kind kind, in ChimneyShape.Pose pose)
        {
            var profile = ChimneyShape.Of(kind);
            var rows = profile.Rows;
            int sides = profile.Sides;
            if (_cos == null) Angles();
            int from = kind == ChimneyShape.Kind.Tower ? 0 : 32;
            for (int j = 0; j < rows.Length; j++)
            {
                var row = rows[j];
                ChimneyShape.Ring(kind, pose, row.Y, row.R, row.Inner, out double y, out double r, out double dx, out double dz);
                double nr = row.Nr, ny = row.Ny - row.Nr * ChimneyShape.Slope(kind, pose, row.Y, row.R, row.Inner);
                double length = Math.Sqrt(nr * nr + ny * ny);
                nr /= length;
                ny /= length;
                for (int i = 0; i < sides; i++)
                {
                    float cos = _cos[from + i], sin = _sin[from + i];
                    skin.Vertices[j * sides + i] = new Vector3((float)(r * cos + dx), (float)y, (float)(r * sin + dz));
                    skin.Normals[j * sides + i] = new Vector3((float)nr * cos, (float)ny, (float)nr * sin);
                }
            }
#if NET6_0_OR_GREATER
            skin.Vertices.AsSpan().CopyTo(skin.KeptVertices.AsSpan());
            skin.Normals.AsSpan().CopyTo(skin.KeptNormals.AsSpan());
            skin.Mesh.vertices = skin.KeptVertices;
            skin.Mesh.normals = skin.KeptNormals;
#else
            skin.Mesh.vertices = skin.Vertices;
            skin.Mesh.normals = skin.Normals;
#endif
        }

        // The towers' 32 sides, then the stacks' 20.
        private static void Angles()
        {
            _cos = new float[52];
            _sin = new float[52];
            for (int i = 0; i < 52; i++)
            {
                double a = i < 32 ? 2 * Math.PI * i / 32 : 2 * Math.PI * (i - 32) / 20;
                _cos[i] = (float)Math.Cos(a);
                _sin[i] = (float)Math.Sin(a);
            }
        }

        // The materials are the game's: never destroyed.
        private static void Destroy()
        {
            for (int c = 0; c < Skins.Length; c++)
            {
                var skin = Skins[c];
                if (skin == null) continue;
                Skins[c] = null;
                if (skin.Object) Object.Destroy(skin.Object);
                if (skin.Mesh) Object.Destroy(skin.Mesh);
            }
        }

        internal static void End()
        {
            Destroy();
            _holder = null;
            _tries = _rose = _strained = 0;
            _nextFind = 0f;
        }

        internal static string Debug()
        {
            int standing = 0;
            foreach (var skin in Skins)
                if (skin != null) standing++;
            return $"chimney skins {standing} of {Made} made, {(_done ? "done" : _broken ? "broken" : "on")}, never made: {Missing()}";
        }
    }
}
