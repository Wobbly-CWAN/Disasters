using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Object = UnityEngine.Object;

namespace Disasters
{
    /// <summary>A local, look-only copy of the game's storm tornado: it renders, animates and moos, with nothing that acts on
    /// the world. Never spawned over the network.</summary>
    internal sealed class TornadoModel
    {
        internal const string Guid = "09b402a188f0b634caf8d317e7181e03";
        internal const string HolderName = "Disasters tornado holder";
        internal const float FullHeight = 262f; // metres at scale 1: the funnel mesh measured 65.5 at 0.25

        /// <summary>The loaded prefab, or null. Kept for the process: the copies share its meshes and materials.</summary>
        internal static GameObject Prefab { get; private set; }
        private static AsyncOperationHandle<GameObject> _handle;
        private static bool _started;

        private GameObject _holder;
        internal GameObject Root { get; private set; }
        /// <summary>What the model hangs under; things added to it go when it goes.</summary>
        internal Transform Holder => _holder ? _holder.transform : null;
        /// <summary>Test only: part names and material properties to treat as missing.</summary>
        internal static readonly HashSet<string> Missing = new HashSet<string>();
        internal string Report { get; private set; }

        internal static IEnumerator Load(Action<string> failed)
        {
            if (Prefab) yield break;
            try
            {
                if (!_started) { _handle = Addressables.LoadAssetAsync<GameObject>(Guid); _started = true; }
            }
            catch (Exception e) { failed(e.ToString()); yield break; }

            float t0 = Time.realtimeSinceStartup;
            while (true)
            {
                bool done;
                try { done = _handle.IsDone; }
                catch (Exception e) { failed(e.ToString()); yield break; }
                if (done) break;
                if (Time.realtimeSinceStartup - t0 > 30f) { failed("not loaded after 30 s"); yield break; }
                yield return null;
            }
            try
            {
                var result = _handle.Status == AsyncOperationStatus.Succeeded ? _handle.Result : null;
                if (!result) failed("status " + _handle.Status);
                else Prefab = ModInterop.Keep(result);
            }
            catch (Exception e) { failed(e.ToString()); }
        }

        internal static TornadoModel Create(Vector3 ground, float height)
        {
            var model = new TornadoModel { _holder = new GameObject(HolderName) };
            try
            {
                model._holder.SetActive(false);   // nothing in the copy wakes while the holder is inactive
                var root = Object.Instantiate(Prefab, model._holder.transform);
                model.Root = root;
                model.Report = Strip(root);
                root.transform.localScale = Mirrored(Prefab.transform.localScale * (height / FullHeight));
                root.transform.position = ground;
                // sea-level rings, mostly underground on land
                var rings = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Storm Water Rings");
                if (rings) rings.gameObject.SetActive(false);
                model._holder.SetActive(true);
                return model;
            }
            catch
            {
                model.Destroy();
                throw;
            }
        }

        // Turns the model the way the forces pull (LifeState.MirrorX). Unity flips the culling for a negative scale.
        private static Vector3 Mirrored(Vector3 scale)
        {
            scale.x *= (float)LifeState.MirrorX;
            return scale;
        }

        // The parts Apply drives, with their own values to work from.
        private sealed class Part
        {
            internal Transform Transform;
            internal Renderer Renderer;
            internal Vector3 Position;
            internal Color Colour;
            internal float Wobble, WidthFactor = 1f;
            /// <summary>Which of <see cref="PartReach"/>'s it is, or none, and how far it is lifted over rooms.</summary>
            internal int Reach = -1;
            internal Raise Raised;
        }

        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private Part _funnel;
        private readonly Part[] _rings = new Part[4];
        private Transform _cow;
        private Vector3 _cowScale;
        private bool _super;
        private float _tint, _stretch = 1f;
        private Color _cloudColour;
        private const float SuperColour = 0.6f, SuperSpin = 0.6f, CowHeight = 70f, NightColour = 1.5f;

