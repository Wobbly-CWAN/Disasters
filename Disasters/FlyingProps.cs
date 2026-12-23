using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Disasters
{
    /// <summary>The junk flying round one tornado: bare meshes, nothing that collides, moves anything or is networked.
    /// </summary>
    internal sealed class FlyingProps
    {
        /// <summary>Test only: draw none, for the cost comparison.</summary>
        internal static bool Off;
        /// <summary>How long all the props took to place in the last frame that had any.</summary>
        internal static double LastMilliseconds { get; private set; }
        private static int _frame = -1;

        private sealed class Item
        {
            internal GameObject Object;
            internal MeshRenderer Renderer;
            internal PropModel Model;
            internal Vector3 Axis;
            internal readonly PropLanding Landing = new PropLanding();
            /// <summary>Loaded while it was already flying: it waits for a moment it can appear without popping.</summary>
            internal bool Waits;
        }

        private readonly Vortex _vortex;
        private readonly Transform _holder;
        private FlyingPlan _plan;
        private Item[] _items;
        private bool _late;

        /// <summary>How many are drawn now, and how many it has.</summary>
        internal int Shown { get; private set; }
        internal int Count => _items?.Length ?? 0;

        internal FlyingProps(Vortex vortex, Transform holder)
        {
            _vortex = vortex;
            _holder = holder;
        }

        internal void Apply()
        {
            double age = _vortex.Age;
            if (age < 0) return;   // nothing before touchdown, when the path and the growth are decided
            if (!LookAssets.Done) { _late = true; return; }
            var watch = Stopwatch.StartNew();
            if (_plan == null) Build();
            var entry = _vortex.Entry;
            double? stopAge = entry.EndedAt.HasValue ? entry.Age(entry.EndedAt.Value) : (double?)null;
            Shown = 0;
            for (int i = 0; i < _items.Length; i++)
            {
                var item = _items[i];
                var pose = _plan.At(i, age, stopAge);
                bool show = pose.Shown && !Off;
                double y = _vortex.Foot.y + pose.Y;
                if (show && pose.Thrown)
                {
                    show = item.Landing.Shows(_plan, i, pose, _vortex.Foot.y, Ground.Terrain);
                    y = item.Landing.Base + pose.Y;
                }
                if (item.Waits && (!show || pose.Scale < 0.05)) item.Waits = false;
                show &= !item.Waits;
                var model = item.Model;
                var scale = model.Scale * (float)pose.Scale;
                var centre = new Vector3((float)pose.X, (float)y, (float)pose.Z);
                // Gone while it is in a room, or mostly so.
                if (show)
                {
                    var half = Vector3.Scale(model.Mesh.bounds.extents, scale);
                    show = Rooms.Fit(centre, Mathf.Max(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z))) > 0.5f;
                }
                if (item.Renderer.enabled != show) item.Renderer.enabled = show;
                if (!show) continue;
                Shown++;
                var rotation = Quaternion.AngleAxis((float)pose.Turn, item.Axis) * model.Rotation;
                var transform = item.Object.transform;
                transform.localScale = scale;
                // Turned round its middle.
                transform.SetPositionAndRotation(centre - rotation * Vector3.Scale(scale, model.Centre), rotation);
            }
            if (_frame != Time.frameCount) { _frame = Time.frameCount; LastMilliseconds = 0; }
            LastMilliseconds += watch.Elapsed.TotalMilliseconds;
        }

        private void Build()
        {
            var plan = new FlyingPlan(_vortex.Entry.Plan, _vortex.Entry.Order, LookAssets.LoadedProps());
            var items = new Item[plan.Props];
            for (int i = 0; i < items.Length; i++)
            {
                var kind = PropKind.All[plan.Kind(i)];
                var model = LookAssets.Prop(plan.Kind(i));
                var o = new GameObject("Disasters flying " + kind.Name);
                o.transform.SetParent(_holder, false);
                o.AddComponent<MeshFilter>().sharedMesh = model.Mesh;
                var renderer = o.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = model.Materials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.enabled = false;
                plan.Axis(i, out var x, out var y, out var z);
                items[i] = new Item { Object = o, Renderer = renderer, Model = model, Axis = new Vector3((float)x, (float)y, (float)z), Waits = _late };
            }
            _plan = plan;
            _items = items;
        }

        internal void Hide()
        {
            if (_items == null) return;
            foreach (var item in _items)
                if (item.Renderer) item.Renderer.enabled = false;
            Shown = 0;
        }
    }
}
