// The storm sea's part of the run: frame time with and without the sea (P1), pictures under a storm's sky and the game's fog
// put back (P2), a motorboat driven into the waves (P3), and an empty boat left behind (P4). Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters.Weather;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Settings = Disasters.Settings;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private int _seaVsync, _rate;
        private bool _uncapped;
        private ModCameraHook _fogGame, _fogHad;
        // The fog's end as the game had it and as the camera drew with it, at the last render.
        private float _gameFog, _hadFog;

        private void Uncap(bool on)
        {
            if (on == _uncapped) return;
            _uncapped = on;
            if (on)
            {
                _seaVsync = QualitySettings.vSyncCount;
                _rate = Application.targetFrameRate;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            else
            {
                QualitySettings.vSyncCount = _seaVsync;
                Application.targetFrameRate = _rate;
            }
        }

        private void FogWatchOn()
        {
            FogWatchOff();
            // Before the mod's push (10) and after every writer.
            _fogGame = ModCameras.OnBeforeRender(this, "test fog as the game has it", _ => _gameFog = RenderSettings.fogEndDistance, 5);
            _fogHad = ModCameras.OnBeforeRender(this, "test fog as drawn", _ => _hadFog = RenderSettings.fogEndDistance, 40);
        }

        private void FogWatchOff()
        {
            _fogGame?.Dispose();
            _fogHad?.Dispose();
            _fogGame = _fogHad = null;
        }

        private IEnumerator StormSky(Weathers w, Outcome ok)
        {
            w.Set(w.Storm);
            yield return Until(() => RenderSettings.fog && RenderSettings.fogEndDistance < 200f, 60f, ok);
            Check("P the storm's sky is up", ok.Ok, $"fog end {RenderSettings.fogEndDistance:F0}");
        }

        // ------------------------------------------------------------------ P1

        private IEnumerator FrameCost()
        {
            var eye = new Vector3(OpenSea.x, Surface + 9f, OpenSea.z + 30f);
            yield return Pin(eye, eye + Vector3.back * 40f);
            var medians = new double[3];
            var times = new List<float>();
            Uncap(true);
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    bool sea = i == 1;
                    Tuning.Waves = sea ? 1 : 0;
                    Tuning.WaveNow = 2;
                    var there = new Outcome();
                    yield return Until(() => sea ? Math.Abs(Sea.Height - High) < 0.05 : Sea.Height < 0.05, 30f, there);
                    yield return Wait(3f);
                    if (!there.Ok) Check($"P1 the sea is {(sea ? "up" : "flat")}", false, $"{Sea.Height:F2} m");
                    ResetCost();
                    yield return FrameTimes(times, 15f);
                    if (times.Count == 0) yield break;
                    medians[i] = times[times.Count / 2];
                    Info($"DATA P1 {(sea ? "with the sea" : "flat")}: H {Sea.Height:F2}, frame median {medians[i]:F2} ms, p95 {times[(int)(0.95 * (times.Count - 1))]:F2} ms, "
                         + $"{times.Count} frames");
                    if (sea) Cost("P1 12 m uncapped", false);
                }
            }
            finally
            {
                Uncap(false);
                Tuning.Waves = 1;
                Unpin();
            }
            const string name = "P1 the sea costs at most 1.5 ms a frame";
            double flat = (medians[0] + medians[2]) / 2;
            string numbers = $"with {medians[1]:F2} ms, flat {medians[0]:F2} and {medians[2]:F2}";
            if (medians.Any(m => Math.Abs(m - 16.7) < 0.3 || Math.Abs(m - 8.3) < 0.3)) Skip(name, "the frame rate is capped: " + numbers);
            else Check(name, medians[1] - flat <= 1.5, numbers);
        }

        // ------------------------------------------------------------------ P2

        private sealed class Viewpoint
        {
            internal string Name;
            internal Func<double, (Vector3 Eye, Vector3 Look)> At;
            /// <summary>The pose just before the shot, where it differs from the one the moment was chosen with.</summary>
            internal Func<(Vector3 Eye, Vector3 Look)> Last;
            internal double Time;
        }

        // The water over the sea's level.
        private static float Water(Vector3 at, double t) => (float)WaveField.Height(at.x, at.z, t);

        // How high the highest wave ahead stands over the eye, as a slope.
        private static double Ahead(Vector3 eye, Vector3 look, double t)
        {
            var way = new Vector3(look.x - eye.x, 0f, look.z - eye.z).normalized;
            double most = -9;
            for (double d = 5; d < 700; d *= 1.04)
                most = Math.Max(most, (Surface + WaveField.Height(eye.x + way.x * d, eye.z + way.z * d, t) - eye.y) / d);
            return most;
        }

        // Not picked by eye: in the next 45 s, the moment with the 95th percentile of that angle. No two within 4 s.
        private static void Choose(List<Viewpoint> views)
        {
            double from = Sea.PictureTime + 4;
            var taken = new List<double>();
            foreach (var view in views)
            {
                var all = Enumerable.Range(0, 180).Select(i => from + i * 0.25)
                    .Select(t => { var v = view.At(t); return (T: t, A: Ahead(v.Eye, v.Look, t)); }).ToList();
                double wanted = all.Select(x => x.A).OrderBy(a => a).ElementAt((int)(0.95 * (all.Count - 1)));
                view.Time = all.Where(x => taken.All(o => Math.Abs(o - x.T) >= 4)).OrderBy(x => Math.Abs(x.A - wanted)).First().T;
                taken.Add(view.Time);
            }
        }

        private IEnumerator Picture(string shot, double chosen, Vector3 eye, int thrownBefore)
        {
            var boats = string.Join(", ", _fleet.Where(b => b.Vehicle)
                .Select(b => $"{b.Name.Replace(' ', '_')} x {b.Vehicle.transform.position.x:F1} z {b.Vehicle.transform.position.z:F1}"));
            var sky = RenderSettings.fogColor;
            Info($"DATA P2 {shot}: chosen {chosen:F2}, shot at {Sea.PictureTime:F2}, eye {eye}, H {Sea.Height:F1}, sky ({sky.r:F2}, {sky.g:F2}, {sky.b:F2}), "
                 + $"fog end {_hadFog:F0} (game {_gameFog:F0}), {WaveSpray.Shown} puffs, {WaveSpray.Thrown - thrownBefore} thrown by hulls in 2 s; {boats}; {Sea.Line()}");
            _shotsDry &= Dry();
            yield return Shot(shot);
        }

        private IEnumerator Shoot(List<Viewpoint> views, float height)
        {
            Choose(views);
            foreach (var view in views.OrderBy(v => v.Time))
            {
                // The boats drift: put back long enough before that their own splash is gone.
                yield return Until(() => Sea.PictureTime >= view.Time - 3, 50f);
                foreach (var boat in _fleet) SetBack(boat);
                var pose = view.At(view.Time);
                yield return Pin(pose.Eye, pose.Look);
                yield return Until(() => Sea.PictureTime >= view.Time - 2, 2f);
                int thrown = WaveSpray.Thrown;
                yield return Until(() => Sea.PictureTime >= view.Time - 0.15, 3f);
                pose = view.Last != null ? view.Last() : view.At(view.Time);
                yield return Pin(pose.Eye, pose.Look);
                yield return Until(() => Sea.PictureTime >= view.Time, 2f);
                yield return Picture($"storm-{view.Name}-{height:F0}", view.Time, pose.Eye, thrown);
                if (height != High || view.Name != "high") continue;
                double fog = Tuning.WaveFog, foam = Tuning.WaveFoam;
                Tuning.WaveFog = 0;
                yield return Frames(5);
                yield return Picture("storm-high-12-nofog", view.Time, pose.Eye, thrown);
                Tuning.WaveFog = fog;
                Tuning.WaveFoam = 1;
                yield return Wait(0.5f);
                yield return Picture("storm-high-12-foam1", view.Time, pose.Eye, thrown);
                Tuning.WaveFoam = foam;
            }
        }

        private IEnumerator StormPictures()
        {
            yield return AtHeight("P2", High);
            FogWatchOn();
            yield return Launch("motorboat", MotorBoat, 0f, 30f, 180f);
            yield return Launch("super yacht", SuperYacht, 60f, 30f, 180f);
            var small = _fleet.FirstOrDefault(b => b.Name == "motorboat");
            var big = _fleet.FirstOrDefault(b => b.Name == "super yacht");
            if (small == null || big == null) { Skip("P2 pictures", "a boat wasn't spawned"); yield break; }
            var waited = new Outcome();
            yield return Until(() => WaveView.PicturesUp == WaveView.PictureSlots, 40f, waited);
            Check("P2 all the sea's pictures are up", waited.Ok, $"{WaveView.PicturesUp} of {WaveView.PictureSlots}");
            Check("P2 compressing a picture takes at most 5 ms", WaveView.CompressMost <= 5, $"{WaveView.CompressMost:F2} ms");

            // The camera looks toward -z, into the waves.
            var on = Vector3.back;
            Vector3 Ground(Sailing boat, float y) => new Vector3(boat.Vehicle.transform.position.x, y, boat.Vehicle.transform.position.z);
            (Vector3, Vector3) From(Vector3 eye) => (eye, eye + on * 40f);
            // The game's own driving camera: how far back and how high over the water it aims.
            (Vector3, Vector3) Follow(Sailing boat, double t, float back, float over)
            {
                float water = Surface + Water(boat.Vehicle.transform.position, t), a = 20f * Mathf.Deg2Rad;
                var eye = Ground(boat, water + over + back * Mathf.Sin(a)) - on * (back * Mathf.Cos(a));
                return (eye, Ground(boat, water + over));
            }
            float Bridge(double t)
            {
                float sum = 0f;
                for (int i = -4; i <= 4; i++) sum += Water(big.Vehicle.transform.position + on * (i * 4f), t);
                return Surface + sum / 9f + 6.5f;
            }
            // The deck under a point ahead of the middle, in the ship's own space.
            yield return Wait(2f);
            var ship = big.Vehicle.transform;
            var above = ship.position + ship.forward * 12f + Vector3.up * 15f;
            var hits = Physics.RaycastAll(above, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => h.collider.GetComponentInParent<PlayerVehicle>() == big.Vehicle).OrderBy(h => h.distance).ToList();
            Vector3? deck = hits.Count > 0 ? ship.InverseTransformPoint(hits[0].point) : (Vector3?)null;
            Info($"DATA P2 foredeck: {(deck.HasValue ? deck.Value.ToString() : "no hit, the old bridge view")}");
            var views = new List<Viewpoint>
            {
                new Viewpoint { Name = "deck", At = t => From(Ground(small, Surface + Water(small.Vehicle.transform.position, t) + 2.15f)) },
                new Viewpoint { Name = "driving", At = t => Follow(small, t, 10f, 2f) },
                new Viewpoint
                {
                    Name = "foredeck", At = t => From(Ground(big, Bridge(t))),
                    Last = deck.HasValue ? () =>
                    {
                        var eye = big.Vehicle.transform.TransformPoint(deck.Value) + Vector3.up * 1.7f;
                        return (eye, eye + big.Vehicle.transform.forward * 40f);
                    } : (Func<(Vector3, Vector3)>)null,
                },
                new Viewpoint { Name = "shipdriving", At = t => Follow(big, t, 32f, 0f) },
                new Viewpoint { Name = "high", At = t => From(Ground(small, Surface + 9f)) },
                new Viewpoint
                {
                    Name = "plane",
                    At = t =>
                    {
                        var eye = Ground(small, Surface + 120f);
                        return (eye, eye + (on * Mathf.Cos(24f * Mathf.Deg2Rad) + Vector3.down * Mathf.Sin(24f * Mathf.Deg2Rad)) * 100f);
                    },
                },
            };
            _waterLooks = 0;
            _shotsDry = true;
            foreach (float height in new[] { High, Disaster })
            {
                yield return AtHeight("P2", height);
                yield return Wait(2f);
                if (height == Disaster) ResetCost();
                yield return Shoot(views, height);
                if (height == Disaster) Cost("P2 16 m");
            }
            if (_waterLooks == 0) Skip("P2 no underwater view in a trough", "no camera was under the flat level");
            else Check("P2 no underwater view in a trough", _shotsDry, $"{_waterLooks} looks");
            yield return ClearFleet();
            yield return FogComesBack();
        }

        // Over a stormy sea the camera draws with the farther fog and nothing else keeps it; in a calm sea, over land and with the
        // mod off it draws with the game's own.
        private IEnumerator FogComesBack()
        {
            var sea = new Vector3(OpenSea.x, Surface + 40f, OpenSea.z);
            yield return AtHeight("P2 fog", High);
            yield return Pin(sea, sea + Vector3.back * 40f);
            yield return Wait(3f);
            string Numbers() => $"drawn {_hadFog:F1}, game {_gameFog:F1}, after the frame {RenderSettings.fogEndDistance:F1}, H {Sea.Height:F2}";
            bool Back() => Mathf.Abs(_hadFog - _gameFog) < 0.01f && Mathf.Abs(RenderSettings.fogEndDistance - _gameFog) < 0.5f;
            Check("P2 fog: pushed out over a stormy sea, and the game's again after each frame",
                  _hadFog > _gameFog + 100f && Mathf.Abs(RenderSettings.fogEndDistance - _gameFog) < 0.5f, Numbers());

            var land = Vector3.zero;
            bool found = false;
            for (int r = 50; r <= 1400 && !found; r += 25)
                for (int a = 0; a < 36 && !found; a++)
                {
                    float x = OpenSea.x + r * Mathf.Cos(a * Mathf.PI / 18), z = OpenSea.z + r * Mathf.Sin(a * Mathf.PI / 18);
                    if (Mathf.Abs(x) > 1490 || Mathf.Abs(z) > 1490 || SeaDepth.At(x, z) > 0.0) continue;
                    land = new Vector3(x, Surface + 60f, z);
                    found = true;
                }
            if (!found) Skip("P2 fog: the game's over land", "no land found");
            else
            {
                yield return Pin(land, land + Vector3.back * 40f);
                yield return Wait(4f);
                Check("P2 fog: the game's over land", Back(), $"{Numbers()}, at ({land.x:F0}, {land.z:F0})");
                yield return Pin(sea, sea + Vector3.back * 40f);
                yield return Wait(3f);
            }

            Tuning.WaveStorm = 3;
            var calm = new Outcome();
            yield return Until(() => Sea.Height <= 3.05, 60f, calm);
            yield return Wait(1f);
            Check("P2 fog: the game's when the sea has calmed", calm.Ok && Back(), Numbers());
            Tuning.WaveStorm = High;
            yield return AtHeight("P2 fog again", High);
            yield return Wait(3f);
            Settings.Active.Value = false;
            // The sea takes its time to sink, and the fog stays out over it as long as it is there.
            var sunk = new Outcome();
            yield return Until(() => Sea.Height <= 0, 60f, sunk);
            yield return Wait(1f);
            Check("P2 fog: the game's with the mod switched off", sunk.Ok && _hadFog > 0 && Back(), Numbers());
            Settings.Active.Value = true;
            Unpin();
            FogWatchOff();
        }

        // ------------------------------------------------------------------ P3

        private IEnumerator DrivenInStorm()
        {
            Settings.Active.Value = true;
            Tuning.WaveStorm = High;
            yield return AtHeight("P3", High);
            yield return Launch("motorboat", MotorBoat, 0f, 30f, 180f, original: true);
            if (_fleet.Count == 0) { Skip("P3 driven in a storm", "not spawned"); yield break; }
            var boat = _fleet[0];
            var ok = new Outcome();
            yield return Aboard(boat, "P3", ok);
            if (!ok.Ok) yield break;
            Unpin();
            boat.Facing = Quaternion.Euler(0f, 180f, 0f);
            SetBack(boat);
            int slams = 0;
            Action<WaveBoats.Boat, BoatEvent, float> heard = (held, what, value) =>
            {
                if (what == BoatEvent.Slam && held.Vehicle == boat.Vehicle) slams++;
            };
            WaveBoats.Happened += heard;
            var sample = Sample("driven-motorboat", Time.time);
            int samples = 0, under = 0, taken = 0, thrown = 0, slammed = 0;
            float deepest = 0f, began = Time.time, hit = -1f;
            var after = new[] { 0.2f, 0.5f, 1f };
            bool first = false;
            _throttle = 1f;
            while (Time.time - began < 20f)
            {
                yield return new WaitForFixedUpdate();
                Refind(boat);
                if (!boat.Vehicle) break;
                sample();
                Breathe();
                float t = Time.time - began;
                var body = boat.Vehicle.GetComponent<Rigidbody>();
                var forward = boat.Vehicle.transform.forward;
                float error = Mathf.DeltaAngle(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 180f) * Mathf.Deg2Rad;
                _rudder = Mathf.Clamp(-3f * error + body.angularVelocity.y, -1f, 1f);
                if (Drifted(boat)) SetBack(boat);
                var held = HeldBoat(boat);
                if (held != null && held.Points != null)
                {
                    var bow = body.position + body.rotation * new Vector3((float)held.Bow.X, (float)held.Bow.Y, (float)held.Bow.Z);
                    float depth = Surface + Water(bow, Sea.PictureTime) - bow.y;
                    samples++;
                    if (depth > 0f) under++;
                    deepest = Mathf.Max(deepest, depth);
                }
                if (!first && t >= 4f)
                {
                    first = true;
                    thrown = WaveSpray.Thrown;
                    slammed = slams;
                    Info($"DATA P3 storm-p3-4s: shot at {Sea.PictureTime:F2}");
                    StartCoroutine(Shot("storm-p3-4s"));
                }
                else if (first && hit < 0f && t >= 4.5f)
                {
                    if (slams > slammed || WaveSpray.Thrown > thrown)
                    {
                        hit = t;
                        Info($"DATA P3 hit at {t:F2} s, {(slams > slammed ? "a slam" : "a hull's splash")}");
                    }
                    slammed = slams;
                    thrown = WaveSpray.Thrown;
                }
                if (hit >= 0f && taken < after.Length && t - hit >= after[taken])
                {
                    string shot = $"storm-p3-hit{taken + 1}";
                    Info($"DATA P3 {shot}: {t - hit:F2} s after the hit, shot at {Sea.PictureTime:F2}");
                    StartCoroutine(Shot(shot));
                    taken++;
                }
            }
            _throttle = _rudder = 0f;
            WaveBoats.Happened -= heard;
            if (samples == 0) Skip("P3 driven into the waves", "not held");
            else
                Info($"DATA P3 bow point under the drawn water in {100.0 * under / samples:F1} % of {samples} steps, deepest {deepest:F2} m; "
                     + $"{slams} slams, {taken} of 3 pictures after a hit");
        }

        // ------------------------------------------------------------------ P4

        private IEnumerator LeftBehind()
        {
            const string name = "P4 a boat left behind";
            Settings.Active.Value = true;
            Tuning.WaveStorm = High;
            yield return Home();
            yield return OnDeck();
            yield return AtHeight("P4", High);
            // 100 m from the deck.
            yield return Launch("motorboat", MotorBoat, 0f, -20f, 180f);
            if (_fleet.Count == 0) { Skip(name, "not spawned"); yield break; }
            var boat = _fleet[0];
            var held = new Outcome();
            yield return Until(() => HeldBoat(boat)?.Handed == true, 10f, held);
            if (!held.Ok) { Skip(name, "not held"); yield break; }
            var at = boat.Vehicle.transform.position;
            var away = new Vector3(HomeDeck.x - at.x, 0f, HomeDeck.z - at.z).normalized;
            yield return Move(new Vector3(at.x, HomeDeck.y, at.z) + away * 185f);
            var moored = new Outcome();
            yield return Until(() => { Refind(boat); return HeldBoat(boat)?.Moored == true; }, 8f, moored);
            Check($"{name} is moored", moored.Ok, $"{(boat.Vehicle ? Vector3.Distance(boat.Vehicle.transform.position, Deck) : -1):F0} m from the deck");
            if (!boat.Vehicle) yield break;
            var from = boat.Vehicle.transform.position;
            var sample = Sample("behind-motorboat", Time.time);
            var high = new List<double>();
            var water = new List<double>();
            int steps = 0, good = 0;
            float sideways = 0f, began = Time.time;
            while (Time.time - began < 25f)
            {
                yield return new WaitForFixedUpdate();
                Refind(boat);
                steps++;
                if (!boat.Vehicle) continue;
                sample();
                var one = HeldBoat(boat);
                if (one != null && one.Handed && one.Moored && one.Main && one.Main.CurrentWaterDataProvider == one.Water) good++;
                var p = boat.Vehicle.transform.position;
                sideways = Mathf.Max(sideways, new Vector2(p.x - from.x, p.z - from.z).magnitude);
                high.Add(p.y - Surface);
                water.Add(Water(p, Sea.StepTime));
            }
            Check($"{name}: held, moored and on our water in 98 % of the steps", good >= 0.98 * steps, $"{good} of {steps}");
            Check($"{name}: under 10 m of sideways travel", sideways < 10f, $"{sideways:F1} m");
            if (high.Count < 100) { Skip($"{name}: rides up and down with the water", "not measured"); yield break; }
            double a = high.Average(), b = water.Average(), ab = 0, aa = 0, bb = 0;
            for (int i = 0; i < high.Count; i++)
            {
                ab += (high[i] - a) * (water[i] - b);
                aa += (high[i] - a) * (high[i] - a);
                bb += (water[i] - b) * (water[i] - b);
            }
            double corr = aa * bb > 0 ? ab / Math.Sqrt(aa * bb) : 0, range = high.Max() - high.Min();
            Check($"{name}: rides up and down with the water", range > 4 && corr >= 0.8,
                  $"range {range:F1} m (water {water.Max() - water.Min():F1}), correlation {corr:F2}");
            var there = boat.Vehicle.transform.position;
            var eye = new Vector3(there.x + 18f, Surface + 14f, there.z + 17f);
            yield return Pin(eye, new Vector3(there.x, there.y, there.z));
            yield return Wait(0.5f);
            Info($"DATA P4 storm-p4: shot at {Sea.PictureTime:F2}");
            yield return Shot("storm-p4");
            Unpin();
        }
    }
}
