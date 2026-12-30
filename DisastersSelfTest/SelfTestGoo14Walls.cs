// Part "goo14walls": the cover on walls (scratch/disasters/nuclear/plan-goo-14-walls.md 7), one Normal leak, about 8 minutes.
// Pictures goo9cover-walls-1-street, -2-corner, -3-roofedge, -4-bank-slant, -5-far, then SelfTestGoo14Mop.cs's
// -6-mop-before/-after and -7-hose-before/-after. "DATA goo14walls" lines carry
// GooWalls.Report() (with the probes' hits by layer), the street's nearest panel and which way the wall sheets face.
#if !NET6_0_OR_GREATER
using System.Collections;
using System.Linq;
using Disasters;
using Disasters.Goo;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private IEnumerator Goo14WallsSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo14walls the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            double rate = GooClean.Rate;
            bool also = GooWalls.AlsoWorld;
            HookLog(null);
            var lines = GooHear(out var stop);
            try
            {
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                GooClean.Rate = 0;
                GooEvent.Stop(false);
                GooCover.Watch = City;
                yield return Teleport(GooFire);
                Puddles.Clear();
                var player = Net.LocalPlayers[0];
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);
                Disasters.Cost.Reset();
                GooSlow.Reset();
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Check("goo14walls leak", false, GooEvent.LastRefusal); yield break; }
                var tail = new Outcome();
                yield return Until(() => GooEvent.Live && GooEvent.Phase >= GooPhase.Tail, 300f, tail);
                yield return Wait(15f);
                Check("goo14walls leak", tail.Ok && GooCover.Rules != null, $"tail {tail.Ok}, {GooCover.Since:F0} s since the blow");

                // A first look round the city, so that its walls are there to choose the places from.
                var centre = OnGround(City);
                yield return Goo9Picture("walls-0-city", centre, centre + new Vector3(0f, 45f, -45f), centre);
                Info($"DATA goo14walls city: {GooWalls.Report()}");
                var places = GooPool.WallPlaces(City, 150f);
                if (places.Count == 0)
                {
                    // Walls may be on World: once more with those too.
                    GooWalls.AlsoWorld = true;
                    GooPool.WallRedo();
                    yield return Goo9Picture("walls-0-city-world", centre, centre + new Vector3(0f, 45f, -45f), centre);
                    Info($"DATA goo14walls city, World too: {GooWalls.Report()}");
                    places = GooPool.WallPlaces(City, 150f);
                }
                Check("goo14walls walls near the city have goo", places.Count > 0, $"{places.Count} drawn panels within 150 m");
                if (places.Count == 0) yield break;

                // Two open street-level eyes, looking along a street at fronts 15 to 40 m off: the nearest to the centre, and
                // the next one at least 50 m from it. Chosen by the street, not by the goo.
                bool first = Goo14StreetEye(City, 140f, default, out var street, out var along);
                Check("goo14walls an open street eye in the city", first, first ? $"{street}, looking {along}" : "none within 140 m");
                if (!first)
                {
                    street = centre;
                    along = Vector3.forward;
                }
                Info($"DATA goo14walls street: stand {street}, way {along}");
                yield return Goo14Picture("1-street", street, street + Vector3.up * 1.9f, street + along * 25f + Vector3.up * 5f);
                Info($"DATA goo14walls street {GooPool.WallPieces(street + along * 20f)}");
                if (Goo14StreetEye(City, 140f, street, out var street2, out var along2))
                {
                    Info($"DATA goo14walls second street: stand {street2}, way {along2}");
                    yield return Goo14Picture("2-street", street2, street2 + Vector3.up * 1.9f, street2 + along2 * 25f + Vector3.up * 5f);
                }
                else Info("DATA goo14walls picture 2-street skipped: no second open street eye");

                if (Goo14RoofEdge(out var edge, out var edgeEye, out var angle))
                {
                    Info($"DATA goo14walls roof edge at {edge}, eye {edgeEye}, {angle:F0} degrees up, {GooWalls.Curtains} curtains");
                    yield return Goo14Picture("3-roofedge", edgeEye, edgeEye, edge + Vector3.down * 1f);
                }
                else Info($"DATA goo14walls picture 3-roofedge skipped: no curtain with open ground in front of it ({GooWalls.Curtains} curtains)");

                var away = Goo23Flat(City - Goo9Plant).normalized;
                yield return Goo14Picture("4-bank-slant", centre, City - away * 120f + Vector3.up * 90f, City);

                // The first street from a low slant: the walls on both sides with the ground between.
                var low = street - along * 45f + Vector3.up * 38f;
                yield return Goo14Picture("5-slant-low", street, low, street + along * 25f + Vector3.up * 4f);
                Unpin();

                var goo = Disasters.Cost.Of(Disasters.Cost.Slot.Goo);
                Info($"DATA goo14walls cost: goo mean {goo.Ms / System.Math.Max(1, goo.Calls):F3} ms, worst {Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo):F2} ms, " +
                     $"worst looking {GooCover.LookWorst:F2} ms, worst wall emit {GooWalls.MsWorst:F2} ms");
                Info($"DATA goo14walls {GooSlow.Report()}");
                Info($"DATA goo14walls {GooCover.Report()}");
                Info($"DATA goo14walls {GooWalls.Report()}");

                yield return Goo14MopAndHose(centre);

                Engine.StopAll();
                var cleared = new Outcome();
                yield return Until(() => GooPool.Tiles == 0 && GooPool.FarTiles == 0 && GooWalls.Panels == 0, 6f, cleared);
                Check("goo14walls all gone after the stop", cleared.Ok, $"{GooPool.Tiles} tiles, {GooWalls.Panels} panels");
                Check("goo14walls the cover did not stop", !lines.Any(l => l.Contains("the goo's cover stops") || l.Contains("pools stop")));
                Check("goo14walls no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                stop();
                GooClean.Rate = rate;
                GooWalls.AlsoWorld = also;
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        private static float Goo14Free(Vector3 from, Vector3 way) =>
            Physics.Raycast(from, way, out var hit, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore) ? hit.distance : 60f;

        private IEnumerator Goo14Picture(string name, Vector3 stand, Vector3 eye, Vector3 look)
        {
            yield return Goo9Picture("walls-" + name, OnGround(stand), eye, look);
            Info($"DATA goo14walls {name}: {GooWalls.Report()}");
            Goo14Facing(name, eye);
        }

        // Of the wall sheets near the camera, how many triangles face out of their wall (mesh +y) and how many into it.
        private void Goo14Facing(string name, Vector3 eye)
        {
            long outward = 0, inward = 0;
            int meshes = 0;
            foreach (var f in Object.FindObjectsOfType<MeshFilter>())
            {
                if (!f.sharedMesh || f.sharedMesh.name != "Disasters cover wall" || !f.gameObject.activeInHierarchy) continue;
                if ((f.transform.TransformPoint(f.sharedMesh.bounds.center) - eye).sqrMagnitude > 60f * 60f) continue;
                meshes++;
                var points = f.sharedMesh.vertices;
                var corners = f.sharedMesh.triangles;
                for (int t = 0; t < corners.Length; t += 3)
                {
                    Vector3 a = points[corners[t]], b = points[corners[t + 1]], c = points[corners[t + 2]];
                    float y = Vector3.Cross(b - a, c - a).y;
                    if (y > 1e-6f) outward++;
                    else if (y < -1e-6f) inward++;
                }
            }
            Info($"DATA goo14walls {name}: {meshes} wall meshes within 60 m, triangles facing out {outward}, in {inward}");
        }

        private static bool Goo14Sky(Vector3 from) =>
            !Physics.Raycast(from, Vector3.up, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);

        // An open street-level eye near a place: on the ground and not on a roof, under open sky there and ahead, 35 m free
        // along its way, and building fronts 12 to 45 m off on both sides of the view. The nearest such to the middle; with
        // <paramref name="not"/>, the nearest at least 50 m from that one.
        private static bool Goo14StreetEye(Vector3 middle, float radius, Vector3 not, out Vector3 stand, out Vector3 way)
        {
            stand = way = default;
            int building = LayerMask.NameToLayer("Building"), fronts = LayerMask.GetMask("Building", "World", "WorldLarge");
            float level = OnGround(middle).y, best = float.MaxValue;
            for (float x = -radius; x <= radius; x += 8f)
                for (float z = -radius; z <= radius; z += 8f)
                {
                    float away = Mathf.Sqrt(x * x + z * z);
                    if (away > radius || away >= best) continue;
                    var from = new Vector3(middle.x + x, level + 150f, middle.z + z);
                    if (not != default && Goo23Flat(from - not).magnitude < 50f) continue;
                    if (!Physics.Raycast(from, Vector3.down, out var ground, 300f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                    if (ground.collider.gameObject.layer == building || Mathf.Abs(ground.point.y - level) > 8f || ground.normal.y < 0.95f) continue;
                    var eye = ground.point + Vector3.up * 1.9f;
                    for (int turn = 0; turn < 8; turn++)
                    {
                        var ahead = Quaternion.Euler(0f, 45f * turn, 0f) * Vector3.forward;
                        if (Goo14Free(eye, ahead) < 35f) continue;
                        if (!Goo14Sky(eye + ahead * 8f) || !Goo14Sky(eye + ahead * 16f)) continue;
                        bool left = false, right = false;
                        foreach (float angle in new[] { 25f, 40f, 55f })
                        {
                            left |= Goo14Front(eye, Quaternion.Euler(0f, -angle, 0f) * ahead, fronts);
                            right |= Goo14Front(eye, Quaternion.Euler(0f, angle, 0f) * ahead, fronts);
                        }
                        if (!left || !right) continue;
                        best = away;
                        stand = ground.point;
                        way = ahead;
                        break;
                    }
                }
            return best < float.MaxValue;
        }

        private static bool Goo14Front(Vector3 eye, Vector3 way, int mask) =>
            Physics.Raycast(eye + Vector3.up * 2f, way, out var hit, 45f, mask, QueryTriggerInteraction.Ignore) && hit.distance >= 12f
            && Mathf.Abs(hit.normal.y) < 0.35f;

        // A curtain near the city seen from the street about 12 m out, looking up at about 35 degrees; the camera under open sky.
        private static bool Goo14RoofEdge(out Vector3 edge, out Vector3 eye, out float angle)
        {
            edge = eye = default;
            angle = 0f;
            float best = float.MaxValue;
            foreach (var one in GooPool.CurtainPlaces(City, 180f))
            {
                var out_ = one.Top + one.Normal * 12f;
                if (!Physics.Raycast(out_ + Vector3.up, Vector3.down, out var under, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                var from = under.point + Vector3.up * 1.9f;
                float up = Mathf.Atan2(one.Top.y - from.y, 12f) * Mathf.Rad2Deg, score = Mathf.Abs(up - 35f);
                if (score >= best || up < 15f || up > 55f || !Goo14Sky(from)) continue;
                if (Physics.Linecast(from, one.Top + one.Normal * 0.6f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                best = score;
                edge = one.Top;
                eye = from;
                angle = up;
            }
            return eye != default;
        }
    }
}
#endif
