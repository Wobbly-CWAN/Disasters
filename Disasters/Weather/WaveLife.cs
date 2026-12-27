using System;

namespace Disasters.Weather
{
    /// <summary>What a surge's front does by itself while it runs: where along it the lip breaks, how its crest heaves, and
    /// how far each sheet of foam has come. Formulas of the place along the front and the surge's own seconds, so every
    /// player sees the same and nothing repeats. Only what is drawn goes by it: nothing is pushed. No Unity.</summary>
    internal static class WaveLife
    {
        /// <summary>A foam sheet's life, seconds, on a big wave and on a small one: the streaks', the foot's and the cap's.</summary>
        internal static readonly double[] StreaksLast = { 2.3, 1.7 }, FootLasts = { 2.3, 1.7 }, CapLasts = { 2.6, 2.3 };
        /// <summary>A sheet shows nothing for this share of its life at both ends, where it starts again elsewhere.</summary>
        internal const double Rest = 0.05;
        private const double Big = 0.16, Fine = 0.02;

        /// <summary>One sheet of foam at one column.</summary>
        internal struct Sheet
        {
            /// <summary>How far through its life it is, 0 to 1, how much it shows as it comes, and how far gone it is: 0 whole to
            /// 1 gone everywhere.</summary>
            internal double Part, Shows, Gone;
            /// <summary>Which life this is.</summary>
            internal int Turn;
            /// <summary>Where along the picture this life looks, a share of its width.</summary>
            internal double Shift;
        }

        /// <summary>The two sheets of a layer take turns, half a life apart, so one is always whole.</summary>
        /// <param name="late">How far this place is ahead of the others, in lives.</param>
        internal static Sheet Turn(double t, double lasts, int which, double late, int seed)
        {
            double at = t / lasts + late + 0.5 * which, turn = Math.Floor(at);
            var sheet = new Sheet { Part = at - turn, Turn = (int)turn };
            sheet.Shows = SurgeMap.Smooth(Rest, 0.17, sheet.Part);
            sheet.Gone = Math.Max(0, Math.Min(1, (sheet.Part - 0.66) / (1 - Rest - 0.66)));
            sheet.Shift = Dot((int)turn, which, seed);
            return sheet;
        }

        /// <summary>What is left at one spot of a sheet that goes: it breaks up in patches, it doesn't fade as a whole.</summary>
        internal static double Left(in Sheet sheet, double u, double up, int seed) =>
            sheet.Gone <= 0 ? 1 : sheet.Gone >= 1 ? 0 : 1 - SurgeMap.Smooth(0, 0.5, 1.5 * sheet.Gone - Noise(u, up, seed));

        /// <summary>How far ahead of the others a place's sheets are, so that the foam doesn't start everywhere at once. Even
        /// where the columns are far apart: neighbours have to be in the same life.</summary>
        internal static double Late(double u, double step) => 0.9 * Noise(u / 170, 0.5, 401) * (1 - SurgeMap.Smooth(4, 12, step));

        /// <summary>How far out the lip is thrown, 0 to 1: it breaks in places that run along the front, folds and comes out
        /// again.</summary>
        internal static double Fold(double u, double t, double small)
        {
            double fold = small < 1 ? Thrown(u, t, 1) : 0;
            return small > 0 ? fold + (Thrown(u, t, 0.45) - fold) * small : fold;
        }

        private static double Thrown(double u, double t, double size)
        {
            double along = u / size, at = t / Math.Sqrt(size);
            double n = 0.62 * Noise((along - 9 * at) / 75, at / 6.5, 402) + 0.38 * Noise((along + 5 * at) / 34, at / 3.6, 403);
            return SurgeMap.Smooth(0.27, 0.60, n);
        }

        /// <summary>The crest's heave as a share of the wave's height; what is finer than the columns is left out.</summary>
        internal static double Heave(double u, double t, double step) =>
            Big * (Noise((u - 13 * t) / 75, t / 2.8, 404) - 0.5) * (1 - SurgeMap.Smooth(12, 30, step))
            + Fine * (Noise((u + 6 * t) / 15, t / 1.1, 405) - 0.5) * (1 - SurgeMap.Smooth(4, 9, step));

        /// <summary>The foam rolling at the foot, 0 to 1.</summary>
        internal static double Churn(double u, double t, double step) =>
            Noise((u + 4 * t) / 13, t / 0.8, 406) * (1 - SurgeMap.Smooth(5, 11, step));

        /// <summary>Smooth noise, 0 to 1, over a net of whole numbers.</summary>
        internal static double Noise(double x, double y, int seed)
        {
            double fx = Math.Floor(x), fy = Math.Floor(y);
            int i = (int)fx, j = (int)fy;
            x -= fx;
            y -= fy;
            x = x * x * x * (x * (x * 6 - 15) + 10);
            y = y * y * y * (y * (y * 6 - 15) + 10);
            double a = Dot(i, j, seed), b = Dot(i + 1, j, seed), c = Dot(i, j + 1, seed), d = Dot(i + 1, j + 1, seed);
            double low = a + (b - a) * x, high = c + (d - c) * x;
            return low + (high - low) * y;
        }

        internal static double Dot(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2147483647u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 15;
                h *= 2246822519u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777216.0;
            }
        }
    }
}
