// The release run: Mode = release is how tornados end (Mode = longer) and then the aircraft (Mode = air) in one launch;
// Mode = releaseshots takes the pictures for the release page: close up by day, someone lifted, the menu outdoors, an
// aircraft in the air near the funnel. HUD off but for the menu's.
using System;
using System.Collections;
using System.Linq;
using Disasters;
using Sky = Disasters.Storm;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private IEnumerator Release()
        {
            yield return Wait(5f);
            var start = Character().GetPlayerPosition();
            yield return Guard("longer", LongerSection(), 330f);
            yield return Guard("longer cleanup", CleanUp(start), 400f);
            yield return Guard("air", Air(), 1200f);
        }

        private IEnumerator ReleaseShots()
        {
            yield return Wait(5f);
            var start = Character().GetPlayerPosition();
            yield return Ready();
            HookLog(null);
            yield return SetTimeAndWait(DayTime);
            yield return Guard("shot close", ShotClose(), 100f);
            yield return BigDone();
            yield return Guard("shot lifted", ShotLifted(), 120f);
            yield return BigDone();
            yield return Guard("shot menu", ShotMenu(), 40f);
            yield return Guard("shot menu cleanup", CleanUp(start), 400f);
            yield return Ready();
            yield return SetTimeAndWait(DayTime);
            _stick = ModPatches.Group(this, "test stick " + (++_groups), g =>
            {
                g.Patch(g.Method(typeof(PlayerPlaneMovement), "SimulateVehicleInput", typeof(PlaneInput)),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(SelfTest), nameof(PlaneStick)) { priority = HarmonyLib.Priority.First });
                g.Patch(g.Method(typeof(PlayerHelicopterMovement), "SimulateHelicopter", typeof(HelicopterInput)),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(SelfTest), nameof(HeliStick)) { priority = HarmonyLib.Priority.First });
            });
            yield return Guard("shot helicopter", ShotAircraft(true), 130f);
            yield return DrivenDone();
            yield return Guard("shot plane", ShotAircraft(false), 130f);
            yield return DrivenDone();
            _planeStick = null;
            _heliStick = null;
            _stick.Harmony.UnpatchSelf();
            Check("release shots: no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            UnhookLog();
        }

        // Where the two things the picture is of land in it (0 to 1 is inside).
        private static string InPicture(Vector3 subject, Vector3 foot)
        {
            var camera = ModCameras.All.First(c => c.LocalPlayerId == 0).Camera;
            Vector3 a = camera.WorldToViewportPoint(subject), b = camera.WorldToViewportPoint(foot + Vector3.up * 15f);
            return $"subject at {a.x:F2},{a.y:F2} ({a.z:F0} m), funnel at {b.x:F2},{b.y:F2} ({b.z:F0} m)";
        }

        // The camera Pin made, moved while the tornado runs.
        private void Aimed(Vector3 eye, Vector3 look)
        {
            if (_focus[0]) _focus[0].transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
        }

        // A camera beside the subject that has the funnel behind it, off to one side.
        private void Beside(Vector3 subject, Vector3 foot, float distance)
        {
            var radial = new Vector3(subject.x - foot.x, 0f, subject.z - foot.z).normalized;
            var round = Vector3.Cross(Vector3.up, radial);
            var eye = Lifted(subject + (radial * 0.6f + round * 0.8f).normalized * distance + Vector3.up * 2f);
            var axis = new Vector3(foot.x, subject.y, foot.z);
            Aimed(eye, Vector3.Lerp(subject, axis, 0.4f));
        }

        private IEnumerator ShotClose()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            double lift = Tuning.Lift, strength = Tuning.Strength, wind = Tuning.Wind;
            // The player stays where the picture wants them.
            Tuning.Lift = 0.01;
            Tuning.Strength = 0;
            Tuning.Wind = 0;
            Sky.Off = false;
            try
            {
                _view = Flat(ClearYaw(spot, 100f));
                _stage = OnGround(spot);
                foreach (float distance in new[] { 60f, 90f })
                {
                    Engine.End();
                    yield return Frames(2);
                    var from = OnGround(_stage - _view * distance);
                    Character().SetPlayerPositionAndRotation(from + Vector3.up * 1.2f, Quaternion.LookRotation(_view), true);
                    yield return Wait(3f);
                    var eye = Lifted(from - _view * 6f + Vector3.Cross(Vector3.up, _view) * 2f + Vector3.up * 3.5f);
                    yield return Pin(eye, _stage + Vector3.up * 35f);
                    var plan = Standing(TornadoKind.Normal, AirHeight);
                    Engine.Start(plan, plan.PlannedArrival + 5);
                    Sky.Request();
                    yield return Wait(8f);
                    for (int i = 0; i < 2; i++)
                    {
                        yield return WaitFor(() => Engine.Vortexes.Any(v => v.Vortex.Gusts.Level(v.Vortex.Age) > 0.4), 15f);
                        yield return Wait(0.7f);
                        Info($"DATA shot close {distance:F0} m #{i}: {InPicture(Hip(), _stage)}, dust puffs {GroundDust.Shown}");
                        yield return Shot($"release-close-{distance:F0}m-{i}");
                        yield return Wait(3f);
                    }
                }
            }
            finally
            {
                Tuning.Lift = lift;
                Tuning.Strength = strength;
                Tuning.Wind = wind;
                Unpin();
            }
        }

        private IEnumerator ShotLifted()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, AirHeight, 12, 30f, (at, p) => Open(at), out var meets);
            yield return Stand(meets);
            Sky.Off = false;
            yield return Pin(Lifted(meets + Vector3.back * 25f + Vector3.up * 8f), meets + Vector3.up * 8f);
            uint id = IdOfPlayer(0);
            int shots = 0;
            float next = 0f;
            Engine.Start(plan, _lead);
            Sky.Request();
            yield return Watching(70f, () =>
            {
                if (Engine.Vortexes.Count == 0) return;
                var foot = (Vector3)Engine.Vortexes[0].Vortex.Foot;
                var at = Hip();
                var one = Caught(id);
                bool up = one != null && one.Lifts > 0 && at.y - Floor(at).y > 6f;
                if (!up) return;
                Beside(at, foot, shots % 2 == 0 ? 16f : 30f);
                if (Time.time < next) return;
                // The first time round only moves the camera, so it has had a moment there.
                if (next > 0f)
                {
                    Info($"DATA shot lifted #{shots}: {at.y - Floor(at).y:F0} m up, {Flat2(at - foot):F0} m from the foot, {InPicture(at, foot)}");
                    StartCoroutine(Shot($"release-lifted-{shots++}"));
                }
                next = Time.time + 1.2f;
            }, () => shots >= 6);
            Check("release shots: someone lifted beside the funnel", shots > 0, $"{shots} pictures");
            Unpin();
        }

        private static float Flat2(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private IEnumerator ShotMenu()
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            Sky.Off = true;
            yield return Wait(5f);
            ShowUi(true);
            ModMenu.Open(Presser);
            yield return Wait(0.7f);
            bool opened = KitProbe.OpenEntry(Presser, "Disasters");
            yield return Wait(1.5f);
            Check("release shots: the Disasters menu is open outdoors", opened && ModMenu.IsOpen(Presser), KitProbe.Title(Presser));
            yield return Shot("release-menu");
            ModMenu.Close(Presser);
        }

        private IEnumerator ShotAircraft(bool heli)
        {
            string name = heli ? "helicopter" : "plane";
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            var plan = PlanAt(spot, AirHeight, 20, 30f, (at, p) => Open(at), out var meets);
            yield return BoardAircraft(heli ? Heli : Plane, meets, Heading(plan));
            if (!_driven) yield break;
            if (heli) _heliStick = new HelicopterInput { yRotationAngle = _driven.transform.eulerAngles.y };
            yield return Wait(5f);
            Sky.Off = false;
            bool put = false;
            int shots = 0;
            float next = 0f, putAt = 0f;
            Engine.Start(plan, _lead);
            Sky.Request();
            yield return Pin(Lifted(meets + Vector3.back * 60f + Vector3.up * 30f), meets + Vector3.up * 30f);
            yield return Watching(100f, () =>
            {
                if (Engine.Vortexes.Count == 0 || Gone(_driven)) return;
                var live = Engine.Vortexes[0];
                var foot = (Vector3)live.Vortex.Foot;
                if (!put && ObjectCatch.Active(live) && live.Vortex.Life.Power > 0.9)
                {
                    float reach = (float)Catch.PullRadius(CatchKind.Occupied, ObjectCatch.Twister(live));
                    var along = Heading(plan);
                    var side = Vector3.Cross(Vector3.up, along);
                    if (heli) Put(foot + side * (0.6f * reach) + Vector3.up * 30f, -side, 0f);
                    else
                    {
                        _planeStick = new PlaneInput { acceleration = 1f, xRotationAngle = 0f, yRotationAngle = Quaternion.LookRotation(along).eulerAngles.y };
                        Put(foot + side * (0.5f * reach) - along * 70f + Vector3.up * 35f, along, 50f);
                    }
                    put = true;
                    putAt = Time.time;
                }
                if (!put) return;
                var at = _driven.transform.position;
                if (Flat2(at - foot) > 120f) return;
                Beside(at, foot, shots % 2 == 0 ? 18f : 32f);
                if (Time.time < next || Time.time < putAt + 0.5f || at.y - Floor(at).y < 8f) return;
                if (next > 0f)
                {
                    Info($"DATA shot {name} #{shots}: {at.y - Floor(at).y:F0} m up, {Flat2(at - foot):F0} m from the foot, {InPicture(at, foot)}");
                    StartCoroutine(Shot($"release-{name}-{shots++}"));
                }
                next = Time.time + (heli ? 1.5f : 0.7f);
            }, () => shots >= 6 || Gone(_driven));
            Check($"release shots: the {name} in the air near the funnel", shots > 0, $"{shots} pictures");
            _planeStick = null;
            _heliStick = null;
            Unpin();
            Engine.End();
            yield return Wait(4f);
        }
    }
}
