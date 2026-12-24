#if !NET6_0_OR_GREATER
using System;
using System.Diagnostics;
using NWH.DWP2.WaterData;
using NWH.DWP2.WaterObjects;
using Unity.Collections;
using UnityEngine;

namespace Disasters.Weather
{
    /// <summary>Tells a hull the wave's height, water speed and surface direction at each of its points, so the game's own
    /// floats do the rest. One for all boats. Not on Game Pass: a class with these overrides can't be injected there.</summary>
    internal sealed class WaveWater : FlatWaterDataProvider
    {
        // The last float's points: the game asks for heights, flows and normals right after each other.
        private static WavePoint[] _points = new WavePoint[256];
        private static V3[] _flows = new V3[256];
        private static WaterObject _for;

        public override bool SupportsWaterHeightQueries() => true;
        public override bool SupportsWaterFlowQueries() => true;
        public override bool SupportsWaterNormalQueries() => true;

        public override void GetWaterHeights(WaterObject boat, ref NativeArray<Vector3> points, ref NativeArray<float> heights)
        {
            int n = heights.Length;
            try
            {
                long started = Stopwatch.GetTimestamp();
                var held = WaveBoats.Of(boat.targetRigidbody);
                var sea = WaveField.Shape;
                double t = Sea.StepTime;
                // One point is the game's own question, about the engine.
                if (n == 1)
                {
                    var p = points[0];
                    sea.At(p.x, p.z, t, SeaDepth.At(p.x, p.z), held?.Feels, out var one);
                    heights[0] = (float)(Sea.Level + one.Y);
                }
                else Meet(boat, held, sea, t, ref points, ref heights);
                WaveBoats.Spent(Stopwatch.GetTimestamp() - started);
            }
            catch (Exception e)
            {
                _for = null;
                Sea.Fail(e);
                for (int i = 0; i < n; i++) heights[i] = (float)Sea.Level;
            }
        }

        private static void Meet(WaterObject boat, WaveBoats.Boat held, SeaShape sea, double t, ref NativeArray<Vector3> points,
                                 ref NativeArray<float> heights)
        {
            int n = heights.Length;
            if (_points.Length < n)
            {
                _points = new WavePoint[n];
                _flows = new V3[n];
            }
            var body = boat.targetRigidbody;
            var com = body.worldCenterOfMass;
            double along = body.velocity.z;
            var at = body.position;
            var up = body.transform.up;
            // The floats' points also count toward the boat's mean, unless our own lift carries it.
            bool counted = held != null && !held.Lifting, atCentre = false;
            var centre = default(WavePoint);
            for (int i = 0; i < n; i++)
            {
                var p = i < points.Length ? points[i] : default;
                // The points are last step's, and all zero the first time.
                bool none = p.x == 0f && p.y == 0f && p.z == 0f;
                if (none)
                {
                    if (!atCentre) sea.At(com.x, com.z, t, SeaDepth.At(com.x, com.z), held?.Feels, out centre);
                    atCentre = true;
                    _points[i] = centre;
                }
                else sea.At(p.x, p.z, t, SeaDepth.At(p.x, p.z), held?.Feels, out _points[i]);
                double under = Sea.Level + _points[i].Y - (none ? com.y : p.y);
                _flows[i] = BoatRules.Flow(_points[i], under, sea.Height, sea.CrestSpeed, along);
                heights[i] = (float)(Sea.Level + _points[i].Y);
                if (!counted || none) continue;
                held.Sum += _flows[i];
                held.Summed++;
                if (under > 0)
                {
                    held.Wet++;
                    double local = (p.x - at.x) * up.x + (p.y - at.y) * up.y + (p.z - at.z) * up.z;
                    if (local > held.TopY) held.Deck = Math.Max(held.Deck, under);
                }
            }
            _for = boat;
        }

        public override void GetWaterFlows(WaterObject boat, ref NativeArray<Vector3> points, ref NativeArray<Vector3> flows)
        {
            bool ours = boat == _for;
            for (int i = 0, n = flows.Length; i < n; i++)
            {
                var f = ours && i < _flows.Length ? _flows[i] : default;
                flows[i] = new Vector3((float)f.X, (float)f.Y, (float)f.Z);
            }
        }

        public override void GetWaterNormals(WaterObject boat, ref NativeArray<Vector3> points, ref NativeArray<Vector3> normals)
        {
            bool ours = boat == _for;
            for (int i = 0, n = normals.Length; i < n; i++)
            {
                var up = ours && i < _points.Length ? BoatRules.Normal(_points[i].Gx, _points[i].Gz) : new V3(0, 1, 0);
                normals[i] = new Vector3((float)up.X, (float)up.Y, (float)up.Z);
            }
        }
    }
}
#endif
