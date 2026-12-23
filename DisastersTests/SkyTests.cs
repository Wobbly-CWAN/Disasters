// The sky that needs no game: B11 (cloud cover) and B12 (puff counts).
using System;
using Disasters;

internal static partial class Tests
{
    private static void B11B12()
    {
        foreach (var super in new[] { false, true })
        {
            bool top = true, ring = true, cover = true, gone = true;
            int most = 0;
            for (int seed = 1; seed <= 200; seed++)
            {
                var plan = LookPlan(seed, super);
                var sky = new SkyPlan(plan);
                double? stop = seed % 4 == 0 ? -plan.Buildup * 0.3 + seed % 50 : (double?)null;
                bool funnel = false, hoop = false;
                for (double age = -plan.Buildup; age <= plan.Life + 1; age += 1.0 / 30)
                {
                    bool early = stop.HasValue && age > stop.Value;
                    var life = early ? LifeCurve.EndEarly(plan, LifeCurve.At(plan, stop.Value), age - stop.Value)
                                     : LifeCurve.At(plan, age);
                    double radius = sky.CloudRadius(age, stop);
                    if (life.FunnelVisible != funnel) cover &= life.Cloud >= 0.8;
                    // The top ring's half width is 70 of the model's units, 0.935 heights at full scale.
                    if (LifeState.RingVisible(life.RingsTop) != hoop)
                        ring &= radius >= 0.935 * life.RingWidth(life.RingsTop) * (super ? 0.85 : 1);
                    funnel = life.FunnelVisible;
                    hoop = LifeState.RingVisible(life.RingsTop);
                    if (life.FunnelVisible && life.Cloud >= 0.8)
                    {
                        var middle = sky.Cloud(0, age, stop);
                        var at = plan.Path.At(age);
                        top &= Math.Sqrt((middle.X - at.X) * (middle.X - at.X) + (middle.Z - at.Z) * (middle.Z - at.Z))
                               <= middle.Size / 2 && middle.Y >= life.Tall - 0.031 * life.Height - middle.Size / 2 && middle.Alpha > 0.7;
                    }
                }
                double end = stop.HasValue ? stop.Value + LifeCurve.EndSeconds(plan) + 0.1 : plan.Life + 5;
                for (int i = 0; i < sky.Clouds; i++) gone &= sky.Cloud(i, end, stop).Alpha <= 0.004;
                for (int i = 0; i < sky.Dusts; i++) gone &= sky.Dust(i, end, stop).Alpha <= 0.004;
                for (int i = 0; i < sky.Debris; i++) gone &= sky.Bit(i, end, stop).Size <= 0;
                most = Math.Max(most, sky.Clouds + sky.Dusts + sky.Debris);
            }
            var kind = super ? "super" : "normal";
            Check($"B11 {kind}: the cloud is at least 0.8 when the funnel shows or goes", cover, "200 seeds");
            Check($"B11 {kind}: the middle puff covers the funnel's top", top, "200 seeds");
            Check($"B11 {kind}: the top ring switches inside the disc", ring, "200 seeds");
            // The super's own counts (100, 240, 120) are over the 250 written for a normal one.
            Check($"B12 {kind}: puffs", most <= (super ? 460 : 250), most.ToString());
            Check($"B12 {kind}: gone 5 s after the end", gone, "200 seeds");
        }
    }
}
