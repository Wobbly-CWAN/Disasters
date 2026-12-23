// The flying props that need no game: B49 to B52.
using System;
using System.Linq;
using Disasters;

internal static partial class Tests
{
    private static TornadoPlan LookPlan(int seed, bool super, double? height = null)
    {
        var kind = super ? TornadoKind.Super : TornadoKind.Normal;
        return seed % 2 == 0 ? TornadoPlan.Natural((uint)seed, kind, new Point2(10, 20), null, height)
                             : TornadoPlan.Summon((uint)seed, kind, new Point2(10, 20), seed % 360, null, null, height);
    }

    private static bool Same(PropPose a, PropPose b) =>
        a.Shown == b.Shown && a.Thrown == b.Thrown && a.X == b.X && a.Y == b.Y && a.Z == b.Z && a.Scale == b.Scale && a.Turn == b.Turn;

    private static void B49()
    {
        bool same = true;
        for (int seed = 1; seed <= 200; seed++)
        {
            var plan = LookPlan(seed, seed % 9 == 0);
            var first = new FlyingPlan(plan, 0);
            var again = new FlyingPlan(LookPlan(seed, seed % 9 == 0), 0);
            var late = new FlyingPlan(plan, 0);
            var at40 = Enumerable.Range(0, late.Props).Select(i => late.At(i, 40)).ToArray();
            for (int a = 0; a < 20; a++)
                for (int i = 0; i < first.Props; i++) same &= Same(first.At(i, a * 4), again.At(i, a * 4));
            for (int i = 0; i < first.Props; i++) same &= first.Kind(i) == late.Kind(i) && Same(first.At(i, 40), at40[i]);
        }
        Check("B49 the same seed gives the same places, also when first asked at age 40", same, "200 seeds");
    }

    // Every prop, frame by frame at 60 fps, as the game draws it.
    private static void Fly(TornadoPlan plan, TerrainProbe terrain, double? stopAge, double limit, ref double worst, ref int pops,
                            ref long outside, ref long samples)
    {
        const double dt = 1.0 / 60;
        var flying = new FlyingPlan(plan, 0);
        double end = stopAge.HasValue ? stopAge.Value + LifeCurve.EndSeconds(plan) : plan.Life;
        for (int i = 0; i < flying.Props; i++)
        {
            var landing = new PropLanding();
            bool was = false;
            double x = 0, y = 0, z = 0, scale = 0;
            double size = PropKind.All[flying.Kind(i)].Size * flying.Enlarged;
            for (double age = 0; age <= end; age += dt)
            {
                var pose = flying.At(i, age, stopAge);
                var foot = plan.Path.At(age);
                double ground = 0;
                if (terrain != null) terrain(foot.X, foot.Z, out ground);
                bool shown = pose.Shown;
                double world = ground + pose.Y;
                if (shown && pose.Thrown)
                {
                    shown = landing.Shows(flying, i, pose, ground, terrain);
                    world = landing.Base + pose.Y;
                }
                double below = 0;
                if (terrain != null) terrain(pose.X, pose.Z, out below);
                if (shown && was && pose.Scale > 0.05 && scale > 0.05)
                {
                    double step = Math.Sqrt((pose.X - x) * (pose.X - x) + (world - y) * (world - y) + (pose.Z - z) * (pose.Z - z));
                    worst = Math.Max(worst, step / limit);
                }
                // Appearing or going: only tiny, or under the ground.
                if (shown && !was && pose.Scale > 0.05) pops++;
                // Going: tiny, or hidden under the ground where it is now.
                if (!shown && was && scale > 0.05 && (!pose.Thrown || !pose.Shown || world > below - size / 2)) pops++;
                if (shown && !pose.Thrown)
                {
                    var life = LifeCurve.At(plan, age);
                    double r = Math.Sqrt((pose.X - foot.X) * (pose.X - foot.X) + (pose.Z - foot.Z) * (pose.Z - foot.Z));
                    samples++;
                    if (r <= life.Width * life.Height * FlyingPlan.Funnel(pose.Y / life.Height)) outside++;
                }
                was = shown;
                x = pose.X;
                y = world;
                z = pose.Z;
                scale = pose.Scale;
            }
        }
    }

    // What B50 and B51 count over a range of seeds; two ranges add up to their sum.
    private struct PropCount
    {
        internal double Worst;
        internal int Pops;
        internal long Inside, Samples;

