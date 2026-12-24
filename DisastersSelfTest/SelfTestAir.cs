// Mode = air (also a section of Mode = all): planes and helicopters in a tornado (B265 to B269, B272). A helicopter hovering at 0.8
// of the drag, a plane flying past (where it gets to is only logged) and one flying at the funnel, parked ones thrown again and again with the wrecks counted.
// The stick is set where the game reads it, so nobody needs to sit at the PC. Another mod's DLL in the copy (Vehicle
// Handling) needs nothing here: AirWith says which one is there. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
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
        // YellowPlane and Helicopter, by their network prefabs.
        private const string Plane = "ab33c653-8d08-4312-a45a-8a22316662cf", Heli = "ae817284-a7c1-4bb2-a9c3-f11c06cfee7c";
        // The middle of the release's normal tornados.
        private const double AirHeight = 130;
        private static PlaneInput? _planeStick;
        private static HelicopterInput? _heliStick;
        private PatchGroup _stick;

        private IEnumerator Air()
        {
            yield return Ready();
            HookLog(null);
            var other = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "VehicleHandling");
            Info($"DATA AirWith {(other == null ? "the game's own flight" : "Vehicle Handling " + other.GetName().Version)}");
            StickOn();
            HitsOn();
            yield return FindField();
            if (_airField.HasValue) yield return AirCases();
            HitsOff();
            StickOff();
            UnhookLog();
            Check("B265 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        private IEnumerator AirCases()
        {
            yield return Guard("B265 a helicopter hovers at 0.8 of the drag", Hovering(), 240f);
            yield return DrivenDone();
            yield return Guard("B266 a plane flies past", FlyingPlane(0.85f), 200f);
            yield return DrivenDone();
            yield return Guard("B267 a plane flies at the funnel", FlyingPlane(0f), 200f);
            yield return DrivenDone();
            yield return Guard("B272 a plane flies at one that is still forming", FlyingPlane(0f, true), 200f);
            yield return DrivenDone();
            yield return Guard("B268 parked ones, normal", ParkedThrows(AirHeight, 25, 2), 500f);
            CleanSpawned();
            _aimKind = TornadoKind.Super;
            try { yield return Guard("B269 parked ones, super", ParkedThrows(440, 45, 2), 700f); }
            finally { _aimKind = TornadoKind.Normal; }
            CleanSpawned();
        }

        private void StickOn()
        {
            _stick = ModPatches.Group(this, "test stick " + (++_groups), g =>
            {
                g.Patch(g.Method(typeof(PlayerPlaneMovement), "SimulateVehicleInput", typeof(PlaneInput)),
                    prefix: new HarmonyMethod(typeof(SelfTest), nameof(PlaneStick)) { priority = Priority.First });
                g.Patch(g.Method(typeof(PlayerHelicopterMovement), "SimulateHelicopter", typeof(HelicopterInput)),
                    prefix: new HarmonyMethod(typeof(SelfTest), nameof(HeliStick)) { priority = Priority.First });
            });
            Check("B265 the stick patch applies", _stick.Active, _stick.Error);
        }

        private void StickOff()
        {
            _planeStick = null;
            _heliStick = null;
            _stick.Harmony.UnpatchSelf();
        }

        private static void PlaneStick(ref PlaneInput __0) { if (_planeStick.HasValue) __0 = _planeStick.Value; }
        private static void HeliStick(ref HelicopterInput __0) { if (_heliStick.HasValue) __0 = _heliStick.Value; }

        // Those two ids are the vehicles' own, not addresses: the game's vehicle list gives the address to spawn by.
        private static string AircraftAddress(string id)
        {
            // By reflection: the reference assemblies the test builds against lack this overload.
            var reference = ModInterop.As<VehicleAssetReference>(ModInterop.Call(ModInterop.Method(typeof(VehicleManager), "GetVehicleReference", typeof(Guid)),
                                                                                  UnitySingleton<VehicleManager>.Instance, new Guid(id)));
            string address = reference != null && reference.prefab != null ? reference.prefab.AssetGUID : null;
            Info($"DATA aircraft {id} -> address {address ?? "none"}");
            return address ?? id;
        }

        // Where a craft waits until the tornado is grown: in the open, farther from its whole path than it reaches. Waiting where
        // the path goes, it was lifted before the test had put it in place. A forming one is put early and needs none of this.
        private bool Parking(string id, TornadoPlan plan, Vector3 meets, out Vector3 at)
        {
            var side = Vector3.Cross(Vector3.up, Heading(plan));
            foreach (float off in new[] { -220f, -260f, -190f, 220f, 260f, -150f, 190f })
                foreach (float along in new[] { 0f, -80f, 80f })
                {
                    at = Floor(meets + side * off + Heading(plan) * along);
                    float nearest = float.PositiveInfinity;
                    for (double age = _lead; age <= _lead + 120; age += 1)
                    {
                        var foot = plan.Path.At(age);
                        nearest = Mathf.Min(nearest, new Vector2((float)foot.X - at.x, (float)foot.Z - at.z).magnitude);
                    }
                    // A grown tornado of this height reaches an occupied craft from some 145 m.
                    if (nearest < 175f || !Open(at)) continue;
                    Info($"DATA {id} waits at {at}, never nearer than {nearest:F0} m to the path");
                    return true;
                }
            at = meets;
            Check($"{id} somewhere to wait off the path", false, $"none round {meets}");
            return false;
        }

        // One in the open with the player at its controls, its engine up to speed.
        private IEnumerator BoardAircraft(string address, Vector3 at, Vector3 along)
        {
            var made = new List<Tracked>();
            yield return Spawn(AircraftAddress(address), OnGround(at, 1.5f), made, "an aircraft to fly");
            if (made.Count == 0) yield break;
            var craft = made[0].Original.GetComponent<PlayerVehicle>();
            craft.transform.rotation = Quaternion.LookRotation(along);
            yield return Wait(3f);
            var character = Character();
            character.SetPlayerPositionAndRotation(craft.transform.position + Vector3.up * 3f + craft.transform.right * 3f, craft.transform.rotation, true);
            yield return Wait(2f);
            craft.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 10f, seated);
            Check("B265 the player sits in it", seated.Ok);
            if (!seated.Ok) yield break;
            yield return Wait(2f);
            _driven = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && Aircraft.Is(v) && Candidates.Occupied(v))
                .OrderBy(v => (v.transform.position - at).sqrMagnitude).FirstOrDefault();
            Check("B265 the aircraft with the player in it", _driven && Aircraft.Flown(_driven));
            if (!_driven) yield break;
            Info($"DATA B265 {_driven.name}, layer {LayerMask.LayerToName(_driven.gameObject.layer)}, {_driven.GetComponent<Rigidbody>().mass:F0} kg");
        }

        // Moved to where the test wants it, with a speed; the game's height hold is told as at boarding.
        private void Put(Vector3 at, Vector3 along, float speed)
        {
            SameLuck();
            var body = _driven.GetComponent<Rigidbody>();
            var turned = Quaternion.LookRotation(along);
            body.position = at;
            body.rotation = turned;
            _driven.transform.SetPositionAndRotation(at, turned);
            body.angularVelocity = Vector3.zero;
            body.velocity = along * speed;
            var heli = _driven.GetComponent<PlayerHelicopterMovement>();
            if (heli) ModInterop.Call(ModInterop.Method(typeof(PlayerHelicopterMovement), "OnPlayerDriverChanged",
                                      typeof(ActionEnterExitInteract), typeof(PlayerController), typeof(PlayerController)), heli, null, null, null);
            _driven.SetVehicleEnabled(false);
            _driven.SetVehicleEnabled(true);
        }

        private sealed class AirLog
        {
            internal bool Pushed, Lifted, Off, Back, Seated = true;
            internal float Top, Turned, Fastest, ThrownAt = -1f, BackAt = -1f, Rode, Flung;
            internal string Track = "";
            private float _logged, _thrown;

            internal void Look(ObjectCatch.Held held, PlayerVehicle craft, Vortex vortex)
            {
                if (!craft) return;
                var body = craft.GetComponent<Rigidbody>();
                float over = body.position.y - vortex.Foot.y;
                bool was = Lifted;
                Pushed |= held != null && held.Pushed;
                Lifted |= held != null && held.Lifted;
                Off |= Lifted && !craft.IsVehicleEnabled();
                if (was && held == null && ThrownAt < 0f) { ThrownAt = over; _thrown = Time.time; }
                if (ThrownAt >= 0f && !Back && craft.IsVehicleEnabled()) { Back = true; BackAt = Time.time - _thrown; }
                if (held != null && held.Lifted) Rode += Time.deltaTime;
                if (ThrownAt >= 0f && Flung == 0f) Flung = new Vector2(body.velocity.x, body.velocity.z).magnitude;
                Top = Mathf.Max(Top, over);
                if (Lifted && !Back) Turned += body.angularVelocity.magnitude * Mathf.Rad2Deg * Time.deltaTime;
                Fastest = Mathf.Max(Fastest, -body.velocity.y);
                if (Time.time < _logged) return;
                _logged = Time.time + 1f;
                var flat = body.position - vortex.Foot;
                flat.y = 0;
                Track += $" {flat.magnitude:F0}/{over:F0}/{Vector3.Angle(body.rotation * Vector3.up, Vector3.up):F0}/{body.velocity.magnitude:F0}";
            }

            public override string ToString() => $"pushed {Pushed}, lifted {Lifted}, controls off {Off}, thrown at {ThrownAt:F0} m, back after {BackAt:F1} s, rode {Rode:F1} s, flung at {Flung:F0} m/s, " +
                $"top {Top:F0} m, turned {Turned:F0} degrees, fastest fall {Fastest:F0} m/s; each second distance/height/tilt/speed:{Track}";
        }

        private static AirLog _flight;

        private static bool Gone(PlayerVehicle craft) => !craft || !craft.gameObject.activeInHierarchy;

        private IEnumerator Hovering()
        {
            var spot = Vector3.zero;
            yield return AirSpot(at => spot = at);
            var plan = PlanAt(spot, AirHeight, 20, 30f, (at, p) => Open(at), out var meets);
            if (!Parking("B265", plan, meets, out var wait)) yield break;
            yield return BoardAircraft(Heli, wait, Heading(plan));
            if (!_driven) yield break;
            _heliStick = new HelicopterInput { yRotationAngle = _driven.transform.eulerAngles.y };
            yield return Wait(5f);
            var flight = _flight = new AirLog();
            bool put = false;
            int shot = 0;
            Engine.Start(plan, _lead);
            yield return Watching(110f, () =>
            {
                if (Engine.Vortexes.Count == 0 || Gone(_driven)) return;
                var live = Engine.Vortexes[0];
                if (!put && ObjectCatch.Active(live) && live.Vortex.Life.Power > 0.9)
                {
                    var t = ObjectCatch.Twister(live);
                    var side = Vector3.Cross(Vector3.up, Heading(plan));
                    var at = live.Vortex.Foot + side * (0.8f * (float)Catch.PullRadius(CatchKind.Occupied, t));
                    Put(at + Vector3.up * 30f, -side, 0f);
                    put = true;
                    StartCoroutine(Shot("air-hover-0"));
                }
                if (!put) return;
                flight.Look(HeldCar(), _driven, live.Vortex);
                if (shot == 0 && flight.Lifted || shot == 1 && flight.ThrownAt >= 0f || shot == 2 && flight.Back) StartCoroutine(Shot($"air-hover-{++shot}"));
            }, () => Gone(_driven) || flight.Back && _airShort || flight.Back && _driven.GetComponent<Rigidbody>().velocity.magnitude < 3f);
            Info($"DATA B265 hover: {flight}");
            Check("B265 it was placed beside a grown tornado", put);
            Check("B265 the hovering helicopter is drawn in and lifted, controls off", flight.Pushed && flight.Lifted && flight.Off);
            Check("B265 it is whirled and tumbles", flight.Turned > 500f || Gone(_driven), $"{flight.Turned:F0} degrees");
            Check("B265 the controls come back, or it was wrecked first", flight.Back || Gone(_driven), $"after {flight.BackAt:F1} s");
            yield return AirDone("B265");
        }

        // A place in the air this high over the ground with nothing in front for so many metres; higher until there is.
        private static Vector3 Free(Vector3 at, Vector3 along, float metres, float height, float most)
        {
            float ground = Floor(at).y;
            for (float up = height; ; up += 8f)
            {
                at.y = ground + up;
                if (up >= most || !Physics.SphereCast(at, 6f, along, out _, metres, Ground.Solid, QueryTriggerInteraction.Ignore)) return at;
            }
        }

        // A plane at 50 m/s straight along, passing at a share of the drag radius; the test holds its course.
        private IEnumerator FlyingPlane(float share, bool forming = false)
        {
            string id = forming ? "B272" : share > 0f ? "B266" : "B267";
            var spot = Vector3.zero;
            yield return AirSpot(at => spot = at);
            var plan = PlanAt(spot, AirHeight, 20, 30f, (at, p) => Open(at), out var meets);
            var wait = meets;
            if (!forming && !Parking(id, plan, meets, out wait)) yield break;
            yield return BoardAircraft(Plane, wait, Heading(plan));
            if (!_driven) yield break;
            var flight = _flight = new AirLog();
            bool put = false;
            int shot = 0;
            float line = 0f, shoved = 0f, tilted = 0f, nearest = 999f, reach = 0f;
            Vector3 side = default, from = default;
            Engine.Start(plan, forming ? -0.25 * plan.Buildup : _lead);
            yield return Watching(110f, () =>
            {
                if (Engine.Vortexes.Count == 0 || Gone(_driven)) return;
                var live = Engine.Vortexes[0];
                if (!put && ObjectCatch.Active(live) && (forming ? live.Vortex.Age > -0.12 * plan.Buildup : live.Vortex.Life.Power > 0.9))
                {
                    reach = (float)Catch.PullRadius(CatchKind.Occupied, ObjectCatch.Twister(live));
                    var along = Heading(plan);
                    side = Vector3.Cross(Vector3.up, along);
                    // From behind, near enough to be there in a few seconds and over whatever stands on the way: the first run's
                    // planes were down before they reached it.
                    float back = share > 0f ? 0.8f * reach : (float)Catch.LiftRadius(CatchKind.Occupied, ObjectCatch.Twister(live)) + 60f;
                    from = Free(live.Vortex.Foot + side * (share * reach) - along * back, along, back + 40f,
                                forming ? (float)(live.Vortex.Life.Height * (1 - 0.6 * live.Vortex.Life.Length)) : 60f, 0.8f * (float)live.Vortex.Life.Height);
                    Info($"DATA {id} put {back:F0} m behind it, {from.y - live.Vortex.Foot.y:F0} m over its foot, {from.y - Floor(from).y:F0} m over the ground");
                    line = Vector3.Dot(from, side);
                    _planeStick = new PlaneInput { acceleration = 1f, xRotationAngle = 0f, yRotationAngle = Quaternion.LookRotation(along).eulerAngles.y };
                    Put(from, along, 50f);
                    put = true;
                }
                if (!put) return;
                var body = _driven.GetComponent<Rigidbody>();
                var flat = body.position - live.Vortex.Foot;
                flat.y = 0;
                nearest = Mathf.Min(nearest, flat.magnitude);
                flight.Look(HeldCar(), _driven, live.Vortex);
                if (!flight.Lifted)
                {
                    shoved = Mathf.Max(shoved, line - Vector3.Dot(body.position, side));
                    tilted = Mathf.Max(tilted, Vector3.Angle(body.rotation * Vector3.up, Vector3.up));
                }
                if (shot == 0 && flight.Pushed || shot == 1 && flight.Lifted || shot == 2 && flight.ThrownAt >= 0f || shot == 3 && flight.Back)
                    StartCoroutine(Shot($"air-plane-{id}-{++shot}"));
            }, () => Gone(_driven) || put && (flight.Back && _airShort || flight.Back && _driven.GetComponent<Rigidbody>().position.y > 40f && flight.BackAt > 0f
                || !flight.Lifted && Vector3.Distance(_driven.transform.position, from) > 2f * reach));
            Info($"DATA {id} {(share > 0f ? "passing" : "at the funnel")}: nearest {nearest:F0} m, shoved {shoved:F1} m, tilted {tilted:F0} degrees; {flight}");
            if (forming) Check("B272 the forming funnel takes hold of it: its lift there is only some 15 m wide", flight.Pushed, $"lifted {flight.Lifted}, shoved {shoved:F1} m, tilted {tilted:F0} degrees");
            else if (share > 0f)
            {
                Check("B266 a plane flying past is shoved toward the tornado and shaken", flight.Pushed && shoved > 3f && tilted > 4f, $"{shoved:F1} m, {tilted:F0} degrees");
                // Measured, not judged: the drag is meant to be this strong (more pull and reach were asked for, and 0.1.1 was
                // flown and approved with it), and a plane passing here can be drawn in and lifted.
                Info($"DATA B266 flying past: nearest {nearest:F0} m, shoved {shoved:F1} m, lifted {flight.Lifted}, {(Gone(_driven) ? "wrecked" : "whole")}");
            }
            else
            {
                Check("B267 a plane flying at the funnel is lifted, controls off", flight.Lifted && flight.Off);
                Check("B267 it is whirled round for a while and tumbles", flight.Rode > 4f && flight.Turned > 500f || Gone(_driven), $"{flight.Rode:F1} s, {flight.Turned:F0} degrees");
                Check("B267 it is flung out fast, or blew up in there", flight.Flung > 25f || Gone(_driven), $"{flight.Flung:F0} m/s at {flight.ThrownAt:F0} m");
                Check("B267 the controls come back, or it was wrecked first", flight.Back || Gone(_driven), $"after {flight.BackAt:F1} s");
            }
            yield return AirDone(id);
        }

        // Whoever was inside is alive, whether it was wrecked or not.
        private IEnumerator AirDone(string id)
        {
            _planeStick = null;
            _heliStick = null;
            Engine.End();
            yield return Wait(6f);
            Info($"DATA {id} afterwards: {(Gone(_driven) ? "wrecked" : "whole")}, seated {Presser.IsSeated}, player {(Character() && Character().IsDead() ? "dead" : "alive")}");
            if (!Gone(_driven)) Check($"{id} its controls work again", Aircraft.Flown(_driven) || !_driven.GetDriverPlayerController());
        }

        // Two of each kind stand in the way of one tornado after another; how many are wrecked is counted, not judged one by one.
        private IEnumerator ParkedThrows(double height, double lead, int rounds)
        {
            string id = height > 200 ? "B269" : "B268";
            int thrown = 0, wrecked = 0, planes = 0, planesWrecked = 0, trapped = 0, under = 0;
            float highest = 0f;
            for (int round = 0; round < rounds; round++)
            {
                var spot = Vector3.zero;
                yield return AirSpot(at => spot = at);
                var plan = PlanAt(spot, height, lead, 30f, (at, p) => Open(at), out var meets);
                var made = new List<Tracked>();
                var side = Vector3.Cross(Vector3.up, Heading(plan));
                foreach (var (address, name, off) in new[] { (Plane, "plane", -18f), (Heli, "helicopter", 18f), (Plane, "plane", -40f), (Heli, "helicopter", 40f) })
                    yield return Spawn(AircraftAddress(address), OnGround(meets + side * off, 1f), made, name);
                yield return Wait(4f);
                var tops = new float[made.Count];
                var lifted = new bool[made.Count];
                var seen = new GameObject[made.Count];
                int shot = 0;
                Engine.Start(plan, _lead);
                yield return Watching((float)lead + 75f, () =>
                {
                    for (int i = 0; i < made.Count; i++)
                    {
                        var now = made[i].Original && ObjectCatch.Copies.TryGetValue(made[i].Original.GetComponent<WorldDynamicObject>().GetInstanceID(), out var copy) ? copy : seen[i] ? seen[i] : made[i].Original;
                        if (!now || !now.activeInHierarchy) continue;
                        seen[i] = now;
                        var at = now.GetComponent<Rigidbody>().position;
                        tops[i] = Mathf.Max(tops[i], at.y - Floor(at).y);
                        var owner = now.GetComponent<WorldDynamicObject>();
                        lifted[i] |= ObjectCatch.Entries.TryGetValue(owner.GetInstanceID(), out var held) && held.Lifted;
                    }
                    if (round == 0 && (shot == 0 && lifted.Any(l => l) || shot == 1 && tops.Any(x => x > 25f))) StartCoroutine(Shot($"air-parked-{id}-{++shot}"));
                });
                Engine.End();
                yield return Wait(3f);
                for (int i = 0; i < made.Count; i++)
                {
                    if (!lifted[i]) continue;
                    bool plane = made[i].Name == "plane", gone = !seen[i] || !seen[i].activeInHierarchy;
                    thrown++;
                    if (plane) planes++;
                    highest = Mathf.Max(highest, tops[i]);
                    if (gone) { wrecked++; if (plane) planesWrecked++; continue; }
                    var body = seen[i].GetComponent<Rigidbody>();
                    if (body.position.y < Floor(body.position).y - 2f && !InSea(body.position)) under++;
                    if (body.velocity.magnitude > 5f) trapped++;
                }
                Info($"DATA {id} round {round + 1}: lifted {string.Join(", ", made.Select((m, i) => $"{m.Name} {(lifted[i] ? $"{tops[i]:F0} m" : "no")}{(!seen[i] || !seen[i].activeInHierarchy ? " wrecked" : "")}"))}");
                CleanSpawned();
                foreach (var one in seen) if (one) Despawn(one);
                yield return Wait(3f);
            }
            Info($"DATA {id} {height:F0} m: {thrown} thrown, planes {planesWrecked} of {planes} wrecked, helicopters {wrecked - planesWrecked} of {thrown - planes}; blown up by us {Aircraft.Burst}, tumbled {Aircraft.Tumbled} of {Aircraft.LetGoes} since the start; highest {highest:F0} m");
            Check($"{id} parked aircraft are lifted and thrown", thrown >= rounds * 2, $"{thrown} of {rounds * 4}");
            Check($"{id} not every one is wrecked", wrecked < thrown, $"{wrecked} of {thrown}");
            Check($"{id} none is under the ground or still in the air", under == 0 && trapped == 0, $"{under} under, {trapped} moving");
        }
    }
}
