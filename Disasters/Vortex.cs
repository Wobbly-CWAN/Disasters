using System;
using UnityEngine;

namespace Disasters
{
    /// <summary>One live tornado: where it is and what shape it has. It moves; it draws and sounds nothing.</summary>
    internal sealed class Vortex
    {
        internal VortexEntry Entry { get; private set; }
        internal double Age { get; private set; }
        internal LifeState Life { get; private set; }
        /// <summary>The ground point under the funnel.</summary>
        internal Vector3 Foot { get; private set; }
        internal bool Over => Entry.Over(Life, Age);
        /// <summary>The clock when a player on this PC last saw it, from shortly before it may die.</summary>
        internal double SeenAt { get; set; } = double.NaN;
        internal bool Unseen(double now) => now - SeenAt >= Sight.Delay;
        /// <summary>Its buildup hasn't begun: nothing of it shows or pulls.</summary>
        internal bool Waiting => Age < -Entry.Plan.Buildup;

        private float _base = (float)PathBuilder.SeaLevel;
        private bool _grounded;

        internal readonly Gusts Gusts;
        /// <summary>How hard it gusts now, 0 to 1.</summary>
        internal double Gust => Gusts.Level(Age) * Math.Max(Life.Power, LifeCurve.RopePower * Life.Breeze);
        /// <summary>The same as it is felt: a forming one blows harder than it looks and sounds.</summary>
        internal double Blow => Gusts.Level(Age) * Math.Max(Life.Force, LifeCurve.RopePower * Life.Breeze);

        internal Vortex(VortexEntry entry)
        {
            Entry = entry;
            Gusts = new Gusts(entry.Plan.Seed, -entry.Plan.Buildup - entry.Warning, entry.Warning);
        }

        internal void Set(VortexEntry entry) => Entry = entry;

        internal void Update(double now, float seconds)
        {
            var plan = Entry.Plan;
            Age = Entry.Age(now);
            var life = Entry.EndedAt.HasValue ? LifeCurve.EndEarly(plan, Entry.EndFrom, now - Entry.EndedAt.Value)
                                          : Warning.Shape(LifeCurve.At(plan, Age), plan, Age, Entry.Warning);
            var at = plan.Path.At(Age);
            if (double.IsNaN(SeenAt) && Age >= plan.Stay - Sight.Delay) SeenAt = now;
            // Snapped to the ground until touchdown, when nothing of it reaches the ground yet.
            bool snap = !_grounded || Age < 0;
            _base = Ground.Base(at, _base, snap, seconds);
            // In a flood the funnel's foot is on the water.
            if (Weather.ModSea.Raised) _base = Math.Max(_base, (float)Weather.ModSea.LevelAt(at.X, at.Z));
            _grounded = true;
            Foot = new Vector3((float)at.X, _base, (float)at.Z);
            double tall = life.Height * plan.Spec.Stretch;
            life.Tall = tall + Footing.Raise(at.X, at.Z, _base, tall);
            Life = life;
        }
    }
}
