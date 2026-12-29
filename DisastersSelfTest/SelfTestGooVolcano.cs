// The clogged chimneys and the eruption in part "goo" (plan-goo-1b.md 4): where the cameras stand, the plant leak's timeline,
// what is measured on the way, and that the chimneys are the game's own afterwards. Test only, never in the mod.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters.Goo;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

#if !NET6_0_OR_GREATER
namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const string GooSkinName = "Disasters goo chimney";
        private static readonly Vector3 GooCityLook = new Vector3(-760f, 220f, -290f);

        // Frame times by what was on screen, each list on its own.
        private readonly Dictionary<string, List<float>> _gooFrames = new Dictionary<string, List<float>>();
        private readonly List<float> _gooSkinMs = new List<float>();
        private string _gooSpan;
        private int _gooSkip;
        private bool _gooPicturing;
        private float _gooSkipUntil;
        /// <summary>No two pictures nearer in game seconds than this, but for two that are both wanted.</summary>
        private const double GooApart = 3.6;
        private double _gooCleanAt, _gooSputterSum, _gooTailSum;
        private int _gooSputterFrames, _gooTailFrames;
        private Vector3? _gooWide;
        // The eruption's frames and the pictures, by real time: a frame near a picture is no measure of the worst.
        private readonly List<(float At, double Age, double Ms)> _gooEruptFrames = new List<(float, double, double)>();
        private readonly List<(float From, float To)> _gooShots = new List<(float, float)>();
        private double _gooEruptSum;
        private int _gooEruptTimed;

        private sealed class GooStep1b
        {
            internal double Age;
            internal string Camera, Name;
            internal Vector3 Eye, Look;
            internal Action Do;
        }

        private void GooVolcanoReset()
        {
            _gooFrames.Clear();
            _gooSkinMs.Clear();
            _gooSpan = null;
            _gooSkip = 0;
            _gooSkipUntil = 0f;
            _gooPicturing = false;
            _gooCleanAt = _gooSputterSum = _gooTailSum = 0;
            _gooSputterFrames = _gooTailFrames = 0;
            _gooEruptFrames.Clear();
            _gooShots.Clear();
            _gooEruptSum = 0;
            _gooEruptTimed = 0;
        }

        private void GooSpanTime(string span, float ms)
        {
            if (!_gooFrames.TryGetValue(span, out var list)) _gooFrames[span] = list = new List<float>();
            list.Add(ms);
        }

        // Called from GooWatch, but not for the few frames after a picture or a camera's move.
        private void GooFrameTime()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            if (_gooSpan != null) GooSpanTime(_gooSpan, ms);
            if (!GooEvent.Live || GooEvent.Plan == null) return;
            double age = GooEvent.Age, blow = GooEvent.Plan.Bursts[0].Time;
            if (GooEvent.Phase == GooPhase.Sputter) _gooBusy.Add(ms);
            if (GooEvent.Phase == GooPhase.Warning && age >= 6) GooSpanTime("clogged", ms);
            if (age >= blow && age <= blow + 3) GooSpanTime("blow", ms);
        }

        private void GooVolcanoWatch()
        {
            GooErupted(out double total, out int timed);
            if (timed == _gooEruptTimed + 1) _gooEruptFrames.Add((Time.realtimeSinceStartup, GooEvent.Age, total - _gooEruptSum));
            _gooEruptSum = total;
            _gooEruptTimed = timed;
            if (GooEvent.Cleaning && _gooCleanAt == 0) _gooCleanAt = GooEvent.Age;
            if (GooClog.Made > 0 && GooEvent.Age < GooEvent.Plan.Begins(GooPhase.Tail) + 4) _gooSkinMs.Add((float)GooClog.LastMs);
            // The eruption counts its whole leak: what it had at the sputter's start and end gives the sputter alone.
            if (GooEvent.Phase == GooPhase.Sputter && _gooSputterFrames == 0) GooErupted(out _gooSputterSum, out _gooSputterFrames);
            if (GooEvent.Phase >= GooPhase.Tail && _gooTailFrames == 0) GooErupted(out _gooTailSum, out _gooTailFrames);
        }

        private static void GooErupted(out double sum, out int frames)
        {
            sum = (double)AccessTools.Field(typeof(GooErupt), "_msSum").GetValue(null);
            frames = (int)AccessTools.Field(typeof(GooErupt), "_timed").GetValue(null);
        }

        private string GooFrames(string span)
        {
            if (!_gooFrames.TryGetValue(span, out var list) || list.Count == 0) return $"{span} none";
            return $"{span} {list.Average():F2} mean, {list.Max():F1} worst of {list.Count}";
        }

        // ------------------------------------------------------------------ cameras

        // A tower or stack as seen from an eye: just over its mouth, and in front of its own side high up.
        private static Vector3[] GooChimneyTargets(Vector3 eye, int chimney, float over)
        {
            var c = GooPlan.Chimneys[chimney];
            var mouth = new Vector3((float)c.X, (float)c.Y, (float)c.Z);
            var toEye = Vector3.ProjectOnPlane(eye - mouth, Vector3.up).normalized;
            var targets = new List<Vector3> { mouth + Vector3.up * over };
            if (chimney < 2) targets.Add(new Vector3(mouth.x, 125f, mouth.z) + toEye * 34f);
            return targets.ToArray();
        }

        private static bool GooSeesChimneys(Vector3 eye, float over, params int[] chimneys) =>
            GooSees(eye, null, chimneys.SelectMany(c => GooChimneyTargets(eye, c, over)).ToArray());

        private static Vector3 GooStanding(float x, float z) => GooHit(new Vector3(x, 0f, z)) + Vector3.up * 1.7f;

        // Plan 1b 4's eye east of the plant; where that doesn't see the tower, others round it.
        private void GooGroundCamera(int chimney, out Vector3 eye, out Vector3 look)
        {
            look = new Vector3(-765f, 118f, -305f);
            eye = GooStanding(-640f, -270f);
            var old = new Vector3(-700f, 120f, -200f);
            var to = look - eye;
            if (Physics.Raycast(eye, to.normalized, out var hit, Mathf.Min(40f, to.magnitude), Physics.DefaultRaycastLayers,
                                QueryTriggerInteraction.Ignore))
            {
                Info($"DATA goo camera ground: {hit.collider.name} {hit.distance:F0} m in front of {eye}, the old eye {old} used");
                eye = old;
            }
            if (GooSeesChimneys(eye, 30f, chimney)) return;
            var tower = GooPlan.Chimneys[chimney];
            foreach (float distance in new[] { 150f, 190f, 120f, 230f })
                foreach (float bearing in new[] { 90f, 60f, 120f, 30f, 150f, 0f, 180f, 270f })
                {
                    var at = Quaternion.Euler(0f, bearing, 0f) * Vector3.forward * distance;
                    var other = GooStanding((float)tower.X + at.x, (float)tower.Z + at.z);
                    if (!GooSeesChimneys(other, 30f, chimney)) continue;
                    Info($"DATA goo camera ground: {eye} doesn't see {tower.Name}, {other} used ({distance:F0} m, bearing {bearing:F0})");
                    eye = other;
                    look = new Vector3((float)tower.X, 118f, (float)tower.Z);
                    return;
                }
            Check($"goo camera ground: a clear line to {tower.Name}", false, $"none found, {eye} used");
        }

        private Vector3 GooWideCamera()
        {
            if (_gooWide.HasValue) return _gooWide.Value;
            var eye = new Vector3(-330f, Mathf.Max(130f, GooHit(new Vector3(-330f, 0f, -180f)).y + 30f), -180f);
            var to = new Vector3(-765f, 200f, -300f) - eye;
            if (Physics.Raycast(eye, to.normalized, out var hit, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                Info($"DATA goo camera wide: {hit.collider.name} {hit.distance:F0} m in front of {eye}, 40 m higher");
                eye += Vector3.up * 40f;
            }
            eye = GooEye(eye, null, GooChimneyTargets(eye, 0, 30f).Concat(GooChimneyTargets(eye, 1, 30f)).ToArray());
            _gooWide = eye;
            return eye;
        }

        // From where the player stands at the gate, as near to it as sees both towers' mouths.
        private Vector3 GooGateCamera()
        {
            foreach (float lift in new[] { 2f, 6f, 12f, 20f })
                foreach (var off in new[] { Vector3.zero, Vector3.right * 15f, Vector3.left * 15f, Vector3.forward * 20f,
                                            Vector3.right * 35f, Vector3.left * 35f })
                {
                    var eye = GooGate + off + Vector3.up * lift;
                    if (!GooSees(eye, null, new[] { GooChimneyTargets(eye, 0, 30f)[0], GooChimneyTargets(eye, 1, 30f)[0] })) continue;
                    if (off != Vector3.zero || lift != 2f) Info($"DATA goo camera gate: moved {off} and {lift - 2f:F0} m up");
                    return eye;
                }
            Check("goo camera gate: a clear line to both towers", false, $"none found near {GooGate}");
            return GooGate + Vector3.up * 2f;
        }

        // At the city's edge: over the player, higher and nearer to the plant until both towers are in sight.
        private Vector3 GooCityCamera(Vector3 over)
        {
            var toward = Vector3.ProjectOnPlane(GooCityLook - over, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, toward);
            foreach (float nearer in new[] { 0f, 80f, 160f, 240f })
                foreach (float across in new[] { 0f, 50f, -50f, 100f, -100f })
                    foreach (float lift in new[] { 25f, 45f, 65f, 85f, 105f })
                    {
                        var eye = over + toward * nearer + side * across + Vector3.up * lift;
                        if (!GooSeesChimneys(eye, 25f, 0, 1)) continue;
                        Info($"DATA goo camera city: {eye}, {nearer:F0} m nearer, {across:F0} across, {lift:F0} up, " +
                             $"{Vector3.ProjectOnPlane(GooCityLook - eye, Vector3.up).magnitude:F0} m from the plant");
                        return eye;
                    }
            Check("goo city: a place sees the chimneys", false, $"none found from {over}");
            return over + Vector3.up * 105f;
        }

        // ------------------------------------------------------------------ the chimneys

        // The game's own six (seven objects: the west tower is there twice): shown, material, colliders and their smoke's colour.
        private static List<string> GooChimneyState()
        {
            var plant = new Vector3((float)GooPlan.PlantX, 100f, (float)GooPlan.PlantZ);
            var lines = new List<string>();
            foreach (var system in Object.FindObjectsOfType<ParticleSystem>())
            {
                if (system.name != "Power Plant Smoke" && system.name != "Smoke02" || (system.transform.position - plant).magnitude >= 200f) continue;
                var parent = system.transform.parent;
                if (!parent) continue;
                var renderer = parent.GetComponent<MeshRenderer>();
                var colliders = parent.GetComponents<Collider>().Select(c => $"{c.GetType().Name} {c.enabled} {c.bounds.center} {c.bounds.size}");
                var smoke = GooSmokeColour(system.main.startColor);
                lines.Add($"{parent.name} at {parent.position}: shown {(renderer ? renderer.enabled.ToString() : "no renderer")}, " +
                          $"material {(renderer && renderer.sharedMaterial ? renderer.sharedMaterial.GetInstanceID() : 0)}, " +
                          $"{string.Join(", ", colliders)}, smoke {smoke}");
            }
            lines.Sort(StringComparer.Ordinal);
            return lines;
        }

        // Only the fields its mode uses: the others hold whatever is left in them.
        private static string GooSmokeColour(ParticleSystem.MinMaxGradient colour)
        {
            string Keys(Gradient g) => g == null ? "none"
                : string.Join(" ", g.colorKeys.Select(k => $"{k.color}@{k.time:F2}")) + " alpha " +
                  string.Join(" ", g.alphaKeys.Select(k => $"{k.alpha:F2}@{k.time:F2}"));
            switch (colour.mode)
            {
                case ParticleSystemGradientMode.Color: return $"Color {colour.color}";
                case ParticleSystemGradientMode.TwoColors: return $"TwoColors {colour.colorMin} {colour.colorMax}";
                case ParticleSystemGradientMode.TwoGradients: return $"TwoGradients {Keys(colour.gradientMin)}; {Keys(colour.gradientMax)}";
                default: return $"{colour.mode} {Keys(colour.gradient)}";
            }
        }

        private static List<GameObject> GooSkins() =>
            Object.FindObjectsOfType<GameObject>().Where(o => o.name == GooSkinName).ToList();

        // Every outer ring is at or over its rest place and size, the foot ring exactly there.
        private void GooSkinsCheck()
        {
            Check("goo plant: 6 chimney skins", GooClog.Made == 6, GooClog.Debug());
            var skins = GooSkins();
            int seen = 0;
            var wrong = new List<string>();
            foreach (var skin in skins)
            {
                var at = skin.transform.position;
                int c = Array.FindIndex(GooPlan.Chimneys, one => Mathf.Abs(at.x - (float)one.X) <= 3f && Mathf.Abs(at.z - (float)one.Z) <= 3f);
                if (c < 0) { wrong.Add($"one at {at} is no chimney's"); continue; }
                seen |= 1 << c;
                var profile = ChimneyShape.Of(ChimneyShape.KindOf(c));
                var vertices = skin.GetComponent<MeshFilter>().sharedMesh.vertices;
                int sides = profile.Sides;
                if (vertices.Length != profile.Rows.Length * sides) { wrong.Add($"{GooPlan.Chimneys[c].Name}: {vertices.Length} vertices"); continue; }
                double least = double.MaxValue, top = 0;
                for (int j = 0; j < profile.Rows.Length; j++)
                {
                    var row = profile.Rows[j];
                    if (row.Inner) continue;
                    var centre = Vector3.zero;
                    for (int i = 0; i < sides; i++) centre += vertices[j * sides + i] / sides;
                    var first = vertices[j * sides];
                    double radius = new Vector2(first.x - centre.x, first.z - centre.z).magnitude;
                    double spare = radius - (row.R + profile.Pad);
                    least = Math.Min(least, Math.Min(spare, first.y - row.Y));
                    top = Math.Max(top, first.y);
                    if (j == 0 && (Math.Abs(spare) > 0.01 || Math.Abs(first.y - row.Y) > 0.01 || new Vector2(centre.x, centre.z).magnitude > 0.01f))
                        wrong.Add($"{GooPlan.Chimneys[c].Name}: foot ring off rest ({spare:F3} m wider, y {first.y:F3} for {row.Y}, centre {centre})");
                }
                if (least < -0.01 || top < profile.Top - 0.01) wrong.Add($"{GooPlan.Chimneys[c].Name}: under rest by {-least:F3} m, top {top:F2} of {profile.Top}");
                Info($"DATA goo skin {GooPlan.Chimneys[c].Name} at age {GooEvent.Age:F0}: top {top:F2} (rest {profile.Top}), least spare {least:F3} m");
            }
            Check("goo plant: at 20 s every skin is at or over rest, its foot at rest", skins.Count == 6 && seen == 63 && wrong.Count == 0,
                  $"{skins.Count} skins, {string.Join("; ", wrong)}");
        }

        // ------------------------------------------------------------------ the plant leak

        // The first seed from 1234 up that aims at least 4 blobs within 8 m of a player (plan 1b 0.2).
        private uint GooSeed()
        {
            for (uint seed = 1234; seed < 1334; seed++)
            {
                int near = new GooPlan(seed, GooSize.Normal).Blobs.Count(b => b.Kind == PoolRules.Leader && b.Aim == GooAim.Player && b.OffX * b.OffX + b.OffZ * b.OffZ < 64);
                if (near < 4) continue;
                Info($"DATA goo seed {seed}: {near} player blobs within 8 m");
                return seed;
            }
            Check("goo a seed aims 4 blobs within 8 m of a player", false, "none from 1234 to 1333");
            return 1234;
        }

        private IEnumerator GooCalmFrom(string span, Vector3 eye, Vector3 look)
        {
            yield return Pin(eye, look);
            yield return Wait(0.5f);
            _gooSpan = span;
            _gooSkip = 3;
            yield return Wait(0.1f);
            float from = Time.time;
            yield return GooUntil(() => Time.time - from >= 2f, 5f);
            _gooSpan = null;
        }

        private IEnumerator GooPicture(string camera, Vector3 eye, Vector3 look, string name)
        {
            _gooSpan = camera;
            _pinEye = eye;
            _pinLook = look;
            _gooPicturing = true;
            float from = Time.realtimeSinceStartup;
            yield return PinnedShot(name);
            _gooShots.Add((from, Time.realtimeSinceStartup));
            _gooPicturing = false;
            _gooSkipUntil = Time.unscaledTime + 0.3f;
        }

        private List<GooStep1b> _gooSteps;
        private List<string> _gooChimneysBefore;

        // Before the leak: the cameras, the chimneys as the game has them, calm frames from each, and what to do at which age.
        private IEnumerator GooPrepare(uint seed)
        {
            // The same plan as the leak's, to know when things happen.
            var plan = new GooPlan(seed, GooSize.Normal);
            var bursts = plan.Bursts;
            double blow = bursts[0].Time;
            // Not the choke before the blow, which has its own picture.
            var cough = plan.Coughs.Where(c => c.Chimney < 2 && !c.Last).DefaultIfEmpty(plan.Coughs.Last()).Last();
            // The biggest burst while no other camera's frames are measured.
            var big = bursts.Where(b => b.Time > blow + 6 && b.Time < 59 || b.Time > 93 && b.Time < 115)
                .OrderByDescending(b => b.Blobs).ThenByDescending(b => b.Time).Select(b => b.Time).DefaultIfEmpty(blow + 10).First();
            Info($"DATA goo timeline: blow at {blow:F1}, clog cough at {cough.Time:F1} on {GooPlan.Chimneys[cough.Chimney].Name} " +
                 $"(strength {cough.Strength:F2}), big burst at {big:F1}");

            GooGroundCamera(cough.Chimney, out var groundEye, out var groundLook);
            Vector3 wideEye = GooWideCamera(), wideLook = new Vector3(-765f, 200f, -300f);
            Vector3 underEye = GooStanding(-680f, -328f), underLook = new Vector3(-727f, 190f, -328f);
            Vector3 plantEye = new Vector3(-700f, 120f, -200f), plantLook = new Vector3(-770f, 150f, -300f);
            Vector3 gateEye = GooGateCamera(), gateLook = new Vector3(-765f, 175f, -300f);

            _gooChimneysBefore = GooChimneyState();
            foreach (var line in _gooChimneysBefore) Info($"DATA goo chimney before: {line}");
            Check("goo plant: the game's six chimneys are there", _gooChimneysBefore.Count >= 6, $"{_gooChimneysBefore.Count} objects");
            yield return GooCalmFrom("calm-ground", groundEye, groundLook);
            yield return GooPicture(null, groundEye, groundLook, "goo-before-ground");
            yield return GooCalmFrom("calm-wide", wideEye, wideLook);
            yield return GooCalmFrom("calm-under", underEye, underLook);
            Unpin();
            yield return Wait(1f);

            var steps = new List<GooStep1b>();
            void Shot(double age, string camera, Vector3 eye, Vector3 look, string name) =>
                steps.Add(new GooStep1b { Age = age, Camera = camera, Eye = eye, Look = look, Name = name });
            // Dropped when a wanted one is that near.
            void Fill(double age, string camera, Vector3 eye, Vector3 look, string name)
            {
                if (steps.All(s => s.Do != null || Math.Abs(s.Age - age) >= GooApart)) Shot(age, camera, eye, look, name);
            }
            void At(double age, Action act) => steps.Add(new GooStep1b { Age = age, Do = act });

            // The wanted ones, first.
            Shot(4.5, "ground", groundEye, groundLook, "goo-clog-rest");
            Shot(cough.Time - 0.5, "ground", groundEye, groundLook, "goo-clog-swollen");
            // A picture is taken 3 s after its age here: the camera is put first (PinnedShot). This one is of the blow's
            // first second, with the swollen one's camera just free; the choke itself has no picture on this seed.
            Shot(blow - 2.2, "wide", wideEye, wideLook, "goo-clog-choke");
            // Plan goo 8 section 7: the jets by day and night, and the column with its core at night. The clock is turned
            // early enough for the game's light to follow.
            void Clock(double age, float time) => At(age, () => { if (ModTime.HasCycle) DayNightCycle.Instance.SetTimeOfDay(time); });
            // Taken as the blow's hold ends (4 s): the ropes are whole arcs then.
            Shot(blow + 1.3, "wide", wideEye, wideLook, "goo8-blow-1");
            Clock(blow + 1.6, 270f);
            Shot(blow + 3, "night", wideEye, wideLook, "goo8-blow-night");
            Clock(blow + 3.2, DayTime);
            // Plan goo 8 section 7: the collar and the streaks on a tower that is still swollen.
            Shot(blow + 25, "plant", plantEye, plantLook, "goo8-rim");
            Clock(blow + 33.5, 270f);
            Shot(blow + 35, "night", wideEye, wideLook, "goo8-column-night");
            Clock(blow + 35.2, DayTime);
            Shot(big + 1.2, "gate", gateEye, gateLook, "goo-gate-peak");
            Shot(70, "under", underEye, underLook, "goo-under-1");
            Shot(90, "under", underEye, underLook, "goo-under-2");
            Shot(80, "plant", plantEye, plantLook, "goo-plant-1");
            Shot(110, "plant", plantEye, plantLook, "goo-plant-2");
            Shot(100, "column", wideEye, new Vector3(-765f, 215f, -300f), "goo-column");
            Shot(plan.Begins(GooPhase.Tail) + 5, "after", wideEye, wideLook, "goo8-after-1");
            Shot(135, "after", wideEye, wideLook, "goo-after-2");
            Shot(150, "plant", plantEye, plantLook, "goo-plant-mess");
            Shot(156, "after", groundEye, groundLook, "goo-after-ground");

            // The clog from afar, then from the ground and afar in turn.
            for (int i = 0; i < 4; i++) Fill(10 + 8 * i, "wide", wideEye, wideLook, $"goo-far-{i + 1}");
            for (int i = 0; 42 + 8 * i <= 118; i++)
                if (i % 2 == 0) Fill(42 + 8 * i, "ground", groundEye, groundLook, $"goo-ground-{i / 2 + 1:00}");
                else Fill(42 + 8 * i, "wide", wideEye, wideLook, $"goo-wide-{i / 2 + 1:00}");

            At(20, GooSkinsCheck);
            At(blow - 3, () => Check("goo plant: the alarm still plays 3 s before the blow", GooAlarm.Voices > 0,
                                     $"{GooAlarm.Voices} channels at {GooEvent.Age:F0} s"));
            At(blow + 3, () => Check("goo plant: the alarm has stopped 3 s after the blow", GooAlarm.Voices == 0,
                                     $"{GooAlarm.Voices} channels at {GooEvent.Age:F0} s"));
            At(126, () => Check("goo plant: the skins are gone 6 s into the tail", GooSkins().Count == 0, $"{GooSkins().Count}; {GooClog.Debug()}"));

            _gooSteps = steps.OrderBy(s => s.Age).ToList();
        }

        private IEnumerator GooTimeline()
        {
            foreach (var step in _gooSteps)
            {
                yield return GooUntilAge(step.Age);
                if (!GooEvent.Live) break;
                if (step.Do != null) step.Do();
                else
                {
                    if (GooEvent.Age - step.Age > 0.5) Info($"DATA goo late {step.Name} {GooEvent.Age - step.Age:F1}");
                    yield return GooPicture(step.Camera, step.Eye, step.Look, step.Name);
                    if (GooEvent.Live && (step.Name.StartsWith("goo8-blow") || step.Name == "goo-clog-choke"))
                        Info($"DATA goo ropes at {step.Name}: blow + {GooEvent.Age - GooEvent.Plan.Bursts[0].Time:F1} s, {GooErupt.Ropes()}");
                }
            }
            _gooSpan = null;
            Info($"DATA goo {GooErupt.Debug()}");
            Check("goo plant: the jets were laid out for the blow and again as bursts passed", GooErupt.JetFills >= 3, $"{GooErupt.JetFills} times");

            Info($"DATA goo {GooRuns.Debug()}");
            Check("goo plant: both towers have their collar and streaks, and they dripped", GooRuns.Made == 2 && GooRuns.Drips > 0,
                  GooRuns.Debug());

            double tail = GooEvent.Live ? GooEvent.Plan.Begins(GooPhase.Tail) : 0;
            yield return GooUntil(() => !GooEvent.Live || GooErupt.Alive == 0 || GooEvent.Age >= tail + 70, 80f);
            Check("goo plant: nothing of the eruption alive within 70 s of the tail", GooEvent.Live && GooErupt.Alive == 0,
                  $"{GooErupt.Alive} bits at age {GooEvent.Age:F0}");
            yield return GooUntil(() => !GooEvent.Live || !GooEvent.Sputtering, 30f);

            // Measured over the leak. Times over a limit are a finding to report: the plan's numbers stay.
            GooErupted(out double sum, out int frames);
            double sputter = _gooTailFrames > _gooSputterFrames ? (_gooTailSum - _gooSputterSum) / (_gooTailFrames - _gooSputterFrames) : 0;
            float skinMean = _gooSkinMs.DefaultIfEmpty().Average(), skinWorst = _gooSkinMs.DefaultIfEmpty().Max();
            Info($"DATA goo volcano: seed {GooEvent.Plan?.Seed}, skins {GooClog.Made}, bits most {GooErupt.Most}, drawn most {GooErupt.MostDrawn}, " +
                 $"eruption {sputter:F2} ms mean over the sputter ({(frames > 0 ? sum / frames : 0):F2} over the leak), {GooErupt.MsWorst:F2} worst, " +
                 $"skins {skinMean:F3} ms mean, {skinWorst:F3} worst, governor lowest {GooErupt.Governor:F2}, jolts {GooErupt.Jolted}");
            Info($"DATA goo cues: clog rise {GooSounds.Cued[0]}, strain {GooSounds.Cued[1]}, cough {GooSounds.Cued[2]}, blow {GooSounds.Cued[3]}, " +
                 $"burst {GooSounds.Cued[4]}, rumble {GooSounds.Cued[5]}");
            Info($"DATA goo frame spans (ms): {string.Join("; ", new[] { "calm-ground", "calm-wide", "calm-under", "clogged", "blow", "ground", "wide", "gate", "under", "plant", "column", "after" }.Select(GooFrames))}");
            Check("goo plant: 1200 bits at once, times the governor's lowest", GooErupt.Most >= 1200 * GooErupt.Governor,
                  $"{GooErupt.Most}, governor {GooErupt.Governor:F2}");
            var away = _gooEruptFrames.Where(f => _gooShots.All(s => f.At < s.From - 0.5f || f.At > s.To + 0.5f))
                .OrderByDescending(f => f.Ms).ToList();
            var worst = away.FirstOrDefault();
            Check("goo plant: the eruption under 1.5 ms mean over the sputter, 4 ms worst away from pictures",
                  sputter > 0 && sputter < 1.5 && away.Count > 0 && worst.Ms < 4,
                  $"{sputter:F2} mean; {worst.Ms:F2} worst at age {worst.Age:F1} of {away.Count} frames ({GooErupt.MsWorst:F2} with the pictures'; " +
                  $"{away.Where(f => f.Age > 1).Select(f => f.Ms).DefaultIfEmpty().Max():F2} after the first second, when the puffs are made)");
            Check("goo plant: the skins under 0.4 ms", _gooSkinMs.Count > 0 && skinMean < 0.4f, $"{skinMean:F3} ms mean");
            bool measured = _gooFrames.TryGetValue("under", out var under) & _gooFrames.TryGetValue("calm-under", out var calm);
            Check("goo plant: under the towers at most 3 ms a frame over calm", measured && under.Average() - calm.Average() <= 3f,
                  $"{GooFrames("under")}; {GooFrames("calm-under")}");
        }

        // After the plant leak is stopped and its view has ended, seen from the same place as before it.
        private IEnumerator GooAsBefore()
        {
            Unpin();
            GooPlace(GooGate + Vector3.up * 1.5f, 0f);
            // The sink and the pop count game seconds.
            yield return GooUntil(() => !GooView.Standing, 15f);
            yield return Wait(1f);
            var left = Object.FindObjectsOfType<GameObject>().Where(o => o.name.StartsWith("Disasters goo")).Select(o => o.name).ToList();
            Check("goo plant: nothing of ours left", left.Count == 0, $"{left.Count}: {string.Join(", ", left.Distinct().Take(6))}");
            var now = GooChimneyState();
            var changed = now.Except(_gooChimneysBefore).ToList();
            Check("goo plant: the game's chimneys are as before", now.SequenceEqual(_gooChimneysBefore),
                  $"{now.Count} now; {string.Join(" | ", changed)}");
        }
    }
}
#endif
