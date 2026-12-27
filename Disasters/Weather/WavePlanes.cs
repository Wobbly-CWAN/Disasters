using System;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Weather
{
    /// <summary>A sea plane on the waves. An empty one is a boat like any other; a flown one has its speed set by the game after
    /// every physics step and is told of the flat sea only, so each rule here puts back what that loses, or aims at the wave what
    /// the game aims at the flat sea.</summary>
    internal static class WavePlanes
    {
        private const float SeekEvery = 10f;
        private static global::Water _tile;
        private static float _nextSeek;
        private static bool _noFlight;

        internal static bool Flown(WaveBoats.Boat boat) => boat.Vehicle.GetDriverPlayerController() && boat.Vehicle.IsVehicleEnabled();

        /// <summary>Whether it is on the water, by the hull's points against the wave.</summary>
        /// <param name="water">The sea at its centre of mass.</param>
        internal static bool Update(WaveBoats.Boat boat, in WavePoint water)
        {
            var body = boat.Body;
            var com = body.worldCenterOfMass;
            double surface = Sea.Level + water.Y;
            if (boat.Points == null) return boat.Afloat = com.y - surface <= 0.5 * boat.Beam + 1;
            var at = body.position;
            var turn = body.rotation;
            var centre = new V3(com.x, com.y, com.z);
            double most = double.MinValue;
            foreach (var point in boat.Points)
            {
                var p = at + turn * new Vector3((float)point.X, (float)point.Y, (float)point.Z);
                most = Math.Max(most, PlaneRules.Under(new V3(p.x, p.y, p.z), centre, surface, water.Gx, water.Gz));
            }
            return boat.Afloat = PlaneRules.Afloat(boat.Afloat, most);
        }

        /// <summary>The game is told the wave instead of the flat sea.</summary>
        internal static void Say(WaveBoats.Boat boat, in WavePoint water)
        {
            if (_noFlight) return;
            try { Tell(boat, water); }
            catch (MissingFieldException e) { Cannot(e); }
            catch (MissingMethodException e) { Cannot(e); }
        }

        /// <summary>Each physics step a flown plane is on the water.</summary>
        /// <param name="flow">The water's speed at its centre of mass.</param>
        /// <param name="mean">The water's mean speed at its hull.</param>
        internal static void Fly(WaveBoats.Boat boat, in WavePoint water, V3 flow, V3 mean, float step)
        {
            if (_noFlight) return;
            try { Push(boat, water, flow, mean, step); }
            catch (MissingFieldException e) { Cannot(e); }
            catch (MissingMethodException e) { Cannot(e); }
        }

        /// <summary>The game's own water back.</summary>
        internal static void GiveBack(WaveBoats.Boat boat)
        {
            if (!boat.Told || !boat.Vehicle || !boat.Plane || !boat.Body) return;
            boat.Told = false;
            try { Restore(boat); }
            catch (MissingFieldException e) { Cannot(e); }
            catch (MissingMethodException e) { Cannot(e); }
        }

        /// <summary>Whether it flies fast enough to take off.</summary>
        internal static bool Lifting(WaveBoats.Boat boat)
        {
            if (_noFlight) return false;
            try { return Fast(boat); }
            catch (MissingFieldException e) { Cannot(e); }
            catch (MissingMethodException e) { Cannot(e); }
            return false;
        }

        private static void Cannot(Exception e)
        {
            if (_noFlight) return;
            _noFlight = true;
            WeatherModule.Write.LogWarning("waves: a flown sea plane only floats on this game version: " + e.Message);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Fast(WaveBoats.Boat boat) => boat.Plane.currentSpeed >= boat.Plane.liftSpeed;

        // The game's own sea tile: the one the plane last met, else the middle one.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static global::Water Tile(PlayerSeaPlaneMovement plane)
        {
            if (Sea.IsSea(plane.water)) return plane.water;
            if (_tile || Time.unscaledTime < _nextSeek) return _tile;
            _nextSeek = Time.unscaledTime + SeekEvery;
            foreach (var water in Object.FindObjectsOfType<global::Water>())
            {
                var parent = water.transform.parent;
                if (!parent || parent.name != "WaterBounds") continue;
                var box = water.GetComponentInChildren<BoxCollider>();
                if (!box || Mathf.Abs(box.bounds.center.x) > box.bounds.extents.x || Mathf.Abs(box.bounds.center.z) > box.bounds.extents.z) continue;
                return _tile = water;
            }
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Tell(WaveBoats.Boat boat, in WavePoint water)
        {
            var body = boat.Body;
            var com = body.worldCenterOfMass;
            var origin = body.position;
            var tile = Tile(boat.Plane);
            boat.Told = true;
            if (tile) boat.Plane.water = boat.Afloat ? tile : null;
            boat.Plane.deepInWater = (float)PlaneRules.Under(new V3(origin.x, origin.y, origin.z), new V3(com.x, com.y, com.z),
                                                             Sea.Level + water.Y, water.Gx, water.Gz);
        }

        // Forces only: a claim's own sums read the velocity.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Push(WaveBoats.Boat boat, in WavePoint water, V3 flow, V3 mean, float step)
        {
            var body = boat.Body;
            var plane = boat.Plane;
            if (body.transform.up.y > 0f)
            {
                var level = PlaneRules.Level(BoatRules.Normal(water.Gx, water.Gz));
                body.AddTorque(new Vector3((float)level.X, (float)level.Y, (float)level.Z), ForceMode.Acceleration);
            }
            var velocity = body.velocity;
            var nose = body.transform.forward;
            var carry = PlaneRules.Carry(new V3(velocity.x, velocity.y, velocity.z), new V3(nose.x, nose.y, nose.z), plane.currentSpeed, mean);
            body.AddForce(new Vector3((float)carry.X, 0f, (float)carry.Z), ForceMode.VelocityChange);
            plane.currentSpeed += (float)(PlaneRules.Downhill(boat.SlopeAhead, water.Gx, water.Gz, Physics.gravity.magnitude) * step);
            if (plane.currentSpeed < plane.liftSpeed) return;
            double most = BoatRules.MostRise(flow.Y, velocity.x, velocity.z, flow.X, flow.Z, water.Gx, water.Gz);
            double up = PlaneRules.KeepUp(plane.GetPreviousVelocity().y, velocity.y, most);
            if (up > 0) body.AddForce(new Vector3(0f, (float)up, 0f), ForceMode.VelocityChange);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Restore(WaveBoats.Boat boat)
        {
            var plane = boat.Plane;
            var tile = Tile(plane);
            plane.water = null;
            plane.deepInWater = 0f;
            // A plane put away can't run the game's depth loop.
            if (!tile || !plane.gameObject.activeInHierarchy) return;
            var box = tile.GetComponentInChildren<BoxCollider>();
            if (!box) return;
            var body = boat.Body;
            var at = body.position;
            var turn = body.rotation;
            double low = at.y;
            if (boat.Points != null)
                foreach (var p in boat.Points)
                    low = Math.Min(low, (at + turn * new Vector3((float)p.X, (float)p.Y, (float)p.Z)).y);
            if (low < Sea.LevelAt(at.x, at.z, Sea.StepTime)) plane.OnEnteredWater(tile, box);
            else if (plane.bIsOnWater) plane.OnExitedWater(tile, box);
        }
    }
}
