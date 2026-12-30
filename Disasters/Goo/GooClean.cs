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
        // What to do is said once, at the first meltdown since the game started.
        private static bool _told;
        private static readonly HashSet<uint> Gone = new HashSet<uint>();
        private static readonly bool[] Parked = new bool[256];
        private static readonly double[] Far = new double[256];
        private static readonly Puddle[] Open = new Puddle[256];
        private static readonly double[] Crewed = new double[256];

        internal static void Begin()
        {
            _drying = null;
            _pick = 0f;
            _puffs = 0f;
            Gone.Clear();
            Ledger.FromPuddles = TakeFromPuddles;
            Ledger.AddCover(GooCover.Rules != null && GooCover.On ? Math.Max(GooPlan.CoverLeast, GooPlan.WholeUnits - Ledger.Laid) : 0);
            GooMops.Lay();
            GooTrucks.CleanUp();
            GooBar.Show();
            if (!_told) GooEvent.All(Spawned.Usable ? GooTexts.Grab : GooTexts.NoMops);
            _told = true;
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
            Dry(seconds);
        }

        // Weight a cleaner took that the cover's units no longer cover, as the drying takes it: a parked puddle first,
        // else the farthest, and none that a player is looking at from near by, unless there is no other.
        private static double TakeFromPuddles(double weight)
        {
            double got = 0;
            for (int pass = 0; pass < 2 && weight - got > 1e-9; pass++)
                while (weight - got > 1e-9)
                {
                    Puddle best = null;
                    double farthest = -1;
                    foreach (var p in Puddles.List)
                    {
                        if (p.Fading > 0 || p.Amount <= 0) continue;
                        if (!p.Parked && pass == 0 && GooSites.InPicture(p.Place.Point, LookedAt)) continue;
                        double near = p.Parked ? double.MaxValue : double.MaxValue / 2;
                        if (!p.Parked)
                            foreach (var player in Net.LocalPlayers)
                                if (player.Position.HasValue) near = Math.Min(near, Vector3.Distance(player.Position.Value, p.Place.Point));
                        if (near <= farthest) continue;
                        farthest = near;
                        best = p;
                    }
                    if (best == null) break;
                    double amount = Math.Min(best.Amount, (weight - got) / best.Weight);
                    best.Amount -= amount;
                    if (best.Amount < 1e-9) best.Amount = 0;
                    got += amount * best.Weight;
                }
            return got;
        }

        private const float LookedAt = 40f;

        private static void Dry(float seconds)
        {
            // Only car splats left: they dry as one of them would.
            double laid = Math.Max(Ledger.Laid + Ledger.CoverLaid, GooPlan.CarWeight);
            double share = Ledger.DryStep(CleanRules.Dry(seconds * Rate, laid), _drying != null);
            if (_drying != null) Puddles.Take(_drying, share / _drying.Weight, false);
        }

        /// <summary>Before the clean-up, a mop from an earlier leak wipes too; no bar and no popups yet.</summary>
        internal static void WipeEarly(float seconds)
        {
            Wipe(seconds);
            Gone.Clear();
        }

        // A mop's head wipes the nearest puddle it is on; else the nearest its holder stands in.
        private static void Wipe(float seconds)
        {
            _puffs -= seconds;
            bool puff = _puffs <= 0f;
            if (puff) _puffs = 1.5f;
            foreach (var mop in GooMops.Mops)
            {
                if (!mop.Object) continue;
                var holder = GooMops.Holder(mop.Object);
                Hand(mop, holder);
                if (holder == null)
                {
                    mop.Was = null;
                    continue;
                }
                var head = GooMops.HeadAt(mop);
                bool moving = mop.Was.HasValue && Vector3.Distance(mop.Was.Value, head) > GooSoundRules.MopSpeed * seconds;
                mop.Was = head;
                // Reach is from the laid radius: a puddle that shrank as it was wiped left the holder out of reach. On the
                // ground the nearest rim wins, since radii differ; among walls the nearest middle.
                Puddle best = null, side = null;
                double rim = double.MaxValue, sideAway = double.MaxValue, sideRim = 0;
                foreach (var p in Puddles.List)
                {
                    if (!Puddles.Loaded(p)) continue;
                    bool wall = p.Place.Normal.y < 0.5f;
                    var at = wall ? OnWall(p, head) : p.Local(head);
                    if (!CleanRules.MopOn(at.x, at.y, at.z, p.Place.Radius, wall)) continue;
                    double past = CleanRules.Rim(at.x, at.y, p.Place.Radius);
                    if (wall)
                    {
                        double away = at.x * at.x + at.y * at.y;
                        if (away >= sideAway) continue;
                        sideAway = away;
                        sideRim = past;
                        side = p;
                    }
                    else if (past < rim)
                    {
                        rim = past;
                        best = p;
                    }
                }
                if (side != null && (best == null || rim >= sideRim)) best = side;
                if (best == null) best = Under(holder, head);
                if (best == null)
                {
                    WipeCover(mop, holder, head, seconds, moving, puff);
                    continue;
                }
                Stroke(mop, head, moving);
                double take = CleanRules.Take(CleanKind.Mop, seconds, best.Weight);
                if (take > 0)
                {
                    mop.Wiped += Math.Min(best.Amount, take);
                    mop.LastTook = Time.time;
                }
                if (Puddles.Clean(best, take, holder.NetworkId)) Gone.Add(holder.NetworkId);
                // Six puffs every 1.5 s: four a second.
                if (puff) GooView.Few(head);
            }
        }

        // On no puddle: the cover under the head, ten times a second. It counts in the clean-up.
        private static void WipeCover(GooMops.Made mop, ModPlayer holder, Vector3 head, float seconds, bool moving, bool puff)
        {
            mop.CoverOwed += seconds;
            if (mop.CoverOwed < 0.1f)
            {
                if (puff && Time.time - mop.LastTook < 0.2f) GooView.Few(head);
                return;
            }
            double units = mop.CoverOwed / GooPlan.MopTakes;
            mop.CoverOwed = 0f;
            if (!GooPool.CoverWipe(GooWipe.HeadOn(head), GooWipe.MopRadius, Math.Max(1, (int)(255 * units))))
            {
                Quiet(mop, holder, head);
                return;
            }
            if (GooEvent.Cleaning) Ledger.TookCover(holder.NetworkId, units, Time.time);
            mop.Wiped += units;
            mop.LastTook = Time.time;
            GooWipe.Mopped++;
            Stroke(mop, head, moving);
            if (puff) GooView.Few(head);
        }

        private static void Stroke(GooMops.Made mop, Vector3 head, bool moving)
        {
            if (!moving || Time.time < mop.NextStroke) return;
            mop.NextStroke = Time.time + GooSoundRules.MopGap;
            GooSounds.Mop(head, ref mop.Stroke);
        }

        // The goo the holder stands at, with the head close by: a mop dragged far behind, past a wall, doesn't count.
        private static Puddle Under(ModPlayer holder, Vector3 head)
        {
            var at = holder.Position;
            if (!at.HasValue || Vector3.Distance(head, at.Value) > 2.5f) return null;
            Puddle best = null;
            float least = float.MaxValue;
            var puddles = Puddles.List;
            for (int i = 0; i < puddles.Count; i++)
            {
                var p = puddles[i];
                if (!Puddles.Loaded(p) || p.Place.Normal.y < 0.5f) continue;
                var off = at.Value - p.Place.Point;
                float flat = Mathf.Sqrt(off.x * off.x + off.z * off.z);
                float past = flat - p.Place.Radius;
                if (past >= least || !CleanRules.Stands(flat, off.y, p.Place.Radius)) continue;
                least = past;
                best = p;
            }
            return best;
        }

        // Who took it up or let it go, said once each.
        private static void Hand(GooMops.Made mop, ModPlayer holder)
        {
            uint now = holder == null ? CleanRules.NoPlayer : holder.NetworkId;
            if (now == mop.Held) return;
            if (mop.Held != CleanRules.NoPlayer)
                Plugin.Write.LogInfo($"goo mop: player {mop.Held} let go after {Time.time - mop.HeldSince:F0} s, wiped {mop.Wiped:F2} puddles");
            mop.Held = now;
            mop.HeldSince = mop.LastTook = Time.time;
            mop.NextQuiet = 0f;
            mop.Wiped = 0;
            if (holder == null) return;
            var head = GooMops.HeadAt(mop);
            var at = holder.Position;
            string over = "?";
            if (at.HasValue)
            {
                float feet = Physics.Raycast(at.Value + Vector3.up * 0.2f, Vector3.down, out var hit, 3f, Ground.Solid,
                                             QueryTriggerInteraction.Ignore) ? hit.point.y : at.Value.y - 1f;
                over = (head.y - feet).ToString("F1");
            }
            Plugin.Write.LogInfo($"goo mop: player {now} holds one ({GooMops.Grip(holder, mop.Object)}, head {over} m over their feet)");
        }

        // Held for ten seconds and nothing wiped: where the head is against the goo.
        private static void Quiet(GooMops.Made mop, ModPlayer holder, Vector3 head)
        {
            float now = Time.time;
            if (now - mop.LastTook < 10f || now < mop.NextQuiet) return;
            mop.NextQuiet = now + 10f;
            var p = Puddles.Nearest(head, float.MaxValue);
            string goo = "no goo loaded";
            if (p != null)
            {
                var off = head - p.Place.Point;
                double beside = CleanRules.Rim(off.x, off.z, p.Place.Radius);
                float far = holder.Position.HasValue ? Vector3.Distance(holder.Position.Value, p.Place.Point) : -1f;
                string stands = "";
                if (holder.Position.HasValue)
                {
                    var from = holder.Position.Value - p.Place.Point;
                    stands = $"; holder {CleanRules.Rim(from.x, from.z, p.Place.Radius):F1} m from its rim";
                }
                goo = $"head {off.y:F1} m over the nearest goo, {Math.Max(0, beside):F1} m beside it (puddle {p.Id} at {far:F1} m; " +
                      $"{GooView.LooksNear(head, 2f)} look-only marks within 2 m){stands}";
            }
            Plugin.Write.LogInfo($"goo mop: player {holder.NetworkId} held it {now - mop.HeldSince:F0} s and wiped nothing: {goo}");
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
                // A crew's own stream cleans no puddle: a bystander would get the credit and the bar would go faster.
                if (GooSites.Ours(p.Hit.From)) continue;
                try { GooTrucks.Sprayed(p.Hit.From); }
                catch (Exception) { }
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
        private static uint Grabber(GameObject water) => GrabberOf(water ? water.GetComponentInParent<FireTruckHose>() : null);

        /// <summary>The local player who last held this hose, else nobody.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static uint GrabberOf(FireTruckHose hose)
        {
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
