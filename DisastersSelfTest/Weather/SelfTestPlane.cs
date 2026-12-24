// Only = next,plane: the sea plane on the waves (S1 to S8), about 6 minutes in the sea. Take-off in calm water (T0) and at
// 12 m, riding, landing, a claim, left empty, and the sea off again.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters.Weather;
using ModdingToolkit;
using NWH.DWP2.WaterObjects;
using UnityEngine;
using Settings = Disasters.Settings;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const string SeaPlane = "9092e80e2b44687468c21f951bf321cc";
        private const float PlaneClear = 1f, PlaneHeld = 3f, PlaneTry = 10f;

        private sealed class PlaneRun
        {
            internal Sailing Boat;
            // The float's points in the body's space, as built.
            internal Vector3[] Hull;
            internal string Floats;
            /// <summary>Seconds to 1 m clear, or -1; and the steps in a trough under the flat level where the engine still pulled.</summary>
            internal float Took, T0;
            internal int Troughs, Pulled;
        }

        // Mode = joint1 asks only for spawning, riding, take-off and landing at 12 m.
        private bool _planeShort;
        // Asked right before the landing: true leaves it out, for a run short of time.
        private Func<bool> _planeNoLanding;

        // Each row has its own limit and makes what it needs itself, so one that fails leaves the others to run.
        private IEnumerator PlaneSection(Weathers w)
        {
            yield return OnDeck();
            w.Set(w.Calm, 1800f);
            double time = Tuning.WaveTime, waves = Tuning.Waves, flip = Tuning.WaveFlip;
            Tuning.WaveTime = 10;
            var run = new PlaneRun { T0 = -1f };
            StickOn();
            try
            {
                yield return Guard("next S0 the sea plane spawned", PlaneMass(run), 60f);
                if (!_planeShort) yield return Guard("next S1 calm water", PlaneCalm(run), 90f);
                if (!_planeShort) yield return Guard("next S9 1.5 m", PlaneSmall(run), 120f);
                yield return Guard("next S2 riding 12 m", PlaneRiding(run), 130f);
                yield return Guard("next S3 take-off 12 m", PlaneTakeOffs(run), 120f);
                if (_planeNoLanding?.Invoke() == true) Skip("next S4 landing 12 m", "no time left in the run");
                else yield return Guard("next S4 landing 12 m", PlaneLandings(run), 140f);
                if (!_planeShort) yield return Guard("next S5 take-off 16 m", PlaneDisaster(run), 100f);
                if (!_planeShort) yield return Guard("next S6 claim", PlaneClaimRow(run), 90f);
                if (!_planeShort) yield return Guard("next S7 empty", EmptyPlane(run), 200f);
                Unpin();
                if (!_planeShort) yield return Guard("next S10 a boat as before", PlaneBoatRow(run), 100f);
                if (!_planeShort) yield return Guard("next S8 sea off", SeaOff(run), 150f);
            }
            finally
            {
                _planeStick = null;
                StickOff();
                Tuning.WaveTime = time;
                Tuning.Waves = waves;
                Tuning.WaveFlip = flip;
                Unpin();
            }
        }

        // The plane there, spawned again if it is gone; with a pilot, the player in its driver's seat.
        private IEnumerator PlaneReady(PlaneRun run, string id, bool pilot, Outcome ok)
        {
            ok.Ok = false;
            _planeStick = null;
            Unpin();
            if (run.Boat != null) Refind(run.Boat);
            if (run.Boat == null || !run.Boat.Vehicle)
            {
                if (run.Boat != null)
                {
                    Info($"DATA {id}: the plane was gone, last at {run.Boat.Last}; a new one");
                    _fleet.Remove(run.Boat);
                    run.Boat = null;
                    yield return OnDeck();
                }
                yield return Launch("sea plane", SeaPlane, 0f, 30f, 180f);
                run.Boat = _fleet.FirstOrDefault(b => b.Vehicle && b.Vehicle.GetComponent<PlayerSeaPlaneMovement>());
                if (run.Boat == null) { Check($"{id}: a sea plane is there", false, "none was spawned"); yield break; }
                yield return Wait(3f);
                Refind(run.Boat);
                if (!run.Boat.Vehicle) { Check($"{id}: a sea plane is there", false, $"gone 3 s after the spawn, last at {run.Boat.Last}"); yield break; }
                run.Hull = HullOf(run.Boat);
                if (run.Floats == null) run.Floats = FloatValues(run.Boat);
            }
            if (!pilot) { ok.Ok = true; yield break; }
            var seated = new Outcome();
            yield return Aboard(run.Boat, id, seated);
            var v = run.Boat.Vehicle;
            bool flies = seated.Ok && v && v.GetDriverPlayerController() && v.IsVehicleEnabled();
            Check($"{id}: the pilot is the driver and the plane is on", flies,
                  $"seated {Presser.IsSeated == true}, driver {(v && v.GetDriverPlayerController())}, enabled {(v && v.IsVehicleEnabled())}");
            ok.Ok = flies;
        }

        private IEnumerator PlaneMass(PlaneRun run)
        {
            var ok = new Outcome();
            yield return PlaneReady(run, "S0", false, ok);
            if (!ok.Ok) yield break;
            var body = run.Boat.Vehicle.GetComponent<Rigidbody>();
            var com = body.centerOfMass;
            Info($"DATA S0 sea plane mass={body.mass:F0} com=({com.x:F2}, {com.y:F2}, {com.z:F2}) inertia={body.inertiaTensor} float: {run.Floats}");
            Check("S0 the centre of mass is within 0.25 m of the plan's (0.09, 1.38, 0.34)", (com - new Vector3(0.09f, 1.38f, 0.34f)).magnitude <= 0.25f,
                  $"({com.x:F2}, {com.y:F2}, {com.z:F2}), mass {body.mass:F0}, inertia {body.inertiaTensor}");
        }

        private IEnumerator PlaneCalm(PlaneRun run)
        {
            Tuning.WaveNow = 0;
            var flat = new Outcome();
            yield return Until(() => !Sea.Waves && Sea.Height < 0.2, 40f, flat);
            Check("S1 the sea is calm", flat.Ok, $"H {Sea.Height:F2}, waves {Sea.Waves}");
            var ok = new Outcome();
            yield return PlaneReady(run, "S1", false, ok);
            if (!ok.Ok) yield break;
            var plane = run.Boat;
            SetBack(plane);
            yield return Wait(3f);
            float from = Time.time, low = float.MaxValue, high = float.MinValue;
            bool held = false;
            while (Time.time - from < 10f)
            {
                yield return new WaitForFixedUpdate();
                Refind(plane);
                if (!plane.Vehicle) break;
                held |= HeldBoat(plane) != null;
                float over = plane.Vehicle.transform.position.y - Surface;
                low = Mathf.Min(low, over);
                high = Mathf.Max(high, over);
            }
            Check("S1 calm: not held, the origin at the level", plane.Vehicle && !held && low >= -0.3f && high <= 0.3f,
                  $"held {held}, origin {low:F2} to {high:F2} m over the level");
            yield return PlaneReady(run, "S1", true, ok);
            if (!ok.Ok) yield break;
            yield return Land(run, "S1", 180f);
            yield return TakeOff(run, "S1", 180f);
            run.T0 = run.Took;
            Info($"DATA S1 T0 = {run.T0:F1} s");
            Check("S1 calm: takes off", run.T0 >= 0f, $"1 m clear after {run.T0:F1} s");
        }

        private IEnumerator PlaneSmall(PlaneRun run)
        {
            yield return AtHeight("S9", 1.5f);
            var ok = new Outcome();
            yield return PlaneReady(run, "S9", true, ok);
            if (!ok.Ok) yield break;
            yield return Land(run, "S9", 180f);
            yield return TakeOff(run, "S9 1.5 m", 180f);
            Check("S9 1.5 m: takes off into the waves", run.Boat.Vehicle && run.Took >= 0f, $"1 m clear after {run.Took:F1} s, within {PlaneTry:F0}");
            yield return PlaneReady(run, "S9", true, ok);
            if (ok.Ok) yield return Landing(run, "S9 1.5 m", 180f);
        }

        private IEnumerator PlaneRiding(PlaneRun run)
        {
            yield return AtHeight("S2", High);
            var ok = new Outcome();
            yield return PlaneReady(run, "S2", true, ok);
            if (!ok.Ok) yield break;
            yield return Land(run, "S2", 180f);
            var sailed = new Dictionary<Sailing, Sailed>();
            yield return Measure("S2", 30f, sailed, Breathe);
            var s = sailed[run.Boat];
            Check("S2 12 m: held and handed", s.Share >= 0.95, $"{100 * s.Share:F1}% of {s.Steps} steps, gone {s.Gone}");
            Check("S2 it follows the water", s.Follow >= 0.6 && s.Follow <= 1.3, $"{s.Follow:F2}, corr {s.Corr:F2}");
            Check("S2 it tilts with the surface and stays up", s.Most > 15 && s.Most <= 70, $"at most {s.Most:F0} degrees, tilt95 {s.Tilt95:F0}");
            Check("S2 no float on other water", s.NotOurs == 0, $"{s.NotOurs} steps");
            Check("S2 a step under 1 ms with the plane held", WaveBoats.RecentMs < 1, $"{WaveBoats.RecentMs:F3} ms");
            foreach (var (name, sign) in new[] { ("crest", 1f), ("trough", -1f) })
            {
                Refind(run.Boat);
                if (!run.Boat.Vehicle) break;
                double water = 0;
                var there = new Outcome();
                yield return Until(() =>
                {
                    Breathe();
                    Refind(run.Boat);
                    var at = run.Boat.Vehicle.transform.position;
                    run.Boat.Last = at;
                    water = WaveField.Height(at.x, at.z, Sea.StepTime);
                    return water * sign > 0.2 * Sea.Height;
                }, 25f, there);
                Info($"DATA S2 picture {name}: {(there.Ok ? "reached" : "not reached")}, water {water:F1} m under the plane");
                yield return PlaneShot(run, "plane-" + name, 0f);
            }
        }

        private IEnumerator PlaneTakeOffs(PlaneRun run)
        {
            yield return AtHeight("S3", High);
            run.Troughs = run.Pulled = 0;
            var ok = new Outcome();
            foreach (var (heading, way) in new[] { (180f, "into the waves"), (90f, "side-on") })
            {
                yield return PlaneReady(run, "S3", true, ok);
                if (!ok.Ok) continue;
                yield return Land(run, "S3", heading);
                StartCoroutine(PlaneShot(run, "plane-takeoff", 3f));
                yield return TakeOff(run, "S3 " + way, heading);
                Check($"S3 12 m: takes off {way}", run.Boat.Vehicle && run.Took >= 0f,
                      !run.Boat.Vehicle ? "the plane is gone" : $"1 m clear for {PlaneHeld:F0} s after {run.Took:F1} s, within {PlaneTry:F0}");
            }
            string trough = "S3 the engine pulls in a trough under the flat level";
            if (run.Troughs == 0) Skip(trough, "never 0.5 m under it under throttle");
            else Check(trough, run.Pulled > 0, $"{run.Pulled} of {run.Troughs} steps");
        }

        private IEnumerator PlaneLandings(PlaneRun run)
        {
            yield return AtHeight("S4", High);
            var ok = new Outcome();
            foreach (float heading in new[] { 180f, 0f })
            {
                yield return PlaneReady(run, "S4", true, ok);
                if (ok.Ok) yield return Landing(run, "S4 12 m", heading);
            }
        }

        private IEnumerator PlaneDisaster(PlaneRun run)
        {
            Tuning.WaveStorm = Disaster;
            yield return AtHeight("S5", Disaster);
            var ok = new Outcome();
            yield return PlaneReady(run, "S5", true, ok);
            if (!ok.Ok) yield break;
            yield return Land(run, "S5", 180f);
            yield return TakeOff(run, "S5", 180f);
            Info($"DATA S5 16 m: 1 m clear after {run.Took:F1} s (not judged), the plane {(run.Boat.Vehicle ? "is there" : "is gone")}");
        }

        private IEnumerator PlaneClaimRow(PlaneRun run)
        {
            yield return AtHeight("S6", High);
            var ok = new Outcome();
            yield return PlaneReady(run, "S6", true, ok);
            if (!ok.Ok) yield break;
            yield return Land(run, "S6", 180f);
            Info("DATA S6 a claim by the test stands for a tornado: no real one is run over the open sea");
            yield return PlaneClaimed(run);
        }

        // An empty motorboat, the plane out of the list so that only the boat is measured.
        private IEnumerator PlaneBoatRow(PlaneRun run)
        {
            Tuning.WaveFlip = 0;
            yield return AtHeight("S10", High);
            var kept = _fleet.ToList();
            _fleet.Clear();
            try
            {
                yield return Launch("motorboat", MotorBoat, -60f, 30f, 180f);
                if (_fleet.Count == 0) { Check("S10 a motorboat is there", false, "none was spawned"); yield break; }
                var boat = _fleet[0];
                yield return Wait(5f);
                var sailed = new Dictionary<Sailing, Sailed>();
                yield return Measure("S10", 25f, sailed, Breathe);
                var s = sailed[boat];
                Check("S10 an empty motorboat at 12 m: held, on our water, follows it", s.Share >= 0.98 && s.Follow >= 0.6 && s.Follow <= 1.3,
                      $"good {100 * s.Share:F1}%, not ours {s.NotOurs}, follow {s.Follow:F2}, most tilt {s.Most:F0}");
            }
            finally
            {
                foreach (var boat in _fleet)
                {
                    var behaviour = boat.Vehicle ? boat.Vehicle.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
                    if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
                }
                _fleet.Clear();
                _fleet.AddRange(kept);
            }
        }

        private static Vector3[] HullOf(Sailing boat)
        {
            var part = boat.Vehicle.GetComponentsInChildren<WaterObject>().FirstOrDefault();
            var mesh = part ? part.serializedSimulationMesh : null;
            if (mesh == null) return new[] { Vector3.zero };
            var body = boat.Vehicle.GetComponent<Rigidbody>();
            var vertices = mesh.vertices;
            var back = Quaternion.Inverse(body.rotation);
            var hull = new Vector3[vertices.Length];
            for (int i = 0; i < hull.Length; i++) hull[i] = back * (part.transform.TransformPoint(vertices[i]) - body.position);
            return hull;
        }

        private static string FloatValues(Sailing boat) => string.Join(" ", boat.Vehicle.GetComponentsInChildren<WaterObject>()
            .Select(p => $"force {p.finalForceCoefficient:F2} torque {p.finalTorqueCoefficient:F2} flows {p.calculateWaterFlows} normals {p.calculateWaterNormals}"));

        // The lowest point of the hull over the water under it.
        private static float Clearance(PlaneRun run)
        {
            var body = run.Boat.Vehicle.GetComponent<Rigidbody>();
            var at = body.position;
            var turn = body.rotation;
            float low = float.MaxValue;
            foreach (var point in run.Hull)
            {
                var p = at + turn * point;
                low = Mathf.Min(low, p.y - Surface - (float)WaveField.Height(p.x, p.z, Sea.StepTime));
            }
            return low;
        }

        // Back on the water where it began, at rest, the stick let go.
        private IEnumerator Land(PlaneRun run, string id, float heading)
        {
            _planeStick = new PlaneInput { acceleration = 0f, xRotationAngle = 0f, yRotationAngle = heading };
            Refind(run.Boat);
            if (!run.Boat.Vehicle) { Check($"{id}: the plane is there", false, "gone"); yield break; }
            var movement = run.Boat.Vehicle.GetComponent<PlayerSeaPlaneMovement>();
            run.Boat.Facing = Quaternion.Euler(0f, heading, 0f);
            movement.currentSpeed = 0f;
            SetBack(run.Boat);
            yield return Wait(1f);
            movement.currentSpeed = 0f;
        }

        private IEnumerator TakeOff(PlaneRun run, string id, float heading)
        {
            run.Took = -1f;
            var boat = run.Boat;
            Refind(boat);
            if (!boat.Vehicle) yield break;
            var movement = boat.Vehicle.GetComponent<PlayerSeaPlaneMovement>();
            _planeStick = new PlaneInput { acceleration = 1f, xRotationAngle = -15f, yRotationAngle = heading };
            float began = Time.time, clearFrom = -1f, speed = movement.currentSpeed;
            while (Time.time - began < PlaneTry + PlaneHeld)
            {
                yield return new WaitForFixedUpdate();
                Breathe();
                Refind(boat);
                if (!boat.Vehicle) break;
                boat.Last = boat.Vehicle.transform.position;
                if (boat.Vehicle.transform.position.y <= Surface - 0.5f)
                {
                    run.Troughs++;
                    if (movement && movement.currentSpeed > speed) run.Pulled++;
                }
                if (movement) speed = movement.currentSpeed;
                float t = Time.time - began, clear = Clearance(run);
                if (clear < PlaneClear) clearFrom = -1f;
                else if (clearFrom < 0f) clearFrom = t;
                if (clearFrom >= 0f && clearFrom <= PlaneTry && t - clearFrom >= PlaneHeld) { run.Took = clearFrom; break; }
                if (clearFrom < 0f && t > PlaneTry) break;
            }
            Info($"DATA {id}: 1 m clear after {run.Took:F1} s, speed {(movement ? movement.currentSpeed : 0f):F0}, at {boat.Last}");
            _planeStick = new PlaneInput { acceleration = 0f, xRotationAngle = 0f, yRotationAngle = heading };
        }

        private IEnumerator Landing(PlaneRun run, string row, float heading)
        {
            string id = $"{row}: landing {(heading == 180f ? "into the waves" : "with them")}";
            yield return Land(run, row, heading);
            var boat = run.Boat;
            if (!boat.Vehicle || !_driven) { Skip(id, "no plane with a pilot"); yield break; }
            var at = boat.From;
            at.y = Surface + (float)WaveField.Height(at.x, at.z, Sea.StepTime) + 15f;
            var along = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            _driven = boat.Vehicle;
            Put(at, along, 25f);
            var movement = boat.Vehicle.GetComponent<PlayerSeaPlaneMovement>();
            movement.currentSpeed = 25f;
            _planeStick = new PlaneInput { acceleration = 0f, xRotationAngle = 12f, yRotationAngle = heading };
            float began = Time.time, touched = -1f;
            int acted = 0, clearSteps = 0;
            StartCoroutine(PlaneShot(run, "plane-landing", 1f));
            while (Time.time - began < 20f && (touched < 0f || Time.time - touched < 10f))
            {
                yield return new WaitForFixedUpdate();
                Breathe();
                Refind(boat);
                if (!boat.Vehicle) break;
                boat.Last = boat.Vehicle.transform.position;
                float clear = Clearance(run);
                var held = HeldBoat(boat);
                // The mod's answer is last step's.
                clearSteps = clear > 0.35f ? clearSteps + 1 : 0;
                if (clearSteps > 2 && held != null && held.Afloat) acted++;
                if (touched < 0f && clear < 0f)
                {
                    touched = Time.time;
                    _planeStick = new PlaneInput { acceleration = 0f, xRotationAngle = 0f, yRotationAngle = heading };
                }
            }
            if (touched < 0f) Skip(id, "never touched the water");
            else
            {
                var held = boat.Vehicle ? HeldBoat(boat) : null;
                float up = boat.Vehicle ? boat.Vehicle.transform.up.y : 0f;
                Check(id, boat.Vehicle && held != null && held.Afloat && up > 0.7f,
                      !boat.Vehicle ? "destroyed" : $"10 s on: held {held != null}, afloat {held?.Afloat}, up {up:F2}");
                Check($"{id}: nothing of ours while over 0.3 m clear", acted == 0, $"{acted} steps");
            }
        }

        private IEnumerator PlaneClaimed(PlaneRun run)
        {
            var boat = run.Boat;
            yield return Wait(2f);
            Refind(boat);
            var held = boat.Vehicle ? HeldBoat(boat) : null;
            const string id = "S6 a claimed plane has the game's own water, then ours again";
            if (held == null || !held.Told) { Skip(id, held == null ? "not held" : "the game was not told the wave before"); yield break; }
            var claim = ModPhysics.Claim(this, boat.Vehicle.GetComponent<Rigidbody>(), "self-test");
            int told = 0, steps = 0;
            try
            {
                for (float t = 0f; t < 5f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    Breathe();
                    Refind(boat);
                    held = boat.Vehicle ? HeldBoat(boat) : null;
                    if (held == null) continue;
                    steps++;
                    if (t > 0.1f && held.Told) told++;
                }
            }
            finally { claim.Dispose(); }
            yield return Wait(2f);
            held = boat.Vehicle ? HeldBoat(boat) : null;
            Check(id, steps > 0 && told == 0 && held != null && held.Told, $"told the wave in {told} of {steps} claimed steps, after: {held?.Told}");
        }

        private IEnumerator EmptyPlane(PlaneRun run)
        {
            yield return AtHeight("S7", High);
            var ready = new Outcome();
            yield return PlaneReady(run, "S7", true, ready);
            if (!ready.Ok) yield break;
            yield return Land(run, "S7", 180f);
            var boat = run.Boat;
            _planeStick = null;
            boat.Vehicle.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            var out_ = new Outcome();
            yield return Until(() => Presser.IsSeated != true, 5f, out_);
            if (!out_.Ok) { Check("S7 the pilot gets out", false, "still seated after 5 s"); yield break; }
            _driven = null;
            var from = boat.Vehicle.transform.position;
            float began = Time.time, farthest = 0f, over = -1f;
            bool righting = false, down = false;
            bool shot = false, shotOver = false;
            while (Time.time - began < 60f || over >= 0f && !righting && Time.time - began < over + 45f)
            {
                yield return new WaitForFixedUpdate();
                Breathe();
                Refind(boat);
                if (!boat.Vehicle) break;
                boat.Last = boat.Vehicle.transform.position;
                var held = HeldBoat(boat);
                var way = boat.Vehicle.transform.position - from;
                farthest = Mathf.Max(farthest, new Vector2(way.x, way.z).magnitude);
                if (Tilt(boat) > 100f && over < 0f) over = Time.time - began;
                if (!shotOver && Tilt(boat) > 100f)
                {
                    shotOver = true;
                    StartCoroutine(PlaneShot(run, "plane-over", 0.5f));
                }
                righting |= held != null && held.Right.Turning;
                down |= held != null && held.Mooring.State == Anchor.Down;
                if (!shot && Time.time - began > 4f)
                {
                    shot = true;
                    StartCoroutine(PlaneShot(run, "plane-empty", 0f));
                }
            }
            if (!boat.Vehicle) { Check("S7 the empty plane stays", false, "gone"); yield break; }
            Check("S7 empty: at anchor, within 60 m", down && farthest <= 60f, $"anchor down {down}, at most {farthest:F0} m off");
            if (over < 0f) Skip("S7 one that went over is turned up", "it never went over");
            else Check("S7 one that went over is turned up", righting, $"over at {over:F0} s, turned by the mod {righting}");

            var player = Living();
            const string floats = "S7 the player floats by it", climb = "S7 Climb aboard while it is upright";
            if (!player) { Skip(floats, "the player died"); yield break; }
            var upright = new Outcome();
            yield return Until(() => boat.Vehicle && boat.Vehicle.transform.up.y > 0.7f, 30f, upright);
            var now = HeldBoat(boat);
            if (!upright.Ok || now == null) { Skip(climb, $"after 30 s: up {(boat.Vehicle ? boat.Vehicle.transform.up.y : 0f):F2}, held {now != null}"); yield break; }
            bool floated = false, offered = false;
            float until = Time.time + 20f;
            while (Time.time < until && !offered && boat.Vehicle)
            {
                player = Living();
                now = HeldBoat(boat);
                if (!player || now == null) break;
                player.GetRagdollController().Wakeup(true);
                var beside = now.Body.position + now.Body.rotation * new Vector3((float)now.High.X + 0.8f, 0f, 0f);
                IntoWater(player, beside.x, beside.z);
                for (float t = 0f; t < 3f && !offered; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    Breathe();
                    floated |= SeaPeople.Floats(Presser);
                    var button = SeaClimb.Of(Presser);
                    offered = button != null && button.IsTargetedBy(Presser);
                }
            }
            Check(floats, floated, SeaPeople.DownLine(Presser));
            if (!offered) { Check(climb, false, "never offered in 20 s"); yield break; }
            Edition.PressInteract(LocalPc(0).GetPlayerControllerInteractor());
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 3f, seated);
            Check(climb, seated.Ok, $"seated {seated.Ok}");
            if (seated.Ok)
            {
                yield return Wait(1f);
                Refind(boat);
                if (boat.Vehicle) boat.Vehicle.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Wait(2f);
            }
        }

        private IEnumerator SeaOff(PlaneRun run)
        {
            float t0 = run.T0;
            yield return AtHeight("S8", High);
            var ready = new Outcome();
            yield return PlaneReady(run, "S8", true, ready);
            if (!ready.Ok) yield break;
            yield return Land(run, "S8", 180f);
            var boat = run.Boat;
            _planeStick = new PlaneInput { acceleration = 0f, xRotationAngle = 0f, yRotationAngle = 180f };
            Tuning.Waves = 0;
            var off = new Outcome();
            yield return Until(() => Sea.Height == 0 && WaveBoats.Count == 0, 30f, off);
            yield return Wait(3f);
            Refind(boat);
            if (!boat.Vehicle) { Check("S8 sea off: the plane is let go", false, "gone"); yield break; }
            Check("S8 sea off: the plane is let go", off.Ok && HeldBoat(boat) == null, $"after {off.Seconds:F0} s: H {Sea.Height:F2}, {WaveBoats.Count} held");
            var movement = boat.Vehicle.GetComponent<PlayerSeaPlaneMovement>();
            bool floating = Clearance(run) < 0f;
            string water = "S8 the game has its own water back";
            if (!floating) Skip(water, "it does not float");
            else Check(water, movement.water && movement.deepInWater < 0.5f, $"water {(movement.water ? "set" : "none")}, deep {movement.deepInWater:F2}");
            string values = FloatValues(boat);
            Check("S8 the floats are as before", values == run.Floats, values);
            var ok = new Outcome();
            yield return PlaneReady(run, "S8", true, ok);
            if (!ok.Ok) yield break;
            yield return Land(run, "S8", 180f);
            yield return TakeOff(run, "S8", 180f);
            const string same = "S8 take-off as before the storm";
            if (t0 < 0f) Skip(same, "the first one did not take off");
            else Check(same, run.Took >= 0f && Mathf.Abs(run.Took - t0) <= 1f, $"{run.Took:F1} s against {t0:F1} s");
        }

        private IEnumerator PlaneShot(PlaneRun run, string name, float after)
        {
            yield return Wait(after);
            if (!run.Boat.Vehicle) yield break;
            var at = run.Boat.Vehicle.transform.position;
            run.Boat.Last = at;
            var side = run.Boat.Vehicle.transform.right;
            side.y = 0f;
            yield return Pin(at + side.normalized * 18f + Vector3.up * 10f, at);
            yield return Shot(name);
            Unpin();
        }
    }
}
