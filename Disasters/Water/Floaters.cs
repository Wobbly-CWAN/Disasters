using System;
using System.Collections.Generic;
using System.Diagnostics;
using Disasters.Weather;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Water
{
    /// <summary>One body that floats: what is measured of it once, and what a step needs from the last one.</summary>
    internal sealed class Buoyant
    {
        internal int Id, OwnerId, Index;
        internal string Name;
        internal Rigidbody Body;
        internal Floating F;
        internal StuckRule Stuck;
        internal double Share, Speed;
        private ModSea.Meeting _sea;
        private bool _asked;

        /// <summary>One step's forces on it: four values read, two forces given.</summary>
        /// <param name="near">Far off, the sea is asked every fourth step only.</param>
        internal void Push(int step, bool near, double seconds, double gravity)
        {
            var body = Body;
            var position = body.position;
            var rotation = body.rotation;
            var velocity = body.velocity;
            var spinning = body.angularVelocity;
            var at = new V3(position.x, position.y, position.z);
            var turn = new Q(rotation.x, rotation.y, rotation.z, rotation.w);
            var speed = new V3(velocity.x, velocity.y, velocity.z);
            var middle = at + turn.Rotate(F.Middle);
            if (near || !_asked || (Index + step) % 4 == 0)
            {
                _sea = ModSea.Meet(middle.X, middle.Y, middle.Z, speed.Z);
                _asked = true;
            }
            else _sea.Surface += _sea.Uy * seconds;
            var drift = ModSea.Drift?.Invoke(middle.X, middle.Z) ?? default;
            Speed = speed.Length;
            if (Share > 0) drift = Stuck.Step(seconds, speed.Flat.Length, drift, Id);
            var push = FloatRules.Step(F, at, turn, speed, new V3(spinning.x, spinning.y, spinning.z), _sea, drift, gravity, Time.fixedTime);
            Share = push.Share;
            // Out of the water it is left alone, so it can sleep.
            if (push.Share <= 0) return;
            body.AddForce(new Vector3((float)push.Force.X, (float)push.Force.Y, (float)push.Force.Z), ForceMode.Force);
            body.AddTorque(new Vector3((float)push.Torque.X, (float)push.Torque.Y, (float)push.Torque.Z), ForceMode.Force);
        }
    }

    /// <summary>Which of the world's things float, and their step.</summary>
    internal static class Floaters
    {
        private const float Every = 0.5f;
        private const float Take = 70f, Keep = 80f, Close = 45f;

        private static readonly Dictionary<int, Buoyant> Held = new Dictionary<int, Buoyant>();
        private static readonly List<Buoyant> Work = new List<Buoyant>();
        private static readonly List<Guard.Candidate> Candidates = new List<Guard.Candidate>();
        private static readonly List<(float Distance, int Index)> Found = new List<(float, int)>();
        private static readonly HashSet<int> Chosen = new HashSet<int>();
        private static readonly List<int> Gone = new List<int>();
        // Looked up once: what has the game's own floats is left to the game.
        private static readonly Dictionary<int, bool> Own = new Dictionary<int, bool>();
        private static readonly HashSet<int> Faulty = new HashSet<int>();
        internal static readonly List<Vector3> Players = new List<Vector3>();
        private static readonly Tiers Level = new Tiers();
        private static float _next;
        private static bool _failed, _on;
        private static int _step, _index, _stepsTaken;
        private static double _taken, _mean;

        internal static int Count => Held.Count;
        internal static IEnumerable<Buoyant> All => Held.Values;

        /// <summary>0 to 3: how many things float.</summary>
        internal static int Tier => Tuning.FloodTier >= 0 ? Math.Min(3, (int)Math.Round(Tuning.FloodTier)) : Math.Min(Level.Tier, Most);
        private static int Most => Settings.Floating.Value == FloatingThings.Few ? 1 : 3;
        internal static bool Off => Settings.Floating.Value == FloatingThings.None;

        internal static void Begin(uint seed)
        {
            LetGo();
            _on = true;
            _next = 0f;
        }

        /// <summary>The world is going.</summary>
        internal static void Forget()
        {
            _failed = false;
            Own.Clear();
            Faulty.Clear();
        }

        /// <summary>Everything let go, and nothing taken until the next <see cref="Begin"/>. Safe to call twice.</summary>
        internal static void LetGo()
        {
            _on = false;
            ReleaseAll();
        }

        private static void ReleaseAll()
        {
            Held.Clear();
            Work.Clear();
            Candidates.Clear();
        }

        /// <summary>Every frame of a flood: the tier by the frame times.</summary>
        internal static void Frame(double seconds)
        {
            if (Time.timeScale <= 0f) return;
            if (_stepsTaken > 0) _mean = _taken / _stepsTaken;
            _taken = 0;
            _stepsTaken = 0;
            Level.Frame(seconds, _mean, Most);
        }

        /// <summary>What a step of ours and of the debris took, in ms.</summary>
        internal static void Took(long began, bool step)
        {
            _taken += (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            if (step) _stepsTaken++;
        }

        internal static void ReadPlayers()
        {
            Players.Clear();
            foreach (var player in Net.LocalPlayers)
                if (player.Position is Vector3 at) Players.Add(at);
        }

        /// <summary>Metres to the nearest player.</summary>
        internal static float Distance(Vector3 at)
        {
            float best = float.MaxValue;
            foreach (var player in Players) best = Mathf.Min(best, Vector3.Distance(at, player));
            return best;
        }

        /// <summary>Once a physics step while the water is high.</summary>
        internal static void Step()
        {
            if (_failed || !_on) return;
            long began = Stopwatch.GetTimestamp();
            try
            {
                if (Off) ReleaseAll();
                else Stepped();
            }
            catch (Exception e)
            {
                _failed = true;
                Plugin.Write.LogError($"floating stopped after an error: {e}");
                try { LetGo(); }
                catch (Exception again) { Plugin.Write.LogError($"floating: not let go: {again}"); }
            }
            Cost.Add(Cost.Slot.Floaters, began);
            Took(began, true);
        }

        private static void Stepped()
        {
            if (Time.fixedTime >= _next)
            {
                _next = Time.fixedTime + Every;
                Choose();
            }
            _step++;
            double seconds = Time.fixedDeltaTime, gravity = Physics.gravity.magnitude;
            Gone.Clear();
            foreach (var thing in Work)
            {
                try
                {
                    var body = thing.Body;
                    if (!body || !body.gameObject.activeInHierarchy) { Gone.Add(thing.Id); continue; }
                    var at = body.position;
                    // A tornado's claim wins, at the same step.
                    if (body.isKinematic || ModPhysics.IsClaimed(body) || ObjectCatch.Holding(thing.OwnerId) || ModSea.Dry?.Invoke(at) == true) continue;
                    thing.Push(_step, Distance(at) <= Close, seconds, gravity);
                }
                catch (Exception e)
                {
                    if (Faulty.Add(thing.Id)) Plugin.Write.LogError($"floating: '{thing.Name}': {e}");
                    Gone.Add(thing.Id);
                }
            }
            foreach (int id in Gone) Release(id);
        }

        private static void Release(int id)
        {
            if (!Held.TryGetValue(id, out var thing)) return;
            Held.Remove(id);
            Work.Remove(thing);
        }

        private static void Choose()
        {
            ReadPlayers();
            Candidates.Clear();
            Guard.Floatable(Candidates);
            Found.Clear();
            for (int i = 0; i < Candidates.Count; i++)
            {
                var one = Candidates[i];
                if (!one.Body || one.Car || Faulty.Contains(one.Id)) continue;
                float distance = Distance(one.Body.position);
                if (distance > (Held.ContainsKey(one.Id) ? Keep : Take)) continue;
                if (!Own.TryGetValue(one.Id, out bool floats))
                    Own[one.Id] = floats = one.Body.GetComponentsInChildren<NWH.DWP2.WaterObjects.WaterObject>(true).Length > 0
                                           || FloatRules.Sinks(one.Body.name, one.Body.mass);
                if (!floats) Found.Add((distance, i));
            }
            Found.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            Chosen.Clear();
            int cap = Tiers.Things[Tier];
            for (int i = 0; i < Found.Count && Chosen.Count < cap; i++) Chosen.Add(Candidates[Found[i].Index].Id);
            Gone.Clear();
            foreach (int id in Held.Keys)
                if (!Chosen.Contains(id)) Gone.Add(id);
            foreach (int id in Gone) Release(id);
            foreach (var found in Found)
            {
                var one = Candidates[found.Index];
                if (!Chosen.Contains(one.Id) || Held.ContainsKey(one.Id)) continue;
                try { Add(one); }
                catch (Exception e)
                {
                    if (Faulty.Add(one.Id)) Plugin.Write.LogError($"floating: '{(one.Body ? one.Body.name : "a thing")}': {e}");
                }
            }
        }

        private static void Add(Guard.Candidate one)
        {
            var body = one.Body;
            if (!Measure(body, false, out var floating)) return;
            floating.Mass = body.mass;
            floating.Capacity = FloatRules.Capacity(body.mass);
            var owner = body.GetComponentInParent<WorldDynamicObject>();
            var thing = new Buoyant { Id = one.Id, OwnerId = owner ? owner.GetInstanceID() : 0, Index = _index++, Name = body.name, Body = body, F = floating };
            Held[one.Id] = thing;
            Work.Add(thing);
        }

        /// <summary>The box round a body's solid colliders in its own space, in metres, and its centre of mass there.</summary>
        /// <param name="car">Boxes and meshes only, no wheels.</param>
        private static bool Measure(Rigidbody body, bool car, out Floating floating)
        {
            floating = default;
            var at = body.position;
            var back = Quaternion.Inverse(body.rotation);
            var low = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var high = -low;
            bool any = false;
            foreach (var collider in body.GetComponentsInChildren<Collider>())
            {
                if (!collider || collider.isTrigger || car && collider.name.IndexOf("wheel", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                Vector3 centre, half;
                var box = ModInterop.As<BoxCollider>(collider);
                var mesh = box ? null : ModInterop.As<MeshCollider>(collider);
                if (box)
                {
                    centre = box.center;
                    half = box.size * 0.5f;
                }
                else if (mesh && mesh.sharedMesh)
                {
                    centre = mesh.sharedMesh.bounds.center;
                    half = mesh.sharedMesh.bounds.extents;
                }
                else if (!car && ModInterop.As<SphereCollider>(collider) is SphereCollider ball && ball)
                {
                    centre = ball.center;
                    half = Vector3.one * ball.radius;
                }
                else if (!car && ModInterop.As<CapsuleCollider>(collider) is CapsuleCollider capsule && capsule)
                {
                    centre = capsule.center;
                    half = Vector3.one * capsule.radius;
                    half[capsule.direction] = Mathf.Max(capsule.radius, capsule.height * 0.5f);
                }
                else continue;
                var own = collider.transform;
                for (int i = 0; i < 8; i++)
                {
                    var corner = centre + Vector3.Scale(half, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = back * (own.TransformPoint(corner) - at);
                    low = Vector3.Min(low, p);
                    high = Vector3.Max(high, p);
                    any = true;
                }
            }
            if (!any) return false;
            var middle = (low + high) * 0.5f;
            var size = (high - low) * 0.5f;
            var up = back * Vector3.up;
            var com = back * (body.worldCenterOfMass - at);
            floating.Middle = new V3(middle.x, middle.y, middle.z);
            floating.Half = new V3(Math.Max(0.05f, size.x), Math.Max(0.05f, size.y), Math.Max(0.05f, size.z));
            floating.Up = FloatRules.Axis(new V3(up.x, up.y, up.z));
            floating.Com = new V3(com.x, com.y, com.z);
            floating.High = FloatRules.Height(floating.Half, floating.Up);
            return true;
        }
    }
}
