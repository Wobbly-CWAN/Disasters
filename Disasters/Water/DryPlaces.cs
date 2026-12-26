using System;
using System.Collections.Generic;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Disasters.Water
{
    /// <summary>What lies under the ground stays dry under a raised sea: one water mask of the mod's own with a volume for each
    /// such place, and the same volumes for the mod to ask.</summary>
    internal static class DryPlaces
    {
        private const float Square = 50f, Away = -10000f, Gone = 0.2f, Hip = 0.1f;
        private const string MaskName = "Disasters dry places";

        private sealed class Volume
        {
            internal enum Kind { Box, Ball, Capsule, Mesh }

            internal Kind Shape;
            internal GameObject Object;
            internal int Scene;
            internal Vector3 Centre, Half, Axis;
            internal Quaternion Turn;
            internal float Radius, Line;
            internal Collider Mesh;
            internal Bounds Around;
        }

        private static GameObject _mask;
        private static readonly Collider[] AtHip = new Collider[16];
        private static readonly List<Volume> Volumes = new List<Volume>();
        private static readonly Dictionary<long, List<Volume>> Squares = new Dictionary<long, List<Volume>>();
        private static ModHook _unloaded;

        internal static bool Up => _mask;
        /// <summary>For the self-test.</summary>
        internal static int Count => Volumes.Count;

        internal static void Patch(PatchGroup g) =>
            g.Patch(g.Method(typeof(PlayerCharacterMovement), "OnExitedWaterMask", typeof(WaterMask), typeof(Collider)),
                    postfix: new HarmonyMethod(typeof(DryPlaces), nameof(FreshBreath)));

        /// <summary>Before the level moves.</summary>
        internal static void Build()
        {
            Drop();
            _mask = new GameObject(MaskName) { layer = LayerMask.NameToLayer("Water") };
            Object.DontDestroyOnLoad(_mask);
            _mask.AddComponent<Rigidbody>().isKinematic = true;
            // A scene still loading comes through Loaded.
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) AddAll(scene);
            }
            var columns = DryBoxes.Columns;
            for (int i = 0; i < columns.Length; i += 4)
            {
                float top = columns[i + 3] * 0.1f, bottom = (float)DryBoxes.Bottom, wide = (float)DryBoxes.Wide;
                AddBox(new Vector3(columns[i] + wide * 0.5f, (bottom + top) * 0.5f, (columns[i + 1] + columns[i + 2]) * 0.5f),
                       new Vector3(wide, top - bottom, columns[i + 2] - columns[i + 1]));
            }
            var rooms = DryBoxes.Rooms;
            for (int i = 0; i < rooms.Length; i += 6)
                AddBox(new Vector3((rooms[i] + rooms[i + 1]) * 0.5f, (rooms[i + 2] + rooms[i + 3]) * 0.5f, (rooms[i + 4] + rooms[i + 5]) * 0.5f),
                       new Vector3(rooms[i + 1] - rooms[i], rooms[i + 3] - rooms[i + 2], rooms[i + 5] - rooms[i + 4]));
            // Last, with every collider there.
            _mask.AddComponent<WaterMask>();
            _unloaded = ModInterop.Hook(Plugin.Instance, typeof(SceneManager), nameof(SceneManager.sceneUnloaded), (Action<Scene>)Unloaded);
            Weather.ModSea.Dry = Contains;
            Plugin.Write.LogInfo($"high water: {Volumes.Count} dry volumes");
        }

        /// <summary>Moved away first, so that the exits arrive, then destroyed. Safe to call twice.</summary>
        internal static void Drop()
        {
            var mask = Forget();
            if (!mask) return;
            mask.transform.position = new Vector3(0f, Away, 0f);
            Object.Destroy(mask, Gone);
        }

        /// <summary>The world is going: no exits to wait for.</summary>
        internal static void DropWithWorld()
        {
            var mask = Forget();
            if (mask) Object.Destroy(mask);
        }

        private static GameObject Forget()
        {
            var mask = _mask;
            _mask = null;
            Volumes.Clear();
            Squares.Clear();
            _unloaded?.Dispose();
            _unloaded = null;
            Weather.ModSea.Dry = null;
            return mask;
        }

        internal static void Loaded(Scene scene)
        {
            if (!_mask) return;
            try
            {
                int before = Volumes.Count;
                AddAll(scene);
                if (Volumes.Count > before) Plugin.Write.LogInfo($"high water: {Volumes.Count - before} more dry volumes from {scene.name}");
            }
            catch (Exception e) { Plugin.Write.LogError($"high water: the dry places of a scene are missing: {e}"); }
        }

        // The inactive ones too: the game saves many so and switches them on over the frames after the scene has loaded.
        private static void AddAll(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var trigger in root.GetComponentsInChildren<AmbientTrigger>(true))
                    Add(trigger);
        }

        private static void Unloaded(Scene scene)
        {
            int removed = Volumes.RemoveAll(v =>
            {
                if (v.Scene != scene.handle) return false;
                if (v.Object) Object.Destroy(v.Object);
                return true;
            });
            if (removed > 0) Index();
        }

        /// <summary>Whether a place is dry.</summary>
        internal static bool Contains(Vector3 at)
        {
            if (!Squares.TryGetValue(Key(Floor(at.x), Floor(at.z)), out var near)) return false;
            foreach (var volume in near)
                if (volume.Around.Contains(at) && Inside(volume, at)) return true;
            return false;
        }

        private static bool Inside(Volume v, Vector3 at)
        {
            switch (v.Shape)
            {
                case Volume.Kind.Box:
                    var p = v.Turn * (at - v.Centre);
                    return Math.Abs(p.x) <= v.Half.x && Math.Abs(p.y) <= v.Half.y && Math.Abs(p.z) <= v.Half.z;
                case Volume.Kind.Ball:
                    return (at - v.Centre).sqrMagnitude <= v.Radius * v.Radius;
                case Volume.Kind.Capsule:
                    float along = Mathf.Clamp(Vector3.Dot(at - v.Centre, v.Axis), -v.Line, v.Line);
                    return (at - v.Centre - v.Axis * along).sqrMagnitude <= v.Radius * v.Radius;
                default:
                    return v.Mesh && (v.Mesh.ClosestPoint(at) - at).sqrMagnitude < 1e-6f;
            }
        }

        private static void Add(AmbientTrigger trigger)
        {
            var scene = trigger.gameObject.scene;
            if (!DryBoxes.Listed(scene.name + "/" + PathOf(trigger.transform))) return;
            foreach (var source in trigger.GetComponentsInChildren<Collider>(true))
                if (source.isTrigger) Copy(source, scene.handle);
        }

        /// <summary>An object's names from its scene's root down.</summary>
        internal static string PathOf(Transform at)
        {
            var path = at.name;
            for (var up = at.parent; up; up = up.parent) path = up.name + "/" + path;
            return path;
        }

        private static GameObject Child(string name)
        {
            var child = new GameObject(name) { layer = _mask.layer };
            child.transform.SetParent(_mask.transform, false);
            return child;
        }

        private static void AddBox(Vector3 centre, Vector3 size)
        {
            var child = Child("box");
            child.transform.position = centre;
            var box = child.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            Keep(new Volume { Shape = Volume.Kind.Box, Object = child, Centre = centre, Half = size * 0.5f, Turn = Quaternion.identity },
                 new Bounds(centre, size));
        }

        private static void Copy(Collider source, int scene)
        {
            var from = source.transform;
            var s = from.lossyScale;
            var scale = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            var box = ModInterop.As<BoxCollider>(source);
            var ball = ModInterop.As<SphereCollider>(source);
            var capsule = ModInterop.As<CapsuleCollider>(source);
            var mesh = ModInterop.As<MeshCollider>(source);
            if (box != null)
            {
                // Sized in world units, so a mirrored source gives no negative box.
                var child = Child("volume");
                var centre = box.transform.TransformPoint(box.center);
                child.transform.SetPositionAndRotation(centre, from.rotation);
                var copy = child.AddComponent<BoxCollider>();
                copy.isTrigger = true;
                copy.size = Vector3.Scale(box.size, scale);
                var half = copy.size * 0.5f;
                var around = new Bounds(centre, Vector3.zero);
                for (int i = 0; i < 8; i++)
                    around.Encapsulate(centre + from.rotation * Vector3.Scale(half, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                Keep(new Volume { Shape = Volume.Kind.Box, Object = child, Scene = scene, Centre = centre, Half = half, Turn = Quaternion.Inverse(from.rotation) },
                     around);
                return;
            }
            if (ball == null && capsule == null && mesh == null) return;
            var at = Child("volume");
            at.transform.SetPositionAndRotation(from.position, from.rotation);
            at.transform.localScale = s;
            if (ball != null)
            {
                var copy = at.AddComponent<SphereCollider>();
                copy.center = ball.center;
                copy.radius = ball.radius;
                copy.isTrigger = true;
                var centre = from.TransformPoint(ball.center);
                float radius = ball.radius * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
                Keep(new Volume { Shape = Volume.Kind.Ball, Object = at, Scene = scene, Centre = centre, Radius = radius },
                     new Bounds(centre, Vector3.one * (radius * 2f)));
            }
            else if (capsule != null)
            {
                var copy = at.AddComponent<CapsuleCollider>();
                copy.center = capsule.center;
                copy.radius = capsule.radius;
                copy.height = capsule.height;
                copy.direction = capsule.direction;
                copy.isTrigger = true;
                int axis = capsule.direction;
                var centre = from.TransformPoint(capsule.center);
                float radius = capsule.radius * Mathf.Max(scale[(axis + 1) % 3], scale[(axis + 2) % 3]);
                float line = Mathf.Max(0f, capsule.height * scale[axis] * 0.5f - radius);
                var along = from.rotation * (axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward);
                Keep(new Volume { Shape = Volume.Kind.Capsule, Object = at, Scene = scene, Centre = centre, Axis = along, Radius = radius, Line = line },
                     new Bounds(centre, Vector3.one * ((line + radius) * 2f)));
            }
            else
            {
                var copy = at.AddComponent<MeshCollider>();
                copy.sharedMesh = mesh.sharedMesh;
                copy.convex = true;
                copy.isTrigger = true;
                Physics.SyncTransforms();
                Keep(new Volume { Shape = Volume.Kind.Mesh, Object = at, Scene = scene, Mesh = copy }, copy.bounds);
            }
        }

        private static void Keep(Volume volume, Bounds around)
        {
            volume.Around = around;
            Volumes.Add(volume);
            Put(volume);
        }

        private static void Index()
        {
            Squares.Clear();
            foreach (var volume in Volumes) Put(volume);
        }

        private static void Put(Volume volume)
        {
            Vector3 low = volume.Around.min, high = volume.Around.max;
            for (int x = Floor(low.x); x <= Floor(high.x); x++)
                for (int z = Floor(low.z); z <= Floor(high.z); z++)
                {
                    if (!Squares.TryGetValue(Key(x, z), out var list)) Squares[Key(x, z)] = list = new List<Volume>();
                    list.Add(volume);
                }
        }

        private static int Floor(float at) => Mathf.FloorToInt(at / Square);

        private static long Key(int x, int z) => (long)x << 32 | (uint)z;

        // The game knows one mask for a player and leaving any clears it. Ours and the game's own lie in one another, so who is
        // still in one gets it back. Also for ours as it is taken away, which arrives when high water is over already.
        private static void FreshBreath(PlayerCharacterMovement __instance, WaterMask __0, Collider __1)
        {
            if (!__0) return;
            bool ours = __0.gameObject.name == MaskName;
            if (!Fired.On && !ours) return;
            try
            {
                if (ours)
                {
                    Fired.Hook("player OnExitedWaterMask");
                    // Or someone who leaves a dry place deep under water drowns at once.
                    __instance.bDrowning = false;
                }
                var character = __instance.GetComponentInParent<PlayerCharacter>();
                if (!character) return;
                int hits = Touch.Sphere(character.GetPlayerPosition(), Hip, AtHip, LayerMask.GetMask("Water"),
                                                         QueryTriggerInteraction.Collide);
                for (int i = 0; i < hits; i++)
                {
                    var other = AtHip[i] ? AtHip[i].GetComponentInParent<WaterMask>() : null;
                    if (!other || other.gameObject.GetInstanceID() == __0.gameObject.GetInstanceID()) continue;
                    __instance.OnEnteredWaterMask(other, __1);
                    return;
                }
            }
            catch (Exception e) { Fired.Failed(e); }
        }
    }
}
