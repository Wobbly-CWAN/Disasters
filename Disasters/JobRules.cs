using System.Collections.Generic;

namespace Disasters
{
    /// <summary>What a tornado may do while someone is on a job, from the freest to the strictest.</summary>
    internal enum JobKind
    {
        /// <summary>Nobody is on one.</summary>
        None,
        /// <summary>As in free roam, and the goods fly too.</summary>
        Good,
        /// <summary>As in free roam, but every loose thing stays: the job needs all of its own.</summary>
        Partly,
        /// <summary>None comes by itself; a summoned one takes only traffic and players.</summary>
        Alone,
    }

    /// <summary>What decides about one job.</summary>
    internal struct JobFacts
    {
        /// <summary>The job's own script name.</summary>
        internal string Name;
        /// <summary>The setting "Tornados during jobs".</summary>
        internal bool Allowed;
        /// <summary>It ends by itself when its time is up; the player may leave it; a story task waits for it.</summary>
        internal bool Timed, MayQuit, Story;
    }

    /// <summary>Which jobs go together with tornados. A job that isn't named here is left alone.</summary>
    internal static class JobRules
    {
        internal static readonly Dictionary<string, JobKind> Kinds = new Dictionary<string, JobKind>
        {
            // One lost item fails these, or their time runs out; the next one brings new goods.
            { "PizzaDeliveryJobMission", JobKind.Good },
            { "UFOPizzaDeliveryJobMission", JobKind.Good },
            { "HospitalDeliveryJobMission", JobKind.Good },
            { "HospitalDeliveryAirRescueJobMission", JobKind.Good },
            { "JellyDeliveryJobMission", JobKind.Good },
            { "FurnitureDeliveryJobMission", JobKind.Good },
            // A wrecked or sunk vehicle, or a driver who gets out, fails these.
            { "TaxiJobMission", JobKind.Good },
            { "RaceJobMission", JobKind.Good },
            // Nothing loose is needed.
            { "FireFighterJobMission", JobKind.Good },
            { "FarmPlowingJobMission", JobKind.Good },
            { "FarmSeedingJobMission", JobKind.Good },
            // Many things to bring in, and one lost can't be made up for.
            { "GarbageJobMission", JobKind.Partly },
            { "FarmHarvestingJobMission", JobKind.Partly },
            { "WoodCutterJobMission", JobKind.Partly },
            { "ConstructionBuildingJobMission", JobKind.Partly },
            { "ConstructionDestructionJobMission", JobKind.Partly },
            { "ConstructionRecycleResourcesJobMission", JobKind.Partly },
        };

        internal static JobKind Of(JobFacts job)
        {
            // Without a clock nothing ends a job that can't be finished any more.
            if (!job.Allowed || !job.Timed || !job.MayQuit || job.Story || job.Name == null) return JobKind.Alone;
            return Kinds.TryGetValue(job.Name, out var kind) ? kind : JobKind.Alone;
        }

        /// <summary>With players on different jobs the strictest one counts for all.</summary>
        internal static JobKind Stricter(JobKind a, JobKind b) => a > b ? a : b;

        /// <summary>Tornados come by themselves.</summary>
        internal static bool Comes(JobKind kind) => kind != JobKind.Alone;

        /// <summary>What the summon buttons say, or null for their own text.</summary>
        internal static string Help(JobKind kind) =>
            kind == JobKind.Alone ? "On this job: only traffic and players"
            : kind == JobKind.Partly ? "On this job: vehicles and players, loose things stay" : null;
    }

    /// <summary>One look at something a delivery job wants delivered.</summary>
    internal struct CargoLook
    {
        internal double Now;
        internal V3 At;
        internal double Speed;
        /// <summary>Something solid is close below, or below the vehicle it lies in.</summary>
        internal bool Supported, InVehicle;
        /// <summary>A player holds it, or is near enough to fetch it.</summary>
        internal bool Grabbed, PlayerNear;
        /// <summary>How far it is over the island's ground; negative under it. NaN when there is none.</summary>
        internal double OverGround;
        internal bool OutsideWalls;
        /// <summary>A tornado can move things now.</summary>
        internal bool Tornado;
    }

    /// <summary>Follows one of a job's goods. What a tornado leaves where nobody gets to goes back to where it was; what falls
    /// in the sea is the game's: it takes the thing away and fails the job.</summary>
    internal sealed class CargoWatch
    {
        internal const double RestFor = 4, Still = 0.5, HighUp = 3, Under = -3, FarDown = -30, Near = 12, GiveUp = 20;

        /// <summary>Where it last was before a tornado had it.</summary>
        internal V3 Home;
        internal bool HasHome;
        /// <summary>A tornado has had it off the ground, and it hasn't come back to anyone yet.</summary>
        internal bool Flew;
        private double _restsFrom = double.NaN, _until;

        /// <summary>Still to be looked after, also when the last tornado is gone.</summary>
        internal bool Waits(double now) => Flew && now < _until;

        /// <summary>True when it must be put back to <see cref="Home"/>.</summary>
        internal bool Look(CargoLook look)
        {
            if (look.Tornado) _until = look.Now + GiveUp;
            if (look.Grabbed) Flew = false;
            else if (look.Tornado && !look.Supported && HasHome) Flew = true;
            if (!Flew)
            {
                _restsFrom = double.NaN;
                if (!HasHome || (look.Supported && !look.OutsideWalls)) { Home = look.At; HasHome = true; }
                return false;
            }
            // Falling out of the world: it never comes to rest.
            if (look.OverGround < FarDown) return Back();
            if (look.Speed > Still) { _restsFrom = double.NaN; return false; }
            if (double.IsNaN(_restsFrom)) _restsFrom = look.Now;
            if (look.Now - _restsFrom < RestFor) return false;
            bool high = look.OverGround > HighUp && !look.InVehicle, under = look.OverGround < Under;
            if (look.OutsideWalls || ((high || under) && !look.PlayerNear)) return Back();
            // Down where a player gets to it.
            if (look.Supported && !high && !under) Flew = false;
            return false;
        }

        private bool Back()
        {
            Flew = false;
            _restsFrom = double.NaN;
            return true;
        }
    }
}
