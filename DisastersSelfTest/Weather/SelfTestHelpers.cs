// The helpers the wave tests need.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HawkNetworking;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Disasters.Weather;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // ------------------------------------------------------------------ players, the world

        private static PlayerCharacter Character(int i = 0)
        {
            var pc = LocalPc(i);
            return pc ? pc.GetPlayerCharacter() : null;
        }

        private static ModPlayer Presser => Net.LocalPlayers.First();

        private IEnumerator Ready()
        {
            Check("D0 the world is the island", ModWorld.Kind == WorldKind.Island, ModWorld.Kind.ToString());
            Settings.Active.Value = true;
            var ready = new Outcome();
            yield return Until(() => Settings.ActiveHere, 60f, ready);
            Check("D0 active here", ready.Ok);
        }

        private IEnumerator Teleport(Vector3 at)
        {
            var character = Character();
            character.SetPlayerPositionAndRotation(at + Vector3.up * 1.5f, character.GetPlayerRotation(), true);
            yield return Wait(10f);
        }

        private static bool PartLoaded(Vector3 at) => UnitySingleton<WorldManager>.Instance.IsChunkLoaded(WorldManager.WorldToChunkSpace(at));

        // The terrain only.
        private static class Ground
        {
            private const float From = 600f, Depth = 900f;

            internal static bool Terrain(double x, double z, out double height)
            {
                var hit = Physics.Raycast(new Vector3((float)x, From, (float)z), Vector3.down, out var info, Depth,
                                          LayerMask.GetMask("Terrain"), QueryTriggerInteraction.Ignore);
                height = hit ? info.point.y : double.NaN;
                return hit;
            }
        }

        private const float DayTime = 90f;

        private const string JetSki = "39108366795faf54dbd88f73d2025db6", SpeedBoat = "1a1103b468753534ca67f6899933f15d",
                             MotorBoat = "9d3f45f1f8b9aec43a575d90f1eb7603", Tug = "6e6698f991345d9458e9dc07f935211f";

        // 200 by 900 m of empty deep water round it.
        private static readonly Vector3 OpenSea = new Vector3(-950, 0, -950);

        // ------------------------------------------------------------------ the log

        private object _logHook;
        private readonly List<string> _exceptions = new List<string>();
        private int _allExceptions, _shaderErrors;
        private string _shaderError;

        private void HookLog(string report)
        {
            _exceptions.Clear();
            _allExceptions = 0;
            _shaderErrors = 0;
            _shaderError = null;
            var names = new List<string> { "WildWeatherSelfTest", "WildWeather" };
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

        private void UnhookLog()
        {
            if (_logHook != null) Edition.UnhookUnityLog(_logHook);
            _logHook = null;
        }

        // ------------------------------------------------------------------ the camera, the clock, frame times

        private readonly GameObject[] _focus = new GameObject[4];
        private float? _speed0, _time0;

        // Player pictures: the camera is pinned with a bare CameraFocusLookAt, as GraphicsOverhaul's test does it.
        private IEnumerator Pin(Vector3 eye, Vector3 look)
        {
            var pcs = LocalPcs();
            for (int i = 0; i < pcs.Count && i < _focus.Length; i++)
            {
                if (!_focus[i])
                {
                    _focus[i] = new GameObject("WildWeatherSelfTest camera focus " + i);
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

        // Every frame of that long, sorted.
        private static IEnumerator FrameTimes(List<float> into, float seconds = 20f)
        {
            into.Clear();
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                into.Add(Time.unscaledDeltaTime * 1000f);
            }
            into.Sort();
        }

        // ------------------------------------------------------------------ spawned things

        private sealed class Tracked
        {
            internal string Name;
            internal GameObject Original;
        }

        private readonly List<GameObject> _spawned = new List<GameObject>();

        private IEnumerator Spawn(string address, Vector3 at, List<Tracked> into, string name, bool asSceneObject = true)
        {
            GameObject made = null;
            var method = ModInterop.Method(typeof(NetworkPrefab), "SpawnNetworkPrefab", typeof(string));
            // Not marked as replaced, so it stands for a thing the world came with (M14's swap).
            ModInterop.Call(method, null, address, (Action<HawkNetworkBehaviour>)(b => { if (b) made = b.gameObject; }),
                            (Vector3?)at, (Quaternion?)Quaternion.identity, null, true, false, false, !asSceneObject);
            var done = new Outcome();
            yield return Until(() => made, 15f, done);
            Check($"spawn {name}", done.Ok);
            if (!made) yield break;
            _spawned.Add(made);
            var tracked = new Tracked { Name = name, Original = made };
            into.Add(tracked);
        }

        private static void Despawn(GameObject made)
        {
            if (!made) return;
            var behaviour = made.GetComponent<HawkNetworkBehaviour>();
            if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
        }

        private void CleanSpawned()
        {
            foreach (var made in _spawned) Despawn(made);
            _spawned.Clear();
        }

        // ------------------------------------------------------------------ the weather

        private Action _skyBack;

        private sealed class Weathers
        {
            internal WeatherSystem System;
            internal List<WeatherData> All;
            internal int Storm, Calm, Other;

            internal int Current => Enumerable.Range(0, All.Count)
                .Where(i => All[i].data == System.GetCurrentWeatherData().data).DefaultIfEmpty(-1).First();

            internal void Set(int index, float expire = 600f) =>
                ModInterop.Call(ModInterop.Method(typeof(WeatherSystem), "ServerSetWeatherByIndex", typeof(int), typeof(bool), typeof(float?)),
                    System, index, true, (float?)expire);

            internal float Left => System.weatherExpire
                - (HawkNetworking.HawkNetworkManager.DefaultInstance.GetTimestep() - System.changedTime) / 1000f;

            internal int Saved => System.saveWorldScene != null ? System.saveWorldScene.weatherIndex : -1;
        }

        // Null when the weather can't be used; else the weather from before comes back with the section's cleanup.
        private Weathers ReadWeathers()
        {
            var system = GameSky.Find();
            if (!system) return null;
            var w = new Weathers { System = system, All = ModInterop.Items<WeatherData>(system.GetAllWeatherData()).ToList() };
            var calm = Enumerable.Range(0, w.All.Count).Where(i => !w.All[i].data.bIsStorm).ToList();
            var storms = Enumerable.Range(0, w.All.Count).Where(i => w.All[i].data.bIsStorm).ToList();
            if (calm.Count < 2 || storms.Count == 0) return null;
            w.Storm = storms[0];
            w.Calm = calm[0];
            w.Other = calm[1];
            int before = w.Current;
            _skyBack = () => { if (system && before >= 0) w.Set(before); };
            return w;
        }

        // ------------------------------------------------------------------ driving

        private int _groups;   // a patch group's name can't be used twice in one launch

        private static float _throttle, _rudder;

        private static void Throttle(ref BoatInput boatInput)
        {
            if (_throttle == 0f) return;
            boatInput.acceleration = _throttle;
            boatInput.steering = _rudder;
        }

        private PatchGroup _pedal;
        private PlayerVehicle _driven;

        private IEnumerator DrivenDone()
        {
            _pedal?.Harmony.UnpatchSelf();
            _pedal = null;
            if (_driven)
            {
                _driven.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Wait(2f);
                // The game's copy of the car that was spawned, made when the player got in.
                var behaviour = _driven ? _driven.GetComponent<HawkNetworking.HawkNetworkBehaviour>() : null;
                if (behaviour && behaviour.networkObject != null) behaviour.networkObject.Destroy();
                _driven = null;
            }
            CleanSpawned();
            Character().GetRagdollController().Wakeup(true);
            yield return Wait(3f);
        }

        // ------------------------------------------------------------------ the guard: nobody else touches the game

        private const string Intruder = "someone else is using the game";
        // What was seen, once something was: the rest of the run isn't to be trusted.
        private static string _intruder;

        private bool _guarding;
        private PatchGroup _noInput;

        private static bool NoKey(ref bool __result) => __result = false;

        private void GuardOn()
        {
            _noInput = ModPatches.Group(this, "test no input", g =>
            {
                var no = new HarmonyMethod(typeof(SelfTest), nameof(NoKey));
                foreach (var name in new[] { "GetKey", "GetKeyDown" }) g.Patch(g.Method(typeof(Input), name, typeof(KeyCode)), prefix: no);
                foreach (var name in new[] { "GetMouseButton", "GetMouseButtonDown" }) g.Patch(g.Method(typeof(Input), name, typeof(int)), prefix: no);
            });
            Check("guard: keys are ignored", _noInput.Active, _noInput.Error);
            _intruder = null;
            _guarding = true;
            StartCoroutine(GuardWatch());
        }

        private void GuardOff()
        {
            _guarding = false;
            Controllers(true);
            _noInput?.Harmony.UnpatchSelf();
            _noInput = null;
        }

        private static void Controllers(bool on)
        {
            if (!Rewired.ReInput.isReady) return;
            var all = Rewired.ReInput.controllers;
            if (all.Keyboard != null) all.Keyboard.enabled = on;
            if (all.Mouse != null) all.Mouse.enabled = on;
            foreach (var pad in ModInterop.Items<Rewired.Joystick>(all.Joysticks)) pad.enabled = on;
        }

        private IEnumerator GuardWatch()
        {
            while (_guarding)
            {
                // Each frame: a pad may be plugged in or woken during the run.
                Controllers(false);
                if (_intruder == null && Net.LocalPlayers.Any() && ModMenu.IsOpen(Presser)) Intruded("the menu opened");
                yield return null;
            }
        }

        private void Intruded(string what)
        {
            _intruder = what;
            Check($"guard: {Intruder}", false, what);
        }
    }
}
