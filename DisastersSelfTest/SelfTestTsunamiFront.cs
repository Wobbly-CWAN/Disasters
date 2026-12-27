// The big breaker's look (Mode = round, part "tsufront", about 4 minutes): a City tsunami from the console with a fixed seed,
// one player on a roof, and from cameras that stand still 8 pictures of each place, 0.4 or 0.5 s apart, and three films:
// the game at a tenth of its speed, a frame every 0.05 s of its time, to be played at 20 a second. The pictures
// "tsufront-*" are for an Opus to look at. Where two of the places would be wanted at once, another tsunami is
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
            // A film runs until the surge's second here, 3 s at least; NaN for pictures.
            internal double End = double.NaN;
            internal bool Film => !double.IsNaN(End);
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
                for (int round = 1; round <= 4 && (views == null || views.Any(v => !v.Done)); round++)
                {
                    var began = new Outcome();
                    yield return TsfSummon(began);
                    if (!began.Ok) break;
                    var surge = Sea.Built;
                    var plan = TsuPlan;
                    if (surge == null || plan == null) { Check("tsufront the surge's maps are there", false, FloodEvent.Debug()); break; }
                    if (views == null)
                    {
                        views = TsfViews(surge);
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
                        free = view.Film ? Math.Max(view.End, view.At + 3) + 0.5 : view.At + view.Apart * (TsfPictures - 1) + 0.5;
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
                Time.timeScale = 1f;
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

        private List<TsfView> TsfViews(Surge surge)
        {
            var d = new Vector3((float)surge.Map.Dx, 0f, (float)surge.Map.Dz);
            double Comes(Vector3 at, float off) => surge.Arrival(at.x - d.x * off, at.z - d.z * off);
            var views = new List<TsfView>();
            var beach = TsfClear("beach", new Vector3(60f, 0f, -425f), 120f, 15f, 12f, 7f, 30f, 100f, -d);
            if (beach is Vector3 sand)
            {
                var look = sand - d * 100f + Vector3.down * 5f;
                views.Add(new TsfView { Name = "beach-near", Eye = sand, Look = look, At = Comes(sand, 110f) });
                views.Add(new TsfView { Name = "film", Eye = sand, Look = look, At = Comes(sand, 160f), End = Comes(sand, 40f) });
                views.Add(new TsfView { Name = "film-plane", Eye = sand + Vector3.up * 65f, Look = sand - d * 180f, At = Comes(sand, 250f), End = Comes(sand, 110f) });
            }
            var street = TsfClear("street", F23Street, 150f, 10f, 5f, 38f, 42f, 60f, -d);
            if (street is Vector3 road)
            {
                var above = road + Vector3.up * 45f;
                var look = road - d * 60f + Vector3.down * 5f;
                views.Add(new TsfView { Name = "street", Eye = road, Look = road - d * 60f, At = Comes(road, 70f), Apart = 0.5f });
                views.Add(new TsfView { Name = "street-above", Eye = above, Look = look, At = Comes(road, 70f), Apart = 0.5f });
                views.Add(new TsfView { Name = "film-above", Eye = above, Look = look, At = Comes(road, 160f), End = Comes(road, 100f) });
            }
            return views;
        }

        // The place round an area with the longest free view against the wave: over a grid, on ground between two heights, the
        // eye so far over it; rays straight and 12 degrees to each side, the shortest of the three counts, 150 m at most. Of
        // equal places the one nearest the middle. Null, and a failed check, where even the best is under what is needed.
        private Vector3? TsfClear(string name, Vector3 area, float half, float step, float up, float low, float high, float need, Vector3 way)
        {
            const float Most = 150f;
            Vector3 best = default;
            float score = -1f, middle = float.MaxValue;
            for (float x = -half; x <= half; x += step)
                for (float z = -half; z <= half; z += step)
                {
                    if (!Physics.Raycast(new Vector3(area.x + x, 200f, area.z + z), Vector3.down, out var ground, 250f, Disasters.Ground.Solid,
                                         QueryTriggerInteraction.Ignore) || ground.point.y < low || ground.point.y > high) continue;
                    var eye = ground.point + Vector3.up * up;
                    float free = Most;
                    foreach (float turn in new[] { -12f, 0f, 12f })
                        if (Physics.Raycast(eye, Quaternion.Euler(0f, turn, 0f) * way, out var hit, Most, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                            free = Mathf.Min(free, hit.distance);
                    float from = x * x + z * z;
                    if (free < score || free == score && from >= middle) continue;
                    score = free;
                    middle = from;
                    best = eye;
                }
            Info($"DATA tsufront clear {name}: eye {best:F1}, free {score:F0} m");
            Check($"tsufront a clear place for {name}", score >= need, $"best is {score:F0} m free at {best:F0}, {need:F0} wanted");
            return score >= need ? best : (Vector3?)null;
        }

        private IEnumerator TsfSequence(TsfView view, Surge surge)
        {
            yield return Until(() => !(TsfTime() < view.At - TsfSettle), 400f, new Outcome());
            yield return Pin(view.Eye, view.Look);
            yield return Until(() => !(TsfTime() < view.At), 30f, new Outcome());
            float off = 0f;
            var line = new FrontLine();
            if (view.Film) yield return TsfFilm(view, surge, line);
            else
            {
                float first = Time.time;
                for (int i = 0; i < TsfPictures; i++)
                {
                    while (Time.time < first + i * view.Apart) yield return null;
                    foreach (var c in ModCameras.All) off = Mathf.Max(off, (c.Camera.transform.position - view.Eye).magnitude);
                    TsfSay(view, surge, line, i + 1, Time.time - first);
                    yield return Shot($"tsufront-{view.Name}-{i + 1}");
                }
            }
            foreach (var c in ModCameras.All) off = Mathf.Max(off, (c.Camera.transform.position - view.Eye).magnitude);
            Check($"tsufront {view.Name}: the camera stood where it was put", off <= 0.5f, $"{off:F2} m off");
            Unpin();
            yield return Frames(3);
            view.Done = true;
        }

        private void TsfSay(TsfView view, Surge surge, FrontLine line, int number, float after)
        {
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
            Info($"DATA tsufront picture {view.Name} {number}: surge {at:F1} s, age {TsuRun?.Age ?? -1:F1}, level {ModSea.Level:F1}, {after:F2} s after the first, "
                 + $"front nearest {nearest:F0} m from the eye, strip of {Disasters.Weather.WaveView.FrontColumns} columns, spray {Disasters.Weather.WaveSpray.Shown}");
        }

        // The game at a tenth of its speed, so that a screenshot every 0.05 s of its time can keep up.
        private IEnumerator TsfFilm(TsfView view, Surge surge, FrontLine line)
        {
            const float Apart = 0.05f;
            float speed = Time.timeScale, first = Time.time, last = first, most = 0f;
            int frames = 0;
            try
            {
                Time.timeScale = 0.1f;
                while (frames < 260 && (TsfTime() < view.End || Time.time - first < 3f))
                {
                    while (Time.time < first + frames * Apart) yield return null;
                    most = Mathf.Max(most, Time.time - last);
                    last = Time.time;
                    if (frames % 20 == 0) TsfSay(view, surge, line, frames, Time.time - first);
                    yield return Shot($"tsufront-{view.Name}-f{frames:000}");
                    frames++;
                }
            }
            finally { Time.timeScale = speed; }
            double mean = frames > 1 ? (last - first) / (frames - 1) : double.NaN;
            Info($"DATA tsufront {view.Name}: {frames} frames over {last - first:F2} s of the game, {mean:F3} s apart on average, {most:F3} at most, the surge's {view.At:F1} to {TsfTime():F1} s");
            Check($"tsufront {view.Name}: a frame every 0.1 s of the game", frames >= 25 && mean <= 0.12, $"{frames} frames, {mean:F3} s apart");
        }
    }
}
