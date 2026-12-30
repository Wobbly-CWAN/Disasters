using System;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>A leak begun far from the plant: the game is asked to keep the plant's chunk loaded for a few seconds, so
    /// that the worker there can be copied (<see cref="TruckRules.Fetching"/>). The host's.</summary>
    internal static class GooFetch
    {
        internal static readonly Vector3 Source = new Vector3(-736.2f, 70.8f, -217.7f);
        private const float Near = 250f;

        private static bool _held, _borrowed, _pinned, _stopped, _said;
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
            if (_borrowed)
            {
                var players = Net.LocalPlayers;
                for (int i = 0; i < players.Count; i++)
                    if (players[i].Position.HasValue && Vector3.Distance(players[i].Position.Value, Source) <= Near) _borrowed = false;
                if (_borrowed && !_held && (!Loaded() || now - _backAt > 5f)) _borrowed = false;
            }
            if (_checkAt > 0f && now >= _checkAt)
            {
                _checkAt = 0f;
                if (!GooCrew.Whole())
                {
                    Plugin.Write.LogWarning("the worker's copy lost its parts with the plant's chunk");
                    GooCrew.Unlearn();
                    _pinned = true;
                    _asked = 1;
                    _backAt = 0f;
                }
            }
            bool there = !_held && Loaded(), template = GooCrew.Template;
            bool live = GooEvent.Live && TruckRules.Crew && !GooTrucks.Off && ModWorld.Kind == WorldKind.Island;
            var what = TruckRules.Fetching(template, live, _held, there, GooCrew.Spent, _pinned, now - _askedAt, now - _backAt, _asked);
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
            else if (what == TruckRules.Fetch.Back)
            {
                Release();
                _backAt = now;
                if (template) _checkAt = now + 5f;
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
            if (GooCrew.Template) return;
            _asked = 0;
            Failed = _said = _pinned = false;
            _backAt = _next = 0f;
        }

        /// <summary>The world is going.</summary>
        internal static void Forget()
        {
            try { Release(); }
            catch (Exception) { }
            _held = _borrowed = _pinned = _stopped = _said = false;
            Failed = false;
            _asked = 0;
            _askedAt = _backAt = _next = _checkAt = 0f;
        }
    }
}
