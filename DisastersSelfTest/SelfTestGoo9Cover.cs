// Part "goo9cover": the cover by distance (scratch/disasters/nuclear/plan-goo-9-landing.md 1.11), one Normal leak, about
// 7 minutes. Pictures goo9cover-1-plant, -2-out300, -3-city (the three that decide the amount), -4-street, and of objects
// (plan-goo-10 9) -5-car (a parked vehicle), -6-post (a lamp post), -7-kerb, -8-roof.
// The first four are taken twice from one camera: goo9cover-off-<name> smooth (MergeRules.Glint 0), goo9cover-<name> with
// the glints, as the build has it; each way has a "DATA goo9cover way" line. Also -4b-sun (the street towards the sun),
// -4c-slant (100 m up), -9-pad (the helipad's hillside from 34 m). After each of the first three the drawn green with
// 0.8 and 0.6 of the amounts ("DATA goo9cover amount"), for setting the curve.
// Each step ends with one "DATA goo9cover <step> yes|no <facts>" line.
#if !NET6_0_OR_GREATER
using System;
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
        // The plant's yard, the height of its gate.
        private static readonly Vector3 Goo9Plant = new Vector3((float)GooPlan.PlantX, 74f, (float)GooPlan.PlantZ);

        private static readonly double _goo9Glint = MergeRules.Glint;

        private void Goo9Say(string step, bool yes, string facts)
        {
            Info($"DATA goo9cover {step} {(yes ? "yes" : "no")} {facts}");
            Check($"goo9cover {step}", yes, facts);
        }

        private IEnumerator Goo9CoverSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo9cover the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            double rate = GooClean.Rate;
            HookLog(null);
            var lines = GooHear(out var stop);
            try
            {
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                GooClean.Rate = 0;
                GooEvent.Stop(false);
                // The places for the pictures of objects are kept near the city.
                GooCover.Watch = City;
                yield return Teleport(GooFire);
                Puddles.Clear();
                var player = Net.LocalPlayers[0];
                yield return Until(() => !GooEvent.Live && GooEvent.Refusal(player) == null, 30f);
                Disasters.Cost.Reset();
                GooSlow.Reset();
                if (!GooEvent.Summon(player, GooSize.Normal, 4321u)) { Goo9Say("leak", false, "no leak: " + GooEvent.LastRefusal); yield break; }
                var tail = new Outcome();
                yield return Until(() => GooEvent.Live && GooEvent.Phase >= GooPhase.Tail, 300f, tail);
                yield return Wait(15f);
                Info($"DATA goo9cover before the tail: goo worst {Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo):F2} ms, looking {GooCover.LookWorst:F2}, " +
                     $"emit {GooCover.MsWorst:F2}, far survey {GooCover.FarSurveyWorst:F2} ms");
                Info($"DATA goo9cover before the tail: {GooSlow.Report()}");
                Goo9Say("leak", tail.Ok && GooCover.Rules != null, $"tail {tail.Ok}, {GooCover.Since:F0} s since the blow; {GooEvent.Debug()}");

                var out_ = Goo23Flat(City - Goo9Plant).normalized;
                float cityAway = Goo23Flat(City - Goo9Plant).magnitude;
                Info($"DATA goo9cover city {City} is {cityAway:F0} m from the plant");
                // 180 m up and 60 degrees down: the middle of the view is 104 m ahead.
                var high = Vector3.up * 180f;
                yield return Goo9Picture("1-plant", GooGate, Goo9Plant + out_ * 104f + high, Goo9Plant, Goo9Plant, 150f);
                Goo9Say("tiles", GooPool.CoverTiles > 300, $"{GooPool.CoverTiles} cover tiles over the plant");
                // The owner's amounts are drawn green: 70 % at the plant, 50 in the bank area, 20 to 30 beyond. These count
                // pieces, which is about 10 points less than what is drawn: wide limits both ways, against bare and carpet.
                Goo9Share("share-plant", Goo9Plant, 150f, 45, 75);
                Info($"DATA goo9cover plant sites: {GooPool.SiteEnds(Goo9Plant, 150f)}");
                yield return Goo9Amounts("1-plant", Goo9Plant, 150f);

                var away = Goo9Plant + out_ * 300f;
                yield return Goo9Picture("2-out300", OnGround(away + out_ * 104f), away + high, away + out_ * 104f, away + out_ * 40f, 70f);
                Goo9Share("share-300", away + out_ * 40f, 70f, 35, 70);
                var padSpeck = Goo9Seen(0.195f, 0.31f);
                yield return Goo9OldGlow("2-out300");
                yield return Goo9Amounts("2-out300", away + out_ * 40f, 70f);

                yield return Goo9Picture("3-city", City, City - out_ * 104f + high, City, City, 150f);
                Goo9Share("share-city", City, 150f, 25, 60);
                yield return Goo9Amounts("3-city", City, 150f);

                var street = OnGround(City);
                Vector3 open = Vector3.forward, sun = Vector3.zero;
                var toSun = RenderSettings.sun ? Goo23Flat(-RenderSettings.sun.transform.forward).normalized : Vector3.forward;
                float widest = -1f, sunniest = -2f;
                for (int a = 0; a < 360; a += 30)
                {
                    var way = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                    float free = Physics.Raycast(street + Vector3.up * 1.9f, way, out var wall, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                        ? wall.distance : 60f;
                    // The open way nearest the sun's.
                    if (free >= 25f && Vector3.Dot(way, toSun) > sunniest) { sun = way; sunniest = Vector3.Dot(way, toSun); }
                    if (free <= widest) continue;
                    open = way;
                    widest = free;
                }
                Info($"DATA goo9cover street at {street}, open {widest:F0} m");
                yield return Goo9Picture("4-street", street - open * 3f, street + Vector3.up * 1.9f, street + open * 14f + Vector3.up * 0.3f, street, 20f);
                yield return Goo9OldGlow("4-street");

                // Along the street with the sun in front: the wet near look and where it turns matt.
                if (sun == Vector3.zero) sun = open;
                Info($"DATA goo9cover the sun picture looks {Vector3.Angle(sun, toSun):F0} degrees off the sun's way");
                yield return Goo9Picture("4b-sun", street - sun * 3f, street + Vector3.up * 1.9f, street + sun * 14f + Vector3.up * 0.3f);
                // From 100 m up at a slant: 80 to 190 m off, where fine tiles end and the ovals begin.
                yield return Goo9Picture("4c-slant", street, street - open * 60f + Vector3.up * 100f, street + open * 40f);
                // The hillside by the helipad from 34 m (run meta2's rows of light dashes; the near look).
                if (padSpeck != Vector3.zero) yield return Goo9Picture("9-pad", padSpeck, padSpeck + new Vector3(6f, 34f, -6f), padSpeck);

                yield return Goo9Car(street);
                yield return Goo9Post(street);
                yield return Goo9Place("7-kerb", GooCover.Kerb, 6f, 2f);
                yield return Goo9Place("8-roof", GooCover.Roof, 8f, 3f);
                Info($"DATA goo9cover rays hit back faces {Physics.queriesHitBackfaces}");
                Unpin();

                var goo = Disasters.Cost.Of(Disasters.Cost.Slot.Goo);
                Info($"DATA goo9cover cost: goo mean {goo.Ms / Math.Max(1, goo.Calls):F3} ms, worst {Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo):F2} ms " +
                     $"(limit 4 ms), worst looking {GooCover.LookWorst:F2} ms, worst emit {GooCover.MsWorst:F2} ms, worst far survey {GooCover.FarSurveyWorst:F2} ms");
                Info($"DATA goo9cover {GooSlow.Report()}");
                Info($"DATA goo9cover {GooCover.Report()}");
                Info($"DATA goo9cover {GooPool.Report()}");

                Engine.StopAll();
                var cleared = new Outcome();
                yield return Until(() => GooPool.Tiles == 0 && GooPool.FarTiles == 0, 6f, cleared);
                Goo9Say("stop", cleared.Ok && Puddles.Count == 0,
                        $"{GooPool.Tiles} tiles, {GooPool.FarTiles} far tiles, {Puddles.Count} puddles after {cleared.Seconds:F1} s");
                Check("goo9cover the cover did not stop", !lines.Any(l => l.Contains("the goo's cover stops") || l.Contains("pools stop")));
                Check("goo9cover no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                stop();
                GooClean.Rate = rate;
                MergeRules.Glint = _goo9Glint;
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // The same camera with the splats' own glow, which the cover had before: a pair for goo9cover-<name>.
        private IEnumerator Goo9OldGlow(string name)
        {
            float glow = GooCover.Glow, body = GooCover.Body, rim = GooCover.Rim;
            Info($"DATA goo9cover glow {name}: new {glow:F2} x emission, body {body:F2}, rim {rim:F2}; old 1.00, 0.36, 1.00");
            GooCover.Glow = 1f;
            GooCover.Body = 0.36f;
            GooCover.Rim = 1f;
            GooPool.CoverGlow();
            yield return Wait(1f);
            yield return PinnedShot("goo9cover-old-" + name);
            GooCover.Glow = glow;
            GooCover.Body = body;
            GooCover.Rim = rim;
            GooPool.CoverGlow();
            yield return Wait(1f);
        }

        // The nearest parked road vehicle to the city that stands on the street and is seen from the open.
        private IEnumerator Goo9Car(Vector3 street)
        {
            var parked = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && !Aircraft.Is(v) && !Candidates.Occupied(v) && !Candidates.TrafficDriver(v))
                .OrderBy(v => (v.transform.position - street).sqrMagnitude).Take(60);
            foreach (var car in parked)
            {
                var at = car.transform.position;
                if (Goo23Flat(at - street).magnitude > 150f || !Goo9OnStreet(at)) continue;
                if (!Goo9Eye(car.transform, at + Vector3.up, 7f, out var eye)) continue;
                Info($"DATA goo9cover car {car.name} at {at}");
                yield return Goo9Picture("5-car", Goo9Behind(eye, at), eye, at + Vector3.up * 0.4f);
                yield break;
            }
            Info("DATA goo9cover picture 5-car skipped: no parked vehicle in the open within 150 m of the city");
        }

        // The nearest lamp post to the city that stands on the street and is seen from the open.
        private IEnumerator Goo9Post(Vector3 street)
        {
            var posts = UnityEngine.Object.FindObjectsOfType<Transform>()
                .Where(p => p.name.Replace(" ", "").StartsWith("LampPost", StringComparison.OrdinalIgnoreCase)
                            && Goo23Flat(p.position - street).magnitude < 150f)
                .OrderBy(p => (p.position - street).sqrMagnitude).Take(60);
            foreach (var post in posts)
            {
                var parts = post.GetComponentsInChildren<Renderer>();
                if (parts.Length == 0) continue;
                var box = parts[0].bounds;
                foreach (var part in parts) box.Encapsulate(part.bounds);
                var foot = new Vector3(post.position.x, box.min.y, post.position.z);
                if (box.size.y < 3f || !Goo9OnStreet(foot)) continue;
                if (!Goo9Eye(post, foot + Vector3.up * 1.5f, 8f, out var eye)) continue;
                Info($"DATA goo9cover post {post.name} at {foot}, {box.size.y:F1} m high");
                yield return Goo9Picture("6-post", Goo9Behind(eye, foot), eye, foot + Vector3.up * 1.2f);
                yield break;
            }
            Info("DATA goo9cover picture 6-post skipped: no lamp post in the open within 150 m of the city");
        }

        // What the first camera sees at a place of its picture (from the left, from below).
        private static Vector3 Goo9Seen(float x, float y)
        {
            var camera = ModCameras.All[0].Camera;
            return Physics.Raycast(camera.ViewportPointToRay(new Vector3(x, y, 0f)), out var hit, 900f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                ? hit.point : Vector3.zero;
        }

        // The drawn green round a place with less of the amounts: the pieces are those of the full amount that stay.
        private IEnumerator Goo9Amounts(string name, Vector3 middle, float radius)
        {
            double near = CoverRules.Near, end = CoverRules.End;
            foreach (double by in new[] { 0.8, 0.6 })
            {
                CoverRules.Near = near * by;
                CoverRules.End = end * by;
                GooPool.CoverAllDirty();
                yield return Until(() => GooPool.CoverPending() == 0, 60f);
                Goo9Drawn(middle, radius, out _, out _, out _, out int green, out int known);
                Info($"DATA goo9cover amount {name} x{by:F1}: sites {GooCover.Rules.Share(CoverRules.Distance(middle.x, middle.z)):F2}, drawn green {green} of {known}");
            }
            CoverRules.Near = near;
            CoverRules.End = end;
            GooPool.CoverAllDirty();
            yield return Until(() => GooPool.CoverPending() == 0, 60f);
        }

        // On the ground, not on a roof or a floor above it.
        private static bool Goo9OnStreet(Vector3 at) =>
            Disasters.Ground.Terrain(at.x, at.z, out var ground) && Math.Abs(at.y - ground) < 1.5;

        // A camera place so far from the thing and 2.5 m over its foot, under the open sky, over the street, with a clear line.
        private static bool Goo9Eye(Transform shown, Vector3 look, float away, out Vector3 eye)
        {
            var targets = new[] { look };
            for (int turn = 0; turn < 360; turn += 30)
            {
                eye = look + Quaternion.Euler(0f, turn, 0f) * Vector3.forward * away + Vector3.up * 1.5f;
                if (!Physics.Raycast(eye, Vector3.up, 200f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                    && Physics.Raycast(eye, Vector3.down, out var under, 6f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                    && Goo9OnStreet(under.point) && GooSees(eye, shown, targets))
                    return true;
            }
            eye = default;
            return false;
        }

        // Where the player stands for a picture: behind the camera.
        private static Vector3 Goo9Behind(Vector3 eye, Vector3 look) => OnGround(eye + Goo23Flat(eye - look).normalized * 3f);

        // A place the looking kept, so far from it flat and so high over it.
        private IEnumerator Goo9Place(string name, int kind, float away, float up)
        {
            if (!GooCover.Has[kind])
            {
                Info($"DATA goo9cover picture {name} skipped: no such place was met near the city");
                yield break;
            }
            var at = GooCover.Kept[kind];
            var eye = GooEye(at + new Vector3(0.71f * away, up, 0.71f * away), null, at + Vector3.up * 0.4f);
            Info($"DATA goo9cover place {name} at {at}");
            yield return Goo9Picture(name, at, eye, at);
        }

        // The player stands under what is looked at, so that its chunks are there; the picture once no tile is owed for 2 s.
        // With a radius: twice, the domes and then merged, counted round the middle given.
        private IEnumerator Goo9Picture(string name, Vector3 stand, Vector3 eye, Vector3 look, Vector3 middle = default, float radius = 0f)
        {
            Unpin();
            GooPlace(stand + Vector3.up * 1.5f, GooHeading(Goo23Flat(look - eye).normalized));
            yield return Wait(4f);
            yield return Pin(eye, look);
            float from = Time.realtimeSinceStartup, quiet = from;
            int made = GooCover.Made, far = GooCover.FarMade;
            while (Time.realtimeSinceStartup - from < 90f && (Time.realtimeSinceStartup - quiet < 2f || Time.realtimeSinceStartup - from < 6f))
            {
                yield return null;
                if (GooPool.CoverPending() == 0 && made == GooCover.Made && far == GooCover.FarMade) continue;
                made = GooCover.Made;
                far = GooCover.FarMade;
                quiet = Time.realtimeSinceStartup;
            }
            Info($"DATA goo9cover picture {name}: waited {Time.realtimeSinceStartup - from:F0} s, {GooPool.CoverPending()} still owed, " +
                 $"{GooPool.CoverTiles} near tiles, {GooPool.FarTiles} far, {GooCover.Since:F0} s since the blow, eye {eye}, " +
                 $"goo worst so far {Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo):F2} ms, looking {GooCover.LookWorst:F2}, emit {GooCover.MsWorst:F2}");
            yield return Wait(1.5f);
            if (radius <= 0f)
            {
                yield return PinnedShot("goo9cover-" + name);
                yield break;
            }
            yield return Goo9Way(name, false, middle, radius);
            yield return Goo9Way(name, true, middle, radius);
        }

        // Every tile drawn again one way, what that took and what it made, and the picture.
        private IEnumerator Goo9Way(string name, bool merge, Vector3 middle, float radius)
        {
            // Smooth, then with the glints (the argument's name is an older pair's).
            MergeRules.Glint = merge ? _goo9Glint : 0;
            GooPool.CoverAllDirty();
            MergeRules.Given = MergeRules.Balls = 0;
            int emits = GooCover.Emits;
            double sum = GooCover.MsSum, worst = GooCover.MsWorst;
            GooCover.MsWorst = 0;
            float from = Time.realtimeSinceStartup;
            var drawn = new Outcome();
            yield return Until(() => GooPool.CoverPending() == 0, 60f, drawn);
            int n = GooCover.Emits - emits;
            double mean = n > 0 ? (GooCover.MsSum - sum) / n : 0, most = GooCover.MsWorst;
            GooCover.MsWorst = Math.Max(worst, most);
            float took = Time.realtimeSinceStartup - from;
            yield return Wait(1f);
            Goo9Drawn(middle, radius, out int meshes, out long vertices, out long triangles, out int green, out int known);
            Info($"DATA goo9cover way {name} {(merge ? "glints" : "smooth")}: {MergeRules.Given} pieces as {MergeRules.Balls} balls, {n} emits in {took:F1} s, mean {mean:F3} ms, worst {most:F2} ms; " +
                 $"{meshes} near meshes, {vertices} vertices, {triangles} triangles; drawn green {green} of {known} points " +
                 $"({(known > 0 ? 100.0 * green / known : 0):F0} %); layers dropped {MergeRules.Dropped}, overruns {MergeRules.Overruns}; " +
                 $"{GooPool.CoverPending()} still owed");
            yield return PinnedShot((merge ? "goo9cover-" : "goo9cover-off-") + name);
        }

        // What the near meshes hold, and of 200 seeded points as Goo9Share's how many lie under one of their triangles.
        private static void Goo9Drawn(Vector3 middle, float radius, out int meshes, out long vertices, out long triangles,
                                      out int green, out int known)
        {
            meshes = green = known = 0;
            vertices = triangles = 0;
            var all = UnityEngine.Object.FindObjectsOfType<MeshFilter>()
                .Where(f => f.sharedMesh && f.sharedMesh.name == "Disasters cover" && f.gameObject.activeInHierarchy)
                .Select(f => (at: f.transform.position, box: f.sharedMesh.bounds, points: f.sharedMesh.vertices, corners: f.sharedMesh.triangles))
                .ToArray();
            foreach (var m in all)
            {
                meshes++;
                vertices += m.points.Length;
                triangles += m.corners.Length / 3;
            }
            var random = new System.Random(20261229);
            for (int tried = 0; known < 200 && tried < 1200; tried++)
            {
                double a = random.NextDouble() * 2 * Math.PI, r = radius * Math.Sqrt(random.NextDouble());
                var from = new Vector3((float)(middle.x + r * Math.Cos(a)), 600f, (float)(middle.z + r * Math.Sin(a)));
                if (!Physics.Raycast(from, Vector3.down, out var hit, 700f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                if (!GooPool.CoverKnows(hit.point)) continue;
                known++;
                if (all.Any(m => Goo9Covers(m.points, m.corners, hit.point - m.at, m.box))) green++;
            }
        }

        // A triangle of the mesh lies over or just under the point, seen from above.
        private static bool Goo9Covers(Vector3[] points, int[] corners, Vector3 p, Bounds box)
        {
            if (p.x < box.min.x || p.x > box.max.x || p.z < box.min.z || p.z > box.max.z) return false;
            for (int t = 0; t < corners.Length; t += 3)
            {
                Vector3 a = points[corners[t]], b = points[corners[t + 1]], c = points[corners[t + 2]];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-6f) continue;
                float l = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.z - c.z)) / d,
                    m = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.z - c.z)) / d;
                if (l < 0f || m < 0f || l + m > 1f) continue;
                if (Mathf.Abs(l * a.y + m * b.y + (1f - l - m) * c.y - p.y) < 0.8f) return true;
            }
            return false;
        }

        // Of 200 seeded points on solid ground or roofs where a near tile has looked, how many are under the cover.
        private void Goo9Share(string step, Vector3 middle, float radius, int want, int most)
        {
            var random = new System.Random(20261229);
            int tried = 0, known = 0, green = 0;
            while (known < 200 && tried++ < 1200)
            {
                double a = random.NextDouble() * 2 * Math.PI, r = radius * Math.Sqrt(random.NextDouble());
                var from = new Vector3((float)(middle.x + r * Math.Cos(a)), 600f, (float)(middle.z + r * Math.Sin(a)));
                if (!Physics.Raycast(from, Vector3.down, out var hit, 700f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) continue;
                if (!GooPool.CoverKnows(hit.point)) continue;
                known++;
                if (GooPool.CoverAt(hit.point, false)) green++;
            }
            double share = known > 0 ? 100.0 * green / known : 0;
            Goo9Say(step, known >= 100 && share >= want && share <= most, $"{green} of {known} points green ({share:F0} %, want {want} to {most}), {tried} tried");
        }
    }
}
#endif
