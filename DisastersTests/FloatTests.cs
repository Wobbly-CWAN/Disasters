using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Disasters;
using Disasters.Water;
using Disasters.Weather;

using V3 = Disasters.V3;

namespace DisastersTests;

/// <summary>What floats in a flood, without the game: lift and ride (B482), the lean (B483), the current (B484), the tiers
/// (B485), a tired swimmer who takes hold (B489), the stuck rule (B567), the forces' sum (B569), gravity (B570), the lift-off
/// depth (B572), a car with a low centre of mass (B573), no bounce (B574), the debris' place (B575), a kept lean (B576), room
/// for a car that goes back (B585), the order of that (B586), toppled cars stay so (B587), their own weight back (B588).</summary>
internal static class FloatTests
{
    /// <summary>The game's gravity, not the earth's.</summary>
    private const double G = 19.62, Dt = 1.0 / 60;
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Rides();
        Gravity();
        Leans();
        Flows();
        Tiering();
        Grabs();
        Stuck();
        Sums();
        Held();
        Sources();
        LiftOff();
        LowCentre();
        NoBounce();
        Kept();
        Lot();
        LostCars();
        Order();
        SunkCars();
        StaysOver();
        OwnWeight();
        OnTheBed();
    }

    // Heavy things on a floor with friction 0.6 under a tsunami's street current.
    private static void OnTheBed()
    {
        var seen = new List<string>();
        var peak = new List<double>();
        bool odd = false;
        double highest = 0;
        foreach (double mass in new[] { 200.0, 500, 1000, 3000 })
        {
            double side = Math.Pow(mass / 500, 1.0 / 3);
            var box = new Box(side, side, side, mass, FloatRules.BedLift * mass, 0);
            box.F.Bed = true;
            box.At = new V3(0, side / 4, 0);
            double most = 0;
            for (double t = 0; t < 40; t += Dt)
            {
                var sea = new ModSea.Meeting { Surface = 5, Flow = new Disasters.Weather.V3(14 * Surge.Fades(t), 0, 0) };
                box.Move(sea, G, t, default, default);
                most = Math.Max(most, box.Speed.X);
                double low = double.MaxValue;
                for (int i = 0; i < 8; i++)
                    low = Math.Min(low, box.World(box.F.Middle + new V3((i & 1) == 0 ? -side / 2 : side / 2, (i & 2) == 0 ? -side / 2 : side / 2,
                                                                      (i & 4) == 0 ? -side / 2 : side / 2)).Y);
                highest = Math.Max(highest, low);
                odd |= double.IsNaN(box.At.Length + box.Speed.Length + box.Spin.Length);
            }
            peak.Add(most);
            seen.Add($"{mass} kg {Say(most)} m/s, {box.At.X:F0} m");
        }
        _check("B953 heavy things slide off with the current, the lighter the faster, and stay on the bed",
               !odd && peak[0] > peak[1] && peak[1] > peak[2] && peak[2] > peak[3] && peak[1] >= 6 && peak[1] <= 11 && highest <= 0.5,
               $"{string.Join(", ", seen)}; {Say(highest)} m off the bottom at most{(odd ? ", NaN" : "")}");

        bool right = true;
        for (int tier = 0; tier < 4; tier++)
            right &= Tiers.BedCap(tier, false) == 0 && Tiers.CarCap(tier, false) == Tiers.Cars[tier]
                     && Tiers.BedCap(tier, true) == Tiers.Bed[tier] && Tiers.CarCap(tier, true) == Tiers.SweptCars[tier];
        _check("B954 heavy things and more cars only while the water sweeps", right, right ? "as set" : "wrong numbers");
    }

    private static double Carries(double high) => FloatRules.CarLift(high);
    private static double CarriesManned(double high) => FloatRules.CarLift(high) * FloatRules.ManLift;

    private static string Say(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ a rigid box in water

    private sealed class Box
    {
        internal Floating F;
        internal V3 At, Speed, Spin;
        internal Q Turn = Q.Identity;
        internal V3 Size, Inertia;
        internal double Share;
        /// <summary>Wheels: how far under its box it touches the ground.</summary>
        internal double Foot;
        /// <summary>Where the top corners touch, as a share of the width from the middle: a cab is narrower than its car.</summary>
        internal double Cab = 0.5;

        // The body's place is its centre of mass, a quarter of its height under the middle.
        internal Box(double x, double y, double z, double mass, double capacity, double righting)
        {
            Size = new V3(x, y, z);
            F = new Floating
            {
                Middle = new V3(0, 0.25 * y, 0), Half = new V3(x / 2, y / 2, z / 2), Up = new V3(0, 1, 0), Mass = mass,
                Capacity = capacity, Righting = righting, High = y,
            };
            Inertia = new V3(mass / 12 * (y * y + z * z), mass / 12 * (x * x + z * z), mass / 12 * (x * x + y * y));
            At = new V3(0, 0.25 * y, 0);
        }

        internal V3 Up => Turn.Rotate(new V3(0, 1, 0));
        internal double Tilt => Math.Acos(Math.Max(-1, Math.Min(1, Up.Y))) * 180 / Math.PI;
        internal V3 Middle => At + Turn.Rotate(F.Middle);
        internal V3 World(V3 local) => At + Turn.Rotate(local);

        /// <summary>One step: the water's push, its weight, a ground at 0 and whatever else presses on it.</summary>
        internal void Move(in ModSea.Meeting sea, double gravity, double t, V3 more, V3 moreTurn, double liftBy = G)
        {
            var push = FloatRules.Step(F, At, Turn, Speed, Spin, sea, default, liftBy, t);
            Share = push.Share;
            var force = push.Force + more + new V3(0, -F.Mass * gravity, 0);
            var torque = push.Torque + moreTurn;
            for (int i = 0; i < 8; i++)
            {
                double side = (i & 2) == 0 ? 0.5 : Cab;
                var local = F.Middle + new V3((i & 1) == 0 ? -Size.X * side : Size.X * side, (i & 2) == 0 ? -Size.Y / 2 - Foot : Size.Y / 2,
                                              (i & 4) == 0 ? -Size.Z / 2 : Size.Z / 2);
                var arm = Turn.Rotate(local);
                double y = At.Y + arm.Y;
                if (y >= 0) continue;
                var v = Speed + FloatRules.Cross(Spin, arm);
                double press = Math.Max(0, -y * 60 * F.Mass - v.Y * 4 * F.Mass);
                var slide = new V3(v.X, 0, v.Z);
                var hit = slide * (-press * 0.6 / (slide.Length + 0.05)) + new V3(0, press, 0);
                force = force + hit;
                torque = torque + FloatRules.Cross(arm, hit);
            }
            Speed = Speed + force * (Dt / F.Mass);
            At = At + Speed * Dt;
            var back = new Q(-Turn.X, -Turn.Y, -Turn.Z, Turn.W);
            var w = back.Rotate(Spin);
            var m = back.Rotate(torque);
            var gyro = FloatRules.Cross(w, new V3(Inertia.X * w.X, Inertia.Y * w.Y, Inertia.Z * w.Z));
            w = w + new V3((m.X - gyro.X) / Inertia.X, (m.Y - gyro.Y) / Inertia.Y, (m.Z - gyro.Z) / Inertia.Z) * Dt;
            Spin = Turn.Rotate(w);
            var s = Spin * (Dt / 2);
            var q = Turn;
            q = new Q(q.X + s.X * q.W + s.Y * q.Z - s.Z * q.Y, q.Y + s.Y * q.W + s.Z * q.X - s.X * q.Z,
                      q.Z + s.Z * q.W + s.X * q.Y - s.Y * q.X, q.W - s.X * q.X - s.Y * q.Y - s.Z * q.Z);
            double n = Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
            Turn = new Q(q.X / n, q.Y / n, q.Z / n, q.W / n);
        }
    }

    private static ModSea.Meeting Still(double level) => new ModSea.Meeting { Surface = level };

    private static Box Rest(Box box, double level = 6, double seconds = 40, double gravity = G, double liftBy = G)
    {
        box.At = new V3(0, level - box.Size.Y / 2, 0);
        for (double t = 0; t < seconds; t += Dt) box.Move(Still(level), gravity, t, default, default, liftBy);
        return box;
    }

    private static DebrisKind Kind(string name) => DebrisKind.All.Single(k => k.Name == name);

    private static Box Debris(string name, double x, double y, double z)
    {
        var kind = Kind(name);
        var box = new Box(x, y, z, kind.Mass, kind.Mass + kind.Extra, 0);
        if (kind.Rights) box.F.Righting = FloatRules.RightingPerMetre * FloatRules.ShorterSide(box.F.Half, box.F.Up);
        return box;
    }

    private static Box Car(double capacity) => new Box(1.9, 1.4, 4, 1000, 1000 * capacity, 0);

    // ------------------------------------------------------------------ B482

    private static void Rides()
    {
        var wrong = new List<string>();
        var seen = new List<string>();
        void Want(string what, Box box, double share)
        {
            Rest(box);
            seen.Add($"{what} {Say(box.Share)}");
            if (Math.Abs(box.Share - share) > 0.03) wrong.Add($"{what} {Say(box.Share)} for {Say(share)}");
        }
        Want("crate", Debris("crate", 0.9, 0.9, 0.9), 0.29);
        Want("couch", Debris("couch", 3.7, 1.4, 1.6), 0.25);
        Want("fridge", Debris("fridge", 1.1, 1.9, 1.0), 0.83);
        Want("car", Car(Carries(1.4)), 0.34);
        Want("manned car", Car(CarriesManned(1.4)), 0.25);

        // A 24 kg person half a metre off the couch's middle.
        var couch = Rest(Debris("couch", 3.7, 1.4, 1.6));
        const double person = 24;
        for (double t = 0; t < 30; t += Dt)
        {
            var at = couch.World(couch.F.Middle + new V3(0.5, couch.Size.Y / 2, 0));
            var weight = new V3(0, -person * G, 0);
            couch.Move(Still(6), G, t, weight, FloatRules.Cross(at - couch.At, weight));
        }
        double top = couch.World(couch.F.Middle + new V3(0, couch.Size.Y / 2, 0)).Y;
        if (couch.Tilt >= 20 || top <= 6 || couch.Share > 0.4) wrong.Add($"person: tilt {couch.Tilt:F1}, top {Say(top - 6)} over, {Say(couch.Share)} under");
        seen.Add($"with a person {Say(couch.Share)} under, tilt {couch.Tilt:F1}, top {Say(top - 6)} m out");

        // World things ride by their mass, and those too heavy or with a heavy thing's name sink.
        if (FloatRules.Ride(40) != 0.45 || Math.Abs(FloatRules.Ride(150) - 0.8) > 1e-9 || FloatRules.Capacity(20) < 50
            || Math.Abs(FloatRules.Capacity(10) - 10 / 0.45) > 1e-9) wrong.Add("ride by mass");
        if (!FloatRules.Sinks("Anvil_01", 10) || !FloatRules.Sinks("crate", 151) || FloatRules.Sinks("crate", 20)) wrong.Add("sinkers");
        _check("B482 at gravity 19.62: how much of each lies under, and a person on the couch", wrong.Count == 0,
               string.Join(", ", wrong.Count == 0 ? seen : wrong));
    }

    // B570: the spike's lift was written with 9.81 while the game has 19.62, so everything had half the lift.
    private static void Gravity()
    {
        var car = Rest(Car(1.3), liftBy: 9.81);
        var fridge = Rest(Debris("fridge", 1.1, 1.9, 1.0), liftBy: 9.81);
        bool sink = car.Share > 0.97 && fridge.Share > 0.97;
        var written = new List<string>();
        foreach (var file in new[] { "FloatRules", "Floaters", "Debris" })
        {
            var source = Source($"rule.outside.Water.{file}.cs");
            if (source != null && Regex.IsMatch(source, @"9\.81|19\.62")) written.Add(file);
        }
        _check("B570 lift by the earth's gravity sinks a car and a fridge, and no gravity is written in the floating's sources",
               sink && written.Count == 0 && Source("rule.outside.Water.FloatRules.cs") != null,
               $"car {Say(car.Share)}, fridge {Say(fridge.Share)} under; {string.Join(" ", written)}");
    }

    internal static string Source(string name)
    {
        var assembly = typeof(FloatTests).Assembly;
        var resource = assembly.GetManifestResourceNames().SingleOrDefault(n => n.Replace('/', '.').Replace('\\', '.') == name);
        if (resource == null) return null;
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource));
        return reader.ReadToEnd();
    }

    // ------------------------------------------------------------------ B483

    private static void Leans()
    {
        var wrong = new List<string>();
        var seen = new List<string>();
        foreach (var size in new[] { new V3(1.9, 1.4, 4), new V3(2.4, 2.6, 6) })
            foreach (double depth in new[] { 2.0, 4.0 })
            {
                var all = Flooded(() => new Box(size.X, size.Y, size.Z, 1000, 1000 * Carries(size.Y), 0), size.Y / 4, depth);
                int over = all.Count(c => c.Most > 60), chosen = all.Count(c => c.Chosen), unchosen = all.Count(c => !c.Chosen && c.End > 30);
                double fastest = all.Max(c => c.Fastest);
                seen.Add($"{size.Y} m in {depth} m: {over} over ({chosen} chosen), {fastest:F1} m/s");
                if (over < 12 || over > 20) wrong.Add($"{size.Y} m in {depth} m: {over} of {all.Count} over");
                if (unchosen > 0) wrong.Add($"{size.Y} m in {depth} m: {unchosen} unchosen over 30 degrees");
                if (fastest > 4) wrong.Add($"{size.Y} m in {depth} m: {fastest:F1} m/s");
            }
        _check("B483 of 40 cars 30 to 50 % go over 60 degrees afloat, no unchosen one over 30, none faster than 4 m/s", wrong.Count == 0,
               string.Join("; ", wrong.Count == 0 ? seen : wrong));
    }

    // 40 cars through one flood: up in 60 s, 150 s at its height, down in 80. Tilts in degrees; Most is while afloat.
    private static List<(bool Chosen, double Most, double End, double Fastest)> Flooded(Func<Box> make, double start, double depth,
                                                                                        bool weigh = false)
    {
        const int cars = 40;
        const double rise = 60, hold = 150, fall = 80;
        var random = new Rng(2);
        var all = new List<(bool, double, double, double)>();
        for (int n = 0; n < cars; n++)
        {
            var car = make();
            car.At = new V3(0, start + car.Foot, 0);
            FloatRules.DrawLean(ref car.F, 7, n * 37 + 1000, 1);
            bool picked = Math.Abs(car.F.Lean) > Math.PI / 4, weighed = false;
            double phase = random.Range(0, 6.28), yaw = random.Range(0, 6.28), k = 2 * Math.PI / 14, most = 0, fastest = 0;
            for (double t = 0; t < rise + hold + fall + 15; t += Dt)
            {
                double level = t < rise + hold ? depth * Math.Min(1, t / rise) : Math.Max(0, depth * (1 - (t - rise - hold) / fall));
                double amp = 0.2 * Math.Min(1, level / 2);
                var mid = car.Middle;
                double wave = k * (mid.X * Math.Cos(yaw) + mid.Z * Math.Sin(yaw)) - 2.9 * t + phase;
                var sea = new ModSea.Meeting
                {
                    Surface = level + amp * Math.Sin(wave), Gx = amp * k * Math.Cos(yaw) * Math.Cos(wave),
                    Gz = amp * k * Math.Sin(yaw) * Math.Cos(wave), Uy = -2.9 * amp * Math.Cos(wave), Flow = default,
                };
                FloatRules.Leaning(ref car.F, car.Share, t, false, Dt);
                car.Move(sea, G, t, default, default);
                if (weigh && !weighed && FloatRules.Lies(car.F, car.Turn.Rotate(car.F.Up), t)) weighed = Shift(car);
                fastest = Math.Max(fastest, car.Speed.Length);
                if (car.Share > 0.1) most = Math.Max(most, car.Tilt);
            }
            all.Add((picked, most, car.Tilt, fastest));
        }
        return all;
    }

    // ------------------------------------------------------------------ B572 to B576

    // The game's plain car as the first run logged it, on wheels 0.25 m high; its centre of mass 1.1 m under its box's middle.
    private static Box Taxi()
    {
        var box = new Box(3.07, 2.52, 6.15, 1000, 1000 * Carries(2.52), 0) { Foot = 0.25 };
        box.F.Middle = new V3(0, 1.1, 0);
        box.At = new V3(0, 2.52 / 2 + box.Foot - 1.1, 0);
        return box;
    }

    private static void LiftOff()
    {
        double Off(double level)
        {
            var car = Taxi();
            for (double t = 0; t < 40; t += Dt) car.Move(Still(level), G, t, default, default);
            return car.Middle.Y - car.Size.Y / 2 - car.Foot;
        }
        double low = Off(0.9), high = Off(1.4);
        _check("B572 a plain car is still on the road in 0.9 m of still water and off it in 1.4 m", low < 0.02 && high > 0.1,
               $"wheels {Say(low)} and {Say(high)} m over the road");
    }

    private static void LowCentre()
    {
        var wrong = new List<string>();
        var seen = new List<string>();
        foreach (double depth in new[] { 1.6, 2.5, 4.0 })
        {
            var all = Flooded(Taxi, 2.52 / 2 - 1.1, depth);
            int chosen = all.Count(c => c.Chosen), passed = all.Count(c => c.Chosen && c.Most > 60);
            int others = all.Count(c => !c.Chosen && c.Most > 30), lie = all.Count(c => c.End > 60);
            double fastest = all.Max(c => c.Fastest);
            string one = $"{depth} m: {passed} of {chosen} chosen over, {others} others over 30, {lie} lie over, {fastest:F1} m/s";
            seen.Add(one);
            if (passed != chosen || others > 0 || lie < all.Count / 4 || fastest > 6) wrong.Add(one);
        }
        _check("B573 with a low centre of mass every chosen car goes over 60 degrees afloat, no other over 30, a quarter stay over",
               wrong.Count == 0, string.Join("; ", wrong.Count == 0 ? seen : wrong));
    }

    private static void NoBounce()
    {
        var wrong = new List<string>();
        var things = new (string Name, Func<Box> Make)[]
        {
            ("crate", () => Debris("crate", 0.81, 0.81, 0.81)), ("plank", () => Debris("plank", 2.16, 0.108, 0.27)),
            ("fence", () => Debris("fence", 2.5, 1.3, 0.15)), ("couch", () => Debris("couch", 3.3, 1.26, 1.44)), ("taxi", Taxi),
        };
        // Half a metre either way, and the street waves of 2.2 m from crest to trough.
        var waves = new (double High, double Beat, double Over)[] { (0.5, 2, 1), (0.5, 3.5, 1.6), (0.5, 5, 1.6), (1.1, 1, 1), (1.1, 2.1, 1) };
        foreach (var (name, make) in things)
            foreach (var (high, beat, most) in waves)
            {
                var box = Rest(make());
                bool left = false;
                double over = 0;
                for (double t = 0; t < 60; t += Dt)
                {
                    var sea = new ModSea.Meeting { Surface = 6 + high * Math.Sin(beat * t), Uy = high * beat * Math.Cos(beat * t) };
                    box.Move(sea, G, t, default, default);
                    left |= box.Share <= 0;
                    if (t > 10) over = Math.Max(over, Math.Abs(box.Speed.Y) - high * beat);
                }
                if (left || over > most) wrong.Add($"{name} in {high} m at {beat} rad/s: {(left ? "out of the water, " : "")}{Say(over)} m/s over the surface's");
            }
        var car = Taxi();
        double fastest = 0;
        for (double t = 0; t < 20; t += Dt)
        {
            car.Move(Still(6.5), G, t, default, default);
            fastest = Math.Max(fastest, car.Speed.Length);
        }
        if (fastest >= 5.5) wrong.Add($"let go on the bed the taxi reaches {fastest:F1} m/s");
        _check("B574 nothing is thrown out of a wave, and a car let go on the bed stays under 5.5 m/s", wrong.Count == 0,
               wrong.Count == 0 ? $"taxi from the bed {fastest:F1} m/s" : string.Join("; ", wrong.Take(8)) + $" ({wrong.Count})");
    }

    private static void Kept()
    {
        var debris = Source("rule.outside.Water.Debris.cs") ?? "";
        var fits = Regex.Match(debris, @"static bool Fits\([\s\S]*?\n        \}").Value;
        var flood = Source("rule.outside.Flood.FloodEvent.cs") ?? "";
        _check("B575 debris is placed by the floor under it, from the road's height",
               !Regex.IsMatch(debris, @"\bSunk\b") && Regex.IsMatch(fits, @"Physics\.Raycast\([^;]*Vector3\.down")
               && Regex.IsMatch(fits, @"new Vector3\([^;]*Room[^;]*;[\s\S]*CheckSphere\(middle") && flood.Contains("DebrisFrom = plan.Streets - 0.5;"),
               $"Fits {fits.Length} characters");
        var floaters = Source("rule.outside.Water.Floaters.cs") ?? "";
        string Body(string name) => Regex.Match(floaters, @"static void " + name + @"\([\s\S]*?\n        \}").Value;
        _check("B576 a car's lean is kept when it is let go, and cleared when a flood begins",
               Body("Release").Contains("Leans[") && Body("ReleaseAll").Contains("Leans[") && Body("Measured").Contains("Leans.TryGetValue(")
               && Regex.IsMatch(Body("Begin"), @"LetGo\(\);\s*Leans\.Clear\(\);"), "");
    }

    // ------------------------------------------------------------------ B585 to B588

    private static void Lot()
    {
        GuardRules.Lot At(double x, double z, bool turned = false, double y = 39.5) =>
            new GuardRules.Lot { X = x, Y = y, Z = z, Fx = turned ? 1 : 0, Fz = turned ? 0 : 1, Long = 5.94 / 2, Wide = 2.92 / 2 };
        var home = At(-281.0, -208.1);
        var wrong = new List<string>();
        if (!GuardRules.Meets(home, At(-281.0, -212.3))) wrong.Add("the own car 4.2 m behind");
        if (GuardRules.Meets(home, At(-281.0 + 3.4, -208.1))) wrong.Add("3.4 m to the side");
        if (!GuardRules.Meets(home, At(-281.0 + 3.4, -208.1, true))) wrong.Add("3.4 m to the side and turned 90 degrees");
        if (GuardRules.Meets(home, At(-281.0, -212.3, false, 43.5))) wrong.Add("4 m higher");
        for (int i = 0; i < 8; i++)
        {
            var beside = GuardRules.Beside(home, i);
            if (GuardRules.Meets(home, beside)) wrong.Add($"place {i} meets the home");
        }
        if (!(GuardRules.Beside(home, 0).X > home.X && GuardRules.Beside(home, 1).X < home.X && GuardRules.Beside(home, 2).Z > home.Z
              && GuardRules.Beside(home, 7).Z < GuardRules.Beside(home, 3).Z)) wrong.Add("right, left, ahead, behind, then twice as far");
        _check("B585 a car's home against the own car on it, and the 8 places beside it", wrong.Count == 0, string.Join("; ", wrong));
    }

    // ------------------------------------------------------------------ B664 to B666: the self-test's own cars

    private static void LostCars()
    {
        var lost = Source("selftest.SelfTestFlood5Lost.cs") ?? "";
        string part = Method(lost, "private IEnumerator F5Lost("), wreck = Method(lost, "private IEnumerator F5Wreck("),
               drop = Method(lost, "private IEnumerator F5Drop(");
        int woken = drop.IndexOf("WakeNear(", StringComparison.Ordinal), held = drop.IndexOf("AddNotAllowedOptimizationHandle(", StringComparison.Ordinal);
        int known = part.IndexOf(".Known", StringComparison.Ordinal), hit = part.IndexOf("ServerDamage(10)", StringComparison.Ordinal);
        _check("B664 the self-test's cars in the sea are freed until the guard has them, and only then hit",
               part.Contains("F5Drop(") && wreck.Contains("F5Drop(") && !Regex.IsMatch(part + wreck, @"\bSpawn\(")
               && woken >= 0 && held > woken && known >= 0 && hit > known && part.Contains("FloatTier = 3"),
               $"woken at {woken}, held at {held}, known at {known}, hit at {hit}");

        // The numbers of the run: the own car where the test puts it, the homes of cars 4 to 7.
        GuardRules.Lot At(double x, double z) => new GuardRules.Lot { X = x, Y = 39.5, Z = z, Fx = 0, Fz = 1, Long = 2.97, Wide = 1.41 };
        var own = At(-281.0, -212.4);
        _check("B665 the own car takes the homes of cars 5 and 6, not those of 4 and 7",
               GuardRules.Meets(own, At(-280.6, -214.5)) && GuardRules.Meets(own, At(-281.0, -208.2))
               && !GuardRules.Meets(own, At(-288.4, -211.2)) && !GuardRules.Meets(own, At(-276.9, -213.1)), "");

        var stops = Method(Source("selftest.SelfTestFlood5.cs") ?? "", "private IEnumerator F5Stops(");
        _check("B666 the self-test counts every car whose home the own car takes, and puts each home again",
               Regex.IsMatch(stops, @"Barred\(\) =>[^;]*Meets\(") && Regex.IsMatch(stops, @"var barred = Barred\(\);")
               && Regex.IsMatch(stops, @"foreach \(var car in barred\b[^\n]*\n[^\n]*F5Put\(car\.Now, parked\[car\]"), $"F5Stops {stops.Length} characters");
    }

    private static string Guarded() => Regex.Replace(Source("rule.outside.Water.Guard.cs"), @"//[^\n]*", "");

    private static string Method(string source, string head) =>
        Regex.Match(source, Regex.Escape(head) + @"[\s\S]*?\n        \}").Value;

    private static void Order()
    {
        var back = Method(Guarded(), "private static bool Homewards(");
        var each = Regex.Match(back, @"PutBackRules\.Each\(list,[\s\S]*?Failed\);").Value;
        _check("B586 the put-back moves no car while it goes through the records, and leaves one put beside",
               each.Length > 0 && !Regex.IsMatch(each, @"\bMove\(") && each.Contains("r.Put") && Guarded().Contains("r.Put = true")
               && Guarded().Contains("Homewards(Records,"), "");
    }

    private static void SunkCars()
    {
        var home = new GuardRules.Lot { X = -281.0, Y = 39.5, Z = -208.1, Fz = 1, Long = 5.94 / 2, Wide = 2.92 / 2 };
        var wrong = new List<string>();
        var berths = GuardRules.Berths(home).ToList();
        GuardRules.Berth? First(Func<GuardRules.Lot, bool> open)
        {
            foreach (var one in berths)
                if (open(one.Lot)) return one.Kind;
            return null;
        }
        var parked = new List<GuardRules.Lot> { home };
        if (First(l => GuardRules.Free(l, parked)) != GuardRules.Berth.BesideHome) wrong.Add("its spot taken: not beside it");
        if (First(l => Math.Abs(l.X - home.X) > 30 || Math.Abs(l.Z - home.Z) > 30) != GuardRules.Berth.Stop)
            wrong.Add("no room round its spot: not the next stop");
        var all = berths.Select(b => b.Lot).ToList();
        if (First(l => GuardRules.Free(l, all)) != null) wrong.Add("all taken: still given a place");
        // The two ways a car under water is moved, both through the search for room.
        foreach (var head in new[] { "static void MoveOneSunk(", "static void Place(" })
            if (!Method(Guarded(), head).Contains("Dock(r, spot)")) wrong.Add(head + " moves a car without looking for room");
        string dock = Method(Guarded(), "static bool Dock(");
        int reach = dock.IndexOf("if (!Reach(r, spot)) return false;", StringComparison.Ordinal);
        if (reach < 0 || reach > dock.IndexOf("Berths(", StringComparison.Ordinal)) wrong.Add("a home that isn't loaded is passed over");
        _check("B589 a car under water goes only onto free ground, and waits where there is none", wrong.Count == 0,
               string.Join("; ", wrong));
    }

    // The body's place is its centre of mass, so a new one moves the place and everything measured from it.
    private static bool Shift(Box car)
    {
        var down = new Q(-car.Turn.X, -car.Turn.Y, -car.Turn.Z, car.Turn.W).Rotate(new V3(0, -1, 0));
        if (FloatRules.OnNose(car.F, down)) return false;
        var d = FloatRules.Ballast(car.F, down) - car.F.Com;
        car.At = car.At + car.Turn.Rotate(d);
        car.F.Middle = car.F.Middle - d;
        car.Speed = car.Speed + FloatRules.Cross(car.Spin, car.Turn.Rotate(d));
        return true;
    }

    private static void StaysOver()
    {
        var wrong = new List<string>();
        var seen = new List<string>();
        Box Cab()
        {
            var car = Taxi();
            car.Cab = 0.45;
            return car;
        }
        foreach (double depth in new[] { 1.6, 2.5, 4.0 })
        {
            var all = Flooded(Cab, 2.52 / 2 - 1.1, depth, true);
            int chosen = all.Count(c => c.Chosen), lie = all.Count(c => c.Chosen && c.End > 60);
            int others = all.Count(c => !c.Chosen && c.End > 30);
            double fastest = all.Max(c => c.Fastest);
            string one = $"{depth} m: {lie} of {chosen} chosen lie over, {others} others over 30, {fastest:F1} m/s";
            seen.Add(one);
            if (lie != chosen || others > 0 || fastest > 6) wrong.Add(one);
        }
        _check("B587 a car that went over still lies over 60 degrees when the water is gone", wrong.Count == 0,
               string.Join("; ", wrong.Count == 0 ? seen : wrong));
    }

    private static void OwnWeight()
    {
        var floaters = Regex.Replace(Source("rule.outside.Water.Floaters.cs"), @"//[^\n]*", "");
        string guard = Guarded(), high = Source("rule.outside.Water.HighWater.cs");
        var wrong = new List<string>();
        foreach (var head in new[] { "static void Look(", "static void Begin(", "static void Forget(" })
            if (!Regex.IsMatch(Method(floaters, head), @"Unweigh(All)?\(")) wrong.Add(head);
        if (!Method(guard, "static void Move(Record r").Contains("Floaters.Unweigh(")) wrong.Add("Guard.Move");
        if (!high.Contains("Floaters.UnweighAll(Guard.IsDue)")) wrong.Add("HighWater");
        foreach (var head in new[] { "static void Release(", "static void LetGo(", "static void ReleaseAll(" })
            if (Method(floaters, head).Length == 0 || Method(floaters, head).Contains("Unweigh")) wrong.Add("in " + head);
        if (!floaters.Contains("floating.Up = car ? new V3(0, 1, 0)")) wrong.Add("a car's up isn't fixed");
        _check("B588 a toppled car gets its own weight back, not before the put-back, and its roof is never its floor", wrong.Count == 0,
               string.Join("; ", wrong));
    }

    // ------------------------------------------------------------------ B484

    private static void Flows()
    {
        SeaDepth.Load();
        Currents.Reset();
        Currents.Build(SeaDepth.Bed, SeaDepth.Open);
        var wrong = new List<string>();
        var random = new Rng(5);
        var inland = new List<V3>();
        var sea = new List<V3>();
        var shore = new List<V3>();
        for (int i = 0; i < 4_000_000 && (inland.Count < 500 || sea.Count < 200 || shore.Count < 200); i++)
        {
            double x = random.Range(-1400, 1400), z = random.Range(-1400, 1400);
            double open = SeaDepth.Open(x, z), bed = SeaDepth.Bed(x, z);
            if (open >= 0.999 && sea.Count < 200) sea.Add(new V3(x, 0, z));
            // 20 m inland of today's shore.
            else if (open > 0.9 && open < 0.93 && shore.Count < 200) shore.Add(new V3(x, 0, z));
            else if (open < 0.7 && bed > 7.5 && inland.Count < 500) inland.Add(new V3(x, 0, z));
        }
        int still = sea.Concat(shore).Count(p => Currents.At(p.X, p.Z).Length > 1e-9);
        if (sea.Count < 200 || shore.Count < 200 || still > 0) wrong.Add($"{still} of {sea.Count} + {shore.Count} places carry");

        // The share of places where the current goes uphill, by a bed 20 m either way.
        double Uphill()
        {
            int up = 0, all = 0;
            foreach (var p in inland)
            {
                var way = Currents.At(p.X, p.Z);
                if (way.Length < 0.25) continue;
                var to = way * (20 / way.Length);
                all++;
                if (SeaDepth.Bed(p.X + to.X, p.Z + to.Z) > SeaDepth.Bed(p.X - to.X, p.Z - to.Z)) up++;
            }
            return all == 0 ? 0 : (double)up / all;
        }
        for (double t = 0; t < 30; t += Dt) Currents.Step(0.05, Dt, t);
        double rising = Uphill();
        double turned = -1;
        for (double t = 0; t < 10.01; t += Dt)
        {
            Currents.Step(-0.05, Dt, 30 + t);
            if (turned < 0 && Uphill() < 0.5) turned = t;
        }
        double falling = Uphill();
        if (rising < 0.8 || falling > 0.2 || turned < 0 || turned > 10) wrong.Add($"uphill {Say(rising)} rising, {Say(falling)} falling, turned at {turned:F1} s");

        // 500 bodies carried for 600 s of the fall: none passes today's shore.
        int passed = 0;
        var bodies = inland.ToArray();
        for (double t = 0; t < 600; t += 0.5)
        {
            Currents.Step(-0.05, 0.5, 40 + t);
            for (int i = 0; i < bodies.Length; i++) bodies[i] = bodies[i] + Currents.At(bodies[i].X, bodies[i].Z) * 0.5;
        }
        foreach (var p in bodies)
            if (SeaDepth.Open(p.X, p.Z) >= 0.97) passed++;
        if (bodies.Length < 500 || passed > 0) wrong.Add($"{passed} of {bodies.Length} passed the shore");
        _check("B484 the current goes uphill while rising, downhill while falling, turns within 10 s, and is nothing at sea and by the shore",
               wrong.Count == 0, wrong.Count == 0 ? $"uphill {Say(rising)} rising, {Say(falling)} falling, turned in {turned:F1} s, {bodies.Length} bodies kept in" : string.Join("; ", wrong));
    }

    // ------------------------------------------------------------------ B485

    private static void Tiering()
    {
        var wrong = new List<string>();
        var tiers = new Tiers();
        var seen = new HashSet<int>();
        void Run(double seconds, double frame, int most = 3, double step = 0.1)
        {
            for (double t = 0; t < seconds; t += frame)
            {
                tiers.Frame(frame, step, most);
                seen.Add(tiers.Tier);
            }
        }
        if (tiers.Tier != 1) wrong.Add("starts at " + tiers.Tier);
        Run(30, 0.040);
        if (tiers.Tier != 0) wrong.Add("40 ms: " + tiers.Tier);
        seen.Clear();
        Run(30, 0.040);
        if (seen.Count != 1 || tiers.Tier != 0) wrong.Add("40 ms doesn't stay at 0");
        Run(90, 0.010);
        if (tiers.Tier != 3) wrong.Add("10 ms: " + tiers.Tier);
        seen.Clear();
        Run(60, 0.020);
        if (seen.Count != 1) wrong.Add("20 ms flaps");
        Run(1, 0.010, 1);
        if (tiers.Tier > 1) wrong.Add("over its most");
        Run(10, 0.010, 3, 0.7);
        if (tiers.Tier != 0) wrong.Add("a dear step: " + tiers.Tier);
        Run(20, 0.010);
        if (tiers.Tier != 0) wrong.Add("up within 30 s of a step down");
        for (int i = 0; i < 4; i++)
            if (Tiers.Debris[i] <= 0 || i > 0 && (Tiers.Debris[i] <= Tiers.Debris[i - 1] || Tiers.Cars[i] <= Tiers.Cars[i - 1] || Tiers.Things[i] <= Tiers.Things[i - 1]))
                wrong.Add("caps");
        _check("B485 40 ms frames go down to tier 0 and stay, 10 ms up to 3, 20 ms change nothing", wrong.Count == 0, string.Join("; ", wrong));
    }

    // ------------------------------------------------------------------ B489

    private static void Grabs()
    {
        var clock = new SwimClock();
        double lift = 1;
        for (double t = 0; t < 70; t += 0.02) lift = clock.Step(0.02, true, false, false, 40);
        double tired = lift, held = clock.Step(0.02, true, false, true, 40);
        _check("B489 a tired swimmer who takes hold has all their lift back in the same step", tired == 0 && held == 1, $"{tired} then {held}");
    }

    // ------------------------------------------------------------------ B567

    private static void Stuck()
    {
        var wrong = new List<string>();
        foreach (int id in new[] { 4, 5 })
        {
            var rule = new StuckRule();
            var drift = new V3(1, 0, 0);
            double turned = -1, back = -1, side = 0;
            for (double t = 0; t < 12; t += 0.02)
            {
                var use = rule.Step(0.02, 0.1, drift, id);
                bool other = Math.Abs(use.Z) > 1e-6;
                if (other && turned < 0) { turned = t; side = use.Z; }
                if (!other && turned >= 0 && back < 0) back = t;
            }
            if (Math.Abs(turned - 3) > 0.05 || Math.Abs(back - turned - 5) > 0.05) wrong.Add($"{id}: turned at {turned:F2}, back at {back:F2}");
            if (side > 0 != (id % 2 == 0)) wrong.Add($"{id}: to the wrong side");
        }
        var free = new StuckRule();
        for (double t = 0; t < 10; t += 0.02)
            if (free.Step(0.02, 0.5, new V3(1, 0, 0), 4).Z != 0 || free.Step(0.02, 0.1, new V3(0.3, 0, 0), 4).Z != 0) { wrong.Add("turned without being stuck"); break; }
        _check("B567 a stuck body's drift turns after 3 s, for 5 s, left for even ids and right for odd", wrong.Count == 0, string.Join("; ", wrong));
    }

    // ------------------------------------------------------------------ B571 and B568

    // B571: a held one is never given back to the pool, and on quit a hand lets go before the object goes.
    private static void Held()
    {
        var debris = Source("rule.outside.Water.Debris.cs") ?? "";
        var look = Regex.Match(debris, @"static void Look\(\)[\s\S]*?static void Rest\(").Value;
        int held = look.IndexOf("if (held) continue;", StringComparison.Ordinal), back = look.IndexOf("Back(i)", StringComparison.Ordinal);
        var destroy = Regex.Match(debris, @"static void Destroy\(Piece piece\)[\s\S]*?\n        \}").Value;
        int ungrab = destroy.IndexOf("ForceUngrab()", StringComparison.Ordinal), gone = destroy.IndexOf("Object.Destroy", StringComparison.Ordinal);
        _check("B571 a held one stays out of the pool, and ForceUngrab comes before Destroy",
               held >= 0 && back > held && Regex.Matches(debris, @"(?<![\w.])Back\(i\)").Count == Regex.Matches(look, @"(?<![\w.])Back\(i\)").Count
               && ungrab >= 0 && gone > ungrab && Regex.IsMatch(debris, @"foreach \(var piece in Out\) Try\(\(\) => Destroy\(piece\)\);"),
               $"held {held}, back {back}, ungrab {ungrab}, destroy {gone}");
    }

    private static void Sources()
    {
        var wrong = new List<string>();
        var high = Source("rule.outside.Water.HighWater.cs") ?? "";
        if (!Regex.IsMatch(high, @"case PutBackRules\.Step\.Flat:\s*//[^\n]*\s*ClimbOn\.End\(\);\s*Floaters\.LetGo\(\);\s*Weather\.ModSea\.Lower\(\);")) wrong.Add("LetGo isn't before Lower");
        if (!Regex.IsMatch(high, @"static void Drop\(bool quitting\)[\s\S]*?Weather\.ModSea\.Drift = null[\s\S]*?if \(On\)")) wrong.Add("Drop keeps the current");
        foreach (var file in new[] { "FloatRules", "Floaters", "Debris", "Currents", "ClimbOn" })
        {
            var source = Source($"rule.outside.Water.{file}.cs");
            if (source != null && Regex.IsMatch(source, "NonAlloc|AddForceAtPosition")) wrong.Add(file);
        }
        _check("B568 floating things are let go before the sea, the current goes with the world, no NonAlloc or AddForceAtPosition",
               wrong.Count == 0 && Source("rule.outside.Water.Floaters.cs") != null, string.Join("; ", wrong));
    }

    // ------------------------------------------------------------------ B569

    private static void Sums()
    {
        var random = new Rng(9);
        double worst = 0;
        for (int n = 0; n < 1000; n++)
        {
            var f = new Floating
            {
                Middle = new V3(random.Range(-1, 1), random.Range(-1, 1), random.Range(-1, 1)),
                Half = new V3(random.Range(0.2, 2), random.Range(0.2, 2), random.Range(0.2, 2)),
                Com = new V3(random.Range(-1, 1), random.Range(-1, 1), random.Range(-1, 1)), Up = new V3(0, 1, 0),
                Mass = random.Range(5, 2000), Capacity = random.Range(5, 3000), High = random.Range(0.4, 4),
            };
            double x = random.Range(-1, 1), y = random.Range(-1, 1), z = random.Range(-1, 1), w = random.Range(-1, 1);
            double norm = Math.Sqrt(x * x + y * y + z * z + w * w);
            if (norm < 0.1) continue;
            var turn = new Q(x / norm, y / norm, z / norm, w / norm);
            var at = new V3(random.Range(-50, 50), random.Range(5, 9), random.Range(-50, 50));
            var sea = new ModSea.Meeting { Surface = random.Range(5, 9), Gx = random.Range(-0.2, 0.2), Gz = random.Range(-0.2, 0.2) };
            var push = FloatRules.Step(f, at, turn, default, default, sea, default, G, 0);
            V3 force = default, torque = default;
            var middle = at + turn.Rotate(f.Middle);
            foreach (int a in new[] { -1, 1 })
                foreach (int b in new[] { -1, 1 })
                    foreach (int c in new[] { -1, 1 })
                    {
                        var p = at + turn.Rotate(f.Middle + new V3(a * f.Half.X / 2, b * f.Half.Y / 2, c * f.Half.Z / 2));
                        double surface = sea.Surface + sea.Gx * (p.X - middle.X) + sea.Gz * (p.Z - middle.Z);
                        double under = Math.Max(0, Math.Min(1, (surface - p.Y + f.High / 4) / (f.High / 2)));
                        var one = new V3(0, f.Capacity * G * under / 8, 0);
                        force = force + one;
                        torque = torque + FloatRules.Cross(p - (at + turn.Rotate(f.Com)), one);
                    }
            // Still water and a still body: nothing but the lift.
            worst = Math.Max(worst, Math.Max((push.Force - force).Length, (push.Torque - torque).Length) / Math.Max(1, force.Length));
        }
        _check("B569 the one force and torque are the eight points' summed", worst < 1e-9, $"worst {worst:E1} over 1000 poses");
    }
}
