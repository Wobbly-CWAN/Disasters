// The rainstorm that comes with a tornado (Mode = rain), B120 by day in a storm of the mod's own, B121 by night in a
// natural one: rain seen and heard, no strike of the game's, our lightning hurts nobody, and the weather, the raining
// type and the save are as before. The tornado is held in its buildup, so it lifts nobody. About 3 minutes.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Sky = Disasters.Storm;
using HarmonyLib;
using FMOD.Studio;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static int _gameStrikes;

        private static void BeforeLighting(ThunderLightingType __0)
        {
            if (__0 == ThunderLightingType.Strike) _gameStrikes++;
        }

        private IEnumerator RainSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("B120 the weathers can be read", w != null);
            if (w == null) yield break;
            HookLog(null);
            Sky.Off = false;
            try
            {
                yield return Guard("B120 rain by day", Rainy(w, "B120", DayTime, 62f, borrowed: false), 200f);
                yield return Guard("B121 rain by night", Rainy(w, "B121", NightTime, 30f, borrowed: true), 150f);
                Check("B120 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                UnhookLog();
                RestoreClock();
                RestoreSky();
            }
        }

        // The game's rain on the first camera that is on: drops falling and its sound playing.
        private static bool Raining(out bool seen, out bool heard)
        {
            seen = heard = false;
            var fx = Object.FindObjectsOfType<GameplayCameraFX>().FirstOrDefault(f => f.isActiveAndEnabled);
            if (!fx || fx.currentRainingType != WeatherRainingType.Rain) return false;
            seen = fx.currentFX && fx.currentFX.GetComponentsInChildren<ParticleSystem>().Sum(p => p.particleCount) > 0;
            if (fx.rainEventInstance.isValid())
            {
                fx.rainEventInstance.getPlaybackState(out var state);
                fx.rainEventInstance.getDescription(out var description);
                description.getPath(out var path);
                heard = state == PLAYBACK_STATE.PLAYING && path != null && path.Contains("Rain");
            }
            return seen && heard;
        }

        private IEnumerator Rainy(Weathers w, string id, float time, float seconds, bool borrowed)
        {
            // Out of doors, so the rain and the bolt can be pictured.
            var outdoors = Vector3.zero;
            yield return OpenSpot(at => outdoors = at);
            yield return Stand(outdoors);
            yield return SetTimeAndWait(time);
            w.Set(borrowed ? w.Storm : w.Calm);
            yield return Wait(3f);
            var type = w.System.GetDefaultRainingType();
            int weather = w.Current, saved = w.Saved;
            Info($"DATA {id} raining type before {type}, weather {weather}, saved {saved}");
            var copies = new Dictionary<string, string>();
            if (!borrowed) yield return Snapshot("rain before", copies);

            // Every strike the game makes goes through here, whoever asked for it.
            var strikes = ModPatches.Group(this, "test count strikes " + (++_groups), g => g.Patch(
                g.Method(typeof(WeatherSystem), "OnLighting", typeof(ThunderLightingType), typeof(Vector3)),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(BeforeLighting))));
            Check($"{id} the strike count patch applies", strikes.Active, strikes.Error);
            _gameStrikes = 0;
            try
            {
                int bolts = StormBolts.Strikes, thunders = StormBolts.Thunders;
                StormBolts.Closest = double.MaxValue;
                var character = Character();
                var from = character.GetPlayerPosition();
                Check($"{id} a tornado starts", Natural(7u) != null);
                yield return Frames(2);
                Check($"{id} the storm is {(borrowed ? "borrowed" : "ours")}", Sky.State == (borrowed ? StormState.Borrowed : StormState.Ours), $"{Sky.State}");
                Check($"{id} the game's strikes are held off", w.System.timeTillNextStrikeLighting >= 1e8f, $"{w.System.timeTillNextStrikeLighting:F0} s");
                Check($"{id} the raining type is rain", w.System.GetDefaultRainingType() == WeatherRainingType.Rain, $"{w.System.GetDefaultRainingType()}");

                float start = Time.time, rainAt = -1f, dark = 0f;
                bool boltShot = false;
                bool everSeen = false, everHeard = false, flashed = false, knocked = false, shot = false, savedDuring = borrowed;
                float held = float.MaxValue, moved = 0f;
                while (Time.time - start < seconds)
                {
                    // Kept early in its buildup: nothing pulls, and the storm has time.
                    foreach (var live in Engine.Vortexes)
                    {
                        var e = live.Vortex.Entry;
                        while (e.Age(Engine.Clock.Now) > -18) e.Born += 4;
                    }
                    bool both = Raining(out var seen, out var heard);
                    everSeen |= seen;
                    everHeard |= heard;
                    if (both && rainAt < 0f) rainAt = Time.time - start;
                    flashed |= StormBolts.Flashing;
                    knocked |= character.GetRagdollController().IsKnockedout();
                    moved = Mathf.Max(moved, Vector3.Distance(from, character.GetPlayerPosition()));
                    held = Mathf.Min(held, w.System.timeTillNextStrikeLighting);
                    foreach (var view in NearView.Views.Values) dark = Mathf.Max(dark, view.Dark);
                    if (!shot && Time.time - start > 22f)
                    {
                        shot = true;
                        yield return Shot("rain-" + (borrowed ? "night" : "day"));
                        if (!savedDuring)
                        {
                            savedDuring = true;
                            yield return Snapshot("rain during", copies);
                        }
                    }
                    // The last bolt, held in the picture with the camera turned to it: the real flash is too short to catch.
                    if (!boltShot && flashed && !StormBolts.Flashing)
                    {
                        boltShot = true;
                        var line = GameObject.Find("disasters bolt")?.GetComponent<LineRenderer>();
                        if (line)
                        {
                            // A copy: the mod switches its own line off again on the next step.
                            var points = new Vector3[line.positionCount];
                            line.GetPositions(points);
                            var copy = new GameObject("DisastersSelfTest bolt").AddComponent<LineRenderer>();
                            copy.sharedMaterial = line.sharedMaterial;
                            copy.widthMultiplier = line.widthMultiplier;
                            copy.startColor = line.startColor;
                            copy.endColor = line.endColor;
                            copy.positionCount = points.Length;
                            copy.SetPositions(points);
                            var here = character.GetPlayerPosition();
                            yield return Pin(Lifted(here + Vector3.up * 14f), points[points.Length - 1] + Vector3.up * 30f);
                            yield return Shot("rain-bolt-" + (borrowed ? "night" : "day"));
                            Object.Destroy(copy.gameObject);
                            Unpin();
                        }
                    }
                    yield return null;
                }
                Check($"{id} rain is seen and heard within 20 s", rainAt >= 0f && rainAt <= 20f, $"after {rainAt:F1} s; seen {everSeen}, heard {everHeard}");
                Check($"{id} it still rains at the end", Raining(out _, out _));
                Check($"{id} the sky is darkened", dark > 0.9f, $"{dark:F2}");
                Check($"{id} no strike of the game's", _gameStrikes == 0 && held >= 1e8f, $"{_gameStrikes} strikes, next one {held:F0} s");
                int ours = StormBolts.Strikes - bolts, least = seconds >= 60f ? 4 : 1;
                Check($"{id} our lightning strikes, with thunder", ours >= least && flashed && StormBolts.Thunders - thunders >= ours - 1,
                    $"{ours} bolts, {StormBolts.Thunders - thunders} thunders, seen {flashed}");
                Check($"{id} no bolt near the player", StormBolts.Closest >= 119, $"closest {StormBolts.Closest:F0} m");
                Check($"{id} nobody is hurt", !knocked && !character.IsDead() && moved < 3f, $"knocked out {knocked}, moved {moved:F1} m");
                Check($"{id} the save holds the weather from before", w.Saved == saved, $"saved {w.Saved}, before {saved}");

                // By day Stop all, with the funnel's cloud still there; by night everything at once.
                if (borrowed) Engine.End(); else Engine.StopAll();
                yield return Frames(3);
                if (!borrowed) Check($"{id} the sky clears while the tornado still ends", Engine.Vortexes.Count > 0 && Sky.State == StormState.None,
                    $"{Engine.Vortexes.Count} live, {Sky.State}");
                Check($"{id} the old raining type is back", w.System.GetDefaultRainingType() == type, $"{w.System.GetDefaultRainingType()}, before {type}");
                Check($"{id} the game's strikes are no longer held", w.System.timeTillNextStrikeLighting < 1e8f, $"{w.System.timeTillNextStrikeLighting:F0} s");
                Check($"{id} the old weather is back", w.Current == weather && w.Saved == saved, $"weather {w.Current}, saved {w.Saved}");
                yield return Gone(30f);
                var faded = new Outcome();
                yield return Until(() => !NearView.Active, 30f, faded);
                Check($"{id} the dark sky is gone", faded.Ok);
                if (!borrowed)
                {
                    yield return Snapshot("rain after", copies);
                    foreach (var later in new[] { "rain during", "rain after" })
                    {
                        if (!copies.TryGetValue("rain before", out var before) || !copies.TryGetValue(later, out var after)) continue;
                        var changed = SaveDiff.Folders(before, after).Keys.Where(k => k.IndexOf("weather", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                        Check($"{id} the {later.Substring(5)} save has the same weather as before", changed.Count == 0, string.Join(", ", changed));
                    }
                }
            }
            finally
            {
                strikes.Harmony.UnpatchSelf();
            }
        }
    }
}
