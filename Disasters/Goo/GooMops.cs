using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Disasters.Goo
{
    /// <summary>The mops with green heads; the host's (plan-goo-23 0.4 and 2.3). They outlive the leak, and are only
    /// removed by <see cref="Tidy"/>.</summary>
    internal static class GooMops
    {
        private const string Mop = "5b3c762d2feeb344bb015b3102634f3b";

        internal sealed class Made
        {
            internal GameObject Object;
            internal Renderer Head;
            /// <summary>Where the head was a step ago, and when its next stroke may be heard.</summary>
            internal Vector3? Was;
            internal float NextStroke;
            /// <summary>How many of its strokes have been heard.</summary>
            internal int Stroke;
        }

        internal static readonly List<Made> Mops = new List<Made>();
        private static readonly Dictionary<uint, float> Given = new Dictionary<uint, float>();
        private static Material _head;
        private static Texture2D _green;
        private static int _coming, _world;
        private static float _nextStep, _nextTidy;
        private static bool _holderBroken;
        private static readonly Collider[] Found = new Collider[4];

        /// <summary>Mops of ours that are still there.</summary>
        internal static int Count
        {
            get
            {
                Mops.RemoveAll(m => !m.Object);
                return Mops.Count;
            }
        }

        /// <summary>The clean-up begins: each player gets theirs.</summary>
        internal static void Lay()
        {
            Given.Clear();
            _nextStep = Time.time + 5f;
            foreach (var player in Net.LocalPlayers) Give(player, (int)GooPlan.MopsEach);
        }

        private static void Give(ModPlayer player, int many)
        {
            var at = player.Position;
            if (!at.HasValue) return;
            var spot = Spot(player, at.Value);
            var side = Vector3.Cross(Vector3.up, (spot - at.Value).normalized).normalized;
            for (int i = 0; i < many && Count + _coming < (int)GooPlan.MopCap; i++)
            {
                int world = _world;
                _coming++;
                if (!Spawned.Make(Mop, spot + Vector3.up * 0.5f + side * (0.8f * i), Quaternion.identity, made =>
                    {
                        if (world != _world) return;
                        _coming--;
                        if (made != null) Add(made);
                    })) { _coming--; return; }
                Given[player.NetworkId] = Time.time;
            }
        }

        // Flat open ground 3 to 6 m away, towards their nearest puddle first, clear of all puddles.
        private static Vector3 Spot(ModPlayer player, Vector3 at)
        {
            var near = Puddles.Nearest(at, float.MaxValue);
            var first = near != null ? Vector3.ProjectOnPlane(near.Place.Point - at, Vector3.up) : Vector3.forward;
            first = first.sqrMagnitude < 0.01f ? Vector3.forward : first.normalized;
            for (int r = 3; r <= 6; r++)
                for (int a = 0; a < 360; a += 45)
                {
                    var over = at + Quaternion.Euler(0f, a, 0f) * first * r + Vector3.up * 3f;
                    if (!Physics.Raycast(over, Vector3.down, out var hit, 6f, Ground.Solid, QueryTriggerInteraction.Ignore) || hit.normal.y <= 0.95f) continue;
                    if (Touch.Sphere(hit.point + Vector3.up * 0.6f, 0.4f, Found, Ground.Solid, QueryTriggerInteraction.Ignore) > 0) continue;
                    if (Puddles.List.Any(p => Puddles.Loaded(p) && Vector3.Distance(p.Place.Point, hit.point) <= p.Body + 1.5)) continue;
                    return hit.point;
                }
            var controller = ModInterop.As<PlayerController>(player.GameController);
            var character = controller != null ? controller.GetPlayerCharacter() : null;
            return at + (character ? character.GetPlayerRotation() * Vector3.forward : first) * 2f;
        }

        // Called by the game's own spawn: nothing may be thrown back into it.
        private static void Add(GameObject mop)
        {
            try
            {
                var head = mop.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Head");
                Mops.Add(new Made { Object = mop, Head = head });
                if (head) head.sharedMaterial = Look(head.sharedMaterial);
            }
            catch (Exception e) { Plugin.Write.LogWarning("a goo mop keeps its own look: " + e); }
        }

        // One material for every head: the wet goo's lit shader, with no pattern.
        private static Material Look(Material own)
        {
            if (_head) return _head;
            var wet = GooView.WetLook;
            var colour = new Color(0.15f, 0.9f, 0.1f);
            if (wet && wet.shader.name == "Standard")
            {
                _head = new Material(wet) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                _head.SetTexture("_MainTex", null);
                _head.SetTexture("_EmissionMap", null);
                _head.SetColor("_Color", colour);
                _head.SetColor("_EmissionColor", new Color(0f, 0.35f, 0.02f));
                _head.SetFloat("_Glossiness", 0.2f);
            }
            else
            {
                // The head's own shader only takes a texture.
                _green = new Texture2D(4, 4) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                _green.SetPixels32(Enumerable.Repeat((Color32)colour, 16).ToArray());
                _green.Apply(false);
                _head = new Material(own) { hideFlags = HideFlags.DontUnloadUnusedAsset, mainTexture = _green };
            }
            return _head;
        }

        internal static void Step()
        {
            if (Time.time < _nextStep) return;
            _nextStep = Time.time + 5f;
            int have = Count;
            foreach (var player in Net.LocalPlayers)
            {
                var at = player.Position;
                if (!at.HasValue) continue;
                if (!Given.TryGetValue(player.NetworkId, out var last)) { Give(player, (int)GooPlan.MopsEach); continue; }
                if (Time.time - last < GooPlan.MopAgain || have >= (int)GooPlan.MopCap) continue;
                if (Puddles.Nearest(at.Value, (float)GooPlan.MopNeed) == null) continue;
                if (Mops.Any(m => Holder(m.Object) == null && Vector3.Distance(m.Object.transform.position, at.Value) <= GooPlan.MopFar)) continue;
                Give(player, 1);
            }
        }

        /// <summary>The local player with the mop in a hand, or null.</summary>
        internal static ModPlayer Holder(GameObject mop)
        {
            if (_holderBroken || !mop) return null;
            try
            {
                foreach (var player in Net.LocalPlayers)
                    if (Holds(player, mop.transform)) return player;
            }
            catch (Exception e)
            {
                _holderBroken = true;
                Plugin.Write.LogWarning("goo mops wipe nothing: " + e);
            }
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Holds(ModPlayer player, Transform mop)
        {
            var controller = ModInterop.As<PlayerController>(player.GameController);
            var character = controller != null ? controller.GetPlayerCharacter() : null;
            var body = character ? character.GetPlayerBody() : null;
            if (!body) return false;
            return In(body.GetLeftHand(), mop) || In(body.GetRightHand(), mop);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool In(RagdollHandJoint hand, Transform mop)
        {
            var thing = hand ? hand.GetGrabbingObject() : null;
            return thing && thing.transform.IsChildOf(mop);
        }

        /// <summary>Every 2 s: mops that are unused, far from everyone and unseen go.</summary>
        internal static void Tidy()
        {
            if (Mops.Count == 0 && !_head || Time.time < _nextTidy) return;
            _nextTidy = Time.time + 2f;
            for (int i = Count - 1; i >= 0; i--)
            {
                var mop = Mops[i].Object;
                var at = mop.transform.position;
                bool near = Net.LocalPlayers.Any(p => p.Position.HasValue && Vector3.Distance(p.Position.Value, at) <= 40f);
                if (!CleanRules.MayRemove(Holder(mop) != null, near, Seen(mop))) continue;
                Spawned.Remove(mop);
                Mops.RemoveAt(i);
            }
            if (Mops.Count == 0 && _coming == 0) Unpaint();
        }

        private static bool Seen(GameObject mop)
        {
            foreach (var view in ModCameras.All)
            {
                var camera = view.Camera;
                if (!camera || Vector3.Distance(camera.transform.position, mop.transform.position) > 250f) continue;
                var planes = GeometryUtility.CalculateFrustumPlanes(camera);
                foreach (var renderer in mop.GetComponentsInChildren<Renderer>())
                    if (GeometryUtility.TestPlanesAABB(planes, renderer.bounds)) return true;
            }
            return false;
        }

        private static void Unpaint()
        {
            if (_head) Object.Destroy(_head);
            if (_green) Object.Destroy(_green);
            _head = null;
            _green = null;
        }

        /// <summary>The world is going: the mops go with it.</summary>
        internal static void Forget()
        {
            _world++;
            _coming = 0;
            Mops.Clear();
            Given.Clear();
            Unpaint();
        }
    }
}
