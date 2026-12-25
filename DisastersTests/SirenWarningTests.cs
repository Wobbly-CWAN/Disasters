using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

/// <summary>The sirens sound in a tornado's warning only (B211 to B218).</summary>
internal static class SirenWarningTests
{
    private const double Dt = 1.0 / 30;

    // The sirens as Sirens.Tick runs them over a list of tornados, with a listener at every siren and one in town.
    private sealed class Run
    {
        private readonly SirenPlan[] _all = Enumerable.Range(0, SirenPlan.Sites.Length).Select(i => new SirenPlan(i)).ToArray();
        private readonly double[][] _ears = SirenPlan.Sites.Select(s => new[] { s.X, s.Z }).Append(new[] { -230.0, -170 }).ToArray();
        private readonly SirenPlan[][] _heard;
        internal readonly List<VortexEntry> Entries = new List<VortexEntry>();
        internal readonly SirenPause Pause = new SirenPause();
        internal bool Sounding => Pause.Sounding;
        internal bool Audible = true;
        internal int World = 1;
        internal int WindUps;
        internal double Now, Stopped = -1, Silent, Jump, Loud;

        internal Run() => _heard = _ears.Select(_ => Enumerable.Range(0, _all.Length).Select(i => new SirenPlan(i)).ToArray()).ToArray();

        internal void To(double until)
        {
            for (; Now < until; Now += Dt)
            {
                bool danger = Warning.Running(Entries, Now);
                bool turns = danger != Sounding;
                Pause.Tick(Now, World, danger, Audible);
                if (turns)
                {
                    if (danger) WindUps++; else Stopped = Now;
                    foreach (var ear in _heard)
                        foreach (var s in ear)
                            if (danger) s.Start(Now, Math.Sqrt(Square(SirenPlan.Sites[s.Index].X) + Square(SirenPlan.Sites[s.Index].Z)));
                            else s.Stop(Now);
                }
                Loud = 0;
                for (int e = 0; e < _ears.Length; e++)
                    foreach (var s in _heard[e])
                    {
                        var site = SirenPlan.Sites[s.Index];
                        double d = Math.Sqrt(Square(site.X - _ears[e][0]) + Square(site.Z - _ears[e][1]));
                        double before = s.Speed;
                        s.Step(Now, Math.Min(SirenPlan.MostLag, d / SirenPlan.SoundSpeed), Dt);
                        Jump = Math.Max(Jump, Math.Abs(s.Speed - before));
                        Loud = Math.Max(Loud, SirenPlan.Level(s.Speed) * SirenPlan.Gain(d) * s.Loud);
                    }
                if (Loud > 0.003) Silent = Now;
            }
        }

        private static double Square(double x) => x * x;

        // As Engine.Start does it: a warning gets the sirens if their pause is over.
        internal VortexEntry Add()
        {
            double warning = Warning.Seconds();
            bool siren = warning > 0 && Pause.Free(Now, World, Warning.Running(Entries, Now), Audible);
            var entry = new VortexEntry { Born = Now + warning, Warning = warning, Siren = siren };
            Entries.Add(entry);
            return entry;
        }
    }

    internal static void Check(Action<string, bool, string> check)
    {
        Tuning.Warning = 1;
        Tuning.SirenPause = 1;
        // The siren plans are the same every time, so one run serves every tornado seed.
        var one = new Run();
        one.Add();
        one.To(120);
        check("B211 ordered down as the warning ends", Math.Abs(one.Stopped - 40) < 2 * Dt && one.WindUps == 1,
              $"at {one.Stopped:F1} s, last heard {one.Silent:F1} s after the press");
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            double soonest = double.MaxValue;
            for (uint seed = 1; seed <= 5000; seed++)
                soonest = Math.Min(soonest, TornadoPlan.Summon(seed, kind, new Point2(0, 0), 0).Buildup);
            check($"B212 {kind}: silent by touchdown, over 5000 seeds", one.Silent <= 40 + soonest,
                  $"touchdown {40 + soonest:F1} s at the soonest, silent {one.Silent:F1} s");
        }

