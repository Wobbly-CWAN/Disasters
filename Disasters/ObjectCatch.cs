using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters
{
    /// <summary>Pulls loose things and vehicles into the running tornados. Host only, in the physics step. It never destroys
    /// anything of the game's, and whatever it holds it lets go on every way out.</summary>
    internal static class ObjectCatch
    {
        internal const int SwapsPerFrame = 2;
        private const float ScanEvery = 0.2f, MostScans = 0.1f, Highest = 120f, Beyond = 10f, Under = 10f, ShelterEvery = 0.25f;
        private const double SwapTimeout = 2, FallCare = 20;
        private const float Down = 4f;
        // How far outside the drag an aircraft is held, as it comes fast; how often those with someone at the controls are looked
        // for; and the seconds after which its throws are forgotten.
        private const double AirBeyond = 90, FliersEvery = 0.1, AirForgets = 90;
        private static readonly Dictionary<int, (int Throws, double At)> AirThrows = new Dictionary<int, (int, double)>();
        private static double _nextFliers;

        // What a tornado had in the air, by the entry's ID, until it is down: at 70 m/s a barrel goes through the ground.
        private struct Fall { internal Rigidbody Main; internal Rigidbody[] Bodies; internal double Until; internal bool Vehicle; internal CollisionDetectionMode[] Modes;
            /// <summary>An empty boat, and the drag the game gives it: with that it would rise slowly and sink like a leaf.</summary>
            internal PlayerVehicle Boat; internal float Drag; }
        private static readonly Dictionary<int, Fall> Falls = new Dictionary<int, Fall>();

        internal enum Stage { New, Waking, Swapping, Settling, Relocking, Ready }

        internal sealed class Held
        {
            internal int Id;
            internal WorldDynamicObject Owner;
            internal PlayerVehicle Vehicle;
            internal Rigidbody Main;
            internal Rigidbody[] Bodies;
            internal CatchKind Kind;
            internal Stage Stage;
            /// <summary>A traffic car; whether any force has touched it.</summary>
            internal bool Traffic, Pushed, Lifted;
            /// <summary>Someone is in it; it is a plane or a helicopter.</summary>
            internal bool Aboard, Air, Burst, Boat;
            /// <summary>An aircraft inside the drag, not only near it: the wind leaves it alone then.</summary>
            internal bool Deep;
            internal Flying.Ride Ride;
            internal double CameInAt;
            internal double Half, Spread, ThrowAt, ThrowAfter, LiftedAt;
            internal Engine.Live Pull;
            /// <summary>With someone aboard: the way round what is over or beside them.</summary>
            internal Climb Way;
            internal int Frame;
            internal long Step;
            internal double SwapAt;
            internal ModHook Replaced;
            internal GameObject Copy;
            /// <summary>Not for aircraft: theirs ends with the controls (<see cref="Aircraft"/>).</summary>
            internal ModClaim Claim;
        }

        internal static readonly HeldSet<Held> Entries = new HeldSet<Held>();
        // The one place that says which vehicles carry our hold, so none is left behind.
        private static readonly Dictionary<int, PlayerVehicle> Holds = new Dictionary<int, PlayerVehicle>();
        private static readonly HashSet<int> Ignored = new HashSet<int>();
        private static readonly Dictionary<int, double> Resting = new Dictionary<int, double>();
        private static readonly Dictionary<int, WorldDynamicObject> Owners = new Dictionary<int, WorldDynamicObject>();
        private static readonly Dictionary<int, int> _discs = new Dictionary<int, int>();
        private static readonly List<Held> Work = new List<Held>();
        private static readonly List<V3> Sheltered = new List<V3>();
        private static readonly Rng Luck = new Rng((uint)DateTime.UtcNow.Ticks);

        private static GameObject _handle;
        private static long _step;
        private static int _swapFrame, _swaps, _nextVortex;
        private static double _nextScan, _nextShelter, _nextSweep;

        // A look round is spread over physics steps: one stage a step, and judging stops after JudgeMs.
        private enum Look { Idle, Joints, Revalidate, Find, Judge }
        private const float JudgeMs = 0.5f, LogScanOverMs = 5f, DryReach = 40f, DryHeight = 45f;
        private static readonly List<(double Distance, WorldDynamicObject Owner, Rigidbody Main, PlayerVehicle Vehicle)> Found =
            new List<(double, WorldDynamicObject, Rigidbody, PlayerVehicle)>();
        private static readonly HashSet<int> Seen = new HashSet<int>();
        private static Look _look;
        /// <summary>This step looked round for something: the wind leaves its own search for the next.</summary>
        internal static bool Looked { get; private set; }
        private static Engine.Live _lookingRound;
        private static int _judged, _takenNow, _rounds;
        private static JobKind _job;
        private static bool _warmed;

        /// <summary>For the self-test and the log, since the last release of everything.</summary>
        internal static int Lifts { get; private set; }
        internal static int Swapped { get; private set; }
        internal static float LongestScan { get; private set; }
        /// <summary>How many look rounds went over the limit: one can be a busy PC, many are the mod.</summary>
        internal static int Over { get; private set; }
        private const float OverMs = 3f;
        internal static int HoldCount => Holds.Count;
        internal static double StepMs { get; private set; }
        internal static int Steps { get; private set; }
        /// <summary>The copies the game made, by the original's instance ID, for the self-test.</summary>
        internal static readonly Dictionary<int, GameObject> Copies = new Dictionary<int, GameObject>();

        /// <summary>Something is still held or looked after.</summary>
        internal static bool Busy => Entries.Count > 0 || Holds.Count > 0 || Falls.Count > 0 || TrafficCare.Count > 0 || Aircraft.Busy || PlayerCatch.Busy || Jobs.Waits();

        /// <summary>A tornado has it, or it is still falling from there. By the ID of the loose thing's or vehicle's script.</summary>
        internal static bool Holding(int id) => Entries.ContainsKey(id) || Falls.ContainsKey(id);

        /// <summary>A tornado has it or it is still falling from there: less than <see cref="Holding(PlayerVehicle)"/>, whose pin
        /// stays on until the car has lain still.</summary>
        internal static bool Carrying(PlayerVehicle vehicle)
        {
            if (Entries.Count == 0 && Falls.Count == 0) return false;
            foreach (var held in Entries.Values)
                if (held.Vehicle == vehicle) return true;
            var owner = vehicle.GetWorldDynamicObject();
            return owner && Falls.ContainsKey(owner.GetInstanceID());
        }

        // So far under the raised sea the tornado has no more to do with it: thrown or held there it would sink to the bed.
        private static bool Deep(Rigidbody body)
        {
            if (!Water.HighWater.On) return false;
            var at = body.worldCenterOfMass;
            return CatchRules.Sunk(Weather.ModSea.Surface(at.x, at.z), at.y);
        }

        private const double SaveEvery = 2;
        private static readonly BackupRule Backups = new BackupRule();
        private static double _nextSave;

        /// <summary>A copy of the world's save, once each time a world is loaded, before the first disaster in it,
        /// tornado or flood.</summary>
        internal static void BackupOnce()
        {
            var world = UnitySingleton<WorldManager>.Instance;
            int id = world ? world.GetInstanceID() : 0;
            switch (Backups.Starting(id, NeverSaved()))
            {
                case BackupRule.Step.Make:
                    if (ModSaves.BackupMyWorld(Plugin.Instance, "before the first disaster") != null) Backups.Made(id);
                    else Plugin.Write.LogWarning("The world wasn't backed up before this disaster.");
                    break;
                case BackupRule.Step.Say:
                    Plugin.Write.LogInfo("This world was never saved, so there is nothing to back up yet: that is done at its first save.");
                    break;
            }
        }

        /// <summary>Every frame, also without a tornado: the backup of a world that had no save when its first one came.</summary>
        internal static void BackupFirstSave(double now)
        {
            if (!Backups.Waits || now < _nextSave) return;
            _nextSave = now + SaveEvery;
            var world = UnitySingleton<WorldManager>.GetRawInstance();
            int id = world ? world.GetInstanceID() : 0;
            // The game writes a save in one go, so between two frames it is whole.
            if (!Backups.FirstSave(id, NeverSaved())) return;
            if (ModSaves.BackupMyWorld(Plugin.Instance, "the world's first save") != null) Backups.Made(id);
            else Plugin.Write.LogWarning("The world's first save wasn't backed up.");
        }

        /// <summary>For the self-test: the loaded world has its copy.</summary>
        internal static bool BackedUp
        {
            get
            {
                var world = UnitySingleton<WorldManager>.GetRawInstance();
                return world && Backups.Has(world.GetInstanceID());
            }
        }

        private static bool NeverSaved()
        {
            try { return BackupRule.NeverSaved(SaveGameManager.InstanceExists ? SaveGameManager.InstanceRaw.GetFullSavePath() : null, ModWorld.SaveSlot); }
            // The backup runs into the same and says so.
            catch (Exception) { return false; }
        }

        // ------------------------------------------------------------------ the physics step

        internal static void Step(double now)
        {
            float started = Time.realtimeSinceStartup;
            _step++;
            Looked = false;
            if (Time.frameCount != _swapFrame) { _swapFrame = Time.frameCount; _swaps = 0; }
            bool any = false;
            foreach (var live in Engine.Vortexes) any |= Active(live);
            if (!any) Forget();
            else
            {
                if (now >= _nextFliers) Fliers(now);
                LookStep(now);
            }
            if (Entries.Count > 0 && now >= _nextShelter) FindSheltered(now);
            Work.Clear();
            Work.AddRange(Entries.Values);
            int turn = 0;
            foreach (var held in Work)
            {
                try
                {
                    if (!Entries.TryGetValue(held.Id, out var current) || current != held) continue;
                    // Stopped or over: everything is let go, ready or not.
                    if (!any) Release(held, now);
                    else if (held.Stage != Stage.Ready) Prepare(held, now);
                    else
                    {
                        if ((turn++ + _step) % Turns == 0)
                        {
                            Rejudge(held, _job, now);
                            if (!Entries.TryGetValue(held.Id, out current) || current != held) continue;
                        }
                        Move(held, now);
                    }
                }
                catch (Exception e)
                {
                    // One bad object is dropped, not the whole event.
                    Plugin.Write.LogError($"Left one object alone after an error: {e}");
                    Ignored.Add(held.Id);
                    Release(held, now);
                }
            }
            if (Falls.Count > 0) Soften(now);
            if (Holds.Count > 0 && now >= _nextSweep) Sweep(now);
            Aircraft.Step(now);
            TrafficCare.Step(now);
            Jobs.Step(now, any);
            StepMs += (Time.realtimeSinceStartup - started) * 1000.0;
            Steps++;
        }

        // ------------------------------------------------------------------ finding

        private static V3 Plain(Vector3 v) => new V3(v.x, v.y, v.z);
        private static Vector3 Unity(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);

        // Nothing pulls before there is something of it to see, or once it is stopped.
        internal static bool Active(Engine.Live live) => Pulls(live, false) || Pulls(live, true);

        // Up at its cloud a forming one is there before it is on the ground, and a dying one longer.
        private static bool Pulls(Engine.Live live, bool air) =>
            Engine.Vortexes.Contains(live) && !live.Vortex.Entry.EndedAt.HasValue && (air ? live.Vortex.Life.Air : live.Vortex.Life.Force) > 0;

        private static Twister AirTwister(Engine.Live live)
        {
            var t = Twister(live);
            return LifeCurve.AirForces(live.Vortex.Life, t.Foot, t.Velocity, t.Super);
        }

        // Everyone at the controls of a plane or helicopter near a tornado is held at once, before all that lies about and
        // however much it holds already: one at 100 m/s is through the drag in a second.
        private static void Fliers(double now)
        {
            _nextFliers = now + FliersEvery;
            if (Tuning.Aircraft <= 0) return;
            foreach (var v in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
            {
                if (!v || !v.gameObject.activeInHierarchy || !v.GetDriverPlayerController() || !Aircraft.Is(v)) continue;
                var owner = v.GetWorldDynamicObject();
                var body = v.GetComponent<Rigidbody>();
                if (!owner || !body || owner.networkObject == null) continue;
                int id = owner.GetInstanceID();
                if (Entries.ContainsKey(id) || Ignored.Contains(id)) continue;
                var at = Plain(body.worldCenterOfMass);
                foreach (var live in Engine.Vortexes)
                {
                    if (!Pulls(live, true)) continue;
                    var t = AirTwister(live);
                    double d = Catch.Distance(t, at);
                    if (d > Flying.Reach(t, at) + AirBeyond || at.Y < t.Foot.Y - Math.Max(Under, Catch.Below(d)) || Flying.Above(t, at)) continue;
                    try
                    {
                        if (Candidates.Judge(owner, body, v, _job = Jobs.Now(), now) == Verdict.Driven && Candidates.Shelter(owner, body, now) == null)
                            Take(owner, v, Verdict.Driven, live);
                    }
                    catch (Exception e)
                    {
                        Plugin.Write.LogError($"Left one aircraft alone after an error: {e}");
                        Ignored.Add(id);
                    }
                    break;
                }
            }
        }

        internal static Twister Twister(Engine.Live live)
        {
            var vortex = live.Vortex;
            // Asked for every held thing and every tornado: worked out once until the tornado itself has moved on.
            if (live.Age == vortex.Age && live.Force == vortex.Life.Force && live.Known.Foot.Y == vortex.Foot.y) return live.Known;
            var plan = vortex.Entry.Plan;
            live.Age = vortex.Age;
            // The speed from the path: the foot itself only moves once a frame.
            Point2 here = plan.Path.At(vortex.Age), next = plan.Path.At(vortex.Age + 0.1);
            live.Force = vortex.Life.Force;
            return live.Known = LifeCurve.Forces(vortex.Life, Plain(vortex.Foot), new V3((next.X - here.X) * 10, 0, (next.Z - here.Z) * 10),
                                                 plan.Kind == TornadoKind.Super);
        }

        // One stage of the look round, and the next one in the next step. A new round starts when the last one is through.
        private static void LookStep(double now)
        {
            if (_look == Look.Idle)
            {
                if (now < _nextScan) return;
                // One tornado a turn, so each is looked round every fifth of a second, or every half second with five.
                _nextScan = now + Math.Max(MostScans, ScanEvery / Engine.Vortexes.Count);
                // One still in its warning or stopped has nothing to look for, and must not take the others' turns.
                do _lookingRound = Engine.Vortexes[_nextVortex++ % Engine.Vortexes.Count];
                while (!Active(_lookingRound));
                _rounds++;
                _look = Candidates.JointsDue(now) ? Look.Joints : Look.Revalidate;
            }
            var stage = _look;
            Looked = true;
            int collections = GC.CollectionCount(0);
            float began = Time.realtimeSinceStartup;
            _takenNow = 0;
            switch (stage)
            {
                case Look.Joints:
                    Candidates.Joints(now);
                    _look = Look.Revalidate;
                    break;
                case Look.Revalidate:
                    _job = Jobs.Now();
                    _look = Look.Find;
                    break;
                case Look.Find:
                    if (Active(_lookingRound)) Find(_lookingRound, false);
                    _look = Found.Count > 0 ? Look.Judge : Look.Idle;
                    break;
                case Look.Judge:
                    if (Active(_lookingRound)) Judge(_lookingRound, now, false);
                    else Found.Clear();
                    if (_judged >= Found.Count) Forget();
                    break;
            }
            float ms = (Time.realtimeSinceStartup - began) * 1000f;
            if (ms > OverMs) Over++;
            LongestScan = Math.Max(LongestScan, ms);
            if (ms > LogScanOverMs)
                Plugin.Write.LogInfo($"look round {_rounds} took {ms:F1} ms at {stage}: {Found.Count} found, {_takenNow} taken, " +
                    (GC.CollectionCount(0) > collections ? "memory was collected" : "no memory collected"));
        }

        // Drops the round under way.
        private static void Forget()
        {
            _look = Look.Idle;
            _lookingRound = null;
            Found.Clear();
            _judged = 0;
        }

        /// <summary>Once a launch, a look round that takes nothing: the first use of this code is slow, and so it is over
        /// before anything moves. That includes tying an entry to an object, done once on one that is thrown away.</summary>
        internal static void Warm(Engine.Live live)
        {
            if (_warmed) return;
            _warmed = true;
            try
            {
                Forget();
                Candidates.Joints(Engine.Clock.Now);
                _job = Jobs.Now();
                Find(live, true);
                Judge(live, Engine.Clock.Now, true);
            }
            catch (Exception e) { Plugin.Write.LogWarning("the first look round wasn't prepared: " + e.Message); }
            Forget();
            Candidates.Forget();
            Owners.Clear();
        }

        // Everything loose or on wheels within reach, nearest first. A dry look is taken before the tornado has any size.
        private static void Find(Engine.Live live, bool dry)
        {
            Found.Clear();
            _judged = 0;
            var t = Twister(live);
            // A supertornado's wide drag is left out for what nobody sits in: it takes that close to the lift.
            float reach = dry ? DryReach : (float)Catch.FindReach(CatchKind.Prop, t) + Beyond;
            float drivenReach = dry ? DryReach : (float)Catch.FindReach(CatchKind.Occupied, t) + Beyond;
            // What stands loose is near the ground, however tall the tornado.
            float height = dry ? DryHeight : Math.Min(Highest, (float)t.Height);
            var air = AirTwister(live);
            bool ground = dry || Pulls(live, false);
            var foot = live.Vortex.Foot;
            var seen = Seen;
            seen.Clear();

            // Parked vehicles' colliders can be off, so vehicles are found by distance from the game's own list.
            foreach (var v in ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles()))
            {
                if (!v || !v.gameObject.activeInHierarchy) continue;
                var p = v.transform.position;
                double d = Catch.Distance(t, Plain(p));
                if (p.y < foot.y - Math.Max(Under, Catch.Below(d)) || p.y > foot.y + (float)t.Top) continue;
                if (!dry && d <= Flying.Reach(air, Plain(p)) + Beyond && Aircraft.Is(v)) { if (Tuning.Aircraft <= 0) continue; }
                else if (!ground || (d > reach && (d > drivenReach || !Candidates.Occupied(v))) || p.y > foot.y + height || (!dry && Aircraft.Is(v))) continue;
                var owner = v.GetWorldDynamicObject();
                var body = v.GetComponent<Rigidbody>();
                if (owner && body && seen.Add(owner.GetInstanceID()) && (dry || !Entries.ContainsKey(owner.GetInstanceID()) && !Ignored.Contains(owner.GetInstanceID()))) Found.Add((d, owner, body, v));
            }
            if (!ground) { Found.Sort((x, y) => x.Distance.CompareTo(y.Distance)); return; }
            // A disc a turn, so one look round costs no more than a small tornado's.
            _discs.TryGetValue(live.Vortex.Entry.Id, out int turn);
            _discs[live.Vortex.Entry.Id] = turn + 1;
            var (x0, z0, radius) = Catch.Search(reach, turn);
            var middle = foot + new Vector3((float)x0, 0f, (float)z0);
            foreach (var c in Physics.OverlapCapsule(middle + Vector3.down * Under, middle + Vector3.up * height, (float)radius,
                                                     LayerMask.GetMask("DynamicObject"), QueryTriggerInteraction.Ignore))
            {
                var body = c ? c.attachedRigidbody : null;
                if (!body || body.isKinematic) continue;
                int id = body.GetInstanceID();
                if (!Owners.TryGetValue(id, out var owner)) Owners[id] = owner = body.GetComponentInParent<WorldDynamicObject>();
                if (!owner || !seen.Add(owner.GetInstanceID())) continue;
                if (!dry && (Entries.ContainsKey(owner.GetInstanceID()) || Ignored.Contains(owner.GetInstanceID()))) continue;
                if (owner.GetComponentInParent<PlayerVehicle>()) continue;
                // The discs reach past the drag; out there it would only be taken and let go again, over and over.
                double d = Catch.Distance(t, Plain(body.position));
                if (dry || d <= Catch.PullRadius(CatchKind.Prop, t) + Beyond) Found.Add((d, owner, body, null));
            }
            Found.Sort((x, y) => x.Distance.CompareTo(y.Distance));
        }

        // Takes from the list until this step's time is up. A dry look only judges, and remembers and takes nothing.
        private static void Judge(Engine.Live live, double now, bool dry)
        {
            float began = Time.realtimeSinceStartup;
            var t = Twister(live);
            int running = 0, holding = 0;
            foreach (var other in Engine.Vortexes) if (Active(other)) running++;
            foreach (var held in Entries.Values) if (held.Pull == live) holding++;
            int share = Catch.Share(running);
            bool bound = false;
            while (_judged < Found.Count)
            {
                if (!dry && (Time.realtimeSinceStartup - began) * 1000f >= JudgeMs) return;
                if (Entries.Full || holding >= share) { _judged = Found.Count; return; }
                var item = Found[_judged++];
                // Found some steps ago: it may be gone or switched off by now.
                if (!item.Owner || !item.Main || !item.Owner.gameObject.activeInHierarchy) continue;
                int id = item.Owner.GetInstanceID();
                if (Entries.ContainsKey(id) || Ignored.Contains(id) || (Resting.TryGetValue(id, out var until) && now < until)) continue;
                try
                {
                    // Its scene is still loading: its marks aren't set yet. Asked again at the next look round.
                    if (item.Owner.networkObject == null) { Candidates.Refuse("NotReady", item.Vehicle); continue; }
                    var verdict = Candidates.Judge(item.Owner, item.Main, item.Vehicle, _job, now);
                    if (dry)
                    {
                        Candidates.Roofed(item.Owner, item.Main, now);
                        if (!bound) { bound = true; Bind(new Held(), item.Owner, item.Vehicle); }
                        continue;
                    }
                    // A job's goods can lie there a moment before they are known for what they are.
                    if (CatchRules.Lasting(verdict) && !(_job == JobKind.Good && Jobs.MayBeGoods(item.Owner))) Ignored.Add(id);
                    if (!CatchRules.Takes(verdict)) continue;
                    // Not ignored: it may float up.
                    if (Deep(item.Main))
                    {
                        Candidates.Refuse("Under water", item.Vehicle);
                        continue;
                    }
                    var kind = verdict == Verdict.Driven ? CatchKind.Occupied : CatchKind.Prop;
                    // A driver may use the whole share: a super's drag reaches them past many loose things nearer by.
                    if (!Catch.Takes(holding, share, verdict == Verdict.Driven || item.Distance <= Catch.LiftRadius(kind, t))) continue;
                    if (verdict == Verdict.Driven)
                    {
                        var why = Candidates.Shelter(item.Owner, item.Main, now);
                        if (why != null)
                        {
                            Candidates.Refuse("Driven under " + why, false);
                            continue;
                        }
                    }
                    else if (Candidates.Roofed(item.Owner, item.Main, now))
                    {
                        Candidates.Refuse("Roofed", item.Vehicle);
                        continue;
                    }
                    Take(item.Owner, item.Vehicle, verdict, live);
                    holding++;
                    _takenNow++;
                    // Tying one to its bodies and colliders is the dear part: one a step.
                    return;
                }
                catch (Exception e)
                {
                    Plugin.Write.LogError($"Left one object alone after an error: {e}");
                    Ignored.Add(id);
                }
            }
        }

        // Someone flying is held even when all the places are taken.
        private static void Take(WorldDynamicObject owner, PlayerVehicle vehicle, Verdict verdict, Engine.Live pull)
        {
            var held = new Held
            {
                Id = owner.GetInstanceID(),
                // Counts against this one's share until it moves and the deepest takes over.
                Pull = pull,
                Spread = Luck.Range(1, 1.25),
                ThrowAt = Luck.Next01(),
                ThrowAfter = Luck.Next01(),
                Traffic = verdict == Verdict.Traffic,
            };
            // Still waiting for its care: it was pushed before, and stays ours to bring back.
            if (vehicle && TrafficCare.Take(vehicle)) held.Traffic = held.Pushed = true;
            // A car a player is in is never sent back into the traffic pool.
            if (verdict == Verdict.Driven) held.Traffic = false;
            Bind(held, owner, vehicle);
            if (held.Air && held.Aboard) Entries[held.Id] = held;
            else Entries.TryHold(held.Id, held);
        }

        // Ties an entry to an object: the one found, or the copy the game replaced it with.
        private static void Bind(Held held, WorldDynamicObject owner, PlayerVehicle vehicle)
        {
            held.Owner = owner;
            held.Vehicle = vehicle;
            held.Bodies = owner.GetComponentsInChildren<Rigidbody>();
            held.Main = vehicle ? vehicle.GetComponent<Rigidbody>() : held.Bodies.OrderByDescending(b => b.mass).FirstOrDefault(b => !b.isKinematic);
            held.Air = Aircraft.Is(vehicle);
            held.Boat = vehicle && ModInterop.As<PlayerVehicleSea>(vehicle) != null;
            held.Kind = KindOf(held, vehicle && Candidates.Occupied(vehicle));
            var size = new Bounds(owner.gameObject.transform.position, Vector3.one);
            foreach (var c in owner.GetComponentsInChildren<Collider>())
                if (c && c.enabled && !c.isTrigger) size.Encapsulate(c.bounds);
            held.Half = Math.Min(8, Math.Max(size.extents.x, size.extents.z));
        }

        private static CatchKind KindOf(Held held, bool driven)
        {
            held.Aboard = driven;
            if (!held.Vehicle) return CatchKind.Prop;
            // An empty aircraft is carried like a full one: gently round what is in the way, and down on land.
            if (driven || held.Air) return CatchKind.Occupied;
            float mass = held.Bodies.Where(b => b && !b.isKinematic).Sum(b => b.mass);
            return mass > Catch.HeavyMass ? CatchKind.Heavy : CatchKind.Car;
        }

        // What was fine to take may not be any more: someone got in, grabbed it, locked it or took a job.
        // A twelfth of them a step, so all of them four times a second and never all at once.
        private const int Turns = 12;

        // Someone getting in or out changes the row it is moved by; anything that may not be taken now is let go.
        private static void Rejudge(Held held, JobKind job, double now)
        {
            if (!held.Owner || !held.Main || !held.Owner.gameObject.activeInHierarchy) { Release(held, now); return; }
            var verdict = Candidates.Judge(held.Owner, held.Main, held.Vehicle, job, now);
            bool driven = verdict == Verdict.Driven;
            // Cover keeps a driver out; once the car is in the air it stays taken.
            if (!CatchRules.Takes(verdict)
                || (driven && !held.Lifted && Candidates.Shelter(held.Owner, held.Main, now) != null))
            {
                Release(held, now);
                return;
            }
            held.Kind = KindOf(held, driven);
            if (driven) held.Traffic = false;
        }

        private static void FindSheltered(double now)
        {
            _nextShelter = now + ShelterEvery;
            Sheltered.Clear();
            foreach (var player in Net.LocalPlayers)
            {
                var read = Engine.Read(player);
                if (read.HasPosition && read.UnderCover) Sheltered.Add(new V3(read.X, read.Y, read.Z));
            }
        }

        // ------------------------------------------------------------------ making ready

        internal static bool Holding(PlayerVehicle vehicle) => Holds.ContainsKey(vehicle.GetInstanceID());

        private static void Hold(PlayerVehicle vehicle)
        {
            int id = vehicle.GetInstanceID();
            if (Holds.ContainsKey(id)) return;
            if (!_handle) _handle = new GameObject("Disasters tornado handle");
            vehicle.AddNotAllowedOptimizationHandle(_handle);
            Holds[id] = vehicle;
        }

        private static readonly List<int> Dead = new List<int>();

        // The game can delete a held car, with its chunk or for a copy: whoever held it finds nothing to give back, and the
        // event would never end.
        private static void Sweep(double now)
        {
            _nextSweep = now + 1;
            Dead.Clear();
            foreach (var pair in Holds)
                if (!pair.Value) Dead.Add(pair.Key);
            foreach (int id in Dead) Holds.Remove(id);
        }

        internal static void Unhold(int id)
        {
            if (!Holds.TryGetValue(id, out var vehicle)) return;
            Holds.Remove(id);
            if (vehicle && _handle) vehicle.RemoveNotAllowedOptimizationHandle(_handle);
        }

        // Game 0.9.6.5 has no such class, so it keeps every vehicle's colliders on. Kept out of line, so that only this
        // method fails to compile there.
        private static bool _wakes = true;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WakeColliders(PlayerVehicle vehicle)
        {
            var near = vehicle.GetComponentInChildren<VehicleSceneCollidersPerformance>();
            if (near) near.WakeUp();
        }

        // A vehicle's colliders may be off and its body pinned: wake it, then take our hold, which unpins it.
        private static void Wake(Held held)
        {
            Unpin(held.Vehicle);
            held.Frame = Time.frameCount;
        }

        /// <summary>Also for the wind; <see cref="TrafficCare"/> puts the pin back once the car is still.</summary>
        internal static void Unpin(PlayerVehicle vehicle)
        {
            WakeUp(vehicle);
            Hold(vehicle);
        }

        /// <summary>Its colliders on, where the game keeps them off far from players.</summary>
        internal static void WakeUp(PlayerVehicle vehicle)
        {
            if (_wakes)
            {
                try { WakeColliders(vehicle); }
                catch (TypeLoadException) { _wakes = false; }
                catch (MissingMethodException) { _wakes = false; }
            }
        }

        // A mission or a shop holds it when the pin is still there a frame after our hold.
        internal static bool Locked(PlayerVehicle vehicle) =>
            vehicle.IsLockedMovement() || vehicle.GetComponentsInChildren<Transform>(true).Any(c => c.name == "Movement Lock");

        private static void Prepare(Held held, double now)
        {
            // While it is being replaced the old one is switched off, so it isn't asked then.
            bool replacing = held.Stage == Stage.Swapping || held.Stage == Stage.Settling;
            if (!replacing && (!held.Owner || !held.Owner.gameObject.activeInHierarchy)) { Release(held, now); return; }
            switch (held.Stage)
            {
                case Stage.New:
                    // One the game pinned earlier in a part that isn't loaded could not be moved.
                    if (held.Main && !Water.Guard.Loaded(held.Main.position)
                        && held.Owner.GetComponentsInChildren<FixedJoint>().Any(j => j.name == "Physics Holder"))
                        Water.Hanging.Carry(held.Owner, held.Vehicle, held.Main);
                    if (held.Vehicle)
                    {
                        Wake(held);
                        held.Stage = Stage.Waking;
                    }
                    else SwapOrReady(held, now);
                    break;
                case Stage.Waking:
                case Stage.Relocking:
                    if (Time.frameCount <= held.Frame) break;
                    if (Locked(held.Vehicle))
                    {
                        Candidates.Refuse("Locked after our hold", false);
                        Ignored.Add(held.Id);
                        Release(held, now);
                    }
                    else if (held.Stage == Stage.Waking) SwapOrReady(held, now);
                    else held.Stage = Stage.Ready;
                    break;
                case Stage.Swapping:
                    if (held.Copy)
                    {
                        held.Stage = Stage.Settling;
                        held.Step = _step;
                    }
                    else if (now - held.SwapAt > SwapTimeout)
                    {
                        Plugin.Write.LogWarning($"The game didn't replace {(held.Owner ? held.Owner.name : "an object")}: left alone.");
                        Ignored.Add(held.Id);
                        Release(held, now);
                    }
                    break;
                case Stage.Settling:
                    // The game puts a car back once, a physics step after the replacement.
                    if (_step < held.Step + 2) break;
                    if (!held.Copy || !held.Copy.activeInHierarchy) { Release(held, now); break; }
                    Bind(held, held.Copy.GetComponent<WorldDynamicObject>(), held.Copy.GetComponent<PlayerVehicle>());
                    if (held.Vehicle)
                    {
                        Wake(held);
                        held.Stage = Stage.Relocking;
                    }
                    else held.Stage = Stage.Ready;
                    break;
            }
        }

        // A thing the world came with is replaced by a copy the first time it crosses a chunk border, and in the air that
        // stops it dead. So it is replaced now, on the ground, the way the game does when a player grabs it.
        private static void SwapOrReady(Held held, double now)
        {
            var owner = held.Owner;
            // The game replaced a vehicle itself when the driver got in.
            if ((held.Vehicle && Candidates.Occupied(held.Vehicle)) || !owner.IsAllowedToBeReplaced() || Jobs.IsGoods(owner) || (held.Vehicle && held.Vehicle.IsPersonalVehicle()))
            {
                held.Stage = Stage.Ready;
                return;
            }
            if (_swaps >= SwapsPerFrame) return;
            var hook = ModInterop.Hook(Plugin.Instance, owner, nameof(WorldDynamicObject.onReplacement),
                                       (Action<HawkNetworkObject>)(replacement => OnReplaced(held, replacement)));
            if (!hook.Active)
            {
                Ignored.Add(held.Id);
                Release(held, now);
                return;
            }
            _swaps++;
            if (held.Vehicle) Unhold(held.Vehicle.GetInstanceID());
            held.Replaced = hook;
            held.Stage = Stage.Swapping;
            held.SwapAt = now;
            owner.ForceReplacement();
        }

        private static void OnReplaced(Held held, HawkNetworkObject replacement)
        {
            var behaviour = replacement?.GetNetworkBehaviour();
            if (!behaviour) return;
            var copy = behaviour.gameObject;
            var owner = copy.GetComponent<WorldDynamicObject>();
            if (!owner || !Entries.TryGetValue(held.Id, out var current) || current != held) return;
            // Known under the copy at once, so the next look round doesn't take it a second time.
            Entries.Remove(held.Id);
            Copies[held.Id] = copy;
            Candidates.KnownAs[owner.GetInstanceID()] = held.Owner.gameObject.name;
            held.Id = owner.GetInstanceID();
            held.Copy = copy;
            Entries[held.Id] = held;
            Jobs.Replaced(held.Owner, copy);
            Swapped++;
        }

        // ------------------------------------------------------------------ moving

        /// <summary>For the self-test: lets one throw.</summary>
        internal static Action<Held> TestMove;

        private static void Move(Held held, double now)
        {
            TestMove?.Invoke(held);
            if (!held.Owner || !held.Main || !held.Owner.gameObject.activeInHierarchy) { Release(held, now); return; }
            // Got in or out since the last look round: judged now, so no force lands on someone who must be left alone.
            if (held.Vehicle && Candidates.Occupied(held.Vehicle) != held.Aboard)
            {
                Rejudge(held, Jobs.Now(), now);
                if (!Entries.TryGetValue(held.Id, out var still) || still != held) return;
            }
            var position = Plain(held.Main.worldCenterOfMass);
            if (!held.Aboard && Deep(held.Main)) { Release(held, now); return; }

            if (held.Lifted && !Pulls(held.Pull, held.Air) || held.Air && Tuning.Aircraft <= 0) { Release(held, now); return; }
            if (!held.Lifted)
            {
                // The one it is deepest in owns it.
                double deepest = 0;
                bool near = false;
                held.Pull = null;
                foreach (var live in Engine.Vortexes)
                {
                    if (!Pulls(live, held.Air)) continue;
                    var other = held.Air ? AirTwister(live) : Twister(live);
                    if (held.Air && Flying.Above(other, position)) continue;
                    double d = Catch.Distance(other, position), reach = held.Air ? Flying.Reach(other, position) : Catch.PullRadius(held.Kind, other);
                    // Held somewhat farther out than it is taken, or it would be let go and taken over and over.
                    near |= d <= reach + (held.Air ? AirBeyond + 20 : Beyond);
                    double k = Catch.Hold(d, held.Air ? Flying.LiftRadius(other, position) : Catch.LiftRadius(held.Kind, other), reach);
                    if (k <= deepest) continue;
                    held.Pull = live;
                    deepest = k;
                }
                if (held.Pull == null)
                {
                    if (!near) Release(held, now);
                    return;
                }
            }

            // Behind a wall it is let go of: from out there it could only be pressed against it.
            if (held.Lifted && Borders.Outside(position))
            {
                Resting[held.Id] = now + Catch.Row(held.Kind).Rest;
                Release(held, now);
                return;
            }

            var t = held.Air ? AirTwister(held.Pull) : Twister(held.Pull);
            double gravity = -Physics.gravity.y;
            bool lifts = !held.Lifted && Catch.Distance(t, position) <= (held.Air ? Flying.LiftRadius(t, position) : Catch.LiftRadius(held.Kind, t));
            if (held.Air && !held.Lifted)
            {
                held.Deep = Flying.Deep(t, position) > 0;
                // It has just been thrown: only the funnel itself takes it again, and only once it flies.
                if (Resting.TryGetValue(held.Id, out var until) && now < until
                    && !(lifts && Catch.Distance(t, position) <= Flying.BodyRadius(t, position) && Aircraft.Flown(held.Vehicle) && !Aircraft.Coming(held.Vehicle) && AirThrows.TryGetValue(held.Id, out var last) && now - last.At >= Flying.BodyRest(last.Throws)))
                {
                    if (held.Deep && Aircraft.Flown(held.Vehicle) && !Aircraft.Coming(held.Vehicle)) Aircraft.Drag(held.Vehicle, held.Main, t, now, false);
                    return;
                }
            }
            bool leaving = Borders.Leaving(t);
            lifts &= !leaving && !Borders.Outside(position);
            if (lifts)
            {
                held.Lifted = true;
                held.LiftedAt = now;
                held.CameInAt = position.Y - t.Foot.Y;
                Lifts++;
                if (held.Air)
                {
                    held.Ride = new Flying.Ride(t.Super, (uint)(Luck.Next01() * uint.MaxValue));
                    if (held.Aboard) Plugin.Write.LogInfo($"the tornado took {held.Vehicle.name} with someone in it at {held.CameInAt:F0} m, {held.Main.velocity.magnitude:F0} m/s");
                }
                if (held.Boat) Plugin.Write.LogInfo($"the tornado took {held.Vehicle.name} {(held.Aboard ? "with someone in it" : "with nobody in it")} from {position.Y - PathBuilder.SeaLevel:F0} m over the sea, {held.Main.velocity.magnitude:F0} m/s");
                var axis = new Vector3((float)Luck.Range(-1, 1), (float)Luck.Range(-1, 1), (float)Luck.Range(-1, 1));
                var spin = Catch.Row(held.Kind);
                held.Main.AddTorque(axis.normalized * (float)Luck.Range(spin.SpinFrom, spin.SpinTo), ForceMode.VelocityChange);
            }
            if (held.Air)
            {
                if (held.Lifted)
                {
                    Aircraft.Hold(held.Vehicle, held.Main);
                    if (!held.Aboard) Water.Hanging.Carry(held.Owner, held.Vehicle, held.Main);
                }
                else if (Aircraft.Flown(held.Vehicle))
                {
                    if (held.Deep) Aircraft.Drag(held.Vehicle, held.Main, t, now);
                    held.Pushed |= held.Deep;
                    return;
                }
            }
            else if (held.Lifted)
            {
                held.Claim = held.Claim ?? Claims.Open(held.Main);
                if (!held.Aboard) Water.Hanging.Carry(held.Owner, held.Vehicle, held.Main);
                // A small thing at the fall cap still moves its own width in a step, so it is swept along its way.
                var modes = Falls.TryGetValue(held.Id, out var before) ? before.Modes : held.Vehicle ? null : Sweeping(held.Bodies);
                if (held.Boat && !held.Aboard && !before.Boat && held.Main.drag > AirDrag)
                {
                    before.Boat = held.Vehicle;
                    before.Drag = held.Main.drag;
                }
                if (before.Boat && !held.Aboard) held.Main.drag = AirDrag;
                Falls[held.Id] = new Fall
                {
                    Main = held.Main, Bodies = held.Bodies, Until = now + FallCare, Vehicle = held.Vehicle, Modes = modes, Boat = before.Boat, Drag = before.Drag,
                };
            }
            var velocity = Plain(held.Main.velocity);
            V3 whirl = default, hit = default;
            var a = held.Air && held.Lifted ? held.Ride.Step(t, position, velocity, held.CameInAt, now - held.LiftedAt, held.Half, gravity,
                                                             held.Way ?? (held.Way = new Climb()), now, Ground.Feel, out whirl, out hit)
                  : held.Lifted ? Catch.Lifted(held.Kind, t, position, velocity, held.Half, held.Spread, gravity,
                                             held.Kind == CatchKind.Occupied ? held.Way ?? (held.Way = new Climb()) : null, now, Ground.Feel)
                                : Catch.Outer(held.Kind, t, position, velocity, gravity, 0, held.Boat);
            Push(held, Unity(a), ForceMode.Acceleration);
            held.Pushed = true;

            if (!held.Lifted) return;
            if (held.Air)
            {
                Aircraft.Whirl(held.Main, whirl, hit);
                if (!held.Burst && now - held.LiftedAt >= held.Ride.BurstsAt)
                {
                    held.Burst = true;
                    Aircraft.BlowUp(held.Vehicle);
                    return;
                }
            }
            var row = Catch.Row(held.Kind);
            if (!leaving && (held.Air ? !held.Ride.Over(t, position, held.CameInAt, now - held.LiftedAt)
                : !Catch.HighEnough(held.Kind, t, position, held.ThrowAt)
                && now - held.LiftedAt < Catch.HoldFor(held.Kind, t, held.ThrowAfter))) return;
            var outward = Catch.Clear(position, Catch.Outward(t, position), Sheltered);
            var thrown = held.Air ? Flying.Fling(t, outward) : Catch.Throw(held.Kind, t.Strength, outward);
            // With someone aboard, down on land if any direction has it, a boat on the water. All of it inside the walls.
            if (held.Air) thrown = Flying.Landing(position, velocity, thrown, gravity, Ground.Terrain);
            else if (held.Kind == CatchKind.Occupied)
                thrown = Catch.Landing(position, velocity, thrown, gravity, Ground.Terrain, t.Super ? Catch.FallMost : double.PositiveInfinity, held.Boat);
            else if ((_job == JobKind.Good || _job == JobKind.Partly) && (held.Vehicle || Jobs.IsGoods(held.Owner)))
                // A job may need it, and in the sea it is gone.
                thrown = Catch.Landing(position, velocity, thrown, gravity, Ground.Terrain, Catch.FallMost, held.Boat);
            else thrown = Catch.Inside(position, velocity, thrown, gravity);
            if (!held.Air) Push(held, Unity(thrown), ForceMode.VelocityChange);
            if (held.Boat) Plugin.Write.LogInfo($"the tornado threw {held.Vehicle.name} at {position.Y - PathBuilder.SeaLevel:F0} m over the sea after {now - held.LiftedAt:F1} s");
            double rest = row.Rest;
            if (held.Air)
            {
                int throws = AirThrows.TryGetValue(held.Id, out var before) && now - before.At < AirForgets ? before.Throws + 1 : 1;
                AirThrows[held.Id] = (throws, now);
                if (held.Aboard) Plugin.Write.LogInfo($"the tornado threw {held.Vehicle.name} at {position.Y - t.Foot.Y:F0} m after {now - held.LiftedAt:F1} s");
                rest = Flying.Rest(throws);
            }
            Resting[held.Id] = now + rest;
            Release(held, now, thrown);
        }

        private static void Push(Held held, Vector3 force, ForceMode mode)
        {
            foreach (var body in held.Bodies)
                if (body && !body.isKinematic) body.AddForce(force, mode);
        }

        // ------------------------------------------------------------------ falling

        private static readonly List<int> Landings = new List<int>();

        private static void Soften(double now)
        {
            Landings.Clear();
            foreach (var pair in Falls)
            {
                var fall = pair.Value;
                bool lifted = Entries.TryGetValue(pair.Key, out var held) && held.Lifted;
                if (!fall.Main || (!lifted && (now > fall.Until || Landed(fall.Main) || Deep(fall.Main) || (fall.Boat && Afloat(fall.Main)) || Claims.Foreign(fall.Main, out _))))
                {
                    Landings.Add(pair.Key);
                    continue;
                }
                foreach (var body in fall.Bodies) PlayerCatch.Slow(body);
            }
            foreach (int id in Landings)
            {
                Unsweep(Falls[id]);
                Falls.Remove(id);
            }
        }

        private static CollisionDetectionMode[] Sweeping(Rigidbody[] bodies)
        {
            var modes = new CollisionDetectionMode[bodies.Length];
            for (int i = 0; i < bodies.Length; i++)
            {
                if (!bodies[i]) continue;
                modes[i] = bodies[i].collisionDetectionMode;
                if (!bodies[i].isKinematic) bodies[i].collisionDetectionMode = CollisionDetectionMode.Continuous;
            }
            return modes;
        }

        private const float AirDrag = 0.05f;

        // On the sea as it is, waves and all.
        private static bool Afloat(Rigidbody boat)
        {
            Vector3 at = boat.worldCenterOfMass, velocity = boat.velocity;
            double t = Time.fixedTime, step = Time.fixedDeltaTime;
            return CatchRules.AfloatAgain(at.y, velocity.y, Weather.ModSea.Height(at.x, at.z, t),
                                          Weather.ModSea.Height(at.x - velocity.x * step, at.z - velocity.z * step, t - step), step);
        }

        private static void Unsweep(Fall fall)
        {
            // With someone at the wheel the game has set its own by now.
            if (fall.Boat && fall.Main && !Candidates.Occupied(fall.Boat)) fall.Main.drag = fall.Drag;
            for (int i = 0; fall.Modes != null && i < fall.Modes.Length; i++)
                if (fall.Bodies[i]) fall.Bodies[i].collisionDetectionMode = fall.Modes[i];
        }

        private static bool Landed(Rigidbody main)
        {
            if (main.velocity.y > 0.5f) return false;
            foreach (var hit in Physics.RaycastAll(main.worldCenterOfMass, Vector3.down, Down, Ground.Solid, QueryTriggerInteraction.Ignore))
                if (hit.collider.attachedRigidbody != main) return true;
            return false;
        }

        /// <summary>Whether a car whose fall is held back is here.</summary>
        internal static bool FallingAt(Vector3 at)
        {
            foreach (var fall in Falls.Values)
                if (fall.Vehicle && fall.Main && (fall.Main.worldCenterOfMass - at).sqrMagnitude < 36f) return true;
            return Aircraft.FallingAt(at);
        }

        // ------------------------------------------------------------------ letting go

        private static void Release(Held held, double now, V3 thrown = default)
        {
            if (held.Air && held.Lifted)
                Aircraft.LetGo(held.Vehicle, held.Main, held.Pull != null && held.Pull.Vortex.Entry.Plan.Kind == TornadoKind.Super, thrown, now);
            if (Entries.TryGetValue(held.Id, out var current) && current == held) Entries.Remove(held.Id);
            Claims.Close(ref held.Claim);
            held.Replaced?.Dispose();
            held.Replaced = null;
            // A vehicle keeps our hold until it has settled; the care takes it from there.
            if (held.Vehicle && Holds.ContainsKey(held.Vehicle.GetInstanceID()))
                TrafficCare.Add(held.Vehicle, held.Traffic && held.Pushed, now);
        }

        /// <summary>Everything at once, when the event ends or the world or the mod goes away.</summary>
        internal static void ReleaseAll()
        {
            // After every tornado, also one that lifted nothing: that is when the reasons matter.
            if (_nextScan > 0)
                Plugin.Write.LogInfo($"the tornado lifted {Lifts} times, replaced {Swapped}; traffic back {TrafficCare.Returned}, " +
                    $"recycled {TrafficCare.Recycled}; longest look round {LongestScan:F1} ms; left for their scripts: " +
                    (Candidates.Unknown.Count == 0 ? "none" : string.Join(", ", Candidates.Unknown)) +
                    "; not on the harmless list: " + (Candidates.Unlisted.Count == 0 ? "none" : string.Join(", ", Candidates.Unlisted)) +
                    "; refused: " + (Candidates.Refused.Count == 0 ? "none"
                                     : string.Join(", ", Candidates.Refused.Select(r => $"{r.Key} {r.Value}"))));
            foreach (var held in Entries.Values)
            {
                held.Replaced?.Dispose();
                Claims.Close(ref held.Claim);
            }
            Aircraft.End();
            Entries.Clear();
            foreach (var id in Holds.Keys.ToList())
            {
                try { Unhold(id); }
                catch (Exception e) { Plugin.Write.LogError($"A vehicle kept the tornado's hold: {e}"); }
            }
            Holds.Clear();
            foreach (var fall in Falls.Values) Unsweep(fall);
            Falls.Clear();
            TrafficCare.Clear();
            if (_handle) Object.Destroy(_handle);
            _handle = null;
            Ignored.Clear();
            Resting.Clear();
            AirThrows.Clear();
            Owners.Clear();
            _discs.Clear();
            Sheltered.Clear();
            Candidates.Forget();
            Jobs.Forget();
            Copies.Clear();
            Forget();
            _rounds = 0;
            Lifts = Swapped = Steps = 0;
            LongestScan = Over = 0;
            StepMs = 0;
            _nextScan = _nextShelter = _nextSweep = _nextFliers = 0;
        }
    }
}
