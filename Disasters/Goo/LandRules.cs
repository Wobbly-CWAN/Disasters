using System;

namespace Disasters.Goo
{
    /// <summary>What becomes of a falling thing: a cover site of its own, goo that lies, the far sheet's green, a slick,
    /// or nothing (it breaks into spray before it comes down). Warm: the first run of the code, not a thing.</summary>
    internal enum Fate : byte { None, Claim, Goo, Far, Slick, Warm }

    /// <summary>When the cover's sites land (plan-goo-15): by what the leak's bursts have thrown, plus the flight there.
    /// Also the parts of a falling thing's fate that need no game. No Unity types; nothing is made after the constructor.</summary>
    internal sealed class LandRules
    {
        internal const double BlowShare = 0.35, BlowSpread = 6;
        internal const double Gravity = 19.62;
        private const int Entries = 256;

        private readonly double[] _table = new double[Entries];
        // By burst: when its ramp starts after the blow and how long it runs.
        private readonly double[] _from, _long;
        private readonly int[] _chimney;
        private readonly double _step;

        /// <summary>Seconds after the blow that everything has been thrown.</summary>
        internal double End { get; }

        internal LandRules(GooPlan plan)
        {
            var bursts = plan.Bursts;
            _from = new double[bursts.Count];
            _long = new double[bursts.Count];
            _chimney = new int[bursts.Count];
            var weight = new double[bursts.Count];
            int later = 0;
            for (int i = 1; i < bursts.Count; i++) later += bursts[i].Blobs;
            double end = BlowSpread;
            for (int i = 0; i < bursts.Count; i++)
            {
                _from[i] = bursts[i].Time - bursts[0].Time;
                _chimney[i] = bursts[i].Chimney;
                // A burst's hold and fall (EruptRules.Power).
                _long[i] = i == 0 ? BlowSpread : 0.6 + 0.25 * bursts[i].Blobs + 2;
                weight[i] = i == 0 ? (later > 0 ? BlowShare : 1) : (1 - BlowShare) * bursts[i].Blobs / later;
                end = Math.Max(end, _from[i] + _long[i]);
            }
            End = end;
            _step = end / (Entries - 1);
            for (int k = 0; k < Entries; k++)
            {
                double t = k * _step, sum = 0;
                for (int i = 0; i < weight.Length; i++) sum += weight[i] * Math.Max(0, Math.Min(1, (t - _from[i]) / _long[i]));
                _table[k] = Math.Min(1, sum);
            }
            _table[Entries - 1] = 1;
        }

        /// <summary>The share thrown <paramref name="t"/> seconds after the blow.</summary>
        internal double Thrown(double t)
        {
            if (t <= 0) return 0;
            if (t >= End) return 1;
            double at = t / _step;
            int k = Math.Min(Entries - 2, (int)at);
            return _table[k] + (_table[k + 1] - _table[k]) * (at - k);
        }

        /// <summary>The first time after the blow that <paramref name="u"/> has been thrown, and the burst that throws then:
        /// the latest one whose ramp runs (to the table's step).</summary>
        internal double Launch(double u, out int burst)
        {
            double t;
            if (u <= 0) t = 0;
            else
            {
                u = Math.Min(1, u);
                int low = 0, high = Entries - 1;
                while (high - low > 1)
                {
                    int mid = (low + high) / 2;
                    if (_table[mid] >= u) high = mid;
                    else low = mid;
                }
                double wide = _table[high] - _table[low];
                t = (low + (wide > 0 ? (u - _table[low]) / wide : 1)) * _step;
            }
            burst = 0;
            for (int i = 1; i < _from.Length; i++)
                if (t > _from[i] - _step && t <= _from[i] + _long[i] + _step) burst = i;
            return t;
        }

        /// <summary>When a burst's ramp starts after the blow and how long its chimney holds its surge (EruptRules.Power);
        /// the blow's is the whole of its spread.</summary>
        internal void Span(int burst, out double from, out double hold)
        {
            from = _from[burst];
            hold = burst == 0 ? _long[0] : _long[burst] - 2;
        }

