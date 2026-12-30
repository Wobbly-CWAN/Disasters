// Part "goo": slice 1 of the goo leak in the game (plan-goo.md 3.1). Three leaks: watched from the plant, landing round a
// player in the city and then stopped with blobs in the air, and at the docks at night. Splat pictures are in "goosplats",
// puddles, mops and "Stop all" with mops in "goo23". The chimneys and the eruption are in SelfTestGooVolcano.cs.
// Test only, never in the mod.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Goo;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using Flying = Disasters.Goo.Flying;
using Object = UnityEngine.Object;

#if !NET6_0_OR_GREATER
namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private readonly List<float> _gooCalm = new List<float>(), _gooBusy = new List<float>();
        private bool _gooSirens;
        private string _gooPhases = "";

        // What is watched every frame of a leak: the sirens, the phases and the frame's time.
        private void GooWatch()
        {
            _gooSirens |= Sirens.Sounding;
            // A picture stalls the game: its frames and those just after it are no measure.
            if (_gooSkip > 0) _gooSkip--;
            else if (!_gooPicturing && Time.unscaledTime >= _gooSkipUntil) GooFrameTime();
            if (!GooEvent.Live) return;
            var phase = GooEvent.Phase.ToString();
            if (!_gooPhases.EndsWith(phase + " ")) _gooPhases += phase + " ";
            GooVolcanoWatch();
        }

        // A plant or city leak is watched every frame, whatever the test is doing just then.
        private bool _gooWatching;
        private Coroutine _gooWatcher;

        private IEnumerator GooWatcher()
        {
            while (true)
            {
                GooWatch();
                yield return null;
            }
        }

        private void GooWatchStart()
        {
            GooWatchStop();
            _gooWatching = true;
            _gooWatcher = StartCoroutine(GooWatcher());
        }

        private void GooWatchStop()
        {
            if (_gooWatcher != null) StopCoroutine(_gooWatcher);
            _gooWatcher = null;
            _gooWatching = false;
        }

        private void GooWatchOnce()
        {
            if (!_gooWatching) GooWatch();
        }

        // Game seconds, for what the mod counts in them.
        private static IEnumerator GooSeconds(float seconds)
        {
            float from = Time.time;
            while (Time.time - from < seconds) yield return null;
        }

        private IEnumerator GooUntil(Func<bool> done, float limit)
        {
            float from = Time.time;
            while (!done() && Time.time - from < limit)
            {
                GooWatchOnce();
                yield return null;
            }
        }

        private IEnumerator GooUntilAge(double age) => GooUntil(() => !GooEvent.Live || GooEvent.Age >= age, (float)age + 30f);

        private static Vector3 GooHip() => Character().GetHipRigidbody().position;

        private IEnumerator GooSummon(GooSize size, string what, uint seed = 1234)
        {
            _gooPhases = "";
            var player = Net.LocalPlayers[0];
            yield return GooUntil(() => GooEvent.Refusal(player) == null, 20f);
            bool begun = GooEvent.Summon(player, size, seed);
            Check($"goo {what}: summoned", begun, GooEvent.LastRefusal ?? "");
            GooWatchOnce();
        }

        private void GooLine(string what) =>
            Info($"DATA goo {what}: launched {GooEvent.Launched}, ground {GooEvent.OnGround}, water {GooEvent.OnWater}, tinted {GooHits.Tinted}, " +
                 $"knocked {GooHits.Knocked}, puffs at most {GooView.MostShown}, bursts {GooView.BurstsPlayed}, splats {GooView.SplatsBuilt}, " +
                 $"alarm peak {GooAlarm.Peak:F3}, phases {_gooPhases}; {GooView.Fallbacks}; step {Disasters.Cost.Of(Disasters.Cost.Slot.Goo).Ms / Math.Max(1, Disasters.Cost.Of(Disasters.Cost.Slot.Goo).Calls):F3} ms mean, " +
                 $"worst {Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo):F2} ms");

        private IEnumerator GooPlantLeak()
        {
            yield return Teleport(GooGate);
            // The pictures are judged for the look at full amounts: this PC is often busy with builds.
            GooErupt.Ungoverned = true;
            _gooCalm.Clear();
            yield return GooUntil(() => { _gooCalm.Add(Time.unscaledDeltaTime * 1000f); return false; }, 3f);
            _gooBusy.Clear();
            GooVolcanoReset();
            uint seed = GooSeed();
            yield return GooPrepare(seed);
            Disasters.Cost.Reset();
            GooWatchStart();
            GooSlow.Reset();
            yield return GooSummon(GooSize.Normal, "plant", seed);
            var leakPlan = GooEvent.Plan;
            yield return GooUntil(() => GooAlarm.Voices > 0, 2f);
            Check("goo plant: the alarm plays within 2 s", GooAlarm.Voices > 0, $"{GooAlarm.Voices} channels");
            yield return GooTimeline();
            // Puddles stay, so the leak goes on into the clean-up, which goo23 looks at.
            GooLine("plant");
            Info($"DATA goo plant {GooSlow.Report()}");
            Info($"DATA goo frames: calm {_gooCalm.DefaultIfEmpty().Average():F2} ms mean, {_gooCalm.DefaultIfEmpty().Max():F1} worst; " +
                 $"sputter {_gooBusy.DefaultIfEmpty().Average():F2} mean, {_gooBusy.DefaultIfEmpty().Max():F1} worst");
            Check("goo plant: warning, sputter, tail, and the clean-up by 140 s",
                  _gooPhases == "Warning Sputter Tail CleanUp " && GooEvent.Cleaning && _gooCleanAt > 0 && _gooCleanAt <= 140,
                  $"{_gooPhases}clean-up from age {_gooCleanAt:F0}");
            int planned = leakPlan == null ? 0 : leakPlan.Blobs.Count(leakPlan.Launches);
            Check("goo plant: every planned blob left", GooEvent.Launched == planned && planned > 0, $"{GooEvent.Launched} of {planned}");
            Check("goo plant: green at least 3 times", GooHits.Tinted >= 3, $"{GooHits.Tinted}");
            Check("goo plant: the town sirens stayed silent", !_gooSirens);
            GooWatchStop();
            GooEvent.Stop(false);
            GooErupt.Ungoverned = false;
            yield return GooAsBefore();
        }

        private IEnumerator GooCityLeak()
        {
            yield return GooGroundReady();
            GooErupt.Ungoverned = true;
            Vector3 road = _gooGround.Road, way = _gooGround.Way;
            GooPlace(road + Vector3.up * 1.2f, GooHeading(way));
            yield return Wait(4f);
            Disasters.Cost.Reset();
            GooWatchStart();
            yield return GooSummon(GooSize.Normal, "city");
            yield return Wait(3f);
            GooCityAlarm();
            yield return GooUntilAge(38);
            var eye = GooCityCamera(GooHip());
            yield return Pin(eye, GooCityLook);
            // Every 4 s, and the blow, the biggest burst after it and the column once it has risen.
            var bursts = GooEvent.Plan.Bursts;
            double blow = bursts[0].Time;
            double big = bursts.Where(b => b.Time > blow + 5 && b.Time < 68).OrderByDescending(b => b.Blobs).Select(b => b.Time)
                .DefaultIfEmpty(blow + 8).First();
            var shots = new List<(double Age, string Name)> { (blow + 1.8, "goo-city-blow"), (big + 1.2, "goo8-city-arcs"), (blow + 10, "goo8-far") };
            foreach (var other in new[] { (Age: blow + 18, Name: "goo-city-column") }
                         .Concat(Enumerable.Range(1, 9).Select(i => (Age: 38.0 + 4 * (i - 1), Name: $"goo-city-{i:00}"))))
                if (shots.All(s => Math.Abs(s.Age - other.Age) >= GooApart)) shots.Add(other);
            shots = shots.OrderBy(x => x.Age).ToList();
            bool stood = false;
            foreach (var shot in shots)
            {
                yield return GooUntil(() => !GooEvent.Live || GooEvent.Age >= shot.Age
                    || !stood && GooEvent.Age > blow + 18.5 && GooEvent.Flights.Any(f => Ringed(f, road)), 40f);
                var ringed = stood || GooEvent.Age <= blow + 18.5 ? null : GooEvent.Flights.FirstOrDefault(f => Ringed(f, road));
                if (ringed != null)
                {
                    stood = true;
                    yield return GooStandUnder(ringed);
                }
                yield return GooUntilAge(shot.Age);
                yield return GooPicture("city", eye, GooCityLook, shot.Name);
            }
            _gooSpan = null;
            Info($"DATA goo city frame spans (ms): {GooFrames("city")}");
            Unpin();
            if (!stood) Info("DATA goo city: no ring near this seed");

            // Stopped while blobs still fly, once enough have landed.
            yield return GooUntil(() => !GooEvent.Sputtering || GooEvent.OnGround >= 20 && GooEvent.Flights.Count > 0, 90f);
            // Read while the view still lives.
            GooWatchStop();
            GooEvent.Plug();
            GooErupt.Ungoverned = false;
            GooLine("city");
            Check("goo city: at least 20 landings on the ground", GooEvent.OnGround >= 20, $"{GooEvent.OnGround}");
            yield return GooStopped();
        }

        // Before the first gurgle: the loudest speaker at what the curve gives the nearest one, from where the camera is.
        private void GooCityAlarm()
        {
            var eye = ModCameras.All.First(c => c.IsValid).Camera.transform.position;
            var away = GooPlan.Speakers.Select(s => Vector3.Distance(eye, new Vector3((float)s.X, (float)s.Y, (float)s.Z))).ToList();
            var gains = away.Select(d => GooPlan.AlarmGain(d)).ToList();
            double there = GooAlarm.Full * gains.Max() * GooPlan.AlarmScale(gains) * Disasters.Tuning.Sirens;
            Check("goo city: the alarm clearly heard in the city", GooAlarm.Level > 0.02f && Math.Abs(GooAlarm.Level - there) <= 0.15 * there,
                  $"{GooAlarm.Level:F4}, {there:F4} expected at {away.Min():F0} m");
        }

        private IEnumerator GooStopped()
        {
            Info($"DATA goo stopped at age {GooEvent.Age:F0}: {GooEvent.Flights.Count} flying, {Puddles.Count} puddles, " +
                 $"{GooErupt.Alive} bits, {GooSkins().Count} skins");
            Engine.StopAll();
            yield return Frames(2);
            Check("goo stopped: not live and nothing flying", !GooEvent.Live && GooEvent.Flights.Count == 0, $"{GooEvent.Flights.Count} flying");
            Check("goo stopped: no alarm channel", GooAlarm.Voices == 0, $"{GooAlarm.Voices}");
            yield return GooSeconds(2f);
            Check("goo stopped: no bit of the eruption and no skin 2 s after", GooErupt.Alive == 0 && GooSkins().Count == 0,
                  $"{GooErupt.Alive} bits, {GooSkins().Count} skins");
            yield return GooSeconds(1.5f);
            Check("goo stopped: the puddles have sunk after 3.5 s", Puddles.Count == 0, $"{Puddles.Count}");
            // Then the rest shrinks away, as with no puddles.
            yield return GooSeconds(1.5f);
            var left = Object.FindObjectsOfType<GameObject>().Where(o => o.name.StartsWith("Disasters goo")).Select(o => o.name).ToList();
            Check("goo stopped: no object of it left", left.Count == 0, $"{left.Count}: {string.Join(", ", left.Distinct().Take(6))}");
        }

        private static bool Ringed(Flying f, Vector3 near) =>
            f.Kind == Disasters.Goo.Landing.Ground && f.Flight - (GooEvent.Age - f.Launched) <= GooPlan.RingTime
            && f.Flight - (GooEvent.Age - f.Launched) > 1.0 && (f.To - near).magnitude < 60f;

        private IEnumerator GooStandUnder(Flying blob)
        {
            int before = GooHits.Knocked;
            GooPlace(blob.To + new Vector3(0.6f, 1.2f, 0f), 0f);
            yield return Wait(0.3f);
            var at = GooHip();
            yield return GooUntil(() => GooHits.Knocked > before || !GooEvent.Flights.Contains(blob), 6f);
            yield return Wait(1.5f);
            float moved = Vector3.ProjectOnPlane(GooHip() - at, Vector3.up).magnitude;
            // The blob's splat stays as a puddle and would keep them green: taken away as it lands, here and below.
            Check("goo city: standing under the ring knocks over", GooHits.Knocked > before, $"{GooHits.Knocked - before}");
            Check("goo city: thrown 2 to 8 m", moved >= 2f && moved <= 8f, $"{moved:F1} m");
            var ragdoll = Character().GetRagdollController();
            KeysOf(0).Jump = true;
            yield return GooDry(1f);
            KeysOf(0).Jump = false;
            yield return GooDry(5f);
            Check("goo city: up again 6 s after jump", !ragdoll.IsKnockedout());
            yield return GooDry(7f);
            var colour = Character().GetPlayerCharacterCustomize().GetCharacterColor();
            Check("goo city: the green is gone 7 s later", !(colour.g > 0.9f && colour.r < 0.5f), $"{colour}");
        }

        private IEnumerator GooDry(float seconds) => GooUntil(() => { Puddles.Clear(); return false; }, seconds);

        private IEnumerator GooDocksLeak()
        {
            yield return SetTimeAndWait(NightTime);
            yield return Teleport(GooDocks);
            yield return Wait(4f);
            Disasters.Cost.Reset();
            yield return GooSummon(GooSize.Small, "docks");
            // The eruption by night first, from far enough to see it whole.
            var wide = GooWideCamera();
            var wideLook = new Vector3(-765f, 200f, -300f);
            double blow = GooEvent.Plan.Bursts[0].Time;
            yield return GooUntilAge(blow - 2);
            yield return Pin(wide, wideLook);
            yield return GooUntilAge(blow + 1.8);
            yield return GooPicture(null, wide, wideLook, "goo-night-blow");
            yield return GooUntilAge(60);
            yield return GooPicture(null, wide, wideLook, "goo-night");
            Unpin();
            yield return GooUntil(() => !GooEvent.Live || GooView.SlicksLying > 0 || GooEvent.Age >= 70, 100f);
            var at = GooHip();
            var sea = GooEvent.Flights.Where(f => f.Kind == Disasters.Goo.Landing.Water).OrderBy(f => (f.To - at).sqrMagnitude).Select(f => (Vector3?)f.To).FirstOrDefault();
            for (int i = 1; i <= 4; i++)
            {
                var toward = sea ?? at + Character().GetPlayerRotation() * Vector3.forward * 20f;
                yield return Pin(GooEye(at + Vector3.up * 9f + Vector3.ProjectOnPlane(at - toward, Vector3.up).normalized * 8f, null,
                                        toward + Vector3.up * 0.5f), toward);
                yield return Wait(2f);
                yield return PinnedShot($"goo-docks-{i:00}");
                if (i == 1) Info($"DATA goo docks slicks lying {GooView.SlicksLying}");
            }
            Unpin();
            yield return GooUntil(() => !GooEvent.Live || GooEvent.OnWater > 0 && GooView.SlicksLying > 0, 40f);
            Check("goo docks: a landing on water with a slick", GooEvent.OnWater > 0 && GooView.SlicksLying > 0,
                  $"{GooEvent.OnWater} on water, {GooView.SlicksLying} slicks");
            GooLine("docks");
            GooEvent.Stop(false);
            yield return SetTimeAndWait(DayTime);
        }

        private IEnumerator GooSection() => GooRun(GooPlantLeak, GooCityLeak, GooDocksLeak);
        private IEnumerator GooPlantSection() => GooRun(GooPlantLeak);
        private IEnumerator GooCitySection() => GooRun(GooCityLeak);

        // Some of the leaks, with what they all need set up round them.
        private IEnumerator GooRun(params Func<IEnumerator>[] leaks)
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            PatchGroup patch = null;
            _gooSirens = false;
            GooSounds.ResetCounts();
            _gooWide = null;
            GooVolcanoReset();
            HookLog(null);
            try
            {
                patch = ModPatches.Group(this, "test goo keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goo the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                foreach (var leak in leaks)
                {
                    yield return leak();
                    Unpin();
                }
                Check("goo no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                _gooSpan = null;
                _gooPicturing = false;
                GooWatchStop();
                foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Jump = keys.Grab = keys.OneHand = false; }
                patch?.Harmony.UnpatchSelf();
                Info($"DATA goo sounds {GooSounds.Report()}");
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }
    }
}
#endif
