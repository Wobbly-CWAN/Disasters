using System;
using System.Collections.Generic;
using Disasters.Flood;
using Disasters.Goo;
using Disasters.Tsunami;

// What a summon's page has chosen, without the game. Nothing here or on the pages writes a world's setting: a choice is one
// player's, for the flood or tornado they summon, until the game closes.
namespace Disasters
{
    /// <summary>All that one flood is made with besides its seed.</summary>
    internal struct FloodWish
    {
        internal FloodSize Size;
        /// <summary>As the "Flood length" setting; how long it stays at its peak, in seconds; and the storm's strength.</summary>
        internal double Length, High, Waves;
    }

    internal sealed class FloodChoice
    {
        /// <summary>The heights a player can pick, in the rows' order. Small is only Random's.</summary>
        internal static readonly FloodSize[] Sizes = { FloodSize.Random, FloodSize.Beach, FloodSize.Medium, FloodSize.Big, FloodSize.Mountain };
        private static readonly double[] Strengths = { 1.3, 2, 3 }, Lengths = { 2, 1, 0.5 }, Stays = { 90, 180, 300, 600 };

        /// <summary>What a saved size becomes: an old Small flooded the city too, so no world's flood gets smaller.</summary>
        internal static FloodSize CarriedOver(FloodSize saved) => saved == FloodSize.Small ? FloodSize.Medium : saved;

        /// <summary>Null: the world's.</summary>
        internal FloodSize? Size;
        /// <summary>Indexes into the rows' values.</summary>
        internal int Waves = 1, Pace = 1, Stay;

        internal bool Changed => Size != null || Waves != 1 || Pace != 1 || Stay != 0;

        internal void Reset()
        {
            Size = null;
            Waves = Pace = 1;
            Stay = 0;
        }

        /// <summary>Which of <see cref="Sizes"/> the height row shows. A world still saved as Small shows City.</summary>
        internal int Shown(FloodSize world)
        {
            var size = Size ?? world;
            return Array.IndexOf(Sizes, size == FloodSize.Small ? FloodSize.Medium : size);
        }

        /// <summary>The height picked. The world's own is no choice, so a later change of the setting still shows.</summary>
        internal void Pick(int index, FloodSize world) => Size = Sizes[index] == world ? (FloodSize?)null : Sizes[index];

        internal FloodWish Wish(FloodSize world, double length) => new FloodWish
        {
            Size = Size ?? world, Length = Math.Max(0.5, Math.Min(2, length * Lengths[Pace])), High = Stays[Stay], Waves = Strengths[Waves],
        };
    }

    internal sealed class TsunamiChoice
    {
        /// <summary>The height row's index; City unless picked.</summary>
        internal int Height = (int)TsunamiSize.City;

        internal TsunamiSize Size => (TsunamiSize)Height;
    }

    internal sealed class GooChoice
    {
        /// <summary>The "How much" row's index.</summary>
        internal int Much = 1;

        internal GooSize Size => (GooSize)Much;
    }

    internal sealed class TornadoChoice
    {
        private static readonly double[] Normal = { 60, 110, 170, 260 }, Super = { 360, 440, 520 }, Stays = { 180, 300, 600 };

        /// <summary>Indexes into the rows' values, 0 is "Surprise"; and how many.</summary>
        internal int Size, Count = 1, Stay;

        internal bool Changed => Size != 0 || Count != 1 || Stay != 0;

        internal void Reset()
        {
            Size = Stay = 0;
            Count = 1;
        }

        /// <summary>Its size (<see cref="KindSpec.Stretch"/> makes it metres), null for its own draw.</summary>
        internal double? Height(TornadoKind kind) => Size == 0 ? (double?)null : (kind == TornadoKind.Super ? Super : Normal)[Size - 1];

        /// <summary>Seconds it stays at least, null for its own draw.</summary>
        internal double? StaySeconds => Stay == 0 ? (double?)null : Stays[Stay - 1];
    }

    /// <summary>Each local player's choices, so that in split screen one's don't change another's.</summary>
    internal static class SummonChoices
    {
        private static readonly Dictionary<int, FloodChoice> Floods = new Dictionary<int, FloodChoice>();
        private static readonly Dictionary<(int, TornadoKind), TornadoChoice> Tornados = new Dictionary<(int, TornadoKind), TornadoChoice>();

        private static readonly Dictionary<int, TsunamiChoice> Tsunamis = new Dictionary<int, TsunamiChoice>();

        internal static TsunamiChoice Tsunami(int player)
        {
            if (!Tsunamis.TryGetValue(player, out var choice)) Tsunamis[player] = choice = new TsunamiChoice();
            return choice;
        }

        private static readonly Dictionary<int, GooChoice> Goos = new Dictionary<int, GooChoice>();

        internal static GooChoice Goo(int player)
        {
            if (!Goos.TryGetValue(player, out var choice)) Goos[player] = choice = new GooChoice();
            return choice;
        }

        /// <param name="player">The local player's id.</param>
        internal static FloodChoice Flood(int player)
        {
            if (!Floods.TryGetValue(player, out var choice)) Floods[player] = choice = new FloodChoice();
            return choice;
        }

        internal static TornadoChoice Tornado(int player, TornadoKind kind)
        {
            if (!Tornados.TryGetValue((player, kind), out var choice)) Tornados[(player, kind)] = choice = new TornadoChoice();
            return choice;
        }
    }
}
