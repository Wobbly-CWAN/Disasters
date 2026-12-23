using System;
using System.Linq;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>The page in the in-game mods menu, and the console command.</summary>
    internal static class DisasterMenu
    {
        private const string SummonHelp = "It forms somewhere around you and comes toward you. About a minute.";
        private const string SuperHelp = "A huge one, alone. It starts far off: about two minutes until it reaches you.";
        private const float MostHeight = 260f;

        internal static void Bind(ToolkitMod mod)
        {
            ModMenu.Add(mod, "Disasters", Build);
            ModConsole.Add(mod, "tornado", "tornado [seed] [height] | tornado super [seed] | tornado stop | tornado info", Command);
            DebugScreen.AddSection(mod, "Disasters", Engine.Debug);
        }

        private static void Build(MenuPage page)
        {
            page.Info(Engine.Info());
            SummonButton(page, "Summon a tornado", TornadoKind.Normal, SummonHelp);
            SummonButton(page, "Summon a supertornado", TornadoKind.Super, SuperHelp);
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

        private static void SummonButton(MenuPage page, string label, TornadoKind kind, string help)
        {
            var refusal = Engine.Refusal(page.Player, kind);
            var button = page.AddButton(label, () =>
            {
                // Asked again: things may have changed since the page was built.
                if (Summon(page.Player, kind: kind) != null) ModMenu.Close(page.Player);
            });
            button.Enabled = refusal == null;
            button.Help = refusal ?? (Candidates.AnyJob() ? "Someone is on a job: only traffic and players get picked up" : help);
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
                if (!call.TryFloat(1, out var h) || h < 10f || h > MostHeight) { call.Error($"height: 10 to {MostHeight:F0}"); return; }
                height = h;
            }
            var player = call.Player;
            if (player == null) { call.Error("no player"); return; }
            var kind = super ? TornadoKind.Super : TornadoKind.Normal;
            var refusal = Engine.Refusal(player, kind);
            if (refusal != null) { call.Error(refusal); return; }
            var plan = Summon(player, seed, kind, height);
            if (plan == null) call.Error(Engine.LastRefusal ?? "no tornado");
            else call.Reply($"{plan.Kind} tornado, seed {plan.Seed}, {plan.Height:F0} m");
        }
    }
}
