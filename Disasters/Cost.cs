using System;
using System.Diagnostics;
using System.Text;

namespace Disasters
{
    /// <summary>What the mod's parts take of the main thread, for the self-test and the slow spells' line.</summary>
    internal static class Cost
    {
        internal enum Slot { HighWater, LookRound, Find, PeopleSearch, TrafficLook, Floaters, Debris, Mess, Hanging, Frame, Step, Goo }

        private static readonly int Slots = Enum.GetValues(typeof(Slot)).Length;
        private static readonly long[] Total = new long[Slots], Worst = new long[Slots];
        // Since the game started, for the slow spells' line: the self-tests reset the others.
        private static readonly long[] Ever = new long[Slots];
        private static readonly int[] Calls = new int[Slots], Long = new int[Slots];

        // The clean-up's parts: the longest of the call now running, and of its longest call.
        private static string _part, _worstPart;
        private static long _partTook, _worstPartTook;

        /// <summary>One part of a clean-up's call, before that call's <see cref="Add"/>.</summary>
        internal static void Part(string name, long began)
        {
            long took = Stopwatch.GetTimestamp() - began;
            if (took <= _partTook) return;
            _partTook = took;
            _part = name;
        }

        /// <summary>The longest part of the clean-up's longest call since the last <see cref="Reset"/>.</summary>
        internal static string WorstPart => FormattableString.Invariant($"{_worstPart ?? "none"} {_worstPartTook * 1000.0 / Stopwatch.Frequency:F2} ms");

        /// <param name="began">A <c>Stopwatch.GetTimestamp</c> from before the work.</param>
        internal static void Add(Slot slot, long began)
        {
            long took = Stopwatch.GetTimestamp() - began;
            int i = (int)slot;
            Total[i] += took;
            Ever[i] += took;
            Calls[i]++;
            if (took > Worst[i])
            {
                Worst[i] = took;
                if (slot == Slot.Mess)
                {
                    _worstPart = _part;
                    _worstPartTook = _partTook;
                }
            }
            if (slot == Slot.Mess)
            {
                _part = null;
                _partTook = 0;
            }
            if (took > Stopwatch.Frequency / 200) Long[i]++;
        }

        /// <summary>One part's time in all, ms, and its calls, since the last <see cref="Reset"/>.</summary>
        internal static (double Ms, int Calls) Of(Slot slot) => (Total[(int)slot] * 1000.0 / Stopwatch.Frequency, Calls[(int)slot]);

        internal static long EverOf(int slot) => Ever[slot];

        /// <summary>A part's longest call, ms, since the last <see cref="Reset"/>. For the self-test.</summary>
        internal static double WorstOf(Slot slot) => Worst[(int)slot] * 1000.0 / Stopwatch.Frequency;

        /// <summary>A part's calls over 5 ms since the last <see cref="Reset"/>. For the self-test.</summary>
        internal static int LongOf(Slot slot) => Long[(int)slot];

        internal static void Reset()
        {
            Array.Clear(Total, 0, Slots);
            Array.Clear(Worst, 0, Slots);
            Array.Clear(Calls, 0, Slots);
            Array.Clear(Long, 0, Slots);
            _part = _worstPart = null;
            _partTook = _worstPartTook = 0;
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
