// Two tsunamis in split screen (Mode = round, part "tsunami", about 12 minutes): "One game run" of plan-tsunami-2 section 3
// with section 8's picture from the north coast. The first is summoned from the menu and runs to its end: the sea pulled
// back, the front on a player in a city street and on one on the southern shore, a boat, a car and a barrel, the hand-over,
// a drowning and everything put back. The second is summoned from the console and ended with "Stop all". Both are City ones
// with a fixed seed. The rules are B920 to B927 in DisastersTests; the pictures "tsunami-*" are for an Opus to look at.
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
        // From 188 to 202 degrees and under 50 m high: the middle of what a City one is.
        private const uint TsuSeed = 12;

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

        private static FloodRun TsuRun => FloodEvent.Run;
        private static TsunamiPlan TsuPlan => FloodEvent.Run?.Plan as TsunamiPlan;

        private IEnumerator TsuShot(string name, Vector3 eye, Vector3 look, Action pinned = null)
        {
            _tsuPicturing = true;
            yield return Pin(eye, look);
            yield return Wait(0.4f);
            Info($"DATA tsunami picture {name}: age {TsuRun?.Age ?? -1:F1}, level {ModSea.Level:F1}, eye {eye:F0} looks at {look:F0}");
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
            if (_tsuCar) _tsuCarFloated |= Wet.Floaters.Has(_tsuCar);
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

        private static long TsuOurs() => HwOurs();

        // The frames from the launch to the fall, those of the pictures aside.
        private IEnumerator TsuFrames()
        {
            long ours = TsuOurs();
            while (_tsuHear)
            {
                yield return null;
                long now = TsuOurs();
                var run = TsuRun;
                var plan = TsuPlan;
                if (run != null && plan != null && run.Age >= plan.Launch && run.Phase < FloodPhase.Fall && !_tsuPicturing)
                {
                    _tsuFrames.Add(Time.unscaledDeltaTime * 1000f);
                    _tsuOurs += (now - ours) * 1000.0 / Stopwatch.Frequency;
                }
                ours = now;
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
            var made = new List<Tracked>();
            var ears = ModPatches.Group(this, "tsunami ears", g => g.Patch(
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
                yield return TsuSecond();
                Check("tsunami no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                _tsuHear = false;
                _tsuPicturing = false;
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

        private IEnumerator TsuPlace(Vector3 street, Vector3 beach)
        {
            var two = Character(1);
            two.SetPlayerPositionAndRotation(beach + Vector3.up * 1.5f, two.GetPlayerRotation(), true);
            yield return Teleport(street);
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
            Info($"DATA tsunami places: street {F23Street:F0}, shore {beach:F0}, boat {deep:F0} ({ModSea.Depth(deep.x, deep.z):F1} m deep), north coast {north:F0}");
            var street = new Vector3(F23Street.x, Character().GetCenterFeetPosition().y, F23Street.z);
            var way = new Vector3(10f, 0f, 4f).normalized;
            Tracked car = null, driven = null, barrel = null, boat = null;
            string address = VehicleAddress(PlainCar);
            if (address == null) Skip("tsunami the car", "no car loaded to copy");
            else yield return F23Make("tsunami", address, street + way * 8f + Vector3.up * 0.3f, "car", t => car = t);
            yield return F23Make("tsunami", Barrel, street - way * 4f + Vector3.up * 0.3f, "barrel", t => barrel = t);
            yield return F23Make("tsunami", MotorBoat, deep, "motorboat", t => boat = t);
            if (address != null) yield return F23Make("tsunami", address, park + Vector3.up * 0.5f, "driver's car", t => driven = t);
            made.AddRange(new[] { car, driven, barrel, boat }.Where(t => t != null));
            yield return Wait(4f);
            _tsuCar = car?.Original ? car.Original.GetComponent<PlayerVehicle>() : null;
            _tsuBoat = boat?.Original ? boat.Original.GetComponent<PlayerVehicle>() : null;
            _tsuDriven = driven?.Original ? driven.Original.GetComponent<PlayerVehicle>() : null;
            if (_tsuDriven)
            {
                Character(1).SetPlayerPositionAndRotation(_tsuDriven.transform.position + Vector3.up * 3f + _tsuDriven.transform.right * 3f,
                                                          _tsuDriven.transform.rotation, true);
                yield return Wait(2f);
                _tsuDriven.GetActionEnterExitInteract().RequestEnter(LocalPc(1));
                var seated = new Outcome();
                yield return Until(() => PlayerAt(1).IsSeated == true, 10f, seated);
                Check("tsunami the second player sits in the car on the beach", seated.Ok);
                yield return Wait(2f);
            }
            Vector3 carAt = _tsuCar ? _tsuCar.transform.position : default, boatAt = _tsuBoat ? _tsuBoat.transform.position : default;
            _tsuBoatLast = boatAt;
            Info($"DATA tsunami boat at {boatAt:F1}, chunk loaded {Wet.Guard.Loaded(boatAt)}, sand {beach:F1}, driver's car at {(_tsuDriven ? _tsuDriven.transform.position : default):F1}");
            TsuBoatData("at the start");
            // The minute before, in the same places, for the frame time to be held against.
            var before = new List<float>();
            F23Cap(true);
            float began = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - began < 60f)
            {
                yield return null;
                before.Add(Time.unscaledDeltaTime * 1000f);
            }
            bool roofed = F4Roof();
            int lost = Wet.Guard.Lost;

            // Step 1: Start in F2.
            FloodEvent.TestSeed = TsuSeed;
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
            _tsuCarFloated = _tsuCarStalled = false;
            _tsuFrames.Clear();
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
            Info($"DATA tsunami seed {TsuSeed}: peak {plan.Peak:F1}, launch {plan.Launch:F0}, shore {plan.Shore:F0}, covered {plan.Covered:F0}; told {string.Join(" | ", F4Told)}");
            Check("tsunami the message is told", F4Told.Contains(TsunamiTexts.Warning), string.Join(" | ", F4Told));

            // Step 2: the sea goes back, and the front comes. Beach pictures from the sand, plane pictures looking south.
            var onSand = beach + Vector3.up * 3f;
            var seaward = new Vector3(beach.x, 7f, beach.z - 150f);
            var above = new Vector3(beach.x + 60f, 130f, beach.z + 180f);
            var south = new Vector3(beach.x, 10f, beach.z - 350f);
            var pictures = new (double Age, string Name, bool Plane)[]
                { (30, "beach-030", false), (55, "beach-055", false), (65, "beach-065", false), (65.5, "plane-065", true), (80, "plane-080", true) };
            foreach (var (age, name, high) in pictures)
            {
                yield return TsuAge(name, () => age, 90f);
                yield return TsuShot(name, high ? above : onSand, high ? south : seaward);
                if (age == 30)
                {
                    yield return TsuAge("age 41", () => 41, 30f);
                    Check("tsunami the sea is at -1.5 by age 41", _tsuDryAt <= 41, $"at {_tsuDryAt:F1} s, level {ModSea.Level:F2}");
                }
            }
            double meets = _tsuMapAt;
            if (_tsuBoat && Sea.Built != null)
            {
                double atBoat = plan.Launch + Sea.Built.Arrival(boatAt.x, boatAt.z);
                yield return TsuAge("the front at the boat", () => atBoat + 3, 120f);
                TsuBoatData("as the front has passed");
                if (_tsuBoat)
                {
                    var at = _tsuBoat.transform.position;
                    var from = at + new Vector3(18f, 0f, 16f);
                    from.y = Mathf.Max(at.y + 8f, (float)Math.Max(ModSea.Surface(from.x, from.z), ModSea.Surface(at.x, at.z)) + 6f);
                    yield return TsuShot("boat-front", from, at);
                }
            }
            if (roofed)
            {
                yield return TsuAge("the roof's picture", () => meets - 10, 180f);
                var from = _f4Roof + new Vector3(0f, 14f, 22f);
                Info($"DATA tsunami roof eye {from:F1}, inside something {Physics.CheckSphere(from, 1f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)}");
                yield return TsuShot("roof", from, new Vector3(_f4Roof.x, _f4Roof.y - 6f, _f4Roof.z - 90f));
            }
            else Skip("tsunami the roof's picture", "no roof over y 50 near the street");
            yield return TsuAge("the street's picture", () => meets - 2, 180f);
            var eye = new Vector3(F23Street.x, 46f, F23Street.z + 12f);
            var down = new Vector3(F23Street.x, 41f, F23Street.z - 40f);
            yield return TsuShot("street-before", eye, down, () => TsuTint("tsunami before the front the view is dry", false));
            yield return TsuAge("the street's second picture", () => meets + 3, 60f);
            yield return TsuShot("street-under", eye, down, () => TsuTint("tsunami under the front the game tints the view", true));
            yield return TsuAge("the afloat picture", () => meets + 8, 60f);
            if (Character() && !Character().IsDead())
            {
                var hip = Character().GetHipRigidbody().position;
                TsuBoatData("later");
                // Close by, over the storm's waves, with nothing between.
                var from = hip;
                foreach (var side in new[] { new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f), new Vector3(1f, 0f, -1f), new Vector3(-1f, 0f, -1f) })
                {
                    from = hip + side * 3f;
                    from.y = Mathf.Max(hip.y + 3f, (float)ModSea.Surface(from.x, from.z) + 2.5f);
                    if (!Physics.CheckSphere(from, 0.5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        && !Physics.Linecast(from, hip + Vector3.up, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) break;
                }
                Info($"DATA tsunami player 1 at y {hip.y:F1}, water {ModSea.LevelAt(hip.x, hip.z):F1}");
                yield return TsuShot("afloat", from, hip);
            }

            // The hand-over, with its picture over the sea from the north coast.
            yield return TsuAge("the hand-over", () => plan.Begins(FloodPhase.Streets) + 6, 200f);
            yield return TsuShot("north-handover", new Vector3(north.x, 70f, north.z - 40f), new Vector3(north.x, 40f, north.z + 500f));
            yield return TsuAge("High", () => plan.Begins(FloodPhase.High) + 1, 30f);
            foreach (var one in _tsuPlayers)
                Info($"DATA tsunami player {one.Index + 1}: knocked out x{one.Knockouts}, by the front at {one.KnockedAt:F1}, afloat at {one.AfloatAt:F1}, " +
                     $"swept {Flat(one.AtHigh - one.From):F0} m, largest step in the hand-over {one.HandOverStep:F2} m");
            var first = _tsuPlayers[0];
            Check("tsunami the front meets player 1 within 3 s of the map's time", Math.Abs(_tsuMetAt - _tsuMapAt) <= 3,
                  $"met at {_tsuMetAt:F1}, the map says {_tsuMapAt:F1}, at {_tsuSpot:F0}");
            Check("tsunami player 1 is knocked out once", first.Knockouts == 1 && !double.IsNaN(first.KnockedAt), $"{first.Knockouts} times, {first.KnockedAt:F1}");
            Check("tsunami player 1 is afloat within 5 s", first.AfloatAt - first.KnockedAt <= 5, $"{first.AfloatAt - first.KnockedAt:F1} s");
            Check("tsunami player 1 is swept 20 to 400 m", Flat(first.AtHigh - first.From) >= 20 && Flat(first.AtHigh - first.From) <= 400, $"{Flat(first.AtHigh - first.From):F0} m");
            Check("tsunami nobody jumps over 0.5 m at the hand-over", _tsuPlayers.All(p => p.HandOverStep <= 0.5),
                  string.Join(", ", _tsuPlayers.Select(p => $"{p.HandOverStep:F2}")));
            if (driven != null) Check("tsunami the driven car has a dead engine in the water", _tsuCarStalled,
                                      $"stalled {_tsuCarStalled}, car there {(bool)_tsuDriven} at {(_tsuDriven ? _tsuDriven.transform.position : default):F1}, seated {PlayerAt(1).IsSeated}");
            if (boat != null) Check("tsunami the boat stays within 3 m of the surface in deep water", _tsuBoat && _tsuBoatSeen > 100 && _tsuBoatOff <= 3,
                                $"{_tsuBoatOff:F2} m at most over {_tsuBoatSeen} steps, there {(bool)_tsuBoat}, last at {_tsuBoatLast:F1}");
            if (_tsuDriven && PlayerAt(1).IsSeated == true)
            {
                _tsuDriven.GetActionEnterExitInteract().RequestExit(LocalPc(1));
                yield return Until(() => PlayerAt(1).IsSeated != true, 10f, new Outcome());
            }
            // Things float only near a player, and the front has swept both far from the street.
            if (_tsuCar && Character() && !Character().IsDead())
            {
                var at = _tsuCar.transform.position;
                Character().SetPlayerPositionAndRotation(new Vector3(at.x + 6f, (float)ModSea.Level + 1f, at.z), Character().GetPlayerRotation(), true);
                yield return Until(() => _tsuCarFloated, 8f, new Outcome());
            }
            if (car != null) Check("tsunami the car floats", _tsuCarFloated, $"floated {_tsuCarFloated}, there {(bool)_tsuCar}");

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
            // What somebody stood by or looked at goes home with the clean-up, as after a flood.
            yield return Tidy("tsunami");
            yield return Wait(5f);
            if (_tsuCar) Check("tsunami the car is home", Vector3.Distance(_tsuCar.transform.position, carAt) <= 5f, $"{Vector3.Distance(_tsuCar.transform.position, carAt):F1} m off");
            if (_tsuBoat) Check("tsunami the boat is home", Vector3.Distance(_tsuBoat.transform.position, boatAt) <= 5f, $"{Vector3.Distance(_tsuBoat.transform.position, boatAt):F1} m off");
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

        // Step 3: a second one from the console, ended with "Stop all" 5 s after the front reaches the shore.
        private IEnumerator TsuSecond()
        {
            yield return Wait(5f);
            var beach = TsuSand();
            yield return TsuPlace(F23Street, beach);
            int begun = FloodEvent.Begun;
            var replies = new List<string>();
            ModConsole.Execute(this, Presser, $"tsunami city {TsuSeed}", (text, error) => replies.Add((error ? "ERROR " : "") + text));
            var started = new Outcome();
            yield return Until(() => FloodEvent.Begun > begun && TsuPlan != null, 10f, started);
            Check("tsunami the console's command begins one", started.Ok, string.Join(" | ", replies) + " " + FloodEvent.Debug());
            if (!started.Ok) yield break;
            yield return Wait(8f);
            var plan = TsuPlan;
            if (plan == null) { Check("tsunami still runs after 8 s", false, FloodEvent.Debug()); yield break; }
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
            Check("tsunami Stop all has the sea flat in 30 s", flat.Ok && Time.fixedTime - game <= 30f,
                  $"after {Time.fixedTime - game:F2} s of the game, {Time.realtimeSinceStartup - t0:F1} s by the clock (longest step {Time.maximumDeltaTime:F3} s), from level {level:F1}, now {ModSea.Level:F2}, surge {ModSea.SurgeLive}");
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 120f, over);
            Check("tsunami Stop all ends it", over.Ok, FloodEvent.Debug());
            var alive = new Outcome();
            yield return Until(() => Enumerable.Range(0, 2).All(i => Character(i) && !Character(i).IsDead()), 40f, alive);
            Check("tsunami everyone is alive or back", alive.Ok);
        }
    }
}
