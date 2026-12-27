using System;
using System.Collections.Generic;
using System.Diagnostics;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Disasters.Water
{
    /// <summary>Our own floating debris: plain objects with a box, no game script and no network part, kept in a pool.</summary>
    internal static class Debris
    {
        private const float Every = 0.5f, From = 15f, To = 80f, Far = 100f, Close = 45f;
        private const float Shallow = 0.25f, DryBed = 7.5f, Roof = 30f, Room = 1.2f;
        private const float Rests = 3f, StillShare = 0.2f, StillSpeed = 0.3f;
        private const float StoppedAfter = 20f;
        private const int Places = 6;

        internal sealed class Piece
        {
            internal DebrisKind Kind;
            internal GameObject Root;
            internal Buoyant Float;
            internal MeshRenderer Renderer;
            internal float Calm, Unseen;
            internal bool Resting;
        }

        private static readonly List<Piece> Out = new List<Piece>();
        private static readonly Dictionary<string, Stack<Piece>> Pool = new Dictionary<string, Stack<Piece>>();
        private static float _next, _flatAt = -1f;
        private static bool _stopped, _toldNone, _failed, _away;
        private static int _step, _index, _ids;

        internal static bool Any => Out.Count > 0;
        internal static int Count => Out.Count;
        /// <summary>For the self-test.</summary>
        internal static IReadOnlyList<Piece> All => Out;
        /// <summary>For the self-test: told of each one as it appears.</summary>
        internal static event Action<Piece> Appeared;

        /// <summary>For the self-test: all of it out of the world and unstepped, and back, to time the flood without it.</summary>
        internal static void Show(bool on)
        {
            _away = !on;
            foreach (var piece in Out)
                if (piece.Root) piece.Root.SetActive(on);
        }

        /// <summary>For the self-test: one of a kind at a place, or null without its model.</summary>
        internal static Piece Put(string name, Vector3 at)
        {
            var kind = Array.Find(DebrisKind.All, k => k.Name == name);
            int before = Out.Count;
            var piece = kind == null ? null : Ready(kind);
            if (piece != null) Place(piece, at);
            return Out.Count > before ? Out[Out.Count - 1] : null;
        }

        /// <summary>A new flood takes over what still lies about.</summary>
        internal static void Begin()
        {
            _stopped = _away = false;
            _flatAt = -1f;
            _next = 0f;
        }

        /// <summary>"Stop all": no new ones, and what lies about goes.</summary>
        internal static void Stop()
        {
            _stopped = true;
            _flatAt = -1f;
            _next = 0f;
        }

        /// <summary>All gone at once: the game quits, the world goes or something failed. A held one is let go first, or its
        /// joint would tie the player to a point in the air.</summary>
        internal static void Clear()
        {
            foreach (var piece in Out) Try(() => Destroy(piece));
            foreach (var stack in Pool.Values)
                foreach (var piece in stack)
                    if (piece.Root) Object.Destroy(piece.Root);
            Out.Clear();
            Pool.Clear();
            _stopped = _failed = _away = false;
            _flatAt = -1f;
        }

        private static void Destroy(Piece piece)
        {
            if (!piece.Root) return;
            var hand = Holder(piece);
            if (hand) hand.ForceUngrab();
            Object.Destroy(piece.Root);
        }

        private static void Try(Action step)
        {
            try { step(); }
            catch (Exception e) { Plugin.Write.LogError($"debris: not removed: {e}"); }
        }

        // The hand of a local player that holds it, or null.
        private static RagdollHandJoint Holder(Piece piece)
        {
            foreach (var player in Net.LocalPlayers)
            {
                var controller = ModInterop.As<PlayerController>(player.GameController);
                var character = controller != null ? controller.GetPlayerCharacter() : null;
                var body = character ? character.GetPlayerBody() : null;
                if (!body) continue;
                if (Holds(body.GetLeftHand(), piece)) return body.GetLeftHand();
                if (Holds(body.GetRightHand(), piece)) return body.GetRightHand();
            }
            return null;
        }

        private static bool Holds(RagdollHandJoint hand, Piece piece)
        {
            var held = hand ? hand.GetGrabbingObject() : null;
            return held && held.transform.IsChildOf(piece.Root.transform);
        }

        /// <summary>Once a physics step while the water is high, and after it while something of ours lies about.</summary>
        internal static void Step()
        {
            if (_failed || _away || Out.Count == 0 && !Rising) return;
            long began = Stopwatch.GetTimestamp();
            try { Stepped(); }
            catch (Exception e)
            {
                Plugin.Write.LogError($"debris stopped after an error: {e}");
                Try(Clear);
                _failed = true;
            }
            Cost.Add(Cost.Slot.Debris, began);
            Floaters.Took(began, false);
        }

        private static bool Rising => HighWater.On && !double.IsNaN(HighWater.DebrisFrom);

        private static void Stepped()
        {
            if (Time.fixedTime >= _next)
            {
                _next = Time.fixedTime + Every;
                Look();
            }
            _step++;
            double seconds = Time.fixedDeltaTime, gravity = Physics.gravity.magnitude;
            foreach (var piece in Out)
            {
                if (piece.Resting || !piece.Root) continue;
                var body = piece.Float.Body;
                var at = body.position;
                // A tornado's claim wins, at the same step.
                if (body.isKinematic || ModPhysics.IsClaimed(body) || Weather.ModSea.Dry?.Invoke(at) == true) continue;
                piece.Float.Push(_step, Floaters.Distance(at) <= Close, seconds, gravity);
            }
        }

        // Twice a second: who is held, who rests or wakes, who goes and whether another one comes.
        private static void Look()
        {
            Floaters.ReadPlayers();
            bool surge = Weather.ModSea.SurgeLive;
            // A surge's water stands over a flat level.
            bool flat = !surge && (!HighWater.On || Weather.ModSea.Level <= GuardRules.Flat + 0.01);
            if (_stopped && flat && _flatAt < 0f) _flatAt = Time.fixedTime;
            bool forced = _stopped && _flatAt >= 0f && Time.fixedTime - _flatAt >= StoppedAfter;
            int cap = Floaters.Off ? 0 : Tiers.Debris[Floaters.Tier];
            bool one = false;
            for (int i = Out.Count - 1; i >= 0; i--)
            {
                var piece = Out[i];
                if (!piece.Root) { Out.RemoveAt(i); continue; }
                var body = piece.Float.Body;
                var at = body.position;
                bool held = Holder(piece);
                Rest(piece, body, at, held);
                bool unseen = Unseen(at);
                float away = Floaters.Distance(at);
                piece.Unseen = unseen && away >= Mess.Rules(at.y).Near ? piece.Unseen + Every : 0f;
                if (held) continue;
                if (_stopped)
                {
                    if (unseen || forced) Back(i);
                    continue;
                }
                if (one) continue;
                if (unseen && away > Far || !Guard.Loaded(at) || Weather.ModSea.Dry?.Invoke(at) == true || at.y < Weather.ModSea.Bed(at.x, at.z) - 5
                    || Out.Count > cap && unseen)
                {
                    Back(i);
                    one = true;
                }
            }
            if (_stopped || !Rising || HighWater.Stopping || Out.Count >= cap) return;
            if (!surge)
            {
                if (HighWater.Rate > -0.01 && Weather.ModSea.Level >= HighWater.DebrisFrom) Bring(Floaters.Players);
                return;
            }
            // In a surge: round those the front has passed, who stand in its water.
            Behind.Clear();
            foreach (var player in Floaters.Players)
                if (Weather.ModSea.SurgePassed(player.x, player.z) && Weather.ModSea.Water(player.x, player.z) > 1) Behind.Add(player);
            if (Behind.Count > 0) Bring(Behind);
        }

        private static readonly List<Vector3> Behind = new List<Vector3>();

        private static void Rest(Piece piece, Rigidbody body, Vector3 at, bool held)
        {
            if (piece.Resting)
            {
                if (!held && !Afloats(piece, at)) return;
                piece.Resting = false;
                piece.Calm = 0f;
                body.isKinematic = false;
                return;
            }
            piece.Calm = !held && piece.Float.Share < StillShare && body.velocity.magnitude < StillSpeed ? piece.Calm + Every : 0f;
            // Under water it isn't resting, it is on its way up.
            if (piece.Calm < Rests || Afloats(piece, at)) return;
            piece.Resting = true;
            piece.Float.Share = 0;
            body.isKinematic = true;
        }

        // Water enough to float it, where it lies.
        private static bool Afloats(Piece p, Vector3 at) =>
            Weather.ModSea.Surface(at.x, at.z) > at.y + p.Float.F.High * (0.9 * FloatRules.Rides(p.Float.F) - 0.5);

        private static void Back(int i)
        {
            var piece = Out[i];
            Out.RemoveAt(i);
            Store(piece);
        }

        private static void Store(Piece piece)
        {
            piece.Root.SetActive(false);
            if (!Pool.TryGetValue(piece.Kind.Name, out var stack)) Pool[piece.Kind.Name] = stack = new Stack<Piece>();
            stack.Push(piece);
        }

        private static bool Unseen(Vector3 at)
        {
            var (radius, tall) = MessRules.Size(MessKind.Debris);
            return Views.Unseen(at, radius, tall);
        }

        /// <summary>The clean-up's turn: the resting one that has gone unseen longest goes, if its place allows it.</summary>
        internal static bool CleanOne()
        {
            if (_away || _failed || _stopped) return false;
            int best = -1;
            float longest = 0f;
            for (int i = 0; i < Out.Count; i++)
            {
                var piece = Out[i];
                if (!piece.Root || !piece.Resting || piece.Unseen <= longest) continue;
                var at = piece.Float.Body.position;
                var rules = Mess.Rules(at.y);
                if (!MessRules.Ready(rules, piece.Unseen) || Holder(piece) || ModPhysics.IsClaimed(piece.Float.Body) || !Unseen(at)
                    || Floaters.Distance(at) < rules.Near) continue;
                best = i;
                longest = piece.Unseen;
            }
            if (best < 0) return false;
            Back(best);
            return true;
        }

        private static int KindIndex(DebrisKind kind) => Array.FindIndex(PropKind.All, k => k.Name == kind.Model);

        // One try: up to six places round one of these players, mostly where the current comes from.
        private static void Bring(List<Vector3> players)
        {
            if (!LookAssets.Done || players.Count == 0) return;
            var kind = DebrisKind.Draw(Random.value, k => LookAssets.Prop(KindIndex(k)) != null);
            if (kind == null)
            {
                if (!_toldNone) Plugin.Write.LogWarning("debris: none of the models loaded, so there is none");
                _toldNone = true;
                return;
            }
            var piece = Ready(kind);
            if (piece == null) return;
            var player = players[Random.Range(0, players.Count)];
            var flow = Floaters.Drift(player.x, player.z);
            for (int i = 0; i < Places; i++)
            {
                float angle = Random.Range(0f, 360f);
                if (flow.Flat.Length > 0.05 && Random.value < 2f / 3f)
                    angle = Mathf.Atan2(-(float)flow.X, -(float)flow.Z) * Mathf.Rad2Deg + Random.Range(-60f, 60f);
                var spot = player + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * Random.Range(From, To);
                if (!Fits(piece, spot.x, spot.z, out var at)) continue;
                Place(piece, at);
                return;
            }
            // No place for it: back on its stack, never shown.
            Store(piece);
        }

        // The middle of its box over the surface as it floats.
        private static float Floats(Piece p) => (float)(p.Float.F.High * (0.5 - FloatRules.Rides(p.Float.F)));

        private static bool Fits(Piece piece, float x, float z, out Vector3 at)
        {
            double surface = Weather.ModSea.Surface(x, z);
            at = new Vector3(x, (float)surface + Floats(piece), z);
            if (!Guard.Loaded(at) || Weather.ModSea.Dry?.Invoke(at) == true || Weather.ModSea.Bed(x, z) <= DryBed) return false;
            var over = new Vector3(x, (float)surface + 0.5f, z);
            if (Physics.Raycast(over, Vector3.up, Roof, Ground.Solid, QueryTriggerInteraction.Ignore)) return false;
            // How deep it is over the floor itself: a street lies well over the map's bed.
            if (!Physics.Raycast(over, Vector3.down, out var floor, 30f, Ground.Solid, QueryTriggerInteraction.Ignore)) return false;
            double deep = surface - floor.point.y;
            if (deep < Math.Max(Shallow, piece.Float.F.High * FloatRules.Rides(piece.Float.F) + 0.1)) return false;
            // The free ball keeps off that floor, and still finds cars and walls.
            var middle = new Vector3(x, Mathf.Max(at.y, floor.point.y + Room + 0.1f), z);
            if (Physics.CheckSphere(middle, Room, ~LayerMask.GetMask("Water", "WaterCollide"), QueryTriggerInteraction.Ignore)) return false;
            return Unseen(at);
        }

        // One of a kind from its stack or made, not shown yet, or null without its model.
        private static Piece Ready(DebrisKind kind)
        {
            var piece = Pool.TryGetValue(kind.Name, out var stack) && stack.Count > 0 ? stack.Pop() : null;
            if (piece != null && !piece.Root) piece = null;
            return piece ?? Make(kind);
        }

        private static void Place(Piece piece, Vector3 at)
        {
            var turn = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            var body = piece.Float.Body;
            piece.Root.transform.SetPositionAndRotation(at, turn);
            piece.Root.SetActive(true);
            body.position = at;
            body.rotation = turn;
            body.isKinematic = false;
            var flow = Floaters.Drift(at.x, at.z);
            body.velocity = new Vector3((float)flow.X, 0f, (float)flow.Z);
            body.angularVelocity = Vector3.zero;
            piece.Renderer.shadowCastingMode = Floaters.Tier >= 3 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            piece.Calm = piece.Unseen = 0f;
            piece.Resting = false;
            piece.Float.Share = 0;
            piece.Float.Stuck = default;
            Out.Add(piece);
            Appeared?.Invoke(piece);
        }

        private static Piece Make(DebrisKind kind)
        {
            var model = LookAssets.Prop(KindIndex(kind));
            if (model == null) return null;
            // The box of the mesh as it is shown, about its middle.
            var size = Vector3.Scale(model.Mesh.bounds.size, model.Scale);
            var turned = model.Rotation * size;
            size = new Vector3(Mathf.Abs(turned.x), Mathf.Abs(turned.y), Mathf.Abs(turned.z));
            // The plank is the crate's mesh drawn out, for the wood's picture.
            var want = kind.Name == "plank" ? new Vector3(2.4f, 0.12f, 0.3f) : size;
            var root = new GameObject("Disasters debris " + kind.Name) { layer = LayerMask.NameToLayer("DynamicObject") };
            root.SetActive(false);
            var shape = new GameObject("shape");
            shape.transform.SetParent(root.transform, false);
            shape.transform.localScale = new Vector3(want.x / Mathf.Max(0.01f, size.x), want.y / Mathf.Max(0.01f, size.y), want.z / Mathf.Max(0.01f, size.z));
            var mesh = new GameObject("mesh");
            mesh.transform.SetParent(shape.transform, false);
            mesh.transform.localRotation = model.Rotation;
            mesh.transform.localScale = model.Scale;
            mesh.transform.localPosition = -(model.Rotation * Vector3.Scale(model.Scale, model.Centre));
            mesh.AddComponent<MeshFilter>().sharedMesh = model.Mesh;
            var renderer = mesh.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = model.Materials;
            var box = root.AddComponent<BoxCollider>();
            box.size = want * 0.9f;
            var body = root.AddComponent<Rigidbody>();
            body.mass = (float)kind.Mass;
            body.centerOfMass = new Vector3(0f, -0.25f * box.size.y, 0f);
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var floating = new Floating
            {
                Half = new V3(box.size.x / 2, box.size.y / 2, box.size.z / 2), Com = new V3(0, -0.25 * box.size.y, 0),
                Up = new V3(0, 1, 0), Mass = kind.Mass, Capacity = kind.Mass + kind.Extra, High = box.size.y,
            };
            if (kind.Rights) floating.Righting = FloatRules.RightingPerMetre * FloatRules.ShorterSide(floating.Half, floating.Up);
            var thing = new Buoyant { Id = ++_ids, Index = _index++, Name = kind.Name, Body = body, F = floating };
            return new Piece { Kind = kind, Root = root, Float = thing, Renderer = renderer };
        }
    }
}
