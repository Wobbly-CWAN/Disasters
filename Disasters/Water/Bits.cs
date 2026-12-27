using System;
using System.Collections.Generic;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Disasters.Water
{
    /// <summary>Paper and leaves on the water, and lying where it left them: look only, no body and no network part.</summary>
    internal static class Bits
    {
        // Both tiers' most, times the most of the hidden number.
        private const int Most = 200;
        private const float Deep = 30f, Kept = 0.1f;
        private const double Shallow = 0.03;

        private sealed class Scrap
        {
            internal BitRules.Bit Bit;
            internal float ClearFor, ClearAt, Out, Takes;
            internal double LastX, LastZ;
            internal int Index, Look;
            internal bool Going => Out > 0f;
        }

        private static readonly List<Scrap> Scraps = new List<Scrap>();
        private static readonly Stack<Scrap> Spare = new Stack<Scrap>();
        private static readonly Rng Luck = new Rng(1);
        private static GameObject _holder;
        private static Puffs _puffs;
        private static Material _material;
        private static int _step, _index, _turn, _look;
        private static bool _noShader, _faded;

        internal static int Count => Scraps.Count;

        /// <summary>For the self-test: each one's place, floor, and whether it lies.</summary>
        internal static IEnumerable<(Vector3 At, float Floor, bool Lies, bool Going)> All
        {
            get
            {
                foreach (var one in Scraps)
                    yield return (At(one), (float)one.Bit.Floor, one.Bit.Lies, one.Bit.Going > 0f);
            }
        }

        private static Vector3 At(Scrap one) => new Vector3((float)one.Bit.X, (float)one.Bit.Y, (float)one.Bit.Z);

        internal static void Begin() => _faded = false;

        /// <summary>At a flood's start: the look made before the first paper needs it.</summary>
        internal static void Warm() => Made();

        /// <summary>A physics step: new ones while the water rises, and each as the water moves it.</summary>
        /// <param name="come">The water has come far enough for new ones.</param>
        internal static void Step(bool come)
        {
            _step++;
            float now = Time.time;
            if (come) Come(now);
            double seconds = Time.fixedDeltaTime, level = Weather.ModSea.Level;
            bool high = HighWater.On;
            for (int i = Scraps.Count - 1; i >= 0; i--)
            {
                var one = Scraps[i];
                ref var bit = ref one.Bit;
                bool asks = BitRules.Asks(one.Index, _step);
                if (bit.Going > 0f)
                {
                    if (now - bit.Going >= BitRules.Shrink) Remove(i);
                    continue;
                }
                // A lying one asks only once the level is over its floor.
                if (bit.Lies && !(asks && level > bit.Floor + BitRules.Rest)) continue;
                if (!high)
                {
                    bit.Surface = level;
                    bit.Uy = bit.FlowX = bit.FlowZ = 0;
                }
                else if (asks)
                {
                    var sea = Weather.ModSea.Meet(bit.X, bit.Surface, bit.Z, 0);
                    bit.Surface = sea.Surface;
                    bit.Uy = sea.Uy;
                    bit.FlowX = sea.Flow.X;
                    bit.FlowZ = sea.Flow.Z;
                }
                if (!bit.Lies)
                {
                    var drift = Floaters.Drift(bit.X, bit.Z);
                    BitRules.Float(ref bit, drift.X, drift.Z, now, seconds);
                    if (BitRules.Looks(one.Index, _step) && !Look(one, come)) { Remove(i); continue; }
                }
                bool lay = bit.Lies;
                BitRules.Settle(ref bit, now);
                // Its floor was asked up to a few steps ago: asked again where it comes to rest.
                if (!lay && bit.Lies) Lay(ref bit, now);
            }
        }

        // 3 cm over the floor under it, and on a slope it goes.
        private static void Lay(ref BitRules.Bit bit, float now)
        {
            if (!Physics.Raycast(new Vector3((float)bit.X, (float)bit.Floor + 0.5f, (float)bit.Z), Vector3.down, out var floor, Deep,
                                 Ground.Solid, QueryTriggerInteraction.Ignore)) return;
            bit.Floor = floor.point.y;
            bit.Normal = floor.normal.y;
            bit.Y = bit.Floor + BitRules.Rest;
            bit.Going = bit.Normal < BitRules.Flat ? now : 0f;
        }

        // Its floor, a wall on the way, and whether anyone is near enough to care. False: it goes.
        private static bool Look(Scrap one, bool come)
        {
            ref var bit = ref one.Bit;
            var at = At(one);
            // Far from everyone: gone, and while the water rises a new one comes.
            if (!Guard.Loaded(at) || Floaters.Distance(at) > BitRules.Far) return false;
            float y = (float)Math.Max(bit.Surface, bit.Floor) + Kept;
            if (Physics.Linecast(new Vector3((float)one.LastX, y, (float)one.LastZ), new Vector3(at.x, y, at.z), Ground.Solid, QueryTriggerInteraction.Ignore))
            {
                bit.X = one.LastX;
                bit.Z = one.LastZ;
                bit.Turned = !bit.Turned;
            }
            one.LastX = bit.X;
            one.LastZ = bit.Z;
            if (Physics.Raycast(new Vector3((float)bit.X, y + 0.4f, (float)bit.Z), Vector3.down, out var floor, Deep, Ground.Solid, QueryTriggerInteraction.Ignore))
            {
                bit.Floor = floor.point.y;
                bit.Normal = floor.normal.y;
            }
            return true;
        }

        private static void Come(float now)
        {
            int cap = Math.Min(Most, BitRules.Cap(Floaters.Tier, Floaters.Off, Tuning.Mess));
            if (Floaters.Players.Count == 0) return;
            for (int n = 0; n < BitRules.Tries && Scraps.Count < cap; n++)
            {
                var player = Floaters.Players[Random.Range(0, Floaters.Players.Count)];
                float turn = Random.Range(0f, 2f * Mathf.PI), far = Random.Range((float)BitRules.From, (float)BitRules.To);
                float x = player.x + Mathf.Sin(turn) * far, z = player.z + Mathf.Cos(turn) * far;
                double surface = Weather.ModSea.Surface(x, z);
                var over = new Vector3(x, (float)surface + 0.5f, z);
                var at = new Vector3(x, (float)surface, z);
                if (!Guard.Loaded(at) || Weather.ModSea.Dry?.Invoke(at) == true
                    || Physics.Raycast(over, Vector3.up, (float)BitRules.Roof, Ground.Solid, QueryTriggerInteraction.Ignore)
                    || !Physics.Raycast(over, Vector3.down, out var floor, Deep, Ground.Solid, QueryTriggerInteraction.Ignore)
                    || surface - floor.point.y < BitRules.Depth) continue;
                var one = Spare.Count > 0 ? Spare.Pop() : new Scrap();
                one.Bit = new BitRules.Bit { X = x, Z = z, Surface = surface, Y = surface + BitRules.Over, Floor = floor.point.y, Normal = floor.normal.y, Born = now };
                BitRules.Draw(Luck, ref one.Bit);
                one.LastX = x;
                one.LastZ = z;
                one.Index = _index++;
                one.ClearFor = one.ClearAt = one.Out = 0f;
                one.Look = 0;
                Scraps.Add(one);
            }
        }

        private static void Remove(int i)
        {
            Spare.Push(Scraps[i]);
            Scraps.RemoveAt(i);
        }

        /// <summary>Twice a second: a few groups asked whether anyone sees them.</summary>
        internal static void LookViews()
        {
            _look++;
            var (radius, tall) = MessRules.Size(MessKind.Bits);
            int groups = 0;
            for (int n = 0; n < Scraps.Count && groups < MessRules.Groups; n++)
            {
                _turn = (_turn + 1) % Scraps.Count;
                var first = Scraps[_turn];
                if (first.Look == _look) continue;
                groups++;
                var at = At(first);
                bool unseen = Views.Unseen(at, radius, tall);
                foreach (var one in Scraps)
                {
                    var here = At(one);
                    if (one.Look == _look || (here - at).sqrMagnitude > MessRules.Together * MessRules.Together) continue;
                    one.Look = _look;
                    var rules = Mess.Rules(here.y);
                    MessRules.Looked(ref one.ClearFor, ref one.ClearAt, Time.fixedTime, unseen && Floaters.Distance(here) >= rules.Near);
                }
            }
        }

        /// <summary>The clean-up's turn: the first that may go, and those near it, up to so many.</summary>
        internal static int Clean(int most)
        {
            int taken = 0;
            var first = default(Vector3);
            for (int i = Scraps.Count - 1; i >= 0 && taken < most; i--)
            {
                var one = Scraps[i];
                if (one.Going) continue;
                var at = At(one);
                if (taken > 0 && (at - first).sqrMagnitude > MessRules.Together * MessRules.Together) continue;
                var rules = Mess.Rules(at.y);
                if (!rules.May) continue;
                var (radius, tall) = MessRules.Size(MessKind.Bits);
                if (MessRules.Ready(rules, one.ClearFor) && Views.Clear(at, radius, tall, rules.Near)) Remove(i);
                else if (rules.InView) Fade(one, (float)(MessRules.Fade / Tuning.Clean));
                else continue;
                if (taken++ == 0) first = at;
            }
            return taken;
        }

        /// <summary>"Stop all": all of it shrinks away, in view too.</summary>
        internal static void FadeAll()
        {
            if (_faded) return;
            _faded = true;
            foreach (var one in Scraps)
                if (!one.Going || one.Takes > MessRules.StopFade) Fade(one, (float)MessRules.StopFade);
        }

        private static void Fade(Scrap one, float takes)
        {
            one.Out = Time.time;
            one.Takes = takes;
        }

        /// <summary>Every frame.</summary>
        internal static void Frame()
        {
            float now = Time.time;
            for (int i = Scraps.Count - 1; i >= 0; i--)
                if (Scraps[i].Going && now - Scraps[i].Out >= Scraps[i].Takes) Remove(i);
            if (Scraps.Count == 0 && (_puffs == null || _puffs.Shown == 0) || !Made()) return;
            var tint = Color.Lerp(Color.white, WindLitter.Night, SkyColours.NightShare());
            foreach (var one in Scraps)
            {
                double size = BitRules.Shown(one.Bit, now);
                if (one.Going) size *= Math.Max(0, 1 - (now - one.Out) / one.Takes);
                _puffs.Add(At(one), size, 1, WindLitter.Colours[one.Bit.Colour] * tint, one.Bit.Phase * Mathf.Rad2Deg);
            }
            _puffs.Flush();
        }

        private static bool Made()
        {
            if (_holder) return true;
            if (_noShader) return false;
            var shader = Shader.Find("Sprites/Default");
            if (!shader)
            {
                _noShader = true;
                Plugin.Write.LogWarning("no paper on the water: the shader is missing");
                return false;
            }
            _material = new Material(shader) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            // Drawn after the sea, or its own water would cover them.
            foreach (var water in Object.FindObjectsOfType<global::Water>())
            {
                if (!Weather.ModSea.IsTile(water)) continue;
                var tile = water.GetComponent<Renderer>();
                if (!tile || !tile.sharedMaterial) continue;
                _material.renderQueue = tile.sharedMaterial.renderQueue + 8;
                break;
            }
            var look = new PuffLook { Material = _material, Mode = ParticleSystemRenderMode.HorizontalBillboard, Cutout = true };
            _holder = new GameObject("Disasters paper");
            _puffs = new Puffs(_holder.transform, "paper", look, Most);
            return true;
        }

        /// <summary>All gone at once.</summary>
        internal static void Clear()
        {
            Scraps.Clear();
            Spare.Clear();
            if (_holder) Object.Destroy(_holder);
            if (_material) Object.Destroy(_material);
            _holder = null;
            _puffs = null;
            _material = null;
            _faded = _noShader = false;
        }
    }
}
