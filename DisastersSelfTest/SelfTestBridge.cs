// The softer change between the game's water and ours (Mode = bridge; plan-water-bridge-f1 section 6). One contact sheet, a
// row per series with the same eye: a storm starting and ending over open water with the frames round the hand-back, a flood's
// street from High until the road is out, a village and a beach down to the flat sea, Stop all at the top, and a tunnel.
// Every picture has a "DATA bridge" line with the waves' height, the colour's share, the level and the seconds. Test copies
// only, at noon, wavenow 0 but for the tunnel.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;
using Sky = Disasters.Storm;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly Vector3 BridgeSea = new Vector3(-940f, 21.5f, -960f), BridgeSeaLook = new Vector3(-940f, 15.5f, -1020f);
        private static readonly Vector3 BridgeStreet = new Vector3(-283.6f, 45f, -212.5f), BridgeStreetLook = new Vector3(-263.6f, 40.5f, -204.5f);
        private static readonly Vector3 BridgeVillageLook = new Vector3(267f, 41f, 144f), BridgeBeach = new Vector3(1330f, 0f, 625f);
        private Action _bridgeBack;

        private void RestoreBridge()
        {
            if (_bridgeBack == null) return;
            var back = _bridgeBack;
            _bridgeBack = null;
            FloodEvent.Stop(FloodStop.Asked);
            if (Wet.HighWater.On) Wet.HighWater.End(true);
            back();
            F23Cap(false);
            Unpin();
        }

        private IEnumerator BridgeSection(params string[] only)
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("bridge the weathers can be read", w != null);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            var tuning = (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveDark);
            bool floods = Settings.Floods.Value;
            float length = Settings.FloodLength.Value, warning = (float)Disasters.Tuning.Warning;
            int swim = Settings.FloodSwim.Value;
            _bridgeBack = () =>
            {
                (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveDark) = tuning;
                Settings.Floods.Value = floods;
                Settings.FloodLength.Value = length;
                Settings.FloodSwim.Value = swim;
                Disasters.Tuning.Warning = warning;
                Sky.Off = true;
            };
            HookLog(null);
            try
            {
                Disasters.Weather.Tuning.Waves = 1;
                Disasters.Weather.Tuning.WaveNow = 0;
                Disasters.Weather.Tuning.WaveDark = 1;
                Settings.Floods.Value = true;
                Settings.FloodLength.Value = 1f;
                Settings.FloodSwim.Value = 0;
                Disasters.Tuning.Warning = 1;
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);

                var rows = new (string Name, Func<IEnumerator> Run, float Limit)[]
                {
                    ("BR1 a storm starts", () => BridgeStarts(w), 500f),
                    ("BR2 the storm ends", () => BridgeEnds(w), 500f),
                    ("BR3 a flood", () => BridgeFlood(w), 900f),
                    // One flood for both: it can be stopped only once, so two players watch it, one at each place.
                    ("BR4+BR5 stop all, street and beach", () => BridgeStop(w, !_startRun), 500f),
                    ("BR6 tunnel", BridgeTunnel, 250f),
                };
                foreach (var row in rows)
                {
                    if (only.Length > 0 && !only.Contains(row.Name.Split(' ')[0])) continue;
                    if (SkipSection(row.Name) is string why) { Skip(row.Name, why); continue; }
                    yield return Guard(row.Name, row.Run(), row.Limit);
                    Unpin();
                    F23Cap(false);
                    Disasters.Weather.Tuning.WaveNow = 0;
                    FloodEvent.Stop(FloodStop.Asked);
                    yield return BridgeAwait($"{row.Name}: no flood", () => !FloodEvent.Live, 60f, () => $"flood {FloodEvent.Live}");
                    if (Wet.HighWater.On) Wet.HighWater.End(true);
                    Sky.Off = true;
                }
                Check("bridge no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.Count == 0 ? "" : _exceptions[0]);
            }
            finally
            {
                RestoreBridge();
                UnhookLog();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        private static string BridgeLine(float began) =>
            $"height {Sea.Height:F2}, share {Sea.Share:F2}, level {ModSea.Level:F1}, {Time.time - began:F1} s, drawn {Sea.Drawn}";

        // A wait with its limit; what it saw last is logged either way.
        private IEnumerator BridgeAwait(string what, Func<bool> done, float limit, Func<string> last, Outcome result = null)
        {
            var outcome = result ?? new Outcome();
            yield return Until(done, limit, outcome);
            string seen;
            try { seen = last(); }
            catch (Exception e) { seen = e.Message; }
            Info($"DATA bridge wait {what}: {(outcome.Ok ? "done" : "LIMIT")} after {outcome.Seconds:F1} of {limit:F0} s, last {seen}");
        }

        private static string FloodLine(FloodRun run) =>
            FloodEvent.Run == run ? $"age {run.Age:F0}, {run.Phase}, level {ModSea.Level:F1}, sky {Sky.State}" : "no flood";

        // One picture with its line, from a camera already pinned.
        private IEnumerator BridgeShot(string name, float began)
        {
            Info($"DATA bridge {name}: {BridgeLine(began)}");
            yield return Shot("bridge-" + name);
        }

        // Pinned anew, for a row whose eye moves between places.
        private IEnumerator BridgeAt(string name, float began, Vector3 eye, Vector3 look)
        {
            if (!Disasters.Ground.Terrain(look.x, look.z, out _)) { Skip("bridge picture " + name, $"no terrain loaded at {look:F0}"); yield break; }
            yield return Pin(eye, look);
            yield return BridgeShot(name, began);
        }

        // From the calm sea: the median frame there, then the storm's first two minutes.
        private float _bridgeCalm;

        private IEnumerator BridgeStarts(Weathers w)
        {
            _bridgeCalm = 0f;
            w.Set(w.Calm, 3000f);
            var calm = new Outcome();
            // A sea left by the parts before is hurried down: nothing is measured or photographed yet.
            if (Sea.Drawn) ModSea.Settle(true, 20);
            yield return BridgeAwait("BR1 the calm sea", () => !Sea.Drawn, 240f, () => BridgeLine(Time.time), calm);
            ModSea.Settle(false, 0);
            Check("BR1 the calm sea is the game's", calm.Ok, BridgeLine(Time.time));
            yield return Pin(BridgeSea, BridgeSeaLook);
            yield return Wait(2f);
            yield return F23Frames("BR1", "calm before the storm", 8f);
            _bridgeCalm = _f23Median;
            F23Cap(false);
            w.Set(w.Storm, 3000f);
            float began = Time.time;
            foreach (int second in new[] { 0, 30, 60, 75, 90, 105, 120 })
            {
                yield return BridgeAwait($"BR1 {second} s", () => Time.time - began >= second, 60f, () => BridgeLine(began));
                yield return BridgeShot($"start-{second:000}", began);
            }
        }

        private IEnumerator BridgeEnds(Weathers w)
        {
            // A settled storm, also when the row before was left out.
            w.Set(w.Storm, 3000f);
            var grown = new Outcome();
            yield return BridgeAwait("BR2 the grown storm", () => Sea.Share > 0.999 && Sea.Height > 11.5, 200f, () => BridgeLine(Time.time), grown);
            if (!grown.Ok) { Check("BR2 the storm's sea is there", false, BridgeLine(Time.time)); yield break; }
            yield return Pin(BridgeSea, BridgeSeaLook);
            w.Set(w.Calm, 3000f);
            float began = Time.time;
            foreach (int second in new[] { 0, 30, 60, 90, 120, 150 })
            {
                yield return BridgeAwait($"BR2 {second} s", () => Time.time - began >= second, 60f, () => BridgeLine(began));
                yield return BridgeShot($"end-{second:000}", began);
            }
            var last = new Outcome();
            yield return BridgeAwait("BR2 nearly calm", () => !Sea.Drawn || Sea.Share <= 0 && Sea.Height < 0.5, 60f, () => BridgeLine(began), last);
            if (Sea.Drawn) yield return BridgeShot("end-before-handback", began);
            else Skip("BR2 the frame before the hand-back", "given back already");
            var given = new Outcome();
            yield return BridgeAwait("BR2 the hand-back", () => !Sea.Drawn, 60f, () => BridgeLine(began), given);
            float back = Time.time - began;
            yield return BridgeShot("end-after-handback", began);
            Check("BR2 our sea is given back within 190 s of the storm's end", given.Ok && back <= 190f, $"{back:F0} s, {BridgeLine(began)}");
            yield return Wait(2f);
            yield return F23Frames("BR2", "calm after the hand-back", 8f);
            F23Cap(false);
            if (_bridgeCalm <= 0f) Skip("BR2 the calm frame costs what it did", "no calm frames from before the storm");
            else Check("BR2 the calm frame costs what it did (within 0.3 ms)", Math.Abs(_f23Median - _bridgeCalm) <= 0.3f,
                       $"median {_f23Median:F2} against {_bridgeCalm:F2} ms, focused {Application.isFocused}");
            yield return BridgeShot("end-180", began);
        }

        // A small flood from clear weather, run on at this pace.
        private IEnumerator BridgeSummon(Weathers w, double fast, Outcome started)
        {
            w.Set(w.Calm, 3000f);
            yield return Teleport(F23Street);
            Sky.Off = false;
            Settings.FloodSize.Value = FloodSize.Small;
            yield return F4Summon("bridge", FloodSize.Small, 1, started);
            if (started.Ok) FloodEvent.Run.TestFast = fast;
        }

        // Fast while nothing is photographed, and at its own pace for the last 11 s before this age.
        private IEnumerator BridgeAge(FloodRun run, double age)
        {
            if (FloodEvent.Run != run) yield break;
            if (age - run.Age > 11)
            {
                run.TestFast = 5;
                yield return BridgeAwait($"age {age - 11:F0}", () => FloodEvent.Run != run || run.Age >= age - 11, 200f, () => FloodLine(run));
            }
            run.TestFast = 1;
            yield return BridgeAwait($"age {age:F0}", () => FloodEvent.Run != run || run.Age >= age, 60f, () => FloodLine(run));
        }

        // The same, for the age at which the plan has the water down at this level.
        private IEnumerator BridgeFallTo(FloodRun run, double level)
        {
            if (FloodEvent.Run != run) yield break;
            double age = run.Age;
            while (age < run.Age + 600 && run.Plan.LevelAt(age) > level) age += 0.25;
            yield return BridgeAge(run, age);
            yield return BridgeAwait($"level {level:F1}", () => FloodEvent.Run != run || ModSea.Level <= level, 200f, () => FloodLine(run));
        }

        // Fast while the level is well over, then at its own pace: no picture within 10 s of a fast step's end.
        private IEnumerator BridgeLevel(FloodRun run, double level, double margin)
        {
            run.TestFast = 5;
            yield return BridgeAwait($"level {level + margin:F1}", () => FloodEvent.Run != run || ModSea.Level <= level + margin, 200f, () => FloodLine(run));
            run.TestFast = 1;
            yield return BridgeAwait($"level {level:F1}", () => FloodEvent.Run != run || ModSea.Level <= level, 200f, () => FloodLine(run));
        }

        private IEnumerator BridgeFlood(Weathers w)
        {
            var started = new Outcome();
            yield return BridgeSummon(w, 5, started);
            if (!started.Ok) yield break;
            var run = FloodEvent.Run;
            float began = Time.time;
            double high = run.Plan.Begins(FloodPhase.High);
            yield return BridgeAwait("BR3 20 s before High", () => FloodEvent.Run != run || run.Age >= high - 20, 300f, () => FloodLine(run));
            run.TestFast = 1;
            yield return Pin(BridgeStreet, BridgeStreetLook);
            yield return F23Frames("BR3", "streets", 6f);
            float streets = _f23Median;
            F23Cap(false);
            yield return BridgeAwait("BR3 High", () => FloodEvent.Run != run || run.Phase >= FloodPhase.High, 60f, () => FloodLine(run));
            yield return BridgeAge(run, high + 5);
            yield return BridgeShot("street-high-05", began);
            yield return BridgeAge(run, high + 45);
            yield return BridgeShot("street-high-45", began);
            yield return F23Frames("BR3", "high water", 6f);
            F23Cap(false);
            Check("BR3 the frame at High is no dearer than in the streets", _f23Median <= streets,
                  $"median {_f23Median:F2} against {streets:F2} ms, focused {Application.isFocused}");
            yield return BridgeAge(run, high + 85);
            yield return BridgeShot("street-high-85", began);
            yield return BridgeAwait("BR3 the storm over", () => FloodEvent.Run != run || run.Phase >= FloodPhase.Fall && Sky.State == StormState.None,
                                     60f, () => FloodLine(run));
            yield return Wait(12f);
            yield return BridgeShot("street-first-sun", began);
            if (FloodEvent.Run != run) { Check("BR3 the flood is still on for the street's pictures", false, BridgeLine(began)); yield break; }
            for (double level = Math.Floor(ModSea.Level * 2 - 1) / 2; level >= 38.5; level -= 0.5)
            {
                yield return BridgeFallTo(run, level);
                yield return BridgeShot($"street-{level * 10:000}", began);
            }

            var side = Vector3.Cross(Vector3.up, Inland(BridgeBeach));
            var shore = BridgeBeach + Inland(BridgeBeach) * 9f + side * 16f;
            IEnumerator Both(string moment)
            {
                yield return Teleport(new Vector3(F4Village.x, (float)Math.Max(ModSea.Level + 1, F4Village.y), F4Village.z));
                yield return BridgeAt("village-" + moment, began, F4Village, BridgeVillageLook);
                Unpin();
                yield return Teleport(new Vector3(BridgeBeach.x, (float)Math.Max(ModSea.Level, ShoreGround(BridgeBeach)) + 1f, BridgeBeach.z));
                var eye = new Vector3(shore.x, (float)ModSea.Level + 7f, shore.z);
                yield return BridgeAt("beach-" + moment, began, eye, new Vector3(BridgeBeach.x, (float)ModSea.Level, BridgeBeach.z));
                Unpin();
            }
            Unpin();
            foreach (int level in new[] { 24, 22, 20 })
            {
                yield return BridgeLevel(run, level, 3.2);
                // The level stands while the camera travels; the colour has its own clock.
                run.TestFast = 0;
                yield return Both($"{level}m");
                run.TestFast = 1;
            }
            yield return BridgeFallTo(run, Sea.Flat + 0.05);
            float flat = Time.time;
            foreach (int second in new[] { 0, 30, 60, 100 })
            {
                yield return BridgeAwait($"BR3 flat + {second} s", () => Time.time - flat >= second, 60f, () => BridgeLine(began));
                yield return Both($"flat-{second:000}");
            }
        }

        // Each of two players has an eye of their own, so one picture shows both places.
        private IEnumerator BridgePinTwo(Vector3 eye, Vector3 look, Vector3 eye2, Vector3 look2)
        {
            var pcs = LocalPcs();
            var views = new[] { (eye, look), (eye2, look2) };
            for (int i = 0; i < pcs.Count && i < 2; i++)
            {
                if (!_focus[i])
                {
                    _focus[i] = new GameObject("DisastersSelfTest camera focus " + i);
                    _focus[i].AddComponent<CameraFocusLookAt>();
                }
                _focus[i].transform.SetPositionAndRotation(views[i].Item1, Quaternion.LookRotation(views[i].Item2 - views[i].Item1, Vector3.up));
                pcs[i].SetOwnerCameraFocus(_focus[i].GetComponent<CameraFocusLookAt>());
                pcs[i].SetAllUIVisible(false);
            }
            yield return Frames(3);
        }

        // Stop all at the top of a small flood: the street for the first player, the beach for a second one.
        private IEnumerator BridgeStop(Weathers w, bool beach)
        {
            yield return Teleport(F23Street);
            var join = new Outcome();
            if (beach) yield return JoinLocalPlayer(join);
            if (beach && !join.Ok) Skip("BR5 stop all, the beach", join.Detail ?? "the second player didn't join");
            var started = new Outcome();
            yield return BridgeSummon(w, 5, started);
            if (!started.Ok) { yield return DropJoinedPlayers(); yield break; }
            var run = FloodEvent.Run;
            yield return BridgeAwait("BR4 High", () => FloodEvent.Run != run || run.Phase >= FloodPhase.High, 300f, () => FloodLine(run));
            run.TestFast = 1;

            var inland = Inland(BridgeBeach);
            var eye = BridgeBeach + inland * 9f + Vector3.Cross(Vector3.up, inland) * 16f;
            eye.y = (float)ModSea.Level + 7f;
            var look = new Vector3(BridgeBeach.x, (float)ModSea.Level - 6f, BridgeBeach.z);
            bool two = beach && join.Ok && Character(1);
            if (two) Teleport(Character(1), new Vector3(BridgeBeach.x, (float)ModSea.Level + 1f, BridgeBeach.z));
            yield return Wait(10f);
            if (two && !Disasters.Ground.Terrain(look.x, look.z, out _))
            {
                two = false;
                Skip("BR5 stop all, the beach", "no terrain loaded at the beach");
            }
            if (two) yield return BridgePinTwo(BridgeStreet, BridgeStreetLook, eye, look);
            else yield return Pin(BridgeStreet, BridgeStreetLook);
            string place = two ? "street-beach" : "street";
            float began = Time.time;
            Engine.StopAll();
            foreach (int second in new[] { 0, 5, 10, 15, 30 })
            {
                yield return BridgeAwait($"BR4 {second} s", () => Time.time - began >= second, 30f, () => BridgeLine(began));
                yield return BridgeShot($"stop-{place}-{second:00}", began);
            }
            yield return BridgeAwait("BR4 32 s", () => Time.time - began >= 32, 30f, () => BridgeLine(began));
            Check($"BR stop all, {place}: the waves are calm at 32 s", Sea.Height < 0.2, BridgeLine(began));
            // The KnightSword that the game takes back with the storm is none.
            Check($"BR stop all, {place}: nothing is told lost", Wet.Guard.Lost == 0, $"{Wet.Guard.Lost} lost");
            yield return BridgeAwait("BR4 40 s", () => Time.time - began >= 40, 30f, () => BridgeLine(began));
            yield return BridgeShot($"stop-{place}-40", began);
            yield return BridgeAwait("BR4 45 s", () => Time.time - began >= 45, 30f, () => BridgeLine(began));
            Check($"BR stop all, {place}: the colour is gone at 45 s", Sea.Share <= 0, BridgeLine(began));
            Unpin();
            yield return DropJoinedPlayers();
        }

        // Outside a sea tunnel's mouth and the first frame inside it, at 12 m of waves.
        private IEnumerator BridgeTunnel()
        {
            if (!SeaTunnel(out var eye, out var way, out var none)) { Skip("BR6 the tunnel", none); yield break; }
            yield return Teleport(new Vector3(eye.x, (float)Sea.Flat + 8f, eye.z));
            Disasters.Weather.Tuning.WaveNow = 2;
            var grown = new Outcome();
            yield return BridgeAwait("BR6 the grown sea", () => Sea.Share > 0.999 && Sea.Height > 11.5, 120f, () => BridgeLine(Time.time), grown);
            if (!grown.Ok) { Check("BR6 the storm's sea is there", false, BridgeLine(Time.time)); yield break; }
            float began = Time.time;
            // Above the waves, looking into the mouth.
            yield return Pin(eye + way * 20f + Vector3.up * 8f, eye);
            yield return BridgeShot("tunnel-outside", began);
            yield return Pin(eye, eye + way * 40f);
            var camera = CameraOf(0);
            if (camera == null || !camera.InAmbientTrigger) Skip("BR6 the first frame inside", "the camera is in no ambient area there");
            else yield return BridgeShot("tunnel-inside", began);
        }
    }
}
