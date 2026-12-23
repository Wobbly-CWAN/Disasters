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
        private TornadoModel _model;
        private readonly TornadoSound _sound;
        private AnimationSound _cow;
        private Scenery _scenery;
        private readonly Rng _rng;
        private double? _nextMoo;
        private bool _hidden;

        internal TornadoModel Model => _model;
        internal TornadoSound Sound => _sound;
        internal Scenery Scenery => _scenery;

        internal VortexView(Vortex vortex, int order, int soundPlace)
        {
            _vortex = vortex;
            var plan = vortex.Entry.Plan;
            _rng = new Rng(plan.Seed ^ 0x5bd1e995);
            try
            {
                _sound = new TornadoSound(plan);
                Update(vortex.Entry.Born, order, soundPlace);
            }
            catch
            {
                Destroy();
                throw;
            }
        }

        // Not before it begins to form: in the warning there is only its wind to hear.
        private void Show()
        {
            _model = TornadoModel.Create(_vortex.Foot, (float)_vortex.Life.Height);
            _model.SetKind(_vortex.Entry.Plan);
            foreach (var c in _model.Root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var found = ModInterop.As<AnimationSound>(c);
                if (found == null) continue;
                _cow = found;
                // The clip asks for the moo five times every 30 s; a disabled component ignores it.
                _cow.enabled = false;
            }
            _scenery = new Scenery(_vortex, _model.Holder);
        }

        /// <param name="order">Its place in the live list now, for what is seen.</param>
        /// <param name="soundPlace">Its place by distance to the nearest camera: all but the nearest are quieter.</param>
        /// <param name="hidden">The fog hides it from every camera.</param>
        internal void Update(double now, int order, int soundPlace, bool hidden = false)
        {
            var life = _vortex.Life;
            if (_model == null && !life.Unseen) Show();
            _model?.Apply(_vortex.Foot, life);
            if (!hidden) _scenery?.Apply();
            else if (!_hidden) _scenery?.Hide();
            _hidden = hidden;
            _sound.Update(_vortex.Foot, life, soundPlace, _vortex.Gust);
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
            // Also reached from a constructor that failed, before there is a sound.
            try { _sound?.Stop(); }
            finally { _model?.Destroy(); }
        }
    }
}
