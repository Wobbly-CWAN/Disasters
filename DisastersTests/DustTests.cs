// The dust along the ground, without the game: B230 what it costs, B231 where it is and how it moves, B232 it comes and goes
// without a jump, B233 a warning's wisps, B234 its colours.
using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

internal static class DustTests
{
    private const double Step = 1.0 / 60;

    private static DustSource Tornado(int id, double height, bool super, double x = 0, double z = 0)
    {
        var spec = KindSpec.Of(super ? TornadoKind.Super : TornadoKind.Normal);
        return new DustSource
        {
            Id = id, Foot = new V3(x, 0, z), Super = super, Drag = spec.PullFactor * height,
            Inner = Math.Max(4, spec.FullWidth * height * FlyingPlan.Funnel(0) * 1.15), Power = 1,
        };
    }

    private static DustEye Eye(double x, double y, double z, double yaw = 0, double aspect = 16.0 / 9) =>
        new DustEye { At = new V3(x, y, z), Yaw = yaw, Tan = Math.Tan(Math.PI / 6), Aspect = aspect };

    // A slope of one in eight, with the sea to the west.
    private static double Hill(double x, double z) => x < -60 ? 0 : 0.125 * (x + 60);

    private static bool Slope(double x, double z, double from, out double height, out DustGround ground)
    {
        height = Hill(x, z);
        ground = x < -60 ? DustGround.Water : DustGround.Grass;
        return true;
    }

    private static bool Flat(double x, double z, double from, out double height, out DustGround ground)
    {
        height = 0;
        ground = DustGround.Grass;
        return true;
    }

    internal static void Run(Action<string, bool, string> check)
    {
        Cost(check);
        Place(check);
        Smooth(check);
        Wisps(check);
        Colours(check);
    }

    private static void Cost(Action<string, bool, string> check)
    {
        double worst = 0, worstMean = 0;
        int most = 0, rays = 0;
        string where = "";
        bool Counted(double x, double z, double from, out double height, out DustGround ground) { rays++; return Flat(x, z, from, out height, out ground); }
        foreach (int tornados in new[] { 1, 3, 5 })
            foreach (int cameras in new[] { 1, 2, 4 })
                foreach (double distance in new[] { 12.0, 30, 80, 150 })
                {
                    var field = new DustField(DustField.Most * 2, 3);
                    var gusts = new Gusts(3, 0);
                    var rings = Enumerable.Range(0, tornados).Select(i => Tornado(i + 1, i % 2 == 0 ? 78 : 440, i % 2 == 1, 60 * i, 40 * i)).ToArray();
                    var eyes = Enumerable.Range(0, cameras).Select(i => Eye(3 * i, 3, -distance)).ToArray();
                    double sum = 0;
                    int steps = 0;
                    for (double t = 0; t < 15; t += Step)
                    {
                        for (int i = 0; i < rings.Length; i++) rings[i].Gust = gusts.Level(t);
                        field.Tick(Step, rings, eyes, 1, Counted);
                        most = Math.Max(most, field.Live);
                        if (t < 3) continue;
                        steps++;
                        sum += field.Cover;
                        if (field.Cover > worst) { worst = field.Cover; where = $"{tornados} tornados, {cameras} cameras, {distance:F0} m"; }
                    }
                    worstMean = Math.Max(worstMean, sum / steps);
                }
        check("B230 one pool, whatever the number of tornados and cameras", most <= DustField.Most, $"{most} puffs");
        check("B230 it covers little of any picture", worst < 1.4 * DustField.CoverCap && worstMean < DustField.CoverCap, $"at most {worst:F2} pictures ({where}), {worstMean:F2} on average there");
        check("B230 few looks at the ground", rays / (36 * 15.0) < 900, $"{rays / (36 * 15.0):F0} a second");
        var one = new[] { Tornado(1, 78, false) };
        check("B230 fewer in a split screen", DustField.Wanted(one, 4, 1) < DustField.Wanted(one, 2, 1) && DustField.Wanted(one, 2, 1) < DustField.Wanted(one, 1, 1), "1, 2 and 4 cameras");
        var inside = Eye(0, 3, -60);
        inside.Inside = true;
        inside.Indoors = 1;
        var indoors = new DustField(DustField.Most, 5);
        bool outside = true;
        for (double t = 0; t < 8; t += Step)
        {
            indoors.Tick(Step, one, new[] { inside }, 1, Flat);
            foreach (var p in indoors.Puffs) outside &= !p.Live || p.Alpha <= 0 || (p.At - inside.At).Length > 15;
        }
        check("B230 none round a camera indoors", outside, "15 m");
        check("B230 none with the debris setting at 0", DustField.Wanted(one, 1, 0) == 0, "");
    }

