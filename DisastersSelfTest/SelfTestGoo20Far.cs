// goo20drive, first of all (scratch/disasters/nuclear/goocover/fix-10b.md): workers made 60, 90 and 120 m off are drawn
// within a second, at this lodBias (V0, with everything about them) and at 1 (V5); a pooled one keeps its LODGroup size
// (V6); frame times with 40 in view. "DATA goo20drive" lines carry the numbers. Test only, never in the mod.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters.Goo;
using ModdingToolkit;
using UnityEngine;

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
                               && !Physics.Linecast(eye, spot.Value + Vector3.up, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                               && !Physics.Linecast(eye, spot.Value + Vector3.up * 0.4f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
                    }
                    if (!open) continue;
                    from = road;
                    way = toward;
                    return true;
                }
            from = way = default;
            return false;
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

        private static bool Goo20Body(GooCrew.Worker one) =>
            one != null && one.Object && one.Object.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.enabled && r.isVisible);

        private void Goo20Say(string batch, float metres, GooCrew.Worker one)
        {
            var body = one.Object.transform;
            var camera = ModCameras.All.First(c => c.LocalPlayerId == 0).Camera;
            var group = one.Object.GetComponentInChildren<LODGroup>(true);
            Info(FormattableString.Invariant($"DATA goo20drive {batch} {metres:F0} m: camera {Vector3.Distance(camera.transform.position, body.position):F1} m, lod {one.Lod}, hidden {one.Hidden}, active {one.Object.activeInHierarchy}, ") +
                 FormattableString.Invariant($"lossyScale {body.lossyScale}, lodBias {QualitySettings.lodBias}, fov {camera.fieldOfView:F1}, quality {QualitySettings.GetQualityLevel()}, ") +
                 (group ? FormattableString.Invariant($"LODGroup size {group.size:F2} enabled {group.enabled} referencePoint {group.localReferencePoint} under {group.transform.name}") : "no LODGroup"));
            Info($"DATA goo20drive {batch} {metres:F0} m renderers: " + string.Join("; ", one.Object.GetComponentsInChildren<Renderer>(true)
                .Select(r => FormattableString.Invariant($"{r.name} {r.GetType().Name} enabled {r.enabled} active {r.gameObject.activeInHierarchy} visible {r.isVisible} centre {r.bounds.center - body.position}"))));
            Info($"DATA goo20drive {batch} {metres:F0} m animators: " + string.Join("; ", one.Object.GetComponentsInChildren<Animator>(true)
                .Select(a => $"{a.name} enabled {a.enabled} culling {a.cullingMode}")));
        }

        // V2, V3, V4 on one that isn't drawn, a second each, put back after.
        private IEnumerator Goo20Why(string batch, float metres, GooCrew.Worker one)
        {
            var animators = one.Object.GetComponentsInChildren<Animator>(true);
            var was = animators.Select(a => (a.enabled, a.cullingMode)).ToArray();
            foreach (var a in animators) { a.cullingMode = AnimatorCullingMode.AlwaysAnimate; a.enabled = true; }
            yield return Wait(1f);
            bool v2 = Goo20Body(one);
            for (int i = 0; i < animators.Length; i++) { animators[i].enabled = was[i].enabled; animators[i].cullingMode = was[i].cullingMode; }
            yield return Wait(1f);

            var skins = one.Object.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var off = skins.Select(r => r.updateWhenOffscreen).ToArray();
            foreach (var r in skins) r.updateWhenOffscreen = true;
            yield return Wait(1f);
            bool v3 = Goo20Body(one);
            for (int i = 0; i < skins.Length; i++) skins[i].updateWhenOffscreen = off[i];
            yield return Wait(1f);

            var group = one.Object.GetComponentInChildren<LODGroup>(true);
            var theirs = GooCrew.Template.GetComponentInChildren<LODGroup>(true);
            bool v4 = false;
            if (group && theirs)
            {
                var point = group.localReferencePoint;
                group.localReferencePoint = theirs.localReferencePoint;
                yield return Wait(1f);
                v4 = Goo20Body(one);
                group.localReferencePoint = point;
                yield return Wait(1f);
            }
            Info(FormattableString.Invariant($"DATA goo20drive {batch} {metres:F0} m not drawn: V2 (animator) {v2}, V3 (updateWhenOffscreen) {v3}, V4 (reference point) {v4}, drawn again with all put back {Goo20Body(one)}"));
        }

        // Three made at once, watched for a second, a picture, and the ones not drawn looked into.
        private IEnumerator Goo20Batch(string batch, string check, Vector3 from, Vector3 way, Vector3 eye, Vector3 look, bool full)
        {
            var three = new List<GooCrew.Worker>();
            for (int i = 0; i < 3; i++) three.Add(Goo20Make(from, way, Goo20Off[i], (i - 1) * 2f));
            var drawn = new float[] { -1f, -1f, -1f };
            float began = Time.time;
            while (Time.time - began < 1f)
            {
                yield return null;
                for (int i = 0; i < 3; i++)
                    if (drawn[i] < 0f && Goo20Body(three[i])) drawn[i] = Time.time - began;
            }
            var now = three.Select(Goo20Body).ToArray();
            yield return Wait(2f);
            for (int i = 0; i < 3; i++)
                if (three[i] != null && full) Goo20Say(batch, Goo20Off[i], three[i]);
                else if (three[i] != null)
                    Info(FormattableString.Invariant($"DATA goo20drive {batch} {Goo20Off[i]:F0} m: lod {three[i].Lod}, lodBias {QualitySettings.lodBias}, LODGroup size {Goo20Size(three[i]):F2}"));
            yield return PinnedShot("goo20drive-" + batch);
            yield return Pin(eye, look);
            for (int i = 0; i < 3; i++)
                if (three[i] != null && !now[i]) yield return Goo20Why(batch, Goo20Off[i], three[i]);
            Check(check, now.All(x => x), string.Join("; ", Enumerable.Range(0, 3).Select(i => FormattableString.Invariant(
                $"{Goo20Off[i]:F0} m {(three[i] == null ? "not made" : now[i] ? "drawn" : "NOT drawn")}, first after {drawn[i]:F2} s, at 1 s {now[i]}"))) +
                FormattableString.Invariant($"; lodBias {QualitySettings.lodBias}"));
            Goo20Drop(three);
        }

        private static float Goo20Size(GooCrew.Worker one)
        {
            var group = one.Object.GetComponentInChildren<LODGroup>(true);
            return group ? group.size : -1f;
        }

        private IEnumerator Goo20Far()
        {
            if (!Goo20Sight(out var from, out var way)) { Check("goo20drive V0 a straight street with a clear line to 120 m", false, "none found"); yield break; }
            GooPlace(from + Vector3.up * 1.2f, GooHeading(way));
            yield return Wait(3f);
            var eye = from - way * 3f + Vector3.up * 2.5f;
            var look = from + way * 90f + Vector3.up;
            yield return Pin(eye, look);
            Info(FormattableString.Invariant($"DATA goo20drive V street from {from} towards {way}, template LODGroup {(GooCrew.Template && GooCrew.Template.GetComponentInChildren<LODGroup>(true) ? GooCrew.Template.GetComponentInChildren<LODGroup>(true).size : -1f):F2}"));
            yield return Goo20Batch("v0", "goo20drive V0 workers made far off are drawn within 1 s", from, way, eye, look, true);
            float bias = QualitySettings.lodBias;
            try
            {
                QualitySettings.lodBias = 1f;
                yield return Wait(1f);
                yield return Goo20Batch("v5", "goo20drive V5 drawn within 1 s with lodBias 1", from, way, eye, look, false);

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
            finally { QualitySettings.lodBias = bias; }
            yield return Goo20Cost(from, way);
            Unpin();
            yield return Wait(2f);
        }

        // Frame time with 40 workers in view: none, as built, and as before fix-10b (the game's own LODGroup size, and no
        // animation out of sight far off).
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
                    yield return Goo20Ms("as built", round, forty);

                    var sizes = forty.Select(Goo20Size).ToArray();
                    var template = GooCrew.Template.GetComponentInChildren<LODGroup>(true);
                    var culled = new List<(Animator Animator, AnimatorCullingMode Was)>();
                    foreach (var one in forty)
                    {
                        var group = one.Object.GetComponentInChildren<LODGroup>(true);
                        if (group && template) group.size = template.size;
                        if (one.Lod != 0)
                            foreach (var a in one.Object.GetComponentsInChildren<Animator>(true))
                            {
                                culled.Add((a, a.cullingMode));
                                a.cullingMode = AnimatorCullingMode.CullCompletely;
                            }
                    }
                    yield return Goo20Ms("as before", round, forty);
                    foreach (var (animator, was) in culled)
                        if (animator) animator.cullingMode = was;
                    for (int i = 0; i < forty.Count; i++)
                    {
                        var group = forty[i].Object.GetComponentInChildren<LODGroup>(true);
                        if (group) group.size = sizes[i];
                    }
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
                 $"{workers.Count} workers of ours, {workers.Count(Goo20Body)} drawn, {GooCrew.Count} in the world");
        }
    }
}
#endif
