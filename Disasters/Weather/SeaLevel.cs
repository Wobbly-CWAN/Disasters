namespace Disasters.Weather
{
    /// <summary>Where the sea stands, without the game: the one place for its level. <c>RaisedSea</c> moves it.</summary>
    internal static partial class Sea
    {
        /// <summary>The game's sea level.</summary>
        internal const double Flat = 6.5;

        /// <summary>The sea's level now, waves aside.</summary>
        internal static double Level { get; private set; } = Flat;

        internal static void SetLevel(double y) => Level = y;

        /// <summary>The water's height at a place and time, waves and all: what the boats ride.</summary>
        internal static double Surface(double x, double z, double t) => Level + WaveField.Height(x, z, t);

        /// <summary>The water at a place and time, its height over <see cref="Level"/>. Everything that moves in the sea asks here.</summary>
        /// <param name="less">As <see cref="SeaShape.At(double, double, double, double, double, double[], out WavePoint)"/> has it.</param>
        internal static void At(double x, double z, double t, double[] less, out WavePoint p)
        {
            SeaDepth.Shore(x, z, Level, out var place);
            WaveField.Shape.At(x, z, t, place, less, out p);
            Stirs.At(x, z, t, ref p);
        }

        /// <summary>The ground at a place, road or square and all.</summary>
        internal static double Ground(double x, double z) => SeaDepth.Bed(x, z) + SeaDepth.Paving(x, z);

        /// <summary>Metres of water, over land a raised sea has covered too; 0 where it is dry.</summary>
        internal static double Depth(double x, double z) => SeaDepth.At(x, z);

        /// <summary>The water anyone meets: the game's flat sea until ours is high enough to hold boats.</summary>
        internal static double Met(double x, double z, double t, bool waves) => waves ? Surface(x, z, t) : Level;
    }
}
