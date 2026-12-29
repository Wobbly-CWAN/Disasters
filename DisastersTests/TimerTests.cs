// How often disasters come, without the game: B650 to B663.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Disasters;

internal static class TimerTests
{
    private static Action<string, bool, string> _check;

    private static readonly double[] Defaults = { 1, 0.1, 0.3, 0.1 };
    private static readonly Pace[] Levels = { Pace.VeryOften, Pace.Often, Pace.Sometimes, Pace.Rare, Pace.VeryRare };

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Gaps();
        Shares();
        Nothing();
        NewLevel();
        Sessions();
        Text();
        LiveAndRest();
        Holding();
        Away();
        StartToStart();
        OldSettings();
        Page();
        Kinds();
        NoStorms();
    }

    private static bool Any(DisasterKind _) => true;

    // The exact rest of the gap, then a second: what was drawn and after how many seconds.
    private static DisasterKind? Next(DisasterTimer timer, Pace pace, double[] shares, out double seconds)
    {
        seconds = Math.Max(timer.Left(pace), timer.Resting);
        var kind = timer.Tick(seconds, pace, true, false, shares, Any);
        if (kind != null) return kind;
        seconds += 1;
        return timer.Tick(1, pace, true, false, shares, Any);
    }

    // Ticks one second at a time; the second one came on, or -1.
    private static int Until(DisasterTimer timer, Pace pace, int limit, out DisasterKind? kind, double[] shares = null,
                             Func<int, DisasterKind, bool> can = null, bool live = false)
    {
        for (int t = 1; t <= limit; t++)
        {
            int now = t;
            kind = timer.Tick(1, pace, true, live, shares ?? Defaults, k => can == null || can(now, k));
            if (kind != null) return t;
        }
        kind = null;
        return -1;
    }

    private static void Gaps()
    {
        foreach (var pace in Levels)
        {
            var timer = new DisasterTimer(1);
            double average = DisasterTimer.Average(pace), sum = 0, least = double.MaxValue, most = 0;
            int missed = 0;
            const int Events = 100000;
            for (int i = 0; i < Events; i++)
            {
                if (Next(timer, pace, Defaults, out double seconds) == null) missed++;
                sum += seconds;
                least = Math.Min(least, timer.Gap);
                most = Math.Max(most, timer.Gap);
                timer.Started(pace);
            }
            double mean = sum / Events;
            _check($"B650 {pace}: a gap of 0.3 to 1.7 averages, {average / 60:F0} min on average",
                missed == 0 && Math.Abs(mean - average) <= 0.01 * average && least >= DisasterTimer.Least && most <= DisasterTimer.Most,
                $"mean {mean / 60:F1} min, gaps {least:F3} to {most:F3}, {missed} missed");
        }
    }

    private static (int[] Counts, double Mean) Draws(double[] shares)
    {
        var timer = new DisasterTimer(7);
        var counts = new int[4];
        double sum = 0;
        const int Events = 100000;
        for (int i = 0; i < Events; i++)
        {
            var kind = Next(timer, Pace.Often, shares, out double seconds);
            sum += seconds;
            if (kind != null) counts[(int)kind.Value]++;
            timer.Started(Pace.Often);
        }
        return (counts, sum / Events);
    }

    private static void Shares()
    {
        var all = Draws(Defaults);
        var percent = all.Counts.Select(c => c / 1000.0).ToArray();
        _check("B651 at the defaults 66.7, 6.7, 20.0 and 6.7 %",
            Math.Abs(percent[0] - 66.7) <= 0.5 && Math.Abs(percent[1] - 6.7) <= 0.5 && Math.Abs(percent[2] - 20.0) <= 0.5
            && Math.Abs(percent[3] - 6.7) <= 0.5,
            string.Join(", ", percent.Select(p => p.ToString("F1"))));
        var dry = Draws(new double[] { 1, 0.1, 0, 0.1 });
        _check("B651 flood on 0: none, and the gaps stay", dry.Counts[2] == 0 && Math.Abs(dry.Mean - all.Mean) <= 0.01 * all.Mean,
            $"{dry.Counts[2]} floods, mean {dry.Mean:F0} against {all.Mean:F0} s");
        var calm = Draws(new double[] { 1, 0.1, 0.3, 0 });
        _check("B651 tsunami on 0: none, and the gaps stay", calm.Counts[3] == 0 && Math.Abs(calm.Mean - all.Mean) <= 0.01 * all.Mean,
            $"{calm.Counts[3]} tsunamis, mean {calm.Mean:F0} against {all.Mean:F0} s");
    }

    private static void Nothing()
    {
        var zero = new double[4];
        foreach (var (name, pace, shares) in new[] { ("Off", Pace.Off, Defaults), ("all sliders 0", Pace.Often, zero) })
        {
            var timer = new DisasterTimer(3);
            timer.Tick(600, Pace.Often, true, false, Defaults, Any);
            double was = timer.Waited;
            int came = 0;
            for (int i = 0; i < 1000 * 60; i++)
                if (timer.Tick(60, pace, true, false, shares, Any) != null) came++;
            bool stays = timer.Waited == was;
            double left = timer.Left(Pace.Often);
            var early = timer.Tick(left - 2, Pace.Often, true, false, Defaults, Any);
            _check($"B652 {name}: none in 1,000 h, and turning one up brings nothing at once",
                came == 0 && stays && early == null && left > 100, $"{came} came, waited {timer.Waited:F3}, {left:F0} s left");
        }
    }

    private static void NewLevel()
    {
        var timer = new DisasterTimer(4, 1.0, 0);
        timer.Tick(0.5 * DisasterTimer.Average(Pace.Rare), Pace.Rare, true, false, Defaults, Any);
        double half = timer.Waited;
        int after = Until(timer, Pace.VeryOften, 2000, out _);
        _check("B653 half of Rare's gap is half of Very often's",
            Math.Abs(half - 0.5) < 1e-9 && Math.Abs(after - 522) <= 1, $"waited {half:F3}, came after {after} s");
    }

    private static void Sessions()
    {
        var first = new DisasterTimer(5);
        double due = first.Gap * DisasterTimer.Average(Pace.VeryRare);
        // Sessions of half an hour, saved as they end; then sessions that lose what came after the last save every 300 s.
        foreach (var (name, length, every, allowed) in new[] { ("saved at the end", 1800, 0, 5.0), ("saved every 300 s", 1790, 300, 300.0) })
        {
            string text = TimerText.Write(first);
            double played = 0, kept = 0, worst = 0;
            bool came = false;
            for (int session = 0; session < 500 && !came; session++)
            {
                var timer = TimerText.Read(text, (uint)session);
                for (int t = 1; t <= length && !came; t++)
                {
                    came = timer.Tick(1, Pace.VeryRare, true, false, Defaults, Any) != null;
                    played++;
                    if (every > 0 && t % every == 0) Save(timer);
                }
                if (every == 0) Save(timer);
                // What this session counted and the file doesn't have.
                if (!came) worst = Math.Max(worst, timer.Waited * DisasterTimer.Average(Pace.VeryRare) - kept);

                void Save(DisasterTimer of)
                {
                    text = TimerText.Write(of);
                    kept = of.Waited * DisasterTimer.Average(Pace.VeryRare);
                }
            }
            double lost = played - due;
            bool ok = came && (every == 0 ? Math.Abs(lost) <= length : worst <= allowed);
            _check($"B654 Very rare over half hours, {name}: it comes", ok,
                $"due after {due / 3600:F1} h, came after {played / 3600:F1} h, a load lost at most {worst:F0} s");
        }
    }

    private static void Text()
    {
        var was = CultureInfo.CurrentCulture;
        foreach (var culture in new[] { "", "de-DE" })
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var timer = new DisasterTimer(6, 1.2345674, 0.4567891);
            string text = TimerText.Write(timer);
            var read = TimerText.Read(text, 1);
            _check($"B655 written and read, culture '{culture}'",
                read != null && Math.Abs(read.Gap - timer.Gap) < 1e-6 && Math.Abs(read.Waited - timer.Waited) < 1e-6
                && TimerText.Check(text) == TextState.Good && text.Contains("gap = 1.234567\n"), text.Replace("\n", "|"));
        }
        CultureInfo.CurrentCulture = was;

        const string Head = "disasters-timer 1\n";
        var table = new (string Text, TextState Want)[]
        {
            (null, TextState.Damaged), ("", TextState.Damaged), ("timer 1\ngap = 1\nwaited = 0\n", TextState.Damaged),
            ("disasters-timer x\ngap = 1\nwaited = 0\n", TextState.Damaged), ("disasters-timer 0\ngap = 1\nwaited = 0\n", TextState.Damaged),
            (Head, TextState.Damaged), (Head + "gap = 1\n", TextState.Damaged), (Head + "waited = 0\n", TextState.Damaged),
            (Head + "gap = one\nwaited = 0\n", TextState.Damaged), (Head + "gap = 0.29\nwaited = 0\n", TextState.Damaged),
            (Head + "gap = 1.71\nwaited = 0\n", TextState.Damaged), (Head + "gap = 1\nwaited = -0.1\n", TextState.Damaged),
            (Head + "gap = 1\nwaited = 3.1\n", TextState.Damaged), (Head + "gap = NaN\nwaited = 0\n", TextState.Damaged),
            (Head + "gap = 1\nwaited = NaN\n", TextState.Damaged), (Head + "gap = 0.3\nwaited = 3\n", TextState.Good),
            (Head + "gap = 1.7\nwaited = 0\nlater = x\n\n", TextState.Good), (Head + "gap = 1\r\nwaited = 0\r\n", TextState.Good),
            ("disasters-timer 2\nanything\n", TextState.Newer),
        };
        var wrong = table.Where(r => TimerText.Check(r.Text) != r.Want || (TimerText.Read(r.Text, 1) != null) != (r.Want == TextState.Good))
            .Select(r => (r.Text ?? "null").Replace("\n", "|")).ToList();
        _check("B655 damaged and newer texts are told apart", wrong.Count == 0, wrong.Count == 0 ? $"{table.Length} texts" : string.Join("; ", wrong));
    }

    private static void LiveAndRest()
    {
        var timer = new DisasterTimer(8, 1.0, 0);
        int during = Until(timer, Pace.Often, 1200, out _, live: true);
        double grew = timer.Waited;
        var due = new DisasterTimer(8, 0.3, 0);
        int live = Until(due, Pace.Often, 1200, out _, live: true);
        int after = Until(due, Pace.Often, 1000, out _);
        _check("B656 the clock runs while one is live, and 5 quiet minutes follow it",
            during < 0 && Math.Abs(grew - 20.0 / 45) < 1e-6 && live < 0 && after == 300,
            $"waited {grew:F3}; due meanwhile, came {after} s after it");

        var summoned = new DisasterTimer(9, 1.2, 0.2);
        Until(summoned, Pace.Often, 600, out _, live: true);
        _check("B656 a summoned one leaves the timer as it was",
            summoned.Gap == 1.2 && Math.Abs(summoned.Waited - 0.2 - 600.0 / 2700) < 1e-6, $"gap {summoned.Gap}, waited {summoned.Waited:F3}");
        int loaded = Until(new DisasterTimer(10, 0.3, 1.0), Pace.Often, 1000, out _);
        _check("B656 nothing in the first 2 minutes after a load", loaded == 120, $"{loaded} s");
    }

    // A timer that is due, rested, and draws a flood first.
    private static DisasterTimer FloodDrawn()
    {
        for (uint seed = 1; ; seed++)
        {
            var timer = new DisasterTimer(seed, 0.3, 0.3);
            timer.NoRest();
            timer.Tick(0, Pace.Often, true, false, Defaults, _ => false);
            if (timer.Held != DisasterKind.Flood) continue;
            var fresh = new DisasterTimer(seed, 0.3, 0.3);
            fresh.NoRest();
            return fresh;
        }
    }

    private static void Holding()
    {
        int at = Until(FloodDrawn(), Pace.Often, 2000, out var kind, can: (t, k) => k != DisasterKind.Flood && k != DisasterKind.Tsunami || t >= 300);
        _check("B657 a flood refused for 5 min comes at their end", kind == DisasterKind.Flood && at >= 300 && at <= 315, $"{kind} after {at} s");
        at = Until(FloodDrawn(), Pace.Often, 2000, out kind, can: (t, k) => k != DisasterKind.Flood && k != DisasterKind.Tsunami);
        _check("B657 refused for good: another kind after 10 min", kind != null && kind != DisasterKind.Flood && kind != DisasterKind.Tsunami && at >= 600 && at <= 615,
            $"{kind} after {at} s");
        at = Until(FloodDrawn(), Pace.Often, 3000, out kind, can: (t, k) => t >= 1000);
        _check("B657 none can: one comes as soon as one can", kind != null && at >= 1000 && at <= 1015, $"{kind} after {at} s");

        // Jobs of 7 minutes, 60 % of the play: no flood then.
        var timer = new DisasterTimer(11);
        double played = 0;
        int events = 0, floods = 0;
        while (events < 20000)
        {
            played += 5;
            bool job = played % 700 < 420;
            var came = timer.Tick(5, Pace.Often, true, false, Defaults, k => k != DisasterKind.Flood && k != DisasterKind.Tsunami || !job);
            if (came == null) continue;
            events++;
            if (came == DisasterKind.Flood) floods++;
            timer.Started(Pace.Often);
        }
        _check("B657 60 % of play on jobs: the average holds and floods stay at 15 % or more",
            Math.Abs(played / events - 2700) <= 54 && floods >= 0.15 * events,
            $"mean {played / events / 60:F1} min, {100.0 * floods / events:F1} % floods");
    }

    private static void Away()
    {
        var idle = new IdleRule();
        void Step(double x1, double x2, int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                idle.Saw(1, x1, 0, 0);
                idle.Saw(2, x2, 0, 0);
                idle.Pass(1);
            }
        }
        Step(0, 50);
        Step(0, 50, 299);
        bool early = idle.Away;
        Step(0, 50);
        bool away = idle.Away;
        Step(0.9, 50);
        bool little = idle.Away;
        Step(0.9, 51.1);
        bool back = !idle.Away;
        _check("B659 away after 5 min without anyone moving 1 m", !early && away && little && back,
            $"299 s {early}, 300 s {away}, after 0.9 m {little}, after 1.1 m back {back}");
    }

    private static void StartToStart()
    {
        var lengths = new (double From, double To)[] { (7 * 60, 13 * 60), (9 * 60, 15 * 60), (12.8 * 60, 14.5 * 60), (5 * 60, 7 * 60) };
        foreach (var (name, shares) in new[] { ("default sliders", Defaults), ("only floods", new double[] { 0, 0, 1, 0 }),
                                               ("only tornados", new double[] { 1, 0, 0, 0 }) })
            foreach (var pace in Levels)
            {
                if (pace != Pace.VeryOften && name != "default sliders") continue;
                var timer = new DisasterTimer(12);
                var rng = new Rng(13);
                double clock = 0, first = 0, start = 0, ended = 0, quiet = double.MaxValue;
                int events = 0;
                while (events <= 20000)
                {
                    double step = Math.Max(1, Math.Max(timer.Left(pace), timer.Resting));
                    clock += step;
                    var kind = timer.Tick(step, pace, true, false, shares, Any);
                    if (kind == null) continue;
                    if (events == 0) first = clock;
                    else quiet = Math.Min(quiet, clock - ended);
                    start = clock;
                    events++;
                    timer.Started(pace);
                    var (from, to) = lengths[(int)kind.Value];
                    double length = rng.Range(from, to);
                    clock += length;
                    timer.Tick(length, pace, true, true, shares, Any);
                    ended = clock;
                }
                double mean = (start - first) / (events - 1), average = DisasterTimer.Average(pace);
                bool ok = pace == Pace.VeryOften ? mean >= 15 * 60 && mean <= 20 * 60 : Math.Abs(mean - average) <= 0.02 * average;
                _check($"B663 {pace}, {name}: start to start", ok && quiet >= DisasterTimer.Rest - 1e-6,
                    $"mean {mean / 60:F1} min, least quiet {quiet / 60:F1} min");
            }
    }

    private static string Source(string name)
    {
        using var stream = typeof(TimerTests).Assembly.GetManifestResourceStream(name);
        return stream == null ? "" : new System.IO.StreamReader(stream).ReadToEnd();
    }

    private static void OldSettings()
    {
        var want = new[]
        {
            (Frequency.Off, Pace.Off), (Frequency.Rare, Pace.Sometimes), (Frequency.Sometimes, Pace.Often), (Frequency.Often, Pace.VeryOften),
        };
        var wrong = want.Where(w => OldPace.From(w.Item1) != w.Item2).Select(w => $"{w.Item1} -> {OldPace.From(w.Item1)}").ToList();
        _check("B658 the four old choices map to the new levels", wrong.Count == 0, string.Join(", ", wrong));
        string source = Source("rule/outside/Settings.cs");
        int at = source.IndexOf("internal static void CarryOver()", StringComparison.Ordinal);
        string body = at < 0 ? "" : source.Substring(at);
        _check("B658 carried over once: asked, then set",
            Regex.IsMatch(body, @"Carried\.Value \|\|") && body.Contains("Carried.Value = true;") && body.Contains("OldPace.From(Old.Value)")
            && source.Contains("File.WorldChanged += CarryOver;"), at < 0 ? "no CarryOver" : "");
    }

    // The string literals of a source, its comment lines aside.
    private static List<string> Literals(string source) =>
        Regex.Matches(string.Join("\n", source.Split('\n').Where(l => !l.TrimStart().StartsWith("//"))), "\"(?:[^\"\\\\\n]|\\\\.)*\"")
            .Select(m => m.Value).ToList();

    private static void Page()
    {
        string source = Source("rule/outside/Settings.cs");
        var sliders = Regex.Matches(source, "page\\.Slider\\(\"Chance of a (\\w+)\"").Select(m => m.Groups[1].Value).ToList();
        var kinds = Enum.GetNames(typeof(DisasterKind)).Select(n => n.ToLowerInvariant()).ToList();
        _check("B660 one chance slider per kind", sliders.SequenceEqual(kinds), string.Join(", ", sliders));

        // The note is written in two pieces.
        string joined = Regex.Replace(source, "\"\\s*\\+\\s*\"", "");
        bool numbers = joined.Contains($"Often: {DisasterTimer.Average(Pace.Often) / 60:F0} minutes.")
            && joined.Contains($"Sometimes: {DisasterTimer.Average(Pace.Sometimes) / 3600:F0} hours.")
            && joined.Contains($"Rare: {DisasterTimer.Average(Pace.Rare) / 3600:F0} hours.")
            && joined.Contains($"Very rare: {DisasterTimer.Average(Pace.VeryRare) / 3600:F0} hours.")
            && joined.Contains("Very often: 15 to 20 minutes.")
            && DisasterTimer.Average(Pace.VeryOften) >= 15 * 60 && DisasterTimer.Average(Pace.VeryOften) <= 20 * 60;
        _check("B660 the note's times are the timer's", numbers, "");
        int at = joined.IndexOf("const string floodsHelp", StringComparison.Ordinal);
        _check("B660 the Floods note names the chance slider",
            at >= 0 && joined.Substring(at, joined.IndexOf(';', joined.IndexOf("Off:", at)) - at).Contains("Chance of a flood"), "");
        var odd = Literals(source).Where(l => l.Any(c => c > 126)).ToList();
        _check("B660 the page's texts are ASCII", odd.Count == 0 && Literals(source).Count > 30, string.Join(" ", odd));

        at = joined.IndexOf("const string tsunamisHelp", StringComparison.Ordinal);
        _check("B660 the Tsunamis note names the chance slider",
            at >= 0 && joined.Substring(at, joined.IndexOf(';', joined.IndexOf("Off:", at)) - at).Contains("Chance of a tsunami"), "");
    }

    private static void Kinds()
    {
        var players = new List<TargetPlayer> { new TargetPlayer { Key = 1, HasPosition = true, Y = 20, Ground = 19 } };
        int wrong = 0, supers = 0;
        for (uint seed = 1; seed <= 500; seed++)
        {
            var members = RandomEvent.Build(seed, players, 5, TornadoKind.Super);
            if (members.Count != 1 || members[0].Plan.Kind != TornadoKind.Super) wrong++;
        }
        for (uint seed = 1; seed <= 2000; seed++)
            supers += RandomEvent.Build(seed, players, 3, TornadoKind.Normal).Count(m => m.Plan.Kind == TornadoKind.Super);
        _check("B661 a supertornado comes alone, and no other kind brings one", wrong == 0 && supers == 0,
            $"{wrong} of 500 not one super; {supers} supers in 2000 normal events");
    }

    private static void NoStorms()
    {
        string source = Source("rule/outside/RandomEvents.cs");
        _check("B662 natural storms do nothing to the timer",
            source.Length > 0 && !source.Contains("IsStorm") && !source.Contains("Storm.Find"), $"{source.Length} characters");
    }
}
