// The pages behind the summon buttons (Mode = round, part "summon", about 8 minutes): S1 to S6 of plan-summon-screens section 7.
// It can run beside other parts: it starts from no choices and ends with none, no flood or tornado, and the world's flood size
// as it found it.
// Every choice and press goes through the real menu, by the same path as a pad's stick and A. The numbers are B780 to B790 in
// DisastersTests; the pictures "summon-*" are for a person or an Opus to look at.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Disasters;
using Disasters.Flood;
using Disasters.Weather;
using HarmonyLib;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private static List<KitProbeRow> PageRows() => KitProbe.Rows(Presser).Where(r => r.Kind != "info" && r.Kind != "back").ToList();

        // The Disasters page, or the one behind one of its rows.
        private IEnumerator SummonOpen(string row, Outcome opened)
        {
            ShowUi(true);
            if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
            yield return Wait(0.3f);
            ModMenu.Open(Presser);
            yield return Wait(0.7f);
            opened.Ok = KitProbe.OpenEntry(Presser, "Disasters");
            yield return Wait(0.4f);
            if (row == null) yield break;
            opened.Ok &= KitProbe.Press(Presser, row);
            yield return Wait(0.5f);
        }

        // Its rows in order, each with an icon and a whole label, and a picture.
        private IEnumerator SummonLook(string shot, params string[] labels)
        {
            var rows = PageRows();
            Info($"DATA {shot} rows: {string.Join(" | ", rows.Select(r => r.ToString()))}");
            Info($"DATA {shot} text: {string.Join(" / ", KitProbe.Rows(Presser).Where(r => r.Kind == "info").Select(r => r.Label))}");
            Check($"S1 {shot}: the rows and their order", string.Join("|", rows.Select(r => r.Label)) == string.Join("|", labels),
                  string.Join("|", rows.Select(r => r.Label)));
            Check($"S1 {shot}: every row has an icon and its whole label", rows.Count > 0 && rows.All(r => r.HasIcon && r.LabelFits),
                  string.Join(" | ", rows.Where(r => !r.HasIcon || !r.LabelFits).Select(r => $"{r.Label}: icon={r.HasIcon} fits={r.LabelFits}")));
            yield return Shot(shot);
        }

        // Right on the row at this place until it shows what is wanted: the label of the height row, the value of another.
        private IEnumerator SummonPick(int row, string wanted, bool byLabel = false)
        {
            for (int i = 0; i < 8; i++)
            {
                var rows = PageRows();
                if (row >= rows.Count) break;
                if ((byLabel ? rows[row].Label : rows[row].Value).Contains(wanted)) yield break;
                KitProbe.Move(Presser, rows[row].Label, 1);
                yield return Wait(0.4f);
            }
            var now = PageRows();
            Check($"S2 the stick picks {wanted}", false, string.Join(" | ", now.Select(r => r.ToString())));
        }

        private static string WorldSettings() =>
            $"{Settings.FloodSize.Value} {Settings.FloodLength.Value} {Settings.FloodSwim.Value} {Settings.Floods.Value} {Settings.Floating.Value} " +
            $"{Settings.Tornados.Value} {Settings.Supertornados.Value} {Settings.MostAtOnce.Value} {Settings.Sirens.Value} {Settings.HowOften.Value}";

        private IEnumerator SummonStopAll(string id)
        {
            var opened = new Outcome();
            yield return SummonOpen(null, opened);
            KitProbe.Press(Presser, "Stop all");
            yield return Wait(0.5f);
            ModMenu.Close(Presser);
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && Engine.Vortexes.Count == 0, 90f, over);
            Check($"{id} Stop all ends it", over.Ok,
                  $"after {over.Seconds:F1} s, flood {FloodEvent.Live}, raised {Wet.HighWater.On}, {Engine.Vortexes.Count} tornados, level {ModSea.Level:F1}");
        }

        private IEnumerator SummonSection()
        {
            yield return Ready();
            HookLog(null);
            Disasters.Weather.Tuning.WaveNow = 0;
            var size = Settings.FloodSize.Value;
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && Engine.Vortexes.Count == 0, 90f, new Outcome());
            SummonForget();
            var ears = ModPatches.Group(this, "summon ears " + (++_groups), g => g.Patch(
                typeof(ModNotify).GetMethods().First(m => m.Name == "Show"), postfix: new HarmonyMethod(typeof(SelfTest), nameof(F4Ears))));
            try
            {
                yield return SummonRows();
                Check("summon no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Settings.FloodSize.Value = size;
                SummonForget();
                Unpin();
                ShowUi(true);
                FloodEvent.Stop(FloodStop.Asked);
                ears.Harmony.UnpatchSelf();
                if (ModMenu.IsOpen(Presser)) ModMenu.Close(Presser);
                Engine.End();
                if (Wet.HighWater.On) Wet.HighWater.End(true);
                UnhookLog();
            }
        }

        // No choices on any page.
        private static void SummonForget()
        {
            SummonChoices.Flood(Presser.LocalPlayerId).Reset();
            SummonChoices.Tornado(Presser.LocalPlayerId, TornadoKind.Normal).Reset();
            SummonChoices.Tornado(Presser.LocalPlayerId, TornadoKind.Super).Reset();
        }

        private IEnumerator SummonRows()
        {
            yield return SummonBasics();
            yield return SummonTops();
        }

        // S0 to S5, which part "floods" runs too.
        private IEnumerator SummonBasics()
        {
            // An old world's Small becomes City; then the world as a new one has it.
            Settings.FloodSize.Value = FloodSize.Small;
            Settings.CarryOver();
            Check("S0 a saved Small becomes City (medium)", Settings.FloodSize.Value == FloodSize.Medium, $"{Settings.FloodSize.Value}");
            Settings.FloodSize.Value = FloodSize.Random;
            yield return Teleport(City);
            string before = WorldSettings();
            var opened = new Outcome();

            // S1: each page.
            yield return SummonOpen(null, opened);
            var root = PageRows();
            Check("S1 the menu's five rows, each with an icon", opened.Ok && root.Count == 5 && root.All(r => r.HasIcon && r.LabelFits),
                  string.Join(" | ", root.Select(r => $"{r.Label}: icon={r.HasIcon} fits={r.LabelFits}")));
            yield return Shot("summon-menu");
            yield return SummonOpen(SummonPages.NormalName, opened);
            yield return SummonLook("summon-tornado", "Start", "Size", "How many", "Stays", "Back to normal");
            Check("S1 the cursor starts on Start", PageRows().Any(r => r.Focused && r.Label == "Start"));
            KitProbe.Back(Presser);
            yield return Wait(0.4f);
            Check("S1 Back goes to the five rows", PageRows().Count == 5, string.Join("|", PageRows().Select(r => r.Label)));
            yield return SummonOpen(SummonPages.SuperName, opened);
            yield return SummonLook("summon-supertornado", "Start", "Size", "How many", "Stays", "Back to normal");
            yield return SummonOpen(FloodTexts.Button, opened);
            yield return SummonLook("summon-flood", "Start", "Random", "Waves", "Water rises", "Stays high", "Back to normal");

            // S2: City, Huge, Fast, 3 min.
            yield return SummonPick(1, "City (medium)", true);
            yield return SummonPick(2, "Huge");
            yield return SummonPick(3, "Fast");
            yield return SummonPick(4, "3 min");
            yield return SummonLook("summon-flood-chosen", "Start", "City (medium)", "Waves", "Water rises", "Stays high", "Back to normal");
            Check("S2 the choices are still there on the page opened again", KitProbe.Back(Presser) && KitProbe.Press(Presser, FloodTexts.Button));
            yield return Wait(0.5f);
            Check("S2 as they were", PageRows().Count > 1 && PageRows()[1].Label == "City (medium)", string.Join("|", PageRows().Select(r => r.Label)));
            F4Told.Clear();
            bool pressed = KitProbe.Press(Presser, "Start");
            yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
            var run = FloodEvent.Run;
            Check("S2 Start begins the flood and closes the menu", pressed && run != null && !ModMenu.IsOpen(Presser), FloodEvent.LastRefusal ?? "");
            if (run == null) yield break;
            var plan = (FloodPlan)run.Plan;
            double length = Math.Max(0.5, Settings.FloodLength.Value * 0.5);
            Check("S2 it has the choices", plan.Size == FloodSize.Medium && plan.Waves == 3 && plan.Stay == 180
                  && Math.Abs(plan.Begins(FloodPhase.After) - new FloodPlan(0, FloodSize.Medium, length, 180, 3).Begins(FloodPhase.After)) < 30,
                  $"{plan.Size}, waves {plan.Waves}, stays {plan.Stay:F0}, over at {plan.Begins(FloodPhase.After):F0} s");
            yield return Wait(3f);
            var rough = (SeaStrength)typeof(Sea).GetField("Rough", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
            Check("S2 the sea is asked for its biggest waves", Math.Abs(rough.Goal - 16) < 0.5, $"goal {rough.Goal:F1} m");
            Check("S2 the world's settings are as before", WorldSettings() == before, $"{before} -> {WorldSettings()}");

            // S3: Stop all in the warning.
            yield return SummonStopAll("S3");
            Check("S3 the sea is flat", Math.Abs(ModSea.Level - 6.5) < 0.05, $"{ModSea.Level:F2}");
            yield return SummonOpen(FloodTexts.Button, opened);
            KitProbe.Press(Presser, "Back to normal");
            yield return Wait(0.5f);
            Check("S3 Back to normal", PageRows().Count > 4 && PageRows()[1].Label == "Random" && PageRows()[2].Value.Contains("Normal")
                  && PageRows()[4].Value.Contains("1.5 min"), string.Join(" | ", PageRows().Select(r => r.ToString())));

            // S4: 3 small tornados.
            yield return SummonOpen(SummonPages.NormalName, opened);
            yield return SummonPick(1, "Small");
            yield return SummonPick(2, "3");
            yield return SummonLook("summon-tornado-chosen", "Start", "Size", "How many", "Stays", "Back to normal");
            F4Told.Clear();
            pressed = KitProbe.Press(Presser, "Start");
            float longest = 0f;
            for (float until = Time.realtimeSinceStartup + 5f; Time.realtimeSinceStartup < until;)
            {
                yield return null;
                longest = Mathf.Max(longest, Time.unscaledDeltaTime);
            }
            Info($"DATA S4 longest frame after the press {longest * 1000f:F0} ms");
            Check("S4 three run", pressed && Engine.Vortexes.Count == 3 && Engine.Vortexes.All(v => v.Vortex.Entry.Plan.Height == 60),
                  $"{Engine.Vortexes.Count}, {Engine.LastRefusal}");
            var told = F4Told.Where(t => t.Contains("coming") || t.Contains("forming")).ToList();
            Check("S4 one message for all three", told.Count == 1 && told[0].Contains("3 tornados are coming"), string.Join(" | ", F4Told));
            Check("S4 the world's settings are as before", WorldSettings() == before, $"{before} -> {WorldSettings()}");
            yield return SummonStopAll("S4");

            // S5: what comes by itself knows nothing of the choices, which are still made: 3 small tornados, and these.
            var flood = SummonChoices.Flood(Presser.LocalPlayerId);
            flood.Pick(1, Settings.FloodSize.Value);
            flood.Waves = 2;
            flood.Stay = 2;
            var natural = Engine.StartNatural(1234u, TornadoKind.Normal);
            double own = TornadoPlan.Natural(1234u, TornadoKind.Normal, new Point2(0, 0)).Height;
            Check("S5 a natural tornado is its own", natural != null && !natural.Summoned && natural.Height == own && Engine.Vortexes.Count == 1,
                  $"{natural?.Height:F0}, its own {own:F0}, {Engine.Vortexes.Count}");
            yield return SummonStopAll("S5 tornado");
            yield return Wait(2f);
            bool came = FloodEvent.Start(77u);
            yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
            var wild = FloodEvent.Run?.Plan as FloodPlan;
            var usual = new FloodPlan(77u, Settings.FloodSize.Value, Settings.FloodLength.Value);
            Check("S5 a natural flood is as the world is set", came && wild != null && wild.Size == usual.Size && wild.Peak == usual.Peak
                  && wild.Waves == 2 && wild.Stay == 90 && wild.Size != FloodSize.Beach,
                  wild == null ? "none" : $"{wild.Size}, peak {wild.Peak:F1}, waves {wild.Waves}, stays {wild.Stay:F0}");
            yield return SummonStopAll("S5 flood");
            flood.Reset();
        }

        // S6: Beach and Farm floods from the page, to their tops.
        private IEnumerator SummonTops()
        {
            string before = WorldSettings();
            var resort = new Vector3(649.6f, 13f, -1259.9f);
            yield return SummonTop(FloodSize.Beach, "Beach (small)", 15, 20.3, resort, new Vector3(600f, 45f, -1180f), "summon-top-beach");
            var farm = new Vector3(-1100f, 66f, 150f);
            yield return SummonTop(FloodSize.Big, "Farm (big)", 59.8, 70, farm, new Vector3(-980f, 100f, 60f), "summon-top-farm");
            Check("S6 the world's settings are as before", WorldSettings() == before, $"{before} -> {WorldSettings()}");
        }

        private IEnumerator SummonTop(FloodSize size, string name, double low, double high, Vector3 at, Vector3 eye, string shot)
        {
            yield return Teleport(City);
            var opened = new Outcome();
            yield return SummonOpen(FloodTexts.Button, opened);
            yield return SummonPick(1, name, true);
            yield return SummonPick(3, "Fast");
            KitProbe.Press(Presser, "Start");
            yield return Until(() => FloodEvent.Run != null, 5f, new Outcome());
            var run = FloodEvent.Run;
            Check($"S6 {name} starts from the page", (run?.Plan as FloodPlan)?.Size == size, FloodEvent.LastRefusal ?? (run?.Plan as FloodPlan)?.Size.ToString());
            if (run == null) yield break;
            run.TestFast = 5;
            var top = new Outcome();
            yield return Until(() => FloodEvent.Run == null || FloodEvent.Run.Phase >= FloodPhase.High, 200f, top);
            run.TestFast = 1;
            yield return Wait(2f);
            double level = ModSea.Level;
            Check($"S6 {name} reaches its level", top.Ok && level >= low - 0.2 && level <= high + 0.01, $"{level:F2} m, peak {run.Plan.Peak:F2}, after {top.Seconds:F0} s");
            if (size == FloodSize.Beach)
                Check("S6 the beach is under and the city's street is dry", ModSea.Depth(at.x, at.z) > 1 && ModSea.Depth(-283.6, -212.5) <= 0,
                      $"resort {ModSea.Depth(at.x, at.z):F1} m deep, city {ModSea.Depth(-283.6, -212.5):F1}");
            yield return Teleport(new Vector3(at.x, (float)level + 1f, at.z));
            yield return F4Shot(shot, eye, at);
            yield return SummonStopAll($"S6 {name}");
        }
    }
}
