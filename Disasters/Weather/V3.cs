using System;

namespace Disasters.Weather
{
    /// <summary>A plain vector, so the forces run in the tests without the game.</summary>
    internal struct V3
    {
        internal double X, Y, Z;

        internal V3(double x, double y, double z) { X = x; Y = y; Z = z; }

        internal double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        internal V3 Flat => new V3(X, 0, Z);
        internal V3 Clamped(double most)
        {
            double length = Length;
            return length > most ? this * (most / length) : this;
        }

        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, double s) => new V3(a.X * s, a.Y * s, a.Z * s);
    }
}
