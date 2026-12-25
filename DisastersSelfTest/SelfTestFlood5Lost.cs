// Mode = flood5, part T: cars in deep water at the top of the city flood, with a tornado beside them, one that burns out, and
// the log line for slow spells. "DATA T" lines carry the numbers. Test copies only.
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
                   + $"share {(floating == null ? "-" : F5N(floating.Share))} known {seen.Known} owned {seen.Owned}";
        }

        private IEnumerator F5Lost()
        {
            _f5Sunk.Clear();
            _f5Wreck = null;
            var lines = new List<(float At, string Text)>();
            EventHandler<LogEventArgs> hear = (_, e) => lines.Add((Time.realtimeSinceStartup, e.Data?.ToString() ?? ""));
            Plugin.Write.LogEvent += hear;
            try
            {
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
                    yield return Spawn(i == 0 ? pickup : saloon, at, cars, i == 0 ? "deep pickup" : "deep saloon", false);
                }
                if (cars.Count < 2 || cars.Any(c => !c.Original)) { Skip("H T lost cars", "the cars didn't appear"); yield break; }
                float dropped = Time.realtimeSinceStartup;
                var afloat = new float[2];
                float hit = dropped;
                int hits = 0;
                while (hits < 15 || Time.realtimeSinceStartup - hit < 20f)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var car = cars[i].Original;
                        if (!car || afloat[i] > 0f) continue;
                        var at = car.GetComponent<Rigidbody>().worldCenterOfMass;
                        if (Math.Abs(at.y - ModSea.Surface(at.x, at.z)) <= 2) afloat[i] = Time.realtimeSinceStartup - dropped;
                    }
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
                for (int i = 0; i < 2; i++)
                    if (cars[i].Original) _f5Sunk.Add((cars[i].Original, cars[i].Name, spots[i]));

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
                Check("H T2 the tornado loses neither car", Wet.Guard.Lost == lost && gone.Count == 0
                      && cars.All(c => c.Original && Wet.Guard.Of(c.Original).Known),
                      $"{Wet.Guard.Lost - lost} lost, {string.Join(" | ", gone)}");
                if (!cars[0].Original) Check("H T3 the pickup was never a player's", false, "it is gone");
                else Check("H T3 the pickup was never a player's", Wet.Guard.Of(cars[0].Original) is var one && one.Known && !one.Owned,
                           F5State(cars[0].Original));

                yield return F5Wreck(plain ?? pickup, lines);
                yield return F5Slow(lines);
            }
            finally { Plugin.Write.LogEvent -= hear; }
            F5Stand(_f4Roof + Vector3.up * 0.5f);
            yield return Wait(5f);
        }

        // T4: one that burns out in the air, after the guard has had it in the water.
        private IEnumerator F5Wreck(string address, List<(float At, string Text)> lines)
        {
            const string name = "H T4 a car that burns out in the air: its wreck is kept";
            var made = new List<Tracked>();
            var at = F5Deep + new Vector3(-12f, 0f, 0f);
            at.y = (float)ModSea.Surface(at.x, at.z) + 2f;
            yield return Spawn(address, at, made, "car to burn", false);
            if (made.Count == 0) { Skip(name, "the car didn't appear"); yield break; }
            var car = made[0].Original;
            var known = new Outcome();
            yield return Until(() => Wet.Guard.Of(car).Known, 10f, known);
            if (!known.Ok) { Check(name, false, "the guard never had it: " + F5State(car)); yield break; }
            var body = car.GetComponent<Rigidbody>();
            body.isKinematic = true;
            var up = new Vector3(at.x, (float)ModSea.Surface(at.x, at.z) + 12f, at.z);
            body.position = up;
            car.transform.position = up;
            yield return Wait(1f);
            var before = new HashSet<PlayerVehicle>(Object.FindObjectsOfType<PlayerVehicle>());
            int told = lines.Count;
            car.GetComponent<PlayerVehicleDestructable>().ServerDamage(200, false, true);
            yield return Wait(8f);
            var said = lines.Skip(told).FirstOrDefault(l => l.Text.Contains("burned out, its wreck is kept")).Text;
            _f5Wreck = Object.FindObjectsOfType<PlayerVehicle>().Where(v => !before.Contains(v))
                .OrderBy(v => (v.transform.position - up).sqrMagnitude).Select(v => v.gameObject).FirstOrDefault();
            if (_f5Wreck) _spawned.Add(_f5Wreck);
            Check(name, said != null && _f5Wreck && Wet.Guard.Of(_f5Wreck).Known,
                  $"{said ?? "no line"}; wreck {(_f5Wreck ? _f5Wreck.name : "none")}, the car {(car ? "still there" : "gone")}");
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

        // T3 and T4, after "Stop all" of that flood: each car by its stop, or still waiting.
        private void F5PutBack()
        {
            if (_f5Sunk.Count == 0) { Skip("H T3 both deep cars are back by their stop, not inside each other", "part T had no cars"); return; }
            const string name = "H T3 both deep cars are back by their stop, not inside each other";
            // Both may have the same stop: the second stands beside the first, at most twice a car and its gap away.
            var off = new List<string>();
            var lots = new List<Wet.GuardRules.Lot>();
            foreach (var car in _f5Sunk)
            {
                if (!car.Car || !car.Car.activeInHierarchy) { off.Add(car.Name + " gone"); continue; }
                var t = car.Car.transform;
                var at = t.position;
                var stop = Wet.GuardRules.NearStop(car.Dropped.x, car.Dropped.z);
                float flat = new Vector2(at.x - (float)stop.X, at.z - (float)stop.Z).magnitude;
                Info($"DATA T3 {car.Name}: at {at:F1}, {F5N(flat)} m from the stop at {stop.X:F0} {stop.Y:F0} {stop.Z:F0}, waits {Wet.Guard.Of(car.Car).Waits}");
                if (flat > 14f) off.Add($"{car.Name} {flat:F1} m");
                lots.Add(Wet.Guard.LotOf(t, at, t.rotation));
            }
            if (lots.Count == 2 && Wet.GuardRules.Meets(lots[0], lots[1])) off.Add("inside each other");
            if (_f5Sunk.Count < 2) Skip(name, "part T had one car only");
            else Check(name, off.Count == 0, string.Join(", ", off));
            Check("H T4 the wreck is there after the put-back", _f5Wreck && _f5Wreck.activeInHierarchy, _f5Wreck ? $"{_f5Wreck.transform.position:F1}" : "none");
        }
    }
}
