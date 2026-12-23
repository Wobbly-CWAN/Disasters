using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

/// <summary>Tornados during jobs (B301 to B311): which jobs, what they take in each, and that each still ends, with
/// its clock or without, wherever a tornado leaves what it needs.</summary>
internal static class JobTests
{
    private static Action<string, bool, string> _check;

    internal static void Run(Action<string, bool, string> check)
    {
        _check = check;
        Which();
        Takes();
        Watch();
    }

    private static JobKind Of(string name, bool allowed = true, bool timed = true, bool quit = true, bool story = false) =>
        JobRules.Of(new JobFacts { Name = name, Allowed = allowed, Timed = timed, MayQuit = quit, Story = story });

    // Every job class of the game's 1.2 code, abstract ones aside.
    private static readonly string[] Good =
    {
        "PizzaDeliveryJobMission", "UFOPizzaDeliveryJobMission", "HospitalDeliveryJobMission", "HospitalDeliveryAirRescueJobMission",
        "JellyDeliveryJobMission", "FurnitureDeliveryJobMission", "TaxiJobMission", "RaceJobMission", "FireFighterJobMission",
        "FarmPlowingJobMission", "FarmSeedingJobMission",
    };
    private static readonly string[] Partly =
    {
        "GarbageJobMission", "FarmHarvestingJobMission", "WoodCutterJobMission", "ConstructionBuildingJobMission",
        "ConstructionDestructionJobMission", "ConstructionRecycleResourcesJobMission",
    };
    private static readonly string[] Alone =
    {
        "ArtStudioJobMission", "BurgerJobMission", "DiscoJobMission", "FishingJobMission", "IceCreamJobMission", "MinerJobMission", "NewsRoundJobMission",
        "PowerPlantJobMission", "QuizMasterJobMission", "ScienceMachineJobMission", "TreasureJobMission", "WeatherResearchJobMission",
        "DeliveryJobMission", "SomethingNewJobMission", null,
    };

    private static void Which()
    {
        foreach (var (names, want) in new[] { (Good, JobKind.Good), (Partly, JobKind.Partly), (Alone, JobKind.Alone) })
            foreach (var name in names)
            {
                _check($"B301 {name ?? "a job without a name"} is {want}", Of(name) == want, Of(name).ToString());
                _check($"B302 {name ?? "a job without a name"}: alone when off, without a clock, for a story, or when it can't be left",
                       new[] { Of(name, allowed: false), Of(name, timed: false), Of(name, quit: false), Of(name, story: true) }.All(k => k == JobKind.Alone), "");
            }
        _check("B301 every job in the table is tested", JobRules.Kinds.Count == Good.Length + Partly.Length, $"{JobRules.Kinds.Count}");
        var all = new[] { JobKind.None, JobKind.Good, JobKind.Partly, JobKind.Alone };
        _check("B303 the strictest job counts", all.All(a => all.All(b => JobRules.Stricter(a, b) == (JobKind)Math.Max((int)a, (int)b))), "");
        _check("B303 only a job left alone keeps them away", all.All(k => JobRules.Comes(k) == (k != JobKind.Alone)), "");
        _check("B303 the buttons say what it takes", JobRules.Help(JobKind.None) == null && JobRules.Help(JobKind.Good) == null
               && JobRules.Help(JobKind.Partly) != null && JobRules.Help(JobKind.Alone) != null, "");
    }

