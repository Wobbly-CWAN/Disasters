// The moving shoreline and the waves in flooded streets in the game (Mode = shore). Pictures: two beaches and a quay, a city
// street open to the sea and one behind houses, a shop, and the same street after the storm; each moment is taken from the
// waves' own formula. Numbers: the water's edge on the beaches, how a player, a crate and a car ride a flooded street, a
// player on the sand, and the times with each switch on and off. "DATA shore" lines carry them. The tornado on water is
// Mode = spout. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;
using Wet = Disasters.Water;
using Sky = Disasters.Storm;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // The beach the offline tests measure (inland is +z there), and the other one.
        private static readonly Vector3 ShoreBeach = new Vector3(160f, 0f, -745f), ShoreOtherBeach = new Vector3(1340f, 0f, 545f);
        private static readonly Vector3 ShoreDocks = new Vector3(-729.71f, 12.64f, -536.91f);
        private static readonly Vector3 ShoreShop = new Vector3(-289f, 42.5f, -164f), ShoreShopDoor = new Vector3(-288.5f, 42.4f, -167.8f);
        private const double ShoreRain = 1.5, ShoreStorm = 12, ShoreDisaster = 16;
        // The water's colour takes this long to follow a height set by hand.
        private const float ShoreColour = 10f;

        private Action _shoreBack;
        private readonly List<Tracked> _shoreCars = new List<Tracked>();

        private void RestoreShore()
        {
            if (_shoreBack == null) return;
            var back = _shoreBack;
            _shoreBack = null;
            if (Wet.HighWater.On) Wet.HighWater.End(true);
            back();
            Unpin();
            RestoreFrameRate();
            CleanSpawned();
        }

        // The rows to run by their ids; null runs all.
        private IEnumerator ShoreSection(params string[] only)
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("shore the weathers can be read", w != null);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            var tuning = (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveShore,
                          Disasters.Weather.Tuning.WaveStreets);
            int swim = Settings.FloodSwim.Value;
            var floating = Settings.Floating.Value;
            var traffic = Object.FindObjectOfType<TrafficManager>();
            bool? cars = traffic ? traffic.bTrafficEnabled : (bool?)null;
            double lean = Disasters.Tuning.FloatLean;
            _shoreBack = () =>
            {
                (Disasters.Weather.Tuning.Waves, Disasters.Weather.Tuning.WaveNow, Disasters.Weather.Tuning.WaveShore,
                 Disasters.Weather.Tuning.WaveStreets) = tuning;
                Settings.FloodSwim.Value = swim;
                Settings.Floating.Value = floating;
                Disasters.Tuning.FloatLean = lean;
                if (traffic && cars.HasValue) traffic.bTrafficEnabled = cars.Value;
            };
            HookLog(null);
            try
            {
                if (traffic) traffic.bTrafficEnabled = false;
                Disasters.Weather.Tuning.Waves = 1;
                Disasters.Weather.Tuning.WaveShore = 1;
                Disasters.Weather.Tuning.WaveStreets = 1;
                Settings.FloodSwim.Value = 0;
                Settings.Floating.Value = FloatingThings.Normal;
                w.Set(w.Storm, 3000f);
                yield return SetTimeAndWait(DayTime);

                // Every row is its own section: one that fails or hangs leaves the others.
                var rows = new (string Name, Func<IEnumerator> Run, float Limit)[]
                {
                    ("SH1 beach edge", () => ShoreEdges("beach160", ShoreBeach, true), 300f),
                    ("SH2 other beach edge", () => ShoreEdges("beach1340", ShoreOtherBeach, false), 300f),
                    ("SH3 beach pictures", () => ShoreBeachPictures("beach160", ShoreBeach), 300f),
                    ("SH4 other beach pictures", () => ShoreBeachPictures("beach1340", ShoreOtherBeach), 300f),
                    ("SH5 quay", ShoreQuay, 200f),
                    ("SH6 player on the sand", ShoreSand, 240f),
                    ("SH7 cost of waveshore", ShoreCostBeach, 200f),
                    ("ST1 street open to the sea", () => ShoreStreet(true), 300f),
                    ("ST2 street behind houses", () => ShoreStreet(false), 200f),
                    ("ST3 riding the street waves", ShoreRide, 300f),
                    ("ST4 cost of wavestreets", ShoreCostStreet, 200f),
                    ("ST5 shop", ShoreInShop, 200f),
                    ("ST6 after the storm", () => ShoreCalm(w), 300f),
                    ("ST7 last metre in the sun", () => ShoreLastMetre(w), 150f),
                };
                foreach (var row in rows)
                {
                    if (only != null && only.Length > 0 && !only.Contains(row.Name.Split(' ')[0])) continue;
                    yield return Guard(row.Name, row.Run(), row.Limit);
                    Disasters.Weather.Tuning.WaveShore = 1;
                    Disasters.Weather.Tuning.WaveStreets = 1;
                    Disasters.Tuning.FloatLean = lean;
                    w.Set(w.Storm, 3000f);
                    Unpin();
                    RestoreFrameRate();
                    CleanSpawned();
                    _shoreCars.Clear();
                }
                Check("shore no exception of the mod's or the test's", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                RestoreShore();
                UnhookLog();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // ------------------------------------------------------------------ waits and places

        // A wait with its limit; what it saw last is logged either way.
        private IEnumerator ShoreAwait(string what, Func<bool> done, float limit, Func<string> last, Outcome result = null)
        {
            var outcome = result ?? new Outcome();
            yield return Until(done, limit, outcome);
            string seen;
            try { seen = last(); }
            catch (Exception e) { seen = e.Message; }
            Info($"DATA shore wait {what}: {(outcome.Ok ? "done" : "LIMIT")} after {outcome.Seconds:F1} of {limit:F0} s, last {seen}");
        }

        // WaveNow's strength 1, 2 and 3 are the rain's, storm's and disaster's metres.
        private IEnumerator ShoreSea(double strength, double metres, Outcome result = null)
        {
            Disasters.Weather.Tuning.WaveNow = strength;
            yield return ShoreAwait($"sea {metres} m", () => Sea.Waves && Math.Abs(Sea.Height - metres) < 0.1, 90f,
                                    () => $"height {Sea.Height:F2}, waves {Sea.Waves}", result);
        }

        private IEnumerator ShoreRaise(double level, Outcome result)
        {
            yield return new WaitForFixedUpdate();
            if (!Wet.HighWater.On)
            {
                if (!Wet.HighWater.Begin(at => ModSea.Depth(at.x, at.z) > 0.05, out var why)) { Check("shore: the water rises", false, why); yield break; }
                yield return new WaitForFixedUpdate();
            }
            Wet.HighWater.Level(level);
            yield return ShoreAwait($"level {level:F1}", () => Math.Abs(Sea.Level - level) < 0.05, 10f, () => $"level {Sea.Level:F2}", result);
            // The waterline's map is built on a worker.
            yield return Wait(2f);
        }

        private IEnumerator ShoreLower()
        {
            if (Wet.HighWater.On) Wet.HighWater.End(true);
            yield return ShoreAwait("flat sea", () => !Wet.HighWater.On, 90f, () => $"level {Sea.Level:F2}, putting back {Wet.HighWater.Putting}");
        }

        private static double ShoreGround(Vector3 at) => Sea.Ground(at.x, at.z);

        private static Vector3 Inland(Vector3 beach)
        {
            if (beach == ShoreBeach) return Vector3.forward;
            var way = new Vector3((float)(Sea.Ground(beach.x + 15, beach.z) - Sea.Ground(beach.x - 15, beach.z)), 0f,
                                  (float)(Sea.Ground(beach.x, beach.z + 15) - Sea.Ground(beach.x, beach.z - 15)));
            return way.sqrMagnitude < 0.01f ? Vector3.forward : way.normalized;
        }

        // Metres inland of the beach's spot to the first dry place, coming from 55 m out; NaN if the line is dry or wet all along.
        private static double ShoreEdge(Vector3 beach, Vector3 inland, double t)
        {
            for (float s = -55f; s < 45f; s += 0.25f)
            {
                var p = beach + inland * s;
                if (Sea.Surface(p.x, p.z, t) <= ShoreGround(p)) return s == -55f ? double.NaN : s;
            }
            return double.NaN;
        }

        // The first place of the beach's line whose ground is this high.
        private static Vector3 ShoreAtHeight(Vector3 beach, Vector3 inland, double height)
        {
            for (float s = -55f; s < 45f; s += 0.25f)
                if (ShoreGround(beach + inland * s) >= height) return beach + inland * s;
            return beach;
        }

        // ------------------------------------------------------------------ pictures at the formula's moments

        // The highest, half and lowest of a measure in the 20 s from 3 s on, and a moment 2 s before the highest.
        private static (double Time, double Value)[] ShoreMoments(Func<double, double> measure)
        {
            var seen = new List<(double Time, double Value)>();
            double from = Time.time + 3;
            for (int i = 0; i <= 200; i++)
            {
                double t = from + i * 0.1, v = measure(t);
                if (!double.IsNaN(v)) seen.Add((t, v));
            }
            if (seen.Count == 0) return null;
            var high = seen.OrderByDescending(m => m.Value).First();
            var low = seen.OrderBy(m => m.Value).First();
            double middle = (high.Value + low.Value) / 2;
            var half = seen.OrderBy(m => Math.Abs(m.Value - middle)).First();
            double before = Math.Max(Time.time + 1, high.Time - 2);
            return new[] { high, half, low, (before, measure(before)) };
        }

        // Pictures from where the camera stands, in the order their moments come. Which: 0 highest, 1 half, 2 lowest, 3 coming.
        private IEnumerator ShoreShots(string name, Func<double, double> measure, params int[] which)
        {
            var moments = ShoreMoments(measure);
            if (moments == null) { Skip(name, "the formula gives nothing to wait for"); yield break; }
            var names = new[] { "highest", "half", "lowest", "coming" };
            foreach (int i in which.OrderBy(i => moments[i].Time))
            {
                var moment = moments[i];
                yield return ShoreAwait($"{name} {names[i]}", () => Time.time >= moment.Time - 0.02, 30f, () => $"time {Time.time:F2} of {moment.Time:F2}");
                Info($"DATA shore {name}-{names[i]}: {moment.Value:F2} at {moment.Time:F2}, taken at {Time.time:F2} with {measure(Time.time):F2}, sea {Sea.Height:F2}, level {Sea.Level:F2}");
                yield return PinnedShot($"shore-{name}-{names[i]}");
            }
        }

        // ------------------------------------------------------------------ the rows at the flat level

        // Where the water's edge is, each 0.1 s for 30 s. The limits are B601's, and hold for the beach it measures.
        private IEnumerator ShoreEdges(string name, Vector3 beach, bool limits)
        {
            yield return ShoreLower();
            yield return Teleport(new Vector3(beach.x, (float)Math.Max(ShoreGround(beach), Sea.Flat) + 1f, beach.z));
            var inland = Inland(beach);
            foreach (var (strength, metres, shore) in new[] { (1.0, ShoreRain, 1.0), (2.0, ShoreStorm, 1.0), (1.0, ShoreRain, 0.0), (2.0, ShoreStorm, 0.0) })
            {
                string row = $"SH {name} sea {metres} waveshore {shore}";
                // In the joint run the old sea's edge is left to the pictures.
                if (shore == 0 && InRound) { Info($"DATA shore {row}: left out in round"); continue; }
                Disasters.Weather.Tuning.WaveShore = shore;
                var steady = new Outcome();
                yield return ShoreSea(strength, metres, steady);
                if (!steady.Ok) { Check($"{row}: the sea is there", false, $"{Sea.Height:F2} m"); continue; }
                var at = new List<double>();
                float next = Time.time, end = next + 30f, limit = Time.realtimeSinceStartup + 60f;
                while (Time.time < end && Time.realtimeSinceStartup < limit)
                {
                    if (Time.time >= next)
                    {
                        next += 0.1f;
                        double edge = ShoreEdge(beach, inland, Time.fixedTime);
                        if (!double.IsNaN(edge)) at.Add(edge);
                    }
                    yield return null;
                }
                for (int i = 0; i < at.Count; i += 50)
                    Info($"DATA shore {row} edge {i}: " + string.Join(" ", at.Skip(i).Take(50).Select(v => v.ToString("F2", System.Globalization.CultureInfo.InvariantCulture))));
                if (at.Count < 100) { Skip(row + ": the edge", $"only {at.Count} moments with an edge on this line"); continue; }
                var sorted = at.OrderBy(v => v).ToList();
                double spread = sorted[sorted.Count * 95 / 100] - sorted[sorted.Count * 5 / 100];
                double least = metres == ShoreRain ? 5 : 14;
                string detail = $"{spread:F2} m over {at.Count} moments, from {sorted[0]:F1} to {sorted[sorted.Count - 1]:F1}";
                if (!limits) Info($"DATA shore {row}: {detail}");
                else if (shore > 0) Check($"{row}: the edge moves over {least} m", spread > least, detail);
                else Check($"{row}: the edge stands still (under 1.5 m)", spread < 1.5, detail);
            }
        }

        private IEnumerator ShoreBeachPictures(string name, Vector3 beach)
        {
            yield return ShoreLower();
            var inland = Inland(beach);
            var waterline = ShoreAtHeight(beach, inland, Sea.Flat);
            yield return Teleport(new Vector3(beach.x, (float)Math.Max(ShoreGround(beach), Sea.Flat) + 1f, beach.z));
            var side = Vector3.Cross(Vector3.up, inland);
            var eye = waterline + inland * 9f + side * 16f;
            eye.y = (float)Sea.Flat + 7f;
            yield return Pin(eye, new Vector3(waterline.x, (float)Sea.Flat, waterline.z));
            Func<double, double> edge = t => ShoreEdge(beach, inland, t);
            foreach (var (strength, metres, shore) in new[] { (1.0, ShoreRain, 1.0), (2.0, ShoreStorm, 1.0), (2.0, ShoreStorm, 0.0) })
            {
                if (_startRun && shore == 0) continue;
                Disasters.Weather.Tuning.WaveShore = shore;
                yield return ShoreSea(strength, metres);
                yield return Wait(ShoreColour);
                yield return ShoreShots($"{name}-{metres:F0}m-waveshore{shore:F0}", edge, 0, 1, 2);
            }
        }

        // Land over the sea with over 3 m of water within 6 m: a quay or a wall in deep water.
        private IEnumerator ShoreQuay()
        {
            yield return ShoreLower();
            Vector3 land = default, water = default;
            for (float r = 0f; r <= 200f && land == default; r += 4f)
                for (int a = 0; a < 360 && land == default; a += 6)
                {
                    var p = ShoreDocks + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                    double ground = ShoreGround(p);
                    if (ground < Sea.Flat + 1 || ground > Sea.Flat + 8) continue;
                    foreach (var way in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                        if (Sea.Depth(p.x + 6 * way.x, p.z + 6 * way.z) > 3) { land = p; water = p + way * 6f; break; }
                }
            if (land == default) { Skip("SH quay", "no land beside deep water by the docks"); yield break; }
            Info($"DATA shore quay land {land:F1} ground {ShoreGround(land):F1}, water {water:F1} depth {Sea.Depth(water.x, water.z):F1}");
            yield return Teleport(new Vector3(land.x, (float)ShoreGround(land) + 1f, land.z));
            var out_ = (water - land).normalized;
            var eye = water + out_ * 8f + Vector3.Cross(Vector3.up, out_) * 14f;
            eye.y = (float)Sea.Flat + 9f;
            yield return Pin(eye, new Vector3(water.x, (float)Sea.Flat, water.z));
            yield return ShoreSea(2, ShoreStorm);
            yield return Wait(ShoreColour);
            yield return ShoreShots("quay-12m", t => Sea.Surface(water.x, water.z, t), 0, 2);
        }

        // 60 s on the sand at 12 m: alive. A water that never gets to the player is nothing to look at.
        private IEnumerator ShoreSand()
        {
            yield return ShoreLower();
            var inland = Inland(ShoreBeach);
            var spot = ShoreAtHeight(ShoreBeach, inland, Sea.Flat + 0.4);
            spot.y = (float)ShoreGround(spot);
            yield return ShoreSea(2, ShoreStorm);
            var alive = new Outcome();
            yield return ShoreAwait("player alive", () => Character() && !Character().IsDead(), 45f, () => $"dead {Character().IsDead()}", alive);
            if (!alive.Ok) { Check("SH a player on the sand stays alive", false, "none alive to put there"); yield break; }
            yield return Teleport(spot);
            bool died = false;
            int wet = 0, afloat = 0, moments = 0;
            double deepest = 0;
            float end = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < end && !died)
            {
                var character = Character();
                died = !character || character.IsDead();
                if (died) break;
                var feet = character.GetCenterFeetPosition();
                double over = Sea.Surface(feet.x, feet.z, Time.fixedTime) - Sea.Ground(feet.x, feet.z);
                moments++;
                if (over > 0.05) wet++;
                if (SeaPeople.Floats(Presser)) afloat++;
                deepest = Math.Max(deepest, over);
                if (moments % 10 == 0) Info($"DATA shore sand at {feet:F1}: water over the ground {over:F2} m, afloat {SeaPeople.Floats(Presser)}");
                yield return Wait(0.5f);
            }
            string detail = $"{moments} moments, {wet} with water over the ground there (at most {deepest:F2} m), {afloat} afloat, died {died}";
            if (!died && wet == 0) Skip("SH a player on the sand stays alive", "the water never reached them: " + detail);
            else Check("SH a player on the sand stays alive for 60 s at 12 m", !died, detail);
            yield return Shot("shore-sand-player");
        }

        private IEnumerator ShoreCostBeach()
        {
            yield return ShoreLower();
            var inland = Inland(ShoreBeach);
            var spot = ShoreAtHeight(ShoreBeach, inland, Sea.Flat + 2);
            yield return Teleport(new Vector3(spot.x, (float)ShoreGround(spot) + 1f, spot.z));
            var eye = spot + inland * 6f;
            eye.y = (float)Sea.Flat + 8f;
            yield return Pin(eye, spot - inland * 30f);
            yield return ShoreSea(2, ShoreStorm);
            yield return ShoreCosts("waveshore", v => Disasters.Weather.Tuning.WaveShore = v);
        }

        // Off, on, on, off, six seconds each after three of settling, without vsync or cap; the pairs' means are compared. Go when the worker's fill and the median frame cost at most 0.5 ms
        // more. Times of a busy PC or an unfocused window say nothing.
        private IEnumerator ShoreCosts(string name, Action<double> set)
        {
            _vsync = QualitySettings.vSyncCount;
            _cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var runs = new (double Median, double P95, double Fill, int Fills)[4];
            for (int i = 0; i < 4; i++)
            {
                int on = i == 1 || i == 2 ? 1 : 0;
                set(on);
                yield return Wait(3f);
                WaveView.ResetTimes();
                SeaCost.Reset();
                var before = Enumerable.Range(0, ModSea.CostSlots).Select(ModSea.CostEver).ToArray();
                float fixedBegan = Time.fixedTime;
                var times = new List<float>();
                float until = Time.realtimeSinceStartup + 6f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    times.Add(Time.unscaledDeltaTime * 1000f);
                }
                times.Sort();
                int fills = WaveView.Fills.Sum();
                double fill = fills == 0 ? 0 : WaveView.FillMs.Sum() / fills, upload = fills == 0 ? 0 : WaveView.MeshMs.Sum() / fills;
                double steps = Math.Max(1, (Time.fixedTime - fixedBegan) / Time.fixedDeltaTime);
                var physics = new[] { SeaCost.Slot.SeaPeople, SeaCost.Slot.SeaClimb, SeaCost.Slot.SeaThings, SeaCost.Slot.WaveBoats };
                double step = physics.Sum(s => ModSea.CostEver((int)s) - before[(int)s]) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / steps;
                runs[i] = (times[times.Count / 2], times[(int)(0.95 * (times.Count - 1))], fill, fills);
                Info($"DATA shore cost {name} {on} (row {i}): frame median {runs[i].Median:F2} ms, p95 {runs[i].P95:F2}, worker fill {fill:F2} ms over {fills}, " +
                     $"upload {upload:F3} ms, sea's physics {step:F3} ms a step, focused {Application.isFocused}; {SeaCost.Line()}");
            }
            set(1);
            RestoreFrameRate();
            var seen = new[] { (a: 0, b: 3), (a: 1, b: 2) }.Select(p => (Median: (runs[p.a].Median + runs[p.b].Median) / 2,
                Fill: (runs[p.a].Fill + runs[p.b].Fill) / 2, Fills: Math.Min(runs[p.a].Fills, runs[p.b].Fills))).ToArray();
            if (seen[0].Fills == 0 || seen[1].Fills == 0)
                Skip($"SH cost of {name}", $"no fills to time: {seen[0].Fills} off, {seen[1].Fills} on");
            else
            {
                Check($"SH {name} costs the worker at most 0.5 ms a fill", seen[1].Fill - seen[0].Fill <= 0.5, $"{seen[0].Fill:F2} off, {seen[1].Fill:F2} on");
                Check($"SH {name} costs at most 0.5 ms of median frame", seen[1].Median - seen[0].Median <= 0.5, $"{seen[0].Median:F2} off, {seen[1].Median:F2} on");
            }
        }

        // ------------------------------------------------------------------ flooded streets

        // A road near the city street of the other runs, about as high: the one the sea gets to best, or worst outside houses.
        private static bool ShoreRoad(bool open, out Vector3 road)
        {
            road = default;
            double best = double.NaN, like = Sea.Ground(F23Street.x, F23Street.z);
            for (float dx = -120f; dx <= 120f; dx += 4f)
                for (float dz = -120f; dz <= 120f; dz += 4f)
                {
                    float x = F23Street.x + dx, z = F23Street.z + dz;
                    if (SeaDepth.Paving(x, z) < 0.5 || Math.Abs(Sea.Ground(x, z) - like) > 1.5) continue;
                    double reach = SeaDepth.Reach(x, z);
                    if (reach < 0.2 || (!double.IsNaN(best) && (open ? reach <= best : reach >= best))) continue;
                    best = reach;
                    road = new Vector3(x, (float)Sea.Ground(x, z), z);
                }
            return !double.IsNaN(best);
        }

        // The way the waves run at a place: inland along the streets.
        private static Vector3 ShoreWay(Vector3 at)
        {
            SeaDepth.Shore(at.x, at.z, at.y + 4, out var s);
            var way = new Vector3((float)s.Wx, 0f, (float)s.Wz);
            return way.sqrMagnitude < 0.0025f ? Vector3.forward : way.normalized;
        }

        private IEnumerator ShoreStreet(bool open)
        {
            string name = open ? "open" : "behind";
            yield return Teleport(F23Street);
            if (!ShoreRoad(open, out var road)) { Skip($"ST street {name}", "no such road in the map of the streets"); yield break; }
            var way = ShoreWay(road);
            Info($"DATA shore street {name} at {road:F1}, reach {SeaDepth.Reach(road.x, road.z):F2}, way {SeaDepth.Way(road.x, road.z):F0} m, runs to {way:F2}");
            var up = new Outcome();
            yield return ShoreSea(3, ShoreDisaster);
            yield return Wait(ShoreColour);
            foreach (double water in open && !_startRun ? new[] { 1.0, 4.0 } : new[] { 4.0 })
            {
                yield return ShoreRaise(road.y + water, up);
                if (!up.Ok) { Check($"ST street {name}: {water} m over the road", false, $"level {Sea.Level:F2}"); continue; }
                var eye = road + way * 14f;
                eye.y = (float)Sea.Level + 3f;
                yield return Pin(eye, new Vector3(road.x, (float)Sea.Level, road.z));
                Func<double, double> surface = t => Sea.Surface(road.x, road.z, t);
                yield return ShoreShots($"street-{name}-{water:F0}m", surface, open ? new[] { 3, 0, 2 } : new[] { 0 });
                if (open && water > 1)
                {
                    eye = road + way * 22f;
                    eye.y = (float)Sea.Level + 16f;
                    yield return Pin(eye, new Vector3(road.x, (float)Sea.Level, road.z));
                    yield return ShoreShots("street-roof", surface, 0);
                }
            }
        }

        // How a body rides: its height over the water, against its own usual height over it. 0.5 m, 9 moments of 10.
        private sealed class Ride
        {
            internal readonly List<double> Over = new List<double>(), Speed = new List<double>();

            internal void Add(Rigidbody body)
            {
                var p = body.position;
                Over.Add(p.y - ModSea.Surface(p.x, p.z));
                Speed.Add(new Vector2(body.velocity.x, body.velocity.z).magnitude);
            }

            internal void Judge(string name)
            {
                if (Over.Count < 20) { Skip(name, $"only {Over.Count} moments afloat"); return; }
                var over = Over.OrderBy(v => v).ToList();
                var speed = Speed.OrderBy(v => v).ToList();
                double usual = over[over.Count / 2];
                int near = over.Count(v => Math.Abs(v - usual) <= 0.5);
                Check(name, near >= 0.9 * over.Count,
                      $"{near} of {over.Count} within 0.5 m of its usual {usual:F2} over the water ({over[0]:F2} to {over[over.Count - 1]:F2}), " +
                      $"speed median {speed[speed.Count / 2]:F2}, most {speed[speed.Count - 1]:F2} m/s");
            }
        }

        private IEnumerator ShoreRide()
        {
            yield return ShoreLower();
            yield return Teleport(F23Street);
            if (!ShoreRoad(true, out var road)) { Skip("ST riding", "no road in the map of the streets"); yield break; }
            var way = ShoreWay(road);
            var side = Vector3.Cross(Vector3.up, way);
            string address = VehicleAddress(PlainCar);
            if (address != null) yield return Spawn(address, road + side * 5f + Vector3.up * 1.6f, _shoreCars, "shore car", false);
            var car = _shoreCars.Count > 0 && _shoreCars[0].Original ? _shoreCars[0].Original.GetComponent<Rigidbody>() : null;
            yield return Wait(3f);
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            // A car on its roof floats high and isn't "not following": none goes over in this row. Put back after each row.
            Disasters.Tuning.FloatLean = 0;
            yield return ShoreRaise(road.y + 4, up);
            if (!up.Ok) { Check("ST riding: 4 m over the road", false, $"level {Sea.Level:F2}"); yield break; }
            var alive = new Outcome();
            yield return ShoreAwait("player alive", () => Character() && !Character().IsDead(), 45f, () => $"dead {Character().IsDead()}", alive);
            if (alive.Ok) Teleport(Character(), new Vector3(road.x, (float)Sea.Level - 1.5f, road.z));
            var afloat = new Outcome();
            yield return ShoreAwait("player afloat", () => SeaPeople.Floats(Presser), 20f, () => $"at {Character().GetPlayerPosition():F1}", afloat);
            Wet.Debris.Piece crate = null;
            yield return ShoreAwait("crate", () => (crate = crate ?? Wet.Debris.Put("crate", new Vector3(road.x, (float)Sea.Level - 0.3f, road.z) - side * 4f)) != null,
                                    20f, () => $"put {crate != null}");
            Func<bool> floats = () => car && Wet.Floaters.All.Any(b => b.Body == car);
            yield return ShoreAwait("car afloat", floats, 60f, () => car ? $"car at {car.position:F1}, level {Sea.Level:F1}" : "no car");
            // Let them find their height.
            yield return Wait(8f);
            Ride person = new Ride(), box = new Ride(), vehicle = new Ride();
            for (int i = 0; i < 80; i++)
            {
                var character = Character();
                if (character && !character.IsDead() && SeaPeople.Floats(Presser)) person.Add(character.GetHipRigidbody());
                if (crate != null && crate.Root && crate.Root.activeSelf && !crate.Resting) box.Add(crate.Float.Body);
                if (floats()) vehicle.Add(car);
                if (i % 10 == 0)
                    Info($"DATA shore riding {i}: player {(character ? character.GetPlayerPosition().ToString("F1") : "none")}, " +
                         $"crate {(crate != null && crate.Root ? crate.Root.transform.position.ToString("F1") : "none")}, car {(car ? car.position.ToString("F1") : "none")}, " +
                         $"car's up.y {(car ? car.transform.up.y.ToString("F2") : "none")}");
                yield return Wait(0.4f);
            }
            person.Judge("ST the player rides the street's water");
            box.Judge("ST a crate rides the street's water");
            vehicle.Judge("ST a car rides the street's water");
            var eye = road + way * 12f;
            eye.y = (float)Sea.Level + 4f;
            yield return Pin(eye, new Vector3(road.x, (float)Sea.Level, road.z));
            yield return Shot("shore-street-riding");
        }

        private IEnumerator ShoreCostStreet()
        {
            yield return Teleport(F23Street);
            if (!ShoreRoad(true, out var road)) { Skip("ST cost of wavestreets", "no road in the map of the streets"); yield break; }
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            yield return ShoreRaise(road.y + 4, up);
            if (!up.Ok) { Check("ST cost: 4 m over the road", false, $"level {Sea.Level:F2}"); yield break; }
            var eye = road + ShoreWay(road) * 14f;
            eye.y = (float)Sea.Level + 5f;
            yield return Pin(eye, new Vector3(road.x, (float)Sea.Level, road.z));
            yield return ShoreCosts("wavestreets", v => Disasters.Weather.Tuning.WaveStreets = v);
        }

        // Water just under the shop's floor and 1 m over it, seen from inside at the crest outside.
        private IEnumerator ShoreInShop()
        {
            yield return ShoreLower();
            yield return Teleport(ShoreShop);
            if (!Physics.Raycast(ShoreShop + Vector3.up, Vector3.down, out var floor, 8f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
            {
                Skip("ST shop", "no floor found in the shop");
                yield break;
            }
            var outward = Vector3.ProjectOnPlane(ShoreShopDoor - ShoreShop, Vector3.up).normalized;
            var outside = ShoreShop + outward * 12f;
            yield return ShoreSea(3, ShoreDisaster);
            yield return Wait(ShoreColour);
            var up = new Outcome();
            foreach (var (name, level) in new[] { ("under", floor.point.y - 0.2), ("over", floor.point.y + 1.0) })
            {
                yield return ShoreRaise(level, up);
                if (!up.Ok) { Check($"ST shop, water {name} the floor", false, $"level {Sea.Level:F2}, floor {floor.point.y:F2}"); continue; }
                yield return Pin(floor.point + Vector3.up * 1.6f - outward * 2f, floor.point + outward * 6f + Vector3.up * 0.8f);
                yield return ShoreShots("shop-" + name, t => Sea.Surface(outside.x, outside.z, t), 0);
            }
        }

        // A flood about to leave the street, in the sun: small waves on a raised sea, which keeps the storm's blue.
        private IEnumerator ShoreLastMetre(Weathers w)
        {
            yield return Teleport(F23Street);
            if (!ShoreRoad(true, out var road)) { Skip("ST last metre", "no road in the map of the streets"); yield break; }
            w.Set(w.Calm, 3000f);
            Disasters.Weather.Tuning.WaveNow = 0.4;
            var up = new Outcome();
            yield return ShoreRaise(road.y + 0.6, up);
            if (!up.Ok) { Check("ST last metre: 0.6 m over the road", false, $"level {Sea.Level:F2}"); yield break; }
            yield return Wait(ShoreColour + 8f);
            var eye = road + ShoreWay(road) * 14f;
            eye.y = (float)Sea.Level + 3f;
            yield return Pin(eye, new Vector3(road.x, (float)Sea.Level, road.z));
            Check("ST last metre: the storm's colour on small waves", Sea.Share > 0.9 && Sea.Height < 1,
                  $"level {Sea.Level:F2}, height {Sea.Height:F2}, share {Sea.Share:F2}, blue x {SeaColour.Deep(RaisedSea.Up, Sea.Level, Sea.Height):F2}");
            yield return PinnedShot("shore-last-metre");
        }

        // The storm over: two minutes on, the same open street is calmer.
        private IEnumerator ShoreCalm(Weathers w)
        {
            yield return Teleport(F23Street);
            if (!ShoreRoad(true, out var road)) { Skip("ST after the storm", "no road in the map of the streets"); yield break; }
            yield return ShoreSea(3, ShoreDisaster);
            var up = new Outcome();
            yield return ShoreRaise(road.y + 4, up);
            if (!up.Ok) { Check("ST after the storm: 4 m over the road", false, $"level {Sea.Level:F2}"); yield break; }
            var way = ShoreWay(road);
            var eye = road + way * 14f;
            eye.y = (float)Sea.Level + 3f;
            yield return Pin(eye, new Vector3(road.x, (float)Sea.Level, road.z));
            Func<double> waves = () =>
            {
                var all = Enumerable.Range(0, 200).Select(i => Sea.Surface(road.x, road.z, Time.time + i * 0.1)).ToList();
                return all.Max() - all.Min();
            };
            double rough = waves();
            w.Set(w.Calm, 3000f);
            Disasters.Weather.Tuning.WaveNow = 0;
            float until = Time.realtimeSinceStartup + 120f;
            while (Time.realtimeSinceStartup < until)
            {
                Info($"DATA shore calming: sea {Sea.Height:F2} m, at the street {waves():F2} m from trough to crest");
                yield return Wait(20f);
            }
            double calm = waves();
            Check("ST two minutes after the storm the street is calmer", calm < rough, $"{rough:F2} m from trough to crest, then {calm:F2}");
            yield return ShoreShots("street-calmer", t => Sea.Surface(road.x, road.z, t), 0);
            yield return ShoreLower();
        }
    }
}
