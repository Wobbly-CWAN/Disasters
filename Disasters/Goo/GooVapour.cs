using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>Green vapour rising from the goo that lies (plan-goo-17 1): wisps near a camera, a thin haze far off and from
    /// the air, one particle system. Looks only, every PC by itself. Broken once, it stops and the leak goes on.</summary>
    internal static class GooVapour
    {
        internal static bool On = true;
        /// <summary>Scales how many and how dense, up to 1.5. The self-test sets it.</summary>
        internal static double Amount = 1.0;

        private const int Most = 400, Tries = 12, MostVents = 40;
        // Wisps rise within Near of a camera, most of them within Close; the haze from HazeFrom on, small up to HazeFull.
        private const float Near = 70f, Close = 22f, High = 6f, HazeFrom = 30f, HazeFull = 110f, MostOwed = 8f;
        internal static readonly int[] Caps = { 240, 160 };
        private static readonly double[] MeanLife = { 7, 9.5 };
        // Paler than the goo, which glows a full green under it: a wisp has to show against goo, walls and sky alike.
        private static readonly Color Body = new Color(0.38f, 0.80f, 0.30f), Lit = new Color(0.70f, 1.00f, 0.50f);
        /// <summary>The eruption's governor counts for the vapour no lower than this: on a slow PC (the laptop: 0.34) a third
        /// of the wisps was too few to be seen, and they cost a tenth of a millisecond (run look1).</summary>
        private const double GovernorLeast = 0.75;
        internal static double Governor => Math.Max(GovernorLeast, GooErupt.GovernorNow);

        /// <summary>A place the goo smokes from for a while: its wisps follow each other up as one plume.</summary>
        private struct Vent
        {
            internal Vector3 At;
            internal float R, Glow, Left, Next;
        }

        private static readonly Vent[] Vents = new Vent[MostVents];
        private static int _vents;
        /// <summary>What making the particle system took, once; for the self-test's worst frame.</summary>
        internal static double MadeMs;
        /// <summary>The longest switching of the system back on, and the most puffs in a frame.</summary>
        internal static double WokeMs;
        internal static int MostShown;
        internal static int VentCount => _vents;

        private struct Wisp
        {
            internal Vector3 At, Speed;
            /// <summary><see cref="Size"/>: the piece's radius for a wisp, 0 to 1 for the haze.</summary>
            internal float Age, Life, Size, Turn, Base, Glow;
            internal byte Kind;
        }

        private static readonly Wisp[] Wisps = new Wisp[Most];
        private static readonly int[] Live = new int[2], Wanted = new int[2];
        private static readonly double[] Owed = new double[2];
        private static Puffs _puffs;
        private static Rng _rng;
        private static Vector3 _wind;
        private static int _count, _turn;
        private static bool _broken;

        // For the self-test: the cost of the last frame of this and the fog's tick, and how many there were.
        internal static double LastMs;
        internal static int Timed;
        internal static int Alive(int kind) => Live[kind];
        internal static int Target(int kind) => Wanted[kind];

        internal static void Begin(GooPlan plan)
        {
            Clear();
            _broken = false;
            _rng = new Rng(plan.Seed ^ 0x5fa90u);
            _wind = new Vector3((float)plan.WindX, 0f, (float)plan.WindZ);
            _turn = 0;
        }

        /// <summary>All of it gone at once; the system stays for the next leak, switched off. Harmless twice.</summary>
        internal static void Clear()
        {
            _count = _vents = 0;
            Array.Clear(Live, 0, Live.Length);
            Array.Clear(Wanted, 0, Wanted.Length);
            Array.Clear(Owed, 0, Owed.Length);
            Hide();
        }

        private static void Hide()
        {
            if (_puffs == null || !_puffs.System) return;
            var o = _puffs.System.gameObject;
            if (!o.activeSelf) return;
            _puffs.Hide();
            o.SetActive(false);
        }

        internal static void Frame(float dt)
        {
            if (_broken || _rng == null) return;
            try { Run(dt); }
            catch (Exception e)
            {
                Plugin.Write.LogWarning("the goo's vapour stops: " + e);
                _broken = true;
                try { Clear(); }
                catch (Exception) { }
            }
        }

        private static void Run(float dt)
        {
            // Stopped, and the leak's view is gone: nothing of it is left behind.
            if (!GooEvent.Live && !GooView.Standing)
            {
                if (_count > 0) Clear();
                else Hide();
                return;
            }
            bool make = On && GooCover.Rules != null && GooCover.On;
            double strength = make ? VapourRules.Strength(GooCover.Since, GooCover.Lying) : 0;
            double governor = Governor;
            for (int k = 0; k < 2; k++) Wanted[k] = make ? VapourRules.Target(Caps[k], Amount, strength, governor) : 0;
            if (_count == 0 && Wanted[0] == 0 && Wanted[1] == 0)
            {
                Hide();
                return;
            }
            if (_puffs == null || !_puffs.System)
            {
                _count = 0;
                Array.Clear(Live, 0, Live.Length);
                if (!LookAssets.Done) return;
                var look = LookAssets.Dust ?? LookAssets.Cloud;
                if (look == null) return;
                long began = System.Diagnostics.Stopwatch.GetTimestamp();
                _puffs = new Puffs(null, "goo vapour", look, Most);
                MadeMs = (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            }
            else if (!_puffs.System.gameObject.activeSelf)
            {
                long began = System.Diagnostics.Stopwatch.GetTimestamp();
                _puffs.System.gameObject.SetActive(true);
                _puffs.System.Play();
                WokeMs = Math.Max(WokeMs, (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            }
            if (make) Make(dt);
            Step(dt);
            MostShown = Math.Max(MostShown, _count);
            _puffs.Flush();
            if (_count == 0 && !make) Hide();
        }

        private static void Make(float dt)
        {
            for (int k = 0; k < 2; k++) Owed[k] = Math.Min(MostOwed, Owed[k] + Wanted[k] / MeanLife[k] * dt);
            // Vents that are spent or left behind go; the others puff in their turn.
            for (int i = 0; i < _vents;)
            {
                ref var vent = ref Vents[i];
                vent.Left -= dt;
                vent.Next -= dt;
                if (vent.Left <= 0f || Nearest(vent.At) > Near + 15f)
                {
                    Vents[i] = Vents[--_vents];
                    continue;
                }
                if (vent.Next <= 0f && Due(VapourRules.Wisp) && _count < Most)
                {
                    vent.Next = (float)_rng.Range(0.5, 1.0);
                    Owed[VapourRules.Wisp] -= 1;
                    Live[VapourRules.Wisp]++;
                    var from = vent.At + new Vector3((float)_rng.Range(-0.25, 0.25), 0f, (float)_rng.Range(-0.25, 0.25)) * vent.R;
                    Wisps[_count++] = new Wisp
                    {
                        Kind = VapourRules.Wisp, At = from, Base = from.y, Speed = _wind * 0.25f, Life = (float)_rng.Range(5.5, 8.5),
                        Size = vent.R, Turn = (float)_rng.Range(0, 360), Glow = vent.Glow,
                    };
                }
                i++;
            }
            for (int tries = Tries; tries > 0 && (_vents < MostVents || _count < Most && Due(VapourRules.Haze)); tries--)
            {
                uint roll = (uint)(_rng.Next01() * 4294967296.0);
                if (!GooPool.VapourSite(ref _turn, roll, out var at, out var r, out var far)) continue;
                float away = Nearest(at);
                if (away < Near && _vents < MostVents)
                {
                    // Most of them close by, where they are seen.
                    if (away > Close && _rng.Next01() > Close / away) continue;
                    // And most at the camera's own height: a roof's plume is seen from the air, seldom from the street.
                    if (at.y - NearestY(at) > High && _rng.Next01() > 0.3) continue;
                    Vents[_vents++] = new Vent
                    {
                        At = at, R = r, Glow = (float)VapourRules.Plant(far), Left = (float)_rng.Range(8, 16), Next = (float)_rng.Range(0, 1),
                    };
                    continue;
                }
                if (away < HazeFrom || !Due(VapourRules.Haze) || _count >= Most) continue;
                Owed[VapourRules.Haze] -= 1;
                Live[VapourRules.Haze]++;
                at.y += 1.5f;
                Wisps[_count++] = new Wisp
                {
                    Kind = VapourRules.Haze, At = at, Base = at.y, Speed = _wind * 0.1f, Life = (float)_rng.Range(8, 11),
                    Size = (float)(_rng.Next01() - 0.8 * (1 - LifeCurve.S(HazeFrom, HazeFull, away))),
                    Turn = (float)_rng.Range(0, 360), Glow = (float)VapourRules.Plant(far),
                };
            }
        }

        private static bool Due(int kind) => Owed[kind] >= 1 && Live[kind] < Wanted[kind];

        private static float Nearest(Vector3 at)
        {
            float nearest = float.MaxValue;
            for (int i = 0; i < GooCover.EyeCount; i++) nearest = Mathf.Min(nearest, (at - GooCover.Eyes[i]).sqrMagnitude);
            return Mathf.Sqrt(nearest);
        }

        // The height of the camera nearest a place.
        private static float NearestY(Vector3 at)
        {
            float nearest = float.MaxValue, y = at.y;
            for (int i = 0; i < GooCover.EyeCount; i++)
            {
                float d = (at - GooCover.Eyes[i]).sqrMagnitude;
                if (d >= nearest) continue;
                nearest = d;
                y = GooCover.Eyes[i].y;
            }
            return y;
        }

        private static void Step(float dt)
        {
            float night = SkyColours.NightShare(), amount = (float)Math.Min(1.5, Amount);
            for (int i = 0; i < _count;)
            {
                ref var one = ref Wisps[i];
                one.Age += dt;
                if (one.Age >= one.Life)
                {
                    Live[one.Kind]--;
                    Wisps[i] = Wisps[--_count];
                    continue;
                }
                bool wisp = one.Kind == VapourRules.Wisp;
                float share = one.Age / one.Life;
                one.At += one.Speed * dt;
                one.At.y += (wisp ? Mathf.Lerp(1.7f, 0.8f, share) : 0.15f) * dt;
                float size = (float)VapourRules.Size(one.Kind, one.Size, one.Age, one.Life, one.Size);
                var at = one.At;
                if (wisp) at += new Vector3(Mathf.Sin(one.Age * 0.9f + one.Turn), 0f, Mathf.Cos(one.Age * 0.7f + one.Turn * 2f)) * (size * 0.15f);
                // A camera inside it isn't in a green screen.
                float alpha = Mathf.Min(0.8f, (float)(VapourRules.Alpha(one.Kind, one.Age, one.Life, one.At.y - one.Base)
                                                      * LifeCurve.S(0.5, 1.2, Nearest(at) / size)) * one.Glow * amount);
                // Lit by the goo below: the foot keeps its light at night.
                float young = wisp ? 1f - (float)LifeCurve.S(0.05, 0.45, share) : 0.5f;
                var colour = Color.Lerp(Body, Lit, wisp ? 0.7f * young : 0.45f);
                colour *= Mathf.Lerp(1f - 0.3f * night, 1f, 0.8f * young);
                _puffs.Add(at, size, alpha, colour, one.Turn + one.Age * 6f);
                i++;
            }
        }
    }
}
