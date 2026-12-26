using System;
using System.Diagnostics;
using System.Text;

namespace Disasters.Weather
{
    /// <summary>What the sea's parts take of the main thread, for the self-test.</summary>
    internal static class SeaCost
    {
        internal enum Slot { SeaPeople, SeaClimb, StormSound, WaveSpray, SeaThings, WaveBoats, WaveView }

        private static readonly int Slots = Enum.GetValues(typeof(Slot)).Length;
        private static readonly long[] Total = new long[Slots], Worst = new long[Slots];
        // Since the game started, for the slow spells' line: the self-tests reset the others.
        private static readonly long[] Ever = new long[Slots];
        private static readonly int[] Calls = new int[Slots], Long = new int[Slots];

        /// <param name="began">A <c>Stopwatch.GetTimestamp</c> from before the work.</param>
        internal static void Add(Slot slot, long began)
        {
            long took = Stopwatch.GetTimestamp() - began;
            int i = (int)slot;
            Total[i] += took;
            Ever[i] += took;
            Calls[i]++;
            if (took > Worst[i]) Worst[i] = took;
            if (took > Stopwatch.Frequency / 200) Long[i]++;
        }

        internal static long EverOf(int slot) => Ever[slot];

        internal static void Reset()
        {
            Array.Clear(Total, 0, Slots);
            Array.Clear(Worst, 0, Slots);
            Array.Clear(Calls, 0, Slots);
            Array.Clear(Long, 0, Slots);
        }

        /// <summary>For each part: all its time, its calls, the longest one and how many took over 5 ms.</summary>
        internal static string Line()
        {
            var line = new StringBuilder();
            double ms = 1000.0 / Stopwatch.Frequency;
            for (int i = 0; i < Slots; i++)
                line.Append(FormattableString.Invariant($"{(Slot)i} {Total[i] * ms:F1} ms/{Calls[i]} (worst {Worst[i] * ms:F1}, {Long[i]} over 5 ms); "));
            return line.ToString();
        }
    }
}
