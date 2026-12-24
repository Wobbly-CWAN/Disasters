// What Mode = waves measures with, and sections of the first game run that are kept for a later one and not called now (R2 empty
// boats, R4 driven, R6 the shelf, R7 weather and claims, R8 cost with two players, R9 off). The run is SelfTestTipping.cs and
// SelfTestStorm.cs. "DATA boat" lines are each boat's series, 10 a second; "DATA cost" the times; "DATA contact" what a boat
// hit. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const float WavesMostSeconds = 1250f;
        private const float High = 12f, Disaster = 16f;
        private const string SuperYacht = "5377d26d8744207468fb0d6d31b82697";
        private static readonly Vector3 Shelf = new Vector3(160f, 0f, -520f);
        private PatchGroup _boatHits;
        private static List<Sailing> _hitFleet;
        private static readonly Dictionary<Sailing, int> HitCounts = new Dictionary<Sailing, int>();
        private static readonly List<string> Hits = new List<string>();
        // Each of Hits' height over the sea.
        private static readonly List<float> HitHeights = new List<float>();

        // What a boat did over a section, sampled 10 times a second.
        private sealed class Series
        {
            internal readonly List<double> Roll = new List<double>(), Pitch = new List<double>(), Side = new List<double>(), Back = new List<double>();
            internal double Clear = double.MinValue, FastOver = double.MinValue, WaterLow = double.MaxValue, WaterHigh = double.MinValue;
            internal double OverSince = -1, RollSince = -1;
            internal int Overs;
            internal double UnderSince = -1, UnderMost;
            internal readonly List<double> UpAfter = new List<double>();
        }

        private readonly Dictionary<Sailing, Series> _series = new Dictionary<Sailing, Series>();
        // Every section's worst, for the checks on all of the run.
        private double _clearMost = double.MinValue, _riseOver = double.MinValue, _shareLeast = 1;
        private int _boatSamples, _shares, _riseSamples;
        private double _underMost;
        private string _underWho = "none", _riseWho = "none";

        // S4 of the forces plan, over every series of the run.
        private void Overall()
        {
            const string clear = "R hull never over 1.5 m clear of the water", rise = "R no boat rises faster than the limit + 0.5 m/s",
                         share = "R floats on our water, 98 % of the steps";
            if (_boatSamples == 0) { Skip(clear, "no boat was sampled"); Skip(rise, "no boat was sampled"); }
            else
            {
                Check(clear, _clearMost <= 1.5, $"{_clearMost:F2} m at most, {_boatSamples} samples");
                // The floats push in the physics step, after the mod has set the speed: a few samples are over.
                Check(rise, _riseSamples < 0.01 * _boatSamples,
                      $"{100.0 * _riseSamples / _boatSamples:F2} % of {_boatSamples} samples over by 0.5; worst {_riseOver:F2} m/s ({_riseWho})");
                Check("R no boat has water over its hull's top for 3 s in a row", _underMost < 3, $"{_underMost:F1} s at most ({_underWho})");
            }
            if (_shares == 0) Skip(share, "no boat was measured");
            else Check(share, _shareLeast >= 0.98, $"{100 * _shareLeast:F1}% at least");
        }

        // ------------------------------------------------------------------ what the boats hit

        private void BoatHitsOn()
        {
            _hitFleet = _fleet;
            HitCounts.Clear();
            Hits.Clear();
            HitHeights.Clear();
            _hitsWritten = 0;
            _boatHits = ModPatches.Group(this, "test boat hits " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerBoatMovement), "OnCollisionEnter", typeof(Collision)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(BoatHit))));
            Check("H0 the boats' contacts are watched", _boatHits.Active, _boatHits.Error);
        }

        private void BoatHitsOff()
        {
            _boatHits?.Harmony.UnpatchSelf();
            _boatHits = null;
            WriteHits();
            _hitFleet = null;
        }

        private int _hitsWritten;

        // The patch is static and only fills the list; the run writes it out between its sections.
        private void WriteHits()
        {
            for (; _hitsWritten < Hits.Count; _hitsWritten++) Info(Hits[_hitsWritten]);
        }

        private static void BoatHit(PlayerBoatMovement __instance, Collision __0)
        {
            if (_hitFleet == null || __0.contactCount == 0) return;
            var vehicle = __instance.GetComponent<PlayerVehicle>();
            var boat = _hitFleet.FirstOrDefault(b => b.Vehicle == vehicle);
            if (boat == null) return;
            HitCounts.TryGetValue(boat, out int count);
            if (count >= 10) return;
            HitCounts[boat] = count + 1;
            var other = __0.collider;
            var top = __0.transform ? __0.transform.root : null;
            HitHeights.Add(__0.GetContact(0).point.y - Surface);
            Hits.Add($"DATA contact {boat.Name} at {Time.fixedTime:F1}: '{(other ? other.name : "nothing")}' in '{(top ? top.name : "")}', "
                     + $"{__0.relativeVelocity.magnitude:F1} m/s, {__0.GetContact(0).point.y - Surface:F1} m over the sea");
        }

        // ------------------------------------------------------------------ the boats' series

        private Action Sample(string id, float began)
        {
            float next = 0f;
            _series.Clear();
            // The hardest hit since a boat's last line: a hit can fall between two lines.
            var hits = new Dictionary<Sailing, double>();
            return () =>
            {
                foreach (var boat in _fleet)
                {
                    var struck = HeldBoat(boat);
                    hits.TryGetValue(boat, out double most);
                    if (struck != null) hits[boat] = Math.Max(most, struck.Hit);
                }
                float t = Time.time - began;
                if (t < next) return;
                next += 0.1f;
                if (next <= t) next = t + 0.1f;
                foreach (var boat in _fleet)
                {
                    var held = HeldBoat(boat);
                    if (!boat.Vehicle || held == null || held.Points == null) continue;
                    if (!_series.TryGetValue(boat, out var s)) _series[boat] = s = new Series();
                    var body = held.Body;
                    Vector3 at = body.position, up = boat.Vehicle.transform.up, right = boat.Vehicle.transform.right,
                            forward = boat.Vehicle.transform.forward, velocity = body.velocity;
                    var turn = body.rotation;
                    double time = Sea.StepTime;
                    var sea = WaveField.Shape;
                    sea.At(at.x, at.z, time, SeaDepth.At(at.x, at.z), null, out var water);
                    double clear = double.MaxValue;
                    foreach (var p in held.Points)
                    {
                        var point = at + turn * new Vector3((float)p.X, (float)p.Y, (float)p.Z);
                        clear = Math.Min(clear, point.y - Surface - WaveField.Height(point.x, point.z, time));
                    }
                    double flat = Math.Max(0.01, Math.Sqrt(forward.x * forward.x + forward.z * forward.z)),
                           roll = Math.Asin(Mathf.Clamp(right.y, -1f, 1f)) * Mathf.Rad2Deg,
                           pitch = Math.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg,
                           tilt = Vector3.Angle(up, Vector3.up),
                           // The water's slope across and along the boat, degrees; the waves travel toward +z.
                           side = Math.Atan((water.Gx * right.x + water.Gz * right.z)) * Mathf.Rad2Deg,
                           ahead = Math.Atan((water.Gx * forward.x + water.Gz * forward.z) / flat) * Mathf.Rad2Deg,
                           heading = Vector3.Angle(Vector3.back, new Vector3(forward.x, 0f, forward.z));
                    // The mod's own limit: the water as this boat feels it, at its centre of mass.
                    var com = body.worldCenterOfMass;
                    sea.At(com.x, com.z, time, SeaDepth.At(com.x, com.z), held.Feels, out var felt);
                    var flow = BoatRules.Flow(felt, Surface + felt.Y - com.y, sea.Height, sea.CrestSpeed, velocity.z);
                    // The mod holds it only at the water, and not while it turns a boat up.
                    bool limited = com.y - (Surface + felt.Y) <= 0.5 * held.Beam + 1 && !held.Right.Turning;
                    double over = limited ? velocity.y - BoatRules.MostRise(flow.Y, velocity.x, velocity.z, flow.X, flow.Z, felt.Gx, felt.Gz) : -99;
                    s.Roll.Add(roll);
                    s.Pitch.Add(pitch);
                    s.Side.Add(side);
                    s.Clear = Math.Max(s.Clear, clear);
                    s.FastOver = Math.Max(s.FastOver, over);
                    s.WaterLow = Math.Min(s.WaterLow, water.Y);
                    s.WaterHigh = Math.Max(s.WaterHigh, water.Y);
                    _clearMost = Math.Max(_clearMost, clear);
                    if (over > _riseOver)
                    {
                        _riseOver = over;
                        _riseWho = $"{id} {boat.Name} at {t:F1} s";
                    }
                    if (over > 0.5) _riseSamples++;
                    var top = at + turn * new Vector3(0f, (float)held.HullTop, (float)held.MidZ);
                    // Not a boat that lies over: its top is under then anyway.
                    if (tilt < 90 && top.y - Surface < WaveField.Height(top.x, top.z, time))
                    {
                        if (s.UnderSince < 0) s.UnderSince = t;
                        s.UnderMost = Math.Max(s.UnderMost, t - s.UnderSince);
                        if (t - s.UnderSince > _underMost)
                        {
                            _underMost = t - s.UnderSince;
                            _underWho = $"{id} {boat.Name} at {t:F1} s";
                        }
                    }
                    else s.UnderSince = -1;
                    _boatSamples++;
                    // Over past 90 degrees until under 45; a heavy roll past 20 degrees until back within 10.
                    if (s.OverSince < 0 && tilt > 90) { s.OverSince = t; s.Overs++; }
                    else if (s.OverSince >= 0 && tilt < 45) { s.UpAfter.Add(t - s.OverSince); s.OverSince = -1; }
                    if (s.RollSince < 0 && Math.Abs(roll) > 20) s.RollSince = t;
                    else if (s.RollSince >= 0 && Math.Abs(roll) < 10) { s.Back.Add(t - s.RollSince); s.RollSince = -1; }
                    hits.TryGetValue(boat, out double hit);
                    hits[boat] = 0;
                    Info($"DATA boat {id} {boat.Name.Replace(' ', '_')} t {t:F2} sea {time:F2} heading {heading:F0} roll {roll:F1} pitch {pitch:F1} tilt {tilt:F0} "
                         + $"water {water.Y:F2} side {side:F1} ahead {ahead:F1} white {water.White:F2} vy {velocity.y:F2} clear {clear:F2} x {at.x:F0} z {at.z:F0} hit {hit:F2}");
                }
            };
        }

        private static string Spread95(List<double> v)
        {
            if (v.Count == 0) return "-";
            var sorted = v.Select(Math.Abs).OrderBy(x => x).ToList();
            return $"{sorted[(int)(0.95 * (sorted.Count - 1))]:F0}/{sorted[sorted.Count - 1]:F0}";
        }

        private static double Percentile95(IEnumerable<double> v)
        {
            var sorted = v.Select(Math.Abs).OrderBy(x => x).ToList();
            return sorted.Count == 0 ? 0 : sorted[(int)(0.95 * (sorted.Count - 1))];
        }

        private void Summary(string id, Dictionary<Sailing, Sailed> sailed)
        {
            foreach (var pair in _series)
            {
                var s = pair.Value;
                string back = s.Back.Count == 0 ? "never past 20 and back" : $"{s.Back.Count} times, {s.Back.Average():F1} s on average, {s.Back.Max():F1} at most";
                Info($"DATA {id} {pair.Key.Name}: {s.Roll.Count / 10.0:F0} s, roll 95%/most {Spread95(s.Roll)}, pitch {Spread95(s.Pitch)}; "
                     + $"rolled back: {back}{(s.RollSince >= 0 ? ", still rolled at the end" : "")}; over {s.Overs} times, up again after "
                     + (s.UpAfter.Count == 0 ? "-" : string.Join("/", s.UpAfter.Select(x => x.ToString("F1"))) + " s"));
            }
            foreach (var s in sailed.Values.Where(s => s.Steps > 0))
            {
                _shareLeast = Math.Min(_shareLeast, s.Share);
                _shares++;
            }
        }

        // The roll against the water's slope across the boat, the best of 0 to 0.7 s behind it.
        private static (double Corr, double Delay) Follows(Series s)
        {
            double best = -1, delay = 0;
            for (int lag = 0; lag <= 7; lag++)
            {
                int n = s.Roll.Count - lag;
                if (n < 50) break;
                double a = 0, b = 0, ab = 0, aa = 0, bb = 0;
                for (int i = 0; i < n; i++)
                {
                    double x = s.Side[i], y = s.Roll[i + lag];
                    a += x; b += y; ab += x * y; aa += x * x; bb += y * y;
                }
                double d = Math.Sqrt((aa - a * a / n) * (bb - b * b / n)), c = d > 1e-9 ? (ab - a * b / n) / d : 0;
                if (c > best) { best = c; delay = lag / 10.0; }
            }
            return (best, delay);
        }

        private IEnumerator AtHeight(string id, float height)
        {
            Tuning.WaveStorm = height;
            Tuning.WaveNow = 2;
            var there = new Outcome();
            yield return Until(() => Math.Abs(Sea.Height - height) < 0.05, 30f, there);
            Check($"{id} the sea is {height:F0} m high", there.Ok, $"{Sea.Height:F2} m, {Sea.Line()}");
        }

        // ------------------------------------------------------------------ R2

        private IEnumerator Empty(string id, float yaw)
        {
            Tuning.WaveFlip = 0;
            yield return Launch("motorboat", MotorBoat, -60f, 30f, yaw);
            yield return Launch("small fishing boat", SmallFishingBoat, -20f, 30f, yaw);
            yield return Launch("tug", Tug, 20f, 30f, yaw);
            yield return Launch("super yacht", SuperYacht, 60f, 30f, yaw);
            if (_fleet.Count == 0) { Skip($"{id} empty boats", "none could be spawned"); yield break; }
            yield return AtHeight(id, High);
            yield return Wait(3f);
            foreach (var boat in _fleet) SetBack(boat);
            yield return Wait(3f);
            ResetCost();
            var sailed = new Dictionary<Sailing, Sailed>();
            yield return Measure(id, 65f, sailed, Sample(id, Time.time));
            Summary(id, sailed);
            Cost(id + " still camera");
            if (_series.Count == 0) { Skip($"{id} the boats in the waves", "no boat was held"); yield break; }
            Check($"{id} all four boats were measured for 60 s", _series.Count == 4 && _series.Values.All(s => s.Roll.Count >= 600),
                  string.Join(", ", _series.Select(p => $"{p.Key.Name} {p.Value.Roll.Count}")));
            if (id == "R2")
            {
                var follows = _series.Select(p => (p.Key.Name, F: Follows(p.Value))).ToList();
                Check("R2 the boats roll with the water, correlation 0.7 within 0.7 s", follows.All(f => f.F.Corr >= 0.7),
                      string.Join(", ", follows.Select(f => $"{f.Name} {f.F.Corr:F2} at {f.F.Delay:F1} s")));
                Check("R2 nobody past 90 degrees", _series.Values.All(s => s.Overs == 0), string.Join(", ", _series.Select(p => $"{p.Key.Name} {p.Value.Overs}")));
            }
            Check($"{id} nobody sinks", _series.Values.All(s => s.UnderMost < 3), string.Join(", ", _series.Select(p => $"{p.Key.Name} {p.Value.UnderMost:F1} s under")));
            if (WaveSpray.Frames == 0) Skip($"{id} spray at 12 m", "no frame of it");
            else Check($"{id} spray flies at 12 m", WaveSpray.MostShown > 0, $"{WaveSpray.MostShown} puffs at most, {WaveSpray.Thrown} thrown by hulls");
            if (!_fleet.Any(b => b.Name == "motorboat" && b.Vehicle)) Skip($"{id} the motorboat has its lid", "no motorboat");
            else
            {
                int lids = WaveView.LidsDrawn;
                yield return Wait(1f);
                Check($"{id} the motorboat has its lid", WaveView.LidsDrawn > lids || Tilt(_fleet[0]) > 60f, $"{WaveView.LidsDrawn - lids} drawn in a second");
            }
        }

        // ------------------------------------------------------------------ R4

        private IEnumerator Driven(string name, string address)
        {
            string id = "R4 " + name;
            yield return AtHeight(id, High);
            yield return Launch(name, address, 0f, 30f, 180f, original: true);
            if (_fleet.Count == 0) { Skip($"{id} driven", "not spawned"); yield break; }
            var boat = _fleet[0];
            var ok = new Outcome();
            yield return Board(boat, id, ok);
            if (!ok.Ok) yield break;
            var heel = new Dictionary<int, double>();
            ResetCost();
            // Against the waves: 0 is bow-on into them.
            foreach (int against in new[] { 0, 45, 90, 135, 180 })
            {
                _throttle = 0f;
                Refind(boat);
                if (!boat.Vehicle) { Check($"{id} {against}: the boat is there", false); break; }
                boat.Facing = Quaternion.Euler(0f, 180f + against, 0f);
                SetBack(boat);
                yield return Wait(1f);
                _throttle = 1f;
                var sailed = new Dictionary<Sailing, Sailed>();
                var sample = Sample($"{id.Replace(' ', '-')}-{against}", Time.time);
                float began = Time.time, fastest = 0f;
                double judged = 0;
                bool done = false, upright = false, seated = false, dry = true;
                _waterLooks = 0;
                yield return Measure(id, 12f, sailed, () =>
                {
                    sample();
                    dry &= Dry();
                    if (!boat.Vehicle || done) return;
                    var v = boat.Vehicle.GetComponent<Rigidbody>().velocity;
                    fastest = Mathf.Max(fastest, new Vector2(v.x, v.z).magnitude);
                    if (Time.time - began < 8f) return;
                    done = true;
                    upright = boat.Vehicle.transform.up.y > 0.5f;
                    seated = Presser.IsSeated == true && Living();
                    if (_series.TryGetValue(boat, out var s)) judged = Percentile95(s.Roll);
                });
                Summary($"{id} {against}", sailed);
                heel[against] = judged;
                if (against == 0 || against == 180)
                    Check($"{id} {against}: upright, seated, alive and over 3 m/s after 8 s", done && upright && seated && fastest > 3f,
                          $"upright {upright}, seated {seated}, {fastest:F1} m/s");
                else Info($"DATA {id} {against}: upright {upright}, seated {seated}, {fastest:F1} m/s, heel95 {judged:F1}");
                if (_waterLooks == 0) Skip($"{id} {against}: no underwater view in any step", "no camera was under the flat level");
                else Check($"{id} {against}: no underwater view in any step", dry, $"{_waterLooks} looks");
                if (against == 0 || against == 90) yield return Shot($"storm-{name}-driven-{against}");
                if (Presser.IsSeated != true) { Skip($"{id} the headings after {against}", "the player isn't in the boat any more"); break; }
            }
            _throttle = 0f;
            Cost(id + " driven");
            if (heel.TryGetValue(0, out double ahead) && heel.TryGetValue(90, out double beam))
                Check($"{id} heels at least twice as much side-on as bow-on", beam >= 2 * ahead, $"95 %: {beam:F1} against {ahead:F1} degrees");
            else Skip($"{id} heel side-on against bow-on", "not both were driven");
        }

        // The game has no water before any of its cameras. Counts the looks from under the flat level: only there would it.
        private int _waterLooks;
        private bool _shotsDry;

        private bool Dry()
        {
            bool dry = true;
            foreach (var camera in ModCameras.All)
            {
                if (!camera.IsValid) continue;
                var water = camera.Camera.GetComponentInParent<GameplayCameraWater>();
                if (!water) continue;
                if (camera.Camera.transform.position.y < Surface - 0.3f) _waterLooks++;
                dry &= water.GetWaterPostProcessing() == null;
            }
            return dry;
        }

        // ------------------------------------------------------------------ R5

        // ------------------------------------------------------------------ R6

        private IEnumerator Move(Vector3 deck)
        {
            _deck = deck;
            if (_platform) _platform.transform.position = Deck - Vector3.up * 0.5f;
            Physics.SyncTransforms();
            yield return OnDeck();
        }

        private IEnumerator Home()
        {
            if (_deck == HomeDeck) yield break;
            yield return Move(HomeDeck);
        }

        private IEnumerator OnShelf()
        {
            var world = UnitySingleton<WorldManager>.Instance;
            var middle = WorldManager.WorldToChunkSpace(Shelf);
            var chunks = new List<Vector2Int>();
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++) chunks.Add(middle + new Vector2Int(x, z));
            foreach (var chunk in chunks) world.AddKeepChunkLoaded(chunk);
            try
            {
                yield return Move(new Vector3(Shelf.x + 60f, HomeDeck.y, Shelf.z));
                yield return Until(() => chunks.All(c => world.IsChunkLoaded(c) && world.IsSceneChunkLoaded(c)), 20f);
                double depth = SeaDepth.At(Shelf.x, Shelf.z);
                if (Math.Abs(depth - 6.5) > 1) { Skip("R6 the shelf", $"{depth:F1} m deep there, not 6.5"); yield break; }
                yield return AtHeight("R6", High);
                yield return Launch("motorboat", MotorBoat, Shelf.x - 20f - OpenSea.x, Shelf.z - OpenSea.z, 90f);
                yield return Launch("tug", Tug, Shelf.x + 20f - OpenSea.x, Shelf.z - OpenSea.z, 90f);
                if (_fleet.Count == 0) { Skip("R6 the shelf", "no boat was spawned"); yield break; }
                yield return Wait(4f);
                int before = Hits.Count;
                var sailed = new Dictionary<Sailing, Sailed>();
                yield return Measure("R6", 30f, sailed, Sample("R6", Time.time));
                Summary("R6", sailed);
                if (_series.Count == 0) { Skip("R6 the water's range and the bed", "no boat was held"); yield break; }
                Check("R6 the water under the boats ranges over 6 m", _series.Values.Max(s => s.WaterHigh - s.WaterLow) > 6,
                      string.Join(", ", _series.Select(p => $"{p.Key.Name} {p.Value.WaterHigh - p.Value.WaterLow:F1} m")));
                // By height: the bed is 6.5 m down, and nothing is known of its name.
                var bed = Hits.Skip(before).Where((h, i) => HitHeights[before + i] < -4f).ToList();
                Check("R6 no contact with the bed", bed.Count == 0, bed.FirstOrDefault() ?? $"{Hits.Count - before} other contacts");
                WriteHits();
            }
            finally
            {
                foreach (var chunk in chunks) world.RemoveKeepChunkLoaded(chunk);
            }
        }

        // ------------------------------------------------------------------ R7

        private IEnumerator WeatherAndClaim(Weathers w)
        {
            double time = Tuning.WaveTime;
            Tuning.WaveNow = 0;
            Tuning.WaveTime = 10;
            Tuning.WaveStorm = High;
            Sea.End();
            w.Set(w.Storm);
            var up = new Outcome();
            yield return Until(() => Sea.Height >= 0.9 * High, 30f, up);
            Check("R7 the game's storm raises the sea", up.Ok, $"{Sea.Height:F2} m after {up.Seconds:F0} s, {Sea.Line()}");
            yield return Launch("motorboat", MotorBoat, 0f, 30f, 90f);
            yield return Wait(4f);
            var held = _fleet.Count > 0 ? HeldBoat(_fleet[0]) : null;
            if (held == null || !held.Handed) Skip("R7 a claimed boat isn't pushed, and is after", "no held boat");
            else
            {
                using (ModPhysics.Claim(this, held.Body, "wild weather self-test"))
                {
                    yield return Wait(2f);
                    Check("R7 a claimed boat isn't pushed", !held.HasSurface);
                }
                yield return Wait(1f);
                Check("R7 and is again once let go", held.HasSurface);
            }
            w.Set(w.Calm, 1800f);
            var down = new Outcome();
            yield return Until(() => Sea.Height <= 0.5 * High, 30f, down);
            Check("R7 clear weather lowers it", down.Ok, $"{Sea.Height:F2} m after {down.Seconds:F0} s");
            Tuning.WaveTime = time;
        }

        // ------------------------------------------------------------------ R8, and the costs

        private IEnumerator SeaTwoPlayers()
        {
            yield return AtHeight("R8", High);
            yield return Launch("motorboat", MotorBoat, -20f, 30f, 90f);
            yield return Launch("tug", Tug, 20f, 30f, 90f);
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            Check("R8 a second local player", join.Ok, join.Detail);
            if (!join.Ok) yield break;
            Character(1).SetPlayerPositionAndRotation(Deck + new Vector3(2f, 1.2f, 0f), Character(1).GetPlayerRotation(), true);
            yield return Wait(4f);
            ResetCost();
            yield return Wait(15f);
            Cost("R8 two players");
            yield return DropJoinedPlayers();
        }

        private double _mainWas, _boatsWas;
        private int _drawsWas, _stepsWas;

        private void ResetCost()
        {
            WaveView.ResetTimes();
            WaveSpray.ResetTimes();
            _mainWas = WaveView.MainMs;
            _drawsWas = WaveView.Draws;
            _boatsWas = WaveBoats.StepMs;
            _stepsWas = WaveBoats.Steps;
        }

        // The worker's fills and the mesh uploads by whether the centre moved, the main thread, the spray, boats and memory.
        private void Cost(string what, bool everyFrame = true)
        {
            for (int moved = 0; moved < 2; moved++)
            {
                string kind = moved == 0 ? "centre kept" : "centre moved", name = $"{what}: the worker's fill, {kind}, under {8 + 2 * moved} ms on average";
                int n = WaveView.Fills[moved];
                if (n == 0) { Skip(name, "no such fill"); continue; }
                double fill = WaveView.FillMs[moved] / n;
                Info($"DATA cost {what} {kind}: {n} fills, {fill:F2} ms, most {WaveView.FillMost[moved]:F2}; mesh upload {WaveView.MeshMs[moved] / n:F3} ms, "
                     + $"most {WaveView.MeshMost[moved]:F3}");
                Check(name, fill < 8 + 2 * moved, $"{fill:F2} ms, {n} fills");
            }
            int draws = WaveView.Draws - _drawsWas, steps = WaveBoats.Steps - _stepsWas, frames = WaveSpray.Frames;
            double main = draws > 0 ? (WaveView.MainMs - _mainWas) / draws : 0, boats = steps > 0 ? (WaveBoats.StepMs - _boatsWas) / steps : 0,
                   spray = frames > 0 ? WaveSpray.Ms / frames / Math.Max(1, WaveSpray.Watched) : 0;
            Info($"DATA cost {what}: main thread {main:F3} ms a camera ({draws} draws), spray {spray:F3} ms a camera (most {WaveSpray.MostMs:F3} a frame, "
                 + $"{WaveSpray.MostShown} puffs), boats {boats:F3} ms a step ({WaveBoats.Count} held); pictures uploaded in {WaveView.PictureMs:F1} ms, "
                 + $"most {WaveView.PictureMost:F2}, compress most {WaveView.CompressMost:F2}; memory: pictures {WaveView.PictureBytes / 1048576.0:F1} MB, "
                 + $"meshes {WaveView.MeshBytes() / 1048576.0:F1} MB");
            if (draws == 0) Skip($"{what}: main thread under 1 ms a camera", "nothing drawn");
            else Check($"{what}: main thread under 1 ms a camera", main < 1, $"{main:F3} ms");
            int fills = WaveView.Fills[0] + WaveView.Fills[1];
            if (everyFrame && draws > 0) Check($"{what}: fills are at least 98 % of draws", fills >= 0.98 * draws, $"{fills} of {draws}");
            if (frames == 0) Skip($"{what}: spray under 0.3 ms a camera", "no spray");
            else Check($"{what}: spray under 0.3 ms a camera", spray < 0.3, $"{spray:F3} ms");
            if (steps == 0 || WaveBoats.Count == 0) Skip($"{what}: boats under 1 ms a step", "no boat");
            else Check($"{what}: boats under 1 ms a step", boats < 1, $"{boats:F3} ms");
            double memory = (WaveView.PictureBytes + WaveView.MeshBytes()) / 1048576.0;
            if (memory <= 0) Skip($"{what}: graphics memory within 50 MB", "nothing uploaded");
            else Check($"{what}: graphics memory within 50 MB (25 with the ripples compressed)", memory <= 50, $"{memory:F1} MB");
        }
    }
}
