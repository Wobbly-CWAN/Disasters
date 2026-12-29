// Part "goo14walls", last step: a real mop and a real hose in the player's hand on the cover. Pictures
// goo9cover-walls-6-mop-before/-after and -7-hose-before/-after, each pair from one pinned camera.
#if !NET6_0_OR_GREATER
using System.Collections;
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
        private Vector3 _goo14MopSpot;
        private GameObject _goo14Engine;

        private IEnumerator Goo14MopAndHose(Vector3 centre)
        {
            var patch = ModPatches.Group(this, "test goo keys " + (++_groups), g => g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"),
                postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
            Check("goo14walls the input patch applies", patch.Active, patch.Error);
            Unpin();
            yield return Teleport(centre);
            yield return Wait(4f);
            yield return Goo14Mop(centre);
            Goo23LetGo();
            yield return Teleport(centre);
            yield return Wait(5f);
            yield return Goo14Hose(centre);
            GooWipe.On = true;
            Goo23LetGo();
            Unpin();
            if (_goo14Engine)
            {
                yield return Wait(1f);
                Spawned.Remove(_goo14Engine);
                _goo14Engine = null;
            }
            Goo23SweepMops();
            patch.Harmony.UnpatchSelf();
        }

        private IEnumerator Goo14Mop(Vector3 centre)
        {
            var spot = GooPool.CoverSpots(centre, 60f).FirstOrDefault(s => Goo14Sky(s + Vector3.up * 1f));
            if (spot == default) { Check("goo14walls a flat spot of cover to mop", false, "none within 60 m"); yield break; }
            _goo14MopSpot = spot;
            var way = Vector3.forward;
            var eye = spot - way * 3f + Vector3.right * 4f + Vector3.up * 4.5f;
            var stand = spot - way * 1.6f;
            // From the camera's side, clear of the patch, for the first picture.
            GooPlace(spot - way * 10f + Vector3.up * 1.5f, GooHeading(way));
            yield return Pin(eye, spot);
            yield return Wait(4f);
            yield return PinnedShot("goo9cover-walls-6-mop-before");
            GooMops.LayAt(stand + Vector3.up * 0.3f, Vector3.right, 1);
            var made = new Outcome();
            yield return Until(() => GooMops.Mops.Any(m => m.Object && m.Head), 10f, made);
            var held = new Outcome();
            GooMops.Made mop = null;
            if (made.Ok) yield return Goo23Grab(stand, way, held, m => mop = m);
            if (!held.Ok) { Check("goo14walls a mop in the hand", false, $"laid {made.Ok}"); yield break; }
            int before = GooWipe.Mopped;
            var keys = KeysOf(0);
            // Forth and back over the patch.
            for (int i = 0; i < 12; i++)
            {
                var to = Goo23Flat(spot + Vector3.right * (i % 4 < 2 ? 1.2f : -1.2f) - GooMops.HeadAt(mop));
                if (to.magnitude > 0.4f) keys.Heading = GooHeading(to);
                keys.Stick = to.magnitude > 0.4f ? 0.3f : 0f;
                yield return Wait(2f);
            }
            keys.Stick = 0f;
            Info($"DATA goo14walls mop: spot {spot}, head {GooMops.HeadAt(mop)}, {GooWipe.Mopped - before} wipes took something in 24 s");
            Check("goo14walls a held mop wipes the cover", GooWipe.Mopped - before > 10, $"{GooWipe.Mopped - before}");
            Goo23LetGo();
            Goo23SweepMops();
            GooPlace(spot - way * 10f + Vector3.up * 1.5f, GooHeading(way));
            yield return Wait(3f);
            yield return PinnedShot("goo9cover-walls-6-mop-after");
            Unpin();
        }

        // A spot of cover to stand on, with goo 3 m ahead and where the water comes down, and room for an engine beside it.
        private static bool Goo14HosePlace(Vector3 centre, Vector3 mopped, out Vector3 stand, out Vector3 way, out Vector3 at, out Quaternion turn)
        {
            foreach (var spot in GooPool.CoverSpots(centre, 60f))
            {
                if (Goo23Flat(spot - mopped).magnitude < 12f || !Goo14Sky(spot + Vector3.up)) continue;
                for (int a = 0; a < 360; a += 45)
                {
                    way = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                    stand = GooHit(spot - way * 3f);
                    if (Mathf.Abs(stand.y - spot.y) > 0.5f || GooPool.CoverSpots(stand, 2f).Count == 0
                        || GooPool.CoverSpots(spot + way * 7.5f, 3f).Count == 0) continue;
                    var from = stand;
                    var search = new RoadSpot.Search
                    {
                        Near = stand, Least = 6f, Most = 7f, Road = false, Level = true, Headings = new[] { (float)a, a + 90f },
                        Allowed = g => Goo23Flat(g - from).magnitude > 5f,
                    };
                    if (RoadSpot.Step(search, 100, out at, out turn) == true) return true;
                }
            }
            stand = way = at = default;
            turn = default;
            return false;
        }

        private IEnumerator Goo14Hose(Vector3 centre)
        {
            if (!Goo14HosePlace(centre, _goo14MopSpot, out var stand, out var aim, out var at, out var turned))
            {
                Check("goo14walls a place on the cover for a hose", false, "none within 60 m");
                yield break;
            }
            if (!Spawned.Make("c5c0efc7cfbdb8445bec8e1c3195b4a7", at + Vector3.up * 0.6f, turned, made => _goo14Engine = made))
            {
                Check("goo14walls an engine by the cover", false, "can't be made");
                yield break;
            }
            var there = new Outcome();
            yield return Until(() => _goo14Engine, 15f, there);
            if (!there.Ok) { Check("goo14walls an engine by the cover", false, "never came"); yield break; }
            yield return Wait(4f);
            var hose = GooNearest(_goo14Engine.GetComponentsInChildren<FireTruckHose>().ToList());
            if (!hose) { Check("goo14walls an engine by the cover", false, "it has no hose"); yield break; }
            Info($"DATA goo14walls hose: engine at {at}, stand {stand}, {Goo23Flat(hose.transform.position - stand).magnitude:F1} m from its stowed hose");
            Character().GetRagdollController().Wakeup(true);
            GooPlace(stand + Vector3.up * 0.5f, GooHeading(aim));
            yield return Wait(3f);
            GooWipe.On = false;
            Character().GetPlayerBody().GetLeftHand().ForceGrab(hose.gameObject, null, true);
            _goo23Held = true;
            var keys = KeysOf(0);
            keys.OneHand = keys.Grab = true;
            yield return Wait(2f);
            var held = Object.FindObjectsOfType<FireTruckHose>().FirstOrDefault(h => h.IsPlayersGrabbing());
            if (!held) { Check("goo14walls a hose in the hand", false, "not held"); yield break; }
            // Turned until the water comes down on cover.
            var point = Vector3.zero;
            for (int turn = 0; turn < 8 && point == Vector3.zero; turn++)
            {
                var way = held.transform.forward;
                var from = held.transform.position + way * 0.6f;
                if ((Physics.Raycast(from, way, out var hit, GooWipe.HoseReach, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                     || Physics.Raycast(from + way * GooWipe.HoseReach, Vector3.down, out hit, 15f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                    && GooPool.CoverSpots(hit.point, 5f).Count > 0) point = hit.point;
                else
                {
                    Info($"DATA goo14walls hose turn {turn}: forward {way}, water at {hit.point}, nearest cover spot " +
                         $"{GooPool.CoverSpots(hit.point, 30f).Select(s => Vector3.Distance(s, hit.point)).DefaultIfEmpty(-1f).First():F1} m off");
                    var spots = GooPool.CoverSpots(held.transform.position, 12f);
                    // Toward cover if there is any, else on round.
                    keys.Heading = spots.Count > 0 && turn % 2 == 0 ? GooHeading(Goo23Flat(spots[spots.Count - 1] - held.transform.position))
                        : GooHeading(Quaternion.Euler(0f, 45f, 0f) * Goo23Flat(way));
                    keys.Stick = 0.15f;
                    yield return Wait(1f);
                    keys.Stick = 0f;
                    yield return Wait(1f);
                }
            }
            Info($"DATA goo14walls hose: nozzle {held.transform.position}, forward {held.transform.forward}, lands {point}, " +
                 $"{Goo23Flat(point - Character().GetPlayerPosition()).magnitude:F1} m ahead; player on cover {GooPool.CoverSpots(Character().GetPlayerPosition(), 2f).Count > 0}");
            if (point == Vector3.zero) { Check("goo14walls the hose reaches cover", false, "no cover under the water at any turn"); yield break; }
            var side = Vector3.Cross(Vector3.up, Goo23Flat(held.transform.forward).normalized);
            var eye = GooEye(point + side * 5f + Vector3.up * 3.5f, held.transform.root, point);
            yield return Pin(eye, point);
            yield return Wait(2f);
            yield return PinnedShot("goo9cover-walls-7-hose-before");
            int before = GooWipe.Hosed;
            GooWipe.On = true;
            yield return Wait(10f);
            Info($"DATA goo14walls hose: {GooWipe.Hosed - before} washes took something in 10 s");
            Check("goo14walls a held hose washes the cover", GooWipe.Hosed - before > 10, $"{GooWipe.Hosed - before}");
            yield return PinnedShot("goo9cover-walls-7-hose-after");
        }
    }
}
#endif
