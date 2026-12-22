using System.Collections.Generic;

namespace Disasters
{
    /// <summary>What the tornado makes of one object: it takes it as one of the first three, or leaves it for the reason
    /// named.</summary>
    internal enum Verdict
    {
        Prop, Car, Traffic,
        Player, NotLoose, Fixed, Ride, Person, Puzzle, Precious, Occupied, Locked, Job, Held, Protected, Attached, UnknownScript,
    }

    /// <summary>The facts about one object that the rules judge.</summary>
    internal sealed class ObjectFacts
    {
        /// <summary>It belongs to a WorldDynamicObject, and its main body moves.</summary>
        internal bool HasOwner = true, Kinematic;
        internal bool Vehicle, Occupied, Locked, Traffic;
        /// <summary>Some local player is on a job.</summary>
        internal bool AnyJob;
        internal bool Grabbed, SceneChangeAllowed = true;
        /// <summary>A joint of its own to the world, a fixed body or another object; a joint on another thing holding it;
        /// a player's hand holding it.</summary>
        internal bool JointOut, JointIn, HeldByPlayer;
        /// <summary>Script names, base classes included: on it and above it, and on it and below it.</summary>
        internal ICollection<string> Above = new string[0], Below = new string[0];
        /// <summary>The scripts' own names on it and below it.</summary>
        internal ICollection<string> Own = new string[0];
    }

    /// <summary>Which objects a tornado may take. Nothing may be lost for good or reach a save, so a loose thing is taken only
    /// when every script on it is known.</summary>
    internal static class CatchRules
    {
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
                { "PuzzleKeyOrb", (Verdict.Puzzle, true, false) },
                { "PuzzleFallingFloorDynamic", (Verdict.Puzzle, true, false) },
                { "Wire", (Verdict.Puzzle, true, false) },
                { "ToxicBarrel", (Verdict.Puzzle, true, false) },
                { "PortableHosePipe", (Verdict.Puzzle, true, false) },
                // Money, finds, fish and mission items: gone for good if they're lost.
                { "MoneyBag", (Verdict.Precious, true, true) },
                { "MuseumArtifact", (Verdict.Precious, true, true) },
                { "FishingFish", (Verdict.Precious, true, true) },
                { "FishPenFish", (Verdict.Precious, true, true) },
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
            "Umbrella", "PlayImpactOnMove", "PlayImpactOnGrab", "DynamicObjectImpactMovementSound", "RespawnPropWhenDestroyed",
        };

        internal static bool Takes(Verdict v) => v == Verdict.Prop || v == Verdict.Car || v == Verdict.Traffic;

        /// <summary>A reason that lasts: what the thing is, not what is happening to it.</summary>
        internal static bool Lasting(Verdict v) => v == Verdict.Ride || v == Verdict.Person || v == Verdict.Puzzle
            || v == Verdict.Precious || v == Verdict.UnknownScript || v == Verdict.Player;

        /// <summary>The verdict, the roof aside (it costs a ray, so it is asked last and elsewhere).</summary>
        internal static Verdict Judge(ObjectFacts f)
        {
            foreach (var name in f.Above)
                if (Skip.TryGetValue(name, out var rule)) return rule.Why;
            if (!f.HasOwner) return Verdict.NotLoose;
            if (f.Kinematic) return Verdict.Fixed;
            foreach (var name in f.Below)
                if (Skip.TryGetValue(name, out var rule) && (f.Vehicle ? rule.Vehicles : rule.Below)) return rule.Why;
            if (f.Vehicle)
            {
                if (f.Occupied || f.HeldByPlayer) return Verdict.Occupied;
                if (f.Locked) return Verdict.Locked;
                if (f.Traffic) return Verdict.Traffic;
                return f.AnyJob ? Verdict.Job : Verdict.Car;
            }
            if (f.Grabbed || f.HeldByPlayer) return Verdict.Held;
            if (f.AnyJob) return Verdict.Job;
            if (!f.SceneChangeAllowed) return Verdict.Protected;
            if (f.JointOut || f.JointIn) return Verdict.Attached;
            foreach (var name in f.Own)
                if (!Allowed.Contains(name)) return Verdict.UnknownScript;
            return Verdict.Prop;
        }
    }
}
