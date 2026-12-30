using System;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>Finds a place to park an engine, a few candidates a frame (plan-goo-trucks 3.3).</summary>
    internal static class RoadSpot
    {
        internal sealed class Search
        {
            internal Vector3 Near;
            internal float Least, Most;
            internal bool Road;
            /// <summary>Flat under the wheels too, so that an engine stands level.</summary>
            internal bool Level;
            /// <summary>With <see cref="Level"/>: give up after this many spots that only the slope refused; 0: never.</summary>
            internal int Slopes;
            /// <summary>Also the four corners of an engine must lie on one gentle plane, whose upward is left in
            /// <see cref="Up"/>.</summary>
            internal bool Lie;
            internal Vector3 Up = Vector3.up;
            /// <summary>With <see cref="Lie"/>: from an engine's middle to its end and to its side.</summary>
            internal float HalfLong, HalfWide;
            /// <summary>Room to each side for those who get out.</summary>
            internal float CrewRoom;
            /// <summary>The way, in degrees, tried first: the others fan out from it, left and right.</summary>
            internal float Start;
            internal Func<Vector3, bool> Allowed;
            internal float[] Headings;
            /// <summary>How many candidates each test refused, in the order of <see cref="Tests"/>.</summary>
            internal readonly int[] Refused = new int[10];
            private int _ring, _angle, _heading;

            /// <summary>The next candidate, or false when all have been tried.</summary>
            internal bool Next(out Vector3 at, out float heading)
            {
                float r = Least + 6f * _ring;
                if (r > Most)
                {
                    at = default;
                    heading = 0f;
                    return false;
                }
                at = Near + Quaternion.Euler(0f, Start + TruckRules.Offset(_angle), 0f) * Vector3.forward * r;
                heading = Headings[_heading];
                if (++_heading == Headings.Length)
                {
                    _heading = 0;
                    if (++_angle == (r <= 0f ? 1 : 12))
                    {
                        _angle = 0;
                        _ring++;
                    }
                }
                return true;
            }
        }

        /// <summary>Spots refused by a drop near them, all searches, for the self-test.</summary>
        internal static int Edges;

        private static readonly string[] Tests = { "ground", "road", "place", "corners", "overhead", "room", "water", "slope", "lean", "edge" };

        /// <summary>For the log: how many candidates each test refused.</summary>
        internal static string Why(Search s)
        {
            var said = new string[Tests.Length];
            for (int i = 0; i < said.Length; i++) said[i] = Tests[i] + " " + s.Refused[i];
            return string.Join(", ", said);
        }

        /// <summary>True: found. False: there is none. Null: call again.</summary>
        internal static bool? Step(Search s, int checks, out Vector3 at, out Quaternion turn)
        {
            for (int i = 0; i < checks; i++)
            {
                if (!s.Next(out var c, out var heading))
                {
                    at = default;
                    turn = default;
                    return false;
                }
                int no = Fits(c, heading, s.Road, s.CrewRoom, s.Allowed, out var ground);
                if (no < 0 && s.Level && !Flat(ground, heading)) no = 7;
                if (no >= 0)
                {
                    s.Refused[no]++;
                    if (no == 7 && s.Slopes > 0 && s.Refused[no] >= s.Slopes)
                    {
                        at = default;
                        turn = default;
                        return false;
                    }
                    continue;
                }
                turn = Quaternion.Euler(0f, heading, 0f);
                if (s.Road)
                {
                    var right = turn * Vector3.right;
                    var from = ground;
                    int slide = TruckRules.Kerb(k => Fits(from + right * k, heading, true, s.CrewRoom, s.Allowed, out _) < 0, 5);
                    if (slide != 0 && Fits(from + right * slide, heading, true, s.CrewRoom, s.Allowed, out var kerb) < 0
                        && (!s.Level || Flat(kerb, heading))) ground = kerb;
                }
                if (s.Lie)
                {
                    int lies = !Lies(s, ground, turn) ? 8 : AtEdge(s, ground, turn) ? 9 : -1;
                    if (lies >= 0)
                    {
                        s.Refused[lies]++;
                        if (lies == 9) Edges++;
                        continue;
                    }
                }
                at = ground;
                return true;
            }
            at = default;
            turn = default;
            return null;
        }

        // Under 8 degrees at the middle and where the four wheels come down.
        private const float LevelNormal = 0.9903f;

        private static bool Flat(Vector3 ground, float heading)
        {
            if (!Down(ground, out var middle) || middle.normal.y <= LevelNormal) return false;
            var turn = Quaternion.Euler(0f, heading, 0f);
            Vector3 forward = turn * Vector3.forward * 3f, right = turn * Vector3.right * 1.2f;
            for (int i = 0; i < 4; i++)
            {
                var wheel = ground + (i < 2 ? forward : -forward) + (i % 2 == 0 ? right : -right);
                if (!Down(wheel, out var there) || there.normal.y <= LevelNormal || Mathf.Abs(there.point.y - ground.y) > 0.25f) return false;
            }
            return true;
        }

        private static readonly float[] Heights = new float[4];

        private static readonly float[] Ring = new float[8];

        // A drop near the engine: a bridge, a roof, a terrace.
        private static bool AtEdge(Search s, Vector3 ground, Quaternion turn)
        {
            Vector3 forward = turn * Vector3.forward * (s.HalfLong + 2f), right = turn * Vector3.right * (s.HalfWide + 2f);
            for (int i = 0; i < Ring.Length; i++)
            {
                float a = i * Mathf.PI / 4f;
                var point = ground + forward * Mathf.Cos(a) + right * Mathf.Sin(a);
                Ring[i] = Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out var hit, 4f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                    ? hit.point.y - ground.y : float.NaN;
            }
            return TruckRules.Edge(Ring);
        }

        private static bool Lies(Search s, Vector3 ground, Quaternion turn)
        {
            Vector3 forward = turn * Vector3.forward, right = turn * Vector3.right;
            for (int i = 0; i < 4; i++)
            {
                var corner = ground + forward * (i < 2 ? s.HalfLong : -s.HalfLong) + right * (i % 2 == 0 ? s.HalfWide : -s.HalfWide);
                if (!Physics.Raycast(corner + Vector3.up * 2f, Vector3.down, out var hit, 4f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
                    return false;
                Heights[i] = hit.point.y - ground.y;
                if (Mathf.Abs(Heights[i]) > TruckRules.LeanStep) return false;
            }
            double lean = TruckRules.Lean(Heights[0], Heights[1], Heights[2], Heights[3], 2 * s.HalfLong, 2 * s.HalfWide, out var along,
                                          out var across, out var off);
            if (lean > TruckRules.LeanMost || off > TruckRules.LeanOff) return false;
            s.Up = (Vector3.up - forward * (float)along - right * (float)across).normalized;
            return true;
        }

        // Cheapest first. -1: it fits; else the test that refused it.
        private static int Fits(Vector3 c, float heading, bool road, float crewRoom, Func<Vector3, bool> allowed, out Vector3 ground)
        {
            ground = default;
            if (!Puddles.Ground(c) || !Down(c, out var hit) || hit.normal.y <= 0.98f) return 0;
            ground = hit.point;
            int roads = road ? LayerMask.NameToLayer("Road") : -1;
            if (road && hit.collider.gameObject.layer != roads) return 1;
            if (!allowed(ground)) return 2;
            var turn = Quaternion.Euler(0f, heading, 0f);
            Vector3 forward = turn * Vector3.forward, right = turn * Vector3.right;
            for (int i = 0; i < 4; i++)
            {
                var corner = ground + (i < 2 ? forward * (i == 0 ? 4.2f : -4.2f) : right * (i == 2 ? 1.3f : -1.3f));
                if (!Down(corner, out var there) || there.normal.y <= 0.98f || Mathf.Abs(there.point.y - ground.y) > 0.25f
                    || road && there.collider.gameObject.layer != roads) return 3;
            }
            if (Physics.Raycast(ground + Vector3.up * 3.5f, Vector3.up, 60f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) return 4;
            var half = new Vector3((float)TruckRules.TruckWide / 2f + crewRoom, 1.5f, (float)TruckRules.TruckLong / 2f);
            if (Physics.CheckBox(ground + Vector3.up * 1.9f, half, turn, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return 5;
            return Weather.ModSea.Water(ground.x, ground.z) <= 0.05 ? -1 : 6;
        }

        private static bool Down(Vector3 at, out RaycastHit hit) =>
            Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out hit, 6f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore);
    }
}
