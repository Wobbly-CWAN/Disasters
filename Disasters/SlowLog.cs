using System;
using System.Diagnostics;
using System.Text;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>A line in the log when the game has a slow spell, with what this mod's parts took of it: ours small against the
    /// frame is the game, the graphics chip or heat. Nothing on screen, and nothing is made while all is well.</summary>
    internal static class SlowLog
    {
        private static readonly int Own = Enum.GetValues(typeof(Cost.Slot)).Length, Sea = Weather.ModSea.CostSlots;
        private static readonly int Steps = Own + Sea, GameTime = Steps + 1, Scenes = Steps + 2, Collections = Steps + 3;
        private static readonly long[] Totals = new long[Collections + 1];
        private static readonly SlowRules Rules = new SlowRules(Totals.Length);
        private static long _steps, _gameTime, _scenes;
        private static bool _off;

#if NET6_0_OR_GREATER
        // On Game Pass the game's own collector isn't the mods'.
        private const string Collected = "collections (mods')";
#else
        private const string Collected = "collections";
#endif

        internal static void Bind() => ModWorld.Unloading += _ => Rules.Reset();

        internal static void Stepped() => _steps++;

        internal static void SceneLoaded() => _scenes++;

        /// <summary>Every frame, after the mod's own work.</summary>
        internal static void Tick()
        {
            if (_off) return;
            try
            {
                if (!Settings.ActiveHere || !Application.isFocused)
                {
                    Rules.Reset();
                    return;
                }
                for (int i = 0; i < Own; i++) Totals[i] = Cost.EverOf(i);
                for (int i = 0; i < Sea; i++) Totals[Own + i] = Weather.ModSea.CostEver(i);
                _gameTime += (long)(Time.deltaTime * 1e6);
                Totals[Steps] = _steps;
                Totals[GameTime] = _gameTime;
                Totals[Scenes] = _scenes;
                Totals[Collections] = GC.CollectionCount(0);
                double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
                // Unscaled: the other is held short on a long frame.
                var say = Rules.Frame(now, Time.unscaledDeltaTime * 1000.0, Totals);
                if (say != SlowRules.Say.Nothing) Plugin.Write.LogInfo(Line(say));
            }
            catch (Exception e)
            {
                _off = true;
                Plugin.Write.LogWarning("slow spells aren't logged any more: " + e);
            }
        }

        private static string Name(int slot) => slot < Own ? ((Cost.Slot)slot).ToString() : Weather.ModSea.CostName(slot - Own);

        private static string Line(SlowRules.Say say)
        {
            int frames = Rules.Count;
            double ms = 1000.0 / Stopwatch.Frequency / frames;
            // Every other part lies inside these three.
            long ours = Rules.Since((int)Cost.Slot.Frame) + Rules.Since((int)Cost.Slot.Step);
            var dear = new int[Steps];
            var took = new long[Steps];
            int parts = 0;
            for (int i = 0; i < Steps; i++)
            {
                if (Name(i) == "WaveView") ours += Rules.Since(i);
                if (i == (int)Cost.Slot.Frame || i == (int)Cost.Slot.Step) continue;
                dear[parts] = i;
                took[parts++] = -Rules.Since(i);
            }
            Array.Sort(took, dear, 0, parts);
            var line = new StringBuilder("slow: ");
            if (say == SlowRules.Say.Began)
                line.Append(FormattableString.Invariant(
                    $"began at {DateTime.Now.AddSeconds(-Rules.Length):HH:mm:ss}, {1000 / Rules.Mean:F1} fps over {Rules.Length:F1} s"));
            else line.Append(FormattableString.Invariant($"over after {Rules.Length:F0} s: {1000 / Rules.Mean:F1} fps"));
            line.Append(FormattableString.Invariant($" (mean {Rules.Mean:F0} ms, worst {Rules.Worst:F0}); ours {ours * ms:F1} ms a frame on the main thread ("));
            for (int i = 0; i < 3 && i < parts; i++)
                line.Append(FormattableString.Invariant($"{(i > 0 ? ", " : "")}{Name(dear[i])} {-took[i] * ms:F1}"));
            double speed = Rules.Since(GameTime) / 10.0 / (Rules.Mean * frames);
            var run = Flood.FloodEvent.Run;
            int tornados = Engine.Vortexes.Count;
            line.Append(FormattableString.Invariant(
                $"), {Rules.Since(Steps) / (double)frames:F1} physics steps a frame, world at {speed:F0} % speed, {Rules.Since(Collections)} {Collected}, "));
            line.Append(FormattableString.Invariant(
                $"{Rules.Since(Scenes)} scenes loaded; sea {Weather.ModSea.Level:F1} waves {Weather.ModSea.WaveHeight:F1}, {(run != null ? "flood " + run.Phase : "no flood")}, "));
            line.Append(FormattableString.Invariant(
                $"{tornados} {(tornados == 1 ? "tornado" : "tornados")}, {Water.Floaters.Count} floating, {Water.Debris.Count} pieces of ours"));
            if (Rules.Named > 0) line.Append(FormattableString.Invariant($", {Rules.Named} more spells not told"));
            return line.ToString();
        }
    }
}