        /// <summary>The chimney a burst comes out of.</summary>
        internal int Chimney(int burst) => _chimney[burst];

        /// <summary>Seconds in the air to a place so many metres from the plant.</summary>
        internal static double Flight(double d) => Math.Max(6.5, Math.Min(16, 6.5 + d / 130));

        /// <summary>The cover's level at a distance, <paramref name="since"/> seconds after the blow.</summary>
        internal double Level(double since, double d) => Thrown(since - Flight(d));

        // ------------------------------------------------------------------ the sites of a tile

        internal static bool Has(int mask, int site) => (mask >> site & 1) != 0;

        /// <summary>A piece's site: the slots are site * 4 + quarter.</summary>
        internal static int SiteOf(in BlobRules.Piece p) => p.Slot >> 2;

        /// <summary>The sites that have pieces.</summary>
        internal static int Held(BlobRules.Piece[] pieces, int count)
        {
            int held = 0;
            for (int i = 0; i < count; i++) held |= 1 << SiteOf(pieces[i]);
            return held;
        }

        /// <summary>Each site's moment after the blow, into <paramref name="landAt"/> (16); infinity where it has no piece.
        /// A site's need is the least level at which one of its pieces shows. With <paramref name="thrownAt"/> and
        /// <paramref name="burst"/>, also when its thing leaves and by which burst: all of a burst's leave while it holds.</summary>
        internal void Moments(BlobRules.Piece[] pieces, int count, CoverRules rules, int tx, int tz, float[] landAt,
                              float[] thrownAt = null, byte[] burst = null)
        {
            for (int site = 0; site < BlobRules.Sites; site++)
            {
                double need = double.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    ref readonly var p = ref pieces[i];
                    if (SiteOf(p) == site) need = Math.Min(need, p.Noise / Math.Max(1e-9, rules.Share(p.Far)));
                }
                if (double.IsPositiveInfinity(need))
                {
                    landAt[site] = float.PositiveInfinity;
                    if (thrownAt != null) thrownAt[site] = float.PositiveInfinity;
                    continue;
                }
                double d = CoverRules.Distance(tx * 16.0 + site % BlobRules.Side * 4 + 2, tz * 16.0 + site / BlobRules.Side * 4 + 2);
                double launch = Launch(need, out int b);
                landAt[site] = (float)(launch + Flight(d));
                if (thrownAt == null) continue;
                Span(b, out var from, out var hold);
                thrownAt[site] = (float)(b > 0 ? from + (launch - from) * hold / _long[b] : launch);
                burst[site] = (byte)b;
            }
        }

        /// <summary>The sites whose time has come, added to <paramref name="landed"/>; returns the new ones and sets
        /// <paramref name="next"/> to the least time still to come.</summary>
        internal static int Due(float[] landAt, double since, ref ushort landed, out float next)
        {
            int added = 0;
            next = float.PositiveInfinity;
            for (int site = 0; site < BlobRules.Sites; site++)
            {
                if (Has(landed, site)) continue;
                if (landAt[site] <= since) added |= 1 << site;
                else next = Math.Min(next, landAt[site]);
            }
            landed |= (ushort)added;
            return added;
        }

        /// <summary>The sites whose thing leaves now, added to <paramref name="thrown"/> and returned; none of
        /// <paramref name="taken"/>. Sets <paramref name="next"/> to the least time still to come.</summary>
        internal static int ToThrow(float[] thrownAt, double since, int taken, ref ushort thrown, out float next)
        {
            int added = 0;
            next = float.PositiveInfinity;
            for (int site = 0; site < BlobRules.Sites; site++)
            {
                if (Has(thrown | taken, site)) continue;
                if (thrownAt[site] <= since) added |= 1 << site;
                else next = Math.Min(next, thrownAt[site]);
            }
            thrown |= (ushort)added;
            return added;
        }

        /// <summary>A site is taken by a thing in the air: nothing else gets it, and it lands no later than the thing.</summary>
        internal static void Promise(float[] landAt, ref ushort promised, ref float next, int site, float arrive)
        {
            promised |= (ushort)(1 << site);
            landAt[site] = Math.Min(landAt[site], arrive);
            next = Math.Min(next, landAt[site]);
        }

