using System;
using Disasters.Goo;

namespace DisastersTests
{
    /// <summary>The fog's and the vapour's rules (plan-goo-17 4.3, offline).</summary>
    internal static class FogTests
    {
        internal static void Run(Action<string, bool, string> check)
        {
            Place(check);
            Strength(check);
            Colour(check);
            End(check);
            Vapour(check);
        }

        private static void Place(Action<string, bool, string> check)
        {
            int rises = 0;
            for (double d = 0; d < 3000; d += 10)
                if (FogRules.Place(d + 10) > FogRules.Place(d)) rises++;
            double at = FogRules.Place(0), bank = FogRules.Place(460), far = FogRules.Place(3000);
            check("F1 the fog by distance", Math.Abs(at - 1) < 1e-9 && rises == 0 && bank >= 0.50 && bank <= 0.65 && Math.Abs(far - 0.30) <= 0.01,
                  $"{at:F2} / {FogRules.Place(200):F2} / {bank:F2} / {FogRules.Place(800):F2} / {far:F3} at 0 / 200 / 460 / 800 / 3000 m, rises {rises} times");
        }

        private static void Strength(Action<string, bool, string> check)
        {
            const double blow = 40, never = double.PositiveInfinity;
            int falls = 0, over = 0;
            double last = 0;
            for (double age = 0; age <= 200; age += 0.5)
            {
                double s = FogRules.Strength(age, blow, never, 1);
                if (s < last - 1e-12) falls++;
                if (s > 1 + 1e-12) over++;
                last = s;
            }
            double none = FogRules.Strength(0, blow, never, 1), at = FogRules.Strength(blow, blow, never, 1),
                   full = FogRules.Strength(blow + 20, blow, never, 1), late = FogRules.Strength(500, blow, never, 1),
                   off = FogRules.Strength(60, blow, 30, 1), half = FogRules.Strength(100, blow, never, 0.5), clean = FogRules.Strength(100, blow, never, 0);
            check("F2 the fog over the leak", falls == 0 && over == 0 && none == 0 && Math.Abs(at - 0.25) < 1e-9 && Math.Abs(full - 1) < 1e-9
                  && Math.Abs(late - 1) < 1e-9 && off == 0 && Math.Abs(half - Math.Pow(0.5, 0.7)) < 1e-9 && clean == 0,
                  $"{none} at 0, {at:F2} at the blow, {full:F2} 20 s on, stopped early {off}, {half:F2} half clean, {clean} clean, falls {falls}, over {over}");
        }

        private static (float r, float g, float b) Tinted(float r, float g, float b, double weight, double tint, double night)
        {
            FogRules.Colour(r, g, b, weight, tint, night, out var or, out var og, out var ob);
            return (or, og, ob);
        }

        private static double Lum((float r, float g, float b) c) => 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;

        private static void Colour(Action<string, bool, string> check)
        {
            var same = Tinted(0.60f, 0.75f, 0.90f, 0, 0.45, 0);
            check("F3 no weight, the game's fog exactly", same == (0.60f, 0.75f, 0.90f), $"{same}");
            var day = Tinted(0.60f, 0.75f, 0.90f, 1, 0.45, 0);
            double was = Lum((0.60f, 0.75f, 0.90f));
            check("F4 by day green, as bright", day.g > day.r && day.g > day.b && Math.Abs(Lum(day) - was) <= 0.05 * was,
                  $"{day}, luminance {Lum(day):F3} of {was:F3}");
            var hint = Tinted(0.60f, 0.75f, 0.90f, 1, 0.16, 0);
            double moved = Math.Max(Math.Abs(hint.r - 0.60f), Math.Max(Math.Abs(hint.g - 0.75f), Math.Abs(hint.b - 0.90f)));
            // The formula's own number: blue goes 0.16 of the way from 0.90 to the green's 0.21.
            check("F5 a small tint is a hint", moved <= 0.12, $"{hint}, moves {moved:F3}");
            // In the city, as built: the fog is plainly green, and still nearer the game's colour than the goo's.
            var city = Tinted(0.60f, 0.75f, 0.90f, FogRules.Place(460), FogRules.Tint, 0);
            check("F5b in the city green leads, under half the way", city.g > city.b && city.g > city.r && 0.90f - city.b > 0.25 && 0.90f - city.b < 0.35,
                  $"{city}");
            var night = Tinted(0.02f, 0.03f, 0.06f, 1, FogRules.Tint, 1);
            check("F6 at night a faint green, never black", Lum(night) >= 0.07 && night.g > night.r && night.g > night.b
                  && Math.Max(night.r, Math.Max(night.g, night.b)) < 0.25, $"{night}, luminance {Lum(night):F3}");
            int outside = 0;
            for (float v = 0; v <= 1.0001f; v += 0.125f)
                for (double tint = 0; tint <= 1; tint += 0.25)
                    for (double n = 0; n <= 1; n += 0.5)
                        foreach (var c in new[] { Tinted(v, v, v, 1, tint, n), Tinted(v, 0, 0, 1, tint, n), Tinted(0, v, 0, 1, tint, n), Tinted(0, 0, v, 1, tint, n) })
                            if (c.r < 0 || c.r > 1 || c.g < 0 || c.g > 1 || c.b < 0 || c.b > 1) outside++;
            check("F7 no channel outside 0 to 1", outside == 0, $"{outside}");
        }

