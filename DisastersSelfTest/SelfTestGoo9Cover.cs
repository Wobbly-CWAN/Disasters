// Part "goo9cover": the cover by distance (scratch/disasters/nuclear/plan-goo-9-landing.md 1.11), one Normal leak, about
// 7 minutes. Pictures goo9cover-1-plant, -2-out300, -3-city (the three that decide the amount), -4-street and -5-gate.
// Each step ends with one "DATA goo9cover <step> yes|no <facts>" line.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Linq;
using Disasters;
using Disasters.Goo;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // The plant's yard, the height of its gate.
        private static readonly Vector3 Goo9Plant = new Vector3((float)GooPlan.PlantX, 74f, (float)GooPlan.PlantZ);

        private void Goo9Say(string step, bool yes, string facts)
        {
            Info($"DATA goo9cover {step} {(yes ? "yes" : "no")} {facts}");
            Check($"goo9cover {step}", yes, facts);
        }

        private IEnumerator Goo9CoverSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo9cover the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            double rate = GooClean.Rate;
            HookLog(null);
            var lines = GooHear(out var stop);
            try
            {
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                GooClean.Rate = 0;
                GooEvent.Stop(false);
                yield return Teleport(GooFire);
                Puddles.Clear();
                var player = Net.LocalPlayers[0];
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);
                Disasters.Cost.Reset();
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Goo9Say("leak", false, "no leak: " + GooEvent.LastRefusal); yield break; }
                var tail = new Outcome();
                yield return Until(() => GooEvent.Live && GooEvent.Phase >= GooPhase.Tail, 300f, tail);
                yield return Wait(15f);
                Goo9Say("leak", tail.Ok && GooCover.Rules != null, $"tail {tail.Ok}, {GooCover.Since:F0} s since the blow; {GooEvent.Debug()}");

                var out_ = Goo23Flat(City - Goo9Plant).normalized;
                float cityAway = Goo23Flat(City - Goo9Plant).magnitude;
                Info($"DATA goo9cover city {City} is {cityAway:F0} m from the plant");
                // 180 m up and 60 degrees down: the middle of the view is 104 m ahead.
                var high = Vector3.up * 180f;
                yield return Goo9Picture("1-plant", GooGate, Goo9Plant + out_ * 104f + high, Goo9Plant);
                Goo9Say("tiles", GooPool.CoverTiles > 300, $"{GooPool.CoverTiles} cover tiles over the plant");
                Goo9Share("share-plant", Goo9Plant, 150f, 85);

                var away = Goo9Plant + out_ * 300f;
                yield return Goo9Picture("2-out300", OnGround(away + out_ * 104f), away + high, away + out_ * 104f);
                Goo9Share("share-300", away + out_ * 40f, 70f, 65);

                yield return Goo9Picture("3-city", City, City - out_ * 104f + high, City);
                Goo9Share("share-city", City, 150f, 35);

                var street = OnGround(City);
                Vector3 open = Vector3.forward;
                float widest = -1f;
                for (int a = 0; a < 360; a += 30)
                {
                    var way = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                    float free = Physics.Raycast(street + Vector3.up * 1.9f, way, out var wall, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        ? wall.distance : 60f;
                    if (free <= widest) continue;
                    open = way;
                    widest = free;
                }
                Info($"DATA goo9cover street at {street}, open {widest:F0} m");
                yield return Goo9Picture("4-street", street - open * 3f, street + Vector3.up * 1.9f, street + open * 14f + Vector3.up * 0.3f);

                var gate = OnGround(GooGate);
                var inwards = Goo23Flat(Goo9Plant - gate).normalized;
                var eye = GooEye(gate - inwards * 5f + Vector3.up * 2.2f, null, gate + inwards * 12f + Vector3.up * 0.5f);
                yield return Goo9Picture("5-gate", gate, eye, gate + inwards * 30f + Vector3.up * 6f);
                Unpin();

                var goo = Disasters.Cost.Of(Disasters.Cost.Slot.Goo);
                Info($"DATA goo9cover cost: goo mean {goo.Ms / Math.Max(1, goo.Calls):F3} ms, worst {Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo):F2} ms " +
                     $"(limit 4 ms), worst survey {GooCover.SurveyWorst:F2} ms, worst far survey {GooCover.FarSurveyWorst:F2} ms");
                Info($"DATA goo9cover {GooCover.Report()}");
                Info($"DATA goo9cover {GooPool.Report()}");

                Engine.StopAll();
                var cleared = new Outcome();
                yield return Until(() => GooPool.Tiles == 0 && GooPool.FarTiles == 0, 6f, cleared);
                Goo9Say("stop", cleared.Ok && Puddles.Count == 0,
                        $"{GooPool.Tiles} tiles, {GooPool.FarTiles} far tiles, {Puddles.Count} puddles after {cleared.Seconds:F1} s");
                Check("goo9cover the cover did not stop", !lines.Any(l => l.Contains("the goo's cover stops") || l.Contains("pools stop")));
                Check("goo9cover no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                stop();
                GooClean.Rate = rate;
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // The player stands under what is looked at, so that its chunks are there; the picture once no tile is owed for 2 s.
        private IEnumerator Goo9Picture(string name, Vector3 stand, Vector3 eye, Vector3 look)
        {
            Unpin();
            GooPlace(stand + Vector3.up * 1.5f, GooHeading(Goo23Flat(look - eye).normalized));
            yield return Wait(4f);
            yield return Pin(eye, look);
            float from = Time.realtimeSinceStartup, quiet = from;
            int made = GooCover.Made, far = GooCover.FarMade;
            while (Time.realtimeSinceStartup - from < 90f && (Time.realtimeSinceStartup - quiet < 2f || Time.realtimeSinceStartup - from < 6f))
            {
                yield return null;
                if (GooPool.CoverPending() == 0 && made == GooCover.Made && far == GooCover.FarMade) continue;
                made = GooCover.Made;
                far = GooCover.FarMade;
                quiet = Time.realtimeSinceStartup;
            }
            Info($"DATA goo9cover picture {name}: waited {Time.realtimeSinceStartup - from:F0} s, {GooPool.CoverPending()} still owed, " +
                 $"{GooPool.CoverTiles} near tiles, {GooPool.FarTiles} far, {GooCover.Since:F0} s since the blow, eye {eye}");
            yield return Wait(1.5f);
            yield return PinnedShot("goo9cover-" + name);
        }

        // Of 200 seeded points on solid ground or roofs where a near tile has looked, how many are under the cover.
        private void Goo9Share(string step, Vector3 middle, float radius, int want)
        {
            var random = new System.Random(20261229);
            int tried = 0, known = 0, green = 0;
            while (known < 200 && tried++ < 1200)
            {
                double a = random.NextDouble() * 2 * Math.PI, r = radius * Math.Sqrt(random.NextDouble());
                var from = new Vector3((float)(middle.x + r * Math.Cos(a)), 600f, (float)(middle.z + r * Math.Sin(a)));
                if (!Physics.Raycast(from, Vector3.down, out var hit, 700f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                if (!GooPool.CoverKnows(hit.point)) continue;
                known++;
                if (GooPool.CoverAt(hit.point, false)) green++;
            }
            double share = known > 0 ? 100.0 * green / known : 0;
            Goo9Say(step, known >= 100 && share >= want, $"{green} of {known} points green ({share:F0} %, want {want}), {tried} tried");
        }
    }
}
#endif
