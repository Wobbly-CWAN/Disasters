// Mode = coast: the outermost beach on each side, boats with and without a driver on the open sea, and someone in the water. Eight
// minutes at most: what doesn't fit is skipped and says so. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const float CoastMost = 480f;
        private const string JetSki = "39108366795faf54dbd88f73d2025db6", SpeedBoat = "1a1103b468753534ca67f6899933f15d",
                             MotorBoat = "9d3f45f1f8b9aec43a575d90f1eb7603", Tug = "6e6698f991345d9458e9dc07f935211f";

        // From the game's terrain, a few metres in from the farthest dry point on each side.
        private static readonly (string Name, Vector3 At)[] FarBeaches =
        {
            ("east", new Vector3(1355, 0, 790)), ("west", new Vector3(-1340, 0, 685)), ("north", new Vector3(-555, 0, 1415)), ("south", new Vector3(-1155, 0, -1370)),
        };

        // 200 by 900 m of empty deep water round it, and one past 1,250 m, where 0.1.0 let go of every driver.
        private static readonly Vector3 OpenSea = new Vector3(-950, 0, -950), FarSea = new Vector3(-1380, 0, -900);

        private static float _throttle;
        private float _coastBegan;

        private static void Throttle(ref BoatInput boatInput)
        {
            if (_throttle == 0f) return;
            boatInput.acceleration = _throttle;
            boatInput.steering = 0f;
        }

        private IEnumerator CoastRun()
        {
            yield return Ready();
            HookLog(null);
            _coastBegan = Time.time;
            yield return AtSea("jet ski at full speed near the funnel", OpenSea, JetSki, Tug, 1f);
            yield return AtSea("speedboat, stopped, past 1,250 m", FarSea, SpeedBoat, MotorBoat, 0f);
            foreach (var beach in FarBeaches)
            {
                if (Late("B291 " + beach.Name, 65f)) continue;
                yield return Guard("B291 the outermost beach, " + beach.Name, OnBeach(beach.Name, beach.At), 75f);
                yield return PlayerDone();
            }
            if (!Late("B293 in the sea", 60f))
            {
                yield return Guard("B293 someone in the sea", InTheSea(), 60f);
                yield return PlayerDone();
            }
            UnhookLog();
            Check("B291 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            Info($"DATA B291 the section took {Time.time - _coastBegan:F0} s");
        }

        private IEnumerator AtSea(string what, Vector3 at, string driven, string empty, float throttle)
        {
            if (Late("B292 " + what, 95f)) yield break;
            yield return Guard("B292 " + what, OnBoats(what, at, driven, empty, throttle), 110f);
            _throttle = 0f;
            yield return DrivenDone();
            Check($"B292 {what}: the player is out of the boat", Presser.IsSeated != true);
        }

        private bool Late(string what, float needs)
        {
            if (Time.time - _coastBegan + needs <= CoastMost) return false;
            Skip(what, "no time left in the eight minutes");
            return true;
        }

        private static Vector3 Whole(Vector3 at) => new Vector3(at.x, (float)PathBuilder.SeaLevel, at.z);

        // Over the sea while the map there loads: in it they would drown.
        private IEnumerator Hover(Vector3 at, float seconds)
        {
            for (float t = 0; t < seconds; t += 0.25f)
            {
                Character().SetPlayerPositionAndRotation(Whole(at) + Vector3.up * 30f, Character().GetPlayerRotation(), true);
                yield return Wait(0.25f);
            }
        }

        private void MaySummon(string id)
        {
            string no = Engine.Refusal(Presser);
            Check($"{id} a tornado can be summoned here", no == null, no ?? $"{Engine.PlaceOf(Presser)} at {Character().GetPlayerPosition()}");
        }

        private static bool InsideWalls(Vector3 at) => !Borders.Outside(new V3(at.x, at.y, at.z));

        private IEnumerator OnBeach(string name, Vector3 at)
        {
            yield return Teleport(OnGround(at, 0f));
            string id = "B291 " + name;
            MaySummon(id);
            var plan = Aim(Character().GetPlayerPosition(), 60, 11, 12, out var meets);
            Character().SetPlayerPositionAndRotation(OnGround(meets, 1.5f), Character().GetPlayerRotation(), true);
            int picked = PlayerCatch.Picked, threw = PlayerCatch.Threw;
            float top = 0f, still = 0f, from = Hip().y;
            bool pictured = false;
            Engine.Start(plan, _lead);
            yield return Watching(42f, () =>
            {
                if (!pictured && Hip().y - from >= 8f) { pictured = true; StartCoroutine(Shot($"coast-beach-{name}")); }
                top = Mathf.Max(top, Hip().y - from);
                still = PlayerCatch.Threw > threw && Character().GetHipRigidbody().velocity.magnitude < 2f ? still + Time.deltaTime : 0f;
            }, () => still > 1f);
            var end = Hip();
            Info($"DATA {id} up {top:F1} m, ends at {end}, walls at {Borders.At:F0} m");
            Check($"{id} lifted and thrown", PlayerCatch.Picked > picked && PlayerCatch.Threw > threw && top >= 8f, $"{top:F1} m");
            Check($"{id} inside the walls", InsideWalls(end), $"{end}");
            NotUnderGround(id, end);
        }

        private IEnumerator OnBoats(string what, Vector3 at, string driven, string empty, float throttle)
        {
            string id = "B292 " + what;
            yield return Hover(at, 8f);
            var plan = Aim(Whole(at), 100, 5, 14, out var meets);
            var made = new List<Tracked>();
            yield return Spawn(driven, Whole(meets) + Vector3.up, made, "a boat to drive");
            yield return Spawn(empty, Whole(meets) + Vector3.Cross(Vector3.up, Heading(plan)) * 28f + Vector3.up, made, "an empty boat");
            if (made.Count < 2) yield break;
            var boat = made[0].Original.GetComponent<PlayerVehicle>();
            Character().SetPlayerPositionAndRotation(boat.transform.position + Vector3.up * 2.5f, boat.transform.rotation, true);
            yield return Wait(0.5f);
            boat.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 8f, seated);
            Check($"{id}: the player sits in the boat", seated.Ok);
            if (!seated.Ok) yield break;
            // The game swaps the boat for its own copy when the driver gets in; the one spawned is destroyed.
            yield return Wait(3f);
            _driven = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && Candidates.Occupied(v)).OrderBy(v => (v.transform.position - meets).sqrMagnitude).FirstOrDefault();
            if (!_driven) { Check($"{id}: the boat with the player in it", false); yield break; }
            _pedal = ModPatches.Group(this, "test throttle " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerBoatMovement), "SimulateInput", typeof(BoatInput)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(Throttle))));
            Check($"{id}: the throttle patch applies", _pedal.Active, _pedal.Error);
            MaySummon(id);
            var body = _driven.GetComponent<Rigidbody>();
            var other = made[1].Original.GetComponent<WorldDynamicObject>();
            int otherId = other.GetInstanceID();
            GameObject Other() => ObjectCatch.Copies.TryGetValue(otherId, out var copy) && copy ? copy : other ? other.gameObject : null;
            float sea = (float)PathBuilder.SeaLevel, top = 0f, otherTop = 0f;
            bool lifted = false, thrown = false, inside = true, pictured = false, emptyPictured = false;
            // The copies are forgotten when the tornado ends, so the last one seen is kept.
            GameObject seen = null;
            double liftedAt = -1;
            Engine.Start(plan, _lead);
            yield return Watching(48f, () =>
            {
                if (_driven && body && Engine.Vortexes.Count > 0)
                {
                    var held = HeldCar();
                    var com = body.worldCenterOfMass;
                    var t = ObjectCatch.Twister(Engine.Vortexes[0]);
                    double d = Catch.Distance(t, new V3(com.x, com.y, com.z));
                    // Away from the tornado, from inside the ring where the drag wins.
                    if (throttle > 0f && !lifted && _throttle == 0f && t.Power > 0 && d <= Catch.WinRadius(CatchKind.Occupied, t))
                    {
                        var out_ = new Vector3(com.x - (float)t.Foot.X, 0f, com.z - (float)t.Foot.Z);
                        if (out_.sqrMagnitude > 1f) body.MoveRotation(Quaternion.LookRotation(out_));
                        _throttle = throttle;
                    }
                    if (!lifted && held != null && held.Lifted) { lifted = true; liftedAt = d; }
                    thrown |= lifted && held == null;
                    top = Mathf.Max(top, com.y - sea);
                    inside &= InsideWalls(com);
                    if (!pictured && com.y - sea >= 10f) { pictured = true; StartCoroutine(Shot($"coast-driven-{driven.Substring(0, 4)}")); }
                }
                var there = Other();
                if (!there) return;
                seen = there;
                otherTop = Mathf.Max(otherTop, there.transform.position.y - sea);
                inside &= InsideWalls(there.transform.position);
                if (!emptyPictured && there.transform.position.y - sea >= 10f) { emptyPictured = true; StartCoroutine(Shot($"coast-empty-{empty.Substring(0, 4)}")); }
            }, () => thrown && body && body.worldCenterOfMass.y < sea + 3f && otherTop > 10f && Other() && Other().transform.position.y < sea + 3f);
            _throttle = 0f;
            Engine.End();
            yield return Wait(4f);
            var end = _driven ? _driven.transform.position : Vector3.zero;
            float speed = 0f;
            if (_driven && body)
            {
                _throttle = 1f;
                yield return Wait(3f);
                speed = new Vector3(body.velocity.x, 0f, body.velocity.z).magnitude;
                _throttle = 0f;
            }
            var last = Other();
            if (!last) last = seen;
            Info($"DATA {id}: driven boat {top:F1} m over the sea, lifted {liftedAt:F0} m from the axis, ends {end.y - sea:F1} m over it; "
                 + $"empty boat {otherTop:F1} m over the sea, ends {(last ? (last.transform.position.y - sea).ToString("F1") : "gone")}; {speed:F1} m/s under power afterwards");
            Check($"{id}: the driven boat flies", lifted && thrown && top >= 15f, $"{top:F1} m over the sea");
            Check($"{id}: the empty boat flies", otherTop >= 15f, $"{otherTop:F1} m over the sea");
            Check($"{id}: both stay inside the walls", inside && last);
            Check($"{id}: it floats and drives again", _driven && (!InSea(end) || Mathf.Abs(end.y - sea) < 3f && speed > 2f), $"{end}, {speed:F1} m/s");
            Check($"{id}: the driver is alive", !Character().IsDead());
        }

        // Dropped in just ahead of the lift, as deep water drowns a player in seconds.
        private IEnumerator InTheSea()
        {
            const string id = "B293";
            yield return Hover(OpenSea, 7f);
            var plan = Aim(Whole(OpenSea), 70, 8, 9, out var meets);
            int picked = PlayerCatch.Picked;
            Engine.Start(plan, _lead);
            bool dropped = false, pictured = false;
            float top = 0f, lowest = 100f;
            yield return Watching(35f, () =>
            {
                if (Engine.Vortexes.Count == 0) return;
                var t = ObjectCatch.Twister(Engine.Vortexes[0]);
                if (!dropped)
                {
                    dropped = Catch.Distance(t, new V3(meets.x, 0, meets.z)) <= Catch.LiftRadius(CatchKind.Player, t) + 12;
                    Character().SetPlayerPositionAndRotation(Whole(meets) + Vector3.up * (dropped ? 0.5f : 120f), Character().GetPlayerRotation(), true);
                    if (dropped) MaySummon(id);
                    return;
                }
                lowest = Mathf.Min(lowest, Hip().y - (float)PathBuilder.SeaLevel);
                if (PlayerCatch.Picked > picked) top = Mathf.Max(top, Hip().y - (float)PathBuilder.SeaLevel);
                if (!pictured && top >= 8f) { pictured = true; StartCoroutine(Shot("coast-swimmer")); }
            }, () => top > 12f);
            Info($"DATA {id} in the water down to {lowest:F1} m, then {top:F1} m over the sea, {(Character().IsDead() ? "dead" : "alive")}");
            Check($"{id} someone in the sea is lifted out of it", PlayerCatch.Picked > picked && top >= 8f, $"{top:F1} m");
        }
    }
}
