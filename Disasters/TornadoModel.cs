using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Object = UnityEngine.Object;

namespace Disasters
{
    /// <summary>A local, look-only copy of the game's storm tornado: it renders, animates and moos, with nothing that acts on
    /// the world. Never spawned over the network.</summary>
    internal sealed class TornadoModel
    {
        internal const string Guid = "09b402a188f0b634caf8d317e7181e03";
        internal const string HolderName = "Disasters tornado holder";
        internal const float FullHeight = 262f; // metres at scale 1: the funnel mesh measured 65.5 at 0.25

        /// <summary>The loaded prefab, or null. Kept for the process: the copies share its meshes and materials.</summary>
        internal static GameObject Prefab { get; private set; }
        private static AsyncOperationHandle<GameObject> _handle;
        private static bool _started;

        private GameObject _holder;
        internal GameObject Root { get; private set; }
        internal string Report { get; private set; }

        internal static IEnumerator Load(Action<string> failed)
        {
            if (Prefab) yield break;
            try
            {
                if (!_started) { _handle = Addressables.LoadAssetAsync<GameObject>(Guid); _started = true; }
            }
            catch (Exception e) { failed(e.ToString()); yield break; }

            float t0 = Time.realtimeSinceStartup;
            while (true)
            {
                bool done;
                try { done = _handle.IsDone; }
                catch (Exception e) { failed(e.ToString()); yield break; }
                if (done) break;
                if (Time.realtimeSinceStartup - t0 > 30f) { failed("not loaded after 30 s"); yield break; }
                yield return null;
            }
            try
            {
                var result = _handle.Status == AsyncOperationStatus.Succeeded ? _handle.Result : null;
                if (!result) failed("status " + _handle.Status);
                else Prefab = ModInterop.Keep(result);
            }
            catch (Exception e) { failed(e.ToString()); }
        }

        internal static TornadoModel Create(Vector3 ground, float height)
        {
            var model = new TornadoModel { _holder = new GameObject(HolderName) };
            model._holder.SetActive(false);   // nothing in the copy wakes while the holder is inactive
            var root = Object.Instantiate(Prefab, model._holder.transform);
            model.Root = root;
            model.Report = Strip(root);
            root.transform.localScale = Prefab.transform.localScale * (height / FullHeight);
            root.transform.position = ground;
            // sea-level rings, mostly underground on land
            var rings = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Storm Water Rings");
            if (rings) rings.gameObject.SetActive(false);
            model._holder.SetActive(true);
            return model;
        }

        internal void SetVisible(bool on)
        {
            if (_holder) _holder.SetActive(on);
        }

        internal void Destroy()
        {
            if (_holder) Object.Destroy(_holder);
            _holder = null;
            Root = null;
        }

        private static string Strip(GameObject root)
        {
            var removed = new SortedDictionary<string, int>();
            var kept = new SortedDictionary<string, int>();
            int passes = 0, count;
            do
            {
                count = 0;
                foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (c && !Keeps(c)) count += Remove(c, removed);
                foreach (var c in root.GetComponentsInChildren<Collider>(true))
                    if (c) count += Remove(c, removed);
                foreach (var c in root.GetComponentsInChildren<Rigidbody>(true))
                    if (c) count += Remove(c, removed);
                passes++;
            } while (count > 0 && passes < 5);

            foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (c) Add(kept, c.GetType().Name);
            return $"removed=[{Text(removed)}] kept=[{Text(kept)}] passes={passes}";
        }

        // As<> rather than "is": on Game Pass the components come back as base-class wrappers.
        private static bool Keeps(MonoBehaviour c) => ModInterop.As<AnimationSound>(c) != null || ModInterop.As<BaseParticle>(c) != null;

        private static int Remove(Component c, SortedDictionary<string, int> removed)
        {
            var name = c.GetType().Name;
            Object.DestroyImmediate(c);
            if (c) return 0;   // refused: another component requires it, a later pass tries again
            Add(removed, name);
            return 1;
        }

        private static void Add(SortedDictionary<string, int> d, string key) => d[key] = d.TryGetValue(key, out var n) ? n + 1 : 1;

        private static string Text(SortedDictionary<string, int> d) => string.Join(",", d.Select(p => p.Key + "x" + p.Value));
    }
}
