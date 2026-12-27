using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Disasters.Water
{
    /// <summary>Brown stains where the water stood: one opaque, lit mesh, wet brown in the middle and dry round it, so dried
    /// mud can be lighter than the ground. A stain appears, fades and goes by its size. Without the lit shader, one that
    /// multiplies the ground's colour.</summary>
    internal static class Dirt
    {
        // Both tiers' most, times the most of the hidden number.
        private const int Most = 120, CellsAStep = 20;
        private const float Sky = 600f, Far = 700f, Above = 3f, Lift = 0.03f, Flat = 0.9f, Even = 0.04f, Rough = 0.15f;
        private const float Upload = 0.2f, Changed = 0.02f;

        private sealed class Stain
        {
            internal (int X, int Z) Cell;
            internal int Slot;
            internal Vector3 Middle;
            internal float In, Out, Takes, ClearFor, ClearAt;
            internal double Drawn = -1;
            internal DirtRules.Outline Look;
            internal bool Going => Out > 0f;
        }

        private static readonly List<Stain> Stains = new List<Stain>();
        private static readonly Dictionary<(int, int), Stain> Where = new Dictionary<(int, int), Stain>();
        private static readonly HashSet<(int, int)> Cleaned = new HashSet<(int, int)>();
        /// <summary>The height of each cleaned cell's stain.</summary>
        private static readonly Dictionary<(int, int), float> CleanedAt = new Dictionary<(int, int), float>();
        private static readonly Stack<Stain> Spare = new Stack<Stain>();
        private static readonly bool[] Used = new bool[Most];
        private static readonly double[] Xs = new double[DirtRules.Points], Zs = new double[DirtRules.Points];
        private static readonly Vector3[] Found = new Vector3[DirtRules.Points];
        private static readonly List<int> Cursors = new List<int>();

        private static readonly Vector3[] FoundNormals = new Vector3[DirtRules.Points];

        // The points as found, what is drawn of them, and their normals. The colours only without the lit shader.
        private static Vector3[] _full, _vertices, _normals;
        private static Color32[] _colours;
#if NET6_0_OR_GREATER
        private static Il2CppStructArray<Vector3> _keptVertices, _keptNormals;
        private static Il2CppStructArray<Color32> _keptColours;
#endif
        private static GameObject _holder;
        private static Mesh _mesh;
        private static Material _material, _dry;
        private static bool _lit;
        private static uint _seed;
        private static int _player, _turn;
        private static float _nextUpload;
        private static bool _noShader, _moved, _faded;

        internal static int Count => Stains.Count;

        /// <summary>For the self-test: each stain's middle and its points.</summary>
        internal static IEnumerable<(Vector3 Middle, Vector3[] Points)> All
        {
            get
            {
                foreach (var stain in Stains)
                {
                    var points = new Vector3[DirtRules.Points];
                    Array.Copy(_full, stain.Slot * DirtRules.Points, points, 0, DirtRules.Points);
                    yield return (stain.Middle, points);
                }
            }
        }

        /// <summary>A new flood: what lies stays until water covers it, and every cell may be stained again.</summary>
        internal static void Begin(uint seed)
        {
            _seed = seed;
            _faded = false;
            Cleaned.Clear();
            CleanedAt.Clear();
            Cursors.Clear();
        }

        /// <summary>The water has come to this level: what was cleaned under it may be stained again.</summary>
        internal static void Covered(double level) => DirtRules.Uncleaned(Cleaned, CleanedAt, level);

        /// <summary>For the self-test: a stain at a place, whatever the water did there.</summary>
        internal static bool Put(Vector3 at)
        {
            var cell = (DirtRules.CellOf(at.x), DirtRules.CellOf(at.z));
            if (Where.ContainsKey(cell)
                || !Physics.Raycast(new Vector3(at.x, at.y + 3f, at.z), Vector3.down, out var hit, 8f, Ground.Solid, QueryTriggerInteraction.Ignore)) return false;
            var patch = new DirtRules.Patch { X = at.x, Z = at.z, R = DirtRules.Smallest };
            if (!Fits(patch, 1, hit) && !Fits(patch, DirtRules.Again, hit)) return false;
            int before = Stains.Count;
            Add(cell, patch, hit.point + Vector3.up * Lift);
            return Stains.Count > before;
        }

        /// <summary>A physics step: round one of the players, at most one cell that costs rays.</summary>
        internal static void Lay()
        {
            if (_noShader || Floaters.Players.Count == 0) return;
            int cap = DirtRules.Cap(Floaters.Tier, Floaters.Off, Tuning.Mess);
            if (cap > Most) cap = Most;
            var spare = Stains.Count >= cap ? Farthest() : null;
            if (Stains.Count >= cap && spare == null) return;
            _player = (_player + 1) % Floaters.Players.Count;
            while (Cursors.Count <= _player) Cursors.Add(0);
            var at = Floaters.Players[_player];
            int px = DirtRules.CellOf(at.x), pz = DirtRules.CellOf(at.z);
            for (int n = 0; n < CellsAStep; n++)
            {
                var (dx, dz) = DirtRules.Offsets[Cursors[_player]];
                Cursors[_player] = (Cursors[_player] + 1) % DirtRules.Offsets.Length;
                var cell = (px + dx, pz + dz);
                if (Where.ContainsKey(cell) || !DirtRules.Lay(_seed, cell.Item1, cell.Item2, Cleaned, out var patch)) continue;
                Try(cell, patch, spare);
                return;
            }
        }

        // At the number's end, one that nobody can see gives way; its cell isn't marked as cleaned.
        private static Stain Farthest()
        {
            foreach (var stain in Stains)
                if (Floaters.Distance(stain.Middle) > DirtRules.Gone) return stain;
            return null;
        }

        private static void Try((int, int) cell, in DirtRules.Patch patch, Stain spare)
        {
            float x = (float)patch.X, z = (float)patch.Z;
            // From the sky, so never inside a building.
            if (!Physics.Raycast(new Vector3(x, Sky, z), Vector3.down, out var hit, Far, Ground.Solid, QueryTriggerInteraction.Ignore)) return;
            var middle = hit.point;
            var levels = Mess.Clock;
            if (!DirtRules.May(middle.y, levels.Highest, Weather.ModSea.Level, levels.DryFor(middle.y, Time.fixedTime))
                || Weather.ModSea.Dry?.Invoke(middle) == true || !Guard.Loaded(middle)) return;
            if (!Fits(patch, 1, hit) && !Fits(patch, DirtRules.Again, hit)) return;
            if (spare != null) Remove(spare);
            Add(cell, patch, middle + Vector3.up * Lift);
        }

        // Every point over its own ray, on one plane: a flat triangle over a kerb or a step would cut through it.
        private static bool Fits(in DirtRules.Patch patch, double scale, in RaycastHit middle)
        {
            var look = DirtRules.Shape(patch, scale, Xs, Zs);
            for (int i = 0; i < DirtRules.Main; i++)
                if (!On(i, middle)) return false;
            // A splash that has no ground of its own isn't there.
            for (int s = 0; s < DirtRules.Splashes; s++)
            {
                int first = DirtRules.Main + s * DirtRules.PerSplash;
                bool there = s < look.Splashes;
                for (int i = first; there && i < first + DirtRules.PerSplash; i++) there = On(i, middle);
                if (there) continue;
                for (int i = first; i < first + DirtRules.PerSplash; i++)
                {
                    Found[i] = middle.point + Vector3.up * Lift;
                    FoundNormals[i] = Vector3.up;
                }
            }
            return true;
        }

        private static bool On(int i, in RaycastHit middle)
        {
            var from = new Vector3((float)Xs[i], middle.point.y + Above, (float)Zs[i]);
            if (!Physics.Raycast(from, Vector3.down, out var hit, 2 * Above, Ground.Solid, QueryTriggerInteraction.Ignore)) return false;
            if (hit.rigidbody || hit.normal.y < Flat) return false;
            float most = LayerMask.LayerToName(hit.collider.gameObject.layer) == "Terrain" ? Rough : Even;
            if (Mathf.Abs(Vector3.Dot(hit.point - middle.point, middle.normal)) > most) return false;
            Found[i] = hit.point + Vector3.up * Lift;
            FoundNormals[i] = hit.normal;
            return true;
        }

        private static void Add((int, int) cell, in DirtRules.Patch patch, Vector3 middle)
        {
            if (!Made()) return;
            int slot = Array.IndexOf(Used, false);
            if (slot < 0) return;
            var stain = Spare.Count > 0 ? Spare.Pop() : new Stain();
            stain.Cell = cell;
            stain.Slot = slot;
            stain.Middle = middle;
            var (radius, tall) = MessRules.Size(MessKind.Dirt);
            stain.In = Views.Unseen(middle, radius, tall) ? 0f : Time.time;
            stain.Out = stain.ClearFor = stain.ClearAt = 0f;
            stain.Drawn = -1;
            stain.Look = DirtRules.Of(patch.Shape);
            Array.Copy(Found, 0, _full, slot * DirtRules.Points, DirtRules.Points);
            Array.Copy(Found, 0, _vertices, slot * DirtRules.Points, DirtRules.Points);
            Array.Copy(FoundNormals, 0, _normals, slot * DirtRules.Points, DirtRules.Points);
            Used[slot] = true;
            Stains.Add(stain);
            Where[cell] = stain;
            _moved = true;
        }

        private static void Remove(Stain stain)
        {
            Stains.Remove(stain);
            Where.Remove(stain.Cell);
            Used[stain.Slot] = false;
            Array.Clear(_vertices, stain.Slot * DirtRules.Points, DirtRules.Points);
            Array.Clear(_full, stain.Slot * DirtRules.Points, DirtRules.Points);
            if (_colours != null) Array.Clear(_colours, stain.Slot * DirtRules.Points, DirtRules.Points);
            Spare.Push(stain);
            _moved = true;
        }

        private static void CleanedUp(Stain stain)
        {
            Cleaned.Add(stain.Cell);
            CleanedAt[stain.Cell] = stain.Middle.y;
            Remove(stain);
        }

        /// <summary>Twice a second: those whose place is gone or covered again, and a few asked whether anyone sees them.</summary>
        internal static void Look()
        {
            for (int i = Stains.Count - 1; i >= 0; i--)
            {
                var stain = Stains[i];
                if (!Guard.Loaded(stain.Middle) || Weather.ModSea.Level > stain.Middle.y + DirtRules.Covered) Remove(stain);
            }
            var (radius, tall) = MessRules.Size(MessKind.Dirt);
            for (int n = 0; n < MessRules.Stains && n < Stains.Count; n++)
            {
                _turn = (_turn + 1) % Stains.Count;
                var stain = Stains[_turn];
                var rules = Mess.Rules(stain.Middle.y);
                MessRules.Looked(ref stain.ClearFor, ref stain.ClearAt, Time.fixedTime,
                                 Views.Clear(stain.Middle, radius, tall, rules.Near));
            }
        }

        /// <summary>The clean-up's turn: up to so many go, at once where nobody sees it, else fading once it is late.</summary>
        internal static int Clean(int most)
        {
            var (radius, tall) = MessRules.Size(MessKind.Dirt);
            int taken = 0;
            for (int i = Stains.Count - 1; i >= 0 && taken < most; i--)
            {
                var stain = Stains[i];
                if (stain.Going) continue;
                var rules = Mess.Rules(stain.Middle.y);
                if (!rules.May) continue;
                if (MessRules.Ready(rules, stain.ClearFor) && Views.Clear(stain.Middle, radius, tall, rules.Near)) CleanedUp(stain);
                else if (rules.InView) Fade(stain, (float)(MessRules.Fade / Tuning.Clean));
                else continue;
                taken++;
            }
            return taken;
        }

        /// <summary>"Stop all": all of it fades, in view too.</summary>
        internal static void FadeAll()
        {
            if (_faded) return;
            _faded = true;
            foreach (var stain in Stains)
                if (!stain.Going || stain.Takes > MessRules.StopFade) Fade(stain, (float)MessRules.StopFade);
        }

        private static void Fade(Stain stain, float takes)
        {
            stain.Out = Time.time;
            stain.Takes = takes;
        }

        /// <summary>Every frame: the fading, and the mesh when something changed.</summary>
        internal static void Frame()
        {
            float now = Time.time;
            for (int i = Stains.Count - 1; i >= 0; i--)
                if (Stains[i].Going && now - Stains[i].Out >= Stains[i].Takes) CleanedUp(Stains[i]);
            if (!_mesh || !_moved && now < _nextUpload) return;
            _nextUpload = now + Upload;
            bool changed = _moved;
            foreach (var stain in Stains)
            {
                double share = DirtRules.Seen(Floaters.Distance(stain.Middle));
                if (stain.In > 0f) share *= Math.Min(1, (now - stain.In) / DirtRules.In);
                if (stain.Going) share *= Math.Max(0, 1 - (now - stain.Out) / stain.Takes);
                if (Math.Abs(share - stain.Drawn) <= Changed && !(share != stain.Drawn && (share <= 0 || share >= 1))) continue;
                stain.Drawn = share;
                for (int p = 0; p < DirtRules.Points; p++)
                {
                    int i = stain.Slot * DirtRules.Points + p;
                    if (_lit)
                    {
                        Vector3 point = _full[i], middle = stain.Middle;
                        _vertices[i] = new Vector3((float)DirtRules.Drawn(middle.x, point.x, share),
                                                   (float)DirtRules.Drawn(middle.y, point.y, share),
                                                   (float)DirtRules.Drawn(middle.z, point.z, share));
                        continue;
                    }
                    DirtRules.Colour(stain.Look.Alpha[p], stain.Look.Tone[p], share, out byte r, out byte g, out byte b);
                    _colours[i] = new Color32 { r = r, g = g, b = b, a = 255 };
                }
                changed = true;
            }
            if (changed)
            {
                if (_lit || _moved) UploadVertices();
                if (_lit && _moved)
                    _mesh.normals = Hand(_normals
#if NET6_0_OR_GREATER
                                         , _keptNormals
#endif
                                        );
                if (!_lit)
                    _mesh.colors32 = Hand(_colours
#if NET6_0_OR_GREATER
                                          , _keptColours
#endif
                                         );
                _moved = false;
            }
            _holder.SetActive(Stains.Count > 0);
        }

        private static void UploadVertices()
        {
            _mesh.vertices = Hand(_vertices
#if NET6_0_OR_GREATER
                                  , _keptVertices
#endif
                                 );
            if (Stains.Count == 0) return;
            var bounds = new Bounds(Stains[0].Middle, Vector3.zero);
            foreach (var stain in Stains) bounds.Encapsulate(stain.Middle);
            bounds.Expand(8f);
            _mesh.bounds = bounds;
        }

#if NET6_0_OR_GREATER
        private static Il2CppStructArray<T> Hand<T>(T[] ours, Il2CppStructArray<T> kept) where T : unmanaged
        {
            ours.AsSpan().CopyTo(kept.AsSpan());
            return kept;
        }
#else
        private static T[] Hand<T>(T[] ours) => ours;
#endif

        /// <summary>At a flood's start: the mesh made before the first stain needs it.</summary>
        internal static void Warm()
        {
            if (!_noShader) Made();
        }

        private static bool Made()
        {
            if (_mesh) return true;
            var standard = Standard();
            _lit = standard;
            if (_lit)
            {
                _material = Mud(standard, new Color(0.42f, 0.31f, 0.20f));
                _dry = Mud(standard, new Color(0.60f, 0.48f, 0.33f));
            }
            else
            {
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (!shader)
                {
                    _noShader = true;
                    Plugin.Write.LogWarning("no dirt after the water: the shader is missing");
                    return false;
                }
                Plugin.Write.LogWarning("dirt after the water: no lit shader, so it only darkens the ground");
                _material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset, renderQueue = 2501, color = Color.white };
                _material.SetInt("_SrcBlend", (int)BlendMode.DstColor);
                _material.SetInt("_DstBlend", (int)BlendMode.Zero);
                _material.SetInt("_ZWrite", 0);
                _material.SetInt("_ZTest", (int)CompareFunction.LessEqual);
                _material.SetInt("_Cull", (int)CullMode.Off);
                _material.SetFloat("_ZBias", -1f);
            }
            _full = new Vector3[Most * DirtRules.Points];
            _vertices = new Vector3[_full.Length];
            _normals = new Vector3[_full.Length];
            _colours = _lit ? null : new Color32[_full.Length];
#if NET6_0_OR_GREATER
            _keptVertices = new Il2CppStructArray<Vector3>(_vertices.Length);
            _keptNormals = new Il2CppStructArray<Vector3>(_vertices.Length);
            _keptColours = new Il2CppStructArray<Color32>(_vertices.Length);
#endif
            _mesh = new Mesh { name = "Disasters dirt", hideFlags = HideFlags.DontUnloadUnusedAsset };
            _mesh.vertices = Hand(_vertices
#if NET6_0_OR_GREATER
                                  , _keptVertices
#endif
                                 );
            if (_lit)
            {
                _mesh.subMeshCount = 2;
                _mesh.SetTriangles(Every(DirtRules.Inner), 0);
                _mesh.SetTriangles(Every(DirtRules.Outer), 1);
            }
            else _mesh.triangles = Every(DirtRules.Triangles);
            _holder = new GameObject("Disasters dirt");
            _holder.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _holder.AddComponent<MeshRenderer>();
            if (_lit) renderer.sharedMaterials = new[] { _material, _dry };
            else renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = _lit;
            return true;
        }

        // One stain's triangles for every slot.
        private static int[] Every(int[] faces)
        {
            var all = new int[Most * faces.Length];
            for (int i = 0; i < all.Length; i++) all[i] = i / faces.Length * DirtRules.Points + faces[i % faces.Length];
            return all;
        }

        // The game's own lit shader, from a material that is loaded, so the variant is there.
        private static Shader Standard()
        {
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
                if (material && material.shader && material.shader.name == "Standard") return material.shader;
            return Shader.Find("Standard");
        }

        private static Material Mud(Shader shader, Color colour)
        {
            var material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset, renderQueue = 2450, color = colour };
            material.SetFloat("_Glossiness", 0f);
            material.SetFloat("_Metallic", 0f);
            return material;
        }

        /// <summary>All gone at once.</summary>
        internal static void Clear()
        {
            Stains.Clear();
            Where.Clear();
            Cleaned.Clear();
            CleanedAt.Clear();
            Spare.Clear();
            Cursors.Clear();
            Array.Clear(Used, 0, Used.Length);
            if (_holder) Object.Destroy(_holder);
            if (_mesh) Object.Destroy(_mesh);
            if (_material) Object.Destroy(_material);
            if (_dry) Object.Destroy(_dry);
            _holder = null;
            _mesh = null;
            _material = _dry = null;
            _full = _vertices = _normals = null;
            _colours = null;
            _moved = _faded = _noShader = false;
        }
    }
}
