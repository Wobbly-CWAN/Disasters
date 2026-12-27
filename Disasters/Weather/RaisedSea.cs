using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Weather
{
    /// <summary>The game's own sea at another level: its nine tiles, which swimming, drowning, tint and splashes read, and the
    /// middle one's trigger box. Everything is remembered before the first change and given back by <see cref="Lower"/>.</summary>
    internal static partial class RaisedSea
    {
        internal const double Lowest = -1.5, Highest = 225;
        private const int Tiles = 9;
        private const double Change = 0.001;

        private static readonly global::Water[] Waters = new global::Water[Tiles];
        private static global::Water _middle;
        private static BoxCollider _box;
        private static Vector3 _size, _centre;
        private static MeshFilter _filter;
        private static Mesh _holed, _closed;

        /// <summary>Between the first <see cref="Raise"/> and <see cref="Lower"/>.</summary>
        internal static bool Up { get; private set; }

        /// <summary>The tile with the box, round the island's middle; null while not up.</summary>
        internal static global::Water Middle => _middle;

        /// <summary>The nine tiles' renderers, while up.</summary>
        internal static Renderer[] Renderers { get; private set; } = new Renderer[0];

        /// <summary>One of the sea's nine tiles, while up.</summary>
        internal static bool IsTile(global::Water water)
        {
            if (!Up || !water) return false;
            foreach (var tile in Waters)
                if (tile && tile.GetInstanceID() == water.GetInstanceID()) return true;
            return false;
        }

        /// <summary>The sea, waves and all, to this height. In the physics step only: tiles, box and level change in one go.
        /// </summary>
        /// <returns>False where the nine tiles aren't there as the game has them.</returns>
        internal static bool Raise(double level)
        {
            level = Math.Max(Lowest, Math.Min(Highest, level));
            if (!Up)
            {
                if (!Find()) return false;
                Up = true;
                Close();
                DryView.Start();
            }
            else if (!_box) return false;
            if (Math.Abs(level - Sea.Level) <= Change) return true;
            float y = (float)level;
            foreach (var tile in Waters)
                if (tile) Place(tile, y);
            // The box's bottom stays where it was, so nothing deep down is under water before the level gets there.
            Box(level, _size.y, _centre.y, out double size, out double centre);
            _box.size = new Vector3(_size.x, (float)size, _size.z);
            _box.center = new Vector3(_centre.x, (float)centre, _centre.z);
            Sea.SetLevel(level);
            SeaWater.Follow();
            return true;
        }

        /// <summary>Back to the game's flat sea at once. Safe twice, and with the tiles already gone.</summary>
        internal static void Lower()
        {
            Sea.SurgeDrop();
            if (!Up) return;
            Up = false;
            Try(Open);
            Try(() =>
            {
                foreach (var tile in Waters)
                    if (tile) Place(tile, (float)Sea.Flat);
            });
            Try(() =>
            {
                if (!_box) return;
                _box.size = _size;
                _box.center = _centre;
            });
            Try(() => Sea.SetLevel(Sea.Flat));
            Try(SeaWater.Follow);
            Try(DryView.Stop);
            Try(Sea.Lowered);
            Array.Clear(Waters, 0, Tiles);
            Renderers = new Renderer[0];
            _middle = null;
            _box = null;
            _filter = null;
            _holed = null;
        }

        private static void Place(global::Water tile, float y)
        {
            var at = tile.transform.position;
            tile.transform.position = new Vector3(at.x, y, at.z);
        }

        private static bool Find()
        {
            int found = 0;
            BoxCollider box = null;
            global::Water middle = null;
            foreach (var water in Object.FindObjectsOfType<global::Water>())
            {
                var parent = water.transform.parent;
                if (!parent || parent.name != "WaterBounds") continue;
                if (found == Tiles || Math.Abs(water.transform.position.y - Sea.Flat) > Change) return false;
                Waters[found++] = water;
                var its = water.GetComponentInChildren<BoxCollider>();
                if (!its) continue;
                var bounds = its.bounds;
                if (Math.Abs(bounds.center.x) <= bounds.extents.x && Math.Abs(bounds.center.z) <= bounds.extents.z)
                {
                    box = its;
                    middle = water;
                }
            }
            if (found != Tiles || !box) return false;
            _box = box;
            _middle = middle;
            _size = box.size;
            _centre = box.center;
            _filter = middle.GetComponentInChildren<MeshFilter>();
            _holed = _filter ? _filter.sharedMesh : null;
            var renderers = new System.Collections.Generic.List<Renderer>();
            foreach (var tile in Waters)
                renderers.AddRange(tile.GetComponentsInChildren<Renderer>());
            Renderers = renderers.ToArray();
            return true;
        }

        // The middle tile's mesh has holes over the city, the farm and the jungle: one flat quad of its size closes them.
        private static void Close()
        {
            if (!_filter)
            {
                WeatherModule.Write.LogWarning("waves: the middle sea tile has no mesh, so its holes stay");
                return;
            }
            _closed = new Mesh { name = "Disasters closed sea", hideFlags = HideFlags.DontUnloadUnusedAsset };
            _closed.vertices = new[]
            {
                new Vector3(-5000f, 0f, -5000f), new Vector3(-5000f, 0f, 5000f), new Vector3(5000f, 0f, 5000f), new Vector3(5000f, 0f, -5000f),
            };
            _closed.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _closed.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            _closed.bounds = new Bounds(Vector3.zero, new Vector3(10000f, 0.01f, 10000f));
            _filter.sharedMesh = _closed;
        }

        private static void Open()
        {
            if (!_closed) return;
            if (_filter && _filter.sharedMesh == _closed) _filter.sharedMesh = _holed;
            Object.Destroy(_closed);
            _closed = null;
        }

        private static void Try(Action step)
        {
            try { step(); }
            catch (Exception e) { WeatherModule.Write.LogError($"waves: the raised sea wasn't put back: {e}"); }
        }
    }
}
