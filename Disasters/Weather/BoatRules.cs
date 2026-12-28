using System;

namespace Disasters.Weather
{
    /// <summary>What the waves do to a boat beyond the game's own buoyancy, without the game: what it feels of the water, our own
    /// lift, its damping and climb limit and the righting. All directions as the game has them (left-handed, y up).</summary>
    internal static class BoatRules
    {
        internal const double LiftSpin = 1, RightSpin = 1.2;
        internal const double PitchDamp = 2.5, HighWeight = 0.30, HitForce = 6, MostHit = 2;   // 1/s, m, slam coefficient, g
        /// <summary>The sea's heights, in metres, between which the raised weight and the pitch damping come in.</summary>
        private const double RoughFrom = 1, RoughFull = 6;

        /// <summary>How much of the raised weight and the pitch damping a boat gets, 0 to 1, from the sea's height where it is.
        /// 0 up to 1 m, so that in calm water it handles as in the unmodded game.</summary>
        /// <param name="height">The sea's height.</param>
        /// <param name="depth">The water's depth at the boat: the waves are less near the shore.</param>
        /// <param name="open">How open to the sea the place is.</param>
        internal static double Rough(double height, double depth, double open) =>
            SeaShape.Smooth(RoughFrom, RoughFull, height * WaveField.Fade(depth, height, open));

        /// <summary>The same for waves this high where the boat is.</summary>
        internal static double Felt(double high) => SeaShape.Smooth(RoughFrom, RoughFull, high);

        /// <summary>The torque of a boat's weight sitting <paramref name="higher"/> metres further up its own axis. The body's
        /// centre of mass stays where it is, so there is nothing to put back.</summary>
        internal static V3 WeightTurn(V3 up, double mass, double gravity, double higher) =>
            Cross(up * higher, new V3(0, -gravity * mass, 0));

        /// <summary>The angular acceleration that damps a hull's nodding.</summary>
        /// <param name="side">The boat's right.</param>
        /// <param name="turning">Its angular velocity against the water surface's.</param>
        internal static V3 PitchTurn(V3 side, V3 turning, double rough) => side * (-PitchDamp * rough * Dot(turning, side));

        internal const double TurnAcross = 0.7;   // added mass across the hull less that along it, over the boat's mass

        /// <summary>The torque about its own up axis that turns a drifting hull side-on to the water running past it, in Nm.</summary>
        /// <param name="across">The water's speed against the boat's, along the boat's right, m/s.</param>
        /// <param name="along">The same along its bow.</param>
        internal static double AcrossTurn(double across, double along, double mass) => -TurnAcross * mass * across * along;

        /// <summary>How blunt a hull is to water from 13 directions, every 15 degrees from the bow (0) to the stern (180): the mean
        /// squared cosine over the area it shows.</summary>
        internal static double[] Blunt(V3[] points, int[] triangles)
        {
            var blunt = new double[13];
            for (int a = 0; a < 13; a++)
            {
                double turn = a * Math.PI / 12, sum = 0, area = 0;
                var flow = new V3(Math.Sin(turn), 0, -Math.Cos(turn));
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    V3 p = points[triangles[t]];
                    var n = Cross(points[triangles[t + 1]] - p, points[triangles[t + 2]] - p);
                    double size = n.Length;
                    if (size < 1e-9) continue;
                    double facing = Math.Max(0, -Dot(n, flow) / size);
                    sum += size * facing * facing * facing;
                    area += size * facing;
                }
                blunt[a] = area > 1e-9 ? sum / area : 0;
            }
            return blunt;
        }

        /// <summary>What white water does to a third of a hull: an acceleration the way the crest runs, never more than 2/3 g.</summary>
        /// <param name="deep">How deep the hull's side stands in the layer of white water, in metres.</param>
        /// <param name="sideways">The boat's right along the waves' direction, -1 to 1.</param>
        /// <param name="ahead">Its bow along the same.</param>
        internal static double Hit(double white, double deep, double crest, double along, double[] blunt, double length, double beam,
                                   double sideways, double ahead)
        {
            double speed = Math.Max(0, crest - along);
            if (white <= 0.01 || deep <= 0 || speed <= 0) return 0;
            double at = Math.Atan2(Math.Abs(sideways), -ahead) * 12 / Math.PI;
            int i = Math.Min(11, (int)at);
            double shape = blunt[i] + (blunt[i + 1] - blunt[i]) * (at - i);
            double face = length * Math.Abs(sideways) + beam * Math.Abs(ahead);
            double push = 0.5 * HitForce * shape * deep * speed * speed * face / (length * beam * 0.25 * beam) * white / 3;
            return Math.Min(push, MostHit * SeaShape.Gravity / 3);
        }

