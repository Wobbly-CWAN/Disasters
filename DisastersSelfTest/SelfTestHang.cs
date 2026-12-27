// Nothing stays in the air (Mode = round, part "hang", about 4 minutes): H1 with the mod's keeper off, where a boat must
// hang, then H1 to H5 with it on. HangBoats, HangFall, HangStop and HangAfter each work on a flood that is already there.
// The rules are B840 to B849 in DisastersTests. Test copies only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using Disasters;
using Disasters.Weather;
using ModdingToolkit;
using UnityEngine;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // D144: a few lost props are the game's to bring back; a player's own never.
        private static bool FewLost(int since = 0) => Wet.Guard.Lost - since <= 5 && Wet.Guard.LostOwn == 0;

        private const double HangLevel = 45, HangSpeed = 0.17;
        private static readonly Vector3 HangRoof = new Vector3(-17f, 52.5f, -498f);

        private sealed class HangBoat
        {
            internal string Name, Pins = "";
            internal GameObject Made;
            internal WorldDynamicObject Owner;
            internal Rigidbody Body;
            internal double Spell, Longest, At, Over;
            internal bool Gone, GoneLoaded;
            internal Vector3 Last;
        }

        // The four of H1 and H5, and the tug of H2 and H4.
        private readonly List<HangBoat> _hangBoats = new List<HangBoat>();
        private HangBoat _hangFar;
        // A motorboat made where no player is near, in a loaded part: the game pins it in the air at once.
        private HangBoat _hangLone;
        private Vector3 _hangOut;
        private float _hangEdge;

        private IEnumerator Hang()
        {
            yield return Ready();
            yield return F5Setup();
            Disasters.Weather.Tuning.WaveNow = 0;
            EventHandler<LogEventArgs> hear = (_, e) =>
            {
                var text = e.Data?.ToString() ?? "";
                if (text.StartsWith("hanging:", StringComparison.Ordinal)) Info("DATA hang keeper " + text);
            };
            Plugin.Write.LogEvent += hear;
            try
            {
                F5Stand(HangRoof + Vector3.up * 0.5f);
                yield return Wait(4f);

                yield return HangOff();
                yield return HangRaise();
                if (!Wet.HighWater.On) yield break;
                yield return HangBoats(true);
                yield return HangFall("H1", true);
                yield return HangStop();
                yield return HangAfter();
                Check("hang no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Wet.Hanging.TestOff = false;
                Plugin.Write.LogEvent -= hear;
                _aimKind = TornadoKind.Normal;
                Engine.End();
                if (Wet.HighWater.On) Wet.HighWater.End(true);
                HangDespawn();
            }
        }

        // H1 without the keeper: the bug, or the rows with it on show nothing. Raises the sea by hand and puts it back.
        private IEnumerator HangOff()
        {
            Wet.Hanging.End();
            Wet.Hanging.TestOff = true;
            yield return HangRaise();
            if (Wet.HighWater.On)
            {
                yield return HangBoats(false);
                yield return HangFall("off H1", true);
                double worst = _hangBoats.Count == 0 ? 0 : _hangBoats.Max(b => b.Longest);
                Check("hang H1 with the keeper off a boat hangs over 5 s", worst > 5,
                      worst > 5 ? $"the bug is there: {HangTold(_hangBoats)}"
                                : $"NOT REPRODUCED, so H1 with the keeper on proves nothing: {HangTold(_hangBoats)}");
                yield return HangClear();
            }
            Wet.Hanging.TestOff = false;
        }

        private IEnumerator HangRaise()
        {
            yield return new WaitForFixedUpdate();
            bool begun = Wet.HighWater.Begin(at => ModSea.Depth(at.x, at.z) > 0.05, out var why);
            Check("hang the water rises", begun, why ?? "");
            if (!begun) yield break;
            yield return new WaitForFixedUpdate();
            Wet.HighWater.Level(HangLevel);
            yield return Wait(2f);
        }

        private IEnumerator HangClear()
        {
            HangDespawn();
            Wet.Hanging.End();
            Wet.HighWater.End(true);
            var down = new Outcome();
            yield return Until(() => !Wet.HighWater.On, 90f, down);
            Check("hang the water is put back", down.Ok);
            yield return Wait(3f);
        }

        private void HangDespawn()
        {
            foreach (var boat in _hangBoats.Concat(new[] { _hangFar, _hangLone }))
                if (boat != null && boat.Made) Despawn(boat.Made);
            _hangBoats.Clear();
            _hangFar = null;
            _hangLone = null;
        }

        /// <summary>Four boats 30 to 90 m from the player in deep water, and with <paramref name="far"/> a tug just inside
        /// the edge of the loaded part. With the sea raised and no waves.</summary>
        private IEnumerator HangBoats(bool far)
        {
            var calm = new Outcome();
            yield return Until(() => !Sea.Waves, 60f, calm);
            Check("hang the sea has no waves", calm.Ok, $"level {ModSea.Level:F1}");
            var player = Character().GetPlayerPosition();
            var spots = new List<Vector3>();
            for (float r = 30f; r <= 130f && spots.Count < 4; r += 5f)
                for (int a = 0; a < 360 && spots.Count < 4; a += 10)
                {
                    var at = player + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                    if (ModSea.Depth(at.x, at.z) < 20 || spots.Any(s => HangFlat(s, at) < 25f) || !PartLoaded(at) || !HangOpenSky(at)) continue;
                    spots.Add(new Vector3(at.x, (float)ModSea.Level + 0.5f, at.z));
                }
            Check("hang four places in deep water", spots.Count == 4, $"{spots.Count}");
            var kinds = new[] { ("tug", Tug), ("motorboat", MotorBoat), ("small fishing boat", SmallFishingBoat), ("sea plane", SeaPlane) };
            for (int i = 0; i < spots.Count; i++)
                yield return HangSpawn(kinds[i].Item1, kinds[i].Item2, spots[i], b => _hangBoats.Add(b));
            yield return HangLone(player, spots);
            if (!far) yield break;

            _hangEdge = 0f;
            for (int a = 0; a < 360 && _hangEdge == 0f; a += 15)
            {
                var way = Quaternion.Euler(0, a, 0) * Vector3.forward;
                float r = 50f;
                while (r < 400f && PartLoaded(player + way * r)) r += 5f;
                var at = player + way * (r - 10f);
                if (r >= 400f || ModSea.Depth(at.x, at.z) < 20 || spots.Any(s => HangFlat(s, at) < 30f)) continue;
                _hangEdge = r;
                _hangOut = way;
            }
            if (_hangEdge == 0f) yield break;
            var place = player + _hangOut * (_hangEdge - 10f);
            yield return HangSpawn("far tug", Tug, new Vector3(place.x, (float)ModSea.Level + 0.5f, place.z), b => _hangFar = b);
            // What the mod does to a thing it keeps.
            if (_hangFar?.Owner) _hangFar.Owner.SetAllowedSceneChanged(false);
        }

        // The farthest deep water in the loaded part: made 3 m over the sea, so one that is pinned at once stays in the air.
        private IEnumerator HangLone(Vector3 player, List<Vector3> taken)
        {
            Vector3 best = default;
            float away = 0f;
            for (int a = 0; a < 360; a += 10)
                for (float r = 100f; r < 400f && PartLoaded(player + Quaternion.Euler(0, a, 0) * Vector3.forward * (r + 10f)); r += 10f)
                {
                    var at = player + Quaternion.Euler(0, a, 0) * Vector3.forward * r;
                    if (r <= away || ModSea.Depth(at.x, at.z) < 20 || taken.Any(s => HangFlat(s, at) < 30f) || !HangOpenSky(at)) continue;
                    away = r;
                    best = new Vector3(at.x, (float)ModSea.Level + 3f, at.z);
                }
            if (away == 0f) yield break;
            // The tug at the edge stays clear of it.
            taken.Add(best);
            yield return HangSpawn("lone motorboat", MotorBoat, best, b => _hangLone = b);
            if (_hangLone != null)
                Info($"DATA hang lone motorboat made {away:F0} m from the player, {best.y - ModSea.Level:F0} m over the sea, "
                     + $"pinned {Pinned(_hangLone.Made)}");
        }

        // Nothing over the place, down to the flat sea: a tornado leaves an empty vehicle under a roof.
        private static bool HangOpenSky(Vector3 at)
        {
            float top = (float)ModSea.Level + 300f;
            foreach (var (dx, dz) in new[] { (0f, 0f), (6f, 0f), (-6f, 0f), (0f, 6f), (0f, -6f) })
                if (Physics.Raycast(new Vector3(at.x + dx, top, at.z + dz), Vector3.down, top - 7f, Disasters.Ground.Solid,
                                    QueryTriggerInteraction.Ignore)) return false;
            return true;
        }

        // What the mod's one ray up would take for a boat's roof; null for none.
        private static string HangRoofed(Rigidbody body)
        {
            foreach (var hit in Physics.RaycastAll(body.worldCenterOfMass, Vector3.up, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                                       .OrderBy(h => h.distance))
            {
                var c = hit.collider;
                if (c && !c.attachedRigidbody && !c.GetComponent<TerrainCollider>() && !c.transform.IsChildOf(body.transform)) return c.name;
            }
            return null;
        }

        private IEnumerator HangSpawn(string name, string address, Vector3 at, Action<HangBoat> made)
        {
            var list = new List<Tracked>();
            yield return Spawn(address, at, list, "hang " + name, asSceneObject: false);
            if (list.Count == 0) yield break;
            var go = list[0].Original;
            made(new HangBoat { Name = name, Made = go, Owner = go.GetComponent<WorldDynamicObject>(), Body = go.GetComponentInChildren<Rigidbody>() });
        }

        /// <summary>H1, and H2 when there is a far tug: the sea falls slowly and, over the far tug, a super passes outside the
        /// loaded part. <paramref name="byHand"/> false leaves the sea to the flood's own fall.</summary>
        private IEnumerator HangFall(string row, bool byHand, Action also = null)
        {
            // Time to be seen afloat: the game pins what lies still for 3 s.
            yield return HangWatch(row + " afloat", 6, _ => also?.Invoke());
            // Kept: the watch of the fall starts its figures over.
            double loneAfloat = _hangLone?.Longest ?? 0;
            Info($"DATA hang {row} watched by the mod: {string.Join(", ", HangAll().Where(b => b != _hangFar).Select(b => $"{b.Name} {Wet.Hanging.Watched(b.Owner)}"))}");
            var far = _hangFar;
            TornadoPlan plan = null;
            var player = Character().GetPlayerPosition();
            if (far != null)
            {
                _aimKind = TornadoKind.Super;
                var spot = player + _hangOut * (_hangEdge + 30f);
                for (uint seed = 1; seed <= 20 && plan == null; seed++) plan = PlanOn(spot, 200, 8, seed);
                _aimKind = TornadoKind.Normal;
                if (plan != null) Engine.Start(plan, _lead);
            }
            bool lifted = false, over = false;
            var track = new List<string>();
            double from = ModSea.Level, next = 0;
            yield return HangWatch(row, 40, t =>
            {
                also?.Invoke();
                if (byHand) Wet.HighWater.Level(from - HangSpeed * t);
                if (far == null || !far.Body) return;
                var at = far.Body.position;
                if (ObjectCatch.Holding(far.Owner.GetInstanceID()))
                {
                    lifted = true;
                    over |= !PartLoaded(at);
                }
                if (t < next) return;
                next += 4;
                track.Add($"({at.x:F0}, {at.y:F0}, {at.z:F0}){(PartLoaded(at) ? "" : " unloaded")}");
            });
            if (row.StartsWith("off", StringComparison.Ordinal)) yield break;
            var lone = _hangLone;
            if (lone == null) Skip($"hang {row} a lone motorboat", "no loaded deep water 100 m from the player");
            else
                Check($"hang {row} a motorboat made with no player near, in a loaded part, is watched and never hangs over 5 s",
                      Wet.Hanging.Watched(lone.Owner) && !lone.Gone && loneAfloat <= 5 && lone.Longest <= 5,
                      $"watched {Wet.Hanging.Watched(lone.Owner)}, {loneAfloat:F1} s before the fall; {HangTold(new[] { lone })}");
            Check($"hang {row} no boat hangs over 5 s as the sea falls", _hangBoats.Count == 4 && _hangBoats.All(b => b.Longest <= 5), HangTold(_hangBoats));
            if (far == null || plan == null) { Skip("hang H2", far == null ? "no deep water inside the loaded edge" : "no path over the spot"); yield break; }
            var path = plan.Path.At(plan.Path.ArrivalAge);
            string told = $"lifted {lifted}, over the edge {over}, meets ({path.X:F0}, {path.Z:F0}), tug {string.Join(" ", track)}; {HangTold(new[] { far })}";
            if (!lifted || !over) { Skip("hang H2", "the tug wasn't carried over the edge: " + told); yield break; }
            bool loaded = PartLoaded(far.Body.position);
            double height = HangOver(far, loaded);
            Check("hang H2 carried outside the loaded part it never hangs over 5 s, and ends on the water or within 4 m of it",
                  far.Longest <= 5 && height <= 4, $"{height:F1} m over at the end, {told}");
        }

        /// <summary>H3: "Stop all" as the menu does it.</summary>
        private IEnumerator HangStop()
        {
            Engine.StopAll();
            yield return HangWatch("H3", 35);
            // 5 s stuck before a boat nobody sees is put back, and the looks come a second apart.
            Check("hang H3 after Stop all nothing hangs over 8 s", HangAll().All(b => b.Longest <= 8), HangTold(HangAll()));
            yield return HangUnseen();
        }

        // H6: a tug held 40 m up by something no letting go undoes, with the player away and looking the other way. A made
        // one has no home: it is set down on what is below.
        private IEnumerator HangUnseen()
        {
            var tug = _hangBoats.FirstOrDefault(b => b.Name == "tug" && b.Body);
            if (tug == null) { Skip("hang H6", "no tug"); yield break; }
            var eye = Character().GetPlayerPosition() + Vector3.up * 3f;
            var away = eye - tug.Body.position;
            away.y = 0f;
            yield return Pin(eye, eye + away.normalized * 20f);
            var body = tug.Body;
            body.isKinematic = true;
            tug.Made.transform.position += Vector3.up * 40f;
            var high = tug.Made.transform.position;
            yield return HangWatch("H6", 14);
            float off = body ? HangFlat(body.position, high) : -1f;
            Check("hang H6 a tug nobody sees that stays up is put down on what is below after 5 s",
                  body && tug.Longest >= 5 && tug.Longest <= 9 && tug.Over <= 1.5 && tug.Made.transform.up.y > 0.9f,
                  $"{HangFlat(eye, high):F0} m from the player, {off:F1} m aside of where it hung; {HangTold(new[] { tug })}");
            if (body) body.isKinematic = false;
            Unpin();
        }

        /// <summary>H4, H5 and the end, with the sea flat.</summary>
        private IEnumerator HangAfter()
        {
            var far = _hangFar;
            if (far != null && far.Body)
            {
                var near = far.Body.position - _hangOut * 50f;
                var character = Character();
                near.y = (float)Math.Max(Floor(near).y, ModSea.Level) + 1.5f;
                character.SetPlayerPositionAndRotation(near, character.GetPlayerRotation(), true);
                yield return HangWatch("H4", 12);
                Check("hang H4 with the player near the far tug hangs no longer than 5 s", far.Longest <= 5, HangTold(new[] { far }));
            }
            else Skip("hang H4", "no far tug");

            // The tug's rows leave the player far from the others, and the game deletes empty boats in a part that isn't loaded.
            F5Stand(HangRoof + Vector3.up * 0.5f);
            yield return Wait(4f);

            var order = new[] { "motorboat", "small fishing boat", "tug", "sea plane" };
            var boats = order.Select(n => _hangBoats.FirstOrDefault(b => b.Name == n)).Where(b => b != null).ToList();
            var two = boats.Where(b => b.Body && HangRoofed(b.Body) == null).Take(2).ToList();
            if (two.Count < 2)
                Skip("hang H5", "fewer than two boats under open sky: "
                                + string.Join(", ", boats.Select(b => $"{b.Name} {(b.Body ? "under " + (HangRoofed(b.Body) ?? "nothing") : "gone")}")));
            else
            {
                var from = two.Select(b => b.Body.position).ToList();
                var spot = (from[0] + from[1]) / 2f;
                TornadoPlan plan = null;
                _aimKind = TornadoKind.Super;
                for (uint seed = 1; seed <= 20 && plan == null; seed++) plan = PlanOn(spot, 200, 8, seed);
                _aimKind = TornadoKind.Normal;
                Info("DATA hang H5 boats " + string.Join("; ", two.Select(b =>
                    $"{b.Name} at {b.Body.position:F0}, {Vector3.Distance(b.Body.position, spot):F0} m from the spot, roof {HangRoofed(b.Body) ?? "none"}")));
                if (plan != null) Engine.Start(plan, _lead);
                var taken = new bool[2];
                var moved = new float[2];
                Action<double> look = t =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        if (!two[i].Body) continue;
                        taken[i] |= ObjectCatch.Holding(two[i].Owner.GetInstanceID());
                        moved[i] = Mathf.Max(moved[i], Vector3.Distance(two[i].Body.position, from[i]));
                    }
                };
                yield return HangWatch("H5", 35, look);
                double longest = two.Max(b => b.Longest);
                Engine.StopAll();
                yield return HangWatch("H5 after", 10, look);
                Check("hang H5 a tornado takes two of the boats, moves them over 5 m and both come down",
                      taken.All(x => x) && moved.All(m => m > 5f) && longest <= 5 && two.All(b => b.Longest <= 5),
                      $"taken {string.Join(" ", taken)}, moved {moved[0]:F0} and {moved[1]:F0} m, {HangTold(two)}; "
                      + $"roofs {string.Join(", ", two.Select(b => $"{b.Name} {(b.Body ? HangRoofed(b.Body) ?? "none" : "gone")}"))}; "
                      + $"refused: {string.Join(", ", Candidates.Refused.Select(p => $"{p.Key} {p.Value}"))}");
            }

            yield return HangWatch("end", 5);
            // Gone over an unloaded part is the game's deleting; gone in a loaded one is a fault.
            var bad = HangAll().Where(b => b.Gone ? b.GoneLoaded : !b.Body || b.Over > 1.5 || b.Body.isKinematic).ToList();
            Check("hang end every boat within 1.5 m of water or ground, none kinematic, nothing kept unpinned",
                  bad.Count == 0 && Wet.Hanging.FallingCount == 0,
                  $"{Wet.Hanging.FallingCount} kept; {HangTold(bad.Count == 0 ? HangAll() : bad)}");
        }

        private List<HangBoat> HangAll() => _hangBoats.Concat(new[] { _hangLone, _hangFar }.Where(b => b != null)).ToList();

        private static string HangTold(IEnumerable<HangBoat> boats) => string.Join("; ", boats.Select(b =>
            $"{b.Name}: hung {b.Longest:F1} s at most{(b.Longest > 0 ? $" ({b.At:F1} m up, {b.Pins})" : "")}, "
            + (b.Gone ? $"gone{(b.GoneLoaded ? " in a loaded part" : "")}, last {b.Over:F1} m over" : $"{b.Over:F1} m over now")));

        // Every physics step for every boat: the longest unbroken time over nothing and nearly still.
        private IEnumerator HangWatch(string row, double seconds, Action<double> each = null)
        {
            foreach (var boat in HangAll()) boat.Spell = boat.Longest = boat.At = 0;
            for (double t = 0; t < seconds; )
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
                each?.Invoke(t);
                foreach (var boat in HangAll())
                {
                    if (!boat.Body)
                    {
                        if (!boat.Gone) boat.GoneLoaded = PartLoaded(boat.Last);
                        boat.Gone = true;
                        continue;
                    }
                    boat.Last = boat.Body.position;
                    bool loaded = PartLoaded(boat.Body.position);
                    boat.Over = HangOver(boat, loaded);
                    boat.Spell = boat.Over > (loaded ? 3 : 7) && boat.Body.velocity.magnitude < 0.3f ? boat.Spell + Time.fixedDeltaTime : 0;
                    if (boat.Spell <= boat.Longest) continue;
                    boat.Longest = boat.Spell;
                    boat.At = boat.Over;
                    var joints = boat.Made.GetComponentsInChildren<FixedJoint>().Select(j => j.name);
                    boat.Pins = "pins: " + string.Join("+", joints.Concat(boat.Body.isKinematic ? new[] { "kinematic" } : new string[0]))
                                + (loaded ? "" : ", unloaded");
                }
            }
            Info($"DATA hang {row}, level {ModSea.Level:F1}: {HangTold(HangAll())}");
        }

        private static float HangFlat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        // The boat's lowest point over the highest thing under it, told on our own and not by the mod's code.
        private static double HangOver(HangBoat boat, bool loaded)
        {
            var parts = boat.Made.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToList();
            if (parts.Count == 0) return 0;
            var box = parts[0].bounds;
            foreach (var part in parts) box.Encapsulate(part.bounds);
            float bottom = box.min.y, x = box.center.x, z = box.center.z;
            double support = ModSea.Depth(x, z) > 0.1 ? ModSea.Level : bottom - 60;
            if (Disasters.Ground.Lake(x, z)) support = Math.Max(support, Disasters.Ground.Level(x, z));
            if (!loaded)
            {
                ModSea.House(x, z, out double share, out double top);
                support = Math.Max(support, Math.Max(Island.Height(x, z), ModSea.Bed(x, z) + ModSea.Paving(x, z)));
                return bottom - (share > 0 ? Math.Max(support, top) : support);
            }
            foreach (var (dx, dz) in new[] { (0f, 0f), (1f, 1f), (1f, -1f), (-1f, 1f), (-1f, -1f) })
            {
                var from = new Vector3(x + dx * 0.7f * box.extents.x, bottom + 1f, z + dz * 0.7f * box.extents.z);
                foreach (var hit in Physics.RaycastAll(from, Vector3.down, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (!hit.collider.transform.IsChildOf(boat.Made.transform)) support = Math.Max(support, hit.point.y);
            }
            foreach (var other in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
            {
                if (!other || other.gameObject == boat.Made) continue;
                var at = other.transform.position;
                if (Mathf.Abs(at.x - x) <= 4f && Mathf.Abs(at.z - z) <= 4f && at.y <= bottom && bottom - at.y <= 5f)
                    support = Math.Max(support, at.y + 1);
            }
            return bottom - support;
        }
    }
}
