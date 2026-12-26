namespace Disasters.Weather
{
    internal static partial class RaisedSea
    {
        /// <summary>The trigger box's height and its centre's height over the tile, for a level, from what they are at the flat
        /// one: the box grows upward and its bottom stays where it was.</summary>
        internal static void Box(double level, double size, double centre, out double grown, out double middle)
        {
            double rise = level - Sea.Flat;
            grown = size + rise;
            middle = centre - rise / 2;
        }
    }
}
