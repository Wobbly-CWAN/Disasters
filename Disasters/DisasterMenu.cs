using System.Linq;
using Disasters.Flood;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>The actions in the in-game mods menu (settings are on the world's page), and the console command.</summary>
    internal static class DisasterMenu
    {
        private const string SummonHelp = "A 40 s warning, then it forms near you. With you in about two and a quarter minutes";
        private const string SuperHelp = "Huge, far off. With you in about three and a half minutes";
        // Metres of size; asked for and told as the height it stands.
        private const double LeastHeight = 10, MostHeight = 260, LeastSuper = 180, MostSuper = 520;

        internal static void Bind(ToolkitMod mod)
        {
            ModMenu.Add(mod, "Disasters", Icons.Root, Build);
            ModConsole.Add(mod, "tornado", "tornado [seed] [height] | tornado super [seed] [height] | tornado stop | tornado info", Command);
            ModConsole.Add(mod, "flood", FloodWords.Usage, FloodCommand);
            DebugScreen.AddSection(mod, "Disasters", Engine.Debug);
        }

        private static void Build(MenuPage page)
        {
            SummonButton(page, "Summon tornado", Icons.Tornado, TornadoKind.Normal, SummonHelp);
            SummonButton(page, "Summon supertornado", Icons.Supertornado, TornadoKind.Super, SuperHelp);
            FloodButton(page);
            var stop = page.AddButton("Stop all", Icons.Stop, () =>
            {
                Engine.StopAll();
                ModMenu.Refresh();
            });
            stop.Enabled = Engine.Phase == EnginePhase.Running || Water.HighWater.On || FloodEvent.Live;
        }

        private static void FloodButton(MenuPage page)
        {
            var refusal = FloodEvent.Refusal(page.Player);
            var button = page.AddButton(FloodTexts.Button, Icons.Flood, () => PressFlood(page.Player));
            button.Enabled = refusal == null;
            button.Help = refusal ?? FloodTexts.Help(Settings.FloodLength.Value);
        }

        // With someone on a job, a question first; then as the player says.
        private static void PressFlood(ModPlayer player)
        {
            if (Jobs.Now() == JobKind.None)
            {
                if (FloodEvent.Summon(player)) ModMenu.Close(player);
                return;
            }
            ModMenu.Close(player);
            ModNotify.Prompt(Plugin.Instance, player, FloodTexts.QuestionTitle, FloodTexts.Question,
                             new[] { FloodTexts.Start, FloodTexts.NotNow }, answer =>
                             {
                                 // Asked again: things may have changed while the question stood.
                                 if (answer.Choice == 0) FloodEvent.Summon(player);
                             });
        }

        private static void SummonButton(MenuPage page, string label, ModIcon icon, TornadoKind kind, string help)
        {
            var refusal = Engine.Refusal(page.Player, kind);
            var button = page.AddButton(label, icon, () =>
            {
                // Asked again: things may have changed since the page was built.
                if (Summon(page.Player, kind: kind) != null) ModMenu.Close(page.Player);
            });
            if (kind == TornadoKind.Normal) Engine.Greyed(page.Player, refusal);
            button.Enabled = refusal == null;
            string says = JobRules.Help(Jobs.Now()) ?? help;
            button.Help = refusal ?? (FloodEvent.Live ? says + ". " + FloodTexts.TornadoBeside : says);
            if (refusal == null && PlayerCatch.Protected) button.Help += ". " + PlayerCatch.ProtectedText;
        }

        internal static TornadoPlan Summon(ModPlayer player, uint? seed = null, TornadoKind? kind = null, double? height = null)
        {
            var camera = ModCameras.All.FirstOrDefault(c => c.IsValid && c.LocalPlayerId == player.LocalPlayerId);
            var at = player.Position;
            if (camera == null || !at.HasValue) return Engine.Refuse(player, "Wait until you are in the world");
            var transform = camera.Camera.transform;
            return Engine.Summon(player, transform.eulerAngles.y, transform.position, seed, kind, height);
        }

        // For testing, so it asks no question about jobs.
        private static void FloodCommand(ConsoleCall call)
        {
            if (!FloodWords.TryRead(call.Args, out var words)) { call.Error(FloodWords.Usage); return; }
            if (words.Stop) { FloodEvent.Stop(FloodStop.Asked); call.Reply("Stopping"); return; }
            if (words.Info)
            {
                foreach (var line in Engine.Debug()) call.Reply(line);
                return;
            }
            if (call.Player == null) { call.Error("no player"); return; }
            if (!FloodEvent.Summon(call.Player, words.Seed, words.Size, words.Fast)) call.Error(FloodEvent.LastRefusal ?? "no flood");
            else call.Reply("Flood");
        }

        private static void Command(ConsoleCall call)
        {
            var args = call.Args;
            string first = args.Count > 0 ? args[0].ToLowerInvariant() : "";
            if (first == "stop") { Engine.StopAll(); call.Reply("Stopping"); return; }
            if (first == "info")
            {
                foreach (var line in Engine.Debug()) call.Reply(line);
                return;
            }
            bool super = first == "super";
            int next = super ? 1 : 0;
            uint? seed = null;
            double? height = null;
            if (args.Count > next)
            {
                if (!uint.TryParse(args[next], out var s)) { call.Error("seed: a whole number"); return; }
                seed = s;
            }
            if (args.Count > next + 1)
            {
                double stretch = KindSpec.Of(super ? TornadoKind.Super : TornadoKind.Normal).Stretch;
                double least = (super ? LeastSuper : LeastHeight) * stretch, most = (super ? MostSuper : MostHeight) * stretch;
                if (!call.TryFloat(next + 1, out var h) || h < least || h > most) { call.Error($"height: {least:F0} to {most:F0}"); return; }
                height = h / stretch;
            }
            var player = call.Player;
            if (player == null) { call.Error("no player"); return; }
            var kind = super ? TornadoKind.Super : TornadoKind.Normal;
            var plan = Summon(player, seed, kind, height);
            if (plan == null) call.Error(Engine.LastRefusal ?? "no tornado");
            else call.Reply($"{plan.Kind} tornado, seed {plan.Seed}, {plan.Tall:F0} m");
        }
    }
}
