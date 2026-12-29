using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace Disasters.Goo
{
    /// <summary>The clean-up after the last blob (plan-goo-23 1.7).</summary>
    internal static class GooClean
    {
        /// <summary>How fast the goo dries: the self-test sets it.</summary>
        internal static double Rate = 1;
        internal static readonly Ledger Ledger = new Ledger();

        private static Puddle _drying;
        private static float _pick, _puffs;
        private static bool _waterBroken;
        private static readonly HashSet<uint> Gone = new HashSet<uint>();
        private static readonly bool[] Parked = new bool[128];
        private static readonly double[] Far = new double[128];
        private static readonly Puddle[] Open = new Puddle[128];
        private static readonly double[] Crewed = new double[128];

        internal static void Begin()
        {
            _drying = null;
            _pick = 0f;
            _puffs = 0f;
            Gone.Clear();
            GooMops.Lay();
            GooTrucks.CleanUp();
            GooBar.Show();
            GooEvent.All(Spawned.Usable ? GooTexts.Grab : GooTexts.NoMops);
        }

        internal static void Step(float seconds)
        {
            GooBar.Show();
            GooMops.Step();
            Wipe(seconds);
            Wash(seconds);
            foreach (var player in Net.LocalPlayers)
            {
                int n = Ledger.Popup(player.NetworkId, Time.time, Gone.Contains(player.NetworkId));
                if (n > 0) GooBar.Pop(player, n);
            }
            Gone.Clear();
            _pick -= seconds;
            if (_pick <= 0f || _drying == null || _drying.Gone || _drying.Amount <= 0)
            {
                _pick = 0.5f;
                _drying = Next();
            }
            if (_drying == null) return;
            // Only car splats left: they dry as one of them would.
            double laid = Math.Max(Ledger.Laid, GooPlan.CarWeight);
            Puddles.Take(_drying, CleanRules.Dry(seconds * Rate, laid) / _drying.Weight, false);
        }

        // A mop's head wipes the nearest puddle it is on.
        private static void Wipe(float seconds)
        {
            _puffs -= seconds;
            bool puff = _puffs <= 0f;
            if (puff) _puffs = 1.5f;
            foreach (var mop in GooMops.Mops)
            {
                if (!mop.Object || !mop.Head) continue;
                var holder = GooMops.Holder(mop.Object);
                if (holder == null)
                {
                    mop.Was = null;
                    continue;
                }
                var head = mop.Head.bounds.center;
                bool moving = mop.Was.HasValue && Vector3.Distance(mop.Was.Value, head) > GooSoundRules.MopSpeed * seconds;
                mop.Was = head;
                Puddle best = null;
                double least = double.MaxValue;
                foreach (var p in Puddles.List)
                {
                    if (!Puddles.Loaded(p)) continue;
                    bool wall = p.Place.Normal.y < 0.5f;
                    var at = wall ? OnWall(p, head) : p.Local(head);
                    double away = at.x * at.x + at.y * at.y;
                    if (away >= least || !CleanRules.MopOn(at.x, at.y, at.z, p.Body, wall)) continue;
                    least = away;
                    best = p;
                }
                if (best == null) continue;
                if (moving && Time.time >= mop.NextStroke)
                {
                    mop.NextStroke = Time.time + GooSoundRules.MopGap;
                    GooSounds.Mop(head, ref mop.Stroke);
                }
                if (Puddles.Clean(best, CleanRules.Take(CleanKind.Mop, seconds, best.Weight), holder.NetworkId)) Gone.Add(holder.NetworkId);
                // Six puffs every 1.5 s: four a second.
                if (puff) GooView.Few(head);
            }
        }

        // Along the wall, up, and off it.
        private static Vector3 OnWall(Puddle p, Vector3 head)
        {
            var from = head - p.Place.Point;
            var side = Vector3.Cross(Vector3.up, p.Place.Normal).normalized;
            return new Vector3(Vector3.Dot(from, side), from.y, Vector3.Dot(from, p.Place.Normal));
        }

        private static void Wash(float seconds)
        {
            foreach (var p in Puddles.List)
            {
                if (!Puddles.Loaded(p))
                {
                    if (p.Wet) p.Wet.SetActive(false);
                    continue;
                }
                if (!_waterBroken)
                    try { Target(p); }
                    catch (Exception e)
                    {
                        _waterBroken = true;
                        Plugin.Write.LogWarning("hoses wash no goo: " + e);
                    }
                if (!p.Hit || Time.time - p.Hit.WetAt >= GooPlan.WetFor) continue;
                uint player = Sprayer(p);
                if (Puddles.Clean(p, CleanRules.Take(CleanKind.Water, seconds, p.Weight), player) && player != CleanRules.NoPlayer) Gone.Add(player);
            }
        }

        // A cap 0.4 m high and as wide as the body stands out of the puddle, on a layer only water and rays look at.
        private static void Target(Puddle p)
        {
            double body = p.Body;
            if (p.Wet)
            {
                if (!p.Wet.activeSelf) p.Wet.SetActive(true);
                if (Math.Abs(body - p.WetBody) <= 0.05) return;
            }
            else
            {
                p.Wet = new GameObject("Disasters goo wet") { layer = 1 };
                ModInterop.AddComponent<SphereCollider>(p.Wet);
                p.Hit = ModInterop.AddComponent<PuddleHit>(p.Wet);
            }
            float radius = (float)((body * body + 0.16) / 0.8);
            p.Wet.GetComponent<SphereCollider>().radius = radius;
            p.Wet.transform.position = p.Place.Point - p.Place.Normal * (radius - 0.4f);
            p.WetBody = body;
        }

        // Whoever holds that hose, else the nearest player within reach, else nobody.
        private static uint Sprayer(Puddle p)
        {
            try
            {
                var who = Grabber(p.Hit.From);
                if (who != CleanRules.NoPlayer) return who;
            }
            catch (Exception) { }
            uint best = CleanRules.NoPlayer;
            float least = (float)GooPlan.CreditReach;
            foreach (var player in Net.LocalPlayers)
            {
                if (!player.Position.HasValue) continue;
                float d = Vector3.Distance(player.Position.Value, p.Place.Point);
                if (d <= least) { least = d; best = player.NetworkId; }
            }
            return best;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static uint Grabber(GameObject water)
        {
            var hose = water ? water.GetComponentInParent<FireTruckHose>() : null;
            var character = hose ? hose.GetLastGrabber() : null;
            if (!character) return CleanRules.NoPlayer;
            foreach (var player in Net.LocalPlayers)
            {
                var controller = ModInterop.As<PlayerController>(player.GameController);
                if (controller != null && controller.GetPlayerCharacter() == character) return player.NetworkId;
            }
            return CleanRules.NoPlayer;
        }

        private static Puddle Next()
        {
            var list = Puddles.List;
            var mopped = GooCrew.Working();
            int n = 0;
            foreach (var p in list)
            {
                if (p.Fading > 0 || p.Amount <= 0 || n >= Open.Length) continue;
                Open[n] = p;
                Parked[n] = p.Parked;
                double near = double.MaxValue;
                foreach (var player in Net.LocalPlayers)
                    if (player.Position.HasValue) near = Math.Min(near, Vector3.Distance(player.Position.Value, p.Place.Point));
                Far[n] = near;
                Crewed[n] = p == mopped ? p.Amount * p.Weight : -1;
                n++;
            }
            int best = TruckRules.NextToDry(Parked, Far, Crewed, n);
            return best < 0 ? null : Open[best];
        }

        internal static void End()
        {
            Plugin.Write.LogInfo("goo leak: all clean; " + Ledger.Credits());
            foreach (var player in Net.LocalPlayers) GooEvent.Tell(player, Ledger.EndText(player.NetworkId));
            Drop();
        }

        /// <summary>Over without a word. The mops stay.</summary>
        internal static void Drop()
        {
            _drying = null;
            GooBar.Drop();
        }
    }
}
