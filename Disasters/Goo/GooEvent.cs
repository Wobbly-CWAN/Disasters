using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    internal enum Landing { Ground, Water, Picture }

    /// <summary>One blob in the air.</summary>
    internal sealed class Flying
    {
        internal GooBlob Blob;
        internal Vector3 From, To, Normal = Vector3.up;
        internal double Flight, Launched;
        /// <summary>Its own arc: see <see cref="GooPlan.At"/>.</summary>
        internal double Loft = 1, Side;
        internal Landing Kind;
        /// <summary>Its fall has been heard, or won't be.</summary>
        internal bool Whistled;
    }

    /// <summary>Where a splat lies.</summary>
    internal struct SplatPlace
    {
        internal Vector3 Point, Normal, Travel;
        internal float Radius;
        /// <summary>The moving thing it sticks to, or null.</summary>
        internal Transform On;
        internal uint Seed;
        /// <summary>The layer of what it lies on, -1 unknown.</summary>
        internal int Layer;
    }

    /// <summary>The goo leak on the game's side: summoned, run in the physics step, drawn in the frame. What is still to be
    /// seen when it ends by itself stays with <see cref="GooView"/>.</summary>
    internal static class GooEvent
    {
        private const float Shown = 6f, Sky = 600f, Down = 700f, Off = 1f, FitReach = 2.5f;
        /// <summary>A splat's body radius as a share of its blob's width.</summary>
        private const float SplatShare = (float)PoolRules.SplatShare, Small = 0.8f, Smaller = 0.6f, Bent = 0.4f, Wall = 0.5f;
        private const int Misses = 3;

        // A leader's aim, which its followers land by.
        private static readonly Vector3[] Aims = new Vector3[64];
        private static readonly bool[] Aimed = new bool[64];
        /// <summary>Where each leader comes down, x and z.</summary>
        private static readonly Vector2[] Lands = new Vector2[64];
        /// <summary>Followers turned from a roof to the ground.</summary>
        internal static int Steered { get; private set; }

        private static GooPlan _plan;
        private static double _age;
        /// <summary>When the clean-up began.</summary>
        private static double _cleanFrom = double.NaN;
        private static bool _failed, _shaking;
        private static double _stoppedAt = double.PositiveInfinity;
        private static int _next, _nextBurst, _turn;
        private static float _nextTell, _nextStatus;
        private static readonly List<Flying> InAir = new List<Flying>();
        private static readonly HashSet<uint> Known = new HashSet<uint>();

        internal static bool Live => _plan != null;
        internal static bool Alarming => _plan != null && _plan.AlarmAt(_age) && _age < _stoppedAt && Sirens.Wanted;
        /// <summary>In the near silence before the blow.</summary>
        internal static bool Hushed => _plan != null && GooSoundRules.Hushed(_age, _plan.Bursts[0].Time, _stoppedAt);
        /// <summary>The share of its level the alarm keeps now; a clog's first gurgle comes 2.6 s before its cough.</summary>
        internal static float AlarmShare => _plan == null ? 1f : (float)GooSoundRules.AlarmShare(_age,
            _plan.Coughs.Count > 0 ? _plan.Coughs[0].Time - 2.6 : _plan.Bursts[0].Time, _plan.Bursts[0].Time, _stoppedAt);
        internal static bool Sputtering => _plan != null && Phase < GooPhase.CleanUp;
        /// <summary>For the self-test: the whole of it, the clean-up too.</summary>
        internal static bool Cleaning => Phase == GooPhase.CleanUp;
        /// <summary>The chimneys have blown: the leak's first burst has left.</summary>
        internal static bool Erupted => _plan != null && _nextBurst > 0;
        internal static GooPhase Phase =>
            _plan == null ? GooPhase.Over : !double.IsNaN(_cleanFrom) ? GooPhase.CleanUp : _age < _plan.Begins(GooPhase.Sputter) ? GooPhase.Warning
            : _age < _plan.Begins(GooPhase.Tail) ? GooPhase.Sputter : GooPhase.Tail;
        /// <summary>How many have begun, ever.</summary>
        internal static int Begun { get; private set; }
        internal static bool Broken => _failed;
        /// <summary>Why the last summon started nothing, or null.</summary>
        internal static string LastRefusal { get; private set; }

        // For the self-test.
        internal static double Age => _age;
        internal static double StoppedAt => _stoppedAt;
        internal static GooPlan Plan => _plan;
        internal static IReadOnlyList<Flying> Flights => InAir;
        internal static int Launched { get; private set; }
        internal static int Landed { get; private set; }
        internal static int OnGround { get; private set; }
        internal static int OnWater { get; private set; }
        /// <summary>Blobs that landed and left a puddle, an owed one, a splat or a slick.</summary>
        internal static int Marked { get; private set; }
        private static int _marks;

        internal static void Bind() => ModWorld.Unloading += _ =>
        {
            Over();
            _failed = false;
            Step(GooMops.Forget);
            Step(GooBar.Forget);
            Step(GooTrucks.Forget);
        };

        /// <summary>The mod is going.</summary>
        internal static void Quit() => Over();

        // ------------------------------------------------------------------ starting

        /// <summary>Why none can be called now, or null. Changes nothing.</summary>
        internal static string Refusal(ModPlayer presser)
        {
            if (!Settings.ActiveHere) return Settings.WhyOff ?? "Disasters is off in this world";
            if (!OnlineGate.Allows(out var reason)) return reason ?? "Not in this online game";
            if (ModWorld.Kind != WorldKind.Island) return "Only on the island";
            if (_failed) return GooTexts.Error;
            if (Sputtering) return GooTexts.Running;
            if (Engine.Vortexes.Count > 0 || Flood.FloodEvent.Live || Water.HighWater.On) return GooTexts.Other;
            if (presser == null) return null;
            var player = Engine.Read(presser);
            if (!player.HasPosition) return "Wait until you are in the world";
            if (player.Dead) return "Wait until you are back on your feet";
            return player.InCutscene ? "Not during a cutscene" : null;
        }

        internal static bool Summon(ModPlayer presser, GooSize size, uint? seed = null)
        {
            LastRefusal = null;
            var refusal = Refusal(presser);
            if (refusal != null)
            {
                LastRefusal = refusal;
                Plugin.Write.LogInfo($"no goo leak: {refusal}");
                if (presser != null) Tell(presser, refusal);
                ModMenu.Refresh();
                return false;
            }
            try { Begin(seed ?? (uint)DateTime.UtcNow.Ticks, size); }
            catch (Exception e) { Fail(e); }
            return _plan != null;
        }

        private static void Begin(uint seed, GooSize size)
        {
            // Before anything in the world changes; once per loaded world, whichever disaster comes first.
            ObjectCatch.BackupOnce();
            // The last one's goo sinks away.
            GooClean.Drop();
            Puddles.Fade(3f);
            GooTouch.NewLeak();
            _cleanFrom = double.NaN;
            _plan = new GooPlan(seed, size);
            _age = 0;
            _stoppedAt = double.PositiveInfinity;
            _next = _nextBurst = _turn = 0;
            Launched = Landed = OnGround = OnWater = Steered = Marked = 0;
            InAir.Clear();
            GooHits.Clear();
            GooPool.Reset();
            Array.Clear(Aimed, 0, Aimed.Length);
            Begun++;
            GooSounds.Begin();
            GooView.Begin(_plan);
            GooCover.Begin(_plan);
            Step(() => GooVapour.Begin(_plan));
            Step(GooFog.Begin);
            Step(GooTrucks.Alarm);
            // The crews' streets are read with the alarm: reading them takes some 30 ms, once a world (fix-6 F2).
            if (Net.IsAuthority) Step(() => RoadCache.Step(null));
            Shake(true);
            Known.Clear();
            foreach (var player in Net.LocalPlayers) Known.Add(player.NetworkId);
            All(GooTexts.Warning(_plan.WindFrom));
            Plugin.Write.LogInfo($"goo leak: {size}, seed {seed}, wind from the {_plan.WindFrom} {_plan.WindStrength:F2}, " +
                                 $"{_plan.Bursts.Count} bursts, {_plan.Blobs.Count} blobs ({Kinds(_plan)}){Players()}");
            ModMenu.Refresh();
        }

        private static string Kinds(GooPlan plan) =>
            $"{plan.Blobs.Count(b => b.Kind == PoolRules.Leader)} leaders, {plan.Blobs.Count(b => b.Kind == PoolRules.Near)} near, " +
            $"{plan.Blobs.Count(b => b.Kind == PoolRules.Stray)} strays";

        private static string Players()
        {
            var said = "";
            foreach (var player in Net.LocalPlayers)
                said += $"; player {player.NetworkId} at {(player.Position.HasValue ? player.Position.Value.ToString() : "nowhere")}";
            return said;
        }

        // ------------------------------------------------------------------ running

        internal static void FixedStep()
        {
            if (!Net.IsAuthority) return;
            if (_plan == null)
            {
                // Cars that are still green.
                if (GooTouch.Busy) GooTouch.Step();
                return;
            }
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            GooSlow.Begin(began);
            try
            {
                var before = Phase;
                _age += Time.fixedDeltaTime;
                if (Phase != before) Plugin.Write.LogInfo($"goo leak: {Phase} at age {_age:F0}");
                if (before == GooPhase.Sputter && Phase == GooPhase.Tail) Shake(false);
                Launch();
                for (int i = InAir.Count - 1; i >= 0; i--)
                {
                    var one = InAir[i];
                    if (_age - one.Launched < one.Flight) continue;
                    InAir.RemoveAt(i);
                    Land(one);
                }
                bool nothingLeft = _next >= _plan.Blobs.Count || !_plan.Launches(_plan.Blobs[_next]);
                bool done = Phase == GooPhase.Tail || !double.IsPositiveInfinity(_stoppedAt);
                if (Puddles.Count > 0 || GooTouch.Busy || GooCover.Rules != null) GooTouch.Step();
                if (Puddles.Count > 0) Puddles.Step();
                if (Phase == GooPhase.CleanUp)
                {
                    if (Time.time >= _nextStatus) Status();
                    GooClean.Step(Time.fixedDeltaTime);
                    if (GooClean.Ledger.AllLeft <= 1e-6 && Puddles.Count == 0)
                    {
                        GooClean.End();
                        Finish();
                    }
                }
                else
                {
                    // Mops outlive a leak: they wipe while this one still spits.
                    if ((Puddles.Count > 0 || GooCover.Rules != null) && GooMops.Mops.Count > 0) GooClean.WipeEarly(Time.fixedDeltaTime);
                    if (done && nothingLeft && InAir.Count == 0)
                    {
                        if (Puddles.Count == 0 && (GooCover.Rules == null || !GooCover.On)) Finish();
                        else
                        {
                            _cleanFrom = _age;
                            GooClean.Begin();
                            Status();
                            Plugin.Write.LogInfo(GooPool.Report());
                        }
                    }
                }
            }
            catch (Exception e) { Fail(e); }
            GooSlow.Mark(GooSlow.Part.Step);
            GooSlow.End(began, _age);
            Cost.Add(Cost.Slot.Goo, began);
        }

        // Every half minute of the clean-up: what each player has round them.
        private static void Status()
        {
            _nextStatus = Time.time + 30f;
            foreach (var player in Net.LocalPlayers)
            {
                var at = player.Position;
                string where = at.HasValue ? at.Value.ToString() : "nowhere";
                int loaded = 0, parked = 0;
                foreach (var p in Puddles.List)
                {
                    if (p.Parked) parked++;
                    if (Puddles.Loaded(p)) loaded++;
                }
                float nearest = at.HasValue && GooPool.GooNear(at.Value, float.MaxValue, out var goo)
                    ? Vector3.Distance(at.Value, goo) : float.MaxValue;
                int mops = GooMops.Count, held = 0;
                float free = float.MaxValue;
                foreach (var mop in GooMops.Mops)
                {
                    if (GooMops.Holder(mop.Object) != null) held++;
                    else if (at.HasValue) free = Mathf.Min(free, Vector3.Distance(at.Value, mop.Object.transform.position));
                }
                Plugin.Write.LogInfo($"goo clean-up at age {_age:F0}: player {player.NetworkId} at {where}; puddles {loaded} loaded, {parked} parked, " +
                                     $"nearest {Metres(nearest)}; mops {mops}, {held} held, nearest free {Metres(free)}; " +
                                     $"trucks: town {Metres(GooTrucks.NearestTo(at, false))}, plant {Metres(GooTrucks.NearestTo(at, true))}; " +
                                     $"workers {GooCrew.Counts()}; {GooClean.Ledger.Percent}% gone, " +
                                     FormattableString.Invariant($"cover {GooClean.Ledger.CoverLeft:F1}/{GooClean.Ledger.CoverLaid:F1}, ahead {GooClean.Ledger.Ahead:F1}"));
            }
        }

        private static string Metres(float d) => d == float.MaxValue ? "none" : $"{d:F0} m";

        private static void Launch()
        {
            var blobs = _plan.Blobs;
            while (_next < blobs.Count && blobs[_next].Launch <= _age && _plan.Launches(blobs[_next]))
            {
                var blob = blobs[_next++];
                var one = Resolve(blob);
                InAir.Add(one);
                Launched++;
            }
            while (_nextBurst < _plan.Bursts.Count && _plan.Bursts[_nextBurst].Time <= _age
                   && _plan.Bursts[_nextBurst].Time <= _stoppedAt)
            {
                var burst = _plan.Bursts[_nextBurst++];
                GooView.Burst(burst.Chimney, burst.Blobs);
            }
        }

        // Where it will come down, decided as it leaves: the player it is bound to can run.
        private static Flying Resolve(GooBlob blob)
        {
            Vector3 aim;
            bool follows = blob.Kind != PoolRules.Leader;
            bool known = follows && Aimed[blob.Leader];
            // Only a leader takes a player's turn.
            var bound = !follows && blob.Aim == GooAim.Player ? NextPlayer() : null;
            if (known) aim = Aims[blob.Leader];
            else if (bound.HasValue) aim = bound.Value;
            else if (blob.Aim == GooAim.Plant)
            {
                var plant = _plan.PlantAim;
                aim = new Vector3((float)plant.X, 0f, (float)plant.Z);
            }
            else
            {
                var site = SirenPlan.Sites[blob.Site];
                aim = new Vector3((float)site.X, (float)site.Y, (float)site.Z);
            }
            if (!follows)
            {
                Aims[blob.Index] = aim;
                Aimed[blob.Index] = true;
            }
            float x = aim.x + (float)blob.OffX, z = aim.z + (float)blob.OffZ;
            var one = new Flying { Blob = blob, Launched = _age };
            bool hit = Physics.Raycast(new Vector3(x, Sky, z), Vector3.down, out var info, Down, Ground.Solid, QueryTriggerInteraction.Ignore);
            if (!follows) Lands[blob.Index] = new Vector2(x, z);
            else if (known && hit && Roof(info.point))
            {
                // A follower bound for a roof slides off it: the nearest ground along eight ways, its own way from
                // its leader's landing (a stray: its aim) first, 5 m at a time.
                var pivot = blob.Kind == PoolRules.Near ? Lands[blob.Leader] : new Vector2(aim.x, aim.z);
                var way = new Vector2(x - pivot.x, z - pivot.y).normalized;
                if (way == Vector2.zero) way = Vector2.up;
                // Its own steps, or the slid ones lie on rings and spokes.
                var slide = new Rng(_plan.Seed ^ 0x2e95u ^ unchecked((uint)blob.Index * 2654435761u));
                float hand = (float)slide.Sign(), ox = x, oz = z;
                bool found = false;
                for (int step = 1; step <= SteerSteps && !found; step++)
                    for (int turn = 0; turn < 8 && !found; turn++)
                    {
                        float bend = hand * turn * Mathf.PI / 4f + (float)slide.Range(-0.35, 0.35), c = Mathf.Cos(bend), s = Mathf.Sin(bend);
                        float out_ = (step - (float)slide.Range(0, 0.8)) * SteerStep;
                        float tx = ox + (way.x * c - way.y * s) * out_, tz = oz + (way.x * s + way.y * c) * out_;
                        if (!Physics.Raycast(new Vector3(tx, Sky, tz), Vector3.down, out var other, Down, Ground.Solid,
                                             QueryTriggerInteraction.Ignore) || Roof(other.point)) continue;
                        x = tx;
                        z = tz;
                        info = other;
                        found = true;
                        Steered++;
                    }
            }
            bool lake = Ground.Lake(x, z);
            if (lake || Weather.ModSea.Depth(x, z) > 0.5 && (!hit || info.point.y < Weather.ModSea.Surface(x, z) - 0.3))
            {
                one.Kind = Landing.Water;
                one.To = new Vector3(x, (float)(lake ? Ground.Level(x, z) : Weather.ModSea.Surface(x, z)), z);
            }
            else if (hit)
            {
                one.Kind = Landing.Ground;
                one.To = info.point;
                one.Normal = info.normal;
            }
            else
            {
                one.Kind = Landing.Picture;
                one.To = new Vector3(x, Ground.Terrain(x, z, out var h) ? (float)h : aim.y, z);
            }
            var chimney = GooPlan.Chimneys[blob.Chimney];
            var rng = new Rng(_plan.Seed ^ 0x70b3u ^ unchecked((uint)blob.Index * 2654435761u));
            double a = rng.Range(0, 2 * Math.PI), r = chimney.Radius * Math.Sqrt(rng.Next01());
            one.From = new Vector3((float)(chimney.X + r * Math.Cos(a)), (float)chimney.Y, (float)(chimney.Z + r * Math.Sin(a)));
            float across = new Vector2(one.To.x - one.From.x, one.To.z - one.From.z).magnitude;
            var arc = new Rng(_plan.Seed ^ 0x5a17u ^ unchecked((uint)blob.Index * 2654435761u));
            one.Flight = GooPlan.Flight(across) * arc.Range(0.85, 1.2);
            one.Loft = arc.Range(0.75, 1.3);
            one.Side = arc.Range(-0.08, 0.08);
            return one;
        }

        private const int SteerSteps = 6;
        private const float SteerStep = 5f;

        // High over the terrain: goo there is not a puddle.
        private static bool Roof(Vector3 at) => Ground.Terrain(at.x, at.z, out var ground) && at.y - ground > GooPlan.HighMost;

        // The players in turn; null with nobody to aim at.
        private static Vector3? NextPlayer()
        {
            var there = Net.LocalPlayers.Where(p => p.Position.HasValue && p.IsDead != true && p.InCutscene != true)
                .Select(p => p.Position.Value).ToList();
            return there.Count == 0 ? (Vector3?)null : there[_turn++ % there.Count];
        }

        internal static void Land(Flying one)
        {
            if (_plan == null) return;
            Landed++;
            GooView.Landed(one);
            int marks = _marks;
            if (one.Kind == Landing.Ground)
            {
                OnGround++;
                if (PoolRules.Owed(false, true, Puddles.Ground(one.To))) Owe(one);
                else Splats(one);
                // Only the leading blobs knock over.
                if (one.Blob.Kind == PoolRules.Leader) GooHits.Land(one.To, one.Blob);
                else GooHits.TintNear(one.To);
            }
            else if (one.Kind == Landing.Water)
            {
                OnWater++;
                if (GooView.Slick(one.To, one.Blob)) _marks++;
                GooHits.TintNear(one.To);
            }
            else Owe(one);
            if (_marks != marks) Marked++;
            // The cover's site under it lands with it (plan-goo-15 3).
            if (one.Kind != Landing.Water) GooPool.CoverClaim(one.To, 8f, GooCover.Since);
        }

        // Nothing is loaded where it came down.
        private static void Owe(Flying one)
        {
            var place = new SplatPlace
            {
                Point = one.To, Normal = Vector3.up, Travel = Vector3.down, Radius = (float)one.Blob.Size * SplatShare,
                Seed = SplatShape.Seed(_plan.Seed, one.Blob.Index), Layer = -1,
            };
            if (Puddles.Owe(place, PoolRules.Weight(one.Blob.Kind, _plan.Nears)) != null) _marks++;
        }

        /// <summary>Owed goo, now that its place is loaded: laid as a landing would be, or taken off.</summary>
        internal static void Place(Puddle p)
        {
            var at = p.Place.Point;
            bool hit = Physics.Raycast(new Vector3(at.x, Sky, at.z), Vector3.down, out var info, Down, Ground.Solid, QueryTriggerInteraction.Ignore);
            bool water = Ground.Lake(at.x, at.z)
                         || Weather.ModSea.Depth(at.x, at.z) > 0.5 && (!hit || info.point.y < Weather.ModSea.Surface(at.x, at.z) - 0.3);
            if (hit && !water)
            {
                var place = new SplatPlace
                {
                    Point = info.point, Normal = info.normal, Travel = p.Place.Travel, Radius = p.Place.Radius, Seed = p.Place.Seed,
                    Layer = info.collider.gameObject.layer,
                };
                if (Lay(ref place, place.Radius, info.rigidbody, out var wide) && Puddles.Draw(p, place, wide))
                {
                    p.Unplaced = p.Parked = false;
                    GooPool.OwedPlaced++;
                    return;
                }
                GooView.Splat(place);
            }
            GooPool.OwedDried++;
            // Not laid, so Frame has nothing to count when it goes.
            p.Unplaced = false;
            Puddles.Take(p, p.Amount, water);
        }

        // ------------------------------------------------------------------ where a splat goes

        private static int _moving;
        /// <summary>The layers of the things that move: what a splat rides on.</summary>
        internal static int Moving => _moving != 0 ? _moving : _moving = LayerMask.GetMask("DynamicObject", "Vehicle");
        internal static int Sticky => Ground.Solid | Moving;

        private static Vector3 Point(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
        private static V3 Point(Vector3 v) => new V3(v.x, v.y, v.z);

        private static void Splats(Flying one)
        {
            var from = Point(_plan.At(Point(one.From), Point(one.To), one.Flight, one.Flight - 0.6, one.Loft, one.Side));
            var way = one.To - from;
            var travel = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.down;
            uint seed = SplatShape.Seed(_plan.Seed, one.Blob.Index);
            double weight = PoolRules.Weight(one.Blob.Kind, _plan.Nears);
            // Only a leader stops at what stands in its way (a wall, a car): its followers come down behind it, on the
            // ground they were bound for, or a street between houses would stay dry.
            if (one.Blob.Kind != PoolRules.Leader
                || !Physics.Raycast(from, travel, out var hit, way.magnitude + 3f, Sticky, QueryTriggerInteraction.Ignore) || Player(hit.collider))
                Splat(one.To, one.Normal, travel, (float)one.Blob.Size * SplatShare, null, seed, -1, weight);
            else Splat(hit.point, hit.normal, travel, (float)one.Blob.Size * SplatShare, hit.rigidbody, seed, hit.collider.gameObject.layer, weight);

            if (one.Normal.y < Wall || one.Blob.Kind != PoolRules.Leader) return;
            var rng = new Rng(seed ^ 0x1177u);
            for (int i = 0; i < 3; i++)
            {
                double a = rng.Range(0, 2 * Math.PI);
                var out_ = new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a));
                float radius = (float)rng.Range(0.4, 0.8);
                if (!Physics.Raycast(one.To + Vector3.up, out_, out var wall, 6f, Ground.Solid, QueryTriggerInteraction.Ignore)
                    || wall.normal.y >= Wall) continue;
                Splat(wall.point, wall.normal, out_, radius, null, unchecked(seed + (uint)(i + 1) * 7919u), wall.collider.gameObject.layer,
                      GooPlan.CarWeight);
            }
        }

        // A splat lies on things, never on people.
        internal static bool Player(Collider collider) => collider.GetComponentInParent<PlayerCharacter>();

        // Fitted to what is round the hit: the plane through nine rays, else smaller, else a small one as it is.
        internal static void Splat(Vector3 at, Vector3 normal, Vector3 travel, float radius, Rigidbody body, uint seed, int layer = -1,
                                   double weight = 1)
        {
            var place = new SplatPlace { Point = at, Normal = normal, Travel = travel, Radius = radius, Seed = seed, Layer = layer };
            _marks++;
            // Without a leak (the self-test's pictures) a splat only looks.
            if (Lay(ref place, radius, body, out var wide) && _plan != null
                && Puddles.Add(place, weight, false, CleanRules.NoPlayer, wide) != null) return;
            GooView.Splat(place);
        }

        // Settled or fitted on what it hit; whether it stays, and how wide its disc in a pool would be (0: none).
        private static bool Lay(ref SplatPlace place, float radius, Rigidbody body, out float wide)
        {
            wide = 0f;
            if (place.Normal.y >= Wall) Settle(ref place, radius);
            else if (!Fit(ref place, radius) && !Fit(ref place, radius * Smaller)) place.Radius = Small;
            bool moving = body && !body.isKinematic;
            if (moving) place.On = body.transform;
            bool counts = Counts(place, moving);
            if (_plan != null && GooPool.Working && PoolRules.Poolable(place.Normal.y, moving, counts, false))
            {
                // The blob's own width, not what the ground shrank its splat to.
                float disc = (float)(radius * PoolRules.WideBy);
                if (GooPool.Fits(place, disc)) wide = disc;
            }
            return counts;
        }

        private static bool Counts(SplatPlace place, bool moving)
        {
            bool road = place.Layer >= 0 && (place.Layer == LayerMask.NameToLayer("Road") || place.Layer == LayerMask.NameToLayer("Terrain"));
            bool known = Ground.Terrain(place.Point.x, place.Point.z, out var ground);
            return PuddleRules.Counts(moving, place.Normal.y >= 0.5f, road, known, known ? place.Point.y - ground : 0);
        }

        /// <summary>One a green car leaves behind: on what is under this point, if nothing lies there yet.</summary>
        internal static void CarSplat(Vector3 over, Vector3 way, uint number, uint driver)
        {
            if (_plan == null) return;
            // Why one is missing from a trail; a leak's budget keeps these few.
            if (!Physics.Raycast(over, Vector3.down, out var hit, 3f, Ground.Solid, QueryTriggerInteraction.Ignore))
            {
                Plugin.Write.LogInfo($"goo car splat {number} not laid: nothing within 3 m under {over}");
                return;
            }
            // A green car drives cleaned goo dirty again; where goo lies it leaves no splat.
            double back = GooPool.CoverSoil(hit.point, 2f);
            if (back > 0) GooClean.Ledger.Soil(0.25 * back);
            if (GooPool.CoverUnder(hit.point, 0.6f) != 0) return;
            foreach (var p in Puddles.List)
                if (Puddles.Loaded(p) && Vector3.Distance(p.Place.Point, hit.point) <= p.Body + 0.5)
                {
                    Plugin.Write.LogInfo($"goo car splat {number} not laid: goo lies there already, at {hit.point} (puddle {p.Id}, {(p.FromCar ? "a car's" : "laid")}, " +
                                         $"{Vector3.Distance(p.Place.Point, hit.point):F1} m from its middle, body {p.Body:F1})");
                    return;
                }
            var rng = new Rng(_plan.Seed ^ 0x3ca5u ^ unchecked(number * 2654435761u));
            var place = new SplatPlace
            {
                Point = hit.point, Normal = hit.normal, Travel = way, Radius = (float)rng.Range(0.7, 1.0),
                Seed = unchecked(_plan.Seed + number * 104729u), Layer = hit.collider.gameObject.layer,
            };
            if (!Counts(place, false) || Puddles.Add(place, GooPlan.CarWeight, true, driver) == null)
            {
                Plugin.Write.LogInfo($"goo car splat {number} not laid: it would not stay on {LayerMask.LayerToName(place.Layer)} at {hit.point}, normal {hit.normal}");
                return;
            }
            GooTouch.CarSplats++;
            GooSounds.Trail(hit.point);
        }

        /// <summary>For the self-test: a puddle where it says, by the way a landed blob's splat goes. Null when none was laid.</summary>
        internal static Puddle TestPuddle(Vector3 at, Vector3 normal, Vector3 travel, float radius)
        {
            int before = Puddles.Count;
            var ray = Physics.Raycast(at + normal, -normal, out var hit, FitReach, Sticky, QueryTriggerInteraction.Ignore);
            Splat(at, normal, travel, radius, null, unchecked(1234u + (uint)before * 7919u), ray ? hit.collider.gameObject.layer : -1);
            return Puddles.Count > before ? Puddles.List[Puddles.Count - 1] : null;
        }

        private static readonly Vector3[] Cross = new Vector3[4];

        /// <summary>A splat is a stiff disc: on curved ground it gets smaller until the ground stays this close to its plane,
        /// which its skirt still covers.</summary>
        private const float Curved = 0.12f, Shrunk = 0.75f, Above = 1.5f, Missed = 0.5f;
        private const int Shrinks = 3;

        private static void Settle(ref SplatPlace place, float radius)
        {
            Vector3 hit = place.Point, normal = place.Normal;
            var side = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var other = Vector3.Cross(side, normal);
            for (int shrink = 0; ; shrink++, radius *= Shrunk)
            {
                Vector3 centre = hit, sum = Vector3.zero, up = normal, at = hit;
                int found = 0, layer = place.Layer;
                if (Ground1(hit + normal * Above, normal, out var middle))
                {
                    centre = middle.point;
                    layer = middle.collider.gameObject.layer;
                }
                for (int i = 0; i < 4; i++)
                {
                    var off = (i < 2 ? side : other) * ((i & 1) == 0 ? -0.7f : 0.7f) * radius;
                    if (!Ground1(hit + off + normal * Above, normal, out var under)) continue;
                    Cross[i] = under.point;
                    sum += under.point;
                    found++;
                }
                float worst = Missed;
                if (found == 4)
                {
                    up = Vector3.Cross(Cross[1] - Cross[0], Cross[3] - Cross[2]).normalized;
                    if (Vector3.Dot(up, normal) < 0f) up = -up;
                    // The four's mean, on the line through the hit.
                    at = hit + normal * Vector3.Dot(sum / 4f - hit, normal);
                    worst = Mathf.Abs(Vector3.Dot(centre - at, up));
                    for (int i = 0; i < 4; i++) worst = Mathf.Max(worst, Mathf.Abs(Vector3.Dot(Cross[i] - at, up)));
                }
                if (worst > Curved && shrink < Shrinks) continue;
                place.Point = at;
                place.Normal = up;
                place.Radius = radius;
                place.Layer = layer;
                return;
            }
        }

        private static bool Ground1(Vector3 from, Vector3 normal, out RaycastHit hit) =>
            Physics.Raycast(from, -normal, out hit, 2f * Above, Sticky, QueryTriggerInteraction.Ignore);

        private static readonly Vector3[] Ring = new Vector3[8];

        private static bool Fit(ref SplatPlace place, float radius)
        {
            var normal = place.Normal;
            var side = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var other = Vector3.Cross(side, normal);
            int found = 0, missed = 0;
            bool middle = false;
            int layer = -1;
            Vector3 centre = default, sum = Vector3.zero;
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI / 4f;
                var on = i == 8 ? place.Point : place.Point + (side * Mathf.Cos(a) + other * Mathf.Sin(a)) * radius;
                if (!Physics.Raycast(on + normal * Off, -normal, out var hit, FitReach, Sticky, QueryTriggerInteraction.Ignore))
                {
                    missed++;
                    continue;
                }
                sum += hit.point;
                if (layer < 0 || i == 8) layer = hit.collider.gameObject.layer;
                if (i < 8) Ring[found++] = hit.point;
                else
                {
                    middle = true;
                    centre = hit.point;
                }
            }
            if (missed > Misses || found < 3) return false;
            var mean = sum / (found + (middle ? 1 : 0));
            // Newell's: the plane that the ring's points go round.
            var plane = Vector3.zero;
            for (int i = 0; i < found; i++)
            {
                Vector3 a = Ring[i] - mean, b = Ring[(i + 1) % found] - mean;
                plane += Vector3.Cross(a, b);
            }
            if (plane.sqrMagnitude < 1e-6f) return false;
            plane.Normalize();
            if (Vector3.Dot(plane, normal) < 0f) plane = -plane;
            for (int i = 0; i < found; i++)
                if (Mathf.Abs(Vector3.Dot(Ring[i] - mean, plane)) > Bent) return false;
            if (middle && Mathf.Abs(Vector3.Dot(centre - mean, plane)) > Bent) return false;
            place.Point -= plane * Vector3.Dot(place.Point - mean, plane);
            place.Normal = plane;
            place.Radius = radius;
            place.Layer = layer;
            return true;
        }

        // ------------------------------------------------------------------ the frame

        internal static void Tick()
        {
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            GooSlow.Begin(began);
            try
            {
                GooView.Preload();
                GooSites.Preload();
                GooSlow.Mark(GooSlow.Part.Preload);
                Puddles.Frame(Time.deltaTime);
                GooSlow.Mark(GooSlow.Part.Puddles);
                // Marks its own two parts.
                if (_plan != null && GooView.CoverDue) GooCover.Frame(_age + Mathf.Max(0f, Time.time - Time.fixedTime), _stoppedAt);
                GooPool.Frame();
                GooSlow.Mark(GooSlow.Part.Pool);
                if (_plan != null)
                {
                    GooView.Frame(_age + Mathf.Max(0f, Time.time - Time.fixedTime), _stoppedAt, InAir);
                    if (Time.unscaledTime >= _nextTell)
                    {
                        _nextTell = Time.unscaledTime + 1f;
                        foreach (var player in Net.LocalPlayers)
                            if (Known.Add(player.NetworkId)) Tell(player, GooTexts.Joined);
                    }
                }
                else GooView.Linger();
                GooSlow.Mark(GooSlow.Part.View);
                if (_plan == null || GooView.SoundsDue)
                    GooSounds.Frame(_plan != null ? InAir : null, _plan != null ? _age + Mathf.Max(0f, Time.time - Time.fixedTime) : 0,
                                    _plan?.Seed ?? 0, Time.deltaTime);
                GooSlow.Mark(GooSlow.Part.Sounds);
                GooBar.Frame(Time.deltaTime);
                GooSlow.Mark(GooSlow.Part.Bar);
                if (!Cleaning && Net.IsAuthority) GooMops.Tidy();
                GooSlow.Mark(GooSlow.Part.Mops);
                GooTrucks.Tick();
                GooSlow.Mark(GooSlow.Part.Trucks);
                GooAlarm.Tick(Time.deltaTime);
                GooSlow.Mark(GooSlow.Part.Alarm);
                long misty = System.Diagnostics.Stopwatch.GetTimestamp();
                GooVapour.Frame(Time.deltaTime);
                GooFog.Tick(Time.deltaTime);
                GooVapour.LastMs = (System.Diagnostics.Stopwatch.GetTimestamp() - misty) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                GooVapour.Timed++;
                GooSlow.Mark(GooSlow.Part.ViewVapour);
            }
            catch (Exception e) { Fail(e); }
            GooSlow.End(began, _age);
            Cost.Add(Cost.Slot.Goo, began);
        }

        // ------------------------------------------------------------------ stopping

        /// <summary>The leak is shut off: nothing more leaves, what flies still lands.</summary>
        internal static void Plug()
        {
            if (_plan == null) return;
            _plan.Plug(_age);
            _stoppedAt = Math.Min(_stoppedAt, _age);
            GooView.Stop(_age);
            Shake(false);
        }

        /// <summary>"Stop all", or a friend or the world's switch: also clears what is left of the last one.</summary>
        internal static void Stop(bool friend)
        {
            Step(GooTrucks.Release);
            if (_plan == null)
            {
                if (friend)
                {
                    Step(Puddles.Clear);
                    Step(GooTouch.Clear);
                    Step(GooSounds.Clear);
                    GooView.End();
                }
                else GooView.PopAll();
                return;
            }
            var phase = Phase;
            Plug();
            InAir.Clear();
            All(friend ? GooTexts.Friend : phase == GooPhase.Warning ? GooTexts.CalledOff : GooTexts.Ending);
            Plugin.Write.LogInfo($"goo leak: stopped at age {_age:F0}{(friend ? ", a friend" : "")}");
            // At once for a friend; else the blobs shrink away first.
            if (friend) Over();
            else
            {
                Step(GooClean.Drop);
                Step(GooTouch.Clear);
                // Puddles sink first; with none, what flies shrinks away.
                if (Puddles.Count > 0)
                {
                    Step(() => Puddles.Fade(3f));
                    Step(GooView.PopOnceDry);
                }
                else Step(GooView.PopAll);
                Finish();
            }
        }

        // It has ended: what is still to be seen stays with the view.
        private static void Finish()
        {
            Plugin.Write.LogInfo($"goo leak: over at age {_age:F0}: {Launched} left, {OnGround} on the ground, {OnWater} on water, " +
                                 $"{GooHits.Tinted} green, {GooHits.Knocked} knocked over");
            Step(() => Shake(false));
            Step(GooAlarm.Silence);
            Step(GooView.Release);
            Step(GooCover.Clear);
            _plan = null;
            _cleanFrom = double.NaN;
            InAir.Clear();
            Step(() => ModMenu.Refresh());
        }

        // All of it gone at once. Harmless twice.
        private static void Over()
        {
            Step(() => Shake(false));
            Step(GooAlarm.Silence);
            Step(GooClean.Drop);
            Step(GooCover.Clear);
            Step(GooVapour.Clear);
            Step(GooFog.End);
            Step(Puddles.Clear);
            Step(GooTouch.Clear);
            Step(GooView.End);
            Step(GooSounds.Clear);
            Step(GooHits.Clear);
            bool was = _plan != null;
            _plan = null;
            _cleanFrom = double.NaN;
            InAir.Clear();
            if (was) Step(() => ModMenu.Refresh());
        }

        private static void Step(Action step)
        {
            try { step(); }
            catch (Exception e) { Plugin.Write.LogWarning("the goo leak's clean-up: " + e); }
        }

        private static void Fail(Exception e)
        {
            Plugin.Write.LogError($"The goo leak stopped after an error: {e}");
            bool first = !_failed;
            _failed = true;
            Over();
            if (first) Step(() => All(GooTexts.Error));
        }

        // Only what we set shaking is stopped again.
        private static void Shake(bool on)
        {
            if (on == _shaking) return;
            try { Pipes(on); }
            catch (Exception e)
            {
                _shaking = false;
                Plugin.Write.LogWarning("the plant's pipes don't shake: " + e.Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Pipes(bool on)
        {
            if (on && Object.FindObjectOfType<PowerPlantJobMission>()) return;
            var pipes = Object.FindObjectOfType<PowerPlantPipes>();
            if (pipes) pipes.SetShaking(on);
            _shaking = on && pipes;
        }

        internal static void All(string text)
        {
            foreach (var player in Net.LocalPlayers) Tell(player, text);
        }

        internal static void Tell(ModPlayer player, string text) =>
            ModNotify.Show(Plugin.Instance, player, ModNotifyPlace.UpperCenter, text, new ModNotifyOptions { Seconds = Shown });

        internal static string Debug() =>
            _plan == null ? $"goo: none{GooView.Debug()}"
            : $"goo: {Phase} age {_age:F0}, wind from the {_plan.WindFrom} {_plan.WindStrength:F2}, " +
              $"{Launched} of {_plan.Blobs.Count} left, {Steered} steered off roofs, {InAir.Count} flying, {Puddles.List.Count(Puddles.Loaded)} puddles " +
              $"({Puddles.List.Count(p => p.Parked)} parked), {GooClean.Ledger.Percent}% gone, {GooTouch.Tracked} cars, " +
              $"{GooTouch.Budget.Left} car splats left{GooView.Debug()}";
    }
}
