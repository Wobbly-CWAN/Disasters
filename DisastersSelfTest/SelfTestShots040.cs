// Part "shots040": the pictures for the 0.4.0 release page, several takes of each, to choose from: shots040-<subject>-<n>.
// Subjects: tornado, supertornado, stormsea, flood, tsunami, meltdown, close, crews, street, air, night. About 20 minutes.
// Each subject is guarded on its own, so one that fails leaves the others. Test copies only.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Goo;
using Disasters.Weather;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Sky = Disasters.Storm;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private readonly Dictionary<string, int> _shots040 = new Dictionary<string, int>();

        private IEnumerator Take(string subject)
        {
            _shots040.TryGetValue(subject, out int n);
            _shots040[subject] = ++n;
            yield return Shot($"shots040-{subject}-{n}");
        }

        private IEnumerator Shots040Section()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("shots040 the weathers can be read", w != null);
            if (w == null) yield break;
            _shots040.Clear();
            if (Screen.width != 1920 || Screen.height != 1080) Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            yield return Wait(2f);
            Check("shots040 the window is 1920 by 1080", Screen.width == 1920 && Screen.height == 1080, $"{Screen.width}x{Screen.height}");
            var home = Character().GetPlayerPosition();
            HookLog(null);
            try
            {
                yield return Guard("shots040 tornado", Shots040Tornado(w), 200f);
                Shots040Calm(w);
                yield return Guard("shots040 supertornado", Shots040Super(w), 200f);
                Shots040Calm(w);
                yield return Guard("shots040 stormsea", Shots040Sea(w), 200f);
                Disasters.Weather.Tuning.WaveNow = 0;
                CleanSpawned();
                Shots040Calm(w);
                yield return Guard("shots040 flood", Shots040Flood(w), 300f);
                Shots040Calm(w);
                yield return Guard("shots040 tsunami", Shots040Tsunami(w), 300f);
                Shots040Calm(w);
                yield return Guard("shots040 goo", Shots040Goo(w), 900f);
                Info("DATA shots040 taken: " + string.Join(", ", _shots040.Select(p => $"{p.Key} {p.Value}")));
            }
            finally
            {
                Disasters.Weather.Tuning.WaveNow = 0;
                RestoreFlood5();
                GooEvent.Stop(false);
                CleanSpawned();
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // No tornado, a calm sky and no storm of the mod's own.
        private void Shots040Calm(Weathers w)
        {
            Unpin();
            Engine.End();
            Sky.Off = true;
            w.Set(w.Calm, 3000f);
        }

        private IEnumerator Shots040Tornado(Weathers w)
        {
            Shots040Calm(w);
            yield return SetTimeAndWait(DayTime);
            yield return Teleport(City);
            _view = Flat(ClearYaw(Character().GetPlayerPosition(), 150f));
            _stage = OnGround(City);
            var look = _stage + Vector3.up * 30f;
            var eye = GooEye(Lifted(_stage - _view * 80f + Vector3.up * 3f), null, look);
            GooPlace(OnGround(_stage - _view * 95f) + Vector3.up * 1.5f, GooHeading(_view));
            yield return Wait(8f);
            var made = new List<Tracked>();
            var car = VehicleAddress(PlainCar);
            var side = Vector3.Cross(Vector3.up, _view);
            for (int i = 0; i < 4; i++)
            {
                var at = _stage + Quaternion.Euler(0f, i * 90f + 45f, 0f) * _view * 10f;
                if (car != null) yield return Spawn(car, OnGround(at, 1f), made, "car " + i);
                yield return Spawn(Barrel, OnGround(at + side * 4f, 1f), made, "barrel " + i);
            }
            var plan = Standing(TornadoKind.Normal, 78);
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Pin(eye, look);
            foreach (float pause in new[] { 3f, 2f, 2f, 2f, 3f })
            {
                yield return Wait(pause);
                yield return Take("tornado");
            }
            // The same from the side, and then with the storm only just coming.
            var eye2 = GooEye(Lifted(_stage - side * 110f + Vector3.up * 3f), null, look);
            yield return Pin(eye2, look);
            yield return Wait(1f);
            yield return Take("tornado");
            yield return Wait(2f);
            yield return Take("tornado");
            Sky.Off = false;
            Sky.Request();
            yield return Pin(eye, look);
            foreach (float pause in new[] { 3f, 3f })
            {
                yield return Wait(pause);
                yield return Take("tornado");
            }
            CleanSpawned();
        }

        private IEnumerator Shots040Super(Weathers w)
        {
            yield return SetTimeAndWait(DayTime);
            yield return Teleport(City);
            _view = Flat(ClearYaw(Character().GetPlayerPosition(), 150f));
            _stage = OnGround(Character().GetPlayerPosition() + _view * 100f);
            var plan = Standing(TornadoKind.Super, 440);
            var side = Vector3.Cross(Vector3.up, _view);
            // The fog goes by the player's distance, so the player stands where the picture is taken from.
            var ways = new[] { (_view, 600f), (_view, 450f), (side, 550f), (-side, 550f) };
            for (int i = 0; i < ways.Length; i++)
            {
                var (way, far) = ways[i];
                Shots040Calm(w);
                var from = OnGround(_stage - way * far);
                Character().SetPlayerPositionAndRotation(from + Vector3.up * 1.5f, Character().GetPlayerRotation(), true);
                yield return Wait(6f);
                yield return Pin(Lifted(_stage - way * far + Vector3.up * 10f), _stage + Vector3.up * 190f);
                Engine.Start(plan, plan.PlannedArrival + 5);
                yield return Wait(3f);
                yield return Take("supertornado");
                yield return Wait(2f);
                yield return Take("supertornado");
                if (i > 1) continue;
                Sky.Off = false;
                Sky.Request();
                yield return Wait(4f);
                yield return Take("supertornado");
                yield return Wait(3f);
                yield return Take("supertornado");
            }
        }

        private IEnumerator Shots040Sea(Weathers w)
        {
            yield return SetTimeAndWait(DayTime);
            var spots = new[] { (new Vector3(20f, 0f, -600f), Tug), (new Vector3(OpenSea.x, 0f, OpenSea.z), MotorBoat) };
            foreach (var (spot, address) in spots)
            {
                Disasters.Weather.Tuning.WaveNow = 3;
                var top = spot + Vector3.up * 30f;
                Character().SetPlayerPositionAndRotation(top, Character().GetPlayerRotation(), true);
                yield return Wait(12f);
                var made = new List<Tracked>();
                var at = spot;
                at.y = (float)Sea.Surface(spot.x, spot.z, Sea.StepTime) + 2f;
                Character().SetPlayerPositionAndRotation(at + Vector3.up * 8f, Character().GetPlayerRotation(), true);
                yield return Spawn(address, at, made, "shots040 boat", asSceneObject: false);
                var boat = made.Count > 0 ? made[0].Original : null;
                if (!boat) continue;
                yield return Wait(1f);
                Character().SetPlayerPositionAndRotation(boat.transform.position + Vector3.up * 3f, Character().GetPlayerRotation(), true);
                yield return Wait(6f);
                for (int i = 0; i < 10 && boat; i++)
                {
                    var p = boat.transform.position;
                    var city = Goo23Flat(City - p).normalized;
                    var side = Vector3.Cross(Vector3.up, city);
                    // Behind the boat with the city behind it, to either side of it, and from the city's side out to sea.
                    var offset = (i % 5) == 0 ? -city * 16f + side * 6f : (i % 5) == 1 ? -city * 16f - side * 6f
                               : (i % 5) == 2 ? side * 18f - city * 4f : (i % 5) == 3 ? -side * 18f - city * 4f : city * 18f + side * 6f;
                    var eye = p + offset + Vector3.up * 4f;
                    eye.y = Mathf.Max(eye.y, (float)Sea.Surface(eye.x, eye.z, Sea.StepTime) + 3f);
                    yield return Pin(eye, p + Vector3.up * 2.5f);
                    yield return Wait(0.4f);
                    yield return Take("stormsea");
                    yield return Wait(1.2f);
                }
                Unpin();
                CleanSpawned();
            }
        }

        private IEnumerator Shots040Flood(Weathers w)
        {
            UnhookLog();
            yield return F5Setup();
            try
            {
                // F5Setup lets the storm come; these are taken under a clear sky first.
                Shots040Calm(w);
                yield return Teleport(F23Street);
                if (F4Roof()) yield return Teleport(_f4Roof + Vector3.up * 0.5f);
                Check("shots040 the flood starts", FloodEvent.Summon(Presser, 1u, FloodSize.Medium, 6), FloodEvent.LastRefusal ?? "");
                var high = new Outcome();
                yield return Until(() => FloodEvent.Run != null && FloodEvent.Run.Phase == FloodPhase.High, 200f, high);
                Check("shots040 high water", high.Ok, $"level {ModSea.Level:F1}");
                if (FloodEvent.Run == null) yield break;
                FloodEvent.Run.TestFast = 0;
                float y = Mathf.Max(45f, (float)ModSea.Level + 3f);
                Info($"DATA shots040 flood level {ModSea.Level:F2}, eye at y {y:F1}");
                var views = new[]
                {
                    (new Vector3(-283.6f, y, -212.5f), new Vector3(-263.6f, y - 4.5f, -204.5f)),
                    (new Vector3(-279f, y, -224f), new Vector3(-288f, y - 4.5f, -201f)),
                    (new Vector3(-263.6f, y, -204.5f), new Vector3(-283.6f, y - 4.5f, -212.5f)),
                    (new Vector3(-283.6f, y + 3f, -212.5f), new Vector3(-283.6f, y - 3f, -172.5f)),
                    (new Vector3(-283.6f, y + 3f, -212.5f), new Vector3(-323.6f, y - 3f, -212.5f)),
                };
                foreach (var (eye, look) in views)
                {
                    yield return Pin(eye, look);
                    yield return Wait(1f);
                    yield return Take("flood");
                    yield return Wait(1.5f);
                    yield return Take("flood");
                }
                Unpin();
                FloodEvent.Run.TestFast = null;
            }
            finally
            {
                RestoreFlood5();
                UnhookLog();
                HookLog(null);
            }
            var down = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Disasters.Water.HighWater.On, 120f, down);
        }

        private IEnumerator Shots040Tsunami(Weathers w)
        {
            UnhookLog();
            yield return F5Setup();
            try
            {
                Shots040Calm(w);
                yield return Teleport(F23Street);
                if (F4Roof()) yield return Teleport(_f4Roof + Vector3.up * 1f);
                List<TsfView> views = null;
                // Two tsunamis: the beach's camera, and a lower one beside it for another choice.
                for (int round = 0; round < 2; round++)
                {
                    var began = new Outcome();
                    yield return TsfSummon(began);
                    if (!began.Ok || Sea.Built == null) break;
                    Sky.Off = true;
                    if (views == null) views = TsfViews(Sea.Built);
                    var view = views.FirstOrDefault(v => v.Name == "beach-near");
                    if (view == null) break;
                    var eye = round == 0 ? view.Eye : view.Eye + Vector3.down * 4f;
                    yield return Until(() => !(TsfTime() < view.At - TsfSettle), 300f, new Outcome());
                    yield return Pin(eye, view.Look);
                    yield return Until(() => !(TsfTime() < view.At), 30f, new Outcome());
                    float first = Time.time;
                    foreach (float after in new[] { 0f, 0.5f, 0.9f, 1.5f, 2.3f, 3.2f })
                    {
                        while (Time.time < first + after) yield return null;
                        yield return Take("tsunami");
                    }
                    Unpin();
                    Engine.StopAll();
                    var flat = new Outcome();
                    yield return Until(() => !FloodEvent.Live && !Disasters.Water.HighWater.On && !ModSea.SurgeLive, 120f, flat);
                    if (!flat.Ok) break;
                    w.Set(w.Calm, 3000f);
                    yield return Wait(3f);
                }
            }
            finally
            {
                Unpin();
                RestoreFlood5();
                UnhookLog();
                HookLog(null);
            }
        }

        private IEnumerator Shots040Goo(Weathers w)
        {
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            Shots040Calm(w);
            yield return SetTimeAndWait(DayTime);
            double rate = GooClean.Rate;
            GooClean.Rate = 0;
            try
            {
                GooEvent.Stop(false);
                GooCover.Watch = City;
                yield return Teleport(GooFire);
                Puddles.Clear();
                var player = Net.LocalPlayers[0];
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 60f);
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("shots040 leak", false, GooEvent.LastRefusal); yield break; }
                var toCity = Goo23Flat(City - Goo9Plant).normalized;
                var air = Goo9Plant + toCity * 104f + Vector3.up * 180f;
                GooPlace(GooGate + Vector3.up * 1.5f, GooHeading(Goo23Flat(Goo9Plant - air).normalized));
                yield return Wait(4f);
                yield return Pin(air, Goo9Plant);
                yield return Until(() => GooCover.Since >= 8, 120f);
                yield return Shots040Close(GooGate);
                yield return Pin(air, Goo9Plant);
                foreach (int at in new[] { 17, 19, 21, 23, 26 })
                {
                    yield return Until(() => GooCover.Since >= at, 60f);
                    yield return Take("meltdown");
                }
                yield return Shots040Close(GooGate);

                var tail = new Outcome();
                yield return Until(() => GooEvent.Live && GooEvent.Phase >= GooPhase.Tail, 300f, tail);
                Unpin();
                yield return Teleport(GooGate);
                yield return Wait(30f);
                var enough = new Outcome();
                yield return Until(() => GooSites.Standing.Any(c => c.Laid), 90f, enough);
                yield return Shots040Crews();

                // The city, when the leak has thrown all it has.
                Unpin();
                yield return Teleport(City);
                yield return Wait(20f);
                var centre = OnGround(City);
                var back = Goo23Flat(City - Goo9Plant).normalized;
                foreach (var (eye, look) in new[]
                {
                    (centre + back * 140f + Vector3.up * 120f, centre),
                    (centre + back * 220f + Vector3.up * 170f, centre - back * 100f),
                    (centre + new Vector3(0f, 160f, -112f), centre),
                    (centre + back * 100f + Vector3.up * 70f, centre),
                })
                {
                    yield return Pin(eye, look);
                    yield return Wait(3f);
                    yield return Take("air");
                }

                var streets = new List<(Vector3 Stand, Vector3 Way)>();
                if (Goo14StreetEye(City, 140f, default, out var stand1, out var way1)) streets.Add((stand1, way1));
                if (Goo14StreetEye(City, 140f, stand1, out var stand2, out var way2)) streets.Add((stand2, way2));
                streets.Add((OnGround(Goo17Street), Vector3.forward));
                foreach (var night in new[] { false, true })
                {
                    Unpin();
                    yield return SetTimeAndWait(night ? NightTime : DayTime);
                    foreach (var (stand, way) in streets)
                    {
                        Unpin();
                        GooPlace(stand + Vector3.up * 1.5f, GooHeading(way));
                        yield return Wait(2f);
                        yield return Pin(stand + Vector3.up * 1.9f, stand + way * 25f + Vector3.up * 5f);
                        yield return Wait(12f);
                        yield return Take(night ? "night" : "street");
                        yield return Wait(2f);
                        yield return Take(night ? "night" : "street");
                    }
                }
                yield return SetTimeAndWait(DayTime);
            }
            finally
            {
                GooClean.Rate = rate;
                GooEvent.Stop(false);
                Unpin();
            }
        }

        // A thing coming down on bare ground near the stand, from 8 m, as goo15land's close-up takes it.
        private IEnumerator Shots040Close(Vector3 stand)
        {
            yield return Pin(stand + Vector3.up * 2f, Goo9Plant);
            yield return Wait(1f);
            Vector3 at = default;
            double arrive = 0;
            var met = new Outcome();
            yield return Until(() => GooPool.CoverComingBare(stand, 0f, 70f, 2, 6, true, out at, out arrive), 8f, met);
            if (!met.Ok) { Info($"DATA shots040 close: nothing met coming down near the stand at {GooCover.Since:F0} s"); yield break; }
            var from = GooEye(at + Goo23Flat(stand - at).normalized * 7f + Vector3.up * 4f, null, at + Vector3.up * 0.4f);
            yield return Pin(from, at + Vector3.up * 1f);
            foreach (double after in new[] { 0.05, 0.25, 0.45, 0.8 })
            {
                yield return Until(() => GooCover.Since >= arrive + after, 10f);
                yield return Take("close");
            }
        }

        // The crews from in front, so the faces show: the hose first, then the moppers.
        private IEnumerator Shots040Crews()
        {
            var camps = GooSites.Standing.Where(c => c.Laid).OrderBy(c => (c.Point - GooGate).sqrMagnitude).Take(3).ToList();
            Info($"DATA shots040 crews: {camps.Count} sites with a hose laid");
            foreach (var camp in camps)
            {
                var along = Quaternion.Euler(0f, camp.Aim, 0f) * Vector3.forward;
                var side = Vector3.Cross(Vector3.up, along);
                var mid = camp.Nozzle + Vector3.up * 1f;
                foreach (var offset in new[] { along * 6f + side * 4f, along * 6f - side * 4f, side * 8f + along * 1.5f, -side * 8f + along * 1.5f })
                {
                    var eye = GooEye(mid + offset + Vector3.up * 1.2f, null, mid);
                    yield return GtShot($"shots040-crews-{Shots040Next("crews")}", eye, mid);
                }
            }
            var moppers = GooCrew.Workers.Where(x => x.Site != null && x.Object && x.State == GooCrew.State.Work && x.Patch != null)
                .OrderBy(x => (x.Site.Point - GooGate).sqrMagnitude).Take(4).ToList();
            foreach (var worker in moppers)
            {
                if (!worker.Object) continue;
                var body = worker.Object.transform.position;
                var face = Goo23Flat(worker.Patch != null ? worker.Patch.At - body : worker.Object.transform.forward).normalized;
                var mid = body + Vector3.up * 0.8f;
                var eye = GooEye(mid + face * 5f + Vector3.Cross(Vector3.up, face) * 2f + Vector3.up * 1.2f, null, mid);
                yield return GtShot($"shots040-crews-{Shots040Next("crews")}", eye, mid);
            }
            Unpin();
        }

        private int Shots040Next(string subject)
        {
            _shots040.TryGetValue(subject, out int n);
            return _shots040[subject] = n + 1;
        }
    }
}
#endif
