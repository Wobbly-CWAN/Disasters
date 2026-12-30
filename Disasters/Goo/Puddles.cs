using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    internal sealed class Puddle
    {
        internal int Id, View;
        internal SplatPlace Place;
        internal double Weight = 1, Amount = 1, Drawn = 1;
        internal bool FromCar, Parked, Gone;
        /// <summary>Amount a second while it is being cleared away, else 0.</summary>
        internal double Fading;
        /// <summary>Who drove the car that left it, else <see cref="CleanRules.NoPlayer"/>.</summary>
        internal uint Driver = CleanRules.NoPlayer;
        /// <summary>What a hose's water hits, made in the clean-up.</summary>
        internal GameObject Wet;
        internal PuddleHit Hit;
        internal double WetBody;
        /// <summary>Owed to a place that wasn't loaded: not laid yet.</summary>
        internal bool Unplaced;
        /// <summary>Drawn as part of a pool, with this disc.</summary>
        internal bool Pooled;
        internal PoolPart Part;

        internal double Body => Place.Radius * SplatShape.Scale(Amount);

        /// <summary>A point in the puddle's own frame: along its travel, across it, off its plane.</summary>
        internal Vector3 Local(Vector3 at)
        {
            var from = at - Place.Point;
            var x = Vector3.ProjectOnPlane(Place.Travel, Place.Normal);
            if (x.sqrMagnitude < 0.01f) x = Vector3.ProjectOnPlane(Vector3.forward, Place.Normal);
            x.Normalize();
            return new Vector3(Vector3.Dot(from, x), Vector3.Dot(from, Vector3.Cross(x, Place.Normal)), Vector3.Dot(from, Place.Normal));
        }

        internal bool Holds(Vector3 at)
        {
            var p = Local(at);
            bool onCover = GooCover.Rules != null && GooCover.Merge;
            return PuddleRules.Inside(p.x, p.y, p.z, PuddleRules.Acting(Place.Radius, onCover) * SplatShape.Scale(Amount));
        }
    }

    /// <summary>The goo that lies and stays: the host's list (plan-goo-23 1.3).</summary>
    internal static class Puddles
    {
        private static readonly List<Puddle> All = new List<Puddle>();
        private static int _ids;
        private static bool _told;

        internal static IReadOnlyList<Puddle> List => All;
        internal static int Count => All.Count;

        /// <summary>One that is there to step in: loaded and not being cleared away.</summary>
        internal static bool Loaded(Puddle p) => !p.Parked && !p.Gone && p.Fading <= 0 && p.Amount > 0;

        /// <summary>Null when there is no room for one more: the caller shows a splat that only looks.
        /// <paramref name="wide"/> over 0: pooled with a disc that wide, if its tiles take it.</summary>
        internal static Puddle Add(SplatPlace place, double weight, bool fromCar, uint driver, float wide = 0f)
        {
            if (!Room()) return null;
            var one = new Puddle { Id = _ids + 1, Place = place, Weight = weight, FromCar = fromCar, Driver = driver, View = -1 };
            if (!Draw(one, place, wide)) return null;
            _ids++;
            All.Add(one);
            GooClean.Ledger.Add(weight, fromCar);
            Told();
            return one;
        }

        /// <summary>Goo for a place that isn't loaded: counted at once, laid when somebody comes.</summary>
        internal static Puddle Owe(SplatPlace place, double weight)
        {
            if (!Room()) return null;
            var one = new Puddle { Id = ++_ids, Place = place, Weight = weight, View = -1, Unplaced = true, Parked = true };
            All.Add(one);
            GooClean.Ledger.Add(weight, false);
            GooPool.Owed++;
            Told();
            return one;
        }

        /// <summary>A puddle's look at its place: its disc in the pool, else its own splat. False when there is neither.</summary>
        internal static bool Draw(Puddle p, SplatPlace place, float wide)
        {
            var before = p.Place;
            if (wide > 0f && GooView.Standing)
            {
                p.Place = place;
                p.Place.Radius = wide;
                if (GooPool.Add(p)) return true;
            }
            int view = GooView.Puddle(place);
            if (view < 0)
            {
                p.Place = before;
                return false;
            }
            p.Place = place;
            p.View = view;
            return true;
        }

        private static bool Room()
        {
            int live = 0;
            foreach (var p in All) if (p.Fading <= 0) live++;
            if (live < GooPlan.PuddleCap) return true;
            if (GooPool.OverCap++ == 0) Plugin.Write.LogInfo($"goo: {live} puddles lie, more only show");
            return false;
        }

        private static void Told()
        {
            if (_told) return;
            _told = true;
            GooEvent.All(GooTexts.Avoid);
        }

        /// <summary>Takes so much of its amount off; the ledger hears the weight that went.</summary>
        internal static void Take(Puddle p, double amount, bool sea)
        {
            double took = Math.Min(p.Amount, amount);
            if (took <= 0 || p.Fading > 0) return;
            p.Amount -= took;
            if (p.Amount < 1e-9) p.Amount = 0;
            GooClean.Ledger.Take(took * p.Weight, sea);
        }

        /// <summary>Taken off by a player (<see cref="CleanRules.NoPlayer"/>: nobody). True when that was the last of it.</summary>
        internal static bool Clean(Puddle p, double amount, uint player)
        {
            double took = Math.Min(p.Amount, amount);
            if (took <= 0 || p.Fading > 0) return false;
            p.Amount -= took;
            if (p.Amount < 1e-9) p.Amount = 0;
            GooClean.Ledger.Took(player, took * p.Weight, p.FromCar, p.Driver, Time.time);
            return p.Amount <= 0;
        }

        /// <summary>The puddle on the ground this place is in, else null; <paramref name="notFromCars"/> leaves out the cars'
        /// splats.</summary>
        internal static Puddle At(Vector3 at, bool notFromCars)
        {
            for (int i = 0; i < All.Count; i++)
            {
                var p = All[i];
                if (!(notFromCars && p.FromCar) && Loaded(p) && p.Place.Normal.y >= 0.5f && p.Holds(at)) return p;
            }
            return null;
        }

        internal static bool Under(Vector3 at, bool notFromCars) => At(at, notFromCars) != null;

        internal static Puddle Nearest(Vector3 at, float within)
        {
            Puddle best = null;
            float least = within;
            foreach (var p in All)
            {
                if (!Loaded(p)) continue;
                float d = Vector3.Distance(p.Place.Point, at);
                if (d <= least) { least = d; best = p; }
            }
            return best;
        }

        internal static void Step()
        {
            int placed = 0;
            foreach (var p in All)
            {
                if (p.Fading > 0 || p.Amount <= 0) continue;
                var at = p.Place.Point;
                if (p.Unplaced)
                {
                    if (placed < PoolRules.PlacedAStep && Ground(at))
                    {
                        placed++;
                        GooEvent.Place(p);
                    }
                    continue;
                }
                bool parked = !Ground(at);
                if (parked != p.Parked)
                {
                    p.Parked = parked;
                    if (p.Pooled) GooPool.Show(p, !parked);
                    else GooView.Show(p.View, !parked);
                }
                if (parked) continue;
                if (Weather.ModSea.Depth(at.x, at.z) > 0 && Weather.ModSea.Surface(at.x, at.z) > at.y + 0.3) Take(p, p.Amount, true);
            }
        }

        internal static bool Ground(Vector3 at)
        {
            try { return ChunkThere(at); }
            catch (Exception) { return true; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ChunkThere(Vector3 at) =>
            UnitySingleton<WorldManager>.Instance.IsChunkLoaded(WorldManager.WorldToChunkSpace(at));

        /// <summary>Drawn: it glides to what is left of each, and those with nothing left go.</summary>
        internal static void Frame(float seconds)
        {
            if (All.Count == 0) return;
            if (!GooView.Standing)
            {
                Clear();
                return;
            }
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var p = All[i];
                if (p.Fading > 0) p.Amount = Math.Max(0, p.Amount - p.Fading * seconds);
                p.Drawn = Mathf.MoveTowards((float)p.Drawn, (float)p.Amount, 1.5f * seconds);
                if (p.Amount <= 0 && p.Drawn <= 0.02)
                {
                    p.Gone = true;
                    GooView.Few(p.Place.Point);
                    if (p.Unplaced) GooPool.OwedDried++;
                    GooPool.Remove(p);
                    GooView.Free(p.View);
                    if (p.Wet) Object.Destroy(p.Wet);
                    All.RemoveAt(i);
                }
                else if (p.Pooled) GooPool.Changed(p, (float)p.Drawn);
                else GooView.Amount(p.View, (float)p.Drawn);
            }
        }

        /// <summary>All of them sink away in so many seconds; nobody is credited.</summary>
        internal static void Fade(float seconds)
        {
            foreach (var p in All)
                if (p.Fading <= 0) p.Fading = Math.Max(0.01, p.Amount) / seconds;
            GooClean.Ledger.Clear();
            _told = false;
        }

        /// <summary>All gone at once.</summary>
        internal static void Clear()
        {
            foreach (var p in All)
            {
                p.Gone = true;
                GooView.Free(p.View);
                if (p.Wet) Object.Destroy(p.Wet);
            }
            All.Clear();
            GooPool.Clear();
            GooClean.Ledger.Clear();
            _told = false;
        }
    }
}
