using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Disasters.Weather
{
    /// <summary>The game draws the world a second time for the sea's mirror picture, wherever the player is. While it can't be
    /// used (<see cref="MirrorRule"/>) it is off, by the game's own path for the Reflections setting; afterwards the game reads
    /// that setting again, so the player's choice counts.</summary>
    internal static class SeaMirror
    {
        // The sea's reflection probe; not typed as one, so that this class loads on a game without them.
        private static Component _probe;
        private static MeshRenderer _searched;
        private static bool _never;

        /// <summary>We hold it off.</summary>
        internal static bool Off { get; private set; }
        /// <summary>For the self-test: the player's setting holds whatever the sea does.</summary>
        internal static bool KeepOn;

        /// <summary>Every frame, after the sea's tick. Each frame while off: the game reads its settings again on a change.</summary>
        internal static void Tick()
        {
            if (_never) return;
            try
            {
                if (KeepOn || !MirrorRule.Off(Off, WeatherModule.ActiveHere, Sea.Waves, Sea.Height, RaisedSea.Up, Sea.Level)) Restore();
                else if (_probe || Find())
                {
                    Disable();
                    Off = true;
                }
            }
            catch (Exception e) { Broke(e); }
        }

        /// <summary>The player's setting again. Safe to call twice, and with the probe already gone.</summary>
        internal static void Restore()
        {
            if (!Off) return;
            Off = false;
            try
            {
                if (_probe) Apply();
            }
            catch (Exception e) { Broke(e); }
        }

        /// <summary>Another world has another sea.</summary>
        internal static void Forget()
        {
            Restore();
            _probe = null;
            _searched = null;
        }

        // A game without the class or its members: the mirror stays the game's.
        private static void Broke(Exception e)
        {
            _never = true;
            WeatherModule.Write.LogWarning("waves: the sea's mirror picture stays as the game has it: " + e.Message);
        }

        private static bool Find()
        {
            var tile = WaveView.Tile;
            if (!tile && RaisedSea.Middle) tile = RaisedSea.Middle.GetComponentInChildren<MeshRenderer>();
            // A tile without one isn't searched every frame.
            if (!tile || tile == _searched) return false;
            _searched = tile;
            Search(tile);
            return _probe;
        }

        // Game 0.9.6.5 has no such class: these are kept out of line, so that only they fail to compile there.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Search(MeshRenderer tile) => _probe = tile.GetComponentInParent<WobblyPlanarReflectionProbe>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Disable() => ((WobblyPlanarReflectionProbe)_probe).bReflectionsEnabled = false;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Apply() => ((WobblyPlanarReflectionProbe)_probe).OnApplySettings();

        /// <summary>For the self-test: whether the probe would draw, fog aside; null without one.</summary>
        internal static bool? Probe => _probe ? Enabled() : (bool?)null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Enabled() => ((WobblyPlanarReflectionProbe)_probe).bReflectionsEnabled;

        /// <summary>The player's Reflections setting, which every probe holds, unless we hold the mirror off; null if it can't be
        /// read.</summary>
        internal static bool? On
        {
            get
            {
                if (Off) return false;
                try { return _probe ? Enabled() : AnyEnabled(); }
                catch (Exception) { return null; }
            }
        }

        // For the line only, before there were any waves.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool? AnyEnabled()
        {
            var any = UnityEngine.Object.FindObjectOfType<WobblyPlanarReflectionProbe>();
            return any ? any.bReflectionsEnabled : (bool?)null;
        }
    }

    internal static partial class ModSea
    {
        /// <summary>For the slow spells' line: <see cref="SeaMirror.On"/>.</summary>
        internal static bool? MirrorOn => SeaMirror.On;
    }
}
