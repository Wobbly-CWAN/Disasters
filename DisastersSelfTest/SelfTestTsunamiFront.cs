// The big breaker's look (Mode = round, part "tsufront", about 4 minutes): a City tsunami from the console with a fixed seed,
// one player on a roof, and from cameras that stand still 8 pictures of each place, 0.4 s apart (the hand-over's 1.5 s). The
// pictures "tsufront-*" are for an Opus to look at. Where two of the places would be wanted at once, a second tsunami is
// summoned for the later one. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Tsunami;
using Disasters.Weather;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using V3 = Disasters.Weather.V3;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const uint TsfSeed = 1;
        private const int TsfPictures = 8;
        // Seconds the camera stands before the first picture.
        private const double TsfSettle = 3;

        private sealed class TsfView
        {
            internal string Name;
            internal Vector3 Eye, Look;
            internal float Apart = 0.4f;
            // The surge's seconds at which the pictures start.
            internal double At;
            internal bool Done;
        }

        private IEnumerator TsunamiFrontSection()
        {
            yield return F5Setup();
            try
            {
                yield return Ready();
                Disasters.Weather.Tuning.WaveNow = 0;
                yield return Until(() => !FloodEvent.Live && !Disasters.Water.HighWater.On && Engine.Vortexes.Count == 0, 90f, new Outcome());
                yield return Teleport(F23Street);
                yield return Wait(8f);
                bool roofed = F4Roof();
                Check("tsufront a roof for the player by the street", roofed);
                if (roofed) yield return Teleport(_f4Roof + Vector3.up * 1f);
                yield return Wait(3f);

                List<TsfView> views = null;
                for (int round = 1; round <= 3 && (views == null || views.Any(v => !v.Done)); round++)
                {
                    var began = new Outcome();
                    yield return TsfSummon(began);
                    if (!began.Ok) break;
                    var surge = Sea.Built;
                    var plan = TsuPlan;
                    if (surge == null || plan == null) { Check("tsufront the surge's maps are there", false, FloodEvent.Debug()); break; }
                    if (views == null)
                    {
                        views = TsfViews(surge, plan);
                        Info($"DATA tsufront seed {TsfSeed}: from {surge.From:F1} deg, runs {surge.Map.Dx:F2},{surge.Map.Dz:F2}, top {surge.Top:F1}, shore {surge.Shore:F0} s, covered {surge.Covered:F0} s, launch {plan.Launch:F0}");
                        foreach (var v in views.OrderBy(v => v.At)) Info($"DATA tsufront {v.Name}: pictures from surge {v.At:F1} s, eye {v.Eye:F0} looks at {v.Look:F0}");
                    }
                    Disasters.Weather.WaveView.ResetTimes();
                    double free = double.MinValue;
                    foreach (var view in views.Where(v => !v.Done).OrderBy(v => v.At).ToList())
                    {
                        // Its camera has to stand before its pictures, and after the last one's.
                        double now = TsfTime();
                        if (view.At - TsfSettle < Math.Max(free, now)) continue;
                        yield return TsfSequence(view, surge);
                        free = view.At + view.Apart * (TsfPictures - 1) + 0.5;
                    }
                    int fills = Disasters.Weather.WaveView.FrontFills;
                    Info($"DATA tsufront round {round}: {fills} strip fills, mean {Disasters.Weather.WaveView.FrontMs / Math.Max(1, fills):F2} ms, most {Disasters.Weather.WaveView.FrontMost:F2}, handing over {Disasters.Weather.WaveView.FrontMeshMs / Math.Max(1, fills):F2} ms; sheet fill mean {Disasters.Weather.WaveView.MeanJobMs:F1} ms");
                    Engine.StopAll();
                    var flat = new Outcome();
                    yield return Until(() => !FloodEvent.Live && !Disasters.Water.HighWater.On && !ModSea.SurgeLive, 150f, flat);
                    Check($"tsufront Stop all ends tsunami {round}", flat.Ok, FloodEvent.Debug());
                    if (!flat.Ok) break;
                    yield return Wait(3f);
                    if (roofed && Character()) yield return Teleport(_f4Roof + Vector3.up * 1f);
                }
                Check("tsufront every sequence was taken", views != null && views.All(v => v.Done),
                      views == null ? "no tsunami" : string.Join(", ", views.Where(v => !v.Done).Select(v => v.Name)));
                Check("tsufront no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Unpin();
                ShowUi(true);
                RestoreFlood5();
            }
        }

        private IEnumerator TsfSummon(Outcome began)
        {
            int before = FloodEvent.Begun;
            var replies = new List<string>();
            ModConsole.Execute(this, Presser, $"tsunami city {TsfSeed}", (text, error) => replies.Add((error ? "ERROR " : "") + text));
            yield return Until(() => FloodEvent.Begun > before && TsuPlan != null, 10f, began);
            Check("tsufront the console's command begins one", began.Ok, string.Join(" | ", replies) + " " + FloodEvent.Debug());
            if (!began.Ok) yield break;
            var maps = new Outcome();
            yield return Until(() => ModSea.SurgeReady && Sea.Surging != null, 30f, maps);
            began.Ok = maps.Ok;
            Check("tsufront the surge is running", maps.Ok, FloodEvent.Debug());
        }

        private static double TsfTime() => Sea.Surging?.At(Sea.PictureTime) ?? double.NaN;

        // Where each place's pictures start: the front so many metres from the camera, against the way it runs.
        private List<TsfView> TsfViews(Surge surge, TsunamiPlan plan)
        {
            var d = new Vector3((float)surge.Map.Dx, 0f, (float)surge.Map.Dz);
            double Comes(Vector3 at, float off) => surge.Arrival(at.x - d.x * off, at.z - d.z * off);
            var beach = new Vector3(60f, 21f, -425f);
            var beachLook = new Vector3(60f, 7f, -585f);
            var plane = new Vector3(120f, 130f, -255f);
            var street = new Vector3(-283.6f, 45f, -212.5f);
            var sand = TsuShore(100f, -900f, 5f);
            var roof = _f4Roof + Vector3.up * 8f;
            double streets = plan.Begins(FloodPhase.Streets) - 1 - plan.Launch;
            return new List<TsfView>
            {
                new TsfView { Name = "beach-far", Eye = beach, Look = beachLook, At = Comes(beach, 500f) },
                new TsfView { Name = "beach-near", Eye = beach, Look = beachLook, At = Comes(beach, 100f) },
                new TsfView { Name = "plane", Eye = plane, Look = new Vector3(60f, 10f, -785f), At = Comes(plane, 400f) },
                new TsfView { Name = "landfall", Eye = new Vector3(250f, 40f, -430f), Look = new Vector3(50f, 10f, -430f), At = Comes(sand, 40f) },
                new TsfView { Name = "street", Eye = street, Look = new Vector3(-263.6f, 40.5f, -204.5f), At = Comes(street, 60f) },
                new TsfView { Name = "handover", Eye = roof, Look = new Vector3(_f4Roof.x, _f4Roof.y - 6f, _f4Roof.z - 90f), At = streets, Apart = 1.5f },
            };
        }

        private IEnumerator TsfSequence(TsfView view, Surge surge)
        {
            yield return Until(() => !(TsfTime() < view.At - TsfSettle), 400f, new Outcome());
            yield return Pin(view.Eye, view.Look);
            yield return Until(() => !(TsfTime() < view.At), 30f, new Outcome());
            float first = Time.time;
            float off = 0f;
            var line = new FrontLine();
            for (int i = 0; i < TsfPictures; i++)
            {
                while (Time.time < first + i * view.Apart) yield return null;
                double at = TsfTime(), nearest = double.NaN;
                if (!double.IsNaN(at))
                {
                    SurgeLine.Trace(surge, at, new V3(view.Eye.x, view.Eye.y, view.Eye.z), line);
                    for (int c = 0; c < line.Count; c++)
                    {
                        double far = Math.Sqrt((line.X[c] - view.Eye.x) * (line.X[c] - view.Eye.x) + (line.Z[c] - view.Eye.z) * (line.Z[c] - view.Eye.z));
                        if (!(far >= nearest)) nearest = far;
                    }
                }
                foreach (var c in ModCameras.All) off = Mathf.Max(off, (c.Camera.transform.position - view.Eye).magnitude);
                Info($"DATA tsufront picture {view.Name} {i + 1}: surge {at:F1} s, age {TsuRun?.Age ?? -1:F1}, level {ModSea.Level:F1}, {Time.time - first:F2} s after the first, "
                     + $"front nearest {nearest:F0} m from the eye, strip of {Disasters.Weather.WaveView.FrontColumns} columns");
                yield return Shot($"tsufront-{view.Name}-{i + 1}");
            }
            Check($"tsufront {view.Name}: the camera stood where it was put", off <= 0.5f, $"{off:F2} m off");
            Unpin();
            yield return Frames(3);
            view.Done = true;
        }
    }
}
