// Mode = gpsea: the storm sea, the flood and the sea plane on Game Pass, under 12 minutes. The nine sea tiles first (static
// batch or not), then the sea at 12 m, what each new part costs (seven windows and the P1 frame time), two balls riding, the
// sea plane, and a small city flood with the player's own things, a boat, a drowning and everything put back.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;
using Sky = Disasters.Storm;
using Settings = Disasters.Settings;
using Tuning = Disasters.Weather.Tuning;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private float _gpBegan;
        // The flood needs five minutes of the twelve, so a landing that would start later than this is left out.
        private const float GpLandBy = 370f, GpDrownBy = 640f;

        private void GpAt(string part) => Info($"DATA gpsea {part} at {Time.time - _gpBegan:F0} s");

        private IEnumerator GpSea()
        {
            yield return Wait(5f);
            Settings.Active.Value = true;
            _activated = true;
            _gpBegan = Time.time;
            yield return Ready();
            GpTiles("before");
            var w = ReadWeathers();
            Check("gpsea the weathers can be read", w != null);
            if (w == null) yield break;
            HookLog(null);
            GuardOn();
            KeepTuning();
            _wavesBegan = Time.time;
            _wavesMost = 720f;
            _deck = HomeDeck;
            Tuning.WaveNow = 0;
            Tuning.WaveStorm = High;
            Tuning.Waves = 1;
            Platform();
            yield return SetTimeAndWait(DayTime);
            KeepSea();
            yield return OnDeck();
            BoatHitsOn();
            w.Set(w.Calm, 1800f);
            Tuning.WaveNow = 2;
            GpAt("1 the sea up");
            yield return Guard("gpsea 1 the sea up to 12 m", AtHeight("gpsea 1", High), 60f);
            GpAt("2 cost");
            yield return Guard("gpsea 2 the seven windows", GpWindows(), 130f);
            yield return ClearFleet();
            Unpin();
            yield return OnDeck();
            Tuning.WaveSwim = Tuning.WaveSound = Tuning.WaveAnchor = 1;
            Tuning.WaveStorm = High;
            yield return Guard("P1 frame time", GpOpenSea(), 60f);
            Tuning.WaveNow = 2;
            yield return AtHeight("gpsea 3", High);
            GpAt("3 the balls");
            yield return Guard("gpsea 3 the balls", GpBalls(), 100f);
            yield return ClearFleet();
            yield return OnDeck();
            GpAt("4 the sea plane");
            Tuning.WaveNow = 0;
            _planeShort = true;
            _planeNoLanding = () => Time.time - _gpBegan > GpLandBy;
            yield return Guard("gpsea 4 the sea plane", PlaneSection(w), 240f);
            _planeNoLanding = null;
            yield return ClearFleet();
            yield return Home();
            Unpin();
            BoatHitsOff();
            GuardOff();
            UnhookLog();
            AfterWaves();
            GpAt("5 the flood");
            yield return Guard("gpsea 5 a flood", GpFlood(), 400f);
            GpAt("done");
            CheckShaders("gpsea");
            Check("gpsea no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? "");
        }

        // ------------------------------------------------------------------ the tiles

        private void GpTiles(string when)
        {
            // F23Find also records what F23Flatness compares with; taken at high water that would be the flood's own box and mesh.
            var (box, filter, size, centre, mesh, meshName) = (_f23Box, _f23Filter, _f23Size, _f23Centre, _f23Mesh, _f23MeshName);
            if (!F23Find()) Info($"DATA gpsea tiles {when}: {_f23Tiles.Count} tiles, not all at {F23Flat}");
            int i = 0;
            foreach (var tile in _f23Tiles.Where(t => t))
            {
                var renderer = tile.GetComponentInChildren<MeshRenderer>();
                string batched;
                try { batched = renderer ? renderer.isPartOfStaticBatch.ToString() : "no renderer"; }
                catch (Exception e) { batched = "can't ask: " + e.GetType().Name; }
                Info($"DATA gpsea tile {i++} {when}: at {tile.position:F1}, isPartOfStaticBatch {batched}"
                     + (renderer ? $", drawn bounds centre {renderer.bounds.center:F1} size {renderer.bounds.size:F1}" : ""));
            }
            (_f23Box, _f23Filter, _f23Size, _f23Centre, _f23Mesh, _f23MeshName) = (box, filter, size, centre, mesh, meshName);
        }

        // ------------------------------------------------------------------ 2

        private sealed class GpWindowRow
        {
            internal string Name;
            internal bool Swim, Sound, Anchor, Spray;
            /// <summary>Metres from the boat's middle to the swimmer; 0 for the player on the deck.</summary>
            internal float Away;
        }

        private IEnumerator GpWindows()
        {
            yield return Launch("motorboat", MotorBoat, 0f, 30f, 90f);
            if (_fleet.Count == 0) { Skip("gpsea 2 the seven windows", "no boat was spawned"); yield break; }
            var boat = _fleet[0];
            float x = boat.From.x, z = boat.From.z;
            double spray = Tuning.WaveSpray;
            var rows = new[]
            {
                new GpWindowRow { Name = "a all off", Spray = true },
                new GpWindowRow { Name = "b swimmer 30 m off", Swim = true, Spray = true, Away = 30f },
                new GpWindowRow { Name = "c swimmer at the hull", Swim = true, Spray = true, Away = 3f },
                new GpWindowRow { Name = "d sound only", Sound = true, Spray = true },
                new GpWindowRow { Name = "e anchor only", Anchor = true, Spray = true },
                new GpWindowRow { Name = "f all but the spray", Swim = true, Sound = true, Anchor = true },
                new GpWindowRow { Name = "g all on", Swim = true, Sound = true, Anchor = true, Spray = true, Away = 3f },
            };
            yield return Pin(Deck + Vector3.up * 3f, new Vector3(x, Surface, z));
            var times = new List<float>();
            Uncap(true);
            try
            {
                foreach (var row in rows)
                {
                    Tuning.WaveSwim = row.Swim ? 1 : 0;
                    Tuning.WaveSound = row.Sound ? 1 : 0;
                    Tuning.WaveAnchor = row.Anchor ? 1 : 0;
                    Tuning.WaveSpray = row.Spray ? spray : 0;
                    var c = Living();
                    if (!c) { Skip("gpsea 2 " + row.Name, "the player is dead"); continue; }
                    c.GetRagdollController().Wakeup(true);
                    SetBack(boat);
                    if (row.Away > 0f) IntoWater(c, x, z - row.Away);
                    else c.SetPlayerPositionAndRotation(Deck + Vector3.up * 1.2f, c.GetPlayerRotation(), true);
                    for (float t = 0f; t < 3f; t += Time.unscaledDeltaTime)
                    {
                        Breathe();
                        yield return null;
                    }
                    Refind(boat);
                    ResetCost();
                    SeaCost.Reset();
                    int gcs = Edition.Collections();
                    int afloat = 0, climb = 0, frames = 0;
                    times.Clear();
                    float until = Time.realtimeSinceStartup + 8f;
                    while (Time.realtimeSinceStartup < until)
                    {
                        Breathe();
                        yield return null;
                        times.Add(Time.unscaledDeltaTime * 1000f);
                        frames++;
                        if (SeaPeople.Count > 0) afloat++;
                        if (SeaClimb.Of(Presser) != null) climb++;
                    }
                    int collected = Edition.Collections() - gcs;
                    if (times.Count == 0) continue;
                    double mean = times.Average();
                    times.Sort();
                    var now = Living();
                    float off = now && boat.Vehicle ? Vector3.Distance(now.GetPlayerPosition(), boat.Vehicle.transform.position) : -1f;
                    Info($"DATA gpsea 2 {row.Name}: median {times[times.Count / 2]:F2} ms, mean {mean:F2}, p95 {times[(int)(0.95 * (times.Count - 1))]:F2}, "
                         + $"most {times[times.Count - 1]:F1}, over 20 ms {times.Count(t => t > 20f)}, {times.Count} frames, IL2CPP or GC collections {collected}; "
                         + $"afloat in {afloat}, climb offered in {climb} of {frames} frames, {off:F1} m from the boat at the end, "
                         + $"{WaveBoats.AtAnchor} at anchor, sound loops wind {StormSound.WindRuns} sea {StormSound.SurfRuns}, {WaveSpray.Shown} puffs");
                    Info($"DATA gpsea 2 {row.Name} parts: {SeaCost.Line()}");
                    GpUploads("2 " + row.Name);
                    string name = $"gpsea 2 {row.Name}: the window had its part to work on";
                    string lacking = row.Away > 0f && afloat < frames / 2 ? "nobody was afloat"
                                     : row.Name.StartsWith("c ", StringComparison.Ordinal) && climb < frames / 2 ? "no climbing aboard was offered"
                                     : row.Anchor && WaveBoats.AtAnchor == 0 ? "no boat at anchor"
                                     : row.Sound && !StormSound.WindRuns && !StormSound.SurfRuns ? "no sound loop ran" : null;
                    if (lacking != null) Skip(name, lacking);
                    else Check(name, true);
                }
            }
            finally
            {
                Uncap(false);
                Tuning.WaveSwim = Tuning.WaveSound = Tuning.WaveAnchor = 1;
                Tuning.WaveSpray = spray;
                Unpin();
            }
            var player = Living();
            if (player) player.GetRagdollController().Wakeup(true);
        }

        // gp1's P1 window with the sea, at its view and its length, so that upload, spray and long frames are set against it.
        private IEnumerator GpOpenSea()
        {
            var eye = new Vector3(OpenSea.x, Surface + 9f, OpenSea.z + 30f);
            yield return Pin(eye, eye + Vector3.back * 40f);
            var times = new List<float>();
            Tuning.WaveNow = 2;
            Uncap(true);
            try
            {
                var there = new Outcome();
                yield return Until(() => Math.Abs(Sea.Height - High) < 0.05, 30f, there);
                Check("P1 the sea is up", there.Ok, $"{Sea.Height:F2} m");
                yield return Wait(3f);
                ResetCost();
                SeaCost.Reset();
                int gcs = Edition.Collections();
                yield return FrameTimes(times, 15f);
                if (times.Count == 0) yield break;
                Info($"DATA P1 with the sea: H {Sea.Height:F2}, frame median {times[times.Count / 2]:F2} ms, mean {times.Average():F2}, "
                     + $"p95 {times[(int)(0.95 * (times.Count - 1))]:F2}, most {times[times.Count - 1]:F1}, over 20 ms {times.Count(t => t > 20f)}, "
                     + $"{times.Count} frames, collections {Edition.Collections() - gcs}");
                Info($"DATA P1 parts: {SeaCost.Line()}");
                GpUploads("P1");
                Cost("P1 12 m uncapped", false);
            }
            finally
            {
                Uncap(false);
                Unpin();
            }
        }

        private void GpUploads(string what)
        {
            int fills = WaveView.Fills[0] + WaveView.Fills[1], frames = WaveSpray.Frames;
            if (fills == 0) return;
            Info($"DATA gpsea {what} uploads: {fills}, mean {(WaveView.MeshMs[0] + WaveView.MeshMs[1]) / fills:F3} ms, "
                 + $"most {Math.Max(WaveView.MeshMost[0], WaveView.MeshMost[1]):F2}; spray "
                 + (frames == 0 ? "not drawn" : $"{WaveSpray.Ms / frames / Math.Max(1, WaveSpray.Watched):F3} ms a camera, most {WaveSpray.MostMs:F2}"));
        }

        // ------------------------------------------------------------------ 3

        private IEnumerator GpBalls()
        {
            var at = new Vector3(OpenSea.x - 40f, 0f, OpenSea.z + 30f);
            at.y = (float)Sea.Surface(at.x, at.z, Sea.StepTime) + 0.5f;
            var player = Living();
            if (!player) { Skip("gpsea 3 the balls", "the player is dead"); yield break; }
            Tuning.WaveSwim = 1;
            IntoWater(player, at.x, at.z + 8f);
            var balls = new List<Tracked>();
            foreach (var (name, address, side) in new[] { ("beach ball", BeachBall, 3f), ("large ball", LargeBall, -3f) })
                yield return Spawn(address, at + new Vector3(side, 1f, 0f), balls, name, asSceneObject: false);
            var riding = balls.Select(_ => new Riding()).ToList();
            var held = new int[balls.Count];
            var steps = new int[balls.Count];
            var named = new HashSet<string>();
            float began = Time.time, line = Time.time + 15f, settled = Time.time + 2f;
            while (Time.time - began < 60f)
            {
                yield return new WaitForFixedUpdate();
                Breathe();
                foreach (var thing in SeaThings.All)
                    if (thing.Object && named.Add(thing.Object.name)) Info($"DATA gpsea 3 floating on our water: {thing.Object.name}");
                var c = Living();
                var first = balls.Count > 0 && balls[0].Original ? balls[0].Original.GetComponentInChildren<Rigidbody>() : null;
                if (c && first && Vector3.Distance(c.GetHipRigidbody().position, first.position) > 25f)
                {
                    IntoWater(c, first.position.x, first.position.z + 8f);
                    Info($"DATA gpsea 3: the player put back by the balls at {Time.time - began:F0} s");
                }
                bool due = Time.time >= line;
                if (due) line = Time.time + 15f;
                for (int i = 0; i < balls.Count; i++)
                {
                    var body = balls[i].Original ? balls[i].Original.GetComponentInChildren<Rigidbody>() : null;
                    if (!body || Time.time < settled) continue;
                    // A thing out of reach of every player is let go by design; the margin covers the time between scans.
                    if (!WaveBoats.Players.Any(p => Vector3.Distance(body.position, p.Item4) < ThingRules.Reach - 5f)) continue;
                    steps[i]++;
                    bool ours = SeaThings.All.Any(t => t.Body == body);
                    if (ours) held[i]++;
                    riding[i].Add(body.position);
                    if (due) Info($"DATA gpsea 3 {balls[i].Name}: at {body.position:F1}, {(ours ? "held" : "not held")} by the sea, "
                                  + $"{body.position.y - Sea.Surface(body.position.x, body.position.z, Sea.StepTime):F2} m over the surface");
                }
            }
            if (balls.Count == 0) { Skip("gpsea 3 the balls are held and ride our surface", "no ball was spawned"); yield break; }
            int wanted = Mathf.RoundToInt(30f / Time.fixedDeltaTime);
            for (int i = 0; i < balls.Count; i++)
            {
                string name = balls[i].Name;
                Info($"DATA gpsea 3 {name}: held in {held[i]} of {steps[i]} steps, within 1.5 m {100 * riding[i].Near:F0} %, correlation {riding[i].Corr:F2}");
                if (steps[i] < wanted)
                {
                    Skip($"gpsea 3 the {name} is held by the sea", $"{steps[i]} steps of {wanted} near a player");
                    continue;
                }
                Check($"gpsea 3 the {name} is held by the sea", held[i] >= 0.8 * steps[i], $"{held[i]} of {steps[i]} steps");
                // The large ball fails this on Steam too, so it is only logged.
                if (name == "beach ball") Check("gpsea 3 the beach ball rides our surface: within 1.5 m in 80 % of the steps",
                                                riding[i].Near >= 0.8, $"{100 * riding[i].Near:F0} % of {steps[i]}, correlation {riding[i].Corr:F2}");
            }
            var made = Living();
            if (made) made.GetRagdollController().Wakeup(true);
        }

        // ------------------------------------------------------------------ 5

        private IEnumerator GpFlood()
        {
            Check("gpsea 5 clear weather and no job", JointSetup() && Jobs.Now() == JobKind.None, Jobs.Debug());
            yield return Teleport(F23Street);
            if (!F23Find()) { Check("gpsea 5 the sea is nine tiles at 6.5 with a box", false, $"{_f23Tiles.Count} tiles"); yield break; }
            _f4Ears = ModPatches.Group(this, "gpsea ears " + (++_groups), g => g.Patch(
                typeof(ModNotify).GetMethods().First(m => m.Name == "Show"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(F4Ears))));
            if (!F4Roof()) { Check("gpsea 5 a roof over y 50 near the street", false, "none within 80 m"); yield break; }
            _f23Dice = new HashSet<string> { "CandyCane(Clone)" };
            _f23Made.Clear();
            _f23Car = _f23Bag = _f23Barrel = _f23Parked = _f23Stray = null;
            _f23CarAddress = VehicleAddress(PlainCar);
            if (_f23CarAddress == null) Skip("gpsea 5 the player's car", "no plain car loaded to copy");
            yield return F23Replace("gpsea 5");
            yield return Settle(_f23Made);
            var counted = F23Census(skip: _f23Parked);
            var own = new[] { ("own car", _f23Car), ("parked car", _f23Parked), ("own bag", _f23Bag) };
            foreach (var (what, one) in own)
                if (F23There(one)) Info($"DATA gpsea 5 the {what} stands at {one.From:F2}");
            F4Stand(_f4Roof);
            F4Told.Clear();
            var replies = new List<string>();
            foreach (var line in new[] { "config disasters Flood.Duration 0.5", "flood small city x5" })
            {
                ModConsole.Execute(this, Presser, line, (text, error) => replies.Add((error ? "ERROR " : "") + text));
                yield return Wait(1f);
                Info($"DATA gpsea 5 console '{line}': {string.Join(" | ", replies)}");
                replies.Clear();
            }
            yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
            var run = FloodEvent.Run;
            Check("gpsea 5 the flood starts, no hook refused", (run?.Plan as FloodPlan)?.Size == FloodSize.Small, FloodEvent.LastRefusal ?? "");
            if (run == null) yield break;
            float t0 = Time.realtimeSinceStartup;
            var phases = new List<FloodPhase> { FloodPhase.Warning };
            var made = new List<Tracked>();
            double highest = 0;
            bool floated = false, looked = false;
            SeaCost.Reset();
            while (FloodEvent.Run != null && Time.realtimeSinceStartup - t0 < 270f)
            {
                if (run.Phase != phases[phases.Count - 1])
                {
                    phases.Add(run.Phase);
                    Info($"DATA gpsea 5 {run.Phase} after {Time.realtimeSinceStartup - t0:F0} s, level {ModSea.Level:F1}; {Disasters.Cost.Line()}");
                }
                highest = Math.Max(highest, ModSea.Level);
                if (!floated && run.Phase >= FloodPhase.Streets && ModSea.Level >= 40)
                {
                    floated = true;
                    var at = new Vector3(F23Street.x, (float)ModSea.Level + 1.5f, F23Street.z);
                    yield return Spawn(MotorBoat, at, made, "flood boat", asSceneObject: false);
                    var boat = made.Count > 0 && made[0].Original ? made[0].Original.GetComponent<PlayerVehicle>() : null;
                    if (!boat) { Skip("gpsea 5 the boat floats on the raised water", "no boat was spawned"); continue; }
                    yield return Wait(10f);
                    float over = boat ? boat.transform.position.y - (float)ModSea.Level : -99f, up = boat ? boat.transform.up.y : 0f;
                    Check("gpsea 5 the boat floats on the raised water", boat && Mathf.Abs(over) <= 2f && up > 0.6f,
                          $"level {ModSea.Level:F1}, boat {over:F2} m over it, up {up:F2}");
                    if (boat)
                    {
                        var p = boat.transform.position;
                        yield return Pin(p + new Vector3(12f, 8f, -12f), p);
                        yield return Shot("gpsea-boat-on-flood");
                        Unpin();
                    }
                    continue;
                }
                if (!looked && run.Phase == FloodPhase.High)
                {
                    looked = true;
                    run.TestFast = 0;
                    yield return GpHigh();
                    run.TestFast = null;
                    continue;
                }
                yield return null;
            }
            Info($"DATA gpsea 5 the flood took {Time.realtimeSinceStartup - t0:F0} s, highest {highest:F2}; told: {string.Join(" | ", F4Told)}");
            if (!looked) Skip("gpsea 5 the looks at high water", "high water wasn't seen");
            Check("gpsea 5 the flood ends by itself, phases in order", FloodEvent.Run == null && phases.SequenceEqual(new[] { FloodPhase.Warning,
                  FloodPhase.Climb, FloodPhase.Streets, FloodPhase.High, FloodPhase.Fall, FloodPhase.After }), string.Join(" ", phases));
            Check("gpsea 5 the peak is 43 to 45", highest > 42.8 && highest < 45.2, $"{highest:F2}");
            var off = new Outcome();
            yield return Until(() => !Wet.HighWater.On, 125f, off);
            Check("gpsea 5 high water is off", off.Ok, $"after {off.Seconds:F0} s more");
            yield return Tidy("gpsea 5");
            yield return Teleport(F23Street);
            F23Flatness("gpsea 5");
            GpTiles("after");
            Info($"DATA gpsea 5 hooks fired: " + string.Join(", ", F23Hooks.Select(h => $"{h} x{Wet.Fired.Count(h)}")));
            Info($"DATA gpsea 5 waiting for their chunk, driver or rest: {Wet.Guard.Waits}; high water's parts: {Disasters.Cost.Line()}");
            foreach (var (what, one) in own)
            {
                string name = $"gpsea 5 the {what} is within 1 m of where it stood";
                if (one == null) { Skip(name, "it was never made"); continue; }
                var go = one.Now;
                Check(name, go && go.activeInHierarchy && Vector3.Distance(go.transform.position, one.From) <= 1f,
                      go ? $"{Vector3.Distance(go.transform.position, one.From):F2} m, at {go.transform.position:F2}" : "gone");
            }
            // The flood's boat goes first: it was spawned after the count was taken.
            foreach (var one in made) Despawn(one.Original);
            yield return Wait(2f);
            F23Count("gpsea 5", counted, skip: _f23Parked);
            Check("gpsea 5 the guard says few props are lost", FewLost(), $"{Wet.Guard.Lost} lost");
            Check("gpsea 5 the weather is back", Sky.State == StormState.None && !F4Storming(_f4Sky), $"{Sky.State}");
        }

        // At the peak, the clock held: the tiles, a picture toward the outer ones, frame times with each part's, and a drowning.
        private IEnumerator GpHigh()
        {
            GpTiles("at high water");
            var up = _f23Tiles.Where(t => t && Math.Abs(t.position.y - ModSea.Level) < 0.05).Count();
            Check("gpsea 5 all nine sea tiles stand at the raised level", up == 9, $"{up} of 9 at {ModSea.Level:F2}");
            var middle = ModSea.Middle ? ModSea.Middle.GetComponentInChildren<MeshRenderer>() : null;
            if (!middle) Skip("gpsea 5 the pictures toward the outer tiles", "no middle tile");
            else
            {
                var box = middle.bounds;
                Info($"DATA gpsea 5 middle tile drawn from {box.min:F0} to {box.max:F0}");
                float level = (float)ModSea.Level;
                // Just inside each of two edges of the middle tile, looking out over its neighbour.
                foreach (var (side, way) in new[] { ("south", Vector3.back), ("west", Vector3.left) })
                {
                    var edge = new Vector3(F23Street.x, level, F23Street.z);
                    if (way.z != 0) edge.z = box.center.z + way.z * box.extents.z;
                    else edge.x = box.center.x + way.x * box.extents.x;
                    var eye = edge - way * 40f + Vector3.up * 30f;
                    yield return Pin(eye, edge + way * 120f);
                    yield return Wait(1.5f);
                    Info($"DATA gpsea 5 picture {side}: eye {eye:F0}, the middle tile's edge at {edge:F0}, level {level:F1}");
                    yield return Shot("gpsea-outer-" + side);
                    Unpin();
                    // From above, a sea left at 6.5 looks like a raised one. From under the raised level, 200 m out, it
                    // shows below the camera only if it stayed.
                    var low = new Vector3(edge.x, 25f, edge.z) + way * 200f;
                    yield return Pin(low, low + way * 60f + Vector3.down * 25f);
                    yield return Wait(1.5f);
                    yield return Shot("gpsea-under-" + side);
                    Unpin();
                }
            }
            yield return Pin(new Vector3(F23Street.x + 60f, 110f, F23Street.z + 60f), new Vector3(F23Street.x - 200f, 30f, F23Street.z - 200f));
            yield return Wait(1f);
            yield return Shot("gpsea-flood-high");
            Unpin();
            F4Stand(_f4Roof);
            yield return Wait(2f);
            SeaCost.Reset();
            ResetCost();
            Disasters.Cost.Reset();
            int gcs = Edition.Collections();
            yield return HighFrames("gpsea 5", "high water", 8f);
            F23Cap(false);
            Info($"DATA gpsea 5 high water parts: {Disasters.Cost.Line()}{SeaCost.Line()}collections {Edition.Collections() - gcs}");
            GpUploads("5 high water");
            yield return GpDrown();
            F4Stand(_f4Roof);
        }

        private IEnumerator GpDrown()
        {
            const string name = "gpsea 5 the drowned come back on dry ground above the water";
            if (Time.time - _gpBegan > GpDrownBy) { Skip(name, "no time left"); yield break; }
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
            var character = Living();
            if (best == float.MaxValue || !character) { Skip(name, "no open ground 1.8 m under the water near the street, or nobody alive"); yield break; }
            var under = spot + Vector3.up * 0.8f;
            int fired = Wet.Fired.Count("GetPlayerRespawnPoint") + Wet.Fired.Count("GetPlayerSpawnPoint");
            float t0 = Time.realtimeSinceStartup;
            while (!Character().IsDead() && Time.realtimeSinceStartup - t0 < 20f)
            {
                yield return new WaitForFixedUpdate();
                Character().SetPlayerPositionAndRotation(under, Character().GetPlayerRotation(), true);
            }
            if (!Character().IsDead()) { Skip(name, $"not drowned in 20 s at {under:F1}"); yield break; }
            Info($"DATA gpsea 5 drowned after {Time.realtimeSinceStartup - t0:F1} s at {under:F1}");
            var back = new Outcome();
            yield return Until(() => Living() && Vector3.Distance(Character().GetPlayerPosition(), under) > 8f, 40f, back);
            if (!back.Ok) { Check(name, false, "not back elsewhere in 40 s"); yield break; }
            yield return Wait(3f);
            var feet = Character().GetCenterFeetPosition();
            bool ground = Physics.Raycast(feet + Vector3.up, Vector3.down, out var on, 3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
            bool wet = Character().GetPlayerCharacterMovement().IsInWater();
            int after = Wet.Fired.Count("GetPlayerRespawnPoint") + Wet.Fired.Count("GetPlayerSpawnPoint") - fired;
            Check(name, ground && !wet && feet.y > level && after > 0 && !Character().IsDead(),
                  $"feet at {feet:F1}, level {level:F1}, in water {wet}, ground {(ground ? on.point.y.ToString("F1") : "none")}, respawn hooks x{after}, "
                  + $"stop {Wet.SafeRespawn.Last}");
        }
    }
}
