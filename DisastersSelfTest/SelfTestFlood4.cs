// Mode = flood4: the game run of the flood's slice 4, the event itself. G1 to G7 of the plan, chosen by Only. "DATA G*" lines
// carry the numbers. Test copies only. It uses flood23's look at the sea, its census and its frame times.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;
using Wet = Disasters.Water;
using Sky = Disasters.Storm;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const uint F4Seed = 123;
        private static readonly Vector3 F4Town = new Vector3(-440f, 0f, -380f);
        private static readonly List<string> F4Told = new List<string>();

        private Vector3 _f4Roof;
        private Weathers _f4Sky;
        private PatchGroup _f4Ears;
        private Action _f4Restore;
        private float _f4Before;
        private readonly Dictionary<PlayerNPCController, int> _f4People = new Dictionary<PlayerNPCController, int>();

        private void RestoreFlood4()
        {
            if (_f4Restore == null) return;
            var back = _f4Restore;
            _f4Restore = null;
            FloodEvent.Stop(FloodStop.Asked);
            if (Wet.HighWater.On) Wet.HighWater.End(true);
            back();
            _f4Ears?.Harmony.UnpatchSelf();
            _f4Ears = null;
            F23Cap(false);
            _skyBack?.Invoke();
            _skyBack = null;
            CleanSpawned();
        }

        private IEnumerator Flood4()
        {
            yield return Wait(5f);
            Settings.Active.Value = true;
            _activated = true;
            bool floods = Settings.Floods.Value;
            var size = Settings.FloodSize.Value;
            float length = Settings.FloodLength.Value, warning = (float)Disasters.Tuning.Warning;
            int swim = Settings.FloodSwim.Value;
            _f4Restore = () =>
            {
                Settings.Floods.Value = floods;
                Settings.FloodSize.Value = size;
                Settings.FloodLength.Value = length;
                Settings.FloodSwim.Value = swim;
                Disasters.Tuning.Warning = warning;
                Sky.Off = true;
            };
            Settings.Floods.Value = true;
            Settings.FloodLength.Value = 0.5f;
            Sky.Off = false;
            Disasters.Tuning.Warning = 1;
            yield return SetTimeAndWait(DayTime);
            _f4Sky = ReadWeathers();
            if (_f4Sky != null) _f4Sky.Set(_f4Sky.Calm, 3000f);
            Check("G0 clear weather and no job", _f4Sky != null && Jobs.Now() == JobKind.None, Jobs.Debug());
            yield return Teleport(F23Street);
            if (!F23Find()) { Check("G0 the sea is nine tiles at 6.5 with a box", false, $"{_f23Tiles.Count} tiles"); yield break; }
            yield return F23Setup();
            _f4Ears = ModPatches.Group(this, "flood4 ears", g => g.Patch(
                typeof(ModNotify).GetMethods().First(m => m.Name == "Show"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(F4Ears))));
            Check("G0 the headlines can be heard", _f4Ears.Active, _f4Ears.Error);
            if (!F4Roof()) { Check("G0 a roof over y 50 near the street", false, "none within 80 m"); yield break; }
            var sections = new (string Name, Func<IEnumerator> Run, float Limit)[]
            {
                ("G1 a flood", F4Whole, 450f), ("G5 stop all", F4Stops, 1100f), ("G6 tornado", F4Tornado, 300f),
            };
            foreach (var section in sections)
            {
                if (SkipSection(section.Name) is string why) { Skip(section.Name, why); continue; }
                yield return Guard(section.Name, section.Run(), section.Limit);
                Unpin();
                F23Cap(false);
                FloodEvent.Stop(FloodStop.Asked);
                yield return Until(() => !FloodEvent.Live, 60f, new Outcome());
            }
            CheckShaders("G0");
            Check("G0 no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? "");
        }

        private static void F4Ears(string text) => F4Told.Add(text);

        // The nearest flat roof over y 50 round the street.
        private bool F4Roof()
        {
            float best = float.MaxValue;
            for (float x = -80f; x <= 80f; x += 4f)
                for (float z = -80f; z <= 80f; z += 4f)
                {
                    var from = new Vector3(F23Street.x + x, 200f, F23Street.z + z);
                    if (!Physics.Raycast(from, Vector3.down, out var hit, 150f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.point.y <= 50f || hit.normal.y < 0.95f || x * x + z * z >= best) continue;
                    best = x * x + z * z;
                    _f4Roof = hit.point;
                }
            if (best < float.MaxValue) Info($"DATA G0 roof at {_f4Roof:F1}");
            return best < float.MaxValue;
        }

        private void F4Stand(Vector3 at)
        {
            var character = Character();
            character.SetPlayerPositionAndRotation(at + Vector3.up * 0.5f, character.GetPlayerRotation(), true);
        }

        private IEnumerator F4Summon(string id, FloodSize size, double fast, Outcome started)
        {
            F4Told.Clear();
            bool asked = FloodEvent.Summon(Presser, F4Seed, size, false, fast);
            yield return Until(() => FloodEvent.Run != null || !FloodEvent.Live, 5f, new Outcome());
            started.Ok = asked && FloodEvent.Run != null;
            Check($"{id} the flood starts", started.Ok, FloodEvent.LastRefusal ?? "");
        }

        private static IEnumerator F4Until(FloodPhase phase, float limit, Outcome reached)
        {
            yield return Until(() => FloodEvent.Run == null || FloodEvent.Run.Phase >= phase, limit, reached);
            reached.Ok &= FloodEvent.Run != null;
        }

        private static bool F4Storming(Weathers sky) => sky.System && sky.System.IsStorm();

        // ------------------------------------------------------------------ G1, with G2, G3 and G7

        private IEnumerator F4Whole()
        {
            // G7's baseline: the storm sea alone.
            F4Stand(_f4Roof);
            ModSea.Ask(2);
            yield return Wait(15f);
            yield return F23Frames("G7", "the storm sea alone");
            _f4Before = _f23Median;
            ModSea.Ask(null);
            F23Cap(false);
            _f4People.Clear();
            var traffic = Object.FindObjectOfType<TrafficManager>();
            bool? enabled = traffic ? traffic.bTrafficEnabled : (bool?)null;
            var started = new Outcome();
            yield return F4Summon("G1", FloodSize.Small, 5, started);
            if (!started.Ok) yield break;
            var run = FloodEvent.Run;
            var plan = run.Plan;
            float t0 = Time.realtimeSinceStartup, lastSiren = 0f;
            var phases = new List<FloodPhase> { FloodPhase.Warning };
            double highest = 0;
            bool slept = false, looked = false, framed = false;
            float after = 0f;
            while (FloodEvent.Run != null && Time.realtimeSinceStartup - t0 < 400f)
            {
                if (run.Phase != phases[phases.Count - 1])
                {
                    phases.Add(run.Phase);
                    Info($"DATA G1 {run.Phase} after {Time.realtimeSinceStartup - t0:F0} s, level {ModSea.Level:F1}");
                    if (run.Phase == FloodPhase.After) after = Time.realtimeSinceStartup;
                }
                highest = Math.Max(highest, ModSea.Level);
                if (Sirens.Sounding) lastSiren = Time.realtimeSinceStartup - t0;
                if (run.Phase == FloodPhase.Climb && !slept && ModSea.Level > 15)
                {
                    slept = true;
                    yield return F4Sleeps();
                    continue;
                }
                if (run.Phase == FloodPhase.Streets && !looked)
                {
                    looked = true;
                    yield return F4Town2();
                    F4Stand(_f4Roof);
                    continue;
                }
                if (run.Phase == FloodPhase.High && !framed)
                {
                    framed = true;
                    yield return F23Frames("G7", "the flood's high water");
                    F23Cap(false);
                    Check("G7 the flood costs at most 0.5 ms a frame over the storm sea alone", _f23Median - _f4Before <= 0.5f,
                          $"median {_f23Median:F2} against {_f4Before:F2} ms");
                    continue;
                }
                yield return null;
            }
            float over = Time.realtimeSinceStartup;
            Check("G1 the phases come in order", phases.SequenceEqual(new[] { FloodPhase.Warning, FloodPhase.Climb, FloodPhase.Streets, FloodPhase.High,
                  FloodPhase.Fall, FloodPhase.After }), string.Join(" ", phases));
            var want = new[] { FloodTexts.Streets, FloodTexts.Fall, FloodTexts.Over };
            Check("G1 the headlines are told", want.All(F4Told.Contains) && F4Told.Any(t => t == FloodTexts.High || t == FloodTexts.HighInStorm)
                  && F4Told.Any(t => t == FloodTexts.WarningSirens || t == FloodTexts.WarningQuiet), string.Join(" | ", F4Told));
            Check("G1 the peak is 41 to 42", highest > 40.8 && highest < 42.2, $"highest {highest:F2}, planned {plan.Peak:F2}");
            Check("G1 high water is off within 120 s of the end", after > 0f && !Wet.HighWater.On && over - after <= 122f, $"{over - after:F0} s");
            if (lastSiren > 0f) Check("G1 sirens only in the first 60 s", lastSiren <= 62f, $"last on at {lastSiren:F0} s");
            else Skip("G1 sirens only in the first 60 s", "none sounded");
            F23Flatness("G1");
            Check("G1 the weather is back", Sky.State == StormState.None && !F4Storming(_f4Sky), $"{Sky.State}");
            if (enabled.HasValue) Check("G1 new traffic is as before", traffic.bTrafficEnabled == enabled.Value, $"{traffic.bTrafficEnabled}");
            else Skip("G1 new traffic is as before", "no traffic manager");
            if (_f4People.Count == 0) Skip("G2 all shown again", "nobody was hidden");
            else
            {
                var wrong = _f4People.Where(p => p.Key && p.Key.GetComponentsInChildren<Renderer>().Count(r => r.enabled) < p.Value).ToList();
                Check("G2 all shown again", wrong.Count == 0 && Wet.Townsfolk.Count == 0, $"{wrong.Count} of {_f4People.Count} short, {Wet.Townsfolk.Count} hidden");
            }
            yield return Teleport(F23Street);
            yield return Wait(3f);
            F23Count("G1");
        }

        // G3: new weather is drawn, as sleeping does.
        private IEnumerator F4Sleeps()
        {
            _f4Sky.System.NextRndWeatherType();
            float t0 = Time.realtimeSinceStartup;
            var back = new Outcome();
            yield return Wait(1f);
            yield return Until(() => Sky.State == StormState.Ours && F4Storming(_f4Sky), 8f, back);
            Check("G3 the storm is back within 8 s and the flood goes on", back.Ok && FloodEvent.Run != null && FloodEvent.Run.Stopped == FloodStop.None,
                  $"{Time.realtimeSinceStartup - t0:F1} s, {Sky.State}, storm {F4Storming(_f4Sky)}");
        }

        // G2: people and traffic of the town in its flooded streets.
        private IEnumerator F4Town2()
        {
            var spot = new Vector3(F4Town.x, (float)ModSea.Level + 1f, F4Town.z);
            var people = new Dictionary<PlayerNPCController, int>();
            F4Stand(spot);
            yield return Wait(2f);
            foreach (var person in Object.FindObjectsOfType<PlayerNPCController>())
                if (!Wet.Townsfolk.Hides(person)) people[person] = person.GetComponentsInChildren<Renderer>().Count(r => r.enabled);
            float until = Time.realtimeSinceStartup + 9f;
            var deep = new Dictionary<PlayerVehicle, int>();
            int seen = 0, stuck = 0;
            while (Time.realtimeSinceStartup < until)
            {
                F4Stand(spot);
                yield return Wait(2f);
                foreach (var car in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
                {
                    if (!car || !car.gameObject.activeInHierarchy || !Candidates.TrafficDriver(car)) continue;
                    seen++;
                    var at = car.transform.position;
                    if (ModSea.Depth(at.x, at.z) <= 1.6) { deep.Remove(car); continue; }
                    deep[car] = deep.TryGetValue(car, out var n) ? n + 1 : 1;
                    if (deep[car] == 2) stuck++;
                }
            }
            var under = Object.FindObjectsOfType<PlayerNPCController>().Where(p =>
            {
                var at = p.transform.position;
                return ModSea.Surface(at.x, at.z) - at.y > 2.2 && ModSea.Dry?.Invoke(at) != true && !p.GetComponentInParent<PlayerVehicle>();
            }).ToList();
            foreach (var person in Object.FindObjectsOfType<PlayerNPCController>())
                if (Wet.Townsfolk.Hides(person)) _f4People[person] = people.TryGetValue(person, out var n) ? n : 0;
            Info($"DATA G2 {under.Count} people over 2 m under, {Wet.Townsfolk.Count} hidden; traffic cars looked at {seen}, stuck deep {stuck}");
            if (under.Count == 0) Skip("G2 people under water are hidden", "nobody is that deep here");
            else Check("G2 people under water are hidden", under.All(Wet.Townsfolk.Hides), $"{under.Count(p => !Wet.Townsfolk.Hides(p))} of {under.Count} not");
            if (seen == 0) Skip("G2 no traffic car stays over 1.5 m deep", "no traffic car seen");
            else Check("G2 no traffic car stays over 1.5 m deep", stuck == 0, $"{stuck} of {seen} looks");
        }

        // ------------------------------------------------------------------ G5, with G4 in High

        private IEnumerator F4Stops()
        {
            foreach (var phase in new[] { FloodPhase.Warning, FloodPhase.Climb, FloodPhase.Streets, FloodPhase.High, FloodPhase.Fall })
            {
                string id = "G5 " + phase;
                F4Stand(_f4Roof);
                var started = new Outcome();
                yield return F4Summon(id, phase == FloodPhase.High ? FloodSize.Medium : FloodSize.Small, 1, started);
                if (!started.Ok) continue;
                var run = FloodEvent.Run;
                run.TestFast = 20;
                var reached = new Outcome();
                yield return F4Until(phase, 200f, reached);
                run.TestFast = null;
                if (!reached.Ok) { Check(id + " is reached", false, FloodEvent.Debug()); continue; }
                yield return Wait(phase == FloodPhase.Warning ? 8f : 3f);
                if (phase == FloodPhase.High) yield return F4Swims();
                F4Stand(_f4Roof);
                float t0 = Time.realtimeSinceStartup;
                double from = ModSea.Level;
                Engine.StopAll();
                var flat = new Outcome();
                yield return Until(() => Math.Abs(ModSea.Level - F23Flat) < 0.001, 32f, flat);
                var gone = new Outcome();
                yield return Until(() => !FloodEvent.Live, 45f - (Time.realtimeSinceStartup - t0), gone);
                Check(id + " the sea is flat within 32 s", flat.Ok, $"from {from:F1}, level {ModSea.Level:F2}");
                Check(id + " the flood is over within 45 s", gone.Ok, FloodEvent.Debug());
                yield return Teleport(F23Street);
                F23Flatness(id);
                F23Count(id);
                Check(id + " the weather is back", Sky.State == StormState.None && !F4Storming(_f4Sky), $"{Sky.State}");
            }
            var again = new Outcome();
            yield return F4Summon("G5 after the last stop", FloodSize.Small, 1, again);
            Engine.StopAll();
        }

        // G4: held in no place, the swimmer tires and drowns; holding on to a wall, they don't.
        private IEnumerator F4Swims()
        {
            if (SkipSection("G4 swimming") is string why) { Skip("G4 swimming", why); yield break; }
            Settings.FloodSwim.Value = 10;
            var run = FloodEvent.Run;
            // High lasts 90 s and both halves need their time in it: the age stands still.
            run.TestFast = 0;
            var spot = new Vector3(F23Street.x, (float)ModSea.Level - 0.5f, F23Street.z);
            if (!Ground.Terrain(spot.x, spot.z, out var h) || h > ModSea.Level - 2.5) { Skip("G4 swimming", "no street 2.5 m under here"); run.TestFast = null; yield break; }
            F4Stand(spot);
            float t0 = Time.realtimeSinceStartup;
            yield return Until(() => Character().IsDead(), 40f, new Outcome());
            float took = Time.realtimeSinceStartup - t0;
            Check("G4 a tired swimmer drowns after 20 to 30 s", Character().IsDead() && took >= 20f && took <= 30f, $"{took:F1} s, dead {Character().IsDead()}");
            var back = new Outcome();
            yield return Until(() => Character() && !Character().IsDead() && Vector3.Distance(Character().GetPlayerPosition(), spot) > 8f, 45f, back);
            if (!back.Ok) Check("G4 the drowned comes back", false, "45 s");
            else
            {
                yield return Wait(3f);
                var feet = Character().GetCenterFeetPosition();
                Check("G4 on a stop over peak + 3, dry", feet.y > run.Plan.Peak + 3 && !Character().GetPlayerCharacterMovement().IsInWater(),
                      $"at {feet:F1}, peak {run.Plan.Peak:F1}");
            }
            yield return F4Holds(spot);
            Settings.FloodSwim.Value = 40;
            run.TestFast = null;
        }

        private IEnumerator F4Holds(Vector3 spot)
        {
            const string name = "G4 holding a wall keeps a swimmer up for 30 s";
            var wall = default(RaycastHit);
            float near = float.MaxValue;
            for (int i = 0; i < 16; i++)
            {
                var way = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                if (Physics.Raycast(spot, way, out var hit, 40f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore) && hit.distance < near)
                {
                    near = hit.distance;
                    wall = hit;
                }
            }
            if (!wall.collider) { Skip(name, "no wall within 40 m"); yield break; }
            var at = wall.point + wall.normal * 0.6f;
            F4Stand(at - Vector3.up * 0.5f);
            yield return Wait(0.5f);
            var hand = Character().GetPlayerBody().GetRightHand();
            hand.ForceGrab(wall.collider.gameObject, null, true);
            yield return Wait(1f);
            if (!hand.IsGrabbing()) { Skip(name, "the grab couldn't be forced"); yield break; }
            yield return Wait(30f);
            if (!hand.IsGrabbing()) { Skip(name, "the hand let go"); yield break; }
            Check(name, !Character().IsDead(), FloodEvent.Debug());
            hand.ForceUngrab();
        }

        // ------------------------------------------------------------------ G6

        private IEnumerator F4Tornado()
        {
            F4Stand(_f4Roof);
            var started = new Outcome();
            yield return F4Summon("G6", FloodSize.Small, 1, started);
            if (!started.Ok) yield break;
            var run = FloodEvent.Run;
            run.TestFast = 20;
            var reached = new Outcome();
            yield return F4Until(FloodPhase.High, 200f, reached);
            run.TestFast = 0;
            if (!reached.Ok) { Check("G6 High is reached", false, FloodEvent.Debug()); yield break; }
            yield return Teleport(new Vector3(F4Town.x, (float)ModSea.Level + 1f, F4Town.z));
            var plan = DisasterMenu.Summon(Presser, F4Seed, TornadoKind.Normal);
            Check("G6 a tornado can be summoned in a flood", plan != null, Engine.LastRefusal ?? "");
            if (plan == null) yield break;
            var formed = new Outcome();
            yield return Until(() => Engine.Vortexes.Count > 0 && Engine.Vortexes[0].Vortex.Age > 3, 80f, formed);
            if (!formed.Ok) { Skip("G6 the funnel's foot is on the water", "it didn't form in 80 s"); }
            else
            {
                var foot = Engine.Vortexes[0].Vortex.Foot;
                Check("G6 the funnel's foot is on the water", foot.y >= ModSea.Level - 0.01, $"foot {foot.y:F1}, level {ModSea.Level:F1}");
                Check("G6 one storm for both", Sky.State == StormState.Ours && F4Storming(_f4Sky), $"{Sky.State}");
            }
            Engine.StopAll();
            var gone = new Outcome();
            yield return Until(() => Engine.Vortexes.Count == 0 && !FloodEvent.Live, 60f, gone);
            Check("G6 both end", gone.Ok, $"{Engine.Vortexes.Count} tornados; {FloodEvent.Debug()}");
            yield return Wait(3f);
            Check("G6 the weather is back", Sky.State == StormState.None && !F4Storming(_f4Sky), $"{Sky.State}");
        }
    }
}
