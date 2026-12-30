using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
#if NET6_0_OR_GREATER
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif

namespace Disasters.Goo
{
    /// <summary>Crews already at work wherever goo lies (plan-goo-16): sites made where goo has landed and no camera can see them appear, a parked
    /// engine with a hose laid out, workers mopping, or both, gone when everyone is far. They wipe the cover for the look only:
    /// the bar never hears of them. The host's. Nothing here may end a leak.</summary>
    internal static class GooSites
    {
        /// <summary>A site.</summary>
        internal sealed class Camp
        {
            internal SiteRules.Site Def;
            internal int Kind, Workers;
            internal Vector3 Point;
            internal readonly List<GooCrew.Patch> Patches = new List<GooCrew.Patch>();
            internal GooTrucks.Made Truck;
            internal bool Finished, Gone;
            /// <summary>No goo within 60 m: its crew packs up (<see cref="Finished"/> is set too), and since when.</summary>
            internal bool Packing, SentAway;
            internal float PackedAt, NextSurvey;
            /// <summary>Not before this time does a look that finds nothing pack it up.</summary>
            internal float Grace;
            /// <summary>Its anchor is on a road.</summary>
            internal bool OnRoad;
            /// <summary>The laid hose: where it is stowed in the engine's frame, where its nozzle is, which way it points.</summary>
            internal FireTruckHose Hose;
            internal Vector3 Home, Nozzle;
            internal float Aim, NextAim, RelayAt, NextWipe;
            internal Rigidbody HoseBody;
            internal ConfigurableJoint HoseJoint;
            /// <summary>The nozzle's height over the ground, and the patch it was asked for.</summary>
            internal float NozzleY;
            internal GooCrew.Patch UnderAim;
            internal GooCrew.Patch AimAt;
            /// <summary>Since when the water has been on that patch, and how many it has cleaned.</summary>
            internal float AimSince;
            internal int HoseCleaned;
            internal bool Laid, HoseBroken;
            /// <summary>The hose's colliders, off while it is laid out.</summary>
            internal readonly List<Collider> Untouchable = new List<Collider>();
            /// <summary>Since when it has been behind everyone near; negative: it is not.</summary>
            internal float BehindSince = -1f;
            /// <summary>Its engine came in view and was taken back.</summary>
            internal bool Withdrawn;
            /// <summary>Since when none of its workers has been at its goo; negative: one is.</summary>
            internal float IdleSince = -1f;
            /// <summary>Made ahead of a walker, on their way.</summary>
            internal bool OnWay;
            /// <summary>The log said why its nozzle's worker isn't by it.</summary>
            internal bool SaidNozzle;
        }

        // The players' places and the way each last moved (none: zero), looked at once a second.
        private const int Walkers = 8;
        private static readonly Vector3[] At = new Vector3[Walkers], Way = new Vector3[Walkers];
        private static readonly int[] Still = new int[Walkers];
        private static int _walkers;
        /// <summary>Each walker's m/s, and the lead of the fastest.</summary>
        private static readonly float[] Pace = new float[Walkers];
        private static float _lead;
        private static float _nextWalk;

        private enum Step { Patches, Spot, Spawn, Coming, Workers }

        private sealed class Cleaned
        {
            internal bool Finished;
            internal float RetryAt;
            internal readonly List<(Vector3 At, float R)> Places = new List<(Vector3, float)>();
        }

        /// <summary>Metres the water lands ahead of its nozzle, and the nozzle goes at most from where it is stowed.</summary>
        private const float Ahead = 2.5f, HoseOut = 8f, AimRate = 25f, NozzleRate = 1f;

        /// <summary>A stowed hose's last drops are still a crew's for this long (they live 3 s).</summary>
        private const float Drops = 4f;

        internal static readonly List<Camp> Standing = new List<Camp>();
        private static readonly (FireTruckHose Hose, float Until)[] Stowed = new (FireTruckHose, float)[8];
        private static int _stowed;
        private static readonly Dictionary<long, Cleaned> Cells = new Dictionary<long, Cleaned>();
        // Ground: 0 not asked, 1 found there, 2 none.
        // Open: decided by the old rule, with no road near anybody.
        private static readonly Dictionary<long, (bool Has, SiteRules.Site Site, byte Ground, Vector3 At, bool Open)> Known =
            new Dictionary<long, (bool, SiteRules.Site, byte, Vector3, bool)>();
        private static bool _openGround;
        private static readonly List<Vector3> Roads = new List<Vector3>(64);
        private static readonly double[] RoadXZ = new double[32];
        private static readonly List<List<SiteRules.Candidate>> Seen = new List<List<SiteRules.Candidate>>();
        private static readonly List<List<SiteRules.Candidate>> PerCamera = new List<List<SiteRules.Candidate>>();
        private static readonly List<SiteRules.Site> Picks = new List<SiteRules.Site>();
        private static readonly List<(Vector3 At, float R)> Pieces = new List<(Vector3, float)>();
        private static readonly List<Vector3> Eyes = new List<Vector3>();
        private static readonly Func<Vector3, bool> Allowed = SiteAllowed;
        // The look round the cells, a few a frame: the cameras it is for, which one, and the cell it is at.
        private static readonly List<Vector3> ScanEyes = new List<Vector3>();
        private static bool _scanning;
        private static int _scanEye, _cx, _cz, _cx0, _cz0, _cx1, _cz1;
        private static int _ticks;

        private static CoverRules _rules;
        private static Camp _placing;
        private static Step _step;
        private static RoadSpot.Search _search;
        private static Vector3 _spot;
        private static Quaternion _turn;
        private static Vector3 _up;
        private static float _stepSince, _nextStep, _nextMake, _nextGo, _nextAgain, _nextSeek, _nextSound, _nextFlash, _window;
        // One site a look and one cleaned cell a call, in turn.
        private static int _goAt, _againAt;
        private static readonly List<Cleaned> AgainList = new List<Cleaned>();
        // The last cell of the scan was asked for the first time: no further one this tick.
        private static bool _scanHeavy;
        private static int _tried, _made, _drawn, _wiper, _ground;
        private static bool _broken, _phase, _saidLights, _spawning;
        // The crews ahead of a walker: the slot wanted and the one tried (0 near, 1 far), which place of it is tried next,
        // whose way it is, and when to look again.
        private static int _wayTry, _wayWalker, _waySlot, _wayWant = -1;
        private static float _nextWay;

        // For the log and the self-test.
        internal static int Made, MadeInView, Wipes, Redraws, CameInView, WayMade, WayNear, WayFar;
        /// <summary>What was made: how many, how many between 20 and 50 m, the lines cast to hide them, the nearest any was
        /// made, and how many in front and in the open under 50 m (none).</summary>
        internal static int Appeared, AppearedNear, AppearRays, FrontOpen, PathRefused;
        internal static float LeastAppear = float.MaxValue;
        internal static readonly int[] WayRefused = new int[7];
        private static readonly string[] WayWhy = { "unknown cover", "no goo", "taken cell", "in view", "chunk not loaded", "no ground hit", "no road" };
        // This round of places: the old open ground, a road seen at one, one without.
        private static bool _wayOpen, _wayHadRoad, _wayNoRoad;
        /// <summary>The first tick since the rules came, which the rest of the numbers leave out; and of the ticks without a
        /// spawn, those over 0.3 and 1 ms.</summary>
        internal static double FirstMs, TickSum;
        internal static int Over03, Over1;
        /// <summary>Those over 0.3 ms by what the tick did: the placing step, else the scan, else neither.</summary>
        private static readonly string[] Did = { "Patches", "Spot", "Spawn", "Coming", "Workers", "Scan", "none" };
        private static readonly int[] Over03By = new int[7];
        // The first ticks of a leak only get ready: the cells nearest the first camera, so many a tick.
        private const int WarmSide = 7, CellsATick = 3;
        private static int _warmed, _warmX, _warmZ;
        private static bool _preloaded;
        internal static int Ticks => _ticks;
        /// <summary>Why cells were passed over, in the scan's order; the last: picks that were in view.</summary>
        internal static readonly int[] Refused = new int[11];
        private static readonly string[] Why = { "no site", "not reached", "ground", "cover", "band", "apart", "unwanted", "in view", "out of reach", "roads not known", "off the road" };
        internal static double WorstMs, WorstSpawnMs;
        /// <summary>Where the slowest tick's time went.</summary>
        internal static string Slowest = "";
        private static readonly string[] Parts = { "look", "going", "placing", "seek", "hose", "wipe", "sounds", "lights", "again", "roads" };
        private static readonly double[] Laps = new double[10];
        // Ticks over 0.3 ms by the part that took the longest.
        private static readonly int[] Over03Part = new int[10];
        // Lines cast to see whether a site is hidden: all of them, and the most in one tick.
        private static int _rays, _raysMost;
        private static long _mark;
        private static double _slowest;

        private static void Lap(int part)
        {
            long now = Stopwatch.GetTimestamp();
            Laps[part] = (now - _mark) * 1000.0 / Stopwatch.Frequency;
            _mark = now;
        }

