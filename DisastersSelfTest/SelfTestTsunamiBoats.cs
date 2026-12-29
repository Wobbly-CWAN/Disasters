// What plan-boats3 adds to part "tsunami": boats that topple, the current in the street, a bumper boat in its pool and, in
// the ride, a driver in a boat that turns over. Part "tsuboats" (plan-boats4, about 9 minutes) is one wave from the east for
// those boats alone: two empty ones in deep water, the driven one side-on, and the bumper boats. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Tsunami;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const string Transport = "795057d1ec4794245bad8e7689a5be19", Yacht = "4f2e53d663a0bb14e86a0014fe35c15c";
        // One of the theme park's three, at the pool's own height.
        private static readonly Vector3 TsuPool = new Vector3(-432.9f, 39.47f, -437.1f);

        // A boat that is turned to the wave just before it gets there.
        private sealed class TsuRoller
        {
            internal string Name;
            internal PlayerVehicle Boat;
            internal bool SideOn, Turned;
            internal double Front = double.NaN, LeastUp = 1, Tilt, Next = double.MinValue;
            internal Bounds Hull;
        }

        // A held boat's height: over the water or the ground until the fall, over whatever is under it from then on.
        private sealed class TsuHigh
        {
            internal string Name, Line, Fall;
            internal PlayerVehicle Boat;
            internal Rigidbody Body;
            internal double Most = double.MinValue, FallMost = double.MinValue, Run, Longest;
        }

        // Something in the street that the current should take along.
        private sealed class TsuThing
        {
            internal string Name;
            internal Rigidbody Body;
            internal Vector3 From, Way;
            internal double Far, Least;
            internal bool Blocked;
            internal Vector3 At => Body.worldCenterOfMass;
        }

        private readonly List<TsuRoller> _tsuRollers = new List<TsuRoller>();
        private readonly List<TsuThing> _tsuThings = new List<TsuThing>();
        private Tracked _tsuCrate, _tsuHeavy;
        private readonly Dictionary<int, TsuHigh> _tsuHigh = new Dictionary<int, TsuHigh>();
        // The part that runs: its checks' first word.
        private string _tsuId = "tsunami";
        // The bumper boats by place: the game may drop or replace one as it drifts.
        private readonly List<Vector3> _tsuBumpers = new List<Vector3>();
        private PlayerVehicle _tsuBumper;
        private Vector3 _tsuBumperFrom, _tsuBumperLast;
        private bool _tsuPoolMoved, _tsuPoolLooked, _tsuBumperDead;
        private int _tsuPoolFound, _tsuPoolOver;
        private double _tsuPoolMost, _tsuPoolRise, _tsuPlayerSide, _tsuPlayerUp, _tsuHardest, _tsuAbove, _tsuAboveRighting, _tsuCurrentLate;
        private bool _tsuPlayerDead;
        private string _tsuUnder;

        private void TsuBoatsReset()
        {
            _tsuRollers.Clear();
            _tsuThings.Clear();
            _tsuHigh.Clear();
            _tsuBumpers.Clear();
            _tsuBumper = null;
            _tsuPoolMoved = _tsuPoolLooked = _tsuBumperDead = false;
            _tsuPoolFound = _tsuPoolOver = 0;
            _tsuPoolMost = _tsuPoolRise = _tsuCurrentLate = double.NaN;
            _tsuPlayerSide = _tsuPlayerUp = _tsuHardest = _tsuAbove = _tsuAboveRighting = 0;
            _tsuPlayerDead = false;
            _tsuUnder = null;
        }

        private static List<PlayerVehicle> TsuBumperBoats() =>
            ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && v.GetComponent<PlayerBumperBoat>()).ToList();

        private IEnumerator TsuPoolFind()
        {
            TsuKeep(TsuPool);
            var loaded = new Outcome();
            yield return Until(TsuLoaded, 20f, loaded);
            var there = TsuBumperBoats().Where(v => (v.transform.position - TsuPool).magnitude < 25f)
                .OrderBy(v => (v.transform.position - TsuPool).sqrMagnitude).ToList();
            _tsuBumpers.AddRange(there.Select(v => v.transform.position));
            _tsuBumper = there.FirstOrDefault();
            if (_tsuBumper) _tsuBumperFrom = _tsuBumperLast = _tsuBumper.transform.position;
            Check(_tsuId + " a bumper boat is in its pool", _tsuBumper,
                  _tsuBumper ? $"{there.Count} at {string.Join(", ", _tsuBumpers.Select(p => p.ToString("F2")))}" : $"none near {TsuPool:F0}, chunks loaded {loaded.Ok}");
        }

        private IEnumerator TsuBoatsMake(List<Tracked> made, Vector3 deep, Vector3 street, Vector3 way)
        {
            TsuBoatsReset();
            float z = deep.z;
            for (int i = 0; i < 60 && ModSea.Depth(deep.x, z) <= 8; i++) z -= 3f;
            var boats = new[] { ("motorboat side-on", MotorBoat, -40f, true), ("motorboat bow-on", MotorBoat, 40f, false), ("transport side-on", Transport, -80f, true), ("yacht side-on", Yacht, -120f, true) };
            foreach (var (name, address, x, side) in boats)
            {
                var at = new Vector3(deep.x + x, 8f, z);
                TsuKeep(at);
                Tracked one = null;
                yield return F23Make("tsunami", address, at, name, t => one = t);
                if (one != null) made.Add(one);
                var vehicle = one?.Original ? one.Original.GetComponent<PlayerVehicle>() : null;
                Check($"tsunami the {name} is there at the start", vehicle, $"at {at:F0}, {ModSea.Depth(at.x, at.z):F1} m of water, {TsuNearest(at):F0} m from a player");
                if (vehicle) _tsuRollers.Add(new TsuRoller { Name = name, Boat = vehicle, SideOn = side });
            }

            Tracked crate = null, heavy = null;
            yield return F23Make("tsunami", Barrel, street + way * 4f + Vector3.up * 0.3f, "stand-in crate", t => crate = t);
            yield return F23Make("tsunami", Barrel, street - way * 9f + Vector3.up * 0.3f, "stand-in heavy thing", t => heavy = t);
            made.AddRange(new[] { crate, heavy }.Where(t => t != null));
            _tsuCrate = crate;
            _tsuHeavy = heavy;

            yield return TsuPoolFind();
        }

        // The crate and the heavy thing from what the game has lying there, if it has; else our two barrels.
        private void TsuPickThings(Vector3 street, PlayerVehicle car)
        {
            var list = new List<Wet.Guard.Candidate>();
            Wet.Guard.Floatable(list);
            var near = list.Where(c => c.Body && !c.Car && (c.Body.position - street).magnitude < 60f).OrderBy(c => (c.Body.position - street).sqrMagnitude).ToList();
            var box = near.FirstOrDefault(c => c.Body.name.IndexOf("crate", StringComparison.OrdinalIgnoreCase) >= 0 && c.Body.mass <= 150f).Body;
            if (!box && _tsuCrate?.Original) box = _tsuCrate.Original.GetComponentInChildren<Rigidbody>();
            var weighty = near.FirstOrDefault(c => c.Body.mass >= 300f && c.Body.mass <= 700f
                                                   && c.Body.GetComponentsInChildren<NWH.DWP2.WaterObjects.WaterObject>(true).Length == 0).Body;
            string how = "from the game's own";
            if (!weighty && _tsuHeavy?.Original)
            {
                weighty = _tsuHeavy.Original.GetComponentInChildren<Rigidbody>();
                weighty.mass = 500f;
                how = "none of 300 to 700 kg lies there: a barrel set to 500 kg";
            }
            foreach (var (name, body, least) in new[] { ("crate", box, 20.0), ("parked car", car ? car.GetComponent<Rigidbody>() : null, 20.0), ("heavy thing", weighty, 5.0) })
                if (body)
                {
                    var from = body.worldCenterOfMass;
                    Sea.Built.Way(from.x, from.z, out double wx, out double wz);
                    _tsuThings.Add(new TsuThing { Name = name, Body = body, From = from, Way = new Vector3((float)wx, 0f, (float)wz), Least = least });
                }
            Info($"DATA tsunami street things ({how}): " + string.Join(", ", _tsuThings.Select(t => $"{t.Name} '{t.Body.name}' {t.Body.mass:F0} kg at {t.From:F0}")));
        }

        private void TsuTurn(TsuRoller one)
        {
            var body = one.Boat.GetComponent<Rigidbody>();
            var at = body.position;
            Sea.Built.Way(at.x, at.z, out double dx, out double dz);
            var forward = one.SideOn ? new Vector3((float)dz, 0f, -(float)dx) : new Vector3((float)-dx, 0f, (float)-dz);
            body.rotation = Quaternion.LookRotation(forward);
            body.velocity = body.angularVelocity = Vector3.zero;
            one.Turned = true;
        }

        private IEnumerator TsuBoatsWatch(TsunamiPlan plan, PlayerVehicle car)
        {
            var street = F23Street;
            var speeds = new Queue<float>();
            var at = new[] { 0.0, 3, 8, 25, 50 };
            int next = 0, steps = 0;
            long floaters = Disasters.Cost.EverOf((int)Disasters.Cost.Slot.Floaters);
            bool picked = false;
            while (_tsuHear && TsuRun != null && Sea.Built != null)
            {
                yield return new WaitForFixedUpdate();
                if (TsuRun == null || Sea.Built == null) break;
                double age = TsuRun.Age;
                steps++;
                double front = TsuFront(plan, street);
                if (!picked && age >= front - 8)
                {
                    picked = true;
                    TsuPickThings(street, car);
                }
                TsuRollersStep(plan, age);

                // The pool: player 2 is brought near once the car on the beach has had its turn, and leaves 20 s after the front.
                double free = (double.IsNaN(_tsuDrivenFront) ? plan.Launch + plan.Shore : _tsuDrivenFront) + 9;
                TsuPoolStep(age, TsuFront(plan, _tsuBumperFrom), free, free + 10);

                // The limits of the whole wave.
                TsuHighStep(age, TsuRun.Phase >= FloodPhase.Fall);
                var character = Character(0);
                if (!character) continue;
                var hip = character.GetHipRigidbody();
                var velocity = hip.velocity;
                _tsuPlayerDead |= age >= front && age <= front + 50 && character.IsDead();
                _tsuPlayerUp = Math.Max(_tsuPlayerUp, velocity.y);
                if (hip.position.y < Sea.Ground(hip.position.x, hip.position.z) - 3 && _tsuUnder == null) _tsuUnder = $"player 1 at {hip.position:F1}";
                foreach (var thing in _tsuThings)
                {
                    if (!thing.Body) continue;
                    thing.Far = Math.Max(thing.Far, Flat(thing.At - thing.From));
                    if (thing.At.y < Sea.Ground(thing.At.x, thing.At.z) - 3 && _tsuUnder == null) _tsuUnder = $"{thing.Name} at {thing.At:F1}";
                }
                if (age < front || age > front + 50.1) continue;
                float flat = Flat(velocity);
                _tsuPlayerSide = Math.Max(_tsuPlayerSide, flat);
                speeds.Enqueue(velocity.magnitude);
                if (speeds.Count > Mathf.CeilToInt(0.1f / Time.fixedDeltaTime)) _tsuHardest = Math.Max(_tsuHardest, speeds.Dequeue() - velocity.magnitude);
                if (next >= at.Length || age - front < at[next]) continue;
                Sea.Built.Way(street.x, street.z, out double wx, out double wz);
                var point = Sea.Built.At(street.x, street.z, age - plan.Launch, Sea.Level);
                double current = Math.Sqrt(point.Ux * point.Ux + point.Uz * point.Uz);
                if (at[next] >= 50) _tsuCurrentLate = current;
                int within = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                    .Count(v => v && v.gameObject.activeInHierarchy && ModInterop.As<PlayerVehicleRoad>(v) != null && Vector3.Distance(v.transform.position, hip.position) <= 110f);
                double ms = (Disasters.Cost.EverOf((int)Disasters.Cost.Slot.Floaters) - floaters) * 1000.0 / Stopwatch.Frequency / Math.Max(1, steps);
                Info($"DATA tsunami street {at[next]:F0} s after the front: current {current:F1} m/s; player 1 {flat:F1} m/s; "
                     + string.Join("; ", _tsuThings.Where(t => t.Body).Select(t => $"{t.Name} {Flat(t.Body.velocity):F1} m/s, {Flat(t.At - t.From):F0} m"))
                     + $"; {Wet.Floaters.CarCount} cars held of {within} within 110 m, tier {Wet.Floaters.Tier}, floating {ms:F3} ms a step");
                next++;
            }
        }

        private void TsuRollersStep(TsunamiPlan plan, double age)
        {
            bool alone = _tsuId == "tsuboats";
            for (int i = _tsuRollers.Count - 1; i >= 0; i--)
            {
                var one = _tsuRollers[i];
                if (!one.Boat) continue;
                var body = one.Boat.GetComponent<Rigidbody>();
                if (!one.Turned)
                {
                    one.Front = TsuFront(plan, body.position);
                    if (age >= one.Front - 5)
                    {
                        double depth = ModSea.Depth(body.position.x, body.position.z);
                        if (alone && !(depth > 5))
                        {
                            Skip(one.SideOn ? $"tsuboats the side-on transport heels over 25 degrees" : $"tsuboats {one.Name}",
                                 $"{depth:F1} m of water at {body.position:F0} as it is to be turned");
                            _tsuRollers.RemoveAt(i);
                            continue;
                        }
                        TsuTurn(one);
                        if (alone) Info($"DATA tsuboats {one.Name} turned at age {age:F1}, front at {one.Front:F1}, at {body.position:F0}, {depth:F1} m of water");
                    }
                }
                double since = age - one.Front;
                if (alone && since >= -1 && since <= 10 && since >= one.Next)
                {
                    one.Next = since + 0.25;
                    TsuRollerData(one, body, since);
                }
                if (since < 0 || since > 10) continue;
                double up = body.transform.up.y;
                one.LeastUp = Math.Min(one.LeastUp, up);
                one.Tilt = Math.Max(one.Tilt, Math.Acos(Math.Max(-1, Math.Min(1, up))) * Mathf.Rad2Deg);
            }
        }

        private void TsuRollerData(TsuRoller one, Rigidbody body, double since)
        {
            var com = body.worldCenterOfMass;
            Sea.Built.Way(com.x, com.z, out double dx, out double dz);
            // 0 is bow-on to the front, 90 side-on.
            double off = Vector3.Angle(Vector3.ProjectOnPlane(body.transform.forward, Vector3.up), new Vector3((float)-dx, 0f, (float)-dz));
            double tilt = Math.Acos(Math.Max(-1, Math.Min(1, body.transform.up.y))) * Mathf.Rad2Deg;
            var other = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v != one.Boat && v.gameObject.activeInHierarchy && v.GetComponent<PlayerBoatMovement>())
                .OrderBy(v => (v.transform.position - com).sqrMagnitude).FirstOrDefault();
            var near = Physics.OverlapBox(body.transform.TransformPoint(one.Hull.center), Vector3.Scale(one.Hull.extents, body.transform.lossyScale) + Vector3.one,
                                          body.rotation, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                .FirstOrDefault(c => !c.transform.IsChildOf(one.Boat.transform));
            Info($"DATA tsuboats {one.Name} at {since:F2} s: bow {off:F0} degrees off the front, tilt {tilt:F0}, {com.y - ModSea.Surface(com.x, com.z):F2} m over the water, "
                 + $"held {Disasters.Weather.WaveBoats.Of(body) != null}, nearest boat {(other ? $"{other.name} {Vector3.Distance(other.transform.position, com):F0} m" : "none")}, "
                 + $"solid within 1 m {(near ? near.name : "none")}");
        }

        // The boat's solid colliders, as a box in its own space.
        private static Bounds TsuHull(PlayerVehicle boat)
        {
            var root = boat.GetComponent<Rigidbody>().transform;
            var hull = new Bounds();
            bool any = false;
            foreach (var collider in boat.GetComponentsInChildren<Collider>())
            {
                if (collider.isTrigger) continue;
                Bounds local;
                if (collider is BoxCollider box) local = new Bounds(box.center, box.size);
                else if (collider is MeshCollider mesh && mesh.sharedMesh) local = mesh.sharedMesh.bounds;
                else if (collider is SphereCollider ball) local = new Bounds(ball.center, Vector3.one * (2f * ball.radius));
                else if (collider is CapsuleCollider pill)
                {
                    var size = Vector3.one * (2f * pill.radius);
                    size[pill.direction] = Mathf.Max(pill.height, 2f * pill.radius);
                    local = new Bounds(pill.center, size);
                }
                else continue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, ((i & 4) >> 1) - 1));
                    var point = root.InverseTransformPoint(collider.transform.TransformPoint(corner));
                    if (any) hull.Encapsulate(point);
                    else hull = new Bounds(point, Vector3.zero);
                    any = true;
                }
            }
            return hull;
        }

        // Player 2 is set beside the pool at `move`, and off to the roof once the boats are looked at, 20 s after the front.
        private void TsuPoolStep(double age, double reaches, double move, double earliest)
        {
            if (_tsuBumpers.Count == 0) return;
            if (_tsuBumper && _tsuBumper.gameObject.activeInHierarchy) _tsuBumperLast = _tsuBumper.transform.position;
            else if (!_tsuBumperDead)
            {
                _tsuBumperDead = true;
                Info($"DATA {_tsuId} the first bumper boat's reference died at age {age:F1}, last at {_tsuBumperLast:F1}, there {(bool)_tsuBumper}");
            }
            double level = ModSea.LevelAt(_tsuBumperFrom.x, _tsuBumperFrom.z);
            _tsuPoolMost = double.IsNaN(_tsuPoolMost) ? level : Math.Max(_tsuPoolMost, level);
            if (!_tsuPoolMoved && age >= move)
            {
                if (_tsuId == "tsunami" && PlayerAt(1).IsSeated == true && _tsuDriven) _tsuDriven.GetActionEnterExitInteract().RequestExit(LocalPc(1));
                else if (Character(1))
                {
                    _tsuPoolMoved = true;
                    var beside = _tsuBumperFrom + new Vector3(15f, 0f, 0f);
                    beside.y = (float)ModSea.Surface(beside.x, beside.z) + 2f;
                    Character(1).SetPlayerPositionAndRotation(beside, Character(1).GetPlayerRotation(), true);
                    Info($"DATA {_tsuId} player 2 to the pool at age {age:F1}, the front there at {reaches:F1}");
                }
            }
            if (!_tsuPoolMoved || _tsuPoolLooked || age < reaches + 20 || age < earliest) return;
            _tsuPoolLooked = true;
            var boats = TsuBumperBoats();
            _tsuPoolFound = boats.Count;
            _tsuPoolRise = 0;
            foreach (var boat in boats)
            {
                var com = boat.GetComponent<Rigidbody>().worldCenterOfMass;
                double over = com.y - ModSea.Surface(com.x, com.z);
                // Every boat found counts, but one where the sea is under the ground lies aground.
                bool aground = ModSea.LevelAt(com.x, com.z) < Sea.Ground(com.x, com.z);
                if (!aground)
                {
                    _tsuPoolOver++;
                    if (Math.Abs(over) > Math.Abs(_tsuPoolRise)) _tsuPoolRise = over;
                }
                Info($"DATA {_tsuId} bumper boat {age - reaches:F0} s after the front: at {com:F1}, {over:F2} m over the water, {(aground ? "aground" : "over water")}, "
                     + $"{Vector3.Distance(com, TsuPool):F0} m from the pool");
            }
            if (Character(1))
            {
                var safe = _f4Roof == default ? F23Street + Vector3.up * 30f : _f4Roof + Vector3.up * 2f;
                Character(1).SetPlayerPositionAndRotation(safe, Character(1).GetPlayerRotation(), true);
            }
        }

        private void TsuHighStep(double age, bool fall)
        {
            foreach (var held in Disasters.Weather.WaveBoats.All)
            {
                if (!held.Handed || !held.Body) continue;
                var com = held.Body.worldCenterOfMass;
                double ground = Sea.Ground(com.x, com.z);
                int id = held.Vehicle.GetInstanceID();
                if (!_tsuHigh.TryGetValue(id, out var one))
                    _tsuHigh[id] = one = new TsuHigh { Name = held.Vehicle.name, Boat = held.Vehicle, Body = held.Body };
                if (com.y < ground - 3 && _tsuUnder == null) _tsuUnder = $"{held.Vehicle.name} at {com:F1}";
                if (fall) continue;
                double water = ModSea.Surface(com.x, com.z), over = com.y - Math.Max(water, ground);
                // One that is righting itself jumps higher.
                if (held.Right.Turning) _tsuAboveRighting = Math.Max(_tsuAboveRighting, over);
                else _tsuAbove = Math.Max(_tsuAbove, over);
                if (over <= one.Most) continue;
                one.Most = over;
                one.Line = $"{one.Name} {over:F1} m at age {age:F1}, at {com:F1}, water {water:F1}, ground {ground:F1}, up.y {held.Body.transform.up.y:F2}, righting {held.Right.Turning}";
            }
            if (!fall) return;
            // Every boat once held, let go or not: one jammed somewhere may well be let go.
            foreach (var one in _tsuHigh.Values)
            {
                if (!one.Boat || !one.Body) { one.Run = 0; continue; }
                var com = one.Body.worldCenterOfMass;
                double ground = Sea.Ground(com.x, com.z), below = double.NaN, over = double.NaN;
                if (com.y - Math.Max(Sea.Flat, ground) > 6)
                {
                    below = TsuBelow(one.Boat, com);
                    over = com.y - below;
                }
                if (!(over > 6)) { one.Run = 0; continue; }
                one.Run += Time.fixedDeltaTime;
                one.Longest = Math.Max(one.Longest, one.Run);
                if (over <= one.FallMost) continue;
                one.FallMost = over;
                one.Fall = $"{over:F1} m at age {age:F1}, at {com:F1}, water {ModSea.Surface(com.x, com.z):F1}, ground {ground:F1}, up.y {one.Body.transform.up.y:F2}, "
                           + $"under it {below:F1}, a player within 60 m {TsuNearest(com) <= 60f}";
            }
        }

        private void TsuHighChecks()
        {
            var worst = _tsuHigh.Values.OrderByDescending(h => h.Most).FirstOrDefault();
            Check(_tsuId + " no held boat over 6 m above the water, 8 while it rights itself", _tsuAbove <= 6 && _tsuAboveRighting <= 8,
                  $"{_tsuAbove:F1} m at most, {_tsuAboveRighting:F1} m righting: {worst?.Line ?? "no boat held"}");
            var high = _tsuHigh.Values.Where(h => h.Fall != null).ToList();
            foreach (var one in high) Info($"DATA {_tsuId} high from the fall on: {one.Name}, {one.Longest:F1} s on end, most {one.Fall}");
            Check(_tsuId + " from the fall on no boat is over 6 m above what is under it for more than 30 s on end", high.All(h => h.Longest <= 30),
                  high.Count == 0 ? "none over 6 m" : string.Join(", ", high.Select(h => $"{h.Name} {h.Longest:F1} s")));
        }

        private void TsuBoatsChecks()
        {
            foreach (var one in _tsuRollers)
            {
                string line = $"front at {one.Front:F1}, up.y {one.LeastUp:F2} at the least, {one.Tilt:F0} degrees from upright at most, there {(bool)one.Boat}";
                if (one.Name == "motorboat side-on") Check(_tsuId + " the side-on motorboat goes over within 10 s of the front", one.LeastUp < 0, line);
                else if (one.Name == "transport side-on") Check(_tsuId + " the side-on transport heels over 25 degrees", one.Tilt > 25, line);
                else Info($"DATA {_tsuId} {one.Name}: {line}");
            }
            string rises = _tsuId + " the bumper boats are within 1 m of the surface 20 s after the front";
            if (_tsuBumpers.Count == 0) Check(rises, false, "no bumper boat at the start");
            else if (_tsuPoolMost <= _tsuBumperFrom.y - 0.3 + 1) Skip(rises, $"the water over the pool got to {_tsuPoolMost:F1} only");
            else Check(rises, _tsuPoolLooked && _tsuPoolFound > 0 && Math.Abs(_tsuPoolRise) <= 1,
                       $"looked {_tsuPoolLooked}, {_tsuPoolFound} there, {_tsuPoolOver} over water, the farthest off {_tsuPoolRise:F2} m, the water over the pool up to {_tsuPoolMost:F1}");
        }

        // The street's limits, asked at the end: the watch runs until the sea is flat.
        private void TsuStreetChecks()
        {
            foreach (var thing in _tsuThings)
            {
                string name = $"tsunami the {thing.Name} is taken over {thing.Least:F0} m";
                var way = thing.Way;
                thing.Blocked = Physics.RaycastAll(thing.From, way, 3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                    .Any(h => !thing.Body || !h.collider.transform.IsChildOf(thing.Body.transform));
                if (thing.Far <= thing.Least && thing.Blocked) Skip(name, "something solid within 3 m down the current");
                else Check(name, thing.Far > thing.Least, $"{thing.Far:F1} m");
            }
            Check("tsunami player 1 goes at most 16 m/s sideways", _tsuPlayerSide <= 16, $"{_tsuPlayerSide:F1} m/s");
            Info($"DATA tsunami player 1's hardest stop: {_tsuHardest:F1} m/s lost in 0.1 s, dead {_tsuPlayerDead}");
            Check("tsunami the street's current is under 0.5 m/s 50 s after the front", _tsuCurrentLate < 0.5, $"{_tsuCurrentLate:F2} m/s");
            TsuHighChecks();
            Check("tsunami player 1 never over 25 m/s up", _tsuPlayerUp <= 25, $"{_tsuPlayerUp:F1} m/s");
            Check("tsunami nothing gets under the map", _tsuUnder == null, _tsuUnder ?? "nothing");
        }

        // After the put-back: the things home, the bumper boats floating in their pool and good to drive.
        private IEnumerator TsuBoatsHome()
        {
            if (_tsuId == "tsunami") TsuStreetChecks();
            else
            {
                TsuHighChecks();
                Check(_tsuId + " nothing gets under the map", _tsuUnder == null, _tsuUnder ?? "nothing");
            }
            foreach (var thing in _tsuThings)
                if (thing.Body) Check($"tsunami the {thing.Name} is home", Vector3.Distance(thing.At, thing.From) <= 5f, $"{Vector3.Distance(thing.At, thing.From):F1} m off");
            var held = Disasters.Weather.WaveBoats.All.Where(b => b.Handed && b.Vehicle).ToList();
            Check(_tsuId + " no boat is still held 30 s after the sea is flat", held.Count == 0, string.Join(", ", held.Select(b => b.Vehicle.name)));
            string home = _tsuId + " the bumper boats are back in their pool, one within 2 m of each start";
            if (_tsuBumpers.Count == 0) { Check(home, false, "none at the start"); yield break; }
            Character().SetPlayerPositionAndRotation(_tsuBumperFrom + new Vector3(0f, 2f, 0f), Character().GetPlayerRotation(), true);
            yield return Wait(8f);
            var boats = TsuBumperBoats();
            var missing = _tsuBumpers.Where(from => !boats.Any(b => Flat(b.transform.position - from) <= 2f && Math.Abs(b.transform.position.y - from.y) <= 0.5f)).ToList();
            Check(home, missing.Count == 0, $"there {string.Join(", ", boats.Select(b => b.transform.position.ToString("F2")))}; "
                                             + $"none at {(missing.Count == 0 ? "no start" : string.Join(", ", missing.Select(p => p.ToString("F2"))))}");
            _tsuBumper = boats.OrderBy(b => (b.transform.position - _tsuBumperFrom).sqrMagnitude).FirstOrDefault();
            if (!_tsuBumper) yield break;
            _tsuBumper.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => PlayerAt(0).IsSeated == true, 10f, seated);
            Check(_tsuId + " player 1 gets into the bumper boat", seated.Ok);
            if (!seated.Ok) yield break;
            var boat = Driven(0);
            var from = boat ? boat.transform.position : default;
            var body = boat ? boat.GetComponent<Rigidbody>() : null;
            bool wetAtStart = boat && boat.GetVehicleMovementBase().IsInWater();
            var pedal = ModPatches.Group(this, "test bumper " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerBumperBoatMovement), "SimulateInput", typeof(BumperBoatInput)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(TsuBumperPedal))));
            float went = 0f, top = 0f, until = Time.time + 6f;
            while (boat && Time.time < until)
            {
                yield return new WaitForFixedUpdate();
                if (!boat) break;
                went = Mathf.Max(went, Flat(boat.transform.position - from));
                if (body) top = Mathf.Max(top, Flat(body.velocity));
            }
            Info($"DATA {_tsuId} bumper boat driven 6 s: farthest {went:F2} m, top speed {top:F2} m/s, from {from:F2} to {(boat ? boat.transform.position.ToString("F2") : "gone")}, "
                 + $"in water {wetAtStart} at the start, {(boat ? boat.GetVehicleMovementBase().IsInWater().ToString() : "gone")} at the end, "
                 + $"kinematic {(body ? body.isKinematic.ToString() : "no body")}, enabled {(boat ? boat.enabled.ToString() : "gone")}");
            Check(_tsuId + " the bumper boat moves when driven", went > 1f, $"{went:F1} m in 6 s, patch {pedal.Active} {pedal.Error}");
            pedal.Harmony.UnpatchSelf();
            if (boat) boat.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            yield return Until(() => PlayerAt(0).IsSeated != true, 10f, new Outcome());
            yield return Teleport(F23Street);
        }

        // One wave from the east for the boats alone.
        private IEnumerator TsuBoatsSection()
        {
            yield return F5Setup();
            _tsuId = "tsuboats";
            var made = new List<Tracked>();
            try
            {
                yield return Ready();
                Disasters.Weather.Tuning.WaveNow = 0;
                yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && Engine.Vortexes.Count == 0, 90f, new Outcome());
                var join = new Outcome();
                yield return JoinLocalPlayer(join);
                Check("tsuboats a second player joins", join.Ok, join.Detail);
                if (!join.Ok) yield break;
                yield return Until(() => Character(1) && DataLoaded(LocalPc(1)) == true, DataLoaded(LocalPc(1)) == null ? 10f : 30f, new Outcome());
                yield return TsuAlone(made);
                Check("tsuboats no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                _tsuHear = false;
                _tsuPicturing = false;
                _throttle = 0f;
                F23Cap(false);
                TsuUnkeep();
                if (_platform) UnityEngine.Object.Destroy(_platform);
                Unpin();
                ShowUi(true);
                if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
                foreach (var one in made)
                    if (one.Original) Despawn(one.Original);
                RestoreFlood5();
            }
        }

        private IEnumerator TsuAlone(List<Tracked> made)
        {
            TsuBoatsReset();
            // Player 2 waits on a roof by the street, whose chunks stay.
            yield return GetOut("tsuboats", 0);
            yield return Teleport(F23Street);
            TsuKeep(F23Street);
            _f4Roof = default;
            Check("tsuboats there is a roof for player 2", F4Roof(), $"at {_f4Roof:F0}");
            if (_f4Roof == default) yield break;
            Character(1).SetPlayerPositionAndRotation(_f4Roof + Vector3.up * 2f, Character(1).GetPlayerRotation(), true);
            yield return Wait(8f);
            PlayerVehicle boat = null;
            yield return TsuSeat(new Vector3(-50f, 7f, -712f), made, got => boat = got);
            if (!boat) yield break;
            foreach (var (name, address, x, side) in new[] { ("transport side-on", Transport, -155f, true), ("motorboat bow-on", MotorBoat, -100f, false) })
            {
                var at = new Vector3(x, 8f, -712f);
                TsuKeep(at);
                Tracked one = null;
                yield return F23Make("tsuboats", address, at, name, t => one = t);
                if (one != null) made.Add(one);
                var vehicle = one?.Original ? one.Original.GetComponent<PlayerVehicle>() : null;
                Check($"tsuboats the {name} is there at the start", vehicle, $"at {at:F0}, {ModSea.Depth(at.x, at.z):F1} m of water");
                if (vehicle) _tsuRollers.Add(new TsuRoller { Name = name, Boat = vehicle, SideOn = side });
            }
            yield return TsuPoolFind();
            yield return Wait(4f);
            foreach (var one in _tsuRollers)
                if (one.Boat) one.Hull = TsuHull(one.Boat);

            _tsuSteps = 0;
            _tsuOurs = 0;
            _tsuFrames.Clear();
            int begun = FloodEvent.Begun;
            var replies = new List<string>();
            ModConsole.Execute(this, Presser, $"tsunami city {TsuEast}", (text, error) => replies.Add((error ? "ERROR " : "") + text));
            var started = new Outcome();
            yield return Until(() => FloodEvent.Begun > begun && TsuPlan != null && ModSea.SurgeReady && Sea.Built != null, 30f, started);
            Check("tsuboats the tsunami begins", started.Ok, string.Join(" | ", replies) + " " + FloodEvent.Debug());
            if (!started.Ok) yield break;
            yield return TsuAge("the surge's own times", () => 5, 30f);
            var plan = TsuPlan;
            if (plan == null) { Check("tsuboats still runs after 5 s", false, FloodEvent.Debug()); yield break; }
            Info($"DATA tsuboats seed {TsuEast}: from {Sea.Built.From:F0} degrees, {ModSea.SurgeSpeeds}, peak {plan.Peak:F1}, launch {plan.Launch:F0}, shore {plan.Shore:F0}");
            _tsuHear = true;
            F23Cap(true);
            Disasters.Cost.Reset();
            SeaCost.Reset();
            StartCoroutine(TsuFrames());
            double front = double.NaN;
            var body = boat ? boat.GetComponent<Rigidbody>() : null;
            // The current's force and sweep: at the first step after the launch with the wave moving, and the first in the fall.
            (double Force, bool Sweeps)? moving = null, falling = null;
            IEnumerator Watch()
            {
                while (_tsuHear && TsuRun != null && Sea.Built != null)
                {
                    yield return new WaitForFixedUpdate();
                    if (TsuRun == null || Sea.Built == null) break;
                    double age = TsuRun.Age;
                    _tsuSteps++;
                    if (boat && (double.IsNaN(front) || age < front - 3)) front = TsuFront(plan, body.worldCenterOfMass);
                    TsuRollersStep(plan, age);
                    double pool = TsuFront(plan, _tsuBumperFrom);
                    TsuPoolStep(age, pool, pool + 3, pool + 20);
                    TsuHighStep(age, TsuRun.Phase >= FloodPhase.Fall);
                    if (moving == null && age > plan.Launch && TsuRun.Phase < FloodPhase.High) moving = (Wet.Currents.Force, ModSea.Sweeps);
                }
            }
            var watch = StartCoroutine(Watch());
            if (boat) StartCoroutine(TsuDriveAt(boat, () => front, true));

            // The pictures, in the order the front gets there: over the bridge at where two fronts meet, the boats on the crest,
            // the pool.
            var seam = new Vector3(-45f, 5f, -712f);
            double due = TsuFront(plan, seam) - 3;
            yield return TsuAge("east-seam", () => due, 180f);
            yield return TsuShot("east-seam", new Vector3(-45f, 110f, -480f), new Vector3(-45f, 5f, -760f), null, due);
            due = TsuFront(plan, new Vector3(-100f, 5f, -712f)) + 1.5;
            yield return TsuAge("boats-crest", () => due, 60f);
            yield return TsuShot("boats-crest", new Vector3(-100f, 75f, -600f), new Vector3(-100f, 35f, -712f), null, due);
            if (_tsuBumpers.Count > 0)
            {
                due = TsuFront(plan, _tsuBumperFrom) + 12;
                yield return TsuAge("pool", () => due, 90f);
                yield return TsuShot("pool", TsuPool + new Vector3(18f, 14f, 0f), TsuPool, null, due);
            }

            yield return TsuAge("the fall", () => plan.Begins(FloodPhase.Fall), 200f);
            yield return Until(() => TsuRun == null || TsuRun.Phase >= FloodPhase.Fall, 30f, new Outcome());
            yield return new WaitForFixedUpdate();
            if (TsuRun != null && TsuRun.Phase == FloodPhase.Fall) falling = (Wet.Currents.Force, ModSea.Sweeps);
            F23Cap(false);
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 480f, over);
            _tsuHear = false;
            if (watch != null) StopCoroutine(watch);
            Check("tsuboats ends with the sea flat", over.Ok && Math.Abs(ModSea.Level - Sea.Flat) < 0.01 && !ModSea.SurgeLive,
                  $"level {ModSea.Level:F2}, {FloodEvent.Debug()}");
            TsuBoatsChecks();
            Check("tsuboats the strong current ends with the wave",
                  moving == (2 * Disasters.Tuning.TsunamiCurrent, true) && falling == (1, false),
                  $"moving {moving?.ToString() ?? "not seen"}, falling {falling?.ToString() ?? "not seen"}");

            // The put-back: nobody near the pool or the boats.
            if (PlayerAt(0).IsSeated == true && Driven(0))
            {
                Driven(0).GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Until(() => PlayerAt(0).IsSeated != true, 10f, new Outcome());
            }
            for (int i = 0; i < 2; i++)
                if (Character(i)) Character(i).SetPlayerPositionAndRotation(_f4Roof + new Vector3(2f * i, 2f, 0f), Character(i).GetPlayerRotation(), true);
            yield return Wait(5f);
            yield return Tidy("tsuboats");
            yield return Wait(25f);
            yield return TsuBoatsHome();
        }

        private static void TsuBumperPedal(ref BumperBoatInput input) => input.acceleration = 1f;

        // The ride: full throttle out against the pull for 5 s, then straight at the wave. If the boat turns over, the driver is
        // out of it. With sideOn it is turned across the wave 1 s before the front, and has to turn over.
        private IEnumerator TsuDriveAt(PlayerVehicle boat, Func<double> front, bool sideOn)
        {
            var body = boat.GetComponent<Rigidbody>();
            var pedal = ModPatches.Group(this, "test throttle " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerBoatMovement), "SimulateInput", typeof(BoatInput)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(Throttle))));
            Check(_tsuId + " the ride's throttle patch applies", pedal.Active, pedal.Error);
            int phase = 0;
            double upside = 0, due = double.NaN, outAt = double.NaN, away = double.NaN, next = double.MinValue;
            bool alive = false, swims = false;
            var side = Quaternion.identity;
            try
            {
                while (boat && TsuRun != null && Sea.Built != null)
                {
                    yield return new WaitForFixedUpdate();
                    if (!boat || TsuRun == null || Sea.Built == null) break;
                    double when = front(), age = TsuRun.Age, since = age - when;
                    if (double.IsNaN(when)) continue;
                    if (since > 20) break;
                    int now = sideOn && since >= -1 ? 3 : since >= -7 ? 2 : since >= -12 ? 1 : 0;
                    if (now == 0) continue;
                    if (now != phase)
                    {
                        phase = now;
                        var at = body.position;
                        Sea.Built.Way(at.x, at.z, out double dx, out double dz);
                        double way = now == 1 ? 1 : -1;
                        body.rotation = Quaternion.LookRotation(now == 3 ? new Vector3((float)dz, 0f, -(float)dx)
                                                                         : new Vector3((float)(way * dx), 0f, (float)(way * dz)));
                        body.angularVelocity = Vector3.zero;
                        if (now == 3) side = body.rotation;
                    }
                    // Side-on alone it came back up: held upside down until the driver is due to be thrown out.
                    if (phase == 3 && double.IsNaN(due))
                    {
                        body.rotation = side * Quaternion.Euler(0f, 0f, 180f);
                        body.angularVelocity = Vector3.zero;
                    }
                    _throttle = 1f;
                    bool seated = PlayerAt(0).IsSeated == true;
                    double up = body.transform.up.y;
                    if (since >= next)
                    {
                        next = since + 0.25;
                        string swimmer = "";
                        if (!double.IsNaN(outAt) && !seated && Character(0))
                        {
                            var hip = Character(0).GetHipRigidbody().position;
                            double under = ModSea.Surface(hip.x, hip.z) - hip.y;
                            swimmer = $", thrown out: {Math.Max(0, under):F1} m under the surface, {Math.Max(0, -under):F1} m over it";
                        }
                        Info($"DATA {_tsuId} ride driven at {since:F2} s: {Flat(body.velocity):F1} m/s over the ground, {Disasters.Weather.WaveBoats.Of(body)?.SpeedThroughWater ?? double.NaN:F1} through the water, up {up:F2}, seated {seated}{swimmer}");
                    }
                    upside = up < 0 && seated && double.IsNaN(due) ? upside + Time.fixedDeltaTime : 0;
                    if (upside >= 1.5) due = age;
                    if (!double.IsNaN(due) && double.IsNaN(outAt) && !seated && Character(0))
                    {
                        outAt = age;
                        away = Vector3.Distance(Character(0).GetPlayerPosition(), body.worldCenterOfMass);
                        alive = !Character(0).IsDead();
                    }
                    if (!double.IsNaN(outAt) && age > outAt + 0.5) swims |= ModSea.Swims(PlayerAt(0));
                }
            }
            finally
            {
                _throttle = 0f;
                pedal.Harmony.UnpatchSelf();
            }
            string thrown = _tsuId + " whoever is in a boat upside down for 1.5 s is out within 1 s, alive, by the hull, and swims";
            if (double.IsNaN(due) && sideOn) Check(thrown, false, "the boat turned side-on was never upside down that long");
            else if (double.IsNaN(due)) Skip(thrown, "the ride's boat was never upside down that long");
            else Check(thrown, outAt - due <= 1 && alive && away <= 6 && swims, $"due at {due:F1}, out at {outAt:F1}, {away:F1} m off, alive {alive}, swims {swims}");
        }
    }
}
