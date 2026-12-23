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

    private enum Course { Straight, TurnsAway, Hovers }

    private struct Pass { internal bool Lifted, InBody; internal double Nearest, Fastest, Tilt, Off, Drop; internal int Blows; }

    // One springy angle, as the game steers them: a plane's spring 36 and damping 18, a helicopter's 225 and 22.5.
    private struct Swing
    {
        private double _speed;
        internal double At;
        internal void Step(bool plane, double push)
        {
            _speed += (push - (plane ? 36 : 225) * At - (plane ? 18 : 22.5) * _speed) * Dt;
            _speed = Math.Max(-7, Math.Min(7, _speed));
            At += _speed * Dt;
        }
    }

    // Flown in along z, its line `miss` from the axis, or put at (miss, at) with Hovers; TurnsAway: straight out from `turnAt`.
    // A plane keeps its speed along its nose; a helicopter's rotor pushes with `speed` m/s², drag 1 a second.
    private static Pass Flight(Twister t, bool plane, Course course, double height, double miss, double from, double speed, double turnAt, uint seed)
    {
        V3 p = new V3(miss, height, from), v = plane || course != Course.Straight ? default : new V3(0, 0, speed);
        double yaw = 0, keep = height;
        var knocks = new Flying.Knocks(seed);
        Swing roll = default, pitch = default, off = default;
        var pass = new Pass { Nearest = 1e9 };
        for (double now = 0; now < 40; now += Dt)
        {
            double d = Catch.Distance(t, p), share = (p.Y - t.Tip) / Math.Max(1, t.Top - t.Tip);
            pass.Nearest = Math.Min(pass.Nearest, d);
            if (d <= Flying.LiftRadius(t, p)) { pass.Lifted = true; break; }
            pass.InBody |= share >= 0 && share < 1 && d <= t.Width * t.Height * Catch.Funnel(share);
            if (course == Course.TurnsAway && d < turnAt)
            {
                var away = Catch.Outward(t, p);
                double want = Math.Atan2(away.X, away.Z) * 180 / Math.PI, left = want - yaw;
                while (left > 180) left -= 360;
                while (left < -180) left += 360;
                // The nose follows the view with half a second's lag, 90 degrees a second at most.
                yaw += Math.Max(-90, Math.Min(90, left * 2)) * Dt;
            }
            double blows = Flying.Blows(t, p);
            if (knocks.Step(now, blows, out var push, out var turn)) pass.Blows++;
            double twist = plane ? Flying.PlaneTwist : Flying.HeliTwist;
            pitch.Step(plane, turn.X * twist); off.Step(plane, turn.Y * twist); roll.Step(plane, turn.Z * twist);
            pass.Tilt = Math.Max(pass.Tilt, Math.Abs(roll.At) * 57.3);
            pass.Off = Math.Max(pass.Off, Math.Abs(off.At) * 57.3);
            var nose = Way(yaw + off.At * 57.3);
            if (plane)
            {
                v = nose * (speed * Math.Cos(pitch.At)) + new V3(0, -Math.Sin(pitch.At) * speed, 0) + Flying.Drift(t, p) + push * Flying.PlaneBlow;
                // The pilot steers back to the height.
                v.Y += Math.Max(-8, Math.Min(8, keep - p.Y));
            }
            else
            {
                double thrust = course == Course.Hovers ? 0 : speed, rising = Flying.Rising(t, p), up = push.Y * Flying.HeliBlow;
                var a = Flying.Pull(t, p, v) + push.Flat * Flying.HeliBlow + nose * thrust - v;
                if (rising > 1.5 || Math.Abs(up) > 6) { a.Y = up + (rising > 1.5 ? Math.Max(-15, Math.Min(25, 3 * (rising - v.Y))) : 0) - v.Y; keep = p.Y; }
                else a.Y = 50 * (keep - p.Y) - v.Y;
                v += a * Dt;
            }
            p += v * Dt;
            pass.Drop = Math.Max(pass.Drop, height - p.Y);
            pass.Fastest = Math.Max(pass.Fastest, v.Length);
            if (d > Flying.Reach(t, p) + 60 && (now > 1 && course != Course.Straight ? Dot(v, Catch.Outward(t, p)) > 0 : p.Z > 0)) break;
        }
        return pass;
    }

    private static double Share(int of, Func<uint, bool> what) => Enumerable.Range(1, of).Count(i => what((uint)i)) / (double)of;

    // Straight through the visible funnel at every speed, height and offset from its axis: nobody comes out on the other side.
    private static void Crossings(Action<string, bool, string> check, string name, Twister t)
    {
        int all = 0, taken = 0, through = 0;
        foreach (bool plane in new[] { true, false })
            foreach (double speed in plane ? new[] { 22.0, 50, 80, 120, 200 } : new[] { 10.0, 30, 50, 80 })
                for (double share = 0.04; share < 1; share += 0.08)
                    foreach (double aside in new[] { 0, 0.3, 0.6, 0.9, 0.98 })
                    {
                        double h = t.Tip + share * (t.Top - t.Tip), body = t.Width * t.Height * Catch.Funnel(share);
                        // Held to its line: the wind only helps the tornado.
                        bool lifted = false, inside = false;
                        for (double z = -400; z < 400 && !lifted; z += speed * Dt)
                        {
                            var p = new V3(aside * body, h, z);
                            lifted = Catch.Distance(t, p) <= Flying.LiftRadius(t, p);
                            inside |= !lifted && Catch.Distance(t, p) <= body;
                        }
                        all++;
                        if (lifted) taken++;
                        if (inside) through++;
                    }
        check($"B262 {name}: nobody flies through the funnel's body, whatever the speed, height and offset", taken == all && through == 0, $"{all - taken} of {all} crossings unharmed");
    }

    // ------------------------------------------------------------------ lifted, thrown and down

    private struct Trip { internal End End; internal double ThrownAt, Held; internal bool Tumbles, WhileHeld, Through, Burst; internal int Hits; internal double Fastest, Turned, Flung; }

    private static Trip One(ClimbTests.World world, bool plane, Pilot pilot, double height, uint seed, double startUp = 0)
    {
        var luck = new Rng(seed);
        bool super = height > 200;
        double angle = luck.Range(0, 360), miss = luck.Range(-0.15, 0.15) * height;
        V3 dir = Way(angle), side = new V3(-dir.Z, 0, dir.X), p = new V3(luck.Range(-12, 12), Half + 0.1 + startUp, luck.Range(-12, 12)), v = default;
        var t = Of(height, default, dir * luck.Range(super ? 5 : 3, super ? 9 : 6));
        var foot = p + side * miss - dir * Catch.PullRadius(CatchKind.Occupied, t);
        foot.Y = 0;
        double liftedAt = -1, cameIn = 0, thrownAt = -1, touched = -1, still = 0;
        double nose = luck.Range(-1, 1), tilt = luck.Range(0, Math.PI), turning = 0, speed = 0, pitch = 0;
        V3 heading = dir;
        var way = new Climb();
        var ride = new Flying.Ride(super, seed * 7919);
        V3 spin = default;
        var fall = default(Flying.Descent);
        bool control = false, flies = false, wreck = false;
        var trip = new Trip { ThrownAt = -1 };
        for (double now = 0; now < 200; now += Dt)
        {
            foot += t.Velocity * Dt;
            t.Foot = foot;
            var a = new V3(0, -G, 0);
            if (thrownAt < 0)
            {
                if (liftedAt < 0 && Catch.Distance(t, p) <= Flying.LiftRadius(t, p)) { liftedAt = now; cameIn = p.Y; }
                var hit = default(V3);
                double held = now - liftedAt;
                a += liftedAt < 0 ? startUp > 0 ? new V3(0, G, 0) : Catch.Outer(CatchKind.Occupied, t, p, v, G)
                                  : ride.Step(t, p, v, cameIn, held, Half + 1, G, way, now, world.Feel, out spin, out hit);
                if (liftedAt >= 0)
                {
                    v += hit;
                    trip.Turned += spin.Length * Dt * 57.3;
                    trip.Fastest = Math.Max(trip.Fastest, v.Length);
                    if (held >= ride.BurstsAt) { trip.End = End.Wrecked; trip.Burst = trip.WhileHeld = true; break; }
                }
                if (liftedAt >= 0 && ride.Over(t, p, cameIn, held))
                {
                    thrownAt = now;
                    trip.ThrownAt = p.Y;
                    trip.Held = held;
                    trip.Hits = ride.Hits;
                    fall = Flying.Draw(plane, super, luck);
                    trip.Tumbles = fall.Tumbles;
                    v += Flying.Thrown(fall, v, Flying.Fling(t, Catch.Outward(t, p)));
                    trip.Flung = v.Flat.Length;
                }
            }
            else
            {
                double since = now - thrownAt;
                bool gave = false;
                if (fall.BurstsAfter > 0 && since >= fall.BurstsAfter) { trip.End = End.Wrecked; trip.Burst = true; break; }
                if (!control && pilot != Pilot.None && since >= fall.ControlAfter)
                {
                    control = gave = true;
                    heading = v.Flat * (1 / Math.Max(0.1, v.Flat.Length));
                    // The game takes the plane's speed from its body, along its nose: that points anywhere on one that tumbles.
                    speed = fall.Tumbles ? nose * v.Length : v.Flat.Length;
                }
                // The game holds its height from here: counted as saved.
                if (control && !plane && since > 1.4) { trip.End = End.Flying; break; }
                // Levelling: a pendulum with the shipped spring and damping.
                turning += (-7 * Math.Sin(tilt) - 3.5 * turning) * Dt;
                if (!fall.Tumbles) tilt += turning * Dt;
                // As the mod does it: once it flies the air's hold is gone for good, also if it slows down again.
                double lean = pitch * Math.PI / 180;
                flies |= control && (!plane || (gave ? speed : Dot(v, heading * Math.Cos(lean) + new V3(0, Math.Sin(lean), 0))) > 21);
                if (!flies) a += Flying.Air(fall, v, Math.Cos(tilt), G, since);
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
                    // Whoever does nothing is followed to the ground: gliding on without power is no landing.
                    if (pilot == Pilot.Trying && p.Y > 60 && speed > 30 && since > 1.4) { trip.End = End.Flying; break; }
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

    // Room for a tornado that travels a minute and a throw at its end.
    private static ClimbTests.World Wide()
    {
        var w = new ClimbTests.World();
        for (int x = -10; x < 10; x++)
            for (int z = -10; z < 10; z++)
            {
                V3 a = new V3(x * 100, 0, z * 100), b = new V3(x * 100 + 100, 0, z * 100), c = new V3(x * 100, 0, z * 100 + 100);
                w.Add(a, b, c);
                w.Add(b, c, new V3(x * 100 + 100, 0, z * 100 + 100));
            }
        return w;
    }

    private static ClimbTests.World Town()
    {
        var w = Wide();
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
        foreach (double height in new[] { 78.0, 130, 440 })
        {
            var t = Of(height, default, default);
            double reach = Catch.PullRadius(CatchKind.Occupied, t), lift = Catch.LiftRadius(CatchKind.Occupied, t);
            const double up = 45;
            const int n = 40;
            Console.WriteLine($"      {height:F0} m: drag {reach:F0} m, lift {lift:F0} m");
            var rotors = new[] { ("rescue", 30.0), ("standard", 40), ("big", 50) };
            foreach (var (name, thrust) in rotors)
                Console.WriteLine($"      helicopter {name,-9} straight away, gets off from: " + string.Join("  ", new[] { 0.95, 0.9, 0.8, 0.7, 0.6, 0.5 }.Select(s =>
                    $"{s:F2}: {Share(n, i => !Flight(t, false, Course.TurnsAway, up, 0.001, -s * reach, thrust, 1e9, i).Lifted):P0}")));
            foreach (double speed in new[] { 30.0, 50, 100 })
                Console.WriteLine($"      plane {speed,3:F0} m/s, lifted straight on / turning at the edge / half way in: " + string.Join("  ", new[] { 0, 0.3, 0.6, 0.8, 0.95 }.Select(m =>
                    $"miss {m:F2}: {Share(n, i => Flight(t, true, Course.Straight, up, m * reach, -reach - 100, speed, 0, i).Lifted):P0}/" +
                    $"{Share(n, i => Flight(t, true, Course.TurnsAway, up, m * reach, -reach - 100, speed, reach, i).Lifted):P0}/" +
                    $"{Share(n, i => Flight(t, true, Course.TurnsAway, up, m * reach, -reach - 100, speed, (reach + lift) / 2, i).Lifted):P0}")));
            foreach (double at in new[] { 0.95, 0.75, 0.6, 0.5 })
            {
                var past = Enumerable.Range(1, n).Select(i => Flight(t, true, Course.Straight, up, at * reach, -reach - 60, 50, 0, (uint)i)).ToList();
                Console.WriteLine($"      a plane passing at {at:F2} of the drag: {past.Average(x => x.Blows):F1} blows, rolled {past.Average(x => x.Tilt):F0} (most {past.Max(x => x.Tilt):F0}), nose off {past.Average(x => x.Off):F0} (most {past.Max(x => x.Off):F0}) degrees, dropped {past.Max(x => x.Drop):F0} m at most");
            }

            var hover = Flight(t, false, Course.Hovers, up, 0.8 * reach, 0, 0, 0, 1);
            check($"B260 {height:F0} m: a hovering helicopter at 0.8 of the drag is drawn in and lifted", hover.Lifted, $"up to {hover.Fastest:F0} m/s");
            check($"B260 {height:F0} m: from 0.9 every helicopter gets away; from half way in the slowest doesn't",
                  rotors.All(r => Share(n, i => !Flight(t, false, Course.TurnsAway, up, 0.001, -0.9 * reach, r.Item2, 1e9, i).Lifted) >= 0.95)
                  && Share(n, i => Flight(t, false, Course.TurnsAway, up, 0.001, -0.5 * reach, 30, 1e9, i).Lifted) >= 0.9, "");
            check($"B261 {height:F0} m: a plane at 50 m/s that turns away at the drag's edge gets away, one flying at the funnel doesn't",
                  new[] { 0.0, 0.3, 0.6, 0.8 }.All(m => Share(n, i => !Flight(t, true, Course.TurnsAway, up, m * reach, -reach - 100, 50, reach, i).Lifted) >= 0.9)
                  && Share(n, i => Flight(t, true, Course.Straight, up, 0, -reach - 100, 50, 0, i).Lifted) == 1, "");
            Crossings(check, $"{height:F0} m", t);
            double Rolled(double m) => Enumerable.Range(1, n).Average(i => Flight(t, true, Course.Straight, up, m * reach, -reach - 60, 50, 0, (uint)i).Tilt);
            check($"B261 {height:F0} m: the blows grow toward the middle", Rolled(0.6) > 2 * Rolled(0.95) && Rolled(0.6) > 20, $"rolled {Rolled(0.95):F0} at 0.95, {Rolled(0.6):F0} degrees at 0.6");
            var over = new V3(30, height + 1, 0);
            check($"B262 {height:F0} m: over the funnel nothing pulls", Flying.Pull(t, over, default).Length == 0
                && Flying.Drift(t, over).Length == 0 && Flying.Blows(t, over) == 0 && Flying.Drift(t, new V3(30, height - 1, 0)).Length > 0, "");
            Tuning.Aircraft = 0;
            try { check($"B262 {height:F0} m: aircraft 0 leaves them alone", Flying.Pull(t, new V3(reach / 2, 20, 0), default).Length + Flying.Drift(t, new V3(reach / 2, 20, 0)).Length + Flying.Blows(t, new V3(reach / 2, 20, 0)) == 0, ""); }
            finally { Tuning.Aircraft = 1; }
        }
        check("B340 the fall is held back at 35 m/s, but not once a pilot flies it",
              Catch.Fall(-60, false) == -35 && Catch.Fall(-20, false) == -20 && Catch.Fall(9, false) == 9 && Catch.Fall(-60, true) == -60, "");
        Forming(check);
        Forced(check);
        Taller(check);
        Free(check);
        bool Island(double x, double z, out double h) { h = x < 0 ? 20 : -50; return true; }
        var landing = Flying.Landing(new V3(-5, 80, 0), default, new V3(30, 9, 0), G, Island);
        check("B271 thrown toward the sea with land beside it: turned to the land, as fast as before", landing.X < 0.001 && Math.Abs(landing.Flat.Length - 30) < 1e-6 && landing.Y == 9, $"{landing.X:F0}, {landing.Z:F0}");

        const int seeds = 300;
        var places = new[] { ("open", Wide()), ("town", Town()) };
        foreach (double height in new[] { 78.0, 130, 440 })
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
                            $"thrown at {thrown[thrown.Count / 20]:F0}/{thrown[thrown.Count / 2]:F0}/{thrown[thrown.Count * 19 / 20]:F0} m after {all.Average(r => r.Held):F0} s, tumbling {all.Count(r => r.Tumbles) / (double)seeds:P0}, burst {all.Count(r => r.Burst) / (double)seeds:P0}, " +
                            $"{all.Average(r => r.Hits):F0} hits, {all.Average(r => r.Fastest):F0} m/s, turned {all.Average(r => r.Turned):F0} degrees, flung at {all.Where(r => r.ThrownAt >= 0).Average(r => r.Flung):F0} m/s");
                        check($"B263 {height:F0} m {place} {(plane ? "plane" : "helicopter")} {pilot}: all thrown, none through the ground",
                              !all.Any(r => r.Through) && all.All(r => r.ThrownAt >= 0 || r.WhileHeld), "");
                    }
            // Between houses a small one drops them less far off, and more of them hit a wall.
            double low = height > 200 ? 0.38 : 0.2, high = height > 200 ? 0.56 : height < 100 ? 0.46 : 0.38;
            foreach (bool plane in new[] { true, false })
                foreach (var place in new[] { "open", "town" })
                {
                    double parked = shares[(place, plane, Pilot.None)], idle = shares[(place, plane, Pilot.Idle)];
                    check($"B264 {height:F0} m {place} {(plane ? "plane" : "helicopter")}: some wrecked, most not", parked >= low && parked <= high, $"{parked:P0}");
                    if (plane) check($"B264 {height:F0} m {place} plane: without a hand on the controls it mostly crashes", idle >= 0.6, $"{idle:P0}");
                    check($"B264 {height:F0} m {place} {(plane ? "plane" : "helicopter")}: fewer when it is flown", (plane ? shares[(place, true, Pilot.Trying)] : idle) < parked, "");
                }
        }
        var high200 = Enumerable.Range(1, 100).Select(i => One(places[0].Item2, true, Pilot.None, 440, (uint)i, 200)).ToList();
        high200.RemoveAll(r => r.ThrownAt < 0);
        check("B263 one that came in at 200 m is thrown from about there, under the top", high200.Count > 70 && high200.All(r => r.ThrownAt >= 170 && r.ThrownAt < 440),
              $"{high200.Min(r => r.ThrownAt):F0} to {high200.Max(r => r.ThrownAt):F0} m");
    }

    // A helicopter whose pilot does nothing, in the way of a tornado: taken, flung out, hovering where that leaves it.
    private static void Free(Action<string, bool, string> check)
    {
        foreach (double height in new[] { 80.0, 130, 180, 440 })
        {
            var times = new List<int>();
            int kept = 0;
            double longest = 0;
            for (uint seed = 1; seed <= 100; seed++)
            {
                var luck = new Rng(seed);
                bool super = height > 200;
                double reach = Catch.PullRadius(CatchKind.Occupied, Of(height, default, default)), held = -1, rest = -1, thrownAt = -99, cameIn = 0;
                V3 p = default, v = default;
                p.Y = 30;
                int throws = 0;
                Flying.Ride ride = null;
                var way = new V3(0, 0, luck.Range(super ? 6.5 : 3.5, super ? 7.8 : 5));
                for (double now = 0; now < 300; now += Dt)
                {
                    var t = Of(height, new V3(0.1 * height, 0, -reach) + way * now, way);
                    if (held >= 0)
                    {
                        held += Dt;
                        v += (ride.Step(t, p, v, cameIn, held, 3, G, null, now, null, out _, out var hit) + new V3(0, -G, 0)) * Dt + hit;
                        if (ride.Over(t, p, cameIn, held))
                        {
                            longest = Math.Max(longest, held);
                            v += Flying.Fling(t, Catch.Outward(t, p));
                            held = -1;
                            rest = now + Flying.Rest(++throws);
                            thrownAt = now;
                        }
                    }
                    else
                    {
                        bool flies = now - thrownAt > 2, lifts = Catch.Distance(t, p) <= (now >= rest ? Flying.LiftRadius(t, p) : Flying.BodyRadius(t, p))
                                                                && now - thrownAt >= Flying.BodyRest(throws);
                        if (lifts) { held = 0; cameIn = p.Y; ride = new Flying.Ride(super, seed * 31 + (uint)throws); }
                        // Hovering: it keeps its height, and the wind draws it.
                        v += ((now >= rest ? Flying.Pull(t, p, v) : default) - v.Flat * (flies ? 1 : 0.6)) * Dt;
                        v.Y = flies ? 0 : Math.Max(-11, v.Y - G * Dt);
                    }
                    p += v * Dt;
                    p.Y = Math.Max(2, p.Y);
                }
                times.Add(throws);
                if (held >= 0) kept++;
            }
            check($"B271 {height:F0} m: a helicopter whose pilot does nothing is let go in the end", kept == 0 && times.Max() <= 8 && longest <= 15.1,
                  $"thrown {times.Average():F1} times in 5 minutes, {times.Max()} at most; longest ride {longest:F0} s");
        }
    }

    private static TornadoPlan Seeded(uint seed, TornadoKind kind) => TornadoPlan.Summon(seed, kind, new Point2(0, 0), 0, null, null, kind == TornadoKind.Super ? 440 : 130);

    // While it forms and while it dies: whatever hangs from the cloud takes whoever flies into it.
    private static void Forming(Action<string, bool, string> check)
    {
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            var plan = Seeded(1, kind);
            foreach (double x in new[] { 0.48, 0.7, 0.85, 1.0 })
            {
                var s = LifeCurve.At(plan, -plan.Buildup * (1 - x));
                Crossings(check, $"{kind} {x:P0} formed", LifeCurve.AirForces(s, default, default, kind == TornadoKind.Super));
            }
            double gone = plan.Life - plan.Dissipation;
            foreach (double z in new[] { 0.3, 0.55, 0.7 })
                Crossings(check, $"{kind} {z:P0} dead", LifeCurve.AirForces(LifeCurve.At(plan, gone + z * plan.Dissipation), default, default, kind == TornadoKind.Super));
            var t = LifeCurve.AirForces(LifeCurve.At(plan, -0.3 * plan.Buildup), default, default, kind == TornadoKind.Super);
            var under = new V3(5, t.Tip - 15, 0);
            check($"B270 {kind}: under the tip it is blown about and drawn up, not taken", Flying.LiftRadius(t, under) == 0 && Flying.Rising(t, under) > 3 && Flying.Blows(t, under) > 0.3,
                  $"up at {Flying.Rising(t, under):F1} m/s, tip at {t.Tip:F0} m");
        }
    }

    // How tall it stands is for the eye: what it does to a craft at some height and distance is as if it were no taller than its size (B351).
    private static void Taller(Action<string, bool, string> check)
    {
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            bool super = kind == TornadoKind.Super;
            var plan = Seeded(1, kind);
            double gone = plan.Life - plan.Dissipation;
            int all = 0, same = 0;
            string first = "";
            foreach (double age in new[] { -0.35, -0.2, -0.12, -0.06, 0 }.Select(x => x * plan.Buildup).Concat(new[] { 1.2 * plan.Growth, gone + 0.4 * plan.Dissipation }))
                foreach (double raise in new[] { 0, 0.3, 0.6 })
                {
                    var s = LifeCurve.At(plan, age);
                    s.Tall *= 1 + raise;
                    var tall = LifeCurve.AirForces(s, default, default, super);
                    s.Tall = s.Height;
                    var low = LifeCurve.AirForces(s, default, default, super);
                    foreach (double up in new[] { 15.0, 30, 45, 63 })
                        for (double d = 2; d < 170; d += 4)
                        {
                            var at = new V3(d, up, 0);
                            all++;
                            // The funnel itself is slimmer at one height when it is taller: a few metres at most.
                            bool takes = d <= Flying.LiftRadius(tall, at), took = d <= Flying.LiftRadius(low, at) - 7;
                            if ((!took || takes) && Math.Abs(Flying.Blows(tall, at) - Flying.Blows(low, at)) < 0.2 && (Flying.Drift(tall, at) - Flying.Drift(low, at)).Length < 10) same++;
                            else if (first == "") first = $"first at {age:F0} s, {d:F0} m off, {up:F0} m up";
                        }
                }
            check($"B351 {kind}: standing taller changes nothing for craft up to 63 m", same == all, $"{all - same} of {all} places differ {first}");
        }
    }

    // The force's own curve, apart from the look (B270).
    private static void Forced(Action<string, bool, string> check)
    {
        foreach (var kind in new[] { TornadoKind.Normal, TornadoKind.Super })
        {
            double worst = 0;
            bool early = false, blind = false, strong = true, full = true, thin = true, look = true;
            for (uint seed = 1; seed <= 60; seed++)
            {
                var plan = Seeded(seed, kind);
                LifeState last = LifeCurve.At(plan, -plan.Buildup);
                for (double age = -plan.Buildup; age <= plan.Life + 1; age += 1 / 30.0)
                {
                    var s = LifeCurve.At(plan, age);
                    var t = LifeCurve.Forces(s, default, default, plan.Kind == TornadoKind.Super);
                    worst = new[] { s.Force - last.Force, s.Air - last.Air, s.Lifts - last.Lifts > 0 ? s.Lifts - last.Lifts : 0, s.Reach - last.Reach }.Aggregate(worst, (w, x) => Math.Max(w, Math.Abs(x)));
                    if (age < 0)
                    {
                        double lift = Catch.LiftRadius(CatchKind.Player, t);
                        early |= lift > 0 && (age < -0.1 * plan.Buildup || !s.FunnelVisible || s.Length < 0.6);
                        early |= s.Force > 0 && age < -0.5 * plan.Buildup;
                        blind |= s.Air > 0.45 && s.Cloud < 0.5;
                    }
                    last = s;
                }
                var down = LifeCurve.At(plan, 0);
                strong &= down.Force >= 0.5 && down.Air == 1;
                full &= LifeCurve.At(plan, 12.1).Force == 1;
                double share = down.Width / plan.Spec.FullWidth, rope = Catch.LiftRadius(CatchKind.Prop, LifeCurve.Forces(down, default, default, plan.Kind == TornadoKind.Super));
                thin &= rope < 1.01 * share * (plan.Kind == TornadoKind.Super ? 0.30 : 0.5) * down.Height;
                look &= Math.Abs(down.Power - 0.15) < 1e-9;
            }
            check($"B270 {kind}: no jump in the force", worst <= 0.05, $"{worst * 100:F1} % between frames at most");
            check($"B270 {kind}: nothing on the ground is moved before half of the buildup, or lifted before the funnel is most of the way down", !early && !blind, "");
            check($"B270 {kind}: at touchdown over half the force, all of it 12 s later", strong && full, "");
            check($"B270 {kind}: a thin rope lifts only as far as it is wide; its look is as before", thin && look, "");
            var one = Seeded(1, kind);
            Console.WriteLine($"      {kind}, force on the ground / on aircraft / reach: " + string.Join("  ", new[] { 0.25, 0.5, 0.75, 1 }.Select(x =>
                { var s = LifeCurve.At(one, -one.Buildup * (1 - x)); return $"{x:P0}: {s.Force:F2}/{s.Air:F2}/{s.Reach:F2}"; })));
        }
    }
}
