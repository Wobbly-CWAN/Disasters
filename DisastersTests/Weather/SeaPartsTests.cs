using System;
using Disasters.Weather;

namespace DisastersTests.Weather;

/// <summary>The sea's level, people and props on the waves, boats at anchor and the storm's sound (B440 on).</summary>
internal static class SeaPartsTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Level();
    }

    private static void Level()
    {
        SeaDepth.Load();
        WaveField.Set(12, 1);
        // Open sea and the island's middle.
        const double x = -900, z = -900, t = 33.3;
        double wave = WaveField.Height(x, z, t), surface = Sea.Surface(x, z, t), depth = Sea.Depth(x, z), land = Sea.Depth(0, 0);
        bool before = Sea.Level == Sea.Flat && surface == 6.5 + wave && depth == SeaDepth.At(x, z) && depth > 0 && land == 0;
        Sea.SetLevel(11.5);
        double higher = Sea.Surface(x, z, t), deeper = Sea.Depth(x, z), still = Sea.Depth(0, 0);
        double met = Sea.Met(x, z, t, true), flat = Sea.Met(x, z, t, false);
        Sea.SetLevel(Sea.Flat);
        _check("B440 the level in one place: a raised sea is higher and deeper, land stays 0",
               before && Math.Abs(higher - surface - 5) < 1e-9 && Math.Abs(deeper - depth - 5) < 1e-9 && still == 0,
               $"surface {surface:F2} to {higher:F2}, depth {depth:F1} to {deeper:F1}, land {land} and {still}");
        _check("B440 the height asked for is the waves', and the flat level without them",
               met == 11.5 + wave && flat == 11.5 && Sea.Met(x, z, t, false) == 6.5 && wave != 0, $"{met:F2} and {flat:F2}");
        WaveField.Set(0, 1);
    }
}
