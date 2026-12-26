using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>What the dust is made of: whatever lies under it.</summary>
    internal enum DustGround { Plain, Road, Grass, Sand, Dirt, Snow, Water }

    /// <summary>One tornado as its ground dust needs it, now.</summary>
    internal struct DustSource
    {
        internal int Id;
        internal V3 Foot, Velocity;
        /// <summary>The drag ring at full power, and the funnel's radius on the ground. Metres.</summary>
        internal double Drag, Inner;
        /// <summary>0 to 1: the tornado's power, the gust now, and the warning's wind.</summary>
        internal double Power, Gust, Breeze;
        internal bool Super;
        /// <summary>0 to 1, how far it stands on water: what is torn up there takes some of the dust's place.</summary>
        internal double Wet;
    }

    /// <summary>One camera as the ground dust needs it.</summary>
    internal struct DustEye
    {
        internal V3 At;
        /// <summary>The way it looks on the ground, radians from north, clockwise.</summary>
        internal double Yaw;
        /// <summary>Half the picture's height over its distance: tan of half the field of view.</summary>
        internal double Tan;
        internal double Aspect;
        /// <summary>Indoors or under a roof: no dust is started round it.</summary>
        internal bool Inside;
        /// <summary>0 to 1, eased: in a room, where dust this near is hidden.</summary>
        internal double Indoors;
    }

    /// <summary>One puff of dust running over the ground.</summary>
    internal struct DustPuff
    {
        internal V3 At, Velocity;
        /// <summary>Its height in metres; it is drawn about twice as long, along its way.</summary>
        internal double Size, Alpha;
        internal DustGround Ground;
        internal double Turn, Shade;
        internal bool Live;

        internal double Age, Life, Level, Base, NextGround, Luck;
        internal int Ring;
    }

    /// <summary>The dust a tornado whips up along the ground: low streaks that run round it and in toward it, thick at the
    /// foot, thin past the drag ring. Look only, so it isn't the same on every machine. One pool for all tornados and all
    /// cameras, so more of either never costs more.</summary>
    internal sealed class DustField
    {
        /// <summary>The ground under a point, looked for from this height down. False: none there.</summary>
        internal delegate bool Probe(double x, double z, double from, out double height, out DustGround ground);

        /// <summary>The most puffs there are, with the debris setting at 1.</summary>
        internal const int Most = 200;
        /// <summary>How much of a picture the puffs may cover, all added up: 1 is every pixel drawn once more.</summary>
        internal const double CoverCap = 1;
        /// <summary>How see-through the thickest puff is, 0 to 1 solid. The first number to turn for thicker or thinner.</summary>
        internal const double Thick = 0.55;
        /// <summary>The most puffs of a warning, and how thick next to a tornado's own.</summary>
        internal const int Wisps = 14;
        internal const double WispThick = 0.7;
        /// <summary>Fainter than this one isn't drawn.</summary>
        internal const double Faintest = 0.015;
        /// <summary>Where a puff begins and ends to fade toward a camera, metres; a big one farther out.</summary>
        internal const double FadeFrom = 14, FadeTo = 4;
        /// <summary>Dust thins out to nothing at this many drag radii.</summary>
        internal const double Edge = 1.35;
        /// <summary>The share of the puffs that start round the cameras; the rest start round the foot.</summary>
        internal const double NearShare = 0.4;
        private const double GroundEvery = 0.25, NearMin = 6, NearMax = 55, EaseSeconds = 0.7, FadeIn = 0.45, FadeOut = 0.9, ClimbSpeed = 9, Large = 0.02;

        private readonly DustPuff[] _puffs;
        private readonly Rng _luck;
        private double _allowed = 1, _starts;

        internal DustPuff[] Puffs => _puffs;
        internal int Live { get; private set; }
        /// <summary>The picture share the puffs cover for the camera with the most of it.</summary>
        internal double Cover { get; private set; }

        internal DustField(int most, uint seed)
        {
            _puffs = new DustPuff[most];
            _luck = new Rng(seed);
        }

        /// <summary>How much dust there is this far from the axis: 1 at the foot, under half at the drag ring, none past
        /// <see cref="Edge"/> times that.</summary>
        internal static double Share(double distance, double drag)
        {
            if (drag <= 0) return 0;
            double x = distance / drag;
            return LifeCurve.Lerp(1, 0.45, LifeCurve.S(0.15, 0.9, x)) * (1 - LifeCurve.S(0.9, Edge, x));
        }

        /// <summary>How thick the dust is at a distance, 0 to 1: the tornado's own, fuller in a gust, or a warning's wisps.
        /// Those start in gusts only (<see cref="Wanted"/>) and then run on.</summary>
        internal static double Level(DustSource r, double distance)
        {
            double own = r.Power <= 0 ? 0 : Math.Sqrt(r.Power) * (0.5 + 0.5 * r.Gust) * Share(distance, r.Drag);
            double wisp = WispThick * r.Breeze * (1 - LifeCurve.S(1.6, 2.3, distance / Math.Max(1, r.Drag)));
            return Math.Max(own, wisp);
        }

        /// <summary>How fast it runs, m/s: fastest at the foot, faster in a gust.</summary>
        internal static double Speed(DustSource r, double distance)
        {
            double own = r.Power <= 0 ? 0 : LifeCurve.Lerp(19, 8, LifeCurve.S(r.Inner, r.Drag, distance)) * (0.5 + 0.5 * r.Power) * (0.8 + 0.45 * r.Gust);
            return Math.Max(own, r.Breeze > 0 ? 3 + 8 * r.Gust : 0);
        }

        /// <summary>The way it runs: round with the spin, and in toward the foot from farther out. Flat, length 1.</summary>
        internal static V3 Way(DustSource r, V3 at)
        {
            var to = (r.Foot - at).Flat;
            double d = to.Length;
            var inward = d > 1e-6 ? to * (1 / d) : new V3(1, 0, 0);
            // The same turn as the forces and the funnel. Right at the foot it runs outward a little, so it never piles up there.
            var way = new V3(inward.Z, 0, -inward.X) + inward * LifeCurve.Lerp(-0.3, 1.0, LifeCurve.S(0.7 * r.Inner, r.Drag, d));
            return way * (1 / way.Length);
        }

        /// <summary>How many puffs there should be now, before what they cover is looked at.</summary>
        internal static int Wanted(IList<DustSource> rings, int cameras, double debris)
        {
            double own = 0, wisp = 0;
            foreach (var r in rings)
            {
                if (r.Power > 0) own = Math.Max(own, Math.Min(1, 1.2 * Math.Sqrt(r.Power)) * (1 - 0.4 * r.Wet));
                wisp = Math.Max(wisp, r.Breeze * Math.Min(1, 1.5 * r.Gust));
            }
            // Two pictures are half as big each: fewer in each will do.
            double split = cameras > 2 ? 0.6 : cameras > 1 ? 0.8 : 1;
            return (int)Math.Round(Math.Max(Most * own * split, Wisps * wisp) * debris);
        }

        /// <summary>Metres a streak is longer for each m/s.</summary>
        internal const double StretchBySpeed = 0.12;

        /// <summary>The share of an eye's picture one puff covers.</summary>
        internal static double CoverOf(DustPuff p, DustEye eye) => CoverOf(p.At, p.Size, p.Velocity.Length, eye);

        /// <summary>The same for any stretched puff.</summary>
        internal static double CoverOf(V3 at, double size, double speed, DustEye eye)
        {
            double d = Math.Max(1, (at - eye.At).Length), half = d * eye.Tan;
            return Math.Min(1, size * (2 * size + StretchBySpeed * speed) / (4 * half * half * Math.Max(0.1, eye.Aspect)));
        }

        internal void Tick(double seconds, IList<DustSource> rings, IList<DustEye> eyes, double debris, Probe probe)
        {
            if (seconds <= 0) return;
            int wanted = Math.Min(_puffs.Length, eyes.Count == 0 ? 0 : Wanted(rings, eyes.Count, debris));
            _starts = Math.Min(8, _starts + Math.Max(12, wanted * 0.9) * seconds);
            Live = 0;
            for (int i = 0; i < _puffs.Length; i++)
                if (_puffs[i].Live) { Move(ref _puffs[i], seconds, rings, eyes, probe); if (_puffs[i].Live) Live++; }

            double most = 0;
            bool over = Cover > 0.7 * CoverCap;
            foreach (var eye in eyes)
            {
                double cover = 0;
                for (int i = 0; i < _puffs.Length; i++)
                {
                    if (!_puffs[i].Live || _puffs[i].Alpha < Faintest || !Seen(_puffs[i].At, eye)) continue;
                    double one = CoverOf(_puffs[i], eye);
                    cover += one;
                    // Near the limit the biggest in the picture fade early, but never at once.
                    if (over && one > Large && _puffs[i].Age > FadeIn) _puffs[i].Age += 4 * seconds;
                }
                most = Math.Max(most, cover);
            }
            Cover = most;
            // And no new ones start.
            _allowed = Math.Max(0.2, Math.Min(1, _allowed + (over ? -0.8 : 0.3) * seconds));
            for (int i = 0; i < _puffs.Length && _starts >= 1 && Live < wanted * _allowed && !over; i++)
            {
                if (_puffs[i].Live) continue;
                _starts--;
                if (Start(out var p, rings, eyes, probe)) { _puffs[i] = p; Live++; }
            }
        }

        internal static bool Seen(V3 at, DustEye eye)
        {
            var to = at - eye.At;
            double ahead = to.X * Math.Sin(eye.Yaw) + to.Z * Math.Cos(eye.Yaw);
            return ahead > 0 && Math.Abs(to.X * Math.Cos(eye.Yaw) - to.Z * Math.Sin(eye.Yaw)) < ahead * eye.Tan * eye.Aspect * 1.2 + 3;
        }

        internal static double Fade(V3 at, double size, IList<DustEye> eyes)
        {
            double fade = 1;
            foreach (var eye in eyes)
            {
                double d = (at - eye.At).Length;
                fade = Math.Min(fade, (1 - eye.Indoors * (1 - LifeCurve.S(15, 30, d))) * LifeCurve.S(Math.Max(FadeTo, 1.8 * size), Math.Max(FadeFrom, 4.5 * size), d));
            }
            return fade;
        }

        private void Move(ref DustPuff p, double seconds, IList<DustSource> rings, IList<DustEye> eyes, Probe probe)
        {
            p.Age += seconds;
            if (p.Age >= p.Life) { p.Live = false; return; }
            double level = 0;
            for (int i = 0; i < rings.Count; i++)
            {
                var r = rings[i];
                if (r.Id != p.Ring) continue;
                double d = (p.At - r.Foot).Flat.Length;
                level = Level(r, d);
                // Near the foot it goes along with the tornado.
                var to = Way(r, p.At) * (Speed(r, d) * p.Luck) + r.Velocity.Flat * Math.Max(0, 1 - d / Math.Max(1, r.Drag));
                p.Velocity = p.Velocity + (to - p.Velocity) * Math.Min(1, 5 * seconds);
                break;
            }
            // Eased, so nothing jumps when a gust, the tornado or its power does.
            double step = seconds / EaseSeconds;
            p.Level += Math.Max(-step, Math.Min(step, level - p.Level));
            p.At = p.At + p.Velocity * seconds;
            if (p.Age >= p.NextGround)
            {
                p.NextGround = p.Age + GroundEvery;
                if (probe(p.At.X, p.At.Z, p.Base + 3, out var h, out var ground)) { p.Base = h; p.Ground = ground; }
            }
            double y = p.Base + Rise * p.Size, climb = ClimbSpeed * seconds;
            p.At.Y += Math.Max(-climb, Math.Min(climb, y - p.At.Y));
            p.Alpha = Thick * p.Level * LifeCurve.S(0, FadeIn, p.Age) * (1 - LifeCurve.S(p.Life - FadeOut, p.Life, p.Age)) * Fade(p.At, p.Size, eyes);
        }

        /// <summary>How high its middle is over the ground, in its own heights: the ground cuts off only the faint rim.</summary>
        internal const double Rise = 0.36;

        private bool Start(out DustPuff p, IList<DustSource> rings, IList<DustEye> eyes, Probe probe)
        {
            p = default;
            if (rings.Count == 0) return false;
            var eye = eyes[Pick(eyes.Count)];
            // A warning has no foot yet: its wisps are all round the cameras.
            bool own = false;
            foreach (var ring in rings) own |= ring.Power > 0;
            bool near = !own || _luck.Next01() < NearShare;
            // The tornado: by how much dust it has, and the nearer the likelier.
            int chosen = -1;
            double sum = 0;
            for (int i = 0; i < rings.Count; i++)
            {
                double d = (eye.At - rings[i].Foot).Flat.Length;
                double weight = near ? Level(rings[i], d) : rings[i].Power * rings[i].Drag / (rings[i].Drag + d);
                if (weight <= 0) continue;
                sum += weight;
                if (_luck.Next01() * sum <= weight) chosen = i;
            }
            if (chosen < 0) return false;
            var r = rings[chosen];
            double x, z;
            if (near)
            {
                if (eye.Inside) return false;
                // Fewer where there is less of it, and most of them where the camera looks.
                if (_luck.Next01() > 1.6 * Level(r, (eye.At - r.Foot).Flat.Length)) return false;
                double yaw = eye.Yaw + (_luck.Next01() < 0.8 ? _luck.Range(-0.75, 0.75) : _luck.Range(-Math.PI, Math.PI));
                double far = NearMin + (NearMax - NearMin) * Math.Sqrt(_luck.Next01());
                x = eye.At.X + Math.Sin(yaw) * far;
                z = eye.At.Z + Math.Cos(yaw) * far;
            }
            else
            {
                // Dense at the foot, and more of it on the side that is seen.
                double u = _luck.Next01(), far = r.Inner * 0.8 + (0.8 * r.Drag - 0.8 * r.Inner) * u * Math.Sqrt(u);
                double toEye = Math.Atan2(eye.At.X - r.Foot.X, eye.At.Z - r.Foot.Z);
                double yaw = toEye + (_luck.Next01() < 0.6 ? _luck.Range(-1.6, 1.6) : _luck.Range(-Math.PI, Math.PI));
                x = r.Foot.X + Math.Sin(yaw) * far;
                z = r.Foot.Z + Math.Cos(yaw) * far;
            }
            var at = new V3(x, 0, z);
            double away = (at - r.Foot).Flat.Length;
            if (Level(r, away) <= 0.01) return false;
            double from = near ? eye.At.Y + 3 : r.Foot.Y + 6 + 0.25 * away;
            if (!probe(x, z, from, out var h, out var ground)) return false;
            // Knee-high out in the open, a few metres at the foot, and a supertornado's a little more.
            double foot = 1 - LifeCurve.S(r.Inner, 0.6 * r.Drag, away), size = LifeCurve.Lerp(_luck.Range(0.6, 1.5), _luck.Range(1.8, r.Super ? 6 : 4), foot * r.Power);
            // From far off the small ones would be lost.
            size *= LifeCurve.Lerp(1, 1.7, LifeCurve.S(30, 150, (at - eye.At).Flat.Length));
            p = new DustPuff
            {
                Live = true, Ring = r.Id, Ground = ground, Base = h, Size = size, At = new V3(x, h + Rise * size, z),
                Life = _luck.Range(1.8, 3.6), Luck = _luck.Range(0.8, 1.2), Shade = _luck.Range(0.92, 1.06), Turn = _luck.Range(-8, 8),
                NextGround = _luck.Range(0.1, GroundEvery), Level = Level(r, away),
            };
            p.Velocity = Way(r, at) * (Speed(r, away) * p.Luck);
            return true;
        }

        private int Pick(int count) => Math.Min(count - 1, (int)(_luck.Next01() * count));

        /// <summary>The puff's picture: how solid it is at a point, -1 to 1 from its middle. A soft lumpy patch, never a ball.</summary>
        internal static double Shape(double x, double y)
        {
            double r = Math.Sqrt(x * x + y * y), a = Math.Atan2(y, x);
            double rim = 0.80 + 0.09 * Math.Sin(3 * a + 0.7) + 0.06 * Math.Sin(5 * a + 2.1) + 0.03 * Math.Sin(9 * a + 4.0);
            double body = 1 - LifeCurve.S(0.35, 1, r / rim);
            double lumps = 0.86 + 0.14 * Math.Sin(6.3 * x + 1.3 + 1.5 * Math.Sin(3.1 * y)) * Math.Cos(5.1 * y + 0.4);
            return Math.Max(0, Math.Min(1, body * lumps));
        }

        /// <summary>A dust colour by day, 0 to 1 each. Near grey throughout: it must never look like a sandstorm.</summary>
        internal static void Colour(DustGround ground, out double r, out double g, out double b)
        {
            switch (ground)
            {
                case DustGround.Road: r = 0.60; g = 0.60; b = 0.59; break;
                case DustGround.Grass: r = 0.62; g = 0.64; b = 0.58; break;
                case DustGround.Sand: r = 0.88; g = 0.86; b = 0.79; break;
                case DustGround.Dirt: r = 0.60; g = 0.57; b = 0.52; break;
                case DustGround.Snow: r = 0.93; g = 0.95; b = 0.98; break;
                case DustGround.Water: r = 0.90; g = 0.93; b = 0.95; break;
                default: r = 0.62; g = 0.61; b = 0.58; break;
            }
        }
    }
}
