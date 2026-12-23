using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>The wide wind zone: for as long as a gust blows, loose things round the players slide, tip and roll, parked
    /// cars and heavy things rock, doors and swings move. Nothing is lifted or replaced. Host only, in the physics
    /// step.</summary>
    internal static class WindPush
    {
        private const float Round = 90f, LightMass = 60f;
        // For one player in one gust, nearest first: loose things, parked cars, cars with a driver or in traffic, doors and swings.
        private const int MostLoose = 20, MostParked = 6, MostDriving = 6, MostHung = 8, AStep = 4, MostWaits = 3;
        private const double Every = 1, Pulse = 0.5;
        // Judging something for the first time reads all its scripts, so a step takes new things only for this long.
        private const float TakeMs = 0.4f;
        // How fast a gust at full strength rocks them, rad/s. A car tips over from about 3.
        private const float RockParked = 1.4f, RockTraffic = 0.7f, RockHeavy = 1.2f;

        private enum Way { Slide, Rock, Drive, Hang, Fly }

        private sealed class Thing
        {
            internal Rigidbody Body;
            internal WorldDynamicObject Owner;
            internal PlayerVehicle Vehicle;
            internal Engine.Live Live;
            internal int Gust, Frame;
            internal float Distance, Rocks;
            internal Way Way;
            internal Count Took;
            internal double NextPulse;
            /// <summary>We took the game's parking pin off, so we hand it back.</summary>
            internal bool Ours, Unpinning;
        }

        // What moves for one player in one gust.
        private sealed class Count { internal int Loose, Parked, Driving, Hung; }

        private static readonly Dictionary<int, int> LastGust = new Dictionary<int, int>();
        private static readonly Queue<Thing> Waiting = new Queue<Thing>();
        private static readonly Dictionary<int, Thing> Blown = new Dictionary<int, Thing>();
        private static readonly List<int> Done = new List<int>();
        private static readonly List<Thing> Found = new List<Thing>();
        private static readonly HashSet<int> Seen = new HashSet<int>();
        private static double _nextLook;
        private static bool _warned;
        private static JobKind _job;

        // One look round one player, in two steps: loose things, then cars.
        private sealed class Search
        {
            internal Engine.Live Live;
            internal int Gust;
            internal Vector3 At;
            internal bool Cars;
            internal readonly Count Took = new Count();
        }

        private static readonly Queue<Search> Searches = new Queue<Search>();

        // Each tornado's wind this step, worked out once for all it blows on.
        private struct Wind { internal Twister Own, Ring; internal bool Active, Breezes; internal double Gust, Level; }
        private static readonly Dictionary<int, Wind> Winds = new Dictionary<int, Wind>();

        /// <summary>For the self-test: things a gust took hold of, by what it does to them, and the longest step.</summary>
        internal static int Shoved, Rocked, Swung;
        internal static double LongestMs;
        internal static int Over;
        private const double OverMs = 2;
        private static int _waits;
        /// <summary>For the self-test: what the longest step did, and what was taken, while there is a list.</summary>
        internal static string Longest = "";
        internal static List<string> Names;

        internal static void Step(double now)
        {
            float began = Time.realtimeSinceStartup;
            string did = "";
            Winds.Clear();
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                int gust = v.Gusts.Index(v.Age);
                bool begins = gust >= 0 && (!LastGust.TryGetValue(v.Entry.Id, out int last) || last != gust);
                if (!begins || now < _nextLook || !Blows(live)) continue;
                LastGust[v.Entry.Id] = gust;
                _nextLook = now + Every;
                Plan(live, gust);
                break;
            }
            // One search a step between the tornados and the wind; the wind waits three steps at most.
            bool waits = ObjectCatch.Looked && _waits < MostWaits && (Searches.Count > 0 || Waiting.Count > 0);
            _waits = waits ? _waits + 1 : 0;
            if (waits) did = "waiting";
            else if (Searches.Count > 0)
            {
                // In a warning no look round is running to keep the joints fresh.
                if (Candidates.JointsDue(now)) { did = "joints"; Candidates.Joints(now); }
                else { did = Searches.Peek().Cars ? "cars" : "loose"; Look(Searches.Peek()); }
            }
            float taking = Time.realtimeSinceStartup;
            for (int i = 0; did == "" && i < AStep && Waiting.Count > 0 && (Time.realtimeSinceStartup - taking) * 1000f < TakeMs; i++)
            {
                // One bad object must not end the tornados.
                try { Take(Waiting.Dequeue(), _job, now); }
                catch (Exception e) { Warn(e); }
            }
            Done.Clear();
            foreach (var pair in Blown)
            {
                bool more = false;
                try { more = Blow(pair.Value, now); }
                catch (Exception e) { Warn(e); }
                if (!more) Done.Add(pair.Key);
            }
            foreach (int id in Done)
            {
                var thing = Blown[id];
                Blown.Remove(id);
                LetGo(thing, now);
            }
            double ms = (Time.realtimeSinceStartup - began) * 1000.0;
            if (ms > OverMs) Over++;
            if (ms <= LongestMs) return;
            LongestMs = ms;
            Longest = $"{(did == "" ? "taking" : did)}, {Blown.Count} blown";
        }

        private static void Warn(Exception e)
        {
            if (!_warned) Plugin.Write.LogWarning("the wind couldn't move something: " + e);
            _warned = true;
        }

        /// <summary>Everything ends: <see cref="ObjectCatch.ReleaseAll"/> gives the parking pins back.</summary>
        internal static void End()
        {
            LastGust.Clear();
            Searches.Clear();
            Winds.Clear();
            Waiting.Clear();
            Blown.Clear();
        }

        private static V3 Plain(Vector3 v) => new V3(v.x, v.y, v.z);
        private static Vector3 Unity(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);

        // The tornado's own wind zone, or its warning's before and just after it forms.
        private static bool Blows(Engine.Live live) => ObjectCatch.Active(live) || Breezes(live);

        private static bool Breezes(Engine.Live live) =>
            Engine.Vortexes.Contains(live) && !live.Vortex.Entry.EndedAt.HasValue && live.Vortex.Life.Breeze >= Warning.SlideFrom;

        private static Wind Of(Engine.Live live)
        {
            var v = live.Vortex;
            if (Winds.TryGetValue(v.Entry.Id, out var wind)) return wind;
            var own = ObjectCatch.Twister(live);
            wind = new Wind
            {
                Own = own, Ring = Warning.Ring(own, v.Entry.Plan), Active = ObjectCatch.Active(live), Breezes = Breezes(live),
                Gust = v.Blow, Level = v.Gusts.Level(v.Age),
            };
            Winds[v.Entry.Id] = wind;
            return wind;
        }

        // A gust's strength at a place, from whichever of the two is stronger there.
        private static double Strength(Engine.Live live, V3 at)
        {
            var w = Of(live);
            double own = w.Active ? w.Gust * Catch.WindShare(w.Own, Catch.Distance(w.Own, at)) : 0;
            return w.Breezes ? Warning.Push(own, w.Level, live.Vortex.Life.Breeze, w.Ring, at) : own;
        }

        // In reach of a wind zone, gusting or not.
        private static bool InRing(Engine.Live live, V3 at)
        {
            var w = Of(live);
            var t = w.Breezes ? w.Ring : w.Own;
            return Catch.WindShare(t, Catch.Distance(t, at)) > 0;
        }

        private static void Plan(Engine.Live live, int gust)
        {
            Seen.Clear();
            Found.Clear();
            Searches.Clear();
            _job = Jobs.Now();
            foreach (var player in Net.LocalPlayers)
                if (player.Position is Vector3 at) Searches.Enqueue(new Search { Live = live, Gust = gust, At = at });
        }

        private static void Look(Search search)
        {
            var at = search.At;
            if (!search.Cars)
            {
                search.Cars = true;
                // Only the layer loose things are on: a wide search of every layer costs too much in town.
                foreach (var c in Physics.OverlapSphere(at, Round, LayerMask.GetMask("DynamicObject"), QueryTriggerInteraction.Ignore))
                    if (c) Find(c.attachedRigidbody, null, at, search.Live, search.Gust, search.Took);
                return;
            }
            Searches.Dequeue();
            // A parked car's colliders can be off, so cars come from the game's own list.
            foreach (var v in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
                if (v && v.gameObject.activeInHierarchy && Vector3.Distance(v.transform.position, at) <= Round)
                    Find(v.GetComponent<Rigidbody>(), v, at, search.Live, search.Gust, search.Took);
            Found.Sort((x, y) => x.Distance.CompareTo(y.Distance));
            foreach (var thing in Found) Waiting.Enqueue(thing);
            Found.Clear();
        }

        private static void Find(Rigidbody body, PlayerVehicle vehicle, Vector3 player, Engine.Live live, int gust, Count took)
        {
            if (!body || body.isKinematic || Blown.ContainsKey(body.GetInstanceID()) || !Seen.Add(body.GetInstanceID())) return;
            if (!InRing(live, Plain(body.position))) return;
            var owner = vehicle ? vehicle.GetWorldDynamicObject() : body.GetComponentInParent<WorldDynamicObject>();
            if (!vehicle && body.GetComponentInParent<PlayerVehicle>()) return;
            if (!owner && !Hangs(body)) return;
            Found.Add(new Thing
            {
                Body = body, Owner = owner, Vehicle = vehicle, Live = live, Gust = gust, Took = took,
                Distance = Vector3.Distance(body.position, player),
            });
        }

        // Shop and house doors, swings and the roundabout: they hang on a joint, so they can't be lost.
        private static bool Hangs(Rigidbody body)
        {
            if (body.GetComponent<Swing>())
            {
                var seat = body.GetComponent<ActionEnterExitInteract>();
                return !seat || seat.GetControllersInVehicleCount() == 0;
            }
            return body.GetComponent<Door>() ? !body.name.Contains("Interior") : body.name.StartsWith("PGRoundAbout", StringComparison.Ordinal);
        }

        // The tornado itself drags it already.
        private static bool Dragged(Thing thing)
        {
            if (!thing.Owner || !ObjectCatch.Entries.TryGetValue(thing.Owner.GetInstanceID(), out var held)) return false;
            if (held.Air) return held.Lifted || (held.Deep && held.Pull != null);
            return held.Lifted || (held.Pull != null
                && Catch.Distance(ObjectCatch.Twister(held.Pull), Plain(thing.Body.position)) <= Catch.PullRadius(held.Kind, ObjectCatch.Twister(held.Pull)));
        }

        private static void Take(Thing thing, JobKind job, double now)
        {
            var body = thing.Body;
            var took = thing.Took;
            if (!body || body.isKinematic || Blown.ContainsKey(body.GetInstanceID())) return;
            if (!thing.Owner)
            {
                if (took.Hung >= MostHung || (!ObjectCatch.Active(thing.Live) && thing.Live.Vortex.Life.Breeze < Warning.HangFrom)) return;
                took.Hung++;
                Swung++;
                thing.Way = Way.Hang;
                Blown.Add(body.GetInstanceID(), thing);
                return;
            }
            if (thing.Owner.networkObject == null || Dragged(thing)) return;
            bool driving = thing.Vehicle && (Candidates.Occupied(thing.Vehicle) || Candidates.TrafficDriver(thing.Vehicle));
            if (thing.Vehicle ? (driving ? took.Driving >= MostDriving : took.Parked >= MostParked) : took.Loose >= MostLoose) return;
            var verdict = Candidates.Judge(thing.Owner, body, thing.Vehicle, job, now);
            // Everything the tornado may not take is left alone here too.
            if (!CatchRules.Takes(verdict) || (Tuning.Aircraft <= 0 && Aircraft.Is(thing.Vehicle)) || Candidates.Roofed(thing.Owner, body, now)) return;
            if (driving) took.Driving++;
            else if (thing.Vehicle) took.Parked++;
            else took.Loose++;
            if (verdict == Verdict.Driven) thing.Way = Aircraft.Flown(thing.Vehicle) ? Way.Fly : Way.Drive;
            else if (thing.Vehicle || body.mass > LightMass)
            {
                thing.Way = Way.Rock;
                thing.Rocks = verdict == Verdict.Traffic ? RockTraffic : thing.Vehicle ? RockParked : RockHeavy;
                Rocked++;
                if (verdict == Verdict.Car && !ObjectCatch.Holding(thing.Vehicle))
                {
                    ObjectCatch.Unpin(thing.Vehicle);
                    thing.Ours = thing.Unpinning = true;
                    thing.Frame = Time.frameCount;
                }
            }
            else thing.Way = Way.Slide;
            if (thing.Way != Way.Rock) Shoved++;
            Names?.Add($"{thing.Way} {thing.Owner.gameObject.name} {thing.Distance:F0} m off");
            Blown.Add(body.GetInstanceID(), thing);
        }

        // False once the gust is over for it.
        private static bool Blow(Thing thing, double now)
        {
            var body = thing.Body;
            var v = thing.Live.Vortex;
            if (!body || !body.gameObject.activeInHierarchy || body.isKinematic || !Blows(thing.Live)
                || v.Gusts.Index(v.Age) != thing.Gust || v.Age > v.Gusts.All[thing.Gust].Start + v.Gusts.All[thing.Gust].Length
                || Dragged(thing)) return false;
            if (thing.Unpinning)
            {
                // The pin goes at the end of the frame; still there after it, a mission or a shop holds the car.
                if (Time.frameCount <= thing.Frame) return true;
                if (ObjectCatch.Locked(thing.Vehicle)) return false;
                thing.Unpinning = false;
            }
            var t = Of(thing.Live).Own;
            var at = Plain(body.worldCenterOfMass);
            double level = Strength(thing.Live, at) * Tuning.Strength;
            if (level < Catch.LeastWind) return true;
            var way = Unity(Catch.WindWay(t, at));
            switch (thing.Way)
            {
                case Way.Slide:
                    // A little over its middle, so it tips and rolls instead of only sliding.
                    var a = Unity(Catch.Blown(way.x, way.z, Plain(body.velocity), level, -Physics.gravity.y));
                    body.AddForceAtPosition(a * body.mass, body.worldCenterOfMass + Vector3.up * 0.25f, ForceMode.Force);
                    break;
                case Way.Drive:
                    body.AddForce(way * (3f * (float)level), ForceMode.Acceleration);
                    break;
                case Way.Fly:
                    if (!Flying.Above(t, at) && Aircraft.Flown(thing.Vehicle)) Aircraft.Gust(thing.Vehicle, body, way, level, now);
                    break;
                case Way.Hang:
                    body.AddForce(way * (12f * (float)level), ForceMode.Acceleration);
                    break;
                case Way.Rock:
                    if (now < thing.NextPulse) break;
                    thing.NextPulse = now + Pulse;
                    var over = Vector3.Cross(Vector3.up, way);
                    float missing = thing.Rocks * (float)Math.Min(1, level) - Vector3.Dot(body.angularVelocity, over);
                    if (missing > 0f) body.AddTorque(over * missing, ForceMode.VelocityChange);
                    break;
            }
            return true;
        }

        private static void LetGo(Thing thing, double now)
        {
            // Taken by the tornado meanwhile: it hands the pin back itself.
            if (!thing.Ours || !thing.Vehicle || (thing.Owner && ObjectCatch.Entries.ContainsKey(thing.Owner.GetInstanceID()))) return;
            TrafficCare.Add(thing.Vehicle, false, now);
        }
    }
}