    private static void Place(Action<string, bool, string> check)
    {
        var ring = Tornado(1, 78, false);
        ring.Gust = 0.5;
        var field = new DustField(DustField.Most, 11);
        // Level from the ground, so an eye up a slope still sees its own.
        var eyes = new[] { Eye(0, Hill(0, -80) + 3, -80) };
        bool low = true, turns = true, faded = true, sea = true, near = false, foot = false;
        double tallest = 0, off = 0;
        for (double t = 0; t < 20; t += Step)
        {
            field.Tick(Step, new[] { ring }, eyes, 1, Slope);
            if (t < 4) continue;
            foreach (var p in field.Puffs)
            {
                if (!p.Live || p.Alpha < DustField.Faintest) continue;
                double up = p.At.Y - Hill(p.At.X, p.At.Z) - DustField.Rise * p.Size;
                off = Math.Max(off, Math.Abs(up));
                tallest = Math.Max(tallest, p.Size);
                double d = (p.At - ring.Foot).Flat.Length;
                low &= d <= ring.Drag * DustField.Edge + 1;
                // The spin: positive the way the forces turn.
                var inward = (ring.Foot - p.At).Flat * (1 / Math.Max(1e-6, d));
                turns &= d < 5 || p.Velocity.X * inward.Z - p.Velocity.Z * inward.X > 0;
                double away = (p.At - eyes[0].At).Length;
                faded &= away > DustField.FadeTo && p.Alpha <= DustField.Thick;
                sea &= p.At.X > -75 || p.Ground == DustGround.Water;
                near |= away < 30;
                foot |= d < 25;
            }
        }
        check("B231 it follows the ground", off < 1.6, $"at most {off:F2} m off a slope of one in eight");
        check("B231 knee-high to a few metres", tallest > 1 && tallest < 7, $"{tallest:F1} m");
        check("B231 inside the drag ring and a little past it", low, $"{ring.Drag * DustField.Edge:F0} m");
        check("B231 it turns with the funnel", turns, "every puff");
        check("B231 none right in front of the camera", faded, $"{DustField.FadeTo} m");
        check("B231 at the foot, and round the player too", near && foot, "from 80 m");
        check("B231 spray over water", sea, "");
        check("B231 thicker toward the foot, thin at the ring, none past it",
            DustField.Share(0, 100) > 0.99 && DustField.Share(60, 100) < DustField.Share(30, 100) && DustField.Share(90, 100) < 0.5 && DustField.Share(136, 100) <= 0, "");
        var gusty = ring;
        gusty.Gust = 1;
        var still = ring;
        still.Gust = 0;
        check("B231 thicker and faster in a gust", DustField.Level(gusty, 60) > 1.5 * DustField.Level(still, 60) && DustField.Speed(gusty, 60) > 1.3 * DustField.Speed(still, 60), "");
    }

