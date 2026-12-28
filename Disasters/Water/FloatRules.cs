using System;
using System.Collections.Generic;

namespace Disasters.Water
{
    /// <summary>A turn, as the game's quaternion, without the game.</summary>
    internal struct Q
    {
        internal double X, Y, Z, W;

        internal Q(double x, double y, double z, double w) { X = x; Y = y; Z = z; W = w; }

        internal static Q Identity => new Q(0, 0, 0, 1);

        internal V3 Rotate(V3 v)
        {
            double tx = 2 * (Y * v.Z - Z * v.Y), ty = 2 * (Z * v.X - X * v.Z), tz = 2 * (X * v.Y - Y * v.X);
            return new V3(v.X + W * tx + Y * tz - Z * ty, v.Y + W * ty + Z * tx - X * tz, v.Z + W * tz + X * ty - Y * tx);
        }
    }

    /// <summary>What is kept of one floating body. Places are in the body's own space, in metres.</summary>
    internal struct Floating
    {
        /// <summary>Middle of the box, its half sizes, the centre of mass, and the box's axis that pointed up.</summary>
        internal V3 Middle, Half, Com, Up;
        /// <summary>Capacity: kg the body wholly under can carry. Righting: N m, 0 for none. High: the box's height.</summary>
        internal double Mass, Capacity, Righting, High;
        /// <summary>A car leans: the end angle in radians, when it begins, how long it takes, how long after it floats it
        /// begins, and how much of it is left (0 with someone in it). LeanFor 0: no lean at all.</summary>
        internal double Lean, LeanAt, LeanFor, LeanWait, LeanHold;
        /// <summary>A heavy thing that stays on the bed: a tsunami's water slides and tumbles it there.</summary>
        internal bool Bed;
    }

    internal struct Push
    {
        internal V3 Force, Torque;
        internal double Share;
    }

    /// <summary>The sums of the things that float in a flood, without the game. Gravity is always handed in.</summary>
    internal static class FloatRules
    {
        internal const double Drag = 1.5, MostUp = 1.5, MostSide = 0.5, SpinDrag = 3, SpinShape = 0.67, MostSpinDrag = 25, RightingPerMetre = 235;
        /// <summary>Of the share at which it floats: from where a car's lean's time starts and under which the lean ends. The
        /// angle from which the turn is at full, and from which a lean is one that goes over.</summary>
        internal const double Afloat = 0.8, LeanEnds = 0.4, FullAngle = 30 * Math.PI / 180, Over = 45 * Math.PI / 180, Back = 3;
        /// <summary>How deep a car lies: this share of its height, at most so many metres. More lift with someone in it.</summary>
        internal const double CarDraft = 0.34, MostDraft = 0.9, ManLift = 1.35;
        /// <summary>Of the critical damping: nothing bounces out of a wave. Up out of the water at most about MostPop m/s.</summary>
        internal const double Damp = 0.6, MostDamp = 25, MostPop = 2, PopDrag = 24, MostRise = 2.5;
        internal const double Heavy = 150;
        /// <summary>The share of its weight the water carries of a heavy thing on the bed. Less, and at the
        /// game's gravity the friction holds what weighs a ton.</summary>
        internal const double BedLift = 0.85;

        private static readonly string[] Sinkers = { "safe", "anvil", "dumbbell", "barbell", "bowling", "statue", "cannon" };

        internal static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        internal static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        private static double Clamp(double v, double low, double high) => v < low ? low : v > high ? high : v;

