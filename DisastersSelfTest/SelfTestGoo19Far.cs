// Part "goo19far", fix-8: a leak begun far from the plant still gets the cleaning crews, their worker copied from the
// plant's chunk borrowed during the alarm. Run it first in a fresh launch. Pictures crew-city-first, worker-far and
// worker-plant. Test only, never in the mod.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Disasters;
using Disasters.Goo;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        /// <summary>How often the plant's chunk came in since the round began.</summary>
        private int _gfLoads;
        private Action<Vector2Int> _gfLoaded;
        private WorldManager _gfWorld;

        private static Vector2Int GfChunk => WorldManager.WorldToChunkSpace(GooFetch.Source);

        // Before the first part, so that F1 sees every load after the world was entered.
        private void Goo19Listen()
        {
            _gfWorld = UnitySingleton<WorldManager>.Instance;
            _gfLoads = 0;
            var chunk = GfChunk;
            _gfLoaded = c => { if (c == chunk) _gfLoads++; };
            _gfWorld.onSceneChunkLoaded += _gfLoaded;
        }

        private string Goo19Kept() => string.Join(" ", _gfWorld.GetKeepChunksLoaded().Select(c => c.ToString()).OrderBy(s => s));

        private bool Goo19Gone() => !_gfWorld.IsChunkLoaded(GfChunk) && !_gfWorld.IsSceneChunkLoaded(GfChunk);

        private static float Goo19Ms() => Time.unscaledDeltaTime * 1000f;

        private IEnumerator Goo19FarSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo19far the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            double rate = GooClean.Rate;
            string name = GooCrew.SourceName;
            PatchGroup patch = null;
            HookLog(null);
            var lines = GooHear(out var stop);
            try
            {
                patch = ModPatches.Group(this, "test goo19far keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goo19far the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                GooClean.Rate = 0;
                GooEvent.Stop(false);
                yield return Teleport(City);
                Puddles.Clear();
                var player = Net.LocalPlayers[0];
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);

                // ---- F1
                bool clean = !GooCrew.Template && _gfLoads == 0 && Goo19Gone();
                Check("goo19far F1 a clean start: no worker yet, the plant's chunk not loaded now or since the round began", clean,
                      $"template {(bool)GooCrew.Template}, {_gfLoads} loads of chunk {GfChunk}, loaded {_gfWorld.IsChunkLoaded(GfChunk)}, " +
                      $"{Vector3.Distance(Character().GetPlayerPosition(), GooFetch.Source):F0} m from the plant's worker");
                if (!clean) yield break;

                // ---- F5, the baseline
                yield return Wait(10f);
                float baseWorst = 0f;
                int baseFrames = 0, baseOver = 0;
                for (float began = Time.realtimeSinceStartup; Time.realtimeSinceStartup - began < 20f;)
                {
                    yield return null;
                    float ms = Goo19Ms();
                    baseFrames++;
                    baseWorst = Mathf.Max(baseWorst, ms);
                    if (ms > 50f) baseOver++;
                }
                Info(FormattableString.Invariant($"DATA goo19far baseline: {baseFrames} frames in 20 s, worst {baseWorst:F1} ms, {baseOver} over 50 ms"));

                // ---- F2 and F5
                string kept = Goo19Kept();
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("goo19far leak", false, GooEvent.LastRefusal); yield break; }
                float summoned = Time.time;
                float asked = -1f, sceneIn = -1f, copied = -1f, released = -1f, gone = -1f, worst = 0f, worstAt = 0f;
                string marks = "", worstMoment = "";
                int frames = 0, over50 = 0, early = 0;
                while (Time.time - summoned < 80f && !(gone >= 0f && Time.time - gone >= 1f))
                {
                    yield return null;
                    float ms = Goo19Ms(), now = Time.time - summoned;
                    // The frame just timed is the one before: its events are in marks.
                    if (asked >= 0f)
                    {
                        frames++;
                        if (ms > 50f)
                        {
                            over50++;
                            Info(FormattableString.Invariant($"DATA goo19far frame {ms:F1} ms at {now:F2} s: {(marks == "" ? "no event" : marks)}"));
                        }
                        if (ms > worst)
                        {
                            worst = ms;
                            worstAt = now;
                            worstMoment = marks != "" ? marks : gone >= 0f ? "after the unload" : released >= 0f ? "between the release and the unload"
                                : copied >= 0f ? "between the copy and the release" : sceneIn >= 0f ? "between the scene and the copy" : "while the scene loads";
                        }
                    }
                    marks = "";
                    if (asked < 0f && GooFetch.Held)
                    {
                        asked = now;
                        marks += "ask ";
                        // The ask's own frame is judged too.
                    }
                    if (sceneIn < 0f && asked >= 0f && _gfWorld.IsSceneChunkLoaded(GfChunk)) { sceneIn = now; marks += "scene in "; }
                    if (copied < 0f && GooCrew.Template) { copied = now; marks += "copy "; }
                    if (released < 0f && asked >= 0f && !GooFetch.Held) { released = now; marks += "release "; }
                    if (gone < 0f && released >= 0f && Goo19Gone()) { gone = now; marks += "unload "; }
                    if (!GooEvent.Erupted) early = Math.Max(early, GooTrucks.Count + GooCrew.Count + GooSites.Standing.Count);
                    // No worker came and the fetch gave up.
                    if (GooFetch.Failed) break;
                }
                var copy = lines.LastOrDefault(l => l.Contains("goo workers are copies of")) ?? "";
                Info(FormattableString.Invariant($"DATA goo19far after the summon: asked {asked:F2} s, scene in {sceneIn:F2} s, copied {copied:F2} s, released {released:F2} s, unloaded {gone:F2} s; {frames} frames, {over50} over 50 ms"));
                Info($"DATA goo19far copy: {copy}");
                Check("goo19far F2 the worker is copied within 20 s of the summon", asked >= 0f && copied >= 0f && copied <= 20f,
                      FormattableString.Invariant($"asked at {asked:F1} s, copied at {copied:F1} s"));
                Check("goo19far F2 the plant's chunk is gone again within 10 s of the copy", gone >= 0f && copied >= 0f && gone - copied <= 10f,
                      FormattableString.Invariant($"copied at {copied:F1} s, gone at {gone:F1} s"));
                string after = Goo19Kept();
                Check("goo19far F2 the game's kept chunks are as before the summon", after == kept, $"before '{kept}', after '{after}'");
                Timed("goo19far F5 no long frame from the ask to the unload",
                      asked >= 0f && !(worst > 50f && worst > 1.5f * baseWorst),
                      FormattableString.Invariant($"worst {worst:F1} ms at {worstAt:F1} s after the summon ({worstMoment.Trim()}), baseline worst {baseWorst:F1} ms; {copy.Substring(Math.Max(0, copy.LastIndexOf(" in ", StringComparison.Ordinal) + 1))}"));
                yield return Wait(10f);
                Check("goo19far F2 the copy is whole 10 s after the chunk is gone", GooCrew.Whole(), GooCrew.Debug());

                // Until the blow, and the first goo down.
                float landed = -1f;
                while (Time.time - summoned < 200f && landed < 0f)
                {
                    if (!GooEvent.Erupted) early = Math.Max(early, GooTrucks.Count + GooCrew.Count + GooSites.Standing.Count);
                    if (GooEvent.OnGround > 0) landed = Time.time;
                    yield return Wait(0.25f);
                }
                Check("goo19far F2 no engine, worker or site before the chimneys blow", early == 0, $"{early} at most");
                if (landed < 0f) { Check("goo19far goo lands", false, $"none in 200 s, phase {GooEvent.Phase}"); yield break; }

                // ---- F3
                GooCrew.Worker seen = null;
                float sawAt = -1f, sawOff = -1f;
                while (Time.time - landed < 90f && seen == null)
                {
                    var at = Character().GetPlayerPosition();
                    var near = GooCrew.Workers.Where(x => x.Object && !x.Hidden && Vector3.Distance(x.Object.transform.position, at) <= 120f)
                        .OrderBy(x => (x.Object.transform.position - at).sqrMagnitude).Take(6).ToList();
                    foreach (var one in near)
                    {
                        if (!one.Object) continue;
                        float heading = GooHeading(one.Object.transform.position - Character().GetPlayerPosition());
                        GooPlace(Character().GetPlayerPosition(), heading);
                        yield return Wait(1f);
                        if (!one.Object || !Goo19Sees(one.Object)) continue;
                        seen = one;
                        sawAt = Time.time;
                        sawOff = Vector3.Distance(one.Object.transform.position, Character().GetPlayerPosition());
                        break;
                    }
                    if (seen == null) yield return Wait(0.5f);
                }
                Check("goo19far F3 a crew in view within 90 s of goo landing", seen != null,
                      FormattableString.Invariant($"goo down {landed - summoned:F0} s after the summon, a worker in view {(seen == null ? -1f : sawAt - landed):F0} s later, {(seen == null ? -1f : sawAt - summoned):F0} s after the alarm, {sawOff:F0} m off; {GooCrew.Count} workers, {GooTrucks.Count} engines"));
                if (seen != null) yield return Shot("crew-city-first");

                // ---- F4
                yield return Goo16Manned(60f, "goo19far F4 every engine has two or more workers within 12 m while goo is near it");

                // ---- F6
                yield return SetTimeAndWait(DayTime);
                yield return Goo19Picture("worker-far", City, 120f);
                yield return Teleport(GooGate);
                var there = new Outcome();
                yield return Until(() => _gfWorld.IsSceneChunkLoaded(GfChunk), 30f, there);
                int said = lines.Count;
                GooCrew.Unlearn();
                var again = new Outcome();
                yield return Until(() => GooCrew.Template, 30f, again);
                int asks = lines.Skip(said).Count(l => l.Contains("chunk is asked for"));
                Check("goo19far F6 by the plant the worker is copied by today's path", there.Ok && again.Ok && asks == 0 && !GooFetch.Held,
                      $"chunk there {there.Ok}, template {again.Ok} after {again.Seconds:F1} s, {asks} asks");
                var crew = new Outcome();
                yield return Until(() => GooCrew.Workers.Any(x => x.Object && !x.Hidden && Vector3.Distance(x.Object.transform.position, GooGate) <= 150f), 60f, crew);
                yield return Wait(5f);
                yield return SetTimeAndWait(DayTime);
                yield return Goo19Picture("worker-plant", GooGate, 150f);

                // ---- F7
                Engine.StopAll();
                yield return Wait(1f);
                var over = new Outcome();
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 60f, over);
                GooCrew.Unlearn();
                GooCrew.SourceName = "nobody";
                yield return Teleport(City);
                Puddles.Clear();
                var unloaded = new Outcome();
                yield return Until(() => Goo19Gone() && GooTrucks.Count == 0, 120f, unloaded);
                Info($"DATA goo19far F7 set up: over {over.Ok}, chunk gone {Goo19Gone()}, {GooTrucks.Count} engines left, template {(bool)GooCrew.Template}");
                kept = Goo19Kept();
                said = lines.Count;
                var old = new HashSet<GooTrucks.Made>(GooTrucks.Trucks);
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("goo19far F7 leak", false, GooEvent.LastRefusal); yield break; }
                float second = Time.time;
                var failed = new Outcome();
                yield return Until(() => GooFetch.Failed, 60f, failed);
                float gaveUp = Time.time - second;
                landed = -1f;
                float came = -1f;
                int workers = 0;
                while (Time.time - second < 300f && came < 0f && (landed < 0f || Time.time - landed < 120f))
                {
                    if (landed < 0f && GooEvent.OnGround > 0) landed = Time.time;
                    workers = Math.Max(workers, GooCrew.Count);
                    if (GooTrucks.Trucks.Any(t => t.Object && !old.Contains(t))) came = Time.time;
                    yield return Wait(0.5f);
                }
                for (int i = 0; i < 20; i++)
                {
                    workers = Math.Max(workers, GooCrew.Count);
                    yield return Wait(0.5f);
                }
                asks = lines.Skip(said).Count(l => l.Contains("chunk is asked for"));
                after = Goo19Kept();
                Check("goo19far F7 with nobody to copy the fetch fails within 60 s", failed.Ok,
                      FormattableString.Invariant($"failed {failed.Ok} at {gaveUp:F1} s, {asks} asks"));
                Check("goo19far F7 the engines then come alone", came >= 0f && landed >= 0f && came - landed <= 120f && workers == 0,
                      FormattableString.Invariant($"goo down {(landed < 0f ? -1f : landed - second):F0} s after the summon, an engine {(came < 0f || landed < 0f ? -999f : came - landed):F0} s after that, {workers} workers at most"));
                Check("goo19far F7 no chunk is held at the end", !GooFetch.Held && after == kept, $"held {GooFetch.Held}, kept before '{kept}', after '{after}'");
                Engine.StopAll();
                yield return Wait(2f);
                Check("goo19far no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                stop();
                GooCrew.SourceName = name;
                GooClean.Rate = rate;
                _gfWorld.onSceneChunkLoaded -= _gfLoaded;
                foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Grab = keys.OneHand = false; }
                patch?.Harmony.UnpatchSelf();
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // In the camera's picture, with nothing between but players and the worker itself.
        private static bool Goo19Sees(GameObject worker)
        {
            var camera = ModCameras.All.First(c => c.IsValid).Camera;
            var eye = camera.transform.position;
            var chest = worker.transform.position + Vector3.up * 1.2f;
            var view = camera.WorldToViewportPoint(chest);
            if (view.z <= 0f || view.x < 0.05f || view.x > 0.95f || view.y < 0.05f || view.y > 0.95f) return false;
            var to = chest - eye;
            foreach (var hit in Physics.RaycastAll(eye, to.normalized, to.magnitude - 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!hit.collider.GetComponentInParent<PlayerCharacter>() && !hit.collider.transform.IsChildOf(worker.transform)) return false;
            return true;
        }

        // A worker near a place from 4 m at eye height, its front a little to a side; a mopping one if there is one.
        private IEnumerator Goo19Picture(string name, Vector3 near, float within)
        {
            var w = GooCrew.Workers.Where(x => x.Object && !x.Hidden && Vector3.Distance(x.Object.transform.position, near) <= within)
                .OrderBy(x => x.State == GooCrew.State.Work ? 0 : 1).ThenBy(x => (x.Object.transform.position - near).sqrMagnitude).FirstOrDefault();
            if (w == null) { Check($"goo19far F6 a worker for {name}", false, GooCrew.Debug()); yield break; }
            var body = w.Object.transform;
            var target = body.position + Vector3.up * 0.9f;
            var eye = GooEye(body.position + Quaternion.Euler(0f, 35f, 0f) * body.forward * 4f + Vector3.up * 1.6f, body, target);
            Info($"DATA goo19far {name}: worker at {body.position}, {w.State}, eye {eye}");
            yield return GooShot(name, eye, target, 0.5f);
            Unpin();
        }
    }
}
#endif