    // A whole life: nothing jumps, there is more of it at full power than in the buildup, and all is gone by the end.
    private static void Smooth(Action<string, bool, string> check)
    {
        double jump = 0;
        int early = 0, full = 0, late = 0;
        foreach (bool stopped in new[] { false, true })
        {
            var plan = TornadoPlan.Natural(5, TornadoKind.Normal, new Point2(0, 0), null, 78);
            var gusts = new Gusts(plan.Seed, -plan.Buildup);
            var field = new DustField(DustField.Most, 17);
            double stop = plan.Growth + 10, end = stopped ? stop + LifeCurve.EndSeconds(plan) : plan.Life;
            var last = new DustPuff[DustField.Most];
            var from = plan.Path.At(plan.Growth);
            var eyes = new[] { Eye(from.X, 3, from.Z - 70) };
            for (double age = -plan.Buildup; age < end; age += Step)
            {
                var life = stopped && age > stop ? LifeCurve.EndEarly(plan, LifeCurve.At(plan, stop), age - stop) : LifeCurve.At(plan, age);
                var foot = plan.Path.At(age);
                var ring = Tornado(1, 78, false, foot.X, foot.Z);
                ring.Power = life.Power;
                ring.Gust = gusts.Level(age);
                field.Tick(Step, life.Power > 0 ? new[] { ring } : new DustSource[0], eyes, 1, Flat);
                for (int i = 0; i < last.Length; i++)
                {
                    var p = field.Puffs[i];
                    // A place taken by a new puff starts from nothing.
                    bool same = p.Live && last[i].Live && p.Age > last[i].Age;
                    double was = last[i].Live ? last[i].Alpha : 0, now = p.Live ? p.Alpha : 0;
                    jump = Math.Max(jump, same ? Math.Abs(now - was) : Math.Max(was, now));
                }
                Array.Copy(field.Puffs, last, last.Length);
                if (stopped) continue;
                if (age < 0) early = Math.Max(early, field.Live);
                if (life.Phase == TornadoPhase.Hold) full = Math.Max(full, field.Live);
            }
            late = Math.Max(late, field.Puffs.Count(p => p.Live && p.Alpha >= DustField.Faintest));
        }
        check("B232 nothing appears, goes or changes at once", jump < 0.06, $"at most {jump:F3} a frame");
        check("B232 it rises with the buildup", early > 0 && early < full, $"{early}, then {full} puffs");
        check("B232 none left when the tornado is gone", late == 0, $"{late}");
    }

    private static void Wisps(Action<string, bool, string> check)
    {
        int most = 0, seen = 0, calm = 0;
        double thick = 0;
        for (uint seed = 1; seed <= 20; seed++)
        {
            var gusts = new Gusts(seed, 0, 40);
            var field = new DustField(DustField.Most, seed);
            var ring = Tornado(1, 78, false);
            ring.Power = 0;
            bool any = false;
            for (double t = 0; t < 40; t += Step)
            {
                ring.Breeze = LifeCurve.S(0, 1, t / 40);
                ring.Gust = gusts.Level(t);
                field.Tick(Step, new[] { ring }, new[] { Eye(0, 3, -140) }, 1, Flat);
                most = Math.Max(most, field.Live);
                foreach (var p in field.Puffs) if (p.Live) { thick = Math.Max(thick, p.Alpha); any |= p.Alpha > 0.1; }
            }
            if (any) seen++;
            ring.Gust = 0;
            for (double t = 0; t < 5; t += Step) field.Tick(Step, new[] { ring }, new[] { Eye(0, 3, -140) }, 1, Flat);
            calm = Math.Max(calm, field.Live);
        }
        check("B233 a warning has a few wisps at most", most <= DustField.Wisps && most > 2 && thick <= DustField.Thick * DustField.WispThick, $"{most} puffs, {thick:F2} thick");
        check("B233 and nearly every warning has some", seen >= 18, $"{seen} of 20");
        check("B233 none between gusts", calm == 0, $"{calm}");
    }

    private static void Colours(Action<string, bool, string> check)
    {
        double most = 0;
        foreach (DustGround ground in Enum.GetValues(typeof(DustGround)))
        {
            DustField.Colour(ground, out var r, out var g, out var b);
            most = Math.Max(most, (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b))) / Math.Max(r, Math.Max(g, b)));
        }
        check("B234 no dust is orange: near grey over every ground", most < 0.15, $"saturation {most:F2} at most; the old foot dust had 0.26");
        double rim = 0;
        for (int i = 0; i < 64; i++)
            rim = Math.Max(rim, Math.Max(Math.Max(DustField.Shape(i / 31.5 - 1, -1), DustField.Shape(i / 31.5 - 1, 1)), Math.Max(DustField.Shape(-1, i / 31.5 - 1), DustField.Shape(1, i / 31.5 - 1))));
        check("B234 the puff's picture has no cut edge", rim < 0.01 && DustField.Shape(0, 0) > 0.7, $"{rim:F3} at the rim");
    }
}