        /// <summary>Finds the parts and gives a supertornado its own look. Call once before <see cref="Apply"/>.</summary>
        internal void SetKind(TornadoPlan plan)
        {
            _super = plan.Kind == TornadoKind.Super;
            _funnel = Find("Tornado", "_Colour");
            // Tight to wide, as LifeState's Rings2, Rings, RingsTop, Rings3.
            _rings[0] = Find("Tornado Rings 2", "_BaseColour");
            _rings[1] = Find("Tornado Rings", "_BaseColour");
            _rings[2] = Find("Tornado Rings Top", "_BaseColour");
            _rings[3] = Find("Tornado Rings 3", "_BaseColour");
            // The top ring is far over any room.
            Reach(_funnel, PartReach.Funnel);
            Reach(_rings[0], PartReach.Rings2);
            Reach(_rings[1], PartReach.Rings);
            Reach(_rings[3], PartReach.Rings3);
            _cow = Child("Cow");
            if (_cow) _cowScale = _cow.localScale;
            if (_rings[2] != null) _rings[2].WidthFactor = 0.85f;
            if (!_super) return;
            if (_rings[3] != null) _rings[3].WidthFactor = 0.7f;
            foreach (var animator in Root.GetComponentsInChildren<Animator>(true)) animator.speed = SuperSpin;
        }

        private static void Reach(Part part, int reach)
        {
            if (part != null) part.Reach = reach;
        }

        /// <summary>For the self-test: the lowest point of each part that is lifted now, as the metres it was lifted to and the
        /// metres over the foot its length leaves it.</summary>
        internal IEnumerable<(string Name, double Raised, double Bottom)> RaisedParts(LifeState life)
        {
            foreach (var part in new[] { _funnel, _rings[0], _rings[1], _rings[3] })
            {
                if (part == null || part.Reach < 0 || part.Raised.Height <= 0 || !part.Renderer || !part.Renderer.enabled) continue;
                double length = part.Transform.localScale.y * life.Height / life.Tall, unit = life.Tall / PartReach.Units;
                yield return (part.Transform.name, part.Raised.Height, (LifeState.MeshTop - length * (LifeState.MeshTop - PartReach.Bottom(part.Reach))) * unit);
            }
        }

        // Shortened from below while it crosses a room near a camera, so that it ends over the ceiling.
        private float Lifted(Part part, Vector3 foot, LifeState state, float width, float length)
        {
            if (part == null || part.Reach < 0) return length;
            double up = state.Tall / PartReach.Units;
            if (!Rooms.On) part.Raised = default;
            else part.Raised.Step(Rooms.Lift(part.Reach, foot, state.Height / PartReach.Units, up, width), Rooms.Seconds);
            return part.Raised.Height > 0 ? (float)PartReach.Length(part.Reach, length, part.Raised.Height, up) : length;
        }

        private Transform Child(string name)
        {
            if (!Missing.Contains(name))
                foreach (var t in Root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name && t != Root.transform) return t;
            Plugin.Write.LogWarning($"tornado model: no part '{name}'");
            return null;
        }

        private Part Find(string name, string colour)
        {
            var t = Child(name);
            if (!t) return null;
            var part = new Part { Transform = t, Renderer = t.GetComponent<Renderer>(), Position = t.localPosition };
            var material = part.Renderer ? part.Renderer.sharedMaterial : null;
            if (material)
            {
                if (Has(material, colour)) part.Colour = material.GetColor(colour);
                if (Has(material, "_Wobblepower")) part.Wobble = material.GetFloat("_Wobblepower");
            }
            return part;
        }

        /// <summary>Gives the model the shape of one moment: its place, height and each part's width, length and whether
        /// it shows. Parts hang from the top, so a short one ends higher up.</summary>
        internal void Apply(Vector3 ground, LifeState state)
        {
            if (!Root) return;
            // Its parts are as wide as its size makes them, and stretched to the height it stands.
            float height = (float)state.Height, stretch = (float)(state.Tall / state.Height);
            _stretch = stretch;
            var scale = Prefab.transform.localScale * (height / FullHeight);
            var position = ground;
            if (_funnel == null)
            {
                // No funnel part to shape: the whole model takes its width and length, hanging from the top.
                float length = (float)state.Length;
                position.y += (float)LifeState.MeshTop * scale.y * stretch * (1f - length);
                scale = Vector3.Scale(scale, new Vector3((float)state.Width, length * stretch, (float)state.Width));
            }
            Root.transform.localScale = Mirrored(scale);
            Root.transform.position = position;
            // The funnel turns the cloud's colour as it lifts into it.
            _tint = (float)state.Tint;
            _cloudColour = SkyColours.Cloud(state.Cloud, _super);
            float wide = (float)state.Width;
            Shape(_funnel, wide, Lifted(_funnel, ground, state, wide, (float)state.Length), state.FunnelVisible, "_Colour", -1f, (float)state.Wobble);
            double[] rings = { state.Rings2, state.Rings, state.RingsTop, state.Rings3 };
            for (int i = 0; i < _rings.Length; i++)
            {
                if (_rings[i] == null) continue;
                double r = rings[i];
                float ringWide = (float)state.RingWidth(r) * _rings[i].WidthFactor;
                Shape(_rings[i], ringWide, Lifted(_rings[i], ground, state, ringWide, (float)LifeState.RingLength(r)),
                      LifeState.RingVisible(r), "_BaseColour", (float)LifeState.RingCutoff(r), 1f);
            }
            if (!_cow) return;
            bool shows = state.Cow > 0.001;
            if (_cow.gameObject.activeSelf != shows) _cow.gameObject.SetActive(shows);
            // A cow on a taller one keeps the size it has on a 70 m one.
            float size = (float)state.Cow * Mathf.Min(1f, CowHeight / height);
            _cow.localScale = _cowScale * size;
        }

