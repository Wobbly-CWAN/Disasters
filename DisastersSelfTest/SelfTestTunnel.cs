// The road tunnel under the sea (Mode = round, part "tunnel", about 9 minutes): "One game run" of plan-tunnel. T1 pictures
// the tunnel on a calm sea, T2 to T4 with 3 m waves and a car and the player in it, T5 a small flood that Stop all ends,
// T6 the same again afterwards and T7 after a tsunami. The pictures "tunnel-*" (south and north mouth, ramp) are for an
// Opus to look at. The rules are B941 to B944 in DisastersTests. It gives no game method a nullable argument. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Tsunami;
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
        private static readonly Vector3 TunnelRoad = new Vector3(283f, -12f, -595f), TunnelAlong = new Vector3(0.27f, 0f, -0.96f);
        private static readonly (string Name, Vector3 Eye, Vector3 Look)[] TunnelViews =
        {
            ("south", new Vector3(321f, 15f, -728f), new Vector3(308f, 1f, -690f)),
            ("north", new Vector3(213f, 15f, -286f), new Vector3(214f, -2f, -333f)),
            ("ramp", new Vector3(311f, 5.5f, -699f), new Vector3(303f, -4f, -668f)),
        };

        private IEnumerator TunnelSection()
        {
            yield return F5Setup();
            double time = Disasters.Weather.Tuning.WaveTime;
            var made = new List<Tracked>();
            try
            {
                yield return Ready();
                HookLog(null);
                // The waves come sooner; nothing here judges how long they take.
                Disasters.Weather.Tuning.WaveTime = 30;
                Disasters.Weather.Tuning.WaveNow = 0;
                yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 90f, new Outcome());
                TsuKeep(TunnelViews[0].Eye);
                TsuKeep(TunnelViews[1].Eye);
                TsuKeep(TunnelRoad);
                yield return Stand(TunnelViews[0].Eye + new Vector3(0f, -3f, -6f));
                yield return Until(TsuLoaded, 60f, new Outcome());

                foreach (var view in TunnelViews) yield return TunnelShot("t1", view);

                Disasters.Weather.Tuning.WaveNow = 3;
                yield return TunnelSea("t2", made);

                yield return TunnelFlood();

                yield return Until(() => !Wet.HighWater.On, 120f, new Outcome());
                var tile = WaveView.Tile ? WaveView.Tile.GetComponent<MeshFilter>() : null;
                string mesh = tile && tile.sharedMesh ? tile.sharedMesh.name : "none";
                Check("tunnel T6 the sea is the game's again, holes and level",
                      !Wet.HighWater.On && mesh.StartsWith("WaterTunnelCut", StringComparison.Ordinal) && Math.Abs(ModSea.Level - Sea.Flat) < 0.01,
                      $"raised {Wet.HighWater.On}, mesh '{mesh}', level {ModSea.Level:F2}");
                yield return TunnelSea("t6", made);

                yield return TunnelTsunami(made);

                Check("tunnel no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Unpin();
                ShowUi(true);
                _pedal?.Harmony.UnpatchSelf();
                _pedal = null;
                Disasters.Weather.Tuning.WaveNow = 0;
                Disasters.Weather.Tuning.WaveTime = time;
                if (Disasters.Tuning.TsunamiSea != 48 || Disasters.Tuning.TsunamiLand != 20) TunnelSpeeds(48, 20);
                if (FloodEvent.Live || Wet.HighWater.On) Engine.StopAll();
                TsuUnkeep();
                foreach (var one in made)
                    if (one.Original) Despawn(one.Original);
                UnhookLog();
                RestoreFlood5();
            }
        }

        // One pinned picture, and what the sea did for it: the holes' lids drawn and the cameras found down a hole.
        private int _tunnelLids, _tunnelUnder;

        private IEnumerator TunnelShot(string step, (string Name, Vector3 Eye, Vector3 Look) view)
        {
            yield return Pin(view.Eye, view.Look);
            yield return Wait(1.5f);
            int lids = WaveView.HoleLidsDrawn, under = WaveView.FlatUnder;
            yield return Wait(0.5f);
            _tunnelLids = WaveView.HoleLidsDrawn - lids;
            _tunnelUnder = WaveView.FlatUnder - under;
            Info($"DATA tunnel picture {step}-{view.Name}: drawn {Sea.Drawn}, sea {Sea.Height:F2} m, level {ModSea.Level:F2}, "
                 + $"lids {_tunnelLids}, under {_tunnelUnder}, raised {Wet.HighWater.On}");
            yield return Shot($"tunnel-{step}-{view.Name}");
            Unpin();
            yield return Frames(3);
        }

        // Waves on, no flood: the pictures, then a car and the player in the tunnel.
        private IEnumerator TunnelSea(string step, List<Tracked> made)
        {
            var waves = new Outcome();
            yield return Until(() => Sea.Drawn && Sea.Height >= 2.5, 180f, waves);
            Check($"tunnel {step} the waves are up", waves.Ok, $"{Sea.Height:F2} m after {waves.Seconds:F0} s, drawn {Sea.Drawn}");
            foreach (var view in TunnelViews)
            {
                yield return TunnelShot(step, view);
                if (view.Name == "ramp")
                    Check($"tunnel {step} an eye on the ramp counts as down the hole, the sea drawn", _tunnelUnder > 0 && Sea.Drawn,
                          $"under {_tunnelUnder}, drawn {Sea.Drawn}");
                else
                    Check($"tunnel {step} the holes' lids are drawn from the {view.Name}", _tunnelLids > 0 && Sea.Drawn,
                          $"lids {_tunnelLids}, drawn {Sea.Drawn}");
            }
            yield return TunnelDrive(step, made);
            yield return TunnelWalk(step);
        }

        private IEnumerator TunnelDrive(string step, List<Tracked> made)
        {
            var address = VehicleAddress(PlainCar);
            if (address == null) { Check($"tunnel {step} a plain car to copy", false); yield break; }
            yield return Stand(TunnelRoad - TunnelAlong * 8f);
            int before = made.Count;
            yield return Spawn(address, TunnelRoad + Vector3.up * 0.5f, made, $"tunnel {step} car");
            if (made.Count == before) yield break;
            var car = made[made.Count - 1].Original.GetComponent<PlayerVehicle>();
            car.transform.rotation = Quaternion.LookRotation(TunnelAlong);
            yield return Wait(3f);
            Character().SetPlayerPositionAndRotation(car.transform.position + Vector3.up * 2f, car.transform.rotation, true);
            yield return Wait(1f);
            car.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => PlayerAt(0).IsSeated == true, 10f, seated);
            Check($"tunnel {step} the player sits in the car", seated.Ok);
            if (!seated.Ok) yield break;
            var input = car.GetComponent<PlayerVehicleRoadInput>();
            var from = car.transform.position;
            _pedal = ModPatches.Group(this, "test gas " + (++_groups), g => g.Patch(g.Method(typeof(PlayerVehicleRoadInput), "HandleInput"),
                postfix: new HarmonyMethod(typeof(SelfTest), nameof(Gas))));
            Check($"tunnel {step} the throttle patch applies", _pedal.Active, _pedal.Error);
            var movement = car.GetVehicleMovementBase();
            bool stalled = false, wet = false;
            float least = 1f;
            float began = Time.fixedTime;
            yield return Wait(0.5f);
            while (car && Time.fixedTime - began < 5.5f)
            {
                yield return new WaitForFixedUpdate();
                if (!car) break;
                stalled |= Wet.Stalled.Has(car);
                wet |= movement.IsInWater();
                least = Mathf.Min(least, input.GetLatestInput().acceleration);
            }
            float moved = car ? Vector3.Distance(car.transform.position, from) : 0f;
            _pedal.Harmony.UnpatchSelf();
            _pedal = null;
            Check($"tunnel {step} the car drives in the tunnel with waves on", car && !stalled && least > 0.5f && !wet && moved > 5f,
                  $"stalled {stalled}, least throttle {least:F1}, in water {wet}, moved {moved:F1} m to {(car ? car.transform.position : Vector3.zero):F1}");
            if (car && PlayerAt(0).IsSeated == true)
            {
                car.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Until(() => PlayerAt(0).IsSeated != true, 10f, new Outcome());
            }
            // Out of the way of the next one.
            if (car) Despawn(car.gameObject);
            yield return Wait(1f);
        }

        private IEnumerator TunnelWalk(string step)
        {
            yield return Stand(TunnelRoad);
            var movement = Character().GetPlayerCharacterMovement();
            bool wet = false, swims = false, drowns = false;
            float began = Time.fixedTime;
            while (Time.fixedTime - began < 5f)
            {
                yield return new WaitForFixedUpdate();
                wet |= movement.IsInWater();
                swims |= ModSea.Swims(PlayerAt(0));
                drowns |= movement.bDrowning;
            }
            Check($"tunnel {step} on foot the player is dry", !wet && !swims && !drowns && !Character().IsDead(),
                  $"in water {wet}, swims {swims}, drowning {drowns}, at {Character().GetPlayerPosition():F1}");
        }

        // T5: flooded it looks it, and Stop all comes with the player in the tunnel.
        private IEnumerator TunnelFlood()
        {
            var summoned = new Outcome();
            int begun = FloodEvent.Begun;
            FloodEvent.Summon(Presser, FloodsWish(FloodSize.Beach));
            yield return Until(() => FloodEvent.Begun > begun && FloodEvent.Run != null, 10f, summoned);
            Check("tunnel T5 a small flood begins", summoned.Ok, FloodEvent.Debug());
            if (!summoned.Ok) yield break;
            yield return FloodsHurry("tunnel T5 High", 10, r => r.Phase >= FloodPhase.High, 90f);
            yield return TunnelShot("t5", TunnelViews[0]);
            Check("tunnel T5 no lids while the sea is raised", Wet.HighWater.On && _tunnelLids == 0, $"raised {Wet.HighWater.On}, lids {_tunnelLids}");
            yield return Stand(TunnelRoad);
            Engine.StopAll();
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && !ModSea.SurgeLive, 150f, over);
            Check("tunnel T5 Stop all ends it", over.Ok, FloodEvent.Debug());
        }

        private void TunnelSpeeds(int sea, int land)
        {
            var replies = new List<string>();
            foreach (var line in new[] { $"config disasters tsunamisea {sea}", $"config disasters tsunamiland {land}" })
                ModConsole.Execute(this, Presser, line, (text, error) => replies.Add((error ? "ERROR " : "") + text));
            Info($"DATA tunnel speeds set {sea} / {land}, now {Disasters.Tuning.TsunamiSea} / {Disasters.Tuning.TsunamiLand}: {string.Join(" | ", replies)}");
        }

        // T7: Stop all as the front reaches land, then the south picture and the car again.
        private IEnumerator TunnelTsunami(List<Tracked> made)
        {
            // Its speeds are read as it is ordered: set before, and set back while it runs.
            TunnelSpeeds(36, 15);
            int begun = FloodEvent.Begun;
            FloodEvent.SummonTsunami(Presser, TsunamiSize.City, TsuSeed);
            var started = new Outcome();
            yield return Until(() => FloodEvent.Begun > begun && TsuPlan != null, 10f, started);
            Check("tunnel T7 a tsunami begins", started.Ok, FloodEvent.Debug());
            if (!started.Ok) yield break;
            var plan = TsuPlan;
            var maps = new Outcome();
            yield return Until(() => ModSea.SurgeReady && Sea.Built != null, 30f, maps);
            Check("tunnel T7 the wave runs at the settings' speeds", maps.Ok && Sea.Built.Map.Open == 36 && Sea.Built.Map.Land == 15, ModSea.SurgeSpeeds);
            TunnelSpeeds(48, 20);
            yield return Wait(1f);
            Check("tunnel T7 a wave under way keeps its speed", Sea.Built != null && Sea.Built.Map.Open == 36, ModSea.SurgeSpeeds);
            yield return TsuAge("the shore", () => plan.Launch + plan.Shore, 200f);
            Engine.StopAll();
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && !ModSea.SurgeLive, 150f, over);
            Check("tunnel T7 Stop all ends it", over.Ok, FloodEvent.Debug());
            var waves = new Outcome();
            yield return Until(() => Sea.Drawn && Sea.Height >= 2.5, 120f, waves);
            yield return TunnelShot("t7", TunnelViews[0]);
            Check("tunnel T7 the holes' lids are drawn from the south again", waves.Ok && _tunnelLids > 0,
                  $"sea {Sea.Height:F2} m, lids {_tunnelLids}");
            yield return TunnelDrive("t7", made);
        }
    }
}