        /// <summary>Whether a loose thing lies on the bed instead.</summary>
        internal static bool Sinks(string name, double mass)
        {
            if (mass > Heavy) return true;
            foreach (var word in Sinkers)
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>The share of a world's thing that lies under water.</summary>
        internal static double Ride(double mass) => mass <= 40 ? 0.45 : 0.45 + (0.8 - 0.45) * Math.Min(1, (mass - 40) / (Heavy - 40));

        /// <summary>The kg a world's loose thing carries.</summary>
        internal static double Capacity(double mass) => mass >= 15 ? Math.Max(mass / Ride(mass), mass + 30) : mass / Ride(mass);

        /// <summary>How many times its own mass a car carries wholly under.</summary>
        internal static double CarLift(double high) => high / Math.Min(CarDraft * high, MostDraft);

        /// <summary>The share under at which it floats.</summary>
        internal static double Rides(in Floating f) => f.Capacity <= 0 ? 1 : Math.Min(1, f.Mass / f.Capacity);

        /// <summary>The box's height along its up axis.</summary>
        internal static double Height(V3 half, V3 up) => 2 * (Math.Abs(up.X) * half.X + Math.Abs(up.Y) * half.Y + Math.Abs(up.Z) * half.Z);

        /// <summary>The body's axis, of the three, nearest a way.</summary>
        internal static V3 Axis(V3 way)
        {
            double x = Math.Abs(way.X), y = Math.Abs(way.Y), z = Math.Abs(way.Z);
            if (y >= x && y >= z) return new V3(0, way.Y < 0 ? -1 : 1, 0);
            return x >= z ? new V3(way.X < 0 ? -1 : 1, 0, 0) : new V3(0, 0, way.Z < 0 ? -1 : 1);
        }

        // The two level axes of the box, the longer one first.
        private static void Level(V3 half, V3 up, out V3 longer, out V3 shorter)
        {
            V3 a, b;
            double la, lb;
            if (Math.Abs(up.Y) > 0.5) { a = new V3(1, 0, 0); la = half.X; b = new V3(0, 0, 1); lb = half.Z; }
            else if (Math.Abs(up.X) > 0.5) { a = new V3(0, 1, 0); la = half.Y; b = new V3(0, 0, 1); lb = half.Z; }
            else { a = new V3(1, 0, 0); la = half.X; b = new V3(0, 1, 0); lb = half.Y; }
            bool first = la >= lb;
            longer = first ? a : b;
            shorter = first ? b : a;
        }

        /// <summary>Metres: the shorter of the box's two level sides.</summary>
        internal static double ShorterSide(V3 half, V3 up)
        {
            Level(half, up, out _, out var shorter);
            return 2 * (Math.Abs(shorter.X) * half.X + Math.Abs(shorter.Y) * half.Y + Math.Abs(shorter.Z) * half.Z);
        }

        /// <summary>Draws a car's lean from its id and the flood's seed: 45 % go over, 3 in 10 of them onto the side, the others onto the roof; the others
        /// list a little.</summary>
        internal static void DrawLean(ref Floating f, uint seed, int id, double amount)
        {
            var rng = new Rng(unchecked(seed * 31u + (uint)id));
            bool over = rng.Next01() < 0.45;
            double end = over ? (rng.Next01() < 0.3 ? 95 : 180) : rng.Range(3, 14);
            f.Lean = rng.Sign() * end * amount * Math.PI / 180;
            f.LeanWait = rng.Range(5, 60);
            f.LeanFor = rng.Range(12, 25);
            f.LeanAt = double.PositiveInfinity;
            f.LeanHold = 1;
        }

        /// <summary>Once a step, before <see cref="Step"/>: the lean's clock starts when the car floats, and with someone in it
        /// the lean goes back.</summary>
        internal static void Leaning(ref Floating f, double share, double t, bool manned, double seconds)
        {
            if (f.LeanFor <= 0) return;
            if (double.IsPositiveInfinity(f.LeanAt) && share >= Afloat * Rides(f)) f.LeanAt = t + f.LeanWait;
            f.LeanHold = Clamp(f.LeanHold + (manned ? -seconds : seconds) / Back, 0, 1);
        }

        /// <summary>The angle the car is turned toward now.</summary>
        internal static double LeanNow(in Floating f, double t) =>
            f.LeanFor <= 0 || double.IsPositiveInfinity(f.LeanAt) ? 0 : f.Lean * Clamp((t - f.LeanAt) / f.LeanFor, 0, 1) * f.LeanHold;

        /// <summary>It has gone over as far as it was meant to.</summary>
        internal static bool Lies(in Floating f, V3 up, double t) =>
            f.LeanFor > 0 && Math.Abs(f.Lean) >= Over && f.LeanHold >= 1 && t >= f.LeanAt + f.LeanFor
            && Math.Acos(Clamp(up.Y, -1, 1)) >= Math.Abs(f.Lean) - 25 * Math.PI / 180;

        /// <summary>The weight's new place: halfway from the box's middle to the side that is down.</summary>
        internal static V3 Ballast(in Floating f, V3 down)
        {
            var a = Axis(down);
            return f.Middle + new V3(a.X * f.Half.X, a.Y * f.Half.Y, a.Z * f.Half.Z) * 0.5;
        }

        /// <summary>It stands on its nose or its tail: the side that is down is an end of its long axis.</summary>
        internal static bool OnNose(in Floating f, V3 down)
        {
            Level(f.Half, f.Up, out var along, out _);
            return Math.Abs(Dot(Axis(down), along)) > 0.5;
        }

        /// <summary>The speed of a hop from the water onto a floating thing: up enough to clear its top by 0.7 m, at most 11 m/s,
        /// and sideways what reaches its middle in the time of flight.</summary>
        internal static V3 Hop(double top, V3 hip, V3 middle, double gravity)
        {
            const double over = 0.7, most = 11;
            double up = Math.Min(most, Math.Sqrt(2 * gravity * Math.Max(0, top - hip.Y + over)));
            double time = up / gravity + Math.Sqrt(2 * over / gravity);
            return new V3((middle.X - hip.X) / time, up, (middle.Z - hip.Z) / time);
        }

        /// <summary>All forces on one body in one step, as one force at its centre of mass and one torque.</summary>
        /// <param name="at">The body's place.</param>
        /// <param name="sea">The sea as met at the box's middle.</param>
        /// <param name="drift">The current there.</param>
        internal static Push Step(in Floating f, V3 at, Q turn, V3 speed, V3 spin, in Weather.ModSea.Meeting sea, V3 drift, double gravity, double t)
        {
            var push = default(Push);
            var middle = at + turn.Rotate(f.Middle);
            var com = at + turn.Rotate(f.Com);
            var half = f.Half;
            V3 force = default, torque = default;
            double sum = 0, lift = f.Capacity * gravity / 8, soft = f.High / 4;
            for (int i = 0; i < 8; i++)
            {
                var local = f.Middle + new V3((i & 1) == 0 ? -half.X / 2 : half.X / 2, (i & 2) == 0 ? -half.Y / 2 : half.Y / 2,
                                              (i & 4) == 0 ? -half.Z / 2 : half.Z / 2);
                var p = at + turn.Rotate(local);
                double surface = sea.Surface + sea.Gx * (p.X - middle.X) + sea.Gz * (p.Z - middle.Z);
                double under = Clamp((surface - p.Y + soft) / (2 * soft), 0, 1);
                if (under <= 0) continue;
                sum += under;
                var up = new V3(0, lift * under, 0);
                force = force + up;
                torque = torque + Cross(p - com, up);
            }
            double share = sum / 8;
            push.Share = share;
            if (share <= 0) return push;
            // 1 from the share at which it floats: a light thing high in the water is held by it as much as a heavy one.
            double rides = Rides(f), held = Math.Min(1, share / rides);
            // The steepest short waves pass under it: it follows no water faster than MostRise.
            double rise = Clamp(sea.Uy + speed.X * sea.Gx + speed.Z * sea.Gz, -MostRise, MostRise), slow = 1 + f.Mass / 1500;
            double damp = Math.Min(MostDamp, 2 * Damp * Math.Sqrt(gravity * f.Capacity / (f.Mass * f.High))) / slow, over = speed.Y - rise;
            // Never less than the lift: or what comes up from the bed would only get faster.
            double most = Math.Max(MostUp, f.Capacity / f.Mass) * gravity;
            double heave = Clamp(-held * (damp * over + PopDrag * Math.Max(0, over - MostPop)), -most, most);
            var flow = new V3(sea.Flow.X + drift.X, 0, sea.Flow.Z + drift.Z);
            double answer = f.Bed ? 0.35 * Math.Min(1.4, Math.Sqrt(500 / f.Mass)) * share : Drag * held / slow;
            var side = (new V3(flow.X - speed.X, 0, flow.Z - speed.Z) * answer).Clamped(MostSide * gravity);
            force = force + new V3(side.X, heave, side.Z) * f.Mass;
            if (f.LeanFor > 0 && share >= LeanEnds * rides) torque = LeanTurn(f, turn, torque, held, t);
            // What lies on the bed may roll.
            torque = torque + SpinTurn(f, turn, spin, held) * (f.Bed ? 1.0 / 3 : 1);
            if (f.Righting > 0 && !f.Bed)
                torque = torque + Cross(turn.Rotate(f.Up), new V3(0, 1, 0)) * (f.Righting * share);
            push.Force = force;
            push.Torque = torque;
            return push;
        }

        // -3 /s by the mean of the box. About a thin body's long axis that would take more than the whole spin in one step, so
        // each of the body's axes takes at most what a box's own inertia there can lose.
        private static V3 SpinTurn(in Floating f, Q turn, V3 spin, double share)
        {
            double x = f.Half.X * f.Half.X, y = f.Half.Y * f.Half.Y, z = f.Half.Z * f.Half.Z;
            double drag = SpinDrag * share * f.Mass * (x + y + z) * SpinShape, most = MostSpinDrag * f.Mass / 3;
            var own = new Q(-turn.X, -turn.Y, -turn.Z, turn.W).Rotate(spin);
            return turn.Rotate(new V3(-own.X * Math.Min(drag, most * (y + z)), -own.Y * Math.Min(drag, most * (x + z)),
                                      -own.Z * Math.Min(drag, most * (x + y))));
        }

        // The lift's turn with the lean's: round the car's long axis, toward the angle it should have by now; before it begins
        // that is level. In a car that goes over the water has run to one side: the lift no longer rights it.
        private static V3 LeanTurn(in Floating f, Q turn, V3 lift, double held, double t)
        {
            Level(f.Half, f.Up, out var along, out _);
            var sideways = Cross(f.Up, along);
            double angle = LeanNow(f, t);
            var target = turn.Rotate(f.Up * Math.Cos(angle) + sideways * Math.Sin(angle));
            var axis = turn.Rotate(along);
            var up = new V3(0, 1, 0);
            var from = target - axis * Dot(target, axis);
            var to = up - axis * Dot(up, axis);
            // On its nose there is no way round the long axis to level.
            if (from.Length < 0.1 || to.Length < 0.1) return lift;
            from = from * (1 / from.Length);
            to = to * (1 / to.Length);
            double off = Math.Atan2(Dot(Cross(from, to), axis), Dot(from, to));
            double strength = (8 + 6 * f.High) * f.Mass * held * Clamp(off / FullAngle, -1, 1);
            double gone = Math.Abs(f.Lean) < Over ? 0 : Clamp(Math.Abs(angle) / FullAngle, 0, 1);
            return lift + axis * (strength - gone * Dot(lift, axis));
        }
    }

