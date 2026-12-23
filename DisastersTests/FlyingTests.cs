using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

/// <summary>Planes and helicopters near a tornado (B260 to B264): the game's own flight sums (PlayerPlaneMovement,
/// PlayerHelicopterMovement) under the shipped pull, lift, throw and way down, over open ground and in a town of blocks.
/// A ball with a nose; the game's two crash rules judge every new contact.</summary>
internal static class FlyingTests
{
    private const double G = 19.62, Dt = 0.02, Half = 2;

    private enum Pilot { None, Idle, Trying }
    private enum End { Flying, Down, Wrecked }

    private static Twister Of(double height, V3 foot, V3 velocity)
    {
        bool super = height > 200;
        return new Twister
        {
            Foot = foot, Velocity = velocity, Height = height, Width = super ? 1.05 : 0.82, Power = 1, Super = super,
            Strength = Math.Sqrt((super ? 0.84 : 0.82) * height / 70),
        };
    }

    private static V3 Way(double degrees) => new V3(Math.Sin(degrees * Math.PI / 180), 0, Math.Cos(degrees * Math.PI / 180));
    private static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    // ------------------------------------------------------------------ in the drag

    private struct Pass { internal bool Lifted; internal double Nearest, Moved, Fastest; }

    // A helicopter from a place beside the tornado: hovering, or full speed away from it. thrust: m/s² (0.8 a step is 40).
    private static Pass Helicopter(double height, double share, double thrust)
    {
        var t = Of(height, default, default);
        double reach = Catch.PullRadius(CatchKind.Occupied, t);
        V3 p = new V3(share * reach, 25, 0), from = p, v = default;
        double throttle = 0;
        var pass = new Pass { Nearest = 1e9 };
        for (double now = 0; now < 20; now += Dt)
        {
            double d = Catch.Distance(t, p);
            pass.Nearest = Math.Min(pass.Nearest, d);
            if (d <= Flying.LiftRadius(t, p)) { pass.Lifted = true; break; }
            throttle += (1 - throttle) * Dt;
            v += (Flying.Pull(t, p, v) + Catch.Outward(t, p) * (thrust * throttle) - v) * Dt;
            p += v * Dt;
            pass.Fastest = Math.Max(pass.Fastest, v.Length);
        }
        pass.Moved = (p - from).Length;
        return pass;
    }

    // A plane coming in at 50 m/s along z, its line `miss` from the axis; it turns away `turnAt` from the axis (0: never).
    private static Pass Plane(double height, double miss, double speed, double turnAt)
    {
        var t = Of(height, default, default);
        double reach = Catch.PullRadius(CatchKind.Occupied, t), yaw = 0;
        V3 p = new V3(miss, 30, -reach - 100), v;
        var pass = new Pass { Nearest = 1e9 };
        for (double now = 0; now < 40; now += Dt)
        {
            double d = Catch.Distance(t, p);
            pass.Nearest = Math.Min(pass.Nearest, d);
            if (d <= Flying.LiftRadius(t, p)) { pass.Lifted = true; break; }
            if (turnAt > 0 && d < turnAt)
            {
                var away = Catch.Outward(t, p);
                double want = Math.Atan2(away.X, away.Z) * 180 / Math.PI, off = want - yaw;
                while (off > 180) off -= 360;
                while (off < -180) off += 360;
                // The nose follows the view with half a second's lag, 90 degrees a second at most.
                yaw += Math.Max(-90, Math.Min(90, off * 2)) * Dt;
            }
            v = Way(yaw) * speed + Flying.Drift(t, p);
            p += v * Dt;
            if (now > 2 && d > reach + 60) break;
        }
        pass.Moved = Math.Abs(p.X - miss);
        return pass;
    }

    // ------------------------------------------------------------------ lifted, thrown and down

    private struct Trip { internal End End; internal double ThrownAt, Held; internal bool Tumbles, WhileHeld, Through; }

