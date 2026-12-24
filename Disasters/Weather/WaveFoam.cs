using System;

namespace Disasters.Weather
{
    /// <summary>The foam a camera's white tops leave behind: a map of 128 x 128 cells of 5 m, fixed to the world and wrapping
    /// round, that fades.</summary>
    internal sealed class WaveFoam
    {
        private const int Cells = 128;
        private const double Cell = 5, Lasts = 2.5;
        private readonly float[] _foam = new float[Cells * Cells];
        // The world's cell each one stands for.
        private readonly int[] _x = new int[Cells * Cells], _z = new int[Cells * Cells];

        internal void Fade(double seconds)
        {
            float left = (float)Math.Exp(-seconds / Lasts);
            for (int i = 0; i < _foam.Length; i++) _foam[i] *= left;
        }

        /// <summary>Writes <paramref name="wide"/> cells each way, the higher value stays.</summary>
        internal void Put(double x, double z, double value, int wide)
        {
            int i = (int)Math.Floor(x / Cell), j = (int)Math.Floor(z / Cell);
            for (int a = 0; a < wide; a++)
                for (int b = 0; b < wide; b++)
                {
                    int at = ((i + a) & (Cells - 1)) * Cells + ((j + b) & (Cells - 1));
                    if (_x[at] != i + a || _z[at] != j + b)
                    {
                        _x[at] = i + a;
                        _z[at] = j + b;
                        _foam[at] = 0;
                    }
                    if (value > _foam[at]) _foam[at] = (float)value;
                }
        }

        /// <summary>Between the four cells round a place.</summary>
        internal double Sample(double x, double z)
        {
            double u = x / Cell - 0.5, v = z / Cell - 0.5;
            int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
            u -= i;
            v -= j;
            double sum = 0;
            for (int a = 0; a < 2; a++)
                for (int b = 0; b < 2; b++)
                {
                    int at = ((i + a) & (Cells - 1)) * Cells + ((j + b) & (Cells - 1));
                    if (_x[at] == i + a && _z[at] == j + b) sum += _foam[at] * (a == 1 ? u : 1 - u) * (b == 1 ? v : 1 - v);
                }
            return sum;
        }
    }
}
