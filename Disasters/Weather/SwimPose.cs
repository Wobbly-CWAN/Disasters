using System;

namespace Disasters.Weather
{
    /// <summary>The bodies' joints the swim pose writes, in the order the pose comes in.</summary>
    internal enum SwimJoint { Hip, Chest, Head, ArmL, ElbowL, ArmR, ElbowR, ThighL, KneeL, ThighR, KneeR }

    /// <summary>A turn away from a joint's rest pose, in its parent's axes (x right, y up, z forward).</summary>
    internal struct Turn
    {
        internal double X, Y, Z, W;

        internal Turn(double x, double y, double z, double w) { X = x; Y = y; Z = z; W = w; }

        internal static Turn Identity => new Turn(0, 0, 0, 1);

        internal static Turn About(V3 axis, double degrees)
        {
            double half = degrees * Math.PI / 360, s = Math.Sin(half);
            return new Turn(axis.X * s, axis.Y * s, axis.Z * s, Math.Cos(half));
        }

        internal static Turn AboutX(double degrees) => About(new V3(1, 0, 0), degrees);
        internal static Turn AboutY(double degrees) => About(new V3(0, 1, 0), degrees);
        internal static Turn AboutZ(double degrees) => About(new V3(0, 0, 1), degrees);

        /// <summary>The shortest turn from one direction to another, both of length 1 and not opposite: it has no twist.</summary>
        internal static Turn Between(V3 from, V3 to)
        {
            double w = 1 + from.X * to.X + from.Y * to.Y + from.Z * to.Z;
            var turn = new Turn(from.Y * to.Z - from.Z * to.Y, from.Z * to.X - from.X * to.Z, from.X * to.Y - from.Y * to.X, w);
            double length = Math.Sqrt(turn.X * turn.X + turn.Y * turn.Y + turn.Z * turn.Z + turn.W * turn.W);
            return new Turn(turn.X / length, turn.Y / length, turn.Z / length, turn.W / length);
        }

        public static Turn operator *(Turn a, Turn b) => new Turn(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

        internal V3 Rotate(V3 v)
        {
            double tx = 2 * (Y * v.Z - Z * v.Y), ty = 2 * (Z * v.X - X * v.Z), tz = 2 * (X * v.Y - Y * v.X);
            return new V3(v.X + W * tx + Y * tz - Z * ty, v.Y + W * ty + Z * tx - X * tz, v.Z + W * tz + X * ty - Y * tx);
        }

        /// <summary>The angle between two turns, in degrees.</summary>
        internal static double Angle(Turn a, Turn b) =>
            2 * Math.Acos(Math.Min(1, Math.Abs(a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W))) * 180 / Math.PI;
    }

    /// <summary>What the swimmer does this step.</summary>
    internal struct SwimInput
    {
        /// <summary>The stick, -1 to 1.</summary>
        internal double Forward, Side;
        /// <summary>Speed through the water, m/s. Weary: 0 fresh, 1 spent. Lift: what is left of the buoyancy, 1 all.</summary>
        internal double Speed, Weary, Lift;
        /// <summary>The head well under; how far the arms are up for a ledge, 0 to 1; getting onto it.</summary>
        internal bool Under, Pull;
        internal double Reach;
        /// <summary>The game's own chest angle, degrees about x.</summary>
        internal double Chest;
    }

    /// <summary>The settings the pose goes by.</summary>
    internal struct SwimShape
    {
        internal double Lean, Rate, Arms;
    }

    /// <summary>One swimmer's weights and phases, and the pose from them. No game types.</summary>
    internal sealed class SwimState
    {
        /// <summary>How long a weight takes from 0 to 1, seconds.</summary>
        internal const double Blend = 0.33;
        internal const int Joints = 11;

        // Linear; used through Ease.
        private double _w, _go, _down, _up, _pull;
        // The stick as the body follows it.
        private double _forward, _side;

        internal double Stroke { get; private set; }
        internal double Tread { get; private set; }

        /// <summary>How much of the pose stands against the game's own, 0 to 1.</summary>
        internal double Weight => Ease(_w);
        internal bool Off => _w <= 0;

        internal static double Ease(double w) => w * w * (3 - 2 * w);

        private static double Toward(double from, double to, double step) => from < to ? Math.Min(to, from + step) : Math.Max(to, from - step);

        /// <summary>Cycles a second of the arms' stroke.</summary>
        internal static double StrokeRate(SwimInput input, double rate) =>
            (0.45 + 0.2 * Math.Min(input.Speed, 4)) * rate * (1 - 0.45 * input.Weary) * (input.Under ? 0.65 : 1);

        internal static double TreadRate(SwimInput input, double rate) => 0.8 * rate * (1 - 0.3 * input.Weary);

        /// <summary>One step of the weights and phases.</summary>
        internal void Step(double dt, bool wanted, SwimInput input, SwimShape shape)
        {
            double step = dt / Blend;
            // Coming from nothing, the pose starts as the stick already is.
            if (_w <= 0)
            {
                _forward = input.Forward;
                _side = input.Side;
                _go = Going(input) ? 1 : 0;
                _down = input.Under ? 1 : 0;
                _up = _pull = 0;
            }
            _w = Toward(_w, wanted ? 1 : 0, step);
            _go = Toward(_go, Going(input) ? 1 : 0, step);
            _down = Toward(_down, input.Under ? 1 : 0, step);
            _up = Toward(_up, input.Reach, step);
            _pull = Toward(_pull, input.Pull ? 1 : 0, step);
            _forward = Toward(_forward, input.Forward, step);
            _side = Toward(_side, input.Side, step);
            double way = input.Forward < -0.2 ? -1 : 1;
            Stroke = (Stroke + way * 2 * Math.PI * StrokeRate(input, shape.Rate) * dt) % (4 * Math.PI);
            Tread = (Tread + 2 * Math.PI * TreadRate(input, shape.Rate) * dt) % (4 * Math.PI);
        }

