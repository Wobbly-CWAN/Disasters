// Mode = flood5: the game run of the flood's slice 5, floating things and cars, in one city flood of about fifteen minutes.
// Parts A to F of the plan and its log check, all of section H. "DATA H" lines carry the numbers. Test copies only.
// Part T (SelfTestFlood5Lost.cs) is at the top of the first flood.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;
using Wet = Disasters.Water;
using Sky = Disasters.Storm;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const uint F5Seed = 123;
        private const int F5Cars = 12;

        private Action _f5Restore;
        private PatchGroup _f5Hands;
        private static bool _f5Press;
        private readonly List<Tracked> _f5Made = new List<Tracked>();
        private readonly List<(Wet.Debris.Piece Piece, float At, bool Seen, bool Dry)> _f5Came = new List<(Wet.Debris.Piece, float, bool, bool)>();
        private Action<Wet.Debris.Piece> _f5Hear;
        private bool _f5Watching, _f5Quiet;
        // Since when the water has stood at its high level: from then on only the waves move it.
        private float _f5High, _f5Road;
        // Each car's drawn lean (rad) and wait, and its greatest tilt while in the water; speeds by thing.
        private readonly Dictionary<Rigidbody, (double Lean, double Wait, float Most)> _f5Leans = new Dictionary<Rigidbody, (double, double, float)>();
        private readonly Dictionary<string, float> _f5CarSpeeds = new Dictionary<string, float>();
        private readonly Dictionary<string, (float Speed, double Uy)> _f5Full = new Dictionary<string, (float, double)>();
        private bool _f5AtFull;
        private Rigidbody _f5Driven;
        // The flood's seed, chosen by the cars' draws; each car's own centre of mass at the start; those that went over to the end.
        private uint _f5Dice = F5Seed;
        private readonly Dictionary<Tracked, Vector3> _f5Com = new Dictionary<Tracked, Vector3>();
        private readonly HashSet<Tracked> _f5Went = new HashSet<Tracked>();
        // The tracks of pieces that went back to the pool: a reused one starts anew.
        private readonly List<F5Track> _f5Done = new List<F5Track>();

        // What one floating debris piece did over the samples.
        private sealed class F5Track
        {
            internal float Born, Seen;
            internal readonly List<double> LateHeight = new List<double>(), LateSea = new List<double>();
            internal Vector3 First, Last;
            internal float Far, Fastest;
            internal int Walls, Samples;
            internal readonly List<double> Height = new List<double>(), Sea = new List<double>();
        }

        private readonly Dictionary<Wet.Debris.Piece, F5Track> _f5Tracks = new Dictionary<Wet.Debris.Piece, F5Track>();

        private void RestoreFlood5()
        {
            if (_f5Restore == null) return;
            var back = _f5Restore;
            _f5Restore = null;
            _f5Watching = false;
            _f5Press = false;
            Wet.Debris.Show(true);
            if (_f5Hear != null) Wet.Debris.Appeared -= _f5Hear;
            FloodEvent.Stop(FloodStop.Asked);
            if (Wet.HighWater.On) Wet.HighWater.End(true);
            back();
            _f5Hands?.Harmony.UnpatchSelf();
            _f5Hands = null;
            _f4Ears?.Harmony.UnpatchSelf();
            _f4Ears = null;
            F23Cap(false);
            _skyBack?.Invoke();
            _skyBack = null;
            CleanSpawned();
        }

        // The grab buttons held down, as the game's own input would have them.
        private static void F5Hands(ref bool bLeftArmGrab, ref bool bRightArmGrab)
        {
            if (!_f5Press) return;
            bLeftArmGrab = true;
            bRightArmGrab = true;
        }

        // The settings, the weather and the log hooks of a flood5 run; RestoreFlood5 takes them back.
        private IEnumerator F5Setup()
        {
            yield return Wait(5f);
            Settings.Active.Value = true;
            _activated = true;
            bool floods = Settings.Floods.Value;
            var size = Settings.FloodSize.Value;
            var floating = Settings.Floating.Value;
            float length = Settings.FloodLength.Value, warning = (float)Disasters.Tuning.Warning;
            int swim = Settings.FloodSwim.Value;
            double tier = Disasters.Tuning.FloatTier;
            _f5Restore = () =>
            {
                Settings.Floods.Value = floods;
                Settings.FloodSize.Value = size;
                Settings.Floating.Value = floating;
                Settings.FloodLength.Value = length;
                Settings.FloodSwim.Value = swim;
                Disasters.Tuning.Warning = warning;
                Disasters.Tuning.FloatTier = tier;
                Sky.Off = true;
            };
            Settings.Floods.Value = true;
            Settings.Floating.Value = FloatingThings.Normal;
            Settings.FloodLength.Value = 0.5f;
            // Nobody tires but in C.
            Settings.FloodSwim.Value = 0;
            Disasters.Tuning.Warning = 1;
            Sky.Off = false;
            yield return SetTimeAndWait(DayTime);
            var sky = ReadWeathers();
            if (sky != null) sky.Set(sky.Calm, 3000f);
            HookLog(null);
        }

        private IEnumerator Flood5()
        {
            yield return F5Setup();
            _f23Dice = new HashSet<string> { "CandyCane(Clone)" };
            _f23Made.Clear();
            _f23Car = _f23Bag = _f23Barrel = _f23Parked = _f23Stray = null;
            _f5Hands = ModPatches.Group(this, "flood5 hands " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerCharacterMovement), "SimulateButtons", typeof(bool), typeof(bool), typeof(bool), typeof(bool)),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(F5Hands))));
            _f4Ears = ModPatches.Group(this, "flood5 ears " + (++_groups), g => g.Patch(
                typeof(ModNotify).GetMethods().First(m => m.Name == "Show"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(F4Ears))));
            Check("H the headlines can be heard", _f4Ears.Active, _f4Ears.Error);
            F4Told.Clear();
            _f5Hear = F5Appeared;
            Wet.Debris.Appeared += _f5Hear;
            if (SkipSection("H floating") is string why) { Skip("H floating", why); yield break; }
            // At most 23 minutes in the world, with the moments before the section.
            yield return Guard("H floating", F5Run(), 1350f);
            Unpin();
            F23Cap(false);
            CheckShaders("H");
            Check("H no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? "");
        }

        private void F5Appeared(Wet.Debris.Piece piece)
        {
            var at = piece.Float.Body.position;
            bool seen = false;
            foreach (var view in ModCameras.All)
            {
                if (!view.IsValid || !view.Camera) continue;
                var p = view.Camera.WorldToViewportPoint(at);
                if (p.z > 0 && p.x > 0 && p.x < 1 && p.y > 0 && p.y < 1
                    && !Physics.Linecast(view.Camera.transform.position, at, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) seen = true;
            }
            bool dry = ModSea.Dry?.Invoke(at) == true
                       || Physics.Raycast(at + Vector3.up, Vector3.up, 30f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
            _f5Came.Add((piece, Time.realtimeSinceStartup, seen, dry));
            if (_f5Tracks.TryGetValue(piece, out var old))
            {
                _f5Done.Add(old);
                _f5Tracks.Remove(piece);
            }
        }

        private static string F5N(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        private static float F5Tilt(Wet.Buoyant b)
        {
            var up = new Vector3((float)b.F.Up.X, (float)b.F.Up.Y, (float)b.F.Up.Z);
            return Vector3.Angle(b.Body.rotation * up, Vector3.up);
        }

        // Every half second: a line for each floating body, and what the debris did.
        private IEnumerator F5Watch()
        {
            _f5Watching = true;
            while (_f5Watching)
            {
                // Not while frames are timed: our lines would count against the run with things floating.
                if (_f5Quiet) { yield return Wait(0.5f); continue; }
                foreach (var b in Wet.Floaters.All)
                {
                    F5Line(b);
                    F5Car(b);
                    F5Fast(b);
                }
                foreach (var piece in Wet.Debris.All)
                {
                    if (!piece.Root || !piece.Root.activeSelf) continue;
                    F5Line(piece.Float);
                    F5Fast(piece.Float);
                    var at = piece.Float.Body.position;
                    if (!_f5Tracks.TryGetValue(piece, out var track))
                        _f5Tracks[piece] = track = new F5Track { Born = Time.realtimeSinceStartup, First = at, Last = at };
                    else if ((at - track.Last).magnitude < 5f
                             && Physics.Linecast(track.Last, at, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) track.Walls++;
                    track.Last = at;
                    var flat = at - track.First;
                    flat.y = 0f;
                    if (Time.realtimeSinceStartup - track.Born <= 61f) track.Far = Mathf.Max(track.Far, flat.magnitude);
                    if (piece.Float.Share > 0 && !piece.Resting)
                    {
                        track.Fastest = Mathf.Max(track.Fastest, piece.Float.Body.velocity.magnitude);
                        track.Height.Add(at.y);
                        track.Sea.Add(ModSea.Surface(at.x, at.z));
                        if (_f5High > 0f)
                        {
                            track.LateHeight.Add(at.y);
                            track.LateSea.Add(track.Sea[track.Sea.Count - 1]);
                        }
                    }
                    track.Samples++;
                    track.Seen = Time.realtimeSinceStartup;
                }
                yield return Wait(0.5f);
            }
        }

        private void F5Car(Wet.Buoyant b)
        {
            if (b.Ride == null || !b.Body) return;
            if (!_f5Leans.TryGetValue(b.Body, out var seen)) seen = default;
            _f5Leans[b.Body] = (b.F.Lean, b.F.LeanWait, b.Share > 0.1 ? Mathf.Max(seen.Most, F5Tilt(b)) : seen.Most);
            if (_f5High <= 0f || b.Share <= 0) return;
            string key = $"{b.Name}#{b.Id}";
            _f5CarSpeeds.TryGetValue(key, out float fast);
            _f5CarSpeeds[key] = Mathf.Max(fast, b.Body.velocity.magnitude);
        }

        // At full height: each thing's top speed, and how fast the water itself rose or fell there then.
        private void F5Fast(Wet.Buoyant b)
        {
            if (!_f5AtFull || !b.Body || b.Share <= 0) return;
            string key = $"{b.Name}#{b.Id}";
            float speed = b.Body.velocity.magnitude;
            if (_f5Full.TryGetValue(key, out var seen) && seen.Speed >= speed) return;
            var at = b.Body.position;
            _f5Full[key] = (speed, ModSea.Meet(at.x, at.y, at.z, b.Body.velocity.z).Uy);
        }

        private void F5Line(Wet.Buoyant b)
        {
            if (!b.Body) return;
            var at = b.Body.position;
            Info($"DATA H b {Time.realtimeSinceStartup:F1} {b.Name}#{b.Id} at {F5N(at.x)} {F5N(at.z)} y {F5N(at.y)} share {F5N(b.Share)} tilt {F5Tilt(b):F0} "
                 + $"speed {F5N(b.Body.velocity.magnitude)} chunk {(Wet.Guard.Loaded(at) ? 1 : 0)}{(b.Body.isKinematic ? " kinematic" : "")}"
                 + (b.Ride == null ? "" : $" car depth {F5N(ModSea.Depth(at.x, at.z))} surface {F5N(ModSea.Surface(at.x, at.z))}"));
        }

        private static double F5Correlation(List<double> a, List<double> b)
        {
            double ma = a.Average(), mb = b.Average(), ab = 0, aa = 0, bb = 0;
            for (int i = 0; i < a.Count; i++)
            {
                ab += (a[i] - ma) * (b[i] - mb);
                aa += (a[i] - ma) * (a[i] - ma);
                bb += (b[i] - mb) * (b[i] - mb);
            }
            return aa <= 0 || bb <= 0 ? 0 : ab / Math.Sqrt(aa * bb);
        }

        private IEnumerator F5Shot(string name, Vector3 eye, Vector3 look)
        {
            yield return Pin(eye, look);
            yield return Wait(1f);
            Info($"DATA H picture {name}: eye {eye:F1} looks at {look:F1}, level {ModSea.Level:F1}");
            yield return Shot("H-" + name);
            Unpin();
        }

        // The street with its shop fronts and roofs, from over the water.
        private IEnumerator F5SizeShot(string name) =>
            F5Shot(name, new Vector3(-283.6f, (float)ModSea.Level + 6f, -212.5f), new Vector3(-263.6f, (float)ModSea.Level, -204.5f));

        private IEnumerator F5StreetShot(string name) =>
            F5Shot(name, new Vector3(-283.6f, 45f, -212.5f), new Vector3(-263.6f, 40.5f, -204.5f));

        // The street camera's picture of the debris; with under 3 of them in view, one of the piece with the most others near.
        private IEnumerator F5DebrisShot(string name)
        {
            Vector3 eye = new Vector3(-283.6f, 45f, -212.5f), look = new Vector3(-263.6f, 40.5f, -204.5f);
            yield return Pin(eye, look);
            yield return Wait(1f);
            var pieces = Wet.Debris.All.Where(p => p.Root && p.Root.activeSelf).Select(p => p.Root.transform.position).ToList();
            var view = Camera.main;
            int seen = !view ? 0 : pieces.Count(at =>
            {
                var p = view.WorldToViewportPoint(at);
                return p.z > 0 && p.x > 0 && p.x < 1 && p.y > 0 && p.y < 1
                       && !Physics.Linecast(view.transform.position, at, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
            });
            Info($"DATA H picture {name}: {seen} of {pieces.Count} debris in view of the street camera");
            Unpin();
            if (seen < 3 && pieces.Count > 0)
            {
                look = pieces.OrderByDescending(at => pieces.Count(o => (o - at).magnitude <= 15f)).First();
                eye = look + new Vector3(-9.6f, 7f, -7.2f);
                Info($"DATA H picture {name}: {pieces.Count(o => (o - look).magnitude <= 15f) - 1} others within 15 m of the one looked at");
            }
            yield return F5Shot(name, eye, look);
        }

        // Close by a thing, from the side and a little above.
        private IEnumerator F5CloseShot(string name, Vector3 of, float far)
        {
            var eye = of + new Vector3(far * 0.8f, far * 0.55f, far * 0.6f);
            yield return F5Shot(name, eye, of);
        }

        private void F5Stand(Vector3 at, Quaternion? turn = null)
        {
            var character = Character();
            character.SetPlayerPositionAndRotation(at, turn ?? character.GetPlayerRotation(), true);
        }

        private IEnumerator F5Level(double level, float limit)
        {
            var done = new Outcome();
            yield return Until(() => FloodEvent.Run == null || ModSea.Level >= level, limit, done);
            Info($"DATA H level {ModSea.Level:F2} after {done.Seconds:F1} s (wanted {level:F1}), {FloodEvent.Debug()}");
        }

        // A wait with its limit, and what was last seen whether or not it held.
        private IEnumerator F5Wait(string what, Func<bool> cond, float limit, Func<string> last, Outcome result = null)
        {
            var done = result ?? new Outcome();
            yield return Until(cond, limit, done);
            string seen;
            try { seen = last(); }
            catch (Exception e) { seen = e.GetType().Name; }
            Info($"DATA H wait {what}: {(done.Ok ? "ok" : "TIMED OUT")} after {done.Seconds:F1} s of {limit:F0}, {seen}");
        }

        // A step that reads only: its fault must not take the rest of the run with it.
        private void F5Try(string what, Action step)
        {
            try { step(); }
            catch (Exception e) { Check($"H {what}: runs without exceptions", false, e.ToString()); }
        }

        private IEnumerator F5Run()
        {
            float began = Time.realtimeSinceStartup;
            void Stamp(string what) => Info($"DATA H {what} at {Time.realtimeSinceStartup - began:F0} s ({DateTime.Now:HH:mm:ss}), level {ModSea.Level:F2}, "
                                            + $"tier {Wet.Floaters.Tier}, debris {Wet.Debris.Count}, floating {Wet.Floaters.Count}, cars {Wet.Floaters.CarCount}");
            yield return Teleport(F23Street);
            // The road's surface: the terrain lies over a metre under it here.
            float ground = Physics.Raycast(F23Street + Vector3.up * 5f, Vector3.down, out var road, 20f, Disasters.Ground.Solid,
                                           QueryTriggerInteraction.Ignore) ? road.point.y : F23Street.y;
            _f5Road = ground;
            Info($"DATA H street road {ground:F2}");

            // Twelve parked cars in the street, one of them the player's own.
            string address = VehicleAddress(PlainCar);
            var way = new Vector3(10f, 0f, 4f).normalized;
            var side = new Vector3(-4f, 0f, 10f).normalized;
            var cars = new List<Tracked>();
            var wanted = new Dictionary<Tracked, Vector3>();
            _f5Com.Clear();
            _f5Went.Clear();
            if (address == null) Skip("H cars", "no plain car loaded to copy");
            else
                for (int i = 0; i < F5Cars; i++)
                {
                    var at = F23Street + way * ((i / 2 - 2.5f) * 8f) + side * (i % 2 == 0 ? 3f : -3f);
                    at.y = ground + 0.6f;
                    // A pickup's box just over the road: in something, further along the street.
                    var half = new Vector3(1.6f, 1f, 3.1f);
                    for (int tries = 0; tries <= 4; tries++)
                    {
                        var inside = Physics.OverlapBox(new Vector3(at.x, ground + 0.3f + half.y, at.z), half, Quaternion.identity, ~0,
                                                        QueryTriggerInteraction.Ignore);
                        if (inside.Length == 0) break;
                        Info($"DATA H car {i}: place {at:F1} is taken by {string.Join(", ", inside.Take(4).Select(c => c.name))}");
                        if (tries < 4) at += way * 2f;
                    }
                    int before = _f5Made.Count;
                    yield return Spawn(address, at, _f5Made, "flood car " + i, false);
                    if (_f5Made.Count > before)
                    {
                        cars.Add(_f5Made[_f5Made.Count - 1]);
                        wanted[_f5Made[_f5Made.Count - 1]] = at;
                    }
                }
            if (cars.Count > 0) LocalPc(0).GetPlayerControllerEmployment().SetPersonalVehicle(cars[0].Original.GetComponent<PlayerVehicle>());
            yield return Settle(_f5Made);
            foreach (var t in _f5Made.Where(t => t.Now))
                Info($"DATA H car made {t.Name}: at {t.Now.transform.position:F1}, tilt {Vector3.Angle(t.Now.transform.up, Vector3.up):F0}");
            var own = cars.Count > 0 ? cars[0] : null;
            var made = new HashSet<GameObject>(_f5Made.Where(t => t.Now).Select(t => t.Now));
            var badly = cars.Where(t => t.Now && (new Vector2(t.Now.transform.position.x - wanted[t].x, t.Now.transform.position.z - wanted[t].z).magnitude >= 0.3f
                                                  || Vector3.Angle(t.Now.transform.up, Vector3.up) >= 3f)).Select(t => t.Name).ToList();
            if (cars.Count == 0) Skip("H every car stands where it was put", "no car");
            else Check("H every car stands where it was put", badly.Count == 0, string.Join(", ", badly));
            foreach (var t in cars.Where(t => t.Now)) _f5Com[t] = t.Now.GetComponent<Rigidbody>().centerOfMass;
            _f5Dice = F5Draws(cars);
            var census = F23Census();
            var parked = _f5Made.Where(t => t.Now).ToDictionary(t => t, t => t.Now.transform.position);
            Info($"DATA H {cars.Count} cars made, {census.Count} things counted");
            if (!F4Roof()) { Check("H a roof over y 50 near the street", false, "none within 80 m"); yield break; }
            Info($"DATA H roof {Vector3.Distance(_f4Roof, F23Street):F0} m from the street, at y {_f4Roof.y:F1}");
            Check("H the player's roof is over y 52, over a medium flood", _f4Roof.y > 52f, $"{_f4Roof.y:F1}");
            F5Stand(_f4Roof + Vector3.up * 0.5f);
            yield return Wait(2f);

            // The flood.
            Settings.FloodSize.Value = FloodSize.Medium;
            bool asked = FloodEvent.Summon(Presser, _f5Dice, FloodSize.Medium, 1);
            yield return F5Wait("flood begins", () => FloodEvent.Run != null || !FloodEvent.Live, 5f, () => FloodEvent.Debug());
            var run = FloodEvent.Run;
            Check("H the flood starts", asked && run != null, FloodEvent.LastRefusal ?? "");
            if (run == null) yield break;
            Stamp("summoned");
            var p = run.Plan;
            Info("DATA H phases begin " + string.Join(", ", new[] { FloodPhase.Climb, FloodPhase.Streets, FloodPhase.High, FloodPhase.Fall, FloodPhase.After }
                .Select(x => $"{x} {p.Begins(x):F0} s")) + $", peak {p.Peak:F1}");
            Check("H the phase times are the new ones at length 0.5", Math.Abs(p.Begins(FloodPhase.Streets) - 141) <= 1
                  && p.Begins(FloodPhase.After) >= 480 && p.Begins(FloodPhase.After) <= 540,
                  $"streets at {p.Begins(FloodPhase.Streets):F0} s, over at {p.Begins(FloodPhase.After):F0} s");
            yield return F5Wait("climb", () => run.Phase >= FloodPhase.Climb, 70f, () => FloodEvent.Debug());
            run.TestFast = 20;
            yield return F5Wait("streets", () => run.Phase >= FloodPhase.Streets, 30f, () => FloodEvent.Debug());
            run.TestFast = 5;
            StartCoroutine(F5Watch());
            StartCoroutine(F5Topple(cars));
            yield return F5Level(ground + 0.5, 30f);
            float wet = Time.realtimeSinceStartup;
            Stamp("A water on the street");

            // A, B: debris comes and moves. The water rises slowly to 1 m, then on to 2.5 m and stands.
            run.TestFast = 1;
            yield return F5Level(ground + 1.0, 30f);
            yield return F5Wait("4 debris", () => Wet.Debris.Count >= 4, 15f, () => $"{Wet.Debris.Count} out, tier {Wet.Floaters.Tier}");
            yield return F5DebrisShot("1-debris-1m");
            // The small flood's street.
            run.TestFast = 5;
            Disasters.Tuning.FloatTier = 3;
            yield return F5Level(ground + 1.6, 40f);
            run.TestFast = 0;
            yield return Wait(10f);
            F5Try("D afloat at 1.6 m", () => F5Afloat("H D at 1.6 m 9 of 12 cars afloat", cars, parked));
            run.TestFast = 5;
            yield return F5Level(ground + 2.5, 40f);
            run.TestFast = 0;
            float high = _f5High = Time.realtimeSinceStartup;
            Stamp("D water at 2.5 m");
            yield return Wait(Mathf.Max(0f, 14f - (Time.realtimeSinceStartup - high)));
            F5Try("D afloat", () => F5Afloat("H D at 2.5 m at least 9 of 12 cars afloat", cars, parked));
            yield return F5StreetShot("2-street-2.5m");
            var leaning = Wet.Floaters.All.Where(b => b.Ride != null).OrderByDescending(F5Tilt).FirstOrDefault();
            if (leaning != null) yield return F5CloseShot("3-cars", leaning.Body.position, 8f);
            else Skip("H picture 3", "no car floats");
            var plank = Wet.Debris.All.Where(p => p.Kind.Name == "plank" && p.Root)
                .OrderBy(p => (p.Root.transform.position - _f4Roof).sqrMagnitude).FirstOrDefault();
            if (plank != null) yield return F5CloseShot("6-plank", plank.Root.transform.position, 2.2f);
            else
            {
                plank = Wet.Debris.Put("plank", new Vector3(F23Street.x - 3f, (float)ModSea.Level, F23Street.z + 3f));
                Info($"DATA H picture 6: no plank out, one put in the street: {plank != null}");
                yield return Wait(3f);
                if (plank != null) yield return F5CloseShot("6-plank", plank.Root.transform.position, 2.2f);
                else Skip("H picture 6", "no plank model");
            }
            yield return Wait(Mathf.Max(0f, 90f - (Time.realtimeSinceStartup - wet)));
            F5Try("A and B", () => F5Debris(wet));

            // C: hold on, and climb on.
            Stamp("C");
            yield return Guard("H C hold", F5Hold(), 200f);
            _f5Press = false;
            Unpin();
            yield return Guard("H C climb", F5Climb(), 100f);
            Unpin();
            F5Stand(_f4Roof + Vector3.up * 0.5f);
            Settings.FloodSwim.Value = 0;

            // D: the manned car, then the leans at their end.
            Stamp("D manned");
            yield return Guard("H D manned", F5Manned(cars), 45f);
            F5Stand(_f4Roof + Vector3.up * 0.5f);
            yield return Wait(Mathf.Max(0f, 105f - (Time.realtimeSinceStartup - high)));
            F5Try("D end", () => F5End(cars));
            var afloatOver = cars.Where(t => t.Now).Select(t => t.Now.GetComponent<Rigidbody>())
                .Select(body => Wet.Floaters.All.FirstOrDefault(x => x.Ride != null && x.Body == body))
                .Where(b => b != null && b.Share > 0.1 && Math.Abs(b.F.Lean) > Wet.FloatRules.Over).OrderByDescending(F5Tilt).FirstOrDefault();
            if (afloatOver != null) yield return F5CloseShot("8-toppled-afloat", afloatOver.Body.position, 8f);
            else Skip("H picture 8 afloat", "no car chosen to go over is afloat");

            // The sizes' pictures: a small flood's top, then this medium one's.
            run.TestFast = 5;
            yield return F5Level(43.9, 40f);
            run.TestFast = 0;
            yield return F5SizeShot("9-small-43.9");

            // E: the cost, at High.
            run.TestFast = 5;
            yield return F5Wait("high", () => run.Phase >= FloodPhase.High, 60f, () => FloodEvent.Debug());
            run.TestFast = 0;
            yield return F5SizeShot("10-medium-top");
            // The speeds at full height, before the frames are timed.
            _f5AtFull = true;
            yield return Wait(8f);
            _f5AtFull = false;
            foreach (var one in _f5Full.OrderByDescending(p => p.Value.Speed))
                Info($"DATA H full height fastest {one.Key}: {F5N(one.Value.Speed)} m/s, the water's own there {F5N(one.Value.Uy)} m/s up");
            Stamp("E");
            _f5Quiet = true;
            yield return Guard("H E cost", F5Cost(), 180f);
            _f5Quiet = false;
            F23Cap(false);
            Settings.Floating.Value = FloatingThings.Normal;
            Wet.Debris.Show(true);
            Stamp("E done");

            // T: cars in deep water, at the top.
            Stamp("T");
            yield return Guard("H T lost cars", F5Lost(), 300f);
            Unpin();
            Stamp("T done");

            // F: falls and ends.
            Disasters.Tuning.FloatTier = -1;
            run.TestFast = 5;
            _f5High = 0f;
            yield return F5Wait("falling", () => FloodEvent.Run == null || run.Phase >= FloodPhase.Fall && ModSea.Level <= ground + 0.7, 90f,
                                () => FloodEvent.Debug());
            run.TestFast = 0;
            Stamp("F water nearly gone");
            yield return F5StreetShot("7-leaving");
            run.TestFast = 1;
            yield return F5Wait("under the street", () => ModSea.Level <= ground - 0.3, 40f, () => $"level {ModSea.Level:F2}");
            run.TestFast = 0;
            float gone = Time.realtimeSinceStartup;
            yield return Wait(8f);
            Stamp("F rest");
            foreach (var t in cars.Where(t => t.Now))
                Info($"DATA H F lies {t.Name}: at {t.Now.transform.position:F1}, tilt {Vector3.Angle(t.Now.transform.up, Vector3.up):F0}");
            var lying = Wet.Debris.All.Where(p => p.Root).ToList();
            int resting = lying.Count(p => p.Resting), askew = lying.Count(p => F5Tilt(p.Float) > 5f);
            if (lying.Count == 0) Skip("H F over half of the things rest on the street", "no debris is out");
            else
                Check("H F over half of the things rest on the street", resting > lying.Count / 2,
                      $"{resting} of {lying.Count} at rest, {askew} tilted over 5 degrees: {string.Join(" ", lying.Select(p => F5Tilt(p.Float).ToString("F0")))}");
            var toppled = cars.Where(t => t.Now && Vector3.Angle(t.Now.transform.up, Vector3.up) > 60f)
                .OrderBy(t => (t.Now.transform.position - F23Street).sqrMagnitude).FirstOrDefault();
            if (toppled != null) yield return F5CloseShot("8-toppled", toppled.Now.transform.position, 7f);
            else Skip("H picture 8", "no car lies toppled");
            yield return Wait(Mathf.Max(0f, 20f - (Time.realtimeSinceStartup - gone)));
            F5Try("F toppled", () => F5Toppled(cars));
            yield return Guard("H F stop", F5Stops("H F", run, cars, parked, own, census, blocked: cars.Count > 6 ? cars[6] : null), 240f);
            F5Try("T put back", F5PutBack);
            Check("H no headline says the water reached the streets", !F4Told.Any(t => t.Contains("reached the streets")), string.Join(" | ", F4Told));
            if (InRound) Skip("H G all afloat", "left out in round: F covers the put-back");
            else yield return Guard("H G all afloat", F5AllAfloat(ground, cars, parked, own, census), 320f);
            _f5Watching = false;
            Stamp("done");
        }

        // Off the road: a car on its wheels in shallow water has a share too.
        private bool F5Lifted(Transform car) => car.position.y > _f5Road + 0.3f;

        // Afloat: off the road, with about the share under at which it floats.
        private void F5Afloat(string name, List<Tracked> cars, Dictionary<Tracked, Vector3> parked)
        {
            int held = 0, afloat = 0;
            foreach (var car in cars.Where(c => c.Now))
            {
                var body = car.Now.GetComponent<Rigidbody>();
                var b = Wet.Floaters.All.FirstOrDefault(x => x.Ride != null && x.Body == body);
                if (b != null) held++;
                if (b != null && F5Lifted(car.Now.transform) && Math.Abs(b.Share - Wet.FloatRules.Rides(b.F)) <= 0.15) afloat++;
                Info($"DATA H D {car.Name}: {(b == null ? "not ours" : $"share {F5N(b.Share)} rides {F5N(Wet.FloatRules.Rides(b.F))} y {F5N(car.Now.transform.position.y - _f5Road)} over the road, tilt {F5Tilt(b):F0} box {F5N(2 * b.F.Half.X)} x {F5N(b.F.High)} x {F5N(2 * b.F.Half.Z)}, {b.F.Mass:F0} kg")}, "
                     + $"moved {(car.Now.transform.position - parked[car]).magnitude:F1} m, kinematic {body && body.isKinematic}");
            }
            if (cars.Count < 12) Skip(name, $"only {cars.Count} made");
            else Check(name, afloat >= 9, $"{afloat} off the road with their share within 0.15 of floating, {held} held, level {ModSea.Level:F2}");
        }

        private void F5Debris(float wet)
        {
            var came = _f5Came.Where(c => c.At >= wet - 30f).ToList();
            float first = came.Count == 0 ? -1f : came.Min(c => c.At) - wet;
            Check("H A the first debris within 20 s of 0.5 m of water", came.Count > 0 && first <= 20f, $"{first:F1} s, {came.Count} so far");
            int minute = came.Count(c => c.At - wet <= 60f);
            Check("H A at least 10 out within 60 s at tier 1 or more", minute >= 10, $"{minute} appeared, {Wet.Debris.Count} out, tier {Wet.Floaters.Tier}");
            Check("H A none first appears in view", came.Count > 0 && came.All(c => !c.Seen), $"{came.Count(c => c.Seen)} of {came.Count}");
            Check("H A none in a room or a dry place", came.Count > 0 && came.All(c => !c.Dry), $"{came.Count(c => c.Dry)} of {came.Count}");
            Info("DATA H A kinds " + string.Join(", ", came.GroupBy(c => c.Piece.Kind.Name).Select(g => $"{g.Key} x{g.Count()}")));
            var tracks = _f5Done.Concat(_f5Tracks.Values).ToList();
            var long_ = tracks.Where(t => t.Seen - t.Born >= 59f).OrderBy(t => t.Born).Take(10).ToList();
            int far = long_.Count(t => t.Far > 10f);
            if (long_.Count < 10) Skip("H B 8 of 10 drift over 10 m in 60 s", $"only {long_.Count} were out for 60 s; {far} of them drifted over 10 m");
            else Check("H B 8 of 10 drift over 10 m in 60 s", far >= 8, $"{far} of 10: {string.Join(" ", long_.Select(t => t.Far.ToString("F0")))} m");
            var late = tracks.Where(t => t.LateHeight.Count >= 20).ToList();
            double Spread(List<double> of)
            {
                double mean = of.Average();
                return Math.Sqrt(of.Sum(v => (v - mean) * (v - mean)) / of.Count);
            }
            if (late.Count > 0)
            {
                var waves = late.Select(t => F5Correlation(t.LateHeight, t.LateSea)).OrderBy(c => c).ToList();
                Info($"DATA H B standing water, waves only: correlation median {F5N(waves[waves.Count / 2])}, lowest {F5N(waves[0])} of {waves.Count}; "
                     + $"mean spread of the sea {F5N(late.Average(t => Spread(t.LateSea)))} m, of the things {F5N(late.Average(t => Spread(t.LateHeight)))} m");
            }
            var moved = tracks.Where(t => t.Height.Count >= 20).Select(t => F5Correlation(t.Height, t.Sea)).OrderBy(c => c).ToList();
            if (moved.Count == 0) Skip("H B up and down with the water, correlation over 0.8", "nothing floated long enough");
            else Check("H B up and down with the water, correlation over 0.8", moved[moved.Count / 2] > 0.8,
                       $"median {F5N(moved[moved.Count / 2])}, lowest {F5N(moved[0])} of {moved.Count}");
            int walls = tracks.Sum(t => t.Walls);
            float fastest = tracks.Count == 0 ? 0f : tracks.Max(t => t.Fastest);
            if (tracks.Count == 0) Skip("H B none through a wall, none over 5 m/s", "no debris");
            else
            {
                Check("H B none through a wall", walls == 0, $"{walls} samples crossed something solid");
                Check("H B fastest under 5 m/s", fastest < 5f, $"{fastest:F1} m/s");
            }
            foreach (var one in _f5CarSpeeds.OrderByDescending(p => p.Value)) Info($"DATA H B car {one.Key} fastest {F5N(one.Value)} m/s");
            if (_f5CarSpeeds.Count == 0) Skip("H B cars under 4 m/s", "no car was in the water at 2.5 m");
            else Check("H B cars under 4 m/s", _f5CarSpeeds.Values.Max() < 4f, $"{_f5CarSpeeds.Values.Max():F1} m/s of {_f5CarSpeeds.Count} cars");
        }

        private IEnumerator F5Hold()
        {
            const string name = "H C a tired swimmer takes hold of a crate";
            var crate = Wet.Debris.All.Where(p => p.Kind.Name == "crate" && p.Root && !p.Resting)
                .OrderBy(p => (p.Root.transform.position - _f4Roof).sqrMagnitude).FirstOrDefault();
            if (crate == null)
            {
                crate = Wet.Debris.Put("crate", new Vector3(F23Street.x, (float)ModSea.Level - 0.3f, F23Street.z));
                Info("DATA H C no crate out, one put in the street");
            }
            if (crate == null) { Skip(name, "no crate model"); yield break; }
            if (!_f5Hands.Active) { Skip(name, "the button can't be pressed: " + _f5Hands.Error); yield break; }
            Settings.FloodSwim.Value = 20;
            var character = Character();
            // Beside it, facing it.
            void Beside()
            {
                var of = crate.Root.transform.position;
                var from = of + new Vector3(1f, 0f, 0f);
                F5Stand(new Vector3(from.x, (float)ModSea.Surface(from.x, from.z) - 0.8f, from.z), Quaternion.LookRotation(of - from, Vector3.up));
            }
            double Swum()
            {
                var found = System.Text.RegularExpressions.Regex.Match(Wet.Tired.Debug(), @": (\d+) s");
                return found.Success ? double.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            }
            // Asked anew each time: a swimmer the game sends to a bus stop gets a new character.
            bool Holds(RagdollHandJoint hand) => hand && hand.GetGrabbingObject() && hand.GetGrabbingObject().transform.IsChildOf(crate.Root.transform);
            bool Held()
            {
                var now = Character();
                var hands = now ? now.GetPlayerBody() : null;
                return hands && (Holds(hands.GetLeftHand()) || Holds(hands.GetRightHand()));
            }
            int stops = 0;
            EventHandler<BepInEx.Logging.LogEventArgs> hear = (_, e) =>
            {
                if ((e.Data?.ToString() ?? "").Contains("goes to the bus stop")) stops++;
            };
            Plugin.Write.LogEvent += hear;
            try
            {
                Beside();
                // Swimming until 5 s before the limit, then the buttons held, beside the crate again each second.
                yield return F5Wait("5 s before tired", () => Swum() >= 15, 30f, () => Wet.Tired.Debug());
                Beside();
                yield return Wait(0.3f);
                _f5Press = true;
                float pressed = Time.realtimeSinceStartup, beside = pressed;
                var took = new Outcome();
                yield return F5Wait("grab", () =>
                {
                    if (Held()) return true;
                    if (Character() && Time.realtimeSinceStartup - beside > 1f) { beside = Time.realtimeSinceStartup; Beside(); }
                    return false;
                }, 8f, () => $"crate {crate.Root.transform.position:F1}, {Wet.Tired.Debug()}", took);
                string way = "by the button";
                if (!Held() && Character())
                {
                    way = "by ForceGrab";
                    Beside();
                    yield return Wait(0.3f);
                    Character().GetPlayerBody().GetRightHand().ForceGrab(crate.Root, null, true);
                    yield return Until(Held, 2f, new Outcome());
                }
                Info($"DATA H C held {Held()} {way}, {Time.realtimeSinceStartup - pressed:F1} s after the press, {Wet.Tired.Debug()}");
                yield return Wait(0.2f);
                character = Character();
                if (!character || !Held()) Check(name, false, $"not held, character {(bool)character}");
                else
                {
                    Check(name, true, way);
                    double lift = Wet.Tired.Lift(character);
                    Check("H C the lift is 1 within 0.2 s of the grip", lift == 1, F5N(lift));
                    var head = character.GetPlayerCharacterMovement().head;
                    int under = 0, looks = 0;
                    float until = Time.realtimeSinceStartup + 60f;
                    while (Time.realtimeSinceStartup < until && head)
                    {
                        var at = head.transform.position;
                        looks++;
                        if (at.y < ModSea.Surface(at.x, at.z)) under++;
                        if (looks == 8) yield return F5CloseShot("4-holding", at, 3.5f);
                        else yield return Wait(0.5f);
                    }
                    Check("H C the head stays out for 60 s while holding", head && under <= looks / 10 && Held() && stops == 0,
                          $"under in {under} of {looks} looks, held {Held()}, {stops} to the bus stop");
                    _f5Press = false;
                    var hands = character.GetPlayerBody();
                    hands.GetLeftHand().ForceUngrab();
                    hands.GetRightHand().ForceUngrab();
                    var tired = new Outcome();
                    yield return F5Wait("tired again", () => character && Wet.Tired.Lift(character) < 1, 40f, () => Wet.Tired.Debug(), tired);
                    Check("H C let go, tired again only after another 20 s", tired.Ok && tired.Seconds >= 19f, $"after {tired.Seconds:F1} s");
                }
            }
            finally { Plugin.Write.LogEvent -= hear; }
            _f5Press = false;
            Settings.FloodSwim.Value = 0;
        }

        private IEnumerator F5Climb()
        {
            const string name = "H C Climb on a couch: on it after 10 s in 2 of 3 tries";
            var couch = Wet.Debris.All.Where(p => p.Kind.Name == "couch" && p.Root && !p.Resting && F5Tilt(p.Float) < 20)
                .OrderBy(p => (p.Root.transform.position - _f4Roof).sqrMagnitude).FirstOrDefault();
            if (couch == null)
            {
                couch = Wet.Debris.Put("couch", new Vector3(F23Street.x + 4f, (float)ModSea.Level - 0.3f, F23Street.z));
                Info("DATA H C no level couch out, one put in the street");
                yield return Wait(3f);
            }
            if (couch == null) { Skip(name, "no couch model"); yield break; }
            int stayed = 0, tries = 0;
            for (int go = 1; go <= 3; go++)
            {
                var character = Character();
                if (!character || !couch.Root || !couch.Root.activeSelf) break;
                var of = couch.Root.transform.position;
                var from = of + couch.Root.transform.forward * ((float)couch.Float.F.Half.Z + 0.8f);
                F5Stand(new Vector3(from.x, (float)ModSea.Surface(from.x, from.z) - 0.8f, from.z), Quaternion.LookRotation(of - from, Vector3.up));
                ModInteractable button = null;
                var offered = new Outcome();
                yield return F5Wait("climb on offered", () => (button = Wet.ClimbOn.Of(Presser)) != null && button.IsTargetedBy(Presser), 6f,
                                    () => $"offer {button != null}, {(couch.Root.transform.position - character.GetPlayerPosition()).magnitude:F1} m off, swims {ModSea.Swims(Presser)}", offered);
                tries++;
                if (!offered.Ok) { Info($"DATA H C climb {go}: {(button == null ? "never offered in 6 s" : "offered, never aimed at")}"); continue; }
                bool pressed = Edition.PressInteract(LocalPc(0).GetPlayerControllerInteractor());
                var movement = character.GetPlayerCharacterMovement();
                bool On()
                {
                    var hip = character.GetHipRigidbody().position;
                    var local = couch.Root.transform.InverseTransformPoint(hip);
                    return movement.IsGrounded() && Mathf.Abs(local.x) < (float)couch.Float.F.Half.X + 0.4f
                           && Mathf.Abs(local.z) < (float)couch.Float.F.Half.Z + 0.4f && hip.y > couch.Root.transform.position.y;
                }
                float began = Time.realtimeSinceStartup;
                bool shot = go > 1;
                while (Time.realtimeSinceStartup - began < 10f && character && couch.Root)
                {
                    Info($"DATA H C climb {go} {Time.realtimeSinceStartup - began:F1} s: on {On()}, hip from couch {couch.Root.transform.InverseTransformPoint(character.GetHipRigidbody().position):F1}, "
                         + $"grounded {movement.IsGrounded()}, swims {ModSea.Swims(Presser)}, couch share {F5N(couch.Float.Share)} tilt {F5Tilt(couch.Float):F0}");
                    if (!shot && Time.realtimeSinceStartup - began > 2f)
                    {
                        shot = true;
                        yield return F5CloseShot("5-couch", couch.Root.transform.position, 4.5f);
                    }
                    yield return Wait(0.5f);
                }
                bool on = character && couch.Root && On();
                if (on) stayed++;
                Info($"DATA H C climb {go}: pressed {pressed}, on it after 10 s {on}");
            }
            if (tries == 0) Skip(name, "no try: no character or no couch");
            else Check(name, stayed >= 2, $"{stayed} of {tries}");
        }

        private IEnumerator F5Manned(List<Tracked> cars)
        {
            const string name = "H D a manned car: afloat, share under 0.45, the driver's head out, exit works";
            // One not drawn to go over, if there is one.
            bool Over(PlayerVehicle one) => _f5Leans.TryGetValue(one.GetComponent<Rigidbody>(), out var lean) && Math.Abs(lean.Lean) > Wet.FloatRules.Over;
            var car = cars.Where(c => c.Now).Select(c => c.Now.GetComponent<PlayerVehicle>())
                .Where(c => c && Wet.Floaters.Has(c) && F5Lifted(c.transform) && Vector3.Angle(c.transform.up, Vector3.up) < 15f)
                .OrderBy(c => Over(c) ? 1 : 0).FirstOrDefault();
            if (!car) { Skip(name, "no upright floating car of ours"); yield break; }
            F5Stand(car.transform.position + Vector3.up * 2.5f, car.transform.rotation);
            yield return Wait(1f);
            car.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return F5Wait("seated", () => Presser.IsSeated == true, 6f,
                                () => $"{(car.transform.position - Character().GetPlayerPosition()).magnitude:F1} m from the car", seated);
            if (!seated.Ok) { Skip(name, "the player didn't get in"); yield break; }
            var body = car.GetComponent<Rigidbody>();
            _f5Driven = body;
            yield return Wait(8f);
            var b = Wet.Floaters.All.FirstOrDefault(x => x.Body == body);
            var head = Character().GetPlayerCharacterMovement().head.transform.position;
            double share = b?.Share ?? -1, water = ModSea.Surface(head.x, head.z);
            float tilt = Vector3.Angle(car.transform.up, Vector3.up);
            bool lifted = F5Lifted(car.transform);
            yield return F23Unseat(car);
            Check(name, lifted && share >= 0 && share < 0.45 && head.y > water && Presser.IsSeated != true,
                  $"off the road {lifted}, share {F5N(share)}, head {F5N(head.y - water)} m over the water, tilt {tilt:F0}, drawn to go over {Over(car)}, out {Presser.IsSeated != true}");
        }

        private void F5End(List<Tracked> cars)
        {
            var tilts = cars.Where(c => c.Now).Select(c => Vector3.Angle(c.Now.transform.up, Vector3.up)).ToList();
            var wrong = new List<string>();
            int chosen = 0, others = 0;
            foreach (var car in cars.Where(c => c.Now))
            {
                var body = car.Now.GetComponent<Rigidbody>();
                if (!_f5Leans.TryGetValue(body, out var lean)) { Info($"DATA H D topple {car.Name}: never ours"); continue; }
                bool picked = Math.Abs(lean.Lean) > Wet.FloatRules.Over, driven = body == _f5Driven;
                Info($"DATA H D topple {car.Name}: drawn {lean.Lean * 180 / Math.PI:F0} deg{(picked ? " (goes over)" : "")}, wait {lean.Wait:F0} s, "
                     + $"greatest {lean.Most:F0}, now {Vector3.Angle(car.Now.transform.up, Vector3.up):F0}{(driven ? ", had someone in it" : "")}");
                if (picked && !driven)
                {
                    chosen++;
                    if (lean.Most <= 60f) wrong.Add($"{car.Name} chosen, {lean.Most:F0}");
                }
                else if (!picked)
                {
                    others++;
                    if (lean.Most > 45f) wrong.Add($"{car.Name} not chosen, {lean.Most:F0}");
                }
            }
            float fastest = 0f;
            foreach (var b in Wet.Floaters.All.Where(b => b.Ride != null && b.Body)) fastest = Mathf.Max(fastest, b.Body.velocity.magnitude);
            if (chosen == 0) Skip("H D every car chosen to go over passed 60 degrees, no other 45", $"no car floated that was chosen; {others} others");
            else Check("H D every car chosen to go over passed 60 degrees, no other 45", wrong.Count == 0,
                       $"{chosen} chosen, {others} others; {string.Join(", ", wrong)}; now {string.Join(" ", tilts.Select(t => t.ToString("F0")))}");
            Check("H D no car gone", tilts.Count == cars.Count, $"{tilts.Count} of {cars.Count}");
            Info($"DATA H D fastest car now {fastest:F1} m/s; the lines above have them all (under 4 m/s wanted)");
        }

        private IEnumerator F5Cost()
        {
            Disasters.Tuning.FloatTier = 3;
            yield return Wait(5f);
            var medians = new[] { new List<float>(), new List<float>() };
            var p95s = new[] { new List<float>(), new List<float>() };
            var steps = new List<double>();
            var one = new float[2];
            for (int i = 0; i < 8; i++)
            {
                bool with = i % 2 == 1;
                // The last pair at level 1: that is what slow PCs get.
                if (i == 6) Disasters.Tuning.FloatTier = 1;
                Settings.Floating.Value = with ? FloatingThings.Normal : FloatingThings.None;
                Wet.Debris.Show(with);
                // Cars are taken one a step again, and those let go have sunk: they come up from the bed.
                yield return Wait(5f);
                Disasters.Cost.Reset();
                F23Cap(true);
                var times = new List<float>();
                float until = Time.realtimeSinceStartup + 10f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    times.Add(Time.unscaledDeltaTime * 1000f);
                }
                F23Cap(false);
                times.Sort();
                float median = times[times.Count / 2], p95 = times[(int)(0.95 * (times.Count - 1))];
                var floaters = Disasters.Cost.Of(Disasters.Cost.Slot.Floaters);
                var debris = Disasters.Cost.Of(Disasters.Cost.Slot.Debris);
                double step = floaters.Calls == 0 ? 0 : (floaters.Ms + debris.Ms) / floaters.Calls;
                if (i < 6)
                {
                    medians[with ? 1 : 0].Add(median);
                    p95s[with ? 1 : 0].Add(p95);
                    if (with) steps.Add(step);
                }
                else one[with ? 1 : 0] = median;
                Info($"DATA H E {(with ? $"with tier {Wet.Floaters.Tier}" : "with None")}: median {median:F2} ms, p95 {p95:F2} ms, {times.Count} frames, our step {step:F3} ms, "
                     + $"debris {Wet.Debris.Count}, floating {Wet.Floaters.Count}, cars {Wet.Floaters.CarCount}");
            }
            Settings.Floating.Value = FloatingThings.Normal;
            Wet.Debris.Show(true);
            double mean = steps.Average();
            float more = medians[1].Average() - medians[0].Average(), tail = p95s[1].Average() - p95s[0].Average();
            Check("H E our step is under 0.35 ms", mean < 0.35, $"{mean:F3} ms");
            Check("H E the median frame is at most 1 ms more", more <= 1f, $"{F5N(more)} ms: {F5N(medians[0].Average())} without, {F5N(medians[1].Average())} with");
            Check("H E at level 1 the median frame is at most 1 ms more", one[1] - one[0] <= 1f, $"{F5N(one[1] - one[0])} ms: {F5N(one[0])} without, {F5N(one[1])} with");
            Check("H E p95 is at most 3 ms more", tail <= 3f, $"{F5N(tail)} ms: {F5N(p95s[0].Average())} without, {F5N(p95s[1].Average())} with");
        }

        private IEnumerator F5Stops(string id, FloodRun run, List<Tracked> cars, Dictionary<Tracked, Vector3> parked, Tracked own, List<F23Thing> census,
                                    bool afloat = false, Tracked blocked = null)
        {
            // The own car, dry and upright, 4.2 m behind car 6's home, as it lay by chance.
            Vector3? lies = null;
            if (blocked != null && blocked.Now && own != null && own.Now)
            {
                var there = parked[blocked] - Vector3.forward * 4.2f + Vector3.up * 0.1f;
                var inside = Physics.OverlapBox(there + Vector3.up * 1.3f, new Vector3(1.4f, 0.8f, 2.9f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)
                    .Where(c => !c.transform.IsChildOf(own.Now.transform)).Take(4).Select(c => c.name);
                Info($"DATA {id} own car put at {there:F1}; there: {string.Join(", ", inside)}");
                F5Put(own.Now, there);
                yield return Wait(2f);
                lies = own.Now.transform.position;
            }
            // Whose home the own car takes where it lies: those stand beside theirs.
            Wet.GuardRules.Lot Home(Tracked car) => Wet.Guard.LotOf(car.Now.transform, parked[car], car.Now.transform.rotation);
            List<Tracked> Barred() => lies == null || !own.Now ? new List<Tracked>() : cars.Where(c => c != own && c.Now
                && Wet.GuardRules.Meets(Home(c), Wet.Guard.LotOf(own.Now.transform, own.Now.transform.position, own.Now.transform.rotation))).ToList();
            Info($"DATA {id} the own car is on the homes of: {string.Join(", ", Barred().Select(c => c.Name))}");
            var said = new List<string>();
            EventHandler<BepInEx.Logging.LogEventArgs> hear = (_, e) =>
            {
                var text = e.Data?.ToString() ?? "";
                if (text.Contains("stands beside its place") || text.Contains("stays where it lies: its place")) said.Add(text);
            };
            Plugin.Write.LogEvent += hear;
            // One of ours in the player's hand as "Stop all" comes.
            var held = Wet.Debris.All.Where(p => p.Root && p.Kind.Name != "plank" && (!afloat || !p.Resting && p.Float.Share > 0))
                .OrderBy(p => (p.Root.transform.position - _f4Roof).sqrMagnitude).FirstOrDefault();
            RagdollHandJoint hand = null;
            if (held != null)
            {
                F5Stand(held.Root.transform.position + new Vector3(0.8f, 0.3f, 0f));
                yield return Wait(1f);
                hand = Character().GetPlayerBody().GetRightHand();
                _f5Press = true;
                yield return Wait(0.3f);
                hand.ForceGrab(held.Root, null, true);
                yield return Wait(1f);
            }
            bool holding = hand && hand.IsGrabbing();
            double from = ModSea.Level;
            float stopped = Time.realtimeSinceStartup;
            Info($"DATA {id} Stop all with floating {Wet.Floaters.Count}, cars {Wet.Floaters.CarCount}, debris {Wet.Debris.Count}, "
                 + $"held {(holding ? held.Kind.Name : "none")}, level {from:F2}");
            Engine.StopAll();
            var flat = new Outcome();
            yield return F5Wait("flat", () => Math.Abs(ModSea.Level - F23Flat) < 0.001, 32f, () => $"level {ModSea.Level:F3}", flat);
            float at = Time.realtimeSinceStartup;
            Check(id + " the sea is flat within 32 s of Stop all", flat.Ok, $"from {from:F1}, level {ModSea.Level:F2}, {at - stopped:F1} s");
            for (int s = 1; s <= 21; s++)
            {
                yield return Wait(1f);
                if (holding)
                    Info($"DATA {id} held after flat {s} s: hand {hand.IsGrabbing()} {hand.GetGrabbingObject()}, piece {held.Root && held.Root.activeSelf}, "
                         + $"player {Character().GetPlayerPosition():F1}");
            }
            Check(id + " nothing of the world's is still floating by us", Wet.Floaters.Count == 0 && Wet.Floaters.CarCount == 0,
                  $"{Wet.Floaters.Count} things, {Wet.Floaters.CarCount} cars");
            int left = Wet.Debris.Count;
            bool kept = holding && held.Root && held.Root.activeSelf && hand.IsGrabbing();
            if (!holding) Skip(id + " a held one stays until it is let go", "nothing could be held");
            else
            {
                Check(id + " a held one stays until it is let go", kept, $"still held {kept}");
                _f5Press = false;
                hand.ForceUngrab();
                yield return Wait(2f);
                Check(id + " it goes once let go", !held.Root || !held.Root.activeSelf, "");
                left = Wet.Debris.Count;
            }
            int shown = Object.FindObjectsOfType<Rigidbody>().Count(b => b.name.StartsWith("Disasters debris", StringComparison.Ordinal));
            Check(id + " ours are gone within 20 s of flat", left <= 0 && shown == 0, $"{left} left, {shown} still in the world");
            // What is in view waits to be put back, so look at the sky until it is over.
            var up = _f4Roof + Vector3.up * 40f;
            yield return Pin(up, up + new Vector3(0.1f, 10f, 0f));
            var done = new Outcome();
            yield return F5Wait("over", () => !Wet.HighWater.On && !FloodEvent.Live, 90f,
                                () => $"{FloodEvent.Debug()}, high water {Wet.HighWater.On}, putting back {Wet.HighWater.Putting}", done);
            Unpin();
            Check(id + " the flood is over", done.Ok, FloodEvent.Debug());
            yield return Teleport(F23Street);
            yield return F5Wait("nothing waits by the street", () => Wet.Guard.WaitsNear(F23Street, 100f) == 0, 45f,
                                () => $"{Wet.Guard.WaitsNear(F23Street, 100f)} near of {Wet.Guard.Waits}");
            Plugin.Write.LogEvent -= hear;
            // Again, now that the cars stand upright.
            var barred = Barred();
            bool Besides(Tracked car)
            {
                var home = Home(car);
                return Enumerable.Range(0, 8).Select(i => Wet.GuardRules.Beside(home, i))
                    .Any(p => (car.Now.transform.position - new Vector3((float)p.X, parked[car].y, (float)p.Z)).magnitude <= 0.5f);
            }
            var off = new List<string>();
            foreach (var car in cars)
            {
                if (!car.Now) { off.Add(car.Name + " gone"); continue; }
                float far = (car.Now.transform.position - parked[car]).magnitude, tilt = Vector3.Angle(car.Now.transform.up, Vector3.up);
                Info($"DATA {id} {car.Name}{(car == own ? " (own)" : "")}: {far:F2} m from its place, tilt {tilt:F0}");
                if (car == own) continue;
                if (!barred.Contains(car))
                {
                    if (far > 0.5f) off.Add($"{car.Name} {far:F1} m");
                }
                else if (!Besides(car)) off.Add($"{car.Name} {far:F1} m, not at a place beside its own");
            }
            int stood = said.Count(t => t.Contains("stands beside its place"));
            if (stood != barred.Count) off.Add($"{stood} 'stands beside its place' lines for {barred.Count} cars");
            Check(id + " cars are back within 0.5 m", cars.Count > 0 && off.Count == 0,
                  $"beside their place: {(barred.Count == 0 ? "none" : string.Join(", ", barred.Select(c => c.Name)))}; {string.Join(", ", off)}");
            var changed = cars.Where(c => c.Now && _f5Com.ContainsKey(c)
                    && (Vector3.Angle(c.Now.transform.up, Vector3.up) >= 5f || (c.Now.GetComponent<Rigidbody>().centerOfMass - _f5Com[c]).magnitude > 0.01f))
                .Select(c => $"{c.Name} tilt {Vector3.Angle(c.Now.transform.up, Vector3.up):F0}, weight at {c.Now.GetComponent<Rigidbody>().centerOfMass:F2} for {_f5Com[c]:F2}").ToList();
            if (_f5Com.Count == 0) Skip(id + " cars end upright with their own centre of mass", "no car");
            else Check(id + " cars end upright with their own centre of mass", changed.Count == 0, string.Join("; ", changed));
            if (blocked != null)
            {
                if (lies == null || !blocked.Now || !own.Now) Skip(id + " the own car stays and car 6 stands beside its place", "a car is gone");
                else
                {
                    float moved = (own.Now.transform.position - lies.Value).magnitude, away = (blocked.Now.transform.position - parked[blocked]).magnitude,
                          mine = Vector3.Angle(own.Now.transform.up, Vector3.up), its = Vector3.Angle(blocked.Now.transform.up, Vector3.up);
                    bool told = said.Any(t => t.Contains("stands beside its place") && t.Contains(blocked.Now.name));
                    Check(id + " the own car stays and car 6 stands beside its place", moved < 0.3f && mine < 5f && away > 1f && its < 5f && told,
                          $"own moved {moved:F2} m, tilt {mine:F0}; car 6 {away:F1} m from home, tilt {its:F0}; {string.Join(" | ", said)}");
                }
                // All home again: the second flood takes where they stand as their start.
                if (own.Now) F5Put(own.Now, parked[own] + Vector3.up * 0.1f);
                yield return Wait(1f);
                foreach (var car in barred.Union(new[] { blocked }))
                    if (car.Now) F5Put(car.Now, parked[car] + Vector3.up * 0.1f);
                yield return Wait(3f);
            }
            Check(id + " the own car is there", own != null && own.Now && own.Now.activeInHierarchy && own.Now.transform.position.y >= F23Flat, "");
            F23Count(id, census, F23Flat, ignorePlace: own?.Now, swaps: true);
            Check(id + " the guard says few props are lost", FewLost(), $"{Wet.Guard.Lost} lost");
            Info($"DATA {id} {Wet.Guard.Waits} things still wait");
        }

        private static void F5Put(GameObject car, Vector3 at)
        {
            var body = car.GetComponent<Rigidbody>();
            car.transform.SetPositionAndRotation(at, Quaternion.identity);
            body.position = at;
            body.rotation = Quaternion.identity;
            if (body.isKinematic) return;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        private static double F5Lean(uint seed, Tracked car)
        {
            var f = new Wet.Floating();
            Wet.FloatRules.DrawLean(ref f, seed, car.Original.GetInstanceID(), Disasters.Tuning.FloatLean);
            return Math.Abs(f.Lean);
        }

        // The first seed from 1 with at least 4 of the cars drawn to go over, one of them onto its roof: ids differ per run.
        private uint F5Draws(List<Tracked> cars)
        {
            for (uint seed = 1; seed < 100000; seed++)
                if (cars.Count(c => F5Lean(seed, c) > Wet.FloatRules.Over) >= 4 && cars.Any(c => F5Lean(seed, c) > 2.5))
                {
                    Info($"DATA H seed {seed}: leans {string.Join(" ", cars.Select(c => (F5Lean(seed, c) * 180 / Math.PI).ToString("F0")))}");
                    return seed;
                }
            Info($"DATA H no seed fits {cars.Count} cars: {F5Seed}");
            return F5Seed;
        }

        // Each second, each car drawn to go over: its tilt from when it floats until 20 s after its water is gone.
        private IEnumerator F5Topple(List<Tracked> cars)
        {
            var chosen = cars.Where(c => F5Lean(_f5Dice, c) > Wet.FloatRules.Over).ToList();
            var gone = new Dictionary<Tracked, float>();
            var floated = new HashSet<Tracked>();
            while (_f5Watching)
            {
                foreach (var car in chosen.Where(c => c.Now))
                {
                    var body = car.Now.GetComponent<Rigidbody>();
                    var b = Wet.Floaters.All.FirstOrDefault(x => x.Ride != null && x.Body == body);
                    if (b != null && b.Share >= 0.2) floated.Add(car);
                    if (Wet.Floaters.Weighs(car.Now.GetInstanceID())) _f5Went.Add(car);
                    if (!floated.Contains(car) || _f5Quiet) continue;
                    var at = car.Now.transform.position;
                    if (!gone.ContainsKey(car) && ModSea.Surface(at.x, at.z) < _f5Road) gone[car] = Time.realtimeSinceStartup;
                    if (gone.TryGetValue(car, out float since) && Time.realtimeSinceStartup - since > 20f) continue;
                    Info($"DATA H topple {car.Name}: tilt {Vector3.Angle(car.Now.transform.up, Vector3.up):F0}, share {(b == null ? "-" : F5N(b.Share))}, "
                         + $"weighed {Wet.Floaters.Weighs(car.Now.GetInstanceID())}, water gone {gone.ContainsKey(car)}");
                }
                yield return Wait(1f);
            }
        }

        private void F5Toppled(List<Tracked> cars)
        {
            const string name = "H F at least 2 cars went over, and they still lie over 20 s after the water";
            var went = cars.Where(c => c.Now && _f5Went.Contains(c)).ToList();
            var tilts = string.Join(", ", went.Select(c => $"{c.Name} {Vector3.Angle(c.Now.transform.up, Vector3.up):F0}"));
            if (went.Count == 0) Skip(name, "no car finished going over while it was ours");
            else Check(name, went.Count >= 2 && went.All(c => Vector3.Angle(c.Now.transform.up, Vector3.up) > 60f), tilts);
        }

        // A second flood, stopped at its height: "Stop all" with everything afloat.
        private IEnumerator F5AllAfloat(float ground, List<Tracked> cars, Dictionary<Tracked, Vector3> parked, Tracked own, List<F23Thing> census)
        {
            const string name = "H G cars and debris are afloat before Stop all";
            Settings.Floating.Value = FloatingThings.Normal;
            Disasters.Tuning.FloatTier = 3;
            F5Stand(_f4Roof + Vector3.up * 0.5f);
            yield return Wait(3f);
            bool asked = FloodEvent.Summon(Presser, _f5Dice, FloodSize.Medium, 1);
            yield return F5Wait("second flood begins", () => FloodEvent.Run != null || !FloodEvent.Live, 5f, () => FloodEvent.Debug());
            var run = FloodEvent.Run;
            if (!asked || run == null) { Skip(name, "no second flood: " + FloodEvent.LastRefusal); yield break; }
            yield return F5Wait("climb", () => run.Phase >= FloodPhase.Climb, 70f, () => FloodEvent.Debug());
            run.TestFast = 20;
            yield return F5Wait("streets", () => run.Phase >= FloodPhase.Streets, 30f, () => FloodEvent.Debug());
            run.TestFast = 5;
            yield return F5Level(ground + 2.0, 50f);
            run.TestFast = 0;
            yield return Wait(30f);
            int lifted = cars.Count(c => c.Now && F5Lifted(c.Now.transform));
            Check(name, lifted >= 9 && Wet.Debris.Count >= 10,
                  $"floating {Wet.Floaters.Count}, cars {Wet.Floaters.CarCount}, {lifted} of {cars.Count} off the road, debris {Wet.Debris.Count}");
            yield return F5Stops("H G", run, cars, parked, own, census, true);
        }
    }
}
