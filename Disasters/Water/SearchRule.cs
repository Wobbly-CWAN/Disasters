namespace Disasters.Water
{
    /// <summary>When the townsfolk are searched for anew, which takes long: only once a chunk may have brought new ones, and
    /// else rarely. Without the game.</summary>
    internal sealed class SearchRule
    {
        private const double PassEvery = 5, FindAnyway = 30;

        internal enum Due { Nothing, Pass, Search }

        private double _passAt, _found;
        private bool _new = true;

        /// <summary>A scene was loaded.</summary>
        internal void Loaded() => _new = true;

        /// <summary>What was found is forgotten.</summary>
        internal void Reset()
        {
            _passAt = 0;
            _new = true;
        }

        /// <summary>A new pass over those found begins every few seconds, some of them with a search before it.</summary>
        internal Due Step(double now)
        {
            if (now < _passAt) return Due.Nothing;
            _passAt = now + PassEvery;
            if (!_new && now - _found < FindAnyway - 0.01) return Due.Pass;
            _new = false;
            _found = now;
            return Due.Search;
        }
    }
}
