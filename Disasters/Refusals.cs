using System;

namespace Disasters
{
    /// <summary>What decides whether a tornado can be called now.</summary>
    internal struct SummonFacts
    {
        internal bool Active, Island, Tornados, LoadFailed, Loaded, Super, Supertornados;
        /// <summary>Why not in this online game, or null.</summary>
        internal string Online;
        /// <summary>Why a game mode keeps it off, or null.</summary>
        internal string WhyOff;
        internal int Running, Most;
        /// <summary>A player asks for it; what is asked of them last is where they are, as that is looked up.</summary>
        internal bool Asked;
        internal TargetPlayer Player;
        internal Func<Place> Place;
    }

    internal static class Refusals
    {
        internal const string Indoors = "Not in a cave or a closed room";

        /// <summary>Why none can be called, or null. Where the player is counts only in a cave or a closed room.</summary>
        internal static string Of(SummonFacts f)
        {
            if (!f.Active) return f.WhyOff ?? "Disasters is off in this world";
            if (f.Online != null) return f.Online;
            if (!f.Island) return "Only on the island";
            if (!f.Tornados) return "Tornados are off in this world";
            if (f.LoadFailed) return "The tornado model didn't load";
            if (!f.Loaded) return "Still loading";
            if (f.Super && !f.Supertornados) return "Supertornados are off in this world";
            if (f.Running >= f.Most) return f.Most == 1 ? "One tornado is enough" : $"{f.Most} tornados are enough";
            if (!f.Asked) return null;
            if (!f.Player.HasPosition) return "Wait until you are in the world";
            if (f.Player.Dead) return "Wait until you are back on your feet";
            if (f.Player.InCutscene) return "Not during a cutscene";
            return f.Place() == Place.Open ? null : Indoors;
        }
    }
}