        internal PropCount Add(PropCount o) => new PropCount
            { Worst = Math.Max(Worst, o.Worst), Pops = Pops + o.Pops, Inside = Inside + o.Inside, Samples = Samples + o.Samples };
    }

    private static PropCount B50B51(bool super, int from, int to)
    {
        var count = new PropCount();
        for (int seed = from; seed <= to; seed++)
        {
            var plan = LookPlan(seed, super, seed <= 4 ? (super ? 520 : 180) : (double?)null);
            double? stop = seed % 5 == 0 ? 20 + seed % 60 : (double?)null;
            // Level ground, and every third one over a slope of 17 degrees either way.
            TerrainProbe terrain = null;
            if (seed % 3 == 0)
            {
                double slope = seed % 2 == 0 ? 0.3 : -0.3;
                terrain = (double x, double z, out double h) => { h = slope * (x - 10); return true; };
            }
            Fly(plan, terrain, stop, super ? 2.5 : 1.3 * 180 / 120, ref count.Worst, ref count.Pops, ref count.Inside, ref count.Samples);
        }
        return count;
    }

    private static void B50B51Checks(bool super, PropCount c)
    {
        var kind = super ? "super" : "normal";
        Check($"B50 {kind}: no prop jumps between frames", c.Worst <= 1, $"worst step {c.Worst:F2} of the limit");
        Check($"B50 {kind}: none appears or goes in clear air", c.Pops == 0, $"{c.Pops} pops");
        Check($"B51 {kind}: outside the funnel", c.Samples > 0 && c.Inside <= 0.02 * c.Samples, $"{c.Inside} inside of {c.Samples}");
    }

    private static void B52()
    {
        var at = new[] { (50.0, 18), (85.0, 24), (120.0, 30) };
        bool counts = at.All(p => FlyingPlan.Count(LookPlan(2, false, p.Item1), 0) == p.Item2)
                      && FlyingPlan.Count(LookPlan(2, true), 0) == 60 && FlyingPlan.Count(LookPlan(2, false, 120), 1) == 18;
        Check("B52 counts", counts, "18, 24, 30; super 60; a second one 0.6 times");
        bool before = true, after = true, stopped = true, unique = true, replaced = true;
        for (int seed = 1; seed <= 200; seed++)
        {
            var plan = LookPlan(seed, seed % 7 == 0);
            var flying = new FlyingPlan(plan, 0);
            var kinds = Enumerable.Range(0, flying.Props).Select(flying.Kind).ToList();
            unique &= PropKind.All.Select((k, n) => !k.Unique || kinds.Count(x => x == n) <= 1).All(x => x);
            double stop = 15 + seed % 70;
            for (int i = 0; i < flying.Props; i++)
            {
                before &= !flying.At(i, -1).Shown && !flying.At(i, 0).Shown;
                after &= !flying.At(i, plan.Life + 5).Shown;
                stopped &= !flying.At(i, stop + LifeCurve.EndSeconds(plan), stop).Shown;
            }
            var loaded = PropKind.All.Select((k, n) => n % 3 != 0).ToArray();
            var fewer = new FlyingPlan(plan, 0, loaded);
            replaced &= Enumerable.Range(0, fewer.Props).All(i => loaded[fewer.Kind(i)]) && fewer.Props >= flying.Props - 2;
        }
        var big = new FlyingPlan(LookPlan(2, true, 440), 0);
        double most = 0, plain = 0;
        var small = new FlyingPlan(LookPlan(2, false), 0);
        for (double age = 0; age < 200; age += 0.5)
        {
            for (int i = 0; i < big.Props; i++) most = Math.Max(most, big.At(i, age).Scale);
            for (int i = 0; i < small.Props; i++) plain = Math.Max(plain, small.At(i, age).Scale);
        }
        Check("B52 a supertornado's props are drawn 1.5 times as large", Math.Abs(most - 1.5) < 1e-6 && Math.Abs(plain - 1) < 1e-6,
              $"{most:F2} and {plain:F2}");
        Check("B52 none before touchdown", before, "200 seeds");
        Check("B52 all gone 5 s after the end", after, "200 seeds");
        Check("B52 all gone by the end of Stop all", stopped, "200 seeds");
        Check("B52 at most one cow and one piano", unique, "200 seeds");
        Check("B52 a missing kind is replaced by a loaded one", replaced, "200 seeds");
        Check("B52 nothing loaded: no props", new FlyingPlan(LookPlan(3, false), 0, new bool[PropKind.All.Length]).Props == 0, "0");
    }
}
