// Mode = flood5, part T: cars in deep water at the top of the city flood, with a tornado beside them, one that burns out, and
// the log line for slow spells. "DATA T" lines carry the numbers. The round part tcars is part T alone, without the slow
// spell. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        /// <summary>Over the sea bed here the water is over 50 m deep at the top.</summary>
        private static readonly Vector3 F5Deep = new Vector3(-41f, 0f, -554f);

        // For T3, after "Stop all": the two cars with where they were first in the water, and the wreck.
        private readonly List<(GameObject Car, string Name, Vector3 Dropped)> _f5Sunk = new List<(GameObject, string, Vector3)>();
        private GameObject _f5Wreck;
        private bool _f5Burnt;
        private GameObject _f5Awake;

        // The nearest flat roof over y 52 round the deep place, not right beside it.
        private bool F5DeepRoof(out Vector3 roof)
        {
            float best = float.MaxValue;
            roof = default;
            for (float x = -120f; x <= 120f; x += 4f)
                for (float z = -120f; z <= 120f; z += 4f)
                {
                    float far = x * x + z * z;
                    if (far < 40f * 40f || far > 120f * 120f || far >= best) continue;
                    var from = new Vector3(F5Deep.x + x, 200f, F5Deep.z + z);
                    if (!Physics.Raycast(from, Vector3.down, out var hit, 150f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        || hit.point.y <= 52f || hit.normal.y < 0.95f) continue;
                    best = far;
                    roof = hit.point;
                }
            return best < float.MaxValue;
        }

        private static string F5Address(string start) => VehicleAddress(v => v.name.StartsWith(start, StringComparison.Ordinal));

        private static short F5Health(GameObject car)
        {
            var hull = car ? car.GetComponent<PlayerVehicleDestructable>() : null;
            return hull ? hull.vehicleHealth : (short)-1;
        }

        private static string F5State(GameObject car)
        {
            if (!car) return "gone";
            var body = car.GetComponent<Rigidbody>();
            var at = body.worldCenterOfMass;
            var floating = Wet.Floaters.All.FirstOrDefault(x => x.Ride != null && x.Body == body);
            var seen = Wet.Guard.Of(car);
            return $"y {F5N(at.y)} sea {F5N(ModSea.Surface(at.x, at.z))} health {F5Health(car)} carried {ObjectCatch.Carrying(car.GetComponent<PlayerVehicle>())} "
                   + $"share {(floating == null ? "-" : F5N(floating.Share))} known {seen.Known} owned {seen.Owned} "
                   + $"pinned {VehicleWake.Locked(car.GetComponent<PlayerVehicle>())}";
        }

        private static bool F5InSea(GameObject car) =>
            car && car.GetComponent<PlayerVehicle>().GetVehicleMovementBase() is var movement && movement && movement.IsInWater();

        // The game pins a new car where it was made while no player is near: it would hang in the air. Free until the guard has it.
        private IEnumerator F5Drop(string address, Vector3 at, List<Tracked> into, string name)
        {
            int before = into.Count;
            yield return Spawn(address, at, into, name, false);
            if (into.Count == before || !into[before].Original) yield break;
            var car = into[before].Original.GetComponent<PlayerVehicle>();
            if (!_f5Awake) _f5Awake = new GameObject("self-test keeps the cars awake");
            ModSea.WakeNear(car);                       // first: with its colliders off the game refuses to unpin it
            car.AddNotAllowedOptimizationHandle(_f5Awake);
            car.SetIsOptimized(false);
        }

        private void F5LetGo(GameObject car)
        {
            if (car && _f5Awake) car.GetComponent<PlayerVehicle>().RemoveNotAllowedOptimizationHandle(_f5Awake);
        }

        private IEnumerator F5Lost(bool slow = true)
        {
            _f5Sunk.Clear();
            _f5Wreck = null;
            _f5Burnt = false;
            var lines = new List<(float At, string Text)>();
            EventHandler<LogEventArgs> hear = (_, e) => lines.Add((Time.realtimeSinceStartup, e.Data?.ToString() ?? ""));
            Plugin.Write.LogEvent += hear;
            try
            {
                // Part E leaves the tier at which only five cars float.
                Disasters.Tuning.FloatTier = 3;
                if (!F5DeepRoof(out var roof)) { Skip("H T lost cars", "no roof over y 52 within 120 m of the deep place"); yield break; }
                Info($"DATA T roof at {roof:F1}");
                yield return Teleport(roof);
                string pickup = F5Address("Vehicle_Pickup"), saloon = F5Address("Vehicle_Saloon"), plain = VehicleAddress(PlainCar);
                if (pickup == null || saloon == null)
                    Info($"DATA T no pickup ({pickup != null}) or saloon ({saloon != null}) loaded to copy: a plain car instead");
                pickup ??= plain;
                saloon ??= plain;
                if (pickup == null || saloon == null) { Skip("H T lost cars", "no car loaded to copy"); yield break; }

                // T1: thirty hits between them in the sea.
                var cars = new List<Tracked>();
                var spots = new[] { F5Deep, F5Deep + new Vector3(10f, 0f, 0f) };
                for (int i = 0; i < 2; i++)
                {
                    var at = spots[i];
                    at.y = (float)ModSea.Surface(at.x, at.z) + 5f;
                    yield return F5Drop(i == 0 ? pickup : saloon, at, cars, i == 0 ? "deep pickup" : "deep saloon");
                }
                if (cars.Count < 2 || cars.Any(c => !c.Original)) { Skip("H T lost cars", "the cars didn't appear"); yield break; }
                float dropped = Time.realtimeSinceStartup;
                var afloat = new float[2];
                var freed = new bool[2];
                void Floated(int i)
                {
                    var car = cars[i].Original;
                    if (!car || afloat[i] > 0f) return;
                    var at = car.GetComponent<Rigidbody>().worldCenterOfMass;
                    if (Math.Abs(at.y - ModSea.Surface(at.x, at.z)) <= 2) afloat[i] = Time.realtimeSinceStartup - dropped;
                }
                // From the moment the guard has a car, the mod alone must keep it: no hit before that.
                bool Both()
                {
                    bool both = true;
                    for (int i = 0; i < 2; i++)
                    {
                        var car = cars[i].Original;
                        Floated(i);
                        if (!freed[i] && car && Wet.Guard.Of(car).Known)
                        {
                            F5LetGo(car);
                            freed[i] = true;
                        }
                        both &= freed[i] && F5InSea(car);
                    }
                    return both;
                }
                var there = new Outcome();
                yield return Until(Both, 10f, there);
                Check("H T1 both cars are in the sea and known within 10 s", there.Ok,
                      $"{F5N(there.Seconds)} s; " + string.Join("; ", cars.Select(c => $"{c.Name} {F5State(c.Original)}")));
                if (!there.Ok)
                {
                    Skip("H T lost cars", "the cars never reached the guard: the rest of T is left out");
                    yield break;
                }
                for (int i = 0; i < 2; i++) _f5Sunk.Add((cars[i].Original, cars[i].Name, spots[i]));
                float hit = Time.realtimeSinceStartup;
                int hits = 0;
                while (hits < 15 || Time.realtimeSinceStartup - hit < 20f)
                {
                    for (int i = 0; i < 2; i++) Floated(i);
                    if (hits < 15 && Time.realtimeSinceStartup - hit >= 0.6f)
                    {
                        hit = Time.realtimeSinceStartup;
                        hits++;
                        foreach (var car in cars.Where(c => c.Original))
                            car.Original.GetComponent<PlayerVehicleDestructable>().ServerDamage(10);
                    }
                    yield return new WaitForSeconds(0.1f);
                }
                for (int i = 0; i < 2; i++) Info($"DATA T1 {cars[i].Name}: afloat after {F5N(afloat[i])} s, {F5State(cars[i].Original)}");
                Check("H T1 no fire: both cars there after 15 hits, with health 21 or more", cars.All(c => c.Original && F5Health(c.Original) >= 21),
                      string.Join(", ", cars.Select(c => $"{c.Name} {F5Health(c.Original)}")));
                Check("H T1 both float within 8 s of the drop", afloat.All(a => a > 0f && a <= 8f), string.Join(", ", afloat.Select(a => F5N(a))));

                // The other way out of a fire: one hit that takes all its health, in the sea.
                const string putOut = "H T1 one hit of 200 on the saloon in the sea: put out, still there";
                var burning = cars[1].Original;
                if (!F5InSea(burning)) Skip(putOut, "the saloon isn't in the sea: " + F5State(burning));
                else
                {
                    int before = lines.Count;
                    burning.GetComponent<PlayerVehicleDestructable>().ServerDamage(200, false, true);
                    yield return Wait(8f);
                    var said = lines.Skip(before).FirstOrDefault(l => l.Text.Contains("the sea put out")).Text;
                    Check(putOut, said != null && burning && burning.activeInHierarchy && Wet.Guard.Of(burning).Known,
                          $"{said ?? "no line"}; {F5State(burning)}");
                }

                // T2: a tornado beside them.
                int lost = Wet.Guard.Lost, told = lines.Count;
                var between = (spots[0] + spots[1]) / 2f;
                between.y = (float)ModSea.Surface(between.x, between.z);
                var plan = Aim(between, 45, F5Seed, 10, out _);
                bool started = Engine.Start(plan, _lead);
                Check("H T2 the tornado starts", started, Engine.LastRefusal ?? "");
                float until = Time.realtimeSinceStartup + 60f;
                int carried = 0;
                while (started && Time.realtimeSinceStartup < until)
                {
                    foreach (var car in cars)
                    {
                        Info($"DATA T2 {car.Name}: {F5State(car.Original)}");
                        if (car.Original && ObjectCatch.Carrying(car.Original.GetComponent<PlayerVehicle>())) carried++;
                    }
                    yield return Wait(1f);
                }
                Engine.StopTornados();
                yield return Until(() => Engine.Vortexes.Count == 0, 30f, new Outcome());
                yield return Wait(10f);
                var gone = lines.Skip(told).Where(l => l.Text.Contains(" is lost")).Select(l => l.Text).ToList();
                Info($"DATA T2 the tornado had a car in {carried} looks of a second");
                const string had = "H T2 the tornado had a car in at least one look", neither = "H T2 the tornado loses neither car";
                bool keptBoth = Wet.Guard.Lost == lost && gone.Count == 0 && cars.All(c => c.Original && Wet.Guard.Of(c.Original).Known);
                if (!started) Skip(had, "no tornado");
                else Check(had, carried > 0, $"{carried} looks");
                // A car the tornado never had says nothing about what it loses.
                if (keptBoth && carried == 0) Skip(neither, "the tornado never had a car");
                else Check(neither, keptBoth, $"{Wet.Guard.Lost - lost} lost, {string.Join(" | ", gone)}");
                if (!cars[0].Original) Check("H T3 the pickup was never a player's", false, "it is gone");
                else Check("H T3 the pickup was never a player's", Wet.Guard.Of(cars[0].Original) is var one && one.Known && !one.Owned,
                           F5State(cars[0].Original));

                // The pickup: it leaves a wreck. A burned-out scooter, the plain car here, is just destroyed by the game.
                yield return F5Wreck(pickup, lines);
                if (slow) yield return F5Slow(lines);
            }
            finally
            {
                Plugin.Write.LogEvent -= hear;
                if (_f5Awake) Object.Destroy(_f5Awake);
                _f5Awake = null;
            }
            // Without the slow spell the player stays on the deep roof, so the cars' chunk stays loaded.
            if (!slow) yield break;
            F5Stand(_f4Roof + Vector3.up * 0.5f);
            yield return Wait(5f);
        }

        // T4: one that burns out in the air, after the guard has had it in the water.
        private IEnumerator F5Wreck(string address, List<(float At, string Text)> lines)
        {
            const string name = "H T4 a car that burns out in the air: its wreck is kept";
            var made = new List<Tracked>();
            Vector3 at = default;
            // Clear of the other cars, and near enough to the roof that floating still takes it.
            bool Taken() => Object.FindObjectsOfType<PlayerVehicle>()
                .Any(v => new Vector2(v.transform.position.x - at.x, v.transform.position.z - at.z).magnitude < 8f);
            at = F5Deep;
            for (int i = 0; i < 3 && Taken(); i++) at.x += 12f;
            at.y = (float)ModSea.Surface(at.x, at.z) + 2f;
            yield return F5Drop(address, at, made, "car to burn");
            if (made.Count == 0) { Skip(name, "the car didn't appear"); yield break; }
            _f5Burnt = true;
            var car = made[0].Original;
            var known = new Outcome();
            yield return Until(() => Wet.Guard.Of(car).Known, 10f, known);
            F5LetGo(car);
            if (!known.Ok) { Check(name, false, "the guard never had it: " + F5State(car)); yield break; }
            var body = car.GetComponent<Rigidbody>();
            body.isKinematic = true;
            var up = new Vector3(at.x, (float)ModSea.Surface(at.x, at.z) + 12f, at.z);
            body.position = up;
            car.transform.position = up;
            var movement = car.GetComponent<PlayerVehicle>().GetVehicleMovementBase();
            var lifted = new Outcome();
            yield return Until(() => !movement.IsInWater(), 3f, lifted);
            if (!lifted.Ok) { Check(name, false, "still in the sea after it was lifted, where no fire burns: " + F5State(car)); yield break; }
            var before = new HashSet<PlayerVehicle>(Object.FindObjectsOfType<PlayerVehicle>());
            int told = lines.Count;
            car.GetComponent<PlayerVehicleDestructable>().ServerDamage(200, false, true);
            yield return Wait(8f);
            var said = lines.Skip(told).FirstOrDefault(l => l.Text.Contains("burned out, its wreck is kept")).Text;
            _f5Wreck = Object.FindObjectsOfType<PlayerVehicle>().Where(v => !before.Contains(v))
                .OrderBy(v => (v.transform.position - up).sqrMagnitude).Select(v => v.gameObject).FirstOrDefault();
            if (_f5Wreck) _spawned.Add(_f5Wreck);
            Check(name, said != null && _f5Wreck && Wet.Guard.Of(_f5Wreck).Known,
                  $"{said ?? "no line"}; wreck {(_f5Wreck ? _f5Wreck.name : "none")}, the car "
                  + (car ? $"{car.name} still an object, active {car.activeInHierarchy}, health {F5Health(car)}" : "gone"));
        }

        // T5: the game held up in every frame for 4 s.
        private IEnumerator F5Slow(List<(float At, string Text)> lines)
        {
            const string name = "H T5 one slow spell is told, begun and over";
            if (!Application.isFocused) { Skip(name, "the game's window isn't focused, so the mod times nothing"); yield break; }
            yield return Wait(30f);
            float from = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - from < 4f)
            {
                System.Threading.Thread.Sleep(120);
                yield return null;
            }
            yield return Wait(6f);
            var before = lines.Where(l => l.At >= from - 30f && l.At < from && l.Text.StartsWith("slow:", StringComparison.Ordinal)).ToList();
            var after = lines.Where(l => l.At >= from && l.Text.StartsWith("slow:", StringComparison.Ordinal)).Select(l => l.Text).ToList();
            foreach (var line in after) Info("DATA T5 " + line);
            double Read(string line, string pattern)
            {
                var found = Regex.Match(line, pattern);
                return found.Success ? double.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture) : -1;
            }
            var over = after.FirstOrDefault(l => l.StartsWith("slow: over after", StringComparison.Ordinal)) ?? "";
            double seconds = Read(over, @"over after ([\d.]+) s"), ours = Read(over, @"ours ([\d.]+) ms"), steps = Read(over, @"([\d.]+) physics steps");
            Check("H T5 no slow spell in the 30 s before", before.Count == 0, string.Join(" | ", before.Select(l => l.Text)));
            Check(name, after.Count(l => l.StartsWith("slow: began", StringComparison.Ordinal)) == 1
                        && after.Count(l => l.StartsWith("slow: over", StringComparison.Ordinal)) == 1
                        && seconds >= 3 && seconds <= 6 && ours >= 0 && ours < 60 && steps >= 0 && steps <= 3.05,
                  $"{after.Count} lines, over after {seconds} s, ours {ours} ms, {steps} steps a frame");
        }

        // Round part tcars: part T alone, without the slow spell, in a medium flood held at its high level.
        private IEnumerator LostSection()
        {
            yield return F5Setup();
            yield return Teleport(F23Street);
            if (!F4Roof()) { Check("H a roof over y 50 near the street", false, "none within 80 m"); yield break; }
            F5Stand(_f4Roof + Vector3.up * 0.5f);
            yield return Wait(2f);
            Settings.FloodSize.Value = FloodSize.Medium;
            bool asked = FloodEvent.Summon(Presser, 1, FloodSize.Medium, 1);
            yield return F5Wait("flood begins", () => FloodEvent.Run != null || !FloodEvent.Live, 5f, () => FloodEvent.Debug());
            var run = FloodEvent.Run;
            Check("H the flood starts", asked && run != null, FloodEvent.LastRefusal ?? "");
            if (run == null) yield break;
            // The warning runs at the clock's own pace: TestFast only counts from the climb on.
            yield return F5Wait("climb", () => run.Phase >= FloodPhase.Climb, 70f, () => FloodEvent.Debug());
            run.TestFast = 20;
            var high = new Outcome();
            yield return F5Wait("high", () => run.Phase >= FloodPhase.High, 30f, () => FloodEvent.Debug(), high);
            run.TestFast = 0;
            Check("H tcars the flood is at its high level", high.Ok, $"level {ModSea.Level:F2}");
            if (!high.Ok) yield break;

            yield return Guard("H T lost cars", F5Lost(slow: false), 300f);
            Unpin();

            double from = ModSea.Level;
            Engine.StopAll();
            var flat = new Outcome();
            yield return F5Wait("flat", () => Math.Abs(ModSea.Level - F23Flat) < 0.001, 32f, () => $"level {ModSea.Level:F3}", flat);
            Check("H tcars the sea is flat within 32 s of Stop all", flat.Ok, $"from {from:F1}, level {ModSea.Level:F2}");
            // What is in view waits to be put back, so look at the sky until it is over.
            var up = Character().GetPlayerPosition() + Vector3.up * 40f;
            yield return Pin(up, up + new Vector3(0.1f, 10f, 0f));
            var done = new Outcome();
            yield return F5Wait("over", () => !Wet.HighWater.On && !FloodEvent.Live, 90f,
                                () => $"{FloodEvent.Debug()}, high water {Wet.HighWater.On}, putting back {Wet.HighWater.Putting}", done);
            Unpin();
            Check("H tcars the flood is over", done.Ok, FloodEvent.Debug());
            F5Try("T put back", F5PutBack);
            Check("H tcars the guard says nothing is lost", Wet.Guard.Lost == 0, $"{Wet.Guard.Lost} lost, {Wet.Guard.Waits} wait");
            Check("H tcars no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? "");
        }

        // T3 and T4, after "Stop all" of that flood: each car by its stop, or still waiting.
        private void F5PutBack()
        {
            if (_f5Sunk.Count == 0) { Skip("H T3 both deep cars are back by their stop, not inside each other", "part T had no cars"); return; }
            const string name = "H T3 both deep cars are back by their stop, not inside each other";
            // Both may have the same stop: the second stands beside the first, at most twice a car and its gap away.
            // A car the guard still has on its waiting list counts too.
            var off = new List<string>();
            var lots = new List<Wet.GuardRules.Lot>();
            foreach (var car in _f5Sunk)
            {
                if (!car.Car || !car.Car.activeInHierarchy) { off.Add(car.Name + " gone"); continue; }
                var t = car.Car.transform;
                var at = t.position;
                var stop = Wet.GuardRules.NearStop(car.Dropped.x, car.Dropped.z);
                float flat = new Vector2(at.x - (float)stop.X, at.z - (float)stop.Z).magnitude;
                bool waits = Wet.Guard.Of(car.Car).Waits;
                Info($"DATA T3 {car.Name}: at {at:F1}, {F5N(flat)} m from the stop at {stop.X:F0} {stop.Y:F0} {stop.Z:F0}, waits {waits}: "
                     + (flat <= 14f ? "by the stop" : waits ? "on the waiting list" : "neither"));
                if (flat > 14f && !waits) off.Add($"{car.Name} {flat:F1} m");
                lots.Add(Wet.Guard.LotOf(t, at, t.rotation));
            }
            if (lots.Count == 2 && Wet.GuardRules.Meets(lots[0], lots[1])) off.Add("inside each other");
            Check(name, off.Count == 0, string.Join(", ", off));
            const string wreck = "H T4 the wreck is there after the put-back";
            if (!_f5Burnt) Skip(wreck, "part T burned no car");
            else Check(wreck, _f5Wreck && _f5Wreck.activeInHierarchy, _f5Wreck ? $"{_f5Wreck.transform.position:F1}" : "none");
        }
    }
}
