using System;
using Disasters.Flood;
using Disasters.Goo;
using Disasters.Tsunami;
using ModdingToolkit;

namespace Disasters
{
    /// <summary>The page behind each summon button. It only reads the world's settings: what is picked here is this player's
    /// choice (<see cref="SummonChoices"/>). Start is the first row, so a quick summon is two presses.</summary>
    internal static class SummonPages
    {
        internal const string NormalName = "Tornado", SuperName = "Supertornado";
        internal const string NormalHelp = "A 40 s warning, then it forms near you", SuperHelp = "Huge, far off. Here in 3.5 minutes";

        private static readonly string[] Places = { "1/5", "2/5", "3/5", "4/5", "5/5" };
        private static readonly string[] Heights = { "1/3", "2/3", "3/3" };
        private static readonly string[] Waves = { "Low", "Normal", "Huge" };
        private static readonly string[] Paces = { "Slow", "Normal", "Fast" };
        private static readonly string[] FloodStays = { "1.5 min", "3 min", "5 min", "10 min" };
        private static readonly string[] NormalSizes = { "Surprise", "Small", "Medium", "Big", "Huge" };
        private static readonly string[] SuperSizes = { "Surprise", "Big", "Huge", "Giant" };
        private static readonly string[] TornadoStays = { "Surprise", "3 min", "5 min", "10 min" };

        internal static void Flood(MenuPage page)
        {
            var player = page.Player;
            var choice = SummonChoices.Flood(player.LocalPlayerId);
            var world = Settings.FloodSize.Value;
            var wish = choice.Wish(world, Settings.FloodLength.Value);
            // The minutes for the middle of the size's range; Random's are mostly the city's.
            var usual = wish.Size == FloodSize.Random ? FloodSize.Small : wish.Size;
            var plan = new FloodPlan(0, usual, wish.Length, wish.High, wish.Waves, FloodEvent.Now, FloodPlan.Middle(usual));
            page.Info($"{Reaches(wish.Size)}. About {Math.Round(plan.Begins(FloodPhase.After) / 60):F0} minutes.");

            var refusal = FloodEvent.Refusal(player);
            var start = page.AddButton("Start", Icons.Start, () => DisasterMenu.PressFlood(player, choice.Wish(Settings.FloodSize.Value, Settings.FloodLength.Value)));
            start.Enabled = refusal == null;
            start.Help = refusal ?? (FloodEvent.GoesOn ? FloodTexts.GoesOnHelp : "A minute of warning first");

            var picked = FloodChoice.Sizes[choice.Shown(world)];
            var height = page.AddChoice(FloodTexts.SizeName(picked), picked == FloodSize.Mountain ? Icons.Mountain : Icons.Height, Places,
                () => choice.Shown(Settings.FloodSize.Value), i => { choice.Pick(i, Settings.FloodSize.Value); ModMenu.Refresh(player); });
            height.Help = "How high the water gets";
            var waves = page.AddChoice("Waves", Icons.Waves, Waves, () => choice.Waves, i => { choice.Waves = i; ModMenu.Refresh(player); });
            waves.Help = "Normal is a storm's waves";
            var rise = page.AddChoice("Water rises", Icons.Rise, Paces, () => choice.Pace, i => { choice.Pace = i; ModMenu.Refresh(player); });
            rise.Help = "Normal is this world's Flood length";
            var stay = page.AddChoice("Stays high", Icons.Clock, FloodStays, () => choice.Stay, i => { choice.Stay = i; ModMenu.Refresh(player); });
            stay.Help = "Then it goes down again";

            var back = page.AddButton("Back to normal", Icons.Normal, () => { choice.Reset(); ModMenu.Refresh(player); });
            back.Enabled = choice.Changed;
            back.Help = "As this world is set";
        }

        internal static void Tsunami(MenuPage page)
        {
            var player = page.Player;
            var choice = SummonChoices.Tsunami(player.LocalPlayerId);
            var refusal = FloodEvent.TsunamiRefusal(player);
            var start = page.AddButton("Start", Icons.Start, () => DisasterMenu.PressTsunami(player, choice.Size));
            start.Enabled = refusal == null;
            start.Help = refusal ?? TsunamiTexts.StartHelp;

            var height = page.AddChoice(TsunamiTexts.SizeName(choice.Size), Icons.Height, Heights,
                () => choice.Height, i => { choice.Height = i; ModMenu.Refresh(player); });
            height.Help = TsunamiTexts.HeightHelp;
        }

