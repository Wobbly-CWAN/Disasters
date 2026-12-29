// Part "goo": slice 1 of the goo leak in the game (plan-goo.md 3.1). Four leaks: watched from the plant, landing round a
// player in the city, at the docks at night, and one stopped. Test only, never in the mod.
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
            if (!GooEvent.Live) return;
            var phase = GooEvent.Phase.ToString();
            if (!_gooPhases.EndsWith(phase + " ")) _gooPhases += phase + " ";
            if (GooEvent.Phase == GooPhase.Sputter) _gooBusy.Add(Time.unscaledDeltaTime * 1000f);
        }

        private IEnumerator GooUntil(Func<bool> done, float limit)
        {
            float from = Time.time;
            while (!done() && Time.time - from < limit)
            {
                GooWatch();
                yield return null;
            }
        }

        private IEnumerator GooUntilAge(double age) => GooUntil(() => !GooEvent.Live || GooEvent.Age >= age, (float)age + 30f);

        private static Vector3 GooHip() => Character().GetHipRigidbody().position;

        private IEnumerator GooSummon(GooSize size, string what)
        {
            _gooPhases = "";
            var player = Net.LocalPlayers[0];
            yield return GooUntil(() => GooEvent.Refusal(player) == null, 20f);
            bool begun = GooEvent.Summon(player, size, 1234);
            Check($"goo {what}: summoned", begun, GooEvent.LastRefusal ?? "");
            GooWatch();
        }

        private void GooLine(string what) =>
            Info($"DATA goo {what}: launched {GooEvent.Launched}, ground {GooEvent.OnGround}, water {GooEvent.OnWater}, tinted {GooHits.Tinted}, " +
                 $"knocked {GooHits.Knocked}, puffs at most {GooView.MostShown}, bursts {GooView.BurstsPlayed}, splats {GooView.SplatsBuilt}, " +
                 $"alarm peak {GooAlarm.Peak:F3}, phases {_gooPhases}; {GooView.Fallbacks}; step {Disasters.Cost.Of(Disasters.Cost.Slot.Goo).Ms / Math.Max(1, Disasters.Cost.Of(Disasters.Cost.Slot.Goo).Calls):F3} ms mean, " +
                 $"worst {Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo):F2} ms");

        private IEnumerator GooPlantLeak()
        {
            yield return Teleport(GooGate);
            _gooCalm.Clear();
            yield return GooUntil(() => { _gooCalm.Add(Time.unscaledDeltaTime * 1000f); return false; }, 3f);
            _gooBusy.Clear();
            Disasters.Cost.Reset();
            yield return GooSummon(GooSize.Normal, "plant");
            yield return GooUntil(() => GooAlarm.Voices > 0, 2f);
            Check("goo plant: the alarm plays within 2 s", GooAlarm.Voices > 0, $"{GooAlarm.Voices} channels");
            yield return Pin(new Vector3(-700f, 120f, -200f), new Vector3(-770f, 130f, -300f));
            bool alarmChecked = false;
            for (int i = 1; i <= 35; i++)
            {
                yield return GooUntilAge(i * 2);
                if (!alarmChecked && GooEvent.Age >= 34)
                {
                    alarmChecked = true;
                    Check("goo plant: the alarm has stopped 3 s after 30 s", GooAlarm.Voices == 0, $"{GooAlarm.Voices} channels at {GooEvent.Age:F0} s");
                }
                yield return PinnedShot($"goo-plant-{i:00}");
            }
            Unpin();
            yield return GooUntil(() => !GooEvent.Live, 80f);
            GooLine("plant");
            Info($"DATA goo frames: calm {_gooCalm.DefaultIfEmpty().Average():F2} ms mean, {_gooCalm.DefaultIfEmpty().Max():F1} worst; " +
                 $"sputter {_gooBusy.DefaultIfEmpty().Average():F2} mean, {_gooBusy.DefaultIfEmpty().Max():F1} worst");
            Check("goo plant: warning, sputter, tail, and over by 140 s", _gooPhases == "Warning Sputter Tail " && !GooEvent.Live && GooEvent.Age <= 140,
                  $"{_gooPhases}age {GooEvent.Age:F0}");
            Check("goo plant: 42 blobs left", GooEvent.Launched == 42, $"{GooEvent.Launched}");
            Check("goo plant: green at least 3 times", GooHits.Tinted >= 3, $"{GooHits.Tinted}");
            Check("goo plant: the town sirens stayed silent", !_gooSirens);
        }

        private IEnumerator GooCityLeak()
        {
            yield return Teleport(GooFire);
            if (!GooFindRoad(GooFire, out var road, out var way))
            {
                road = OnGround(GooFire);
                way = Vector3.forward;
            }
            GooPlace(road + Vector3.up * 1.2f, GooHeading(way));
            yield return Wait(4f);
            Disasters.Cost.Reset();
            yield return GooSummon(GooSize.Normal, "city");
            yield return Wait(3f);
            Check("goo city: the alarm barely heard", GooAlarm.Level < 0.01f, $"{GooAlarm.Level:F4}");
            yield return GooUntilAge(38);
            var above = GooHip() + Vector3.up * 25f;
            yield return Pin(above, new Vector3(-760f, 150f, -290f));
            bool stood = false;
            for (int i = 1; i <= 17; i++)
            {
                double next = 38 + 2 * (i - 1);
                yield return GooUntil(() => !GooEvent.Live || GooEvent.Age >= next
                    || !stood && GooEvent.Flights.Any(f => Ringed(f, road)), 40f);
                var ringed = stood ? null : GooEvent.Flights.FirstOrDefault(f => Ringed(f, road));
                if (ringed != null)
                {
                    stood = true;
                    yield return GooStandUnder(ringed);
                }
                yield return GooUntilAge(next);
                yield return PinnedShot($"goo-city-{i:00}");
            }
            Unpin();
            Check("goo city: a ring came within 60 m to stand under", stood);

            // Nothing more leaves; the four forced landings come while the last ones still fly.
            GooEvent.Plug();
            GooPlace(road + Vector3.up * 1.2f, GooHeading(way));
            yield return Wait(1f);
            yield return GooForced(road, way);
            yield return GooUntil(() => !GooEvent.Live, 30f);
            GooLine("city");
            Check("goo city: at least 20 landings on the ground", GooEvent.OnGround >= 20, $"{GooEvent.OnGround}");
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
            Check("goo city: standing under the ring knocks over", GooHits.Knocked > before, $"{GooHits.Knocked - before}");
            Check("goo city: thrown 2 to 8 m", moved >= 2f && moved <= 8f, $"{moved:F1} m");
            var ragdoll = Character().GetRagdollController();
            KeysOf(0).Jump = true;
            yield return Wait(1f);
            KeysOf(0).Jump = false;
            yield return Wait(5f);
            Check("goo city: up again 6 s after jump", !ragdoll.IsKnockedout());
            yield return Wait(7f);
            var colour = Character().GetPlayerCharacterCustomize().GetCharacterColor();
            Check("goo city: the green is gone 7 s later", !(colour.g > 0.9f && colour.r < 0.5f), $"{colour}");
        }

        private static void GooForce(Vector3 to, Vector3 normal, Vector3 travel, int index)
        {
            var blob = GooEvent.Plan.Blobs[index];
            GooEvent.Land(new Flying { Blob = blob, From = to - travel.normalized * 30f + Vector3.up * 30f, To = to, Normal = normal,
                                       Flight = 8, Launched = GooEvent.Age - 8, Kind = Disasters.Goo.Landing.Ground });
        }

        private IEnumerator GooForced(Vector3 road, Vector3 way)
        {
            var side = Vector3.Cross(Vector3.up, way).normalized;
            var names = new[] { "road", "kerb", "slope", "wall" };
            var spots = new (bool There, Vector3 At, Vector3 Normal)[4];
            if (GooDown(road + way * 3f + Vector3.up * 4f, out var on)) spots[0] = (true, on.point, on.normal);
            if (GooKerb(road, way, out var kerb)) spots[1] = (true, kerb, Vector3.up);
            for (int a = 0; a < 360 && !spots[2].There; a += 15)
                for (float r = 6f; r <= 200f && !spots[2].There; r += 3f)
                    if (GooDown(road + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r + Vector3.up * 8f, out var hill)
                        && hill.normal.y > 0.8f && hill.normal.y < 0.95f) spots[2] = (true, hill.point, hill.normal);
            if (GooHouse(road + way * 10f, out var foot, out var out_)) spots[3] = (true, foot + Vector3.up * 1.5f, out_);
            var places = new List<(string Name, Vector3 At, Vector3 Normal, Vector3 Eye)>();
            for (int i = 0; i < 4; i++)
            {
                Check($"goo forced: a place for the {names[i]} splat", spots[i].There);
                if (!spots[i].There) continue;
                var (_, at, normal) = spots[i];
                var back = i == 3 ? normal : -way;
                places.Add((names[i], at, normal, at + back * 5f + Vector3.up * 3f + (i == 3 ? Vector3.zero : side * 1.5f)));
            }
            int index = 0;
            foreach (var place in places)
            {
                if (!GooEvent.Live) break;
                GooForce(place.At, place.Normal, place.Name == "wall" ? -place.Normal : way, index++);
            }
            float landed = Time.time;
            yield return Wait(2f);
            foreach (var place in places)
            {
                yield return GooShot($"goo-splat-{place.Name}", place.Eye, place.At, 0.5f);
                Unpin();
            }
            if (places.Count == 0) yield break;
            var gone = places[0];
            for (int i = 1; i <= 4; i++)
            {
                float then = landed + 45f + 3.5f * i - 1f;
                yield return Pin(gone.Eye, gone.At);
                yield return GooUntil(() => Time.time >= then, 60f);
                yield return PinnedShot($"goo-splat-gone-{i}");
            }
            Unpin();
        }

        private IEnumerator GooDocksLeak()
        {
            yield return SetTimeAndWait(NightTime);
            yield return Teleport(GooDocks);
            yield return Wait(4f);
            Disasters.Cost.Reset();
            yield return GooSummon(GooSize.Small, "docks");
            yield return GooUntil(() => !GooEvent.Live || GooView.SlicksLying > 0 || GooEvent.Age >= 70, 100f);
            var at = GooHip();
            var sea = GooEvent.Flights.Where(f => f.Kind == Disasters.Goo.Landing.Water).OrderBy(f => (f.To - at).sqrMagnitude).Select(f => (Vector3?)f.To).FirstOrDefault();
            for (int i = 1; i <= 4; i++)
            {
                var toward = sea ?? at + Character().GetPlayerRotation() * Vector3.forward * 20f;
                yield return Pin(at + Vector3.up * 9f + Vector3.ProjectOnPlane(at - toward, Vector3.up).normalized * 8f, toward);
                yield return Wait(2f);
                yield return PinnedShot($"goo-docks-{i:00}");
                if (i == 1) Info($"DATA goo docks slicks lying {GooView.SlicksLying}");
            }
            yield return GooUntilAge(60);
            yield return Pin(at + Vector3.up * 6f, new Vector3(-760f, 150f, -290f));
            yield return Wait(0.5f);
            yield return PinnedShot("goo-night");
            Unpin();
            yield return GooUntil(() => !GooEvent.Live || GooEvent.OnWater > 0 && GooView.SlicksLying > 0, 40f);
            Check("goo docks: a landing on water with a slick", GooEvent.OnWater > 0 && GooView.SlicksLying > 0,
                  $"{GooEvent.OnWater} on water, {GooView.SlicksLying} slicks");
            GooLine("docks");
            GooEvent.Stop(false);
            yield return SetTimeAndWait(DayTime);
        }

        private IEnumerator GooStopped()
        {
            yield return Teleport(GooFire);
            yield return GooSummon(GooSize.Normal, "stopped");
            yield return GooUntilAge(55);
            Engine.StopAll();
            yield return Wait(1.5f);
            var left = Object.FindObjectsOfType<GameObject>().Count(o => o.name.StartsWith("Disasters goo"));
            Check("goo stopped: not live and nothing flying", !GooEvent.Live && GooEvent.Flights.Count == 0, $"{GooEvent.Flights.Count} flying");
            Check("goo stopped: no alarm channel", GooAlarm.Voices == 0, $"{GooAlarm.Voices}");
            Check("goo stopped: no object of it left", left == 0, $"{left}");
        }

        private IEnumerator GooSection()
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
            HookLog(null);
            try
            {
                patch = ModPatches.Group(this, "test goo keys", g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goo the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                yield return GooPlantLeak();
                Unpin();
                yield return GooCityLeak();
                Unpin();
                yield return GooDocksLeak();
                Unpin();
                yield return GooStopped();
                Check("goo no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Jump = keys.Grab = keys.OneHand = false; }
                patch?.Harmony.UnpatchSelf();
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
