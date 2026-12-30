// The release checks that stay short: one flood with the storm sea (in Mode = compat as K8), and Mode = gpshort for Game
// Pass: the menu's pages, that flood with a swim in it, and a tornado with "No knockouts". Both then run a beach tsunami
// on the southern shore (about 6 minutes more), and the short meltdown check of SelfTestGooShort.cs (about 4 more).
using System;
using System.Collections;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Tsunami;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;
using Sky = Disasters.Storm;
using Settings = Disasters.Settings;
using Tuning = Disasters.Weather.Tuning;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // A beach flood from its button: it rises with the storm's waves, Stop all, and the sea is as before.
        private IEnumerator ShortFlood(string id, bool swim)
        {
            yield return Teleport(City);
            var weather = ReadWeathers();
            Check($"{id} the weathers can be read", weather != null);
            if (weather == null) yield break;
            bool floods = Settings.Floods.Value, off = Sky.Off;
            var size = Settings.FloodSize.Value;
            double time = Tuning.WaveTime;
            int tires = Settings.FloodSwim.Value;
            double now = Tuning.WaveNow;
            PatchGroup keysPatch = null;
            try
            {
                Settings.Floods.Value = true;
                // Never tired: the player stays in the sea for the whole rise, and drowned there before the swim.
                Settings.FloodSwim.Value = 0;
                Settings.FloodSize.Value = FloodSize.Beach;
                Tuning.WaveTime = 10;
                Sky.Off = false;
                weather.Set(weather.Calm, 1800f);
                yield return Wait(2f);
                yield return PressButton(FloodTexts.Button);
                yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
                var run = FloodEvent.Run;
                Check($"{id} the flood is summoned", (run?.Plan as FloodPlan)?.Size == FloodSize.Beach, FloodEvent.LastRefusal ?? (run?.Plan as FloodPlan)?.Size.ToString());
                if (run == null) yield break;
                // In compat a tornado came first; in gpshort the flood is the world's first disaster.
                // A world with no save yet has nothing to copy: the mod's log says so, and copies its first save.
                bool unsaved = BackupRule.NeverSaved(SaveGameManager.InstanceExists ? SaveGameManager.InstanceRaw.GetFullSavePath() : null,
                                                     ModWorld.SaveSlot);
                Check($"{id} the world is backed up once the flood has started", ObjectCatch.BackedUp || unsaved,
                      $"backed up {ObjectCatch.BackedUp}, never saved {unsaved}");
                run.TestWarn = 8;
                run.TestFast = 5;
                var high = new Outcome();
                yield return Until(() => FloodEvent.Run != run || run.Phase >= FloodPhase.High, 150f, high);
                run.TestWarn = run.TestFast = null;
                Check($"{id} the sea rises to the beach's height", high.Ok && ModSea.Level >= 14.5 && ModSea.Level <= 20.4,
                      $"{ModSea.Level:F2} m, peak {run.Plan.Peak:F2}, after {high.Seconds:F0} s");
                var waves = new Outcome();
                yield return Until(() => Sea.Waves && Sea.Height >= 1.0, 40f, waves);
                Check($"{id} the storm raises the sea's waves", waves.Ok, $"waves {Sea.Waves}, height {Sea.Height:F2} m, drawn {Sea.Drawn}");
                // The flood's own waves end as the water reaches its top (FloodPlan.WavesUntil), and the sea is flat 20 s later:
                // the swim is in the same storm held up.
                if (swim) Tuning.WaveNow = 2;
                var eye = new Vector3(600f, 45f, -1180f);
                yield return Teleport(new Vector3(649.6f, (float)ModSea.Level + 1f, -1259.9f));
                yield return F4Shot($"{id}-flood", eye, new Vector3(649.6f, 13f, -1259.9f));

                if (swim)
                {
                    keysPatch = ModPatches.Group(this, "short swim keys " + (++_groups), g =>
                        g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                    Check($"{id} the stick patch applies", keysPatch.Active, keysPatch.Error);
                    var alive = new Outcome();
                    yield return Until(() => Character() && !Character().IsDead(), 30f, alive);
                    Check($"{id} the player is alive for the swim", alive.Ok);
                    var open = new Vector3(OpenSea.x, (float)ModSea.Level, OpenSea.z - 30f);
                    var swimmer = PlayerAt(0);
                    var full = new Outcome();
                    yield return Until(() => Sea.Height >= 11, 40f, full);
                    Check($"{id} the storm's full waves for the swim", full.Ok, $"height {Sea.Height:F2} m");
                    OnTheWave(open);
                    var ahead = new Spell();
                    yield return SwimSpell($"{id} forward", 30f, 1f, ahead);
                    CheckSpell($"{id} 30 s swimming forward in the storm", ahead);
                    Check($"{id} the player floats and swims forward", ahead.Floated * 2 > ahead.Steps && ahead.Speed > 0.5f,
                          $"floats in {ahead.Floated} of {ahead.Steps} steps, {ahead.Speed:F2} m/s, {SeaPeople.DownLine(swimmer)}");
                    Check($"{id} the swim stroke is on", ahead.Weight >= 0.9f, $"weight at most {ahead.Weight:F2}");
                    // Where the first spell left him; put back on the water only if it killed him.
                    if (ahead.Died >= 0)
                    {
                        yield return Until(() => Character() && !Character().IsDead(), 30f, alive);
                        if (alive.Ok) OnTheWave(open);
                    }
                    var idle = new Spell();
                    yield return SwimSpell($"{id} idle", 30f, 0f, idle);
                    CheckSpell($"{id} 30 s doing nothing in the storm", idle);
                    if (idle.Died < 0 && Character() && !Character().IsDead())
                    {
                        KeysOf(0).Stick = 1;
                        yield return SwimFrames($"{id}-swim", 2, true, false, 0f);
                    }
                    KeysOf(0).Stick = 0;
                    yield return Until(() => Character() && !Character().IsDead(), 30f, alive);

                    // Out of the water the pose is dropped: the springs go back, which once ended the sea on Game Pass.
                    yield return Teleport(City);
                    var dropped = new Outcome();
                    yield return Until(() => SwimBody.Of(swimmer) == null, 10f, dropped);
                    var anim = Character().GetComponentInChildren<PlayerCharacterAnimController>(true);
                    var arms = new[]
                    {
                        anim.leftUpperArmAnimTarget, anim.leftLowerArmAnimTarget, anim.rightUpperArmAnimTarget, anim.rightLowerArmAnimTarget,
                    };
                    // Said in the log only where it happens, once: switched off means an error.
                    bool poseOff = (bool)AccessTools.Field(typeof(SwimBody), "_off").GetValue(null);
                    Check($"{id} out of the water the arms' springs are the game's again, and the sea goes on",
                          dropped.Ok && !Sea.Failed && !poseOff && arms.All(a => a.previousSetDrive == a.defaultDrive),
                          $"dropped {dropped.Ok}, waves stopped by an error {Sea.Failed}, pose off {poseOff}, "
                          + string.Join(" ", arms.Select(a => $"{a.previousSetDrive}/{a.defaultDrive}")));

                    yield return UnderACrest(id, open);
                }

                yield return Teleport(City);
                yield return PressButton("Stop all");
                var over = new Outcome();
                yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 120f, over);
                Check($"{id} Stop all ends the flood", over.Ok, $"after {over.Seconds:F0} s, flood {FloodEvent.Live}, raised {Wet.HighWater.On}");
                yield return Wait(3f);
                Check($"{id} the sea is back at its level", Math.Abs(ModSea.Level - 6.5) < 0.05, $"{ModSea.Level:F2} m");
            }
            finally
            {
                if (keysPatch != null)
                {
                    KeysOf(0).Stick = 0;
                    keysPatch.Harmony.UnpatchSelf();
                }
                FloodEvent.Stop(FloodStop.Asked);
                if (Wet.HighWater.On) Wet.HighWater.End(true);
                Settings.Floods.Value = floods;
                Settings.FloodSwim.Value = tires;
                Settings.FloodSize.Value = size;
                Tuning.WaveTime = time;
                Tuning.WaveNow = now;
                Sky.Off = off;
                Time.captureFramerate = 0;
                Unpin();
                ShowUi(true);
            }
        }

        // A beach tsunami from the southern shore: the front reaches the player, the level takes over from it, Stop all, and
        // the sea is as before.
        private IEnumerator ShortTsunami(string id)
        {
            yield return Teleport(City);
            var weather = ReadWeathers();
            Check($"{id} the weathers can be read", weather != null);
            if (weather == null) yield break;
            bool off = Sky.Off;
            int tires = Settings.FloodSwim.Value;
            try
            {
                Settings.FloodSwim.Value = 0;
                Sky.Off = false;
                weather.Set(weather.Calm, 1800f);
                yield return Wait(2f);
                var sand = TsuSand();
                yield return Teleport(sand + Vector3.up);
                var loaded = new Outcome();
                yield return Until(() => Wet.Guard.Loaded(sand), 30f, loaded);
                var alive = new Outcome();
                yield return Until(() => Character() && !Character().IsDead(), 30f, alive);
                Info($"DATA {id} on the sand {sand:F1}: loaded {loaded.Ok}, player at {Character().GetPlayerPosition():F1}");
                bool summoned = FloodEvent.SummonTsunami(Presser, TsunamiSize.Beach, TsuSeed);
                Check($"{id} a beach tsunami is summoned", summoned, FloodEvent.LastRefusal ?? "");
                if (!summoned) yield break;
                yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
                var run = FloodEvent.Run;
                var plan = run?.Plan as TsunamiPlan;
                Check($"{id} the tsunami runs", plan != null && plan.Size == TsunamiSize.Beach, FloodEvent.Debug());
                if (plan == null) yield break;
                bool Over() => FloodEvent.Run != run || run.Stopped != FloodStop.None;
                // Held on the sand until the front has him: left alone he can be somewhere else two minutes later, and the
                // front only reaches who stands in its way.
                uint player = PlayerAt(0).NetworkId;
                bool met = false;
                float began = Time.time, metAt = 0f;
                while (!Over() && Time.time - began < 240f && !(met && (TsunamiFront.Reached(player) || Time.time - metAt > 10f)))
                {
                    var one = Character();
                    if (one && !one.IsDead() && !TsunamiFront.Reached(player))
                        one.SetPlayerPositionAndRotation(sand + Vector3.up * 1.5f, one.GetPlayerRotation(), true);
                    if (!met && run.Phase < FloodPhase.Streets && ModSea.LevelAt(sand.x, sand.z) > sand.y + 0.3)
                    {
                        met = true;
                        metAt = Time.time;
                    }
                    yield return new WaitForFixedUpdate();
                }
                Check($"{id} the front passes the shore", met && !Over(),
                      $"at age {run.Age:F0}, sand {sand.y:F1}, water {ModSea.LevelAt(sand.x, sand.z):F1}, {FloodEvent.Debug()}");
                Check($"{id} the front knocks the player down", TsunamiFront.Reached(player),
                      $"{TsunamiFront.Count} knocked, player at {(Character() ? Character().GetPlayerPosition().ToString("F1") : "none")}");
                yield return F4Shot($"{id}-tsunami", sand + new Vector3(0f, 30f, 60f), sand);
                var high = new Outcome();
                yield return Until(() => Over() || run.Phase >= FloodPhase.High, 300f, high);
                Check($"{id} the hand-over happens", high.Ok && !Over() && Math.Abs(ModSea.Level - plan.Peak) < 0.1,
                      $"at age {run.Age:F0}, {run.Phase}, level {ModSea.Level:F2}, peak {plan.Peak:F2}");
                yield return PressButton("Stop all");
                var over = new Outcome();
                yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 120f, over);
                Check($"{id} Stop all ends the tsunami", over.Ok, $"after {over.Seconds:F0} s, live {FloodEvent.Live}, raised {Wet.HighWater.On}");
                yield return Wait(3f);
                Check($"{id} the sea is back at its level", Math.Abs(ModSea.Level - 6.5) < 0.05 && !ModSea.SurgeLive,
                      $"{ModSea.Level:F2} m, surge {ModSea.SurgeLive}");
                yield return Until(() => Character() && !Character().IsDead(), 60f, alive);
                Check($"{id} the player is alive afterwards", alive.Ok);
            }
            finally
            {
                FloodEvent.Stop(FloodStop.Asked);
                if (Wet.HighWater.On) Wet.HighWater.End(true);
                Settings.FloodSwim.Value = tires;
                Sky.Off = off;
                Unpin();
                ShowUi(true);
            }
        }

        private sealed class Spell
        {
            internal float Seconds, Died = -1f, Speed, Weight, Lowest = 99f, Under, Out = -1f, Trough = 99f, Crest = -99f;
            internal int Steps, Floated;
            internal readonly System.Collections.Generic.List<string> Samples = new System.Collections.Generic.List<string>();
        }

        // Onto the wave as it is this moment: the head 0.3 m out, going as the water does.
        private void OnTheWave(Vector3 at)
        {
            var keys = KeysOf(0);
            keys.Grab = keys.Jump = keys.OneHand = false;
            keys.Stick = 0;
            keys.Heading = 0;
            var character = Character();
            at.y = (float)ModSea.Surface(at.x, at.z);
            character.SetPlayerPositionAndRotation(at, Quaternion.identity, true);
            var head = character.GetPlayerCharacterMovement().head.transform.position;
            var by = new Vector3(at.x - head.x, (float)ModSea.Surface(at.x, at.z) + 0.3f - head.y, at.z - head.z);
            var water = ModSea.Flow(at.x, at.z);
            var flow = new Vector3((float)water.X, (float)water.Y, (float)water.Z);
            // All of them worked out before any is set: the parts are parent and child.
            var parts = character.GetComponentsInChildren<Rigidbody>().Select(b => (Body: b, At: b.transform.position + by)).ToList();
            foreach (var (body, to) in parts)
            {
                body.transform.position = to;
                body.position = to;
                if (body.isKinematic) continue;
                body.velocity = flow;
                body.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            character.GetRagdollController().Wakeup(true);
        }

        // Every physics step looked at, one DATA line a second. Ends early, without throwing, when he dies.
        private IEnumerator SwimSpell(string name, float seconds, float stick, Spell spell, bool untilOut = false)
        {
            var character = Character();
            if (!character || character.IsDead())
            {
                spell.Died = 0;
                yield break;
            }
            KeysOf(0).Stick = stick;
            var player = PlayerAt(0);
            var movement = character.GetPlayerCharacterMovement();
            var from = character.GetHipRigidbody().position;
            float began = Time.fixedTime, under = 0f, next = 0f;
            while (spell.Seconds < seconds)
            {
                yield return new WaitForFixedUpdate();
                spell.Seconds = Time.fixedTime - began;
                bool dead = !character || character.IsDead();
                if (!dead)
                {
                    var head = movement.head.transform.position;
                    var hip = character.GetHipRigidbody().position;
                    float over = head.y - (float)ModSea.Surface(head.x, head.z);
                    spell.Steps++;
                    if (SeaPeople.Floats(player)) spell.Floated++;
                    spell.Weight = Mathf.Max(spell.Weight, (float)SwimBody.Weight(player));
                    spell.Lowest = Mathf.Min(spell.Lowest, over);
                    under = over < -1f ? under + Time.fixedDeltaTime : 0f;
                    spell.Under = Mathf.Max(spell.Under, under);
                    float wave = (float)(ModSea.Surface(head.x, head.z) - ModSea.Level);
                    spell.Trough = Mathf.Min(spell.Trough, wave);
                    spell.Crest = Mathf.Max(spell.Crest, wave);
                    var moved = hip - from;
                    moved.y = 0;
                    spell.Speed = moved.magnitude / Mathf.Max(spell.Seconds, 0.02f);
                    if (spell.Out < 0 && over >= 0) spell.Out = spell.Seconds;
                    if (spell.Seconds >= next || untilOut && spell.Out >= 0)
                    {
                        next += 1f;
                        var line = $"t={spell.Seconds:F1} head {over:F2} hip {hip.y - (float)ModSea.Surface(hip.x, hip.z):F2} "
                                   + $"wave {wave:F2} sea {Sea.Height:F1} headOverLevel {head.y - ModSea.Level:F2} "
                                   + $"weight {SwimBody.Weight(player):F2} floats {SeaPeople.Floats(player)} "
                                   + $"ragdoll {(character.GetRagdollController().IsActiveRagdoll() ? "awake" : "down")} "
                                   + $"drowning {movement.bDrowning}, {SeaPeople.DownLine(player)}";
                        spell.Samples.Add(line);
                        Info($"DATA {name}: {line}");
                    }
                }
                if (dead)
                {
                    spell.Died = spell.Seconds;
                    Info($"DATA {name}: died after {spell.Died:F1} s, head lowest {spell.Lowest:F2} m");
                    yield break;
                }
                if (untilOut && spell.Out >= 0) yield break;
            }
        }

        private void CheckSpell(string what, Spell spell)
        {
            var last = string.Join(" || ", spell.Samples.Skip(Math.Max(0, spell.Samples.Count - 5)));
            // Without real waves under him the spell says nothing, so its other rows aren't given.
            float moved = Mathf.Max(0, spell.Crest - spell.Trough);
            Check($"{what}: the surface moved 4 m or more under him", moved >= 4, $"{spell.Trough:F2} to {spell.Crest:F2} m");
            if (moved < 4 && spell.Died < 0) return;
            Check($"{what}: alive after it", spell.Died < 0,
                  spell.Died < 0 ? $"{spell.Seconds:F0} s" : $"died after {spell.Died:F1} s; {last}");
            Check($"{what}: the head never 1 m under for 2 s", spell.Steps > 0 && spell.Under < 2f,
                  $"longest {spell.Under:F1} s, lowest {spell.Lowest:F2} m" + (spell.Under < 2f ? "" : $"; {last}"));
        }

        // The old way in, DATA only: at the flat level while a crest stands there.
        private IEnumerator UnderACrest(string id, Vector3 open)
        {
            var alive = new Outcome();
            yield return Until(() => Character() && !Character().IsDead(), 30f, alive);
            if (!alive.Ok) yield break;
            var crest = new Outcome();
            yield return Until(() => ModSea.Surface(open.x, open.z) - ModSea.Level > 3, 30f, crest);
            KeysOf(0).Stick = 0;
            var character = Character();
            open.y = (float)ModSea.Level + 1.5f;
            character.SetPlayerPositionAndRotation(open, Quaternion.identity, true);
            character.GetRagdollController().Wakeup(true);
            Info($"DATA {id} under a crest: dropped {ModSea.Surface(open.x, open.z) - open.y:F2} m under the surface, crest found {crest.Ok}");
            var spell = new Spell();
            yield return SwimSpell($"{id} under a crest", 20f, 0f, spell, untilOut: true);
            Info($"DATA {id} under a crest: waves {spell.Trough:F2} to {spell.Crest:F2} m, head out after {spell.Out:F1} s (-1: never), lowest {spell.Lowest:F2} m, "
                 + $"died {spell.Died:F1} (-1: no)");
        }

        private IEnumerator ShortMenu()
        {
            var opened = new Outcome();
            yield return SummonOpen(null, opened);
            var root = PageRows();
            Check("S1 the menu's five rows, each with an icon", opened.Ok && root.Count == 5 && root.All(r => r.HasIcon && r.LabelFits),
                  string.Join(" | ", root.Select(r => $"{r.Label}: icon={r.HasIcon} fits={r.LabelFits}")));
            yield return Shot("short-menu");
            yield return SummonOpen(SummonPages.NormalName, opened);
            yield return SummonLook("short-tornado", "Start", "Size", "How many", "Stays", "Back to normal");
            yield return SummonOpen(SummonPages.SuperName, opened);
            yield return SummonLook("short-supertornado", "Start", "Size", "How many", "Stays", "Back to normal");
            yield return SummonOpen(FloodTexts.Button, opened);
            yield return SummonLook("short-flood", "Start", "Random", "Waves", "Water rises", "Stays high", "Back to normal");
            yield return SummonOpen(TsunamiTexts.Button, opened);
            yield return SummonLook("short-tsunami", "Start", TsunamiTexts.SizeName(TsunamiSize.City));
            ModMenu.Close(Presser);
        }

        private IEnumerator GpShort()
        {
            yield return Wait(5f);
            yield return Ready();
            HookLog(null);
            SummonForget();
            Tuning.WaveNow = 0;
            yield return SetTimeAndWait(DayTime);
            yield return Teleport(City);
            var size = Settings.FloodSize.Value;
            Settings.FloodSize.Value = FloodSize.Random;
            yield return Guard("menu pages", ShortMenu(), 90f);
            Settings.FloodSize.Value = size;
            yield return Guard("a short flood", ShortFlood("G1", true), 540f);
            yield return Teleport(City);
            yield return Guard("no knockouts", FairOnFoot(true), 120f);
            yield return PlayerDone();
            yield return Guard("a short tsunami", ShortTsunami("T1"), 700f);
            yield return Guard("the meltdown", ShortMeltdown("M1"), 300f);
            CheckShaders("gpshort");
            UnhookLog();
            Check("gpshort no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }
    }
}