        private void Shape(Part part, float width, float length, bool visible, string colour, float cutoff, float wobble)
        {
            if (part == null || !part.Renderer) return;
            part.Transform.localScale = new Vector3(width, length * _stretch, width);
            var position = part.Position;
            position.y = _stretch * (position.y + (float)LifeState.MeshTop * (1f - length));
            part.Transform.localPosition = position;
            part.Renderer.enabled = visible;
            var material = part.Renderer.sharedMaterial;
            if (!material) return;
            part.Renderer.GetPropertyBlock(_block);
            if (Has(material, colour))
            {
                var tinted = part.Colour * Mathf.Lerp(_super ? SuperColour : 1f, NightColour, SkyColours.NightShare());
                if (part == _funnel) tinted = Color.Lerp(tinted, _cloudColour, _tint);
                tinted.a = part.Colour.a;
                _block.SetColor(colour, tinted);
            }
            if (_super)
            {
                Slow(material, "_TileSpeed");
                Slow(material, "_TilingSPeed1");   // the game's spelling
                Slow(material, "_TilingSpeed2");
            }
            if (cutoff >= 0f && Has(material, "_Cutoff")) _block.SetFloat("_Cutoff", cutoff);
            if (Has(material, "_Wobblepower")) _block.SetFloat("_Wobblepower", part.Wobble * wobble);
            part.Renderer.SetPropertyBlock(_block);
        }

        private static bool Has(Material material, string name) => !Missing.Contains(name) && material.HasProperty(name);

        private void Slow(Material material, string name)
        {
            if (!material.HasProperty(name)) return;
            _block.SetFloat(name, material.GetFloat(name) * SuperSpin);
        }

        internal void SetVisible(bool on)
        {
            if (_holder) _holder.SetActive(on);
        }

        internal void Destroy()
        {
            if (_holder) Object.Destroy(_holder);
            _holder = null;
            Root = null;
        }

        private static string Strip(GameObject root)
        {
            var removed = new SortedDictionary<string, int>();
            var kept = new SortedDictionary<string, int>();
            int passes = 0, count;
            do
            {
                count = 0;
                foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (c && !Keeps(c)) count += Remove(c, removed);
                foreach (var c in root.GetComponentsInChildren<Collider>(true))
                    if (c) count += Remove(c, removed);
                foreach (var c in root.GetComponentsInChildren<Rigidbody>(true))
                    if (c) count += Remove(c, removed);
                passes++;
            } while (count > 0 && passes < 5);

            foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (c) Add(kept, c.GetType().Name);
            return $"removed=[{Text(removed)}] kept=[{Text(kept)}] passes={passes}";
        }

        // As<> rather than "is": on Game Pass the components come back as base-class wrappers.
        private static bool Keeps(MonoBehaviour c) => ModInterop.As<AnimationSound>(c) != null || ModInterop.As<BaseParticle>(c) != null;

        private static int Remove(Component c, SortedDictionary<string, int> removed)
        {
            var name = c.GetType().Name;
            Object.DestroyImmediate(c);
            if (c) return 0;   // refused: another component requires it, a later pass tries again
            Add(removed, name);
            return 1;
        }

        private static void Add(SortedDictionary<string, int> d, string key) => d[key] = d.TryGetValue(key, out var n) ? n + 1 : 1;

        private static string Text(SortedDictionary<string, int> d) => string.Join(",", d.Select(p => p.Key + "x" + p.Value));
    }
}
