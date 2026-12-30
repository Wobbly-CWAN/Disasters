// goo20drive, first of all, and alone as goo20far: workers made 60, 90 and 120 m off are in the picture, at this lodBias (V0)
// and at 1 (V5); a pooled one keeps its LODGroup size (V6); one come nearer to is there all the way (V7); the crew keeps its
// meshes and materials far from the plant (V8); frame times with 40 in view. In the picture: two pictures of the same instant,
// with and without the workers, differ where one stands. Renderer.isVisible is also true with no mesh and no material.
// "DATA goo20drive" lines carry the numbers. Test only, never in the mod.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Disasters;
using Disasters.Goo;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly float[] Goo20Off = { 60f, 90f, 120f };

        // A road point and a way from it with ground and a clear line to all three places.
        private bool Goo20Sight(out Vector3 from, out Vector3 way)
        {
            var roads = new List<Vector3> { _goo20From };
            var more = new List<Vector3>();
            RoadCache.In(_goo20From.x - 150f, _goo20From.z - 150f, _goo20From.x + 150f, _goo20From.z + 150f, more);
            roads.AddRange(more.OrderBy(p => (p - _goo20From).sqrMagnitude));
            foreach (var road in roads)
                for (int k = 0; k < 24; k++)
                {
                    var toward = Quaternion.Euler(0f, k * 15f, 0f) * Vector3.forward;
                    var eye = road - toward * 3f + Vector3.up * 2.5f;
                    bool open = true;
                    for (int i = 0; i < 3 && open; i++)
                    {
                        var spot = Goo20Spot(road, toward, Goo20Off[i], (i - 1) * 2f);
                        open = spot.HasValue && Mathf.Abs(spot.Value.y - road.y) < 4f
                               && Goo20Open(eye, spot.Value);
                    }
                    if (!open) continue;
                    from = road;
                    way = toward;
                    return true;
                }
            from = way = default;
            return false;
        }

        // Nothing solid between, fire engines, lamps and other workers too, a man's width and height.
        private static bool Goo20Open(Vector3 eye, Vector3 feet)
        {
            var aside = Vector3.Cross(Vector3.up, feet - eye).normalized * 0.4f;
            foreach (float up in new[] { 0.4f, 1f, 1.8f })
                for (int k = -1; k <= 1; k++)
                    if (Physics.Linecast(eye, feet + Vector3.up * up + aside * k, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            return true;
        }

        private static Vector3? Goo20Spot(Vector3 from, Vector3 way, float metres, float aside)
        {
            var at = from + way * metres + new Vector3(way.z, 0f, -way.x) * aside;
            return Physics.Raycast(at + Vector3.up * 6f, Vector3.down, out var hit, 14f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                ? hit.point : (Vector3?)null;
        }

        // A worker that stands where it is put. Null: none could be made there.
        private static GooCrew.Worker Goo20Make(Vector3 from, Vector3 way, float metres, float aside)
        {
            for (int k = 0; k < 9; k++)
            {
                var spot = Goo20Spot(from, way, metres + (k + 1) / 2 * (k % 2 == 0 ? -1f : 1f), aside);
                if (!spot.HasValue || !GooCrew.MakeAt(null, 5, spot.Value, -way, out _, false)) continue;
                var one = GooCrew.Workers[GooCrew.Workers.Count - 1];
                one.State = GooCrew.State.Rest;
                one.NextThink = Time.time + 1000f;
                return one;
            }
            return null;
        }

        // Back to the spares, the last one first out again.
        private static void Goo20Drop(List<GooCrew.Worker> workers)
        {
            var mine = new GooTrucks.Made();
            foreach (var one in workers)
                if (one != null) one.Truck = mine;
            GooCrew.Leave(mine);
            workers.Clear();
        }

        // The game camera's twin, drawn when asked, so that two pictures of the same instant can be compared.
        private sealed class Goo20Twin : IDisposable
        {
            internal readonly Camera Cam;
            private readonly GameObject _object = new GameObject("DisastersSelfTest twin");
            private readonly RenderTexture _rt;
            private readonly Texture2D _tex;
            internal readonly int W, H;
            // Each camera fades a worker in by itself: without this the twin sees half of one it has only just met.
            private readonly float _fade = LODGroup.crossFadeAnimationDuration;

            internal Goo20Twin(int w, int h)
            {
                LODGroup.crossFadeAnimationDuration = 0.001f;
                W = w; H = h;
                _rt = new RenderTexture(w, h, 24);
                _tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                Cam = _object.AddComponent<Camera>();
            }

            internal void Follow()
            {
                var source = ModCameras.All.First(c => c.LocalPlayerId == 0).Camera;
                Cam.CopyFrom(source);
                Cam.enabled = false;
                Cam.rect = new Rect(0f, 0f, 1f, 1f);
                Cam.targetTexture = _rt;
                Cam.ResetAspect();
                Cam.layerCullDistances = source.layerCullDistances;
                Cam.useOcclusionCulling = source.useOcclusionCulling;
                Cam.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            }

            internal Color32[] Draw(string file = null)
            {
                var active = RenderTexture.active;
                Cam.Render();
                RenderTexture.active = _rt;
                _tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                RenderTexture.active = active;
                if (file != null)
                {
                    Directory.CreateDirectory(ShotDir);
                    File.WriteAllBytes(Path.Combine(ShotDir, file + ".png"), ImageConversion.EncodeToPNG(_tex));
                }
                return _tex.GetPixels32();
            }

            // Where one of a man's size standing there is in the picture.
            internal RectInt Box(Vector3 feet)
            {
                var a = Cam.WorldToScreenPoint(feet);
                var b = Cam.WorldToScreenPoint(feet + Vector3.up * 1.9f);
                if (a.z <= 0.3f) return new RectInt(0, 0, 0, 0);
                float half = (b.y - a.y) * 0.35f;
                int x0 = Mathf.Clamp((int)(a.x - half), 0, W), x1 = Mathf.Clamp((int)(a.x + half) + 1, 0, W);
                int y0 = Mathf.Clamp((int)a.y, 0, H), y1 = Mathf.Clamp((int)b.y + 1, 0, H);
                return new RectInt(x0, y0, x1 - x0, y1 - y0);
            }

            // The share of the box's pixels that differ.
            internal float Differ(Color32[] p, Color32[] q, RectInt box)
            {
                int n = 0;
                for (int y = box.yMin; y < box.yMax; y++)
                    for (int x = box.xMin; x < box.xMax; x++)
                    {
                        var a = p[y * W + x]; var b = q[y * W + x];
                        if (Math.Abs(a.r - b.r) > 12 || Math.Abs(a.g - b.g) > 12 || Math.Abs(a.b - b.b) > 12) n++;
                    }
                return box.width * box.height == 0 ? 0f : (float)n / (box.width * box.height);
            }

            public void Dispose()
            {
                LODGroup.crossFadeAnimationDuration = _fade;
                Cam.targetTexture = null;
                Object.DestroyImmediate(_object);
                Object.DestroyImmediate(_rt);
                Object.DestroyImmediate(_tex);
            }
        }

        // How much of each one's place in the picture is it, by a picture with and one without them. Alone: nobody else is in
        // either, who could walk in front.
        private static float[] Goo20Shares(Goo20Twin twin, List<GooCrew.Worker> workers, string file = null, bool alone = false)
        {
            twin.Follow();
            var others = !alone ? new Renderer[0] : GooCrew.Workers.Where(x => x.Object && !workers.Contains(x))
                .SelectMany(x => x.Object.GetComponentsInChildren<Renderer>()).Where(r => r.enabled).ToArray();
            var parts = workers.Where(x => x != null && x.Object).SelectMany(x => x.Object.GetComponentsInChildren<Renderer>()).Where(r => r.enabled).ToArray();
            Color32[] with, without;
            try
            {
                foreach (var r in others) r.enabled = false;
                with = twin.Draw(file);
                foreach (var r in parts) r.enabled = false;
                without = twin.Draw();
            }
            finally { foreach (var r in parts.Concat(others)) r.enabled = true; }
            return workers.Select(x => x == null || !x.Object ? 0f : twin.Differ(with, without, twin.Box(x.Object.transform.position))).ToArray();
        }

        private const float Goo20There = 0.1f;

        private IEnumerator Goo20Batch(Goo20Twin twin, string batch, string check, Vector3 from, Vector3 way)
        {
            var three = new List<GooCrew.Worker>();
            for (int i = 0; i < 3; i++) three.Add(Goo20Make(from, way, Goo20Off[i], (i - 1) * 2f));
            yield return Wait(1f);
            Goo20Shares(twin, three, null, true);
            yield return Wait(0.2f);
            var shares = Goo20Shares(twin, three, null, true);
            for (int i = 0; i < 3; i++)
                if (three[i] != null)
                    Info(FormattableString.Invariant($"DATA goo20drive {batch} {Goo20Off[i]:F0} m: {twin.Box(three[i].Object.transform.position)} from below, lod {three[i].Lod}, lodBias {QualitySettings.lodBias}, LODGroup size {Goo20Size(three[i]):F2}"));
            yield return PinnedShot("goo20drive-" + batch);
            Check(check, shares.All(x => x >= Goo20There), string.Join("; ", Enumerable.Range(0, 3).Select(i => FormattableString.Invariant(
                $"{Goo20Off[i]:F0} m {(three[i] == null ? "not made" : $"{shares[i]:P0} of its place")}"))) + FormattableString.Invariant($"; lodBias {QualitySettings.lodBias}"));
            Goo20Drop(three);
        }

        // The camera goes to the one 120 m off, a metre at a time.
        private IEnumerator Goo20Approach(Goo20Twin twin, Vector3 from, Vector3 way, Vector3 eye)
        {
            var one = new List<GooCrew.Worker> { Goo20Make(from, way, 126f, 2f) };
            if (one[0] == null) { Check("goo20drive V7 a worker come nearer to", false, "not made"); yield break; }
            yield return Wait(1f);
            var goal = one[0].Object.transform.position;
            var back = Goo23Flat(eye - goal).normalized;
            float start = Goo23Flat(eye - goal).magnitude, least = float.MaxValue, jump = 0f, was = -1f;
            var said = new List<string>();
            Goo20Shares(twin, one, null, true);
            yield return Wait(0.2f);
            var shots = new[] { 100, 60, 40, 20, 10 };
            for (float d = start; d >= 10f; d -= 1f)
            {
                var at = goal + back * d + Vector3.up * Mathf.Lerp(1.8f, eye.y - goal.y, d / start);
                _focus[0].transform.SetPositionAndRotation(at, Quaternion.LookRotation(goal + Vector3.up - at));
                yield return null;
                yield return null;
                float share = Goo20Shares(twin, one, shots.Any(x => Mathf.Abs(x - d) < 0.5f) ? FormattableString.Invariant($"goo20drive-near-{QualitySettings.lodBias:F0}-{d:F0}") : null, true)[0];
                least = Mathf.Min(least, share);
                if (was >= 0f) jump = Mathf.Max(jump, Mathf.Abs(share - was));
                was = share;
                said.Add(FormattableString.Invariant($"{Vector3.Distance(twin.Cam.transform.position, goal):F0}:{share * 100f:F0}"));
            }
            Info("DATA goo20drive approach, metres:percent " + string.Join(" ", said));
            Check(FormattableString.Invariant($"goo20drive V7 a worker is there all the way from {start:F0} m to 10 m, lodBias {QualitySettings.lodBias:F0}"),
                  start >= 120f && least >= Goo20There && jump <= 0.25f, FormattableString.Invariant($"least {least:P0} of its place, largest change in a metre {jump:P0}"));
            Goo20Drop(one);
            yield return Pin(_pinEye, _pinLook);
        }

        private static float Goo20Size(GooCrew.Worker one)
        {
            var group = one.Object.GetComponentInChildren<LODGroup>(true);
            return group ? group.size : -1f;
        }

        // A Normal leak begun at the plant, and the player in the city for its clean-up.
        private IEnumerator Goo20Leak(Weathers w, Outcome ok)
        {
            w.Set(w.Calm, 3000f);
            yield return SetTimeAndWait(DayTime);
            GooClean.Rate = 0;
            GooEvent.Stop(false);
            yield return Teleport(GooGate);
            Puddles.Clear();
            var player = Net.LocalPlayers[0];
            yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);
            if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("goo20drive leak", false, GooEvent.LastRefusal); yield break; }
            var tail = new Outcome();
            yield return Until(() => GooEvent.Cleaning, 360f, tail);
            Check("goo20drive leak", tail.Ok && GooCover.Rules != null, $"clean-up {tail.Ok}, phase {GooEvent.Phase}");
            yield return Teleport(new Vector3(Goo20Start.x, City.y, Goo20Start.z));
            yield return Wait(10f);
            ok.Ok = RoadCache.Nearest(Goo20Start, 30f, out _goo20From);
            if (!ok.Ok) Check("goo20drive a street to drive", false, "no road point within 30 m");
        }

        private IEnumerator Goo20FarSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo20drive the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            double rate = GooClean.Rate;
            try
            {
                var street = new Outcome();
                yield return Goo20Leak(w, street);
                if (street.Ok) yield return Goo20Far();
            }
            finally
            {
                Unpin();
                GooClean.Rate = rate;
                GooEvent.Stop(false);
            }
        }

        private IEnumerator Goo20Far()
        {
            Check("goo20drive V8 the workers keep their meshes and materials far from the plant", GooCrew.Whole() && GooFetch.Held,
                  $"whole {GooCrew.Whole()}, chunk held {GooFetch.Held}, {Vector3.Distance(Character().GetPlayerPosition(), GooFetch.Source):F0} m off");
            if (!Goo20Sight(out var from, out var way)) { Check("goo20drive V0 a straight street with a clear line to 120 m", false, "none found"); yield break; }
            GooPlace(from + Vector3.up * 1.2f, GooHeading(way));
            yield return Wait(3f);
            var eye = from - way * 3f + Vector3.up * 2.5f;
            yield return Pin(eye, from + way * 90f + Vector3.up);
            var twin = new Goo20Twin(1280, 960);
            yield return Goo20Batch(twin, "v0", "goo20drive V0 workers made far off are in the picture", from, way);
            yield return Goo20Approach(twin, from, way, eye);
            float bias = QualitySettings.lodBias;
            try
            {
                QualitySettings.lodBias = 1f;
                yield return Wait(1f);
                yield return Goo20Batch(twin, "v5", "goo20drive V5 in the picture with lodBias 1", from, way);
                yield return Goo20Approach(twin, from, way, eye);

                // V6: the same one out of the pool twice.
                var one = new List<GooCrew.Worker> { Goo20Make(from, way, 90f, 0f) };
                if (one[0] == null) Check("goo20drive V6 a pooled worker keeps its LODGroup size", false, "not made");
                else
                {
                    var first = one[0].Object;
                    float size = Goo20Size(one[0]);
                    Goo20Drop(one);
                    one.Add(Goo20Make(from, way, 90f, 0f));
                    var again = one[0];
                    Check("goo20drive V6 a pooled worker keeps its LODGroup size", again != null && again.Object == first && Mathf.Abs(Goo20Size(again) - size) < 0.001f,
                          FormattableString.Invariant($"same object {again != null && again.Object == first}, {size:F2} then {(again == null ? -1f : Goo20Size(again)):F2}"));
                    Goo20Drop(one);
                }
            }
            finally
            {
                QualitySettings.lodBias = bias;
                twin.Dispose();
            }
            yield return Goo20Cost(from, way);
            Unpin();
            yield return Wait(2f);
        }

        // Frame time with none and with 40 workers of ours in view.
        private IEnumerator Goo20Cost(Vector3 from, Vector3 way)
        {
            var vsync = QualitySettings.vSyncCount;
            int cap = Application.targetFrameRate;
            var forty = new List<GooCrew.Worker>();
            try
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                for (int round = 1; round <= 2; round++)
                {
                    yield return Goo20Ms("none", round, forty);
                    for (float metres = 52f; metres <= 150f && forty.Count < 40; metres += 8f)
                        for (int k = -2; k <= 2 && forty.Count < 40; k++)
                        {
                            var made = Goo20Make(from, way, metres, k * 2f);
                            if (made != null) forty.Add(made);
                        }
                    yield return Goo20Ms("40", round, forty);
                    Goo20Drop(forty);
                }
            }
            finally
            {
                QualitySettings.vSyncCount = vsync;
                Application.targetFrameRate = cap;
            }
        }

        private IEnumerator Goo20Ms(string what, int round, List<GooCrew.Worker> workers)
        {
            yield return Wait(3f);
            var times = new List<float>();
            float until = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                times.Add(Time.unscaledDeltaTime * 1000f);
            }
            times.Sort();
            Info(FormattableString.Invariant($"DATA goo20drive frame time {what} {round}: median {times[times.Count / 2]:F2} ms, mean {times.Average():F2}, {times.Count} frames; ") +
                 $"{workers.Count} workers of ours, {GooCrew.Count} in the world");
        }
    }
}
#endif
