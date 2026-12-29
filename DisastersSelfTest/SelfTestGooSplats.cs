// Part "goosplats": real splats on a road, a wall and a slope by the fire station, for pictures: wide by day and night,
// the two looks, the wall and the slope (scratch/disasters/nuclear/brief-splats-early.md; kerbs and puddles are goo23's).
// Also the places and camera helpers that "goo" and "goo23" share. Test only, never in the mod.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters.Goo;
using ModdingToolkit;
using UnityEngine;

#if !NET6_0_OR_GREATER

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static readonly List<Flying> GooNobody = new List<Flying>();

        // GooView without a leak: it draws only while something calls its frame.
        private static IEnumerator GooDrawing()
        {
            while (true)
            {
                GooView.Frame(0, double.PositiveInfinity, GooNobody);
                yield return null;
            }
        }

        private IEnumerator GooLay(string what, Vector3 at, Vector3 normal, Vector3 travel, float radius, Rigidbody body, uint seed,
                                   float amount = 1f, int look = 0)
        {
            GooView.Hold = amount;
            GooView.Look = look;
            int before = GooView.SplatsBuilt;
            GooEvent.Splat(at, normal, travel, radius, body, seed);
            for (int i = 0; i < 10 && GooView.SplatsBuilt == before; i++) yield return null;
            Check($"goosplats {what} is built", GooView.SplatsBuilt == before + 1);
            Info($"DATA goosplats {what} at {at} normal {normal} radius {radius} amount {amount} look {look} seed {seed}: " +
                 $"{GooView.LastVertices} vertices, {GooView.LastBuildMs:F2} ms");
        }

        private static bool GooDown(Vector3 over, out RaycastHit hit) =>
            Physics.Raycast(over, Vector3.down, out hit, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);

        // Where the ground steps 7 to 35 cm within 25 cm, beside the road.
        private static bool GooKerb(Vector3 start, Vector3 way, out Vector3 at)
        {
            var side = Vector3.Cross(Vector3.up, way).normalized;
            foreach (float along in new[] { 6f, 10f, 14f, 3f, 18f, 24f })
                foreach (float sign in new[] { 1f, -1f })
                {
                    float last = float.NaN;
                    for (float out_ = 0f; out_ <= 15f; out_ += 0.25f)
                    {
                        if (!GooDown(start + way * along + side * (sign * out_) + Vector3.up * 4f, out var hit)) break;
                        float step = Mathf.Abs(hit.point.y - last);
                        if (step >= 0.07f && step <= 0.35f)
                        {
                            at = new Vector3(hit.point.x, Mathf.Max(hit.point.y, last), hit.point.z) - side * (sign * 0.12f);
                            return true;
                        }
                        last = hit.point.y;
                    }
                }
            at = default;
            return false;
        }

        // The nearest upright building face with 5 m of width and 3 m of height, and room in front.
        private static bool GooHouse(Vector3 from, out Vector3 foot, out Vector3 normal)
        {
            int building = LayerMask.GetMask("Building", "World", "WorldLarge");
            float best = float.MaxValue;
            foot = normal = default;
            for (int a = 0; a < 360; a += 5)
            {
                var way = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                if (!Physics.Raycast(from + Vector3.up * 1.2f, way, out var hit, 60f, building, QueryTriggerInteraction.Ignore)) continue;
                if (Mathf.Abs(hit.normal.y) > 0.05f || hit.distance < 8f || hit.distance >= best) continue;
                var along = Vector3.Cross(Vector3.up, hit.normal).normalized;
                bool flat = true;
                for (float x = -2.5f; x <= 2.5f && flat; x += 1.25f)
                    for (float y = -0.7f; y <= 1.8f && flat; y += 1.25f)
                        flat = Physics.Raycast(hit.point + along * x + Vector3.up * y + hit.normal, -hit.normal, out var there, 1.4f, building,
                                               QueryTriggerInteraction.Ignore) && Mathf.Abs(there.distance - 1f) < 0.1f;
                if (!flat || Physics.Raycast(hit.point + hit.normal * 0.2f, hit.normal, 7f, building, QueryTriggerInteraction.Ignore)) continue;
                best = hit.distance;
                normal = hit.normal;
                foot = GooDown(hit.point + hit.normal * 0.5f, out var ground)
                    ? new Vector3(hit.point.x, ground.point.y, hit.point.z) : hit.point - Vector3.up * 1.2f;
            }
            return best < float.MaxValue;
        }

        private IEnumerator GooShot(string name, Vector3 eye, Vector3 look, float settle = 1f)
        {
            yield return Pin(eye, look);
            yield return Wait(settle);
            yield return PinnedShot(name);
        }

        private static bool GooSlope(Vector3 near, out RaycastHit slope)
        {
            for (int a = 0; a < 360; a += 15)
                for (float r = 6f; r <= 200f; r += 3f)
                    if (GooDown(near + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r + Vector3.up * 8f, out slope)
                        && slope.normal.y > 0.8f && slope.normal.y < 0.95f) return true;
            slope = default;
            return false;
        }

        // The places by the fire station, found once and used by each part that goes there.
        private sealed class GooGround
        {
            internal Vector3 Road, Way, Side, Foot, Out, Face, Kerb;
            internal float Length;
            internal bool Kerbed, Walled, Sloped;
            internal RaycastHit Slope;
        }

        private GooGround _gooGround;

        private IEnumerator GooGroundReady()
        {
            yield return Teleport(GooFire);
            if (_gooGround != null) yield break;
            var g = new GooGround();
            foreach (float length in new[] { 70f, 45f, 30f })
                if (GooFindStrip(GooFire, length, out g.Road, out g.Way)) { g.Length = length; break; }
            if (g.Length == 0f)
            {
                g.Road = OnGround(GooFire);
                g.Way = Vector3.forward;
            }
            g.Side = Vector3.Cross(Vector3.up, g.Way).normalized;
            g.Kerbed = GooKerb(g.Road, g.Way, out g.Kerb);
            g.Walled = GooHouse(g.Road + g.Way * 10f, out g.Foot, out g.Out);
            g.Face = g.Walled ? Vector3.Cross(Vector3.up, g.Out).normalized : Vector3.right;
            g.Sloped = GooSlope(g.Road, out g.Slope);
            _gooGround = g;
            Info($"DATA goo places: road of {g.Length:F0} m at {g.Road} heading {GooHeading(g.Way):F0}, kerb {(g.Kerbed ? g.Kerb.ToString() : "none")}, " +
                 $"wall {(g.Walled ? g.Foot.ToString() : "none")}, slope {(g.Sloped ? g.Slope.point.ToString() : "none")}");
        }

        // GooFindRoad with the strip's 30 m replaced by a length.
        private static bool GooFindStrip(Vector3 near, float length, out Vector3 start, out Vector3 way)
        {
            for (float r = 0f; r <= 220f; r += 10f)
                for (int a = 0; a < 360; a += 30)
                {
                    var centre = near + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r;
                    for (int h = 0; h < 360; h += 45)
                    {
                        way = Quaternion.Euler(0f, h, 0f) * Vector3.forward;
                        float last = float.NaN;
                        bool good = true;
                        for (float d = 0f; d <= length && good; d += 3f)
                        {
                            var at = centre + way * d;
                            if (!Disasters.Ground.Terrain(at.x, at.z, out var ground) ||
                                !Physics.Raycast(new Vector3(at.x, (float)ground + 40f, at.z), Vector3.down, out var hit, 45f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                            { good = false; break; }
                            good = hit.normal.y > 0.99f && hit.point.y - ground < 2.0 && (float.IsNaN(last) || Mathf.Abs(hit.point.y - last) < 0.3f)
                                   && !Physics.CheckBox(hit.point + Vector3.up * 1.6f, new Vector3(1.8f, 1.2f, 1.8f), Quaternion.identity,
                                                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                            last = hit.point.y;
                            if (d == 0f) centre.y = hit.point.y;
                        }
                        if (good) { start = centre; return true; }
                    }
                    if (r == 0f) break;
                }
            start = default;
            way = default;
            return false;
        }

        // Out in the open and with nothing between it and each target; the player and the thing shown don't count.
        private static bool GooSees(Vector3 eye, Transform shown, Vector3[] targets)
        {
            if (Disasters.Ground.Terrain(eye.x, eye.z, out var ground) && eye.y < ground + 0.3) return false;
            bool In(Collider c) => c.GetComponentInParent<PlayerCharacter>() || shown && c.transform.IsChildOf(shown);
            foreach (var c in Physics.OverlapSphere(eye, 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!In(c)) return false;
            foreach (var target in targets)
            {
                var to = target - eye;
                foreach (var hit in Physics.RaycastAll(eye, to.normalized, Mathf.Max(0f, to.magnitude - 0.3f), Physics.DefaultRaycastLayers,
                                                       QueryTriggerInteraction.Ignore))
                    if (!In(hit.collider)) return false;
            }
            return true;
        }

        // A camera place with a clear line to the targets: where asked, else turned round them, else higher.
        private Vector3 GooEye(Vector3 wanted, Transform shown, params Vector3[] targets)
        {
            var middle = Vector3.zero;
            foreach (var target in targets) middle += target / targets.Length;
            foreach (float lift in new[] { 0f, 2f, 5f })
                foreach (float turn in new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f })
                {
                    var eye = middle + Quaternion.Euler(0f, turn, 0f) * (wanted - middle) + Vector3.up * lift;
                    if (!GooSees(eye, shown, targets)) continue;
                    if (turn != 0f || lift != 0f) Info($"DATA goo eye for {middle} turned {turn:F0} deg, {lift:F0} m up");
                    return eye;
                }
            Info($"DATA goo eye for {middle}: NO clear place, {wanted} used");
            return wanted;
        }

        private IEnumerator GooSplatsSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goosplats the weathers are there", w != null);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            Coroutine drawing = null;
            HookLog(null);
            try
            {
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                yield return GooGroundReady();
                var g = _gooGround;
                Vector3 road = g.Road, way = g.Way, side = g.Side, foot = g.Foot, normal = g.Out, face = g.Face;
                bool walled = g.Walled;
                GooPlace(road + way * 9f + side * 3f + Vector3.up * 1.2f, GooHeading(way));
                yield return Wait(8f);

                GooView.Begin(new GooPlan(1234, GooSize.Small));
                drawing = StartCoroutine(GooDrawing());

                // Four on the road, different sizes and seeds.
                float[] along = { 3f, 6.5f, 12f, 17f }, across = { -0.5f, 0.8f, -0.8f, 1.2f }, radius = { 0.8f, 1.2f, 1.6f, 2.2f };
                var laid = new List<Vector3>();
                for (int i = 0; i < along.Length; i++)
                    if (GooDown(road + way * along[i] + side * across[i] + Vector3.up * 4f, out var on))
                    {
                        laid.Add(on.point + Vector3.up * 0.3f);
                        yield return GooLay($"road {i + 1}", on.point, on.normal, Quaternion.Euler(0f, i * 25f - 30f, 0f) * way, radius[i], null,
                                            (uint)(i + 2));
                    }

                Check("goosplats a house wall is found", walled);
                if (walled)
                {
                    yield return GooLay("wall low", foot + face * -1.4f + Vector3.up * 1.2f, normal, -normal, 0.9f, null, 11u);
                    yield return GooLay("wall high", foot + face * 1.4f + Vector3.up * 2.4f, normal, -normal, 1.1f, null, 5u);
                }
                Check("goosplats a slope is found", g.Sloped);
                if (g.Sloped) yield return GooLay("slope", g.Slope.point, g.Slope.normal, way, 1.3f, null, 8u);

                // Game height, the player in view.
                Vector3 wideAt = road + way * 11f, wideEye = GooEye(road - way * 6f + Vector3.up * 10f, null, laid.ToArray());
                yield return GooShot("goosplats-wide", wideEye, wideAt);
                Unpin();
                Vector3 wallEye = default, wallLook = default;
                if (walled)
                {
                    GooPlace(foot + normal * 2f + face * 3f + Vector3.up * 1.2f, GooHeading(-normal));
                    yield return Wait(3f);
                    wallLook = foot + Vector3.up * 1.8f;
                    wallEye = GooEye(foot + normal * 7f + face * 1.5f + Vector3.up * 2.4f, null,
                                     foot + face * -1.4f + Vector3.up * 1.2f + normal * 0.3f, foot + face * 1.4f + Vector3.up * 2.4f + normal * 0.3f);
                    yield return GooShot("goosplats-wall", wallEye, wallLook);
                    Unpin();
                }
                if (g.Sloped)
                {
                    var at = g.Slope.point;
                    yield return GooShot("goosplats-slope", GooEye(at - way * 5f + side * 1.5f + Vector3.up * 3f, null, at + g.Slope.normal * 0.4f), at);
                    Unpin();
                }

                // The same shape in both looks, side by side. A new view, so none of the first is taken away.
                GooView.Begin(new GooPlan(1234, GooSize.Small));
                var pair = new[] { road + way * 22f, road + way * 27f };
                for (int look = 0; look < 2; look++)
                    if (GooDown(pair[look] + Vector3.up * 4f, out var on))
                        yield return GooLay($"look {(look == 0 ? "A" : "B")}", on.point, on.normal, way, 1.8f, null, 7u, 1f, look);
                Vector3 looksAt = road + way * 24.5f, looksEye;
                GooPlace(road + way * 27f - side * 3f + Vector3.up * 1.2f, GooHeading(way));
                yield return Wait(3f);
                looksEye = GooEye(looksAt + side * 8f + Vector3.up * 4.5f, null, pair[0] + Vector3.up * 0.4f, pair[1] + Vector3.up * 0.4f);
                yield return GooShot("goosplats-looks", looksEye, looksAt);

                yield return SetTimeAndWait(NightTime);
                yield return GooShot("goosplats-night-looks", looksEye, looksAt, 2f);
                // The first set again for the night, wide and on the wall.
                GooView.Begin(new GooPlan(1234, GooSize.Small));
                for (int i = 0; i < along.Length; i++)
                    if (GooDown(road + way * along[i] + side * across[i] + Vector3.up * 4f, out var on))
                        yield return GooLay($"night road {i + 1}", on.point, on.normal, way, radius[i], null, (uint)(i + 2));
                if (walled)
                {
                    yield return GooLay("night wall low", foot + face * -1.4f + Vector3.up * 1.2f, normal, -normal, 0.9f, null, 11u);
                    yield return GooLay("night wall high", foot + face * 1.4f + Vector3.up * 2.4f, normal, -normal, 1.1f, null, 5u);
                }
                yield return GooShot("goosplats-night-wide", wideEye, wideAt, 2f);
                if (walled) yield return GooShot("goosplats-night-wall", wallEye, wallLook, 2f);
                Info($"DATA goosplats {GooView.Fallbacks}");
                Check("goosplats no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                if (drawing != null) StopCoroutine(drawing);
                GooView.End();
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }
    }
}
#endif
