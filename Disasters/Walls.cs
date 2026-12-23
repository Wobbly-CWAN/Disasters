using System;
using UnityEngine;

namespace Disasters
{
    /// <summary>Reads where the world's walls are: Playable Area Expansion moves them, also in the middle of a game.</summary>
    internal static class Walls
    {
        private static readonly string[] Names = { "Right", "Left", "Forward", "Back" };
        private static readonly BoxCollider[] Boxes = new BoxCollider[4];
        private static bool _said;

        internal static void Read()
        {
            double nearest = double.MaxValue;
            for (int i = 0; i < Names.Length; i++)
            {
                if (!Boxes[i])
                {
                    var wall = GameObject.Find("WorldBounds/" + Names[i]);
                    Boxes[i] = wall ? wall.GetComponent<BoxCollider>() : null;
                }
                if (Boxes[i]) nearest = Math.Min(nearest, Inner(Boxes[i], i < 2 ? 0 : 2, i % 2 == 0 ? 1 : -1));
            }
            // None found, or nothing like walls: the game's own.
            bool sane = nearest > 1000 && nearest < 1e6;
            if (!sane && !_said) { _said = true; Plugin.Write.LogWarning("The world's walls weren't found; taking them to be where the game has them."); }
            nearest = sane ? nearest : Borders.GameWalls;
            if (Math.Abs(nearest - Borders.At) > 1) Plugin.Write.LogInfo($"the world's walls are {nearest:F0} m from the middle");
            Borders.At = nearest;
        }

        // Not Collider.bounds: those are empty while the game has the wall switched off.
        private static double Inner(BoxCollider box, int axis, int side)
        {
            var at = box.transform;
            double scale = at.lossyScale[axis];
            return side * (at.position[axis] + box.center[axis] * scale) - Math.Abs(box.size[axis] * scale) / 2;
        }
    }
}
