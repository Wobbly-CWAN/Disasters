// Part "goo20drive": the workers and the cars (scratch/disasters/nuclear/goocover/fix-10.md, without its section 4), one Normal
// leak, about 6 minutes. A plain car driven at 15 m/s along a city street: nothing made or first drawn ahead of it, a worker
// steps aside, a hit keeps the speed, one walked into on foot still stops the player. Pictures goo20drive-air and -lying;
// "DATA goo20drive" lines carry the numbers. Test only, never in the mod.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Goo;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const float Goo20Pace = 15f, Goo20End = -185f;
        private static readonly Vector3 Goo20Start = new Vector3(-335f, 0f, -340f);

        private readonly List<Vector3> _goo20Track = new List<Vector3>();
        private Vector3 _goo20From, _goo20Aim;

        private IEnumerator Goo20DriveSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo20drive the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            double rate = GooClean.Rate;
            PatchGroup patch = null;
            try
            {
                patch = ModPatches.Group(this, "test goo20drive keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goo20drive the input patch applies", patch.Active, patch.Error);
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
                if (!RoadCache.Nearest(Goo20Start, 30f, out _goo20From)) { Check("goo20drive a street to drive", false, "no road point within 30 m"); yield break; }
                yield return Goo20Far();
                yield return Board(_goo20From, Vector3.forward);
                if (!_driven) yield break;
                Info($"DATA goo20drive street from {_goo20From}: {GooSites.Standing.Count} sites, {GooCrew.Count} workers, {GooTrucks.Count} engines");

                yield return Goo20Measured();
                yield return Goo20Aside();
                yield return Goo20Hits();
                yield return Goo20Pictures();
                if (Presser.IsSeated == true && _driven) _driven.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Wait(3f);
                _driven = null;
                yield return Goo20OnFoot();
                Info($"DATA goo20drive {GooSites.Report()}");
            }
            finally
            {
                KeysOf(0).Stick = 0f;
                GooCrew.NoDodge = false;
                Unpin();
                GooClean.Rate = rate;
                GooEvent.Stop(false);
                patch?.Harmony.UnpatchSelf();
            }
        }

        private Rigidbody[] Goo20Bodies() =>
            _driven.GetComponentsInChildren<Rigidbody>().Where(b => !b.isKinematic).OrderByDescending(b => b.mass).ToArray();

        // Back to the start of the street, at rest.
        private IEnumerator Goo20Back()
        {
            var car = _driven.transform;
            foreach (var b in Goo20Bodies()) { b.velocity = Vector3.zero; b.angularVelocity = Vector3.zero; }
            car.SetPositionAndRotation(_goo20From + Vector3.up * 0.8f, Quaternion.identity);
            Physics.SyncTransforms();
            _goo20Aim = Vector3.forward;
            yield return Wait(4f);
        }

        // One physics step of the drive: towards the lane point some 12 m ahead, at the pace. Engines parked in the way are
        // driven through: the test car has no driver to go round them.
        private void Goo20Steer(Rigidbody[] bodies, List<Vector3> roads, bool coast)
        {
            var main = bodies[0];
            var at = main.position;
            roads.Clear();
            RoadCache.In(at.x - 8, at.z + 6, at.x + 8, at.z + 20, roads);
            var wanted = new Vector3(at.x, at.y, at.z + 12f);
            if (roads.Count > 0)
            {
                var point = roads.OrderBy(p => Goo23Flat(p - wanted).sqrMagnitude).First();
                _goo20Aim = Goo23Flat(point - at).normalized;
            }
            else _goo20Aim = Vector3.forward;
            foreach (var truck in GooTrucks.Trucks)
            {
                if (!truck.Object || truck.Vehicle == _driven || (truck.Object.transform.position - at).sqrMagnitude > 900f) continue;
                foreach (var theirs in truck.Object.GetComponentsInChildren<Collider>())
                    foreach (var mine in _driven.GetComponentsInChildren<Collider>())
                        if (!Physics.GetIgnoreCollision(mine, theirs)) Physics.IgnoreCollision(mine, theirs, true);
            }
            if (coast) return;
            foreach (var b in bodies)
            {
                b.WakeUp();
                b.velocity = _goo20Aim * Goo20Pace + Vector3.up * b.velocity.y;
            }
            var turn = Vector3.SignedAngle(Goo23Flat(main.transform.forward), _goo20Aim, Vector3.up) * Mathf.Deg2Rad;
            var spin = main.angularVelocity;
            main.angularVelocity = new Vector3(spin.x, turn * 3f, spin.z);
        }

        // The place so many metres on along the first drive's track, on the ground.
        private Vector3 Goo20Ahead(Vector3 from, float metres)
        {
            int i = 0;
            for (int k = 1; k < _goo20Track.Count; k++)
                if (Goo23Flat(_goo20Track[k] - from).sqrMagnitude < Goo23Flat(_goo20Track[i] - from).sqrMagnitude) i = k;
            float left = metres;
            var at = from;
            for (; i < _goo20Track.Count && left > 0f; i++)
            {
                var step = Goo23Flat(_goo20Track[i] - at);
                if (Vector3.Dot(step, Vector3.forward) <= 0f) continue;
                if (step.magnitude >= left) { at += (_goo20Track[i] - at) * (left / step.magnitude); left = 0f; }
                else { left -= step.magnitude; at = _goo20Track[i]; }
            }
            if (left > 0f) at += Vector3.forward * left;
            return Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out var hit, 8f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore) ? hit.point : at;
        }

        // Every worker and engine there is, with what it is drawn with.
        private static void Goo20Things(List<(object Key, GameObject Object, string What)> into)
        {
            into.Clear();
            foreach (var one in GooCrew.Workers)
                if (one.Object) into.Add((one, one.Object, "worker"));
            foreach (var truck in GooTrucks.Trucks)
                if (truck.Object) into.Add((truck, truck.Object, "engine"));
        }

        private readonly Dictionary<GameObject, Renderer[]> _goo20Drawn = new Dictionary<GameObject, Renderer[]>();

        private bool Goo20Visible(GameObject thing)
        {
            if (!thing.activeInHierarchy) return false;
            if (!_goo20Drawn.TryGetValue(thing, out var parts) || parts.Length == 0) _goo20Drawn[thing] = parts = thing.GetComponentsInChildren<Renderer>(true);
            foreach (var r in parts)
                if (r && r.enabled && r.isVisible) return true;
            return false;
        }

        private static string Goo20Place(Vector3 at, Vector3 from, Vector3 way, float pace, out bool cone, out bool ahead, out bool line)
        {
            var d = Goo23Flat(at - from);
            float far = d.magnitude, along = Vector3.Dot(d, way), aside = Mathf.Abs(d.x * way.z - d.z * way.x);
            // A metre's grace for the step between the rule's look and this one.
            cone = DriveRules.InPath(d.x, d.z, way.x, way.z, pace) && far < DriveRules.Reach(pace) - 1;
            ahead = along > 0f && (aside <= DriveRules.Side || along / Mathf.Max(0.01f, far) >= Math.Cos(DriveRules.Half * Math.PI / 180));
            line = along > 0f && along <= 50f && aside <= 6f;
            return FormattableString.Invariant($"{far:F0} m ({along:F0} along, {aside:F0} aside), car {pace:F1} m/s{(cone ? ", IN THE CONE" : "")}");
        }

        // D1, D2: two drives of the street, watching for what is made and what is first drawn.
        private IEnumerator Goo20Measured()
        {
            var roads = new List<Vector3>();
            var things = new List<(object Key, GameObject Object, string What)>();
            var driven = new float[2];
            int made = 0, madeInCone = 0, madeOnLine = 0, drawn = 0, drawnInCone = 0;
            float nearestMade = float.MaxValue, nearestDrawn = float.MaxValue;
            for (int run = 0; run < 2; run++)
            {
                yield return Goo20Back();
                var bodies = Goo20Bodies();
                var known = new HashSet<object>();
                var seen = new HashSet<object>();
                Goo20Things(things);
                foreach (var t in things)
                {
                    known.Add(t.Key);
                    if (Goo20Visible(t.Object)) seen.Add(t.Key);
                }
                Info($"DATA goo20drive run {run + 1}: {things.Count} things there, {seen.Count} drawn as it starts");
                float began = Time.time, say = 0f, moved = Time.time;
                var last = bodies[0].position;
                var from = last;
                while (_driven && bodies[0].position.z < Goo20End && Time.time - began < 30f && Time.time - moved < 3f)
                {
                    Goo20Steer(bodies, roads, false);
                    yield return new WaitForFixedUpdate();
                    var at = bodies[0].position;
                    var velocity = Goo23Flat(bodies[0].velocity);
                    float pace = velocity.magnitude;
                    var way = pace > 1f ? velocity / pace : _goo20Aim;
                    if (Goo23Flat(at - last).magnitude >= 1f) { driven[run] += Goo23Flat(at - last).magnitude; last = at; moved = Time.time; }
                    if (run == 0 && (_goo20Track.Count == 0 || Goo23Flat(at - _goo20Track[_goo20Track.Count - 1]).magnitude >= 2f)) _goo20Track.Add(at);
                    if (Time.time >= say)
                    {
                        say = Time.time + 2f;
                        Info(FormattableString.Invariant($"DATA goo20drive run {run + 1} at {at}: {pace:F1} m/s, {driven[run]:F0} m driven, rule's cars {GooDrivers.Cars.Count} at {GooDrivers.Fastest():F1} m/s"));
                    }
                    Goo20Things(things);
                    foreach (var t in things)
                    {
                        bool visible = Goo20Visible(t.Object);
                        // Gone from the world and back again counts as new.
                        if (!t.Object.activeInHierarchy) seen.Remove(t.Key);
                        bool fresh = known.Add(t.Key), first = visible && seen.Add(t.Key);
                        if (!fresh && !first) continue;
                        var said = Goo20Place(t.Object.transform.position, at, way, pace, out bool cone, out bool ahead, out bool line);
                        if (Time.time - began < 0.5f) cone = line = false;
                        float far = Goo23Flat(t.Object.transform.position - at).magnitude;
                        if (fresh)
                        {
                            made++;
                            if (cone) madeInCone++;
                            if (line) madeOnLine++;
                            if (ahead) nearestMade = Mathf.Min(nearestMade, far);
                            Info($"DATA goo20drive run {run + 1} made: {t.What} at {said}");
                        }
                        if (first)
                        {
                            drawn++;
                            if (cone) drawnInCone++;
                            if (ahead) nearestDrawn = Mathf.Min(nearestDrawn, far);
                            Info($"DATA goo20drive run {run + 1} first drawn: {t.What} at {said}");
                        }
                    }
                }
                Info(FormattableString.Invariant($"DATA goo20drive run {run + 1} ended at {bodies[0].position} from {from} after {Time.time - began:F1} s, {driven[run]:F0} m"));
            }
            bool far60 = driven[0] >= 60f && driven[1] >= 60f;
            string runs = FormattableString.Invariant($"driven {driven[0]:F0} and {driven[1]:F0} m");
            Check("goo20drive D1 nothing is made in the cone ahead of the car", far60 && madeInCone == 0,
                  FormattableString.Invariant($"{runs}; {made} made, {madeInCone} in the cone, the nearest made ahead at {(nearestMade == float.MaxValue ? -1f : nearestMade):F0} m"));
            Check("goo20drive D2 nothing new near the car's line within 50 m", far60 && madeOnLine == 0, $"{runs}; {madeOnLine} of {made}");
            Check("goo20drive D1b nothing is first drawn in the cone ahead of the car", far60 && drawnInCone == 0,
                  FormattableString.Invariant($"{runs}; {drawn} first drawn, {drawnInCone} in the cone, the nearest ahead at {(nearestDrawn == float.MaxValue ? -1f : nearestDrawn):F0} m"));
        }

        // A live worker with a collider, not the one at a nozzle.
        private static List<GooCrew.Worker> Goo20Pick(int n) =>
            GooCrew.Workers.Where(x => x.Object && !x.Hidden && x.Index != 0 && x.FlungAt == 0f && x.Solid.Length > 0).Take(n).ToList();

        private static void Goo20Stand(GooCrew.Worker one, Vector3 at)
        {
            one.Object.transform.SetPositionAndRotation(at, Quaternion.identity);
            one.Post = at;
            one.GroundY = at.y;
            one.Target = null;
            one.Patch = null;
            one.State = GooCrew.State.Rest;
            one.NextThink = Time.time + 100f;
            one.Leaving = false;
        }

        // Up to speed on the street: from the start, this long.
        private IEnumerator Goo20Run(Rigidbody[] bodies, List<Vector3> roads, float seconds)
        {
            float began = Time.time;
            while (Time.time - began < seconds && _driven)
            {
                Goo20Steer(bodies, roads, false);
                yield return new WaitForFixedUpdate();
            }
        }

        private IEnumerator Goo20Aside()
        {
            var roads = new List<Vector3>();
            GooCrew.NoDodge = false;
            yield return Goo20Back();
            var bodies = Goo20Bodies();
            yield return Goo20Run(bodies, roads, 1.5f);
            var one = Goo20Pick(1).FirstOrDefault();
            if (one == null) { Check("goo20drive D3 a worker steps aside", false, $"no worker to move, {GooCrew.Count} there"); yield break; }
            var spot = Goo20Ahead(bodies[0].position, 60f);
            Goo20Stand(one, spot);
            int flung = GooCrew.Flung;
            float began = Time.time, offLine = -1f;
            while (Time.time - began < 8f && one.Object && offLine < 0f)
            {
                Goo20Steer(bodies, roads, false);
                yield return new WaitForFixedUpdate();
                var at = bodies[0].position;
                var d = Goo23Flat(one.Object.transform.position - at);
                var way = Goo23Flat(bodies[0].velocity).normalized;
                if (Vector3.Dot(d, way) <= 0f) offLine = Mathf.Abs(d.x * way.z - d.z * way.x);
            }
            Check("goo20drive D3 a worker steps out of the car's way", offLine >= 3f && GooCrew.Flung == flung,
                  FormattableString.Invariant($"{offLine:F1} m off the line as the car passes, {GooCrew.Flung - flung} hit, moved {(one.Object ? Goo23Flat(one.Object.transform.position - spot).magnitude : -1f):F1} m"));
            yield return Goo20Run(bodies, roads, 1f);
        }

        private IEnumerator Goo20Hits()
        {
            var roads = new List<Vector3>();
            GooCrew.NoDodge = true;
            yield return Goo20Back();
            var bodies = Goo20Bodies();
            yield return Goo20Run(bodies, roads, 1.5f);
            var three = Goo20Pick(3);
            if (three.Count < 3) { Check("goo20drive D4 a hit never stops the car", false, $"{three.Count} workers to move"); yield break; }
            var from = bodies[0].position;
            var spots = new[] { 30f, 45f, 60f }.Select(m => Goo20Ahead(from, m)).ToArray();
            for (int i = 0; i < 3; i++) Goo20Stand(three[i], spots[i]);
            int flung = GooCrew.Flung;
            // Its own three: others standing on the street are hit too.
            var thrown = new bool[3];
            var before = new float[3];
            var after = new float[] { -1f, -1f, -1f };
            float began = Time.time, gone = 0f;
            var last = from;
            while (Time.time - began < 12f && gone < 105f && _driven)
            {
                var at = bodies[0].position;
                gone += Goo23Flat(at - last).magnitude;
                last = at;
                float pace = Goo23Flat(bodies[0].velocity).magnitude;
                bool coast = false;
                for (int i = 0; i < 3; i++)
                {
                    thrown[i] |= three[i].FlungAt > 0f;
                    float past = gone - (30f + 15f * i);
                    if (past >= -5f && past <= 5f)
                    {
                        coast = true;
                        if (before[i] == 0f) before[i] = pace;
                    }
                    else if (past > 5f && after[i] < 0f) after[i] = pace;
                }
                Goo20Steer(bodies, roads, coast);
                yield return new WaitForFixedUpdate();
            }
            // Coasting alone over 10 m, for what the hits are measured against.
            float free = Goo23Flat(bodies[0].velocity).magnitude, rolled = 0f;
            last = bodies[0].position;
            float coasting = Time.time;
            while (rolled < 10f && Time.time - coasting < 3f)
            {
                Goo20Steer(bodies, roads, true);
                yield return new WaitForFixedUpdate();
                rolled += Goo23Flat(bodies[0].position - last).magnitude;
                last = bodies[0].position;
            }
            float freeAfter = Goo23Flat(bodies[0].velocity).magnitude;
            foreach (var b in bodies) b.velocity = Vector3.zero;
            yield return Wait(5f);
            var said = new List<string>();
            bool kept = true, up = true;
            for (int i = 0; i < 3; i++)
            {
                float share = before[i] > 0f ? after[i] / before[i] : -1f;
                kept &= share > 0.8f && before[i] > 8f;
                said.Add(FormattableString.Invariant($"{before[i]:F1} -> {after[i]:F1} m/s ({share:P0})"));
                var one = three[i];
                if (!one.Object) { up = false; said.Add("gone"); continue; }
                var at = one.Object.transform.position;
                bool ground = Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
                float high = ground ? at.y - hit.point.y : 99f, car = Vector3.Distance(at, bodies[0].position);
                bool solid = one.Solid.All(c => c && c.enabled);
                bool good = one.FlungAt == 0f && one.Object.transform.up.y > 0.99f && Mathf.Abs(high) <= 1f && (car <= 30f || one.Lod != 0 || solid);
                up &= good;
                said.Add(FormattableString.Invariant($"worker {i + 1}: up {one.Object.transform.up.y:F2}, {high:F1} m over the ground, car {car:F0} m, lod {one.Lod}, solid {solid}"));
            }
            Info(FormattableString.Invariant($"DATA goo20drive coasting alone over {rolled:F0} m: {free:F1} -> {freeAfter:F1} m/s"));
            Check("goo20drive D4 a hit never stops the car", kept && up && thrown.All(x => x),
                  $"{thrown.Count(x => x)} of its 3 flung, {GooCrew.Flung - flung} in all; " + string.Join("; ", said) + FormattableString.Invariant($"; coasting alone {free:F1} -> {freeAfter:F1}"));
            GooCrew.NoDodge = false;
        }

        // One in the air and lying, for a look.
        private IEnumerator Goo20Pictures()
        {
            var roads = new List<Vector3>();
            GooCrew.NoDodge = true;
            yield return Goo20Back();
            var bodies = Goo20Bodies();
            yield return Goo20Run(bodies, roads, 1.5f);
            var one = Goo20Pick(1).FirstOrDefault();
            if (one == null) { Check("goo20drive pictures", false, "no worker to move"); GooCrew.NoDodge = false; yield break; }
            var spot = Goo20Ahead(bodies[0].position, 30f);
            Goo20Stand(one, spot);
            var eye = spot + new Vector3(6f, 2.5f, -3f);
            float began = Time.time;
            while (Time.time - began < 5f && one.FlungAt == 0f)
            {
                Goo20Steer(bodies, roads, false);
                yield return new WaitForFixedUpdate();
            }
            bool hit = one.FlungAt > 0f;
            if (hit)
            {
                yield return Wait(0.2f);
                EyeShot("goo20drive-air", eye, one.Object.transform.position + Vector3.up * 0.8f, 60f);
                yield return Wait(1f);
                EyeShot("goo20drive-lying", eye, one.Object.transform.position + Vector3.up * 0.3f, 60f);
            }
            Check("goo20drive pictures of a hit worker", hit, $"hit {hit}");
            foreach (var b in bodies) b.velocity = Vector3.zero;
            GooCrew.NoDodge = false;
            yield return Wait(3f);
        }

        // D6: with no driver near, a worker stands in a walker's way as before.
        private IEnumerator Goo20OnFoot()
        {
            var one = Goo20Pick(1).FirstOrDefault();
            if (one == null) { Check("goo20drive D6 a walker is stopped by a worker", false, "no worker to move"); yield break; }
            var from = Character().GetPlayerPosition();
            var spot = Goo20Ahead(from, 8f);
            var way = Goo23Flat(spot - from).normalized;
            GooPool.CoverWipe(spot, 8f, 255);
            Goo20Stand(one, spot);
            GooPlace(spot - way * 3f + Vector3.up * 1.2f, GooHeading(way));
            yield return Wait(2f);
            var hip = Character().GetHipRigidbody();
            var keys = KeysOf(0);
            float began = Time.time, least = float.MaxValue, past = float.MinValue;
            while (Time.time - began < 4f && one.Object)
            {
                keys.Heading = GooHeading(Goo23Flat(one.Object.transform.position - hip.position));
                keys.Stick = 0.4f;
                var d = Goo23Flat(hip.position - one.Object.transform.position);
                least = Mathf.Min(least, d.magnitude);
                past = Mathf.Max(past, Vector3.Dot(d, way));
                yield return new WaitForFixedUpdate();
            }
            keys.Stick = 0f;
            bool solid = one.Object && one.Solid.All(c => c && c.enabled);
            Check("goo20drive D6 a walker is stopped by a worker", solid && least >= 0.25f && least < 1.5f,
                  FormattableString.Invariant($"colliders on {solid}, nearest {least:F2} m, furthest past {past:F2} m, {GooDrivers.Cars.Count} drivers"));
        }
    }
}
#endif
