using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Disasters.Flood;
using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>Disasters that come by themselves: one timer for all of them, kept per world.</summary>
    internal static class RandomEvents
    {
        private const double Every = 1, SaveEvery = 300;

        /// <summary>For the self-test: nothing comes by itself.</summary>
        internal static bool Off;
        /// <summary>For the self-test: how much faster the timer's clock runs.</summary>
        internal static double Speed = 1;
        /// <summary>How many have started by themselves.</summary>
        internal static int Events { get; private set; }

        internal static DisasterTimer Timer { get; private set; } = new DisasterTimer((uint)DateTime.UtcNow.Ticks);

        private static readonly IdleRule _idle = new IdleRule();
        private static readonly double[] _shares = new double[4];
        private static readonly Func<DisasterKind, bool> _can = Can;
        private static readonly Func<string, ModWorldStoreVerdict> _check = Check;
        private static ModWorldStore _store;
        private static bool _known, _broken, _floodBroken;
        // How many floods had begun when one was asked for, until it is seen to have begun or not.
        private static int? _asked;
        private static DisasterKind _askedKind;
        private static double _passed, _unsaved;
        private static uint _seed = (uint)(DateTime.UtcNow.Ticks >> 16);

        internal static void Bind(ToolkitMod mod)
        {
            _store = ModWorldStore.For(mod, "cwan.disasters.timer.txt", _check);
            _store.Changed += Loaded;
            ModWorld.Unloading += _ =>
            {
                Save();
                _known = false;
                Timer = new DisasterTimer(NextSeed());
                _idle.Clear();
                _asked = null;
                _floodBroken = false;
                _unsaved = 0;
            };
        }

        private static ModWorldStoreVerdict Check(string text)
        {
            var state = TimerText.Check(text);
            return state == TextState.Good ? ModWorldStoreVerdict.Good
                : state == TextState.Newer ? ModWorldStoreVerdict.Newer : ModWorldStoreVerdict.Damaged;
        }

        // Also raised for write errors: only the first look after a load takes the file.
        private static void Loaded()
        {
            if (_known || !_store.IsLoaded) return;
            _known = true;
            Timer = TimerText.Read(_store.Text, NextSeed()) ?? new DisasterTimer(NextSeed());
            Plugin.Write.LogInfo($"disaster timer: {Settings.HowOften.Value}, {100 * Timer.Waited / Timer.Gap:F0} % of the gap waited");
        }

        private static void Save()
        {
            if (Off || !_known) return;
            string text = TimerText.Write(Timer);
            // False for a newer or blocked file: the timer runs on in memory.
            if (text != _store.Text) _store.Save(text);
        }

        internal static void Tick(float seconds)
        {
            if (Off || _broken) return;
            _passed += seconds;
            if (_passed < Every) return;
            double real = _passed;
            _passed = 0;
            try { Step(real * Speed, real); }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Write.LogError($"Random disasters stopped after an error: {e}");
            }
        }

        internal static string Debug()
        {
            if (Off) return "random: off (test)";
            var pace = Settings.HowOften.Value;
            string why = !Eligible() ? "not counted" : _idle.Away ? "away" : Paused() ? "paused" : Live() ? "live"
                : Timer.Resting > 0 ? "rest" : "none";
            string left = pace == Pace.Off ? "never" : $"{Timer.Left(pace) / 60:F1} min";
            return $"random: {pace}, {100 * Timer.Waited / Timer.Gap:F0} % waited, {left} left, held {Timer.Held?.ToString() ?? "none"}, " +
                   $"waits for: {why}; {Jobs.Debug()}";
        }

        /// <summary>For the self-test: a fresh timer, without the first rest.</summary>
        internal static void Reset(uint seed)
        {
            Timer = new DisasterTimer(seed);
            Timer.NoRest();
            _idle.Clear();
            _asked = null;
            _floodBroken = false;
            Events = 0;
        }

        /// <summary>This is time in which disasters may come.</summary>
        internal static bool Eligible()
        {
            if (!Settings.ActiveHere || ModWorld.Kind != WorldKind.Island || !ModWorld.IsFreeRoam || !OnlineGate.Allows(out _)) return false;
            return Net.LocalPlayers.Count > 0 && JobRules.Comes(Jobs.Now());
        }

        private static bool Live() => Engine.Vortexes.Count > 0 || FloodEvent.Live || Water.HighWater.On
                                     || Goo.GooEvent.Sputtering;

        private static void Step(double seconds, double real)
        {
            foreach (var player in Net.LocalPlayers)
                if (player.Position is Vector3 at) _idle.Saw((int)player.NetworkId, at.x, at.y, at.z);
            _idle.Pass(real);

            if (_asked != null)
            {
                if (FloodEvent.Begun != _asked)
                {
                    _asked = null;
                    Came(_askedKind);
                }
                else if (FloodEvent.Live) return;
                else
                {
                    // Its begin failed: no more of them in this world. Called off by a game mode isn't a failure.
                    if (Settings.ActiveHere) _floodBroken = true;
                    _asked = null;
                }
            }

            bool counts = Eligible() && !_idle.Away && !Paused();
            double was = Timer.Waited;
            var kind = Timer.Tick(seconds, Settings.HowOften.Value, counts, Live(), Shares(), _can);
            if (Timer.Waited > was)
            {
                _unsaved += real;
                if (_unsaved >= SaveEvery)
                {
                    _unsaved = 0;
                    Save();
                }
            }
            if (kind != null) Come(kind.Value);
        }

        private static double[] Shares()
        {
            bool tornados = Settings.Tornados.Value && !Engine.Broken;
            _shares[(int)DisasterKind.Tornado] = tornados ? Settings.ChanceTornado.Value : 0;
            _shares[(int)DisasterKind.Supertornado] = tornados && Settings.Supertornados.Value ? Settings.ChanceSupertornado.Value : 0;
            _shares[(int)DisasterKind.Flood] = Settings.Floods.Value && !FloodEvent.Broken && !_floodBroken ? Settings.ChanceFlood.Value : 0;
            _shares[(int)DisasterKind.Tsunami] = Settings.Tsunamis.Value && !FloodEvent.Broken && !_floodBroken ? Settings.ChanceTsunami.Value : 0;
            return _shares;
        }

        private static bool Can(DisasterKind kind)
        {
            var players = Engine.Players(true);
            if (players.Exists(p => p.InCutscene)) return false;
            if (kind == DisasterKind.Tsunami) return FloodEvent.CanStartTsunami(out _) && players.Exists(p => p.HasPosition && !p.Dead);
            if (kind == DisasterKind.Flood) return FloodEvent.CanStart(out _) && players.Exists(p => p.HasPosition && !p.Dead);
            return Engine.Refusal(null, Tornado(kind)) == null && players.Exists(p => Targets.Tier(p) != TargetTier.None);
        }

        private static TornadoKind Tornado(DisasterKind kind) => kind == DisasterKind.Supertornado ? TornadoKind.Super : TornadoKind.Normal;

        private static void Come(DisasterKind kind)
        {
            if (kind == DisasterKind.Flood || kind == DisasterKind.Tsunami)
            {
                int before = FloodEvent.Begun;
                if (kind == DisasterKind.Tsunami ? FloodEvent.StartTsunami(NextSeed()) : FloodEvent.Start(NextSeed()))
                {
                    _asked = before;
                    _askedKind = kind;
                }
                else Timer.NotNow();
                return;
            }

            var players = Engine.Players(true);
            var points = new List<Point2>();
            foreach (var p in players)
                if (p.HasPosition && !p.Dead) points.Add(p.Point);
            var members = RandomEvent.Build(NextSeed(), players, Settings.MostAtOnce.Value, Tornado(kind), Ground.Terrain, points);
            int started = 0;
            // The whole group waits for the first one's warning, so their own spacing stays. The sirens are for that one
            // warning: the later ones have none of their own.
            double warning = Warning.Seconds();
            foreach (var m in members)
                if (Engine.Start(m.Plan, -m.Plan.Buildup - m.Delay - warning, m.Target, warning, siren: m.Delay <= 0)) started++;
            if (started == 0)
            {
                Timer.NotNow();
                return;
            }
            Came(kind);
            Storm.Request();
        }

        private static void Came(DisasterKind kind)
        {
            Timer.Started(Settings.HowOften.Value);
            Events++;
            _unsaved = 0;
            Save();
            Plugin.Write.LogInfo($"random disaster: {kind}");
        }

        private static uint NextSeed() => _seed += 0x9e3779b9u;

        // The game never stops time in its pause menu, so it is asked. A game without these leaves the timer running.
        private static bool Paused()
        {
            try { return MenuUp(); }
            catch (Exception) { return false; }
        }

        // Its own method: a game build without one of these types fails here, inside the try. GetRawInstance makes no menu.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool MenuUp()
        {
            var pause = UnitySingleton<UIPauseMenuCanvas>.GetRawInstance();
            if (pause && pause.IsShowing()) return true;
            var options = UnitySingleton<UIOptionsCanvas>.GetRawInstance();
            return options && options.IsShowing();
        }
    }
}
