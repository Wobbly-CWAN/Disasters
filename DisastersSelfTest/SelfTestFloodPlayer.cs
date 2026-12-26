// A player in a flood and a tornado (Mode = round, part "fplayer", about 2 minutes): FP0 to FP4. The same spot and tornado on
// land and in raised water. The rules' own checks are B700 to B707 in DisastersTests.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using Disasters;
using Disasters.Weather;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Wet = Disasters.Water;

namespace DisastersSelfTest
{
    public partial class SelfTest
    {
        // What one row saw.
        private sealed class Drag
        {
            internal readonly Touched Seen = new Touched();
            internal float Closed, Lifted = -1;
            internal double Top, Thrown;
        }

        private IEnumerator FloodPlayer()
        {
            yield return Ready();
            HookLog(null);
            Disasters.Weather.Tuning.WaveNow = 0;
            var lines = new List<string>();
            EventHandler<LogEventArgs> hear = (_, e) => lines.Add(e.Data?.ToString() ?? "");
            Plugin.Write.LogEvent += hear;
            _cheats = PlayerCatch.NoKnockout.Rules;
            try
            {
                PlayerCatch.NoKnockout.Rules = () => null;
                yield return FloodPlayerRows(lines);
                Check("fplayer no exception from the mod", _exceptions.Count == 0, _exceptions.FirstOrDefault() ?? $"{_allExceptions} others");
            }
            finally
            {
                Engine.End();
                if (Wet.HighWater.On) Wet.HighWater.End(true);
                Plugin.Write.LogEvent -= hear;
                UnhookLog();
                RestorePlayers();
            }
        }

        private IEnumerator FloodPlayerRows(List<string> lines)
        {
            var spot = Vector3.zero;
            yield return OpenSpot(at => spot = at);
            Vector3 side = Vector3.zero, inward = Vector3.zero, near = Vector3.zero;
            bool free = false;
            var plan = PlanAt(spot, 45, 0, 30f, (at, p) =>
            {
                var right = Vector3.Cross(Vector3.up, Heading(p));
                foreach (var beside in new[] { right, -right })
                {
                    side = Floor(at + beside * 45f);
                    near = Floor(at + beside * 10f);
                    inward = -beside;
                    if (free = Open(side) && FreeWay(side, inward, 8f)) return true;
                }
                return false;
            }, out _);
            Check("fplayer free ground 45 m beside the path", free);
            double lead = _lead;
            uint id = IdOfPlayer(0);

            var fp0 = new Drag();
            yield return Stand(side);
            yield return Pulled("FP0", plan, lead, inward, fp0);
            Check("FP0 land, standing still 45 m off: closed 4 m or more", fp0.Closed >= 4f, $"closed {fp0.Closed:F1} m, {fp0.Seen}");

            var fp1 = new Drag();
            yield return Stand(near);
            yield return Taken("FP1", plan, lead, id, fp1, false);
            Check("FP1 land, 10 m off: lifted within 1 s, thrown 15 m or more over the foot",
                  fp1.Lifted >= 0 && fp1.Lifted <= 1f && fp1.Seen.Throws > 0 && fp1.Thrown >= 15,
                  $"lifted after {fp1.Lifted:F2} s, thrown at {fp1.Thrown:F1} m, highest {fp1.Top:F1} m, {fp1.Seen}");

            yield return Stand(side);
            yield return new WaitForFixedUpdate();
            if (!Wet.HighWater.Begin(at => ModSea.Depth(at.x, at.z) > 0.05, out var why)) { Check("fplayer the water rises", false, why); yield break; }
            yield return new WaitForFixedUpdate();
            if (!Ground.Terrain(side.x, side.z, out var ground)) { Skip("FP2 to FP4", "no terrain at the side point"); yield break; }
            Wet.HighWater.Level(ground + 4);
            yield return Wait(8f);
            var swimmer = Net.LocalPlayers.First(p => p.NetworkId == id);
            yield return Afloat(side);
            if (!ModSea.Swims(swimmer))
            {
                Skip("FP2 to FP4", $"the player doesn't swim: level {ModSea.Level:F1}, ground {ground:F1}, hip {Hip().y:F1}, {SeaPeople.DownLine(swimmer)}");
                yield break;
            }

            var fp2 = new Drag();
            yield return Pulled("FP2", plan, lead, inward, fp2);
            Info($"DATA fplayer FP2 swims {ModSea.Swims(swimmer)}, {SeaPeople.DownLine(swimmer)}");
            Check("FP2 swimming still 45 m off: closed 4 m and 0.6 of FP0 or more, and pushed",
                  fp2.Closed >= 4f && fp2.Closed >= 0.6f * fp0.Closed && fp2.Seen.Pushes > 0,
                  $"closed {fp2.Closed:F1} m against {fp0.Closed:F1} m on land, {fp2.Seen}");

            var fp3 = new Drag();
            yield return Afloat(near);
            yield return Taken("FP3", plan, lead, id, fp3, true);
            Check("FP3 swimming still 10 m off: lifted within 1 s, 15 m and 0.6 of FP1 or more over the water, one throw",
                  fp3.Lifted >= 0 && fp3.Lifted <= 1f && fp3.Seen.Throws == 1 && fp3.Top >= 15 && fp3.Top >= 0.6 * fp1.Top,
                  $"lifted after {fp3.Lifted:F2} s, highest {fp3.Top:F1} m against {fp1.Top:F1} m on land, thrown at {fp3.Thrown:F1} m over the foot, {fp3.Seen}");

            yield return Afloat(near);
            PlayerCatch.NoKnockout.Rules = () => typeof(TestCheats);
            int before = lines.Count;
            var fp4 = new Drag();
            var from = Hip();
            Engine.Start(plan, lead);
            yield return Watching(3f, () => fp4.Seen.Look(id, 0, from));
            var said = lines.Skip(before).Where(l => l.Contains("leaves player")).ToList();
            Check("FP4 with No knockouts: no lift, no push, and one line says why",
                  fp4.Seen.Lifts == 0 && fp4.Seen.Pushes == 0 && said.Count == 1 && said[0].Contains("alone: \"No knockouts\" is on"),
                  $"{fp4.Seen}, {said.Count} lines: {string.Join(" | ", said)}");
            yield return RowDone();
        }

