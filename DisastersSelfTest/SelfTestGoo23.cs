// Part "goo23": puddles that stay, what they do to walkers and cars, mops, hoses, the bar and the popup
// (scratch/disasters/nuclear/plan-goo-23.md section 5). Each step ends with one "DATA goo23 <step> yes|no <facts>" line.
// The goo's dryness is off but for the last step, so nothing goes by itself. Kerb, wall, slope and night splats are
// "goosplats"'. Test only, never in the mod.
#if !NET6_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using Disasters;
using Disasters.Goo;
using CleanBar = Disasters.Goo.GooBar;
using HarmonyLib;
using ModdingToolkit;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private readonly HashSet<string> _goo23Said = new HashSet<string>();
        private static int _goo23Popped, _goo23Popups;
        private bool _goo23Held;

        private void Goo23(string step, bool yes, string facts)
        {
            _goo23Said.Add(step);
            Info($"DATA goo23 {step} {(yes ? "yes" : "no")} {facts}");
            Check($"goo23 {step}", yes, facts);
        }

        private IEnumerator Goo23Step(string step, IEnumerator run, float limit)
        {
            yield return Guard("goo23 " + step, run, limit);
            Unpin();
            Goo23LetGo();
            _floor = false;
            _wheel = 0f;
            if (!_goo23Said.Contains(step)) Goo23(step, false, "the step did not finish (see the log)");
        }

        private IEnumerator Goo23Section()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            var looks = new Outcome();
            yield return Until(() => LookAssets.Done, 120f, looks);
            var w = ready.Ok ? ReadWeathers() : null;
            Check("goo23 the weathers and the looks are there", w != null && looks.Ok);
            if (w == null) yield break;
            var home = Character().GetPlayerPosition();
            PatchGroup patch = null;
            double rate = GooClean.Rate, carry = GooPlan.SlickCarry, wobble = GooPlan.SlickWobble;
            bool slick = GooPlan.Slick;
            _goo23Said.Clear();
            GooSounds.ResetCounts();
            HookLog(null);
            try
            {
                patch = ModPatches.Group(this, "test goo keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                    postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                Check("goo23 the input patch applies", patch.Active, patch.Error);
                w.Set(w.Calm, 3000f);
                yield return SetTimeAndWait(DayTime);
                yield return GooGroundReady();
                GooClean.Rate = 0;

                yield return Goo23Step("1-count", Goo23Count(), 30f);
                yield return Goo23Step("2-looks", Goo23Looks(), 50f);
                yield return Goo23Step("3-walk", Goo23Walk(), 40f);
                yield return Goo23Step("4-run", Goo23Run(), 40f);
                yield return Goo23Step("5-jump", Goo23Jump(), 30f);
                yield return Goo23Step("6-skid", Goo23Skid(), 300f);
                yield return Goo23Step("cost", Goo23Cost(), 60f);
                yield return Guard("goo23 cars gone", DrivenDone(), 20f);
                yield return Goo23Step("8-bar", Goo23Bar(), 110f);
                yield return Guard("goo23 split screen gone", DropJoinedPlayers(), 60f);
                yield return Goo23Step("9-mop", Goo23Mop(), 50f);
                yield return Goo23Step("9r-mop-real", Goo23MopReal(), 220f);
                yield return Goo23Step("10-wall", Goo23Wall(), 40f);
                yield return Goo23Step("11-hose", Goo23Hose(), 60f);
                yield return Goo23Step("12-clean", Goo23Clean(), 70f);
                yield return Goo23Step("13-stop", Goo23Stop(), 40f);
                Check("goo23 no exception from the mod or the test", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Info($"DATA goo23 sounds {GooSounds.Report()}");
                GooClean.Rate = rate;
                GooPlan.SlickCarry = carry;
                GooPlan.SlickWobble = wobble;
                GooPlan.Slick = slick;
                Goo23UnwatchPopups();
                Goo23LetGo();
                foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Jump = keys.Grab = keys.OneHand = keys.RightOnly = false; }
                _floor = false;
                _wheel = 0f;
                _pedal?.Harmony.UnpatchSelf();
                _pedal = null;
                patch?.Harmony.UnpatchSelf();
                GooEvent.Stop(false);
                UnhookLog();
                Unpin();
                RestoreClock();
                RestoreSky();
                Teleport(Character(), home);
            }
        }

        // ------------------------------------------------------------------ helpers

        // A puddle, in a leak that is shut off at once so that no blob flies. Both in the same frame, or the leak is over
        // before the puddle lies. Null when the splat didn't stay.
        private static Puddle Goo23Lay(Vector3 at, Vector3 normal, Vector3 travel, float radius)
        {
            if (!GooEvent.Live)
            {
                if (!GooEvent.Summon(Net.LocalPlayers[0], GooSize.Small, 1234)) return null;
                GooEvent.Plug();
            }
            return GooEvent.TestPuddle(at, normal, travel, radius);
        }

        // On the ground so far along the strip and so far to its side.
        private Puddle Goo23Road(float along, float radius, float across = 0f)
        {
            var g = _gooGround;
            return GooDown(g.Road + g.Way * along + g.Side * across + Vector3.up * 4f, out var on)
                ? Goo23Lay(on.point, on.normal, g.Way, radius) : null;
        }

        private static Vector3 Goo23Flat(Vector3 v) => Vector3.ProjectOnPlane(v, Vector3.up);

        // A car with the pedal down that hasn't moved 1 m in 2 s: what it was doing is logged, it is woken, and it has one
        // more try. Ok when it moves.
        private IEnumerator GooMoves(Transform car, Action push, Outcome moved)
        {
            moved.Ok = false;
            var from = car.position;
            int ran = _pedalRan;
            float began = Time.time;
            while (car && Time.time - began < 2f && Vector3.Distance(car.position, from) < 1f) yield return new WaitForFixedUpdate();
            moved.Ok = car && Vector3.Distance(car.position, from) >= 1f;
            if (moved.Ok || !car) yield break;
            moved.Detail = GooStands(car, _pedalRan - ran);
            Info($"DATA goo car stands: {moved.Detail}");
            foreach (var body in car.GetComponentsInChildren<Rigidbody>()) body.WakeUp();
            yield return Wait(1f);
            if (!car) yield break;
            push?.Invoke();
            from = car.position;
            began = Time.time;
            while (car && Time.time - began < 2f && Vector3.Distance(car.position, from) < 1f) yield return new WaitForFixedUpdate();
            moved.Ok = car && Vector3.Distance(car.position, from) >= 1f;
        }

        private static string GooStands(Transform car, int ran)
        {
            var vehicle = car.GetComponentInParent<PlayerVehicle>();
            var under = Character().transform.parent;
            var ahead = Physics.SphereCastAll(car.position + Vector3.up * 1.5f, 1.5f, car.forward, 25f, Physics.DefaultRaycastLayers,
                                              QueryTriggerInteraction.Ignore)
                .Where(h => h.distance > 0f && !h.collider.transform.IsChildOf(car)).OrderBy(h => h.distance).FirstOrDefault();
            return $"the pedal ran {ran} times in 2 s, seated {Presser.IsSeated}, driver {(bool)(vehicle && vehicle.GetDriverPlayerController())}, " +
                   $"the player under '{(under ? under.name : "nothing")}', bodies " +
                   string.Join(" ", car.GetComponentsInChildren<Rigidbody>().Select(b => $"{b.name} kinematic {b.isKinematic} asleep {b.IsSleeping()},")) +
                   $" layer {LayerMask.LayerToName(car.gameObject.layer)}, ahead {(ahead.collider ? $"{ahead.collider.name} at {ahead.distance:F1} m" : "nothing within 25 m")}";
        }

        // Other puddles on a car's way, up to 40 m past the dosing one, go: no splat is laid on goo.
        private void Goo23ClearLine(string name, Puddle dosing, Vector3 from, Vector3 way)
        {
            float end = Vector3.Dot(dosing.Place.Point - from, way) + 40f;
            var side = Vector3.Cross(Vector3.up, way);
            var cleared = new List<string>();
            foreach (var x in Puddles.List.ToList())
            {
                if (x == dosing || !Puddles.Loaded(x)) continue;
                var off = x.Place.Point - from;
                float body = (float)x.Body, along = Vector3.Dot(off, way), aside = Mathf.Abs(Vector3.Dot(off, side));
                if (along < -body - 2f || along > end || aside > Mathf.Max(3f, body + 2f)) continue;
                cleared.Add($"{x.Id} {(x.FromCar ? "a car's" : "laid")} {along:F1} m along, {aside:F1} m aside, body {body:F1}");
                Puddles.Clean(x, x.Amount, CleanRules.NoPlayer);
            }
            Info($"DATA goo23 6 {name}: cleared off the line: {(cleared.Count == 0 ? "nothing" : string.Join("; ", cleared))}");
        }

        // The mops of earlier steps are in the way of cars and of counting.
        private static void Goo23SweepMops()
        {
            foreach (var mop in GooMops.Mops)
                if (mop.Object) Spawned.Remove(mop.Object);
            GooMops.Mops.Clear();
        }

        private static IEnumerator Goo23Over()
        {
            Puddles.Clear();
            yield return Until(() => !GooEvent.Live, 5f);
        }

        // ------------------------------------------------------------------ 1, 2: what stays, and how it looks

        private IEnumerator Goo23Count()
        {
            var g = _gooGround;
            GooPlace(g.Road + Vector3.up * 1.2f, GooHeading(g.Way));
            yield return Wait(3f);
            Puddles.Clear();
            bool road = Goo23Road(8f, 1.2f) != null;
            bool kerb = g.Kerbed && Goo23Lay(g.Kerb, Vector3.up, g.Way, 1.3f) != null;
            bool slope = g.Sloped && Goo23Lay(g.Slope.point, g.Slope.normal, g.Way, 1.2f) != null;
            bool wall = g.Walled && Goo23Lay(g.Foot + Vector3.up * 1.2f, g.Out, -g.Out, 0.9f) != null;
            bool high = g.Walled && Goo23Lay(g.Foot + Vector3.up * 4f, g.Out, -g.Out, 0.9f) != null;
            bool roofed = false, roofStays = false;
            if (g.Walled && GooDown(g.Foot - g.Out * 0.6f + Vector3.up * 20f, out var roof) && roof.point.y > g.Foot.y + 2.5f)
            {
                roofed = true;
                roofStays = Goo23Lay(roof.point, roof.normal, -g.Out, 1f) != null;
            }
            Goo23("1-count", road && kerb && slope && wall && !high && !roofStays && Puddles.Count == 4,
                  $"road {road}, kerb {kerb} (found {g.Kerbed}), slope {slope} (found {g.Sloped}), wall 1.2 m {wall} (found {g.Walled}), " +
                  $"wall 4 m {high}, roof {(roofed ? roofStays.ToString() : "no roof there")}, {Puddles.Count} puddles");
        }

        private IEnumerator Goo23Picture(string name, Vector3 at)
        {
            var g = _gooGround;
            var eye = GooEye(at - g.Way * 5f + g.Side * 2f + Vector3.up * 3f, null, at + Vector3.up * 0.4f);
            yield return GooShot(name, eye, at);
            Unpin();
        }

        // A patch of this ground near the strip; the paint of one terrain tile a second is read.
        private static bool Goo23Painted(Vector3 near, DustGround wanted, out Vector3 at)
        {
            for (float r = 6f; r <= 240f; r += 6f)
                for (int a = 0; a < 360; a += 15)
                {
                    at = near + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r;
                    if (!Disasters.Ground.Terrain(at.x, at.z, out var h) || !Disasters.Ground.Surface(at.x, at.z, h + 2, out var y, out var ground)
                        || ground != wanted || y - h > 0.3) continue;
                    at.y = (float)y;
                    return true;
                }
            at = default;
            return false;
        }

        private IEnumerator Goo23Looks()
        {
            var g = _gooGround;
            yield return Wait(1f);
            var road = Puddles.List.FirstOrDefault(p => Vector3.Distance(p.Place.Point, g.Road + g.Way * 8f) < 3f);
            if (road != null) yield return Goo23Picture("goo23-p-road", road.Place.Point);
            var kerb = g.Kerbed ? Puddles.List.FirstOrDefault(p => Vector3.Distance(p.Place.Point, g.Kerb) < 1f) : null;
            if (kerb != null) yield return Goo23Picture("goo23-p-kerb", kerb.Place.Point);
            var facts = new List<string> { $"road {road != null}", $"kerb {kerb != null}" };
            bool all = road != null && kerb != null;
            foreach (var (name, ground) in new[] { ("snow", DustGround.Snow), ("grass", DustGround.Grass) })
            {
                Vector3 at = default;
                bool found = false;
                for (int pass = 0; pass < 5 && !found; pass++)
                {
                    found = Goo23Painted(g.Road, ground, out at);
                    if (!found) yield return Wait(1.2f);
                }
                if (!found) { facts.Add($"no {name} within 240 m"); continue; }
                bool stays = GooDown(at + Vector3.up * 4f, out var on) && Goo23Lay(on.point, on.normal, g.Way, 1.2f) != null;
                facts.Add($"{name} at {at} stays {stays}");
                all &= stays;
                yield return Wait(1f);
                yield return Goo23Picture("goo23-p-" + name, at);
            }
            Goo23("2-looks", all, string.Join(", ", facts) + "; the look is judged from the pictures");
        }

        // ------------------------------------------------------------------ 3 to 5: on foot

        private const float Goo23At = 14f, Goo23Size = 1.5f;

        private Puddle Goo23Walked()
        {
            Puddles.Clear();
            return Goo23Road(Goo23At, Goo23Size);
        }

        private float Goo23Along(Puddle p) => Vector3.Dot(Character().GetHipRigidbody().position - p.Place.Point, _gooGround.Way);

        private void Goo23Start(Puddle p, float back) =>
            GooPlace(p.Place.Point - _gooGround.Way * back + Vector3.up * 1.2f, GooHeading(_gooGround.Way));

        private IEnumerator Goo23Walk()
        {
            var p = Goo23Walked();
            if (p == null) { Goo23("3-walk", false, "no road puddle"); yield break; }
            Goo23Start(p, 5f);
            yield return Wait(2f);
            int tinted = GooHits.Tinted, slipped = GooTouch.Slipped;
            var keys = KeysOf(0);
            keys.Stick = 0.4f;
            float began = Time.time, entered = -1f, green = -1f, fastest = 0f;
            while (Time.time - began < 15f)
            {
                var hip = Character().GetHipRigidbody();
                fastest = Mathf.Max(fastest, Goo23Flat(hip.velocity).magnitude);
                if (entered < 0f && p.Holds(hip.position)) entered = Time.time;
                if (green < 0f && GooHits.Tinted > tinted) green = Time.time;
                // They stop in the middle of it, for the picture.
                if (Goo23Along(p) >= 0f) keys.Stick = 0f;
                if (keys.Stick == 0f && green >= 0f) break;
                yield return new WaitForFixedUpdate();
            }
            keys.Stick = 0f;
            yield return Wait(0.5f);
            var at = Character().GetHipRigidbody().position;
            var eye = GooEye(at + _gooGround.Way * 3f + _gooGround.Side * 1.5f + Vector3.up * 1.2f, null, at + Vector3.up * 0.4f);
            yield return GooShot("goo23-green-player", eye, at, 0.5f);
            Unpin();
            var colour = Character().GetPlayerCharacterCustomize().GetCharacterColor();
            bool inTime = entered >= 0f && green >= 0f && green - entered <= 1.2f;
            Goo23("3-walk", inTime && GooTouch.Slipped == slipped,
                  $"entered {(entered < 0f ? "never" : "yes")}, green after {(green < 0f ? -1f : green - entered):F2} s, colour {colour}, " +
                  $"slips {GooTouch.Slipped - slipped}, fastest {fastest:F1} m/s");
        }

        // Runs at the puddle from six metres back until past it, a slip, or three seconds.
        private IEnumerator Goo23Dash(Puddle p, Outcome entered)
        {
            var ragdoll = Character().GetRagdollController();
            ragdoll.Wakeup(true);
            yield return Wait(0.2f);
            Goo23Start(p, 6f);
            yield return Wait(0.3f);
            int slipped = GooTouch.Slipped;
            var keys = KeysOf(0);
            keys.Stick = 1f;
            float began = Time.time;
            entered.Ok = false;
            while (Time.time - began < 3f && GooTouch.Slipped == slipped && Goo23Along(p) < p.Body + 1.5f)
            {
                entered.Ok |= p.Holds(Character().GetHipRigidbody().position);
                yield return new WaitForFixedUpdate();
            }
            entered.Ok |= GooTouch.Slipped > slipped;
            keys.Stick = 0f;
        }

        private IEnumerator Goo23Run()
        {
            var p = Goo23Walked();
            if (p == null) { Goo23("4-run", false, "no road puddle"); yield break; }
            yield return Wait(5f);
            int before = GooTouch.Slipped;
            var entered = new Outcome();
            yield return Goo23Dash(p, entered);
            float slipAt = Time.time;
            int first = GooTouch.Slipped - before;
            yield return new WaitForFixedUpdate();
            yield return Wait(0.1f);
            bool down = Character().GetRagdollController().IsKnockedout();
            yield return Wait(1.4f);
            float on = Goo23Along(p) - (float)p.Body;

            var again = new Outcome();
            yield return Goo23Dash(p, again);
            float soon = Time.time - slipAt;
            int second = GooTouch.Slipped - before;

            yield return Wait(Mathf.Max(0f, 6f - (Time.time - slipAt)));
            var late = new Outcome();
            yield return Goo23Dash(p, late);
            int third = GooTouch.Slipped - before;
            Goo23("4-run", first == 1 && down && on >= 3f && on <= 10f && again.Ok && second == 1 && third == 2,
                  $"slips {first}, knocked out {down}, hip {on:F1} m past the edge; again {soon:F1} s later (in it {again.Ok}): {second}; " +
                  $"after 6 s (in it {late.Ok}): {third}");
        }

        private IEnumerator Goo23Jump()
        {
            var p = Goo23Walked();
            if (p == null) { Goo23("5-jump", false, "no road puddle"); yield break; }
            var ragdoll = Character().GetRagdollController();
            ragdoll.Wakeup(true);
            yield return Wait(0.5f);
            GooPlace(p.Place.Point + Vector3.up * 1.2f, GooHeading(_gooGround.Way));
            yield return Wait(2f);
            double left = GooClean.Ledger.Left;
            float lowest = Character().GetHipRigidbody().position.y, top = lowest;
            var keys = KeysOf(0);
            for (int i = 0; i < 6; i++)
            {
                keys.Jump = true;
                yield return Wait(0.2f);
                keys.Jump = false;
                yield return Watching(0.8f, () => top = Mathf.Max(top, Character().GetHipRigidbody().position.y));
            }
            double took = left - GooClean.Ledger.Left;
            Goo23("5-jump", Math.Abs(took) <= 1e-6 && top - lowest > 0.2f,
                  $"the goo lost {took:G3} in 6 jumps, the hip rose {top - lowest:F2} m");
        }

        // ------------------------------------------------------------------ 6, 7: cars

        private sealed class Goo23Drove
        {
            internal bool Ran, Seated = true;
            internal float Speed1, Travel1, Slip, Tilt, Steers;
        }

        // Every moving body of the car, turned to face a way, at a place, at a speed.
        private static void Goo23MoveCar(List<Rigidbody> bodies, Rigidbody main, Vector3 to, Vector3 way, float speed)
        {
            var turn = Quaternion.FromToRotation(Goo23Flat(main.transform.forward).normalized, way);
            var from = main.position;
            float height = GooDown(from + Vector3.up, out var under) ? from.y - under.point.y : 1f;
            if (GooDown(to + Vector3.up * 3f, out var there)) to.y = there.point.y + height;
            var poses = bodies.Select(b => (Body: b, At: to + turn * (b.position - from), Turn: turn * b.rotation)).ToList();
            foreach (var (b, at, rotation) in poses)
            {
                b.transform.SetPositionAndRotation(at, rotation);
                b.position = at;
                b.rotation = rotation;
                b.velocity = way * speed;
                b.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
        }

        private bool _goo23Picturing;

        // Beside the drive, which goes on sampling: one picture at a time.
        private void Goo23CarPicture(string name, Vector3 offset, Vector3 look)
        {
            _goo23Picturing = true;
            StartCoroutine(Goo23CarShot(name, offset, look));
        }

        private IEnumerator Goo23CarShot(string name, Vector3 offset, Vector3 look)
        {
            var eye = GooEye(look + offset, _driven.transform, look + Vector3.up);
            yield return Pin(eye, look);
            yield return Shot(name);
            _goo23Picturing = false;
        }

        // Where the vehicles about the strip stood before the first drive: a drive can shove one onto it.
        private readonly List<(PlayerVehicle Car, Rigidbody Body, Vector3 At, Quaternion Turn)> _goo23Parked =
            new List<(PlayerVehicle, Rigidbody, Vector3, Quaternion)>();

        private void Goo23Park()
        {
            _goo23Parked.Clear();
            foreach (var car in Object.FindObjectsOfType<PlayerVehicle>())
                if (Vector3.Distance(car.transform.position, _gooGround.Road) <= 90f && !Candidates.Occupied(car))
                    foreach (var body in car.GetComponentsInChildren<Rigidbody>())
                        if (!body.isKinematic) _goo23Parked.Add((car, body, body.position, body.rotation));
        }

        // They go back, and what still stands on the strip is logged.
        private void Goo23Unshove(string name)
        {
            var g = _gooGround;
            var moved = new List<string>();
            foreach (var (car, body, at, turn) in _goo23Parked)
            {
                if (!car || !body || Candidates.Occupied(car) || Vector3.Distance(body.position, at) <= 0.5f) continue;
                if (!moved.Contains(car.name)) moved.Add(car.name);
                body.transform.SetPositionAndRotation(at, turn);
                body.position = at;
                body.rotation = turn;
                body.velocity = body.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            var there = Object.FindObjectsOfType<PlayerVehicle>()
                .Select(v => (v.name, From: v.transform.position - g.Road))
                .Where(v => Vector3.Dot(v.From, g.Way) > -5f && Vector3.Dot(v.From, g.Way) < 45f && Mathf.Abs(Vector3.Dot(v.From, g.Side)) < 6f)
                .Select(v => $"{v.name} {Vector3.Dot(v.From, g.Way):F0} m along, {Vector3.Dot(v.From, g.Side):F0} m aside");
            Info($"DATA goo23 6 {name}: put back {(moved.Count == 0 ? "nothing" : string.Join(", ", moved))}; on the strip: {string.Join("; ", there)}");
        }

        private IEnumerator Goo23Drive(string name, Goo23Drove drove, double comparison, bool last)
        {
            var g = _gooGround;
            _goo23Picturing = false;
            GooTouch.Clear();
            yield return Goo23Over();
            Goo23Unshove(name);
            yield return Board(g.Road + g.Way * 2f, g.Way);
            if (!_driven) yield break;
            _pedal = ModPatches.Group(this, "test pedal " + (++_groups), x => x.Patch(
                x.Method(typeof(PlayerVehicleRoadMovement), "SimulateVehicleInput", typeof(VehicleRoadInput)),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(Pedal))));
            Check($"goo23 {name} the drive patch applies", _pedal.Active, _pedal.Error);
            var bodies = _driven.GetComponentsInChildren<Rigidbody>().Where(b => !b.isKinematic).ToList();
            var main = bodies.OrderByDescending(b => b.mass).FirstOrDefault();
            if (!main) yield break;
            var go = Goo23Flat(_driven.transform.forward).normalized;
            if (!GooDown(main.position + go * 10f + Vector3.up * 2f, out var ahead)) yield break;
            var p = Goo23Lay(ahead.point, ahead.normal, go, 2f);
            if (p == null) yield break;
            var dosed = p.Place.Point;
            // The clean-up that the puddle begins lays mops on the car's way.
            yield return Wait(1.5f);
            Goo23SweepMops();
            bool comparing = name == "cmp";
            if (comparing) GooTouch.Budget.Left = 1;
            int greened = GooTouch.Greened, splats = GooTouch.CarSplats;
            Goo23ClearLine(name, p, main.position, go);
            _floor = true;
            Action push = () => { foreach (var b in bodies) { b.WakeUp(); b.velocity = go * 12f; } };
            push();
            var moved = new Outcome();
            yield return GooMoves(main.transform, push, moved);
            if (!moved.Ok) { Goo23($"6-car-{name}", false, "the car did not move: " + moved.Detail); yield break; }
            float began = Time.time;
            while (GooTouch.Greened == greened && Time.time - began < 4f) yield return new WaitForFixedUpdate();
            if (GooTouch.Greened == greened) { Info($"DATA goo23 6 {name}: never dosed, car at {main.position}, puddle at {dosed}"); yield break; }

            _wheel = 1f;
            began = Time.time;
            drove.Ran = true;
            var was = Goo23Flat(main.velocity);
            var marks = new[] { 0.5f, 1f, 2f, 4f, 7f, 9f };
            float nose = 0f, travel = 0f, travel7 = 0f;
            var heading = Goo23Flat(main.transform.forward);
            int mark = 0;
            bool shot = false, tail = false, trail = false;
            while (mark < marks.Length && main && _driven)
            {
                yield return new WaitForFixedUpdate();
                float t = Time.time - began;
                var v = Goo23Flat(main.velocity);
                var front = Goo23Flat(main.transform.forward);
                nose += Vector3.SignedAngle(heading, front, Vector3.up);
                heading = front;
                if (v.magnitude > 1f)
                {
                    travel += Vector3.SignedAngle(was, v, Vector3.up);
                    was = v;
                    if (t <= 7f) drove.Slip = Mathf.Max(drove.Slip, Vector3.Angle(front, v));
                }
                drove.Tilt = Mathf.Max(drove.Tilt, Vector3.Angle(main.transform.up, Vector3.up));
                if (t >= marks[mark])
                {
                    drove.Seated &= Presser.IsSeated == true;
                    Info($"DATA goo23 6 {name} at {marks[mark]:F1} s: speed {v.magnitude:F1} m/s, nose turned {nose:F0}, travel turned {travel:F0}, " +
                         $"most nose off travel {drove.Slip:F0}, most tilt {drove.Tilt:F0}, seated {Presser.IsSeated}, {GooTouch.CarSplats - splats} splats");
                    if (mark == 1) { drove.Speed1 = v.magnitude; drove.Travel1 = travel; }
                    if (mark == 4) travel7 = travel;
                    mark++;
                }
                var way = v.sqrMagnitude > 1f ? v.normalized : front.normalized;
                var side = Vector3.Cross(Vector3.up, way);
                if (!shot && !_goo23Picturing && t >= 1.85f)
                {
                    shot = true;
                    Goo23CarPicture("goo23-skid-" + name, Vector3.up * 12f - way * 6f + side * 2f, main.position + way * 3f);
                }
                if (name != "S1") continue;
                if (!tail && !_goo23Picturing && t >= 3.5f)
                {
                    tail = true;
                    Goo23CarPicture("goo23-car-trail", Vector3.up * 6f - way * 11f + side * 5f, main.position - way * 3f);
                }
                var dropped = Puddles.List.Where(x => x.FromCar).ToList();
                if (!trail && !_goo23Picturing && t >= 6f && dropped.Count > 0)
                {
                    trail = true;
                    var middle = dropped.Aggregate(Vector3.zero, (sum, x) => sum + x.Place.Point) / dropped.Count;
                    Goo23CarPicture("goo23-trail", Vector3.up * 24f - way * 8f, middle);
                }
            }
            yield return Until(() => !_goo23Picturing, 10f);
            Unpin();
            drove.Steers = Mathf.Abs(travel - travel7);

            var trailed = Puddles.List.Where(x => x.FromCar).OrderBy(x => x.Id).Select(x => x.Place.Point).ToList();
            var gaps = trailed.Skip(1).Select((at, i) => Vector3.Distance(at, trailed[i])).ToList();
            int green = GooTouch.Greened - greened, laid = GooTouch.CarSplats - splats, wanted = comparing ? 1 : 4;
            bool spaced = gaps.All(d => d >= 6f && d <= 10f), near = trailed.All(at => Vector3.Distance(at, dosed) <= 40f);
            string facts = $"green {green}, {laid} splats (of {wanted}), gaps {string.Join(" ", gaps.Select(d => d.ToString("F1")))} m, all within 40 m {near}";
            bool good = green == 1 && laid == wanted && (comparing || spaced && near);

            if (name == "S1" && main && _driven)
            {
                // Through the same puddle again within the car's 20 s: nothing new.
                _wheel = 0f;
                Goo23MoveCar(bodies, main, dosed - go * 5f, go, 10f);
                yield return Watching(1.2f, () => { });
                int regreen = GooTouch.Greened - greened - green, more = GooTouch.CarSplats - splats - laid;
                facts += $"; same puddle again: green {regreen}, splats {more}";
                good &= regreen == 0 && more == 0;
                // And over one of its own car splats, the car's memory gone and the first puddle too.
                var own = Puddles.List.LastOrDefault(x => x.FromCar);
                if (own != null)
                {
                    _floor = false;
                    Puddles.Clean(p, 1, CleanRules.NoPlayer);
                    foreach (var b in bodies) b.velocity = b.angularVelocity = Vector3.zero;
                    yield return Wait(1f);
                    GooTouch.Clear();
                    int had = GooTouch.Greened;
                    _floor = true;
                    _wheel = 0f;
                    Goo23MoveCar(bodies, main, own.Place.Point - go * 4f, go, 8f);
                    float closest = float.MaxValue, at = 0f;
                    yield return Watching(1.2f, () =>
                    {
                        float away = Goo23Flat(main.position - own.Place.Point).magnitude;
                        if (away >= closest) return;
                        closest = away;
                        at = Goo23Flat(main.velocity).magnitude;
                    });
                    facts += $"; over a car splat (came to {closest:F1} m at {at:F1} m/s): green {GooTouch.Greened - had}";
                    good &= closest <= 2f && GooTouch.Greened == had;
                }
                else good = false;
            }
            Goo23($"7-{name}", good, facts);
            _floor = false;
            _wheel = 0f;
            if (!last) yield break;
            // Left where it is, tracked, for the cost step.
            _pedal?.Harmony.UnpatchSelf();
            _pedal = null;
            if (_driven) _driven.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            yield return Wait(2f);
            _driven = null;
        }

        private IEnumerator Goo23Skid()
        {
            var tries = new[] { (Name: "cmp", Carry: 0.8, Wobble: 1.4, Slick: false), (Name: "S1", Carry: 0.8, Wobble: 1.4, Slick: true),
                                (Name: "S2", Carry: 0.9, Wobble: 2.0, Slick: true), (Name: "S3", Carry: 0.6, Wobble: 1.0, Slick: true) };
            double comparison = 0;
            bool compared = false;
            var passed = new List<string>();
            var facts = new List<string>();
            Goo23Park();
            foreach (var one in tries)
            {
                GooPlan.SlickCarry = one.Carry;
                GooPlan.SlickWobble = one.Wobble;
                GooPlan.Slick = one.Slick;
                var drove = new Goo23Drove();
                bool last = one.Name == "S3";
                yield return Guard("goo23 skid " + one.Name, Goo23Drive(one.Name, drove, comparison, last), 60f);
                Unpin();
                _floor = false;
                _wheel = 0f;
                // The last one that drove as it should has left its car, with _driven empty.
                if (!last || _driven) yield return Guard("goo23 skid done", DrivenDone(), 20f);
                if (!drove.Ran) { facts.Add($"{one.Name}: did not run"); continue; }
                if (!one.Slick)
                {
                    comparison = drove.Travel1;
                    compared = true;
                    facts.Add($"without the skid travel turned {drove.Travel1:F0} deg at 1 s, speed {drove.Speed1:F1}");
                    continue;
                }
                bool yes = drove.Speed1 >= 10f && Mathf.Abs(drove.Travel1) < 30f && (!compared || Math.Abs(comparison) > 45) && drove.Slip >= 6f && drove.Slip <= 30f
                           && drove.Tilt < 25f && drove.Seated && drove.Steers > 20f;
                facts.Add($"{one.Name}: speed {drove.Speed1:F1}, travel {drove.Travel1:F0} at 1 s, nose off {drove.Slip:F0}, tilt {drove.Tilt:F0}, " +
                          $"seated {drove.Seated}, steers {drove.Steers:F0} deg from 7 to 9 s: {(yes ? "passes" : "fails")}");
                if (yes) passed.Add(one.Name);
            }
            GooPlan.SlickCarry = 0.8;
            GooPlan.SlickWobble = 1.4;
            GooPlan.Slick = true;
            Goo23("6-skid", passed.Count > 0,
                  $"passing: {(passed.Count > 0 ? string.Join(",", passed) : "none")}{(compared ? "" : ", no comparison drive")}. {string.Join(" | ", facts)}");
        }

        // As many puddles as may lie, the last skid's car still tracked and a second one.
        private IEnumerator Goo23Cost()
        {
            var g = _gooGround;
            if (Puddles.Count == 0) Goo23Road(8f, 1f);
            yield return Board(g.Road + g.Way * Mathf.Max(6f, g.Length - 10f), g.Way);
            yield return Wait(1f);
            // Spread out, 8 m apart: a tile holds twelve discs. What the ground round the strip doesn't take is owed far off.
            int most = (int)GooPlan.PuddleCap;
            for (int i = 0; i < 625 && Puddles.Count < most; i++)
                Goo23Road(6f + 8f * (i / 25 - 12), 0.8f, 8f * (i % 25 - 12));
            int near = Puddles.Count, pooled = Puddles.List.Count(x => x.Pooled);
            if (GooPoolFar(g.Road, out var far))
                for (int i = 0; i < most && Puddles.Count < most; i++) GooPoolOwe(far + Vector3.right * (i % 16) * 3f, 0.6, (uint)i);
            Info($"DATA goo23 cost: {pooled} pooled and {near - pooled} splats round the strip, {Puddles.Count - near} owed far off");
            yield return Wait(Mathf.Max(3f, (near - pooled) * 0.03f));
            Goo23SweepMops();
            Disasters.Cost.Reset();
            yield return Wait(5f);
            var cost = Disasters.Cost.Of(Disasters.Cost.Slot.Goo);
            double mean = cost.Ms / Math.Max(1, cost.Calls), worst = Disasters.Cost.WorstOf(Disasters.Cost.Slot.Goo);
            Goo23("cost", Puddles.Count == (int)GooPlan.PuddleCap && GooTouch.Tracked >= 2 && mean < 0.15 && worst < 1.5,
                  $"{Puddles.Count} puddles, {GooTouch.Tracked} cars: {mean:F3} ms mean, {worst:F2} ms worst, frame {Time.smoothDeltaTime * 1000f:F1} ms");
        }

        // ------------------------------------------------------------------ 8: mops and the bar

        private static float Goo23BarWidth(uint player)
        {
            var rect = CleanBar.Rect(player);
            var canvas = rect ? rect.parent as RectTransform : null;
            return canvas ? rect.rect.width / canvas.rect.width : -1f;
        }

        // The bar's letters as a share of its view's height.
        private static float Goo23Letters(uint player)
        {
            var rect = CleanBar.Rect(player);
            var canvas = rect ? rect.parent as RectTransform : null;
            var text = canvas ? rect.GetComponentInChildren<TMPro.TextMeshProUGUI>(true) : null;
            return text ? text.fontSize / canvas.rect.height : -1f;
        }

        private IEnumerator Goo23Bar()
        {
            var g = _gooGround;
            GooTouch.Clear();
            yield return Goo23Over();
            Goo23SweepMops();
            Character().GetRagdollController().Wakeup(true);
            GooPlace(g.Road + g.Way * 12f + Vector3.up * 1.2f, GooHeading(g.Way));
            yield return Wait(3f);
            var p = Goo23Road(19f, 1.5f);
            if (p == null) { Goo23("8-bar", false, "no puddle"); yield break; }
            yield return Wait(3f);
            var player = Net.LocalPlayers[0];
            var at = Character().GetPlayerPosition();
            var mops = GooMops.Mops.Where(m => m.Object).ToList();
            var far = mops.Select(m => Goo23Flat(m.Object.transform.position - at).magnitude).ToList();
            bool clear = mops.All(m => Puddles.List.All(x => Vector3.Distance(x.Place.Point, m.Object.transform.position) > x.Body + 1.5));
            float width = Goo23BarWidth(player.NetworkId);
            // 37 % of it gone, as if it had dried.
            Puddles.Take(p, 0.371, false);
            yield return Wait(1.5f);
            int percent = GooClean.Ledger.Percent;
            yield return Shot("goo23-bar-1p");
            CleanBar.Pop(player, 7);
            yield return Wait(0.45f);
            yield return Shot("goo23-bar-pop");

            var mop = mops.FirstOrDefault();
            if (mop != null)
            {
                var middle = mop.Object.transform.position;
                var eye = GooEye(middle + g.Side * 2f + Vector3.up * 1.4f, mop.Object.transform, middle + Vector3.up * 0.3f);
                yield return GooShot("goo23-mop", eye, middle);
                Unpin();
            }

            float letters = Goo23Letters(player.NetworkId);
            bool alike = false;
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            string second = "no second player: " + join.Detail;
            if (join.Ok)
            {
                yield return Until(() => CleanBar.Count == 2, 8f);
                yield return Wait(6f);
                var other = Net.LocalPlayers.FirstOrDefault(x => x.NetworkId != player.NetworkId);
                // The first's bar was made on the whole screen: it has to have followed its view.
                float first = Goo23BarWidth(player.NetworkId), its = Goo23Letters(player.NetworkId);
                float theirs = other == null ? -1f : Goo23BarWidth(other.NetworkId), read = other == null ? -1f : Goo23Letters(other.NetworkId);
                alike = first >= 0.14f && first <= 0.16f && theirs >= 0.14f && theirs <= 0.16f && its > 0.02f && Mathf.Abs(its - read) < 0.002f;
                second = $"two players: {CleanBar.Count} bars, {first:F3} and {theirs:F3} wide, letters {its:F3} and {read:F3} of the view's height " +
                         $"(alone {letters:F3}), {GooMops.Count} mops";
                yield return Shot("goo23-bar-2p");
            }
            Goo23("8-bar", mops.Count == 2 && far.All(d => d >= 2.5f && d <= 6f) && clear && width >= 0.14f && width <= 0.16f && percent == 37 && (!join.Ok || alike),
                  $"{mops.Count} mops at {string.Join(" ", far.Select(d => d.ToString("F1")))} m, clear of puddles {clear}, bar {width:F3} of the view at {percent}%; {second}");
        }

        // ------------------------------------------------------------------ 9, 10: the mop in the hand

        private void Goo23LetGo()
        {
            foreach (var keys in ClimbKeys.Values) { keys.Stick = 0; keys.Jump = keys.Grab = keys.OneHand = keys.RightOnly = false; }
            if (!_goo23Held) return;
            _goo23Held = false;
            var character = Character();
            if (character) character.GetPlayerBody().GetLeftHand().ForceUngrab();
        }

        private static void Goo23MoveThing(GameObject thing, Vector3 to)
        {
            var delta = to - thing.transform.position;
            var poses = thing.GetComponentsInChildren<Rigidbody>().Select(b => (Body: b, At: b.position + delta)).ToList();
            foreach (var (b, at) in poses)
            {
                b.position = b.transform.position = at;
                b.velocity = b.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
        }

        // The player and a mop put side by side, then the mop into the left hand. A held mop is never teleported.
        private IEnumerator Goo23Grab(Vector3 stand, Vector3 way, Outcome held, Action<GooMops.Made> got)
        {
            var mop = GooMops.Mops.FirstOrDefault(m => m.Object && m.Head);
            held.Ok = false;
            if (mop == null) yield break;
            Character().GetRagdollController().Wakeup(true);
            GooPlace(stand + Vector3.up * 0.5f, GooHeading(way));
            Goo23MoveThing(mop.Object, stand + way * 0.6f + Vector3.up * 0.8f);
            yield return Wait(1f);
            Character().GetPlayerBody().GetLeftHand().ForceGrab(mop.Object, null, true);
            _goo23Held = true;
            var keys = KeysOf(0);
            keys.OneHand = keys.Grab = true;
            yield return Wait(1.2f);
            held.Ok = mop.Object && GooMops.Holder(mop.Object) != null;
            got(mop);
        }

        // Adds up what the popups said, as they are made: the pictures' pinned camera hides the game's UI, and the bar's text with it.
        private static uint _goo23Player;
        private PatchGroup _goo23Watcher;

        private static void Goo23Popup(ModPlayer player, int percent)
        {
            if (player.NetworkId != _goo23Player) return;
            _goo23Popped += percent;
            _goo23Popups++;
        }

        private void Goo23WatchPopups()
        {
            if (_goo23Watcher != null) return;
            _goo23Player = Net.LocalPlayers[0].NetworkId;
            _goo23Watcher = ModPatches.Group(this, "test goo popups " + (++_groups), g => g.Patch(g.Method(typeof(CleanBar), "Pop"),
                postfix: new HarmonyMethod(typeof(SelfTest), nameof(Goo23Popup))));
            Check("goo23 the popup patch applies", _goo23Watcher.Active, _goo23Watcher.Error);
        }

        private void Goo23UnwatchPopups()
        {
            _goo23Watcher?.Harmony.UnpatchSelf();
            _goo23Watcher = null;
        }

        private int Goo23Keepers(float clear = -100f)
        {
            int keepers = 0;
            foreach (float along in new[] { 34f, 42f, 50f, 58f, 66f, 28f })
                if (keepers < 3 && Mathf.Abs(along - clear) > 5f && Goo23Road(along, 0.8f) != null) keepers++;
            return keepers;
        }

        private IEnumerator Goo23Mop()
        {
            var g = _gooGround;
            var player = Net.LocalPlayers[0];
            // Three puddles out of the way keep the clean-up going.
            Puddles.Clear();
            var p = Goo23Road(16f, 1.2f);
            int keepers = Goo23Keepers();
            if (p == null) { Goo23("9-mop", false, "no road puddle"); yield break; }
            _goo23Popped = _goo23Popups = 0;
            Goo23WatchPopups();
            if (GooMops.Count == 0) yield return Wait(3f);
            var held = new Outcome();
            GooMops.Made mop = null;
            // So far from the rim that the mop doesn't wipe before the walk.
            yield return Goo23Grab(p.Place.Point - g.Way * ((float)p.Body + 2.3f), g.Way, held, m => mop = m);
            if (!held.Ok) { Goo23("9-mop", false, $"no mop in the hand (mop {mop != null}, {GooMops.Count} mops)"); yield break; }
            var eye = GooEye(p.Place.Point + g.Side * 3.5f - g.Way * 1f + Vector3.up * 2f, mop.Object.transform, p.Place.Point + Vector3.up * 0.3f);
            yield return Pin(eye, p.Place.Point + Vector3.up * 0.4f);
            var keys = KeysOf(0);
            float began = Time.time, touched = -1f, gone = -1f, next = 0f, nearest = float.MaxValue;
            int picture = 0;
            float traced = 0f;
            var trace = new List<string>();
            while (Time.time - began < 14f && gone < 0f && mop.Object)
            {
                var head = mop.Head.bounds.center;
                var to = Goo23Flat(p.Place.Point - head);
                nearest = Mathf.Min(nearest, to.magnitude);
                // The head is brought to the middle and kept there: the puddle shrinks away from one left at its rim.
                if (to.magnitude > 0.4f) keys.Heading = GooHeading(to);
                keys.Stick = to.magnitude > 0.4f ? 0.3f : 0f;
                if (Time.time >= traced)
                {
                    traced = Time.time + 0.5f;
                    trace.Add($"{to.magnitude:F2}/{p.Body + 0.3:F2}/{head.y - p.Place.Point.y:F2}");
                }
                // The mod's step of this frame has already wiped for its length.
                if (touched < 0f && p.Amount < 1) { touched = Time.time - Time.deltaTime; next = Time.time; }
                if (touched >= 0f && picture < 6 && Time.time >= next)
                {
                    next += 0.5f;
                    StartCoroutine(Shot($"goo23-wipe-{++picture}"));
                }
                if (p.Gone || p.Amount <= 0) gone = Time.time;
                yield return null;
            }
            keys.Stick = 0f;
            yield return Wait(1f);
            Unpin();
            bool holds = mop.Object && GooMops.Holder(mop.Object)?.NetworkId == player.NetworkId;
            float took = gone >= 0f && touched >= 0f ? gone - touched : -1f;
            Info($"DATA goo23 9-mop head from the middle / mop's reach / head's height, m, twice a second: {string.Join(" ", trace)}");
            Info($"DATA goo23 credit mop player={player.NetworkId} share={GooClean.Ledger.Share(player.NetworkId):F2} popups={_goo23Popups}");
            Goo23("9-mop", holds && took >= GooPlan.MopTakes * p.Weight - 0.1 && took <= 4.5f && _goo23Popups > 0,
                  $"holder is the player {holds}, gone {took:F1} s after the head first wiped, head came to {nearest:F2} m, popups {_goo23Popups}, {keepers} keepers");
        }

        // ------------------------------------------------------------------ the game's own grab

        private static List<string> GooHear(out Action stop)
        {
            var lines = new List<string>();
            EventHandler<LogEventArgs> hear = (_, e) => lines.Add(e.Data?.ToString() ?? "");
            Plugin.Write.LogEvent += hear;
            stop = () => Plugin.Write.LogEvent -= hear;
            return lines;
        }

        private static RagdollHandJoint[] GooHands()
        {
            var body = Character().GetPlayerBody();
            return new[] { body.GetLeftHand(), body.GetRightHand() };
        }

        // How far a palm is from the nearest part of a thing.
        private static float GooPalm(RagdollHandJoint hand, GameObject thing)
        {
            var palm = hand.GetAnchorTransform().position;
            float least = float.MaxValue;
            foreach (var c in thing.GetComponentsInChildren<Collider>())
                if (!c.isTrigger) least = Mathf.Min(least, Vector3.Distance(palm, c.bounds.ClosestPoint(palm)));
            return least;
        }

        private static string GooHandsSay(GameObject thing) =>
            string.Join("; ", GooHands().Select((h, i) =>
                $"{(i == 0 ? "left" : "right")} pointing {h.IsPointing()}, grabbing {h.IsGrabbing()} " +
                $"'{(h.GetGrabbingObject() ? h.GetGrabbingObject().name : "nothing")}', palm {GooPalm(h, thing):F2} m from it"));

        // Walks towards a place with both arms out, looking further down as long as it gets nothing, until the game's own
        // grab has what is wanted. A hand that took hold of something else lets go and tries again.
        private IEnumerator GooReach(Func<Vector3> target, Func<bool> got, float[] pitches, Outcome held)
        {
            var keys = KeysOf(0);
            keys.OneHand = keys.RightOnly = false;
            held.Ok = false;
            float began = Time.time, letGo = 0f;
            while (Time.time - began < 8f && !got())
            {
                if (GooHands().Any(h => h.IsGrabbing())) letGo = Time.time + 0.4f;
                keys.Grab = Time.time >= letGo;
                keys.Pitch = pitches[Mathf.Min((int)((Time.time - began) / 2f), pitches.Length - 1)];
                var to = Goo23Flat(target() - Character().GetPlayerPosition());
                if (to.magnitude > 0.3f) keys.Heading = GooHeading(to);
                keys.Stick = to.magnitude > 0.6f ? 0.3f : 0f;
                yield return null;
            }
            keys.Stick = 0f;
            held.Ok = got();
        }

        private static Vector3 GooHandleAt(GooMops.Made mop)
        {
            var handle = mop.Object.GetComponentsInChildren<Renderer>().Where(r => r != mop.Head)
                .OrderByDescending(r => r.bounds.size.sqrMagnitude).FirstOrDefault();
            return handle ? handle.bounds.center : mop.Object.transform.position;
        }

        // Turned so that its handle runs one way from the head, the head at a place. Before any hand is near it.
        private static void GooLayFlat(GooMops.Made mop, Vector3 headAt, Vector3 along)
        {
            var pivot = mop.Head.bounds.center;
            var turn = Quaternion.FromToRotation((GooHandleAt(mop) - pivot).normalized, along);
            var poses = mop.Object.GetComponentsInChildren<Rigidbody>()
                .Select(b => (Body: b, At: pivot + turn * (b.position - pivot), Turn: turn * b.rotation)).ToList();
            foreach (var (body, at, rotation) in poses)
            {
                body.transform.SetPositionAndRotation(at, rotation);
                body.position = at;
                body.rotation = rotation;
                body.velocity = body.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            Goo23MoveThing(mop.Object, mop.Object.transform.position + headAt - mop.Head.bounds.center);
        }

        // ------------------------------------------------------------------ 9r: taken and swung as a person does it

        private IEnumerator Goo23MopReal((float far, bool rim)[] tries = null)
        {
            var g = _gooGround;
            var player = Net.LocalPlayers[0];
            uint id = player.NetworkId;
            var keys = KeysOf(0);
            Goo23LetGo();
            keys.Grab = keys.OneHand = false;
            var lines = GooHear(out var stop);
            var passes = new List<string>();
            int passed = 0;
            if (tries == null) tries = new[] { (0.25f, false), (0.85f, false), (1.45f, false), (0.85f, true) };
            bool listed = false;
            try
            {
                // The walk line crosses the handle this far from the head. A rim pass is a child's: stand just off the
                // goo and swing.
                foreach (var (far, rim) in tries)
                {
                    string name = rim ? "rim" : $"{far}";
                    keys.Grab = keys.OneHand = keys.RightOnly = false;
                    keys.Stick = 0f;
                    keys.Pitch = 0f;
                    lines.Clear();
                    // Clear of vehicles: a player or a free hand against one stays out of reach.
                    Puddle p = null;
                    float along = 16f;
                    for (int n = 0; n <= 3 && p == null; n++)
                    {
                        Puddles.Clear();
                        along = 16f + 8f * n;
                        var laid = Goo23Road(along, 1.2f);
                        if (laid == null) continue;
                        var car = Object.FindObjectsOfType<PlayerVehicle>()
                            .OrderBy(v => (v.transform.position - laid.Place.Point).sqrMagnitude).FirstOrDefault();
                        float near = car ? Vector3.Distance(car.transform.position, laid.Place.Point) : float.MaxValue;
                        Info($"DATA goo23 9r {name}: puddle {along:F0} m along, nearest vehicle {(car ? $"{car.name} {near:F1} m" : "none")}");
                        if (near > 6f) p = laid;
                    }
                    if (p == null) { passes.Add($"{name}: no clear strip"); continue; }
                    Goo23Keepers(along);
                    var cross = p.Place.Point - g.Way * 3f;
                    var stand = cross - g.Way * 3.5f;
                    Character().GetRagdollController().Wakeup(true);
                    GooPlace(stand + g.Side * 8f + Vector3.up * 0.5f, GooHeading(g.Way));
                    yield return Wait(1f);
                    Func<GooMops.Made> free = () => GooMops.Mops.FirstOrDefault(m => m.Object && m.Head && GooMops.Holder(m.Object) == null);
                    // The game's own spawn when none is left.
                    if (free() == null) GooMops.LayAt(cross + Vector3.up * 0.2f, g.Side, 1);
                    yield return Until(() => free() != null, 8f);
                    var mop = free();
                    if (mop == null) { passes.Add($"{name}: no mop"); continue; }
                    GooLayFlat(mop, cross - g.Side * far + Vector3.up * 0.2f, g.Side);
                    yield return Wait(1.5f);
                    if (!listed)
                    {
                        listed = true;
                        Goo23MopParts(mop);
                    }
                    GooPlace(stand + Vector3.up * 0.5f, GooHeading(g.Way));
                    yield return Wait(1f);
                    Func<Vector3> at = () => mop.Head.bounds.center + Goo23Flat(GooHandleAt(mop) - mop.Head.bounds.center).normalized * far;
                    var held = new Outcome();
                    yield return GooReach(at, () => mop.Object && GooMops.Holder(mop.Object) != null, new[] { 50f, 50f, 70f, 85f }, held);
                    if (!held.Ok)
                    {
                        passes.Add($"{name}: the game's grab did not take the mop ({GooHandsSay(mop.Object)})");
                        continue;
                    }
                    var hand = GooHands().First(h => h.GetGrabbingObject() && h.GetGrabbingObject().transform.IsChildOf(mop.Object.transform));
                    float got = Vector3.Distance(hand.GetAnchorTransform().position, mop.Head.bounds.center);
                    string grab = Mathf.Abs(got - far) > 0.3f ? $", asked {far:F2}, got {got:F2}" : "";
                    Info($"DATA goo23 9r {name}: held at pitch {keys.Pitch:F0} by '{hand.GetGrabbingObject().name}', " +
                         $"{got:F2} m from the head{grab}; {GooHandsSay(mop.Object)}");

                    // Only the hand that holds it goes on grabbing: a free hand takes the ground and pins the player.
                    var mine = GooHands().Select(h => h.GetGrabbingObject() && h.GetGrabbingObject().transform.IsChildOf(mop.Object.transform)).ToArray();
                    keys.OneHand = mine[0] && !mine[1];
                    keys.RightOnly = mine[1] && !mine[0];
                    keys.Grab = true;
                    keys.Stick = 0f;
                    keys.Pitch = 0f;
                    yield return Wait(0.4f);

                    float began = Time.time, touched = -1f, gone = -1f;
                    bool dropped = false;
                    Func<float> from = () => Goo23Flat(Character().GetPlayerPosition() - p.Place.Point).magnitude;
                    float halt = (float)p.Place.Radius + (rim ? 0.3f : 0.5f);
                    while (Time.time - began < 8f && gone < 0f && from() > halt)
                    {
                        keys.Heading = GooHeading(Goo23Flat(p.Place.Point - Character().GetPlayerPosition()));
                        keys.Stick = 0.3f;
                        if (touched < 0f && p.Amount < 1) touched = Time.time - Time.deltaTime;
                        if (p.Gone || p.Amount <= 0) gone = Time.time;
                        yield return null;
                    }
                    keys.Stick = 0f;
                    float towards = GooHeading(Goo23Flat(p.Place.Point - Character().GetPlayerPosition()));
                    began = Time.time;
                    float traced = 0f;
                    var trace = new List<string>();
                    bool shot = false;
                    while (Time.time - began < 8f && gone < 0f && mop.Object)
                    {
                        float t = Time.time - began;
                        keys.Heading = towards + ((int)(t / 0.4f) % 2 == 0 ? 40f : -40f);
                        keys.Pitch = (int)(t / 0.7f) % 2 == 0 ? 10f : 45f;
                        keys.Stick = rim ? 0f : 0.15f;
                        bool holds = GooMops.Holder(mop.Object) != null;
                        if (!holds && !dropped)
                        {
                            dropped = true;
                            Info($"DATA goo23 9r {name}: the mop left the hand at {t:F1} s; {GooHandsSay(mop.Object)}");
                        }
                        if (Time.time >= traced)
                        {
                            traced = Time.time + 0.5f;
                            var local = p.Local(mop.Head.bounds.center);
                            var has = GooHands().Select(h => h.GetGrabbingObject() ? h.GetGrabbingObject().name : "-").ToArray();
                            trace.Add($"{local.z:F2}/{new Vector2(local.x, local.y).magnitude:F2}/" +
                                      $"{(CleanRules.MopOn(local.x, local.y, local.z, p.Place.Radius, false) ? "on" : "off")}/{p.Amount:F2}/" +
                                      $"{(holds ? "held" : "free")}/{from():F2}/{has[0]}/{has[1]}");
                        }
                        if (touched < 0f && p.Amount < 1) touched = Time.time - Time.deltaTime;
                        if (!shot && t > 1.5f) { shot = true; StartCoroutine(Shot($"goo23-swing-{(rim ? "rim" : $"{(int)(far * 100)}")}")); }
                        if (p.Gone || p.Amount <= 0) gone = Time.time;
                        yield return null;
                    }
                    keys.Stick = 0f;
                    keys.Pitch = 0f;
                    float took = gone >= 0f && touched >= 0f ? gone - touched : -1f;
                    bool credited = GooClean.Ledger.Share(id) > 0;
                    bool said = lines.Any(l => l.StartsWith($"goo mop: player {id} holds one"));
                    Info($"DATA goo23 9r {name}: head over the plane / from the middle / MopOn / amount / held / player from the middle / left / right, " +
                         $"twice a second: {string.Join(" ", trace)}");
                    bool ok = !dropped && took >= 0f && took <= (rim ? 4f : 6f) && credited && said;
                    if (ok) passed++;
                    passes.Add($"{name}: held to the end {!dropped}, gone {took:F1} s after the first wipe, credited {credited}, logged {said}{grab}");
                    keys.Grab = false;
                    yield return Wait(1.5f);
                }
            }
            finally
            {
                stop();
                keys.Grab = keys.OneHand = keys.RightOnly = false;
                keys.Stick = keys.Pitch = 0f;
            }
            Goo23("9r-mop-real", passed == tries.Length, string.Join(" | ", passes));
        }

        // What of a mop a hand could take: every collider and renderer, from the head's middle.
        private void Goo23MopParts(GooMops.Made mop)
        {
            var head = mop.Head.bounds.center;
            string Part(Component c, Bounds b)
            {
                var body = c.GetComponentInParent<Rigidbody>();
                return $"{c.name} on {(body ? body.name : "no body")}, size {b.size.x:F2} {b.size.y:F2} {b.size.z:F2}, " +
                       $"{Vector3.Distance(b.center, head):F2} m from the head";
            }
            var colliders = mop.Object.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger).ToList();
            foreach (var c in colliders) Info($"DATA goo23 9r mop collider {Part(c, c.bounds)}");
            foreach (var r in mop.Object.GetComponentsInChildren<Renderer>()) Info($"DATA goo23 9r mop renderer {Part(r, r.bounds)}");
            bool stick = colliders.Any(c => Vector3.Distance(c.bounds.center, head) > 0.3f);
            Info("DATA goo23 9r mop: " + (stick ? "there is a collider away from the head"
                : "the handle has no collider of its own, so nobody can hold the stick elsewhere and the passes are one grab"));
        }

        private IEnumerator Goo23Wall()
        {
            var g = _gooGround;
            if (!g.Walled) { Goo23("10-wall", false, "no wall"); yield break; }
            var p = Goo23Lay(g.Foot + Vector3.up * 1.2f, g.Out, -g.Out, 0.9f);
            if (p == null) { Goo23("10-wall", false, "the wall splat didn't stay"); yield break; }
            var stand = GooDown(g.Foot + g.Out * 2f + Vector3.up * 3f, out var floor) ? floor.point : g.Foot + g.Out * 2f;
            var held = new Outcome();
            GooMops.Made mop = null;
            yield return Goo23Grab(stand, -g.Out, held, m => mop = m);
            if (!held.Ok) { Goo23("10-wall", false, $"no mop in the hand ({GooMops.Count} mops)"); yield break; }
            var eye = GooEye(p.Place.Point + g.Face * 3.5f + g.Out * 2f + Vector3.up * 1f, mop.Object.transform, p.Place.Point + g.Out * 0.3f);
            yield return Pin(eye, p.Place.Point);
            var keys = KeysOf(0);
            keys.Heading = GooHeading(-g.Out);
            float began = Time.time, touched = -1f, gone = -1f, next = 0f;
            var distances = new List<string>();
            bool walking = true, shot = false;
            while (Time.time - began < 12f && gone < 0f && mop.Object)
            {
                float off = Vector3.Dot(mop.Head.bounds.center - p.Place.Point, p.Place.Normal);
                float hip = Vector3.Dot(Character().GetHipRigidbody().position - p.Place.Point, p.Place.Normal);
                if (Time.time >= next) { next = Time.time + 0.25f; distances.Add(off.ToString("F2")); }
                // Up to 0.8 m from the wall, then on with a light push.
                walking &= hip > 0.8f;
                keys.Stick = walking ? 0.4f : 0.2f;
                if (touched < 0f && p.Amount < 1) touched = Time.time - Time.deltaTime;
                if (!shot && touched >= 0f && Time.time - touched > 1f) { shot = true; StartCoroutine(Shot("goo23-wall-wipe")); }
                if (p.Gone || p.Amount <= 0) gone = Time.time;
                yield return null;
            }
            keys.Stick = 0f;
            float took = gone >= 0f && touched >= 0f ? gone - touched : -1f;
            // The lower bounds: n fixed steps span n-1 intervals, so at fast frames the time reads just under MopTakes.
            Goo23("10-wall", took >= GooPlan.MopTakes * p.Weight - 0.1 && took <= 6f, $"gone {took:F1} s after the first wipe; head off the wall's plane, m: {string.Join(" ", distances)}");
        }

        // ------------------------------------------------------------------ 11: the station's hose

        // What the hose's puddle was: "goopool" asks.
        private bool _goo23HosePooled, _goo23HoseWet, _goo23HoseGone;

        private IEnumerator Goo23Hose()
        {
            _goo23HosePooled = _goo23HoseWet = _goo23HoseGone = false;
            yield return Wait(1f);
            var hose = GooNearest(Object.FindObjectsOfType<FireTruckHose>().Where(h => !h.GetComponentInParent<PortableHosePipe>()))
                       ?? GooNearest(Object.FindObjectsOfType<FireTruckHose>());
            if (!hose) { Goo23("11-hose", false, "no hose loaded"); yield break; }
            var owner = hose.GetComponentInParent<PlayerVehicle>();
            var out_ = Goo23Flat(hose.transform.position - (owner ? owner.transform : hose.transform.root).position);
            if (out_.sqrMagnitude < 0.5f) out_ = Goo23Flat(hose.transform.forward);
            out_.Normalize();
            var stand = GooHit(hose.transform.position + out_ * 1.5f);
            if (stand.y > hose.transform.position.y + 1f) stand = hose.transform.position + out_ * 1.5f;
            Character().GetRagdollController().Wakeup(true);
            GooPlace(stand + Vector3.up * 0.5f, GooHeading(out_));
            yield return Wait(3f);
            Character().GetPlayerBody().GetLeftHand().ForceGrab(hose.gameObject, null, true);
            _goo23Held = true;
            var keys = KeysOf(0);
            keys.OneHand = keys.Grab = true;
            yield return Wait(1.5f);
            var held = Object.FindObjectsOfType<FireTruckHose>().FirstOrDefault(h => h.IsPlayersGrabbing());
            var spray = held ? GooSpray(held, "waterParticleSystem") : null;
            if (!spray) { Goo23("11-hose", false, $"held {held != null}, no spray"); yield break; }
            var nozzle = spray.transform.position;
            var flat = Goo23Flat(spray.transform.forward).normalized;
            var point = nozzle + flat * 2.5f;
            if (!Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out var below, 20f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
            {
                Goo23("11-hose", false, $"no ground 2.5 m along the nozzle at {nozzle}");
                yield break;
            }
            var player = Net.LocalPlayers[0].NetworkId;
            var eye = GooEye(below.point + Vector3.Cross(Vector3.up, flat) * 4f + Vector3.up * 2.2f, held.transform.root, below.point + Vector3.up * 0.3f);
            yield return Pin(eye, Vector3.Lerp(nozzle, below.point, 0.6f));
            // A new tally from here to the end, all of it laid before any is cleaned, as in a leak: this puddle and the three
            // that stay for the next step.
            Puddles.Clear();
            var p = Goo23Lay(below.point, below.normal, flat, 1.2f);
            int keepers = Goo23Keepers();
            _goo23Popped = _goo23Popups = 0;
            Goo23WatchPopups();
            if (p == null) { Goo23("11-hose", false, "no puddle there"); yield break; }
            float began = Time.time, touched = -1f, gone = -1f, next = 0f;
            int picture = 0;
            _goo23HosePooled = p.Pooled;
            while (Time.time - began < 8f && (gone < 0f || picture < 6))
            {
                _goo23HoseWet |= p.Wet;
                if (touched < 0f && p.Amount < 1) { touched = Time.time - Time.deltaTime; next = Time.time; }
                if (touched >= 0f && picture < 6 && Time.time >= next)
                {
                    next += 0.35f;
                    StartCoroutine(Shot($"goo23-hose-{++picture}"));
                }
                if (gone < 0f && (p.Gone || p.Amount <= 0)) gone = Time.time;
                yield return null;
            }
            yield return Wait(1f);
            float took = gone >= 0f && touched >= 0f ? gone - touched : -1f;
            _goo23HoseGone = gone >= 0f;
            double credit = GooClean.Ledger.Share(player);
            Info($"DATA goo23 credit hose player={player} share={credit:F2} popups={_goo23Popups}");
            Goo23("11-hose", took >= GooPlan.WashTakes * p.Weight - 0.1 && took <= 2.5f && credit > 0.5 && _goo23Popups > 0,
                  $"gone {took:F1} s after the water first counted, the player credited {credit:F2}, popups {_goo23Popups}, {keepers} keepers");
        }

        // ------------------------------------------------------------------ 12, 13: all clean, and Stop all

        private IEnumerator Goo23Clean()
        {
            var player = Net.LocalPlayers[0];
            var at = Character().GetPlayerPosition();
            var held = new Outcome();
            GooMops.Made mop = null;
            var forward = Goo23Flat(Character().GetPlayerRotation() * Vector3.forward).normalized;
            yield return Goo23Grab(GooDown(at + Vector3.up, out var under) ? under.point : at, forward, held, m => mop = m);
            int left = Puddles.Count;
            GooClean.Rate = 60;
            float began = Time.time;
            yield return Until(() => !GooEvent.Live, 16f);
            float took = Time.time - began;
            GooClean.Rate = 0;
            bool over = !GooEvent.Live;
            int percent = GooClean.Ledger.Percent;
            var said = GooClean.Ledger.EndText(player.NetworkId);
            yield return Wait(0.5f);
            Goo23UnwatchPopups();
            bool matches = _goo23Popped > 0 && said == GooTexts.Cleaned(_goo23Popped);

            var here = Character().GetPlayerPosition();
            var near = GooMops.Mops.Where(m => m.Object && Vector3.Distance(m.Object.transform.position, here) <= 40f).Select(m => m.Object).ToList();
            yield return Wait(20f);
            bool kept = held.Ok && mop.Object && GooMops.Holder(mop.Object) != null && near.All(m => m);
            int before = GooMops.Count;

            Goo23LetGo();
            GooPlace(GooMuseum + Vector3.up * 1.2f, 0f);
            float left_ = Time.time;
            yield return Until(() => GooMops.Count == 0, 6f);
            float cleared = Time.time - left_;
            Goo23("12-clean", over && percent == 100 && matches && kept && GooMops.Count == 0,
                  $"{left} puddles left: over {over} after {took:F1} s at {percent}%, said '{said}', popups summed to {_goo23Popped}% in {_goo23Popups}; " +
                  $"20 s with a mop held: kept {kept} ({near.Count} near); 300 m away: {before} mops to {GooMops.Count} in {cleared:F1} s");
        }

        private IEnumerator Goo23Stop()
        {
            var g = _gooGround;
            yield return Teleport(g.Road);
            var a = Goo23Road(8f, 1.2f);
            var b = Goo23Road(14f, 1.2f);
            yield return Wait(3f);
            int mops = GooMops.Count, puddles = Puddles.Count;
            Engine.StopAll();
            yield return GooSeconds(3.5f);
            bool sunk = Puddles.Count == 0 && !GooEvent.Live && CleanBar.Count == 0 && GooTouch.Tracked == 0;
            string facts = $"{puddles} puddles and {mops} mops down; 3.5 s after: {Puddles.Count} puddles, live {GooEvent.Live}, {CleanBar.Count} bars, {GooTouch.Tracked} cars";
            yield return GooSeconds(1.5f);
            var things = Object.FindObjectsOfType<GameObject>().Where(o => o.name.StartsWith("Disasters goo")).Select(o => o.name).ToList();
            Goo23("13-stop", a != null && b != null && mops > 0 && sunk && things.Count == 0 && GooMops.Count == mops,
                  $"{facts}; {things.Count} objects of it left {string.Join(", ", things.Distinct().Take(6))}; {GooMops.Count} mops still standing");
        }
    }
}
#endif
