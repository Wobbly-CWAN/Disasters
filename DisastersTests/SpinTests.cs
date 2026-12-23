// The funnel, the flying props, the dust, the debris, the cloud and the forces all turn the same way.
using System;
using Disasters;

internal static partial class Tests
{
    // +1 when b is anticlockwise of a round the axis, seen from above (x east, z north), as FlyingPlan.Spin = 1.
    private static int Way(double ax, double az, double bx, double bz) => Math.Sign(ax * bz - az * bx);

    private static void Spin()
    {
        // The model: a point the clip turns about +Y (Unity: x' = x cos + z sin, z' = z cos - x sin), under the root's x scale.
        double turn = -LifeState.ClipSpin * 0.1, x = 3, z = 4;
        double tx = x * Math.Cos(turn) + z * Math.Sin(turn), tz = z * Math.Cos(turn) - x * Math.Sin(turn);
        int funnel = Way(LifeState.MirrorX * x, z, LifeState.MirrorX * tx, tz);

        var t = new Twister
        {
            Foot = new V3(0, 0, 0), Height = 45, Width = 1, Power = 1, Strength = Math.Sqrt(45.0 / 70),
        };
        var at = new V3(25, 10, 0);
        var outer = Catch.Outer(CatchKind.Prop, t, at, default, 19.62);
        var lifted = Catch.Lifted(CatchKind.Prop, t, at, default, 1, 1, 19.62);
        Check("the forces turn with the funnel", funnel != 0 && Way(at.X, at.Z, at.X + outer.X, at.Z + outer.Z) == funnel
              && Way(at.X, at.Z, at.X + lifted.X, at.Z + lifted.Z) == funnel, $"funnel {funnel}");

        bool props = true, puffs = true;
        int seen = 0;
        for (int seed = 1; seed <= 20; seed++)
        {
            var plan = LookPlan(seed, seed % 5 == 0);
            var flying = new FlyingPlan(plan, 0);
            var sky = new SkyPlan(plan);
            double age = plan.Growth + 3, next = age + 0.05;
            var a = plan.Path.At(age);
            var b = plan.Path.At(next);
            for (int i = 0; i < flying.Props; i++)
            {
                PropPose p = flying.At(i, age), q = flying.At(i, next);
                if (!p.Shown || !q.Shown || p.Thrown || q.Thrown || p.Trip != q.Trip) continue;
                seen++;
                props &= Way(p.X - a.X, p.Z - a.Z, q.X - b.X, q.Z - b.Z) == funnel;
            }
            bool Turns(Speck p, Speck q) => Way(p.X - a.X, p.Z - a.Z, q.X - b.X, q.Z - b.Z) == funnel;
            puffs &= Turns(sky.Dust(0, age), sky.Dust(0, next)) && Turns(sky.Bit(0, age), sky.Bit(0, next))
                     && Turns(sky.Cloud(5, age), sky.Cloud(5, next));
        }
        Check("the flying props turn with the funnel", props && seen > 0, $"{seen} props");
        Check("the dust, debris and cloud turn with the funnel", puffs, "20 seeds");
    }
}
