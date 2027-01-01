using Disasters.Tsunami;

namespace Disasters.Flood
{
    /// <summary>What decides whether a flood can be called now.</summary>
    internal struct FloodFacts
    {
        /// <summary><see cref="Floods"/>: the switch of the kind asked about is on.</summary>
        internal bool Active, Island, Floods, Failed, Mapped, Live, PuttingBack, HighWaterOn;
        /// <summary>The flood that runs is on its way down, and nothing else is asked for.</summary>
        internal bool GoingDown;
        /// <summary>It is a tsunami that is asked about.</summary>
        internal bool Tsunami;
        /// <summary>A surge's front or its water is there: nothing takes over from it.</summary>
        internal bool SurgeLive;
        /// <summary>Why not in this online game, or null.</summary>
        internal string Online;
        /// <summary>Why a game mode keeps it off, or null.</summary>
        internal string WhyOff;
        /// <summary>A player asks for it.</summary>
        internal bool Asked;
        internal TargetPlayer Player;
    }

    internal static class FloodRefusals
    {
        /// <summary>Why none can be called, or null. A cave or a closed room is fine: a flood isn't tied to a place.
        /// </summary>
        internal static string Of(FloodFacts f)
        {
            if (!f.Active) return f.WhyOff ?? FloodTexts.ModOff;
            if (f.Online != null) return f.Online;
            if (!f.Island) return FloodTexts.NotIsland;
            if (!f.Floods) return f.Tsunami ? TsunamiTexts.Off : FloodTexts.Off;
            if (f.Failed) return FloodTexts.Failed;
            if (!f.Mapped) return FloodTexts.NoMap;
            // A player may summon the next one while the last goes down; one that comes by itself may not.
            // A tsunami starts from the flat sea only.
            if (f.Tsunami && f.GoingDown) return FloodTexts.Clearing;
            bool again = f.Asked && f.GoingDown && !f.SurgeLive;
            if (f.Live && !f.PuttingBack && !again) return FloodTexts.Already;
            if (f.HighWaterOn && !again) return FloodTexts.Clearing;
            if (!f.Asked) return null;
            if (!f.Player.HasPosition) return FloodTexts.NoPosition;
            if (f.Player.Dead) return FloodTexts.Dead;
            return f.Player.InCutscene ? FloodTexts.Cutscene : null;
        }

        /// <summary>Whether one may come by itself: never while anyone is on a job of any kind.</summary>
        /// <param name="why">For the log.</param>
        internal static bool CanStart(FloodFacts f, JobKind job, out string why)
        {
            why = Of(f);
            if (why == null && job != JobKind.None) why = "someone is on a job";
            return why == null;
        }
    }
}
