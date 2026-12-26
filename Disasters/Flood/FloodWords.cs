using System.Collections.Generic;
using System.Globalization;

namespace Disasters.Flood
{
    /// <summary>The words of the console command "flood", in any order, without the game.</summary>
    internal struct FloodWords
    {
        internal const string Usage = "flood [beach|small|medium|city|big|farm|mountain] [xN] [seed] | flood stop | flood info";

        internal bool Stop, Info;
        internal FloodSize? Size;
        /// <summary>1 to 5: how much faster after the warning. For testing.</summary>
        internal int Fast;
        internal uint? Seed;

        /// <summary>False for a wrong word, or one said twice. "farm" is big. "city" is the City of the menu, medium; said
        /// with a size, as older instructions do, the size counts.</summary>
        internal static bool TryRead(IReadOnlyList<string> args, out FloodWords words)
        {
            words = new FloodWords { Fast = 1 };
            if (args.Count == 1)
            {
                string only = args[0].ToLowerInvariant();
                if (only == "stop") { words.Stop = true; return true; }
                if (only == "info") { words.Info = true; return true; }
            }
            bool fast = false, city = false;
            foreach (var arg in args)
            {
                string word = arg.ToLowerInvariant();
                if (word == "beach" || word == "small" || word == "medium" || word == "big" || word == "farm" || word == "mountain")
                {
                    if (words.Size.HasValue) return false;
                    words.Size = word == "beach" ? FloodSize.Beach : word == "small" ? FloodSize.Small : word == "medium" ? FloodSize.Medium
                        : word == "mountain" ? FloodSize.Mountain : FloodSize.Big;
                }
                else if (word == "city")
                {
                    if (city) return false;
                    city = true;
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
            if (city && !words.Size.HasValue) words.Size = FloodSize.Medium;
            return true;
        }
    }
}
