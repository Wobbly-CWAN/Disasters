using System;

namespace Disasters.Water
{
    /// <summary>Paper and leaves: afloat on the water, and lying where it left them. Without the game.</summary>
    internal static class BitRules
    {
        /// <summary>Drawn this far over the water, lying this far over the floor.</summary>
        internal const double Over = 0.04, Rest = 0.03;
        /// <summary>New ones: this deep water at least, this far from a player; past <see cref="Far"/> from all they go.</summary>
        internal const double Depth = 0.25, From = 5, To = 40, Far = 55, Roof = 30;
        internal const double Swirl = 0.1, Flat = 0.95, Grow = 1, Shrink = 1;
        internal const int Tries = 3, Colours = 5;

        internal struct Bit
        {
            internal double X, Y, Z, Floor, Surface, Uy, FlowX, FlowZ, Phase;
            /// <summary>The floor's normal, up.</summary>
            internal double Normal;
            internal float Size, Born;
            internal int Colour;
            internal bool Lies;
            /// <summary>A wall turned it round.</summary>
            internal bool Turned;
            /// <summary>When it began to shrink away, 0 for not.</summary>
            internal float Going;
        }

        internal static int Cap(int tier, bool none, double mess) => none ? 0 : (int)Math.Round(Tiers.Bits[tier] * mess);

        /// <summary>A new one's size, one in seven a sheet, and its colour.</summary>
        internal static void Draw(Rng rng, ref Bit bit)
        {
            bool sheet = rng.Next01() < 1.0 / 7;
            bit.Size = sheet ? 0.5f : (float)rng.Range(0.12, 0.35);
            bit.Colour = sheet ? 2 : (int)(rng.Next01() * Colours);
            bit.Phase = rng.Range(0, 2 * Math.PI);
        }

        /// <summary>The quarter that asks the sea in this step, and the one that asks for its floor and walls.</summary>
        internal static bool Asks(int index, int step) => (index + step) % 4 == 0;
        internal static bool Looks(int index, int step) => (index + step) % 4 == 2;

        /// <summary>One step of one that floats: with the water, the current and its own slow swirl.</summary>
        internal static void Float(ref Bit bit, double driftX, double driftZ, double now, double seconds)
        {
            if (bit.Lies) return;
            double turn = bit.Phase + 0.2 * now, way = bit.Turned ? -seconds : seconds;
            bit.X += (driftX + bit.FlowX + Swirl * Math.Sin(turn)) * way;
            bit.Z += (driftZ + bit.FlowZ + Swirl * Math.Cos(turn)) * way;
            bit.Surface += bit.Uy * seconds;
        }

        /// <summary>It lies where the water left it, and floats again when that covers it. On a slope it goes.</summary>
        internal static void Settle(ref Bit bit, float now)
        {
            bool under = bit.Surface >= bit.Floor + Rest;
            if (bit.Going > 0f) return;
            if (bit.Lies)
            {
                if (bit.Surface > bit.Floor + Rest) bit.Lies = false;
            }
            else if (!under)
            {
                bit.Lies = true;
                if (bit.Normal < Flat) bit.Going = now;
            }
            bit.Y = bit.Lies ? bit.Floor + Rest : Math.Max(bit.Surface + Over, bit.Floor + Rest);
        }

        /// <summary>Its size as it shows: it grows in, and shrinks away.</summary>
        internal static double Shown(in Bit bit, float now)
        {
            double share = Math.Min(1, (now - bit.Born) / Grow);
            if (bit.Going > 0f) share *= Math.Max(0, 1 - (now - bit.Going) / Shrink);
            return bit.Size * Math.Max(0, share);
        }
    }
}
