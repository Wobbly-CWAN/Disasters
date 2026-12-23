using System;
using System.Linq;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>The page in the in-game mods menu, and the console command.</summary>
    internal static class DisasterMenu
    {
        private const string SummonHelp = "It starts where you look and comes toward you.";
        private const string SuperHelp = " Once in a while, a supertornado.";

        internal static void Bind(ToolkitMod mod)
        {
            ModMenu.Add(mod, "Disasters", Build);
            ModConsole.Add(mod, "tornado", "tornado [seed] [height] | tornado super [seed] | tornado stop | tornado info", Command);
            DebugScreen.AddSection(mod, "Disasters", Engine.Debug);
        }

        private static void Build(MenuPage page)
        {
            page.Info(Engine.Info());
            var refusal = Engine.Refusal(page.Player);
            var summon = page.AddButton("Summon a tornado", () =>
            {
                if (Summon(page.Player) != null) ModMenu.Close(page.Player);
            });
            summon.Enabled = refusal == null;
            summon.Help = refusal ?? (Candidates.AnyJob() ? "Someone is on a job: only traffic and players get picked up"
                : SummonHelp + (Settings.Supertornados.Value ? SuperHelp : ""));
            var stop = page.AddButton("Stop all", () =>
            {
                Engine.StopAll();
                ModMenu.Refresh();
            });
            stop.Enabled = Engine.Phase == EnginePhase.Running;
            var often = page.AddChoice("How often by themselves", Settings.Frequencies.Select(f => f.ToString()).ToList(),
                () => Array.IndexOf(Settings.Frequencies, Settings.Frequency.Value),
                i => Settings.Frequency.Value = Settings.Frequencies[i],
                readOnly: page.Player == null || !page.Player.CanChangeHostRules || !Settings.File.CanEdit);
            often.Help = "Tornados that come in free roam, never during a job.";
        }

        internal static TornadoPlan Summon(ModPlayer player, uint? seed = null, TornadoKind? kind = null, double? height = null)
        {
            var camera = ModCameras.All.FirstOrDefault(c => c.IsValid && c.LocalPlayerId == player.LocalPlayerId);
            var at = player.Position;
            if (camera == null || !at.HasValue) return null;
            var transform = camera.Camera.transform;
            return Engine.Summon(player, transform.eulerAngles.y, transform.position, seed, kind, height);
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
            if (!super && args.Count > 1)
            {
                if (!call.TryFloat(1, out var h) || h < 10f || h > 200f) { call.Error("height: 10 to 200"); return; }
                height = h;
            }
            var player = call.Player;
            if (player == null) { call.Error("no player"); return; }
            var refusal = Engine.Refusal(player);
            if (refusal != null) { call.Error(refusal); return; }
            var plan = Summon(player, seed, super ? TornadoKind.Super : height.HasValue ? TornadoKind.Normal : (TornadoKind?)null, height);
            if (plan == null) call.Error("no tornado");
            else call.Reply($"{plan.Kind} tornado, seed {plan.Seed}, {plan.Height:F0} m");
        }
    }
}
