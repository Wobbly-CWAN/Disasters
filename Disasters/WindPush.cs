using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>The wide wind zone: as a gust begins, loose things near the players get one shove. Nothing is held or
    /// replaced, so it is no more than bumping into them. Host only, a few a physics step.</summary>
    internal static class WindPush
    {
        private const float Round = 45f, LightMass = 60f;
        // Far more are queued than may be shoved: many turn out to be traffic or things that stay.
        private const int Most = 12, Queued = 40, AStep = 4;
        private const double Every = 1;

        private struct Shove { internal Rigidbody Body; internal WorldDynamicObject Owner; internal PlayerVehicle Vehicle; internal Vector3 Way; internal float Strength; internal Count Took; }
        // What was shoved for one player in one gust.
        private sealed class Count { internal int Taken; }

        private static readonly Dictionary<int, int> LastGust = new Dictionary<int, int>();
        private static readonly Queue<Shove> Waiting = new Queue<Shove>();
        private static readonly HashSet<int> Seen = new HashSet<int>();
        private static double _nextLook;
        private static bool _warned;

        /// <summary>For the self-test.</summary>
        internal static int Shoved;
        internal static double LongestMs;

        internal static void Step(double now)
        {
            float began = Time.realtimeSinceStartup;
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                int gust = v.Gusts.Index(v.Age);
                bool begins = gust >= 0 && (!LastGust.TryGetValue(v.Entry.Id, out int last) || last != gust);
                if (!begins || now < _nextLook || !ObjectCatch.Active(live)) continue;
                LastGust[v.Entry.Id] = gust;
                _nextLook = now + Every;
                Look(ObjectCatch.Twister(live), (float)v.Gusts.All[gust].Strength);
                break;
            }
            bool job = Waiting.Count > 0 && Candidates.AnyJob();
            for (int i = 0; i < AStep && Waiting.Count > 0; i++)
            {
                // One bad object must not end the tornados.
                try { Push(Waiting.Dequeue(), job, now); }
                catch (Exception e)
                {
                    if (!_warned) Plugin.Write.LogWarning("the wind couldn't shove something: " + e);
                    _warned = true;
                }
            }
            LongestMs = Math.Max(LongestMs, (Time.realtimeSinceStartup - began) * 1000.0);
        }

        internal static void End()
        {
            LastGust.Clear();
            Waiting.Clear();
        }

        private static void Look(Twister t, float gust)
        {
            double wind = Catch.WindRadius(t), inner = Catch.LiftRadius(CatchKind.Prop, t);
            Seen.Clear();
            foreach (var player in Net.LocalPlayers)
            {
                var at = player.Position;
                if (!at.HasValue) continue;
                int found = 0;
                var took = new Count();
                foreach (var c in Physics.OverlapSphere(at.Value, Round, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (found >= Queued) break;
                    var body = c ? c.attachedRigidbody : null;
                    if (!body || body.isKinematic || !Seen.Add(body.GetInstanceID())) continue;
                    var p = body.position;
                    double d = Catch.Distance(t, new V3(p.x, p.y, p.z));
                    if (d <= inner || d > wind) continue;
                    var owner = body.GetComponentInParent<WorldDynamicObject>();
                    if (!owner || ObjectCatch.Entries.ContainsKey(owner.GetInstanceID())) continue;
                    var way = new Vector3((float)t.Foot.X - p.x, 0f, (float)t.Foot.Z - p.z).normalized;
                    way = (way + 0.35f * new Vector3(-way.z, 0f, way.x)).normalized;
                    float strength = gust * (float)(LifeCurve.Lerp(1, 0.35, d / wind) * Tuning.Strength);
                    Waiting.Enqueue(new Shove { Body = body, Owner = owner, Vehicle = body.GetComponentInParent<PlayerVehicle>(), Way = way, Strength = strength, Took = took });
                    found++;
                }
            }
        }

        private static void Push(Shove s, bool job, double now)
        {
            if (s.Took.Taken >= Most || !s.Body || !s.Owner || s.Body.isKinematic || s.Owner.networkObject == null) return;
            var verdict = Candidates.Judge(s.Owner, s.Body, s.Vehicle, job, now);
            // Traffic steers itself; everything the tornado may not take is left alone here too.
            if (!CatchRules.Takes(verdict) || verdict == Verdict.Traffic) return;
            if (Candidates.Roofed(s.Owner, s.Body, now)) return;
            s.Took.Taken++;
            Shoved++;
            var over = Vector3.Cross(Vector3.up, s.Way);
            if (verdict == Verdict.Driven) s.Body.AddForce(s.Way * (0.6f * s.Strength), ForceMode.VelocityChange);
            else if (s.Vehicle || s.Body.mass > LightMass) s.Body.AddTorque(over * (0.3f * s.Strength), ForceMode.VelocityChange);
            else
            {
                s.Body.AddForce(s.Way * (4f * s.Strength) + Vector3.up * s.Strength, ForceMode.VelocityChange);
                s.Body.AddTorque(over * (4f * s.Strength), ForceMode.VelocityChange);
            }
        }
    }
}
