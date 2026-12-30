// Part "goo15land": everything thrown lands as goo (scratch/disasters/nuclear/goocover/plan-land2.md 6), three Normal
// leaks of one seed, about 10 minutes. Pictures goo15land-1-plant-{03,08,burst,20}, -2-close-{gob,hit,spread,out,mesh},
// -3-city-{12,30,60,end}, -3-street-{1,2,3}, -3-car, -4-out300-{12,30,60,end}, -5-shore. Per leak one "DATA goo15land
// <leak>" line with the landings and checks 1 to 9. Landings on walls are not in it.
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
        private IEnumerator Goo15LandSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo15land the weathers and the looks are there", w != null && looks.Ok);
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
                var out_ = Goo23Flat(City - Goo9Plant).normalized;
                var high = Vector3.up * 180f;
                var away = Goo9Plant + out_ * 300f;
                yield return Goo15Rings(out_);
                yield return Goo15Leak("1-plant", GooGate, Goo9Plant + out_ * 104f + high, Goo9Plant, Goo9Plant, new[] { 3, 8, 20 }, true);
                yield return Goo15Leak("3-city", City, City - out_ * 104f + high, City, City, new[] { 12, 30, 60 }, false);
                yield return Goo15Leak("4-out300", OnGround(away + out_ * 104f), away + high, away + out_ * 104f, away + out_ * 40f, new[] { 12, 30, 60 }, false);
                Check("goo15land the cover did not stop", !lines.Any(l => l.Contains("the goo's cover stops") || l.Contains("pools stop") || l.Contains("without its eruption")));
                Check("goo15land no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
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

        // fix-6 F7: 40 m from the chimneys, the things coming down near the player have their rings.
        private IEnumerator Goo15Rings(Vector3 out_)
        {
            GooEvent.Stop(false);
            Unpin();
            yield return Teleport(GooFire);
            Puddles.Clear();
            var player = Net.LocalPlayers[0];
            yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 40f);
            if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("goo15land rings leak", false, GooEvent.LastRefusal); yield break; }
            var stand = OnGround(Goo9Plant + out_ * 40f);
            GooPlace(stand + Vector3.up * 1.5f, GooHeading(-out_));
            yield return Wait(4f);
            GooView.LanderRings = GooView.MostRingsShown = 0;
            var shown = new Outcome();
            yield return Until(() => GooView.LanderRings > 0, 90f, shown);
            float left = GooView.FirstLanderLeft, away = 0f;
            if (shown.Ok)
            {
                var at = GooView.FirstLanderAt;
                away = Goo16Flat(at, Character().GetPlayerPosition());
                var back = Goo23Flat(Character().GetPlayerPosition() - at).normalized;
                if (back == Vector3.zero) back = out_;
                yield return Pin(at + back * 9f + Vector3.up * 6f, at);
                yield return PinnedShot("ring-lander");
                Unpin();
                GooPlace(stand + Vector3.up * 1.5f, GooHeading(-out_));
            }
            float blow = Time.time;
            yield return Until(() => Time.time - blow > 20f, 30f);
            Check("goo15land F7 things coming down near a player have rings, 8 at most",
                  shown.Ok && left <= 3.2f && away <= 27f && GooView.MostRingsShown <= 8,
                  FormattableString.Invariant($"{GooView.LanderRings} ring frames, the first {away:F0} m from the player with {left:F1} s to go, {GooView.MostRingsShown} rings at once at most"));
            Engine.StopAll();
            var cleared = new Outcome();
            yield return Until(() => !GooEvent.Live && GooPool.Tiles == 0 && GooPool.FarTiles == 0, 10f, cleared);
        }

        // One leak seen from one camera: the pictures at so many seconds after the blow, then the end and its checks.
        private IEnumerator Goo15Leak(string name, Vector3 stand, Vector3 eye, Vector3 look, Vector3 middle, int[] moments, bool plant)
        {
            GooEvent.Stop(false);
            Unpin();
            yield return Teleport(GooFire);
            Puddles.Clear();
            var player = Net.LocalPlayers[0];
            yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 40f);
            Disasters.Cost.Reset();
            bool city = name == "3-city";
            var plan = new GooPlan(4321u, GooSize.Normal);
            if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check($"goo15land {name} leak", false, GooEvent.LastRefusal); yield break; }
            GooPlace(stand + Vector3.up * 1.5f, GooHeading(Goo23Flat(look - eye).normalized));
            yield return Wait(4f);
            yield return Pin(eye, look);
            if (city)
            {
                yield return Goo15Street(stand, look);
                yield return Pin(eye, look);
            }
            for (int i = 0; i < moments.Length; i++)
            {
                if (plant && i == 2)
                {
                    yield return Goo15Burst(plan);
                    yield return Goo15Close(stand);
                    yield return Pin(eye, look);
                }
                if (city && i == 1)
                {
                    yield return Goo15Car(stand);
                    yield return Pin(eye, look);
                }
                int at = moments[i];
                var there = new Outcome();
                yield return Until(() => GooCover.Since >= at, 150f, there);
                Info($"DATA goo15land {name} picture at blow + {GooCover.Since:F1} s: {GooPool.CoverTiles} tiles, {GooPool.CoverPending()} owed; {GooErupt.Landings()}");
                yield return Shot($"goo15land-{name}-{at:00}");
            }
            if (plant)
            {
                var wet = new Outcome();
                yield return Until(() => GooView.SlickLying(out _), 40f, wet);
                if (GooView.SlickLying(out var slick))
                {
                    var from = slick - Goo23Flat(slick - Goo9Plant).normalized * 22f + Vector3.up * 14f;
                    yield return Pin(from, slick);
                    yield return Wait(1f);
                    Info($"DATA goo15land slick at {slick}, {GooView.SlicksLying} lying");
                    yield return Shot("goo15land-5-shore");
                    yield return Pin(eye, look);
                }
                else Info("DATA goo15land picture 5-shore skipped: no slick was met near the plant");
            }
            var done = new Outcome();
            yield return Until(() => GooEvent.Live && GooEvent.Phase >= GooPhase.Tail && GooCover.Lands != null
                                     && GooCover.Since >= GooCover.Lands.End + 18, 300f, done);
            yield return Wait(8f);
            yield return Until(() => GooPool.CoverPending() == 0, 30f);
            if (!plant) yield return Shot($"goo15land-{name}-end");
            Goo15Judge(name, middle, done.Ok);
            Engine.StopAll();
            var cleared = new Outcome();
            yield return Until(() => !GooEvent.Live && GooPool.Tiles == 0 && GooPool.FarTiles == 0, 10f, cleared);
        }

        // Half a second after the kick of the first later burst of four blobs or more, from where the camera is.
        private IEnumerator Goo15Burst(GooPlan plan)
        {
            var bursts = plan.Bursts;
            int first = 1;
            while (first < bursts.Count && bursts[first].Blobs < 4) first++;
            if (first >= bursts.Count)
            {
                Info("DATA goo15land picture 1-plant-burst skipped: no later burst of four");
                yield break;
            }
            double at = bursts[first].Time - bursts[0].Time + 0.5;
            if (GooCover.Since > at + 0.5) Info($"DATA goo15land picture 1-plant-burst is late: the burst was at {at - 0.5:F1}");
            var there = new Outcome();
            yield return Until(() => GooCover.Since >= at, 60f, there);
            Info($"DATA goo15land burst {first} of {bursts[first].Blobs} blobs, picture at blow + {GooCover.Since:F1} s: {GooErupt.Landings()}");
            yield return Shot("goo15land-1-plant-burst");
        }

        // One thing from the plant coming down on bare ground near the camera's stand, from 8 m: the gob, the hit, the balls
        // going out, the cluster.
        private IEnumerator Goo15Close(Vector3 stand)
        {
            yield return Pin(stand + Vector3.up * 2f, Goo9Plant);
            yield return Wait(2f);
            Vector3 at = default;
            double arrive = 0;
            var met = new Outcome();
            yield return Until(() => GooPool.CoverComingBare(stand, 20f, 60f, 3, 8, true, out at, out arrive), 20f, met);
            if (!met.Ok)
            {
                Info("DATA goo15land picture 2-close skipped: no thing coming down on bare ground was met near the stand");
                yield break;
            }
            var back = Goo23Flat(stand - at).normalized;
            var eye = GooEye(at + back * 7f + Vector3.up * 4f, null, at + Vector3.up * 0.4f);
            yield return Pin(eye, at + Vector3.up * 1f);
            int pops = GooErupt.Pops;
            Info($"DATA goo15land close-up of {at}, lands at blow + {arrive:F1} s, pinned at {GooCover.Since:F1}");
            yield return Until(() => GooCover.Since >= arrive - 0.4, 12f);
            Info($"DATA goo15land close-up gob at landing + {GooCover.Since - arrive:F2} s");
            yield return Shot("goo15land-2-close-gob");
            yield return Until(() => GooCover.Since >= arrive + 0.05, 10f);
            Info($"DATA goo15land close-up hit at landing + {GooCover.Since - arrive:F2} s");
            yield return Shot("goo15land-2-close-hit");
            yield return Until(() => GooCover.Since >= arrive + 0.25, 10f);
            Info($"DATA goo15land close-up spread at landing + {GooCover.Since - arrive:F2} s");
            yield return Shot("goo15land-2-close-spread");
            yield return Until(() => GooCover.Since >= arrive + 0.2, 10f);
            Info($"DATA goo15land close-up out at landing + {GooCover.Since - arrive:F2} s");
            yield return Shot("goo15land-2-close-out");
            yield return Until(() => GooCover.Since >= arrive + 1.2, 10f);
            Info($"DATA goo15land close-up mesh at landing + {GooCover.Since - arrive:F2} s");
            yield return Shot("goo15land-2-close-mesh");
            Info($"DATA goo15land close-up: {GooErupt.Pops - pops} balls made meanwhile (fewest a landing {GooErupt.PopFewest}, widest {GooErupt.BallMetres:F2} m, {GooErupt.BallWidest:F1} degrees), {GooErupt.PopsUnseen} gone unseen in all");
        }

        // The city at eye level as the first things come down.
        private IEnumerator Goo15Street(Vector3 stand, Vector3 look)
        {
            var eye = OnGround(stand) + Vector3.up * 1.7f;
            var toward = eye + Goo23Flat(Goo9Plant - eye).normalized * 20f + Vector3.up * 3f;
            yield return Pin(eye, toward);
            Vector3 at = default;
            double arrive = 0;
            var met = new Outcome();
            yield return Until(() => GooPool.CoverComingBare(eye, 0f, 40f, 0.2, 3, false, out at, out arrive), 90f, met);
            if (!met.Ok)
            {
                Info("DATA goo15land pictures 3-street skipped: nothing was met coming down within 40 m");
                yield break;
            }
            yield return Pin(eye, at + Vector3.up * 2f);
            Info($"DATA goo15land street at {eye}: first thing at {at}, lands at blow + {arrive:F1} s");
            for (int i = 1; i <= 3; i++)
            {
                double when = arrive + 0.5 * (i - 1);
                yield return Until(() => GooCover.Since >= when, 10f);
                yield return Shot($"goo15land-3-street-{i}");
            }
        }

        // Something parked where a thing is due, seen from beside it.
        private IEnumerator Goo15Car(Vector3 stand)
        {
            var eye = OnGround(stand) + Vector3.up * 1.7f;
            yield return Pin(eye, eye + Goo23Flat(Goo9Plant - eye).normalized * 20f);
            yield return Wait(1f);
            Vector3 at = default;
            double arrive = 0;
            var due = new Outcome();
            yield return Until(() => GooPool.CoverComingBare(eye, 8f, 40f, 4, 10, false, out at, out arrive), 15f, due);
            if (!due.Ok)
            {
                Info("DATA goo15land picture 3-car skipped: no site due in 4 to 10 s was met within 40 m");
                yield break;
            }
            GameObject engine = null;
            if (!Spawned.Make("c5c0efc7cfbdb8445bec8e1c3195b4a7", at + Vector3.up * 0.6f, Quaternion.LookRotation(Goo23Flat(at - eye).normalized),
                              made => engine = made))
            {
                Info("DATA goo15land picture 3-car skipped: no engine can be made");
                yield break;
            }
            int before = GooErupt.OnCar;
            yield return Pin(GooEye(at + Goo23Flat(eye - at).normalized * 10f + Vector3.up * 5f, null, at + Vector3.up * 3f), at + Vector3.up * 2f);
            yield return Until(() => GooCover.Since >= arrive + 1, 20f);
            yield return Shot("goo15land-3-car");
            Info($"DATA goo15land car at {at}: engine there {engine != null}, {GooErupt.OnCar - before} splats on cars since it was made");
            if (engine) Spawned.Remove(engine);
        }

        private void Goo15Judge(string name, Vector3 middle, bool ended)
        {
            GooPool.CoverLandState(out int tiles, out int unlanded);
            Goo9Drawn(middle, 150f, out _, out _, out _, out int green, out int known);
            Info($"DATA goo15land {name} {GooErupt.Landings()}");
            Info($"DATA goo15land {name} {GooCover.Report()}");
            Info($"DATA goo15land {name} drawn green {green} of {known} points; {tiles} tiles, {unlanded} not wholly landed; governor {GooErupt.Governor:F2}");
            int splats = GooErupt.OnSite + GooErupt.InGoo + GooErupt.OnFar + GooErupt.FarSoon + GooErupt.OnSlick + GooErupt.OnWall;
            Check($"goo15land {name} 1 everything that reached a surface made a splat", ended && GooErupt.Reached > 0 && GooErupt.Reached == splats
                  && GooErupt.Aged == 0 && GooErupt.Fell == 0, $"reached {GooErupt.Reached}, splats {splats}, aged {GooErupt.Aged}, fell {GooErupt.Fell}");
            Check($"goo15land {name} 2 the goo is there two frames after", GooErupt.Looked > 0 && GooErupt.Unsplatted == 0,
                  $"{GooErupt.Unsplatted} missing of {GooErupt.Looked}");
            Check($"goo15land {name} 3 every blob left goo", GooEvent.Landed > 0 && GooEvent.Landed == GooEvent.Marked,
                  $"{GooEvent.Marked} of {GooEvent.Landed}");
            Check($"goo15land {name} 4 at the end every site with pieces has landed", tiles > 0 && unlanded == 0, $"{unlanded} of {tiles} tiles");
            int thrown = GooErupt.Reached + GooErupt.Sprayed;
            double sprayed = thrown > 0 ? (double)GooErupt.Sprayed / thrown : 1;
            Check($"goo15land {name} 5 under a tenth sprayed", sprayed < 0.10,
                  $"{100 * sprayed:F1} %: bare {GooErupt.NoneBare}, far {GooErupt.NoneFar}, water {GooErupt.NoneWater}, high {GooErupt.NoneHigh}, " +
                  $"unsurveyed {GooErupt.NoTile} of {thrown}");
            Check($"goo15land {name} 6 a near landing is drawn within 1.5 s", GooPool.LandWaitWorst < 1.5f,
                  $"worst {GooPool.LandWaitWorst:F2} s; DATA near redraws: most due a frame {GooPool.NearDueMost}, {GooPool.NearLateFrames} frames out of time; widest ball {GooErupt.BallWidest:F1} degrees; {GooPool.LandWaitWhere}");
            Check($"goo15land {name} 7 every thing thrown for a site comes down", GooErupt.Landers > 0
                  && GooErupt.Landers == GooErupt.LandersDown + GooErupt.LandersFlying,
                  $"{GooErupt.Landers} made, {GooErupt.LandersDown} down, {GooErupt.LandersFlying} flying, {GooErupt.LandersMost} most at once");
            int near = GooErupt.LandersNear + GooErupt.Unseen;
            Info($"DATA goo15land {name} near sites with no thing: {GooErupt.Unseen} of {near} ({(near > 0 ? 100.0 * GooErupt.Unseen / near : 0):F0} %, a finding over 30)");
            Check($"goo15land {name} 8 no balls left before their site was drawn", GooErupt.PopsUnseen == 0,
                  $"{GooErupt.PopsUnseen} of {GooErupt.Pops} balls, {GooErupt.PopsMost} most at once");
            Info($"DATA goo15land {name} 9 unsurveyed near a camera: {GooErupt.NoTile} of {thrown} " +
                 $"({(thrown > 0 ? 100.0 * GooErupt.NoTile / thrown : 0):F1} %, a finding over 5); on cars {GooErupt.OnCar}");
            Info($"DATA goo15land {name} on walls: {GooErupt.OnWall}");
            if (name == "3-city") Check($"goo15land {name} 10 something thrown hit a wall", GooErupt.OnWall > 0, $"{GooErupt.OnWall}");
        }
    }
}
#endif
