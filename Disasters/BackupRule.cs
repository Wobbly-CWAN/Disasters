using System.IO;

namespace Disasters
{
    /// <summary>When the world's save is copied: once each time a world is loaded, before its first disaster. A world that was
    /// never saved has nothing to copy yet; then it is done at its first save.</summary>
    internal sealed class BackupRule
    {
        internal enum Step
        {
            Nothing,
            Make,
            /// <summary>There is nothing to copy yet, and the log hasn't said so.</summary>
            Say,
        }

        // By the ID of the loaded world; 0 is none.
        private int _done, _waits;

        /// <summary>A tornado or a flood is about to start.</summary>
        internal Step Starting(int world, bool neverSaved)
        {
            if (world == _done) return Step.Nothing;
            if (!neverSaved) return Step.Make;
            if (world == _waits) return Step.Nothing;
            _waits = world;
            return Step.Say;
        }

        internal bool Waits => _waits != 0;

        /// <summary>That world has its copy.</summary>
        internal bool Has(int world) => world != 0 && world == _done;

        /// <summary>Asked now and then while it <see cref="Waits"/>: whether the first save is there to copy. True only once,
        /// so a copy that fails is tried again before the next disaster, not every time.</summary>
        internal bool FirstSave(int world, bool neverSaved)
        {
            if (world == _waits && neverSaved) return false;
            bool here = world == _waits;
            // Another world, or none: that one asks for itself.
            _waits = 0;
            return here;
        }

        internal void Made(int world)
        {
            _done = world;
            _waits = 0;
        }

        /// <summary>Whether a save slot has no save of the game in it. The toolkit may have put its settings there already.</summary>
        /// <param name="root">The game's save folder; null, or a slot under 1, when it isn't known: then the answer is no, and
        /// the backup itself says what is wrong.</param>
        internal static bool NeverSaved(string root, int slot)
        {
            if (string.IsNullOrEmpty(root) || slot < 1) return false;
            var folder = Path.Combine(root, "GameSaves", "SaveSlot_" + slot);
            return !Directory.Exists(folder) || Directory.GetFiles(folder, "*.sav", SearchOption.AllDirectories).Length == 0;
        }
    }
}
