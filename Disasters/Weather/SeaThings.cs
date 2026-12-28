using System;
using System.Collections.Generic;
using System.Diagnostics;
using ModdingToolkit;
using NWH.DWP2.WaterData;
using NWH.DWP2.WaterObjects;
using UnityEngine;

namespace Disasters.Weather
{
    /// <summary>Loose things that float: the game holds them at the flat level and switches their floats off on a crest, so near
    /// the players they get our water.</summary>
    internal static class SeaThings
    {
        private const float ScanEvery = 0.5f;
        private const double Carried = 1.0, Most = 0.5;   // 1/s, g

        internal sealed class Thing
        {
            internal DynamicObject Object;
            internal Rigidbody Body;
            internal WaterObject[] Floats;
            internal WaterDataProvider Water;
        }

        private static readonly Dictionary<int, Thing> Held = new Dictionary<int, Thing>();
        private static readonly Dictionary<int, (DynamicObject Object, Rigidbody Body, WaterObject[] Floats)> Seen =
            new Dictionary<int, (DynamicObject, Rigidbody, WaterObject[])>();
        private static readonly List<(float Distance, int Id)> Found = new List<(float, int)>();
        private static readonly HashSet<int> Chosen = new HashSet<int>();
        private static readonly List<int> Gone = new List<int>();
        private static Collider[] _near;
        private static float _nextScan;

        internal static IEnumerable<Thing> All => Held.Values;
        internal static int Count => Held.Count;

        /// <summary>What the steps have taken, for the self-test.</summary>
        internal static double StepMs { get; private set; }
        internal static int Steps { get; private set; }

        /// <summary>In the physics step, with waves up.</summary>
        internal static void Step()
        {
            long began = Stopwatch.GetTimestamp();
            if (Time.fixedTime >= _nextScan) Scan();
            Gone.Clear();
            foreach (var pair in Held)
            {
                var thing = pair.Value;
                if (!thing.Object || !thing.Body || !thing.Object.gameObject.activeInHierarchy) Gone.Add(pair.Key);
                else if (!Move(thing)) Gone.Add(pair.Key);
            }
            foreach (int id in Gone) Release(id);
            StepMs += (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency;
            Steps++;
        }

        private static bool Move(Thing thing)
        {
            var body = thing.Body;
            var at = body.position;
            if (Sea.IsDry(at)) return false;
            var sea = WaveField.Shape;
            Sea.At(at.x, at.z, Sea.StepTime, null, out var water);
            double surface = Sea.Level + water.Y;
#if NET6_0_OR_GREATER
            thing.Water.transform.position = new Vector3(at.x, (float)surface, at.z);
#endif
            if (at.y < surface + 1)
                foreach (var part in thing.Floats)
                    if (part) part.enabled = true;
            if (!SeaWater.Keep(thing.Floats, thing.Water, at, out _)) return false;
            if (at.y >= surface || body.isKinematic || thing.Object.HasGrabbers() || ModPhysics.IsClaimed(body)) return true;
            var speed = body.velocity;
            var flow = BoatRules.Flow(water, surface - at.y, sea.Height, sea.CrestSpeed, speed.z) + Sea.Sweep(at.x, at.z);
            var push = (new V3(flow.X - speed.x, 0, flow.Z - speed.z) * Carried).Clamped(Most * Physics.gravity.magnitude);
            body.AddForce(new Vector3((float)push.X, 0f, (float)push.Z), ForceMode.Acceleration);
            return true;
        }

        private static void Scan()
        {
            _nextScan = Time.fixedTime + ScanEvery;
            if (_near == null) _near = new Collider[512];
            Found.Clear();
            Seen.Clear();
            int mask = LayerMask.GetMask("DynamicObject");
            foreach (var (_, _, _, player) in WaveBoats.Players)
            {
                int count = SeaTouch.Sphere(player, ThingRules.Reach, _near, mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var body = _near[i] ? _near[i].attachedRigidbody : null;
                    if (!body || body.isKinematic) continue;
                    var at = body.position;
                    // On the sand the run-up reaches past the still water.
                    if (Sea.Depth(at.x, at.z) <= 0 && (Tuning.WaveShore <= 0 || ShoreMap.Off(at.x, at.z) > 18)
                        || !ThingRules.Near(at.y, Sea.Surface(at.x, at.z, Sea.StepTime))) continue;
                    var thing = body.GetComponentInParent<DynamicObject>();
                    // Boats are looked after as boats.
                    if (!thing || body.GetComponentInParent<PlayerVehicle>()) continue;
                    int id = thing.GetInstanceID();
                    float away = Vector3.Distance(at, player);
                    int known = Found.FindIndex(f => f.Id == id);
                    if (known >= 0)
                    {
                        if (away < Found[known].Distance) Found[known] = (away, id);
                        continue;
                    }
                    WaterObject[] floats;
                    if (Held.TryGetValue(id, out var held)) floats = held.Floats;
                    else
                    {
                        floats = thing.GetComponentsInChildren<WaterObject>();
                        if (floats.Length == 0 || InOtherWater(floats, at)) continue;
                    }
                    Found.Add((away, id));
                    Seen[id] = (thing, body, floats);
                }
            }
            ThingRules.Choose(Found, Chosen);
            Gone.Clear();
            foreach (int id in Held.Keys)
                if (!Chosen.Contains(id)) Gone.Add(id);
            foreach (int id in Gone) Release(id);
            foreach (int id in Chosen)
                if (!Held.ContainsKey(id)) Take(id);
        }

        private static bool InOtherWater(WaterObject[] floats, Vector3 at)
        {
            foreach (var part in floats)
                if (part && SeaWater.Elsewhere(part.CurrentWaterDataProvider, at)) return true;
            return false;
        }

        private static void Take(int id)
        {
            var (thing, body, floats) = Seen[id];
            var held = new Thing { Object = thing, Body = body, Floats = floats, Water = SeaWater.Make() };
            SeaWater.Enter(floats, held.Water);
            Held[id] = held;
        }

        private static void Release(int id)
        {
            var thing = Held[id];
            Held.Remove(id);
            SeaWater.Exit(thing.Floats, thing.Water);
            // As the game has them: on in its flat water, off out of it.
            if (thing.Body)
                foreach (var part in thing.Floats)
                    if (part) part.enabled = thing.Body.position.y < Sea.Level + 0.5;
            SeaWater.Free(thing.Water);
        }

        /// <summary>Every thing let go. Safe to call twice.</summary>
        internal static void ReleaseAll()
        {
            Gone.Clear();
            Gone.AddRange(Held.Keys);
            foreach (int id in Gone)
            {
                try { Release(id); }
                catch (Exception e) { WeatherModule.Write.LogError($"waves: a floating thing wasn't put back: {e}"); }
            }
            Held.Clear();
            Seen.Clear();
            _nextScan = 0f;
        }
    }
}