    private static void Takes()
    {
        var road = new[] { "PlayerVehicleRoad", "PlayerVehicle" };
        ObjectFacts Car(JobKind job, bool driven) => new ObjectFacts { Vehicle = true, Above = road, Job = job, Occupied = driven };
        // The scripts of the game's own prefabs, none of them on the harmless list.
        ObjectFacts Goods(string name, JobKind job, params string[] scripts) => new ObjectFacts
        {
            Name = name, Job = job, Goods = true, SceneChangeAllowed = false, Own = scripts.Concat(new[] { "GrabStat", "WorldIcon", "MinimapIcon" }).ToArray(), Below = scripts,
        };
        var kinds = new[]
        {
            ("a pizza", "PizzaBox(Clone)", new[] { "DynamicObject", "Food", "NetworkPrefab", "VanishComponent", "WorldDynamicObject" }),
            ("a patient", "StrecherNPC(Clone)", new[] { "AnimatorCullingGroup", "CharacterCustomize", "CharacterNPCRandomClothes", "DynamicObject", "WorldDynamicObject" }),
            ("jelly", "Jelly(Clone)", new[] { "DynamicObject", "DynamicObjectBone", "Food", "WorldDynamicObject" }),
            ("a couch", "Prop_Couch_09(Clone)", new[] { "DynamicObject", "NetworkPrefab", "WorldDynamicObject" }),
        };
        void Is(string what, ObjectFacts facts, Verdict want)
        {
            var got = CatchRules.Judge(facts);
            _check($"B304 {what}: {want}", got == want, got.ToString());
        }
        foreach (var (what, name, scripts) in kinds)
        {
            Is(what + " to deliver flies", Goods(name, JobKind.Good, scripts), Verdict.Prop);
            Is(what + " stays while a friend is on a stricter job", Goods(name, JobKind.Partly, scripts), Verdict.Job);
            Is(what + " stays with the setting off", Goods(name, JobKind.Alone, scripts), Verdict.Job);
            var inside = Goods(name, JobKind.Good, scripts);
            inside.InVehicle = true;
            Is(what + " in a car goes with the car", inside, Verdict.Carried);
            var inHand = Goods(name, JobKind.Good, scripts);
            inHand.Grabbed = true;
            Is(what + " in someone's hands", inHand, Verdict.Held);
        }
        foreach (var kind in new[] { JobKind.None, JobKind.Good, JobKind.Partly })
        {
            Is($"a driven car, job {kind}", Car(kind, true), Verdict.Driven);
            Is($"a parked car, job {kind}", Car(kind, false), Verdict.Car);
        }
        Is("a driven car on a job left alone", Car(JobKind.Alone, true), Verdict.Job);
        Is("a parked car on a job left alone", Car(JobKind.Alone, false), Verdict.Job);
        ObjectFacts Barrel(JobKind job) => new ObjectFacts { Name = "Barrel (1)", Job = job };
        Is("a barrel during a delivery", Barrel(JobKind.Good), Verdict.Prop);
        Is("a barrel during garbage collection", Barrel(JobKind.Partly), Verdict.Job);
        Is("bricks of the recycling job", new ObjectFacts { Name = "Bricks_1_Dynamic(Clone)", Job = JobKind.Partly }, Verdict.Job);
    }

    private const double Up = 5, Down = 15, Gone = 20;

    private struct Outcome { internal Fetch What; internal double At; internal bool Home, Waits; }

    // On the road, up for ten seconds, then somewhere for two minutes. What was asked for first and when, and whether the watch
    // still waits at the end.
    private static Outcome Follow(JobLook end, bool tornado = true, bool rescue = false, double within = 3, bool holds = true, bool home = true,
                                  Func<double, JobLook, JobLook> change = null)
    {
        var watch = new JobWatch(within, rescue);
        var got = new Outcome { What = Fetch.Leave, At = -1 };
        bool back = false;
        for (double now = 0; now < 140; now += 0.25)
        {
            var look = back && holds ? new JobLook { At = watch.Home, Supported = true, OverGround = 0.5 } : now < Up ? new JobLook { At = new V3(1, 20, 2), Supported = home, OverGround = 0.5 }
                     : now < Down ? new JobLook { At = new V3(30 + now * 20, 60, 2), Speed = 30, OverGround = 40, Held = tornado } : end;
            look.Now = now;
            look.Tornado = tornado && now < Gone;
            if (change != null && !(back && holds)) look = change(now, look);
            var what = watch.Look(look);
            if (what == Fetch.Leave) continue;
            if (got.What == Fetch.Leave) got = new Outcome { What = what, At = now, Home = watch.Home.X == 1 && watch.Home.Y == 20 };
            if (what == Fetch.Lost) { got.What = what; got.At = now; watch.GiveUp(); break; }
            watch.Returned(now);
            back = true;
        }
        got.Waits = watch.Flew;
        return got;
    }

