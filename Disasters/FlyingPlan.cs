using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>One kind of junk that flies in a tornado: a game prefab we only borrow the look of.</summary>
    internal sealed class PropKind
    {
        internal readonly string Name, Guid;
        /// <summary>Its largest side at the game's own scale, metres.</summary>
        internal readonly double Size;
        internal readonly int Weight;
        internal readonly bool Big;
        /// <summary>At most one per tornado.</summary>
        internal readonly bool Unique;

        private PropKind(string name, string guid, double size, int weight, bool big, bool unique = false)
        {
            Name = name;
            Guid = guid;
            Size = size;
            Weight = weight;
            Big = big;
            Unique = unique;
        }

        /// <summary>In a fixed order: a missing kind is replaced by the next one here.</summary>
        internal static readonly PropKind[] All =
        {
            new PropKind("umbrella", "65e19a3c5fb92df4cb0d99daca342cec", 4.4, 4, true),
            new PropKind("couch", "bfdb6623e4d583a4db78a56058d28f58", 4.1, 1, true),
            new PropKind("picnic bench", "df9e50c1e37671745bc06b7da2c79c1d", 3.8, 4, true),
            new PropKind("fence", "082d2fb56c6d8e841a6edc7580705bc9", 6.4, 2, true),
            new PropKind("roof piece", "1957721f6b34ee044872fe1a788456cd", 3.8, 3, true),
            new PropKind("cow", "2890f0507c75ea4428420deef1e1a814", 3.7, 1, true, true),
            new PropKind("piano", "05d08ba5d6c2fb84d859f85bfcda2b32", 5.8, 1, true, true),
            new PropKind("barrel", "7a470d58bac632146ad99d46a9a2e84a", 1.3, 2, false),
            new PropKind("trash can", "1dd6c951ee2e66342876646a9982c21f", 1.2, 3, false),
            new PropKind("fridge", "84726c3f345d5d041a22750b82af7aa1", 2.1, 2, false),
            new PropKind("patio chair", "b4308e58e5f42e641808c44accf9ca81", 1.9, 1, false),
            new PropKind("desk chair", "2e4d03e69812aa34281f0d1a92fa4625", 2.2, 1, false),
            new PropKind("danger sign", "11844310dba5ff24f8e71fd28f7eaa47", 2.1, 3, false),
            new PropKind("crate", "a6384f8447cbfc142a51e5f9000410e7", 1.0, 2, false),
            new PropKind("rocking horse", "0cc446dde67e5aa40b148d76b174bb8c", 2.0, 2, false),
        };
    }

    /// <summary>One flying prop at one moment. X and Z are the world's; Y is above the base, the ground under the funnel
    /// (for a thrown one, the ground under it when it was let go).</summary>
    internal struct PropPose
    {
        internal bool Shown;
        /// <summary>In the air on its own, falling.</summary>
        internal bool Thrown;
        internal int Trip;
        /// <summary>When a thrown one was let go: its base is the ground under the funnel then.</summary>
        internal double ReleaseAge;
        internal double X, Y, Z, Scale;
        /// <summary>Degrees turned round <see cref="FlyingPlan.Axis"/>.</summary>
        internal double Turn;
    }

    /// <summary>Where each flying prop is: a function of the tornado's plan, the prop's index and the age, so a later start
    /// or another machine shows the same. Make it after touchdown, once the path is final.</summary>
    internal sealed class FlyingPlan
    {
        /// <summary>The way round: 1 is the way the forces pull (Cross(up, inward)).</summary>
        internal const double Spin = 1;
        private const double Gravity = 19.62, Appear = 0.5, Vanish = 0.6, ThrowEase = 0.3;
        /// <summary>A fall is followed this far below the base at most, and shrinks away over its last half second.</summary>
        private const double Deepest = 30;

        private static readonly double[] FunnelAt = { 0, 0.2, 0.5, 0.6, 0.8, 1 };
        private static readonly double[] FunnelRadius = { 0.104, 0.15, 0.195, 0.26, 0.32, 0.40 };

        /// <summary>The funnel's own radius as a share of its height, at a share of the height (measured from its mesh).
        /// It's opaque: nothing closer can be seen.</summary>
        internal static double Funnel(double f)
        {
            if (f <= 0) return FunnelRadius[0];
            for (int i = 1; i < FunnelAt.Length; i++)
                if (f <= FunnelAt[i])
                    return LifeCurve.Lerp(FunnelRadius[i - 1], FunnelRadius[i], (f - FunnelAt[i - 1]) / (FunnelAt[i] - FunnelAt[i - 1]));
            return FunnelRadius[FunnelRadius.Length - 1];
        }

        /// <summary>How many props one tornado has; <paramref name="order"/> is its place among the live ones.</summary>
        internal static int Count(TornadoPlan plan, int order)
        {
            double n = plan.Kind == TornadoKind.Super ? 60
                     : Math.Round(LifeCurve.Lerp(18, 30, Math.Max(0, Math.Min(1, (plan.Height - 50) / 70))));
            n *= Tuning.Props;
            return (int)(order > 1 ? Math.Round(0.4 * n) : order > 0 ? Math.Round(0.6 * n) : n);
        }

        private sealed class Trip
        {
            internal double Start, Length, J, Phase, Omega, TurnRate;
            /// <summary>Seconds into the trip at which it is thrown; the length if it goes up into the cloud.</summary>
            internal double ThrowAt;
            internal bool Throws;
            /// <summary>Seconds a throw may take, at most.</summary>
            internal double FallFor;
        }

        private sealed class Prop
        {
            internal int Kind;
            internal double AxisX, AxisY, AxisZ;
            internal readonly List<Trip> Trips = new List<Trip>();
            /// <summary>Its number, the power it needs, and when its next trip may start.</summary>
            internal int Index;
            internal double Threshold, Next;
        }

        private readonly TornadoPlan _plan;
        private readonly Prop[] _props;
        // Read each time: the life's end is only decided while it is there.
        private double Break => BreakAge(_plan);

        internal int Props => _props.Length;
        /// <summary>Times the props' own size: beside a supertornado they would otherwise vanish.</summary>
        internal double Enlarged => _plan.Kind == TornadoKind.Super ? 1.5 : 1;
        /// <summary>The prop's index in <see cref="PropKind.All"/>.</summary>
        internal int Kind(int i) => _props[i].Kind;
        internal void Axis(int i, out double x, out double y, out double z)
        {
            x = _props[i].AxisX;
            y = _props[i].AxisY;
            z = _props[i].AxisZ;
        }

        /// <summary>When it breaks from the ground (z 0.60) and everything is let go.</summary>
        internal static double BreakAge(TornadoPlan plan) => plan.Life - 0.4 * plan.Dissipation;

        /// <param name="loaded">Which kinds can be drawn; null is all. With none there are no props.</param>
        internal FlyingPlan(TornadoPlan plan, int order, bool[] loaded = null)
        {
            _plan = plan;
            int count = Count(plan, order);
            bool any = loaded == null || Array.IndexOf(loaded, true) >= 0;
            var used = new bool[PropKind.All.Length];
            var props = new List<Prop>();
            for (int i = 0; any && i < count; i++)
            {
                var rng = new Rng(unchecked(plan.Seed ^ 0x3c6ef372u ^ ((uint)i * 0x9e3779b1u)));
                double group = rng.Next01(), pick = rng.Next01(), delay = rng.Range(0, 2);
                var prop = new Prop();
                var axis = RandomAxis(rng);
                prop.AxisX = axis[0];
                prop.AxisY = axis[1];
                prop.AxisZ = axis[2];
                prop.Kind = Pick(group < 0.6, pick, used, loaded);
                if (prop.Kind < 0) continue;
                used[prop.Kind] = true;
                prop.Index = i;
                prop.Threshold = 0.3 + 0.6 * i / count;
                prop.Next = Passes(prop.Threshold) + delay;
                props.Add(prop);
            }
            _props = props.ToArray();
        }

        private static double[] RandomAxis(Rng rng)
        {
            double y = rng.Range(-1, 1), a = rng.Range(0, 2 * Math.PI), r = Math.Sqrt(Math.Max(0, 1 - y * y));
            return new[] { r * Math.Cos(a), y, r * Math.Sin(a) };
        }

        // The weighted pick in one group; a used-up unique or a missing kind gives the next one in the table.
        private static int Pick(bool big, double u, bool[] used, bool[] loaded)
        {
            var all = PropKind.All;
            int total = 0;
            foreach (var k in all)
                if (k.Big == big) total += k.Weight;
            double want = u * total;
            int chosen = -1;
            for (int i = 0; i < all.Length && chosen < 0; i++)
            {
                if (all[i].Big != big) continue;
                want -= all[i].Weight;
                if (want < 0) chosen = i;
            }
            if (chosen < 0) chosen = 0;
            for (int step = 0; step < all.Length; step++)
            {
                int k = (chosen + step) % all.Length;
                if (all[k].Unique && used[k]) continue;
                if (loaded != null && !loaded[k]) continue;
                return k;
            }
            return -1;
        }

        // The age at which the growing power passes a threshold.
        private double Passes(double threshold)
        {
            double low = 0, high = _plan.Growth;
            for (int i = 0; i < 30; i++)
            {
                double mid = 0.5 * (low + high);
                if (LifeCurve.At(_plan, mid).Power < threshold) low = mid;
                else high = mid;
            }
            return high;
        }

        // Adds its trips up to an age.
        private void Schedule(Prop prop, double until)
        {
            double size = PropKind.All[prop.Kind].Size * Enlarged, start = prop.Next;
            int i = prop.Index;
            bool super = _plan.Kind == TornadoKind.Super;
            for (int k = prop.Trips.Count; start <= until; k++)
            {
                var rng = new Rng(unchecked(_plan.Seed ^ 0x3c6ef372u ^ ((uint)i * 0x9e3779b1u) ^ ((uint)(k + 1) * 0x85ebca6bu)));
                // Drawn in one fixed order, whether used or not.
                double length = rng.Range(7, 12), gap = rng.Range(0.3, 1.5), j = rng.Next01(), phase = rng.Range(0, 2 * Math.PI);
                double omega = super ? rng.Range(0.6, 1.0) * Math.Min(1, 160 / _plan.Height)
                    : rng.Range(1.1, 1.9) * Math.Sqrt(45 / _plan.Height) * Math.Min(1, Math.Sqrt(70 / _plan.Height));
                double turn = rng.Range(60, 260), thrown = rng.Next01(), throwAt = rng.Range(0.45, 0.8);
                // As fast up a taller one.
                length *= (super ? _plan.Height / 100 : Math.Max(1, _plan.Height / 70)) * _plan.Spec.Stretch;
                var trip = new Trip
                {
                    Start = start, Length = length, J = j, Phase = phase, Omega = omega, TurnRate = turn,
                    Throws = thrown < 0.25, ThrowAt = length,
                };
                if (trip.Throws) trip.ThrowAt = length * Math.Pow(throwAt / 0.95, 1 / 0.85);
                double height = LifeCurve.At(_plan, start + trip.ThrowAt).Tall;
                trip.FallFor = FallTime(Rise(trip.ThrowAt / length) * height + 2 * size + Deepest, 5);
                prop.Trips.Add(trip);
                // The same object is used again, so the next trip waits for a throw to land.
                start += Math.Max(length, trip.Throws ? trip.ThrowAt + trip.FallFor : 0) + gap;
            }
            prop.Next = start;
        }

        private static double Rise(double u) => 0.95 * Math.Pow(Math.Max(0, u), 0.85);

        /// <summary>Seconds to fall <paramref name="drop"/> metres, starting upward at <paramref name="up"/> m/s.</summary>
        internal static double FallTime(double drop, double up) =>
            (up + Math.Sqrt(up * up + 2 * Gravity * Math.Max(0, drop))) / Gravity;

        private struct Ring
        {
            internal double Radius, Angle, Y, Scale, Omega;
        }

        // A prop circling, t seconds into its trip.
        private Ring Circle(Trip trip, double size, double t)
        {
            var life = LifeCurve.At(_plan, trip.Start + t);
            double u = Math.Min(1, t / trip.Length), h = life.Height, f = Rise(u);
            double radius = life.Width * h * Funnel(f) * 1.1 + size / 2 + 1 + trip.J * 0.08 * h
                            + 0.12 * h * (1 - LifeCurve.S(0, 0.12, u));
            double scale = Enlarged * LifeCurve.S(0, Appear, t);
            if (!trip.Throws) scale *= 1 - LifeCurve.S(trip.Length - Vanish, trip.Length, t);
            return new Ring
            {
                Radius = radius,
                Angle = trip.Phase + Spin * trip.Omega * t,
                Omega = trip.Omega,
                Y = f * life.Tall + 0.02 * h * Math.Sin(2.1 * t + trip.Phase) - size * (1 - LifeCurve.S(0, Appear, t)),
                Scale = scale,
            };
        }

        // Started by then. While it dies, only as long as the power is enough; it only falls, so one that fails is the last.
        private bool Goes(Prop prop, Trip trip, double by) =>
            trip.Start <= by && (trip.Start <= _plan.Life - _plan.Dissipation || LifeCurve.At(_plan, trip.Start).Power >= prop.Threshold);

        /// <summary>Prop <paramref name="i"/> at an age.</summary>
        /// <param name="stopAge">The age at which it was stopped early, if it was.</param>
        internal PropPose At(int i, double age, double? stopAge = null)
        {
            var prop = _props[i];
            double size = PropKind.All[prop.Kind].Size * Enlarged;
            double release = stopAge.HasValue ? Math.Min(Break, stopAge.Value) : Break;
            double starts = Math.Min(age, release);
            Schedule(prop, starts);
            int k = prop.Trips.Count - 1;
            while (k >= 0 && !Goes(prop, prop.Trips[k], starts)) k--;
            var pose = new PropPose { Trip = k };
            if (k < 0) return pose;
            var trip = prop.Trips[k];
            double t = age - trip.Start, until = release - trip.Start;

            // Let go by itself, or by the tornado.
            bool own = trip.Throws && trip.ThrowAt <= until;
            bool broken = !own && until < trip.Length && age >= release;
            if (own && t < trip.ThrowAt) own = false;
            if (!own && !broken)
            {
                if (t >= trip.Length || t >= until && until >= trip.Length) return pose;
                var ring = Circle(trip, size, t);
                var at = _plan.Path.At(age);
                pose.X = at.X + ring.Radius * Math.Cos(ring.Angle);
                pose.Z = at.Z + ring.Radius * Math.Sin(ring.Angle);
                pose.Y = ring.Y;
                pose.Scale = ring.Scale;
                pose.Turn = trip.TurnRate * t;
                pose.Shown = ring.Scale > 0;
                return pose;
            }

            double from = own ? trip.ThrowAt : until;
            var was = Circle(trip, size, from);
            double since = t - from, window = own ? trip.FallFor : FallTime(Math.Max(0, was.Y) + 2 * size + Deepest, 0);
            if (since >= window) return pose;
            var centre = _plan.Path.At(trip.Start + from);
            double cos = Math.Cos(was.Angle), sin = Math.Sin(was.Angle);
            // Its sideways speed eases from what it had to the throw's.
            double v0 = was.Omega * was.Radius, v1 = Math.Min(20, 0.6 * was.Omega * was.Radius);
            double side = since < ThrowEase ? v0 * since - (v0 - v1) * since * since / (2 * ThrowEase)
                                            : v1 * since + (v0 - v1) * ThrowEase / 2;
            double outward = was.Radius + (own ? 8 : 4) * since;
            pose.Thrown = true;
            pose.ReleaseAge = trip.Start + from;
            pose.X = centre.X + outward * cos - Spin * side * sin;
            pose.Z = centre.Z + outward * sin + Spin * side * cos;
            pose.Y = was.Y + (own ? 5 : 0) * since - Gravity / 2 * since * since;
            pose.Scale = was.Scale * (1 - LifeCurve.S(window - 0.5, window, since));
            // Stopped early: all gone before the tornado is.
            if (stopAge.HasValue)
            {
                double end = LifeCurve.EndSeconds(_plan);
                pose.Scale *= 1 - LifeCurve.S(end - 1.2, end - 0.2, age - stopAge.Value);
            }
            pose.Turn = trip.TurnRate * t;
            pose.Shown = pose.Scale > 0;
            return pose;
        }
    }

    /// <summary>Where one thrown prop disappears: under the ground. Feed it each pose of the throw.</summary>
    internal sealed class PropLanding
    {
        private double _release = double.NaN, _floor;
        private bool _gone;

        /// <summary>The ground height the throw's Y is measured from.</summary>
        internal double Base { get; private set; }

        /// <summary>False once the prop has fallen twice its drawn size below both the foot and the ground under it.</summary>
        /// <param name="foot">The height under the funnel now; kept from the first call of a throw.</param>
        internal bool Shows(FlyingPlan plan, int i, PropPose pose, double foot, TerrainProbe terrain)
        {
            if (pose.ReleaseAge != _release)
            {
                _release = pose.ReleaseAge;
                Base = foot;
                _floor = foot;
                _gone = false;
            }
            if (_gone) return false;
            // Below the foot's level the ground may drop away, on a slope or off a cliff.
            if (pose.Y < 0 && terrain != null && terrain(pose.X, pose.Z, out var h)) _floor = Math.Min(_floor, h);
            _gone = Base + pose.Y < _floor - 2 * PropKind.All[plan.Kind(i)].Size * plan.Enlarged;
            return !_gone;
        }
    }
}
