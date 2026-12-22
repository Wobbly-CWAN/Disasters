using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>What targeting needs to know about one player.</summary>
    internal struct TargetPlayer
    {
        internal int Key;
        internal bool HasPosition, Dead, InCutscene, InSpecialScene, UnderCover, Seated;
        internal double X, Y, Z;
        /// <summary>The terrain under them, or NaN where none is loaded.</summary>
        internal double Ground;

        internal Point2 Point => new Point2(X, Z);
    }

    /// <summary>A is in the open on land, B under cover, C at sea or flying.</summary>
    internal enum TargetTier { A, B, C, None }

    /// <summary>Who a tornado heads for, chosen once when it is planned.</summary>
    internal static class Targets
    {
        private const double Lowest = -15, FlyingHeight = 25;

        internal static TargetTier Tier(TargetPlayer p)
        {
            if (!p.HasPosition || p.Dead || p.InCutscene || p.InSpecialScene || p.Y < Lowest
                || Math.Abs(p.X) > PathBuilder.Edge || Math.Abs(p.Z) > PathBuilder.Edge) return TargetTier.None;
            bool sea = p.Ground < PathBuilder.SeaLevel;
            bool flying = p.Seated && p.Y - Math.Max(p.Ground, PathBuilder.SeaLevel) > FlyingHeight;
            if (sea || flying) return TargetTier.C;
            return p.UnderCover ? TargetTier.B : TargetTier.A;
        }

        /// <summary>The players of the best tier that has anyone; empty for nobody.</summary>
        internal static List<TargetPlayer> Best(IReadOnlyList<TargetPlayer> players)
        {
            var best = new List<TargetPlayer>();
            var tier = TargetTier.None;
            foreach (var p in players)
            {
                var t = Tier(p);
                if (t > tier || t == TargetTier.None) continue;
                if (t < tier) best.Clear();
                tier = t;
                best.Add(p);
            }
            return best;
        }

        /// <summary>Targets for <paramref name="count"/> tornados: the best tier shuffled and dealt out, so two get two
        /// players when they can. Empty for nobody.</summary>
        internal static List<TargetPlayer> Deal(IReadOnlyList<TargetPlayer> players, int count, Rng rng)
        {
            var best = Best(players);
            var dealt = new List<TargetPlayer>();
            if (best.Count == 0) return dealt;
            for (int i = best.Count - 1; i > 0; i--)
            {
                int j = (int)(rng.Next01() * (i + 1));
                var swap = best[i];
                best[i] = best[j];
                best[j] = swap;
            }
            for (int i = 0; i < count; i++) dealt.Add(best[i % best.Count]);
            return dealt;
        }
    }
}