    private static JobLook Lies(double x, double y, double over, bool solid = true) => new JobLook { At = new V3(x, y, 2), Supported = solid, OverGround = over };

    private static void Watch()
    {
        void Back(string what, Outcome got, double from = Down + 20, double to = Down + 22) =>
            _check($"B305 {what}: put back", got.What == Fetch.Back && got.Home && got.At >= from && got.At <= to, $"{got.What} at {got.At:F1} s");
        void Stays(string what, Outcome got, bool waits = false) =>
            _check($"B305 {what}: stays", got.What == Fetch.Leave && got.Waits == waits, $"{got.What} at {got.At:F1} s, waits {got.Waits}");
        var roof = Lies(50, 40, 15);
        Back("on a roof", Follow(roof));
        Back("in a tree", Follow(Lies(50, 30, 6, solid: false)));
        Back("under the ground", Follow(Lies(50, 5, -10)));
        var falling = Lies(50, -80, -90, solid: false);
        falling.Speed = 50;
        Back("falling out of the world", Follow(falling), Down, Down + 1);
        var outside = Lies(1600, 20, 0.5);
        outside.OutsideWalls = true;
        Back("behind the wall", Follow(outside));
        Back("hanging where no ground is loaded", Follow(Lies(50, 60, double.NaN, solid: false)));
        Back("on a roof where no ground is loaded", Follow(Lies(50, 40, double.NaN)));
        var shut = Lies(50, 20, 0.5);
        shut.Shut = () => true;
        Back("in a closed room", Follow(shut));
        Stays("on a road", Follow(Lies(50, 20, 0.5)));
        var bridge = roof;
        bridge.OnRoad = true;
        Stays("on a bridge", Follow(bridge));
        Stays("on a roof without a tornado", Follow(roof, tornado: false));
        var near = roof;
        near.PlayerNear = true;
        Back("on a roof with a player beside it, after a minute", Follow(near), Down + 60, Down + 62);
        var aboard = roof;
        aboard.Aboard = true;
        Back("in a car on a roof with someone in it, after a minute", Follow(aboard), Down + 60, Down + 62);
        var inHand = near;
        inHand.Carried = true;
        Stays("on a roof in a player's hands", Follow(inHand), waits: true);
        Back("on a roof, once the player has left it", Follow(roof, change: (now, l) => { l.PlayerNear = now >= Down && now < 60; return l; }), 60, 61);
        Back("shifted a little by a player and left on the roof",
             Follow(roof, change: (now, l) => { l.Carried = now >= 20 && now < 24; return l; }), Down + 20, 45);
        Stays("carried across the roofs by a player", Follow(roof, change: (now, l) =>
        {
            if (now < 20) return l;
            l.At = new V3(50 + 4 * Math.Min(now - 20, 12), 40, 2);
            l.Carried = now < 32;
            l.Speed = now < 32 ? 4 : 0;
            return l;
        }));
        Stays("held by a tornado all the time", Follow(roof, change: (now, l) => { l.Held = now >= Up; return l; }), waits: true);
        Back("thrown out of a hand just after the tornado", Follow(roof, change: (now, l) =>
        {
            if (now < 25) return new JobLook { Now = now, At = new V3(1, 20, 2), Supported = true, OverGround = 0.5, Carried = true, Tornado = now < Gone };
            if (now < 27) { l.Supported = false; l.Speed = 10; }
            return l;
        }), 45, 50);

        // A delivery's goods that float; whatever sinks the game takes away after six seconds, and the job fails.
        var sea = Lies(50, 6, 20, solid: false);
        sea.InSea = true;
        Back("floating in the sea", Follow(sea));
        Back("a bag, a plank or a tool in the sea, before it sinks", Follow(sea, rescue: true), Down + 2, Down + 4);

        // Vehicles.
        var side = Lies(50, 20, 0.5);
        side.Helpless = true;
        Back("a taxi on its side", Follow(side, within: 8));
        var driven = roof;
        driven.Driven = true;
        Back("a taxi driven to and fro on a roof", Follow(driven, within: 8, change: (now, l) =>
        {
            if (now >= Down) { l.At = new V3(50 + 3 * Math.Sin(now), 40, 2); l.Speed = 3; }
            return l;
        }));
        Stays("a taxi that drives on", Follow(driven, within: 8, change: (now, l) =>
        {
            if (now >= Down) { l.At = new V3(50 + 10 * now, 20, 2); l.Speed = 10; l.OverGround = 0.5; }
            return l;
        }));

        // The world's own vehicles for the jobs, whole but where nobody can drive them from.
        Is("a fire engine", "Vehicle_FireTruck_1", true, "PlayerVehicleRoad", "FireTruckHose");
        Is("an ambulance", "Vehicle_Ambulance (1)", true, "PlayerVehicleRoad", "PlayerVehicleAmbulance");
        Is("a garbage truck", "Vehicle_GarbageTruck", true, "GarbageTruck");
        Is("a combine harvester", "Vehicle_CombineHarvester", true, "PlayerVehicleRoad", "PlayerVehicleHarvester");
        Is("a tractor", "Vehicle_Tractor (2)", true, "PlayerVehicleRoad", "PlayerVehicleTrailerConnector");
        Is("a plow", "Vehicle_Trailer_Tractor_Plow", true, "PlayerVehicleRoad", "PlayerVehicleTrailerConnectorPart");
        Is("a furniture truck", "Vehicle_DeliveryTruck (3)", true, "PlayerVehicleRoad");
        Is("the rescue helicopter", "Vehicle_RescueHelicopter(Clone)", true, "PlayerHelicopter");
        Is("a parked car", "Vehicle_FlatBedTruck (1)", false, "PlayerVehicleRoad", "PlayerVehicleSensors");
        Is("an ice cream truck", "Vehicle_IceCream_Truck", false, "PlayerVehicleRoad");
        Is("the space ship", "Vehicle_SpaceShip_DeliveryTruck", false, "PlayerVehicle");
        void Is(string what, string name, bool want, params string[] scripts) =>
            _check($"B309 {what} {(want ? "comes back" : "stays where it lands")}", JobRules.ForWork(name, scripts) == want, name);
        var wet = Lies(50, 6, 2);
        wet.InSea = true;
        foreach (var (where, look) in new[] { ("on a roof", roof), ("in a tree", Lies(50, 30, 6, solid: false)), ("under the ground", Lies(50, 5, -10)),
                                              ("outside the walls", outside), ("on its side", side), ("in water it doesn't sink in", wet) })
        {
            Back($"a fire engine {where}, empty", Follow(look, within: 8));
            var beside = look;
            beside.PlayerNear = true;
            Back($"a fire engine {where}, a player beside it", Follow(beside, within: 8), Down + 20, Down + 62);
            var manned = look;
            manned.Driven = true;
            Back($"a fire engine {where}, its driver in it", Follow(manned, within: 8));
        }

        // Never for ever: what can't be got back ends the job, but not at the first go.
        var lost = Follow(roof, home: false);
        _check("B306 without a place to go back to the job fails", lost.What == Fetch.Lost && lost.At >= Down + 20, $"{lost.What} at {lost.At:F1} s");
        lost = Follow(falling, holds: false, change: (now, l) => { if (now >= Down) l.At = new V3(50, -80 - now, 2); return l; });
        _check("B306 back and lost again: the job fails after three times", lost.What == Fetch.Lost, $"{lost.What} at {lost.At:F1} s");
        // B315: the game's pin held it on the roof while it was put back.
        foreach (double within in new[] { 3.0, 8.0 })
        {
            var pinned = new JobWatch(within);
            int gone = 0;
            double second = -1;
            for (double now = 0; now < 90; now += 0.25)
            {
                var look = now < 5 || gone >= 2 ? Lies(1, 20, 0.5) : now < 10 ? Lies(30, 60, 40, solid: false) : roof;
                look.Now = now;
                look.Tornado = now < 12;
                if (pinned.Look(look) != Fetch.Back) continue;
                gone++;
                second = now;
                pinned.Returned(now);
            }
            _check("B315 put back but still on the roof: tried again, and home stays home", gone == 2 && second < 60 && pinned.Home.X == 1 && !pinned.Flew,
                   $"{gone} times, last at {second:F0} s, home {pinned.Home.X:F0}, waits {pinned.Flew}");
        }
        // B350: it couldn't be moved, so it stays pinned where it is; that isn't one of the three tries.
        var stays = new JobWatch();
        var tried = new List<double>();
        for (double now = 0; now < 120; now += 0.25)
        {
            var look = now < 5 || tried.Count > 6 ? Lies(1, 20, 0.5) : now < 10 ? Lies(30, 60, 40, solid: false) : roof;
            look.Now = now;
            look.Tornado = now < 12;
            var what = stays.Look(look);
            if (what == Fetch.Lost) { tried.Clear(); break; }
            if (what != Fetch.Back) continue;
            tried.Add(now);
            if (tried.Count > 6) stays.Returned(now); else stays.NotYet(now);
        }
        _check("B350 can't be moved now: asked again every five seconds until it works, never given up", tried.Count == 7 && Math.Abs(tried[6] - tried[0] - 6 * JobWatch.Again) < 0.01 && stays.Home.X == 1 && !stays.Flew,
               $"{tried.Count} times, waits {stays.Flew}");
        // B350: through the ground of a part that isn't loaded, where no height is known.
        var deep = Lies(50, 20, double.NaN, solid: false);
        deep.Speed = 40;
        var fell = Follow(deep, change: (now, l) => { l.At = new V3(50, 20 - 40 * Math.Max(0, now - Down), 2); return l; });
        _check("B350 falling where no ground is known: back before the game takes it away", fell.What == Fetch.Back && fell.At < Down + 2, $"{fell.What} at {fell.At:F1} s");
        Back("hanging pinned in a part that isn't loaded", Follow(Lies(50, 30, double.NaN, solid: false)));
        var asks = new JobWatch();
        int times = 0;
        for (double now = 0; now < 100; now += 0.25)
        {
            var look = now < 5 ? Lies(1, 20, 0.5) : now < 10 ? Lies(30, 60, 40, solid: false) : roof;
            look.Now = now;
            look.Tornado = now < 12;
            if (asks.Look(look) == Fetch.Back) times++;
        }
        _check("B306 it goes on asking until there is a place for it", times > 100 && asks.Flew, $"{times}");
        var high = new JobWatch();
        high.Look(new JobLook { Now = 0, At = new V3(9, 45, 9), Supported = true, OverGround = 30 });
        _check("B306 goods that were high up before have a home there", high.HasHome && high.Home.Y == 45, "");

        var wood = new NothingLeft();
        bool early = false;
        for (double now = 0; now < 200; now++) early |= wood.Look(now, 0);
        _check("B307 no wood left, none lost to a tornado: the game's business", !early, "");
        wood.Lost = true;
        for (double now = 200; now < 280; now++) early |= wood.Look(now, now < 210 ? 1 : 0);
        _check("B307 wood lost: not while some is left or in the saw", !early, "");
        _check("B307 wood lost and none left: the job ends", wood.Look(301, 0), "");
        Renewal();
        States();
    }

