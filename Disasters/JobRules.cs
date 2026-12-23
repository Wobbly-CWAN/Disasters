using System;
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

        // Fire engine, ambulance, garbage truck, combine harvester, tractor, and what it pulls.
        private static readonly HashSet<string> WorkScripts = new HashSet<string>
        {
            "FireTruckHose", "PlayerVehicleAmbulance", "GarbageTruck", "PlayerVehicleHarvester", "PlayerVehicleTrailerConnector", "PlayerVehicleTrailerConnectorPart",
        };

        /// <summary>A vehicle that stands in the world for the jobs: the next one needs it too. Every other parked car stays
        /// where it lands. The furniture truck and the rescue helicopter have only their names.</summary>
        internal static bool ForWork(string name, IEnumerable<string> scripts)
        {
            if (name.StartsWith("Vehicle_DeliveryTruck", StringComparison.Ordinal) || name.StartsWith("Vehicle_RescueHelicopter", StringComparison.Ordinal)) return true;
            foreach (var script in scripts)
                if (WorkScripts.Contains(script)) return true;
            return false;
        }

        internal static JobKind Of(JobFacts job)
        {
            // The game gives every job that a tornado may meet a clock. A cheat can stop it: nothing here counts on it.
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

    /// <summary>What to do with something a job needs.</summary>
    internal enum Fetch
    {
        Leave,
        /// <summary>Put it back where the tornado took it.</summary>
        Back,
        /// <summary>That doesn't help either: the job fails.</summary>
        Lost,
    }

    /// <summary>One look at something a job needs: goods, a tool, or the vehicle it can't be done without.</summary>
    internal struct JobLook
    {
        internal double Now;
        internal V3 At;
        internal double Speed;
        /// <summary>Something solid is close below, or below the vehicle it lies in. A boat: it floats.</summary>
        internal bool Supported;
        /// <summary>A tornado has it or its vehicle, or it is still falling from there.</summary>
        internal bool Held;
        /// <summary>A player holds it.</summary>
        internal bool Carried;
        /// <summary>It is a vehicle with its driver in it.</summary>
        internal bool Driven;
        /// <summary>It lies in a vehicle with someone in it.</summary>
        internal bool Aboard;
        /// <summary>A player is near enough to fetch it, at the same height. That only gives them longer.</summary>
        internal bool PlayerNear;
        /// <summary>How far it is over the island's ground; negative under it. NaN when there is none.</summary>
        internal double OverGround;
        /// <summary>It lies on a road: a bridge isn't a roof.</summary>
        internal bool OnRoad;
        internal bool OutsideWalls;
        /// <summary>In deep water.</summary>
        internal bool InSea;
        /// <summary>A vehicle that can't drive on: on its side or roof, or a boat on land.</summary>
        internal bool Helpless;
        /// <summary>A tornado can move things now.</summary>
        internal bool Tornado;
        /// <summary>Whether it is in a closed room. Asked once it lies still; may be null.</summary>
        internal Func<bool> Shut;
    }

    /// <summary>Follows one thing a job needs. Where a tornado leaves it out of reach it goes back to where it was, so the job
    /// can still be finished; a job must never hang on its clock, which a cheat can stop.</summary>
    internal sealed class JobWatch
    {
        internal const double RestFor = 4, Still = 0.5, HighUp = 3, Under = -3, FarDown = -30, Near = 12, NearUp = 3,
                              StuckFor = 20, StuckNear = 60, After = 20, SinksIn = 2, CarriedFor = 8,
                              SeenTo = 3, Arrived = 20, Again = 5;
        internal const int Tries = 3;

        /// <summary>Goods stay within this of one spot when they lie; a driver on a roof goes to and fro.</summary>
        private readonly double _within;
        /// <summary>The game takes away what sinks. A delivery then fails, which is fair; other jobs would miss it for good.</summary>
        private readonly bool _rescue;

        internal JobWatch(double within = 3, bool rescue = false) { _within = within; _rescue = rescue; }

        /// <summary>Where it last was before a tornado had it.</summary>
        internal V3 Home;
        internal bool HasHome;
        /// <summary>A tornado has had it off the ground, and it isn't back yet where a player gets to it.</summary>
        internal bool Flew { get; private set; }
        private V3 _spot;
        private double _spotFrom = double.NaN, _stillFrom = double.NaN, _seaFrom = double.NaN, _last = double.NaN, _until = double.NegativeInfinity, _putAt = double.NaN, _notBefore = double.NegativeInfinity, _carried;
        private bool? _shut;
        private int _returns;

        private JobLook _seen;

        /// <summary>For the self-test: what it saw last, and why it is or isn't being put back.</summary>
        internal string Tell()
        {
            var why = new List<string>();
            if (!HasHome) why.Add("no home");
            if (!Flew) why.Add(_seen.Supported ? "never off the ground, or safely down" : "in the air, but not a tornado's");
            if (_seen.Held) why.Add("a tornado has it");
            if (_seen.Carried) why.Add("in a hand");
            if (_seen.Aboard) why.Add("in a manned vehicle");
            if (_seen.Driven) why.Add("driven");
            if (_seen.PlayerNear) why.Add("a player near");
            if (_seen.Supported) why.Add("on something solid");
            if (_seen.OnRoad) why.Add("on a road");
            if (_seen.InSea) why.Add("in the sea");
            if (_seen.Helpless) why.Add("helpless");
            if (_seen.OutsideWalls) why.Add("outside");
            if (_shut == true) why.Add("shut in");
            return $"flew {Flew}, {_seen.OverGround:F1} m over the ground, {_seen.Speed:F2} m/s, on this spot {_seen.Now - _spotFrom:F1} s, still {_seen.Now - _stillFrom:F1} s, put back {_returns}: {string.Join(", ", why)}";
        }

        internal Fetch Look(JobLook look)
        {
            _seen = look;
            double passed = double.IsNaN(_last) ? 0 : look.Now - _last;
            _last = look.Now;
            if (look.Tornado) _until = look.Now + After;
            if (!Flew && look.Now < _until && HasHome && !look.Carried && !look.Aboard && !look.Supported) Fly();
            // With its driver in it too, once the tornado has it.
            if (!Flew && look.Held && !look.Supported) Fly();
            bool high = look.OverGround > HighUp && !look.OnRoad, under = look.OverGround < Under;
            // No ground known: only something solid under it, near the sea's level, is a place to walk to.
            bool nowhere = double.IsNaN(look.OverGround) && !look.OnRoad && (!look.Supported || look.At.Y > PathBuilder.SeaLevel + HighUp);
            bool bad = high || under || nowhere || look.OutsideWalls || look.InSea || look.Helpless;
            // It was put back but didn't get there: the roof it still lies on must not become its home.
            if (look.Now - _putAt > SeenTo) _putAt = double.NaN;
            else if (!Flew && !double.IsNaN(_putAt) && bad && !look.Carried && (look.At - Home).Length > Arrived) { _putAt = double.NaN; Fly(); }
            if (!Flew)
            {
                // However high or deep: nobody but a player has brought it there. Not where a tornado drags it along the ground.
                if (look.Supported && !look.InSea && !look.OutsideWalls && !look.Helpless && (!look.Held || !HasHome)) { Home = look.At; HasHome = true; }
                return Fetch.Leave;
            }
            if (look.Held) { Moves(); _seaFrom = double.NaN; _carried = 0; return Fetch.Leave; }
            // Falling out of the world: it never comes to rest.
            if (look.OverGround < FarDown || (double.IsNaN(look.OverGround) && !look.Supported && look.At.Y < PathBuilder.SeaLevel + FarDown)) return Back();
            if (!look.InSea || look.Carried) _seaFrom = double.NaN;
            else if (double.IsNaN(_seaFrom)) _seaFrom = look.Now;
            if (look.Now - _seaFrom >= (_rescue ? SinksIn : StuckFor)) return Back();

            if (double.IsNaN(_spotFrom) || (look.At - _spot).Length > _within)
            {
                Moves();
                _spot = look.At;
                _spotFrom = look.Now;
            }
            // Taken along by a player, not only to and fro on the roof it lies on.
            if ((look.Carried || look.Driven || look.Aboard) && look.Supported && look.Speed > 2 && look.Now - _spotFrom < 5) _carried += passed;
            if (_carried >= CarriedFor) { Flew = false; return Fetch.Leave; }
            if (look.Speed > Still) _stillFrom = double.NaN;
            else if (double.IsNaN(_stillFrom)) _stillFrom = look.Now;
            bool still = look.Now - _stillFrom >= RestFor;
            if (!bad && still)
            {
                if (!_shut.HasValue) _shut = look.Shut != null && look.Shut();
                // Down where a player gets to it.
                if (!_shut.Value && look.Supported) { Flew = false; _returns = 0; return Fetch.Leave; }
            }
            // In a tree, or in a closed room: solid ground under it doesn't help.
            bool stuck = bad || (still && (!look.Supported || _shut == true));
            if (!stuck || look.Carried || look.Now - _spotFrom < (look.PlayerNear || look.Aboard ? StuckNear : StuckFor)) return Fetch.Leave;
            return Back();
        }

        private void Fly()
        {
            Flew = true;
            _carried = 0;
            Moves();
        }

        private void Moves()
        {
            _spotFrom = _stillFrom = double.NaN;
            _shut = null;
        }

        private Fetch Back() => !HasHome || _returns >= Tries ? Fetch.Lost : _last < _notBefore ? Fetch.Leave : Fetch.Back;

        /// <summary>It couldn't be moved and is still where it was. Asks again in a moment, and it doesn't count as a try.</summary>
        internal void NotYet(double now) => _notBefore = now + Again;

        /// <summary>It was put back. Until this is called <see cref="Look"/> goes on asking.</summary>
        internal void Returned(double now)
        {
            _returns++;
            _putAt = now;
            Flew = false;
            _seaFrom = double.NaN;
            Moves();
            // Should it not hold there, it is noticed.
            _until = Math.Max(_until, now + After);
        }

        internal void GiveUp() => Flew = false;
    }

    /// <summary>One of the world's vehicles for the jobs that a tornado wrecked or sank. The game stands it there again only once
    /// everyone has been 165 to 275 m away, and nobody is told so: with someone near, another one comes to its place.</summary>
    internal sealed class Wrecked
    {
        internal const double For = 30, TakenFor = 60, Burns = 15, Clear = 200;
        private readonly double _from;
        private double _asked = double.NegativeInfinity;

        internal Wrecked(double now) { _from = now; }

        /// <summary>Whether one that is gone was lost to a tornado: it flew, or a tornado let go of it a moment ago. Not when the
        /// game only put a copy in its place.</summary>
        internal static bool Counts(bool forWork, bool replaced, bool hasPlace, bool flew, double sinceHeld) =>
            forWork && !replaced && hasPlace && (flew || sinceHeld <= TakenFor);

        /// <param name="loaded">That part of the island is there. Once it isn't, the game brings the vehicle back with it.</param>
        /// <param name="tornado">How far the nearest tornado is from the place.</param>
        internal Fetch Look(double now, bool loaded, double tornado)
        {
            if (!loaded) return Fetch.Lost;
            return now - _from < For || tornado < Clear || now - _asked < For ? Fetch.Leave : Fetch.Back;
        }

        /// <summary>The game was asked for another one, which takes it a moment. Should none come, it is asked again.</summary>
        internal void Asked(double now) => _asked = now;
    }

    /// <summary>Wood cutting counts planks, and a tree the game took away is missing for good: once one is lost and none of the
    /// job's trees, logs or planks is left, only its clock would end it.</summary>
    internal sealed class NothingLeft
    {
        // Longer than the saw has a log inside, where it can't be seen.
        internal const double For = 90;
        internal bool Lost;
        private double _from = double.NaN;

        internal bool Look(double now, int left)
        {
            if (!Lost || left > 0) { _from = double.NaN; return false; }
            if (double.IsNaN(_from)) _from = now;
            return now - _from >= For;
        }
    }
}
