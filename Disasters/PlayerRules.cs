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
        /// <summary>How hard it gusts now, 0 to 1.</summary>
        internal double Gust;
    }

    /// <summary>What the rules need to know about one player on foot, this step.</summary>
    internal struct PlayerFacts
    {
        /// <summary>The hip.</summary>
        internal V3 Position;
        internal bool Seated, Dead, InCutscene, Locked, KnockedOut, Grounded;
        /// <summary>They are walking or running by their own input.</summary>
        internal bool Moving;
        /// <summary>Another mod holds them.</summary>
        internal bool Claimed;
        /// <summary>The raised or stormy sea carries them.</summary>
        internal bool Afloat;
    }

    internal struct PlayerMove
    {
        internal PlayerAct Act;
        /// <summary>The tornado that acts, for every act but <see cref="PlayerAct.Nothing"/>.</summary>
        internal Twister Twister;
        internal double Gust;
        /// <summary>Picked up in this step.</summary>
        internal bool Grabbed;
        /// <summary>A tornado would have reached them, but they are sheltered.</summary>
        internal bool Skipped;
        /// <summary>Why a tornado that reaches them leaves them alone, for the log; null when it doesn't.</summary>
        internal string Kept;
    }

    /// <summary>One local player's state. Nothing is shared between players.</summary>
    internal sealed class PlayerEntry
    {
        internal PlayerState State;
        internal int Owner;
        internal double LiftedAt, RetryAt, RefusedUntil, RestUntil, ThrowAt, ThrowAfter, Spread;
        internal bool Sheltered, Told;
        /// <summary>Throws so far: each rest is twice the last, so nobody is juggled, however long it stays.</summary>
        internal int Throws;
        /// <summary>The signal that last said "sheltered"; null once they are out.</summary>
        internal string Why;
        /// <summary>What the log was told: why they are left alone, and that the wind pulls them.</summary>
        internal string Kept = null;
        internal bool Pulled = false;
        internal readonly Rng Luck;
        /// <summary>The way round what is over or beside them; new with each lift.</summary>
        internal Climb Way;
        private int _uncovered;

        internal PlayerEntry(uint seed)
        {
            Luck = new Rng(seed);
            Spread = Luck.Range(1, 1.25);
        }

        /// <summary>One reading of the shelter. Cover counts at once, losing it after two readings in a row, so a
        /// doorway doesn't flicker.</summary>
        internal void Read(string signal)
        {
            if (signal != null) { Sheltered = true; Why = signal; _uncovered = 0; }
            else if (++_uncovered >= 2) { Sheltered = Told = false; Why = null; }
        }
    }

    internal enum LimpDo { Hold, Rise, Forget }

    /// <summary>For one a tornado took whose knockout was refused (another mod's "no knockouts"): held limp by the game's own
    /// voluntary ragdoll while it has them, and up at once when they are down or let go.</summary>
    internal sealed class LimpRules
    {
        /// <summary>After the throw, before being down counts: the throw has to move them first.</summary>
        internal const double Soonest = 0.3, Settle = 0.25, Latest = 20;
        /// <summary>How far under the hip ground counts as theirs, and the speed under which they lie wherever it is.</summary>
        internal const float Reach = 1.5f;
        private const double Still = 0.7, Rising = 0.5, Dropping = -4;
        private double _loose = -1, _down = -1;

        internal static bool Down(bool afloat, bool groundUnder, double up, double speed) =>
            afloat || speed < Still || groundUnder && up <= Rising && up >= Dropping;

        /// <param name="knockedOut">By the game itself, as when the other mod's rule went off in the air.</param>
        internal LimpDo Step(PlayerState state, PlayerFacts f, bool knockedOut, bool down, double now)
        {
            // The game's own knockout or death takes it from here.
            if (knockedOut || f.Dead) return LimpDo.Forget;
            if (state == PlayerState.Lifted)
            {
                _loose = _down = -1;
                return LimpDo.Hold;
            }
            if (f.InCutscene || f.Seated || f.Claimed) return LimpDo.Rise;
            if (_loose < 0) _loose = now;
            if (now - _loose >= Latest) return LimpDo.Rise;
            if (!down || now - _loose < Soonest) _down = -1;
            else if (_down < 0) _down = now;
            return _down >= 0 && now - _down >= Settle ? LimpDo.Rise : LimpDo.Hold;
        }
    }

    /// <summary>Shelter, and what a tornado does to a player on foot: Free, Lifted, Thrown, Free.</summary>
    internal static class PlayerRules
    {
        internal const int RoofRaysNeeded = 3, EdgeSides = 3;
        private const double Retry = 0.6, RefusedFor = 5, LongestRest = 240;
        /// <summary>Throws that still count when another tornado takes over: a rest of 40 s at most from the last one's.</summary>
        private const int Remembered = 3;

        /// <summary>An ambient trigger alone only sets light and fog, so it needs one ray of roof with it.</summary>
        /// A special scene's trigger is a loading zone that reaches far outside, so it says nothing about being inside.
        internal static bool Sheltered(int roofRays, bool ambient, bool tunnel) => Signal(roofRays, ambient, tunnel) != null;

        /// <summary>A roof that shelters. Its edge doesn't: the drag presses people against walls, and the ledge over a shop
        /// front would keep a tornado from ever lifting them.</summary>
        /// <param name="openSides">Asked only under a roof: directions, of 8, with open sky two metres off.</param>
        internal static bool Roof(int roofRays, Func<int> openSides) =>
            roofRays >= RoofRaysNeeded && (openSides == null || openSides() < EdgeSides);

        /// <summary>What says they are sheltered, for the log; null in the open.</summary>
        internal static string Signal(int roofRays, bool ambient, bool tunnel, Func<int> openSides = null) =>
            tunnel ? "a tunnel"
            : Roof(roofRays, ambient ? null : openSides) ? $"a roof ({roofRays} of 5 rays)"
            : ambient && roofRays >= 1 ? $"an ambient box with a roof ({roofRays} of 5 rays)"
            : null;

        /// <param name="knockout">Tries to knock the player out; true when they are knocked out afterwards.</param>
        internal static PlayerMove Step(PlayerEntry e, PlayerFacts f, IReadOnlyList<Pulling> running, double now, Func<bool> knockout)
        {
            var move = default(PlayerMove);
            if (e.State == PlayerState.Thrown)
            {
                if (now < e.RestUntil) return move;
                e.State = PlayerState.Free;
            }
            if (e.State == PlayerState.Lifted) return Carried(e, f, running, now);

            // Cover keeps them out on the ground; once in the air it doesn't let them go.
            if (f.Seated || f.Dead || f.InCutscene || f.Locked || f.Claimed || Borders.Outside(f.Position)) return move;
            double deepest = 0, lift = 0, distance = 0;
            int owner = -1;
            bool pulled = false;
            for (int i = 0; i < running.Count; i++)
            {
                var t = running[i].Twister;
                double inner = Catch.LiftRadius(CatchKind.Player, t);
                double drag = Math.Max(inner, Catch.PullRadius(CatchKind.Player, t)), reach = Math.Max(drag, Catch.WindRadius(t));
                double d = Catch.Distance(t, f.Position), hold = Catch.Hold(d, inner, drag);
                if (!AtItsHeight(t, f, d)) continue;
                // The wind counts only where nothing drags.
                if (hold <= 0 && d <= reach && running[i].Gust > 0) hold = 1e-3 * (1 - d / reach);
                if (hold <= deepest) continue;
                deepest = hold;
                pulled = d <= drag;
                owner = i;
                lift = inner;
                distance = d;
            }
            if (owner < 0) return move;
            if (e.Sheltered)
            {
                move.Skipped = pulled;
                return move;
            }
            move.Twister = running[owner].Twister;
            move.Gust = running[owner].Gust;
            if (lift > 0 && distance <= lift && !Borders.Leaving(move.Twister))
            {
                if (now < e.RetryAt) return move;
                if (!f.KnockedOut && !knockout())
                {
                    // The game's own pause, or it has their pose locked: they aren't moved at all.
                    e.RetryAt = now + Retry;
                    e.RefusedUntil = now + RefusedFor;
                    move.Kept = "the game refused the knockout";
                    return move;
                }
                e.State = PlayerState.Lifted;
                if (e.Owner != running[owner].Id) e.Throws = Math.Min(e.Throws, Remembered);
                e.Owner = running[owner].Id;
                e.LiftedAt = now;
                e.Way = new Climb();
                e.ThrowAt = e.Luck.Next01();
                e.ThrowAfter = e.Luck.Next01();
                move.Act = PlayerAct.Lift;
                move.Grabbed = true;
                return move;
            }
            if (now >= e.RefusedUntil && (f.Grounded || f.Moving || f.Afloat) && !f.KnockedOut) move.Act = PlayerAct.Outer;
            return move;
        }

        // Farther down a hillside the farther off, or it would reach nobody below it. A swimmer is on the water the foot
        // stands on, however deep a trough they are in.
        private static bool AtItsHeight(Twister t, PlayerFacts f, double d) =>
            (f.Afloat || f.Position.Y >= t.Foot.Y - Catch.Below(d)) && f.Position.Y <= t.Foot.Y + t.Top;

        private const double LightAccel = 3;

        /// <summary>The light push a player on foot feels late in a warning, an acceleration; nothing where a tornado would
        /// not move them.</summary>
        /// <param name="level">The gust now times the warning's breeze.</param>
        internal static V3 LightPush(PlayerEntry e, PlayerFacts f, Twister ring, double level)
        {
            if (f.Seated || f.Dead || f.InCutscene || f.Locked || f.Claimed || f.KnockedOut || e.Sheltered
                || e.State != PlayerState.Free || !(f.Grounded || f.Moving || f.Afloat) || Borders.Outside(f.Position)) return default;
            return Catch.WindWay(ring, f.Position) * (LightAccel * Math.Min(1, level) * Catch.WindShare(ring, Catch.Distance(ring, f.Position)));
        }

        private static PlayerMove Carried(PlayerEntry e, PlayerFacts f, IReadOnlyList<Pulling> running, double now)
        {
            var move = default(PlayerMove);
            int owner = -1;
            for (int i = 0; i < running.Count; i++)
                if (running[i].Id == e.Owner) owner = i;
            if (owner < 0 || !f.KnockedOut || f.Dead || f.Seated || f.InCutscene || Borders.Outside(f.Position))
            {
                e.State = PlayerState.Free;
                return move;
            }
            var t = running[owner].Twister;
            var row = Catch.Row(CatchKind.Player);
            move.Twister = t;
            move.Act = PlayerAct.Lift;
            if (!Borders.Leaving(t) && !Catch.HighEnough(CatchKind.Player, t, f.Position, e.ThrowAt) && now - e.LiftedAt < Catch.HoldFor(CatchKind.Player, t, e.ThrowAfter)) return move;
            e.State = PlayerState.Thrown;
            e.RestUntil = now + Math.Min(LongestRest, row.Rest * Math.Pow(2, e.Throws++));
            move.Act = PlayerAct.Throw;
            return move;
        }
    }
}
