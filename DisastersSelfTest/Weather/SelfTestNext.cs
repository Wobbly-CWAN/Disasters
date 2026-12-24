// Only = next, about 13 minutes: the storm sea's sound (N1), people overboard (N2), the motorboat's tipping rate (R13) with
// three anchored boats (N3) and a second player and two balls afloat (N4) beside it, then floating and the mod switched off.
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
        private const float NextMost = 14f * 60f, AnchoredFor = 6f * 60f;

        private float _stormEnd;
        private int _trial;
        private bool _watching;

        private bool NextOnly => (_only?.Value ?? "").Split(',').Any(s => s.Trim() == "next");

        private IEnumerator NextRun(Weathers w)
        {
            _wavesMost = NextMost + 90f;
            Tuning.WaveSwim = 1;
            Tuning.WaveSound = 1;
            Tuning.WaveAnchor = 1;
            var copies = new Dictionary<string, string>();
            yield return Guard("next save before", SaveBefore(copies), 90f);
            yield return OnDeck();
            yield return StormSky(w, new Outcome());
            yield return AtHeight("next", High);
            if (!NoWaveTime("next N1 sound", 70f)) yield return Guard("next N1 sound", SoundSection(), 140f);
            yield return ClearFleet();
            Settings.Active.Value = true;
            foreach (var (name, address) in new[] { ("motorboat", MotorBoat), ("small fishing boat", SmallFishingBoat) })
            {
                if (!NoWaveTime($"next N2 overboard from the {name}", 100f))
                    yield return Guard($"next N2 overboard from the {name}", Overboard(name, address), 200f);
                WalkOff();
                yield return ClearFleet();
            }
            // Lightning can knock a driver out.
            w.Set(w.Calm, 1800f);
            Tuning.WaveNow = 2;
            var moored = new List<Sailing>();
            var floating = new List<(string Name, GameObject Object)>();
            yield return Guard("next N3 and N4 set out", SetOut(moored, floating), 120f);
            _watching = true;
            var anchored = StartCoroutine(Anchored(moored));
            var afloat = StartCoroutine(Afloat(floating));
            _stormEnd = _wavesBegan + NextMost - 60f;
            yield return Guard("next R13 the motorboat in the storm", Storm("R13", "motorboat", MotorBoat, true, 8, 55f, 0f), 800f);
            _stormEnd = 0f;
            _watching = false;
            yield return anchored;
            yield return afloat;
            yield return Guard("next pictures", NextPictures(moored), 60f);
            Tuning.WaveAnchor = 1;
            yield return Guard("next floating off", Sinks(), 60f);
            yield return Guard("next mod off", ModOff(), 90f);
            yield return DropJoinedPlayers();
            foreach (var boat in moored) _fleet.Add(boat);
            yield return ClearFleet();
            yield return Guard("next save after", SaveAfter(copies), 90f);
            Settings.Active.Value = true;
            yield return Home();
            Unpin();
            BoatHitsOff();
            GuardOff();
            UnhookLog();
            Overall();
            Check("next no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            Info($"DATA next: the run took {Time.time - _wavesBegan:F0} s; {Sea.Line()}");
        }

        // ------------------------------------------------------------------ N1

        // Our two loops' own level and the whole mix, over 5 s after the camera has been there for 3.
        private IEnumerator Heard(string what, Vector3 eye, float[] into, float otherWind = 0f)
        {
            yield return Pin(eye, eye + Vector3.forward * 40f);
            for (float t = 0f; t < 3f; t += Time.unscaledDeltaTime)
            {
                if (otherWind > 0f) ModSea_OtherWind(otherWind);
                yield return null;
            }
            float wind = 0f, surf = 0f, master = 0f;
            int windSamples = 0, surfSamples = 0, samples = 0;
            for (float t = 0f; t < 5f; t += Time.unscaledDeltaTime)
            {
                if (otherWind > 0f) ModSea_OtherWind(otherWind);
                yield return null;
                float one = Level(StormSound.WindLoop), two = Level(StormSound.SurfLoop);
                if (one >= 0f) { wind += one * one; windSamples++; }
                if (two >= 0f) { surf += two * two; surfSamples++; }
                if (MasterLevels(out float total, out _, out _, out _)) { master += total * total; samples++; }
            }
            into[0] = windSamples > 0 ? Mathf.Sqrt(wind / windSamples) : -1f;
            into[1] = surfSamples > 0 ? Mathf.Sqrt(surf / surfSamples) : -1f;
            into[2] = samples > 0 ? Mathf.Sqrt(master / samples) : -1f;
            Info($"DATA N1 {what}: wind {Db(into[0]):F1} dB (volume {StormSound.Wind:F2}), sea {Db(into[1]):F1} dB (volume {StormSound.Surf:F2}), "
                 + $"mix {Db(into[2]):F1} dB, eye {eye}");
        }

        private static void ModSea_OtherWind(float share) => Disasters.Weather.ModSea.OtherWind(share);

        private IEnumerator SoundSection()
        {
            var deck = Deck + Vector3.up * 3f;
            float[] off = new float[3], on = new float[3], ducked = new float[3], inside = new float[3], under = new float[3];
            Tuning.WaveSound = 0;
            yield return Heard("on deck, wavesound 0", deck, off);
            Tuning.WaveSound = 1;
            yield return Heard("on deck", deck, on);
            if (on[0] < 0f || on[1] < 0f) Check("N1 both loops play", false, $"wind runs {StormSound.WindRuns}, sea {StormSound.SurfRuns}");
            else Check("N1 both loops play", on[0] > 1e-4f && on[1] > 1e-4f, $"wind {Db(on[0]):F1} dB, sea {Db(on[1]):F1} dB; mix {Db(off[2]):F1} to {Db(on[2]):F1} dB");
            yield return Heard("on deck, another wind", deck, ducked, 1f);
            if (on[0] <= 0f) Skip("N1 our wind gives way to another", "no wind measured");
            else Check("N1 our wind gives way to another", ducked[0] < 0.5f * on[0], $"{Db(on[0]):F1} to {Db(ducked[0]):F1} dB");
            yield return Heard("under water", new Vector3(deck.x, (float)Sea.Level - 14f, deck.z), under);

            var boxes = UnityEngine.Object.FindObjectsOfType<TunnelTrigger>().SelectMany(t => t.GetComponentsInChildren<Collider>())
                .Select(c => c.bounds).Where(b => b.size != Vector3.zero).ToList();
            if (boxes.Count > 0) yield return Heard("inside a tunnel", boxes[0].center, inside);
            else inside[0] = inside[1] = -1f;
            float open = on[0] + on[1], room = inside[0] + inside[1], wet = under[0] + under[1];
            if (open <= 0f) Skip("N1 quieter inside, and quieter still under water", "nothing measured on deck");
            else if (room < 0f)
            {
                Skip("N1 quieter inside than on deck", "no tunnel loaded");
                Check("N1 quieter under water than on deck", wet < open, $"{open:F4} and {wet:F4}");
            }
            else Check("N1 quieter inside, and quieter still under water", open > room && room > wet, $"{open:F4}, {room:F4}, {wet:F4}");
        }

        // ------------------------------------------------------------------ N2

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

        // The game's button reaches a seat within 1 m of the player.
        private static bool Reaches(PlayerVehicle vehicle, Vector3 from) =>
            Physics.OverlapSphere(from, 1f, ~0, QueryTriggerInteraction.Collide)
                .Any(c => c.GetComponentInParent<ActionEnterExitInteract>() && c.GetComponentInParent<PlayerVehicle>() == vehicle);

        private IEnumerator Overboard(string name, string address)
        {
            string id = "N2 " + name;
            yield return Launch(name, address, 0f, 30f, 90f, original: true);
            if (_fleet.Count == 0) { Skip($"{id} overboard", "not spawned"); yield break; }
            var boat = _fleet[0];
            var ok = new Outcome();
            yield return Board(boat, id, ok);
            if (!ok.Ok) yield break;
            boat.Vehicle.GetActionEnterExitInteract().EvacuatePlayer(LocalPc(0));
            var riding = new Riding();
            float began = Time.time, woke = -1f;
            bool adrift = false, died = false;
            while (Time.time - began < 40f)
            {
                yield return new WaitForFixedUpdate();
                var c = Character();
                if (!c) continue;
                died |= c.IsDead();
                Refind(boat);
                var held = HeldBoat(boat);
                adrift |= held != null && held.Mooring.State == Anchor.Adrift;
                var ragdoll = c.GetRagdollController();
                if (woke < 0f && Time.time - began > 0.5f && ragdoll.IsActiveRagdoll()) woke = Time.time - began;
                if (Time.time - began > 3f && !c.IsDead()) riding.Add(c.GetHipRigidbody().position);
            }
            Check($"{id}: who is thrown out leaves it adrift", adrift);
            Check($"{id}: awake within 5 s", woke >= 0f && woke <= 5f, $"after {woke:F1} s");
            Check($"{id}: 40 s afloat and not dead", !died);
            if (riding.Hip.Count < 100) Skip($"{id}: the hip rides our surface", $"{riding.Hip.Count} steps alive");
            else Check($"{id}: the hip rides our surface", riding.Corr > 0.9 && riding.Near >= 0.5,
                       $"correlation {riding.Corr:F2}, within 1.5 m {100 * riding.Near:F0} % of the time");
            if (died) { Skip($"{id}: back aboard", "the player died"); yield break; }

            // 10 s of the stick, then on to the boat and the button.
            Check($"{id}: the stick patch applies", WalkOn());
            Refind(boat);
            if (!boat.Vehicle) { Skip($"{id}: back aboard", "the boat is gone"); yield break; }
            var from = Character().GetPlayerPosition();
            float start = Vector3.Distance(from, boat.Vehicle.transform.position), nearest = start, swum = Time.time;
            bool reached = false;
            while (Time.time - swum < 55f && Living())
            {
                Refind(boat);
                if (!boat.Vehicle) break;
                var at = Character().GetHipRigidbody().position;
                var to = boat.Vehicle.transform.position - at;
                _heading = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                _walk = 1f;
                nearest = Mathf.Min(nearest, to.magnitude);
                if (Time.time - swum > 10f && Reaches(boat.Vehicle, at))
                {
                    reached = true;
                    break;
                }
                yield return new WaitForFixedUpdate();
            }
            _walk = 0f;
            Info($"DATA {id}: swam {Time.time - swum:F0} s, from {start:F0} m off to {nearest:F1} m at the nearest, button reaches {reached}");
            var back = new Outcome();
            if (reached && boat.Vehicle)
            {
                boat.Vehicle.GetActionEnterExitInteract().RequestEnter(LocalPc(0));
                yield return Until(() => Presser.IsSeated == true, 8f, back);
            }
            Check($"{id}: swum back and aboard", back.Ok, reached ? "the button was in reach" : $"never within the button's reach, {nearest:F1} m at the nearest");
            if (back.Ok)
            {
                boat.Vehicle.GetActionEnterExitInteract().RequestExit(LocalPc(0));
                yield return Wait(2f);
            }
        }

        // ------------------------------------------------------------------ N3 and N4

        private IEnumerator SetOut(List<Sailing> moored, List<(string Name, GameObject Object)> floating)
        {
            // 35 m apart, beside the trial boats' start: an empty boat 150 m from every player is held still and proves nothing.
            foreach (var (name, address, z) in new[] { ("anchored motorboat", MotorBoat, -60f), ("anchored small fishing boat", SmallFishingBoat, -25f),
                                                       ("motorboat to lose its anchor", MotorBoat, 10f) })
            {
                int had = _fleet.Count;
                yield return Launch(name, address, 65f, z, 90f);
                if (_fleet.Count == had) continue;
                moored.Add(_fleet[had]);
                _fleet.RemoveAt(had);
            }
            var join = new Outcome();
            yield return JoinLocalPlayer(join);
            Check("N4 a second local player", join.Ok, join.Detail);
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
            for (int i = 0; i < moored.Count; i++) from[i] = moored[i].Vehicle ? moored[i].Vehicle.transform.position : moored[i].From;
            float began = Time.time, line = 0f;
            bool loose = false;
            while (_watching)
            {
                yield return new WaitForSeconds(0.5f);
                // The last two trials, or after 6 minutes: anchored long enough, now one without.
                if (!loose && (_trial >= 7 || Time.time - began > AnchoredFor))
                {
                    loose = true;
                    Tuning.WaveAnchor = 0;
                    Info($"DATA N3 anchors off after {Time.time - began:F0} s");
                }
                bool due = Time.time >= line;
                if (due) line = Time.time + 10f;
                for (int i = 0; i < moored.Count; i++)
                {
                    Refind(moored[i]);
                    var v = moored[i].Vehicle;
                    if (!v) continue;
                    moored[i].Last = v.transform.position;
                    var moved = v.transform.position - from[i];
                    float far = new Vector2(moved.x, moved.z).magnitude;
                    var held = HeldBoat(moored[i]);
                    looks[i]++;
                    if (held != null && held.Moored) halted[i]++;
                    if (loose) after[i] = Mathf.Max(after[i], far);
                    else
                    {
                        farthest[i] = Mathf.Max(farthest[i], far);
                        roll[i] = Mathf.Max(roll[i], Mathf.Abs(Roll(moored[i])));
                        samples[i]++;
                    }
                    if (due) Info($"DATA N3 {moored[i].Name}: {far:F0} m from the start, roll {Roll(moored[i]):F0}, {(held != null ? held.Mooring.State.ToString() : "not held")}");
                }
            }
            float anchoredFor = loose ? AnchoredFor : Time.time - began;
            for (int i = 0; i < moored.Count; i++)
            {
                string name = $"N3 {moored[i].Name}: at anchor under 60 m from the start, still rocking";
                Info($"DATA N3 {moored[i].Name}: {farthest[i]:F0} m at anchor, {after[i]:F0} m once anchors were off, most roll {roll[i]:F0}, "
                     + $"{halted[i]} looks held still as too far from everyone, {anchoredFor:F0} s");
                if (samples[i] < 100) Skip(name, $"{samples[i]} looks");
                else if (halted[i] * 10 > looks[i]) Skip(name, $"held still as too far in {halted[i]} of {looks[i]} looks");
                else Check(name, farthest[i] < 60f && roll[i] > 5f, $"{farthest[i]:F0} m, roll {roll[i]:F0}");
            }
            if (moored.Count < 3 || !loose) Skip("N3 without its anchor a boat drifts off", "anchors were never off");
            else if (halted[2] * 10 > looks[2]) Skip("N3 without its anchor a boat drifts off", $"held still as too far in {halted[2]} of {looks[2]} looks");
            else Check("N3 without its anchor a boat drifts off", after[2] > farthest[2] + 10f, $"{farthest[2]:F0} m with, {after[2]:F0} m without");
        }

        private IEnumerator Afloat(List<(string Name, GameObject Object)> floating)
        {
            var riding = floating.Select(_ => new Riding()).ToList();
            var from = new Vector3[floating.Count];
            var at = new Vector3[floating.Count];
            var under = new float[floating.Count];
            var longest = new float[floating.Count];
            bool died = false, started = false;
            var names = new HashSet<string>();
            float line = Time.time + 60f;
            while (_watching)
            {
                yield return new WaitForFixedUpdate();
                bool due = Time.time >= line;
                if (due) line = Time.time + 60f;
                foreach (var thing in SeaThings.All)
                    if (thing.Object && names.Add(thing.Object.name)) Info($"DATA N4 floating on our water: {thing.Object.name}");
                for (int i = 0; i < floating.Count; i++)
                {
                    var c = floating[i].Name == "second player" ? Character(1) : null;
                    if (floating[i].Name == "second player")
                    {
                        if (!c) continue;
                        if (c.IsDead()) { died = true; continue; }
                        at[i] = c.GetHipRigidbody().position;
                        var head = c.GetPlayerCharacterMovement().head.transform.position;
                        under[i] = Sea.Surface(head.x, head.z, Sea.StepTime) - head.y > 1 ? under[i] + Time.fixedDeltaTime : 0f;
                        longest[i] = Mathf.Max(longest[i], under[i]);
                    }
                    else
                    {
                        var body = floating[i].Object ? floating[i].Object.GetComponentInChildren<Rigidbody>() : null;
                        if (!body) continue;
                        at[i] = body.position;
                    }
                    if (!started) from[i] = at[i];
                    // A thing out of reach of every player is let go by design; the margin covers the time between scans.
                    if (c || WaveBoats.Players.Any(p => Vector3.Distance(at[i], p.Item4) < ThingRules.Reach - 5f)) riding[i].Add(at[i]);
                    if (due) Info($"DATA N4 {floating[i].Name}: at {at[i]}, {Vector2.Distance(new Vector2(at[i].x, at[i].z), new Vector2(from[i].x, from[i].z)):F0} m carried, under {longest[i]:F1} s at most");
                }
                started = true;
            }
            for (int i = 0; i < floating.Count; i++)
            {
                string name = $"N4 the {floating[i].Name} rides our surface";
                Info($"DATA N4 {floating[i].Name}: correlation {riding[i].Corr:F2}, within 1.5 m {100 * riding[i].Near:F0} %, "
                     + $"{Vector2.Distance(new Vector2(at[i].x, at[i].z), new Vector2(from[i].x, from[i].z)):F0} m carried, over 1 m under {longest[i]:F1} s at most");
                if (riding[i].Hip.Count < 500) Skip(name, $"{riding[i].Hip.Count} steps");
                else Check(name, riding[i].Near >= 0.5, $"within 1.5 m {100 * riding[i].Near:F0} % of {riding[i].Hip.Count} steps");
            }
            Info($"DATA N4 the second player drowned: {died}");
        }

        // ------------------------------------------------------------------ the end

        private IEnumerator NextPictures(List<Sailing> moored)
        {
            if (LocalPcs().Count > 1 && Character(1) && !Character(1).IsDead())
            {
                var at = Character(1).GetPlayerPosition();
                yield return Pin(at + new Vector3(4f, 3f, -4f), at);
                yield return Shot("next-floating-player");
            }
            else Skip("next picture of a floating player", "no living second player");
            var boat = moored.FirstOrDefault(b => b.Vehicle);
            if (boat != null)
            {
                var at = boat.Vehicle.transform.position;
                yield return Pin(at + new Vector3(10f, 6f, -10f), at);
                yield return Shot("next-anchored-boat");
            }
            else Skip("next picture of an anchored boat", "no boat");
        }

        private IEnumerator Sinks()
        {
            Tuning.WaveSwim = 0;
            const string name = "N5 waveswim 0: who is in the water sinks as in the game";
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
            Check("N5 mod off: the sea is flat, boats, people and things are let go",
                  flat.Ok && WaveBoats.Count == 0 && SeaPeople.Count == 0 && SeaThings.Count == 0 && FloatsOnOurs() == 0,
                  $"H {Sea.Height:F2}, {WaveBoats.Count} boats, {SeaPeople.Count} people, {SeaThings.Count} things, {FloatsOnOurs()} floats");
            Check("N5 mod off: the sound has stopped", !StormSound.WindRuns && !StormSound.SurfRuns, $"wind {StormSound.WindRuns}, sea {StormSound.SurfRuns}");
            Info($"DATA N5 {StormSound.Splashes} crest splashes and {StormSound.BoatSplashes} against boats in the run");
        }
    }
}
