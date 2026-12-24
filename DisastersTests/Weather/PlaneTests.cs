using System;
using Disasters.Weather;
using V3 = Disasters.Weather.V3;

namespace DisastersTests.Weather;

/// <summary>The sea plane on the waves (B550 to B554).</summary>
internal static class PlaneTests
{
    private const double G = SeaShape.Gravity;

    internal static void Run(Action<string, bool, string> check)
    {
        Held(check);
        Flat(check);
        Carried(check);
        Slopes(check);
        Rise(check);
    }

    private static void Held(Action<string, bool, string> check)
    {
        bool into = PlaneRules.Afloat(false, 0.01), stays = PlaneRules.Afloat(true, -0.29), outOf = PlaneRules.Afloat(true, -0.31),
             dry = PlaneRules.Afloat(false, -0.01);
        bool near = PlaneRules.Near(false, 59, 5), ashore = PlaneRules.Near(false, 1, 0), high = PlaneRules.Near(false, 61, 5),
             keeps = PlaneRules.Near(true, 79, 0), lets = PlaneRules.Near(true, 81, 5);
        double under = PlaneRules.Under(new V3(2, 1, 3), new V3(1, 0, 1), 1.5, 0.5, 0.25);
        check("B550 afloat and held: the limits", into && stays && !outOf && !dry && near && !ashore && !high && keeps && !lets
              && Math.Abs(under - 1.5) < 1e-9,
              $"in {into}, stays {stays}, out {!outOf}; near {near}, ashore {ashore}, at 61 {high}, held at 79 {keeps}, at 81 {lets}; under {under:F2}");
    }

    private static void Flat(Action<string, bool, string> check)
    {
        var level = PlaneRules.Level(BoatRules.Normal(0, 0));
        double down = PlaneRules.Downhill(0, 0, 0, G);
        var carry = PlaneRules.Carry(new V3(3, 1, 12), new V3(0, 0, 1), 12, default);
        check("B551 on a flat sea nothing of ours acts", level.Length == 0 && down == 0 && carry.Length == 0,
              $"level {level.Length}, downhill {down}, carry {carry.Length}");
    }

    private static void Carried(Action<string, bool, string> check)
    {
        V3 nose = new V3(0.6, 0, 0.8), flow = new V3(1, 2, 3);
        var wiped = PlaneRules.Carry(nose * 20, nose, 20, flow);
        var kept = PlaneRules.Carry(nose * 20 + flow, nose, 20, flow);
        double most = 0;
        for (int i = 0; i < 200; i++)
        {
            var speed = new V3(Math.Sin(i) * 30, Math.Cos(3 * i) * 5, Math.Sin(7 * i) * 30);
            most = Math.Max(most, PlaneRules.Carry(speed, nose, 20, flow).Length - flow.Flat.Length);
        }
        var none = PlaneRules.Carry(new V3(5, 0, 5), nose, 3, new V3(0, 4, 0));
        check("B552 the water carries the plane, never twice",
              (wiped - flow.Flat).Length < 1e-9 && kept.Length < 1e-9 && most < 1e-9 && none.Length == 0,
              $"wiped gets {wiped.Length:F3} of {flow.Flat.Length:F3}, kept gets {kept.Length:F3}, over the flow {most:F3}, no flow {none.Length}");
    }

    private static void Slopes(Action<string, bool, string> check)
    {
        bool closer = true;
        foreach (var (gx, gz) in new[] { (0.4, 0.0), (-0.4, 0.0), (0.0, 0.4), (0.0, -0.4) })
        {
            V3 up = new V3(0, 1, 0), normal = BoatRules.Normal(gx, gz);
            var turned = up + BoatRules.Cross(PlaneRules.Level(normal) * 1e-4, up);
            closer &= BoatRules.Dot(turned, normal) / turned.Length > BoatRules.Dot(up, normal);
        }
        double slope = Math.Tan(25 * Math.PI / 180);
        double uphill = PlaneRules.Downhill(slope, slope, 0, G), downhill = PlaneRules.Downhill(-slope, -slope, 0, G);
        check("B553 level turns to the wave, and weight pulls down its slope",
              closer && uphill < 0 && downhill > 0 && Math.Abs(downhill - 7.5) <= 0.1, $"closer {closer}, up {uphill:F2}, down {downhill:F2} m/s2");
    }

    private static void Rise(Action<string, bool, string> check)
    {
        double slower = PlaneRules.KeepUp(1, 3, 10), faster = PlaneRules.KeepUp(5, 2, 10), limited = PlaneRules.KeepUp(30, 2, 7),
               over = PlaneRules.KeepUp(30, 9, 7);
        check("B554 the climb is kept, never over the limit", slower == 0 && faster == 3 && limited == 5 && over == 0,
              $"game higher {slower}, kept {faster}, limited {limited}, over the limit {over}");
    }
}
