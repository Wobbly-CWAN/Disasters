// Part "goo15land": everything thrown lands as goo (scratch/disasters/nuclear/plan-goo-15-landings.md 5.2), three Normal
// leaks of one seed, about 10 minutes. Pictures goo15land-1-plant-{03,08,20}, -2-close-{before,sit,after}, -3-city-{12,30,60,end},
// -4-out300-{12,30,60,end}, -5-shore. Per leak one "DATA goo15land <leak>" line with the landings and the four checks.
#if !NET6_0_OR_GREATER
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
            if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check($"goo15land {name} leak", false, GooEvent.LastRefusal); yield break; }
            GooPlace(stand + Vector3.up * 1.5f, GooHeading(Goo23Flat(look - eye).normalized));
            yield return Wait(4f);
            yield return Pin(eye, look);
            for (int i = 0; i < moments.Length; i++)
            {
                if (plant && i == 2)
                {
                    yield return Goo15Close(Goo9Plant);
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

        // A rope's gob coming down near the camera, on a site it has claimed: before, sitting, and the cluster it left.
        private IEnumerator Goo15Close(Vector3 yard)
        {
            Vector3 at = default;
            double arrive = 0;
            var met = new Outcome();
            yield return Until(() => GooPool.CoverComing(yard, 70f, 2.5, 6, out at, out arrive), 20f, met);
            if (!met.Ok)
            {
                Info("DATA goo15land picture 2-close skipped: no promised site was met near the plant");
                yield break;
            }
            var eye = GooEye(at + new Vector3(9f, 8f, -9f), null, at + Vector3.up * 0.4f);
            yield return Pin(eye, at + Vector3.up * 1.5f);
            Info($"DATA goo15land close-up of {at}, lands at blow + {arrive:F1} s, pinned at {GooCover.Since:F1}");
            yield return Until(() => GooCover.Since >= arrive - 0.5, 10f);
            yield return Shot("goo15land-2-close-before");
            yield return Until(() => GooCover.Since >= arrive + 0.1, 10f);
            yield return Shot("goo15land-2-close-sit");
            yield return Until(() => GooCover.Since >= arrive + 1, 10f);
            yield return Shot("goo15land-2-close-after");
        }

        private void Goo15Judge(string name, Vector3 middle, bool ended)
        {
            GooPool.CoverLandState(out int tiles, out int unlanded);
            Goo9Drawn(middle, 150f, out _, out _, out _, out int green, out int known);
            Info($"DATA goo15land {name} {GooErupt.Landings()}");
            Info($"DATA goo15land {name} {GooCover.Report()}");
            Info($"DATA goo15land {name} drawn green {green} of {known} points; {tiles} tiles, {unlanded} not wholly landed; governor {GooErupt.Governor:F2}");
            int splats = GooErupt.OnSite + GooErupt.InGoo + GooErupt.OnFar + GooErupt.OnSlick;
            Check($"goo15land {name} 1 everything that reached a surface made a splat", ended && GooErupt.Reached > 0 && GooErupt.Reached == splats
                  && GooErupt.Aged == 0 && GooErupt.Fell == 0, $"reached {GooErupt.Reached}, splats {splats}, aged {GooErupt.Aged}, fell {GooErupt.Fell}");
            Check($"goo15land {name} 2 the goo is there two frames after", GooErupt.Looked > 0 && GooErupt.Unsplatted == 0,
                  $"{GooErupt.Unsplatted} missing of {GooErupt.Looked}");
            Check($"goo15land {name} 3 every blob left goo", GooEvent.Landed > 0 && GooEvent.Landed == GooEvent.Marked,
                  $"{GooEvent.Marked} of {GooEvent.Landed}");
            Check($"goo15land {name} 4 at the end every site with pieces has landed", tiles > 0 && unlanded == 0, $"{unlanded} of {tiles} tiles");
        }
    }
}
#endif
