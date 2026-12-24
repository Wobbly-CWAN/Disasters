namespace Disasters.Weather
{
    internal static partial class ModSea
    {
        /// <summary>A current's speed at a place, sideways. In plain numbers, so the rest of the mod can give one.</summary>
        internal delegate void Current(double x, double z, out double vx, out double vz);

        /// <summary>The sea at a place: its surface, the slope there, how fast the surface rises and the water's speed.
        /// Without the game, so that the flood's forces run in the tests.</summary>
        internal struct Meeting
        {
            internal double Surface, Gx, Gz, Uy;
            internal V3 Flow;
        }
    }
}
