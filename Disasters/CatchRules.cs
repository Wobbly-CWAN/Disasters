using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Disasters
{
    /// <summary>What the tornado makes of one object: it takes it as one of the first three, or leaves it for the reason
    /// named.</summary>
    internal enum Verdict
    {
        Prop, Car, Traffic,
        /// <summary>A road vehicle, boat, plane or helicopter with someone in it.</summary>
        Driven,
        Player, NotLoose, Fixed, Ride, Person, Puzzle, Precious, Occupied, Locked, Job, Held, Protected, Attached,
        /// <summary>A job's goods in or on a vehicle: that carries them.</summary>
        Carried,
        UnknownScript, UnknownProp,
        /// <summary>Another mod holds it.</summary>
        Claimed,
    }

    /// <summary>The facts about one object that the rules judge.</summary>
    internal sealed class ObjectFacts
    {
        /// <summary>It belongs to a WorldDynamicObject, and its main body moves.</summary>
        internal bool HasOwner = true, Kinematic;
        /// <summary>The object's name in the world.</summary>
        internal string Name = "";
        /// <summary>The world came with it, or it is our swap of one that did.</summary>
        internal bool WorldsOwn = true;
        internal bool Vehicle, Occupied, Locked, Traffic;
        /// <summary>Another mod holds it.</summary>
        internal bool Claimed;
        /// <summary>The strictest of the jobs the players are on.</summary>
        internal JobKind Job;
        /// <summary>A delivery job wants it delivered; it lies in or on a vehicle.</summary>
        internal bool Goods, InVehicle;
        internal bool Grabbed, SceneChangeAllowed = true;
        /// <summary>The Cheats Menu's "No knockout" is on.</summary>
        internal bool NoKnockout;
        /// <summary>A joint of its own to the world, a fixed body or another object; a joint on another thing holding it;
        /// a player's hand holding it.</summary>
        internal bool JointOut, JointIn, HeldByPlayer;
        /// <summary>Script names, base classes included: on it and above it, and on it and below it.</summary>
        internal ICollection<string> Above = new string[0], Below = new string[0];
        /// <summary>The scripts' own names on it and below it.</summary>
        internal ICollection<string> Own = new string[0];
    }

    /// <summary>Which objects a tornado may take. Nothing may be lost for good or reach a save, so a loose thing is taken only
    /// when every script on it is known and its name is on the list of
    /// harmless things: many mission items carry nothing but the scripts of any loose prop (review C1).</summary>
    internal static class CatchRules
    {
        /// <summary>A thing this far under the sea's surface is the sea's.</summary>
        internal static bool Sunk(double surface, double y) => surface - y > 1.5;

        /// <summary>Whether a boat that was let go floats again: its middle under a metre over the water, and not rising
        /// faster than the water under it by 1 m/s.</summary>
        /// <param name="water">The water's height under it now.</param>
        /// <param name="before">The same a step ago, where the boat was then.</param>
        internal static bool AfloatAgain(double y, double rising, double water, double before, double step) =>
            y < water + 1 && rising - (water - before) / step < 1;

        /// <summary>Scripts that leave an object alone. <c>Below</c>: also counts on a child of a loose thing;
        /// <c>Vehicles</c>: also counts on a child of a vehicle. Above the object it always counts.</summary>
        internal static readonly Dictionary<string, (Verdict Why, bool Below, bool Vehicles)> Skip =
            new Dictionary<string, (Verdict, bool, bool)>
            {
                { "PlayerCharacter", (Verdict.Player, true, false) },
                { "RagdollPart", (Verdict.Player, true, false) },
                { "PlayerNPCController", (Verdict.Person, true, false) },
                { "AnimalAi", (Verdict.Person, true, false) },
                { "PlayerTrain", (Verdict.Ride, false, false) },
                { "PlayerTrainCart", (Verdict.Ride, false, false) },
                { "PlayerBumperCar", (Verdict.Ride, false, false) },
                { "PlayerBumperBoat", (Verdict.Ride, false, false) },
                { "PlayerBobSled", (Verdict.Ride, false, false) },
                { "PlayerFrog", (Verdict.Ride, false, false) },
                // Flown for the weather job, and it is a helicopter to the game.
                { "PlayerWeatherDrone", (Verdict.Ride, true, true) },
                { "PuzzleKeyOrb", (Verdict.Puzzle, true, false) },
                { "PuzzleFallingFloorDynamic", (Verdict.Puzzle, true, false) },
                { "Wire", (Verdict.Puzzle, true, false) },
                { "ToxicBarrel", (Verdict.Puzzle, true, false) },
                { "PortableHosePipe", (Verdict.Puzzle, true, false) },
                // Money, finds, fish and mission items: gone for good if they're lost.
                { "MoneyBag", (Verdict.Precious, true, true) },
                { "MuseumArtifact", (Verdict.Precious, true, true) },
                { "FishingFish", (Verdict.Precious, true, true) },
                { "LabFish", (Verdict.Precious, true, true) },
                // Keys and mission items are matched by these; vehicles carry them as a matter of course.
                { "GUIDComponent", (Verdict.Precious, true, false) },
                { "HandTool", (Verdict.Precious, true, false) },
                { "Bomb", (Verdict.Precious, true, false) },
            };

        /// <summary>The only scripts a loose thing may carry and still be taken.</summary>
        internal static readonly HashSet<string> Allowed = new HashSet<string>
        {
            "DynamicObject", "DestructableDynamicObject", "WorldDynamicObject", "HawkTransformSync", "ToolChunkSorter", "GrabStat",
            "VanishComponent", "WobblySurfaceMaterial", "Food", "PropColour", "PropColourSelection", "BaseParticle", "WaterObject",
            "Umbrella", "PlayImpactOnMove", "PlayImpactOnGrab", "DynamicObjectImpactMovementSound", "PlaySoundOnMove",
            "Trampoline", "CollisionEvent", "ProcessLodGroupFade", "ActionEnterExitInteract", "PlayerSeat", "FloatyDuck",
            "OverrideRagdollHandJointConnectedMassScale",
            // Added by the game to what it spawns, and to colliders that enter its triggers.
            "AddressablesReleaseHandleOnDestroy", "ColliderTriggerEventHandle",
        };

        private const string Id = "GUIDComponent";
        // Shops sell these, and a bought one looks like the world's own.
        private static readonly HashSet<string> Bought =
            new HashSet<string> { "Garden Gnome", "Floaty_Crocodile", "Lawn Flamingo Broken", "Prop_Fridge" };

        /// <summary>The loose things known to be harmless to throw about, by their plain name. Anything not here stays on the
        /// ground: the game finds many mission items by their prefab alone. The player paid for PropShop_ things.</summary>
        private static readonly HashSet<string> Harmless = new HashSet<string>(new[]
        {
            // Signs.
            "30mph_Dynamic", "50mph_Dynamic", "Danger Sign Dynamic", "DangerDynamic", "Sign_WreckingBall_Dynamic",
            "Blue Sky Avenue Dynamic", "Blueberry Street Dynamic", "Bready Way Dynamic", "Cupcake Av Dynamic",
            "Disaster Drive Dynamic",
            "Electric Avenue Dynamic", "Excitement Avenue Dynamic", "Greenlight Avenue Dynamic", "Grove Street Dynamic",
            "Halfway Road Dynamic",
            "Highrise Road Dynamic", "Jelly Road Dynamic", "Knowledge Street Dynamic", "LeafyLane Dynamic",
            "Main Street Dynamic",
            "Quickbits Street Dynamic", "Sandy Street Dynamic", "Seaside Street Dynamic", "Slippery Street Dynamic",
            // Street and building site.
            "Barrel", "Crate", "Pallet", "GasBottle", "BrickStack_Dynamic", "Bricks_1_Dynamic", "Bricks_2_Dynamic",
            "FenceSection_Dynamic",
            "Fence_BuildingSite_Dynamic", "Fence_BuildingSite_HardHat_Dynamic", "Fence_BuildingSite_WhithSign_Dynamic",
            "Trash Can", "ToolBox", "Trampoline", "Picnicbench", "picnicbench", "WireFence_Dynamic",
            // Garden and beach.
            "Patio Chair", "Patio Table", "Chair", "Chair_BeachHut", "DirectorsChair", "Garden Gnome", "Lawn Flamingo Broken",
            "LobsterCage", "PoolNoodle", "SurfBoard", "Table_BeachHut", "WickerBasket", "Golf Bag", "Floaty_Duck",
            "Floaty_Bed", "Floaty_Crocodile", "RubberDucky", "RubberDucky_Giant", "RubberDucky_Huge", "RubberDucky_Large",
            "RubberDucky_Mid",
            "RubberDucky_Small", "Cow_Dynamic",
            // Furniture and household things.
            "AmericanFridge", "Christmas_Present", "Grannys Sofa", "Horse on stick", "JellyChair", "JellySofa", "Rocking horse",
            "Prop_Beachseat", "Prop_Big_Chair", "Prop_Big_Chair_03_Dynamic", "Prop_Big_Clock", "Prop_Chair",
            "Prop_Chest", "Prop_Couch",
            "Prop_Couch_02_Dynamic", "Prop_Cupboard", "Prop_Cushion", "Prop_Desk_Chair", "Prop_Draw", "Prop_Dryer",
            "Prop_Foot_Rest", "Prop_Fridge",
            "Prop_FruitBowl", "Prop_Joystick", "Prop_Lamp", "Prop_Microwave", "Prop_Oven_Blue", "Prop_Oven_Grey",
            "Prop_Oven_White",
            "Prop_Shelf_07_Dynamic", "Prop_Small_Table", "Prop_Speaker", "Prop_Table", "Prop_Tv", "Prop_Umbrella",
            "Prop_Washing_Machine",
            "SI_Food_Bakery_Cake", "SI_Food_Hamburger", "SI_Prop_Bench", "SI_Prop_CarboardBox", "SI_Prop_Chair",
            "SI_Prop_FastfoodTray",
            "SI_Prop_FireExtinguisher", "SI_Prop_HighChair", "SI_Prop_Instrument_Guitar", "SI_Prop_Instrument_Keyboard",
            "SI_Prop_Ladder",
            "SI_Prop_ShelfItem", "SI_Prop_Shoe_Box", "SI_Prop_SignCaution", "SI_Prop_Stereo", "SI_Prop_Toy_Alien",
            "SI_Prop_Toy_Banana",
            "SI_Prop_Toy_Bear", "SI_Prop_Toy_Cat", "SI_Prop_Toy_Caterpillar", "SI_Prop_Toy_Chick", "SI_Prop_Toy_Dog",
            "SI_Prop_Toy_Lamb",
            "SI_Prop_Toy_Pig", "SI_Prop_Toy_Rabbit", "SI_Prop_Toy_Turtle",
        }.Select(Plain));

        /// <summary>A prefab's name without what copying adds: "(Clone)", " (2)", "_1" and ".001".</summary>
        internal static string Plain(string name)
        {
            name = name.Replace("(Clone)", "");
            string was;
            do
            {
                was = name;
                name = Regex.Replace(name.TrimEnd(), @"( \(\d+\)|_\d+|\.\d+)$", "");
            }
            while (name != was);
            return name.Trim();
        }

        internal static bool Takes(Verdict v) =>
            v == Verdict.Prop || v == Verdict.Car || v == Verdict.Traffic || v == Verdict.Driven;

        /// <summary>A player hangs on to it. A seat holds its sitter to the vehicle with a joint as well, which only
        /// counts while nobody is counted as aboard.</summary>
        internal static bool PlayerHolds(bool byHand, bool bySeat, bool occupiedVehicle) => byHand || (bySeat && !occupiedVehicle);

        /// <summary>A reason that lasts: what the thing is, not what is happening to it.</summary>
        internal static bool Lasting(Verdict v) => v == Verdict.Ride || v == Verdict.Person || v == Verdict.Puzzle
            || v == Verdict.Precious || v == Verdict.UnknownScript || v == Verdict.UnknownProp
            || v == Verdict.Player;

        /// <summary>The verdict, the roof aside (it costs a ray, so it is asked last and elsewhere).</summary>
        internal static Verdict Judge(ObjectFacts f)
        {
            foreach (var name in f.Above)
                // GetComponentsInParent includes the object itself, and every vehicle has its own GUIDComponent.
                if (Skip.TryGetValue(name, out var rule) && !(f.Vehicle && name == Id))
                    return rule.Why;
            if (!f.HasOwner) return Verdict.NotLoose;
            if (f.Kinematic) return Verdict.Fixed;
            if (f.Claimed) return Verdict.Claimed;
            foreach (var name in f.Below)
                if (Skip.TryGetValue(name, out var rule) && (f.Vehicle ? rule.Vehicles : rule.Below)) return rule.Why;
            if (f.Vehicle)
            {
                // Not a balloon, a UFO, a space ship, a hovercraft or a ball to ride in.
                if (!f.Above.Contains("PlayerVehicleRoad") && !f.Above.Contains("PlayerVehicleSea")
                    && !f.Above.Contains("PlayerPlane") && !f.Above.Contains("PlayerHelicopter")) return Verdict.Ride;
                if (f.HeldByPlayer) return Verdict.Occupied;
                if (f.Occupied)
                {
                    if (f.Job == JobKind.Alone) return Verdict.Job;
                    if (f.Locked) return Verdict.Locked;
                    return f.NoKnockout ? Verdict.Occupied : Verdict.Driven;
                }
                if (f.Locked) return Verdict.Locked;
                if (f.Traffic) return Verdict.Traffic;
                return f.Job == JobKind.Alone ? Verdict.Job : Verdict.Car;
            }
            if (f.Grabbed || f.HeldByPlayer) return Verdict.Held;
            if (f.Job > JobKind.Good) return Verdict.Job;
            // The game keeps a job's goods out of its chunks, and only the job itself knows their names.
            if (f.Goods) return f.JointOut || f.JointIn ? Verdict.Attached : f.InVehicle ? Verdict.Carried : Verdict.Prop;
            if (!f.SceneChangeAllowed) return Verdict.Protected;
            if (f.JointOut || f.JointIn) return Verdict.Attached;
            foreach (var name in f.Own)
                if (!Allowed.Contains(name)) return Verdict.UnknownScript;
            if (!Harmless.Contains(Plain(f.Name))) return Verdict.UnknownProp;
            if (Bought.Contains(Plain(f.Name)) && !f.WorldsOwn) return Verdict.Precious;
            return Verdict.Prop;
        }
    }
}
