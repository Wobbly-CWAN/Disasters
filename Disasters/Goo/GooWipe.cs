using System;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The mops and hoses in players' hands against the cover, each machine its own: nothing is synced, and a
    /// machine sees the mops it laid (the host's). The host's count in the bar; a guest's only look.</summary>
    internal static class GooWipe
    {
        /// <summary>How far round a mop's head and a hose's water the cover is wiped, and how far the water flies.</summary>
        internal static float MopRadius = 1.2f, HoseRadius = 1.8f, HoseReach = 10f;
        /// <summary>Wipes that took something, by the tool; for the self-test.</summary>
        internal static int Mopped, Hosed;
        /// <summary>False: nothing wipes; the self-test takes its "before" picture with the water already on.</summary>
        internal static bool On = true;

        // Ten wipes a second; the hoses are looked up every two.
        private const float Span = 0.1f, List = 2f;
        private static float _owed, _list;
        private static FireTruckHose[] _hoses;
        private static bool _mopBroken, _hoseBroken;

        internal static void Frame(float seconds)
        {
            _owed += seconds;
            _list -= seconds;
            if (_owed < Span || !On) return;
            float span = Mathf.Min(_owed, 0.25f);
            _owed = 0f;
            if (!_mopBroken)
                try { Mops(span); }
                catch (Exception e)
                {
                    _mopBroken = true;
                    Plugin.Write.LogWarning("mops wipe no cover: " + e);
                }
            if (!_hoseBroken)
                try { Hoses(span); }
                catch (Exception e)
                {
                    _hoseBroken = true;
                    Plugin.Write.LogWarning("hoses wash no cover: " + e);
                }
        }

        private static int Amount(float span, double takes) => Math.Max(1, (int)(255 * span / takes));

        /// <summary>A head held over the ground counts on the ground under it.</summary>
        internal static Vector3 HeadOn(Vector3 at) =>
            Physics.Raycast(at, Vector3.down, out var under, (float)GooPlan.MopOver, Ground.Solid, QueryTriggerInteraction.Ignore)
            && under.distance > 0.7f ? under.point : at;

        // The host's mops wipe and count in GooClean.
        private static void Mops(float span)
        {
            if (Net.IsAuthority) return;
            var mops = GooMops.Mops;
            for (int i = 0; i < mops.Count; i++)
            {
                var mop = mops[i];
                if (!mop.Object || GooMops.Holder(mop.Object) == null) continue;
                var at = HeadOn(GooMops.HeadAt(mop));
                if (GooPool.CoverWipe(at, MopRadius, Amount(span, GooPlan.MopTakes))) Mopped++;
            }
        }

        // The engines' and the portable hoses: water flies while a player holds one.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Hoses(float span)
        {
            if (_list <= 0f || _hoses == null)
            {
                _list = List;
                var found = UnityEngine.Object.FindObjectsOfType<FireTruckHose>();
                _hoses = new FireTruckHose[found.Length];
                for (int i = 0; i < _hoses.Length; i++) _hoses[i] = found[i];
            }
            foreach (var hose in _hoses)
            {
                if (!hose || !hose.IsPlayersGrabbing()) continue;
                var way = hose.transform.forward;
                var from = hose.transform.position + way * 0.6f;
                if (!Physics.Raycast(from, way, out var hit, HoseReach, Ground.Solid, QueryTriggerInteraction.Ignore)
                    // Past its reach the water falls.
                    && !Physics.Raycast(from + way * HoseReach, Vector3.down, out hit, 15f, Ground.Solid, QueryTriggerInteraction.Ignore))
                    continue;
                if (!GooPool.CoverWipe(hit.point, HoseRadius, Amount(span, GooPlan.WashTakes))) continue;
                Hosed++;
                if (Net.IsAuthority && GooEvent.Cleaning)
                    GooClean.Ledger.TookCover(GooClean.GrabberOf(hose), span / GooPlan.WashTakes, Time.time);
            }
        }

        internal static void Forget()
        {
            _hoses = null;
            _owed = _list = 0f;
            Mopped = Hosed = 0;
        }
    }
}
