using System;
using System.Linq;
using Disasters.Water;
using Disasters.Weather;

/// <summary>The swim animation's pose and what goes with it (plan-swim.md), without the game: B830 on.</summary>
internal static class SwimTests
{
    private const double Dt = 1.0 / 60;
    private static readonly SwimShape Shape = new SwimShape { Lean = 58, Rate = 1, Arms = 72 };
    private static Action<string, bool, string> _check;

    private static SwimInput Fresh(double forward = 1, double side = 0) =>
        new SwimInput { Forward = forward, Side = side, Speed = 3.5, Lift = 1 };

    // The joints' limits from the prefab: degrees about x, y, z, each way or from and to.
    private static bool Within(SwimJoint joint, Turn t, out string what)
    {
        what = "";
        switch (joint)
        {
            case SwimJoint.ArmL:
            case SwimJoint.ArmR:
                var rest = new V3(joint == SwimJoint.ArmL ? -1 : 1, 0, 0);
                var d = t.Rotate(rest);
                double off = Math.Acos(Math.Max(-1, Math.Min(1, d.X * rest.X))) * 180 / Math.PI;
                what = $"{off:F1} from sideways";
                return off <= 80.01;
            case SwimJoint.ElbowL:
            case SwimJoint.ElbowR: return X(t, 0, 100, out what);
            case SwimJoint.KneeL:
            case SwimJoint.KneeR: return X(t, 0, 90, out what);
            case SwimJoint.ThighL:
            case SwimJoint.ThighR: return X(t, -90, 90, out what);
            case SwimJoint.Head: return X(t, -60, 60, out what);
            case SwimJoint.Chest:
                // x then y, as the pose builds it.
                double cx = 2 * Math.Atan2(t.X, t.W) * 180 / Math.PI, cy = 2 * Math.Atan2(t.Y, t.W) * 180 / Math.PI;
                what = $"x {cx:F1} y {cy:F1}";
                return Math.Abs(cx) <= 85 && Math.Abs(cy) <= 40;
            default: return true;
        }
    }