    // B310: a vehicle for the jobs that a tornado wrecked or sank stands at its place again while players are near.
    private static void Renewal()
    {
        _check("B310 wrecked in the air", Wrecked.Counts(true, false, true, true, 200), "");
        _check("B310 blown up a while after it came down", Wrecked.Counts(true, false, true, false, 20), "");
        _check("B310 wrecked by a player long after: the game's business", !Wrecked.Counts(true, false, true, false, 100), "");
        _check("B310 never near a tornado: the game's business", !Wrecked.Counts(true, false, true, false, double.PositiveInfinity), "");
        _check("B310 the game put a copy in its place: nothing is missing", !Wrecked.Counts(true, true, true, true, 0), "");
        _check("B310 any other car stays wrecked", !Wrecked.Counts(false, false, true, true, 0), "");
        _check("B310 no place known", !Wrecked.Counts(true, false, false, true, 0), "");

        double Comes(Func<double, bool> loaded, Func<double, double> tornado, out Fetch what)
        {
            var wreck = new Wrecked(10);
            for (double now = 10; now < 400; now += 0.25)
                if ((what = wreck.Look(now, loaded(now), tornado(now))) != Fetch.Leave) return now;
            what = Fetch.Leave;
            return -1;
        }
        double at = Comes(n => true, n => double.PositiveInfinity, out var got);
        _check("B310 back after half a minute", got == Fetch.Back && at == 10 + Wrecked.For, $"{got} at {at}");
        at = Comes(n => true, n => n < 90 ? 50 : 300, out got);
        _check("B310 not while a tornado is near its place", got == Fetch.Back && at == 90, $"{got} at {at}");
        at = Comes(n => n < 20, n => double.PositiveInfinity, out got);
        _check("B310 that part of the island is gone: the game brings it, no second one", got == Fetch.Lost && at == 20, $"{got} at {at}");
        var once = new Wrecked(0);
        int asked = 0;
        for (double now = 0; now < 85; now += 0.25)
            if (once.Look(now, true, 999) == Fetch.Back) { asked++; once.Asked(now); }
        _check("B310 asked for once at a time, and again when none came", asked == 2, $"{asked}");

        // Dragged along the ground by the tornado before it is lifted: its place is where it stood.
        var watch = new JobWatch(8);
        var place = new V3(1, 20, 2);
        for (double now = 0; now < 3; now += 0.25) watch.Look(new JobLook { Now = now, At = place, Supported = true, OverGround = 0.5, Tornado = true });
        for (double now = 3; now < 9; now += 0.25)
            watch.Look(new JobLook { Now = now, At = new V3(1 + 5 * (now - 3), 20, 2), Speed = 5, Supported = true, OverGround = 0.5, Held = true, Tornado = true });
        _check("B311 dragged along the ground: home is where it stood", (watch.Home - place).Length < 0.01, $"{watch.Home.X:F0}");
    }

