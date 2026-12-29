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

                // The fullest wall near street height with a building facing it and room along it.
                var wall = places[0];
                var along = Vector3.Cross(wall.Normal, Vector3.up);
                var street = OnGround(wall.At + wall.Normal * 6f);
                float best = -1f;
                foreach (var one in places.Take(60))
                {
                    var from = OnGround(one.At + one.Normal * 2f) + Vector3.up * 1.9f;
                    if (from.y > one.At.y + 6f) continue;
                    if (!Physics.Raycast(from, one.Normal, out var facing, 30f, LayerMask.GetMask("Building", "World", "WorldLarge"), QueryTriggerInteraction.Ignore)
                        || facing.distance < 4f) continue;
                    var mid = from + one.Normal * (facing.distance * 0.5f);
                    var side = Vector3.Cross(one.Normal, Vector3.up);
                    float ahead = Goo14Free(mid, side), behind = Goo14Free(mid, -side);
                    // Not from under an arcade's roof: the camera and what it stands on are under open sky.
                    var stand = OnGround(mid);
                    var back = ahead >= behind ? side : -side;
                    if (!Goo14Sky(stand + Vector3.up * 1.9f) || !Goo14Sky(OnGround(stand - back * 6f) + Vector3.up * 1.9f)) continue;
                    float score = Mathf.Min(40f, Mathf.Max(ahead, behind)) + one.Pieces;
                    if (score <= best) continue;
                    best = score;
                    wall = one;
                    along = ahead >= behind ? side : -side;
                    street = OnGround(mid);
                }
                Info($"DATA goo14walls street: wall at {wall.At}, normal {wall.Normal}, {wall.Pieces} pieces, street {street}, facing pair {(best >= 0f)}");
                yield return Goo14Picture("1-street", street - along * 6f, street - along * 6f + Vector3.up * 1.9f, street + along * 12f + Vector3.up * 3f);
                Info($"DATA goo14walls street {GooPool.WallPieces(wall.At)}");

                // Where the chosen wall ends.
                Goo14Corner(wall.At, wall.Normal, out var corner, out var out_);
                if (Goo14CornerEye(corner, wall.Normal, out_, out var cornerEye))
                {
                    Info($"DATA goo14walls corner at {corner}, eye {cornerEye}");
                    yield return Goo14Picture("2-corner", cornerEye, cornerEye, corner);
                }
                else Info("DATA goo14walls picture 2-corner skipped: no eye under open sky sees the corner");

                if (Goo14RoofEdge(out var edge, out var edgeEye, out var angle))
                {
                    Info($"DATA goo14walls roof edge at {edge}, eye {edgeEye}, {angle:F0} degrees up, {GooWalls.Curtains} curtains");
                    yield return Goo14Picture("3-roofedge", edgeEye, edgeEye, edge + Vector3.down * 1f);
                }
                else Info($"DATA goo14walls picture 3-roofedge skipped: no curtain with open ground in front of it ({GooWalls.Curtains} curtains)");

                var away = Goo23Flat(City - Goo9Plant).normalized;
                yield return Goo14Picture("4-bank-slant", centre, City - away * 120f + Vector3.up * 90f, City);

                var farEye = street - along * 140f;
                farEye.y = Mathf.Max(OnGround(farEye).y, street.y) + 2f;
                for (int i = 0; i < 6 && Physics.Linecast(farEye, street + Vector3.up * 3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore); i++)
                    farEye.y += 8f;
                Info($"DATA goo14walls far eye {farEye}, {Vector3.Distance(farEye, street):F0} m from the street");
                yield return Goo14Picture("5-far", street, farEye, street + Vector3.up * 3f);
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

        // Along the wall until a ray at it misses or its depth jumps: the nearer of the two ends.
        private static void Goo14Corner(Vector3 at, Vector3 normal, out Vector3 corner, out Vector3 out_)
        {
            var side = Vector3.Cross(normal, Vector3.up);
            corner = at;
            out_ = side;
            float nearest = float.MaxValue;
            foreach (var way in new[] { side, -side })
            {
                var last = at;
                for (float s = 0f; s <= 30f; s += 0.5f)
                {
                    if (!Physics.Raycast(at + way * s + normal * 1.5f, -normal, out var hit, 2.5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                    {
                        if (s < nearest) { nearest = s; corner = last; out_ = way; }
                        break;
                    }
                    last = hit.point;
                }
            }
        }

        private static bool Goo14Sky(Vector3 from) =>
            !Physics.Raycast(from, Vector3.up, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);

        // About 12 m out from the corner, under open sky, with the corner in sight.
        private static bool Goo14CornerEye(Vector3 corner, Vector3 normal, Vector3 out_, out Vector3 eye)
        {
            foreach (float away in new[] { 12f, 9f, 16f })
                foreach (float turn in new[] { 1f, 0.5f, 2f })
                {
                    eye = corner + (normal + out_ * turn).normalized * away;
                    eye.y = OnGround(eye).y + 2.5f;
                    if (eye.y > corner.y + 6f) eye.y = corner.y + 1f;
                    if (Goo14Sky(eye) && !Physics.Linecast(eye, corner + (normal + out_) * 0.6f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                        return true;
                }
            eye = default;
            return false;
        }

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