        internal static void Goo(MenuPage page)
        {
            var player = page.Player;
            var choice = SummonChoices.Goo(player.LocalPlayerId);
            var refusal = GooEvent.Refusal(player);
            var start = page.AddButton("Start", Icons.Start, () =>
            {
                if (GooEvent.Summon(player, choice.Size)) ModMenu.Close(player);
            });
            start.Enabled = refusal == null;
            start.Help = refusal ?? GooTexts.StartHelp;

            var much = page.AddChoice("How much", Icons.Size, GooTexts.SizeNames,
                () => choice.Much, i => { choice.Much = i; ModMenu.Refresh(player); });
            much.Help = "How many blobs it spits";
        }

        private static string Reaches(FloodSize size) =>
            size == FloodSize.Random ? "Mostly the city's streets, sometimes more"
            : size == FloodSize.Beach ? "The resort and the docks flood. The city stays dry"
            : size == FloodSize.Big ? "Up to the farm. Only towers stick out"
            : size == FloodSize.Mountain ? "Nearly the whole island. The snow village stays dry"
            : "Over the first floors in the city. The village goes under";

        internal static void Tornado(MenuPage page, TornadoKind kind)
        {
            var player = page.Player;
            var choice = SummonChoices.Tornado(player.LocalPlayerId, kind);
            int most = Math.Max(1, Engine.MostAtOnce);
            var refusal = Engine.Refusal(player, kind);
            page.Info(About(kind, choice, Math.Min(choice.Count, most)));
            var job = JobRules.Help(Jobs.Now());
            if (job != null) page.Info(job);
            if (FloodEvent.Live) page.Info(FloodTexts.TornadoBeside);

            var start = page.AddButton("Start", Icons.Start, () =>
            {
                // Asked again: things may have changed since the page was built.
                if (DisasterMenu.Summon(player, null, kind, choice.Height(kind), choice.StaySeconds, choice.Count) != null) ModMenu.Close(player);
            });
            start.Enabled = refusal == null;
            start.Help = refusal ?? (kind == TornadoKind.Super ? SuperHelp : NormalHelp);

            var size = page.AddChoice("Size", Icons.Size, kind == TornadoKind.Super ? SuperSizes : NormalSizes,
                () => choice.Size, i => { choice.Size = i; ModMenu.Refresh(player); });
            size.Help = "Surprise: a different one each time";

            var numbers = new string[most];
            for (int i = 0; i < most; i++) numbers[i] = (i + 1).ToString();
            var count = page.AddChoice("How many", Icons.Count, numbers, () => Math.Min(choice.Count, most) - 1, i => { choice.Count = i + 1; ModMenu.Refresh(player); });
            count.Enabled = most > 1;
            count.Help = most > 1 ? $"This world allows {most} at once" : "The Mods page allows one at a time";

            var stay = page.AddChoice("Stays", Icons.Clock, TornadoStays, () => choice.Stay, i => { choice.Stay = i; ModMenu.Refresh(player); });
            stay.Help = "Then it goes once nobody looks";

            var back = page.AddButton("Back to normal", Icons.Normal, () => { choice.Reset(); ModMenu.Refresh(player); });
            back.Enabled = choice.Changed;
            back.Help = "As this world is set";
        }

        // What Start would bring.
        private static string About(TornadoKind kind, TornadoChoice choice, int many)
        {
            var spec = KindSpec.Of(kind);
            var height = choice.Height(kind);
            string tall = height.HasValue ? $"about {height.Value * spec.Stretch:F0} m tall"
                : $"{spec.HeightMin * spec.Stretch:F0} to {(spec.HeightMin + spec.HeightRange) * spec.Stretch:F0} m tall";
            string size = (kind == TornadoKind.Super ? SuperSizes : NormalSizes)[choice.Size].ToLowerInvariant();
            string noun = kind == TornadoKind.Super ? "supertornado" : "tornado";
            string text = many > 1 ? $"{many} of them, {(height.HasValue ? tall : "a surprise: " + tall)}."
                : height.HasValue ? $"One {size} {noun}, {tall}." : $"A surprise: {tall}.";
            var stay = choice.StaySeconds;
            return stay.HasValue ? $"{text} They stay {stay.Value / 60:F0} minutes or more." : text;
        }
    }
}
