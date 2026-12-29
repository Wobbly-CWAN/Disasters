// Two tsunamis in split screen (Mode = round, part "tsunami", about 12 minutes): "One game run" of plan-tsunami-2 section 3
// with section 8's pictures. The first is summoned from the menu and runs to its end: the sea pulled
// back, the front on a player in a city street and on one on the southern shore, boats, a sea plane, a car and a barrel, the hand-over,
// a drowning and everything put back. The second, from the console, is for player 1 in a motorboat 200 m off the beach.
// Part "tsustop" (about 4 minutes) is another, ended with "Stop all". All are City ones with a fixed seed: the first from the west, the second from the east, tsustop's from the south. The rules are B920 to B927 in DisastersTests; the pictures "tsunami-*" are for an Opus to look at.
// It gives no game method a nullable argument. Test copies only.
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
        // City ones under 50 m high. From the south, 189 degrees, 1.18 times the speeds set; from the west, 271 degrees, 1.17 times;
        // from the east, 86 degrees, 0.91 times.
        private const uint TsuSeed = 12, TsuWest = 37, TsuEast = 49;

        // What one player went through, read each physics step.
        private sealed class TsuPlayer
        {
            internal int Index, Knockouts;
            internal bool Down;
            internal double KnockedAt = double.NaN, AfloatAt = double.NaN, HandOverStep;
            internal Vector3 From, Last, AtHigh;
        }

        private readonly List<TsuPlayer> _tsuPlayers = new List<TsuPlayer>();
        private readonly List<float> _tsuFrames = new List<float>();
        private bool _tsuHear, _tsuPicturing;
        private double _tsuOurs, _tsuDryAt, _tsuMetAt, _tsuMapAt, _tsuBoatOff;
        private int _tsuBoatSeen;
        private bool _tsuCarFloated, _tsuCarStalled;
        private Vector3 _tsuSpot, _tsuBoatLast;
        // The empty car in the street, and the one the second player sits in on the beach.
        private PlayerVehicle _tsuBoat, _tsuCar, _tsuDriven;
        private int _tsuSteps;
        // When the front reaches the empty car and the one on the beach, and when the empty one is first floated.
        private double _tsuCarFront, _tsuDrivenFront, _tsuCarUp;
        private float _tsuCarNear;
        private bool _tsuCarEarly;

        // Heights over the water's surface, the storm's waves and all, and when debris was first there.
        private double _tsuNormal, _tsuDebrisAt, _tsuLook;
        private int _tsuNormalSeen;
        private bool _tsuDebrisEarly;

        private sealed class TsuHeights
        {
            internal double Before = double.NaN;
            internal readonly List<double> Riding = new List<double>(), After = new List<double>();
            // Steps left out because something solid was over it: under a bridge the bridge holds it down, not the sea.
            internal int Held, Steps, Covered;
            // The height the sea reckoned for it, as last seen held.
            internal double Ride = double.NaN;

            // Before the front; riding from 2 to 12 s after it got there, afterwards to 20 s.
            internal void Add(PlayerVehicle boat, double since)
            {
                var body = boat.GetComponent<Rigidbody>();
                var com = body.worldCenterOfMass;
                double over = com.y - ModSea.Surface(com.x, com.z);
                var held = Disasters.Weather.WaveBoats.Of(body);
                if (held != null) Ride = held.Ride;
                if (since < 0) Before = over;
                if (since < 2 || since > 20 || ModSea.Depth(com.x, com.z) <= 5) return;
                if (Physics.Raycast(com, Vector3.up, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) { Covered++; return; }
                (since <= 12 ? Riding : After).Add(over);
                Steps++;
                if (Disasters.Weather.WaveBoats.Of(body) != null) Held++;
            }

            private static double Middle(List<double> of) => of.Count > 0 ? of.OrderBy(v => v).ElementAt(of.Count / 2) : double.NaN;
            private static double Most(List<double> of) => of.Count > 0 ? of.Max() : double.NaN;

            internal string Line(double normal) =>
                $"over the water: floats normally {normal:F2} m, reckoned {Ride:F2}, before the front {Before:F2}, riding middle {Middle(Riding):F2} (most {Most(Riding):F2}, {Riding.Count} steps), "
                + $"after middle {Middle(After):F2} (most {Most(After):F2}, {After.Count} steps), held by the sea {Held} of {Steps} steps, {Covered} more under something solid";

            // By the middle one: the storm's waves lift and drop a boat by a metre and more.
            // Against the height the sea reckons for it: with no player near, the game switches a boat's floats off and it rests
            // where it was put, so the calm sea's look says nothing. That look counts only where the sea never held it.
            internal bool Low(double normal)
            {
                double right = double.IsNaN(Ride) ? normal : Ride;
                return Riding.Count > 0 && Math.Abs(Middle(Riding) - right) <= 1 && (After.Count == 0 || Math.Abs(Middle(After) - right) <= 1);
            }

            // Too few steps in the open to say anything.
            internal bool Hidden => Covered > 0 && Riding.Count < 100;
        }

        private sealed class TsuFloat
        {
            internal readonly TsuHeights Heights = new TsuHeights();
            internal string Name;
            internal PlayerVehicle Boat;
            internal Vector3 From;
            internal double Front = double.NaN, Up = double.NaN, Lowest = double.MaxValue, LowSurface;
            internal float Near = float.NaN;
            // How high over the calm sea it floats, and the looks that says so.
            internal double Normal;
            internal int NormalSeen;
        }

        private readonly List<TsuFloat> _tsuFloats = new List<TsuFloat>();
        // Player 2 is set down on the beach every physics step while this is on.
        private bool _tsuHold;
        private readonly List<Vector2Int> _tsuKept = new List<Vector2Int>();

        // The 3 x 3 chunks round a place stay loaded until TsuUnkeep: a chunk the game unloads takes its boats with it.
        private void TsuKeep(Vector3 at)
        {
            var world = UnitySingleton<WorldManager>.Instance;
            var middle = WorldManager.WorldToChunkSpace(at);
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    var chunk = middle + new Vector2Int(x, z);
                    world.AddKeepChunkLoaded(chunk);
                    _tsuKept.Add(chunk);
                }
        }

        private void TsuUnkeep()
        {
            var world = UnitySingleton<WorldManager>.GetRawInstance();
            if (world)
                foreach (var chunk in _tsuKept) world.RemoveKeepChunkLoaded(chunk);
            _tsuKept.Clear();
        }

        private bool TsuLoaded()
        {
            var world = UnitySingleton<WorldManager>.Instance;
            return _tsuKept.All(c => world.IsChunkLoaded(c) && world.IsSceneChunkLoaded(c));
        }

        // The highest of the flat sea and the ground under a boat, its own parts aside.
        private static double TsuBelow(PlayerVehicle boat, Vector3 at)
        {
            double ground = Math.Max(Sea.Flat, Sea.Ground(at.x, at.z));
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * 0.5f, Vector3.down, 200f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(boat.transform)) ground = Math.Max(ground, hit.point.y);
            return ground;
        }

        private static float TsuNearest(Vector3 at) =>
            Enumerable.Range(0, 2).Where(i => Character(i)).Select(i => Vector3.Distance(Character(i).GetPlayerPosition(), at)).DefaultIfEmpty(float.NaN).Min();

        private static double TsuFront(TsunamiPlan plan, Vector3 at) => plan.Launch + Sea.Built.Arrival(at.x, at.z);

        // What lies where the sea was is beached by the draw-down and is to come up with the front.
        private void TsuFloats(TsunamiPlan plan, double age)
        {
            foreach (var one in _tsuFloats)
            {
                if (!one.Boat) continue;
                var com = one.Boat.GetComponent<Rigidbody>().worldCenterOfMass;
                if (double.IsNaN(one.Front)) one.Front = TsuFront(plan, one.From);
                one.Heights.Add(one.Boat, age - one.Front);
                if (age < one.Front)
                {
                    if (age > plan.Launch && com.y < one.Lowest) { one.Lowest = com.y; one.LowSurface = ModSea.Surface(com.x, com.z); }
                    continue;
                }
                if (float.IsNaN(one.Near)) one.Near = TsuNearest(com);
                if (double.IsNaN(one.Up) && ModSea.Depth(com.x, com.z) > 20 && Math.Abs(com.y - ModSea.Surface(com.x, com.z)) <= 3) one.Up = age;
            }
        }

        private static FloodRun TsuRun => FloodEvent.Run;
        private static TsunamiPlan TsuPlan => FloodEvent.Run?.Plan as TsunamiPlan;

        private IEnumerator TsuShot(string name, Vector3 eye, Vector3 look, Action pinned = null, double due = double.NaN)
        {
            _tsuPicturing = true;
            yield return Pin(eye, look);
            yield return Wait(0.4f);
            Info($"DATA tsunami picture {name}: age {TsuRun?.Age ?? -1:F1}, level {ModSea.Level:F1}, eye {eye:F0} looks at {look:F0}, spray {Disasters.Weather.WaveSpray.Shown}"
                 + (double.IsNaN(due) ? "" : $", due at {due:F1}{(TsuRun?.Age - due > 1 ? $", LATE by {TsuRun.Age - due:F1} s" : "")}, the clock's shore {TsuPlan?.Launch + TsuPlan?.Shore:F1}"));
            pinned?.Invoke();
            yield return Shot("tsunami-" + name);
            Unpin();
            yield return Frames(3);
            _tsuPicturing = false;
        }

        // Until the run's age, or the run is over or stopped.
        private IEnumerator TsuAge(string what, Func<double> age, float limit)
        {
            var done = new Outcome();
            yield return Until(() => TsuRun == null || TsuRun.Stopped != FloodStop.None || TsuRun.Age >= age(), limit, done);
            if (!done.Ok || TsuRun == null) Check($"tsunami reaches {what}", false, $"{FloodEvent.Debug()} after {done.Seconds:F0} s");
        }

        private IEnumerator TsuListen()
        {
            while (_tsuHear)
            {
                yield return new WaitForFixedUpdate();
                try { TsuStep(); }
                catch (Exception e)
                {
                    _tsuHear = false;
                    Check("tsunami the listener runs without exceptions", false, e.ToString());
                }
            }
        }

        private void TsuStep()
        {
            var run = TsuRun;
            var plan = TsuPlan;
            if (run == null || plan == null) return;
            double age = run.Age;
            if (double.IsNaN(_tsuDryAt) && ModSea.Level <= TsunamiPlan.Low + 0.05) _tsuDryAt = age;
            if (double.IsNaN(_tsuMapAt) && Sea.Built != null && ModSea.SurgeReady) _tsuMapAt = plan.Launch + Sea.Built.Arrival(_tsuSpot.x, _tsuSpot.z);
            if (double.IsNaN(_tsuMetAt) && age > plan.Launch && ModSea.LevelAt(_tsuSpot.x, _tsuSpot.z) > _tsuSpot.y + 0.3) _tsuMetAt = age;
            foreach (var one in _tsuPlayers)
            {
                var character = Character(one.Index);
                if (!character || character.IsDead()) { one.Down = false; one.Last = default; continue; }
                var hip = character.GetHipRigidbody().position;
                bool down = character.GetRagdollController().IsKnockedout();
                if (down && !one.Down && run.Phase < FloodPhase.High)
                {
                    one.Knockouts++;
                    if (double.IsNaN(one.KnockedAt) && TsunamiFront.Reached(Net.LocalPlayers[one.Index].NetworkId)) one.KnockedAt = age;
                }
                one.Down = down;
                if (!double.IsNaN(one.KnockedAt) && double.IsNaN(one.AfloatAt) && ModSea.Swims(Net.LocalPlayers[one.Index])) one.AfloatAt = age;
                if (run.Phase == FloodPhase.Streets && one.Last != default) one.HandOverStep = Math.Max(one.HandOverStep, Vector3.Distance(hip, one.Last));
                if (run.Phase < FloodPhase.High) one.AtHigh = hip;
                one.Last = hip;
            }
            _tsuSteps++;
            if (ModSea.SurgeLive) _tsuLook = Math.Max(_tsuLook, Disasters.Cost.WorstOf(Disasters.Cost.Slot.LookRound));
            if (double.IsNaN(_tsuDebrisAt) && Wet.Debris.Count > 0)
            {
                _tsuDebrisAt = age;
                _tsuDebrisEarly = run.Phase < FloodPhase.Streets;
                Info($"DATA tsunami debris first at age {age:F1}, {Wet.Debris.Count} pieces, phase {run.Phase}");
            }
            if (Sea.Built != null && ModSea.SurgeReady)
            {
                TsuFloats(plan, age);
                TsuThrowing(age);
                if (_tsuCar && double.IsNaN(_tsuCarFront)) _tsuCarFront = TsuFront(plan, _tsuCar.transform.position);
                if (_tsuDriven && double.IsNaN(_tsuDrivenFront)) _tsuDrivenFront = TsuFront(plan, _tsuDriven.transform.position);
            }
            if (_tsuCar && !_tsuCarFloated && Wet.Floaters.Has(_tsuCar))
            {
                _tsuCarFloated = true;
                _tsuCarUp = age;
                _tsuCarNear = TsuNearest(_tsuCar.transform.position);
                _tsuCarEarly = run.Phase < FloodPhase.Streets;
            }
            // Only a vehicle with a driver is looked at.
            if (_tsuDriven) _tsuCarStalled |= Wet.Stalled.Has(_tsuDriven);
            if (_tsuBoat) _tsuBoatLast = _tsuBoat.transform.position;
            if (_tsuBoat && age > plan.Launch && run.Phase < FloodPhase.Fall)
            {
                var at = _tsuBoat.GetComponent<Rigidbody>().worldCenterOfMass;
                if (ModSea.Depth(at.x, at.z) > 5)
                {
                    _tsuBoatSeen++;
                    _tsuBoatOff = Math.Max(_tsuBoatOff, Math.Abs(at.y - ModSea.Surface(at.x, at.z)));
                }
            }
        }

        // The largest speeds of player 1 and of each boat in the 20 s after the front, and a boat's height over the water.
        private sealed class TsuThrow
        {
            internal double Up, Side, Over = double.MinValue;

            internal void Add(Vector3 velocity, double over)
            {
                Up = Math.Max(Up, velocity.y);
                Side = Math.Max(Side, Flat(velocity));
                Over = Math.Max(Over, over);
            }
        }

        private readonly Dictionary<string, TsuThrow> _tsuThrown = new Dictionary<string, TsuThrow>();

        private TsuThrow TsuThrown(string name)
        {
            if (!_tsuThrown.TryGetValue(name, out var one)) _tsuThrown[name] = one = new TsuThrow();
            return one;
        }

        private void TsuThrowing(double age)
        {
            var player = Character(0);
            if (player && !player.IsDead() && age >= _tsuMapAt && age <= _tsuMapAt + 20)
                TsuThrown("player 1").Add(player.GetHipRigidbody().velocity, 0);
            foreach (var one in _tsuFloats)
            {
                if (!one.Boat || !(age >= one.Front && age <= one.Front + 20)) continue;
                var body = one.Boat.GetComponent<Rigidbody>();
                var com = body.worldCenterOfMass;
                TsuThrown(one.Name).Add(body.velocity, com.y - ModSea.Surface(com.x, com.z));
            }
        }

        private static long TsuOurs() => HwOurs();

        // The frames from the launch to the fall, those of the pictures aside.
        private IEnumerator TsuFrames()
        {
            long ours = TsuOurs();
            var second = new TsuSecondOfFrames();
            var held = new List<float>[] { new List<float>(), new List<float>() };
            bool asked = false;
            // The seconds from 2 before the shore to 12 after it, each on its line. In three of them the awake bodies are counted,
            // and those stay out of the frame times.
            int shoreSecond = int.MinValue, shoreFrames = 0, shoreSteps = 0;
            double shoreMs = 0, shoreOurs = 0;
            string shoreBodies = null;
            while (_tsuHear)
            {
                yield return null;
                long now = TsuOurs();
                var run = TsuRun;
                var plan = TsuPlan;
                double since = run != null && plan != null ? run.Age - (plan.Launch + plan.Shore) : double.NaN;
                int at = since >= -2 && since < 13 ? (int)Math.Floor(since) : int.MinValue;
                if (at != shoreSecond)
                {
                    if (shoreSecond != int.MinValue && shoreFrames > 0)
                        Info($"DATA tsunami shore second {shoreSecond}: {shoreFrames} frames, {shoreMs / shoreFrames:F1} ms a frame, ours {shoreOurs / shoreFrames:F2}, "
                             + $"{(_tsuSteps - shoreSteps) / (double)shoreFrames:F2} physics steps a frame{(shoreBodies == null ? "" : $", {shoreBodies}, not in the frame times")}");
                    shoreSecond = at;
                    shoreFrames = 0;
                    shoreMs = shoreOurs = 0;
                    shoreSteps = _tsuSteps;
                    shoreBodies = at == -2 || at == 4 || at == 10
                        ? $"{UnityEngine.Object.FindObjectsOfType<Rigidbody>().Count(body => !body.isKinematic && !body.IsSleeping())} awake bodies"
                        : null;
                }
                if (at != int.MinValue && !_tsuPicturing)
                {
                    shoreFrames++;
                    shoreMs += Time.unscaledDeltaTime * 1000f;
                    shoreOurs += (now - ours) * 1000.0 / Stopwatch.Frequency;
                }
                // The frame that counted the bodies is the test's own.
                if (run != null && plan != null && run.Age >= plan.Launch && run.Phase < FloodPhase.Fall && !_tsuPicturing && !asked && shoreBodies == null)
                {
                    float ms = Time.unscaledDeltaTime * 1000f;
                    _tsuFrames.Add(ms);
                    _tsuOurs += (now - ours) * 1000.0 / Stopwatch.Frequency;
                    // Ten seconds as they are and ten with the storm's own fog and far plane, after the pictures of the wave.
                    bool hold = run.Age >= TsuHoldFrom && run.Age < TsuHoldFrom + 10;
                    if (hold) held[1].Add(ms);
                    else if (run.Age >= TsuHoldFrom - 10 && run.Age < TsuHoldFrom) held[0].Add(ms);
                    Disasters.Weather.WaveView.HoldFog = hold;
                    second.Add(ms, (now - ours) * 1000.0 / Stopwatch.Frequency);
                }
                else if (!asked && shoreBodies == null) second.Skip();
                asked = second.Due(_tsuSteps);
                if (asked) Info($"DATA tsunami second at age {run?.Age ?? -1:F0}: {second.Line(_tsuSteps)}{(Disasters.Weather.WaveView.HoldFog ? ", FOG HELD" : "")}");
                ours = now;
            }
            Disasters.Weather.WaveView.HoldFog = false;
            if (held[0].Count > 0 && held[1].Count > 0)
                Info($"DATA tsunami fog and far plane: as they are {held[0].Average():F1} ms a frame (p95 {TsuP95(held[0]):F1}, {held[0].Count} frames), "
                     + $"held at the storm's {held[1].Average():F1} ms (p95 {TsuP95(held[1]):F1}, {held[1].Count} frames)");
        }

        private const double TsuHoldFrom = 165;

        // One second's frames and what the sea's parts and the physics did in them.
        private sealed class TsuSecondOfFrames
        {
            private int _frames, _steps, _jobs;
            private double _ms, _worst, _ours, _jobMs, _mesh, _front, _hook, _spoilt, _until;

            internal TsuSecondOfFrames() => Begin(0);

            private static double Mesh() => Disasters.Weather.WaveView.MeshMs[0] + Disasters.Weather.WaveView.MeshMs[1];
            private static double Hook() => SeaCost.EverOf((int)SeaCost.Slot.WaveView) * 1000.0 / Stopwatch.Frequency;

            private void Begin(int steps)
            {
                _frames = 0;
                _ms = _worst = _ours = 0;
                _steps = steps;
                _jobs = Disasters.Weather.WaveView.Jobs;
                _jobMs = Disasters.Weather.WaveView.JobMs;
                _mesh = Mesh();
                _front = Disasters.Weather.WaveView.FrontMeshMs;
                _hook = Hook();
                _until = Time.realtimeSinceStartup + 1;
            }

            internal void Add(double ms, double ours)
            {
                _frames++;
                _ms += ms;
                _ours += ours;
                if (ms > _worst) _worst = ms;
            }

            // A second with pictures in it says nothing.
            internal void Skip() => _spoilt = 1;

            internal bool Due(int steps)
            {
                if (Time.realtimeSinceStartup < _until) return false;
                if (_frames > 0 && _spoilt == 0) return true;
                _spoilt = 0;
                Begin(steps);
                return false;
            }

            internal string Line(int steps)
            {
                int awake = 0, bodies = 0;
                foreach (var body in UnityEngine.Object.FindObjectsOfType<Rigidbody>())
                {
                    bodies++;
                    if (!body.isKinematic && !body.IsSleeping()) awake++;
                }
                int jobs = Disasters.Weather.WaveView.Jobs - _jobs, n = _frames;
                double jobMs = Disasters.Weather.WaveView.JobMs - _jobMs;
                var line = $"{n} frames, {_ms / n:F1} ms a frame (worst {_worst:F1}), ours {_ours / n:F2}, {jobs} fills of {(jobs > 0 ? jobMs / jobs : 0):F1} ms on the worker, "
                           + $"mesh upload {(Mesh() - _mesh) / n:F2}, front mesh {(Disasters.Weather.WaveView.FrontMeshMs - _front) / n:F2} and camera hook {(Hook() - _hook) / n:F2} ms a frame, {(steps - _steps) / (double)n:F2} physics steps a frame, "
                           + $"far plane {Disasters.Weather.WaveView.SeenFar:F0}, fog end {Disasters.Weather.WaveView.SeenEnd:F0}, {awake} of {bodies} bodies awake";
                Begin(steps);
                return line;
            }
        }

        private static Vector3 TsuGroundAt(float x, float z)
        {
            float y = (float)Sea.Ground(x, z);
            if (Physics.Raycast(new Vector3(x, y + 40f, z), Vector3.down, out var hit, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                y = hit.point.y;
            return new Vector3(x, y, z);
        }

        // The first land going from z this way at x.
        private static Vector3 TsuShore(float x, float z, float step)
        {
            for (int i = 0; i < 600 && Sea.Ground(x, z) < 7.5; i++) z += step;
            return TsuGroundAt(x, z);
        }

        // Open sand just over the sea on the southern shore, with a clear look south: the railway bridge stands on the rest of it.
        private static Vector3 TsuSand()
        {
            foreach (var (x, z) in new[] { (-50f, -512f), (-50f, -505f), (-25f, -495f), (175f, -770f) })
            {
                var at = TsuGroundAt(x, z);
                var eye = at + Vector3.up * 3f;
                if (at.y < 6.9f || at.y > 11f || Physics.Linecast(eye, new Vector3(x, 9f, z - 150f), Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                return at;
            }
            return TsuShore(0f, -1300f, 5f);
        }

        // Dry ground for a car by the sand.
        private static Vector3 TsuCarSpot(Vector3 sand)
        {
            foreach (var (x, z) in new[] { (5f, 5f), (-5f, 5f), (0f, 7f), (8f, 0f), (-8f, 0f), (0f, 0f) })
            {
                var at = TsuGroundAt(sand.x + x, sand.z + z);
                if (at.y >= 7f && at.y <= sand.y + 2f) return at;
            }
            return sand;
        }

        private static string TsuBoatsNear(Vector3 at) => "motorboats within 60 m: " + string.Join(", ",
            ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.GetComponent<PlayerBoatMovement>() && (v.transform.position - at).sqrMagnitude < 3600f)
                .Select(v => $"{v.name} at {v.transform.position:F0}"));

        private void TsuBoatData(string when)
        {
            if (!_tsuBoat) { Info($"DATA tsunami boat {when}: gone, last at {_tsuBoatLast:F1}"); return; }
            var body = _tsuBoat.GetComponent<Rigidbody>();
            var floats = _tsuBoat.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m && m.GetType().Name == "WaterObject").ToList();
            var at = body.worldCenterOfMass;
            Info($"DATA tsunami boat {when}: at {at:F1}, surface {ModSea.Surface(at.x, at.z):F1}, kinematic {body.isKinematic}, " +
                 $"held by the sea {Disasters.Weather.WaveBoats.Of(body) != null}, floats on {floats.Count(m => m.enabled)}/{floats.Count}");
        }

        private static float TsuP95(List<float> frames)
        {
            var times = frames.OrderBy(t => t).ToList();
            return times.Count > 0 ? times[(int)(0.95 * (times.Count - 1))] : float.NaN;
        }

        // Each camera under the water here has the game's underwater view, each over it has not.
        private void TsuTint(string name, bool under)
        {
            var said = new List<string>();
            bool right = true;
            int below = 0;
            foreach (var camera in ModCameras.All)
            {
                var water = camera.IsValid ? camera.Camera.GetComponentInParent<GameplayCameraWater>() : null;
                if (!water) continue;
                var eye = camera.Camera.transform.position;
                double level = ModSea.LevelAt(eye.x, eye.z);
                bool down = eye.y < level - 0.3, tinted = water.GetWaterPostProcessing() != null;
                if (down) below++;
                right &= down == tinted;
                said.Add($"eye {eye.y:F1}, water {level:F1}, tinted {tinted}");
            }
            Check(name, right && said.Count > 0 && (below > 0) == under, string.Join(" | ", said));
        }

        private IEnumerator TsunamiSection()
        {
            yield return F5Setup();
            _tsuId = "tsunami";
            var made = new List<Tracked>();
            var ears = ModPatches.Group(this, "tsunami ears " + (++_groups), g => g.Patch(
                typeof(ModNotify).GetMethods().First(m => m.Name == "Show"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(F4Ears))));
            try
            {
                yield return Ready();
                Disasters.Weather.Tuning.WaveNow = 0;
                yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && Engine.Vortexes.Count == 0, 90f, new Outcome());
                var join = new Outcome();
                yield return JoinLocalPlayer(join);
                Check("tsunami a second player joins", join.Ok, join.Detail);
                if (!join.Ok) yield break;
                yield return Until(() => Character(1) && DataLoaded(LocalPc(1)) == true, DataLoaded(LocalPc(1)) == null ? 10f : 30f, new Outcome());
                yield return TsuFirst(made);
                yield return TsuRide(made);
                Check("tsunami no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                _tsuHear = false;
                _tsuHold = false;
                _tsuPicturing = false;
                TsuUnkeep();
                if (_platform) UnityEngine.Object.Destroy(_platform);
                FloodEvent.TestSeed = null;
                Unpin();
                ShowUi(true);
                if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
                foreach (var one in made)
                    if (one.Original) Despawn(one.Original);
                ears.Harmony.UnpatchSelf();
                RestoreFlood5();
            }
        }

        // "Stop all" on its own.
        private IEnumerator TsunamiStopSection()
        {
            yield return F5Setup();
            try
            {
                yield return Ready();
                Disasters.Weather.Tuning.WaveNow = 0;
                yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && Engine.Vortexes.Count == 0, 90f, new Outcome());
                var join = new Outcome();
                yield return JoinLocalPlayer(join);
                Check("tsustop a second player joins", join.Ok, join.Detail);
                if (!join.Ok) yield break;
                yield return Until(() => Character(1) && DataLoaded(LocalPc(1)) == true, DataLoaded(LocalPc(1)) == null ? 10f : 30f, new Outcome());
                yield return TsuSecond();
                Check("tsustop no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
                RestoreFlood5();
            }
        }

        private IEnumerator TsuPlace(Vector3 street, Vector3 beach)
        {
            yield return GetOut("tsunami", 0);
            yield return Teleport(street);
            TsuKeep(beach);
            var kept = new Outcome();
            yield return Until(TsuLoaded, 20f, kept);
            if (!kept.Ok) Check("tsunami the beach's chunks are loaded and kept", false, $"not in 20 s round {beach:F0}");
            // Player 2 after player 1, and held on the beach: set down once, a player just joined falls through or is put
            // elsewhere. He is let go when he is put by the driver's car.
            Info($"DATA tsunami player 2 before at {Character(1).GetPlayerPosition():F0}");
            _tsuHold = true;
            StartCoroutine(TsuHold(beach));
            float began = Time.realtimeSinceStartup, since = -1f;
            while (Time.realtimeSinceStartup - began < 30f && !(since >= 0f && Time.realtimeSinceStartup - since >= 10f))
            {
                yield return null;
                if (!Wet.Guard.Loaded(beach)) since = -1f;
                else if (since < 0f) since = Time.realtimeSinceStartup;
            }
            Info($"DATA tsunami player 2 at {Character(1).GetPlayerPosition():F0}, {Vector3.Distance(Character(1).GetPlayerPosition(), beach):F0} m from the sand, "
                 + $"beach loaded {since >= 0f} after {Time.realtimeSinceStartup - began:F0} s");
        }

        private IEnumerator TsuHold(Vector3 beach)
        {
            while (_tsuHold && !(TsuRun != null && TsuPlan != null && Sea.Built != null && TsuRun.Age > TsuFront(TsuPlan, beach) - 2))
            {
                yield return new WaitForFixedUpdate();
                if (_tsuHold && Character(1)) Character(1).SetPlayerPositionAndRotation(beach + Vector3.up * 1.5f, Character(1).GetPlayerRotation(), true);
            }
        }

        private IEnumerator TsuFirst(List<Tracked> made)
        {
            var beach = TsuSand();
            var north = TsuShore(0f, 1400f, -5f);
            // Near the shore: farther out the chunk isn't loaded and the game takes the boat away.
            float z = beach.z;
            for (int i = 0; i < 40 && ModSea.Depth(beach.x, z) < 3; i++) z -= 3f;
            var park = TsuCarSpot(beach);
            var deep = new Vector3(beach.x, 7f, z - 4f);
            yield return TsuPlace(F23Street, beach);
            float off = Flat(Character().GetPlayerPosition() - F23Street);
            Check("tsunami player 1 stands in the street", off <= 5f && PlayerAt(0).IsSeated != true,
                  $"{off:F0} m off, at {Character().GetPlayerPosition():F0}, seated {PlayerAt(0).IsSeated}");
            // Nothing after this means anything with him elsewhere.
            if (off > 5f) yield break;
            Info($"DATA tsunami places: street {F23Street:F0}, shore {beach:F0}, boat {deep:F0} ({ModSea.Depth(deep.x, deep.z):F1} m deep), north coast {north:F0}");
            var street = new Vector3(F23Street.x, Character().GetCenterFeetPosition().y, F23Street.z);
            var way = new Vector3(10f, 0f, 4f).normalized;
            Tracked car = null, driven = null, barrel = null, boat = null, beached = null, plane = null;
            // In a metre of water by the sand: the draw-down leaves it on the bare bed.
            float shallow = beach.z;
            for (int i = 0; i < 40 && ModSea.Depth(beach.x - 14f, shallow) < 1; i++) shallow -= 1f;
            string address = VehicleAddress(PlainCar);
            if (address == null) Skip("tsunami the car", "no car loaded to copy");
            else yield return F23Make("tsunami", address, street + way * 8f + Vector3.up * 0.3f, "car", t => car = t);
            yield return F23Make("tsunami", Barrel, street - way * 4f + Vector3.up * 0.3f, "barrel", t => barrel = t);
            yield return F23Make("tsunami", MotorBoat, deep, "motorboat", t => boat = t);
            yield return F23Make("tsunami", MotorBoat, new Vector3(beach.x - 14f, 7f, shallow - 2f), "beach motorboat", t => beached = t);
            yield return F23Make("tsunami", AircraftAddress(SeaPlane), new Vector3(beach.x + 16f, 7f, z - 4f), "sea plane", t => plane = t);
            if (address != null) yield return F23Make("tsunami", address, park + Vector3.up * 0.5f, "driver's car", t => driven = t);
            made.AddRange(new[] { car, driven, barrel, boat, beached, plane }.Where(t => t != null));
            yield return TsuBoatsMake(made, deep, street, way);
            yield return Wait(4f);
            _tsuCar = car?.Original ? car.Original.GetComponent<PlayerVehicle>() : null;
            _tsuBoat = boat?.Original ? boat.Original.GetComponent<PlayerVehicle>() : null;
            _tsuDriven = driven?.Original ? driven.Original.GetComponent<PlayerVehicle>() : null;
            if (_tsuDriven)
            {
                _tsuHold = false;
                Character(1).SetPlayerPositionAndRotation(_tsuDriven.transform.position + Vector3.up * 3f + _tsuDriven.transform.right * 3f,
                                                          _tsuDriven.transform.rotation, true);
                yield return Wait(2f);
                _tsuDriven.GetActionEnterExitInteract().RequestEnter(LocalPc(1));
                var seated = new Outcome();
                yield return Until(() => PlayerAt(1).IsSeated == true, 10f, seated);
                Check("tsunami the second player sits in the car on the beach", seated.Ok);
                if (!seated.Ok)
                {
                    _tsuHold = true;
                    StartCoroutine(TsuHold(beach));
                }
                yield return Wait(2f);
            }
            Vector3 carAt = _tsuCar ? _tsuCar.transform.position : default, boatAt = _tsuBoat ? _tsuBoat.transform.position : default;
            _tsuFloats.Clear();
            foreach (var (name, one) in new[] { ("boat at the beach", beached), ("boat in deeper water", boat), ("sea plane", plane) })
            {
                var vehicle = one?.Original ? one.Original.GetComponent<PlayerVehicle>() : null;
                if (vehicle) _tsuFloats.Add(new TsuFloat { Name = name, Boat = vehicle, From = vehicle.transform.position });
                Check($"tsunami the {name} is there at the start", vehicle, vehicle ? $"at {vehicle.transform.position:F1}, {ModSea.Depth(vehicle.transform.position.x, vehicle.transform.position.z):F1} m of water" : "gone");
            }
            _tsuBoatLast = boatAt;
            Info($"DATA tsunami boat at {boatAt:F1}, chunk loaded {Wet.Guard.Loaded(boatAt)}, sand {beach:F1}, driver's car at {(_tsuDriven ? _tsuDriven.transform.position : default):F1}");
            TsuBoatData("at the start");
            // The minute before, in the same places, for the frame time to be held against; the calm sea's boats for how high
            // over it they float.
            var before = new List<float>();
            F23Cap(true);
            float began = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - began < 60f)
            {
                yield return null;
                before.Add(Time.unscaledDeltaTime * 1000f);
                // The boat in deeper water and the sea plane, each for itself: the one by the sand may lie on the bed.
                foreach (var floating in _tsuFloats)
                {
                    if (floating.Name == "boat at the beach" || !floating.Boat) continue;
                    var com = floating.Boat.GetComponent<Rigidbody>().worldCenterOfMass;
                    floating.Normal += com.y - ModSea.Surface(com.x, com.z);
                    floating.NormalSeen++;
                }
            }
            foreach (var one in _tsuFloats)
                one.Normal = one.NormalSeen > 0 ? one.Normal / one.NormalSeen : double.NaN;
            var deepOne = _tsuFloats.FirstOrDefault(f => f.Name == "boat in deeper water");
            _tsuNormal = deepOne?.Normal ?? double.NaN;
            _tsuNormalSeen = deepOne?.NormalSeen ?? 0;
            // The boat by the sand is a motorboat too.
            foreach (var one in _tsuFloats)
                if (one.Name == "boat at the beach") one.Normal = _tsuNormal;
            Info($"DATA tsunami after the minute: player 1 at {Character().GetPlayerPosition():F0}, player 2 at {Character(1).GetPlayerPosition():F0}, {_tsuNormalSeen} looks at the deep boat, "
                 + $"driver's car at {(_tsuDriven ? _tsuDriven.transform.position : default):F1}; {TsuBoatsNear(deep)}");
            foreach (var one in _tsuFloats)
            {
                if (!one.Boat) continue;
                var com = one.Boat.GetComponent<Rigidbody>().worldCenterOfMass;
                Info($"DATA tsunami {one.Name} on the calm sea: {com.y - ModSea.Surface(com.x, com.z):F2} m over it, {ModSea.Depth(com.x, com.z):F1} m deep; its kind afloat {one.Normal:F2}, reckoned {Disasters.Weather.WaveBoats.Of(one.Boat.GetComponent<Rigidbody>())?.Ride ?? double.NaN:F2}");
            }
            bool roofed = F4Roof();
            int lost = Wet.Guard.Lost;

            // Step 1: Start in F2.
            FloodEvent.TestSeed = TsuWest;
            SummonForget();
            var opened = new Outcome();
            yield return SummonOpen(null, opened);
            var root = PageRows();
            Check("tsunami the menu's five rows, each with an icon", opened.Ok && root.Count == 5 && root.All(r => r.HasIcon && r.LabelFits),
                  string.Join(" | ", root.Select(r => $"{r.Label}: icon={r.HasIcon} fits={r.LabelFits}")));
            yield return Shot("tsunami-menu");
            yield return SummonOpen(TsunamiTexts.Button, opened);
            yield return SummonLook("tsunami-page", "Start", TsunamiTexts.SizeName(TsunamiSize.City));

            _tsuPlayers.Clear();
            for (int i = 0; i < 2; i++)
                _tsuPlayers.Add(new TsuPlayer { Index = i, From = Character(i).GetHipRigidbody().position });
            _tsuSpot = Character().GetCenterFeetPosition();
            _tsuDryAt = _tsuMetAt = _tsuMapAt = double.NaN;
            _tsuBoatOff = _tsuOurs = 0;
            _tsuBoatSeen = 0;
            _tsuCarFloated = _tsuCarStalled = _tsuCarEarly = false;
            _tsuCarFront = _tsuDrivenFront = _tsuCarUp = double.NaN;
            _tsuCarNear = float.NaN;
            _tsuSteps = 0;
            _tsuDebrisAt = double.NaN;
            _tsuDebrisEarly = false;
            _tsuLook = 0;
            _tsuFrames.Clear();
            _tsuThrown.Clear();
            F4Told.Clear();
            var parts = new[] { Disasters.Cost.Slot.HighWater, Disasters.Cost.Slot.Hanging, Disasters.Cost.Slot.Mess };
            var cost = parts.Select(s => Disasters.Cost.EverOf((int)s)).ToArray();
            int begun = FloodEvent.Begun;
            KitProbe.Press(Presser, "Start");
            var started = new Outcome();
            yield return Until(() => FloodEvent.Begun > begun && TsuPlan != null, 10f, started);
            Check("tsunami Start in F2 begins one", started.Ok, FloodEvent.LastRefusal ?? FloodEvent.Debug());
            if (!started.Ok) yield break;
            if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
            _tsuHear = true;
            StartCoroutine(TsuListen());
            StartCoroutine(TsuFrames());
            F23Cap(true);
            Disasters.Cost.Reset();
            SeaCost.Reset();
            yield return Wait(8f);
            var plan = TsuPlan;
            if (plan == null) { Check("tsunami still runs after 8 s", false, FloodEvent.Debug()); yield break; }
            Check("tsunami the surge's maps are there", ModSea.SurgeReady, FloodEvent.Debug());
            StartCoroutine(TsuBoatsWatch(plan, _tsuCar));
            Info($"DATA tsunami seed {TsuWest}: from {Sea.Built?.From ?? double.NaN:F0} degrees, {ModSea.SurgeSpeeds}, peak {plan.Peak:F1}, launch {plan.Launch:F0}, shore {plan.Shore:F0}, covered {plan.Covered:F0}; told {string.Join(" | ", F4Told)}");
            Check("tsunami the message is told and says west", F4Told.Contains(TsunamiTexts.Warning(270)), string.Join(" | ", F4Told));
            Check("tsunami the sirens sound at the start", Sirens.Sounding, $"at age {TsuRun.Age:F0}, {Sirens.Debug()}");

            // Step 2: the sea goes back, and the front comes. Plane pictures from behind the sand, looking at where it comes from.
            var runs = Sea.Built != null ? new Vector3((float)Sea.Built.Map.Dx, 0f, (float)Sea.Built.Map.Dz) : Vector3.forward;
            var above = beach + runs * 180f + new Vector3(runs.z, 0f, -runs.x) * 60f;
            above.y = 130f;
            var toward = beach - runs * 350f;
            toward.y = 10f;
            double lands = Sea.Built != null ? TsuFront(plan, beach) : plan.Launch + plan.Shore;
            yield return TsuAge("age 41", () => 41, 90f);
            Check("tsunami the sea is at -1.5 by age 41", _tsuDryAt <= 41, $"at {_tsuDryAt:F1} s, level {ModSea.Level:F2}");
            Check("tsunami the sirens are ordered off after 30 s", !Sirens.Sounding && FloodEvent.Warned, $"at age {TsuRun?.Age ?? -1:F0}, {Sirens.Debug()}");
            // Before the planes: pictures queue up, and the street's would be asked too late.
            yield return TsuAge("the street's picture", () => _tsuMapAt - 22, 180f);
            var eye = new Vector3(F23Street.x, 46f, F23Street.z + 12f);
            var down = new Vector3(F23Street.x, 41f, F23Street.z - 40f);
            yield return TsuShot("street-before", eye, down, () => TsuTint("tsunami before the front the view is dry", false));
            foreach (var (age, name) in new[] { (lands - 11, "plane-065"), (lands - 4, "plane-080") })
            {
                yield return TsuAge(name, () => age, 90f);
                yield return TsuShot(name, above, toward);
            }
            double meets = _tsuMapAt;
            if (roofed)
            {
                yield return TsuAge("the roof's picture", () => meets - 8, 180f);
                var from = _f4Roof + new Vector3(0f, 14f, 22f);
                Info($"DATA tsunami roof eye {from:F1}, inside something {Physics.CheckSphere(from, 1f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)}");
                yield return TsuShot("roof", from, new Vector3(_f4Roof.x, _f4Roof.y - 6f, _f4Roof.z - 90f));
            }
            else Skip("tsunami the roof's picture", "no roof over y 50 near the street");
            double last = plan.Launch + plan.Shore;
            bool floats = _tsuFloats.Count > 0 && Sea.Built != null;
            if (floats)
            {
                last = _tsuFloats.Where(f => !double.IsNaN(f.Front)).Select(f => f.Front).DefaultIfEmpty(plan.Launch + plan.Shore).Max();
                yield return TsuAge("the front at the boats", () => last + 3, 120f);
                TsuBoatData("as the front has passed");
            }
            yield return TsuAge("the street's second picture", () => meets + 3, 60f);
            yield return TsuShot("street-under", eye, down, () => TsuTint("tsunami under the front the game tints the view", true));
            // The street's pictures can't wait; how the boats and the driven car fared is noted as it happens.
            if (floats)
            {
                yield return TsuAge("the boats up", () => last + 11, 60f);
                foreach (var one in _tsuFloats)
                    Check($"tsunami the {one.Name} floats up with the front", one.Up - one.Front <= 10 && (one.Near <= 120 || one.Heights.Held > 0),
                          $"front at {one.Front:F1}, up at {one.Up:F1}, a player {one.Near:F0} m off at the front; lowest before it {one.Lowest:F1} with the water at {one.LowSurface:F1}, there {(bool)one.Boat}{(one.Boat ? $", now {one.Boat.transform.position:F0}" : "")}");
            }
            if (_tsuDriven)
            {
                yield return TsuAge("the front at the beach car", () => (double.IsNaN(_tsuDrivenFront) ? plan.Launch + plan.Shore : _tsuDrivenFront) + 8, 120f);
                Check("tsunami the driven car has a dead engine in the water", _tsuCarStalled,
                      $"stalled {_tsuCarStalled}, front at {_tsuDrivenFront:F1}, car there {(bool)_tsuDriven} at {(_tsuDriven ? _tsuDriven.transform.position : default):F1}, seated {PlayerAt(1).IsSeated}");
            }
            else if (driven != null) Check("tsunami the driven car has a dead engine in the water", false, "the car was gone before the front");
            if (car != null)
            {
                yield return TsuAge("the front at the car", () => (double.IsNaN(_tsuCarFront) ? meets : _tsuCarFront) + 6, 60f);
                Check("tsunami the car floats within 5 s of the front", _tsuCarFloated && _tsuCarUp - _tsuCarFront <= 5 && _tsuCarEarly && _tsuCarNear <= 70,
                      $"front at {_tsuCarFront:F1}, floated {(_tsuCarFloated ? $"at {_tsuCarUp:F1}" : "never")}, a player {_tsuCarNear:F0} m off then, before Streets {_tsuCarEarly}, there {(bool)_tsuCar}");
            }

            yield return TsuNoWaves(meets);

            // The hand-over.
            yield return TsuAge("the hand-over", () => plan.Begins(FloodPhase.Streets) + 6, 200f);
            yield return TsuAge("High", () => plan.Begins(FloodPhase.High) + 1, 30f);
            foreach (var one in _tsuPlayers)
                Info($"DATA tsunami player {one.Index + 1}: knocked out x{one.Knockouts}, by the front at {one.KnockedAt:F1}, afloat at {one.AfloatAt:F1}, " +
                     $"swept {Flat(one.AtHigh - one.From):F0} m, largest step in the hand-over {one.HandOverStep:F2} m");
            foreach (var thrown in _tsuThrown)
                Info($"DATA tsunami throwing {thrown.Key}: {thrown.Value.Up:F1} m/s up, {thrown.Value.Side:F1} m/s sideways"
                     + (thrown.Key == "player 1" ? "" : $", {thrown.Value.Over:F2} m over the water at most"));
            var first = _tsuPlayers[0];
            Check("tsunami the front meets player 1 within 3 s of the map's time", Math.Abs(_tsuMetAt - _tsuMapAt) <= 3,
                  $"met at {_tsuMetAt:F1}, the map says {_tsuMapAt:F1}, at {_tsuSpot:F0}");
            Check("tsunami player 1 is knocked out once", first.Knockouts == 1 && !double.IsNaN(first.KnockedAt), $"{first.Knockouts} times, {first.KnockedAt:F1}");
            Check("tsunami player 1 is afloat within 5 s", first.AfloatAt - first.KnockedAt <= 5, $"{first.AfloatAt - first.KnockedAt:F1} s");
            Check("tsunami player 1 is swept 20 to 400 m", Flat(first.AtHigh - first.From) >= 20 && Flat(first.AtHigh - first.From) <= 400, $"{Flat(first.AtHigh - first.From):F0} m");
            Check("tsunami nobody jumps over 0.5 m at the hand-over", _tsuPlayers.All(p => p.HandOverStep <= 0.5),
                  string.Join(", ", _tsuPlayers.Select(p => $"{p.HandOverStep:F2}")));
            foreach (var one in _tsuFloats)
            {
                Info($"DATA tsunami {one.Name} {one.Heights.Line(one.Normal)}");
                string rides = $"tsunami the {one.Name} rides within 1 m of how it floats";
                if (one.Heights.Hidden) Skip(rides, "under something solid: " + one.Heights.Line(one.Normal));
                else Check(rides, one.Heights.Low(one.Normal), one.Heights.Line(one.Normal));
            }
            TsuBoatsChecks();
            Check("tsunami debris within 20 s of the front, before the streets", _tsuDebrisAt - _tsuMetAt <= 20 && _tsuDebrisEarly,
                  $"first at {_tsuDebrisAt:F1}, the front at {_tsuMetAt:F1}, before Streets {_tsuDebrisEarly}");
            // Single long steps come of a busy PC and of the first search, so a step may take 20 ms, but no more than one call
            // in 200 may go over 5 ms (run slice2b: 7 of 7,821 at a load of 28). On a quiet PC the share should be near 0.
            int looks = Disasters.Cost.Of(Disasters.Cost.Slot.LookRound).Calls, slow = Disasters.Cost.LongOf(Disasters.Cost.Slot.LookRound);
            double longest = Disasters.Cost.WorstOf(Disasters.Cost.Slot.LookRound), share = looks > 0 ? 100.0 * slow / looks : double.NaN;
            string look = $"{longest:F2} ms at most, {slow} of {looks} calls over 5 ms ({share:F3} %)";
            Info($"DATA tsunami look round: {look}");
            Check("tsunami a surge's look round takes under 20 ms a step, and over 5 ms at most one call in 200", _tsuLook > 0 && longest <= 20 && share <= 0.5, look);
            if (boat != null) Check("tsunami the boat stays within 3 m of the surface in deep water", _tsuBoat && _tsuBoatSeen > 100 && _tsuBoatOff <= 3,
                                $"{_tsuBoatOff:F2} m at most over {_tsuBoatSeen} steps, there {(bool)_tsuBoat}, last at {_tsuBoatLast:F1}");
            if (_tsuDriven && PlayerAt(1).IsSeated == true)
            {
                _tsuDriven.GetActionEnterExitInteract().RequestExit(LocalPc(1));
                yield return Until(() => PlayerAt(1).IsSeated != true, 10f, new Outcome());
            }
            // One player held under drowns by the game and comes back dry.
            yield return TsuDrown(1);

            yield return TsuAge("the fall", () => plan.Begins(FloodPhase.Fall), 60f);
            float p95 = TsuP95(_tsuFrames), was = TsuP95(before);
            double mean = _tsuFrames.Count > 0 ? _tsuOurs / _tsuFrames.Count : double.NaN;
            string frames = $"p95 {was:F1} ms in the minute before ({before.Count} frames), {p95:F1} ms during ({_tsuFrames.Count} frames)";
            Check("tsunami our parts take under 6 ms a frame", mean < 6, $"{mean:F2} ms on average");
            Check("tsunami p95 is under 33 ms", p95 < 33, frames);
            Check("tsunami p95 is at most 5 ms over the minute before", p95 - was <= 5, frames);
            for (int i = 0; i < parts.Length; i++)
                Info($"DATA tsunami cost {parts[i]}: {(Disasters.Cost.EverOf((int)parts[i]) - cost[i]) * 1000.0 / Stopwatch.Frequency:F0} ms in all");
            Info($"DATA tsunami cost parts: {Disasters.Cost.Line()}{SeaCost.Line()}");
            F23Cap(false);

            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 260f, over);
            _tsuHear = false;
            Check("tsunami ends with the sea flat", over.Ok && Math.Abs(ModSea.Level - Sea.Flat) < 0.01 && !ModSea.SurgeLive,
                  $"level {ModSea.Level:F2}, {FloodEvent.Debug()}");
            // What somebody stood by or looked at goes home with the clean-up, as after a flood. A player the run left beside the
            // car would keep it: both stand off first, near enough for its part to stay loaded.
            if (_tsuCar)
                Info($"DATA tsunami car before the clean-up: at {_tsuCar.transform.position:F1}, home {carAt:F1}, a player {TsuNearest(_tsuCar.transform.position):F0} m from it, "
                     + $"due {Wet.Guard.IsDue(_tsuCar.gameObject.GetInstanceID())}");
            for (int i = 0; i < 2; i++)
                if (Character(i)) Character(i).SetPlayerPositionAndRotation(carAt + new Vector3(70f + 3f * i, 30f, 0f), Quaternion.Euler(0f, 90f, 0f), true);
            // The boat's place is kept, to see it there.
            var boatPlace = _tsuBoat ? _tsuBoat.transform.position : _tsuBoatLast;
            var there = new Outcome();
            if (boat != null)
            {
                TsuKeep(boatPlace);
                yield return Until(TsuLoaded, 20f, there);
            }
            yield return Wait(5f);
            yield return Tidy("tsunami");
            yield return Wait(5f);
            if (_tsuCar) Check("tsunami the car is home", Vector3.Distance(_tsuCar.transform.position, carAt) <= 5f, $"{Vector3.Distance(_tsuCar.transform.position, carAt):F1} m off");
            // 30 s after the sea is flat, with the waits above.
            yield return Wait(20f);
            yield return TsuBoatsHome();
            if (boat != null)
            {
                const string lies = "tsunami the boat is there and lies on the water or the ground";
                if (!there.Ok) Skip(lies, $"its chunk at {boatPlace:F0} didn't load");
                else if (!_tsuBoat) Check(lies, false, $"gone, last at {_tsuBoatLast:F1}");
                else
                {
                    var at = _tsuBoat.transform.position;
                    double below = TsuBelow(_tsuBoat, at);
                    Check(lies, at.y <= below + 3, $"at {at:F1}, the water or ground below {below:F1}, {Vector3.Distance(at, boatAt):F0} m from its start");
                }
                TsuUnkeep();
            }
            Check("tsunami few props are lost", FewLost(lost), $"{Wet.Guard.Lost - lost} lost, {Wet.Guard.LostOwn} of a player's own");
        }

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private IEnumerator TsuDrown(int index)
        {
            const string name = "tsunami a player held under drowns and comes back dry";
            float level = (float)ModSea.Level;
            var spot = Vector3.zero;
            float best = float.MaxValue;
            for (float x = -96f; x <= 96f; x += 6f)
                for (float z = -96f; z <= 96f; z += 6f)
                {
                    var from = new Vector3(F23Street.x + x, 120f, F23Street.z + z);
                    if (x * x + z * z >= best || !Physics.Raycast(from, Vector3.down, out var hit, 150f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        || hit.point.y > level - 1.8f || hit.normal.y < 0.95f) continue;
                    best = x * x + z * z;
                    spot = hit.point;
                }
            var character = Character(index);
            if (best == float.MaxValue || !character || character.IsDead()) { Check(name, false, "no open ground under the water, or the player is dead"); yield break; }
            var under = spot + Vector3.up * 0.8f;
            float t0 = Time.realtimeSinceStartup;
            while (Character(index) && !Character(index).IsDead() && Time.realtimeSinceStartup - t0 < 30f)
            {
                yield return new WaitForFixedUpdate();
                Character(index).SetPlayerPositionAndRotation(under, Character(index).GetPlayerRotation(), true);
            }
            if (Character(index) && !Character(index).IsDead()) { Check(name, false, $"not drowned in 30 s at {under:F1}"); yield break; }
            Info($"DATA tsunami drowned after {Time.realtimeSinceStartup - t0:F1} s at {under:F1}");
            var back = new Outcome();
            yield return Until(() => Character(index) && !Character(index).IsDead() && Vector3.Distance(Character(index).GetPlayerPosition(), under) > 8f, 40f, back);
            if (!back.Ok) { Check(name, false, "not back elsewhere in 40 s"); yield break; }
            yield return Wait(3f);
            var feet = Character(index).GetCenterFeetPosition();
            bool wet = Character(index).GetPlayerCharacterMovement().IsInWater();
            Check(name, !wet && feet.y > ModSea.Level, $"feet at {feet:F1}, level {ModSea.Level:F1}, in water {wet}, stop {Wet.SafeRespawn.Last}");
        }

        // With "waves" at 0 for 20 s of the front, the wave is still drawn.
        private IEnumerator TsuNoWaves(double meets)
        {
            yield return TsuAge("the waves at 0", () => meets + 12, 90f);
            if (TsuRun == null || Sea.Built == null) yield break;
            double was = Disasters.Weather.Tuning.Waves, from = TsuRun.Age;
            try
            {
                Disasters.Weather.Tuning.Waves = 0;
                yield return TsuAge("9 s without waves", () => from + 9, 40f);
                var line = new Disasters.Weather.FrontLine();
                var near = new Disasters.Weather.V3(F23Street.x, F23Street.y, F23Street.z);
                if (Sea.Surging != null) SurgeLine.Trace(Sea.Built, Sea.Surging.At(Sea.PictureTime), near, line);
                int best = -1;
                double far = double.MaxValue;
                for (int c = 0; c < line.Count; c++)
                {
                    double d = (line.X[c] - near.X) * (line.X[c] - near.X) + (line.Z[c] - near.Z) * (line.Z[c] - near.Z);
                    if (d < far) { far = d; best = c; }
                }
                Check("tsunami there is a front to look at without waves", best >= 0, FloodEvent.Debug());
                if (best >= 0)
                {
                    // From ahead of it and above, at the water behind it.
                    var toe = new Vector3((float)line.X[best], 0f, (float)line.Z[best]);
                    var back = new Vector3((float)line.Nx[best], 0f, (float)line.Nz[best]);
                    var behind = toe + back * 60f;
                    behind.y = (float)ModSea.LevelAt(behind.x, behind.z);
                    var eye = toe - back * 90f;
                    eye.y = behind.y + 30f;
                    yield return TsuShot("no-waves", eye, behind, () => Check("tsunami with waves at 0 the wave is still drawn",
                        Sea.Waves && Disasters.Weather.WaveView.FrontColumns > 0,
                        $"drawn {Sea.Waves}, {Disasters.Weather.WaveView.FrontColumns} columns, sea height {Sea.Height:F2}"));
                }
                yield return TsuAge("20 s without waves", () => from + 20, 40f);
            }
            finally { Disasters.Weather.Tuning.Waves = was; }
        }

        // Player 1 seated in a motorboat at open sea, the boat 5 m east of the spot; nothing is handed on if that fails.
        private IEnumerator TsuSeat(Vector3 spot, List<Tracked> made, Action<PlayerVehicle> to)
        {
            yield return GetOut(_tsuId + " ride", 0);
            // On a platform with the chunks kept, as the storm sea's tests do: left in open sea the player drowns and the boat
            // is taken away.
            TsuKeep(spot);
            _deck = new Vector3(spot.x, Surface + 30f, spot.z);
            Platform();
            Character().SetPlayerPositionAndRotation(Deck + Vector3.up * 1.2f, Character().GetPlayerRotation(), true);
            var loaded = new Outcome();
            yield return Until(TsuLoaded, 20f, loaded);
            if (!loaded.Ok) { Check(_tsuId + " the chunks round the ride's boat are loaded", false, $"not in 20 s round {spot:F0}"); yield break; }
            Tracked one = null;
            yield return F23Make(_tsuId, MotorBoat, spot + new Vector3(5f, 0.5f, 0f), "ride motorboat", t => one = t);
            if (one != null) made.Add(one);
            yield return Wait(4f);
            var boat = one?.Original ? one.Original.GetComponent<PlayerVehicle>() : null;
            Info($"DATA {_tsuId} ride: player 1 at {Character().GetPlayerPosition():F0}, chunk loaded {Wet.Guard.Loaded(spot)}, the spawned boat is there {(bool)boat}; {TsuBoatsNear(spot)}");
            Check(_tsuId + " the ride's boat is there", boat, $"at {spot:F0}, {ModSea.Depth(spot.x, spot.z):F1} m deep");
            if (!boat) yield break;
            Character().SetPlayerPositionAndRotation(boat.transform.position + Vector3.up * 2.5f, boat.transform.rotation, true);
            yield return Wait(0.5f);
            if (!boat) { Check(_tsuId + " the ride's boat is still there", false, $"gone at {spot:F0}"); yield break; }
            boat.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => PlayerAt(0).IsSeated == true, 10f, seated);
            Check(_tsuId + " player 1 sits in the ride's boat", seated.Ok);
            if (!seated.Ok) yield break;
            // The boat comes up through its height.
            if (_platform) UnityEngine.Object.Destroy(_platform);
            yield return Wait(3f);
            // The game swaps the boat for its own copy when the driver gets in.
            var here = Character().GetPlayerPosition();
            boat = Driven(0);
            if (boat && !boat.GetComponent<PlayerBoatMovement>()) boat = null;
            if (!boat) { Check(_tsuId + " the ride's boat is there once seated", false, $"none near {here:F0}"); yield break; }
            to(boat);
        }

        // Player 1 in a motorboat 200 m off the beach as the front gets there, and another tsunami for it.
        private IEnumerator TsuRide(List<Tracked> made)
        {
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 120f, new Outcome());
            var beach = TsuSand();
            var spot = new Vector3(beach.x, 7f, beach.z - 200f);
            PlayerVehicle boat = null;
            yield return TsuSeat(spot, made, got => boat = got);
            if (!boat) yield break;
            var body = boat.GetComponent<Rigidbody>();
            double normal = 0;
            int looks = 0;
            float began = Time.realtimeSinceStartup;
            while (boat && Time.realtimeSinceStartup - began < 5f)
            {
                yield return new WaitForFixedUpdate();
                var com = body.worldCenterOfMass;
                normal += com.y - ModSea.Surface(com.x, com.z);
                looks++;
            }
            normal = looks > 0 ? normal / looks : double.NaN;
            Info($"DATA tsunami ride: boat at {body.worldCenterOfMass:F1}, {ModSea.Depth(body.position.x, body.position.z):F1} m deep, floats {normal:F2} m over the water");
            int begun = FloodEvent.Begun;
            var replies = new List<string>();
            F4Told.Clear();
            ModConsole.Execute(this, Presser, $"tsunami city {TsuEast}", (text, error) => replies.Add((error ? "ERROR " : "") + text));
            var started = new Outcome();
            yield return Until(() => FloodEvent.Begun > begun && TsuPlan != null && ModSea.SurgeReady && Sea.Built != null, 30f, started);
            Check("tsunami the ride's tsunami begins", started.Ok, string.Join(" | ", replies) + " " + FloodEvent.Debug());
            if (!started.Ok) yield break;
            // The plan has the surge's real times a few seconds in.
            yield return TsuAge("the surge's own times", () => 5, 30f);
            var plan = TsuPlan;
            if (plan == null) { Check("tsunami the ride's tsunami still runs after 5 s", false, FloodEvent.Debug()); yield break; }
            Check("tsunami the ride's message says east", F4Told.Contains(TsunamiTexts.Warning(90)), string.Join(" | ", F4Told));
            Info($"DATA tsunami ride seed {TsuEast}: from {Sea.Built.From:F0} degrees, {ModSea.SurgeSpeeds}, peak {plan.Peak:F1}, launch {plan.Launch:F0}, shore {plan.Shore:F0}");
            var heights = new TsuHeights();
            var map = Sea.Built.Map;
            var side = new Vector3((float)map.Dz, 0f, -(float)map.Dx).normalized;
            double front = double.NaN, worst = 0, least = 1, next = -1, mostUp = 0, mostSide = 0, mostOver = double.MinValue;
            bool afloat = false, listening = true;
            IEnumerator Listen()
            {
                while (listening && boat && TsuRun != null)
                {
                    yield return new WaitForFixedUpdate();
                    if (!boat || TsuRun == null) break;
                    var com = body.worldCenterOfMass;
                    // As long as the front is not there, where the boat now lies says when it gets there.
                    if (double.IsNaN(front) || TsuRun.Age < front - 3) front = TsuFront(plan, com);
                    double since = TsuRun.Age - front;
                    heights.Add(boat, since);
                    if (since >= -1 && since <= 20)
                    {
                        var velocity = body.velocity;
                        double over = com.y - ModSea.Surface(com.x, com.z);
                        if (since >= 0)
                        {
                            mostUp = Math.Max(mostUp, velocity.y);
                            mostSide = Math.Max(mostSide, Flat(velocity));
                            mostOver = Math.Max(mostOver, over);
                        }
                        if (since >= next)
                        {
                            next = since + 0.25;
                            Info($"DATA tsunami ride at {since:F2} s: {over:F2} m over the water, up {body.transform.up.y:F2}, speed {velocity.magnitude:F1} m/s, seated {PlayerAt(0).IsSeated}");
                        }
                    }
                    if (since < -1 || since > 20 || ModSea.Depth(com.x, com.z) <= 2) continue;
                    worst = Math.Max(worst, Math.Abs(com.y - ModSea.Surface(com.x, com.z)));
                    least = Math.Min(least, body.transform.up.y);
                }
            }
            var listen = StartCoroutine(Listen());
            var drive = StartCoroutine(TsuDriveAt(boat, () => front, false));
            // The front on the city's east bank, seen from over its streets: it is there before it is at the boat.
            var bank = new Vector3(500f, 41f, -160f);
            double lands = TsuFront(plan, bank);
            Check("tsunami from the east the clock's shore is the east bank", Math.Abs(lands - (plan.Launch + plan.Shore)) <= 1 && lands >= 99,
                  $"the bank at {lands:F1}, the clock's shore {plan.Launch + plan.Shore:F1}");
            foreach (var (before, name) in new[] { (7, "east-7s"), (3, "east-3s") })
            {
                yield return TsuAge(name, () => lands - before, 180f);
                yield return TsuShot(name, bank + new Vector3(-90f, 45f, 0f), bank + new Vector3(250f, -10f, 0f));
            }
            yield return Until(() => TsuRun == null || TsuRun.Age >= front - 1, 180f, new Outcome());
            // Off the south beach the fronts from both sides of the south-eastern mountain meet.
            yield return TsuAge("east-beach", () => TsuFront(plan, beach) - 2, 60f);
            yield return TsuShot("east-beach", beach + new Vector3(0f, 25f, 60f), beach + new Vector3(100f, 0f, -150f));
            yield return TsuAge("10 s after the ride", () => front + 13, 40f);
            if (boat)
            {
                var com = body.worldCenterOfMass;
                double over = com.y - ModSea.Surface(com.x, com.z);
                afloat = Math.Abs(over) <= 3 && ModSea.Depth(com.x, com.z) > 5 && body.transform.up.y > 0.5f;
                Info($"DATA tsunami ride 10 s after: at {com:F1}, {over:F2} m over the water, up {body.transform.up.y:F2}");
            }
            yield return TsuAge("20 s after the front", () => front + 21, 40f);
            bool exists = boat;
            listening = false;
            if (listen != null) StopCoroutine(listen);
            Info($"DATA tsunami throwing ride's boat: {mostUp:F1} m/s up, {mostSide:F1} m/s sideways, {mostOver:F2} m over the water at most");
            Info($"DATA tsunami ride's boat {heights.Line(normal)}");
            // Waves may flip boats: how it rode is data, that it is still there is the check.
            Info($"DATA tsunami ride: {worst:F2} m off the surface at most over {heights.Steps} steps, up {least:F2} at the least, afloat 10 s later {afloat}, front at {front:F1}");
            Check("tsunami the ride's boat is there 20 s after the front", exists, $"there {exists}, front at {front:F1}");
            const string rides = "tsunami the ride's boat rides within 1 m of how it floats";
            if (heights.Hidden) Skip(rides, "under something solid: " + heights.Line(normal));
            else Check(rides, heights.Low(normal), heights.Line(normal));
            Engine.StopAll();
            var flat = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && !ModSea.SurgeLive, 150f, flat);
            Check("tsunami the ride's tsunami ends", flat.Ok, FloodEvent.Debug());
            if (boat && PlayerAt(0).IsSeated == true)
            {
                boat.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Until(() => PlayerAt(0).IsSeated != true, 10f, new Outcome());
            }
            yield return Teleport(F23Street);
        }

        // Step 3: one from the console, ended with "Stop all" 5 s after the front reaches the shore.
        private IEnumerator TsuSecond()
        {
            yield return Wait(5f);
            yield return Teleport(F23Street);
            int begun = FloodEvent.Begun;
            var replies = new List<string>();
            ModConsole.Execute(this, Presser, $"tsunami city {TsuSeed}", (text, error) => replies.Add((error ? "ERROR " : "") + text));
            var started = new Outcome();
            yield return Until(() => FloodEvent.Begun > begun && TsuPlan != null, 10f, started);
            Check("tsustop the console's command begins one", started.Ok, string.Join(" | ", replies) + " " + FloodEvent.Debug());
            if (!started.Ok) yield break;
            yield return Wait(8f);
            var plan = TsuPlan;
            if (plan == null) { Check("tsustop still runs after 8 s", false, FloodEvent.Debug()); yield break; }
            yield return TsuAge("5 s after the shore", () => plan.Launch + plan.Shore + 5, 200f);
            var opened = new Outcome();
            yield return SummonOpen(null, opened);
            // The game's own seconds: it drops those of a frame over its longest step, so a busy PC takes longer by the clock.
            float t0 = Time.realtimeSinceStartup, game = Time.fixedTime;
            double level = ModSea.Level;
            KitProbe.Press(Presser, "Stop all");
            yield return Wait(0.5f);
            ModMenu.Close(Presser);
            var flat = new Outcome();
            yield return Until(() => Math.Abs(ModSea.Level - Sea.Flat) < 0.01 && !ModSea.SurgeLive, 45f, flat);
            Check("tsustop Stop all has the sea flat in 30 s", flat.Ok && Time.fixedTime - game <= 30f,
                  $"after {Time.fixedTime - game:F2} s of the game, {Time.realtimeSinceStartup - t0:F1} s by the clock (longest step {Time.maximumDeltaTime:F3} s), from level {level:F1}, now {ModSea.Level:F2}, surge {ModSea.SurgeLive}");
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 120f, over);
            Check("tsustop Stop all ends it", over.Ok, FloodEvent.Debug());
            var alive = new Outcome();
            yield return Until(() => Enumerable.Range(0, 2).All(i => Character(i) && !Character(i).IsDead()), 40f, alive);
            Check("tsustop everyone is alive or back", alive.Ok);
        }
    }
}
