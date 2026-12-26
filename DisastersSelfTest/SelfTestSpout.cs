// The water at a tornado's foot in the game (Mode = spout): pictures of a 78 m tornado at sea from 60 and 150 m with the
// spray off and on, of a supertornado from 200 m and of one at night; one crossing the beach, at three moments; one over a
// flooded street. "DATA spout" lines carry the frame, sea and spray times. Not judged here: look at the pictures.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Weather;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;
using V3 = Disasters.V3;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly Vector3[] SpoutBeaches = { new Vector3(1340f, 0f, 545f), new Vector3(160f, 0f, -745f) };

        // Close: only the normal tornado at sea from 60 m with its spray.
        private IEnumerator SpoutSection(bool close = false)
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok && looks.Ok && LookAssets.Dust != null ? ReadWeathers() : null;
            Check("spout the weathers and the soft dust are there", w != null);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            double waveNow = Disasters.Weather.Tuning.WaveNow, setting = Disasters.Tuning.Spout;
            HookLog(null);
            Watch();
            try
            {
                w.Set(w.Storm);
                yield return SetTimeAndWait(DayTime);
                Disasters.Weather.Tuning.WaveNow = 2;
                yield return Wait(25f);

                Vector3 beach = default, sea = default;
                foreach (var at in SpoutBeaches)
                {
                    yield return Teleport(at);
                    yield return Wait(3f);
                    if (!SpoutSea(at, out sea)) continue;
                    beach = OnGround(at);
                    break;
                }
                if (beach == default) { Skip("spout at sea", "no deep water by either beach"); }
                else
                {
                    yield return Teleport(beach);
                    _view = Vector3.ProjectOnPlane(sea - beach, Vector3.up).normalized;
                    _stage = sea;
                    if (close) yield return SpoutAt("spout-sea-78m-at60-spout1", 78, 60f, 1);
                    else foreach (var (height, distance) in new[] { (78.0, 60f), (78.0, 150f), (440.0, 200f) })
                    {
                        foreach (double spout in height > 200 ? new[] { 1.0 } : new[] { 0.0, 1.0 })
                            yield return SpoutAt($"spout-sea-{height:F0}m-at{distance:F0}-spout{spout:F0}", height, distance, spout);
                    }
                    if (!close)
                    {
                        yield return SetTimeAndWait(NightTime);
                        yield return Wait(5f);
                        yield return SpoutAt("spout-sea-night", 78, 80f, 1);
                        yield return SetTimeAndWait(DayTime);
                        yield return SpoutCrossing(beach, sea);
                    }
                }
                if (!close) yield return SpoutStreet();
                Check("spout no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Disasters.Weather.Tuning.WaveNow = waveNow;
                Disasters.Tuning.Spout = setting;
                if (Wet.HighWater.On) Wet.HighWater.End(true);
                _seeBefore?.Dispose();
                _seeAfter?.Dispose();
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                RestoreFrameRate();
                Engine.End();
                Teleport(Character(), home);
            }
        }

        // Water over 3 m deep all round a foot, this far out from a beach.
        private static bool SpoutSea(Vector3 beach, out Vector3 sea)
        {
            for (float r = 80f; r <= 260f; r += 20f)
                for (int a = 0; a < 360; a += 30)
                {
                    sea = beach + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                    sea.y = (float)ModSea.Level;
                    var at = sea;
                    if (new[] { Vector3.zero, Vector3.left, Vector3.right, Vector3.forward, Vector3.back }
                        .All(way => ModSea.Depth(at.x + 25 * way.x, at.z + 25 * way.z) > 3)) return true;
                }
            sea = default;
            return false;
        }

        private IEnumerator SpoutAt(string name, double height, float distance, double spout)
        {
            Engine.End();
            yield return Frames(2);
            Disasters.Tuning.Spout = spout;
            var eye = _stage - _view * distance;
            eye.y = (float)ModSea.Level + (distance > 100f ? 12f : 6f);
            yield return Pin(eye, _stage + Vector3.up * 8f);
            var plan = Standing(height > 200 ? TornadoKind.Super : TornadoKind.Normal, height);
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Wait(5f);
            if (Engine.Vortexes.Count == 0) { Check($"{name}: the tornado is there", false, Engine.Debug().FirstOrDefault()); yield break; }
            if (spout > 0)
                Check($"{name}: water is torn up, within its limits", Spout.Shown > 20 && Spout.Shown <= SpoutField.Most && Spout.Cover < 1.5 * SpoutField.CoverCap,
                      $"{Spout.Shown} puffs, {Spout.Cover:F2} pictures, wet {Spout.Wet(Engine.Vortexes[0].Vortex.Entry.Id):F2}, waves {Sea.Waves}");
            else
                Check($"{name}: none at spout 0", Spout.Shown == 0, $"{Spout.Shown} puffs");
            yield return PinnedShot(name);
            yield return SpoutTimes(name);
        }

        // Frame times and the sea's and the spray's own, over five seconds. Logged, not judged.
        private IEnumerator SpoutTimes(string name)
        {
            Spout.ResetTimes();
            SeaCost.Reset();
            WaveView.ResetTimes();
            var times = new List<float>();
            float until = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                times.Add(Time.unscaledDeltaTime * 1000f);
            }
            times.Sort();
            Info($"DATA spout {name}: frame median {times[times.Count / 2]:F2} ms, p95 {times[(int)(0.95 * (times.Count - 1))]:F2}, worker fill {WaveView.MeanJobMs:F2} ms, " +
                 $"spray {(Spout.Frames == 0 ? 0 : Spout.Ms / Spout.Frames):F3} ms a frame, {Spout.Shown} puffs; {SeaCost.Line()}");
        }

        // From the sea onto the land behind the beach: on water, half over it, and gone from it.
        private IEnumerator SpoutCrossing(Vector3 beach, Vector3 sea)
        {
            Engine.End();
            yield return Frames(2);
            Disasters.Tuning.Spout = 1;
            var inland = beach + Vector3.ProjectOnPlane(beach - sea, Vector3.up).normalized * 120f;
            var eye = beach + Quaternion.Euler(0, 90, 0) * Vector3.ProjectOnPlane(beach - sea, Vector3.up).normalized * 90f;
            eye.y = (float)ModSea.Level + 20f;
            yield return Pin(eye, beach + Vector3.up * 8f);
            var from = new Point2(sea.x, sea.z);
            var values = TornadoPlan.Natural(LookSeed, TornadoKind.Normal, from, Ground.Terrain, 78).Values();
            values.Speed = 4;
            // It starts this far along its path, so the path begins that far out to sea and the tornado begins at the sea point.
            double age = values.Arrival + 5;
            var seaward = Vector3.ProjectOnPlane(sea - inland, Vector3.up).normalized * (float)(age * values.Speed);
            var lead = new Point2(sea.x + seaward.x, sea.z + seaward.z);
            var plan = TornadoPlan.FromValues(values, new[] { lead, new Point2(inland.x, inland.z) });
            Engine.Start(plan, age);
            yield return Wait(2f);
            if (Engine.Vortexes.Count == 0) { Check("spout crossing: the tornado is there", false); yield break; }
            int id = Engine.Vortexes[0].Vortex.Entry.Id;
            var moments = new (string Name, Func<double, bool> Now)[] { ("sea", x => x > 0.9), ("coast", x => x < 0.7 && x > 0.1), ("land", x => x < 0.01) };
            foreach (var moment in moments)
            {
                var found = new Outcome();
                yield return Until(() => moment.Now(Spout.Wet(id)), 60f, found);
                Check($"spout crossing: a moment on the {moment.Name}", found.Ok, $"wet {Spout.Wet(id):F2}");
                if (found.Ok) yield return PinnedShot("spout-crossing-" + moment.Name);
            }
            yield return Wait(3f);
            if (Spout.Wet(id) < 0.01) Check("spout crossing: nothing left over land", Spout.Shown == 0, $"{Spout.Shown} puffs");
            else Skip("spout crossing: nothing left over land", $"still wet {Spout.Wet(id):F2}");
            Engine.StopAll();
            yield return Wait(4f);
            Engine.End();
        }

        // 2.5 m of water over a city street.
        private IEnumerator SpoutStreet()
        {
            Engine.End();
            Disasters.Tuning.Spout = 1;
            yield return Teleport(F23Street);
            yield return Wait(5f);
            if (!Ground.Terrain(F23Street.x, F23Street.z, out var ground)) { Skip("spout street", "no terrain loaded"); yield break; }
            yield return new WaitForFixedUpdate();
            if (!Wet.HighWater.Begin(at => ModSea.Depth(at.x, at.z) > 0.05, out var why)) { Check("spout street: the water rises", false, why); yield break; }
            yield return new WaitForFixedUpdate();
            // The road lies over the terrain.
            Wet.HighWater.Level(ground + 1.3 + 2.5);
            yield return Wait(8f);
            _stage = new Vector3(F23Street.x, (float)ModSea.Level, F23Street.z);
            _view = Vector3.ProjectOnPlane(new Vector3(20f, 0f, 8f), Vector3.up).normalized;
            yield return Pin(_stage - _view * 45f + Vector3.up * 14f, _stage + Vector3.up * 5f);
            var plan = Standing(TornadoKind.Normal, 78);
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Wait(5f);
            Check("spout street: water is torn up over the flooded street", Spout.Shown > 20, $"{Spout.Shown} puffs, level {ModSea.Level:F1}, ground {ground:F1}");
            yield return Shot("spout-street");
            Engine.End();
            Check("spout street: nothing left after the end", Spout.Shown == 0 && Spout.Field == null, $"{Spout.Shown} puffs");
            Wet.HighWater.End(true);
            Unpin();
        }
    }
}
