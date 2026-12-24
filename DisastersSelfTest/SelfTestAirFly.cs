// Mode = airfly: the flown cases of Mode = air again and again, with what each craft hits. One try says nothing: the blows are drawn
// anew each time. Here try n has the same blows in every run, so two builds can be compared. Both modes fly over open ground: in the
// city, where they flew before, the towers stand 80 m high round the tornado and wrecked craft the wind had only pushed.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Disasters;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // The flattest land east of the city, by the mod's map of the island; the first of these with nothing tall round it is taken.
        private static readonly Vector3[] Fields =
        {
            new Vector3(350, 40, -100), new Vector3(400, 40, -150), new Vector3(450, 40, -50), new Vector3(400, 40, 0), new Vector3(350, 35, 50),
            new Vector3(300, 30, 100), new Vector3(350, 30, 100), new Vector3(450, 40, -200),
        };

        private const int Tries = 5;
        // The planes sink to about 35 m in the blows.
        private const float FieldRoom = 330f, TallestRoof = 30f;
        private Vector3? _airField;
        private uint _airSeed;
        private bool _airShort;
        private PatchGroup _airHits;
        private static PlayerVehicle _watched;
        private static string _wreckedBy, _wreckedHow;
        private static int _contacts;
        private static readonly List<string> Fates = new List<string>();

        private IEnumerator AirSpot(Action<Vector3> found)
        {
            yield return Teleport(_airField.Value);
            found(Floor(_airField.Value));
        }

        // All places are measured and the lowest taken. Without one low enough nothing is flown: a wreck would say nothing about the mod.
        // A place where a ray hit nothing is not free.
        private IEnumerator FindField()
        {
            _airField = null;
            Vector3 best = default;
            float lowest = float.PositiveInfinity;
            foreach (var at in Fields)
            {
                yield return Teleport(at);
                float top = Highest(at, FieldRoom, out var missed);
                Info($"DATA field {at}: highest solid thing {top:F0} m over it" + (missed.HasValue ? "; " + Missed(missed.Value) : ""));
                if (top < lowest) { lowest = top; best = at; }
            }
            if (lowest <= TallestRoof)
            {
                _airField = best;
                Info($"DATA field taken: {best}, {lowest:F0} m");
            }
            Check("open ground to fly over, nothing tall round it", _airField.HasValue, $"lowest {lowest:F0} m");
        }

        private IEnumerator AirFly()
        {
            yield return Ready();
            HookLog(null);
            StickOn();
            HitsOn();
            _airShort = true;
            _flew = false;
            Fates.Clear();
            yield return FindField();
            for (int go = 1; go <= Tries && _airField.HasValue; go++) yield return FlyAll(go);
            _airShort = false;
            _airSeed = 0;
            foreach (var fate in Fates) Info("DATA fate " + fate);
            foreach (var group in Fates.GroupBy(f => f.Split(' ')[0]))
                Info($"DATA fates {group.Key}: {group.Count()} tries, {group.Count(f => f.Contains("lifted True"))} lifted, {group.Count(f => f.Contains("wrecked before"))} wrecked before that");
            HitsOff();
            StickOff();
            UnhookLog();
            if (_flew)
            {
                Check("airfly none is wrecked before the tornado lifts it", !Fates.Any(f => f.Contains("wrecked before")), string.Join("; ", Fates.Where(f => f.Contains("wrecked before"))));
                Check("airfly no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            else
            {
                Skip("airfly none is wrecked before the tornado lifts it", NoFlight);
                Skip("airfly no exception from the mod", NoFlight);
            }
        }

        private string NoFlight => _airField.HasValue ? "no craft was put in front of a tornado" : "no open ground to fly over";

        private IEnumerator FlyAll(int go)
        {
            _airSeed = (uint)(7919 * go);
            foreach (var (name, fly) in new (string, Func<IEnumerator>)[]
                     { ("hover", Hovering), ("past", () => FlyingPlane(0.85f)), ("at", () => FlyingPlane(0f)), ("forming", () => FlyingPlane(0f, true)) })
            {
                // The claims run is shorter: two tries of hover and past are enough there.
                if (_mode.Value.StartsWith("claims") && go > 2 && (name == "hover" || name == "past")) continue;
                _watched = null;
                _wreckedBy = _wreckedHow = null;
                _contacts = 0;
                _flight = null;
                yield return Guard($"airfly {name} {go}", fly(), 200f);
                Fates.Add($"{name} {go}: lifted {_flight?.Lifted}, {(_wreckedBy == null ? "whole" : (_wreckedHow == "before" ? "wrecked before it was lifted" : "wrecked " + _wreckedHow) + " by " + _wreckedBy)}, {_contacts} contacts");
                yield return DrivenDone();
            }
        }

        // The highest solid thing round there, over the ground in the middle. Where nothing is loaded nobody can say.
        private static float Highest(Vector3 at, float within, out Vector3? missed)
        {
            missed = null;
            float ground = Floor(at).y, top = 0f;
            for (float x = -within; x <= within; x += 12f)
                for (float z = -within; z <= within; z += 12f)
                {
                    if (!Physics.Raycast(new Vector3(at.x + x, 500f, at.z + z), Vector3.down, out var hit, 600f, Ground.Solid, QueryTriggerInteraction.Ignore))
                    {
                        missed = new Vector3(at.x + x, 0f, at.z + z);
                        return float.PositiveInfinity;
                    }
                    top = Mathf.Max(top, hit.point.y - ground);
                }
            return top;
        }

        // What the mod's coarse map and the loaded terrain say where a ray hit nothing.
        private static string Missed(Vector3 at)
        {
            var point = new Point2(at.x, at.z);
            string map = Island.Outside(point) ? "outside the island" : Island.Land(point) ? $"land about {Island.Height(at.x, at.z):F0} m high" : "sea";
            string terrain = Ground.Terrain(at.x, at.z, out var h) ? $"loaded, {h:F0} m" : "none loaded";
            return $"first ray to miss at ({at.x:F0}, {at.z:F0}): the map says {map}, terrain there {terrain}";
        }

        // The same blows and the same ride in every run.
        private void SameLuck()
        {
            // A craft is being put in front of a tornado: a flight has started.
            _flew = true;
            _watched = _driven;
            if (_airSeed == 0) return;
            const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            foreach (var type in new[] { typeof(Aircraft), typeof(ObjectCatch) })
            {
                object luck = type.GetField("Luck", all).GetValue(null);
                typeof(Rng).GetField("_s", all).SetValue(luck, _airSeed * 2654435761u | 1u);
            }
            // Taking a craft the tornado already has out of the mod's list would leave its claim open.
            if (Aircraft.Coming(_driven) || HeldCar()?.Lifted == true)
            {
                Check("the craft was put in place before the tornado had it", false, "its blows are not the fixed ones");
                return;
            }
            ((IDictionary)typeof(Aircraft).GetField("All", all).GetValue(null)).Remove(_driven.GetInstanceID());
        }

        // ------------------------------------------------------------------ what it hits

        private void HitsOn()
        {
            _airHits = ModPatches.Group(this, "test hits " + (++_groups), g =>
            {
                g.Patch(g.Method(typeof(PlayerPlaneMovement), "OnCollisionEnter", typeof(Collision)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(PlaneHit)));
                g.Patch(g.Method(typeof(PlayerHelicopterMovement), "OnCollisionEnter", typeof(Collision)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(HeliHit)));
                g.Patch(g.Method(typeof(PlayerVehicle), "DestroyGameObject"), prefix: new HarmonyMethod(typeof(SelfTest), nameof(Destroying)));
            });
            Check("the hits are watched", _airHits.Active, _airHits.Error);
        }

        private void HitsOff()
        {
            _airHits?.Harmony.UnpatchSelf();
            _airHits = null;
        }

        private static string _lastHit;
        private static int _lastHitFrame = -1;

        private static void PlaneHit(PlayerPlaneMovement __instance, Collision __0) => Hit(__instance, __0, true);
        private static void HeliHit(PlayerHelicopterMovement __instance, Collision __0) => Hit(__instance, __0, false);

        private static void Hit(Component craft, Collision hit, bool plane)
        {
            var vehicle = craft.GetComponent<PlayerVehicle>();
            if (hit.contactCount == 0) return;
            var normal = hit.GetContact(0).normal;
            // The game's own two rules.
            float into = Vector3.Scale(normal, -hit.relativeVelocity).magnitude, along = Vector3.Dot(-normal, hit.relativeVelocity.normalized);
            string name = hit.collider ? hit.collider.name : "nothing", layer = LayerMask.LayerToName(hit.gameObject.layer);
            var top = hit.transform ? hit.transform.root : null;
            var at = hit.GetContact(0).point;
            _lastHit = $"{layer} '{name}' of '{(hit.gameObject ? hit.gameObject.name : "")}' in '{(top ? top.name : "")}'{(hit.rigidbody ? $" moving {hit.rigidbody.velocity.magnitude:F0} m/s" : ", fixed")}, " +
                $"{hit.relativeVelocity.magnitude:F0} m/s, {(plane ? $"{into:F0} m/s into it (20 wrecks)" : $"dot {along:F2} (over -0.5 at 15 m/s wrecks)")}, normal {normal}, {at.y - Floor(at).y:F0} m over the ground at {at}";
            _lastHitFrame = Time.frameCount;
            if (vehicle != _watched) return;
            _contacts++;
            if (hit.relativeVelocity.magnitude >= 5f && _contacts <= 12) Info($"DATA hit {Stage(vehicle)}: {_lastHit}");
        }

        private static string Stage(PlayerVehicle vehicle)
        {
            // The stick is let go of when the try is over; what it does then says nothing.
            if (vehicle == _watched && !_planeStick.HasValue && !_heliStick.HasValue) return "after the try";
            var owner = vehicle ? vehicle.GetWorldDynamicObject() : null;
            if (owner && ObjectCatch.Entries.TryGetValue(owner.GetInstanceID(), out var held) && held.Lifted) return "in the funnel";
            return _flight != null && _flight.Lifted ? "after the ride" : "before";
        }

        private static void Destroying(PlayerVehicle __instance)
        {
            bool aircraft = Aircraft.Is(__instance);
            if (!aircraft && __instance != _watched) return;
            string by = _lastHitFrame == Time.frameCount ? _lastHit : "no contact: " + Environment.StackTrace.Replace("\n", " < ").Replace("\r", "");
            if (by.Length > 700) by = by.Substring(0, 700);
            if (__instance != _watched) { Info($"DATA another aircraft wrecked, {Stage(__instance)}: {by}"); return; }
            if (_wreckedBy != null) return;
            _wreckedHow = Stage(__instance);
            _wreckedBy = by;
            Info($"DATA WRECKED {_wreckedHow}: {by}");
        }
    }
}