        internal static void Tick()
        {
            if (_broken || !Net.IsAuthority) return;
            long began = Stopwatch.GetTimestamp();
            _spawning = false;
            try
            {
                var rules = GooCover.Rules;
                if (!GooEvent.Live || !SiteRules.On || rules == null || GooTrucks.Off)
                {
                    Close();
                    return;
                }
                if (rules != _rules)
                {
                    Close();
                    _rules = rules;
                    Made = MadeInView = Wipes = Redraws = CameInView = WayMade = WayNear = WayFar = 0;
                    Appeared = AppearedNear = AppearRays = FrontOpen = PathRefused = 0;
                    LeastAppear = float.MaxValue;
                    Array.Clear(WayRefused, 0, WayRefused.Length);
                    _wayTry = _wayWalker = _waySlot = 0;
                    _wayWant = -1;
                    _nextWay = 0f;
                    _saidRoad = false;
                    _openGround = _wayOpen = _wayHadRoad = _wayNoRoad = false;
                    WorstMs = WorstSpawnMs = _slowest = FirstMs = TickSum = 0;
                    _ticks = Over03 = Over1 = 0;
                    _scanning = false;
                    Array.Clear(Refused, 0, Refused.Length);
                    Slowest = "";
                    _goAt = _againAt = 0;
                    _nextAgain = 0f;
                    _nextGo = _nextSeek = _nextSound = _nextFlash = _window = _nextMake = _nextWalk = 0f;
                    _walkers = 0;
                    _warmed = 0;
                    Array.Clear(Over03By, 0, Over03By.Length);
                    Array.Clear(Over03Part, 0, Over03Part.Length);
                    _raysMost = 0;
                }
                int rays = _rays;
                float now = Time.time;
                var step = _placing != null ? _step : (Step?)null;
                Array.Clear(Laps, 0, Laps.Length);
                _mark = began;
                Look();
                RoadCache.Step(Eyes);
                Lap(9);
                if (_warmed < WarmSide * WarmSide)
                {
                    Warm();
                    Lap(3);
                }
                else
                {
                    if (now >= _nextWalk)
                    {
                        _nextWalk = now + 1f;
                        Walk();
                    }
                    Lap(0);
                    // Every site once in two seconds, one a tick.
                    if (now >= _nextGo)
                    {
                        _nextGo = now + Mathf.Max(0.25f, 2f / Mathf.Max(1, Standing.Count));
                        Going(now);
                    }
                    Lap(1);
                    if (now >= _nextAgain)
                    {
                        _nextAgain = now + 0.5f;
                        Again();
                    }
                    Lap(8);
                    if (_placing != null)
                    {
                        Place(now);
                        Lap(2);
                    }
                    else if (AheadSite(now)) Lap(3);
                    else if (_scanning || now >= _nextSeek)
                    {
                        Scan(now);
                        Lap(3);
                    }
                    for (int i = 0; i < Standing.Count; i++)
                        if (Standing[i].Truck != null) Hose(Standing[i], now, Time.deltaTime);
                    Lap(4);
                    Wipe(now);
                    Lap(5);
                    if (now >= _nextSound) Sounds(now);
                    Lap(6);
                    if (now >= _nextFlash) Lights(now);
                    Lap(7);
                }
                double ms = (_mark - began) * 1000.0 / Stopwatch.Frequency;
                TickSum += ms;
                rays = _rays - rays;
                _raysMost = Math.Max(_raysMost, rays);
                // The first pays the compiling of everything: kept apart.
                if (++_ticks == 1)
                {
                    FirstMs = ms;
                    var first = new System.Text.StringBuilder();
                    for (int i = 0; i < Laps.Length; i++) first.Append(FormattableString.Invariant($" {Parts[i]} {Laps[i]:F2}"));
                    Plugin.Write.LogInfo(FormattableString.Invariant($"goo sites: first tick {ms:F2} ms:{first}"));
                    return;
                }
                if (!_spawning && ms > 0.3)
                {
                    Over03++;
                    Over03By[step.HasValue ? (int)step.Value : Laps[3] > 0 ? 5 : 6]++;
                    int most = 0;
                    for (int i = 1; i < Laps.Length; i++)
                        if (Laps[i] > Laps[most]) most = i;
                    Over03Part[most]++;
                }
                if (!_spawning && ms > 1) Over1++;
                // Said only as a tick is the slowest yet.
                if (ms > 2 && ms > _slowest)
                {
                    _slowest = ms;
                    var said = new System.Text.StringBuilder();
                    for (int i = 0; i < Laps.Length; i++) said.Append(FormattableString.Invariant($" {Parts[i]} {Laps[i]:F2}"));
                    Slowest = FormattableString.Invariant($"{ms:F2} ms{(_spawning ? " with a spawn" : "")}, step {(step.HasValue ? step.Value.ToString() : "none")}, rays {rays}:{said}");
                    Plugin.Write.LogInfo("goo sites: slowest tick yet " + Slowest);
                }
                if (_spawning) WorstSpawnMs = Math.Max(WorstSpawnMs, ms);
                else WorstMs = Math.Max(WorstMs, ms);
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogWarning("the goo leak goes on without crew sites: " + e);
            }
        }

        // Nothing is scanned or made until this is done. With no camera the cells wait.
        private static void Warm()
        {
            if (Eyes.Count == 0) return;
            if (_warmed == 0)
            {
                _warmX = (int)Math.Floor(Eyes[0].x / SiteRules.Cell) - WarmSide / 2;
                _warmZ = (int)Math.Floor(Eyes[0].z / SiteRules.Cell) - WarmSide / 2;
            }
            // One in the first tick, which pays for much else.
            for (int n = _warmed == 0 ? CellsATick - 1 : 0; n < CellsATick && _warmed < WarmSide * WarmSide; n++, _warmed++)
            {
                int cx = _warmX + _warmed % WarmSide, cz = _warmZ + _warmed / WarmSide;
                long key = SiteRules.Key(cx, cz);
                if (!Known.TryGetValue(key, out var known))
                {
                    if (!Fresh(cx, cz, out known)) continue;
                    Known[key] = known;
                }
                if (known.Has) Grounded(key, ref known);
            }
        }

        /// <summary>The tick's methods compiled and its first ray cast before there is a leak; once.</summary>
        internal static void Preload()
        {
            if (_preloaded) return;
            _preloaded = true;
            try
            {
                Prepare(typeof(GooSites));
                Prepare(typeof(SiteRules));
                Prepare(typeof(RoadCache));
                RuntimeHelpers.RunClassConstructor(typeof(SiteRules).TypeHandle);
                RuntimeHelpers.RunClassConstructor(typeof(CoverRules).TypeHandle);
                RuntimeHelpers.RunClassConstructor(typeof(LandRules).TypeHandle);
                // The mask and the first ray.
                GroundAt(0, 0, out _);
            }
            catch (Exception e) { Plugin.Write.LogWarning("goo sites aren't prepared: " + e.Message); }
        }

        private static void Prepare(Type type)
        {
            foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                                                   BindingFlags.DeclaredOnly))
            {
                if (method.IsAbstract || method.ContainsGenericParameters) continue;
                try { RuntimeHelpers.PrepareMethod(method.MethodHandle); }
                catch (Exception e) { Plugin.Write.LogWarning($"goo sites: {method.Name} isn't prepared: {e.Message}"); }
            }
        }

        // What the cell has, from its road points. False: its roads aren't known yet.
        private static bool Fresh(int cx, int cz, out (bool Has, SiteRules.Site Site, byte Ground, Vector3 At, bool Open) known)
        {
            known = default;
            double x0 = cx * SiteRules.Cell, z0 = cz * SiteRules.Cell, x1 = x0 + SiteRules.Cell, z1 = z0 + SiteRules.Cell;
            SiteRules.Site made;
            if (_openGround)
            {
                bool any = SiteRules.At(_rules, GooCover.Seed, cx, cz, out made);
                known = (any, made, 0, default, true);
                return true;
            }
            if (!RoadCache.Scanned(x0, z0) || !RoadCache.Scanned(x1, z0) || !RoadCache.Scanned(x0, z1) || !RoadCache.Scanned(x1, z1)) return false;
            Roads.Clear();
            int n = Math.Min(RoadCache.In(x0, z0, x1, z1, Roads), RoadXZ.Length / 2);
            for (int i = 0; i < n; i++)
            {
                RoadXZ[2 * i] = Roads[i].x;
                RoadXZ[2 * i + 1] = Roads[i].z;
            }
            bool has = SiteRules.AtRoad(_rules, GooCover.Seed, cx, cz, RoadXZ, n, out made, out _);
            known = (has, made, 0, default, false);
            return true;
        }

        // Whether the site has ground to stand on, asked once it can be.
        private static void Grounded(long key, ref (bool Has, SiteRules.Site Site, byte Ground, Vector3 At, bool Open) known)
        {
            var site = known.Site;
            if (known.Ground != 0 || !Puddles.Ground(new Vector3((float)site.X, 0f, (float)site.Z))) return;
            _scanHeavy = true;
            known.Ground = GroundAt(site.X, site.Z, out var found) && Puddles.Ground(found) ? (byte)1 : (byte)2;
            known.At = found;
            Known[key] = known;
        }

        // The cameras' places, this frame.
        private static void Look()
        {
            Eyes.Clear();
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count; i++)
                if (cameras[i].IsValid && cameras[i].Camera.isActiveAndEnabled) Eyes.Add(cameras[i].Camera.transform.position);
        }

        private static float Nearest(Vector3 at)
        {
            float least = float.MaxValue;
            for (int i = 0; i < Eyes.Count; i++) least = Mathf.Min(least, Vector3.Distance(Eyes[i], at));
            return least;
        }

        private static void Walk()
        {
            var players = Net.LocalPlayers;
            int n = 0;
            for (int i = 0; i < players.Count && n < Walkers; i++)
            {
                if (!players[i].Position.HasValue) continue;
                var here = players[i].Position.Value;
                if (n < _walkers)
                {
                    float dx = here.x - At[n].x, dz = here.z - At[n].z, moved = Mathf.Sqrt(dx * dx + dz * dz);
                    // Who has stood a while is nobody's "behind".
                    if (moved > 1.5f) Still[n] = 0;
                    else if (++Still[n] >= SiteRules.StillSeconds) Way[n] = Vector3.zero;
                    // Walked once a second: metres are m/s.
                    Pace[n] = moved > 60f ? 0f : moved;
                    // A jump is not a way walked.
                    if (moved > 60f) Way[n] = Vector3.zero;
                    else if (moved > 1.5f) Way[n] = new Vector3(dx / moved, 0f, dz / moved);
                }
                else
                {
                    Way[n] = Vector3.zero;
                    Still[n] = 0;
                    Pace[n] = 0f;
                }
                At[n++] = here;
            }
            _walkers = n;
            double lead = 0;
            for (int i = 0; i < n; i++) lead = Math.Max(lead, SiteRules.DriveLead(Pace[i]));
            _lead = (float)lead;
            // No road within 100 m of anybody, and that much looked at: the old rule.
            bool open = n > 0;
            for (int i = 0; i < n && open; i++) open = RoadCache.Scanned(At[i].x, At[i].z, 100) && !RoadCache.Nearest(At[i], 100f, out _);
            _openGround = open;
        }

        // From the nearest player, flat; and whether it lies behind every one who is near enough to keep it.
        private static double FromPlayers(double x, double z, out bool behind)
        {
            double nearest = double.MaxValue;
            int near = 0, back = 0;
            for (int i = 0; i < _walkers; i++)
            {
                double dx = x - At[i].x, dz = z - At[i].z, d = Math.Sqrt(dx * dx + dz * dz);
                nearest = Math.Min(nearest, d);
                if (d > SiteRules.GiveFar) continue;
                near++;
                if (SiteRules.Behind(dx, dz, Way[i].x, Way[i].z)) back++;
            }
            behind = near > 0 && back == near;
            return nearest;
        }

        private static int RankOf(double x, double z)
        {
            int rank = 2;
            for (int i = 0; i < _walkers; i++)
                rank = Math.Min(rank, SiteRules.Rank(x - At[i].x, z - At[i].z, Way[i].x, Way[i].z));
            return rank;
        }

        /// <summary>The one rule for making something here (<see cref="SiteRules.MayAppear"/>), from every local player's
        /// body and every camera.</summary>
        internal static bool MayAppear(Vector3 at)
        {
            GooDrivers.Tick();
            _asked = at;
            var players = Net.LocalPlayers;
            var cameras = ModCameras.All;
            float nearest = float.MaxValue;
            for (int i = 0; i < players.Count; i++)
                if (players[i].Position.HasValue) nearest = Mathf.Min(nearest, Vector3.Distance(players[i].Position.Value, at));
            bool inFront = false;
            for (int i = 0; i < cameras.Count; i++)
            {
                if (!cameras[i].IsValid) continue;
                var camera = cameras[i].Camera;
                if (!camera || !camera.isActiveAndEnabled) continue;
                var eye = camera.transform.position;
                var way = camera.transform.forward;
                nearest = Mathf.Min(nearest, Vector3.Distance(eye, at));
                inFront |= SiteRules.InFront(at.x - eye.x, at.z - eye.z, way.x, way.z);
                // Third person: from the body too.
                for (int k = 0; k < players.Count; k++)
                {
                    if (players[k].LocalPlayerId != cameras[i].LocalPlayerId || !players[k].Position.HasValue) continue;
                    var body = players[k].Position.Value;
                    inFront |= SiteRules.InFront(at.x - body.x, at.z - body.z, way.x, way.z);
                }
            }
            _askedNearest = nearest;
            _askedFront = inFront;
            _askedHidden = -1;
            // Never where a driver is about to be, seen or not (fix-10).
            if (GooDrivers.InPath(at))
            {
                PathRefused++;
                return false;
            }
            return SiteRules.MayAppear(nearest, inFront, HiddenAsked);
        }

        /// <summary>The last asked about lay far enough for anything.</summary>
        internal static bool FarAway(Vector3 at) => (at - _asked).sqrMagnitude < 0.01f && _askedNearest >= SiteRules.AppearFar;

        /// <summary>Leaving is the same rule.</summary>
        internal static bool MayVanish(Vector3 at) => MayAppear(at);

        // What the last asking found, for the note of what was then made.
        private static Vector3 _asked;
        private static float _askedNearest;
        private static bool _askedFront;
        private static int _askedHidden;
        private static readonly Func<bool> HiddenAsked = () =>
        {
            int rays = _rays;
            bool hidden = HiddenFromAll(_asked);
            _askedHidden = hidden ? 1 : 0;
            AppearRays += _rays - rays;
            return hidden;
        };

        // From every camera near, and from where one who walks will be in a moment.
        private static bool HiddenFromAll(Vector3 at)
        {
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count; i++)
            {
                if (!cameras[i].IsValid) continue;
                var camera = cameras[i].Camera;
                if (!camera || !camera.isActiveAndEnabled) continue;
                var eye = camera.transform.position;
                if (Vector3.Distance(eye, at) > SiteRules.AppearFar) continue;
                if (!Hidden(eye, at)) return false;
                for (int k = 0; k < _walkers; k++)
                    if (Way[k] != Vector3.zero && !Hidden(eye + Way[k] * (float)SiteRules.Lead, at)) return false;
            }
            return true;
        }

        /// <summary>Something was made where <see cref="MayAppear"/> last said it might: counted and said.</summary>
        internal static void NoteMade(string what)
        {
            float nearest = _askedNearest;
            Appeared++;
            if (nearest >= SiteRules.AppearNear && nearest < SiteRules.AppearFar) AppearedNear++;
            if (nearest < LeastAppear) LeastAppear = nearest;
            bool far = nearest >= SiteRules.AppearFar;
            if (!far && _askedFront && _askedHidden != 1) FrontOpen++;
            Plugin.Write.LogInfo(FormattableString.Invariant($"goo made: {what} at {_asked}, {(nearest == float.MaxValue ? -1f : nearest):F0} m from the nearest player, ") +
                                 $"{(_askedFront ? "front" : "behind")}, {(_askedHidden == 1 ? "hidden" : far ? "far" : "open")}" +
                                 (GooDrivers.Cars.Count == 0 ? "" : FormattableString.Invariant($", {GooDrivers.Fastest():F0} m/s")));
        }

        /// <summary>No camera can see a crew here: far, outside its view, or behind something.</summary>
        internal static bool Unseen(Vector3 at) => !InView(at, (float)SiteRules.ShowFar);

        /// <summary>A camera within so far sees a crew here.</summary>
        internal static bool CanSee(Vector3 at, float within) => InView(at, within);

        internal static bool CellFinished(long key) => Cells.TryGetValue(key, out var cell) && cell.Finished;

