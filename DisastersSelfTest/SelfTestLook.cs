// Slices 1c-2 and 2 in the game. Mode = look: B53 (props), B11 to B13 (cloud, puffs, missing pieces) and the picture strips.
// Mode = cost: B54, three tornados and two cameras with the props on and off (meant for the GTX 1050).
// A run of everything calls Look(false), then Look(true); each cleans up after itself.
// B49 to B52 and the pure halves of B11 and B12 are DisastersTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const uint LookSeed = 4321;
        private Vector3 _stage, _view;
        private bool _lookPinned;

        // Leaves the world as it found it, so other sections can run after this one in the same launch.
        private void RestoreLook()
        {
            FlyingProps.Off = false;
            Scenery.Fault = null;
            LookAssets.Refused.Clear();
            TornadoModel.Missing.Clear();
            RestoreFrameRate();
            // The storm strips' weather, if they stopped half way.
            _skyBack?.Invoke();
            _skyBack = null;
            if (!_lookPinned) return;
            Engine.End();
            UnhookLog();
            Unpin();
            RestoreClock();
            _lookPinned = false;
        }

        // A tornado that stays on one spot, so a strip is taken with one fixed eye.
        private TornadoPlan Standing(TornadoKind kind, double height, uint seed = LookSeed)
        {
            var spot = new Point2(_stage.x, _stage.z);
            var made = TornadoPlan.Natural(seed, kind, spot, Ground.Terrain, height);
            var values = made.Values();
            values.Speed = 1;
            return TornadoPlan.FromValues(values, new[] { spot, new Point2(spot.X + 0.001, spot.Z) });
        }

        private IEnumerator Eye(float distance, float height)
        {
            yield return Pin(Lifted(_stage - _view * distance + Vector3.up * 10f), _stage + Vector3.up * (0.5f * height));
        }

        // The tornado at one age, started fresh a moment before so the picture is of that age.
        private IEnumerator Frame(string name, TornadoPlan plan, double age)
        {
            Engine.End();
            yield return Frames(2);
            Engine.Start(plan, age - 0.5);
            yield return Wait(0.5f);
            var live = Engine.Vortexes.FirstOrDefault();
            if (live?.View != null)
            {
                var scenery = live.View.Scenery;
                var funnel = live.View.Model.Root.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Tornado");
                int cloud = scenery.Cloud?.Puffs.System.particleCount ?? 0;
                int dust = scenery.Ring?.Dust.System.particleCount ?? 0, debris = scenery.Ring?.Debris.System.particleCount ?? 0;
                Info($"DATA look {name} age={live.Vortex.Age:F1} phase={live.Vortex.Life.Phase} cloudPuffs={cloud} dust={dust} debris={debris} " +
                     $"props={scenery.Props.Shown}/{scenery.Props.Count} funnel={(funnel && funnel.enabled)}");
                if (funnel && funnel.enabled && live.Vortex.Life.Cloud >= 0.8)
                    Check($"B11 {name}: a cloud over the funnel", cloud > 0, $"{cloud} puffs");
                Check($"B12 {name}: under {(plan.Kind == TornadoKind.Super ? 460 : 250)} puffs",
                    cloud + dust + debris <= (plan.Kind == TornadoKind.Super ? 460 : 250), $"{cloud + dust + debris}");
                if (scenery.Cloud != null)
                    Check($"B11 {name}: the particle system holds what was placed", cloud == scenery.Cloud.Puffs.Shown,
                        $"{cloud} of {scenery.Cloud.Puffs.Shown}");
            }
            yield return Shot(name);
        }

        private IEnumerator Strips(string prefix, TornadoKind kind, double height, float distance, bool dissipation)
        {
            yield return Eye(distance, (float)height);
            var plan = Standing(kind, height);
            var x = new[] { 0.1, 0.3, 0.4, 0.55, 0.7, 0.85, 1.0 };
            for (int i = 0; i < x.Length; i++)
                yield return Frame($"{prefix}-build-{i}", Standing(kind, height), Math.Min(-0.05, -plan.Buildup * (1 - x[i])));
            yield return Frame($"{prefix}-build-{x.Length}", Standing(kind, height), 0.5 * plan.Growth);
            if (!dissipation) yield break;
            var z = new[] { 0, 0.2, 0.4, 0.55, 0.65, 0.75, 0.9, 1.0 };
            for (int i = 0; i < z.Length; i++)
                yield return Frame($"{prefix}-gone-{i}", Standing(kind, height),
                    Math.Min(plan.Life - 0.1, plan.Life - plan.Dissipation + z[i] * plan.Dissipation));
        }

        private IEnumerator Look(bool cost)
        {
            var file = Settings.File;
            bool wasActive = Settings.Active.Value;
            Check("B0 the world is the island", ModWorld.Kind == WorldKind.Island, ModWorld.Kind.ToString());
            Settings.Active.Value = true;
            var ready = new Outcome();
            yield return Until(() => Settings.ActiveHere && TornadoModel.Prefab && LookAssets.Done, 600f, ready);
            Check("B0 active, the model and the looks loaded", ready.Ok, $"activeHere={Settings.ActiveHere} done={LookAssets.Done}");
            if (!ready.Ok)
            {
                Settings.Active.Value = wasActive;
                yield break;
            }
            _lookPinned = true;
            HookLog(null);
            var player = Character().GetPlayerPosition();
            _view = Flat(ClearYaw(player, 100f));
            _stage = player + _view * 100f;
            if (Ground.Terrain(_stage.x, _stage.z, out var h)) _stage.y = Mathf.Max((float)h, 6.5f);
            yield return SetTimeAndWait(DayTime);

            if (cost) yield return Guard("B54 cost", Cost(), 300f);
            else
            {
                yield return Guard("B53 props", Props(), 180f);
                yield return Guard("B13 missing pieces", Fallbacks(), 240f);
                yield return Guard("strip day", Strips("day", TornadoKind.Normal, 45, 100f, true), 300f);
                yield return Guard("strip super", Strips("super", TornadoKind.Super, 160, 230f, true), 300f);
                yield return SetTimeAndWait(NightTime);
                yield return Guard("strip night", Strips("night", TornadoKind.Normal, 45, 100f, false), 200f);
                yield return SetTimeAndWait(DayTime);
                yield return Guard("strip props", PropPictures(), 200f);
                yield return Guard("dust close up", DustClose(), 150f);
                yield return Guard("B12 the end", AfterStop(), 60f);
                yield return Guard("strips in a storm", StormStrips(), 500f);
            }
            // Also after a section that failed half way.
            CheckShaders(cost ? "J1 cost:" : "J1 look:");
            Check("B13 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            RestoreLook();
            if (cost) yield return DropJoinedPlayers();
            Settings.Active.Value = wasActive;
        }

        // As the owner will see it: every tornado brings a storm. The mod's own storm stays off here.
        private IEnumerator StormStrips()
        {
            var w = ReadWeathers();
            Check("B11 a storm weather for the strips", w != null);
            if (w == null) yield break;
            w.Set(w.Storm);
            yield return Wait(10f);
            yield return SetTimeAndWait(DayTime);
            yield return Guard("strip storm day", Strips("stormday", TornadoKind.Normal, 45, 100f, true), 220f);
            yield return SetTimeAndWait(NightTime);
            yield return Guard("strip storm night", Strips("stormnight", TornadoKind.Normal, 45, 100f, true), 220f);
            yield return SetTimeAndWait(DayTime);
            _skyBack?.Invoke();
            _skyBack = null;
        }

        private IEnumerator Props()
        {
            int loaded = LookAssets.LoadedProps().Count(x => x);
            Check("B53 at least 12 of the 15 kinds loaded", loaded >= 12, $"{loaded}");
            Check("B53 the cloud and dust materials loaded", LookAssets.Cloud != null && LookAssets.Puff != null,
                $"cloud={LookAssets.Cloud?.Material.name} puff={LookAssets.Puff?.Material.name}");
            yield return Eye(60f, 45f);
            var plan = Standing(TornadoKind.Normal, 45);
            Engine.End();
            yield return Frames(2);
            int before = Object.FindObjectsOfType<Rigidbody>().Length;
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Frames(3);
            int after = Object.FindObjectsOfType<Rigidbody>().Length;
            var live = Engine.Vortexes[0];
            var holder = live.View.Model.Holder;
            var mine = holder.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Disasters flying")).ToList();
            var wrong = mine.Count(t => t.GetComponentInChildren<Rigidbody>(true) || t.GetComponentInChildren<Collider>(true)
                                        || t.GetComponentInChildren<MonoBehaviour>(true));
            Check("B53 the props are there", mine.Count == live.View.Scenery.Props.Count && live.View.Scenery.Props.Shown > 0,
                $"{mine.Count} objects, {live.View.Scenery.Props.Shown} shown");
            Check("B53 no body, collider or script under any prop", wrong == 0, $"{wrong} with one");
            Info($"DATA B53 rigidbodies before={before} after={after}");
            Check("B53 as many bodies in the world as before", after == before, $"{before} then {after}");
        }

        private IEnumerator Fallback(string what, TornadoKind kind, Action on)
        {
            Engine.End();
            yield return Frames(2);
            TornadoModel.Missing.Clear();
            LookAssets.Refused.Clear();
            Scenery.Fault = null;
            on();
            var plan = Standing(kind, kind == TornadoKind.Super ? 160 : 45);
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Wait(1.5f);
            Check($"B13 {what}: the tornado goes on", Engine.Vortexes.Count == 1 && Engine.Vortexes[0].View != null,
                $"{Engine.Vortexes.Count} running");
        }

        private IEnumerator Fallbacks()
        {
            yield return Eye(100f, 45f);
            foreach (var part in new[] { "Tornado", "Tornado Rings", "Cow" })
                yield return Fallback("no part " + part, TornadoKind.Normal, () => TornadoModel.Missing.Add(part));
            foreach (var property in new[] { "_Wobblepower", "_Colour", "_Cutoff" })
                yield return Fallback("no " + property, TornadoKind.Normal, () => TornadoModel.Missing.Add(property));
            foreach (var piece in new[] { "cloud", "puff", "props" })
                yield return Fallback("no " + piece, TornadoKind.Normal, () => LookAssets.Refused.Add(piece));
            yield return Fallback("no puff material at all", TornadoKind.Normal, () =>
            {
                LookAssets.Refused.Add("cloud");
                LookAssets.Refused.Add("puff");
            });
            foreach (var piece in new[] { "props", "cloud", "dust", "flash" })
                yield return Fallback("a fault in the " + piece, piece == "flash" ? TornadoKind.Super : TornadoKind.Normal,
                    () => Scenery.Fault = piece);
            TornadoModel.Missing.Clear();
            LookAssets.Refused.Clear();
            Scenery.Fault = null;
        }

        private IEnumerator PropPictures()
        {
            yield return Eye(60f, 45f);
            var plan = Standing(TornadoKind.Normal, 45);
            Engine.End();
            yield return Frames(2);
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Wait(1f);
            for (int i = 0; i < 8; i++)
            {
                Info($"DATA look props-{i} age={Engine.Vortexes[0].Vortex.Age:F1} shown={Engine.Vortexes[0].View.Scenery.Props.Shown}");
                yield return Shot("props-" + i);
                yield return Wait(0.5f);
            }
            yield return Eye(100f, 45f);
            yield return Shot("props-100");
            // Up close by day, where the funnel filled half the screen with one flat shape.
            yield return Eye(18f, 45f);
            yield return Wait(0.5f);
            yield return Shot("close-15");
            yield return Eye(150f, 160f);
            var super = Standing(TornadoKind.Super, 160);
            yield return Frame("props-super-150", super, super.PlannedArrival + 8);
        }

        private int? _vsync;
        private int _cap;

        private void RestoreFrameRate()
        {
            if (!_vsync.HasValue) return;
            QualitySettings.vSyncCount = _vsync.Value;
            Application.targetFrameRate = _cap;
            _vsync = null;
        }

        // The dust beside the camera: a picture, and frame time with it drawn and not, with vsync off. Logged, not judged.
        private IEnumerator DustClose()
        {
            var at = Lifted(_stage - _view * 18f + Vector3.up * 4f);
            yield return Pin(at, _stage + Vector3.up * 4f);
            var plan = Standing(TornadoKind.Normal, 45);
            Engine.End();
            yield return Frames(2);
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Wait(1.5f);
            var ring = Engine.Vortexes.FirstOrDefault()?.View?.Scenery.Ring;
            if (ring == null) { Check("B54 there is dust to measure", false); yield break; }
            yield return Shot("dust-close");
            var renderer = ring.Dust.System.GetComponent<ParticleSystemRenderer>();
            _vsync = QualitySettings.vSyncCount;
            _cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var on = new List<float>();
            var off = new List<float>();
            // Twice each, alternating, so a drift of the machine shows up.
            for (int pass = 0; pass < 2; pass++)
            {
                renderer.enabled = true;
                yield return Median(on, new List<float>());
                renderer.enabled = false;
                yield return Median(off, new List<float>());
            }
            renderer.enabled = true;
            Info($"DATA dust frameOn={string.Join(";", on.Select(v => v.ToString("F2")))} frameOff={string.Join(";", off.Select(v => v.ToString("F2")))} " +
                 $"cost={on.Average() - off.Average():F2} ms puffs={ring.Dust.System.particleCount} eye={at} " +
                 $"({Screen.width}x{Screen.height}, vsync={QualitySettings.vSyncCount}, cap={Application.targetFrameRate})");
            RestoreFrameRate();
        }

        private IEnumerator AfterStop()
        {
            var plan = Standing(TornadoKind.Normal, 45);
            Engine.End();
            yield return Frames(2);
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Wait(1f);
            Engine.StopAll();
            yield return Wait(5.5f);
            bool left = Object.FindObjectsOfType<ParticleSystem>().Any(p => p.name.StartsWith("Disasters "));
            Check("B12 no puffs 5 s after Stop all", Engine.Vortexes.Count == 0 && !left && !Holders(), $"{Engine.Vortexes.Count} running");
        }

        // ------------------------------------------------------------------ B54

        private IEnumerator Median(List<float> into, List<float> ours)
        {
            yield return Wait(2f);
            var frames = new List<float>();
            for (int i = 0; i < 400; i++)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
                ours.Add((float)FlyingProps.LastMilliseconds);
            }
            frames.Sort();
            into.Add(frames[frames.Count / 2]);
        }

        private IEnumerator Cost()
        {
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            if (join.Ok) yield return WaitFor(() => ModCameras.All.Count == 2, 10f);
            Check("B54 two cameras", join.Ok && ModCameras.All.Count == 2, join.Detail ?? $"{ModCameras.All.Count}");
            yield return Eye(100f, 70f);
            Engine.End();
            yield return Frames(2);
            var right = Vector3.Cross(Vector3.up, _view);
            var home = _stage;
            // For the record: the same view with no tornado and with one.
            var zero = new List<float>();
            var one = new List<float>();
            yield return Median(zero, new List<float>());
            var single = Standing(TornadoKind.Normal, 70, LookSeed);
            Engine.Start(single, single.PlannedArrival + 5);
            yield return Median(one, new List<float>());
            Info($"DATA B54 frameNone={zero[0]:F2} frameOne={one[0]:F2} ms (two cameras, {Screen.width}x{Screen.height}, vsync={QualitySettings.vSyncCount}, cap={Application.targetFrameRate})");
            Engine.End();
            yield return Frames(2);
            for (int i = -1; i <= 1; i++)
            {
                _stage = home + right * (40f * i);
                var plan = Standing(TornadoKind.Normal, 70, LookSeed + (uint)(i + 1));
                Engine.Start(plan, plan.PlannedArrival + 5);
            }
            _stage = home;
            Check("B54 three tornados", Engine.Vortexes.Count == 3, $"{Engine.Vortexes.Count}");
            var on = new List<float>();
            var off = new List<float>();
            var ours = new List<float>();
            var none = new List<float>();
            // Twice each, alternating, so a drift of the machine shows up.
            for (int pass = 0; pass < 2; pass++)
            {
                FlyingProps.Off = false;
                yield return Median(on, ours);
                FlyingProps.Off = true;
                yield return Median(off, none);
            }
            FlyingProps.Off = false;
            ours.Sort();
            float apply = ours.Count > 0 ? ours[ours.Count / 2] : -1f;
            Info($"DATA B54 frameOn={string.Join(",", on)} frameOff={string.Join(",", off)} applyMedian={apply:F3}ms");
            Check("B54 the props cost at most 0.5 ms a frame", on.Average() - off.Average() <= 0.5f, $"{on.Average() - off.Average():F2} ms");
            Check("B54 placing them takes under 0.2 ms", apply >= 0 && apply < 0.2f, $"{apply:F3} ms");
        }
    }
}
