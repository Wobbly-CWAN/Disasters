using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Tornados that come by themselves, in free roam, never while a player is on a job.</summary>
    internal static class RandomEvents
    {
        private const double Every = 1;

        /// <summary>For the self-test: nothing comes by itself.</summary>
        internal static bool Off;
        /// <summary>For the self-test: how much faster the clock of the gaps runs.</summary>
        internal static double Speed = 1;
        /// <summary>How many events have started by themselves.</summary>
        internal static int Events { get; private set; }

        internal static EventSchedule Schedule { get; private set; } = new EventSchedule((uint)DateTime.UtcNow.Ticks);

        private static double _passed;
        private static uint _seed = (uint)(DateTime.UtcNow.Ticks >> 16);
        private static bool _broken;

        internal static void Tick(float seconds)
        {
            if (Off || _broken) return;
            _passed += seconds;
            if (_passed < Every) return;
            double step = _passed * Speed;
            _passed = 0;
            try { Step(step); }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogError($"Random tornados stopped after an error: {e}");
            }
        }

        internal static string Debug() => Off ? "random: off (test)"
            : $"random: {Settings.Frequency.Value}, next in {Schedule.Left(Settings.Frequency.Value):F0} s of free roam, storm {Storm.State}";

        /// <summary>For the self-test: a fresh schedule.</summary>
        internal static void Reset(uint seed)
        {
            Schedule = new EventSchedule(seed);
            Events = 0;
        }

        internal static bool Eligible()
        {
            if (!Settings.ActiveHere || !Settings.Tornados.Value || ModWorld.Kind != WorldKind.Island || !ModWorld.IsFreeRoam
                || !OnlineGate.Allows(out _)) return false;
            bool anyone = false;
            foreach (var player in Net.LocalPlayers)
            {
                anyone = true;
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var employment = controller != null ? controller.GetPlayerControllerEmployment() : null;
                if (employment != null && employment.GetActiveJob() != null) return false;
            }
            return anyone;
        }

        private static void Step(double seconds)
        {
            bool eligible = Eligible();
            var weather = ModWorld.Kind == WorldKind.Island ? Storm.Find() : null;
            bool natural = weather && weather.IsStorm() && Storm.State != StormState.Ours;
            var trigger = Schedule.Tick(seconds, Settings.Frequency.Value, eligible, Engine.Vortexes.Count > 0, natural);
            if (trigger == EventTrigger.None) return;
            if (Engine.Refusal(null) != null) { Schedule.Nobody(); return; }

            var players = new List<TargetPlayer>();
            var points = new List<Point2>();
            foreach (var p in Net.LocalPlayers)
            {
                var read = Engine.Read(p);
                read.Place = Engine.PlaceOf(p);
                players.Add(read);
                if (read.HasPosition && !read.Dead) points.Add(read.Point);
            }
            uint seed = _seed += 0x9e3779b9u;
            var members = RandomEvent.Build(seed, players, Settings.MostAtOnce.Value, Settings.Supertornados.Value, Ground.Terrain, points);
            if (members.Count == 0) { Schedule.Nobody(); return; }
            int started = 0;
            // The whole group waits for the first one's warning, so their own spacing stays. The sirens are for that one
            // warning: the later ones have none of their own.
            double warning = Warning.Seconds();
            foreach (var m in members)
                if (Engine.Start(m.Plan, -m.Plan.Buildup - m.Delay - warning, m.Target, warning, siren: m.Delay <= 0)) started++;
            if (started == 0) { Schedule.Nobody(); return; }
            Schedule.Started();
            Events++;
            Plugin.Write.LogInfo($"random event ({trigger}): {string.Join(", ", members.ConvertAll(m => m.Plan.Kind.ToString()))}, {started} started");
            Storm.Request();
        }
    }
}
