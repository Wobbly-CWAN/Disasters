using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>The plant's workers with mops (plan-goo-trucks 3.5): copies of one of the plant's own, for looking at only,
    /// never network things. The host's.</summary>
    internal static class GooCrew
    {
        internal enum State { Rest, Walk, Work }

        private enum Way { Going, Arrived, Stuck }

        /// <summary>A piece of the cover a crew works on (plan-goo-16 3.5).</summary>
        internal sealed class Patch
        {
            internal Vector3 At;
            internal float R;
            internal bool Clean;
            /// <summary>The quarters left when a puff was last made.</summary>
            internal int Quarters = 4;
        }

        internal sealed class Worker
        {
            internal GameObject Object;
            internal GooTrucks.Made Truck;
            internal int Index;
            internal Vector3 Post, Facing;
            internal State State;
            internal Puddle Target;
            internal bool Hidden;
            internal float NextThink, NextRay, NextRound, GroundY;
            internal float BlockedSince = -1f;
            internal bool Blocked;
            /// <summary>Where it stands round its puddle, and where it is going to, in degrees.</summary>
            internal float Bearing, BearingTo;
            /// <summary>The side of its puddle it walks to, in degrees.</summary>
            internal float Approach;
            internal int Rounds;
            internal readonly List<(Puddle Puddle, float Until)> Barred = new List<(Puddle, float)>();
            /// <summary>The site it belongs to, null for a truck's crew.</summary>
            internal GooSites.Camp Site;
            /// <summary>Where it stands by its site's nozzle, when that was last looked for, whether there is such a place,
            /// and when it may walk there again after it couldn't.</summary>
            internal Vector3 By;
            internal float NextBy, NextTry;
            internal bool HasBy;
            /// <summary>Round what was in its way there: 0 no, 1 walking aside, 2 on to the place again; aside to where.</summary>
            internal byte Detour;
            internal Vector3 Aside;
            /// <summary>What last stood in its way; null: no ground to step on.</summary>
            internal Collider BlockedBy;
            internal Patch Patch;
            internal float NextWipe, NextSound;
            internal int Stroke;
            /// <summary>Since when it has not moved or worked, where it was at the last look, and when the next is.</summary>
            internal float StillSince, StillCheck;
            internal Vector3 StillAt;
            /// <summary>Walking off to where it may leave, and arrived there.</summary>
            internal bool Leaving, Left;
            /// <summary>0 all of it; 1 and 2 a stand-in far off (fix-5 B2): no colliders, no animation out of sight, fewer
            /// steps.</summary>
            internal byte Lod;
            internal Collider[] Solid;
            internal Animator[] Anim;
            internal AnimatorCullingMode[] Culling;
            /// <summary>Seconds not yet acted, and since when it grows in; 0: it doesn't.</summary>
            internal float Owed, GrowFrom;
            internal readonly List<(Patch Patch, float Until)> BarredPatches = new List<(Patch, float)>();
            /// <summary>Near a driver: no colliders, so that a car never stops on it (fix-10).</summary>
            internal bool Ghost;
            /// <summary>Hit: its flight, since when (0: not hit), and since when it lies.</summary>
            internal Vector3 Fling;
            internal float FlungAt, LandedAt, Tilt, NoGroundSince;
            internal bool Landed;
            internal Quaternion Upright;
            internal Vector3 TiltAxis;
            /// <summary>Out of a car's way: until when (0: not), which way, and whether the other side is being tried.</summary>
            internal float DodgeUntil;
            internal Vector3 DodgeWay;
            internal bool Swapped;
        }

        internal static readonly List<Worker> Workers = new List<Worker>();
        private static readonly Vector3 Zone = new Vector3(-750f, 71f, -220f), Plant = new Vector3(-736f, 71f, -218f);
        /// <summary>How far round its first patch, or its truck, a crew takes goo and cover.</summary>
        internal const float SiteReach = 14f;
        private static readonly Collider[] Found = new Collider[8];
        private static GameObject _holder, _template;
        private static int _tries;
        private static float _nextLearn, _nextStaff, _nextHide, _nextDismiss;
        private static bool _broken;
        private static readonly List<(Vector3 At, float R)> Pieces = new List<(Vector3, float)>();

        internal static int Count => Workers.Count;
        internal static int Spares => Pool.Count;

        // Copies made beforehand, inactive under the holder, and all the workers' roots.
        private static readonly List<GameObject> Pool = new List<GameObject>();
        private static readonly HashSet<int> Roots = new HashSet<int>();
        private const int PoolMost = 70;
        private static float _nextPool;
        /// <summary>What <see cref="Frame"/> took, for the log.</summary>
        internal static double MsSum, MsWorst, TakeWorst;
        internal static int Frames;
        /// <summary>Workers a car has hit.</summary>
        internal static int Flung;
        /// <summary>No worker steps aside. For the self-test.</summary>
        internal static bool NoDodge;

        internal static string Cost() =>
            FormattableString.Invariant($"crew frames {Frames}, mean {(Frames == 0 ? 0 : MsSum / Frames):F3} ms, worst {MsWorst:F2} ms, ") +
            FormattableString.Invariant($"{Pool.Count} copies spare, the slowest taken in {TakeWorst:F2} ms");

        /// <summary>For the log.</summary>
        internal static string Counts()
        {
            int working = 0, walking = 0, resting = 0, hidden = 0;
            foreach (var w in Workers)
                if (w.Hidden) hidden++;
                else if (w.State == State.Work) working++;
                else if (w.State == State.Walk) walking++;
                else resting++;
            return $"{working} working, {walking} walking, {resting} resting, {hidden} hidden";
        }
        internal static GameObject Template => _template;
        /// <summary>What the worker's name has in it. The self-test sets it, to find none.</summary>
        internal static string SourceName = "Mopping";

        /// <summary>The copy's own tries are used up.</summary>
        internal static bool Spent => _tries >= 5;

        internal static void TryAgain()
        {
            _tries = 0;
            _nextLearn = 0f;
        }

        /// <summary>The template is there with everything it is drawn and moved with.</summary>
        internal static bool Whole()
        {
            if (!_template) return false;
            foreach (var r in _template.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (!r.sharedMesh || !r.sharedMaterial) return false;
            foreach (var f in _template.GetComponentsInChildren<MeshFilter>(true))
                if (!f.sharedMesh) return false;
            foreach (var a in _template.GetComponentsInChildren<Animator>(true))
                if (!a.runtimeAnimatorController) return false;
            return true;
        }

        /// <summary>The template and its copies go, to be copied again.</summary>
        internal static void Unlearn()
        {
            DropAll();
            if (_template) Object.Destroy(_template);
            _template = null;
            TryAgain();
        }

        private static void Break(Exception e)
        {
            _broken = true;
            Plugin.Write.LogWarning("the goo leak goes on without the plant's workers: " + e);
            try { DropAll(); }
            catch (Exception) { }
        }

        /// <summary>A leak begins: look for the template and staff at once.</summary>
        internal static void Wake()
        {
            _nextLearn = _nextStaff = 0f;
            if (!_template) _tries = 0;
            GooFetch.Wake();
        }

        internal static void Frame()
        {
            GooDrivers.Tick();
            // Also when the crews are broken: a held chunk is given back. It breaks nothing of theirs.
            try { GooFetch.Step(Time.time); }
            catch (Exception e) { GooFetch.Broke(e); }
            if (_broken) return;
            try
            {
                long began = Stopwatch.GetTimestamp();
                float now = Time.time;
                Fill(now);
                if (now >= _nextLearn) Learn(now);
                if (now >= _nextStaff)
                {
                    _nextStaff = now + 1f;
                    if (GooEvent.Live && _template)
                        for (int i = 0; i < GooTrucks.Trucks.Count; i++)
                        {
                            var truck = GooTrucks.Trucks[i];
                            // A site's first crew is made by the sites; after that it is filled up here like the others.
                            if (truck.Site != null && (truck.Site.Finished || truck.Site.Packing || !GooSites.Stands(truck.Site))) continue;
                            // One worker at a time.
                            if (!Staff(truck)) continue;
                            _nextStaff = now + 0.25f;
                            break;
                        }
                }
                if (now >= _nextHide)
                {
                    _nextHide = now + 0.5f;
                    Hide();
                }
                float seconds = Time.deltaTime;
                for (int i = Workers.Count - 1; i >= 0; i--)
                {
                    var w = Workers[i];
                    if (!w.Object) Workers.RemoveAt(i);
                    else if (!w.Hidden)
                    {
                        if (w.GrowFrom > 0f) Grow(w, now);
                        Soften(w);
                        if (w.FlungAt > 0f || Hit(w, now))
                        {
                            Fly(w, now, Mathf.Min(seconds, 0.1f));
                            w.Owed = 0f;
                            if (w.Left) Gone(i);
                            continue;
                        }
                        if (Aside(w, now, seconds))
                        {
                            w.Owed = 0f;
                            Watch(w, now);
                            continue;
                        }
                        // Far off: every fourth frame, or twice a second, with the seconds gone by.
                        w.Owed += seconds;
                        if (w.Lod == 1 && (Time.frameCount + i) % 4 != 0 || w.Lod == 2 && w.Owed < 0.5f) continue;
                        Act(w, now, w.Owed);
                        w.Owed = 0f;
                        if (w.Left) Gone(i);
                        else Watch(w, now);
                    }
                }
                if (Workers.Count == 0) return;
                double ms = (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
                Frames++;
                MsSum += ms;
                MsWorst = Math.Max(MsWorst, ms);
            }
            catch (Exception e) { Break(e); }
        }

        // ------------------------------------------------------------------ the template

        private static void Learn(float now)
        {
            bool live = GooEvent.Live;
            _nextLearn = now + (GooFetch.Held ? 0.25f : live ? 2f : 10f);
            if (_template || !TruckRules.Crew || _tries >= 5 || GooTrucks.Off) return;
            if (!live)
            {
                if (!Settings.ActiveHere || ModWorld.Kind != WorldKind.Island) return;
                bool near = false;
                var players = Net.LocalPlayers;
                for (int i = 0; i < players.Count; i++)
                    near |= players[i].Position.HasValue && Vector3.Distance(players[i].Position.Value, Plant) <= 250f;
                if (!near) return;
            }
            if (!GooFetch.SceneThere()) return;
            try { Copy(); }
            catch (Exception e)
            {
                _tries++;
                Plugin.Write.LogWarning("no goo worker can be copied: " + e);
            }
        }

        private static void Copy()
        {
            long began = Stopwatch.GetTimestamp();
            Transform best = null;
            float least = float.MaxValue;
            foreach (var animator in Object.FindObjectsOfType<Animator>())
            {
                var at = animator.transform.position;
                if ((at - Zone).magnitude > 90f) continue;
                Transform top = null;
                for (var t = animator.transform; t; t = t.parent)
                    if (t.name.Contains("NPC")) top = t;
                if (!top || !top.name.Contains(SourceName)) continue;
                float away = (at - GooFetch.Source).sqrMagnitude;
                if (away >= least) continue;
                least = away;
                best = top;
            }
            if (!best)
            {
                _tries++;
                Plugin.Write.LogInfo("no mopping worker at the plant to copy");
                return;
            }
            int shown = 0;
            foreach (var r in best.GetComponentsInChildren<Renderer>())
                if (r.enabled) shown++;
            // The suit isn't loaded yet.
            if (shown < 5) return;

            if (!_holder) _holder = new GameObject("Disasters goo crew");
            _holder.SetActive(false);
            var copy = Object.Instantiate(best.gameObject, _holder.transform);
            try
            {
                copy.name = "Disasters goo worker";
                Strip(copy);
            }
            catch (Exception)
            {
                Object.Destroy(copy);
                throw;
            }
            _template = copy;
            _nextStaff = 0f;
            int skinned = copy.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length;
            Plugin.Write.LogInfo($"goo workers are copies of '{best.name}', {shown} renderers; a copy has " +
                                 $"{copy.GetComponentsInChildren<Collider>(true).Length} colliders, {copy.GetComponentsInChildren<Rigidbody>(true).Length} rigidbodies, " +
                                 $"{copy.GetComponentsInChildren<Animator>(true).Length} animators, {skinned} skinned and " +
                                 $"{copy.GetComponentsInChildren<Renderer>(true).Length - skinned} other renderers, " +
                                 FormattableString.Invariant($"in {(Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency:F1} ms"));
        }

        // No networked part and no trigger is left; twice, as some parts need others.
        private static void Strip(GameObject copy)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var all = copy.GetComponentsInChildren<Component>(true);
                for (int i = all.Length - 1; i >= 0; i--)
                    if (all[i] && Networked(all[i])) Object.DestroyImmediate(all[i]);
                var colliders = copy.GetComponentsInChildren<Collider>(true);
                for (int i = colliders.Length - 1; i >= 0; i--)
                    if (colliders[i] && (colliders[i].isTrigger || TruckRules.CrewSolid != 1)) Object.DestroyImmediate(colliders[i]);
            }
            foreach (var body in copy.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
            foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) animator.applyRootMotion = false;
        }

        private static bool Networked(Component c)
        {
#if NET6_0_OR_GREATER
            for (var type = c.GetIl2CppType(); type != null; type = type.BaseType)
#else
            for (var type = c.GetType(); type != null; type = type.BaseType)
#endif
                if (type.Name == "HawkNetworkBehaviour" || type.Name == "HawkNetworkSubBehaviour") return true;
            return false;
        }

        // ------------------------------------------------------------------ staffing

        /// <summary>Whether an engine at this spot could be given its crew now (<see cref="TruckRules.MayMakeEngine"/>).
        /// <paramref name="many"/> of a site's are counted by the sites' own limits.</summary>
        internal static bool CanCrew(Vector3 spot, Quaternion turn, int many, bool site)
        {
            if (!TruckRules.Crew || _broken || GooFetch.Failed) return true;
            int have = 0, places = 0;
            if (!site)
                for (int i = 0; i < Workers.Count; i++)
                    if (Counts(Workers[i], false)) have++;
            if (_template)
                for (int i = 0; i < many; i++)
                {
                    var (side, along) = TruckRules.Post(i, many);
                    var out_ = turn * Vector3.right * (float)side;
                    var at = spot + turn * Vector3.forward * (float)along;
                    if (Stand(at + out_, false, out _) || Stand(at - out_, false, out _)) places++;
                }
            return TruckRules.MayMakeEngine(true, _template, false, have, site ? int.MaxValue - many : (int)TruckRules.CrewCap, many, places);
        }

        // Against its limit. A player's engine is out of the count, so it leaves no other engine short.
        private static bool Counts(Worker w, bool site) => (w.Site != null) == site && (site || w.Truck == null || !w.Truck.Theirs);

        /// <summary>The truck gets one of the workers it lacks. True: one was made.</summary>
        /// <param name="withTruck">The truck has just appeared by the appearing rule: its crew is there with it.</param>
        internal static bool Staff(GooTrucks.Made truck, bool withTruck = false)
        {
            if (_broken || !_template || !TruckRules.Crew || !truck.Object || truck.NoCrew) return false;
            if (withTruck) truck.WithUntil = Time.time + 3f;
            withTruck = Time.time < truck.WithUntil;
            bool made = false;
            try
            {
                var site = truck.Site;
                int wanted = site != null ? truck.CrewWanted : (int)TruckRules.CrewEach, cap = site != null ? SiteRules.SiteWorkers : (int)TruckRules.CrewCap;
                int have = 0, failed = 0, others = 0, waiting = 0;
                for (int i = 0; i < Workers.Count; i++)
                    if (Counts(Workers[i], site != null)) others++;
                for (int i = 0; i < wanted; i++)
                    if (Has(truck, i)) have++;
                    else if (others >= cap) continue;
                    else if (Make(truck, i, wanted, withTruck, out bool refused))
                    {
                        have++;
                        others++;
                        made = true;
                        break;
                    }
                    else if (refused) waiting++;
                    else failed++;
                if (have == truck.CrewSaid || have == 0 && failed == 0 && waiting > 0) return made;
                truck.CrewSaid = have;
                Plugin.Write.LogInfo($"goo crew: {have} worker{(have == 1 ? "" : "s")} at the {(site != null ? "site's " : "")}truck at {truck.Post}" +
                                     (failed > 0 ? $"; {failed} not placed: goo or no ground at all six posts" : ""));
            }
            catch (Exception e) { Break(e); }
            return made;
        }

        /// <summary>The truck goes: its workers with it.</summary>
        internal static void Leave(GooTrucks.Made truck)
        {
            for (int i = Workers.Count - 1; i >= 0; i--)
                if (Workers[i].Truck == truck) Drop(i);
        }

        /// <summary>The site goes: its workers with it.</summary>
        internal static void Leave(GooSites.Camp site)
        {
            for (int i = Workers.Count - 1; i >= 0; i--)
                if (Workers[i].Site == site) Drop(i);
        }

        /// <summary>The engine is taken: its workers stay as they are.</summary>
        internal static void Detach(GooTrucks.Made truck)
        {
            for (int i = 0; i < Workers.Count; i++)
                if (Workers[i].Truck == truck) Workers[i].Truck = null;
        }

        // One that walked off and may leave there.
        private static void Gone(int i)
        {
            var site = Workers[i].Site;
            if (site != null) site.Workers--;
            Drop(i);
        }

        private static void Watch(Worker w, float now)
        {
            if (now < w.StillCheck) return;
            w.StillCheck = now + 1f;
            var at = w.Object.transform.position;
            if ((at - w.StillAt).sqrMagnitude > 0.09f || w.State == State.Work) w.StillSince = now;
            w.StillAt = at;
        }

        /// <summary>A new place to stand, if there is ground out of the goo there.</summary>
        internal static void Post(Worker w, Vector3 over, Vector3 facing)
        {
            if (!Stand(over, true, out var post) && !Stand(over, false, out post)) return;
            w.Post = post;
            facing.y = 0f;
            if (facing.sqrMagnitude > 0.01f) w.Facing = facing.normalized;
            w.Target = null;
            w.Patch = null;
            w.State = State.Rest;
            w.NextThink = 0f;
        }

        /// <summary>Goo of any kind within so far of a place: the one place that is asked (fix-5 B1). The cover's pieces,
        /// <paramref name="most"/> at most, within <paramref name="dy"/> up or down, and whether a puddle lies there too.
        /// Returns how many pieces; -1: the cover there is not looked at.</summary>
        internal static int GooAround(Vector3 at, float within, float dy, int most, List<(Vector3 At, float R)> cover, out bool puddle)
        {
            puddle = false;
            var puddles = Puddles.List;
            for (int i = 0; i < puddles.Count && !puddle; i++)
                puddle = Puddles.Loaded(puddles[i]) && puddles[i].Place.Normal.y > 0.7f && Vector3.Distance(puddles[i].Place.Point, at) <= within;
            return GooPool.CoverPatches(at, within, cover, 0.7f, true, dy, most);
        }

        private static readonly List<(Vector3 At, float R)> There = new List<(Vector3, float)>();

        /// <summary>For the self-test: workers in view within 60 m that have stood still this long with goo this near.</summary>
        internal static int IdleInView(float seconds, float gooWithin)
        {
            int n = 0;
            float now = Time.time;
            foreach (var w in Workers)
            {
                if (!w.Object || w.Hidden || Holds(w) || w.State == State.Work || now - w.StillSince < seconds) continue;
                var at = w.Object.transform.position;
                if (GooSites.InPicture(at, 60f) && (GooAround(at, gooWithin, 1f, 1, There, out bool puddle) > 0 || puddle)) n++;
            }
            return n;
        }

        private static void Drop(int i)
        {
            Release(Workers[i]);
            Workers.RemoveAt(i);
        }

        // Back to the spares as it was made.
        private static void Release(Worker w)
        {
            var thing = w.Object;
            if (!thing) return;
            Roots.Remove(thing.transform.GetInstanceID());
            if (!_holder || Pool.Count >= PoolMost)
            {
                Object.Destroy(thing);
                return;
            }
            w.Ghost = w.Landed = w.Swapped = false;
            w.DodgeUntil = 0f;
            w.DodgeWay = Vector3.zero;
            w.FlungAt = w.LandedAt = w.Tilt = w.NoGroundSince = 0f;
            w.Fling = Vector3.zero;
            Level(w, 0);
            Solidity(w);
            thing.transform.localScale = _template ? _template.transform.localScale : Vector3.one;
            thing.SetActive(false);
            thing.transform.SetParent(_holder.transform, false);
            Pool.Add(thing);
        }

        // From the moment there is a template and a leak: one spare every quarter second.
        private static void Fill(float now)
        {
            if (!GooEvent.Live && Pool.Count > 0)
            {
                foreach (var spare in Pool)
                    if (spare) Object.Destroy(spare);
                Pool.Clear();
            }
            if (now < _nextPool || !GooEvent.Live || !_template || !TruckRules.Crew || Pool.Count + Workers.Count >= PoolMost) return;
            _nextPool = now + 0.25f;
            var copy = Object.Instantiate(_template, _holder.transform);
            copy.name = "Disasters goo worker";
            Pool.Add(copy);
        }

        private static GameObject Take(Vector3 post, Quaternion turn)
        {
            long began = Stopwatch.GetTimestamp();
            GameObject copy = null;
            while (!copy && Pool.Count > 0)
            {
                copy = Pool[Pool.Count - 1];
                Pool.RemoveAt(Pool.Count - 1);
            }
            if (copy)
            {
                copy.transform.SetParent(null, false);
                copy.transform.SetPositionAndRotation(post, turn);
                copy.SetActive(true);
                TakeWorst = Math.Max(TakeWorst, (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency);
                return copy;
            }
            copy = Object.Instantiate(_template, post, turn);
            copy.name = "Disasters goo worker";
            copy.SetActive(true);
            return copy;
        }

        private static void Grow(Worker w, float now)
        {
            float share = Mathf.Clamp01((now - w.GrowFrom) / 0.6f);
            w.Object.transform.localScale = _template.transform.localScale * Mathf.Lerp(0.3f, 1f, share);
            if (share >= 1f) w.GrowFrom = 0f;
        }

        private static void Level(Worker w, byte lod)
        {
            if ((w.Lod == 0) == (lod == 0))
            {
                w.Lod = lod;
                return;
            }
            w.Lod = lod;
            Solidity(w);
            for (int i = 0; i < w.Anim.Length; i++)
                if (w.Anim[i]) w.Anim[i].cullingMode = lod == 0 ? w.Culling[i] : AnimatorCullingMode.CullCompletely;
        }

        private static void Solidity(Worker w)
        {
            bool solid = w.Lod == 0 && !w.Ghost && w.FlungAt == 0f;
            for (int i = 0; i < w.Solid.Length; i++)
                if (w.Solid[i]) w.Solid[i].enabled = solid;
        }

        // ------------------------------------------------------------------ cars (fix-10)

        // Also at a standstill: a driver must be able to pull away from one who stands against the bumper.
        private static void Soften(Worker w)
        {
            bool ghost = false;
            var cars = GooDrivers.Cars;
            if (cars.Count > 0)
            {
                var at = w.Object.transform.position;
                for (int i = 0; i < cars.Count && !ghost; i++) ghost = DriveRules.Ghost(Vector3.Distance(at, cars[i].At), cars[i].Pace);
            }
            if (ghost == w.Ghost) return;
            w.Ghost = ghost;
            Solidity(w);
        }

        // Out of a coming car's way, instead of whatever else it was doing. True while at it.
        private static bool Aside(Worker w, float now, float seconds)
        {
            var body = w.Object.transform;
            var cars = GooDrivers.Cars;
            if (!NoDodge)
                for (int i = 0; i < cars.Count; i++)
                {
                    var car = cars[i];
                    var from = body.position - car.At;
                    int side = DriveRules.Dodge(from.x, from.z, car.Way.x, car.Way.z, car.Pace);
                    if (side == 0) continue;
                    if (!w.Swapped) w.DodgeWay = new Vector3(car.Way.z, 0f, -car.Way.x) * side;
                    if (w.DodgeUntil == 0f) Set(w, State.Walk);
                    w.DodgeUntil = now + 0.5f;
                }
            if (w.DodgeUntil == 0f) return false;
            if (now >= w.DodgeUntil)
            {
                w.DodgeUntil = 0f;
                w.Swapped = false;
                w.Target = null;
                w.Patch = null;
                w.State = State.Rest;
                w.NextThink = now + 1f;
                return false;
            }
            if (!StepAside(w, seconds) && !w.Swapped)
            {
                w.Swapped = true;
                w.DodgeWay = -w.DodgeWay;
                StepAside(w, seconds);
            }
            return true;
        }

        private static bool StepAside(Worker w, float seconds)
        {
            var body = w.Object.transform;
            var at = body.position;
            var next = at + w.DodgeWay * ((float)TruckRules.CrewJog * 1.5f * seconds);
            if (!Physics.Raycast(next + Vector3.up * 1.5f, Vector3.down, out var hit, 2.5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                || !TruckRules.StepOk(at.y, hit.point.y) || hit.normal.y < 0.8f) return false;
            w.GroundY = hit.point.y;
            next.y = Mathf.MoveTowards(at.y, w.GroundY, 1.5f * seconds);
            body.position = next;
            body.rotation = Quaternion.LookRotation(w.DodgeWay);
            return true;
        }

        private static bool Hit(Worker w, float now)
        {
            if (!w.Ghost) return false;
            var cars = GooDrivers.Cars;
            for (int i = 0; i < cars.Count; i++)
            {
                var car = cars[i];
                if (car.Pace < DriveRules.From || !car.Vehicle) continue;
                var at = w.Object.transform.position;
                // Also where the car was half a frame ago: a long frame.
                if (!Struck(at, car.Vehicle) && !Struck(at - car.Way * (car.Pace * Time.deltaTime * 0.5f), car.Vehicle)) continue;
                Throw(w, car, now);
                return true;
            }
            return false;
        }

        private static bool Struck(Vector3 at, PlayerVehicle vehicle)
        {
            int n = Touch.Sphere(at + Vector3.up, 0.5f, Found, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (Found[i] && Found[i].GetComponentInParent<PlayerVehicle>() == vehicle) return true;
            return false;
        }

        private static void Throw(Worker w, GooDrivers.Car car, float now)
        {
            var body = w.Object.transform;
            var fling = DriveRules.Fling(car.Pace);
            var right = new Vector3(car.Way.z, 0f, -car.Way.x);
            float side = Vector3.Dot(body.position - car.At, right) >= 0f ? 1f : -1f;
            w.Fling = car.Way * (float)fling.Along + right * (side * (float)fling.Side) + Vector3.up * (float)fling.Up;
            w.FlungAt = now;
            w.Landed = false;
            w.Tilt = w.NoGroundSince = 0f;
            w.Upright = body.rotation;
            w.TiltAxis = Vector3.Cross(Vector3.up, Flat(w.Fling).normalized);
            w.Target = null;
            w.Patch = null;
            w.State = State.Rest;
            w.Detour = 0;
            w.DodgeUntil = 0f;
            w.Swapped = false;
            Flung++;
            Solidity(w);
        }

        // Through the air, on the ground for a moment, and up again. A stiff doll: its animator is left as it is.
        private static void Fly(Worker w, float now, float seconds)
        {
            var body = w.Object.transform;
            if (w.Landed)
            {
                float up = now - w.LandedAt - 1.5f;
                if (up < 0f) return;
                body.rotation = Quaternion.AngleAxis(Mathf.Lerp(w.Tilt, 0f, up / 0.5f), w.TiltAxis) * w.Upright;
                if (up >= 0.5f) Stood(w, now);
                return;
            }
            var at = body.position;
            var flat = Flat(w.Fling);
            float far = flat.magnitude * seconds;
            if (far > 0f && Physics.Raycast(at + Vector3.up, flat.normalized, out _, far, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                w.Fling = new Vector3(0f, w.Fling.y, 0f);
            at += w.Fling * seconds;
            w.Fling.y -= 15f * seconds;
            w.Tilt = Mathf.MoveTowards(w.Tilt, 85f, 300f * seconds);
            body.rotation = Quaternion.AngleAxis(w.Tilt, w.TiltAxis) * w.Upright;
            if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
            {
                w.NoGroundSince = 0f;
                if (at.y <= hit.point.y)
                {
                    at.y = w.GroundY = hit.point.y;
                    w.Landed = true;
                    w.LandedAt = now;
                }
            }
            else if (w.NoGroundSince == 0f) w.NoGroundSince = now;
            else if (now - w.NoGroundSince >= 2f)
            {
                if (!GooSites.MayAppear(w.Post)) w.Left = true;
                else
                {
                    at = w.Post;
                    w.GroundY = at.y;
                    body.rotation = Quaternion.LookRotation(w.Facing);
                    Stood(w, now);
                }
            }
            body.position = at;
        }

        private static void Stood(Worker w, float now)
        {
            w.FlungAt = 0f;
            w.Landed = false;
            w.State = State.Rest;
            w.NextThink = now + 0.5f;
            Solidity(w);
        }

        private static bool Has(GooTrucks.Made truck, int index)
        {
            for (int i = 0; i < Workers.Count; i++)
                if (Workers[i].Truck == truck && Workers[i].Index == index) return true;
            return false;
        }

        // Its own post, else along its side, else across the truck. <paramref name="refused"/>: only because it may not
        // appear there now.
        private static bool Make(GooTrucks.Made truck, int index, int many, bool withTruck, out bool refused)
        {
            refused = false;
            var (side, along) = TruckRules.Post(index, many);
            // Out of the cover too; else out of the puddles.
            for (int k = 0; k < 12; k++)
            {
                var toward = k % 6 < 3 ? truck.Side : -truck.Side;
                float at = (float)along + (k % 3 == 0 ? 0f : k % 3 == 1 ? 1.8f : -1.8f);
                if (!Stand(truck.Post + toward * (float)side + truck.Turn * Vector3.forward * at, k < 6, out var post)) continue;
                if (!withTruck && !GooSites.MayAppear(post))
                {
                    refused = true;
                    continue;
                }
                var one = Add(post, toward, index);
                if (!withTruck) GooSites.NoteMade("worker");
                one.Truck = truck;
                one.Site = truck.Site;
                return true;
            }
            return false;
        }

        /// <summary>A site's worker at a post over this place, facing so. False: no template, no ground or goo there, or
        /// (<paramref name="refused"/>) it may not appear there now. Without <paramref name="clean"/> the cover's goo does
        /// not count, only puddles.</summary>
        internal static bool MakeAt(GooSites.Camp site, int index, Vector3 over, Vector3 facing, out bool refused, bool clean = true)
        {
            refused = false;
            if (_broken || !_template || !TruckRules.Crew) return false;
            try
            {
                if (!Stand(over, clean, out var post)) return false;
                if (!GooSites.MayAppear(post))
                {
                    refused = true;
                    return false;
                }
                Add(post, facing, index).Site = site;
                GooSites.NoteMade("worker");
                return true;
            }
            catch (Exception e)
            {
                Break(e);
                return false;
            }
        }

        private static Worker Add(Vector3 post, Vector3 facing, int index)
        {
            var copy = Take(post, Quaternion.LookRotation(facing));
            var one = new Worker
            {
                Object = copy, Index = index, Post = post, Facing = facing, GroundY = post.y, StillSince = Time.time, StillAt = post,
                NextThink = Time.time + 0.3f * (Workers.Count % 8 + 1),
            };
            var solid = new List<Collider>();
            foreach (var collider in copy.GetComponentsInChildren<Collider>(true))
                if (collider.enabled) solid.Add(collider);
            one.Solid = solid.ToArray();
            var anim = new List<Animator>();
            foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) anim.Add(animator);
            one.Anim = anim.ToArray();
            one.Culling = new AnimatorCullingMode[anim.Count];
            for (int i = 0; i < anim.Count; i++) one.Culling[i] = anim[i].cullingMode;
            // Far off but in a picture: it grows in.
            if (GooSites.FarAway(post) && GooSites.InFrustum(post))
            {
                one.GrowFrom = Time.time;
                Grow(one, Time.time);
            }
            Roots.Add(copy.transform.GetInstanceID());
            Workers.Add(one);
            return one;
        }

        // On the ground and out of the goo; with <c>clean</c> out of the cover's too.
        private static bool Stand(Vector3 over, bool clean, out Vector3 post)
        {
            post = default;
            if (!Physics.Raycast(over + Vector3.up * 2f, Vector3.down, out var hit, 5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                return false;
            post = hit.point;
            var puddles = Puddles.List;
            for (int i = 0; i < puddles.Count; i++)
                if (Puddles.Loaded(puddles[i]) && Vector3.Distance(puddles[i].Place.Point, post) <= puddles[i].Body + 1.5) return false;
            return !clean || GooPool.CoverUnder(post, 0.6f) == 0;
        }

        // ------------------------------------------------------------------ a worker's day

        private static void Act(Worker w, float now, float seconds)
        {
            var at = w.Object.transform.position;
            if (Holds(w))
            {
                Hold(w, now, seconds);
                return;
            }
            if (w.Target != null && !Puddles.Loaded(w.Target) || w.Patch != null && (w.Patch.Clean || !SiteRules.On))
            {
                w.Target = null;
                w.Patch = null;
                w.State = State.Rest;
                w.NextThink = 0f;
            }
            if (w.State == State.Rest)
            {
                if (now < w.NextThink) return;
                w.NextThink = now + 1f;
                w.Target = Pick(w, now);
                w.Patch = w.Target == null ? PickPatch(w, now) : null;
                bool job = w.Target != null || w.Patch != null;
                // Nothing for it: the site looks round (fix-5 B1) and it picks again at its next thought.
                if (!job && w.Site != null) GooSites.Resurvey(w.Site, at, now);
                if (!job && Flat(w.Post - at).sqrMagnitude < 0.09f)
                {
                    w.Left = w.Leaving && GooSites.MayVanish(at);
                    return;
                }
                if (job)
                {
                    var off = at - Centre(w);
                    // The second one on a puddle comes at it from its own side.
                    int there = w.Target != null ? On(w.Target) : On(w.Patch);
                    w.Approach = Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg + (there == 2 ? 70f : there >= 3 ? -70f : 0f);
                }
                Set(w, State.Walk);
            }
            else if (w.State == State.Walk)
            {
                bool job = w.Target != null || w.Patch != null;
                var goal = !job ? w.Post : RimPoint(w, Quaternion.Euler(0f, w.Approach, 0f) * Vector3.forward);
                var way = Advance(w, goal, now, seconds);
                if (way == Way.Arrived && job)
                {
                    var off = w.Object.transform.position - Centre(w);
                    w.Bearing = w.BearingTo = Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg;
                    Set(w, State.Work);
                    w.NextRound = now + Round(w);
                }
                else if (way == Way.Arrived)
                {
                    w.Object.transform.rotation = Quaternion.LookRotation(w.Facing);
                    w.State = State.Rest;
                    w.Left = w.Leaving && GooSites.MayVanish(w.Object.transform.position);
                }
                else if (way == Way.Stuck) GiveUp(w, now);
            }
            else if (w.Target == null && w.Patch == null) w.State = State.Rest;
            else
            {
                if (now >= w.NextRound)
                {
                    w.NextRound = now + Round(w);
                    w.Rounds++;
                    float turn = 40f + (w.Index * 17 + w.Rounds * 11) % 31;
                    w.BearingTo = w.Bearing + ((w.Index + w.Rounds) % 3 == 0 ? -turn : turn);
                }
                float radius = Reach(w);
                if (!w.Blocked) w.Bearing = Mathf.MoveTowards(w.Bearing, w.BearingTo, (float)TruckRules.CrewPace / radius * Mathf.Rad2Deg * seconds);
                var goal = RimPoint(w, Quaternion.Euler(0f, w.Bearing, 0f) * Vector3.forward);
                var way = Advance(w, goal, now, seconds);
                if (way == Way.Stuck) GiveUp(w, now);
                else
                {
                    var face = Flat(Centre(w) - w.Object.transform.position);
                    if (face.sqrMagnitude > 0.01f) w.Object.transform.rotation = Quaternion.LookRotation(face);
                }
            }
        }

        // The first of an engine's crew stands by the nozzle while its hose is laid out.
        private static bool Holds(Worker w) => w.Index == 0 && w.Site != null && w.Site.Laid;

        private static Vector3 Stream(GooSites.Camp site) => Quaternion.Euler(0f, site.Aim, 0f) * Vector3.forward;

        private static void Hold(Worker w, float now, float seconds)
        {
            w.Target = null;
            w.Patch = null;
            if (w.State == State.Work) w.State = State.Rest;
            var body = w.Object.transform;
            var stream = Stream(w.Site);
            if (now >= w.NextBy)
            {
                w.NextBy = now + 0.5f;
                bool had = w.HasBy;
                w.HasBy = By(w.Site, stream, out var post);
                if (!w.HasBy) SayNozzle(w, "no place");
                // A place that is still good is kept: by the nozzle and not in front of it.
                else if (!had || Flat(w.By - w.Site.Nozzle).magnitude > 1.6f || Vector3.Dot(Flat(w.By - w.Site.Nozzle), stream) > 0.2f) w.By = post;
            }
            // Far behind, and nobody sees either end: it is there.
            if (w.HasBy && Flat(w.By - body.position).sqrMagnitude > 9f && GooSites.MayAppear(w.By) && GooSites.MayVanish(body.position))
            {
                body.position = w.By;
                w.GroundY = w.By.y;
                w.Detour = 0;
                w.State = State.Rest;
            }
            if (w.HasBy && w.State == State.Rest && now >= w.NextTry && Flat(w.By - body.position).sqrMagnitude > 0.09f) Set(w, State.Walk);
            if (w.State == State.Walk)
            {
                var way = w.HasBy ? Advance(w, w.Detour == 1 ? w.Aside : w.By, now, seconds) : Way.Arrived;
                if (way == Way.Going) return;
                if (w.HasBy && w.Detour == 1)
                {
                    // Aside, or as far as it got: the place again.
                    w.Detour = 2;
                    Set(w, State.Walk);
                    return;
                }
                // No way there: put there if nobody sees it; else once round by a step to the side, then again in a while.
                if (way == Way.Stuck)
                {
                    SayNozzle(w, $"stuck at {Flat(w.By - body.position).magnitude:F1} m by {(w.BlockedBy ? w.BlockedBy.name : "no ground")}");
                    if (GooSites.MayAppear(w.By) && GooSites.MayVanish(body.position))
                    {
                        body.position = w.By;
                        w.GroundY = w.By.y;
                    }
                    else if (w.Detour == 0)
                    {
                        w.Aside = Sidestep(w, body.position);
                        w.Detour = 1;
                        Set(w, State.Walk);
                        return;
                    }
                    else w.NextTry = now + 5f;
                }
                w.Detour = 0;
                w.State = State.Rest;
            }
            body.rotation = Quaternion.LookRotation(stream);
        }

        private static void SayNozzle(Worker w, string what)
        {
            if (w.Site.SaidNozzle) return;
            w.Site.SaidNozzle = true;
            Plugin.Write.LogInfo($"goo site at {w.Site.Point}: nozzle worker {what}");
        }

        // 2 m to the side of the straight line to its place, away from the engine.
        private static Vector3 Sidestep(Worker w, Vector3 at)
        {
            var aside = Vector3.Cross(Vector3.up, Flat(w.By - at).normalized);
            var truck = w.Site.Truck;
            if (truck != null && truck.Object && Vector3.Dot(aside, at - truck.Object.transform.position) < 0f) aside = -aside;
            return at + aside * 2f;
        }

        // Behind the nozzle, else to either side of it, near and then a little farther: ground to stand on, and nothing solid
        // there but the site's own hose and engine.
        private static bool By(GooSites.Camp site, Vector3 stream, out Vector3 post)
        {
            post = default;
            var side = Vector3.Cross(Vector3.up, stream);
            var hose = site.Hose ? site.Hose.transform : null;
            var engine = site.Truck != null && site.Truck.Object ? site.Truck.Object.transform : null;
            for (int k = 0; k < 6; k++)
            {
                var over = site.Nozzle - (k % 3 == 0 ? stream : k % 3 == 1 ? side : -side) * (k < 3 ? 0.7f : 1.3f);
                if (!Physics.Raycast(over + Vector3.up * 1.5f, Vector3.down, out var hit, 3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                    || hit.normal.y < 0.8f) continue;
                int n = Touch.Sphere(hit.point + Vector3.up, 0.35f, Found, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool free = true;
                for (int i = 0; i < n && free; i++)
                {
                    if (!Found[i]) continue;
                    var part = Found[i].transform;
                    free = OfAWorker(part) || hose && part.IsChildOf(hose) || engine && part.IsChildOf(engine);
                }
                if (!free) continue;
                post = hit.point;
                return true;
            }
            return false;
        }

        // The middle of what it works on, and how far from that its feet stand.
        private static Vector3 Centre(Worker w) => w.Target != null ? w.Target.Place.Point : w.Patch.At;

        private static float Reach(Worker w) => (float)TruckRules.Rim(w.Target != null ? w.Target.Body : w.Patch.R * 0.6);

        private static float Round(Worker w) => 6f + (w.Index * 3 + w.Rounds * 7) % 5;

        private static void Set(Worker w, State state)
        {
            w.State = state;
            w.NextRay = 0f;
            w.BlockedSince = -1f;
            w.Blocked = false;
        }

        private static void GiveUp(Worker w, float now)
        {
            if (w.Target != null || w.Patch != null)
            {
                if (w.Target != null) w.Barred.Add((w.Target, now + 20f));
                else w.BarredPatches.Add((w.Patch, now + 20f));
                w.Target = null;
                w.Patch = null;
                if (w.Site != null) w.Site.NextSurvey = 0f;
                Set(w, State.Walk);
            }
            else
            {
                w.State = State.Rest;
                w.NextThink = now + 20f;
            }
        }

        private static Puddle Pick(Worker w, float now)
        {
            for (int i = w.Barred.Count - 1; i >= 0; i--)
                if (w.Barred[i].Until <= now) w.Barred.RemoveAt(i);
            var site = w.Site;
            if (site != null && (site.Finished || site.Patches.Count == 0)) return null;
            bool dirty = false;
            if (site != null)
                for (int i = 0; i < site.Patches.Count && !dirty; i++) dirty = !site.Patches[i].Clean;
            var puddles = Puddles.List;
            var at = w.Object.transform.position;
            Puddle best = null;
            float least = float.MaxValue;
            bool keeps = KeptBy(w, dirty ? site.Patches : null);
            for (int i = 0; i < puddles.Count; i++)
            {
                var p = puddles[i];
                if (!Puddles.Loaded(p) || p.Place.Normal.y <= 0.7f || keeps && !ByEngine(w, p.Place.Point)) continue;
                // A site's take what lies by its first patch, and with its patches clean what lies within 60 m.
                if (site != null ? (dirty ? Vector3.Distance(p.Place.Point, site.Patches[0].At) > SiteReach : Vector3.Distance(p.Place.Point, at) > 60f)
                    : Vector3.Distance(p.Place.Point, w.Post) > TruckRules.CrewReach) continue;
                float away = (p.Place.Point - at).sqrMagnitude;
                if (away >= least || On(p) >= SiteRules.Hands(p.Body) || Barred(w, p)) continue;
                least = away;
                best = p;
            }
            return best;
        }

        private static bool ByEngine(Worker w, Vector3 goo) => Flat(goo - w.Truck.Post).magnitude <= TruckRules.KeepNear;

        // One of the two that stay by their engine, while there is goo there to stay for.
        private static bool KeptBy(Worker w, List<Patch> patches)
        {
            if (w.Truck == null || w.Truck.Theirs || !w.Truck.Object || !TruckRules.Keeps(w.Index)) return false;
            if (patches != null)
                for (int i = 0; i < patches.Count; i++)
                    if (!patches[i].Clean && ByEngine(w, patches[i].At)) return true;
            var puddles = Puddles.List;
            for (int i = 0; i < puddles.Count; i++)
                if (Puddles.Loaded(puddles[i]) && puddles[i].Place.Normal.y > 0.7f && ByEngine(w, puddles[i].Place.Point)) return true;
            return false;
        }

        private static int On(Puddle p)
        {
            int n = 0;
            for (int i = 0; i < Workers.Count; i++)
                if (Workers[i].Target == p) n++;
            return n;
        }

        // Of its site's patches, or its truck's, the nearest with cover left and room on it.
        private static Patch PickPatch(Worker w, float now)
        {
            for (int i = w.BarredPatches.Count - 1; i >= 0; i--)
                if (w.BarredPatches[i].Until <= now) w.BarredPatches.RemoveAt(i);
            if (!SiteRules.On) return null;
            List<Patch> patches = null;
            if (w.Site != null)
            {
                if (!w.Site.Finished) patches = w.Site.Patches;
            }
            else if (w.Truck != null && w.Truck.Object) patches = TruckPatches(w.Truck, now);
            if (patches == null) return null;
            var at = w.Object.transform.position;
            Patch best = null;
            float least = float.MaxValue;
            bool keeps = KeptBy(w, patches);
            for (int i = 0; i < patches.Count; i++)
            {
                var p = patches[i];
                if (p.Clean || keeps && !ByEngine(w, p.At)) continue;
                float away = (p.At - at).sqrMagnitude;
                if (away >= least || On(p) >= SiteRules.Hands(p.R)) continue;
                bool barred = false;
                for (int k = 0; k < w.BarredPatches.Count && !barred; k++) barred = w.BarredPatches[k].Patch == p;
                if (barred) continue;
                least = away;
                best = p;
            }
            return best;
        }

        // The cover round a truck, looked for again once all of it is clean.
        private static List<Patch> TruckPatches(GooTrucks.Made truck, float now)
        {
            bool left = false;
            for (int i = 0; i < truck.Patches.Count && !left; i++) left = !truck.Patches[i].Clean;
            if (left || now < truck.NextPatches) return truck.Patches;
            truck.NextPatches = now + 5f;
            int found = GooAround(truck.Post, 25f, 1.5f, 8, Pieces, out _);
            if (found == 0) found = GooAround(truck.Post, 60f, 4f, 8, Pieces, out _);
            if (found < 0) return truck.Patches;
            truck.Patches.Clear();
            for (int i = 0; i < Pieces.Count; i++) truck.Patches.Add(new Patch { At = Pieces[i].At, R = Pieces[i].R });
            return truck.Patches;
        }

        private static int On(Patch p)
        {
            int n = 0;
            for (int i = 0; i < Workers.Count; i++)
                if (Workers[i].Patch == p) n++;
            return n;
        }

        private static bool Barred(Worker w, Puddle p)
        {
            for (int i = 0; i < w.Barred.Count; i++)
                if (w.Barred[i].Puddle == p) return true;
            return false;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static Vector3 RimPoint(Worker w, Vector3 side)
        {
            var out_ = Flat(side);
            out_ = out_.sqrMagnitude < 0.01f ? Vector3.forward : out_.normalized;
            return Centre(w) + out_ * Reach(w);
        }

        // Straight there at a walk; five times a second a look at what is just ahead.
        private static Way Advance(Worker w, Vector3 goal, float now, float seconds)
        {
            var body = w.Object.transform;
            var at = body.position;
            var to = Flat(goal - at);
            float left = to.magnitude;
            var next = at;
            if (left <= 0.1f) w.Blocked = false;
            if (left > 0.1f)
            {
                var way = to / left;
                if (now >= w.NextRay)
                {
                    w.NextRay = now + (w.Lod == 0 ? 0.2f : 1f);
                    w.Blocked = !Clear(w, at, at + way * (left > 6f ? 0.5f : 0.25f));
                }
                if (w.Blocked)
                {
                    if (w.BlockedSince < 0f) w.BlockedSince = now;
                    if (now - w.BlockedSince > 4f) return Way.Stuck;
                    // Round what is in the way: a step 60 degrees to one side, else to the other.
                    if (now - w.BlockedSince <= 0.6f || !Turned(w, at, ref way)) return Way.Going;
                }
                else w.BlockedSince = -1f;
                // A jog between patches far apart.
                next += way * Mathf.Min(left, (float)(left > 6f ? TruckRules.CrewJog : TruckRules.CrewPace) * seconds);
                body.rotation = Quaternion.LookRotation(way);
            }
            next.y = Mathf.MoveTowards(at.y, w.GroundY, 1.5f * seconds);
            body.position = next;
            return left > 0.1f ? Way.Going : Way.Arrived;
        }

        private static bool Turned(Worker w, Vector3 at, ref Vector3 way)
        {
            for (int i = 0; i < 2; i++)
            {
                var turned = Quaternion.Euler(0f, i == 0 ? 60f : -60f, 0f) * way;
                if (!Clear(w, at, at + turned * 0.25f)) continue;
                way = turned;
                return true;
            }
            return false;
        }

        private static bool Clear(Worker w, Vector3 at, Vector3 next)
        {
            if (!Physics.Raycast(next + Vector3.up * 1.5f, Vector3.down, out var hit, 2.5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                || !TruckRules.StepOk(at.y, hit.point.y) || hit.normal.y < 0.8f)
            {
                w.BlockedBy = null;
                return false;
            }
            // A stand-in looks at the ground only.
            int n = w.Lod != 0 ? 0 : Touch.Sphere(new Vector3(next.x, hit.point.y + 1f, next.z), 0.35f, Found, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (Found[i] && !OfAWorker(Found[i].transform))
                {
                    w.BlockedBy = Found[i];
                    return false;
                }
            w.GroundY = hit.point.y;
            return true;
        }

        // Workers don't stand in each other's way.
        private static bool OfAWorker(Transform part) => Roots.Contains(part.root.GetInstanceID());

        // ------------------------------------------------------------------ for the clean-up

        /// <summary>Of the puddles a worker is mopping, the one with the least left; null for none.</summary>
        internal static Puddle Working()
        {
            Puddle best = null;
            for (int i = 0; i < Workers.Count; i++)
            {
                var w = Workers[i];
                if (w.Hidden || w.State != State.Work || w.Target == null || !Puddles.Loaded(w.Target)) continue;
                if (best == null || w.Target.Amount * w.Target.Weight < best.Amount * best.Weight) best = w.Target;
            }
            return best;
        }

        // ------------------------------------------------------------------ going

        private static void Hide()
        {
            bool away = Engine.Vortexes.Count > 0 || Flood.FloodEvent.Live || Water.HighWater.On;
            for (int i = 0; i < Workers.Count; i++)
            {
                var w = Workers[i];
                if (!w.Object) continue;
                Distance(w);
                bool hidden = away || !Puddles.Ground(w.Object.transform.position);
                if (hidden == w.Hidden) continue;
                w.Hidden = hidden;
                w.StillSince = Time.time;
                w.Object.SetActive(!hidden);
            }
        }

        // All of it within 45 m of a camera; a stand-in beyond 55, barely stepping beyond 120 and in no picture.
        private static void Distance(Worker w)
        {
            var at = w.Object.transform.position;
            float nearest = float.MaxValue;
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count; i++)
                if (cameras[i].IsValid && cameras[i].Camera.isActiveAndEnabled)
                    nearest = Mathf.Min(nearest, Vector3.Distance(cameras[i].Camera.transform.position, at));
            byte lod = w.Lod;
            if (nearest <= 45f) lod = 0;
            else if (nearest > 120f && !GooSites.InFrustum(at)) lod = 2;
            else if (nearest > 55f || lod == 2) lod = 1;
            Level(w, lod);
        }

        /// <summary>Every 2 s after the leak: those far from everyone and unseen go.</summary>
        internal static void Dismiss()
        {
            if (_broken || Workers.Count == 0 || Time.time < _nextDismiss) return;
            _nextDismiss = Time.time + 2f;
            try
            {
                for (int i = Workers.Count - 1; i >= 0; i--)
                {
                    var thing = Workers[i].Object;
                    if (thing && Puddles.Ground(thing.transform.position))
                    {
                        bool near = false;
                        foreach (var player in Net.LocalPlayers)
                            near |= player.Position.HasValue && Vector3.Distance(player.Position.Value, thing.transform.position) <= 40f;
                        if (near || !GooSites.MayVanish(thing.transform.position)) continue;
                    }
                    Drop(i);
                }
            }
            catch (Exception e) { Break(e); }
        }

        private static void DropAll()
        {
            foreach (var w in Workers)
                if (w.Object) Object.Destroy(w.Object);
            Workers.Clear();
            foreach (var spare in Pool)
                if (spare) Object.Destroy(spare);
            Pool.Clear();
            Roots.Clear();
        }

        /// <summary>The world is going.</summary>
        internal static void Forget()
        {
            GooFetch.Forget();
            GooDrivers.Forget();
            DropAll();
            if (_holder) Object.Destroy(_holder);
            _holder = _template = null;
            _tries = 0;
            _nextLearn = _nextStaff = _nextHide = _nextDismiss = _nextPool = 0f;
            MsSum = MsWorst = TakeWorst = 0;
            Frames = Flung = 0;
            _broken = false;
        }

        /// <summary>A site's workers: what each does, on what, and how far from its middle.</summary>
        internal static string Debug(GooSites.Camp site)
        {
            var parts = new List<string>();
            foreach (var w in Workers)
            {
                if (w.Site != site || !w.Object) continue;
                if (Holds(w))
                {
                    parts.Add($"{w.State} nozzle {Flat(site.Nozzle - w.Object.transform.position).magnitude:F1}, HasBy {w.HasBy}");
                    continue;
                }
                string on = w.Patch != null ? site.Patches.IndexOf(w.Patch).ToString() : w.Target != null ? "puddle" : "-";
                string off = w.Patch == null && w.Target == null ? "" : " " + Flat(Centre(w) - w.Object.transform.position).magnitude.ToString("F1");
                parts.Add($"{w.State}{(w.Blocked ? " blocked" : "")} {on}{off}");
            }
            return string.Join("; ", parts);
        }

        internal static string Debug()
        {
            var parts = new List<string>();
            foreach (var w in Workers)
                parts.Add(!w.Object ? "gone" : $"{w.State}{(w.Hidden ? " hidden" : "")} at {w.Object.transform.position}" +
                                               (w.Target == null ? "" : $" on puddle {w.Target.Id}"));
            return $"{(_template ? "template" : "no template")}, {Workers.Count} workers: {string.Join("; ", parts)}";
        }
    }
}