    private static Trip One(ClimbTests.World world, bool plane, Pilot pilot, double height, uint seed, double startUp = 0)
    {
        var luck = new Rng(seed);
        bool super = height > 200;
        double angle = luck.Range(0, 360), miss = luck.Range(-0.15, 0.15) * height;
        V3 dir = Way(angle), side = new V3(-dir.Z, 0, dir.X), p = new V3(luck.Range(-12, 12), Half + 0.1 + startUp, luck.Range(-12, 12)), v = default;
        var t = Of(height, default, dir * luck.Range(super ? 5 : 3, super ? 9 : 6));
        var foot = p + side * miss - dir * Catch.PullRadius(CatchKind.Occupied, t);
        foot.Y = 0;
        double draw = luck.Next01(), spread = luck.Range(1, 1.25), liftedAt = -1, cameIn = 0, thrownAt = -1, touched = -1, still = 0;
        double nose = luck.Range(-1, 1), tilt = luck.Range(0, Math.PI), turning = 0, speed = 0, pitch = 0;
        V3 heading = dir;
        var way = new Climb();
        var fall = default(Flying.Descent);
        bool control = false, wreck = false;
        var trip = new Trip { ThrownAt = -1 };
        for (double now = 0; now < 200; now += Dt)
        {
            foot += t.Velocity * Dt;
            t.Foot = foot;
            var a = new V3(0, -G, 0);
            if (thrownAt < 0)
            {
                if (liftedAt < 0 && Catch.Distance(t, p) <= Flying.LiftRadius(t, p)) { liftedAt = now; cameIn = p.Y; }
                a += liftedAt < 0 ? startUp > 0 ? new V3(0, G, 0) : Catch.Outer(CatchKind.Occupied, t, p, v, G)
                                  : Catch.Lifted(CatchKind.Occupied, t, p, v, Half + 1, spread, G, way, now, world.Feel);
                if (liftedAt >= 0 && Flying.ThrowNow(t, p, cameIn, now - liftedAt, draw))
                {
                    thrownAt = now;
                    trip.ThrownAt = p.Y;
                    trip.Held = now - liftedAt;
                    fall = Flying.Draw(plane, super, luck);
                    trip.Tumbles = fall.Tumbles;
                    v += Flying.Thrown(fall, v, Catch.Throw(CatchKind.Occupied, t.Strength, Catch.Outward(t, p)));
                }
            }
            else
            {
                double since = now - thrownAt;
                if (!control && pilot != Pilot.None && since >= fall.ControlAfter)
                {
                    control = true;
                    heading = v.Flat * (1 / Math.Max(0.1, v.Flat.Length));
                    // The game takes the plane's speed from its body, along its nose: that points anywhere on one that tumbles.
                    speed = fall.Tumbles ? nose * v.Length : v.Flat.Length;
                }
                // The game holds its height from here: counted as saved.
                if (control && !plane) { trip.End = End.Flying; break; }
                // Levelling: a pendulum with the shipped spring and damping.
                turning += (-7 * Math.Sin(tilt) - 3.5 * turning) * Dt;
                if (!fall.Tumbles) tilt += turning * Dt;
                if (!control || speed < 21) a += Flying.Air(fall, v, Math.Cos(tilt), G);
                if (control)
                {
                    double reacted = since - fall.ControlAfter - 0.5;
                    speed += (pilot == Pilot.Trying && reacted > 0 ? 10 : -2 * Math.Sign(speed)) * Dt;
                    speed = Math.Max(-20, Math.Min(50, speed));
                    // Looks a little up and flies on; whoever does nothing keeps the nose 10 degrees down.
                    pitch += ((pilot == Pilot.Trying ? 8 : -10) - pitch) * 2 * Dt;
                    double r = pitch * Math.PI / 180;
                    double up = speed >= 20 ? Math.Sin(r) * speed + 2 : v.Y;
                    v = heading * (speed * Math.Cos(r)) + new V3(0, up, 0);
                    if (speed >= 20) a = default;
                    if (p.Y > 60 && speed > 30) { trip.End = End.Flying; break; }
                }
            }
            v += a * Dt;
            bool touching = false;
            void Hit(V3 n, V3 with)
            {
                touching = true;
                if (now - touched < 0.1) return;
                double hard = with.Length;
                wreck |= plane ? new V3(n.X * with.X, n.Y * with.Y, n.Z * with.Z).Length * 2 >= 40
                               : hard >= 15 && -Dot(n, with) / hard < 0.5;
            }
            var before = p;
            for (int i = 0; i < 4; i++) { p += v * (Dt / 4); world.Collide(ref p, ref v, Hit, Half); }
            if (p.Y < -1) trip.Through = true;
            if (touching)
            {
                touched = now;
                if (control) speed = Math.Min(speed, Dot(v, heading));
            }
            // Before it is lifted it only slides.
            if (wreck && liftedAt >= 0) { trip.End = End.Wrecked; trip.WhileHeld = thrownAt < 0; break; }
            wreck = false;
            still = thrownAt >= 0 && v.Length < 1 ? still + Dt : 0;
            if (still > 0.5 || (thrownAt >= 0 && now - thrownAt > 60)) { trip.End = End.Down; break; }
        }
        return trip;
    }

    private static ClimbTests.World Town()
    {
        var w = ClimbTests.Flat();
        var luck = new Rng(77);
        for (int x = -7; x <= 7; x++)
            for (int z = -7; z <= 7; z++)
            {
                if (x == 0 && z == 0) continue;
                double size = luck.Range(6, 11), tall = luck.Range(5, 28), cx = x * 45, cz = z * 45;
                w.Box(cx - size, cx + size, 0, tall, cz - size, cz + size);
            }
        return w;
    }

