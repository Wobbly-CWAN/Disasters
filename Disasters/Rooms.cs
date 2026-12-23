using System;
using System.Collections.Generic;
using System.Diagnostics;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Keeps the storm out of buildings: finds the rooms round each camera (<see cref="RoomField"/>) and tells the
    /// look of the tornado where they are. Look only, on every player's own PC.</summary>
    internal static class Rooms
    {
        private const float EnterAt = 0.5f, LeaveAt = 0.35f;
        private const double NearBeyond = 60;

        private static readonly List<RoomEye> Eyes = new List<RoomEye>();
        private static readonly List<RoomCell> Lifting = new List<RoomCell>();
        private static readonly Stopwatch Watch = new Stopwatch();
        // By local player: is the camera in a room, and 0 to 1, eased, how far.
        private static readonly Dictionary<int, bool> Inside = new Dictionary<int, bool>();
        private static readonly Dictionary<int, float> Deep = new Dictionary<int, float>();
        private static RoomField _field;
        private static bool _broken, _logged, _anyInside, _cellsRead;
        private static int _solid, _road, _terrain;

        /// <summary>Switched on, and working.</summary>
        internal static bool On => !_broken && Tuning.Rooms >= 0.5;
        /// <summary>The length of this frame, for what moves toward the rooms.</summary>
        internal static float Seconds { get; private set; }

        /// <summary>For the self-test: tiles held, tiles and rays read since it last started, this frame's cost.</summary>
        internal static int Tiles => _field?.Held ?? 0;
        internal static int TilesRead => _field?.TilesRead ?? 0;
        internal static long Rays => _field?.Rays ?? 0;
        internal static double Milliseconds => Watch.Elapsed.TotalMilliseconds;
        /// <summary>Test only: leave the puffs, or the funnel, as they are.</summary>
        internal static bool NoShrink, NoLift;
        /// <summary>Test only: lift every part this far, in metres.</summary>
        internal static double? Forced;

        internal static void Tick(float seconds)
        {
            Seconds = seconds;
            Watch.Reset();
            _cellsRead = false;
            if (_broken) return;
            try
            {
                Watch.Start();
                Step(seconds);
                Watch.Stop();
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogError($"Keeping the storm out of buildings stopped after an error: {e}");
                End();
            }
        }

        private static bool Wanted()
        {
            if (!On) return false;
            if (Engine.Vortexes.Count > 0) return true;
            foreach (var view in NearView.Views.Values)
                if (view.Dark > 0) return true;
            return false;
        }

        private static void Step(float seconds)
        {
            if (!Wanted())
            {
                End();
                return;
            }
            if (_field == null)
            {
                _field = new RoomField(Down, Up);
                _solid = Ground.Solid;
                _road = LayerMask.NameToLayer("Road");
                _terrain = LayerMask.NameToLayer("Terrain");
            }
            Eyes.Clear();
            _anyInside = false;
            foreach (var camera in ModCameras.All)
            {
                if (!camera.IsValid || !camera.Camera.isActiveAndEnabled) continue;
                var at = camera.Camera.transform.position;
                int player = camera.LocalPlayerId;
                double share = _field.Share(at.x, at.y, at.z);
                Inside.TryGetValue(player, out var inside);
                Inside[player] = inside = inside ? share > LeaveAt : share >= EnterAt;
                Deep.TryGetValue(player, out var deep);
                Deep[player] = Mathf.MoveTowards(deep, (float)LifeCurve.S(0.4, 1, share), 2f * seconds);
                _anyInside |= inside;
                Eyes.Add(new RoomEye { X = at.x, Y = at.y, Z = at.z, Inside = inside, Near = Near(at) });
            }
            bool back = Physics.queriesHitBackfaces;
            if (!_logged)
            {
                _logged = true;
                Plugin.Write.LogInfo($"rooms: queriesHitBackfaces {back}");
            }
            // A ray from inside something must not hit it on the way out.
            if (back) Physics.queriesHitBackfaces = false;
            try { _field.Read(Eyes, Time.unscaledTime); }
            finally
            {
                if (back) Physics.queriesHitBackfaces = true;
            }
        }

        private static bool Near(Vector3 eye)
        {
            foreach (var live in Engine.Vortexes)
            {
                var v = live.Vortex;
                if (new Vector2(eye.x - v.Foot.x, eye.z - v.Foot.z).magnitude < 2 * v.Entry.Plan.Height + NearBeyond) return true;
            }
            return false;
        }

        internal static void End()
        {
            _field = null;
            _anyInside = false;
            _cellsRead = false;
            Eyes.Clear();
            Lifting.Clear();
            Inside.Clear();
            Deep.Clear();
        }

        private static bool Down(double x, double y, double z, double least, out double height, out bool roof)
        {
            height = 0;
            roof = false;
            if (!Physics.Raycast(new Vector3((float)x, (float)y, (float)z), Vector3.down, out var hit, (float)(y - least), _solid,
                                 QueryTriggerInteraction.Ignore)) return false;
            height = hit.point.y;
            var collider = hit.collider;
            int layer = collider.gameObject.layer;
            roof = layer != _road && layer != _terrain && !collider.attachedRigidbody;
            return true;
        }

        private static double Up(double x, double y, double z, double most) =>
            Physics.Raycast(new Vector3((float)x, (float)y, (float)z), Vector3.up, out var hit, (float)(most - y), _solid,
                            QueryTriggerInteraction.Ignore) ? hit.point.y : most;

        /// <summary>What is left of a puff's size there: 1 away from rooms, 0 in one. A camera indoors gets the tighter
        /// edge.</summary>
        internal static float Fit(Vector3 at, float radius)
        {
            if (_field == null || !On || NoShrink || radius <= 0) return 1;
            double distance = _field.Distance(at.x, at.y, at.z, radius);
            return (float)RoomField.Fit(distance, radius, _anyInside ? 0.3 : 1.5);
        }

        /// <summary>0 to 1: how far this player's camera is in a room.</summary>
        internal static float Indoors(int localPlayerId) =>
            On && Deep.TryGetValue(localPlayerId, out var deep) ? deep : 0f;

        /// <summary>How high over its foot, in metres, a part has to end to be over the rooms it crosses; 0 when it crosses
        /// none near a camera.</summary>
        internal static double Lift(int part, Vector3 foot, double unit, double up, double width)
        {
            if (_field == null || !On || NoLift) return 0;
            if (Forced.HasValue) return Forced.Value;
            Watch.Start();
            if (!_cellsRead)
            {
                _field.Cells(Eyes, Lifting);
                _cellsRead = true;
            }
            double highest = PartReach.Crossed(part, Lifting, foot.x, foot.y, foot.z, unit, width, up);
            Watch.Stop();
            return highest;
        }

        /// <summary>For the self-test: in a room, of the 9 points round this camera position.</summary>
        internal static double Share(Vector3 at) => _field?.Share(at.x, at.y, at.z) ?? 0;

        /// <summary>For the self-test: in a room.</summary>
        internal static bool Within(Vector3 at) => _field != null && _field.Within(at.x, at.y, at.z);
    }
}
