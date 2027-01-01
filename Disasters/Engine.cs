using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using Disasters.Flood;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters
{
    internal enum EnginePhase { Idle, Running, Ending }

    /// <summary>Every live tornado's decided facts. All changes to what runs go through <see cref="Engine.Apply"/>, so
    /// another machine could be handed the same.</summary>
    internal sealed class EventState
    {
        internal readonly List<VortexEntry> Vortexes = new List<VortexEntry>();
    }

    /// <summary>Starts, runs and stops tornados.</summary>
    internal static class Engine
    {
        internal static int MostAtOnce => Settings.MostAtOnce.Value;
        private const float LinecastRise = 15f;

        internal static readonly EventClock Clock = new EventClock();

        internal sealed class Live
        {
            internal Vortex Vortex;
            internal VortexView View;
            /// <summary>The last answer of <see cref="ObjectCatch.Twister"/>, and the age it is for.</summary>
            internal Twister Known;
            internal double Force;
            internal double Age = double.NaN;
        }

        internal static readonly List<Live> Vortexes = new List<Live>();
        /// <summary>The event's warning level (<see cref="Warning"/>), of the tornados or the flood: what the storm and the sky
        /// go by.</summary>
        internal static double WarningLevel =>
            Math.Max(Warning.Level(Vortexes.Select(v => v.Vortex.Entry), Clock.Now), FloodEvent.WarningLevel);
        internal static EnginePhase Phase { get; private set; }

        private static ModScope _scope;
        private static IEnumerator _loading;
        private static bool _loadFailed;

        /// <summary>No tornado can come: the model didn't load.</summary>
        internal static bool Broken => _loadFailed;
        private static int _nextId = 1;
        private static uint _nextSeed;
        private static double _nextGate, _nextWaterGate, _nextGooGate;
        private static string _refusal;
        private static EnginePhase _shownPhase;
        private static double _nextRefresh;

        // The last summon starts in this world, so the next one comes from somewhere else.
        private const int RememberedStarts = 4;
        private static readonly Queue<Point2> RecentStarts = new Queue<Point2>();
        private static int _startsWorld;

        private static StopCalm _calm;

        // ------------------------------------------------------------------ the tick

        internal static void Tick(float seconds)
        {
            try
            {
                Clock.Advance(seconds);
                Preload();
                LookAssets.Preload();
                OwnSounds.Preload();
                Rooms.Tick(seconds);
                if (Vortexes.Count > 0) Run(seconds);
                else if (_scope != null)
                {
                    // The storm goes with the last tornado; the scope stays until the last vehicle has been seen to.
                    Storm.Release();
                    if (!ObjectCatch.Busy) End();
                }
                Storm.Tick();
                CalmSea();
                GateHighWater();
                GateGoo();
                FloodEvent.Tick();
                ObjectCatch.BackupFirstSave(Clock.Now);
                RandomEvents.Tick(seconds);
                Sirens.Tick(seconds);
                if (TornadoSound.Level > 0f) Weather.ModSea.OtherWind(Mathf.Clamp01(TornadoSound.Level / 0.35f));
                NearView.Tick(seconds);
                WindLitter.Tick(seconds);
                GroundDust.Tick(seconds);
                Spout.Tick(seconds);
                RefreshMenu();
            }
            catch (Exception e)
            {
                Plugin.Write.LogError($"The tornado stopped after an error: {e}");
                End();
            }
        }

        private static void CalmSea()
        {
            var hurry = _calm.Step(Clock.Now, Vortexes.Any(v => !v.Vortex.Entry.EndedAt.HasValue) || FloodEvent.StormWanted);
            if (hurry == null) return;
            // Our own storm may still be in the sky for a moment; the game's is left to be met.
            Weather.ModSea.Settle(hurry.Value && Storm.State == StormState.Ours, hurry.Value ? StopCalm.Seconds : 0);
        }

        // Once a second too: a leak, or what is left of one, goes when the mod or the game no longer allows it.
        private static void GateGoo()
        {
            if (Clock.Now < _nextGooGate) return;
            _nextGooGate = Clock.Now + 1;
            bool online = !OnlineGate.Allows(out _);
            if (Goo.GooEvent.Live && (online || !Settings.ActiveHere)) Goo.GooEvent.Stop(online);
        }

        // As Run's own check, also with no tornado live: a raised sea goes down when the mod or the game no longer allows it.
        private static void GateHighWater()
        {
            if ((!Water.HighWater.On && !FloodEvent.Live && !Water.Mess.Any) || Clock.Now < _nextWaterGate) return;
            _nextWaterGate = Clock.Now + 1;
            bool online = !OnlineGate.Allows(out _);
            if (!online && Settings.ActiveHere) return;
            FloodEvent.Stop(online ? FloodStop.Friend : FloodStop.Asked);
            Water.HighWater.StopSoon();
        }

        internal static void FixedTick()
        {
            if (_scope == null || !Net.IsAuthority) return;
            try
            {
                PlayerCatch.Step(Clock.Now);
            }
            catch (Exception e)
            {
                Plugin.Write.LogError($"The tornado stopped after an error: {e}");
                End();
                return;
            }
            try
            {
                ObjectCatch.Step(Clock.Now);
                WindPush.Step(Clock.Now);
                Bangs.Step();
                Spout.Step();
            }
            catch (Exception e)
            {
                Plugin.Write.LogError($"The tornado stopped after an error: {e}");
                End();
            }
        }

        private static void Preload()
        {
            if (TornadoModel.Prefab || _loadFailed || (_loading == null && !Settings.ActiveHere)) return;
            if (_loading == null)
                _loading = TornadoModel.Load(error =>
                {
                    _loadFailed = true;
                    Plugin.Write.LogError("The tornado model didn't load: " + error);
                });
            if (!_loading.MoveNext()) _loading = null;
        }

        private static void Run(float seconds)
        {
            if (Clock.Now >= _nextGate)
            {
                _nextGate = Clock.Now + 1;
                Walls.Read();
                // A friend without the mod can't see what would throw them, so it ends; so it does when Disasters is switched
                // off. Over a few seconds, not at once: the fall cap has to stay for someone high up.
                if (!OnlineGate.Allows(out _) || !Settings.ActiveHere) StopTornados();
            }
            bool over = false;
            RankByCamera();
            for (int i = 0; i < Vortexes.Count; i++)
            {
                var live = Vortexes[i];
                var vortex = live.Vortex;
                double before = vortex.Age;
                vortex.Update(Clock.Now, seconds);
                if (before < 0 && vortex.Age >= 0 && !vortex.Entry.EndedAt.HasValue) ReAim(vortex.Entry);
                // A later one of a random group, before its own warning: there is nothing of it yet.
                if (live.View == null && vortex.Waiting && vortex.Life.Phase == TornadoPhase.Gone) { }
                else if (live.View == null) live.View = new VortexView(vortex, i, SoundPlaces[i]);
                else live.View.Update(Clock.Now, i, SoundPlaces[i], Hidden(vortex, CameraDistances[i]));
                over |= vortex.Over;
            }
            if (Net.IsAuthority) DecideEnds();
            if (over)
            {
                var next = Copy();
                foreach (var live in Vortexes)
                    if (live.Vortex.Over) next.Vortexes.Remove(live.Vortex.Entry);
                Apply(next);
            }
            Bangs.Tick();
            Phase = Vortexes.Count == 0 ? EnginePhase.Idle
                  : Vortexes.All(v => v.Vortex.Entry.EndedAt.HasValue) ? EnginePhase.Ending : EnginePhase.Running;
            if (Vortexes.Count == 0 && !ObjectCatch.Busy) End();
        }

        // The host says when one dies by itself. It goes into the entry, so another machine can be told.
        private static void DecideEnds()
        {
            Watchers.Tick(Clock.Now);
            foreach (var live in Vortexes)
            {
                var vortex = live.Vortex;
                var e = vortex.Entry;
                if (e.EndedAt.HasValue || e.DiesAt.HasValue) continue;
                var cause = e.Plan.Due(vortex.Age, vortex.Unseen(Clock.Now));
                if (cause == EndCause.None) continue;
                e.Die(Clock.Now, cause);
                Plugin.Write.LogInfo($"tornado {e.Id} begins to die at age {vortex.Age:F0}: " +
                    (cause == EndCause.OffTheMap ? "off the map" : cause == EndCause.LastLimit ? "the last limit" : "nobody sees it") +
                    $", at ({vortex.Foot.x:F0}, {vortex.Foot.z:F0})");
            }
        }

        // No camera at all is no reason to hide it.
        private static bool Hidden(Vortex vortex, float distance) =>
            distance < 1e6f && distance > NearMath.Shown(RenderSettings.fog ? RenderSettings.fogEndDistance : 1e6,
                                                         vortex.Entry.Plan.Kind == TornadoKind.Super, vortex.Life.Height, vortex.Life.Tall);

        // By list index: each one's distance to the nearest camera, and its place in that order (nearest is 0).
        private static readonly List<float> CameraDistances = new List<float>();
        private static readonly List<int> SoundPlaces = new List<int>();

        private static void RankByCamera()
        {
            CameraDistances.Clear();
            SoundPlaces.Clear();
            var cameras = ModCameras.All;
            foreach (var live in Vortexes)
            {
                var foot = live.Vortex.Foot;
                float nearest = float.MaxValue;
                for (int i = 0; i < cameras.Count; i++)
                {
                    var camera = cameras[i];
                    if (!camera.IsValid || !camera.Camera.isActiveAndEnabled) continue;
                    var eye = camera.Camera.transform.position;
                    nearest = Math.Min(nearest, new Vector2(eye.x - foot.x, eye.z - foot.z).magnitude);
                }
                // One that hasn't begun to form never makes a nearer live one quieter.
                CameraDistances.Add(live.Vortex.Waiting ? 1e7f + Math.Min(nearest, 1e6f) : nearest);
            }
            for (int i = 0; i < CameraDistances.Count; i++)
            {
                int place = 0;
                for (int j = 0; j < CameraDistances.Count; j++)
                    if (CameraDistances[j] < CameraDistances[i] || (CameraDistances[j] == CameraDistances[i] && j < i)) place++;
                SoundPlaces.Add(place);
            }
        }

        private static void ReAim(VortexEntry entry)
        {
            var plan = entry.Plan;
            var target = default(TargetPlayer);
            bool found = false;
            var players = Players(true);
            // The one nearest to where the path was headed.
            var aim = plan.Path.At(plan.Path.ArrivalAge);
            foreach (var p in players)
            {
                if (!Targets.CanFollow(p)) continue;
                if (found && p.Point.DistanceTo(aim) >= target.Point.DistanceTo(aim)) continue;
                target = p;
                found = true;
            }
            var others = new List<Neighbour>();
            // A summoned one follows its player; the spacing rule is only for those that came by themselves.
            foreach (var live in Vortexes)
            {
                if (plan.Summoned) break;
                var e = live.Vortex.Entry;
                if (e != entry && !e.EndedAt.HasValue) others.Add(new Neighbour { Plan = e.Plan, Born = e.Born, Target = e.Target });
            }
            bool again = RandomEvent.ReAim(plan, entry.Born, entry.Target, target.Key, found ? target.Point : default, found, others);
            if (again) entry.Target = target.Key;
            Plugin.Write.LogInfo($"tornado {entry.Id} touched down; " + (again
                ? $"aimed again, {plan.Path.Start.DistanceTo(target.Point):F0} m from its player"
                : "keeps its path"));
        }

        // ------------------------------------------------------------------ the one way anything changes

        private static EventState Copy()
        {
            var state = new EventState();
            foreach (var live in Vortexes) state.Vortexes.Add(live.Vortex.Entry);
            return state;
        }

        internal static void Apply(EventState state)
        {
            for (int i = Vortexes.Count - 1; i >= 0; i--)
            {
                var id = Vortexes[i].Vortex.Entry.Id;
                if (state.Vortexes.Any(v => v.Id == id)) continue;
                Vortexes[i].View?.Destroy();
                Vortexes.RemoveAt(i);
            }
            foreach (var entry in state.Vortexes)
            {
                var live = Vortexes.FirstOrDefault(v => v.Vortex.Entry.Id == entry.Id);
                if (live != null) { live.Vortex.Set(entry); continue; }
                var vortex = new Vortex(entry);
                vortex.Update(Clock.Now, 0f);
                Vortexes.Add(new Live { Vortex = vortex });
            }
            if (Vortexes.Count > 0 && Phase == EnginePhase.Idle) Phase = EnginePhase.Running;
        }

        // ------------------------------------------------------------------ starting

        /// <summary>Why the last summon started nothing, or null.</summary>
        internal static string LastRefusal { get; private set; }

        /// <summary>Why one of this kind can't be started now, or null. Stopped ones don't count for a supertornado.</summary>
        internal static string Refusal(ModPlayer presser, TornadoKind kind = TornadoKind.Normal)
        {
            return Refusals.Of(new SummonFacts
            {
                Active = Settings.ActiveHere, WhyOff = Settings.WhyOff, Online = OnlineGate.Allows(out var reason) ? null : reason ?? "Not in this online game",
                Island = ModWorld.Kind == WorldKind.Island, Tornados = Settings.Tornados.Value, LoadFailed = _loadFailed,
                Loaded = TornadoModel.Prefab, Super = kind == TornadoKind.Super, Supertornados = Settings.Supertornados.Value,
                Running = Vortexes.Count, Most = MostAtOnce,
                Asked = presser != null, Player = presser != null ? Read(presser) : default, Place = () => PlaceOf(presser),
            });
        }

        /// <summary>Tornados a player asked for: each starts anywhere round them and comes toward them. As many as asked and
        /// the world still allows; the first is returned.</summary>
        /// <param name="yaw">Their camera's yaw in degrees, for the message that says which side.</param>
        /// <param name="camera">Where they look from, for a start they can see.</param>
        internal static TornadoPlan Summon(ModPlayer presser, double yaw, Vector3 camera, uint? seed = null,
                                           TornadoKind? kind = null, double? height = null, double? stay = null, int count = 1)
        {
            var chosen = kind ?? TornadoKind.Normal;
            LastRefusal = null;
            Walls.Read();
            var refusal = Refusal(presser, chosen);
            if (refusal != null) return Refuse(presser, refusal);
            var at = Read(presser).Point;
            double warning = Warning.Seconds();
            TornadoPlan first = null;
            List<Point2> apart = null;
            bool sirens = false;
            int came = 0, most = Math.Max(1, Math.Min(count, MostAtOnce - Vortexes.Count));
            for (int i = 0; i < most; i++)
            {
                uint s = i == 0 && seed.HasValue ? seed.Value : NextSeed();
                var players = Points();
                var avoid = StartsToAvoid(out var heights);
                // Spacing goes by when they arrive, this one's warning included.
                var arrivals = Arrivals(warning);
                Func<TornadoPath, bool> clear = path =>
                {
                    var start = path.Start;
                    float ground = Ground.Terrain(start.X, start.Z, out var h) ? (float)Math.Max(h, PathBuilder.SeaLevel)
                                                                              : (float)PathBuilder.SeaLevel;
                    return !Physics.Linecast(camera, new Vector3((float)start.X, ground + LinecastRise, (float)start.Z),
                        LayerMask.GetMask("Building", "World", "WorldLarge", "Road", "Terrain"), QueryTriggerInteraction.Ignore);
                };
                var plan = TornadoPlan.Summon(s, chosen, at, yaw, Ground.Terrain, clear, height, players, avoid, arrivals, heights, stay);
                // The first takes the sirens: with its warning on, the others find them taken.
                bool siren = warning > 0 && Sirens.Free;
                if (!Start(plan, target: (int)presser.NetworkId, warning: warning, siren: siren)) break;
                Remember(plan, at, yaw, avoid);
                came++;
                if (first != null) continue;
                first = plan;
                apart = avoid;
                sirens = siren && Sirens.Audible;
            }
            if (first == null) return null;
            Announce(presser, first, came, at, yaw, warning, sirens);
            Storm.Request();
            return first;
        }

        internal static TornadoPlan Refuse(ModPlayer presser, string reason)
        {
            LastRefusal = reason;
            Plugin.Write.LogInfo($"no tornado: {reason}{Where(presser)}");
            if (presser != null) ModNotify.Show(Plugin.Instance, presser, ModNotifyPlace.UpperCenter, reason);
            ModMenu.Refresh();
            return null;
        }

        // Every live tornado's foot and start, and the last few summons' starts.
        private static List<Point2> StartsToAvoid(out List<double> heights)
        {
            var world = UnitySingleton<WorldManager>.Instance;
            int id = world ? world.GetInstanceID() : 0;
            if (id != _startsWorld) { RecentStarts.Clear(); _startsWorld = id; }
            var avoid = new List<Point2>(RecentStarts);
            // Those before have gone: only the least distance to them.
            heights = avoid.Select(_ => 0.0).ToList();
            foreach (var live in Vortexes)
            {
                var foot = live.Vortex.Foot;
                avoid.Add(new Point2(foot.x, foot.z));
                avoid.Add(live.Vortex.Entry.Plan.Path.Start);
                // One for each of the two.
                heights.Add(live.Vortex.Entry.Plan.Height);
                heights.Add(live.Vortex.Entry.Plan.Height);
            }
            return avoid;
        }

        /// <summary>Whether a warning with the sirens is on.</summary>
        internal static bool Warned => Warning.Running(Vortexes.Select(v => v.Vortex.Entry), Clock.Now) || FloodEvent.Warned;

        // Seconds from the end of the new one's warning until each live tornado is closest to its player.
        private static List<double> Arrivals(double warning)
        {
            var arrivals = new List<double>();
            foreach (var live in Vortexes)
            {
                var e = live.Vortex.Entry;
                if (e.EndedAt.HasValue) continue;
                double wait = e.Born + e.Plan.Buildup + e.Plan.Path.ArrivalAge - Clock.Now;
                if (wait > 0) arrivals.Add(wait - warning);
            }
            return arrivals;
        }

        // Which side of the player a start is, as their camera looks, and its bearing in degrees.
        private static string SideOf(Point2 start, Point2 at, double yaw, out double bearing)
        {
            // Degrees clockwise from north (+z), as the camera's yaw is.
            bearing = (Math.Atan2(start.X - at.X, start.Z - at.Z) * 180 / Math.PI + 360) % 360;
            double turn = ((bearing - yaw) % 360 + 360) % 360;
            return turn <= 45 || turn >= 315 ? "ahead" : turn < 135 ? "to your right" : turn <= 225 ? "behind you" : "to your left";
        }

        // Each start is kept for the next one's spacing, and logged.
        private static void Remember(TornadoPlan plan, Point2 at, double yaw, List<Point2> avoid)
        {
            var start = plan.Path.Start;
            RecentStarts.Enqueue(start);
            while (RecentStarts.Count > RememberedStarts) RecentStarts.Dequeue();
            string side = SideOf(start, at, yaw, out var bearing);
            string compass = Compass[(int)Math.Round(bearing / 45) % Compass.Length];
            double nearest = avoid.Count == 0 ? -1 : avoid.Min(p => p.DistanceTo(start));
            Plugin.Write.LogInfo($"summon: start: {(plan.Path.Faults == 0 ? "no faults" : plan.Path.Why)}; " +
                (nearest < 0 ? "no other start" : $"{nearest:F0} m from the nearest other start") + $"; {compass} of the player, {side}");
        }

        // It can start behind the player, so a message says which side. One message, however many came.
        private static void Announce(ModPlayer presser, TornadoPlan plan, int came, Point2 at, double yaw, double warning, bool sirens)
        {
            string side = SideOf(plan.Path.Start, at, yaw, out _);
            string what = plan.Kind == TornadoKind.Super ? "A supertornado" : "A tornado";
            string from = side == "ahead" ? "from ahead" : side == "behind you" ? "from behind you" : "from your " + side.Substring("to your ".Length);
            string text = sirens ? $"Sirens! {what} is coming {from}"
                : warning > 0 ? $"The wind is picking up: {char.ToLowerInvariant(what[0])}{what.Substring(1)} is coming {from}"
                : $"{what} is forming {side}";
            if (came > 1)
                text = (sirens ? "Sirens! " : "") + $"{came} {(plan.Kind == TornadoKind.Super ? "supertornados" : "tornados")} are coming, the first {from}";
            ModNotify.Show(Plugin.Instance, presser, ModNotifyPlace.UpperCenter, text);
        }

        private static readonly string[] Compass = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

        /// <summary>A tornado that comes by itself, heading for a player.</summary>
        internal static TornadoPlan StartNatural(uint? seed = null, TornadoKind? kind = null, double? height = null)
        {
            if (Refusal(null) != null) return null;
            uint s = seed ?? NextSeed();
            var chosen = kind ?? TornadoKind.Normal;
            var targets = Targets.Deal(Players(true), 1, new Rng(s ^ 0x1b873593));
            if (targets.Count == 0) return null;
            var plan = TornadoPlan.Natural(s, chosen, targets[0].Point, Ground.Terrain, height, Points());
            if (!Start(plan, target: targets[0].Key, warning: Warning.Seconds())) return null;
            Storm.Request();
            return plan;
        }

        /// <summary>Starts a plan as it is; <paramref name="age"/> skips into its life (negative is the buildup). Without
        /// one, the buildup begins after <paramref name="warning"/> seconds; with one, the caller has put the wait in.
        /// <paramref name="siren"/>: the sirens may sound in that warning, if their pause is over.</summary>
        internal static bool Start(TornadoPlan plan, double? age = null, int target = 0, double warning = 0, bool siren = true)
        {
            if (_scope == null)
            {
                // The mod's scope, not the world file's: a game mode ends those at once, and a tornado has to fade.
                if (!Settings.File.ActiveHere) return false;
                var scope = ModScope.Begin(Plugin.Instance, "tornado");
                _scope = scope;
                // Runs after the undo below: whatever that let go of has the game's controls back by now.
                scope.OnEnd(Claims.EndAll);
                ObjectCatch.BackupOnce();
                Walls.Read();
                scope.OnEnd(() =>
                {
                    // Also reached when the world unloads: gone at once.
                    _scope = null;
                    Storm.Release();
                    PlayerCatch.ReleaseAll();
                    ObjectCatch.ReleaseAll();
                    Apply(new EventState());
                    Phase = EnginePhase.Idle;
                });
                _nextGate = Clock.Now + 1;
            }
            siren &= warning > 0 && Sirens.Free;
            var next = Copy();
            var entry = new VortexEntry
            {
                Id = _nextId++,
                Order = next.Vortexes.Count(v => !v.EndedAt.HasValue),
                Plan = plan,
                Target = target,
                Born = age.HasValue ? Clock.Now - plan.Buildup - age.Value : Clock.Now + warning,
                Warning = warning,
                Siren = siren,
            };
            next.Vortexes.Add(entry);
            Apply(next);
            Phase = EnginePhase.Running;
            if (Vortexes.Count == 1 && Net.IsAuthority) ObjectCatch.Warm(Vortexes[0]);
            Plugin.Write.LogInfo($"tornado {entry.Id}: {plan.Kind}{(plan.Summoned ? " summoned" : "")}, seed {plan.Seed}, " +
                $"{plan.Tall:F0} m tall, size {plan.Height:F0}, starts at ({plan.Path.Start.X:F0}, {plan.Path.Start.Z:F0}), {plan.Path.Speed:F1} m/s, " +
                $"arrives {plan.Path.ArrivalAge:F0} s after touchdown, may die unseen from {plan.Stay:F0} s, leaves the map at {plan.Path.OutAge:F0} s; " +
                $"warning {warning:F0} s{(entry.Siren ? " with sirens" : "")}, then forms for {plan.Buildup:F0} s");
            return true;
        }

        private static uint NextSeed()
        {
            if (_nextSeed == 0) _nextSeed = (uint)DateTime.UtcNow.Ticks;
            return _nextSeed += 0x9e3779b9u;
        }

        // ------------------------------------------------------------------ stopping

        /// <summary>Ends everything: every tornado and the flood.</summary>
        internal static void StopAll()
        {
            Goo.GooEvent.Stop(false);
            if (Vortexes.Any(v => !v.Vortex.Entry.EndedAt.HasValue)) _calm.Stopped(Clock.Now);
            StopTornados();
            FloodEvent.Stop(FloodStop.Asked);
            Water.HighWater.StopSoon();
        }

        /// <summary>A game mode took control: everything stops now, before the mode's script runs. Its storm goes at once too, or a
        /// script that sets the weather would take our storm for the weather from before.</summary>
        internal static void ModeChanged()
        {
            if (!ModGameMode.Running || Settings.ActiveHere || !Net.IsAuthority || ModWorld.Kind != WorldKind.Island) return;
            StopAll();
            Storm.End();
        }

        /// <summary>Ends every tornado over a few seconds, from the shape it has now.</summary>
        internal static void StopTornados()
        {
            var next = new EventState();
            foreach (var live in Vortexes)
            {
                var e = live.Vortex.Entry;
                if (!e.EndedAt.HasValue)
                {
                    e.EndFrom = live.Vortex.Life;
                    e.EndedAt = Clock.Now;
                    Plugin.Write.LogInfo($"tornado {e.Id} stopped at age {live.Vortex.Age:F1}");
                }
                next.Vortexes.Add(e);
            }
            if (next.Vortexes.Count == 0) return;
            Apply(next);
            Phase = EnginePhase.Ending;
        }

        /// <summary>Takes away the ones that came by themselves: their storm was refused.</summary>
        internal static void DropRandom()
        {
            var next = Copy();
            next.Vortexes.RemoveAll(v => !v.Plan.Summoned);
            Apply(next);
            // The next tick ends the scope, once traffic care is done with it.
            if (Vortexes.Count == 0) Phase = EnginePhase.Idle;
        }

        /// <summary>Removes everything at once.</summary>
        internal static void End()
        {
            Bangs.End();
            WindPush.End();
            WindLitter.End();
            GroundDust.End();
            Spout.End();
            Rooms.End();
            _scope?.End();
            PlayerCatch.ReleaseAll();
            Phase = EnginePhase.Idle;
        }

        // ------------------------------------------------------------------ players

        /// <param name="places">Look also at what kind of place each is in.</param>
        internal static List<TargetPlayer> Players(bool places = false)
        {
            var list = new List<TargetPlayer>();
            foreach (var p in Net.LocalPlayers)
            {
                var read = Read(p);
                if (places) read.Place = PlaceOf(p);
                list.Add(read);
            }
            return list;
        }

        // Every living local player, for the kinds that must not start near any of them.
        private static List<Point2> Points()
        {
            var list = new List<Point2>();
            foreach (var p in Players())
                if (p.HasPosition && !p.Dead) list.Add(p.Point);
            return list;
        }

        // By player: where they were when it was last looked at. A menu page asks for each of its buttons.
        private static readonly Dictionary<uint, (Vector3 At, float Time, Place Place)> Places = new Dictionary<uint, (Vector3, float, Place)>();

        internal static Place PlaceOf(ModPlayer player)
        {
            if (!(player.Position is Vector3 at)) return Place.Open;
            if (Places.TryGetValue(player.NetworkId, out var last) && Time.unscaledTime - last.Time < 0.5f && (last.At - at).sqrMagnitude < 0.01f) return last.Place;
            var controller = ModInterop.As<PlayerController>(player.GameController);
            var character = controller != null ? controller.GetPlayerCharacter() : null;
            var place = Ground.PlaceOf(at + Vector3.up, character ? character.transform : null);
            Places[player.NetworkId] = (at, Time.unscaledTime, place);
            return place;
        }

        private static string Where(ModPlayer player)
        {
            if (player == null) return "";
            if (!(player.Position is Vector3 at)) return "; no position";
            var read = Read(player);
            return $"; player at ({at.x:F0}, {at.y:F0}, {at.z:F0}), {PlaceOf(player)}" + (read.Seated ? ", seated" : "") + (read.Dead ? ", dead" : "")
                   + (read.InCutscene ? ", in a cutscene" : "") + $", ground {read.Ground:F0}";
        }

        private static string _greyed;

        /// <summary>A greyed button is never pressed, so its reason goes to the log when the page shows it, once until it
        /// changes.</summary>
        internal static void Greyed(ModPlayer player, string reason)
        {
            if (reason == _greyed) return;
            _greyed = reason;
            if (reason != null) Plugin.Write.LogInfo($"the summon button is greyed: {reason}{Where(player)}");
        }

        internal static TargetPlayer Read(ModPlayer player)
        {
            var read = new TargetPlayer { Key = (int)player.NetworkId, Ground = double.NaN };
            var position = player.Position;
            if (!position.HasValue) return read;
            var at = position.Value;
            read.HasPosition = true;
            read.X = at.x;
            read.Y = at.y;
            read.Z = at.z;
            read.Dead = player.IsDead == true;
            read.InCutscene = player.InCutscene == true;
            read.Seated = player.IsSeated == true;
            if (Ground.Terrain(at.x, at.z, out var h)) read.Ground = h;
            var controller = ModInterop.As<PlayerController>(player.GameController);
            var character = controller != null ? controller.GetPlayerCharacter() : null;
            if (character)
            {
                read.UnderCover = Ground.UnderRoof(at + Vector3.up, character.transform);
            }
            return read;
        }

        // ------------------------------------------------------------------ text

        internal static IEnumerable<string> Debug()
        {
            yield return $"phase {Phase}, clock {Clock.Now:F1}, gate {(OnlineGate.Allows(out var reason) ? "open" : reason)}, wind {TornadoSound.Level:F2}";
            yield return RandomEvents.Debug();
            yield return Sirens.Debug();
            yield return FloodEvent.Debug();
            yield return Goo.GooEvent.Debug();
            foreach (var live in Vortexes)
            {
                var v = live.Vortex;
                yield return $"{v.Entry.Id} {v.Entry.Plan.Kind} {v.Life.Phase} age {v.Age:F1}/{v.Entry.Plan.Life:F0} {(v.Entry.DiesAt.HasValue ? v.Entry.Cause.ToString() : $"stays to {v.Entry.Plan.Stay:F0}")} {v.Life.Tall:F0} m tall, size {v.Life.Height:F0} " +
                             $"wind {v.Life.Wind:F2} breeze {v.Life.Breeze:F2} " +
                             $"w {v.Life.Width:F2} l {v.Life.Length:F2} power {v.Life.Power:F2} at ({v.Foot.x:F0}, {v.Foot.y:F0}, {v.Foot.z:F0})";
            }
        }

        private static void RefreshMenu()
        {
            if (Clock.Now < _nextRefresh) return;
            _nextRefresh = Clock.Now + 0.5;
            string refusal = Refusal(null) + "|" + Refusal(null, TornadoKind.Super) + "|" + FloodEvent.Refusal(null) + "|" + FloodEvent.Live
                + "|" + FloodEvent.GoesOn;
            // Stop all is greyed by the phase, the summon buttons by their refusals.
            if (Phase == _shownPhase && refusal == _refusal) return;
            _shownPhase = Phase;
            _refusal = refusal;
            ModMenu.Refresh();
        }
    }
}
