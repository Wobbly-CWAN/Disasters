using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        /// <summary>The car it is, or null.</summary>
        internal Floaters.Car Ride;
        private Weather.ModSea.Meeting _sea;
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
                _sea = Weather.ModSea.Meet(middle.X, middle.Y, middle.Z, speed.Z);
                _asked = true;
            }
            else _sea.Surface += _sea.Uy * seconds;
            var drift = Floaters.Drift(middle.X, middle.Z);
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
        internal const float Take = 70f;
        private const float Keep = 80f, Close = 45f, SeenTo = 300f;
        // Cars while a tsunami's water sweeps.
        private const float SweptTake = 110f, SweptKeep = 120f;

        /// <summary>A car in our hands: its colliders kept on until we let it go.</summary>
        internal sealed class Car
        {
            internal int Id;
            internal PlayerVehicle Vehicle;
            internal Rigidbody Body;
            internal bool Traffic, Manned;
            /// <summary>The step from which it is measured, and since when it has lain.</summary>
            internal int Ready;
            internal float Lain = -1f;
        }

        private const float CarWet = 0.6f, CarDry = 0.3f, LiesAfter = 3f, LockedFor = 10f, Slow = 0.3f;
        private static readonly Vector3 MostCar = new Vector3(1.6f, 1.7f, 6f);

        private static readonly Dictionary<int, Car> Cars = new Dictionary<int, Car>();
        private static readonly List<Guard.Candidate> Wanted = new List<Guard.Candidate>();
        private static readonly Dictionary<int, float> Refused = new Dictionary<int, float>();
        private static readonly List<(float Distance, int Index)> FoundCars = new List<(float, int)>();
        // Cars that lie toppled, with the centre of mass that was theirs.
        private static readonly Dictionary<int, (Rigidbody Body, Vector3 Old)> Weighed = new Dictionary<int, (Rigidbody, Vector3)>();
        // Each measured car's box, in its own space.
        private static readonly Dictionary<int, (V3 Middle, V3 Half)> Sizes = new Dictionary<int, (V3, V3)>();
        private static GameObject _handle;
        private static uint _seed;

        private static readonly Dictionary<int, Buoyant> Held = new Dictionary<int, Buoyant>();
        // When a car's lean began, kept while it isn't ours, so that being let go doesn't start its clock anew.
        private static readonly Dictionary<int, double> Leans = new Dictionary<int, double>();
        private static readonly List<Buoyant> Work = new List<Buoyant>();
        private static readonly List<Guard.Candidate> Candidates = new List<Guard.Candidate>();
        private static readonly List<(float Distance, int Index)> Found = new List<(float, int)>();
        private static readonly HashSet<int> Chosen = new HashSet<int>();
        private static readonly List<int> Gone = new List<int>();
        // Looked up once: what has the game's own floats is left to the game.
        private static readonly Dictionary<int, bool> Own = new Dictionary<int, bool>();
        // And what lies on the bed instead, with its own list.
        private static readonly Dictionary<int, bool> Sinks = new Dictionary<int, bool>();
        private static readonly List<(float Distance, int Index)> FoundBed = new List<(float, int)>();
        private static readonly HashSet<int> Faulty = new HashSet<int>();
        internal static readonly List<Vector3> Players = new List<Vector3>();
        private static readonly Tiers Level = new Tiers();
        private static float _next;
        private static bool _failed, _on;
        private static int _step, _index, _stepsTaken;
        private static double _taken, _mean;

        internal static int Count => Held.Count;
        internal static IEnumerable<Buoyant> All => Held.Values;

        /// <summary>The car is in our hands.</summary>
        internal static bool Has(PlayerVehicle car) => car && Cars.ContainsKey(car.gameObject.GetInstanceID());

        /// <summary>We hold some of it up.</summary>
        internal static bool Carries(int id) => Held.TryGetValue(id, out var thing) && thing.Share > 0;

        /// <summary>For the self-test.</summary>
        internal static int CarCount => Cars.Count;

        /// <summary>0 to 3: how many things float.</summary>
        internal static int Tier => Tuning.FloatTier >= 0 ? Math.Min(3, (int)Math.Round(Tuning.FloatTier)) : Math.Min(Level.Tier, Most);
        private static int Most => Settings.Floating.Value == FloatingThings.Few ? 1 : 3;
        internal static bool Off => Settings.Floating.Value == FloatingThings.None;

        /// <summary>The current the sea has been given, at a place.</summary>
        internal static V3 Drift(double x, double z)
        {
            var drift = Weather.ModSea.Drift;
            if (drift == null) return default;
            drift(x, z, out double vx, out double vz);
            return new V3(vx, 0, vz);
        }

        /// <summary>A car's box as it was measured, or a pickup's.</summary>
        internal static (V3 Middle, V3 Half) Size(int id) =>
            Sizes.TryGetValue(id, out var size) ? size : (new V3(0, 1, 0), new V3(1.6, 1, 3.1));

        /// <summary>The car lies toppled by our weight. For the self-test.</summary>
        internal static bool Weighs(int id) => Weighed.ContainsKey(id);

        // Once a car has gone over, its weight goes to the side it lies on, or its own would roll it back as the water leaves.
        private static void Weigh(Buoyant thing)
        {
            if (thing.Ride.Manned || Weighed.ContainsKey(thing.Id)) return;
            var rotation = thing.Body.rotation;
            var turn = new Q(rotation.x, rotation.y, rotation.z, rotation.w);
            if (!FloatRules.Lies(thing.F, turn.Rotate(thing.F.Up), Time.fixedTime)) return;
            var down = new Q(-turn.X, -turn.Y, -turn.Z, turn.W).Rotate(new V3(0, -1, 0));
            if (FloatRules.OnNose(thing.F, down)) return;
            var com = FloatRules.Ballast(thing.F, down);
            Weighed[thing.Id] = (thing.Body, thing.Body.centerOfMass);
            thing.Body.centerOfMass = new Vector3((float)com.X, (float)com.Y, (float)com.Z);
            thing.F.Com = com;
        }

        /// <summary>The car has its own weight back.</summary>
        internal static void Unweigh(int id)
        {
            if (!Weighed.TryGetValue(id, out var one)) return;
            Weighed.Remove(id);
            if (one.Body) one.Body.centerOfMass = one.Old;
            if (Held.TryGetValue(id, out var thing)) thing.F.Com = new V3(one.Old.x, one.Old.y, one.Old.z);
        }

        /// <param name="keep">Those it says true for stay as they lie.</param>
        internal static void UnweighAll(Func<int, bool> keep = null)
        {
            foreach (int id in new List<int>(Weighed.Keys))
                if (keep == null || !keep(id)) Unweigh(id);
        }

        internal static void Begin(uint seed)
        {
            LetGo();
            Leans.Clear();
            UnweighAll();
            _on = true;
            _seed = seed;
            _next = 0f;
        }

        /// <summary>The world is going.</summary>
        internal static void Forget()
        {
            UnweighAll();
            Sizes.Clear();
            _failed = false;
            Own.Clear();
            Sinks.Clear();
            Faulty.Clear();
            Refused.Clear();
            Leans.Clear();
        }

        /// <summary>Everything let go, and nothing taken until the next <see cref="Begin"/>. Safe to call twice.</summary>
        internal static void LetGo()
        {
            _on = false;
            ReleaseAll();
        }

        private static void ReleaseAll()
        {
            foreach (var car in Cars.Values) Free(car);
            Cars.Clear();
            Wanted.Clear();
            foreach (var thing in Held.Values)
                if (thing.Ride != null && !double.IsPositiveInfinity(thing.F.LeanAt)) Leans[thing.Id] = thing.F.LeanAt;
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
            // One car a step: waking one's colliders is the dear part.
            if (Wanted.Count > 0)
            {
                Wake(Wanted[Wanted.Count - 1]);
                Wanted.RemoveAt(Wanted.Count - 1);
            }
            Gone.Clear();
            foreach (var car in Cars.Values)
                if (car.Ready == _step) Gone.Add(car.Id);
            foreach (int id in Gone) Measured(id);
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
                    if (body.isKinematic || ModPhysics.IsClaimed(body) || ObjectCatch.Holding(thing.OwnerId) || Weather.ModSea.Dry?.Invoke(at) == true) continue;
                    if (thing.Ride != null)
                    {
                        if (thing.Ride.Vehicle && ObjectCatch.Carrying(thing.Ride.Vehicle)) continue;
                        FloatRules.Leaning(ref thing.F, thing.Share, Time.fixedTime, thing.Ride.Manned, seconds);
                    }
                    thing.Push(_step, Distance(at) <= Close, seconds, gravity);
                    if (thing.Ride != null) Weigh(thing);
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
            if (Cars.TryGetValue(id, out var car))
            {
                Cars.Remove(id);
                Free(car);
            }
            if (!Held.TryGetValue(id, out var thing)) return;
            if (thing.Ride != null && !double.IsPositiveInfinity(thing.F.LeanAt)) Leans[id] = thing.F.LeanAt;
            Held.Remove(id);
            Work.Remove(thing);
        }

        // Our own handle: the rest of the mod keeps one book per vehicle, and would give ours back.
        private static void Wake(Guard.Candidate one)
        {
            if (!one.Car || !one.Body || Cars.ContainsKey(one.Id)) return;
            try
            {
                if (!_handle)
                {
                    _handle = new GameObject("Disasters floating handle");
                    UnityEngine.Object.DontDestroyOnLoad(_handle);
                }
                // In the books first: whatever fails after, the handle is taken back.
                Cars[one.Id] = new Car { Id = one.Id, Vehicle = one.Car, Body = one.Body, Traffic = one.Traffic, Ready = _step + 2 };
                Weather.ModSea.WakeNear(one.Car);
                one.Car.AddNotAllowedOptimizationHandle(_handle);
                one.Car.SetIsOptimized(false);
                if (one.Traffic) WetTraffic.Floated(one.Car);
            }
            catch (Exception e)
            {
                if (Faulty.Add(one.Id)) Plugin.Write.LogError($"floating: '{(one.Car ? one.Car.name : "a car")}': {e}");
                Release(one.Id);
            }
        }

        private static void Free(Car car)
        {
            if (!car.Vehicle || !_handle) return;
            try { car.Vehicle.RemoveNotAllowedOptimizationHandle(_handle); }
            catch (Exception e) { Plugin.Write.LogError($"floating: a car wasn't let go: {e}"); }
        }

        // Two steps after it was woken: measured and floated, unless a mission or a shop has it.
        private static void Measured(int id)
        {
            var car = Cars[id];
            try
            {
                if (!car.Vehicle || !car.Body || Weather.ModSea.Locked(car.Vehicle) || !Measure(car.Body, true, out var floating))
                {
                    Refused[id] = Time.fixedTime + LockedFor;
                    Release(id);
                    return;
                }
                floating.Half = new V3(Math.Min(floating.Half.X, MostCar.x), Math.Min(floating.Half.Y, MostCar.y), Math.Min(floating.Half.Z, MostCar.z));
                floating.High = FloatRules.Height(floating.Half, floating.Up);
                floating.Mass = car.Body.mass;
                car.Manned = Disasters.Candidates.Occupied(car.Vehicle);
                floating.Capacity = floating.Mass * FloatRules.CarLift(floating.High) * (car.Manned ? FloatRules.ManLift : 1);
                Sizes[id] = (floating.Middle, floating.Half);
                FloatRules.DrawLean(ref floating, _seed, id, Tuning.FloatLean);
                if (Leans.TryGetValue(id, out double at)) floating.LeanAt = at;
                var owner = car.Vehicle.GetWorldDynamicObject();
                var thing = new Buoyant
                {
                    Id = id, OwnerId = owner ? owner.GetInstanceID() : 0, Index = _index++, Name = car.Vehicle.name, Body = car.Body, F = floating,
                    Ride = car,
                };
                Held[id] = thing;
                Work.Add(thing);
            }
            catch (Exception e)
            {
                if (Faulty.Add(id)) Plugin.Write.LogError($"floating: '{(car.Vehicle ? car.Vehicle.name : "a car")}': {e}");
                Release(id);
            }
        }

        // Twice a second: who is in a car, and which cars have come to lie on dry ground again.
        private static void Look(Buoyant thing)
        {
            var car = thing.Ride;
            if (!car.Vehicle || !car.Body) return;
            car.Manned = Disasters.Candidates.Occupied(car.Vehicle);
            if (car.Manned) Unweigh(thing.Id);
            thing.F.Capacity = thing.F.Mass * FloatRules.CarLift(thing.F.High) * (car.Manned ? FloatRules.ManLift : 1);
            var at = car.Body.position;
            bool lies = car.Body.velocity.magnitude < Slow && Weather.ModSea.Depth(at.x, at.z) < CarDry;
            if (!lies) car.Lain = -1f;
            else if (car.Lain < 0f) car.Lain = Time.fixedTime;
        }

        // Which cars are ours: those we have stay while they are near, new ones come with water at them. Over the tier's
        // number one goes only when it lies still or nobody sees it.
        private static void ChooseCars()
        {
            Wanted.Clear();
            FoundCars.Clear();
            bool sweeps = Weather.ModSea.Sweeps;
            for (int i = 0; i < Candidates.Count; i++)
            {
                var one = Candidates[i];
                if (!one.Car || !one.Body || Faulty.Contains(one.Id)) continue;
                var at = one.Body.position;
                float distance = Distance(at);
                bool ours = Cars.TryGetValue(one.Id, out var car);
                if (distance > (ours ? sweeps ? SweptKeep : Keep : sweeps ? SweptTake : Take)) continue;
                if (ours)
                {
                    if (car.Lain >= 0f && Time.fixedTime - car.Lain >= LiesAfter) continue;
                }
                else if (Refused.TryGetValue(one.Id, out float until) && Time.fixedTime < until
                         || Weather.ModSea.Depth(at.x, at.z) < CarWet || Weather.ModSea.Surface(at.x, at.z) <= at.y) continue;
                FoundCars.Add((distance, i));
            }
            FoundCars.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            int cap = Tiers.CarCap(Tier, sweeps), kept = 0;
            // Those we have count first.
            foreach (var found in FoundCars)
            {
                var one = Candidates[found.Index];
                if (!Cars.ContainsKey(one.Id)) continue;
                var at = one.Body.position;
                if (kept >= cap && (one.Body.velocity.magnitude < Slow || !Townsfolk.Seen(at, SeenTo))) continue;
                Chosen.Add(one.Id);
                kept++;
            }
            foreach (var found in FoundCars)
            {
                var one = Candidates[found.Index];
                if (Cars.ContainsKey(one.Id) || kept >= cap) continue;
                // The last is woken first.
                Wanted.Insert(0, one);
                kept++;
            }
        }

        private static void Choose()
        {
            ReadPlayers();
            Candidates.Clear();
            Guard.Floatable(Candidates);
            Found.Clear();
            FoundBed.Clear();
            for (int i = 0; i < Candidates.Count; i++)
            {
                var one = Candidates[i];
                if (!one.Body || one.Car || Faulty.Contains(one.Id)) continue;
                float distance = Distance(one.Body.position);
                if (distance > (Held.ContainsKey(one.Id) ? Keep : Take)) continue;
                if (!Own.TryGetValue(one.Id, out bool floats))
                    Own[one.Id] = floats = one.Body.GetComponentsInChildren<NWH.DWP2.WaterObjects.WaterObject>(true).Length > 0;
                if (floats) continue;
                if (!Sinks.TryGetValue(one.Id, out bool sinks)) Sinks[one.Id] = sinks = FloatRules.Sinks(one.Body.name, one.Body.mass);
                (sinks ? FoundBed : Found).Add((distance, i));
            }
            Found.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            FoundBed.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            Chosen.Clear();
            int cap = Tiers.Things[Tier];
            for (int i = 0; i < Found.Count && Chosen.Count < cap; i++) Chosen.Add(Candidates[Found[i].Index].Id);
            // The heavy ones only while the water sweeps: after that they are let go again.
            int heavy = Math.Min(FoundBed.Count, Tiers.BedCap(Tier, Weather.ModSea.Sweeps));
            for (int i = 0; i < heavy; i++) Chosen.Add(Candidates[FoundBed[i].Index].Id);
            ChooseCars();
            Gone.Clear();
            foreach (int id in Held.Keys)
                if (!Chosen.Contains(id)) Gone.Add(id);
            foreach (int id in Cars.Keys)
                if (!Chosen.Contains(id) && !Held.ContainsKey(id)) Gone.Add(id);
            foreach (int id in Gone) Release(id);
            Gone.Clear();
            foreach (var thing in Work)
                if (thing.Ride != null) Look(thing);
            // One that lies dry isn't ours any more: got into, it has its own weight back too.
            foreach (var one in Weighed)
            {
                var vehicle = !one.Value.Body || Held.ContainsKey(one.Key) ? null : one.Value.Body.GetComponent<PlayerVehicle>();
                if (vehicle && Disasters.Candidates.Occupied(vehicle)) Gone.Add(one.Key);
            }
            foreach (int id in Gone) Unweigh(id);
            Gone.Clear();
            Found.AddRange(FoundBed);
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
            floating.Bed = Sinks.TryGetValue(one.Id, out bool sinks) && sinks;
            // The water carries 70 % of a heavy one's weight: it stays down, and slides or tumbles there.
            floating.Capacity = floating.Bed ? FloatRules.BedLift * body.mass : FloatRules.Capacity(body.mass);
            var owner = body.GetComponentInParent<WorldDynamicObject>();
            var thing = new Buoyant { Id = one.Id, OwnerId = owner ? owner.GetInstanceID() : 0, Index = _index++, Name = body.name, Body = body, F = floating };
            Held[one.Id] = thing;
            Work.Add(thing);
        }

        /// <summary>The box round a body's solid colliders in its own space, in metres, and its centre of mass there.</summary>
        /// <param name="car">Boxes and meshes only, no wheels.</param>
        internal static bool Measure(Rigidbody body, bool car, out Floating floating)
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
            // A car's roof is never its floor, also when it is measured again upside down.
            floating.Up = car ? new V3(0, 1, 0) : FloatRules.Axis(new V3(up.x, up.y, up.z));
            floating.Com = new V3(com.x, com.y, com.z);
            floating.High = FloatRules.Height(floating.Half, floating.Up);
            return true;
        }
    }
}