    /// <summary>A body that stays put while the current pulls slides along the wall: its drift is turned for a while.</summary>
    internal struct StuckRule
    {
        internal const double Slow = 0.2, Pull = 0.4, After = 3, For = 5, By = 60 * Math.PI / 180;
        private double _still, _turned;

        /// <returns>The drift to use.</returns>
        internal V3 Step(double seconds, double speed, V3 drift, int id)
        {
            if (_turned > 0) _turned -= seconds;
            else
            {
                _still = speed < Slow && drift.Length > Pull ? _still + seconds : 0;
                if (_still >= After - 1e-9)
                {
                    _still = 0;
                    _turned = For;
                }
            }
            if (_turned <= 0) return drift;
            // Even ids turn left, odd ones right.
            double angle = (id & 1) == 0 ? By : -By;
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            return new V3(drift.X * cos - drift.Z * sin, drift.Y, drift.X * sin + drift.Z * cos);
        }
    }

    /// <summary>One kind of our own floating debris.</summary>
    internal sealed class DebrisKind
    {
        internal readonly string Name, Model;
        internal readonly int Weight;
        internal readonly double Mass, Extra;

        private DebrisKind(string name, int weight, double mass, double extra, string model = null)
        {
            Name = name;
            Model = model ?? name;
            Weight = weight;
            Mass = mass;
            Extra = extra;
        }

