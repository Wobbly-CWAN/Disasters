using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The local players in vehicles (fix-10), from where they are from one look to the next. The host's.</summary>
    internal static class GooDrivers
    {
        internal struct Car
        {
            internal Vector3 At, Way;
            internal float Pace;
            /// <summary>Null: a passenger, or in something that is no car.</summary>
            internal PlayerVehicle Vehicle;
        }

        internal static readonly List<Car> Cars = new List<Car>();

        private sealed class Seen
        {
            internal Vector3 At, Way;
            internal float Time, NextAsk;
            internal int Frame;
            internal PlayerVehicle Vehicle;
            /// <summary>The paces of the last half second.</summary>
            internal readonly List<(float At, float Pace)> Paces = new List<(float, float)>();
        }

        private static readonly Dictionary<uint, Seen> Players = new Dictionary<uint, Seen>();
        private static readonly List<uint> Out = new List<uint>();
        private static int _frame = -1;
        private static bool _broken;

        /// <summary>Once a frame, however often asked.</summary>
        internal static void Tick()
        {
            if (_broken || Time.frameCount == _frame) return;
            _frame = Time.frameCount;
            try { Look(Time.time); }
            catch (Exception e)
            {
                _broken = true;
                Cars.Clear();
                Plugin.Write.LogWarning("the goo crews don't look out for cars: " + e);
            }
        }

        private static void Look(float now)
        {
            Cars.Clear();
            var players = Net.LocalPlayers;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                if (player.IsSeated != true || !player.Position.HasValue) continue;
                var at = player.Position.Value;
                if (!Players.TryGetValue(player.NetworkId, out var seen))
                    Players[player.NetworkId] = seen = new Seen { At = at, Time = now };
                seen.Frame = _frame;
                float gone = now - seen.Time;
                if (gone >= 0.1f)
                {
                    var move = at - seen.At;
                    move.y = 0f;
                    float pace = move.magnitude / gone;
                    // A jump, no drive: what was seen before says nothing.
                    if (pace > 80f) seen.Paces.Clear();
                    else
                    {
                        seen.Paces.Add((now, pace));
                        if (pace >= 1f) seen.Way = move.normalized;
                    }
                    seen.At = at;
                    seen.Time = now;
                }
                // Braking must not open the cone at once: the highest of the last half second.
                float most = 0f;
                for (int k = seen.Paces.Count - 1; k >= 0; k--)
                    if (k < seen.Paces.Count - 1 && now - seen.Paces[k].At >= 0.5f) seen.Paces.RemoveAt(k);
                    else most = Mathf.Max(most, seen.Paces[k].Pace);
                if (now >= seen.NextAsk)
                {
                    seen.NextAsk = now + 0.25f;
                    seen.Vehicle = GooTouch.Driven(player);
                }
                Cars.Add(new Car { At = at, Way = seen.Way, Pace = most, Vehicle = seen.Vehicle ? seen.Vehicle : null });
            }
            Out.Clear();
            foreach (var pair in Players)
                if (pair.Value.Frame != _frame) Out.Add(pair.Key);
            for (int i = 0; i < Out.Count; i++) Players.Remove(Out[i]);
        }

        /// <summary>A place where some driver is about to be.</summary>
        internal static bool InPath(Vector3 at)
        {
            for (int i = 0; i < Cars.Count; i++)
                if (DriveRules.InPath(at.x - Cars[i].At.x, at.z - Cars[i].At.z, Cars[i].Way.x, Cars[i].Way.z, Cars[i].Pace))
                    return true;
            return false;
        }

        /// <summary>The fastest car's pace; -1: nobody is in one.</summary>
        internal static float Fastest()
        {
            float most = -1f;
            for (int i = 0; i < Cars.Count; i++) most = Mathf.Max(most, Cars[i].Pace);
            return most;
        }

        internal static void Forget()
        {
            Cars.Clear();
            Players.Clear();
            _frame = -1;
            _broken = false;
        }
    }
}
