using System.Linq;
using Disasters.Goo;
using Disasters.Flood;
using Disasters.Tsunami;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>The actions in the in-game mods menu (settings are on the world's page), and the console command.</summary>
    internal static class DisasterMenu
    {
        // Metres of size; asked for and told as the height it stands.
        private const double LeastHeight = 10, MostHeight = 260, LeastSuper = 180, MostSuper = 520;

        internal static void Bind(ToolkitMod mod)
        {
            ModMenu.Add(mod, "Disasters", Icons.Root, Build);
            ModConsole.Add(mod, "tornado", "tornado [seed] [height] | tornado super [seed] [height] | tornado stop | tornado info", Command);
            ModConsole.Add(mod, "flood", FloodWords.Usage, FloodCommand);
            ModConsole.Add(mod, "tsunami", TsunamiUsage, TsunamiCommand);
            ModConsole.Add(mod, "goo", GooUsage, GooCommand);
            DebugScreen.AddSection(mod, "Disasters", Engine.Debug);
        }

        private static void Build(MenuPage page)
        {
            SummonButton(page, SummonPages.NormalName, Icons.Tornado, TornadoKind.Normal, SummonPages.NormalHelp);
            SummonButton(page, SummonPages.SuperName, Icons.Supertornado, TornadoKind.Super, SummonPages.SuperHelp);
            FloodButton(page);
            TsunamiButton(page);
            GooButton(page);
            var stop = page.AddButton("Stop all", Icons.Stop, () =>
            {
                Engine.StopAll();
                ModMenu.Refresh();
            });
            stop.Enabled = Engine.Phase == EnginePhase.Running || Water.HighWater.On || FloodEvent.Live || Water.Mess.Any || GooEvent.Live;
        }

        private static void FloodButton(MenuPage page)
        {
            var refusal = FloodEvent.Refusal(page.Player);
            var button = page.AddSubMenu(FloodTexts.Button, Icons.Flood, SummonPages.Flood);
            button.Enabled = refusal == null;
            button.Help = refusal ?? (FloodEvent.GoesOn ? FloodTexts.GoesOnHelp : FloodTexts.Help(Settings.FloodLength.Value));
        }

        // With someone on a job, a question first; then as the player says, with the choices as they were at the press.
        internal static void PressFlood(ModPlayer player, FloodWish wish)
        {
            if (Jobs.Now() == JobKind.None)
            {
                if (FloodEvent.Summon(player, wish)) ModMenu.Close(player);
                return;
            }
            ModMenu.Close(player);
            ModNotify.Prompt(Plugin.Instance, player, FloodTexts.QuestionTitle,
                             wish.Size == FloodSize.Mountain ? FloodTexts.QuestionMountain : FloodTexts.Question,
                             new[] { FloodTexts.Start, FloodTexts.NotNow }, answer =>
                             {
                                 // Asked again: things may have changed while the question stood.
                                 if (answer.Choice == 0) FloodEvent.Summon(player, wish);
                             });
        }

        private static void TsunamiButton(MenuPage page)
        {
            var refusal = FloodEvent.TsunamiRefusal(page.Player);
            var button = page.AddSubMenu(TsunamiTexts.Button, Icons.Tsunami, SummonPages.Tsunami);
            button.Enabled = refusal == null;
            button.Help = refusal ?? TsunamiTexts.Help;
        }

        // As the flood's: with someone on a job, a question first.
        internal static void PressTsunami(ModPlayer player, TsunamiSize size)
        {
            if (Jobs.Now() == JobKind.None)
            {
                if (FloodEvent.SummonTsunami(player, size)) ModMenu.Close(player);
                return;
            }
            ModMenu.Close(player);
            ModNotify.Prompt(Plugin.Instance, player, TsunamiTexts.QuestionTitle, TsunamiTexts.Question,
                             new[] { TsunamiTexts.Start, FloodTexts.NotNow }, answer =>
                             {
                                 if (answer.Choice == 0) FloodEvent.SummonTsunami(player, size);
                             });
        }

        private static void GooButton(MenuPage page)
        {
            var refusal = GooEvent.Refusal(page.Player);
            var button = page.AddSubMenu(GooTexts.Button, Icons.Goo, SummonPages.Goo);
            button.Enabled = refusal == null;
            button.Help = refusal ?? GooTexts.Help;
        }

        private const string GooUsage = "goo [small|big] [seed] | goo stop | goo info";

        private static void GooCommand(ConsoleCall call)
        {
            GooSize? size = null;
            uint? seed = null;
            var args = call.Args;
            string first = args.Count > 0 ? args[0].ToLowerInvariant() : "";
            if (first == "stop") { GooEvent.Stop(false); call.Reply("Stopping"); return; }
            if (first == "info") { call.Reply(GooEvent.Debug()); return; }
            foreach (var arg in args)
            {
                string word = arg.ToLowerInvariant();
                if (size == null && (word == "small" || word == "big")) size = word == "small" ? GooSize.Small : GooSize.Big;
                else if (seed == null && uint.TryParse(word, out var number)) seed = number;
                else { call.Error(GooUsage); return; }
            }
            if (call.Player == null) { call.Error("no player"); return; }
            if (!GooEvent.Summon(call.Player, size ?? GooSize.Normal, seed)) call.Error(GooEvent.LastRefusal ?? "no meltdown");
            else call.Reply("Power plant meltdown");
        }

        private static void SummonButton(MenuPage page, string label, ModIcon icon, TornadoKind kind, string help)
        {
            var refusal = Engine.Refusal(page.Player, kind);
            var button = page.AddSubMenu(label, icon, sub => SummonPages.Tornado(sub, kind));
            if (kind == TornadoKind.Normal) Engine.Greyed(page.Player, refusal);
            button.Enabled = refusal == null;
            button.Help = refusal ?? help;
        }

        internal static TornadoPlan Summon(ModPlayer player, uint? seed = null, TornadoKind? kind = null, double? height = null,
                                             double? stay = null, int count = 1)
        {
            var camera = ModCameras.All.FirstOrDefault(c => c.IsValid && c.LocalPlayerId == player.LocalPlayerId);
            var at = player.Position;
            if (camera == null || !at.HasValue) return Engine.Refuse(player, "Wait until you are in the world");
            var transform = camera.Camera.transform;
            return Engine.Summon(player, transform.eulerAngles.y, transform.position, seed, kind, height, stay, count);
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

        private const string TsunamiUsage = "tsunami [beach|city|farm] [seed]";

        // For testing, so it asks no question about jobs.
        private static void TsunamiCommand(ConsoleCall call)
        {
            TsunamiSize? size = null;
            uint? seed = null;
            foreach (var arg in call.Args)
            {
                string word = arg.ToLowerInvariant();
                if (size == null && (word == "beach" || word == "city" || word == "farm"))
                    size = word == "beach" ? TsunamiSize.Beach : word == "farm" ? TsunamiSize.Farm : TsunamiSize.City;
                else if (seed == null && uint.TryParse(word, out var number)) seed = number;
                else { call.Error(TsunamiUsage); return; }
            }
            if (call.Player == null) { call.Error("no player"); return; }
            if (!FloodEvent.SummonTsunami(call.Player, size ?? TsunamiSize.City, seed)) call.Error(FloodEvent.LastRefusal ?? "no tsunami");
            else call.Reply("Tsunami");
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
