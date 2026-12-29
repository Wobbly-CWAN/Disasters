// Fair play (Mode = round, part "fairplay"): with the Cheats Menu's "No knockouts" (stood in for by the same patch) a
// tornado takes the player on foot, swimming, in a car and in a plane; and no drive for a car or plane in the water, while a
// boat and a sea plane go as ever. A helicopter keeps its rotor in the shallows and loses it only when sunk. The rules are
// B880 to B899.
using System;
using System.Collections;
using Disasters;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const string BigHelicopter = "Vehicle_HelicopterBig";

        private static void Gas(PlayerVehicleRoadInput __instance)
        {
            var input = __instance.GetLatestInput();
            input.acceleration = 1f;
            __instance.latestInput = input;
        }

        private IEnumerator FairPlay()
        {
            yield return Ready();
            HookLog(null);
            Disasters.Weather.Tuning.WaveNow = 0;
            try
            {
                yield return Guard("fairplay on foot", FairOnFoot(true), 90f);
                yield return PlayerDone();
                yield return Guard("fairplay on foot, cheat off", FairOnFoot(false), 90f);
                yield return PlayerDone();
                yield return Guard("fairplay swimming", FairSwimming(), 120f);
                yield return FairDry();
                yield return PlayerDone();
                yield return Guard("fairplay in a car", FairInACar(), 120f);
                yield return FairOff();
                yield return Guard("fairplay in a plane", FairInAPlane(), 120f);
                yield return FairOff();
                yield return Guard("fairplay a car in water", FairCarInWater(), 120f);
                yield return FairDry();
                yield return FairOff();
                yield return Guard("fairplay a plane in water", FairCraftInWater("FW3 plane", Plane, true), 90f);
                yield return FairDry();
                yield return FairOff();
                yield return Guard("fairplay a sea plane in water", FairCraftInWater("FW4 sea plane", SeaPlane, false), 90f);
                yield return FairDry();
                yield return FairOff();
                yield return Guard("fairplay a boat in water", FairCraftInWater("FW5 motorboat", MotorBoat, false), 90f);
                yield return FairDry();
                yield return FairOff();
                yield return Guard("fairplay a helicopter in water", FairHelicopterInWater(), 120f);
                yield return FairDry();
                yield return FairOff();
                Check("fairplay no exception from the mod", _exceptions.Count == 0, _exceptions.Count > 0 ? _exceptions[0] : $"{_allExceptions} others");
            }
            finally
            {
                Engine.End();
                if (Wet.HighWater.On) Wet.HighWater.End(true);
                UnhookLog();
                RestorePlayers();
            }
        }

        private IEnumerator FairOff()
        {
            yield return DrivenDone();
            CleanSpawned();
        }

        private IEnumerator FairDry()
        {
            Engine.End();
            if (Wet.HighWater.On) Wet.HighWater.End(true);
            yield return Wait(3f);
        }

        // Lifted, never knocked out with the cheat, limp despite the key, and on their feet soon after landing.
        private IEnumerator FairOnFoot(bool cheat)
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 45, 0, 8f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            if (cheat) Check("fairplay the knockout patch applies", RefuseKnockouts(), _noKnockout.Error);
            yield return FairTaken(cheat ? "FF1 on foot" : "FF2 on foot, cheat off", plan, cheat);
        }

        private IEnumerator FairSwimming()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 45, 0, 8f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            if (!Wet.HighWater.Begin(at => ModSea.Depth(at.x, at.z) > 0.05, out var why)) { Check("FF3 the water rises", false, why); yield break; }
            yield return new WaitForFixedUpdate();
            Wet.HighWater.Level(Floor(meets).y + 4);
            yield return Wait(6f);
            yield return Stand(new Vector3(meets.x, (float)ModSea.Level - 0.7f, meets.z));
            var swimmer = PlayerAt(0);
            Check("FF3 the player swims", ModSea.Swims(swimmer), SeaPeople.DownLine(swimmer));
            Check("FF3 the knockout patch applies", RefuseKnockouts(), _noKnockout.Error);
            yield return FairTaken("FF3 swimming", plan, true);
        }

        private IEnumerator FairTaken(string row, TornadoPlan plan, bool cheat)
        {
            uint id = IdOfPlayer(0);
            var from = Hip();
            var ragdoll = Character().GetRagdollController();
            var seen = new Touched();
            PlayerCatch.Local one = null;
            double thrown = -1, landed = -1;
            bool pressed = false, stayed = true;
            Engine.Start(plan, _lead);
            yield return Watching(45f, () =>
            {
                seen.Look(id, 0, from);
                one = Caught(id) ?? one;
                if (one == null) return;
                double now = Engine.Clock.Now;
                if (cheat && one.Limp && one.State.State == PlayerState.Lifted && Hip().y - from.y > 3f)
                {
                    // What the jump key does.
                    ragdoll.Wakeup();
                    pressed = true;
                    stayed &= !ragdoll.IsActiveRagdoll();
                }
                if (one.Throws > 0 && thrown < 0) thrown = now;
                var body = Character().GetHipRigidbody();
                if (thrown >= 0 && landed < 0 && now - thrown > 0.5
                    && (ModSea.Swims(PlayerAt(0))
                        || Mathf.Abs(body.velocity.y) < 4f && Physics.Raycast(body.position, Vector3.down, 1.2f, Ground.Solid, QueryTriggerInteraction.Ignore)))
                    landed = now;
            }, () => cheat ? one != null && one.UpAt >= 0 : thrown >= 0 && landed >= 0);
            Info($"DATA {row}: {seen}, limps {one?.Limps ?? 0}, thrown {thrown:F1}, landed {landed:F1}, up {one?.UpAt ?? -1:F1}");
            Check($"{row}: lifted 8 m or more and thrown", seen.Lifts > 0 && seen.Throws > 0 && seen.Up >= 8f, seen.ToString());
            if (!cheat)
            {
                Check($"{row}: knocked out as ever, never held limp", seen.Knocked && (one?.Limps ?? 0) == 0, $"{seen}, limps {one?.Limps ?? 0}");
                yield break;
            }
            Check($"{row}: never knocked out, held limp", !seen.Knocked && one != null && one.Limps > 0, seen.ToString());
            Check($"{row}: the key doesn't end it in the air", pressed && stayed, $"pressed {pressed}, stayed limp {stayed}");
            Check($"{row}: up within 1.5 s of landing", one != null && one.UpAt >= 0 && ragdoll.IsActiveRagdoll() && (landed < 0 || one.UpAt - landed <= 1.5),
                  $"landed {landed:F1}, up {one?.UpAt ?? -1:F1}, standing {ragdoll.IsActiveRagdoll()}");
        }

        private IEnumerator FairInACar()
        {
            TornadoPlan plan = null;
            yield return InThePath(Across, (p, at) => plan = p, 0f);
            if (!_driven) yield break;
            yield return FairCraftTaken("FF4 in a car", plan);
        }

        private IEnumerator FairInAPlane()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, 45, 16, 30f, (at, p) => Open(at), out var meets);
            yield return BoardAircraft(Plane, meets, Heading(plan));
            if (!_driven) yield break;
            yield return FairCraftTaken("FF5 in a plane", plan);
        }

        private IEnumerator FairCraftTaken(string row, TornadoPlan plan)
        {
            Check($"{row}: the knockout patch applies", RefuseKnockouts(), _noKnockout.Error);
            float ground = _driven.transform.position.y, up = 0f;
            bool knocked = false;
            Engine.Start(plan, _lead);
            yield return Watching(40f, () =>
            {
                knocked |= Character().GetRagdollController().IsKnockedout();
                if (_driven) up = Mathf.Max(up, _driven.transform.position.y - ground);
            }, () => up >= 12f);
            Check($"{row}: lifted 8 m or more, never knocked out", up >= 8f && !knocked, $"up {up:F1} m, knocked out {knocked}");
        }

        private IEnumerator FairCarInWater()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Board(spot, Vector3.forward);
            if (!_driven) yield break;
            var car = _driven;
            var input = car.GetComponent<PlayerVehicleRoadInput>();
            _pedal = ModPatches.Group(this, "test gas " + (++_groups), g => g.Patch(g.Method(typeof(PlayerVehicleRoadInput), "HandleInput"),
                postfix: new HarmonyMethod(typeof(SelfTest), nameof(Gas))));
            Check("FW1 the throttle patch applies", _pedal.Active, _pedal.Error);
            int health = Health(car);
            if (!Wet.HighWater.Begin(at => ModSea.Depth(at.x, at.z) > 0.05, out var why)) { Check("FW1 the water rises", false, why); yield break; }
            yield return new WaitForFixedUpdate();
            var ground = Floor(car.transform.position).y;
            Wet.HighWater.Level(ground + 0.3f);
            yield return Wait(2f);
            yield return new WaitForFixedUpdate();
            Check("FW1 knee-deep it drives on", !Wet.Stalled.Has(car) && input.GetLatestInput().acceleration > 0.5f,
                  $"stalled {Wet.Stalled.Has(car)}, throttle {input.GetLatestInput().acceleration:F1}");
            Wet.HighWater.Level(ground + 4);
            var off = new Outcome();
            yield return Until(() => Wet.Stalled.Has(car), 6f, off);
            yield return Wait(1f);
            float most = 0f;
            for (int i = 0; i < 100 && car; i++)
            {
                yield return new WaitForFixedUpdate();
                most = Mathf.Max(most, Mathf.Abs(input.GetLatestInput().acceleration));
            }
            Check("FW2 floating or under: no drive, and it stays so", off.Ok && Wet.Stalled.Has(car) && most < 0.01f,
                  $"after {off.Seconds:F1} s, stalled {Wet.Stalled.Has(car)}, most throttle {most:F2}");
            Wet.HighWater.Level(ground - 2);
            var on = new Outcome();
            yield return Until(() => car && !Wet.Stalled.Has(car), 10f, on);
            yield return Wait(0.5f);
            yield return new WaitForFixedUpdate();
            Check("FW2 dry again: it drives, undamaged", on.Ok && input.GetLatestInput().acceleration > 0.5f && Health(car) == health,
                  $"after {on.Seconds:F1} s, throttle {input.GetLatestInput().acceleration:F1}, health {health} -> {Health(car)}");
        }

        // Spawned where the player stands, the player seated in it: then it is _driven.
        private IEnumerator FairAboard(string row, string id)
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var made = new System.Collections.Generic.List<Tracked>();
            yield return Spawn(id == Plane || id == SeaPlane ? AircraftAddress(id) : id, OnGround(spot, 1.5f), made, row, asSceneObject: false);
            if (made.Count == 0) yield break;
            var craft = made[0].Original.GetComponent<PlayerVehicle>();
            yield return Wait(3f);
            Character().SetPlayerPositionAndRotation(craft.transform.position + Vector3.up * 3f + craft.transform.right * 3f, craft.transform.rotation, true);
            yield return Wait(1f);
            craft.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => PlayerAt(0).IsSeated == true, 10f, seated);
            Check($"{row}: the player sits in it", seated.Ok);
            if (!seated.Ok) yield break;
            _driven = craft;
        }

        // The sea raised over it.
        private IEnumerator FairCraftInWater(string row, string id, bool stalls)
        {
            yield return FairAboard(row, id);
            if (!_driven) yield break;
            var craft = _driven;
            if (!Wet.HighWater.Begin(at => ModSea.Depth(at.x, at.z) > 0.05, out var why)) { Check($"{row}: the water rises", false, why); yield break; }
            yield return new WaitForFixedUpdate();
            Wet.HighWater.Level(Floor(craft.transform.position).y + 4);
            yield return Wait(4f);
            Check(stalls ? $"{row}: no drive in the water" : $"{row}: drives as ever", craft && Wet.Stalled.Has(craft) == stalls,
                  $"stalled {Wet.Stalled.Has(craft)}");
        }

        // The shallows, sunk, and dry again, with the pilot in it all along.
        private IEnumerator FairHelicopterInWater()
        {
            yield return FairAboard("FW6 helicopter", BigHelicopter);
            if (!_driven) yield break;
            var craft = _driven;
            var heli = craft.GetComponent<PlayerHelicopterMovement>();
            float Rotor() => heli ? heli.GetCurrentPropellerSpeed() : -1f;
            if (!Wet.HighWater.Begin(at => ModSea.Depth(at.x, at.z) > 0.05, out var why)) { Check("FW6 the water rises", false, why); yield break; }
            yield return new WaitForFixedUpdate();
            var ground = Floor(craft.transform.position).y;
            Wet.HighWater.Level(ground + 1.5f);
            yield return Wait(6f);
            // The water has to reach the body and stay under its middle, or the row shows nothing.
            var body = craft ? craft.GetComponent<Rigidbody>() : null;
            var box = new Bounds();
            bool measured = false;
            if (body)
                foreach (var one in craft.GetComponentsInChildren<Collider>())
                {
                    if (!one.enabled || one.isTrigger || one.attachedRigidbody != body) continue;
                    if (measured) box.Encapsulate(one.bounds);
                    else box = one.bounds;
                    measured = true;
                }
            double water = Disasters.Weather.ModSea.Surface(box.center.x, box.center.z);
            string depth = $"water {water:F1}, lowest point {box.min.y:F1}, middle {box.center.y:F1}";
            Info($"DATA FW6 {depth}");
            Check("FW6 in the shallows the rotor turns",
                  craft && !Wet.Stalled.Has(craft) && Rotor() >= 1400f && measured && water > box.min.y && water < box.center.y,
                  $"stalled {Wet.Stalled.Has(craft)}, rotor {Rotor():F0}, {depth}");
            yield return new WaitForFixedUpdate();
            Wet.HighWater.Level(ground + 6f);
            var off = new Outcome();
            yield return Until(() => Wet.Stalled.Has(craft), 2f, off);
            yield return Wait(0.5f);
            Check("FW7 sunk: the rotor stops", off.Ok && Wet.Stalled.Has(craft) && Rotor() >= 0f && Rotor() < 200f,
                  $"after {off.Seconds:F1} s, stalled {Wet.Stalled.Has(craft)}, rotor {Rotor():F0}");
            yield return new WaitForFixedUpdate();
            Wet.HighWater.Level(ground - 2f);
            var on = new Outcome();
            yield return Until(() => craft && !Wet.Stalled.Has(craft), 10f, on);
            var turns = new Outcome();
            yield return Until(() => Rotor() >= 1400f, 6f, turns);
            Check("FW8 dry again: the rotor turns", on.Ok && turns.Ok,
                  $"dry after {on.Seconds:F1} s, turning after {turns.Seconds:F1} s more, rotor {Rotor():F0}");
        }
    }
}
