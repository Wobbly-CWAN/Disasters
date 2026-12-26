// Only = next, at most 15 minutes: the save's baseline (A), the storm sea's sound (B), people overboard from both boats and
// back aboard (C), what the newest parts cost a frame (D), anchored boats and floating things (E) beside the motorboat's
// tipping, stopped and steered (F), then pictures, floating and the mod switched off, and the save (G).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Settings = Disasters.Settings;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private const string BeachBall = "699aa1bdd52eb604c8d90e10550c36ec", LargeBall = "da9ef52a6c70efc4294dab6a08f956af";
        private const string LostAnchor = "motorboat to lose its anchor", Climb = "Disasters climb aboard", Unlocked = "Unlocked clothing";
        private const float NextMost = 15f * 60f, AnchorsOffAt = 180f, ShortAnchorsOff = 100f, ThingsWindow = 90f, Trial = 60f, EndWork = 90f;

        private int _trial;
        private bool _watching, _climbSeen;
        private object _unlockHook;
        private readonly List<string> _unlocked = new List<string>();

        private bool NextOnly => (_only?.Value ?? "").Split(',').Any(s => s.Trim() == "next");

        // "noB" to "noG" in Only leave that part out; "R7", "P1", "R11", "R12" add those of the waves run, "plane" the sea plane's.
        private bool Listed(string word) => (_only?.Value ?? "").Split(',').Any(s => s.Trim() == word);

        private bool Part(string letter) => !Listed("no" + letter);

        private IEnumerator NextRun(Weathers w)
        {
            // Only the run's own cuts shorten it: a section is not dropped for the time.
            _wavesMost = NextMost + 300f;
            // Before the sea first rises, so the camera hooks' callers are not compiled yet.
            CountHooks();
            Tuning.WaveSwim = 1;
            Tuning.WaveSound = 1;
            Tuning.WaveAnchor = 1;
            var copies = new Dictionary<string, string>();
            _unlocked.Clear();
            _climbSeen = false;
            _unlockHook = Edition.HookUnityLog((msg, stack, type) =>
            {
                if (msg.Contains(Unlocked)) _unlocked.Add(msg);
            });
            yield return Guard("next A the save's baseline join", BaselineJoin(), 120f);
            int before = _unlocked.Count;
            var handOut = _unlocked.ToList();
            Info($"DATA next A: the baseline join unlocked {before} things{(before == 0 ? ": the save was already dealt with" : "")}");
            foreach (var line in _unlocked) Info($"DATA next A baseline: {line}");
            _unlocked.Clear();
            yield return Guard("next save before", SaveBefore(copies), 90f);
            if (Listed("R7"))
            {
                yield return Guard("R7 the game's storm raises the sea", WeatherAndClaim(w), 150f);
                yield return ClearFleet();
                // R7 ends at half height; at the run's own WaveTime the rest takes minutes.
                double time = Tuning.WaveTime;
                Tuning.WaveTime = 10;
                var flat = new Outcome();
                yield return Until(() => Sea.Height < 0.2 && WaveBoats.Count == 0, 40f, flat);
                Check("next the sea calms to flat in clear weather", flat.Ok, $"H {Sea.Height:F2} after {flat.Seconds:F0} s more, {WaveBoats.Count} held");
                Tuning.WaveTime = time;
            }
            if (Listed("R11"))
            {
                Tuning.WaveStorm = High;
                yield return Guard("R11 full rudder on calm water", Rudder(), 100f);
                if (Listed("R12")) yield return Guard("R12 a boat let go", LetGo(), 90f);
                Settings.Active.Value = true;
                Tuning.WaveNow = 0;
                Tuning.WaveStorm = High;
                yield return ClearFleet();
            }
            if (Listed("plane"))
            {
                yield return Guard("next S the sea plane", PlaneSection(w), 1300f);
                Settings.Active.Value = true;
                Tuning.WaveNow = 0;
                Tuning.WaveStorm = High;
                yield return ClearFleet();
            }
            if (Listed("P1"))
            {
                w.Set(w.Calm, 1800f);
                Tuning.WaveStorm = High;
                yield return Guard("P1 frame time", FrameCost(), 160f);
            }
            yield return OnDeck();
            w.Set(w.Calm, 1800f);
            Tuning.WaveStorm = High;
            Tuning.WaveNow = 2;
            yield return AtHeight("next", High);
            yield return Pin(Deck + Vector3.up * 3f, Deck + new Vector3(0f, -25f, -60f));
            yield return Shot("next-storm-sea");
            Unpin();
            Info($"DATA next sea: {Sea.Line()}, {WaveView.Jobs} worker jobs so far");
            if (Part("B")) yield return Guard("next B sound", SoundSection(), 160f);
            yield return ClearFleet();
            Settings.Active.Value = true;
            if (Part("C"))
                foreach (var (name, address) in new[] { ("motorboat", MotorBoat), ("small fishing boat", SmallFishingBoat) })
                {
                    yield return Guard($"next C overboard from the {name}", Overboard(name, address), 150f);
                    WalkOff();
                    yield return ClearFleet();
                }
            // Lightning can knock a driver out.
            w.Set(w.Calm, 1800f);
            Tuning.WaveNow = 2;
            if (Part("D")) yield return Guard("next D frame time", NewPartsCost(), 150f);
            Tuning.WaveSwim = 1;
            Tuning.WaveSound = 1;
            Tuning.WaveAnchor = 1;
            yield return ClearFleet();
            var moored = new List<Sailing>();
            var floating = new List<(string Name, GameObject Object)>();
            if (Part("E"))
            {
                yield return Guard("next E set out", SetOut(moored, floating), 120f);
                _trial = 0;
                _watching = true;
                // Without the trials the window is its own: anchors off sooner, and then 60 s to drift.
                _anchorsOffAt = Part("F") ? AnchorsOffAt : ShortAnchorsOff;
                var anchored = StartCoroutine(Anchored(moored));
                var afloat = StartCoroutine(Afloat(moored, floating));
                if (Part("F")) yield return Guard("next F the motorboat tipping", Tipping(), 560f);
                else
                {
                    // An empty boat is held within 120 m of a player, and without the trials' driver the deck is too far.
                    yield return Move(new Vector3(OpenSea.x + 30f, Surface + 30f, OpenSea.z - 25f));
                    yield return Wait(ShortAnchorsOff + 60f);
                }
                // E measures its own window out before it is stopped, should F have ended early.
                _watching = false;
                yield return anchored;
                yield return afloat;
            }
            _throttle = _rudder = 0f;
            Tuning.WaveAnchor = 1;
            Info($"DATA next sea: {Sea.Line()}, {WaveView.Jobs} worker jobs, mean {WaveView.MeanJobMs:F2} ms");
            if (Part("G"))
            {
                yield return Guard("next G pictures", NextPictures(moored), 90f);
                yield return Guard("next G floating off", Sinks(), 60f);
                yield return Guard("next G mod off", ModOff(), 90f);
                yield return Pin(Deck + Vector3.up * 3f, Deck + new Vector3(0f, -25f, -60f));
                yield return Shot("next-mod-off");
                Unpin();
            }
            yield return DropJoinedPlayers();
            foreach (var boat in moored) _fleet.Add(boat);
            yield return ClearFleet();
            yield return Guard("next save after", SaveAfter(copies, handOut), 90f);
            Check("next save: nothing was unlocked after the baseline", _unlocked.Count == 0,
                  _unlocked.Count == 0 ? $"{before} lines at the baseline join" : string.Join("; ", _unlocked.Take(8)));
            NextOff();
            Settings.Active.Value = true;
            yield return Home();
            Unpin();
            ReportHooks();
            BoatHitsOff();
            GuardOff();
            UnhookLog();
            Overall();
            Check("next no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            Info($"DATA next: the run took {Time.time - _wavesBegan:F0} s; {Sea.Line()}");
        }

        // Also after a run that was broken off.
        private void NextOff()
        {
            WalkOff();
            Time.timeScale = _timeScale > 0f ? _timeScale : Time.timeScale;
            UncountHooks();
            _timeScale = 0f;
            if (_unlockHook != null) Edition.UnhookUnityLog(_unlockHook);
            _unlockHook = null;
            _watching = false;
        }

        private float _timeScale, _anchorsOffAt = AnchorsOffAt;

        // ------------------------------------------------------------------ A

        // The game's flag for a joined player's data, where it is found: null otherwise.
        private static bool? DataLoaded(PlayerController pc)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            foreach (var part in pc.GetComponents<MonoBehaviour>())
                for (var type = part ? part.GetType() : null; type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                {
                    object value = type.GetField("bHasPlayerLoaded", any)?.GetValue(part) ?? type.GetProperty("bHasPlayerLoaded", any)?.GetValue(part);
                    if (value is bool loaded) return loaded;
                }
            return null;
        }

        private IEnumerator BaselineJoin()
        {
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            Check("next A the baseline join", join.Ok, join.Detail);
            if (LocalPcs().Count > 1)
            {
                var pc = LocalPc(1);
                Info($"DATA next A: joined as local index {Net.LocalPlayers.Last().LocalIndex}");
                var loaded = new Outcome();
                if (DataLoaded(pc) == null) Info("DATA next A: the game's loaded flag was not found; waiting 15 s for the player's data");
                yield return Until(() => Character(1) && DataLoaded(pc) == true, DataLoaded(pc) == null ? 10f : 30f, loaded);
                Info($"DATA next A: data loaded flag {DataLoaded(pc)} after {loaded.Seconds:F1} s");
                yield return Wait(5f);
            }
            yield return DropJoinedPlayers();
        }

        // ------------------------------------------------------------------ B

        private sealed class Mixed
        {
            internal float Power, Peak;
            internal int Windows;
            internal float Db => SelfTest.Db(Mathf.Sqrt(Power));
        }

        // The whole mix after a wait: the mean power of each half second, and the middle one of them, which leaves single
        // splashes out.
        private IEnumerator Mix(string what, float settle, float seconds, Mixed into, bool otherWind = false)
        {
            for (float t = 0f; t < settle; t += Time.unscaledDeltaTime)
            {
                if (otherWind) ModSea.OtherWind(1f);
                yield return null;
            }
            var windows = new List<float>();
            float sum = 0f, window = 0f;
            int samples = 0;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                if (otherWind) ModSea.OtherWind(1f);
                yield return null;
                if (!MasterLevels(out float total, out _, out _, out float peak)) continue;
                into.Peak = Mathf.Max(into.Peak, peak);
                sum += total * total;
                samples++;
                window += Time.unscaledDeltaTime;
                if (window < 0.5f) continue;
                windows.Add(sum / samples);
                sum = window = 0f;
                samples = 0;
            }
            windows.Sort();
            into.Windows = windows.Count;
            into.Power = windows.Count > 0 ? windows[windows.Count / 2] : 0f;
            Info($"DATA next B {what}: mix {into.Db:F1} dB (middle of {windows.Count} windows), peak {Db(into.Peak):F1} dBFS; "
                 + $"wind volume {StormSound.Wind:F2}, sea {StormSound.Surf:F2}");
        }

        private static bool Plays(FMOD.Studio.EventInstance loop, out string how)
        {
            how = "not made";
            if (!loop.isValid()) return false;
            loop.getPlaybackState(out var state);
            loop.getVolume(out float volume);
            how = $"{state} at {volume:F2}";
            return state == FMOD.Studio.PLAYBACK_STATE.PLAYING && volume > 0f;
        }

        private IEnumerator SoundSection()
        {
            var deck = Deck + Vector3.up * 3f;
            Mixed off = new Mixed(), on = new Mixed(), ducked = new Mixed(), under = new Mixed(), underOff = new Mixed(),
                  inside = new Mixed(), insideOff = new Mixed(), again = new Mixed();
            yield return Pin(deck, deck + Vector3.forward * 40f);
            Tuning.WaveSound = 0;
            yield return Mix("1 on deck, wavesound 0", 3f, 8f, off);
            Tuning.WaveSound = 1;
            yield return Mix("2 on deck", 14f, 10f, on);
            bool wind = Plays(StormSound.WindLoop, out var windHow), surf = Plays(StormSound.SurfLoop, out var surfHow);
            yield return Mix("3 on deck, another wind", 3f, 8f, ducked, true);
            var below = new Vector3(deck.x, (float)Sea.Level - 14f, deck.z);
            yield return Pin(below, below + Vector3.forward * 40f);
            yield return Mix("4 under water", 3f, 8f, under);
            // The place's own level, so that what is added under water is measured there.
            Tuning.WaveSound = 0;
            yield return Mix("4 under water, wavesound 0", 3f, 8f, underOff);
            bool tunnel = SeaTunnel(out var eye, out var way, out var none);
            if (tunnel)
            {
                Unpin();
                yield return Teleport(new Vector3(eye.x, Surface + 8f, eye.z));
                yield return Pin(eye, eye + way * 40f);
                Tuning.WaveSound = 1;
                yield return Mix("5 inside a tunnel", 14f, 10f, inside);
                Tuning.WaveSound = 0;
                yield return Mix("5 inside a tunnel, wavesound 0", 3f, 8f, insideOff);
                Unpin();
                yield return OnDeck();
            }
            Tuning.WaveSound = 0;
            yield return Pin(deck, deck + Vector3.forward * 40f);
            yield return Mix("6 on deck again, wavesound 0", 3f, 8f, again);
            Tuning.WaveSound = 1;
            Unpin();

            float zero = Mathf.Max(off.Db, again.Db);
            bool metered = off.Windows > 0 && on.Windows > 0 && again.Windows > 0;
            const string both = "next B both loops play, 15 dB over the place without them, within -23 to -17 dB";
            if (!metered) Check("next B both loops play (the mix can't be metered here)", wind && surf, $"wind {windHow}, sea {surfHow}");
            if (!metered) Skip(both, "the mix was not metered");
            else Check(both, wind && surf && on.Db - zero >= 15f && on.Db >= -23f && on.Db <= -17f,
                       $"wind {windHow}, sea {surfHow}; mix {on.Db:F1} dB, without {off.Db:F1} and {again.Db:F1} dB, peak {Db(on.Peak):F1} dBFS");
            const string alone = "next B the sea alone, under another wind: 10 dB over without, and quieter";
            if (!metered || ducked.Windows == 0 || !surf) Skip(alone, metered ? "the sea loop did not play" : "the mix was not metered");
            else Check(alone, ducked.Db - zero >= 10f && ducked.Db < on.Db, $"{ducked.Db:F1} dB; with both {on.Db:F1}, without {zero:F1}");
            float open = on.Power - Mathf.Max(off.Power, again.Power), wet = under.Power - underOff.Power, room = inside.Power - insideOff.Power;
            const string order = "next B the loops add most on deck, less inside, least under water";
            Info($"DATA next B added power: deck {open:E2}, inside {(tunnel ? room.ToString("E2") : "-")}, under water {wet:E2}");
            if (!tunnel) Skip(order, none);
            else if (!metered || inside.Windows == 0 || under.Windows == 0 || open <= 0f) Skip(order, "nothing measured on deck, inside or under water");
            else Check(order, open > room && room > wet, $"{open:E2}, {room:E2}, {wet:E2}");
        }

        // ------------------------------------------------------------------ C

        private Harmony _walkPatch;
        private static float _walk, _heading;

        private static void WalkInput(PlayerCharacterInput __instance)
        {
            if (_walk == 0f) return;
            var input = __instance.GetLatestInput();
            input.vertical = _walk;
            input.yRotationAngle = _heading;
            input.bGameplayCameraExists = true;
            __instance.EnqueueInput(input);
        }

        private bool WalkOn()
        {
            if (_walkPatch != null) return true;
            var patch = ModPatches.Group(this, "test walk " + (++_groups), g => g.Patch(
                g.Method(typeof(PlayerCharacterInput), "HandleInput"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(WalkInput))));
            _walkPatch = patch.Harmony;
            return patch.Active;
        }

        private void WalkOff()
        {
            _walk = 0f;
            _walkPatch?.UnpatchSelf();
            _walkPatch = null;
        }

        // The player's hip and the surface there, one pair a physics step.
        private sealed class Riding
        {
            internal readonly List<double> Hip = new List<double>(), Water = new List<double>();
            internal void Add(Vector3 hip)
            {
                Hip.Add(hip.y);
                Water.Add(Sea.Surface(hip.x, hip.z, Sea.StepTime));
            }
            internal double Near => Hip.Count == 0 ? 0 : (double)Hip.Zip(Water, (a, b) => Math.Abs(a - b) < 1.5).Count(x => x) / Hip.Count;
            internal double Corr
            {
                get
                {
                    if (Hip.Count < 10) return 0;
                    double a = Hip.Average(), b = Water.Average(), both = 0, one = 0, two = 0;
                    for (int i = 0; i < Hip.Count; i++)
                    {
                        both += (Hip[i] - a) * (Water[i] - b);
                        one += (Hip[i] - a) * (Hip[i] - a);
                        two += (Water[i] - b) * (Water[i] - b);
                    }
                    return one * two > 0 ? both / Math.Sqrt(one * two) : 0;
                }
            }
        }

        // Where the player's hip is from a boat's hull, in metres; -1 where the boat isn't held.
        private static double Off(Sailing boat, PlayerCharacter c, out Vector3 nearest)
        {
            nearest = Vector3.zero;
            var held = HeldBoat(boat);
            if (held == null || !held.Body || held.Points == null || !c) return -1;
            var turn = held.Body.rotation;
            var p = Quaternion.Inverse(turn) * (c.GetHipRigidbody().position - held.Body.position);
            nearest = held.Body.position + turn * new Vector3(Mathf.Clamp(p.x, (float)held.Low.X, (float)held.High.X),
                Mathf.Clamp(p.y, (float)held.Low.Y, (float)held.High.Y), Mathf.Clamp(p.z, (float)held.Low.Z, (float)held.High.Z));
            return PeopleRules.OffHull(Of(p), held.Low, held.High);
        }

        // All of the body moved so that the hip is 0.3 m under the surface at a place, going as the water does.
        private static void IntoWater(PlayerCharacter c, float x, float z)
        {
            var sea = WaveField.Shape;
            sea.At(x, z, Sea.StepTime, SeaDepth.At(x, z), null, out var water);
            var by = new Vector3(x, Surface + (float)water.Y - 0.3f, z) - c.GetHipRigidbody().position;
            var flow = new Vector3((float)water.Ux, (float)water.Uy, (float)water.Uz);
            // All of them worked out before any is set: the parts are parent and child.
            var parts = c.GetComponentsInChildren<Rigidbody>().Select(b => (Body: b, At: b.transform.position + by)).ToList();
            foreach (var (body, at) in parts)
            {
                body.transform.position = at;
                body.position = at;
                if (body.isKinematic) continue;
                body.velocity = flow;
                body.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
        }

        private static bool Awake(PlayerCharacter c) => c && !c.IsDead() && c.GetRagdollController().IsActiveRagdoll();

        private static float Level2(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private IEnumerator Overboard(string name, string address)
        {
            string id = "next C " + name;
            yield return Launch(name, address, 0f, 30f, 90f, original: true);
            if (_fleet.Count == 0) { Skip($"{id}: overboard", "not spawned"); yield break; }
            var boat = _fleet[0];
            var ok = new Outcome();
            yield return Board(boat, id, ok);
            if (!ok.Ok) yield break;

            // 1. In the boat.
            boat.Vehicle.GetActionEnterExitInteract().EvacuatePlayer(LocalPc(0));
            float began = Time.time, line = 0f, woke = -1f;
            double most = 0;
            bool down = false, unheld = false;
            while (Time.time - began < 10f)
            {
                yield return new WaitForFixedUpdate();
                var c = Character();
                if (!c) continue;
                Refind(boat);
                double off = Off(boat, c, out _);
                if (Time.time >= line)
                {
                    line = Time.time + 1f;
                    Info($"DATA {id} in the boat at {Time.time - began:F0} s: off the hull {off:F2} m, {SeaPeople.DownLine(Presser)}");
                }
                if (woke >= 0f) continue;
                if (off < 0) unheld = true;
                most = Math.Max(most, off);
                if (!Awake(c)) down = true;
                else if (down) woke = Time.time - began;
                // A second is enough to tell that nobody was knocked out.
                if (!down && Time.time - began > 1f || woke >= 0f) break;
            }
            string lying = $"{id}: who lies in the boat wakes within 6 s";
            if (!down) Skip(lying, "not knocked out by being put out of the seat");
            else if (unheld) Skip(lying, "the boat was not held all along, so where they lay is not known");
            else if (most > 0) Skip(lying, $"fell out by themselves, up to {most:F2} m off the hull; awake after {woke:F1} s");
            else Check(lying, woke >= 0f && woke <= 6f, woke < 0f ? "still down after 10 s" : $"after {woke:F1} s");

            // 2. In the water.
            var player = Living();
            if (!player) { Check($"{id}: the player is alive", false); yield break; }
            player.GetRagdollController().Wakeup(true);
            yield return Wait(1f);
            Refind(boat);
            var held = HeldBoat(boat);
            string knocked = $"{id}: a knocked-out swimmer wakes within 6 s";
            if (held == null || held.Points == null) { Skip(knocked, "the boat is not held"); yield break; }
            player.GetRagdollController().Ragdoll();
            var took = new Outcome();
            yield return Until(() => !player.GetRagdollController().IsActiveRagdoll(), 1f, took);
            if (!took.Ok) { Check(knocked, false, "the ragdoll did not take"); yield break; }
            var beside = held.Body.position + held.Body.rotation * new Vector3((float)held.High.X + 2.5f, 0f, 0f);
            IntoWater(player, beside.x, beside.z);
            began = Time.time;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            var there = new Outcome();
            yield return Until(() => SeaPeople.Floats(Presser), 1f, there);
            double placed = Off(boat, player, out _);
            if (!there.Ok || placed <= 1)
            {
                Check(knocked, false, $"never in the water: off the hull {placed:F2} m, afloat {there.Ok}, {SeaPeople.DownLine(Presser)}");
                yield break;
            }
            var up = new Outcome();
            yield return Until(() => Awake(player), Mathf.Max(0.1f, 6f - (Time.time - began)), up);
            float wakeAfter = Time.time - began;
            Check(knocked, up.Ok, up.Ok ? $"after {wakeAfter:F1} s, {placed:F1} m off the hull" : SeaPeople.DownLine(Presser));
            if (!up.Ok)
            {
                if (player.IsDead()) yield break;
                player.GetRagdollController().Wakeup(true);
                yield return Wait(1f);
            }

            Check($"{id}: the stick patch applies", WalkOn());
            // 3. The stick: across the waves one way, back, and again; the drift falls out of the difference.
            if (name == "motorboat")
            {
                float right = 0f, left = 0f, rightFor = 0f, leftFor = 0f;
                foreach (var (heading, seconds) in new[] { (90f, 4f), (270f, 8f), (90f, 4f) })
                {
                    float start = Time.time;
                    while (Time.time - start < seconds && Living())
                    {
                        _heading = heading;
                        _walk = 1f;
                        yield return new WaitForFixedUpdate();
                        var c = Living();
                        if (!Awake(c) || !SeaPeople.Floats(Presser)) continue;
                        float speed = c.GetHipRigidbody().velocity.x * Time.fixedDeltaTime;
                        if (heading == 90f) { right += speed; rightFor += Time.fixedDeltaTime; }
                        else { left += speed; leftFor += Time.fixedDeltaTime; }
                    }
                }
                _walk = 0f;
                const string stick = "next C motorboat: the stick moves a swimmer by at least 1 m/s";
                if (rightFor < 4f || leftFor < 4f) Skip(stick, $"awake and afloat only {rightFor:F1} s one way and {leftFor:F1} s the other, of 8");
                else
                {
                    float by = (right / rightFor - left / leftFor) * 0.5f;
                    Check(stick, by >= 1f, $"{by:F2} m/s; {right / rightFor:F2} and {left / leftFor:F2} over {rightFor:F1} and {leftFor:F1} s");
                }
            }

            // 4. Back: at the hull until the button shows, then the interact key's own path.
            string back = $"{id}: back aboard by Climb aboard";
            if (!Living()) { Check(back, false, "the player died"); yield break; }
            began = Time.time;
            float swum = 0f;
            double farthest = 0;
            bool offered = false;
            var last = Character().GetHipRigidbody().position;
            while (Time.time - began < 25f && Living())
            {
                Refind(boat);
                var c = Character();
                double off = Off(boat, c, out var nearest);
                farthest = Math.Max(farthest, off);
                var button = SeaClimb.Of(Presser);
                _climbSeen |= button != null;
                if (button != null && button.IsTargetedBy(Presser)) { offered = true; break; }
                var at = c.GetHipRigidbody().position;
                swum += Level2(at - last);
                last = at;
                if (off >= 0)
                {
                    var to = nearest - at;
                    _heading = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    _walk = 1f;
                }
                yield return new WaitForFixedUpdate();
            }
            _walk = 0f;
            float toButton = Time.time - began;
            double shown = Off(boat, Character(), out _);
            Info($"DATA {id}: woke after {wakeAfter:F1} s, swam {swum:F1} m in {toButton:F1} s, button {(offered ? "shown" : "never shown")} "
                 + $"{shown:F2} m off the hull, at most {Math.Max(farthest, placed):F1} m off before; {SeaPeople.DownLine(Presser)}");
            if (!offered) { Check(back, false, $"Climb aboard never offered in {toButton:F0} s, {shown:F2} m off the hull"); yield break; }
            bool pressed = Edition.PressInteract(LocalPc(0).GetPlayerControllerInteractor());
            float press = Time.time;
            var seated = new Outcome();
            PlayerVehicle SeatedIn()
            {
                var interactor = LocalPc(0).GetPlayerControllerInteractor();
                var seat = interactor ? ModInterop.As<ActionEnterExitInteract>(interactor.GetEnteredAction()) : null;
                return seat ? seat.GetComponentInParent<PlayerVehicle>() : null;
            }
            // The game may swap the boat for a copy of its own as the player gets in.
            bool In()
            {
                var vehicle = Presser.IsSeated == true ? SeatedIn() : null;
                return vehicle && vehicle.GetAssetId().ToString() == boat.Asset;
            }
            yield return Until(In, 3f, seated);
            if (seated.Ok) boat.Vehicle = SeatedIn();
            Check(back, pressed && seated.Ok, $"pressed {pressed}, seated {seated.Ok} after {Time.time - press:F1} s; {farthest:F1} m off before the swim back, {placed:F1} m at the start");
            if (seated.Ok)
            {
                boat.Vehicle.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Wait(2f);
            }
        }

        // ------------------------------------------------------------------ D

        private IEnumerator NewPartsCost()
        {
            yield return Launch("motorboat", MotorBoat, 0f, 30f, 90f);
            if (_fleet.Count == 0) { Skip("next D frame time", "no boat was spawned"); yield break; }
            var boat = _fleet[0];
            float x = boat.From.x, z = boat.From.z - 8f;
            var balls = new List<Tracked>();
            foreach (var (name, address, side) in new[] { ("beach ball", BeachBall, 3f), ("large ball", LargeBall, -3f) })
                yield return Spawn(address, new Vector3(x + side, Surface + (float)WaveField.Height(x + side, z, Sea.StepTime) + 1f, z), balls, name, asSceneObject: false);
            var eye = Deck + Vector3.up * 3f;
            yield return Pin(eye, new Vector3(x, Surface, z));
            // After the two pairs, each part alone, to tell which one a difference comes from.
            var alone = new[] { "swim", "sound", "anchor" };
            var medians = new double[4 + alone.Length];
            var p95 = new double[4 + alone.Length];
            var times = new List<float>();
            string missing = null;
            Uncap(true);
            try
            {
                for (int i = 0; i < medians.Length; i++)
                {
                    bool parts = i < 4 && i % 2 == 1;
                    string one = i < 4 ? null : alone[i - 4];
                    Tuning.WaveSwim = parts || one == "swim" ? 1 : 0;
                    Tuning.WaveSound = parts || one == "sound" ? 1 : 0;
                    Tuning.WaveAnchor = parts || one == "anchor" ? 1 : 0;
                    var c = Living();
                    if (!c) { missing = "the player died"; break; }
                    c.GetRagdollController().Wakeup(true);
                    SetBack(boat);
                    IntoWater(c, x, z);
                    for (float t = 0f; t < 3f; t += Time.unscaledDeltaTime)
                    {
                        Breathe();
                        yield return null;
                    }
                    Refind(boat);
                    ResetCost();
                    double things = SeaThings.StepMs;
                    int thingSteps = SeaThings.Steps;
                    times.Clear();
                    float until = Time.realtimeSinceStartup + 9f;
                    while (Time.realtimeSinceStartup < until)
                    {
                        Breathe();
                        yield return null;
                        times.Add(Time.unscaledDeltaTime * 1000f);
                    }
                    times.Sort();
                    medians[i] = times[times.Count / 2];
                    p95[i] = times[(int)(0.95 * (times.Count - 1))];
                    int steps = WaveBoats.Steps - _stepsWas, ran = SeaThings.Steps - thingSteps;
                    double boats = steps > 0 ? (WaveBoats.StepMs - _boatsWas) / steps : 0, loose = ran > 0 ? (SeaThings.StepMs - things) / ran : 0;
                    Info($"DATA next D {(one != null ? "only " + one : parts ? "B, the new parts on" : "A, off")}: frame median {medians[i]:F2} ms, p95 {p95[i]:F2} ms, {times.Count} frames; "
                         + $"boats {boats:F3} ms a step, loose things {loose:F3} ms a step ({SeaThings.Count} held), {SeaPeople.Count} afloat, {WaveBoats.AtAnchor} at anchor");
                    if (parts && (SeaPeople.Count == 0 || SeaThings.Count == 0 || WaveBoats.AtAnchor == 0))
                        missing = $"a part had nothing to work on: {SeaPeople.Count} afloat, {SeaThings.Count} things, {WaveBoats.AtAnchor} at anchor";
                }
            }
            finally
            {
                Uncap(false);
                Tuning.WaveSwim = 1;
                Tuning.WaveSound = 1;
                Tuning.WaveAnchor = 1;
                Unpin();
            }
            const string cost = "next D the new parts cost at most 0.5 ms a frame";
            double off = (medians[0] + medians[2]) / 2, on = (medians[1] + medians[3]) / 2;
            string numbers = $"B {medians[1]:F2} and {medians[3]:F2} ms, A {medians[0]:F2} and {medians[2]:F2} ms, difference {on - off:F2}; "
                             + $"p95 B {p95[1]:F2} and {p95[3]:F2}, A {p95[0]:F2} and {p95[2]:F2}";
            if (missing != null) Skip(cost, missing + "; " + numbers);
            else if (medians.Take(4).Any(m => Math.Abs(m - 16.7) < 0.3 || Math.Abs(m - 8.3) < 0.3)) Skip(cost, "the frame rate is capped: " + numbers);
            else Check(cost, on - off <= 0.5, numbers);
            var player = Living();
            if (player) player.GetRagdollController().Wakeup(true);
        }

        // ------------------------------------------------------------------ E

        private IEnumerator SetOut(List<Sailing> moored, List<(string Name, GameObject Object)> floating)
        {
            // 35 m apart, beside the trial boats' start: an empty boat 150 m from every player is held still and proves nothing.
            foreach (var (name, address, z) in new[] { ("anchored motorboat", MotorBoat, -60f), ("anchored small fishing boat", SmallFishingBoat, -25f),
                                                       (LostAnchor, MotorBoat, 10f) })
            {
                int had = _fleet.Count;
                yield return Launch(name, address, 65f, z, 90f);
                if (_fleet.Count == had) continue;
                moored.Add(_fleet[had]);
                _fleet.RemoveAt(had);
            }
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            Check("next E a second local player", join.Ok, join.Detail);
            if (join.Ok) Info($"DATA next E: joined as local index {Net.LocalPlayers.Last().LocalIndex}");
            var at = new Vector3(OpenSea.x - 80f, 0f, OpenSea.z + 30f);
            at.y = (float)Sea.Surface(at.x, at.z, Sea.StepTime) + 0.5f;
            if (join.Ok)
            {
                Character(1).SetPlayerPositionAndRotation(at, Character(1).GetPlayerRotation(), true);
                floating.Add(("second player", Character(1).gameObject));
            }
            foreach (var (name, address, side) in new[] { ("beach ball", BeachBall, 4f), ("large ball", LargeBall, -4f) })
            {
                var made = new List<Tracked>();
                yield return Spawn(address, at + new Vector3(side, 1f, 0f), made, name, asSceneObject: false);
                if (made.Count > 0) floating.Add((name, made[0].Original.gameObject));
            }
        }

        private IEnumerator Anchored(List<Sailing> moored)
        {
            var from = new Vector3[moored.Count];
            var farthest = new float[moored.Count];
            var after = new float[moored.Count];
            var roll = new float[moored.Count];
            var samples = new int[moored.Count];
            var halted = new int[moored.Count];
            var looks = new int[moored.Count];
            var stopped = new bool[moored.Count];
            for (int i = 0; i < moored.Count; i++) from[i] = moored[i].Vehicle ? moored[i].Vehicle.transform.position : moored[i].From;
            float began = Time.time, line = 0f;
            bool loose = false;
            while (_watching)
            {
                yield return new WaitForSeconds(0.5f);
                if (!loose && Time.time - began >= _anchorsOffAt)
                {
                    loose = true;
                    Tuning.WaveAnchor = 0;
                    Info($"DATA next E anchors off after {Time.time - began:F0} s");
                }
                bool due = Time.time >= line;
                if (due) line = Time.time + 10f;
                for (int i = 0; i < moored.Count; i++)
                {
                    Refind(moored[i]);
                    var v = moored[i].Vehicle;
                    if (!v) continue;
                    moored[i].Last = v.transform.position;
                    float far = Level2(v.transform.position - from[i]);
                    var held = HeldBoat(moored[i]);
                    bool still = held != null && held.Moored;
                    if (loose)
                    {
                        // Judged up to the first look at which it is held still.
                        stopped[i] |= still;
                        if (!stopped[i]) after[i] = Mathf.Max(after[i], far);
                    }
                    else
                    {
                        looks[i]++;
                        if (still) halted[i]++;
                        farthest[i] = Mathf.Max(farthest[i], far);
                        roll[i] = Mathf.Max(roll[i], Mathf.Abs(Roll(moored[i])));
                        samples[i]++;
                    }
                    if (due) Info($"DATA next E {moored[i].Name}: {far:F0} m from the start, roll {Roll(moored[i]):F0}, {(held != null ? held.Mooring.State.ToString() : "not held")}{(still ? ", held still" : "")}");
                }
            }
            for (int i = 0; i < moored.Count; i++)
            {
                Info($"DATA next E {moored[i].Name}: {farthest[i]:F0} m at anchor, {after[i]:F0} m once anchors were off, most roll {roll[i]:F0}, "
                     + $"{halted[i]} of {looks[i]} looks at anchor held still");
                if (moored[i].Name == LostAnchor) continue;
                string name = $"next E {moored[i].Name}: at anchor under 60 m from the start, still rocking";
                if (samples[i] < 100) Skip(name, $"{samples[i]} looks");
                else if (halted[i] * 10 > looks[i]) Skip(name, $"held still as too far in {halted[i]} of {looks[i]} looks");
                else Check(name, farthest[i] < 60f && roll[i] > 5f, $"{farthest[i]:F0} m, roll {roll[i]:F0}");
            }
            const string drifts = "next E without its anchor a boat drifts off";
            int lost = moored.FindIndex(b => b.Name == LostAnchor);
            if (lost < 0 || !loose || samples[lost] == 0) Skip(drifts, loose ? "the third boat was not there" : "anchors were never off");
            else if (after[lost] > farthest[lost] + 10f) Check(drifts, true, $"{farthest[lost]:F0} m with, {after[lost]:F0} m without");
            else if (stopped[lost]) Skip(drifts, $"held still before it got that far: {farthest[lost]:F0} m with, {after[lost]:F0} m without");
            else Check(drifts, false, $"{farthest[lost]:F0} m with, {after[lost]:F0} m without");
        }

        private static void PutAt(PlayerCharacter c, float x, float z) =>
            c.SetPlayerPositionAndRotation(new Vector3(x, (float)Sea.Surface(x, z, Sea.StepTime) + 0.5f, z), c.GetPlayerRotation(), true);

        private IEnumerator Afloat(List<Sailing> moored, List<(string Name, GameObject Object)> floating)
        {
            var riding = floating.Select(_ => new Riding()).ToList();
            var from = new Vector3[floating.Count];
            var at = new Vector3[floating.Count];
            var under = new float[floating.Count];
            var longest = new float[floating.Count];
            bool died = false, started = false;
            var names = new HashSet<string>();
            float began = Time.time, line = Time.time + 10f, settled = 0f;
            int trial = _trial;
            var second = floating.FindIndex(f => f.Name == "second player");
            // The window of the loose things is measured out even if the trials end first.
            while (_watching || Time.time - began < ThingsWindow)
            {
                yield return new WaitForFixedUpdate();
                bool window = Time.time - began < ThingsWindow;
                bool due = Time.time >= line;
                if (due) line = Time.time + 15f;
                foreach (var thing in SeaThings.All)
                    if (thing.Object && names.Add(thing.Object.name)) Info($"DATA next E floating on our water: {thing.Object.name}");
                var other = second >= 0 ? Character(1) : null;
                if (window && other && !other.IsDead())
                {
                    var balls = floating.Where((f, i) => i != second && f.Object).Select(f => f.Object.GetComponentInChildren<Rigidbody>())
                        .Where(b => b).Select(b => b.position).ToList();
                    var hip = other.GetHipRigidbody().position;
                    if (balls.Count > 0 && balls.All(b => Vector3.Distance(b, hip) > 25f))
                    {
                        // Beside one ball: the middle of two that drifted apart can be over 25 m from both, every step again.
                        PutAt(other, balls[0].x, balls[0].z + 6f);
                        settled = Time.time + 1f;
                        Info($"DATA next E: the second player put back by the balls at {Time.time - began:F0} s");
                    }
                }
                if (!window && trial != _trial && other && !other.IsDead())
                {
                    trial = _trial;
                    var beside = moored.FirstOrDefault(b => b.Vehicle);
                    if (beside != null)
                    {
                        var to = beside.Vehicle.transform.position;
                        PutAt(other, to.x, to.z + 10f);
                        settled = Time.time + 1f;
                        Info($"DATA next E: the second player put back beside the {beside.Name} at trial {_trial}");
                    }
                }
                for (int i = 0; i < floating.Count; i++)
                {
                    bool player = i == second;
                    PlayerCharacter c = null;
                    Rigidbody body = null;
                    if (player)
                    {
                        c = Character(1);
                        if (!c) continue;
                        if (c.IsDead()) { died = true; continue; }
                        at[i] = c.GetHipRigidbody().position;
                        var head = c.GetPlayerCharacterMovement().head.transform.position;
                        under[i] = Sea.Surface(head.x, head.z, Sea.StepTime) - head.y > 1 ? under[i] + Time.fixedDeltaTime : 0f;
                        longest[i] = Mathf.Max(longest[i], under[i]);
                    }
                    else
                    {
                        if (!window) continue;
                        body = floating[i].Object ? floating[i].Object.GetComponentInChildren<Rigidbody>() : null;
                        if (!body) continue;
                        at[i] = body.position;
                    }
                    if (!started) from[i] = at[i];
                    // A thing out of reach of every player is let go by design; the margin covers the time between scans.
                    if (player ? Time.time >= settled : WaveBoats.Players.Any(p => Vector3.Distance(at[i], p.Item4) < ThingRules.Reach - 5f))
                        riding[i].Add(at[i]);
                    if (!due) continue;
                    float nearest = WaveBoats.Players.Select(p => Vector3.Distance(at[i], p.Item4)).DefaultIfEmpty(-1f).Min();
                    string how = player ? $"under {longest[i]:F1} s at most"
                        : $"{nearest:F0} m from the nearest player, {(SeaThings.All.Any(t => t.Body == body) ? "held" : "not held")} by the sea";
                    Info($"DATA next E {floating[i].Name}: at {at[i]}, {Level2(at[i] - from[i]):F0} m from the start, {how}");
                }
                started = true;
            }
            int wanted = Mathf.RoundToInt(60f / Time.fixedDeltaTime);
            for (int i = 0; i < floating.Count; i++)
            {
                string name = $"next E the {floating[i].Name} rides our surface";
                Info($"DATA next E {floating[i].Name}: correlation {riding[i].Corr:F2}, within 1.5 m {100 * riding[i].Near:F0} %, {riding[i].Hip.Count} steps, "
                     + $"{Level2(at[i] - from[i]):F0} m from the start, over 1 m under {longest[i]:F1} s at most");
                if (riding[i].Hip.Count < wanted) Skip(name, $"{riding[i].Hip.Count} steps of {wanted}");
                else Check(name, riding[i].Near >= 0.5, $"within 1.5 m {100 * riding[i].Near:F0} % of {riding[i].Hip.Count} steps, correlation {riding[i].Corr:F2}");
            }
            Info($"DATA next E the second player drowned: {died}");
        }

        // ------------------------------------------------------------------ F

        private IEnumerator Tipping()
        {
            const string name = "next F the motorboat in 12 m waves: over at least once and not in all five trials";
            yield return AtHeight("next F", High);
            yield return Launch("motorboat", MotorBoat, 0f, 30f, 90f, original: true);
            if (_fleet.Count == 0) { Skip(name, "not spawned"); yield break; }
            var boat = _fleet[0];
            var ok = new Outcome();
            yield return Aboard(boat, "next F", ok);
            if (!ok.Ok) yield break;
            var start = boat.From;
            var upWave = start - new Vector3(0f, 0f, UpWave);
            float far = MostRun;
            for (float z = 0f; z <= UpWave + MostRun; z += 5f)
                if (Sea.Depth(upWave.x, upWave.z + z) <= 12)
                {
                    Info($"DATA next F: only {Sea.Depth(upWave.x, upWave.z + z):F1} m deep, the stopped trials start where the boat was launched");
                    upWave = start;
                    far = 0f;
                    break;
                }
            int counted = 0, over = 0;
            var lines = new List<string>();
            int number = 0;
            foreach (var (steered, i) in new[] { (false, 1), (false, 2), (true, 1), (true, 2), (true, 3) })
            {
                string id = $"{(steered ? "held" : "side")}-motorboat-{i}";
                float elapsed = Time.time - _wavesBegan;
                number++;
                // Behind: stopped trial 2 goes first, then steered trial 3; the end and the save check stay.
                if (!steered && i == 2 && elapsed + 4 * (Trial + 15f) + EndWork > NextMost || steered && i == 3 && elapsed + Trial + 15f + EndWork > NextMost)
                {
                    Info($"DATA next F: {id} cut, {elapsed:F0} s into the run");
                    continue;
                }
                _trial = number;
                _throttle = _rudder = 0f;
                boat.From = steered ? start : upWave;
                boat.Facing = Quaternion.Euler(0f, 90f, 0f);
                Refind(boat);
                if (!boat.Vehicle) break;
                SetBack(boat);
                yield return Aboard(boat, "next F", ok);
                if (!ok.Ok) break;
                yield return CalmStart(boat, id);
                var placed = new Outcome();
                yield return Place(boat, id, placed);
                if (!placed.Ok) { Info($"DATA {id}: not placed, the trial is dropped"); continue; }
                var trial = new Stretch { Far = steered ? 0f : far };
                _throttle = steered ? 0.5f : 0f;
                yield return Run(boat, id, Trial, steered, trial, 90f);
                _throttle = _rudder = 0f;
                bool went = trial.OverAt >= 0f;
                string why = went && trial.OverAt < Early ? "over at once" : went && !trial.HitBefore ? "over with no wave's hit in the 3 s before"
                             : trial.Samples == 0 ? "not held" : null;
                lines.Add($"{id} {(went ? $"over at {trial.OverAt:F0} s" : "not over")}, most tilt {trial.Tilt:F0}{(why != null ? $" (not counted: {why})" : "")}");
                if (why != null) continue;
                counted++;
                if (went) over++;
            }
            boat.From = start;
            string numbers = $"over in {over} of {counted}: {string.Join("; ", lines)}";
            Info($"DATA next F {numbers}");
            // With fewer than five counted, one that went over and one that did not still settle it.
            if (over >= 1 && over < counted && over < 5) Check(name, true, numbers);
            else if (counted >= 5) Check(name, false, numbers);
            else Skip(name, $"only {counted} trials counted; {numbers}");
        }

        // ------------------------------------------------------------------ G

        private IEnumerator NextPictures(List<Sailing> moored)
        {
            yield return ClearTipped();
            if (LocalPcs().Count > 1 && Character(1) && !Character(1).IsDead())
            {
                var at = Character(1).GetPlayerPosition();
                yield return Pin(at + new Vector3(4f, 3f, -4f), at);
                yield return Shot("next-floating-player");
            }
            else Skip("next G picture of a floating player", "no living second player");
            var boat = moored.FirstOrDefault(b => b.Vehicle && HeldBoat(b) != null);
            var drifted = boat == null ? moored.FirstOrDefault(b => b.Vehicle) : null;
            var who = LocalPcs().Count > 1 && Character(1) && !Character(1).IsDead() ? Character(1) : Character(0);
            if (drifted != null && who)
            {
                // With the anchors off the boats drift out of every player's reach: go to one.
                var to = drifted.Vehicle.transform.position;
                PutAt(who, to.x, to.z + 10f);
                var near = new Outcome();
                yield return Until(() => HeldBoat(drifted) != null, 15f, near);
                if (near.Ok) boat = drifted;
            }
            if (boat == null) { Skip("next G pictures of an anchored boat and the pale area", "no held boat"); Unpin(); yield break; }
            var middle = boat.Vehicle.transform.position;
            yield return Pin(middle + new Vector3(10f, 6f, -10f), middle);
            yield return Shot("next-anchored-boat");

            // The pale area by a buried bow: the same moment with the boat and without it.
            var held = HeldBoat(boat);
            Vector3 Bow() => held.Body.position + held.Body.rotation * new Vector3((float)held.Bow.X, (float)held.Bow.Y, (float)held.Bow.Z);
            float Over(Vector3 p) => (float)Sea.Surface(p.x, p.z, Sea.PictureTime) - p.y;
            var deep = new Outcome();
            yield return Until(() => held.Body && Over(Bow()) > 0.5f, 20f, deep);
            if (!deep.Ok) { Skip("next G pictures of the pale area", "the bow was in no crest in 20 s"); Unpin(); yield break; }
            var bow = Bow();
            var eye = bow + held.Body.transform.right * 9f;
            eye.y = bow.y + Over(bow) + 1.5f;
            yield return Pin(eye, bow);
            var renderers = boat.Vehicle.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToList();
            var vehicle = held.Vehicle;
            _timeScale = Time.timeScale;
            Time.timeScale = 0f;
            try
            {
                Info($"DATA next G pale area: the bow {Over(Bow()):F2} m under the surface at the picture");
                yield return Frames(3);
                yield return Shot("next-pale-with-boat");
                foreach (var r in renderers) r.enabled = false;
                // The lids are drawn over held boats that have a vehicle; no physics step runs while the clock stands.
                held.Vehicle = null;
                yield return Frames(3);
                yield return Shot("next-pale-without-boat");
            }
            finally
            {
                held.Vehicle = vehicle;
                foreach (var r in renderers)
                    if (r) r.enabled = true;
                Time.timeScale = _timeScale;
                _timeScale = 0f;
                Unpin();
            }
        }

        // The tipping boat and its driver out of the way of the pictures.
        private IEnumerator ClearTipped()
        {
            yield return ClearFleet();
            Unpin();
        }

        private IEnumerator Sinks()
        {
            Tuning.WaveSwim = 0;
            const string name = "next G waveswim 0: who is in the water sinks as in the game";
            if (LocalPcs().Count < 2 || !Character(1)) { Skip(name, "no second player"); yield break; }
            yield return Until(() => Character(1) && !Character(1).IsDead(), 20f);
            if (Character(1).IsDead()) { Skip(name, "the second player stays dead"); yield break; }
            var at = new Vector3(OpenSea.x - 40f, 0f, OpenSea.z + 30f);
            at.y = (float)Sea.Surface(at.x, at.z, Sea.StepTime);
            Character(1).SetPlayerPositionAndRotation(at, Character(1).GetPlayerRotation(), true);
            float began = Time.time;
            double deepest = 0;
            bool died = false;
            while (Time.time - began < 20f && !died)
            {
                yield return new WaitForFixedUpdate();
                var c = Character(1);
                if (!c) continue;
                var hip = c.GetHipRigidbody().position;
                deepest = Math.Max(deepest, Sea.Surface(hip.x, hip.z, Sea.StepTime) - hip.y);
                died = c.IsDead();
            }
            Check(name, died || deepest > 2, $"died {died}, {deepest:F1} m under at most, {SeaPeople.Count} held afloat");
            Tuning.WaveSwim = 1;
        }

        private IEnumerator ModOff()
        {
            Settings.Active.Value = false;
            var flat = new Outcome();
            yield return Until(() => Sea.Height == 0 && WaveBoats.Count == 0, 45f, flat);
            yield return Wait(2f);
            Check("next G mod off: the sea is flat, boats, people and things are let go",
                  flat.Ok && WaveBoats.Count == 0 && SeaPeople.Count == 0 && SeaThings.Count == 0 && FloatsOnOurs() == 0,
                  $"H {Sea.Height:F2}, {WaveBoats.Count} boats, {SeaPeople.Count} people, {SeaThings.Count} things, {FloatsOnOurs()} floats");
            Check("next G mod off: the sound has stopped", !StormSound.WindRuns && !StormSound.SurfRuns, $"wind {StormSound.WindRuns}, sea {StormSound.SurfRuns}");
            if (!_climbSeen) Skip("next G mod off: no climb aboard object is left", "none was made in this run");
            else Check("next G mod off: no climb aboard object is left", !GameObject.Find(Climb));
            Info($"DATA next G {StormSound.Splashes} crest splashes and {StormSound.BoatSplashes} against boats in the run");
        }
    }
}
