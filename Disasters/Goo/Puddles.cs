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
            return PuddleRules.Inside(p.x, p.y, p.z, Body);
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

        /// <summary>Null when there is no room for one more: the caller shows a splat that only looks.</summary>
        internal static Puddle Add(SplatPlace place, double weight, bool fromCar, uint driver)
        {
            int live = 0;
            foreach (var p in All) if (p.Fading <= 0) live++;
            if (live >= GooPlan.PuddleCap) return null;
            int view = GooView.Puddle(place);
            if (view < 0) return null;
            var one = new Puddle { Id = ++_ids, Place = place, Weight = weight, FromCar = fromCar, Driver = driver, View = view };
            All.Add(one);
            GooClean.Ledger.Add(weight, fromCar);
            if (!_told)
            {
                _told = true;
                GooEvent.All(GooTexts.Avoid);
            }
            return one;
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

        /// <summary>Whether a place is in a puddle on the ground; <paramref name="notFromCars"/> leaves out the cars' splats.</summary>
        internal static bool Under(Vector3 at, bool notFromCars)
        {
            for (int i = 0; i < All.Count; i++)
            {
                var p = All[i];
                if (!(notFromCars && p.FromCar) && Loaded(p) && p.Place.Normal.y >= 0.5f && p.Holds(at)) return true;
            }
            return false;
        }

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
            foreach (var p in All)
            {
                if (p.Fading > 0 || p.Amount <= 0) continue;
                var at = p.Place.Point;
                bool parked = !Ground(at);
                if (parked != p.Parked)
                {
                    p.Parked = parked;
                    GooView.Show(p.View, !parked);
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
                    GooView.Free(p.View);
                    if (p.Wet) Object.Destroy(p.Wet);
                    All.RemoveAt(i);
                }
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
            GooClean.Ledger.Clear();
            _told = false;
        }
    }
}