        private static bool Going(SwimInput input) => input.Forward * input.Forward + input.Side * input.Side > 0.04;

        /// <summary>The lean of the hip forward (backward below 0), degrees.</summary>
        internal static double Lean(double forward, double weary, double lift, double lean) =>
            (forward > 0 ? lean * (1 - 0.35 * weary) * forward : 30 * forward) * lift;

        // An arm as how far from straight sideways it points and which way: degrees up (U) and forward (V). Blends of
        // these stay within the joint's cone and never twist.
        private struct Swing
        {
            internal double U, V;

            internal static Swing Circle(double a, double cone) => new Swing { U = cone * Math.Cos(a), V = cone * Math.Sin(a) };

            internal static Swing Of(V3 way, bool left)
            {
                double off = Math.Acos(Math.Max(-1, Math.Min(1, left ? -way.X : way.X))) * 180 / Math.PI, side = Math.Sqrt(way.Y * way.Y + way.Z * way.Z);
                return side < 1e-9 ? default : new Swing { U = off * way.Y / side, V = off * way.Z / side };
            }

            internal static Swing Mix(Swing a, Swing b, double t) => new Swing { U = a.U + (b.U - a.U) * t, V = a.V + (b.V - a.V) * t };

            internal V3 Way(bool left)
            {
                double off = Math.Sqrt(U * U + V * V), r = off * Math.PI / 180, x = (left ? -1 : 1) * Math.Cos(r);
                return off < 1e-9 ? new V3(x, 0, 0) : new V3(x, Math.Sin(r) * U / off, Math.Sin(r) * V / off);
            }
        }

        private static double Mix(double a, double b, double t) => a + (b - a) * t;

        /// <summary>The eleven turns into <paramref name="pose"/>. The hip's is added to the game's own.</summary>
        internal void Pose(SwimInput input, SwimShape shape, Turn[] pose)
        {
            double go = Ease(_go), down = Ease(_down), up = Ease(_up), pull = Ease(_pull);
            double p = Stroke, q = Tread, lift = input.Lift;

            double hipX = Lean(_forward, input.Weary, lift, shape.Lean), hipZ = -25 * _side * lift;
            hipX = Mix(8 * lift, hipX, go);
            hipZ *= go;
            hipX = Mix(hipX, 0, up);
            hipZ = Mix(hipZ, 0, up);
            pose[(int)SwimJoint.Hip] = Turn.AboutX(hipX) * Turn.AboutZ(hipZ);

            double chestX = Mix(0.3 * input.Chest, -10, go), chestY = 15 * Math.Sin(p) * go * (1 - down) * (1 - up);
            pose[(int)SwimJoint.Chest] = Turn.AboutX(chestX) * Turn.AboutY(chestY);
            double swimLean = Lean(_forward, input.Weary, lift, shape.Lean);
            pose[(int)SwimJoint.Head] = Turn.AboutX(Mix(-5, Math.Max(-(swimLean - 15), -50), go * (1 - up)));

            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                double sign = left ? 1 : -1, other = side * Math.PI;
                // Treading: out and a little down, sweeping forward and back.
                var sideways = new V3(-sign, 0, 0);
                var tread = (Turn.AboutY(sign * 35 * Math.Sin(q)) * Turn.AboutZ(sign * 25)).Rotate(sideways);
                double crawl = p + other, breast = (90 - 75 * Math.Cos(p)) * Math.PI / 180;
                var swim = Swing.Mix(Swing.Circle(crawl, shape.Arms), Swing.Circle(breast, shape.Arms), down);
                var arm = Swing.Mix(Swing.Of(tread, left), swim, go);
                double elbowCrawl = 15 + 35 * Math.Max(0, -Math.Sin(crawl));
                double elbow = Mix(35, Mix(elbowCrawl, 15, down), go);
                arm = Swing.Mix(arm, Swing.Circle((45 + 65 * pull) * Math.PI / 180, shape.Arms), up);
                elbow = Mix(elbow, 15, up);

                double thighCrawl = -5 + sign * 22 * Math.Sin(2 * p), thighBreast = -5 + 22 * Math.Sin(p);
                double kneeCrawl = 14 + 14 * Math.Sin(2 * p - Math.PI / 3 + other), kneeBreast = 14 + 14 * Math.Sin(p - Math.PI / 3);
                double thigh = Mix(-25 + sign * 18 * Math.Sin(q), Mix(thighCrawl, thighBreast, down), go);
                double knee = Mix(40 + 25 * Math.Sin(q + Math.PI / 2 + other), Mix(kneeCrawl, kneeBreast, down), go);
                thigh = Mix(thigh, -50, pull);
                knee = Mix(knee, 60, pull);

                pose[(int)(left ? SwimJoint.ArmL : SwimJoint.ArmR)] = Turn.Between(sideways, arm.Way(left));
                pose[(int)(left ? SwimJoint.ElbowL : SwimJoint.ElbowR)] = Turn.AboutX(elbow);
                pose[(int)(left ? SwimJoint.ThighL : SwimJoint.ThighR)] = Turn.AboutX(thigh);
                pose[(int)(left ? SwimJoint.KneeL : SwimJoint.KneeR)] = Turn.AboutX(knee);
            }
        }
    }
}
