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
        // How upright the car was at its worst since it was last put back: 1 on its wheels, 0 on its side.
        private float _goo20Up = 1f;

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
                var street = new Outcome();
                yield return Goo20Leak(w, street);
                if (!street.Ok) yield break;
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
            // The jump back can throw the three-wheeler over.
            for (int i = 0; i < 3; i++)
            {
                yield return Wait(4f);
                if (car.up.y > 0.9f) break;
                Info(FormattableString.Invariant($"DATA goo20drive the car fell over when put back: upright {car.up.y:F2} at {car.position}"));
                foreach (var b in Goo20Bodies()) { b.velocity = Vector3.zero; b.angularVelocity = Vector3.zero; }
                car.SetPositionAndRotation(_goo20From + Vector3.up * 0.8f, Quaternion.identity);
                Physics.SyncTransforms();
            }
            _goo20Up = car.up.y;
        }

        // One physics step of the drive: towards the lane point some 12 m ahead, at the pace. Engines parked in the way are
        // driven through: the test car has no driver to go round them.
        private void Goo20Steer(Rigidbody[] bodies, List<Vector3> roads, bool coast)
        {
            var main = bodies[0];
            var at = main.position;
            _goo20Up = Mathf.Min(_goo20Up, main.transform.up.y);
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

        // The workers within 130 m the camera has a clear line to.
        private static List<GooCrew.Worker> Goo20Clear(Goo20Twin twin)
        {
            twin.Follow();
            var eye = twin.Cam.transform.position;
            bool Open(GooCrew.Worker one, float up)
            {
                var to = one.Object.transform.position + Vector3.up * up;
                return !Physics.Linecast(eye, to, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.transform.root == one.Object.transform;
            }
            return GooCrew.Workers.Where(x =>
            {
                if (!x.Object || x.Hidden || x.FlungAt > 0f || x.GrowFrom > 0f || Vector3.Distance(eye, x.Object.transform.position) > 130f) return false;
                var box = twin.Box(x.Object.transform.position);
                return box.width > 0 && box.height > 0 && box.xMin > 0 && box.xMax < twin.W && box.yMin > 0 && box.yMax < twin.H && Open(x, 0.5f) && Open(x, 1.6f);
            }).ToList();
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

        // D1, D2: two drives of the street, watching for what is made, and whether the workers in the clear are in the picture.
        private IEnumerator Goo20Measured()
        {
            var roads = new List<Vector3>();
            var things = new List<(object Key, GameObject Object, string What)>();
            var driven = new float[2];
            int made = 0, madeInCone = 0, madeOnLine = 0, looked = 0, there = 0, missing = 0;
            float nearestMade = float.MaxValue, nextLook = 0f;
            var misses = new Dictionary<object, int>();
            var twin = new Goo20Twin(1280, 960);
            for (int run = 0; run < 2; run++)
            {
                yield return Goo20Back();
                var bodies = Goo20Bodies();
                var known = new HashSet<object>();
                Goo20Things(things);
                foreach (var t in things) known.Add(t.Key);
                Info($"DATA goo20drive run {run + 1}: {things.Count} things there as it starts");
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
                        if (!known.Add(t.Key)) continue;
                        var said = Goo20Place(t.Object.transform.position, at, way, pace, out bool cone, out bool ahead, out bool line);
                        if (Time.time - began < 0.5f) cone = line = false;
                        float far = Goo23Flat(t.Object.transform.position - at).magnitude;
                        made++;
                        if (cone) madeInCone++;
                        if (line) madeOnLine++;
                        if (ahead) nearestMade = Mathf.Min(nearestMade, far);
                        Info($"DATA goo20drive run {run + 1} made: {t.What} at {said}");
                    }
                    if (Time.time < nextLook) continue;
                    nextLook = Time.time + 0.5f;
                    var clear = Goo20Clear(twin);
                    var shares = Goo20Shares(twin, clear);
                    var eye = twin.Cam.transform.position;
                    for (int i = 0; i < clear.Count; i++)
                    {
                        looked++;
                        if (shares[i] >= Goo20There) there++;
                        misses[clear[i]] = shares[i] >= Goo20There ? 0 : (misses.TryGetValue(clear[i], out int n) ? n : 0) + 1;
                        if (misses[clear[i]] != 3) continue;
                        missing++;
                        Goo20Shares(twin, clear, "goo20drive-missing-" + missing);
                        Info($"DATA goo20drive missing {missing}: {twin.Box(clear[i].Object.transform.position)} from below, {clear[i].State} at {clear[i].Object.transform.position}, whole {GooCrew.Whole()}, scale {clear[i].Object.transform.lossyScale}");
                    }
                    Info($"DATA goo20drive run {run + 1} in the clear, metres:percent " + string.Join(" ", clear.Select((x, i) => FormattableString.Invariant($"{Vector3.Distance(eye, x.Object.transform.position):F0}:{shares[i] * 100f:F0}"))));
                }
                Info(FormattableString.Invariant($"DATA goo20drive run {run + 1} ended at {bodies[0].position} from {from} after {Time.time - began:F1} s, {driven[run]:F0} m, upright {_goo20Up:F2} at worst"));
            }
            twin.Dispose();
            bool far60 = driven[0] >= 60f && driven[1] >= 60f;
            string runs = FormattableString.Invariant($"driven {driven[0]:F0} and {driven[1]:F0} m");
            Check("goo20drive D1 nothing is made in the cone ahead of the car", far60 && madeInCone == 0,
                  FormattableString.Invariant($"{runs}; {made} made, {madeInCone} in the cone, the nearest made ahead at {(nearestMade == float.MaxValue ? -1f : nearestMade):F0} m"));
            Check("goo20drive D2 nothing new near the car's line within 50 m", far60 && madeOnLine == 0, $"{runs}; {madeOnLine} of {made}");
            // Not all: hedges have no colliders, so some behind one count as in the clear. With no meshes it is none.
            Check("goo20drive D1b the workers in the clear are in the picture", far60 && looked >= 20 && there >= looked * 0.7f,
                  $"{runs}; {there} of {looked} looks at {misses.Count} workers, {missing} missing three times running");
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

        // The same drive as the hits', rolling at the same places, with nobody put there: how far the three-wheeler leans by itself.
        private IEnumerator Goo20Alone(Action<float> least)
        {
            var roads = new List<Vector3>();
            GooCrew.NoDodge = false;
            yield return Goo20Back();
            var bodies = Goo20Bodies();
            yield return Goo20Run(bodies, roads, 1.5f);
            _goo20Up = 1f;
            int flung = GooCrew.Flung;
            float began = Time.time, gone = 0f;
            var last = bodies[0].position;
            var said = new List<string>();
            while (Time.time - began < 12f && gone < 105f && _driven)
            {
                var at = bodies[0].position;
                gone += Goo23Flat(at - last).magnitude;
                last = at;
                if (gone >= said.Count * 5f) said.Add(FormattableString.Invariant($"{gone:F0}:{bodies[0].transform.up.y:F2}"));
                Goo20Steer(bodies, roads, new[] { 30f, 45f, 60f }.Any(m => Mathf.Abs(gone - m) <= 5f));
                yield return new WaitForFixedUpdate();
            }
            Info($"DATA goo20drive alone, metres:upright {string.Join(" ", said)}; {GooCrew.Flung - flung} hit");
            least(_goo20Up);
        }

        private IEnumerator Goo20Hits()
        {
            var roads = new List<Vector3>();
            float alone = 1f;
            yield return Goo20Alone(x => alone = x);
            GooCrew.NoDodge = true;
            yield return Goo20Back();
            var bodies = Goo20Bodies();
            var main = bodies[0];
            bool ready = _goo20Up > 0.9f;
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
            var leans = new List<string>();
            _goo20Up = 1f;
            while (Time.time - began < 12f && gone < 105f && _driven)
            {
                var at = bodies[0].position;
                gone += Goo23Flat(at - last).magnitude;
                last = at;
                float pace = Goo23Flat(bodies[0].velocity).magnitude;
                if (gone >= leans.Count * 5f) leans.Add(FormattableString.Invariant($"{gone:F0}:{main.transform.up.y:F2}"));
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
            float upright = _goo20Up;
            Info($"DATA goo20drive hits, metres:upright {string.Join(" ", leans)}");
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
            Check("goo20drive D5 hits don't tip the car", ready && upright >= Mathf.Min(0.9f, alone - 0.1f) && thrown.All(x => x),
                  FormattableString.Invariant($"on its wheels at the start {ready}, upright {upright:F2} at worst, {alone:F2} on the same drive with nobody hit, {main.transform.up.y:F2} at the end, {GooCrew.Flung - flung} hit"));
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
