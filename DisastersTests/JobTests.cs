using System;
using System.Collections.Generic;
using System.Linq;
using Disasters;

/// <summary>Tornados during jobs (B301 to B305): which jobs, what they take in each, and goods left out of reach.</summary>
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

    private static void Watch()
    {
        // On the road, up for ten seconds, then at rest somewhere for a minute; when it is put back, or -1.
        double PutBack(CargoLook end, bool tornado = true, Func<CargoWatch, CargoLook, CargoLook> change = null)
        {
            var watch = new CargoWatch();
            for (double now = 0; now < 80; now += 0.25)
            {
                var look = now < 5 ? new CargoLook { At = new V3(1, 20, 2), Supported = true, OverGround = 0.5 }
                         : now < 15 ? new CargoLook { At = new V3(30, 60, 2), Speed = 30, OverGround = 40 } : end;
                look.Now = now;
                look.Tornado = tornado && now < 20;
                if (change != null) look = change(watch, look);
                if (!watch.Look(look)) continue;
                bool home = watch.Home.X == 1 && watch.Home.Y == 20;
                return home ? now : -2;
            }
            return -1;
        }
        void Is(string what, double got, bool back) => _check($"B305 {what}: {(back ? "put back" : "stays")}", back ? got >= 15 && got < 25 : got == -1, $"{got:F1} s");
        var roof = new CargoLook { At = new V3(50, 40, 2), Supported = true, OverGround = 15 };
        Is("on a roof", PutBack(roof), true);
        Is("in a tree", PutBack(new CargoLook { At = new V3(50, 30, 2), OverGround = 6 }), true);
        Is("under the ground", PutBack(new CargoLook { At = new V3(50, 5, 2), Supported = true, OverGround = -10 }), true);
        Is("falling out of the world", PutBack(new CargoLook { At = new V3(50, -80, 2), Speed = 50, OverGround = -90 }), true);
        Is("behind the wall", PutBack(new CargoLook { At = new V3(1600, 6, 2), Supported = true, OverGround = 0.5, OutsideWalls = true }), true);
        Is("on a road", PutBack(new CargoLook { At = new V3(50, 20, 2), Supported = true, OverGround = 0.5 }), false);
        var near = roof;
        near.PlayerNear = true;
        Is("on a roof with a player there", PutBack(near), false);
        var inside = roof;
        inside.InVehicle = true;
        Is("in a helicopter on a roof", PutBack(inside), false);
        Is("carried to a roof by a player", PutBack(roof, change: (w, l) => { l.Grabbed = l.Now >= 14 && l.Now < 16; return l; }), false);
        Is("on a roof without a tornado", PutBack(roof, tornado: false), false);
        var waits = new CargoWatch();
        waits.Look(new CargoLook { Now = 0, Supported = true, Tornado = true });
        waits.Look(new CargoLook { Now = 1, OverGround = 40, Speed = 20, Tornado = true });
        _check("B305 the end of the last tornado waits for it, not for ever", waits.Waits(2) && waits.Waits(20) && !waits.Waits(22), "");
    }
}
