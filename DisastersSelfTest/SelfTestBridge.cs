// The softer change between the game's water and ours (Mode = bridge; plan-water-bridge-f1 section 6). One contact sheet, a
// row per series with the same eye: a storm starting and ending over open water with the frames round the hand-back, a flood's
// street from High until the road is out, a village and a beach down to the flat sea, Stop all at the top, and a tunnel.
// Every picture has a "DATA bridge" line with the waves' height, the colour's share, the level and the seconds. Test copies
// only, at noon, wavenow 0 but for the tunnel.
using System;
using System.Collections;
using System.Collections.Generic;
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

        private IEnumerator BridgeSection()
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
                    ("BR4 stop all, the street", () => BridgeStop(w, false), 500f),
                    ("BR5 stop all, the beach", () => BridgeStop(w, true), 500f),
                    ("BR6 tunnel", BridgeTunnel, 250f),
                };
                foreach (var row in rows)
                {
                    if (SkipSection(row.Name) is string why) { Skip(row.Name, why); continue; }
                    yield return Guard(row.Name, row.Run(), row.Limit);
                    Unpin();
                    F23Cap(false);
                    Disasters.Weather.Tuning.WaveNow = 0;
                    FloodEvent.Stop(FloodStop.Asked);
                    yield return Until(() => !FloodEvent.Live, 60f, new Outcome());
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
            yield return Until(() => !Sea.Drawn, 240f, calm);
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
                yield return Until(() => Time.time - began >= second, 60f, new Outcome());
                yield return BridgeShot($"start-{second:000}", began);
            }
        }

        private IEnumerator BridgeEnds(Weathers w)
        {
            // A settled storm, also when the row before was left out.
            w.Set(w.Storm, 3000f);
            var grown = new Outcome();
            yield return Until(() => Sea.Share > 0.999 && Sea.Height > 11.5, 200f, grown);
            if (!grown.Ok) { Check("BR2 the storm's sea is there", false, BridgeLine(Time.time)); yield break; }
            yield return Pin(BridgeSea, BridgeSeaLook);
            w.Set(w.Calm, 3000f);
            float began = Time.time;
            foreach (int second in new[] { 0, 30, 60, 90, 120, 150 })
            {
                yield return Until(() => Time.time - began >= second, 60f, new Outcome());
                yield return BridgeShot($"end-{second:000}", began);
            }
            var last = new Outcome();
            yield return Until(() => !Sea.Drawn || Sea.Share <= 0 && Sea.Height < 0.5, 60f, last);
            if (Sea.Drawn) yield return BridgeShot("end-before-handback", began);
            else Skip("BR2 the frame before the hand-back", "given back already");
            var given = new Outcome();
            yield return Until(() => !Sea.Drawn, 60f, given);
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

        // A small flood from clear weather, at x2 until just before High.
        private IEnumerator BridgeSummon(Weathers w, double fast, Outcome started)
        {
            w.Set(w.Calm, 3000f);
            yield return Teleport(F23Street);
            Sky.Off = false;
            Settings.FloodSize.Value = FloodSize.Small;
            yield return F4Summon("bridge", FloodSize.Small, 1, started);
            if (started.Ok) FloodEvent.Run.TestFast = fast;
        }

        // Fast while the level is well over, then at its own pace: no picture within 10 s of a fast step's end.
        private IEnumerator BridgeLevel(FloodRun run, double level, double margin)
        {
            run.TestFast = 5;
            yield return Until(() => FloodEvent.Run != run || ModSea.Level <= level + margin, 200f, new Outcome());
            run.TestFast = 1;
            yield return Until(() => FloodEvent.Run != run || ModSea.Level <= level, 200f, new Outcome());
        }

        private IEnumerator BridgeFlood(Weathers w)
        {
            var started = new Outcome();
            yield return BridgeSummon(w, 2, started);
            if (!started.Ok) yield break;
            var run = FloodEvent.Run;
            float began = Time.time;
            double high = run.Plan.Begins(FloodPhase.High);
            yield return Until(() => FloodEvent.Run != run || run.Age >= high - 20, 300f, new Outcome());
            run.TestFast = 1;
            yield return Pin(BridgeStreet, BridgeStreetLook);
            yield return F23Frames("BR3", "streets", 6f);
            float streets = _f23Median;
            F23Cap(false);
            yield return Until(() => FloodEvent.Run != run || run.Phase >= FloodPhase.High, 60f, new Outcome());
            foreach (int second in new[] { 5, 45 })
            {
                yield return Until(() => FloodEvent.Run != run || run.Age >= high + second, 60f, new Outcome());
                yield return BridgeShot($"street-high-{second:00}", began);
            }
            yield return F23Frames("BR3", "high water", 6f);
            F23Cap(false);
            Check("BR3 the frame at High is no dearer than in the streets", _f23Median <= streets,
                  $"median {_f23Median:F2} against {streets:F2} ms, focused {Application.isFocused}");
            yield return Until(() => FloodEvent.Run != run || run.Age >= high + 85, 60f, new Outcome());
            yield return BridgeShot("street-high-85", began);
            yield return Until(() => FloodEvent.Run != run || run.Phase >= FloodPhase.Fall && Sky.State == StormState.None, 60f, new Outcome());
            yield return Wait(12f);
            yield return BridgeShot("street-first-sun", began);
            if (FloodEvent.Run != run) { Check("BR3 the flood is still on for the street's pictures", false, BridgeLine(began)); yield break; }
            for (double level = Math.Floor(ModSea.Level * 2 - 1) / 2; level >= 38.5; level -= 0.5)
            {
                yield return BridgeLevel(run, level, 0.3);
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
            run.TestFast = 5;
            yield return Until(() => FloodEvent.Run != run || ModSea.Level <= Sea.Flat + 0.05, 200f, new Outcome());
            if (FloodEvent.Run == run) run.TestFast = 1;
            float flat = Time.time;
            foreach (int second in new[] { 0, 30, 60, 100 })
            {
                yield return Until(() => Time.time - flat >= second, 60f, new Outcome());
                yield return Both($"flat-{second:000}");
            }
        }

        private IEnumerator BridgeStop(Weathers w, bool beach)
        {
            var started = new Outcome();
            yield return BridgeSummon(w, 2, started);
            if (!started.Ok) yield break;
            var run = FloodEvent.Run;
            yield return Until(() => FloodEvent.Run != run || run.Phase >= FloodPhase.High, 300f, new Outcome());
            run.TestFast = 1;
            Vector3 eye = BridgeStreet, look = BridgeStreetLook;
            if (beach)
            {
                var inland = Inland(BridgeBeach);
                eye = BridgeBeach + inland * 9f + Vector3.Cross(Vector3.up, inland) * 16f;
                eye.y = (float)ModSea.Level + 7f;
                look = new Vector3(BridgeBeach.x, (float)ModSea.Level - 6f, BridgeBeach.z);
                yield return Teleport(new Vector3(BridgeBeach.x, (float)ModSea.Level + 1f, BridgeBeach.z));
            }
            yield return Wait(5f);
            yield return Pin(eye, look);
            string place = beach ? "beach" : "street";
            float began = Time.time;
            Engine.StopAll();
            foreach (int second in new[] { 0, 5, 10, 15, 30 })
            {
                yield return Until(() => Time.time - began >= second, 30f, new Outcome());
                yield return BridgeShot($"stop-{place}-{second:00}", began);
            }
            yield return Until(() => Time.time - began >= 32, 30f, new Outcome());
            Check($"BR stop all, {place}: the waves are calm at 32 s", Sea.Height < 0.2, BridgeLine(began));
            yield return Until(() => Time.time - began >= 40, 30f, new Outcome());
            yield return BridgeShot($"stop-{place}-40", began);
            yield return Until(() => Time.time - began >= 45, 30f, new Outcome());
            Check($"BR stop all, {place}: the colour is gone at 45 s", Sea.Share <= 0, BridgeLine(began));
        }

        // Outside a sea tunnel's mouth and the first frame inside it, at 12 m of waves.
        private IEnumerator BridgeTunnel()
        {
            if (!SeaTunnel(out var eye, out var way, out var none)) { Skip("BR6 the tunnel", none); yield break; }
            yield return Teleport(new Vector3(eye.x, (float)Sea.Flat + 8f, eye.z));
            Disasters.Weather.Tuning.WaveNow = 2;
            var grown = new Outcome();
            yield return Until(() => Sea.Share > 0.999 && Sea.Height > 11.5, 120f, grown);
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
