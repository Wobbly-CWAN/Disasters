using System;
using System.Collections.Generic;

namespace Disasters
{
    internal enum PlayerState { Free, Lifted, Thrown }

    /// <summary>What to do to one player this step.</summary>
    internal enum PlayerAct { Nothing, Outer, Lift, Throw }

    /// <summary>One running tornado, as a player sees it.</summary>
    internal struct Pulling
    {
        internal int Id;
        internal Twister Twister;
    }

    /// <summary>What the rules need to know about one player on foot, this step.</summary>
    internal struct PlayerFacts
    {
        /// <summary>The hip.</summary>
        internal V3 Position;
        internal bool Seated, Dead, InCutscene, Locked, KnockedOut, Grounded;
        /// <summary>The Cheats Menu's "No knockout" is on: nothing ever moves them.</summary>
        internal bool NoKnockout;
    }

    internal struct PlayerMove
    {
        internal PlayerAct Act;
        /// <summary>The tornado that acts, for every act but <see cref="PlayerAct.Nothing"/>.</summary>
        internal Twister Twister;
        /// <summary>Picked up in this step.</summary>
        internal bool Grabbed;
    }

    /// <summary>One local player's state. Nothing is shared between players.</summary>
    internal sealed class PlayerEntry
    {
        internal PlayerState State;
        internal int Owner;
        internal double LiftedAt, RetryAt, RefusedUntil, RestUntil, ThrowAt, ThrowAfter, Spread;
        internal bool Sheltered, SpecialScene;
        internal readonly Rng Luck;
        private int _uncovered;

        internal PlayerEntry(uint seed)
        {
            Luck = new Rng(seed);
            Spread = Luck.Range(1, 1.25);
        }

        /// <summary>One reading of the shelter. Cover counts at once, losing it after two readings in a row, so a
        /// doorway doesn't flicker.</summary>
        internal void Read(bool sheltered, bool specialScene)
        {
            SpecialScene = specialScene;
            if (sheltered) { Sheltered = true; _uncovered = 0; }
            else if (++_uncovered >= 2) Sheltered = false;
        }
    }

    /// <summary>Shelter, and what a tornado does to a player on foot: Free, Lifted, Thrown, Free.</summary>
    internal static class PlayerRules
    {
        internal const int RoofRaysNeeded = 3;
        private const double Retry = 0.6, RefusedFor = 5, Under = 3;

        /// <summary>An ambient trigger alone only sets light and fog, so it needs one ray of roof with it.</summary>
        internal static bool Sheltered(bool specialScene, int roofRays, bool ambient, bool tunnel) =>
            specialScene || tunnel || roofRays >= RoofRaysNeeded || (ambient && roofRays >= 1);

        /// <param name="knockout">Tries to knock the player out; true when they are knocked out afterwards.</param>
        internal static PlayerMove Step(PlayerEntry e, PlayerFacts f, IReadOnlyList<Pulling> running, double now, Func<bool> knockout)
        {
            var move = default(PlayerMove);
            if (f.NoKnockout)
            {
                // Switched on in mid-air, they are let go with no throw.
                if (e.State == PlayerState.Lifted) e.State = PlayerState.Free;
                return move;
            }
            if (e.State == PlayerState.Thrown)
            {
                if (now < e.RestUntil) return move;
                e.State = PlayerState.Free;
            }
            if (e.State == PlayerState.Lifted) return Carried(e, f, running, now);

            // In the air only a special scene lets go; on the ground any cover keeps them out.
            if (f.Seated || f.Dead || f.InCutscene || f.Locked || e.Sheltered) return move;
            double deepest = 0, lift = 0, distance = 0;
            int owner = -1;
            for (int i = 0; i < running.Count; i++)
            {
                var t = running[i].Twister;
                if (f.Position.Y < t.Foot.Y - Under || f.Position.Y > t.Foot.Y + t.Height) continue;
                double inner = Catch.LiftRadius(CatchKind.Player, t);
                double reach = Math.Max(inner, Catch.PullRadius(CatchKind.Player, t)), d = Catch.Distance(t, f.Position);
                if (d > reach || reach <= 0 || (owner >= 0 && 1 - d / reach <= deepest)) continue;
                deepest = 1 - d / reach;
                owner = i;
                lift = inner;
                distance = d;
            }
            if (owner < 0) return move;
            move.Twister = running[owner].Twister;
            if (distance <= lift)
            {
                if (now < e.RetryAt) return move;
                if (!f.KnockedOut && !knockout())
                {
                    // "No knockout", or the game's own pause: they aren't moved at all.
                    e.RetryAt = now + Retry;
                    e.RefusedUntil = now + RefusedFor;
                    return move;
                }
                e.State = PlayerState.Lifted;
                e.Owner = running[owner].Id;
                e.LiftedAt = now;
                e.ThrowAt = e.Luck.Next01();
                e.ThrowAfter = e.Luck.Next01();
                move.Act = PlayerAct.Lift;
                move.Grabbed = true;
                return move;
            }
            if (now >= e.RefusedUntil && f.Grounded && !f.KnockedOut) move.Act = PlayerAct.Outer;
            return move;
        }

        private static PlayerMove Carried(PlayerEntry e, PlayerFacts f, IReadOnlyList<Pulling> running, double now)
        {
            var move = default(PlayerMove);
            int owner = -1;
            for (int i = 0; i < running.Count; i++)
                if (running[i].Id == e.Owner) owner = i;
            if (owner < 0 || !f.KnockedOut || f.Dead || f.Seated || f.InCutscene || e.SpecialScene || Catch.NearEdge(f.Position))
            {
                e.State = PlayerState.Free;
                return move;
            }
            var t = running[owner].Twister;
            var row = Catch.Row(CatchKind.Player);
            move.Twister = t;
            move.Act = PlayerAct.Lift;
            bool high = t.Super
                ? f.Position.Y - t.Foot.Y >= LifeCurve.Lerp(row.ThrowMetresFrom, row.ThrowMetresTo, e.ThrowAt)
                : Catch.Share(t, f.Position) >= LifeCurve.Lerp(row.ThrowFrom, row.ThrowTo, e.ThrowAt);
            if (!high && now - e.LiftedAt < LifeCurve.Lerp(row.SecondsFrom, row.SecondsTo, e.ThrowAfter)) return move;
            e.State = PlayerState.Thrown;
            e.RestUntil = now + row.Rest;
            move.Act = PlayerAct.Throw;
            return move;
        }
    }
}
