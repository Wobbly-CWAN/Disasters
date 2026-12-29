// The sea's big waves over the flooded city (Mode = round, part land; plan-land-waves section 8): a player, a crate, cars and a
// boat in them, a house upstairs, the cost and Stop all, with pictures taken at moments from the waves' own formula. It also
// counts what the waves do to cars. "DATA land" lines carry the numbers. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using HarmonyLib;
using HawkNetworking;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly Vector3 LandWide = new Vector3(28f, 0f, -292f), LandSquare = new Vector3(-157f, 0f, -225f),
            LandNarrow = new Vector3(-108f, 0f, -139f), LandFloodEdge = new Vector3(490f, 0f, -145f);

        private sealed class LandCar
        {
            internal PlayerVehicle Car;
            internal string Name;
            internal int Health, Least;
            internal bool Ours, Dented, Flipped, Destroyed, Gone;
            /// <summary>How far the player was when it was first seen gone, m.</summary>
            internal float GoneFrom;
            internal Vector3 Last;
        }

        private string _landCar, _landBoat;

        private readonly List<LandCar> _landCars = new List<LandCar>();

        private static Vector3 LandAt(Vector3 place) => new Vector3(place.x, (float)Sea.Ground(place.x, place.z), place.z);

        // The water over its still level at a place, now.
        private static double LandWave(Vector3 at) => ModSea.Surface(at.x, at.z) - Sea.Level;

        private void LandWatch(PlayerVehicle car, bool ours)
        {
            if (!car || _landCars.Any(c => c.Car == car)) return;
            _landCars.Add(new LandCar { Car = car, Name = car.name, Health = Health(car), Least = Health(car), Ours = ours, Last = car.transform.position });
        }

        private void LandLookAtCars()
        {
            foreach (var one in _landCars)
            {
                if (!one.Car || !one.Car.gameObject.activeInHierarchy)
                {
                    // The game takes away what the player has left far behind: that is not the waves' doing.
                    if (!one.Gone && Character()) one.GoneFrom = Vector3.Distance(Character().GetPlayerPosition(), one.Last);
                    one.Gone = true;
                    continue;
                }
                one.Last = one.Car.transform.position;
                int health = Health(one.Car);
                if (health >= 0) one.Least = Math.Min(one.Least, health);
                if (health >= 0 && health < one.Health) one.Dented = true;
                if (health == 0) one.Destroyed = true;
                if (one.Car.transform.up.y < 0.3f) one.Flipped = true;
            }
        }

        private string LandCarsLine()
        {
            Func<IEnumerable<LandCar>, string> say = cars =>
                $"{cars.Count()} watched, {cars.Count(c => c.Dented)} dented, {cars.Count(c => c.Flipped)} flipped, {cars.Count(c => c.Destroyed)} destroyed, {cars.Count(c => c.Gone && c.GoneFrom < 100f)} gone within 100 m of the player, {cars.Count(c => c.Gone && c.GoneFrom >= 100f)} gone farther off";
            return $"ours: {say(_landCars.Where(c => c.Ours))}; the world's: {say(_landCars.Where(c => !c.Ours))}";
        }

        // Shots of one row, a failure in one never taking the next.
        private IEnumerator LandShot(string name, Vector3 eye, Vector3 look)
        {
            yield return Pin(eye, look);
            yield return PinnedShot(name);
        }

        // Waits for the moment in the next 20 s where a measure is highest (or lowest), then takes the picture.
        private IEnumerator LandMoment(string name, Func<double, double> measure, bool lowest = false)
        {
            var moments = ShoreMoments(measure);
            if (moments == null) { Skip("L picture " + name, "the formula gives nothing to wait for"); yield break; }
            var moment = moments[lowest ? 2 : 0];
            yield return ShoreAwait(name, () => Time.time >= moment.Time - 0.02, 30f, () => $"time {Time.time:F2} of {moment.Time:F2}");
            Info($"DATA land picture {name}: {moment.Value:F2} at {moment.Time:F2}, taken at {Time.time:F2} with {measure(Time.time):F2}, sea {Sea.Height:F2}, level {Sea.Level:F2}");
            yield return PinnedShot("land-" + name);
        }

        // An eye that sees the target: south of it first, where the waves come from, then round.
        private Vector3 LandEye(Vector3 target, float away, float up, float first = 180f)
        {
            foreach (float turn in new[] { 0f, 20f, -20f, 40f, -40f, 70f, -70f, 110f, -110f, 180f })
                foreach (float far in new[] { away, away * 0.7f, away * 0.5f })
                {
                    var eye = target + Quaternion.Euler(0f, first + turn, 0f) * Vector3.forward * far + Vector3.up * up;
                    if (!Physics.Linecast(eye, target + Vector3.up * 1.5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) return eye;
                }
            return target + Quaternion.Euler(0f, first, 0f) * Vector3.forward * away + Vector3.up * (up + 8f);
        }

        private IEnumerator LandAlive()
        {
            yield return ShoreAwait("player alive", () => Character() && !Character().IsDead(), 45f, () => $"dead {Character() && Character().IsDead()}");
        }

        private IEnumerator LandSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("land the weathers can be read", w != null);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            var tuning = (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveStreets);
            int swim = Settings.FloodSwim.Value;
            var floating = Settings.Floating.Value;
            var traffic = Object.FindObjectOfType<TrafficManager>();
            bool? cars = traffic ? traffic.bTrafficEnabled : (bool?)null;
            double lean = Disasters.Tuning.FloatLean;
            PatchGroup calm = null;
            _shoreBack = () =>
            {
                (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveStreets) = tuning;
                Settings.FloodSwim.Value = swim;
                Settings.Floating.Value = floating;
                Disasters.Tuning.FloatLean = lean;
                if (traffic && cars.HasValue) traffic.bTrafficEnabled = cars.Value;
                calm?.Harmony.UnpatchSelf();
            };
            HookLog(null);
            try
            {
                if (traffic) traffic.bTrafficEnabled = false;
                calm = ModPatches.Group(this, "test land no knockout " + (++_groups), g => g.Patch(g.Method(typeof(RagdollController), "Knockout"),
                    prefix: new HarmonyMethod(typeof(SelfTest), nameof(RefuseKnockout))));
                Check("land the knockout patch applies", calm.Active, calm.Error);
                Disasters.Weather.Tuning.Waves = 1;
                Disasters.Weather.Tuning.WaveStreets = 1;
                Settings.FloodSwim.Value = 0;
                Settings.Floating.Value = FloatingThings.Normal;
                // Cars lying on their side as the flood's own design has it would count against the waves.
                Disasters.Tuning.FloatLean = 0;
                _landCars.Clear();
                w.Set(w.Storm, 3000f);
                yield return SetTimeAndWait(DayTime);

                yield return Guard("L0 cars", LandCarsDown(), 120f);
                yield return Guard("L1 wide road", LandFloats(), 200f);
                yield return Guard("L2 square", LandThings(), 200f);
                yield return Guard("L3 upstairs", LandUpstairs(), 120f);
                yield return Guard("L edge pictures", LandEdge(), 150f);
                yield return Guard("L motion", LandMotion(), 150f);
                Info($"DATA land cars after the 44 m rows: {LandCarsLine()}");
                yield return Guard("L4 boat", LandBoat(), 200f);
                Info($"DATA land cars after the big flood: {LandCarsLine()}");
                foreach (var one in _landCars.Where(c => c.Dented || c.Flipped || c.Destroyed || (c.Gone && c.GoneFrom < 100f)))
                    Info($"DATA land car {one.Name} ours {one.Ours}: dented {one.Dented}, flipped {one.Flipped}, destroyed {one.Destroyed}, gone {one.Gone} at {one.GoneFrom:F0} m, health {one.Health}, least seen {one.Least}");
                yield return Guard("L5 cost", LandCost(), 150f);
                yield return Guard("L6 stop", LandStop(w), 150f);
                Check("land no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Unpin();
                RestoreShore();
                UnhookLog();
                RestoreClock();
                RestoreSky();
                _shoreCars.Clear();
                _landCars.Clear();
                Teleport(Character(), home);
            }
        }

        // Four cars of ours in the square and on the wide road, and every road car the world has near, before the water.
        private IEnumerator LandCarsDown()
        {
            yield return Teleport(new Vector3(ShoreDocks.x, (float)Math.Max(Sea.Ground(ShoreDocks.x, ShoreDocks.z), Sea.Flat), ShoreDocks.z));
            var boats = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.GetComponent<PlayerBoatMovement>() && !v.GetComponent<PlayerSeaPlaneMovement>() && !Candidates.Occupied(v))
                .OrderBy(Mass).ToList();
            Info($"DATA land boats at the docks: {string.Join(", ", boats.Select(v => $"{v.name} {Mass(v):F0} kg"))}");
            foreach (var v in boats)
            {
                var reference = HawkNetworkManager.DefaultInstance.GetNetworkAssetReference(v.GetAssetId());
                if (reference == null) continue;
                _landBoat = reference.AssetGUID;
                break;
            }
            yield return Teleport(LandAt(LandSquare) + new Vector3(6f, 0f, 6f));
            string address = _landCar = VehicleAddress(v => PlainCar(v) && (v.name.Contains("Saloon") || v.name.Contains("Taxi")));
            if (address == null) { Check("L0 a saloon or taxi to copy", false); yield break; }
            var spots = new[] { LandAt(LandSquare) + new Vector3(4f, 0f, 0f), LandAt(LandSquare) + new Vector3(-6f, 0f, -5f),
                                LandAt(LandWide) + new Vector3(3f, 0f, 3f), LandAt(LandWide) + new Vector3(-4f, 0f, -4f) };
            foreach (var spot in spots) yield return Spawn(address, OnGround(spot, 1.2f), _shoreCars, "land car", false);
            yield return Wait(4f);
            foreach (var one in _shoreCars)
                if (one.Original) LandWatch(one.Original.GetComponent<PlayerVehicle>(), true);
            foreach (var car in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
                if (car && car.gameObject.activeInHierarchy && ModInterop.As<PlayerVehicleRoad>(car) != null
                    && Vector3.Distance(car.transform.position, LandSquare + Vector3.up * car.transform.position.y) < 250f)
                    LandWatch(car, false);
            Info($"DATA land cars before: {LandCarsLine()}");
        }

        private IEnumerator LandFloats()
        {
            var road = LandAt(LandWide);
            yield return Teleport(road);
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            yield return ShoreRaise(44, up);
            if (!up.Ok) { Check("L1 the water at 44", false, $"level {Sea.Level:F2}"); yield break; }
            yield return LandAlive();
            Teleport(Character(), new Vector3(road.x, 42.5f, road.z));
            yield return ShoreAwait("player afloat", () => SeaPeople.Floats(Presser), 15f, () => $"at {Character().GetPlayerPosition():F1}");
            yield return Wait(3f);
            int steps = 0, near = 0;
            double crest = 0, trough = 0, hipTop = -100;
            int above = 0, below = 0, spell = 0, longest = 0;
            bool died = false;
            float end = Time.time + 32f;
            while (Time.time < end)
            {
                yield return new WaitForFixedUpdate();
                var character = Character();
                if (!character || character.IsDead()) { died = true; break; }
                var hip = character.GetHipRigidbody().position;
                crest = Math.Max(crest, LandWave(road));
                trough = Math.Min(trough, LandWave(road));
                hipTop = Math.Max(hipTop, hip.y - Sea.Level);
                steps++;
                double over = hip.y - ModSea.Surface(hip.x, hip.z);
                if (Math.Abs(over) <= 1.0) near++;
                if (over > 1.0) above++;
                spell = over < -1.0 ? spell + 1 : 0;
                longest = Math.Max(longest, spell);
                if (over < -1.0) below++;
                LandLookAtCars();
            }
            Info($"DATA land L1 crest {crest:F2} m, trough {trough:F2} m at the wide road, hip {near} of {steps} steps within 1 m, hip up to {hipTop:F2} m, player at {Character().GetPlayerPosition():F1}");
            double under = longest * Time.fixedDeltaTime;
            string shares = $"{near} of {steps} within 1 m ({100.0 * near / Math.Max(1, steps):F1} %), {100.0 * above / Math.Max(1, steps):F1} % over +1 m, "
                            + $"{100.0 * below / Math.Max(1, steps):F1} % under -1 m, longest spell under -1 m {under:F2} s";
            Info($"DATA land L1 {shares}");
            Check("L1 the player floats in the big waves: hip within 1 m of the water in 75 % of steps, never over 2 s under -1 m",
                  steps > 100 && near >= 0.75 * steps && under <= 2, shares);
            Check("L1 a crest over 2.5 m and a trough under -1.4 m at the wide road", crest > 2.5 && trough < -1.4, $"{crest:F2} and {trough:F2} m");
            Check("L1 alive", !died);

            var eye = LandEye(new Vector3(road.x, 44f, road.z), 16f, 3.5f, 0f);
            yield return Pin(eye, new Vector3(road.x, 44.5f, road.z - 15f));
            var south = road + new Vector3(0f, 0f, -25f);
            yield return LandMoment("road-front-25m-off", t => Sea.Surface(south.x, south.z, t));
            var close = road + new Vector3(0f, 0f, -4f);
            yield return LandMoment("road-front-arrives", t => Sea.Surface(close.x, close.z, t));
            yield return LandMoment("road-trough", t => Sea.Surface(road.x, road.z, t), true);
            Unpin();
        }

        private IEnumerator LandThings()
        {
            var square = LandAt(LandSquare);
            yield return Teleport(square);
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            yield return ShoreRaise(44, up);
            if (!up.Ok) { Check("L2 the water at 44", false, $"level {Sea.Level:F2}"); yield break; }
            Wet.Debris.Piece crate = null;
            yield return ShoreAwait("crate", () => (crate = crate ?? Wet.Debris.Put("crate", new Vector3(square.x - 4f, (float)Sea.Level - 0.3f, square.z))) != null,
                                    20f, () => $"put {crate != null}");
            var car = _shoreCars.Count > 0 && _shoreCars[0].Original ? _shoreCars[0].Original.GetComponent<Rigidbody>() : null;
            Func<bool> floats = () => car && Wet.Floaters.All.Any(b => b.Body == car);
            yield return ShoreAwait("car afloat", floats, 30f, () => car ? $"car at {car.position:F1}" : "no car");
            yield return Wait(5f);
            double boxFast = 0, carFast = 0, crest = 0, trough = 0;
            var boxOver = new List<double>();
            var carOver = new List<double>();
            float end = Time.time + 25f;
            int step = 0;
            while (Time.time < end)
            {
                yield return new WaitForFixedUpdate();
                crest = Math.Max(crest, LandWave(square));
                trough = Math.Min(trough, LandWave(square));
                if (crate != null && crate.Root && crate.Root.activeSelf)
                {
                    var body = crate.Float.Body;
                    boxFast = Math.Max(boxFast, body.velocity.magnitude);
                    boxOver.Add(body.position.y - ModSea.Surface(body.position.x, body.position.z));
                }
                if (car)
                {
                    carFast = Math.Max(carFast, car.velocity.magnitude);
                    carOver.Add(car.position.y - ModSea.Surface(car.position.x, car.position.z));
                }
                LandLookAtCars();
                if (++step % 100 == 0)
                    Info($"DATA land L2 {step}: crate {(crate != null && crate.Root ? crate.Root.transform.position.ToString("F1") : "none")}, car {(car ? car.position.ToString("F1") : "none")}, up.y {(car ? car.transform.up.y.ToString("F2") : "-")}");
            }
            Info($"DATA land L2 crest {crest:F2} m, trough {trough:F2} m at the square; crate fastest {boxFast:F1} m/s, car fastest {carFast:F1} m/s");
            foreach (var (name, over, fast) in new[] { ("crate", boxOver, boxFast), ("car", carOver, carFast) })
            {
                if (over.Count < 100) { Check($"L2 the {name} is not lost", false, $"{over.Count} steps seen"); continue; }
                // Against its own usual height over the water.
                double usual = over.OrderBy(v => v).ElementAt(over.Count / 2);
                int near = over.Count(v => Math.Abs(v - usual) <= 1.2);
                Check($"L2 the {name} is not lost", step - over.Count < 50, $"seen in {over.Count} of {step} steps");
                // The owner's big waves on land: mostly up and down, and no harder than the open sea's 13.4 m/s in the offline sim.
                Info($"DATA land L2 {name} fastest {fast:F1} m/s");
                Check($"L2 the {name} stays under the open sea's 13.4 m/s", fast <= 13.4, $"{fast:F1} m/s");
                Check($"L2 the {name} is within 1.2 m of the water 80 % of the time", near >= 0.8 * over.Count,
                      $"{near} of {over.Count} about its usual {usual:F2} m");
            }
            var target = new Vector3(square.x, 44f, square.z);
            yield return Pin(LandEye(target, 20f, 4f), target);
            yield return LandMoment("square", t => Sea.Surface(square.x, square.z, t));
            // From over the roofs, looking down the city the way the waves come.
            yield return Pin(target + new Vector3(0f, 28f, 25f), target + new Vector3(0f, 0f, -120f));
            yield return LandMoment("square-from-a-roof", t => Sea.Surface(square.x, square.z - 30f, t));
            Unpin();
        }

        // A floor over y 45.5 under a roof over y 50, with walls round it, near the wide road.
        private static bool LandFloor(out Vector3 floor)
        {
            floor = default;
            for (float r = 0f; r <= 120f; r += 3f)
                for (int a = 0; a < 360; a += 10)
                {
                    var p = new Vector3(LandWide.x, 0f, LandWide.z) + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                    SeaDepth.House(p.x, p.z, out var share, out var top);
                    if (share < 0.99 || top < 50) continue;
                    var from = new Vector3(p.x, (float)top + 6f, p.z);
                    foreach (var hit in Physics.RaycastAll(from, Vector3.down, 40f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                                               .OrderByDescending(h => h.point.y))
                    {
                        if (hit.point.y < 45.5f || hit.point.y > top - 2.5 || hit.normal.y < 0.9f) continue;
                        var stand = hit.point + Vector3.up * 1f;
                        if (!Physics.Raycast(stand, Vector3.up, 4f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                        int walls = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right }
                            .Count(way => Physics.Raycast(stand, way, 9f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore));
                        if (walls < 3) continue;
                        floor = hit.point;
                        return true;
                    }
                }
            return false;
        }

        private IEnumerator LandUpstairs()
        {
            yield return Teleport(LandAt(LandWide));
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            yield return ShoreRaise(44, up);
            if (!up.Ok) { Check("L3 the water at 44", false, $"level {Sea.Level:F2}"); yield break; }
            if (!LandFloor(out var floor)) { Skip("L3 upstairs", "no floor found under a roof near the wide road"); yield break; }
            yield return LandAlive();
            Teleport(Character(), floor + Vector3.up * 0.3f);
            yield return Wait(3f);
            double began = Character().GetHipRigidbody().position.y, lifted = 0, over = -100;
            float end = Time.time + 10f;
            while (Time.time < end)
            {
                yield return new WaitForFixedUpdate();
                var hip = Character().GetHipRigidbody().position;
                lifted = Math.Max(lifted, hip.y - began);
                over = Math.Max(over, LandWave(hip));
            }
            Info($"DATA land L3 floor {floor:F1}, player at {Character().GetPlayerPosition():F1}, surface up to {over:F2} m over the level there, hip rose {lifted:F2} m");
            Check("L3 upstairs no water over the still level + 0.35 m, and the player is not lifted", over <= 0.35 && lifted < 0.6,
                  $"{over:F2} m, rose {lifted:F2} m");
            // Out of the window that looks farthest south.
            var eye = floor + Vector3.up * 1.6f;
            var out_ = Enumerable.Range(0, 24).Select(i => Quaternion.Euler(0, i * 15, 0) * Vector3.forward)
                .OrderByDescending(d => (Physics.Raycast(eye, d, out var hit, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore) ? hit.distance : 60f) - d.z * 5f)
                .First();
            yield return Pin(eye, eye + out_ * 10f + Vector3.down * 2f);
            yield return LandMoment("upstairs-window", t => Sea.Surface(eye.x + 12f * out_.x, eye.z + 12f * out_.z, t));
            Unpin();
        }

        private IEnumerator LandEdge()
        {
            yield return Teleport(LandAt(LandFloodEdge));
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            yield return ShoreRaise(44, up);
            if (!up.Ok) { Check("L edge: the water at 44", false, $"level {Sea.Level:F2}"); yield break; }
            // The nearest place to the plan's where the still water ends.
            Vector3 edge = LandAt(LandFloodEdge);
            for (float r = 0f; r <= 80f; r += 2f)
            {
                var found = Enumerable.Range(0, 36).Select(i => LandFloodEdge + Quaternion.Euler(0, i * 10, 0) * Vector3.forward * r)
                    .Where(p => Math.Abs(Sea.Ground(p.x, p.z) - 44) < 0.5).Take(1).ToList();
                if (found.Count == 0) continue;
                edge = LandAt(found[0]);
                break;
            }
            Info($"DATA land edge at {edge:F1}");
            var eye = LandEye(edge + Vector3.up, 16f, 8f, 90f);
            yield return Pin(eye, edge);
            Func<double, double> water = t => Sea.Surface(edge.x, edge.z, t) - edge.y;
            yield return LandMoment("edge-wave-up", water);
            yield return LandMoment("edge-wave-back", water, true);
            Unpin();
        }

        // Six pictures a second apart of one crest passing in the narrow street.
        private IEnumerator LandMotion()
        {
            var street = LandAt(LandNarrow);
            yield return Teleport(street);
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            yield return ShoreRaise(44, up);
            if (!up.Ok) { Check("L motion: the water at 44", false, $"level {Sea.Level:F2}"); yield break; }
            var target = new Vector3(street.x, 44.5f, street.z);
            var eye = LandEye(target, 18f, 4.5f);
            yield return Pin(eye, target);
            double from = Time.time + 6, at = from, high = -100;
            for (double t = from; t < from + 20; t += 0.1)
            {
                double y = Sea.Surface(street.x, street.z, t);
                if (y > high) { high = y; at = t; }
            }
            for (int k = 0; k < 6; k++)
            {
                double moment = at - 3 + k;
                yield return ShoreAwait($"motion {k}", () => Time.time >= moment - 0.02, 40f, () => $"time {Time.time:F2} of {moment:F2}");
                Info($"DATA land motion {k}: taken at {Time.time - at:F2} s from the crest, water {LandWave(street):F2} m");
                yield return PinnedShot($"land-motion-{k}");
            }
            Unpin();
        }

        private IEnumerator LandBoat()
        {
            var square = LandAt(LandSquare);
            yield return LandAlive();
            // High up from the start: on the ground the player would be 20 m under once the water is raised.
            Teleport(Character(), new Vector3(square.x, 60f, square.z));
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            yield return ShoreRaise(59, up);
            if (!up.Ok) { Check("L4 the water at 59", false, $"level {Sea.Level:F2}"); yield break; }
            yield return LandAlive();
            yield return Teleport(new Vector3(square.x, 58.5f, square.z));
            Rigidbody body = null;
            string address = _landBoat;
            if (address == null) Skip("L4 boat", "no boat at the docks to copy");
            else
            {
                var made = new List<Tracked>();
                yield return Spawn(address, new Vector3(square.x + 3f, 61f, square.z), made, "a boat", false);
                var boat = made.Count > 0 && made[0].Original ? made[0].Original.GetComponent<PlayerVehicle>() : null;
                if (boat)
                {
                    body = boat.GetComponent<Rigidbody>();
                    yield return Wait(3f);
                    yield return LandAlive();
                    Teleport(Character(), body.position + Vector3.up * 2f);
                    yield return Wait(1.5f);
                    boat.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
                    var seated = new Outcome();
                    yield return Until(() => Presser.IsSeated == true, 8f, seated);
                    Info($"DATA land L4 boat {boat.name} at {body.position:F1}, seated {seated.Ok}");
                }
            }
            double crest = 0, trough = 0, deepest = 0;
            string died = null;
            float end = Time.time + 30f;
            int step = 0;
            while (Time.time < end)
            {
                yield return new WaitForFixedUpdate();
                var at = body ? body.position : square;
                crest = Math.Max(crest, LandWave(at));
                trough = Math.Min(trough, LandWave(at));
                if (body) deepest = Math.Max(deepest, ModSea.Surface(at.x, at.z) - at.y);
                var character = Character();
                if (died == null && (!character || character.IsDead()))
                    died = $"at step {step}, boat at {at:F1}, {LandWave(at):F1} m wave, player at {(character ? character.GetPlayerPosition().ToString("F1") : "none")}";
                LandLookAtCars();
                if (++step % 250 == 0) Info($"DATA land L4 {step}: boat {(body ? body.position.ToString("F1") : "none")}, wave {LandWave(at):F2}, seated {Presser.IsSeated}");
            }
            Info($"DATA land L4 crest {crest:F2} m, trough {trough:F2} m, boat at most {deepest:F1} m under, seated at the end {Presser.IsSeated}, {died ?? "alive"}");
            Info($"DATA land L4 crest where the boat drifted {crest:F2} m, trough {trough:F2}");
            if (address != null) Check("L4 the boat is not lost", body && deepest < 5, body ? $"at most {deepest:F1} m under" : "gone");
            if (died != null) Info("DATA land L4 the player did not stay alive: " + died);
            var target = new Vector3(square.x, 59f, square.z);
            yield return Pin(target + new Vector3(-12f, 12f, 35f), target + new Vector3(0f, 0f, -15f));
            yield return LandMoment("square-big-flood", t => Sea.Surface(square.x, square.z - 15f, t));
            double seen = Sea.Surface(square.x, square.z - 15f, Time.time) - Sea.Level;
            Check("L4 a crest over 6 m in the big flood", seen > 6, $"{seen:F2} m at the square as pictured");
            Unpin();
        }

        private IEnumerator LandCost()
        {
            var square = LandAt(LandSquare);
            yield return LandAlive();
            yield return Teleport(square);
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            yield return ShoreRaise(44, up);
            if (!up.Ok) { Check("L5 the water at 44", false, $"level {Sea.Level:F2}"); yield break; }
            var target = new Vector3(square.x, 44f, square.z);
            yield return Pin(LandEye(target, 20f, 5f), target);
            _vsync = QualitySettings.vSyncCount;
            _cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var runs = new (double Median, double Worst, double Step, double Fill)[2];
            for (int on = 0; on < 2; on++)
            {
                Disasters.Weather.Tuning.WaveStreets = on;
                yield return Wait(2f);
                WaveView.ResetTimes();
                SeaCost.Reset();
                var before = Enumerable.Range(0, ModSea.CostSlots).Select(ModSea.CostEver).ToArray();
                float fixedBegan = Time.fixedTime;
                var times = new List<float>();
                float until = Time.realtimeSinceStartup + 8f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    times.Add(Time.unscaledDeltaTime * 1000f);
                }
                times.Sort();
                int fills = WaveView.Fills.Sum();
                double steps = Math.Max(1, (Time.fixedTime - fixedBegan) / Time.fixedDeltaTime);
                var physics = new[] { SeaCost.Slot.SeaPeople, SeaCost.Slot.SeaClimb, SeaCost.Slot.SeaThings, SeaCost.Slot.WaveBoats };
                double step = physics.Sum(s => ModSea.CostEver((int)s) - before[(int)s]) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / steps;
                runs[on] = (times[times.Count / 2], times[times.Count - 1], step, fills == 0 ? 0 : WaveView.FillMs.Sum() / fills);
                Info($"DATA land cost wavestreets {on}: frame median {runs[on].Median:F2} ms, worst {runs[on].Worst:F1}, sea's physics {step:F3} ms a step, worker fill {runs[on].Fill:F2} ms, focused {Application.isFocused}; {SeaCost.Line()}");
            }
            Disasters.Weather.Tuning.WaveStreets = 1;
            RestoreFrameRate();
            Unpin();
            double load = 0;
            try { load = double.Parse(File.ReadAllText(@"Z:\proc\loadavg").Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture); }
            catch (Exception e) { Info("DATA land the load can't be read: " + e.Message); }
            string detail = $"median {runs[0].Median:F2} then {runs[1].Median:F2} ms, physics {runs[0].Step:F3} then {runs[1].Step:F3}, worst {runs[1].Worst:F1} ms, load {load:F1}";
            if (load >= 8) Skip("L5 cost of the big waves", "the PC is busy: " + detail);
            else Check("L5 the big waves cost at most 0.5 ms of median frame and of physics, no frame over 25 ms",
                       runs[1].Median - runs[0].Median <= 0.5 && runs[1].Step - runs[0].Step <= 0.5 && runs[1].Worst <= 25, detail);
        }

        private IEnumerator LandStop(Weathers w)
        {
            yield return LandAlive();
            Wet.HighWater.StopSoon();
            // The storm over too: 0 alone leaves the sea to the weather, which this part set to a storm.
            w.Set(w.Calm, 3000f);
            Disasters.Weather.Tuning.WaveNow = 0.001;
            yield return ShoreAwait("flat after stop", () => Math.Abs(Sea.Level - Sea.Flat) < 0.05 && Sea.Height < 0.2, 45f,
                                    () => $"level {Sea.Level:F2}, height {Sea.Height:F2}");
            yield return Wait(8f);
            var at = Character().GetPlayerPosition();
            double wave = Math.Abs(ModSea.Surface(at.x, at.z) - Sea.Level), ground = Sea.Ground(at.x, at.z);
            Check("L6 after Stop all the water is flat at 6.5 and the waves under 0.2 m",
                  Math.Abs(Sea.Level - Sea.Flat) < 0.05 && Sea.Height < 0.2, $"level {Sea.Level:F2}, height {Sea.Height:F2}, at the player {wave:F2} m");
            Check("L6 the player is on dry ground", !SeaPeople.Floats(Presser) && !Character().IsDead() && at.y > Sea.Flat,
                  $"at {at:F1}, ground {ground:F1}");
            yield return Shot("land-after-stop");
        }
    }
}
