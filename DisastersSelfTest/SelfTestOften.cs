// How often disasters come (Mode = round, part "often", about 3 minutes): O1 to O9. The timer's own rules are B650 to B663 in
// DisastersTests; here is what needs the game.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Disasters;
using Disasters.Flood;
using Disasters.Tsunami;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using UnityEngine.UI;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        private Action _oftenBack;

        private void RestoreOften()
        {
            _oftenBack?.Invoke();
            _oftenBack = null;
        }

        private static void OftenShares(float tornado, float super, float flood, float tsunami = 0)
        {
            Settings.ChanceTornado.Value = tornado;
            Settings.ChanceSupertornado.Value = super;
            Settings.ChanceFlood.Value = flood;
            Settings.ChanceTsunami.Value = tsunami;
        }

        // The file of the world's timer, by the store the mod holds; null when either can't be reached.
        private static string TimerFile()
        {
            var store = typeof(RandomEvents).GetField("_store", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            return typeof(ModWorldStore).GetProperty("FilePath", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(store) as string;
        }

        private IEnumerator OftenSection()
        {
            var ready = new Outcome();
            yield return SkyReady(ready);
            if (!ready.Ok) yield break;

            var pace = Settings.HowOften.Value;
            var old = Settings.Old.Value;
            bool carried = Settings.Carried.Value, tornados = Settings.Tornados.Value, supers = Settings.Supertornados.Value,
                 floods = Settings.Floods.Value, tsunamis = Settings.Tsunamis.Value, tsunamiCarried = Settings.TsunamiCarried.Value;
            float tornado = Settings.ChanceTornado.Value, super = Settings.ChanceSupertornado.Value, flood = Settings.ChanceFlood.Value,
                  tsunami = Settings.ChanceTsunami.Value;
            _oftenBack = () =>
            {
                RandomEvents.Off = true;
                RandomEvents.Speed = 1;
                Settings.HowOften.Value = pace;
                Settings.Old.Value = old;
                Settings.Carried.Value = carried;
                Settings.Tornados.Value = tornados;
                Settings.Supertornados.Value = supers;
                Settings.Floods.Value = floods;
                Settings.Tsunamis.Value = tsunamis;
                Settings.TsunamiCarried.Value = tsunamiCarried;
                OftenShares(tornado, super, flood, tsunami);
            };
            try
            {
                Settings.Tornados.Value = Settings.Supertornados.Value = Settings.Floods.Value = Settings.Tsunamis.Value = true;
                Settings.HowOften.Value = Pace.Often;
                yield return OftenFlood();
                yield return OftenTsunami();
                yield return OftenSuper();
                yield return OftenPause();
                OftenCarried();
                yield return OftenPage();
            }
            finally
            {
                RestoreOften();
            }
        }

        // O1 to O4: a flood comes by itself, is saved, keeps others away, and is followed by a rest.
        private IEnumerator OftenFlood()
        {
            string why = null;
            var can = new Outcome();
            yield return Until(() => FloodEvent.CanStart(out why), 60f, can);
            if (!can.Ok)
            {
                Skip("O1 to O4 a flood by itself", $"none can start here: {why}");
                yield break;
            }
            OftenShares(0, 0, 1);
            RandomEvents.Reset(1);
            RandomEvents.Timer.Due();
            RandomEvents.Off = false;
            var come = new Outcome();
            yield return Until(() => RandomEvents.Events == 1, 5f, come);
            Check("O1 a flood begins by itself", come.Ok && FloodEvent.Run != null && Engine.Vortexes.Count == 0
                  && RandomEvents.Timer.Waited < 0.02, $"{RandomEvents.Events} events, {RandomEvents.Debug()}");
            if (!come.Ok) yield break;

            yield return Wait(5f);
            string path = TimerFile();
            var read = path != null && System.IO.File.Exists(path) ? TimerText.Read(System.IO.File.ReadAllText(path), 1) : null;
            Check("O2 the world's timer file has the live gap", read != null && Math.Abs(read.Gap - RandomEvents.Timer.Gap) < 1e-5,
                  path == null ? "no path" : read == null ? "no file, or unreadable" : $"gap {read.Gap:F6} against {RandomEvents.Timer.Gap:F6}");

            OftenShares(1, 0, 1);
            RandomEvents.Timer.Due();
            yield return Wait(10f);
            if (FloodEvent.Live)
                Check("O3 nothing comes beside a flood", RandomEvents.Events == 1 && Engine.Vortexes.Count == 0,
                      $"{RandomEvents.Events} events, {Engine.Vortexes.Count} tornados");
            else Skip("O3 nothing comes beside a flood", "the flood was over before the 10 s");

            Engine.StopAll();
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On && Engine.Vortexes.Count == 0, 120f, over);
            Check("O4 the flood ends at Stop all", over.Ok, FloodEvent.Debug());
            if (!over.Ok) yield break;
            RandomEvents.Timer.Due();
            yield return Wait(5f);
            Check("O4 due, but nothing in the quiet time after it",
                  RandomEvents.Events == 1 && Engine.Vortexes.Count == 0 && !FloodEvent.Live && RandomEvents.Timer.Resting > 200,
                  $"{RandomEvents.Events} events, rest {RandomEvents.Timer.Resting:F0} s");
        }

        // O9: a tsunami comes by itself, and Stop all calls it off.
        private IEnumerator OftenTsunami()
        {
            string why = null;
            var can = new Outcome();
            yield return Until(() => FloodEvent.CanStartTsunami(out why), 60f, can);
            if (!can.Ok)
            {
                Skip("O9 a tsunami by itself", $"none can start here: {why}");
                yield break;
            }
            OftenShares(0, 0, 0, 1);
            RandomEvents.Reset(4);
            RandomEvents.Timer.Due();
            RandomEvents.Off = false;
            var come = new Outcome();
            yield return Until(() => RandomEvents.Events == 1, 20f, come);
            var plan = FloodEvent.Run?.Plan as TsunamiPlan;
            Check("O9 a tsunami begins by itself, a City one",
                  come.Ok && FloodEvent.Kind == WaterKind.Tsunami && plan != null && plan.Size == TsunamiSize.City
                  && plan.Peak >= 47 && plan.Peak <= 51 && Engine.Vortexes.Count == 0 && RandomEvents.Timer.Waited < 0.02,
                  $"{RandomEvents.Events} events, {plan?.Size}, peak {plan?.Peak:F1}, {Engine.Vortexes.Count} tornados, {RandomEvents.Debug()}");
            if (come.Ok)
            {
                yield return Wait(8f);
                Check("O9 its surge is made and the sirens are on",
                      FloodEvent.Run != null && FloodEvent.Run.Phase == FloodPhase.Warning && FloodEvent.Siren,
                      $"siren {FloodEvent.Siren}, {FloodEvent.Debug()}");
            }
            Engine.StopAll();
            var over = new Outcome();
            yield return Until(() => !FloodEvent.Live && !Wet.HighWater.On, 120f, over);
            Check("O9 called off at Stop all", over.Ok, FloodEvent.Debug());
            RandomEvents.Off = true;
        }

        private static string OftenPlayers() =>
            string.Join(", ", Engine.Players(true).Select(p => $"player {p.Place}, tier {Targets.Tier(p)}"))
            + $", refusal {Engine.Refusal(null, TornadoKind.Super) ?? "none"}";

        private IEnumerator OftenSuper()
        {
            // O1's flood comes indoors too; a tornado needs someone in the open or under a roof.
            Info($"DATA often before O5: {OftenPlayers()}");
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            yield return Stand(spot);
            OftenShares(0, 1, 0);
            RandomEvents.Reset(2);
            RandomEvents.Timer.Due();
            RandomEvents.Off = false;
            var come = new Outcome();
            // Longer than the 15 s after which a refused one is tried again.
            yield return Until(() => RandomEvents.Events == 1, 20f, come);
            yield return Wait(3f);
            Check("O5 one supertornado comes, alone",
                  come.Ok && RandomEvents.Events == 1 && Engine.Vortexes.Count == 1 && Engine.Vortexes[0].Vortex.Entry.Plan.Kind == TornadoKind.Super,
                  $"{RandomEvents.Events} events, {Engine.Vortexes.Count} tornados; {OftenPlayers()}; {RandomEvents.Debug()}");
            Engine.End();
            yield return Frames(3);
        }

        private IEnumerator OftenPause()
        {
            OftenShares(1, 0, 0);
            RandomEvents.Reset(3);
            RandomEvents.Off = false;
            yield return Wait(3f);
            var pause = UnitySingleton<UIPauseMenuCanvas>.Instance;
            var pc = LocalPcs().First();
            double first = RandomEvents.Timer.Waited;
            pause.TogglePauseMenu(pc);
            // The step under way may still count.
            yield return Wait(1.5f);
            double open = RandomEvents.Timer.Waited;
            bool showing = pause.IsShowing();
            yield return Wait(4f);
            double still = RandomEvents.Timer.Waited;
            pause.TogglePauseMenu(pc);
            yield return Wait(3f);
            double after = RandomEvents.Timer.Waited;
            Check("O6 the clock stands still in the pause menu, and runs again",
                  showing && first > 0 && still == open && after > still,
                  $"showing {showing}, waited {first:F5}, {open:F5}, after 4 s open {still:F5}, closed {after:F5}; {RandomEvents.Debug()}");
            RandomEvents.Off = true;
        }

        private void OftenCarried()
        {
            Settings.Old.Value = Frequency.Rare;
            Settings.Carried.Value = false;
            Settings.CarryOver();
            var first = Settings.HowOften.Value;
            Settings.HowOften.Value = Pace.Off;
            Settings.CarryOver();
            Check("O7 an old choice is carried over once", first == Pace.Sometimes && Settings.HowOften.Value == Pace.Off && Settings.Carried.Value,
                  $"{first}, then {Settings.HowOften.Value}, carried {Settings.Carried.Value}");

            OftenShares(0, 0, 0, 0.1f);
            Settings.TsunamiCarried.Value = false;
            Settings.CarryOver();
            float none = Settings.ChanceTsunami.Value;
            bool looked = Settings.TsunamiCarried.Value;
            OftenShares(1, 0, 0, 0.1f);
            Settings.TsunamiCarried.Value = false;
            Settings.CarryOver();
            Check("O7 a world where nothing came by itself gets no tsunamis, others keep them",
                  none == 0 && looked && Settings.ChanceTsunami.Value == 0.1f && !Settings.TsunamiCarried.Value,
                  $"nothing on: {none}, looked at {looked}; tornado on: {Settings.ChanceTsunami.Value}, looked at {Settings.TsunamiCarried.Value}");
        }

        private IEnumerator OftenPage()
        {
            var pause = UnitySingleton<UIPauseMenuCanvas>.Instance;
            var pc = LocalPcs().First();
            pause.TogglePauseMenu(pc);
            yield return Wait(1f);
            var mods = pause.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name.EndsWith("(ModdingToolkit)"));
            if (mods != null) mods.onClick.Invoke();
            yield return Wait(1f);
            var page = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Mod: Disasters");
            if (page != null) page.onClick.Invoke();
            yield return Wait(1f);
            var rows = UnityEngine.Object.FindObjectsOfType<UIOptionsMenuSettingBase>().ToList();
            var names = rows.Select(r => r.name).ToList();
            string[] wanted = { "How often disasters come", "Chance of a tornado", "Chance of a supertornado", "Chance of a flood",
                                "Chance of a tsunami", "Tsunamis" };
            Check("O8 the page has the six rows",
                  wanted.All(w => names.Any(n => n.StartsWith("Row: " + w, StringComparison.Ordinal))), string.Join(" | ", names));
            yield return Shot("often-settings-top");
            var last = rows.FirstOrDefault(r => r.name.StartsWith("Row: Chance of a tsunami", StringComparison.Ordinal));
            var scroll = last != null ? last.GetComponentInParent<ScrollRect>() : null;
            if (scroll != null && scroll.content != null)
            {
                // The last new row to the middle of the list.
                var view = scroll.viewport != null ? scroll.viewport : scroll.GetComponent<RectTransform>();
                float room = scroll.content.rect.height - view.rect.height;
                float down = scroll.content.rect.yMax - scroll.content.InverseTransformPoint(last.transform.position).y - view.rect.height / 2;
                if (room > 0) scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(down / room);
                yield return Wait(1f);
                yield return Shot("often-settings-scrolled");
            }
            else Skip("O8 the second picture", "the page has no scroll list");
            var cancel = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Cancel Button");
            if (cancel != null) cancel.onClick.Invoke();
            else pause.TogglePauseMenu(pc);
            yield return Wait(1f);
        }
    }
}