        internal static readonly DebrisKind[] All =
        {
            new DebrisKind("plank", 8, 12, 20, "crate"),
            new DebrisKind("crate", 6, 20, 48),
            new DebrisKind("barrel", 4, 20, 48),
            new DebrisKind("trash can", 4, 15, 30),
            new DebrisKind("picnic bench", 2, 45, 48),
            new DebrisKind("patio chair", 2, 12, 20),
            new DebrisKind("fence", 1, 30, 30),
            new DebrisKind("couch", 1, 50, 150),
            new DebrisKind("umbrella", 1, 15, 20),
            new DebrisKind("danger sign", 1, 15, 20),
            new DebrisKind("rocking horse", 1, 15, 20),
            new DebrisKind("fridge", 1, 60, 12),
        };

        /// <summary>Rights itself: all but the planks, which lie flat by themselves, and the barrels, which roll.</summary>
        internal bool Rights => Name != "plank" && Name != "barrel";

        /// <summary>One by weight among those that can be had, or null.</summary>
        internal static DebrisKind Draw(double roll, Func<DebrisKind, bool> there)
        {
            int all = 0;
            foreach (var kind in All)
                if (there(kind)) all += kind.Weight;
            double at = roll * all;
            foreach (var kind in All)
                if (there(kind) && (at -= kind.Weight) < 0) return kind;
            return null;
        }
    }

