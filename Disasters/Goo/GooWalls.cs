using System;
using System.Text;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The cover on walls (plan-goo-14): its switches, counters and report line. The work is in GooPoolWalls.cs.</summary>
    internal static class GooWalls
    {
        /// <summary>False: the cover as it was, nothing on walls.</summary>
        internal static bool On = true;
        /// <summary>World and WorldLarge colliders at least 4 m high and 0.8 m thick count as walls too.</summary>
        internal static bool AlsoWorld;
        internal static int Probes = 6;

        internal static int Probed, BoxNo, Moving, Indoors, Ambient, Buried, FacesDropped, Panels, MostSeen, NoPanel, Evicted;
        internal static int Found, Rays, Emits, Drips, DripsHidden, Feet, Full;
        /// <summary>Curtains hanging now (plan-goo-14 4.2).</summary>
        internal static int Curtains;
        internal static double SurveyWorst, MsSum, MsWorst;
        internal static readonly int[] Pieces = new int[BlobRules.Kinds];
        /// <summary>Upright faces the probes' level rays met, by the collider's layer, counted before any other test.</summary>
        internal static readonly int[] Layers = new int[32];

        internal static void Reset()
        {
            Probed = BoxNo = Moving = Indoors = Ambient = Buried = FacesDropped = Panels = MostSeen = NoPanel = Evicted = 0;
            Found = Rays = Emits = Drips = DripsHidden = Feet = Full = Curtains = 0;
            SurveyWorst = MsSum = MsWorst = 0;
            Array.Clear(Pieces, 0, Pieces.Length);
            Array.Clear(Layers, 0, Layers.Length);
        }

        internal static string Report()
        {
            var layers = new StringBuilder();
            for (int i = 0; i < Layers.Length; i++)
                if (Layers[i] > 0) layers.Append(' ').Append(LayerMask.LayerToName(i)).Append(' ').Append(Layers[i]);
            GooPool.WallTotals(out int withPieces, out int pieces, out int vertices);
            return FormattableString.Invariant($"goo walls{(AlsoWorld ? " (also World)" : "")}: {Probed} tiles probed, {BoxNo} with no building; probe hits by layer:{layers}; ") +
                   FormattableString.Invariant($"faces opened {Found}, refused: moving {Moving}, indoors {Indoors}, ambient {Ambient}, third face {FacesDropped}, buried pieces {Buried}; ") +
                   FormattableString.Invariant($"panels {Panels} now ({withPieces} with pieces), most {MostSeen}, no panel {NoPanel}, evicted {Evicted}; ") +
                   FormattableString.Invariant($"pieces placed {Pieces[BlobRules.Small]} small, {Pieces[BlobRules.Dab]} dabs, {pieces} held now, {vertices} vertices now; ") +
                   FormattableString.Invariant($"{Drips} drips ({DripsHidden} not laid, inside a blob), {Feet} feet, {Curtains} curtains now, {Full} pieces found no room; ") +
                   FormattableString.Invariant($"{Rays} rays, worst panel survey {SurveyWorst:F2} ms; {Emits} wall emits, mean {(Emits > 0 ? MsSum / Emits : 0):F2} ms, worst {MsWorst:F2} ms");
        }
    }
}
