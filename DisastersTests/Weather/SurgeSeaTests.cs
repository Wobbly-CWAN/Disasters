using System;
using Disasters.Weather;
using V3 = Disasters.Weather.V3;

namespace DisastersTests.Weather;

/// <summary>The surge in the sea everything asks, and in the drawn one: B920 on.</summary>
internal static class SurgeSeaTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        SeaDepth.Load();
        if (SeaDepth.Error != null)
        {
            _check("B920 the bed map is there to run over", false, SeaDepth.Error);
            return;
        }
        AsBefore();
    }

    // The bits of the sea without a surge, as taken before the surge was put into it. A change of the storm's waves on purpose
    // gives new numbers.
    private const ulong Answers = 0x5B08FA8FD2A541AA, Picture = 0xB1ADA44791E9B0DF;

    private static void AsBefore()
    {
        ulong answers = Without(), picture = Drawn();
        _check("B920 without a surge the sea answers with the same bits as before", answers == Answers, $"0x{answers:X16}");
        _check("B920 and is drawn with them", picture == Picture, $"0x{picture:X16}");
    }

    private static void Add(ref ulong hash, double v) => hash = (hash ^ (ulong)BitConverter.DoubleToInt64Bits(v)) * 0x100000001b3UL;

    private static void Level(double level)
    {
        Sea.SetLevel(level);
        ShoreMap.Build(level);
    }

    // At, Surface, Depth, Met and the storm's own height, over sea, beach and city at the flat level and two raised ones.
    private static ulong Without()
    {
        ulong hash = 0xcbf29ce484222325UL;
        WaveField.Set(12, 1);
        foreach (double level in new[] { Sea.Flat, 11.5, 45, -1.5 })
        {
            Level(level);
            var random = new Random(920);
            for (int n = 0; n < 4000; n++)
            {
                double x = -900 + 1800 * random.NextDouble(), z = -900 + 1100 * random.NextDouble(), t = 100 * random.NextDouble();
                Sea.At(x, z, t, null, out var p);
                foreach (double v in new[] { p.Y, p.Gx, p.Gz, p.Ux, p.Uy, p.Uz, p.White, Sea.Surface(x, z, t), Sea.Depth(x, z),
                                             Sea.Met(x, z, t, true), Sea.Met(x, z, t, false), WaveField.Height(x, z, t) })
                    Add(ref hash, v);
            }
        }
        Level(Sea.Flat);
        WaveField.Set(0, 1);
        return hash;
    }

    private static ulong Drawn()
    {
        ulong hash = 0xcbf29ce484222325UL;
        var sea = new SeaShape(12, 1);
        foreach (double level in new[] { 0.0, 11.5, 45 })
        {
            Level(level > 0 ? level : Sea.Flat);
            var sheet = new WaveSheet();
            var look = new WaveLook { H = 12, Foam = 1, Ripples = 1, Dark = 1, Dt = 0.03, Focal = 935, Level = level, Eye = new V3(160, 8, -745) };
            WaveGrid.Fill(sheet, sea, 160, -745, 37.2, look);
            foreach (float v in sheet.Positions) Add(ref hash, v);
            foreach (float v in sheet.Normals) Add(ref hash, v);
            foreach (byte v in sheet.Colours) Add(ref hash, v);
            foreach (byte v in sheet.White) Add(ref hash, v);
        }
        Level(Sea.Flat);
        return hash;
    }
}
