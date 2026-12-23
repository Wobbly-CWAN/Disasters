// The dust along the ground in the game (Mode = dust): B235 it is there, within its limits, in the colour of the ground, and
// the air keeps the weather's colour; pictures of a 78 m tornado at 30, 80 and 150 m and a 440 m one at 150 and 300 m, by day
// and at night in the storm, on grass, on a road and at the shore; B236 what it costs. Not judged here: look at the pictures.
using HarmonyLib;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private IEnumerator DustSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            Check("B235 the soft dust can be made", looks.Ok && LookAssets.Dust != null);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("B235 the weathers can be read", w != null);
            if (w == null || LookAssets.Dust == null) yield break;
            var home = Character().GetPlayerPosition();
            HookLog(null);
            Watch();
            try
            {
                yield return Teleport(City);
                var centre = Character().GetPlayerPosition();
                Vector3? grass = null, road = null, shore = null;
                // The paint of one terrain tile a second is read, so the first look at a tile can say plain.
                for (int pass = 0; pass < 6 && (grass == null || road == null); pass++)
                {
                    for (float r = 20f; r <= 260f; r += 20f)
                        for (int a = 0; a < 360; a += 20)
                        {
                            var at = centre + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                            if (!Ground.Terrain(at.x, at.z, out var h) || !Ground.Surface(at.x, at.z, h + 2, out var y, out var ground)) continue;
                            at.y = (float)y;
                            if (ground == DustGround.Road && road == null) road = at;
                            // Snow lies on the grass at Christmas.
                            if ((ground == DustGround.Grass || ground == DustGround.Snow) && grass == null) grass = at;
                        }
                    yield return Wait(1.2f);
                }
                for (float r = 100f; r <= 900f && shore == null; r += 20f)
                    for (int a = 0; a < 360 && shore == null; a += 30)
                    {
                        var at = centre + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                        if (Ground.Terrain(at.x, at.z, out var h) && h < PathBuilder.SeaLevel) shore = OnGround(at);
                    }
                Info($"DATA B235 grass={grass} road={road} shore={shore}");
                foreach (bool night in new[] { false, true })
                {
                    w.Set(w.Storm);
                    yield return SetTimeAndWait(night ? NightTime : DayTime);
                    yield return Wait(8f);
                    string time = night ? "night" : "day";
                    if (grass.HasValue) yield return DustPictures(time + "-grass", grass.Value, true);
                    else Skip("B235 grass", "no grass near the city");
                    if (road.HasValue) yield return DustPictures(time + "-road", road.Value, false);
                    else Skip("B235 road", "no road near the city");
                    if (shore.HasValue) yield return DustPictures(time + "-shore", shore.Value, false);
                    else Skip("B235 shore", "no shore near the city");
                }
                yield return SetTimeAndWait(DayTime);
                yield return DustCost(road ?? centre);
                Check("B235 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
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

        // From a player's own height, with the player there: the fog goes by where they are.
        private IEnumerator DustEyeAt(Vector3 stage, float distance)
        {
            var from = OnGround(stage - _view * distance);
            Teleport(Character(), from);
            yield return Wait(2f);
            yield return Pin(from + Vector3.up * 3.2f, stage + Vector3.up * 6f);
        }

        private IEnumerator DustPictures(string name, Vector3 stage, bool all)
        {
            yield return Teleport(stage);
            _view = Flat(ClearYaw(stage, 150f));
            _stage = OnGround(stage);
            var shots = new List<(double Height, float Distance)> { (78, 80f) };
            if (all) shots = new List<(double, float)> { (78, 30f), (78, 80f), (78, 150f), (440, 150f), (440, 300f) };
            foreach (var (height, distance) in shots)
            {
                Engine.End();
                yield return Frames(2);
                yield return DustEyeAt(_stage, distance);
                var plan = Standing(height > 200 ? TornadoKind.Super : TornadoKind.Normal, height);
                Engine.Start(plan, plan.PlannedArrival + 5);
                yield return Wait(3f);
                // In a gust, and once in the lull after it.
                yield return WaitFor(() => Engine.Vortexes.Any(v => v.Vortex.Gusts.Level(v.Vortex.Age) > 0.4), 15f);
                yield return Wait(0.7f);
                _seen.TryGetValue(0, out var s);
                string at = $"dust-{name}-{height:F0}m-at{distance:F0}";
                Info($"DATA {at} puffs={GroundDust.Shown} cover={GroundDust.Cover:F2} fog end {s.GameEnd:F0}->{s.End:F0}");
                Check($"B235 {at}: there is dust, within its limits", GroundDust.Shown > 20 && GroundDust.Shown <= DustField.Most && GroundDust.Cover < 1.5 * DustField.CoverCap,
                      $"{GroundDust.Shown} puffs, {GroundDust.Cover:F2} pictures");
                Check($"B235 {at}: the air keeps the weather's colour", Apart(s.Colour, s.GameColour) < 0.005f && s.End >= s.GameEnd, $"{s.GameColour} and {s.Colour}");
                yield return Shot(at);
                if (distance != 80f) continue;
                yield return Wait(0.4f);
                yield return Shot(at + "-later");
            }
            Engine.End();
        }

        private static int _groundLooks;
        private static void CountGroundLook() => _groundLooks++;

        // Frame time with it drawn and not, in the thick of it, vsync off. Logged, not judged.
        private IEnumerator DustCost(Vector3 stage)
        {
            _stage = OnGround(stage);
            Engine.End();
            yield return Frames(2);
            yield return DustEyeAt(_stage, 30f);
            var plan = Standing(TornadoKind.Normal, 78);
            Engine.Start(plan, plan.PlannedArrival + 5);
            yield return Wait(4f);
            // How often the dust looks at the ground, counted over five seconds.
            _groundLooks = 0;
            var counter = new Harmony("cwan.disasters.selftest.dustrays");
            counter.Patch(AccessTools.Method(typeof(Ground), nameof(Ground.Surface)), postfix: new HarmonyMethod(typeof(SelfTest), nameof(CountGroundLook)));
            float from = Time.realtimeSinceStartup;
            yield return Wait(5f);
            Info($"DATA B236 ground looks {_groundLooks / (Time.realtimeSinceStartup - from):F0} a second, {GroundDust.Shown} puffs");
            counter.UnpatchSelf();
            var renderer = GroundDust.System ? GroundDust.System.GetComponent<ParticleSystemRenderer>() : null;
            if (!renderer) { Check("B236 there is dust to measure", false); yield break; }
            _vsync = QualitySettings.vSyncCount;
            _cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            List<float> on = new List<float>(), off = new List<float>();
            for (int pass = 0; pass < 2; pass++)
            {
                renderer.enabled = true;
                yield return Median(on, new List<float>());
                renderer.enabled = false;
                yield return Median(off, new List<float>());
            }
            renderer.enabled = true;
            Info($"DATA B236 frameOn={string.Join(";", on.Select(v => v.ToString("F2")))} frameOff={string.Join(";", off.Select(v => v.ToString("F2")))} " +
                 $"drawing={on.Average() - off.Average():F2} ms puffs={GroundDust.Shown} cover={GroundDust.Cover:F2} ({Screen.width}x{Screen.height})");
            RestoreFrameRate();
        }
    }
}
