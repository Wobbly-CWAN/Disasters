// What Mode = waves (SelfTestWavesShort.cs) stands on: the fleet, the deck, what is measured every step, and switching off.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using NWH.DWP2.WaterObjects;
using UnityEngine;
using Object = UnityEngine.Object;
using Settings = Disasters.Settings;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const float DuskTime = 180f, Surface = (float)Sea.Flat;
        private const string SmallFishingBoat = "5c249a081a2d1214bb397963825193ad", FishingBoat = "72dfd91423fb6a649a97ebef218253c9";
        private static readonly Vector3 WaveBeach = new Vector3(1330f, 8f, 625f);

        private sealed class Sailing
        {
            internal string Name, Asset;
            internal PlayerVehicle Vehicle;
            internal Vector3 From, Last;
            internal Quaternion Facing;
            internal bool Told, Lost, Turned;
            internal int Seen;
            // Over 100 degrees and upright again by the mod, in game seconds; -1 until it happens.
            internal float OverAt = -1f, RightedAt = -1f;
            // The unbroken times over 100 degrees while empty, over all the sections.
            internal float OverSince = -1f, LongestOver;
            internal bool ByMod;
            /// <summary>How heavy the mod last found it.</summary>
            internal double Heavy;
        }

        private sealed class Sailed
        {
            internal readonly List<double> Water = new List<double>(), Boat = new List<double>(), Tilt = new List<double>();
            internal int Steps, Good, PutBacks;
            // Why a step wasn't good.
            internal int Gone, NotHeld, NotHanded, MainOff, NotOurs;
            internal double Lowest = 100, FirstOver = -1, OverHeight, Most;
            internal float Fastest;
            internal double Follow, Corr, Tilt95;
            // Fastest up, fastest up or down of the boat and of the water under it, and the centre's most height over the water.
            internal double Up, Rise, WaterRise, Above = -100;
            internal double BoatLow = double.MaxValue, BoatHigh = double.MinValue, WaterLow = double.MaxValue, WaterHigh = double.MinValue;
            internal double Share => Steps == 0 ? 0 : (double)Good / Steps;
            internal bool Follows => Follow >= 0.6 && Follow <= 1.3 && Corr >= 0.7;
        }

        private readonly List<Sailing> _fleet = new List<Sailing>();
        private GameObject _platform;
        private Action _tuningBack;
        private float _wavesBegan;
        private bool _keepingSea, _seaLoadChecked;
        private float _wavesMost;

        // Over the highest crests, and downwind of the boats' row. The shelf's section moves it.
        private static Vector3 HomeDeck => new Vector3(OpenSea.x, Surface + 30f, OpenSea.z + 80f);
        private static Vector3 _deck;
        private static Vector3 Deck => _deck;

        private bool NoWaveTime(string what, float needs)
        {
            if (_intruder != null) { Skip(what, $"{Intruder}: {_intruder}"); return true; }
            if (Time.time - _wavesBegan + needs <= _wavesMost) return false;
            Skip(what, $"no time left in the {_wavesMost / 60f:F0} minutes");
            return true;
        }

        private void KeepTuning()
        {
            double waves = Tuning.Waves, storm = Tuning.WaveStorm, now = Tuning.WaveNow, time = Tuning.WaveTime, flip = Tuning.WaveFlip, lift = Tuning.WaveLift, weight = Tuning.WaveWeight,
                   higher = Tuning.WaveHighWeight, fog = Tuning.WaveFog, foam = Tuning.WaveFoam, spray = Tuning.WaveSpray, hull = Tuning.WaveBoatSpray,
                   dark = Tuning.WaveDark, across = Tuning.WaveAcross, swim = Tuning.WaveSwim, sound = Tuning.WaveSound, anchor = Tuning.WaveAnchor;
            _tuningBack = () =>
            {
                Tuning.Waves = waves;
                Tuning.WaveStorm = storm;
                Tuning.WaveNow = now;
                Tuning.WaveTime = time;
                Tuning.WaveFlip = flip;
                Tuning.WaveLift = lift;
                Tuning.WaveWeight = weight;
                Tuning.WaveHighWeight = higher;
                Tuning.WaveFog = fog;
                Tuning.WaveFoam = foam;
                Tuning.WaveSpray = spray;
                Tuning.WaveBoatSpray = hull;
                Tuning.WaveDark = dark;
                Tuning.WaveAcross = across;
                Tuning.WaveSwim = swim;
                Tuning.WaveSound = sound;
                Tuning.WaveAnchor = anchor;
            };
        }

        // Between the sea's run and another: its settings and its weather go back.
        private void AfterWaves()
        {
            RestoreWaves();
            _skyBack?.Invoke();
            _skyBack = null;
        }

        // Also after a run without the sea, which it leaves alone.
        private void RestoreWaves()
        {
            if (_tuningBack == null) return;
            _tuningBack?.Invoke();
            _tuningBack = null;
            _throttle = _rudder = 0f;
            NextOff();
            Settings.Active.Value = true;
            BoatHitsOff();
            Uncap(false);
            FogWatchOff();
            if (_platform) Object.Destroy(_platform);
            if (!_keepingSea) return;
            _keepingSea = false;
            var world = UnitySingleton<WorldManager>.GetRawInstance();
            if (world)
                foreach (var chunk in SeaChunks()) world.RemoveKeepChunkLoaded(chunk);
        }

        // Round the open sea: a chunk the game unloads takes its boats with it.
        private static IEnumerable<Vector2Int> SeaChunks()
        {
            for (int x = -11; x <= -9; x++)
                for (int z = -11; z <= -8; z++) yield return new Vector2Int(x, z);
        }

        private void KeepSea()
        {
            _keepingSea = true;
            foreach (var chunk in SeaChunks()) UnitySingleton<WorldManager>.Instance.AddKeepChunkLoaded(chunk);
        }

        private static PlayerCharacter Living()
        {
            var c = Character();
            return c && !c.IsDead() ? c : null;
        }

        // W5 is about the boats: nobody drowns in it.
        private static void Breathe()
        {
            var c = Living();
            var movement = c ? c.GetPlayerCharacterMovement() : null;
            if (movement) movement.bDrowning = false;
        }

        // Somewhere dry to stand by the boats: nothing of it can be seen.
        private void Platform()
        {
            _platform = new GameObject("DisastersSelfTest sea platform") { layer = LayerMask.NameToLayer("World") };
            _platform.transform.position = Deck - Vector3.up * 0.5f;
            ModInterop.AddComponent<BoxCollider>(_platform).size = new Vector3(8f, 1f, 8f);
        }

        private IEnumerator OnDeck()
        {
            yield return Until(() => Living(), 15f);
            if (!Living()) { Check("R on deck: the player is alive", false); yield break; }
            if (Presser.IsSeated == true)
            {
                var interactor = LocalPc(0).GetPlayerControllerInteractor();
                var seat = interactor ? ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction()) : null;
                if (seat) seat.RequestExit(LocalPc(0));
                yield return Wait(2f);
            }
            Character().SetPlayerPositionAndRotation(Deck + Vector3.up * 1.2f, Character().GetPlayerRotation(), true);
            var world = UnitySingleton<WorldManager>.Instance;
            var loaded = new Outcome();
            yield return Until(() => SeaChunks().All(c => world.IsChunkLoaded(c) && world.IsSceneChunkLoaded(c)), 20f, loaded);
            if (!_seaLoadChecked)
            {
                _seaLoadChecked = true;
                Check("R the chunks round the test are loaded", loaded.Ok, $"after {loaded.Seconds:F1} s");
            }
            else if (!loaded.Ok) Check("R on deck: the chunks round the test are still loaded", false);
            Character().GetRagdollController().Wakeup(true);
            yield return Wait(1f);
            var feet = Character().GetCenterFeetPosition();
            bool down = LocalPcs().Any(pc => pc && pc.GetPlayerCharacter() && pc.GetPlayerCharacter().GetRagdollController().IsKnockedout());
            Check("R on deck: the player stands on it, nobody knocked out",
                  Mathf.Abs(feet.y - Deck.y) <= 1.5f && new Vector2(feet.x - Deck.x, feet.z - Deck.z).magnitude < 6f && !down,
                  $"feet {feet}, deck {Deck}, knocked out {down}");
        }

        // A copy unless asked: a thing the world came with is swapped at its first chunk border, in the middle of a measurement.
        private IEnumerator Launch(string name, string address, float x, float z, float yaw, bool original = false)
        {
            var made = new List<Tracked>();
            float px = OpenSea.x + x, pz = OpenSea.z + z;
            var at = new Vector3(px, Surface + (float)WaveField.Height(px, pz, Sea.StepTime) + 0.3f, pz);
            var others = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && ModInterop.As<PlayerVehicleSea>(v) != null && (v.transform.position - at).magnitude < 30f).ToList();
            Check($"R {name}: no other boat within 30 m", others.Count == 0, string.Join(", ", others.Select(v => $"{v.name} at {v.transform.position}")));
            yield return Spawn(address, at, made, name, asSceneObject: original);
            if (made.Count == 0) yield break;
            var boat = new Sailing
            {
                Name = name, Vehicle = made[0].Original.GetComponent<PlayerVehicle>(), From = at, Last = at, Facing = Quaternion.Euler(0f, yaw, 0f),
            };
            boat.Asset = boat.Vehicle.GetAssetId().ToString();
            _fleet.Add(boat);
            SetBack(boat);
        }

        // Whoever sits in it goes with it: a seated driver is a body of its own, joined to the seat, which left behind yanks
        // the boat. All of it moves at the water's own speed.
        private static void SetBack(Sailing boat)
        {
            if (!boat.Vehicle) return;
            var body = boat.Vehicle.GetComponent<Rigidbody>();
            var transform = boat.Vehicle.transform;
            // On the water as it is now, not the flat sea's level.
            var from = boat.From;
            var sea = WaveField.Shape;
            sea.At(from.x, from.z, Sea.StepTime, SeaDepth.At(from.x, from.z), null, out var water);
            from.y = Surface + (float)water.Y + 0.3f;
            var flow = new Vector3((float)water.Ux, (float)water.Uy, (float)water.Uz);
            // All of them worked out before any is set: the parts are parent and child.
            var turn = boat.Facing * Quaternion.Inverse(transform.rotation);
            var parts = new List<(Rigidbody Body, Vector3 At, Quaternion Turned)>();
            foreach (var pc in LocalPcs())
            {
                if (!pc || !pc.GetPlayerCharacter()) continue;
                var interactor = pc.GetPlayerControllerInteractor();
                var seat = interactor ? ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction()) : null;
                if (!seat || seat.GetComponentInParent<PlayerVehicle>() != boat.Vehicle) continue;
                // Parents come first.
                foreach (var part in pc.GetPlayerCharacter().GetComponentsInChildren<Rigidbody>())
                {
                    var at = Placing.Part(Of(part.transform.position), Of(transform.position), Of(transform.right), Of(transform.up), Of(transform.forward),
                                          Of(from), Of(boat.Facing * Vector3.right), Of(boat.Facing * Vector3.up), Of(boat.Facing * Vector3.forward));
                    parts.Add((part, new Vector3((float)at.X, (float)at.Y, (float)at.Z), turn * part.transform.rotation));
                }
            }
            transform.SetPositionAndRotation(from, boat.Facing);
            body.position = from;
            body.rotation = boat.Facing;
            if (!body.isKinematic)
            {
                body.velocity = flow;
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }
            foreach (var (part, at, turned) in parts)
            {
                part.transform.SetPositionAndRotation(at, turned);
                part.position = at;
                part.rotation = turned;
                if (part.isKinematic) continue;
                part.velocity = flow;
                part.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            boat.Last = from;
            boat.OverSince = -1f;
            // The jump isn't a turn of the surface.
            var held = HeldBoat(boat);
            if (held != null) held.HasSurface = false;
        }

        private static V3 Of(Vector3 v) => new V3(v.x, v.y, v.z);

        // The game swaps a boat for a copy of its own when a driver gets in or it first crosses a chunk border.
        private void Refind(Sailing boat)
        {
            if (boat.Vehicle && boat.Vehicle.gameObject.activeInHierarchy) return;
            boat.Vehicle = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && v.GetAssetId().ToString() == boat.Asset
                            && _fleet.All(o => o == boat || o.Vehicle != v) && (v.transform.position - boat.Last).magnitude < 30f)
                .OrderBy(v => (v.transform.position - boat.Last).sqrMagnitude).FirstOrDefault();
        }

        private static WaveBoats.Boat HeldBoat(Sailing boat) =>
            boat.Vehicle ? WaveBoats.All.FirstOrDefault(b => b.Vehicle == boat.Vehicle) : null;

        private static float Tilt(Sailing boat) => boat.Vehicle ? Vector3.Angle(boat.Vehicle.transform.up, Vector3.up) : 0f;

        // Every boat of the test gone, and the player back on the deck.
        private IEnumerator ClearFleet()
        {
            _throttle = _rudder = 0f;
            if (_driven) yield return SeaDrivenDone();
            foreach (var boat in _fleet)
            {
                Refind(boat);
                var behaviour = boat.Vehicle ? boat.Vehicle.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
                if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
            }
            _fleet.Clear();
            CleanSpawned();
            yield return OnDeck();
        }

        // Every physics step for so long, or until enough; five lines a second for each boat, and what they add up to.
        private IEnumerator Measure(string id, float seconds, Dictionary<Sailing, Sailed> into, Action each = null, Func<bool> enough = null)
        {
            foreach (var boat in _fleet)
                if (!into.ContainsKey(boat)) into[boat] = new Sailed();
            var put = _fleet.ToDictionary(b => b, b => HeldBoat(b)?.PutBacks ?? 0);
            float sample = 0f;
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime)
            {
                yield return new WaitForFixedUpdate();
                each?.Invoke();
                bool due = t >= sample;
                if (due) sample += 0.2f;
                foreach (var boat in _fleet)
                {
                    Refind(boat);
                    var v = boat.Vehicle;
                    var sailed = into[boat];
                    sailed.Steps++;
                    if (!v)
                    {
                        sailed.Gone++;
                        if (!boat.Lost)
                        {
                            boat.Lost = true;
                            Info($"DATA {id} {boat.Name} LOST at t={t:F1}, last at {boat.Last}, chunk loaded {PartLoaded(boat.Last)}");
                        }
                        continue;
                    }
                    if (boat.Lost || boat.Seen != 0 && boat.Seen != v.GetInstanceID())
                        Info($"DATA {id} {boat.Name} FOUND at t={t:F1} at {v.transform.position}, {(boat.Seen == v.GetInstanceID() ? "the same object" : "another object")}");
                    boat.Lost = false;
                    boat.Seen = v.GetInstanceID();
                    var body = v.GetComponent<Rigidbody>();
                    var com = body.worldCenterOfMass;
                    boat.Last = v.transform.position;
                    var held = HeldBoat(boat);
                    bool main = held != null && held.Handed && held.Main && held.Main.enabled;
                    bool ours = held != null && held.Handed && held.Main && held.Main.CurrentWaterDataProvider == held.Water;
                    if (held == null) sailed.NotHeld++;
                    else if (!held.Handed) sailed.NotHanded++;
                    else if (!main) sailed.MainOff++;
                    else if (!ours) sailed.NotOurs++;
                    else sailed.Good++;
                    if (held != null && held.Handed && !boat.Told)
                    {
                        boat.Told = true;
                        Info($"DATA W {boat.Name} mass={body.mass:F0} com={body.centerOfMass} inertia={body.inertiaTensor} drag={body.drag:F2} "
                             + $"fluidDensity={(held.Main ? held.Main.fluidDensity : 0f):F0}");
                    }
                    double water = WaveField.Height(com.x, com.z, Sea.StepTime), y = com.y - Surface;
                    float tilt = Tilt(boat);
                    // The water's own speed: the same place a step earlier.
                    double wet = (water - WaveField.Height(com.x, com.z, Sea.StepTime - Time.fixedDeltaTime)) / Time.fixedDeltaTime;
                    double vy = body.velocity.y;
                    sailed.Up = Math.Max(sailed.Up, vy);
                    sailed.Rise = Math.Max(sailed.Rise, Math.Abs(vy));
                    sailed.WaterRise = Math.Max(sailed.WaterRise, Math.Abs(wet));
                    sailed.Above = Math.Max(sailed.Above, y - water);
                    sailed.BoatLow = Math.Min(sailed.BoatLow, y);
                    sailed.BoatHigh = Math.Max(sailed.BoatHigh, y);
                    sailed.WaterLow = Math.Min(sailed.WaterLow, water);
                    sailed.WaterHigh = Math.Max(sailed.WaterHigh, water);
                    if (held != null) boat.Heavy = held.Heavy;
                    if (tilt > 100f && !VehicleWake.Occupied(v))
                    {
                        if (boat.OverSince < 0f)
                        {
                            boat.OverSince = Time.time;
                            boat.ByMod = false;
                        }
                        boat.LongestOver = Mathf.Max(boat.LongestOver, Time.time - boat.OverSince);
                        boat.ByMod |= held != null && held.Right.Turning;
                    }
                    else boat.OverSince = -1f;
                    sailed.Lowest = Math.Min(sailed.Lowest, y - water);
                    sailed.Most = Math.Max(sailed.Most, tilt);
                    sailed.Fastest = Mathf.Max(sailed.Fastest, new Vector2(body.velocity.x, body.velocity.z).magnitude);
                    if (tilt > 90f && sailed.FirstOver < 0)
                    {
                        sailed.FirstOver = t;
                        sailed.OverHeight = Sea.Height;
                    }
                    if (tilt > 100f && boat.OverAt < 0f) boat.OverAt = Time.time;
                    if (boat.OverAt >= 0f && boat.RightedAt < 0f)
                    {
                        if (held != null && held.Right.Turning) boat.Turned = true;
                        if (boat.Turned && tilt < 25f) boat.RightedAt = Time.time;
                    }
                    if (!due) continue;
                    sailed.Water.Add(water);
                    sailed.Boat.Add(y);
                    sailed.Tilt.Add(tilt);
                    var right = v.transform.right;
                    float near = _fleet.Where(o => o != boat && o.Vehicle).Select(o => (o.Vehicle.transform.position - v.transform.position).magnitude)
                        .DefaultIfEmpty(-1f).Min();
                    Info($"DATA {id} {boat.Name} t={t:F1} H={Sea.Height:F2} water={water:F2} boat={y:F2} vy={vy:F2} tilt={tilt:F0} "
                         + $"roll={Mathf.Atan2(right.y, v.transform.up.y) * Mathf.Rad2Deg:F0} up={v.transform.up.y:F2} held={(held != null ? "yes" : "no")} "
                         + $"main={(main ? "on" : "off")} ours={(ours ? "yes" : "no")} locked={VehicleWake.Locked(v)} driver={(bool)v.GetDriverPlayerController()} "
                         + $"white={(held != null ? held.White : 0):F2} speed={body.velocity.magnitude:F1} at=({v.transform.position.x:F0}, {v.transform.position.z:F0}) near={near:F0}");
                }
                if (enough != null && t > 1f && enough()) break;
            }
            foreach (var boat in _fleet)
            {
                var s = into[boat];
                s.PutBacks = (HeldBoat(boat)?.PutBacks ?? 0) - put[boat];
                Sum(s);
                Info($"DATA {id} {boat.Name}: follow={s.Follow:F2} corr={s.Corr:F2} tilt95={s.Tilt95:F0} most={s.Most:F0} "
                     + $"good={100 * s.Share:F1}% putBack={s.PutBacks} lowest={s.Lowest:F2} fastest={s.Fastest:F1} "
                     + $"bad steps of {s.Steps}: gone={s.Gone} notHeld={s.NotHeld} notHanded={s.NotHanded} mainOff={s.MainOff} notOurs={s.NotOurs}"
                     + $" k={boat.Heavy:F2} range={s.BoatHigh - s.BoatLow:F2} waterRange={s.WaterHigh - s.WaterLow:F2} "
                     + $"up={s.Up:F2} rise={s.Rise:F2} waterRise={s.WaterRise:F2} above={s.Above:F2}"
                     + (s.FirstOver >= 0 ? $" over90 at t={s.FirstOver:F1} H={s.OverHeight:F2}" : ""));
            }
        }

        private static string Righted(Sailing boat) =>
            boat.OverAt < 0f ? "never over 100°"
            : boat.RightedAt < 0f ? $"over 100°, not turned upright by the mod, tilt now {Tilt(boat):F0}°"
            : $"turned upright {boat.RightedAt - boat.OverAt:F0} s after going over";

        private static double Spread(List<double> v, int from, int count)
        {
            double mean = v.Skip(from).Take(count).Average();
            return Math.Sqrt(v.Skip(from).Take(count).Average(x => (x - mean) * (x - mean)));
        }

        // How far the boat moves for the water's movement, and how alike the two are with the boat up to a second late.
        private static void Sum(Sailed s)
        {
            int n = s.Water.Count;
            if (n < 10) return;
            double water = Spread(s.Water, 0, n);
            s.Follow = water > 0 ? Spread(s.Boat, 0, n) / water : 0;
            s.Corr = -1;
            for (int late = 0; late <= 5; late++)
            {
                int m = n - late;
                double a = s.Boat.Skip(late).Average(), b = s.Water.Take(m).Average();
                double both = Enumerable.Range(0, m).Average(i => (s.Boat[i + late] - a) * (s.Water[i] - b));
                double spread = Spread(s.Boat, late, m) * Spread(s.Water, 0, m);
                if (spread > 0) s.Corr = Math.Max(s.Corr, both / spread);
            }
            var tilts = s.Tilt.OrderBy(x => x).ToList();
            s.Tilt95 = tilts[(int)(0.95 * (tilts.Count - 1))];
        }

        private IEnumerator Board(Sailing boat, string id, Outcome ok)
        {
            Character().SetPlayerPositionAndRotation(boat.Vehicle.transform.position + Vector3.up * 2.5f, boat.Vehicle.transform.rotation, true);
            yield return Wait(0.5f);
            boat.Vehicle.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            yield return Until(() => Presser.IsSeated == true, 8f, ok);
            Check($"{id}: the player sits in the boat", ok.Ok);
            if (!ok.Ok) yield break;
            yield return Wait(3f);
            // The game's own copy is the one with the player in it.
            var at = Character().GetPlayerPosition();
            _driven = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && VehicleWake.Occupied(v)).OrderBy(v => (v.transform.position - at).sqrMagnitude).FirstOrDefault();
            ok.Ok = _driven;
            Check($"{id}: the boat with the player in it", ok.Ok);
            if (!_driven) yield break;
            boat.Vehicle = _driven;
            // Its mass, inertia and drag are logged again, now with the driver in it.
            boat.Told = false;
            if (_pedal != null) yield break;
            _pedal = ModPatches.Group(this, "test throttle " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerBoatMovement), "SimulateInput", typeof(BoatInput)), prefix: new HarmonyMethod(typeof(SelfTest), nameof(Helm))));
            Check($"{id}: the throttle patch applies", _pedal.Active, _pedal.Error);
        }

        private string _viewsId = "R5";

        private IEnumerator Views(string name, Func<(Vector3 Eye, Vector3 Look)> camera, params float[] heights)
        {
            var view = camera();
            yield return Pin(view.Eye, view.Look);
            foreach (float height in heights)
            {
                Tuning.WaveStorm = height;
                var there = new Outcome();
                yield return Until(() => Math.Abs(Sea.Height - height) < 0.03, 15f, there);
                yield return Wait(1f);
                string shot = $"waves-{name}-h{height:0.0}";
                Check($"{_viewsId} the sea is at its height for {shot}", there.Ok && Math.Abs(Sea.Height - height) < 0.03, $"{Sea.Height:F2} m");
                view = camera();
                yield return Pin(view.Eye, view.Look);
                Info($"DATA {_viewsId} {shot}: {Sea.Line()}");
                yield return Shot(shot);
            }
        }

        // A sea tunnel's mouth: an eye 6 m in from it and the way out.
        private static bool SeaTunnel(out Vector3 eye, out Vector3 way, out string none)
        {
            var boxes = Object.FindObjectsOfType<TunnelTrigger>().SelectMany(t => t.GetComponentsInChildren<Collider>())
                .Select(c => c.bounds).Where(b => b.min.y < Surface).ToList();
            none = null;
            foreach (var b in boxes)
            {
                // A part that isn't loaded has a box of no size.
                if (b.size == Vector3.zero) continue;
                bool alongX = b.extents.x > b.extents.z;
                foreach (int end in new[] { -1, 1 })
                {
                    way = alongX ? Vector3.right * end : Vector3.forward * end;
                    var mouth = b.center + way * (alongX ? b.extents.x : b.extents.z);
                    if (SeaDepth.At(mouth.x + way.x * 30f, mouth.z + way.z * 30f) < 1) continue;
                    eye = new Vector3(mouth.x - way.x * 6f, Surface + 2f, mouth.z - way.z * 6f);
                    Info($"DATA tunnel box at {b.center} size {b.size}, eye {eye}");
                    return true;
                }
            }
            eye = way = Vector3.zero;
            none = $"no tunnel by the sea among {boxes.Count} boxes under its level, {boxes.Count(b => b.size == Vector3.zero)} of size 0";
            return false;
        }

        private IEnumerator Tunnel()
        {
            if (!SeaTunnel(out var eye, out var way, out var none))
            {
                Skip("W8 the tunnel's mouth", none);
                yield break;
            }
            yield return Teleport(new Vector3(eye.x, Surface + 8f, eye.z));
            yield return Views("tunnel", () => (eye, eye + way * 40f), 2.5f);
            Unpin();
            yield return OnDeck();
        }

        private IEnumerator Frame(string what)
        {
            var times = new List<float>();
            int draws = WaveView.Draws, jobs = WaveView.Jobs, steps = WaveBoats.Steps;
            double main = WaveView.MainMs, job = WaveView.JobMs, boats = WaveBoats.StepMs;
            yield return FrameTimes(times, 20f);
            int drawn = WaveView.Draws - draws, done = WaveView.Jobs - jobs, stepped = WaveBoats.Steps - steps;
            double perDraw = drawn > 0 ? (WaveView.MainMs - main) / drawn : 0, perJob = done > 0 ? (WaveView.JobMs - job) / done : 0,
                   perStep = stepped > 0 ? (WaveBoats.StepMs - boats) / stepped : 0;
            if (times.Count == 0) yield break;
            Info($"DATA W9 {what}: frame median {times[times.Count / 2]:F2} ms, p95 {times[(int)(0.95 * (times.Count - 1))]:F2} ms; "
                 + $"main {perDraw:F2} ms a camera ({drawn} draws), job {perJob:F2} ms, boats {perStep:F2} ms a step, {WaveBoats.Count} held");
            if (drawn == 0) yield break;
            Check($"W9 {what}: main thread under 1 ms a camera, job under 4, boats under 0.5", perDraw < 1 && perJob < 4 && perStep < 0.5,
                  $"{perDraw:F2}, {perJob:F2}, {perStep:F2} ms");
        }

        private static List<(Transform Tile, BoxCollider Box, float Y, Vector3 Size, Vector3 Centre)> Tiles() =>
            Object.FindObjectsOfType<Water>().Where(w => w.transform.parent && w.transform.parent.name == "WaterBounds")
                .Select(w => (Tile: w.transform, Box: w.GetComponentInChildren<BoxCollider>()))
                .Select(t => (t.Tile, t.Box, t.Tile.position.y, t.Box ? t.Box.size : Vector3.zero, t.Box ? t.Box.center : Vector3.zero)).ToList();

        private static int FloatsOnOurs() => Object.FindObjectsOfType<WaterObject>()
            .Count(f => f.CurrentWaterDataProvider && f.CurrentWaterDataProvider.gameObject.name == "Disasters sea waves");

        private IEnumerator SeaOff(List<(Transform Tile, BoxCollider Box, float Y, Vector3 Size, Vector3 Centre)> tiles)
        {
            Tuning.WaveNow = 3;
            yield return Launch("motorboat", MotorBoat, 0f, 30f, 0f);
            yield return Wait(12f);
            double high = Sea.Height;
            Settings.Active.Value = false;
            yield return Wait((float)high + 5f);
            Check("R9 switched off, the sea goes flat and all is let go", Sea.Height == 0 && WaveBoats.Count == 0 && !WaveView.Hooked,
                  $"from {high:F1} to {Sea.Height:F2} m, {WaveBoats.Count} held");
            Settings.Active.Value = true;
            yield return Wait(8f);
            Info($"DATA W10 on again: {Sea.Line()}");
            Sea.End();
            Sea.End();
            yield return null;
            Check("R9 the tiles are where and as they were",
                  tiles.Count > 0 && tiles.All(t => t.Tile && Mathf.Abs(t.Tile.position.y - t.Y) < 0.001f && Mathf.Abs(t.Y - Surface) < 0.001f
                                                    && (!t.Box || t.Box.size == t.Size && t.Box.center == t.Centre)), $"{tiles.Count} tiles");
            Check("R9 the game's sea is shown", tiles.Count > 0 && tiles.All(t => t.Tile && t.Tile.GetComponentsInChildren<MeshRenderer>().All(r => !r.forceRenderingOff)));
            Check("R9 no float has our water, no handle is left, the hooks are gone",
                  FloatsOnOurs() == 0 && !GameObject.Find("Disasters waves handle") && !WaveView.Hooked,
                  $"{FloatsOnOurs()} floats, hooked {WaveView.Hooked}");
        }
    }
}