        /// <summary>The site not in <paramref name="taken"/> whose first piece is nearest within reach and lower than
        /// <paramref name="top"/>: that piece's index, or -1. <paramref name="best"/> holds the least so far, squared and
        /// flat, over tiles. With <paramref name="smalls"/> only sites that begin with a small or a dab.</summary>
        internal static int Unlanded(BlobRules.Piece[] pieces, int count, int taken, double x, double z, double top, bool smalls,
                                     ref double best)
        {
            int found = -1, seen = 0;
            for (int i = 0; i < count; i++)
            {
                ref readonly var p = ref pieces[i];
                int site = SiteOf(p);
                if (Has(seen, site)) continue;
                seen |= 1 << site;
                if (Has(taken, site) || p.Y >= top || smalls && p.Kind == BlobRules.Big) continue;
                double dx = p.X - x, dz = p.Z - z, away = dx * dx + dz * dz;
                if (away > best) continue;
                best = away;
                found = i;
            }
            return found;
        }

        /// <summary>The site of this piece shows for a thing that comes down on it: it has landed, or it is in
        /// <paramref name="coming"/> and lands before the thing is there.</summary>
        private static bool There(in BlobRules.Piece p, int landed, int coming, float[] landAt, CoverRules rules, double level,
                                  double top, double since, double vy)
        {
            int site = SiteOf(p);
            if (Has(landed, site)) return BlobRules.Shown(p, rules, level);
            // A level that isn't full yet may be by then.
            return Has(coming, site) && landAt[site] <= since + Fall(Math.Max(0, top - p.Y), vy)
                   && (level < 1 || BlobRules.Shown(p, rules, level));
        }

        /// <summary>The site that has landed, or will before the thing is there (<paramref name="coming"/>, by
        /// <paramref name="landAt"/>), nearest within reach, by its largest piece that shows: that piece's index, or -1.</summary>
        internal static int Lying(BlobRules.Piece[] pieces, int count, int landed, CoverRules rules, double level, double x, double z,
                                  double top, ref double best, int coming = 0, float[] landAt = null, double since = 0, double vy = 0)
        {
            int found = -1;
            for (int i = 0; i < count; i++)
            {
                ref readonly var p = ref pieces[i];
                int site = SiteOf(p);
                if (!Has(landed | coming, site) || p.Y >= top) continue;
                double dx = p.X - x, dz = p.Z - z, away = dx * dx + dz * dz;
                if (away > best || !There(p, landed, coming, landAt, rules, level, top, since, vy)) continue;
                bool larger = false;
                for (int k = 0; k < count && !larger; k++)
                    larger = SiteOf(pieces[k]) == site && pieces[k].R > p.R
                             && There(pieces[k], landed, coming, landAt, rules, level, top, since, vy);
                if (larger) continue;
                best = away;
                found = i;
            }
            return found;
        }

        /// <summary>A thing's fate by what is there: its own site, goo that lies (small things the other way round), the far
        /// sheet's green where no tile is, a slick on water, else none.</summary>
        internal static Fate Order(bool small, bool unlanded, bool lying, bool tile, bool farGoo, bool water, bool slickRoom)
        {
            if (small && lying) return Fate.Goo;
            if (unlanded) return Fate.Claim;
            if (lying) return Fate.Goo;
            if (!tile && farGoo && !water) return Fate.Far;
            return water && slickRoom ? Fate.Slick : Fate.None;
        }

        // ------------------------------------------------------------------ the balls of a landing

        /// <summary>A ball <paramref name="u"/> of its way out from where the thing hit: how far out it is (eased out), how
        /// high its hop is of the most, and from the two its size.</summary>
        internal static void Pop(double u, out double e, out double hop)
        {
            u = Math.Max(0, Math.Min(1, u));
            e = 1 - (1 - u) * (1 - u);
            hop = 4 * u * (1 - u);
        }

