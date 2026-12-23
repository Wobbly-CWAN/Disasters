using System;
using System.Collections.Generic;

namespace Disasters
{
    /// <summary>The numbers of the storm's own lightning and darkness, without the game. Metres and seconds.</summary>
    internal static class BoltPlan
    {
        internal const double MinGap = 7, MaxGap = 14, Near = 120, Far = 300;
        internal const double FlashSeconds = 0.28, SoundSpeed = 340;
        internal const double DarkenSeconds = 15;
        internal const float NightWeight = 0.3f, FlashWeight = 0.3f;
        private const int Tries = 16;

        internal static double Gap(Rng rng) => rng.Range(MinGap, MaxGap);

        /// <summary>A strike from <see cref="Near"/> to <see cref="Far"/> from the nearest player.</summary>
        /// <returns>False with no player, or no such spot found.</returns>
        internal static bool Place(Rng rng, IReadOnlyList<Point2> players, out Point2 at, out double nearest)
        {
            at = default;
            nearest = 0;
            if (players.Count == 0) return false;
            for (int i = 0; i < Tries; i++)
            {
                var round = players[Math.Min(players.Count - 1, (int)(rng.Next01() * players.Count))];
                double angle = rng.Range(0, 2 * Math.PI), radius = rng.Range(Near, Far);
                at = new Point2(round.X + radius * Math.Sin(angle), round.Z + radius * Math.Cos(angle));
                nearest = double.MaxValue;
                foreach (var player in players) nearest = Math.Min(nearest, player.DistanceTo(at));
                if (nearest >= Near - 1e-6) return true;
            }
            return false;
        }

        /// <summary>The line this long after a strike: on, off, on. Never faster, for photosensitive players.</summary>
        internal static bool Lit(double since) => since >= 0 && (since < 0.12 || (since >= 0.2 && since < FlashSeconds));

        /// <summary>The dark storm tint's weight.</summary>
        /// <param name="eased">0 to 1: how far the storm has darkened.</param>
        /// <param name="night">0 by day, 1 at night.</param>
        internal static float StormWeight(float eased, float night, bool flashing)
        {
            float weight = eased * (1 + (NightWeight - 1) * night);
            return flashing ? Math.Min(weight, FlashWeight) : weight;
        }
    }
}