#if NET6_0_OR_GREATER
        // An array of ours would be copied into the game and never back.
        private static Il2CppStructArray<Plane> _planes;
#else
        private static Plane[] _planes;
#endif

        private static void Planes()
        {
            if (_planes == null)
#if NET6_0_OR_GREATER
                _planes = new Il2CppStructArray<Plane>(6);
#else
                _planes = new Plane[6];
#endif
        }

        /// <summary>A man at this place is in the picture of a camera within so far; walls and hills aside.</summary>
        internal static bool InPicture(Vector3 at, float within)
        {
            Planes();
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count; i++)
            {
                if (!cameras[i].IsValid) continue;
                var camera = cameras[i].Camera;
                if (!camera || !camera.isActiveAndEnabled || Vector3.Distance(camera.transform.position, at) > within) continue;
                GeometryUtility.CalculateFrustumPlanes(camera, _planes);
                if (GeometryUtility.TestPlanesAABB(_planes, new Bounds(at + Vector3.up, new Vector3(1f, 2f, 1f)))) return true;
            }
            return false;
        }

        /// <summary>A worker's place is in some camera's picture, however far.</summary>
        internal static bool InFrustum(Vector3 at) => InPicture(at, float.MaxValue);

        private static bool InView(Vector3 at, float within)
        {
            Planes();
            var cameras = ModCameras.All;
            for (int i = 0; i < cameras.Count; i++)
            {
                if (!cameras[i].IsValid) continue;
                var camera = cameras[i].Camera;
                if (!camera || !camera.isActiveAndEnabled) continue;
                var eye = camera.transform.position;
                float away = Vector3.Distance(eye, at);
                if (away > within) continue;
                // An engine's size, and a little.
                GeometryUtility.CalculateFrustumPlanes(camera, _planes);
                if (!GeometryUtility.TestPlanesAABB(_planes, new Bounds(at + Vector3.up * 2.5f, new Vector3(16f, 6f, 16f)))) continue;
                if (!Hidden(eye, at)) return true;
                // Nor from where one who walks will be in a moment.
                for (int k = 0; k < _walkers; k++)
                    if (Way[k] != Vector3.zero && !Hidden(eye + Way[k] * (float)SiteRules.Lead, at)) return true;
            }
            return false;
        }

        private static readonly Vector3[] Rays =
        {
            new Vector3(0f, 0.5f, 0f), new Vector3(0f, 2f, 0f), new Vector3(0f, 3.5f, 0f), new Vector3(4f, 2.5f, 0f),
            new Vector3(-4f, 2.5f, 0f), new Vector3(0f, 2.5f, 4f), new Vector3(0f, 2.5f, -4f),
        };

        private static bool Hidden(Vector3 eye, Vector3 at)
        {
            for (int i = 0; i < Rays.Length; i++)
            {
                _rays++;
                if (!Physics.Linecast(eye, at + Rays[i], Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        // Flood, high water or a vortex: as the workers hide.
        private static bool Away() => Engine.Vortexes.Count > 0 || Flood.FloodEvent.Live || Water.HighWater.On;

        // The ground at a place, under any roof; false: nothing there.
        private static bool GroundAt(double x, double z, out Vector3 at)
        {
            bool hit = Physics.Raycast(new Vector3((float)x, 600f, (float)z), Vector3.down, out var found, 700f,
                                       _ground != 0 ? _ground : _ground = Disasters.Ground.Solid & ~LayerMask.GetMask("Building"),
                                       QueryTriggerInteraction.Ignore);
            at = hit ? found.point : default;
            return hit;
        }

        private static int Engines(out int workers)
        {
            int engines = 0;
            workers = 0;
            for (int i = 0; i < Standing.Count; i++)
            {
                if (Standing[i].Kind != SiteRules.Mops) engines++;
                workers += Standing[i].Workers;
            }
            return engines;
        }

        /// <summary>It is made and staffed: no longer the one being placed.</summary>
        internal static bool Stands(Camp camp) => camp != _placing && Standing.Contains(camp);

        private static Camp Of(long key)
        {
            for (int i = 0; i < Standing.Count; i++)
                if (SiteRules.Key(Standing[i].Def.Cx, Standing[i].Def.Cz) == key) return Standing[i];
            return null;
        }

        private static Cleaned Cell(long key)
        {
            if (!Cells.TryGetValue(key, out var cell)) Cells[key] = cell = new Cleaned();
            return cell;
        }

        // ------------------------------------------------------------------ which

        // The cells round each camera, a few a frame; then the picks.
        private static void Scan(float now)
        {
            if (!_scanning)
            {
                if (now < _nextSeek) return;
                _nextSeek = now + 1f;
                if (Away() || GooEvent.Cleaning && !(GooCover.Lying > 0.05)) return;
                if (Standing.Count >= SiteRules.SiteMost || Eyes.Count == 0) return;
                ScanEyes.Clear();
                ScanEyes.AddRange(Eyes);
                while (PerCamera.Count < ScanEyes.Count) PerCamera.Add(new List<SiteRules.Candidate>());
                Seen.Clear();
                for (int e = 0; e < ScanEyes.Count; e++)
                {
                    PerCamera[e].Clear();
                    Seen.Add(PerCamera[e]);
                }
                _scanEye = 0;
                Square();
                _scanning = true;
            }
            long began = Stopwatch.GetTimestamp();
            for (int n = 0; n < SiteRules.ScanCells; n++)
            {
                _scanHeavy = false;
                Look(now, _scanEye, _cx, _cz);
                if (++_cz > _cz1)
                {
                    _cz = _cz0;
                    if (++_cx > _cx1)
                    {
                        if (++_scanEye >= ScanEyes.Count)
                        {
                            Pick(now);
                            return;
                        }
                        Square();
                    }
                }
                if (_scanHeavy || (Stopwatch.GetTimestamp() - began) * 1000.0 / Stopwatch.Frequency >= SiteRules.ScanMs) return;
            }
        }

        // The cells within reach of the scan's camera.
        private static void Square()
        {
            var eye = ScanEyes[_scanEye];
            float reach = (float)SiteRules.ShowReach + _lead;
            _cx = _cx0 = (int)Math.Floor((eye.x - reach) / SiteRules.Cell);
            _cz = _cz0 = (int)Math.Floor((eye.z - reach) / SiteRules.Cell);
            _cx1 = (int)Math.Floor((eye.x + reach) / SiteRules.Cell);
            _cz1 = (int)Math.Floor((eye.z + reach) / SiteRules.Cell);
        }

        private static void Look(float now, int e, int cx, int cz)
        {
            long key = SiteRules.Key(cx, cz);
            if (Cells.TryGetValue(key, out var cell) && (cell.Finished || now < cell.RetryAt) || Of(key) != null) return;
            if (!Known.TryGetValue(key, out var known) || known.Open != _openGround)
            {
                if (!Fresh(cx, cz, out known))
                {
                    Refused[9]++;
                    return;
                }
                Known[key] = known;
                _scanHeavy = true;
            }
            if (!known.Has)
            {
                Refused[0]++;
                return;
            }
            var site = known.Site;
            var eye = ScanEyes[e];
            double dx = site.X - eye.x, dz = site.Z - eye.z, reach = SiteRules.ShowReach + _lead;
            // The goo has reached the cell 20 s ago.
            if (dx * dx + dz * dz > reach * reach)
            {
                Refused[8]++;
                return;
            }
            if (!(GooCover.Lands?.Level(GooCover.Since - 20, site.Far) >= 0.5))
            {
                Refused[1]++;
                return;
            }
            Grounded(key, ref known);
            if (known.Ground != 1)
            {
                Refused[2]++;
                return;
            }
            var at = known.At;
            if (!GooPool.CoverKnows(at))
            {
                Refused[3]++;
                return;
            }
            float nearest = Nearest(at);
            if (nearest < SiteRules.ShowLeast || nearest > SiteRules.ShowReach + _lead)
            {
                Refused[4]++;
                return;
            }
            if (!Clear(at, site.Kind != SiteRules.Mops))
            {
                Refused[5]++;
                return;
            }
            double players = FromPlayers(site.X, site.Z, out bool behind);
            if (!SiteRules.Wanted(players, behind))
            {
                Refused[6]++;
                return;
            }
            // Else the nearest places, which may not appear, would fill the few picks and nothing would be made.
            if (nearest < SiteRules.AppearFar + _lead)
            {
                _scanHeavy = true;
                if (_lead > 0 || !MayAppear(at))
                {
                    Refused[7]++;
                    return;
                }
            }
            PerCamera[e].Add(new SiteRules.Candidate { Site = site, Away = Vector3.Distance(eye, at), Rank = RankOf(site.X, site.Z) });
        }

        private static void Pick(float now)
        {
            _scanning = false;
            _nextSeek = now + 0.5f;
            int engines = Engines(out int workers);
            bool walking = false;
            for (int i = 0; i < _walkers; i++) walking |= Way[i] != Vector3.zero;
            double d = _walkers > 0 ? double.MaxValue : 0;
            for (int i = 0; i < _walkers; i++) d = Math.Min(d, CoverRules.Distance(At[i].x, At[i].z));
            // Out from the plant the caps fall and the way sites' room comes off them; near it one site while somebody walks.
            int most = d >= 250 ? SiteRules.Most(d) - SiteRules.WaySites : SiteRules.SiteMost - (walking ? 1 : 0);
            int workersMost = d >= 250 ? SiteRules.WorkersMost(d) - SiteRules.WayWorkers
                : SiteRules.SiteWorkers - (walking ? SiteRules.WayWorkers : 0);
            SiteRules.Choose(Seen, Standing.Count, engines, workers, Picks, most, workersMost, SiteRules.EnginesMost(d));
            for (int i = 0; i < Picks.Count && i < 4; i++)
            {
                var site = Picks[i];
                if (!GroundAt(site.X, site.Z, out var at)) continue;
                if (site.OffRoad && !OffRoadFits(at))
                {
                    Refused[10]++;
                    Cell(SiteRules.Key(site.Cx, site.Cz)).RetryAt = now + 20f;
                    continue;
                }
                if (!MayAppear(at))
                {
                    Refused[7]++;
                    continue;
                }
                _placing = new Camp { Def = site, Kind = site.Kind, Workers = site.Workers, Point = at };
                Next(Step.Patches, now);
                _nextStep = 0f;
                _tried = _made = 0;
                return;
            }
        }

        // Few, not steep, and on foot from a road: one within 60 m, no more than 4 m up or down, in a free line.
        private static bool OffRoadFits(Vector3 at)
        {
            int off = 0;
            for (int i = 0; i < Standing.Count; i++)
                if (Standing[i].Def.OffRoad) off++;
            if (off >= Math.Max(1, Standing.Count / 6)) return false;
            if (!Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                || hit.normal.y < 0.94f) return false;
            Roads.Clear();
            RoadCache.In(at.x - 60, at.z - 60, at.x + 60, at.z + 60, Roads);
            for (int i = 0; i < Roads.Count; i++)
            {
                var road = Roads[i];
                float dx = road.x - at.x, dz = road.z - at.z;
                if (dx * dx + dz * dz > 3600f || Mathf.Abs(road.y - at.y) > 4f) continue;
                if (!Physics.Linecast(at + Vector3.up, road + Vector3.up, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        private static bool OnRoad(Vector3 at, out Vector3 ground)
        {
            ground = at;
            if (!Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                || !RoadCache.On(hit.point)) return false;
            ground = hit.point;
            return true;
        }

        // From a road point to its edge: the anchor 1 m inside the road from the nearest step off it, so that its patches are
        // the road's goo and the fronts' beside it.
        private static void ToKerb(Camp camp)
        {
            camp.OnRoad = OnRoad(camp.Point, out _);
            if (!camp.OnRoad) return;
            int least = 10;
            var toward = Vector3.zero;
            for (int k = 0; k < 4; k++)
            {
                var way = Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward;
                for (int d = 2; d < least && d <= 8; d += 2)
                {
                    if (OnRoad(camp.Point + way * d, out _)) continue;
                    least = d;
                    toward = way;
                }
            }
            if (least <= 8 && OnRoad(camp.Point + toward * (least - 1), out var kerb)) camp.Point = kerb;
        }

        // The way the road runs by a place, in degrees: between the two road points nearest it.
        internal static bool Along(Vector3 at, out float bearing)
        {
            bearing = 0f;
            Roads.Clear();
            if (RoadCache.In(at.x - 25, at.z - 25, at.x + 25, at.z + 25, Roads) < 2) return false;
            int first = -1, second = -1;
            float least = float.MaxValue, next = float.MaxValue;
            for (int i = 0; i < Roads.Count; i++)
            {
                float away = (Roads[i] - at).sqrMagnitude;
                if (away < least)
                {
                    second = first;
                    next = least;
                    first = i;
                    least = away;
                }
                else if (away < next)
                {
                    second = i;
                    next = away;
                }
            }
            var way = Roads[second] - Roads[first];
            bearing = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            return true;
        }

        // A walker's way, and while they stand the way the camera nearest them looks; zero: none.
        private static Vector3 WayOf(int walker)
        {
            if (Way[walker] != Vector3.zero) return Way[walker];
            var cameras = ModCameras.All;
            Camera nearest = null;
            float least = float.MaxValue;
            for (int i = 0; i < cameras.Count; i++)
            {
                if (!cameras[i].IsValid) continue;
                var camera = cameras[i].Camera;
                if (!camera || !camera.isActiveAndEnabled) continue;
                float away = (camera.transform.position - At[walker]).sqrMagnitude;
                if (away >= least) continue;
                least = away;
                nearest = camera;
            }
            if (!nearest) return Vector3.zero;
            var forward = nearest.transform.forward;
            forward.y = 0f;
            return forward.magnitude < 0.1f ? Vector3.zero : forward.normalized;
        }

        // A walker has a crew in the near slot and one in the far slot ahead on their way: each made at a point on loaded
        // ground, past the sight line or behind something. True: this tick was spent on it.
        private static bool AheadSite(float now)
        {
            if (now < _nextWay || _placing != null || Away() || GooEvent.Cleaning && !(GooCover.Lying > 0.05)) return false;
            int walker = -1;
            var way = Vector3.zero;
            for (int n = 1; n <= _walkers && walker < 0; n++)
            {
                int i = (_wayWalker + n) % _walkers;
                way = WayOf(i);
                if (way != Vector3.zero) walker = i;
            }
            if (walker < 0)
            {
                _nextWay = now + 1f;
                return false;
            }
            var from = At[walker];
            double lead = SiteRules.DriveLead(Pace[walker]);
            double d = CoverRules.Distance(from.x, from.z);
            int engines = Engines(out int workers), workersMost = SiteRules.WorkersMost(d);
            if (Standing.Count >= SiteRules.Most(d) || workers + 2 > workersMost)
            {
                _wayWalker = walker;
                _nextWay = now + 1f;
                return false;
            }
            var right = new Vector3(way.z, 0f, -way.x);
            bool haveNear = false, haveFar = false;
            for (int i = 0; i < Standing.Count; i++)
            {
                double dx = Standing[i].Point.x - from.x, dz = Standing[i].Point.z - from.z;
                int slot = SiteRules.WaySlot(dx * way.x + dz * way.z, dx * right.x + dz * right.z, lead);
                haveNear |= slot == 0;
                haveFar |= slot == 1;
            }
            if (haveNear && haveFar)
            {
                _wayTry = 0;
                _wayWalker = walker;
                _nextWay = now + 0.5f;
                return false;
            }
            // The far one first: it needs no hiding and is made well before it is met.
            int want = haveFar ? 0 : 1;
            if (want != _wayWant)
            {
                _wayWant = _waySlot = want;
                _wayTry = 0;
            }
            // Places whose chunk isn't loaded cost a look in a set and don't use up a try.
            for (int tries = 0, skips = 0; tries < 2 && skips < 12;)
            {
                if (!SiteRules.WayTry(_waySlot, _wayTry++, out var along, out var aside, lead))
                {
                    _wayTry = 0;
                    // From the far slot on to the near one, if that is empty too; else a rest.
                    if (_waySlot == 1 && want == 1 && !haveNear) _waySlot = 0;
                    else if (!_wayOpen && _wayNoRoad && !_wayHadRoad)
                    {
                        // Every place ended without a road: once round on open ground.
                        _wayOpen = true;
                        _waySlot = want;
                    }
                    else
                    {
                        _wayOpen = _wayHadRoad = _wayNoRoad = false;
                        _waySlot = want;
                        _wayWalker = walker;
                        _nextWay = now + 1f;
                    }
                    return true;
                }
                var place = from + way * (float)along + right * (float)aside;
                if (!Puddles.Ground(new Vector3(place.x, 0f, place.z)))
                {
                    WayRefused[4]++;
                    skips++;
                    continue;
                }
                if (!_wayOpen)
                {
                    if (!RoadCache.Scanned(place.x, place.z, 20))
                    {
                        WayRefused[4]++;
                        skips++;
                        continue;
                    }
                    // Onto the road, and still in the slot.
                    var off = Vector3.zero;
                    bool road = RoadCache.Nearest(place, 20f, out var snapped);
                    if (road) off = snapped - from;
                    if (!road || SiteRules.WaySlot(off.x * way.x + off.z * way.z, off.x * right.x + off.z * right.z, lead) != _waySlot)
                    {
                        _wayNoRoad = true;
                        WayRefused[6]++;
                        skips++;
                        continue;
                    }
                    _wayHadRoad = true;
                    place = snapped;
                }
                tries++;
                if (!GroundAt(place.x, place.z, out var at))
                {
                    WayRefused[5]++;
                    continue;
                }
                long key = SiteRules.Key((int)Math.Floor(at.x / SiteRules.Cell), (int)Math.Floor(at.z / SiteRules.Cell));
                if (Of(key) != null || Cells.TryGetValue(key, out var cell) && (cell.Finished || now < cell.RetryAt) || !Clear(at, false))
                {
                    WayRefused[2]++;
                    continue;
                }
                int patches = GooPool.CoverPatches(at, GooCrew.SiteReach, Pieces, 0.85f, true);
                if (patches <= 0)
                {
                    WayRefused[patches < 0 ? 0 : 1]++;
                    continue;
                }
                if (!MayAppear(at))
                {
                    WayRefused[3]++;
                    continue;
                }
                var def = SiteRules.AtPoint(GooCover.Seed, at.x, at.z);
                int kind = def.Kind, hands = def.Workers;
                if (kind != SiteRules.Mops && (engines >= SiteRules.EnginesMost(d) || !Clear(at, true)) || workers + hands > workersMost)
                {
                    kind = SiteRules.Mops;
                    hands = 2;
                }
                _placing = new Camp { Def = def, Kind = kind, Workers = hands, Point = at, OnWay = true };
                Next(Step.Patches, now);
                _nextStep = 0f;
                _tried = _made = 0;
                WayMade++;
                if (_waySlot == 0) WayNear++;
                else WayFar++;
                _wayTry = 0;
                _wayWant = -1;
                _wayOpen = _wayHadRoad = _wayNoRoad = false;
                _wayWalker = walker;
                _nextWay = now + 1f;
                return true;
            }
            return true;
        }

        // No other site near, and no engine of ours too near for what it is.
        private static bool Clear(Vector3 at, bool engine)
        {
            if (!GooTrucks.Apart(at, (float)(engine ? SiteRules.EngineApart : SiteRules.SiteApart))) return false;
            double least = double.MaxValue;
            for (int i = 0; i < Standing.Count; i++)
            {
                double dx = Standing[i].Point.x - at.x, dz = Standing[i].Point.z - at.z;
                least = Math.Min(least, Math.Sqrt(dx * dx + dz * dz));
            }
            // The engines were asked above.
            return SiteRules.Clear(double.MaxValue, least, engine);
        }

        private static bool SiteAllowed(Vector3 ground) => GooTrucks.InTown(ground) && MayAppear(ground);

        // ------------------------------------------------------------------ placing

        private static void Next(Step step, float now)
        {
            _step = step;
            _stepSince = now;
        }

        // The cell stays open: again in a while.
        private static void Drop(float now, float wait, string why)
        {
            var camp = _placing;
            _placing = null;
            _search = null;
            camp.Gone = true;
            Cell(SiteRules.Key(camp.Def.Cx, camp.Def.Cz)).RetryAt = now + wait;
            Remove(camp, "its site was not made");
            Plugin.Write.LogInfo($"goo site at {camp.Point}: not made, {why}");
        }

        private static void Place(float now)
        {
            var camp = _placing;
            if (_step == Step.Patches)
            {
                if (now < _nextStep) return;
                _nextStep = now + 0.3f;
                long key = SiteRules.Key(camp.Def.Cx, camp.Def.Cz);
                if (Cells.TryGetValue(key, out var cell)) Again(cell);
                if (!camp.OnRoad) ToKerb(camp);
                int n = GooPool.CoverPatches(camp.Point, GooCrew.SiteReach, Pieces, 0.85f, true);
                if (n < 0)
                {
                    if (now - _stepSince > 3f) Drop(now, 1f, "its cover isn't looked at");
                }
                else if (n == 0)
                {
                    Cell(key).Finished = true;
                    _placing = null;
                }
                else
                {
                    Take(camp);
                    if (!Workable(camp))
                    {
                        Plugin.Write.LogInfo($"goo site at {camp.Point}: not made, no goo a worker can stand at");
                        Cell(key).RetryAt = now + 300f;
                        _placing = null;
                    }
                    else if (camp.Kind == SiteRules.Mops) Next(Step.Workers, now);
                    else if (!Spawned.Usable || TruckPaint.Broken) Demote(now, "no engine can be made");
                    else
                    {
                        _search = Road(camp, true);
                        Next(Step.Spot, now);
                    }
                }
            }
            else if (_step == Step.Spot)
            {
                if (GooTrucks.Searching) return;
                var found = RoadSpot.Step(_search, SiteRules.SiteChecks, out var at, out var turn);
                if (found == null) return;
                if (found == true)
                {
                    _spot = at;
                    _turn = turn;
                    _up = _search.Up;
                    Next(Step.Spawn, now);
                }
                else if (_search.Road) _search = Road(camp, false);
                else Demote(now, $"no spot for its engine: {RoadSpot.Why(_search)}");
            }
            else if (_step == Step.Spawn)
            {
                if (now < _nextMake) return;
                if (!MayAppear(_spot))
                {
                    if (now - _stepSince > (float)SiteRules.ViewWait) Drop(now, 5f, "its engine's spot stays in view");
                    return;
                }
                _nextMake = now + 0.25f;
                if (!GooCrew.CanCrew(_spot, _turn, camp.Workers, true))
                {
                    Demote(now, "no crew for an engine");
                    return;
                }
                _spawning = true;
                Standing.Add(camp);
                Next(Step.Coming, now);
                if (!GooTrucks.SpawnSite(_spot, _turn, _up, camp.Patches[0].At, camp))
                {
                    Standing.Remove(camp);
                    Demote(now, "no engine can be made");
                }
            }
            else if (_step == Step.Coming)
            {
                if (camp.Withdrawn)
                {
                    camp.Withdrawn = false;
                    Standing.Remove(camp);
                    Demote(now, "its engine came in view");
                    return;
                }
                if (camp.Truck != null)
                {
                    Retarget(camp);
                    Next(Step.Workers, now);
                }
                else if (now - _stepSince > 10f) Drop(now, 30f, "its engine never came");
            }
            else Staff(camp, now);
        }

        // The engine may park out of the water's reach of the patches it came for: then those by it are its goo.
        private static void Retarget(Camp camp)
        {
            var post = camp.Truck.Post;
            float dx = camp.Patches[0].At.x - post.x, dz = camp.Patches[0].At.z - post.z, far = Mathf.Sqrt(dx * dx + dz * dz);
            if (far <= 9f) return;
            if (GooPool.CoverPatches(post, 10f, Pieces, 0.85f, true) > 0)
            {
                var old = camp.Patches.ToArray();
                Take(camp);
                if (Workable(camp))
                {
                    Plugin.Write.LogInfo($"goo site at {camp.Point}: its goo is now the engine's, {camp.Patches.Count} patches within 10 m");
                    return;
                }
                camp.Patches.AddRange(old);
            }
            Plugin.Write.LogInfo($"goo site at {camp.Point}: no goo within the hose's reach, {far:F0} m to its first patch");
        }

        // An engine site without an engine is a mops site with two.
        private static void Demote(float now, string why)
        {
            var camp = _placing;
            Plugin.Write.LogInfo($"goo site at {camp.Point}: mops instead of an engine, {why}");
            Engines(out int workers);
            camp.Kind = SiteRules.Mops;
            camp.Workers = 2;
            _search = null;
            if (workers + 2 > SiteRules.SiteWorkers) Drop(now, 30f, "no workers left for it");
            else Next(Step.Workers, now);
        }

        // One worker every quarter second, unseen.
        private static void Staff(Camp camp, float now)
        {
            if (now < _nextMake) return;
            bool mops = camp.Kind == SiteRules.Mops;
            if (!GooCrew.Template || !TruckRules.Crew)
            {
                if (mops) Drop(now, 30f, "no worker to copy");
                else Stand(camp);
                return;
            }
            var at = mops ? camp.Point : camp.Truck.Post;
            // Looked at every quarter second, not every frame.
            _nextMake = now + 0.25f;
            // A mops site with one worker made waits longer for its second; an engine's missing workers come by the top-up.
            float wait = !mops || _made == 0 ? (float)SiteRules.ViewWait : 20f;
            if (!MayAppear(at))
            {
                if (now - _stepSince <= wait) return;
                if (mops && _made == 0) Drop(now, 5f, "it stays in view");
                else Stand(camp);
                return;
            }
            if (camp.Workers == 0)
            {
                Stand(camp);
                return;
            }
            _spawning = true;
            if (mops)
            {
                // Round its first patch, a post each, a little to a side where one won't do.
                var patch = camp.Patches[0];
                float ring = (float)TruckRules.Rim(patch.R * 0.6) + 1.5f;
                bool shown = false;
                // A post out of the cover first, else one out of the puddles only.
                for (int k = 0; k < 6; k++)
                {
                    float angle = _tried * 360f / camp.Workers + (k % 3 == 0 ? 0f : k % 3 == 1 ? 40f : -40f);
                    var out_ = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                    if (!GooCrew.MakeAt(camp, _tried, patch.At + out_ * ring, -out_, out bool refused, k < 3))
                    {
                        shown |= refused;
                        continue;
                    }
                    _made++;
                    shown = false;
                    break;
                }
                // A post that may not appear now is asked again, not given up.
                if (shown && now - _stepSince <= (_made == 0 ? (float)SiteRules.ViewWait : 20f)) return;
                if (++_tried < camp.Workers) return;
                if (_made == 0) Drop(now, 30f, "goo or no ground at every post");
                else Stand(camp);
            }
            else
            {
                GooCrew.Staff(camp.Truck);
                if (++_tried >= camp.Workers) Stand(camp);
            }
        }

        private static void Stand(Camp camp)
        {
            _placing = null;
            if (!Standing.Contains(camp)) Standing.Add(camp);
            Made++;
            Again(Cell(SiteRules.Key(camp.Def.Cx, camp.Def.Cz)));
            if (!_saidRoad) SayRoad(camp.Point);
            var first = camp.Patches[0];
            float slope = Physics.Raycast(first.At + Vector3.up * 1.5f, Vector3.down, out var hit, 3f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                ? Vector3.Angle(hit.normal, Vector3.up) : -1f;
            Plugin.Write.LogInfo($"goo site {Kinds(camp.Kind)}{(camp.OnWay ? " on the way" : "")}{(camp.OnRoad ? " on the road" : " off the road")} at {camp.Point}: {camp.Patches.Count} patches, {(camp.Kind == SiteRules.Mops ? _made : camp.Workers)} workers" +
                                 (camp.Truck == null ? "" : $", engine at {camp.Truck.Post}, {Vector3.Distance(camp.Truck.Post, camp.Patches[0].At):F0} m from its first patch") +
                                 $"; {Nearest(camp.Point):F0} m from the nearest camera, first patch R {first.R:F1} at slope {slope:F0}");
        }

        private static bool _saidRoad;

        // Where the road points lie against the ground, and on what (fix-6 F2.4).
        private static void SayRoad(Vector3 at)
        {
            _saidRoad = true;
            if (!RoadCache.Nearest(at, 200f, out var road))
            {
                Plugin.Write.LogInfo("goo roads at the first site: no road point within 200 m");
                return;
            }
            string under = "nothing";
            float high = 0f;
            if (Physics.Raycast(road + Vector3.up * 3f, Vector3.down, out var hit, 12f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore))
            {
                high = road.y - hit.point.y;
                under = $"{hit.collider.name} layer {LayerMask.LayerToName(hit.collider.gameObject.layer)}";
            }
            float dx = road.x - at.x, dz = road.z - at.z;
            Plugin.Write.LogInfo(FormattableString.Invariant(
                $"goo roads at the first site: {RoadCache.Near(at, 60f)} points within 60 m, nearest {Mathf.Sqrt(dx * dx + dz * dz):F1} m, its height {high:+0.0;-0.0} m from the ground under it, under it: {under}"));
        }

        private static string Kinds(int kind) => kind == SiteRules.Mops ? "mops" : kind == SiteRules.Engine ? "engine" : "both";

        // By a road: from the anchor, and along the kerb before across it.
        private static RoadSpot.Search Road(Camp camp, bool road)
        {
            float bearing = 0f;
            bool along = road && camp.OnRoad && Along(camp.Point, out bearing);
            return new RoadSpot.Search
            {
                Near = road && camp.OnRoad ? camp.Point : camp.Patches[0].At, Least = 5f, Most = 30f, Road = road, Level = true, Slopes = 6,
                Start = along ? bearing : 0f,
                Headings = along ? new[] { bearing, bearing + 45f, bearing + 135f, bearing + 90f } : new[] { 0f, 45f, 90f, 135f },
                Allowed = Allowed, Lie = true, HalfLong = GooTrucks.HalfLong, HalfWide = GooTrucks.HalfWide,
            };
        }

        private static void Take(Camp camp)
        {
            camp.Patches.Clear();
            for (int i = 0; i < Pieces.Count; i++) camp.Patches.Add(new GooCrew.Patch { At = Pieces[i].At, R = Pieces[i].R });
        }

        // Without the patches no worker could stand at: too steep, or off a ledge. False: none is left.
        private static bool Workable(Camp camp)
        {
            for (int i = camp.Patches.Count - 1; i >= 0; i--)
            {
                var patch = camp.Patches[i];
                float rim = (float)TruckRules.Rim(patch.R * 0.6);
                int good = 0;
                for (int k = 0; k < 4; k++)
                {
                    var point = patch.At + Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward * rim;
                    if (Physics.Raycast(point + Vector3.up * 1.5f, Vector3.down, out var hit, 2.5f, Disasters.Ground.Solid)
                        && hit.normal.y >= 0.8f && Mathf.Abs(hit.point.y - patch.At.y) <= 0.5f) good++;
                }
                if (good < 2) camp.Patches.RemoveAt(i);
            }
            return camp.Patches.Count > 0;
        }

        /// <summary>A site's engine is there.</summary>
        internal static void Came(GooTrucks.Made truck)
        {
            var camp = truck.Site;
            if (camp.Gone)
            {
                GooTrucks.Remove(truck, "its site is gone");
                return;
            }
            // The frames between the order and the engine: the player has moved on.
            if (!MayAppear(truck.Object.transform.position))
            {
                CameInView++;
                Plugin.Write.LogInfo($"goo site at {camp.Point}: its engine came in view, taken back");
                camp.Withdrawn = true;
                try { GooTrucks.Remove(truck, "it came in view"); }
                catch (Exception e)
                {
                    MadeInView++;
                    Plugin.Write.LogWarning("a goo engine in view stays: " + e.Message);
                }
                return;
            }
            NoteMade("engine");
            camp.Truck = truck;
        }

        // ------------------------------------------------------------------ going

        private static void Going(float now)
        {
            if (Standing.Count == 0) return;
            var camp = Standing[_goAt = (_goAt + 1) % Standing.Count];
            if (camp == _placing) return;
            var truck = camp.Truck;
            var here = truck != null && truck.Object ? truck.Object.transform.position : camp.Patches[0].At;
            // Far from everyone, or the game took its engine with its chunk: it comes back with what it had cleaned.
            if (truck != null && !truck.Object || Nearest(camp.Point) > SiteRules.HideFar || !Puddles.Ground(here) || !Puddles.Ground(camp.Patches[0].At))
            {
                Plugin.Write.LogInfo($"goo site at {camp.Point} left: far from everyone");
                Remove(camp, "its site is far from everyone, or its ground is not loaded");
                OneGone(now);
                return;
            }
            if (truck != null)
            {
                float dx = here.x - truck.Post.x, dz = here.z - truck.Post.z;
                // Only a used engine is driven away.
                if (dx * dx + dz * dz > 225f)
                {
                    if (GooTrucks.Used(truck)) GooTrucks.Claim(truck);
                    else if (!MayVanish(here)) Detach(camp);
                    else if (!GooTrucks.PutBack(truck))
                    {
                        // It will not stand there: the crew goes on with mops, the engine goes unseen.
                        Plugin.Write.LogInfo($"goo site at {camp.Point}: its engine left its spot twice, taken away");
                        WithoutEngine(camp);
                        GooTrucks.Remove(truck, "it left its spot twice");
                    }
                }
            }
            if (_walkers > 0)
            {
                double players = FromPlayers(camp.Point.x, camp.Point.z, out bool behind);
                if (!behind) camp.BehindSince = -1f;
                else if (camp.BehindSince < 0f) camp.BehindSince = now;
                double behindFor = camp.BehindSince < 0f ? 0 : now - camp.BehindSince;
                double d = double.MaxValue;
                for (int i = 0; i < _walkers; i++) d = Math.Min(d, CoverRules.Distance(At[i].x, At[i].z));
                Engines(out int workers);
                bool full = Standing.Count >= SiteRules.Most(d) - 1 || workers + 4 > SiteRules.WorkersMost(d);
                bool far = SiteRules.GivesUp(false, players, behindFor, full, _lead);
                if (far && (camp.Truck == null || !GooTrucks.Used(camp.Truck)) && MayVanish(camp.Point))
                {
                    Plugin.Write.LogInfo($"goo site at {camp.Point} left: {players:F0} m off{(behind ? " and behind" : "")}, unseen");
                    Remove(camp, "its site is off and unseen");
                    OneGone(now);
                    return;
                }
            }
            Check(camp);
            if (!camp.Finished)
            {
                if (camp.Workers == 0 || AtWork(camp)) camp.IdleSince = -1f;
                else if (camp.IdleSince < 0f) camp.IdleSince = now;
                else if (SiteRules.Idle(now - camp.IdleSince, true) && MayVanish(camp.Point))
                {
                    Plugin.Write.LogInfo($"goo site at {camp.Point} left: nobody reaches its goo ({GooCrew.Debug(camp)})");
                    Cell(SiteRules.Key(camp.Def.Cx, camp.Def.Cz)).RetryAt = now + 300f;
                    Remove(camp, "nobody reaches its site's goo");
                    OneGone(now);
                    return;
                }
                return;
            }
            if (camp.Packing && !camp.SentAway && now - camp.PackedAt >= 20f) SendAway(camp);
            if (PlayerNear(camp.Point, 20f) || camp.Truck != null && GooTrucks.Used(camp.Truck) || !MayVanish(camp.Point) || !WorkersMayVanish(camp)) return;
            Cell(SiteRules.Key(camp.Def.Cx, camp.Def.Cz)).Finished = true;
            Plugin.Write.LogInfo($"goo site at {camp.Point} left: all clean");
            Remove(camp, "its site is all clean");
            OneGone(now);
            return;
        }

        private static bool AtWork(Camp camp)
        {
            // A laid hose is at it.
            if (camp.Laid) return true;
            var workers = GooCrew.Workers;
            for (int i = 0; i < workers.Count; i++)
            {
                var w = workers[i];
                if (w.Site == camp && w.State == GooCrew.State.Work && (w.Patch != null || w.Target != null)) return true;
            }
            return false;
        }

        // A site goes with its engine and workers: one a tick, the next soon after.
        private static void OneGone(float now) => _nextGo = now + 0.1f;

        private static bool PlayerNear(Vector3 at, float within)
        {
            var players = Net.LocalPlayers;
            for (int i = 0; i < players.Count; i++)
                if (players[i].Position.HasValue && Vector3.Distance(players[i].Position.Value, at) <= within) return true;
            return false;
        }

        // Its clean patches, and when all are, the next ones within reach or none.
        private static void Check(Camp camp)
        {
            if (camp.Finished) return;
            bool left = false;
            for (int i = 0; i < camp.Patches.Count; i++)
            {
                Check(camp, camp.Patches[i]);
                left |= !camp.Patches[i].Clean;
            }
            if (!left) Resurvey(camp, Middle(camp), Time.time);
        }

        private static Vector3 Middle(Camp camp)
        {
            var sum = Vector3.zero;
            int n = 0;
            var workers = GooCrew.Workers;
            for (int i = 0; i < workers.Count; i++)
                if (workers[i].Site == camp && workers[i].Object)
                {
                    sum += workers[i].Object.transform.position;
                    n++;
                }
            return n == 0 ? camp.Point : sum / n;
        }

        // ------------------------------------------------------------------ the look round (fix-5 B1)

        private static readonly List<(Vector3 At, float R)> Around = new List<(Vector3, float)>();
        private static readonly List<GooCrew.Patch> Kept = new List<GooCrew.Patch>();
        private static int _surveyed = -1;
        /// <summary>Pieces asked of the cover, and of those not somebody's already the most whose way is tried.</summary>
        private const int Asked = 32, Tried = 8;

        /// <summary>The goo as it lies now: within 25 m of the crew, else within 60 m. A camp every 3 s at most, one a
        /// frame. Nothing at 60 m: the crew packs up.</summary>
        internal static void Resurvey(Camp camp, Vector3 from, float now)
        {
            if (_rules == null || camp.Gone || camp == _placing || camp.Packing || !SiteRules.On || now < camp.NextSurvey
                || Time.frameCount == _surveyed || !Standing.Contains(camp)) return;
            _surveyed = Time.frameCount;
            camp.NextSurvey = now + 3f;
            Kept.Clear();
            for (int i = 0; i < camp.Patches.Count; i++)
                if (!camp.Patches[i].Clean) Kept.Add(camp.Patches[i]);
            bool dirty = Kept.Count > 0;
            int near = NewGoo(camp, from, 25f, 1.5f, out bool puddle);
            if (near < 0) return;
            int wide = 0;
            if (near == 0 && (wide = NewGoo(camp, from, 60f, 4f, out puddle)) < 0) return;
            if (SiteRules.Next(dirty, near, wide, puddle ? 1 : 0) == 3)
            {
                if (now >= camp.Grace) PackUp(camp, now);
                return;
            }
            for (int i = 0; i < Around.Count && Kept.Count < 8; i++) Kept.Add(new GooCrew.Patch { At = Around[i].At, R = Around[i].R });
            // With nothing to list (only puddles) the old ones stay: a site always has a first patch.
            if (Kept.Count == 0) return;
            camp.Patches.Clear();
            camp.Patches.AddRange(Kept);
        }

        // Left in Around: the cover a walker can get to that is nobody's yet. -1: not looked at.
        private static int NewGoo(Camp camp, Vector3 from, float radius, float dy, out bool puddle)
        {
            if (GooCrew.GooAround(from, radius, dy, Asked, Around, out puddle) < 0) return -1;
            int n = 0, tried = 0;
            for (int i = 0; i < Around.Count && tried < Tried; i++)
            {
                var one = Around[i];
                if (Taken(camp, one.At)) continue;
                tried++;
                if (Stands(one.At, one.R, from)) Around[n++] = one;
            }
            Around.RemoveRange(n, Around.Count - n);
            return n;
        }

        // A patch of this camp already, or within 3 m of another's.
        private static bool Taken(Camp camp, Vector3 at)
        {
            for (int c = 0; c < Standing.Count; c++)
            {
                var other = Standing[c];
                float within = other == camp ? 0.5f : 3f;
                for (int i = 0; i < other.Patches.Count; i++)
                    if (!other.Patches[i].Clean && (other.Patches[i].At - at).sqrMagnitude < within * within) return true;
            }
            return false;
        }

        // Ground to stand on at the rim on the side facing whoever comes and one more of the four, and a free line there
        // from where they are, or from 4 m to either side of it.
        private static bool Stands(Vector3 at, float r, Vector3 from)
        {
            float rim = (float)TruckRules.Rim(r * 0.6);
            var toward = new Vector3(from.x - at.x, 0f, from.z - at.z);
            toward = toward.sqrMagnitude < 0.01f ? Vector3.forward : toward.normalized;
            if (!Footing(at + toward * rim, at.y)) return false;
            bool other = false;
            for (int k = 1; k < 4 && !other; k++) other = Footing(at + Quaternion.Euler(0f, k * 90f, 0f) * toward * rim, at.y);
            if (!other) return false;
            var end = at + toward * rim + Vector3.up;
            var aside = Vector3.Cross(Vector3.up, toward) * 4f;
            for (int k = 0; k < 3; k++)
                if (!Physics.Linecast(from + Vector3.up + (k == 0 ? Vector3.zero : k == 1 ? aside : -aside), end, Disasters.Ground.Solid,
                                      QueryTriggerInteraction.Ignore)) return true;
            return false;
        }

        private static bool Footing(Vector3 point, float y) =>
            Physics.Raycast(point + Vector3.up * 1.5f, Vector3.down, out var hit, 2.5f, Disasters.Ground.Solid)
            && hit.normal.y >= 0.8f && Mathf.Abs(hit.point.y - y) <= 0.5f;

        // No goo left anywhere near: the workers go to their places, an engine's by it, else together a little way off.
        private static void PackUp(Camp camp, float now)
        {
            camp.Packing = camp.Finished = true;
            camp.PackedAt = now;
            Stow(camp);
            var last = camp.Patches[camp.Patches.Count - 1].At;
            var away = Away(last);
            var middle = last + away * 8f;
            var engine = camp.Truck != null && camp.Truck.Object ? camp.Truck.Object.transform : null;
            var workers = GooCrew.Workers;
            for (int i = 0, k = 0; i < workers.Count; i++)
            {
                var w = workers[i];
                if (w.Site != camp) continue;
                if (engine)
                {
                    var back = engine.position - w.Post;
                    back.y = 0f;
                    if (back.sqrMagnitude > 0.01f) w.Facing = back.normalized;
                }
                else
                {
                    float angle = (k % 2 == 0 ? 1f : -1f) * ((k + 1) / 2) * 20f;
                    var over = last + Quaternion.Euler(0f, angle, 0f) * away * (6f + 2f * (k % 3));
                    GooCrew.Post(w, over, middle - over);
                }
                k++;
            }
            Plugin.Write.LogInfo($"goo site at {camp.Point}: no goo within 60 m, packs up");
        }

        // Flat, from the nearest player to a place; forward with none.
        private static Vector3 Away(Vector3 at)
        {
            var players = Net.LocalPlayers;
            var away = Vector3.zero;
            float least = float.MaxValue;
            for (int i = 0; i < players.Count; i++)
            {
                if (!players[i].Position.HasValue) continue;
                var from = at - players[i].Position.Value;
                if (from.sqrMagnitude >= least) continue;
                least = from.sqrMagnitude;
                away = from;
            }
            away.y = 0f;
            return away.sqrMagnitude < 0.01f ? Vector3.forward : away.normalized;
        }

        // Still there 20 s after packing: off to where they may leave, away from the nearest player first.
        private static void SendAway(Camp camp)
        {
            var away = Away(camp.Point);
            for (int k = 0; k < 16; k++)
            {
                int turn = k / 2;
                var point = camp.Point + Quaternion.Euler(0f, ((turn + 1) / 2) * 45f * (turn % 2 == 1 ? 1f : -1f), 0f) * away * (k % 2 == 0 ? 20f : 40f);
                if (!Puddles.Ground(point) || !GroundAt(point.x, point.z, out var at) || !MayVanish(at)) continue;
                var workers = GooCrew.Workers;
                for (int i = 0; i < workers.Count; i++)
                {
                    var w = workers[i];
                    if (w.Site != camp) continue;
                    GooCrew.Post(w, at, at - camp.Point);
                    w.Leaving = true;
                }
                camp.SentAway = true;
                return;
            }
        }

        private static bool WorkersMayVanish(Camp camp)
        {
            var workers = GooCrew.Workers;
            for (int i = 0; i < workers.Count; i++)
            {
                var w = workers[i];
                if (w.Site == camp && w.Object && !w.Hidden && !MayVanish(w.Object.transform.position)) return false;
            }
            return true;
        }

        private static void Check(Camp camp, GooCrew.Patch patch)
        {
            if (patch.Clean || !GooPool.CoverKnows(patch.At) || GooPool.CoverLeft(patch.At, patch.R) > 0f) return;
            patch.Clean = true;
            var places = Cell(SiteRules.Key(camp.Def.Cx, camp.Def.Cz)).Places;
            if (places.Count >= 8) places.RemoveAt(0);
            places.Add((patch.At, patch.R));
        }

        // What was cleaned stays clean when its tiles are looked at anew.
        private static void Again()
        {
            // Cells are only ever added.
            if (AgainList.Count != Cells.Count)
            {
                AgainList.Clear();
                AgainList.AddRange(Cells.Values);
            }
            if (AgainList.Count == 0) return;
            // The empty and the far ones don't use up the turn.
            for (int n = 0; n < 8 && n < AgainList.Count; n++)
            {
                var cell = AgainList[_againAt = (_againAt + 1) % AgainList.Count];
                if (cell.Places.Count == 0 || Nearest(cell.Places[0].At) > GooCover.Reach) continue;
                Again(cell);
                return;
            }
        }

        private static void Again(Cleaned cell)
        {
            for (int i = 0; i < cell.Places.Count; i++)
            {
                var (at, r) = cell.Places[i];
                if (Nearest(at) <= GooCover.Reach && GooPool.CoverLeft(at, r) > 0f) GooPool.CoverWipe(at, r, 255);
            }
        }

        internal static void Detach(Camp camp)
        {
            var truck = camp.Truck;
            GooTrucks.Unpin(truck);
            WithoutEngine(camp);
            truck.Site = null;
            truck.NoCrew = true;
            Plugin.Write.LogInfo($"goo site at {camp.Point}: its engine was driven away");
        }

        /// <summary>A site goes on with mops: its workers stay, its engine is no longer its.</summary>
        internal static void WithoutEngine(Camp camp)
        {
            var truck = camp.Truck;
            if (truck == null) return;
            Stow(camp);
            GooCrew.Detach(truck);
            camp.Truck = null;
            camp.Kind = SiteRules.Mops;
            camp.Hose = null;
        }

        private static void Remove(Camp camp, string why)
        {
            // In use this very moment: the engine is the player's before the site goes.
            if (camp.Truck != null && camp.Truck.Object && GooTrucks.Used(camp.Truck)) GooTrucks.Claim(camp.Truck);
            Standing.Remove(camp);
            camp.Gone = true;
            GooCrew.Leave(camp);
            if (camp.Truck == null) return;
            Stow(camp);
            GooTrucks.Remove(camp.Truck, why);
        }

        // The leak is over, or there are to be no sites: the engines and workers stay for the trucks' own tidying.
        private static void Close()
        {
            if (_rules == null) return;
            _rules = null;
            if (_placing != null)
            {
                // Half made: its workers rest too, and an engine still on its way goes as it comes.
                _placing.Gone = _placing.Truck == null;
                if (!Standing.Contains(_placing)) Standing.Add(_placing);
            }
            _placing = null;
            _search = null;
            _scanning = false;
            // Ways no longer looked at would keep the engines "in view from ahead".
            _walkers = 0;
            for (int i = 0; i < Standing.Count; i++)
            {
                var camp = Standing[i];
                camp.Finished = true;
                for (int k = 0; k < camp.Patches.Count; k++) camp.Patches[k].Clean = true;
                Stow(camp);
            }
            Standing.Clear();
            Cells.Clear();
            AgainList.Clear();
            Known.Clear();
            var trucks = GooTrucks.Trucks;
            for (int i = 0; i < trucks.Count; i++) Unlight(trucks[i]);
        }

        // ------------------------------------------------------------------ the hose

        /// <summary>The water is from a hose a site holds laid out: nobody's.</summary>
        internal static bool Ours(GameObject water)
        {
            if (!water) return false;
            try { return Held(water); }
            catch (Exception) { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Held(GameObject water)
        {
            var hose = water.GetComponentInParent<FireTruckHose>();
            if (!hose) return false;
            for (int i = 0; i < Standing.Count; i++)
                if (Standing[i].Laid && Standing[i].Hose == hose) return !hose.IsPlayersGrabbing();
            for (int i = 0; i < Stowed.Length; i++)
                if (Stowed[i].Hose == hose && Time.time < Stowed[i].Until) return !hose.IsPlayersGrabbing();
            return false;
        }

        private static void Hose(Camp camp, float now, float seconds)
        {
            if (camp.HoseBroken || camp == _placing || !camp.Truck.Object || !camp.Truck.Parked) return;
            try { Lay(camp, now, seconds); }
            catch (Exception e)
            {
                camp.HoseBroken = true;
                camp.Laid = false;
                Plugin.Write.LogWarning($"goo site at {camp.Point} has no stream: {e}");
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Lay(Camp camp, float now, float seconds)
        {
            var truck = camp.Truck;
            var frame = truck.Object.transform;
            if (!camp.Hose)
            {
                var toward = camp.Patches[0].At - frame.position;
                float best = float.MinValue;
                foreach (var one in truck.Object.GetComponentsInChildren<FireTruckHose>())
                {
                    float dot = Vector3.Dot(one.transform.position - frame.position, toward);
                    if (dot <= best) continue;
                    best = dot;
                    camp.Hose = one;
                }
                if (!camp.Hose)
                {
                    camp.HoseBroken = true;
                    Plugin.Write.LogInfo($"goo site at {camp.Point} has no stream: its engine has no hose");
                    return;
                }
                camp.Home = frame.InverseTransformPoint(camp.Hose.transform.position);
                camp.HoseBody = camp.Hose.GetComponent<Rigidbody>();
                camp.HoseJoint = camp.Hose.GetComponent<ConfigurableJoint>();
            }
            var hose = camp.Hose;
            var body = camp.HoseBody;
            // In a player's hand it is theirs; the game stows it 3 s after they let go.
            if (hose.IsPlayersGrabbing())
            {
                if (camp.Laid) body.isKinematic = false;
                Touchable(camp);
                camp.Laid = false;
                camp.RelayAt = now + 5f;
                return;
            }
            if (truck.Vehicle && Candidates.Occupied(truck.Vehicle))
            {
                Stow(camp);
                camp.RelayAt = now + 5f;
                return;
            }
            if (camp.Finished) return;
            var home = frame.TransformPoint(camp.Home);
            if (camp.AimAt == null || camp.AimAt.Clean || now >= camp.NextAim)
            {
                var was = camp.AimAt;
                camp.AimAt = Within(camp, home);
                if (was != camp.AimAt)
                {
                    if (was != null && was.Clean) camp.HoseCleaned++;
                    camp.AimSince = now;
                }
                // On a patch until it is clean; a half minute at most.
                camp.NextAim = now + 30f;
            }
            var aim = camp.AimAt;
            if (aim == null)
            {
                Stow(camp);
                return;
            }
            var to = aim.At - home;
            to.y = 0f;
            float far = to.magnitude;
            var way = far > 0.1f ? to / far : frame.forward;
            var nozzle = home + way * Mathf.Clamp(far - Ahead, 0.5f, HoseOut);
            // The ground under it is asked for a new patch and while it moves.
            float mx = nozzle.x - camp.Nozzle.x, mz = nozzle.z - camp.Nozzle.z;
            if (!camp.Laid || camp.UnderAim != aim || mx * mx + mz * mz > 0.0025f)
            {
                camp.NozzleY = Under(nozzle, aim.At.y) + 0.35f;
                camp.UnderAim = aim;
            }
            nozzle.y = camp.NozzleY;
            float heading = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            bool lay = !camp.Laid;
            if (lay)
            {
                if (now < camp.RelayAt) return;
                var joint = camp.HoseJoint;
                var limit = joint.linearLimit;
                limit.limit = 10f;
                joint.linearLimit = limit;
                body.isKinematic = true;
                // No hand takes it: a grab of a laid hose, held in its place, throws the player (run crews1: 55 m off and
                // under the map). It is for looks and for cleaning.
                foreach (var one in hose.GetComponentsInChildren<Collider>(true))
                {
                    if (!one.enabled) continue;
                    one.enabled = false;
                    camp.Untouchable.Add(one);
                }
                camp.Aim = heading;
                camp.Nozzle = nozzle;
            }
            else
            {
                camp.Aim = Mathf.MoveTowardsAngle(camp.Aim, heading, AimRate * seconds);
                camp.Nozzle = Vector3.MoveTowards(camp.Nozzle, nozzle, NozzleRate * seconds);
            }
            var turn = Quaternion.Euler(-15f, camp.Aim, 0f);
            body.position = camp.Nozzle;
            body.rotation = turn;
            hose.transform.SetPositionAndRotation(camp.Nozzle, turn);
            if (!lay) return;
            hose.SetWireOn(true);
            hose.SetWaterParticleOn(true);
            camp.Laid = true;
            Plugin.Write.LogInfo($"goo site at {camp.Point}: hose laid, nozzle {camp.Nozzle}, {far:F1} m from stowed to the patch");
        }

        private static void Touchable(Camp camp)
        {
            for (int i = 0; i < camp.Untouchable.Count; i++)
                if (camp.Untouchable[i]) camp.Untouchable[i].enabled = true;
            camp.Untouchable.Clear();
        }

        private static double[] _away = new double[16];
        private static bool[] _clean = new bool[16], _reaches = new bool[16];

        // The patch with cover left that the water reaches, nearest to where the nozzle is.
        private static GooCrew.Patch Within(Camp camp, Vector3 home)
        {
            int count = camp.Patches.Count;
            if (count > _away.Length)
            {
                _away = new double[count];
                _clean = new bool[count];
                _reaches = new bool[count];
            }
            var from = camp.Laid ? camp.Nozzle : home;
            for (int i = 0; i < count; i++)
            {
                var patch = camp.Patches[i];
                float dx = patch.At.x - home.x, dz = patch.At.z - home.z, reach = HoseOut + Ahead;
                _clean[i] = patch.Clean;
                _reaches[i] = dx * dx + dz * dz <= reach * reach;
                dx = patch.At.x - from.x;
                dz = patch.At.z - from.z;
                _away[i] = dx * dx + dz * dz;
            }
            int best = SiteRules.NearestDirty(_away, _clean, _reaches, count);
            return best < 0 ? null : camp.Patches[best];
        }

        private static float Under(Vector3 at, float near) =>
            Physics.Raycast(new Vector3(at.x, near + 3f, at.z), Vector3.down, out var hit, 8f, Disasters.Ground.Solid, QueryTriggerInteraction.Ignore)
                ? hit.point.y : near;

        private static Vector3 Land(Camp camp)
        {
            var at = camp.Nozzle + Quaternion.Euler(0f, camp.Aim, 0f) * Vector3.forward * Ahead;
            at.y = Under(at, camp.AimAt.At.y);
            return at;
        }

        // Back on its engine, water off.
        private static void Stow(Camp camp)
        {
            if (!camp.Laid) return;
            camp.Laid = false;
            try { PutBack(camp); }
            catch (Exception e)
            {
                camp.HoseBroken = true;
                Plugin.Write.LogWarning($"goo site at {camp.Point}: its hose stays out: {e}");
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PutBack(Camp camp)
        {
            var hose = camp.Hose;
            if (!hose) return;
            hose.GetComponent<Rigidbody>().isKinematic = false;
            Touchable(camp);
            if (hose.IsPlayersGrabbing()) return;
            Stowed[_stowed++ % Stowed.Length] = (hose, Time.time + Drops);
            var joint = hose.GetComponent<ConfigurableJoint>();
            var limit = joint.linearLimit;
            limit.limit = 0.001f;
            joint.linearLimit = limit;
            hose.SetWaterParticleOn(false);
            hose.ReturnHoseToStart();
        }

        // ------------------------------------------------------------------ wiping, sound, lights

        // One wipe a frame at most, the crews in turn; those that would draw the cover again wait past a few a second.
        private static void Wipe(float now)
        {
            if (now - _window >= 1f)
            {
                _window = now;
                _drawn = 0;
            }
            var workers = GooCrew.Workers;
            int n = workers.Count + Standing.Count;
            for (int k = 0; k < n; k++)
            {
                int i = (_wiper + k) % n;
                Vector3 at;
                float radius;
                int amount;
                GooCrew.Worker worker = null;
                Camp camp = null;
                if (i < workers.Count)
                {
                    worker = workers[i];
                    if (worker.Hidden || worker.Patch == null || worker.Patch.Clean || worker.State != GooCrew.State.Work || now < worker.NextWipe) continue;
                    worker.NextWipe = now + 0.5f;
                    at = worker.Patch.At;
                    // By the patch's own radius, so that its own piece gets the whole amount and all of it can go.
                    radius = worker.Patch.R;
                    amount = SiteRules.MopAmount;
                }
                else
                {
                    camp = Standing[i - workers.Count];
                    if (!camp.Laid || camp.AimAt == null || now < camp.NextWipe) continue;
                    camp.NextWipe = now + 0.5f;
                    at = Land(camp);
                    radius = Mathf.Max(2f, camp.AimAt.R);
                    amount = SiteRules.HoseAmount;
                }
                // Every wipe takes; only the drawing waits its turn.
                if (GooPool.CoverWipe(at, radius, amount, false))
                {
                    Wipes++;
                    // A crew's wipe counts inside the automatic rate: the drying pays it off.
                    var ledger = GooClean.Ledger;
                    if (GooEvent.Cleaning && ledger.CrewMay)
                        ledger.Ahead += ledger.TookCrew(GooPlan.CrewWipe);
                }
                if (worker != null) Stepped(worker);
                else Check(camp, camp.AimAt);
                _wiper = i + 1;
                break;
            }
            if (_drawn >= SiteRules.RedrawsASecond) return;
            int drawn = GooPool.CoverDrawDue();
            _drawn += drawn;
            Redraws += drawn;
        }

        // A puff as a patch steps down a quarter, and it is remembered once clean.
        private static void Stepped(GooCrew.Worker worker)
        {
            var patch = worker.Patch;
            int quarters = Mathf.CeilToInt(GooPool.CoverLeft(patch.At, patch.R) * 4f);
            if (quarters < patch.Quarters)
            {
                patch.Quarters = quarters;
                if (GooView.CameraDistance(patch.At) <= 40f) GooView.Few(patch.At);
            }
            if (quarters > 0) return;
            if (worker.Site != null) Check(worker.Site, patch);
            else patch.Clean = GooPool.CoverKnows(patch.At);
        }

        private static void Sounds(float now)
        {
            _nextSound = now + 0.1f;
            var workers = GooCrew.Workers;
            for (int i = 0; i < workers.Count; i++)
            {
                var w = workers[i];
                if (w.Hidden || !w.Object || w.State != GooCrew.State.Work || now < w.NextSound) continue;
                var body = w.Object.transform;
                if (GooView.CameraDistance(body.position) > 25f) continue;
                w.NextSound = now + 1.2f;
                GooSounds.Mop(body.position + body.forward * 0.8f, ref w.Stroke);
            }
        }

        private static void Lights(float now)
        {
            _nextFlash = now + 0.5f;
            _phase = !_phase;
            var trucks = GooTrucks.Trucks;
            for (int i = 0; i < trucks.Count; i++)
            {
                var truck = trucks[i];
                if (!truck.Object || !truck.Plant && truck.Site == null) continue;
                try { Flash(truck); }
                catch (Exception e)
                {
                    truck.Flashing = false;
                    truck.Beacons = new Renderer[0];
                    Plugin.Write.LogWarning("a goo truck's beacons stay dark: " + e.Message);
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Flash(GooTrucks.Made truck)
        {
            if (GooView.CameraDistance(truck.Object.transform.position) > 120f || truck.Vehicle && Candidates.Occupied(truck.Vehicle))
            {
                Unlight(truck);
                return;
            }
            if (truck.Beacons == null) Find(truck);
            if (!truck.Flashing)
                for (int i = 0; i < truck.Beacons.Length; i++) truck.BeaconWas[i] = truck.Beacons[i] && truck.Beacons[i].enabled;
            truck.Flashing = truck.Beacons.Length > 0;
            for (int i = 0; i < truck.Beacons.Length; i++)
                if (truck.Beacons[i]) truck.Beacons[i].enabled = truck.BeaconRed[i] == _phase;
        }

        private static void Find(GooTrucks.Made truck)
        {
            var found = new List<Renderer>();
            var red = new List<bool>();
            var lights = new List<string>();
            foreach (var renderer in truck.Object.GetComponentsInChildren<Renderer>(true))
            {
                var name = renderer.name;
                if (name.IndexOf("Light", StringComparison.OrdinalIgnoreCase) >= 0) lights.Add($"{name} {(renderer.enabled ? "on" : "off")}");
                bool isRed = name.Contains("Red_Lights");
                if (!isRed && !name.Contains("Blue_Lights")) continue;
                found.Add(renderer);
                red.Add(isRed);
            }
            truck.Beacons = found.ToArray();
            truck.BeaconRed = red.ToArray();
            truck.BeaconWas = new bool[found.Count];
            if (_saidLights) return;
            _saidLights = true;
            Plugin.Write.LogInfo($"goo truck lights: {found.Count} beacons; renderers: {string.Join(", ", lights)}");
        }

        private static void Unlight(GooTrucks.Made truck)
        {
            if (!truck.Flashing) return;
            truck.Flashing = false;
            for (int i = 0; i < truck.Beacons.Length; i++)
                if (truck.Beacons[i]) truck.Beacons[i].enabled = truck.BeaconWas[i];
        }

        internal static string Report()
        {
            int mops = 0, engine = 0, both = 0, streams = 0, finished = 0, workers = 0, onRoad = 0;
            foreach (var camp in Standing)
            {
                if (camp.Kind == SiteRules.Mops) mops++;
                else if (camp.Kind == SiteRules.Engine) engine++;
                else both++;
                if (camp.Laid) streams++;
                if (camp.Finished) finished++;
                if (camp.OnRoad) onRoad++;
            }
            foreach (var w in GooCrew.Workers)
                if (w.Site != null) workers++;
            return FormattableString.Invariant($"goo sites: {Standing.Count} standing ({mops} mops, {engine} engine, {both} both, {finished} finished), ") +
                   FormattableString.Invariant($"{engine + both} engines, {streams} streaming, {workers} workers; {Made} made, {MadeInView} in view; ") +
                   FormattableString.Invariant($"{Wipes} wipes, {Redraws} redraws asked; worst tick {WorstMs:F2} ms, with a spawn {WorstSpawnMs:F2} ms") +
                   FormattableString.Invariant($"; first tick {FirstMs:F2} ms, {Over03} of {_ticks} ticks over 0.3 ms, {Over1} over 1 ms; {CameInView} engines taken back; refused: ") +
                   string.Join(", ", RefusedSaid()) + "; over 0.3 ms by step: " + string.Join(", ", OverSaid()) +
                   "; over 0.3 ms by part: " + string.Join(", ", PartsSaid()) + $"; most rays in a tick {_raysMost}; way sites {WayMade}, refused: " + string.Join(", ", WaySaid()) +
                   $"; way slots near {WayNear} far {WayFar}; road points near the players {(_walkers > 0 ? RoadCache.Near(At[0], 100f) : 0)}; {onRoad} on the road, {Standing.Count - onRoad} off it; " + GooCrew.Cost() +
                   FormattableString.Invariant($"; made {Appeared} things ({AppearedNear} at 20 to 50 m, {FrontOpen} in front and open), the nearest at ") +
                   FormattableString.Invariant($"{(Appeared == 0 ? -1f : LeastAppear):F0} m, {AppearRays} lines cast to hide them, {PathRefused} refused ahead of a car");
        }

        private static string[] OverSaid()
        {
            var said = new string[Over03By.Length];
            for (int i = 0; i < said.Length; i++) said[i] = $"{Did[i]} {Over03By[i]}";
            return said;
        }

        private static string[] WaySaid()
        {
            var said = new string[WayRefused.Length];
            for (int i = 0; i < said.Length; i++) said[i] = $"{WayWhy[i]} {WayRefused[i]}";
            return said;
        }

        private static string[] PartsSaid()
        {
            var said = new string[Over03Part.Length];
            for (int i = 0; i < said.Length; i++) said[i] = $"{Parts[i]} {Over03Part[i]}";
            return said;
        }

        private static string[] RefusedSaid()
        {
            var said = new string[Refused.Length];
            for (int i = 0; i < said.Length; i++) said[i] = $"{Why[i]} {Refused[i]}";
            return said;
        }

        /// <summary>The world is going.</summary>
        internal static void Forget()
        {
            Standing.Clear();
            Cells.Clear();
            AgainList.Clear();
            Known.Clear();
            RoadCache.Clear();
            _saidRoad = false;
            _placing = null;
            _search = null;
            _rules = null;
            _broken = _saidLights = _scanning = false;
            Array.Clear(Stowed, 0, Stowed.Length);
        }
    }
}
