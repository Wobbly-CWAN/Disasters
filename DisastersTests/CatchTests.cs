using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Disasters;
using DisastersSelfTest;

/// <summary>Slice 4a's parts that need no game: the forces (B55, M18), the rules (M9, M13, M16, M17) and the save
/// comparison (M15).</summary>
internal static class CatchTests
{
    private const double G = 19.62, Dt = 0.02;
    private static Action<string, bool, string> _check;

    private static void B104()
    {
        var shares = new int[5];
        for (int n = 1; n <= 5; n++) shares[n - 1] = Catch.Share(n);
        _check("B104 share per tornado", shares[0] == 80 && shares[1] == 50 && shares[2] == 33 && shares[3] == 25 && shares[4] == 20,
               string.Join(",", shares));
        _check("B104 the far ones leave room for the near", Catch.Takes(9, 15, false) && !Catch.Takes(10, 15, false)
               && Catch.Takes(14, 15, true) && !Catch.Takes(15, 15, true), "share 15");
    }

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        B55();
        B104();
        Forces();
        Rules();
        Saves();
    }

    private static Twister At45(double x) => new Twister
    {
        Foot = new V3(x, 0, 0), Velocity = new V3(4.5, 0, 0), Height = 45, Width = 1, Power = 1,
        Strength = Math.Sqrt(45.0 / 70),
    };

    // Points with ground friction under the shipped Catch code, passed by a 45 m tornado: sim/forces.py's steps.
    private static (double peak, double air, double land) Fly(CatchKind kind, double friction, double half)
    {
        var rng = new Rng(5);
        var row = Catch.Row(kind);
        var peaks = new List<double>();
        var airs = new List<double>();
        var lands = new List<double>();
        double reach = Catch.PullRadius(kind, At45(0));
        for (int i = 0; i < 600; i++)
        {
            var p = new V3(60, 0, rng.Range(-reach, reach));
            var v = default(V3);
            double axis = -60 - reach, spread = rng.Range(1, 1.25);
            double throwAt = rng.Range(row.ThrowFrom, row.ThrowTo), after = rng.Range(row.SecondsFrom, row.SecondsTo);
            double liftedAt = -1, peak = 0, air = 0, land = double.NaN;
            bool thrown = false;
            for (int step = 0; step < 3000; step++)
            {
                double now = step * Dt;
                axis += 4.5 * Dt;
                var t = At45(axis);
                var a = default(V3);
                if (!thrown && liftedAt < 0 && Catch.Distance(t, p) <= Catch.LiftRadius(kind, t)) liftedAt = now;
                if (!thrown)
                    a = liftedAt >= 0 ? Catch.Lifted(kind, t, p, v, half, spread, G) : Catch.Outer(kind, t, p, v, G);
                bool ground = p.Y <= 1e-3;
                double pressed = ground ? Math.Max(0, G - a.Y) : 0;
                v += (a - new V3(0, G, 0)) * Dt;
                if (ground && v.Y < 0) v.Y = 0;
                double flat = v.Flat.Length;
                if (flat > 0)
                {
                    double scale = Math.Max(0, flat - friction * pressed * Dt) / flat;
                    v.X *= scale;
                    v.Z *= scale;
                }
                p += v * Dt;
                p.Y = Math.Max(0, p.Y);
                peak = Math.Max(peak, p.Y);
                if (p.Y > 1) air += Dt;
                if (liftedAt >= 0 && !thrown && (Catch.Share(t, p) > throwAt || now - liftedAt > after))
                {
                    v += Catch.Throw(kind, t.Strength, Catch.Outward(t, p));
                    thrown = true;
                }
                if (thrown && double.IsNaN(land) && p.Y <= 0.01) land = Catch.Distance(t, p);
            }
            if (liftedAt < 0) continue;
            peaks.Add(peak);
            airs.Add(air);
            if (!double.IsNaN(land)) lands.Add(land);
        }
        return (Median(peaks), Median(airs), Median(lands));
    }

    private static double Median(List<double> v) => v.Count == 0 ? double.NaN : v.OrderBy(x => x).ElementAt(v.Count / 2);

    private static void B55()
    {
        foreach (var (kind, friction, half, peak, air, land) in new[]
                 {
                     (CatchKind.Prop, 0.6, 1.0, 37.0, 7.2, 76.0), (CatchKind.Car, 1.0, 2.5, 31, 6.2, 73), (CatchKind.Heavy, 1.0, 4.0, 19, 4.2, 53),
                 })
        {
            var got = Fly(kind, friction, half);
            bool near = Within(got.peak, peak) && Within(got.air, air) && Within(got.land, land);
            _check($"B55 45 m {kind}", near, $"up {got.peak:F0} m (want {peak}), {got.air:F1} s in the air (want {air}), lands {got.land:F0} m out (want {land})");
        }
    }

    private static bool Within(double got, double want) => Math.Abs(got - want) <= 0.2 * want;

    private static void Forces()
    {
        var t = At45(0);
        var falling = Catch.Outer(CatchKind.Prop, t, new V3(25, 10, 0), new V3(0, -15, 0), G);
        var rising = Catch.Outer(CatchKind.Prop, t, new V3(25, 10, 0), new V3(0, 15, 0), G);
        _check("M18 the outer pull ignores up and down", Math.Abs(falling.Y - rising.Y) < 1e-9 && falling.Y >= 0 && falling.Y <= 0.7 * G + 1e-9,
            $"{falling.Y:F2} falling, {rising.Y:F2} rising");
        var still = t;
        still.Power = 0;
        _check("no pull at power 0", Catch.PullRadius(CatchKind.Prop, still) == 0 && Catch.LiftRadius(CatchKind.Prop, still) == 0, "both radii");
        var super = t;
        super.Super = true;
        _check("a supertornado's factors", Math.Abs(Catch.PullRadius(CatchKind.Prop, super) - 0.55 * 45) < 1e-9
            && Math.Abs(Catch.LiftRadius(CatchKind.Prop, super) - 0.30 * 45) < 1e-9, "0.55 h and 0.30 h");
        _check("the funnel's radius", Math.Abs(Catch.Funnel(0) - 0.104) < 1e-9 && Math.Abs(Catch.Funnel(1) - 0.4) < 1e-9
            && Math.Abs(Catch.Funnel(0.35) - 0.1725) < 1e-9, "from the plan's table");

        var from = new V3(0, 0, 0);
        var out_ = new V3(1, 0, 0);
        var turned = Catch.Clear(from, out_, new[] { new V3(40, 0, 2) });
        double along = turned.X * 40 + turned.Z * 2;
        _check("4.4 no throw at someone under cover", (new V3(40, 0, 2) - turned * along).Length >= 6, $"turned to ({turned.X:F2}, {turned.Z:F2})");
        var free = Catch.Clear(from, out_, new[] { new V3(-40, 0, 0) });
        _check("4.4 someone behind doesn't turn it", Math.Abs(free.X - 1) < 1e-9, $"({free.X:F2}, {free.Z:F2})");
    }

    private static readonly string[] Road = { "PlayerVehicleRoad", "PlayerVehicle" };
    // The game adds these to what it spawns and to colliders in its triggers, so no bundle holds them.
    private static readonly string[] RunTime = { "AddressablesReleaseHandleOnDestroy", "ColliderTriggerEventHandle" };

    // Every loose object and vehicle placed on the island (loose.tsv.gz), with its real scripts, base classes included.
    private static void Placed(Action<string, ObjectFacts, Verdict> Is)
    {
        var rows = new List<string[]>();
        using (var reader = new StreamReader(new GZipStream(typeof(CatchTests).Assembly.GetManifestResourceStream("loose.tsv.gz"),
                                                           CompressionMode.Decompress)))
        {
            reader.ReadLine();
            for (var line = reader.ReadLine(); line != null; line = reader.ReadLine()) rows.Add(line.Split('\t'));
        }
        _check("every placed object is read", rows.Count == 1928, rows.Count.ToString());
        foreach (var (when, added) in new[] { ("with the scenes' scripts", Array.Empty<string>()), ("with the game's run-time scripts too", RunTime) })
        {
            int props = 0, cars = 0, wrong = 0;
            string first = "";
            foreach (var row in rows)
            {
                HashSet<string> Scripts(int column) => new HashSet<string>(row[column].Split('+').Concat(added));
                var got = CatchRules.Judge(new ObjectFacts
                {
                    Name = row[1], Vehicle = row[2] == "1", Above = Scripts(3), Below = Scripts(4), Own = Scripts(5),
                });
                if (got == Verdict.Prop) props++;
                if (got == Verdict.Car) cars++;
                // The list is from before aircraft were taken.
                bool flies = (Scripts(3).Contains("PlayerPlane") || Scripts(3).Contains("PlayerHelicopter")) && !Scripts(4).Contains("PlayerWeatherDrone");
                bool right = flies ? got == Verdict.Car : row[0] == "stay" ? !CatchRules.Takes(got) : got.ToString() == row[0];
                if (!right && wrong++ == 0) first = $"; first: {row[1]} gave {got}, want {row[0]}";
            }
            _check($"placed, {when}: each as wanted", wrong == 0, $"{wrong} of {rows.Count} wrong{first}");
            _check($"placed, {when}: 1197 props and 339 vehicles go", props == 1197 && cars == 339, $"{props} props, {cars} vehicles");
        }

        ObjectFacts Spawned(string name)
        {
            var scripts = new[] { "DynamicObject", "WorldDynamicObject" }.Concat(RunTime).ToArray();
            return new ObjectFacts { Name = name + "(Clone)", Above = scripts, Below = scripts, Own = scripts };
        }
        foreach (var bought in new[] { "Garden Gnome", "Floaty_Crocodile", "Lawn Flamingo Broken", "Prop_Fridge" })
        {
            var f = Spawned(bought);
            Is("the world's " + bought + " goes", f, Verdict.Prop);
            f.WorldsOwn = false;
            Is("a bought " + bought + " stays", f, Verdict.Precious);
        }
        foreach (var item in new[] { "dumpster_mesh", "Bar Bell", "ShoppingTrolly", "ShoppingTrolly_Dynamic" })
            Is("mission delivery: " + item + " stays", Spawned(item), Verdict.UnknownProp);
    }

    private static ObjectFacts Prop(params string[] scripts)
    {
        var all = new[] { "WorldDynamicObject", "DynamicObject" }.Concat(scripts).ToArray();
        return new ObjectFacts { Name = "Barrel(Clone)", Above = new[] { "WorldDynamicObject" }, Below = all, Own = all };
    }

    private static void Rules()
    {
        void Is(string name, ObjectFacts f, Verdict want)
        {
            var got = CatchRules.Judge(f);
            _check(name, got == want, got.ToString());
        }
        Is("a plain prop", Prop("Food"), Verdict.Prop);
        ObjectFacts Named(string name)
        {
            var f = Prop();
            f.Name = name;
            return f;
        }
        foreach (var item in new[]
                 {
                     "Mayor_Key", "Observatory_Moon Boots Box", "Bank_Card_Blue", "Bank_Card_Red", "Bank Diamond", "JellyBasementKey",
                     "Hermit_Trophy", "LostCow_Cow", "Pasty_LostLunch_Mission", "Detective_ShopSearch_SecretStash",
                     "Courier_Secret Documents", "Missing Ship Part_Fin", "UFO Part Keys", "NoJellyCarEngineDynamic", "PropShop_Chair",
                 })
            Is("C1 " + item + " stays", Named(item + "(Clone)"), Verdict.UnknownProp);
        foreach (var harmless in new[] { "Barrel(Clone)", "Barrel_1 (2)", "Bricks_1_Dynamic", "RubberDucky_Huge_1", "Crate.001" })
            Is("C1 " + harmless + " goes", Named(harmless), Verdict.Prop);
        foreach (var air in new[] { "PlayerPlane", "PlayerHelicopter" })
            Is("a parked " + air, new ObjectFacts { Vehicle = true, Above = new[] { air, "PlayerVehicleAir", "PlayerVehicle" } }, Verdict.Car);
        foreach (var air in new[] { "PlayerUFO", "PlayerHotAirBalloon" })
            Is("stays: " + air, new ObjectFacts { Vehicle = true, Above = new[] { air, "PlayerVehicleAir", "PlayerVehicle" } }, Verdict.Ride);
        Is("stays: a space ship", new ObjectFacts { Vehicle = true, Above = new[] { "PlayerSpaceShip", "PlayerVehicle" } }, Verdict.Ride);
        Is("stays: the weather job's drone", new ObjectFacts { Vehicle = true, Above = new[] { "PlayerHelicopter", "PlayerVehicleAir", "PlayerVehicle" },
            Below = new[] { "PlayerWeatherDrone" } }, Verdict.Ride);
        Is("an unknown script", Prop("SomethingNew"), Verdict.UnknownScript);
        foreach (var precious in new[] { "MoneyBag", "MuseumArtifact", "FishingFish", "GUIDComponent", "HandTool", "Bomb" })
            Is("M13 " + precious, Prop(precious), Verdict.Precious);
        Is("M9 a player's part", new ObjectFacts { Above = new[] { "PlayerCharacter" } }, Verdict.Player);
        var key = Prop();
        key.JointIn = true;
        Is("M13 a key in a keyhole", key, Verdict.Attached);
        var quest = Prop();
        quest.SceneChangeAllowed = false;
        Is("M13 protected by the game", quest, Verdict.Protected);
        var held = Prop();
        held.Grabbed = true;
        Is("held", held, Verdict.Held);
        var hinged = Prop();
        hinged.JointOut = true;
        Is("a prop joined to the world", hinged, Verdict.Attached);
        var frozen = Prop();
        frozen.Kinematic = true;
        Is("a fixed body", frozen, Verdict.Fixed);
        Is("a car a player hangs on to", new ObjectFacts { Vehicle = true, Above = Road, HeldByPlayer = true }, Verdict.Occupied);
        var onJob = Prop();
        onJob.Job = JobKind.Alone;
        Is("M16 a prop during a job", onJob, Verdict.Job);
        Is("M16 a parked car during a job", new ObjectFacts { Vehicle = true, Above = Road, Job = JobKind.Alone }, Verdict.Job);
        Is("M16 traffic during a job", new ObjectFacts { Vehicle = true, Above = Road, Job = JobKind.Alone, Traffic = true }, Verdict.Traffic);
        Is("a parked car with a hose", new ObjectFacts { Vehicle = true, Above = Road, Below = new[] { "PortableHosePipe", "GUIDComponent" } }, Verdict.Car);
        Is("a ride that isn't a road or sea vehicle", new ObjectFacts { Vehicle = true, Above = new[] { "PlayerVehicle" } }, Verdict.Ride);
        Is("a car's own GUIDComponent", new ObjectFacts { Vehicle = true, Above = Road.Append("GUIDComponent").ToArray() }, Verdict.Car);
        Driven(Is);
        Placed(Is);
        ClaimedElsewhere(Is);
        Is("M17 a locked car", new ObjectFacts { Vehicle = true, Above = Road, Locked = true }, Verdict.Locked);
        Is("a bumper car", new ObjectFacts { Vehicle = true, Above = new[] { "PlayerBumperCar", "PlayerVehicle" } }, Verdict.Ride);
        Is("a car with money in it", new ObjectFacts { Vehicle = true, Above = Road, Below = new[] { "MoneyBag" } }, Verdict.Precious);
    }

    // Another mod holds it: left where it is, for as long as that lasts and no longer.
    private static void ClaimedElsewhere(Action<string, ObjectFacts, Verdict> Is)
    {
        foreach (var (name, make, without) in new (string, Func<ObjectFacts>, Verdict)[]
                 {
                     ("a prop", () => Prop("Food"), Verdict.Prop),
                     ("a parked car", () => new ObjectFacts { Vehicle = true, Above = Road }, Verdict.Car),
                     ("a driven car", () => new ObjectFacts { Vehicle = true, Occupied = true, Above = Road }, Verdict.Driven),
                     ("a parked plane", () => new ObjectFacts { Vehicle = true, Above = new[] { "PlayerPlane", "PlayerVehicleAir", "PlayerVehicle" } }, Verdict.Car),
                 })
        {
            Is("B378 " + name + " without a claim", make(), without);
            var claimed = make();
            claimed.Claimed = true;
            Is("B378 " + name + " another mod holds", claimed, Verdict.Claimed);
        }
        _check("B378 a claimed thing is not taken, and not for good",
            !CatchRules.Takes(Verdict.Claimed) && !CatchRules.Lasting(Verdict.Claimed), "");
    }

    private static void Driven(Action<string, ObjectFacts, Verdict> Is)
    {
        ObjectFacts Aboard(params string[] above) =>
            new ObjectFacts { Vehicle = true, Occupied = true, Above = above.Concat(new[] { "PlayerVehicle", "GUIDComponent" }).ToArray() };
        ObjectFacts Car() => Aboard("PlayerVehicleRoad");
        Is("B78 a car with a driver", Car(), Verdict.Driven);
        Is("B78 a boat with a driver", Aboard("PlayerVehicleSea"), Verdict.Driven);
        Is("B78 a hovercraft with a driver", Aboard("PlayerHovercraft"), Verdict.Ride);
        foreach (var air in new[] { "PlayerPlane", "PlayerHelicopter" })
        {
            Is("B78 a flown " + air, Aboard(air, "PlayerVehicleAir"), Verdict.Driven);
            var working = Aboard(air, "PlayerVehicleAir");
            working.Job = JobKind.Alone;
            Is("B78 a flown " + air + " during a job", working, Verdict.Job);
        }
        var onJob = Car();
        onJob.Job = JobKind.Alone;
        Is("B78 a driver during a job", onJob, Verdict.Job);
        onJob.Traffic = true;
        Is("B78 a passenger in traffic during a job", onJob, Verdict.Job);
        var riding = Car();
        riding.Traffic = true;
        Is("B78 a passenger in traffic", riding, Verdict.Driven);
        var kept = Car();
        kept.NoKnockout = true;
        Is("B78 No knockout leaves a car with a driver", kept, Verdict.Occupied);
        Is("B78 No knockout doesn't keep an empty car", new ObjectFacts { Vehicle = true, Above = Road, NoKnockout = true }, Verdict.Car);
        var locked = Car();
        locked.Locked = true;
        Is("B78 a locked car with a driver", locked, Verdict.Locked);
        var hung = Car();
        hung.HeldByPlayer = true;
        Is("B78 a car with a driver and someone hanging on", hung, Verdict.Occupied);
        var money = Car();
        money.Below = new[] { "MoneyBag" };
        Is("B78 a driver with money aboard", money, Verdict.Precious);
        _check("B78 the sitter's own seat joint doesn't count as hanging on; a hand does, and a sitter on a loose thing",
            !CatchRules.PlayerHolds(false, true, true) && CatchRules.PlayerHolds(true, true, true)
            && CatchRules.PlayerHolds(false, true, false), "");
    }

    private static void Saves()
    {
        var a = SaveDiff.Flatten("{ \"money\": 5, \"cars\": [ {\"id\":\"a\\\"b\"}, {} ], \"time\": 1.5 }");
        _check("M15 fields by path", a["money"] == "5" && a["cars[0].id"] == "a\\\"b" && a["cars[count]"] == "2", string.Join(" ", a.Keys));
        var root = Path.Combine(Path.GetTempPath(), "disasters-savediff-" + Guid.NewGuid().ToString("N"));
        string x = Path.Combine(root, "x"), y = Path.Combine(root, "y");
        Directory.CreateDirectory(x);
        Directory.CreateDirectory(y);
        var file = Path.Combine(x, "W.sav");
        var other = Path.Combine(y, "W.sav");
        File.WriteAllBytes(file, Save(5, 1f, 0, "{\"step\":2}"));
        File.WriteAllBytes(other, Save(5, 1f, 0, "{\"step\":2}"));
        _check("C2 a copy against itself", SaveDiff.Folders(x, y).Count == 0, "");
        File.WriteAllBytes(other, Save(6, 2f, 1, "{\"step\":3}"));
        var changed = SaveDiff.Folders(x, y);
        var bad = SaveDiff.Unexplained(changed, new SortedDictionary<string, string>());
        _check("C2 money, a step and the weather are named, the clock isn't", bad.Count == 3 && bad.Any(b => b.StartsWith("W.sav:money 5 -> 6"))
            && bad.Any(b => b.StartsWith("W.sav:data.step 2 -> 3")) && bad.Any(b => b.Contains("weatherIndex")), string.Join("; ", bad));
        var too = SaveDiff.Unexplained(changed, changed);
        _check("C2 the control excuses only the weather", too.Count == 2 && too.All(b => b.Contains("also in control")), string.Join("; ", too));
        File.WriteAllText(other, "{\"money\":5}");
        bad = SaveDiff.Unexplained(SaveDiff.Folders(x, y), SaveDiff.Folders(x, y));
        _check("C2 a file that can't be read fails", bad.Count == 1 && bad[0].Contains("(unreadable)"), string.Join("; ", bad));
        Directory.Delete(root, true);
    }

    // A binary save in miniature: one object with a number, a clock, a second number and a text.
    private static byte[] Save(int money, float timeOfDay, int weather, string data)
    {
        var bytes = new MemoryStream();
        var w = new BinaryWriter(bytes);
        w.Write((byte)0);
        w.Write(1);
        w.Write(-1);
        w.Write(1);
        w.Write(0);
        w.Write((byte)12);
        w.Write(2);
        w.Write("Game");
        w.Write((byte)5);
        w.Write(1);
        w.Write("World");
        w.Write(4);
        foreach (var name in new[] { "money", "timeOfDay", "weatherIndex", "data" }) w.Write(name);
        foreach (var kind in new byte[] { 0, 0, 0, 1 }) w.Write(kind);
        foreach (var primitive in new byte[] { 8, 11, 8 }) w.Write(primitive);
        w.Write(2);
        w.Write(money);
        w.Write(timeOfDay);
        w.Write(weather);
        w.Write((byte)6);
        w.Write(3);
        w.Write(data);
        w.Write((byte)11);
        return bytes.ToArray();
    }
}
