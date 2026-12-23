// How tornados end (Mode = longer, also in Mode = playtest): watched it stays (B270), out of sight it dies (B271), out past
// the island's edge it dies while watched (B272), what the looks cost (B273), Stop all while it dies (B274).
// Shortened: lifetime 0.3, and it starts just before it may die. About 5 minutes.
using System;
using System.Collections;
using Disasters;
using Sky = Disasters.Storm;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const float EndCityOff = 230f;

        // A natural one for someone in the city, at this age, with the player left where they are.
        private Engine.Live Late(uint seed, Func<TornadoPlan, double> age)
        {
            var plan = TornadoPlan.Natural(seed, TornadoKind.Normal, new Point2(City.x, City.z), Ground.Terrain, 60);
            double at = age(plan);
            Info($"DATA longer seed={seed} stay={plan.Stay:F0} out={plan.Path.OutAge:F0} last={plan.Last:F0} life={plan.Life:F0} starts at age {at:F0}");
            return Engine.Start(plan, at) ? Engine.Vortexes[Engine.Vortexes.Count - 1] : null;
        }

        // From a clear place well outside its drag, looking at it or straight away from it.
        private IEnumerator Look(Vortex vortex, bool at)
        {
            var foot = vortex.Foot;
            var eye = Lifted(foot + Vector3.back * EndCityOff + Vector3.up * 70f);
            var middle = foot + Vector3.up * 30f;
            yield return Pin(eye, at ? middle : eye + (eye - middle));
        }

        private IEnumerator LongerSection()
        {
            yield return Ready();
            yield return Teleport(City);
            Tuning.Lifetime = 0.3;
            Sky.Off = true;
            try
            {
                var live = Late(4, p => p.Stay - 12);
                Check("B270 it starts", live != null);
                if (live == null) yield break;
                var vortex = live.Vortex;
                int looks = Watchers.Looks, rays = Watchers.Rays;
                double slowest = 0;
                for (float t = 0; t < 32f; t += 2f)
                {
                    yield return Look(vortex, true);
                    Watchers.Reset();
                    float began = Time.realtimeSinceStartup;
                    Watchers.Tick(Engine.Clock.Now);
                    // The first one compiles it.
                    if (t > 0) slowest = Math.Max(slowest, (Time.realtimeSinceStartup - began) * 1000);
                    yield return Wait(2f);
                }
                Check("B270 watched, it goes on past the age it may die", !vortex.Entry.DiesAt.HasValue && vortex.Age > vortex.Entry.Plan.Stay + 8,
                      $"age {vortex.Age:F0}, stays to {vortex.Entry.Plan.Stay:F0}, {vortex.Entry.Cause}");
                yield return Shot("longer-1-watched-past-its-stay");
                Info($"DATA B273 {Watchers.Looks - looks} looks, {Watchers.Rays - rays} rays in 32 s, slowest {slowest:F3} ms");
                Check("B273 a look costs next to nothing", slowest < 0.5, $"{slowest:F3} ms");

                // A glance away of three seconds, then back.
                yield return Look(vortex, false);
                yield return Wait(3f);
                yield return Look(vortex, true);
                yield return Wait(2f);
                Check("B271 a quick look away doesn't end it", !vortex.Entry.DiesAt.HasValue, vortex.Entry.Cause.ToString());
                yield return Look(vortex, false);
                var ends = new Outcome();
                yield return Until(() => vortex.Entry.DiesAt.HasValue, 20f, ends);
                Check("B271 it begins to die when nobody sees it", ends.Ok && vortex.Entry.Cause == EndCause.Unseen, $"{vortex.Entry.Cause} at age {vortex.Age:F0}");
                yield return Look(vortex, true);
                yield return Wait(5f);
                Check("B271 looked at again it dies all the same", vortex.Life.Phase == TornadoPhase.Dissipation, vortex.Life.Phase.ToString());
                yield return Shot("longer-2-dying-after-unseen");
                Engine.StopAll();
                var gone = new Outcome();
                yield return Until(() => Engine.Vortexes.Count == 0, 15f, gone);
                Check("B274 Stop all while it dies: gone within seconds", gone.Ok);
                yield return BigDone();

                // Its path only: with a short lifetime the last limit would come first.
                Tuning.Lifetime = 1;
                live = Late(5, p => p.Path.OutAge - 12);
                if (live == null) { Check("B272 it starts", false); yield break; }
                vortex = live.Vortex;
                for (float t = 0; t < 24f && !vortex.Entry.DiesAt.HasValue; t += 2f)
                {
                    yield return Look(vortex, true);
                    yield return Wait(2f);
                }
                yield return Look(vortex, true);
                yield return Shot("longer-3-off-the-map");
                Info($"DATA B272 length of life: {vortex.Age:F0} s when it began to die ({vortex.Entry.Cause})");
                Check("B272 off the map it dies while watched", vortex.Entry.Cause == EndCause.OffTheMap && Island.Outside(new Point2(vortex.Foot.x, vortex.Foot.z)),
                      $"{vortex.Entry.Cause} at {vortex.Foot}");
                Check("B272 it stands on the sea there", Math.Abs(vortex.Foot.y - PathBuilder.SeaLevel) < 1.5, $"y {vortex.Foot.y:F1}");
                yield return Wait(20f);
                yield return Look(vortex, true);
                yield return Shot("longer-4-ending-at-sea");
                var over = new Outcome();
                yield return Until(() => Engine.Vortexes.Count == 0, 85f, over);
                Info($"DATA B272 gone at age {vortex.Age:F0}, plan life {vortex.Entry.Plan.Life:F0}");
                Check("B272 and is gone after its ending", over.Ok, $"age {vortex.Age:F0} of {vortex.Entry.Plan.Life:F0}");
            }
            finally
            {
                Tuning.Lifetime = 1;
                Unpin();
            }
            yield return BigDone();
        }
    }
}
