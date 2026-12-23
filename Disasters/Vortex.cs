using UnityEngine;

namespace Disasters
{
    /// <summary>What is decided about one live tornado. The host's copy is all another machine would need.</summary>
    internal sealed class VortexEntry
    {
        internal int Id;
        /// <summary>Its place among the live ones: later ones are quieter.</summary>
        internal int Order;
        internal TornadoPlan Plan;
        /// <summary>The clock when its buildup began.</summary>
        internal double Born;
        /// <summary>Whom it heads for, by network ID.</summary>
        internal int Target;
        /// <summary>The clock when it was stopped early, and the state it had then.</summary>
        internal double? EndedAt;
        internal LifeState EndFrom;

        internal double Age(double now) => now - Born - Plan.Buildup;
    }

    /// <summary>One live tornado: where it is and what shape it has. It moves; it draws and sounds nothing.</summary>
    internal sealed class Vortex
    {
        internal VortexEntry Entry { get; private set; }
        internal double Age { get; private set; }
        internal LifeState Life { get; private set; }
        /// <summary>The ground point under the funnel.</summary>
        internal Vector3 Foot { get; private set; }
        internal bool Over => Life.Phase == TornadoPhase.Gone && (Entry.EndedAt.HasValue || Age >= Entry.Plan.Life);

        private float _base = (float)PathBuilder.SeaLevel;
        private bool _grounded;

        internal readonly Gusts Gusts;
        /// <summary>How hard it gusts now, 0 to 1.</summary>
        internal double Gust => Gusts.Level(Age) * Life.Power;

        internal Vortex(VortexEntry entry)
        {
            Entry = entry;
            Gusts = new Gusts(entry.Plan.Seed, -entry.Plan.Buildup);
        }

        internal void Set(VortexEntry entry) => Entry = entry;

        internal void Update(double now, float seconds)
        {
            var plan = Entry.Plan;
            Age = Entry.Age(now);
            Life = Entry.EndedAt.HasValue ? LifeCurve.EndEarly(plan, Entry.EndFrom, now - Entry.EndedAt.Value)
                                          : LifeCurve.At(plan, Age);
            var at = plan.Path.At(Age);
            // Snapped to the ground until touchdown, when nothing of it reaches the ground yet.
            bool snap = !_grounded || Age < 0;
            _base = Ground.Base(at, _base, snap, seconds);
            _grounded |= Ground.Terrain(at.X, at.Z, out _);
            Foot = new Vector3((float)at.X, _base, (float)at.Z);
        }
    }
}
