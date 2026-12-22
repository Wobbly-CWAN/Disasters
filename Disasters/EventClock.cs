namespace Disasters
{
    /// <summary>The only source of a tornado's age. The engine moves it; nothing else reads the game's clock.</summary>
    internal sealed class EventClock
    {
        internal double Now { get; private set; }

        internal void Advance(double seconds)
        {
            if (seconds > 0) Now += seconds;
        }
    }
}