        private static void End(Action<string, bool, string> check)
        {
            int wrong = 0;
            foreach (double game in new[] { 100.0, 400, 599, 600, 900, 2000, 5000 })
                for (double w = 0; w <= 1; w += 0.25)
                    for (double thicken = 0; thicken <= 1; thicken += 0.25)
                    {
                        double end = FogRules.End(game, w, thicken, false);
                        if (end > game || end < Math.Min(game, 600)) wrong++;
                    }
            double plant = FogRules.End(2000, 1, 0.35, false);
            check("F8 the fog's end", wrong == 0 && Math.Abs(plant - 1300) < 1e-9 && FogRules.End(2000, 1, 1, false) == 600
                  && FogRules.End(400, 1, 0.35, false) == 400 && FogRules.End(2000, 1, 0.35, true) == 2000, $"{wrong} wrong, {plant} at the plant");
        }

        private static void Vapour(Action<string, bool, string> check)
        {
            int over = 0;
            for (double amount = 0; amount <= 10; amount += 0.5)
                for (double s = 0; s <= 1; s += 0.25)
                    if (VapourRules.Target(240, amount, s, 1) > 240 || s == 0 && VapourRules.Target(240, amount, s, 1) != 0) over++;
            int full = VapourRules.Target(240, 1, 1, 1), slow = VapourRules.Target(240, 1, 1, 0.3);
            check("F9 how much vapour", over == 0 && full == 240 && slow == 72 && VapourRules.Target(160, 1.5, 0.5, 1) == VapourRules.Target(160, 3, 0.5, 1),
                  $"{over} over, {full} full, {slow} at the governor's 0.3");
            check("F10 the vapour over the leak", VapourRules.Strength(0, 1) == 0 && Math.Abs(VapourRules.Strength(25, 1) - 1) < 1e-9
                  && VapourRules.Strength(25, 0) == 0, $"{VapourRules.Strength(0, 1)}, {VapourRules.Strength(25, 1)}, {VapourRules.Strength(25, 0)}");
            int rises = 0;
            for (double d = 0; d < 1500; d += 10)
                if (VapourRules.Plant(d + 10) > VapourRules.Plant(d)) rises++;
            check("F11 more at the plant", Math.Abs(VapourRules.Plant(0) - 1.5) < 1e-9 && rises == 0 && VapourRules.Plant(1500) < 1.02,
                  $"{VapourRules.Plant(0):F2} / {VapourRules.Plant(200):F2} / {VapourRules.Plant(460):F2} / {VapourRules.Plant(1500):F3}, rises {rises}");
            double[] most = { 0, 0 }, life = { 6, 9.5 };
            int shrinks = 0;
            double wide = 0;
            for (int kind = 0; kind < 2; kind++)
                for (double age = 0; age <= life[kind]; age += 0.05)
                {
                    most[kind] = Math.Max(most[kind], VapourRules.Alpha(kind, age, life[kind], 0));
                    if (VapourRules.Size(kind, 3, age + 0.05, life[kind], 0.5) < VapourRules.Size(kind, 3, age, life[kind], 0.5)) shrinks++;
                    wide = Math.Max(wide, VapourRules.Size(0, 5, age, 6, 1));
                }
            bool ends = VapourRules.Alpha(0, 0, 6, 0) == 0 && VapourRules.Alpha(0, 6, 6, 0) == 0 && VapourRules.Alpha(1, 0, 9, 0) == 0
                        && VapourRules.Alpha(1, 9, 9, 0) == 0 && VapourRules.Alpha(0, 2, 6, VapourRules.FadeBy) == 0 && VapourRules.Alpha(0, 2, 6, 12) == 0
                        && VapourRules.Alpha(0, 2, 6, VapourRules.FadeFrom) > 0;
            check("F12 its most, and gone at both ends", ends && most[0] <= VapourRules.WispAlpha && most[0] > VapourRules.WispAlpha - 0.02
                  && most[1] <= VapourRules.HazeAlpha && most[1] > VapourRules.HazeAlpha - 0.02 && VapourRules.WispAlpha <= 0.6 && VapourRules.HazeAlpha <= 0.25,
                  $"wisp {most[0]:F3}, haze {most[1]:F3}");
            check("F13 it only grows, a wisp never over 8 m", shrinks == 0 && wide <= 8, $"{shrinks} shrinks, widest wisp {wide:F2} m");
        }
    }
}
