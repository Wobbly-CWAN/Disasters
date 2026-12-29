using System;
using UnityEngine;

namespace Disasters.Goo
{
    internal enum GooCue { ClogRise, ClogStrain, Cough, Blow, Burst }

    /// <summary>The goo's sound cues, all in one place. Silent for now: the files and levels aren't in yet.</summary>
    internal static class GooSounds
    {
        /// <summary>For the self-test: how often each cue came this leak, and after them how often the rumble started.</summary>
        internal static readonly int[] Cued = new int[6];
        private static bool _rumbling;

        internal static void Begin()
        {
            Array.Clear(Cued, 0, Cued.Length);
            _rumbling = false;
        }

        /// <summary>A one-shot at a place; strength 0 to 1.</summary>
        internal static void Cue(GooCue cue, Vector3 at, float strength) => Cued[(int)cue]++;

        /// <summary>Every frame: a loop that is on while the level is over 0.</summary>
        internal static void Rumble(float level)
        {
            if (level > 0f && !_rumbling) Cued[5]++;
            _rumbling = level > 0f;
        }
    }
}
