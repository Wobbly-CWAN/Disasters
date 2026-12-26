// The release checks that stay short: one flood with the storm sea (in Mode = compat as K8), and Mode = gpshort for Game
// Pass: the menu's pages, that flood with a swim in it, and a tornado with "No knockouts". About 5 minutes.
using System;
using System.Collections;
using System.Linq;
using Disasters;
using Disasters.Flood;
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
                Check($"{id} the flood is summoned", run != null && run.Plan.Size == FloodSize.Beach, FloodEvent.LastRefusal ?? run?.Plan.Size.ToString());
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
                var eye = new Vector3(600f, 45f, -1180f);
                yield return Teleport(new Vector3(649.6f, (float)ModSea.Level + 1f, -1259.9f));
                yield return F4Shot($"{id}-flood", eye, new Vector3(649.6f, 13f, -1259.9f));

                if (swim)
                {
                    keysPatch = ModPatches.Group(this, "short swim keys", g =>
                        g.Patch(g.Method(typeof(PlayerCharacterInput), "HandleInput"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(ClimbInput))));
                    Check($"{id} the stick patch applies", keysPatch.Active, keysPatch.Error);
                    var alive = new Outcome();
                    yield return Until(() => Character() && !Character().IsDead(), 30f, alive);
                    Check($"{id} the player is alive for the swim", alive.Ok);
                    var open = new Vector3(OpenSea.x, (float)ModSea.Level, OpenSea.z - 30f);
                    yield return Teleport(open);
                    yield return SwimStart(open, 0f, 1f, 3f);
                    var swimmer = PlayerAt(0);
                    var measured = new SwimRun();
                    yield return SwimMeasure(6f, measured);
                    Check($"{id} the player floats and swims forward", SeaPeople.Floats(swimmer) && measured.Speed > 0.5f,
                          $"floats {SeaPeople.Floats(swimmer)}, {measured.Speed:F2} m/s, {SeaPeople.DownLine(swimmer)}");
                    Check($"{id} the swim stroke is on", SwimBody.Weight(swimmer) >= 0.9f, $"weight {SwimBody.Weight(swimmer):F2}");
                    yield return SwimFrames($"{id}-swim", 2, true, false, 0f);
                    KeysOf(0).Stick = 0;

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
                Sky.Off = off;
                Time.captureFramerate = 0;
                Unpin();
                ShowUi(true);
            }
        }

        private IEnumerator ShortMenu()
        {
            var opened = new Outcome();
            yield return SummonOpen(null, opened);
            var root = PageRows();
            Check("S1 the menu's four rows, each with an icon", opened.Ok && root.Count == 4 && root.All(r => r.HasIcon && r.LabelFits),
                  string.Join(" | ", root.Select(r => $"{r.Label}: icon={r.HasIcon} fits={r.LabelFits}")));
            yield return Shot("short-menu");
            yield return SummonOpen(SummonPages.NormalName, opened);
            yield return SummonLook("short-tornado", "Start", "Size", "How many", "Stays", "Back to normal");
            yield return SummonOpen(SummonPages.SuperName, opened);
            yield return SummonLook("short-supertornado", "Start", "Size", "How many", "Stays", "Back to normal");
            yield return SummonOpen(FloodTexts.Button, opened);
            yield return SummonLook("short-flood", "Start", "Random", "Waves", "Water rises", "Stays high", "Back to normal");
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
            yield return Guard("a short flood", ShortFlood("G1", true), 360f);
            yield return Teleport(City);
            yield return Guard("no knockouts", FairOnFoot(true), 120f);
            yield return PlayerDone();
            CheckShaders("gpshort");
            UnhookLog();
            Check("gpshort no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
        }
    }
}
