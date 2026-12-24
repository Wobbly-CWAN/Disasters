using System.Collections.Generic;
using System.Globalization;

namespace Disasters.Flood
{
    /// <summary>The words of the console command "flood", in any order, without the game.</summary>
    internal struct FloodWords
    {
        internal const string Usage = "flood [small|medium|big] [village|city] [xN] [seed] | flood stop | flood info";

        internal bool Stop, Info;
        internal FloodSize? Size;
        internal bool? Village;
        /// <summary>1 to 5: how much faster after the warning. For testing.</summary>
        internal int Fast;
        internal uint? Seed;

        /// <summary>False for a wrong word, or one said twice. "village" or "city" without a size means small.</summary>
        internal static bool TryRead(IReadOnlyList<string> args, out FloodWords words)
        {
            words = new FloodWords { Fast = 1 };
            if (args.Count == 1)
            {
                string only = args[0].ToLowerInvariant();
                if (only == "stop") { words.Stop = true; return true; }
                if (only == "info") { words.Info = true; return true; }
            }
            bool fast = false;
            foreach (var arg in args)
            {
                string word = arg.ToLowerInvariant();
                if (word == "small" || word == "medium" || word == "big")
                {
                    if (words.Size.HasValue) return false;
                    words.Size = word == "small" ? FloodSize.Small : word == "medium" ? FloodSize.Medium : FloodSize.Big;
                }
                else if (word == "village" || word == "city")
                {
                    if (words.Village.HasValue) return false;
                    words.Village = word == "village";
                }
                else if (word.StartsWith("x") && uint.TryParse(word.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out var times))
                {
                    if (fast) return false;
                    fast = true;
                    words.Fast = times < 1 ? 1 : times > FloodRun.MostFast ? (int)FloodRun.MostFast : (int)times;
                }
                else if (uint.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var seed))
                {
                    if (words.Seed.HasValue) return false;
                    words.Seed = seed;
                }
                else return false;
            }
            if (words.Village.HasValue && !words.Size.HasValue) words.Size = FloodSize.Small;
            return true;
        }
    }
}