    // B308: how each job ends for each thing a tornado can do to what it needs, with its clock running and with it stopped.
    private static void States()
    {
        const double clockAt = 130, sinks = 6;
        var sea = Lies(50, 6, 20, solid: false);
        sea.InSea = true;
        var outside = Lies(1600, 20, 0.5);
        outside.OutsideWalls = true;
        var places = new[] { ("on a roof", Lies(50, 40, 15)), ("under the ground", Lies(50, 5, -10)), ("outside the walls", outside),
                             ("in a tree", Lies(50, 30, 6, solid: false)), ("in the sea", sea), ("on a road", Lies(50, 20, 0.5)) };
        foreach (var name in Good.Concat(Partly))
        {
            bool delivery = name.Contains("Delivery"), own = name == "TaxiJobMission" || name == "RaceJobMission", partly = Partly.Contains(name);
            // Fire, plowing and seeding: nothing of theirs moves, and any vehicle of the kind will do.
            if (!delivery && !own && !partly) continue;
            foreach (var (where, look) in places)
                foreach (bool clock in new[] { true, false })
                {
                    var got = Follow(look, rescue: partly, within: own ? 8 : 3);
                    // The game takes away what is in deep water that long, and with it goes a delivery, a taxi job or a race.
                    double gone = look.InSea ? Down + sinks : double.PositiveInfinity;
                    string how = got.What == Fetch.Back && got.At < gone ? "goes on" : gone < clockAt ? partly ? "stuck" : "fails"
                               : got.What == Fetch.Leave && !got.Waits ? "goes on" : clock ? "late" : "stuck";
                    string want = look.InSea && !partly ? "fails" : "goes on";
                    _check($"B308 {name}, its {(own ? "vehicle" : "goods")} {where}, clock {(clock ? "running" : "stopped")}: {want}", how == want,
                           $"{how}, {got.What} at {got.At:F1} s");
                }
        }
    }
}
