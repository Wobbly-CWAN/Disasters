using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Water
{
    /// <summary>Nothing the mod has had in its hands stays in the air. The game pins what lies still with no player near, and
    /// what is in an unloaded part, without asking what is under it: here neither pin holds while a thing is carried or falls,
    /// and what hangs anyway is let go.</summary>
    internal static class Hanging
    {
        private const float Under = 1f, Far = 60f, Corners = 0.7f, Beside = 4f, Below = 5f;

        private sealed class Item
        {
            internal int Id;
            internal WorldDynamicObject Owner;
            /// <summary>Null for a loose thing.</summary>
            internal PlayerVehicle Vehicle;
            internal Rigidbody Main;
            internal bool Boat, Falling, Carried, Handle, Told, Afloat;
            /// <summary>Not looked at yet: a boat of the world's own that hangs then was built that way.</summary>
            internal bool First;
            internal double Hung, Calm, RefusedUntil;
            internal float Since, Looked, Unlock;
            internal int Frame;

            internal bool There => Owner && Main && Owner.gameObject.activeInHierarchy;
        }

        private static readonly Dictionary<int, Item> Items = new Dictionary<int, Item>();
        private static readonly List<Item> All = new List<Item>(), Down = new List<Item>();
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static GameObject _handle;
        private static int _turn;
        private static float _gathered;
        private static bool _noSwitch, _failed;

        /// <summary>For the self-test only, to see what happens without the keeper. Call <see cref="End"/> first.</summary>
        internal static bool TestOff;

        /// <summary>How many things are being kept unpinned now.</summary>
        internal static int FallingCount => Down.Count;

        /// <summary>How many of those are down on the water, and so take no room from others.</summary>
        internal static int AfloatCount
        {
            get
            {
                int n = 0;
                foreach (var item in Down)
                    if (item.Afloat) n++;
                return n;
            }
        }

        internal static void Watch(WorldDynamicObject owner, PlayerVehicle vehicle, Rigidbody main)
        {
            if (!owner || !main) return;
            int id = owner.GetInstanceID();
            if (Items.ContainsKey(id)) return;
            var item = new Item
            {
                Id = id, Owner = owner, Vehicle = vehicle, Main = main, Looked = Time.fixedTime,
                Boat = Floats(vehicle), First = true,
            };
            Items[id] = item;
            All.Add(item);
        }

        private static bool Floats(PlayerVehicle vehicle) =>
            vehicle && (ModInterop.As<PlayerVehicleSea>(vehicle) != null || vehicle.GetComponent<PlayerSeaPlaneMovement>());

        // While the sea is raised every boat and sea plane is watched, met by the water or not: the game pins one that is made
        // or loaded with no player near at once, over the water it then never touches.
        private static void Gather()
        {
            if (!HighWater.On || Time.fixedTime >= _gathered && Time.fixedTime - _gathered < 1f) return;
            _gathered = Time.fixedTime;
            var manager = UnitySingleton<VehicleManager>.GetRawInstance();
            if (!manager) return;
            foreach (var vehicle in ModInterop.Items<PlayerVehicle>(manager.GetVehicles()))
            {
                if (!vehicle || !vehicle.gameObject.activeInHierarchy || !Floats(vehicle)) continue;
                var owner = vehicle.GetWorldDynamicObject();
                if (owner) Watch(owner, vehicle, owner.GetComponentInChildren<Rigidbody>());
            }
        }

        /// <summary>A tornado has it: never pinned while carried or falling. Called in every lifted step.</summary>
        internal static void Carry(WorldDynamicObject owner, PlayerVehicle vehicle, Rigidbody main)
        {
            if (TestOff || _failed || !owner) return;
            Watch(owner, vehicle, main);
            if (!Items.TryGetValue(owner.GetInstanceID(), out var item)) return;
            item.First = false;
            if (item.Carried)
            {
                if (_noSwitch) DropHolder(item.Owner);
                return;
            }
            item.Carried = true;
            Loosen(item);
        }

        /// <summary>For the self-test.</summary>
        internal static bool Watched(WorldDynamicObject owner) => owner && Items.ContainsKey(owner.GetInstanceID());

        internal static bool Falling(WorldDynamicObject owner) =>
            Down.Count > 0 && owner && Items.TryGetValue(owner.GetInstanceID(), out var item) && item.Falling;

        /// <summary>The sea is raised anew: what hangs is told of again.</summary>
        internal static void NewWater()
        {
            foreach (var item in All) item.Told = false;
        }

        internal static void Step()
        {
            if (TestOff || _failed || All.Count == 0 && !HighWater.On) return;
            long began = Stopwatch.GetTimestamp();
            try
            {
                Gather();
                for (int i = Down.Count - 1; i >= 0; i--) Fall(Down[i]);
                int at = GuardRules.Slice(All.Count, _turn, out int take);
                for (int n = 0; n < take && at < All.Count; n++)
                {
                    var item = All[at];
                    if (!item.There)
                    {
                        Forget(item);
                        continue;
                    }
                    Look(item);
                    at++;
                }
                _turn = at;
            }
            catch (Exception e)
            {
                _failed = true;
                Plugin.Write.LogError($"hanging: stopped in this world after an error: {e}");
            }
            Cost.Add(Cost.Slot.Hanging, began);
        }

        /// <summary>The world or the mod is going: everything is given back.</summary>
        internal static void End()
        {
            for (int i = Down.Count - 1; i >= 0; i--)
            {
                try { GiveBack(Down[i], HangRules.End.Free); }
                catch (Exception e) { Plugin.Write.LogError($"hanging: not given back: {e}"); }
            }
            Down.Clear();
            All.Clear();
            Items.Clear();
            _turn = 0;
            _gathered = 0;
            _failed = false;
        }

        private static void Forget(Item item)
        {
            if (item.Falling) GiveBack(item, HangRules.End.Free);
            Items.Remove(item.Id);
            All.Remove(item);
        }

        private static void Fall(Item item)
        {
            if (!item.There)
            {
                Forget(item);
                return;
            }
            float now = Time.fixedTime;
            if (item.Carried)
            {
                if (ObjectCatch.Holding(item.Id)) return;
                item.Carried = false;
                item.Since = now;
            }
            // It is the driver's now.
            if (Occupied(item))
            {
                GiveBack(item, HangRules.End.Free);
                return;
            }
            if (_noSwitch) DropHolder(item.Owner);
            if (Time.frameCount > item.Frame && item.Vehicle && Weather.ModSea.Locked(item.Vehicle))
            {
                // A mission or a shop has it.
                if (now - item.Since >= HangRules.UnlockFor)
                {
                    GiveBack(item, HangRules.End.Free);
                    item.RefusedUntil = double.MaxValue;
                    var at = item.Main.position;
                    Plugin.Write.LogInfo($"hanging: '{item.Owner.name}' stays up at ({at.x:F0}, {at.y:F0}, {at.z:F0}): something else holds it");
                }
                else if (now >= item.Unlock)
                {
                    item.Vehicle.SetIsOptimized(false);
                    item.Unlock = now + 1f;
                }
                return;
            }
            foreach (var body in item.Owner.GetComponentsInChildren<Rigidbody>()) PlayerCatch.Slow(body);
            var position = item.Main.position;
            bool loaded = Guard.Loaded(position);
            if (!Support(item, loaded, out double bottom, out double support, out double rest, out bool onWater)) return;
            var end = HangRules.Settled(loaded, bottom, rest, bottom - support <= HangRules.Gap, ref item.Calm, item.Main.velocity.magnitude,
                                        Time.fixedDeltaTime, now - item.Since, HighWater.On && !HighWater.Flattened, onWater);
            item.Afloat = HangRules.Floats(bottom - support <= HangRules.Gap, onWater);
            if (end != HangRules.End.No) GiveBack(item, end);
        }

        private static void Look(Item item)
        {
            if (item.Falling) return;
            double seconds = Time.fixedTime - item.Looked;
            item.Looked = Time.fixedTime;
            // The speed first: what moves costs no ray.
            double speed = item.Main.velocity.magnitude;
            if (speed >= HangRules.StillSpeed || Busy(item))
            {
                item.Hung = 0;
                return;
            }
            var position = item.Main.position;
            bool loaded = Guard.Loaded(position);
            if (!Support(item, loaded, out double bottom, out double support, out _, out bool onWater))
            {
                item.Hung = 0;
                return;
            }
            bool kinematic = item.Main.isKinematic;
            bool hangs = HangRules.Hangs(loaded, item.Boat, HangRules.Foreign(kinematic, kinematic && Guard.Stills(item.Owner)), bottom,
                                         support, speed, false, onWater);
            if (item.First)
            {
                item.First = false;
                // A sign or an exhibit: left where the world has it.
                if (HangRules.Exhibit(!Guard.Spawned(item.Owner), hangs))
                {
                    item.RefusedUntil = double.MaxValue;
                    return;
                }
            }
            if (!HangRules.Due(ref item.Hung, hangs, seconds) || !HangRules.Room(Down.Count, AfloatCount)) return;
            if (!item.Told)
            {
                item.Told = true;
                string by = item.Main.isKinematic ? "our stop" : Holder(item.Owner) ? "the unloaded part"
                    : item.Vehicle && Weather.ModSea.Locked(item.Vehicle) ? "the game's pin" : "nothing known";
                Plugin.Write.LogInfo($"hanging: '{item.Owner.name}' hung {bottom - support:F0} m up at ({position.x:F0}, {position.y:F0}, {position.z:F0}), held by {by}: let go");
            }
            Loosen(item);
        }

        private static bool Busy(Item item)
        {
            if (ObjectCatch.Holding(item.Id) || Time.fixedTime < item.RefusedUntil || Occupied(item)) return true;
            var loose = item.Owner.GetComponent<DynamicObject>();
            return loose && loose.HasGrabbers() || Claims.Foreign(item.Main, out _);
        }

        private static bool Occupied(Item item) => item.Vehicle && Candidates.Occupied(item.Vehicle);

        private static void Loosen(Item item)
        {
            Switch(item.Owner, false);
            DropHolder(item.Owner);
            Guard.LetFall(item.Owner);
            if (item.Vehicle)
            {
                if (!_handle)
                {
                    _handle = new GameObject("Disasters falling handle");
                    Object.DontDestroyOnLoad(_handle);
                }
                Weather.ModSea.WakeNear(item.Vehicle);
                if (!item.Handle) item.Vehicle.AddNotAllowedOptimizationHandle(_handle);
                item.Handle = true;
                // The game unpins by itself only for the first handle, and not while the colliders sleep.
                item.Vehicle.SetIsOptimized(false);
            }
            // One that slept in its pin would stay where it is.
            foreach (var body in item.Owner.GetComponentsInChildren<Rigidbody>())
                if (!body.isKinematic) body.WakeUp();
            if (!item.Falling) Down.Add(item);
            item.Falling = true;
            item.Afloat = false;
            item.Since = item.Unlock = Time.fixedTime;
            item.Frame = Time.frameCount;
            item.Hung = item.Calm = 0;
        }

        private static void GiveBack(Item item, HangRules.End end)
        {
            if (item.Handle && item.Vehicle && _handle) item.Vehicle.RemoveNotAllowedOptimizationHandle(_handle);
            item.Handle = item.Falling = item.Carried = item.Afloat = false;
            item.Hung = item.Calm = 0;
            Down.Remove(item);
            if (!item.Owner) return;
            Switch(item.Owner, true);
            if (end != HangRules.End.Pin) return;
            if (item.Main && !item.Main.isKinematic) item.Main.velocity = item.Main.angularVelocity = Vector3.zero;
            // The game's own way to pin it where it is now.
            if (!item.Owner.IsAllowedSceneChange()) item.Owner.SetAllowedSceneChanged(false);
        }

        private static bool Holder(WorldDynamicObject owner)
        {
            foreach (var joint in owner.GetComponentsInChildren<FixedJoint>())
                if (joint.name == "Physics Holder") return true;
            return false;
        }

        private static void DropHolder(WorldDynamicObject owner)
        {
            foreach (var joint in owner.GetComponentsInChildren<FixedJoint>())
                if (joint.name == "Physics Holder") Object.DestroyImmediate(joint.gameObject);
        }

        private static void Switch(WorldDynamicObject owner, bool on)
        {
            if (_noSwitch) return;
            try { SetHolder(owner, on); }
            catch (MissingMethodException)
            {
                _noSwitch = true;
                Plugin.Write.LogWarning("hanging: this game version has no switch for the unloaded part's pin, it is taken off by hand");
            }
        }

        // Kept out of line, so that only this method fails to compile on a game without it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetHolder(WorldDynamicObject owner, bool on) => owner.SetUsePhysicsHolder(on);

        /// <summary>The thing's lowest point and the highest thing under it. False when it has no collider on to tell by.</summary>
        /// <param name="rest">For an unloaded part: where a fall is stopped.</param>
        private static bool Support(Item item, bool loaded, out double bottom, out double support, out double rest, out bool onWater)
        {
            bottom = support = rest = 0;
            onWater = false;
            bool any = false;
            Bounds box = default;
            foreach (var part in item.Owner.GetComponentsInChildren<Collider>())
            {
                if (!part.enabled || part.isTrigger) continue;
                if (any) box.Encapsulate(part.bounds);
                else box = part.bounds;
                any = true;
            }
            if (!any) return false;
            bottom = box.min.y;
            var middle = box.center;
            double x = middle.x, z = middle.z;
            double water = Weather.ModSea.Depth(x, z) > 0.1 ? Weather.ModSea.Level : double.NaN;
            if (Ground.Lake(x, z)) water = HangRules.Highest(water, Ground.Level(x, z), double.NaN);
            double solid = double.NaN;
            if (loaded)
            {
                var from = new Vector3(middle.x, (float)bottom + Under, middle.z);
                for (int i = 0; i < 5; i++)
                {
                    var at = from;
                    if (i > 0) at += new Vector3((i <= 2 ? Corners : -Corners) * box.extents.x, 0f, (i % 2 == 0 ? Corners : -Corners) * box.extents.z);
                    int hits = Touch.Ray(at, Vector3.down, Hits, Far, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    for (int n = 0; n < hits; n++)
                        if (Hits[n].collider && !Hits[n].collider.transform.IsChildOf(item.Owner.gameObject.transform))
                            solid = HangRules.Highest(solid, Hits[n].point.y, double.NaN);
                }
            }
            else
            {
                Weather.ModSea.House(x, z, out double share, out double top);
                double ground = Math.Max(Island.Height(x, z), Weather.ModSea.Bed(x, z) + Weather.ModSea.Paving(x, z));
                double roof = share > 0 ? top : double.NaN;
                solid = HangRules.Highest(ground, roof, double.NaN);
                rest = HangRules.Rest(ground, roof, water);
            }
            support = HangRules.Highest(solid, water, double.NaN);
            // Nothing in reach of the rays: at least that far up.
            if (double.IsNaN(support)) support = bottom + Under - Far;
            onWater = !double.IsNaN(water) && water >= support;
            // A parked vehicle's colliders can be off, so one close below holds it too.
            if (loaded && bottom - support > HangRules.Gap)
            {
                var manager = UnitySingleton<VehicleManager>.GetRawInstance();
                if (manager)
                    foreach (var other in ModInterop.Items<PlayerVehicle>(manager.GetVehicles()))
                    {
                        if (!other || other == item.Vehicle || !other.gameObject.activeInHierarchy) continue;
                        var at = other.transform.position;
                        if (Mathf.Abs(at.x - middle.x) > Beside || Mathf.Abs(at.z - middle.z) > Beside
                            || at.y > bottom || bottom - at.y > Below || at.y + 1 <= support) continue;
                        support = at.y + 1;
                        onWater = false;
                    }
            }
            return true;
        }
    }
}