        // On the water over a place, settled.
        private IEnumerator Afloat(Vector3 at) => Stand(new Vector3(at.x, (float)ModSea.Level - 0.7f, at.z));

        private IEnumerator RowDone()
        {
            Engine.End();
            Character().GetRagdollController().Wakeup(true);
            yield return Wait(2f);
        }

        private static void Rings(string row)
        {
            if (Engine.Vortexes.Count == 0) return;
            var t = ObjectCatch.Twister(Engine.Vortexes[0]);
            var at = Hip();
            Info($"DATA fplayer {row} lift {Catch.LiftRadius(CatchKind.Player, t):F1} m, win {Catch.WinRadius(CatchKind.Player, t):F1} m, " +
                 $"pull {Catch.PullRadius(CatchKind.Player, t):F1} m, player {Catch.Distance(t, new Disasters.V3(at.x, at.y, at.z)):F1} m off, " +
                 $"foot {t.Foot.Y:F1}, sea {ModSea.Level:F1}, hip {at.y:F1}");
        }

        // How far the tornado brings them its way in 2 s, less what the 2 s before did.
        private IEnumerator Pulled(string row, TornadoPlan plan, double lead, Vector3 inward, Drag drag)
        {
            uint id = IdOfPlayer(0);
            var start = Hip();
            yield return Wait(2f);
            var from = Hip();
            Engine.Start(plan, lead);
            yield return Frames(2);
            Rings(row);
            yield return Watching(2f, () => drag.Seen.Look(id, 0, from));
            drag.Closed = Vector3.Dot(Hip() - from, inward) - Vector3.Dot(from - start, inward);
            Info($"DATA fplayer {row} closed {drag.Closed:F1} m, the 2 s before {Vector3.Dot(from - start, inward):F1} m");
            yield return RowDone();
        }

        // Until thrown, or 10 s: when lifted, how high over the foot on the way, and at the throw.
        private IEnumerator Taken(string row, TornadoPlan plan, double lead, uint id, Drag drag, bool water)
        {
            var from = Hip();
            float began = Time.time, next = 0f;
            Engine.Start(plan, lead);
            yield return Frames(2);
            Rings(row);
            yield return Watching(10f, () =>
            {
                drag.Seen.Look(id, 0, from);
                if (drag.Lifted < 0 && drag.Seen.Lifts > 0) drag.Lifted = Time.time - began;
                if (Engine.Vortexes.Count > 0)
                {
                    var t = ObjectCatch.Twister(Engine.Vortexes[0]);
                    drag.Top = Math.Max(drag.Top, Hip().y - t.Foot.Y);
                }
                var one = Caught(id);
                if (one != null && one.ThrownAt >= 0) drag.Thrown = one.ThrownHeight;
                if (water && Time.time >= next)
                {
                    next = Time.time + 0.5f;
                    var player = Net.LocalPlayers.First(p => p.NetworkId == id);
                    Info($"DATA fplayer {row} at {Time.time - began:F1} s: hip {Hip().y:F1}, sea {ModSea.Level:F1}, "
                         + $"state {(one == null ? "-" : one.State.State.ToString())}, {SeaPeople.DownLine(player)}");
                }
            }, () => drag.Seen.Throws > 0);
            yield return RowDone();
        }
    }
}
