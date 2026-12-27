using System;
using System.Collections.Generic;
using System.Diagnostics;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Water
{
    /// <summary>The townsfolk aren't seen under water: those a raised sea covers are hidden until it is dry there again.
    /// </summary>
    /// <remarks>The branch Disasters-animals has the same idea in HideLedger.cs for tornados. When it is merged, it replaces
    /// the hiding and showing here.</remarks>
    internal static class Townsfolk
    {
        private const float PuffLasts = 1f, SeenTo = 200f;
        private const int Slices = 25, MostPuffs = 24;

        private sealed class Hidden
        {
            internal PlayerNPCController Person;
            internal List<Renderer> Renderers;
            internal List<Collider> Colliders;
        }

        private static readonly List<PlayerNPCController> Found = new List<PlayerNPCController>();
        private static readonly Dictionary<int, Hidden> Away = new Dictionary<int, Hidden>();
        private static readonly List<(Vector3 At, float Since)> Clouds = new List<(Vector3, float)>();
        private static readonly SearchRule Searching = new SearchRule();
        private static int _next;
        private static Puffs _puffs;
        private static GameObject _holder;

        internal static int Count => Away.Count;
        /// <summary>For the self-test.</summary>
        internal static bool Hides(PlayerNPCController person) => Away.ContainsKey(person.GetInstanceID());

        /// <summary>A scene was loaded, which may have brought townsfolk.</summary>
        internal static void Loaded() => Searching.Loaded();

        /// <summary>Once a physics step while the sea is raised: a 25th of them is looked at.</summary>
        internal static void Step()
        {
            var due = Searching.Step(Time.fixedTime);
            if (due != SearchRule.Due.Nothing) _next = 0;
            if (due == SearchRule.Due.Search)
            {
                long began = Stopwatch.GetTimestamp();
                Found.Clear();
                foreach (var person in ModInterop.Items<PlayerNPCController>(Object.FindObjectsOfType<PlayerNPCController>())) Found.Add(person);
                Cost.Add(Cost.Slot.PeopleSearch, began);
            }
            for (int n = (Found.Count + Slices - 1) / Slices; n > 0 && _next < Found.Count; n--) Look(Found[_next++]);
        }

        private static void Look(PlayerNPCController person)
        {
            if (!person) return;
            var at = person.transform.position;
            // The still level: a crest must not hide someone standing in knee-deep water.
            double over = Weather.ModSea.LevelAt(at.x, at.z) - at.y;
            bool dry = Weather.ModSea.Dry?.Invoke(at) == true;
            int id = person.GetInstanceID();
            if (Away.TryGetValue(id, out var hidden))
            {
                if ((over <= 0 || dry) && !Seen(at + Vector3.up, SeenTo)) { Show(hidden); Away.Remove(id); }
                return;
            }
            if (dry || over <= WetRules.Under || person.GetComponentInParent<PlayerVehicle>()) return;
            var dialog = person.GetComponentInChildren<PlayerNPCDialog>();
            if (!WetRules.Hide(over, dialog && dialog.IsPlayingDialog())) return;
            if (Seen(at + Vector3.up, SeenTo) && Clouds.Count < MostPuffs) Clouds.Add((at + Vector3.up, Time.time));
            Away[id] = new Hidden
            {
                Person = person,
                Renderers = WetRules.Off(person.GetComponentsInChildren<Renderer>(), r => r.enabled, (r, on) => r.enabled = on),
                Colliders = WetRules.Off(person.GetComponentsInChildren<Collider>(), c => c.enabled, (c, on) => c.enabled = on),
            };
        }

        private static void Show(Hidden hidden)
        {
            foreach (var renderer in hidden.Renderers)
                if (renderer) renderer.enabled = true;
            foreach (var collider in hidden.Colliders)
                if (collider) collider.enabled = true;
        }

        /// <summary>Everyone back at once.</summary>
        internal static void Back()
        {
            foreach (var hidden in Away.Values) Show(hidden);
            Away.Clear();
            Found.Clear();
            Clouds.Clear();
            Searching.Reset();
            _next = 0;
            if (_holder) Object.Destroy(_holder);
            _holder = null;
            _puffs = null;
        }

        /// <summary>Every frame: the puffs where someone went.</summary>
        internal static void Draw()
        {
            if (Clouds.Count == 0 && (_puffs == null || _puffs.Shown == 0)) return;
            var look = LookAssets.Puff;
            if (look == null) { Clouds.Clear(); return; }
            if (!_holder)
            {
                _holder = new GameObject("Disasters townsfolk");
                _puffs = new Puffs(_holder.transform, "townsfolk", look, MostPuffs);
            }
            for (int i = Clouds.Count - 1; i >= 0; i--)
            {
                float age = (Time.time - Clouds[i].Since) / PuffLasts;
                if (age >= 1) { Clouds.RemoveAt(i); continue; }
                _puffs.Add(Clouds[i].At, 1.5f + 1.5f * age, 1 - age, SkyColours.DustLight(0f), i * 67f);
            }
            _puffs.Flush();
        }

        /// <summary>Whether any camera sees a place.</summary>
        internal static bool Seen(Vector3 at, float to)
        {
            foreach (var view in ModCameras.All)
            {
                if (!view.IsValid || !view.Camera) continue;
                var local = view.Camera.transform.InverseTransformPoint(at);
                if (local.magnitude > to) continue;
                double high = Math.Tan(view.Camera.fieldOfView * Math.PI / 360);
                if (Sight.InView(local.x, local.y, local.z, high * view.Camera.aspect, high, 1.5)) return true;
            }
            return false;
        }
    }
}
