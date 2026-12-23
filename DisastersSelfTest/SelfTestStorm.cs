// Slice 5 in the game. StormSection: B32 to B35 and B44 again in a storm (Mode = storm). EventsSection: B36 with the
// clock sped up and B38 with two players (Mode = events). Each cleans up after itself, so a run of everything can call
// them; the pure halves of B36 to B38 are DisastersTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Sky = Disasters.Storm;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static bool _weatherHeld;
        private static int _weatherCalls;
        private PatchGroup _weatherLock;
        private Action _skyBack;

        // Everything slices 5 and 6 changed. Outside their sections the storm and the random events stay off, so they
        // don't disturb the other runs.
        private void RestoreSky()
        {
            _weatherHeld = false;
            _weatherLock?.Harmony.UnpatchSelf();
            _weatherLock = null;
            Engine.End();
            NearView.End();
            Sky.Off = true;
            RandomEvents.Off = true;
            RandomEvents.Speed = 1;
            _skyBack?.Invoke();
            _skyBack = null;
        }

        private static bool BeforeSetWeather()
        {
            _weatherCalls++;
            return !_weatherHeld;
        }

        private IEnumerator SkyReady(Outcome ready)
        {
            Check("B0 the world is the island", ModWorld.Kind == WorldKind.Island, ModWorld.Kind.ToString());
            Settings.Active.Value = true;
            _activated = true;
            yield return Until(() => Settings.File.ActiveHere && TornadoModel.Prefab, 60f, ready);
            Check("B0 active here and the model loaded", ready.Ok, $"activeHere={Settings.File.ActiveHere}");
        }

        private sealed class Weathers
        {
            internal WeatherSystem System;
            internal List<WeatherData> All;
            internal int Storm, Calm, Other;

            internal int Current => Enumerable.Range(0, All.Count)
                .Where(i => All[i].data == System.GetCurrentWeatherData().data).DefaultIfEmpty(-1).First();

            internal void Set(int index, float expire = 600f) =>
                ModInterop.Call(ModInterop.Method(typeof(WeatherSystem), "ServerSetWeatherByIndex", typeof(int), typeof(bool), typeof(float?)),
                    System, index, true, (float?)expire);

            internal float Left => System.weatherExpire
                - (HawkNetworking.HawkNetworkManager.DefaultInstance.GetTimestep() - System.changedTime) / 1000f;

            internal int Saved => System.saveWorldScene != null ? System.saveWorldScene.weatherIndex : -1;
        }

        // Null when the weather can't be used; else the weather from before comes back with the section's cleanup.
        private Weathers ReadWeathers()
        {
            var system = Sky.Find();
            if (!system) return null;
            var w = new Weathers { System = system, All = ModInterop.Items<WeatherData>(system.GetAllWeatherData()).ToList() };
            var calm = Enumerable.Range(0, w.All.Count).Where(i => !w.All[i].data.bIsStorm).ToList();
            var storms = Enumerable.Range(0, w.All.Count).Where(i => w.All[i].data.bIsStorm).ToList();
            if (calm.Count < 2 || storms.Count == 0) return null;
            w.Storm = storms[0];
            w.Calm = calm[0];
            w.Other = calm[1];
            int before = w.Current;
            _skyBack = () => { if (system && before >= 0) w.Set(before); };
            return w;
        }

        private static TornadoPlan Natural(uint seed) => Engine.StartNatural(seed, TornadoKind.Normal);

        private static IEnumerator Gone(float limit = 15f) => Until(() => Engine.Vortexes.Count == 0, limit);

        private IEnumerator StormSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("B32 the weathers can be read", w != null);
            if (w == null) yield break;
            HookLog(null);
            Sky.Off = false;
            try
            {
                Info($"DATA storm raining={w.System.GetDefaultRainingType()} storm={w.Storm} calm={w.Calm}");
                yield return Guard("B32 storm", OwnStorm(w), 90f);
                yield return Guard("B33 already storming", Borrowed(w), 60f);
                yield return Guard("B34 changed mid-event", Replaced(w), 60f);
                yield return Guard("B35 weather held", Held(w), 60f);
                yield return Guard("B44 in a storm", LoudInStorm(w), 330f);
                Check("B32 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                UnhookLog();
                Unpin();
                TornadoSound.Muted = false;
                RestoreSky();
            }
        }

        private IEnumerator OwnStorm(Weathers w)
        {
            // Stop all, then everything ending at once as when the world is left.
            foreach (bool atOnce in new[] { false, true })
            {
                string how = atOnce ? "ended at once" : "Stop all";
                w.Set(w.Calm);
                yield return Wait(2f);
                float left = w.Left;
                int saved = w.Saved;
                Check($"B32 {how}: a tornado starts", Natural(7u) != null);
                yield return Frames(2);
                Check($"B32 {how}: its storm is on", w.System.IsStorm() && Sky.State == StormState.Ours, $"{Sky.State}, weather {w.Current}");
                Check($"B32 {how}: the save doesn't hold the storm", w.Saved == saved && w.Saved != w.Storm, $"saved {w.Saved}, before {saved}");
                yield return Wait(4f);
                Check($"B32 {how}: still ours after the check", Sky.State == StormState.Ours && Engine.Vortexes.Count == 1, $"{Sky.State}");
                if (atOnce) Engine.End();
                else { Engine.StopAll(); yield return Gone(); }
                yield return Frames(3);
                Check($"B32 {how}: the weather from before is back", w.Current == w.Calm && w.Saved == w.Calm, $"weather {w.Current}, saved {w.Saved}");
                Check($"B32 {how}: its remaining time within 5 s", Mathf.Abs(w.Left - left) <= 5f, $"{w.Left:F0} s, {left:F0} s at the start");
            }
        }

        private IEnumerator Borrowed(Weathers w)
        {
            w.Set(w.Storm);
            yield return Wait(1f);
            var stamp = w.System.changedTime;
            Check("B33 a tornado starts in a storm", Natural(7u) != null);
            yield return Wait(3f);
            Check("B33 the storm is used, not set", Sky.State == StormState.Borrowed && w.System.changedTime == stamp, $"{Sky.State}");
            Engine.End();
            yield return Frames(3);
            Check("B33 nothing restored", w.Current == w.Storm && w.System.changedTime == stamp, $"weather {w.Current}");
        }

        private IEnumerator Replaced(Weathers w)
        {
            w.Set(w.Calm);
            yield return Wait(1f);
            Check("B34 a tornado starts", Natural(7u) != null);
            yield return Wait(4f);
            w.Set(w.Other);
            yield return Wait(1f);
            Check("B34 it dissipates", Engine.Vortexes.Count > 0 && Engine.Vortexes.All(v => v.Vortex.Entry.EndedAt.HasValue),
                $"{Engine.Vortexes.Count} live");
            yield return Gone();
            yield return Frames(3);
            Check("B34 the new weather stays", w.Current == w.Other && w.Saved == w.Other, $"weather {w.Current}, saved {w.Saved}");
        }

        private IEnumerator Held(Weathers w)
        {
            w.Set(w.Calm);
            yield return Wait(1f);
            _weatherLock = ModPatches.Group(this, "weather lock", g => g.Patch(
                g.Method(typeof(WeatherSystem), "ServerSetWeatherByIndex", typeof(int), typeof(bool), typeof(float?)),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(BeforeSetWeather))));
            Check("B35 the lock patch applies", _weatherLock.Active, _weatherLock.Error);
            if (!_weatherLock.Active) yield break;
            _weatherHeld = true;
            _weatherCalls = 0;
            var player = Character().GetPlayerPosition();
            var summoned = Engine.Summon(Presser, ClearYaw(player, 100f), player + Vector3.up * 3f, 7u, TornadoKind.Normal);
            Check("B35 a summon works", summoned != null, summoned == null ? Engine.Refusal(Presser) ?? "no plan" : "");
            yield return Wait(5f);
            Check("B35 it runs without a storm", Engine.Vortexes.Count == 1 && Sky.State == StormState.Refused && w.Current == w.Calm,
                $"{Engine.Vortexes.Count} live, {Sky.State}, weather {w.Current}");
            Natural(8u);
            yield return Wait(4f);
            Check("B35 no retry", _weatherCalls == 1, $"{_weatherCalls} calls");
            Engine.End();
            yield return Frames(3);
            _weatherCalls = 0;
            Natural(9u);
            yield return Wait(4f);
            Check("B35 a random one is dropped", Engine.Vortexes.Count == 0 && _weatherCalls == 1, $"{Engine.Vortexes.Count} live, {_weatherCalls} calls");
            Engine.End();
            _weatherHeld = false;
            _weatherLock.Harmony.UnpatchSelf();
            _weatherLock = null;
        }

        // The storm's own ambience is loud: the tornado must still be heard through it.
        private IEnumerator LoudInStorm(Weathers w)
        {
            w.Set(w.Storm);
            yield return Wait(3f);
            yield return Distances(true);
            yield return Clear();
            Unpin();
        }

        // B44 in a storm alone, for a run of Everything without the storm section.
        private IEnumerator StormWind()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("B32 the weathers can be read", w != null);
            if (w == null) yield break;
            HookLog(null);
            Sky.Off = false;
            try { yield return Guard("B44 in a storm", LoudInStorm(w), 330f); }
            finally
            {
                UnhookLog();
                Unpin();
                TornadoSound.Muted = false;
                RestoreSky();
            }
        }

        private IEnumerator EventsSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("B36 the weathers can be read", w != null);
            if (w == null) yield break;
            var frequency = Settings.Frequency.Value;
            HookLog(null);
            try
            {
                Sky.Off = false;
                w.Set(w.Calm);
                yield return Guard("B36 scheduler", Scheduler(w), 150f);
                yield return Guard("B38 three at once", Three(), 240f);
                Check("B36 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                UnhookLog();
                Settings.Frequency.Value = frequency;
                RestoreSky();
            }
        }

        private IEnumerator Scheduler(Weathers w)
        {
            Check("B36 free roam with nobody on a job counts", RandomEvents.Eligible());

            Settings.Frequency.Value = Frequency.Off;
            RandomEvents.Reset(1);
            RandomEvents.Off = false;
            RandomEvents.Speed = 1000;
            yield return Wait(6f);
            Check("B36 none with Off", RandomEvents.Events == 0 && Engine.Vortexes.Count == 0, $"{RandomEvents.Events}");

            // 25 minutes in a couple of seconds.
            Settings.Frequency.Value = Frequency.Sometimes;
            var come = new Outcome();
            yield return Until(() => RandomEvents.Events == 1, 10f, come);
            Check("B36 one comes by itself", come.Ok && Engine.Vortexes.Count > 0 && Engine.Vortexes.All(v => !v.Vortex.Entry.Plan.Summoned),
                $"{Engine.Vortexes.Count} tornados");
            yield return Wait(3f);
            Check("B36 it brings a storm", w.System.IsStorm() && Sky.State == StormState.Ours, $"{Sky.State}");
            yield return Wait(3f);
            Check("B36 no second while one is live", RandomEvents.Events == 1, $"{RandomEvents.Events}");
            RandomEvents.Off = true;
            Engine.End();
            yield return Frames(3);

            // A natural storm: a seed whose roll brings a tornado, then the clock at its real speed.
            uint seed = 1;
            for (; seed < 100; seed++)
            {
                var trial = new EventSchedule(seed);
                trial.Tick(1, Frequency.Sometimes, true, false, false);
                bool fires = false;
                for (int t = 0; t < 30 && !fires; t++) fires = trial.Tick(1, Frequency.Sometimes, true, false, true) == EventTrigger.NaturalStorm;
                if (fires) break;
            }
            RandomEvents.Reset(seed);
            RandomEvents.Speed = 1;
            RandomEvents.Off = false;
            yield return Wait(2f);
            w.Set(w.Storm);
            float from = Time.time;
            yield return Until(() => RandomEvents.Events == 1, 30f, come);
            float after = Time.time - from;
            Check("B36 a natural storm brings one about 20 s in", come.Ok && after >= 18f && after <= 24f && Sky.State == StormState.Borrowed,
                $"came={come.Ok} after {after:F1} s, {Sky.State}");
            RandomEvents.Off = true;
            Engine.End();
            w.Set(w.Calm);
        }

        private IEnumerator Three()
        {
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            if (join.Ok) yield return WaitFor(() => Net.LocalPlayers.Count() == 2 && ModCameras.All.Count == 2, 10f);
            Check("B38 two players", join.Ok && ModCameras.All.Count == 2, join.Detail ?? $"{ModCameras.All.Count} cameras");
            if (!join.Ok) yield break;
            yield return Wait(5f);
            var players = Net.LocalPlayers.Select(Engine.Read).ToList();
            var points = players.Where(p => p.HasPosition && !p.Dead).Select(p => p.Point).ToList();
            List<EventMember> members = null;
            for (uint seed = 1; seed < 500 && (members == null || members.Count != 3); seed++)
                members = RandomEvent.Build(seed, players, 3, false, Ground.Terrain, points);
            Check("B38 an event of three", members != null && members.Count == 3, $"{members?.Count}");
            if (members == null || members.Count != 3) yield break;
            foreach (var m in members) Engine.Start(m.Plan, -m.Plan.Buildup - m.Delay);
            Sky.Request();
            Check("B38 three are live", Engine.Vortexes.Count == 3, $"{Engine.Vortexes.Count}");
            Check("B38 both players are headed for", members.Select(m => m.Target).Distinct().Count() == Math.Min(2, players.Count(p => Targets.Tier(p) != TargetTier.None)),
                string.Join(",", members.Select(m => m.Target)));
            foreach (var m in members) Info($"DATA B38 target={m.Target} delay={m.Delay:F0} arrival={RandomEvent.Arrival(m.Plan, m.Delay):F0}");
            yield return Wait((float)members.Max(m => m.Delay + m.Plan.Buildup) + 12f);
            yield return Shot("events-three");
            Engine.StopAll();
            yield return Gone();
            yield return DropJoinedPlayers();
        }
    }
}