    /// <summary>How many things float at once: fewer on a slow PC.</summary>
    internal sealed class Tiers
    {
        internal static readonly int[] Debris = { 8, 14, 24, 36 }, Cars = { 3, 5, 8, 12 }, Things = { 6, 10, 16, 24 };
        /// <summary>While a tsunami's water sweeps: more cars, and heavy things off the bed.</summary>
        internal static readonly int[] SweptCars = { 5, 10, 16, 24 }, Bed = { 2, 4, 6, 10 };
        internal static int CarCap(int tier, bool sweeps) => sweeps ? SweptCars[tier] : Cars[tier];
        internal static int BedCap(int tier, bool sweeps) => sweeps ? Bed[tier] : 0;
        internal static readonly int[] Dirt = { 24, 40, 60, 60 }, Bits = { 30, 50, 80, 100 };
        internal const double Window = 2, UpAfter = 5, DownAfter = 2, NoUp = 30;
        internal const double Quick = 0.014, Slow = 0.025, CheapStep = 0.25, DearStep = 0.5;

        private readonly Queue<(double Frame, double Step)> _last = new Queue<(double, double)>();
        private double _frames, _steps, _good, _bad, _hold;

        internal int Tier { get; private set; } = 1;

        /// <param name="frame">The frame's seconds, unscaled.</param>
        /// <param name="step">Our own milliseconds in a physics step.</param>
        /// <param name="most">The highest tier allowed.</param>
        internal void Frame(double frame, double step, int most)
        {
            if (frame <= 0) return;
            _last.Enqueue((frame, step));
            _frames += frame;
            _steps += step;
            while (_last.Count > 1 && _frames - _last.Peek().Frame >= Window)
            {
                var old = _last.Dequeue();
                _frames -= old.Frame;
                _steps -= old.Step;
            }
            _hold = Math.Max(0, _hold - frame);
            double mean = _frames / _last.Count, cost = _steps / _last.Count;
            _good = mean < Quick && cost < CheapStep ? _good + frame : 0;
            _bad = mean > Slow || cost > DearStep ? _bad + frame : 0;
            if (_bad >= DownAfter)
            {
                if (Tier > 0) Tier--;
                _bad = 0;
                _hold = NoUp;
            }
            else if (_good >= UpAfter && _hold <= 0)
            {
                if (Tier < 3) Tier++;
                _good = 0;
            }
            if (Tier > most) Tier = most;
        }
    }
}
