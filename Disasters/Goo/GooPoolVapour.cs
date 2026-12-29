using UnityEngine;

namespace Disasters.Goo
{
    internal static partial class GooPool
    {
        /// <summary>One try for the vapour: a tile by turn, a piece of it by chance. False when that tile or piece has no
        /// goo showing, or it is on a wall.</summary>
        internal static bool VapourSite(ref int turn, uint roll, out Vector3 at, out float r, out double far)
        {
            at = default;
            r = 0f;
            far = 0;
            turn = (turn + 1) % MostSlots;
            var t = Slots[turn];
            if (t == null || !t.Used || !t.Cover || !t.Surveyed || !t.Shows || t.PieceCount <= 0 || t.Pieces == null) return false;
            var p = t.Pieces[roll % (uint)t.PieceCount];
            if (!BlobRules.Shown(p, GooCover.Rules, Level(t)) || p.Ny <= 0.6f) return false;
            float x = (roll >> 10 & 1023) / 511.5f - 1f, z = (roll >> 20 & 1023) / 511.5f - 1f;
            at = new Vector3(p.X + x * 0.6f * p.R, p.Y + 0.15f, p.Z + z * 0.6f * p.R);
            r = p.R;
            far = p.Far;
            return true;
        }
    }
}
