using System;
using System.Collections.Generic;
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
        }

        internal static readonly List<Worker> Workers = new List<Worker>();
        private static readonly Vector3 Zone = new Vector3(-750f, 71f, -220f), Source = new Vector3(-736.2f, 70.8f, -217.7f),
            Plant = new Vector3(-736f, 71f, -218f);
        private static readonly Collider[] Found = new Collider[8];
        private static GameObject _holder, _template;
        private static int _tries;
        private static float _nextLearn, _nextStaff, _nextHide, _nextDismiss;
        private static bool _broken;

        internal static int Count => Workers.Count;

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

        private static void Break(Exception e)
        {
            _broken = true;
            Plugin.Write.LogWarning("the goo leak goes on without the plant's workers: " + e);
            try { Drop(); }
            catch (Exception) { }
        }

        /// <summary>A leak begins: look for the template and staff at once.</summary>
        internal static void Wake() => _nextLearn = _nextStaff = 0f;

        internal static void Frame()
        {
            if (_broken) return;
            try
            {
                float now = Time.time;
                if (now >= _nextLearn) Learn(now);
                if (now >= _nextStaff)
                {
                    _nextStaff = now + 2f;
                    if (GooEvent.Live && _template)
                        for (int i = 0; i < GooTrucks.Trucks.Count; i++) Staff(GooTrucks.Trucks[i]);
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
                    else if (!w.Hidden) Act(w, now, seconds);
                }
            }
            catch (Exception e) { Break(e); }
        }

        // ------------------------------------------------------------------ the template

        private static void Learn(float now)
        {
            bool live = GooEvent.Live;
            _nextLearn = now + (live ? 2f : 10f);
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
            if (!Puddles.Ground(Source)) return;
            try { Copy(); }
            catch (Exception e)
            {
                _tries++;
                Plugin.Write.LogWarning("no goo worker can be copied: " + e);
            }
        }

        private static void Copy()
        {
            Transform best = null;
            float least = float.MaxValue;
            foreach (var animator in Object.FindObjectsOfType<Animator>())
            {
                var at = animator.transform.position;
                if ((at - Zone).magnitude > 90f) continue;
                Transform top = null;
                for (var t = animator.transform; t; t = t.parent)
                    if (t.name.Contains("NPC")) top = t;
                if (!top || !top.name.Contains("Mopping")) continue;
                float away = (at - Source).sqrMagnitude;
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
            Plugin.Write.LogInfo($"goo workers are copies of '{best.name}', {shown} renderers");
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

        /// <summary>The truck gets the workers it lacks.</summary>
        internal static void Staff(GooTrucks.Made truck)
        {
            if (_broken || !_template || !TruckRules.Crew || !truck.Object) return;
            try
            {
                int have = 0, failed = 0;
                for (int i = 0; i < (int)TruckRules.CrewEach; i++)
                    if (Has(truck, i)) have++;
                    else if (Workers.Count >= (int)TruckRules.CrewCap) continue;
                    else if (Make(truck, i)) have++;
                    else failed++;
                if (have == truck.CrewSaid) return;
                truck.CrewSaid = have;
                Plugin.Write.LogInfo($"goo crew: {have} worker{(have == 1 ? "" : "s")} at the truck at {truck.Post}" +
                                     (failed > 0 ? $"; {failed} not placed: goo or no ground at all six posts" : ""));
            }
            catch (Exception e) { Break(e); }
        }

        /// <summary>The truck goes: its workers with it.</summary>
        internal static void Leave(GooTrucks.Made truck)
        {
            for (int i = Workers.Count - 1; i >= 0; i--)
            {
                if (Workers[i].Truck != truck) continue;
                if (Workers[i].Object) Object.Destroy(Workers[i].Object);
                Workers.RemoveAt(i);
            }
        }

        private static bool Has(GooTrucks.Made truck, int index)
        {
            for (int i = 0; i < Workers.Count; i++)
                if (Workers[i].Truck == truck && Workers[i].Index == index) return true;
            return false;
        }

        // Its own post, else along its side, else across the truck.
        private static bool Make(GooTrucks.Made truck, int index)
        {
            var (side, along) = TruckRules.Post(index, (int)TruckRules.CrewEach);
            for (int k = 0; k < 6; k++)
            {
                var toward = k < 3 ? truck.Side : -truck.Side;
                float at = (float)along + (k % 3 == 0 ? 0f : k % 3 == 1 ? 1.8f : -1.8f);
                if (!Stand(truck.Post + toward * (float)side + truck.Turn * Vector3.forward * at, out var post)) continue;
                var copy = Object.Instantiate(_template, post, Quaternion.LookRotation(toward));
                copy.name = "Disasters goo worker";
                copy.SetActive(true);
                Workers.Add(new Worker
                {
                    Object = copy, Truck = truck, Index = index, Post = post, Facing = toward, GroundY = post.y,
                    NextThink = Time.time + 0.3f * (Workers.Count + 1),
                });
                return true;
            }
            return false;
        }

        // On the ground and out of the goo.
        private static bool Stand(Vector3 over, out Vector3 post)
        {
            post = default;
            if (!Physics.Raycast(over + Vector3.up * 2f, Vector3.down, out var hit, 5f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                return false;
            post = hit.point;
            var puddles = Puddles.List;
            for (int i = 0; i < puddles.Count; i++)
                if (Puddles.Loaded(puddles[i]) && Vector3.Distance(puddles[i].Place.Point, post) <= puddles[i].Body + 1.5) return false;
            return true;
        }

        // ------------------------------------------------------------------ a worker's day

        private static void Act(Worker w, float now, float seconds)
        {
            var at = w.Object.transform.position;
            if (w.Target != null && !Puddles.Loaded(w.Target))
            {
                w.Target = null;
                w.State = State.Rest;
                w.NextThink = 0f;
            }
            if (w.State == State.Rest)
            {
                if (now < w.NextThink) return;
                w.NextThink = now + 1f;
                w.Target = Pick(w, now);
                if (w.Target == null && Flat(w.Post - at).sqrMagnitude < 0.09f) return;
                if (w.Target != null)
                {
                    var off = at - w.Target.Place.Point;
                    // The second one on a puddle comes at it from its own side.
                    w.Approach = Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg + (On(w.Target) >= 2 ? 70f : 0f);
                }
                Set(w, State.Walk);
            }
            else if (w.State == State.Walk)
            {
                var goal = w.Target == null ? w.Post : RimPoint(w.Target, Quaternion.Euler(0f, w.Approach, 0f) * Vector3.forward);
                var way = Advance(w, goal, now, seconds);
                if (way == Way.Arrived && w.Target != null)
                {
                    var off = w.Object.transform.position - w.Target.Place.Point;
                    w.Bearing = w.BearingTo = Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg;
                    Set(w, State.Work);
                    w.NextRound = now + Round(w);
                }
                else if (way == Way.Arrived)
                {
                    w.Object.transform.rotation = Quaternion.LookRotation(w.Facing);
                    w.State = State.Rest;
                }
                else if (way == Way.Stuck) GiveUp(w, now);
            }
            else
            {
                var p = w.Target;
                if (now >= w.NextRound)
                {
                    w.NextRound = now + Round(w);
                    w.Rounds++;
                    float turn = 40f + (w.Index * 17 + w.Rounds * 11) % 31;
                    w.BearingTo = w.Bearing + ((w.Index + w.Rounds) % 3 == 0 ? -turn : turn);
                }
                float radius = (float)TruckRules.Rim(p.Body);
                if (!w.Blocked) w.Bearing = Mathf.MoveTowards(w.Bearing, w.BearingTo, (float)TruckRules.CrewPace / radius * Mathf.Rad2Deg * seconds);
                var goal = RimPoint(p, Quaternion.Euler(0f, w.Bearing, 0f) * Vector3.forward);
                var way = Advance(w, goal, now, seconds);
                if (way == Way.Stuck) GiveUp(w, now);
                else
                {
                    var face = Flat(p.Place.Point - w.Object.transform.position);
                    if (face.sqrMagnitude > 0.01f) w.Object.transform.rotation = Quaternion.LookRotation(face);
                }
            }
        }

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
            if (w.Target != null)
            {
                w.Barred.Add((w.Target, now + 20f));
                w.Target = null;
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
            var puddles = Puddles.List;
            var at = w.Object.transform.position;
            Puddle best = null;
            float least = float.MaxValue;
            for (int i = 0; i < puddles.Count; i++)
            {
                var p = puddles[i];
                if (!Puddles.Loaded(p) || p.Place.Normal.y <= 0.7f || Vector3.Distance(p.Place.Point, w.Post) > TruckRules.CrewReach) continue;
                float away = (p.Place.Point - at).sqrMagnitude;
                if (away >= least || On(p) >= 2 || Barred(w, p)) continue;
                least = away;
                best = p;
            }
            return best;
        }

        private static int On(Puddle p)
        {
            int n = 0;
            for (int i = 0; i < Workers.Count; i++)
                if (Workers[i].Target == p) n++;
            return n;
        }

        private static bool Barred(Worker w, Puddle p)
        {
            for (int i = 0; i < w.Barred.Count; i++)
                if (w.Barred[i].Puddle == p) return true;
            return false;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static Vector3 RimPoint(Puddle p, Vector3 side)
        {
            var out_ = Flat(side);
            out_ = out_.sqrMagnitude < 0.01f ? Vector3.forward : out_.normalized;
            return p.Place.Point + out_ * (float)TruckRules.Rim(p.Body);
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
                    w.NextRay = now + 0.2f;
                    w.Blocked = !Clear(w, at, at + way * 0.25f);
                }
                if (w.Blocked)
                {
                    if (w.BlockedSince < 0f) w.BlockedSince = now;
                    if (now - w.BlockedSince > 4f) return Way.Stuck;
                    // Round what is in the way: a step 60 degrees to one side, else to the other.
                    if (now - w.BlockedSince <= 0.6f || !Turned(w, at, ref way)) return Way.Going;
                }
                else w.BlockedSince = -1f;
                next += way * Mathf.Min(left, (float)TruckRules.CrewPace * seconds);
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
                || !TruckRules.StepOk(at.y, hit.point.y) || hit.normal.y < 0.8f) return false;
            int n = Touch.Sphere(new Vector3(next.x, hit.point.y + 1f, next.z), 0.35f, Found, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (Found[i] && !OfAWorker(Found[i].transform)) return false;
            w.GroundY = hit.point.y;
            return true;
        }

        // Workers don't stand in each other's way.
        private static bool OfAWorker(Transform part)
        {
            for (int i = 0; i < Workers.Count; i++)
                if (Workers[i].Object && part.IsChildOf(Workers[i].Object.transform)) return true;
            return false;
        }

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
                bool hidden = away || !Puddles.Ground(w.Object.transform.position);
                if (hidden == w.Hidden) continue;
                w.Hidden = hidden;
                w.Object.SetActive(!hidden);
            }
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
                        if (near || Spawned.Seen(thing)) continue;
                    }
                    if (thing) Object.Destroy(thing);
                    Workers.RemoveAt(i);
                }
            }
            catch (Exception e) { Break(e); }
        }

        private static void Drop()
        {
            foreach (var w in Workers)
                if (w.Object) Object.Destroy(w.Object);
            Workers.Clear();
        }

        /// <summary>The world is going.</summary>
        internal static void Forget()
        {
            Drop();
            if (_holder) Object.Destroy(_holder);
            _holder = _template = null;
            _tries = 0;
            _nextLearn = _nextStaff = _nextHide = _nextDismiss = 0f;
            _broken = false;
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
