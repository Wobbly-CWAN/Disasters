using System;
using System.Diagnostics;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Water
{
    /// <summary>The frame round a sea that stands high, whatever raised it: the hooks, the dry places, the guard and the
    /// put-back.</summary>
    internal static class HighWater
    {
        // "Stop all" takes at least this long, and longer from high up, so that boats don't drop like stones.
        private const float StopAtLeast = 30f, StopPerMetre = 1f / 3f;

        private static PatchGroup _group;
        private static PutBackRules _back;
        private static bool _atOnce, _enough, _flat, _failed, _told;
        private static Exception _broke;
        private static float _stopFrom = -1f, _stopOver = StopAtLeast;
        private static double _stopLevel;

        /// <summary>From <see cref="Begin"/> until the last thing is back.</summary>
        internal static bool On => Fired.On;
        internal static bool Failed => _failed;

        /// <summary>Whether it is wet at a place now, as whoever began it says.</summary>
        internal static Func<Vector3, bool> Wet { get; private set; }

        /// <summary>The level's change over the last second, m/s, as whoever raises it says.</summary>
        internal static double Rate { get; set; }

        /// <summary>The level from which floating debris may appear; NaN for none.</summary>
        internal static double DebrisFrom { get; set; } = double.NaN;

        /// <summary>On its way down, or putting back.</summary>
        internal static bool Stopping => _stopFrom >= 0f || _back != null;

        /// <summary>The sea is down and the floating things are let go, or there is no high water.</summary>
        internal static bool Flattened => !On || _flat;

        /// <summary>For the self-test: the put-back's step, null when none runs.</summary>
        internal static string Putting => _back == null ? null : _back.Now.ToString();

        internal static void Bind()
        {
            Fired.Broke = Fail;
            ModWorld.Unloading += _ => Drop(false);
        }

        /// <summary>Everything that keeps the world safe under a raised sea, with the level still 6.5. In the physics step.
        /// </summary>
        /// <param name="wet">Whether it is wet at a place now.</param>
        /// <returns>False with a reason, and nothing changed.</returns>
        /// <param name="seed">What the cars' leans are drawn from.</param>
        internal static bool Begin(Func<Vector3, bool> wet, out string why, uint seed = 0)
        {
            why = null;
            if (On) why = "the water is still being put back";
            else if (_failed) why = "high water stopped after an error in this world";
            else if (!Weather.ModSea.Mapped) why = "the map of the sea bed is missing";
            if (why != null) return false;
            try
            {
                if (_group == null)
                    _group = ModPatches.Group(Plugin.Instance, "high water", g =>
                    {
                        DryPlaces.Patch(g);
                        OneWater.Patch(g);
                        Guard.Patch(g);
                        SafeRespawn.Patch(g);
                    });
                if (!_group.Active)
                {
                    why = "a hook doesn't fit this game version: " + _group.Error;
                    return false;
                }
                // The first call moves nothing: it finds the tiles and closes the middle one's holes.
                if (!Weather.ModSea.Raise(GuardRules.Flat))
                {
                    why = "the game's sea tiles aren't as expected";
                    return false;
                }
                Fired.On = true;
                Wet = wet;
                DryPlaces.Build();
                Guard.Begin();
                Hanging.NewWater();
                OneWater.Begin();
                Rate = 0;
                DebrisFrom = double.NaN;
                Currents.Reset();
                Currents.Make(Weather.ModSea.Bed, Weather.ModSea.Open);
                Floaters.Begin(seed);
                _enough = _flat = false;
                Mess.Begin(seed);
                Debris.Begin();
                Weather.ModSea.Drift = Currents.At;
                Plugin.Write.LogInfo("high water: begun");
                return true;
            }
            catch (Exception e)
            {
                Fail(e);
                // Not on yet, so no physics step would take the sea down again.
                if (!Fired.On)
                {
                    Try(Weather.ModSea.Lower);
                    _broke = null;
                }
                why = "an error: " + e.Message;
                return false;
            }
        }

        /// <summary>The sea was going down and won't: whoever raised it gives the level again.</summary>
        internal static bool Resume()
        {
            if (!On || _back != null || _broke != null || _failed) return false;
            _stopFrom = -1f;
            // Only its flags: what floats stays.
            Debris.Begin();
            Mess.Resume();
            Hanging.NewWater();
            return true;
        }

        /// <summary>Metres a second while "Stop all" takes it down, else 0.</summary>
        internal static double StopSpeed =>
            _stopFrom < 0f ? 0 : PutBackRules.EasedSpeed(_stopLevel, (Time.fixedTime - _stopFrom) / _stopOver, _stopOver);

        /// <summary>The sea to this height, in the physics step. Nothing once it is stopping.</summary>
        internal static void Level(double y)
        {
            if (!On || _back != null || _stopFrom >= 0f || _broke != null) return;
            try
            {
                if (!Weather.ModSea.Raise(y)) Fail(new InvalidOperationException("the sea's tiles are gone"));
            }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>Down to the flat sea in half a minute, more from high up (73 s from the mountain), then put back without waiting.</summary>
        /// <param name="atLeast">The shortest it takes.</param>
        internal static void StopSoon(float atLeast = StopAtLeast)
        {
            // Also with high water over: our debris and the mess may still lie about.
            Debris.Stop();
            Mess.Stop();
            if (!On) return;
            // Already putting back: asked to stop, it no longer waits for views.
            if (_back != null) _atOnce = true;
            if (_back != null || _stopFrom >= 0f) return;
            _stopFrom = Time.fixedTime;
            _stopLevel = Weather.ModSea.Level;
            _stopOver = Mathf.Max(atLeast, (float)(_stopLevel - GuardRules.Flat) * StopPerMetre);
            Plugin.Write.LogInfo($"high water: stopping from {_stopLevel:F1}");
        }

        /// <summary>The put-back waits for views no longer: what isn't home is left to the clean-up.</summary>
        internal static void Enough()
        {
            if (On) _enough = true;
        }

        /// <summary>The sea flat and everything put back.</summary>
        /// <param name="atOnce">Without waiting for views.</param>
        internal static void End(bool atOnce)
        {
            if (!On) return;
            _atOnce |= atOnce;
            if (_back != null) return;
            _stopFrom = -1f;
            SafeGround.Need = double.NaN;
            _back = new PutBackRules(Take, (step, e) => Plugin.Write.LogError($"high water: {step} wasn't put back: {e}"));
        }

        internal static void FixedStep()
        {
            long began = Stopwatch.GetTimestamp();
            Stepped();
            Cost.Add(Cost.Slot.HighWater, began);
        }

        private static void Stepped()
        {
            if (!On)
            {
                if (Debris.Any) Debris.Step();
                Mess.Step();
                // What the last high water left waiting. No hooks and no sea any more, so a fault here is only told of.
                if (Guard.Waits == 0) return;
                try { Guard.Step(); }
                catch (Exception e)
                {
                    if (!_told) Plugin.Write.LogError($"high water: waiting things: {e}");
                    _told = true;
                }
                return;
            }
            try
            {
                if (_broke != null)
                {
                    _broke = null;
                    ClimbOn.End();
                    Floaters.LetGo();
                    Weather.ModSea.Lower();
                    End(true);
                }
                // In a raised sea nobody would float any more. Not during the put-back: that would end its wait for views.
                if (_back == null && Weather.ModSea.Failed) StopSoon();
                if (_stopFrom >= 0f)
                {
                    double share = (Time.fixedTime - _stopFrom) / _stopOver;
                    if (share >= 1) End(true);
                    else if (!Weather.ModSea.Raise(PutBackRules.Eased(_stopLevel, share))) End(true);
                }
                // Its own try: a fault in the guard must not stop the put-back.
                try { Guard.Step(); }
                catch (Exception e) { Fail(e); }
                // Each with its own catch: a fault in the floating stops the floating only.
                Currents.Strength = Tuning.FloatCurrent;
                Currents.Step(Rate, Time.fixedDeltaTime, Time.fixedTime);
                Floaters.Step();
                Debris.Step();
                Mess.Step();
                if (_back == null) ClimbOn.Step();
                if (_back == null) return;
                _back.Run();
                if (_back.Done) _back = null;
            }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>The mod is going: at once, as far as the objects are still there.</summary>
        internal static void Quit() => Drop(true);

        // Also from inside the game's own calls, so the sea is lowered in the next physics step.
        private static void Fail(Exception e)
        {
            if (_failed) return;
            _failed = true;
            _broke = e;
            Plugin.Write.LogError($"high water stopped after an error: {e}");
        }

        private static bool Take(PutBackRules.Step step)
        {
            switch (step)
            {
                case PutBackRules.Step.Flat:
                    // Before the water goes: cars and things are free of us as the game's own put-back finds them.
                    ClimbOn.End();
                    Floaters.LetGo();
                    Weather.ModSea.Lower();
                    _flat = true;
                    return true;
                case PutBackRules.Step.MoveBack:
                    if (_atOnce) return Guard.MoveBack(true);
                    return _enough || !Guard.AnyDisplaced();
                case PutBackRules.Step.MoveSunk:
                    Guard.MoveSunk();
                    return true;
                case PutBackRules.Step.Flags:
                    Guard.GiveBack(_atOnce);
                    return true;
                case PutBackRules.Step.DryPlaces:
                    DryPlaces.Drop();
                    return true;
                default:
                    Floaters.UnweighAll(Guard.IsDue);
                    Fired.On = false;
                    _atOnce = _enough = _flat = false;
                    Wet = null;
                    Weather.ModSea.Drift = null;
                    Rate = 0;
                    DebrisFrom = double.NaN;
                    SafeRespawn.Clear();
                    OneWater.Clear();
                    Plugin.Write.LogInfo($"high water: over, {Guard.Waits} things still wait");
                    return true;
            }
        }

        // The world or the mod is going: nothing is waited for. A world that loads finds everything anew.
        private static void Drop(bool quitting)
        {
            Try(Floaters.LetGo);
            Try(Floaters.Forget);
            Try(ClimbOn.Forget);
            Try(Mess.Clear);
            Try(Hanging.End);
            Try(Debris.Clear);
            Try(() => Weather.ModSea.Drift = null);
            Rate = 0;
            DebrisFrom = double.NaN;
            if (On)
            {
                Try(Weather.ModSea.Lower);
                if (quitting) Try(() => Guard.GiveBack(true));
                Try(DryPlaces.DropWithWorld);
                Try(SafeRespawn.Clear);
                Try(OneWater.Clear);
                Fired.On = false;
            }
            // Also with high water long over: a world that loads has its things anew.
            if (quitting) Try(Guard.Quit);
            Try(Guard.Forget);
            _back = null;
            _broke = null;
            _atOnce = _enough = _flat = _failed = _told = false;
            _stopFrom = -1f;
            Wet = null;
        }

        private static void Try(Action step)
        {
            try { step(); }
            catch (Exception e) { Plugin.Write.LogError($"high water: not put back: {e}"); }
        }
    }
}