        // A summoned one forms as long as one that comes by itself, and still starts away, grows, and only then arrives.
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            var spec = KindSpec.Of(kind);
            bool same = true, fits = true;
            double near = double.MaxValue;
            for (uint seed = 1; seed <= 2000; seed++)
            {
                var plan = TornadoPlan.Summon(seed, kind, new Point2(0, 0), 0);
                double form = TornadoPlan.Natural(seed, kind, new Point2(0, 0)).Buildup;
                same &= plan.Buildup == form;
                Tuning.Buildup = 2;
                same &= Math.Abs(TornadoPlan.Summon(seed, kind, new Point2(0, 0), 0).Buildup - 2 * form) < 1e-9;
                Tuning.Buildup = 1;
                double start = plan.Path.Start.DistanceTo(new Point2(0, 0));
                near = Math.Min(near, start);
                fits &= start >= spec.StartMinSummoned - 1e-6 && plan.Path.At(0).DistanceTo(plan.Path.Start) < 1e-6
                        && plan.Growth <= plan.Path.ArrivalAge;
            }
            check($"B220 {kind}: summoned forms as a natural one, and buildup scales it", same, "");
            check($"B220 {kind}: touches down at its start and has grown before it arrives", fits, $"{near:F0} m off at the least");
        }

        int groups = 0;
        bool only = true;
        var players = new[] { new TargetPlayer { Key = 1, HasPosition = true, Ground = double.NaN } };
        for (uint seed = 1; seed <= 400 && groups < 20; seed++)
        {
            var members = RandomEvent.Build(seed, players, 5, TornadoKind.Normal);
            if (members.Count < 3) continue;
            groups++;
            var list = members.ConvertAll(m => new VortexEntry { Born = m.Delay + 40, Warning = 40, Siren = m.Delay <= 0 });
            only &= list.Count(e => e.Siren) == 1 && Warning.Running(list, 39.9) && !Warning.Running(list, 40);
        }
        check("B213 a random group: only the first one's warning sounds", only && groups > 0, $"{groups} groups");

        // One in the warning, one in the pause after it, one when it is over.
        var two = new Run();
        two.Add();
        two.To(20);
        var second = two.Add();
        two.To(200);
        var third = two.Add();
        two.To(260);
        check("B214 a second summon within the pause: no sirens, none extended",
              !second.Siren && !third.Siren && two.WindUps == 1 && Math.Abs(two.Stopped - 40) < 2 * Dt, $"down at {two.Stopped:F1} s");
        two.To(341);
        bool fourth = two.Add().Siren;
        two.To(380);
        check("B214 after the pause, 5 minutes from the wind-down: sirens again", fourth && two.WindUps == 2 && two.Sounding, "");

        Tuning.SirenPause = 0;
        var every = new Run();
        every.Add();
        every.To(52);
        double low = every.Loud;
        every.Jump = 0;
        bool again = every.Add().Siren;
        every.To(52 + Dt);
        double step = Math.Abs(every.Loud - low);
        every.To(77);
        check("B215 sirenpause 0: a restart from the wind-down, no jump",
              again && every.Sounding && every.WindUps == 2 && low > 0.003 && low < 0.5 && every.Loud > 0.5 && every.Jump < 0.03 && step < 0.02,
              $"level {low:F2} to {every.Loud:F2}, speed {every.Jump:F3} a frame at most");
        every.Add();
        every.To(116);
        check("B215 sirenpause 0: every tornado's warning counts", every.Sounding && every.WindUps == 2, $"down at {every.Stopped:F1} s");
        Tuning.SirenPause = 1;

        var muted = new Run { Audible = false };
        muted.Add();
        muted.To(60);
        muted.Audible = true;
        check("B216 muted sirens don't count as having sounded", muted.Add().Siren, "");

        var stop = new Run();
        var entry = stop.Add();
        stop.To(8);
        entry.EndedAt = 8;
        stop.To(60);
        check("B217 Stop all in the warning: down at once", Math.Abs(stop.Stopped - 8) < 2 * Dt && stop.Silent < 8 + 40,
              $"last heard {stop.Silent - 8:F0} s after it");
        bool held = !stop.Add().Siren;
        stop.World = 2;
        check("B217 Stop all keeps the pause, a world load ends it", held && stop.Add().Siren, "");

        Tuning.Warning = 0;
        var none = new Run();
        var quiet = none.Add();
        none.To(20);
        check("B218 with warning 0 no sirens", !quiet.Siren && none.WindUps == 0 && none.Silent == 0, "");
        Tuning.Warning = 1;
    }
}
