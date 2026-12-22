using ModdingToolkit;
using UnityEngine;

namespace Disasters
{
    /// <summary>What one tornado looks and sounds like. It reads the <see cref="Vortex"/> and never writes to it, and can
    /// be built at any age.</summary>
    internal sealed class VortexView
    {
        private const double MooMin = 25, MooMax = 70;

        private readonly Vortex _vortex;
        private readonly TornadoModel _model;
        private readonly TornadoSound _sound;
        private readonly AnimationSound _cow;
        private readonly Scenery _scenery;
        private readonly Rng _rng;
        private double? _nextMoo;

        internal TornadoModel Model => _model;
        internal TornadoSound Sound => _sound;
        internal Scenery Scenery => _scenery;

        internal VortexView(Vortex vortex)
        {
            _vortex = vortex;
            var plan = vortex.Entry.Plan;
            _rng = new Rng(plan.Seed ^ 0x5bd1e995);
            _model = TornadoModel.Create(vortex.Foot, (float)vortex.Life.Height);
            _model.SetKind(plan);
            foreach (var c in _model.Root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var found = ModInterop.As<AnimationSound>(c);
                if (found == null) continue;
                _cow = found;
                // The clip asks for the moo five times every 30 s; a disabled component ignores it.
                _cow.enabled = false;
            }
            _sound = new TornadoSound(plan);
            _scenery = new Scenery(vortex, _model.Holder);
            Update(vortex.Entry.Born);
        }

        internal void Update(double now)
        {
            var life = _vortex.Life;
            _model.Apply(_vortex.Foot, life);
            _scenery.Apply();
            _sound.Update(_vortex.Foot, life, _vortex.Entry.Order);
            Moo(life);
        }

        private void Moo(LifeState life)
        {
            if (!_cow || life.Phase != TornadoPhase.Hold) { _nextMoo = null; return; }
            double age = _vortex.Age;
            if (_nextMoo == null) _nextMoo = age + _rng.Range(MooMin, MooMax);
            if (age < _nextMoo.Value) return;
            _nextMoo = age + _rng.Range(MooMin, MooMax);
            _cow.enabled = true;
            _cow.PlaySound("Cow");
            _cow.enabled = false;
        }

        internal void Destroy()
        {
            _sound.Stop();
            _model.Destroy();
        }
    }
}