        /// <summary>A ball's size against its end size.</summary>
        internal static double PopSize(double e) => 0.6 + 0.4 * e;

        /// <summary>How high a ball hops, in metres, for its way of <paramref name="flat"/> metres over the ground.</summary>
        internal static double Hop(double flat) => Math.Min(1.4, Math.Max(0.6, 0.35 * flat));

        /// <summary>A landing throws at least so many balls.</summary>
        internal const int BallsLeast = 5;

        /// <summary>A ball is at most this wide, and seen from near at most this share of its distance (about 17 degrees),
        /// but never under the least.</summary>
        internal const double BallMost = 2.2, BallLeast = 0.7, BallShare = 0.30;

        internal static double BallSize(double wide, double away) =>
            Math.Min(Math.Min(wide, BallMost), Math.Max(BallLeast, BallShare * away));

        /// <summary>How far a ball has gone flat into its pat: from 0.6 of its way out to all of it.</summary>
        internal static double Squash(double e) => e <= 0.6 ? 0 : Math.Min(1, (e - 0.6) / 0.4);

        // ------------------------------------------------------------------ the redraws

        /// <summary>Emits this frame so that <paramref name="waiting"/> near tiles, the oldest <paramref name="longest"/>
        /// seconds after its landing, are all drawn by <paramref name="target"/>: at least 1 when any waits, at most
        /// <paramref name="most"/>.</summary>
        internal static int EmitsDue(int waiting, double longest, double dt, double target = 1.0, int most = 12)
        {
            if (waiting <= 0) return 0;
            double left = Math.Max(dt, target - longest);
            return Math.Max(1, Math.Min(most, (int)Math.Ceiling(waiting * dt / left)));
        }

        /// <summary>An urgent tile is drawn as if it had waited this much longer.</summary>
        internal const double UrgentLead = 0.4;

        /// <summary>Of <paramref name="n"/> tiles waiting to be drawn, those to draw first, as indices into
        /// <paramref name="into"/>: by the oldest <paramref name="since"/>, an urgent one as if <see cref="UrgentLead"/>
        /// older, so nothing is passed over for more than that. Returns how many, at most the length of
        /// <paramref name="into"/>.</summary>
        internal static int Oldest(float[] since, bool[] urgent, int n, int[] into)
        {
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                int at = count;
                while (at > 0 && Before(since, urgent, i, into[at - 1])) at--;
                if (at >= into.Length) continue;
                if (count < into.Length) count++;
                for (int k = count - 1; k > at; k--) into[k] = into[k - 1];
                into[at] = i;
            }
            return count;
        }

        private static bool Before(float[] since, bool[] urgent, int a, int b) =>
            since[a] - (urgent[a] ? UrgentLead : 0) < since[b] - (urgent[b] ? UrgentLead : 0);

        // ------------------------------------------------------------------ the flight

        /// <summary>Where a thing that takes <paramref name="time"/> seconds from <paramref name="from"/> to
        /// <paramref name="to"/> is after <paramref name="a"/> of them, and its speed there.</summary>
        internal static void Arc(V3 from, V3 to, double time, double a, out V3 at, out V3 speed)
        {
            double vx = (to.X - from.X) / time, vy = (to.Y - from.Y) / time + Gravity * time / 2, vz = (to.Z - from.Z) / time;
            at = new V3(from.X + vx * a, from.Y + vy * a - Gravity * a * a / 2, from.Z + vz * a);
            speed = new V3(vx, vy - Gravity * a, vz);
        }

        /// <summary>Seconds to fall <paramref name="drop"/> metres, going up at <paramref name="vy"/> now.</summary>
        internal static double Fall(double drop, double vy) => (vy + Math.Sqrt(vy * vy + 2 * Gravity * drop)) / Gravity;

        /// <summary>The height's step of a thing with a fate: exact at any frame time, so that it gets where it was aimed.</summary>
        internal static void Step(ref float y, ref float vy, float dt)
        {
            y += vy * dt - 0.5f * (float)Gravity * dt * dt;
            vy -= (float)Gravity * dt;
        }
    }
}