        /// <summary>The height at which the upright hull, a closed mesh, holds <paramref name="mass"/>.</summary>
        /// <param name="density">The water's, times the hull's buoyancy coefficient.</param>
        internal static double Waterline(V3[] points, int[] triangles, double mass, double density)
        {
            double low = double.MaxValue, high = double.MinValue;
            foreach (var p in points)
            {
                low = Math.Min(low, p.Y);
                high = Math.Max(high, p.Y);
            }
            for (int i = 0; i < 30; i++)
            {
                double y = (low + high) / 2;
                if (Under(points, triangles, y) * density < mass) low = y; else high = y;
            }
            return (low + high) / 2;
        }

        // The volume under a level: each triangle cut there, against a point on the level, so the cut face adds nothing.
        private static double Under(V3[] points, int[] triangles, double level)
        {
            var cut = new V3[4];
            var from = new V3(0, level, 0);
            double sum = 0;
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int n = 0;
                for (int k = 0; k < 3; k++)
                {
                    V3 a = points[triangles[t + k]], b = points[triangles[t + (k + 1) % 3]];
                    if (a.Y <= level) cut[n++] = a;
                    if (a.Y <= level != b.Y <= level) cut[n++] = a + (b - a) * ((level - a.Y) / (b.Y - a.Y));
                }
                for (int k = 1; k + 1 < n; k++) sum += Dot(cut[0] - from, Cross(cut[k] - from, cut[k + 1] - from));
            }
            return Math.Abs(sum) / 6;
        }

        /// <summary>The upward acceleration at one of the four corners.</summary>
        /// <param name="depth">The water's height over the point.</param>
        internal static double Lift(double depth, double draft, double pointSpeed, double waterSpeed, double gravity)
        {
            if (depth <= -draft) return 0;
            double sunk = 1 + depth / draft;
            double up = gravity / 4 * Clamp(sunk, 0, 2.5) - 0.75 * Clamp(sunk, 0, 1) * (pointSpeed - waterSpeed);
            return Clamp(up, -gravity / 4, gravity);
        }

        /// <summary>An empty boat this far from every player stops travelling and only rides up and down, so it drifts no farther.</summary>
        internal static bool Moored(bool was, double away, bool aboard) => !aboard && away > (was ? 120 : 150);

        /// <summary>The line an anchored boat hangs on is slack for this many metres.</summary>
        internal static double Slack(double length) => 8 + 0.3 * length;

        /// <summary>The farthest a boat gets from its anchor, in metres: past it the anchor drags along.</summary>
        internal const double AnchorReach = 60;

        /// <summary>What the line pulls with toward the anchor, in m/s², 0 to 8; nothing while it is slack.</summary>
        /// <param name="past">Metres past the slack.</param>
        /// <param name="away">The speed away from the anchor.</param>
        internal static double AnchorPull(double past, double away) => past > 0 ? Clamp(0.4 * past + 0.8 * away, 0, 8) : 0;

        /// <summary>Where the anchor is once the boat is at <paramref name="at"/>: it follows one that got too far.</summary>
        internal static V3 Dragged(V3 anchor, V3 at)
        {
            double x = anchor.X - at.X, z = anchor.Z - at.Z, far = Math.Sqrt(x * x + z * z);
            return far <= AnchorReach ? anchor : new V3(at.X + x * AnchorReach / far, anchor.Y, at.Z + z * AnchorReach / far);
        }

        internal static double Clamp(double v, double least, double most) => v < least ? least : v > most ? most : v;

        internal static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        internal static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        /// <summary>How heavy a boat feels, 0 to 1, from its hull. The game's masses don't follow size.</summary>
        internal static double Heavy(double length, double beam, double weight) =>
            Math.Pow(Math.Min(1, weight * Clamp((Math.Sqrt(length * beam) - 9) / 13, 0, 1)), 0.6);

        /// <summary>A boat's factor for one wave's height: pressure under a wave fades with depth, so a deep hull feels short waves
        /// less.</summary>
        /// <param name="k">The wave's number, per metre.</param>
        internal static double Less(double k, double beam, double weight) => Math.Exp(-k * 0.25 * beam * weight);

        /// <summary>The water's speed at a point of a hull. White water moves with the crest, and never brakes a boat that is
        /// faster than it. Water that moves sideways along a slope also rises or sinks with it; without this it streams up
        /// through its own surface and throws boats.</summary>
        /// <param name="p">The sea at the point's place.</param>
        /// <param name="under">The point's depth under the surface, 0 above it.</param>
        /// <param name="height">The sea's height.</param>
        /// <param name="crest">The speed of its crests.</param>
        /// <param name="along">The boat's speed along +z, the way the waves run.</param>
        internal static V3 Flow(in WavePoint p, double under, double height, double crest, double along)
        {
            double white = p.White > 0 ? p.White * Math.Exp(-Math.Max(0, under) / (0.15 * height)) : 0;
            double x = p.Ux * (1 - white), z = p.Uz + white * (Math.Max(crest, along) - p.Uz);
            return new V3(x, p.Uy + x * p.Gx + z * p.Gz, z);
        }

        /// <summary>The most a boat may rise, in m/s: with the water and by its own speed up the slope, but never thrown.</summary>
        internal static double MostRise(double uy, double vx, double vz, double ux, double uz, double gx, double gz) =>
            Math.Min(Math.Max(0, uy + (vx - ux) * gx + (vz - uz) * gz), 6 + Math.Max(0, uy)) + 1.5;

        /// <summary>The most a boat carried by a surge's front keeps of the front's pace.</summary>
        private const double CarriedPace = 0.4;
        /// <summary>And never more than this, m/s: what it was with a front of 48 m/s.</summary>
        private const double CarriedMost = 19;
        private static readonly double CarriedSlope = Math.Tan(30 * Math.PI / 180);

        /// <summary>The velocity of a boat that a surge's front carries: it rises with the water, which floats can't follow
        /// there, and never runs away with the front.</summary>
        /// <param name="y">Its centre's height.</param>
        /// <param name="surface">The water's there.</param>
        /// <param name="ride">How far over the water its centre floats.</param>
        /// <param name="dx">The way the front runs.</param>
        /// <param name="pace">How fast it runs.</param>
        internal static V3 Carry(V3 velocity, double y, double surface, double ride, in WavePoint water, double dx, double dz,
                                 double pace)
        {
            double x = velocity.X, z = velocity.Z, over = x * dx + z * dz - Math.Min(CarriedPace * pace, CarriedMost);
            if (over > 0)
            {
                x -= over * dx;
                z -= over * dz;
            }
            return new V3(x, water.Uy + x * water.Gx + z * water.Gz + Clamp((surface + ride - y) / 0.25, -6, 6), z);
        }

        /// <summary>The angular velocity that lays a carried boat on the surface, its slope cut to 30 degrees; at most 2 rad/s.
        /// </summary>
        internal static V3 CarrySpin(V3 up, double gx, double gz)
        {
            double slope = Math.Sqrt(gx * gx + gz * gz);
            if (slope > CarriedSlope)
            {
                gx *= CarriedSlope / slope;
                gz *= CarriedSlope / slope;
            }
            var spin = Cross(up, Normal(gx, gz)) * 4;
            double size = spin.Length;
            return size > 2 ? spin * (2 / size) : spin;
        }

        /// <summary>How far over its ride height a carried boat's centre may be before the front lets go of it, m: a heeled
        /// hull's centre sits higher.</summary>
        internal static double CarryReach(double beam, double upY) => Math.Min(3, 0.3 + 0.5 * beam * Math.Max(0, 1 - upY));

        /// <summary>The angular acceleration of a hull in a surge's face: what rights it to the surface, what the breaking crest
        /// hits it with and its own damping, 1/s². Flat on flat water it is nothing.</summary>
        /// <param name="gx">The surface's real slope, not cut.</param>
        /// <param name="dx">The way the front runs.</param>
        /// <param name="q">Where in the wave's outline the boat is.</param>
        /// <param name="near">1 by the shore and on land, 0 where a kilometre round there is no shallow water.</param>
        /// <param name="past">How much faster than the boat the front runs, m/s.</param>
        /// <param name="roll">The setting: how easily it goes over. It sets the crest's hit and how much of a slope over 30
        /// degrees the hull feels.</param>
        internal static V3 FaceTurn(V3 up, V3 forward, V3 spin, double gx, double gz, double dx, double dz, double q, double near,
                                    double past, double heavy, double length, double beam, double roll)
        {
            // No hull measured.
            if (!(length > 0 && beam > 0))
            {
                length = 8;
                beam = 3;
            }
            // A hull lies over more of the face than one point of it, a long one over the most.
            double slope = Math.Sqrt(gx * gx + gz * gz);
            double steepest = Math.Tan((30 + (26 - 18 * heavy) * Math.Min(1.5, roll)) * Math.PI / 180);
            if (slope > steepest)
            {
                gx *= steepest / slope;
                gz *= steepest / slope;
            }
            const double stiff = 2.3 * 2.3, damping = 1.2;
            var n = Normal(gx, gz);
            V3 side = Cross(up, forward), turn = Cross(up, n), d = new V3(dx, 0, dz);
            // Rolled 84 degrees off the surface it goes on over. Its bow only finds back, or it would go over end over end.
            double c = Dot(up, n), across = Dot(n, side), leans = c / Math.Max(1e-6, Math.Sqrt(c * c + across * across));
            double rolls = Math.Max(-1, (leans - 0.1) / 0.9), nods = Clamp((c + 0.25) / 0.5, 0, 1);
            var a = forward * (Dot(turn, forward) * stiff * rolls) + side * (Dot(turn, side) * stiff * 2.5 * nods);
            double lip = SurgeMap.Smooth(30, 41, q) * (1 - SurgeMap.Smooth(58, 80, q)) * (0.8 + 0.2 * near);
            double broad = Dot(side, d), shows = broad * broad + 0.25 * beam / length * Math.Abs(Dot(forward, d));
            // The crest pushes it onto its side, not back up from there.
            if (up.Y > 0)
                a += Cross(up, d) * (34 * roll * roll * lip * Math.Min(1, past * past / 1600 + 0.35) * shows * Math.Max(0.06, 1 - 1.4 * heavy));
            return a - (spin - up * Dot(spin, up)) * damping;
        }

        /// <summary>A step of that on a carried boat's spin, at most 3 rad/s.</summary>
        internal static V3 FaceSpin(V3 spin, V3 turn, double step) => (spin + turn * step).Clamped(3);

        /// <summary>The angular velocity of the water's surface, from its normal now and a step ago, both of length 1.</summary>
        internal static V3 SurfaceTurn(V3 before, V3 now, double seconds) => Cross(before, (now - before) * (1 / seconds));

        /// <summary>The surface's normal where it has this slope.</summary>
        internal static V3 Normal(double gx, double gz)
        {
            var n = new V3(-gx, 1, -gz);
            return n * (1 / n.Length);
        }

        internal const double HeaveDamp = 1.0, TurnDamp = 1.5;

        internal static double RightTurn(double heavy) => RightSpin - 0.7 * heavy;

        /// <summary>The angular velocity that turns a boat upright: about the shortest axis, or forward when exactly upside down.</summary>
        internal static V3 RightingSpin(V3 up, V3 forward, double heavy = 0)
        {
            var axis = Cross(up, new V3(0, 1, 0));
            double size = axis.Length, turn = RightTurn(heavy);
            return size > 1e-3 ? axis * (turn / size) : forward * (turn / forward.Length);
        }
    }

    internal enum Anchor { None, Adrift, Down }

    /// <summary>When a boat is at anchor. Never with anyone in it; one whose last person fell off drifts for a while first. One that
    /// someone else held anchors where it next floats.</summary>
    internal struct Mooring
    {
        private const double Drifts = 60, Lost = 80;   // s; m to the nearest player
        private double _adrift;
        private bool _taken, _occupied, _carried;

        internal Anchor State { get; private set; }

        /// <summary>Whether the anchor goes down where the boat is, in this step.</summary>
        /// <param name="fell">Whoever just left didn't leave on purpose.</param>
        /// <param name="nearest">Metres to the nearest player.</param>
        /// <param name="held">Someone else holds the boat: the old anchor is gone.</param>
        /// <param name="floating">It is in the water.</param>
        internal bool Step(double seconds, bool occupied, bool fell, double nearest, bool held = false, bool floating = true)
        {
            var was = State;
            if (held) _carried = true;
            else if (occupied || floating) _carried = false;
            if (_carried) State = Anchor.None;
            else if (occupied) State = Anchor.None;
            // Let go just now, or never seen before.
            else if (!_taken || was == Anchor.None && !_occupied) State = Anchor.Down;
            else if (_occupied)
            {
                State = fell ? Anchor.Adrift : Anchor.Down;
                _adrift = 0;
            }
            else if (State == Anchor.Adrift)
            {
                _adrift += seconds;
                if (_adrift >= Drifts || nearest > Lost) State = Anchor.Down;
            }
            _taken = true;
            _occupied = occupied;
            return State == Anchor.Down && was != Anchor.Down;
        }
    }

    /// <summary>When an upside-down boat is turned up again. Never with anyone in it.</summary>
    internal struct Righting
    {
        private const double Over = 100, Calm = 0.3;
        internal const double Done = 25;
        private double _lain, _left;

        internal bool Turning => _left > 0;

        /// <summary>Whether it is being turned in this step.</summary>
        /// <param name="tilt">Degrees from upright.</param>
        /// <param name="height">The sea's height.</param>
        /// <param name="wait">How long it lies first.</param>
        /// <param name="heavy">A heavy one turns slower, and gets longer for it.</param>
        internal bool Step(double seconds, double tilt, bool aboard, double height, double wait, double heavy = 0)
        {
            if (aboard) return Stop();
            if (Turning)
            {
                _left -= seconds;
                return tilt < Done || _left <= 0 ? Stop() : true;
            }
            _lain = tilt > Over ? _lain + seconds : 0;
            if (_lain <= 0 || _lain < wait && height >= Calm) return false;
            _left = 5 + 5 * heavy;
            return true;
        }

        internal bool Stop()
        {
            _lain = _left = 0;
            return false;
        }
    }
}
