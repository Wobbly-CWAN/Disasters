// Part "goosplats": real splats on a road, a kerb, a wall, a roof edge and a parked car by the fire station, for pictures
// (scratch/disasters/nuclear/brief-splats-early.md). Test only, never in the mod.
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
                yield return Teleport(GooFire);
                if (!GooFindRoad(GooFire, out var road, out var way))
                {
                    road = OnGround(GooFire);
                    way = Vector3.forward;
                    Info("DATA goosplats road not found");
                }
                var side = Vector3.Cross(Vector3.up, way).normalized;
                GooPlace(road + way * 9f + side * 3f + Vector3.up * 1.2f, GooHeading(way));
                yield return Wait(8f);

                GooView.Begin(new GooPlan(1234, GooSize.Small));
                drawing = StartCoroutine(GooDrawing());

                // Four on the road and one on a kerb, different sizes and seeds.
                float[] along = { 3f, 6.5f, 12f, 17f }, across = { -0.5f, 0.8f, -0.8f, 1.2f }, radius = { 0.8f, 1.2f, 1.6f, 2.2f };
                for (int i = 0; i < along.Length; i++)
                    if (GooDown(road + way * along[i] + side * across[i] + Vector3.up * 4f, out var on))
                        yield return GooLay($"road {i + 1}", on.point, on.normal, Quaternion.Euler(0f, i * 25f - 30f, 0f) * way, radius[i], null,
                                            (uint)(i + 2));
                bool kerbed = GooKerb(road, way, out var kerb);
                Check("goosplats a kerb is found", kerbed);
                if (kerbed) yield return GooLay("kerb", kerb, Vector3.up, way, 1.3f, null, 8u);

                bool walled = GooHouse(road + way * 10f, out var foot, out var normal);
                Check("goosplats a house wall is found", walled);
                var face = walled ? Vector3.Cross(Vector3.up, normal).normalized : Vector3.right;
                if (walled)
                {
                    yield return GooLay("wall low", foot + face * -1.4f + Vector3.up * 1.2f, normal, -normal, 0.9f, null, 11u);
                    yield return GooLay("wall high", foot + face * 1.4f + Vector3.up * 2.4f, normal, -normal, 1.1f, null, 5u);
                    if (GooDown(foot - normal * 0.6f + Vector3.up * 20f, out var roof) && roof.point.y > foot.y + 2.5f)
                        yield return GooLay("roof edge", roof.point, roof.normal, -normal, 1.0f, null, 14u);
                    else Info("DATA goosplats no roof edge there");
                }

                var car = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                    .Where(v => v && v.gameObject.activeInHierarchy && PlainCar(v))
                    .OrderBy(v => (v.transform.position - road).sqrMagnitude).FirstOrDefault();
                Check("goosplats a parked car is found", car);
                if (car && Physics.Raycast(car.transform.position + Vector3.up * 8f, Vector3.down, out var top, 12f,
                                           LayerMask.GetMask("Vehicle", "DynamicObject"), QueryTriggerInteraction.Ignore))
                    yield return GooLay("car", top.point, top.normal, car.transform.forward, 1.0f, top.rigidbody, 6u);

                // Game height, the player in view.
                yield return GooShot("goosplats-road", road - way * 3f + side * 3.5f + Vector3.up * 2.6f, road + way * 9f);
                yield return GooShot("goosplats-wide", road - way * 10f + side * 9f + Vector3.up * 9f, road + way * 11f);
                Unpin();
                if (kerbed)
                {
                    GooPlace(kerb + way * 2.2f + Vector3.up * 1.2f, GooHeading(way));
                    yield return Wait(3f);
                    yield return GooShot("goosplats-kerb", kerb - way * 3f + side * 1.5f + Vector3.up * 2.2f, kerb);
                    Unpin();
                }
                Vector3 wallEye = default, wallLook = default;
                if (walled)
                {
                    GooPlace(foot + normal * 2f + face * 3f + Vector3.up * 1.2f, GooHeading(-normal));
                    yield return Wait(3f);
                    wallEye = foot + normal * 7f + face * 1.5f + Vector3.up * 2.4f;
                    wallLook = foot + Vector3.up * 1.8f;
                    yield return GooShot("goosplats-wall", wallEye, wallLook);
                    Unpin();
                }
                if (car)
                {
                    var at = car.transform.position;
                    var from = Quaternion.Euler(0f, GooHeading(car.transform.forward) + 45f, 0f) * Vector3.forward;
                    GooPlace(at + Quaternion.Euler(0f, -80f, 0f) * from * 3.5f + Vector3.up * 1.2f, GooHeading(-from));
                    yield return Wait(3f);
                    yield return GooShot("goosplats-car", at + from * 6f + Vector3.up * 3.2f, at + Vector3.up);
                    Unpin();
                }

                // One shape at three amounts, side by side; then the same shapes in both looks, side by side.
                float[] amounts = { 1f, 0.6f, 0.3f };
                for (int i = 0; i < 3; i++)
                    if (GooDown(road + way * (21f + i * 4f) + Vector3.up * 4f, out var on))
                        yield return GooLay($"amount {amounts[i]}", on.point, on.normal, way, 1.6f, null, 3u, amounts[i]);
                GooPlace(road + way * 27f - side * 3f + Vector3.up * 1.2f, GooHeading(way));
                yield return Wait(3f);
                yield return GooShot("goosplats-amounts", road + way * 25f + side * 8f + Vector3.up * 4.5f, road + way * 25f);
                Unpin();

                // A new view, so none of the first sixteen is taken away.
                GooView.Begin(new GooPlan(1234, GooSize.Small));
                var pair = new[] { road + way * 8f, road + way * 13f };
                for (int look = 0; look < 2; look++)
                    if (GooDown(pair[look] + Vector3.up * 4f, out var on))
                        yield return GooLay($"look {(look == 0 ? "A" : "B")}", on.point, on.normal, way, 1.8f, null, 7u, 1f, look);
                Vector3 looksEye = road + way * 10.5f + side * 6f + Vector3.up * 3.5f, looksAt = road + way * 10.5f;
                GooPlace(road + way * 10.5f - side * 3f + Vector3.up * 1.2f, GooHeading(side));
                yield return Wait(3f);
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
                yield return GooShot("goosplats-night-wide", road - way * 10f + side * 9f + Vector3.up * 9f, road + way * 11f, 2f);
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
