using System;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The game is asked to keep the plant's chunk loaded while a leak lasts: the worker there is copied, and the
    /// copies are drawn with the chunk's meshes and materials (<see cref="TruckRules.Fetching"/>). The host's.</summary>
    internal static class GooFetch
    {
        internal static readonly Vector3 Source = new Vector3(-736.2f, 70.8f, -217.7f);
        // The ground is there within 850 m of a player.
        private const float Near = 250f, Off = 700f;

        private static bool _held, _borrowed, _stopped, _said;
        private static int _asked;
        private static float _askedAt, _backAt, _next, _checkAt;

        internal static bool Held => _held;
        internal static bool Failed { get; private set; }

        private static Vector2Int Chunk
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get => WorldManager.WorldToChunkSpace(Source);
        }

        /// <summary>The plant's scene is in: asked for is not enough.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool SceneThere() =>
            UnitySingleton<WorldManager>.InstanceExists && UnitySingleton<WorldManager>.Instance.IsSceneChunkLoaded(Chunk);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Loaded() =>
            UnitySingleton<WorldManager>.InstanceExists && UnitySingleton<WorldManager>.Instance.IsChunkLoaded(Chunk);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Valid() =>
            UnitySingleton<WorldManager>.InstanceExists && UnitySingleton<WorldManager>.Instance.IsChunkValid(Chunk);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Keep()
        {
            if (UnitySingleton<WorldManager>.InstanceExists) UnitySingleton<WorldManager>.Instance.AddKeepChunkLoaded(Chunk);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Unkeep()
        {
            if (UnitySingleton<WorldManager>.InstanceExists) UnitySingleton<WorldManager>.Instance.RemoveKeepChunkLoaded(Chunk);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool InBorrowed(Vector3 at) => WorldManager.WorldToChunkSpace(at) == Chunk;

        /// <summary>A borrowed chunk has no terrain under it: nothing is to be judged there.</summary>
        internal static bool Borrowed(Vector3 at) => _borrowed && InBorrowed(at);

        internal static void Step(float now)
        {
            if (_stopped || now < _next) return;
            _next = now + 0.25f;
            if (_borrowed || _held)
            {
                float nearest = float.MaxValue;
                var players = Net.LocalPlayers;
                for (int i = 0; i < players.Count; i++)
                    if (players[i].Position.HasValue) nearest = Mathf.Min(nearest, Vector3.Distance(players[i].Position.Value, Source));
                if (nearest <= Near) _borrowed = false;
                else if (_held && nearest > Off && nearest < float.MaxValue) _borrowed = true;
                if (_borrowed && !_held && (!Loaded() || now - _backAt > 5f)) _borrowed = false;
            }
            bool there = !_held && Loaded(), template = GooCrew.Template;
            // Copied, and the chunk has gone since: nothing is left to draw the copy with. Always asked before it is kept.
            if (template && !_held && (GooEvent.Live || now >= _checkAt))
            {
                _checkAt = now + 2f;
                if (!GooCrew.Whole())
                {
                    Plugin.Write.LogInfo("the worker's copy went with the plant's chunk");
                    GooCrew.Unlearn();
                    template = false;
                }
            }
            // Also for the workers still about after the leak.
            bool live = (GooEvent.Live || template && GooCrew.Count > 0) && TruckRules.Crew && !GooTrucks.Off && ModWorld.Kind == WorldKind.Island;
            var what = TruckRules.Fetching(template, live, _held, there, GooCrew.Spent, now - _askedAt, now - _backAt, _asked);
            Failed = what == TruckRules.Fetch.Failed;
            if (what == TruckRules.Fetch.Ask)
            {
                if (!Valid())
                {
                    _asked = TruckRules.FetchTries;
                    return;
                }
                _asked++;
                _held = _borrowed = true;
                _askedAt = now;
                GooCrew.TryAgain();
                // Last: noted first, so one remove always follows.
                Keep();
                Plugin.Write.LogInfo($"goo workers: the plant's chunk is asked for, try {_asked}");
            }
            else if (what == TruckRules.Fetch.Keep)
            {
                _held = true;
                if (!there) _borrowed = true;
                _askedAt = now;
                Keep();
                Plugin.Write.LogInfo("goo workers: the plant's chunk stays while they are needed");
            }
            else if (what == TruckRules.Fetch.Back)
            {
                Release();
                _backAt = now;
                Plugin.Write.LogInfo(FormattableString.Invariant(
                    $"goo workers: the plant's chunk is given back after {now - _askedAt:F1} s, {(template ? "the worker copied" : "no worker copied")}"));
            }
            else if (Failed && !_said)
            {
                _said = true;
                Plugin.Write.LogInfo("goo workers: none to copy, the engines come alone");
            }
        }

        /// <summary><see cref="Step"/> threw: the chunk goes back and no more is asked in this world.</summary>
        internal static void Broke(Exception e)
        {
            Plugin.Write.LogWarning("goo workers: the plant's chunk can't be borrowed: " + e);
            try { Release(); }
            catch (Exception) { }
            _stopped = true;
            Failed = true;
        }

        private static void Release()
        {
            if (!_held) return;
            _held = false;
            Unkeep();
        }

        /// <summary>A leak begins.</summary>
        internal static void Wake()
        {
            _checkAt = 0f;
            if (GooCrew.Template && GooCrew.Whole()) return;
            _asked = 0;
            Failed = _said = false;
            _backAt = _next = 0f;
        }

        /// <summary>The world is going.</summary>
        internal static void Forget()
        {
            try { Release(); }
            catch (Exception) { }
            _held = _borrowed = _stopped = _said = false;
            Failed = false;
            _asked = 0;
            _askedAt = _backAt = _next = _checkAt = 0f;
        }
    }
}
