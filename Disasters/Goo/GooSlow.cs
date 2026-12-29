using System;
using System.Diagnostics;

namespace Disasters.Goo
{
    /// <summary>Which part of the goo's frame its slowest call spent its time in, for the log and the self-test. Nothing is
    /// made per frame.</summary>
    internal static class GooSlow
    {
        internal enum Part { Step, Preload, Puddles, CoverNear, CoverFar, Pool, View, Sounds, Bar, Mops, Trucks, Alarm, ViewPuffs, ViewClog, ViewRuns, ViewSmoke, ViewErupt, ViewBlobs, ViewSplats, ViewFlush }

        private static readonly string[] Names = Enum.GetNames(typeof(Part));
        private static readonly long[] Now = new long[Names.Length], Worst = new long[Names.Length];
        private static long _last, _worst;
        private static double _worstAge;

        internal static void Reset()
        {
            Array.Clear(Worst, 0, Worst.Length);
            _worst = 0;
            _worstAge = 0;
        }

        internal static void Begin(long began)
        {
            Array.Clear(Now, 0, Now.Length);
            _last = began;
        }

        /// <summary>The time since the last mark goes to this part.</summary>
        internal static void Mark(Part part)
        {
            long now = Stopwatch.GetTimestamp();
            Now[(int)part] += now - _last;
            _last = now;
        }

        internal static void End(long began, double age)
        {
            long took = Stopwatch.GetTimestamp() - began;
            if (took <= _worst) return;
            _worst = took;
            _worstAge = age;
            Array.Copy(Now, Worst, Now.Length);
        }

        /// <summary>The slowest call since the last <see cref="Reset"/>: the leak's age and every part over 0.5 ms.</summary>
        internal static string Report()
        {
            double ms = 1000.0 / Stopwatch.Frequency;
            var said = FormattableString.Invariant($"slowest goo call {_worst * ms:F2} ms at age {_worstAge:F1}:");
            for (int i = 0; i < Names.Length; i++)
                if (Worst[i] * ms >= 0.5) said += FormattableString.Invariant($" {Names[i]} {Worst[i] * ms:F2}");
            return said;
        }
    }
}
