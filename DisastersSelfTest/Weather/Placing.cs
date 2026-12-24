using Disasters.Weather;

namespace DisastersSelfTest
{
    /// <summary>Where a part of whoever sits in a boat goes when the boat is put somewhere else, without the game.</summary>
    internal static class Placing
    {
        /// <param name="part">The part's place now.</param>
        /// <param name="boat">The boat's place now, with its axes of length 1.</param>
        /// <param name="to">Where the boat goes, with its axes there.</param>
        internal static V3 Part(V3 part, V3 boat, V3 right, V3 up, V3 forward, V3 to, V3 newRight, V3 newUp, V3 newForward)
        {
            var d = part - boat;
            return to + newRight * BoatRules.Dot(d, right) + newUp * BoatRules.Dot(d, up) + newForward * BoatRules.Dot(d, forward);
        }
    }
}
