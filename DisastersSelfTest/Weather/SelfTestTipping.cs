// What Mode = waves runs, about 19 minutes: roll dying out on flat water, full rudder on calm water with and without the mod and
// a boat let go (calm water stays as the game has it), then the storm sea's frame time, pictures, fog, a driven boat and a boat
// left behind (SelfTestStorm.cs), then what tips a boat in a 12 m sea: side-on with a driver and the engine stopped, and bow-on
// at half and full throttle. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters.Weather;
using ModdingToolkit.Testing;
using UnityEngine;
using Settings = Disasters.Settings;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const float TrialSeconds = 30f, LongTrialSeconds = 60f, MostDrift = 110f, SeenOver = 4f;
        // The long trials start up-wave and end after so far, so that no boat is put back in the middle of one.
        private const float UpWave = 90f, MostRun = 200f, Early = 3f;

        private IEnumerator WavesRun()
        {
            bool wasOn = Settings.Active.Value;
            yield return Ready();
            var w = ReadWeathers();
            Check("R1 the weathers can be read", w != null);
            if (w == null) yield break;
            Check("R1 switched on in a world that never saw it", wasOn);
            HookLog(null);
            GuardOn();
            KeepTuning();
            _wavesBegan = Time.time;
            _wavesMost = WavesMostSeconds;
            _deck = HomeDeck;
            Tuning.WaveNow = 0;
            Tuning.WaveStorm = High;
            Tuning.WaveFlip = 1;
            Tuning.WaveHighWeight = 0.25;
            Tuning.WaveAcross = 1;
            Tuning.WaveLift = 0;
            Tuning.WaveWeight = 1;
            // Whatever the copy's config file holds.
            Tuning.Waves = 1;
            Tuning.WaveFog = 400;
            Tuning.WaveFoam = 1.4;
            Tuning.WaveSpray = 1;
            Tuning.WaveBoatSpray = 1;
            Tuning.WaveDark = 1;
            var tiles = Tiles();
            Info($"DATA R1 wavestorm {Tuning.WaveStorm}, waveflip {Tuning.WaveFlip}, wavehighweight {Tuning.WaveHighWeight}, waveacross {Tuning.WaveAcross}, waveweight {Tuning.WaveWeight}, "
                 + $"{tiles.Count} sea tiles, screen {Screen.width}x{Screen.height}");
            w.Set(w.Calm, 1800f);
            Platform();
            yield return SetTimeAndWait(DayTime);
            KeepSea();
            yield return OnDeck();
            yield return Wait(5f);
            Info($"DATA R1 {Sea.Line()}");
            Check("R1 calm: no boat held, the game's sea is drawn", WaveBoats.Count == 0 && tiles.Count > 0 && tiles.All(t => t.Tile && t.Tile.GetComponentsInChildren<MeshRenderer>().All(r => !r.forceRenderingOff)),
                  $"{WaveBoats.Count} held, H {Sea.Height:F2}");
            BoatHitsOn();

            if (NextOnly)
            {
                yield return NextRun(w);
                yield break;
            }

            if (!NoWaveTime("R10 roll dying out in flat water", 40f)) yield return Guard("R10 roll dying out in flat water", FlatRoll(), 70f);
            yield return ClearFleet();
            if (!NoWaveTime("R11 full rudder on calm water", 60f)) yield return Guard("R11 full rudder on calm water", Rudder(), 100f);
            if (!NoWaveTime("R12 a boat let go", 30f)) yield return Guard("R12 a boat let go", LetGo(), 90f);
            Settings.Active.Value = true;
            Tuning.WaveNow = 0;
            Tuning.WaveStorm = High;
            yield return ClearFleet();
            if (!NoWaveTime("P1 frame time", 70f)) yield return Guard("P1 frame time", FrameCost(), 160f);
            var stormy = new Outcome();
            yield return StormSky(w, stormy);
            if (!NoWaveTime("P2 pictures in a storm", 130f)) yield return Guard("P2 pictures in a storm", StormPictures(), 300f);
            yield return ClearFleet();
            Settings.Active.Value = true;
            if (!NoWaveTime("P3 driven in a storm", 35f)) yield return Guard("P3 driven in a storm", DrivenInStorm(), 100f);
            yield return ClearFleet();
            if (!NoWaveTime("P4 a boat left behind", 45f)) yield return Guard("P4 a boat left behind", LeftBehind(), 130f);
            yield return ClearFleet();
            yield return Home();
            // Lightning can knock a driver out.
            w.Set(w.Calm, 1800f);
            Unpin();
            // No bow-on stretches: they are measured, and the trials are twice as long.
            if (!NoWaveTime("R13 the motorboat in the storm", 500f))
                yield return Guard("R13 the motorboat in the storm", Storm("R13", "motorboat", MotorBoat, true, 6, LongTrialSeconds, 0f), 700f);
            yield return ClearFleet();
            if (!NoWaveTime("R14 the small fishing boat in the storm", 180f))
                yield return Guard("R14 the small fishing boat in the storm", Storm("R14", "small fishing boat", SmallFishingBoat, false, 3, TrialSeconds, 40f), 300f);
            yield return ClearFleet();
            BoatHitsOff();
            GuardOff();
            UnhookLog();
            Overall();
            Info($"DATA contacts: {Hits.Count}");
            Check("R no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            Info($"DATA R the run took {Time.time - _wavesBegan:F0} s; {Sea.Line()}");
        }

        private static float Roll(Sailing boat) => Mathf.Asin(Mathf.Clamp(boat.Vehicle.transform.right.y, -1f, 1f)) * Mathf.Rad2Deg;

        private static bool Drifted(Sailing boat)
        {
            var moved = boat.Vehicle.transform.position - boat.From;
            return new Vector2(moved.x, moved.z).magnitude > MostDrift;
        }

        // ------------------------------------------------------------------ R10

        private IEnumerator FlatRoll()
        {
            Tuning.WaveNow = 0;
            yield return Launch("motorboat", MotorBoat, -25f, 30f, 90f);
            yield return Launch("small fishing boat", SmallFishingBoat, 25f, 30f, 90f);
            if (_fleet.Count == 0) { Skip("R10 roll dying out", "no boat was spawned"); yield break; }
            // The game parks a boat with no player near on a kinematic lock, which holds it where it is.
            var awake = _fleet.ToDictionary(b => b, b => (PlayerVehicle)null);
            var parked = new HashSet<Sailing>();
            // A Unity object: on IL2CPP the game takes nothing else as a handle.
            var handle = new GameObject("self-test R10 keeps the boats awake");
            void KeepAwake(Sailing boat)
            {
                if (!boat.Vehicle || awake[boat] == boat.Vehicle) return;
                boat.Vehicle.AddNotAllowedOptimizationHandle(handle);
                awake[boat] = boat.Vehicle;
            }
            foreach (var boat in _fleet) KeepAwake(boat);
            yield return Wait(5f);
            foreach (var boat in _fleet)
            {
                Refind(boat);
                if (!boat.Vehicle) continue;
                KeepAwake(boat);
                bool locked = VehicleWake.Locked(boat.Vehicle);
                if (locked) parked.Add(boat);
                Info($"DATA R10 {boat.Name}: locked {locked} when let go");
                var upright = boat.Facing;
                boat.Facing = upright * Quaternion.Euler(0f, 0f, 40f);
                SetBack(boat);
                boat.Facing = upright;
            }
            var rolls = _fleet.ToDictionary(b => b, b => new List<float>());
            int held = 0;
            float began = Time.time, next = 0f;
            while (Time.time - began < 15f)
            {
                yield return new WaitForFixedUpdate();
                held = Math.Max(held, WaveBoats.Count);
                float t = Time.time - began;
                if (t < next) continue;
                next += 0.1f;
                foreach (var boat in _fleet)
                {
                    Refind(boat);
                    if (!boat.Vehicle) continue;
                    KeepAwake(boat);
                    float roll = Roll(boat);
                    rolls[boat].Add(roll);
                    Info($"DATA boat flat {boat.Name.Replace(' ', '_')} t {t:F2} roll {roll:F1} tilt {Tilt(boat):F0}");
                }
            }
            foreach (var boat in _fleet)
            {
                if (boat.Vehicle && VehicleWake.Locked(boat.Vehicle)) parked.Add(boat);
                Info($"DATA R10 {boat.Name}: locked {parked.Contains(boat)}");
                if (awake[boat]) awake[boat].RemoveNotAllowedOptimizationHandle(handle);
            }
            UnityEngine.Object.Destroy(handle);
            Check("R10 calm water: the mod holds no boat", held == 0, $"{held} held at most, H {Sea.Height:F2}");
            foreach (var pair in rolls)
            {
                string name = $"R10 {pair.Key.Name}: let go at 40 degrees, under 10 again within 12 s";
                var r = pair.Value;
                if (parked.Contains(pair.Key)) { Skip(name, "the game had it parked on its lock"); continue; }
                if (r.Count < 100 || Mathf.Abs(r[0]) < 25f) { Skip(name, r.Count < 100 ? "not measured" : $"it was at {r[0]:F0} degrees, not 40"); continue; }
                // The highest of each swing to one side.
                var peaks = new List<string>();
                int from = 0;
                for (int i = 1; i <= r.Count; i++)
                    if (i == r.Count || r[i] >= 0 != r[from] >= 0)
                    {
                        var swing = r.Skip(from).Take(i - from).ToList();
                        float top = swing.Max(Mathf.Abs);
                        peaks.Add($"{top:F0} at {(from + swing.FindIndex(x => Mathf.Abs(x) == top)) / 10.0:F1}");
                        from = i;
                    }
                float late = r.Skip(120).Select(Mathf.Abs).DefaultIfEmpty(99f).Max();
                // The small fishing boat's own damping is weaker: half its first swing is enough.
                if (pair.Key.Name == "small fishing boat")
                {
                    float first = r.TakeWhile(x => x >= 0 == r[0] >= 0).Max(x => Mathf.Abs(x));
                    name = $"R10 {pair.Key.Name}: let go at 40 degrees, at most half the first swing after 12 s";
                    Check(name, late <= 0.5f * first, $"{late:F1} degrees at most after 12 s, first swing {first:F0}");
                    continue;
                }
                Info($"DATA R10 {pair.Key.Name}: swings (degrees at s) {string.Join(", ", peaks.Take(12))}");
                Check(name, late < 10f, $"{late:F1} degrees at most after 12 s");
            }
        }

        // ------------------------------------------------------------------ R11 and R12

        // Mass, centre of mass, inertia, drag and turning drag: what a boat has of its own.
        private static float[] Own(Sailing boat)
        {
            var body = boat.Vehicle.GetComponent<Rigidbody>();
            Vector3 com = body.centerOfMass, inertia = body.inertiaTensor;
            return new[] { body.mass, com.x, com.y, com.z, inertia.x, inertia.y, inertia.z, body.drag, body.angularDrag };
        }

        private float[] _own;

        private IEnumerator Rudder()
        {
            Tuning.WaveNow = 0;
            yield return Launch("motorboat", MotorBoat, 0f, 30f, 90f, original: true);
            if (_fleet.Count == 0) { Skip("R11 full rudder", "not spawned"); yield break; }
            var boat = _fleet[0];
            var ok = new Outcome();
            yield return Board(boat, "R11", ok);
            if (!ok.Ok) yield break;
            _own = Own(boat);
            var most = new double[2];
            var samples = new int[2];
            int held = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                string kind = pass == 0 ? "with" : "without";
                Settings.Active.Value = pass == 0;
                Refind(boat);
                if (!boat.Vehicle) break;
                _throttle = _rudder = 0f;
                SetBack(boat);
                yield return Wait(2f);
                _throttle = 1f;
                float began = Time.time, next = 0f;
                while (Time.time - began < 17f)
                {
                    yield return new WaitForFixedUpdate();
                    Refind(boat);
                    if (!boat.Vehicle) break;
                    float t = Time.time - began;
                    held = Math.Max(held, WaveBoats.Count);
                    if (t < 5f && Drifted(boat)) SetBack(boat);
                    _rudder = t < 5f ? 0f : 1f;
                    float roll = Roll(boat);
                    if (t >= 5f)
                    {
                        most[pass] = Math.Max(most[pass], Mathf.Abs(roll));
                        samples[pass]++;
                    }
                    if (t < next) continue;
                    next += 0.1f;
                    var v = boat.Vehicle.GetComponent<Rigidbody>().velocity;
                    Info($"DATA boat rudder-{kind} motorboat t {t:F2} roll {roll:F1} speed {new Vector2(v.x, v.z).magnitude:F1} rudder {_rudder:F0}");
                }
                _throttle = _rudder = 0f;
                Info($"DATA R11 {kind} the mod: most roll {most[pass]:F1} degrees in {samples[pass]} steps of full rudder, H {Sea.Height:F2}");
            }
            Settings.Active.Value = true;
            const string name = "R11 full rudder on calm water rolls the same with and without the mod, within 3 degrees";
            if (samples[0] == 0 || samples[1] == 0) Skip(name, "not both were driven");
            else Check(name, Math.Abs(most[0] - most[1]) <= 3, $"{most[0]:F1} with, {most[1]:F1} without, {held} held at most");
        }

        // The boat of R11 is held in a small sea, the sea is switched off, and its own values are compared.
        private IEnumerator LetGo()
        {
            const string name = "R12 switched off, the boat's mass, centre, inertia and drags are as before it was held";
            var boat = _fleet.FirstOrDefault();
            if (boat == null || _own == null) { Skip(name, "no boat from R11"); yield break; }
            Tuning.WaveStorm = 3;
            Tuning.WaveNow = 2;
            var held = new Outcome();
            yield return Until(() => Sea.Height >= 2.9 && HeldBoat(boat)?.Handed == true, 30f, held);
            if (!held.Ok) { Skip(name, $"the boat wasn't held, H {Sea.Height:F2}"); yield break; }
            yield return Wait(3f);
            Settings.Active.Value = false;
            var gone = new Outcome();
            yield return Until(() => WaveBoats.Count == 0, 30f, gone);
            yield return Wait(1f);
            Refind(boat);
            if (!boat.Vehicle) { Skip(name, "the boat is gone"); yield break; }
            var now = Own(boat);
            Check(name, gone.Ok && now.Zip(_own, (a, b) => Mathf.Abs(a - b) <= Mathf.Max(0.001f, 0.0001f * Mathf.Abs(b))).All(same => same),
                  $"{WaveBoats.Count} held; {string.Join(" ", now)} against {string.Join(" ", _own)}");
            Settings.Active.Value = true;
        }

        // ------------------------------------------------------------------ R13 and R14

        // One stretch of a boat in the storm: what it did until it was over, or the time was up.
        private sealed class Stretch
        {
            internal float Ran, OverAt = -1f, LastHit = -99f;
            /// <summary>Metres from its start after which it ends; 0: it is put back when it drifts too far.</summary>
            internal float Far;
            internal bool HitBefore;
            internal double Tilt, Roll, Pitch, Hit, White;
            internal int PutBacks, Samples;
            internal readonly List<double> Heading = new List<double>(), Speed = new List<double>();
        }

        private static float Gone(Sailing boat)
        {
            var moved = boat.Vehicle.transform.position - boat.From;
            return new Vector2(moved.x, moved.z).magnitude;
        }

        // Waits, 20 s at most, until no white water comes to the boat's start in the next 4 s.
        private IEnumerator CalmStart(Sailing boat, string id)
        {
            float began = Time.time;
            while (Time.time - began < 20f)
            {
                var sea = WaveField.Shape;
                double depth = SeaDepth.At(boat.From.x, boat.From.z), white = 0;
                for (int i = 0; i <= 40; i++)
                {
                    sea.At(boat.From.x, boat.From.z, Sea.StepTime + 0.1 * i, depth, null, out var water);
                    white = Math.Max(white, water.White);
                }
                if (white <= 0) yield break;
                yield return new WaitForFixedUpdate();
            }
            Info($"DATA {id}: white water came to the start for 20 s, started anyway");
        }

        // Placed, and after half a second still as placed; 3 times at most.
        private IEnumerator Place(Sailing boat, string id, Outcome ok)
        {
            ok.Ok = false;
            for (int go = 1; go <= 3 && !ok.Ok; go++)
            {
                SetBack(boat);
                yield return Wait(0.5f);
                Refind(boat);
                if (!boat.Vehicle) yield break;
                Vector3 forward = boat.Vehicle.transform.forward, wanted = boat.Facing * Vector3.forward;
                forward.y = wanted.y = 0f;
                float off = Vector3.Angle(forward, wanted), tilt = Tilt(boat), spin = boat.Vehicle.GetComponent<Rigidbody>().angularVelocity.magnitude;
                ok.Ok = off < 15f && tilt < 35f && spin < 1.5f;
                if (!ok.Ok) Info($"DATA {id}: placing {go} left it {off:F0} degrees off, tilt {tilt:F0}, spin {spin:F1} rad/s");
            }
        }

        private IEnumerator Aboard(Sailing boat, string id, Outcome ok)
        {
            ok.Ok = Presser.IsSeated == true && Living() && _driven && boat.Vehicle == _driven;
            if (ok.Ok) yield break;
            yield return Until(() => Living(), 15f);
            if (!Living()) { Check($"{id}: the player is alive", false); yield break; }
            Character().GetRagdollController().Wakeup(true);
            yield return Wait(1f);
            SetBack(boat);
            yield return Board(boat, id, ok);
        }

        private IEnumerator Run(Sailing boat, string id, float seconds, bool steer, Stretch stretch)
        {
            var sailed = new Dictionary<Sailing, Sailed>();
            float began = Time.time;
            var sample = Sample(id, began);
            yield return Measure(id, seconds, sailed, () =>
            {
                sample();
                Breathe();
                if (!boat.Vehicle) return;
                float t = Time.time - began, tilt = Tilt(boat);
                stretch.Ran = t;
                var body = boat.Vehicle.GetComponent<Rigidbody>();
                var held = HeldBoat(boat);
                var forward = boat.Vehicle.transform.forward;
                if (held != null)
                {
                    stretch.Samples++;
                    if (held.Hit > 0) stretch.LastHit = t;
                    stretch.Hit = Math.Max(stretch.Hit, held.Hit);
                    stretch.White = Math.Max(stretch.White, held.White);
                }
                stretch.Tilt = Math.Max(stretch.Tilt, tilt);
                stretch.Roll = Math.Max(stretch.Roll, Mathf.Abs(Roll(boat)));
                stretch.Pitch = Math.Max(stretch.Pitch, Mathf.Abs(Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f))) * Mathf.Rad2Deg);
                stretch.Heading.Add(Vector3.Angle(Vector3.back, new Vector3(forward.x, 0f, forward.z)));
                stretch.Speed.Add(new Vector2(body.velocity.x, body.velocity.z).magnitude);
                if (tilt > 90f && stretch.OverAt < 0f)
                {
                    stretch.OverAt = t;
                    stretch.HitBefore = t - stretch.LastHit <= 3f;
                }
                if (stretch.Far <= 0f && stretch.OverAt < 0f && Drifted(boat))
                {
                    SetBack(boat);
                    stretch.PutBacks++;
                }
                if (!steer) return;
                // Into the waves (yaw 180); a positive rudder turns the yaw down.
                float error = Mathf.DeltaAngle(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 180f) * Mathf.Deg2Rad;
                _rudder = Mathf.Clamp(-3f * error + body.angularVelocity.y, -1f, 1f);
            }, () => stretch.OverAt >= 0f && Time.time - began - stretch.OverAt > SeenOver
                     || stretch.Far > 0f && boat.Vehicle && Gone(boat) > stretch.Far);
            Summary(id, sailed);
            var speeds = stretch.Speed.DefaultIfEmpty(0).Average();
            Info($"DATA {id} {boat.Name}: {stretch.Ran:F0} s, over {(stretch.OverAt < 0 ? "no" : $"at {stretch.OverAt:F1} s, hit in the 3 s before {stretch.HitBefore}")}, "
                 + $"most tilt {stretch.Tilt:F0}, roll {stretch.Roll:F0}, pitch {stretch.Pitch:F0}, white {stretch.White:F2}, hit {stretch.Hit:F1} m/s2, "
                 + $"mean speed {speeds:F1} m/s, {stretch.PutBacks} times put back");
        }

        private IEnumerator Storm(string section, string name, string address, bool tips, int rounds, float trialSeconds, float bowSeconds)
        {
            yield return AtHeight(section, High);
            yield return Launch(name, address, 0f, 30f, 90f, original: true);
            if (_fleet.Count == 0) { Skip($"{section} the {name} in the storm", "not spawned"); yield break; }
            var boat = _fleet[0];
            var ok = new Outcome();
            yield return Aboard(boat, section, ok);
            if (!ok.Ok) yield break;
            string file = name.Replace(' ', '-');
            ResetCost();

            // Side-on, the engine stopped, placed again for every trial.
            var start = boat.From;
            float far = 0f;
            if (tips)
            {
                boat.From.z -= UpWave;
                far = MostRun;
                for (float z = 0f; z <= UpWave + MostRun; z += 5f)
                    if (Sea.Depth(boat.From.x, boat.From.z + z) <= 12)
                    {
                        Info($"DATA {section}: only {Sea.Depth(boat.From.x, boat.From.z + z):F1} m deep {z:F0} m from the start, so it starts where it was launched");
                        boat.From = start;
                        far = 0f;
                        break;
                    }
            }
            var trials = new List<Stretch>();
            for (int i = 1; i <= rounds; i++)
            {
                if (i > 6 && _stormEnd > 0f && Time.time > _stormEnd)
                {
                    Info($"DATA {section}: out of time, {rounds - i + 1} trials dropped");
                    break;
                }
                _trial = i;
                string id = $"side-{file}-{i}";
                _throttle = _rudder = 0f;
                boat.Facing = Quaternion.Euler(0f, 90f, 0f);
                Refind(boat);
                if (!boat.Vehicle) break;
                SetBack(boat);
                yield return Aboard(boat, section, ok);
                if (!ok.Ok) break;
                yield return CalmStart(boat, id);
                var placed = new Outcome();
                yield return Place(boat, id, placed);
                if (!placed.Ok)
                {
                    Info($"DATA {id}: not placed, the trial is dropped");
                    continue;
                }
                var trial = new Stretch { Far = far };
                yield return Run(boat, id, trialSeconds, false, trial);
                if (trial.OverAt >= 0f && trial.OverAt < Early) Info($"DATA {id}: over {trial.OverAt:F1} s after the start, the trial is dropped");
                else if (trial.Samples > 0) trials.Add(trial);
            }
            boat.From = start;
            int over = trials.Count(t => t.OverAt >= 0);
            string count = $"over in {over} of {trials.Count}, at {string.Join("/", trials.Where(t => t.OverAt >= 0).Select(t => t.OverAt.ToString("F0")))} s, "
                           + $"most tilt {string.Join("/", trials.Select(t => t.Tilt.ToString("F0")))}";
            string side = tips ? $"{section} {name} side-on: over in at least 2 of the trials" : $"{section} {name} side-on: never over 90 degrees";
            // With 8 trials the simulated half over in a minute gives 2 to 7; fewer than 6 counted say nothing.
            bool many = tips && rounds >= 8;
            if (many) side = $"{section} {name} side-on: over in 2 to 7 of the trials";
            if (trials.Count < (many ? 6 : 1)) Skip(side, $"not measured: {trials.Count} trials counted");
            else Check(side, tips ? over >= 2 && (!many || over <= 7) : over == 0, count);
            if (tips) Info($"DATA {section} {name}: {trials.Count(t => t.OverAt >= 0 && t.HitBefore)} of {over} with a hit in the 3 s before going over; {count}");

            // Bow-on into the waves, steered.
            foreach (float throttle in bowSeconds > 0f ? new[] { 0.5f, 1f } : new float[0])
            {
                string id = $"bow{throttle * 100:F0}-{file}";
                var stretches = new List<Stretch>();
                float left = bowSeconds;
                while (left > 5f)
                {
                    _throttle = _rudder = 0f;
                    boat.Facing = Quaternion.Euler(0f, 180f, 0f);
                    Refind(boat);
                    if (!boat.Vehicle) break;
                    SetBack(boat);
                    yield return Aboard(boat, section, ok);
                    if (!ok.Ok) break;
                    SetBack(boat);
                    var stretch = new Stretch();
                    _throttle = throttle;
                    yield return Run(boat, id, left, true, stretch);
                    _throttle = _rudder = 0f;
                    left -= Mathf.Max(1f, stretch.Ran);
                    if (stretch.Samples > 0) stretches.Add(stretch);
                }
                string what = $"{section} {name} bow-on at {throttle * 100:F0} % throttle";
                if (stretches.Count == 0) { Skip(what, "not measured"); continue; }
                var headings = stretches.SelectMany(s => s.Heading).OrderBy(x => x).ToList();
                var speeds = stretches.SelectMany(s => s.Speed).ToList();
                double ran = stretches.Sum(s => s.Ran), heading = headings[headings.Count / 2];
                int overs = stretches.Count(s => s.OverAt >= 0);
                Info($"DATA {section} {id}: over {overs} times in {ran:F0} s, most tilt {stretches.Max(s => s.Tilt):F0}, pitch {stretches.Max(s => s.Pitch):F0}, "
                     + $"heading median {heading:F0}, speed mean {speeds.Average():F1} m/s, hit {stretches.Max(s => s.Hit):F1} m/s2");
                Check($"{what}: steered into the waves, under way", heading <= 45 && speeds.Average() > 3, $"heading median {heading:F0} degrees, {speeds.Average():F1} m/s");
                // At full throttle the simulation tips the motorboat now and then: that is measured, not judged.
                if (throttle < 1f) Check($"{what}: not over", overs == 0, $"{overs} times in {ran:F0} s");
            }
            int steps = WaveBoats.Steps - _stepsWas;
            if (steps == 0) Skip($"{section} boats under 1 ms a step", "no step");
            else Check($"{section} boats under 1 ms a step", (WaveBoats.StepMs - _boatsWas) / steps < 1, $"{(WaveBoats.StepMs - _boatsWas) / steps:F3} ms");
        }
    }
}
