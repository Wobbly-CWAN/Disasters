// Disasters spike, run A (Mode = tornado): can a stripped copy of the game's tornado render, animate and moo, can a storm be
// forced and restored, does fog hold for one split-screen camera, and can a knocked-out player be lifted. Never released.
// The toolkit's runner starts the game, loads a save slot, runs WorldChecks and quits. "DATA" lines carry the measurements.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using Disasters;
using Sky = Disasters.Storm;
using HarmonyLib;
using HawkNetworking;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    [BepInPlugin("cwan.disastersselftest", "DisastersSelfTest", "0.0.1")]
    [BepInDependency("cwan.moddingtoolkit")]
    // Soft, so a mod that failed to load is a FAIL line below instead of a silent skip of the whole test.
    [BepInDependency("cwan.disasters", BepInDependency.DependencyFlags.SoftDependency)]
    public partial class SelfTest : SelfTestPlugin
    {
        private const float FogEnd = 120f;
        private static readonly Color FogColor = new Color(0.45f, 0.36f, 0.24f);

        private ConfigEntry<string> _mode, _only, _skip, _parts;
        private TornadoModel _tornado;
        private bool _loaded;

        // The spot the tornado stands on, and what A4 to A8 look at.
        private bool _haveSpot;
        private Vector3 _spot, _toPlayer;
        private float _height = 30f;
        private ConfigEntry<float> _tall;

        // The clock before A11 changed it.
        private float? _speed0, _time0;

        private readonly GameObject[] _focus = new GameObject[4];
        private ModCameraHook _fogBefore, _fogAfter;
        private PatchGroup _moo;
        private object _logHook;
        private Action _weatherRestore;

        protected override IEnumerator WorldChecks()
        {
            _mode = Config.Bind("SelfTest", "Mode", "tornado", "Which run: tornado (spike run A), live (slice 1b), super (slice 1b, a forced supertornado), wind, engine or census (slice 1c), look (slices 1c-2 and 2), cost (B54), coast (the outermost beaches, boats and the open sea), catch or saves (slice 4a; saves on a copy of a real save), players (players on foot and shelter), driven (cars with a driver), air (planes and helicopters), airfly (the flown ones many times, with what they hit), several (several tornados with two players in them), indoors (shelter in buildings and caves), storm or events (slice 5), night (slice 6), rain (the storm with a tornado), dust (the dust along the ground, with pictures), rooms (the storm kept out of buildings, with pictures), longer (how tornados end), bigger (the bigger tornados), playtest (the playtest candidate's sections, chosen by Only), fivecost (frame times with five), release (longer, then air), releaseshots (pictures for the release), compat (the short run for every game version), claims (airfly, then what is claimed for other mods), claims-short (airfly with its claims, then B56 three times), waves (the storm sea), flood23 (the flood in the game; Only: F1 to F10), flood4 (the flood as an event; Only: G1, G4, G5, G6; G2, G3 and G7 go with G1), joint (waves, then compat), flood5 (floating things and cars in a flood; Only: H), gpsea (the storm sea, the flood and the sea plane on Game Pass), gpshort (the release check on Game Pass), highwater (frame by frame measuring at a flood's high water, five blocks), shore (the moving shoreline and the waves in flooded streets; Only: SH1 to SH7, ST1 to ST6), bridge (the softer change between the game's water and ours; Only: BR1 to BR6), round (the parts named by Parts, in one launch), or all of them in one launch.");
            _skip = Config.Bind("SelfTest", "Skip", "", "Mode = claims: airfly leaves the flights out. Mode = all: comma list of runs or tags (seed, free) to leave out (saves, tornado, live, super, wind, engine, census, look, catch, players, indoors, driven, several, storm, stormwind, events, night, rain, dust, rooms, bigger, cost).");
            _only = Config.Bind("SelfTest", "Only", "", "Comma list of check ids (A0 to A11; waves and joint: R10 to R14, P1 to P4, or next for the storm sea's newest parts alone; compat and joint: K1 to K7); empty = all.");
            _parts = Config.Bind("SelfTest", "Parts", "", "Mode = round: comma list of parts, run in this order: shore, spout, bridge, highwater, shorecost, land, climbout, flood5, often, tcars, fplayer, summon, mess, hang.");
            _tall = Config.Bind("SelfTest", "Height", 30f, "Tornado height in metres.");
            _height = _tall.Value;
            bool loaded = PluginLoaded("cwan.disasters");
            Check("Disasters is loaded", loaded);
            if (!loaded) yield break;
            // Slices 5 and 6 turn these on in their own sections; anywhere else they would change what is measured.
            Sky.Off = true;
            RandomEvents.Off = true;
            // The other sections time their tornados from the press: only B199 warns.
            Tuning.Warning = 0;
            if (_mode.Value == "gpsea")
            {
                yield return GpSea();
                yield break;
            }
            if (_mode.Value == "gpshort")
            {
                yield return GpShort();
                yield break;
            }
            if (_mode.Value == "joint1")
            {
                yield return Joint1();
                yield break;
            }
            if (_mode.Value == "flood4")
            {
                yield return Flood4();
                yield break;
            }
            if (_mode.Value == "round")
            {
                yield return Round();
                yield break;
            }
            if (_mode.Value == "shore")
            {
                yield return ShoreSection();
                yield break;
            }
            if (_mode.Value == "bridge")
            {
                yield return BridgeSection();
                yield break;
            }
            if (_mode.Value == "highwater")
            {
                yield return HighWaterRun();
                yield break;
            }
            if (_mode.Value == "flood5")
            {
                yield return Flood5();
                yield break;
            }
            if (_mode.Value == "flood23")
            {
                yield return Flood23();
                yield break;
            }
            if (_mode.Value == "waves" || _mode.Value == "joint")
            {
                // The storm sea (Weather/); "joint" then runs the short tornado run in the same launch.
                yield return WavesRun();
                if (_mode.Value == "joint" && !NextOnly)
                {
                    AfterWaves();
                    yield return Compat();
                }
                yield break;
            }
            if (_mode.Value == "storm" || _mode.Value == "events" || _mode.Value == "night" || _mode.Value == "rain" || _mode.Value == "dust" || _mode.Value == "rooms" || _mode.Value == "longer" || _mode.Value == "spout")
            {
                yield return _mode.Value == "storm" ? StormSection() : _mode.Value == "events" ? EventsSection()
                    : _mode.Value == "rain" ? RainSection() : _mode.Value == "dust" ? DustSection()
                    : _mode.Value == "spout" ? SpoutSection() : _mode.Value == "rooms" ? RoomsSection() : _mode.Value == "longer" ? LongerSection() : NightSection();
                yield break;
            }
            if (_mode.Value == "release" || _mode.Value == "releaseshots")
            {
                yield return _mode.Value == "release" ? Release() : ReleaseShots();
                yield break;
            }
            if (_mode.Value == "compat")
            {
                yield return Compat();
                yield break;
            }
            if (_mode.Value == "playtest")
            {
                yield return Playtest();
                yield break;
            }
            if (_mode.Value == "biggertv")
            {
                yield return BiggerTv();
                yield break;
            }
            if (_mode.Value == "bigger" || _mode.Value == "fivecost")
            {
                yield return _mode.Value == "bigger" ? Bigger() : FiveCost();
                yield break;
            }
            if (_mode.Value == "live" || _mode.Value == "super")
            {
                yield return Live(_mode.Value == "super");
                yield break;
            }
            if (_mode.Value == "wind")
            {
                yield return Wind();
                yield break;
            }
            if (_mode.Value == "engine")
            {
                yield return EngineRun();
                yield break;
            }
            if (_mode.Value == "look" || _mode.Value == "cost")
            {
                yield return Look(_mode.Value == "cost");
                yield break;
            }
            if (_mode.Value == "census")
            {
                yield return Census();
                yield break;
            }
            if (_mode.Value == "catch")
            {
                yield return Catching();
                yield break;
            }
            if (_mode.Value == "players")
            {
                yield return Players();
                yield break;
            }
            if (_mode.Value == "driven")
            {
                yield return Driven();
                yield break;
            }
            if (_mode.Value == "coast")
            {
                yield return CoastRun();
                yield break;
            }
            if (_mode.Value == "tall")
            {
                yield return Tall();
                yield break;
            }
            if (_mode.Value == "jobs")
            {
                yield return JobsRun();
                yield break;
            }
            if (_mode.Value.StartsWith("jobs2"))
            {
                yield return Jobs2Run();
                yield break;
            }
            if (_mode.Value == "claims")
            {
                yield return ClaimsRun();
                yield break;
            }
            if (_mode.Value == "claims-short")
            {
                yield return ClaimsShort();
                yield break;
            }
            if (_mode.Value == "airfly")
            {
                yield return AirFlyWatched();
                yield break;
            }
            if (_mode.Value == "air")
            {
                yield return Air();
                yield break;
            }
            if (_mode.Value == "indoors")
            {
                yield return IndoorsSection();
                yield break;
            }
            if (_mode.Value == "several")
            {
                yield return Several();
                yield break;
            }
            if (_mode.Value == "saves")
            {
                yield return Saves();
                yield break;
            }
            if (_mode.Value == "all")
            {
                yield return Everything();
                yield break;
            }
            if (_mode.Value != "tornado")
            {
                Check("a known Mode", false, $"'{_mode.Value}' is unknown or not built yet (run A is 'tornado')");
                yield break;
            }
            yield return TornadoRun();
        }

        // Spike run A.
        private IEnumerator TornadoRun()
        {
            yield return Guard("A0 facts", Facts());
            yield return Guard("A1 load", LoadPrefab(), 60f);
            if (_loaded)
            {
                yield return Guard("A2 strip", Strip());
                yield return Guard("A3 size", Size());
                yield return Guard("A4 renders", Renders());
                yield return Guard("A5 animates", Animates());
                yield return Guard("A6 moos", Moos(), 400f);
                yield return Guard("A11 sizes", Sizes(), 120f);
            }
            yield return Guard("A7 storm", Storm(), 90f);
            yield return Guard("A8 fog", Fog(), 180f);
            yield return Guard("A8 cleanup", Cleanup(), 90f);
            yield return Guard("A9 lift", Lift(), 60f);
            if (_loaded) yield return Guard("A10 clean", Clean());
        }

        protected override string SkipSection(string what)
        {
            var only = (_only?.Value ?? "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            if (only.Count == 0) return null;
            var id = what.Split(' ')[0];
            if (only.Contains(id)) return null;
            if ((id == "A1" || id == "A2") && only.Any(o => o == "A3" || o == "A4" || o == "A5" || o == "A6" || o == "A10" || o == "A11")) return null;
            return "Only = " + _only.Value;
        }

        protected override void Restore()
        {
            RestoreFloods();
            RestoreMess();
            RestoreOften();
            RestoreShore();
            RestoreBridge();
            HwStamps(false);
            RestoreFlood5();
            RestoreFlood4();
            RestoreFlood23();
            RestoreWaves();
            RestoreClaims();
            RestoreLive();
            RestoreLook();
            RestoreSky();
            RestorePlayers();
            RestoreJobTimer();
            _fogBefore?.Dispose();
            _fogAfter?.Dispose();
            _moo?.Harmony.UnpatchSelf();
            _moo = null;
            UnhookLog();
            Unpin();
            RestoreClock();
            _tornado?.Destroy();
            _weatherRestore?.Invoke();
        }

        // ------------------------------------------------------------------ A0, A1

        private IEnumerator Facts()
        {
            Info($"DATA A0 version={GameInfo.Version} flavour={GameInfo.Flavour} holiday={WobblyHolidayScriptableObject.GetCurrentHoliday()}");
            var ws = Object.FindObjectOfType<WeatherSystem>();
            Check("A0 a WeatherSystem exists", ws);
            if (ws)
            {
                Info($"DATA A0 weatherSystem='{ws.gameObject.name}' defaultRaining={ws.GetDefaultRainingType()}");
                var all = ModInterop.Items<WeatherData>(ws.GetAllWeatherData());
                for (int i = 0; i < all.Count; i++)
                    Info($"DATA A0 weather={i} name='{all[i].data.name}' storm={all[i].data.bIsStorm}");
                int storms = all.Count(w => w.data.bIsStorm);
                Check("A0 exactly one weather is a storm", storms == 1, $"{storms} of {all.Count}");
            }
            Check("A0 the world is free roam", ModWorld.IsFreeRoam, $"kind={ModWorld.Kind}");
            Info($"DATA A0 modCameras={ModCameras.Available} modPostFx={ModPostFx.Available} gravity={Physics.gravity.y} fixedStep={Time.fixedDeltaTime}");
            var graphics = SaveGameManager.Instance.GetGraphicsData();
            Info($"DATA A0 brightness={graphics.brightness} contrast={graphics.contrast}");
            yield break;
        }

        private IEnumerator LoadPrefab()
        {
            float t0 = Time.realtimeSinceStartup;
            string error = null;
            yield return TornadoModel.Load(e => error = e);
            _loaded = TornadoModel.Prefab;
            float seconds = Time.realtimeSinceStartup - t0;
            Info($"DATA A1 seconds={seconds:F2}");
            Check("A1 the tornado prefab loads within 30 s", _loaded && seconds <= 30f, error ?? $"{seconds:F2} s");
        }

        // ------------------------------------------------------------------ A2, A3

        private static PlayerCharacter Character(int i = 0)
        {
            var pc = LocalPc(i);
            return pc ? pc.GetPlayerCharacter() : null;
        }

        private void PickSpot()
        {
            if (_haveSpot) return;
            var player = Character().GetPlayerPosition();
            var from = player + Vector3.up * 3f;
            bool found = false;
            float longest = -1f;
            Vector3 best = player;
            int heading = -1, bestHeading = -1;
            for (int i = 0; i < 12 && !found; i++)
            {
                var at = player + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * 60f;
                bool ground = Physics.Raycast(at + Vector3.up * 100f, Vector3.down, out var down, 300f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (ground) at.y = down.point.y;
                var to = at + Vector3.up * 15f - from;
                bool blocked = Physics.Raycast(from, to.normalized, out var hit, to.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (ground && Mathf.Abs(at.y - player.y) <= 10f && !blocked) { found = true; best = at; heading = i; break; }
                float clear = blocked ? hit.distance : to.magnitude;
                if (clear > longest) { longest = clear; best = at; bestHeading = i; }
            }
            _spot = best;
            var back = player - _spot;
            back.y = 0f;
            _toPlayer = back.normalized;
            _haveSpot = true;
            Info($"DATA A2 spot={(found ? "clear" : "fallback")} heading={(found ? heading : bestHeading) * 30} pos={_spot} player={player}");
        }

        private Vector3 Eye(float distance) => _spot + _toPlayer * distance + Vector3.up * 6f;
        private Vector3 LookPoint => _spot + Vector3.up * (_height * 0.5f);

        private readonly List<string> _exceptions = new List<string>();
        private int _allExceptions, _shaderErrors;
        private string _shaderError;

        private void HookLog(string report)
        {
            _exceptions.Clear();
            _allExceptions = 0;
            _shaderErrors = 0;
            _shaderError = null;
            var names = new List<string> { "DisastersSelfTest", "Disasters", "TornadoModel" };
            // The type names in the strip report ("removed=[AxB,...]").
            if (report != null)
                names.AddRange(report.Split('[', ']', ',', ' ').Where(s => s.LastIndexOf('x') > 0 && char.IsDigit(s[s.Length - 1]))
                    .Select(s => s.Substring(0, s.LastIndexOf('x'))));
            _logHook = Edition.HookUnityLog((msg, stack, type) =>
            {
                // A material asked for a property as the wrong type: Unity logs it every frame it happens.
                if (msg.Contains("doesn't have a") && msg.Contains("property"))
                {
                    if (_shaderErrors++ == 0) _shaderError = msg;
                }
                if (type != LogType.Exception) return;
                _allExceptions++;
                if (names.Any(n => (msg + "\n" + stack).Contains(n))) _exceptions.Add(msg);
            });
        }

        private void CheckShaders(string id) =>
            Check(id + " no shader errors", _shaderErrors == 0, _shaderErrors == 0 ? "" : $"{_shaderErrors} lines, first: {_shaderError}");

        private void UnhookLog()
        {
            if (_logHook != null) Edition.UnhookUnityLog(_logHook);
            _logHook = null;
        }

        private IEnumerator CreateAndCount(string id)
        {
            HookLog(null);
            _tornado = TornadoModel.Create(_spot, _tall.Value);
            string report = _tornado.Report;
            UnhookLog();
            var early = _exceptions.ToList();
            int earlyAll = _allExceptions;
            HookLog(report);
            yield return Frames(2);
            UnhookLog();
            var found = early.Concat(_exceptions).ToList();

            int colliders = _tornado.Root.GetComponentsInChildren<Collider>(true).Length;
            int bodies = _tornado.Root.GetComponentsInChildren<Rigidbody>(true).Length;
            int network = _tornado.Root.GetComponentsInChildren<HawkNetworkBehaviour>(true).Length;
            int prefabColliders = TornadoModel.Prefab.GetComponentsInChildren<Collider>(true).Length;
            Info($"DATA {id} {report}");
            Info($"DATA {id} colliders={colliders} rigidbodies={bodies} network={network} prefabColliders={prefabColliders} exceptions={found.Count} allExceptions={earlyAll + _allExceptions}");
            Check($"{id} the copy has no colliders, rigidbodies or network behaviours", colliders == 0 && bodies == 0 && network == 0, $"{colliders}/{bodies}/{network}");
            Check($"{id} the prefab keeps its colliders", prefabColliders > 0, $"{prefabColliders}");
            Check($"{id} no exception from the copy", found.Count == 0, found.FirstOrDefault() ?? "");
        }

        private IEnumerator Strip()
        {
            PickSpot();
            yield return CreateAndCount("A2");
        }

        private static Bounds? Union(IEnumerable<Renderer> renderers)
        {
            Bounds? all = null;
            foreach (var r in renderers)
            {
                if (ModInterop.As<MeshRenderer>(r) == null && ModInterop.As<SkinnedMeshRenderer>(r) == null) continue;
                if (all == null) { all = r.bounds; continue; }
                var b = all.Value;
                b.Encapsulate(r.bounds);
                all = b;
            }
            return all;
        }

        private IEnumerator Size()
        {
            if (_tornado?.Root == null) { Check("A3 there is a copy to measure", false); yield break; }
            foreach (var r in _tornado.Root.GetComponentsInChildren<Renderer>(true))
                Info($"DATA A3 renderer='{r.name}' type={r.GetType().Name} size={r.bounds.size} baseAboveSpot={r.bounds.min.y - _spot.y:F2} active={r.gameObject.activeInHierarchy}");
            var funnel = _tornado.Root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Tornado" && t != _tornado.Root.transform);
            var bounds = funnel ? Union(funnel.GetComponentsInChildren<Renderer>(true)) : null;
            if (bounds == null) { Check("A3 the 'Tornado' child has mesh renderers", false, funnel ? "none" : "no child of that name"); yield break; }
            var size = bounds.Value.size;
            _height = size.y;
            float baseY = bounds.Value.min.y - _spot.y;
            float tall = _tall.Value;
            Info($"DATA A3 width={Mathf.Max(size.x, size.z):F2} height={size.y:F2} baseAboveSpot={baseY:F2}");
            Check("A3 the funnel is within 3% of the set height", Mathf.Abs(size.y - tall) <= 0.03f * tall, $"{size.y:F2} m, set {tall:F0} m");
            Check("A3 the base is 0 to 5% of the height below the spot", baseY >= -0.05f * size.y && baseY <= 0f, $"base {baseY:F2} m above the spot, height {size.y:F2} m");
            var rings = _tornado.Root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Storm Water Rings");
            if (!rings)
            {
                Info("DATA A3 stormWaterRings=missing");
                Skip("A3 'Storm Water Rings' is hidden", "the copy has no child of that name");
            }
            else Check("A3 'Storm Water Rings' is hidden", !rings.gameObject.activeInHierarchy);
        }

        // ------------------------------------------------------------------ A4

        private static string ShotDir => Path.Combine(Paths.GameRootPath, "DisastersSelfTest-shots");

        private static Color32[] EyeShot(string name, Vector3 eye, Vector3 look, float fov = 0f)
        {
            var source = ModCameras.All.First(c => c.LocalPlayerId == 0).Camera;
            var go = new GameObject("DisastersSelfTest eye");
            var cam = go.AddComponent<Camera>();
            var rt = new RenderTexture(1280, 720, 24);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var active = RenderTexture.active;
            try
            {
                cam.CopyFrom(source);
                if (fov > 0f) cam.fieldOfView = fov;
                cam.enabled = false;
                cam.rect = new Rect(0f, 0f, 1f, 1f);
                cam.targetTexture = rt;
                cam.ResetAspect();
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                Directory.CreateDirectory(ShotDir);
                byte[] png = ImageConversion.EncodeToPNG(tex);
                var file = Path.Combine(ShotDir, name + ".png");
                File.WriteAllBytes(file, png);
                Info("screenshot " + file);
                Color32[] pixels = tex.GetPixels32();
                return pixels;
            }
            finally
            {
                RenderTexture.active = active;
                cam.targetTexture = null;
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }
        }

        private IEnumerator Renders()
        {
            if (_tornado?.Root == null) { Check("A4 there is a copy to render", false); yield break; }
            var renderers = _tornado.Root.GetComponentsInChildren<Renderer>(true);
            var was = renderers.Select(r => r.enabled).ToArray();
            var with = EyeShot("eye-55-a", Eye(55f), LookPoint);
            Color32[] without;
            try
            {
                foreach (var r in renderers) r.enabled = false;
                without = EyeShot("eye-55-hidden", Eye(55f), LookPoint);
            }
            finally
            {
                for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = was[i];
            }
            bool black = with.Concat(without).All(p => p.r < 8 && p.g < 8 && p.b < 8);
            if (black) Skip("A4 the copy changes the picture", "harness fault: both pictures are black; the screenshot decides");
            else
            {
                int changed = 0;
                for (int i = 0; i < with.Length; i++)
                    if (Math.Abs(with[i].r - without[i].r) > 12 || Math.Abs(with[i].g - without[i].g) > 12 || Math.Abs(with[i].b - without[i].b) > 12) changed++;
                float percent = 100f * changed / with.Length;
                Info($"DATA A4 changedPercent={percent:F2}");
                Check("A4 the copy changes at least 1% of the pixels", percent >= 1f, $"{percent:F2}%");
            }
            for (int i = 1; i <= 3; i++)
            {
                yield return Wait(1f);
                EyeShot($"eye-55-t{i}", Eye(55f), LookPoint);
            }
            yield return Pin(Eye(55f), LookPoint);
            yield return Wait(1f);
            yield return Shot("tornado-55");
        }

        // Player pictures: the camera is pinned with a bare CameraFocusLookAt, as GraphicsOverhaul's test does it.
        private Vector3 _pinEye, _pinLook;

        // A picture from where the camera was last pinned, pinned again right before: it has gone back to the player in some.
        private IEnumerator PinnedShot(string name)
        {
            float began = Time.realtimeSinceStartup;
            yield return Pin(_pinEye, _pinLook);
            float pinned = Time.realtimeSinceStartup;
            float off = 0f;
            foreach (var c in ModCameras.All) off = Mathf.Max(off, (c.Camera.transform.position - _pinEye).magnitude);
            Check($"{name}: the camera is where it was put", off <= 0.5f, $"{off:F2} m off");
            yield return Shot(name);
            // What a picture costs, once for each place the camera is put.
            if (_shotTimed.Add(_pinEye))
                Info($"DATA shot ms pin={(pinned - began) * 1000f:F0} shot={(Time.realtimeSinceStartup - pinned) * 1000f:F0} eye={_pinEye}");
        }

        private readonly System.Collections.Generic.HashSet<Vector3> _shotTimed = new System.Collections.Generic.HashSet<Vector3>();

        private IEnumerator Pin(Vector3 eye, Vector3 look)
        {
            _pinEye = eye;
            _pinLook = look;
            var pcs = LocalPcs();
            for (int i = 0; i < pcs.Count && i < _focus.Length; i++)
            {
                if (!_focus[i])
                {
                    _focus[i] = new GameObject("DisastersSelfTest camera focus " + i);
                    _focus[i].AddComponent<CameraFocusLookAt>();
                }
                _focus[i].transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
                pcs[i].SetOwnerCameraFocus(_focus[i].GetComponent<CameraFocusLookAt>());
                pcs[i].SetAllUIVisible(false);
            }
            yield return Frames(3);
            foreach (var c in ModCameras.All)
                Info($"DATA pin camera={c.LocalPlayerId} offEye={(c.Camera.transform.position - eye).magnitude:F2} ambient={c.InAmbientTrigger}");
        }

        private void Unpin()
        {
            var pcs = LocalPcs();
            for (int i = 0; i < _focus.Length; i++)
            {
                if (!_focus[i]) continue;
                if (i < pcs.Count && pcs[i]) { pcs[i].SetOwnerCameraFocusPlayer(); pcs[i].SetAllUIVisible(true); }
                Object.Destroy(_focus[i]);
                _focus[i] = null;
            }
        }

        // ------------------------------------------------------------------ A11

        private void FreezeClock()
        {
            var cycle = DayNightCycle.InstanceExists ? DayNightCycle.Instance : null;
            if (!cycle || _speed0 != null) return;
            _speed0 = cycle.GetSpeed();
            _time0 = ModTime.TimeOfDay;
            cycle.SetSpeed(0f);
        }

        private void RestoreClock()
        {
            var cycle = DayNightCycle.InstanceExists ? DayNightCycle.Instance : null;
            if (cycle && _speed0 != null)
            {
                cycle.SetTimeOfDay(_time0.Value);
                cycle.SetSpeed(_speed0.Value);
            }
            _speed0 = null;
            _time0 = null;
        }

        private IEnumerator SetTimeAndWait(float t)
        {
            if (!ModTime.HasCycle) { Info("DATA A11 time=unchanged (no day-night cycle)"); yield break; }
            FreezeClock();
            DayNightCycle.Instance.SetTimeOfDay(t);
            yield return WaitFor(() => Mathf.Abs(Mathf.DeltaAngle(ModTime.TimeOfDay, t)) < 2f, 10f);
            Info($"time set to {t}: reads {ModTime.TimeOfDay:0.0}, day {ModTime.IsDay}");
            yield return Wait(1.2f);   // the game's ambient and light follow on a 0.5 s tick
        }

        // Scale from a person: just behind and beside the player, looking up at the tornado.
        private void PlayerView(out Vector3 eye, out Vector3 look, out Vector3 feet)
        {
            var character = Character();
            feet = character.GetCenterFeetPosition();
            var right = Vector3.Cross(Vector3.up, -_toPlayer);
            eye = feet + _toPlayer * 6f + Vector3.up * 2f + right * 1.5f;
            var from = feet + Vector3.up * 1.5f;
            var to = eye - from;
            var own = character.transform;
            float nearest = to.magnitude;
            Vector3? blocked = null;
            foreach (var hit in Physics.RaycastAll(from, to.normalized, to.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(own) || hit.distance >= nearest) continue;
                nearest = hit.distance;
                blocked = hit.point;
            }
            if (blocked != null) eye = blocked.Value - to.normalized * 0.4f;
            Info($"DATA A11 playerEyeBlocked={blocked != null}");
            look = eye + Quaternion.LookRotation(-_toPlayer) * Quaternion.Euler(-20f, 0f, 0f) * Vector3.forward * 50f;
        }

        // Scale from houses: a raised eye 80 to 110 m out with a clear line to the funnel.
        private bool FarView(out Vector3 eye)
        {
            eye = Vector3.zero;
            int most = -1;
            foreach (float distance in new[] { 110f, 100f, 90f, 80f })
                for (int i = 0; i < 24; i++)
                {
                    var at = _spot + Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * distance;
                    if (!Physics.Raycast(at + Vector3.up * 100f, Vector3.down, out var down, 300f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    var candidate = down.point + Vector3.up * 20f;
                    int clear = 0;
                    foreach (float up in new[] { 5f, 15f, 35f })
                        if (!Physics.Linecast(candidate, _spot + Vector3.up * up, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) clear++;
                    if (clear == 3 && Mathf.Abs(down.point.y - _spot.y) <= 15f &&
                        !Physics.CheckSphere(candidate, 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        eye = candidate;
                        Info($"DATA A11 far=clear distance={distance:F0} heading={i * 15} pos={eye}");
                        return true;
                    }
                    if (clear > most) { most = clear; eye = candidate; }
                }
            Info($"DATA A11 far=fallback clearLines={most} pos={eye}");
            return false;
        }

        private void SizeShots(string name, float height, Vector3 farEye)
        {
            PlayerView(out var eye, out var look, out var feet);
            EyeShot(name + "-player", eye, look, 80f);
            EyeShot(name + "-far", farEye, _spot + Vector3.up * 35f, 60f);
            Info($"DATA A11 shot={name} height={height:F0} playerEye={eye} playerFeet={feet} farEye={farEye} farDistance={(farEye - _spot).magnitude:F1}");
        }

        private IEnumerator Sizes()
        {
            if (!_haveSpot || TornadoModel.Prefab == null) { Check("A11 there is a spot and a prefab", false); yield break; }
            var names = new List<string>();
            bool far;
            _tornado?.Destroy();
            try
            {
                yield return SetTimeAndWait(90f);
                far = FarView(out var farEye);
                foreach (float height in new[] { 30f, 45f, 65f })
                {
                    _tornado = TornadoModel.Create(_spot, height);
                    yield return Wait(1f);
                    SizeShots($"size-{height:F0}", height, farEye);
                    names.Add($"size-{height:F0}");
                    _tornado.Destroy();
                }
                yield return SetTimeAndWait(250f);
                _tornado = TornadoModel.Create(_spot, 45f);
                yield return Wait(1f);
                SizeShots("size-45-night", 45f, farEye);
                names.Add("size-45-night");
                _tornado.Destroy();
            }
            finally
            {
                RestoreClock();
                _tornado?.Destroy();
                _tornado = TornadoModel.Create(_spot, _tall.Value);   // A7 and A10 use it
            }
            int files = names.SelectMany(n => new[] { n + "-player.png", n + "-far.png" }).Count(f => File.Exists(Path.Combine(ShotDir, f)));
            Check("A11 the far eye has clear lines and all 8 size pictures exist", far && files == 8, $"far={(far ? "clear" : "fallback")}, {files} of 8 files");
        }

        // ------------------------------------------------------------------ A5, A6

        private Animator Animator() =>
            _tornado?.Root == null ? null : _tornado.Root.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController);

        private IEnumerator Animates()
        {
            var animator = Animator();
            if (!animator) { Check("A5 the copy has an animator with a controller", false); yield break; }
            var controller = animator.runtimeAnimatorController;
            Info($"DATA A5 controller='{controller.name}' culling={animator.cullingMode}");
            foreach (var clip in controller.animationClips)
            {
                Info($"DATA A5 clip='{clip.name}' length={clip.length:F2}");
                foreach (var e in clip.events)
                    Info($"DATA A5 event clip='{clip.name}' function={e.functionName} string='{e.stringParameter}' time={e.time:F2}");
            }
            var children = _tornado.Root.GetComponentsInChildren<Transform>(true).Where(t => t != _tornado.Root.transform).ToArray();
            var positions = children.Select(t => t.localPosition).ToArray();
            var rotations = children.Select(t => t.localRotation).ToArray();
            float time0 = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            yield return Wait(2f);
            float time1 = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            int moved = 0;
            for (int i = 0; i < children.Length; i++)
                if ((children[i].localPosition - positions[i]).magnitude > 0.001f || Quaternion.Angle(children[i].localRotation, rotations[i]) > 0.5f) moved++;
            Info($"DATA A5 normalizedTime0={time0:F3} normalizedTime2={time1:F3} moved={moved} children={children.Length}");
            Check("A5 the animation runs and moves the copy", time1 > time0 && moved > 0, $"time {time0:F3} to {time1:F3}, {moved} of {children.Length} children moved");
        }

        private static Transform _mooRoot;
        private static int _moos;
        private static bool _mooEnabled;

        private static void AfterPlaySound(AnimationSound __instance, string soundName)
        {
            if (!_mooRoot || !__instance || !__instance.transform.IsChildOf(_mooRoot)) return;
            _moos++;
            _mooEnabled |= __instance.enabled;
            var listener = ModCameras.All.Count > 0 ? ModCameras.All[0].Camera : null;
            float distance = listener ? (listener.transform.position - __instance.transform.position).magnitude : -1f;
            Info($"DATA A6 sound='{soundName}' time={Time.realtimeSinceStartup:F1} enabled={__instance.enabled} distance={distance:F1}");
        }

        private IEnumerator Moos()
        {
            var animator = Animator();
            if (!animator) { Check("A6 the copy has an animator with a controller", false); yield break; }
            _mooRoot = _tornado.Root.transform;
            _moos = 0;
            _mooEnabled = false;
            _moo = ModPatches.Group(this, "spike moo " + (++_groups), g => g.Patch(g.Method(typeof(AnimationSound), "PlaySound", typeof(string)),
                postfix: new HarmonyMethod(typeof(SelfTest), nameof(AfterPlaySound))));
            if (!_moo.Active) { Check("A6 the PlaySound patch applies", false, _moo.Error); yield break; }
            float longest = animator.runtimeAnimatorController.animationClips.Max(c => c.length);
            float limit = Mathf.Max(60f, 2f * longest);
            var sounds = _tornado.Root.GetComponentsInChildren<MonoBehaviour>(true).Count(c => ModInterop.As<AnimationSound>(c) != null);
            Info($"DATA A6 animationSounds={sounds} waitLimit={limit:F0} start={Time.realtimeSinceStartup:F1}");
            var waited = new Outcome();
            yield return Until(() => _moos > 0, limit, waited);
            if (waited.Ok) yield return Wait(5f);
            _moo.Harmony.UnpatchSelf();
            _moo = null;
            Info($"DATA A6 calls={_moos} firstAfter={waited.Seconds:F1}");
            Check("A6 the copy asks for its sound (not proof it is audible)", _moos > 0 && _mooEnabled, $"{_moos} calls, first after {waited.Seconds:F1} s");
        }

        // ------------------------------------------------------------------ A7

        private IEnumerator Storm()
        {
            var ws = Object.FindObjectOfType<WeatherSystem>();
            var set = ModInterop.Method(typeof(WeatherSystem), "ServerSetWeatherByIndex", typeof(int), typeof(bool), typeof(float?));
            if (!ws || set == null) { Check("A7 the weather can be set", false, ws ? "no such method" : "no WeatherSystem"); yield break; }
            var all = ModInterop.Items<WeatherData>(ws.GetAllWeatherData());
            var storms = Enumerable.Range(0, all.Count).Where(i => all[i].data.bIsStorm).ToList();
            var others = Enumerable.Range(0, all.Count).Where(i => !all[i].data.bIsStorm).ToList();
            if (storms.Count == 0 || others.Count == 0) { Check("A7 there is a storm and another weather", false, $"{storms.Count}/{others.Count}"); yield break; }
            int storm = storms[0];
            var current = ws.GetCurrentWeatherData();
            int previous = Enumerable.Range(0, all.Count).Where(i => all[i].data == current.data).DefaultIfEmpty(others[0]).First();
            if (all[previous].data.bIsStorm)
            {
                previous = others[0];
                ModInterop.Call(set, ws, previous, true, null);
                yield return Frames(2);
            }
            Info($"DATA A7 previous={previous} storm={storm} fogEndBefore={RenderSettings.fogEndDistance:F0} rainBefore={ws.GetRainState()}");

            _weatherRestore = () => { _weatherRestore = null; if (ws) ModInterop.Call(set, ws, previous, true, null); };
            try
            {
                float t0 = Time.realtimeSinceStartup;
                ModInterop.Call(set, ws, storm, false, 600f);
                yield return Frames(2);
                Check("A7 IsStorm() within 2 frames", ws.IsStorm());
                bool early = ws.HasMovedToWeather();
                Check("A7 HasMovedToWeather() is false right after the call", !early);
                var waited = new Outcome();
                yield return Until(() => ws.HasMovedToWeather(), 20f, waited);
                float seconds = Time.realtimeSinceStartup - t0;
                Info($"DATA A7 movedAfter={seconds:F1} fogEndAfter={RenderSettings.fogEndDistance:F0} rainAfter={ws.GetRainState()} defaultRaining={ws.GetDefaultRainingType()}");
                Check("A7 the storm moves in within 20 s, not before 8 s", waited.Ok && seconds >= 8f && seconds <= 20.5f, $"moved={waited.Ok}, {seconds:F1} s");
                yield return Shot("storm");
                bool pinned = _focus[0];
                Unpin();
                yield return Wait(3f);
                LogParticles();
                yield return Shot("storm-player");
                if (pinned) yield return Pin(Eye(55f), LookPoint);
            }
            finally
            {
                _weatherRestore?.Invoke();
            }
            yield return Frames(2);
            Check("A7 the previous weather is back", ws.GetCurrentWeatherData().data == all[previous].data, $"index {previous}");
            yield return Wait(3f);
        }

        // What rains or snows around the player (data only).
        private void LogParticles()
        {
            var camera = CameraOf(0);
            if (camera == null) return;
            var at = camera.Camera.transform.position;
            var near = Object.FindObjectsOfType<ParticleSystem>().Where(p => p.isPlaying && (p.transform.position - at).magnitude <= 40f).ToList();
            Info($"DATA A7 playingParticleSystems={near.Count}");
            foreach (var p in near.Take(15)) Info($"DATA A7 particles='{p.name}' count={p.particleCount}");
        }

        // ------------------------------------------------------------------ A8

        private int _fogTarget = -1;
        private bool _fogSaved, _fogRecord;
        private float _fogSavedEnd;
        private readonly Dictionary<int, int> _fogFrames = new Dictionary<int, int>(), _fogOurs = new Dictionary<int, int>();

        private static ModCamera CameraOf(int id) => ModCameras.All.FirstOrDefault(c => c.LocalPlayerId == id);

        private bool TargetOutdoors()
        {
            var target = CameraOf(_fogTarget);
            return target != null && !target.InAmbientTrigger;
        }

        private void FogBefore(ModCamera cam)
        {
            if (cam.LocalPlayerId != _fogTarget || cam.InAmbientTrigger) return;
            _fogSavedEnd = RenderSettings.fogEndDistance;
            _fogSaved = true;
            RenderSettings.fogEndDistance = FogEnd;
            RenderSettings.fogColor = FogColor;
        }

        private void FogAfter(ModCamera cam)
        {
            if (_fogRecord && TargetOutdoors())
            {
                int id = cam.LocalPlayerId;
                var c = RenderSettings.fogColor;
                bool ours = Mathf.Abs(RenderSettings.fogEndDistance - FogEnd) < 0.01f &&
                            Mathf.Abs(c.r - FogColor.r) < 0.005f && Mathf.Abs(c.g - FogColor.g) < 0.005f && Mathf.Abs(c.b - FogColor.b) < 0.005f;
                _fogFrames[id] = Count(_fogFrames, id) + 1;
                if (ours) _fogOurs[id] = Count(_fogOurs, id) + 1;
            }
            if (!_fogSaved) return;
            RenderSettings.fogEndDistance = _fogSavedEnd;   // the game restores only the colour
            _fogSaved = false;
        }

        private static int Count(Dictionary<int, int> d, int id) => d.TryGetValue(id, out var n) ? n : 0;

        private IEnumerator Screen32(List<Color32[]> into)
        {
            yield return new WaitForEndOfFrame();
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            Color32[] pixels = tex.GetPixels32();
            Object.Destroy(tex);
            into.Add(pixels);
        }

        // Mean absolute difference per channel over one camera's viewport; returns the mean of the three.
        private static float Difference(Color32[] a, Color32[] b, int id)
        {
            var rect = CameraOf(id).Camera.pixelRect;
            int width = Screen.width;
            int x0 = Mathf.Max(0, (int)rect.xMin), x1 = Mathf.Min(width, (int)rect.xMax);
            int y0 = Mathf.Max(0, (int)rect.yMin), y1 = Mathf.Min(Screen.height, (int)rect.yMax);
            double sum = 0;
            long n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = y * width + x;
                    sum += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
                    n++;
                }
            return n == 0 ? -1f : (float)(sum / (3 * n));
        }

        // Pictures off, on and off again (pictures[0..2]); frames are counted while the hook is on.
        private IEnumerator OffOnOff(int target, string name, List<Color32[]> pictures)
        {
            _fogTarget = -1;
            yield return Wait(3f);
            yield return Shot(name + "-off1");
            yield return Screen32(pictures);
            _fogFrames.Clear();
            _fogOurs.Clear();
            _fogTarget = target;
            _fogRecord = true;
            yield return Wait(3f);
            _fogRecord = false;
            yield return Shot(name + "-on");
            yield return Screen32(pictures);
            _fogTarget = -1;
            yield return Wait(3f);
            yield return Shot(name + "-off2");
            yield return Screen32(pictures);
        }

        // Noise is off against off, signal is on against either off. The target must react; another camera must not.
        private void CheckPixels(string run, List<Color32[]> p, int id, bool targeted, bool valuesOk)
        {
            float noise = Difference(p[0], p[2], id);
            float signal = (Difference(p[0], p[1], id) + Difference(p[2], p[1], id)) / 2f;
            Info($"DATA A8 run={run} camera={id} targeted={targeted} viewport={CameraOf(id).Camera.pixelRect} N={noise:F2} S={signal:F2}");
            string what = targeted ? $"A8 {run}: camera {id}'s picture changes with the fog" : $"A8 {run}: camera {id}'s picture stays as it was";
            if (noise < 0f || noise > 4f) { Skip(what, $"scene too busy, N={noise:F2}"); return; }
            bool ok = targeted ? signal >= noise + 8f : signal <= noise + 2f;
            Check(what, ok, $"N {noise:F2}, S {signal:F2}" +
                (!ok && targeted && valuesOk ? "; values pass and pixels fail: the fog pass reads its values before the hook" : ""));
        }

        private IEnumerator SplitRun(string run, int target)
        {
            int other = 1 - target;
            var pictures = new List<Color32[]>();
            yield return OffOnOff(target, "fog-" + run, pictures);
            int ft = Count(_fogFrames, target), fo = Count(_fogFrames, other), ot = Count(_fogOurs, target), oo = Count(_fogOurs, other);
            Info($"DATA A8 {run} target={target} framesTarget={ft} oursTarget={ot} framesOther={fo} oursOther={oo}");
            bool valuesOk = false;
            if (ft < 60 || fo < 60) Skip($"A8 {run}: values", $"only {ft}/{fo} outdoor frames");
            else
            {
                valuesOk = ot == ft && oo == 0;
                Check($"A8 {run}: camera {target} has our values every frame, camera {other} never", valuesOk, $"camera {target} {ot}/{ft}, camera {other} {oo}/{fo}");
            }
            CheckPixels(run, pictures, target, true, valuesOk);
            CheckPixels(run, pictures, other, false, valuesOk);
        }

        private IEnumerator Fog()
        {
            if (ModCameras.All.Count == 0 || CameraOf(0) == null) { Check("A8 there is a camera", false); yield break; }
            PickSpot();
            _tornado?.SetVisible(false);   // its animation is noise in the pixel checks
            yield return Pin(Eye(55f), LookPoint);
            yield return Wait(2f);   // the game decides what is indoors about twice a second
            if (CameraOf(0).InAmbientTrigger) { Skip("A8 fog per camera", "the camera is in an ambient area"); yield break; }
            _fogBefore = ModCameras.OnBeforeRender(this, "spike fog", FogBefore, 20);
            _fogAfter = ModCameras.OnAfterRender(this, "spike fog", FogAfter, 20);
            Check("A8 the camera hooks are on", _fogBefore.Active && _fogAfter.Active, _fogBefore.Error ?? _fogAfter.Error ?? "");

            var one = new List<Color32[]>();
            yield return OffOnOff(0, "fog-single", one);
            int frames = Count(_fogFrames, 0), ours = Count(_fogOurs, 0);
            Info($"DATA A8 single frames={frames} ours={ours}");
            if (frames < 60) Skip("A8 single: values hold", $"only {frames} outdoor frames");
            else Check("A8 single: every frame ends with our fog values", ours == frames, $"{ours} of {frames}");
            CheckPixels("single", one, 0, true, frames >= 60 && ours == frames);

            Unpin();
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            if (join.Ok) yield return WaitFor(() => ModCameras.All.Count == 2, 10f);
            if (!join.Ok || ModCameras.All.Count != 2)
            {
                Skip("A8 split-screen", join.Detail ?? $"join failed, {ModCameras.All.Count} cameras");
                yield break;
            }
            yield return Pin(Eye(55f), LookPoint);
            yield return Wait(2f);
            yield return SplitRun("split-a", 1);
            yield return SplitRun("split-b", 0);
        }

        private IEnumerator Cleanup()
        {
            _fogTarget = -1;
            _fogBefore?.Dispose();
            _fogAfter?.Dispose();
            _tornado?.SetVisible(true);
            Unpin();
            yield return DropJoinedPlayers();
        }

        // ------------------------------------------------------------------ A9

        private IEnumerator Lift()
        {
            var character = Character();
            if (!character) { Check("A9 player 1 has a character", false); yield break; }
            var seated = ModCameras.All.Count > 0 ? CameraOf(0)?.Player?.IsSeated : null;
            if (seated == true) { Skip("A9 lift", "the player is seated"); yield break; }
            var body = character.GetPlayerBody();
            var head = body.GetHead();
            if (Physics.Raycast(head.transform.position + Vector3.up * 0.6f, Vector3.up, out var roof, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                Skip("A9 lift", $"not outdoors: '{roof.collider.name}' {roof.distance:F1} m above");
                yield break;
            }
            var parts = ModInterop.Items<RagdollPart>(body.GetRagdollParts()).ToList();
            var hip = parts.FirstOrDefault(p => p.name.IndexOf("hip", StringComparison.OrdinalIgnoreCase) >= 0 || p.name.IndexOf("pelvis", StringComparison.OrdinalIgnoreCase) >= 0);
            var hipBody = hip ? hip.GetRigidbody() : body.GetRigidbody();
            Info($"DATA A9 parts={parts.Count} hip='{hipBody.name}' head='{head.name}' " +
                 "names=" + string.Join(",", parts.Select(p => p.name + (p.bParent ? "(parent)" : ""))));
            var start = character.GetCenterFeetPosition();
            var rotation = character.GetPlayerRotation();
            var forward = character.GetPlayerForward();
            forward.y = 0f;
            var centre = start + forward.normalized * 8f;
            var rest = parts.Select(p => p.transform.localPosition).ToArray();

            Check("A9 exactly one part is the parent", parts.Count(p => p.bParent) == 1, $"{parts.Count(p => p.bParent)} of {parts.Count}");
            var headBody = head.GetRigidbody();
            float headHip0 = (headBody.position - hipBody.position).magnitude;

            var rc = character.GetRagdollController();
            try
            {
                var knocked = new Outcome();
                rc.Knockout();
                yield return Until(() => rc.IsKnockedout(), 0.5f, knocked);
                if (!knocked.Ok)
                {
                    yield return Wait(1f);
                    rc.Knockout();
                    yield return Until(() => rc.IsKnockedout(), 0.5f, knocked);
                }
                Check("A9 the player is knocked out", knocked.Ok);
                if (!knocked.Ok) yield break;

                float hip0 = hipBody.position.y, rose = 0f, farthest = 0f, headHip = 0f, bodyHeadHipChange = 0f;
                int samples = 0, snaps = 0, parentFar = 0;
                float t0 = Time.time, next = 0f;
                while (Time.time - t0 < 3f && hipBody.position.y - hip0 < 25f)
                {
                    var inward = centre - hipBody.position;
                    inward.y = 0f;
                    inward.Normalize();
                    var accel = -Physics.gravity + Vector3.up * 6f + Vector3.Cross(Vector3.up, inward) * 8f + inward * 6f;
                    foreach (var p in parts) p.GetRigidbody().AddForce(accel, ForceMode.Acceleration);
                    yield return new WaitForFixedUpdate();
                    for (int i = 0; i < parts.Count; i++)
                    {
                        float d = (parts[i].transform.localPosition - rest[i]).magnitude;
                        // The game snaps back every part but the parent, which carries the body and moves freely.
                        if (parts[i].bParent) { if (d >= 0.3f) parentFar++; continue; }
                        samples++;
                        farthest = Mathf.Max(farthest, d);
                        if (d >= 0.3f) snaps++;
                    }
                    rose = Mathf.Max(rose, hipBody.position.y - hip0);
                    float apart = (head.transform.position - hipBody.transform.position).magnitude;
                    headHip = Mathf.Max(headHip, apart);
                    bodyHeadHipChange = Mathf.Max(bodyHeadHipChange, Mathf.Abs((headBody.position - hipBody.position).magnitude - headHip0));
                    if (Time.time - t0 >= next)
                    {
                        next += 0.25f;
                        Info($"DATA A9 t={Time.time - t0:F2} hipHeight={hipBody.position.y - hip0:F2} hipSpeed={hipBody.velocity.magnitude:F1} knockedOut={rc.IsKnockedout()} headHip={apart:F2}");
                    }
                }
                bool still = rc.IsKnockedout();
                float share = samples > 0 ? 100f * snaps / samples : 100f;
                Info($"DATA A9 rose={rose:F2} seconds={Time.time - t0:F2} largestLocal={farthest:F4} snaps={snaps} samples={samples} snapPercent={share:F2} parentFar={parentFar} maxHeadHip={headHip:F2} bodyHeadHip0={headHip0:F2} bodyHeadHipChange={bodyHeadHipChange:F4}");
                Check("A9 the player rises at least 5 m", rose >= 5f, $"{rose:F1} m");
                Check("A9 the body holds together (snaps under 5% of part samples)", samples > 0 && share < 5f, $"{snaps} of {samples} ({share:F2}%), largest {farthest:F2} m");
                Check("A9 the head's and hip's bodies stay within 0.3 m of their start distance", bodyHeadHipChange < 0.3f, $"changed {bodyHeadHipChange:F3} m from {headHip0:F2}");
                Check("A9 still knocked out at the end", still);
                yield return Wait(6f);
            }
            finally
            {
                character.SetPlayerPositionAndRotation(start, rotation, true);
                rc.Wakeup(true);
            }
            yield return Wait(2f);
        }

        // ------------------------------------------------------------------ A10

        private IEnumerator Clean()
        {
            PickSpot();
            _tornado?.Destroy();
            yield return Wait(2f);
            Check("A10 no holder is left after Destroy", !GameObject.Find(TornadoModel.HolderName));
            yield return CreateAndCount("A10");
            Check("A10 the second copy has renderers", _tornado.Root.GetComponentsInChildren<Renderer>(true).Length > 0);
            _tornado.Destroy();
            yield return Frames(2);
            Check("A10 no holder is left at the end", !GameObject.Find(TornadoModel.HolderName) && TornadoModel.Prefab);
        }
    }
}
