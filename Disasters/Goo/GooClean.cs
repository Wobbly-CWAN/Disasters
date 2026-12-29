using System;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The clean-up after the last blob (plan-goo-23 1.7).</summary>
    internal static class GooClean
    {
        /// <summary>How fast the goo dries: the self-test sets it.</summary>
        internal static double Rate = 1;
        internal static readonly Ledger Ledger = new Ledger();

        private static Puddle _drying;
        private static float _pick;
        private static readonly bool[] Parked = new bool[128];
        private static readonly double[] Far = new double[128];

        internal static void Begin()
        {
            _drying = null;
            _pick = 0f;
        }

        internal static void Step(float seconds)
        {
            _pick -= seconds;
            if (_pick <= 0f || _drying == null || _drying.Gone || _drying.Amount <= 0)
            {
                _pick = 0.5f;
                _drying = Next();
            }
            if (_drying == null) return;
            // Only car splats left: they dry as one of them would.
            double laid = Math.Max(Ledger.Laid, GooPlan.CarWeight);
            Puddles.Take(_drying, CleanRules.Dry(seconds * Rate, laid) / _drying.Weight, false);
        }

        private static Puddle Next()
        {
            var list = Puddles.List;
            int n = 0;
            var map = new Puddle[Parked.Length];
            foreach (var p in list)
            {
                if (p.Fading > 0 || p.Amount <= 0 || n >= map.Length) continue;
                map[n] = p;
                Parked[n] = p.Parked;
                double near = double.MaxValue;
                foreach (var player in Net.LocalPlayers)
                    if (player.Position.HasValue) near = Math.Min(near, Vector3.Distance(player.Position.Value, p.Place.Point));
                Far[n] = near;
                n++;
            }
            int best = CleanRules.NextToDry(Parked, Far, n);
            return best < 0 ? null : map[best];
        }

        internal static void End()
        {
            Drop();
            GooEvent.All(GooTexts.Dried);
        }

        /// <summary>Over without a word.</summary>
        internal static void Drop() => _drying = null;
    }
}