    private static bool X(Turn t, double low, double high, out string what)
    {
        double angle = 2 * Math.Atan2(t.X, t.W) * 180 / Math.PI;
        what = $"x {angle:F1}";
        return angle >= low - 0.01 && angle <= high + 0.01 && Math.Abs(t.Y) < 1e-9 && Math.Abs(t.Z) < 1e-9;
    }

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Limits();
        Twist();
        Smooth();
        Weights();
        Rates();
        Speed();
        Rowing();
        Floating();
        Weary();
    }

    private static void Limits()
    {
        var pose = new Turn[SwimState.Joints];
        var bad = "";
        int count = 0;
        double[] sticks = { -1, -0.5, 0, 0.5, 1 };
        foreach (double forward in sticks)
            foreach (double side in sticks)
                foreach (double weary in new[] { 0.0, 0.5, 1 })
                    foreach (double arms in new[] { 40.0, 72, 78 })
                        for (int flags = 0; flags < 8; flags++)
                        {
                            var input = Fresh(forward, side);
                            input.Weary = weary;
                            input.Under = (flags & 1) != 0;
                            input.Reach = (flags & 2) != 0 ? 1 : 0;
                            input.Pull = (flags & 4) != 0;
                            input.Chest = 30;
                            var shape = Shape;
                            shape.Arms = arms;
                            // From treading fresh, so the steps walk through the blend as well as the whole cycle.
                            var state = new SwimState();
                            state.Step(Dt, true, Fresh(0), shape);
                            for (int step = 0; step < 90; step++)
                            {
                                state.Step(Dt, true, input, shape);
                                state.Pose(input, shape, pose);
                                for (int j = 0; j < pose.Length; j++, count++)
                                    if (!Within((SwimJoint)j, pose[j], out var what) && bad == "")
                                        bad = $"{(SwimJoint)j} {what} at stick {forward}/{side}, weary {weary}, flags {flags}, step {step}";
                            }
                        }
        _check("B830 every joint stays inside its limits", bad == "", bad == "" ? $"{count} turns" : bad);
    }

    private static void Twist()
    {
        var pose = new Turn[SwimState.Joints];
        double twist = 0, mirror = 0;
        foreach (bool under in new[] { false, true })
            foreach (double forward in new[] { -1.0, 0, 1 })
            {
                var input = Fresh(forward);
                input.Under = under;
                var state = new SwimState();
                for (int step = 0; step < 240; step++)
                {
                    state.Step(Dt, true, step < 120 ? input : Fresh(0), Shape);
                    state.Pose(input, Shape, pose);
                    foreach (var j in new[] { SwimJoint.ArmL, SwimJoint.ArmR }) twist = Math.Max(twist, Math.Abs(2 * Math.Atan2(pose[(int)j].X, pose[(int)j].W)) * 180 / Math.PI);
                }
            }
        // Crawl: half a stroke later (24 steps at 4 m/s) the right arm is where the left one was. Under water both at once.
        foreach (bool under in new[] { false, true })
        {
            var input = Fresh();
            input.Speed = 4;
            input.Under = under;
            var state = new SwimState();
            var lefts = new V3[120];
            for (int step = 0; step < 120; step++)
            {
                state.Step(Dt, true, input, Shape);
                state.Pose(input, Shape, pose);
                lefts[step] = pose[(int)SwimJoint.ArmL].Rotate(new V3(-1, 0, 0));
                int back = under ? step : step - 24;
                if (step < 30 || back < 0) continue;
                var right = pose[(int)SwimJoint.ArmR].Rotate(new V3(1, 0, 0));
                mirror = Math.Max(mirror, (new V3(-right.X, right.Y, right.Z) - lefts[back]).Length);
            }
        }
        _check("B831 arm turns have no twist and left mirrors right", twist < 1 && mirror < 0.02, $"twist {twist:F3} deg, mirror off by {mirror:F4}");
    }

    private static void Smooth()
    {
        var pose = new Turn[SwimState.Joints];
        var last = new Turn[SwimState.Joints];
        var random = new Random(832);
        var state = new SwimState();
        var input = Fresh();
        double most = 0;
        string where = "";
        for (int step = 0; step < 60 * 600; step++)
        {
            if (random.Next(20) == 0) { input.Forward = random.Next(3) - 1; input.Side = random.Next(3) - 1; }
            if (random.Next(90) == 0) input.Under = !input.Under;
            if (random.Next(90) == 0) { input.Reach = 1 - input.Reach; input.Pull = false; }
            if (random.Next(60) == 0) input.Pull = input.Reach > 0;
            state.Step(Dt, true, input, Shape);
            state.Pose(input, Shape, pose);
            if (step > 0)
                for (int j = 0; j < pose.Length; j++)
                {
                    double turned = Turn.Angle(pose[j], last[j]);
                    if (turned > most) { most = turned; where = ((SwimJoint)j).ToString(); }
                }
            Array.Copy(pose, last, pose.Length);
        }
        _check("B832 no joint target jumps, also while the stick flips", most <= 18, $"most {most:F1} deg in a step ({where})");
    }

    private static void Weights()
    {
        var state = new SwimState();
        var input = Fresh();
        int up = 0, down = 0;
        while (state.Weight < 1 && up < 100) { state.Step(Dt, true, input, Shape); up++; }
        while (!state.Off && down < 100) { state.Step(Dt, false, input, Shape); down++; }
        double want = SwimState.Blend / Dt;
        bool none = new SwimState().Weight == 0 && state.Weight == 0;
        _check("B833 the weight goes 0 to 1 and back in 0.33 s, and at 0 the game's turn stands alone",
               Math.Abs(up - want) <= 1 && Math.Abs(down - want) <= 1 && none, $"up {up} steps, down {down}, wanted {want:F0}; weight {state.Weight}");
    }

    private static void Rates()
    {
        var input = Fresh();
        double slow = SwimState.StrokeRate(input, 1);
        input.Speed = 3;
        double three = SwimState.StrokeRate(input, 1);
        input.Speed = 4;
        double four = SwimState.StrokeRate(input, 1);
        input.Speed = 9;
        double capped = SwimState.StrokeRate(input, 1);
        input.Weary = 1;
        double tired = SwimState.StrokeRate(input, 1);
        input.Weary = 0;
        input.Under = true;
        double under = SwimState.StrokeRate(input, 1);
        bool forward = true, backward = true;
        foreach (double stick in new[] { 1.0, 0, -1 })
        {
            var state = new SwimState();
            double was = 0;
            // Kept short of the phase's wrap at two strokes.
            for (int step = 0; step < 40; step++)
            {
                state.Step(Dt, true, Fresh(stick), Shape);
                if (step > 0) { if (stick >= 0) forward &= state.Stroke > was; else backward &= state.Stroke < was; }
                was = state.Stroke;
            }
        }
        _check("B834 the stroke goes by speed, tiredness and depth, and runs backward only swimming backward",
               Math.Abs(three - 1.05) < 1e-9 && Math.Abs(four - 1.25) < 1e-9 && capped == four && Math.Abs(tired - four * 0.55) < 1e-9
               && Math.Abs(under - four * 0.65) < 1e-9 && slow > three && forward && backward,
               $"3 m/s {three:F2}, 4 m/s {four:F2}, spent {tired:F2}, under {under:F2} cycles/s");
    }

    private static void Speed()
    {
        const double multiplier = 1.3;
        double worst = 0;
        for (int lean = 0; lean <= 75; lean += 5)
            for (int heading = 0; heading < 360; heading += 45)
                foreach (double side in new[] { -1.0, 0, 1 })
                    foreach (double forward in new[] { -1.0, 0, 1 })
                    {
                        if (forward == 0 && side == 0) continue;
                        var turn = Turn.AboutY(heading) * Turn.AboutX(forward < 0 ? -30 : lean) * Turn.AboutZ(-25 * side);
                        var ahead = turn.Rotate(new V3(0, 0, 1));
                        var right = turn.Rotate(new V3(1, 0, 0));
                        var f = ahead.Flat * (1 / ahead.Flat.Length);
                        var r = new V3(f.Z, 0, -f.X);
                        double x = side * 2.5, y = forward * (forward > 0 ? 4 : 2.5);
                        V3 flat = f * y + r * x, led = (ahead * y + right * x).Flat;
                        var flow = new V3(0.4, 0, -0.2);
                        var upright = flat * multiplier + PeopleRules.Stroke(0.74, flow, flat);
                        var leaned = led * multiplier + PeopleRules.Upright(flat, led, multiplier) + PeopleRules.Stroke(0.74, flow, flat);
                        worst = Math.Max(worst, Math.Abs(leaned.Length - upright.Length) / upright.Length);
                    }
        _check("B835 leaning leaves the speed as it was, at any lean and stick", worst <= 0.01, $"worst {worst * 100:F2} %");
    }

    // Arms and legs as rods on a leaning body in calm water: where each limb part is, from the pose.
    private static V3[] Places(Turn[] pose, double lean)
    {
        var body = Turn.AboutX(lean);
        var chest = new V3(0, 0.39, 0);
        var at = new V3[11];
        at[0] = new V3(0, 0, 0);
        at[1] = body.Rotate(chest);
        at[2] = body.Rotate(new V3(0, 0.77, 0));
        for (int side = 0; side < 2; side++)
        {
            bool left = side == 0;
            double sign = left ? -1 : 1;
            var shoulder = body.Rotate(new V3(sign * 0.24, 0.61, 0));
            var upper = body * pose[(int)(left ? SwimJoint.ArmL : SwimJoint.ArmR)];
            var lower = upper * pose[(int)(left ? SwimJoint.ElbowL : SwimJoint.ElbowR)];
            var elbow = shoulder + upper.Rotate(new V3(sign * 0.4, 0, 0));
            at[3 + 2 * side] = shoulder + upper.Rotate(new V3(sign * 0.2, 0, 0));
            at[4 + 2 * side] = elbow + lower.Rotate(new V3(sign * 0.2, 0, 0));
            var hip = body.Rotate(new V3(sign * 0.2, 0.04, 0));
            var thigh = body * pose[(int)(left ? SwimJoint.ThighL : SwimJoint.ThighR)];
            var shin = thigh * pose[(int)(left ? SwimJoint.KneeL : SwimJoint.KneeR)];
            var knee = hip + thigh.Rotate(new V3(0, -0.21, 0));
            at[7 + 2 * side] = hip + thigh.Rotate(new V3(0, -0.1, 0));
            at[8 + 2 * side] = knee + shin.Rotate(new V3(0, -0.14, 0));
        }
        return at;
    }

    private static readonly BodyPart[] Parts =
    {
        BodyPart.Hip, BodyPart.Chest, BodyPart.Head, BodyPart.Arm, BodyPart.Arm, BodyPart.Arm, BodyPart.Arm,
        BodyPart.UpperLeg, BodyPart.LowerLeg, BodyPart.UpperLeg, BodyPart.LowerLeg,
    };

    // As the joints weigh them; the lift is an acceleration, so each part's counts by its mass.
    private static readonly double[] Masses = { 3.13, 3.13, 1.25, 2.5, 2, 2.5, 2, 1.88, 1.88, 1.88, 1.88 };

    private static void Rowing()
    {
        double Mean(double weight)
        {
            var input = Fresh();
            var state = new SwimState();
            var pose = new Turn[SwimState.Joints];
            V3[] last = null;
            var sum = new V3(0, 0, 0);
            int steps = 0;
            double cycle = 1 / SwimState.StrokeRate(input, 1);
            for (int step = 0; step * Dt < 1 + 4 * cycle; step++)
            {
                state.Step(Dt, true, input, Shape);
                state.Pose(input, Shape, pose);
                var at = Places(pose, 58);
                if (last != null && step * Dt > 1)
                {
                    var speeds = at.Select((p, i) => (p - last[i]) * (1 / Dt)).ToArray();
                    var mean = speeds.Aggregate(new V3(0, 0, 0), (a, b) => a + b) * (1.0 / speeds.Length);
                    var push = new V3(0, 0, 0);
                    for (int i = 0; i < at.Length; i++)
                    {
                        double share = PeopleRules.Share(0.3, at[i].Y, PeopleRules.HalfHeight(Parts[i]));
                        var moving = i >= 3 ? PeopleRules.Limb(speeds[i], mean, weight) : speeds[i];
                        if (share > 0) push += PeopleRules.Push(share, new V3(0, 0, 0), 0, moving, 9.81).Flat * Masses[i];
                    }
                    sum += push * (1.0 / Masses.Sum());
                    steps++;
                }
                last = at;
            }
            return (sum * (1.0 / steps)).Length;
        }
        double with = Mean(1), without = Mean(0);
        _check("B836 moving limbs don't row the swimmer along", with < 0.02, $"mean push {with:F4} m/s2, {without:F3} without the change");
    }

    private static void Floating()
    {
        var pose = new Turn[SwimState.Joints];
        // The hip's depth at which the lift of all parts carries their weight, and the head's height over the water there.
        (double Share, double Head) Balance(double forward, double lean)
        {
            var input = Fresh(forward);
            var state = new SwimState();
            var shape = Shape;
            shape.Lean = lean;
            state.Step(Dt, true, input, shape);
            double cycle = 1 / SwimState.StrokeRate(input, 1), shares = 0, head = 0;
            int steps = 0;
            for (double t = 0; t < 4 * cycle; t += Dt, steps++)
            {
                state.Step(Dt, true, input, shape);
                state.Pose(input, shape, pose);
                var at = Places(pose, forward > 0 ? lean : 8);
                double low = -2, high = 2, mean = 0;
                for (int k = 0; k < 40; k++)
                {
                    double water = (low + high) / 2;
                    double lift = at.Select((p, i) => Masses[i] * PeopleRules.Share(water, p.Y, PeopleRules.HalfHeight(Parts[i]))).Sum() / Masses.Sum();
                    mean = at.Select((p, i) => PeopleRules.Share(water, p.Y, PeopleRules.HalfHeight(Parts[i]))).Average();
                    if (lift * PeopleRules.Lift > 1) high = water; else low = water;
                }
                shares += mean;
                head += at[2].Y - low;
            }
            return (shares / steps, head / steps);
        }
        var leaned = Balance(1, 58);
        var upright = Balance(1, 0);
        // The head's joint is its neck: the spike read it 0.06 to 0.11 m over the water leaned, and the head itself well out.
        _check("B837 a leaned swimmer floats as deep as an upright one, the neck not under",
               leaned.Head >= 0 && Math.Abs(leaned.Share - upright.Share) <= 0.02,
               $"head {leaned.Head:F2} m over (upright {upright.Head:F2}), share {leaned.Share:F3} and {upright.Share:F3}");
    }

    private static void Weary()
    {
        double At(double seconds, double limit)
        {
            var clock = new SwimClock();
            clock.Step(seconds, true, false, false, limit);
            return clock.Weary(limit);
        }
        double before = At(49.9, 60), warned = At(50, 60), limit = At(60, 60), spent = At(70, 60), off = At(500, 0);
        _check("B838 tiredness shows from the warning, half at the limit, whole 10 s on, never without a limit",
               before == 0 && warned == 0 && Math.Abs(limit - 0.5) < 1e-9 && spent == 1 && off == 0, $"{before} {warned} {limit} {spent} {off}");
        var pose = new Turn[SwimState.Joints];
        double most = 0;
        foreach (double forward in new[] { -1.0, 0, 1 })
        {
            var input = Fresh(forward, 1);
            input.Lift = 0;
            var state = new SwimState();
            for (int step = 0; step < 60; step++)
            {
                state.Step(Dt, true, input, Shape);
                state.Pose(input, Shape, pose);
                most = Math.Max(most, Turn.Angle(pose[(int)SwimJoint.Hip], Turn.Identity));
            }
        }
        _check("B839 no lift, no lean", most < 0.01, $"hip {most:F3} deg");
    }
}
