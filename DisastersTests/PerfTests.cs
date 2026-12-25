// The fixes for slow frames at high water, without the game (perf-highwater.md): B620 when the sea's mirror picture is off,
// B621 when the townsfolk are searched for, B622 the self-test's limit of physics steps a frame, B623 the slow spells' line.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Disasters;
using Disasters.Water;
using Disasters.Weather;

internal static class PerfTests
{
    private const double Step = 1.0 / 60;

    internal static void Run(Action<string, bool, string> check)
    {
        Mirror(check);
        Search(check);
        Physics(check);
        Line(check);
    }

    private static void Mirror(Action<string, bool, string> check)
    {
        var rows = new (bool Waves, double Height, bool Raised, double Level, bool Off)[]
        {
            (true, 1.49, false, 6.5, false), (true, 1.5, false, 6.5, true), (true, 0.3, true, 41, true), (false, 0, false, 6.5, false),
            (false, 0, true, 6.5, false), (false, 1.6, false, 6.5, false), (false, 0, true, 41, true),
        };
        var wrong = rows.Where(r => MirrorRule.Off(false, true, r.Waves, r.Height, r.Raised, r.Level) != r.Off).ToList();
        check("B620 off over high waves and a raised sea, else the player's", wrong.Count == 0,
              string.Join(" ", wrong.Select(r => $"({r.Height}, {r.Level})")));
        check("B620 it comes back 0.05 m further down", MirrorRule.Off(true, true, true, 1.46, false, 6.5) && !MirrorRule.Off(true, true, true, 1.44, false, 6.5)
                  && MirrorRule.Off(true, true, false, 0, true, 7.46) && !MirrorRule.Off(true, true, false, 0, true, 7.44)
                  && !MirrorRule.Off(false, true, true, 1.46, true, 7.46), "waves and level");
        check("B620 with the mod off the player's setting holds", !MirrorRule.Off(true, false, true, 3, true, 41), "3 m waves at level 41");
    }

    // The searches of a raised sea's physics steps, by when.
    private static List<double> Searches(double seconds, double loadedAt, out int passes)
    {
        var rule = new SearchRule();
        var at = new List<double>();
        passes = 0;
        bool loaded = false;
        for (int i = 0; i * Step < seconds; i++)
        {
            // As Time.fixedTime, a float.
            double now = (float)(i * Step);
            if (!loaded && now >= loadedAt) { rule.Loaded(); loaded = true; }
            var due = rule.Step(now);
            if (due != SearchRule.Due.Nothing) passes++;
            if (due == SearchRule.Due.Search) at.Add(now);
        }
        return at;
    }

    private static void Search(Action<string, bool, string> check)
    {
        var quiet = Searches(120, double.MaxValue, out int passes);
        check("B621 120 s without a scene: 4 or 5 searches", quiet.Count >= 4 && quiet.Count <= 5 && quiet[0] == 0,
              string.Join(" ", quiet.Select(t => t.ToString("F1", CultureInfo.InvariantCulture))));
        check("B621 everyone is still looked at every 5 s", passes >= 23, $"{passes} passes");
        var loaded = Searches(40, 7, out _);
        check("B621 a scene at 7 s: a search by 12 s", loaded.Any(t => t >= 7 && t <= 12),
              string.Join(" ", loaded.Select(t => t.ToString("F1", CultureInfo.InvariantCulture))));
        var soon = Searches(12, 0.5, out _);
        check("B621 no two searches within 5 s", soon.Count == 2 && soon[1] - soon[0] >= 4.99, string.Join(" ", soon));
        var again = new SearchRule();
        again.Step(100);
        again.Reset();
        check("B621 after all are forgotten it searches at once", again.Step(100.1) == SearchRule.Due.Search, "");
    }

    private static void Physics(Action<string, bool, string> check)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("selftest/SelfTestFlood5Lost.cs");
        var found = Regex.Match(new StreamReader(stream).ReadToEnd(), @"steps <= ([\d.]+)");
        // The project's longest frame is 0.05 s, which the game leaves alone at its default setting: 3 steps at 1/60.
        check("B622 the self-test allows 3 physics steps in a slow frame",
              found.Success && double.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture) >= Math.Round(0.05 / Step), found.Value);
    }

    private static void Line(Action<string, bool, string> check)
    {
        var slots = new long[] { 0, 1, 2, 3, 7 }.Select(SlowRules.StepSlot).ToArray();
        check("B623 frames are counted by 1, 2 and 3 or more steps", slots.SequenceEqual(new[] { -1, 0, 1, 2, 2 }), string.Join(" ", slots));
        string line = SlowRules.More(2000, 2300, false, 4, 5, 6), none = SlowRules.More(-1, -1, null, 0, 0, 0);
        check("B623 the line names fog, far plane, mirror and steps",
              line == ", fog end 2000 m, far plane 2300 m, mirror off, frames with 1/2/3+ steps 4/5/6"
              && none == ", fog end none, far plane none, mirror unknown, frames with 1/2/3+ steps 0/0/0"
              && SlowRules.More(150, 450, true, 0, 0, 0).Contains("mirror on"), line);

        var rules = new SlowRules(3);
        var totals = new long[3];
        double now = 0;
        for (int i = 0; i < 200; i++) rules.Frame(now += 0.016, 16, totals);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++)
        {
            totals[SlowRules.StepSlot(1)]++;
            rules.Frame(now += 0.016, 16, totals);
        }
        long made = GC.GetAllocatedBytesForCurrentThread() - before;
        check("B623 nothing is made while all is well", made == 0, made + " bytes over 2000 frames");
    }
}
