using System;
using System.Diagnostics;
using UnityEngine;

namespace Disasters.Water
{
    /// <summary>What high water leaves behind, cleaned up bit by bit where nobody sees it: one small step at a time, the first
    /// kind that has something to take. It goes on with the high water over.</summary>
    internal static class Mess
    {
        private static readonly LevelClock Levels = new LevelClock();
        private static readonly Func<MessKind, int, int> Taking = Take;
        private static float _nextLook, _nextTurn, _flatAt = -1f;
        private static bool _stopped, _failed;
        // What is still to be made at a flood's start, and the look's part for this step (-1: none).
        private static int _warm, _looking = -1;
        private static readonly string[] Turns = { "turn paper", "turn stains", "turn debris", "turn wreck", "turn things", "turn cars" };

        /// <summary>Stains, paper, debris, wrecks or things due home are left.</summary>
        internal static bool Any => !_failed && (Dirt.Count > 0 || Bits.Count > 0 || Debris.Any || WetTraffic.Wrecks > 0 || Guard.DueCount > 0);

        /// <summary>For the self-test.</summary>
        internal static LevelClock Clock => Levels;

        /// <summary>What a place at this height asks before something there goes.</summary>
        internal static MessRules.Wait Rules(double y) => MessRules.At(Levels.DryFor(y, Time.fixedTime), Tuning.Clean);

        internal static void Begin(uint seed)
        {
            Levels.Begin();
            _stopped = false;
            _flatAt = -1f;
            _nextLook = _nextTurn = 0f;
            _warm = 2;
            _looking = -1;
            Dirt.Begin(seed);
            Bits.Begin();
        }

        /// <summary>The sea goes up again after "Stop all". Not <see cref="Begin"/>: that would forget when each street fell
        /// dry.</summary>
        internal static void Resume()
        {
            _stopped = false;
            _flatAt = -1f;
        }

        /// <summary>A flood that took over is at its top: what it has covered may be stained again.</summary>
        internal static void Covered() => Dirt.Covered(Weather.ModSea.Level);

        /// <summary>A physics step of the high water, and after it while something is left.</summary>
        internal static void Step()
        {
            if (_failed || !HighWater.On && !Any) return;
            long began = Stopwatch.GetTimestamp();
            try { Stepped(); }
            catch (Exception e) { Fail(e); }
            Cost.Add(Cost.Slot.Mess, began);
        }

        private static void Stepped()
        {
            float now = Time.fixedTime;
            if (HighWater.On) Levels.Step(Weather.ModSea.Level, now);
            // What is costly to make, made early, a step each.
            if (_warm > 0)
            {
                long made = Stopwatch.GetTimestamp();
                if (_warm-- == 2) Dirt.Warm();
                else Bits.Warm();
                Cost.Part(_warm > 0 ? "making the stains" : "making the paper", made);
                return;
            }
            if (now >= _nextLook)
            {
                _nextLook = now + (float)MessRules.Look;
                _looking = 0;
            }
            // One part of the look a step, and nothing else that asks many rays in that step.
            bool looked = _looking >= 0;
            if (looked) LookPart(now);
            long began = Stopwatch.GetTimestamp();
            Bits.Step(!_stopped && Rising);
            Cost.Part("paper step", began);
            if (!_stopped && !looked)
            {
                began = Stopwatch.GetTimestamp();
                Dirt.Lay();
                Cost.Part("laying stains", began);
            }
            if (!_stopped && !looked && now >= _nextTurn)
            {
                _nextTurn = now + (float)(MessRules.Every / Tuning.Clean);
                Floaters.ReadPlayers();
                MessRules.Turn(Taking);
            }
        }

        private static void LookPart(float now)
        {
            long began = Stopwatch.GetTimestamp();
            string name;
            switch (_looking++)
            {
                case 0:
                    name = "look wrecks";
                    Floaters.ReadPlayers();
                    WetTraffic.LookWrecks();
                    break;
                case 1:
                    name = "look stains";
                    Dirt.Look();
                    break;
                case 2:
                    name = "look paper";
                    Bits.LookViews();
                    break;
                case 3:
                    name = "look due";
                    if (HighWater.Flattened) Guard.LookDue();
                    break;
                default:
                    name = "sweep";
                    if (_stopped) Sweep(now);
                    _looking = -1;
                    break;
            }
            Cost.Part(name, began);
        }

        // As for the debris: the water over the streets and not falling yet.
        private static bool Rising => HighWater.On && !HighWater.Stopping && HighWater.Rate > -0.01 && !double.IsNaN(HighWater.DebrisFrom)
                                      && Weather.ModSea.Level >= HighWater.DebrisFrom;

        private static int Take(MessKind kind, int most)
        {
            long began = Stopwatch.GetTimestamp();
            int taken = TakeOf(kind, most);
            Cost.Part(Turns[(int)kind], began);
            return taken;
        }

        private static int TakeOf(MessKind kind, int most)
        {
            switch (kind)
            {
                case MessKind.Bits: return Bits.Clean(most);
                case MessKind.Dirt: return Dirt.Clean(most);
                case MessKind.Debris: return Debris.CleanOne() ? 1 : 0;
                case MessKind.Wreck: return WetTraffic.CleanOne() ? 1 : 0;
                case MessKind.Thing: return HighWater.Flattened ? Guard.CleanSome(false, most) : 0;
                case MessKind.Car: return HighWater.Flattened ? Guard.CleanSome(true, most) : 0;
                default: return 0;
            }
        }

        /// <summary>"Stop all": once the sea is flat, what nobody sees goes, and after a while the rest.</summary>
        internal static void Stop()
        {
            if (_stopped || _failed) return;
            _stopped = true;
            _flatAt = -1f;
            _nextLook = 0f;
        }

        private static void Sweep(float now)
        {
            if (!HighWater.Flattened) return;
            if (_flatAt < 0f) _flatAt = now;
            bool all = now - _flatAt >= MessRules.StoppedAfter;
            Dirt.FadeAll();
            Bits.FadeAll();
            WetTraffic.Sweep(all);
            // With high water on, its put-back moves them all.
            if (!HighWater.On && Guard.DueCount > 0) Guard.SendDue(all);
        }

        /// <summary>Every frame.</summary>
        internal static void Frame()
        {
            if (_failed) return;
            long began = Stopwatch.GetTimestamp();
            try
            {
                Dirt.Frame();
                Cost.Part("frame stains", began);
                long paper = Stopwatch.GetTimestamp();
                Bits.Frame();
                Cost.Part("frame paper", paper);
            }
            catch (Exception e) { Fail(e); }
            Cost.Add(Cost.Slot.Mess, began);
        }

        /// <summary>All forgotten: the world goes, the game quits or something failed.</summary>
        internal static void Clear()
        {
            Dirt.Clear();
            Bits.Clear();
            WetTraffic.Forget();
            Levels.Begin();
            _stopped = _failed = false;
            _flatAt = -1f;
        }

        // Once in a world: things stay where they lie, and get their flags back.
        private static void Fail(Exception e)
        {
            Plugin.Write.LogError($"the clean-up stopped after an error: {e}");
            try
            {
                Clear();
                Guard.NoMoreDue();
            }
            catch (Exception again) { Plugin.Write.LogError($"the clean-up: not cleared: {again}"); }
            _failed = true;
        }
    }
}
