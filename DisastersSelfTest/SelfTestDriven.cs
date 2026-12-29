// Mode = driven (also a section of Mode = all): a car with a driver in it (B80), one driven out of the way, and one under
// "No knockout". Each check brings its own car and tornado and cleans up after itself. Test copies only.
using System;
using System.Collections;
using System.Linq;
using Disasters;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private PatchGroup _pedal;
        private PlayerVehicle _driven;
        private static bool _floor;
        // How far the wheel is turned while the pedal is down; only goo23 sets it.
        private static float _wheel = 0f;

        private IEnumerator Driven()
        {
            yield return Ready();
            HookLog(null);
            yield return Guard("B80 a driver who stops", StoppedDriver(), 200f);
            yield return DrivenDone();
            yield return Guard("B80 a driver who keeps going", MovingDriver(), 150f);
            yield return DrivenDone();
            yield return Guard("B80 a driver under no knockout", CheatingDriver(), 120f);
            yield return DrivenDone();
            _aimKind = TornadoKind.Super;
            try { yield return Guard("B152 a super throws a car with its driver", SuperThrownDriver(), 220f); }
            finally { _aimKind = TornadoKind.Normal; }
            yield return DrivenDone();
            UnhookLog();
            Check("D no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        private IEnumerator DrivenDone()
        {
            _mustSit = false;
            Engine.End();
            _floor = false;
            _pedal?.Harmony.UnpatchSelf();
            _pedal = null;
            RestorePlayers();
            if (_driven)
            {
                _driven.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Wait(2f);
                // The game's copy of the car that was spawned, made when the player got in.
                var behaviour = _driven ? _driven.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
                if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
                _driven = null;
            }
            CleanSpawned();
            Character().GetRagdollController().Wakeup(true);
            yield return Wait(3f);
        }

        // A spawned car on the spot, facing along, with the player at its wheel.
        private IEnumerator Board(Vector3 at, Vector3 along)
        {
            var address = VehicleAddress(PlainCar);
            Check("B80 a plain car to copy", address != null);
            if (address == null) yield break;
            var made = new System.Collections.Generic.List<Tracked>();
            yield return Spawn(address, OnGround(at, 1f), made, "a car to drive");
            if (made.Count == 0) yield break;
            var car = made[0].Original.GetComponent<PlayerVehicle>();
            car.transform.rotation = Quaternion.LookRotation(along);
            yield return Wait(3f);
            var character = Character();
            character.SetPlayerPositionAndRotation(car.transform.position + Vector3.up * 2.5f, car.transform.rotation, true);
            yield return Wait(2f);
            Check("B80 the car is not a tunnel to someone beside it", !Ground.InTunnel(car.GetComponent<Rigidbody>().worldCenterOfMass));
            car.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 10f, seated);
            Check("B80 the player sits in the car", seated.Ok);
            if (!seated.Ok) yield break;
            yield return Wait(3f);
            _driven = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && Candidates.Occupied(v))
                .OrderBy(v => (v.transform.position - at).sqrMagnitude).FirstOrDefault();
            Check("B80 the car with the player in it", _driven);
        }

        // The plan and, after Board, the player at the wheel where its path will pass.
        private IEnumerator InThePath(Func<TornadoPlan, Vector3, Vector3> facing, Action<TornadoPlan, Vector3> found, float metres,
                                      double height = 45, double lead = 16)
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, height, lead, 30f, (at, p) => Open(at) && (metres <= 0 || Clear(at, facing(p, at), metres)), out var meets);
            yield return BoardInOpen(meets, facing(plan, meets));
            found(plan, meets);
        }

        private IEnumerator BoardInOpen(Vector3 at, Vector3 along)
        {
            yield return Board(at, along);
            if (_driven)
            {
                var shelter = Candidates.Shelter(_driven.GetWorldDynamicObject(), _driven.GetComponent<Rigidbody>(), Engine.Clock.Now);
                Check("B80 the car stands in the open", shelter == null, shelter ?? "none");
            }
        }

        private static Vector3 Across(TornadoPlan plan, Vector3 at)
        {
            var side = Vector3.Cross(Vector3.up, Heading(plan));
            return Clear(at, side, 72f) ? side : -side;
        }

        private ObjectCatch.Held HeldCar()
        {
            if (!_driven) return null;
            var owner = _driven.GetWorldDynamicObject();
            return owner && ObjectCatch.Entries.TryGetValue(owner.GetInstanceID(), out var held) ? held : null;
        }

        private static int Health(PlayerVehicle car)
        {
            var damage = car ? car.GetComponent<PlayerVehicleDestructable>() : null;
            return damage ? damage.GetHealth() : -1;
        }

        private IEnumerator StoppedDriver(double height = 45, double lead = 16)
        {
            TornadoPlan plan = null;
            yield return InThePath(Across, (p, at) => plan = p, 0f, height, lead);
            if (!_driven) yield break;
            var from = _driven.transform.position;
            int health = Health(_driven);
            bool driven = false, lifted = false, out_ = false;
            float up = 0f;
            int pictures = 0;
            double draggedAt = -1, dragWant = 0, liftedAt = -1, liftWant = 0;
            Engine.Start(plan, _lead);
            yield return Watching((float)lead + 19f, () =>
            {
                if (!_driven) return;
                var held = HeldCar();
                if (held != null && held.Pull != null && held.Main && ObjectCatch.Active(held.Pull))
                {
                    var twister = ObjectCatch.Twister(held.Pull);
                    var com = held.Main.worldCenterOfMass;
                    double distance = Catch.Distance(twister, new V3(com.x, com.y, com.z)), size = twister.Height * twister.Power;
                    if (draggedAt < 0 && held.Pushed) { draggedAt = distance; dragWant = (twister.Super ? 0.60 : 1.2) * size; }
                    if (liftedAt < 0 && held.Lifted) { liftedAt = distance; liftWant = (twister.Super ? 0.27 : 0.45) * size; }
                }
                driven |= held != null && held.Kind == CatchKind.Occupied;
                lifted |= held != null && held.Lifted;
                out_ |= Presser.IsSeated != true;
                up = Mathf.Max(up, _driven.transform.position.y - from.y);
                if (pictures == 0 && up >= 3f || pictures == 1 && up >= 10f) StartCoroutine(Shot($"driven-{++pictures}"));
            }, () => lifted && HeldCar() == null);
            Check("B80 the car is taken with its driver", driven && lifted, $"as occupied {driven}, lifted {lifted}");
            Info($"DATA B80 {height:F0} m: first dragged {draggedAt:F0} m from the axis (table {dragWant:F0}), lifted {liftedAt:F0} m (table {liftWant:F0})");
            Check("B80 first dragged within 15% of the table", Near(draggedAt, dragWant), $"{draggedAt:F0} m, table {dragWant:F0}");
            Check("B80 lifted within 15% of the table", Near(liftedAt, liftWant), $"{liftedAt:F0} m, table {liftWant:F0}");
            Check("B80 up 8 m or more", up >= 8f, $"{up:F1} m");
            Info($"DATA B80 left the seat in the air: {out_}");
            var body = _driven ? _driven.GetComponent<Rigidbody>() : null;
            var landed = new Outcome();
            yield return Until(() => !body || body.velocity.magnitude < 2f, 25f, landed);
            yield return Wait(10f);
            Info($"DATA B80 health {health} -> {Health(_driven)}, car {(_driven ? "there" : "gone")}, seated {Presser.IsSeated}");
            Check("B80 the driver is alive 10 s after landing", !Character().IsDead(), $"came to rest {landed.Ok}");
        }

        // Where the car was when the drag first acted on it, and where the table has that: 0.6 heights for a super.
        private static void FirstDrag(ObjectCatch.Held held, Vector3 at, ref double draggedAt, ref double want)
        {
            if (held == null || !held.Pushed || held.Pull == null || !ObjectCatch.Active(held.Pull)) return;
            var twister = ObjectCatch.Twister(held.Pull);
            draggedAt = Catch.Distance(twister, new V3(at.x, at.y, at.z));
            want = (twister.Super ? 0.60 : 1.2) * twister.Height * twister.Power;
        }

        private IEnumerator SuperThrownDriver()
        {
            TornadoPlan plan = null;
            yield return InThePath(Across, (p, at) => plan = p, 0f, 440, 45);
            if (!_driven) yield break;
            float top = 0f, fastest = 0f;
            bool lifted = false, sea = false;
            int shot = 0;
            float apexAt = -1f;
            double draggedAt = -1, dragWant = 0;
            var body = _driven.GetComponent<Rigidbody>();
            Engine.Start(plan, _lead);
            yield return Watching(100f, () =>
            {
                if (!_driven || !body) return;
                var held = HeldCar();
                lifted |= held != null && held.Lifted;
                var at = body.worldCenterOfMass;
                if (draggedAt < 0) FirstDrag(held, at, ref draggedAt, ref dragWant);
                top = Mathf.Max(top, at.y - Floor(at).y);
                fastest = Mathf.Max(fastest, -body.velocity.y);
                sea |= lifted && InSea(at);
                if (lifted && held == null && apexAt < 0f && body.velocity.y <= 0f) apexAt = Time.time;
                bool due = shot == 0 && lifted || shot == 1 && at.y - Floor(at).y >= 40f || shot == 2 && apexAt >= 0f
                    || shot == 3 && apexAt >= 0f && Time.time >= apexAt + 2f || shot == 4 && apexAt >= 0f && at.y - Floor(at).y < 15f;
                if (due) StartCoroutine(Shot($"throw-car-{shot++}"));
            }, () => lifted && HeldCar() == null && body && !ObjectCatch.FallingAt(body.worldCenterOfMass) && body.velocity.magnitude < 2f);
            Info($"DATA B152 highest {top:F0} m over the ground, fastest fall {fastest:F1} m/s, seated {Presser.IsSeated}, health {Health(_driven)}");
            Check("B152 first dragged within 15% of the table", Near(draggedAt, dragWant), $"{draggedAt:F0} m, table {dragWant:F0}");
            Check("B152 a 440 m super lifts the car 70 m up or higher", lifted && top >= 70f, $"lifted {lifted}, {top:F0} m");
            Check("B152 and it never falls faster than 37 m/s", fastest <= 37f, $"{fastest:F1} m/s");
            if (sea) Info($"DATA B152 into the sea, driver {(Character().IsDead() ? "dead" : "alive")}");
            else Check("B152 the driver is alive", !Character().IsDead());
            if (_driven)
            {
                var here = body.worldCenterOfMass;
                Check("B152 down inside the map and on the ground", !Borders.Outside(new V3(here.x, here.y, here.z)) && (InSea(here) || here.y - Floor(here).y < 20f && here.y - Floor(here).y > -0.5f), $"{here}");
                NotUnderGround("B152", here);
                _driven.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Wait(3f);
            }
            yield return StandsUp("B152");
        }

        // How often the drive patch has run, for a car that stands.
        private static int _pedalRan;

        private static void Pedal(ref VehicleRoadInput input)
        {
            _pedalRan++;
            if (!_floor) return;
            input.acceleration = 1f;
            input.steering = _wheel;
            input.bHandbrake = false;
        }

        // A box as wide as a car from 0.5 to 2 m over the ground for 60 m, with no ground step of 0.5 m or more.
        private static bool Lane(Vector3 from, Vector3 along)
        {
            float last = Floor(from).y;
            for (float d = 1f; d <= 60f; d += 1f)
            {
                var at = Floor(from + along * d);
                if (Mathf.Abs(at.y - last) >= 0.5f) return false;
                last = at.y;
                foreach (var c in Physics.OverlapBox(at + Vector3.up * 1.25f, new Vector3(1.25f, 0.75f, 0.5f), Quaternion.LookRotation(along),
                                                     ~0, QueryTriggerInteraction.Ignore))
                    if (!c.GetComponentInParent<PlayerCharacter>()) return false;
            }
            return true;
        }

        // An open spot with a free lane leading away from where a tornado, moved onto it, first reaches a driven car there.
        private IEnumerator FreeLane(double height, double lead, Action<TornadoPlan, Vector3, Vector3> found)
        {
            yield return Teleport(City);
            var centre = Character().GetPlayerPosition();
            for (float r = 0f; r <= 120f; r += 15f)
                for (int a = 0; a < 360; a += 30)
                {
                    var spot = Floor(centre + Quaternion.Euler(0, a, 0) * Vector3.forward * r);
                    if (!Open(spot)) continue;
                    for (uint seed = 1; seed <= 8; seed++)
                    {
                        var plan = PlanOn(spot, height, lead, seed);
                        if (plan == null) continue;
                        if (!FootAtReach(plan, spot, out var foot)) continue;
                        var away = spot - foot;
                        away.y = 0;
                        away.Normalize();
                        for (int turn = 0; turn < 360; turn += 30)
                        {
                            var side = Flat(turn);
                            if (Vector3.Dot(side, away) < 0.5f || !Lane(spot, side)) continue;
                            found(plan, spot, side);
                            yield break;
                        }
                    }
                }
        }

        // Where the foot is when the pull on a driven car first reaches the spot.
        private static bool FootAtReach(TornadoPlan plan, Vector3 spot, out Vector3 foot)
        {
            double factor = plan.Kind == TornadoKind.Super ? 0.46 : 0.63;
            for (double age = _lead; age < plan.Life; age += 0.1)
            {
                var state = LifeCurve.At(plan, age);
                var on = plan.Path.At(age);
                foot = new Vector3((float)on.X, spot.y, (float)on.Z);
                if (state.Force > 0 && Vector3.Distance(foot, spot) <= factor * state.Height * state.Reach) return true;
            }
            foot = spot;
            return false;
        }

        // Real wheels and a real engine: what the offline run (B143) can only guess. Dragged and then lifted; a strong
        // engine may still get away, which is logged, not failed.
        private IEnumerator MovingDriver(double height = 45, double lead = 16)
        {
            TornadoPlan plan = null;
            Vector3 start = default, along = default;
            yield return FreeLane(height, lead, (p, at, side) => { plan = p; start = at; along = side; });
            if (plan == null) { Skip("B80 keeps going", "no free lane"); yield break; }
            // _lead is that of the last plan tried, which is this one.
            yield return BoardInOpen(start, along);
            if (!_driven) yield break;
            _pedal = ModPatches.Group(this, "test pedal " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerVehicleRoadMovement), "SimulateVehicleInput", typeof(VehicleRoadInput)),
                prefix: new HarmonyMethod(typeof(SelfTest), nameof(Pedal))));
            Check("B80 the drive patch applies", _pedal.Active, _pedal.Error);
            var body = _driven.GetComponent<Rigidbody>();
            var from = _driven.transform.position;
            bool dragged = false, lifted = false, away = false;
            float fastest = 0f, driving = 0f, farthest = 0f, logged = 0f;
            double draggedAt = -1, dragWant = 0;
            Engine.Start(plan, _lead);
            yield return Watching(60f, () =>
            {
                if (!_driven || Engine.Vortexes.Count == 0) return;
                var held = HeldCar();
                dragged |= held != null && held.Pushed && !lifted;
                lifted |= held != null && held.Lifted;
                var twister = ObjectCatch.Twister(Engine.Vortexes[0]);
                var at = _driven.transform.position;
                if (draggedAt < 0 && body) FirstDrag(held, body.worldCenterOfMass, ref draggedAt, ref dragWant);
                if (!_floor && driving == 0f && ObjectCatch.Active(Engine.Vortexes[0])
                    && Catch.Distance(twister, new V3(at.x, at.y, at.z)) <= Catch.PullRadius(CatchKind.Occupied, twister)) _floor = true;
                if (_floor)
                {
                    driving += Time.deltaTime;
                    away = !lifted && Catch.Distance(twister, new V3(at.x, at.y, at.z)) >= Catch.PullRadius(CatchKind.Occupied, twister) + 10;
                }
                if (body) fastest = Mathf.Max(fastest, body.velocity.magnitude);
                farthest = Mathf.Max(farthest, Vector3.Distance(at, from));
                if (_floor && driving >= logged) { logged += 1f; Info($"DATA B80 driving: {driving:F0} s at {at}, tornado at {Engine.Vortexes[0].Vortex.Foot}, " +
                    $"{Vector3.Distance(at, Engine.Vortexes[0].Vortex.Foot):F0} m away"); }
            }, () => away || lifted || driving >= 20f);
            _floor = false;
            float went = _driven ? Vector3.Distance(_driven.transform.position, from) : -1f;
            Info($"DATA B80 driving away: got away {away}, lifted {lifted}, went {went:F0} m, farthest {farthest:F0} m, fastest {fastest:F1} m/s, drove {driving:F1} s");
            string id = height > 120 ? "B135" : "B80";
            if (height > 120)
            {
                Info($"DATA {id} driver first dragged {draggedAt:F0} m from the axis (table {dragWant:F0})");
                Check($"{id} a super drags a driven car from where the table says", Near(draggedAt, dragWant), $"{draggedAt:F0} m, table {dragWant:F0}");
            }
            if (away && !lifted) Info($"DATA {id} the car's engine got it away");
            else Check($"{id} a driver who drives off is dragged and then lifted", dragged && lifted, $"dragged {dragged}, lifted {lifted}, drove {driving:F1} s");
        }

        private IEnumerator CheatingDriver()
        {
            TornadoPlan plan = null;
            yield return InThePath(Across, (p, at) => plan = p, 0f);
            if (!_driven) yield break;
            Check("B80 the knockout patch applies", RefuseKnockouts(), _noKnockout.Error);
            var from = _driven.transform.position;
            bool held = false, knocked = false;
            float moved = 0f;
            Engine.Start(plan, _lead);
            yield return Watching(35f, () =>
            {
                knocked |= Character(0).GetRagdollController().IsKnockedout();
                if (!_driven) return;
                held |= HeldCar() != null;
                moved = Mathf.Max(moved, Vector3.Distance(_driven.transform.position, from));
            });
            Check("B80 under no knockout the car is taken all the same, the driver never knocked out", held && moved > 5f && !knocked,
                  $"held {held}, moved {moved:F1} m, knocked out {knocked}");
        }
    }
}
