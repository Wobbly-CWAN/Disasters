// Part "goo17fog": the green fog and the ground vapour (scratch/disasters/nuclear/plan-goo-17-fog.md 3), one Normal leak,
// about 9 minutes. Pictures goo9cover-fog-1-street, -2-yard, -3-air, -4-night, each -off, -start and -strong.
// "DATA goo17fog" lines carry the fog per camera and the vapour alive at each "start" picture, and the cost.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Linq;
using Disasters;
using Disasters.Goo;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // The street spot of run fog1, under an arcade's roof: only when no open street eye is found.
        private static readonly Vector3 Goo17Street = new Vector3(-211.58f, 38.91f, -103.25f);

        private bool _mistQuiet, _mistSample;
        private string _mistWorstAt = "";
        private double _mistSum, _mistWorst;
        private int _mistFrames, _mistSeen;
        private readonly int[] _mistMost = new int[2];
        private int _putBackLooks, _putBackWrong;
        private float _putBackEnd, _putBackColour;

        // Every frame of the part: the most alive, and the cost away from pictures.
        private IEnumerator Goo17Sample()
        {
            while (_mistSample)
            {
                yield return null;
                for (int k = 0; k < 2; k++) _mistMost[k] = Mathf.Max(_mistMost[k], GooVapour.Alive(k));
                if (!_mistQuiet || !GooEvent.Live || GooVapour.Timed == _mistSeen) continue;
                _mistSeen = GooVapour.Timed;
                _mistSum += GooVapour.LastMs;
                if (GooVapour.LastMs > _mistWorst) _mistWorstAt = $"age {GooEvent.Age:F0}, {GooVapour.Alive(0)} wisps, {GooVapour.Alive(1)} haze, frame {Time.unscaledDeltaTime * 1000f:F0} ms";
                _mistWorst = System.Math.Max(_mistWorst, GooVapour.LastMs);
                _mistFrames++;
            }
        }

        private IEnumerator Goo17FogSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo17fog the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            double rate = GooClean.Rate, tint = GooFog.Tint, thicken = GooFog.Thicken, amount = GooVapour.Amount;
            HookLog(null);
            var lines = GooHear(out var stop);
            _mistSum = _mistWorst = 0;
            _mistFrames = _putBackLooks = _putBackWrong = 0;
            _putBackEnd = _putBackColour = 0f;
            _mistQuiet = false;
            try
            {
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                GooClean.Rate = 0;
                GooEvent.Stop(false);
                GooCover.Watch = City;
                yield return Teleport(GooFire);
                Puddles.Clear();
                var player = Net.LocalPlayers[0];
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);
                Disasters.Cost.Reset();
                GooSlow.Reset();
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("goo17fog leak", false, GooEvent.LastRefusal); yield break; }
                _mistSample = true;
                _mistQuiet = true;
                StartCoroutine(Goo17Sample());
                var tail = new Outcome();
                yield return Until(() => GooEvent.Live && GooEvent.Phase >= GooPhase.Tail, 300f, tail);
                yield return Wait(15f);
                _mistQuiet = false;
                Check("goo17fog leak", tail.Ok && GooCover.Rules != null, $"tail {tail.Ok}, {GooCover.Since:F0} s since the blow");

                // 1: an open street in the city, looking along it at the fronts. Stand in the city once, so it is loaded.
                yield return Teleport(City);
                yield return Wait(3f);
                bool open = Goo14StreetEye(City, 140f, default, out var stand1, out var along);
                if (!open)
                {
                    stand1 = OnGround(Goo17Street);
                    along = Vector3.forward;
                }
                Info($"DATA goo17fog street: open eye {open}, stand {stand1}, way {along}");
                var eye1 = stand1 + Vector3.up * 1.9f;
                var look1 = stand1 + along * 25f + Vector3.up * 4f;
                yield return Goo17View("1-street", stand1, eye1, look1, true);

                // 2: the tower's foot from about 60 m towards the city, from a spot with no goo within 6 m.
                var toCity = Goo23Flat(City - Goo9Plant).normalized;
                var stand2 = OnGround(Goo9Plant + toCity * 60f);
                yield return Teleport(stand2);
                yield return Wait(8f);
                bool bare = Goo17Bare(stand2, out var found);
                if (bare) stand2 = found;
                Info($"DATA goo17fog yard: bare spot {bare}, stand {stand2}, cover within 6 m {GooPool.CoverLeft(stand2, 6f):F2}");
                var eye2 = stand2 + Vector3.up * 1.9f;
                var look2 = new Vector3(Goo9Plant.x, stand2.y + 6f, Goo9Plant.z);
                yield return Goo17View("2-yard", stand2, eye2, look2, false);

                // 3: from the air, the plant and the way to the city.
                var stand3 = OnGround(Goo9Plant + toCity * 150f);
                yield return Goo17View("3-air", stand3, stand3 + Vector3.up * 300f, OnGround(Goo9Plant), false);

                // 4: the street at midnight.
                yield return SetTimeAndWait(270f);
                yield return Goo17View("4-night", stand1, eye1, look1, false);
                yield return Goo17View("5-night-yard", stand2, eye2, look2, false);
                yield return SetTimeAndWait(DayTime);

                Check("goo17fog the fog is put back", _putBackLooks > 0 && _putBackWrong == 0,
                      $"{_putBackWrong} of {_putBackLooks} looks wrong; the worst {_putBackEnd:F2} m, {_putBackColour:F3} in colour");
                Check("goo17fog the fog end is never under 600 m of our doing", GooFog.Under == 0, $"{GooFog.Under} frames");
                Check("goo17fog never over 240 wisps and 160 haze", _mistMost[0] <= GooVapour.Caps[0] && _mistMost[1] <= GooVapour.Caps[1],
                      $"most {_mistMost[0]} wisps, {_mistMost[1]} haze");

                yield return Goo17CleanUp(stand2, eye2);

                Unpin();
                double mean = _mistSum / System.Math.Max(1, _mistFrames);
                Info(FormattableString.Invariant($"DATA goo17fog ViewVapour: {mean:F3} ms mean, {_mistWorst:F2} ms worst over {_mistFrames} frames away from pictures; making the particle system took {GooVapour.MadeMs:F2} ms, once, switching it back on {GooVapour.WokeMs:F2} at most; {GooVapour.MostShown} puffs at most; worst at {_mistWorstAt}"));
                Timed("goo17fog vapour and fog under 0.25 ms mean, 0.8 ms worst", _mistFrames > 0 && mean < 0.25 && _mistWorst < 0.8,
                      $"{mean:F3} ms mean, {_mistWorst:F2} worst");
                Info($"DATA goo17fog eruption {GooErupt.MsMean:F2} ms mean, {GooErupt.MsWorst:F2} worst, governor lowest {GooErupt.Governor:F2}");
                Info($"DATA goo17fog {GooSlow.Report()}");

                Engine.StopAll();
                var gone = new Outcome();
                yield return Until(() => GooFog.Weight == 0f && !GooFog.Hooked && GooVapour.Alive(0) + GooVapour.Alive(1) == 0, 15f, gone);
                yield return Frames(2);
                float off = Mathf.Abs(RenderSettings.fogEndDistance - GooFog.GameEnd[GooFog.Last]);
                Check("goo17fog all gone after the stop", gone.Ok && off <= 1f,
                      $"weight {GooFog.Weight:F3}, hooked {GooFog.Hooked}, {GooVapour.Alive(0)} wisps, {GooVapour.Alive(1)} haze after {gone.Seconds:F1} s, fog end {off:F2} m off");
                Check("goo17fog the vapour did not stop", !lines.Any(l => l.Contains("the goo's vapour stops")));
                Check("goo17fog the fog did not stop", !lines.Any(l => l.Contains("the goo's fog stops")));
                Check("goo17fog no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                _mistSample = false;
                stop();
                GooClean.Rate = rate;
                GooFog.On = GooVapour.On = true;
                GooFog.Tint = tint;
                GooFog.Thicken = thicken;
                GooVapour.Amount = amount;
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // One view three times: without ours, with the numbers as they are, and strong. The longest puff lives 11 s.
        private IEnumerator Goo17View(string name, Vector3 stand, Vector3 eye, Vector3 look, bool frameTime)
        {
            double tint = GooFog.Tint, thicken = GooFog.Thicken, amount = GooVapour.Amount;
            double without = 0;
            foreach (var state in new[] { "off", "start", "strong" })
            {
                bool strong = state == "strong";
                GooFog.On = GooVapour.On = state != "off";
                GooFog.Tint = strong ? 1.0 : tint;
                GooFog.Thicken = strong ? 0.7 : thicken;
                GooVapour.Amount = strong ? 1.5 : amount;
                Unpin();
                GooPlace(stand + Vector3.up * 1.5f, GooHeading(Goo23Flat(look - eye).normalized));
                yield return Wait(1f);
                yield return Pin(eye, look);
                _mistQuiet = true;
                yield return Wait(12f);
                if (frameTime && !strong)
                {
                    float sum = 0f;
                    int frames = 0;
                    for (float began = Time.realtimeSinceStartup; Time.realtimeSinceStartup - began < 10f; frames++)
                    {
                        yield return null;
                        sum += Time.unscaledDeltaTime;
                    }
                    double ms = 1000.0 * sum / System.Math.Max(1, frames);
                    Info(FormattableString.Invariant($"DATA goo17fog frame time {name} {state}: {ms:F2} ms over {frames} frames"));
                    if (state == "off") without = ms;
                    else Info(FormattableString.Invariant($"DATA goo17fog frame time, one sample each: {ms:F2} ms against {without:F2} off"));
                }
                _mistQuiet = false;
                yield return Goo9Picture($"fog-{name}-{state}", stand, eye, look);
                int wisps = GooVapour.Alive(0), haze = GooVapour.Alive(1);
                Info($"DATA goo17fog {name} {state}: {wisps} wisps, {haze} haze, weight {GooFog.Weight:F2}, eruption governor {GooErupt.GovernorNow:F2}");
                if (state == "off")
                {
                    Check($"goo17fog {name} no vapour when off", wisps == 0 && haze == 0, $"{wisps} wisps, {haze} haze");
                    continue;
                }
                yield return Frames(2);
                int id = GooFog.Last;
                float far = Mathf.Abs(RenderSettings.fogEndDistance - GooFog.GameEnd[id]);
                Color now = RenderSettings.fogColor, game = GooFog.GameColour[id];
                float tinge = Mathf.Max(Mathf.Abs(now.r - game.r), Mathf.Max(Mathf.Abs(now.g - game.g), Mathf.Abs(now.b - game.b)));
                _putBackLooks++;
                if (far > 1f || tinge > 0.01f) _putBackWrong++;
                _putBackEnd = Mathf.Max(_putBackEnd, far);
                _putBackColour = Mathf.Max(_putBackColour, tinge);
                if (state != "start") continue;
                foreach (var camera in ModCameras.All)
                {
                    int c = camera.LocalPlayerId;
                    Info(FormattableString.Invariant($"DATA goo17fog {name} camera {c}: weight {GooFog.SeenWeight[c]:F2}, game end {GooFog.GameEnd[c]:F0} colour {GooFog.GameColour[c]}, ") +
                         FormattableString.Invariant($"ours end {GooFog.SeenEnd[c]:F0} colour {GooFog.SeenColour[c]}, ambient {camera.InAmbientTrigger}"));
                }
                float weight = GooFog.SeenWeight[id];
                if (name == "1-street")
                {
                    Check("goo17fog the fog in the city", weight >= 0.4f && weight <= 0.75f, $"weight {weight:F2}");
                    Check("goo17fog wisps in the city street", wisps > 60, $"{wisps}");
                }
                if (name == "2-yard")
                {
                    Check("goo17fog the fog is strongest at the plant", weight > 0.85f, $"weight {weight:F2}");
                    Check("goo17fog wisps at the plant", wisps > 60, $"{wisps}");
                }
                if (name == "3-air") Check("goo17fog haze from the air", haze > 40, $"{haze}");
            }
            GooFog.Tint = tint;
            GooFog.Thicken = thicken;
            GooVapour.Amount = amount;
            if (!frameTime) yield break;
            // One sample each way told nothing (fog1 16 against 42 ms, look1 25 against 17, look2 13 against 34): four pairs,
            // turn about, and their medians.
            var offs = new System.Collections.Generic.List<double>();
            var ons = new System.Collections.Generic.List<double>();
            for (int pair = 0; pair < 4; pair++)
                foreach (bool on in new[] { false, true })
                {
                    GooFog.On = GooVapour.On = on;
                    yield return Wait(on ? 10f : 12f);
                    float sum = 0f;
                    int frames = 0, wisps = GooVapour.Alive(0), haze = GooVapour.Alive(1);
                    for (float began = Time.realtimeSinceStartup; Time.realtimeSinceStartup - began < 8f; frames++)
                    {
                        yield return null;
                        sum += Time.unscaledDeltaTime;
                    }
                    double ms = 1000.0 * sum / System.Math.Max(1, frames);
                    (on ? ons : offs).Add(ms);
                    Info(FormattableString.Invariant($"DATA goo17fog frame time pair {pair} {(on ? "on" : "off")}: {ms:F2} ms over {frames} frames, {wisps} wisps, {haze} haze, phase {GooEvent.Phase}, age {GooEvent.Age:F0}"));
                }
            offs.Sort();
            ons.Sort();
            double off2 = (offs[1] + offs[2]) / 2, on2 = (ons[1] + ons[2]) / 2;
            Timed("goo17fog frame time, medians of four", on2 - off2 <= 1.0, FormattableString.Invariant($"{on2:F2} ms on against {off2:F2} off"));
            GooFog.On = GooVapour.On = true;
        }

        // A spot near a place under open sky, on the ground, with no goo's middle within 6 m and the tower in sight.
        private static bool Goo17Bare(Vector3 near, out Vector3 stand)
        {
            stand = default;
            int building = LayerMask.NameToLayer("Building");
            float best = float.MaxValue;
            for (float x = -48f; x <= 48f; x += 4f)
                for (float z = -48f; z <= 48f; z += 4f)
                {
                    float away = Mathf.Sqrt(x * x + z * z);
                    if (away >= best) continue;
                    var from = new Vector3(near.x + x, near.y + 150f, near.z + z);
                    if (!Physics.Raycast(from, Vector3.down, out var ground, 300f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                    if (ground.collider.gameObject.layer == building || Mathf.Abs(ground.point.y - near.y) > 6f || ground.normal.y < 0.9f) continue;
                    if (GooPool.CoverLeft(ground.point, 6f) > 0f) continue;
                    var eye = ground.point + Vector3.up * 1.9f;
                    var to = Goo23Flat(Goo9Plant - eye).normalized;
                    if (Goo14Free(eye, to) < 20f) continue;
                    best = away;
                    stand = ground.point;
                }
            return best < float.MaxValue;
        }

        // Half the goo gone, then all of it, by the ledger itself; put back after.
        private IEnumerator Goo17CleanUp(Vector3 stand, Vector3 eye)
        {
            var ledger = GooClean.Ledger;
            double total = ledger.Laid + ledger.Spread, left = ledger.Left;
            if (!GooEvent.Cleaning || total <= 0)
            {
                Info($"DATA goo17fog the clean-up not looked at: cleaning {GooEvent.Cleaning}, {total:F1} laid; the offline tests F2 and F10 cover the rule");
                yield break;
            }
            Unpin();
            GooPlace(stand + Vector3.up * 1.5f, 0f);
            yield return Wait(1f);
            yield return Pin(eye, new Vector3(Goo9Plant.x, stand.y + 3f, Goo9Plant.z));
            ledger.Left = total * 0.5;
            yield return Wait(12f);
            int want = VapourRules.Target(GooVapour.Caps[0], GooVapour.Amount, System.Math.Pow(0.5, 0.7), GooVapour.Governor);
            Check("goo17fog half clean, the fog and the vapour are at 0.62", Mathf.Abs(GooFog.Weight - 0.62f) <= 0.03f
                  && Mathf.Abs(GooVapour.Target(0) - want) <= 0.05f * want,
                  $"weight {GooFog.Weight:F3}, {GooVapour.Target(0)} wisps wanted of {want}, {GooVapour.Alive(0)} alive");
            ledger.Left = 0;
            var gone = new Outcome();
            yield return Until(() => GooFog.Weight == 0f && GooVapour.Alive(0) + GooVapour.Alive(1) == 0, 15f, gone);
            Check("goo17fog all clean, both gone", gone.Ok, $"weight {GooFog.Weight:F3}, {GooVapour.Alive(0)} wisps, {GooVapour.Alive(1)} haze after {gone.Seconds:F1} s");
            ledger.Left = left;
        }
    }
}
#endif
