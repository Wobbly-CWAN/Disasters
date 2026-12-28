// What plan-boats3 adds to part "tsunami": boats that topple, the current in the street, a bumper boat in its pool and, in
// the ride, a driver in a boat that turns over. Test copies only.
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
            internal double Front = double.NaN, LeastUp = 1, Tilt;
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
        private PlayerVehicle _tsuBumper;
        private Vector3 _tsuBumperFrom;
        private double _tsuPoolMost, _tsuPoolRise, _tsuPlayerSide, _tsuPlayerUp, _tsuHardest, _tsuAbove, _tsuCurrentLate;
        private bool _tsuPlayerDead;
        private string _tsuUnder;

        private IEnumerator TsuBoatsMake(List<Tracked> made, Vector3 deep, Vector3 street, Vector3 way)
        {
            _tsuRollers.Clear();
            _tsuThings.Clear();
            _tsuBumper = null;
            _tsuPoolMost = _tsuPoolRise = _tsuCurrentLate = double.NaN;
            _tsuPlayerSide = _tsuPlayerUp = _tsuHardest = _tsuAbove = 0;
            _tsuPlayerDead = false;
            _tsuUnder = null;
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

            TsuKeep(TsuPool);
            var loaded = new Outcome();
            yield return Until(TsuLoaded, 20f, loaded);
            _tsuBumper = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && v.GetComponent<PlayerBumperBoat>() && (v.transform.position - TsuPool).magnitude < 25f)
                .OrderBy(v => (v.transform.position - TsuPool).sqrMagnitude).FirstOrDefault();
            if (_tsuBumper) _tsuBumperFrom = _tsuBumper.transform.position;
            Check("tsunami a bumper boat is in its pool", _tsuBumper, _tsuBumper ? $"at {_tsuBumperFrom:F2}" : $"none near {TsuPool:F0}, chunks loaded {loaded.Ok}");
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
            bool picked = false, moved = false, looked = false, parked = false;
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
                foreach (var one in _tsuRollers)
                {
                    if (!one.Boat) continue;
                    var body = one.Boat.GetComponent<Rigidbody>();
                    if (!one.Turned)
                    {
                        one.Front = TsuFront(plan, body.position);
                        if (age >= one.Front - 5) TsuTurn(one);
                    }
                    double since = age - one.Front;
                    if (since < 0 || since > 10) continue;
                    double up = body.transform.up.y;
                    one.LeastUp = Math.Min(one.LeastUp, up);
                    one.Tilt = Math.Max(one.Tilt, Math.Acos(Math.Max(-1, Math.Min(1, up))) * Mathf.Rad2Deg);
                }

                // The pool: player 2 is brought near once the car on the beach has had its turn, and leaves 20 s after the front.
                if (_tsuBumper)
                {
                    var pool = _tsuBumper.transform.position;
                    double reaches = TsuFront(plan, _tsuBumperFrom);
                    double level = ModSea.LevelAt(pool.x, pool.z);
                    _tsuPoolMost = double.IsNaN(_tsuPoolMost) ? level : Math.Max(_tsuPoolMost, level);
                    double free = (double.IsNaN(_tsuDrivenFront) ? plan.Launch + plan.Shore : _tsuDrivenFront) + 9;
                    if (!moved && age >= free)
                    {
                        if (PlayerAt(1).IsSeated == true && _tsuDriven) _tsuDriven.GetActionEnterExitInteract().RequestExit(LocalPc(1));
                        else if (Character(1))
                        {
                            moved = true;
                            var beside = _tsuBumperFrom + new Vector3(15f, 0f, 0f);
                            beside.y = (float)ModSea.Surface(beside.x, beside.z) + 2f;
                            Character(1).SetPlayerPositionAndRotation(beside, Character(1).GetPlayerRotation(), true);
                            Info($"DATA tsunami player 2 to the pool at age {age:F1}, the front there at {reaches:F1}");
                        }
                    }
                    if (moved && !looked && age >= reaches + 20 && age >= free + 10)
                    {
                        looked = true;
                        var com = _tsuBumper.GetComponent<Rigidbody>().worldCenterOfMass;
                        _tsuPoolRise = com.y - ModSea.Surface(com.x, com.z);
                        Info($"DATA tsunami bumper boat {age - reaches:F0} s after the front: at {com:F1}, {_tsuPoolRise:F2} m over the water, started {_tsuBumperFrom:F1}");
                        if (!parked && Character(1))
                        {
                            parked = true;
                            var safe = _f4Roof == default ? F23Street + Vector3.up * 30f : _f4Roof + Vector3.up * 2f;
                            Character(1).SetPlayerPositionAndRotation(safe, Character(1).GetPlayerRotation(), true);
                        }
                    }
                }

                // The limits of the whole wave.
                foreach (var held in Disasters.Weather.WaveBoats.All)
                {
                    if (!held.Handed || !held.Body) continue;
                    var com = held.Body.worldCenterOfMass;
                    double ground = Sea.Ground(com.x, com.z);
                    _tsuAbove = Math.Max(_tsuAbove, com.y - Math.Max(ModSea.Surface(com.x, com.z), ground));
                    if (com.y < ground - 3 && _tsuUnder == null) _tsuUnder = $"{held.Vehicle.name} at {com:F1}";
                }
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

        private void TsuBoatsChecks()
        {
            foreach (var one in _tsuRollers)
            {
                string line = $"front at {one.Front:F1}, up.y {one.LeastUp:F2} at the least, {one.Tilt:F0} degrees from upright at most, there {(bool)one.Boat}";
                if (one.Name == "motorboat side-on") Check("tsunami the side-on motorboat goes over within 10 s of the front", one.LeastUp < 0, line);
                else if (one.Name == "transport side-on") Check("tsunami the side-on transport heels over 25 degrees", one.Tilt > 25, line);
                else Info($"DATA tsunami {one.Name}: {line}");
            }
            const string rises = "tsunami the bumper boat rises within 1 m of the surface by 20 s after the front";
            if (!_tsuBumper) Check(rises, false, "no bumper boat");
            else if (_tsuPoolMost <= _tsuBumperFrom.y - 0.3 + 1) Skip(rises, $"the water over the pool got to {_tsuPoolMost:F1} only");
            else Check(rises, Math.Abs(_tsuPoolRise) <= 1, $"{_tsuPoolRise:F2} m over the water, the water over the pool up to {_tsuPoolMost:F1}");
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
            Check("tsunami no held boat over 6 m above the water", _tsuAbove <= 6, $"{_tsuAbove:F1} m at most");
            Check("tsunami player 1 never over 25 m/s up", _tsuPlayerUp <= 25, $"{_tsuPlayerUp:F1} m/s");
            Check("tsunami nothing gets under the map", _tsuUnder == null, _tsuUnder ?? "nothing");
        }

        // After the put-back: the things home, the bumper boat floating in its pool and good to drive.
        private IEnumerator TsuBoatsHome()
        {
            TsuStreetChecks();
            foreach (var thing in _tsuThings)
                if (thing.Body) Check($"tsunami the {thing.Name} is home", Vector3.Distance(thing.At, thing.From) <= 5f, $"{Vector3.Distance(thing.At, thing.From):F1} m off");
            var held = Disasters.Weather.WaveBoats.All.Where(b => b.Handed && b.Vehicle).ToList();
            Check("tsunami no boat is still held 30 s after the sea is flat", held.Count == 0, string.Join(", ", held.Select(b => b.Vehicle.name)));
            const string home = "tsunami the bumper boat is back in its pool, within 2 m of its start";
            if (!_tsuBumper) { Check(home, false, "gone"); yield break; }
            Character().SetPlayerPositionAndRotation(_tsuBumperFrom + new Vector3(0f, 2f, 0f), Character().GetPlayerRotation(), true);
            yield return Wait(8f);
            if (!_tsuBumper) { Check(home, false, "gone"); yield break; }
            var at = _tsuBumper.transform.position;
            Check(home, Flat(at - _tsuBumperFrom) <= 2f && Math.Abs(at.y - _tsuBumperFrom.y) <= 0.5f, $"at {at:F2}, started {_tsuBumperFrom:F2}");
            _tsuBumper.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => PlayerAt(0).IsSeated == true, 10f, seated);
            Check("tsunami player 1 gets into the bumper boat", seated.Ok);
            if (!seated.Ok) yield break;
            var pedal = ModPatches.Group(this, "test bumper " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerBumperBoatMovement), "SimulateInput", typeof(BumperBoatInput)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(TsuBumperPedal))));
            yield return Wait(2f);
            var boat = Driven(0);
            var from = boat ? boat.transform.position : default;
            yield return Wait(4f);
            float went = boat ? Flat(boat.transform.position - from) : 0f;
            Check("tsunami the bumper boat moves when driven", went > 1f, $"{went:F1} m in 4 s, patch {pedal.Active} {pedal.Error}");
            pedal.Harmony.UnpatchSelf();
            if (boat) boat.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            yield return Until(() => PlayerAt(0).IsSeated != true, 10f, new Outcome());
            yield return Teleport(F23Street);
        }

        private static void TsuBumperPedal(ref BumperBoatInput input) => input.acceleration = 1f;

        // The ride: full throttle out against the pull for 5 s, then straight at the wave. If the boat turns over, the driver is
        // out of it.
        private IEnumerator TsuDriveAt(PlayerVehicle boat, Func<double> front)
        {
            var body = boat.GetComponent<Rigidbody>();
            var pedal = ModPatches.Group(this, "test throttle " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerBoatMovement), "SimulateInput", typeof(BoatInput)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(Throttle))));
            Check("tsunami the ride's throttle patch applies", pedal.Active, pedal.Error);
            int phase = 0;
            double upside = 0, due = double.NaN, outAt = double.NaN, away = double.NaN, next = double.MinValue;
            bool alive = false, swims = false;
            try
            {
                while (boat && TsuRun != null && Sea.Built != null)
                {
                    yield return new WaitForFixedUpdate();
                    if (!boat || TsuRun == null || Sea.Built == null) break;
                    double when = front(), age = TsuRun.Age, since = age - when;
                    if (double.IsNaN(when)) continue;
                    if (since > 20) break;
                    int now = since >= -7 ? 2 : since >= -12 ? 1 : 0;
                    if (now == 0) continue;
                    if (now != phase)
                    {
                        phase = now;
                        var at = body.position;
                        Sea.Built.Way(at.x, at.z, out double dx, out double dz);
                        double way = now == 1 ? 1 : -1;
                        body.rotation = Quaternion.LookRotation(new Vector3((float)(way * dx), 0f, (float)(way * dz)));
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
                        Info($"DATA tsunami ride driven at {since:F2} s: {Flat(body.velocity):F1} m/s over the ground, {Disasters.Weather.WaveBoats.Of(body)?.SpeedThroughWater ?? double.NaN:F1} through the water, up {up:F2}, seated {seated}{swimmer}");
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
            const string thrown = "tsunami whoever is in a boat upside down for 1.5 s is out within 1 s, alive, by the hull, and swims";
            if (double.IsNaN(due)) Skip(thrown, "the ride's boat was never upside down that long");
            else Check(thrown, outAt - due <= 1 && alive && away <= 6 && swims, $"due at {due:F1}, out at {outAt:F1}, {away:F1} m off, alive {alive}, swims {swims}");
        }
    }
}
