using System;
using System.Collections.Generic;
using System.Linq;
using Disasters.Water;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Flood
{
    /// <summary>The flood on the game's side: asked for in a frame, begun and run in the physics step, over when the last
    /// thing is back.</summary>
    internal static class FloodEvent
    {
        private sealed class Request
        {
            internal uint Seed;
            internal FloodWish Wish;
            internal double Fast;
            internal ModPlayer Presser;
        }

        private const float Shown = 6f;

        private static Request _asked;
        private static FloodRun _run;
        /// <summary>The storm the run has last asked of the sea.</summary>
        private static double? _blows;
        private static StormAgain _storm;
        private static bool _siren, _failed, _onJob;
        private static Vector3 _from;
        private static float _afterAt, _nextLook, _rateAt;
        private static double _rateLevel;
        private static readonly HashSet<uint> Known = new HashSet<uint>();

        /// <summary>For the self-test: the one that runs, or null.</summary>
        internal static FloodRun Run => _run;

        /// <summary>From the press until the last thing is back.</summary>
        internal static bool Live => _asked != null || _run != null;
        internal static bool StormWanted => _run != null && _run.StormWanted;
        internal static bool Warned => _run != null && _run.Warned;
        internal static double WarningLevel => _run?.WarningLevel ?? 0;
        /// <summary>Seconds it still wants the storm.</summary>
        internal static double StormNeeded => StormWanted ? _run.Plan.Begins(FloodPhase.Fall) - _run.Age : 0;
        /// <summary>Its warning has the sirens, and from where they start.</summary>
        internal static bool Siren => _siren;
        internal static Vector3 From => _from;
        /// <summary>How many have begun, ever: one asked for has begun when this has grown.</summary>
        internal static int Begun { get; private set; }
        /// <summary>No flood can be held in this world any more.</summary>
        internal static bool Broken => _failed || HighWater.Failed;
        /// <summary>The next one would start from the water's level: the sea goes down and nothing is put back yet.</summary>
        internal static bool GoesOn => _run != null && _run.GoesDown && HighWater.On && HighWater.Putting == null;

        /// <summary>The sea as the next one would find it, or null.</summary>
        internal static FloodStart? Now =>
            GoesOn ? new FloodStart(Weather.ModSea.Level, _run.Stopped != FloodStop.None ? HighWater.StopSpeed : _run.Speed)
                   : (FloodStart?)null;

        /// <summary>Why the last summon started nothing, or null.</summary>
        internal static string LastRefusal { get; private set; }

        internal static void Bind() => ModWorld.Unloading += _ =>
        {
            bool ran = _run != null;
            _asked = null;
            Over();
            if (ran) Storm.End();
            _failed = false;
        };

        /// <summary>The mod is going.</summary>
        internal static void Quit()
        {
            bool ran = _run != null;
            _asked = null;
            Over();
            if (ran) Storm.End();
        }

        // ------------------------------------------------------------------ starting

        /// <summary>Why none can be called now, or null. Changes nothing.</summary>
        internal static string Refusal(ModPlayer presser) => FloodRefusals.Of(Facts(presser));

        /// <summary>For one that comes by itself.</summary>
        internal static bool CanStart(out string why) => FloodRefusals.CanStart(Facts(null), Jobs.Now(), out why);

        private static FloodFacts Facts(ModPlayer presser) => new FloodFacts
        {
            Active = Settings.ActiveHere, Online = OnlineGate.Allows(out var reason) ? null : reason ?? "Not in this online game",
            Island = ModWorld.Kind == WorldKind.Island, Floods = Settings.Floods.Value,
            Failed = _failed || HighWater.Failed || Weather.ModSea.Failed, GoingDown = _asked == null && _run != null && _run.GoesDown,
            Mapped = Weather.ModSea.Mapped, Live = Live, PuttingBack = HighWater.Putting != null || _run != null && _run.Phase == FloodPhase.After,
            HighWaterOn = HighWater.On, Asked = presser != null, Player = presser != null ? Engine.Read(presser) : default,
        };

        internal static bool Start(uint seed)
        {
            if (!CanStart(out _)) return false;
            Ask(seed, AsSet(Settings.FloodSize.Value), 1, null);
            return true;
        }

        /// <summary>The world's own flood, of this size.</summary>
        private static FloodWish AsSet(FloodSize size) =>
            new FloodWish { Size = size, Length = Settings.FloodLength.Value, High = FloodPlan.High, Waves = 2 };

        /// <summary>A flood a player asked for, as the world has it but for the size. It begins in the next physics step.</summary>
        internal static bool Summon(ModPlayer presser, uint? seed = null, FloodSize? size = null, double fast = 1) =>
            Summon(presser, AsSet(size ?? Settings.FloodSize.Value), seed, fast);

        /// <summary>The same with everything about it chosen.</summary>
        internal static bool Summon(ModPlayer presser, FloodWish wish, uint? seed = null, double fast = 1)
        {
            LastRefusal = null;
            var refusal = Refusal(presser);
            if (refusal != null)
            {
                LastRefusal = refusal;
                Plugin.Write.LogInfo($"no flood: {refusal}");
                if (presser != null) Tell(presser, refusal);
                ModMenu.Refresh();
                return false;
            }
            Ask(seed ?? (uint)DateTime.UtcNow.Ticks, wish, fast, presser);
            return true;
        }

        private static void Ask(uint seed, FloodWish wish, double fast, ModPlayer presser)
        {
            _asked = new Request { Seed = seed, Wish = wish, Fast = fast, Presser = presser };
            // The last one's put-back ends first, in a few physics steps.
            if (HighWater.Putting != null) HighWater.Enough();
            ModMenu.Refresh();
        }

        private static void Begin()
        {
            var asked = _asked;
            // Before anything in the world changes; once per loaded world, whichever disaster comes first.
            ObjectCatch.BackupOnce();
            if (!HighWater.Begin(at => Weather.ModSea.Depth(at.x, at.z) > 0.05, out var why, asked.Seed))
            {
                _asked = null;
                LastRefusal = why;
                Plugin.Write.LogInfo($"no flood: {why}");
                if (asked.Presser != null) Tell(asked.Presser, FloodTexts.NoFlood + why);
                ModMenu.Refresh();
                return;
            }
            var wish = asked.Wish;
            Started(asked, new FloodPlan(asked.Seed, wish.Size, wish.Length, wish.High, wish.Waves), false);
        }

        // The sea is still up: only the run is replaced. High water stays on with all it remembers.
        private static void TakeOver()
        {
            var asked = _asked;
            // Read first: going on ends the stop whose speed it is.
            var now = Now;
            if (now == null || !HighWater.Resume())
            {
                _asked = null;
                Plugin.Write.LogInfo("no flood: the water can't go on from here");
                ModMenu.Refresh();
                return;
            }
            var wish = asked.Wish;
            Started(asked, new FloodPlan(asked.Seed, wish.Size, wish.Length, wish.High, wish.Waves, now), true);
        }

        /// <param name="again">It takes over from the one before.</param>
        private static void Started(Request asked, FloodPlan plan, bool again)
        {
            var wish = asked.Wish;
            var from = again ? $"goes on from {Weather.ModSea.Level:F1} at {plan.RateAt(0):F2} m/s, " : "";
            // Before there is a run: its own warning would count as one that is on.
            _siren = plan.WarningTime > 0 && Sirens.Free;
            _from = (asked.Presser?.Position ?? Net.LocalPlayers.Select(p => p.Position).FirstOrDefault(p => p.HasValue)) ?? Vector3.zero;
            _run = new FloodRun(plan, asked.Fast);
            Begun++;
            // The road: planks and crates come from a few decimetres of water in the street.
            HighWater.DebrisFrom = plan.Streets - 0.5;
            if (!again)
            {
                _rateAt = Time.fixedTime;
                _rateLevel = Weather.ModSea.Level;
            }
            _asked = null;
            _storm = default;
            _onJob = Jobs.Now() != JobKind.None;
            _nextLook = 0f;
            if (!again) Known.Clear();
            foreach (var player in Net.LocalPlayers) Known.Add(player.NetworkId);
            SafeGround.Need = Math.Max(plan.Peak, Weather.ModSea.Level);
            _blows = plan.Storm(0);
            Weather.ModSea.Ask(_blows);
            Weather.ModSea.Swim = Tired.Lift;
            Storm.Request();
            bool heard = _siren && Sirens.Audible;
            All(!again ? heard ? FloodTexts.WarningSirens : FloodTexts.WarningQuiet
                : plan.Lowers ? FloodTexts.Lower : heard ? FloodTexts.AgainSirens : FloodTexts.Again);
            Plugin.Write.LogInfo($"flood: {from}{plan.Size}, seed {asked.Seed}, peak {plan.Peak:F1}, " +
                $"length {wish.Length:F2}, stays {plan.Stay:F0} s, waves {plan.Waves:F1}{(asked.Fast > 1 ? $", x{Math.Min(asked.Fast, FloodRun.MostFast):F0} after the warning (testing)" : "")}; " +
                string.Join(", ", new[] { FloodPhase.Climb, FloodPhase.Streets, FloodPhase.High, FloodPhase.Fall, FloodPhase.After }
                    .Select(p => $"{p} at {plan.Begins(p):F0} s")) + (_siren ? "; with sirens" : "")
                + (again ? $"; {Guard.Count} things remembered" : ""));
            ModMenu.Refresh();
        }

        // ------------------------------------------------------------------ running

        /// <summary>Right before <see cref="HighWater.FixedStep"/>.</summary>
        internal static void FixedStep()
        {
            try
            {
                if (_run != null && !HighWater.On) Over();
                if (_asked != null)
                {
                    if (_run == null) Begin();
                    else if (HighWater.Putting == null) TakeOver();
                    // Else the last one's put-back ends first.
                }
                if (_run == null) return;
                if (!HighWater.On)
                {
                    Over();
                    return;
                }
                if (HighWater.Failed) Stop(FloodStop.Error);
                if (_run.Step(Time.fixedDeltaTime)) Entered(_run.Phase);
                // Our own storm stays in the sky through High, and alone would hold the sea up.
                bool stopped = _run.Stopped != FloodStop.None;
                bool tornado = Engine.Vortexes.Any(v => !v.Vortex.Entry.EndedAt.HasValue);
                // With less than the storm's own waves chosen, the storm in the sky would hold them up.
                bool own = _run.Age >= _run.Plan.WavesUntil || _run.Plan.Waves < 2;
                Weather.ModSea.Settle((stopped || own) && Storm.State == StormState.Ours && !tornado, stopped ? 30 : 0);
                // Not once it is stopped: that has handed the waves back for good.
                var blows = _run.Plan.Storm(_run.Age);
                if (!stopped && blows != _blows)
                {
                    _blows = blows;
                    Weather.ModSea.Ask(blows);
                }
                if (_run.Stopped == FloodStop.None && _run.Phase < FloodPhase.After) HighWater.Level(_run.Plan.LevelAt(_run.Age));
                float past = Time.fixedTime - _rateAt;
                if (past >= 1f)
                {
                    HighWater.Rate = (Weather.ModSea.Level - _rateLevel) / past;
                    _rateLevel = Weather.ModSea.Level;
                    _rateAt = Time.fixedTime;
                }
                if (HighWater.Putting == null) SafeGround.Need = _run.Need(Weather.ModSea.Level);
                if (_run.Phase == FloodPhase.After && Time.fixedTime - _afterAt >= FloodRun.AfterAtMost) HighWater.Enough();
                if (_failed) return;
                Tired.Step(Time.fixedDeltaTime, Settings.FloodSwim.Value,
                           (player, spent) => Tell(player, spent ? FloodTexts.Spent : FloodTexts.Tired));
                Townsfolk.Step();
                // The city's streets, whatever the flood: a beach one leaves the city dry.
                if (Weather.ModSea.Level > FloodPlan.CityStreets - 1) WetTraffic.Stop();
                if (_storm.Due(Engine.Clock.Now) && StormWanted) Storm.Request();
            }
            catch (Exception e) { Fail(e); }
        }

        private static void Entered(FloodPhase phase)
        {
            Plugin.Write.LogInfo($"flood: {phase} at age {_run.Age:F0}, level {Weather.ModSea.Level:F1}");
            switch (phase)
            {
                case FloodPhase.High:
                    Mess.Covered();
                    // One that only went down to its peak never stopped rising.
                    if (!_run.Plan.Lowers) All(FloodTexts.High);
                    break;
                case FloodPhase.Fall:
                    // Read before the storm is released: with a tornado out or the game's own storm it isn't over.
                    All(Engine.Vortexes.Any(v => !v.Vortex.Entry.EndedAt.HasValue) || Storm.State == StormState.Borrowed
                        ? FloodTexts.FallInStorm : FloodTexts.Fall);
                    break;
                case FloodPhase.After:
                    _afterAt = Time.fixedTime;
                    HighWater.End(false);
                    All(FloodTexts.Over);
                    break;
            }
            ModMenu.Refresh();
        }

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (_run == null) return;
            try
            {
                if (_failed) return;
                Townsfolk.Draw();
                Floaters.Frame(Time.unscaledDeltaTime);
                if (Time.unscaledTime < _nextLook) return;
                _nextLook = Time.unscaledTime + 1f;
                foreach (var player in Net.LocalPlayers)
                    if (Known.Add(player.NetworkId)) Tell(player, FloodTexts.Joined);
                bool onJob = Jobs.Now() != JobKind.None;
                if (onJob && !_onJob)
                    foreach (var player in Net.LocalPlayers)
                        if (Jobs.Working(player)) Tell(player, FloodTexts.Job);
                _onJob = onJob;
                long began = System.Diagnostics.Stopwatch.GetTimestamp();
                WetTraffic.Look();
                Cost.Add(Cost.Slot.TrafficLook, began);
            }
            catch (Exception e) { Fail(e); }
        }

        // ------------------------------------------------------------------ stopping

        internal static void Stop(FloodStop why)
        {
            if (_asked != null)
            {
                _asked = null;
                Plugin.Write.LogInfo("flood: called off before it began");
                ModMenu.Refresh();
                // Asked for while the last one was still there: that one is stopped as well.
                if (_run == null) return;
            }
            if (_run == null) return;
            if (_run.Phase == FloodPhase.After)
            {
                HighWater.End(true);
                return;
            }
            bool warning = _run.Phase == FloodPhase.Warning;
            if (!_run.Stop(why)) return;
            Plugin.Write.LogInfo($"flood: stopped ({why}) at age {_run.Age:F0}, level {Weather.ModSea.Level:F1}");
            Weather.ModSea.Ask(null);
            // A warning with the water still up, as after a hand-over, has something to end.
            bool flat = warning && Weather.ModSea.Level < 7.5;
            All(why == FloodStop.Error ? FloodTexts.Error
                : why == FloodStop.Friend ? (flat ? FloodTexts.FriendInWarning : FloodTexts.Friend)
                : flat ? FloodTexts.CalledOff : FloodTexts.Ending);
            if (flat) HighWater.End(true);
            else HighWater.StopSoon();
            ModMenu.Refresh();
        }

        /// <summary>The weather was changed, as by sleeping.</summary>
        internal static void StormLost()
        {
            if (StormWanted) _storm.Lost(Engine.Clock.Now);
        }

        // Harmless when called twice. Each on its own, so one that fails leaves the rest.
        private static void Over()
        {
            if (_run == null) return;
            Try(() => Weather.ModSea.Ask(null));
            Try(() => Weather.ModSea.Settle(false, 0));
            Try(() => Weather.ModSea.Swim = null);
            Try(Tired.Clear);
            Try(Townsfolk.Back);
            Try(WetTraffic.Back);
            _run = null;
            _siren = false;
            _storm = default;
            Known.Clear();
            Plugin.Write.LogInfo("flood: over");
            Try(() => ModMenu.Refresh());
        }

        private static void Try(Action step)
        {
            try { step(); }
            catch (Exception e) { Plugin.Write.LogError($"flood: not put back: {e}"); }
        }

        // Once in a world: the flood ends, and no other starts until the world is loaded again.
        private static void Fail(Exception e)
        {
            if (_failed) return;
            _failed = true;
            Plugin.Write.LogError($"The flood stopped after an error: {e}");
            _asked = null;
            // Nothing of it looks after swimmers any more, so nobody stays tired.
            Try(() => Weather.ModSea.Swim = null);
            Try(() => Stop(FloodStop.Error));
        }

        // ------------------------------------------------------------------ text

        private static void All(string text)
        {
            foreach (var player in Net.LocalPlayers) Tell(player, text);
        }

        private static void Tell(ModPlayer player, string text) =>
            ModNotify.Show(Plugin.Instance, player, ModNotifyPlace.UpperCenter, text, new ModNotifyOptions { Seconds = Shown });

        internal static string Debug() =>
            _run == null ? (_asked != null ? "flood: asked for" : "flood: none")
            : $"flood: {_run.Phase} age {_run.Age:F0}, level {Weather.ModSea.Level:F2}, {_run.Plan.RateAt(_run.Age):F3} m/s, peak {_run.Plan.Peak:F1}" +
              (_run.Stopped != FloodStop.None ? $", stopped ({_run.Stopped})" : "") +
              $"; {Townsfolk.Count} people hidden, {WetTraffic.Taken} cars taken; swimming: {Tired.Debug()}";
    }
}
