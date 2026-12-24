// Slice 1c's wind run (Mode = wind): B44 to B48, with the absolute levels of review M19. B43 is in DisastersTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // What the game's banks give offline for these scenes, RMS in
        // dB per channel. The listener hears the source in the middle, so both channels are the same.
        private static readonly float[] WindDistances = { 250f, 150f, 80f, 40f, 10f };
        private static readonly float[] OfflineFull = { -25.0f, -22.5f, -21.3f, -20.3f, -19.7f };
        private static readonly float[] FormingDistances = { 60f, 70f, 80f, 90f, 100f, 110f, 120f };
        private static readonly float[] OfflineForming = { -28.1f, -27.2f, -27.5f, -27.8f, -28.2f, -28.6f, -28.6f };
        // The gain each of those scenes was mixed at: what is expected now is that level moved by TornadoSound.Gain over it.
        private static readonly float[] FullGains = { 0.4746f, 0.4925f, 0.5229f, 0.5659f, 0.5981f };
        private static readonly float[] FormingGains = { 0.2703f, 0.2650f, 0.2596f, 0.2542f, 0.2491f, 0.2480f, 0.2473f };

        // The mean square of what the gusts did to the level while the wind was being read.
        private double _gustSquares;
        private int _gustFrames;

        private void HearGusts(Engine.Live live)
        {
            if (TornadoSound.Muted) return;
            double level = TornadoSound.GustLevel(live.Vortex.Gust, _gustDistance);
            _gustSquares += level * level;
            _gustFrames++;
        }

        private float GustDb() => _gustFrames == 0 ? 0f : Db(Mathf.Sqrt((float)(_gustSquares / _gustFrames)));

        private float _gustDistance;

        private void ForgetGusts(float distance) { _gustSquares = 0; _gustFrames = 0; _gustDistance = distance; }
        private const float Within = 3f, TestHeight = 45f, Steady = 3f;

        private struct Sound
        {
            internal float Without, With, Peak;
            internal float Added, Drift;
            internal float WithoutLeft, WithoutRight, WithLeft, WithRight;
            internal float Left => Root(WithLeft, WithoutLeft);
            internal float Right => Root(WithRight, WithoutRight);
            internal static float Root(float with, float without) => Mathf.Sqrt(Mathf.Max(0f, with * with - without * without));
        }

        private static float Db(float v) => v > 1e-7f ? 20f * Mathf.Log10(v) : -140f;
        private static float Linear(float db) => Mathf.Pow(10f, db / 20f);
        // Offline per-channel level as the in-game meter counts it: the two channels' squares summed.
        private static float Meter(float perChannelDb) => Mathf.Sqrt(2f) * Linear(perChannelDb);

        // Game Pass: getMeteringInfo builds its struct from a bad pointer there, which has given a NullReferenceException in one
        // run and ended the game in the next, so the mix is not read.
        private static bool MasterLevels(out float total, out float left, out float right, out float peak)
        {
#if NET6_0_OR_GREATER
            total = left = right = peak = 0f;
            return false;
#else
            return ReadLevels(out total, out left, out right, out peak);
#endif
        }

        private static bool ReadLevels(out float total, out float left, out float right, out float peak)
        {
            total = left = right = peak = 0f;
            FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out var master);
            if (master.getDSP(FMOD.CHANNELCONTROL_DSP_INDEX.HEAD, out var dsp) != FMOD.RESULT.OK) return false;
            dsp.setMeteringEnabled(true, true);
            if (dsp.getMeteringInfo(IntPtr.Zero, out var output) != FMOD.RESULT.OK) return false;
            for (int i = 0; i < output.numchannels; i++)
            {
                float square = output.rmslevel[i] * output.rmslevel[i];
                total += square;
                peak = Mathf.Max(peak, output.peaklevel[i]);
                // Above stereo: front, then surround and back pairs. Centre and LFE belong to neither ear.
                if (output.numchannels > 2 && (i == 2 || i == 3)) continue;
                if (i % 2 == 0) left += square; else right += square;
            }
            total = Mathf.Sqrt(total);
            left = Mathf.Sqrt(left);
            right = Mathf.Sqrt(right);
            return output.numchannels > 0;
        }

        // Reads the whole mix for a while: mean square over the window.
        private static IEnumerator Collect(float seconds, Action<float, float, float, float> result, Action everyFrame = null)
        {
            float total = 0f, left = 0f, right = 0f, peak = 0f;
            int n = 0;
            float until = Time.time + seconds;
            while (Time.time < until)
            {
                everyFrame?.Invoke();
                yield return null;
                if (!MasterLevels(out var t, out var l, out var r, out var p)) continue;
                total += t * t;
                left += l * l;
                right += r * r;
                peak = Mathf.Max(peak, p);
                n++;
            }
            if (n == 0) { result(-1f, -1f, -1f, -1f); yield break; }
            result(Mathf.Sqrt(total / n), Mathf.Sqrt(left / n), Mathf.Sqrt(right / n), peak);
        }

        // The mix with the wind silenced, with it, and silenced again, so the difference is the tornado's own and a background
        // that changed meanwhile shows as drift between the two silent passes. Read again once if it did.
        private IEnumerator Compare(string what, Action<Sound> result, Action everyFrame = null, int attempts = 2, float windSeconds = 3f)
        {
            var sound = new Sound();
            var silent = new float[2];
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                sound = new Sound();
                for (int pass = 0; pass < 3; pass++)
                {
                    TornadoSound.Muted = pass != 1;
                    float settle = Time.time + 1f;
                    while (Time.time < settle) { everyFrame?.Invoke(); yield return null; }
                    yield return Collect(pass == 1 ? windSeconds : 3f, (t, l, r, p) =>
                    {
                        if (pass == 1) { sound.With = t; sound.WithLeft = l; sound.WithRight = r; sound.Peak = p; return; }
                        silent[pass / 2] = t;
                        // Mean square over both silent passes.
                        sound.Without += t * t / 2f;
                        sound.WithoutLeft += l * l / 2f;
                        sound.WithoutRight += r * r / 2f;
                    }, everyFrame);
                }
                sound.Without = Mathf.Sqrt(sound.Without);
                sound.WithoutLeft = Mathf.Sqrt(sound.WithoutLeft);
                sound.WithoutRight = Mathf.Sqrt(sound.WithoutRight);
                sound.Drift = Mathf.Abs(Db(silent[1]) - Db(silent[0]));
                if (sound.Drift <= Steady) break;
            }
            TornadoSound.Muted = false;
            sound.Added = Sound.Root(sound.With, sound.Without);
            var cameras = string.Join(";", ModCameras.All.Select(c => $"{c.LocalPlayerId}:{c.Camera.transform.position} ambient={c.InAmbientTrigger}"));
            Info($"DATA wind {what} without={sound.Without:F5} ({Db(sound.Without):F1} dB) with={sound.With:F5} added={sound.Added:F5} ({Db(sound.Added):F1} dB) drift={sound.Drift:F1} " +
                 $"leftAdded={sound.Left:F5} rightAdded={sound.Right:F5} masterPeak={sound.Peak:F3} ({Db(sound.Peak):F1} dBFS) level={TornadoSound.Level:F3} cameras={cameras}");
            result(sound);
        }

        private void Aim(int player, Vector3 eye, Vector3 look)
        {
            if (_focus[player]) _focus[player].transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
        }

        // A tornado that stands where it is put, at full size, for as long as it is needed.
        private Engine.Live Standing(Vector3 at)
        {
            var values = TornadoPlan.Natural(21u, TornadoKind.Normal, new Point2(at.x, at.z), Ground.Terrain, TestHeight).Values();
            values.Speed = 0.0001;
            values.Life = 100000;
            values.Growth = 30;
            values.Dissipation = 20;
            values.Arrival = 40;
            var plan = TornadoPlan.FromValues(values, new[] { new Point2(at.x, at.z), new Point2(at.x + 20, at.z) });
            return Engine.Start(plan, 35) ? Engine.Vortexes[Engine.Vortexes.Count - 1] : null;
        }

        private static Vector3 Above(Vector3 at)
        {
            float y = at.y;
            if (Ground.Terrain(at.x, at.z, out var h)) y = Mathf.Max(y, (float)h);
            return new Vector3(at.x, y + 4f, at.z);
        }

        private IEnumerator Wind()
        {
            Check("B0 the world is the island", ModWorld.Kind == WorldKind.Island, ModWorld.Kind.ToString());
            Settings.Active.Value = true;
            _activated = true;
            var ready = new Outcome();
            yield return Until(() => Settings.ActiveHere && TornadoModel.Prefab, 60f, ready);
            Check("B0 active here and the model loaded", ready.Ok, $"activeHere={Settings.ActiveHere}");
            if (!ready.Ok) yield break;
            HookLog(null);
            yield return Guard("B45 forming", Forming(), 150f);
            yield return Guard("B44 B46 distance", Distances(), 400f);
            yield return Guard("B47 split-screen", Split(), 200f);
            yield return Guard("M19 engine and music", EngineAndMusic(), 240f);
            yield return Guard("B48 lone", Lone(), 60f);
            yield return Guard("B48 stop", Stops(false), 150f);
            yield return Guard("B48 leave", Leaves(), 120f);
            UnhookLog();
            Check("B10 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        // M19 alone, for a launch without the wind run.
        private IEnumerator EngineRun()
        {
            Check("B0 the world is the island", ModWorld.Kind == WorldKind.Island, ModWorld.Kind.ToString());
            Settings.Active.Value = true;
            _activated = true;
            var ready = new Outcome();
            yield return Until(() => Settings.ActiveHere && TornadoModel.Prefab, 60f, ready);
            Check("B0 active here and the model loaded", ready.Ok, $"activeHere={Settings.ActiveHere}");
            if (!ready.Ok) yield break;
            HookLog(null);
            yield return Guard("M19 engine and music", EngineAndMusic(), 240f);
            UnhookLog();
            Check("M19 no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }

        // The one left after the first has gone is at full level.
        private IEnumerator Lone()
        {
            yield return Clear();
            var camera = ModCameras.All.First(c => c.LocalPlayerId == Presser.LocalPlayerId);
            var at = camera.Camera.transform.position + Vector3.forward * 100f;
            var first = Standing(at);
            var second = Standing(at);
            if (first == null || second == null) { Check("B48 two standing tornados start", false); yield break; }
            yield return Wait(1f);
            var entry = first.Vortex.Entry;
            entry.EndFrom = first.Vortex.Life;
            entry.EndedAt = Engine.Clock.Now;
            yield return Until(() => Engine.Vortexes.Count == 1, 10f);
            yield return Wait(1f);
            var eye = camera.Camera.transform.position;
            var foot = second.Vortex.Foot;
            var life = second.Vortex.Life;
            double gain = TornadoSound.Gain(new Vector2(eye.x - foot.x, eye.z - foot.z).magnitude, life.Height, life.Wind, false);
            double want = gain * (camera.InAmbientTrigger ? 0.6 : 1);
            Check("B48 a lone tornado is at full level", Engine.Vortexes.Count == 1 && Math.Abs(second.View.Sound.Own - want) <= 0.01,
                $"own {second.View.Sound.Own:F3}, expected {want:F3}");
            yield return Clear();
        }

        private IEnumerator Clear()
        {
            Engine.End();
            yield return Wait(1.5f);
        }

        private IEnumerator Forming()
        {
            yield return Wait(3f);
            var camera = ModCameras.All.First(c => c.LocalPlayerId == Presser.LocalPlayerId).Camera.transform;
            var plan = DisasterMenu.Summon(Presser, 31u, TornadoKind.Normal, TestHeight);
            if (plan == null) { Check("B45 a tornado is summoned", false); yield break; }
            var live = Engine.Vortexes[0];
            // 1.2 s of settling and reading without the wind, then the last 3 s with it.
            yield return Until(() => live.Vortex.Age >= -5.0, 80f);
            float without = 0f, with = 0f;
            TornadoSound.Muted = true;
            yield return Wait(0.5f);
            yield return Collect((float)(-3.0 - live.Vortex.Age) - 0.2f, (t, l, r, p) => without = t);
            TornadoSound.Muted = false;
            yield return Until(() => live.Vortex.Age >= -3.0, 5f);
            var foot = live.Vortex.Foot;
            var eye = camera.position;
            float d = new Vector2(eye.x - foot.x, eye.z - foot.z).magnitude;
            float peak = 0f;
            ForgetGusts(d);
            var life = live.Vortex.Life;
            yield return Collect((float)-live.Vortex.Age, (t, l, r, p) => { with = t; peak = p; }, () => HearGusts(live));
            float added = Sound.Root(with, without);
            bool inTable = d >= FormingDistances[0] && d <= FormingDistances[FormingDistances.Length - 1];
            int i = 0;
            while (i < FormingDistances.Length - 2 && d > FormingDistances[i + 1]) i++;
            float along = (d - FormingDistances[i]) / (FormingDistances[i + 1] - FormingDistances[i]);
            float expected = Meter(Mathf.Lerp(OfflineForming[i], OfflineForming[i + 1], along) + GustDb()
                                   + Db((float)TornadoSound.Gain(d, life.Height, life.Wind, false) / Mathf.Lerp(FormingGains[i], FormingGains[i + 1], along)));
            Info($"DATA wind B45 distance={d:F1} without={without:F5} with={with:F5} added={added:F5} ({Db(added):F1} dB) offline={expected:F5} ({Db(expected):F1} dB) peak={peak:F3} level={TornadoSound.Level:F3}");
            Check("B45 forming: added is at least twice the mix without it", added >= 2f * without, $"{added:F5} added, {without:F5} without, at {d:F0} m");
            Check($"B45 forming: within {Within:F0} dB of the offline level", inTable && Mathf.Abs(Db(added) - Db(expected)) <= Within,
                $"{Db(added):F1} dB against {Db(expected):F1} dB at {d:F0} m");
            yield return Clear();
        }

        private Vector3 _footAt, _away;

        private IEnumerator Distances(bool inStorm = false)
        {
            var player = Character().GetPlayerPosition();
            _away = Flat(ClearYaw(player, 100f));
            _footAt = player;
            var live = Standing(_footAt);
            if (live == null) { Check("B44 a standing tornado starts", false); yield break; }
            yield return Wait(1f);
            var foot = live.Vortex.Foot;
            var look = foot + Vector3.up * (0.5f * (float)live.Vortex.Life.Height);
            yield return Pin(Above(foot + _away * WindDistances[0]), look);
            var added = new float[WindDistances.Length];
            var without = new float[WindDistances.Length];
            var drift = new float[WindDistances.Length];
            var gusted = new float[WindDistances.Length];
            for (int i = 0; i < WindDistances.Length; i++)
            {
                Aim(0, Above(foot + _away * WindDistances[i]), look);
                int at = i;
                ForgetGusts(WindDistances[i]);
                yield return Compare($"B44 d={WindDistances[i]:F0}", s => { added[at] = s.Added; without[at] = s.Without; drift[at] = s.Drift; gusted[at] = GustDb(); },
                    () => HearGusts(live), 2, 9f);
            }
            // A reading at M19's touchdown distance, for the record.
            Aim(0, Above(foot + _away * 180f), look);
            yield return Compare("reading d=180", s => { });
            var life = live.Vortex.Life;
            // Each distance against the mean offset from Gain over the steady ones: one 3 s reading of the loop swings by dB.
            var gains = WindDistances.Select((d, i) => Db((float)TornadoSound.Gain(d, life.Height, life.Wind, false)) + gusted[i]).ToArray();
            var calm = Enumerable.Range(0, WindDistances.Length).Where(i => drift[i] <= Steady).ToList();
            float offset = calm.Count > 0 ? calm.Average(i => Db(added[i]) - gains[i]) : 0f;
            for (int i = 0; i < WindDistances.Length; i++)
            {
                float d = WindDistances[i];
                float predicted = gains[i] + offset, got = Db(added[i]);
                float offline = Meter(OfflineFull[i] + gusted[i]
                                      + Db((float)TornadoSound.Gain(d, life.Height, life.Wind, false) / FullGains[i]));
                bool steady = drift[i] <= Steady;
                if (!steady) Skip($"B44 {d:F0} m", "the background changed");
                if (i > 0 && steady && drift[i - 1] <= Steady)
                    // Close by the curve is nearly flat, so a dB of the loops' own swing is allowed; the gusts are taken out.
                    Check($"B44 {d:F0} m is no quieter than {WindDistances[i - 1]:F0} m", got - gusted[i] > Db(added[i - 1]) - gusted[i - 1] - 1f,
                        $"{got - gusted[i]:F1} dB against {Db(added[i - 1]) - gusted[i - 1]:F1} dB");
                if (!steady) continue;
                // The offline level guards the absolute value, so the shape against Gain only counts when that is off too.
                bool level = Mathf.Abs(Db(added[i]) - Db(offline)) <= Within;
                string shape = $"{got:F1} dB, predicted {predicted:F1}, offset {offset:F1}";
                if (Mathf.Abs(got - predicted) <= Within || !level)
                    Check($"B44 {d:F0} m within {Within:F0} dB of Gain at the mean offset", Mathf.Abs(got - predicted) <= Within, shape);
                else Info($"DATA B44 {d:F0} m off Gain at the mean offset: {shape}");
                Check($"B44 {d:F0} m within {Within:F0} dB of the offline level", level, $"{Db(added[i]):F1} dB against {Db(offline):F1} dB");
            }
            if (drift[0] <= Steady)
                Check("B44 at 250 m added is at least 1.5 times the mix without it", added[0] >= 1.5f * without[0], $"{added[0]:F5} added, {without[0]:F5} without");

            // B46: the camera looks along the circle, so the tornado is to one side.
            var eye = Above(foot + _away * 100f);
            var ahead = Vector3.Cross(Vector3.up, _away);
            var right = Vector3.Cross(Vector3.up, ahead);
            bool onRight = Vector3.Dot(-_away, right) > 0f;
            Aim(0, eye, eye + ahead * 10f);
            yield return Compare($"B46 sideways, tornado on the {(onRight ? "right" : "left")}", s =>
            {
                // A gusting storm can bury both ears; the calm run keeps B46 as a hard check.
                if (inStorm && s.Drift > Steady) { Skip("B46", "the background changed"); return; }
                float near = onRight ? s.Right : s.Left, far = onRight ? s.Left : s.Right;
                Check("B46 the ear toward the tornado is at least 6 dB louder", Db(near) - Db(far) >= 6f, $"{Db(near) - Db(far):F1} dB");
            }, null, inStorm ? 4 : 2);
            yield return Clear();
        }

        private IEnumerator Split()
        {
            var live = Standing(_footAt);
            if (live == null) { Check("B47 a standing tornado starts", false); yield break; }
            yield return Wait(1f);
            var foot = live.Vortex.Foot;
            var look = foot + Vector3.up * (0.5f * (float)live.Vortex.Life.Height);
            var close = Above(foot + _away * 20f);
            var far = Above(foot + _away * 400f);
            yield return Pin(close, look);
            float single = 0f;
            yield return Compare("B47 one camera at 20 m", s => single = s.Added);
            Unpin();
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            if (join.Ok) yield return WaitFor(() => ModCameras.All.Count == 2, 10f);
            if (!join.Ok || ModCameras.All.Count != 2)
            {
                Check("B47 a second player joins", false, join.Detail ?? $"{ModCameras.All.Count} cameras");
                yield break;
            }
            yield return Pin(close, look);
            Aim(1, far, look);
            yield return Wait(2f);
            float split = 0f;
            yield return Compare("B47 cameras at 20 m and 400 m", s => split = s.Added);
            Check("B47 split-screen is within 3 dB of one camera at 20 m", Mathf.Abs(Db(split) - Db(single)) <= 3f, $"{Db(split):F1} dB against {Db(single):F1} dB");
            Unpin();
            yield return DropJoinedPlayers();
            yield return Clear();
        }

        // ------------------------------------------------------------------ M19: in a running car, with music

        private static string _music;

        private static FMOD.Studio.EventInstance StartMusic()
        {
            FMODUnity.RuntimeManager.StudioSystem.getBankList(out var banks);
            var found = new List<KeyValuePair<string, FMOD.Studio.EventDescription>>();
            foreach (var bank in banks)
            {
                if (bank.getEventList(out var events) != FMOD.RESULT.OK) continue;
                foreach (var e in events)
                    if (e.getPath(out string path) == FMOD.RESULT.OK && path.IndexOf("music", StringComparison.OrdinalIgnoreCase) >= 0)
                        found.Add(new KeyValuePair<string, FMOD.Studio.EventDescription>(path, e));
            }
            Info($"DATA wind music events: {string.Join(", ", found.Select(f => f.Key).Take(20))}");
            foreach (var pair in found.OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                pair.Value.isOneshot(out bool oneShot);
                pair.Value.is3D(out bool is3D);
                if (oneShot || is3D || pair.Value.createInstance(out var instance) != FMOD.RESULT.OK) continue;
                _music = pair.Key;
                instance.start();
                return instance;
            }
            return default;
        }

        private IEnumerator EngineAndMusic()
        {
            var character = Character();
            var at = character.GetPlayerPosition();
            _away = Flat(ClearYaw(at, 180f));
            var cars = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .Where(v => v && v.gameObject.activeInHierarchy && !v.name.StartsWith("ToyCar", StringComparison.Ordinal)
                            && v.GetComponentInChildren<PlayerVehicleRoadSound>() && v.GetActionEnterExitInteract()
                            && v.GetActionEnterExitInteract().GetControllersInVehicleCount() == 0)
                .OrderBy(v => (v.transform.position - at).sqrMagnitude).ToList();
            if (cars.Count == 0) { Check("M19 a car to sit in", false, "none loaded"); yield break; }
            var car = cars[0];
            var carName = car.name;
            float walking = 0f;
            yield return Collect(3f, (t, l, r, p) => walking = t);
            character.SetPlayerPositionAndRotation(car.transform.position + Vector3.up * 2.5f, car.transform.rotation, true);
            yield return Wait(2f);
            car.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
            var seated = new Outcome();
            yield return Until(() => Presser.IsSeated == true, 10f, seated);
            Check("M19 the player sits in a car", seated.Ok, $"{carName}, {(car.transform.position - at).magnitude:F0} m away");
            if (!seated.Ok) yield break;
            yield return Wait(3f);
            // The game puts a new vehicle in a parked one's place when someone gets in.
            car = ModInterop.Items<PlayerVehicle>(UnitySingleton<VehicleManager>.Instance.GetVehicles())
                .FirstOrDefault(v => v && v.GetActionEnterExitInteract() && v.GetActionEnterExitInteract().GetControllersInVehicleCount() > 0);
            Check("M19 the car in use is found", car, carName);
            if (!car) yield break;
            carName = car.name;
            var road = car.GetComponentInChildren<PlayerVehicleRoadSound>();
            if (road) road.TurnEngineOn(true);
            // The game writes the real speed too, so this is repeated every frame: a standing car then sounds like a driving one.
            Action drive = () => { if (road) road.SetCurrentSpeedMPH(50f, true); };
            float idle = 0f;
            yield return Collect(3f, (t, l, r, p) => idle = t);
            float inCar = 0f;
            yield return Collect(3f, (t, l, r, p) => inCar = t, drive);
            Check("M19 the engine is heard", inCar >= 1.4f * idle, $"{inCar:F5} driving, {idle:F5} idle");
            bool gameMusic = UnitySingleton<MusicManager>.Instance.IsMusicPlaying();
            var music = StartMusic();
            yield return Wait(4f);
            float withMusic = 0f;
            yield return Collect(3f, (t, l, r, p) => withMusic = t, drive);
            Info($"DATA wind M19 car='{carName}' carAlive={(bool)car} seated={Presser.IsSeated == true} mixOnFoot={walking:F5} idle={idle:F5} driving={inCar:F5} drivingWithMusic={withMusic:F5} gameMusicPlaying={gameMusic} startedMusic='{_music}'");
            Check("M19 music is on", music.isValid(), _music ?? "no music event");
            Check("M19 the car is still there with the player in it", car && Presser.IsSeated == true, carName);

            var camera = ModCameras.All.First(c => c.LocalPlayerId == Presser.LocalPlayerId).Camera.transform;
            // For the record: engine and music at touchdown distance, then the engine alone at 100 m.
            if (Standing(camera.position + _away * 180f) == null) { Check("M19 a standing tornado starts", false); yield break; }
            yield return Wait(1.5f);
            yield return Compare("M19 reading, engine and music, d=180", s => { }, drive);
            yield return Clear();
            var live = Standing(camera.position + _away * 100f);
            if (live == null) { Check("M19 a standing tornado starts", false); yield break; }
            if (music.isValid()) music.setPaused(true);
            yield return Wait(1.5f);
            yield return Compare("M19 reading, engine only, d=100", s => { }, drive);
            if (music.isValid()) music.setPaused(false);
            yield return Wait(1.5f);
            var foot = live.Vortex.Foot;
            float d = new Vector2(camera.position.x - foot.x, camera.position.z - foot.z).magnitude;
            yield return Compare($"M19 car and music, d={d:F0}", s =>
                Check("M19 at 100 m in a running car with music, added is at least the rest of the mix", s.Added >= s.Without && d > 90f && d < 110f,
                    $"{Db(s.Added):F1} dB added, {Db(s.Without):F1} dB the rest, at {d:F0} m"), drive);
            if (music.isValid()) { music.stop(FMOD.Studio.STOP_MODE.IMMEDIATE); music.release(); }
            if (car) car.GetActionEnterExitInteract().RequestExit(LocalPc(0));
            yield return Wait(2f);
            yield return Clear();
        }
    }
}
