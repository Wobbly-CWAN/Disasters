using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Disasters.Water;

namespace DisastersTests;

/// <summary>What the flood and the tsunami share, without the game (B477). The scan of the island's objects is the game's own
/// data: WW_SCAN names it, without it a check that needs it is a skip.</summary>
internal static class WaterTests
{
    private static Action<string, bool, string> _check;

    private sealed class Thing
    {
        internal string Scene, Path;
        internal double X, Y, Z;
        internal string[] Hit;
    }

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        var scan = Scan();
        Dry(scan);
    }

    private static List<Thing> Scan()
    {
        string file = Environment.GetEnvironmentVariable("WW_SCAN");
        if (file == null || !File.Exists(file)) return null;
        using var scan = JsonDocument.Parse(File.ReadAllBytes(file));
        return scan.RootElement.EnumerateArray().Select(o => new Thing
        {
            Scene = o.GetProperty("scene").GetString(), Path = o.GetProperty("path").GetString(),
            X = o.GetProperty("pos")[0].GetDouble(), Y = o.GetProperty("pos")[1].GetDouble(), Z = o.GetProperty("pos")[2].GetDouble(),
            Hit = o.GetProperty("hit").EnumerateArray().Select(h => h.GetString()).ToArray(),
        }).ToList();
    }

    private static bool Boxed(double x, double y, double z)
    {
        var c = DryBoxes.Columns;
        for (int i = 0; i < c.Length; i += 4)
            if (x >= c[i] && x <= c[i] + DryBoxes.Wide && z >= c[i + 1] && z <= c[i + 2] && y >= DryBoxes.Bottom && y <= c[i + 3] * 0.1) return true;
        var r = DryBoxes.Rooms;
        for (int i = 0; i < r.Length; i += 6)
            if (x >= r[i] && x <= r[i + 1] && y >= r[i + 2] && y <= r[i + 3] && z >= r[i + 4] && z <= r[i + 5]) return true;
        return false;
    }

    // The underground scenes of plan-flood 3.4, by their names' ends.
    private static readonly string[] Underground =
    {
        "Cave_Coin", "Cave_Knight", "Cave_FallingStones", "Cave_Haunted", "Cave_Crystal", "Cave_Pond", "Cave_WhirlPool", "Cave_Louie",
        "Sewer_Main", "Sewer_OldSewer", "MuseumBasement", "Monkey_Room_Banana_Farm", "City_Underground", "Mall_Cheese_Room",
    };

    private static void Dry(List<Thing> scan)
    {
        const string name = "B477 every underground scene lies in a box or has a listed trigger, no street point in a box, none of the others matched";
        if (scan == null)
        {
            Console.WriteLine($"SKIP {name}: WW_SCAN names no scan of the island");
            return;
        }
        var wrong = new List<string>();
        var triggers = scan.Where(t => t.Hit.Contains("AmbientTrigger")).ToList();
        int listed = 0, things = 0;
        foreach (var scene in Underground)
        {
            var its = scan.Where(t => t.Scene.EndsWith("_Special_" + scene, StringComparison.Ordinal)).ToList();
            if (its.Count == 0) wrong.Add(scene + " isn't in the scan");
            things += its.Count;
            if (triggers.Any(t => its.Contains(t) && DryBoxes.Listed(t.Scene + "/" + t.Path))) { listed++; continue; }
            var out_ = its.Where(t => !Boxed(t.X, t.Y, t.Z)).ToList();
            if (out_.Count > 0) wrong.Add($"{scene}: {out_.Count} of {its.Count} outside its box, as {out_[0].Path} at ({out_[0].X:F0}, {out_[0].Y:F0}, {out_[0].Z:F0})");
        }
        int street = scan.Count(t => t.Hit.Contains("RoadNodeBase") && !t.Scene.Contains("Special") && Boxed(t.X, t.Y, t.Z));
        if (street > 0) wrong.Add($"{street} street points in a box");
        var others = new[] { "Ambient_Museum", "CinemaSystem", "Mission Lights", "MountainBasePlayerArea", "Easter Egg" };
        foreach (var other in others)
        {
            var found = triggers.Where(t => (t.Scene + "/" + t.Path).Contains(other)).ToList();
            if (found.Count == 0) wrong.Add(other + " isn't in the scan");
            if (found.Any(t => DryBoxes.Listed(t.Scene + "/" + t.Path))) wrong.Add(other + " is matched");
        }
        _check(name, wrong.Count == 0, wrong.Count == 0
            ? $"{Underground.Length} scenes ({listed} by trigger), {things} things; {triggers.Count(t => DryBoxes.Listed(t.Scene + "/" + t.Path))} of {triggers.Count} triggers listed"
            : string.Join("; ", wrong));
    }
}