    internal static void Run(Action<string, bool, string> check)
    {
        foreach (double height in new[] { 78.0, 440.0 })
        {
            var t = Of(height, default, default);
            double reach = Catch.PullRadius(CatchKind.Occupied, t), lift = Catch.LiftRadius(CatchKind.Occupied, t);
            Console.WriteLine($"      {height:F0} m: drag {reach:F0} m, lift {lift:F0} m");
            foreach (var (name, thrust) in new[] { ("hovering", 0.0), ("rescue", 30), ("standard", 40), ("big", 50) })
                Console.WriteLine($"      helicopter {name,-9} " + string.Join("  ", new[] { 0.95, 0.9, 0.8, 0.7, 0.6, 0.5 }.Select(s =>
                {
                    var r = Helicopter(height, s, thrust);
                    return $"{s:F2}: {(r.Lifted ? "lifted" : "away  ")} {r.Moved,3:F0} m";
                })));
            foreach (double speed in new[] { 25.0, 50, 100 })
                Console.WriteLine($"      plane {speed,3:F0} m/s straight on, or turning at the drag's edge / halfway in: " + string.Join("  ", new[] { 0, 0.3, 0.6, 0.8, 0.95 }.Select(m =>
                    $"miss {m:F2}: " + string.Join("/", new[] { 0, reach, (reach + lift) / 2 }.Select(turn => Plane(height, m * reach, speed, turn).Lifted ? "lifted" : "past")))));

            var hover = Helicopter(height, 0.8, 0);
            check($"B260 {height:F0} m: a hovering helicopter at 0.8 of the drag is drawn in and lifted", hover.Lifted && hover.Fastest < 16, $"{hover.Moved:F0} m, up to {hover.Fastest:F0} m/s");
            check($"B260 {height:F0} m: from 0.9 every helicopter gets away; from close in the slowest doesn't",
                  new[] { 30.0, 40, 50 }.All(f => !Helicopter(height, 0.9, f).Lifted) && Helicopter(height, 0.55, 30).Lifted, "");
            check($"B261 {height:F0} m: a plane at 50 m/s that turns away at the drag's edge gets away, one flying at the funnel doesn't",
                  new[] { 0.0, 0.3, 0.6, 0.8 }.All(m => !Plane(height, m * reach, 50, reach).Lifted) && Plane(height, 0, 50, 0).Lifted, "");
            var over = Of(height, default, default);
            check($"B262 {height:F0} m: over the funnel nothing pulls", Flying.Pull(over, new V3(30, height + 1, 0), default).Length == 0
                && Flying.Drift(over, new V3(30, height + 1, 0)).Length == 0 && Flying.Drift(over, new V3(30, height - 1, 0)).Length > 0, "");
        }

        const int seeds = 300;
        var places = new[] { ("open", ClimbTests.Flat()), ("town", Town()) };
        foreach (double height in new[] { 78.0, 440.0 })
        {
            var shares = new Dictionary<(string, bool, Pilot), double>();
            foreach (var (place, world) in places)
                foreach (bool plane in new[] { true, false })
                    foreach (var pilot in new[] { Pilot.None, Pilot.Idle, Pilot.Trying })
                    {
                        if (!plane && pilot == Pilot.Trying) continue;
                        var all = Enumerable.Range(1, seeds).Select(i => One(world, plane, pilot, height, (uint)i)).ToList();
                        double wrecked = all.Count(r => r.End == End.Wrecked) / (double)seeds;
                        shares[(place, plane, pilot)] = wrecked;
                        var thrown = all.Where(r => r.ThrownAt >= 0).Select(r => r.ThrownAt).OrderBy(x => x).ToList();
                        Console.WriteLine($"      {height:F0} m {place} {(plane ? "plane" : "helicopter"),-10} {pilot,-6}: wrecked {wrecked:P0} (held {all.Count(r => r.WhileHeld) / (double)seeds:P0}), " +
                            $"thrown at {thrown[thrown.Count / 20]:F0}/{thrown[thrown.Count / 2]:F0}/{thrown[thrown.Count * 19 / 20]:F0} m after {all.Average(r => r.Held):F0} s, tumbling {all.Count(r => r.Tumbles) / (double)seeds:P0}");
                        check($"B263 {height:F0} m {place} {(plane ? "plane" : "helicopter")} {pilot}: all thrown, none through the ground",
                              !all.Any(r => r.Through) && all.All(r => r.ThrownAt >= 0 || r.WhileHeld), "");
                    }
            double low = height > 200 ? 0.25 : 0.12, high = height > 200 ? 0.6 : 0.38;
            foreach (bool plane in new[] { true, false })
                foreach (var place in new[] { "open", "town" })
                {
                    double parked = shares[(place, plane, Pilot.None)], idle = shares[(place, plane, Pilot.Idle)];
                    check($"B264 {height:F0} m {place} {(plane ? "plane" : "helicopter")}: some wrecked, most not", parked >= low && parked <= high, $"{parked:P0}");
                    check($"B264 {height:F0} m {place} {(plane ? "plane" : "helicopter")}: fewer when it is flown", (plane ? shares[(place, true, Pilot.Trying)] : idle) < parked, "");
                }
        }
        var high200 = Enumerable.Range(1, 100).Select(i => One(places[0].Item2, true, Pilot.None, 440, (uint)i, 200)).ToList();
        check("B263 one that came in at 200 m is thrown from higher than that, under the top", high200.All(r => r.ThrownAt >= 200 && r.ThrownAt < 440),
              $"{high200.Min(r => r.ThrownAt):F0} to {high200.Max(r => r.ThrownAt):F0} m");
    }
}
